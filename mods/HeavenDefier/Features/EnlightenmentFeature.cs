using Cultivation.Sim.Characters;
using Cultivation.Sim.Core;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Enlightenment. The game grants one in Enlightenment.MonthlyPlayer: it sets EnlightenedSince,
/// writes the "Enlightenment!" line and records a Daoism deed. The player then spends it with the
/// game's own Enlightenment button (seclusion, a dao, a craft or arts); unspent, it fades after
/// 10 years. Naturally it comes about once in 500 years (Enlightenment.MonthlyChance).
/// </summary>
[Feature]
internal static class EnlightenmentFeature
{
    public const string LastsFeature = "enlightenment.lasts";
    public const string RateFeature = "enlightenment.rate";

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, LastsFeature, "Cultivation.Sim.Systems.Enlightenment:MonthlyPlayer", typeof(EnlightenmentFeature), prefix: nameof(MonthlyPlayerPrefix));
        Hooks.Patch(harmony, RateFeature, "Cultivation.Sim.Systems.Enlightenment:MonthlyChance", typeof(EnlightenmentFeature), postfix: nameof(MonthlyChancePostfix));
    }

    /// <summary>With "Never fades", a held enlightenment skips the monthly fade check (nothing else happens there while one is held).</summary>
    private static bool MonthlyPlayerPrefix(Character c, ref bool __result)
    {
        if (!HeavenDefierMod.Settings.EnlightenmentLasts || !HeavenDefierMod.IsPlayer(c) || !Enlightenment.Holds(c))
            return true;
        __result = false;
        return false;
    }

    private static void MonthlyChancePostfix(Character c, ref double __result)
    {
        double rate = HeavenDefierMod.Settings.EnlightenmentRate;
        if (rate > 1 && HeavenDefierMod.IsPlayer(c))
            __result = Math.Min(1.0, __result * rate);
    }

    /// <summary>Grants an enlightenment exactly as the game does when one arrives on its own.</summary>
    public static void Grant(World world, Character c)
    {
        c.EnlightenedSince = world.Date;
        world.Note(c, Enlightenment.Arrived, LogCategory.Cultivation, notable: true);
        LifeRecord.Mark(world, c, LifeEvent.Enlightenment); // since 0.14: the life story records it
        Teachings.Deed(world, c, Teaching.Daoism, 10.0, "an enlightenment");
    }
}
