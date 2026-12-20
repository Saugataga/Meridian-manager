using Cultivation.Sim.Characters;
using Cultivation.Sim.Worlds;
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
    public const string DevotionFeature = "dao.devotion";
    private const string DevotionLoadFeature = "dao.devotion-load";

    /// <summary>A Dao is mastered at 100 (the game averages five concept levels, each capped at 100).</summary>
    public const double Max = 100;

    public static readonly DaoPath[] All = Enum.GetValues<DaoPath>();

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, SpeedFeature, "Cultivation.Sim.Characters.Character:GainDao", typeof(DaoFeature), prefix: nameof(GainDaoPrefix));
        Hooks.Patch(harmony, InstantFeature, "Cultivation.Sim.Characters.Character:GainDao", typeof(DaoFeature), postfix: nameof(GainDaoPostfix));
        // Since 0.13.91: a vow to one dao holds every other at 20 insight (Devotion.Ceiling).
        Hooks.Patch(harmony, DevotionFeature, "Cultivation.Sim.Systems.Devotion:Ceiling", typeof(DaoFeature), postfix: nameof(CeilingPostfix));
        // Since 0.14.8 a vow also drops every other dao to 20 (Devotion.LayOthers): as it is sworn, and
        // once for every devotee as an older save loads (SaveSystem.LayDevotees, before the world is the game's).
        Hooks.Patch(harmony, DevotionLoadFeature, "Cultivation.Sim.Persistence.SaveSystem:LayDevotees", typeof(DaoFeature), prefix: nameof(LayDevoteesPrefix), finalizer: nameof(LayDevoteesFinalizer));
        Hooks.Patch(harmony, DevotionFeature, "Cultivation.Sim.Systems.Devotion:LayOthers", typeof(DaoFeature), prefix: nameof(LayOthersPrefix));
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
    public static void Master(Character c, DaoPath path)
    {
        lifting = true; // a vow sworn to another dao would hold this one at 20
        try { c.AddDao(path, 10_000); }
        finally { lifting = false; }
    }

    [ThreadStatic] private static bool lifting;

    /// <summary>The other daos of a devoted character grow to 100 again: while mastering from the pages, and for the player under the switch.</summary>
    private static void CeilingPostfix(Character c, DaoPath dao, ref double __result)
    {
        if (c.DevotedDao is { } vowed && vowed != dao && (lifting || (HeavenDefierMod.Settings.UnboundDevotion && HeavenDefierMod.IsPlayer(c))))
            __result = Math.Max(__result, Max);
    }

    [ThreadStatic] private static World? loading;

    private static void LayDevoteesPrefix(World world) => loading = world;

    private static Exception? LayDevoteesFinalizer(Exception? __exception)
    {
        loading = null;
        return __exception;
    }

    /// <summary>Under the switch the player's other daos keep what they hold when the vow lays them down.</summary>
    private static bool LayOthersPrefix(Character c) =>
        !(HeavenDefierMod.Settings.UnboundDevotion && (HeavenDefierMod.IsPlayer(c) || loading?.IsPlayer(c) == true));

    /// <summary>Unswears a vow to one dao: the game says it never can be. Returns the dao it was sworn to.</summary>
    public static DaoPath? BreakVow(Character c)
    {
        DaoPath? was = c.DevotedDao;
        c.DevotedDao = null;
        c.DevotionShares = null;
        return was;
    }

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
