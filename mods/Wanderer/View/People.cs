using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Wanderer.Core;
using MapView = SandboxCultivation.Ui.Widgets.MapView;

namespace Wanderer.View;

/// <summary>
/// The people of the world where they are: everyone the game has at a place stands there, on the ground of
/// the place they keep to (their tile, as the game reckons it), going about. Close enough, you see them; point
/// at one for their name, click them for their sheet, as the game shows it.
/// </summary>
internal static class People
{
    /// <summary>From this close (screen pixels per land cell) people are drawn.</summary>
    public const float FromPpc = 90f;

    private const int MostPerPlace = 36;

    private static Dictionary<int, List<Character>> byPlace = new();
    private static ulong builtAt;
    private static World? builtFor;

    private readonly record struct Hit(Vector2 At, float R, Character Who);
    private static readonly List<Hit> hits = new();
    private static Character? pressed;

    /// <summary>Everyone at each place, gathered once a second (the world moves on by months, not frames).</summary>
    internal static Dictionary<int, List<Character>> ByPlace(World world)
    {
        ulong now = Time.GetTicksMsec();
        if (builtFor == world && now - builtAt < 1000)
            return byPlace;
        var d = new Dictionary<int, List<Character>>();
        Character? player = world.Player;
        foreach (Character c in world.Living)
        {
            if (c == player || c.InnerWorldOf.HasValue || c.HeldIn.HasValue)
                continue;
            if (!d.TryGetValue(c.LocationId, out var list))
                d[c.LocationId] = list = new List<Character>();
            list.Add(c);
        }
        foreach (var list in d.Values)
            list.Sort((a, b) => b.Realm.CompareTo(a.Realm) != 0 ? b.Realm.CompareTo(a.Realm) : a.Id.CompareTo(b.Id));
        byPlace = d;
        builtAt = now;
        builtFor = world;
        return d;
    }

    public static MapIcons.Look LookOf(Character c) => Looks.Of(c);

    /// <summary>Draws the people of the places on screen.</summary>
    public static void Draw(MapView v, World world, List<Location> places, Func<Vector2, Vector2> toScreen, Rect2 screen,
        float ppc, float scale, float cell, float time, Action<Vector2, string, Color> label)
    {
        hits.Clear();
        if (ppc < FromPpc)
            return;
        var all = ByPlace(world);
        float tall = Math.Max(WorldScale.Person * ppc, 12f);
        foreach (Location loc in places)
        {
            if (!all.TryGetValue(loc.Id, out var here) || here.Count == 0)
                continue;
            Vector2 c = toScreen(new Vector2((float)loc.X, (float)loc.Y));
            float reach = Math.Max(WorldScale.PlaceSize(loc.Type), 1.2f) * cell * scale + 40f;
            if (!screen.Grow(reach).HasPoint(c))
                continue;
            int n = Math.Min(here.Count, MostPerPlace);
            // Back to front, so the nearer stand over the farther.
            var placed = new List<(Vector2 Feet, Character Who, int Face, bool Moving)>(n);
            for (int i = 0; i < n; i++)
            {
                Character who = here[i];
                uint h = (uint)who.Id * 2654435761u;
                float a = (h & 0xFFFF) / 65535f * MathF.Tau, d = MathF.Sqrt(((h >> 16) & 0xFFFF) / 65535f);
                float ring = WorldScale.PlaceSize(loc.Type) * cell * 0.55f;
                Vector2 at = new Vector2((float)loc.X, (float)loc.Y) + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * (ring + d * cell * 0.15f);
                // They go about: a slow stroll back and forth, now and then standing still.
                float phase = time * 0.25f + (h % 1000) / 160f;
                float stroll = MathF.Sin(phase);
                bool moving = MathF.Abs(MathF.Cos(phase)) > 0.35f;
                at += new Vector2(stroll * cell * 0.05f, 0);
                placed.Add((toScreen(at), who, MathF.Cos(phase) >= 0 ? 1 : -1, moving));
            }
            placed.Sort((p, q) => p.Feet.Y.CompareTo(q.Feet.Y));
            foreach (var (feet, who, face, moving) in placed)
            {
                if (!screen.Grow(tall).HasPoint(feet))
                    continue;
                MapIcons.Cultivator(v, feet, tall, time + who.Id, LookOf(who), moving ? time * 2.2f + who.Id : -1f, face, false, quiet: true);
                hits.Add(new Hit(feet - new Vector2(0, tall * 0.5f), Math.Max(tall * 0.45f, 7f), who));
            }
        }

        // Point at someone: their name and realm.
        Vector2 mouse = v.GetLocalMousePosition();
        if (HitAt(mouse) is { } over)
        {
            var hit = hits.First(x => x.Who == over);
            string words = over.FullName + "  ·  " + Realms(over);
            label(hit.At - new Vector2(0, hit.R + 14f), words, Palette.Gold);
        }
    }

    private static string Realms(Character c) => c.Realm switch
    {
        MajorRealm.Mortal => "mortal",
        _ => System.Text.RegularExpressions.Regex.Replace(c.Realm.ToString(), "(?<=[a-z])(?=[A-Z])", " "),
    };

    private static Character? HitAt(Vector2 p)
    {
        Character? best = null;
        float bestD = float.MaxValue;
        foreach (Hit h in hits)
        {
            float d = h.At.DistanceTo(p);
            if (d <= h.R && d < bestD)
            {
                best = h.Who;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>A click on someone opens their sheet (and is not a click on the map).</summary>
    public static bool GuiInput(MapView view, InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
            return false;
        if (mb.Pressed)
        {
            pressed = HitAt(mb.Position);
            if (pressed == null)
                return false;
            view.AcceptEvent();
            return true;
        }
        if (pressed == null)
            return false;
        Character who = pressed;
        pressed = null;
        view.AcceptEvent();
        if (HitAt(mb.Position) == who && GameMap.ScreenOf(view) is { } screen)
            screen.ShowSheet(who);
        return true;
    }
}
