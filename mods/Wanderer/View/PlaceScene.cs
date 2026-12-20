using Cultivation.Sim.Characters;
using Cultivation.Sim.Events;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Wanderer.Core;
using MapView = SandboxCultivation.Ui.Widgets.MapView;

namespace Wanderer.View;

/// <summary>
/// Inside a place: its own ground, seen from above, that you walk square by square. The game's grid of the place
/// (LocalMap) is the plan of it: each of its spots is a block of ground here, built as what the spot is (a town's
/// gate, streets, market, halls and peak; the wild's open ground, thickets, rocks, springs, beasts' hollows,
/// ridges and heart). Walking from one block to the next is the game's own walk between spots. The people the
/// game has here stand on their spots; in the wild, beasts roam and the tall grass hides more, and the deeper
/// and more dangerous the ground, the more often they find you (the game's own beast fight).
/// </summary>
internal sealed partial class PlaceScene
{
    private enum G : byte { Grass, Dirt, Road, Paving, Water, Edge, Frame, Trail, Sand, Mud, Bridge, Stairs }
    private enum O : byte { None, TallGrass, Flower, Tree, Bush, Rock, Crop, Fence, Stall, Cliff, Cave, Stone, Lantern, Wall, Door, Reeds, Well, Bamboo, Log, Ruin, Crystal, Rampart, Arch, Crate, Paling }
    private enum BKind : byte { House, Hall, Pagoda, Shop, Abode }

    private sealed record Building(Rect2I R, BKind Kind, Color Roof, Vector2I Door);

    private sealed class Walker2
    {
        public Vector2I T, From;
        public float Prog = 1f, Wait;
        public int Face = 1;
        public Character? Who;          // a person (or a named beast) of the place
        public Beasts.Spec? Beast;      // a wild beast
        public int Block;
        public bool Hunts;              // comes for you when near
        public MapIcons.Look? Folk;     // one of the ordinary folk of the place
        public string Words = "";
        public int Index = -1;          // which of the place's roaming beasts this month
        public Cultivation.Sim.Combat.BeastKind? Kind; // the game's kind of a wild beast
    }

    private const int B = 13, Mid = 6;
    private static readonly Color Ink = Palette.Ink;
    private const string Shy = "The beast shies away; this ground has had blood enough this month.";

    // What the wild remembers of you, for the life of this world: the month of your last fight in each place,
    // and the roaming beasts you have fought there that month (place, month, which beast).
    private static World? knownWorld;
    private static readonly Dictionary<int, int> lastFight = new();
    private static readonly HashSet<(int Loc, int Month, int Index)> gone = new();

    private static void Remember(World world)
    {
        if (ReferenceEquals(knownWorld, world))
            return;
        knownWorld = world;
        lastFight.Clear();
        gone.Clear();
        scars.Clear();
        brawl = null;
    }

    public Location Loc { get; }
    private readonly TileGrid grid;
    private readonly bool wild;
    private readonly int W;
    private readonly G[] ground;
    private readonly O[] obj;
    private readonly int[] blockOf;
    private readonly List<Building> buildings = new();
    private readonly Dictionary<Vector2I, Building> doorAt = new();
    private readonly List<Walker2> others = new();
    private readonly Random rng;

    public Control Host { get; }
    private readonly MapView view;
    private float ts = 40f;

    // You.
    private Vector2I me, meFrom;
    private float meProg = 1f;
    private int face = 1;
    private Vector2I facing = new(0, 1);
    private readonly Queue<Vector2I> path = new();
    private Action? onArrive;
    private float blockedFor;       // how long someone has stood in the way of a walk
    private Vector2I? waitingFor;   // a step on to a spot that takes months, being walked
    private int calm = 3;           // steps before the wild can find you again
    private float alert;            // the "!" before a beast is on you
    private Action? afterAlert;
    private bool walkingOut;        // on your way out of the place
    private bool clearDrawn;        // the beasts keep clear of you, as last drawn
    private string? said;
    private ulong saidAt;
    private float time;

    public bool Left { get; private set; }

    private int Idx(int x, int y) => y * W + x;
    private bool In(Vector2I p) => p.X >= 0 && p.Y >= 0 && p.X < W && p.Y < W;

    private PlaceScene(MapView view, World world, Location loc)
    {
        this.view = view;
        Loc = loc;
        grid = LocalMap.Grid(world, loc);
        wild = !loc.IsSettlement;
        W = grid.Size * B + 2;
        ground = new G[W * W];
        obj = new O[W * W];
        blockOf = new int[W * W];
        rng = new Random(loc.Id * 7919 + 17);
        Build(world);
        Host = new Control { Name = "WandererPlace", MouseFilter = Control.MouseFilterEnum.Stop, FocusMode = Control.FocusModeEnum.None, ClipContents = true };
        Host.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ts = Math.Clamp(Math.Min(view.Size.X, view.Size.Y) / 17f, 20f, 44f);
        Host.Draw += () => Draw(world);
        Host.GuiInput += e => Input(world, e);
        view.AddChild(Host);
        view.MoveChild(Host, 0);
    }

    /// <summary>
    /// Opens a place, with you on the spot the game has you on: just inside the way out when you are at its
    /// outskirts, else on the crossroads of your spot. <paramref name="arriving"/>: you have just come in from the
    /// road; it only turns you to face into the place when you stand at its edge.
    /// </summary>
    public static PlaceScene Open(MapView view, World world, Location loc, Character player, bool arriving)
    {
        Remember(world);
        var s = new PlaceScene(view, world, loc);
        int tile = Math.Clamp(LocalMap.TileOf(world, player), 0, s.grid.Count - 1);
        if (tile == 0)
        {
            s.me = s.Inside(s.exits[0]);
            s.face = 1;
            s.facing = new Vector2I(1, 0);
        }
        else
            s.me = s.hub[tile];
        s.meFrom = s.me;
        s.Populate(world, player);
        s.Gather(world, player); // your companions, about you
        s.regather = false;
        return s;
    }

    public void Close()
    {
        if (GodotObject.IsInstanceValid(Host))
            Host.QueueFree();
    }

    // --- Laying out the place ----------------------------------------------------------------------

    private void Build(World world)
    {
        var danger = new int[grid.Count];
        foreach (Tile t in grid.Tiles)
            danger[t.Index] = LocalMap.At(world, Loc, t.Index).Danger;
        Biome? biome = Loc.Biome;
        try
        {
            biome ??= Biomes.Of(world, Loc)?.Biome;
        }
        catch
        {
        }
        Lay(danger, biome); // PlaceScene.Layout.cs
        RaiseAbode(world, danger); // PlaceScene.Abode.cs
        Settle(Array.Empty<Vector2I>());
        Decorate(world);
        // What the ground put down must be come at too, and must not cut a way off.
        Settle(nodes.Keys.Concat(hiddenAt.Keys).ToList());
        FinishHubs();
    }

    // --- Who is here ---------------------------------------------------------------------------

    private void Populate(World world, Character player)
    {
        others.Clear();
        var taken = new HashSet<Vector2I> { me };
        if (People.ByPlace(world).TryGetValue(Loc.Id, out var here))
            foreach (Character who in here.Where(c => !player.CompanionIds.Contains(c.Id)).Take(40))
            {
                int tile = Math.Clamp(LocalMap.TileOf(world, who), 0, grid.Count - 1);
                if (FreeIn(tile, taken, new Random(who.Id)) is not { } at)
                    continue;
                taken.Add(at);
                others.Add(new Walker2 { T = at, From = at, Who = who, Block = tile, Wait = (float)rng.NextDouble() * 3f, Beast = who.IsBeast ? Beasts.Wolf : null });
            }
        if (!wild)
        {
            // The ordinary folk of the place, who are no one in particular: townsfolk, traders, disciples at their chores.
            int folk = Loc.Type switch
            {
                LocationType.City => 22,
                LocationType.MortalTown => 12,
                LocationType.SectGate or LocationType.ClanEstate => 9,
                _ => 5,
            };
            string[] lines = Loc.Type switch
            {
                LocationType.SectGate => new[] { "An outer disciple sweeps the steps and does not look up.", "\"The elders are in closed cultivation again.\"", "A disciple hurries past with a stack of jade slips.", "\"Mind the formation lines, they bite.\"" },
                LocationType.ClanEstate => new[] { "A servant of the house bows low and keeps walking.", "\"The young master is in a temper today.\"", "A guard eyes your cultivation, then looks away." },
                _ => new[] { "\"Fresh buns! Two coppers!\"", "A townsman nods to you and goes on his way.", "\"Beasts took another cart on the north road.\"", "An old woman haggles over the price of salt.", "\"They say an immortal passed through last spring.\"", "Children run past, playing at sword immortals.", "\"Keep out of the hills after dark.\"" },
            };
            Color[] robes = { Palette.Hex(0x6a6050), Palette.Hex(0x7a6858), Palette.Hex(0x4e5a4a), Palette.Hex(0x5a4e44), Palette.Hex(0x6e5a3e), Palette.Hex(0x4a5260) };
            bool sect = Loc.Type is LocationType.SectGate;
            for (int k = 0; k < folk; k++)
            {
                if (FreeIn(rng.Next(grid.Count), taken, rng) is not { } at)
                    continue;
                taken.Add(at);
                bool female = rng.Next(2) == 0;
                var look = sect ? new MapIcons.Look(female, Palette.Hex(0xd8d0bc), Palette.Hex(0x4a6a8a)) : new MapIcons.Look(female, robes[rng.Next(robes.Length)], Palette.Hex(0xb8a88a));
                others.Add(new Walker2 { T = at, From = at, Block = blockOf[Idx(at.X, at.Y)], Folk = look, Words = lines[rng.Next(lines.Length)], Wait = (float)rng.NextDouble() * 3f });
            }
            return;
        }
        // The wild's own beasts, more of them the deeper and more dangerous the ground. They are the same beasts
        // all month (each drawn from the place, the month and its number), and those you have fought this month
        // stay gone; the next month brings new ones.
        int month = world.Date.TotalMonths, index = 0;
        foreach (Tile t in grid.Tiles)
        {
            Spot spot = LocalMap.At(world, Loc, t.Index);
            if (spot.Danger < 5)
                continue;
            var kinds = Exploration.BeastsHere(world, spot);
            int n = 1 + spot.Danger / 30;
            for (int k = 0; k < n; k++, index++)
            {
                if (gone.Contains((Loc.Id, month, index)))
                    continue;
                var r = new Random(unchecked(Loc.Id * 7919 + month * 104729 + index * 31 + 3));
                if (FreeIn(t.Index, taken, r) is not { } at)
                    continue;
                taken.Add(at);
                var kind = kinds.Count > 0 ? kinds[r.Next(kinds.Count)] : null;
                others.Add(new Walker2 { T = at, From = at, Block = t.Index, Index = index, Kind = kind, Beast = BeastLook(kind), Hunts = spot.Danger >= 25 && r.NextDouble() < 0.6, Wait = (float)r.NextDouble() * 2f });
            }
        }
    }

    private static Beasts.Spec SpecOf(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("serpent") || n.Contains("snake") || n.Contains("python") || n.Contains("viper") || n.Contains("dragon") || n.Contains("eel"))
            return Beasts.Serpent;
        if (n.Contains("scorpion") || n.Contains("spider") || n.Contains("centipede"))
            return Beasts.Scorpion;
        if (n.Contains("crane") || n.Contains("bird") || n.Contains("hawk") || n.Contains("eagle") || n.Contains("phoenix") || n.Contains("crow"))
            return Beasts.Crane;
        if (n.Contains("tiger") || n.Contains("lion"))
            return Beasts.Tiger;
        if (n.Contains("leopard") || n.Contains("cat") || n.Contains("panther"))
            return Beasts.Leopard;
        if (n.Contains("boar") || n.Contains("bear") || n.Contains("pig"))
            return Beasts.Boar;
        if (n.Contains("deer") || n.Contains("stag") || n.Contains("qilin"))
            return Beasts.Deer;
        if (n.Contains("goat") || n.Contains("ram") || n.Contains("ox"))
            return Beasts.Goat;
        if (n.Contains("hound") || n.Contains("fire") || n.Contains("flame"))
            return Beasts.Hound;
        return Beasts.Wolf;
    }

    private Vector2I? FreeIn(int tile, HashSet<Vector2I> taken, Random r)
    {
        Tile t = grid.Tiles[tile];
        int ox = 1 + t.X * B, oy = 1 + t.Y * B;
        for (int k = 0; k < 80; k++)
        {
            var p = new Vector2I(ox + r.Next(B), oy + r.Next(B));
            if (Walkable(p) && !taken.Contains(p) && p.DistanceTo(me) > 2)
                return p;
        }
        return null;
    }

    // --- Moving about --------------------------------------------------------------------------

    private bool Walkable(Vector2I p)
    {
        if (!In(p))
            return false;
        int i = Idx(p.X, p.Y);
        if (ground[i] is G.Water or G.Frame)
            return false;
        return obj[i] is O.None or O.TallGrass or O.Flower or O.Crop or O.Reeds or O.Arch;
    }

    private Walker2? OtherAt(Vector2I p) => others.FirstOrDefault(o => o.T == p || (o.Prog < 1f && o.From == p));

    private float mePhase, paceAt = -99f;
    private double pace = 5.0;

    /// <summary>
    /// Seconds for a step onto <paramref name="to"/>: the game's own pace (Exploration.TravelSpeed: realm, movement
    /// arts, mounts, the season, and your legs, so a broken one limps), slowed by the ground as it is drawn there
    /// (sand, mud, tall grass, reeds, stairs) and quickened on a road. Shift hurries.
    /// </summary>
    private float StepTime(World world, Character player, Vector2I to)
    {
        if (time - paceAt > 0.5f || time < paceAt)
        {
            paceAt = time;
            pace = Exploration.TravelSpeed(world, player);
        }
        float perSec = Math.Clamp(5f * MathF.Sqrt((float)(pace / 5.0)), 1.2f, 12f) * Going(to);
        if (Godot.Input.IsKeyPressed(Key.Shift))
            perSec *= 1.8f;
        return 1f / perSec;
    }

    /// <summary>How quickly a square is crossed, against open ground.</summary>
    private float Going(Vector2I p)
    {
        if (!In(p))
            return 1f;
        int i = Idx(p.X, p.Y);
        float g = ground[i] switch
        {
            G.Road or G.Paving or G.Bridge => 1.15f,
            G.Trail => 1.05f,
            G.Sand => 0.75f,
            G.Mud => 0.6f,
            G.Stairs => 0.75f,
            _ => land == Land.Snow ? 0.8f : 1f,
        };
        return g * obj[i] switch
        {
            O.TallGrass => 0.8f,
            O.Reeds => 0.65f,
            O.Crop => 0.85f,
            _ => 1f,
        };
    }

    private Vector2 MePos => ((Vector2)meFrom).Lerp(me, Ease(meProg));
    private static float Ease(float t) => Math.Clamp(t, 0f, 1f);

    // The 3D view turns the keys by its camera (KeyTurn, PlaceScene.Bridge3D.cs).
    private Vector2I KeysDir() => KeysDir2D() is var d && d != Vector2I.Zero && KeyTurn != null ? KeyTurn(d) : d;

    private Vector2I KeysDir2D()
    {
        if (Godot.Input.IsKeyPressed(Key.Ctrl) || Godot.Input.IsKeyPressed(Key.Alt))
            return Vector2I.Zero;
        if (Godot.Input.IsKeyPressed(Key.Left) || Godot.Input.IsKeyPressed(Key.A)) return new Vector2I(-1, 0);
        if (Godot.Input.IsKeyPressed(Key.Right) || Godot.Input.IsKeyPressed(Key.D)) return new Vector2I(1, 0);
        if (Godot.Input.IsKeyPressed(Key.Up) || Godot.Input.IsKeyPressed(Key.W)) return new Vector2I(0, -1);
        if (Godot.Input.IsKeyPressed(Key.Down) || Godot.Input.IsKeyPressed(Key.S)) return new Vector2I(0, 1);
        return Vector2I.Zero;
    }

    public void Update(World world, Character player, float dt, bool keys)
    {
        time += dt;
        if (!GodotObject.IsInstanceValid(Host))
            return;
        Host.Size = view.Size;
        Host.QueueRedraw();
        var screen = GameMap.ScreenOf(view);
        // A dialog of the game's open counts as busy too: nothing walks on (or asks again) under it.
        bool busy = Busy(world);
        PartyUpdate(world, player, dt); // PlaceScene.Party.cs
        ScarsUpdate(world, player);     // PlaceScene.Scars.cs
        if (RoomUpdate(world, player, dt, keys, busy))
            return;

        if (alert > 0f)
        {
            alert -= dt;
            if (alert <= 0f)
            {
                var a = afterAlert;
                afterAlert = null;
                a?.Invoke();
            }
            return;
        }

        // Others go about.
        bool clear = KeepClear(world);
        foreach (Walker2 o in others)
            Stroll(world, player, o, dt, busy, clear);

        float stepTime = StepTime(world, player, me);
        partyPace = stepTime;
        if (meProg < 1f)
        {
            meProg += dt / stepTime;
            mePhase += dt / stepTime * 0.64f;
            if (meProg >= 1f)
            {
                meProg = 1f;
                Arrived(world, player, busy);
            }
            return;
        }
        if (busy)
            return;
        // A long walk on to the next spot, done: take the step.
        if (waitingFor is { } wf)
        {
            if (LocalMap.TileOf(world, player) == blockOf[Idx(wf.X, wf.Y)])
            {
                waitingFor = null;
                Begin(wf);
                if (walkingOut)
                    WalkOut();
            }
            return;
        }

        Vector2I dir = keys ? KeysDir() : Vector2I.Zero;
        bool byKeys = dir != Vector2I.Zero;
        if (dir != Vector2I.Zero)
        {
            path.Clear();
            onArrive = null;
            walkingOut = false;
        }
        else if (path.Count > 0)
        {
            Vector2I next = path.Peek();
            dir = next - me;
            if (Math.Abs(dir.X) + Math.Abs(dir.Y) != 1)
            {
                path.Clear();
                return;
            }
        }
        else if (onArrive != null)
        {
            var a = onArrive;
            onArrive = null;
            a();
            return;
        }
        if (dir == Vector2I.Zero)
            return;
        facing = dir;
        if (dir.X != 0)
            face = dir.X;
        Vector2I to = me + dir;
        if (path.Count > 0)
            path.Dequeue();
        if (In(to) && ground[Idx(to.X, to.Y)] == G.Edge)
        {
            Left = true;
            return;
        }
        if (!Walkable(to))
        {
            path.Clear();
            return;
        }
        if (OtherAt(to) is { Beast: null })
        {
            // Someone is in the way: walk round them, or wait a moment for them to move; then give up.
            if (path.Count > 0 && !byKeys)
            {
                Vector2I dest = path.Last();
                bool out_ = walkingOut;
                var arrive = onArrive;
                if (Route(dest, aroundPeople: true))
                {
                    walkingOut = out_;
                    onArrive = arrive;
                    blockedFor = 0f;
                    return;
                }
                // No way round: wait (the way kept as it was) a moment for them to move.
                if ((blockedFor += dt) < 2f)
                {
                    path.Clear();
                    Route(dest);
                    walkingOut = out_;
                    onArrive = arrive;
                    return;
                }
            }
            blockedFor = 0f;
            path.Clear();
            return;
        }
        blockedFor = 0f;
        if (OtherAt(to) is { Beast: not null } beast)
        {
            if (clear)
            {
                // This month the wild has had its fill of you: the beast keeps its distance.
                Say(Shy);
                if (!ShyAway(beast))
                    path.Clear(); // it has nowhere to go; nor have you, that way
                return;
            }
            path.Clear();
            Fight(world, player, beast);
            return;
        }
        // On to another spot of the place: the game's walk.
        int fromBlock = LocalMap.TileOf(world, player), toBlock = blockOf[Idx(to.X, to.Y)];
        if (toBlock >= 0 && toBlock != fromBlock)
        {
            string? why = LocalMap.CannotWalk(world, player, toBlock);
            if (why != null)
            {
                Say(why);
                path.Clear();
                return;
            }
            // The time is in the walking (PlaceScene.Clock.cs): no stop at the edge, no months in one jump.
            EnterSpot(world, player, toBlock);
        }
        Begin(to);
    }

    private void Begin(Vector2I to)
    {
        meFrom = me;
        me = to;
        meProg = 0f;
        Trod(meFrom);
    }

    private void Arrived(World world, Character player, bool busy)
    {
        if (!wild || calm-- > 0 || busy || KeepClear(world))
            return;
        int block = blockOf[Idx(me.X, me.Y)];
        if (block < 0)
            return;
        int danger = LocalMap.At(world, Loc, block).Danger;
        if (danger < 5)
            return;
        bool grass = obj[Idx(me.X, me.Y)] == O.TallGrass;
        double chance = grass ? 0.05 + danger * 0.0015 : danger * 0.0003;
        if (rng.NextDouble() < chance)
            Fight(world, player, null);
    }

    /// <summary>
    /// A beast is on you: a moment's warning, then the game's own fight (fight, flee or hide). The place's beasts
    /// then keep clear of you for the rest of the month, and a roaming beast you fought stays gone that month.
    /// </summary>
    private void Fight(World world, Character player, Walker2? beast)
    {
        path.Clear();
        onArrive = null;
        walkingOut = false;
        alert = 0.7f;
        calm = 6;
        afterAlert = () =>
        {
            if (Busy(world) || KeepClear(world))
                return;
            int month = world.Date.TotalMonths;
            lastFight[Loc.Id] = month;
            Brace(player, beast);
            if (beast != null)
            {
                others.Remove(beast);
                if (beast.Who == null && beast.Index >= 0)
                    gone.Add((Loc.Id, month, beast.Index));
            }
            EventCatalog.Trigger(world, player, "beast", FightContext(world, beast));
            GameMap.ScreenOf(view)?.AfterAction();
        };
    }

    /// <summary>The game is showing an event or passing time: nothing here moves on you.</summary>
    private bool Busy(World world) => world.PendingEvent != null || GameMap.ScreenOf(view) is { } g && (g.TimePassing || overlayOf(g) != null);

    /// <summary>This place has seen a fight of yours this month: its beasts keep clear of you until the next.</summary>
    private bool KeepClear(World world) => wild && lastFight.TryGetValue(Loc.Id, out int m) && m == world.Date.TotalMonths;

    /// <summary>A beast moves off, away from you, if it has room to. False if it cannot.</summary>
    private bool ShyAway(Walker2 o)
    {
        if (o.Prog < 1f)
            return true;
        Vector2I[] dirs = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
        Vector2I best = o.T;
        float far = o.T.DistanceSquaredTo(me);
        foreach (Vector2I d in dirs)
        {
            Vector2I to = o.T + d;
            if (!Walkable(to) || to == me || OtherAt(to) != null || blockOf[Idx(to.X, to.Y)] != o.Block)
                continue;
            if (to.DistanceSquaredTo(me) > far)
            {
                far = to.DistanceSquaredTo(me);
                best = to;
            }
        }
        if (best == o.T)
            return false;
        Vector2I step = best - o.T;
        if (step.X != 0)
            o.Face = step.X;
        o.From = o.T;
        o.T = best;
        o.Prog = 0f;
        o.Wait = 1.2f;
        return true;
    }

    private void Stroll(World world, Character player, Walker2 o, float dt, bool busy, bool clear)
    {
        if (o.Prog < 1f)
        {
            o.Prog = Math.Min(1f, o.Prog + dt / (o.Beast != null ? 0.28f : 0.45f));
            return;
        }
        if (busy || (o.Wait -= dt) > 0f)
            return;
        bool roaming = o.Beast != null && o.Who == null;
        if (roaming && clear && o.T.DistanceSquaredTo(me) <= 1)
        {
            // Come up beside you in a month it has had its fill: it shies away.
            ShyAway(o);
            Say(Shy);
            return;
        }
        Vector2I step;
        if (o.Hunts && !clear && o.T.DistanceTo(me) <= 4.5f && alert <= 0f)
        {
            // It has your scent.
            Vector2I d = me - o.T;
            step = Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vector2I(Math.Sign(d.X), 0) : new Vector2I(0, Math.Sign(d.Y));
            o.Wait = 0.15f;
        }
        else
        {
            step = rng.Next(4) switch { 0 => new(1, 0), 1 => new(-1, 0), 2 => new(0, 1), _ => new(0, -1) };
            o.Wait = 0.8f + (float)rng.NextDouble() * (o.Beast != null ? 2f : 3.5f);
        }
        Vector2I to = o.T + step;
        if (to == me && roaming && !clear)
        {
            Fight(world, player, o);
            return;
        }
        // People keep to their own spot of the place; beasts to theirs.
        if (!Walkable(to) || to == me || OtherAt(to) != null || FollowerAt(to) != null || blockOf[Idx(to.X, to.Y)] != o.Block)
            return;
        if (step.X != 0)
            o.Face = step.X;
        o.From = o.T;
        o.T = to;
        o.Prog = 0f;
    }

    private void Say(string text)
    {
        said = text;
        saidAt = Time.GetTicksMsec();
    }

    // --- Doing things ----------------------------------------------------------------------------

    /// <summary>What lies in front of you, and what you can do with it.</summary>
    public (string Text, Action Do)? Ahead(World world, Character player)
    {
        if (InRoom)
            return RoomAhead(world, player);
        Vector2I at = me + facing;
        if (!In(at))
            return null;
        if (OtherAt(at) is { Who: { } who })
            return PersonAhead(world, player, who);
        if (OtherAt(at) is { Folk: not null } f)
            return FolkAhead(world, player, f);
        if (FollowerAt(at) is { } companion)
            return PersonAhead(world, player, companion.Who);
        if (LandAhead(world, player, at) is { } land)
            return land;
        int i = Idx(at.X, at.Y);
        switch (obj[i])
        {
            case O.Door when doorAt.TryGetValue(at, out var b):
                return DoorAhead(world, player, b);
            case O.Stall:
                return StallAhead(world, player);
            case O.Cave:
                return ("Hunt here  [E]", () => Hunt(world, player));
            case O.Stone:
                return ("The heart  [E]", () => Walker.ShowPlaceTab(view));
        }
        if (ground[i] == G.Water)
        {
            string words = LocalMap.FeatureWords(grid.Tiles[blockOf[i] < 0 ? 0 : blockOf[i]]);
            return ("The spring  [E]", () => Say(words.Length > 0 ? Cap(words) + "." : "Clear water, thick with qi."));
        }
        return null;
    }

    private void Hunt(World world, Character player)
    {
        if (Exploration.CannotHunt(world, player) is { } why)
        {
            Say(why);
            return;
        }
        var screen = GameMap.ScreenOf(view);
        screen?.Confirm("Into the Hollow", "Track down the beast that lairs here. It takes a month, and it will fight.", "Go in", () =>
        {
            Tell(Exploration.Hunt(world, player));
            screen.AfterAction();
        });
    }

    /// <summary>The line at the foot of the screen.</summary>
    public string Line(World world, Character player)
    {
        if (said != null && Time.GetTicksMsec() - saidAt < 4500)
            return said;
        if (InRoom)
            return RoomLine(world, player);
        int block = Math.Clamp(LocalMap.TileOf(world, player), 0, grid.Count - 1);
        Spot spot = LocalMap.At(world, Loc, block);
        string where = Cap(LocalMap.Name(Loc, grid.Tiles[block])) + " of " + Loc.Name;
        string danger = !wild ? "" : spot.Danger < 5 ? ": quiet ground" : spot.Danger < 25 ? $": danger {spot.Danger}, beasts about" : $": danger {spot.Danger}, beasts hunt here";
        string keep = KeepClear(world) ? " The beasts keep clear of you until the month turns." : "";
        return Settled ? $"{where}{danger}.{keep}" : $"{where}{danger}. {DayWords(world, player)}.{keep}";
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    // --- The mouse -----------------------------------------------------------------------------

    private Vector2 Origin()
    {
        Vector2 size = Host.Size;
        Vector2 cam = (MePos + new Vector2(0.5f, 0.5f)) * ts;
        float wpx = W * ts;
        Vector2 o = size / 2f - cam;
        o.X = wpx <= size.X ? (size.X - wpx) / 2f : Math.Clamp(o.X, size.X - wpx, 0f);
        o.Y = wpx <= size.Y ? (size.Y - wpx) / 2f : Math.Clamp(o.Y, size.Y - wpx, 0f);
        return o;
    }

    private Vector2I TileUnder(Vector2 p)
    {
        Vector2 t = (p - Origin()) / ts;
        return new Vector2I((int)MathF.Floor(t.X), (int)MathF.Floor(t.Y));
    }

    private void Input(World world, InputEvent e)
    {
        if (RoomInput(world, e))
            return;
        if (e is InputEventMouseButton { Pressed: true } wb && wb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            ts = Math.Clamp(ts * (wb.ButtonIndex == MouseButton.WheelUp ? 1.1f : 1f / 1.1f), 24f, 72f);
            Host.AcceptEvent();
            return;
        }
        if (e is not InputEventMouseButton { Pressed: true } mb || mb.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
            return;
        Host.AcceptEvent();
        if (world.Player is not { } player)
            return;
        walkingOut = false;
        Vector2I at = TileUnder(mb.Position);
        if (!In(at))
            return;
        // Clicking someone or something: go up to it, then see to it.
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

    /// <summary>
    /// Leaving: you walk to the way out at the outskirts, square by square, and each spot you cross is the game's
    /// own walk (free steps, or a long walk that takes months). Stepping out through it leaves the place.
    /// </summary>
    public void WalkOut()
    {
        if (Left)
            return;
        onArrive = null;
        var exit = exits[0];
        if (waitingFor != null)
        {
            walkingOut = true; // on your way already; go on out once this walk is done
            return;
        }
        bool routed = Route(exit);
        if (!routed)
        {
            walkingOut = false;
            Say("There is no way out from where you stand.");
            return;
        }
        walkingOut = true;
    }

    /// <summary>The shortest way to <paramref name="to"/>, if there is one.</summary>
    private bool Route(Vector2I to, bool aroundPeople = false)
    {
        path.Clear();
        if (to == me)
            return true;
        bool exit = In(to) && ground[Idx(to.X, to.Y)] == G.Edge;
        if (!Walkable(to) && !exit)
            return false;
        var prev = new Dictionary<Vector2I, Vector2I>();
        var queue = new Queue<Vector2I>();
        queue.Enqueue(me);
        prev[me] = me;
        Vector2I[] dirs = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
        while (queue.Count > 0)
        {
            Vector2I p = queue.Dequeue();
            if (p == to)
                break;
            foreach (Vector2I d in dirs)
            {
                Vector2I n = p + d;
                if (prev.ContainsKey(n) || !(Walkable(n) || n == to && exit))
                    continue;
                if (aroundPeople && n != to && OtherAt(n) is { Beast: null })
                    continue;
                prev[n] = p;
                queue.Enqueue(n);
            }
        }
        if (!prev.ContainsKey(to))
            return false;
        var steps = new List<Vector2I>();
        for (Vector2I p = to; p != me; p = prev[p])
            steps.Add(p);
        steps.Reverse();
        foreach (Vector2I s in steps)
            path.Enqueue(s);
        return true;
    }

    // --- Drawing ---------------------------------------------------------------------------------

    private void Draw(World world)
    {
        clearDrawn = KeepClear(world);
        Control c = Host;
        Vector2 size = c.Size;
        if (RoomDraw(world, c))
            return;
        c.DrawRect(new Rect2(Vector2.Zero, size), wild ? Palette.Hex(0x1c2414) : Palette.Hex(0x1e1a14));
        Vector2 o = Origin();
        int x0 = Math.Max(0, (int)MathF.Floor(-o.X / ts) - 1), y0 = Math.Max(0, (int)MathF.Floor(-o.Y / ts) - 1);
        int x1 = Math.Min(W - 1, (int)MathF.Ceiling((size.X - o.X) / ts) + 1), y1 = Math.Min(W - 1, (int)MathF.Ceiling((size.Y - o.Y) / ts) + 2);

        // The ground, and the marks of this month's fights on it.
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                Ground(c, x, y, o + new Vector2(x, y) * ts);
        DrawScars(world, c, o, x0, y0, x1, y1);

        // What stands on it, back to front; people and beasts among it.
        Character? player = world.Player;
        for (int y = y0; y <= Math.Min(W - 1, y1 + 2); y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Thing(c, x, y, o + new Vector2(x, y) * ts, false);
                LandThing(world, c, x, y, o + new Vector2(x, y) * ts);
            }
            foreach (Building b in buildings)
                if (b.R.End.Y - 1 == y)
                    House(c, b, o);
            foreach (Walker2 w in others)
                if ((int)MathF.Round(((Vector2)w.From).Lerp(w.T, w.Prog).Y) == y)
                    Other(c, w, o);
            foreach (Follower f in party)
                if ((int)MathF.Round(FollowerPos(f).Y) == y)
                    DrawFollower(c, f, o, ts);
            if ((int)MathF.Round(MePos.Y) == y && player != null)
                Me(c, player, o);
            // Tall grass hides the feet of those in it.
            for (int x = x0; x <= x1; x++)
                Thing(c, x, y, o + new Vector2(x, y) * ts, true);
        }

        // The way out.
        foreach (Vector2I exit in exits)
        {
            Vector2 p = o + ((Vector2)exit + new Vector2(0.5f, 0.5f)) * ts;
            float bob = MathF.Sin(time * 3f) * 3f;
            Vector2 d = exit.X == 0 ? new Vector2(-1, 0) : new Vector2(0, -1);
            Vector2 tip = p + d * (ts * 0.3f + bob), side = new Vector2(-d.Y, d.X) * ts * 0.22f;
            c.DrawColoredPolygon(new[] { tip, p - d * ts * 0.05f + side, p - d * ts * 0.05f - side }, new Color(Palette.Gold, 0.85f));
        }

        // The light of the hour and the weather over it all.
        DrawSky(world, c, size, o);

        // Someone or something under the mouse: their name.
        Font font = c.GetThemeFont("font");
        int fs = c.GetThemeFontSize("font_size");
        Vector2I under = TileUnder(c.GetLocalMousePosition());
        if (OtherAt(under) is { Who: { } who } ow)
        {
            Vector2 at = o + (((Vector2)ow.From).Lerp(ow.T, ow.Prog) + new Vector2(0.5f, 0f)) * ts - new Vector2(0, ts * 0.85f);
            Label(c, font, fs, at, who.FullName + "  ·  " + Realm(who), Palette.Gold);
        }
        else if (OtherAt(under) is { Beast: not null } bw)
        {
            Vector2 at = o + (((Vector2)bw.From).Lerp(bw.T, bw.Prog) + new Vector2(0.5f, 0f)) * ts - new Vector2(0, ts * 0.85f);
            if (BeastName(world, bw) is { } name)
                Label(c, font, fs, at, name, Palette.Hex(0xe0a080));
        }
        else if (!FollowerLabel(c, font, fs, under, o, ts) && abodeAt is { } ab && ab.R.HasPoint(under) && AbodeOf(world) is { } abode)
            Label(c, font, fs, o + new Vector2((ab.R.Position.X + ab.R.Size.X / 2f) * ts, ab.R.Position.Y * ts), abode.Name, Palette.Gold);

        // The "!" of a beast upon you.
        if (alert > 0f)
        {
            Vector2 p = o + (MePos + new Vector2(0.5f, 0f)) * ts - new Vector2(0, ts * 1.1f);
            c.DrawRect(new Rect2(p - new Vector2(ts * 0.22f, ts * 0.3f), new Vector2(ts * 0.44f, ts * 0.5f)), Palette.Parchment);
            c.DrawRect(new Rect2(p - new Vector2(ts * 0.22f, ts * 0.3f), new Vector2(ts * 0.44f, ts * 0.5f)), Ink, false, 2f);
            Label(c, font, fs + 6, p + new Vector2(0, ts * 0.12f), "!", Palette.Hex(0xb0302a), shadow: false);
            float flash = Math.Clamp(alert / 0.7f, 0f, 1f);
            c.DrawRect(new Rect2(Vector2.Zero, size), new Color(1f, 1f, 1f, 0.25f * flash * (MathF.Sin(time * 30f) > 0 ? 1 : 0)));
        }

        // The place's name, at the top, when there is room for it between the map's buttons (the line at the foot
        // names the place too).
        string title = Loc.Name;
        Vector2 ts2 = font.GetStringSize(title, HorizontalAlignment.Left, -1, fs + 4);
        var box = new Rect2(new Vector2((size.X - ts2.X - 24) / 2f, 10), ts2 + new Vector2(24, 14));
        // Clear of the map's buttons: the column on the left, the row on the right.
        if (box.Position.X < 160f)
            return;
        if (box.End.X > size.X - 215f)
            box.Position = new Vector2(box.Position.X, 52f);
        c.DrawRect(box, new Color(Palette.Hex(0x15110c), 0.85f));
        c.DrawRect(box, new Color(Palette.Gold, 0.7f), false, 1.5f);
        c.DrawString(font, box.Position + new Vector2(12, 7 + ts2.Y * 0.78f), title, HorizontalAlignment.Left, -1, fs + 4, Palette.Parchment);
    }

    private static string Realm(Character c) => c.Realm == Cultivation.Sim.Cultivation.MajorRealm.Mortal ? "mortal"
        : System.Text.RegularExpressions.Regex.Replace(c.Realm.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    private static void Label(Control c, Font font, int fs, Vector2 centre, string text, Color color, bool shadow = true)
    {
        Vector2 s = font.GetStringSize(text, HorizontalAlignment.Left, -1, fs);
        Vector2 p = centre - new Vector2(s.X / 2f, -s.Y * 0.3f);
        if (shadow)
        {
            c.DrawRect(new Rect2(p - new Vector2(6, s.Y * 0.85f), new Vector2(s.X + 12, s.Y + 4)), new Color(Palette.Hex(0x15110c), 0.8f));
        }
        c.DrawString(font, p, text, HorizontalAlignment.Left, -1, fs, color);
    }

    private uint Hash(int x, int y) => (uint)((x * 73856093) ^ (y * 19349663) ^ (Loc.Id * 83492791)) * 2654435761u;

    private void Ground(Control c, int x, int y, Vector2 p)
    {
        int i = Idx(x, y);
        var r = new Rect2(p, new Vector2(ts + 0.5f, ts + 0.5f));
        uint h = Hash(x, y);
        float j = ((h >> 8) & 255) / 255f;
        switch (ground[i])
        {
            case G.Grass:
                Floor(c, p, r, h, j, x, y);
                break;
            case G.Dirt:
                c.DrawRect(r, DirtTone(j));
                if ((h & 3) == 0)
                    c.DrawCircle(p + new Vector2(ts * (0.2f + 0.6f * j), ts * 0.6f), ts * 0.04f, DirtTone(j).Darkened(0.2f));
                break;
            case G.Road:
                c.DrawRect(r, DirtTone(j).Darkened(0.06f));
                c.DrawLine(p + new Vector2(0, ts * 0.3f), p + new Vector2(ts, ts * 0.3f), new Color(DirtTone(j).Darkened(0.25f), 0.5f), 1.5f);
                c.DrawLine(p + new Vector2(0, ts * 0.7f), p + new Vector2(ts, ts * 0.7f), new Color(DirtTone(j).Darkened(0.25f), 0.5f), 1.5f);
                if ((h & 7) == 0)
                    c.DrawCircle(p + new Vector2(ts * (0.2f + 0.6f * j), ts * 0.5f), ts * 0.05f, DirtTone(j).Darkened(0.3f));
                break;
            case G.Trail:
            {
                c.DrawRect(r, FloorTone(j).Lerp(DirtTone(j), 0.5f));
                if ((h & 3) != 0)
                    c.DrawCircle(p + new Vector2(ts * (0.25f + 0.5f * j), ts * (0.3f + 0.4f * (((h >> 4) & 7) / 7f))), ts * 0.05f, FloorTone(j).Darkened(0.12f));
                break;
            }
            case G.Sand:
                c.DrawRect(r, Palette.Hex(0xd8c48e).Lerp(Palette.Hex(0xe2ce98), j));
                for (int k = 0; k < 3; k++)
                    if (((h >> (k * 3)) & 3) == 0)
                        c.DrawCircle(p + new Vector2(ts * (0.2f + 0.3f * k), ts * (0.3f + 0.15f * k)), ts * 0.035f, Palette.Hex(0xb89c66));
                break;
            case G.Mud:
                c.DrawRect(r, Palette.Hex(0x6a5a3a).Lerp(Palette.Hex(0x745f40), j));
                if ((h & 3) == 0)
                    c.DrawLine(p + new Vector2(ts * 0.25f, ts * 0.6f), p + new Vector2(ts * 0.6f, ts * 0.6f), new Color(Palette.Hex(0x9ab0a0), 0.5f), 1.5f);
                break;
            case G.Bridge:
            {
                WaterTile(c, x, y, p, r, h, j);
                bool across = BridgeRunsAcross(x, y);
                Color plank = Palette.Hex(0x8a6038), dark = Palette.Hex(0x5a3a22);
                c.DrawRect(r, plank);
                for (int k = 1; k < 4; k++)
                {
                    float f = ts * k / 4f;
                    if (across)
                        c.DrawLine(p + new Vector2(f, 0), p + new Vector2(f, ts), dark, 1.2f);
                    else
                        c.DrawLine(p + new Vector2(0, f), p + new Vector2(ts, f), dark, 1.2f);
                }
                // the rails along its sides
                if (across)
                {
                    c.DrawLine(p + new Vector2(0, ts * 0.06f), p + new Vector2(ts, ts * 0.06f), Ink, 2.5f);
                    c.DrawLine(p + new Vector2(0, ts * 0.94f), p + new Vector2(ts, ts * 0.94f), Ink, 2.5f);
                }
                else
                {
                    c.DrawLine(p + new Vector2(ts * 0.06f, 0), p + new Vector2(ts * 0.06f, ts), Ink, 2.5f);
                    c.DrawLine(p + new Vector2(ts * 0.94f, 0), p + new Vector2(ts * 0.94f, ts), Ink, 2.5f);
                }
                break;
            }
            case G.Stairs:
            {
                Color stone = Palette.Hex(0xb4ac98).Lerp(Palette.Hex(0xbcb4a0), j);
                c.DrawRect(r, stone);
                for (int k = 0; k < 3; k++)
                {
                    float sy = ts * (0.3f + k * 0.33f);
                    c.DrawRect(new Rect2(p + new Vector2(0, sy - ts * 0.07f), new Vector2(ts, ts * 0.07f)), stone.Darkened(0.25f));
                    c.DrawLine(p + new Vector2(0, sy), p + new Vector2(ts, sy), new Color(Palette.Hex(0x4e463a), 0.6f), 1f);
                }
                if (!In(new Vector2I(x - 1, y)) || ground[Idx(x - 1, y)] != G.Stairs)
                    c.DrawLine(p, p + new Vector2(0, ts), new Color(Ink, 0.6f), 1.5f);
                if (!In(new Vector2I(x + 1, y)) || ground[Idx(x + 1, y)] != G.Stairs)
                    c.DrawLine(p + new Vector2(ts, 0), p + new Vector2(ts, ts), new Color(Ink, 0.6f), 1.5f);
                break;
            }
            case G.Paving:
                c.DrawRect(r, Palette.Hex(0xa49c88).Lerp(Palette.Hex(0xaea692), j));
                c.DrawRect(new Rect2(p, new Vector2(ts, ts)), new Color(Palette.Hex(0x6e6656), 0.5f), false, 1f);
                c.DrawLine(p + new Vector2(ts * 0.5f, 0), p + new Vector2(ts * 0.5f, ts * 0.5f), new Color(Palette.Hex(0x6e6656), 0.35f), 1f);
                c.DrawLine(p + new Vector2(0, ts * 0.5f), p + new Vector2(ts, ts * 0.5f), new Color(Palette.Hex(0x6e6656), 0.35f), 1f);
                break;
            case G.Water:
                WaterTile(c, x, y, p, r, h, j);
                break;
            case G.Edge:
                c.DrawRect(r, wild ? DirtTone(0.5f) : Palette.Hex(0xa49c88));
                break;
            case G.Frame:
                if (wild && WetBeside(x, y))
                    WaterTile(c, x, y, p, r, h, j); // the water runs on out of the place
                else
                    c.DrawRect(r, wild ? FloorTone(j).Darkened(0.4f) : Palette.Hex(0x6a5a44));
                break;
        }
    }

    private void Thing(Control c, int x, int y, Vector2 p, bool over)
    {
        int i = Idx(x, y);
        uint h = Hash(x, y);
        float j = ((h >> 12) & 255) / 255f;
        Vector2 mid = p + new Vector2(ts / 2f, ts / 2f), foot = p + new Vector2(ts / 2f, ts * 0.92f);
        // The frame: a wall around a town, trees around the wild.
        if (ground[i] == G.Frame)
        {
            if (wild)
            {
                // A tree's crown is wider than its square: drawn after those in its row, so they pass behind it.
                bool boulder = land is Land.Dunes or Land.Ash && (h & 1) == 0;
                if (WetBeside(x, y) || over == boulder)
                    return;
                if (boulder)
                    RockAt(c, foot, land == Land.Dunes ? Palette.Hex(0xb89a62) : Palette.Hex(0x6a6460));
                else
                    TreeAt(c, foot, j, x, y);
            }
            else if (over)
                return;
            else if (Loc.Type == LocationType.MortalTown)
            {
                // a palisade of sharpened stakes
                for (int k = 0; k < 3; k++)
                {
                    float sx = ts * (0.17f + 0.33f * k);
                    var stake = new[] { p + new Vector2(sx - ts * 0.13f, ts), p + new Vector2(sx - ts * 0.13f, -ts * 0.3f), p + new Vector2(sx, -ts * 0.5f), p + new Vector2(sx + ts * 0.13f, -ts * 0.3f), p + new Vector2(sx + ts * 0.13f, ts) };
                    c.DrawColoredPolygon(stake, Palette.Hex(0x7a5a38).Lerp(Palette.Hex(0x6a4a2c), ((h >> k) & 1)));
                    c.DrawPolyline(stake, Ink, 1.2f);
                }
                c.DrawLine(p + new Vector2(0, ts * 0.1f), p + new Vector2(ts, ts * 0.1f), Palette.Hex(0x4a3222), 2f);
            }
            else
            {
                c.DrawRect(new Rect2(p + new Vector2(0, -ts * 0.4f), new Vector2(ts, ts * 1.3f)), Palette.Hex(0x8a7a62));
                c.DrawRect(new Rect2(p + new Vector2(0, -ts * 0.55f), new Vector2(ts, ts * 0.2f)), Palette.Hex(0x3e4a5a));
                if ((x + y) % 2 == 0)
                    c.DrawRect(new Rect2(p + new Vector2(ts * 0.25f, -ts * 0.75f), new Vector2(ts * 0.5f, ts * 0.22f)), Palette.Hex(0x8a7a62)); // crenel
                c.DrawRect(new Rect2(p + new Vector2(0, -ts * 0.55f), new Vector2(ts, ts * 1.45f)), Ink, false, 1.5f);
            }
            return;
        }
        O o = obj[i];
        if (over)
        {
            if (o == O.Reeds)
                Reeds(c, p, x, y);
            else if (o == O.Arch)
                Arch(c, p, x, y);
            else if (o == O.Tree)
                TreeAt(c, foot, j, x, y); // crowns overhang their square: over whoever stands beside them
            else if (o == O.Bamboo)
                Bamboo(c, p, h);
            if (o == O.TallGrass)
            {
                Color g = (wild ? Palette.Hex(0x3f6a2a) : Palette.Hex(0x5a7a3a)).Lerp(land switch
                {
                    Land.Dunes => Palette.Hex(0xa89a50),
                    Land.Snow => Palette.Hex(0x9aa890),
                    Land.Ash => Palette.Hex(0x6a6650),
                    Land.Marsh => Palette.Hex(0x5a6a2a),
                    _ => Palette.Hex(0x3f6a2a),
                }, wild ? 0.7f : 0.3f);
                for (int k = 0; k < 4; k++)
                {
                    float sway = MathF.Sin(time * 1.8f + x * 0.7f + k) * ts * 0.04f;
                    Vector2 b = p + new Vector2(ts * (0.12f + 0.25f * k), ts * 0.98f);
                    var blade = new[] { b + new Vector2(-ts * 0.1f, 0), b + new Vector2(sway, -ts * 0.5f), b + new Vector2(ts * 0.1f, 0) };
                    c.DrawColoredPolygon(blade, k % 2 == 0 ? g : g.Lightened(0.12f));
                }
                for (int k = 0; k < 3; k++)
                {
                    float sway = MathF.Sin(time * 1.8f + y + k) * ts * 0.04f;
                    Vector2 b = p + new Vector2(ts * (0.25f + 0.25f * k), ts * 0.7f);
                    c.DrawColoredPolygon(new[] { b + new Vector2(-ts * 0.09f, 0), b + new Vector2(sway, -ts * 0.42f), b + new Vector2(ts * 0.09f, 0) }, g.Darkened(0.12f));
                }
            }
            return;
        }
        switch (o)
        {
            case O.Flower:
                for (int k = 0; k < 3; k++)
                    c.DrawCircle(p + new Vector2(ts * (0.25f + 0.25f * k), ts * (0.35f + 0.2f * ((h >> k) & 1))), ts * 0.06f, k == 1 ? Palette.Hex(0xe8c040) : Palette.Hex(0xd88aa0));
                break;
            case O.Crop:
                for (int k = 0; k < 4; k++)
                {
                    Vector2 b = p + new Vector2(ts * (0.12f + 0.25f * k), ts * 0.8f);
                    c.DrawLine(b, b + new Vector2(0, -ts * 0.4f), Palette.Hex(0x8f9a4c), 2f);
                    c.DrawCircle(b + new Vector2(0, -ts * 0.42f), ts * 0.07f, Palette.Hex(0xc8b050));
                }
                break;
            case O.Tree:
            case O.Bamboo:
                break; // drawn in the pass over those beside them
            case O.Bush:
                c.DrawCircle(mid + new Vector2(0, ts * 0.15f), ts * 0.42f, Ink);
                c.DrawCircle(mid + new Vector2(0, ts * 0.15f), ts * 0.38f, Palette.Hex(0x3e5f2e));
                c.DrawCircle(mid + new Vector2(-ts * 0.1f, ts * 0.05f), ts * 0.18f, Palette.Hex(0x547a3c));
                break;
            case O.Rock:
                RockAt(c, foot, land switch
                {
                    Land.Dunes => Palette.Hex(0xa08a64),
                    Land.Ash => Palette.Hex(0x5e5854),
                    Land.Snow => Palette.Hex(0x8a8c90),
                    Land.Caverns => Palette.Hex(0x6a7a76),
                    _ => Palette.Hex(0x8a8478),
                }, (h & 1) == 0 ? 1f : 0.8f);
                break;
            case O.Cliff:
            case O.Cave:
            {
                // A face of rock, one with its neighbours: a lip only along its top, an edge only where it ends.
                bool up = CliffAt(x, y - 1), down = CliffAt(x, y + 1), left = CliffAt(x - 1, y), right = CliffAt(x + 1, y);
                Color face = CliffTone().Lerp(CliffTone().Darkened(0.12f), j * 0.6f), lip = CliffTone().Lightened(0.18f);
                float top = up ? 0f : -ts * 0.3f;
                c.DrawRect(new Rect2(p + new Vector2(0, top), new Vector2(ts + 0.5f, ts - top + 0.5f)), face);
                if (!up)
                    c.DrawRect(new Rect2(p + new Vector2(0, top), new Vector2(ts + 0.5f, ts * 0.35f)), lip);
                // cracks down the face
                c.DrawLine(p + new Vector2(ts * (0.25f + 0.5f * j), top + ts * 0.4f), p + new Vector2(ts * (0.3f + 0.4f * j), ts * 0.85f), new Color(Ink, 0.35f), 1.2f);
                if (!down)
                    c.DrawLine(p + new Vector2(0, ts), p + new Vector2(ts, ts), Ink, 2f);
                if (!left)
                    c.DrawLine(p + new Vector2(0, top), p + new Vector2(0, ts), Ink, 1.5f);
                if (!right)
                    c.DrawLine(p + new Vector2(ts, top), p + new Vector2(ts, ts), Ink, 1.5f);
                if (!up)
                    c.DrawLine(p + new Vector2(0, top), p + new Vector2(ts, top), Ink, 1.5f);
                if (o == O.Cave)
                {
                    var mouth = new List<Vector2>();
                    for (int k = 0; k <= 10; k++)
                    {
                        float a = MathF.PI * k / 10f;
                        mouth.Add(foot + new Vector2(-MathF.Cos(a) * ts * 0.32f, -MathF.Sin(a) * ts * 0.55f));
                    }
                    c.DrawColoredPolygon(mouth.ToArray(), Palette.Hex(0x120d0a));
                    if ((time + x) % 4f < 1f)
                    {
                        c.DrawCircle(foot + new Vector2(-ts * 0.08f, -ts * 0.3f), ts * 0.035f, Palette.Hex(0xe8c040));
                        c.DrawCircle(foot + new Vector2(ts * 0.08f, -ts * 0.3f), ts * 0.035f, Palette.Hex(0xe8c040));
                    }
                }
                break;
            }
            case O.Stone:
            {
                float pulse = 0.5f + 0.5f * MathF.Sin(time * 1.6f);
                c.DrawCircle(foot, ts * (0.7f + 0.1f * pulse), new Color(Palette.Hex(0x8a5fc0), 0.22f));
                var stone = new[] { foot + new Vector2(-ts * 0.25f, 0), foot + new Vector2(-ts * 0.2f, -ts * 1.1f), foot + new Vector2(0, -ts * 1.3f), foot + new Vector2(ts * 0.22f, -ts * 1.05f), foot + new Vector2(ts * 0.25f, 0) };
                c.DrawColoredPolygon(stone, Palette.Hex(0x5f5868));
                c.DrawPolyline(stone.Append(stone[0]).ToArray(), Ink, 1.5f, true);
                c.DrawLine(foot + new Vector2(0, -ts * 0.95f), foot + new Vector2(0, -ts * 0.2f), new Color(Palette.Hex(0xc8a8ff), 0.5f + 0.4f * pulse), 2f);
                break;
            }
            case O.Stall:
            {
                Color[] cloth = { Palette.Hex(0xa8322c), Palette.Hex(0x2f6a8a), Palette.Hex(0xc8962c) };
                Color aw = cloth[(x + y) % 3];
                c.DrawRect(new Rect2(p + new Vector2(ts * 0.06f, ts * 0.45f), new Vector2(ts * 0.88f, ts * 0.45f)), Palette.Hex(0x6a4a30));
                c.DrawRect(new Rect2(p + new Vector2(ts * 0.06f, ts * 0.45f), new Vector2(ts * 0.88f, ts * 0.45f)), Ink, false, 1.2f);
                for (int k = 0; k < 3; k++)
                    c.DrawCircle(p + new Vector2(ts * (0.25f + 0.25f * k), ts * 0.5f), ts * 0.07f, k == 1 ? Palette.Hex(0xe8c040) : Palette.Hex(0x9ac060));
                var top = new[] { p + new Vector2(0, ts * 0.3f), p + new Vector2(ts * 0.12f, -ts * 0.1f), p + new Vector2(ts * 0.88f, -ts * 0.1f), p + new Vector2(ts, ts * 0.3f) };
                c.DrawColoredPolygon(top, aw);
                c.DrawPolyline(top.Append(top[0]).ToArray(), Ink, 1.2f, true);
                break;
            }
            case O.Lantern:
            {
                c.DrawLine(foot, foot + new Vector2(0, -ts * 0.9f), Palette.Hex(0x3a2418), 3f);
                float f = 0.75f + 0.25f * MathF.Sin(time * 5f + x);
                c.DrawCircle(foot + new Vector2(0, -ts * 0.95f), ts * 0.35f, new Color(Palette.Hex(0xffb040), 0.15f * f));
                c.DrawRect(new Rect2(foot + new Vector2(-ts * 0.12f, -ts * 1.1f), new Vector2(ts * 0.24f, ts * 0.28f)), Palette.Hex(0xc8402a).Lightened(0.2f * f));
                break;
            }
            case O.Log:
            {
                var body = new Rect2(p + new Vector2(ts * 0.05f, ts * 0.55f), new Vector2(ts * 0.85f, ts * 0.3f));
                c.DrawRect(body, Palette.Hex(0x6a4a30));
                c.DrawLine(body.Position + new Vector2(0, ts * 0.1f), body.Position + new Vector2(body.Size.X, ts * 0.1f), Palette.Hex(0x4a3222), 1.2f);
                c.DrawRect(body, Ink, false, 1.2f);
                c.DrawCircle(body.Position + new Vector2(body.Size.X, body.Size.Y / 2f), ts * 0.15f, Palette.Hex(0xb08a5a));
                c.DrawArc(body.Position + new Vector2(body.Size.X, body.Size.Y / 2f), ts * 0.15f, 0, MathF.Tau, 12, Ink, 1.2f);
                c.DrawCircle(body.Position + new Vector2(ts * 0.3f, -ts * 0.02f), ts * 0.06f, Palette.Hex(0x5a7a3a)); // moss
                break;
            }
            case O.Ruin:
            {
                bool broken = Loc.Type == LocationType.Ruins;
                Color st = Palette.Hex(0xa8a294).Lerp(Palette.Hex(0x948e80), j);
                float tall = broken ? ts * (0.6f + 0.5f * j) : ts * 1.0f;
                var col = new[] { foot + new Vector2(-ts * 0.2f, 0), foot + new Vector2(-ts * 0.2f, -tall), broken ? foot + new Vector2(-ts * 0.05f, -tall - ts * 0.15f) : foot + new Vector2(0, -tall), foot + new Vector2(ts * 0.08f, -tall + ts * 0.08f), foot + new Vector2(ts * 0.2f, -tall - (broken ? ts * 0.1f : 0)), foot + new Vector2(ts * 0.2f, 0) };
                c.DrawColoredPolygon(col, st);
                c.DrawPolyline(col.Append(col[0]).ToArray(), Ink, 1.3f, true);
                if (!broken)
                    c.DrawRect(new Rect2(foot + new Vector2(-ts * 0.28f, -tall - ts * 0.12f), new Vector2(ts * 0.56f, ts * 0.14f)), st.Darkened(0.15f));
                else
                    c.DrawCircle(foot + new Vector2(ts * 0.3f, -ts * 0.05f), ts * 0.1f, st.Darkened(0.1f)); // rubble
                break;
            }
            case O.Crystal:
            {
                float glow = 0.6f + 0.4f * MathF.Sin(time * 2f + x + y);
                c.DrawCircle(foot + new Vector2(0, -ts * 0.3f), ts * 0.5f, new Color(Palette.Hex(0x60e0c0), 0.12f * glow));
                for (int k = -1; k <= 1; k++)
                {
                    float hgt = ts * (k == 0 ? 0.85f : 0.5f), w2 = ts * 0.12f;
                    Vector2 b = foot + new Vector2(k * ts * 0.18f, 0);
                    var shard = new[] { b + new Vector2(-w2, 0), b + new Vector2(-w2 * 0.7f + k * ts * 0.06f, -hgt), b + new Vector2(k * ts * 0.08f, -hgt - ts * 0.12f), b + new Vector2(w2 * 0.7f + k * ts * 0.06f, -hgt), b + new Vector2(w2, 0) };
                    c.DrawColoredPolygon(shard, Palette.Hex(0x3aa890).Lerp(Palette.Hex(0x8af0d8), 0.3f * glow));
                    c.DrawPolyline(shard.Append(shard[0]).ToArray(), Ink, 1.2f, true);
                }
                break;
            }
            case O.Rampart:
            {
                bool up = In(new Vector2I(x, y - 1)) && obj[Idx(x, y - 1)] == O.Rampart;
                bool left = In(new Vector2I(x - 1, y)) && obj[Idx(x - 1, y)] is O.Rampart or O.Arch, right = In(new Vector2I(x + 1, y)) && obj[Idx(x + 1, y)] is O.Rampart or O.Arch;
                float top = up ? 0f : -ts * 0.45f;
                c.DrawRect(new Rect2(p + new Vector2(0, top), new Vector2(ts + 0.5f, ts - top)), Palette.Hex(0xe4dccb).Lerp(Palette.Hex(0xd8cfbc), j * 0.5f));
                if (!up)
                {
                    c.DrawRect(new Rect2(p + new Vector2(-ts * 0.04f, top - ts * 0.12f), new Vector2(ts * 1.08f, ts * 0.22f)), Palette.Hex(0x3a3a40));
                    c.DrawLine(p + new Vector2(-ts * 0.04f, top - ts * 0.12f), p + new Vector2(ts * 1.04f, top - ts * 0.12f), Ink, 1.5f);
                }
                c.DrawLine(p + new Vector2(0, ts), p + new Vector2(ts, ts), Ink, 1.5f);
                if (!left)
                    c.DrawLine(p + new Vector2(0, top), p + new Vector2(0, ts), Ink, 1.5f);
                if (!right)
                    c.DrawLine(p + new Vector2(ts, top), p + new Vector2(ts, ts), Ink, 1.5f);
                break;
            }
            case O.Well:
            {
                Vector2 m = mid + new Vector2(0, ts * 0.12f);
                c.DrawCircle(m, ts * 0.4f, Ink);
                c.DrawCircle(m, ts * 0.36f, Palette.Hex(0x8a8478));
                c.DrawCircle(m, ts * 0.22f, Palette.Hex(0x1e3040));
                c.DrawLine(m + new Vector2(-ts * 0.32f, 0), m + new Vector2(-ts * 0.32f, -ts * 0.75f), Palette.Hex(0x4a3222), 2.5f);
                c.DrawLine(m + new Vector2(ts * 0.32f, 0), m + new Vector2(ts * 0.32f, -ts * 0.75f), Palette.Hex(0x4a3222), 2.5f);
                Roof(c, m + new Vector2(0, -ts * 0.7f), ts * 0.95f, ts * 0.25f, Palette.Hex(0x6a4a30));
                break;
            }
            case O.Crate:
            {
                var a = new Rect2(p + new Vector2(ts * 0.08f, ts * 0.4f), new Vector2(ts * 0.45f, ts * 0.5f));
                c.DrawRect(a, Palette.Hex(0x9a6a3a));
                c.DrawLine(a.Position, a.End, Palette.Hex(0x6a4a2a), 1.2f);
                c.DrawRect(a, Ink, false, 1.2f);
                Vector2 bc = p + new Vector2(ts * 0.72f, ts * 0.62f);
                c.DrawRect(new Rect2(bc - new Vector2(ts * 0.17f, ts * 0.27f), new Vector2(ts * 0.34f, ts * 0.52f)), Palette.Hex(0x7a5232));
                c.DrawRect(new Rect2(bc - new Vector2(ts * 0.17f, ts * 0.27f), new Vector2(ts * 0.34f, ts * 0.52f)), Ink, false, 1.2f);
                c.DrawLine(bc + new Vector2(-ts * 0.17f, -ts * 0.1f), bc + new Vector2(ts * 0.17f, -ts * 0.1f), Palette.Hex(0x3a3a3a), 1.5f);
                c.DrawLine(bc + new Vector2(-ts * 0.17f, ts * 0.12f), bc + new Vector2(ts * 0.17f, ts * 0.12f), Palette.Hex(0x3a3a3a), 1.5f);
                break;
            }
            case O.Paling:
            {
                Color wood = Palette.Hex(0x7a5a38);
                c.DrawLine(foot, foot + new Vector2(0, -ts * 0.6f), Ink, 4f);
                c.DrawLine(foot, foot + new Vector2(0, -ts * 0.6f), wood, 2.5f);
                foreach (Vector2I d in new Vector2I[] { new(1, 0), new(-1, 0) })
                    if (In(new Vector2I(x + d.X, y)) && obj[Idx(x + d.X, y)] == O.Paling)
                        for (int k = 0; k < 2; k++)
                            c.DrawLine(foot + new Vector2(0, -ts * (0.2f + 0.25f * k)), foot + new Vector2(d.X * ts * 0.5f, -ts * (0.2f + 0.25f * k)), wood, 2f);
                if (In(new Vector2I(x, y - 1)) && obj[Idx(x, y - 1)] == O.Paling)
                    c.DrawLine(foot + new Vector2(0, -ts * 0.4f), foot + new Vector2(0, -ts * 1.3f), wood, 2f);
                break;
            }
        }
    }

    // --- Drawing the land's own kinds ---------------------------------------------------------------

    private Color FloorTone(float j) => land switch
    {
        Land.Jungle => Palette.Hex(0x4a6e2e).Lerp(Palette.Hex(0x557a36), j * 0.6f),
        Land.Marsh => Palette.Hex(0x5e6c3a).Lerp(Palette.Hex(0x687644), j * 0.6f),
        Land.Lakes => Palette.Hex(0x628040).Lerp(Palette.Hex(0x6d8a48), j * 0.6f),
        Land.Coast => Palette.Hex(0x6e8648).Lerp(Palette.Hex(0x7a9050), j * 0.6f),
        Land.Dunes => Palette.Hex(0xc8a868).Lerp(Palette.Hex(0xd4b676), j * 0.6f),
        Land.Peaks => Palette.Hex(0x6c7654).Lerp(Palette.Hex(0x77805e), j * 0.6f),
        Land.Snow => Palette.Hex(0xdfe4e8).Lerp(Palette.Hex(0xeef1f3), j * 0.6f),
        Land.Ash => Palette.Hex(0x5c5752).Lerp(Palette.Hex(0x67615b), j * 0.6f),
        Land.Caverns => Palette.Hex(0x4c5c58).Lerp(Palette.Hex(0x566862), j * 0.6f),
        Land.Mist => Palette.Hex(0x6c8a64).Lerp(Palette.Hex(0x779470), j * 0.6f),
        Land.Isles => Palette.Hex(0x6a8a4c).Lerp(Palette.Hex(0x76964f), j * 0.6f),
        _ => Palette.Hex(0x5f7d3c).Lerp(Palette.Hex(0x6a8744), j * 0.6f),
    };

    private Color DirtTone(float j) => land switch
    {
        Land.Snow => Palette.Hex(0xc4c2b8).Lerp(Palette.Hex(0xcecbc0), j),
        Land.Dunes => Palette.Hex(0xb0915e).Lerp(Palette.Hex(0xba9b66), j),
        Land.Ash => Palette.Hex(0x7a6e60).Lerp(Palette.Hex(0x82766a), j),
        Land.Caverns => Palette.Hex(0x7e7666).Lerp(Palette.Hex(0x887f6e), j),
        _ => wild ? Palette.Hex(0x9c8458).Lerp(Palette.Hex(0xa68e60), j) : Palette.Hex(0x8e7a58).Lerp(Palette.Hex(0x968260), j),
    };

    private Color CliffTone() => land switch
    {
        Land.Snow or Land.Peaks => Palette.Hex(0x6a6660),
        Land.Dunes => Palette.Hex(0x9a7448),
        Land.Ash => Palette.Hex(0x4a4440),
        Land.Caverns => Palette.Hex(0x4e5e5a),
        _ => Palette.Hex(0x6d5a44),
    };

    private bool CliffAt(int x, int y) => In(new Vector2I(x, y)) && obj[Idx(x, y)] is O.Cliff or O.Cave;

    /// <summary>The open ground of the land: grass, sand, snow, ash or stone, as the place's land is.</summary>
    private void Floor(Control c, Vector2 p, Rect2 r, uint h, float j, int x, int y)
    {
        Color f = FloorTone(j);
        c.DrawRect(r, f);
        switch (land)
        {
            case Land.Dunes:
                if ((h & 3) == 0)
                    c.DrawArc(p + new Vector2(ts * 0.5f, ts * 0.9f), ts * 0.42f, -MathF.PI * 0.85f, -MathF.PI * 0.15f, 8, f.Darkened(0.12f), 1.5f);
                break;
            case Land.Snow:
                if ((h & 7) == 0)
                    c.DrawCircle(p + new Vector2(ts * (0.2f + 0.6f * j), ts * 0.5f), ts * 0.04f, Palette.Hex(0xb8c8d8));
                if ((h & 15) == 3)
                    c.DrawLine(p + new Vector2(ts * 0.3f, ts * 0.65f), p + new Vector2(ts * 0.7f, ts * 0.6f), Palette.Hex(0xc8d4dc), 2f);
                break;
            case Land.Ash:
                if ((h & 7) == 0)
                    c.DrawCircle(p + new Vector2(ts * (0.2f + 0.6f * j), ts * 0.55f), ts * 0.035f, new Color(Palette.Hex(0xd86a3a), 0.5f + 0.3f * MathF.Sin(time * 2f + x)));
                else if ((h & 7) == 1)
                    c.DrawCircle(p + new Vector2(ts * 0.6f, ts * 0.4f), ts * 0.05f, f.Darkened(0.25f));
                break;
            case Land.Caverns:
                if ((h & 7) == 0)
                    c.DrawLine(p + new Vector2(ts * 0.2f, ts * 0.3f), p + new Vector2(ts * 0.5f, ts * 0.55f), f.Darkened(0.2f), 1.2f);
                break;
            default:
                if ((h & 7) == 0)
                {
                    Color blade = f.Darkened(0.18f);
                    for (int k = 0; k < 3; k++)
                    {
                        Vector2 q = p + new Vector2(ts * (0.2f + 0.3f * k), ts * (0.4f + 0.2f * ((h >> (k + 3)) & 1)));
                        c.DrawLine(q, q + new Vector2(-ts * 0.05f, -ts * 0.12f), blade, 1.5f);
                        c.DrawLine(q, q + new Vector2(ts * 0.05f, -ts * 0.12f), blade, 1.5f);
                    }
                }
                break;
        }
    }

    private bool WetAt(int x, int y) => In(new Vector2I(x, y)) && ground[Idx(x, y)] is G.Water or G.Bridge;

    /// <summary>A square of the frame beside water inside: the water carries on beyond the place.</summary>
    private bool WetBeside(int x, int y) =>
        x == 0 && WetAt(1, y) || y == 0 && WetAt(x, 1) || x == W - 1 && WetAt(W - 2, y) || y == W - 1 && WetAt(x, W - 2);

    private bool BridgeRunsAcross(int x, int y)
    {
        bool Dry(int ax, int ay) => In(new Vector2I(ax, ay)) && ground[Idx(ax, ay)] is not (G.Water or G.Frame);
        bool Span(int ax, int ay) => In(new Vector2I(ax, ay)) && ground[Idx(ax, ay)] == G.Bridge;
        int across = (Dry(x - 1, y) || Span(x - 1, y) ? 1 : 0) + (Dry(x + 1, y) || Span(x + 1, y) ? 1 : 0);
        int along = (Dry(x, y - 1) || Span(x, y - 1) ? 1 : 0) + (Dry(x, y + 1) || Span(x, y + 1) ? 1 : 0);
        return across >= along;
    }

    private void WaterTile(Control c, int x, int y, Vector2 p, Rect2 r, uint h, float j)
    {
        Color deep = land switch
        {
            Land.Snow => Palette.Hex(0x9cbcd0),
            Land.Ash => Palette.Hex(0x3a3640),
            Land.Marsh => Palette.Hex(0x4a6e5e),
            Land.Jungle or Land.Mist => Palette.Hex(0x3a7a78),
            _ => Palette.Hex(0x3f7f9a),
        };
        bool open = WetAt(x - 1, y) && WetAt(x + 1, y) && WetAt(x, y - 1) && WetAt(x, y + 1) || ground[Idx(x, y)] == G.Frame;
        c.DrawRect(r, open ? deep.Darkened(0.1f) : deep);
        Color glint = land == Land.Snow ? Palette.Hex(0xf0f8ff) : land == Land.Ash ? Palette.Hex(0xc8603a) : Palette.Hex(0xbfe6ff);
        if (land == Land.Snow)
        {
            // ice: still, with cracks
            if ((h & 3) == 0)
                c.DrawLine(p + new Vector2(ts * 0.2f, ts * 0.3f), p + new Vector2(ts * 0.7f, ts * 0.6f), new Color(glint, 0.7f), 1.2f);
        }
        else
        {
            float w = MathF.Sin(time * 2f + x * 0.9f + y * 0.6f);
            c.DrawLine(p + new Vector2(ts * 0.2f, ts * (0.4f + 0.05f * w)), p + new Vector2(ts * 0.55f, ts * (0.4f + 0.05f * w)), new Color(glint, 0.6f), 1.5f);
            c.DrawLine(p + new Vector2(ts * 0.45f, ts * (0.72f - 0.05f * w)), p + new Vector2(ts * 0.8f, ts * (0.72f - 0.05f * w)), new Color(glint, 0.45f), 1.5f);
            // qi rising off a spring
            if ((h & 3) == 0 && land != Land.Ash)
            {
                float q = (time * 0.4f + j) % 1f;
                c.DrawCircle(p + new Vector2(ts * 0.5f, ts * (0.5f - q * 0.9f)), ts * 0.05f, new Color(Palette.Hex(0xd8f2ff), 0.7f * (1 - q)));
            }
        }
        // The shore: a pale edge wherever the water meets the land.
        if (ground[Idx(x, y)] != G.Water)
            return;
        Color shore = new(land == Land.Snow ? Palette.Hex(0xffffff) : Palette.Hex(0xd8eef0), 0.55f);
        if (In(new Vector2I(x, y - 1)) && !WetAt(x, y - 1) && ground[Idx(x, y - 1)] != G.Frame)
            c.DrawLine(p + new Vector2(0, 1), p + new Vector2(ts, 1), shore, 2f);
        if (In(new Vector2I(x, y + 1)) && !WetAt(x, y + 1) && ground[Idx(x, y + 1)] != G.Frame)
            c.DrawLine(p + new Vector2(0, ts - 1), p + new Vector2(ts, ts - 1), shore, 2f);
        if (In(new Vector2I(x - 1, y)) && !WetAt(x - 1, y) && ground[Idx(x - 1, y)] != G.Frame)
            c.DrawLine(p + new Vector2(1, 0), p + new Vector2(1, ts), shore, 2f);
        if (In(new Vector2I(x + 1, y)) && !WetAt(x + 1, y) && ground[Idx(x + 1, y)] != G.Frame)
            c.DrawLine(p + new Vector2(ts - 1, 0), p + new Vector2(ts - 1, ts), shore, 2f);
    }

    private void RockAt(Control c, Vector2 foot, Color tone, float size = 1f)
    {
        float s = ts * size;
        var pts = new[] { foot + new Vector2(-s * 0.42f, 0), foot + new Vector2(-s * 0.32f, -s * 0.5f), foot + new Vector2(s * 0.05f, -s * 0.68f), foot + new Vector2(s * 0.4f, -s * 0.4f), foot + new Vector2(s * 0.44f, 0) };
        c.DrawColoredPolygon(pts, tone);
        c.DrawColoredPolygon(new[] { pts[1], pts[2], foot + new Vector2(0, -s * 0.25f) }, tone.Lightened(0.2f));
        c.DrawPolyline(pts.Append(pts[0]).ToArray(), Ink, 1.5f, true);
    }

    /// <summary>A tree of the land: broadleaf, pine on the heights and in the snow, acacia in the dunes, bare in the ash, willow by the marsh; blossom in gardens.</summary>
    private void TreeAt(Control c, Vector2 foot, float j, int x, int y)
    {
        uint h = Hash(x + 311, y + 97);
        bool garden = !wild || Loc.Type is LocationType.SectGate or LocationType.ClanEstate;
        switch (land)
        {
            case Land.Snow:
            case Land.Peaks when (h & 1) == 0:
                Pine(c, foot, j, land == Land.Snow);
                return;
            case Land.Dunes:
            {
                c.DrawLine(foot, foot + new Vector2(ts * 0.05f, -ts * 0.7f), Palette.Hex(0x5a3e26), 3f);
                c.DrawLine(foot + new Vector2(ts * 0.03f, -ts * 0.5f), foot + new Vector2(-ts * 0.25f, -ts * 0.75f), Palette.Hex(0x5a3e26), 2f);
                c.DrawCircle(foot + new Vector2(ts * 0.1f, -ts * 0.02f), ts * 0.3f, new Color(0, 0, 0, 0.2f));
                var crown = new List<Vector2>();
                for (int k = 0; k < 14; k++)
                {
                    float a = MathF.Tau * k / 14f;
                    crown.Add(foot + new Vector2(MathF.Cos(a) * ts * 0.62f, -ts * 0.85f + MathF.Sin(a) * ts * 0.2f));
                }
                c.DrawColoredPolygon(crown.ToArray(), Palette.Hex(0x6a7a3a).Lerp(Palette.Hex(0x7a8a44), j));
                c.DrawPolyline(crown.Append(crown[0]).ToArray(), Ink, 1.5f, true);
                return;
            }
            case Land.Ash:
            {
                Color bark = Palette.Hex(0x2e2824);
                c.DrawLine(foot, foot + new Vector2(0, -ts * 0.95f), bark, 3.5f);
                c.DrawLine(foot + new Vector2(0, -ts * 0.55f), foot + new Vector2(-ts * 0.3f, -ts * 0.85f), bark, 2f);
                c.DrawLine(foot + new Vector2(0, -ts * 0.7f), foot + new Vector2(ts * 0.28f, -ts * 1.0f), bark, 2f);
                c.DrawLine(foot + new Vector2(-ts * 0.18f, -ts * 0.73f), foot + new Vector2(-ts * 0.22f, -ts * 1.0f), bark, 1.5f);
                return;
            }
        }
        // broadleaf
        c.DrawRect(new Rect2(foot + new Vector2(-ts * 0.08f, -ts * 0.45f), new Vector2(ts * 0.16f, ts * 0.45f)), Palette.Hex(0x4a3222));
        Vector2 top = foot + new Vector2(0, -ts * (0.8f + 0.1f * j));
        Color leaf = land switch
        {
            Land.Jungle => Palette.Hex(0x24481e).Lerp(Palette.Hex(0x2f5826), j),
            Land.Marsh => Palette.Hex(0x4a6230).Lerp(Palette.Hex(0x56703a), j),
            Land.Mist => Palette.Hex(0x3e6448).Lerp(Palette.Hex(0x4a7454), j),
            Land.Caverns => Palette.Hex(0x2e5a50).Lerp(Palette.Hex(0x386a5e), j),
            Land.Coast => Palette.Hex(0x3a6234).Lerp(Palette.Hex(0x46703a), j),
            _ => Palette.Hex(0x2f5226).Lerp(Palette.Hex(0x3e6630), j),
        };
        if (garden && land is Land.Meadow or Land.Mist or Land.Lakes or Land.Isles && h % 5 == 0)
            leaf = Palette.Hex(0xd88aa0).Lerp(Palette.Hex(0xe8a8b8), j); // blossom
        float big = land == Land.Jungle ? 1.12f : 1f;
        c.DrawCircle(foot + new Vector2(ts * 0.1f, -ts * 0.05f), ts * 0.35f * big, new Color(0, 0, 0, 0.22f));
        c.DrawCircle(top, ts * 0.56f * big, Ink);
        c.DrawCircle(top, ts * 0.52f * big, leaf);
        c.DrawCircle(top + new Vector2(-ts * 0.15f, -ts * 0.15f), ts * 0.26f * big, leaf.Lightened(0.15f));
        if (land == Land.Marsh)
            for (int k = 0; k < 4; k++)
            {
                float sx = ts * (-0.36f + 0.24f * k);
                c.DrawLine(top + new Vector2(sx, 0), top + new Vector2(sx + MathF.Sin(time + k) * ts * 0.03f, ts * 0.55f), leaf.Darkened(0.15f), 1.5f); // willow strands
            }
    }

    private void Pine(Control c, Vector2 foot, float j, bool snow)
    {
        c.DrawRect(new Rect2(foot + new Vector2(-ts * 0.07f, -ts * 0.3f), new Vector2(ts * 0.14f, ts * 0.3f)), Palette.Hex(0x4a3222));
        c.DrawCircle(foot + new Vector2(ts * 0.1f, -ts * 0.04f), ts * 0.3f, new Color(0, 0, 0, 0.2f));
        Color needle = Palette.Hex(0x24442e).Lerp(Palette.Hex(0x2e5238), j);
        for (int k = 0; k < 3; k++)
        {
            float b = -ts * (0.25f + 0.3f * k), w2 = ts * (0.5f - 0.12f * k);
            var tier = new[] { foot + new Vector2(-w2, b), foot + new Vector2(0, b - ts * 0.5f), foot + new Vector2(w2, b) };
            c.DrawColoredPolygon(tier, needle);
            c.DrawPolyline(tier.Append(tier[0]).ToArray(), Ink, 1.3f, true);
            if (snow)
                c.DrawColoredPolygon(new[] { foot + new Vector2(-w2 * 0.45f, b - ts * 0.27f), foot + new Vector2(0, b - ts * 0.5f), foot + new Vector2(w2 * 0.45f, b - ts * 0.27f) }, Palette.Hex(0xeef2f4));
        }
    }

    private void Bamboo(Control c, Vector2 p, uint h)
    {
        Color stalk = Palette.Hex(0x6a9a3a), node = Palette.Hex(0x4a7028), leaf = Palette.Hex(0x4e8a34);
        for (int k = 0; k < 3; k++)
        {
            float sx = ts * (0.22f + 0.28f * k) + (((h >> (k * 2)) & 3) - 1.5f) * ts * 0.03f;
            float top = -ts * (0.9f + 0.25f * ((h >> (k + 5)) & 1));
            float sway = MathF.Sin(time * 1.2f + k + (h & 7)) * ts * 0.03f;
            Vector2 b = p + new Vector2(sx, ts * 0.95f), t = b + new Vector2(sway, top);
            c.DrawLine(b, t, Ink, 4f);
            c.DrawLine(b, t, stalk, 2.5f);
            for (int s = 1; s < 4; s++)
            {
                Vector2 n = b.Lerp(t, s / 4f);
                c.DrawLine(n + new Vector2(-ts * 0.04f, 0), n + new Vector2(ts * 0.04f, 0), node, 1.5f);
            }
            c.DrawColoredPolygon(new[] { t, t + new Vector2(ts * 0.22f, ts * 0.08f), t + new Vector2(ts * 0.05f, ts * 0.12f) }, leaf);
            c.DrawColoredPolygon(new[] { t + new Vector2(0, ts * 0.15f), t + new Vector2(-ts * 0.22f, ts * 0.22f), t + new Vector2(-ts * 0.04f, ts * 0.27f) }, leaf);
        }
    }

    private void Reeds(Control c, Vector2 p, int x, int y)
    {
        Color stem = land == Land.Snow ? Palette.Hex(0x9a9a7a) : Palette.Hex(0x7a8a3a);
        for (int k = 0; k < 4; k++)
        {
            float sway = MathF.Sin(time * 1.5f + x * 0.6f + k) * ts * 0.05f;
            Vector2 b = p + new Vector2(ts * (0.15f + 0.23f * k), ts * 0.98f), t = b + new Vector2(sway, -ts * (0.65f + 0.12f * (k % 2)));
            c.DrawLine(b, t, stem, 1.6f);
            if (k % 2 == 0)
            {
                c.DrawLine(t + new Vector2(0, ts * 0.05f), t + new Vector2(0, ts * 0.22f), Palette.Hex(0x5a3a22), 4f); // a cattail
            }
            c.DrawLine(b, b + new Vector2(sway * 2f + ts * 0.12f, -ts * 0.35f), stem.Darkened(0.1f), 1.2f);
        }
    }

    /// <summary>A gateway arch over the way: red posts, a beam and a tiled roof.</summary>
    private void Arch(Control c, Vector2 p, int x, int y)
    {
        Color red = Palette.Hex(0x9a2a22);
        float l = -ts * 0.12f, r = ts * 1.12f, top = -ts * 1.25f;
        c.DrawRect(new Rect2(p + new Vector2(l, top), new Vector2(ts * 0.16f, ts - top)), red);
        c.DrawRect(new Rect2(p + new Vector2(r - ts * 0.16f, top), new Vector2(ts * 0.16f, ts - top)), red);
        c.DrawRect(new Rect2(p + new Vector2(l, top), new Vector2(ts * 0.16f, ts - top)), Ink, false, 1.2f);
        c.DrawRect(new Rect2(p + new Vector2(r - ts * 0.16f, top), new Vector2(ts * 0.16f, ts - top)), Ink, false, 1.2f);
        c.DrawRect(new Rect2(p + new Vector2(l - ts * 0.1f, top + ts * 0.15f), new Vector2(r - l + ts * 0.2f, ts * 0.14f)), red.Darkened(0.2f));
        c.DrawRect(new Rect2(p + new Vector2(l - ts * 0.1f, top + ts * 0.15f), new Vector2(r - l + ts * 0.2f, ts * 0.14f)), Ink, false, 1.2f);
        c.DrawRect(new Rect2(p + new Vector2(ts * 0.32f, top + ts * 0.3f), new Vector2(ts * 0.36f, ts * 0.2f)), Palette.Hex(0x2a1a10));
        c.DrawRect(new Rect2(p + new Vector2(ts * 0.32f, top + ts * 0.3f), new Vector2(ts * 0.36f, ts * 0.2f)), Palette.Gold, false, 1f);
        Roof(c, p + new Vector2(ts * 0.5f, top + ts * 0.15f), r - l + ts * 0.5f, ts * 0.3f, Loc.Type == LocationType.ClanEstate ? Palette.Hex(0x3a3a40) : Palette.Hex(0x2f5a4a));
    }

    private void House(Control c, Building b, Vector2 o)
    {
        if (b.Kind == BKind.Abode)
        {
            AbodeHouse(c, b, o); // PlaceScene.Abode.cs
            return;
        }
        Vector2 p = o + (Vector2)b.R.Position * ts;
        float w = b.R.Size.X * ts, h = b.R.Size.Y * ts;
        if (b.Kind == BKind.Pagoda)
        {
            Vector2 baseMid = p + new Vector2(w / 2f, h);
            for (int k = 0; k < 3; k++)
            {
                float tw = w * (0.8f - k * 0.18f), tier = h * 0.36f;
                Vector2 bb = baseMid - new Vector2(0, k * tier);
                c.DrawRect(new Rect2(bb + new Vector2(-tw / 2f, -tier), new Vector2(tw, tier)), Palette.Hex(0xd8cbb0));
                c.DrawRect(new Rect2(bb + new Vector2(-tw / 2f, -tier), new Vector2(tw, tier)), Ink, false, 1.5f);
                Roof(c, bb - new Vector2(0, tier), tw * 1.3f, tier * 0.55f, b.Roof);
            }
        }
        else
        {
            float wall = h * 0.55f;
            var walls = new Rect2(p + new Vector2(ts * 0.05f, h - wall), new Vector2(w - ts * 0.1f, wall));
            c.DrawRect(walls, Palette.Hex(0xd8cbb0));
            c.DrawRect(walls, Ink, false, 1.5f);
            // windows
            for (float x = walls.Position.X + ts * 0.5f; x < walls.End.X - ts * 0.4f; x += ts)
                if (Math.Abs(x + ts * 0.15f - (o.X + (b.Door.X + 0.5f) * ts)) > ts * 0.6f)
                    c.DrawRect(new Rect2(new Vector2(x, walls.Position.Y + wall * 0.25f), new Vector2(ts * 0.3f, wall * 0.3f)), Palette.Hex(0x3a2a1e));
            Roof(c, p + new Vector2(w / 2f, h - wall), w * 1.08f, h - wall + ts * 0.2f, b.Roof);
            if (b.Kind is BKind.Hall or BKind.Shop)
            {
                // a signboard over the door
                Vector2 sp = o + new Vector2((b.Door.X + 0.5f) * ts, (b.Door.Y + 0.1f) * ts);
                c.DrawRect(new Rect2(sp - new Vector2(ts * 0.4f, ts * 0.14f), new Vector2(ts * 0.8f, ts * 0.22f)), Palette.Hex(0x2a1a10));
                c.DrawRect(new Rect2(sp - new Vector2(ts * 0.4f, ts * 0.14f), new Vector2(ts * 0.8f, ts * 0.22f)), Palette.Gold, false, 1f);
            }
        }
        // The door.
        Vector2 d = o + new Vector2((b.Door.X + 0.5f) * ts, (b.Door.Y + 1f) * ts);
        var door = new Rect2(d - new Vector2(ts * 0.2f, ts * 0.5f), new Vector2(ts * 0.4f, ts * 0.5f));
        c.DrawRect(door, Palette.Hex(0x5a2a1a));
        c.DrawRect(door, Ink, false, 1.2f);
    }

    private static void Roof(Control c, Vector2 eaveMid, float w, float h, Color color)
    {
        var roof = new[]
        {
            eaveMid + new Vector2(-w / 2f, 0), eaveMid + new Vector2(-w * 0.36f, -h), eaveMid + new Vector2(w * 0.36f, -h), eaveMid + new Vector2(w / 2f, 0),
            eaveMid + new Vector2(w * 0.4f, -h * 0.12f), eaveMid + new Vector2(-w * 0.4f, -h * 0.12f),
        };
        c.DrawColoredPolygon(roof, color);
        c.DrawPolyline(roof.Append(roof[0]).ToArray(), Ink, 1.5f, true);
        c.DrawLine(eaveMid + new Vector2(-w * 0.36f, -h), eaveMid + new Vector2(w * 0.36f, -h), color.Darkened(0.4f), 3f);
    }

    private void Other(Control c, Walker2 w, Vector2 o)
    {
        Vector2 at = ((Vector2)w.From).Lerp(w.T, w.Prog);
        Vector2 feet = o + (at + new Vector2(0.5f, 0.9f)) * ts;
        bool moving = w.Prog < 1f;
        if (w.Beast is { } spec)
        {
            float L = ts * 0.95f;
            c.DrawSetTransform(feet, 0, new Vector2(1, 0.35f));
            c.DrawCircle(Vector2.Zero, L * 0.42f, new Color(0, 0, 0, 0.35f));
            if (w.Hunts && !clearDrawn)
                c.DrawCircle(Vector2.Zero, L * 0.6f, new Color(Palette.Hex(0xb0302a), 0.25f + 0.1f * MathF.Sin(time * 4f)));
            c.DrawSetTransform(feet, 0, new Vector2(w.Face, 1));
            Beasts.Draw(c, spec, L, moving ? time * 9f : 0f, moving, time + w.Block, 1f);
            c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            return;
        }
        if (w.Who is { } who)
        {
            // Someone of note: a gold mark over them.
            MapIcons.Cultivator(c, feet, ts * 1.2f, time + who.Id, People.LookOf(who), moving ? time * 3f : -1f, w.Face, false, quiet: true);
            Vector2 m = feet - new Vector2(0, ts * 1.45f + MathF.Sin(time * 2f + who.Id) * 2f);
            c.DrawColoredPolygon(new[] { m + new Vector2(-ts * 0.09f, -ts * 0.12f), m + new Vector2(ts * 0.09f, -ts * 0.12f), m }, Palette.Gold);
        }
        else if (w.Folk is { } look)
            MapIcons.Cultivator(c, feet, ts * 1.1f, time + w.T.X * 7 + w.T.Y, look, moving ? time * 3f : -1f, w.Face, false, quiet: true);
    }

    private void Me(Control c, Character player, Vector2 o)
    {
        Vector2 feet = o + (MePos + new Vector2(0.5f, 0.9f)) * ts;
        bool moving = meProg < 1f;
        MapIcons.Cultivator(c, feet, ts * 1.3f, time, MapIcons.LookOf(player), moving ? mePhase : -1f, face, false);
    }
}
