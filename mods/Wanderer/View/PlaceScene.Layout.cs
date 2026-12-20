using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

// Laying out a place. The game's grid of the place (LocalMap) is still its plan: every spot is a block of B x B
// squares (blockOf), and walking from one block to the next is the game's walk between spots. Inside that plan the
// ground is drawn as the place is, not as a template: the wild grows from noise seeded by the place (woods with
// clearings, ponds and streams, cliff bands, a cave in a rock outcrop, meadows), blending across the blocks, with
// winding paths and trails between them; a town has a winding main street, lanes, a market square and buildings
// along its streets; a sect climbs in terraced courtyards; a clan lives behind the walls of its compound. The land
// the place stands on (the game's biome) changes the palette and the mix. Everything depends only on the place
// (its id, its grid and the game's data for it), so a place looks the same on every visit.
internal sealed partial class PlaceScene
{
    private enum Land : byte { Meadow, Jungle, Marsh, Lakes, Coast, Dunes, Peaks, Snow, Ash, Caverns, Mist, Isles }

    private Land land;
    private Vector2I[] exits = Array.Empty<Vector2I>();
    private Vector2I[] hub = Array.Empty<Vector2I>();
    private bool[] keepOpen = Array.Empty<bool>();   // squares that must stay walkable (door fronts, hubs, the ways in)
    private bool[] street = Array.Empty<bool>();     // streets, paths, courts: nothing grows on them
    private Random lay = new(0);

    private static readonly Vector2I[] Four = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
    private const float Never = float.MaxValue;

    private static readonly Color[] TownRoofs = { Palette.Hex(0x8a3a2c), Palette.Hex(0x3e4a5a), Palette.Hex(0x6a4a30), Palette.Hex(0x2f5a4a), Palette.Hex(0x6e3424), Palette.Hex(0x4a4640) };

    private static Land LandFor(Biome? biome, LocationType type)
    {
        if (biome is { } b)
            return b switch
            {
                Biome.Peaks or Biome.ThunderPeaks or Biome.SwordMountains => Land.Peaks,
                Biome.Marsh => Land.Marsh,
                Biome.Lakes => Land.Lakes,
                Biome.Dunes => Land.Dunes,
                Biome.Sea => Land.Coast,
                Biome.Jungle => Land.Jungle,
                Biome.MistValley => Land.Mist,
                Biome.AshFields => Land.Ash,
                Biome.Tundra => Land.Snow,
                Biome.JadeCaverns => Land.Caverns,
                Biome.FloatingIsles => Land.Isles,
                _ => Land.Meadow,
            };
        return type switch
        {
            LocationType.SacredMountain => Land.Peaks,
            LocationType.SpiritWaterfall => Land.Lakes,
            LocationType.Netherworld or LocationType.DemonRealm => Land.Ash,
            LocationType.SecretRealm => Land.Mist,
            _ => Land.Meadow,
        };
    }

    // --- Noise, seeded by the place ------------------------------------------------------------------

    private float Rnd(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)salt * 1442695041u + (uint)Loc.Id * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            h *= 2246822519u;
            h ^= h >> 15;
            return (h & 0xffffff) / 16777216f;
        }
    }

    private float Noise(float x, float y, int salt)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float a = Rnd(xi, yi, salt), b = Rnd(xi + 1, yi, salt), c = Rnd(xi, yi + 1, salt), d = Rnd(xi + 1, yi + 1, salt);
        float top = a + (b - a) * fx, bot = c + (d - c) * fx;
        return top + (bot - top) * fy;
    }

    /// <summary>Smooth noise in 0..1 with features about <paramref name="scale"/> squares across.</summary>
    private float Fbm(int x, int y, int salt, float scale)
    {
        float fx = x / scale, fy = y / scale;
        float v = Noise(fx, fy, salt) * 0.6f + Noise(fx * 2.1f + 11.3f, fy * 2.1f + 7.1f, salt + 101) * 0.28f + Noise(fx * 4.3f + 3.7f, fy * 4.3f + 19.9f, salt + 202) * 0.12f;
        return Math.Clamp((v - 0.5f) * 2.2f + 0.5f, 0f, 1f);
    }

    // --- The plan's blocks ---------------------------------------------------------------------------

    private static Vector2I Corner(Tile t) => new(1 + t.X * B, 1 + t.Y * B);
    private static Vector2I Centre(Tile t) => Corner(t) + new Vector2I(Mid, Mid);
    private bool Inner(int x, int y) => x > 0 && y > 0 && x < W - 1 && y < W - 1;
    private bool Inner(Vector2I p) => Inner(p.X, p.Y);
    private int I(Vector2I p) => Idx(p.X, p.Y);
    private Tile? TileAt(int index) => index >= 0 && index < grid.Count ? grid.Tiles[index] : null;

    private int Jit(int range) => lay.Next(-range, range + 1);

    private Vector2I InBlock(Tile t, Vector2I p, int margin)
    {
        Vector2I o = Corner(t);
        return new Vector2I(Math.Clamp(p.X, o.X + margin, o.X + B - 1 - margin), Math.Clamp(p.Y, o.Y + margin, o.Y + B - 1 - margin));
    }

    // --- Laying out --------------------------------------------------------------------------------

    private void Lay(int[] danger, Biome? biome)
    {
        land = LandFor(biome, Loc.Type);
        lay = new Random(unchecked(Loc.Id * 6151 + 911));
        int n = W * W;
        street = new bool[n];
        keepOpen = new bool[n];
        for (int y = 0; y < W; y++)
            for (int x = 0; x < W; x++)
            {
                int i = Idx(x, y);
                ground[i] = Inner(x, y) ? G.Grass : G.Frame;
                obj[i] = O.None;
                blockOf[i] = -1;
            }
        foreach (Tile t in grid.Tiles)
        {
            Vector2I o = Corner(t);
            for (int y = 0; y < B; y++)
                for (int x = 0; x < B; x++)
                    blockOf[Idx(o.X + x, o.Y + y)] = t.Index;
        }
        hub = new Vector2I[grid.Count];
        foreach (Tile t in grid.Tiles)
            hub[t.Index] = InBlock(t, Centre(t) + new Vector2I(Jit(3), Jit(3)), 2);
        MakeExits();

        bool town = grid.Tiles.Any(t => t.Feature is TileFeature.Streets or TileFeature.Market or TileFeature.Fields);
        bool house = grid.Tiles.Any(t => t.Feature is TileFeature.Gate or TileFeature.Halls or TileFeature.Peak);
        if (town && grid.Size >= 3)
            LayTown();
        else if (house && grid.Size >= 3 && Loc.Type == LocationType.ClanEstate)
            LayClan();
        else if (house && grid.Size >= 3)
            LaySect();
        else
            LayWild(danger);
        FinishHubs();
    }

    /// <summary>The two ways out, at the outskirts (the first spot's outer edges), somewhere along them.</summary>
    private void MakeExits()
    {
        int ey = 1 + 3 + lay.Next(Math.Min(7, B - 5)), ex = 1 + 3 + lay.Next(Math.Min(7, B - 5));
        exits = new[] { new Vector2I(0, ey), new Vector2I(ex, 0) };
        foreach (Vector2I e in exits)
        {
            ground[I(e)] = G.Edge;
            Vector2I inner = Inside(e);
            keepOpen[I(inner)] = true;
        }
    }

    private Vector2I Inside(Vector2I exit) => exit.X == 0 ? exit + new Vector2I(1, 0) : exit.Y == 0 ? exit + new Vector2I(0, 1) : exit.X == W - 1 ? exit - new Vector2I(1, 0) : exit - new Vector2I(0, 1);

    /// <summary>Each spot's own square to stand on: walkable, in its block, on a street or path if it can be.</summary>
    private void FinishHubs()
    {
        foreach (Tile t in grid.Tiles)
        {
            Vector2I h = hub[t.Index];
            if (Walkable(h) && blockOf[I(h)] == t.Index)
                continue;
            Vector2I o = Corner(t), c = Centre(t);
            float best = float.MaxValue;
            for (int y = o.Y; y < o.Y + B; y++)
                for (int x = o.X; x < o.X + B; x++)
                {
                    var p = new Vector2I(x, y);
                    if (!Walkable(p) || ground[I(p)] == G.Edge)
                        continue;
                    float d = p.DistanceTo(c) - (street[I(p)] ? 2.5f : 0f);
                    if (d < best)
                    {
                        best = d;
                        h = p;
                    }
                }
            hub[t.Index] = h;
        }
    }

    // --- Ways across: a cheapest route over a cost of each square ------------------------------------

    private List<Vector2I>? Trace(Vector2I from, Vector2I to, Func<int, int, float> cost) =>
        TraceAny(new[] { I(from) }, i => i == I(to), cost);

    private List<Vector2I>? TraceAny(IEnumerable<int> sources, Func<int, bool> target, Func<int, int, float> cost)
    {
        int n = W * W;
        var dist = new float[n];
        var prev = new int[n];
        Array.Fill(dist, float.MaxValue);
        var pq = new PriorityQueue<int, float>();
        foreach (int s in sources)
        {
            dist[s] = 0;
            prev[s] = -1;
            pq.Enqueue(s, 0);
        }
        int hit = -1;
        while (pq.TryDequeue(out int i, out float d))
        {
            if (d > dist[i])
                continue;
            if (target(i))
            {
                hit = i;
                break;
            }
            int x = i % W, y = i / W;
            foreach (Vector2I dir in Four)
            {
                int nx = x + dir.X, ny = y + dir.Y;
                if (nx < 0 || ny < 0 || nx >= W || ny >= W)
                    continue;
                int j = Idx(nx, ny);
                float c = target(j) ? 1f : cost(nx, ny);
                if (c >= Never)
                    continue;
                float nd = d + c;
                if (nd < dist[j])
                {
                    dist[j] = nd;
                    prev[j] = i;
                    pq.Enqueue(j, nd);
                }
            }
        }
        if (hit < 0)
            return null;
        var path = new List<Vector2I>();
        for (int i = hit; i >= 0; i = prev[i])
            path.Add(new Vector2I(i % W, i / W));
        path.Reverse();
        return path;
    }

    private static bool Hard(O o) => o is O.Wall or O.Door or O.Stall or O.Stone or O.Cave or O.Well;

    // --- The wild ------------------------------------------------------------------------------------

    private const int Chans = 5; // tree, brush, grass, rock, flower
    private float[] mix = Array.Empty<float>();

    private static (float Tree, float Brush, float Grass, float Rock, float Flower) MixOf(TileFeature f) => f switch
    {
        TileFeature.Open => (0.08f, 0.06f, 0.34f, 0.05f, 0.3f),
        TileFeature.Thicket => (0.74f, 0.3f, 0.5f, 0.04f, 0.08f),
        TileFeature.Rocks => (0.08f, 0.1f, 0.28f, 0.6f, 0.06f),
        TileFeature.Spring => (0.22f, 0.12f, 0.32f, 0.05f, 0.38f),
        TileFeature.Hollow => (0.3f, 0.18f, 0.5f, 0.28f, 0.05f),
        TileFeature.Ridge => (0.16f, 0.1f, 0.32f, 0.38f, 0.06f),
        TileFeature.Heart => (0.28f, 0.12f, 0.6f, 0.08f, 0.2f),
        TileFeature.Halls or TileFeature.Gate or TileFeature.Peak => (0.55f, 0.16f, 0.22f, 0.14f, 0.08f),
        _ => (0.24f, 0.12f, 0.36f, 0.06f, 0.3f),
    };

    private void Mixes(int[] danger)
    {
        mix = new float[grid.Count * Chans];
        foreach (Tile t in grid.Tiles)
        {
            var m = MixOf(t.Feature);
            float tr = m.Tree, br = m.Brush, gr = m.Grass, rk = m.Rock, fl = m.Flower;
            switch (land)
            {
                case Land.Jungle: tr *= 1.3f; br *= 1.8f; gr *= 1.1f; break;
                case Land.Marsh: tr *= 0.55f; gr *= 1.25f; fl *= 0.6f; break;
                case Land.Lakes: tr *= 0.9f; fl *= 1.2f; break;
                case Land.Coast: tr *= 0.6f; gr *= 0.9f; break;
                case Land.Dunes: tr *= 0.22f; br *= 0.8f; gr *= 0.3f; rk *= 1.3f; fl *= 0.15f; break;
                case Land.Peaks: tr *= 0.8f; rk *= 1.6f; fl *= 0.6f; break;
                case Land.Snow: tr *= 0.75f; gr *= 0.35f; br *= 0.5f; fl *= 0.1f; break;
                case Land.Ash: tr *= 0.4f; gr *= 0.3f; rk *= 1.5f; fl *= 0.05f; break;
                case Land.Caverns: tr *= 0.5f; rk *= 1.5f; fl *= 0.3f; break;
                case Land.Mist: tr *= 1.1f; gr *= 1.1f; break;
                case Land.Isles: fl *= 1.3f; break;
            }
            gr = Math.Min(0.9f, gr + Math.Clamp(danger[t.Index], 0, 100) * 0.0035f);
            int b = t.Index * Chans;
            mix[b] = tr; mix[b + 1] = br; mix[b + 2] = gr; mix[b + 3] = rk; mix[b + 4] = fl;
        }
    }

    /// <summary>A channel of the spots' mix at a square, blended between neighbouring spots over wobbly borders.</summary>
    private float Field(int x, int y, int chan)
    {
        int n = grid.Size;
        if (n == 1)
            return mix[chan];
        float wx = x + (Fbm(x, y, 901, 6f) - 0.5f) * 6f, wy = y + (Fbm(x, y, 902, 6f) - 0.5f) * 6f;
        float fx = Math.Clamp((wx - 1 - Mid) / B, 0, n - 1), fy = Math.Clamp((wy - 1 - Mid) / B, 0, n - 1);
        int x0 = Math.Min((int)fx, n - 2), y0 = Math.Min((int)fy, n - 2);
        float tx = Sharp(fx - x0), ty = Sharp(fy - y0);
        float a = mix[(y0 * n + x0) * Chans + chan], b = mix[(y0 * n + x0 + 1) * Chans + chan];
        float c = mix[((y0 + 1) * n + x0) * Chans + chan], d = mix[((y0 + 1) * n + x0 + 1) * Chans + chan];
        float top = a + (b - a) * tx, bot = c + (d - c) * tx;
        return top + (bot - top) * ty;
    }

    private static float Sharp(float t)
    {
        t = Math.Clamp((t - 0.28f) / 0.44f, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private void LayWild(int[] danger)
    {
        Mixes(danger);
        bool trailsOnly = Loc.Type is LocationType.SecretRealm or LocationType.Netherworld or LocationType.DemonRealm || danger.Length > 0 && danger.Average() > 45;
        bool ruins = Loc.Type == LocationType.Ruins;

        // What stands out of the ground first: the cave in its outcrop, the heart's stone.
        foreach (Tile t in grid.Tiles)
        {
            if (t.Feature == TileFeature.Hollow)
                Outcrop(t);
            else if (t.Feature == TileFeature.Heart)
                HeartStone(t, ruins);
        }
        foreach (Vector2I h in hub)
            keepOpen[I(h)] = true;

        // Water: springs' ponds and their streams, and what the land has of its own.
        var ponds = new List<(Vector2I C, float R)>();
        foreach (Tile t in grid.Tiles)
            if (t.Feature == TileFeature.Spring || t.Feature == TileFeature.Chamber && lay.NextDouble() < 0.45)
            {
                Vector2I c = InBlock(t, Centre(t) + new Vector2I(Jit(3), Jit(3)), 3);
                if (c.DistanceTo(hub[t.Index]) < 3f)
                    c = InBlock(t, hub[t.Index] + new Vector2I(hub[t.Index].X > Centre(t).X ? -4 : 4, 0), 3);
                float r = (t.Feature == TileFeature.Chamber ? 1.8f : 2.3f) + (float)lay.NextDouble() * 1.4f + (land is Land.Lakes or Land.Marsh ? 0.8f : 0f);
                Pond(c, r, 300 + t.Index);
                ponds.Add((c, r));
            }
        LandWater(ponds);
        foreach (var p in ponds.ToList())
            if (grid.Size > 1 && lay.NextDouble() < (land is Land.Dunes or Land.Ash ? 0.25 : 0.6))
                Stream(p.C, ponds);

        // Rock: cliff bands on ridges, outcrops among rocks.
        foreach (Tile t in grid.Tiles)
        {
            if (t.Feature == TileFeature.Ridge)
            {
                CliffBand(t);
                if (land == Land.Peaks && lay.NextDouble() < 0.5)
                    CliffBand(t);
            }
            else if (t.Feature == TileFeature.Rocks)
            {
                int k = 1 + lay.Next(2) + (land is Land.Peaks or Land.Ash ? 1 : 0);
                for (int j = 0; j < k; j++)
                    Knoll(t);
            }
            else if (land == Land.Peaks && t.Feature is TileFeature.Open or TileFeature.Thicket && lay.NextDouble() < 0.3)
                Knoll(t);
        }
        // Mountain country: the land itself is broken by more cliffs.
        int more = land switch { Land.Peaks => 5 + lay.Next(4), Land.Snow or Land.Ash or Land.Caverns => 1 + lay.Next(2), _ => 0 };
        for (int k = 0; k < more && grid.Count > 1; k++)
        {
            Tile t = grid.Tiles[1 + lay.Next(grid.Count - 1)];
            if (t.Feature is not (TileFeature.Hollow or TileFeature.Heart or TileFeature.Spring))
                CliffBand(t);
        }

        // The ways: paths between the spots (the way through to the heart beaten hardest), trails elsewhere.
        Network(trailsOnly ? G.Trail : ruins ? G.Paving : G.Dirt, ruins);

        // What grows.
        Shores();
        if (land == Land.Marsh)
            for (int y = 1; y < W - 1; y++)
                for (int x = 1; x < W - 1; x++)
                    if (ground[Idx(x, y)] == G.Grass && !street[Idx(x, y)] && obj[Idx(x, y)] == O.None && Fbm(x, y, 16, 4f) > 0.66f)
                        ground[Idx(x, y)] = G.Mud;
        if (ruins)
            Ruins();
        Vegetate();
    }

    /// <summary>A rock outcrop with the beasts' cave at its foot; the spot's square is in front of the cave.</summary>
    private void Outcrop(Tile t)
    {
        Vector2I o = Corner(t);
        int cx = o.X + 4 + lay.Next(5), cy = o.Y + 3 + lay.Next(3);
        float rx = 2.2f + (float)lay.NextDouble() * 1.3f, ry = 1.3f + (float)lay.NextDouble() * 0.8f;
        for (int y = cy - 3; y <= cy + 3; y++)
            for (int x = cx - 4; x <= cx + 4; x++)
            {
                if (!Inner(x, y) || blockOf[Idx(x, y)] != t.Index)
                    continue;
                float dx = (x - cx) / rx, dy = (y - cy) / ry;
                if (dx * dx + dy * dy + (Fbm(x, y, 41, 2.5f) - 0.5f) * 0.7f < 1f)
                    obj[Idx(x, y)] = O.Cliff;
            }
        obj[Idx(cx, cy)] = O.Cliff;
        int by = cy;
        while (obj[Idx(cx, by + 1)] == O.Cliff)
            by++;
        obj[Idx(cx, by)] = O.Cave;
        var front = new Vector2I(cx, by + 1);
        obj[I(front)] = O.None;
        ground[I(front)] = G.Dirt;
        street[I(front)] = true;
        hub[t.Index] = front;
        // Trodden earth and tumbled stones about the mouth.
        for (int y = cy - 4; y <= by + 3; y++)
            for (int x = cx - 5; x <= cx + 5; x++)
            {
                if (!Inner(x, y) || obj[Idx(x, y)] != O.None || blockOf[Idx(x, y)] != t.Index || new Vector2I(x, y) == front)
                    continue;
                bool nearCliff = Four.Any(d => obj[Idx(x + d.X, y + d.Y)] is O.Cliff or O.Cave);
                if (nearCliff && Rnd(x, y, 42) < 0.3f && !(Math.Abs(x - cx) <= 1 && y > by))
                    obj[Idx(x, y)] = O.Rock;
                else if (y > by && Math.Abs(x - cx) <= 2 && Rnd(x, y, 43) < 0.55f)
                    ground[Idx(x, y)] = G.Dirt;
            }
    }

    private void HeartStone(Tile t, bool ruins)
    {
        Vector2I c = InBlock(t, Centre(t) + new Vector2I(Jit(2), Jit(2)), 3);
        obj[I(c)] = O.Stone;
        hub[t.Index] = c + new Vector2I(0, 1);
        for (int y = c.Y - 3; y <= c.Y + 3; y++)
            for (int x = c.X - 3; x <= c.X + 3; x++)
            {
                float d = new Vector2(x - c.X, y - c.Y).Length();
                if (Inner(x, y) && d is > 1.2f and < 2.7f && obj[Idx(x, y)] == O.None && Rnd(x, y, 44) < 0.55f)
                    obj[Idx(x, y)] = O.Flower;
            }
        if (ruins)
            for (int k = 0; k < 6; k++)
            {
                float a = k * MathF.Tau / 6f + 0.3f;
                var p = new Vector2I(c.X + (int)MathF.Round(MathF.Cos(a) * 3.6f), c.Y + (int)MathF.Round(MathF.Sin(a) * 3.6f));
                if (Inner(p) && obj[I(p)] is O.None or O.Flower && !keepOpen[I(p)])
                    obj[I(p)] = O.Ruin;
            }
    }

    private void Pond(Vector2I c, float r, int salt)
    {
        int span = (int)MathF.Ceiling(r) + 3;
        for (int y = c.Y - span; y <= c.Y + span; y++)
            for (int x = c.X - span; x <= c.X + span; x++)
            {
                if (!Inner(x, y) || x < 2 || y < 2 || x > W - 3 || y > W - 3)
                    continue;
                int i = Idx(x, y);
                if (keepOpen[i] || obj[i] is O.Cliff or O.Cave or O.Stone || Near(x, y, keepOpen, 1))
                    continue;
                float d = new Vector2(x - c.X, y - c.Y).Length() / r + (Fbm(x, y, salt, 2.2f) - 0.5f) * 0.8f;
                if (d < 1f)
                {
                    ground[i] = G.Water;
                    obj[i] = O.None;
                }
            }
    }

    private bool Near(int x, int y, bool[] what, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < W && ny < W && what[Idx(nx, ny)])
                    return true;
            }
        return false;
    }

    /// <summary>The land's own water: a lake in the lake country, pools in the marsh, the sea along a coast.</summary>
    private void LandWater(List<(Vector2I C, float R)> ponds)
    {
        if (grid.Size == 1)
            return;
        var spots = grid.Tiles.Where(t => t.Index != 0 && t.Feature is not (TileFeature.Hollow or TileFeature.Heart)).ToList();
        switch (land)
        {
            case Land.Lakes when spots.Count > 0:
            {
                Tile t = spots[lay.Next(spots.Count)];
                Vector2I c = Centre(t) + new Vector2I(Jit(2), Jit(2));
                float r = 3.6f + (float)lay.NextDouble() * 2f;
                Pond(c, r, 350);
                ponds.Add((c, r));
                break;
            }
            case Land.Marsh:
            {
                int k = 3 + lay.Next(3);
                for (int j = 0; j < k && spots.Count > 0; j++)
                {
                    Tile t = spots[lay.Next(spots.Count)];
                    Vector2I c = InBlock(t, Centre(t) + new Vector2I(Jit(5), Jit(5)), 2);
                    float r = 1.4f + (float)lay.NextDouble() * 1.8f;
                    Pond(c, r, 360 + j);
                    if (j == 0)
                        ponds.Add((c, r));
                }
                break;
            }
            case Land.Coast:
            {
                // The sea along the far side of the place, away from its ways in.
                bool right = lay.Next(2) == 0;
                for (int a = 1; a < W - 1; a++)
                {
                    float depth = 2.5f + Fbm(a, 0, 61, 6f) * 4.5f;
                    for (int k = 1; k <= (int)depth; k++)
                    {
                        int x = right ? W - 1 - k : a, y = right ? a : W - 1 - k;
                        int i = Idx(x, y);
                        if (keepOpen[i] || Near(x, y, keepOpen, 1) || obj[i] is O.Cliff or O.Cave or O.Stone)
                            continue;
                        ground[i] = G.Water;
                        obj[i] = O.None;
                    }
                }
                break;
            }
            case Land.Mist or Land.Jungle when spots.Count > 0 && lay.NextDouble() < 0.5:
            {
                Tile t = spots[lay.Next(spots.Count)];
                Vector2I c = InBlock(t, Centre(t) + new Vector2I(Jit(4), Jit(4)), 3);
                float r = 2f + (float)lay.NextDouble() * 1.5f;
                Pond(c, r, 370);
                ponds.Add((c, r));
                break;
            }
        }
    }

    /// <summary>A stream out of a pond, winding to another pond or off the far edge of the place.</summary>
    private void Stream(Vector2I from, List<(Vector2I C, float R)> ponds)
    {
        Vector2I to;
        var others = ponds.Where(p => p.C != from && p.C.DistanceTo(from) < B * 2.2f).ToList();
        if (others.Count > 0 && lay.NextDouble() < 0.5)
            to = others[lay.Next(others.Count)].C;
        else
        {
            int a = 2 + lay.Next(W - 4);
            to = lay.Next(2) == 0 ? new Vector2I(W - 2, Math.Max(a, B)) : new Vector2I(Math.Max(a, B), W - 2);
        }
        int salt = 500 + from.X * 3 + from.Y;
        var route = Trace(from, to, (x, y) =>
        {
            int i = Idx(x, y);
            if (!Inner(x, y) || keepOpen[i] || obj[i] is O.Cliff or O.Cave or O.Stone)
                return Never;
            if (ground[i] == G.Water)
                return 0.3f;
            return 1f + 5f * Fbm(x, y, salt, 3.5f);
        });
        if (route == null)
            return;
        bool wide = land is Land.Marsh or Land.Lakes or Land.Jungle;
        for (int k = 0; k < route.Count; k++)
        {
            Vector2I p = route[k];
            int i = I(p);
            ground[i] = G.Water;
            obj[i] = O.None;
            if (wide && k > 0 && Fbm(p.X, p.Y, salt + 1, 4f) > 0.62f)
            {
                Vector2I side = route[k] - route[k - 1];
                var q = p + new Vector2I(side.Y, side.X);
                if (Inner(q) && !keepOpen[I(q)] && obj[I(q)] is O.None)
                    ground[I(q)] = G.Water;
            }
        }
    }

    /// <summary>A band of cliff across a ridge, drifting and broken, with scree at its foot.</summary>
    private void CliffBand(Tile t)
    {
        Vector2I o = Corner(t);
        float y0 = o.Y + 3 + (float)lay.NextDouble() * 6f, slope = ((float)lay.NextDouble() - 0.5f) * 0.7f;
        int reach = land == Land.Peaks ? 7 : 4;
        int xa = o.X - lay.Next(reach), xb = o.X + B - 1 + lay.Next(reach);
        int salt = 51 + t.Index * 7;
        int last = int.MinValue;
        for (int x = xa; x <= xb; x++)
        {
            if (x < 2 || x > W - 3)
                continue;
            if ((x - xa < 2 || xb - x < 2) && Rnd(x, 0, salt) < 0.5f)
                continue;
            int y = (int)MathF.Round(y0 + slope * (x - o.X) + (Fbm(x, 7, salt, 4.5f) - 0.5f) * 4f);
            int thick = Fbm(x, 9, salt + 1, 2.5f) > 0.55f ? 2 : 1;
            for (int k = 0; k < thick; k++)
                Solid(x, y + k, O.Cliff);
            // no gaps where the band steps up or down
            if (last != int.MinValue)
                for (int k = Math.Min(last, y) + 1; k < Math.Max(last, y); k++)
                    Solid(x, k, O.Cliff);
            last = y;
            for (int k = 1; k <= 2; k++)
                if (Rnd(x, y + thick + k, salt + 2) < 0.4f / k)
                    Solid(x, y + thick + k, O.Rock);
        }
    }

    /// <summary>A small outcrop of rock.</summary>
    private void Knoll(Tile t)
    {
        Vector2I o = Corner(t);
        int cx = o.X + 2 + lay.Next(B - 4), cy = o.Y + 2 + lay.Next(B - 4);
        float rx = 1f + (float)lay.NextDouble() * 1.2f, ry = 0.6f + (float)lay.NextDouble() * 0.8f;
        for (int y = cy - 2; y <= cy + 2; y++)
            for (int x = cx - 3; x <= cx + 3; x++)
            {
                float dx = (x - cx) / rx, dy = (y - cy) / ry;
                if (dx * dx + dy * dy + (Fbm(x, y, 45, 2f) - 0.5f) * 0.6f < 1f)
                    Solid(x, y, O.Cliff);
            }
    }

    private void Solid(int x, int y, O what)
    {
        if (!Inner(x, y) || x < 2 || y < 2 || x > W - 3 || y > W - 3)
            return;
        int i = Idx(x, y);
        if (keepOpen[i] || street[i] || ground[i] != G.Grass || obj[i] != O.None)
            return;
        obj[i] = what;
    }

    /// <summary>
    /// The ways through the wild: a path joining every spot to its neighbours along a random tree of them (and a few
    /// more), winding over a noisy cost so it meanders, bending round water and rock, bridging a stream where it must.
    /// </summary>
    private void Network(G main, bool ruins)
    {
        int n = grid.Size;
        var edges = new List<(int A, int B)>();
        foreach (Tile t in grid.Tiles)
        {
            if (t.X + 1 < n) edges.Add((t.Index, t.Index + 1));
            if (t.Y + 1 < n) edges.Add((t.Index, t.Index + n));
        }
        for (int i = edges.Count - 1; i > 0; i--)
        {
            int j = lay.Next(i + 1);
            (edges[i], edges[j]) = (edges[j], edges[i]);
        }
        var parent = Enumerable.Range(0, grid.Count).ToArray();
        int Find(int a) => parent[a] == a ? a : parent[a] = Find(parent[a]);
        var tree = new List<(int A, int B)>();
        var extra = new List<(int A, int B)>();
        foreach (var e in edges)
        {
            int a = Find(e.A), b = Find(e.B);
            if (a != b)
            {
                parent[a] = b;
                tree.Add(e);
            }
            else if (lay.NextDouble() < 0.12)
                extra.Add(e);
        }
        // The way from the outskirts to the heart, along the tree.
        var onRoute = new HashSet<(int, int)>();
        if (grid.Count > 1)
        {
            var adj = new Dictionary<int, List<int>>();
            foreach (var e in tree)
            {
                (adj.TryGetValue(e.A, out var la) ? la : adj[e.A] = new()).Add(e.B);
                (adj.TryGetValue(e.B, out var lb) ? lb : adj[e.B] = new()).Add(e.A);
            }
            var from = new Dictionary<int, int> { [0] = 0 };
            var q = new Queue<int>();
            q.Enqueue(0);
            while (q.Count > 0)
            {
                int a = q.Dequeue();
                if (adj.TryGetValue(a, out var next))
                    foreach (int b in next)
                        if (from.TryAdd(b, a))
                            q.Enqueue(b);
            }
            for (int k = grid.Count - 1; from.ContainsKey(k) && k != 0; k = from[k])
                onRoute.Add((Math.Min(k, from[k]), Math.Max(k, from[k])));
        }
        int salt = 600;
        CarvePath(Inside(exits[0]), hub[0], main, salt++, wide: true);
        CarvePath(Inside(exits[1]), hub[0], lay.NextDouble() < 0.5 ? main : G.Trail, salt++, wide: false);
        foreach (var e in tree.Concat(extra))
        {
            bool route = onRoute.Contains((Math.Min(e.A, e.B), Math.Max(e.A, e.B)));
            // Not every way is trodden: some spots are reached over open ground (the place joins them up after).
            if (!route && lay.NextDouble() < 0.35)
                continue;
            CarvePath(hub[e.A], hub[e.B], route ? main : G.Trail, salt++, wide: route);
        }
        if (ruins)
            for (int y = 1; y < W - 1; y++)
                for (int x = 1; x < W - 1; x++)
                    if (ground[Idx(x, y)] == G.Paving && Rnd(x, y, 66) < 0.3f)
                        ground[Idx(x, y)] = G.Trail; // the old paving, broken through
    }

    private void CarvePath(Vector2I a, Vector2I b, G kind, int salt, bool wide)
    {
        float Cost(int x, int y)
        {
            int i = Idx(x, y);
            if (!Inner(x, y) || Hard(obj[i]) || obj[i] == O.Rampart)
                return Never;
            float f = Fbm(x, y, salt, 3.5f);
            float c = 1f + 7f * f * f;
            if (street[i])
                c = 0.6f;
            if (ground[i] == G.Water)
                c += 14f;
            if (obj[i] == O.Cliff)
                c += 30f;
            else if (obj[i] is O.Rock or O.Tree or O.Bush)
                c += 4f;
            return c;
        }
        // A way that wanders: through a point or two off the straight line between its ends.
        var stops = new List<Vector2I> { a };
        float len = a.DistanceTo(b);
        if (len > 6f)
        {
            int k = len > 14f ? 2 : 1;
            Vector2 dir = ((Vector2)(b - a)).Normalized(), side = new(-dir.Y, dir.X);
            for (int j = 1; j <= k; j++)
            {
                Vector2 m = ((Vector2)a).Lerp(b, j / (k + 1f)) + side * ((float)lay.NextDouble() * 2f - 1f) * Math.Min(5f, len * 0.3f);
                var w = new Vector2I(Math.Clamp((int)MathF.Round(m.X), 2, W - 3), Math.Clamp((int)MathF.Round(m.Y), 2, W - 3));
                if (Cost(w.X, w.Y) < 20f)
                    stops.Add(w);
            }
        }
        stops.Add(b);
        var route = new List<Vector2I>();
        for (int s = 0; s + 1 < stops.Count; s++)
        {
            var leg = Trace(stops[s], stops[s + 1], Cost);
            if (leg == null)
                return;
            route.AddRange(s == 0 ? leg : leg.Skip(1));
        }
        for (int k = 0; k < route.Count; k++)
        {
            Vector2I p = route[k];
            Tread(p, kind);
            // A beaten path widens here and there.
            if (wide && kind != G.Trail && k > 0 && Fbm(p.X, p.Y, salt + 7, 3f) > 0.72f)
            {
                Vector2I d = route[k] - route[k - 1];
                var q = p + new Vector2I(Math.Abs(d.Y), Math.Abs(d.X));
                if (Inner(q) && ground[I(q)] is G.Grass && obj[I(q)] is O.None or O.TallGrass or O.Flower)
                    Tread(q, kind);
            }
        }
    }

    private void Tread(Vector2I p, G kind)
    {
        int i = I(p);
        if (ground[i] == G.Edge)
            return;
        if (ground[i] == G.Water)
            ground[i] = G.Bridge;
        else if (ground[i] is G.Grass or G.Mud or G.Sand || ground[i] == G.Trail && kind != G.Trail)
            ground[i] = kind;
        if (!Hard(obj[i]))
            obj[i] = O.None;
        street[i] = true;
    }

    /// <summary>The water's edge: sand on the coast and in the dunes, reeds in the marsh and the jungle, flowers elsewhere.</summary>
    private void Shores()
    {
        for (int y = 1; y < W - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                int i = Idx(x, y);
                if (ground[i] != G.Grass || obj[i] != O.None || street[i])
                    continue;
                int wet = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (ground[Idx(x + dx, y + dy)] == G.Water)
                            wet++;
                if (wet == 0)
                    continue;
                float r = Rnd(x, y, 71);
                switch (land)
                {
                    case Land.Coast or Land.Dunes:
                        ground[i] = G.Sand;
                        break;
                    case Land.Lakes:
                        if (r < 0.55f) ground[i] = G.Sand;
                        else if (r < 0.75f) obj[i] = O.Reeds;
                        break;
                    case Land.Marsh or Land.Jungle:
                        if (r < 0.6f) obj[i] = O.Reeds;
                        break;
                    case Land.Snow or Land.Ash:
                        break;
                    default:
                        if (r < 0.28f) obj[i] = O.Reeds;
                        else if (r < 0.5f) obj[i] = O.Flower;
                        break;
                }
            }
    }

    private void Ruins()
    {
        for (int y = 2; y < W - 2; y++)
            for (int x = 2; x < W - 2; x++)
            {
                int i = Idx(x, y);
                if (ground[i] != G.Grass || street[i] || keepOpen[i] || obj[i] != O.None)
                    continue;
                if (Fbm(x, y, 18, 4f) > 0.8f)
                    ground[i] = G.Paving; // an old floor, under the grass
                if (Fbm(x, y, 19, 5f) > 0.74f && Rnd(x, y, 20) < 0.3f || Four.Any(d => street[Idx(x + d.X, y + d.Y)]) && Rnd(x, y, 21) < 0.04f)
                    obj[i] = O.Ruin;
            }
    }

    /// <summary>Woods with clearings, brush at their edges, boulder fields, tall grass and flowers, by the spots' mix.</summary>
    private void Vegetate()
    {
        bool crystals = land == Land.Caverns || Loc.Type == LocationType.SpiritVein;
        for (int y = 1; y < W - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                int i = Idx(x, y);
                if (obj[i] != O.None || street[i] || keepOpen[i])
                    continue;
                float gr = Field(x, y, 2);
                if (ground[i] == G.Mud)
                {
                    if (Fbm(x, y, 14, 3.5f) > 1f - gr)
                        obj[i] = Rnd(x, y, 22) < 0.6f ? O.Reeds : O.TallGrass;
                    continue;
                }
                if (ground[i] != G.Grass)
                    continue;
                float tr = Field(x, y, 0), br = Field(x, y, 1), rk = Field(x, y, 3), fl = Field(x, y, 4);
                float r = Rnd(x, y, 12);
                float nT = Fbm(x, y, 11, 4.5f);
                if (nT > 1f - tr && r < 0.82f)
                    obj[i] = TreeKind(x, y);
                else if (nT > 1f - tr - 0.12f && r < br * 1.8f)
                    obj[i] = land == Land.Snow && r < 0.3f ? O.Rock : O.Bush;
                else if (Fbm(x, y, 13, 3f) > 1f - rk * 0.85f && r < 0.62f)
                    obj[i] = crystals && Rnd(x, y, 23) < 0.3f ? O.Crystal : O.Rock;
                else if (Fbm(x, y, 14, 3.5f) > 1f - gr)
                    obj[i] = land == Land.Marsh && Rnd(x, y, 24) < 0.4f ? O.Reeds : O.TallGrass;
                else if (Fbm(x, y, 15, 2.5f) > 1f - fl * 0.8f && r < 0.6f)
                    obj[i] = O.Flower;
                else if (r > 1f - tr * 0.05f - 0.004f)
                    obj[i] = TreeKind(x, y);
                else if (land != Land.Dunes && tr > 0.4f && Rnd(x, y, 25) < 0.012f)
                    obj[i] = O.Log;
            }
    }

    private O TreeKind(int x, int y) =>
        land is Land.Jungle or Land.Mist && Fbm(x, y, 17, 5f) > 0.62f ? O.Bamboo : O.Tree;

    // --- Towns and cities ----------------------------------------------------------------------------

    private bool[] plaza = Array.Empty<bool>();

    private static int Rank(G g) => g switch { G.Paving => 3, G.Road => 2, G.Dirt => 1, _ => 0 };

    private void Stamp(Vector2 c, float r, G g, HashSet<int>? own = null)
    {
        int x0 = (int)MathF.Floor(c.X - r), x1 = (int)MathF.Ceiling(c.X + r), y0 = (int)MathF.Floor(c.Y - r), y1 = (int)MathF.Ceiling(c.Y + r);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!Inner(x, y) || new Vector2(x - c.X, y - c.Y).Length() > r)
                    continue;
                int i = Idx(x, y);
                if (ground[i] == G.Water || ground[i] == G.Bridge || obj[i] is O.Wall or O.Door)
                    continue;
                if (!street[i] || Rank(g) > Rank(ground[i]))
                    ground[i] = g;
                obj[i] = O.None;
                street[i] = true;
                own?.Add(i);
            }
    }

    /// <summary>A street along a smooth curve through the points; returns its centre line with its direction.</summary>
    private List<(Vector2 P, Vector2 Dir)> Spline(IReadOnlyList<Vector2> pts, float r, G g)
    {
        var line = new List<(Vector2, Vector2)>();
        for (int s = 0; s < pts.Count - 1; s++)
        {
            Vector2 p0 = pts[Math.Max(s - 1, 0)], p1 = pts[s], p2 = pts[s + 1], p3 = pts[Math.Min(s + 2, pts.Count - 1)];
            int steps = (int)(p1.DistanceTo(p2) * 4) + 1;
            for (int k = 0; k < steps; k++)
            {
                float t = k / (float)steps, t2 = t * t, t3 = t2 * t;
                Vector2 p = 0.5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
                Vector2 d = 0.5f * ((p2 - p0) + 2 * (2 * p0 - 5 * p1 + 4 * p2 - p3) * t + 3 * (3 * p1 - p0 - 3 * p2 + p3) * t2);
                Stamp(p, r, g);
                line.Add((p, d.LengthSquared() > 0.0001f ? d.Normalized() : new Vector2(1, 0)));
            }
        }
        Stamp(pts[^1], r, g);
        return line;
    }

    private Vector2 Jitter(Tile t, int range) => (Vector2)InBlock(t, Centre(t) + new Vector2I(Jit(range), Jit(range)), 2);

    private void LayTown()
    {
        bool city = Loc.Type == LocationType.City;
        int n = grid.Size;
        plaza = new bool[W * W];
        Tile Of(int x, int y) => grid.Tiles[y * n + x];
        Tile market = grid.Tiles.FirstOrDefault(t => t.Feature == TileFeature.Market) ?? grid.Tiles[^1];
        Tile fields = grid.Tiles[0];

        // The market square.
        Vector2I mc = InBlock(market, Centre(market) + new Vector2I(Jit(2), Jit(2)), 4);
        float rad = (city ? 4.6f : 3.7f) + (float)lay.NextDouble() * 0.8f;
        float rx = rad * (0.8f + (float)lay.NextDouble() * 0.4f), ry = rad * (0.8f + (float)lay.NextDouble() * 0.4f);
        for (int y = mc.Y - 7; y <= mc.Y + 7; y++)
            for (int x = mc.X - 7; x <= mc.X + 7; x++)
            {
                if (!Inner(x, y) || x < 2 || y < 2 || x > W - 3 || y > W - 3)
                    continue;
                float dx = (x - mc.X) / rx, dy = (y - mc.Y) / ry;
                if (dx * dx + dy * dy + (Fbm(x, y, 77, 2.5f) - 0.5f) * 0.5f < 1f)
                {
                    int i = Idx(x, y);
                    ground[i] = G.Paving;
                    street[i] = true;
                    plaza[i] = true;
                }
            }

        // The main street from the way in on the left, winding to the market; a second from the way in at the top.
        G mainG = city ? G.Paving : G.Road;
        bool viaTop = lay.Next(2) == 0;
        Tile midA = viaTop ? Of(1, 0) : Of(0, 1), midB = viaTop ? Of(0, 1) : Of(1, 0);
        var mainPts = new List<Vector2> { (Vector2)Inside(exits[0]) - new Vector2(0.4f, 0), Jitter(viaTop ? Of(0, 0) : midA, 2), Jitter(Of(1, 1), 3), (Vector2)mc };
        if (viaTop)
            mainPts.Insert(2, Jitter(midA, 3));
        var mainLine = Spline(mainPts, city ? 1.3f : 0.95f, mainG);
        var mainMark = new bool[W * W];
        foreach (var s in mainLine)
        {
            var q = new Vector2I((int)MathF.Round(s.P.X), (int)MathF.Round(s.P.Y));
            if (Inner(q))
                mainMark[I(q)] = true;
        }
        Tile far = lay.Next(2) == 0 ? Of(2, 1) : Of(1, 2);
        var secondPts = new List<Vector2> { (Vector2)Inside(exits[1]) - new Vector2(0, 0.4f), Jitter(midB, 3), Jitter(far, 3), (Vector2)mc };
        var secondLine = Spline(secondPts, city ? 1.0f : 0.8f, city ? G.Paving : G.Road);

        // Lanes off the streets, bending a little and keeping roughly to the lie of the town.
        var lines = mainLine.Concat(secondLine).Where(s => blockOf[Idx((int)Math.Clamp(s.P.X, 0, W - 1), (int)Math.Clamp(s.P.Y, 0, W - 1))] != 0).ToList();
        int lanes = city ? 9 + lay.Next(4) : 5 + lay.Next(3);
        for (int k = 0; k < lanes && lines.Count > 0; k++)
        {
            var s = lines[lay.Next(lines.Count)];
            Vector2 dir = new Vector2(-s.Dir.Y, s.Dir.X) * (lay.Next(2) == 0 ? 1 : -1);
            float a = MathF.Atan2(dir.Y, dir.X);
            a = MathF.Round(a / (MathF.PI / 2)) * (MathF.PI / 2) * 0.6f + a * 0.4f;
            int len = 8 + lay.Next(city ? 16 : 12);
            float r = lay.NextDouble() < (city ? 0.3 : 0.12) ? 1.0f : 0.72f;
            G g = city && lay.NextDouble() < 0.5 ? G.Paving : G.Dirt;
            var own = new HashSet<int>();
            Vector2 p = s.P;
            float walked = 0;
            for (int step = 0; step < len * 2; step++)
            {
                float axis = MathF.Round(a / (MathF.PI / 2)) * (MathF.PI / 2);
                a += (Noise(step * 0.18f, k * 3.1f, 71) - 0.5f) * 0.5f + (axis - a) * 0.12f;
                p += new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.5f;
                walked += 0.5f;
                if (p.X < 2 || p.Y < 2 || p.X > W - 3 || p.Y > W - 3)
                    break;
                var q = new Vector2I((int)MathF.Round(p.X), (int)MathF.Round(p.Y));
                if (ground[I(q)] == G.Water)
                    break;
                bool joined = street[I(q)] && !own.Contains(I(q)) && walked > 3f;
                Stamp(p, r, g, own);
                if (joined)
                    break;
            }
        }

        // Water through the town: a canal or a brook, bridged where the streets cross it.
        double wet = land is Land.Lakes or Land.Marsh or Land.Coast or Land.Jungle ? 0.8 : land is Land.Dunes or Land.Ash or Land.Snow ? 0.12 : city ? 0.4 : 0.3;
        if (lay.NextDouble() < wet)
            TownWater(city);

        // The fields at the outskirts.
        Fields(fields);

        // Buildings along the streets.
        var fronts = new List<Vector2I>();
        for (int y = 2; y < W - 2; y++)
            for (int x = 2; x < W - 2; x++)
                if (street[Idx(x, y)] && ground[Idx(x, y)] != G.Bridge)
                    fronts.Add(new Vector2I(x, y));
        bool NotFields(Rect2I r) => blockOf[Idx(r.Position.X + r.Size.X / 2, r.Position.Y + r.Size.Y / 2)] != fields.Index;
        bool MainOrPlaza(Vector2I s) => mainMark[I(s)] || plaza[I(s)] || Near(s.X, s.Y, mainMark, 1);
        bool ByPlaza(Vector2I s) => plaza[I(s)] || Near(s.X, s.Y, plaza, 2);

        if (city || lay.NextDouble() < 0.6)
            if (TryBuild(BKind.Hall, city ? 7 : 5, city ? 4 : 3, Palette.Hex(0x8a2a22), fronts, ByPlaza, NotFields, 300, behind: false) == null)
                TryBuild(BKind.Hall, 5, 3, Palette.Hex(0x8a2a22), fronts, MainOrPlaza, NotFields, 300, behind: false);
        if (city || lay.NextDouble() < 0.45)
            TryBuild(BKind.Pagoda, 3, 3, Palette.Hex(0x2f6a6a), fronts, null, NotFields, 300);
        int shops = city ? 3 + lay.Next(3) : 2 + lay.Next(2);
        for (int k = 0; k < shops; k++)
            TryBuild(BKind.Shop, 3 + lay.Next(3), 3, TownRoofs[lay.Next(TownRoofs.Length)], fronts, MainOrPlaza, NotFields, 300, behind: false);
        int houses = city ? 30 : 17;
        for (int built = 0, misses = 0; built < houses && misses < 30;)
        {
            bool big = lay.NextDouble() < 0.22;
            int w = big ? 5 + lay.Next(2) : 3 + lay.Next(3), h = big ? 3 + lay.Next(2) : 2 + lay.Next(2);
            if (TryBuild(BKind.House, w, h, TownRoofs[lay.Next(TownRoofs.Length)], fronts, null, NotFields, 120) == null)
                misses++;
            else
                built++;
        }
        int farms = 1 + lay.Next(2);
        for (int k = 0; k < farms; k++)
            TryBuild(BKind.House, 3 + lay.Next(2), 2 + lay.Next(2), Palette.Hex(0x6a4a30), fronts, s => blockOf[I(s)] == fields.Index, r => !NotFields(r), 150);
        if (!buildings.Any(b => b.Kind == BKind.Shop))
            TryBuild(BKind.Shop, 3, 3, TownRoofs[0], fronts, null, null, 600);
        if (!buildings.Any(b => b.Kind == BKind.House))
            TryBuild(BKind.House, 3, 2, TownRoofs[1], fronts, null, null, 600);

        MarketSquare(mc, rx, ry, city);
        TownGreen(city, mainLine);
        foreach (Tile t in grid.Tiles)
            hub[t.Index] = new Vector2I(-1, -1);
    }

    private void TownWater(bool city)
    {
        bool down = lay.Next(2) == 0;
        int a = B + 2 + lay.Next(W - 2 * B - 4 > 0 ? W - 2 * B - 4 : 1), b = B + 2 + lay.Next(W - 2 * B - 4 > 0 ? W - 2 * B - 4 : 1);
        Vector2I from = down ? new Vector2I(a, 1) : new Vector2I(1, a), to = down ? new Vector2I(b, W - 2) : new Vector2I(W - 2, b);
        var route = Trace(from, to, (x, y) =>
        {
            int i = Idx(x, y);
            if (!Inner(x, y) || keepOpen[i])
                return Never;
            if (plaza[i])
                return 40f;
            if (blockOf[i] == 0)
                return 20f;
            return 1f + 4f * Fbm(x, y, 88, 4f) + (street[i] ? 2f : 0f);
        });
        if (route == null)
            return;
        for (int k = 0; k < route.Count; k++)
        {
            Wet(route[k]);
            if (city && k > 0)
            {
                Vector2I d = route[k] - route[k - 1];
                Wet(route[k] + new Vector2I(Math.Abs(d.Y), Math.Abs(d.X)));
            }
        }

        void Wet(Vector2I p)
        {
            if (!Inner(p))
                return;
            int i = I(p);
            if (keepOpen[i])
                return;
            ground[i] = street[i] ? G.Bridge : G.Water;
            obj[i] = O.None;
        }
    }

    /// <summary>The fields of the outskirts: plots cut by field paths, in rows of crops, orchards or fallow, part fenced.</summary>
    private void Fields(Tile t)
    {
        Vector2I o = Corner(t);
        int sx = o.X + 4 + lay.Next(5), sy = o.Y + 4 + lay.Next(5);
        for (int k = 0; k < B; k++)
        {
            Path(new Vector2I(sx, o.Y + k));
            Path(new Vector2I(o.X + k, sy));
        }
        var plots = new[]
        {
            new Rect2I(o.X, o.Y, sx - o.X, sy - o.Y), new Rect2I(sx + 1, o.Y, o.X + B - sx - 1, sy - o.Y),
            new Rect2I(o.X, sy + 1, sx - o.X, o.Y + B - sy - 1), new Rect2I(sx + 1, sy + 1, o.X + B - sx - 1, o.Y + B - sy - 1),
        };
        foreach (Rect2I p in plots)
        {
            int kind = lay.Next(6);
            bool fenced = lay.NextDouble() < 0.5;
            for (int y = p.Position.Y; y < p.End.Y; y++)
                for (int x = p.Position.X; x < p.End.X; x++)
                {
                    if (!Inner(x, y))
                        continue;
                    int i = Idx(x, y);
                    if (street[i] || keepOpen[i] || ground[i] != G.Grass || obj[i] != O.None)
                        continue;
                    bool edge = x == p.Position.X || y == p.Position.Y || x == p.End.X - 1 || y == p.End.Y - 1;
                    if (fenced && edge && (x == 1 || y == 1) && Rnd(x, y, 91) > 0.12f)
                    {
                        obj[i] = O.Paling;
                        continue;
                    }
                    switch (kind)
                    {
                        case 0: case 1:
                            if ((y - p.Position.Y) % 2 == 0) obj[i] = O.Crop; else ground[i] = G.Dirt;
                            break;
                        case 2: case 3:
                            if ((x - p.Position.X) % 2 == 0) obj[i] = O.Crop; else ground[i] = G.Dirt;
                            break;
                        case 4:
                            if ((x + 2 * y) % 3 == 0 && Rnd(x, y, 92) < 0.85f) obj[i] = O.Tree;
                            else if (Rnd(x, y, 93) < 0.3f) obj[i] = O.Flower;
                            break;
                        default:
                            if (Fbm(x, y, 94, 3f) > 0.45f) obj[i] = O.TallGrass;
                            else if (Rnd(x, y, 95) < 0.3f) obj[i] = O.Flower;
                            break;
                    }
                }
        }

        void Path(Vector2I p)
        {
            if (!Inner(p) || street[I(p)] || ground[I(p)] == G.Water)
                return;
            ground[I(p)] = ground[I(p)] == G.Bridge ? G.Bridge : G.Dirt;
            street[I(p)] = true;
        }
    }

    /// <summary>Stalls round the market square (and in rows across a city's), a well or a great tree in its middle.</summary>
    private void MarketSquare(Vector2I c, float rx, float ry, bool city)
    {
        bool well = city || lay.Next(2) == 0;
        if (!keepOpen[I(c)] && obj[I(c)] == O.None)
            obj[I(c)] = well ? O.Well : O.Tree;
        int stalls = 0;
        for (int y = c.Y - 8; y <= c.Y + 8; y++)
            for (int x = c.X - 8; x <= c.X + 8; x++)
            {
                if (!Inner(x, y) || !plaza[Idx(x, y)])
                    continue;
                int i = Idx(x, y);
                if (keepOpen[i] || obj[i] != O.None || Math.Abs(x - c.X) <= 1 && Math.Abs(y - c.Y) <= 1)
                    continue;
                bool rim = Four.Any(d => !plaza[Idx(x + d.X, y + d.Y)]);
                bool mouth = Four.Any(d => street[Idx(x + d.X, y + d.Y)] && !plaza[Idx(x + d.X, y + d.Y)] || keepOpen[Idx(x + d.X, y + d.Y)]);
                bool row = city && (y - c.Y) % 3 == 0 && Math.Abs(y - c.Y) >= 2 && Math.Abs(x - c.X) >= 2 && !rim;
                if (mouth)
                    continue;
                if (rim && Rnd(x, y, 96) < 0.62f || row && Rnd(x, y, 97) < 0.7f)
                {
                    obj[i] = O.Stall;
                    stalls++;
                }
            }
        // Lanterns at the corners of the square.
        for (int k = 0; k < 4; k++)
        {
            var p = new Vector2I(c.X + (k % 2 == 0 ? -1 : 1) * (int)(rx * 0.5f), c.Y + (k < 2 ? -1 : 1) * (int)(ry * 0.5f));
            if (Inner(p) && plaza[I(p)] && obj[I(p)] == O.None && !keepOpen[I(p)] && (city || k % 2 == 0))
                obj[I(p)] = O.Lantern;
        }
        // A market of fewer than three stalls is not a market: put more by the middle.
        for (int k = 0; stalls < 3 && k < 40; k++)
        {
            var p = c + new Vector2I(Jit(3), Jit(3));
            if (Inner(p) && plaza[I(p)] && obj[I(p)] == O.None && !keepOpen[I(p)] && p != c && Math.Abs(p.X - c.X) + Math.Abs(p.Y - c.Y) > 1)
            {
                obj[I(p)] = O.Stall;
                stalls++;
            }
        }
    }

    /// <summary>The rest of a town: worn ground by the streets, garden trees, kitchen plots, wells, lanterns, crates.</summary>
    private void TownGreen(bool city, List<(Vector2 P, Vector2 Dir)> mainLine)
    {
        // Lanterns along the main street.
        for (int k = 6; k < mainLine.Count; k += city ? 9 : 14)
        {
            var s = mainLine[k];
            Vector2 side = new Vector2(-s.Dir.Y, s.Dir.X) * ((k / 7) % 2 == 0 ? 1 : -1);
            for (float d = 1.2f; d < 3.2f; d += 0.5f)
            {
                Vector2 q = s.P + side * d;
                var p = new Vector2I((int)MathF.Round(q.X), (int)MathF.Round(q.Y));
                if (!Inner(p))
                    break;
                int i = I(p);
                if (street[i])
                    continue;
                if (obj[i] == O.None && ground[i] is G.Grass or G.Dirt && !keepOpen[i] && Four.Any(dd => street[I(p + dd)]))
                    obj[i] = O.Lantern;
                break;
            }
        }
        // Kitchen plots behind some houses.
        foreach (Building b in buildings.Where(b => b.Kind == BKind.House).ToList())
        {
            if (Rnd(b.Door.X, b.Door.Y, 98) > 0.3f)
                continue;
            for (int y = b.R.Position.Y - 3; y < b.R.Position.Y - 1; y++)
                for (int x = b.R.Position.X; x < b.R.End.X; x++)
                    if (Inner(x, y) && ground[Idx(x, y)] == G.Grass && obj[Idx(x, y)] == O.None && !street[Idx(x, y)] && !keepOpen[Idx(x, y)])
                    {
                        if (y % 2 == 0) obj[Idx(x, y)] = O.Crop; else ground[Idx(x, y)] = G.Dirt;
                    }
        }
        int wells = 1 + lay.Next(city ? 3 : 2), crates = city ? 10 : 5;
        for (int y = 2; y < W - 2; y++)
            for (int x = 2; x < W - 2; x++)
            {
                int i = Idx(x, y);
                if (ground[i] != G.Grass || obj[i] != O.None || street[i] || keepOpen[i])
                    continue;
                bool byStreet = Four.Any(d => street[Idx(x + d.X, y + d.Y)]);
                bool byWall = Four.Any(d => obj[Idx(x + d.X, y + d.Y)] == O.Wall);
                bool byDoor = Near(x, y, keepOpen, 1);
                if (byStreet && Fbm(x, y, 81, 3f) > 0.68f)
                    ground[i] = G.Dirt;
                float r = Rnd(x, y, 85);
                if (byStreet && !byDoor && wells > 0 && r < 0.012f)
                {
                    obj[i] = O.Well;
                    wells--;
                }
                else if (byStreet && byWall && !byDoor && crates > 0 && r < 0.06f)
                {
                    obj[i] = O.Crate;
                    crates--;
                }
                else if (!byDoor && Fbm(x, y, 82, 4f) > (city ? 0.74f : 0.66f) && r < 0.72f)
                    obj[i] = land == Land.Dunes && r < 0.4f ? O.Bush : O.Tree;
                else if (byWall && !byDoor && r < 0.2f)
                    obj[i] = O.Bush;
                else if (Fbm(x, y, 83, 2.5f) > 0.72f && r < 0.5f)
                    obj[i] = O.Flower;
                else if (!city && !byStreet && Fbm(x, y, 84, 3f) > 0.8f)
                    obj[i] = O.TallGrass;
            }
    }

    // --- Buildings ---------------------------------------------------------------------------------

    /// <summary>
    /// Puts up a building facing a street: above it with its door on the street, beside it with a doorstep, or
    /// behind a front row with an alley out. Every door is on the building's front (its bottom row) and the square in
    /// front of it stays open and joined to the streets.
    /// </summary>
    private Building? TryBuild(BKind kind, int w, int h, Color roof, List<Vector2I> fronts, Func<Vector2I, bool>? frontOk, Func<Rect2I, bool>? areaOk, int tries, bool behind = true)
    {
        if (fronts.Count == 0)
            return null;
        for (int k = 0; k < tries; k++)
        {
            Vector2I s = fronts[lay.Next(fronts.Count)];
            if (!street[I(s)] || keepOpen[I(s)] && obj[I(s)] != O.None || frontOk != null && !frontOk(s))
                continue;
            int dx = w / 2 + (w >= 4 && lay.NextDouble() < 0.4 ? lay.Next(-1, 2) : 0);
            double m = lay.NextDouble();
            Rect2I r;
            Vector2I door, front;
            bool alley = false;
            if (m < 0.62)
            {
                door = new Vector2I(s.X, s.Y - 1);
                r = new Rect2I(door.X - dx, door.Y - h + 1, w, h);
                front = s;
            }
            else if (m < 0.84)
            {
                int side = lay.Next(2) == 0 ? 1 : -1;
                front = new Vector2I(s.X + side, s.Y);
                door = new Vector2I(front.X, s.Y - 1);
                r = side > 0 ? new Rect2I(door.X, door.Y - h + 1, w, h) : new Rect2I(door.X - w + 1, door.Y - h + 1, w, h);
            }
            else if (behind)
            {
                r = new Rect2I(s.X - dx, s.Y + 2, w, h);
                door = new Vector2I(r.Position.X + dx, r.End.Y - 1);
                front = door + new Vector2I(0, 1);
                alley = true;
            }
            else
                continue;
            if (!Fits(r) || areaOk != null && !areaOk(r) || !CanFront(front))
                continue;
            List<Vector2I>? lane = null;
            if (alley && (lane = Alley(front, r, 9)) == null)
                continue;
            return Raise(r, kind, roof, door, front, lane);
        }
        return null;
    }

    private bool Fits(Rect2I r)
    {
        if (r.Position.X < 2 || r.Position.Y < 2 || r.End.X > W - 2 || r.End.Y > W - 2)
            return false;
        for (int y = r.Position.Y; y < r.End.Y; y++)
            for (int x = r.Position.X; x < r.End.X; x++)
            {
                int i = Idx(x, y);
                if (ground[i] is G.Water or G.Frame or G.Edge or G.Bridge || street[i] || keepOpen[i] || obj[i] != O.None)
                    return false;
            }
        for (int y = r.Position.Y - 1; y <= r.End.Y; y++)
            for (int x = r.Position.X - 1; x <= r.End.X; x++)
                if (obj[Idx(x, y)] is O.Wall or O.Door or O.Rampart)
                    return false;
        return true;
    }

    private bool CanFront(Vector2I f) => Inner(f) && ground[I(f)] is not (G.Water or G.Frame or G.Edge) && !Hard(obj[I(f)]) && obj[I(f)] is not (O.Rampart or O.Cliff);

    /// <summary>A short way from a doorstep round to a street, not through the building or anything solid.</summary>
    private List<Vector2I>? Alley(Vector2I from, Rect2I r, int most)
    {
        var prev = new Dictionary<Vector2I, Vector2I> { [from] = from };
        var q = new Queue<(Vector2I P, int D)>();
        q.Enqueue((from, 0));
        while (q.Count > 0)
        {
            var (p, d) = q.Dequeue();
            if (street[I(p)] && p != from)
            {
                var path = new List<Vector2I>();
                for (Vector2I c = p; c != from; c = prev[c])
                    path.Add(c);
                return path;
            }
            if (d >= most)
                continue;
            foreach (Vector2I dir in Four)
            {
                Vector2I nb = p + dir;
                if (!Inner(nb) || prev.ContainsKey(nb) || r.HasPoint(nb))
                    continue;
                int i = I(nb);
                if (ground[i] is G.Water or G.Frame or G.Edge || Hard(obj[i]) || obj[i] is O.Rampart or O.Cliff)
                    continue;
                prev[nb] = p;
                q.Enqueue((nb, d + 1));
            }
        }
        return null;
    }

    private G Step => Loc.Type is LocationType.SectGate or LocationType.ClanEstate || Loc.Type == LocationType.City ? G.Paving : G.Dirt;

    private Building Raise(Rect2I r, BKind kind, Color roof, Vector2I door, Vector2I front, List<Vector2I>? lane)
    {
        for (int y = r.Position.Y; y < r.End.Y; y++)
            for (int x = r.Position.X; x < r.End.X; x++)
            {
                obj[Idx(x, y)] = O.Wall;
                street[Idx(x, y)] = false;
            }
        obj[I(door)] = O.Door;
        var b = new Building(r, kind, roof, door);
        buildings.Add(b);
        doorAt[door] = b;
        foreach (Vector2I p in (lane ?? new List<Vector2I>()).Append(front))
        {
            int i = I(p);
            if (!Hard(obj[i]))
                obj[i] = O.None;
            if (!street[i] && ground[i] != G.Bridge)
                ground[i] = Step;
            street[i] = true;
        }
        keepOpen[I(front)] = true;
        return b;
    }

    // --- A sect: terraced courts up the mountain ------------------------------------------------------

    private enum Role : byte { Gate, Main, Hall, Dorm, Library, Garden, Training, Pond, Peak }

    private void LaySect()
    {
        Mixes(new int[grid.Count]);
        var courts = new Dictionary<int, Rect2I>();
        var halls = grid.Tiles.Where(t => t.Feature == TileFeature.Halls).ToList();
        Tile? main = halls.OrderBy(t => Math.Abs(t.X - grid.Size / 2) + Math.Abs(t.Y - grid.Size / 2)).FirstOrDefault();
        var pool = new List<Role> { Role.Hall, Role.Dorm, Role.Library, Role.Dorm };
        var spare = new List<Role> { Role.Garden, Role.Training, Role.Pond, Role.Dorm, Role.Hall };
        while (pool.Count < halls.Count)
            pool.Add(spare[lay.Next(spare.Count)]);
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = lay.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        int next = 0;
        Color hallRoof = Palette.Hex(0x8a2a22), dormRoof = lay.Next(2) == 0 ? Palette.Hex(0x3e4a5a) : Palette.Hex(0x2f5a4a);
        foreach (Tile t in grid.Tiles)
        {
            Role role = t.Feature switch
            {
                TileFeature.Gate => Role.Gate,
                TileFeature.Peak => Role.Peak,
                _ => t == main ? Role.Main : pool[next++ % pool.Count],
            };
            if (role == Role.Gate)
                continue;
            var (cw, ch, bw, bh, kind) = role switch
            {
                Role.Main => (9 + lay.Next(3), 5 + lay.Next(2), 7, 4, BKind.Hall),
                Role.Hall => (7 + lay.Next(3), 4 + lay.Next(2), 5 + lay.Next(2), 3 + lay.Next(2), BKind.Hall),
                Role.Dorm => (6 + lay.Next(3), 4 + lay.Next(2), 4 + lay.Next(2), 3, BKind.House),
                Role.Library => (5 + lay.Next(3), 4 + lay.Next(2), 3, 3, BKind.Pagoda),
                Role.Peak => (7 + lay.Next(3), 5 + lay.Next(2), 3, 3, BKind.Pagoda),
                Role.Training => (8 + lay.Next(3), 6 + lay.Next(3), 0, 0, BKind.House),
                Role.Pond => (8 + lay.Next(3), 6 + lay.Next(2), 0, 0, BKind.House),
                _ => (7 + lay.Next(3), 5 + lay.Next(3), 0, 0, BKind.House),
            };
            Vector2I o = Corner(t);
            int top = bh > 0 ? bh : 1;
            int cx = o.X + 1 + lay.Next(Math.Max(1, B - 1 - cw)), cy = o.Y + top + lay.Next(Math.Max(1, B - 1 - ch - top + 1));
            cx = Math.Clamp(cx, 2, W - 3 - cw);
            cy = Math.Clamp(cy, 2 + top, W - 4 - ch);
            var court = new Rect2I(cx, cy, cw, ch);
            courts[t.Index] = court;
            Court(court, role);
            if (bw > 0)
            {
                int bx = court.Position.X + (cw - bw) / 2 + Jit(cw - bw >= 3 ? 1 : 0);
                var r = new Rect2I(bx, court.Position.Y - bh, bw, bh);
                var door = new Vector2I(bx + bw / 2, court.Position.Y - 1);
                if (Fits(r))
                    Raise(r, kind, kind == BKind.Hall ? hallRoof : kind == BKind.Pagoda ? Palette.Hex(0x2f6a6a) : dormRoof, door, door + new Vector2I(0, 1), null);
            }
            // The terrace wall along the court's foot, with steps down through it.
            int sx = court.Position.X + cw / 2;
            for (int x = court.Position.X - 1; x <= court.End.X; x++)
            {
                var p = new Vector2I(x, court.End.Y);
                if (!Inner(p) || p.Y > W - 3)
                    continue;
                if (x == sx)
                {
                    ground[I(p)] = G.Stairs;
                    street[I(p)] = true;
                    keepOpen[I(p)] = true;
                }
                else if (ground[I(p)] == G.Grass && obj[I(p)] == O.None && !keepOpen[I(p)])
                    obj[I(p)] = O.Cliff;
            }
            hub[t.Index] = new Vector2I(sx, court.Position.Y + ch / 2);
            if (role == Role.Pond)
                hub[t.Index] = new Vector2I(sx, court.Position.Y + ch / 2);
        }

        // Rock and the mountain's own cliffs, between the courts.
        int bands = 1 + lay.Next(2);
        for (int k = 0; k < bands; k++)
            CliffBand(grid.Tiles[1 + lay.Next(grid.Count - 1)]);

        // The stairs and paths: from the gate up through the main hall to the peak, and on to every court.
        foreach (Vector2I h in hub)
            keepOpen[I(h)] = true;
        int salt = 700;
        Vector2I gateHub = hub[0];
        var approach = StairPath(Inside(exits[0]), gateHub, salt++);
        StairPath(Inside(exits[1]), gateHub, salt++);
        if (approach is { Count: > 4 })
        {
            // The sect's gate arch over the way in, stone lanterns either side.
            Vector2I a = approach[approach.Count / 2];
            obj[I(a)] = O.Arch;
            Vector2I d = approach[approach.Count / 2 + 1] - a;
            foreach (int sgn in new[] { 1, -1 })
            {
                var l = a + new Vector2I(d.Y, d.X) * sgn;
                if (Inner(l) && !street[I(l)] && ground[I(l)] == G.Grass && obj[I(l)] == O.None)
                    obj[I(l)] = O.Lantern;
            }
        }
        var order = grid.Tiles.OrderBy(t => t.X + t.Y).ThenBy(t => lay.Next()).ToList();
        foreach (Tile t in order)
        {
            if (t.Index == 0)
                continue;
            // to the nearest already-joined neighbour above or to the left, so the way climbs from the gate
            var near = grid.Tiles.Where(o => Math.Abs(o.X - t.X) + Math.Abs(o.Y - t.Y) == 1 && o.X + o.Y < t.X + t.Y).ToList();
            foreach (Tile o in near.Take(near.Count > 1 && lay.NextDouble() < 0.35 ? 2 : 1))
                StairPath(Foot(courts, o.Index), Foot(courts, t.Index), salt++);
        }
        Lanterns();
        Vegetate();
        if (land is not (Land.Dunes or Land.Ash or Land.Snow) && lay.NextDouble() < 0.6)
            Grove();
    }

    /// <summary>The square at the foot of a court's steps (or the spot's own square).</summary>
    private Vector2I Foot(Dictionary<int, Rect2I> courts, int tile) =>
        courts.TryGetValue(tile, out Rect2I c) ? new Vector2I(c.Position.X + c.Size.X / 2, Math.Min(c.End.Y + 1, W - 2)) : hub[tile];

    private void Court(Rect2I c, Role role)
    {
        for (int y = c.Position.Y; y < c.End.Y; y++)
            for (int x = c.Position.X; x < c.End.X; x++)
            {
                int i = Idx(x, y);
                ground[i] = G.Paving;
                obj[i] = O.None;
                street[i] = true;
            }
        int mx = c.Position.X + c.Size.X / 2, my = c.Position.Y + c.Size.Y / 2;
        switch (role)
        {
            case Role.Main:
                obj[Idx(mx - 2, c.Position.Y + 1)] = O.Lantern;
                obj[Idx(mx + 2, c.Position.Y + 1)] = O.Lantern;
                if (c.Size.Y >= 6)
                    obj[Idx(mx, my + 1)] = O.Well; // the great censer, as a well-head of stone
                break;
            case Role.Dorm:
                obj[Idx(lay.Next(2) == 0 ? c.Position.X : c.End.X - 1, c.End.Y - 1)] = O.Well;
                break;
            case Role.Training:
                for (int y = c.Position.Y + 1; y < c.End.Y - 1; y += 2)
                    for (int x = c.Position.X + 1; x < c.End.X - 1; x += 3)
                        if (x != mx && Math.Abs(x - mx) > 1)
                            obj[Idx(x, y)] = O.Ruin; // the posts of the training ground
                break;
            case Role.Garden:
                for (int y = c.Position.Y; y < c.End.Y; y++)
                    for (int x = c.Position.X; x < c.End.X; x++)
                    {
                        if (x == mx || y == my)
                            continue;
                        int i = Idx(x, y);
                        bool edge = x == c.Position.X || x == c.End.X - 1 || y == c.Position.Y || y == c.End.Y - 1;
                        ground[i] = G.Dirt;
                        obj[i] = edge ? O.Bush : (y % 2 == 0 ? O.Crop : O.Flower);
                    }
                break;
            case Role.Pond:
                for (int y = c.Position.Y + 1; y < c.End.Y - 1; y++)
                    for (int x = c.Position.X + 1; x < c.End.X - 1; x++)
                    {
                        float dx = (x - mx) / (c.Size.X / 2f - 0.8f), dy = (y - my) / (c.Size.Y / 2f - 0.8f);
                        if (dx * dx + dy * dy < 1f)
                            ground[Idx(x, y)] = y == my ? G.Bridge : G.Water;
                    }
                break;
            case Role.Peak:
                obj[Idx(c.Position.X, c.Position.Y)] = O.Lantern;
                obj[Idx(c.End.X - 1, c.Position.Y)] = O.Lantern;
                break;
        }
    }

    private List<Vector2I>? StairPath(Vector2I a, Vector2I b, int salt, bool flat = false)
    {
        var route = Trace(a, b, (x, y) =>
        {
            int i = Idx(x, y);
            if (!Inner(x, y) || Hard(obj[i]) || obj[i] == O.Rampart)
                return Never;
            if (street[i])
                return obj[i] == O.None || Walkable(new Vector2I(x, y)) ? 0.4f : 6f;
            float c = 1f + 2.5f * Fbm(x, y, salt, 4f);
            if (ground[i] == G.Water) c += 14f;
            if (obj[i] == O.Cliff) c += 30f;
            return c;
        });
        if (route == null)
            return null;
        for (int k = 0; k < route.Count; k++)
        {
            Vector2I p = route[k];
            int i = I(p);
            if (ground[i] == G.Edge)
                continue;
            if (!street[i])
            {
                bool climb = !flat && (k > 0 && route[k - 1].X == p.X || k + 1 < route.Count && route[k + 1].X == p.X);
                ground[i] = ground[i] == G.Water ? G.Bridge : climb ? G.Stairs : G.Paving;
            }
            if (!Hard(obj[i]) && !Walkable(p))
                obj[i] = O.None;
            street[i] = true;
        }
        return route;
    }

    /// <summary>Stone lanterns along the paths, now and then.</summary>
    private void Lanterns()
    {
        for (int y = 2; y < W - 2; y++)
            for (int x = 2; x < W - 2; x++)
            {
                int i = Idx(x, y);
                if (ground[i] != G.Grass || obj[i] != O.None || street[i] || keepOpen[i])
                    continue;
                if (Four.Any(d => street[Idx(x + d.X, y + d.Y)] && ground[Idx(x + d.X, y + d.Y)] is G.Stairs or G.Paving) && Rnd(x, y, 99) < 0.07f && !Near(x, y, keepOpen, 1))
                    obj[i] = O.Lantern;
            }
    }

    /// <summary>A bamboo grove in the woods.</summary>
    private void Grove()
    {
        Tile t = grid.Tiles[1 + lay.Next(grid.Count - 1)];
        Vector2I c = Centre(t) + new Vector2I(Jit(4), Jit(4));
        for (int y = c.Y - 4; y <= c.Y + 4; y++)
            for (int x = c.X - 4; x <= c.X + 4; x++)
            {
                if (!Inner(x, y))
                    continue;
                int i = Idx(x, y);
                if (ground[i] == G.Grass && !street[i] && !keepOpen[i] && obj[i] is O.None or O.Tree or O.TallGrass or O.Bush
                    && new Vector2(x - c.X, y - c.Y).Length() + (Fbm(x, y, 46, 2f) - 0.5f) * 2f < 3.6f && Rnd(x, y, 47) < 0.7f)
                    obj[i] = O.Bamboo;
            }
    }

    // --- A clan's estate: a walled compound ----------------------------------------------------------

    private void LayClan()
    {
        Mixes(new int[grid.Count]);
        for (int k = 0; k < mix.Length; k += Chans)
        {
            mix[k] *= 0.6f;      // fewer trees: kept grounds
            mix[k + 2] *= 0.6f;
        }
        int x0 = 5 + lay.Next(5), y0 = 5 + lay.Next(5), x1 = W - 1 - (2 + lay.Next(3)), y1 = W - 1 - (3 + lay.Next(2));
        bool Within(int x, int y) => x > x0 && x < x1 && y > y0 && y < y1;
        // The wall.
        for (int x = x0; x <= x1; x++)
        {
            obj[Idx(x, y0)] = O.Rampart;
            obj[Idx(x, y1)] = O.Rampart;
        }
        for (int y = y0; y <= y1; y++)
        {
            obj[Idx(x0, y)] = O.Rampart;
            obj[Idx(x1, y)] = O.Rampart;
        }
        int gx = (x0 + x1) / 2 + Jit(3);
        Gateway(new Vector2I(gx, y1));
        Color roof = lay.Next(2) == 0 ? Palette.Hex(0x3a3a40) : Palette.Hex(0x4a3a34), hallRoof = Palette.Hex(0x7a2a22);

        // The front court inside the gate; the inner wall with its moon gate; the main court and its hall.
        void Pave(int ax, int ay, int bx, int by)
        {
            for (int y = ay; y <= by; y++)
                for (int x = ax; x <= bx; x++)
                    if (Within(x, y) && obj[Idx(x, y)] is not (O.Wall or O.Door or O.Rampart or O.Arch))
                    {
                        ground[Idx(x, y)] = G.Paving;
                        street[Idx(x, y)] = true;
                        obj[Idx(x, y)] = O.None;
                    }
        }
        int fw = 2 + lay.Next(2);
        Pave(gx - fw, y1 - 4, gx + fw, y1 - 1);
        int yi = y1 - 5 - lay.Next(2);
        for (int x = x0 + 1; x < x1; x++)
            obj[Idx(x, yi)] = O.Rampart;
        Gateway(new Vector2I(gx, yi));
        int side = x0 + 2 + lay.Next(Math.Max(1, x1 - x0 - 4));
        if (Math.Abs(side - gx) > 4)
            Gateway(new Vector2I(side, yi));
        int mw = 4 + lay.Next(2), mh = 5 + lay.Next(2);
        Pave(gx - mw, yi - mh, gx + mw, yi - 1);
        var hall = new Rect2I(gx - 3, yi - mh - 4, 7, 4);
        if (Fits(hall))
        {
            var door = new Vector2I(gx, yi - mh - 1);
            Raise(hall, BKind.Hall, hallRoof, door, door + new Vector2I(0, 1), null);
        }
        obj[Idx(gx - 2, yi - mh)] = O.Lantern;
        obj[Idx(gx + 2, yi - mh)] = O.Lantern;
        // The rear lane behind the hall, and the alleys round it.
        int ry = Math.Max(y0 + 4, hall.Position.Y - 2 - lay.Next(2));
        Pave(x0 + 2, ry, x1 - 2, ry);
        Pave(gx - mw, ry, gx - mw, yi - 1);
        Pave(gx + mw, ry, gx + mw, yi - 1);

        // Living quarters along the lanes and courts.
        var fronts = new List<Vector2I>();
        for (int y = y0 + 1; y < y1; y++)
            for (int x = x0 + 1; x < x1; x++)
                if (street[Idx(x, y)])
                    fronts.Add(new Vector2I(x, y));
        bool Walled(Rect2I r) => r.Position.X > x0 && r.Position.Y > y0 && r.End.X < x1 && r.End.Y < y1;
        int quarters = 6 + lay.Next(4);
        for (int k = 0; k < quarters; k++)
            TryBuild(BKind.House, 3 + lay.Next(3), 2 + lay.Next(2), roof, fronts, null, Walled, 150);
        TryBuild(BKind.Pagoda, 3, 3, Palette.Hex(0x2f6a6a), fronts, null, Walled, 300);

        // The garden: a pond with rocks and flowers, on the side of the front court away from the moon gate.
        int gxc = lay.Next(2) == 0 ? (x0 + gx - fw) / 2 : (gx + fw + x1) / 2;
        var pc = new Vector2I(gxc, (yi + y1) / 2);
        for (int y = yi + 1; y < y1; y++)
            for (int x = x0 + 1; x < x1; x++)
            {
                int i = Idx(x, y);
                if (street[i] || obj[i] != O.None || keepOpen[i])
                    continue;
                float d = new Vector2((x - pc.X) / 2.6f, (y - pc.Y) / 1.6f).Length() + (Fbm(x, y, 48, 2f) - 0.5f) * 0.6f;
                if (d < 1f && !Near(x, y, keepOpen, 1))
                    ground[i] = G.Water;
                else if (d < 1.6f && Rnd(x, y, 49) < 0.35f)
                    obj[i] = Rnd(x, y, 50) < 0.5f ? O.Rock : O.Flower;
            }

        // Outside: the approach from the ways in, round to the gate.
        StairPath(Inside(exits[0]), new Vector2I(gx, y1 + 1), 720, flat: true);
        StairPath(Inside(exits[1]), Inside(exits[0]) + new Vector2I(3, 0), 721, flat: true);
        Lanterns();
        Vegetate();
        // Within the walls, kept grounds: a few garden trees and shrubs, flowers, no weeds.
        for (int y = y0 + 1; y < y1; y++)
            for (int x = x0 + 1; x < x1; x++)
            {
                int i = Idx(x, y);
                float r = Rnd(x, y, 51);
                if (obj[i] == O.TallGrass)
                    obj[i] = r < 0.5f ? O.Flower : O.None;
                else if (obj[i] is O.Tree or O.Bamboo && r < 0.7f || obj[i] is O.Bush or O.Log && r < 0.5f)
                    obj[i] = r < 0.25f ? O.Flower : O.None;
            }
        hub = hub.Select(_ => new Vector2I(-1, -1)).ToArray();
    }

    private void Gateway(Vector2I p)
    {
        int i = I(p);
        obj[i] = O.Arch;
        ground[i] = G.Paving;
        street[i] = true;
        keepOpen[i] = true;
        foreach (Vector2I d in new[] { new Vector2I(0, 1), new Vector2I(0, -1) })
        {
            var q = p + d;
            if (Inner(q) && obj[I(q)] is O.None or O.TallGrass or O.Flower)
            {
                ground[I(q)] = G.Paving;
                street[I(q)] = true;
                keepOpen[I(q)] = true;
                obj[I(q)] = O.None;
            }
        }
    }

    // --- An abode of yours ---------------------------------------------------------------------------

    /// <summary>
    /// Raises the abode the game has at this place on its ground: a walled courtyard house (6 x 5), or for a den a
    /// mound of rock with a hollow in it (3 x 2). It goes on the most open ground of a spot, wholly inside the spot and
    /// off its edges (so the ways across between spots stay as they were), never over a spot's square, a way in, a
    /// street of a town or anything that must be come at; quiet ground and a gate near a way are liked best. Its gate
    /// faces down, like every door; settling after joins the gate to the rest. Null if no spot has room.
    /// </summary>
    private Building? PlaceAbode(bool den, int[] danger)
    {
        if (den)
            return PlaceAbode(3, 2, true, danger);
        // A crowded sect or estate may have room only for a smaller court.
        return PlaceAbode(6, 5, false, danger) ?? PlaceAbode(5, 4, false, danger) ?? PlaceAbode(4, 4, false, danger) ?? PlaceAbode(4, 3, false, danger);
    }

    private Building? PlaceAbode(int w, int h, bool den, int[] danger)
    {
        var hubs = new HashSet<Vector2I>(hub);
        Rect2I best = default;
        float bestScore = Never;
        foreach (Tile t in grid.Tiles)
        {
            Vector2I o = Corner(t);
            float quiet = t.Index < danger.Length ? danger[t.Index] * 0.08f : 0f;
            for (int y = o.Y + 1; y + h <= o.Y + B - 2; y++)
                for (int x = o.X + 1; x + w <= o.X + B - 1; x++)
                {
                    var r = new Rect2I(x, y, w, h);
                    var front = new Vector2I(x + w / 2, y + h);
                    if (!CanFront(front) || ground[I(front)] is G.Bridge or G.Stairs)
                        continue;
                    float score = AbodeCost(r, hubs);
                    if (score >= Never)
                        continue;
                    // Near the spot's own square, with the gate on a way if it can be.
                    score += front.DistanceTo(hub[t.Index]) * 0.35f + quiet;
                    bool onWay = street[I(front)] || Four.Any(d => Inner(front + d) && street[I(front + d)] && !r.HasPoint(front + d));
                    if (!onWay)
                        score += 3f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = r;
                    }
                }
        }
        if (bestScore >= Never)
            return null;
        var door = new Vector2I(best.Position.X + w / 2, best.End.Y - 1);
        for (int y = best.Position.Y; y < best.End.Y; y++)
            for (int x = best.Position.X; x < best.End.X; x++)
                if (ground[Idx(x, y)] is G.Grass or G.Trail or G.Sand or G.Mud)
                    ground[Idx(x, y)] = den ? G.Dirt : G.Paving;
        return Raise(best, BKind.Abode, den ? CliffTone() : Palette.Hex(0x2f4a5a), door, door + new Vector2I(0, 1), null);
    }

    /// <summary>What it takes to clear a square of ground for an abode: never over what must stay, more for trees.</summary>
    private float AbodeCost(Rect2I r, HashSet<Vector2I> hubs)
    {
        float cost = 0f;
        for (int y = r.Position.Y; y < r.End.Y; y++)
            for (int x = r.Position.X; x < r.End.X; x++)
            {
                int i = Idx(x, y);
                if (ground[i] is G.Water or G.Frame or G.Edge or G.Bridge or G.Stairs || keepOpen[i] || hubs.Contains(new Vector2I(x, y)))
                    return Never;
                if (!wild && street[i])
                    return Never;
                O o = obj[i];
                if (Hard(o) || o is O.Rampart or O.Cliff or O.Arch or O.Ruin or O.Crystal or O.Lantern or O.Paling or O.Crate)
                    return Never;
                cost += o switch
                {
                    O.None or O.Flower or O.TallGrass => 0f,
                    O.Tree or O.Bamboo => 1.5f,
                    _ => 0.6f,
                };
                if (street[i])
                    cost += 2.5f; // a trail of the wild would have to go round
            }
        // Not hard up against another building or a wall.
        for (int y = r.Position.Y - 1; y <= r.End.Y; y++)
            for (int x = r.Position.X - 1; x <= r.End.X; x++)
                if (In(new Vector2I(x, y)) && obj[Idx(x, y)] is O.Wall or O.Door or O.Rampart or O.Stall or O.Cave or O.Stone)
                    return Never;
        return cost;
    }

    // --- Seeing that it all joins up -----------------------------------------------------------------

    /// <summary>
    /// Makes the place whole: the ways in, every spot's square, every door's front and everything keep holds stand on
    /// one walkable whole; every spot can be walked into from each of its neighbours directly; a herb or rock in keep
    /// can be stood beside on its own spot; and little pockets of open ground no one could reach are grown over.
    /// Clears the least it can: brush and stones before trees, trees before cliffs; a stream gets a bridge.
    /// </summary>
    private void Settle(ICollection<Vector2I> keep)
    {
        var kept = new HashSet<int>(keep.Select(I));
        float Cost(int x, int y)
        {
            int i = Idx(x, y);
            if (!Inner(x, y) || kept.Contains(i))
                return Never;
            if (Walkable(new Vector2I(x, y)))
                return 1f;
            O o = obj[i];
            if (Hard(o))
                return Never;
            float c = o switch
            {
                O.None => 1f,
                O.Rampart => 40f,
                O.Cliff => 25f,
                O.Tree or O.Bamboo => 6f,
                O.Lantern => 9f,
                _ => 4f,
            };
            if (ground[i] == G.Water)
                c += 10f;
            return c;
        }
        void Unblock(Vector2I p)
        {
            int i = I(p);
            if (Walkable(p) || ground[i] == G.Edge || Hard(obj[i]) || kept.Contains(i))
                return;
            if (!Walkable(p) && obj[i] is not (O.TallGrass or O.Flower or O.Crop or O.Reeds or O.Arch))
                obj[i] = O.None;
            if (ground[i] == G.Water)
                ground[i] = G.Bridge;
            if (wild && ground[i] == G.Grass && !street[i])
                ground[i] = G.Trail;
            street[i] = true;
        }

        // What must be open.
        var must = new List<Vector2I> { Inside(exits[0]), Inside(exits[1]) };
        must.AddRange(buildings.Select(b => b.Door + new Vector2I(0, 1)));
        foreach (Tile t in grid.Tiles)
            if (Inner(hub[t.Index]))
                must.Add(hub[t.Index]);
        foreach (Vector2I p in must)
            Unblock(p);
        // Things to stand beside: herbs, ores and trees of the ground's; stalls; the cave and the stone.
        var beside = new List<(Vector2I At, int Block)>();
        foreach (Vector2I k in keep)
            if (!Walkable(k))
                beside.Add((k, blockOf[I(k)]));
        for (int y = 1; y < W - 1; y++)
            for (int x = 1; x < W - 1; x++)
                if (obj[Idx(x, y)] is O.Stall or O.Cave or O.Stone)
                    beside.Add((new Vector2I(x, y), -1));
        foreach (var (at, block) in beside)
        {
            var around = Four.Select(d => at + d).Where(p => Inner(p) && (block < 0 || blockOf[I(p)] == block)).ToList();
            if (around.FirstOrDefault(Walkable) is var open && Walkable(open))
            {
                must.Add(open); // so it is joined up, not grown over
                continue;
            }
            foreach (Vector2I p in around.OrderBy(p => Cost(p.X, p.Y)))
                if (Cost(p.X, p.Y) < Never)
                {
                    Unblock(p);
                    must.Add(p);
                    break;
                }
        }
        foreach (Vector2I p in keep)
            if (Walkable(p))
                must.Add(p);

        // Each spot to each neighbour, directly across their border.
        foreach (Tile t in grid.Tiles)
            foreach (Vector2I d in new[] { new Vector2I(1, 0), new Vector2I(0, 1) })
            {
                if (t.X + d.X >= grid.Size || t.Y + d.Y >= grid.Size)
                    continue;
                Vector2I o = Corner(t);
                bool joined = false;
                float best = Never;
                Vector2I pa = default, pb = default;
                for (int k = 0; k < B && !joined; k++)
                {
                    Vector2I a = d.X == 1 ? new Vector2I(o.X + B - 1, o.Y + k) : new Vector2I(o.X + k, o.Y + B - 1);
                    Vector2I b = a + d;
                    if (Walkable(a) && Walkable(b))
                    {
                        joined = true;
                        must.Add(a); // joined up below, never grown over
                    }
                    else
                    {
                        float c = (Walkable(a) ? 0 : Cost(a.X, a.Y)) + (Walkable(b) ? 0 : Cost(b.X, b.Y)) + Math.Abs(k - Mid) * 0.3f;
                        if (c < best)
                        {
                            best = c;
                            pa = a;
                            pb = b;
                        }
                    }
                }
                if (!joined && best < Never)
                {
                    Unblock(pa);
                    Unblock(pb);
                    must.Add(pa);
                }
            }

        // One whole: link the cut-off parts to the main, or grow over the small ones with nothing in them.
        var mustSet = new HashSet<int>(must.Select(I));
        for (int round = 0; round < 400; round++)
        {
            var comp = Components(out int count);
            int mainId = comp[I(Inside(exits[0]))];
            if (count <= 1)
                break;
            var sizes = new int[count];
            var holds = new bool[count];
            for (int i = 0; i < comp.Length; i++)
                if (comp[i] >= 0)
                {
                    sizes[comp[i]]++;
                    if (mustSet.Contains(i) || ground[i] == G.Edge)
                        holds[comp[i]] = true;
                }
            bool changed = false;
            for (int i = 0; i < comp.Length; i++)
            {
                int c = comp[i];
                if (c < 0 || c == mainId || holds[c] || sizes[c] >= 5)
                    continue;
                if (ground[i] is G.Grass or G.Sand or G.Mud or G.Dirt or G.Trail && !street[i])
                {
                    obj[i] = land == Land.Dunes ? O.Rock : land == Land.Snow ? O.Tree : O.Bush;
                    changed = true;
                }
            }
            if (changed)
                continue;
            var sources = Enumerable.Range(0, comp.Length).Where(i => comp[i] == mainId).ToList();
            var route = TraceAny(sources, i => comp[i] >= 0 && comp[i] != mainId, Cost);
            if (route == null)
                break;
            foreach (Vector2I p in route)
                Unblock(p);
        }
    }

    /// <summary>The walkable squares' connected parts (4-way), and how many there are; -1 where not walkable.</summary>
    private int[] Components(out int count)
    {
        var comp = new int[W * W];
        Array.Fill(comp, -1);
        count = 0;
        var q = new Queue<int>();
        for (int s = 0; s < comp.Length; s++)
        {
            if (comp[s] >= 0 || !Walkable(new Vector2I(s % W, s / W)))
                continue;
            comp[s] = count;
            q.Enqueue(s);
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % W, y = i / W;
                foreach (Vector2I d in Four)
                {
                    int nx = x + d.X, ny = y + d.Y;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= W)
                        continue;
                    int j = Idx(nx, ny);
                    if (comp[j] < 0 && Walkable(new Vector2I(nx, ny)))
                    {
                        comp[j] = count;
                        q.Enqueue(j);
                    }
                }
            }
            count++;
        }
        return comp;
    }
}
