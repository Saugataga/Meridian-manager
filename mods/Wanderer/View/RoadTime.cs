using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;
using GameScreen = SandboxCultivation.Ui.GameScreen;

namespace Wanderer.View;

/// <summary>
/// Time on the land. Walking it costs what the game's road costs: a month for each month's worth of distance at
/// your travel speed (the same speed the game's travel uses), passed by the game with its road events. Hurrying
/// does not change it: the cost is by distance. The months walked since you left your place count toward the
/// journey when you then enter another, so the whole is never less than the game's road, and never paid twice.
/// </summary>
internal static class RoadTime
{
    /// <summary>Whole months walked on the land since you left your place, not yet spent on a journey.</summary>
    public static int Credit { get; private set; }

    /// <summary>Distance walked toward the next month, in map units.</summary>
    public static double Walked { get; private set; }

    private static World? worldOf;

    /// <summary>Months the game's road may still take off the hops of the journey being reckoned.</summary>
    [ThreadStatic] private static int budget;

    public static void Install(Harmony harmony)
    {
        Patch(harmony, AccessTools.Method(typeof(Exploration), nameof(Exploration.Travel)), nameof(TravelPrefix), nameof(TravelPostfix));
        Patch(harmony, AccessTools.Method(typeof(Exploration), nameof(Exploration.TravelMonths)), nameof(MonthsPrefix), nameof(MonthsPostfix));
        Patch(harmony, AccessTools.Method(typeof(Exploration), "HopMonths"), null, nameof(HopPostfix));
    }

    private static void Patch(Harmony harmony, System.Reflection.MethodBase? target, string? prefix, string? postfix)
    {
        if (target == null)
        {
            WandererMod.Instance.Log.Warn($"The game's travel has changed: could not find a method for {prefix ?? postfix}. Months walked may not count toward journeys.");
            return;
        }
        harmony.Patch(target,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(RoadTime), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(RoadTime), postfix));
    }

    /// <summary>Forget the months and distance walked: you arrived, went back in, stopped walking, or loaded another world.</summary>
    public static void Reset()
    {
        Credit = 0;
        Walked = 0;
    }

    /// <summary>A new world loaded: what was walked in the old one does not count here.</summary>
    public static void Watch(World world)
    {
        if (ReferenceEquals(world, worldOf))
            return;
        worldOf = world;
        Reset();
    }

    /// <summary>Walking waits while the game passes time or shows one of its events.</summary>
    public static bool Busy(World world, GameScreen? screen) =>
        world.PendingEvent != null || screen is { TimePassing: true };

    /// <summary>Distance walked out on the land. Each month's worth passes a month on the road, by the game.</summary>
    public static void Walk(World world, Character player, GameScreen? screen, double distance)
    {
        Watch(world);
        if (distance <= 0)
            return;
        Walked += distance;
        double month = Exploration.TravelSpeed(world, player);
        if (month <= 0 || Walked < month || screen == null || Busy(world, screen))
            return;
        Walked -= month;
        screen.Undertake("On the Road", () =>
        {
            PlayerActions.TimeSpent t = PlayerActions.PassTime(world, 1, Activity.Busy, travelling: true);
            Credit += t.Months;
            return t.StopReason;
        }, stop =>
        {
            // As after any of the game's own actions: its events, news and the rest. No message for a plain month.
            if (!string.IsNullOrEmpty(stop))
                screen.Toast(stop);
            screen.AfterAction();
        });
    }

    /// <summary>How long you have been out, for the line at the foot of the map: "2 months and a little".</summary>
    public static string Out(World world, Character player)
    {
        double month = Exploration.TravelSpeed(world, player);
        double part = month > 0 ? Walked / month : 0;
        if (Credit <= 0)
            return part < 0.5 ? "a little" : "most of a month";
        return PlayerActions.Duration(Credit) + (part >= 0.25 ? " and a little" : "");
    }

    // --- The game's travel, with the months already walked taken off ----------------------------------

    private static bool Counts(World world, Character c) => Credit > 0 && ReferenceEquals(c, world.Player);

    private static void TravelPrefix(World world, Character c, out int __state)
    {
        __state = -1;
        if (!Counts(world, c))
            return;
        __state = c.LocationId;
        budget = Credit;
    }

    private static void TravelPostfix(World world, Character c, TravelResult __result, int __state)
    {
        if (__state < 0)
            return;
        budget = 0;
        // Spent on the road you have now taken.
        if (__result.Arrived || c.LocationId != __state)
            Credit = 0;
    }

    private static void MonthsPrefix(World world, Character c, out int __state)
    {
        __state = budget;
        if (Counts(world, c))
            budget = Credit;
    }

    /// <summary>Only reckoned for the line on screen: nothing is spent.</summary>
    private static void MonthsPostfix(int __state) => budget = __state;

    private static void HopPostfix(World world, Character c, ref int __result)
    {
        if (budget <= 0 || __result <= 0 || !ReferenceEquals(c, world.Player))
            return;
        int used = Math.Min(budget, __result);
        __result -= used;
        budget -= used;
    }
}
