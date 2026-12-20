using Cultivation.Sim.Worlds;
using Godot;

namespace Wanderer.Core;

internal sealed record Place(int Id, string Name, LocationType Type, Vector2 P, int RegionId, int Danger, int? Owner, bool CultivatorCity);

internal sealed record Road(int A, int B, Vector2[] Points, bool Sea, Rect2 Bounds);

/// <summary>
/// Everything Wanderer draws for one plane: the land, its places and the roads between them.
/// Gathered from the world on the main thread (cheap); the land itself is built in the background.
/// </summary>
internal sealed class Atlas
{
    public required LandField Land { get; init; }
    public required TerrainShader Shader { get; init; }
    public required Shown Shown { get; init; }
    public required List<Place> Places { get; init; }
    public required Dictionary<int, Place> ById { get; init; }
    public required List<Road> Roads { get; init; }
    public required List<(string Name, Vector2 P)> Regions { get; init; }
    public long Key { get; init; }

    private Dictionary<(int, int), Road>? roadIndex;

    /// <summary>The road between two places, either way round, if there is one.</summary>
    public Road? RoadBetween(int a, int b)
    {
        roadIndex ??= Roads.GroupBy(r => (Math.Min(r.A, r.B), Math.Max(r.A, r.B))).ToDictionary(g => g.Key, g => g.First());
        return roadIndex.TryGetValue((Math.Min(a, b), Math.Max(a, b)), out Road? r) ? r : null;
    }

    /// <summary>Main thread: read what is needed from the world. Returns the background half.</summary>
    /// <param name="shown">What to draw; by default the same choice the game's map makes.</param>
    /// <param name="straight">Roads as straight lines between places, as the game's own map draws them.</param>
    public static Func<Atlas> Gather(World world, Action<string>? warn = null, Shown? shown = null, bool straight = false)
    {
        shown ??= LandSource.Select(world);
        var places = shown.Places.Select(l => new Place(l.Id, l.Name, l.Type, new Vector2((float)l.X, (float)l.Y), l.RegionId, l.Danger, l.OwnerFactionId, l.CultivatorCity)).ToList();
        var ids = places.ToDictionary(p => p.Id);
        var links = new List<(int A, int B)>();
        foreach (var l in shown.Places)
            foreach (int to in l.Connections)
                if (l.Id < to && ids.ContainsKey(to))
                    links.Add((l.Id, to));
        var regions = shown.Regions.Where(r => r.Terrain != "Sea").Select(r => (r.Name, new Vector2((float)r.X, (float)r.Y))).ToList();
        long key = HashCode.Combine(world.Seed, shown.Plane, shown.Realm, places.Count, links.Count, shown.Regions.Count, straight);
        Func<LandField> land = LandSource.Prepare(world, shown, warn);

        return () =>
        {
            LandField field = land();
            var roads = links.Select(k => MakeRoad(field, ids[k.A], ids[k.B], straight)).ToList();
            return new Atlas
            {
                Land = field,
                Shader = new TerrainShader(field),
                Shown = shown,
                Places = places,
                ById = ids,
                Roads = roads,
                Regions = regions,
                Key = key,
            };
        };
    }

    /// <summary>A gently curving road, the same every time; a sea route if it crosses water.</summary>
    private static Road MakeRoad(LandField f, Place a, Place b, bool straight = false)
    {
        Vector2 d = b.P - a.P;
        int wet = 0;
        for (int i = 1; i < 8; i++)
        {
            Vector2 q = a.P + d * (i / 8f);
            if (f.Sample(q.X, q.Y) < 0)
                wet++;
        }
        bool sea = wet >= 2;
        float bend = straight ? 0f : (Noise.Hash(Math.Min(a.Id, b.Id), Math.Max(a.Id, b.Id), f.Seed + 71) - 0.5f) * (sea ? 0.12f : 0.32f);
        Vector2 ctrl = (a.P + b.P) / 2 + new Vector2(-d.Y, d.X) * bend;
        int n = Math.Clamp((int)(d.Length() / f.Cell / 1.5f), 6, 40);
        var pts = new Vector2[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            Vector2 p = a.P * (1 - t) * (1 - t) + ctrl * 2 * t * (1 - t) + b.P * t * t;
            if (!sea && !straight && i > 0 && i < n)
            {
                // A little wander along the way, fading out at both ends.
                float k = MathF.Sin(t * MathF.PI);
                p += new Vector2(Noise.Fbm(p.X / f.Cell * 0.6f, p.Y / f.Cell * 0.6f, f.Seed + 73, 2),
                                 Noise.Fbm(p.X / f.Cell * 0.6f + 9, p.Y / f.Cell * 0.6f, f.Seed + 79, 2)) * f.Cell * 0.5f * k;
            }
            pts[i] = p;
        }
        var min = pts.Aggregate((p, q) => new Vector2(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y)));
        var max = pts.Aggregate((p, q) => new Vector2(Math.Max(p.X, q.X), Math.Max(p.Y, q.Y)));
        return new Road(a.Id, b.Id, pts, sea, new Rect2(min, max - min));
    }

    /// <summary>How far props keep from a place, in cells.</summary>
    public static float ClearRadius(LocationType t) => t switch
    {
        LocationType.City => 1.1f,
        LocationType.SectGate or LocationType.ClanEstate => 0.9f,
        LocationType.MortalTown => 0.75f,
        LocationType.Wilderness or LocationType.SpiritVein => 0.25f,
        _ => 0.5f,
    };

    /// <summary>Places and land roads that touch a square, as clearings for its props.</summary>
    public List<Clearing> ClearingsIn(Rect2 r)
    {
        float c = Land.Cell;
        var list = new List<Clearing>();
        var grown = r.Grow(c * 1.2f);
        foreach (var p in Places)
            if (grown.HasPoint(p.P))
                list.Add(new Clearing(p.P, p.P, ClearRadius(p.Type) * c));
        foreach (var road in Roads)
        {
            if (road.Sea || !road.Bounds.Grow(c * 0.2f).Intersects(r))
                continue;
            for (int i = 0; i + 1 < road.Points.Length; i++)
                list.Add(new Clearing(road.Points[i], road.Points[i + 1], c * 0.14f));
        }
        return list;
    }
}
