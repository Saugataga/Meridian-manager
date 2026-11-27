namespace HeavenDefier;

public sealed partial class Settings
{
    // Upper Realm (see Features/UpperRealmFeature.cs)

    /// <summary>The Ascension Tribulation never refuses the player: a lost one still opens the golden staircase.</summary>
    public bool SureAscension { get; set; }

    /// <summary>The player can cross into another world from anywhere, without a gate or a rift's qi.</summary>
    public bool FreeCrossing { get; set; }
}
