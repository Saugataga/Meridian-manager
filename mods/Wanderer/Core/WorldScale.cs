using Cultivation.Sim.Worlds;

namespace Wanderer.Core;

/// <summary>
/// One scale for everything on the map, in land cells, so a person, a tree, a peak and a city all keep
/// their true sizes against each other at every zoom. Only when zoomed far out do markers stop shrinking,
/// so they stay readable; the land itself never cheats.
/// </summary>
/// <remarks>
/// Measured against a person: a person is about 0.1 cells tall, a tree two to four times that (see <see cref="Props"/>),
/// a walled city about ten people across: a map's scale, where people are drawn a little larger than life so they
/// can be seen. Up close (<see cref="MaxPpc"/>) a person is about 64 pixels.
/// </remarks>
public static class WorldScale
{
    /// <summary>A person's height.</summary>
    public const float Person = 0.1f;

    /// <summary>The closest the view goes, in screen pixels per cell: near enough to walk among the trees.</summary>
    public const float MaxPpc = 640f;

    /// <summary>The zoom the map opens at: the land around you, with the nearest places in view.</summary>
    public const float StartPpc = 90f;

    /// <summary>How wide a place is drawn: a settlement's walls, a sect's gate, a marker's footprint.</summary>
    public static float PlaceSize(LocationType t) => t switch
    {
        LocationType.City => 0.95f,
        LocationType.SectGate => 0.8f,
        LocationType.ClanEstate => 0.6f,
        LocationType.MortalTown => 0.6f,
        LocationType.Wilderness or LocationType.SpiritVein => 0.3f,
        _ => 0.45f,
    };

    /// <summary>Screen size of something <paramref name="cells"/> wide, never smaller than <paramref name="minPx"/>.</summary>
    public static float OnScreen(float cells, float ppc, float minPx) => MathF.Max(minPx, cells * ppc);
}
