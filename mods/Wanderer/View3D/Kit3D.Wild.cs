using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>Ruins, spirit veins, secret realms and the underworlds: places of the cultivation world, not of farmers.</summary>
internal static partial class Kit3D
{
    private static readonly Color Char = Palette.Hex(0x2e2622), CharRed = Palette.Hex(0x4a2a22), RuinStone = Palette.Hex(0x8a867a),
        Obsidian = Palette.Hex(0x2a2428), Basalt = Palette.Hex(0x3a3436), BoneWhite = Palette.Hex(0xd8d0b8), Ember = Palette.Hex(0xff6a2a),
        Lava = Palette.Hex(0xff5a1a), LavaHot = Palette.Hex(0xffa040), GhostFire = Palette.Hex(0x7fe0d0), RealmBlue = Palette.Hex(0x7fd4ff);

    /// <summary>A small glowing diamond hanging in the air (a mote of qi, a will-o'-the-wisp).</summary>
    private static void Mote(Mesh3D m, Vector3 p, float r, Color col)
    {
        Vector3 t = p + new Vector3(0, r * 1.4f, 0), b = p - new Vector3(0, r * 1.4f, 0);
        for (int i = 0; i < 4; i++)
        {
            float a0 = i * Tau / 4, a1 = (i + 1) * Tau / 4;
            Vector3 p0 = p + new Vector3(MathF.Cos(a0) * r, 0, MathF.Sin(a0) * r), p1 = p + new Vector3(MathF.Cos(a1) * r, 0, MathF.Sin(a1) * r);
            Vector3 o = (p0 + p1) / 2 - p;
            m.TriFacing(p0, p1, t, o + new Vector3(0, 0.5f, 0), col, 0.6f, 1f);
            m.TriFacing(p0, p1, b, o - new Vector3(0, 0.5f, 0), col.Darkened(0.1f), 0.6f, 1f);
        }
    }

    // --- Ruins -----------------------------------------------------------------------------------------

    private static void Ruins(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        var gates = MergeGates(roads, s.F(-0.4f, 0.4f));
        int fi = FrontGate(gates);
        float fr = gates[fi];
        Vector2 Lc(float x, float z) => Rot2(new Vector2(x, z), fr);
        Vector3 At(float x, float z, float y = 0) => s.At(Lc(x, z), y);
        var plan = new Plan { Inside = q => q.Length() < 34f };
        float plaza = MathF.Max(5f, s.Plaza);
        plan.Circle(Vector2.Zero, plaza);
        foreach (float b in gates)
            plan.Street(Dir(b) * 38f, Dir(b) * 1f, 3.0f);

        // The broken outer wall.
        var poly = RectPoly(22f, 22f, -27f, fr);
        var wg = GatesOn(poly, gates);
        PolyWall(s, poly, wg, 3.4f, WallKind.Ruin, 3.4f, 1.4f, RuinStone, TileDark, 0.75f);

        // The fallen gate arch: one column still up, one snapped, the beam down across the ground beside the way.
        {
            WallGate g = wg[fi];
            Vector3 a = s.At(g.P);
            float rot = g.Face, ax = 3.6f * W;
            m.Box(L(a, rot, -ax, -0.3f, 1.2f), new Vector3(1.0f, 0.9f, 1.4f), Moss(RuinStone, 0.3f), rot);
            m.Box(L(a, rot, ax, -0.3f, 1.2f), new Vector3(1.0f, 0.9f, 1.4f), Moss(RuinStone, 0.5f), rot);
            m.Prism(L(a, rot, -ax, 0, 1.2f), 0.34f, 0.3f, 6.4f, 6, Lacquer.Darkened(0.45f));
            m.Prism(L(a, rot, ax, 0, 1.2f), 0.34f, 0.32f, 2.1f, 6, Lacquer.Darkened(0.5f));
            Log(m, L(a, rot, ax + 0.8f, 0.35f, 2.4f), L(a, rot, 9.8f, 0.3f, 5.5f), 0.3f, 6, Lacquer.Darkened(0.5f));
            Log(m, L(a, rot, -ax, 6.0f, 1.2f), L(a, rot, -ax - 2.9f, 0.3f, 4.0f), 0.25f, 4, Char);
            for (int k = 0; k < 7; k++)
                m.Box(L(a, rot, s.F(4f, 9f), 0, s.F(1.5f, 6f)), new Vector3(0.5f, 0.12f, 0.35f), TileDark.Darkened(0.1f), s.F() * Tau);
        }

        // The burnt main hall: its stone base and steps, charred columns standing, broken or fallen, walls part-standing.
        float hw = 17f, hd = 10f, hz = -(plaza + hd / 2 + 1.6f), ox = 0;
        bool hallOk = false;
        foreach (float tw in new[] { 17f, 13f })
        {
            foreach (float tx in new[] { 0f, 5f, -5f, 9f, -9f })
                if (plan.Free(Lc(tx, hz), fr, tw + 1.6f, hd + 1.6f, 0.2f))
                {
                    (hw, ox, hallOk) = (tw, tx, true);
                    break;
                }
            if (hallOk)
                break;
        }
        Vector2 hc = Lc(ox, hz);
        Vector3 AtH(float x, float z, float y = 0) => At(x + ox, z, y);
        const float floorY = 1.0f;
        if (hallOk)
        {
            // Scorched earth round the hall where the fire spread.
            Disc(m, s.At(hc, 0.03f), CirclePoly(12f, 14, 0.35f, s.R, s.F() * Tau).Select(q => new Vector2(q.X * 1.3f, q.Y)).Select(q => Rot2(q, fr)).ToList(), Palette.Hex(0x5a5248));
            Disc(m, s.At(hc + Lc(s.F(-4f, 4f), 6f) - Lc(0, 0) + Vector2.Zero, 0.035f), CirclePoly(5f, 9, 0.4f, s.R).ToList(), Palette.Hex(0x4a443e));
            plan.Take(hc, fr, hw + 1.6f, hd + 1.6f);
            m.Box(s.At(hc, -0.3f), new Vector3(hw + 1.2f, 1.3f, hd + 1.2f), Moss(RuinStone, 0.35f), fr, Moss(RuinStone.Lightened(0.05f), 0.25f));
            for (int k = 0; k < 3; k++)
                m.Box(AtH(0, hz + hd / 2 + 0.6f + 0.45f * (2 - k)), new Vector3(4f, 0.33f * (k + 1), 0.45f), Moss(RuinStone, 0.4f), fr);
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 2; j++)
                {
                    float x = -hw / 2 + 0.5f + i * (hw - 1f) / 5, z = hz + (j == 0 ? -hd / 2 + 0.5f : hd / 2 - 0.5f);
                    Vector3 p = AtH(x, z, floorY);
                    double roll = s.R.NextDouble();
                    if (roll < 0.35)
                        m.Prism(p, 0.3f, 0.27f, s.F(3.8f, 5.2f), 6, s.Chance(0.5) ? Char : CharRed);
                    else if (roll < 0.7)
                    {
                        m.Prism(p, 0.3f, 0.28f, s.F(0.6f, 2.2f), 6, CharRed.Darkened(0.2f));
                        m.Box(p, new Vector3(0.7f, 0.25f, 0.7f), RuinStone, fr);
                    }
                    else if (roll < 0.88)
                    {
                        float a = s.F() * Tau, len = s.F(2.5f, 4.5f);
                        Vector3 e = p + new Vector3(MathF.Sin(a) * len, 0, MathF.Cos(a) * len);
                        Log(m, p + new Vector3(0, 0.3f, 0), e + new Vector3(0, 0.3f, 0), 0.28f, 6, Char);
                    }
                    else
                        m.Box(p, new Vector3(0.7f, 0.25f, 0.7f), RuinStone, fr);
                }
            // Wall stubs: the back wall and the ends, stepped where they broke.
            for (int k = 0; k < 6; k++)
            {
                float x = -hw / 2 + (k + 0.5f) * hw / 6;
                m.Box(AtH(x, hz - hd / 2 + 0.3f, floorY), new Vector3(hw / 6 + 0.02f, s.F(0.6f, 3.4f), 0.5f), Moss(Whitewash.Darkened(0.35f), s.F() * 0.4f), fr);
            }
            foreach (float sx in new[] { -1f, 1f })
                for (int k = 0; k < 3; k++)
                    m.Box(AtH(sx * (hw / 2 - 0.3f), hz - hd / 2 + (k + 0.5f) * hd / 3, floorY), new Vector3(0.5f, s.F(0.4f, 2.8f), hd / 3 + 0.02f), Moss(Whitewash.Darkened(0.4f), s.F() * 0.4f), fr);
            // Charred beams leaning in, a corner of roof fallen in, tiles everywhere.
            for (int k = 0; k < 4; k++)
            {
                Vector3 a = AtH(s.F(-hw / 2, hw / 2), hz + s.F(-hd / 2, hd / 2), floorY + s.F(2.5f, 4.2f));
                Vector3 b = AtH(s.F(-hw / 2, hw / 2), hz + s.F(-hd / 2, hd / 2), floorY + 0.2f);
                Log(m, a, b, 0.22f, 4, Char);
            }
            {
                Vector3 c0 = AtH(-hw / 2 + 1f, hz - hd / 2 + 0.5f, floorY + 3.2f), c1 = AtH(-hw / 2 + 7f, hz - hd / 2 + 0.5f, floorY + 2.6f);
                Vector3 c2 = AtH(-hw / 2 + 6.5f, hz, floorY + 0.3f), c3 = AtH(-hw / 2 + 0.5f, hz + 0.5f, floorY + 0.4f);
                m.QuadFacing(c0, c1, c2, c3, V3(Lc(0, 1)) + Vector3.Up, TileDark.Darkened(0.05f));
                m.QuadFacing(c0, c1, c2, c3, V3(Lc(0, -1)) - Vector3.Up, Char);
            }
            for (int k = 0; k < 40; k++)
            {
                Vector2 q = hc + Lc(s.F(-hw * 0.8f, hw * 0.8f), s.F(-hd, hd + 4f));
                m.Box(s.At(q, q.DistanceTo(hc) < hd / 2 ? floorY : 0.02f), new Vector3(0.5f, 0.1f, 0.32f), (k % 3 == 0 ? Char : TileDark).Darkened(s.F() * 0.1f), s.F() * Tau);
            }
            for (int k = 0; k < 5; k++)
                m.Blob(s.At(hc + Lc(s.F(-hw / 2, hw / 2), s.F(-hd / 2, hd / 2)), floorY), new Vector3(1.4f, 0.6f, 1.1f) * s.F(0.7f, 1.3f), Moss(RuinStone.Darkened(0.15f), s.F() * 0.5f), s.R.Next(), 0.35f, flatBottom: -0.1f);
        }

        // The toppled pagoda: a stump of its first storey, the rest lying in pieces where it fell.
        float ps = s.Chance(0.5) ? 1 : -1;
        Vector2 pc = Lc(ps * 13f, 9f);
        if (plan.TryCircle(pc, 4.4f))
        {
            m.Prism(s.At(pc, -0.2f), 3.6f, 3.4f, 1.0f, 8, Moss(RuinStone, 0.4f));
            m.Prism(s.At(pc, 0.8f), 2.4f, 2.3f, 2.8f, 8, Moss(Whitewash.Darkened(0.25f), 0.3f), cap: false);
            m.Prism(s.At(pc, 3.6f), 2.3f, 2.0f, 0.9f, 8, Char);
            // It fell where nothing stands now: the first way round from its chance direction clear of roads and plaza.
            Vector2 fall = Dir(fr + ps * s.F(1.2f, 2.0f));
            bool fell = false;
            for (int tryF = 0; tryF < 12; tryF++)
            {
                Vector2 f = Dir(Face(fall) + tryF * Tau / 12);
                bool clear = true;
                for (float u = 3f; u <= 23f && clear; u += 1f)
                {
                    Vector2 q = pc + f * u;
                    clear = plan.NearestStreet(q, out _, out _) > 3.2f && q.Length() > plaza + 3f;
                }
                if (clear)
                {
                    fall = f;
                    fell = true;
                    break;
                }
            }
            if (fell)
            {
                float t = 4.5f, r = 2.1f;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 a = pc + fall * t, b = pc + fall * (t + 2.4f);
                    Log(m, s.At(a, r * 0.85f), s.At(b, r * 0.85f), r * 0.9f, 8, Moss(Whitewash.Darkened(0.25f + 0.05f * k), 0.3f));
                    Log(m, s.At(b, r * 0.85f), s.At(b + fall * 0.5f, r * 0.85f), r * 1.35f, 8, TileDark.Darkened(0.05f));
                    t += 3.1f + s.F(0, 0.6f);
                    r *= 0.84f;
                    fall = Rot2(fall, s.F(-0.03f, 0.03f));
                }
                Log(m, s.At(pc + fall * (t + 0.5f), 0.4f), s.At(pc + fall * (t + 4.5f), 0.3f), 0.2f, 6, Gold.Darkened(0.5f));
            }
        }

        // Collapsed houses: wall stubs and a roof slid to the ground.
        for (int tries = 0, n = 0; tries < 40 && n < 4; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(12f, 19f);
            float rot = Face(-q), w = s.F(6f, 8f), d = s.F(4.5f, 5.5f);
            if (!plan.TryTake(q, rot, w, d, 0.8f))
                continue;
            n++;
            Vector3 at = s.At(q);
            m.Box(at + new Vector3(0, -0.3f, 0), new Vector3(w + 0.3f, 0.5f, d + 0.3f), Moss(RuinStone, 0.4f), rot);
            foreach (var (x, z, lw, ld) in new[] { (0f, -d / 2, w, 0.4f), (-w / 2, 0f, 0.4f, d), (w / 2, 0f, 0.4f, d), (-w / 4, d / 2, w / 2, 0.4f) })
                if (s.Chance(0.8))
                    m.Box(L(at, rot, x, 0, z), new Vector3(lw, s.F(0.5f, 2.4f), ld), Moss(Mud.Darkened(0.2f), s.F() * 0.5f), rot);
            Vector3 r0 = L(at, rot, -w / 2, 2.2f, -d / 2 + 0.3f), r1 = L(at, rot, w / 2, 1.6f, -d / 2 + 0.3f), r2 = L(at, rot, w / 2 + 0.4f, 0.1f, d / 2 + 0.8f), r3 = L(at, rot, -w / 2, 0.2f, d / 2 + 0.6f);
            m.QuadFacing(r0, r1, r2, r3, Vector3.Up, Moss(TileDark, 0.3f));
            m.QuadFacing(r0, r1, r2, r3, Vector3.Down, Char);
            m.Blob(L(at, rot, s.F(-1, 1), 0.1f, s.F(-1, 1)), new Vector3(1.4f, 0.7f, 1.2f), Moss(RuinStone.Darkened(0.1f), 0.3f), s.R.Next(), 0.4f, flatBottom: -0.2f);
        }
        // A stele still standing and one fallen; an overturned cauldron.
        Vector2 sq = Lc(-ps * 9f, 4f);
        if (plan.TryCircle(sq, 1.5f))
            Stele(m, s.At(sq), fr, 2.6f, Moss(Palette.Hex(0x7a7a72), 0.35f));
        Vector2 sq2 = Lc(-ps * 12f, 0f);
        if (plan.TryCircle(sq2, 2f))
            m.Box(s.At(sq2, -0.05f), new Vector3(1.1f, 0.35f, 2.6f), Moss(Palette.Hex(0x7a7a72), 0.5f), fr + 0.4f);
        Vector2 cauldron = Lc(ps * (plaza + 2f), -3f);
        if (plan.TryCircle(cauldron, 1.4f))
            Log(m, s.At(cauldron, 0.6f), s.At(cauldron + Lc(ps * 1.2f, 0.5f), 0.4f), 0.65f, 8, Bronze.Darkened(0.3f));
        // What grows back: weeds, bushes, young trees, a dead one.
        var grow = new[] { Flora3D.K.Bush, Flora3D.K.BushB, Flora3D.K.Bush, Flora3D.K.Broadleaf, Flora3D.K.DeadTree, Flora3D.K.Fern, Flora3D.K.Grass, Flora3D.K.Grass };
        for (int tries = 0, n = 0; tries < 90 && n < 28; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(3f, 32f);
            if (!plan.FreeCircle(q, 0.6f) && s.Chance(0.7))
                continue;
            if (plan.NearestStreet(q, out _, out _) < 1.8f || q.Length() < plaza + 1.5f)
                continue;
            var k = s.Pick(grow);
            Tree(s, q, k, k == Flora3D.K.Broadleaf ? s.F(0.35f, 0.6f) : s.F(0.8f, 1.3f), 0);
            n++;
        }
        for (int k = 0; k < 3 && hallOk; k++)
            Tree(s, hc + Lc(s.F(-hw / 2, hw / 2), s.F(-hd / 2, hd / 2)), Flora3D.K.Bones, 1f, floorY);
    }

    // --- The spirit vein ---------------------------------------------------------------------------------

    private static void SpiritVein(Site s)
    {
        Mesh3D m = s.M;
        // A spring in a rock basin: water level just above the highest bank, so it never floats on a slope.
        var ring = CirclePoly(4.2f, 12, 0.25f, s.R, s.F() * Tau);
        float top = ring.Max(q => s.G(q)) + 0.25f;
        Color jade = Palette.Hex(0x5ae0c0);
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2 q = ring[i] * 1.08f;
            float g = s.G(q);
            float hh = MathF.Max(0.6f, (top - g) / 2 + 0.5f);
            m.Blob(s.At(q, (g + top) / 2), new Vector3(1.2f, hh, 1.0f) * s.F(0.85f, 1.2f), Palette.Hex(0x7a8a86).Darkened(s.F() * 0.15f), s.R.Next(), 0.25f);
        }
        Disc(m, s.At(Vector2.Zero, top), ring, jade.Darkened(0.15f), 0.8f, 0.05f);
        Disc(m, s.At(Vector2.Zero, top + 0.03f), CirclePoly(2.2f, 9, 0.2f, s.R), Palette.Hex(0xa8ffe8), 1f, 0.1f);
        m.Cone(s.At(Vector2.Zero, top), 0.8f, 1.6f, 6, Palette.Hex(0xc8fff0), 0.3f);
        for (int i = 0; i < 5; i++)
            Tree(s, Dir(s.F() * Tau) * s.F(1.5f, 3.4f), s.Chance(0.6) ? Flora3D.K.LotusLeaf : Flora3D.K.Lotus, s.F(0.8f, 1.1f), top + 0.05f);
        // Motes of qi rising off the water.
        for (int i = 0; i < 16; i++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(0f, 6f);
            Mote(m, s.At(q, top + s.F(0.8f, 5f)), s.F(0.12f, 0.25f), i % 3 == 0 ? Palette.Hex(0xe8fff4) : jade.Lightened(0.2f));
        }
        // A thread of qi rising off the spring, seen from far off: a thin glowing column and motes spiralling up it.
        Vector3 col0 = s.At(Vector2.Zero, top);
        m.Prism(col0, 0.35f, 0.04f, 22f, 5, Palette.Hex(0xb8ffe8), 0.2f, glow: 1f);
        for (int i = 0; i < 18; i++)
        {
            float t = i / 18f, a = t * Tau * 2.5f;
            Mote(m, col0 + new Vector3(MathF.Cos(a) * (1.6f - t), 3f + t * 20f, MathF.Sin(a) * (1.6f - t)), 0.22f - t * 0.1f, jade.Lightened(0.3f));
        }
        // A ring of standing stones with glowing bands, jade outcrops between them.
        int stones = 7 + s.R.Next(3);
        float a0 = s.F() * Tau;
        for (int i = 0; i < stones; i++)
        {
            float a = a0 + Tau * i / stones + s.F(-0.1f, 0.1f);
            Vector2 q = Dir(a) * s.F(8.5f, 10f);
            float g = s.G(q), h = s.F(2.6f, 4.4f), tw = s.F() * Tau;
            m.Prism(s.At(q, g - 0.6f), 0.6f, 0.32f, h + 0.6f, 4, Palette.Hex(0x6a7478).Darkened(s.F() * 0.1f), twist: tw);
            float rb = 0.6f + (0.32f - 0.6f) * (h * 0.55f + 0.6f) / (h + 0.6f) + 0.03f;
            m.Prism(s.At(q, g + h * 0.55f), rb, rb - 0.01f, 0.22f, 4, jade, twist: tw, glow: 1f);
        }
        for (int c = 0; c < 4; c++)
        {
            Vector2 q = Dir(a0 + Tau * (c + 0.5f) / 4 + s.F(-0.3f, 0.3f)) * s.F(5.5f, 7.2f);
            for (int k = 0; k < 3; k++)
            {
                Vector2 o = q + Dir(s.F() * Tau) * s.F(0, 0.9f);
                Shard(m, s.OnGround(o, -0.2f), s.F(1.2f, 2.8f) * (k == 0 ? 1.3f : 1f), Palette.Hex(0x5ae0b8), s.R);
            }
        }
        // A stele by the spring, an offering burner before it, a spirit tree.
        float sb = s.F() * Tau;
        Vector2 sq = Dir(sb) * 6.5f;
        Stele(m, s.OnGround(sq), Face(-sq), 2.2f, Palette.Hex(0x8a8a84));
        m.Box(s.OnGround(sq, 0.6f) + V3(Rot2(new Vector2(0, 0.17f), Face(-sq))), new Vector3(0.5f, 1.3f, 0.03f), jade, Face(-sq), glow: 0.8f);
        Cauldron(m, s.OnGround(sq * 0.8f), 0.5f);
        Vector2 tq = Dir(sb + Pi * 0.8f) * 7.5f;
        Tree(s, tq, Flora3D.K.SpiritTree, s.F(0.9f, 1.2f));
        for (int i = 0; i < 8; i++)
            Tree(s, Dir(s.F() * Tau) * s.F(5f, 11f), Flora3D.K.SpiritHerb, s.F(0.9f, 1.3f));
    }

    // --- The secret realm --------------------------------------------------------------------------------

    private static void SecretRealm(Site s, IReadOnlyList<float> roads)
    {
        Mesh3D m = s.M;
        var gates = MergeGates(roads, s.F(-0.4f, 0.4f));
        int fi = FrontGate(gates);
        float fr = gates[fi];
        Color seal = RealmBlue, sealStone = Palette.Hex(0x7a7a86);

        // The sealing dais: an octagon of stone with a glowing array cut into it.
        // Kept low (shin height): you walk up onto it from every road; only the portal stands on it.
        m.Prism(s.At(Vector2.Zero, -0.3f), 11f, 10.4f, 0.55f, 8, sealStone, twist: fr);
        m.Prism(s.At(Vector2.Zero, -0.3f), 7.5f, 7.2f, 0.75f, 8, sealStone.Lightened(0.06f), twist: fr + Pi / 8);
        for (int i = 0; i < 16; i++)
        {
            float a = Tau * i / 16, b = Tau * (i + 1) / 16;
            Vector3 p0 = s.At(Dir(a) * 9.2f, 0.27f), p1 = s.At(Dir(b) * 9.2f, 0.27f), p2 = s.At(Dir(b) * 8.6f, 0.27f), p3 = s.At(Dir(a) * 8.6f, 0.27f);
            m.QuadFacing(p0, p1, p2, p3, Vector3.Up, seal, 0, 1f);
        }
        for (int i = 0; i < 8; i++)
        {
            float a = fr + Tau * i / 8;
            Strip(s, Dir(a) * 7.6f, Dir(a) * 8.6f, 0.25f, 0.28f, seal);
            Strip(s, Dir(a) * 2.5f, Dir(a + Tau / 8) * 2.5f, 0.2f, 0.47f, seal);
        }
        // The portal: a moon gate of stone blocks, its face a sheet of light, facing the road in.
        {
            int seg = 18;
            float pr = 4.6f;
            Vector3 pc = s.At(Vector2.Zero, 0.45f + 0.4f + pr);
            Vector3 X = V3(Rot2(new Vector2(1, 0), fr)), Z = V3(Dir(fr));
            for (int i = 0; i < seg; i++)
            {
                float a0 = Tau * i / seg, a1 = Tau * (i + 1) / seg;
                Vector3 o0 = X * MathF.Cos(a0) + Vector3.Up * MathF.Sin(a0), o1 = X * MathF.Cos(a1) + Vector3.Up * MathF.Sin(a1);
                Log(m, pc + o0 * (pr + 0.45f), pc + o1 * (pr + 0.45f), 0.55f, 4, sealStone.Lightened(0.1f), 0.2f);
                m.TriFacing(pc, pc + o0 * pr, pc + o1 * pr, Z, Palette.Hex(0x9fe4ff), 0.2f, 1f);
                m.TriFacing(pc, pc + o0 * pr, pc + o1 * pr, -Z, Palette.Hex(0x7fc4ff), 0.2f, 1f);
            }
            foreach (float sx in new[] { -1f, 1f })
                m.Box(pc - Vector3.Up * (pr + 0.4f) + X * (sx * 2.6f), new Vector3(1.6f, 1.2f, 1.8f), sealStone, fr);
        }
        // Rune pillars round the dais, chained up to the isle above.
        float lift = 38f;
        Vector3 isle = s.At(Vector2.Zero, lift);
        var plan = new Plan { Inside = q => q.Length() < 30f };
        foreach (float b in gates)
            plan.Street(Dir(b) * 34f, Dir(b) * 9f, 3.0f);
        for (int i = 0; i < 6; i++)
        {
            float a = fr + Pi / 6 + Tau * i / 6;
            Vector2 q = Dir(a) * 17f;
            if (!plan.FreeCircle(q, 1.4f))
                q = Dir(a + 0.35f) * 17f;
            if (!plan.FreeCircle(q, 1.4f))
                q = Dir(a - 0.35f) * 17f;
            if (!plan.FreeCircle(q, 1.4f))
                continue;
            m.Prism(s.At(q, -0.5f), 0.9f, 0.6f, 9.5f, 6, sealStone.Darkened(0.05f));
            for (int k = 0; k < 3; k++)
                m.Prism(s.At(q, 2f + k * 2.4f), 0.82f, 0.76f, 0.25f, 6, seal, glow: 1f);
            m.Cone(s.At(q, 9f), 0.7f, 1.2f, 6, sealStone.Lightened(0.1f));
            Vector3 top = s.At(q, 9.6f), under = isle + new Vector3(Dir(a).X, 0, Dir(a).Y) * 6f - new Vector3(0, 8f, 0);
            int links = 9;
            for (int k = 0; k < links; k++)
            {
                Vector3 p0 = top.Lerp(under, k / (float)links), p1 = top.Lerp(under, (k + 0.7f) / links);
                float sag = MathF.Sin(Pi * k / links) * 2.5f;
                Log(m, p0 - new Vector3(0, sag, 0), p1 - new Vector3(0, MathF.Sin(Pi * (k + 0.7f) / links) * 2.5f, 0), 0.12f, 4, Palette.Hex(0x5a5a64), 0.15f);
            }
        }
        // The realm's gates where the roads come: a single-bay arch of grey stone, blue-tiled.
        foreach (float b in gates)
            GrandPaifang(m, s.At(Dir(b) * 27.5f), Face(Dir(b)), 6.4f, 6.5f, sealStone, Palette.Hex(0x2f4a7a), 1);

        // The floating isles: the great one above the seal, smaller ones round it.
        FloatIsle(s, isle, 15f, 24f, true);
        for (int i = 0; i < 3; i++)
        {
            float a = s.F() * Tau;
            FloatIsle(s, isle + new Vector3(MathF.Sin(a) * s.F(20f, 28f), s.F(-14f, 14f), MathF.Cos(a) * s.F(20f, 28f)), s.F(3.5f, 6f), s.F(6f, 10f), false);
        }
        for (int i = 0; i < 14; i++)
        {
            float a = s.F() * Tau;
            Vector3 p = isle + new Vector3(MathF.Sin(a) * s.F(8f, 26f), s.F(-22f, 10f), MathF.Cos(a) * s.F(8f, 26f));
            m.Blob(p, new Vector3(1, 0.8f, 1) * s.F(0.6f, 1.8f), Palette.Hex(0x7a6e66), s.R.Next(), 0.35f);
        }
        for (int i = 0; i < 6; i++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(11f, 26f);
            if (plan.TryCircle(q, 1.5f))
                Shard(m, s.At(q, -0.2f), s.F(1.5f, 3.5f), Crystal, s.R);
        }
    }

    /// <summary>A floating island: a grassy top over a hanging cone of rock; the great one has a pavilion and a waterfall.</summary>
    private static void FloatIsle(Site s, Vector3 top, float r, float depth, bool great)
    {
        Mesh3D m = s.M;
        int n = great ? 12 : 8;
        var rim = new List<Vector3>();
        for (int i = 0; i < n; i++)
        {
            float a = Tau * i / n;
            float rr = r * (0.8f + 0.35f * s.F());
            rim.Add(top + new Vector3(MathF.Cos(a) * rr, s.F(0, 0.8f), MathF.Sin(a) * rr));
        }
        Vector3 tip = top - new Vector3(s.F(-2, 2), depth, s.F(-2, 2)), mid = top - new Vector3(0, depth * 0.35f, 0);
        for (int i = 0; i < n; i++)
        {
            Vector3 a = rim[i], b = rim[(i + 1) % n];
            Vector3 ma = mid + (a - top) * 0.62f, mb = mid + (b - top) * 0.62f;
            Color rock = Palette.Hex(0x7a6e66).Darkened(s.F() * 0.15f);
            Vector3 outw = (a + b) / 2 - top;
            m.QuadFacing(a, b, mb, ma, outw - new Vector3(0, 0.3f, 0), rock);
            m.TriFacing(ma, mb, tip, outw - new Vector3(0, 1, 0), rock.Darkened(0.12f));
            // The grass cap and its earth lip.
            m.TriFacing(top + new Vector3(0, 1.2f, 0), a + new Vector3(0, 0.5f, 0), b + new Vector3(0, 0.5f, 0), Vector3.Up, Palette.Hex(0x7fb38e).Darkened(i % 2 * 0.05f));
            m.QuadFacing(a, b, b + new Vector3(0, 0.5f, 0), a + new Vector3(0, 0.5f, 0), outw, Palette.Hex(0x6a8a5a));
        }
        if (great)
        {
            Pavilion(m, top + new Vector3(-3f, 1.0f, -2f), s.F() * Tau);
            Tree(s, new Vector2(top.X - s.C.X + 6f, top.Z - s.C.Z + 3f), Flora3D.K.UmbrellaPine, 0.9f, top.Y - s.C.Y + 0.9f);
            Tree(s, new Vector2(top.X - s.C.X + 4f, top.Z - s.C.Z - 6f), Flora3D.K.SpiritTree, 0.8f, top.Y - s.C.Y + 0.9f);
            for (int i = 0; i < 5; i++)
            {
                float a = s.F() * Tau, d = s.F(2f, r * 0.6f);
                Shard(m, top + new Vector3(MathF.Cos(a) * d, 0.8f, MathF.Sin(a) * d), s.F(1.2f, 3f), Crystal, s.R);
            }
            // A waterfall off the lip, thinning into mist as it falls.
            Vector3 lip = rim[0] + new Vector3(0, 0.4f, 0);
            Vector3 outv = (rim[0] - top);
            outv.Y = 0;
            outv = outv.Normalized();
            Vector3 side = new Vector3(-outv.Z, 0, outv.X) * 1.4f;
            for (int k = 0; k < 6; k++)
            {
                float y0 = k * 4.5f, y1 = (k + 1) * 4.5f;
                float w0 = 1f + k * 0.25f, w1 = 1f + (k + 1) * 0.25f;
                Vector3 p0 = lip + outv * (0.4f + k * 0.5f) - new Vector3(0, y0, 0), p1 = lip + outv * (0.4f + (k + 1) * 0.5f) - new Vector3(0, y1, 0);
                Color c = Palette.Hex(0xd8f0ff).Lerp(Palette.Hex(0xa8d8f0), k / 6f);
                m.QuadFacing(p0 - side * w0, p0 + side * w0, p1 + side * w1, p1 - side * w1, outv, c, 0.5f, 0.5f);
                m.QuadFacing(p0 - side * w0, p0 + side * w0, p1 + side * w1, p1 - side * w1, -outv, c.Darkened(0.1f), 0.5f, 0.5f);
            }
        }
        else if (s.Chance(0.6))
            Shard(m, top + new Vector3(0, 0.9f, 0), s.F(1.5f, 2.5f), Crystal, s.R);
        else
            Tree(s, new Vector2(top.X - s.C.X, top.Z - s.C.Z), Flora3D.K.Pine, s.F(0.5f, 0.7f), top.Y - s.C.Y + 0.9f);
    }

    // --- The netherworld and the demon realm ----------------------------------------------------------

    private static void Underworld(Site s, IReadOnlyList<float> roads, bool demon)
    {
        Mesh3D m = s.M;
        var gates = MergeGates(roads, s.F(-0.4f, 0.4f));
        int fi = FrontGate(gates);
        float fr = gates[fi];
        Color glow = demon ? Lava : GhostFire, glowHot = demon ? LavaHot : Palette.Hex(0xc8fff4);
        Color ground = demon ? Obsidian : Palette.Hex(0x2a2c34), rock = demon ? Basalt : Palette.Hex(0x3a3c48);
        var plan = new Plan { Inside = q => q.Length() < 30f };
        float plaza = MathF.Max(9f, s.Plaza);
        plan.Circle(Vector2.Zero, plaza);
        foreach (float b in gates)
            plan.Street(Dir(b) * 34f, Dir(b) * 2f, 3.0f);
        // The altar or the judge's hall stands just off the plaza, in the widest gap between the roads.
        float fb = Wrap(WidestGap(gates, out _) + Pi);
        Vector2 Lb(float x, float z) => Rot2(new Vector2(x, z), fb);

        // Scorched or ashen ground, cracked through with light.
        Disc(m, s.At(Vector2.Zero, 0.04f), CirclePoly(28f, 20, 0.12f, s.R), ground);
        for (int i = 0; i < 14; i++)
        {
            float a = s.F() * Tau;
            Vector2 p = Dir(a) * s.F(10f, 13f);
            for (int k = 0; k < 4; k++)
            {
                Vector2 q = p + Dir(a + s.F(-0.5f, 0.5f)) * s.F(2.5f, 4.5f);
                if (q.Length() > 27f)
                    break;
                Strip(s, p, q, s.F(0.15f, 0.35f), 0.07f, k == 0 ? glowHot : glow);
                p = q;
            }
        }

        if (demon)
        {
            // A lava lake in the middle with crust floes, an altar of black stone at its far side.
            var lake = CirclePoly(plaza - 3.5f, 14, 0.25f, s.R);
            Disc(m, s.At(Vector2.Zero, 0.1f), lake, Lava, 1f, 0.05f);
            Disc(m, s.At(Vector2.Zero, 0.12f), CirclePoly(4f, 9, 0.3f, s.R), LavaHot, 1f, 0.08f);
            for (int i = 0; i < lake.Count; i++)
                if (NearestGate(gates, Face(lake[i])) > 0.45f)
                    m.Blob(s.At(lake[i] * 1.05f, 0.1f), new Vector3(1.4f, 0.6f, 1.2f) * s.F(0.8f, 1.3f), rock, s.R.Next(), 0.35f, flatBottom: -0.3f);
            for (int i = 0; i < 5; i++)
                m.Blob(s.At(Dir(s.F() * Tau) * s.F(1.5f, plaza - 5f), 0.1f), new Vector3(0.9f, 0.2f, 0.7f), Obsidian, s.R.Next(), 0.3f);
            Vector2 alt = Lb(0, -(plaza + 4.5f));
            if (plan.TryTake(alt, fb, 9f, 7f, 0.3f))
            {
                m.Box(s.At(alt, -0.3f), new Vector3(8f, 1.5f, 6f), Basalt, fb, Obsidian);
                m.Box(s.At(alt, 1.2f), new Vector3(3.2f, 1.1f, 1.6f), Obsidian, fb);
                m.Blob(s.At(alt, 2.9f), new Vector3(0.6f, 0.55f, 0.65f), BoneWhite, 7, 0.15f);
                foreach (float sx in new[] { -1f, 1f })
                    Horn(m, s.At(alt + Lb(sx * 3.4f, -1.5f), 1.2f), V3(Lb(-sx, 0.3f)), 7f, 0.7f, Obsidian, glow);
            }
        }
        else
        {
            // The river of forgetting round a black island, the bridge over it, the judge's hall.
            var inner = CirclePoly(plaza - 0.5f, 18, 0.05f, s.R);
            var outer = inner.Select(q => q * 1.35f).ToList();
            for (int i = 0; i < inner.Count; i++)
            {
                int j = (i + 1) % inner.Count;
                m.QuadFacing(s.At(inner[i], 0.08f), s.At(inner[j], 0.08f), s.At(outer[j], 0.08f), s.At(outer[i], 0.08f), Vector3.Up, Palette.Hex(0x1a2a3a), 0.05f, 0.25f);
            }
            for (int i = 0; i < 10; i++)
                Mote(m, s.At(Dir(s.F() * Tau) * s.F(plaza, plaza + 3f), s.F(0.5f, 2f)), 0.15f, GhostFire);
            foreach (float b in gates)
            {
                // A low slab bridge over the river on every road, kerbed both sides.
                Vector2 u = Dir(b);
                float r0 = plaza - 1.2f, r1 = plaza * 1.35f + 0.6f;
                for (int k = 0; k < 5; k++)
                {
                    float t = r0 + (k + 0.5f) * (r1 - r0) / 5, hgt = 0.14f + MathF.Sin(Pi * (k + 0.5f) / 5) * 0.28f;
                    m.Box(s.At(u * t, -0.2f), new Vector3(5.6f * W, hgt + 0.2f, (r1 - r0) / 5 + 0.05f), rock.Lightened(0.08f), Face(u));
                }
                foreach (float sx in new[] { -1f, 1f })
                    m.Box(s.At(u * ((r0 + r1) / 2) + new Vector2(u.Y, -u.X) * (sx * 2.95f * W), 0.3f), new Vector3(0.25f, 0.7f, r1 - r0), rock.Lightened(0.15f), Face(u));
            }
            Vector2 hall = Lb(0, -(plaza * 1.35f + 4.6f));
            if (plan.TryTake(hall, fb, 10.5f, 7f, 0.3f))
            {
                Hall(m, s.At(hall), fb, 9f, 5.5f, 3.6f, RoofKind.Hip, Palette.Hex(0x1e2024), 0.8f, wall: Palette.Hex(0x3a2a2e), seg: 5);
                foreach (float sx in new[] { -1f, 1f })
                    HangLantern(m, s.At(hall + Lb(sx * 2.4f, 3f), 3.2f), Palette.Hex(0xe8f8f0));
            }
        }

        // The gate on each road: horned spires with a sheet of fire between, or a black arch hung with pale lanterns.
        for (int i = 0; i < gates.Count; i++)
        {
            Vector2 g = Dir(gates[i]) * 26.5f;
            float rot = Face(Dir(gates[i]));
            float w = (i == fi ? 9f : 8f) * W;
            if (demon)
            {
                foreach (float sx in new[] { -1f, 1f })
                {
                    Vector3 foot = s.At(g + Rot2(new(sx * w / 2, 0), rot), -0.5f);
                    m.Prism(foot, 1.4f, 1.0f, 1.6f, 5, Basalt);
                    Horn(m, foot + new Vector3(0, 1.4f, 0), V3(Rot2(new(-sx, 0), rot)), i == fi ? 12f : 8f, 0.9f, Obsidian, glow);
                }
                if (i == fi)
                {
                    float hh = 9f;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 a = s.At(g + Rot2(new(-w / 2 + 1f, 0), rot), 2.2f + k * hh / 4), b = s.At(g + Rot2(new(w / 2 - 1f, 0), rot), 2.2f + k * hh / 4);
                        Vector3 up = new(0, hh / 4, 0);
                        Color c = k == 0 ? LavaHot : Lava.Darkened(k * 0.12f);
                        m.QuadFacing(a, b, b + up, a + up, V3(Dir(gates[i])), c, 0.4f, 1f - k * 0.15f);
                        m.QuadFacing(a, b, b + up, a + up, -V3(Dir(gates[i])), c, 0.4f, 1f - k * 0.15f);
                    }
                    m.Blob(s.At(g, 11.5f), new Vector3(1.1f, 1.0f, 1.2f), BoneWhite, 31, 0.15f);
                }
            }
            else
            {
                float pw = i == fi ? 18.6f : 6.4f;
                GrandPaifang(m, s.At(g), rot, pw, i == fi ? 8f : 6.5f, Palette.Hex(0x2a2a30), Palette.Hex(0x1e2024), i == fi ? 3 : 1);
                foreach (float sx in new[] { -1f, 1f })
                {
                    m.Prism(s.At(g + Rot2(new(sx * (pw * W / 2 + 1.6f), 1.5f), rot)), 0.1f, 0.08f, 4f, 4, Timber);
                    HangLantern(m, s.At(g + Rot2(new(sx * (pw * W / 2 + 1.6f), 1.5f), rot), 3.2f), Palette.Hex(0xe8f8f0));
                }
            }
        }

        // A jagged ring of black spikes round the edge, open at the roads.
        for (int i = 0; i < 34; i++)
        {
            float a = Tau * i / 34 + s.F(-0.05f, 0.05f);
            if (NearestGate(gates, a) < 0.22f)
                continue;
            Vector2 q = Dir(a) * s.F(24f, 29f);
            float h = s.F(3f, 8f);
            m.Cone(s.At(q, s.G(q) - 0.5f), s.F(0.9f, 1.6f), h, 5, rock.Darkened(s.F() * 0.15f), twist: s.F() * Tau);
            if (demon && s.Chance(0.35))
                m.Cone(s.At(q, s.G(q) - 0.5f + h * 0.75f), 0.35f, h * 0.3f, 4, glow);
        }
        // Bones, banners and fires (demon); dead trees and ghost lights (netherworld).
        for (int tries = 0, n = 0; tries < 60 && n < 14; tries++)
        {
            Vector2 q = Dir(s.F() * Tau) * s.F(10f, 23f);
            if (!plan.TryCircle(q, 1.6f))
                continue;
            n++;
            int pick = n % 4;
            if (pick == 0)
                Tree(s, q, Flora3D.K.Bones, s.F(1f, 1.6f), 0);
            else if (pick == 1)
            {
                if (demon)
                {
                    m.Prism(s.At(q), 0.1f, 0.08f, 7f, 4, Char);
                    Vector3 t = s.At(q, 6.8f);
                    m.QuadFacing(t, t + new Vector3(1.8f, -0.2f, 0), t + new Vector3(1.6f, -3.6f, 0), t + new Vector3(0, -3.0f, 0), Vector3.Back, Palette.Hex(0x5a1a1a), 0.6f);
                    m.QuadFacing(t, t + new Vector3(1.8f, -0.2f, 0), t + new Vector3(1.6f, -3.6f, 0), t + new Vector3(0, -3.0f, 0), Vector3.Forward, Palette.Hex(0x2a1414), 0.6f);
                    m.TriFacing(t + new Vector3(0, -3.0f, 0), t + new Vector3(1.6f, -3.6f, 0), t + new Vector3(0.6f, -4.4f, 0), Vector3.Back, Palette.Hex(0x5a1a1a), 0.6f);
                }
                else
                    Tree(s, q, s.Chance(0.5) ? Flora3D.K.DeadTree : Flora3D.K.DeadTreeB, s.F(0.7f, 1.0f), 0);
            }
            else if (pick == 2)
            {
                m.Prism(s.At(q), 0.5f, 0.7f, 1.0f, 6, Bronze.Darkened(0.4f));
                m.Cone(s.At(q, 1.0f), 0.55f, 1.3f, 5, glowHot, 0.4f);
                m.Cone(s.At(q, 1.0f), 0.35f, 2.0f, 4, glow, 0.6f);
            }
            else
                for (int k = 0; k < 3; k++)
                    Mote(m, s.At(q + Dir(s.F() * Tau) * s.F(0, 1.5f), s.F(1.2f, 3.5f)), 0.18f, demon ? Ember : GhostFire);
        }
    }

    /// <summary>A curved horn or spire: tapering segments bending toward <paramref name="lean"/> as they rise.</summary>
    private static void Horn(Mesh3D m, Vector3 foot, Vector3 lean, float h, float r, Color col, Color glow)
    {
        lean = lean.Normalized();
        int n = 6;
        Vector3 p = foot;
        for (int k = 0; k < n; k++)
        {
            float t = (k + 1) / (float)n;
            Vector3 q = foot + new Vector3(0, h * t, 0) + lean * (h * 0.35f * t * t);
            float r0 = r * (1 - k / (float)n), r1 = r * (1 - t) + 0.05f;
            Log(m, p, q, (r0 + r1) / 2, 5, k == n - 1 ? glow : col, k == n - 1 ? 1f : 0f);
            p = q;
        }
    }
}
