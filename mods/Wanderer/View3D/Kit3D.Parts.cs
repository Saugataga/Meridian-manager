using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// The buildings places are made of, each in its own frame: <c>at</c> is the middle of its foot, <c>rot</c> turns
/// its front (local +z) to face the street. Kept to a few hundred triangles each so a town of them stays cheap.
/// </summary>
internal static partial class Kit3D
{
    // Extra colours for the lived-in world.
    private static readonly Color Mud = Palette.Hex(0xc2a47a), MudDark = Palette.Hex(0xa88a62), Whitewash = Palette.Hex(0xece4d2),
        Charcoal = Palette.Hex(0x3a3c40), TileDark = Palette.Hex(0x3e4448), TileWarm = Palette.Hex(0x5a5048), ThatchOld = Palette.Hex(0x8a7650),
        WoodLight = Palette.Hex(0x8a6a48), WoodGrey = Palette.Hex(0x7a6e62), Soil = Palette.Hex(0x7a5e40), Hay = Palette.Hex(0xd8c078),
        Indigo = Palette.Hex(0x3a4a7a), Ochre = Palette.Hex(0xc0903a), Cloth = Palette.Hex(0xd8ccb0), Water = Palette.Hex(0x4f8a8a),
        Bronze = Palette.Hex(0x6a5a3a), Jade = Palette.Hex(0x6fe0c0), GlazeYellow = Palette.Hex(0xd8a83a), Vermilion = Palette.Hex(0xb8402e);

    private static Vector3 L(Vector3 at, float rot, float x, float y, float z) => at + new Vector3(x, y, z).Rotated(Vector3.Up, rot);

    /// <summary>A hanging paper lantern: glows at night.</summary>
    private static void HangLantern(Mesh3D m, Vector3 p, Color? col = null)
    {
        m.Box(p + new Vector3(0, 0.45f, 0), new Vector3(0.05f, 0.25f, 0.05f), Timber);
        m.Prism(p, 0.22f, 0.22f, 0.45f, 5, col ?? Lantern, glow: 1f);
    }

    /// <summary>A small house: footing, walls, door and a window or two at the front, a gabled roof.</summary>
    private static void House(Mesh3D m, Vector3 at, float rot, float w, float d, float wallH, Color wall, Color tile, bool thatch, Random r, float doorAt = 0f)
    {
        m.Box(at + new Vector3(0, -0.4f, 0), new Vector3(w + 0.3f, 0.65f, d + 0.3f), thatch ? MudDark.Darkened(0.15f) : Stone.Darkened(0.05f), rot);
        Vector3 b = at + new Vector3(0, 0.25f, 0);
        m.Box(b, new Vector3(w, wallH, d), wall, rot);
        if (!thatch)
            m.Box(b + new Vector3(0, wallH - 0.32f, 0), new Vector3(w + 0.08f, 0.32f, d + 0.08f), Timber, rot);
        // Corner posts on the front.
        foreach (float sx in new[] { -1f, 1f })
            m.Box(L(b, rot, sx * (w / 2 - 0.06f), 0, d / 2 + 0.02f), new Vector3(0.2f, wallH, 0.12f), Timber, rot);
        float dx = doorAt * (w / 2 - 1f);
        m.Box(L(b, rot, dx, 0, d / 2 + 0.05f), new Vector3(1.1f, 2.0f, 0.1f), Timber.Darkened(0.2f), rot);
        int nwin = w > 4.5f ? 2 : 1;
        for (int i = 0; i < nwin; i++)
        {
            float x = nwin == 1 ? (dx > 0 ? -w / 4 : w / 4) : (i == 0 ? -1 : 1) * (w / 2 - 1.0f);
            if (MathF.Abs(x - dx) < 1.0f)
                continue;
            m.Box(L(b, rot, x, 1.0f, d / 2 + 0.04f), new Vector3(0.8f, 0.7f, 0.08f), Window, rot, glow: 1f);
        }
        float roofH = Math.Clamp(d * 0.42f, 1.2f, 2.6f);
        if (thatch)
            Roof(m, b + new Vector3(0, wallH, 0), rot, w, d, roofH * 1.15f, 0.55f, RoofKind.HipGable, 0f, tile, wall, 2, 2, false);
        else
            Roof(m, b + new Vector3(0, wallH, 0), rot, w, d, roofH, 0.5f, RoofKind.Gable, 0.18f, tile, wall, 2, 3);
    }

    /// <summary>
    /// A shophouse fronting a street: open shop front with its counter and goods, a signboard and lanterns; one storey
    /// under an awning, or two with a balcony.
    /// </summary>
    private static void ShopHouse(Mesh3D m, Vector3 at, float rot, float w, float d, bool two, Color tile, Random r)
    {
        Color wall = r.Next(3) == 0 ? WoodLight : Whitewash;
        m.Box(at + new Vector3(0, -0.4f, 0), new Vector3(w + 0.3f, 0.6f, d + 0.3f), Stone.Darkened(0.05f), rot);
        Vector3 b = at + new Vector3(0, 0.2f, 0);
        float h1 = 3.0f, h = two ? 5.6f : 3.0f;
        m.Box(L(b, rot, 0, 0, -0.4f), new Vector3(w, h, d - 0.8f), wall, rot);
        // The open front: a dark interior lit at night, a counter, posts.
        m.Box(L(b, rot, 0, 0, d / 2 - 0.4f), new Vector3(w - 0.6f, h1 - 0.4f, 0.1f), Window.Darkened(0.1f), rot, glow: 0.7f);
        m.Box(L(b, rot, 0, 0, d / 2 - 0.15f), new Vector3(w * 0.55f, 0.95f, 0.5f), WoodLight.Darkened(0.1f), rot);
        foreach (float sx in new[] { -1f, 1f })
            m.Box(L(b, rot, sx * (w / 2 - 0.1f), 0, d / 2 - 0.3f), new Vector3(0.22f, h, 0.22f), Timber, rot);
        m.Box(L(b, rot, 0, h1 - 0.4f, d / 2 - 0.3f), new Vector3(w, 0.4f, 0.3f), Timber, rot);
        // Goods on the counter: jars, bolts of cloth, baskets.
        Color[] goods = { Ochre, Indigo, Vermilion, Hay, Palette.Hex(0x5a7a4a), Cloth };
        for (int i = 0; i < 3; i++)
            m.Prism(L(b, rot, -w * 0.2f + i * w * 0.2f, 0.95f, d / 2 - 0.1f), 0.18f, 0.14f, 0.35f, 5, goods[r.Next(goods.Length)]);
        // The signboard: a plaque over the front and a hanging sign standing out into the street.
        Color sign = r.Next(3) switch { 0 => Lacquer, 1 => Charcoal, _ => Palette.Hex(0x2a3a5a) };
        m.Box(L(b, rot, 0, h1 - 0.35f, d / 2 - 0.1f), new Vector3(w * 0.5f + 0.15f, 0.62f, 0.08f), Gold.Darkened(0.2f), rot);
        m.Box(L(b, rot, 0, h1 - 0.3f, d / 2 - 0.04f), new Vector3(w * 0.5f, 0.52f, 0.08f), sign, rot);
        float sx2 = r.Next(2) == 0 ? -1 : 1;
        m.Box(L(b, rot, sx2 * (w / 2 - 0.15f), h1 - 0.25f, d / 2 + 0.6f), new Vector3(0.08f, 0.08f, 1.0f), Timber, rot);
        m.Box(L(b, rot, sx2 * (w / 2 - 0.15f), h1 - 2.05f, d / 2 + 0.85f), new Vector3(0.1f, 1.8f, 0.55f), sign.Lightened(0.08f), rot);
        HangLantern(m, L(b, rot, -sx2 * (w / 2 - 0.5f), h1 - 1.0f, d / 2 + 0.25f));
        if (two)
        {
            // The upper floor: a balcony rail, windows lit at night.
            m.Box(L(b, rot, 0, h1, d / 2 - 0.3f), new Vector3(w, 0.2f, 0.9f), Timber, rot);
            m.Box(L(b, rot, 0, h1 + 0.2f, d / 2 + 0.1f), new Vector3(w, 0.8f, 0.08f), Lacquer.Darkened(0.15f), rot);
            int nw = Math.Max(1, (int)(w / 1.8f));
            for (int i = 0; i < nw; i++)
                m.Box(L(b, rot, -w / 2 + (i + 0.5f) * w / nw, h1 + 1.0f, d / 2 - 0.82f), new Vector3(w / nw * 0.6f, 1.2f, 0.08f), Window, rot, glow: 1f);
            Roof(m, L(b, rot, 0, h, -0.4f), rot, w, d - 0.8f, Math.Clamp(d * 0.36f, 1.4f, 2.4f), 0.6f, RoofKind.Gable, 0.25f, tile, wall, 2, 3);
        }
        else
        {
            // An awning of tile on brackets over the front.
            Roof(m, L(b, rot, 0, h, -0.4f), rot, w, d - 0.8f, Math.Clamp(d * 0.34f, 1.3f, 2.2f), 0.5f, RoofKind.Gable, 0.2f, tile, wall, 2, 3);
            Vector3 a0 = L(b, rot, -w / 2 - 0.2f, h1 - 0.1f, d / 2 - 0.3f), a1 = L(b, rot, w / 2 + 0.2f, h1 - 0.1f, d / 2 - 0.3f);
            Vector3 a2 = L(b, rot, w / 2 + 0.2f, h1 - 0.6f, d / 2 + 1.2f), a3 = L(b, rot, -w / 2 - 0.2f, h1 - 0.6f, d / 2 + 1.2f);
            Vector3 up = new Vector3(0, 1, 0) + new Vector3(0, 0, 0.3f).Rotated(Vector3.Up, rot);
            m.QuadFacing(a0, a1, a2, a3, up, tile.Darkened(0.05f));
            m.QuadFacing(a0, a1, a2, a3, -up, Timber);
        }
    }

    /// <summary>
    /// A courtyard house (a small siheyuan): an enclosing wall with its gate at the front corner, the main hall at
    /// the back facing the gate side, one or two side wings and a tree in the yard.
    /// </summary>
    private static void Courtyard(Site s, Vector2 c, float rot, float w, float d, Color tile, bool rich, bool walled = true)
    {
        Mesh3D m = s.M;
        Vector3 at = s.At(c);
        Color wall = rich ? Whitewash : s.Pick(Whitewash, Mud, Whitewash);
        float wh = 2.4f;
        // The yard floor, swept earth or brick.
        var floor = new List<Vector2> { new(-w / 2, -d / 2), new(w / 2, -d / 2), new(w / 2, d / 2), new(-w / 2, d / 2) };
        Disc(m, at + new Vector3(0, 0.04f, 0), floor.Select(q => Rot2(q, rot)).ToList(), rich ? Palette.Hex(0x9a948a) : Palette.Hex(0xa8946e));
        float gateX = (s.Chance(0.5) ? 1 : -1) * (w / 2 - 2.0f);
        if (walled)
        {
            var poly = floor.Select(q => Rot2(q, rot) + c).ToList();
            var gate = new WallGate(Rot2(new Vector2(gateX, d / 2), rot) + c, rot, rot);
            PolyWall(s, poly, new List<WallGate> { gate }, 1.1f, WallKind.Plaster, wh, 0.45f, wall, TileDark);
            // The gate: a little roof on posts, dark doors, a lantern each side for a rich house.
            Vector3 g = L(at, rot, gateX, 0, d / 2);
            foreach (float sx in new[] { -1f, 1f })
                m.Box(L(g, rot, sx * 1.05f, 0, 0), new Vector3(0.3f, 2.7f, 0.6f), rich ? Lacquer : Timber, rot);
            m.Box(L(g, rot, 0, 0.05f, 0.05f), new Vector3(1.8f, 2.3f, 0.08f), Lacquer.Darkened(0.35f), rot);
            Roof(m, g + new Vector3(0, 2.7f, 0), rot, 2.6f, 1.3f, 0.8f, 0.4f, RoofKind.Gable, 0.2f, tile, null, 2, 2);
            if (rich)
                foreach (float sx in new[] { -1f, 1f })
                    HangLantern(m, L(g, rot, sx * 1.0f, 2.0f, 0.6f));
        }
        // The main hall across the back, its front to the yard.
        float hd = Math.Min(5f, d * 0.34f);
        House(m, L(at, rot, 0, 0, -d / 2 + hd / 2 + 0.4f), rot, w - 1.4f, hd, rich ? 3.0f : 2.7f, Whitewash, tile, false, s.R);
        // Side wings facing in across the yard.
        int wings = rich || w > 13 ? 2 : 1;
        float wl = d - hd - 4.2f, ww = Math.Min(3.8f, w * 0.26f);
        for (int k = 0; k < wings; k++)
        {
            float sx = k == 0 ? (gateX > 0 ? -1 : 1) : (gateX > 0 ? 1 : -1);
            if (wl < 3f)
                break;
            House(m, L(at, rot, sx * (w / 2 - ww / 2 - 0.4f), 0, -d / 2 + hd + 0.8f + wl / 2 - (k == 1 ? 0.6f : 0)), rot - sx * Pi / 2, k == 1 ? wl - 1.6f : wl, ww, 2.5f, wall, tile, false, s.R);
        }
        // A tree in the yard (pomegranate, jujube or locust), or a big water jar.
        Vector2 yard = c + Rot2(new Vector2(-gateX * 0.25f, d * 0.12f), rot);
        if (s.Chance(0.75))
            Tree(s, yard, s.Pick(Flora3D.K.Broadleaf, Flora3D.K.BroadleafB, Flora3D.K.Plum, Flora3D.K.Blossom, Flora3D.K.Ginkgo), s.F(0.45f, 0.65f), 0);
        else
            m.Prism(s.At(yard), 0.55f, 0.45f, 0.8f, 6, Palette.Hex(0x5a4a3a));
    }

    /// <summary>An open shed on posts under thatch, with hay or firewood stacked under it.</summary>
    private static void Shed(Mesh3D m, Vector3 at, float rot, float w, float d, Random r)
    {
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            m.Box(L(at, rot, sx * (w / 2 - 0.15f), 0, sz * (d / 2 - 0.15f)), new Vector3(0.2f, 2.4f, 0.2f), WoodGrey, rot);
        if (r.Next(2) == 0)
            for (int i = 0; i < 3; i++)
                m.Box(L(at, rot, -w / 4 + i * 0.1f, i * 0.45f, -0.2f + i * 0.1f), new Vector3(w * 0.45f - i * 0.3f, 0.45f, d * 0.5f), WoodLight.Darkened(0.05f * i), rot + 0.05f * i);
        else
            m.Blob(L(at, rot, w * 0.12f, 0.7f, 0), new Vector3(w * 0.3f, 0.9f, d * 0.32f), Hay, r.Next(), 0.15f, 0.1f, flatBottom: -0.6f);
        Roof(m, at + new Vector3(0, 2.4f, 0), rot, w, d, 1.3f, 0.45f, RoofKind.Gable, 0f, r.Next(3) == 0 ? TileDark : Thatch, WoodGrey, 2, 2, false);
    }

    /// <summary>A round granary on a stone base, its thatch cone hat.</summary>
    private static void Granary(Mesh3D m, Vector3 at, float rot, Random r)
    {
        float rr = 2.0f + (float)r.NextDouble() * 0.6f;
        m.Prism(at + new Vector3(0, -0.3f, 0), rr + 0.3f, rr + 0.2f, 1.0f, 8, Stone.Darkened(0.08f));
        m.Prism(at + new Vector3(0, 0.7f, 0), rr, rr * 0.96f, 2.6f, 8, Mud, cap: false);
        m.Box(L(at, rot, 0, 1.0f, rr * 0.95f), new Vector3(0.8f, 1.4f, 0.12f), Timber, rot);
        m.Cone(at + new Vector3(0, 3.2f, 0), rr + 0.7f, 2.4f, 8, Thatch);
        m.Prism(at + new Vector3(0, 5.4f, 0), 0.25f, 0.05f, 0.5f, 4, ThatchOld);
    }

    /// <summary>A market stall: four poles, a cloth awning, a table of wares.</summary>
    private static void Stall(Mesh3D m, Vector3 at, float rot, Color awning, Random r)
    {
        float w = 2.6f, d = 1.8f;
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            m.Box(L(at, rot, sx * w / 2, 0, sz * d / 2), new Vector3(0.08f, sz > 0 ? 2.3f : 2.0f, 0.08f), WoodGrey, rot);
        m.Box(L(at, rot, 0, 0, 0.2f), new Vector3(w - 0.3f, 0.85f, 1.0f), WoodLight, rot);
        Vector3 a0 = L(at, rot, -w / 2 - 0.15f, 2.3f, d / 2 + 0.35f), a1 = L(at, rot, w / 2 + 0.15f, 2.3f, d / 2 + 0.35f);
        Vector3 a2 = L(at, rot, w / 2 + 0.15f, 2.0f, -d / 2 - 0.2f), a3 = L(at, rot, -w / 2 - 0.15f, 2.0f, -d / 2 - 0.2f);
        m.Quad(a0, a1, a2, a3, awning, 0.25f);
        m.Quad(a0, a3, a2, a1, awning.Darkened(0.25f), 0.25f);
        Color[] goods = { Ochre, Hay, Vermilion, Palette.Hex(0x6a9a4a), Indigo, Palette.Hex(0xe8d8b8), Palette.Hex(0xb86a3a) };
        for (int i = 0; i < 3; i++)
            m.Box(L(at, rot, -0.8f + i * 0.8f, 0.85f, 0.2f), new Vector3(0.6f, 0.2f + (float)r.NextDouble() * 0.2f, 0.6f), goods[r.Next(goods.Length)], rot + (float)r.NextDouble() * 0.3f);
    }

    /// <summary>A well: a stone curb, dark water, a windlass frame under a tiny roof.</summary>
    private static void Well(Mesh3D m, Vector3 at, float rot)
    {
        m.Prism(at + new Vector3(0, -0.1f, 0), 1.6f, 1.55f, 0.18f, 8, Stone.Lightened(0.05f));
        m.Prism(at, 0.95f, 0.9f, 0.8f, 8, Stone, cap: false);
        m.Prism(at + new Vector3(0, 0.6f, 0), 0.8f, 0.8f, 0.01f, 8, Palette.Hex(0x22303a));
        foreach (float sx in new[] { -1f, 1f })
            m.Box(L(at, rot, sx * 1.05f, 0, 0), new Vector3(0.14f, 2.0f, 0.14f), Timber, rot);
        Log(m, L(at, rot, -1.1f, 1.45f, 0), L(at, rot, 1.1f, 1.45f, 0), 0.1f, 5, WoodLight);
        Roof(m, at + new Vector3(0, 2.0f, 0), rot, 2.4f, 1.0f, 0.6f, 0.3f, RoofKind.Gable, 0.15f, TileDark, null, 1, 2);
        m.Prism(L(at, rot, 0.6f, 0.8f, 0.6f), 0.2f, 0.16f, 0.3f, 5, WoodLight);
    }

    /// <summary>A fenced vegetable plot: rows of greens on dark soil inside a wattle fence.</summary>
    private static void Plot(Site s, Vector2 c, float rot, float w, float d)
    {
        Mesh3D m = s.M;
        int rows = Math.Max(3, (int)(w / 1.1f));
        Color green = s.Pick(Palette.Hex(0x6a9a4a), Palette.Hex(0x7aa852), Palette.Hex(0x5a8a52), Palette.Hex(0x8aa84a));
        for (int i = 0; i < rows; i++)
        {
            float x = -w / 2 + (i + 0.5f) * w / rows;
            Vector2 a = c + Rot2(new Vector2(x, -d / 2 + 0.3f), rot), b = c + Rot2(new Vector2(x, d / 2 - 0.3f), rot);
            float ga = s.G(a), gb = s.G(b);
            Vector2 n = Rot2(new Vector2(w / rows * 0.5f, 0), rot);
            m.QuadFacing(s.At(a + n, ga + 0.08f), s.At(b + n, gb + 0.08f), s.At(b - n, gb + 0.08f), s.At(a - n, ga + 0.08f), Vector3.Up, Soil);
            Vector2 n2 = n * 0.6f;
            m.QuadFacing(s.At(a + n2, ga + 0.22f), s.At(b + n2, gb + 0.22f), s.At(b - n2, gb + 0.22f), s.At(a - n2, ga + 0.22f), Vector3.Up, i % 2 == 0 ? green : green.Darkened(0.12f), 0.15f);
        }
        // Wattle fence: posts and a woven rail.
        var corners = new[] { new Vector2(-w / 2, -d / 2), new Vector2(w / 2, -d / 2), new Vector2(w / 2, d / 2), new Vector2(-w / 2, d / 2) }.Select(q => c + Rot2(q, rot)).ToArray();
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = corners[i], b = corners[(i + 1) % 4];
            if (i == 2)
                b = a.Lerp(b, 0.7f);
            float len = a.DistanceTo(b);
            Vector2 mid = (a + b) / 2;
            m.Box(s.At(mid, s.G(mid) + 0.25f), new Vector3(len, 0.45f, 0.08f), WoodGrey, -MathF.Atan2(b.Y - a.Y, b.X - a.X));
            int np = Math.Max(1, (int)(len / 2.5f));
            for (int k = 0; k <= np; k++)
            {
                Vector2 q = a.Lerp(b, k / (float)np);
                m.Box(s.At(q, s.G(q) - 0.2f), new Vector3(0.1f, 1.2f, 0.1f), Timber, rot);
            }
        }
    }

    /// <summary>A threshing floor: a round of beaten earth, haystacks, a stone roller.</summary>
    private static void Threshing(Site s, Vector2 c, float r)
    {
        Mesh3D m = s.M;
        m.Prism(s.At(c, -0.2f), r, r, 0.3f, 12, Palette.Hex(0xc8b088));
        for (int i = 0; i < 3; i++)
        {
            Vector2 q = c + Dir(s.F() * Tau) * (r * s.F(0.3f, 0.7f));
            float hr = s.F(1.0f, 1.5f);
            m.Prism(s.At(q, 0.05f), hr, hr, 0.9f, 7, Hay.Darkened(0.05f), cap: false);
            m.Cone(s.At(q, 0.95f), hr * 1.05f, hr * 1.4f, 7, Hay);
        }
        Vector2 rq = c + Dir(s.F() * Tau) * (r * 0.4f);
        Log(m, s.At(rq + new Vector2(-0.6f, 0), 0.45f), s.At(rq + new Vector2(0.6f, 0), 0.45f), 0.38f, 7, Stone.Lightened(0.05f));
    }

    /// <summary>A bronze incense burner: a round belly on three legs, with a lid.</summary>
    private static void Cauldron(Mesh3D m, Vector3 at, float size = 1f)
    {
        for (int i = 0; i < 3; i++)
            m.Prism(at + new Vector3(MathF.Cos(i * Tau / 3) * 0.5f, 0, MathF.Sin(i * Tau / 3) * 0.5f) * size, 0.1f * size, 0.08f * size, 0.6f * size, 4, Bronze);
        m.Prism(at + new Vector3(0, 0.5f, 0) * size, 0.55f * size, 0.75f * size, 0.6f * size, 8, Bronze.Lightened(0.05f));
        m.Prism(at + new Vector3(0, 1.1f, 0) * size, 0.75f * size, 0.3f * size, 0.35f * size, 8, Bronze);
        m.Prism(at + new Vector3(0, 1.45f, 0) * size, 0.12f * size, 0.05f * size, 0.5f * size, 4, Bronze, glow: 0.4f);
    }

    /// <summary>A stone guardian lion on its pedestal.</summary>
    private static void Lion(Mesh3D m, Vector3 at, float rot, int seed)
    {
        m.Box(at, new Vector3(0.9f, 0.9f, 1.3f), Stone.Darkened(0.05f), rot);
        m.Blob(L(at, rot, 0, 1.4f, -0.1f), new Vector3(0.38f, 0.5f, 0.5f), Stone.Lightened(0.06f), seed, 0.2f);
        m.Blob(L(at, rot, 0, 2.0f, 0.2f), new Vector3(0.36f, 0.34f, 0.34f), Stone.Lightened(0.08f), seed + 1, 0.25f);
    }

    /// <summary>An inscribed stele: a slab under a little cap, on a base.</summary>
    private static void Stele(Mesh3D m, Vector3 at, float rot, float h, Color stone)
    {
        m.Box(at + new Vector3(0, -0.2f, 0), new Vector3(1.6f, 0.6f, 0.9f), stone.Darkened(0.1f), rot);
        m.Box(at + new Vector3(0, 0.4f, 0), new Vector3(1.1f, h, 0.32f), stone, rot);
        m.Box(L(at, rot, 0, 0.4f + h * 0.2f, 0.17f), new Vector3(0.5f, h * 0.65f, 0.02f), stone.Darkened(0.25f), rot);
        Roof(m, at + new Vector3(0, 0.4f + h, 0), rot, 1.1f, 0.32f, 0.35f, 0.15f, RoofKind.Hip, 0.1f, stone.Darkened(0.15f), null, 1, 2, false);
    }

    /// <summary>A gate arch of honour: two, four or six columns, a roof over each bay, the middle one highest.</summary>
    private static void GrandPaifang(Mesh3D m, Vector3 at, float rot, float w, float h, Color pillar, Color tile, int bays = 3)
    {
        w *= W;
        float bw = w / bays;
        for (int i = 0; i <= bays; i++)
        {
            float x = -w / 2 + i * bw;
            float ph = (i == 0 || i == bays) && bays > 1 ? h * 0.82f : h;
            m.Box(L(at, rot, x, -0.3f, 0), new Vector3(0.95f, 0.75f, 1.4f), Stone, rot);
            m.Prism(L(at, rot, x, 0, 0), 0.32f, 0.28f, ph, 6, pillar);
        }
        for (int i = 0; i < bays; i++)
        {
            bool mid = i == bays / 2;
            float x = -w / 2 + (i + 0.5f) * bw;
            float y = mid ? h : h * 0.82f;
            Slab(m, L(at, rot, x, y - 1.6f, 0), new Vector3(bw + 0.5f, 0.45f, 0.5f), Timber, rot);
            m.Box(L(at, rot, x, y - 1.1f, 0), new Vector3(bw - 0.4f, 0.7f, 0.25f), mid ? Gold.Darkened(0.1f) : TempleGreen, rot);
            Slab(m, L(at, rot, x, y - 0.4f, 0), new Vector3(bw + 0.6f, 0.45f, 0.6f), Timber, rot);
            Roof(m, L(at, rot, x, y + 0.05f, 0), rot, bw + 0.4f, 0.9f, mid ? 1.4f : 1.0f, 0.75f, RoofKind.HipGable, mid ? 0.7f : 0.5f, tile, null, 3, 3);
        }
        if (bays == 3)
            m.Box(L(at, rot, 0, h - 1.15f, 0.2f), new Vector3(bw * 0.55f, 0.6f, 0.06f), Charcoal, rot);
    }

    /// <summary>
    /// A gatehouse spanning a road: two piers either side of a clear passage, a beam over it, open doors, and a
    /// tower on top. <paramref name="tower"/>: 0 a roof on the gate itself, 1 a one-storey tower, 2 a double-eaved one.
    /// </summary>
    private static void Gatehouse(Site s, WallGate g, float wallH, float thick, Color wall, Color tile, int tower, float passage = 6.4f, bool timber = false)
    {
        Mesh3D m = s.M;
        Vector3 at = s.At(g.P);
        float rot = g.Face;
        passage *= W;
        float pierW = tower >= 2 ? 5.5f : tower == 1 ? 3.0f : 1.4f;
        float depth = tower >= 2 ? thick + 4f : thick + 1.2f;
        float clear = tower >= 2 ? 6.2f : 4.4f;
        float top = MathF.Max(wallH + (tower >= 1 ? 0.8f : 0.3f), clear + 0.8f);
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector3 pc = L(at, rot, sx * (passage / 2 + pierW / 2), -0.6f, 0);
            if (timber)
            {
                m.Prism(L(at, rot, sx * (passage / 2 + 0.4f), -0.5f, 0), 0.45f, 0.4f, top + 2.6f, 6, Timber.Lightened(0.1f));
                m.Box(L(at, rot, sx * (passage / 2 + 1.4f), -0.5f, 0), new Vector3(1.4f, top + 0.4f, 1.0f), Timber.Lightened(0.15f), rot);
            }
            else
                m.Box(pc, new Vector3(pierW, top + 0.6f, depth), wall, rot, wall.Lightened(0.04f));
            // Open doors folded back against the passage walls.
            m.Box(L(at, rot, sx * (passage / 2 - 0.08f), 0, -depth / 2 + 1.7f), new Vector3(0.14f, clear - 0.3f, passage / 2 - 0.2f), Lacquer.Darkened(0.3f), rot);
        }
        if (timber)
        {
            // A log gate: a beam across the posts under a small roof, watch platforms either side.
            Slab(m, L(at, rot, 0, top, 0), new Vector3(passage + 1.8f, 0.6f, 0.7f), Timber, rot);
            m.Box(L(at, rot, 0, top - 0.9f, 0.3f), new Vector3(2.0f, 0.7f, 0.06f), Charcoal, rot);
            Roof(m, L(at, rot, 0, top + 0.6f, 0), rot, passage + 2.4f, 1.6f, 1.1f, 0.6f, RoofKind.Gable, 0.3f, tile, null, 3, 2);
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector3 tp = L(at, rot, sx * (passage / 2 + 2.4f), 0, -1.4f);
                foreach (var (px, pz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    m.Box(L(tp, rot, px * 1.1f, -0.5f, pz * 1.1f), new Vector3(0.22f, wallH + 3.4f, 0.22f), Timber, rot);
                m.Box(L(tp, rot, 0, wallH + 1.2f, 0), new Vector3(2.8f, 0.25f, 2.8f), WoodLight, rot);
                m.Box(L(tp, rot, 0, wallH + 1.45f, 1.35f), new Vector3(2.8f, 0.9f, 0.1f), WoodGrey, rot);
                Roof(m, L(tp, rot, 0, wallH + 2.9f, 0), rot, 2.6f, 2.6f, 1.1f, 0.4f, RoofKind.Pyramid, 0.1f, Thatch, null, 2, 2);
            }
            HangLantern(m, L(at, rot, -passage / 2 + 0.4f, top - 1.3f, 0.6f));
            HangLantern(m, L(at, rot, passage / 2 - 0.4f, top - 1.3f, 0.6f));
            return;
        }
        // Masonry over the passage, its underside drawn.
        Slab(m, L(at, rot, 0, clear, 0), new Vector3(passage + 0.2f, top - clear, depth), tower == 0 ? Timber : wall.Darkened(0.04f), rot);
        // A name plaque over the outer mouth.
        m.Box(L(at, rot, 0, clear + 0.15f, depth / 2 + 0.03f), new Vector3(2.4f, MathF.Min(1.1f, top - clear - 0.25f), 0.08f), Charcoal, rot);
        m.Box(L(at, rot, 0, clear + 0.1f, depth / 2), new Vector3(2.6f, MathF.Min(1.2f, top - clear - 0.15f), 0.06f), Gold.Darkened(0.15f), rot);
        float tw = passage + pierW * 2 - 1.0f;
        if (tower == 0)
            Roof(m, L(at, rot, 0, top, 0), rot, tw, depth, 1.6f, 0.6f, RoofKind.HipGable, 0.4f, tile, null, 3, 3);
        else
        {
            // A parapet round the top and the tower hall.
            Vector3 tp = L(at, rot, 0, top, 0);
            Hall(m, tp, rot, tw - 1.6f, depth - 1.6f, tower >= 2 ? 3.4f : 2.6f, RoofKind.HipGable, tile, 0.3f, tower >= 2, wall: Lacquer.Darkened(0.05f), seg: tower >= 2 ? 6 : 4);
            foreach (float sx in new[] { -1f, 1f })
                Banner(m, L(at, rot, sx * (tw / 2 - 0.3f), top, depth / 2 - 0.3f), tower >= 2 ? Lacquer : Palette.Hex(0x3a5a7a));
        }
        foreach (float sx in new[] { -1f, 1f })
            HangLantern(m, L(at, rot, sx * (passage / 2 - 0.5f), clear - 0.7f, depth / 2 + 0.3f));
    }

    /// <summary>A drum or bell tower: a brick base, a pavilion under a double roof, the drum or bell inside.</summary>
    private static void DrumTower(Mesh3D m, Vector3 at, float rot, Color tile, bool bell, float size = 1f)
    {
        float bw = 6.5f * size, bh = 4.8f * size;
        m.Box(at + new Vector3(0, -0.4f, 0), new Vector3(bw, bh + 0.4f, bw), Brick.Lightened(0.1f), rot, Stone);
        // The arch through the base (a dark mouth front and back).
        foreach (float sz in new[] { -1f, 1f })
            m.Box(L(at, rot, 0, 0, sz * (bw / 2 + 0.01f)), new Vector3(2.0f * size, 2.8f * size, 0.06f), Charcoal.Darkened(0.3f), rot);
        Vector3 t = at + new Vector3(0, bh, 0);
        float pw = bw - 1.4f, ph = 3.0f * size;
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            m.Prism(L(t, rot, sx * pw / 2, 0, sz * pw / 2), 0.22f, 0.2f, ph, 6, Lacquer, cap: false);
        m.Box(t + new Vector3(0, ph - 0.4f, 0), new Vector3(pw + 0.1f, 0.4f, pw + 0.1f), Timber, rot);
        if (bell)
            m.Prism(t + new Vector3(0, ph * 0.25f, 0), 0.9f * size, 0.5f * size, 1.6f * size, 8, Bronze, glow: 0.1f);
        else
            m.Prism(t + new Vector3(0, 0.6f, 0), 1.0f * size, 1.0f * size, 1.0f * size, 10, Lacquer, glow: 0.1f);
        m.Box(t, new Vector3(pw + 0.6f, 0.2f, pw + 0.6f), Timber, rot);
        Roof(m, t + new Vector3(0, ph * 0.55f, 0), rot, pw + 1.6f, pw + 1.6f, 0.9f, 0.6f, RoofKind.Hip, 0.5f, tile, null, 4, 2, false);
        Roof(m, t + new Vector3(0, ph, 0), rot, pw, pw, 2.4f * size, 0.9f, RoofKind.Hip, 0.9f, tile, null, 4, 4);
        foreach (float sx in new[] { -1f, 1f })
            HangLantern(m, L(t, rot, sx * pw / 2, ph * 0.45f, pw / 2 + 0.2f));
    }

    /// <summary>
    /// A temple: a walled forecourt behind a red gate, an incense burner, the main hall on a raised base, cypresses.
    /// Its front (local +z) faces the plaza. Returns nothing: it takes its own ground on the plan beforehand.
    /// </summary>
    private static void Temple(Site s, Vector2 c, float rot, float w, float d, Color tile, bool pagoda)
    {
        Mesh3D m = s.M;
        Vector3 at = s.At(c);
        var poly = new[] { new Vector2(-w / 2, -d / 2), new Vector2(w / 2, -d / 2), new Vector2(w / 2, d / 2), new Vector2(-w / 2, d / 2) }.Select(q => Rot2(q, rot) + c).ToList();
        var gate = new WallGate(Rot2(new Vector2(0, d / 2), rot) + c, rot, rot);
        PolyWall(s, poly, new List<WallGate> { gate }, 1.8f, WallKind.Plaster, 2.6f, 0.5f, Vermilion.Lightened(0.12f), tile.Darkened(0.05f));
        Disc(m, at + new Vector3(0, 0.05f, 0), poly.Select(q => q - c).ToList(), Palette.Hex(0x9a948a));
        // The gate: red pillars, a roof.
        Vector3 g = L(at, rot, 0, 0, d / 2);
        foreach (float sx in new[] { -1f, 1f })
            m.Prism(L(g, rot, sx * 1.7f, 0, 0), 0.25f, 0.22f, 3.2f, 6, Lacquer);
        Slab(m, L(g, rot, 0, 3.0f, 0), new Vector3(4.2f, 0.4f, 0.6f), Timber, rot);
        Roof(m, L(g, rot, 0, 3.4f, 0), rot, 4.6f, 1.6f, 1.2f, 0.6f, RoofKind.HipGable, 0.5f, tile, null, 3, 3);
        // The hall at the back on its base, steps down to the court.
        float hw = w - 5f, hd = Math.Min(7f, d * 0.4f);
        Vector3 hp = L(at, rot, 0, 0, -d / 2 + hd / 2 + 1.6f);
        Hall(m, hp, rot, hw, hd, 3.6f, RoofKind.Hip, tile, 1.0f, wall: Vermilion.Lightened(0.05f), seg: 5);
        for (int k = 0; k < 3; k++)
            m.Box(L(hp, rot, 0, 0, hd / 2 + 0.6f + 0.45f * (2 - k)), new Vector3(3.0f, 0.33f * (k + 1), 0.45f), Stone.Lightened(0.05f), rot);
        Cauldron(m, L(at, rot, 0, 0, d * 0.08f));
        // Cypresses either side of the court.
        foreach (float sx in new[] { -1f, 1f })
            Tree(s, c + Rot2(new Vector2(sx * (w / 2 - 2.0f), d * 0.12f), rot), Flora3D.K.Cypress, s.F(0.55f, 0.7f), 0);
        if (pagoda)
            Pagoda(m, L(at, rot, w / 2 - 3.5f, 0, -d / 2 + 3.5f), 3, 1.6f, tile, Whitewash);
    }
}
