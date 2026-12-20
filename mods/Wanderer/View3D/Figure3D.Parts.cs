using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// The cultivator's pieces, one mesh per joint, each built in its joint's own frame (pivot at the origin, the limb
/// hanging down -y, facing +z). Pure arrays: <see cref="Build"/> runs anywhere, the node tree is made in the constructor.
/// </summary>
internal sealed partial class Figure3D
{
    internal enum J { Pelvis, Chest, Head, ArmL, ForeL, SleeveL, ArmR, ForeR, SleeveR, ThighL, ShinL, FootL, ThighR, ShinR, FootR, SkirtF, SkirtB, Sash, Sword, Count }

    /// <summary>Each joint's parent (-1: the root). Parents come before their children.</summary>
    internal static readonly int[] Parent = { -1, 0, 1, 1, 3, 4, 1, 6, 7, 0, 9, 10, 0, 12, 13, 0, 0, 0, -1 };

    private readonly struct Pal
    {
        public readonly Color Skin, Hair, Robe, RobeIn, Trim, Sash, Inner, Trousers;
        public static readonly Color Boot = Palette.Hex(0x2c221a), Sole = Palette.Hex(0xcdc2ac), Eye = Palette.Hex(0x1e1714),
            Glint = Palette.Hex(0xf6f2ea), Lips = Palette.Hex(0xae6656), Sheath = Palette.Hex(0x3a2418), Grip = Palette.Hex(0x2a1c16),
            Fitting = Palette.Hex(0xc9a456), Tassel = Palette.Hex(0xa8262a), Jade = Palette.Hex(0x7fb89a), Lacquer = Palette.Hex(0x26201c),
            Leather = Palette.Hex(0x6a4a30), Blade = Palette.Hex(0xd2e6f0), Edge = Palette.Hex(0xf2fbff);

        public Pal(View.MapIcons.Look look)
        {
            Skin = look.Skin ?? Palette.Hex(0xe2c39c);
            Hair = look.Hair ?? Palette.Hex(0x1c1612);
            Robe = look.Robe;
            RobeIn = look.Robe.Darkened(0.45f);
            Trim = look.Trim;
            Sash = look.Trim.Darkened(0.32f).Lerp(look.Robe.Darkened(0.2f), 0.3f);
            Inner = Palette.Hex(0xe0d8c4);
            Trousers = Palette.Hex(0x3e3832).Lerp(look.Robe.Darkened(0.3f), 0.3f);
        }
    }

    /// <summary>Every joint's mesh and its rest position in its parent; <paramref name="scale"/> for the pelvis (and so the whole body).</summary>
    internal static Mesh3D[] Build(View.MapIcons.Look look, out Vector3[] rest, out float scale)
    {
        bool fem = look.Female;
        var c = new Pal(look);
        scale = fem ? 0.96f : 1f;
        var p = new Mesh3D[(int)J.Count];
        for (int i = 0; i < p.Length; i++)
            p[i] = new Mesh3D();
        float sh = fem ? 0.162f : 0.178f;

        rest = new Vector3[(int)J.Count];
        rest[(int)J.Pelvis] = new Vector3(0, 0.95f * scale, 0);
        rest[(int)J.Chest] = new Vector3(0, 0.08f, 0);
        rest[(int)J.Head] = new Vector3(0, 0.47f, 0.005f);
        rest[(int)J.ArmL] = new Vector3(sh, 0.385f, 0);
        rest[(int)J.ArmR] = new Vector3(-sh, 0.385f, 0);
        rest[(int)J.ForeL] = rest[(int)J.ForeR] = new Vector3(0, -0.28f, 0);
        rest[(int)J.SleeveL] = rest[(int)J.SleeveR] = new Vector3(0, -0.10f, -0.05f);
        rest[(int)J.ThighL] = new Vector3(0.09f, -0.05f, 0);
        rest[(int)J.ThighR] = new Vector3(-0.09f, -0.05f, 0);
        rest[(int)J.ShinL] = rest[(int)J.ShinR] = new Vector3(0, -0.42f, 0);
        rest[(int)J.FootL] = rest[(int)J.FootR] = new Vector3(0, -0.40f, 0);
        rest[(int)J.SkirtF] = rest[(int)J.SkirtB] = new Vector3(0, -0.03f, 0);
        rest[(int)J.Sash] = new Vector3(0.05f, 0.04f, 0.145f);

        float hx = fem ? 1.06f : 1f;
        Hips(p[(int)J.Pelvis], c, hx);
        Skirt(p[(int)J.SkirtF], c, hx, fem, front: true);
        Skirt(p[(int)J.SkirtB], c, hx, fem, front: false);
        Chest(p[(int)J.Chest], c, fem);
        Head(p[(int)J.Head], c, fem);
        UpperArm(p[(int)J.ArmL], c, 1);
        UpperArm(p[(int)J.ArmR], c, -1);
        Forearm(p[(int)J.ForeL], c, 1);
        Forearm(p[(int)J.ForeR], c, -1);
        SleeveBag(p[(int)J.SleeveL], c);
        SleeveBag(p[(int)J.SleeveR], c);
        Thigh(p[(int)J.ThighL], c);
        Thigh(p[(int)J.ThighR], c);
        Shin(p[(int)J.ShinL], c);
        Shin(p[(int)J.ShinR], c);
        Foot(p[(int)J.FootL]);
        Foot(p[(int)J.FootR]);
        SashEnds(p[(int)J.Sash], c);
        FlyingSword(p[(int)J.Sword]);
        return p;
    }

    // ---------------------------------------------------------------- the body

    /// <summary>Pelvis: the robe over the hips, the wide sash with its cords and knot, the pouch at the right hip.</summary>
    private static void Hips(Mesh3D m, Pal c, float hx)
    {
        Loft(m, new[]
        {
            Ring(-0.05f, 0.175f * hx, 0.128f, 8, twist: 0.5f),
            Ring(0.02f, 0.165f * hx, 0.12f, 8, twist: 0.5f),
            Ring(0.10f, 0.14f, 0.104f, 8, twist: 0.5f),
        }, (b, i) => c.Robe, capStart: c.RobeIn);

        // The sash: the broad band with a cord of trim along its top, closed against the hips below and the waist above.
        Color sashDark = c.Sash.Darkened(0.2f);
        Loft(m, new[]
        {
            Ring(0.008f, 0.166f * hx, 0.121f, 8, twist: 0.5f),
            Ring(0.008f, 0.180f * hx, 0.132f, 8, twist: 0.5f),
            Ring(0.096f, 0.157f * hx, 0.117f, 8, twist: 0.5f),
            Ring(0.118f, 0.155f * hx, 0.115f, 8, twist: 0.5f),
            Ring(0.118f, 0.138f, 0.102f, 8, twist: 0.5f),
        }, (b, i) => b switch { 0 or 3 => sashDark, 2 => c.Trim.Darkened(0.08f), _ => i % 2 == 0 ? c.Sash : c.Sash.Darkened(0.04f) });
        // The knot at the front, a little to the left, bound with a turn of trim.
        Block(m, new Vector3(0.05f, 0.025f, 0.13f), new Vector3(0.05f, 0.105f, 0.13f), Vector3.Right, 0.058f, 0.036f, 0.05f, 0.03f, c.Sash.Lightened(0.05f));
        Block(m, new Vector3(0.05f, 0.055f, 0.134f), new Vector3(0.05f, 0.072f, 0.134f), Vector3.Right, 0.062f, 0.04f, 0.062f, 0.04f, c.Trim);

        // A leather pouch hung from the sash at the right hip, its flap and drawstring.
        Vector3 n = new Vector3(-0.72f, 0, 0.69f), side = new Vector3(0.69f, 0, 0.72f);
        Vector3 top = new Vector3(-0.15f, 0.0f, 0.095f) + n * 0.012f;
        Block(m, top, top + new Vector3(0, -0.105f, 0) + n * 0.006f, side, 0.068f, 0.04f, 0.078f, 0.044f, Pal.Leather);
        Block(m, top + new Vector3(0, 0.004f, 0), top + new Vector3(0, -0.036f, 0) + n * 0.004f, side, 0.074f, 0.046f, 0.08f, 0.05f, Pal.Leather.Darkened(0.3f));
    }

    /// <summary>
    /// One half of the outer robe's skirt, front or back, hung from the hips: split at the sides so the legs show as they
    /// stride, hemmed with trim, the inner robe's hem just showing below and the dark inside of the cloth seen in the split.
    /// </summary>
    private static void Skirt(Mesh3D m, Pal c, float hx, bool fem, bool front)
    {
        float len = fem ? 0.70f : 0.62f;
        float[] ys = { 0f, -len * 0.48f, -len * 0.91f, -len };
        float[] rx = { 0.172f, 0.218f, 0.25f, 0.255f }, rz = { 0.127f, 0.167f, 0.197f, 0.203f };
        const int cols = 5;
        float a0 = front ? -98f : 82f, a1 = front ? 98f : 278f, k = front ? 1f : 0.985f;
        Vector3 P(int r, float deg, float grow = 1f)
        {
            float a = Mathf.DegToRad(deg);
            return new Vector3(MathF.Sin(a) * rx[r] * hx * k * grow, ys[r], MathF.Cos(a) * rz[r] * k * grow);
        }
        static Vector3 Out(Vector3 q) => new(q.X, 0, q.Z);

        for (int r = 0; r < ys.Length - 1; r++)
        {
            Color outside = r == ys.Length - 2 ? c.Trim.Darkened(0.06f) : c.Robe.Darkened(0.03f * r);
            for (int i = 0; i < cols; i++)
            {
                float d0 = Mathf.Lerp(a0, a1, i / (float)cols), d1 = Mathf.Lerp(a0, a1, (i + 1) / (float)cols);
                Vector3 p0 = P(r, d0), p1 = P(r, d1), q1 = P(r + 1, d1), q0 = P(r + 1, d0);
                Vector3 o = Out((p0 + p1 + q0 + q1) * 0.25f);
                m.QuadFacing(p0, p1, q1, q0, o, i % 2 == 0 ? outside : outside.Darkened(0.04f));
                m.QuadFacing(p0, p1, q1, q0, -o, c.RobeIn.Darkened(0.06f * r));
            }
        }
        // The inner robe's hem, a finger's width below the outer one.
        for (int i = 0; i < cols; i++)
        {
            float d0 = Mathf.Lerp(a0, a1, i / (float)cols), d1 = Mathf.Lerp(a0, a1, (i + 1) / (float)cols);
            Vector3 p0 = P(2, d0, 0.95f), p1 = P(2, d1, 0.95f);
            Vector3 drop = new(0, -len * 0.04f - 0.025f, 0);
            Vector3 q0 = P(3, d0, 0.95f) + drop, q1 = P(3, d1, 0.95f) + drop;
            m.QuadFacing(p0, p1, q1, q0, Out(p0 + q1), c.Inner.Darkened(0.08f));
            m.QuadFacing(p0, p1, q1, q0, -Out(p0 + q1), c.Inner.Darkened(0.4f));
        }
        // The front edge of the overlapping panel, carried on down from the collar.
        if (front)
            for (int r = 0; r < ys.Length - 2; r++)
            {
                Vector3 p0 = P(r, -40f, 1.008f), p1 = P(r, -35f, 1.008f), q1 = P(r + 1, -35f, 1.008f), q0 = P(r + 1, -40f, 1.008f);
                m.QuadFacing(p0, p1, q1, q0, Out(p0 + q1), c.Trim);
            }
    }

    private static readonly float[][] TorsoM =
    {
        new[] { -0.04f, 0.135f, 0.100f, 0f }, new[] { 0.08f, 0.148f, 0.108f, 0f }, new[] { 0.20f, 0.168f, 0.122f, 0.012f },
        new[] { 0.30f, 0.180f, 0.118f, 0.008f }, new[] { 0.365f, 0.165f, 0.100f, 0f }, new[] { 0.405f, 0.095f, 0.072f, 0f },
    };

    private static readonly float[][] TorsoF =
    {
        new[] { -0.04f, 0.126f, 0.098f, 0f }, new[] { 0.08f, 0.134f, 0.104f, 0.004f }, new[] { 0.20f, 0.152f, 0.128f, 0.022f },
        new[] { 0.29f, 0.162f, 0.12f, 0.012f }, new[] { 0.355f, 0.150f, 0.098f, 0f }, new[] { 0.395f, 0.088f, 0.070f, 0f },
    };

    /// <summary>Chest: the torso in the outer robe, the crossed collar (left over right) over the white inner robe, the neck, and the sword on the back.</summary>
    private static void Chest(Mesh3D m, Pal c, bool fem)
    {
        float[][] t = fem ? TorsoF : TorsoM;
        var rings = new Vector3[t.Length][];
        for (int r = 0; r < t.Length; r++)
            rings[r] = Ring(t[r][0], t[r][1], t[r][2], 8, 0, t[r][3], 0.5f);
        Loft(m, rings, (b, i) => (i % 4 == 2 || i % 4 == 3) && b < 3 ? c.Robe.Darkened(0.02f) : c.Robe);

        // Neck, and the standing collar round it with the inner robe's white showing at its lip.
        Loft(m, new[] { Ring(0.36f, 0.046f, 0.044f, 6), Ring(0.53f, 0.042f, 0.042f, 6, 0, 0.005f) }, (b, i) => c.Skin.Darkened(0.06f));
        float ny = fem ? 0.375f : 0.385f;
        Loft(m, new[] { Ring(ny, 0.088f, 0.075f, 8, twist: 0.5f), Ring(ny + 0.045f, 0.066f, 0.06f, 8, 0, 0.004f, 0.5f), Ring(ny + 0.045f, 0.049f, 0.047f, 8, 0, 0.004f, 0.5f) },
            (b, i) => b == 0 ? c.Trim : c.Inner);

        // The crossed collar on the chest: the white of the inner robe in the V, the right lapel's edge under it,
        // the left lapel's edge lying over, running from the left of the neck down to the right of the waist.
        float top = ny + 0.02f;
        SurfTri(m, rings, new Vector2(-0.056f, top), new Vector2(0.056f, top), new Vector2(0.008f, 0.30f), c.Inner, 0.005f);
        SurfStrip(m, rings, new[] { new Vector2(-0.056f, top), new Vector2(-0.025f, 0.35f), new Vector2(0.012f, 0.295f) }, new Vector2(-1, -0.3f), 0.028f, c.Trim.Darkened(0.1f), 0.007f);
        SurfStrip(m, rings, new[] { new Vector2(0.056f, top), new Vector2(0.02f, 0.33f), new Vector2(-0.03f, 0.24f), new Vector2(-0.075f, 0.14f), new Vector2(-0.10f, 0.06f), new Vector2(-0.11f, -0.02f) },
            new Vector2(1, 0), 0.034f, c.Trim, 0.009f);

        // The sword on the back, the hilt over the right shoulder: sheath, fittings, guard, wrapped grip, pommel, tassel.
        Vector3 H = new(-0.12f, 0.40f, -0.132f), T = new(0.15f, -0.10f, -0.132f);
        Vector3 d = (H - T).Normalized(), side = d.Cross(Vector3.Back);
        Block(m, T, H, side, 0.032f, 0.022f, 0.046f, 0.026f, Pal.Sheath);
        Block(m, T - d * 0.012f, T + d * 0.045f, side, 0.038f, 0.026f, 0.04f, 0.028f, Pal.Fitting, openA: false);
        Block(m, H - d * 0.03f, H + d * 0.018f, side, 0.05f, 0.03f, 0.1f, 0.04f, Pal.Fitting);
        Vector3 pm = H + d * 0.17f;
        Block(m, H + d * 0.018f, pm, side, 0.028f, 0.025f, 0.036f, 0.028f, Pal.Grip, openA: true);
        Block(m, pm - d * 0.01f, pm + new Vector3(-0.02f, -0.14f, -0.025f), Vector3.Right, 0.008f, 0.008f, 0.026f, 0.014f, Pal.Tassel, openA: true);
    }

    private static readonly float[][] HeadM =
    {
        new[] { -0.01f, 0.028f, 0.022f, 0.075f }, new[] { 0.03f, 0.062f, 0.060f, 0.035f }, new[] { 0.075f, 0.080f, 0.085f, 0.018f },
        new[] { 0.12f, 0.088f, 0.095f, 0.010f }, new[] { 0.17f, 0.088f, 0.097f, 0f }, new[] { 0.215f, 0.068f, 0.080f, -0.008f },
    };

    private static readonly float[][] HeadF =
    {
        new[] { -0.002f, 0.024f, 0.02f, 0.07f }, new[] { 0.035f, 0.056f, 0.056f, 0.033f }, new[] { 0.078f, 0.077f, 0.083f, 0.017f },
        new[] { 0.12f, 0.085f, 0.093f, 0.010f }, new[] { 0.17f, 0.086f, 0.095f, 0f }, new[] { 0.213f, 0.066f, 0.078f, -0.008f },
    };

    /// <summary>The head's shape (rx, rz, cz) at height <paramref name="y"/>.</summary>
    private static (float rx, float rz, float cz) HeadAt(float[][] h, float y)
    {
        if (y <= h[0][0])
            return (h[0][1], h[0][2], h[0][3]);
        for (int r = 0; r < h.Length - 1; r++)
            if (y <= h[r + 1][0])
            {
                float k = (y - h[r][0]) / (h[r + 1][0] - h[r][0]);
                return (Mathf.Lerp(h[r][1], h[r + 1][1], k), Mathf.Lerp(h[r][2], h[r + 1][2], k), Mathf.Lerp(h[r][3], h[r + 1][3], k));
            }
        float[] l = h[^1];
        return (l[1], l[2], l[3]);
    }

    /// <summary>Head: jaw and chin, nose, eyes with a glint, brows, ears; hair swept up into a topknot under a guan with a pin, or half up in a bun with the rest falling down her back.</summary>
    private static void Head(Mesh3D m, Pal c, bool fem)
    {
        float[][] h = fem ? HeadF : HeadM;
        const int n = 10;
        var rings = new Vector3[h.Length][];
        for (int r = 0; r < h.Length; r++)
            rings[r] = Ring(h[r][0], h[r][1], h[r][2], n, 0, h[r][3]);
        Loft(m, rings, (b, i) => b == 0 ? c.Skin.Darkened(0.08f) : c.Skin);

        Vector3 S(float x, float y, float off) => new(x, y, FrontZ(rings, x, y) + off);
        // Nose.
        float nw = fem ? 0.011f : 0.013f;
        Vector3 nt = S(0, 0.118f, 0), nl = S(-nw, 0.085f, 0), nr = S(nw, 0.085f, 0), tip = S(0, 0.088f, fem ? 0.014f : 0.018f);
        m.TriFacing(nt, nl, tip, new Vector3(-1, 0, 1), c.Skin.Darkened(0.05f));
        m.TriFacing(nt, tip, nr, new Vector3(1, 0, 1), c.Skin);
        m.TriFacing(nl, nr, tip, new Vector3(0, -1, 0.6f), c.Skin.Darkened(0.16f));
        // Mouth.
        float lip = fem ? 0.008f : 0.005f;
        m.QuadFacing(S(-0.018f, 0.053f, 0.003f), S(0.018f, 0.053f, 0.003f), S(0.016f, 0.053f + lip, 0.003f), S(-0.016f, 0.053f + lip, 0.003f), Vector3.Back,
            fem ? Pal.Lips : Pal.Lips.Lerp(c.Skin, 0.4f));
        for (int sx = -1; sx <= 1; sx += 2)
        {
            Vector3 face = new(sx * 0.35f, 0, 1);
            // Eyes, dark with a glint; brows above (finer for a woman), and the ears.
            float eh = fem ? 0.015f : 0.013f;
            m.QuadFacing(S(sx * 0.020f, 0.111f, 0.0035f), S(sx * 0.050f, 0.115f, 0.0035f), S(sx * 0.048f, 0.114f + eh, 0.0035f), S(sx * 0.021f, 0.111f + eh, 0.0035f), face, Pal.Eye);
            m.QuadFacing(S(sx * 0.031f, 0.119f, 0.0055f), S(sx * 0.038f, 0.119f, 0.0055f), S(sx * 0.038f, 0.125f, 0.0055f), S(sx * 0.031f, 0.125f, 0.0055f), face, Pal.Glint);
            // Brows: level and strong for a man, finer and arched for a woman.
            if (fem)
                m.QuadFacing(S(sx * 0.017f, 0.141f, 0.004f), S(sx * 0.056f, 0.143f, 0.004f), S(sx * 0.054f, 0.148f, 0.004f), S(sx * 0.02f, 0.147f, 0.004f), face, c.Hair);
            else
            {
                m.QuadFacing(S(sx * 0.016f, 0.139f, 0.004f), S(sx * 0.058f, 0.145f, 0.004f), S(sx * 0.057f, 0.153f, 0.004f), S(sx * 0.017f, 0.148f, 0.004f), face, c.Hair);
                Block(m, new Vector3(sx * 0.083f, 0.088f, 0.01f), new Vector3(sx * 0.085f, 0.132f, 0.0f), Vector3.Back, 0.024f, 0.016f, 0.03f, 0.012f, c.Skin.Darkened(0.06f));
            }
        }

        // The hair: a shell over the skull from the hairline back, turned in at its edge so it sits on the head.
        float Line(float a) => fem
            ? 0.0775f + 0.075f * MathF.Cos(a) + 0.0175f * MathF.Cos(2 * a)
            : 0.11825f + 0.0665f * MathF.Cos(a) - 0.00675f * MathF.Cos(2 * a);
        Vector3[] HairRing(Func<float, float> yf, float grow)
        {
            var ring = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Tau * i / n, y = yf(a);
                var (hrx, hrz, hcz) = HeadAt(h, y);
                ring[i] = new Vector3(MathF.Sin(a) * hrx * grow, y, hcz + MathF.Cos(a) * hrz * grow);
            }
            return ring;
        }
        Color hairLit = c.Hair.Lightened(0.07f);
        Loft(m, new[]
        {
            HairRing(a => Line(a) - 0.004f, 0.985f),
            HairRing(Line, 1.08f),
            HairRing(a => Mathf.Lerp(Line(a), 0.195f, 0.34f), 1.10f),
            HairRing(a => Mathf.Lerp(Line(a), 0.195f, 0.67f), 1.11f),
            HairRing(_ => 0.2f, 1.10f),
            Ring(0.238f, 0.064f, 0.074f, n, 0, -0.012f),
            Ring(0.258f, 0.024f, 0.028f, n, 0, -0.014f),
        }, (b, i) => b == 0 ? c.Hair.Darkened(0.25f) : b >= 2 ? hairLit : (i % 2 == 0 ? c.Hair : c.Hair.Lightened(0.03f)), capEnd: hairLit.Lightened(0.03f));

        if (!fem)
        {
            // Loose strands at the temples.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Block(m, new Vector3(sx * 0.068f, 0.175f, 0.074f), new Vector3(sx * 0.09f, 0.06f, 0.068f), Vector3.Right, 0.02f, 0.012f, 0.006f, 0.006f, c.Hair, openA: true);
            }
            // The topknot in a black lacquered guan, a gold pin through both.
            m.Blob(new Vector3(0, 0.272f, -0.025f), new Vector3(0.042f, 0.048f, 0.042f), c.Hair, 5, 0.05f);
            Loft(m, new[] { Ring(0.248f, 0.036f, 0.042f, 6, 0, -0.025f, 0.5f), Ring(0.29f, 0.042f, 0.048f, 6, 0, -0.025f, 0.5f), Ring(0.3f, 0.032f, 0.038f, 6, 0, -0.025f, 0.5f) },
                (b, i) => b == 0 ? Pal.Lacquer : c.Trim.Darkened(0.1f));
            Block(m, new Vector3(-0.082f, 0.28f, -0.025f), new Vector3(0.082f, 0.28f, -0.025f), Vector3.Up, 0.009f, 0.009f, 0.009f, 0.009f, Pal.Fitting.Lightened(0.08f));
        }
        else
        {
            // Half up: a bun high at the back with a second loop over it, a gold pin with a jade flower and a dangle.
            m.Blob(new Vector3(0, 0.212f, -0.088f), new Vector3(0.058f, 0.05f, 0.045f), c.Hair, 9, 0.05f);
            m.Blob(new Vector3(0, 0.255f, -0.062f), new Vector3(0.04f, 0.034f, 0.034f), hairLit, 4, 0.05f);
            Block(m, new Vector3(-0.075f, 0.232f, -0.075f), new Vector3(0.085f, 0.25f, -0.092f), Vector3.Up, 0.008f, 0.008f, 0.008f, 0.008f, Pal.Fitting.Lightened(0.08f));
            m.Blob(new Vector3(0.074f, 0.252f, -0.082f), new Vector3(0.022f, 0.02f, 0.018f), Pal.Jade, 3, 0.1f);
            Block(m, new Vector3(0.086f, 0.248f, -0.09f), new Vector3(0.09f, 0.18f, -0.094f), Vector3.Right, 0.004f, 0.004f, 0.012f, 0.012f, Pal.Jade, openA: true);

            // The rest falling down her back, clear of the sword.
            Loft(m, new[]
            {
                Ring(0.14f, 0.085f, 0.06f, 6, 0, -0.035f, 0.5f), Ring(0.03f, 0.088f, 0.05f, 6, 0, -0.09f, 0.5f),
                Ring(-0.10f, 0.094f, 0.04f, 6, 0, -0.175f, 0.5f), Ring(-0.28f, 0.092f, 0.034f, 6, 0, -0.205f, 0.5f),
                Ring(-0.46f, 0.08f, 0.028f, 6, 0, -0.205f, 0.5f), Ring(-0.56f, 0.03f, 0.015f, 6, 0, -0.2f, 0.5f),
            }, (b, i) => i % 2 == 0 ? c.Hair : c.Hair.Lightened(0.04f), capEnd: c.Hair.Darkened(0.1f));
            // Locks at each side of her face, down over the collar.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Block(m, new Vector3(sx * 0.075f, 0.16f, 0.06f), new Vector3(sx * 0.088f, -0.04f, 0.072f), Vector3.Right, 0.034f, 0.018f, 0.014f, 0.01f, c.Hair, openA: true);
            }
        }
    }

    // ---------------------------------------------------------------- arms

    /// <summary>The upper arm in the outer robe's sleeve, with the rounded shoulder.</summary>
    private static void UpperArm(Mesh3D m, Pal c, int sx)
    {
        Loft(m, new[]
        {
            Ring(0.05f, 0.04f, 0.044f, 6, sx * -0.015f, 0, 0.5f), Ring(-0.015f, 0.07f, 0.074f, 6, 0, 0, 0.5f), Ring(-0.30f, 0.066f, 0.07f, 6, 0, 0, 0.5f),
        }, (b, i) => b == 0 ? c.Robe.Lightened(0.03f) : c.Robe.Darkened(0.02f), capStart: c.Robe.Lightened(0.05f));
    }

    /// <summary>The forearm: the sleeve widening to a trimmed cuff, dark inside, the inner robe's white cuff and the hand (a mitten and a thumb).</summary>
    private static void Forearm(Mesh3D m, Pal c, int sx)
    {
        Loft(m, new[]
        {
            Ring(0.04f, 0.072f, 0.074f, 8, twist: 0.5f),
            Ring(-0.10f, 0.092f, 0.10f, 8, 0, -0.01f, 0.5f),
            Ring(-0.205f, 0.108f, 0.12f, 8, 0, -0.02f, 0.5f),
            Ring(-0.235f, 0.112f, 0.125f, 8, 0, -0.02f, 0.5f),
        }, (b, i) => b == 2 ? c.Trim : i % 2 == 0 ? c.Robe.Lightened(0.03f) : c.Robe, capEnd: c.RobeIn, capEndDir: Vector3.Down);
        // The inner sleeve's white cuff, then the hand: a mitten with the fingers curled a little in, and a thumb.
        Loft(m, new[] { Ring(-0.2f, 0.042f, 0.044f, 4, 0, 0.005f, 0.5f), Ring(-0.25f, 0.044f, 0.046f, 4, 0, 0.005f, 0.5f) }, (b, i) => c.Inner);
        Block(m, new Vector3(0, -0.24f, 0.008f), new Vector3(sx * -0.012f, -0.338f, 0.008f), Vector3.Back, 0.064f, 0.03f, 0.056f, 0.022f, c.Skin, openA: true);
        Block(m, new Vector3(sx * -0.008f, -0.255f, 0.03f), new Vector3(sx * -0.016f, -0.298f, 0.05f), Vector3.Right, 0.02f, 0.02f, 0.015f, 0.017f, c.Skin.Darkened(0.04f), openA: true);
    }

    /// <summary>The wide sleeve's hanging fold, behind the hand, hemmed in trim. Its own joint so it lags the arm.</summary>
    private static void SleeveBag(Mesh3D m, Pal c)
    {
        Loft(m, new[]
        {
            Ring(0f, 0.055f, 0.06f, 6, 0, 0.02f, 0.5f),
            Ring(-0.12f, 0.058f, 0.08f, 6, 0, -0.04f, 0.5f),
            Ring(-0.26f, 0.05f, 0.075f, 6, 0, -0.08f, 0.5f),
            Ring(-0.30f, 0.04f, 0.064f, 6, 0, -0.085f, 0.5f),
        }, (b, i) => b == 2 ? c.Trim : i % 2 == 0 ? c.Robe : c.Robe.Darkened(0.05f), capEnd: c.RobeIn);
    }

    // ---------------------------------------------------------------- legs

    private static void Thigh(Mesh3D m, Pal c)
    {
        Loft(m, new[] { Ring(0.04f, 0.078f, 0.08f, 6), Ring(-0.2f, 0.072f, 0.076f, 6, 0, 0.005f), Ring(-0.43f, 0.056f, 0.058f, 6) },
            (b, i) => i % 2 == 0 ? c.Trousers : c.Trousers.Darkened(0.05f), capStart: c.Trousers);
    }

    /// <summary>The shin: the trouser leg tucked into a cloth boot with a turned-back top.</summary>
    private static void Shin(Mesh3D m, Pal c)
    {
        Loft(m, new[]
        {
            Ring(0.03f, 0.058f, 0.06f, 6), Ring(-0.15f, 0.054f, 0.057f, 6, 0, -0.005f),
            Ring(-0.19f, 0.06f, 0.063f, 6, 0, -0.005f), Ring(-0.40f, 0.047f, 0.05f, 6),
        }, (b, i) => b switch { 0 => i % 2 == 0 ? c.Trousers : c.Trousers.Darkened(0.05f), 1 => Pal.Boot.Lightened(0.12f), _ => Pal.Boot });
    }

    /// <summary>The foot from the ankle: a cloth boot on a pale sole.</summary>
    private static void Foot(Mesh3D m)
    {
        Hexa(m, new[]
        {
            new Vector3(-0.048f, -0.08f, -0.062f), new Vector3(0.048f, -0.08f, -0.062f), new Vector3(0.043f, -0.08f, 0.162f), new Vector3(-0.043f, -0.08f, 0.162f),
            new Vector3(-0.048f, -0.064f, -0.062f), new Vector3(0.048f, -0.064f, -0.062f), new Vector3(0.043f, -0.064f, 0.162f), new Vector3(-0.043f, -0.064f, 0.162f),
        }, Pal.Sole);
        Hexa(m, new[]
        {
            new Vector3(-0.046f, -0.064f, -0.056f), new Vector3(0.046f, -0.064f, -0.056f), new Vector3(0.04f, -0.064f, 0.152f), new Vector3(-0.04f, -0.064f, 0.152f),
            new Vector3(-0.044f, 0.012f, -0.05f), new Vector3(0.044f, 0.012f, -0.05f), new Vector3(0.028f, -0.032f, 0.11f), new Vector3(-0.028f, -0.032f, 0.11f),
        }, Pal.Boot);
    }

    // ---------------------------------------------------------------- hangings and the flying sword

    /// <summary>The sash's two hanging ends, trimmed at the tips, and the jade pendant on its red cord with a tassel.</summary>
    private static void SashEnds(Mesh3D m, Pal c)
    {
        Block(m, new Vector3(-0.012f, 0, 0), new Vector3(-0.025f, -0.30f, 0.012f), Vector3.Right, 0.046f, 0.012f, 0.052f, 0.01f, c.Sash);
        Block(m, new Vector3(-0.025f, -0.30f, 0.012f), new Vector3(-0.027f, -0.33f, 0.013f), Vector3.Right, 0.052f, 0.011f, 0.052f, 0.011f, c.Trim, openA: true);
        Block(m, new Vector3(0.016f, 0, -0.004f), new Vector3(0.03f, -0.24f, 0.006f), Vector3.Right, 0.04f, 0.011f, 0.044f, 0.01f, c.Sash.Darkened(0.08f));
        Block(m, new Vector3(0.03f, -0.24f, 0.006f), new Vector3(0.031f, -0.265f, 0.007f), Vector3.Right, 0.044f, 0.01f, 0.044f, 0.01f, c.Trim.Darkened(0.1f), openA: true);

        Vector3 jc = new(-0.115f, -0.18f, 0f);
        Block(m, new Vector3(-0.11f, -0.005f, -0.01f), jc + new Vector3(0, 0.026f, 0), Vector3.Right, 0.005f, 0.005f, 0.005f, 0.005f, Pal.Tassel.Darkened(0.2f), openA: true);
        var face0 = new Vector3[6];
        var face1 = new Vector3[6];
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * i / 6;
            face0[i] = jc + new Vector3(MathF.Sin(a) * 0.028f, MathF.Cos(a) * 0.028f, -0.007f);
            face1[i] = jc + new Vector3(MathF.Sin(a) * 0.028f, MathF.Cos(a) * 0.028f, 0.007f);
        }
        Loft(m, new[] { face0, face1 }, (b, i) => Pal.Jade.Darkened(0.08f), capStart: Pal.Jade.Darkened(0.15f), capEnd: Pal.Jade.Lightened(0.06f));
        Block(m, jc + new Vector3(0, -0.024f, 0), jc + new Vector3(0, -0.11f, 0.004f), Vector3.Right, 0.01f, 0.01f, 0.022f, 0.014f, Pal.Tassel, openA: true);
    }

    /// <summary>The flying sword under the feet, point forward: a glowing blade with a bright ridge, guard, grip, tassel.</summary>
    private static void FlyingSword(Mesh3D m)
    {
        const float y = -0.014f;
        Block(m, new Vector3(0, y, -0.42f), new Vector3(0, y, 0.58f), Vector3.Right, 0.17f, 0.024f, 0.14f, 0.02f, Pal.Blade, glow: 1f);
        Vector3 tip = new(0, y, 0.76f);
        Vector3[] e = { new(0.07f, y + 0.01f, 0.58f), new(-0.07f, y + 0.01f, 0.58f), new(-0.07f, y - 0.01f, 0.58f), new(0.07f, y - 0.01f, 0.58f) };
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = e[i], b = e[(i + 1) % 4];
            m.TriFacing(a, b, tip, ((a + b) * 0.5f - new Vector3(0, y, 0.58f)) + new Vector3(0, 0, 0.05f), i % 2 == 0 ? Pal.Blade.Lightened(0.08f) : Pal.Blade, 0, 1f);
        }
        Block(m, new Vector3(0, y + 0.012f, -0.4f), new Vector3(0, y + 0.012f, 0.6f), Vector3.Right, 0.018f, 0.006f, 0.012f, 0.006f, Pal.Edge, glow: 1f, openA: true);
        Block(m, new Vector3(0, y, -0.455f), new Vector3(0, y, -0.42f), Vector3.Right, 0.24f, 0.05f, 0.22f, 0.05f, Pal.Fitting);
        Block(m, new Vector3(0, y, -0.455f), new Vector3(0, y, -0.65f), Vector3.Right, 0.034f, 0.032f, 0.044f, 0.04f, Pal.Grip, openA: true);
        Block(m, new Vector3(0, y - 0.01f, -0.64f), new Vector3(0, y - 0.07f, -0.85f), Vector3.Right, 0.012f, 0.01f, 0.026f, 0.012f, Pal.Tassel, openA: true);
    }

    // ---------------------------------------------------------------- shaping helpers

    /// <summary>A ring of <paramref name="n"/> points round (cx, y, cz), the first at the front (+z), the next towards +x.</summary>
    private static Vector3[] Ring(float y, float rx, float rz, int n, float cx = 0f, float cz = 0f, float twist = 0f)
    {
        var r = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * (i + twist) / n;
            r[i] = new Vector3(cx + MathF.Sin(a) * rx, y, cz + MathF.Cos(a) * rz);
        }
        return r;
    }

    private static Vector3 Mid(Vector3[] r)
    {
        Vector3 s = Vector3.Zero;
        foreach (Vector3 q in r)
            s += q;
        return s / r.Length;
    }

    /// <summary>
    /// A skin through a run of rings (all of the same count). Which side is out is decided once for the whole run (the
    /// side most of it turns away from its axis), so a run can turn in on itself (a cuff's lip, its dark inside) and stay right.
    /// </summary>
    private static void Loft(Mesh3D m, Vector3[][] rings, Func<int, int, Color> col, Color? capStart = null, Color? capEnd = null, float glow = 0f,
        Vector3? capStartDir = null, Vector3? capEndDir = null)
    {
        int n = rings[0].Length, last = rings.Length - 1;
        var mid = new Vector3[rings.Length];
        for (int r = 0; r < rings.Length; r++)
            mid[r] = Mid(rings[r]);
        float sum = 0f;
        for (int b = 0; b < last; b++)
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = rings[b][i], p1 = rings[b][(i + 1) % n], q1 = rings[b + 1][(i + 1) % n], q0 = rings[b + 1][i];
                sum += (q1 - p0).Cross(q0 - p1).Dot((p0 + p1 + q0 + q1) * 0.25f - (mid[b] + mid[b + 1]) * 0.5f);
            }
        float sg = sum >= 0f ? 1f : -1f;
        for (int b = 0; b < last; b++)
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = rings[b][i], p1 = rings[b][(i + 1) % n], q1 = rings[b + 1][(i + 1) % n], q0 = rings[b + 1][i];
                m.QuadFacing(p0, p1, q1, q0, sg * (q1 - p0).Cross(q0 - p1), col(b, i), 0f, glow);
            }
        if (capStart is Color cs)
        {
            Vector3 d = capStartDir ?? (mid[0] - mid[1]);
            for (int i = 0; i < n; i++)
                m.TriFacing(mid[0], rings[0][i], rings[0][(i + 1) % n], d, cs, 0f, glow);
        }
        if (capEnd is Color ce)
        {
            Vector3 d = capEndDir ?? (mid[last] - mid[last - 1]);
            for (int i = 0; i < n; i++)
                m.TriFacing(mid[last], rings[last][i], rings[last][(i + 1) % n], d, ce, 0f, glow);
        }
    }

    /// <summary>A six-faced solid from its eight corners (four round one end, then the four round the other in the same order).</summary>
    private static void Hexa(Mesh3D m, Vector3[] k, Color col, float glow = 0f, bool openA = false)
    {
        Vector3 c = Vector3.Zero;
        foreach (Vector3 q in k)
            c += q;
        c /= 8f;
        void F(int a, int b, int d, int e, Color fc) => m.QuadFacing(k[a], k[b], k[d], k[e], (k[a] + k[b] + k[d] + k[e]) * 0.25f - c, fc, 0f, glow);
        if (!openA)
            F(0, 1, 2, 3, col.Darkened(0.12f));
        F(4, 5, 6, 7, col.Lightened(0.05f));
        F(0, 1, 5, 4, col.Darkened(0.03f));
        F(1, 2, 6, 5, col);
        F(2, 3, 7, 6, col.Lightened(0.02f));
        F(3, 0, 4, 7, col.Darkened(0.05f));
    }

    /// <summary>
    /// A tapering block from <paramref name="a"/> to <paramref name="b"/>: w x d at a, w1 x d1 at b, its width across
    /// <paramref name="side"/>. <paramref name="openA"/> leaves off the face at a, for a block that starts buried in another.
    /// </summary>
    private static void Block(Mesh3D m, Vector3 a, Vector3 b, Vector3 side, float w, float d, float w1, float d1, Color col, float glow = 0f, bool openA = false)
    {
        Vector3 ax = (b - a).Normalized();
        Vector3 u = side - ax * side.Dot(ax);
        if (u.LengthSquared() < 1e-8f)
            u = ax.Cross(MathF.Abs(ax.Y) < 0.9f ? Vector3.Up : Vector3.Right);
        u = u.Normalized();
        Vector3 v = ax.Cross(u).Normalized();
        Vector3 C(Vector3 o, float cw, float cd, int i) => o + u * (cw * 0.5f * (i == 0 || i == 3 ? 1f : -1f)) + v * (cd * 0.5f * (i < 2 ? 1f : -1f));
        Hexa(m, new[] { C(a, w, d, 0), C(a, w, d, 1), C(a, w, d, 2), C(a, w, d, 3), C(b, w1, d1, 0), C(b, w1, d1, 1), C(b, w1, d1, 2), C(b, w1, d1, 3) }, col, glow, openA);
    }

    /// <summary>How far forward (+z) the front of a lofted body is at (x, y): rings must run upward, each at one height.</summary>
    private static float FrontZ(Vector3[][] rings, float x, float y)
    {
        static float ZAt(Vector3[] r, float x)
        {
            float best = float.NegativeInfinity;
            for (int i = 0; i < r.Length; i++)
            {
                Vector3 p = r[i], q = r[(i + 1) % r.Length];
                float lo = MathF.Min(p.X, q.X), hi = MathF.Max(p.X, q.X);
                if (x < lo || x > hi || hi - lo < 1e-6f)
                    continue;
                best = MathF.Max(best, Mathf.Lerp(p.Z, q.Z, (x - p.X) / (q.X - p.X)));
            }
            return float.IsNegativeInfinity(best) ? Mid(r).Z : best;
        }
        if (y <= rings[0][0].Y)
            return ZAt(rings[0], x);
        for (int r = 0; r < rings.Length - 1; r++)
            if (y <= rings[r + 1][0].Y)
                return Mathf.Lerp(ZAt(rings[r], x), ZAt(rings[r + 1], x), (y - rings[r][0].Y) / Math.Max(1e-6f, rings[r + 1][0].Y - rings[r][0].Y));
        return ZAt(rings[^1], x);
    }

    /// <summary>A flat band laid on the front of a lofted body along a line of (x, y) points, <paramref name="w"/> wide towards <paramref name="across"/>.</summary>
    private static void SurfStrip(Mesh3D m, Vector3[][] rings, Vector2[] line, Vector2 across, float w, Color col, float off)
    {
        Vector2 acr = across.Normalized() * w;
        Vector3 S(Vector2 q) => new(q.X, q.Y, FrontZ(rings, q.X, q.Y) + off);
        for (int s = 0; s < line.Length - 1; s++)
        {
            Vector2 a = line[s], b = line[s + 1];
            int k = Math.Max(1, (int)MathF.Ceiling((b - a).Length() / 0.05f));
            for (int j = 0; j < k; j++)
            {
                Vector2 p = a.Lerp(b, j / (float)k), q = a.Lerp(b, (j + 1) / (float)k);
                m.QuadFacing(S(p), S(p + acr), S(q + acr), S(q), Vector3.Back, j % 2 == 0 ? col : col.Darkened(0.03f));
            }
        }
    }

    /// <summary>A triangle of (x, y) points laid on the front of a lofted body, cut small enough to follow its curve.</summary>
    private static void SurfTri(Mesh3D m, Vector3[][] rings, Vector2 a, Vector2 b, Vector2 c, Color col, float off, int div = 3)
    {
        Vector3 S(int i, int j)
        {
            Vector2 q = a + (b - a) * (i / (float)div) + (c - a) * (j / (float)div);
            return new Vector3(q.X, q.Y, FrontZ(rings, q.X, q.Y) + off);
        }
        for (int i = 0; i < div; i++)
            for (int j = 0; j < div - i; j++)
            {
                m.TriFacing(S(i, j), S(i + 1, j), S(i, j + 1), Vector3.Back, col);
                if (i + j + 1 < div)
                    m.TriFacing(S(i + 1, j), S(i + 1, j + 1), S(i, j + 1), Vector3.Back, col);
            }
    }
}
