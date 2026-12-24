using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Makes a remade body's and blood's attributes count in full.
///
/// The game caps each attribute's own value at 150, shifted by the body's attributes
/// (MethodTraits.Refresh: SetCapShift from the physique). Attributes.Add stops at that cap. So:
/// <list type="bullet">
/// <item>A new body must be followed by the refresh that raises the cap, and its attributes given
/// again: Constitutions.Become adds them first, against the old cap, and most were lost.</item>
/// <item>A blood's attributes have no cap of their own in the game (its beast lines give a few
/// points). A blood founded on the Remaking page is marked in its founder's deeds, and for them the
/// cap also shifts by the blood's attributes, so what the page set is what they get.</item>
/// </list>
/// </summary>
[Feature]
internal static class RemakingFeature
{
    public const string BloodCapFeature = "remaking.blood-cap";

    /// <summary>In the founder's deeds (so it lives in the save): this blood was founded on the Remaking page.</summary>
    public const string BloodDeed = "meridian_blood";

    public static void Install(HarmonyLib.Harmony harmony)
    {
        Hooks.Patch(harmony, BloodCapFeature, "Cultivation.Sim.Arts.MethodTraits:Refresh", typeof(RemakingFeature),
            postfix: nameof(RefreshPostfix), args: new[] { typeof(World), typeof(Character) });
    }

    /// <summary>Why remade blood's attributes may still be capped, or null when they count in full.</summary>
    public static string? BloodCapWhy => Hooks.Why(BloodCapFeature);

    private static void RefreshPostfix(Character c)
    {
        if (c.FoundedLine is not { } line || !c.Deeds.ContainsKey(BloodDeed) || line.FounderId != c.Id)
            return;
        var shift = new int[Attributes.Names.Length];
        for (int i = 0; i < shift.Length; i++)
        {
            string name = Attributes.Names[i];
            // Max also counts the room the Nine Turns give (TurnRoom, 0.14.11), which is not part of the shift.
            shift[i] = c.Attributes.Max(name) - c.Attributes.TurnRoom - 150 + Math.Max(0, line.Attributes.GetValueOrDefault(name));
        }
        c.Attributes.SetCapShift(shift);
    }

    /// <summary>
    /// Makes <paramref name="d"/> the character's body with its attributes in full: the game's own
    /// remaking (Constitutions.Become), then the refresh that moves the cap to the new body, then
    /// whatever the old cap cut off.
    /// </summary>
    public static void BecomeInFull(World w, Character c, PhysiqueDef d)
    {
        PhysiqueDef before = c.BornPhysique;
        var own = Attributes.Names.ToDictionary(n => n, n => c.Attributes.Own(n));
        Constitutions.Become(w, c, d.Id);
        MethodTraits.Refresh(w, c);
        foreach (string n in Attributes.Names)
        {
            int want = own[n] + Value(d, n) - Value(before, n);
            int missing = want - c.Attributes.Own(n);
            if (missing != 0)
                c.Attributes.Add(n, missing);
        }
    }

    public static int Value(PhysiqueDef p, string name) => name switch
    {
        "Strength" => p.Strength, "Agility" => p.Agility, "Constitution" => p.Constitution, "Spirit" => p.Spirit,
        "Comprehension" => p.Comprehension, "Luck" => p.Luck, "Charm" => p.Charm, _ => 0,
    };
}
