using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using Wanderer.Core;
using MapView = SandboxCultivation.Ui.Widgets.MapView;

namespace Wanderer.View;

/// <summary>
/// Walking. Inside a place you walk its own ground (see <see cref="PlaceScene"/>): its streets and people, or
/// its wilds and beasts. Walk out of it and you are on the land, where you go where you like and the months pass
/// as you walk, as on the game's road (see <see cref="RoadTime"/>); walk into another place and enter it, which
/// is the game's own travel there, less the months you have walked already. You arrive at its edge, inside it.
/// </summary>
internal static class Walker
{
    private static readonly Action<MapView, int?> setSelected = AccessTools.MethodDelegate<Action<MapView, int?>>(AccessTools.PropertySetter(typeof(MapView), nameof(MapView.Selected)));
    private static readonly AccessTools.FieldRef<MapView, Action<int>?> activatedEvent = AccessTools.FieldRefAccess<MapView, Action<int>?>("LocationActivated");
    private static readonly AccessTools.FieldRef<SandboxCultivation.Ui.GameScreen, List<SandboxCultivation.Ui.Tabs.Tab>> tabsOf = AccessTools.FieldRefAccess<SandboxCultivation.Ui.GameScreen, List<SandboxCultivation.Ui.Tabs.Tab>>("tabs");

    /// <summary>Screen pixels per land cell while walking the land.</summary>
    private const float WalkPpc = 210f;

    public static bool On { get; private set; }

    /// <summary>Where you stand on the land, in map units.</summary>
    public static Vector2 Pos { get; private set; }

    public static bool Moving { get; private set; }
    public static int Face { get; private set; } = 1;
    public static float Phase { get; private set; }
    public static bool Flying { get; private set; }

    /// <summary>The place you are inside, if you are.</summary>
    public static PlaceScene? Scene { get; private set; }

    private static Vector2? target;

    // --- Hooks for the 3D map: it turns the keys to the camera, says what blocks you on its land, and sets the pace.

    /// <summary>Turns a key direction (screen up is -Y) into a map direction; the 3D map turns it by the camera.</summary>
    public static Func<Vector2, Vector2>? Turn;

    /// <summary>What stands in your way on the land as drawn, in place of the 2D props (the 3D map's trunks, cliffs, water).</summary>
    public static Func<Vector2, bool>? Blocked;

    /// <summary>The walking pace against the 2D map's (in 3D, where you are drawn life size, a person's pace).</summary>
    public static float Pace = 1f;

    /// <summary>Where you are walking to, if anywhere.</summary>
    public static Vector2? Target => target;

    /// <summary>The 3D map sends you somewhere on its land.</summary>
    public static void WalkToMap(Vector2 p) => WalkTo(p);
    private static Vector2? leftDown;
    private static bool following = true;
    private static int homeId = -1;
    private static int? near;
    private static bool atHome;
    private static MapView? viewOf;
    private static PanelContainer? hintBox;
    private static Label? hint;
    private static string hintFor = "";
    private static float hintRoom = -1f;
    private static Button? act, place, leave;
    private static Action? onAct;

    // --- Starting and stopping ---------------------------------------------------------------------

    public static bool CanWalk(MapView view, GameMap.Layer l) =>
        Game.World?.Player is { } p && l.Atlas!.ById.ContainsKey(p.LocationId);

    public static void Toggle(MapView view, GameMap.Layer l)
    {
        if (On)
            Stop();
        else
            Start(view, l);
    }

    private static void Start(MapView view, GameMap.Layer l)
    {
        World? world = Game.World;
        if (world?.Player is not { } player || !l.Atlas!.ById.TryGetValue(player.LocationId, out Place? here))
            return;
        On = true;
        viewOf = view;
        homeId = player.LocationId;
        RoadTime.Watch(world);
        RoadTime.Reset();
        Pos = Gate(here, l.Atlas.Land.Cell);
        target = null;
        following = true;
        near = null;
        float unit = Math.Min(view.Size.X, view.Size.Y) / 100f;
        view.SetZoom(WalkPpc / Math.Max(0.0001f, unit * l.Atlas.Land.Cell));
        GameMap.PanOf(view) = Pos;
        // You begin inside the place you are at, where the game has you.
        EnterScene(view, world, player, arriving: false);
        view.QueueRedraw();
    }

    public static void Stop()
    {
        On = false;
        Moving = false;
        target = null;
        near = null;
        RoadTime.Reset();
        Scene?.Close();
        Scene = null;
        if (hintBox != null && GodotObject.IsInstanceValid(hintBox))
            hintBox.Visible = false;
        if (viewOf != null && GodotObject.IsInstanceValid(viewOf))
            viewOf.QueueRedraw();
    }

    /// <summary>Just outside a place's gate, where you stand when you walk out of it.</summary>
    private static Vector2 Gate(Place p, float cell)
    {
        float size = WorldScale.PlaceSize(p.Type) * cell;
        return p.P + new Vector2(size * 0.42f, size * 0.46f);
    }

    private static void EnterScene(MapView view, World world, Character player, bool arriving)
    {
        Scene?.Close();
        Scene = PlaceScene.Open(view, world, world.LocationOf(player), player, arriving);
        target = null;
        Moving = false;
        if (hintBox != null && GodotObject.IsInstanceValid(hintBox))
            hintBox.MoveToFront();
    }

    private static void LeaveScene(Atlas atlas, Character player)
    {
        Scene?.Close();
        Scene = null;
        if (atlas.ById.TryGetValue(player.LocationId, out Place? here))
            Pos = Gate(here, atlas.Land.Cell);
        following = true;
        near = null;
        if (viewOf != null && GodotObject.IsInstanceValid(viewOf))
        {
            GameMap.PanOf(viewOf) = Pos;
            viewOf.QueueRedraw();
        }
    }

    // --- Input ---------------------------------------------------------------------------------

    /// <summary>On the land: a left click on it walks you there; the right button too (hold it to keep going).</summary>
    public static bool GuiInput(MapView view, InputEvent e)
    {
        if (!On || view != viewOf || Scene != null)
            return false;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right } mb)
        {
            if (mb.Pressed)
                WalkTo(ToMap(view, mb.Position));
            view.AcceptEvent();
            return true;
        }
        if (e is InputEventMouseMotion mm && (mm.ButtonMask & MouseButtonMask.Right) != 0)
        {
            WalkTo(ToMap(view, mm.Position));
            view.AcceptEvent();
            return true;
        }
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } lb)
        {
            if (lb.Pressed)
                leftDown = lb.Position;
            else if (leftDown is { } from && from.DistanceTo(lb.Position) < 5f)
            {
                WalkTo(ToMap(view, lb.Position));
                leftDown = null;
            }
            return false;
        }
        if (e is InputEventMouseMotion lm && (lm.ButtonMask & MouseButtonMask.Left) != 0
            && leftDown is { } start && start.DistanceTo(lm.Position) >= 5f)
            following = false;
        return false;
    }

    private static void WalkTo(Vector2 p)
    {
        target = p;
        following = true;
    }

    private static Vector2 ToMap(MapView view, Vector2 screen) =>
        (screen - view.Size / 2f) / GameMap.ScaleOf(view) + GameMap.PanOf(view);

    /// <summary>The walking keys reach you, not the game: the map is on screen and no text box has the keyboard.</summary>
    private static bool Typing(MapView view) =>
        view.IsVisibleInTree() && view.GetViewport()?.GuiGetFocusOwner() is not (LineEdit or TextEdit);

    /// <summary>
    /// A key press while walking: the walking keys are yours (the game must not act on them: S and D are its
    /// "Cultivate ten years" and "Contemplate" keys), and E or T does what the line below offers. Ctrl and Alt
    /// combinations, like Ctrl+S to save, still go to the game.
    /// </summary>
    public static bool OnKey(InputEventKey k)
    {
        if (!On || viewOf == null || !GodotObject.IsInstanceValid(viewOf) || !Typing(viewOf))
            return false;
        if (k.CtrlPressed || k.AltPressed || k.MetaPressed)
            return false;
        // An event of the game's is open, or it is passing time: its keys are its own.
        if (Game.World is not { } world || RoadTime.Busy(world, GameMap.ScreenOf(viewOf)))
            return false;
        if (k.Keycode is Key.T or Key.E)
        {
            bool offered = onAct != null && act != null && act.Visible;
            if (k.Pressed && !k.Echo && offered)
                onAct!();
            return offered || Scene != null;
        }
        return k.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
    }

    private static Vector2 Keys(MapView view)
    {
        if (!Typing(view))
            return Vector2.Zero;
        if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            return Vector2.Zero;
        var d = Vector2.Zero;
        if (Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.A)) d.X -= 1;
        if (Input.IsKeyPressed(Key.Right) || Input.IsKeyPressed(Key.D)) d.X += 1;
        if (Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.W)) d.Y -= 1;
        if (Input.IsKeyPressed(Key.Down) || Input.IsKeyPressed(Key.S)) d.Y += 1;
        if (d == Vector2.Zero)
            return d;
        d = d.Normalized();
        return Turn != null ? Turn(d) : d;
    }

    // --- Every frame ---------------------------------------------------------------------------

    public static void Update(MapView view, GameMap.Layer l, float dt)
    {
        if (!On || view != viewOf)
            return;
        World? world = Game.World;
        Character? player = world?.Player;
        Atlas atlas = l.Atlas!;
        if (world == null || player == null || !player.Alive || !atlas.ById.TryGetValue(player.LocationId, out Place? here))
        {
            Stop();
            return;
        }
        float cell = atlas.Land.Cell;
        life = l.Life;
        RoadTime.Watch(world);

        // The game is passing time or shows an event: everything waits for it, walking too.
        SandboxCultivation.Ui.GameScreen? screen = GameMap.ScreenOf(view);
        if (RoadTime.Busy(world, screen))
        {
            Moving = false;
            return;
        }

        // The game moved you (you travelled, or something carried you off): you are inside your new place.
        if (player.LocationId != homeId)
        {
            homeId = player.LocationId;
            RoadTime.Reset();
            Pos = Gate(here, cell);
            near = null;
            following = true;
            EnterScene(view, world, player, arriving: true);
        }

        if (Scene != null)
        {
            Scene.Update(world, player, dt, Typing(view));
            if (Scene.Left)
                LeaveScene(atlas, player);
            else
            {
                ShowHint(view, world, player);
                return;
            }
        }

        Flying = Exploration.Flies(world, player);
        double speed = Exploration.TravelSpeed(world, player);
        // The game's own pace (realm, movement arts, mounts, the season, and your legs: a broken one limps), slowed
        // by the ground under you as it is drawn: woods, slopes, sand and marsh are slow going, a road is quick.
        float cellsPerSec = Math.Clamp(1.4f * MathF.Sqrt((float)(speed / 5.0)), 0.35f, 5f) * (Flying ? 1.4f : Going(atlas, Pos)) * Pace;
        if (Input.IsKeyPressed(Key.Shift))
            cellsPerSec *= 2f;
        float step = cellsPerSec * cell * Math.Min(dt, 0.1f);

        Vector2 dir = Keys(view);
        if (dir != Vector2.Zero)
        {
            target = null;
            following = true;
        }
        else if (target is { } t)
        {
            Vector2 to = t - Pos;
            if (to.Length() <= step)
            {
                dir = Vector2.Zero;
                if (Passable(atlas, t))
                {
                    if (!atHome)
                        RoadTime.Walk(world, player, screen, Pos.DistanceTo(t));
                    Pos = t;
                }
                target = null;
            }
            else
                dir = to.Normalized();
        }

        Moving = false;
        if (dir != Vector2.Zero)
        {
            Vector2 next = Pos + dir * step;
            // Water stops you unless you fly, and so do the trunks, boulders and mountains drawn on the land;
            // slide along them rather than stick.
            if (!Flying && !Open(atlas, next))
            {
                // Round it: the nearest way to either side that is open (a shore or a rock is slid along).
                // Sent onto the rock itself, you stop at its foot.
                next = Pos;
                if (target is { } aim && aim.DistanceTo(Pos) < atlas.Land.Cell * 0.15f && !Open(atlas, aim))
                    target = null;
                else foreach (float turn in new[] { 0.5f, -0.5f, 1.0f, -1.0f, 1.45f, -1.45f })
                {
                    Vector2 q = Pos + dir.Rotated(turn) * step * MathF.Cos(turn * 0.5f);
                    if (Open(atlas, q))
                    {
                        next = q;
                        break;
                    }
                }
                if (next == Pos)
                    target = null;
            }
            Rect2 bounds = atlas.Land.Bounds;
            next = next.Clamp(bounds.Position, bounds.End);
            if (next != Pos)
            {
                Moving = true;
                if (Math.Abs(dir.X) > 0.15f)
                    Face = dir.X > 0 ? 1 : -1;
                Phase += step / (cell * WorldScale.Person) * 0.9f;
                // Out beyond your own place the road's months run, by the distance walked (hurrying saves none).
                if (!atHome)
                    RoadTime.Walk(world, player, screen, Pos.DistanceTo(next));
                Pos = next;
            }
        }

        // Walked into what travels the roads: the game's meeting with it.
        if (!atHome && Moving)
            RoadFolk.Meet(world, atlas, player, screen, Pos);

        // The view keeps you in sight.
        if (following)
        {
            Vector2 pan = GameMap.PanOf(view);
            Vector2 want = pan.Lerp(Pos, 1f - MathF.Exp(-dt * 7f));
            if (want.DistanceSquaredTo(pan) > 1e-10f)
            {
                GameMap.PanOf(view) = want;
                view.QueueRedraw();
            }
        }

        // Another place you have walked into: marked on the map (quietly: the map's panel stays as you left it).
        int? nowNear = Nearest(view, atlas, world, player.LocationId);
        if (nowNear != near)
        {
            near = nowNear;
            if (near is int id)
                setSelected(view, id);
            view.QueueRedraw();
        }
        atHome = Pos.DistanceTo(here.P) < Math.Max(WorldScale.PlaceSize(here.Type) * 0.8f, 0.35f) * cell;
        ShowHint(view, world, player);
    }

    private static bool Passable(Atlas atlas, Vector2 p) => atlas.Land.Sample(p.X, p.Y) >= 0f;

    // --- The props around you: what blocks, what slows, what stands in front ----------------------

    private static List<Props.Prop> nearProps = new();
    private static Vector2 nearAt = new(float.NaN, float.NaN);
    private static Atlas? nearAtlas;
    private static LifeLayer? life;

    /// <summary>The props about a point, as the land draws them (rebuilt as you move on).</summary>
    private static List<Props.Prop> PropsNear(Atlas atlas, Vector2 at)
    {
        float c = atlas.Land.Cell;
        if (ReferenceEquals(atlas, nearAtlas) && nearAt.DistanceTo(at) < c * 0.2f)
            return nearProps;
        float r = c * 1.2f;
        var rect = new Rect2(at - new Vector2(r, r), new Vector2(r * 2f, r * 2f));
        nearProps = Props.In(atlas.Shader, rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y, atlas.ClearingsIn(rect));
        nearAt = at;
        nearAtlas = atlas;
        return nearProps;
    }

    /// <summary>A prop's foot under a point (a walker's feet have some width too).</summary>
    private static bool InFoot(Atlas atlas, Vector2 q)
    {
        float rw = WorldScale.Person * atlas.Land.Cell * 0.12f;
        foreach (Props.Prop p in PropsNear(atlas, Pos))
        {
            Vector2 f = Props.Foot(p);
            if (f == Vector2.Zero)
                continue;
            Vector2 d = q - p.P;
            float ax = f.X + rw, ay = f.Y + rw * 0.5f;
            if (d.X * d.X / (ax * ax) + d.Y * d.Y / (ay * ay) < 1f)
                return true;
        }
        // The bushes, thorns and rocks the beasts live in.
        return life?.Blocks(q, rw) ?? false;
    }

    /// <summary>Can you stand at <paramref name="q"/>: on land, clear of trunks and rocks (stuck in one already, you may step out).</summary>
    private static bool Open(Atlas atlas, Vector2 q) => Blocked is { } b
        ? !b(q) || b(Pos)
        : Passable(atlas, q) && (!InFoot(atlas, q) || InFoot(atlas, Pos));

    /// <summary>How quickly the ground at your feet is walked, against open grass.</summary>
    private static float Going(Atlas atlas, Vector2 at)
    {
        float c = atlas.Land.Cell;
        foreach (Road road in atlas.Roads)
        {
            if (road.Sea || !road.Bounds.Grow(c * 0.2f).HasPoint(at))
                continue;
            for (int i = 0; i + 1 < road.Points.Length; i++)
            {
                Vector2 a = road.Points[i], d = road.Points[i + 1] - a;
                float t = d.LengthSquared() > 0 ? Math.Clamp((at - a).Dot(d) / d.LengthSquared(), 0f, 1f) : 0f;
                if ((at - (a + d * t)).LengthSquared() < c * c * 0.12f * 0.12f)
                    return 1.2f;
            }
        }
        float g = atlas.Shader.Dominant(at.X, at.Y) switch
        {
            Ground.Forest => 0.75f,
            Ground.Hills => 0.8f,
            Ground.Mountain => 0.55f,
            Ground.Snow => 0.6f,
            Ground.Desert => 0.75f,
            Ground.Marsh => 0.6f,
            Ground.Lake => 0.7f,
            Ground.Ash => 0.85f,
            Ground.Nether or Ground.Demon => 0.8f,
            _ => 1f,
        };
        g *= life?.Drag(at) ?? 1f;
        // Over a dune, a mound or through reeds: slower still.
        foreach (Props.Prop p in PropsNear(atlas, at))
            if (Props.Drag(p) < 1f && p.P.DistanceTo(at) < p.Size * 0.8f)
                g *= Props.Drag(p);
        return g;
    }

    private static int? Nearest(MapView view, Atlas atlas, World world, int hereId)
    {
        float cell = atlas.Land.Cell;
        int? best = null;
        float bestD = float.MaxValue;
        foreach (Place p in atlas.Places)
        {
            if (p.Id == hereId)
                continue;
            float reach = Math.Max(WorldScale.PlaceSize(p.Type) * 0.8f, 0.35f) * cell;
            float d = p.P.DistanceTo(Pos);
            if (d > reach || d >= bestD)
                continue;
            if (p.Id >= world.Map.Locations.Count || !view.Shown(world.Map.Get(p.Id)))
                continue;
            best = p.Id;
            bestD = d;
        }
        return best;
    }

    // --- The line at the foot of the map -----------------------------------------------------------

    /// <summary>
    /// The line at the foot of the map: what is here or ahead, with what you can do below it. The words wrap to
    /// the room the map has (it is narrow with the game's side panel open), and the buttons sit under them.
    /// </summary>
    private static void ShowHint(MapView view, World world, Character player)
    {
        if (hintBox == null || !GodotObject.IsInstanceValid(hintBox) || hintBox.GetParent() != view)
        {
            hintBox = new PanelContainer { Name = "WandererWalkHint", MouseFilter = Control.MouseFilterEnum.Stop };
            var column = new VBoxContainer();
            column.AddThemeConstantOverride("separation", 6);
            hint = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
            buttons.AddThemeConstantOverride("separation", 6);
            act = new Button { FocusMode = Control.FocusModeEnum.None };
            act.Pressed += () => onAct?.Invoke();
            place = new Button { Text = "The place  [F3]", FocusMode = Control.FocusModeEnum.None, TooltipText = "what you can do here: its people, market, requests and the rest (the Location tab)" };
            place.Pressed += () => ShowPlaceTab(view);
            leave = new Button { Text = "Out to the land", FocusMode = Control.FocusModeEnum.None, TooltipText = "walk out through the edge of the place, on to the land around it" };
            leave.Pressed += () => Scene?.WalkOut();
            buttons.AddChild(act);
            buttons.AddChild(place);
            buttons.AddChild(leave);
            column.AddChild(hint);
            column.AddChild(buttons);
            hintBox.AddChild(column);
            view.AddChild(hintBox);
            hintFor = "";
            hintRoom = -1f;
        }
        hintBox.Visible = true;

        string text;
        string? actText = null;
        onAct = null;
        bool inside = Scene != null;
        string home = world.LocationOf(player).Name;
        if (Scene != null)
        {
            text = Scene.Line(world, player);
            if (Scene.Ahead(world, player) is { } ahead)
            {
                actText = ahead.Text;
                onAct = ahead.Do;
            }
        }
        else if (near is int id)
        {
            // Another place: enter it by the game's own travel, less the months already walked.
            Location loc = world.Map.Get(id);
            string? why = Exploration.CannotTravel(world, player)
                ?? (!UpperRealm.SameWorld(world, loc, world.LocationOf(player)) ? "No road leads between the realms." : null);
            string danger = loc.IsSettlement ? "" : loc.Danger < 5 ? ", quiet" : $", danger {loc.Danger}";
            if (why != null)
                text = $"{loc.Name}{danger}. {why}";
            else
            {
                int months = Exploration.TravelMonths(world, player, id);
                string road = RoadTime.Credit > 0
                    ? months <= 0 ? "the months you have walked cover the road" : $"{PlayerActions.Duration(months)} more on the road"
                    : months <= 0 ? "in moments" : $"{PlayerActions.Duration(months)} on the road";
                text = $"{loc.Name}{danger}: {road} from {home}.";
                actText = "Enter  [E]";
                onAct = () =>
                {
                    if (viewOf != null && GodotObject.IsInstanceValid(viewOf))
                        activatedEvent(viewOf)?.Invoke(id); // as a double-click on the place: the game's own travel
                };
            }
        }
        else if (atHome)
        {
            text = $"{home}.";
            actText = "Go in  [E]";
            onAct = () =>
            {
                if (viewOf != null && GodotObject.IsInstanceValid(viewOf))
                {
                    RoadTime.Reset();
                    EnterScene(viewOf, world, player, arriving: true);
                }
            };
        }
        else
            text = $"{(Flying ? "On your sword" : "On foot")}, {RoadTime.Out(world, player)} out from {home}. Walk into a place to enter it.";

        act!.Visible = actText != null;
        if (actText != null && act.Text != actText)
            act.Text = actText;
        place!.Visible = inside;
        leave!.Visible = inside;

        // The words take the width they need, up to the room the map has; past that they wrap.
        float pad = hintBox.GetThemeStylebox("panel")?.GetMinimumSize().X ?? 0f;
        float room = Math.Max(80f, view.Size.X - 40f - pad);
        if (hint!.Text != text || hintFor != text || Math.Abs(room - hintRoom) > 0.5f)
        {
            hint.Text = text;
            hintFor = text;
            hintRoom = room;
            Font font = hint.GetThemeFont("font");
            int fs = hint.GetThemeFontSize("font_size");
            float want = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fs).X + 2f;
            hint.CustomMinimumSize = new Vector2(Math.Min(want, room), 0);
        }
        hintBox.ResetSize();
        Vector2 size = hintBox.GetCombinedMinimumSize();
        hintBox.Position = new Vector2((view.Size.X - size.X) / 2f, view.Size.Y - size.Y - 10f);
    }

    /// <summary>The game's Location tab: everything you can do where you are.</summary>
    internal static void ShowPlaceTab(MapView view)
    {
        if (GameMap.ScreenOf(view) is not { } screen)
            return;
        var tab = tabsOf(screen).FirstOrDefault(t => t is SandboxCultivation.Ui.Tabs.LocationTab);
        if (tab != null)
            screen.ShowTab(tab);
    }

    // --- Drawing -------------------------------------------------------------------------------

    /// <summary>You on the land, where you stand; and the spot you are walking to.</summary>
    public static void Draw(MapView v, Func<Vector2, Vector2> toScreen, float ppc, float time, Character player)
    {
        if (target is { } t)
        {
            Vector2 s = toScreen(t);
            float pulse = (time * 1.5f) % 1f;
            v.DrawSetTransform(s, 0, new Vector2(1, 0.45f));
            v.DrawArc(Vector2.Zero, 6f + 6f * pulse, 0, MathF.Tau, 24, new Color(Palette.Gold, 0.8f * (1 - pulse)), 2f, true);
            v.DrawArc(Vector2.Zero, 4f, 0, MathF.Tau, 16, new Color(Palette.Ink, 0.7f), 2.5f, true);
            v.DrawArc(Vector2.Zero, 4f, 0, MathF.Tau, 16, Palette.Gold, 1.2f, true);
            v.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        float tall = WorldScale.OnScreen(WorldScale.Person, ppc, 26);
        Vector2 feet = toScreen(Pos);
        MapIcons.Cultivator(v, feet, tall, time, MapIcons.LookOf(player), Moving ? Phase : -1f, Face, Flying);
        if (Flying || nearAtlas == null || Scene != null)
            return;
        // What stands in front of you is drawn again over you: you walk behind a tree, not over it.
        var me = new Rect2(feet - new Vector2(tall * 0.3f, tall), new Vector2(tall * 0.6f, tall));
        var mesh = new MeshData();
        foreach (Props.Prop p in nearProps)
        {
            if (p.P.Y <= Pos.Y)
                continue;
            Rect2 art = Props.Art(p);
            var onScreen = new Rect2(toScreen(p.P + art.Position), art.Size * ppc);
            if (onScreen.Intersects(me))
                Props.Draw(mesh, nearAtlas.Shader, p);
        }
        if (mesh.Empty)
        {
            if (life?.DrawInFront(v, toScreen, ppc / nearAtlas.Land.Cell, Pos, me) == true)
                Mark(v, feet, tall);
            return;
        }
        var tri = new Vector2[3];
        var col = new Color[3];
        for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int n = mesh.Indices[i + k];
                tri[k] = toScreen(mesh.Points[n]);
                col[k] = mesh.Colors[n];
            }
            v.DrawPolygon(tri, col);
        }
        life?.DrawInFront(v, toScreen, ppc / nearAtlas.Land.Cell, Pos, me);
        Mark(v, feet, tall);
    }

    /// <summary>Hidden behind a tree or a bush, you are still found: a small mark over your head.</summary>
    private static void Mark(MapView v, Vector2 feet, float tall)
    {
        Vector2 m = feet - new Vector2(0, tall * 1.12f);
        v.DrawColoredPolygon(new[] { m + new Vector2(-tall * 0.09f, -tall * 0.12f), m + new Vector2(tall * 0.09f, -tall * 0.12f), m }, Palette.Gold);
    }
}
