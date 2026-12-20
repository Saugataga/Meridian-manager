using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>Mortal towns and walled cities: gates where the roads come in, streets to a plaza, buildings along them.</summary>
internal static partial class Kit3D
{
    private static readonly Color GreyBrick = Palette.Hex(0x9a968e);

    /// <summary>Small things of daily life where there is room: a handcart, jars, a woodpile, a haystack, a bench.</summary>
    private static void Props(Site s, Plan plan, float rMin, float rMax, int count)
    {
        Mesh3D m = s.M;
        for (int tries = 0, n = 0; tries < count * 4 && n < count; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(rMin, rMax);
            if (!plan.TryCircle(q, 1.3f))
                continue;
            n++;
            float rot = s.F() * Tau;
            Vector3 at = s.At(q);
            switch (s.R.Next(5))
            {
                case 0:
                    m.Box(L(at, rot, 0, 0.55f, 0), new Vector3(1.2f, 0.35f, 1.8f), WoodLight, rot);
                    foreach (float sx in new[] { -1f, 1f })
                        Log(m, L(at, rot, sx * 0.62f, 0.45f, 0.2f), L(at, rot, sx * 0.72f, 0.45f, 0.2f), 0.45f, 8, Timber);
                    foreach (float sx in new[] { -0.4f, 0.4f })
                        Log(m, L(at, rot, sx, 0.7f, -0.9f), L(at, rot, sx * 1.1f, 0.2f, -2.3f), 0.05f, 4, WoodGrey);
                    break;
                case 1:
                    for (int k = 0; k < 3; k++)
                        m.Prism(L(at, rot, k * 0.7f - 0.7f, 0, (k % 2) * 0.5f), 0.32f, 0.24f, 0.75f, 6, Palette.Hex(0x5a4436).Lightened(k * 0.05f));
                    break;
                case 2:
                    for (int k = 0; k < 3; k++)
                        m.Box(L(at, rot, 0, k * 0.35f, 0), new Vector3(1.6f - k * 0.3f, 0.35f, 0.8f), WoodLight.Darkened(0.05f * k), rot + k * 0.08f);
                    break;
                case 3:
                    m.Prism(at, 0.9f, 0.9f, 0.8f, 7, Hay.Darkened(0.05f), cap: false);
                    m.Cone(at + new Vector3(0, 0.8f, 0), 0.95f, 1.3f, 7, Hay);
                    break;
                default:
                    m.Box(at, new Vector3(1.8f, 0.45f, 0.45f), WoodGrey, rot);
                    break;
            }
        }
    }

    private static readonly Color TownLane = Palette.Hex(0x9a8466), CityPave = Palette.Hex(0x8e887c);

    /// <summary>The streets' bearings with lanes added so no wedge of the town is wider than about 110 degrees.</summary>
    private static List<float> Lanes(List<float> gates, float maxGap)
    {
        var lanes = new List<float>();
        var a = gates.Select(Wrap).OrderBy(x => x).ToList();
        for (int i = 0; i < a.Count; i++)
        {
            float lo = a[i], hi = i + 1 < a.Count ? a[i + 1] : a[0] + Tau;
            float gap = hi - lo;
            int k = (int)MathF.Ceiling(gap / maxGap) - 1;
            for (int j = 1; j <= k; j++)
                lanes.Add(Wrap(lo + gap * j / (k + 1)));
        }
        return lanes;
    }

    /// <summary>The wedges between streets, widest first: (middle bearing, width).</summary>
    private static List<(float Mid, float Width)> Wedges(IEnumerable<float> streets)
    {
        var a = streets.Select(Wrap).OrderBy(x => x).ToList();
        var res = new List<(float, float)>();
        for (int i = 0; i < a.Count; i++)
        {
            float lo = a[i], hi = i + 1 < a.Count ? a[i + 1] : a[0] + Tau;
            res.Add((Wrap((lo + hi) / 2), hi - lo));
        }
        return res.OrderByDescending(w => w.Item2).ToList();
    }

    /// <summary>
    /// Buildings in a row along a street from <paramref name="origin"/> along <paramref name="u"/>, between
    /// <paramref name="t0"/> and <paramref name="t1"/> metres, fronts to the street, set <paramref name="back"/> metres
    /// behind a street kept <paramref name="half"/> metres clear each side. <paramref name="sides"/>: 0 both, 1 or -1 one.
    /// </summary>
    private static void Frontage(Site s, Plan plan, Vector2 origin, Vector2 u, float t0, float t1, float half, float back, int sides,
        Func<float, (float W, float D)> size, Action<Vector2, float, float, float, float> build, float gapChance = 0.2f)
    {
        Vector2 n = new(u.Y, -u.X);
        foreach (float side in new[] { -1f, 1f })
        {
            if (sides != 0 && side != sides)
                continue;
            float t = t0 + s.F(0, 1.5f);
            while (t < t1)
            {
                var (w, d) = size(t);
                Vector2 c = origin + u * (t + w / 2) + n * (side * (half * W + 1.2f + back + d / 2));
                float rot = Face(-n * side);
                if (plan.TryTake(c, rot, w, d, 0.15f))
                {
                    build(c, rot, w, d, t);
                    t += w + (s.Chance(gapChance) ? s.F(1.8f, 3.2f) : 0.35f);
                }
                else
                    t += 1.5f;
            }
        }
    }

    private static void Frontage(Site s, Plan plan, float bearing, float r0, float r1, float half, Func<float, (float W, float D)> size, Action<Vector2, float, float, float, float> build, float gapChance = 0.2f)
        => Frontage(s, plan, Vector2.Zero, Dir(bearing), r0, r1, half, 0f, 0, size, build, gapChance);

    /// <summary>Front to the nearest street if it is within <paramref name="reach"/> metres, else to <paramref name="fallback"/>.</summary>
    private static float FaceStreet(Plan plan, Vector2 q, float reach, float fallback)
        => plan.NearestStreet(q, out Vector2 toward, out _) < reach ? Face(toward) : fallback;

    /// <summary>Tries a building at every point of a grid over the place, row by row, so the blocks fill up tight.</summary>
    private static void Infill(Site s, Plan plan, float extent, float frame, float step, Func<Vector2, float> facing, Action<Vector2, float> tryBuild)
    {
        for (float z = -extent; z <= extent; z += step)
            for (float x = -extent; x <= extent; x += step)
            {
                Vector2 q = Rot2(new Vector2(x + s.F(-0.6f, 0.6f), z + s.F(-0.6f, 0.6f)), frame);
                if (!plan.Inside(q) || !plan.FreeCircle(q, 1.5f))
                    continue;
                tryBuild(q, facing(q));
            }
    }

    /// <summary>A field outside the walls: rows of crop laid over the land.</summary>
    private static void Field(Site s, Vector2 c, float rot, float w, float d)
    {
        Mesh3D m = s.M;
        Color a = s.Pick(Palette.Hex(0x8cb45a), Palette.Hex(0xa8b85a), Palette.Hex(0xc8b45a), Palette.Hex(0x7aa04e));
        Color b = a.Darkened(0.1f);
        int rows = Math.Max(4, (int)(d / 1.6f));
        int cols = 3;
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                float z0 = -d / 2 + i * d / rows, z1 = z0 + d / rows * 0.82f, x0 = -w / 2 + j * w / cols, x1 = x0 + w / cols;
                Vector2 p0 = c + Rot2(new(x0, z0), rot), p1 = c + Rot2(new(x1, z0), rot), p2 = c + Rot2(new(x1, z1), rot), p3 = c + Rot2(new(x0, z1), rot);
                m.QuadFacing(s.OnGround(p0, 0.18f), s.OnGround(p1, 0.18f), s.OnGround(p2, 0.18f), s.OnGround(p3, 0.18f), Vector3.Up, i % 2 == 0 ? a : b, 0.15f);
            }
        // A raised bund along one side.
        Vector2 e0 = c + Rot2(new(-w / 2, d / 2 + 0.4f), rot), e1 = c + Rot2(new(w / 2, d / 2 + 0.4f), rot);
        m.QuadFacing(s.OnGround(e0 + Rot2(new(0, 0.35f), rot), 0.25f), s.OnGround(e1 + Rot2(new(0, 0.35f), rot), 0.25f), s.OnGround(e1 - Rot2(new(0, 0.35f), rot), 0.25f), s.OnGround(e0 - Rot2(new(0, 0.35f), rot), 0.25f), Vector3.Up, Palette.Hex(0x8a8a5a));
    }

    private static bool InsideConvex(List<Vector2> poly, Vector2 q, float margin)
    {
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], e = poly[(i + 1) % poly.Count] - a;
            var n = new Vector2(e.Y, -e.X).Normalized();
            if (n.Dot(a + e / 2) < 0)
                n = -n;
            if ((q - a).Dot(n) > -margin)
                return false;
        }
        return true;
    }

    // --- The mortal town ------------------------------------------------------------------------------

    private static void Town(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        const float R = 44f, rw = 40.5f;
        bool paveOwn = roads.Count == 0;
        var gates = MergeGates(roads, s.F(-0.3f, 0.3f));
        var lanes = Lanes(gates, 1.95f);
        var wedges = Wedges(gates.Concat(lanes));
        float south = WidestGap(gates, out _) + Pi;
        float plazaR = MathF.Max(s.F(11f, 13f), s.Plaza);
        // How prosperous: more tile, whitewash and two-storey shops; poorer: thatch and mud walls.
        float wealth = s.F(0.2f, 0.9f);
        var plan = new Plan { Inside = q => q.Length() < rw - 3.2f };
        plan.Circle(Vector2.Zero, plazaR);

        // The wall and its gates.
        int wallRoll = s.R.Next(10);
        WallKind wk = s.Style switch
        {
            0 => wallRoll < 7 ? WallKind.Plaster : WallKind.Earth,
            1 => wallRoll < 8 ? WallKind.Earth : WallKind.Palisade,
            _ => wallRoll < 6 ? WallKind.Palisade : WallKind.Earth,
        };
        if (s.Style == 2)
            wealth *= 0.7f;
        Color wallCol = wk switch { WallKind.Palisade => WoodGrey, WallKind.Plaster => Whitewash.Darkened(0.04f), _ => Mud };
        float wallH = wk == WallKind.Palisade ? 3.4f : 3.6f, thick = wk == WallKind.Palisade ? 0.6f : 1.6f;
        var poly = CirclePoly(rw, 40, 0.035f, s.R, s.F() * Tau);
        var wg = GatesOn(poly, gates);
        PolyWall(s, poly, wg, wk == WallKind.Palisade ? 4.0f : 3.6f, wk, wallH, thick, wallCol, TileDark);
        Color gateTile = s.Pick(TileDark, Slate, TileWarm);
        foreach (WallGate g in wg)
            Gatehouse(s, g, wallH, thick, wk == WallKind.Plaster ? Whitewash : Mud.Darkened(0.04f), gateTile, 1, 6.4f, wk == WallKind.Palisade);
        // A watchtower or two on a palisade.
        if (wk == WallKind.Palisade)
            foreach (var (mid, _) in wedges.Take(2))
            {
                Vector2 q = Dir(mid) * (rw - 1.8f);
                float rot = Face(-q);
                foreach (var (px, pz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    m.Box(s.At(q + Rot2(new(px * 1.2f, pz * 1.2f), rot), -0.4f), new Vector3(0.24f, 7.0f, 0.24f), Timber, rot);
                m.Box(s.At(q, 5.2f), new Vector3(3.2f, 0.25f, 3.2f), WoodLight, rot);
                m.Box(s.At(q + Rot2(new(0, -1.5f), rot), 5.45f), new Vector3(3.2f, 1.0f, 0.12f), WoodGrey, rot);
                Roof(m, s.At(q, 7.0f), rot, 3.0f, 3.0f, 1.4f, 0.5f, RoofKind.Pyramid, 0.1f, Thatch, null, 2, 2);
            }

        // Streets: from each gate to the plaza; lanes (no gate) between them. The roads draw the streets' paving.
        foreach (float b in gates)
        {
            plan.Street(Dir(b) * (R + 4), Dir(b) * 2f, 3.0f);
            if (paveOwn)
                Strip(s, Dir(b) * R, Dir(b) * (plazaR - 1), 5f, 0.05f, TownLane);
        }
        foreach (float b in lanes)
        {
            plan.Street(Dir(b) * (rw - 2), Dir(b) * 2f, 1.7f, false);
            Strip(s, Dir(b) * (rw - 3.5f), Dir(b) * (plazaR - 0.5f), 3.0f, 0.04f, TownLane);
        }
        if (paveOwn)
            Disc(m, s.At(Vector2.Zero, 0.05f), CirclePoly(plazaR, 16, 0, s.R), TownLane);

        // The temple in the widest wedge, fronting the plaza; the drum tower in the next.
        float tb = wedges[0].Mid;
        Color templeTile = s.Pick(TempleGreen, TileDark, Palette.Hex(0x6a4a3a));
        for (float tw = 13f; tw >= 9.5f; tw -= 1.75f)
        {
            float td = tw + 2f;
            Vector2 c = Dir(tb) * (plazaR + 1.0f + td / 2);
            if (plan.TryTake(c, Face(-Dir(tb)), tw, td, 0.3f))
            {
                Temple(s, c, Face(-Dir(tb)), tw, td, templeTile, wealth > 0.55f);
                break;
            }
        }
        if (wedges.Count > 1)
        {
            float db = wedges[1].Mid;
            Vector2 c = Dir(db) * (plazaR + 4.5f);
            if (plan.TryTake(c, Face(-Dir(db)), 6.6f, 6.6f, 0.3f))
                DrumTower(m, s.At(c), Face(-Dir(db)), gateTile, s.Chance(0.4));
        }
        // The plaza: a well, an old tree with a seat round it, stalls round the edge under awnings.
        float wb = tb + wedges[0].Width * 0.3f;
        Vector2 wellAt = Dir(wb) * (plazaR - 1.4f);
        if (plan.NearestStreet(wellAt, out _, out _) > 1.8f)
            Well(m, s.At(wellAt), Face(-wellAt));
        float treeB = wedges.Count > 2 ? wedges[2].Mid : tb + Pi;
        Vector2 oldTree = Dir(treeB) * (plazaR - 2.2f);
        if (plan.NearestStreet(oldTree, out _, out _) > 2.2f)
        {
            m.Prism(s.At(oldTree), 1.9f, 1.9f, 0.45f, 8, Stone);
            Tree(s, oldTree, s.Pick(Flora3D.K.Camphor, Flora3D.K.Ginkgo, Flora3D.K.Broadleaf), s.F(0.85f, 1.05f), 0.4f);
        }
        Color[] awnings = { Cloth, Palette.Hex(0xc8a868), Indigo.Lightened(0.15f), Vermilion.Lightened(0.1f), Palette.Hex(0x9aa88a), Palette.Hex(0xe0d4b8) };
        for (float a = 0; a < Tau; a += 3.4f / (plazaR - 1.6f))
        {
            Vector2 q = Dir(a) * (plazaR - 1.6f);
            if (plan.NearestStreet(q, out _, out _) < 1.8f || MathF.Abs(Wrap(a - tb)) < 0.45f || q.DistanceTo(oldTree) < 3.4f || s.Chance(0.2))
                continue;
            Stall(m, s.At(q), Face(-q), s.Pick(awnings), s.R);
        }

        // Shops along the streets near the plaza, houses further out; houses along the lanes.
        foreach (float b in gates)
            Frontage(s, plan, b, plazaR + 0.5f, rw - 5f, 3.0f,
                t => t < 26 ? (s.F(5.2f, 7.4f), s.F(7f, 9f)) : (s.F(5f, 7f), s.F(4.6f, 5.6f)),
                (c, rot, w, d, t) =>
                {
                    if (t < 26)
                        ShopHouse(m, s.At(c), rot, w, d, s.Chance(0.15 + wealth * 0.4), s.Pick(TileDark, Slate, TileDark), s.R);
                    else
                        TownHouse(s, c, rot, w, d, wealth, t / rw);
                });
        // A second row behind the shops, reached by alleys, facing the same street.
        foreach (float b in gates)
            Frontage(s, plan, Vector2.Zero, Dir(b), plazaR + 3f, rw - 8f, 3.0f, 10.5f, 0, _ => (s.F(5f, 7f), s.F(4.6f, 5.6f)),
                (c, rot, w, d, t) => TownHouse(s, c, rot, w, d, wealth, t / rw), 0.4f);
        foreach (float b in lanes)
            Frontage(s, plan, b, plazaR + 1f, rw - 5f, 1.7f, _ => (s.F(5f, 7f), s.F(4.6f, 5.6f)), (c, rot, w, d, t) => TownHouse(s, c, rot, w, d, wealth, t / rw), 0.35f);

        // Near the wall: a threshing floor, vegetable plots, a granary.
        for (int tries = 0; tries < 30; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * (rw - 3.4f - 4.6f);
            if (plan.TryCircle(q, 4.8f))
            {
                Threshing(s, q, 4.4f);
                break;
            }
        }
        int plots = 2 + s.R.Next(3), granaries = 1 + s.R.Next(2);
        for (int tries = 0; tries < 60 && (plots > 0 || granaries > 0); tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(rw - 12f, rw - 7f);
            if (plots > 0)
            {
                float w = s.F(6.5f, 9f), d = s.F(5f, 7f), rot = Face(-q);
                if (plan.TryTake(q, rot, w, d, 0.5f))
                {
                    Plot(s, q, rot, w, d);
                    plots--;
                    continue;
                }
            }
            if (granaries > 0 && plan.TryCircle(q, 3.2f))
            {
                Granary(m, s.At(q), Face(-q), s.R);
                granaries--;
            }
        }

        // The blocks behind, filled row by row: courtyard houses near the middle, cottages and sheds further out.
        Infill(s, plan, rw, south, 2.6f, q => FaceStreet(plan, q, 11f, south), (q, rot) =>
        {
            float r = q.Length();
            bool inner = r < 25f;
            double roll = s.R.NextDouble();
            if ((inner && roll < 0.55) || (!inner && roll < 0.12 + wealth * 0.12))
            {
                float w = s.F(12f, 15f), d = s.F(13f, 16f);
                if (plan.TryTake(q, rot, w, d, 0.5f))
                {
                    Courtyard(s, q, rot, w, d, s.Pick(TileDark, Slate, TileWarm), wealth > 0.6f && inner);
                    return;
                }
            }
            if (!inner && roll > 0.82)
            {
                float w = s.F(3.5f, 5f), d = s.F(3f, 4f);
                if (plan.TryTake(q, rot, w, d, 0.5f))
                {
                    Shed(m, s.At(q), rot, w, d, s.R);
                    return;
                }
            }
            for (int k = 0; k < 2; k++)
            {
                float w = s.F(5f, 7.5f) - k * 1.4f, d = s.F(4.4f, 5.8f) - k * 0.7f;
                if (plan.TryTake(q, rot, w, d, 0.55f))
                {
                    TownHouse(s, q, rot, w, d, wealth, r / rw);
                    return;
                }
            }
        });
        Props(s, plan, plazaR + 2f, rw - 4f, 14);
        var kinds = new[] { Flora3D.K.Broadleaf, Flora3D.K.BroadleafB, Flora3D.K.Willow, Flora3D.K.Ginkgo, Flora3D.K.Blossom, Flora3D.K.Plum, Flora3D.K.Camphor };
        for (int tries = 0, n = 0; tries < 90 && n < 22; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(plazaR + 3f, rw - 3.5f);
            if (plan.NearestStreet(q, out _, out _) > 2.2f && plan.TryCircle(q, 1.4f))
            {
                Tree(s, q, s.Pick(kinds), s.F(0.5f, 0.85f), 0);
                n++;
            }
        }
        // Lanterns down the streets.
        foreach (float b in gates)
        {
            Vector2 u = Dir(b), nn = new(u.Y, -u.X);
            int k = 0;
            for (float t = plazaR + 2f; t < rw - 4f; t += 7.5f, k++)
                LanternPost(m, s.At(u * t + nn * ((k % 2 == 0 ? 1 : -1) * 3.0f * W)));
        }
        // Fields outside the walls, away from the roads.
        for (int tries = 0, n = 0; tries < 24 && n < 6; tries++)
        {
            float a = s.F() * Tau;
            if (NearestGate(gates, a) < 0.45f)
                continue;
            float r = s.F(51f, 64f);
            Vector2 q = Dir(a) * r;
            float g = s.G(q);
            if (MathF.Abs(s.G(q + Dir(a) * 6) - g) > 2.5f || MathF.Abs(s.G(q - Dir(a + Pi / 2) * 6) - g) > 2.5f)
                continue;
            Field(s, q, Face(-q) + s.F(-0.2f, 0.2f), s.F(10f, 16f), s.F(8f, 12f));
            n++;
        }
    }

    /// <summary>A cottage: thatch and mud for the poor and the outskirts, tile and whitewash for the better-off.</summary>
    private static void TownHouse(Site s, Vector2 c, float rot, float w, float d, float wealth, float outer)
    {
        bool thatch = s.R.NextDouble() < 0.25 + outer * 0.45 - wealth * 0.35 + (s.Style == 2 ? 0.15 : s.Style == 0 ? -0.1 : 0);
        Color wall = thatch ? s.Pick(Mud, MudDark, Mud) : s.Style switch
        {
            0 => s.Pick(Whitewash, Whitewash, Whitewash, WoodLight),
            1 => s.Pick(GreyBrick, GreyBrick, Whitewash, Mud),
            _ => s.Pick(Mud, WoodLight, Mud, Whitewash),
        };
        Color tile = thatch ? s.Pick(Thatch, ThatchOld, Thatch.Lightened(0.06f)) : s.Pick(TileDark, Slate, TileWarm, TileDark);
        House(s.M, s.At(c), rot, w, d, thatch ? 2.4f : s.F(2.6f, 3.0f), wall, tile, thatch, s.R, s.F(-0.6f, 0.6f));
        // A woodpile, a jar, a bench: something by the door.
        if (s.Chance(0.4))
            s.M.Box(L(s.At(c), rot, w / 2 + 0.5f, 0, 0), new Vector3(0.7f, 0.9f, d * 0.6f), WoodLight.Darkened(0.1f), rot);
    }

    // --- The walled city ------------------------------------------------------------------------------

    private static void City(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        const float hs = 54f, ch = 18f, thick = 4.4f, wallH = 7.2f;
        float plazaR = MathF.Max(14f, s.Plaza);
        bool paveOwn = roads.Count == 0;
        var real = MergeGates(roads, s.F(-0.2f, 0.2f));
        // Turn the walls so the roads' gates fall as near the middles of the sides as they can, none at the back
        // (where the palace stands): a real cross of avenues where the roads allow one.
        float fr = real[0], best = float.MaxValue;
        foreach (float g in real)
            for (int k = 0; k < 4; k++)
            {
                float cand = Wrap(g + k * Pi / 2), cost = k == 0 ? 0f : 0.05f;
                foreach (float h in real)
                {
                    float dd = Tau;
                    for (int j = 0; j < 4; j++)
                        dd = MathF.Min(dd, MathF.Abs(Wrap(h - cand - j * Pi / 2)));
                    cost += dd;
                    if (MathF.Abs(Wrap(h - cand - Pi)) < 0.7f)
                        cost += 3f;
                }
                if (cost < best)
                {
                    best = cost;
                    fr = cand;
                }
            }
        // The cross: a gate in the middle of the front and of both flanks unless a road's gate is already near.
        var allGates = new List<(float B, bool Real)>(real.Select(b => (b, true)));
        foreach (float off in new[] { 0f, Pi / 2, -Pi / 2 })
        {
            float b = Wrap(fr + off);
            if (NearestGate(real, b) > 0.55f)
                allGates.Add((b, false));
        }
        bool cultivators = s.P.CultivatorCity;
        Color tileMain = cultivators ? Palette.Hex(0x3f8a7a) : s.Chance(0.5) ? GlazeYellow : TileDark;
        Color wallStone = Palette.Hex(0x8e8a82);

        var poly = RectPoly(hs, hs, -hs, fr, ch);
        var plan = new Plan { Inside = q => InsideConvex(poly, q, thick / 2 + 3.2f) };
        plan.Circle(Vector2.Zero, plazaR);
        var wg = GatesOn(poly, allGates.Select(g => g.B));

        // Moat and bridges.
        if (s.Chance(0.65))
        {
            var inner = RectPoly(hs + 3.4f, hs + 3.4f, -hs - 3.4f, fr, ch + 1.4f);
            var outer = RectPoly(hs + 7.6f, hs + 7.6f, -hs - 7.6f, fr, ch + 3.1f);
            for (int i = 0; i < inner.Count; i++)
            {
                int j = (i + 1) % inner.Count;
                m.QuadFacing(s.At(inner[i], 0.07f), s.At(inner[j], 0.07f), s.At(outer[j], 0.07f), s.At(outer[i], 0.07f), Vector3.Up, Water.Darkened(0.1f), 0.05f);
                foreach (var ring in new[] { inner, outer })
                {
                    Vector2 a = ring[i], b = ring[j];
                    m.Box(s.At((a + b) / 2, -0.3f), new Vector3(a.DistanceTo(b) + 0.4f, 0.65f, 0.6f), Stone.Darkened(0.1f), -MathF.Atan2(b.Y - a.Y, b.X - a.X));
                }
            }
            foreach (WallGate g in wg)
            {
                Vector2 d = Dir(g.Bearing);
                Vector2 mid = d * (g.P.Length() + 5.5f);
                float rot = Face(d);
                m.Box(s.At(mid, -0.2f), new Vector3(7.4f * W, 0.55f, 6.4f), Stone.Lightened(0.04f), rot);
                foreach (float sx in new[] { -1f, 1f })
                    m.Box(s.At(mid + Rot2(new(sx * 3.5f * W, 0), rot), 0.35f), new Vector3(0.35f, 0.75f, 6.4f), Stone.Lightened(0.1f), rot);
            }
        }

        // The wall, its gate towers, corner towers and bastions.
        PolyWall(s, poly, wg, 3.9f, WallKind.Stone, wallH, thick, wallStone, TileDark);
        foreach (WallGate g in wg)
            Gatehouse(s, g, wallH, thick, wallStone.Darkened(0.04f), tileMain == GlazeYellow ? TileDark : tileMain, 2, 6.6f);
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float len = a.DistanceTo(b);
            var nrm = new Vector2(b.Y - a.Y, -(b.X - a.X)).Normalized();
            if (nrm.Dot((a + b) / 2) < 0)
                nrm = -nrm;
            float rot = Face(nrm);
            if (len < 30f)
            {
                // A corner tower on each cut corner.
                Vector2 c = (a + b) / 2;
                if (wg.Any(g => g.P.DistanceTo(c) < 13f))
                    continue;
                m.Box(s.At(c, -0.6f), new Vector3(10f, wallH + 1.6f, 10f), wallStone.Darkened(0.03f), rot);
                Hall(m, s.At(c, wallH + 1.0f), rot, 7f, 7f, 2.6f, RoofKind.Hip, tileMain == GlazeYellow ? TileDark : tileMain, 0f, wall: Lacquer.Darkened(0.1f), seg: 4);
                continue;
            }
            foreach (float t in new[] { 0.22f, 0.78f })
            {
                Vector2 q = a.Lerp(b, t);
                if (wg.Any(g => g.P.DistanceTo(q) < 9f))
                    continue;
                m.Box(s.At(q + nrm * (thick / 2 + 1.6f), -0.6f), new Vector3(5.5f, wallH + 0.6f, 3.2f), wallStone.Darkened(0.02f), rot);
                for (int k = -1; k <= 1; k++)
                    m.Box(s.At(q + nrm * (thick / 2 + 3.0f) + Rot2(new(k * 1.8f, 0), rot), wallH), new Vector3(1.0f, 0.9f, 0.5f), wallStone.Darkened(0.05f), rot);
            }
        }

        // Avenues to the plaza (the roads pave the ones they arrive on; this paves the rest).
        foreach (var (b, isReal) in allGates)
        {
            plan.Street(Dir(b) * 78f, Dir(b) * 2f, 3.4f);
            if (!isReal || paveOwn)
                Strip(s, Dir(b) * (wg.First(g => g.Bearing == b).P.Length() + (isReal ? 20f : 2.5f)), Dir(b) * (plazaR - 1f), 6f, 0.05f, CityPave);
        }
        if (paveOwn || real.Count == 0)
            Disc(m, s.At(Vector2.Zero, 0.05f), CirclePoly(plazaR, 16, 0, s.R), CityPave);

        // The palace (or the governor's yamen) behind the plaza, on its raised terraces.
        Palace(s, plan, fr, tileMain, cultivators);

        // The bell tower on the plaza's edge, in the widest wedge between avenues that still has room.
        foreach (var (mid, _) in Wedges(allGates.Select(g => g.B)))
        {
            Vector2 bt = Dir(mid) * (plazaR + 6.5f);
            if (plan.TryTake(bt, Face(-bt), 9f, 9f, 0.4f))
            {
                DrumTower(m, s.At(bt), Face(-bt), tileMain == GlazeYellow ? TileDark : tileMain, true, 1.3f);
                break;
            }
        }

        // A temple with its pagoda, and a market square, each in the first quarter that has room.
        var quarters = new List<Vector2> { new(-31, -30), new(31, -30), new(-31, 28), new(31, 28), new(-30, 0), new(30, 0) };
        int tq = -1;
        for (int i = 0; i < quarters.Count && tq < 0; i++)
        {
            Vector2 c = Rot2(quarters[i], fr);
            if (plan.TryTake(c, fr, 18f, 22f, 0.6f))
            {
                tq = i;
                Temple(s, c, fr, 18f, 22f, cultivators ? tileMain : TempleGreen, false);
                Vector2 pc = c + Rot2(new(quarters[i].X > 0 ? 13.5f : -13.5f, -5f), fr);
                if (plan.TryCircle(pc, 5.4f))
                    Pagoda(m, s.At(pc), 7, 3.0f, cultivators ? tileMain : TileDark, Whitewash);
            }
        }
        for (int i = quarters.Count - 1; i >= 0; i--)
        {
            if (i == tq)
                continue;
            Vector2 c = Rot2(quarters[i], fr);
            if (!plan.TryTake(c, fr, 22f, 20f, 0.5f))
                continue;
            Disc(m, s.At(c, 0.05f), new[] { new Vector2(-11, -10), new Vector2(11, -10), new Vector2(11, 10), new Vector2(-11, 10) }.Select(q => Rot2(q, fr)).ToList(), CityPave.Lightened(0.04f));
            Color[] awn = { Cloth, Palette.Hex(0xc8a868), Indigo.Lightened(0.15f), Vermilion.Lightened(0.1f), Palette.Hex(0x9aa88a) };
            for (int gx = -1; gx <= 1; gx++)
                for (int gz = -1; gz <= 1; gz += 2)
                    for (int k = 0; k < 2; k++)
                    {
                        if (gx == 0 && s.Chance(0.3))
                            continue;
                        Vector2 q = c + Rot2(new(gx * 7f + (k == 0 ? -1.5f : 1.5f), gz * 5.5f), fr);
                        Stall(m, s.At(q), fr + (gz > 0 ? Pi : 0), s.Pick(awn), s.R);
                    }
            m.Box(s.At(c), new Vector3(1.6f, 0.4f, 1.6f), Stone, fr);
            Banner(m, s.At(c, 0.4f), Vermilion);
            break;
        }

        // Hutongs: east-west lanes behind the avenues' shops, courtyard houses along their north sides facing south.
        float cw = 11.2f, cd = 10.2f;
        Vector2 east = Rot2(new Vector2(1, 0), fr);
        var hutongs = new (float Z, int Side)[] { (-15.5f, 1), (-41.1f, -1), (15.5f, -1), (41.1f, 1) };
        foreach (var (lz, _) in hutongs)
            {
                Vector2 o = Rot2(new Vector2(-hs, lz), fr);
                plan.Street(o, o + east * hs * 2, 1.6f, false);
                Strip(s, o + east * 6f, o + east * (hs * 2 - 6f), 3.0f, 0.035f, CityPave.Darkened(0.04f));
            }
        // Shops of one and two storeys line every avenue.
        foreach (var (b, _) in allGates)
            Frontage(s, plan, b, plazaR + 0.5f, 60f, 3.4f, _ => (s.F(5.5f, 8f), s.F(8f, 10f)),
                (c, rot, w, d, t) => ShopHouse(m, s.At(c), rot, w, d, s.Chance(0.55), s.Pick(TileDark, Slate, TileDark, TileWarm), s.R), 0.12f);

        foreach (var (lz, side) in hutongs)
            {
                Frontage(s, plan, Rot2(new Vector2(-hs, lz), fr), east, 4f, hs * 2 - 4f, 1.6f, 0f, side, _ => (cw, cd),
                    (c, rot, w, d, t) => CityCompound(s, c, rot, w - 0.3f, d - 0.3f, s.Pick(TileDark, Slate, TileWarm, TileDark)), 0.15f);
            }
        // Leftover ground: small compounds and plain houses, facing the nearest street or lane.
        Infill(s, plan, hs, fr, 2.5f, q => FaceStreet(plan, q, 9f, fr), (q, rot) =>
        {
            if (s.Chance(0.6) && plan.TryTake(q, rot, 9f, 8.5f, 0.4f))
            {
                CityCompound(s, q, rot, 9f, 8.5f, s.Pick(TileDark, Slate, TileWarm));
                return;
            }
            float w = s.F(6f, 9f), d = s.F(4.5f, 6f);
            if (plan.TryTake(q, rot, w, d, 0.5f))
                House(m, s.At(q), rot, w, d, s.F(2.8f, 3.4f), Whitewash, s.Pick(TileDark, Slate, TileWarm), false, s.R, s.F(-0.5f, 0.5f));
        });
        Props(s, plan, plazaR + 2f, 48f, 12);
        for (int tries = 0, n = 0; tries < 80 && n < 18; tries++)
        {
            Vector2 q = Rot2(new Vector2(s.F(-hs, hs), s.F(-hs, hs)), fr);
            if (plan.TryCircle(q, 1.5f))
            {
                Tree(s, q, s.Pick(Flora3D.K.Willow, Flora3D.K.Broadleaf, Flora3D.K.Ginkgo, Flora3D.K.Blossom, Flora3D.K.Camphor), s.F(0.55f, 0.85f), 0);
                n++;
            }
        }
        foreach (var (b, _) in allGates)
        {
            Vector2 u = Dir(b), nn = new(u.Y, -u.X);
            for (float t = plazaR + 3f; t < 48f; t += 9f)
                foreach (float sd in new[] { -1f, 1f })
                    LanternPost(m, s.At(u * t + nn * (sd * 3.3f * W)));
        }
    }

    /// <summary>A city courtyard house: compact, a wall round it, a hall and one wing.</summary>
    private static void CityCompound(Site s, Vector2 c, float rot, float w, float d, Color tile)
    {
        Mesh3D m = s.M;
        Vector3 at = s.At(c);
        var corners = new[] { new Vector2(-w / 2, -d / 2), new Vector2(w / 2, -d / 2), new Vector2(w / 2, d / 2), new Vector2(-w / 2, d / 2) };
        float gx = (s.Chance(0.5) ? 1 : -1) * (w / 2 - 1.8f);
        var poly = corners.Select(q => Rot2(q, rot) + c).ToList();
        PolyWall(s, poly, new List<WallGate> { new(Rot2(new Vector2(gx, d / 2), rot) + c, rot, 0) }, 1.0f, WallKind.Plaster, 2.5f, 0.4f, s.Pick(Whitewash, Whitewash, Palette.Hex(0x9a9690)), TileDark);
        Vector3 g = L(at, rot, gx, 0, d / 2);
        m.Box(g, new Vector3(1.8f, 2.4f, 0.1f), Lacquer.Darkened(0.35f), rot);
        Roof(m, g + new Vector3(0, 2.6f, 0), rot, 2.6f, 1.2f, 0.7f, 0.35f, RoofKind.Gable, 0.2f, tile, null, 1, 2);
        float hd = 4.4f;
        House(m, L(at, rot, 0, 0, -d / 2 + hd / 2 + 0.3f), rot, w - 1.0f, hd, 3.0f, Whitewash, tile, false, s.R);
        float sx = gx > 0 ? -1 : 1;
        float wl = d - hd - 2.6f;
        House(m, L(at, rot, sx * (w / 2 - 1.9f), 0, -d / 2 + hd + 0.5f + wl / 2), rot - sx * Pi / 2, wl, 3.2f, 2.6f, Whitewash, tile, false, s.R);
        if (s.Chance(0.4))
            Tree(s, c + Rot2(new Vector2(-sx * 1.5f, 1.6f), rot), s.Pick(Flora3D.K.Plum, Flora3D.K.Broadleaf, Flora3D.K.Blossom), s.F(0.4f, 0.55f), 0);
    }

    /// <summary>
    /// The palace or yamen: a red-walled compound behind the plaza, its gate on the plaza, side halls, and the great
    /// double-eaved hall on three stone terraces.
    /// </summary>
    private static void Palace(Site s, Plan plan, float fr, Color tile, bool cultivators)
    {
        Mesh3D m = s.M;
        float hw = 17f, z0 = -16.5f, z1 = -49f, ox = 0;
        Vector2 Lc(float x, float z) => Rot2(new Vector2(x + ox, z), fr);
        bool found = false;
        foreach (float tryW in new[] { 17f, 15f, 13f, 11f })
        {
            foreach (float tryX in new[] { 0f, 8f, -8f, 16f, -16f })
            {
                hw = tryW;
                ox = tryX;
                if (plan.Free(Lc(0, (z0 + z1) / 2), fr, hw * 2, z0 - z1, 0.3f))
                {
                    found = true;
                    break;
                }
            }
            if (found)
                break;
        }
        // No room behind the plaza (roads from every side): no palace, the city does without.
        if (!found)
            return;
        plan.Take(Lc(0, (z0 + z1) / 2), fr, hw * 2, z0 - z1);
        var poly = RectPoly(hw, z0, z1, fr, 0, Rot2(new Vector2(ox, 0), fr));
        var gate = new WallGate(Lc(0, z0), fr, fr);
        Color coping = tile == TileDark ? TileDark : tile;
        PolyWall(s, poly, new List<WallGate> { gate }, 3.0f, WallKind.Plaster, 3.6f, 0.9f, Vermilion.Lightened(0.08f), coping);
        Disc(m, s.At(Lc(0, (z0 + z1) / 2), 0.05f), new[] { new Vector2(-hw, z0), new Vector2(hw, z0), new Vector2(hw, z1), new Vector2(-hw, z1) }.Select(q => Rot2(q - new Vector2(0, (z0 + z1) / 2), fr)).ToList(), Palette.Hex(0xa8a296));
        Gatehouse(s, gate, 3.6f, 0.9f, Vermilion, tile, 0, 4.2f);
        foreach (float sx in new[] { -1f, 1f })
        {
            Lion(m, s.At(Lc(sx * 4.2f, z0 + 2.8f)), fr, (int)(sx * 7) + 3);
            Banner(m, s.At(Lc(sx * 7.5f, z0 + 4f)), cultivators ? Palette.Hex(0x3f8a7a) : Lacquer);
        }
        // Three terraces and the stairs up the middle.
        Vector2 hc = Lc(0, -34f);
        float y = 0;
        float[][] tiers = { new[] { 24f, 15f, 1.0f }, new[] { 21f, 12.5f, 1.0f }, new[] { 18.5f, 10.5f, 0.9f } };
        float tw = MathF.Min(24f, hw * 2 - 4f) / 24f;
        foreach (float[] t in tiers)
        {
            m.Box(s.At(hc, y - (y == 0 ? 0.3f : 0)), new Vector3(t[0] * tw, t[2] + (y == 0 ? 0.3f : 0), t[1]), Palette.Hex(0xd8d2c4).Darkened(y * 0.02f), fr, Palette.Hex(0xe0dace));
            y += t[2];
        }
        for (int k = 0; k < 6; k++)
            m.Box(s.At(Lc(0, -34f + 7.5f + 1.6f - k * 0.33f)), new Vector3(4.2f, 0.48f * (k + 1), 0.4f), Palette.Hex(0xd8d2c4), fr);
        Hall(m, s.At(hc, y), fr, 15f * tw, 8f, 4.2f, RoofKind.Hip, tile, 0.3f, true, 1.5f, Vermilion, 6);
        Cauldron(m, s.At(Lc(-3.5f, -24.5f)), 1.2f);
        Cauldron(m, s.At(Lc(3.5f, -24.5f)), 1.2f);
        foreach (float sx in new[] { -1f, 1f })
            if (hw >= 15f)
                Hall(m, s.At(Lc(sx * (hw - 4.2f), -26f)), fr - sx * Pi / 2, 9f, 5f, 3.2f, RoofKind.HipGable, tile, 0.5f, wall: Vermilion, seg: 4);
        Hall(m, s.At(Lc(0, z1 + 4.0f)), fr, hw * 2 - 7f, 5f, 3.2f, RoofKind.HipGable, tile, 0.5f, wall: Vermilion, seg: 4);
        foreach (float sx in new[] { -1f, 1f })
            Tree(s, Lc(sx * (hw - 3f), z0 - 3.5f), Flora3D.K.Pine, s.F(0.6f, 0.75f), 0);
    }
}
