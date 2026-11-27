namespace HeavenDefier;

public sealed partial class Settings
{
    // Roads and the three bodies (see Features/RoadsFeature.cs, Features/ThreeBodiesFeature.cs). Player only.

    /// <summary>
    /// The player may be both united (the three bodies as one) and faithful (world cultivation):
    /// stepping past Golden Immortal on one road also takes the other if ready for it, and a realm
    /// held on both climbs by qi or by the world, whichever is further.
    /// </summary>
    public bool WalkBothRoads { get; set; }

    /// <summary>The breakthrough that makes Qi, Body and Soul one always succeeds, its three trials too.</summary>
    public bool SureUniting { get; set; }

    /// <summary>
    /// While the player cultivates, each other path of the three treasures they walk gathers this
    /// many times its own monthly qi alongside the focused one. 0 is the game's way (only the focus grows).
    /// </summary>
    public double AlongsidePace { get; set; }
}
