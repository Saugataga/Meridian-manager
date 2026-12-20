using Cultivation.Sim.Systems;
using Godot;

namespace Wanderer.Core;

/// <summary>The game's map colours (MapLand), so Wanderer's land sits beside the game's own map.</summary>
internal static class Palette
{
    private static readonly Color[] GroundColors =
    {
        Hex(0x3c4a2b), Hex(0x22361f), Hex(0x4a443d), Hex(0x5d646b), Hex(0x6d5934), Hex(0x4a3d35), Hex(0x33402f),
        Hex(0x3f4a2c), Hex(0x344a3c), Hex(0x2c4943), Hex(0x4a4a3a), Hex(0x2b2532), Hex(0x3c1d18),
    };

    public static Color Hex(uint rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

    public static Color GroundOf(Ground g, Plane plane) => Tone(GroundColors[(int)g], plane);

    public static Color Tone(Color c, Plane plane) => plane switch
    {
        Plane.Upper => c.Lightened(0.14f).Lerp(Hex(0x8fc8b4), 0.12f),
        Plane.Realm => c.Lerp(Hex(0x3a2a52), 0.4f),
        _ => c,
    };

    public static (Color Deep, Color Shallow) Waters(Plane plane) => plane switch
    {
        Plane.Upper => (Hex(0x141831), Hex(0x3c4670)),
        Plane.Nether => (Hex(0x09070d), Hex(0x201a2a)),
        Plane.Demon => (Hex(0x130606), Hex(0x47130b)),
        Plane.Realm => (Hex(0x0b0913), Hex(0x2a2244)),
        _ => (Hex(0x0e1a24), Hex(0x22414f)),
    };

    public static Color Shore(Plane plane) => plane switch
    {
        Plane.Upper => Hex(0xe0d4a0),
        Plane.Nether => Hex(0x6e5f86),
        Plane.Demon => Hex(0xd0552a),
        Plane.Realm => Hex(0xa48ad8),
        _ => Hex(0xa89870),
    };

    // Ink and parchment for marks, roads and labels (the game's UI palette).
    public static readonly Color Ink = Hex(0x15110c);
    public static readonly Color Parchment = Hex(0xe8dcc0);
    public static readonly Color Gold = Hex(0xd8b25a);
    public static readonly Color RoadEdge = Hex(0x2a2116);
    public static readonly Color Road = Hex(0x9a8458);
    public static readonly Color SeaRoute = Hex(0x8fb6c4);
}
