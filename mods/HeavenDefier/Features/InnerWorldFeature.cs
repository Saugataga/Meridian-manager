using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Items;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// The inner world (Cultivation.Sim.Systems.InnerWorld). A character's world is
/// Character.InnerWorld (an InnerWorldState): opened by InnerWorld.Open from Deity Transformation
/// with 30 insight into the Dao of Space (a year of seclusion), or given whole to a faithful
/// cultivator past Golden Immortal (Faith.Endow). Its level is the Dao of Space (1-5), what it was
/// fed (Growth, up to 4 more) and True Immortal (1 more); it has one land per level, two more per
/// faithful realm (LandsOf), added by SettleLands.
///
/// Each year (InnerWorld.Yearly) it bears materials (Grow) and TendYear runs the lands: phases flow
/// and settle, qi moves a tenth of the way toward QiToward (QiCap less how far apart the phases
/// stand), plants, herds and hunters follow one another, people grow 3% of the way to PeopleCap,
/// veins pay spirit stones, a land more than half apart may suffer a disaster
/// (Faith.DisasterFactor), and a world balanced above 60% deepens its era by EraGain. The era lifts
/// every land's qi cap and the people it feeds; for a faithful cultivator land qi, laws, people and
/// eras are the realm itself (Faith.Settle). The player tends it with Pour, Sow, Stock, Ward, Feed
/// and Settle (people), each of which takes from the bag through Inventory.Take.
/// </summary>
[Feature]
internal static class InnerWorldFeature
{
    public const string QiPaceFeature = "inner.qi-pace";
    public const string PeoplePaceFeature = "inner.people-pace";
    public const string EraPaceFeature = "inner.era-pace";
    public const string CalmFeature = "inner.no-disasters";
    public const string KeepTendingFeature = "inner.keep-tending";
    public const string KeepFeedingFeature = "inner.keep-feeding";
    public const string NoCapFeature = "inner.no-pour-cap";
    public const string ShapingFeature = "inner.free-shaping";

    private const string Iw = "Cultivation.Sim.Systems.InnerWorld";

    /// <summary>InnerWorld.TendYear moves qi this share of the way each year.</summary>
    private const double QiStep = 0.1;

    /// <summary>InnerWorld.Amount: the most one pour, sowing or stocking adds.</summary>
    public const double PourCap = 40;

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(HarmonyLib.Harmony h)
    {
        Type me = typeof(InnerWorldFeature);
        // Two patches on TendYear, each in its own class: Harmony shares __state per declaring class.
        Hooks.Patch(h, QiPaceFeature, $"{Iw}:TendYear", typeof(QiPace), prefix: nameof(QiPace.Before), postfix: nameof(QiPace.After));
        Hooks.Patch(h, PeoplePaceFeature, $"{Iw}:TendYear", typeof(PeoplePace), prefix: nameof(PeoplePace.Before), postfix: nameof(PeoplePace.After));
        Hooks.Patch(h, EraPaceFeature, $"{Iw}:EraGain", me, postfix: nameof(EraGainPostfix));
        Hooks.Patch(h, CalmFeature, "Cultivation.Sim.Cultivation.Faith:DisasterFactor", me, postfix: nameof(DisasterFactorPostfix));

        foreach (string m in new[] { "Pour", "Sow", "Stock" })
        {
            Hooks.Patch(h, KeepTendingFeature, $"{Iw}:{m}", me, prefix: nameof(KeepBefore), postfix: nameof(KeepAfter));
            Hooks.Patch(h, NoCapFeature, $"{Iw}:{m}", me, prefix: nameof(UncappedBefore), finalizer: nameof(UncappedAfter));
        }
        Hooks.Patch(h, KeepTendingFeature, $"{Iw}:Ward", me, prefix: nameof(KeepDiskBefore), postfix: nameof(KeepAfter));
        Hooks.Patch(h, KeepFeedingFeature, $"{Iw}:Feed", me, prefix: nameof(KeepBefore), postfix: nameof(KeepAfter));
        Hooks.Patch(h, NoCapFeature, $"{Iw}:Amount", me, postfix: nameof(AmountPostfix));

        Hooks.Patch(h, ShapingFeature, $"{Iw}:Settlers", me, postfix: nameof(SettlersPostfix));
        Hooks.Patch(h, ShapingFeature, $"{Iw}:Settle", me, prefix: nameof(SettleBefore), postfix: nameof(SettleAfter));
    }

    private static bool IsPlayersWorld(InnerWorldState? iw) => iw != null && ReferenceEquals(iw, Game.Player?.InnerWorld);

    // --- Qi and people pace -----------------------------------------------------------------------

    private static class QiPace
    {
        internal static void Before(Character owner, out Dictionary<WorldLand, double>? __state)
        {
            __state = null;
            if (S.InnerQiPace > 1 && HeavenDefierMod.IsPlayer(owner) && owner.InnerWorld is { } iw)
                __state = iw.Lands.ToDictionary(l => l, l => l.Qi);
        }

        /// <summary>
        /// The game moved qi a tenth of the way to where it is headed (qi1 = qi0 + (T - qi0) * 0.1).
        /// Multiplying that step by N, never past T: qi0 + (qi1 - qi0) * min(N, 10).
        /// Only rises are hastened; a land losing qi loses it at the game's pace.
        /// </summary>
        internal static void After(Dictionary<WorldLand, double>? __state)
        {
            if (__state == null)
                return;
            double n = Math.Min(S.InnerQiPace, 1 / QiStep);
            foreach ((WorldLand land, double before) in __state)
                if (land.Qi > before)
                    land.Qi = before + (land.Qi - before) * n;
        }
    }

    private static class PeoplePace
    {
        internal static void Before(Character owner, out Dictionary<WorldLand, long>? __state)
        {
            __state = null;
            if (S.InnerPeoplePace > 1 && HeavenDefierMod.IsPlayer(owner) && owner.InnerWorld is { } iw)
                __state = iw.Lands.ToDictionary(l => l, l => l.People);
        }

        /// <summary>A land that grew this year grows N times as much, never past what it feeds.</summary>
        internal static void After(Character owner, Dictionary<WorldLand, long>? __state)
        {
            if (__state == null || owner.InnerWorld is not { } iw)
                return;
            foreach ((WorldLand land, long before) in __state)
            {
                if (before <= 0 || land.People <= before)
                    continue;
                long cap = (long)InnerWorld.PeopleCap(iw, land);
                double grown = before + (land.People - before) * S.InnerPeoplePace;
                land.People = Math.Max(land.People, (long)Math.Min(cap, grown));
            }
        }
    }

    private static void EraGainPostfix(InnerWorldState iw, ref double __result)
    {
        if (__result > 0 && S.InnerEraPace > 1 && IsPlayersWorld(iw))
            __result *= S.InnerEraPace;
    }

    private static void DisasterFactorPostfix(InnerWorldState iw, ref double __result)
    {
        if (S.InnerNoDisasters && IsPlayersWorld(iw))
            __result = 0;
    }

    // --- Keeping what is given --------------------------------------------------------------------

    /// <summary>The stack as it stood before the game took from it, to put back afterwards.</summary>
    internal sealed record Kept(List<Item> Bag, Item Item, int Index, int Count);

    private static Kept? Keep(Character c, Item item, bool wanted)
    {
        if (!wanted || !HeavenDefierMod.IsPlayer(c) || item == null || !c.Inventory.Contains(item))
            return null;
        return new Kept(c.Inventory, item, c.Inventory.IndexOf(item), item.Count);
    }

    private static bool WantKeep(System.Reflection.MethodBase m) =>
        m.Name == "Feed" ? S.InnerKeepFeeding : S.InnerKeepTending;

    private static void KeepBefore(System.Reflection.MethodBase __originalMethod, Character c, Item item, out Kept? __state) =>
        __state = Keep(c, item, WantKeep(__originalMethod));

    private static void KeepDiskBefore(Character c, Item disk, out Kept? __state) =>
        __state = Keep(c, disk, S.InnerKeepTending);

    /// <summary>
    /// Inventory.Take either lowered the stack's count or, taking all of it, removed the stack
    /// itself from the bag. Pour, Sow, Stock, Ward and Feed only read what was taken (its worth,
    /// name, element), so putting the stack back as it was leaves nothing behind.
    /// </summary>
    private static void KeepAfter(Kept? __state)
    {
        if (__state == null)
            return;
        (List<Item> bag, Item item, int index, int count) = __state;
        if (!bag.Contains(item))
            bag.Insert(Math.Clamp(index, 0, bag.Count), item);
        item.Count = count;
    }

    // --- No cap on one pour -----------------------------------------------------------------------

    [ThreadStatic] private static bool uncapped;

    private static void UncappedBefore(Character c) => uncapped = S.InnerNoPourCap && HeavenDefierMod.IsPlayer(c);

    private static Exception? UncappedAfter(Exception? __exception)
    {
        uncapped = false;
        return __exception;
    }

    /// <summary>InnerWorld.Amount is min(40, perRoot * sqrt(worth)): the same without the 40.</summary>
    private static void AmountPostfix(Item taken, double perRoot, ref double __result)
    {
        if (uncapped)
            __result = perRoot * Math.Sqrt(InnerWorld.Worth(taken));
    }

    // --- Shaping a people freely ------------------------------------------------------------------

    /// <summary>
    /// Settlers answers how many a source gives and why not. For the player shaping a people from
    /// Golden Immortal (the game's own gate), the yearly wait and the years left no longer refuse.
    /// </summary>
    private static void SettlersPostfix(Character c, InnerWorld.SettlerSource source, ref (long Count, string? Why) __result)
    {
        if (S.InnerFreeShaping && source == InnerWorld.SettlerSource.Shaped && __result.Why != null
            && HeavenDefierMod.IsPlayer(c) && c.Realm >= MajorRealm.GoldenImmortal)
            __result = (InnerWorld.ShapedAtOnce, null);
    }

    private static void SettleBefore(Character c, InnerWorld.SettlerSource source, out int? __state) =>
        __state = S.InnerFreeShaping && source == InnerWorld.SettlerSource.Shaped && HeavenDefierMod.IsPlayer(c)
            ? c.BonusLifespan : null;

    /// <summary>Settle took its years of life from BonusLifespan: give them back.</summary>
    private static void SettleAfter(Character c, int? __state)
    {
        if (__state is int before && c.BonusLifespan < before)
            c.BonusLifespan = before;
    }

    // --- One-shot edits (any character) -----------------------------------------------------------

    /// <summary>
    /// Opens an inner world as InnerWorld.Open does (same name, date and chronicle line), without
    /// its year of seclusion or its gate; then lays out the lands its level allows.
    /// </summary>
    public static string Open(World w, Character c)
    {
        if (c.InnerWorld != null)
            return $"The {c.InnerWorld.Name} is already open.";
        string surname = string.IsNullOrEmpty(c.Surname) ? c.GivenName : c.Surname;
        c.InnerWorld = new InnerWorldState { Name = surname + " Inner World", Opened = w.Date };
        w.AddHistory(c.FullName + " folds a world into their own being: the " + c.InnerWorld.Name + ".", LogCategory.Cultivation, c.Id, alsoChronicle: true);
        Settled(w, c);
        return $"The {c.InnerWorld.Name} is born (level {InnerWorld.Level(c)}, {c.InnerWorld.Lands.Count} land{(c.InnerWorld.Lands.Count == 1 ? "" : "s")}).";
    }

    /// <summary>After any change: lands its level allows, places for them if the world has been
    /// entered, and a faithful realm re-measured, as the game's own actions do.</summary>
    private static void Settled(World w, Character c)
    {
        InnerWorld.SettleLands(c);
        InnerWorld.EnsurePlaces(w, c);
        Faith.Settle(w, c);
    }

    /// <summary>Adds the lands its level allows but it has not laid out yet. Returns how many.</summary>
    public static int SettleLands(World w, Character c)
    {
        int before = c.InnerWorld!.Lands.Count;
        Settled(w, c);
        return c.InnerWorld.Lands.Count - before;
    }

    /// <summary>Fed to the last growth step (what Faith.Endow does), then the new lands laid out.</summary>
    public static int GrowFull(World w, Character c)
    {
        InnerWorldState iw = c.InnerWorld!;
        int before = InnerWorld.Level(c);
        iw.Growth = Math.Max(iw.Growth, InnerWorld.GrowthSteps[^1]);
        Settled(w, c);
        return InnerWorld.Level(c) - before;
    }

    public static void FillQi(World w, Character c)
    {
        InnerWorldState iw = c.InnerWorld!;
        foreach (WorldLand land in iw.Lands)
            land.Qi = Math.Max(land.Qi, InnerWorld.QiCap(iw, land));
        Settled(w, c);
    }

    /// <summary>Plants to what the land grows, herds to eight tenths of its plants, hunters to half its
    /// herds: where TendYear settles them. Only raises.</summary>
    public static void FillWilds(World w, Character c)
    {
        InnerWorldState iw = c.InnerWorld!;
        foreach (WorldLand land in iw.Lands)
        {
            if (land.Plants <= 0)
                land.Plants = 1; // Outlook gives where plants head only if some grow.
            land.Plants = Math.Clamp(Math.Max(land.Plants, InnerWorld.Outlook(iw, land).PlantsToward), 0, 100);
            land.Grazers = Math.Clamp(Math.Max(land.Grazers, land.Plants * 0.8), 0, 100);
            land.Hunters = Math.Clamp(Math.Max(land.Hunters, land.Grazers * 0.5), 0, 100);
        }
        Settled(w, c);
    }

    /// <summary>Every land's people raised to what it feeds. Returns how many were added.</summary>
    public static long FillPeople(World w, Character c)
    {
        InnerWorldState iw = c.InnerWorld!;
        long added = 0;
        foreach (WorldLand land in iw.Lands)
        {
            long cap = (long)InnerWorld.PeopleCap(iw, land);
            if (land.People < cap)
            {
                added += cap - land.People;
                land.People = cap;
            }
        }
        Settled(w, c);
        return added;
    }

    /// <summary>Each land's five phases drawn to their own average (the game's Bless evens them a
    /// fifth of the way), and plants raised to 10 where they are lower, so every land counts whole.</summary>
    public static void Balance(World w, Character c)
    {
        foreach (WorldLand land in c.InnerWorld!.Lands)
        {
            double mean = land.Phases.Average();
            for (int i = 0; i < land.Phases.Length; i++)
                land.Phases[i] = mean;
            land.Plants = Math.Max(land.Plants, 10);
        }
        Settled(w, c);
    }

    public static void NextEra(World w, Character c)
    {
        InnerWorldState iw = c.InnerWorld!;
        iw.Era = Math.Floor(iw.Era) + 1;
        Settled(w, c);
    }

    public static void FullDevotion(World w, Character c)
    {
        c.InnerWorld!.Devotion = 100;
        Settled(w, c);
    }

    public static void SinkWards(World w, Character c)
    {
        foreach (WorldLand land in c.InnerWorld!.Lands)
            land.Ward = InnerWorld.MaxWard;
        Settled(w, c);
    }

    /// <summary>A spirit vein under every land, as OpenVein leaves it, without its month or its Earth.</summary>
    public static int OpenVeins(World w, Character c)
    {
        int opened = 0;
        foreach (WorldLand land in c.InnerWorld!.Lands.Where(l => !l.Vein))
        {
            land.Vein = true;
            opened++;
        }
        Settled(w, c);
        return opened;
    }

    /// <summary>One more of the game's own yearly turns of the lands (TendYear), now.</summary>
    public static void TendYear(World w, Character c)
    {
        InnerWorld.TendYear(w, c);
        Faith.Settle(w, c);
    }
}
