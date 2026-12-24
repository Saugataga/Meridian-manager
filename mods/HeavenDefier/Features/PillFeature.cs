using Cultivation.Sim.Characters;
using Cultivation.Sim.Items;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Pill tolerance and pill toxin, for the player only.
///
/// Tolerance: each pill with a lasting gift (lifespan, foundation repair, immortal conversion) adds one to
/// Character.PillTolerance under a key for that gift and grade (ItemUse.BuildTolerance), and the
/// next such pill gives base^count of its strength (ItemUse.ToleranceFactor; the base is 0.6, or
/// 0.85 for a pill vessel body). While the switch is on the factor is 1 and nothing more is
/// counted, so the counts already built are kept as they were: turning it off goes on from there.
///
/// Toxin: PillToxicity.Of says how much toxin a pill leaves; PillToxicity.Take adds it, the
/// regimen asks it before planning a pill and the pill preview shows it. Saying 0 covers all three.
/// </summary>
[Feature]
internal static class PillFeature
{
    public const string ToleranceFeature = "character.no-pill-tolerance";
    public const string ToxinFeature = "character.no-pill-toxin";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, ToleranceFeature, "Cultivation.Sim.Items.ItemUse:ToleranceFactor", typeof(PillFeature), prefix: nameof(FactorPrefix),
            args: new[] { typeof(Character), typeof(Item), typeof(Effect) });
        Hooks.Patch(harmony, ToleranceFeature, "Cultivation.Sim.Items.ItemUse:ToleranceFactor", typeof(PillFeature), prefix: nameof(FactorPrefix),
            args: new[] { typeof(Character), typeof(Item) });
        Hooks.Patch(harmony, ToleranceFeature, "Cultivation.Sim.Items.ItemUse:BuildTolerance", typeof(PillFeature), prefix: nameof(BuildPrefix),
            args: new[] { typeof(Character), typeof(Item) });

        Hooks.Patch(harmony, ToxinFeature, "Cultivation.Sim.Systems.PillToxicity:Of", typeof(PillFeature), prefix: nameof(ToxinPrefix),
            args: new[] { typeof(Character), typeof(Item) });
    }

    private static bool FactorPrefix(Character c, ref double __result)
    {
        if (!S.NoPillTolerance || !HeavenDefierMod.IsPlayer(c))
            return true;
        __result = 1.0;
        return false;
    }

    private static bool BuildPrefix(Character c) => !(S.NoPillTolerance && HeavenDefierMod.IsPlayer(c));

    private static bool ToxinPrefix(Character c, ref double __result)
    {
        if (!S.NoPillToxin || !HeavenDefierMod.IsPlayer(c))
            return true;
        __result = 0.0;
        return false;
    }

    /// <summary>"Built against 3 kinds of pill, at most 4 taken": what PillTolerance holds.</summary>
    public static string ToleranceText(Character c)
    {
        Dictionary<int, int> t = c.PillTolerance;
        int kinds = t.Count(kv => kv.Value > 0);
        if (kinds == 0)
            return "No tolerance built: the next pill works at full strength.";
        int most = t.Values.Max();
        double factor = Math.Pow(c.Physique.Tags.Contains("pill_vessel") ? 0.85 : 0.6, most);
        return $"Tolerance built against {kinds} kind{(kinds == 1 ? "" : "s")} of lasting gift. The most worn works at {factor:P0}.";
    }
}
