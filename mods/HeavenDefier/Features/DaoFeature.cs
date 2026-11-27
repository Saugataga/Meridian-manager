using Cultivation.Sim.Characters;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Dao comprehension. Every Dao gain in the game (contemplation, practice, art making, karma...)
/// goes through Character.GainDao, so one hook covers them all.
/// </summary>
[Feature]
internal static class DaoFeature
{
    public const string SpeedFeature = "dao.speed";
    public const string InstantFeature = "dao.instant";

    /// <summary>A Dao is mastered at 100 (the game averages five concept levels, each capped at 100).</summary>
    public const double Max = 100;

    public static readonly DaoPath[] All = Enum.GetValues<DaoPath>();

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, SpeedFeature, "Cultivation.Sim.Characters.Character:GainDao", typeof(DaoFeature), prefix: nameof(GainDaoPrefix));
        Hooks.Patch(harmony, InstantFeature, "Cultivation.Sim.Characters.Character:GainDao", typeof(DaoFeature), postfix: nameof(GainDaoPostfix));
    }

    private static void GainDaoPrefix(Character __instance, ref double amount)
    {
        double speed = HeavenDefierMod.Settings.DaoSpeed;
        if (amount > 0 && speed > 1 && HeavenDefierMod.IsPlayer(__instance))
            amount *= speed;
    }

    private static void GainDaoPostfix(Character __instance, DaoPath path, double amount)
    {
        if (amount > 0 && HeavenDefierMod.Settings.InstantDao && HeavenDefierMod.IsPlayer(__instance) && __instance.DaoLevel(path) < Max)
            Master(__instance, path);
    }

    /// <summary>
    /// Raises every concept of a Dao to 100 through the game's own AddDao, so its follow-ups
    /// (stage milestones, the averaged Dao level) happen exactly as they would naturally.
    /// </summary>
    public static void Master(Character c, DaoPath path) => c.AddDao(path, 10_000);

    public static int MasterAll(Character c)
    {
        int raised = 0;
        foreach (DaoPath path in All)
        {
            if (c.DaoLevel(path) >= Max)
                continue;
            Master(c, path);
            raised++;
        }
        return raised;
    }
}
