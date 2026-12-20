using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// The Chinese architecture kit, in metres: plinths, halls with concave roofs and upturned eaves, pagodas, ring walls
/// with gate towers, and whole places built from them by type. Everything goes into one <see cref="Mesh3D"/> per
/// place, so a town is one draw.
/// </summary>
internal static partial class Kit3D
{
    // The palette (art bible 7.3).
    public static readonly Color Slate = Palette.Hex(0x4a5258), Brick = Palette.Hex(0x7a4a3a), Verdigris = Palette.Hex(0x4f7a6e),
        Gold = Palette.Hex(0xc9a24a), TempleGreen = Palette.Hex(0x2f5a4a), Plaster = Palette.Hex(0xe6dccb), Earth = Palette.Hex(0xb89a72),
        Timber = Palette.Hex(0x4a3424), Lacquer = Palette.Hex(0xa8322a), Stone = Palette.Hex(0x9a948a), Paving = Palette.Hex(0x8a847a),
        Window = Palette.Hex(0x3a2a1e), Lantern = Palette.Hex(0xd8502a), Thatch = Palette.Hex(0x9a8458), Crystal = Palette.Hex(0x5ad0ff);

    public enum RoofKind { Gable, Hip, HipGable, Pyramid }

    /// <summary>
    /// A roof over W×D metres whose eave line is at <paramref name="at"/>: concave slopes and corners that lift.
    /// <paramref name="ridgeFrac"/> is the ridge's share of the width (0: a pyramid).
    /// </summary>
    public static void Roof(Mesh3D m, Vector3 at, float rot, float w, float d, float h, float over, RoofKind kind, float lift, Color tile, Color? gableWall = null, int ns = 6, int nt = 4, bool ridge = true)
    {
        float hw = w / 2 + over, hd = d / 2 + over;
        float ridgeFrac = kind switch { RoofKind.Pyramid => 0f, RoofKind.Hip => 0.55f, RoofKind.HipGable => 0.7f, _ => 1f };
        float rx = kind == RoofKind.Gable ? hw : (w / 2) * ridgeFrac;
        Vector3 P(int side, float s, float t)
        {
            Vector2 eave = side switch { 0 => new(s * hw, -hd), 1 => new(hw, s * hd), 2 => new(-s * hw, hd), _ => new(-hw, -s * hd) };
            var top = new Vector2(Math.Clamp(eave.X, -rx, rx), 0);
            Vector2 xz = top.Lerp(eave, t);
            float y = h * MathF.Pow(1 - t, 1.55f);
            float c = MathF.Abs(s);
            if (kind != RoofKind.Gable || side % 2 == 0)
                y += lift * c * c * c * MathF.Pow(t, 3);
            return at + new Vector3(xz.X, y, xz.Y).Rotated(Vector3.Up, rot);
        }
        Color dark = tile.Darkened(0.08f);
        for (int side = 0; side < 4; side++)
        {
            bool gableEnd = kind == RoofKind.Gable && side % 2 == 1;
            if (gableEnd)
            {
                // The gable wall: a flat triangle under the ridge end.
                Vector3 a = P(side, -1, 1), b = P(side, 1, 1), top = P(side, 0, 0);
                Vector3 outward = (a + b) / 2 - at;
                outward.Y = 0;
                m.TriFacing(a, b, top, outward, gableWall ?? Plaster);
                continue;
            }
            for (int i = 0; i < ns; i++)
                for (int k = 0; k < nt; k++)
                {
                    float s0 = -1 + 2f * i / ns, s1 = -1 + 2f * (i + 1) / ns, t0 = k / (float)nt, t1 = (k + 1) / (float)nt;
                    Color c = k % 2 == 0 ? tile : dark;
                    m.QuadFacing(P(side, s0, t0), P(side, s1, t0), P(side, s1, t1), P(side, s0, t1), Vector3.Up, c);
                }
            // The fascia: the roof's thickness along the eave.
            for (int i = 0; i < ns; i++)
            {
                float s0 = -1 + 2f * i / ns, s1 = -1 + 2f * (i + 1) / ns;
                Vector3 a = P(side, s0, 1), b = P(side, s1, 1);
                Vector3 outward = (a + b) / 2 - at;
                outward.Y = 0;
                m.QuadFacing(a, b, b - new Vector3(0, 0.35f, 0), a - new Vector3(0, 0.35f, 0), outward, Timber);
            }
        }
        // The ridge, with its ends swept up.
        float rl = Math.Max(rx, 0.3f);
        if (!ridge)
            return;
        if (kind != RoofKind.Pyramid)
        {
            m.Box(at + new Vector3(0, h - 0.1f, 0), new Vector3(rl * 2 + 0.4f, 0.45f, 0.45f), dark.Darkened(0.15f), rot);
            foreach (float e in new[] { -1f, 1f })
                m.Box(at + new Vector3(e * (rl + 0.1f), h, 0).Rotated(Vector3.Up, rot), new Vector3(0.4f, 0.9f, 0.4f), dark.Darkened(0.2f), rot);
        }
        else
            m.Prism(at + new Vector3(0, h - 0.2f, 0), 0.25f, 0.05f, 1.6f, 4, Gold.Darkened(0.2f));
    }

    /// <summary>A hall: stone plinth, red columns at the corners, plaster walls with dark windows, and a roof.</summary>
    public static void Hall(Mesh3D m, Vector3 at, float rot, float w, float d, float wallH, RoofKind kind, Color tile, float plinth = 0.6f, bool doubleEave = false, float lift = -1f, Color? wall = null, int seg = 6)
    {
        float over = Math.Clamp(w * 0.11f, 0.5f, 1.8f);
        if (lift < 0)
            lift = Math.Clamp(w * 0.08f, 0.2f, 1.5f);
        if (plinth > 0)
            m.Box(at, new Vector3(w + 1.2f, plinth, d + 1.2f), Stone, rot);
        Vector3 b = at + new Vector3(0, plinth, 0);
        Color wc = wall ?? Plaster;
        int nt = seg >= 6 ? 4 : 3;
        m.Box(b, new Vector3(w, wallH, d), wc, rot);
        // A timber band under the eaves (the bracket set), and the columns.
        m.Box(b + new Vector3(0, wallH - 0.45f, 0), new Vector3(w + 0.1f, 0.45f, d + 0.1f), Timber, rot);
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            m.Prism(b + new Vector3(sx * w / 2, 0, sz * d / 2).Rotated(Vector3.Up, rot), 0.28f, 0.26f, wallH, 6, Lacquer, cap: false);
        // Windows on the long faces: dark by day, warm at night.
        int nw = Math.Max(1, (int)(w / 2.6f));
        for (int i = 0; i < nw; i++)
        {
            float x = -w / 2 + (i + 0.5f) * w / nw;
            foreach (float z in new[] { -d / 2 - 0.04f, d / 2 + 0.04f })
                m.Box(b + new Vector3(x, wallH * 0.38f, z).Rotated(Vector3.Up, rot), new Vector3(Math.Min(1.1f, w / nw * 0.5f), wallH * 0.32f, 0.12f), Window, rot, glow: 1f);
        }
        float roofH = Math.Clamp(w * 0.32f, 1.6f, 6f);
        if (doubleEave)
        {
            Roof(m, b + new Vector3(0, wallH * 0.62f, 0), rot, w + 2.4f, d + 2.4f, roofH * 0.35f, over * 0.8f, RoofKind.Hip, lift * 0.7f, tile, null, seg, 2, false);
            m.Box(b + new Vector3(0, wallH * 0.62f, 0), new Vector3(w * 0.86f, wallH * 0.5f, d * 0.86f), wc, rot);
            m.Box(b + new Vector3(0, wallH * 1.08f - 0.4f, 0), new Vector3(w * 0.86f + 0.1f, 0.4f, d * 0.86f + 0.1f), Timber, rot);
            Roof(m, b + new Vector3(0, wallH * 1.08f, 0), rot, w * 0.9f, d * 0.9f, roofH, over, kind, lift, tile, null, seg, nt);
        }
        else
            Roof(m, b + new Vector3(0, wallH, 0), rot, w, d, roofH, over, kind, lift, tile, null, seg, nt);
    }

    /// <summary>A pagoda of <paramref name="tiers"/> tiers on an octagonal plan, about 4.4 m a tier.</summary>
    public static void Pagoda(Mesh3D m, Vector3 at, int tiers, float baseR, Color tile, Color body)
    {
        m.Prism(at, baseR + 1.4f, baseR + 1.2f, 0.9f, 8, Stone);
        float y = 0.9f, r = baseR;
        for (int i = 0; i < tiers; i++)
        {
            float bodyH = 3.0f * MathF.Pow(0.93f, i);
            m.Prism(at + new Vector3(0, y, 0), r, r * 0.96f, bodyH, 8, body, cap: false, glow: i % 2 == 0 ? 0.15f : 0f);
            y += bodyH;
            Roof(m, at + new Vector3(0, y, 0), Mathf.Pi / 8, r * 1.4f, r * 1.4f, 1.3f * MathF.Pow(0.92f, i), 1.3f, RoofKind.Pyramid, 0.9f, tile);
            y += 0.7f;
            r *= 0.86f;
        }
        m.Prism(at + new Vector3(0, y, 0), 0.35f, 0.08f, 4.5f, 6, Gold, glow: 0.6f);
    }

    /// <summary>A wall following a closed ring of points, with crenellations and gaps at the gates.</summary>
    public static void WallRing(Mesh3D m, IReadOnlyList<Vector3> ring, float h, float thick, Color col, ISet<int>? gates = null, bool palisade = false)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            if (gates != null && gates.Contains(i))
                continue;
            Vector3 a = ring[i], b = ring[(i + 1) % ring.Count];
            Vector3 mid = (a + b) / 2;
            float len = new Vector2(b.X - a.X, b.Z - a.Z).Length();
            float rot = -MathF.Atan2(b.Z - a.Z, b.X - a.X);
            float y = Math.Min(a.Y, b.Y) - 0.8f;
            if (palisade)
            {
                int n = Math.Max(2, (int)(len / 0.7f));
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = a.Lerp(b, (k + 0.5f) / n);
                    m.Prism(new Vector3(p.X, y, p.Z), 0.3f, 0.22f, h + 0.8f + Mesh3D.Hash(i, k) * 0.6f, 5, Timber);
                }
                continue;
            }
            m.Box(new Vector3(mid.X, y, mid.Z), new Vector3(len + thick * 0.6f, h + 0.8f, thick), col, rot, col.Lightened(0.08f));
            int nc = Math.Max(1, (int)(len / 2.2f));
            for (int k = 0; k < nc; k++)
            {
                Vector3 p = a.Lerp(b, (k + 0.5f) / nc);
                Vector3 outward = new Vector3(p.X - mid.X, 0, p.Z - mid.Z);
                Vector3 nrm = new Vector3(-(b.Z - a.Z), 0, b.X - a.X).Normalized() * (thick * 0.35f);
                m.Box(new Vector3(p.X, y + h + 0.8f, p.Z) + nrm, new Vector3(1.0f, 0.8f, thick * 0.3f), col.Darkened(0.05f), rot);
                m.Box(new Vector3(p.X, y + h + 0.8f, p.Z) - nrm, new Vector3(1.0f, 0.8f, thick * 0.3f), col.Darkened(0.05f), rot);
            }
        }
    }

    /// <summary>A two-storey gate tower astride a wall, facing out at <paramref name="rot"/>.</summary>
    public static void GateTower(Mesh3D m, Vector3 at, float rot, float wallH, Color tile, Color wall)
    {
        m.Box(at + new Vector3(0, -0.8f, 0), new Vector3(10f, wallH + 1.2f, 7f), wall, rot);
        m.Box(at + new Vector3(0, -0.8f, 0).Rotated(Vector3.Up, rot) + new Vector3(0, 0, 0), new Vector3(3.2f, wallH * 0.7f, 7.3f), Timber.Darkened(0.4f), rot);
        Hall(m, at + new Vector3(0, wallH + 0.4f, 0), rot, 8f, 5f, 2.8f, RoofKind.HipGable, tile, 0f);
        Banner(m, at + new Vector3(4.6f, wallH + 0.4f, 3.2f).Rotated(Vector3.Up, rot) - new Vector3(0, 0, 0), Lacquer);
    }

    public static void Banner(Mesh3D m, Vector3 at, Color col)
    {
        m.Prism(at, 0.08f, 0.06f, 5f, 4, Timber);
        m.QuadFacing(at + new Vector3(0, 4.8f, 0), at + new Vector3(1.6f, 4.6f, 0), at + new Vector3(1.6f, 3.2f, 0), at + new Vector3(0, 3.1f, 0), Vector3.Back, col, sway: 0.6f);
        m.QuadFacing(at + new Vector3(0, 4.8f, 0), at + new Vector3(1.6f, 4.6f, 0), at + new Vector3(1.6f, 3.2f, 0), at + new Vector3(0, 3.1f, 0), Vector3.Forward, col.Darkened(0.1f), sway: 0.6f);
    }

    public static void LanternPost(Mesh3D m, Vector3 at)
    {
        m.Prism(at, 0.12f, 0.1f, 2.6f, 4, Timber);
        m.Box(at + new Vector3(0, 2.5f, 0), new Vector3(0.55f, 0.7f, 0.55f), Lantern, 0, glow: 1f);
    }

    /// <summary>A memorial arch (paifang): posts and a small roof.</summary>
    public static void Paifang(Mesh3D m, Vector3 at, float rot, float w)
    {
        foreach (float x in new[] { -w / 2, -w / 6, w / 6, w / 2 })
            m.Prism(at + new Vector3(x, 0, 0).Rotated(Vector3.Up, rot), 0.35f, 0.3f, 6.2f, 6, Lacquer);
        m.Box(at + new Vector3(0, 5.2f, 0), new Vector3(w + 0.8f, 0.6f, 0.7f), Timber, rot);
        Roof(m, at + new Vector3(0, 6.2f, 0), rot, w, 1.0f, 1.2f, 0.8f, RoofKind.HipGable, 0.6f, TempleGreen);
    }

    // --- Whole places -------------------------------------------------------------------------------

    /// <summary>The ground radius a place is built on, in metres (the walkable layout's size: 2 m a square).</summary>
    public static float Footprint(LocationType t) => t switch
    {
        LocationType.City => 74f,
        LocationType.SectGate => 52f,
        LocationType.MortalTown => 44f,
        LocationType.ClanEstate => 36f,
        LocationType.Ruins => 34f,
        LocationType.SecretRealm => 30f,
        LocationType.Netherworld or LocationType.DemonRealm => 30f,
        LocationType.Wilderness or LocationType.SpiritVein => 0f,
        _ => 18f,
    };

    /// <summary>The ground a place is paved or trodden with, if any.</summary>
    public static Color? PadColor(LocationType t) => t switch
    {
        LocationType.City => Palette.Hex(0x9a9282),
        LocationType.SectGate => Palette.Hex(0x9a968c),
        LocationType.MortalTown => Palette.Hex(0xa89474),
        LocationType.ClanEstate => Palette.Hex(0x9c927e),
        LocationType.Ruins => Palette.Hex(0x8a8670),
        _ => null,
    };

    /// <summary>
    /// A place's model at <paramref name="c"/> (its pad's centre, at pad height). <paramref name="gates"/>: the bearings
    /// (radians, atan2(x, z) about the centre: 0 = +z, pi/2 = +x) at which roads arrive at the place's edge; the model
    /// puts its gates there and keeps a street clear from each gate to its middle (the roads draw those streets).
    /// Empty: the place has no road, and picks its own way in. <paramref name="radius"/>: the pad radius actually used,
    /// if not the full <see cref="Footprint"/> (crowded pads are shrunk): the model is fitted to it, walls and gates on it.
    /// </summary>
    public static void Place(Mesh3D m, Place p, Vector3 c, Func<float, float, float> groundAt, IReadOnlyList<float> gates, float radius = 0f)
    {
        int seed = p.Id * 7919 + 17;
        var rnd = new Random(seed);
        float full = Footprint(p.Type);
        float k = radius > 0 && full > 0 ? Math.Clamp(radius / full, 0.5f, 1.5f) : 1f;
        // Built at full size about the origin, then scaled to fit: the land is read at the scaled spots.
        Mesh3D into = MathF.Abs(k - 1f) < 1e-3f ? m : new Mesh3D();
        Vector3 o = into == m ? c : Vector3.Zero;
        Func<float, float, float> ground = into == m ? groundAt : (x, z) => groundAt(x * k, z * k) / k;
        int start = into.V.Count;
        wide = 1f / MathF.Min(1f, k);
        var at = new Site(into, o, ground, rnd, p) { Plaza = full > 0 ? PlazaR(full * k) / k : 0f };
        switch (p.Type)
        {
            case LocationType.MortalTown: Town(at, gates); break;
            case LocationType.City: City(at, gates); break;
            case LocationType.SectGate: Sect(at, gates); break;
            case LocationType.ClanEstate: Estate(at, gates); break;
            case LocationType.Ruins: Ruins(at, gates); break;
            case LocationType.SecretRealm: SecretRealm(at, gates); break;
            case LocationType.Netherworld: Underworld(at, gates, false); break;
            case LocationType.DemonRealm: Underworld(at, gates, true); break;
            case LocationType.SpiritVein: SpiritVein(at); break;
            case LocationType.Wilderness: break;
            default: Pavilion(into, o, (float)(rnd.NextDouble() * Math.PI)); break;
        }
        if (gates.Count > 0 && full > 0)
            Chop(into, start, 0.8f / k, o, gates, at.Plaza, full * 1.3f);
        if (into != m)
            m.Append(into, new Transform3D(Basis.Identity.Scaled(Vector3.One * k), c));
    }

    /// <summary>
    /// Splits every triangle that stands at walking height (knee to head) and spans more than <paramref name="most"/>
    /// metres both ways into smaller ones, so the region's walk grid, which blocks each such triangle's whole box, blocks
    /// only where it stands (a wall face slanting across the grid would otherwise close the gateway beside it).
    /// </summary>
    private static void Chop(Mesh3D m, int start, float most, Vector3 o, IReadOnlyList<float> gates, float plaza, float reach)
    {
        // Only near the ways in (and the plaza): elsewhere the coarse box does no harm worth the triangles.
        var dirs = gates.Select(Dir).ToArray();
        bool Near(float x0, float x1, float z0, float z1)
        {
            float cx = (x0 + x1) / 2 - o.X, cz = (z0 + z1) / 2 - o.Z, rr = MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / 2;
            float dist = MathF.Sqrt(cx * cx + cz * cz);
            if (dist - rr > reach)
                return false;
            if (dist - rr < plaza + 1f)
                return true;
            foreach (Vector2 d in dirs)
            {
                float along = cx * d.X + cz * d.Y, side = MathF.Abs(cx * d.Y - cz * d.X);
                if (along + rr > 0 && side - rr < 4.5f * W)
                    return true;
            }
            return false;
        }
        int n = m.V.Count - start;
        if (n <= 0)
            return;
        var v = m.V.GetRange(start, n);
        var nn = m.N.GetRange(start, n);
        var cc = m.C.GetRange(start, n);
        var uu = m.U.GetRange(start, n);
        m.V.RemoveRange(start, n);
        m.N.RemoveRange(start, n);
        m.C.RemoveRange(start, n);
        m.U.RemoveRange(start, n);
        void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 nrm, Color col, Vector2 u, int depth)
        {
            float y0 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), y1 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            float dx = MathF.Max(a.X, MathF.Max(b.X, c.X)) - MathF.Min(a.X, MathF.Min(b.X, c.X));
            float dz = MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - MathF.Min(a.Z, MathF.Min(b.Z, c.Z));
            if (depth < 10 && y0 <= 1.8f && y1 >= 0.5f && MathF.Min(dx, dz) > most
                && Near(MathF.Min(a.X, MathF.Min(b.X, c.X)), MathF.Max(a.X, MathF.Max(b.X, c.X)), MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), MathF.Max(a.Z, MathF.Max(b.Z, c.Z))))
            {
                // Halve the side longest across the ground (splitting up the height gains nothing), keeping the winding.
                static float H(Vector3 p, Vector3 q) => (p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z);
                float ab = H(a, b), bc = H(b, c), ca = H(c, a);
                if (ab >= bc && ab >= ca)
                {
                    Vector3 h = (a + b) / 2;
                    Add(a, h, c, nrm, col, u, depth + 1);
                    Add(h, b, c, nrm, col, u, depth + 1);
                }
                else if (bc >= ca)
                {
                    Vector3 h = (b + c) / 2;
                    Add(a, b, h, nrm, col, u, depth + 1);
                    Add(a, h, c, nrm, col, u, depth + 1);
                }
                else
                {
                    Vector3 h = (c + a) / 2;
                    Add(a, b, h, nrm, col, u, depth + 1);
                    Add(h, b, c, nrm, col, u, depth + 1);
                }
                return;
            }
            m.V.Add(a); m.V.Add(b); m.V.Add(c);
            m.N.Add(nrm); m.N.Add(nrm); m.N.Add(nrm);
            m.C.Add(col); m.C.Add(col); m.C.Add(col);
            m.U.Add(u); m.U.Add(u); m.U.Add(u);
        }
        for (int t = 0; t + 2 < n; t += 3)
            Add(v[t], v[t + 1], v[t + 2], nn[t], cc[t], uu[t], 0);
    }

    /// <summary>
    /// How much wider than drawn the ways through must be built, for a model that will be shrunk to fit its pad: the
    /// streets, gateways and arches keep their full width in the end (5 m and more) however small the place is drawn.
    /// </summary>
    [ThreadStatic]
    private static float wide;

    private static float W => wide > 0 ? wide : 1f;

    /// <summary>The radius of the plaza the roads pave in the middle of a pad (as Region3D.PlazaR).</summary>
    private static float PlazaR(float r) => Math.Clamp(r * 0.19f, 10f, 14f);

    private static Vector3 Off(Vector3 c, float rot, float x, float z) => c + new Vector3(x, 0, z).Rotated(Vector3.Up, rot);

    private static List<Vector3> Ring(Vector3 c, float r, int n, float rot, Random rnd, float wobble)
    {
        var ring = new List<Vector3>(n);
        for (int i = 0; i < n; i++)
        {
            float a = rot + Mathf.Tau * i / n;
            float rr = r * (1f + (float)(rnd.NextDouble() - 0.5) * wobble);
            ring.Add(c + new Vector3(MathF.Cos(a) * rr, 0, MathF.Sin(a) * rr));
        }
        return ring;
    }

    private static Color RoofOf(Random rnd, params Color[] cols) => cols[rnd.Next(cols.Length)].Lightened((float)(rnd.NextDouble() * 0.08 - 0.04));

    public static void Shard(Mesh3D m, Vector3 at, float h, Color col, Random rnd)
    {
        float lean = (float)(rnd.NextDouble() - 0.5) * 0.5f, r = h * 0.22f;
        Vector3 tip = at + new Vector3(lean * h, h, (float)(rnd.NextDouble() - 0.5) * 0.4f * h);
        Vector3 mid = at + new Vector3(lean * h * 0.3f, h * 0.25f, 0);
        int n = 5;
        for (int i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            Vector3 p0 = mid + new Vector3(MathF.Cos(a0) * r, 0, MathF.Sin(a0) * r), p1 = mid + new Vector3(MathF.Cos(a1) * r, 0, MathF.Sin(a1) * r);
            Vector3 o = (p0 + p1) / 2 - mid;
            m.TriFacing(p0, p1, tip, o, i % 2 == 0 ? col : col.Lightened(0.15f), glow: 0.9f);
            m.TriFacing(p0, p1, at, o - new Vector3(0, 1, 0), col.Darkened(0.2f), glow: 0.6f);
        }
    }

    private static void Pavilion(Mesh3D m, Vector3 c, float rot)
    {
        m.Prism(c, 5.2f, 5.0f, 0.8f, 8, Stone);
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * i / 6;
            m.Prism(c + new Vector3(MathF.Cos(a) * 3.6f, 0.8f, MathF.Sin(a) * 3.6f), 0.22f, 0.2f, 3f, 6, Lacquer, cap: false);
        }
        Roof(m, c + new Vector3(0, 3.8f, 0), rot, 7f, 7f, 2.6f, 1.2f, RoofKind.Pyramid, 0.9f, TempleGreen);
        LanternPost(m, c + new Vector3(5.5f, 0, 2f));
    }
}
