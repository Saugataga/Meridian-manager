using Cultivation.Sim.Worlds;
using Godot;

namespace Wanderer.View3D;

/// <summary>
/// The settlements' pads: pushed apart where the world sets places so close that their walls would cross,
/// neighbours that stand close brought to one level (so the land between them is flat and a road between their
/// gates runs level), and the apron that blends each pad into the land round it.
/// </summary>
internal sealed partial class Region3D
{
    /// <summary>The level shoulder outside a pad's edge (where the gates open), in metres.</summary>
    private const float Shoulder = 6f;

    /// <summary>The clear ground left between two settlements' edges, in metres.</summary>
    private const float PadGap = 16f;

    /// <summary>Overlap left between settlements after they were pushed apart (0 when every one fits).</summary>
    public float PadOverlap;

    private void ResolvePads()
    {
        var idx = Enumerable.Range(0, Pads.Count).Where(i => Pads[i].R > 0).ToList();
        if (idx.Count < 2)
            return;
        var c = idx.Select(i => { Vector3 l = Local(Pads[i].G, 0); return new Vector2(l.X, l.Z); }).ToArray();
        var r = idx.Select(i => Pads[i].R).ToArray();
        // A place may slide up to most of its own radius (a village a few dozen metres, a city less, being the
        // heavier); never so far that it leaves the region's buildable middle.
        var max = r.Select(x => MathF.Max(30f, x * 0.8f)).ToArray();
        PadOverlap = Separate(c, r, PadGap, max);
        float lim = HalfG * M - 50f;
        for (int n = 0; n < idx.Count; n++)
        {
            float b = lim - r[n];
            c[n] = new Vector2(Math.Clamp(c[n].X, -b, b), Math.Clamp(c[n].Y, -b, b));
        }
        // What still overlaps: the lesser place's pad gives way (down to 85 %), so its ground, apron and gates
        // stay clear of the greater's.
        for (int a = 0; a < idx.Count; a++)
            for (int b = 0; b < idx.Count; b++)
            {
                if (a == b || r[a] > r[b] || (r[a] == r[b] && a < b))
                    continue;
                float over = r[a] + r[b] + 4f - c[a].DistanceTo(c[b]);
                if (over > 0)
                    r[a] = MathF.Max(Pads[idx[a]].R * 0.85f, r[a] - over);
            }
        for (int n = 0; n < idx.Count; n++)
        {
            Pad p = Pads[idx[n]];
            Vector2 g = Game(c[n].X, c[n].Y);
            Pads[idx[n]] = p with { G = g, R = r[n], Y = MathF.Max(2.5f, RawAt(g.X, g.Y)) };
        }
        // Neighbours closer than ~45 m edge to edge share one level, weighted by size.
        var group = Enumerable.Range(0, idx.Count).ToArray();
        int Find(int x) { while (group[x] != x) x = group[x] = group[group[x]]; return x; }
        for (int a = 0; a < idx.Count; a++)
            for (int b = a + 1; b < idx.Count; b++)
                if (c[a].DistanceTo(c[b]) - r[a] - r[b] < 45f)
                    group[Find(a)] = Find(b);
        foreach (var g in Enumerable.Range(0, idx.Count).GroupBy(Find))
        {
            if (g.Count() < 2)
                continue;
            float sum = 0, w = 0;
            foreach (int n in g)
            {
                sum += Pads[idx[n]].Y * r[n] * r[n];
                w += r[n] * r[n];
            }
            float y = sum / w;
            foreach (int n in g)
                Pads[idx[n]] = Pads[idx[n]] with { Y = y };
        }
    }

    /// <summary>
    /// The land at a vertex with the settlements levelled into it: flat on the pad and a shoulder round it, then an
    /// apron that eases into the land, wider where the pad stands far above or below it (about 1 in 3 at most),
    /// so no pad stands on a cliff or in a pit. Where aprons meet, the pad that claims the point most wins.
    /// </summary>
    private float Levelled(int i, int j)
    {
        float gx = originG.X + i * stepG, gy = originG.Y + j * stepG;
        float y = raw[i + j * (q + 1)];
        float best = 0, sum = 0, wsum = 0;
        foreach (Pad p in Pads)
        {
            if (p.R <= 0)
                continue;
            float d = new Vector2(gx, gy).DistanceTo(p.G) * M - p.R - Shoulder;
            float apron = Math.Clamp(MathF.Abs(y - p.Y) * 3f, 36f, 110f);
            if (d >= apron)
                continue;
            float t = d <= 0 ? 1f : 1f - Smooth(d / apron);
            // Sharpened, so a point on one pad's shoulder takes that pad's level, yet two aprons meet without a step.
            float w = t * t * t * t / (1.0001f - t);
            best = MathF.Max(best, t);
            sum += p.Y * w;
            wsum += w;
        }
        return best <= 0 ? y : Mathf.Lerp(y, sum / wsum, best);
    }
}
