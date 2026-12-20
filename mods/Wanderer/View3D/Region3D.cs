using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using Noise = Wanderer.Core.Noise;

namespace Wanderer.View3D;

/// <summary>
/// One region of the land in 3D, built on a worker thread from Wanderer's own land (the same field, grounds and
/// places as the 2D map): heights in metres, flat-shaded chunks coloured like a blue-green landscape painting,
/// settlement pads, roads, the shore map for the water, and where every tree and stone stands.
/// Coordinates are metres around the region's centre (x east, z south, y up).
/// </summary>
internal sealed partial class Region3D
{
    /// <summary>One land cell is 17 m, so a person (0.1 cell) is 1.7 m.</summary>
    public const float MetresPerCell = 17f;

    /// <summary>Squares per chunk side (each square half a cell, 8.5 m).</summary>
    private const int ChunkQuads = 64;

    public readonly record struct Pad(Place Place, Vector2 G, float R, float Y, Color? Col);

    /// <summary>The sun's bearing (degrees about the vertical, from +z toward +x); the time of day only raises or lowers it.</summary>
    public const float SunAzimuthDeg = -35f;

    public readonly Atlas Atlas;
    public readonly Vector2 CentreG;
    public readonly float HalfG;
    public readonly float M;
    private readonly TerrainShader sh;
    private readonly LandField f;
    private readonly int q;
    private readonly float stepG;
    private readonly Vector2 originG;
    private readonly float[] h;
    private readonly float[] ao;
    public readonly List<Pad> Pads = new();

    // What the builder hands to the main thread.
    public readonly List<Mesh3D> Chunks = new();
    public readonly List<(Pad Pad, Mesh3D Mesh, Vector3 At)> Places = new();
    public Mesh3D Roads = new();
    public readonly Dictionary<Flora3D.K, List<Transform3D>> Flora = new();
    public byte[] Shore = Array.Empty<byte>();
    public int ShoreSize;
    public float SizeM => q * stepG * M;
    public int Triangles;

    private static readonly float[] AmpM = { 22f, 26f, 420f, 320f, 18f, 110f, 3f, 70f, 3f, 30f, 22f, 90f, 140f };

    public Region3D(Atlas atlas, Vector2 centreG, float halfCells)
    {
        Atlas = atlas;
        sh = atlas.Shader;
        f = atlas.Land;
        M = MetresPerCell / f.Cell;
        CentreG = centreG;
        stepG = f.Cell * 0.5f;
        q = ((int)(halfCells * 2 / 0.5f) / ChunkQuads) * ChunkQuads;
        HalfG = q * stepG / 2;
        originG = centreG - new Vector2(HalfG, HalfG);
        h = new float[(q + 1) * (q + 1)];
        ao = new float[(q + 1) * (q + 1)];
    }

    public Vector3 Local(Vector2 g, float y) => new((g.X - CentreG.X) * M, y, (g.Y - CentreG.Y) * M);
    public Vector2 Game(float x, float z) => CentreG + new Vector2(x / M, z / M);

    // --- Height ----------------------------------------------------------------------------------------

    // Relief per ground, in metres:          Grass Forest Mount Snow Desert Ash Marsh Hills Lake Jade Isle Nether Demon
    private static readonly float[] SwellM = { 14f, 18f, 30f, 30f, 10f, 20f, 2f, 30f, 3f, 28f, 12f, 18f, 22f };
    private static readonly float[] RollM = { 4f, 5f, 10f, 9f, 6f, 6f, 0.5f, 9f, 1f, 8f, 4f, 6f, 7f };
    private static readonly float[] ValeM = { 7f, 9f, 0f, 0f, 3f, 8f, 0f, 14f, 0f, 0f, 6f, 10f, 10f };

    /// <summary>Steepest slope the land may keep (rise per metre of run): about 45 degrees.</summary>
    private const float Talus = 1.0f;

    private float[] raw = Array.Empty<float>();
    private float[] talus = Array.Empty<float>();

    /// <summary>Fengcong karst: rounded cones on a jittered ~70 m lattice, 30-110 m tall, the land between them low.</summary>
    private float Karst(float x, float z)
    {
        const float C = 72f;
        int ci = (int)MathF.Floor(x / C), cj = (int)MathF.Floor(z / C);
        float best = 0;
        for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                int i = ci + di, j = cj + dj;
                if (Noise.Hash(i, j, f.Seed + 301) < 0.18f)
                    continue;
                float px = (i + 0.2f + 0.6f * Noise.Hash(i, j, f.Seed + 302)) * C, pz = (j + 0.2f + 0.6f * Noise.Hash(i, j, f.Seed + 303)) * C;
                float r = 30f + 22f * Noise.Hash(i, j, f.Seed + 304), ht = 30f + 80f * Noise.Hash(i, j, f.Seed + 305);
                float d = MathF.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / r;
                if (d >= 1f)
                    continue;
                // A dome with steep flanks: flat-ish top, then falling away.
                float v = ht * MathF.Pow(1f - d * d, 1.3f);
                best = MathF.Max(best, v);
            }
        return best;
    }

    /// <summary>Granite spire clusters: a few needle peaks on a ~380 m lattice, 90-220 m above the range.</summary>
    private float Spires(float x, float z)
    {
        const float C = 380f;
        int ci = (int)MathF.Floor(x / C), cj = (int)MathF.Floor(z / C);
        float best = 0;
        for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                int i = ci + di, j = cj + dj;
                if (Noise.Hash(i, j, f.Seed + 401) > 0.6f)
                    continue;
                int count = 1 + (int)(Noise.Hash(i, j, f.Seed + 402) * 3f);
                float cx = (i + 0.3f + 0.4f * Noise.Hash(i, j, f.Seed + 403)) * C, cz = (j + 0.3f + 0.4f * Noise.Hash(i, j, f.Seed + 404)) * C;
                for (int s = 0; s < count; s++)
                {
                    float a = Noise.Hash(i * 7 + s, j, f.Seed + 405) * Mathf.Tau, off = s == 0 ? 0 : 50f + 40f * Noise.Hash(i, j * 5 + s, f.Seed + 406);
                    float px = cx + MathF.Cos(a) * off, pz = cz + MathF.Sin(a) * off;
                    float r = 45f + 35f * Noise.Hash(i + s, j, f.Seed + 407), ht = (90f + 130f * Noise.Hash(i, j + s, f.Seed + 408)) * (s == 0 ? 1f : 0.7f);
                    float d = MathF.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / r;
                    if (d >= 1f)
                        continue;
                    // A needle: sharp at the top, broad at the foot, a little lobed.
                    float lob = 1f + 0.18f * MathF.Sin(MathF.Atan2(z - pz, x - px) * 3f + s);
                    float v = ht * MathF.Pow(Math.Clamp(1f - d * lob, 0f, 1f), 1.8f);
                    best = MathF.Max(best, v);
                }
            }
        return best;
    }

    /// <summary>
    /// The land's heightmap in metres, before any place is levelled. Each ground's character (how mountainous,
    /// how rolling) is blurred over about 150 m so ranges rise out of their foothills instead of standing up at a
    /// cell's edge. Mountains are winding ridged ranges about 900 m from ridge to ridge, sharp at the crest and
    /// broad in the valleys; open land has swells, low rolls and stream valleys. Last, loose ground slides until no
    /// slope is steeper than the talus, so the land can never stand in a wall.
    /// </summary>
    private void Terrain()
    {
        int n = q + 1;
        var amp = new float[n * n];
        var swell = new float[n * n];
        var roll = new float[n * n];
        var vale = new float[n * n];
        var baseH = new float[n * n];
        var jade = new float[n * n];
        talus = new float[n * n];
        Span<Ground> s = stackalloc Ground[4];
        Span<float> w = stackalloc float[4];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = i + j * n;
                float gx = originG.X + i * stepG, gy = originG.Y + j * stepG;
                float hl = sh.Height(gx, gy, false);
                if (hl <= 0)
                {
                    baseH[k] = MathF.Max(-40f, hl * 60f);
                    continue;
                }
                baseH[k] = 1.5f + 28f * MathF.Min(hl, 1f);
                float inland = Math.Clamp(hl * 6f, 0f, 1f);
                sh.Blend(gx, gy, s, w);
                for (int c = 0; c < 4; c++)
                {
                    int g = (int)s[c];
                    if (s[c] == Ground.Jade)
                        jade[k] += w[c] * inland;
                    amp[k] += AmpM[g] * w[c] * inland;
                    swell[k] += SwellM[g] * w[c] * inland;
                    roll[k] += RollM[g] * w[c] * inland;
                    vale[k] += ValeM[g] * w[c] * inland;
                }
            }
        // How deep each point lies inside the high country (mountain, snow, jade, ash and demon ground), and
        // how far outside it: the shape of the ranges, from the map itself.
        var (inside, outside) = Depths(n);
        // Lesser ground (hills, grass) keeps a gentle relief of its own; only the high country makes ranges.
        var hills = new float[n * n];
        for (int k = 0; k < n * n; k++)
            if (amp[k] < 85f)
            {
                hills[k] = amp[k] * 0.45f;
                amp[k] = 0;
            }
        // Mountains rise over ~150 m from their foot, the gentler reliefs over ~60 m.
        Blur(amp, n, 9, 3);
        Blur(swell, n, 4, 2);
        Blur(roll, n, 4, 2);
        Blur(vale, n, 4, 2);
        Blur(jade, n, 4, 2);

        raw = new float[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = i + j * n;
                float y = baseH[k];
                if (y > 0)
                {
                    float u = (originG.X + i * stepG) / f.Cell, v = (originG.Y + j * stepG) / f.Cell;
                    y += swell[k] * (0.5f + 0.5f * Noise.Fbm(u * 0.085f, v * 0.085f, f.Seed + 61, 3));
                    y += roll[k] * (0.5f + 0.5f * Noise.Fbm(u * 0.22f, v * 0.22f, f.Seed + 47, 3));
                    float c = MathF.Abs(Noise.Fbm(u * 0.05f + 13.1f, v * 0.05f - 7.7f, f.Seed + 71, 3));
                    y -= vale[k] * Smooth(1f - c / 0.1f);
                    if (amp[k] > 0.5f)
                    {
                        // Ranges: height grows with depth inside the high country, so the edges are foothills
                        // and the peaks stand where the range is widest; the ridged shape rides on that.
                        float e = 1f - MathF.Exp(-inside[k] / 380f);
                        float foot = 0.1f * MathF.Exp(-outside[k] / 140f);
                        y += amp[k] * (foot + e * (0.25f + 0.75f * Range(u, v)));
                    }
                    y += hills[k] * (0.5f + 0.5f * Noise.Fbm(u * 0.05f, v * 0.05f, f.Seed + 83, 3));
                    float xm = u * f.Cell * M, zm = v * f.Cell * M;
                    talus[k] = 1f;
                    // Jade ground: a forest of rounded limestone cones (fengcong karst), steep-sided on purpose.
                    if (jade[k] > 0.05f)
                    {
                        float kc = Karst(xm, zm);
                        y += jade[k] * kc;
                        if (kc > 8f)
                            talus[k] = 2.0f;
                    }
                    // The heart of a great range: clusters of granite spires (Huangshan), cliffs on purpose.
                    if (amp[k] > 200f && inside[k] > 220f)
                    {
                        float sp = Spires(xm, zm) * Smooth((inside[k] - 220f) / 200f) * (amp[k] / 420f);
                        y += sp;
                        if (sp > 10f)
                            talus[k] = 2.6f;
                    }
                    y = MathF.Max(y, 0.6f);
                }
                raw[k] = y;
            }
        // Gullies and spurs down every slope, from the land's own steepness (Johansen's erosion filter).
        ErosionFilter.Apply(raw, n, stepG * M, originG.X * M, originG.Y * M, null, f.Seed + 7001);
        Slide(raw, n, Talus * stepG * M, 60, talus);
    }

    /// <summary>
    /// Distances in metres inside and outside the high country, per vertex. The mask is taken on the land cells
    /// over the region and 800 m round it (so a range crossing the edge does not sag there), then two chamfer
    /// sweeps give the distance to its edge from either side.
    /// </summary>
    private (float[] Inside, float[] Outside) Depths(int n)
    {
        float cellG = f.Cell, margin = 800f / M;
        Vector2 o = originG - new Vector2(margin, margin);
        int cn = (int)MathF.Ceiling((q * stepG + 2 * margin) / cellG) + 1;
        var mask = new bool[cn * cn];
        Span<Ground> s = stackalloc Ground[4];
        Span<float> w = stackalloc float[4];
        for (int j = 0; j < cn; j++)
            for (int i = 0; i < cn; i++)
            {
                float gx = o.X + i * cellG, gy = o.Y + j * cellG;
                if (sh.Height(gx, gy, false) <= 0)
                    continue;
                sh.Blend(gx, gy, s, w);
                float high = 0;
                for (int c = 0; c < 4; c++)
                    if (AmpM[(int)s[c]] >= 85f)
                        high += w[c];
                mask[i + j * cn] = high >= 0.5f;
            }
        float cellM = cellG * M;
        float[] din = Chamfer(mask, cn, true, cellM), dout = Chamfer(mask, cn, false, cellM);
        var inside = new float[n * n];
        var outside = new float[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float fx = (originG.X + i * stepG - o.X) / cellG, fy = (originG.Y + j * stepG - o.Y) / cellG;
                inside[i + j * n] = Bilinear(din, cn, fx, fy);
                outside[i + j * n] = Bilinear(dout, cn, fx, fy);
            }
        return (inside, outside);
    }

    /// <summary>Distance in metres to the nearest cell not in the set (3-4 chamfer, two sweeps).</summary>
    private static float[] Chamfer(bool[] mask, int n, bool of, float cellM)
    {
        var d = new float[n * n];
        const float Big = 1e6f;
        for (int k = 0; k < d.Length; k++)
            d[k] = mask[k] == of ? Big : 0f;
        float a = cellM, b = cellM * 1.4142f;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = i + j * n;
                if (d[k] == 0) continue;
                float v = d[k];
                if (i > 0) v = MathF.Min(v, d[k - 1] + a);
                if (j > 0) v = MathF.Min(v, d[k - n] + a);
                if (i > 0 && j > 0) v = MathF.Min(v, d[k - n - 1] + b);
                if (i < n - 1 && j > 0) v = MathF.Min(v, d[k - n + 1] + b);
                d[k] = v;
            }
        for (int j = n - 1; j >= 0; j--)
            for (int i = n - 1; i >= 0; i--)
            {
                int k = i + j * n;
                if (d[k] == 0) continue;
                float v = d[k];
                if (i < n - 1) v = MathF.Min(v, d[k + 1] + a);
                if (j < n - 1) v = MathF.Min(v, d[k + n] + a);
                if (i < n - 1 && j < n - 1) v = MathF.Min(v, d[k + n + 1] + b);
                if (i > 0 && j < n - 1) v = MathF.Min(v, d[k + n - 1] + b);
                d[k] = v;
            }
        for (int k = 0; k < d.Length; k++)
            if (d[k] >= Big) d[k] = 4000f;
        return d;
    }

    private static float Bilinear(float[] a, int n, float fx, float fy)
    {
        fx = Math.Clamp(fx, 0f, n - 1.001f);
        fy = Math.Clamp(fy, 0f, n - 1.001f);
        int i = (int)fx, j = (int)fy;
        fx -= i;
        fy -= j;
        return Mathf.Lerp(Mathf.Lerp(a[i + j * n], a[i + 1 + j * n], fx), Mathf.Lerp(a[i + (j + 1) * n], a[i + 1 + (j + 1) * n], fx), fy);
    }

    /// <summary>
    /// A mountain range's shape at a point, 0 in the valleys to 1 at the crests: domain-warped ridged noise with a
    /// smooth fold (no crease one vertex wide) and no feature finer than about 55 m, which the mesh can show.
    /// </summary>
    private float Range(float u, float v)
    {
        // In metres, so the scales are honest.
        float x = u * f.Cell * M, z = v * f.Cell * M;
        float wx = x + 260f * Noise.Fbm(x / 1400f, z / 1400f, f.Seed + 201, 2);
        float wz = z + 260f * Noise.Fbm(x / 1400f + 5.2f, z / 1400f - 1.3f, f.Seed + 203, 2);
        float sum = 0, amp = 0.5f, norm = 0, weight = 1, px = wx / 880f, pz = wz / 880f;
        for (int o = 0; o < 4; o++)
        {
            float g = Noise.Gradient(px, pz, f.Seed + 211 + (uint)o * 131);
            float r = 1f - MathF.Sqrt(g * g + 0.012f);
            r *= r;
            r *= weight;
            weight = Math.Clamp(r * 1.5f, 0f, 1f);
            sum += r * amp;
            norm += amp;
            (px, pz) = (px * 1.70f - pz * 1.06f + 5.3f, px * 1.06f + pz * 1.70f + 11.9f);
            amp *= 0.5f;
        }
        float ridge = Math.Clamp(sum / norm / 0.8f, 0f, 1f);
        return MathF.Pow(ridge, 1.5f);
    }

    /// <summary>A box blur in place, <paramref name="passes"/> times (three passes come close to a gaussian).</summary>
    private static void Blur(float[] a, int n, int radius, int passes)
    {
        var tmp = new float[a.Length];
        for (int p = 0; p < passes; p++)
        {
            for (int j = 0; j < n; j++)
            {
                float sum = 0;
                int cnt = 0;
                for (int i = -radius; i <= radius; i++)
                    if (i >= 0 && i < n) { sum += a[i + j * n]; cnt++; }
                for (int i = 0; i < n; i++)
                {
                    tmp[i + j * n] = sum / cnt;
                    int add = i + radius + 1, rem = i - radius;
                    if (add < n) { sum += a[add + j * n]; cnt++; }
                    if (rem >= 0) { sum -= a[rem + j * n]; cnt--; }
                }
            }
            for (int i = 0; i < n; i++)
            {
                float sum = 0;
                int cnt = 0;
                for (int j = -radius; j <= radius; j++)
                    if (j >= 0 && j < n) { sum += tmp[i + j * n]; cnt++; }
                for (int j = 0; j < n; j++)
                {
                    a[i + j * n] = sum / cnt;
                    int add = j + radius + 1, rem = j - radius;
                    if (add < n) { sum += tmp[i + add * n]; cnt++; }
                    if (rem >= 0) { sum -= tmp[i + rem * n]; cnt--; }
                }
            }
        }
    }

    /// <summary>
    /// Thermal erosion: wherever a point stands more than <paramref name="maxStep"/> above a neighbour, half the
    /// excess slides down to it, until no slope is steeper than the talus. Ground below the sea stays put.
    /// </summary>
    private static void Slide(float[] y, int n, float maxStep, int iterations, float[] mult)
    {
        float diag = maxStep * 1.41421f;
        for (int it = 0; it < iterations; it++)
        {
            bool moved = false;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = i + j * n;
                    for (int d = 0; d < 4; d++)
                    {
                        int di = d switch { 0 => 1, 1 => 0, 2 => 1, _ => -1 }, dj = d switch { 0 => 0, 1 => 1, _ => 1 };
                        int ii = i + di, jj = j + dj;
                        if (ii < 0 || jj >= n || ii >= n)
                            continue;
                        int kk = ii + jj * n;
                        float lim = (d < 2 ? maxStep : diag) * MathF.Max(mult[k], mult[kk]);
                        float diff = y[k] - y[kk];
                        if (MathF.Abs(diff) <= lim)
                            continue;
                        float move = (MathF.Abs(diff) - lim) * 0.5f * MathF.Sign(diff);
                        y[k] -= move;
                        y[kk] += move;
                        moved = true;
                    }
                }
            if (!moved)
                break;
        }
    }

    /// <summary>The unlevelled heightmap at a point (bilinear), for a place's pad.</summary>
    private float RawAt(float gx, float gy)
    {
        int n = q + 1;
        float fx = Math.Clamp((gx - originG.X) / stepG, 0f, q - 0.001f), fz = Math.Clamp((gy - originG.Y) / stepG, 0f, q - 0.001f);
        int i = (int)fx, j = (int)fz;
        fx -= i;
        fz -= j;
        float a = raw[i + j * n], b = raw[i + 1 + j * n], c = raw[i + (j + 1) * n], d = raw[i + 1 + (j + 1) * n];
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Split a square along the diagonal whose ends are closer in height: it follows ridges and valleys.</summary>
    private bool Flip(int i, int j) => MathF.Abs(H(i, j) - H(i + 1, j + 1)) <= MathF.Abs(H(i + 1, j) - H(i, j + 1));

    /// <summary>The height of the drawn surface (the facets themselves) at a point, in metres.</summary>
    public float SurfaceY(float x, float z)
    {
        float gx = (x / M + CentreG.X - originG.X) / stepG, gz = (z / M + CentreG.Y - originG.Y) / stepG;
        int i = Math.Clamp((int)MathF.Floor(gx), 0, q - 1), j = Math.Clamp((int)MathF.Floor(gz), 0, q - 1);
        float fx = Math.Clamp(gx - i, 0, 1), fz = Math.Clamp(gz - j, 0, 1);
        float a = H(i, j), b = H(i + 1, j), c = H(i, j + 1), d = H(i + 1, j + 1);
        if (Flip(i, j))
            // Triangles a-b-d and a-d-c.
            return fx >= fz ? a + (b - a) * fx + (d - b) * fz : a + (d - c) * fx + (c - a) * fz;
        // Triangles a-b-c and b-d-c.
        return fx + fz <= 1 ? a + (b - a) * fx + (c - a) * fz : d + (c - d) * (1 - fx) + (b - d) * (1 - fz);
    }

    private float H(int i, int j) => h[i + j * (q + 1)];

    /// <summary>The highest point of the region, in local metres.</summary>
    public Vector3 Peak()
    {
        int best = (q / 2) * (q + 2), n = q + 1, m = q / 5;
        for (int k = 0; k < h.Length; k++)
        {
            int i = k % n, j = k / n;
            if (i < m || j < m || i > q - m || j > q - m)
                continue;
            if (h[k] > h[best])
                best = k;
        }
        return V(best % (q + 1), best / (q + 1));
    }

    // --- Building --------------------------------------------------------------------------------------

    public void Build()
    {
        // Places stand on level pads.
        Terrain();
        foreach (Place p in Atlas.Places)
        {
            if (MathF.Abs(p.P.X - CentreG.X) > HalfG + f.Cell * 4 || MathF.Abs(p.P.Y - CentreG.Y) > HalfG + f.Cell * 4)
                continue;
            float r = Kit3D.Footprint(p.Type);
            // A settlement is only raised where all of it (and its skirt) fits inside the region.
            Vector3 lp = Local(p.P, 0);
            if (r > 0 && (MathF.Abs(lp.X) > HalfG * M - r - 50f || MathF.Abs(lp.Z) > HalfG * M - r - 50f))
                continue;
            float y = RawAt(p.P.X, p.P.Y);
            if (r > 0)
                y = MathF.Max(2.5f, y);
            Pads.Add(new Pad(p, p.P, r, y, Kit3D.PadColor(p.Type)));
        }
        // Places set too close for their walls are pushed apart; close neighbours share a level.
        ResolvePads();

        for (int j = 0; j <= q; j++)
            for (int i = 0; i <= q; i++)
                h[i + j * (q + 1)] = Levelled(i, j);
        // Roads are routed over the land and cut into it before anything else stands on it.
        BuildRoads();
        // Hollows and creases go darker: the height against its neighbourhood's average.
        for (int j = 0; j <= q; j++)
            for (int i = 0; i <= q; i++)
            {
                float sum = 0;
                int n = 0;
                for (int dj = -3; dj <= 3; dj += 3)
                    for (int di = -3; di <= 3; di += 3)
                    {
                        int ii = Math.Clamp(i + di, 0, q), jj = Math.Clamp(j + dj, 0, q);
                        sum += H(ii, jj);
                        n++;
                    }
                float cav = Math.Clamp((sum / n - H(i, j)) / 22f, 0f, 1f);
                ao[i + j * (q + 1)] = 1f - 0.45f * cav;
            }

        Horizons();
        // The road surface takes the land's colour and shade under its edges, so it comes after both.
        RoadMesh();
        BuildStreets();
        // Growth first: the ground under the woods is shaded from it.
        BuildFlora();
        ShadeUnderGrowth();

        for (int cj = 0; cj < q / ChunkQuads; cj++)
            for (int ci = 0; ci < q / ChunkQuads; ci++)
                Chunks.Add(Chunk(ci, cj));
        Edge();

        foreach (Pad p in Pads)
        {
            if (p.R <= 0 && p.Place.Type != LocationType.SpiritVein)
                continue;
            var m = new Mesh3D();
            Vector3 at = Local(p.G, p.Y);
            Kit3D.Place(m, p.Place, Vector3.Zero, (x, z) => SurfaceY(at.X + x, at.Z + z) - p.Y, GatesOf(p), p.R);
            Places.Add((p, m, at));
            Triangles += m.Triangles;
        }
        BuildShore();
        BuildWalk();
        foreach (var c in Chunks)
            Triangles += c.Triangles;
        Triangles += Roads.Triangles + Bridges.Triangles + Streets.Triangles;
    }

    /// <summary>
    /// Baked shade: the ground darkens under tree crowns and in the lee of settlements, so woods and towns sit
    /// with weight on the land without a shadow pass (cheap on any device).
    /// </summary>
    private void ShadeUnderGrowth()
    {
        int n = q + 1;
        var cover = new float[n * n];
        float cellM = stepG * M, half = q * stepG * M / 2;
        foreach (var (kind, list) in Flora)
        {
            float weight = kind is Flora3D.K.Pillar or Flora3D.K.KarstHill ? 0.6f : Flora3D.CastsShade(kind) ? (Flora3D.IsClutter(kind) ? 0f : 0.3f) : 0f;
            if (weight <= 0)
                continue;
            foreach (Transform3D t in list)
            {
                int i = (int)MathF.Round((t.Origin.X + half) / cellM), j = (int)MathF.Round((t.Origin.Z + half) / cellM);
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di, jj = j + dj;
                        if (ii < 0 || jj < 0 || ii >= n || jj >= n)
                            continue;
                        cover[ii + jj * n] += weight * (di == 0 && dj == 0 ? 1f : 0.35f);
                    }
            }
        }
        foreach (Pad p in Pads)
        {
            if (p.R <= 0)
                continue;
            Vector3 c = Local(p.G, 0);
            int r = (int)(p.R / cellM) + 1, ci = (int)MathF.Round((c.X + half) / cellM), cj = (int)MathF.Round((c.Z + half) / cellM);
            for (int j = cj - r; j <= cj + r; j++)
                for (int i = ci - r; i <= ci + r; i++)
                    if (i >= 0 && j >= 0 && i < n && j < n && new Vector2(i - ci, j - cj).Length() * cellM < p.R)
                        cover[i + j * n] += 0.18f;
        }
        for (int k = 0; k < cover.Length; k++)
            ao[k] *= 1f - 0.42f * MathF.Min(cover[k], 1f);
    }

    /// <summary>
    /// A chunk of smooth land: shared vertices with normals from the heightmap's slope and colours blended
    /// vertex to vertex, each square split along the diagonal that follows the land (ridge or valley).
    /// </summary>
    private Mesh3D Chunk(int ci, int cj)
    {
        var m = new Mesh3D();
        int i0 = ci * ChunkQuads, j0 = cj * ChunkQuads, w = ChunkQuads + 1;
        for (int j = j0; j <= j0 + ChunkQuads; j++)
            for (int i = i0; i <= i0 + ChunkQuads; i++)
            {
                Vector3 p = V(i, j);
                Vector3 n = Normal(i, j);
                float occl = ao[i + j * (q + 1)];
                Color col = FaceColor(p, n, i, j);
                col = new Color(col.R * Mathf.Lerp(0.62f, 1f, occl), col.G * Mathf.Lerp(0.64f, 1f, occl), col.B * Mathf.Lerp(0.8f, 1f, occl));
                // Worn, trodden verges along the roads.
                float rd = roadNear.Length > 0 ? roadNear[i + j * (q + 1)] : 9999f;
                if (rd < 6f)
                    col = col.Lerp(Verge, (1f - Smooth((rd - 2f) / 4f)) * 0.22f);
                // The colour's alpha carries the sun's horizon here (1 = open sky) for the shader.
                col.A = 1f - horizon[i + j * (q + 1)];
                m.V.Add(p);
                m.N.Add(n);
                m.C.Add(col);
                m.U.Add(Vector2.Zero);
            }
        for (int j = 0; j < ChunkQuads; j++)
            for (int i = 0; i < ChunkQuads; i++)
            {
                int a = i + j * w, b = a + 1, c = a + w, d = c + 1;
                if (Flip(i0 + i, j0 + j))
                    m.I.AddRange(new[] { a, b, d, a, d, c });
                else
                    m.I.AddRange(new[] { a, b, c, b, d, c });
            }
        return m;
    }

    private float[] horizon = Array.Empty<float>();

    /// <summary>
    /// Baked terrain shadow: for every vertex, the steepest rise of the land toward the sun's bearing within
    /// ~1.2 km, as an elevation angle (0..1 of a right angle). The shader lights a point only while the sun stands
    /// above its horizon, so ridges throw their shadows into the valleys at any hour, with no shadow map.
    /// </summary>
    private void Horizons()
    {
        int n = q + 1;
        horizon = new float[n * n];
        float az = Mathf.DegToRad(SunAzimuthDeg);
        float dx = MathF.Sin(az), dz = MathF.Cos(az);
        float step = CellM;
        int steps = (int)(1200f / step);
        Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = -HalfM + i * CellM, z = -HalfM + j * CellM, h0 = H(i, j);
                float best = 0;
                for (int s = 1; s <= steps; s++)
                {
                    float t = s * step, px = x + dx * t, pz = z + dz * t;
                    if (MathF.Abs(px) > HalfM || MathF.Abs(pz) > HalfM)
                        break;
                    float rise = (SampleH(px, pz) - h0) / t;
                    if (rise > best)
                        best = rise;
                }
                horizon[i + j * n] = MathF.Atan(best) / (MathF.PI / 2);
            }
        });
    }

    private Vector3 Normal(int i, int j)
    {
        float l = H(Math.Max(i - 1, 0), j), r = H(Math.Min(i + 1, q), j), u = H(i, Math.Max(j - 1, 0)), d = H(i, Math.Min(j + 1, q));
        float s = stepG * M;
        return new Vector3((l - r) / (2 * s), 1f, (u - d) / (2 * s)).Normalized();
    }

    private Vector3 V(int i, int j) => new((originG.X + i * stepG - CentreG.X) * M, H(i, j), (originG.Y + j * stepG - CentreG.Y) * M);

    /// <summary>A cliff of dark rock under the region's edge, so it reads as a diorama's cut side.</summary>
    private void Edge()
    {
        var m = new Mesh3D();
        Color rock = Palette.Hex(0x3a3a40);
        for (int k = 0; k < q; k++)
        {
            foreach (var (i0, j0, i1, j1, out_) in new[] { (k, 0, k + 1, 0, Vector3.Forward), (q, k, q, k + 1, Vector3.Right), (k + 1, q, k, q, Vector3.Back), (0, k + 1, 0, k, Vector3.Left) })
            {
                Vector3 a = V(i0, j0), b = V(i1, j1);
                float low = -60f;
                m.QuadFacing(a, b, new Vector3(b.X, low, b.Z), new Vector3(a.X, low, a.Z), out_, rock.Darkened(k % 2 * 0.05f));
            }
        }
        Chunks.Add(m);
    }

    private void Face(Mesh3D m, Vector3 a, Vector3 b, Vector3 c, float occl, int i, int j, int half)
    {
        Vector3 n = (c - a).Cross(b - a).Normalized();
        Vector3 mid = (a + b + c) / 3f;
        Color col = FaceColor(mid, n, i * 2 + half, j);
        col = new Color(col.R * Mathf.Lerp(0.62f, 1f, occl), col.G * Mathf.Lerp(0.64f, 1f, occl), col.B * Mathf.Lerp(0.8f, 1f, occl));
        m.Tri(a, b, c, col);
    }

    // The art bible's biome table: lit ground, slope, crest (7.1).
    private static readonly Color[] Lit = Hexes(0x93b066, 0x6f9a52, 0x9a9478, 0xb8bcae, 0xd8b47a, 0x6e6460, 0x7f8a5a, 0x9fb06e, 0x98b27a, 0x7a8e86, 0xa6bb86, 0x5e4e5a, 0x6a3e36);
    private static readonly Color[] Slope = Hexes(0x7fa35e, 0x4a7f4e, 0x5f8a72, 0x8a988e, 0xc49a62, 0x5a504e, 0x5e6e4a, 0x76a064, 0x6f9a72, 0x4e7e72, 0x6fa08a, 0x4a3e4a, 0x5a2e2a);
    private static readonly Color[] Crest = Hexes(0x5f8f72, 0x3a6a5e, 0x3b6b9e, 0xc8d4e0, 0xb07e52, 0x4a4248, 0x4f6a5a, 0x5a8c7e, 0x5a8a96, 0x3a7a72, 0x4f84b0, 0x3a3048, 0x4a1e1a);
    private static readonly Color Cliff = Palette.Hex(0x76716c), CliffHigh = Palette.Hex(0x4a5a78), Snow = Palette.Hex(0xeef0f4), Sand = Palette.Hex(0xd6c296), Road = Palette.Hex(0x9c8a68), Meadow = Palette.Hex(0x4f7e44), Pale = Palette.Hex(0xb8c07a);

    private static Color[] Hexes(params uint[] v) => v.Select(Palette.Hex).ToArray();

    private Color FaceColor(Vector3 p, Vector3 n, int i, int j)
    {
        Vector2 g = Game(p.X, p.Z);
        float y = p.Y;
        if (y < -0.5f)
            return Sand.Darkened(Math.Clamp(-y / 30f, 0f, 0.5f));
        foreach (Pad pad in Pads)
            if (pad.Col is { } pc && g.DistanceTo(pad.G) * M < pad.R + 2f)
                return pc.Darkened(Mesh3D.Hash(i, j) * 0.06f);

        Ground gr = sh.Dominant(g.X, g.Y);
        int k = (int)gr;
        float slope = 1f - n.Y;
        // Qinglü: ochre underlayer at the foot, malachite on the slopes, azurite on the crests.
        float hi = Smooth((y - 25f) / 320f);
        Color col = Lit[k].Lerp(Slope[k], Math.Clamp(slope * 2.2f + hi * 0.5f, 0f, 1f));
        col = col.Lerp(Crest[k], Smooth((y - 140f) / 260f) * 0.85f);
        // Meadow patches: darker swales and sunlit pale stretches, so open land is never one flat tone.
        if (gr is Ground.Grass or Ground.Hills or Ground.Forest or Ground.Lake or Ground.Isle)
        {
            float patch = Noise.Fbm(g.X / f.Cell * 1.4f, g.Y / f.Cell * 1.4f, f.Seed + 91, 3);
            col = col.Lerp(Meadow, Math.Clamp(patch * 2.2f, 0f, 1f) * 0.55f);
            col = col.Lerp(Pale, Math.Clamp(-patch * 2.2f, 0f, 1f) * 0.35f);
            if (gr == Ground.Forest)
                col = col.Lerp(Meadow.Darkened(0.25f), 0.35f);
        }
        // Farmland round the towns and estates: strips of crop in muted greens and ripe ochre, draped on the land.
        if (n.Y > 0.94f && Fields(g) is { } crop)
            col = col.Lerp(crop, 0.6f);
        // Red-ochre earth breaking through on open slopes and banks (the painter's zheshi under the green).
        if (gr is Ground.Grass or Ground.Hills or Ground.Mountain or Ground.Ash or Ground.Desert && y > 4f)
        {
            float clay = Noise.Fbm(g.X / f.Cell * 0.32f + 40f, g.Y / f.Cell * 0.32f, f.Seed + 97, 3);
            float k2 = Smooth((clay - 0.3f) / 0.15f) * Math.Clamp(0.25f + slope * 3f, 0f, 1f);
            if (k2 > 0)
                col = col.Lerp(gr == Ground.Desert ? Palette.Hex(0xb0703e) : Palette.Hex(0x9a5a3a), k2 * 0.4f);
        }
        // Beaches along the sea.
        if (y < 2.3f && gr is not (Ground.Marsh or Ground.Lake))
            col = col.Lerp(Sand, Smooth((2.3f - y) / 0.8f));
        // Cliffs: bare rock, banded, bluer up high.
        if (n.Y < 0.84f && y > 20f)
        {
            Color rock = Cliff.Lerp(CliffHigh, Smooth((y - 120f) / 250f));
            if (n.Y < 0.76f && ((y / 9f) % 1f + 1f) % 1f < 0.3f)
                rock = rock.Darkened(0.1f);
            col = col.Lerp(rock, Smooth((0.84f - n.Y) / 0.12f) * Smooth((y - 20f) / 60f));
        }
        // Snow on the heights.
        bool snowy = gr == Ground.Snow ? y > 110f : y > 330f;
        if (snowy && n.Y > 0.72f)
            col = col.Lerp(Snow, Smooth((n.Y - 0.72f) / 0.1f) * Smooth((y - (gr == Ground.Snow ? 110f : 330f)) / 40f));
        // A little hand-made unevenness.
        float v = Mesh3D.Hash(i, j) * 0.02f - 0.01f;
        return new Color(col.R + v, col.G + v, col.B + v * 0.6f);
    }

    private static readonly Color[] Crops = Hexes(0x7e9e52, 0x8aa85a, 0x9aa860, 0x76964e, 0xaaa462);

    /// <summary>The crop at a point, if it lies in the farmland ring of a settlement.</summary>
    private Color? Fields(Vector2 g)
    {
        foreach (Pad p in Pads)
        {
            if (p.Place.Type is not (LocationType.MortalTown or LocationType.City or LocationType.ClanEstate))
                continue;
            float d = g.DistanceTo(p.G) * M;
            if (d < p.R + 8f || d > p.R + 75f)
                continue;
            Vector2 rel = (g - p.G) * M;
            // Plots: a grid turned with the place, each plot one crop, rows across it.
            float turn = Mesh3D.Hash(p.Place.Id.GetHashCode(), 3) * 3f;
            float c = MathF.Cos(turn), sn = MathF.Sin(turn);
            float a = rel.X * c - rel.Y * sn, b = rel.X * sn + rel.Y * c;
            int pi = (int)MathF.Floor(a / 44f), pj = (int)MathF.Floor(b / 30f);
            float keep = Mesh3D.Hash(pi * 7 + 1, pj * 13 + 5);
            float edge = 1f - Smooth((d - p.R - 45f) / 30f);
            if (keep > 0.78f * edge + 0.1f)
                continue;
            // Field margins stay grass.
            float fa = a / 44f - pi, fb = b / 30f - pj;
            if (fa < 0.06f || fa > 0.94f || fb < 0.08f || fb > 0.92f)
                continue;
            Color crop = Crops[(int)(Mesh3D.Hash(pi, pj * 3) * Crops.Length) % Crops.Length];
            return (int)(fb * 9f) % 2 == 0 ? crop : crop.Darkened(0.07f);
        }
        return null;
    }

    // --- Roads ----------------------------------------------------------------------------------------

    private readonly List<(Vector2 A, Vector2 B)> roadSegs = new();

    private bool Inside(Vector2 p)
    {
        float half = q * stepG * M / 2 - 2f;
        return MathF.Abs(p.X) < half && MathF.Abs(p.Y) < half;
    }

    private float RoadDistance(Vector2 p)
    {
        float best = float.MaxValue;
        foreach (var (a, b) in roadSegs)
        {
            Vector2 ab = b - a;
            float t = Math.Clamp((p - a).Dot(ab) / Math.Max(ab.LengthSquared(), 0.0001f), 0f, 1f);
            best = MathF.Min(best, p.DistanceTo(a + ab * t));
        }
        return best;
    }

    // --- Water ----------------------------------------------------------------------------------------

    private void BuildShore()
    {
        int s = Math.Min(512, q + 1);
        ShoreSize = s;
        var px = new byte[s * s];
        float sizeM = q * stepG * M;
        for (int j = 0; j < s; j++)
            for (int i = 0; i < s; i++)
            {
                float x = -sizeM / 2 + sizeM * i / (s - 1), z = -sizeM / 2 + sizeM * j / (s - 1);
                float y = SurfaceY(x, z);
                float d = y >= 0 ? 0f : Math.Clamp(-y / 26f, 0f, 1f);
                px[i + j * s] = (byte)(d * 255);
            }
        Shore = px;
    }

    // --- Growth ---------------------------------------------------------------------------------------

    // Per-vertex fields the growth is chosen from (8.5 m grid).
    private float[] waterM = Array.Empty<float>(), townM = Array.Empty<float>(), spiritM = Array.Empty<float>(), dangerF = Array.Empty<float>(), crestF = Array.Empty<float>();
    private LocationType?[] nearT = Array.Empty<LocationType?>();

    /// <summary>What the world says about each spot: shore, settlements, spirit sites, danger, ridges.</summary>
    private void SiteFields()
    {
        int n = q + 1;
        var wet = new bool[n * n];
        for (int k = 0; k < n * n; k++)
            wet[k] = h[k] < WaterLine;
        waterM = Chamfer(wet, n, false, CellM);
        townM = new float[n * n];
        spiritM = new float[n * n];
        dangerF = new float[n * n];
        crestF = new float[n * n];
        nearT = new LocationType?[n * n];
        var near = Atlas.Places.Where(p => MathF.Abs(p.P.X - CentreG.X) < HalfG + 400f / M && MathF.Abs(p.P.Y - CentreG.Y) < HalfG + 400f / M)
            .Select(p => (P: p, L: Local(p.P, 0))).ToList();
        // Ground kept open as if it were the town's own: the 15 m outside each gate (its road's mouth), and the
        // ground round a spirit vein or wild place's marker.
        var mouths = new List<(Vector2 A, Vector2 B)>();
        foreach (var (pi, gs) in padGates)
            foreach (float b in gs)
            {
                Vector2 c = PadC(pi), dir = new(MathF.Sin(b), MathF.Cos(b));
                mouths.Add((c + dir * Pads[pi].R, c + dir * (Pads[pi].R + 15f)));
            }
        var shrines = Pads.Where(p => p.R <= 0 && p.Place.Type is LocationType.SpiritVein or LocationType.Wilderness)
            .Select(p => { Vector3 l = Local(p.G, 0); return new Vector2(l.X, l.Z); }).ToList();
        Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                int k = i + j * n;
                float x = -HalfM + i * CellM, z = -HalfM + j * CellM;
                float town = 9999f, spirit = 9999f, best = 300f;
                LocationType? nt = null;
                float danger = 0;
                foreach (Pad p in Pads)
                    if (p.R > 0)
                        town = MathF.Min(town, MathF.Max(0f, Dist(p, new Vector2(x, z)) - p.R));
                var here = new Vector2(x, z);
                foreach (var (ma, mb) in mouths)
                {
                    Vector2 ab = mb - ma;
                    float t = Math.Clamp((here - ma).Dot(ab) / ab.LengthSquared(), 0f, 1f);
                    // No tree within ~7 m of a gate's mouth, no stone or tuft on it.
                    town = MathF.Min(town, here.DistanceTo(ma + ab * t) + 3f);
                }
                foreach (Vector2 s in shrines)
                    town = MathF.Min(town, here.DistanceTo(s));
                foreach (var (pl, l) in near)
                {
                    float d = new Vector2(l.X - x, l.Z - z).Length();
                    if (pl.Type is LocationType.SpiritVein or LocationType.SectGate or LocationType.SecretRealm)
                        spirit = MathF.Min(spirit, d);
                    if (d < best)
                    {
                        best = d;
                        nt = pl.Type;
                        // The game's danger runs 0-100 (wastes 30, beast lairs and realms 40-90).
                        danger = Math.Clamp((pl.Danger - 20f) / 60f, 0f, 1f);
                    }
                }
                townM[k] = town;
                spiritM[k] = spirit;
                dangerF[k] = danger;
                nearT[k] = nt;
                // Ridge-ness: standing above the ground round about.
                float sum = 0;
                int c = 0;
                for (int dj = -3; dj <= 3; dj += 3)
                    for (int di = -3; di <= 3; di += 3)
                    {
                        sum += H(Math.Clamp(i + di, 0, q), Math.Clamp(j + dj, 0, q));
                        c++;
                    }
                crestF[k] = Math.Clamp((H(i, j) - sum / c) / 14f, 0f, 1f);
            }
        });
    }

    private float Field(float[] a, float x, float z) => Bilinear(a, q + 1, (x + HalfM) / CellM, (z + HalfM) / CellM);

    private int Nearest(float x, float z) => NodeAt(x, z);

    private Flora3D.Site SiteAt(float x, float z, float y)
    {
        Vector2 g = Game(x, z);
        int k = Nearest(x, z);
        Vector3 nrm = Normal(k % (q + 1), k / (q + 1));
        float u = g.X / f.Cell, v = g.Y / f.Cell;
        float wm = Field(waterM, x, z);
        float moist = Math.Clamp(0.5f + 0.5f * Noise.Fbm(u * 0.11f + 70f, v * 0.11f, f.Seed + 501, 3) + (wm < 60f ? 0.3f * (1f - wm / 60f) : 0f), 0f, 1f);
        float grove = Noise.Fbm(u * 0.16f, v * 0.16f, f.Seed + 503, 3) * 1.6f;
        float rm = Field(roadNear, x, z);
        if (rm < 14f && roadSegs.Count > 0)
            rm = RoadDistance(new Vector2(x, z));
        return new Flora3D.Site(sh.Dominant(g.X, g.Y), y, 1f - nrm.Y, crestF[k], moist, Math.Clamp(grove, -1f, 1f),
            Field(townM, x, z), rm, y < WaterLine ? 0f : wm, Field(spiritM, x, z), dangerF[k], nearT[k]);
    }

    /// <summary>Trees, shrubs and stones on a ~6 m jittered grid, and ground clutter on a ~2.5 m grid.</summary>
    private void BuildFlora()
    {
        SiteFields();
        Scatter(6f, f.Seed + 4441, clutter: false);
        Scatter(2.5f, f.Seed + 5551, clutter: true);
    }

    private void Scatter(float g, uint seed, bool clutter)
    {
        float size = q * stepG * M;
        int n = (int)(size / g);
        var lists = new System.Collections.Concurrent.ConcurrentBag<(Flora3D.K, Transform3D)>();
        Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = -size / 2 + (i + 0.1f + 0.8f * Noise.Hash(i, j, seed + 1)) * g;
                float z = -size / 2 + (j + 0.1f + 0.8f * Noise.Hash(i, j, seed + 2)) * g;
                if (!Inside(new Vector2(x, z)))
                    continue;
                float y = SurfaceY(x, z);
                if (y < (clutter ? -3f : 1.0f))
                    continue;
                Flora3D.Site site = SiteAt(x, z, y);
                float r1 = Noise.Hash(i, j, seed + 3), r2 = Noise.Hash(i, j, seed + 6), r3 = Noise.Hash(i, j, seed);
                var (kind, density) = clutter ? Flora3D.Clutter(site, r1, r2) : Flora3D.Tree(site, r1, r2);
                if (r3 >= density)
                    continue;
                float sc = Flora3D.Scale(kind, Noise.Hash(i, j, seed + 4));
                bool land = kind is Flora3D.K.Pillar or Flora3D.K.KarstHill;
                // Leafy trees a touch larger than life, so the woods read from the map's height.
                if (!clutter && !land && Flora3D.CastsShade(kind))
                    sc *= 1.2f;
                float yaw = Noise.Hash(i, j, seed + 5) * Mathf.Tau;
                float baseY = y - 0.15f;
                if (land)
                {
                    // Stand landforms on the lowest ground under them so no foot hangs in the air.
                    float r = 11f * sc;
                    for (int a = 0; a < 6; a++)
                    {
                        float ang = a * Mathf.Tau / 6;
                        baseY = MathF.Min(baseY, SurfaceY(x + MathF.Cos(ang) * r, z + MathF.Sin(ang) * r) - 1f);
                    }
                }
                if (kind is Flora3D.K.LotusLeaf or Flora3D.K.Lotus)
                    baseY = 0.25f;
                var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(sc, sc * (0.92f + 0.16f * r3), sc));
                lists.Add((kind, new Transform3D(basis, new Vector3(x, baseY, z))));
            }
        });
        foreach (var (kind, t) in lists)
        {
            if (!Flora.TryGetValue(kind, out var list))
                Flora[kind] = list = new List<Transform3D>();
            list.Add(t);
        }
    }
}
