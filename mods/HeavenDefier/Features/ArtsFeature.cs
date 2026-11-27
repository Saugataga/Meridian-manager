using System.Runtime.CompilerServices;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Studying, practising and creating arts. Every switch helps the player only: each hook checks
/// the character it is handed (or, for method forging, the forging the player opened).
///
/// Practice: ArtPractice.Gain (a month of practice) and BattleGain (arts used in a fight) give the
/// mastery, capped at 100 by their callers. A clashing art may end a practice month in
/// ArtMastery.Deviate (15%). Learning from a manual, a sect library, a guest elder or an ally all go
/// through ArtStudy.Study, which waits ArtStudy.LearnMonths; attuning waits AttuneMonths. Whether a
/// manual can be understood at all is TechniqueForge.CanComprehend. Copying a seen art risks
/// Mimicry.StrainChance.
///
/// Creating: ArtCreation.Assess gives the success chance (rolled once in Create, and, with the
/// tempering score, in TemperMove where the game caps it at 98%) and refuses grades above
/// Enlightenment.GradeCap. A method's traits are forged in MethodForging, whose rerolls and locks
/// come from MethodForging.Allowance; each trait's strength is its Roll (0.75 to 1.25).
/// </summary>
[Feature]
internal static class ArtsFeature
{
    public const string MasteryFeature = "arts.mastery-rate";
    public const string InstantStudyFeature = "arts.instant-study";
    public const string ComprehendFeature = "arts.comprehend-any";
    public const string SafePracticeFeature = "arts.safe-practice";
    public const string CopyFeature = "arts.unstrained-copy";
    public const string SureCreationFeature = "arts.sure-creation";
    public const string GradeCapFeature = "arts.no-grade-cap";
    public const string ForgingFeature = "arts.forging-plenty";
    public const string BestTraitsFeature = "arts.best-traits";

    /// <summary>The highest grade an art can have, and the strongest a method trait can roll.</summary>
    public const int TopGrade = 7;
    public const double BestRoll = 1.25;
    public const int PlentyRerolls = 99;

    private static Settings S => HeavenDefierMod.Settings;

    /// <summary>Method forgings the player opened (MethodForging itself does not know whose it is).</summary>
    private static readonly ConditionalWeakTable<MethodForging, object> playerForgings = new();

    public static void Install(Harmony harmony)
    {
        const string practice = "Cultivation.Sim.Arts.ArtPractice";
        Hooks.Patch(harmony, MasteryFeature, practice + ":Gain", typeof(ArtsFeature), postfix: nameof(GainPostfix));
        Hooks.Patch(harmony, MasteryFeature, practice + ":BattleGain", typeof(ArtsFeature), postfix: nameof(GainPostfix));

        Hooks.Patch(harmony, InstantStudyFeature, "Cultivation.Sim.Arts.ArtStudy:LearnMonths", typeof(ArtsFeature), postfix: nameof(MonthsPostfix));
        Hooks.Patch(harmony, InstantStudyFeature, "Cultivation.Sim.Arts.ArtStudy:AttuneMonths", typeof(ArtsFeature), postfix: nameof(MonthsPostfix));

        Hooks.Patch(harmony, ComprehendFeature, "Cultivation.Sim.Arts.TechniqueForge:CanComprehend", typeof(ArtsFeature), postfix: nameof(ComprehendPostfix));
        Hooks.Patch(harmony, SafePracticeFeature, "Cultivation.Sim.Arts.ArtMastery:Deviate", typeof(ArtsFeature), prefix: nameof(DeviatePrefix));
        Hooks.Patch(harmony, CopyFeature, "Cultivation.Sim.Arts.Mimicry:StrainChance", typeof(ArtsFeature), postfix: nameof(StrainPostfix));

        Hooks.Patch(harmony, SureCreationFeature, "Cultivation.Sim.Arts.ArtCreation:Assess", typeof(ArtsFeature), postfix: nameof(AssessPostfix));
        Hooks.Patch(harmony, GradeCapFeature, "Cultivation.Sim.Systems.Enlightenment:GradeCap", typeof(ArtsFeature), postfix: nameof(GradeCapPostfix));

        Hooks.Patch(harmony, ForgingFeature, "Cultivation.Sim.Arts.MethodForging:Allowance", typeof(ArtsFeature), postfix: nameof(AllowancePostfix));
        Hooks.Patch(harmony, BestTraitsFeature, "Cultivation.Sim.Arts.MethodForging:Begin", typeof(ArtsFeature), postfix: nameof(BeginPostfix));
        Hooks.Patch(harmony, BestTraitsFeature, "Cultivation.Sim.Arts.MethodForging:Reroll", typeof(ArtsFeature), postfix: nameof(RerollPostfix));
    }

    // --- Practice and study -------------------------------------------------------------------------

    private static void GainPostfix(Character c, ref double __result)
    {
        if (S.MasteryRate > 1 && HeavenDefierMod.IsPlayer(c))
            __result *= S.MasteryRate;
    }

    private static void MonthsPostfix(Character c, ref int __result)
    {
        if (S.InstantStudy && HeavenDefierMod.IsPlayer(c))
            __result = 0;
    }

    /// <summary>The comprehension asked no longer bars the player; an art their body cannot hold still does.</summary>
    private static void ComprehendPostfix(Character c, Technique t, ref bool __result)
    {
        if (!__result && S.ComprehendAny && HeavenDefierMod.IsPlayer(c) && TechniqueForge.NotForBody(c, t) == null)
            __result = true;
    }

    private static bool DeviatePrefix(Character c, Technique t, ref string __result)
    {
        if (!S.SafePractice || !HeavenDefierMod.IsPlayer(c))
            return true;
        __result = $"The clashing qi of the {t.Name} stirs, but your meridians hold.";
        return false;
    }

    private static void StrainPostfix(Character c, ref double __result)
    {
        if (S.UnstrainedCopy && HeavenDefierMod.IsPlayer(c))
            __result = 0;
    }

    // --- Creating -------------------------------------------------------------------------------------

    private static void AssessPostfix(Character c, ref ArtAssessment __result)
    {
        if (S.SureCreation && __result.Possible && HeavenDefierMod.IsPlayer(c))
            __result = __result with { SuccessChance = 1.0 };
    }

    private static void GradeCapPostfix(Character c, ref int __result)
    {
        if (S.NoArtGradeCap && HeavenDefierMod.IsPlayer(c))
            __result = TopGrade;
    }

    private static void AllowancePostfix(Character c, Technique t, ref (int Rerolls, int Locks) __result)
    {
        if (S.ForgingPlenty && HeavenDefierMod.IsPlayer(c))
            __result = (Math.Max(__result.Rerolls, PlentyRerolls), Math.Max(__result.Locks, MethodTraits.SlotsFor(t.Grade) - 1));
    }

    private static void BeginPostfix(Character c, MethodForging __result)
    {
        if (__result == null || !HeavenDefierMod.IsPlayer(c))
            return;
        playerForgings.AddOrUpdate(__result, c);
        if (S.BestMethodTraits)
            MaxRolls(__result.Method);
    }

    private static void RerollPostfix(MethodForging __instance, bool __result)
    {
        if (__result && S.BestMethodTraits && playerForgings.TryGetValue(__instance, out _))
            MaxRolls(__instance.Method);
    }

    /// <summary>Every trait at its strongest roll. Trait kinds are left as they are: choose them in the forge.</summary>
    private static void MaxRolls(Technique method)
    {
        foreach (MethodTrait trait in method.MethodTraits)
            trait.Roll = BestRoll;
    }
}
