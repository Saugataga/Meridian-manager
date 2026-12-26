using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Minigames;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Tempering an art by hand. By game 0.14.13 a move is no longer tempered on its own: an art of
/// moves (attack, defense, movement, support) may be tempered by hand before it is created, in
/// MoveTemperingGame. Its three measures (each 0-100) and its backlash make one score,
/// (sum of the measures / 160) less a share for backlash, which ArtCreation.Create reads: the art's
/// quality is ×(0.75 + 0.5 × score) and its chance to take moves by 0.15 + (score - 0.5) / 2.
/// Backlash over 40 at the release hurts the spirit; backlash that reached 100 loses the art.
///
/// Create receives the finished game and the character, so one prefix there does both switches,
/// for the player only. An art made by instinct has no game (score 0.5) and is left alone.
/// </summary>
[Feature]
internal static class TemperingFeature
{
    public const string PerfectFeature = "tempering.perfect";
    public const string BacklashFeature = "tempering.backlash";
    public const double Max = 100;

    private const string Create = "Cultivation.Sim.Arts.ArtCreation:Create";

    /// <summary>ArtCreation.Create(World, Character, ArtPlan, out string, out Composing, MoveTemperingGame): the shorter overload calls it.</summary>
    private static readonly Type[] CreateArgs =
    {
        typeof(World), typeof(Character), typeof(ArtPlan), typeof(string).MakeByRefType(),
        typeof(Composing).MakeByRefType(), typeof(MoveTemperingGame),
    };

    private static AccessTools.FieldRef<MoveTemperingGame, double>? first, second, infusion, backlash;
    private static Action<Minigame, double>? setScore;

    public static void Install(Harmony harmony)
    {
        try
        {
            first = AccessTools.FieldRefAccess<MoveTemperingGame, double>("first");
            second = AccessTools.FieldRefAccess<MoveTemperingGame, double>("second");
            infusion = AccessTools.FieldRefAccess<MoveTemperingGame, double>("infusion");
            setScore = AccessTools.MethodDelegate<Action<Minigame, double>>(
                AccessTools.PropertySetter(typeof(Minigame), nameof(Minigame.Score)) ?? throw new MissingMethodException(nameof(Minigame), nameof(Minigame.Score)));
            Hooks.Patch(harmony, PerfectFeature, Create, typeof(TemperingFeature), prefix: nameof(PerfectPrefix), args: CreateArgs);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(PerfectFeature, "MoveTemperingGame measures", e);
        }

        try
        {
            backlash = AccessTools.FieldRefAccess<MoveTemperingGame, double>("backlash");
            Hooks.Patch(harmony, BacklashFeature, Create, typeof(TemperingFeature), prefix: nameof(NoBacklashPrefix), args: CreateArgs);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(BacklashFeature, "MoveTemperingGame.backlash", e);
        }
    }

    private static bool HandTempered(Character c, MoveTemperingGame? game)
        => game != null && !game.ByInstinct && !game.Backlashed && HeavenDefierMod.IsPlayer(c);

    /// <summary>The three measures at 100 and the score at its best, as a perfect tempering would leave them.</summary>
    private static void PerfectPrefix(Character c, MoveTemperingGame? tempered)
    {
        if (!HeavenDefierMod.Settings.PerfectTempering || !HandTempered(c, tempered))
            return;
        first!(tempered!) = Max;
        second!(tempered!) = Max;
        infusion!(tempered!) = Max;
        setScore!(tempered!, 1.0);
    }

    /// <summary>Strain left at the release is cleared, so it never tears at the meridians.</summary>
    private static void NoBacklashPrefix(Character c, MoveTemperingGame? tempered)
    {
        if (HeavenDefierMod.Settings.NoBacklashHarm && HandTempered(c, tempered))
            backlash!(tempered!) = 0;
    }
}
