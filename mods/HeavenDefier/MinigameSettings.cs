namespace HeavenDefier;

public sealed partial class Settings
{
    // Minigames (see Features/MinigameFeature.cs)

    /// <summary>Every minigame the player plays ends perfect, whatever its own switch says.</summary>
    public bool PerfectAllMinigames { get; set; }

    /// <summary>Minigames set to end perfect one by one, by <see cref="Features.MinigameFeature.Kind.Key"/>.</summary>
    public HashSet<string> PerfectMinigames { get; set; } = new();

    /// <summary>A perfect minigame plays itself out the moment it opens, so only the result is left.</summary>
    public bool SkipMinigames { get; set; }
}
