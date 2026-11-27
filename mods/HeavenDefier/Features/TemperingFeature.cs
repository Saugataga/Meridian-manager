using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Minigames;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Move tempering. A tempered move keeps three measures (attack: power / accuracy / effect;
/// defense: guard / hold / answer; movement: speed / evasion / trick; support: reach / span / ease),
/// each 0-100, which MoveTemperingGame.Result turns into the move.
///
/// Result() doesn't know who is tempering, so we note the character on the way in
/// (ArtCreation.TemperMove for the player's own tempering, TemperByInstinct for the auto path)
/// and only touch moves the player makes.
/// </summary>
[Feature]
internal static class TemperingFeature
{
    public const string PerfectFeature = "tempering.perfect";
    public const string BacklashFeature = "tempering.backlash";
    public const double Max = 100;

    [ThreadStatic] private static Character? tempering;

    private static AccessTools.FieldRef<MoveTemperingGame, double>? Backlash;

    public static void Install(Harmony harmony)
    {
        const string temperMove = "Cultivation.Sim.Arts.ArtCreation:TemperMove";
        const string byInstinct = "Cultivation.Sim.Arts.ArtCreation:TemperByInstinct";

        Hooks.Patch(harmony, PerfectFeature, temperMove, typeof(TemperingFeature), prefix: nameof(TemperMovePrefix), finalizer: nameof(Clear));
        Hooks.Patch(harmony, PerfectFeature, byInstinct, typeof(TemperingFeature), prefix: nameof(ByInstinctPrefix), finalizer: nameof(Clear));
        Hooks.Patch(harmony, PerfectFeature, "Cultivation.Sim.Minigames.MoveTemperingGame:Result", typeof(TemperingFeature), postfix: nameof(ResultPostfix));

        try
        {
            Backlash = AccessTools.FieldRefAccess<MoveTemperingGame, double>("backlash");
            Hooks.Patch(harmony, BacklashFeature, temperMove, typeof(TemperingFeature), prefix: nameof(NoBacklashPrefix));
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(BacklashFeature, "MoveTemperingGame.backlash", e);
        }
    }

    private static void TemperMovePrefix(Character c) => tempering = c;

    private static void ByInstinctPrefix(Character c) => tempering = c;

    private static Exception? Clear(Exception? __exception)
    {
        tempering = null;
        return __exception;
    }

    private static void ResultPostfix(MoveTemperingGame __instance, TemperedMove? __result)
    {
        if (__result == null || !HeavenDefierMod.Settings.PerfectTempering || !HeavenDefierMod.IsPlayer(tempering))
            return;

        __result.Power = Max;
        __result.Accuracy = Max;
        // A plain attack release (no effect chosen) carries no effect by the game's rules: leave it at 0.
        bool plainAttack = __instance.Kind == TechniqueKind.Attack && __result.Trait == TechniqueTrait.None;
        if (!plainAttack)
            __result.Infusion = Max;
    }

    /// <summary>Strain built up while tempering is cleared before the release, so it never cracks the meridians.</summary>
    private static void NoBacklashPrefix(Character c, MoveTemperingGame game)
    {
        if (HeavenDefierMod.Settings.NoBacklashHarm && HeavenDefierMod.IsPlayer(c) && !game.Backlashed)
            Backlash!(game) = 0;
    }
}
