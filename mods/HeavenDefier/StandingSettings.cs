namespace HeavenDefier;

public sealed partial class Settings
{
    // Standing (see Features/StandingFeature.cs)

    /// <summary>The player's rank trials ask no realm and no standing (the offering and the bouts remain).</summary>
    public bool FreeRankTrials { get; set; }

    /// <summary>Multiplies the contribution the player earns from the sect or clan.</summary>
    public double ContributionRate { get; set; } = 1;

    /// <summary>The player takes from the sect's treasury and library without paying contribution.</summary>
    public bool FreeSectExchange { get; set; }
}
