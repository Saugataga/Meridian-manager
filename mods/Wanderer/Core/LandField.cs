using Cultivation.Sim.Systems;
using Godot;

namespace Wanderer.Core;

/// <summary>The game's terrain styles (MapLand.Style), in the game's order.</summary>
internal enum Ground : byte
{
    Grass, Forest, Mountain, Snow, Desert, Ash, Marsh, Hills, Lake, Jade, Isle, Nether, Demon
}

/// <summary>
/// The land of one plane as a field on a grid: positive is land, negative sea (deeper further out),
/// with a terrain style per cell. Immutable once built, so chunk builders on any thread can read it.
/// World units are the game's own (Location.X / Y).
/// </summary>
internal sealed class LandField
{
    public required int Nx { get; init; }
    public required int Ny { get; init; }
    public required float X0 { get; init; }
    public required float Y0 { get; init; }
    /// <summary>World units per grid cell: the land's natural grain, and the unit of all detail.</summary>
    public required float Cell { get; init; }
    public required uint Seed { get; init; }
    public required Plane Plane { get; init; }
    public required float[] F { get; init; }
    public required float[] Deep { get; init; }
    public required Ground[] Style { get; init; }
    /// <summary>Coastline as segments (pairs of points), from the game when it gave them.</summary>
    public List<Vector2> Coast { get; init; } = new();
    /// <summary>Borders between regions as segments.</summary>
    public List<Vector2> Borders { get; init; } = new();
    /// <summary>True when this came from the game's own map; false for Wanderer's stand-in.</summary>
    public bool FromGame { get; init; }

    public Rect2 Bounds => new(X0, Y0, (Nx - 1) * Cell, (Ny - 1) * Cell);

    /// <summary>The field at a point, bilinear; -4 (open sea) outside the grid.</summary>
    public float Sample(float x, float y) => Bilinear(F, x, y, -4f);

    public float DeepAt(float x, float y) => Math.Max(0f, Bilinear(Deep, x, y, 1f));

    public Ground StyleAt(float x, float y)
    {
        int i = Math.Clamp((int)MathF.Round((x - X0) / Cell), 0, Nx - 1);
        int j = Math.Clamp((int)MathF.Round((y - Y0) / Cell), 0, Ny - 1);
        return Style[i + j * Nx];
    }

    /// <summary>The four cells around a point and the point's place between them, for blending styles.</summary>
    public void Corners(float x, float y, out int i00, out float fx, out float fy)
    {
        float gx = Math.Clamp((x - X0) / Cell, 0f, Nx - 1.001f);
        float gy = Math.Clamp((y - Y0) / Cell, 0f, Ny - 1.001f);
        int i = (int)gx, j = (int)gy;
        fx = gx - i;
        fy = gy - j;
        i00 = i + j * Nx;
    }

    /// <summary>0 at or past the field's edge, rising to 1 a band of cells inside it, so the sea can fade into the backdrop.</summary>
    public float EdgeFade(float x, float y, float band = 16f)
    {
        float gx = (x - X0) / Cell, gy = (y - Y0) / Cell;
        float d = MathF.Min(MathF.Min(gx, Nx - 1 - gx), MathF.Min(gy, Ny - 1 - gy));
        return Math.Clamp(d / band, 0f, 1f);
    }

    private float Bilinear(float[] a, float x, float y, float outside)
    {
        float gx = (x - X0) / Cell, gy = (y - Y0) / Cell;
        int i = (int)MathF.Floor(gx), j = (int)MathF.Floor(gy);
        if (i < 0 || j < 0 || i >= Nx - 1 || j >= Ny - 1)
            return outside;
        float fx = gx - i, fy = gy - j;
        int k = i + j * Nx;
        return (a[k] * (1 - fx) + a[k + 1] * fx) * (1 - fy) + (a[k + Nx] * (1 - fx) + a[k + Nx + 1] * fx) * fy;
    }
}
