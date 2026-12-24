using Cultivation.Sim.Characters;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Steady karma: the player's karma stays where it is, whatever the deed.
///
/// In the game every deed's karma goes through Karma.ChangeExact (Karma.Change multiplies by ten
/// and calls it). It adds the amount, writes the ledger line, grants the Dao of Karma and logs a
/// large swing. Skipping it for the player leaves no ledger line and no swing in the chronicle.
/// A few rare happenings (an ancient's wrath, a reincarnation) set karma outright and are not
/// held back. ArtPriceFeature also prefixes ChangeExact; Harmony runs both and either may skip it.
/// </summary>
[Feature]
internal static class KarmaFeature
{
    public const string SteadyFeature = "character.steady-karma";

    private static Settings S => HeavenDefierMod.Settings;

    public static void Install(Harmony harmony)
    {
        Hooks.Patch(harmony, SteadyFeature, "Cultivation.Sim.Characters.Karma:ChangeExact", typeof(KarmaFeature), prefix: nameof(ChangePrefix));
    }

    private static bool ChangePrefix(Character c, double amount)
        => !(S.SteadyKarma && amount != 0 && HeavenDefierMod.IsPlayer(c));
}
