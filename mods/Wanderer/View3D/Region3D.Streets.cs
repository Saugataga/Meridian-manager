using Godot;

namespace Wanderer.View3D;

/// <summary>
/// Streets inside the settlements and the clearings roads end in before a shrine. Every road that reaches a
/// settlement ends at a gate on its edge; from each gate a paved street runs straight in to a round plaza in the
/// middle (the place's model keeps that corridor and the plaza free of buildings). Both are drawn for the road
/// shader: UV.x metres across from the street's middle (for the plaza, a fold of the distance from its rim, so its
/// paving runs in rings and its rim frays like a street's edge), UV.y metres along; COLOR the ground under it with
/// the horizon in its alpha.
/// </summary>
internal sealed partial class Region3D
{
    /// <summary>The paved half-width the street material draws (its road_half) and how far past it the edge frays.</summary>
    private const float StreetHalf = 2.5f, StreetFray = 0.9f;

    /// <summary>The plaza's radius for a settlement of pad radius <paramref name="r"/>.</summary>
    internal static float PlazaR(float r) => Math.Clamp(r * 0.19f, 10f, 14f);

    private void BuildStreets()
    {
        var m = new Mesh3D();
        foreach (var (pi, gates) in padGates.OrderBy(x => x.Key))
        {
            Pad p = Pads[pi];
            if (p.R <= 0 || p.Col == null || gates.Count == 0)
                continue;
            Vector2 c = PadC(pi);
            float rp = PlazaR(p.R);
            for (int g = 0; g < gates.Count; g++)
            {
                Vector2 dir = new(MathF.Sin(gates[g]), MathF.Cos(gates[g]));
                // From just outside the gate (over the road's end) to under the plaza's rim.
                Street(m, c + dir * (p.R + 0.8f), c + dir * (rp - 1.5f), p.Y, 0.16f + 0.004f * g);
            }
            float u0 = StreetHalf - 0.3f;
            Disc(m, c, 0f, rp + StreetFray + 0.5f, r => r >= rp - 2 * u0 ? r - rp + u0 : -u0 + 2 * u0 * PingPong((rp - 2 * u0 - r) / (2 * u0)),
                Breaks(rp, u0, rp + StreetFray + 0.5f), x => MathF.Max(p.Y, SurfaceY(x.X, x.Y)) + 0.19f);
        }
        Streets = m;
    }

    /// <summary>A straight paved street from <paramref name="a"/> to <paramref name="b"/> on a pad at height <paramref name="y"/>.</summary>
    private void Street(Mesh3D m, Vector2 a, Vector2 b, float y, float lift)
    {
        float len = a.DistanceTo(b);
        if (len < 1f)
            return;
        Vector2 dir = (b - a) / len, side = new(-dir.Y, dir.X);
        float[] across = { -StreetHalf - StreetFray, -StreetHalf * 0.55f, 0f, StreetHalf * 0.55f, StreetHalf + StreetFray };
        int steps = Math.Max(1, (int)MathF.Ceiling(len / 3f));
        Vector3 At(float s, float off)
        {
            Vector2 q2 = a + dir * s + side * off;
            return new Vector3(q2.X, MathF.Max(y, SurfaceY(q2.X, q2.Y)) + lift, q2.Y);
        }
        for (int k = 0; k < steps; k++)
        {
            float s0 = len * k / steps, s1 = len * (k + 1) / steps;
            for (int i = 0; i + 1 < across.Length; i++)
                RoadQuad(m, At(s0, across[i]), At(s1, across[i]), At(s1, across[i + 1]), At(s0, across[i + 1]),
                    new Vector2(across[i], s0), new Vector2(across[i], s1), new Vector2(across[i + 1], s1), new Vector2(across[i + 1], s0));
        }
    }

    internal static float PingPong(float t)
    {
        t = ((t % 2f) + 2f) % 2f;
        return t <= 1f ? t : 2f - t;
    }

    /// <summary>Ring radii for a plaza: every fold of its UV, and rings about a metre apart between.</summary>
    internal static List<float> Breaks(float rp, float u0, float rOut)
    {
        var folds = new SortedSet<float> { 0f, rOut, rp - 2 * u0 };
        for (float r = rp - 2 * u0; r > 0; r -= 2 * u0)
            folds.Add(r);
        var list = folds.Where(r => r >= 0 && r <= rOut).ToList();
        var o = new List<float>();
        for (int i = 0; i + 1 < list.Count; i++)
        {
            int n = Math.Max(1, (int)MathF.Ceiling((list[i + 1] - list[i]) / 1.1f));
            for (int k = 0; k < n; k++)
                o.Add(list[i] + (list[i + 1] - list[i]) * k / n);
        }
        o.Add(list[^1]);
        return o;
    }

    /// <summary>
    /// A flat ring or disc for the road shader, about <paramref name="c"/>: UV.x from <paramref name="u"/>(radius),
    /// UV.y the distance round (rounded so whole courses of paving meet at the seam).
    /// </summary>
    private void Disc(Mesh3D m, Vector2 c, float rIn, float rOut, Func<float, float> u, List<float> radii, Func<Vector2, float> yAt)
    {
        const int N = 56;
        var rs = radii.Where(r => r >= rIn - 1e-3f && r <= rOut + 1e-3f).ToList();
        float Round(float r) => r <= 0.01f ? 0f : MathF.Max(0.38f, MathF.Round(Mathf.Tau * r / 0.38f) * 0.38f);
        Vector3 P(float r, int a)
        {
            float th = Mathf.Tau * a / N;
            Vector2 q2 = c + new Vector2(MathF.Sin(th), MathF.Cos(th)) * r;
            return new Vector3(q2.X, yAt(q2), q2.Y);
        }
        Vector2 Uv(float r, int a) => new(u(r), Round(r) * a / N);
        for (int i = 0; i + 1 < rs.Count; i++)
        {
            float r0 = rs[i], r1 = rs[i + 1];
            for (int a = 0; a < N; a++)
            {
                if (r0 <= 0.01f)
                {
                    RoadTri(m, P(0, a), Uv(0, a), P(r1, a), Uv(r1, a), P(r1, a + 1), Uv(r1, a + 1));
                    continue;
                }
                RoadQuad(m, P(r0, a), P(r1, a), P(r1, a + 1), P(r0, a + 1), Uv(r0, a), Uv(r1, a), Uv(r1, a + 1), Uv(r0, a + 1));
            }
        }
    }

    /// <summary>
    /// The clearings roads end in before a shrine or a wild place: a trodden ring path round the marker, its
    /// middle left to the grass, drawn as earth like the roads that come to it.
    /// </summary>
    private void Clearings(Mesh3D m)
    {
        foreach (var (at, r, _) in clearings)
        {
            float mid = r - 1f;
            var radii = new List<float>();
            for (float x = mid - 2.8f; x <= mid + 2.8f + 1e-3f; x += 0.7f)
                radii.Add(x);
            Disc(m, at, radii[0], radii[^1], x => x - mid, radii, x => SurfaceY(x.X, x.Y) + 0.13f);
        }
    }
}
