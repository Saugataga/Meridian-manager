namespace HeavenDefier;

public sealed partial class Settings
{
    // Character (see Features/KarmaFeature.cs and Features/PillFeature.cs)

    /// <summary>Deeds no longer move the player's karma, good or ill.</summary>
    public bool SteadyKarma { get; set; }

    /// <summary>Pills taken again keep their full strength: the player's built tolerance is not counted while on.</summary>
    public bool NoPillTolerance { get; set; }

    /// <summary>Pills leave no toxin in the player.</summary>
    public bool NoPillToxin { get; set; }
}
