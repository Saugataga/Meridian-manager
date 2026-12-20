using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

/// <summary>
/// What travels the roads, as the game has it: its caravans, armies, beast tides, demonic hosts and wandering experts
/// (the world's movers). Each is drawn on the road between the place it is at and the next on its way, as far along
/// as the month has gone; walk into one and the game's own meeting with it comes (guard or rob the caravan, enlist or
/// stand aside, hold the line or flee), once a month.
/// </summary>
internal static class RoadFolk
{
    private readonly record struct Hop(int From, int To, int Path);

    private static readonly Dictionary<int, Hop> hops = new();
    private static readonly HashSet<(int Mover, int Month)> met = new();
    private static World? worldOf;

    /// <summary>The place the mover steps to next, as the game paths it (cached while it stands still).</summary>
    private static int NextOf(World world, Mover m)
    {
        if (!ReferenceEquals(world, worldOf))
        {
            worldOf = world;
            hops.Clear();
            met.Clear();
        }
        if (hops.TryGetValue(m.Id, out Hop h) && h.From == m.LocationId && h.Path == m.TargetId)
            return h.To;
        int to = m.LocationId;
        try
        {
            var path = Seas.MoverPath(world, m);
            if (path.Count > 0)
                to = path[0];
        }
        catch
        {
            // A path the game cannot find: it waits where it is.
        }
        hops[m.Id] = new Hop(m.LocationId, to, m.TargetId);
        return to;
    }

    /// <summary>How far through its present hop the mover is: the months of its pace gone, and the month walked so far.</summary>
    private static float Along(World world, Character? player, Mover m)
    {
        int pace = Math.Max(1, m.Pace);
        int gone = (int)((world.Date.TotalMonths - m.Started.TotalMonths) % pace);
        float month = 0.5f;
        if (Walker.On && player != null)
        {
            double speed = Exploration.TravelSpeed(world, player);
            month = speed > 0 ? (float)Math.Clamp(RoadTime.Walked / speed, 0, 1) : 0.5f;
        }
        return Math.Clamp((gone + month) / pace, 0.12f, 0.88f);
    }

    /// <summary>Where on the land the mover is, in map units (on the drawn road between its two places).</summary>
    private static Vector2? Where(World world, Atlas atlas, Character? player, Mover m)
    {
        if (!atlas.ById.TryGetValue(m.LocationId, out Place? a))
            return null;
        int next = NextOf(world, m);
        if (next == m.LocationId || !atlas.ById.TryGetValue(next, out Place? b))
            return a.P + new Vector2(atlas.Land.Cell * 0.35f, atlas.Land.Cell * 0.2f);
        float t = Along(world, player, m);
        Road? road = atlas.RoadBetween(a.Id, b.Id);
        if (road == null || road.Points.Length < 2)
            return a.P.Lerp(b.P, t);
        Vector2[] pts = road.Points;
        if (road.A != a.Id)
            t = 1f - t;
        float total = 0f;
        for (int i = 1; i < pts.Length; i++)
            total += pts[i - 1].DistanceTo(pts[i]);
        float want = t * total;
        for (int i = 1; i < pts.Length; i++)
        {
            float seg = pts[i - 1].DistanceTo(pts[i]);
            if (want <= seg && seg > 0f)
                return pts[i - 1].Lerp(pts[i], want / seg);
            want -= seg;
        }
        return pts[^1];
    }

    private static bool Heading(World world, Mover m, out Vector2 dir, Atlas atlas)
    {
        dir = Vector2.Right;
        int next = NextOf(world, m);
        if (!atlas.ById.TryGetValue(m.LocationId, out Place? a) || !atlas.ById.TryGetValue(next, out Place? b) || a == b)
            return false;
        dir = (b.P - a.P).Normalized();
        return true;
    }

    // --- Drawing -------------------------------------------------------------------------------------------

    public static void Draw(CanvasItem v, World world, Atlas atlas, Character? player, Func<Vector2, Vector2> toScreen,
        Rect2 screen, float ppc, float time, Action<Vector2, string, Color> label)
    {
        if (world.Movers.Count == 0)
            return;
        float tall = WorldScale.OnScreen(WorldScale.Person, ppc, 12f);
        foreach (Mover m in world.Movers)
        {
            if (Where(world, atlas, player, m) is not { } p)
                continue;
            Vector2 c = toScreen(p);
            if (!screen.Grow(tall * 6f).HasPoint(c))
                continue;
            Heading(world, m, out Vector2 dir, atlas);
            int face = dir.X >= 0 ? 1 : -1;
            float walk = time * 6f;
            switch (m.Kind)
            {
                case "caravan":
                    Wagon(v, c - dir * tall * 0.9f, tall, face, time);
                    Wagon(v, c + dir * tall * 0.4f, tall, face, time + 0.7f);
                    MapIcons.Cultivator(v, c + dir * tall * 1.3f + new Vector2(0, tall * 0.15f), tall * 0.9f, time, Guard, walk, face);
                    MapIcons.Cultivator(v, c - dir * tall * 1.9f + new Vector2(0, tall * 0.1f), tall * 0.9f, time + 1f, Guard, walk + 1f, face);
                    break;
                case "army":
                case "demon_host":
                {
                    bool demon = m.Kind == "demon_host";
                    int n = Math.Clamp(3 + m.Size / (demon ? 20 : 2000), 4, 9);
                    var look = demon ? Demon : Soldier;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 at = c - dir * (i / 2) * tall * 0.55f + new Vector2(0, (i % 2 == 0 ? -1 : 1) * tall * 0.18f);
                        MapIcons.Cultivator(v, at, tall * 0.85f, time + i, look, walk + i * 0.6f, face);
                    }
                    Banner(v, c + dir * tall * 0.4f, tall, demon ? Palette.Hex(0x8a1a1a) : BannerOf(world, m), time);
                    break;
                }
                case "beast_tide":
                {
                    int n = Math.Clamp(3 + m.Size / 10, 4, 10);
                    var rnd = new Random(m.Id);
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 at = c - dir * (i * 0.45f) * tall + new Vector2(0, (float)(rnd.NextDouble() - 0.5) * tall * 0.8f);
                        Beasts.Spec spec = i % 3 == 1 ? Beasts.Boar : Beasts.Wolf;
                        v.DrawSetTransform(at, 0, new Vector2(face, 1));
                        Beasts.Draw(v, spec, tall * 0.8f, time * 9f + i, true, time + i, 1f);
                    }
                    v.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                    break;
                }
                case "expert":
                {
                    Character? who = world.Find(m.CharacterId);
                    var look = who != null ? People.LookOf(who) : Guard;
                    MapIcons.Cultivator(v, c, tall, time, look, walk, face);
                    break;
                }
                default:
                    continue;
            }
            // Its name when you are close enough to read it, or the map is near.
            bool close = Walker.On && Walker.Pos.DistanceTo(p) < atlas.Land.Cell * 1.5f;
            if (close || ppc > 260f)
                label(c - new Vector2(0, tall * 1.5f), m.Name, Palette.Hex(0xe8dcc0));
        }
    }

    private static readonly MapIcons.Look Guard = new(false, Palette.Hex(0x5a4e3e), Palette.Hex(0xb8a88a));
    private static readonly MapIcons.Look Soldier = new(false, Palette.Hex(0x4a4a52), Palette.Hex(0x8a8a90));
    private static readonly MapIcons.Look Demon = new(false, Palette.Hex(0x2a1418), Palette.Hex(0x8a1a1a));

    private static Color BannerOf(World world, Mover m)
    {
        uint h = (uint)(m.KingdomId ?? m.Id) * 2654435761u;
        Color[] cols = { Palette.Hex(0xb03a2a), Palette.Hex(0x2a5a9a), Palette.Hex(0xc8a040), Palette.Hex(0x3a7a4a), Palette.Hex(0x6a3a8a) };
        return cols[(int)(h >> 7) % cols.Length];
    }

    private static void Wagon(CanvasItem v, Vector2 feet, float tall, int face, float time)
    {
        float w = tall * 0.9f, h = tall * 0.45f;
        v.DrawSetTransform(feet, 0, new Vector2(1, 0.35f));
        v.DrawCircle(Vector2.Zero, w * 0.6f, new Color(0, 0, 0, 0.3f));
        v.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        var box = new Rect2(feet + new Vector2(-w / 2f, -h - tall * 0.15f), new Vector2(w, h));
        v.DrawRect(box, Palette.Hex(0x7a5634));
        v.DrawRect(new Rect2(box.Position + new Vector2(w * 0.08f, -h * 0.55f), new Vector2(w * 0.84f, h * 0.6f)), Palette.Hex(0xc8b48a));
        v.DrawRect(box, Palette.Hex(0x3a2614), false, MathF.Max(1f, tall * 0.04f));
        float r = tall * 0.14f;
        float spin = time * 3f * face;
        foreach (float x in new[] { -w * 0.3f, w * 0.3f })
        {
            Vector2 at = feet + new Vector2(x, -r);
            v.DrawCircle(at, r, Palette.Hex(0x2a1c10));
            v.DrawLine(at, at + Vector2.Right.Rotated(spin) * r * 0.8f, Palette.Hex(0x8a6a44), MathF.Max(1f, tall * 0.03f));
        }
    }

    private static void Banner(CanvasItem v, Vector2 foot, float tall, Color col, float time)
    {
        Vector2 top = foot - new Vector2(0, tall * 1.7f);
        v.DrawLine(foot, top, Palette.Hex(0x3a2a1a), MathF.Max(1f, tall * 0.05f));
        float flap = MathF.Sin(time * 4f) * tall * 0.06f;
        v.DrawColoredPolygon(new[] { top, top + new Vector2(tall * 0.6f, tall * 0.1f + flap), top + new Vector2(0, tall * 0.45f) }, col);
    }

    // --- Meeting them ------------------------------------------------------------------------------------

    /// <summary>Walking into a mover on the land brings the game's meeting with it (once a month for each).</summary>
    public static void Meet(World world, Atlas atlas, Character player, SandboxCultivation.Ui.GameScreen? screen, Vector2 at)
    {
        if (screen == null || world.PendingEvent != null || world.Movers.Count == 0)
            return;
        int month = world.Date.TotalMonths;
        float reach = atlas.Land.Cell * 0.3f;
        foreach (Mover m in world.Movers)
        {
            if (met.Contains((m.Id, month)) || Where(world, atlas, player, m) is not { } p || p.DistanceTo(at) > reach)
                continue;
            met.Add((m.Id, month));
            Cultivation.Sim.Events.PendingEvent? ev;
            try
            {
                ev = Movers.Encounter(world, player, m);
            }
            catch (Exception e)
            {
                WandererMod.Instance.Log.Warn($"Could not meet {m.Name}: {e.Message}");
                continue;
            }
            if (ev == null)
                continue;
            world.PendingEvent = ev;
            screen.AfterAction();
            return;
        }
    }
}
