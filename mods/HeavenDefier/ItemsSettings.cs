namespace HeavenDefier;

public sealed partial class Settings
{
    /// <summary>How many each Add on the Items page gives.</summary>
    public int ItemAmount { get; set; } = 10;

    /// <summary>The work of added materials and crafted goods: an index into <see cref="ItemEdits.Qualities"/>.</summary>
    public int ItemQuality { get; set; } = 2;
}
