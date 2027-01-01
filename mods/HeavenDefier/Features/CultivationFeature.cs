using System.Reflection;
using Cultivation.Sim;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Cultivation speed, sure breakthroughs and Heavenly realms (player only), and the one-shot
/// stage and realm actions.
///
/// Speed: CultivationSystem.MonthlyQiGain(world, c, path) is the monthly rate every qi gain is
/// measured by: cultivating (CultivateMonths), and pills, absorbing stones, dual cultivation and
/// the rest, which pay a number of months of it. The game's own read-outs use it too.
///
/// Breakthroughs: AttemptBreakthrough rolls BreakthroughChance (capped at 95% by the game), then,
/// for realms with one, the tribulation (TribulationChance, or the tribulation minigame, both ending
/// in CompleteTribulation(survived)). Quality is rolled in BreakthroughQuality.Record.
/// </summary>
[Feature]
internal static class CultivationFeature
{
    public const string SpeedFeature = "cultivation.speed";
    public const string SureFeature = "cultivation.sure";
    public const string QualityFeature = "cultivation.quality";
    public const string AdvanceFeature = "cultivation.advance";

    /// <summary>The top of the game's quality scale (Heavenly is 0.8 and up).</summary>
    public const double BestQuality = 1.0;

    private static Settings S => HeavenDefierMod.Settings;

    private static Func<World, Character, double, double?, BreakthroughResult>? advance;

    public static void Install(HarmonyLib.Harmony h)
    {
        const string system = "Cultivation.Sim.Systems.CultivationSystem";
        Type me = typeof(CultivationFeature);

        // MonthlyQiGain is overloaded: Hooks.Patch looks methods up by name only, so patch this one by its parameters.
        const string gain = $"{system}.MonthlyQiGain(World, Character, CultivationPath)";
        try
        {
            MethodInfo target = AccessTools.Method(typeof(CultivationSystem), nameof(CultivationSystem.MonthlyQiGain),
                new[] { typeof(World), typeof(Character), typeof(CultivationPath) }) ?? throw new MissingMethodException(gain);
            Hooks.Verify(target, me, nameof(MonthlyQiGainPostfix));
            h.Patch(target, postfix: new HarmonyMethod(me, nameof(MonthlyQiGainPostfix)), transpiler: Meridian.MonoHooks.Transpiler);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(SpeedFeature, gain, e);
        }

        Hooks.Patch(h, SureFeature, $"{system}:BreakthroughChance", me, postfix: nameof(SurePostfix));
        Hooks.Patch(h, SureFeature, $"{system}:TribulationChance", me, postfix: nameof(SurePostfix),
            // The core overload: since 0.13.71 a (World, Character, RealmInfo, double) wrapper calls it.
            args: new[] { typeof(Cultivation.Sim.Characters.Character), typeof(Cultivation.Sim.Cultivation.RealmInfo), typeof(double) });
        Hooks.Patch(h, SureFeature, $"{system}:CompleteTribulation", me, prefix: nameof(CompleteTribulationPrefix));

        Hooks.Patch(h, QualityFeature, "Cultivation.Sim.Cultivation.BreakthroughQuality:Record", me, postfix: nameof(RecordPostfix),
            // The core overload: since 0.13.99 the (World, Character, MajorRealm) form calls it with an out "prepared".
            args: new[] { typeof(World), typeof(Character), typeof(MajorRealm), typeof(double).MakeByRefType() });

        // The game's own success path (realm, stage, quality, lifespan, core, divine sense...): private.
        try
        {
            MethodInfo method = AccessTools.Method(typeof(CultivationSystem), "Advance") ?? throw new MissingMethodException($"{system}.Advance");
            advance = AccessTools.MethodDelegate<Func<World, Character, double, double?, BreakthroughResult>>(method);
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(AdvanceFeature, $"{system}.Advance", e);
        }
    }

    // --- Ongoing ---------------------------------------------------------------------------------

    private static void MonthlyQiGainPostfix(Character c, ref double __result)
    {
        double speed = S.CultivationSpeed;
        if (__result > 0 && speed > 1 && HeavenDefierMod.IsPlayer(c))
            __result *= speed;
    }

    /// <summary>BreakthroughChance and TribulationChance: certain for the player.</summary>
    private static void SurePostfix(Character c, ref double __result)
    {
        if (S.SureBreakthroughs && HeavenDefierMod.IsPlayer(c))
            __result = 1.0;
    }

    /// <summary>The tribulation is always survived, however the minigame went.</summary>
    private static void CompleteTribulationPrefix(Character c, ref bool survived)
    {
        if (S.SureBreakthroughs && HeavenDefierMod.IsPlayer(c))
            survived = true;
    }

    /// <summary>The realm just formed is recorded at the top of the scale, past the game's cap for Heavenly.</summary>
    private static void RecordPostfix(Character c, MajorRealm realm, ref double __result)
    {
        if (!S.HeavenlyQuality || !HeavenDefierMod.IsPlayer(c))
            return;
        __result = BestQuality;
        if (realm >= MajorRealm.FoundationBuilding)
            c.ActiveState.Quality[realm] = BestQuality;
    }

    // --- One-shot actions ------------------------------------------------------------------------

    /// <summary>Why the character's active path can't be pushed here, or null.</summary>
    public static string? CannotCultivate(Character c)
    {
        if (!c.Alive)
            return $"{c.FullName} is dead.";
        if (!c.CanCultivate)
            return $"{c.FullName} cannot cultivate this path: without a spiritual root, the path is closed.";
        if (MortalPaths.IsMortal(c.ActivePath))
            return "A mortal path has no qi to fill.";
        if (Faith.Carries(c, c.ActiveState))
            return "Past Golden Immortal this path grows through your inner world, not qi.";
        return null;
    }

    /// <summary>
    /// Climbs one minor stage through the game's own CultivationSystem.ClimbStages (the stage's qi
    /// is filled and the game moves on, with its log line). At the last stage, fills it to the
    /// bottleneck. Returns false if it was already there.
    /// </summary>
    public static bool NextStage(World world, Character c)
    {
        CultivationState s = c.ActiveState;
        if (s.IsFinalStage && s.Qi >= s.QiRequired)
            return false;
        s.Qi = Math.Max(s.Qi, s.QiRequired);
        CultivationSystem.ClimbStages(world, c);
        return true;
    }

    /// <summary>Fills every remaining stage of the realm, stopping at the bottleneck. Returns stages climbed.</summary>
    public static int FillToPeak(World world, Character c)
    {
        int climbed = 0;
        for (int guard = 0; guard < 100 && NextStage(world, c); guard++)
            climbed++;
        return climbed;
    }

    /// <summary>
    /// Fills to the bottleneck, then breaks through by the game's own success path
    /// (CultivationSystem.Advance): no roll, no tribulation. The game's gates still hold (the lower
    /// world can't hold an immortal, raw flesh to temper, a method's wall, the demo's end...).
    /// Returns the game's message, or why it couldn't.
    /// </summary>
    public static (bool Done, string Message) BreakThrough(World world, Character c)
    {
        if (advance == null)
            return (false, Hooks.Why(AdvanceFeature) ?? "Unavailable.");
        FillToPeak(world, c);
        CultivationState s = c.ActiveState;
        if (!s.AtBottleneck)
            return (false, "This is the peak of the path: there is no realm above to break into.");

        MajorRealm next = s.Realm + 1;
        string? why = UpperRealm.CannotBreakThrough(world, c, next)
            ?? (world.IsPlayer(c) ? Edition.Blocks(next) : null)
            ?? (c.IsArtifactSpirit ? Vessels.CannotRise(world, c, next) : null);
        if (why != null)
            return (false, why);

        BreakthroughResult result = advance(world, c, 1.0, null);
        return (result.Succeeded, result.Message);
    }
}
