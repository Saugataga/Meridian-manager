using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HarmonyLib;
using Meridian;

namespace HeavenDefier.Features;

/// <summary>
/// Professions. A craft becomes a masterpiece when Masterpieces.Eligible (skill 100, an
/// Immortal-grade scripture, a fully built abode facility) and a luck roll on Masterpieces.Chance
/// both pass. Skill levels run 0-100; 95 and above is Saint.
/// </summary>
[Feature]
internal static class CraftingFeature
{
    public const string MasterpieceFeature = "crafting.masterpiece";
    public const double Saint = 100;

    public static readonly Profession[] All = Enum.GetValues<Profession>();

    private static ulong nextSaintCheckMs;

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, MasterpieceFeature, "Cultivation.Sim.Professions.Masterpieces:Eligible", typeof(CraftingFeature), postfix: nameof(EligiblePostfix));
        Hooks.Patch(harmony, MasterpieceFeature, "Cultivation.Sim.Professions.Masterpieces:Chance", typeof(CraftingFeature), postfix: nameof(ChancePostfix));
        Events.Frame += KeepSaint;
    }

    private static void EligiblePostfix(Character c, Profession p, ref bool __result)
    {
        if (!__result && HeavenDefierMod.Settings.AlwaysMasterpiece && HeavenDefierMod.IsPlayer(c)
            && Masterpieces.Makes(p)) // Divination too, since 0.13.91
            __result = true;
    }

    private static void ChancePostfix(Character c, ref double __result)
    {
        if (HeavenDefierMod.Settings.AlwaysMasterpiece && HeavenDefierMod.IsPlayer(c))
            __result = 1.0;
    }

    public static void MakeSaint(Character c, Profession p) => c.Skill(p).Level = Saint;

    public static int MakeAllSaint(Character c)
    {
        int raised = 0;
        foreach (Profession p in All)
        {
            if (c.SkillLevel(p) >= Saint)
                continue;
            MakeSaint(c, p);
            raised++;
        }
        return raised;
    }

    /// <summary>With "Keep at Saint" on, tops every profession back up once a second.</summary>
    private static void KeepSaint()
    {
        if (!HeavenDefierMod.Settings.KeepSaint)
            return;
        ulong now = Godot.Time.GetTicksMsec();
        if (now < nextSaintCheckMs)
            return;
        nextSaintCheckMs = now + 1000;
        if (Game.Player is { } player)
            MakeAllSaint(player);
    }

    public static string RankName(double level) => ProfessionSkill.RankName(level);
}
