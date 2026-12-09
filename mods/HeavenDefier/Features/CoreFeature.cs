using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;

namespace HeavenDefier.Features;

/// <summary>The golden core and the Dharma Image (0.13.90+), set the way the game forms them.</summary>
internal static class CoreFeature
{
    /// <summary>Gives the character a core of this kind, as CoreKinds.Form would. Null when done, else why not.</summary>
    public static string? SetCore(World w, Character c, CoreKind kind)
    {
        CultivationState? qi = c.Path == CultivationPath.Qi ? c.Cultivation : c.StateOf(CultivationPath.Qi);
        if (qi == null || qi.Realm < MajorRealm.GoldenCore)
            return $"{c.FullName} has formed no golden core: it asks a Qi cultivator at Golden Core or above.";
        bool wasBeast = c.GoldenCore == CoreKind.Beast;
        c.GoldenCore = kind;
        c.CoreElement = kind == CoreKind.Elemental ? CoreKinds.ElementOf(w, c) : null;
        c.CoreFusion = kind == CoreKind.Fused ? CoreKinds.FusionOf(c) : null;
        if (c.CoreQuality <= 0)
            c.CoreQuality = qi.Quality.TryGetValue(MajorRealm.GoldenCore, out double q) ? Math.Max(0.001, q) : 0.8;
        if (wasBeast || kind == CoreKind.Beast)
            Pages.RemakingPage.RecomputeBlood?.Invoke(c);
        return null;
    }

    public static string? SetDharma(Character c, int stage)
    {
        if (DharmaImages.CannotHave(c) is { } why)
            return why;
        stage = Math.Clamp(stage, 0, 4);
        c.DharmaStage = stage;
        c.DharmaXp = Math.Max(DharmaImages.StageXp[stage], stage < 4 ? Math.Min(c.DharmaXp, DharmaImages.StageXp[stage + 1] - 1) : c.DharmaXp);
        return null;
    }
}
