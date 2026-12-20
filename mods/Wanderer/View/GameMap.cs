using System.Runtime.CompilerServices;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian;
using Wanderer.Core;
using GameScreen = SandboxCultivation.Ui.GameScreen;
using MapLand = SandboxCultivation.Ui.Widgets.MapLand;
using MapView = SandboxCultivation.Ui.Widgets.MapView;

namespace Wanderer.View;

/// <summary>
/// Puts the new map inside the game's own Map tab. The game's map keeps everything it does (its panel, search,
/// lenses, clicks, travel); Wanderer only changes how it looks: the land under it is streamed in detail, with trees,
/// peaks and life on it, and the places, roads and you are drawn anew from the same game data. A button in the
/// map's corner switches back to the game's old map at any time.
/// </summary>
internal static class GameMap
{
    /// <summary>One game map's land, and Wanderer's picture of it.</summary>
    internal sealed class Layer
    {
        public required MapLand Land;
        public long Key;
        public long BuildingKey;
        public Atlas? Atlas;
        public ChunkStreamer? Streamer;
        public LifeLayer? Life;
        public Atlas? Pending;
        public bool BaseShown;
        public Button? Toggle;
        public Button? WalkButton;
        public Button? WideButton;
        public Button? Button3D;
    }

    private static readonly Dictionary<MapLand, Layer> layers = new();
    private static readonly AccessTools.FieldRef<MapView, MapLand> landOf = AccessTools.FieldRefAccess<MapView, MapLand>("land");
    private static readonly AccessTools.FieldRef<MapView, Vector2> panOf = AccessTools.FieldRefAccess<MapView, Vector2>("pan");
    private static readonly Action<MapView, float> setZoom = AccessTools.MethodDelegate<Action<MapView, float>>(AccessTools.PropertySetter(typeof(MapView), "Zoom"));
    private static readonly Action<MapView> clampPan = AccessTools.MethodDelegate<Action<MapView>>(AccessTools.Method(typeof(MapView), "ClampPan"));
    private static ulong lastRedraw;
    private static ulong lastTick;

    /// <summary>The game's own zoom limit, kept for the old map.</summary>
    public const float OldMaxZoom = 6f;

    /// <summary>True when the new map is chosen.</summary>
    public static bool Active => WandererMod.Instance.S.NewMap;

    public static void Install(Harmony harmony)
    {
        Patch(harmony, AccessTools.Method(typeof(MapLand), "Sync"), postfix: nameof(SyncPostfix));
        Patch(harmony, AccessTools.Method(typeof(MapLand), "_Draw"), prefix: nameof(LandDrawPrefix));
        Patch(harmony, AccessTools.Method(typeof(MapView), "SetZoom"), prefix: nameof(SetZoomPrefix));
        Patch(harmony, AccessTools.Method(typeof(MapView), "DrawMap"), prefix: nameof(DrawMapPrefix));
        Patch(harmony, AccessTools.Method(typeof(MapView), "Marker"), prefix: nameof(MarkerPrefix));
        Patch(harmony, AccessTools.Method(typeof(MapView), "_GuiInput"), prefix: nameof(GuiInputPrefix));
        Patch(harmony, AccessTools.Method(typeof(MapView), "PlayJourney"), prefix: nameof(PlayJourneyPrefix));
        Patch(harmony, AccessTools.Method(typeof(GameScreen), "_Input"), postfix: nameof(ScreenInputPostfix));
        RoadTime.Install(harmony);
        Events.Frame += Tick;
    }

    private static void Patch(Harmony harmony, System.Reflection.MethodBase? target, string? prefix = null, string? postfix = null)
    {
        if (target == null)
        {
            WandererMod.Instance.Log.Warn($"The game's map has changed: could not find a method for {prefix ?? postfix}. The new map may be incomplete.");
            return;
        }
        harmony.Patch(target,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(GameMap), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(GameMap), postfix));
    }

    /// <summary>The layer for a game map, if Wanderer has one ready to draw.</summary>
    internal static Layer? ReadyFor(MapView view)
    {
        if (!Active)
            return null;
        MapLand land = landOf(view);
        return layers.TryGetValue(land, out Layer? l) && l.Atlas != null && l.Streamer != null ? l : null;
    }

    internal static MapLand LandOf(MapView view) => landOf(view);
    internal static ref Vector2 PanOf(MapView view) => ref panOf(view);

    /// <summary>Screen pixels per map unit, as the game's map computes it.</summary>
    internal static float ScaleOf(MapView view) => Math.Min(view.Size.X, view.Size.Y) / 100f * view.Zoom;

    // --- Hooks ----------------------------------------------------------------------------------

    /// <summary>The game tells its land what it shows; Wanderer builds its own picture of the same.</summary>
    private static void SyncPostfix(MapLand __instance, World world, Plane plane, List<Region> regions, List<Location> places)
    {
        try
        {
            if (!layers.TryGetValue(__instance, out Layer? layer))
                layers[__instance] = layer = new Layer { Land = __instance };
            if (!Active)
                return;
            long key = HashCode.Combine(RuntimeHelpers.GetHashCode(world), world.Seed, plane, regions.Count, places.Count);
            if (key == layer.Key || key == layer.BuildingKey)
                return;
            layer.BuildingKey = key;
            int? realm = plane == Plane.Realm && regions.Count > 0 ? (int?)regions[0].RealmOf : null;
            var shown = new Shown(plane, realm, regions.ToList(), places.ToList());
            Func<Atlas> build = Atlas.Gather(world, m => WandererMod.Instance.Log.Warn(m), shown);
            Task.Run(() =>
            {
                try
                {
                    Atlas a = build();
                    layer.Pending = a;
                }
                catch (Exception e)
                {
                    WandererMod.Instance.Log.Error($"The new map could not be drawn: {e.Message}");
                }
            }).ContinueWith(_ => { if (layer.BuildingKey == key) layer.Key = key; });
        }
        catch (Exception e)
        {
            WandererMod.Instance.Log.Error($"New map: {e.Message}");
        }
    }

    /// <summary>Once Wanderer's land is ready, the game's flat one is not drawn under it: only the sea around it.</summary>
    private static bool LandDrawPrefix(MapLand __instance)
    {
        if (!Active || !layers.TryGetValue(__instance, out Layer? l) || l.Streamer is not { BaseReady: true } || l.Atlas == null)
            return true;
        __instance.DrawRect(new Rect2(-1000f, -1000f, 2100f, 2100f), Palette.Waters(l.Atlas.Land.Plane).Deep);
        return false;
    }

    /// <summary>The new map lets you come close enough to walk among the trees.</summary>
    private static bool SetZoomPrefix(MapView __instance, float zoom, Vector2? around)
    {
        if (ReadyFor(__instance) is not { } l)
            return true;
        float unit = Math.Min(__instance.Size.X, __instance.Size.Y) / 100f;
        float max = Math.Max(OldMaxZoom, WorldScale.MaxPpc / Math.Max(0.0001f, unit * l.Atlas!.Land.Cell));
        float z = Math.Clamp(zoom, 1f, max);
        float before = ScaleOf(__instance);
        if (before <= 0.0001f)
        {
            setZoom(__instance, z);
            return false;
        }
        Vector2 screen = around ?? __instance.Size / 2f;
        Vector2 at = (screen - __instance.Size / 2f) / before + panOf(__instance);
        setZoom(__instance, z);
        Vector2 now = (screen - __instance.Size / 2f) / ScaleOf(__instance) + panOf(__instance);
        panOf(__instance) += at - now;
        clampPan(__instance);
        __instance.QueueRedraw();
        return false;
    }

    private static bool DrawMapPrefix(MapView __instance)
    {
        if (Wanderer.View3D.Map3D.Showing(__instance))
            return false;
        if (ReadyFor(__instance) is not { } l)
            return true;
        try
        {
            return !MapDrawer.Draw(__instance, l);
        }
        catch (Exception e)
        {
            WandererMod.Instance.Log.Error($"New map: {e.Message}. Showing the old map.");
            WandererMod.Instance.S.NewMap = false;
            return true;
        }
    }

    /// <summary>You, wherever the game marks you (also while travelling): a cultivator, not a dot.</summary>
    private static bool MarkerPrefix(MapView __instance, Vector2 at)
    {
        if (Wanderer.View3D.Map3D.Showing(__instance))
            return false;
        if (ReadyFor(__instance) is not { } l || Game.World?.Player is not { } player)
            return true;
        float ppc = ScaleOf(__instance) * l.Atlas!.Land.Cell;
        float tall = WorldScale.OnScreen(WorldScale.Person, ppc, 26);
        MapIcons.Cultivator(__instance, at + new Vector2(0, tall * 0.3f), tall, Now, MapIcons.LookOf(player));
        return false;
    }

    /// <summary>While walking, the right mouse button is yours to walk with.</summary>
    private static bool GuiInputPrefix(MapView __instance, InputEvent @event)
    {
        try
        {
            if (!Active || Wanderer.View3D.Map3D.Showing(__instance))
                return true;
            return !(People.GuiInput(__instance, @event) || Walker.GuiInput(__instance, @event));
        }
        catch (Exception e)
        {
            WandererMod.Instance.Log.Error($"Walking: {e.Message}");
            return true;
        }
    }

    /// <summary>
    /// The screen sees every key first; while you walk, your walking keys stop there, before any of the game's
    /// shortcuts (S would otherwise cultivate ten years).
    /// </summary>
    private static void ScreenInputPostfix(GameScreen __instance, InputEvent e)
    {
        try
        {
            // Walking, your keys are the walker's first (T or E to act); the 3D map's keys after.
            if (Active && Walker.On && e is InputEventKey kw && Walker.OnKey(kw))
                __instance.GetViewport().SetInputAsHandled();
            else if (Active && e is InputEventKey k3 && Wanderer.View3D.Map3D.OnKey(k3))
                __instance.GetViewport().SetInputAsHandled();
            else if (Active && e is InputEventKey k && Walker.OnKey(k))
                __instance.GetViewport().SetInputAsHandled();
        }
        catch (Exception ex)
        {
            WandererMod.Instance.Log.Error($"Walking keys: {ex.Message}");
        }
    }

    /// <summary>When you walked into a place and entered it, you are there already: no journey to play.</summary>
    private static bool PlayJourneyPrefix() => !(Active && Walker.On);

    internal static float Now => (float)(Time.GetTicksMsec() % 3_600_000) / 1000f;

    // --- Every frame ----------------------------------------------------------------------------

    private static void Tick()
    {
        ulong nowMs = Time.GetTicksMsec();
        float dt = lastTick == 0 ? 0f : (nowMs - lastTick) / 1000f;
        lastTick = nowMs;
        List<MapLand>? gone = null;
        MapView? shownMap = null;
        foreach (var (land, l) in layers)
        {
            if (!GodotObject.IsInstanceValid(land))
            {
                (gone ??= new()).Add(land);
                continue;
            }
            if (land.GetParent() is not MapView view)
                continue;
            EnsureToggle(view, l);
            if (view.IsVisibleInTree())
                shownMap = view;
            if (!Active)
            {
                if (Walker.On)
                    Walker.Stop();
                if (l.Streamer != null)
                    Drop(l);
                continue;
            }
            if (l.Pending is { } fresh)
            {
                l.Pending = null;
                DisposeView(l);
                l.Atlas = fresh;
                l.Streamer = new ChunkStreamer(fresh) { OnError = m => WandererMod.Instance.Log.Warn(m) };
                land.AddChild(l.Streamer.Root);
                l.Life = new LifeLayer(fresh, l.Streamer.Above);
                view.QueueRedraw();
            }
            // The 3D map, when chosen, stands in for the whole 2D drawing.
            if (Wanderer.View3D.Map3D.On && l.Atlas != null)
            {
                if (view.IsVisibleInTree())
                {
                    land.Visible = false;
                    try
                    {
                        // You walk the 3D land too: the walker keeps the game's rules (pace, the road's months,
                        // meetings, places); the 3D map draws you and says what blocks you.
                        if (Walker.On)
                            Walker.Update(view, l, dt);
                        Wanderer.View3D.Map3D.Update(view, l.Atlas, dt);
                    }
                    catch (Exception e)
                    {
                        WandererMod.Instance.Log.Error($"3D map: {e}");
                        WandererMod.Instance.S.Map3D = false;
                    }
                }
                continue;
            }
            Wanderer.View3D.Map3D.Hide(view);
            if (l.Streamer == null || !view.IsVisibleInTree() || !land.Visible)
                continue;

            float s = land.Scale.X;
            if (s <= 0.0001f)
                continue;
            var rect = new Rect2(-land.Position / s, view.Size / s);
            float ppc = s * l.Atlas!.Land.Cell;
            try
            {
                Walker.Update(view, l, dt);
            }
            catch (Exception e)
            {
                WandererMod.Instance.Log.Error($"Walking: {e.Message}");
                Walker.Stop();
            }
            l.Streamer.Update(rect, ppc);
            l.Life?.Update(rect, ppc, Now);
            if (l.Streamer.BaseReady && !l.BaseShown)
            {
                l.BaseShown = true;
                land.QueueRedraw();
            }
            // The map's own drawing (you, the places' little motions) moves gently, about twenty times a second.
            ulong ms = Time.GetTicksMsec();
            if (ms - lastRedraw > 50)
            {
                lastRedraw = ms;
                view.QueueRedraw();
            }
        }
        FoldLeft(shownMap);
        if (gone != null)
            foreach (MapLand land in gone)
            {
                Drop(layers[land]);
                layers.Remove(land);
            }
    }

    /// <summary>Lets go of the picture but remembers what it was of.</summary>
    private static void DisposeView(Layer l)
    {
        l.Streamer?.Dispose();
        l.Streamer = null;
        l.Life = null;
        l.Atlas = null;
        l.BaseShown = false;
    }

    /// <summary>Lets go of everything; the picture is built again when the new map is next shown.</summary>
    private static void Drop(Layer l)
    {
        DisposeView(l);
        l.Pending = null;
        l.Key = 0;
        l.BuildingKey = 0;
        l.BaseShown = false;
        if (GodotObject.IsInstanceValid(l.Land))
            l.Land.QueueRedraw();
    }

    /// <summary>The "Old map" / "New map" button in the map's top-left corner.</summary>
    private static void EnsureToggle(MapView view, Layer l)
    {
        if (l.Toggle != null && GodotObject.IsInstanceValid(l.Toggle))
        {
            string text = Active ? "Old map" : "New map";
            if (l.Toggle.Text != text)
                l.Toggle.Text = text;
            EnsureWalkButton(view, l);
            return;
        }
        // A plain Button inside the game's screen takes the game's own theme.
        l.Toggle = new Button
        {
            Name = "WandererToggle",
            Text = Active ? "Old map" : "New map",
            TooltipText = "Switch between Wanderer's detailed map and the game's own map",
            FocusMode = Control.FocusModeEnum.None,
            Position = new Vector2(8, 8),
        };
        l.Toggle.Pressed += () => Switch(view);
        view.AddChild(l.Toggle);
    }

    /// <summary>The "Walk" button beside it, on the new map.</summary>
    private static void EnsureWalkButton(MapView view, Layer l)
    {
        if (l.WalkButton == null || !GodotObject.IsInstanceValid(l.WalkButton))
        {
            l.WalkButton = new Button
            {
                Name = "WandererWalk",
                TooltipText = "Walk inside the place you are at, and out across the land: WASD, the arrow keys or a click (Shift to hurry). E talks, trades or acts on what is in front of you. The wild has beasts in it.",
                FocusMode = Control.FocusModeEnum.None,
            };
            l.WalkButton.Pressed += () =>
            {
                if (ReadyFor(view) is { } ready)
                    Walker.Toggle(view, ready);
            };
            view.AddChild(l.WalkButton);
        }
        EnsureWideButton(view, l);
        bool can = ReadyFor(view) is { } r && Walker.CanWalk(view, r);
        l.WalkButton.Visible = Active && (can || Walker.On);
        string text = Walker.On ? "Stop walking" : "Walk";
        if (l.WalkButton.Text != text)
            l.WalkButton.Text = text;
        // Under the "Old map" button: the game keeps its own buttons along the map's top edge.
        var pos = new Vector2(l.Toggle!.Position.X, l.Toggle.Position.Y + l.Toggle.Size.Y + 4f);
        if (l.WalkButton.Size.X < l.Toggle.Size.X)
            l.WalkButton.CustomMinimumSize = new Vector2(l.Toggle.Size.X, 0);
        if (l.WalkButton.Position != pos)
            l.WalkButton.Position = pos;
    }

    /// <summary>The game's screen a map is in.</summary>
    internal static GameScreen? ScreenOf(MapView view)
    {
        for (Node? n = view.GetParent(); n != null; n = n.GetParent())
            if (n is GameScreen g)
                return g;
        return null;
    }

    // --- A wider map: the left column folded away while the Map tab is open ------------------------

    private static readonly AccessTools.FieldRef<GameScreen, PanelContainer> leftPanelOf = AccessTools.FieldRefAccess<GameScreen, PanelContainer>("leftPanel");
    private static readonly Action<GameScreen> applyPanels = AccessTools.MethodDelegate<Action<GameScreen>>(AccessTools.Method(typeof(GameScreen), "ApplyPanels"));
    private static GameScreen? foldedOn;

    private static void EnsureWideButton(MapView view, Layer l)
    {
        if (l.WideButton == null || !GodotObject.IsInstanceValid(l.WideButton))
        {
            l.WideButton = new Button
            {
                Name = "WandererWide",
                TooltipText = "Fold the left column away while the map is open, for a wider map (the other tabs keep it)",
                FocusMode = Control.FocusModeEnum.None,
            };
            l.WideButton.Pressed += () =>
            {
                var s = WandererMod.Instance.S;
                s.WideMap = !s.WideMap;
                WandererMod.Instance.SaveSettings();
            };
            view.AddChild(l.WideButton);
        }
        l.WideButton.Visible = Active;
        string text = WandererMod.Instance.S.WideMap ? "▸ Status" : "◂ Status";
        if (l.WideButton.Text != text)
            l.WideButton.Text = text;
        Button above = l.WalkButton!.Visible ? l.WalkButton : l.Toggle!;
        var pos = new Vector2(l.Toggle!.Position.X, above.Position.Y + above.Size.Y + 4f);
        if (l.WideButton.Position != pos)
            l.WideButton.Position = pos;
        if (l.WideButton.CustomMinimumSize.X < l.Toggle.Size.X)
            l.WideButton.CustomMinimumSize = new Vector2(l.Toggle.Size.X, 0);
        Ensure3DButton(view, l);
    }

    /// <summary>The "3D map" / "2D map" button under the others.</summary>
    private static void Ensure3DButton(MapView view, Layer l)
    {
        if (l.Button3D == null || !GodotObject.IsInstanceValid(l.Button3D))
        {
            l.Button3D = new Button
            {
                Name = "Wanderer3D",
                TooltipText = "A first look at the map in 3D: the land around you, its places, trees and weather of light",
                FocusMode = Control.FocusModeEnum.None,
            };
            l.Button3D.Pressed += () =>
            {
                var s = WandererMod.Instance.S;
                s.Map3D = !s.Map3D;
                WandererMod.Instance.SaveSettings();
                if (!s.Map3D)
                {
                    Wanderer.View3D.Map3D.Hide(view);
                    LandOf(view).Visible = true;
                }
                view.QueueRedraw();
            };
            view.AddChild(l.Button3D);
        }
        l.Button3D.Visible = Active;
        string text = WandererMod.Instance.S.Map3D ? "2D map" : "3D map";
        if (l.Button3D.Text != text)
            l.Button3D.Text = text;
        var pos = new Vector2(l.Toggle!.Position.X, l.WideButton!.Position.Y + l.WideButton.Size.Y + 4f);
        if (l.Button3D.Position != pos)
            l.Button3D.Position = pos;
        if (l.Button3D.CustomMinimumSize.X < l.Toggle.Size.X)
            l.Button3D.CustomMinimumSize = new Vector2(l.Toggle.Size.X, 0);
    }

    /// <summary>Every frame: the left column is folded while the new map is on screen and you asked for it.</summary>
    private static void FoldLeft(MapView? shownMap)
    {
        GameScreen? screen = null;
        if (shownMap != null && Active && WandererMod.Instance.S.WideMap)
            for (Node? n = shownMap.GetParent(); n != null; n = n.GetParent())
                if (n is GameScreen g)
                {
                    screen = g;
                    break;
                }
        if (screen != null)
        {
            PanelContainer left = leftPanelOf(screen);
            if (left.Visible)
                left.Visible = false;
            foldedOn = screen;
        }
        else if (foldedOn != null)
        {
            // Give the column back as the game would show it (its own settings decide).
            if (GodotObject.IsInstanceValid(foldedOn))
                applyPanels(foldedOn);
            foldedOn = null;
        }
    }

    private static void Switch(MapView view)
    {
        var s = WandererMod.Instance.S;
        s.NewMap = !s.NewMap;
        WandererMod.Instance.SaveSettings();
        if (!s.NewMap)
            Walker.Stop();
        if (!s.NewMap && view.Zoom > OldMaxZoom)
            view.SetZoom(OldMaxZoom);
        view.QueueRedraw();
        LandOf(view).QueueRedraw();
    }

    /// <summary>Settings changed from the Meridian window.</summary>
    public static void Refresh()
    {
        foreach (var (land, l) in layers)
            if (GodotObject.IsInstanceValid(land) && land.GetParent() is MapView view)
            {
                if (!Active && view.Zoom > OldMaxZoom)
                    view.SetZoom(OldMaxZoom);
                view.QueueRedraw();
                land.QueueRedraw();
            }
    }
}
