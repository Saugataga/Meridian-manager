using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Social;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// The Upper Realm: the world above the clouds.
///
/// It does not exist until someone first climbs into it: UpperRealm.Enter calls Ensure, which
/// generates its regions, immortal sects, ancients and world gates, and brings back everyone who
/// ascended before it existed (they "left the world" with Ascension.Ascend and wait in
/// World.AscendedIds). The player climbs at the peak of Deity Transformation through the
/// Ascension Tribulation (Ascension.Offered, Begin, then Complete(survived, continueAbove)).
/// NPCs try it in Ascension.Yearly. Once above, True Immortal and beyond open
/// (UpperRealm.CannotBreakThrough refuses them below the clouds).
///
/// Going down: only the world's maker walks below as an immortal (Genesis.Descend); everyone else
/// sends avatars. An ascended player found below on load is drawn back up (SaveSystem). NPCs found
/// below who don't belong above are pressed down to Deity Transformation (UpperRealm.Borders,
/// PressDown); Borders never touches the player.
///
/// Ongoing (player only): the Ascension Tribulation never refuses you, and crossing into another
/// world needs no gate (WorldTravel.Way).
/// </summary>
[Feature]
internal static class UpperRealmFeature
{
    public const string SureAscensionFeature = "upper.sure-ascension";
    public const string FreeCrossingFeature = "upper.free-crossing";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(HarmonyLib.Harmony h)
    {
        Type me = typeof(UpperRealmFeature);
        Hooks.Patch(h, SureAscensionFeature, "Cultivation.Sim.Systems.Ascension:Complete", me, prefix: nameof(CompletePrefix));
        Hooks.Patch(h, FreeCrossingFeature, "Cultivation.Sim.Systems.WorldTravel:Way", me, postfix: nameof(WayPostfix));
    }

    // --- Ongoing ---------------------------------------------------------------------------------

    /// <summary>
    /// A lost Ascension Tribulation (the bolts, or the disfavour trials before them) is turned into
    /// a won one. The player had no chance to choose, so they climb on into the Upper Realm rather
    /// than let their legend end.
    /// </summary>
    private static void CompletePrefix(Character c, ref bool survived, ref bool continueAbove)
    {
        if (survived || !S.SureAscension || !HeavenDefierMod.IsPlayer(c))
            return;
        survived = true;
        continueAbove = true;
    }

    /// <summary>
    /// The way between worlds: "gate" anywhere, so the crossing costs no qi. The game's other rules
    /// stand: Foundation Building at least, not from a secret realm or an avatar, and an ascended
    /// one must cross from above.
    /// </summary>
    private static void WayPostfix(Character c, ref string? __result)
    {
        if (S.FreeCrossing && HeavenDefierMod.IsPlayer(c))
            __result = "gate";
    }

    // --- Read-outs -------------------------------------------------------------------------------

    /// <summary>"Above the clouds, at Cloudharbour in the Sea of Clouds." and the like.</summary>
    public static string WhereNow(World world, Character c)
    {
        if (world.Map.Locations.Count == 0)
            return "";
        Location here = world.LocationOf(c);
        string place = $"{here.Name}, {world.Map.RegionOf(here).Name}";
        if (c.AvatarControl != null)
            return $"Walking the world below in an avatar, at {place}.";
        return UpperRealm.Above(world, c) ? $"Above the clouds, at {place}." : $"Below the clouds, at {place}.";
    }

    /// <summary>What stands between the character and the next step up, in the game's own words.</summary>
    public static string Road(World world, Character c)
    {
        if (!c.Alive)
            return $"{c.FullName} is dead.";
        if (UpperRealm.Above(world, c))
        {
            CultivationState s = c.ActiveState;
            if (Realms.IsMax(s.Realm))
                return "The peak of the path. There is no realm above.";
            string? why = UpperRealm.CannotBreakThrough(world, c, s.Realm + 1);
            string next = Realms.Get(s.Realm + 1).Name;
            return why == null ? $"Nothing bars the way to {next}." : $"Toward {next}: {why}";
        }
        if (Ascension.ReturnsAbove(world, c))
            return "An immortal standing below. The heavens will let them back up without a tribulation.";
        string? cannot = Ascension.CannotAttempt(c);
        if (cannot != null)
            return cannot;
        int level = HeavenlyDisfavour.Level(c);
        int bolts = Ascension.Bolts + HeavenlyDisfavour.ExtraBolts(level);
        return $"Ready to challenge the heavens: the Ascension Tribulation, {bolts} bolts.";
    }

    // --- One-shot actions ------------------------------------------------------------------------

    /// <summary>Why the character can't be carried up now, or null.</summary>
    public static string? CannotAscend(World world, Character c)
    {
        if (!c.Alive)
            return $"{c.FullName} is dead.";
        if (c.AvatarControl != null)
            return "Return to your main body first.";
        if (UpperRealm.Above(world, c))
            return "Already above the clouds.";
        if (c.IsBeast)
            return "Beasts do not climb the golden staircase.";
        if (c.Visitor)
            return "A visitor from another world: these heavens are not theirs to climb.";
        if (c.InInnerWorld || c.InnerWorldOf.HasValue)
            return "Step out of the inner world first.";
        if ((world.IsPlayer(c) && world.Expedition != null) || SecretRealms.Inside(world, c))
            return "Not from inside a secret realm.";
        // A world capped below True Immortal holds everyone to its cap yearly and on load (0.14.8).
        return WorldLimits.UpperClosed(world);
    }

    /// <summary>
    /// Into the Upper Realm by the game's own path, no tribulation. One who already ascended (an
    /// immortal standing below) climbs back as the game's "Above the Clouds" does. Anyone else
    /// ascends as after a won tribulation (Ascension.Complete, continuing above): the realm opens
    /// if it hadn't, sect and family below are seen to, the chronicle records it. Below Deity
    /// Transformation, they are first raised to its peak, as the game's own shortcuts do: the
    /// heavens bear no one lower.
    /// </summary>
    public static (bool Done, string Message) Ascend(World world, Character c)
    {
        if (CannotAscend(world, c) is { } why)
            return (false, why);

        bool player = world.IsPlayer(c);
        if (player && Ascension.ReturnsAbove(world, c))
            return (true, Ascension.ReturnAbove(world, c));
        if (!player && c.Ascended)
        {
            UpperRealm.Enter(world, c);
            Ascension.LeaveBelow(world, c);
            return (true, $"{c.FullName} climbs back above the clouds.");
        }

        if (c.Realm < MajorRealm.DeityTransformation && c.Cultivation.Realm < MajorRealm.DeityTransformation)
        {
            c.Cultivation.Realm = MajorRealm.DeityTransformation;
            c.Cultivation.Stage = c.Cultivation.Info.Stages;
        }
        return (true, Ascension.Complete(world, c, survived: true, continueAbove: true));
    }

    /// <summary>The world's maker walks down through the clouds (Genesis.Descend). No one else may.</summary>
    public static string? CannotDescend(World world, Character c) =>
        world.IsPlayer(c) ? Genesis.CannotDescend(world, c) : "Only this world's maker may walk below the clouds as an immortal; others send avatars.";

    public static string Descend(World world, Character c) => Genesis.Descend(world, c);

    /// <summary>A place a character can be sent to: a sect, clan or immortal sect's seat.</summary>
    internal sealed record Seat(int LocationId, string Name, string Note);

    /// <summary>
    /// The seats the character can reach in the world they stand in (UpperRealm.GoToSeat refuses
    /// any across the clouds): their own houses first, then the immortal sects, then the most
    /// prestigious factions.
    /// </summary>
    public static List<Seat> Seats(World world, Character c)
    {
        var seats = new List<Seat>();
        if (world.Map.Locations.Count == 0 || c.InnerWorldOf.HasValue)
            return seats;
        Location from = InnerWorld.Outside(world, world.LocationOf(c));
        var seen = new HashSet<int> { c.LocationId };

        void Add(int id, string name, string note)
        {
            if (id < 0 || id >= world.Map.Locations.Count || !seen.Add(id) || !UpperRealm.SameWorld(world, from, world.Map.Get(id)))
                return;
            seats.Add(new Seat(id, name, note));
        }

        string Where(int id) => world.Map.Get(id).Name;

        foreach (int? fid in new[] { c.FactionId, c.ClanId, c.AncestralClanId })
            if (fid is int id && world.Factions.GetValueOrDefault(id) is { Active: true } f)
                Add(f.HomeLocationId, f.Name, $"yours, at {Where(f.HomeLocationId)}");
        if (ImmortalSects.Of(world, c) is { } own)
            Add(own.LocationId, own.Name, $"yours, at {Where(own.LocationId)}");

        foreach (ImmortalSect s in world.ImmortalSects.OrderByDescending(s => s.Prestige))
            Add(s.LocationId, s.Name, $"immortal sect, {Where(s.LocationId)}");

        foreach (Faction f in world.Factions.Values.Where(f => f.Active).OrderByDescending(f => f.Prestige).Take(40))
        {
            if (seats.Count >= 24)
                break;
            Add(f.HomeLocationId, f.Name, $"{f.Type.ToString().ToLowerInvariant()}, {Where(f.HomeLocationId)}");
        }
        return seats;
    }

    /// <summary>Straight to a seat by UpperRealm.GoToSeat; the player's companions follow.</summary>
    public static (bool Done, string Message) GoToSeat(World world, Character c, int seatId)
    {
        if (!c.Alive)
            return (false, $"{c.FullName} is dead.");
        if (c.AvatarControl != null)
            return (false, "Return to your main body first.");
        if ((world.IsPlayer(c) && world.Expedition != null) || SecretRealms.Inside(world, c))
            return (false, "Not from inside a secret realm.");
        if (!UpperRealm.GoToSeat(world, c, seatId))
            return (false, "The clouds lie between: that seat is in another world.");
        if (world.IsPlayer(c))
            Companions.Follow(world, c);
        return (true, $"{c.FullName} stands at {world.Map.Get(seatId).Name}.");
    }
}
