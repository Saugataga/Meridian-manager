using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>Sect gates and clan estates: axial compounds that open on the road and rise or reach back from it.</summary>
internal static partial class Kit3D
{
    /// <summary>A sect's colours (roof tile, walls, banners), chosen by the sect that owns it.</summary>
    private static (Color Tile, Color Wall, Color Banner) SectColours(int key) => (Math.Abs(key) % 6) switch
    {
        0 => (Verdigris, Vermilion, Palette.Hex(0x3a6a8a)),
        1 => (Palette.Hex(0x2f4a7a), Whitewash, Palette.Hex(0xe8e0d0)),
        2 => (Palette.Hex(0x5a3a6a), Whitewash, Gold),
        3 => (TileDark, Vermilion, Vermilion),
        4 => (GlazeYellow, Vermilion, Palette.Hex(0xc84a2a)),
        _ => (Palette.Hex(0x3f8a6a), Whitewash, Jade),
    };

    private static readonly Color Marble = Palette.Hex(0xd8d2c4);

    /// <summary>A stone lantern: a post, a lit box, a little pyramid cap.</summary>
    private static void StoneLantern(Mesh3D m, Vector3 at, float rot)
    {
        m.Box(at, new Vector3(0.6f, 0.3f, 0.6f), Stone, rot);
        m.Box(at + new Vector3(0, 0.3f, 0), new Vector3(0.3f, 0.9f, 0.3f), Stone, rot);
        m.Box(at + new Vector3(0, 1.2f, 0), new Vector3(0.55f, 0.5f, 0.55f), Palette.Hex(0xf0c870), rot, glow: 1f);
        Roof(m, at + new Vector3(0, 1.7f, 0), rot, 0.6f, 0.6f, 0.4f, 0.15f, RoofKind.Pyramid, 0.08f, Stone.Darkened(0.1f), null, 1, 1, false);
    }

    /// <summary>A flight of steps rising <paramref name="rise"/> metres toward local -z, its foot at <paramref name="foot"/>.</summary>
    private static void Stairs(Mesh3D m, Vector3 foot, float rot, float w, float rise, Color col)
    {
        int n = Math.Max(2, (int)MathF.Round(rise / 0.3f));
        float tread = 0.42f;
        for (int k = 0; k < n; k++)
            m.Box(L(foot, rot, 0, -0.2f, -(k + 0.5f) * tread), new Vector3(w, rise * (k + 1) / n + 0.2f, tread), k % 2 == 0 ? col : col.Darkened(0.04f), rot);
        // Side cheeks.
        foreach (float sx in new[] { -1f, 1f })
            m.Box(L(foot, rot, sx * (w / 2 + 0.3f), -0.2f, -n * tread / 2), new Vector3(0.6f, rise * 0.6f + 0.2f, n * tread), col.Darkened(0.08f), rot);
    }

    /// <summary>A white stone balustrade along a line.</summary>
    private static void Rail(Mesh3D m, Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float len = new Vector2(d.X, d.Z).Length();
        if (len < 0.5f)
            return;
        float rot = -MathF.Atan2(d.Z, d.X);
        m.Box((a + b) / 2 + new Vector3(0, 0.75f, 0), new Vector3(len, 0.18f, 0.22f), Marble, rot);
        int n = Math.Max(1, (int)(len / 1.8f));
        for (int k = 0; k <= n; k++)
            m.Box(a.Lerp(b, k / (float)n), new Vector3(0.22f, 1.05f, 0.22f), Marble.Darkened(0.04f), rot);
    }

    /// <summary>An irregular pond: rocks round its rim, water (glowing faintly for a spirit pond), lotus.</summary>
    private static void Pond(Site s, Vector2 c, float r, bool spirit, int lotus)
    {
        Mesh3D m = s.M;
        var ring = CirclePoly(r, 11, 0.3f, s.R, s.F() * Tau);
        float y = s.G(c);
        Disc(m, s.At(c, y + 0.06f), ring, spirit ? Palette.Hex(0x4fb0a0) : Water, spirit ? 0.45f : 0f, 0.05f);
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2 q = c + ring[i] * 1.04f;
            m.Blob(s.At(q, s.G(q) + 0.05f), new Vector3(0.9f, 0.45f, 0.8f) * s.F(0.8f, 1.4f), Palette.Hex(0x9a9a92).Darkened(s.F() * 0.15f), s.R.Next(), 0.3f, flatBottom: -0.3f);
        }
        for (int i = 0; i < lotus; i++)
        {
            Vector2 q = c + Dir(s.F() * Tau) * (r * s.F(0.1f, 0.6f));
            Tree(s, q, s.Chance(0.5) ? Flora3D.K.Lotus : Flora3D.K.LotusLeaf, s.F(0.8f, 1.2f), y + 0.08f);
        }
    }

    /// <summary>A small hexagonal garden pavilion.</summary>
    private static void Kiosk(Mesh3D m, Vector3 at, float r, Color tile)
    {
        m.Prism(at + new Vector3(0, -0.2f, 0), r + 0.5f, r + 0.4f, 0.6f, 6, Stone);
        for (int i = 0; i < 6; i++)
            m.Prism(at + new Vector3(MathF.Cos(i * Tau / 6) * r, 0.4f, MathF.Sin(i * Tau / 6) * r), 0.13f, 0.12f, 2.6f, 5, Lacquer, cap: false);
        Roof(m, at + new Vector3(0, 3.0f, 0), Pi / 6, r * 2f, r * 2f, 1.8f, 0.5f, RoofKind.Pyramid, 0.5f, tile, null, 3, 3);
    }

    // --- The sect ---------------------------------------------------------------------------------------

    private static void Sect(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        const float R = 52f;
        float plazaR = MathF.Max(14f, s.Plaza);
        var gates = MergeGates(roads, s.F(-0.3f, 0.3f));
        int fi = FrontGate(gates);
        float fr = gates[fi];
        var (tile, wall, banner) = SectColours(s.P.Owner ?? s.P.Id);
        Vector2 Lc(float x, float z) => Rot2(new Vector2(x, z), fr);
        var plan = new Plan { Inside = q => q.Length() < 72f };
        plan.Circle(Vector2.Zero, plazaR);
        foreach (float b in gates)
            plan.Street(Dir(b) * (R + 4), Dir(b) * 2f, 3.2f);
        if (roads.Count == 0)
        {
            Strip(s, Dir(fr) * R, Dir(fr) * (plazaR - 1), 5f, 0.05f, CityPave);
            Disc(m, s.At(Vector2.Zero, 0.05f), CirclePoly(plazaR, 16, 0, s.R), CityPave);
        }

        // The mountain gate on the road, a smaller arch on any other road.
        for (int i = 0; i < gates.Count; i++)
        {
            Vector2 g = Dir(gates[i]) * (R - 2.5f);
            float rot = Face(Dir(gates[i]));
            if (i == fi)
            {
                GrandPaifang(m, s.At(g), rot, 18.6f, 8f, s.Chance(0.5) ? Marble : Lacquer, tile, 3);
                foreach (float sx in new[] { -1f, 1f })
                {
                    Lion(m, s.At(g + Rot2(new(sx * 4.2f * W, -3.5f), rot)), rot, i * 5 + (int)sx);
                    Banner(m, s.At(g + Rot2(new(sx * 11.6f, 0.5f), rot)), banner);
                }
                Vector2 st = g + Rot2(new(12.6f, 3f), rot);
                if (plan.TryTake(st, rot, 2f, 1.2f, 0.2f))
                    Stele(m, s.At(st), rot, 3.0f, Palette.Hex(0x8a8a84));
            }
            else
                GrandPaifang(m, s.At(g), rot, 6.4f, 6f, Lacquer, tile, 1);
        }
        // The approach: stone lanterns and pines on both sides of the road in.
        Vector2 u0 = Dir(fr), n0 = new(u0.Y, -u0.X);
        for (float t = plazaR + 3f; t < R - 6f; t += 6.5f)
            foreach (float sx in new[] { -1f, 1f })
            {
                StoneLantern(m, s.At(u0 * t + n0 * (sx * 4.2f * W)), fr);
                Vector2 tq = u0 * (t + 3f) + n0 * (sx * s.F(6.5f, 8f));
                if (plan.TryCircle(tq, 1.2f))
                    Tree(s, tq, s.Pick(Flora3D.K.Pine, Flora3D.K.PineB, Flora3D.K.Cypress), s.F(0.6f, 0.85f), 0);
            }

        // Terraces stepping up behind the training plaza, each with its stairs and balustrade. A terrace a road would
        // run through narrows; if it still would, it and those above it are left out.
        float zs = -(plazaR - 14f) - 1.5f;
        float[] front = { -17f + zs, -29f + zs, -41f + zs }, height = { 2.4f, 5.2f, 8.4f }, width = { 60f, 46f, 34f };
        float zBack = -60f + zs;
        float[] tierW = new float[3];
        int tiers = 3;
        for (int k = 0; k < 3; k++)
        {
            float w = width[k];
            Vector2 c = Lc(0, (front[k] + zBack) / 2);
            while (w > 22f && !plan.Free(c, fr, w, front[k] - zBack + 4f, 0f))
                w -= 4f;
            tierW[k] = w;
            if (!plan.Free(c, fr, w, front[k] - zBack + 4f, 0f))
            {
                tiers = k;
                break;
            }
        }
        for (int k = 0; k < tiers; k++)
        {
            float w = tierW[k], d = front[k] - zBack;
            Vector2 c = Lc(0, (front[k] + zBack) / 2);
            float g = MathF.Min(0, new[] { Lc(-w / 2, front[k]), Lc(w / 2, front[k]), Lc(-w / 2, zBack), Lc(w / 2, zBack), c }.Min(q => s.G(q)));
            m.Box(s.At(c, g - 1f), new Vector3(w, height[k] - g + 1f, d), Stone.Darkened(0.04f * k), fr, Palette.Hex(0xa8a296));
            // A pale coping along the terrace's front edge and a darker plinth course at its foot.
            m.Box(s.At(Lc(0, front[k] - 0.35f), height[k] - 0.3f), new Vector3(w + 0.2f, 0.32f, 0.9f), Marble.Darkened(0.08f), fr);
            m.Box(s.At(Lc(0, front[k] - 0.2f), (k == 0 ? 0 : height[k - 1]) - 0.2f), new Vector3(w + 0.1f, 0.7f, 0.6f), Stone.Darkened(0.18f), fr);
            float y0 = k == 0 ? 0 : height[k - 1];
            Stairs(m, s.At(Lc(0, front[k] + (height[k] - y0) / 0.3f * 0.42f), y0), fr, 6f, height[k] - y0, Marble.Darkened(0.06f));
            plan.Take(Lc(0, (front[k] + 4f + zBack) / 2), fr, w, d + 4f);
            foreach (float sx in new[] { -1f, 1f })
                Rail(m, s.At(Lc(sx * 3.8f, front[k] - 0.2f), height[k]), s.At(Lc(sx * (w / 2 - 0.3f), front[k] - 0.2f), height[k]));
        }
        // On the terraces: the gate hall, two halls of the elders, and the great hall at the top.
        if (tiers > 0)
            Hall(m, s.At(Lc(0, -23.5f + zs), height[0]), fr, 13f, 6.5f, 3.6f, RoofKind.HipGable, tile, 0.5f, wall: wall, seg: 5);
        foreach (float sx in new[] { -1f, 1f })
        {
            if (tiers > 0 && tierW[0] > 44f)
                Hall(m, s.At(Lc(sx * 20f, -23.5f + zs), height[0]), fr, 10f, 6f, 3.2f, RoofKind.HipGable, tile, 0.5f, wall: wall, seg: 4);
            if (tiers > 1 && tierW[1] > 34f)
                Hall(m, s.At(Lc(sx * 12.5f, -35.5f + zs), height[1]), fr, 12f, 7f, 3.6f, RoofKind.HipGable, tile, 0.6f, wall: wall, seg: 5);
            if (tiers > 1)
                Banner(m, s.At(Lc(sx * (tierW[1] / 2 - 1.5f), -30f + zs), height[1]), banner);
            if (tiers > 2)
                Banner(m, s.At(Lc(sx * (tierW[2] / 2 - 1.5f), -42f + zs), height[2]), banner);
        }
        if (tiers > 1)
            Cauldron(m, s.At(Lc(0, -33.5f + zs), height[1]), 1.3f);
        if (tiers > 2)
        {
            Hall(m, s.At(Lc(0, -51f + zs), height[2]), fr, 20f, 11f, 4.6f, RoofKind.Hip, tile, 1.4f, true, 1.5f, wall, 6);
            for (int k = 0; k < 4; k++)
                m.Box(s.At(Lc(0, -51f + zs + 5.5f + 0.6f + 0.4f + (3 - k) * 0.38f), height[2]), new Vector3(4.5f, 0.35f * (k + 1), 0.4f), Marble, fr);
            foreach (float sx in new[] { -1f, 1f })
                Tree(s, Lc(sx * 14f, -55f + zs), Flora3D.K.UmbrellaPine, s.F(0.8f, 1.0f), height[2]);
        }
        else if (tiers < 3)
        {
            // The great hall at ground level behind the plaza when the terraces can't rise (roads on every side).
            foreach (float zz in new[] { -24f, -32f })
            {
                Vector2 hq = Lc(0, zz + zs);
                if (tiers == 0 && plan.TryTake(hq, fr, 22f, 13f, 0.5f))
                {
                    Hall(m, s.At(hq), fr, 20f, 11f, 4.6f, RoofKind.Hip, tile, 1.4f, true, 1.5f, wall, 6);
                    break;
                }
            }
        }

        // The training plaza: rows of wooden dummies and weapon racks at its sides, the bell and drum towers at its back.
        foreach (float sx in new[] { -1f, 1f })
        {
            for (int k = 0; k < 3; k++)
            {
                Vector2 q = Lc(sx * (plazaR + 0.8f), -4f + k * 4f);
                if (plan.NearestStreet(q, out _, out _) < 1.5f)
                    continue;
                m.Prism(s.At(q), 0.18f, 0.16f, 2.0f, 6, WoodLight);
                Log(m, s.At(q + Lc(-0.6f, 0), 1.3f), s.At(q + Lc(0.6f, 0), 1.3f), 0.07f, 4, WoodLight.Darkened(0.1f));
            }
            Vector2 rack = Lc(sx * (plazaR + 0.6f), 7.5f);
            if (plan.NearestStreet(rack, out _, out _) > 1.5f)
            {
                m.Box(s.At(rack), new Vector3(0.15f, 1.6f, 2.6f), Timber, fr);
                for (int k = 0; k < 4; k++)
                    Log(m, s.At(rack + Lc(0, -1f + k * 0.65f), 0.05f), s.At(rack + Lc(0.2f, -1f + k * 0.65f), 2.6f), 0.04f, 3, k % 2 == 0 ? Timber : Palette.Hex(0xb0b0b8));
            }
            Vector2 tw = Lc(sx * (plazaR + 1.5f), -plazaR * 0.75f);
            if (plan.TryTake(tw, fr, 5.4f, 5.4f, 0.2f))
                DrumTower(m, s.At(tw), fr, tile, sx < 0, 0.8f);
            // The disciples' halls along the plaza's flanks.
            Vector2 hq = Lc(sx * (plazaR + 10f), 2f);
            if (plan.TryTake(hq, fr - sx * Pi / 2, 15f, 7f, 0.4f))
                Hall(m, s.At(hq), fr - sx * Pi / 2, 15f, 7f, 3.4f, RoofKind.HipGable, tile, 0.5f, wall: wall, seg: 4);
        }

        // The spirit pond on one side of the approach, the pagoda on the other.
        float side = s.Chance(0.5) ? 1 : -1;
        Vector2 pq = Lc(side * 21f, 28f);
        if (plan.TryCircle(pq, 8.5f))
        {
            Pond(s, pq, 7f, true, 7);
            Vector2 kq = pq + Lc(side * -2f, -9f);
            if (plan.TryCircle(kq, 2.6f))
                Kiosk(m, s.At(kq), 1.8f, tile);
        }
        Vector2 pg = Lc(-side * 22f, 26f);
        if (plan.TryCircle(pg, 5.5f))
            Pagoda(m, s.At(pg), 7 + s.R.Next(3), 2.8f, tile, wall == Vermilion ? Whitewash : Marble);
        // Pines behind and among the halls.
        for (int tries = 0, n = 0; tries < 60 && n < 14; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(20f, 56f);
            if (plan.TryCircle(q, 2f))
            {
                Tree(s, q, s.Pick(Flora3D.K.Pine, Flora3D.K.PineB, Flora3D.K.RidgePine, Flora3D.K.Maple), s.F(0.7f, 1.0f));
                n++;
            }
        }
    }

    // --- The clan estate -----------------------------------------------------------------------------

    private static void Estate(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        var gates = MergeGates(roads, s.F(-0.3f, 0.3f));
        int fi = FrontGate(gates);
        Color tile = s.Pick(TileDark, Slate, TileDark.Darkened(0.1f));
        Color clan = (Math.Abs(s.P.Owner ?? s.P.Id) % 4) switch { 0 => Vermilion, 1 => Palette.Hex(0x2a3a5a), 2 => Palette.Hex(0x3a5a3a), _ => Palette.Hex(0x5a2a3a) };
        var plan = new Plan { Inside = q => q.Length() < 41f };
        foreach (float b in gates)
            plan.Street(Dir(b) * 40f, Dir(b) * 1f, 3.0f);
        // The compound stands beside the crossing in the widest gap between the roads, its gate on the forecourt where
        // they meet (the plaza, kept clear), and each road comes in under an arch at the edge of the grounds.
        float back = WidestGap(gates, out _), fr = Wrap(back + Pi);
        float plaza = MathF.Max(6f, s.Plaza);
        plan.Circle(Vector2.Zero, plaza);
        float bestScore = float.MinValue, bw = 14f, bd = 28f, bdist = plaza + 1f;
        foreach (float dist in new[] { 0f, 2f, 4f, 6f, 8f, 10f }.Select(e => plaza + 0.5f + e))
            foreach (float hw in new[] { 20f, 18f, 16f, 14f })
                foreach (float d in new[] { 51.5f, 48f, 44f, 40f, 36f, 32f, 28f })
                {
                    Vector2 c = Dir(back) * (dist + d / 2);
                    if (!plan.Free(c, fr, hw * 2 + 1f, d + 1f, 0.5f))
                        continue;
                    float score = hw * d - dist * 12f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        (bw, bd, bdist) = (hw, d, dist);
                    }
                }
        Vector2 origin = Dir(back) * (bdist + bd / 2);
        plan.Street(Vector2.Zero, Dir(back) * (bdist + 1f), 3.0f);
        if (roads.Count == 0)
        {
            Strip(s, Dir(gates[fi]) * 36f, Dir(gates[fi]) * (plaza - 1f), 5f, 0.05f, CityPave);
            Disc(m, s.At(Vector2.Zero, 0.05f), CirclePoly(plaza, 16, 0, s.R), CityPave);
        }
        Strip(s, Dir(back) * (plaza - 0.5f), Dir(back) * bdist, 5f, 0.05f, CityPave);
        Compound(s, plan, origin, fr, bw, bd / 2, -bd / 2, new List<float> { Wrap(back + Pi) }, 0, tile, clan, origin);
        for (int i = 0; i < gates.Count; i++)
        {
            Vector2 g = Dir(gates[i]) * 34.5f;
            GrandPaifang(m, s.At(g), Face(Dir(gates[i])), 6.4f, 5.6f, Lacquer, tile, 1);
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector2 tq = g + Rot2(new Vector2(sx * 5.5f, -3f), Face(Dir(gates[i])));
                if (plan.TryCircle(tq, 1.5f))
                    Tree(s, tq, s.Pick(Flora3D.K.Camphor, Flora3D.K.Ginkgo, Flora3D.K.Pine), s.F(0.6f, 0.8f), 0);
            }
        }
        // The rest of the grounds: servants' houses, a barn, kitchen gardens, trees.
        plan.Inside = q => q.Length() < 31f;
        Infill(s, plan, 31f, fr, 3.2f, q => FaceStreet(plan, q, 12f, Face(-q)), (q, rot) =>
        {
            double roll = s.R.NextDouble();
            if (roll < 0.25)
            {
                float w = s.F(7f, 9f), d = s.F(5f, 6.5f);
                if (plan.TryTake(q, rot, w, d, 0.6f))
                    Plot(s, q, rot, w, d);
            }
            else if (roll < 0.5)
            {
                float w = s.F(6f, 9f), d = s.F(4.5f, 5.5f);
                if (plan.TryTake(q, rot, w, d, 1.2f))
                    House(m, s.At(q), rot, w, d, 2.8f, s.Pick(Whitewash, Mud), s.Pick(tile, Thatch), false, s.R);
            }
            else if (roll < 0.62)
            {
                float w = s.F(5f, 7f), d = s.F(4f, 5f);
                if (plan.TryTake(q, rot, w, d, 1.0f))
                    Shed(m, s.At(q), rot, w, d, s.R);
            }
            else if (plan.TryCircle(q, 2.2f))
                Tree(s, q, s.Pick(Flora3D.K.Plum, Flora3D.K.Blossom, Flora3D.K.Broadleaf, Flora3D.K.Ginkgo, Flora3D.K.Camphor), s.F(0.6f, 0.9f), 0);
        });
        if (roads.Count == 0)
            Disc(m, s.At(Vector2.Zero, 0.05f), CirclePoly(6f, 12, 0, s.R), CityPave);
    }

    /// <summary>
    /// A walled siheyuan compound in a frame turned by <paramref name="fr"/> about <paramref name="origin"/>: the front
    /// gate at local +z (<paramref name="zf"/>), a front court, the painted inner gate, the main court with its hall and
    /// wings, and (if deep enough) a rear court with the ancestral hall, a garden and a storehouse.
    /// <paramref name="gateBearings"/> are seen from <paramref name="gateFrom"/>; index <paramref name="fi"/> is the front.
    /// </summary>
    private static void Compound(Site s, Plan plan, Vector2 origin, float fr, float hw, float zf, float zb, List<float> gateBearings, int fi, Color tile, Color clan, Vector2 gateFrom = default)
    {
        Mesh3D m = s.M;
        Vector2 Lc(float x, float z) => origin + Rot2(new Vector2(x, z), fr);
        Vector3 At(float x, float z, float y = 0) => s.At(Lc(x, z), y);
        float D = zf - zb;
        float zIn = zf - 12f;
        float lm = D >= 50f ? 24f : MathF.Max(14f, (D - 12f) * 0.62f);
        float zM = zIn - lm - 1.5f;
        bool rear = zM - zb >= 10f;
        if (!rear)
            zM = zb;
        float hallZ = zM + (rear ? 1.5f : 0.5f) + 4.4f;

        // The outer wall: white plaster under grey tile, the front gate, side gates where the roads meet it.
        var poly = RectPoly(hw, zf, zb, fr, 0, origin);
        var wg = GatesOn(poly.Select(q => q - gateFrom).ToList(), gateBearings).Select(g => g with { P = g.P + gateFrom }).ToList();
        PolyWall(s, poly, wg, 3.2f, WallKind.Plaster, 3.8f, 0.7f, Whitewash.Darkened(0.03f), tile);
        for (int i = 0; i < wg.Count; i++)
            Gatehouse(s, wg[i], 3.8f, 0.7f, Whitewash, tile, 0, i == fi ? 5.4f : 5.2f);
        WallGate front = wg.Count > fi ? wg[fi] : new WallGate(Lc(0, zf), fr, fr);
        // Splayed screen walls flanking the front gate, lions and banner poles before it.
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2 a = front.P + Rot2(new(sx * 4.4f, 0.4f), front.Face), b = front.P + Rot2(new(sx * 9.4f, 2.6f), front.Face);
            Vector2 mid = (a + b) / 2;
            float rot = -MathF.Atan2(b.Y - a.Y, b.X - a.X);
            m.Box(s.At(mid, -0.4f), new Vector3(a.DistanceTo(b), 3.6f, 0.7f), Whitewash.Darkened(0.06f), rot);
            m.Box(s.At(mid + Rot2(new(0, 0.37f), front.Face), 0.7f), new Vector3(a.DistanceTo(b) - 1.4f, 2.0f, 0.06f), Palette.Hex(0x9a9690), rot);
            Ridge(m, s.At(a, 3.2f), s.At(b, 3.2f), 1.3f, 0.6f, tile);
            Lion(m, s.At(front.P + Rot2(new(sx * 3.6f * W, 2.2f), front.Face)), front.Face, (int)sx + 11);
            Vector2 bq = front.P + Rot2(new(sx * 7.5f, 6.0f), front.Face);
            if (plan.TryCircle(bq, 0.8f))
                Banner(m, s.At(bq), clan);
        }

        // The front court: rooms backing onto the front wall either side of the gate, a well.
        float rw = hw - 6.2f;
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2 c = Lc(sx * (4.6f + rw / 2), zf - 3f);
            if (plan.TryTake(c, fr + Pi, rw, 4.6f, 0.2f))
                House(m, s.At(c), fr + Pi, rw, 4.6f, 3.0f, Whitewash, tile, false, s.R);
        }
        Vector2 wq = Lc(s.Chance(0.5) ? hw - 7f : 7f - hw, zIn + 3.5f);
        if (plan.TryCircle(wq, 1.8f))
            Well(m, s.At(wq), fr);
        // The inner wall with its painted, hanging-flower gate.
        foreach (float sx in new[] { -1f, 1f })
            WallRun(s, Lc(sx * 2.9f, zIn), Lc(sx * hw, zIn), 0, 0, WallKind.Plaster, 2.8f, 0.5f, Whitewash, tile, 0);
        {
            Vector3 g = At(0, zIn);
            foreach (float sx in new[] { -1f, 1f })
            {
                m.Prism(L(g, fr, sx * 2.6f, 0, -0.5f), 0.2f, 0.18f, 3.6f, 6, Lacquer);
                m.Prism(L(g, fr, sx * 2.6f, 2.6f, 0.6f), 0.14f, 0.2f, 0.8f, 6, Lacquer);
                m.Prism(L(g, fr, sx * 2.6f, 2.35f, 0.6f), 0.08f, 0.16f, 0.25f, 6, Gold);
            }
            Slab(m, L(g, fr, 0, 3.0f, 0.1f), new Vector3(5.6f, 0.45f, 1.5f), TempleGreen, fr);
            m.Box(L(g, fr, 0, 3.05f, 0.86f), new Vector3(5.0f, 0.3f, 0.04f), Gold.Darkened(0.1f), fr);
            Roof(m, L(g, fr, 0, 3.45f, 0.1f), fr, 5.8f, 1.8f, 1.2f, 0.6f, RoofKind.Gable, 0.4f, tile, null, 3, 3);
            plan.Take(Lc(-4.6f, zIn), fr, 1.2f, 1.2f);
            plan.Take(Lc(4.6f, zIn), fr, 1.2f, 1.2f);
        }

        // The main court: paved, the main hall facing the gate, side wings, trees and water jars.
        Disc(m, At(0, (zIn + zM) / 2, 0.05f), new[] { new Vector2(-hw + 0.5f, zM - (zIn + zM) / 2), new Vector2(hw - 0.5f, zM - (zIn + zM) / 2), new Vector2(hw - 0.5f, (zIn - zM) / 2), new Vector2(-hw + 0.5f, (zIn - zM) / 2) }.Select(q => Rot2(q, fr)).ToList(), Palette.Hex(0xa8a296));
        float hallW = MathF.Min(15.5f, hw * 2 - 9f);
        if (plan.TryTake(Lc(0, hallZ), fr, hallW + 1.5f, 8.4f, 0.2f))
        {
            Hall(m, At(0, hallZ), fr, hallW, 7.6f, 3.8f, RoofKind.HipGable, tile, 0.9f, wall: Whitewash, seg: 6);
            for (int k = 0; k < 3; k++)
                m.Box(At(0, hallZ + 3.8f + 0.6f + (2 - k) * 0.4f), new Vector3(3.2f, 0.3f * (k + 1), 0.4f), Stone, fr);
            foreach (float sx in new[] { -1f, 1f })
                HangLantern(m, At(sx * 3.5f, hallZ + 4.8f, 4.3f));
        }
        float wingZ0 = hallZ + 4.6f, wingL = zIn - 1.0f - wingZ0;
        foreach (float sx in new[] { -1f, 1f })
        {
            if (wingL > 6f)
            {
                Vector2 c = Lc(sx * (hw - 4.8f), (wingZ0 + zIn - 1f) / 2);
                float wl = MathF.Min(12f, wingL);
                if (plan.TryTake(c, fr - sx * Pi / 2, wl, 6f, 0.2f))
                    Hall(m, s.At(c), fr - sx * Pi / 2, wl, 6f, 3.2f, RoofKind.Gable, tile, 0.5f, wall: Whitewash, seg: 4);
            }
            Vector2 tq = Lc(sx * 7.5f, zIn - 5.5f);
            if (plan.TryCircle(tq, 1.2f))
                Tree(s, tq, s.Pick(Flora3D.K.Blossom, Flora3D.K.Plum, Flora3D.K.BlossomWhite), s.F(0.5f, 0.65f), 0);
            Vector2 jq = Lc(sx * 6f, hallZ + 6.2f);
            if (plan.TryCircle(jq, 0.7f))
                m.Prism(s.At(jq), 0.6f, 0.5f, 0.85f, 7, Bronze);
        }
        if (!rear)
            return;

        // The back wall of the main court, with a side door either side of the hall.
        foreach (float sx in new[] { -1f, 1f })
        {
            WallRun(s, Lc(sx * 0.2f, zM), Lc(sx * 8.2f, zM), 0, 0, WallKind.Plaster, 2.8f, 0.5f, Whitewash, tile, 0);
            WallRun(s, Lc(sx * 10.2f, zM), Lc(sx * hw, zM), 0, 0, WallKind.Plaster, 2.8f, 0.5f, Whitewash, tile, 0);
        }
        // The rear court: the ancestral hall on the axis, a garden on one side, the storehouse on the other.
        float rz = (zM + zb) / 2;
        float ahD = MathF.Min(7f, zM - zb - 5f);
        if (plan.TryTake(Lc(0, rz), fr, 14f, ahD + 2f, 0.1f))
        {
            Hall(m, At(0, rz), fr, MathF.Min(12.5f, hw - 3f), ahD, 4.0f, RoofKind.Hip, tile.Darkened(0.08f), 1.2f, wall: Vermilion.Darkened(0.05f), seg: 6);
            for (int k = 0; k < 4; k++)
                m.Box(At(0, rz + ahD / 2 + 0.6f + (3 - k) * 0.35f), new Vector3(3f, 0.3f * (k + 1), 0.35f), Stone, fr);
            if (zM - (rz + ahD / 2 + 2.2f) > 1.4f)
                Cauldron(m, At(0, zM - 1.3f), 0.7f);
        }
        float gs = s.Chance(0.5) ? 1 : -1;
        float gx = (hw + 7.5f) / 2;
        Vector2 pond = Lc(gs * gx, rz);
        float pr = MathF.Min(3.1f, MathF.Min(hw - 8f, zM - zb - 2f) / 2f);
        if (pr > 1.6f && plan.TryCircle(pond, pr + 0.5f))
        {
            Pond(s, pond, pr, false, 4);
            m.Blob(At(gs * (hw - 2.5f), zM - 1.6f, 0.6f), new Vector3(1.0f, 1.3f, 0.9f), Palette.Hex(0xa9b0ae), s.R.Next(), 0.45f);
            m.Blob(At(gs * (hw - 3.4f), zM - 2.2f, 1.8f), new Vector3(0.6f, 1.0f, 0.6f), Palette.Hex(0xb4bab8), s.R.Next(), 0.5f);
            m.Blob(At(gs * (hw - 1.8f), zM - 2.8f, 0.4f), new Vector3(0.7f, 0.6f, 0.7f), Palette.Hex(0x9aa09e), s.R.Next(), 0.4f);
            Kiosk(m, At(gs * 9.6f, zb + 2.4f), 1.4f, tile);
            Tree(s, Lc(gs * (hw - 2.2f), zb + 1.8f), Flora3D.K.Willow, s.F(0.55f, 0.7f), 0);
            Tree(s, Lc(gs * 9.4f, zM - 2.0f), Flora3D.K.Bamboo, s.F(0.5f, 0.7f), 0);
        }
        Vector2 store = Lc(-gs * gx, rz);
        float sl = MathF.Min(10f, zM - zb - 2f);
        if (plan.TryTake(store, fr + gs * Pi / 2, sl, 5f, 0.2f))
            House(m, s.At(store), fr + gs * Pi / 2, sl, 5f, 2.9f, Whitewash, tile, false, s.R);
        // Trees outside the back wall.
        for (int tries = 0, n = 0; tries < 30 && n < 6; tries++)
        {
            Vector2 q = Lc(s.F(-hw - 6f, hw + 6f), zb - s.F(3f, 7f));
            if (plan.TryCircle(q, 2f))
            {
                Tree(s, q, s.Pick(Flora3D.K.Camphor, Flora3D.K.Broadleaf, Flora3D.K.Pine, Flora3D.K.Ginkgo), s.F(0.7f, 0.95f));
                n++;
            }
        }
    }
}
