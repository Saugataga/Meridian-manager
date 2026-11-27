using Cultivation.Sim.Characters;
using Cultivation.Sim.Social;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;

namespace HeavenDefier;

/// <summary>What came of a bond edit: done (with the line to show) or refused (with the reason).</summary>
internal readonly record struct Outcome(bool Ok, string Text)
{
    public static Outcome Done(string text) => new(true, text);
    public static Outcome No(string why) => new(false, why);
}

/// <summary>
/// Makes and breaks bonds between two characters. Each side keeps its own <see cref="Relation"/>
/// (opinion -100..100 and bond flags), so every edit here writes both sides the way the game does,
/// and goes through the game's own rite where one exists (wedding, parting, taking a disciple,
/// casting out, rivalry, grudges, dismissing a consort).
/// </summary>
internal static class BondEdits
{
    public const int Max = 100, Min = -100;
    public const int Devoted = 100, Neutral = 0, Hostile = -60;
    /// <summary>"Everyone admires them" lifts opinion to at least this.</summary>
    public const int Admired = 80;
    /// <summary>SocialSystem.ChangeOpinion: at 50 or more the holder counts the other a friend; below 20 that ends.</summary>
    private const int FriendAt = 50, FriendEndsBelow = 20, FriendBrokenCap = 40;
    /// <summary>NameEnemy: counting someone an enemy sets opinion to at most -60.</summary>
    private const int EnemyOpinion = -60;
    private const int MostMasters = 3, AgeOfWedding = 18;

    // --- Reading ------------------------------------------------------------------------------------

    public static bool Has(Character of, Character toward, RelationFlags flag) =>
        of.Relations.TryGetValue(toward.Id, out Relation? r) && r.Has(flag);

    private static bool Either(Character a, Character b, RelationFlags flag) => Has(a, b, flag) || Has(b, a, flag);

    public static bool Friends(Character a, Character b) => Either(a, b, RelationFlags.Friend);
    public static bool Wed(Character a, Character b) => a.IsDaoCompanion(b.Id) || b.IsDaoCompanion(a.Id);
    public static bool Lovers(Character a, Character b) => Either(a, b, RelationFlags.Lover);
    public static bool Sworn(Character a, Character b) => SocialSystem.Sworn(a, b);
    public static bool Rivals(Character a, Character b) => Either(a, b, RelationFlags.Rival);
    public static bool Consorts(Character a, Character b) =>
        Cultivation.Sim.Social.Consorts.IsConsort(a, b) || Cultivation.Sim.Social.Consorts.IsConsort(b, a);
    /// <summary>Is <paramref name="master"/> a master of <paramref name="disciple"/>?</summary>
    public static bool MasterOf(Character master, Character disciple) =>
        disciple.IsDiscipleOf(master.Id) || master.DiscipleIds.Contains(disciple.Id);

    // --- Opinion ------------------------------------------------------------------------------------

    /// <summary>
    /// Sets how <paramref name="of"/> regards <paramref name="toward"/>, then settles the friend and
    /// (for the vengeful) enemy marks exactly as SocialSystem.ChangeOpinion does after any change.
    /// Unlike ChangeOpinion, this goes past the heart's bar at once (as the game's dev tools do).
    /// </summary>
    public static void SetOpinion(World world, Character of, Character toward, int value)
    {
        if (of.Id == toward.Id)
            return;
        Relation r = of.RelationTo(toward.Id);
        r.Opinion = Math.Clamp(value, Min, Max);
        if (r.Opinion >= FriendAt)
            r.Flags |= RelationFlags.Friend;
        if (r.Opinion < FriendEndsBelow)
            r.Flags &= ~RelationFlags.Friend;
        if (r.Opinion <= EnemyOpinion && of.Has(Trait.Vengeful) && !r.Has(RelationFlags.Enemy))
            Grudges.Make(world, of, toward, Grudges.Hardened); // with its note, so the mark survives a reload
    }

    // --- Bonds --------------------------------------------------------------------------------------

    public static Outcome MakeFriends(World world, Character a, Character b)
    {
        if (Has(a, b, RelationFlags.Friend) && Has(b, a, RelationFlags.Friend))
            return Outcome.No($"{a.FullName} and {b.FullName} are friends already.");
        foreach ((Character x, Character y) in Sides(a, b))
        {
            SetOpinion(world, x, y, Math.Max(x.OpinionOf(y.Id), FriendAt));
            x.RelationTo(y.Id).Flags |= RelationFlags.Friend;
        }
        return Outcome.Done($"{a.FullName} and {b.FullName} are friends.");
    }

    public static Outcome BreakFriends(World world, Character a, Character b)
    {
        if (!Friends(a, b))
            return Outcome.No("They are not friends.");
        foreach ((Character x, Character y) in Sides(a, b))
        {
            // Lower to 40, or the next change of opinion at 50 or more makes them friends again.
            SetOpinion(world, x, y, Math.Min(x.OpinionOf(y.Id), FriendBrokenCap));
            x.RelationTo(y.Id).Flags &= ~RelationFlags.Friend;
        }
        return Outcome.Done($"{a.FullName} and {b.FullName} are friends no longer.");
    }

    /// <summary>
    /// SocialSystem.Marry, keeping DynastySystem.Propose's hard rules (beings that cannot wed, both
    /// of age, not kin or sworn, one side free) and skipping its persuasion (regard, realm, terms).
    /// </summary>
    public static Outcome Wed(World world, Character a, Character b)
    {
        if (Wed(a, b))
            return Outcome.No($"{b.FullName} is already a dao companion of {a.FullName}.");
        if ((Beings.Cannot(a, Deed.Wed) ?? Beings.CannotBeWed(a) ?? Beings.CannotBeWed(b)) is { } cannot)
            return Outcome.No(cannot);
        if (a.AgeYears(world.Date) < AgeOfWedding || b.AgeYears(world.Date) < AgeOfWedding)
            return Outcome.No($"Both must be {AgeOfWedding} or older.");
        if (SocialSystem.AreKin(world, a, b))
            return Outcome.No($"{b.FullName} is kin{(SocialSystem.Sworn(a, b) ? " by oath" : "")}: that would be improper, now and always.");

        // Marry gives the second one its first side's companion; it must be free.
        if (!b.SpouseId.HasValue)
            SocialSystem.Marry(world, a, b);
        else if (!a.SpouseId.HasValue)
            SocialSystem.Marry(world, b, a);
        else
            return Outcome.No("Both already have a dao companion. Part one of them first.");
        return Outcome.Done($"{a.FullName} and {b.FullName} are now dao companions.");
    }

    /// <summary>DaoCompanions.Divorce, as the Relations tab's "End your bond as dao companions".</summary>
    public static Outcome Part(World world, Character a, Character b)
    {
        if (!Wed(a, b))
            return Outcome.No("They are not dao companions.");
        DaoCompanions.Divorce(world, a, b, a.FullName + " severs the bond of dao companions with " + b.FullName);
        return Outcome.Done($"{a.FullName} and {b.FullName} are dao companions no longer.");
    }

    public static Outcome MakeLovers(World world, Character a, Character b)
    {
        if (Has(a, b, RelationFlags.Lover) && Has(b, a, RelationFlags.Lover))
            return Outcome.No("They are lovers already.");
        if (SocialSystem.AreKin(world, a, b) && !Wed(a, b))
            return Outcome.No($"{b.FullName} is kin{(SocialSystem.Sworn(a, b) ? " by oath" : "")}: that would be improper.");
        a.RelationTo(b.Id).Flags |= RelationFlags.Lover;
        b.RelationTo(a.Id).Flags |= RelationFlags.Lover;
        return Outcome.Done($"{a.FullName} and {b.FullName} are lovers.");
    }

    public static Outcome BreakLovers(World world, Character a, Character b)
    {
        if (!Lovers(a, b))
            return Outcome.No("They are not lovers.");
        if (Wed(a, b))
            return Outcome.No("They are dao companions: part them instead.");
        if (Consorts(a, b))
            return Outcome.No("One is the other's consort: dismiss the consort instead.");
        a.RelationTo(b.Id).Flags &= ~RelationFlags.Lover;
        b.RelationTo(a.Id).Flags &= ~RelationFlags.Lover;
        return Outcome.Done($"{a.FullName} and {b.FullName} are lovers no longer.");
    }

    /// <summary>
    /// SocialSystem.MakeMasterDisciple, keeping the hard rules (beings that cannot teach or kneel,
    /// no one serves more than 3 masters, no master and disciple both ways) and skipping realm,
    /// regard and the disciple count. A second master makes the first ones feel slighted, as in the game.
    /// </summary>
    public static Outcome TakeDisciple(World world, Character master, Character disciple)
    {
        if (MasterOf(master, disciple))
            return Outcome.No($"{disciple.FullName} is already a disciple of {master.FullName}.");
        if (MasterOf(disciple, master))
            return Outcome.No($"{disciple.FullName} is {master.FullName}'s master: end that first.");
        if ((Beings.Cannot(master, Deed.TakeDisciple) ?? Beings.Cannot(disciple, Deed.KneelToMaster)) is { } cannot)
            return Outcome.No(cannot);
        if (Masters.Of(world, disciple).Count >= MostMasters)
            return Outcome.No($"No one serves more than {MostMasters} masters. {disciple.FullName} has {MostMasters}.");
        SocialSystem.MakeMasterDisciple(world, master, disciple);
        return Outcome.Done($"{disciple.FullName} is now the disciple of {master.FullName}.");
    }

    /// <summary>Masters.CastOut: the master's line, the disciple's ties and both marks.</summary>
    public static Outcome EndDiscipleship(World world, Character master, Character disciple)
    {
        if (!MasterOf(master, disciple))
            return Outcome.No($"{master.FullName} is not {disciple.FullName}'s master.");
        Masters.CastOut(world, master, disciple, $"{master.FullName} and {disciple.FullName} are master and disciple no longer");
        return Outcome.Done($"{master.FullName} and {disciple.FullName} are master and disciple no longer.");
    }

    /// <summary>The oath from Approaches ("sworn", accept): friends and sworn both ways, +10 each, in the chronicle.</summary>
    public static Outcome Swear(World world, Character a, Character b)
    {
        if (Sworn(a, b))
            return Outcome.No("They are sworn siblings already.");
        if (SocialSystem.AreFamily(a, b))
            return Outcome.No("They are family already.");
        if (Lovers(a, b))
            return Outcome.No("Lovers do not swear siblinghood. Break that first.");
        a.RelationTo(b.Id).Flags |= RelationFlags.Friend | RelationFlags.SwornSibling;
        b.RelationTo(a.Id).Flags |= RelationFlags.Friend | RelationFlags.SwornSibling;
        SocialSystem.ChangeMutual(a, b, 10);
        world.AddHistory(a.FullName + " and " + b.FullName + " swear brotherhood before heaven and earth.", LogCategory.Social, a.Id, alsoChronicle: true);
        return Outcome.Done($"{a.FullName} and {b.FullName} are sworn siblings.");
    }

    public static Outcome Unswear(World world, Character a, Character b)
    {
        if (!Sworn(a, b))
            return Outcome.No("They are not sworn siblings.");
        a.RelationTo(b.Id).Flags &= ~RelationFlags.SwornSibling;
        b.RelationTo(a.Id).Flags &= ~RelationFlags.SwornSibling;
        return Outcome.Done($"{a.FullName} and {b.FullName} are sworn siblings no longer.");
    }

    /// <summary>SocialSystem.MakeRivals: rivals both ways, -15 each.</summary>
    public static Outcome MakeRivals(World world, Character a, Character b)
    {
        if (Has(a, b, RelationFlags.Rival) && Has(b, a, RelationFlags.Rival))
            return Outcome.No("They are rivals already.");
        SocialSystem.MakeRivals(world, a, b);
        return Outcome.Done($"{a.FullName} and {b.FullName} are rivals.");
    }

    public static Outcome BreakRivals(World world, Character a, Character b)
    {
        if (!Rivals(a, b))
            return Outcome.No("They are not rivals.");
        a.RelationTo(b.Id).Flags &= ~RelationFlags.Rival;
        b.RelationTo(a.Id).Flags &= ~RelationFlags.Rival;
        return Outcome.Done($"{a.FullName} and {b.FullName} are rivals no longer.");
    }

    /// <summary>
    /// Grudges.Make (the enemy mark with its note, which a reload keeps), then opinion at most -60
    /// as SocialSystem.NameEnemy does. Enmity is one-sided: <paramref name="of"/> counts <paramref name="toward"/> an enemy.
    /// </summary>
    public static Outcome MakeEnemy(World world, Character of, Character toward)
    {
        if (Has(of, toward, RelationFlags.Enemy))
            return Outcome.No($"{of.FullName} counts {toward.FullName} an enemy already.");
        Grudges.Make(world, of, toward, Grudges.Hardened);
        SetOpinion(world, of, toward, Math.Min(of.OpinionOf(toward.Id), EnemyOpinion));
        return Outcome.Done($"{of.FullName} counts {toward.FullName} an enemy.");
    }

    /// <summary>As NameEnemy's "Let the enmity go": the mark is cleared; past grudges stay in the record.</summary>
    public static Outcome LetGo(World world, Character of, Character toward)
    {
        if (!Has(of, toward, RelationFlags.Enemy))
            return Outcome.No($"{of.FullName} does not count {toward.FullName} an enemy.");
        of.RelationTo(toward.Id).Flags &= ~RelationFlags.Enemy;
        return Outcome.Done($"{of.FullName} lets the enmity with {toward.FullName} go.");
    }

    /// <summary>Consorts.Dismiss, from whichever side rules.</summary>
    public static Outcome DismissConsort(World world, Character a, Character b)
    {
        (Character ruler, Character consort) = Cultivation.Sim.Social.Consorts.IsConsort(a, b) ? (a, b) : (b, a);
        if (!Cultivation.Sim.Social.Consorts.IsConsort(ruler, consort))
            return Outcome.No("Neither is the other's consort.");
        Cultivation.Sim.Social.Consorts.Dismiss(world, ruler, consort);
        return Outcome.Done($"{ruler.FullName} sends {consort.FullName} from their household.");
    }

    /// <summary>Breaks every bond that can be broken between them; blood family stays family.</summary>
    public static Outcome BreakAll(World world, Character a, Character b)
    {
        var broken = new List<string>();
        void Try(Func<Outcome> edit, string what)
        {
            if (edit().Ok)
                broken.Add(what);
        }
        if (Wed(a, b)) Try(() => Part(world, a, b), "dao companions");
        if (Consorts(a, b)) Try(() => DismissConsort(world, a, b), "consort");
        if (Lovers(a, b)) Try(() => BreakLovers(world, a, b), "lovers");
        if (MasterOf(a, b)) Try(() => EndDiscipleship(world, a, b), "master and disciple");
        if (MasterOf(b, a)) Try(() => EndDiscipleship(world, b, a), "master and disciple");
        if (Sworn(a, b)) Try(() => Unswear(world, a, b), "sworn siblings");
        if (Friends(a, b)) Try(() => BreakFriends(world, a, b), "friends");
        if (Rivals(a, b)) Try(() => BreakRivals(world, a, b), "rivals");
        if (Has(a, b, RelationFlags.Enemy)) Try(() => LetGo(world, a, b), "enmity");
        if (Has(b, a, RelationFlags.Enemy)) Try(() => LetGo(world, b, a), "enmity");
        return broken.Count == 0
            ? Outcome.No($"No bond between {a.FullName} and {b.FullName} to break.")
            : Outcome.Done($"Broken: {string.Join(", ", broken.Distinct())}.");
    }

    /// <summary>Breakable bonds between them, for enabling a row's "Break bonds".</summary>
    public static bool AnyBreakable(Character a, Character b) =>
        Wed(a, b) || Consorts(a, b) || Lovers(a, b) || MasterOf(a, b) || MasterOf(b, a) || Sworn(a, b)
        || Friends(a, b) || Rivals(a, b) || Either(a, b, RelationFlags.Enemy);

    // --- Everyone -----------------------------------------------------------------------------------

    /// <summary>Everyone living who knows <paramref name="t"/> and does not count them an enemy thinks at least 80 of them.</summary>
    public static int Admire(World world, Character t)
    {
        int n = 0;
        foreach (Character c in world.Living.ToList())
        {
            if (c.Id == t.Id || !c.Relations.TryGetValue(t.Id, out Relation? r) || r.Has(RelationFlags.Enemy) || r.Opinion >= Admired)
                continue;
            SetOpinion(world, c, t, Admired);
            n++;
        }
        return n;
    }

    /// <summary>Every enemy mark between <paramref name="t"/> and anyone, both ways, is cleared, and hatred eases to 0.</summary>
    public static int ForgetEnemies(World world, Character t)
    {
        int n = 0;
        foreach ((int id, Relation r) in t.Relations)
        {
            if (!r.Has(RelationFlags.Enemy))
                continue;
            r.Flags &= ~RelationFlags.Enemy;
            r.Opinion = Math.Max(r.Opinion, Neutral);
            n++;
        }
        foreach (Character c in world.Living.ToList())
        {
            if (c.Id == t.Id || !c.Relations.TryGetValue(t.Id, out Relation? r) || !r.Has(RelationFlags.Enemy))
                continue;
            r.Flags &= ~RelationFlags.Enemy;
            r.Opinion = Math.Max(r.Opinion, Neutral);
            n++;
        }
        return n;
    }

    private static (Character, Character)[] Sides(Character a, Character b) => new[] { (a, b), (b, a) };
}
