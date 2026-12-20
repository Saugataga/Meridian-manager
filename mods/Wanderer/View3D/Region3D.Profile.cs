using Godot;

namespace Wanderer.View3D;

/// <summary>
/// The pure geometry behind the roads (no land, no world): a road's height profile with its grade held and its
/// bridges raised, the bearings of a place's gates gathered into clusters, settlements pushed apart, and the
/// mitred cross-directions of a strip. Kept static so they can be checked offline.
/// </summary>
internal sealed partial class Region3D
{
    /// <summary>
    /// Holds a profile to <paramref name="maxGrade"/> both ways (<paramref name="run"/>[k]: metres from sample k-1
    /// to k), except where a sample is fixed (a gate's pad, a junction with another road) or wet (a bridge's own
    /// line comes later). Fixed samples never move; the passes repeat so the profile meets every pin.
    /// </summary>
    internal static void HoldGrade(float[] y, bool[] wet, bool[] fixd, float maxGrade, float[] run)
    {
        int c = y.Length;
        // Pins further apart in height than the grade allows (a sect high on its mountain, the road from the
        // valley): the grade is eased just enough for all of them, so the climb is spread along the whole road
        // instead of standing up as a wall beside one pin.
        var pins = new List<(int K, float S)>();
        float s0 = 0;
        for (int k = 0; k < c; k++)
        {
            s0 += k > 0 ? run[k] : 0;
            if (fixd[k])
                pins.Add((k, s0));
        }
        for (int a = 0; a < pins.Count; a++)
            for (int b = a + 1; b < pins.Count; b++)
            {
                float d = pins[b].S - pins[a].S;
                if (d > 0.5f)
                    maxGrade = MathF.Max(maxGrade, MathF.Abs(y[pins[b].K] - y[pins[a].K]) / d * 1.02f);
            }
        for (int it = 0; it < 3; it++)
        {
            for (int k = 1; k < c; k++)
                if (!wet[k] && !wet[k - 1] && !fixd[k])
                {
                    float g = maxGrade * run[k];
                    y[k] = Math.Clamp(y[k], y[k - 1] - g, y[k - 1] + g);
                }
            for (int k = c - 2; k >= 0; k--)
                if (!wet[k] && !wet[k + 1] && !fixd[k])
                {
                    float g = maxGrade * run[k + 1];
                    y[k] = Math.Clamp(y[k], y[k + 1] - g, y[k + 1] + g);
                }
        }
    }

    /// <summary>
    /// Bridges in a road's profile. Each run of wet samples becomes a deck from bank to bank: the deck stands at
    /// least <paramref name="deckMin"/> (clear of the water), runs straight from one abutment to the other with a
    /// gentle arch, and where a bank is lower than the deck the road climbs to it on land at the grade limit (an
    /// embankment the carve fills). A crossing longer than <paramref name="maxSpan"/>, or one the road begins or
    /// ends in, is not bridged: those samples are marked <paramref name="skip"/> (the road stops at the shore).
    /// <paramref name="bridge"/> is set on the deck's samples; the span from the last bank sample onto the first
    /// deck sample is a bridge piece too (the road's strip ends on the bank sample, where the deck begins).
    /// </summary>
    internal static void BridgeProfile(float[] y, bool[] wet, bool[] bridge, bool[] skip, float sampleM, float maxGrade, float deckMin, float maxSpan)
    {
        int c = y.Length;
        float g = maxGrade * sampleM;
        for (int k = 0; k < c; k++)
        {
            if (!wet[k])
                continue;
            int e = k;
            while (e + 1 < c && wet[e + 1])
                e++;
            float span = (e - k + 2) * sampleM;
            if (k == 0 || e == c - 1 || span > maxSpan)
            {
                for (int m = k; m <= e; m++)
                    skip[m] = true;
                k = e;
                continue;
            }
            float bankA = y[k - 1], bankB = y[e + 1];
            float dA = MathF.Max(bankA, deckMin), dB = MathF.Max(bankB, deckMin);
            // The deck itself no steeper than the road.
            float lim = maxGrade * span;
            if (dA < dB - lim)
                dA = dB - lim;
            if (dB < dA - lim)
                dB = dA - lim;
            float arch = MathF.Min(0.9f, span * 0.025f);
            int a0 = k - 1, b0 = e + 1;
            for (int m = k; m <= e; m++)
            {
                float t = (m - a0) / (float)(b0 - a0);
                y[m] = Mathf.Lerp(dA, dB, t) + arch * MathF.Sin(MathF.PI * t);
                bridge[m] = true;
            }
            // Abutments on the banks, and the road climbing to them over the land.
            y[a0] = MathF.Max(y[a0], dA);
            y[b0] = MathF.Max(y[b0], dB);
            for (int m = a0 - 1, s = 1; m >= 0 && !wet[m]; m--, s++)
            {
                float want = dA - s * g;
                if (y[m] >= want)
                    break;
                y[m] = want;
            }
            for (int m = b0 + 1, s = 1; m < c && !wet[m]; m++, s++)
            {
                float want = dB - s * g;
                if (y[m] >= want)
                    break;
                y[m] = want;
            }
            k = e;
        }
    }

    /// <summary>
    /// Bearings (radians) gathered into gates: any within <paramref name="merge"/> of each other become one gate at
    /// their circular mean. Returns the gates (sorted) and, for each input bearing, the gate it went to.
    /// Deterministic: the same bearings in any order give the same gates.
    /// </summary>
    internal static (List<float> Gates, int[] Of) ClusterBearings(IReadOnlyList<float> bearings, float merge)
    {
        int n = bearings.Count;
        var of = new int[n];
        var gates = new List<float>();
        if (n == 0)
            return (gates, of);
        var order = Enumerable.Range(0, n).OrderBy(i => Wrap(bearings[i])).ThenBy(i => i).ToArray();
        // Start the sweep after the widest empty arc, so a cluster is never cut in two at the wrap.
        int start = 0;
        float widest = -1;
        for (int i = 0; i < n; i++)
        {
            float a = Wrap(bearings[order[i]]), b = Wrap(bearings[order[(i + 1) % n]]);
            float gap = i == n - 1 ? b + Mathf.Tau - a : b - a;
            if (gap > widest)
            {
                widest = gap;
                start = (i + 1) % n;
            }
        }
        // A gate takes the bearings within `merge` of its first one (never a chain that wraps half round the wall).
        var groups = new List<List<int>>();
        float first = 0, swept = 0, prev = 0;
        for (int s = 0; s < n; s++)
        {
            int i = order[(start + s) % n];
            float a = Wrap(bearings[i]);
            if (s > 0)
                swept += Wrap(a - prev);
            if (groups.Count == 0 || swept - first > merge)
            {
                groups.Add(new List<int>());
                first = swept;
            }
            groups[^1].Add(i);
            prev = a;
        }
        var means = new List<(float A, List<int> G)>();
        foreach (var gr in groups)
        {
            float sx = 0, sz = 0;
            foreach (int i in gr)
            {
                sx += MathF.Sin(bearings[i]);
                sz += MathF.Cos(bearings[i]);
            }
            means.Add((Wrap(MathF.Atan2(sx, sz)), gr));
        }
        means.Sort((p, q) => p.A.CompareTo(q.A));
        for (int gi = 0; gi < means.Count; gi++)
        {
            gates.Add(means[gi].A);
            foreach (int i in means[gi].G)
                of[i] = gi;
        }
        return (gates, of);
    }

    internal static float Wrap(float a)
    {
        a %= Mathf.Tau;
        return a < 0 ? a + Mathf.Tau : a;
    }

    internal static float AngleDiff(float a, float b)
    {
        float d = MathF.Abs(Wrap(a) - Wrap(b));
        return MathF.Min(d, Mathf.Tau - d);
    }

    /// <summary>
    /// Settlements pushed apart until every two stand <paramref name="gap"/> metres clear of each other's edge
    /// (the lesser one moves more), each no further than its <paramref name="maxShift"/> from where the world put
    /// it. Centres in metres. Returns the overlap left over (0 when all fit).
    /// </summary>
    internal static float Separate(Vector2[] c, float[] r, float gap, float[] maxShift, int iterations = 60)
    {
        int n = c.Length;
        var home = (Vector2[])c.Clone();
        float worst = 0;
        bool Stuck(int i) => c[i].DistanceTo(home[i]) >= maxShift[i] - 0.5f;
        for (int it = 0; it < iterations; it++)
        {
            worst = 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (r[i] <= 0 || r[j] <= 0)
                        continue;
                    Vector2 d = c[j] - c[i];
                    float len = d.Length(), want = r[i] + r[j] + gap;
                    if (len >= want)
                        continue;
                    worst = MathF.Max(worst, want - len);
                    Vector2 dir = len > 0.01f ? d / len : new Vector2(MathF.Sin(i * 2.4f + j), MathF.Cos(i * 2.4f + j));
                    // The bigger place holds its ground: shares by area, the lesser moving most; one already as
                    // far from home as it may go leaves the rest to the other.
                    float wi = r[j] * r[j] * (Stuck(i) ? 0.05f : 1f), wj = r[i] * r[i] * (Stuck(j) ? 0.05f : 1f), sum = wi + wj;
                    float push = (want - len) * 0.55f;
                    c[i] -= dir * push * wi / sum;
                    c[j] += dir * push * wj / sum;
                }
            for (int i = 0; i < n; i++)
            {
                Vector2 off = c[i] - home[i];
                if (off.Length() > maxShift[i])
                    c[i] = home[i] + off.Normalized() * maxShift[i];
            }
            if (worst <= 0.01f)
                break;
        }
        worst = 0;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (r[i] > 0 && r[j] > 0)
                    worst = MathF.Max(worst, r[i] + r[j] + gap - c[i].DistanceTo(c[j]));
        return MathF.Max(worst, 0f);
    }

    /// <summary>
    /// The cross-direction at each point of a polyline (in the ground plane), mitred: averaged from the two
    /// pieces that meet there and lengthened so a strip keeps its width round the bend; adjacent pieces then
    /// share their edge (no wedge-shaped gaps outside a bend, no overlap inside it).
    /// </summary>
    internal static Vector2[] Mitres(IReadOnlyList<Vector2> p)
    {
        int c = p.Count;
        var s = new Vector2[c];
        for (int k = 0; k < c; k++)
        {
            Vector2 a = k > 0 ? (p[k] - p[k - 1]).Normalized() : Vector2.Zero;
            Vector2 b = k + 1 < c ? (p[k + 1] - p[k]).Normalized() : Vector2.Zero;
            if (a == Vector2.Zero)
                a = b;
            if (b == Vector2.Zero)
                b = a;
            Vector2 t = (a + b).Normalized();
            if (t == Vector2.Zero)
                t = b;
            Vector2 side = new(-t.Y, t.X);
            float cos = MathF.Max(t.Dot(b), 0.66f);
            s[k] = side / cos;
        }
        return s;
    }
}
