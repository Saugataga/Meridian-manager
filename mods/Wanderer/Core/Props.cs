using Godot;

namespace Wanderer.Core;

/// <summary>Triangles with a colour per vertex: one draw call per chunk however many props it holds.</summary>
internal sealed class MeshData
{
    public readonly List<Vector2> Points = new();
    public readonly List<Color> Colors = new();
    public readonly List<int> Indices = new();

    public bool Empty => Indices.Count == 0;

    public void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        int i = Points.Count;
        Points.Add(a); Points.Add(b); Points.Add(c);
        Colors.Add(col); Colors.Add(col); Colors.Add(col);
        Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
    }

    public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
    {
        Tri(a, b, c, col);
        Tri(a, c, d, col);
    }

    /// <summary>A triangle shaded across its corners.</summary>
    public void Tri(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
    {
        int i = Points.Count;
        Points.Add(a); Points.Add(b); Points.Add(c);
        Colors.Add(ca); Colors.Add(cb); Colors.Add(cc);
        Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
    }

    public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
    {
        int i = Points.Count;
        Points.Add(a); Points.Add(b); Points.Add(c); Points.Add(d);
        Colors.Add(ca); Colors.Add(cb); Colors.Add(cc); Colors.Add(cd);
        Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
        Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
    }

    public void Ellipse(Vector2 c, float rx, float ry, Color col, int sides = 10)
    {
        int center = Points.Count;
        Points.Add(c);
        Colors.Add(col);
        for (int i = 0; i < sides; i++)
        {
            float a = MathF.Tau * i / sides;
            Points.Add(c + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry));
            Colors.Add(col);
        }
        for (int i = 0; i < sides; i++)
        {
            Indices.Add(center);
            Indices.Add(center + 1 + i);
            Indices.Add(center + 1 + (i + 1) % sides);
        }
    }

    public void Line(Vector2 a, Vector2 b, float width, Color col)
    {
        Vector2 d = b - a;
        if (d.LengthSquared() < 1e-12f)
            return;
        Vector2 nrm = new Vector2(-d.Y, d.X).Normalized() * (width / 2);
        Quad(a + nrm, b + nrm, b - nrm, a - nrm, col);
    }
}

/// <summary>Something that keeps props away: a place, or a road.</summary>
internal readonly record struct Clearing(Vector2 A, Vector2 B, float Radius);

/// <summary>
/// The near level's props: trees, peaks, rocks, dunes, reeds, crystals. Placed on a jittered grid by
/// the same noise that paints the ground, so a forest's trees stand where its canopy is painted.
/// Sizes are in cells, so they keep their proportion to the land in any world.
/// </summary>
internal static class Props
{
    private const float Spacing = 0.17f; // cells between candidate spots

    public static MeshData Build(TerrainShader sh, float x0, float y0, float size, IReadOnlyList<Clearing> clear)
    {
        var m = new MeshData();
        foreach (Prop p in In(sh, x0, y0, size, size, clear))
            Draw(m, sh, p);
        return m;
    }

    /// <summary>What a prop is drawn as.</summary>
    public enum Kind : byte { Tree, Pine, Mound, Rock, Peak, Dune, Reeds, Crystal, Spike }

    /// <summary>One prop: where its foot is, what it is and how big (in map units), and the roll it is drawn with.</summary>
    public readonly record struct Prop(Vector2 P, Ground G, Kind K, float Size, float Roll2, bool Capped);

    /// <summary>
    /// The props whose feet lie in a rectangle, back to front: exactly the ones the chunks draw (the same grid,
    /// the same rolls), so whatever asks about the land (walking into a tree, standing behind a peak) meets the art.
    /// </summary>
    public static List<Prop> In(TerrainShader sh, float x0, float y0, float w, float h, IReadOnlyList<Clearing> clear)
    {
        var f = sh.Field;
        float c = f.Cell;
        float g = c * Spacing;
        uint seed = f.Seed + 1009;
        int gx0 = (int)MathF.Floor(x0 / g), gy0 = (int)MathF.Floor(y0 / g);
        int gx1 = (int)MathF.Ceiling((x0 + w) / g), gy1 = (int)MathF.Ceiling((y0 + h) / g);

        var props = new List<Prop>();
        for (int j = gy0; j < gy1; j++)
            for (int i = gx0; i < gx1; i++)
            {
                float roll = Noise.Hash(i, j, seed);
                var p = new Vector2((i + 0.15f + 0.7f * Noise.Hash(i, j, seed + 1)) * g, (j + 0.15f + 0.7f * Noise.Hash(i, j, seed + 2)) * g);
                if (p.X < x0 || p.Y < y0 || p.X >= x0 + w || p.Y >= y0 + h)
                    continue;
                float ht = sh.Height(p.X, p.Y, true);
                if (ht < 0.06f)
                    continue;
                Ground gr = sh.Dominant(p.X, p.Y);
                if (roll > Density(gr, p, sh, seed))
                    continue;
                if (Cleared(p, clear))
                    continue;
                if (Plan(sh, p, gr, Noise.Hash(i, j, seed + 3), c) is { } prop)
                    props.Add(prop);
            }
        // Back to front, so nearer props overlap farther ones.
        props.Sort((a, b) => a.P.Y.CompareTo(b.P.Y));
        return props;
    }

    /// <summary>What stands at a spot, by its ground and roll (the one choice both drawing and walking use).</summary>
    private static Prop? Plan(TerrainShader sh, Vector2 p, Ground g, float r2, float c)
    {
        switch (g)
        {
            case Ground.Forest:
            case Ground.Grass:
            case Ground.Isle:
            case Ground.Hills when r2 < 0.6f:
            {
                float s = c * (g == Ground.Forest ? 0.10f + 0.06f * r2 : 0.085f + 0.035f * r2);
                return g == Ground.Forest && r2 > 0.82f ? new Prop(p, g, Kind.Pine, s * 1.2f, r2, false) : new Prop(p, g, Kind.Tree, s, r2, false);
            }
            case Ground.Hills:
                return new Prop(p, g, Kind.Mound, c * (0.2f + 0.1f * r2), r2, false);
            case Ground.Mountain:
            case Ground.Snow:
            {
                // Off the ridgelines: a pine or a rock. On them: a peak, bigger the higher the crest.
                float crest = sh.Ridge(p.X, p.Y, 3);
                if (crest < 0.55f)
                    return r2 < 0.6f ? new Prop(p, g, Kind.Pine, c * (0.07f + 0.03f * r2), r2, false) : new Prop(p, g, Kind.Rock, c * (0.04f + 0.03f * r2), r2, false);
                float w = c * (0.30f + 0.45f * Smooth(0.55f, 0.95f, crest)) * (0.8f + 0.4f * r2);
                return new Prop(p, g, Kind.Peak, w, r2, crest > (g == Ground.Snow ? 0.66f : 0.74f));
            }
            case Ground.Desert:
                return r2 < 0.75f ? new Prop(p, g, Kind.Dune, c * (0.32f + 0.22f * r2), r2, false) : new Prop(p, g, Kind.Rock, c * 0.05f, r2, false);
            case Ground.Ash:
            case Ground.Nether:
                return new Prop(p, g, Kind.Rock, c * (0.04f + 0.04f * r2), r2, false);
            case Ground.Marsh:
            case Ground.Lake:
                return new Prop(p, g, Kind.Reeds, c * (0.06f + 0.03f * r2), r2, false);
            case Ground.Jade:
                return new Prop(p, g, Kind.Crystal, c * (0.05f + 0.05f * r2), r2, false);
            case Ground.Demon:
                return new Prop(p, g, Kind.Spike, c * (0.06f + 0.06f * r2), r2, false);
        }
        return null;
    }

    /// <summary>
    /// The ground a prop's foot takes up, as an ellipse about its foot (half-width, half-depth), where it can't be
    /// walked through: a trunk, a boulder, a mountain's body. Dunes, mounds and reeds are walked over (slowly).
    /// </summary>
    public static Vector2 Foot(Prop p) => p.K switch
    {
        Kind.Tree => new Vector2(p.Size * 0.32f, p.Size * 0.2f),
        Kind.Pine => new Vector2(p.Size * 0.3f, p.Size * 0.18f),
        Kind.Rock => new Vector2(p.Size * 0.95f, p.Size * 0.4f),
        Kind.Peak => new Vector2(p.Size * 0.62f, p.Size * 0.2f),
        Kind.Crystal => new Vector2(p.Size * 0.4f, p.Size * 0.2f),
        Kind.Spike => new Vector2(p.Size * 0.3f, p.Size * 0.15f),
        _ => Vector2.Zero,
    };

    /// <summary>The box a prop is drawn in, relative to its foot: what it hides of someone standing behind it.</summary>
    public static Rect2 Art(Prop p)
    {
        float s = p.Size;
        return p.K switch
        {
            Kind.Tree => new Rect2(-s, -s * 2.15f, s * 2f, s * 2.15f),
            Kind.Pine => new Rect2(-s * 0.9f, -s * 2.6f, s * 1.8f, s * 2.6f),
            Kind.Rock => new Rect2(-s, -s * 0.9f, s * 2f, s * 0.9f),
            Kind.Peak => new Rect2(-s * 0.95f, -s * 1.0f, s * 1.9f, s * 1.0f),
            Kind.Mound => new Rect2(-s, -s * 0.5f, s * 2f, s * 0.5f),
            Kind.Dune => new Rect2(-s, -s * 0.3f, s * 2f, s * 0.3f),
            Kind.Reeds => new Rect2(-s * 0.6f, -s * 1.3f, s * 1.2f, s * 1.3f),
            Kind.Crystal => new Rect2(-s * 0.4f, -s * 1.6f, s * 0.8f, s * 1.6f),
            _ => new Rect2(-s * 0.3f, -s * 1.8f, s * 0.6f, s * 1.8f),
        };
    }

    /// <summary>How the ground under a prop slows a walker through it (1 = not at all).</summary>
    public static float Drag(Prop p) => p.K switch
    {
        Kind.Dune => 0.7f,
        Kind.Mound => 0.8f,
        Kind.Reeds => 0.65f,
        _ => 1f,
    };

    /// <summary>Draws one prop (also used to draw a prop again over someone standing behind it).</summary>
    public static void Draw(MeshData m, TerrainShader sh, Prop p)
    {
        var plane = sh.Field.Plane;
        Color Tone(uint hex) => Palette.Tone(Palette.Hex(hex), plane);
        var shadow = new Color(0.03f, 0.03f, 0.02f, 0.35f);
        Ground g = p.G;
        switch (p.K)
        {
            case Kind.Tree:
                Tree(m, p.P, p.Size, Tone(g == Ground.Forest ? 0x1c2e1au : 0x283a1fu), Tone(g == Ground.Forest ? 0x3a5a30u : 0x4d6534u), shadow);
                break;
            case Kind.Pine:
                if (g is Ground.Mountain or Ground.Snow)
                    Pine(m, p.P, p.Size, Tone(0x1d2b22), Tone(0x34483a), shadow);
                else
                    Pine(m, p.P, p.Size, Tone(0x1a2a18), Tone(0x2f4a2a), shadow);
                break;
            case Kind.Mound:
                Mound(m, p.P, p.Size, Tone(0x5d6a40), Tone(0x2c3420));
                break;
            case Kind.Peak:
                Peak(m, p.P, p.Size, Tone(0x6b6358), Tone(0x38332d), p.Capped ? Tone(0xd9dde0) : null, shadow);
                break;
            case Kind.Dune:
                Dune(m, p.P, p.Size, Tone(0xb09257), Tone(0x4e3c20));
                break;
            case Kind.Rock:
                switch (g)
                {
                    case Ground.Desert: Rock(m, p.P, p.Size, Tone(0x7a6648), Tone(0x4a3c2a), shadow); break;
                    case Ground.Ash: Rock(m, p.P, p.Size, Tone(0x5a4d44), Tone(0x2e2622), shadow); break;
                    case Ground.Nether: Rock(m, p.P, p.Size, Tone(0x4a3e5a), Tone(0x1e1828), shadow); break;
                    default: Rock(m, p.P, p.Size, Tone(0x6b6358), Tone(0x38332d), shadow); break;
                }
                break;
            case Kind.Reeds:
                Reeds(m, p.P, p.Size, Tone(0x5d6a3a), Tone(0x26404a));
                break;
            case Kind.Crystal:
                Crystal(m, p.P, p.Size, Tone(0x6fd0b0), Tone(0x2a6a5a), shadow);
                break;
            case Kind.Spike:
                Spike(m, p.P, p.Size, Palette.Hex(0x2a0c08), Palette.Hex(0x8a2a14), shadow);
                break;
        }
    }

    /// <summary>Chance a spot holds a prop, by terrain; forests clump with the painted canopy.</summary>
    private static float Density(Ground g, Vector2 p, TerrainShader sh, uint seed)
    {
        float u = p.X / sh.Field.Cell, v = p.Y / sh.Field.Cell;
        switch (g)
        {
            case Ground.Forest:
                // Woods in clumps, with glades between them.
                return 0.05f + 0.30f * Smooth(0.38f, 0.68f, Noise.Value(u * 1.6f, v * 1.6f, seed + 5));
            case Ground.Grass:
            case Ground.Isle:
                return 0.025f + 0.10f * Smooth(0.6f, 0.9f, Noise.Value(u * 1.3f, v * 1.3f, seed + 7));
            case Ground.Hills: return 0.10f;
            case Ground.Mountain: return 0.03f + 0.17f * Smooth(0.55f, 0.9f, sh.Ridge(p.X, p.Y, 3));
            case Ground.Snow: return 0.03f + 0.09f * Smooth(0.62f, 0.92f, sh.Ridge(p.X, p.Y, 3));
            case Ground.Desert: return 0.035f;
            case Ground.Ash: return 0.07f;
            case Ground.Marsh: return 0.16f;
            case Ground.Lake: return 0.08f;
            case Ground.Jade: return 0.10f;
            case Ground.Nether: return 0.06f;
            case Ground.Demon: return 0.08f;
            default: return 0.04f;
        }
    }

    private static bool Cleared(Vector2 p, IReadOnlyList<Clearing> clear)
    {
        foreach (var k in clear)
        {
            Vector2 d = k.B - k.A;
            float t = d.LengthSquared() > 0 ? Math.Clamp((p - k.A).Dot(d) / d.LengthSquared(), 0f, 1f) : 0f;
            if ((p - (k.A + d * t)).LengthSquared() < k.Radius * k.Radius)
                return true;
        }
        return false;
    }

    private static void Tree(MeshData m, Vector2 p, float s, Color dark, Color lit, Color shadow)
    {
        // Shadow, an inked trunk, then the crown in layers: an ink edge, the dark mass, clumps of leaves, the sunlit top.
        Color ink = new(Palette.Ink, 0.8f), mid = dark.Lerp(lit, 0.5f);
        float e = s * 0.08f;
        m.Ellipse(p + new Vector2(s * 0.4f, s * 0.12f), s * 1.0f, s * 0.42f, shadow, 10);
        m.Line(p, p + new Vector2(0, -s * 0.9f), s * 0.3f + e * 1.5f, ink);
        m.Line(p, p + new Vector2(0, -s * 0.9f), s * 0.26f, Palette.Hex(0x3a2818));
        Vector2 c = p + new Vector2(0, -s * 1.2f);
        m.Ellipse(c, s * 0.98f + e, s * 0.86f + e, ink, 12);
        m.Ellipse(c, s * 0.98f, s * 0.86f, dark, 12);
        m.Ellipse(c + new Vector2(-s * 0.38f, -s * 0.12f), s * 0.5f, s * 0.44f, mid, 9);
        m.Ellipse(c + new Vector2(s * 0.34f, -s * 0.05f), s * 0.46f, s * 0.42f, mid, 9);
        m.Ellipse(c + new Vector2(-s * 0.05f, -s * 0.4f), s * 0.52f, s * 0.4f, mid, 9);
        m.Ellipse(c + new Vector2(-s * 0.3f, -s * 0.42f), s * 0.34f, s * 0.26f, lit, 8);
        m.Ellipse(c + new Vector2(s * 0.12f, -s * 0.55f), s * 0.24f, s * 0.18f, lit, 7);
        m.Ellipse(c + new Vector2(-s * 0.36f, -s * 0.5f), s * 0.12f, s * 0.09f, lit.Lightened(0.25f), 6);
    }

    private static void Pine(MeshData m, Vector2 p, float s, Color dark, Color lit, Color shadow)
    {
        m.Ellipse(p + new Vector2(s * 0.3f, s * 0.12f), s * 0.8f, s * 0.35f, shadow, 8);
        Color ink = new(Palette.Ink, 0.8f);
        float e = s * 0.1f;
        m.Line(p, p + new Vector2(0, -s * 0.5f), s * 0.22f + e, ink);
        m.Line(p, p + new Vector2(0, -s * 0.5f), s * 0.2f, Palette.Hex(0x3a2818));
        for (int i = 0; i < 3; i++)
        {
            float y = -s * (0.4f + 0.55f * i), w = s * (0.85f - 0.22f * i);
            m.Tri(p + new Vector2(-w - e, y + e * 0.5f), p + new Vector2(0, y - s * 0.9f - e), p + new Vector2(w + e, y + e * 0.5f), ink);
        }
        for (int i = 0; i < 3; i++)
        {
            float y = -s * (0.4f + 0.55f * i), w = s * (0.85f - 0.22f * i);
            m.Tri(p + new Vector2(-w, y), p + new Vector2(0, y - s * 0.9f), p + new Vector2(w, y), dark);
            m.Tri(p + new Vector2(-w, y), p + new Vector2(0, y - s * 0.9f), p + new Vector2(-w * 0.1f, y), lit);
        }
    }

    /// <summary>A steady random for a prop at <paramref name="p"/>: the same every time the chunk is built.</summary>
    private static float Rnd(Vector2 p, int k) => Noise.Hash((int)MathF.Floor(p.X * 977f), (int)MathF.Floor(p.Y * 977f), 7919u * (uint)k + 17u);

    private static readonly Vector2 Light = new Vector2(-0.6f, -0.8f);

    /// <summary>
    /// An ink-painted mountain: sometimes a lower shoulder behind it, a lit west face and a shadowed east
    /// face split by a wandering ridge, spurs and gullies down the shadow side, a snow cap that runs down
    /// the ridge, an ink outline, and a foot that fades into mist.
    /// </summary>
    private static void Peak(MeshData m, Vector2 p, float w, Color lit, Color shade, Color? snow, Color shadow)
    {
        float r1 = Rnd(p, 1), r2 = Rnd(p, 2);
        m.Ellipse(p + new Vector2(w * 0.3f, w * 0.02f), w * 0.85f, w * 0.2f, shadow, 10);
        // A shoulder behind, to one side, then the peak itself.
        if (r1 < 0.65f)
        {
            float side = r2 < 0.5f ? -1f : 1f;
            Vector2 q = p + new Vector2(side * w * (0.32f + 0.12f * r1), -w * 0.03f);
            Mountain(m, q, w * (0.55f + 0.15f * r2), lit.Darkened(0.06f), shade.Darkened(0.04f), r1 < 0.3f ? snow : null, q, 3);
        }
        Mountain(m, p, w, lit, shade, snow, p, 5);
        // Now and then a low rocky spur in front, overlapping the foot.
        if (r2 > 0.6f)
        {
            float side = r1 < 0.5f ? 1f : -1f;
            Vector2 q = p + new Vector2(side * w * 0.3f, w * 0.05f);
            Mountain(m, q, w * 0.38f, lit.Lightened(0.03f), shade, null, q + new Vector2(3.1f, 1.7f), 3);
        }
    }

    private static void Mountain(MeshData m, Vector2 p, float w, Color lit, Color shade, Color? snow, Vector2 key, int spurs)
    {
        const int N = 6;
        float hgt = w * (0.6f + 0.35f * Rnd(key, 3));
        float ax = w * (-0.14f + 0.22f * Rnd(key, 4));
        float half = w * 0.55f;
        Span<Vector2> L = stackalloc Vector2[N + 1], R = stackalloc Vector2[N + 1], C = stackalloc Vector2[N + 1];
        float ridgeFoot = w * (0.02f + 0.16f * Rnd(key, 5));
        int shoulderL = 2 + (int)(Rnd(key, 6) * 3), shoulderR = 2 + (int)(Rnd(key, 7) * 3);
        for (int t = 0; t <= N; t++)
        {
            float k = (float)t / N;
            float y = -hgt * (1 - k);
            // Steep near the top, spreading at the foot; jagged in between.
            float spread = MathF.Pow(k, 0.72f);
            float jl = t is > 0 and < N ? (Rnd(key, 10 + t) - 0.35f) * w * 0.07f : 0f;
            float jr = t is > 0 and < N ? (Rnd(key, 20 + t) - 0.35f) * w * 0.07f : 0f;
            if (t == shoulderL) jl += w * 0.06f;
            if (t == shoulderR) jr += w * 0.06f;
            L[t] = p + new Vector2(ax + (-half - ax) * spread - jl, y);
            R[t] = p + new Vector2(ax + (half - ax) * spread + jr, y);
            float cx = ax + (ridgeFoot - ax) * k + (t is > 0 and < N ? (Rnd(key, 30 + t) - 0.5f) * w * 0.06f : 0f);
            C[t] = p + new Vector2(cx, y);
        }

        // Faces, a band at a time, coloured at each corner: the lit face brightest along the ridge, the
        // shadow face darkest there; both paling and thinning into mist toward the foot.
        Color mist = lit.Lerp(new Color(0.78f, 0.78f, 0.74f), 0.35f);
        Color litRidge = lit.Lightened(0.2f), shadeRidge = shade.Darkened(0.25f), shadeEdge = shade.Lerp(lit, 0.08f);
        Color F(Color c, int t)
        {
            float k = (float)t / N;
            Color o = c.Lerp(mist, 0.35f * k * k);
            o.A = 1f - 0.3f * k * k * k;
            return o;
        }
        for (int t = 0; t < N; t++)
        {
            m.Quad(L[t], C[t], C[t + 1], L[t + 1], F(lit, t), F(litRidge, t), F(litRidge, t + 1), F(lit, t + 1));
            m.Quad(C[t], R[t], R[t + 1], C[t + 1], F(shadeRidge, t), F(shadeEdge, t), F(shadeEdge, t + 1), F(shadeRidge, t + 1));
        }

        // Spurs: ridges running down the shadow face, each with its gully of deeper shadow below it.
        Color gully = new(shade.Darkened(0.35f), 0.55f), spurInk = new(Palette.Ink, 0.4f);
        for (int i = 0; i < spurs; i++)
        {
            int t = 1 + i % (N - 2);
            float along = 0.35f + 0.4f * Rnd(key, 40 + i);
            Vector2 a = C[t].Lerp(C[t + 1], Rnd(key, 50 + i));
            Vector2 b = R[Math.Min(t + 2, N)].Lerp(C[Math.Min(t + 2, N)], 1 - along);
            Vector2 under = b + new Vector2(-w * 0.03f, w * 0.06f);
            m.Tri(a, b, under, gully);
            m.Line(a, b, w * 0.016f, spurInk);
        }
        // Dry-brush strokes on the lit face, falling away from the ridge.
        Color stroke = new(shade, 0.35f);
        for (int i = 0; i < 2; i++)
        {
            int t = 2 + i * 2;
            if (t >= N) break;
            Vector2 a = C[t].Lerp(L[t], 0.25f), b = L[Math.Min(t + 1, N)].Lerp(C[Math.Min(t + 1, N)], 0.45f + 0.2f * Rnd(key, 60 + i));
            m.Line(a, b, w * 0.014f, stroke);
        }

        // Snow: caps the top bands, reaches down the ridge and the spurs in tongues.
        if (snow is { } sn)
        {
            Color snowLit = sn.Darkened(0.04f), snowShade = sn.Darkened(0.2f).Lerp(new Color(0.55f, 0.62f, 0.72f), 0.15f);
            int ts = Rnd(key, 8) < 0.5f ? 1 : 2;
            for (int t = 0; t < ts; t++)
            {
                m.Quad(L[t], C[t], C[t + 1], L[t + 1], snowLit);
                m.Quad(C[t], R[t], R[t + 1], C[t + 1], snowShade);
            }
            // Ragged lower edge: tongues hanging below the snow line.
            float drop = hgt / N;
            for (int i = 0; i < 3; i++)
            {
                float a0 = i / 3f, a1 = (i + 1) / 3f, len = drop * (0.2f + 0.45f * Rnd(key, 70 + i));
                Vector2 l0 = L[ts].Lerp(C[ts], a0), l1 = L[ts].Lerp(C[ts], a1);
                m.Tri(l0, l1, l0.Lerp(l1, 0.6f) + new Vector2(0, len * (i == 2 ? 1.6f : 1f)), snowLit);
                Vector2 r0 = C[ts].Lerp(R[ts], a0), r1 = C[ts].Lerp(R[ts], a1);
                m.Tri(r0, r1, r0.Lerp(r1, 0.4f) + new Vector2(0, len * (i == 0 ? 1.7f : 0.8f)), snowShade);
            }
        }

        // Ink: the silhouette, heavier on the shadow side; a light line down the upper ridge.
        Color ink = new(Palette.Ink, 0.85f), inkLight = new(Palette.Ink, 0.55f);
        float lw = w * 0.024f;
        for (int t = 0; t < N; t++)
        {
            float fade = t < N - 2 ? 1f : 0.6f;
            m.Line(L[t], L[t + 1], lw * 0.8f, new Color(inkLight, inkLight.A * fade));
            m.Line(R[t], R[t + 1], lw, new Color(ink, ink.A * fade));
        }
        for (int t = 0; t < N / 2; t++)
            m.Line(C[t], C[t + 1], lw * 0.6f, inkLight);
    }

    /// <summary>A grassy knoll with volume: a lit crown and a shadowed flank, an inked rim, grass tufts on top.</summary>
    private static void Mound(MeshData m, Vector2 p, float w, Color lit, Color shade)
    {
        float hgt = w * (0.3f + 0.14f * Rnd(p, 1));
        float tiltX = w * (Rnd(p, 2) - 0.5f) * 0.12f;
        m.Ellipse(p + new Vector2(w * 0.16f, w * 0.04f), w * 0.62f, w * 0.2f, new Color(0.03f, 0.03f, 0.02f, 0.28f), 12);

        const int S = 14;
        Span<Vector2> top = stackalloc Vector2[S + 1];
        Span<Color> col = stackalloc Color[S + 1];
        for (int i = 0; i <= S; i++)
        {
            float a = MathF.PI * i / S; // 0 = east, π = west
            float sx = MathF.Cos(a), sy = MathF.Sin(a);
            top[i] = p + new Vector2(sx * w * 0.5f + tiltX * sy, -MathF.Pow(sy, 0.75f) * hgt);
            float lightness = sx * Light.X - sy * Light.Y; // the outward normal (sx, -sy) toward the light
            col[i] = shade.Lerp(lit, Math.Clamp(0.3f + 0.7f * lightness, 0f, 1f));
        }
        Vector2 core = p + new Vector2(-w * 0.08f, -hgt * 0.55f);
        Color coreCol = lit.Lerp(shade, 0.25f);
        Color foot = new(shade.Darkened(0.05f), 0.75f);
        // The dome as a fan from its crown, then the foot curving below.
        for (int i = 0; i < S; i++)
            m.Tri(core, top[i], top[i + 1], coreCol, col[i], col[i + 1]);
        Vector2 east = top[0], west = top[S];
        Vector2 frontMid = p + new Vector2(0, w * 0.05f);
        m.Tri(core, west, frontMid, coreCol, col[S], foot);
        m.Tri(core, frontMid, east, coreCol, foot, col[0]);
        // A soft highlight on the crown.
        m.Ellipse(core + new Vector2(-w * 0.06f, -hgt * 0.2f), w * 0.16f, hgt * 0.22f, new Color(lit.Lightened(0.14f), 0.55f), 9);
        // Ink rim: firm on the shadowed east side, broken toward the lit west.
        Color ink = Palette.Ink;
        for (int i = 0; i < S; i++)
        {
            float a = (i + 0.5f) / S;
            float alpha = 0.85f - 0.55f * a;
            if (a > 0.55f && (i & 1) == 1) continue;
            m.Line(top[i], top[i + 1], w * (0.022f - 0.01f * a), new Color(ink, alpha));
        }
        // Tufts of grass along the crown.
        Color blade = shade.Darkened(0.2f), bladeLit = lit.Lightened(0.12f);
        int tufts = 2 + (int)(Rnd(p, 3) * 3);
        for (int k = 0; k < tufts; k++)
        {
            int i = 3 + (int)(Rnd(p, 10 + k) * (S - 6));
            Vector2 b = top[i] + new Vector2(0, hgt * (0.12f + 0.25f * Rnd(p, 20 + k)));
            float s = w * 0.07f;
            for (int q = -1; q <= 1; q++)
            {
                Vector2 tip = b + new Vector2(q * s * 0.45f + s * 0.1f, -s * (1.1f - 0.3f * MathF.Abs(q)));
                m.Tri(b + new Vector2(q * s * 0.2f - s * 0.08f, 0), tip, b + new Vector2(q * s * 0.2f + s * 0.08f, 0), q < 0 ? bladeLit : blade);
            }
        }
    }

    /// <summary>A crescent dune: a long lit windward slope up to an inked crest, a short dark slip face below it.</summary>
    private static void Dune(MeshData m, Vector2 p, float w, Color crest, Color shadow)
    {
        const int S = 10;
        Color clear = new(crest, 0f), lit = new(crest.Lightened(0.08f), 0.8f), dark = new(shadow, 0.7f), darkClear = new(shadow, 0f);
        Vector2 Back(float a) => p + new Vector2(MathF.Cos(a) * w, -MathF.Sin(a) * w * 0.34f);
        Vector2 Crest(float a) => p + new Vector2(MathF.Cos(a) * w * 0.9f, -MathF.Sin(a) * w * 0.17f);
        Vector2 Front(float a) => p + new Vector2(MathF.Cos(a) * w * 0.76f, -MathF.Sin(a) * w * 0.02f + w * 0.05f);
        for (int i = 0; i < S; i++)
        {
            float a0 = MathF.PI * i / S, a1 = MathF.PI * (i + 1) / S;
            float e0 = MathF.Sin(a0), e1 = MathF.Sin(a1); // horns fade out
            Color l0 = new(lit, lit.A * e0), l1 = new(lit, lit.A * e1), d0 = new(dark, dark.A * e0), d1 = new(dark, dark.A * e1);
            m.Quad(Back(a0), Back(a1), Crest(a1), Crest(a0), clear, clear, l1, l0);
            m.Quad(Crest(a0), Crest(a1), Front(a1), Front(a0), d0, d1, darkClear, darkClear);
            m.Line(Crest(a0), Crest(a1), w * 0.018f, new Color(Palette.Ink, 0.4f * MathF.Min(e0, e1)));
        }
    }

    private static void Rock(MeshData m, Vector2 p, float s, Color lit, Color shade, Color shadow)
    {
        m.Ellipse(p + new Vector2(s * 0.3f, s * 0.15f), s * 1.1f, s * 0.4f, shadow, 7);
        m.Tri(p + new Vector2(-s, 0), p + new Vector2(-s * 0.3f, -s * 0.9f), p + new Vector2(s, 0), lit);
        m.Tri(p + new Vector2(-s * 0.3f, -s * 0.9f), p + new Vector2(s * 0.5f, -s * 0.6f), p + new Vector2(s, 0), shade);
    }

    private static void Reeds(MeshData m, Vector2 p, float s, Color reed, Color water)
    {
        m.Ellipse(p, s * 1.1f, s * 0.35f, water, 8);
        for (int i = -1; i <= 1; i++)
            m.Line(p + new Vector2(i * s * 0.35f, 0), p + new Vector2(i * s * 0.55f, -s * (1.3f - 0.2f * MathF.Abs(i))), s * 0.12f, reed);
    }

    private static void Crystal(MeshData m, Vector2 p, float s, Color lit, Color shade, Color shadow)
    {
        m.Ellipse(p + new Vector2(s * 0.3f, s * 0.1f), s * 0.8f, s * 0.3f, shadow, 7);
        m.Tri(p + new Vector2(-s * 0.4f, 0), p + new Vector2(0, -s * 1.6f), p, lit);
        m.Tri(p, p + new Vector2(0, -s * 1.6f), p + new Vector2(s * 0.4f, 0), shade);
    }

    private static void Spike(MeshData m, Vector2 p, float s, Color dark, Color lit, Color shadow)
    {
        m.Ellipse(p + new Vector2(s * 0.2f, s * 0.1f), s * 0.6f, s * 0.22f, shadow, 7);
        m.Tri(p + new Vector2(-s * 0.3f, 0), p + new Vector2(s * 0.05f, -s * 1.8f), p + new Vector2(s * 0.3f, 0), dark);
        m.Line(p + new Vector2(-s * 0.05f, -s * 0.2f), p + new Vector2(s * 0.03f, -s * 1.5f), s * 0.08f, lit);
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
