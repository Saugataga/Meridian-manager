using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Items;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

// The place scene seen in 3D (View3D/Place3D.cs). Nothing here changes how the place works: it lets the 3D view read
// the place as it is (the ground, what stands on it, the buildings, the people, you, the room you are in, the hour)
// and hands it the very actions the 2D scene's mouse and keys perform. The 2D scene keeps running underneath as the
// one source of truth; the 3D view only draws it and turns clicks on its ground into clicks on squares.
internal sealed partial class PlaceScene
{
    // Mirrors of the scene's own private kinds, in the same order (checked once below), for the 3D view to read.
    internal enum Ground3D : byte { Grass, Dirt, Road, Paving, Water, Edge, Frame, Trail, Sand, Mud, Bridge, Stairs }
    internal enum Thing3D : byte { None, TallGrass, Flower, Tree, Bush, Rock, Crop, Fence, Stall, Cliff, Cave, Stone, Lantern, Wall, Door, Reeds, Well, Bamboo, Log, Ruin, Crystal, Rampart, Arch, Crate, Paling }
    internal enum House3D : byte { House, Hall, Pagoda, Shop, Abode }
    internal enum Land3D : byte { Meadow, Jungle, Marsh, Lakes, Coast, Dunes, Peaks, Snow, Ash, Caverns, Mist, Isles }
    internal enum Room3D : byte { Inn, Shop, Hall, Pagoda, Abode }
    internal enum RoomTile3D : byte { Floor, Rug, Wall, Door, Counter, Shelf, Bed, Table, Desk, Mat, Altar, Dais, Seat, Pillar, Plant, Chest,
        Soil, Cauldron, Furnace, Anvil, Puppet, Bench, Disk, Dummy, Rack, Spring, Hollow, Hoard }

    static PlaceScene()
    {
        static bool Same<TA, TB>() where TA : struct, Enum where TB : struct, Enum => Enum.GetNames<TA>().SequenceEqual(Enum.GetNames<TB>());
        if (!Same<G, Ground3D>() || !Same<O, Thing3D>() || !Same<BKind, House3D>() || !Same<Land, Land3D>() || !Same<RKind, Room3D>() || !Same<RT, RoomTile3D>())
            GD.PushError("Wanderer: PlaceScene's 3D mirrors of its kinds are out of step (PlaceScene.Bridge3D.cs).");
    }

    /// <summary>Someone (or some beast) of the place, as the 3D view draws them. Pos is in squares (of the room when inside).</summary>
    internal readonly record struct Figure3D(object Key, Vector2 Pos, Vector2I Step, bool Moving, int Face, MapIcons.Look? Look, Beasts.Spec? Beast, bool Notable, bool Hunts, int Seed);

    // --- The 2D scene, standing aside ---------------------------------------------------------------

    /// <summary>Whether the 2D scene draws and takes the mouse. The 3D view turns it off while it shows the place; it still runs.</summary>
    internal bool Show2D
    {
        get => GodotObject.IsInstanceValid(Host) && Host.Visible;
        set
        {
            if (GodotObject.IsInstanceValid(Host))
                Host.Visible = value;
        }
    }

    /// <summary>
    /// Turns the walking keys before they move you: the scene's keys are screen directions of the 2D view (up is -y);
    /// the 3D view sets this to turn them by its camera, so W walks away from the camera. Null: as drawn in 2D.
    /// </summary>
    internal Func<Vector2I, Vector2I>? KeyTurn;

    // --- The ground --------------------------------------------------------------------------------

    internal int Size3D => W;
    internal bool Wild3D => wild;
    internal LocationType Type3D => Loc.Type;
    internal Land3D LandOf3D => (Land3D)land;
    internal string Title3D => room?.Name is { Length: > 0 } n ? n : Loc.Name;
    internal bool Garden3D => !wild || Loc.Type is LocationType.SectGate or LocationType.ClanEstate;
    internal IReadOnlyList<Vector2I> Exits3D => exits;
    internal Ground3D GroundAt3D(int x, int y) => In(new Vector2I(x, y)) ? (Ground3D)ground[Idx(x, y)] : Ground3D.Frame;
    internal Thing3D ThingAt3D(int x, int y) => In(new Vector2I(x, y)) ? (Thing3D)obj[Idx(x, y)] : Thing3D.None;
    internal bool Walkable3D(Vector2I p) => Walkable(p);
    internal bool WetBeside3D(int x, int y) => WetBeside(x, y);
    internal uint Hash3D(int x, int y) => Hash(x, y);
    internal Color FloorTone3D(float j) => FloorTone(j);
    internal Color DirtTone3D(float j) => DirtTone(j);
    internal Color CliffTone3D => CliffTone();

    internal IEnumerable<(Rect2I R, House3D Kind, Color Roof, Vector2I Door)> Buildings3D =>
        buildings.Select(b => (b.R, (House3D)b.Kind, b.Roof, b.Door));

    /// <summary>The building whose walls stand on a square, if any (a click on a house goes to its door).</summary>
    internal Vector2I? DoorOf3D(Vector2I p)
    {
        foreach (Building b in buildings)
            if (b.R.HasPoint(p))
                return b.Door;
        return null;
    }

    /// <summary>What the land holds (herbs, ores; hidden points), for the 3D view to draw.</summary>
    internal IEnumerable<(Vector2I At, MaterialKind Kind, int Grade, bool Picked)> Nodes3D(World world) =>
        nodes.Values.Select(n => (n.At, n.Kind, n.Grade, Picked(world, n.At)));

    /// <summary>The hidden points: found ones (what they are), and those your woken sense feels (Shimmer).</summary>
    internal IEnumerable<(Vector2I At, HiddenPoint Found, bool Shimmer)> Hidden3D(World world)
    {
        Sense(world);
        foreach (var (at, tile) in hiddenAt)
        {
            HiddenPoint found = Found(world, tile);
            bool shimmer = found == HiddenPoint.None && senses && LocalMap.Unfound(world, Loc, tile) != HiddenPoint.None;
            if (found != HiddenPoint.None || shimmer)
                yield return (at, found, shimmer);
        }
    }

    /// <summary>Changes when anything the land shows changes (a month turns, a point is found, a node picked, the sense wakes).</summary>
    internal int LandStamp3D(World world)
    {
        Sense(world);
        return HashCode.Combine(world.Date.TotalMonths, world.FoundPoints.Count, senses, picked.Count);
    }

    // --- You ---------------------------------------------------------------------------------------

    /// <summary>Where you stand, in squares (of the room when inside), between the square you left and the next.</summary>
    internal Vector2 Me3D => room is { } r ? ((Vector2)r.MeFrom).Lerp(r.Me, Ease(r.Prog)) : MePos;

    internal Vector2I Facing3D => room is { } r ? r.Facing : facing;
    internal bool MeMoving3D => room is { } r ? r.Prog < 1f : meProg < 1f;

    /// <summary>On a walk to somewhere clicked (not the keys).</summary>
    internal bool OnWay3D => room is { } r ? r.Path.Count > 0 : path.Count > 0;

    /// <summary>The step's phase, for the walk's bob.</summary>
    internal float MePhase3D => room is { } r ? r.Prog : meProg;

    internal bool Alert3D => alert > 0f;
    internal float Time3D => time;

    // --- The room you are in ------------------------------------------------------------------------

    /// <summary>The room you are in (compare by reference: a new one each time you go in), or null outside.</summary>
    internal object? RoomRef3D => room;

    internal Room3D RoomKind3D => room is { } r ? (Room3D)r.Kind : Room3D.Inn;
    internal int RoomW3D => room?.RW ?? 0;
    internal int RoomH3D => room?.RH ?? 0;
    internal Vector2I RoomDoor3D => room?.Door ?? default;
    internal bool RoomDen3D => room?.Den ?? false;
    internal Color RoomRoof3D => room?.Of.Roof ?? Colors.Gray;
    internal RoomTile3D RoomTileAt3D(int x, int y) => room is { } r ? (RoomTile3D)TileOf(r, new Vector2I(x, y)) : RoomTile3D.Wall;

    // --- The people ---------------------------------------------------------------------------------

    /// <summary>Everyone to draw now: the place's people and beasts outside, or the room's folk inside; your companions either way.</summary>
    internal IEnumerable<Figure3D> Figures3D(World world)
    {
        if (room is { } r)
        {
            foreach (var f in r.Folk)
                yield return new Figure3D(f, f.At, Vector2I.Zero, false, f.Face, f.Look, null, false, false, f.At.X * 31 + f.At.Y);
        }
        else
        {
            bool clear = KeepClear(world);
            foreach (Walker2 w in others)
            {
                Vector2 at = ((Vector2)w.From).Lerp(w.T, w.Prog);
                MapIcons.Look? look = w.Who != null && w.Beast == null ? People.LookOf(w.Who) : w.Folk;
                yield return new Figure3D(w, at, w.T - w.From, w.Prog < 1f, w.Face, look, w.Beast, w.Who != null && w.Beast == null, w.Hunts && !clear, w.Who?.Id ?? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(w));
            }
        }
        foreach (Follower f in party)
            yield return new Figure3D(f, FollowerPos(f), f.T - f.From, f.Prog < 1f, f.Face, f.Beast == null ? People.LookOf(f.Who) : null, f.Beast, false, false, f.Who.Id);
    }

    /// <summary>The name of whoever (or whatever, inside) is on a square, as the 2D scene labels it under the mouse.</summary>
    internal (string Text, Color Col)? NameAt3D(World world, Vector2I at)
    {
        if (party.FirstOrDefault(f => (Vector2I)FollowerPos(f).Round() == at) is { } fol)
            return (fol.Who.FullName + "  ·  " + Realm(fol.Who), Palette.Gold);
        if (room is { } r)
            return RoomThingName(r, at) is { } name ? (name, Palette.Gold) : null;
        if (OtherAt(at) is { Who: { } who, Beast: null })
            return (who.FullName + "  ·  " + Realm(who), Palette.Gold);
        if (OtherAt(at) is { Beast: not null } bw)
            return BeastName(world, bw) is { } bn ? (bn, Palette.Hex(0xe0a080)) : null;
        if (OtherAt(at) is { Who: { } named })
            return (named.FullName + "  ·  " + Realm(named), Palette.Gold);
        if (abodeAt is { } ab && ab.R.HasPoint(at) && AbodeOf(world) is { } abode)
            return (abode.Name, Palette.Gold);
        return null;
    }

    // --- The hour --------------------------------------------------------------------------------

    /// <summary>
    /// The hour and the sky as the 2D scene draws them: the day's phase (0 midnight, 0.5 noon), the sun's height
    /// (-1..1), how deep the night is (0..1, the plane's own dark where days do not turn), and the month's weather.
    /// </summary>
    internal (float Phase, float Sun, float Night, bool Cycles, Weather Weather) Sky3D(World world)
    {
        Weather w = SkyWeather(world);
        Season season = Seasons.Of(world.Date);
        Cultivation.Sim.Systems.Plane plane = SkyPlaneOf(world);
        float phase = SkyPhase(), sun = SkySun(phase, season);
        bool cycles = plane is Cultivation.Sim.Systems.Plane.Mortal or Cultivation.Sim.Systems.Plane.Upper;
        float night = cycles ? SkyNightOf(sun) : plane is Cultivation.Sim.Systems.Plane.Nether ? 0.7f : plane is Cultivation.Sim.Systems.Plane.Demon ? 0.45f : 0f;
        if (plane is Cultivation.Sim.Systems.Plane.Upper)
            night *= 0.6f;
        return (phase, sun, night, cycles, w);
    }

    /// <summary>The land's own weather that is not the month's: a desert's haze, a mist valley's mist.</summary>
    internal bool Dunes3D => Loc.Biome == Biome.Dunes;
    internal bool MistValley3D => Loc.Biome == Biome.MistValley;

    /// <summary>
    /// The lightning of a storm (and the qi storm's violet flicker) as the 2D scene flashes it (SkyFlashes), on the
    /// same clock: how strong the flash is now (0 none) and its colour.
    /// </summary>
    internal (float A, Color Col) Flash3D(Weather w)
    {
        if (w is not (Weather.Storm or Weather.QiStorm))
            return (0f, SkyFlash);
        const float Beat = 4.7f;
        int k = (int)MathF.Floor(time / Beat);
        if (SkyRand(k, 60) > (w == Weather.Storm ? 0.5f : 0.35f))
            return (0f, SkyFlash);
        float at = SkyRand(k, 61) * (Beat - 0.6f);
        float dt = time - k * Beat - at;
        if (dt < 0f || dt > 0.6f)
            return (0f, SkyFlash);
        float a = 0.42f * MathF.Exp(-dt * 9f) + (dt > 0.13f && dt < 0.2f ? 0.22f : 0f);
        return w == Weather.Storm ? (a, SkyFlash) : (a * 0.6f, SkyViolet);
    }

    // --- The marks of fights ----------------------------------------------------------------------

    internal enum Scar3D : byte { Trampled, Torn, Blood, Carcass }

    /// <summary>
    /// The marks of this month's fights here (PlaceScene.Scars.cs): where, what, its seed, how fresh (1 fresh, 0.2 a
    /// trace by the month's end, as the 2D scene fades them), and for a carcass the beast and the way it faced.
    /// </summary>
    internal List<(Vector2I At, Scar3D Kind, int Seed, float Fresh, Beasts.Spec? Spec, int Face)> Scars3D(World world)
    {
        var res = new List<(Vector2I, Scar3D, int, float, Beasts.Spec?, int)>();
        if (scars.Count == 0 || world.Player is not { } player || !scars.TryGetValue((Loc.Id, world.Date.TotalMonths), out var list))
            return res;
        double now = Days(world, player);
        foreach (Scar s in list)
        {
            float left = (float)Math.Clamp((now - s.Day) / Math.Max(1.0, DaysInMonth - s.Day), 0.0, 1.0);
            res.Add((s.At, (Scar3D)s.Kind, s.Seed, 1f - 0.8f * left, s.Spec, s.Face));
        }
        return res;
    }

    // --- Clicks --------------------------------------------------------------------------------------

    /// <summary>
    /// A click on a square (of the room when inside), as the 2D scene's left or right click on it: walk there; or,
    /// on someone or something, walk up to it and see to it (talk, the door, the stall, gather...).
    /// </summary>
    internal void Click3D(World world, Vector2I at)
    {
        if (room is { } r)
        {
            ClickRoom3D(world, r, at);
            return;
        }
        // As Input (PlaceScene.cs), from the square on.
        if (world.Player is not { } player)
            return;
        walkingOut = false;
        if (!In(at))
            return;
        var other = OtherAt(at);
        bool thing = other?.Who != null || other?.Folk != null || obj[Idx(at.X, at.Y)] is O.Door or O.Stall or O.Cave or O.Stone || ground[Idx(at.X, at.Y)] == G.Water || LandAt(at);
        if (thing)
        {
            Vector2I[] around = { at + new Vector2I(0, 1), at + new Vector2I(-1, 0), at + new Vector2I(1, 0), at + new Vector2I(0, -1) };
            foreach (Vector2I stand in around.OrderBy(s => s.DistanceSquaredTo(me)))
            {
                if (stand != me && !Walkable(stand))
                    continue;
                if (!Route(stand))
                    continue;
                onArrive = () =>
                {
                    facing = at - me;
                    if (facing.X != 0)
                        face = facing.X;
                    Ahead(world, player)?.Do();
                };
                return;
            }
            return;
        }
        onArrive = null;
        Route(at);
    }

    /// <summary>As RoomInput (PlaceScene.Rooms.cs), from the square on.</summary>
    private void ClickRoom3D(World world, RoomPlan r, Vector2I at)
    {
        if (world.Player is not { } player || Busy(world))
            return;
        r.OnArrive = null;
        if (at == r.Door)
        {
            if (RoomRoute(r, r.Door + new Vector2I(0, -1)))
                r.Path.Enqueue(r.Door);
            return;
        }
        bool thing = FolkAt(r, at) || TileOf(r, at) is not (RT.Floor or RT.Rug or RT.Wall);
        if (!thing)
        {
            RoomRoute(r, at);
            return;
        }
        Vector2I[] around = { at + new Vector2I(0, 1), at + new Vector2I(-1, 0), at + new Vector2I(1, 0), at + new Vector2I(0, -1) };
        foreach (Vector2I stand in around.OrderBy(p => p.DistanceSquaredTo(r.Me)))
        {
            if (stand != r.Me && !RoomWalkable(r, stand))
                continue;
            if (!RoomRoute(r, stand))
                continue;
            r.OnArrive = () =>
            {
                r.Facing = at - r.Me;
                if (r.Facing.X != 0)
                    r.Face = r.Facing.X;
                RoomAhead(world, player)?.Do();
            };
            return;
        }
    }
}
