using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// Laying a place out: the gates where its roads arrive, the streets kept clear from them to the middle, and a
/// ground plan that refuses any building that would stand on a street or on another building.
/// All plan coordinates are metres in the pad's frame, as (x, z), unrotated: bearing 0 is +z, pi/2 is +x.
/// </summary>
internal static partial class Kit3D
{
    private const float Pi = MathF.PI, Tau = MathF.PI * 2f;

    /// <summary>What every builder needs: the mesh, the pad centre, the land around it, the seed and the place.</summary>
    private sealed class Site
    {
        public readonly Mesh3D M;
        public readonly Vector3 C;
        public readonly Func<float, float, float> Ground;
        public readonly Random R;
        public readonly Place P;

        /// <summary>The plaza the roads pave at the middle, in this build's metres: kept clear of everything.</summary>
        public float Plaza;

        /// <summary>
        /// The regional manner of building, so towns of one region look akin and differ from the next:
        /// 0 river country (whitewash under dark tile), 1 the plains (grey brick, rammed earth), 2 the frontier (mud, thatch, timber).
        /// </summary>
        public int Style => Math.Abs(P.RegionId * 7 + 3) % 3;

        public Site(Mesh3D m, Vector3 c, Func<float, float, float> ground, Random r, Place p)
        {
            M = m;
            C = c;
            Ground = ground;
            R = r;
            P = p;
        }

        public Vector3 At(Vector2 q, float y = 0) => C + new Vector3(q.X, y, q.Y);

        /// <summary>The land's height at a plan point (0 on the pad).</summary>
        public float G(Vector2 q) => Ground(q.X, q.Y);

        public Vector3 OnGround(Vector2 q, float dy = 0) => C + new Vector3(q.X, G(q) + dy, q.Y);

        public float F() => (float)R.NextDouble();

        public float F(float a, float b) => a + (b - a) * (float)R.NextDouble();

        public bool Chance(double p) => R.NextDouble() < p;

        public T Pick<T>(params T[] xs) => xs[R.Next(xs.Length)];
    }

    // --- Plan geometry ------------------------------------------------------------------------------

    private static Vector2 Dir(float bearing) => new(MathF.Sin(bearing), MathF.Cos(bearing));

    /// <summary>A local (x, z) turned by <paramref name="r"/> about the vertical, the same way as <see cref="Vector3.Rotated"/>.</summary>
    private static Vector2 Rot2(Vector2 v, float r)
    {
        float c = MathF.Cos(r), s = MathF.Sin(r);
        return new Vector2(v.X * c + v.Y * s, -v.X * s + v.Y * c);
    }

    /// <summary>The rotation that turns a local +z front to look along <paramref name="d"/>.</summary>
    private static float Face(Vector2 d) => MathF.Atan2(d.X, d.Y);

    private static float Wrap(float a)
    {
        a %= Tau;
        if (a > Pi)
            a -= Tau;
        if (a < -Pi)
            a += Tau;
        return a;
    }

    private static Vector3 V3(Vector2 q, float y = 0) => new(q.X, y, q.Y);

    /// <summary>
    /// The road bearings (already grouped by the roads, so each is kept where it is unless all but identical).
    /// None: one gate at <paramref name="fallback"/>.
    /// </summary>
    private static List<float> MergeGates(IReadOnlyList<float> gates, float fallback, float mergeDeg = 3f)
    {
        if (gates.Count == 0)
            return new List<float> { Wrap(fallback) };
        float lim = mergeDeg * Pi / 180f;
        var a = gates.Select(Wrap).OrderBy(x => x).ToList();
        var groups = new List<List<float>> { new() { a[0] } };
        for (int i = 1; i < a.Count; i++)
        {
            if (a[i] - groups[^1][^1] < lim)
                groups[^1].Add(a[i]);
            else
                groups.Add(new List<float> { a[i] });
        }
        if (groups.Count > 1 && a[0] + Tau - a[^1] < lim)
        {
            groups[0].AddRange(groups[^1]);
            groups.RemoveAt(groups.Count - 1);
        }
        return groups.Select(g =>
        {
            float sx = 0, sz = 0;
            foreach (float b in g)
            {
                sx += MathF.Sin(b);
                sz += MathF.Cos(b);
            }
            return MathF.Atan2(sx, sz);
        }).ToList();
    }

    /// <summary>The bearing in the middle of the widest stretch of edge with no gate (opposite the gate, if one).</summary>
    private static float WidestGap(List<float> gates, out float width)
    {
        if (gates.Count == 1)
        {
            width = Tau;
            return Wrap(gates[0] + Pi);
        }
        var a = gates.Select(Wrap).OrderBy(x => x).ToList();
        float best = -1, mid = 0;
        for (int i = 0; i < a.Count; i++)
        {
            float lo = a[i], hi = i + 1 < a.Count ? a[i + 1] : a[0] + Tau;
            if (hi - lo > best)
            {
                best = hi - lo;
                mid = (lo + hi) / 2;
            }
        }
        width = best;
        return Wrap(mid);
    }

    /// <summary>The angular distance from a bearing to the nearest gate.</summary>
    private static float NearestGate(List<float> gates, float b, int skip = -1)
    {
        float best = Tau;
        for (int i = 0; i < gates.Count; i++)
            if (i != skip)
                best = MathF.Min(best, MathF.Abs(Wrap(gates[i] - b)));
        return best;
    }

    /// <summary>Of several gates, the one whose far side is emptiest: the front of an axial compound.</summary>
    private static int FrontGate(List<float> gates)
    {
        int best = 0;
        float score = -1;
        for (int i = 0; i < gates.Count; i++)
        {
            float s = NearestGate(gates, gates[i] + Pi, i);
            if (s > score + 1e-3f)
            {
                score = s;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// The ground plan: oriented rectangles and circles already spoken for (streets among them), and the edge
    /// nothing may cross.
    /// </summary>
    private sealed class Plan
    {
        private struct Rect
        {
            public Vector2 C, X, Z;
            public float Hw, Hd;
            public bool Street;
        }

        private readonly List<Rect> rects = new();
        private readonly List<(Vector2 C, float R)> circles = new();
        public Func<Vector2, bool> Inside = _ => true;

        public readonly List<(Vector2 A, Vector2 B, float Half, bool Main)> Streets = new();

        private static Rect Make(Vector2 c, float rot, float w, float d) => new()
        {
            C = c, X = new Vector2(MathF.Cos(rot), -MathF.Sin(rot)), Z = new Vector2(MathF.Sin(rot), MathF.Cos(rot)), Hw = w / 2, Hd = d / 2,
        };

        public void Take(Vector2 c, float rot, float w, float d) => rects.Add(Make(c, rot, w, d));

        public void Circle(Vector2 c, float r) => circles.Add((c, r));

        /// <summary>A street from <paramref name="a"/> to <paramref name="b"/>, <paramref name="half"/> metres each side kept clear.</summary>
        public void Street(Vector2 a, Vector2 b, float half, bool main = true)
        {
            half *= W;
            Vector2 d = b - a;
            float len = d.Length();
            var r = Make((a + b) / 2, Face(d), half * 2, len);
            r.Street = true;
            rects.Add(r);
            Streets.Add((a, b, half, main));
        }

        private static float Project(in Rect r, Vector2 axis) => r.Hw * MathF.Abs(r.X.Dot(axis)) + r.Hd * MathF.Abs(r.Z.Dot(axis));

        private static bool Overlap(in Rect a, in Rect b)
        {
            Vector2 t = b.C - a.C;
            foreach (Vector2 ax in new[] { a.X, a.Z, b.X, b.Z })
                if (MathF.Abs(t.Dot(ax)) > Project(a, ax) + Project(b, ax))
                    return false;
            return true;
        }

        private static float CircleGap(in Rect r, Vector2 c)
        {
            Vector2 t = c - r.C;
            float lx = Math.Clamp(t.Dot(r.X), -r.Hw, r.Hw), lz = Math.Clamp(t.Dot(r.Z), -r.Hd, r.Hd);
            return (r.C + r.X * lx + r.Z * lz).DistanceTo(c);
        }

        public bool Free(Vector2 c, float rot, float w, float d, float margin = 0.6f)
        {
            var me = Make(c, rot, w + margin * 2, d + margin * 2);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    if (!Inside(c + me.X * (sx * w / 2) + me.Z * (sz * d / 2)))
                        return false;
            foreach (Rect r in rects)
                if (Overlap(me, r))
                    return false;
            foreach (var (cc, rr) in circles)
                if (CircleGap(me, cc) < rr)
                    return false;
            return true;
        }

        public bool FreeCircle(Vector2 c, float r)
        {
            if (!Inside(c))
                return false;
            foreach (Rect q in rects)
                if (CircleGap(q, c) < r)
                    return false;
            foreach (var (cc, rr) in circles)
                if (cc.DistanceTo(c) < r + rr)
                    return false;
            return true;
        }

        public bool TryTake(Vector2 c, float rot, float w, float d, float margin = 0.6f)
        {
            if (!Free(c, rot, w, d, margin))
                return false;
            Take(c, rot, w, d);
            return true;
        }

        public bool TryCircle(Vector2 c, float r)
        {
            if (!FreeCircle(c, r))
                return false;
            Circle(c, r);
            return true;
        }

        /// <summary>The nearest street to a point: its distance and the unit vector from the point towards it.</summary>
        public float NearestStreet(Vector2 q, out Vector2 toward, out Vector2 along, bool mainOnly = false)
        {
            float best = float.MaxValue;
            toward = Vector2.Up;
            along = Vector2.Right;
            foreach (var (a, b, half, main) in Streets)
            {
                if (mainOnly && !main)
                    continue;
                Vector2 d = b - a;
                float t = Math.Clamp((q - a).Dot(d) / d.LengthSquared(), 0f, 1f);
                Vector2 near = a + d * t;
                float dist = near.DistanceTo(q) - half;
                if (dist < best && near.DistanceTo(q) > 1e-3f)
                {
                    best = dist;
                    toward = (near - q).Normalized();
                    along = d.Normalized();
                }
            }
            return best;
        }
    }

    // --- Walls and gates ------------------------------------------------------------------------------

    private enum WallKind { Earth, Palisade, Stone, Plaster, Ruin }

    /// <summary>A gate on a wall: where the road's bearing meets it, and the rotation that faces out through the wall.</summary>
    private readonly record struct WallGate(Vector2 P, float Face, float Bearing);

    private static List<Vector2> CirclePoly(float r, int n, float wobble, Random rnd, float phase = 0)
    {
        var poly = new List<Vector2>(n);
        for (int i = 0; i < n; i++)
            poly.Add(Dir(phase + Tau * i / n) * (r * (1f + (float)(rnd.NextDouble() - 0.5) * wobble)));
        return poly;
    }

    /// <summary>A rectangle (optionally with its corners cut), in a frame turned by <paramref name="rot"/> and shifted by <paramref name="off"/>.</summary>
    private static List<Vector2> RectPoly(float hw, float zFront, float zBack, float rot, float chamfer = 0, Vector2 off = default)
    {
        var pts = chamfer <= 0
            ? new List<Vector2> { new(-hw, zBack), new(hw, zBack), new(hw, zFront), new(-hw, zFront) }
            : new List<Vector2>
            {
                new(-hw + chamfer, zBack), new(hw - chamfer, zBack), new(hw, zBack + chamfer), new(hw, zFront - chamfer),
                new(hw - chamfer, zFront), new(-hw + chamfer, zFront), new(-hw, zFront - chamfer), new(-hw, zBack + chamfer),
            };
        return pts.Select(q => Rot2(q, rot) + off).ToList();
    }

    /// <summary>Where each bearing's ray from the centre meets the wall.</summary>
    private static List<WallGate> GatesOn(List<Vector2> poly, IEnumerable<float> bearings)
    {
        var res = new List<WallGate>();
        foreach (float b in bearings)
        {
            Vector2 d = Dir(b);
            float bestT = float.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], e = poly[(i + 1) % poly.Count] - a;
                float den = d.X * e.Y - d.Y * e.X;
                if (MathF.Abs(den) < 1e-6f)
                    continue;
                float t = (a.X * e.Y - a.Y * e.X) / den, s = (a.X * d.Y - a.Y * d.X) / den;
                if (t > 0 && s >= -1e-4f && s <= 1 + 1e-4f && t < bestT)
                {
                    bestT = t;
                }
            }
            // The gatehouse faces along the road, so the way through it runs straight even where the road meets the
            // wall aslant.
            if (bestT < float.MaxValue)
                res.Add(new WallGate(d * bestT, Face(d), b));
        }
        return res;
    }

    /// <summary>
    /// A wall along a closed polygon, with a gap of <paramref name="gapHalf"/> metres each side of every gate.
    /// <paramref name="broken"/> (0..1) knocks runs down and leaves gaps, for ruins.
    /// </summary>
    private static void PolyWall(Site s, List<Vector2> poly, List<WallGate> gates, float gapHalf, WallKind kind, float h, float thick, Color col, Color cap, float broken = 0f)
    {
        gapHalf *= W;
        Mesh3D m = s.M;
        const float step = 1.0f;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float len = a.DistanceTo(b);
            int n = Math.Max(1, (int)MathF.Ceiling(len / step));
            // Mark each metre of the edge kept or cut, then build the kept runs.
            var keep = new bool[n];
            Vector2 ue = (b - a) / len, ne = new(ue.Y, -ue.X);
            for (int k = 0; k < n; k++)
            {
                Vector2 q = a.Lerp(b, (k + 0.5f) / n);
                // Cut where the way through runs: any corner of this metre of wall within gapHalf of the line through
                // the gate along its road (so a road crossing the wall aslant, or near a corner, gets its full width).
                keep[k] = gates.All(g =>
                {
                    Vector2 d = Dir(g.Bearing);
                    float lo = float.MaxValue, hi = float.MinValue, alongMin = float.MaxValue;
                    foreach (float cu in new[] { -0.5f, 0.5f })
                        foreach (float cn in new[] { -0.5f, 0.5f })
                        {
                            Vector2 corner = q + ue * (cu * len / n) + ne * (cn * thick) - g.P;
                            float side = corner.X * d.Y - corner.Y * d.X;
                            lo = MathF.Min(lo, side);
                            hi = MathF.Max(hi, side);
                            alongMin = MathF.Min(alongMin, MathF.Abs(corner.Dot(d)));
                        }
                    if (alongMin > thick + 6f)
                        return true;
                    return lo > gapHalf || hi < -gapHalf;
                });
            }
            if (broken > 0)
            {
                int k = 0;
                while (k < n)
                {
                    int run = 2 + s.R.Next(6);
                    if (s.R.NextDouble() < broken * 0.5)
                        for (int j = k; j < Math.Min(n, k + run); j++)
                            keep[j] = false;
                    k += run;
                }
            }
            int start = -1;
            for (int k = 0; k <= n; k++)
            {
                bool on = k < n && keep[k];
                if (on && start < 0)
                    start = k;
                if (!on && start >= 0)
                {
                    float t0 = start / (float)n, t1 = k / (float)n;
                    // Close the corner joints where a run reaches a polygon vertex.
                    float ext0 = start == 0 ? thick * 0.5f : 0f, ext1 = k == n ? thick * 0.5f : 0f;
                    WallRun(s, a.Lerp(b, t0), a.Lerp(b, t1), ext0, ext1, kind, h, thick, col, cap, broken);
                    start = -1;
                }
            }
        }
    }

    private static void WallRun(Site s, Vector2 p0, Vector2 p1, float ext0, float ext1, WallKind kind, float h, float thick, Color col, Color cap, float broken)
    {
        Mesh3D m = s.M;
        Vector2 d = (p1 - p0).Normalized();
        p0 -= d * ext0;
        p1 += d * ext1;
        float len = p0.DistanceTo(p1);
        if (len < 0.3f)
            return;
        float rot = -MathF.Atan2(d.Y, d.X);
        Vector2 mid = (p0 + p1) / 2;
        Vector2 nrm = new(-d.Y, d.X);
        float y0 = MathF.Min(0, MathF.Min(s.G(p0), s.G(p1))) - 0.6f;
        switch (kind)
        {
            case WallKind.Palisade:
            {
                // Sharpened logs: a plank face with a saw-tooth top, a thicker post every few metres.
                m.Box(s.At(mid, y0), new Vector3(len, h - 0.3f - y0, thick), col, rot);
                int teeth = Math.Max(1, (int)(len / 0.55f));
                foreach (float side in new[] { -1f, 1f })
                    for (int k = 0; k < teeth; k++)
                    {
                        Vector2 q0 = p0.Lerp(p1, k / (float)teeth) + nrm * (side * thick / 2), q1 = p0.Lerp(p1, (k + 1) / (float)teeth) + nrm * (side * thick / 2);
                        float tip = h + 0.35f + Mesh3D.Hash((int)(q0.X * 7), (int)(q0.Y * 7)) * 0.5f;
                        m.TriFacing(s.At(q0, h - 0.3f), s.At(q1, h - 0.3f), s.At(q0.Lerp(q1, 0.5f), tip), V3(nrm * side), k % 2 == 0 ? col : col.Darkened(0.1f));
                    }
                int posts = Math.Max(1, (int)(len / 3.2f));
                for (int k = 0; k <= posts; k++)
                    m.Prism(s.At(p0.Lerp(p1, k / (float)posts) + nrm * (thick * 0.6f), y0), 0.26f, 0.22f, h + 0.6f - y0, 4, col.Darkened(0.18f), twist: rot);
                // A walkway rail along the inside.
                break;
            }
            case WallKind.Stone:
            {
                m.Box(s.At(mid, y0), new Vector3(len, 0.9f - y0, thick + 0.5f), col.Darkened(0.12f), rot);
                m.Box(s.At(mid, 0.3f), new Vector3(len, h - 0.3f, thick), col, rot, col.Lightened(0.05f));
                // Crenellations on the outer face, a low parapet on the inner.
                int nc = Math.Max(1, (int)(len / 2.4f));
                for (int k = 0; k < nc; k++)
                {
                    Vector2 q = p0.Lerp(p1, (k + 0.5f) / nc);
                    m.Box(s.At(q + nrm * (thick * 0.42f), h), new Vector3(len / nc * 0.55f, 0.95f, thick * 0.16f), col.Darkened(0.04f), rot);
                }
                m.Box(s.At(mid - nrm * (thick * 0.44f), h), new Vector3(len, 0.6f, thick * 0.12f), col.Darkened(0.04f), rot);
                break;
            }
            case WallKind.Ruin:
            {
                // Broken stone: lengths of different heights, with rubble at their feet.
                int nk = Math.Max(1, (int)(len / 2.5f));
                for (int k = 0; k < nk; k++)
                {
                    Vector2 q = p0.Lerp(p1, (k + 0.5f) / nk);
                    float hh = h * (0.25f + 0.75f * s.F());
                    Color c = Moss(col, s.F() * 0.5f);
                    m.Box(s.At(q, y0), new Vector3(len / nk + 0.05f, hh - y0, thick * (0.8f + 0.2f * s.F())), c, rot, Moss(col, 0.6f));
                    if (s.Chance(0.35))
                        m.Blob(s.At(q + nrm * ((s.F() - 0.5f) * thick * 2.5f), 0.1f), new Vector3(1.0f, 0.4f, 0.8f) * s.F(0.8f, 1.6f), Moss(col.Darkened(0.1f), s.F() * 0.4f), s.R.Next(), 0.35f, flatBottom: -0.2f);
                }
                break;
            }
            default:
            {
                // Rammed earth or white plaster, on a stone footing, under a ridge of grey tile.
                m.Box(s.At(mid, y0), new Vector3(len, 0.5f - y0, thick + 0.25f), Stone.Darkened(0.1f), rot);
                m.Box(s.At(mid, 0.45f), new Vector3(len, h - 0.45f, thick), col, rot, col.Darkened(0.05f));
                if (kind == WallKind.Earth)
                {
                    // Courses of the rammed earth: faint bands.
                    m.Box(s.At(mid, h * 0.45f), new Vector3(len + 0.02f, 0.12f, thick + 0.03f), col.Darkened(0.07f), rot);
                }
                Ridge(m, s.At(p0, h), s.At(p1, h), thick + 0.55f, 0.55f, cap);
                break;
            }
        }
    }

    /// <summary>A triangular ridge of tile along a wall top from a to b: two sloped faces and two ends.</summary>
    private static void Ridge(Mesh3D m, Vector3 a, Vector3 b, float width, float height, Color col)
    {
        Vector3 d = b - a;
        d.Y = 0;
        Vector3 side = new Vector3(-d.Z, 0, d.X).Normalized() * (width / 2);
        Vector3 up = new(0, height, 0);
        Vector3 a0 = a + side, a1 = a - side, b0 = b + side, b1 = b - side, at = a + up, bt = b + up;
        m.QuadFacing(a0, b0, bt, at, side + up, col);
        m.QuadFacing(a1, b1, bt, at, -side + up, col.Darkened(0.12f));
        m.TriFacing(a0, a1, at, -d, col.Darkened(0.06f));
        m.TriFacing(b0, b1, bt, d, col.Darkened(0.06f));
        // A thin dark drip line under the eave.
        m.QuadFacing(a0, b0, b0 - new Vector3(0, 0.12f, 0), a0 - new Vector3(0, 0.12f, 0), side, Timber);
        m.QuadFacing(a1, b1, b1 - new Vector3(0, 0.12f, 0), a1 - new Vector3(0, 0.12f, 0), -side, Timber);
    }

    /// <summary>A colour gone green with moss and age by <paramref name="t"/> (0..1).</summary>
    private static Color Moss(Color c, float t) => c.Lerp(Palette.Hex(0x5f7048), Math.Clamp(t, 0f, 1f) * 0.6f);

    /// <summary>A box with its underside drawn too (lintels and beams seen from beneath).</summary>
    private static void Slab(Mesh3D m, Vector3 at, Vector3 size, Color col, float rot = 0f)
    {
        m.Box(at, size, col, rot);
        Vector3 h = size / 2;
        Vector3 P(float x, float z) => at + new Vector3(x, 0, z).Rotated(Vector3.Up, rot);
        m.QuadFacing(P(-h.X, -h.Z), P(h.X, -h.Z), P(h.X, h.Z), P(-h.X, h.Z), Vector3.Down, col.Darkened(0.25f));
    }

    /// <summary>A round log or column between two points.</summary>
    private static void Log(Mesh3D m, Vector3 a, Vector3 b, float r, int sides, Color col, float glow = 0f)
    {
        Vector3 ax = b - a;
        if (ax.LengthSquared() < 1e-6f)
            return;
        Vector3 u = ax.Normalized();
        Vector3 p = MathF.Abs(u.Y) < 0.9f ? u.Cross(Vector3.Up).Normalized() : u.Cross(Vector3.Right).Normalized();
        Vector3 q = u.Cross(p);
        for (int i = 0; i < sides; i++)
        {
            float a0 = Tau * i / sides, a1 = Tau * (i + 1) / sides;
            Vector3 o0 = (p * MathF.Cos(a0) + q * MathF.Sin(a0)) * r, o1 = (p * MathF.Cos(a1) + q * MathF.Sin(a1)) * r;
            m.QuadFacing(a + o0, a + o1, b + o1, b + o0, o0 + o1, i % 2 == 0 ? col : col.Darkened(0.06f), 0, glow);
        }
        // Cut ends.
        for (int i = 1; i < sides - 1; i++)
        {
            float a1 = Tau * i / sides, a2 = Tau * (i + 1) / sides;
            Vector3 o0 = p * r, o1 = (p * MathF.Cos(a1) + q * MathF.Sin(a1)) * r, o2 = (p * MathF.Cos(a2) + q * MathF.Sin(a2)) * r;
            m.TriFacing(a + o0, a + o1, a + o2, -u, col.Lightened(0.08f), 0, glow);
            m.TriFacing(b + o0, b + o1, b + o2, u, col.Lightened(0.08f), 0, glow);
        }
    }

    /// <summary>A flat polygon (a pond, a paved court, a floor) at height y, facing up.</summary>
    private static void Disc(Mesh3D m, Vector3 c, IReadOnlyList<Vector2> ring, Color col, float glow = 0f, float sway = 0f)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Count];
            m.TriFacing(c, c + V3(a), c + V3(b), Vector3.Up, col, sway, glow);
        }
    }

    /// <summary>A flat strip of ground from a to b, <paramref name="w"/> wide (paths, lanes, field rows).</summary>
    private static void Strip(Site s, Vector2 a, Vector2 b, float w, float y, Color col)
    {
        Vector2 d = (b - a).Normalized(), n = new Vector2(-d.Y, d.X) * (w / 2);
        s.M.QuadFacing(s.At(a + n, y), s.At(b + n, y), s.At(b - n, y), s.At(a - n, y), Vector3.Up, col);
    }

    // --- Trees, borrowed from the land's own growth so a town's trees match its woods ----------------

    private static readonly Dictionary<Flora3D.K, Mesh3D> TreeCache = new();

    private static void Tree(Site s, Vector2 q, Flora3D.K kind, float scale, float y = float.NaN)
    {
        Mesh3D src;
        lock (TreeCache)
        {
            if (!TreeCache.TryGetValue(kind, out src!))
                TreeCache[kind] = src = Flora3D.Build(kind);
        }
        float gy = float.IsNaN(y) ? s.G(q) : y;
        var basis = new Basis(Vector3.Up, s.F() * Tau).Scaled(Vector3.One * scale);
        s.M.Append(src, new Transform3D(basis, s.At(q, gy - 0.1f)));
    }
}
