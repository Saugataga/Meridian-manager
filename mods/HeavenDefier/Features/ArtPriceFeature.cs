using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using CultivationState = Cultivation.Sim.Cultivation.CultivationState;
using Meridian;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// The prices of forbidden and demonic arts, waived for the player only.
///
/// Forbidden: each use in a real fight calls ArtMastery.PayPrice, which burns years of life,
/// blood essence or cultivation by the art's price (a spar pays nothing already).
///
/// Demonic: giving form to a demonic art or move costs karma (Karma.Change, which goes through
/// ChangeExact) and infamy (Demonic.Infamy, which goes through Karma.Infamy), each with a reason we
/// match on. Every year Demonic.Yearly wears the foundation of everyone practising a demonic
/// method, may add a failed breakthrough, and may add infamy for rumours; the player's foundation
/// and failed breakthroughs are put back afterwards, and the rumour infamy is refused by reason.
/// The Dao of Devouring it grants is kept.
/// </summary>
[Feature]
internal static class ArtPriceFeature
{
    public const string ForbiddenFeature = "arts.forbidden-free";
    public const string DemonicFeature = "arts.demonic-free";

    // The reasons the game gives (ArtCreation.Create / TemperMove, Demonic.Yearly).
    private const string KarmaReason = "You give form to a demonic";
    private const string InfamyReason = "giving form to a demonic";
    // The yearly infamy of a demonic cultivator: "rumours of demonic cultivation" before 0.14.12,
    // since then "known for a demonic way", and only once the secret is out (Exposure.Known).
    private static readonly string[] RumourReasons = { "rumours of demonic cultivation", "known for a demonic way" };

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, ForbiddenFeature, "Cultivation.Sim.Arts.ArtMastery:PayPrice", typeof(ArtPriceFeature), prefix: nameof(PayPricePrefix));
        // Since 0.13.91 an art whose price can't be paid (no root to wear, no limb...) can't be made either.
        Hooks.Patch(harmony, ForbiddenFeature, "Cultivation.Sim.Arts.ForbiddenPrices:CannotPay", typeof(ArtPriceFeature), prefix: nameof(CannotPayPrefix));

        Hooks.Patch(harmony, DemonicFeature, "Cultivation.Sim.Characters.Karma:ChangeExact", typeof(ArtPriceFeature), prefix: nameof(KarmaPrefix));
        Hooks.Patch(harmony, DemonicFeature, "Cultivation.Sim.Characters.Karma:Infamy", typeof(ArtPriceFeature), prefix: nameof(InfamyPrefix));
        Hooks.Patch(harmony, DemonicFeature, "Cultivation.Sim.Arts.Demonic:Yearly", typeof(ArtPriceFeature), prefix: nameof(YearlyPrefix), postfix: nameof(YearlyPostfix));
    }

    private static bool CannotPayPrefix(Character c, ref string? __result)
    {
        if (!S.NoForbiddenPrice || !HeavenDefierMod.IsPlayer(c))
            return true;
        __result = null;
        return false;
    }

    private static bool PayPricePrefix(Character c, Technique t, ref string __result)
    {
        if (!S.NoForbiddenPrice || !HeavenDefierMod.IsPlayer(c))
            return true;
        __result = $"The {t.Name} asks no price of {c.FullName}.";
        return false;
    }

    private static bool KarmaPrefix(Character c, double amount, string? why)
        => !(amount < 0 && S.NoDemonicToll && why != null && why.StartsWith(KarmaReason, StringComparison.Ordinal) && HeavenDefierMod.IsPlayer(c));

    private static bool InfamyPrefix(Character c, int amount, string? why)
        => !(amount > 0 && S.NoDemonicToll && why != null
             && (why.StartsWith(InfamyReason, StringComparison.Ordinal) || RumourReasons.Contains(why))
             && HeavenDefierMod.IsPlayer(c));

    private static void YearlyPrefix(out (CultivationState? State, double Foundation, int Failed) __state)
    {
        __state = default;
        if (S.NoDemonicToll && Game.Player is { } p && p.ActiveState is { } s)
            __state = (s, p.Foundation, s.FailedBreakthroughs);
    }

    private static void YearlyPostfix((CultivationState? State, double Foundation, int Failed) __state)
    {
        if (__state.State is not { } s || Game.Player is not { } p)
            return;
        if (p.Foundation < __state.Foundation)
            p.Foundation = __state.Foundation;
        if (s.FailedBreakthroughs > __state.Failed)
            s.FailedBreakthroughs = __state.Failed;
    }
}
