using Cultivation.Sim.Items;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using G = Wanderer.View.PlaceScene.Ground3D;
using O = Wanderer.View.PlaceScene.Thing3D;
using L = Wanderer.View.PlaceScene.Land3D;
using H = Wanderer.View.PlaceScene.House3D;
using K = Wanderer.View3D.Flora3D.K;

namespace Wanderer.View3D;

// The place outside: its ground as one mesh (the squares' colours blended at their corners, the water sunk into
// basins under a flat surface), everything built on it merged into one mesh (houses, walls, cliffs, stalls, wells,
// bridges...), and what grows on it from the 3D map's own trees, shrubs and stones as one MultiMesh a kind.
internal sealed partial class Place3D
{
    private const float BridgeDeck = 0.3f, WaterY = -0.12f, Bed = -0.55f;

    private float[] hgt = Array.Empty<float>();
    private readonly Dictionary<K, List<Transform3D>> growth = new();
    private static readonly Dictionary<K, (Mesh3D Mesh, float Top)> floraMeshes = new();

    private int N => Scene.Size3D;
    private bool InN(int x, int y) => x >= 0 && y >= 0 && x < N && y < N;

    /// <summary>How high what stands on a square reaches (for the mouse): 0 open ground, a house's roof, a wall's top.</summary>
    private float HeightAt(Vector2I p)
    {
        if (Inside)
            return RoomHeightAt(p); // Place3D.Room.cs
        return InN(p.X, p.Y) ? hgt[p.Y * N + p.X] : 0f;
    }

    private uint Hs(int x, int y, int salt = 0) => Scene.Hash3D(x + salt * 131, y + salt * 71);
    private float J(int x, int y, int salt = 0) => ((Hs(x, y, salt) >> 8) & 255) / 255f;

    private bool Wet(int x, int y)
    {
        if (!InN(x, y))
            return false;
        G g = Scene.GroundAt3D(x, y);
        return g is G.Water or G.Bridge || g == G.Frame && Scene.Wild3D && Scene.WetBeside3D(x, y);
    }

    private void BuildTown(World world)
    {
        int n = N;
        hgt = new float[n * n];
        growth.Clear();
        BuildHeights(); // Place3D.Height.cs
        Mesh3D earth = new(), cobble = new();
        town.AddChild(new MeshInstance3D { Mesh = GroundMesh(earth, cobble).ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Ground" });
        if (earth.Triangles > 0)
            town.AddChild(new MeshInstance3D { Mesh = earth.ToMesh(), MaterialOverride = RoadMat(false), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Lanes" });
        if (cobble.Triangles > 0)
            town.AddChild(new MeshInstance3D { Mesh = cobble.ToMesh(), MaterialOverride = RoadMat(true), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Paving" });
        if (WaterMesh() is { Triangles: > 0 } water)
            town.AddChild(new MeshInstance3D { Mesh = water.ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "Water" });

        var m = new Mesh3D();
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                Square(m, x, y);
        foreach (var b in Scene.Buildings3D)
            Building(m, b.R, b.Kind, b.Roof, b.Door);
        if (!Scene.Wild3D)
            foreach (Vector2I e in Scene.Exits3D)
            {
                // The town's gate over its way out.
                bool onSide = e.X == 0 || e.X == n - 1;
                Gateway(m, Centre(e.X, e.Y), onSide ? Mathf.Pi / 2 : 0f, 4.6f, Scene.Type3D == LocationType.ClanEstate ? Palette.Hex(0x3a3a40) : Palette.Hex(0x2f5a4a));
            }
        Outskirts();
        town.AddChild(new MeshInstance3D { Mesh = m.ToMesh(), MaterialOverride = flora, Name = "Built" });

        foreach (var (kind, list) in growth)
        {
            if (list.Count == 0)
                continue;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = FloraOf(kind).Mesh.ToMesh(), InstanceCount = list.Count };
            for (int i = 0; i < list.Count; i++)
                mm.SetInstanceTransform(i, list[i]);
            bool shade = Flora3D.CastsShade(kind) && !Flora3D.IsClutter(kind);
            town.AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm,
                MaterialOverride = flora,
                Name = "Grow" + kind,
                CastShadow = shade ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        var exits = ExitsMesh();
        exitsNode = new MeshInstance3D { Mesh = exits.ToMesh(), MaterialOverride = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "WayOut" };
        Root.AddChild(exitsNode);
    }

    // --- The ground --------------------------------------------------------------------------------

    private Color GroundColor(int x, int y)
    {
        float j = J(x, y);
        return Scene.GroundAt3D(x, y) switch
        {
            G.Grass => Scene.FloorTone3D(j),
            G.Dirt => Scene.DirtTone3D(j),
            G.Road => Scene.DirtTone3D(j).Darkened(0.06f),
            G.Trail => Scene.FloorTone3D(j).Lerp(Scene.DirtTone3D(j), 0.5f),
            G.Sand => Palette.Hex(0xd8c48e).Lerp(Palette.Hex(0xe2ce98), j),
            G.Mud => Palette.Hex(0x6a5a3a).Lerp(Palette.Hex(0x745f40), j),
            G.Water or G.Bridge => Palette.Hex(0x4e5a44),
            G.Stairs => Palette.Hex(0xb4ac98).Lerp(Palette.Hex(0xbcb4a0), j),
            G.Paving => Palette.Hex(0xa49c88).Lerp(Palette.Hex(0xaea692), j),
            G.Edge => Scene.Wild3D ? Scene.DirtTone3D(0.5f) : Palette.Hex(0xa49c88),
            _ => Scene.Wild3D ? (Wet(x, y) ? Palette.Hex(0x4e5a44) : Scene.FloorTone3D(j).Darkened(0.2f)) : Palette.Hex(0x6a5a44),
        };
    }

    /// <summary>How a square is surfaced: the land's own colour, trodden earth, or paving stones.</summary>
    private enum Pave : byte { None, Earth, Cobble }

    private bool Paved => Scene.Type3D is LocationType.City or LocationType.SectGate or LocationType.ClanEstate;

    private Pave PaveOf(int x, int y)
    {
        if (!InN(x, y))
            return Pave.None;
        return Scene.GroundAt3D(x, y) switch
        {
            G.Paving or G.Stairs => Pave.Cobble,
            G.Road => Paved ? Pave.Cobble : Pave.Earth,
            G.Trail => Pave.Earth,
            G.Edge => Paved && !Scene.Wild3D ? Pave.Cobble : Pave.Earth,
            _ => Pave.None,
        };
    }

    /// <summary>The ground's normal at a corner, from the heights of the corners round it.</summary>
    private Vector3 CornerNormal(int cx, int cy)
    {
        if (!hilly)
            return Vector3.Up;
        float dx = (Hc0(cx + 1, cy) - Hc0(cx - 1, cy)) / (2f * Tile), dz = (Hc0(cx, cy + 1) - Hc0(cx, cy - 1)) / (2f * Tile);
        return new Vector3(-dx, 1f, -dz).Normalized();
    }

    /// <summary>
    /// The ground: each square a fan of four triangles about its centre (its own colour), the corners shared and
    /// blended with the neighbours'; water squares sink to a bed, so the shore slopes in under the water's surface.
    /// Streets, paths and courts are left out of it and drawn by <paramref name="earth"/> and <paramref name="cobble"/>
    /// on the same corners, in the road shader (worn earth, or paving), their edges fading into the land.
    /// </summary>
    private Mesh3D GroundMesh(Mesh3D earth, Mesh3D cobble)
    {
        int n = N;
        var m = new Mesh3D();
        var col = new Color[n * n];
        var pave = new Pave[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                col[y * n + x] = GroundColor(x, y);
                pave[y * n + x] = PaveOf(x, y);
            }
        var cornerCol = new Color[(n + 1) * (n + 1)];
        var cornerPos = new Vector3[(n + 1) * (n + 1)];
        var cornerNrm = new Vector3[(n + 1) * (n + 1)];
        // Corners.
        for (int cy = 0; cy <= n; cy++)
            for (int cx = 0; cx <= n; cx++)
            {
                float r = 0, g = 0, b = 0;
                int k = 0;
                for (int dy = -1; dy <= 0; dy++)
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (!InN(x, y))
                            continue;
                        Color c = col[y * n + x];
                        r += c.R; g += c.G; b += c.B;
                        k++;
                    }
                int ci = cy * (n + 1) + cx;
                cornerPos[ci] = new Vector3(cx * Tile, CornerY(cx, cy), cy * Tile);
                cornerCol[ci] = k > 0 ? new Color(r / k, g / k, b / k) : Colors.Gray;
                cornerNrm[ci] = CornerNormal(cx, cy);
                m.V.Add(cornerPos[ci]);
                m.N.Add(cornerNrm[ci]);
                m.C.Add(cornerCol[ci]);
                m.U.Add(Vector2.Zero);
            }
        int Cn(int cx, int cy) => cy * (n + 1) + cx;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Pave p = pave[y * n + x];
                Vector3 centre = new((x + 0.5f) * Tile, CentreY(x, y), (y + 0.5f) * Tile);
                Vector3 cn = (cornerNrm[Cn(x, y)] + cornerNrm[Cn(x + 1, y)] + cornerNrm[Cn(x + 1, y + 1)] + cornerNrm[Cn(x, y + 1)]).Normalized();
                int[] corners = { Cn(x, y), Cn(x + 1, y), Cn(x + 1, y + 1), Cn(x, y + 1) };
                if (p == Pave.None)
                {
                    int c = m.V.Count;
                    m.V.Add(centre);
                    m.N.Add(cn);
                    m.C.Add(col[y * n + x]);
                    m.U.Add(Vector2.Zero);
                    for (int e = 0; e < 4; e++)
                        m.I.AddRange(new[] { c, corners[e], corners[(e + 1) % 4] });
                    continue;
                }
                // A street square: its own vertices (the road shader reads UV.x as the land's share).
                Mesh3D into = p == Pave.Cobble ? cobble : earth;
                bool trail = Scene.GroundAt3D(x, y) == G.Trail;
                int b0 = into.V.Count;
                into.V.Add(centre);
                into.N.Add(cn);
                into.C.Add(col[y * n + x]);
                into.U.Add(new Vector2(trail ? 0.3f : 0f, 0f));
                int[] cxs = { x, x + 1, x + 1, x }, cys = { y, y, y + 1, y + 1 };
                for (int e = 0; e < 4; e++)
                {
                    // The land's share at a corner: how many of the squares round it are not this street.
                    int other = 0, k = 0;
                    for (int dy = -1; dy <= 0; dy++)
                        for (int dx = -1; dx <= 0; dx++)
                        {
                            int sx = cxs[e] + dx, sy = cys[e] + dy;
                            if (!InN(sx, sy))
                                continue;
                            k++;
                            if (pave[sy * n + sx] != p)
                                other++;
                        }
                    float f = k > 0 ? other / (float)k : 0f;
                    float share = f <= 0f ? 0f : f <= 0.25f ? 0.15f : f <= 0.5f ? 0.38f : 1f;
                    if (trail)
                        share = Math.Max(share, 0.3f);
                    into.V.Add(cornerPos[corners[e]]);
                    into.N.Add(cornerNrm[corners[e]]);
                    into.C.Add(cornerCol[corners[e]]);
                    into.U.Add(new Vector2(share, 0f));
                }
                for (int e = 0; e < 4; e++)
                    into.I.AddRange(new[] { b0, b0 + 1 + e, b0 + 1 + (e + 1) % 4 });
            }

        // The land beyond the place's edge, so it does not end in the void: the edge's own height carried on out.
        float s = n * Tile, far = 70f;
        Color out_ = Scene.Wild3D ? Scene.FloorTone3D(0.4f).Darkened(0.18f) : Scene.FloorTone3D(0.5f).Darkened(0.05f);
        void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i0 = m.V.Count;
            foreach (var v in new[] { a, b, c, d })
            {
                m.V.Add(v + new Vector3(0, -0.02f, 0));
                m.N.Add(Vector3.Up);
                m.C.Add(out_);
                m.U.Add(Vector2.Zero);
            }
            // Face up whichever way round the corners came.
            if ((c - a).Cross(b - a).Y > 0)
                m.I.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            else
                m.I.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
        }
        Vector3 Cp(int cx, int cy) => new(cx * Tile, Hc0(cx, cy), cy * Tile);
        for (int k = 0; k < n; k++)
        {
            Vector3 a = Cp(k, 0), b = Cp(k + 1, 0);
            Q(a, b, b + new Vector3(0, 0, -far), a + new Vector3(0, 0, -far));
            a = Cp(k, n); b = Cp(k + 1, n);
            Q(a, b, b + new Vector3(0, 0, far), a + new Vector3(0, 0, far));
            a = Cp(0, k); b = Cp(0, k + 1);
            Q(a, b, b + new Vector3(-far, 0, 0), a + new Vector3(-far, 0, 0));
            a = Cp(n, k); b = Cp(n, k + 1);
            Q(a, b, b + new Vector3(far, 0, 0), a + new Vector3(far, 0, 0));
        }
        foreach (var (cx, cy, ox, oz) in new[] { (0, 0, -far, -far), (n, 0, far, -far), (n, n, far, far), (0, n, -far, far) })
        {
            Vector3 c = Cp(cx, cy);
            Q(c, c + new Vector3(ox, 0, 0), c + new Vector3(ox, 0, oz), c + new Vector3(0, 0, oz));
        }
        return m;
    }

    /// <summary>The water's surface at a corner: the level of the water squares round it.</summary>
    private float WaterCorner(int cx, int cy)
    {
        float s = 0f;
        int k = 0;
        for (int dy = -1; dy <= 0; dy++)
            for (int dx = -1; dx <= 0; dx++)
                if (Wet(cx + dx, cy + dy))
                {
                    s += WaterAt(cx + dx, cy + dy);
                    k++;
                }
        return k > 0 ? s / k : WaterY;
    }

    /// <summary>The water: a surface over the basins (at the land's level there), pale at the shore and deep out in the middle.</summary>
    private Mesh3D WaterMesh()
    {
        int n = N;
        var depth = new int[n * n];
        var q = new Queue<int>();
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool w = Wet(x, y);
                depth[y * n + x] = w ? int.MaxValue : 0;
                if (!w)
                    q.Enqueue(y * n + x);
            }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % n, y = i / n;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int xx = x + dx, yy = y + dy;
                if (!InN(xx, yy) || depth[yy * n + xx] <= depth[i] + 1)
                    continue;
                depth[yy * n + xx] = depth[i] + 1;
                q.Enqueue(yy * n + xx);
            }
        }
        Color shallow = Palette.Hex(0x5f9e94), deep = Palette.Hex(0x24506a);
        Color CornerCol(int cx, int cy)
        {
            float d = 0;
            int k = 0;
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                    if (InN(cx + dx, cy + dy))
                    {
                        int v = depth[(cy + dy) * n + cx + dx];
                        d += v == int.MaxValue ? 4 : v;
                        k++;
                    }
            return shallow.Lerp(deep, Math.Clamp((k > 0 ? d / k : 0) / 3.5f, 0f, 1f));
        }
        var m = new Mesh3D();
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                if (!Wet(x, y))
                    continue;
                hgt[y * n + x] = 0f;
                Vector3 p0 = new(x * Tile, WaterCorner(x, y), y * Tile), p1 = new((x + 1) * Tile, WaterCorner(x + 1, y), y * Tile),
                    p2 = new((x + 1) * Tile, WaterCorner(x + 1, y + 1), (y + 1) * Tile), p3 = new(x * Tile, WaterCorner(x, y + 1), (y + 1) * Tile);
                Color c0 = CornerCol(x, y), c1 = CornerCol(x + 1, y), c2 = CornerCol(x + 1, y + 1), c3 = CornerCol(x, y + 1);
                Vertex(m, p0, c0); Vertex(m, p1, c1); Vertex(m, p3, c3);
                Vertex(m, p1, c1); Vertex(m, p2, c2); Vertex(m, p3, c3);
                // Water at the edge runs on out over the land beyond (just above it).
                if (x == 0 || y == 0 || x == n - 1 || y == n - 1)
                {
                    Vector3 o = x == 0 ? new Vector3(-70f, 0, 0) : x == n - 1 ? new Vector3(70f, 0, 0) : y == 0 ? new Vector3(0, 0, -70f) : new Vector3(0, 0, 70f);
                    Vector3 a0 = x == 0 ? p0 : x == n - 1 ? p1 : y == 0 ? p0 : p3, a1 = x == 0 ? p3 : x == n - 1 ? p2 : y == 0 ? p1 : p2;
                    a0.Y = a1.Y = Hs0(x, y) + 0.005f;
                    Color mid = shallow.Lerp(deep, 0.5f);
                    m.QuadFacing(a0, a1, a1 + o, a0 + o, Vector3.Up, mid);
                }
            }
        return m;
    }

    private static void Vertex(Mesh3D m, Vector3 p, Color c)
    {
        m.V.Add(p);
        m.N.Add(Vector3.Up);
        m.C.Add(c);
        m.U.Add(Vector2.Zero);
    }

    // --- What grows -------------------------------------------------------------------------------

    private static (Mesh3D Mesh, float Top) FloraOf(K k)
    {
        if (floraMeshes.TryGetValue(k, out var f))
            return f;
        Mesh3D mesh = Flora3D.Build(k);
        float top = 0.01f;
        foreach (Vector3 v in mesh.V)
            top = MathF.Max(top, v.Y);
        return floraMeshes[k] = (mesh, top);
    }

    /// <summary>One of the 3D map's growing things, standing <paramref name="height"/> metres tall at a point.</summary>
    private void Grow(K k, Vector3 at, float height, float turn)
    {
        float s = height / FloraOf(k).Top;
        if (!growth.TryGetValue(k, out var list))
            growth[k] = list = new List<Transform3D>();
        list.Add(new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * s), at));
    }

    private Vector3 Centre(int x, int y, float jitter = 0f, int salt = 0)
    {
        float jx = jitter > 0 ? (J(x, y, salt + 11) - 0.5f) * 2f * jitter : 0f, jz = jitter > 0 ? (J(x, y, salt + 23) - 0.5f) * 2f * jitter : 0f;
        var p = new Vector3((x + 0.5f) * Tile + jx, 0f, (y + 0.5f) * Tile + jz);
        // On the ground there (a water square's things stand at its level, over the bed).
        p.Y = jitter > 0 && hilly && !Wet(x, y) ? GroundH(p) : Hs0(x, y);
        return p;
    }

    /// <summary>The tree of the land at a square, as the 2D scene picks its trees (pine on heights and snow, blossom in gardens...).</summary>
    private K TreeKind(int x, int y)
    {
        uint h = Scene.Hash3D(x + 311, y + 97);
        bool b = (h >> 3 & 1) == 0;
        switch (Scene.LandOf3D)
        {
            case L.Snow:
                return b ? K.SnowSpruce : K.SnowSpruceB;
            case L.Peaks when (h & 1) == 0:
                return b ? K.Pine : K.PineB;
            case L.Dunes:
                return b ? K.Tamarisk : K.Saxaul;
            case L.Ash:
                return b ? K.DeadTree : K.DeadTreeB;
            case L.Marsh:
                return b ? K.Willow : K.MarshTree;
            case L.Jungle:
                return b ? K.Banyan : K.BroadleafDark;
            case L.Caverns:
                return b ? K.SpiritTree : K.BroadleafDark;
            case L.Coast:
                return b ? K.UmbrellaPine : K.Broadleaf;
            case L.Mist:
                return b ? K.Cypress : K.BroadleafB;
        }
        if (Scene.Garden3D && Scene.LandOf3D is L.Meadow or L.Mist or L.Lakes or L.Isles && h % 5 == 0)
            return b ? K.Blossom : K.Plum;
        return ((h >> 5) % 4) switch { 0 => K.Broadleaf, 1 => K.BroadleafB, 2 => K.Camphor, _ => K.Maple };
    }

    // --- What stands on each square ------------------------------------------------------------------

    private void Square(Mesh3D m, int x, int y)
    {
        int i = y * N + x;
        G g = Scene.GroundAt3D(x, y);
        O o = Scene.ThingAt3D(x, y);
        float j = J(x, y, 5);
        float turn = J(x, y, 7) * Mathf.Tau;
        Vector3 c = Centre(x, y);

        if (g == G.Frame)
        {
            Frame(m, x, y, c, j, turn);
            return;
        }
        if (g == G.Bridge)
            BridgeAt(m, x, y, c);
        if (g == G.Stairs)
            Stairs(m, x, y, c);

        switch (o)
        {
            case O.TallGrass:
            {
                K kind = Scene.LandOf3D is L.Dunes or L.Ash ? K.GrassDry : K.Grass;
                for (int k = 0; k < 3; k++)
                    Grow(kind, Centre(x, y, 0.6f, k), 0.65f + 0.25f * J(x, y, 30 + k), turn + k * 2.1f);
                break;
            }
            case O.Flower:
                for (int k = 0; k < 2; k++)
                    Grow(((Hs(x, y, k) >> 4) % 3) switch { 0 => K.Flowers, 1 => K.FlowersGold, _ => K.FlowersWhite }, Centre(x, y, 0.55f, k), 0.35f, turn + k);
                break;
            case O.Tree:
                Grow(TreeKind(x, y), Centre(x, y, 0.25f), 5f + 2f * j, turn);
                break;
            case O.Bush:
                Grow(Scene.Garden3D && (Hs(x, y) & 3) == 0 ? K.Azalea : (Hs(x, y) & 1) == 0 ? K.Bush : K.BushB, Centre(x, y, 0.2f), 1.0f + 0.4f * j, turn);
                hgt[i] = 1f;
                break;
            case O.Rock:
                Grow(((Hs(x, y) >> 2) % 3) switch { 0 => K.Rock, 1 => K.RockB, _ => K.RockC }, Centre(x, y, 0.2f), 0.65f + 0.5f * j, turn);
                hgt[i] = 0.8f;
                break;
            case O.Reeds:
                for (int k = 0; k < 2; k++)
                    Grow(K.Reeds, Centre(x, y, 0.5f, k), 1.3f + 0.3f * J(x, y, 40 + k), turn + k * 2f);
                break;
            case O.Bamboo:
                for (int k = 0; k < 3; k++)
                    Grow(k % 2 == 0 ? K.Bamboo : K.BambooB, Centre(x, y, 0.55f, k), 4.5f + 1.5f * J(x, y, 50 + k), turn + k * 2f);
                break;
            case O.Crystal:
                Grow(K.Crystal, Centre(x, y, 0.3f), 1.0f + 0.6f * j, turn);
                hgt[i] = 1.2f;
                break;
            case O.Crop:
                Crops(m, x, y, c);
                break;
            case O.Stall:
                Stall(m, x, y, c);
                hgt[i] = 2.1f;
                break;
            case O.Cliff when TerraceSq(x, y):
                hgt[i] = TerraceWall(m, x, y, c, j);
                break;
            case O.Cliff:
            case O.Cave:
                hgt[i] = Cliff(m, x, y, c, j, o == O.Cave);
                break;
            case O.Stone:
                m.Prism(c, 1.2f, 1.0f, 0.12f, 8, Palette.Hex(0x6a5a7a));
                m.Prism(c + new Vector3(0, 0.12f, 0), 0.5f, 0.28f, 2.6f, 5, Palette.Hex(0x5f5868), twist: 0.4f);
                m.Box(c + new Vector3(0, 0.6f, 0.36f), new Vector3(0.06f, 1.6f, 0.06f), Palette.Hex(0xc8a8ff), 0.15f, glow: 1f);
                hgt[i] = 2.7f;
                break;
            case O.Lantern:
                Kit3D.LanternPost(m, c);
                break;
            case O.Well:
                m.Prism(c, 0.72f, 0.7f, 0.75f, 10, Palette.Hex(0x8a8478), cap: false);
                m.Prism(c + new Vector3(0, 0.6f, 0), 0.6f, 0.6f, 0.1f, 10, Palette.Hex(0x1e3040));
                foreach (float sx in new[] { -0.62f, 0.62f })
                    m.Prism(c + new Vector3(sx, 0, 0), 0.06f, 0.06f, 1.9f, 4, Palette.Hex(0x4a3222));
                m.Box(c + new Vector3(0, 1.75f, 0), new Vector3(1.3f, 0.08f, 0.08f), Palette.Hex(0x4a3222));
                Kit3D.Roof(m, c + new Vector3(0, 1.85f, 0), 0, 1.4f, 0.9f, 0.45f, 0.15f, Kit3D.RoofKind.Gable, 0.1f, Palette.Hex(0x6a4a30));
                hgt[i] = 1.4f;
                break;
            case O.Log:
                m.Box(c + new Vector3(0, 0, 0.1f), new Vector3(1.7f, 0.42f, 0.42f), Palette.Hex(0x6a4a30), turn * 0.2f, Palette.Hex(0x7a5a38));
                m.Blob(c + new Vector3(-0.3f, 0.45f, 0.1f), new Vector3(0.18f, 0.06f, 0.14f), Palette.Hex(0x5a7a3a), x * 7 + y);
                hgt[i] = 0.45f;
                break;
            case O.Ruin:
            {
                bool broken = Scene.Type3D == LocationType.Ruins;
                Color st = Palette.Hex(0xa8a294).Lerp(Palette.Hex(0x948e80), j);
                float tall = broken ? 1.2f + 1.0f * j : 2.4f;
                m.Prism(c, 0.36f, 0.33f, tall, 8, st, twist: turn);
                if (!broken)
                    m.Box(c + new Vector3(0, tall, 0), new Vector3(0.9f, 0.25f, 0.9f), st.Darkened(0.15f));
                else
                    m.Blob(c + new Vector3(0.55f, 0.1f, 0.3f), new Vector3(0.25f, 0.18f, 0.22f), st.Darkened(0.1f), x + y * 3, 0.3f);
                hgt[i] = tall;
                break;
            }
            case O.Rampart:
            {
                Color wall = Palette.Hex(0xe4dccb).Lerp(Palette.Hex(0xd8cfbc), j * 0.5f);
                m.Box(c, new Vector3(Tile, 2.6f, Tile), wall);
                m.Box(c + new Vector3(0, 2.6f, 0), new Vector3(Tile + 0.24f, 0.32f, Tile + 0.24f), Palette.Hex(0x3a3a40));
                m.Box(c, new Vector3(Tile + 0.04f, 0.35f, Tile + 0.04f), Palette.Hex(0x8a8478));
                hgt[i] = 2.9f;
                break;
            }
            case O.Arch:
            {
                bool wallsX = IsWallish(x - 1, y) || IsWallish(x + 1, y);
                Gateway(m, c, wallsX ? 0f : Mathf.Pi / 2, 3.4f, Scene.Type3D == LocationType.ClanEstate ? Palette.Hex(0x3a3a40) : Palette.Hex(0x2f5a4a));
                break;
            }
            case O.Crate:
                m.Box(c + new Vector3(-0.35f, 0, -0.1f), new Vector3(0.8f, 0.8f, 0.8f), Palette.Hex(0x9a6a3a), turn * 0.1f);
                m.Box(c + new Vector3(0.45f, 0, 0.25f), new Vector3(0.6f, 0.95f, 0.6f), Palette.Hex(0x7a5232), -turn * 0.1f);
                m.Box(c + new Vector3(-0.3f, 0.8f, -0.1f), new Vector3(0.55f, 0.5f, 0.55f), Palette.Hex(0x8a5e34), turn * 0.3f);
                hgt[i] = 1.0f;
                break;
            case O.Paling:
            {
                Color wood = Palette.Hex(0x7a5a38);
                m.Prism(c, 0.07f, 0.06f, 1.2f, 4, wood);
                if (Scene.ThingAt3D(x + 1, y) == O.Paling)
                    foreach (float ry in new[] { 0.45f, 0.9f })
                        m.Box(c + new Vector3(Tile / 2, ry, 0), new Vector3(Tile, 0.07f, 0.05f), wood);
                if (Scene.ThingAt3D(x, y + 1) == O.Paling)
                    foreach (float ry in new[] { 0.45f, 0.9f })
                        m.Box(c + new Vector3(0, ry, Tile / 2), new Vector3(0.05f, 0.07f, Tile), wood);
                hgt[i] = 1.1f;
                break;
            }
        }
    }

    private bool IsWallish(int x, int y) => InN(x, y) && (Scene.ThingAt3D(x, y) is O.Rampart or O.Wall || Scene.GroundAt3D(x, y) == G.Frame);

    /// <summary>The frame round the place: the town's wall (or a palisade round a mortal town), the wild's forest edge.</summary>
    private void Frame(Mesh3D m, int x, int y, Vector3 c, float j, float turn)
    {
        int i = y * N + x;
        if (Scene.Wild3D)
        {
            if (Scene.WetBeside3D(x, y))
                return; // the water runs on out of the place
            uint h = Hs(x, y);
            if (Scene.LandOf3D is L.Dunes or L.Ash && (h & 1) == 0)
            {
                Grow((h >> 3 & 1) == 0 ? K.Rock : K.RockB, Centre(x, y, 0.3f), 1.6f + 1.0f * j, turn);
                hgt[i] = 1.8f;
            }
            else
            {
                Grow(TreeKind(x, y), Centre(x, y, 0.35f), 7f + 2.5f * j, turn);
                hgt[i] = 2f;
            }
            return;
        }
        if (Scene.Type3D == LocationType.MortalTown)
        {
            // A palisade of sharpened stakes.
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = c + new Vector3(-Tile / 3 + k * Tile / 3, 0, 0);
                float t = 2.6f + 0.4f * J(x, y, 60 + k);
                m.Prism(p, 0.2f, 0.18f, t, 5, Palette.Hex(0x7a5a38).Lerp(Palette.Hex(0x6a4a2c), k % 2), twist: k);
                m.Cone(p + new Vector3(0, t, 0), 0.18f, 0.45f, 5, Palette.Hex(0x6a4a2c), twist: k);
            }
            m.Box(c + new Vector3(0, 1.9f, 0.25f), new Vector3(Tile + 0.05f, 0.14f, 0.1f), Palette.Hex(0x4a3222));
            hgt[i] = 3f;
            return;
        }
        // A stone wall with a dark coping, crenels on every other square.
        m.Box(c, new Vector3(Tile, 3.8f, Tile), Palette.Hex(0x8a7a62).Lerp(Palette.Hex(0x7e6f58), j * 0.6f));
        m.Box(c + new Vector3(0, 3.8f, 0), new Vector3(Tile + 0.2f, 0.3f, Tile + 0.2f), Palette.Hex(0x3e4a5a));
        if ((x + y) % 2 == 0)
            m.Box(c + new Vector3(0, 4.1f, 0), new Vector3(0.9f, 0.55f, 0.9f), Palette.Hex(0x8a7a62));
        hgt[i] = 4.2f;
    }

    private void BridgeAt(Mesh3D m, int x, int y, Vector3 c)
    {
        // Planks across the way it runs, rails along its sides.
        bool acrossX = Walkish(x - 1, y) || Walkish(x + 1, y) || Scene.GroundAt3D(x - 1, y) == G.Bridge || Scene.GroundAt3D(x + 1, y) == G.Bridge;
        float rot = acrossX ? 0f : Mathf.Pi / 2;
        Color plank = Palette.Hex(0x8a6038), dark = Palette.Hex(0x5a3a22);
        m.Box(c + new Vector3(0, BridgeDeck - 0.14f, 0), new Vector3(Tile + 0.02f, 0.14f, Tile * 0.92f), plank, rot, plank.Lightened(0.04f));
        for (int k = 0; k < 4; k++)
        {
            float along = -Tile / 2 + (k + 0.5f) * Tile / 4;
            m.Box(c + new Vector3(along, BridgeDeck - 0.02f, 0).Rotated(Vector3.Up, rot), new Vector3(0.04f, 0.03f, Tile * 0.9f), dark, rot);
        }
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 s = new Vector3(0, BridgeDeck, side * Tile * 0.44f).Rotated(Vector3.Up, rot);
            m.Box(c + s + new Vector3(0, 0.8f, 0), new Vector3(Tile + 0.02f, 0.08f, 0.08f), Palette.Hex(0x2a1e16), rot);
            m.Prism(c + s + new Vector3(-Tile / 2, 0, 0).Rotated(Vector3.Up, rot), 0.06f, 0.06f, 0.85f, 4, Palette.Hex(0x2a1e16));
        }
        // Posts down into the water.
        m.Prism(c + new Vector3(0, Bed, 0), 0.1f, 0.1f, BridgeDeck - Bed, 4, dark);
    }

    private bool Walkish(int x, int y) => InN(x, y) && !Wet(x, y) && Scene.GroundAt3D(x, y) != G.Frame;

    private void Crops(Mesh3D m, int x, int y, Vector3 c)
    {
        Color stalk = Palette.Hex(0x8f9a4c), head = Palette.Hex(0xc8b050);
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = c + new Vector3(-0.6f + 0.4f * k, 0, -0.45f + 0.9f * (k % 2));
            float t = 0.8f + 0.2f * J(x, y, 70 + k);
            m.Prism(p, 0.05f, 0.03f, t, 4, stalk, sway: 0.5f, cap: false);
            m.Blob(p + new Vector3(0, t, 0), new Vector3(0.07f, 0.14f, 0.07f), head, x * 13 + y * 7 + k, 0.2f, sway: 0.6f);
            m.Prism(p + new Vector3(0, 0, 0.45f * (k % 2 == 0 ? 1 : -1)), 0.05f, 0.03f, t * 0.9f, 4, stalk.Darkened(0.08f), sway: 0.5f, cap: false);
        }
    }

    private void Stall(Mesh3D m, int x, int y, Vector3 c)
    {
        Color[] cloth = { Palette.Hex(0xa8322c), Palette.Hex(0x2f6a8a), Palette.Hex(0xc8962c) };
        Color aw = cloth[(x + y) % 3];
        m.Box(c + new Vector3(0, 0, 0.1f), new Vector3(1.7f, 0.9f, 0.9f), Palette.Hex(0x6a4a30), 0, Palette.Hex(0x7a5a3a));
        for (int k = 0; k < 4; k++)
            m.Blob(c + new Vector3(-0.6f + 0.4f * k, 0.98f, 0.1f), new Vector3(0.13f, 0.09f, 0.13f), k % 2 == 0 ? Palette.Hex(0x9ac060) : Palette.Hex(0xe8c040), x * 5 + k);
        foreach (var (px, pz) in new[] { (-0.85f, -0.4f), (0.85f, -0.4f), (-0.85f, 0.6f), (0.85f, 0.6f) })
            m.Prism(c + new Vector3(px, 0, pz), 0.04f, 0.04f, pz < 0 ? 2.25f : 1.95f, 4, Palette.Hex(0x4a3222));
        Vector3 a = c + new Vector3(-1.0f, 2.3f, -0.5f), b = c + new Vector3(1.0f, 2.3f, -0.5f), d = c + new Vector3(1.0f, 1.9f, 0.85f), e = c + new Vector3(-1.0f, 1.9f, 0.85f);
        m.QuadFacing(a, b, d, e, Vector3.Up + Vector3.Back * 0.3f, aw, sway: 0.1f);
        m.QuadFacing(a, b, d, e, Vector3.Down, aw.Darkened(0.25f), sway: 0.1f);
    }

    /// <summary>A face of rock: the squares of a cliff band, each a little different in height; a cave's dark mouth on its open face.</summary>
    private float Cliff(Mesh3D m, int x, int y, Vector3 c, float j, bool cave)
    {
        Color tone = Scene.CliffTone3D;
        float h = 3.0f + 1.4f * j;
        if (hilly)
        {
            // Down to the lowest ground beside it, so no rock floats over a slope.
            float lo = MathF.Min(MathF.Min(Hs0(x - 1, y), Hs0(x + 1, y)), MathF.Min(Hs0(x, y - 1), Hs0(x, y + 1)));
            if (lo < c.Y)
            {
                h += c.Y - lo;
                c.Y = lo;
            }
            c.Y -= 0.2f;
            h += 0.2f;
        }
        m.Box(c, new Vector3(Tile + 0.02f, h, Tile + 0.02f), tone.Lerp(tone.Darkened(0.12f), J(x, y, 9) * 0.6f), J(x, y, 4) * 0.08f, tone.Lightened(0.15f));
        if (J(x, y, 12) > 0.5f)
            m.Blob(c + new Vector3(0, h, 0), new Vector3(0.8f, 0.35f, 0.8f), tone.Lightened(0.08f), x * 17 + y, 0.3f, flatBottom: -0.3f);
        if (cave)
        {
            // The mouth on the side you come at it from (the open side), dark and arched.
            bool south = !IsCliffish(x, y + 1);
            Vector3 n = south ? Vector3.Back : !IsCliffish(x, y - 1) ? Vector3.Forward : !IsCliffish(x + 1, y) ? Vector3.Right : Vector3.Left;
            Vector3 f = c + n * (Tile / 2 + 0.03f), side = n.Cross(Vector3.Up) * 0.65f;
            Color dark = Palette.Hex(0x120d0a);
            m.QuadFacing(f - side, f + side, f + side * 0.7f + new Vector3(0, 1.5f, 0), f - side * 0.7f + new Vector3(0, 1.5f, 0), n, dark);
            m.TriFacing(f - side * 0.7f + new Vector3(0, 1.5f, 0), f + side * 0.7f + new Vector3(0, 1.5f, 0), f + new Vector3(0, 1.95f, 0), n, dark);
        }
        return c.Y + h - Hs0(x, y);
    }

    /// <summary>
    /// A square of a terrace wall: dressed rock from the ground below (south) up to the court's level, with a low
    /// coping over it, so from the court you look out over it and from below it stands as the court's retaining wall.
    /// </summary>
    private float TerraceWall(Mesh3D m, int x, int y, Vector3 c, float j)
    {
        Color tone = Scene.CliffTone3D;
        float top = Hs0(x, y), below = MathF.Min(Hs0(x, y + 1), top) - 0.25f;
        var at = new Vector3(c.X, below, c.Z);
        m.Box(at, new Vector3(Tile + 0.02f, top + 0.3f - below, Tile * 0.9f), tone.Lerp(tone.Darkened(0.1f), j * 0.6f), 0f, tone.Lightened(0.12f));
        // Courses in the face, and a coping along the top.
        for (float yy = below + 0.65f; yy < top; yy += 0.6f)
            m.Box(new Vector3(c.X, yy, c.Z + Tile * 0.45f + 0.01f), new Vector3(Tile + 0.02f, 0.05f, 0.03f), tone.Darkened(0.22f));
        m.Box(new Vector3(c.X, top + 0.3f, c.Z), new Vector3(Tile + 0.06f, 0.16f, Tile * 0.9f + 0.1f), Kit3D.Stone);
        return 0.46f;
    }

    /// <summary>
    /// A flight of steps over a stair square, climbing north from the ground at its foot to the ground at its head:
    /// solid treads, each a box down into the slope (the rock of a terrace wall flanks a flight through it).
    /// </summary>
    private void Stairs(Mesh3D m, int x, int y, Vector3 c)
    {
        float r = StairRise(x, y) / 2f;
        float h0 = hilly ? Hs0(x, y) - r : 0f, h1 = hilly ? Hs0(x, y) + r : 0.12f;
        int k = Math.Max(3, (int)MathF.Round((h1 - h0) / 0.17f));
        float depth = Tile / k, south = (y + 1) * Tile, floor = h0 - 0.35f;
        Color a = Palette.Hex(0xb4ac98), b = Palette.Hex(0xa49c88);
        for (int i = 0; i < k; i++)
        {
            float top = h0 + (h1 - h0) * (i + 1) / k;
            if (!hilly)
                top = 0.04f; // flat ground: only the edges of the treads show
            var at = new Vector3(c.X, floor, south - (i + 0.5f) * depth);
            m.Box(at, new Vector3(Tile, top - floor, depth + 0.01f), i % 2 == 0 ? a : b, 0f, (i % 2 == 0 ? a : b).Lightened(0.05f));
        }
    }

    private bool IsCliffish(int x, int y) => InN(x, y) && Scene.ThingAt3D(x, y) is O.Cliff or O.Cave;

    /// <summary>A gateway over a way: two red posts, a beam with a dark board and a little tiled roof (<paramref name="rot"/> 0: the posts east and west).</summary>
    private static void Gateway(Mesh3D m, Vector3 c, float rot, float height, Color roof)
    {
        Color red = Palette.Hex(0x9a2a22);
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector3 p = c + new Vector3(sx * (Tile / 2 + 0.05f), 0, 0).Rotated(Vector3.Up, rot);
            m.Box(p, new Vector3(0.45f, 0.3f, 0.45f), Kit3D.Stone, rot);
            m.Prism(p, 0.17f, 0.15f, height, 8, red);
        }
        m.Box(c + new Vector3(0, height - 0.55f, 0), new Vector3(Tile + 1.0f, 0.3f, 0.35f), red.Darkened(0.2f), rot);
        m.Box(c + new Vector3(0, height - 1.0f, 0), new Vector3(0.8f, 0.42f, 0.42f), Palette.Hex(0x2a1a10), rot);
        m.Box(c + new Vector3(0, height - 0.98f, 0), new Vector3(0.86f, 0.36f, 0.4f), Palette.Gold, rot);
        Kit3D.Roof(m, c + new Vector3(0, height - 0.2f, 0), rot, Tile + 0.9f, 0.7f, 0.65f, 0.35f, Kit3D.RoofKind.HipGable, 0.3f, roof);
    }

    // --- Buildings --------------------------------------------------------------------------------

    private void Building(Mesh3D m, Rect2I r, H kind, Color roof, Vector2I door)
    {
        float x0 = r.Position.X * Tile, z0 = r.Position.Y * Tile, fw = r.Size.X * Tile, fd = r.Size.Y * Tile;
        Vector3 c = new(x0 + fw / 2, 0, z0 + fd / 2);
        if (hilly)
        {
            // On the highest ground under it, a stone footing down to the lowest (the door's step included).
            float hi = float.MinValue, lo = float.MaxValue;
            for (int y = r.Position.Y; y <= r.End.Y && y < N; y++)
                for (int x = r.Position.X; x < r.End.X; x++)
                    if (InN(x, y) && (y < r.End.Y || x == door.X))
                    {
                        hi = MathF.Max(hi, Hs0(x, y));
                        lo = MathF.Min(lo, Hs0(x, y));
                    }
            if (hi > float.MinValue)
            {
                c.Y = hi;
                if (hi - lo > 0.05f)
                    m.Box(new Vector3(c.X, lo - 0.3f, c.Z), new Vector3(fw - 0.3f, hi - lo + 0.3f, fd - 0.3f), Kit3D.Stone);
            }
        }
        float doorX = (door.X + 0.5f) * Tile;
        float top;
        switch (kind)
        {
            case H.Pagoda:
            {
                float baseR = Math.Min(fw, fd) * 0.28f;
                Kit3D.Pagoda(m, c, 3, baseR, roof, Palette.Hex(0xd8cbb0));
                Vector3 d = new(Math.Clamp(doorX, c.X - baseR * 0.5f, c.X + baseR * 0.5f), c.Y + 0.9f, c.Z + baseR * 0.93f);
                m.Box(d, new Vector3(1.0f, 2.0f, 0.3f), Palette.Hex(0x5a2a1a));
                m.Box(new Vector3(d.X, c.Y, c.Z + baseR + 1.5f), new Vector3(1.4f, 0.45f, 0.9f), Kit3D.Stone);
                top = 14f;
                break;
            }
            case H.Abode:
                top = r.Size.Y <= 2 ? Den(m, c, fw, fd, doorX) : Abode(m, r, c, fw, fd, roof, doorX);
                break;
            default:
            {
                float wallH = kind switch { H.Hall => 4.0f, H.Shop => 3.1f, _ => 2.9f };
                Kit3D.RoofKind rk = kind switch { H.Hall => Kit3D.RoofKind.Hip, H.Shop => Kit3D.RoofKind.HipGable, _ => Kit3D.RoofKind.Gable };
                top = House(m, c, fw - 1.0f, fd - 1.0f, wallH, rk, roof, doorX, kind is H.Hall or H.Shop);
                break;
            }
        }
        for (int y = r.Position.Y; y < r.End.Y; y++)
            for (int x = r.Position.X; x < r.End.X; x++)
                if (InN(x, y))
                    hgt[y * N + x] = top;
    }

    /// <summary>
    /// A house of the place at life size: a low stone plinth, plaster walls on a timber frame with red corner posts,
    /// windows (warm at night), a door 2.2 m high on its front (+z) with a step, a signboard over a shop's or a hall's
    /// door, and the roof. <paramref name="w"/>×<paramref name="d"/> are the walls' size. Returns the roof's top.
    /// </summary>
    private static float House(Mesh3D m, Vector3 c, float w, float d, float wallH, Kit3D.RoofKind kind, Color roof, float doorX, bool sign)
    {
        const float plinth = 0.3f;
        m.Box(c, new Vector3(w + 0.8f, plinth, d + 0.8f), Kit3D.Stone);
        Vector3 b = c + new Vector3(0, plinth, 0);
        m.Box(b, new Vector3(w, wallH, d), Kit3D.Plaster);
        m.Box(b, new Vector3(w + 0.06f, 0.3f, d + 0.06f), Kit3D.Timber);
        m.Box(b + new Vector3(0, wallH - 0.4f, 0), new Vector3(w + 0.1f, 0.4f, d + 0.1f), Kit3D.Timber);
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            m.Prism(b + new Vector3(sx * w / 2, 0, sz * d / 2), 0.2f, 0.18f, wallH, 6, Kit3D.Lacquer, cap: false);
        float front = c.Z + d / 2;
        float dx = Math.Clamp(doorX, c.X - w / 2 + 0.8f, c.X + w / 2 - 0.8f);
        // Windows: front and back, clear of the door; one on each end of a deep house.
        for (float x = c.X - w / 2 + 1.2f; x <= c.X + w / 2 - 1.1f; x += 2.2f)
        {
            if (MathF.Abs(x - dx) > 1.3f)
                m.Box(new Vector3(x, b.Y + wallH * 0.36f, front + 0.03f), new Vector3(0.9f, wallH * 0.3f, 0.1f), Kit3D.Window, glow: 1f);
            m.Box(new Vector3(x, b.Y + wallH * 0.36f, c.Z - d / 2 - 0.03f), new Vector3(0.9f, wallH * 0.3f, 0.1f), Kit3D.Window, glow: 1f);
        }
        if (d >= 3.5f)
            foreach (float sx in new[] { -1f, 1f })
                m.Box(new Vector3(c.X + sx * (w / 2 + 0.03f), b.Y + wallH * 0.36f, c.Z), new Vector3(0.1f, wallH * 0.3f, 0.9f), Kit3D.Window, glow: 1f);
        // The door, its frame and the step up to it.
        m.Box(new Vector3(dx, b.Y, front + 0.04f), new Vector3(1.1f, 2.2f, 0.12f), Palette.Hex(0x5a2a1a));
        m.Box(new Vector3(dx, b.Y + 2.2f, front + 0.06f), new Vector3(1.45f, 0.16f, 0.18f), Kit3D.Timber);
        foreach (float sx in new[] { -0.62f, 0.62f })
            m.Box(new Vector3(dx + sx, b.Y, front + 0.06f), new Vector3(0.14f, 2.2f, 0.16f), Kit3D.Timber);
        m.Box(new Vector3(dx, c.Y, front + 0.75f), new Vector3(1.4f, 0.16f, 0.6f), Kit3D.Stone);
        if (sign)
        {
            m.Box(new Vector3(dx, b.Y + 2.45f, front + 0.08f), new Vector3(1.6f, 0.5f, 0.06f), Palette.Gold);
            m.Box(new Vector3(dx, b.Y + 2.49f, front + 0.11f), new Vector3(1.48f, 0.42f, 0.06f), Palette.Hex(0x2a1a10));
            Kit3D.LanternPost(m, new Vector3(dx + 1.1f, c.Y, front + 0.5f));
        }
        float roofH = Math.Clamp(w * 0.3f, 1.5f, 4.5f);
        Kit3D.Roof(m, b + new Vector3(0, wallH, 0), 0, w, d, roofH, 0.6f, kind, Math.Clamp(w * 0.06f, 0.2f, 0.9f), roof);
        return plinth + wallH + roofH;
    }

    /// <summary>Your abode: a walled, paved court with a gate and the house at its back, a plum tree and an incense burner in it.</summary>
    private float Abode(Mesh3D m, Rect2I r, Vector3 c, float fw, float fd, Color roof, float doorX)
    {
        float x0 = c.X - fw / 2, z0 = c.Z - fd / 2;
        float back = Math.Max(1.6f, r.Size.Y * 0.42f) * Tile;
        Color plaster = Palette.Hex(0xe4dccb), coping = Palette.Hex(0x3a3a40);
        m.Box(new Vector3(c.X, c.Y, z0 + back + (fd - back) / 2), new Vector3(fw - 0.3f, 0.06f, fd - back), Palette.Hex(0xb4ac98));
        float top = House(m, new Vector3(c.X, c.Y, z0 + back / 2 + 0.1f), fw - 1.4f, back - 1.0f, 3.2f, Kit3D.RoofKind.HipGable, roof, c.X, false);
        // The court's walls, the gate in the front one.
        const float wallH = 1.9f, thick = 0.3f;
        foreach (float sx in new[] { x0 + thick / 2, x0 + fw - thick / 2 })
        {
            m.Box(new Vector3(sx, c.Y, z0 + fd / 2 + back / 4), new Vector3(thick, wallH, fd - back / 2), plaster);
            m.Box(new Vector3(sx, c.Y + wallH, z0 + fd / 2 + back / 4), new Vector3(thick + 0.16f, 0.18f, fd - back / 2 + 0.1f), coping);
        }
        float gx = Math.Clamp(doorX, x0 + 1.2f, x0 + fw - 1.2f), fz = z0 + fd - thick / 2;
        foreach (var (a, b) in new[] { (x0, gx - 0.75f), (gx + 0.75f, x0 + fw) })
        {
            if (b - a < 0.1f)
                continue;
            m.Box(new Vector3((a + b) / 2, c.Y, fz), new Vector3(b - a, wallH, thick), plaster);
            m.Box(new Vector3((a + b) / 2, c.Y + wallH, fz), new Vector3(b - a + 0.1f, 0.18f, thick + 0.16f), coping);
        }
        foreach (float sx in new[] { -0.75f, 0.75f })
            m.Prism(new Vector3(gx + sx, c.Y, fz), 0.13f, 0.12f, 2.6f, 6, Palette.Hex(0x9a2a22));
        m.Box(new Vector3(gx, c.Y + 2.35f, fz + 0.02f), new Vector3(0.9f, 0.32f, 0.08f), Palette.Hex(0x2a1a10));
        Kit3D.Roof(m, new Vector3(gx, c.Y + 2.6f, fz), 0, 1.9f, 0.7f, 0.55f, 0.3f, Kit3D.RoofKind.HipGable, 0.25f, roof);
        // In the court.
        if (r.Size.X >= 5)
            Grow(K.Blossom, new Vector3(x0 + 1.4f, c.Y, z0 + back + 1.0f), 3.6f, 0.7f);
        m.Prism(new Vector3(c.X, c.Y, z0 + back + (fd - back) * 0.45f), 0.25f, 0.2f, 0.55f, 6, Palette.Hex(0x8a6a30), glow: 0.3f);
        return top;
    }

    /// <summary>A den: a hump of rock and earth with a dark mouth at its gate.</summary>
    private float Den(Mesh3D m, Vector3 c, float fw, float fd, float doorX)
    {
        Color rock = Scene.CliffTone3D;
        m.Blob(c + new Vector3(0, 0, -0.2f), new Vector3(fw * 0.55f, 2.4f, fd * 0.62f), rock, (int)(c.X * 7 + c.Z), 0.22f, flatBottom: 0f);
        m.Blob(c + new Vector3(fw * 0.25f, 1.6f, -0.4f), new Vector3(fw * 0.25f, 1.0f, fd * 0.3f), rock.Lightened(0.06f), (int)(c.X + c.Z * 3), 0.25f, flatBottom: -0.4f);
        float dx = Math.Clamp(doorX, c.X - fw / 2 + 0.7f, c.X + fw / 2 - 0.7f);
        m.Box(new Vector3(dx, c.Y, c.Z + fd / 2 - 0.55f), new Vector3(1.2f, 1.6f, 0.9f), Palette.Hex(0x120d0a));
        Grow(K.Bones, new Vector3(dx + 0.9f, c.Y, c.Z + fd / 2 + 0.3f), 0.35f, 1.3f);
        return 2.6f;
    }

    // --- Round about --------------------------------------------------------------------------------

    /// <summary>The land past the edge: rows of the land's trees (fewer round a town), so the place sits in its country.</summary>
    private void Outskirts()
    {
        float s = N * Tile;
        var rnd = new Random(N * 977 + (int)Scene.Type3D * 31 + (int)Scene.LandOf3D);
        float spacing = Scene.Wild3D ? 3.2f : 6.5f;
        int rows = Scene.Wild3D ? 5 : 3;
        for (int row = 0; row < rows; row++)
        {
            float off = 2.5f + row * spacing * 0.9f;
            for (float a = -off; a < s + off; a += spacing)
                for (int side = 0; side < 4; side++)
                {
                    if (rnd.NextDouble() < (Scene.Wild3D ? 0.1 : 0.35))
                        continue;
                    float jit = (float)(rnd.NextDouble() - 0.5) * spacing * 0.8f, jit2 = (float)(rnd.NextDouble() - 0.5) * spacing * 0.6f;
                    Vector3 p = side switch
                    {
                        0 => new(a + jit, 0, -off + jit2),
                        1 => new(a + jit, 0, s + off + jit2),
                        2 => new(-off + jit2, 0, a + jit),
                        _ => new(s + off + jit2, 0, a + jit),
                    };
                    // Keep the way out and the water's run open.
                    int nx = Math.Clamp((int)(p.X / Tile), 0, N - 1), ny = Math.Clamp((int)(p.Z / Tile), 0, N - 1);
                    if (Wet(nx, ny) || NearExit(p, 7f))
                        continue;
                    p.Y = GroundH(p) - 0.02f;
                    int hx = (int)(p.X * 3), hy = (int)(p.Z * 3);
                    Grow(TreeKind(hx, hy), p, 7f + 3f * (float)rnd.NextDouble(), (float)rnd.NextDouble() * Mathf.Tau);
                }
        }
    }

    private bool NearExit(Vector3 p, float r)
    {
        foreach (Vector2I e in Scene.Exits3D)
            if (new Vector2(p.X - (e.X + 0.5f) * Tile, p.Z - (e.Y + 0.5f) * Tile).Length() < r)
                return true;
        return false;
    }

    /// <summary>The way out: a gold arrow over each exit, pointing out (it bobs); a gate over it in a walled place.</summary>
    private Mesh3D ExitsMesh()
    {
        var m = new Mesh3D();
        int n = N;
        foreach (Vector2I e in Scene.Exits3D)
        {
            Vector3 c = Centre(e.X, e.Y);
            Vector3 d = e.X == 0 ? Vector3.Left : e.X == n - 1 ? Vector3.Right : e.Y == 0 ? Vector3.Forward : Vector3.Back;
            Vector3 side = d.Cross(Vector3.Up) * 0.45f;
            Vector3 tip = c + d * 0.75f, tail = c - d * 0.15f;
            m.TriFacing(tip, tail + side, tail - side, Vector3.Up, Palette.Gold, glow: 1f);
            m.TriFacing(tip, tail + side, tail - side, Vector3.Down, Palette.Gold.Darkened(0.3f), glow: 0.6f);
            m.QuadFacing(tail + side * 0.4f, tail - side * 0.4f, tail - side * 0.4f - d * 0.5f, tail + side * 0.4f - d * 0.5f, Vector3.Up, Palette.Gold, glow: 1f);
        }
        // Gates are part of the built mesh, not of the bobbing arrows.
        return m;
    }

    // --- What the land holds (rebuilt when it changes) -------------------------------------------------

    private void RebuildLand(World world)
    {
        landMesh?.QueueFree();
        landMesh = null;
        var m = new Mesh3D();
        foreach (var (at, kind, grade, picked) in Scene.Nodes3D(world))
        {
            Vector3 c = Centre(at.X, at.Y);
            hgt[at.Y * N + at.X] = 0.8f;
            float turn = J(at.X, at.Y, 3) * Mathf.Tau;
            Color glint = grade switch { <= 1 => Palette.Hex(0xe8f0d8), 2 => Palette.Hex(0x9ae0c0), 3 => Palette.Hex(0x7ad0ff), _ => Palette.Hex(0xd8a8ff) };
            switch (kind)
            {
                case MaterialKind.Ore:
                case MaterialKind.Jade:
                {
                    var (rock, top) = FloraOf(K.RockC);
                    m.Append(rock, new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * (0.9f / top)), c));
                    if (!picked)
                        Kit3D.Shard(m, c + new Vector3(0.25f, 0.2f, 0.25f), 0.7f, kind == MaterialKind.Jade ? Palette.Hex(0x5ac08a) : Palette.Hex(0xb8c4d0), new Random(at.X * 31 + at.Y));
                    break;
                }
                case MaterialKind.Wood:
                {
                    var (stump, top) = FloraOf(K.Stump);
                    m.Append(stump, new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * (0.7f / top)), c));
                    break;
                }
                default:
                {
                    var (herb, top) = FloraOf(grade >= 3 ? K.SpiritHerb : K.Lingzhi);
                    m.Append(herb, new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * ((picked ? 0.3f : 0.6f) / top)), c));
                    break;
                }
            }
            if (!picked)
                m.Prism(c + new Vector3(0, 1.1f, 0), 0.06f, 0.0f, 0.18f, 4, glint, glow: 1f);
        }
        foreach (var (at, found, shimmer) in Scene.Hidden3D(world))
        {
            Vector3 c = Centre(at.X, at.Y);
            if (shimmer)
            {
                m.Prism(c, 0.35f, 0.05f, 1.6f, 6, Palette.Hex(0xc8a8ff), glow: 1f, cap: false);
                continue;
            }
            switch (found)
            {
                case HiddenPoint.Spring:
                    m.Prism(c, 0.7f, 0.7f, 0.06f, 10, Palette.Hex(0x6ad0e0), glow: 0.8f);
                    m.Prism(c, 0.85f, 0.8f, 0.15f, 10, Kit3D.Stone, cap: false);
                    break;
                case HiddenPoint.Cave:
                    m.Blob(c + new Vector3(0, 0, -0.3f), new Vector3(0.9f, 0.9f, 0.7f), Scene.CliffTone3D, at.X * 3 + at.Y, 0.2f, flatBottom: 0f);
                    m.Box(c + new Vector3(0, 0, 0.35f), new Vector3(0.7f, 0.75f, 0.2f), Palette.Hex(0x120d0a));
                    break;
                default:
                    m.Box(c, new Vector3(0.7f, 0.45f, 0.5f), Palette.Hex(0x6a4a2a), 0.4f);
                    m.Box(c + new Vector3(0, 0.45f, 0), new Vector3(0.74f, 0.08f, 0.54f), Palette.Gold, 0.4f);
                    break;
            }
        }
        if (m.Triangles == 0)
            return;
        landMesh = new MeshInstance3D { Mesh = m.ToMesh(), MaterialOverride = lit, Name = "LandHolds" };
        town.AddChild(landMesh);
    }
}
