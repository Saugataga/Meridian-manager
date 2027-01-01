using System.Reflection;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Events;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// Rank in a sect or clan, contribution, and the faction's treasury.
///
/// The game's model: a sect and a clan are both a <see cref="Faction"/> (its Type tells which).
/// Each member carries one <see cref="FactionRank"/>; the top seat is the faction's LeaderId (rank
/// Leader), and a leader who stepped aside may sit above the ranks as its AncestorId. Every year
/// the game hands each member the rank their realm gives (FactionSystem.RankFor), except the
/// player in a sect that earns its ranks by trial. Contribution is the member's own; the
/// treasury's spirit stones are the faction's.
/// </summary>
[Feature]
internal static class StandingFeature
{
    /// <summary>A rank set here is a floor the yearly roll by realm does not go below.</summary>
    public const string KeepRankFeature = "standing.keep-rank";
    public const string FreeTrialsFeature = "standing.free-trials";
    public const string RateFeature = "standing.contribution-rate";
    public const string FreeExchangeFeature = "standing.free-exchange";

    /// <summary>The ranks offered on the page, lowest to highest.</summary>
    public static readonly FactionRank[] Ranks =
    {
        FactionRank.OuterDisciple, FactionRank.InnerDisciple, FactionRank.CoreDisciple,
        FactionRank.Elder, FactionRank.GrandElder, FactionRank.Leader,
    };

    private static Settings S => HeavenDefierMod.Settings;

    /// <summary>Where a set rank is remembered: in the character's own deeds, so it lives in the save.</summary>
    private static string PinKey(Faction f) => $"meridian_rank_{f.Id}";

    /// <summary>The methods that hand the player contribution (missions, donations, tournaments, wars, events...).</summary>
    private static readonly string[] Earnings =
    {
        "Cultivation.Sim.Factions.SectActions:Undertake",
        "Cultivation.Sim.Factions.SectActions:Donate",
        "Cultivation.Sim.Factions.SectLife:TournamentWin",
        "Cultivation.Sim.Factions.WarBattles:Resolve",
        "Cultivation.Sim.Factions.SectAssault:Fall",
        "Cultivation.Sim.Factions.ClanLife:OnMurder",
        "Cultivation.Sim.Professions.Scholarship:Donate",
        "Cultivation.Sim.Social.Challenges:Give",
        "Cultivation.Sim.Social.GoMatches:AfterSect",
        "Cultivation.Sim.Social.Ambitions:Expose",
        "Cultivation.Sim.Events.EventCatalog:Resolve",
        "Cultivation.Sim.Systems.PlayerActions:AfterCombat",
        // 0.14.16+: a great battle's merit, a blade laid in a house's hall, a far land's finds.
        "Cultivation.Sim.Factions.BattleAftermath:War",
        "Cultivation.Sim.Systems.Blades:LayDown",
        "Cultivation.Sim.Worlds.FarLands:Credit",
    };

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, KeepRankFeature, "Cultivation.Sim.Factions.FactionSystem:RankFor", typeof(StandingFeature), postfix: nameof(RankForPostfix));

        Hooks.Patch(harmony, FreeTrialsFeature, "Cultivation.Sim.Factions.SectRanks:CannotSeekPromotion", typeof(StandingFeature), prefix: nameof(CannotSeekPrefix));
        Hooks.Patch(harmony, FreeTrialsFeature, "Cultivation.Sim.Factions.SectRanks:CannotAskLeadership", typeof(StandingFeature), prefix: nameof(CannotAskPrefix));

        foreach (string target in Earnings)
            Hooks.Patch(harmony, RateFeature, target, typeof(StandingFeature), prefix: nameof(EarnPrefix), finalizer: nameof(EarnFinalizer));

        Hooks.Patch(harmony, FreeExchangeFeature, "Cultivation.Sim.Factions.FactionSystem:TreasuryPriceFor", typeof(StandingFeature), postfix: nameof(FreePostfix));
        Hooks.Patch(harmony, FreeExchangeFeature, "Cultivation.Sim.Factions.FactionSystem:LibraryCostFor", typeof(StandingFeature), postfix: nameof(FreePostfix));
    }

    // --- Read-out -------------------------------------------------------------------------------

    /// <summary>The sect or clan the character belongs to, if it still stands.</summary>
    public static Faction? FactionOf(World world, Character c) => world.FactionOf(c) is { Active: true } f ? f : null;

    public static string Kind(Faction f) => f.Type == FactionType.Clan ? "clan" : "sect";

    /// <summary>The character's seat as the game's Sect tab names it.</summary>
    public static string RankText(Faction f, Character c) =>
        f.AncestorId == c.Id && f.LeaderId != c.Id ? "Ancestor" : Faction.RankName(f.Type, c.Rank);

    // --- Rank -----------------------------------------------------------------------------------

    /// <summary>Sets the character's rank in their own sect or clan. The top seat goes through the game's succession.</summary>
    public static (bool Done, string Message) SetRank(World world, Character c, FactionRank rank)
    {
        if (FactionOf(world, c) is not { } f)
            return (false, $"{Name(world, c)} belong{S3(world, c)} to no sect or clan.");
        return SetRank(world, c, f, rank);
    }

    private static (bool Done, string Message) SetRank(World world, Character c, Faction f, FactionRank rank)
    {
        string title = Faction.RankName(f.Type, rank);
        if (rank == FactionRank.Leader)
        {
            if (f.LeaderId == c.Id)
                return (false, $"{Name(world, c)} already lead{S3(world, c)} the {f.Name}.");
            TakeLeadership(world, f, c);
            Unpin(c, f);
            return (true, $"{Is(world, c)} {title} of the {f.Name}.");
        }

        if (f.LeaderId == c.Id)
            return (false, $"{Name(world, c)} lead{S3(world, c)} the {f.Name}. Make someone else its {Faction.RankName(f.Type, FactionRank.Leader)} first; the old one steps aside as its ancestor.");
        if (f.AncestorId == c.Id)
            return (false, $"{Name(world, c)} {(world.IsPlayer(c) ? "are" : "is")} the {f.Name}'s ancestor, above every rank but its leader's.");

        FactionRank before = c.Rank;
        if (world.IsPlayer(c) && rank > before)
            SectRanks.Promote(world, c, f, rank, "by the elders' decree");
        else
        {
            c.Rank = rank;
            world.Note(c, $"{Is(world, c)} now {title} of the {f.Name}.", LogCategory.Social);
            if (rank >= FactionRank.Elder && rank > before)
                world.AddHistory($"{c.FullName} becomes {title} of the {f.Name}.", LogCategory.World, c.Id);
        }
        // A great sect gives one who declined office no seat above core disciple: taking this one is taking office.
        if (world.IsPlayer(c) && rank > FactionRank.CoreDisciple)
            c.DeclinesOffice = false;
        Pin(c, f, rank);
        return (true, $"{Is(world, c)} {title} of the {f.Name}.");
    }

    /// <summary>
    /// The game's own succession: the ancestor takes the seat back (Governance.Resume); a living
    /// leader hands it over and steps aside as ancestor (SectRanks.TakeSeat, as when a leader
    /// yields the seal); an empty seat is filled as FactionSystem.ChooseLeader fills it.
    /// </summary>
    private static void TakeLeadership(World world, Faction f, Character c)
    {
        if (f.AncestorId == c.Id)
        {
            Governance.Resume(world, c);
            return;
        }
        if (world.Find(f.LeaderId) is { Alive: true } old && old.Id != c.Id)
        {
            if (TakeSeat != null)
                TakeSeat.Invoke(null, new object[] { world, f, c, old, true });
            else
            {
                f.LeaderId = c.Id;
                c.Rank = FactionRank.Leader;
                old.Rank = FactionRank.GrandElder;
                f.AncestorId = old.Id;
                SocietyEvents.OnSuccession(world, f, c);
                Governance.OnSuccession(world, f, c);
                world.AddHistory($"{old.FullName} hands the leadership of the {f.Name} to {c.FullName}.", LogCategory.World, c.Id, alsoChronicle: true);
            }
            return;
        }
        string title = Faction.RankName(f.Type, FactionRank.Leader);
        f.LeaderId = c.Id;
        c.Rank = FactionRank.Leader;
        News.Hear(world, c, $"has become {title} of the {f.Name}.");
        SocietyEvents.OnSuccession(world, f, c);
        Governance.OnSuccession(world, f, c);
        world.AddHistory($"{c.FullName} ({c.RealmTitle}) becomes {title} of the {f.Name}.", LogCategory.World, c.Id, world.Player?.FactionId == f.Id);
    }

    private static readonly MethodInfo? TakeSeat = AccessTools.Method(typeof(SectRanks), "TakeSeat");

    private static void Pin(Character c, Faction f, FactionRank rank) => c.Deeds[PinKey(f)] = (int)rank;

    private static void Unpin(Character c, Faction f) => c.Deeds.Remove(PinKey(f));

    /// <summary>The yearly roll by realm never puts a member below the rank set here.</summary>
    private static void RankForPostfix(Faction f, Character c, ref FactionRank __result)
    {
        if (__result == FactionRank.Leader || f.LeaderId == c.Id)
            return;
        if (c.Deeds.TryGetValue(PinKey(f), out int pinned) && pinned > (int)__result && pinned < (int)FactionRank.Leader)
            __result = (FactionRank)pinned;
    }

    // --- Join -----------------------------------------------------------------------------------

    /// <summary>Joins the faction through the game's join (leaving any other), then takes the chosen rank.</summary>
    public static (bool Done, string Message) Join(World world, Character c, Faction f, FactionRank rank)
    {
        if (!f.Active)
            return (false, $"The {f.Name} is no more.");
        if (c.FactionId == f.Id)
            return SetRank(world, c, f, rank);

        // The game's Leave clears a leader's seat but not an ancestor's: clear it too.
        if (FactionOf(world, c) is { } old && old.AncestorId == c.Id)
            old.AncestorId = null;
        FactionSystem.Join(world, c, f);
        if (c.FactionId != f.Id)
            return (false, $"{Name(world, c)} could not join the {f.Name}.");
        Unpin(c, f);
        if (c.Rank == rank)
            return (true, $"{Name(world, c)} join{S3(world, c)} the {f.Name} as {Faction.RankName(f.Type, rank)}.");
        (bool _, string message) = SetRank(world, c, f, rank);
        return (true, $"{Name(world, c)} join{S3(world, c)} the {f.Name}. {message}");
    }

    /// <summary>Every standing sect and clan but the character's own, the great and prestigious first.</summary>
    public static IEnumerable<Faction> Joinable(World world, Character c) =>
        world.Factions.Values
            .Where(f => f.Active && f.Id != c.FactionId)
            .OrderByDescending(f => f.GreatTier)
            .ThenByDescending(f => f.Prestige)
            .ThenBy(f => f.Name);

    public static string Describe(World world, Faction f)
    {
        Character? leader = world.Find(f.LeaderId);
        string led = leader is { Alive: true } ? $"led by {leader.FullName} ({leader.RealmTitle})" : "no leader";
        return $"{(f.Type == FactionType.Clan ? "Clan" : "Sect")}, {world.Members(f.Id).Count()} members, {led}, prestige {f.Prestige}, treasury {f.SpiritStones:N0} stones.";
    }

    // --- Treasury -------------------------------------------------------------------------------

    /// <summary>Sets the treasury's spirit stones the way the game brings stones in from outside, so a closed world's ledger stays true.</summary>
    public static void SetTreasury(World world, Faction f, long stones) => Ledger.SetFromOutside(world, f, Math.Max(0, stones));

    // --- Rank trials (player only) --------------------------------------------------------------

    /// <summary>The game's checks for a rank trial, without the realm and the standing.</summary>
    private static bool CannotSeekPrefix(World world, Character p, ref string? __result)
    {
        if (!S.FreeRankTrials || !world.IsPlayer(p))
            return true;
        Faction? f = world.FactionOf(p);
        if (f == null || !SectRanks.Earned(f) || p.Rank == FactionRank.Leader || f.AncestorId == p.Id || SectRanks.Next(p.Rank) is not { } next)
            return true; // the game's own answers
        if (!FactionSystem.AtSeat(world, f, p)) // the home, or the house's seat above the clouds
            __result = "The Hall of Trials is " + FactionSystem.SeatWords(world, f, p) + ".";
        else if (p.Deeds.TryGetValue($"rank_trial_{f.Id}", out int year) && world.Date.Year - year < 1)
            __result = "You failed a trial this year: the hall will not test you again until next year.";
        else
        {
            int fee = SectRanks.Requirement(next).Fee;
            __result = p.Contribution < fee ? $"The trial asks an offering of {fee} contribution (you have {p.Contribution})." : null;
        }
        return false;
    }

    /// <summary>The game's checks for asking the leader for the seat, without the standing.</summary>
    private static bool CannotAskPrefix(World world, Character p, ref string? __result)
    {
        if (!S.FreeRankTrials || !world.IsPlayer(p))
            return true;
        Faction? f = world.FactionOf(p);
        // Since 0.13.91 clans may ask too, and one below Elder who outmatches the leader.
        if (f == null || f.LeaderId == p.Id
            || world.Find(f.LeaderId) is not { Alive: true } leader || world.IsPlayer(leader)
            || (p.Rank < FactionRank.Elder && !SectRanks.Outmatches(world, p, leader)))
            return true;
        if (!FactionSystem.AtSeat(world, f, p))
            __result = "Ask for an audience " + FactionSystem.SeatWords(world, f, p) + ".";
        else if (p.Deeds.TryGetValue($"rank_leader_{f.Id}", out int year) && world.Date.Year - year < 3)
            __result = $"You asked in year {year}: wait until year {year + 3} before asking again.";
        else
            __result = null;
        return false;
    }

    // --- Contribution earned (player only) ------------------------------------------------------

    [ThreadStatic] private static int depth;

    private static void EarnPrefix(out (Character? Player, long Before) __state)
    {
        depth++;
        Character? p = depth == 1 && S.ContributionRate > 1 ? Game.Player : null;
        __state = (p, p?.Contribution ?? 0);
    }

    private static void EarnFinalizer((Character? Player, long Before) __state)
    {
        depth--;
        if (__state.Player is not { } p || !ReferenceEquals(p, Game.Player))
            return;
        long gained = p.Contribution - __state.Before;
        if (gained <= 0)
            return;
        long extra = (long)Math.Round(gained * (S.ContributionRate - 1));
        p.Contribution = p.Contribution > long.MaxValue - extra ? long.MaxValue : p.Contribution + extra;
    }

    // --- Free exchange (player only) ------------------------------------------------------------

    private static void FreePostfix(Character c, ref int __result)
    {
        if (S.FreeSectExchange && HeavenDefierMod.IsPlayer(c))
            __result = 0;
    }

    // --- Wording --------------------------------------------------------------------------------

    private static string Name(World world, Character c) => world.IsPlayer(c) ? "You" : c.FullName;

    private static string Is(World world, Character c) => world.IsPlayer(c) ? "You are" : $"{c.FullName} is";

    private static string S3(World world, Character c) => world.IsPlayer(c) ? "" : "s";
}
