namespace HeavenDefier;

public sealed partial class Settings
{
    // Inner World (see Features/InnerWorldFeature.cs). Player only; defaults are the game's own.

    /// <summary>Multiplies how fast each land's qi climbs toward where it is headed each year.</summary>
    public double InnerQiPace { get; set; } = 1;

    /// <summary>Multiplies each land's yearly growth in people (never past what the land feeds).</summary>
    public double InnerPeoplePace { get; set; } = 1;

    /// <summary>Multiplies how fast a balanced world's era deepens.</summary>
    public double InnerEraPace { get; set; } = 1;

    /// <summary>No disaster strikes a land of your world, however far apart its phases stand.</summary>
    public bool InnerNoDisasters { get; set; }

    /// <summary>Pouring, sowing, stocking and sinking wards leave the item in your bag.</summary>
    public bool InnerKeepTending { get; set; }

    /// <summary>Feeding your world leaves the materials in your bag.</summary>
    public bool InnerKeepFeeding { get; set; }

    /// <summary>One pour, sowing or stocking is not held to 40 at once.</summary>
    public bool InnerNoPourCap { get; set; }

    /// <summary>Shaping a first people costs no years of life and can be done again at once.</summary>
    public bool InnerFreeShaping { get; set; }
}
