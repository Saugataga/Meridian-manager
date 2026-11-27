using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;

namespace HeavenDefier.Features;

/// <summary>
/// The two roads past Golden Immortal.
///
/// Defiance, the three bodies as one: Qi, Body and Soul each full at the peak of Golden Immortal
/// (Defiance.Ready/Full), and the breakthrough makes them one (CultivationSystem.Advance calls
/// Defiance.Unite when Defiance.Uniting). Unite deletes the separate Qi, Body and Soul states,
/// fuses their methods into one scripture and sets Path = United (Character.IsUnited). Realms:
/// Three as One, Unfettered, Limitless, Transcendent. It climbs by qi; every tribulation is three
/// trials, Heaven's Jealousy rises with each breakthrough and the heavens reckon every 500 years.
///
/// Faith, world cultivation: any one path full at the peak, the inner world grown to level 10
/// with 1,000 mortals (Faith.Ready). The breakthrough calls Faith.Begin: Character.Faithful. Realms:
/// World Bearer, World Emperor, World Sovereign, Dao Ancestor. Its realm stands on the path state
/// Faith.StateOf finds, and Faith.Carries stops qi there: Faith.Settle sets the stage from the
/// world's four measures instead. Heaven's tribulations strike the world.
///
/// What keeps them apart: Defiance.Uniting needs !Faithful, Faith.CannotBegin refuses IsUnited,
/// Faith.Ready and ChooseRoad refuse either, and Faith.Ahead answers one road. Both lines climb the
/// same MajorRealm ladder (World Bearer ranks with Three as One), and once united there is a single
/// CultivationState left (Character.StateOf maps all three treasures to it), so a united character
/// cannot hold a second, separate faith realm. Both flags can stand together on that one state:
/// Faith.StateOf then returns the united state, Ahead says Defiance (breakthroughs defy), and
/// without help the state is carried by faith (no qi, the stage set by the world).
///
/// Walk both roads (player only): on that one state the stage is the higher of what qi gathered and
/// what the world measures (Carries is false, Settle never lowers it), and stepping past Golden
/// Immortal on one road also takes the other if the character stands ready for it.
/// </summary>
[Feature]
internal static class RoadsFeature
{
    public const string BothFeature = "roads.both";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(HarmonyLib.Harmony h)
    {
        Type me = typeof(RoadsFeature);
        const string faith = "Cultivation.Sim.Cultivation.Faith";
        Hooks.Patch(h, BothFeature, $"{faith}:Carries", me, postfix: nameof(CarriesPostfix));
        Hooks.Patch(h, BothFeature, $"{faith}:Settle", me, prefix: nameof(SettlePrefix), postfix: nameof(SettlePostfix));
        Hooks.Patch(h, BothFeature, $"{faith}:Begin", me, postfix: nameof(BeginPostfix));
        Hooks.Patch(h, BothFeature, "Cultivation.Sim.Cultivation.Defiance:Unite", me, postfix: nameof(UnitePostfix));
    }

    /// <summary>The player, on both roads, with the switch on.</summary>
    private static bool Both(Character c) => S.WalkBothRoads && c.IsUnited && c.Faithful && HeavenDefierMod.IsPlayer(c);

    // --- Ongoing ---------------------------------------------------------------------------------

    /// <summary>A realm held on both roads still gathers qi.</summary>
    private static void CarriesPostfix(Character c, ref bool __result)
    {
        if (__result && Both(c))
            __result = false;
    }

    private sealed class Kept
    {
        public required CultivationState State;
        public int Stage;
        public double Qi;
        public double HiddenQi;
        public bool Notified;
    }

    private static void SettlePrefix(Character c, out Kept? __state)
    {
        __state = null;
        if (!Both(c) || Faith.StateOf(c) is not { } s)
            return;
        __state = new Kept { State = s, Stage = s.Stage, Qi = s.Qi, HiddenQi = s.HiddenQi, Notified = s.BottleneckNotified };
    }

    /// <summary>The world may lift the stage, never lower what qi already gathered.</summary>
    private static void SettlePostfix(Kept? __state)
    {
        if (__state == null)
            return;
        CultivationState s = __state.State;
        if (__state.Stage > s.Stage || (__state.Stage == s.Stage && __state.Qi > s.Qi))
        {
            s.Stage = __state.Stage;
            s.Qi = __state.Qi;
            s.BottleneckNotified = __state.Notified;
        }
        s.HiddenQi = Math.Max(s.HiddenQi, __state.HiddenQi);
    }

    /// <summary>Made a World Bearer: with the switch on, the three are made one too if they stand ready.</summary>
    private static void BeginPostfix(World world, Character c)
    {
        if (!S.WalkBothRoads || !HeavenDefierMod.IsPlayer(c) || c.IsUnited || !c.Faithful || CannotUniteKeeping(world, c) != null)
            return;
        UniteKeeping(world, c, tell: true);
    }

    /// <summary>Made Three as One: with the switch on, the world is taken up too if it stands ready.</summary>
    private static void UnitePostfix(World world, Character c)
    {
        if (!S.WalkBothRoads || !HeavenDefierMod.IsPlayer(c) || !c.IsUnited || c.Faithful || WorldNotReady(c) != null)
            return;
        Faith.Begin(world, c);
    }

    // --- Read-outs -------------------------------------------------------------------------------

    public const string DefianceName = "The three bodies as one";
    public const string FaithName = "World cultivation";

    public static bool PastGolden(Character c) => c.IsUnited || c.Faithful || Realms.PastGolden(c.Realm);

    /// <summary>The road or roads the character walks, in a line.</summary>
    public static string Walking(Character c)
    {
        string realm = c.RealmTitle;
        if (c.IsUnited && c.Faithful)
            return $"Both roads: {DefianceName.ToLowerInvariant()} and {FaithName.ToLowerInvariant()}, at {realm}.";
        if (c.IsUnited)
            return $"{DefianceName} (Defiance), at {realm}.";
        if (c.Faithful)
            return $"{FaithName} (Faith), at {realm}.";
        if (c.Realm < MajorRealm.GoldenImmortal)
            return $"Not yet at Golden Immortal ({realm}). The road forks there.";
        string chosen = c.Road switch
        {
            Road.Defiance => $"set on {DefianceName.ToLowerInvariant()}",
            Road.Faith => $"set on {FaithName.ToLowerInvariant()}",
            _ => "no road chosen",
        };
        Road ahead = Faith.Ahead(c);
        string next = ahead switch
        {
            Road.Defiance => $"the breakthrough would take {DefianceName.ToLowerInvariant()}",
            Road.Faith => $"the breakthrough would take {FaithName.ToLowerInvariant()}",
            _ => "ready for neither yet",
        };
        return $"At the fork, {realm}: {chosen}; {next}.";
    }

    /// <summary>Why the world is not ready to bear a realm, or null (Faith.Ready without its other tests).</summary>
    public static string? WorldNotReady(Character c)
    {
        if (c.InnerWorld is not { } iw)
            return "There is no inner world. Open one on the World Cultivation page.";
        var lacks = new List<string>();
        if (!InnerWorld.Maxed(c))
            lacks.Add($"it is level {InnerWorld.Level(c)} of 10");
        if (InnerWorld.People(iw) < Faith.PeopleNeeded)
            lacks.Add($"{InnerWorld.People(iw):N0} of {Faith.PeopleNeeded:N0} mortals live in it");
        return lacks.Count == 0 ? null : $"The {iw.Name} is not ready: {string.Join("; ", lacks)}. Grow it on the World Cultivation page.";
    }

    /// <summary>The three treasures the body walks, each at the peak (full) or already past it, each with a method.</summary>
    public static string? CannotUniteKeeping(World world, Character c)
    {
        if (c.IsUnited)
            return "The three are already one.";
        if (c.IsGhost || c.IsArtifactSpirit)
            return "Without a body of flesh the three cannot be made one.";
        List<CultivationPath> asked = Defiance.Asked(c);
        if (asked.Count == 0)
            return "The body walks none of the three treasures.";
        var lacks = new List<string>();
        foreach (CultivationPath p in asked)
        {
            CultivationState? s = c.StateOf(p);
            string name = Paths.Get(p).Name;
            if (s == null)
                lacks.Add($"{name} is not walked");
            else if (!Defiance.Full(s) && !Realms.PastGolden(s.Realm))
                lacks.Add($"{name} stands at {s.TitleOn(p)}");
            else if (!c.IsBeast && !CultivationSystem.HasMethod(world, c, p))
                lacks.Add($"{name} has no method");
        }
        return lacks.Count == 0 ? null : $"Each of the three must stand full at the peak of Golden Immortal: {string.Join("; ", lacks)}. See the Three Bodies page.";
    }

    // --- One-shot actions ------------------------------------------------------------------------

    /// <summary>
    /// Makes the three one for a character already on the faith road, keeping the realm the world
    /// carried them to: the game's Defiance.Unite (methods fused, the reckoning scheduled, the
    /// chronicle told), then the united state takes the faith realm's place, stage and hidden seal,
    /// and heaven's jealousy rises as for any defiant breakthrough.
    /// </summary>
    public static (bool Done, string Message) UniteKeeping(World world, Character c, bool tell = true)
    {
        if (CannotUniteKeeping(world, c) is { } why)
            return (false, why);
        CultivationState? kept = c.AllPaths.Select(p => p.State).Where(s => Realms.PastGolden(s.Realm))
            .OrderByDescending(s => s.Realm).ThenByDescending(s => s.Stage).FirstOrDefault();
        Defiance.Unite(world, c, tell);
        if (!c.IsUnited)
            return (false, "The three would not become one.");
        if (kept != null)
        {
            CultivationState u = c.Cultivation;
            u.Realm = kept.Realm;
            u.Stage = kept.Stage;
            u.Qi = kept.Qi;
            u.HiddenQi = kept.HiddenQi;
            u.Hidden = kept.Hidden;
            u.PressingHidden = kept.PressingHidden;
            u.BottleneckNotified = kept.BottleneckNotified;
            foreach ((MajorRealm realm, double q) in kept.Quality)
                if (Realms.PastGolden(realm))
                    u.Quality[realm] = q;
        }
        HeavensJealousy.OnBreakthrough(world, c);
        Faith.Settle(world, c);
        return (true, $"Qi, Body and Soul are one in {c.FullName}, who stands at {c.RealmTitle}.");
    }

    /// <summary>Takes up world cultivation for one already united: the game's Faith.Begin.</summary>
    public static (bool Done, string Message) BeginKeeping(World world, Character c)
    {
        if (c.Faithful)
            return (false, $"{c.FullName} already walks {FaithName.ToLowerInvariant()}.");
        if (!c.IsUnited)
            return (false, "Not yet past Golden Immortal: take the road by breaking through (below).");
        if (c.InnerWorld == null)
            return (false, "There is no inner world for a realm to stand on. Open one on the World Cultivation page.");
        Faith.Begin(world, c);
        return (true, $"The {c.InnerWorld.Name} lives, and {c.FullName}'s realm stands on it too.");
    }

    /// <summary>
    /// From the peak of Golden Immortal, breaks through onto the given road by the game's own
    /// breakthrough (no roll, no tribulation): the road is chosen as the game's own fork does, and
    /// the game's gates hold (the three full and a forged concept, or the world grown and peopled).
    /// </summary>
    public static (bool Done, string Message) TakeRoad(World world, Character c, Road road)
    {
        if (c.IsUnited || c.Faithful)
            return (false, "Already past the fork. To walk the other road too, use the action above.");
        CultivationState s = c.ActiveState;
        if (s.Realm != MajorRealm.GoldenImmortal)
            return (false, $"The road forks at the peak of Golden Immortal; {c.FullName} stands at {s.TitleOn(c.ActivePath)}.");
        if (road == Road.Defiance && c.FocusPath is { } focus && !Defiance.IsTreasure(focus))
            c.FocusPath = null;
        Faith.ChooseRoad(world, c, road);
        if (UpperRealm.CannotBreakThrough(world, c, MajorRealm.WorldBearer) is { } why)
            return (false, why);
        if (!Defiance.Full(c.ActiveState))
        {
            CultivationFeature.FillToPeak(world, c);
            Defiance.Refresh(c);
        }
        if (!c.ActiveState.AtBottleneck)
            return (false, road == Road.Defiance
                ? "The three do not all stand full at the peak. See the Three Bodies page."
                : "No path of theirs stands full at the peak.");
        return CultivationFeature.BreakThrough(world, c);
    }

    /// <summary>The next realm on the road already walked, by the game's own breakthrough (no roll, no tribulation).</summary>
    public static (bool Done, string Message) NextRealm(World world, Character c)
    {
        if (!c.IsUnited && !c.Faithful)
            return (false, "Not yet past Golden Immortal: take a road first.");
        if (!c.Alive)
            return (false, $"{c.FullName} is dead.");
        // The realm the road stands on: the united path, or the path faith carries.
        if (!c.IsUnited && Faith.StateOf(c) is { } carried && c.AllPaths.FirstOrDefault(p => ReferenceEquals(p.State, carried)) is { State: not null } on)
            c.FocusPath = on.Path == c.Path ? null : on.Path;
        if (Realms.IsMax(c.ActiveState.Realm))
            return (false, "The last realm of the road. There is nothing above.");
        return CultivationFeature.BreakThrough(world, c);
    }
}
