using System.Reflection;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;

namespace Wanderer.Core;

/// <summary>What the game's map shows right now: the plane the player stands on, its regions and places.</summary>
internal sealed record Shown(Plane Plane, int? Realm, List<Region> Regions, List<Location> Places);

/// <summary>
/// Builds the land the way the game's map does, so coasts and terrain match it exactly: MapLand's own
/// (private) Gather and Build, through reflection. If a game update changes them, Wanderer draws its
/// own stand-in from the same regions instead, and says so in the log.
/// </summary>
internal static class LandSource
{
    /// <summary>The same choice as the game's MapView (PlaneShown, RealmShown, ShownOn, RegionShownOn).</summary>
    public static Shown Select(World world)
    {
        var map = world.Map;
        var player = world.Player;
        Plane plane = Plane.Mortal;
        int? realm = null;
        if (player != null)
        {
            Location here = InnerWorld.Outside(world, map.Get(player.LocationId));
            if (UpperRealm.IsUpper(world, map.Get(here.Id)))
                plane = Plane.Upper;
            else
            {
                Plane p = Planes.Of(world, here);
                if (p is Plane.Nether or Plane.Demon or Plane.Realm)
                    plane = p;
            }
            if (plane == Plane.Realm)
                realm = map.Regions[here.RegionId].RealmOf;
        }

        var regions = map.Regions.Where(r => Planes.Of(map, r) == plane && (plane != Plane.Realm || r.RealmOf == realm)).ToList();
        var places = map.Locations.Where(l => Planes.Of(world, l) == plane
            && (plane != Plane.Realm || map.Regions[l.RegionId].RealmOf == realm)
            && (player == null || (!GrandFormations.HiddenFrom(world, player, l.Id) && !SecretRealms.Hidden(world, player, l)))).ToList();
        return new Shown(plane, realm, regions, places);
    }

    /// <summary>
    /// Main thread: reads what the land needs from the world. Returns the slow half (tens to hundreds
    /// of milliseconds), to run off the main thread.
    /// </summary>
    public static Func<LandField> Prepare(World world, Shown shown, Action<string>? warn = null)
    {
        try
        {
            Type mapLand = typeof(SandboxCultivation.Ui.Widgets.MapLand);
            MethodInfo keyOf = AccessTools.Method(mapLand, "KeyOf") ?? throw new MissingMethodException("MapLand.KeyOf");
            MethodInfo gather = AccessTools.Method(mapLand, "Gather") ?? throw new MissingMethodException("MapLand.Gather");
            MethodInfo build = AccessTools.Method(mapLand, "Build") ?? throw new MissingMethodException("MapLand.Build");
            object key = keyOf.Invoke(null, new object[] { world, shown.Plane, shown.Regions, shown.Places })!;
            object inputs = gather.Invoke(null, new object[] { world, shown.Plane, shown.Regions, shown.Places, key })!;
            var standIn = StandInInputs(world, shown);
            return () =>
            {
                try
                {
                    return FromGame(build.Invoke(null, new[] { inputs })!, shown);
                }
                catch (Exception e)
                {
                    warn?.Invoke(Why(e));
                    return standIn();
                }
            };
        }
        catch (Exception e)
        {
            warn?.Invoke(Why(e));
            return StandInInputs(world, shown);
        }
    }

    private static string Why(Exception e) =>
        $"The game's map land is unavailable ({(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}); drawing Wanderer's own.";

    private static LandField FromGame(object land, Shown s)
    {
        T Get<T>(string name) => (T)(AccessTools.Field(land.GetType(), name) ?? throw new MissingFieldException("MapLand.Land." + name)).GetValue(land)!;
        var styles = Get<Array>("Style1");
        var ground = new Ground[styles.Length];
        for (int i = 0; i < ground.Length; i++)
            ground[i] = (Ground)Convert.ToByte(styles.GetValue(i));

        return new LandField
        {
            Nx = Get<int>("Nx"),
            Ny = Get<int>("Ny"),
            X0 = Get<float>("X0"),
            Y0 = Get<float>("Y0"),
            Cell = Get<float>("Cell"),
            Seed = Get<uint>("Seed"),
            Plane = s.Plane,
            F = Get<float[]>("F"),
            Deep = Get<float[]>("Deep"),
            Style = ground,
            Coast = new List<Vector2>(Get<List<Vector2>>("Coast")),
            Borders = new List<Vector2>(Get<List<Vector2>>("Borders")),
            FromGame = true,
        };
    }

    /// <summary>Main thread: copies what the stand-in needs, so it can be built on any thread.</summary>
    private static Func<LandField> StandInInputs(World world, Shown s)
    {
        var regions = s.Regions.Where(r => r.Terrain != "Sea").Select(r => (new Vector2((float)r.X, (float)r.Y), r.Terrain)).ToList();
        var places = s.Places.Select(p => new Vector2((float)p.X, (float)p.Y)).ToList();
        ulong worldSeed = world.Seed;
        return () => StandIn(worldSeed, s.Plane, regions, places);
    }

    /// <summary>A plain land from the regions: a soft blob around each region and place.</summary>
    private static LandField StandIn(ulong worldSeed, Plane plane, List<(Vector2 P, string Terrain)> land, List<Vector2> places)
    {
        float unit = plane == Plane.Realm ? 0.45f : 1f;
        var pts = land.Select(r => r.P).Concat(places).ToList();
        if (pts.Count == 0)
            pts.Add(Vector2.Zero);
        float pad = 24 * unit;
        float x0 = pts.Min(p => p.X) - pad, y0 = pts.Min(p => p.Y) - pad;
        float x1 = pts.Max(p => p.X) + pad, y1 = pts.Max(p => p.Y) + pad;
        float cell = Math.Max(Math.Max(x1 - x0, y1 - y0) / 300f, 0.06f);
        int nx = (int)MathF.Ceiling((x1 - x0) / cell) + 1, ny = (int)MathF.Ceiling((y1 - y0) / cell) + 1;
        var f = new float[nx * ny];
        var deep = new float[nx * ny];
        var style = new Ground[nx * ny];
        Array.Fill(f, -4f);
        uint seed = (uint)((int)(worldSeed ^ (worldSeed >> 32)) ^ ((int)plane * 7919));

        void Raise(Vector2 c, float r, Ground g)
        {
            int i0 = Math.Max(0, (int)((c.X - 2.2f * r - x0) / cell)), i1 = Math.Min(nx - 1, (int)((c.X + 2.2f * r - x0) / cell) + 1);
            int j0 = Math.Max(0, (int)((c.Y - 2.2f * r - y0) / cell)), j1 = Math.Min(ny - 1, (int)((c.Y + 2.2f * r - y0) / cell) + 1);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new Vector2(x0 + i * cell, y0 + j * cell);
                    float v = Math.Max(-4f, 1f - (p - c).LengthSquared() / (r * r));
                    int k = i + j * nx;
                    if (v > f[k])
                    {
                        f[k] = v;
                        style[k] = g;
                    }
                }
        }

        foreach (var r in land)
            Raise(r.P, 12f * unit, StyleOf(r.Terrain, plane));
        foreach (var p in places)
            Raise(p, 3.5f * unit, StyleAtNearest(style, f, nx, x0, y0, cell, p));
        for (int k = 0; k < f.Length; k++)
            deep[k] = Math.Clamp(-f[k] / 3f, 0f, 1f);

        return new LandField { Nx = nx, Ny = ny, X0 = x0, Y0 = y0, Cell = cell, Seed = seed, Plane = plane, F = f, Deep = deep, Style = style };
    }

    private static Ground StyleAtNearest(Ground[] style, float[] f, int nx, float x0, float y0, float cell, Vector2 p)
    {
        int i = Math.Clamp((int)((p.X - x0) / cell), 0, nx - 1);
        int j = Math.Clamp((int)((p.Y - y0) / cell), 0, f.Length / nx - 1);
        return f[i + j * nx] > -4f ? style[i + j * nx] : Ground.Grass;
    }

    /// <summary>The game's MapLand.TerrainStyle.</summary>
    public static Ground StyleOf(string terrain, Plane plane) => plane switch
    {
        Plane.Nether => Ground.Nether,
        Plane.Demon => Ground.Demon,
        _ => terrain switch
        {
            "Mountains" => Ground.Mountain,
            "Marshes" => Ground.Marsh,
            "Desert" => Ground.Desert,
            "Forest" => Ground.Forest,
            "Valleys" or "Hills" => Ground.Hills,
            "Wastes" => Ground.Ash,
            "Highlands" => Ground.Snow,
            "Lakelands" => Ground.Lake,
            "Sea" => Ground.Isle,
            _ => Ground.Grass,
        },
    };
}
