using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Wanderer.Core;
using GameScreen = SandboxCultivation.Ui.GameScreen;
using LocationTab = SandboxCultivation.Ui.Tabs.LocationTab;

namespace Wanderer.View;

// Going into buildings (roadmap item 4). Owned by the rooms work; the rest of PlaceScene calls these hooks.
//
// A door you walk up to leads into the building's own room, drawn in the same Host: an inn (or a sect's guest
// lodge), a shop, the hall of the place, or the quiet chamber of its pagoda. Walking in and out and about the
// room costs nothing; what you do in it is the game's own action, through the game's own buttons and menus, at
// the game's own price in time and stones.
internal sealed partial class PlaceScene
{
    private enum RKind : byte { Inn, Shop, Hall, Pagoda, Abode }

    private enum RT : byte { Floor, Rug, Wall, Door, Counter, Shelf, Bed, Table, Desk, Mat, Altar, Dais, Seat, Pillar, Plant, Chest,
        Soil, Cauldron, Furnace, Anvil, Puppet, Bench, Disk, Dummy, Rack, Spring, Hollow, Hoard } // the abode's own, from Soil on

    private sealed class RoomPlan
    {
        public Building Of = null!;
        public RKind Kind;
        public int RW, RH;
        public RT[] Tiles = Array.Empty<RT>();
        public string Name = "";
        public Vector2I Door;
        public Vector2I Me, MeFrom;
        public float Prog = 1f;
        public int Face = 1;
        public Vector2I Facing = new(0, -1);
        public readonly Queue<Vector2I> Path = new();
        public Action? OnArrive;
        public Vector2I Outside;
        public int OutsideFace = 1;
        public readonly List<(Vector2I At, MapIcons.Look Look, int Face, string Words)> Folk = new();
        public NpcShop? Shop;
        public Faction? Owner;      // the faction whose hall this is
        public Faction? Gate;       // the faction whose gate this place is (the game's "Trade with the ...")
        public bool Tea;            // the inn keeps the town's teahouse
        public float Zoom = 1f;
        public Abode? Abode;        // the abode this is the inside of
        public bool Den;            // a den: one hollow
        public int[] Zone = Array.Empty<int>(); // the abode's room (AbodeRoom) each square is in; -1 for walls and doorways
        public int ZoneNow = -1;    // the room you are in
    }

    private RoomPlan? room;

    /// <summary>Whether you are inside a building of the place.</summary>
    private bool InRoom => room != null;

    // --- The game's own buttons and menus ------------------------------------------------------------

    private static readonly AccessTools.FieldRef<GameScreen, Button> cultivateButtonOf = AccessTools.FieldRefAccess<GameScreen, Button>("cultivateButton");
    private static readonly Action<GameScreen, int, Activity, bool>? gameTime = MethodOf<Action<GameScreen, int, Activity, bool>>(typeof(GameScreen), "Time", new[] { typeof(int), typeof(Activity), typeof(bool) });
    private static readonly Action<GameScreen>? cultivateSpan = MethodOf<Action<GameScreen>>(typeof(GameScreen), "CultivateSpan", Type.EmptyTypes);
    private static readonly Action<GameScreen>? contemplateDao = MethodOf<Action<GameScreen>>(typeof(GameScreen), "ContemplateDao", Type.EmptyTypes);
    private static readonly Action<LocationTab>? foodStalls = MethodOf<Action<LocationTab>>(typeof(LocationTab), "FoodStalls", Type.EmptyTypes);
    private static readonly Dictionary<string, Button> gameButtons = new();

    private static T? MethodOf<T>(Type type, string name, Type[] args) where T : Delegate
    {
        try
        {
            var m = AccessTools.Method(type, name, args);
            return m == null ? null : AccessTools.MethodDelegate<T>(m);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>One of the game's own buttons on its right-hand column, found by the key action it answers to.</summary>
    private static Button? GameButton(GameScreen screen, string action)
    {
        if (gameButtons.TryGetValue(action, out Button? b) && GodotObject.IsInstanceValid(b) && screen.IsAncestorOf(b))
            return b;
        gameButtons.Remove(action);
        foreach (Node n in screen.FindChildren("*", "Button", true, false))
            if (n is Button button && button.HasMeta("shortcut_action") && (string)button.GetMeta("shortcut_action") == action)
            {
                gameButtons[action] = button;
                return button;
            }
        return null;
    }

    /// <summary>
    /// Presses the game's own button for <paramref name="action"/> (what its key does), as if you pressed it on
    /// the right; if the button cannot be found, calls what the button calls.
    /// </summary>
    private void Press(World world, string action, Action<GameScreen>? fallback)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (GameButton(screen, action) is { } b)
        {
            if (b.Disabled)
            {
                Say(string.IsNullOrEmpty(b.TooltipText) ? "That cannot be done now." : b.TooltipText);
                return;
            }
            b.EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        fallback?.Invoke(screen);
    }

    /// <summary>The game's Rest and heal (the button behind [H]): it runs until you are whole.</summary>
    private void RestHere(World world, Character player)
    {
        if (!player.Alive)
            return;
        Press(world, "hub.rest", s => gameTime?.Invoke(s, 120, Activity.Rest, false));
    }

    /// <summary>The game's Cultivate, for the span chosen beneath its button.</summary>
    private void CultivateHere(World world, Character player)
    {
        if (!player.Alive)
            return;
        Press(world, "hub.cultivate_month", s => cultivateSpan?.Invoke(s));
    }

    /// <summary>"Cultivate, 1 month": the span the game's Cultivate button shows beneath it.</summary>
    private string CultivateWords()
    {
        if (GameMap.ScreenOf(view) is { } screen)
        {
            try
            {
                Button b = cultivateButtonOf(screen);
                if (GodotObject.IsInstanceValid(b) && b.HasMeta("shortcut_text") && ((string)b.GetMeta("shortcut_text")).Split('\n') is { Length: > 1 } parts)
                    return "Cultivate, " + parts[1];
            }
            catch
            {
                // the game's button is not where it was: say it plainly
            }
        }
        return "Cultivate";
    }

    /// <summary>The game's Contemplate the Dao: its own menu of daos and concepts.</summary>
    private void ContemplateHere(World world) => Press(world, "hub.contemplate", s => contemplateDao?.Invoke(s));

    /// <summary>The game's teahouse (the Location tab's "Teahouse" button): a day of tea and gossip, at its price.</summary>
    private void Teahouse(World world, Character player)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (TownLife.CannotListen(world, player) is { } why)
        {
            Say(why);
            return;
        }
        screen.Message("Teahouse Rumours", string.Join("\n\n", TownLife.Listen(world, player)));
        screen.AfterAction();
    }

    private const string BeastBarred = "The townsfolk scream and bar their doors: no shop serves a beast.";

    /// <summary>
    /// The market of the place, as its stalls offer it: the Location tab's own Market (buy and sell) where the
    /// game has one, else its food stalls, else the Location tab.
    /// </summary>
    private void OpenMarket(World world, Character player)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (BeastPlay.Playing(world, player))
        {
            Say(BeastBarred);
            return;
        }
        LocationTab? tab = null;
        try
        {
            tab = screen.Tab<LocationTab>();
        }
        catch
        {
            // no Location tab by that road: the walker's way of finding it
        }
        if (tab == null)
        {
            Walker.ShowPlaceTab(view);
            return;
        }
        if (Market.HasMarket(Loc) || Loc.Type == LocationType.City)
        {
            tab.DevMarket(); // only sets the Location tab's section to its own "Market (buy & sell)"
            screen.ShowTab(tab);
        }
        else if (TownLife.HasStones(Loc) && foodStalls != null)
            foodStalls(tab);
        else
            screen.ShowTab(tab);
    }

    /// <summary>A shop's counter: the game's Shops tab where the place has shops, else its market.</summary>
    private void OpenShop(World world, Character player)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (BeastPlay.Playing(world, player))
        {
            Say(BeastBarred);
            return;
        }
        if (Shops.HasShops(Loc) && Shops.At(world, Loc.Id).Any())
        {
            try
            {
                screen.ShowTab(screen.Tab<SandboxCultivation.Ui.Tabs.ShopsTab>());
                return;
            }
            catch
            {
                // no Shops tab: the market will do
            }
        }
        OpenMarket(world, player);
    }

    /// <summary>The dais of a hall: your own sect's affairs on the Sect tab, else the place's dealings with it.</summary>
    private void OpenHall(World world, Character player, Faction? owner)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        if (owner != null && player.FactionId == owner.Id)
        {
            try
            {
                screen.ShowTab(screen.Tab<SandboxCultivation.Ui.Tabs.SectTab>());
                return;
            }
            catch
            {
                // no Sect tab: the place's tab
            }
        }
        Walker.ShowPlaceTab(view);
    }

    /// <summary>The Location tab's "Trade with the ..." of a sect or house whose gate this is.</summary>
    private void TradeWithGate(World world, Faction f)
    {
        if (Busy(world) || GameMap.ScreenOf(view) is not { } screen)
            return;
        SandboxCultivation.Ui.TradeMenus.Faction(screen, f);
    }

    /// <summary>A market stall outside (a hook of the place's own Ahead).</summary>
    private (string Text, Action Do)? StallAhead(World world, Character player) =>
        ("The market  [E]", () => OpenMarket(world, player));

    // --- Which building is what ------------------------------------------------------------------------

    private uint RoomHash(Building b) => (uint)((b.Door.X * 92821) ^ (b.Door.Y * 68917) ^ (Loc.Id * 40503)) * 2654435761u;

    /// <summary>A house that is an inn (or, at a sect or a clan's estate, its guest lodge): the first of the place, and one in four of the rest of a town's.</summary>
    private bool IsInn(Building b)
    {
        if (b.Kind != BKind.House)
            return false;
        if (ReferenceEquals(buildings.FirstOrDefault(x => x.Kind == BKind.House), b))
            return true;
        return Loc.Type is LocationType.City or LocationType.MortalTown && (RoomHash(b) >> 7) % 4 == 0;
    }

    private Faction? GateFaction(World world) => world.Factions.Values.FirstOrDefault(f => f.Active && f.HomeLocationId == Loc.Id);

    private Faction? OwnerFaction(World world)
    {
        if (GateFaction(world) is { } gate)
            return gate;
        if (Loc.OwnerFactionId is int id && world.Factions.TryGetValue(id, out Faction? f) && f.Active)
            return f;
        return null;
    }

    private string InnName(Building b)
    {
        if (Loc.Type is LocationType.SectGate or LocationType.ClanEstate)
            return "The guest lodge";
        string[] names = { "The Willow Inn", "Inn of the Red Lantern", "The Crane's Rest", "The Jade Kettle", "The Inn at the Crossing", "The Plum Blossom Inn" };
        return names[(int)((RoomHash(b) >> 3) % (uint)names.Length)];
    }

    /// <summary>A building's door in front of you.</summary>
    private (string Text, Action Do)? DoorAhead(World world, Character player, Building b)
    {
        if (b.Kind == BKind.Abode)
            return AbodeDoor(world, player, b); // PlaceScene.Abode.cs
        if (b.Kind == BKind.House && !IsInn(b))
        {
            string[] homes =
            {
                "The door is barred from within. Someone's home, not yours.",
                "A voice through the door: \"Nothing here for a cultivator. Go with the heavens.\"",
                "You knock. A child peers through a crack, and the bolt slides home.",
                "No one opens; the people of this house are out on the streets.",
            };
            string line = homes[(int)((RoomHash(b) >> 5) % (uint)homes.Length)];
            return ("Knock  [E]", () => Say(line));
        }
        string text = b.Kind switch
        {
            BKind.Hall => "The hall  [E]",
            BKind.Pagoda => "The pagoda  [E]",
            BKind.Shop => "The shop  [E]",
            _ => Loc.Type is LocationType.SectGate or LocationType.ClanEstate ? "The guest lodge  [E]" : "The inn  [E]",
        };
        return (text, () => EnterRoom(world, player, b));
    }

    // --- In and out --------------------------------------------------------------------------------------

    private void EnterRoom(World world, Character player, Building b)
    {
        if (Busy(world))
            return;
        if (b.Kind is BKind.House or BKind.Shop && BeastPlay.Playing(world, player))
        {
            Say(BeastBarred);
            return;
        }
        RoomPlan r = PlanRoom(world, b);
        r.Outside = me;
        r.OutsideFace = face;
        r.Me = r.MeFrom = r.Door + new Vector2I(0, -1);
        r.Facing = new Vector2I(0, -1);
        r.Face = face;
        path.Clear();
        onArrive = null;
        walkingOut = false;
        room = r;
        regather = true; // your companions come in behind you
        if (r.Kind == RKind.Abode)
            AbodeWalked(world, player, r); // into its hall
    }

    /// <summary>Out through the door: you stand where you stood, in front of it, facing the street.</summary>
    private void ExitRoom()
    {
        if (room is not { } r)
            return;
        room = null;
        regather = true; // and out after you
        me = meFrom = r.Outside;
        meProg = 1f;
        facing = new Vector2I(0, 1);
        face = r.OutsideFace;
        if (!walkingOut)
        {
            path.Clear();
            onArrive = null;
        }
    }

    // --- The rooms ---------------------------------------------------------------------------------------

    private RoomPlan PlanRoom(World world, Building b)
    {
        if (b.Kind == BKind.Abode && AbodeOf(world) is { } abode)
            return PlanAbode(world, b, abode); // PlaceScene.Abode.cs
        RKind kind = b.Kind switch { BKind.Hall => RKind.Hall, BKind.Pagoda => RKind.Pagoda, BKind.Shop => RKind.Shop, _ => RKind.Inn };
        var (w, h) = kind switch { RKind.Inn => (12, 8), RKind.Shop => (10, 7), RKind.Hall => (13, 10), _ => (9, 9) };
        var r = new RoomPlan { Of = b, Kind = kind, RW = w, RH = h, Tiles = new RT[w * h], Door = new Vector2I(w / 2, h - 1) };
        for (int yy = 0; yy < h; yy++)
            for (int xx = 0; xx < w; xx++)
                r.Tiles[yy * w + xx] = xx == 0 || yy == 0 || xx == w - 1 || yy == h - 1 ? RT.Wall : RT.Floor;
        void Put(int px, int py, RT t) => r.Tiles[py * w + px] = t;
        Put(r.Door.X, r.Door.Y, RT.Door);
        var rnd = new Random((int)(RoomHash(b) & 0x7fffffff));
        bool sect = Loc.Type is LocationType.SectGate;
        Color[] robes = { Palette.Hex(0x6a6050), Palette.Hex(0x7a6858), Palette.Hex(0x4e5a4a), Palette.Hex(0x5a4e44) };
        MapIcons.Look Townsman() => sect
            ? new MapIcons.Look(rnd.Next(2) == 0, Palette.Hex(0xd8d0bc), Palette.Hex(0x4a6a8a))
            : new MapIcons.Look(rnd.Next(2) == 0, robes[rnd.Next(robes.Length)], Palette.Hex(0xb8a88a));

        switch (kind)
        {
            case RKind.Inn:
                r.Name = InnName(b);
                r.Tea = TownLife.HasStones(Loc);
                for (int x = 1; x <= 3; x++)
                    Put(x, 3, RT.Counter);
                Put(1, 1, RT.Shelf);
                Put(3, 1, RT.Shelf);
                r.Folk.Add((new Vector2I(2, 2), Townsman(), 1, "\"A room? Rest as long as you need; the beds are clean.\""));
                Put(8, 1, RT.Bed);
                Put(10, 1, RT.Bed);
                Put(10, 3, RT.Bed);
                Put(10, 5, RT.Bed);
                if (r.Tea)
                {
                    Put(4, 5, RT.Table);
                    Put(7, 4, RT.Table);
                    r.Folk.Add((new Vector2I(3, 5), Townsman(), 1, "\"They say the beasts came down early this year.\""));
                }
                Put(1, 6, RT.Plant);
                Put(10, 6, RT.Plant);
                break;
            case RKind.Shop:
                r.Shop = ShopOf(world, b);
                r.Name = r.Shop?.Name ?? (sect ? "The sect's exchange" : "A general store");
                for (int x = 1; x < w - 1; x++)
                    Put(x, 1, RT.Shelf);
                for (int x = 2; x <= w - 3; x++)
                    Put(x, 3, RT.Counter);
                Put(1, 4, RT.Chest);
                Put(w - 2, 4, RT.Chest);
                Put(1, 5, RT.Plant);
                r.Folk.Add((new Vector2I(w / 2, 2), Townsman(), -1, "\"Look all you like. Buy what you can.\""));
                break;
            case RKind.Hall:
                r.Owner = OwnerFaction(world);
                r.Gate = GateFaction(world);
                r.Name = r.Owner != null ? "Hall of the " + r.Owner.Name
                    : Loc.Type == LocationType.City ? "The magistrate's hall" : "The elders' hall of " + Loc.Name;
                for (int x = 4; x <= 8; x++)
                {
                    Put(x, 1, RT.Dais);
                    Put(x, 2, RT.Dais);
                }
                Put(6, 1, RT.Seat);
                for (int y = 3; y < h - 1; y++)
                    Put(6, y, RT.Rug);
                foreach (var (px, py) in new[] { (3, 3), (9, 3), (3, 6), (9, 6) })
                    Put(px, py, RT.Pillar);
                Put(11, 1, RT.Chest);
                Put(1, 8, RT.Plant);
                Put(11, 8, RT.Plant);
                if (r.Gate != null)
                {
                    Put(2, 2, RT.Desk);
                    r.Folk.Add((StewardAt, new MapIcons.Look(false, Palette.Hex(0x3e4a5a), Palette.Gold), 1, ""));
                }
                if (r.Owner != null)
                    r.Folk.Add((new Vector2I(6, 1), new MapIcons.Look(false, Palette.Hex(0x8a2a22), Palette.Gold), 1, ""));
                break;
            default:
                r.Name = "The quiet chamber of the pagoda";
                Put(4, 1, RT.Altar);
                Put(4, 4, RT.Mat);
                Put(1, 1, RT.Plant);
                Put(7, 1, RT.Plant);
                Put(1, 4, RT.Shelf);
                Put(7, 4, RT.Shelf);
                Put(2, 6, RT.Pillar);
                Put(6, 6, RT.Pillar);
                break;
        }
        return r;
    }

    private static readonly Vector2I StewardAt = new(2, 1);

    /// <summary>The game's shop of this place a shop building stands for: they are dealt out among its shop buildings in turn.</summary>
    private NpcShop? ShopOf(World world, Building b)
    {
        var all = Shops.At(world, Loc.Id).OrderBy(s => s.Id).ToList();
        if (all.Count == 0)
            return null;
        int i = buildings.Where(x => x.Kind == BKind.Shop).ToList().IndexOf(b);
        return all[Math.Max(0, i) % all.Count];
    }

    private static RT TileOf(RoomPlan r, Vector2I p) => p.X < 0 || p.Y < 0 || p.X >= r.RW || p.Y >= r.RH ? RT.Wall : r.Tiles[p.Y * r.RW + p.X];

    private static bool FolkAt(RoomPlan r, Vector2I p) => r.Folk.Any(f => f.At == p);

    private static bool RoomWalkable(RoomPlan r, Vector2I p) => TileOf(r, p) is RT.Floor or RT.Rug && !FolkAt(r, p);

    // --- A frame inside ----------------------------------------------------------------------------------

    /// <summary>A frame inside a building. True when it handled the frame (the place outside stands still).</summary>
    private bool RoomUpdate(World world, Character player, float dt, bool keys, bool busy)
    {
        if (room is not { } r)
            return false;
        // On your way out of the place: out of the building first, then on as you were going.
        if (walkingOut)
        {
            ExitRoom();
            return false;
        }
        float stepTime = StepTime(world, player, new Vector2I(-1, -1)); // indoors: the floor is even
        partyPace = stepTime;
        if (r.Prog < 1f)
        {
            r.Prog = Math.Min(1f, r.Prog + dt / stepTime);
            return true;
        }
        if (busy)
            return true;
        Vector2I dir = keys ? KeysDir() : Vector2I.Zero;
        if (dir != Vector2I.Zero)
        {
            r.Path.Clear();
            r.OnArrive = null;
        }
        else if (r.Path.Count > 0)
        {
            dir = r.Path.Peek() - r.Me;
            if (Math.Abs(dir.X) + Math.Abs(dir.Y) != 1)
            {
                r.Path.Clear();
                return true;
            }
        }
        else if (r.OnArrive != null)
        {
            var a = r.OnArrive;
            r.OnArrive = null;
            a();
            return true;
        }
        if (dir == Vector2I.Zero)
            return true;
        r.Facing = dir;
        if (dir.X != 0)
            r.Face = dir.X;
        Vector2I to = r.Me + dir;
        if (r.Path.Count > 0)
            r.Path.Dequeue();
        if (to == r.Door)
        {
            ExitRoom();
            return true;
        }
        if (!RoomWalkable(r, to))
        {
            r.Path.Clear();
            return true;
        }
        r.MeFrom = r.Me;
        r.Me = to;
        r.Prog = 0f;
        Trod(r.MeFrom);
        if (r.Kind == RKind.Abode)
            AbodeWalked(world, player, r);
        return true;
    }

    // --- Doing things inside -------------------------------------------------------------------------------

    private (string Text, Action Do)? RoomAhead(World world, Character player)
    {
        if (room is not { } r)
            return null;
        Vector2I at = r.Me + r.Facing;
        foreach (var f in r.Folk)
        {
            if (f.At != at)
                continue;
            if (r.Kind == RKind.Shop)
                return ("Buy and sell  [E]", () => OpenShop(world, player));
            if (r.Kind == RKind.Inn && f.At == new Vector2I(2, 2))
                return ("Rest and heal  [E]", () => RestHere(world, player));
            if (r.Kind == RKind.Hall && f.At == StewardAt && r.Gate is { } g)
                return ($"Trade with the {g.Name}  [E]", () => TradeWithGate(world, g));
            if (f.Words.Length > 0)
            {
                string words = f.Words;
                return ("Talk  [E]", () => Say(words));
            }
        }
        if (r.Kind == RKind.Abode)
            return AbodeAhead(world, player, r, at); // PlaceScene.Abode.cs
        return ThingAhead(world, player, r, TileOf(r, at));
    }

    private (string Text, Action Do)? ThingAhead(World world, Character player, RoomPlan r, RT t)
    {
        switch (t)
        {
            case RT.Door:
                return ("Go out  [E]", () => ExitRoom());
            case RT.Bed:
            case RT.Counter when r.Kind == RKind.Inn:
                return ("Rest and heal  [E]", () => RestHere(world, player));
            case RT.Table when r.Tea:
                return ("Teahouse rumours  [E]", () => Teahouse(world, player));
            case RT.Counter:
            case RT.Shelf when r.Kind == RKind.Shop:
            case RT.Chest when r.Kind == RKind.Shop:
                return ("Buy and sell  [E]", () => OpenShop(world, player));
            case RT.Desk when r.Gate is { } g:
                return ($"Trade with the {g.Name}  [E]", () => TradeWithGate(world, g));
            case RT.Dais:
            case RT.Seat:
                if (r.Owner != null && player.FactionId == r.Owner.Id)
                    return ("Your sect's affairs  [E]", () => OpenHall(world, player, r.Owner));
                return (r.Owner != null ? $"Before the {r.Owner.Name}  [E]" : "The hall's business  [E]", () => OpenHall(world, player, r.Owner));
            case RT.Mat:
                return (CultivateWords() + "  [E]", () => CultivateHere(world, player));
            case RT.Altar:
                return ("Contemplate the Dao  [E]", () => ContemplateHere(world));
            case RT.Shelf when r.Kind == RKind.Pagoda:
                return ("Old sutras  [E]", () => Say("Sutras copied by hands long dust. The words are plain; the dao between them is not."));
        }
        return null;
    }

    private string RoomLine(World world, Character player)
    {
        if (room is not { } r)
            return "";
        if (r.Kind == RKind.Abode)
            return AbodeLine(world, player, r);
        string what = r.Kind switch
        {
            RKind.Inn => r.Tea ? "a bed to rest and heal in, and the teahouse's gossip" : "a bed to rest and heal in",
            RKind.Shop => r.Shop != null ? $"a {Shops.KindName(r.Shop.Kind).ToLowerInvariant()}: buy and sell at the counter" : "buy and sell at the counter",
            RKind.Hall => r.Owner == null ? "the dais, where the place's business is done"
                : player.FactionId == r.Owner.Id ? "the dais: your sect's affairs"
                : r.Gate != null ? $"the dais, and the {r.Gate.Name}'s treasury at its desk" : "the dais",
            _ => "a cushion to cultivate on, and incense to contemplate the Dao by",
        };
        return $"{r.Name}, {Loc.Name}: {what}. The door at your back leads out.";
    }

    // --- The mouse inside --------------------------------------------------------------------------------

    // The room sits in the band between the map's buttons at the top and the walking bar at the foot.
    private const float RoomTop = 56f, RoomFoot = 150f;

    private static float RoomTile(RoomPlan r, Vector2 size) =>
        Math.Clamp(Math.Min(size.X / (r.RW + 3f), Math.Max(80f, size.Y - RoomTop - RoomFoot) / (r.RH + 1.6f)) * r.Zoom, 16f, 80f);

    private static Vector2 RoomOrigin(RoomPlan r, Vector2 size, float s)
    {
        float band = Math.Max(80f, size.Y - RoomTop - RoomFoot);
        return new((size.X - r.RW * s) / 2f, RoomTop + (band - r.RH * s) / 2f + s * 0.6f);
    }

    /// <summary>Input inside a building. True when it took the event.</summary>
    private bool RoomInput(World world, InputEvent e)
    {
        if (room is not { } r)
            return false;
        if (e is InputEventMouseButton { Pressed: true } wb && wb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            r.Zoom = Math.Clamp(r.Zoom * (wb.ButtonIndex == MouseButton.WheelUp ? 1.1f : 1f / 1.1f), 0.7f, 1.6f);
            Host.AcceptEvent();
            return true;
        }
        if (e is not InputEventMouseButton { Pressed: true } mb || mb.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
            return false;
        Host.AcceptEvent();
        if (world.Player is not { } player || Busy(world))
            return true;
        float s = RoomTile(r, Host.Size);
        Vector2 t = (mb.Position - RoomOrigin(r, Host.Size, s)) / s;
        var at = new Vector2I((int)MathF.Floor(t.X), (int)MathF.Floor(t.Y));
        r.OnArrive = null;
        if (at == r.Door)
        {
            // Out: to the step inside the door, then through it.
            if (RoomRoute(r, r.Door + new Vector2I(0, -1)))
                r.Path.Enqueue(r.Door);
            return true;
        }
        bool thing = FolkAt(r, at) || TileOf(r, at) is not (RT.Floor or RT.Rug or RT.Wall);
        if (!thing)
        {
            RoomRoute(r, at);
            return true;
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
            return true;
        }
        return true;
    }

    private static bool RoomRoute(RoomPlan r, Vector2I to)
    {
        r.Path.Clear();
        if (to == r.Me)
            return true;
        if (!RoomWalkable(r, to))
            return false;
        var prev = new Dictionary<Vector2I, Vector2I> { [r.Me] = r.Me };
        var queue = new Queue<Vector2I>();
        queue.Enqueue(r.Me);
        Vector2I[] dirs = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
        while (queue.Count > 0)
        {
            Vector2I p = queue.Dequeue();
            if (p == to)
                break;
            foreach (Vector2I d in dirs)
            {
                Vector2I n = p + d;
                if (prev.ContainsKey(n) || !RoomWalkable(r, n))
                    continue;
                prev[n] = p;
                queue.Enqueue(n);
            }
        }
        if (!prev.ContainsKey(to))
            return false;
        var steps = new List<Vector2I>();
        for (Vector2I p = to; p != r.Me; p = prev[p])
            steps.Add(p);
        steps.Reverse();
        foreach (Vector2I p in steps)
            r.Path.Enqueue(p);
        return true;
    }

    // --- Drawing the inside ----------------------------------------------------------------------------------

    /// <summary>Draws the inside of a building. True when it drew the frame.</summary>
    private bool RoomDraw(World world, Control c)
    {
        if (room is not { } r)
            return false;
        Vector2 size = c.Size;
        float s = RoomTile(r, size);
        Vector2 o = RoomOrigin(r, size, s);
        c.DrawRect(new Rect2(Vector2.Zero, size), Palette.Hex(0x15110c));

        // The floor.
        for (int y = 1; y < r.RH - 1; y++)
            for (int x = 1; x < r.RW - 1; x++)
                RoomFloor(c, r, x, y, o + new Vector2(x, y) * s, s);
        // Daylight through the door.
        Vector2 dp = o + (Vector2)r.Door * s;
        c.DrawRect(new Rect2(dp, new Vector2(s, s)), Palette.Hex(0xa49c88));
        c.DrawColoredPolygon(new[] { dp, dp + new Vector2(s, 0), dp + new Vector2(s * 1.4f, -s * 1.2f), dp + new Vector2(-s * 0.4f, -s * 1.2f) }, new Color(Palette.Hex(0xffe8b0), 0.10f));

        // The back wall, and the side walls.
        RoomBackWall(c, r, o, s);
        Color wallTop = r.Den ? Palette.Hex(0x3e3a36) : Palette.Hex(0x4a3424);
        c.DrawRect(new Rect2(o + new Vector2(0, -s * 0.8f), new Vector2(s, r.RH * s + s * 0.8f)), wallTop);
        c.DrawRect(new Rect2(o + new Vector2((r.RW - 1) * s, -s * 0.8f), new Vector2(s, r.RH * s + s * 0.8f)), wallTop);
        c.DrawLine(o + new Vector2(s, s), o + new Vector2(s, (r.RH - 1) * s), Ink, 2f);
        c.DrawLine(o + new Vector2((r.RW - 1) * s, s), o + new Vector2((r.RW - 1) * s, (r.RH - 1) * s), Ink, 2f);

        // What stands in the room, back to front, with the people among it.
        Character? player = world.Player;
        Vector2 mePos = ((Vector2)r.MeFrom).Lerp(r.Me, Ease(r.Prog));
        for (int y = 1; y < r.RH - 1; y++)
        {
            for (int x = 1; x < r.RW - 1; x++)
                RoomThing(c, r, TileOf(r, new Vector2I(x, y)), o + new Vector2(x, y) * s, s, x, y);
            foreach (var f in r.Folk)
                if (f.At.Y == y)
                    MapIcons.Cultivator(c, o + ((Vector2)f.At + new Vector2(0.5f, 0.9f)) * s, s * 1.25f, time + f.At.X * 3, f.Look, -1f, f.Face, false, quiet: true);
            foreach (Follower f in party)
                if ((int)MathF.Round(FollowerPos(f).Y) == y)
                    DrawFollower(c, f, o, s);
            if ((int)MathF.Round(mePos.Y) == y && player != null)
                MapIcons.Cultivator(c, o + (mePos + new Vector2(0.5f, 0.9f)) * s, s * 1.3f, time, MapIcons.LookOf(player), r.Prog < 1f ? time * 3.2f : -1f, r.Face, false);
        }

        // The front wall, with its door.
        float fy = o.Y + (r.RH - 1) * s;
        for (int x = 0; x < r.RW; x++)
            if (x != r.Door.X)
                c.DrawRect(new Rect2(new Vector2(o.X + x * s, fy), new Vector2(s + 0.5f, s)), wallTop);
        c.DrawLine(new Vector2(o.X + s, fy), new Vector2(o.X + r.Door.X * s, fy), Ink, 2f);
        c.DrawLine(new Vector2(o.X + (r.Door.X + 1) * s, fy), new Vector2(o.X + (r.RW - 1) * s, fy), Ink, 2f);
        foreach (float px in new[] { o.X + r.Door.X * s, o.X + (r.Door.X + 1) * s })
        {
            var post = new Rect2(new Vector2(px - s * 0.08f, fy - s * 0.1f), new Vector2(s * 0.16f, s * 1.1f));
            c.DrawRect(post, Palette.Hex(0x5a2a1a));
            c.DrawRect(post, Ink, false, 1.2f);
        }
        c.DrawRect(new Rect2(o + new Vector2(0, -s * 0.8f), new Vector2(r.RW * s, r.RH * s + s * 0.8f)), Ink, false, 2.5f);
        // The way out, as outside: a gold arrow at the door.
        {
            Vector2 p = o + ((Vector2)r.Door + new Vector2(0.5f, 0.5f)) * s;
            float bob = MathF.Sin(time * 3f) * 3f;
            Vector2 d = new(0, 1), tip = p + d * (s * 0.3f + bob), side = new Vector2(-d.Y, d.X) * s * 0.22f;
            c.DrawColoredPolygon(new[] { tip, p - d * s * 0.05f + side, p - d * s * 0.05f - side }, new Color(Palette.Gold, 0.85f));
        }

        // Something under the mouse: what it is.
        Font font = c.GetThemeFont("font");
        int fs = c.GetThemeFontSize("font_size");
        Vector2 mt = (c.GetLocalMousePosition() - o) / s;
        var under = new Vector2I((int)MathF.Floor(mt.X), (int)MathF.Floor(mt.Y));
        if (FollowerLabel(c, font, fs, under, o, s))
        {
            // one of your companions
        }
        else if (RoomThingName(r, under) is { } name)
            Label(c, font, fs, o + ((Vector2)under + new Vector2(0.5f, 0f)) * s - new Vector2(0, s * 0.5f), name, Palette.Gold);

        // The room's name, at the top, clear of the map's buttons.
        string title = r.Name;
        Vector2 ts2 = font.GetStringSize(title, HorizontalAlignment.Left, -1, fs + 4);
        var box = new Rect2(new Vector2((size.X - ts2.X - 24) / 2f, 10), ts2 + new Vector2(24, 14));
        if (box.Position.X >= 160f)
        {
            if (box.End.X > size.X - 215f)
                box.Position = new Vector2(box.Position.X, 52f);
            c.DrawRect(box, new Color(Palette.Hex(0x15110c), 0.85f));
            c.DrawRect(box, new Color(Palette.Gold, 0.7f), false, 1.5f);
            c.DrawString(font, box.Position + new Vector2(12, 7 + ts2.Y * 0.78f), title, HorizontalAlignment.Left, -1, fs + 4, Palette.Parchment);
        }
        return true;
    }

    private static string? RoomThingName(RoomPlan r, Vector2I p)
    {
        if (r.Kind == RKind.Abode)
            return AbodeThingName(r, p);
        if (FolkAt(r, p))
            return r.Kind switch
            {
                RKind.Inn => p == new Vector2I(2, 2) ? "The innkeeper" : "A guest at tea",
                RKind.Shop => "The shopkeeper",
                RKind.Hall => p == StewardAt ? "The steward of the treasury" : "An elder of the " + (r.Owner?.Name ?? "hall"),
                _ => null,
            };
        return TileOf(r, p) switch
        {
            RT.Bed => "A bed",
            RT.Counter => r.Kind == RKind.Inn ? "The innkeeper's counter" : "The counter",
            RT.Table => r.Tea ? "A tea table" : null,
            RT.Desk => "The treasury's desk",
            RT.Dais or RT.Seat => "The dais",
            RT.Mat => "A meditation cushion",
            RT.Altar => "Incense before the Dao",
            RT.Door => "The way out",
            RT.Shelf => r.Kind == RKind.Pagoda ? "Sutras" : r.Kind == RKind.Shop ? "Wares" : null,
            _ => null,
        };
    }

    private void RoomFloor(Control c, RoomPlan r, int x, int y, Vector2 p, float s)
    {
        var rect = new Rect2(p, new Vector2(s + 0.5f, s + 0.5f));
        uint h = Hash(x + 977, y + 331);
        float j = ((h >> 8) & 255) / 255f;
        RT t = TileOf(r, new Vector2I(x, y));
        if (r.Kind == RKind.Abode)
            AbodeFloor(c, r, x, y, p, s, rect, h, j); // PlaceScene.Abode.cs
        else if (r.Kind is RKind.Hall or RKind.Pagoda)
        {
            // Dressed stone.
            Color stone = r.Kind == RKind.Hall ? Palette.Hex(0x8e8676) : Palette.Hex(0x7e7a6e);
            c.DrawRect(rect, stone.Lerp(stone.Lightened(0.06f), j));
            c.DrawRect(new Rect2(p, new Vector2(s, s)), new Color(Palette.Hex(0x5a5448), 0.6f), false, 1f);
            if (r.Kind == RKind.Pagoda && t == RT.Floor && Math.Abs(x - 4) + Math.Abs(y - 4) == 1)
                c.DrawRect(rect, new Color(Palette.Hex(0x2f6a6a), 0.25f));
        }
        else
        {
            // Wooden boards.
            c.DrawRect(rect, Palette.Hex(0x7a5a3a).Lerp(Palette.Hex(0x84623e), j));
            for (int k = 1; k < 3; k++)
                c.DrawLine(p + new Vector2(0, s * k / 3f), p + new Vector2(s, s * k / 3f), new Color(Palette.Hex(0x4a3422), 0.55f), 1f);
            float seam = ((h >> 4) & 3) / 4f + 0.12f;
            c.DrawLine(p + new Vector2(s * seam, 0), p + new Vector2(s * seam, s / 3f), new Color(Palette.Hex(0x4a3422), 0.45f), 1f);
        }
        if (t == RT.Rug)
        {
            c.DrawRect(new Rect2(p + new Vector2(s * 0.1f, 0), new Vector2(s * 0.8f, s + 0.5f)), Palette.Hex(0x8a2a22));
            c.DrawLine(p + new Vector2(s * 0.18f, 0), p + new Vector2(s * 0.18f, s), Palette.Gold, 1.5f);
            c.DrawLine(p + new Vector2(s * 0.82f, 0), p + new Vector2(s * 0.82f, s), Palette.Gold, 1.5f);
        }
    }

    private static void RoomBackWall(Control c, RoomPlan r, Vector2 o, float s)
    {
        if (r.Den)
        {
            DenBackWall(c, r, o, s);
            return;
        }
        // The back wall seen face on: plaster over a wooden skirting, under a dark beam.
        Color plaster = r.Kind switch { RKind.Hall => Palette.Hex(0xc8b898), RKind.Pagoda => Palette.Hex(0xd0c6ae), _ => Palette.Hex(0xd8cbb0) };
        var wallFace = new Rect2(o + new Vector2(s, -s * 0.6f), new Vector2((r.RW - 2) * s, s * 1.6f));
        c.DrawRect(wallFace, plaster);
        c.DrawRect(new Rect2(o + new Vector2(s, s * 0.75f), new Vector2((r.RW - 2) * s, s * 0.25f)), Palette.Hex(0x5a3a24));
        c.DrawRect(new Rect2(o + new Vector2(0, -s * 0.8f), new Vector2(r.RW * s, s * 0.25f)), Palette.Hex(0x3a2418));
        for (int x = 1; x < r.RW - 1; x++)
            if (x % 3 == 0)
                c.DrawLine(o + new Vector2(x * s, -s * 0.55f), o + new Vector2(x * s, s * 0.75f), Palette.Hex(0x5a3a24), 3f);
        c.DrawRect(wallFace, Ink, false, 1.5f);
        // Lattice windows, or the hall's banners; the pagoda's scroll behind its incense.
        for (int x = 2; x < r.RW - 2; x += 3)
        {
            Vector2 p = o + new Vector2(x * s + s * 0.15f, -s * 0.35f);
            if (r.Kind == RKind.Hall)
            {
                var banner = new[] { p, p + new Vector2(s * 0.7f, 0), p + new Vector2(s * 0.7f, s * 0.95f), p + new Vector2(s * 0.35f, s * 0.8f), p + new Vector2(0, s * 0.95f) };
                c.DrawColoredPolygon(banner, Palette.Hex(0x8a2a22));
                c.DrawPolyline(banner.Append(banner[0]).ToArray(), Ink, 1.2f, true);
                c.DrawCircle(p + new Vector2(s * 0.35f, s * 0.38f), s * 0.14f, Palette.Gold);
                continue;
            }
            var win = new Rect2(p, new Vector2(s * 0.7f, s * 0.6f));
            c.DrawRect(win, Palette.Hex(0xe8dcc0).Lerp(Palette.Hex(0xffe8b0), 0.3f));
            for (int k = 1; k < 3; k++)
            {
                c.DrawLine(win.Position + new Vector2(win.Size.X * k / 3f, 0), win.Position + new Vector2(win.Size.X * k / 3f, win.Size.Y), Palette.Hex(0x4a3020), 1.5f);
                c.DrawLine(win.Position + new Vector2(0, win.Size.Y * k / 3f), win.Position + new Vector2(win.Size.X, win.Size.Y * k / 3f), Palette.Hex(0x4a3020), 1.5f);
            }
            c.DrawRect(win, Ink, false, 1.5f);
        }
        if (r.Kind == RKind.Pagoda)
        {
            // A hanging scroll behind the incense, one character on it.
            Vector2 p = o + new Vector2(4 * s + s * 0.2f, -s * 0.45f);
            var scroll = new Rect2(p, new Vector2(s * 0.6f, s * 1.05f));
            c.DrawRect(scroll, Palette.Parchment);
            c.DrawRect(scroll, Ink, false, 1.2f);
            c.DrawLine(p + new Vector2(-s * 0.06f, 0), p + new Vector2(s * 0.66f, 0), Palette.Hex(0x3a2418), 3f);
            Vector2 m = p + new Vector2(s * 0.3f, s * 0.5f);
            c.DrawLine(m + new Vector2(-s * 0.15f, -s * 0.2f), m + new Vector2(s * 0.15f, -s * 0.2f), Ink, 2f);
            c.DrawLine(m + new Vector2(0, -s * 0.3f), m + new Vector2(0, s * 0.25f), Ink, 2f);
            c.DrawLine(m + new Vector2(-s * 0.12f, s * 0.25f), m + new Vector2(s * 0.12f, s * 0.05f), Ink, 2f);
        }
    }

    private void RoomThing(Control c, RoomPlan r, RT t, Vector2 p, float s, int x, int y)
    {
        Vector2 mid = p + new Vector2(s / 2f, s / 2f), foot = p + new Vector2(s / 2f, s * 0.92f);
        uint h = Hash(x + 977, y + 331);
        if (t is RT.Wall || t >= RT.Soil || r.Den && t is RT.Mat or RT.Pillar)
        {
            AbodeThing(c, r, t, p, s, x, y); // PlaceScene.Abode.cs
            return;
        }
        switch (t)
        {
            case RT.Counter:
            {
                c.DrawRect(new Rect2(p + new Vector2(0, s * 0.3f), new Vector2(s + 0.5f, s * 0.65f)), Palette.Hex(0x6a4a30));
                c.DrawRect(new Rect2(p + new Vector2(0, s * 0.1f), new Vector2(s + 0.5f, s * 0.25f)), Palette.Hex(0x8a6440));
                c.DrawLine(p + new Vector2(0, s * 0.1f), p + new Vector2(s, s * 0.1f), Ink, 1.5f);
                c.DrawLine(p + new Vector2(0, s * 0.95f), p + new Vector2(s, s * 0.95f), Ink, 1.5f);
                if (TileOf(r, new Vector2I(x - 1, y)) != RT.Counter)
                    c.DrawLine(p + new Vector2(0, s * 0.1f), p + new Vector2(0, s * 0.95f), Ink, 1.5f);
                if (TileOf(r, new Vector2I(x + 1, y)) != RT.Counter)
                    c.DrawLine(p + new Vector2(s, s * 0.1f), p + new Vector2(s, s * 0.95f), Ink, 1.5f);
                if ((h & 3) == 0)
                    c.DrawCircle(p + new Vector2(s * 0.5f, s * 0.15f), s * 0.1f, Palette.Hex(0x9ac060));
                else if ((h & 3) == 1)
                {
                    var slip = new Rect2(p + new Vector2(s * 0.3f, s * 0.04f), new Vector2(s * 0.4f, s * 0.14f));
                    c.DrawRect(slip, Palette.Parchment);
                    c.DrawRect(slip, Ink, false, 1f);
                }
                break;
            }
            case RT.Shelf:
            {
                var body = new Rect2(p + new Vector2(s * 0.04f, -s * 0.55f), new Vector2(s * 0.92f, s * 1.4f));
                c.DrawRect(body, Palette.Hex(0x4a3020));
                Color[] wares = r.Kind == RKind.Pagoda || r.Kind == RKind.Abode && ZoneAt(r, new Vector2I(x, y)) is (int)AbodeRoom.TalismanStudy or (int)AbodeRoom.FormationRoom
                    ? new[] { Palette.Parchment, Palette.Hex(0xc8b890), Palette.Hex(0xd8cbb0) }
                    : new[] { Palette.Hex(0xa8322c), Palette.Hex(0x2f6a8a), Palette.Hex(0xc8962c), Palette.Hex(0x9ac060), Palette.Hex(0xd8d0bc) };
                for (int k = 0; k < 3; k++)
                {
                    float sy = body.Position.Y + s * (0.42f + 0.44f * k);
                    c.DrawLine(new Vector2(body.Position.X, sy), new Vector2(body.End.X, sy), Palette.Hex(0x6a4a30), 2f);
                    for (int m = 0; m < 3; m++)
                    {
                        Color w = wares[(int)((h >> (k * 3 + m)) % (uint)wares.Length)];
                        var jar = new Rect2(new Vector2(body.Position.X + s * (0.1f + 0.28f * m), sy - s * 0.28f), new Vector2(s * 0.2f, s * 0.26f));
                        c.DrawRect(jar, w);
                        c.DrawRect(jar, Ink, false, 1f);
                    }
                }
                c.DrawRect(body, Ink, false, 1.5f);
                break;
            }
            case RT.Bed:
            {
                var frame = new Rect2(p + new Vector2(s * 0.1f, -s * 0.2f), new Vector2(s * 0.8f, s * 1.1f));
                c.DrawRect(frame, Palette.Hex(0x5a3a24));
                c.DrawRect(new Rect2(frame.Position + new Vector2(s * 0.06f, s * 0.38f), new Vector2(s * 0.68f, s * 0.66f)), (h & 1) == 0 ? Palette.Hex(0x8a3a2c) : Palette.Hex(0x3e4a5a));
                var pillow = new Rect2(frame.Position + new Vector2(s * 0.14f, s * 0.08f), new Vector2(s * 0.52f, s * 0.24f));
                c.DrawRect(pillow, Palette.Parchment);
                c.DrawRect(pillow, Ink, false, 1f);
                c.DrawRect(frame, Ink, false, 1.5f);
                break;
            }
            case RT.Table:
            case RT.Desk:
            {
                c.DrawCircle(foot + new Vector2(s * 0.05f, -s * 0.05f), s * 0.36f, new Color(0, 0, 0, 0.2f));
                var board = new Rect2(p + new Vector2(s * 0.08f, s * 0.2f), new Vector2(s * 0.84f, s * 0.55f));
                c.DrawRect(new Rect2(board.Position + new Vector2(s * 0.06f, board.Size.Y), new Vector2(s * 0.08f, s * 0.2f)), Palette.Hex(0x4a3020));
                c.DrawRect(new Rect2(board.End - new Vector2(s * 0.14f, 0), new Vector2(s * 0.08f, s * 0.2f)), Palette.Hex(0x4a3020));
                c.DrawRect(board, Palette.Hex(0x7a5434));
                c.DrawRect(board, Ink, false, 1.5f);
                if (t == RT.Table)
                {
                    Vector2 cc = board.GetCenter();
                    c.DrawCircle(cc + new Vector2(-s * 0.12f, 0), s * 0.12f, Palette.Hex(0x3e5f4a));
                    c.DrawCircle(cc + new Vector2(s * 0.18f, -s * 0.05f), s * 0.06f, Palette.Parchment);
                    c.DrawCircle(cc + new Vector2(s * 0.2f, s * 0.12f), s * 0.06f, Palette.Parchment);
                    float steam = (time * 0.5f) % 1f;
                    c.DrawCircle(cc + new Vector2(-s * 0.12f, -s * (0.2f + 0.4f * steam)), s * 0.04f, new Color(1, 1, 1, 0.4f * (1 - steam)));
                }
                else
                {
                    var book = new Rect2(board.Position + new Vector2(s * 0.12f, s * 0.1f), new Vector2(s * 0.4f, s * 0.3f));
                    c.DrawRect(book, Palette.Parchment);
                    c.DrawRect(book, Ink, false, 1f);
                    c.DrawLine(board.Position + new Vector2(s * 0.62f, s * 0.12f), board.Position + new Vector2(s * 0.72f, s * 0.42f), Ink, 2f);
                    c.DrawCircle(board.Position + new Vector2(s * 0.66f, s * 0.42f), s * 0.05f, Palette.Gold);
                }
                break;
            }
            case RT.Dais:
            case RT.Seat:
            {
                c.DrawRect(new Rect2(p, new Vector2(s + 0.5f, s + 0.5f)), Palette.Hex(0x6a2a22));
                if (TileOf(r, new Vector2I(x, y + 1)) is not (RT.Dais or RT.Seat))
                {
                    c.DrawRect(new Rect2(p + new Vector2(0, s * 0.82f), new Vector2(s + 0.5f, s * 0.18f)), Palette.Hex(0x4a1a14));
                    c.DrawLine(p + new Vector2(0, s * 0.82f), p + new Vector2(s, s * 0.82f), Palette.Gold, 1.5f);
                }
                if (TileOf(r, new Vector2I(x - 1, y)) is not (RT.Dais or RT.Seat))
                    c.DrawLine(p, p + new Vector2(0, s), Ink, 2f);
                if (TileOf(r, new Vector2I(x + 1, y)) is not (RT.Dais or RT.Seat))
                    c.DrawLine(p + new Vector2(s, 0), p + new Vector2(s, s), Ink, 2f);
                if (t == RT.Seat)
                {
                    // The seat of the hall's master: a high-backed chair.
                    var back = new Rect2(p + new Vector2(s * 0.15f, -s * 0.55f), new Vector2(s * 0.7f, s * 0.75f));
                    c.DrawRect(back, Palette.Hex(0x3a2418));
                    c.DrawRect(back, Palette.Gold, false, 1.5f);
                    var seat = new Rect2(p + new Vector2(s * 0.1f, s * 0.2f), new Vector2(s * 0.8f, s * 0.45f));
                    c.DrawRect(seat, Palette.Hex(0x5a2a1a));
                    c.DrawRect(seat, Ink, false, 1.5f);
                }
                break;
            }
            case RT.Pillar:
            {
                c.DrawCircle(foot, s * 0.3f, new Color(0, 0, 0, 0.25f));
                c.DrawRect(new Rect2(p + new Vector2(s * 0.18f, s * 0.7f), new Vector2(s * 0.64f, s * 0.22f)), Palette.Hex(0x8a8478));
                var col = new Rect2(p + new Vector2(s * 0.28f, -s * 0.9f), new Vector2(s * 0.44f, s * 1.8f));
                c.DrawRect(col, r.Kind == RKind.Pagoda ? Palette.Hex(0x2f5a5a) : Palette.Hex(0x8a2a22));
                c.DrawLine(col.Position + new Vector2(0, s * 0.25f), col.Position + new Vector2(col.Size.X, s * 0.25f), Palette.Gold, 2f);
                c.DrawRect(col, Ink, false, 1.5f);
                break;
            }
            case RT.Plant:
            {
                var pot = new[] { foot + new Vector2(-s * 0.2f, -s * 0.3f), foot + new Vector2(s * 0.2f, -s * 0.3f), foot + new Vector2(s * 0.14f, 0), foot + new Vector2(-s * 0.14f, 0) };
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 b = foot + new Vector2(k * s * 0.08f, -s * 0.3f);
                    var leaf = new[] { b, b + new Vector2(k * s * 0.25f - s * 0.06f, -s * 0.5f), b + new Vector2(k * s * 0.25f + s * 0.06f, -s * 0.48f) };
                    c.DrawColoredPolygon(leaf, Palette.Hex(0x3e6630));
                    c.DrawPolyline(leaf.Append(leaf[0]).ToArray(), Ink, 1f, true);
                }
                c.DrawColoredPolygon(pot, Palette.Hex(0x3e5f7a));
                c.DrawPolyline(pot.Append(pot[0]).ToArray(), Ink, 1.2f, true);
                break;
            }
            case RT.Chest:
            {
                var box = new Rect2(p + new Vector2(s * 0.12f, s * 0.3f), new Vector2(s * 0.76f, s * 0.6f));
                c.DrawRect(box, Palette.Hex(0x5a3a24));
                c.DrawRect(new Rect2(box.Position, new Vector2(box.Size.X, s * 0.2f)), Palette.Hex(0x6a4a30));
                c.DrawRect(box, Ink, false, 1.5f);
                c.DrawRect(new Rect2(box.Position + new Vector2(box.Size.X / 2f - s * 0.06f, s * 0.14f), new Vector2(s * 0.12f, s * 0.14f)), Palette.Gold);
                break;
            }
            case RT.Mat:
            {
                float pulse = 0.5f + 0.5f * MathF.Sin(time * 1.4f);
                c.DrawSetTransform(mid + new Vector2(0, s * 0.1f), 0, new Vector2(1, 0.6f));
                c.DrawCircle(Vector2.Zero, s * (0.62f + 0.06f * pulse), new Color(Palette.Hex(0x8fd0c0), 0.16f));
                c.DrawCircle(Vector2.Zero, s * 0.44f, Ink);
                c.DrawCircle(Vector2.Zero, s * 0.41f, Palette.Hex(0xa8322c));
                c.DrawArc(Vector2.Zero, s * 0.3f, 0, MathF.Tau, 24, Palette.Gold, 1.5f, true);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                break;
            }
            case RT.Altar:
            {
                var table = new Rect2(p + new Vector2(s * 0.05f, s * 0.35f), new Vector2(s * 0.9f, s * 0.5f));
                c.DrawRect(table, Palette.Hex(0x3a2418));
                c.DrawRect(table, Ink, false, 1.5f);
                Vector2 burner = table.Position + new Vector2(s * 0.45f, s * 0.05f);
                c.DrawCircle(burner, s * 0.15f, Palette.Hex(0x8a6a30));
                c.DrawArc(burner, s * 0.15f, 0, MathF.Tau, 16, Ink, 1.2f, true);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 stick = burner + new Vector2(k * s * 0.06f, -s * 0.05f);
                    c.DrawLine(stick, stick + new Vector2(0, -s * 0.3f), Palette.Hex(0x8a3a2c), 1.5f);
                    float q = (time * 0.35f + k * 0.3f + 1f) % 1f;
                    Vector2 smoke = stick + new Vector2(MathF.Sin(time * 2f + k) * s * 0.08f, -s * (0.35f + q * 0.9f));
                    c.DrawCircle(smoke, s * (0.03f + q * 0.05f), new Color(Palette.Hex(0xd8d0c8), 0.5f * (1 - q)));
                }
                break;
            }
        }
    }
}
