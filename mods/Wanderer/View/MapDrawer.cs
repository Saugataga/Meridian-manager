using System.Reflection;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using SandboxCultivation;
using SandboxCultivation.Ui;
using Wanderer.Core;
using GamePalette = SandboxCultivation.Ui.Palette;
using MapView = SandboxCultivation.Ui.Widgets.MapView;
using Palette = Wanderer.Core.Palette;

namespace Wanderer.View;

/// <summary>
/// The new map's drawing, in place of the game's MapView.DrawMap. It shows the same things from the same game
/// calls (which places, which roads, lenses, factions, formations, threats, marks, calamities, names, your route
/// and your journey), drawn over Wanderer's land: places at their true size, roads that wind, and you.
/// </summary>
internal static class MapDrawer
{
    private static readonly Type MV = typeof(MapView);
    private static readonly AccessTools.FieldRef<MapView, World?> worldOf = AccessTools.FieldRefAccess<MapView, World?>("world");
    private static readonly AccessTools.FieldRef<MapView, int?> hoveredOf = AccessTools.FieldRefAccess<MapView, int?>("hovered");
    private static readonly FieldInfo marksField = AccessTools.Field(MV, "marks");
    private static readonly FieldInfo journeyField = AccessTools.Field(MV, "journey");
    private static readonly Func<MapView, Plane> shownPlane = AccessTools.MethodDelegate<Func<MapView, Plane>>(AccessTools.PropertyGetter(MV, "ShownPlane"));
    private static readonly Func<MapView, Region, bool> shownRegion = AccessTools.MethodDelegate<Func<MapView, Region, bool>>(AccessTools.Method(MV, "ShownRegion"));
    private static readonly Func<MapView, Character, int> hereIdOf = AccessTools.MethodDelegate<Func<MapView, Character, int>>(AccessTools.Method(MV, "HereId"));
    private static readonly Func<MapView, Location, Color> lensColor = AccessTools.MethodDelegate<Func<MapView, Location, Color>>(AccessTools.Method(MV, "LensColor"));
    private static readonly Func<int, Color> factionColor = AccessTools.MethodDelegate<Func<int, Color>>(AccessTools.Method(MV, "FactionColor"));
    private static readonly Action<MapView, Font, Vector2, string, int, Color> label = AccessTools.MethodDelegate<Action<MapView, Font, Vector2, string, int, Color>>(AccessTools.Method(MV, "Label"));
    private static readonly Func<Font, Vector2, string, int, Rect2> labelRect = AccessTools.MethodDelegate<Func<Font, Vector2, string, int, Rect2>>(AccessTools.Method(MV, "LabelRect"));
    private static readonly Func<MapView, Location, HashSet<int>, int> labelPriority = AccessTools.MethodDelegate<Func<MapView, Location, HashSet<int>, int>>(AccessTools.Method(MV, "LabelPriority"));
    private static readonly Action<MapView> drawJourney = AccessTools.MethodDelegate<Action<MapView>>(AccessTools.Method(MV, "DrawJourney"));

    // The game's own map pieces (0.13.99), drawn at our places: the world's stirs (and the "while you were away"
    // replay), the life about each place, where your kin, friends and enemies are, and your abode as built.
    // Each is optional: should a later game drop one, the map goes on without it.
    private static readonly Action<MapView, HashSet<int>>? drawStirs = Optional<Action<MapView, HashSet<int>>>("DrawStirs");
    private static readonly Action<MapView, List<Location>, float>? drawAmbient = Optional<Action<MapView, List<Location>, float>>("DrawAmbient");
    private static readonly Func<MapView, Dictionary<int, int>>? folkOf = Optional<Func<MapView, Dictionary<int, int>>>("Folk");
    private static readonly Action<MapView, Vector2, float, int>? drawFolk = Optional<Action<MapView, Vector2, float, int>>("DrawFolk");
    private static readonly Action<MapView, Vector2, Abode>? drawAbode = Optional<Action<MapView, Vector2, Abode>>("DrawAbode");
    private static readonly List<Location> one = new(1);

    private static T? Optional<T>(string name) where T : Delegate
    {
        try
        {
            return AccessTools.Method(MV, name) is { } m ? AccessTools.MethodDelegate<T>(m) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static readonly Color Ink = new("07060a");

    /// <summary>Draws the map; false to let the game draw its own (when its squares are chosen).</summary>
    public static bool Draw(MapView v, GameMap.Layer layer)
    {
        World? world = worldOf(v);
        if (world == null || Prefs.Current.MapAsSquares)
            return false;
        Atlas atlas = layer.Atlas!;
        var map = world.Map;
        Character? player = world.Player;
        float scale = GameMap.ScaleOf(v);
        Vector2 pan = GameMap.PanOf(v), half = v.Size / 2f;
        Vector2 ToScreen(Vector2 p) => (p - pan) * scale + half;
        Vector2 At(Location l) => ToScreen(new Vector2((float)l.X, (float)l.Y));

        var regions = map.Regions.Where(r => shownRegion(v, r)).ToList();
        var places = map.Locations.Where(v.Shown).ToList();
        var shownIds = places.Select(l => l.Id).ToHashSet();

        // The land: the game's own node, which Wanderer's land lives inside, follows the view as before.
        var land = GameMap.LandOf(v);
        land.Visible = true;
        land.Sync(world, shownPlane(v), regions, places, scale);
        land.Position = half - pan * scale;
        land.Scale = new Vector2(scale, scale);

        float ppc = scale * atlas.Land.Cell;
        float time = GameMap.Now;
        float node = Math.Clamp(3.5f + v.Zoom * 1.5f, 4f, 11f);
        var screen = new Rect2(Vector2.Zero, v.Size);
        Font font = ThemeDB.FallbackFont;
        int hereId = player != null ? hereIdOf(v, player) : -1;
        int? selected = v.Selected;

        // Your road to the place you picked, as the game finds it.
        List<int> route = player != null && selected is int sel && sel != hereId ? Seas.RoadPath(world, player, hereId, sel) : new List<int>();
        route.Insert(0, hereId);

        DrawRoads(v, world, atlas, places, shownIds, route, ToScreen, screen, ppc);

        // Places, back to front.
        float SizeOf(Location l) => WorldScale.OnScreen(WorldScale.PlaceSize(l.Type), ppc, node * (l.Type is LocationType.City or LocationType.SectGate ? 2.6f : 2.2f));
        foreach (Location loc in places.OrderBy(l => l.Y))
        {
            Vector2 c = At(loc);
            float size = SizeOf(loc);
            if (!screen.Grow(size + 30).HasPoint(c))
                continue;
            DrawPlace(v, world, player, atlas, loc, c, size, selected, time);
        }

        // The people, where they are.
        People.Draw(v, world, places, ToScreen, screen, ppc, scale, atlas.Land.Cell, time,
            (at, text, color) => label(v, font, at, text, 13, color));

        // What travels the roads: the game's caravans, armies, beast tides and wandering experts.
        RoadFolk.Draw(v, world, atlas, player, ToScreen, screen, ppc, time,
            (at, text, color) => label(v, font, at, text, 12, color));

        // Life about the places (smoke over the towns, motes over the sects, birds over the wilds), as the game's map
        // draws it, sized to our places; then where your kin (jade), friends (blue) and enemies (red) are.
        Dictionary<int, int>? folk = folkOf?.Invoke(v);
        foreach (Location loc in places)
        {
            Vector2 c = At(loc);
            float size = SizeOf(loc);
            if (!screen.Grow(size + 40).HasPoint(c))
                continue;
            if (drawAmbient != null && !Walker.On)
            {
                one.Clear();
                one.Add(loc);
                drawAmbient(v, one, Math.Clamp(size * 0.42f, 5f, 40f));
            }
            if (folk != null && drawFolk != null && folk.TryGetValue(loc.Id, out int flags) && flags != 0)
                drawFolk(v, c, size * 0.5f, flags);
        }
        // What is stirring in the world: battles, tribulations, breakthroughs, beasts, as the game's map shows them
        // (and the replay of the years you were away).
        drawStirs?.Invoke(v, shownIds);

        // Your marks (home, chosen places) and calamities, beside the places.
        if (player != null && marksField.GetValue(v) is List<Waypoint> marks)
            foreach (Waypoint mark in marks)
            {
                if (!mark.OnMap || !Prefs.MarkShown(mark.Kind))
                    continue;
                Location l = map.Get(mark.LocationId);
                float size = SizeOf(l);
                if (!screen.Grow(size + 30).HasPoint(At(l)))
                    continue; // far off screen, where the polygon would be too large to draw
                Diamond(v, At(l) + new Vector2(size * 0.5f + 8f, -size * 0.45f - 4f), 6f, mark.Kind == "home" ? UiTheme.Jade : UiTheme.Gold);
            }
        if (world.Upheavals.Count > 0)
            foreach (var up in Calamities.Active(world))
            {
                Calamity(up.LocationId, 7f);
                foreach (int w in up.WitheredIds)
                    if (w != up.LocationId)
                        Calamity(w, 4f);
            }

        // Names: regions when far out, then places by the game's own order of importance, never overlapping.
        var taken = new List<Rect2>();
        bool Fits(Rect2 box) => !taken.Any(t => t.Intersects(box));
        bool hideNames = Prefs.Current.MapHideNames;
        if (v.Zoom < 1.6f && !hideNames)
            foreach (Region r in regions)
            {
                Vector2 at = ToScreen(new Vector2((float)r.X, (float)r.Y)) - new Vector2(0f, 11f * scale);
                Rect2 rect = labelRect(font, at, r.Name, 12);
                if (Fits(rect))
                {
                    taken.Add(rect);
                    label(v, font, at, r.Name, 12, new Color(0.75f, 0.7f, 0.8f));
                }
            }
        var marked = player != null && marksField.GetValue(v) is List<Waypoint> ms
            ? ms.Where(w => w.OnMap && Prefs.MarkShown(w.Kind)).Select(w => w.LocationId).ToHashSet()
            : new HashSet<int>();
        int fontSize = v.Zoom >= 3f ? (ppc > 120 ? 15 : 13) : 11;
        bool inRealm = shownPlane(v) == Plane.Realm;
        int? hovered = hoveredOf(v);
        foreach (Location loc in places.OrderBy(l => labelPriority(v, l, marked)))
        {
            if (hideNames && loc.Id != hovered && loc.Id != selected)
                continue;
            int prio = labelPriority(v, loc, marked);
            if (prio > 2 && MapView.OutsideRealmFilter(loc))
                continue;
            Vector2 c = At(loc);
            if (!screen.Grow(80).HasPoint(c))
                continue;
            string name = loc.Name;
            int colon = name.IndexOf(": ", StringComparison.Ordinal);
            if (inRealm && colon > 0)
                name = name[(colon + 2)..];
            float size = SizeOf(loc);
            Vector2 at = c + new Vector2(0f, size * 0.5f + fontSize + 4f);
            Rect2 rect = labelRect(font, at, name, fontSize);
            if (prio > 0 && !Fits(rect))
            {
                float w = font.GetStringSize(name, HorizontalAlignment.Left, -1f, fontSize).X / 2f + 6f;
                var tries = new[] { c - new Vector2(0f, size * 0.6f + 4f), c + new Vector2(size * 0.5f + w, 5f), c - new Vector2(size * 0.5f + w, -5f) };
                var found = tries.Select(p => (At: p, Box: labelRect(font, p, name, fontSize))).FirstOrDefault(x => Fits(x.Box));
                if (found.Box.Size != Vector2.Zero)
                    (at, rect) = found;
                else if (v.Zoom < 5.99f)
                    continue;
            }
            taken.Add(rect);
            Color col = loc.Id == hovered || loc.Id == selected ? UiTheme.Gold : marked.Contains(loc.Id) ? new Color("f0dca0") : UiTheme.Parchment;
            label(v, font, at, name, fontSize, col);
        }

        // You: walking, travelling (the game animates the journey; its marker is drawn as you), or standing at your place.
        if (Walker.On && player != null)
            Walker.Draw(v, ToScreen, ppc, time, player);
        else if (journeyField.GetValue(v) != null)
            drawJourney(v);
        else if (player != null && hereId >= 0)
        {
            Location here = map.Get(hereId);
            float size = SizeOf(here);
            float tall = WorldScale.OnScreen(WorldScale.Person, ppc, 26);
            MapIcons.Cultivator(v, At(here) + new Vector2(size * 0.42f + tall * 0.15f, size * 0.42f), tall, time, MapIcons.LookOf(player));
        }
        return true;

        void Calamity(int id, float r)
        {
            if (id < 0 || id >= map.Locations.Count || !shownIds.Contains(id))
                return;
            Location l = map.Get(id);
            float size = SizeOf(l);
            if (!screen.Grow(size + 30).HasPoint(At(l)))
                return;
            Vector2 p = At(l) + new Vector2(-size * 0.5f - 8f, -size * 0.5f - 8f);
            v.DrawColoredPolygon(new[] { p + new Vector2(0, -r - 2), p + new Vector2(r + 2, r + 1), p + new Vector2(-r - 2, r + 1) }, Ink);
            v.DrawColoredPolygon(new[] { p + new Vector2(0, -r), p + new Vector2(r, r - 0.5f), p + new Vector2(-r, r - 0.5f) }, GamePalette.Of(UiTheme.Blood));
            if (r >= 6f)
                v.DrawString(font, p + new Vector2(-2f, r - 2f), "!", HorizontalAlignment.Left, -1f, 10, Ink);
        }
    }

    // --- Roads ----------------------------------------------------------------------------------

    private static void DrawRoads(MapView v, World world, Atlas atlas, List<Location> places, HashSet<int> shownIds, List<int> route,
        Func<Vector2, Vector2> toScreen, Rect2 screen, float ppc)
    {
        var map = world.Map;
        float w = Math.Clamp(ppc * 0.03f, 1.6f, 7f);
        Color dirt = new("c2ad80"), edge = new(0.05f, 0.04f, 0.03f, 0.55f);
        var pts = new List<Vector2>(48);
        foreach (Location a in places)
            foreach (int to in a.Connections)
            {
                if (to <= a.Id || !shownIds.Contains(to))
                    continue;
                Location b = map.Get(to);
                int ia = route.IndexOf(a.Id), ib = route.IndexOf(to);
                bool onRoute = ia >= 0 && ib >= 0 && Math.Abs(ia - ib) == 1;

                pts.Clear();
                if (atlas.RoadBetween(a.Id, to) is { } road)
                    foreach (Vector2 p in road.Points)
                        pts.Add(toScreen(p));
                else
                {
                    pts.Add(toScreen(new Vector2((float)a.X, (float)a.Y)));
                    pts.Add(toScreen(new Vector2((float)b.X, (float)b.Y)));
                }
                if (!Bounds(pts).Grow(8).Intersects(screen))
                    continue;
                var arr = pts.ToArray();

                SeaWater water = Seas.Water(world, a, b);
                if (water != SeaWater.None)
                {
                    Color sea = GamePalette.Of(water == SeaWater.Open ? MapView.OpenWaterRoute : MapView.CoastalRoute);
                    if (onRoute)
                        Dashed(v, arr, UiTheme.Gold, 3f, 9f);
                    else
                        Dashed(v, arr, sea, water == SeaWater.Open ? 1.8f : 1.5f, water == SeaWater.Open ? 7f : 4f);
                    continue;
                }
                v.DrawPolyline(arr, edge, w + 2.5f, true);
                v.DrawPolyline(arr, onRoute ? UiTheme.Gold : dirt.Darkened(0.1f), w, true);
                if (w >= 4f && !onRoute)
                    v.DrawPolyline(arr, new Color(dirt.Lightened(0.25f), 0.5f), w * 0.35f, true); // the worn middle
                if (onRoute)
                    v.DrawPolyline(arr, new Color(UiTheme.Gold, 0.25f), w + 6f, true);
            }
    }

    private static Rect2 Bounds(List<Vector2> pts)
    {
        Vector2 min = pts[0], max = pts[0];
        foreach (Vector2 p in pts)
        {
            min = min.Min(p);
            max = max.Max(p);
        }
        return new Rect2(min, max - min);
    }

    private static void Dashed(CanvasItem ci, Vector2[] pts, Color color, float width, float dash)
    {
        float carry = 0f;
        bool on = true;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            Vector2 a = pts[i], d = pts[i + 1] - a;
            float len = d.Length();
            if (len < 0.01f)
                continue;
            Vector2 dir = d / len;
            float t = 0f;
            while (t < len)
            {
                float step = Math.Min(dash - carry, len - t);
                if (on)
                    ci.DrawLine(a + dir * t, a + dir * (t + step), color, width, true);
                t += step;
                carry += step;
                if (carry >= dash - 0.001f)
                {
                    carry = 0f;
                    on = !on;
                }
            }
        }
    }

    // --- Places ---------------------------------------------------------------------------------

    private static void DrawPlace(MapView v, World world, Character? player, Atlas atlas, Location loc, Vector2 c, float size, int? selected, float time)
    {
        Color lens = lensColor(v, loc);
        if (v.Tint == MapView.Lens.Kinds && loc.Type == LocationType.SecretRealm && !loc.IsOpen(world.Date))
            lens = lens.Darkened(0.5f);

        // Places outside the realm filter stay faint, as on the game's map.
        if (MapView.OutsideRealmFilter(loc) && loc.Id != selected)
        {
            float r = Math.Max(3f, size * 0.18f);
            v.DrawCircle(c, r + 1.5f, new Color(Ink, 0.5f));
            v.DrawCircle(c, r, new Color(lens, 0.45f));
            if (world.Abodes.ContainsKey(loc.Id))
                Seal(v, c + new Vector2(r, -r - 3));
            return;
        }

        // A lens other than "kinds" colours the ground under each place.
        if (v.Tint != MapView.Lens.Kinds)
        {
            v.DrawSetTransform(c + new Vector2(0, size * 0.2f), 0, new Vector2(1, 0.55f));
            v.DrawCircle(Vector2.Zero, size * 0.78f, new Color(lens, 0.5f));
            v.DrawArc(Vector2.Zero, size * 0.78f, 0, MathF.Tau, 40, new Color(lens.Lightened(0.3f), 0.9f), 2f, true);
            v.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // Grand formations and drained land: rings on the ground.
        if (world.GrandFormations.Count > 0 || world.DrainedLand.Count > 0)
        {
            foreach (var g in world.GrandFormations)
                if (g.Tiles.Contains(loc.Id))
                {
                    Ring(v, c, size * 0.75f, UiTheme.Gold);
                    if (g.EyeId == loc.Id && player != null && GrandFormations.SeesEye(world, player, g))
                        Ring(v, c, size * 0.88f, UiTheme.Gold);
                }
            if (GrandFormations.QiShift(world, loc) < 0.97)
                Ring(v, c, size * 0.66f, GamePalette.Of(new Color("7f9bb8")));
        }

        Place place = atlas.ById.TryGetValue(loc.Id, out Place? p) ? p
            : new Place(loc.Id, loc.Name, loc.Type, new Vector2((float)loc.X, (float)loc.Y), loc.RegionId, loc.Danger, loc.OwnerFactionId, loc.CultivatorCity);
        MapIcons.Draw(v, place, c, size, time);

        // Who holds it: their banner, in the faction's colour.
        if (loc.OwnerFactionId is int fid && world.Factions.TryGetValue(fid, out Faction? faction) && faction.Active)
            Banner(v, c + new Vector2(size * 0.42f, -size * 0.18f), Math.Max(12f, size * 0.42f), factionColor(fid), time + loc.Id);

        // Wild places: the realm of their danger, and how it compares to yours.
        if (loc.IsWild)
        {
            float b = Math.Clamp(size * 0.36f, 12f, 22f);
            Vector2 bp = c + new Vector2(size * 0.32f, size * 0.12f);
            if (MapView.RealmIcon(loc.Threat) is { } icon)
            {
                v.DrawRect(new Rect2(bp - new Vector2(1.5f, 1.5f), new Vector2(b + 3f, b + 3f)), Ink);
                v.DrawTextureRect(icon, new Rect2(bp, new Vector2(b, b)), false);
            }
            if (player != null)
            {
                int gap = (int)loc.Threat - (int)player.Realm;
                Color col = gap <= 0 ? UiTheme.Jade : gap == 1 ? UiTheme.Gold : UiTheme.Blood;
                Vector2 tp = c + new Vector2(-size * 0.45f - 4f, size * 0.2f);
                v.DrawCircle(tp, 5f, Ink);
                v.DrawCircle(tp, 3.6f, col);
                if (Prefs.Current.ColorblindMarkers || GamePalette.Colorblind)
                    v.DrawString(ThemeDB.FallbackFont, tp + new Vector2(-14f, 12f), gap <= 0 ? "ok" : gap == 1 ? "!" : "X", HorizontalAlignment.Left, -1f, 10, col);
            }
        }

        if (world.Abodes.TryGetValue(loc.Id, out Abode? abode))
        {
            // Your abode as the game draws it: a tier for each stage of its building.
            if (drawAbode != null)
                drawAbode(v, c + new Vector2(size * 0.3f, -size * 0.55f - 12f), abode);
            else
                Seal(v, c + new Vector2(size * 0.3f, -size * 0.55f));
        }

        if (v.Tint == MapView.Lens.Dao && world.DaoAbodes.Count > 0 && world.DaoAbodes.Any(d => d.LocationId == loc.Id && d.Dao == v.TintDao))
        {
            Vector2 dp = c + new Vector2(size * 0.55f + 6f, 0f);
            v.DrawCircle(dp, 6f, Ink);
            v.DrawCircle(dp, 4.5f, UiTheme.Parchment);
            v.DrawCircle(dp, 2f, Ink);
        }

        if (loc.Id == selected)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(time * 3f);
            v.DrawSetTransform(c + new Vector2(0, size * 0.15f), 0, new Vector2(1, 0.6f));
            v.DrawArc(Vector2.Zero, size * 0.8f + 3f, 0, MathF.Tau, 48, Ink, 4f, true);
            v.DrawArc(Vector2.Zero, size * 0.8f + 3f, 0, MathF.Tau, 48, UiTheme.Gold, 2f, true);
            v.DrawArc(Vector2.Zero, size * 0.8f + 7f + 3f * pulse, 0, MathF.Tau, 48, new Color(UiTheme.Gold, 0.4f * (1 - pulse)), 2f, true);
            v.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    private static void Ring(CanvasItem ci, Vector2 c, float r, Color color)
    {
        ci.DrawSetTransform(c, 0, new Vector2(1, 0.6f));
        ci.DrawArc(Vector2.Zero, r, 0, MathF.Tau, 40, new Color(Ink, 0.6f), 3.5f, true);
        ci.DrawArc(Vector2.Zero, r, 0, MathF.Tau, 40, color, 1.6f, true);
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>A banner on a pole, stirring in the wind.</summary>
    private static void Banner(CanvasItem ci, Vector2 foot, float h, Color color, float time)
    {
        Vector2 top = foot - new Vector2(0, h);
        ci.DrawLine(foot, top, Ink, 3f, true);
        ci.DrawLine(foot, top, Palette.Hex(0x6b4a2a), 1.5f, true);
        float w = h * 0.55f, wave = MathF.Sin(time * 3.1f) * h * 0.06f;
        var flag = new[]
        {
            top + new Vector2(1, 1), top + new Vector2(w * 0.5f, 1 + wave), top + new Vector2(w, 2 - wave * 0.5f),
            top + new Vector2(w * 0.85f, h * 0.22f + wave * 0.3f), top + new Vector2(w, h * 0.42f - wave * 0.5f),
            top + new Vector2(w * 0.5f, h * 0.42f + wave), top + new Vector2(1, h * 0.42f),
        };
        var outline = flag.Select(q => q + (q - (top + new Vector2(w * 0.5f, h * 0.21f))).Normalized() * 1.2f).ToArray();
        ci.DrawColoredPolygon(outline, Ink);
        ci.DrawColoredPolygon(flag, color);
        ci.DrawLine(top + new Vector2(2, h * 0.07f), top + new Vector2(w * 0.7f, h * 0.07f + wave), new Color(color.Lightened(0.35f), 0.7f), 1f, true);
    }

    private static void Seal(CanvasItem ci, Vector2 c)
    {
        ci.DrawRect(new Rect2(c - new Vector2(4, 4), new Vector2(8, 8)), Ink);
        ci.DrawRect(new Rect2(c - new Vector2(2.8f, 2.8f), new Vector2(5.6f, 5.6f)), UiTheme.Blood);
    }

    private static void Diamond(CanvasItem ci, Vector2 c, float r, Color color)
    {
        ci.DrawColoredPolygon(new[] { c + new Vector2(0, -r), c + new Vector2(r * 0.83f, 0), c + new Vector2(0, r), c + new Vector2(-r * 0.83f, 0) }, Ink);
        float i = r * 0.75f;
        ci.DrawColoredPolygon(new[] { c + new Vector2(0, -i), c + new Vector2(i * 0.78f, 0), c + new Vector2(0, i), c + new Vector2(-i * 0.78f, 0) }, color);
    }
}
