namespace HeavenDefier;

public sealed partial class Settings
{
    /// <summary>How many each Add on the Items page gives.</summary>
    public int ItemAmount { get; set; } = 10;

    /// <summary>The work of added materials and crafted goods: an index into <see cref="ItemEdits.Qualities"/>.</summary>
    public int ItemQuality { get; set; } = 2;

    /// <summary>What the player uses, spends or hands over of a stacking item stays in the bag (see Features/EndlessStockFeature.cs).</summary>
    public bool EndlessStock { get; set; }
}
