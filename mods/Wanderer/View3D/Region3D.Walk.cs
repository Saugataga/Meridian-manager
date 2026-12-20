using Godot;

namespace Wanderer.View3D;

/// <summary>
/// Walking on the 3D land: what stands in your way (trunks, boulders, karst towers, cliffs, water off the bridges,
/// the region's edge) and the height your feet stand at (a bridge's deck over the water).
/// </summary>
internal sealed partial class Region3D
{
    private const float TrunkCell = 8f;
    private readonly Dictionary<long, List<Vector3>> trunks = new();
    /// <summary>The bridge decks' walking surface, piece by piece (centre line, at the deck's top).</summary>
    private readonly List<(Vector3 A, Vector3 B)> deckSegs = new();
    private readonly HashSet<long> built = new();

    private static long CellKey(int i, int j) => ((long)i << 32) ^ (uint)j;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Flora3D.K, float> feet = new();

    /// <summary>
    /// How wide a thing's foot is that you cannot walk through: measured from its own mesh (everything drawn below
    /// 1 m: a trunk's flare, a bush, a boulder), so it is solid just where it is seen. Grass and flowers are walked through.
    /// </summary>
    private static float Foot(Flora3D.K k) => Flora3D.IsClutter(k) ? 0f : feet.GetOrAdd(k, kind =>
    {
        Mesh3D m = Flora3D.Build(kind);
        float r = 0;
        foreach (Vector3 v in m.V)
            if (v.Y < 1.0f && v.Y > -0.5f)
                r = MathF.Max(r, new Vector2(v.X, v.Z).Length());
        // Tall, wide-crowned things (towers) are solid at their full base; a tree only at its trunk's real girth.
        // (Hanging willow strips and aerial roots are walked through: a tree is never wider than about a metre.)
        return kind is Flora3D.K.Pillar or Flora3D.K.KarstHill ? r * 0.9f
            : kind < Flora3D.K.Bush ? Math.Clamp(r * 0.85f, 0.3f, 1.1f)
            : Math.Clamp(r * 0.85f, 0.3f, 2.6f);
    });

    public int TrunkCount;

    private void BuildWalk()
    {
        foreach (var (kind, list) in Flora)
        {
            float foot = Foot(kind);
            if (foot <= 0)
                continue;
            foreach (Transform3D t in list)
            {
                float r = foot * t.Basis.X.Length();
                TrunkCount++;
                Vector3 c = new(t.Origin.X, r, t.Origin.Z);
                int i0 = (int)MathF.Floor((c.X - r) / TrunkCell), i1 = (int)MathF.Floor((c.X + r) / TrunkCell);
                int j0 = (int)MathF.Floor((c.Z - r) / TrunkCell), j1 = (int)MathF.Floor((c.Z + r) / TrunkCell);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        if (!trunks.TryGetValue(CellKey(i, j), out var l))
                            trunks[CellKey(i, j)] = l = new List<Vector3>();
                        l.Add(c);
                    }
            }
        }
        // Houses, walls, towers and the like in the settlements: whatever stands between knee and head height, on
        // a 1 m grid (the gates are gaps in the walls, so you walk in by them).
        foreach (var (_, mesh, at) in Places)
        {
            int nt = mesh.I.Count > 0 ? mesh.I.Count / 3 : mesh.V.Count / 3;
            for (int t = 0; t < nt; t++)
            {
                Vector3 a = mesh.V[mesh.I.Count > 0 ? mesh.I[t * 3] : t * 3], b = mesh.V[mesh.I.Count > 0 ? mesh.I[t * 3 + 1] : t * 3 + 1], c = mesh.V[mesh.I.Count > 0 ? mesh.I[t * 3 + 2] : t * 3 + 2];
                float y0 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), y1 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
                if (y0 > 1.8f || y1 < 0.5f)
                    continue;
                float x0 = MathF.Min(a.X, MathF.Min(b.X, c.X)), x1 = MathF.Max(a.X, MathF.Max(b.X, c.X));
                float z0 = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), z1 = MathF.Max(a.Z, MathF.Max(b.Z, c.Z));
                if (x1 - x0 > 16f || z1 - z0 > 16f)
                    continue;
                // The triangle's own footprint, sampled every ~0.4 m (a diagonal wall marks the cells along it, not
                // its whole bounding box, which would close the gateway beside it).
                float len = MathF.Max(new Vector2(b.X - a.X, b.Z - a.Z).Length(), MathF.Max(new Vector2(c.X - a.X, c.Z - a.Z).Length(), new Vector2(c.X - b.X, c.Z - b.Z).Length()));
                int steps = Math.Clamp((int)MathF.Ceiling(len / 0.4f), 1, 64);
                for (int u = 0; u <= steps; u++)
                    for (int v = 0; v <= steps - u; v++)
                    {
                        float fu = (float)u / steps, fv = (float)v / steps;
                        Vector3 pt = a + (b - a) * fu + (c - a) * fv;
                        built.Add(CellKey((int)MathF.Floor(at.X + pt.X), (int)MathF.Floor(at.Z + pt.Z)));
                    }
            }
        }
    }

    /// <summary>Test: the middle of each bridge, and each road end (where a road leaves the region or meets a place).</summary>
    public List<Vector3> BridgeSpots()
    {
        var o = new List<Vector3>();
        foreach (RoadPath p in paths)
            for (int k = 0; k < p.P.Count; k++)
                if (p.Bridge[k] && (k == 0 || !p.Bridge[k - 1]))
                {
                    int e = k;
                    while (e + 1 < p.P.Count && p.Bridge[e + 1])
                        e++;
                    o.Add(p.P[(k + e) / 2]);
                }
        return o;
    }

    public List<Vector3> RoadEnds()
    {
        var o = new List<Vector3>();
        foreach (RoadPath p in paths)
            if (p.P.Count > 1)
            {
                o.Add(p.P[0]);
                o.Add(p.P[^1]);
            }
        return o;
    }

    /// <summary>
    /// The bridge deck under a point, if you are on one: the deck's top there (sloping with its ramps and arch),
    /// within the parapets.
    /// </summary>
    private float? DeckAt(float x, float z)
    {
        float lim = RoadHalf + 0.6f - 0.35f, best = lim;
        float? y = null;
        var pt = new Vector2(x, z);
        foreach (var (a3, b3) in deckSegs)
        {
            Vector2 a = new(a3.X, a3.Z), b = new(b3.X, b3.Z), ab = b - a;
            float t = Math.Clamp((pt - a).Dot(ab) / Math.Max(ab.LengthSquared(), 1e-4f), 0f, 1f);
            float d = pt.DistanceTo(a + ab * t);
            if (d < best)
            {
                best = d;
                y = Mathf.Lerp(a3.Y, b3.Y, t);
            }
        }
        return y;
    }

    /// <summary>The height your feet stand at: the ground, or a bridge's deck.</summary>
    public float WalkY(float x, float z)
    {
        float g = SurfaceY(x, z);
        return DeckAt(x, z) is float d ? MathF.Max(g, d) : MathF.Max(g, 0f);
    }

    /// <summary>Whether something stops you at a point: water (off a bridge), a cliff, a trunk or boulder, the edge.</summary>
    public bool Blocks(float x, float z)
    {
        float half = HalfM - 30f;
        if (MathF.Abs(x) > half || MathF.Abs(z) > half)
            return true;
        float y = SurfaceY(x, z);
        if (y < WaterLine - 0.15f)
            return DeckAt(x, z) == null;
        // Too steep to climb: about 55 degrees and more.
        const float e = 1.5f;
        float gx = (SurfaceY(x + e, z) - SurfaceY(x - e, z)) / (2 * e), gz = (SurfaceY(x, z + e) - SurfaceY(x, z - e)) / (2 * e);
        if (gx * gx + gz * gz > 1.45f * 1.45f && DeckAt(x, z) == null)
            return true;
        if (built.Contains(CellKey((int)MathF.Floor(x), (int)MathF.Floor(z))))
            return true;
        if (trunks.TryGetValue(CellKey((int)MathF.Floor(x / TrunkCell), (int)MathF.Floor(z / TrunkCell)), out var l))
            foreach (Vector3 c in l)
            {
                float dx = c.X - x, dz = c.Z - z;
                if (dx * dx + dz * dz < (c.Y + 0.3f) * (c.Y + 0.3f))
                    return true;
            }
        return false;
    }
}
