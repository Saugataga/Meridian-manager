using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View3D;

/// <summary>
/// Roads on the land: each of the game's roads is followed from waypoint to waypoint, but routed over the real
/// terrain (A* that pays for steepness, so roads bend round hills and climb in switchbacks, avoids water unless it
/// must cross and then crosses short or by a bridge already built, and goes round settlements and shrines), smoothed,
/// given a gentle height profile with its grade held down, then cut and filled into the land so it lies in a bed
/// with sloping shoulders. Water is crossed on stone bridges.
/// <para>
/// Where a road reaches a settlement it ends at a gate on the pad's edge, coming straight in for the last stretch;
/// the street carries on inside (see Region3D.Streets). A road that meets or shares its way with one already laid
/// joins it (a junction) instead of running beside it. A road ending at a shrine or a wild place ends in a small
/// clearing short of it; one leaving the region runs to the edge.
/// </para>
/// </summary>
internal sealed partial class Region3D
{
    private enum EndKind { Free, Edge, Gate, Clearing, Junction }

    private struct LegEnd
    {
        public EndKind Kind;
        /// <summary>Where the road ends exactly (the gate, the edge, the clearing's ring).</summary>
        public Vector2 At;
        /// <summary>Where the routed part meets the straight last stretch (= At when there is none).</summary>
        public Vector2 Approach;
        public int Pad;
        public float Bearing;
    }

    /// <summary>A stretch of one of the game's roads between two ends, with the game's own line along it.</summary>
    private sealed class Leg
    {
        public LegEnd A, B;
        public readonly List<Vector2> Line = new();
    }

    private sealed class RoadPath
    {
        public readonly List<Vector3> P = new();
        public readonly List<bool> Bridge = new();
        /// <summary>Samples left out (a crossing too long to bridge: the road stops at the shore).</summary>
        public readonly List<bool> Skip = new();
        public EndKind KindA, KindB;
    }

    private readonly List<RoadPath> paths = new();

    /// <summary>Streets inside the settlements, from each gate to the middle (drawn paved).</summary>
    public Mesh3D Streets = new();

    /// <summary>Gate bearings by pad index (sorted), where roads reach a settlement's edge.</summary>
    private readonly Dictionary<int, List<float>> padGates = new();

    /// <summary>Where one road joins another (local metres), and the clearings roads end in before a shrine.</summary>
    private readonly List<Vector2> junctions = new();
    private readonly List<(Vector2 At, float R, float Y)> clearings = new();

    /// <summary>
    /// The bearings (radians, atan2(x, z) about the pad's centre) at which roads reach a place's edge, for its
    /// model to put its gates there. Known once the roads are built (before any place is modelled).
    /// </summary>
    private IReadOnlyList<float> GatesOf(Pad p)
    {
        for (int i = 0; i < Pads.Count; i++)
            if (Pads[i].Place.Id == p.Place.Id)
                return padGates.TryGetValue(i, out var g) ? g : Array.Empty<float>();
        return Array.Empty<float>();
    }

    /// <summary>Bridges over rivers, lakes and inlets the roads cross.</summary>
    public Mesh3D Bridges = new();

    /// <summary>Metres from each vertex to the nearest road (large where there is none).</summary>
    private float[] roadNear = Array.Empty<float>();

    private const float RoadHalf = 2.0f, SampleM = 3f, MaxGrade = 0.15f, WaterLine = 0.4f;

    /// <summary>Ground kept clear round a place with no footprint (a spirit vein, a wild place), and the clearing a road ends in there.</summary>
    private const float ShrineKeep = 25f, ClearR = 7f;

    /// <summary>The straight last stretch into a gate, and the deck's least height (clear of the water) and longest span.</summary>
    private const float GateRun = 14f, DeckMin = 2.2f, MaxSpan = 150f;

    private float CellM => stepG * M;
    private float HalfM => q * stepG * M / 2;

    private static readonly Color RoadDirt = Palette.Hex(0xa89272), RoadEdge = Palette.Hex(0x86735a), RoadRut = Palette.Hex(0x947f62),
        Verge = Palette.Hex(0x8e8a5e), BridgeStone = Palette.Hex(0x9c958a), BridgeDark = Palette.Hex(0x6e6a64), BridgeDeck = Palette.Hex(0x8a7058);

    // Routing state: the cost of passing a settlement or a shrine, and where roads already run.
    private float[] avoidPad = Array.Empty<float>(), avoidShrine = Array.Empty<float>();
    private int[] shrineOf = Array.Empty<int>(), claim = Array.Empty<int>();
    /// <summary>The ground's height under the road that claimed each vertex (to tell a road on a ledge from one beside you).</summary>
    private float[] claimH = Array.Empty<float>();
    private bool[] used = Array.Empty<bool>();

    private void BuildRoads()
    {
        int n = q + 1;
        roadNear = new float[n * n];
        Array.Fill(roadNear, 9999f);
        PrepareRouting();
        var legs = new List<Leg>();
        var area = new Rect2(originG, new Vector2(q * stepG, q * stepG)).Grow(f.Cell * 2);
        foreach (Road road in Atlas.Roads)
        {
            if (road.Sea || !road.Bounds.Intersects(area))
                continue;
            legs.AddRange(Legs(road));
        }
        PlaceGates(legs);
        var served = new HashSet<(int Pad, int Key)>();
        foreach (Leg leg in legs)
            LayLeg(leg, served);
        Carve();
    }

    private (float X, float Z) NodePos(int k) => (-HalfM + (k % (q + 1)) * CellM, -HalfM + (k / (q + 1)) * CellM);

    private Vector2 NodeV(int k)
    {
        var (x, z) = NodePos(k);
        return new Vector2(x, z);
    }

    private int NodeAt(float x, float z)
    {
        int i = Math.Clamp((int)MathF.Round((x + HalfM) / CellM), 0, q), j = Math.Clamp((int)MathF.Round((z + HalfM) / CellM), 0, q);
        return i + j * (q + 1);
    }

    private Vector2 PadC(int i)
    {
        Vector3 l = Local(Pads[i].G, 0);
        return new Vector2(l.X, l.Z);
    }

    /// <summary>Per vertex: what crossing a settlement or a shrine's ground costs a road.</summary>
    private void PrepareRouting()
    {
        int n = q + 1;
        avoidPad = new float[n * n];
        avoidShrine = new float[n * n];
        shrineOf = new int[n * n];
        claim = new int[n * n];
        claimH = new float[n * n];
        used = new bool[n * n];
        Array.Fill(shrineOf, -1);
        Array.Fill(claim, -1);
        for (int pi = 0; pi < Pads.Count; pi++)
        {
            Pad p = Pads[pi];
            if (p.R <= 0 && p.Place.Type is not (LocationType.SpiritVein or LocationType.Wilderness))
                continue;
            Vector2 c = PadC(pi);
            float reach = p.R > 0 ? p.R + 4f : ShrineKeep;
            int r = (int)MathF.Ceiling(reach / CellM) + 1, ci = NodeAt(c.X, c.Y) % n, cj = NodeAt(c.X, c.Y) / n;
            for (int j = Math.Max(0, cj - r); j <= Math.Min(q, cj + r); j++)
                for (int i = Math.Max(0, ci - r); i <= Math.Min(q, ci + r); i++)
                {
                    int k = i + j * n;
                    float d = NodeV(k).DistanceTo(c);
                    if (d >= reach)
                        continue;
                    if (p.R > 0)
                        avoidPad[k] = 400f;
                    else
                    {
                        float v = d < ShrineKeep - 6f ? 300f : 60f;
                        if (v > avoidShrine[k])
                        {
                            avoidShrine[k] = v;
                            shrineOf[k] = pi;
                        }
                    }
                }
        }
    }

    /// <summary>Which pad (index) holds the place, or -1.</summary>
    private int PadOf(int placeId)
    {
        for (int i = 0; i < Pads.Count; i++)
            if (Pads[i].Place.Id == placeId)
                return i;
        return -1;
    }

    /// <summary>
    /// The game's road inside the region cut into legs: each piece of its line that runs outside every settlement,
    /// with how it ends at either side (a gate, the region's edge, a clearing before a shrine, or nothing).
    /// </summary>
    private List<Leg> Legs(Road road)
    {
        var legs = new List<Leg>();
        float lim = HalfM - CellM * 1.5f;
        var s = new List<Vector2>();
        for (int k = 0; k + 1 < road.Points.Length; k++)
        {
            Vector3 a3 = Local(road.Points[k], 0), b3 = Local(road.Points[k + 1], 0);
            Vector2 a = new(a3.X, a3.Z), b = new(b3.X, b3.Z);
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 4f));
            for (int t = k == 0 ? 0 : 1; t <= steps; t++)
                s.Add(a.Lerp(b, t / (float)steps));
        }
        if (s.Count < 2)
            return legs;
        bool Out(Vector2 p) => MathF.Abs(p.X) >= lim || MathF.Abs(p.Y) >= lim;
        int State(Vector2 p)
        {
            if (Out(p))
                return -2;
            for (int i = 0; i < Pads.Count; i++)
                if (Pads[i].R > 0 && p.DistanceTo(PadC(i)) < Pads[i].R)
                    return i;
            return -1;
        }
        var st = s.Select(State).ToArray();
        int padA = PadOf(road.A), padB = PadOf(road.B);
        for (int a = 0; a < s.Count; a++)
        {
            if (st[a] != -1)
                continue;
            int b = a;
            while (b + 1 < s.Count && st[b + 1] == -1)
                b++;
            var leg = new Leg();
            for (int k = a; k <= b; k++)
                leg.Line.Add(s[k]);
            leg.A = EndOf(s, st, a, a - 1, padA, lim, leg.Line, false);
            leg.B = EndOf(s, st, b, b + 1, padB, lim, leg.Line, true);
            a = b;
            float len = 0;
            for (int k = 1; k < leg.Line.Count; k++)
                len += leg.Line[k - 1].DistanceTo(leg.Line[k]);
            // A road that only grazes a settlement, or a scrap of line, is not a leg.
            if (leg.A.Kind == EndKind.Gate && leg.B.Kind == EndKind.Gate && leg.A.Pad == leg.B.Pad)
                continue;
            if (len < 12f && !(leg.A.Kind == EndKind.Gate && leg.B.Kind == EndKind.Gate))
                continue;
            legs.Add(leg);
        }
        return legs;
    }

    /// <summary>How a leg ends at sample <paramref name="k"/>, its neighbour beyond being <paramref name="beyond"/>.</summary>
    private LegEnd EndOf(List<Vector2> s, int[] st, int k, int beyond, int terminus, float lim, List<Vector2> line, bool atEnd)
    {
        var e = new LegEnd { Kind = EndKind.Free, At = s[k], Approach = s[k], Pad = -1 };
        // Toward the leg's inside from this end: a point some way along the game's line.
        Vector2 Inward(float dist)
        {
            float run = 0;
            for (int t = 1; t < line.Count; t++)
            {
                int i0 = atEnd ? line.Count - t : t - 1, i1 = atEnd ? line.Count - 1 - t : t;
                run += line[i0].DistanceTo(line[i1]);
                if (run >= dist)
                    return line[i1];
            }
            return atEnd ? line[0] : line[^1];
        }
        if (beyond >= 0 && beyond < s.Count)
        {
            if (st[beyond] == -2)
            {
                // Leaving the region: straight out to the edge, square to it.
                Vector2 o = s[beyond], i = s[k];
                for (int it = 0; it < 20; it++)
                {
                    Vector2 m = (o + i) / 2;
                    if (MathF.Abs(m.X) >= lim || MathF.Abs(m.Y) >= lim) o = m; else i = m;
                }
                float edge = HalfM - 0.05f;
                e.Kind = EndKind.Edge;
                e.Approach = i;
                e.At = MathF.Abs(i.X) >= MathF.Abs(i.Y) ? new Vector2(MathF.Sign(i.X) * edge, i.Y) : new Vector2(i.X, MathF.Sign(i.Y) * edge);
                return e;
            }
            // Into a settlement: where the line crosses its edge.
            int pi = st[beyond];
            Vector2 c = PadC(pi), pin = s[beyond], pout = s[k];
            for (int it = 0; it < 20; it++)
            {
                Vector2 m = (pin + pout) / 2;
                if (m.DistanceTo(c) < Pads[pi].R) pin = m; else pout = m;
            }
            e.Kind = EndKind.Gate;
            e.Pad = pi;
            e.Bearing = MathF.Atan2(pout.X - c.X, pout.Y - c.Y);
            return e;
        }
        // The road's own end: the place it leads to.
        if (terminus < 0)
            return e;
        Pad p = Pads[terminus];
        Vector2 pc = PadC(terminus);
        if (p.R > 0)
        {
            // The place was moved off its spot (pushed clear of a neighbour): come to its nearest side.
            Vector2 toward = Inward(p.R + 20f);
            if (toward.DistanceTo(pc) < p.R + 1f)
                return e;
            e.Kind = EndKind.Gate;
            e.Pad = terminus;
            e.Bearing = MathF.Atan2(toward.X - pc.X, toward.Y - pc.Y);
            return e;
        }
        if (p.Place.Type is LocationType.SpiritVein or LocationType.Wilderness && s[k].DistanceTo(pc) < 40f)
        {
            Vector2 dir = (Inward(ShrineKeep + 8f) - pc).Normalized();
            if (dir == Vector2.Zero)
                dir = Vector2.Right;
            e.Kind = EndKind.Clearing;
            e.Pad = terminus;
            e.At = pc + dir * (ClearR - 1f);
            e.Approach = pc + dir * (ShrineKeep - 3f);
        }
        return e;
    }

    /// <summary>
    /// Each settlement's gates: the bearings its roads arrive at, those within ~40 degrees made one gate, so roads
    /// from the same side come in together. A gate's road comes straight in over its last stretch.
    /// </summary>
    private void PlaceGates(List<Leg> legs)
    {
        var byPad = new SortedDictionary<int, List<(Leg Leg, bool B)>>();
        foreach (Leg leg in legs)
        {
            if (leg.A.Kind == EndKind.Gate)
                (byPad.TryGetValue(leg.A.Pad, out var l) ? l : byPad[leg.A.Pad] = new()).Add((leg, false));
            if (leg.B.Kind == EndKind.Gate)
                (byPad.TryGetValue(leg.B.Pad, out var l) ? l : byPad[leg.B.Pad] = new()).Add((leg, true));
        }
        foreach (var (pi, ends) in byPad)
        {
            var (gates, of) = ClusterBearings(ends.Select(x => x.B ? x.Leg.B.Bearing : x.Leg.A.Bearing).ToList(), 0.7f);
            padGates[pi] = gates;
            Pad p = Pads[pi];
            Vector2 c = PadC(pi);
            for (int k = 0; k < ends.Count; k++)
            {
                float b = gates[of[k]];
                Vector2 dir = new(MathF.Sin(b), MathF.Cos(b));
                // The straight run shortened where a neighbour stands close.
                float run = GateRun;
                while (run > 4f && Enumerable.Range(0, Pads.Count).Any(o => o != pi && Pads[o].R > 0 && (c + dir * (p.R + run)).DistanceTo(PadC(o)) < Pads[o].R + 4f))
                    run -= 2f;
                var e = ends[k].B ? ends[k].Leg.B : ends[k].Leg.A;
                e.Bearing = b;
                e.At = c + dir * p.R;
                e.Approach = c + dir * (p.R + run);
                if (ends[k].B) ends[k].Leg.B = e; else ends[k].Leg.A = e;
            }
        }
    }

    private static int GateKey(float bearing) => (int)MathF.Round(Wrap(bearing) * 1000f);

    /// <summary>
    /// Routes a leg over the land and lays what of it is new: where it runs on (or beside) a road already laid it
    /// is dropped, and the new stretches join that road at a junction.
    /// </summary>
    private void LayLeg(Leg leg, HashSet<(int Pad, int Key)> served)
    {
        Vector2 A = leg.A.Approach, B = leg.B.Approach;
        var mid = new List<Vector2>();
        var nodes = new List<int>();
        bool gateToGate = leg.A.Kind == EndKind.Gate && leg.B.Kind == EndKind.Gate;
        if (gateToGate && leg.A.At.DistanceTo(leg.B.At) < 2 * GateRun + 12f)
        {
            // Neighbours: gate to gate, straight.
            A = leg.A.At;
            B = leg.B.At;
        }
        if (A.DistanceTo(B) < 50f)
        {
            int steps = Math.Max(1, (int)(A.DistanceTo(B) / (CellM * 0.5f)));
            for (int t = 0; t <= steps; t++)
            {
                Vector2 p = A.Lerp(B, t / (float)steps);
                mid.Add(p);
                nodes.Add(NodeAt(p.X, p.Y));
            }
        }
        else
        {
            int exA = leg.A.Kind == EndKind.Clearing ? leg.A.Pad : -1, exB = leg.B.Kind == EndKind.Clearing ? leg.B.Pad : -1;
            var anchors = new List<Vector2> { A };
            float total = 0;
            for (int k = 1; k < leg.Line.Count; k++)
                total += leg.Line[k - 1].DistanceTo(leg.Line[k]);
            float run = 0, since = 0;
            for (int k = 1; k < leg.Line.Count; k++)
            {
                float d = leg.Line[k - 1].DistanceTo(leg.Line[k]);
                run += d;
                since += d;
                if (since < 140f || run < 40f || total - run < 40f)
                    continue;
                anchors.Add(Clear(leg.Line[k], exA, exB));
                since = 0;
            }
            anchors.Add(B);
            nodes.Add(NodeAt(A.X, A.Y));
            for (int k = 0; k + 1 < anchors.Count; k++)
            {
                int from = NodeAt(anchors[k].X, anchors[k].Y), to = NodeAt(anchors[k + 1].X, anchors[k + 1].Y);
                List<int> legNodes = Route(from, to, exA, exB) ?? new List<int> { from, to };
                for (int t = 1; t < legNodes.Count; t++)
                    if (legNodes[t] != nodes[^1])
                        nodes.Add(legNodes[t]);
            }
            if (nodes.Count < 2)
                nodes.Add(NodeAt(B.X, B.Y));
            // Straightened where the land allows (no saw-teeth of single grid steps), then laid out again on
            // points about a grid step apart.
            var line = Taut(nodes);
            line[0] = A;
            line[^1] = B;
            nodes.Clear();
            for (int k = 0; k + 1 < line.Count; k++)
            {
                int steps = Math.Max(1, (int)MathF.Round(line[k].DistanceTo(line[k + 1]) / CellM));
                for (int t = 0; t < steps; t++)
                {
                    Vector2 p = line[k].Lerp(line[k + 1], t / (float)steps);
                    mid.Add(p);
                    nodes.Add(NodeAt(p.X, p.Y));
                }
            }
            mid.Add(line[^1]);
            nodes.Add(NodeAt(B.X, B.Y));
        }

        // What runs on roads already laid: where one is claimed on the same ground (not on a ledge above or below
        // a cliff from this leg's way).
        int c = nodes.Count;
        var shared = new bool[c];
        for (int k = 0; k < c; k++)
            shared[k] = claim[nodes[k]] >= 0 && MathF.Abs(claimH[nodes[k]] - h[nodes[k]]) < 12f;
        bool FirstAt(LegEnd e, out (int, int) key)
        {
            key = (e.Pad, e.Kind == EndKind.Gate ? GateKey(e.Bearing) : -1);
            return e.Kind is EndKind.Gate or EndKind.Clearing && !served.Contains(key);
        }
        // The first road to a gate (or a clearing) always reaches it.
        if (FirstAt(leg.A, out var keyA))
        {
            for (int k = 0; k < Math.Min(3, c); k++)
                shared[k] = false;
            served.Add(keyA);
        }
        if (FirstAt(leg.B, out var keyB))
        {
            for (int k = Math.Max(0, c - 3); k < c; k++)
                shared[k] = false;
            served.Add(keyB);
        }
        for (int a = 0; a < c; a++)
        {
            if (shared[a])
                continue;
            int b = a;
            while (b + 1 < c && !shared[b + 1])
                b++;
            LayPiece(leg, mid, a, b, c, A, B);
            a = b;
        }
    }

    /// <summary>
    /// A routed way pulled taut: from each point, straight on to the furthest point ahead (up to ~70 m) that the
    /// land lets a road reach directly: no steeper than about 1 in 2.6 on the whole and no cliff on the way, no
    /// water the way did not already cross, no settlement or shrine ground. The grid's 8.5 m zigzags go; real
    /// bends and switchbacks stay.
    /// </summary>
    private List<Vector2> Taut(List<int> nodes)
    {
        // Spurs first: where the way runs out to a waypoint and comes back past where it was, cut the loop.
        for (int a = 0; a < nodes.Count; a++)
            for (int b = Math.Min(nodes.Count - 1, a + 40); b > a + 2; b--)
                if (NodeV(nodes[a]).DistanceTo(NodeV(nodes[b])) <= CellM * 1.5f)
                {
                    nodes.RemoveRange(a + 1, b - a - 1);
                    break;
                }
        var o = new List<Vector2> { NodeV(nodes[0]) };
        int i = 0;
        while (i < nodes.Count - 1)
        {
            int best = i + 1;
            for (int j = Math.Min(nodes.Count - 1, i + 8); j > i + 1; j--)
                if (Direct(nodes, i, j))
                {
                    best = j;
                    break;
                }
            o.Add(NodeV(nodes[best]));
            i = best;
        }
        return o;
    }

    private bool Direct(List<int> nodes, int i, int j)
    {
        Vector2 a = NodeV(nodes[i]), b = NodeV(nodes[j]);
        float len = a.DistanceTo(b);
        float ha = h[nodes[i]], hb = h[nodes[j]];
        if (MathF.Abs(hb - ha) / len > 0.38f)
            return false;
        bool wetBefore = false;
        for (int k = i; k <= j; k++)
            wetBefore |= h[nodes[k]] < WaterLine;
        int n = Math.Max(2, (int)(len / 3f));
        float prev = ha;
        for (int s = 1; s <= n; s++)
        {
            Vector2 p = a.Lerp(b, s / (float)n);
            float y = SampleH(p.X, p.Y);
            if (MathF.Abs(y - prev) / (len / n) > 0.6f || (y < WaterLine && !wetBefore))
                return false;
            int g = NodeAt(p.X, p.Y);
            if (avoidPad[g] > 0 || avoidShrine[g] > 0 && avoidShrine[nodes[i]] <= 0 && avoidShrine[nodes[j]] <= 0)
                return false;
            prev = y;
        }
        return true;
    }

    /// <summary>An anchor moved off a settlement's ground or a shrine's (unless it is the road's own shrine).</summary>
    private Vector2 Clear(Vector2 p, int exA, int exB)
    {
        for (int i = 0; i < Pads.Count; i++)
        {
            Pad pd = Pads[i];
            float keep = pd.R > 0 ? pd.R + 12f : pd.Place.Type is LocationType.SpiritVein or LocationType.Wilderness && i != exA && i != exB ? ShrineKeep + 6f : 0f;
            if (keep <= 0)
                continue;
            Vector2 c = PadC(i);
            float d = p.DistanceTo(c);
            if (d < keep)
                p = c + (d > 0.1f ? (p - c) / d : Vector2.Right) * keep;
        }
        float lim = HalfM - CellM * 2;
        return new Vector2(Math.Clamp(p.X, -lim, lim), Math.Clamp(p.Y, -lim, lim));
    }

    /// <summary>Lays the stretch [a..b] of a routed leg, with its true ends or junctions with the roads it meets.</summary>
    private void LayPiece(Leg leg, List<Vector2> mid, int a, int b, int c, Vector2 A, Vector2 B)
    {
        var pts = mid.GetRange(a, b - a + 1);
        EndKind ka = a == 0 ? leg.A.Kind : EndKind.Junction, kb = b == c - 1 ? leg.B.Kind : EndKind.Junction;
        float? pinA = null, pinB = null;
        Vector2? head = null, tail = null;
        if (ka == EndKind.Junction)
        {
            if (JoinPoint(mid[a - 1], pts[0]) is { } j)
            {
                pts.Insert(0, j.P);
                pinA = j.Y;
            }
            else
                ka = EndKind.Free;
        }
        else
            (head, pinA) = EndExtra(leg.A, A);
        if (kb == EndKind.Junction)
        {
            if (JoinPoint(mid[b + 1], pts[^1]) is { } j)
            {
                pts.Add(j.P);
                pinB = j.Y;
            }
            else
                kb = EndKind.Free;
        }
        else
            (tail, pinB) = EndExtra(leg.B, B);
        float len = 0;
        for (int k = 1; k < pts.Count; k++)
            len += pts[k - 1].DistanceTo(pts[k]);
        if (head is { } h0) len += h0.DistanceTo(pts[0]);
        if (tail is { } t0) len += t0.DistanceTo(pts[^1]);
        if (len < (ka == EndKind.Gate || kb == EndKind.Gate ? 2f : 8f))
            return;
        RoadPath path = Shape(pts, head, tail, pinA, pinB);
        path.KindA = ka;
        path.KindB = kb;
        if (path.P.Count < 2)
            return;
        int id = paths.Count;
        paths.Add(path);
        if (ka == EndKind.Junction) junctions.Add(pts[0]);
        if (kb == EndKind.Junction) junctions.Add(pts[^1]);
        foreach (LegEnd e in new[] { ka == EndKind.Clearing ? leg.A : default, kb == EndKind.Clearing ? leg.B : default })
            if (e.Kind == EndKind.Clearing)
            {
                // The clearing's ring path is drawn over the road's end: there both take the road's earth.
                junctions.Add(e.At);
                if (!clearings.Any(x => x.At.DistanceTo(PadC(e.Pad)) < 1f))
                    clearings.Add((PadC(e.Pad), ClearR, Pads[e.Pad].Y));
            }
        // Claim its ground: later roads join it instead of running beside it, and prefer to follow it.
        int n = q + 1;
        for (int k = 0; k < path.P.Count; k++)
        {
            if (path.Skip[k])
                continue;
            Vector3 p = path.P[k];
            int nk = NodeAt(p.X, p.Z), i = nk % n, jj = nk / n;
            used[nk] = true;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int ii = i + di, j2 = jj + dj;
                    if (ii >= 0 && j2 >= 0 && ii <= q && j2 <= q && claim[ii + j2 * n] < 0)
                    {
                        claim[ii + j2 * n] = id;
                        claimH[ii + j2 * n] = h[nk];
                    }
                }
            if (k > 0 && !path.Skip[k - 1])
                roadSegs.Add((new Vector2(path.P[k - 1].X, path.P[k - 1].Z), new Vector2(p.X, p.Z)));
        }
    }

    /// <summary>The straight last stretch past the routed part (to the gate, the edge, the clearing) and the height pinned there.</summary>
    private (Vector2? Extra, float? Pin) EndExtra(LegEnd e, Vector2 routedEnd) => e.Kind switch
    {
        EndKind.Gate => (routedEnd.DistanceTo(e.At) > 0.3f ? e.At : null, Pads[e.Pad].Y),
        EndKind.Edge => (e.At, null),
        EndKind.Clearing => (e.At, Pads[e.Pad].Y),
        _ => (null, null),
    };

    /// <summary>
    /// Where a stretch joins a road already laid: the point on that road (off its bridges) nearest the shared node,
    /// with the road's height there.
    /// </summary>
    private (Vector2 P, float Y)? JoinPoint(Vector2 sharedNode, Vector2 from)
    {
        float best = 30f;
        (Vector2, float)? hit = null;
        foreach (RoadPath p in paths)
            for (int k = 0; k + 1 < p.P.Count; k++)
            {
                if (p.Bridge[k] || p.Bridge[k + 1] || p.Skip[k] || p.Skip[k + 1])
                    continue;
                Vector2 a = new(p.P[k].X, p.P[k].Z), b = new(p.P[k + 1].X, p.P[k + 1].Z), ab = b - a;
                float t = Math.Clamp((sharedNode - a).Dot(ab) / Math.Max(ab.LengthSquared(), 1e-4f), 0f, 1f);
                Vector2 q2 = a + ab * t;
                float d = q2.DistanceTo(sharedNode);
                float py = Mathf.Lerp(p.P[k].Y, p.P[k + 1].Y, t);
                if (d < best)
                {
                    best = d;
                    hit = (q2, py);
                }
            }
        if (hit is { } h && h.Item1.DistanceTo(from) > 40f)
            return null;
        return hit;
    }

    private static readonly (int Di, int Dj)[] Steps =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
        (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2),
    };

    /// <summary>
    /// The way between two waypoints over the land: each step costs its length, much more when steep (grade
    /// squared, so a road would rather wind than climb straight), a great deal over open water (so it crosses
    /// where the water is narrowest, and pays again for each crossing), little where a road already runs (so
    /// roads share their way and their bridges), a lot on a settlement's ground or by a shrine, and a little for
    /// straying from the game's own line.
    /// </summary>
    private List<int>? Route(int from, int to, int exA, int exB)
    {
        int n = q + 1;
        int fi = from % n, fj = from / n, ti = to % n, tj = to / n;
        int pad = 26;
        int i0 = Math.Max(0, Math.Min(fi, ti) - pad), i1 = Math.Min(q, Math.Max(fi, ti) + pad);
        int j0 = Math.Max(0, Math.Min(fj, tj) - pad), j1 = Math.Min(q, Math.Max(fj, tj) + pad);
        int w = i1 - i0 + 1, hgt = j1 - j0 + 1;
        var cost = new float[w * hgt];
        var prev = new int[w * hgt];
        Array.Fill(cost, float.MaxValue);
        Array.Fill(prev, -1);
        var open = new PriorityQueue<int, float>();
        int L(int i, int j) => (i - i0) + (j - j0) * w;
        Vector2 A = NodeV(from), B = NodeV(to);
        Vector2 ab = B - A;
        float abl = Math.Max(ab.LengthSquared(), 1f);
        cost[L(fi, fj)] = 0;
        open.Enqueue(L(fi, fj), 0);
        int goal = L(ti, tj);
        while (open.TryDequeue(out int cur, out _))
        {
            if (cur == goal)
                break;
            int ci = cur % w + i0, cj = cur / w + j0;
            float c0 = cost[cur];
            float hc = h[ci + cj * n];
            foreach (var (di, dj) in Steps)
            {
                int ni = ci + di, nj = cj + dj;
                if (ni < i0 || ni > i1 || nj < j0 || nj > j1)
                    continue;
                int gk = ni + nj * n;
                float hn = h[gk];
                float len = CellM * MathF.Sqrt(di * di + dj * dj);
                float grade = MathF.Abs(hn - hc) / len;
                float c = len * (1f + 28f * grade * grade);
                if (grade > 0.4f)
                    c += len * 25f;
                if (used[gk])
                    c *= 0.45f;
                if (hn < WaterLine)
                {
                    c += len * (used[gk] ? 0.5f : 30f);
                    if (hc >= WaterLine && !used[gk])
                        c += 250f;
                }
                c += len * avoidPad[gk];
                if (avoidShrine[gk] > 0)
                    // A road ending at this shrine may come to its clearing's approach, but not cut across it.
                    c += len * (shrineOf[gk] != exA && shrineOf[gk] != exB ? avoidShrine[gk] : avoidShrine[gk] > 100f ? 40f : 0f);
                var p = NodeV(gk);
                float t = Math.Clamp((p - A).Dot(ab) / abl, 0f, 1f);
                float dev = p.DistanceTo(A + ab * t);
                c += len * MathF.Min(dev * dev * 0.00004f, 4f);
                int nk = L(ni, nj);
                float nc = c0 + c;
                if (nc >= cost[nk])
                    continue;
                cost[nk] = nc;
                prev[nk] = cur;
                float hx = (ni - ti) * CellM, hz = (nj - tj) * CellM;
                open.Enqueue(nk, nc + 0.5f * MathF.Sqrt(hx * hx + hz * hz));
            }
        }
        if (prev[goal] < 0 && goal != L(fi, fj))
            return null;
        var path = new List<int>();
        for (int k = goal; k >= 0; k = prev[k])
        {
            path.Add((k % w + i0) + (k / w + j0) * n);
            if (k == L(fi, fj))
                break;
        }
        path.Reverse();
        return path;
    }

    /// <summary>
    /// The routed points made into a road: corners rounded (Chaikin), the straight last stretches added, points
    /// every 3 m, and a height profile that is smoothed, level by the settlements, pinned at gates and junctions,
    /// held to the grade limit, and over water a bridge deck.
    /// </summary>
    private RoadPath Shape(List<Vector2> mid, Vector2? head, Vector2? tail, float? pinA, float? pinB)
    {
        var pts = new List<Vector2>(mid);
        for (int it = 0; it < 3 && pts.Count > 2; it++)
        {
            var nxt = new List<Vector2> { pts[0] };
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                nxt.Add(pts[k].Lerp(pts[k + 1], 0.25f));
                nxt.Add(pts[k].Lerp(pts[k + 1], 0.75f));
            }
            nxt.Add(pts[^1]);
            pts = nxt;
        }
        if (head is { } hd)
            pts.Insert(0, hd);
        if (tail is { } tl)
            pts.Add(tl);
        // Even spacing, both ends exact.
        var even = new List<Vector2> { pts[0] };
        float carry = 0;
        for (int k = 0; k + 1 < pts.Count; k++)
        {
            Vector2 a = pts[k], b = pts[k + 1];
            float len = a.DistanceTo(b);
            if (len < 1e-4f)
                continue;
            float d = SampleM - carry;
            while (d <= len)
            {
                even.Add(a.Lerp(b, d / len));
                d += SampleM;
            }
            carry = len - (d - SampleM);
        }
        if (even[^1].DistanceTo(pts[^1]) > 0.8f)
            even.Add(pts[^1]);
        else
            even[^1] = pts[^1];

        int c = even.Count;
        var y = new float[c];
        var wet = new bool[c];
        var fixd = new bool[c];
        for (int k = 0; k < c; k++)
        {
            y[k] = SampleH(even[k].X, even[k].Y);
            wet[k] = y[k] < WaterLine;
        }
        if (pinA != null) wet[0] = false;
        if (pinB != null) wet[c - 1] = false;
        // Smooth the line of the road over ~30 m.
        for (int pass = 0; pass < 3; pass++)
        {
            var sm = (float[])y.Clone();
            for (int k = 0; k < c; k++)
            {
                if (wet[k])
                    continue;
                float sum = 0;
                int cnt = 0;
                for (int d = -5; d <= 5; d++)
                {
                    int kk = k + d;
                    if (kk < 0 || kk >= c || wet[kk])
                        continue;
                    sum += y[kk];
                    cnt++;
                }
                sm[k] = sum / cnt;
            }
            y = sm;
        }
        // Level by the settlements (their shoulder), pinned at gates and junctions.
        for (int k = 0; k < c; k++)
            for (int i = 0; i < Pads.Count; i++)
                if (Pads[i].R > 0 && even[k].DistanceTo(PadC(i)) < Pads[i].R + Shoulder)
                {
                    y[k] = Pads[i].Y;
                    fixd[k] = even[k].DistanceTo(PadC(i)) < Pads[i].R + 0.5f;
                }
        if (pinA is { } ya) { y[0] = ya; fixd[0] = true; }
        if (pinB is { } yb) { y[c - 1] = yb; fixd[c - 1] = true; }
        var run = new float[c];
        for (int k = 1; k < c; k++)
            run[k] = even[k - 1].DistanceTo(even[k]);
        HoldGrade(y, wet, fixd, MaxGrade, run);
        for (int k = 0; k < c; k++)
            if (!wet[k])
                y[k] = MathF.Max(y[k], 0.7f);
        var bridge = new bool[c];
        var skip = new bool[c];
        BridgeProfile(y, wet, bridge, skip, SampleM, MaxGrade, DeckMin, MaxSpan);
        var path = new RoadPath();
        for (int k = 0; k < c; k++)
        {
            path.P.Add(new Vector3(even[k].X, y[k], even[k].Y));
            path.Bridge.Add(bridge[k]);
            path.Skip.Add(skip[k]);
        }
        return path;
    }

    private float Dist(Pad p, Vector2 local)
    {
        Vector3 c = Local(p.G, 0);
        return new Vector2(c.X, c.Z).DistanceTo(local);
    }

    /// <summary>The heightmap at a local point (bilinear), before the drawn triangles.</summary>
    private float SampleH(float x, float z)
    {
        float fx = Math.Clamp((x + HalfM) / CellM, 0f, q - 0.001f), fz = Math.Clamp((z + HalfM) / CellM, 0f, q - 0.001f);
        int i = (int)fx, j = (int)fz;
        fx -= i;
        fz -= j;
        return Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), fx), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), fx), fz);
    }

    /// <summary>
    /// Cut and fill: the land within ~16 m of a road is drawn to the road's profile, fully under it (on a bridge's
    /// banks that builds the embankment up to the abutment; the land under the deck itself is left alone), and
    /// each clearing levelled. Never into the water, never on a settlement's pad.
    /// </summary>
    private void Carve()
    {
        int n = q + 1;
        var weight = new float[n * n];
        var target = new float[n * n];
        int r = (int)MathF.Ceiling(16f / CellM);
        void Pull(Vector2 p, float py, float full, float fade, bool near)
        {
            int ci = (int)MathF.Round((p.X + HalfM) / CellM), cj = (int)MathF.Round((p.Y + HalfM) / CellM);
            int rr = (int)MathF.Ceiling((full + fade) / CellM);
            for (int dj = -rr; dj <= rr; dj++)
                for (int di = -rr; di <= rr; di++)
                {
                    int i = ci + di, j = cj + dj;
                    if (i < 0 || j < 0 || i > q || j > q)
                        continue;
                    int v = i + j * n;
                    float d = new Vector2(-HalfM + i * CellM - p.X, -HalfM + j * CellM - p.Y).Length();
                    if (near && d < roadNear[v])
                        roadNear[v] = d;
                    if (py <= -999f)
                        continue;
                    float w = d < full ? 1f : 1f - Smooth((d - full) / fade);
                    if (w > weight[v])
                    {
                        weight[v] = w;
                        target[v] = py;
                    }
                }
        }
        foreach (RoadPath path in paths)
            for (int k = 0; k < path.P.Count; k++)
            {
                if (path.Skip[k])
                    continue;
                Vector3 p = path.P[k];
                Pull(new Vector2(p.X, p.Z), path.Bridge[k] ? -1000f : p.Y - 0.1f, RoadHalf + 1.5f, 12.5f, true);
            }
        foreach (var (at, cr, cy) in clearings)
            Pull(at, cy - 0.05f, cr + 1f, 9f, false);
        for (int v = 0; v < n * n; v++)
        {
            if (weight[v] <= 0)
                continue;
            if (h[v] < WaterLine)
                continue;
            var (x, z) = NodePos(v);
            bool onPad = false;
            foreach (Pad p in Pads)
                if (p.R > 0 && Dist(p, new Vector2(x, z)) < p.R)
                {
                    onPad = true;
                    break;
                }
            if (!onPad)
                h[v] = Mathf.Lerp(h[v], target[v], weight[v]);
        }
    }

    /// <summary>
    /// The road surface: worn edges, a lighter crown with two ruts, laid on the carved bed with mitred joints;
    /// bridges in stone. A road that joins another sits a hair below it at the junction, so the through road's
    /// surface covers the join.
    /// </summary>
    private void RoadMesh()
    {
        var m = new Mesh3D();
        var b = new Mesh3D();
        float[] across = { -RoadHalf - 1.2f, -RoadHalf * 0.55f, 0f, RoadHalf * 0.55f, RoadHalf + 1.2f };
        foreach (RoadPath path in paths)
        {
            int c = path.P.Count;
            var flat = path.P.Select(p => new Vector2(p.X, p.Z)).ToList();
            Vector2[] side = Mitres(flat);
            var along = new float[c];
            for (int k = 1; k < c; k++)
                along[k] = along[k - 1] + flat[k - 1].DistanceTo(flat[k]);
            float Lift(int k)
            {
                float low = 0;
                if (path.KindA == EndKind.Junction)
                    low = MathF.Max(low, 1f - Smooth((along[k] - 5f) / 6f));
                if (path.KindB == EndKind.Junction)
                    low = MathF.Max(low, 1f - Smooth((along[c - 1] - along[k] - 5f) / 6f));
                return 0.12f - 0.05f * low;
            }
            Vector3 At(int k, float off)
            {
                Vector3 p = path.P[k];
                Vector2 q2 = flat[k] + side[k] * off;
                float y = MathF.Max(p.Y, SurfaceY(q2.X, q2.Y)) + Lift(k) + (MathF.Abs(off) > RoadHalf ? -0.06f : 0f);
                return new Vector3(q2.X, y, q2.Y);
            }
            for (int k = 0; k + 1 < c; k++)
            {
                if (path.Skip[k] || path.Skip[k + 1])
                    continue;
                if (path.Bridge[k] || path.Bridge[k + 1])
                {
                    BridgeSpan(b, path, k, side);
                    continue;
                }
                float s0 = along[k], s1 = along[k + 1];
                for (int s = 0; s + 1 < across.Length; s++)
                    RoadQuad(m, At(k, across[s]), At(k + 1, across[s]), At(k + 1, across[s + 1]), At(k, across[s + 1]),
                        new Vector2(across[s], s0), new Vector2(across[s], s1), new Vector2(across[s + 1], s1), new Vector2(across[s + 1], s0));
            }
        }
        Roads = m;
        Bridges = b;
        Clearings(m);
    }

    /// <summary>A piece of road for the road shader: UV (metres across, metres along), the land's colour and horizon.</summary>
    private void RoadQuad(Mesh3D m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        RoadTri(m, a, ua, b, ub, c, uc);
        RoadTri(m, a, ua, c, uc, d, ud);
    }

    /// <summary>
    /// One triangle for the road shader, wound to face up. Each corner carries the land's colour under it (lit and
    /// shaded like the land) with the horizon in its alpha; by a junction that colour turns to the road's own
    /// earth, so the through road's frayed edge does not draw a line of grass across the road that joins it.
    /// </summary>
    private void RoadTri(Mesh3D m, Vector3 p0, Vector2 u0, Vector3 p1, Vector2 u1, Vector3 p2, Vector2 u2)
    {
        void Corner(Vector3 p, Vector2 uv)
        {
            int k = NodeAt(p.X, p.Z);
            int i = k % (q + 1), j = k / (q + 1);
            Color col = FaceColor(V(i, j), Normal(i, j), i, j);
            float occl = ao[k];
            col = new Color(col.R * Mathf.Lerp(0.62f, 1f, occl), col.G * Mathf.Lerp(0.64f, 1f, occl), col.B * Mathf.Lerp(0.8f, 1f, occl));
            float jn = 99f;
            foreach (Vector2 jp in junctions)
                jn = MathF.Min(jn, jp.DistanceTo(new Vector2(p.X, p.Z)));
            if (jn < 7f)
                col = col.Lerp(RoadDirt.Darkened(0.04f), 1f - Smooth((jn - 4f) / 3f));
            col.A = 1f - horizon[k];
            m.V.Add(p);
            m.N.Add(Normal(i, j));
            m.C.Add(col);
            m.U.Add(uv);
        }
        // Godot's front: (c - a) x (b - a) along the normal.
        if ((p2 - p0).Cross(p1 - p0).Y >= 0)
        {
            Corner(p0, u0); Corner(p1, u1); Corner(p2, u2);
        }
        else
        {
            Corner(p0, u0); Corner(p2, u2); Corner(p1, u1);
        }
    }

    /// <summary>The deck's walking surface above the profile line (level with the road's surface where they meet).</summary>
    private const float DeckLift = 0.14f;

    /// <summary>
    /// One 3 m piece of a stone bridge, mitred to the next: deck, its edges and underside, parapets that follow the
    /// deck's slope, posts, and a pier from the river bed every few pieces.
    /// </summary>
    private void BridgeSpan(Mesh3D m, RoadPath path, int k, Vector2[] side)
    {
        float hw = RoadHalf + 0.6f;
        Vector3 p0 = path.P[k] + new Vector3(0, DeckLift, 0), p1 = path.P[k + 1] + new Vector3(0, DeckLift, 0);
        Vector3 s0 = new(side[k].X, 0, side[k].Y), s1 = new(side[k + 1].X, 0, side[k + 1].Y);
        Vector3 down = new(0, -0.85f, 0);
        Vector3 fwd = (p1 - p0).Normalized();
        deckSegs.Add((p0, p1));
        // Deck, edges and underside.
        m.QuadFacing(p0 + s0 * hw, p1 + s1 * hw, p1 - s1 * hw, p0 - s0 * hw, Vector3.Up, BridgeDeck);
        m.QuadFacing(p0 + s0 * hw, p1 + s1 * hw, p1 + s1 * hw + down, p0 + s0 * hw + down, s0, BridgeStone);
        m.QuadFacing(p0 - s0 * hw, p1 - s1 * hw, p1 - s1 * hw + down, p0 - s0 * hw + down, -s0, BridgeStone);
        m.QuadFacing(p0 + s0 * hw + down, p1 + s1 * hw + down, p1 - s1 * hw + down, p0 - s0 * hw + down, Vector3.Down, BridgeDark);
        // Parapets: a low wall each side, sloping with the deck.
        const float ph = 0.75f, pt = 0.35f;
        Vector3 up = new(0, ph, 0);
        foreach (float sg in new[] { 1f, -1f })
        {
            Vector3 o0 = p0 + s0 * (hw * sg), o1 = p1 + s1 * (hw * sg), i0 = p0 + s0 * ((hw - pt) * sg), i1 = p1 + s1 * ((hw - pt) * sg);
            Vector3 outward = s0 * sg;
            m.QuadFacing(o0, o1, o1 + up, o0 + up, outward, BridgeStone);
            m.QuadFacing(i0, i1, i1 + up, i0 + up, -outward, BridgeStone.Darkened(0.03f));
            m.QuadFacing(o0 + up, o1 + up, i1 + up, i0 + up, Vector3.Up, BridgeStone.Lightened(0.05f));
            bool first = k == 0 || !(path.Bridge[k - 1] || path.Bridge[k]) || path.Skip[k - 1];
            bool last = k + 2 >= path.P.Count || !(path.Bridge[k + 1] || path.Bridge[k + 2]) || path.Skip[k + 2];
            if (first)
                m.QuadFacing(o0, i0, i0 + up, o0 + up, -fwd, BridgeStone);
            if (last)
                m.QuadFacing(o1, i1, i1 + up, o1 + up, fwd, BridgeStone);
        }
        float rot = MathF.Atan2(p1.X - p0.X, p1.Z - p0.Z);
        bool firstPiece = k == 0 || !(path.Bridge[k - 1] || path.Bridge[k]);
        bool lastPiece = k + 2 >= path.P.Count || !(path.Bridge[k + 1] || path.Bridge[k + 2]);
        // Abutments: a stone block under each end, from below the bank up to the deck, so neither the deck's end
        // nor the road's last stretch hangs over the falling bank.
        foreach (var (end, toward) in new[] { (firstPiece ? p0 : (Vector3?)null, -fwd), (lastPiece ? p1 : (Vector3?)null, fwd) })
        {
            if (end is not { } e)
                continue;
            Vector3 c0 = e + toward * 0.6f;
            float low = e.Y;
            foreach (float u in new[] { -hw, 0f, hw })
                foreach (float v in new[] { -1f, 1f })
                {
                    Vector3 q3 = c0 + s0 * u + toward * v;
                    low = MathF.Min(low, SurfaceY(q3.X, q3.Z));
                }
            // (Its top tucked under the road's surface even where the road falls away from the bridge.)
            float top = e.Y - 0.35f;
            if (top - low > 0.25f)
                m.Box(new Vector3(c0.X, low - 0.6f, c0.Z), new Vector3(hw * 2f + 0.3f, top - low + 0.6f, 2.0f), BridgeStone.Darkened(0.06f), rot);
        }
        if (k % 3 == 0 || firstPiece)
        {
            m.Box(p0 + s0 * (hw - pt / 2), new Vector3(0.5f, ph + 0.35f, 0.5f), BridgeDark, rot);
            m.Box(p0 - s0 * (hw - pt / 2), new Vector3(0.5f, ph + 0.35f, 0.5f), BridgeDark, rot);
        }
        // Piers stand in the water on the river bed, up to the deck's underside.
        if (path.Bridge[k] && k % 4 == 0)
        {
            float bed = SurfaceY(p0.X, p0.Z) - 1f, top = p0.Y + down.Y;
            if (top > bed + 0.2f)
                m.Box(new Vector3(p0.X, bed, p0.Z), new Vector3(hw * 1.7f, top - bed, 1.6f), BridgeDark, rot);
        }
    }
}
