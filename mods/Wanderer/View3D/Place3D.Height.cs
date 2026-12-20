using Godot;
using G = Wanderer.View.PlaceScene.Ground3D;
using O = Wanderer.View.PlaceScene.Thing3D;

namespace Wanderer.View3D;

// The lie of the land. The 2D scene is drawn from above and keeps no heights, but its layout says where the ground
// climbs: a sect's courts stand on terraces, each walled along its foot with a flight of steps down through the wall,
// and its stair paths climb the mountain between them (the steps are drawn running across the way, so a stair climbs
// north, up the 2D view). Everywhere else (towns, clans, the wild) the ground is flat, as before.
//
// The heights are solved once when the place is built: every terrace wall and every stair asks for a rise between the
// square south of it and the square north of it, every other pair of neighbours asks to be level, and a relaxation
// finds the ground that best keeps them all (the walls and stairs weigh far more, so the slopes fall on the open
// ground round their ends, as a hillside round a retaining wall). Everything that stands on the ground (the ground
// mesh, water, buildings, plants, people, you, the camera, the mouse's pick) reads the one function <see cref="GroundH"/>.
internal sealed partial class Place3D
{
    private const float TerraceRise = 1.8f, PathRise = 0.5f;

    /// <summary>Each square's height (its centre), and each corner's (the ground mesh's shared corners).</summary>
    private float[] hs = Array.Empty<float>(), hc = Array.Empty<float>();
    private float hMin;
    private bool hilly;

    private float Hs0(int x, int y) => hs.Length == 0 ? 0f : hs[Math.Clamp(y, 0, N - 1) * N + Math.Clamp(x, 0, N - 1)];
    private float Hc0(int cx, int cy) => hc.Length == 0 ? 0f : hc[Math.Clamp(cy, 0, N) * (N + 1) + Math.Clamp(cx, 0, N)];

    private bool CliffSq(int x, int y) => InN(x, y) && Scene.ThingAt3D(x, y) is O.Cliff or O.Cave;
    private bool StairSq(int x, int y) => InN(x, y) && Scene.GroundAt3D(x, y) == G.Stairs;

    /// <summary>A flight of steps through a terrace wall (rock either side of it), rather than one on a stair path.</summary>
    private bool WallStair(int x, int y) => StairSq(x, y) && (CliffSq(x - 1, y) || CliffSq(x + 1, y));

    /// <summary>How much a stair square climbs from its south edge to its north edge.</summary>
    private float StairRise(int x, int y) => WallStair(x, y) ? TerraceRise : PathRise;

    private bool[] terraceWall = Array.Empty<bool>();

    /// <summary>A square of a terrace wall: rock in a run along a row that has steps in it, or rock at the foot of a paved court.</summary>
    private bool TerraceSq(int x, int y) => terraceWall.Length > 0 && InN(x, y) && terraceWall[y * N + x];

    private void BuildHeights()
    {
        int n = N;
        hs = new float[n * n];
        hc = new float[(n + 1) * (n + 1)];
        terraceWall = new bool[n * n];
        hMin = 0f;
        hilly = false;
        for (int y = 0; y < n && !hilly; y++)
            for (int x = 0; x < n; x++)
                if (Scene.GroundAt3D(x, y) == G.Stairs)
                {
                    hilly = true;
                    break;
                }
        if (!hilly)
            return;

        // The terrace walls.
        for (int y = 0; y < n; y++)
        {
            int x = 0;
            while (x < n)
            {
                if (!CliffSq(x, y) && !StairSq(x, y))
                {
                    x++;
                    continue;
                }
                int a = x;
                bool steps = false;
                while (x < n && (CliffSq(x, y) || StairSq(x, y)))
                {
                    steps |= WallStair(x, y);
                    x++;
                }
                for (int k = a; k < x; k++)
                    if (CliffSq(k, y) && (steps || InN(k, y - 1) && Scene.GroundAt3D(k, y - 1) is G.Paving or G.Stairs))
                        terraceWall[y * n + k] = true;
            }
        }

        // The rise asked between a square and the one north of it (rise[i] = H(x, y-1) - H(x, y)), and how hard.
        var rise = new float[n * n];
        var weight = new float[n * n];
        for (int i = 0; i < n * n; i++)
            weight[i] = 1f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                if (StairSq(x, y))
                {
                    float r = StairRise(x, y) / 2f;
                    rise[i] += r; // from this square to the north one
                    weight[i] = 12f;
                    if (y + 1 < n)
                    {
                        rise[i + n] += r; // from the south one to this
                        weight[i + n] = 12f;
                    }
                }
                else if (terraceWall[i])
                {
                    // The wall's top is the terrace's own level: the whole rise is on its south face.
                    weight[i] = 12f;
                    if (y + 1 < n && !terraceWall[i + n])
                    {
                        rise[i + n] += TerraceRise;
                        weight[i + n] = 12f;
                    }
                }
            }

        // A first guess: climbing each column from its south end.
        for (int x = 0; x < n; x++)
        {
            hs[(n - 1) * n + x] = 0f;
            for (int y = n - 2; y >= 0; y--)
                hs[y * n + x] = hs[(y + 1) * n + x] + rise[(y + 1) * n + x];
        }

        // Relax (over-relaxed Gauss-Seidel): each square to what its neighbours ask of it.
        const float Omega = 1.7f;
        for (int it = 0; it < 420; it++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float sum = 0f, wsum = 0f;
                    if (x > 0) { sum += hs[i - 1]; wsum += 1f; }
                    if (x < n - 1) { sum += hs[i + 1]; wsum += 1f; }
                    if (y > 0) { float w = weight[i]; sum += w * (hs[i - n] - rise[i]); wsum += w; }
                    if (y < n - 1) { float w = weight[i + n]; sum += w * (hs[i + n] + rise[i + n]); wsum += w; }
                    if (wsum > 0f)
                        hs[i] += Omega * (sum / wsum - hs[i]);
                }

        // The lowest walkable ground at 0 (the gate's foot, as a rule).
        float lo = float.MaxValue;
        for (int i = 0; i < n * n; i++)
            lo = MathF.Min(lo, hs[i]);
        for (int i = 0; i < n * n; i++)
            hs[i] -= lo;

        // The corners: what the squares round them say of that corner (rock left out, and a stair gives its own
        // foot or head, so its square is a ramp from the ground below it to the ground above).
        for (int cy = 0; cy <= n; cy++)
            for (int cx = 0; cx <= n; cx++)
            {
                float s = 0f, rock = 0f;
                int k = 0, kr = 0;
                for (int dy = -1; dy <= 0; dy++)
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (!InN(x, y))
                            continue;
                        float v = hs[y * n + x];
                        if (CliffSq(x, y))
                        {
                            rock += v;
                            kr++;
                            continue;
                        }
                        if (StairSq(x, y))
                            v += dy == 0 ? StairRise(x, y) / 2f : -StairRise(x, y) / 2f; // dy 0: the corner is on its north edge
                        s += v;
                        k++;
                    }
                hc[cy * (n + 1) + cx] = k > 0 ? s / k : kr > 0 ? rock / kr : 0f;
            }
    }

    /// <summary>
    /// The ground's height at a point of the place (metres, world x and z): the ground mesh itself (each square a fan
    /// of four triangles about its centre), a water square's bed; past the place's edge, the edge's height carried on.
    /// </summary>
    private float GroundH(float wx, float wz)
    {
        if (!hilly)
            return 0f;
        float s = N * Tile;
        wx = Math.Clamp(wx, 0f, s - 0.001f);
        wz = Math.Clamp(wz, 0f, s - 0.001f);
        int x = (int)(wx / Tile), y = (int)(wz / Tile);
        float u = wx / Tile - x - 0.5f, v = wz / Tile - y - 0.5f;
        float c = CentreY(x, y);
        // Which of the four triangles: north (v<0), south, west, east.
        float a, b; // the two corners of the triangle, and where the point lies between them
        float t, w;
        if (MathF.Abs(u) <= MathF.Abs(v))
        {
            bool north = v < 0f;
            int cy = north ? y : y + 1;
            a = CornerY(x, cy);
            b = CornerY(x + 1, cy);
            w = MathF.Abs(v) * 2f; // 0 at the centre, 1 on the edge
            t = w > 1e-5f ? Math.Clamp(u / w + 0.5f, 0f, 1f) : 0.5f;
        }
        else
        {
            bool west = u < 0f;
            int cx = west ? x : x + 1;
            a = CornerY(cx, y);
            b = CornerY(cx, y + 1);
            w = MathF.Abs(u) * 2f;
            t = w > 1e-5f ? Math.Clamp(v / w + 0.5f, 0f, 1f) : 0.5f;
        }
        return c + (a + (b - a) * t - c) * w;
    }

    private float GroundH(Vector3 p) => GroundH(p.X, p.Z);

    /// <summary>The ground mesh's centre of a square: its height, or its bed under water.</summary>
    private float CentreY(int x, int y) => Hs0(x, y) + (Wet(x, y) ? Bed : 0f);

    /// <summary>The ground mesh's corner: under water when all the squares round it are water.</summary>
    private float CornerY(int cx, int cy)
    {
        int k = 0, wet = 0;
        for (int dy = -1; dy <= 0; dy++)
            for (int dx = -1; dx <= 0; dx++)
            {
                int x = cx + dx, y = cy + dy;
                if (!InN(x, y))
                    continue;
                k++;
                if (Wet(x, y))
                    wet++;
            }
        return Hc0(cx, cy) + (k > 0 && wet == k ? Bed : 0f);
    }

    /// <summary>The water's surface over a wet square (or corner): the land's level there, a little under.</summary>
    private float WaterAt(int x, int y) => Hs0(x, y) + WaterY;

    /// <summary>What a ray from the camera meets first at a point: the ground, or the water over it.</summary>
    private float SurfaceH(float wx, float wz)
    {
        float g = GroundH(wx, wz);
        int x = (int)MathF.Floor(wx / Tile), y = (int)MathF.Floor(wz / Tile);
        return InN(x, y) && Wet(x, y) ? MathF.Max(g, WaterAt(x, y)) : g;
    }
}
