using Cultivation.Sim.Characters;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

// The ground remembers a fight: where a beast came at you, the grass is trampled and torn and there is blood on it,
// and a beast you slew lies where it fell. The marks are kept for the place and the month (as the clock keeps its
// days), fade as the month goes on, and are gone when it turns. Whether the beast was slain is the game's own word
// for it: your count of beasts slain (the deed the game keeps) went up in the fight.
internal sealed partial class PlaceScene
{
    private enum Mark : byte { Trampled, Torn, Blood, Carcass }

    private sealed record Scar(Vector2I At, Mark Kind, int Seed, double Day, Beasts.Spec? Spec = null, int Face = 1);

    private sealed record Brawl(int Loc, Vector2I At, Vector2I Me, int Slain, Dictionary<string, int> SlainOf, Beasts.Spec? Spec, int Face);

    private static readonly Dictionary<(int Loc, int Month), List<Scar>> scars = new();
    private static Brawl? brawl; // a fight under way, its marks to be laid when it is over

    private const string SlainDeed = "beasts_slain", SlainOfDeed = "beast_slain:";

    /// <summary>A fight begins here (a hook of Fight): what the ground and your deeds were, to see after what it came to.</summary>
    private void Brace(Character player, Walker2? beast)
    {
        brawl = new Brawl(Loc.Id, beast?.T ?? me, me, player.Deeds.GetValueOrDefault(SlainDeed),
            player.Deeds.Where(d => d.Key.StartsWith(SlainOfDeed, StringComparison.Ordinal)).ToDictionary(d => d.Key, d => d.Value),
            beast?.Beast, beast?.Face ?? face);
    }

    /// <summary>When the game is done with the fight, its marks go down on the ground.</summary>
    private void ScarsUpdate(World world, Character player)
    {
        if (brawl is not { } b || b.Loc != Loc.Id || Busy(world))
            return;
        brawl = null;
        int month = world.Date.TotalMonths;
        double day = Days(world, player);
        var list = new List<Scar>();
        var r = new Random(unchecked(Loc.Id * 31 + month * 7919 + b.At.X * 131 + b.At.Y));
        bool Bare(Vector2I p) => In(p) && ground[Idx(p.X, p.Y)] is not (G.Water or G.Frame or G.Edge or G.Bridge) && obj[Idx(p.X, p.Y)] is O.None or O.TallGrass or O.Flower or O.Crop or O.Reeds;

        // Trampled ground over the squares the two of you fought across, torn up here and there.
        var ground1 = new HashSet<Vector2I>();
        foreach (Vector2I c in new[] { b.At, b.Me })
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var p = c + new Vector2I(dx, dy);
                    if (Bare(p) && (dx == 0 || dy == 0 || r.NextDouble() < 0.5))
                        ground1.Add(p);
                }
        foreach (Vector2I p in ground1)
            list.Add(new Scar(p, r.NextDouble() < 0.3 ? Mark.Torn : Mark.Trampled, r.Next(), day));

        bool slain = player.Deeds.GetValueOrDefault(SlainDeed) > b.Slain;
        // Blood: a little from any fight, more where something died.
        var near = ground1.OrderBy(p => p.DistanceSquaredTo(b.At)).ToList();
        int drops = slain ? 4 : 2;
        for (int k = 0; k < Math.Min(drops, near.Count); k++)
            list.Add(new Scar(near[k == 0 ? 0 : r.Next(near.Count)], Mark.Blood, r.Next(), day));

        if (slain && Bare(b.At))
        {
            // The beast where it fell: of the kind the game counts you as having slain, else as it was drawn.
            Beasts.Spec spec = b.Spec ?? Beasts.Wolf;
            foreach (var d in player.Deeds)
                if (d.Key.StartsWith(SlainOfDeed, StringComparison.Ordinal) && d.Value > b.SlainOf.GetValueOrDefault(d.Key))
                {
                    string kind = d.Key[SlainOfDeed.Length..];
                    if (Cultivation.Sim.Combat.Beasts.Kinds.FirstOrDefault(k => k.Name == kind) is { } bk)
                        spec = BeastLook(bk);
                    break;
                }
            list.Add(new Scar(b.At, Mark.Carcass, r.Next(), day, spec, b.Face));
        }

        if (!scars.TryGetValue((Loc.Id, month), out var kept))
            scars[(Loc.Id, month)] = kept = new List<Scar>();
        kept.AddRange(list);
        foreach (var key in scars.Keys.Where(k => k.Month < month).ToList())
            scars.Remove(key);
    }

    /// <summary>The marks of this month's fights here, on the ground and under everyone on it.</summary>
    private void DrawScars(World world, Control c, Vector2 o, int x0, int y0, int x1, int y1)
    {
        if (scars.Count == 0 || world.Player is not { } player || !scars.TryGetValue((Loc.Id, world.Date.TotalMonths), out var list))
            return;
        double now = Days(world, player);
        foreach (Scar s in list)
        {
            if (s.At.X < x0 || s.At.X > x1 || s.At.Y < y0 || s.At.Y > y1)
                continue;
            // Fresh, then fading to a trace by the month's end.
            float left = (float)Math.Clamp((now - s.Day) / Math.Max(1.0, DaysInMonth - s.Day), 0.0, 1.0);
            float a = 1f - 0.8f * left;
            Vector2 p = o + (Vector2)s.At * ts;
            switch (s.Kind)
            {
                case Mark.Trampled:
                    Trampled(c, p, s.Seed, a);
                    break;
                case Mark.Torn:
                    Trampled(c, p, s.Seed, a);
                    Torn(c, p, s.Seed, a);
                    break;
                case Mark.Blood:
                    Blood(c, p, s.Seed, a);
                    break;
                case Mark.Carcass:
                    Carcass(c, p, s, a);
                    break;
            }
        }
    }

    /// <summary>Grass pressed flat, all one way, and scuffed earth showing through.</summary>
    private void Trampled(Control c, Vector2 p, int seed, float a)
    {
        var r = new Random(seed);
        float j = (float)r.NextDouble();
        Color flat = FloorTone(j).Lerp(Palette.Hex(0xa89a5a), 0.35f).Darkened(0.12f);
        c.DrawSetTransform(p + new Vector2(ts * (0.35f + 0.3f * (float)r.NextDouble()), ts * (0.4f + 0.3f * (float)r.NextDouble())), 0, new Vector2(1, 0.55f));
        c.DrawCircle(Vector2.Zero, ts * (0.32f + 0.12f * (float)r.NextDouble()), new Color(DirtTone(j), 0.45f * a));
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        float lean = (float)(r.NextDouble() - 0.5) * 1.6f;
        Vector2 dir = new Vector2(MathF.Cos(lean), MathF.Sin(lean) * 0.5f) * ts * 0.26f;
        for (int k = 0; k < 6; k++)
        {
            Vector2 b = p + new Vector2(ts * (0.1f + 0.8f * (float)r.NextDouble()), ts * (0.15f + 0.75f * (float)r.NextDouble()));
            c.DrawLine(b, b + dir, new Color(flat, 0.8f * a), 1.6f);
        }
    }

    /// <summary>Turf torn up: raw earth, clods thrown aside, and a claw's furrows.</summary>
    private void Torn(Control c, Vector2 p, int seed, float a)
    {
        var r = new Random(seed ^ 0x5bd1e995);
        Color earth = DirtTone(0.3f).Darkened(0.3f);
        Vector2 m = p + new Vector2(ts * (0.3f + 0.4f * (float)r.NextDouble()), ts * (0.35f + 0.35f * (float)r.NextDouble()));
        var rag = new Vector2[9];
        for (int k = 0; k < 9; k++)
        {
            float ang = MathF.Tau * k / 9f;
            float rad = ts * (0.14f + 0.12f * (float)r.NextDouble());
            rag[k] = m + new Vector2(MathF.Cos(ang) * rad * 1.4f, MathF.Sin(ang) * rad * 0.8f);
        }
        c.DrawColoredPolygon(rag, new Color(earth, 0.85f * a));
        for (int k = 0; k < 3; k++)
        {
            Vector2 cl = m + new Vector2(ts * (float)(r.NextDouble() - 0.5) * 0.8f, ts * (float)(r.NextDouble() - 0.5) * 0.5f);
            c.DrawCircle(cl, ts * 0.045f, new Color(earth.Darkened(0.2f), a));
        }
        for (int k = 0; k < 3; k++)
        {
            Vector2 f0 = m + new Vector2(ts * (-0.12f + 0.1f * k), -ts * 0.1f);
            c.DrawLine(f0, f0 + new Vector2(ts * 0.1f, ts * 0.22f), new Color(earth.Darkened(0.45f), 0.9f * a), 1.5f);
        }
    }

    /// <summary>Blood on the ground: a splash, and drops flung from it.</summary>
    private void Blood(Control c, Vector2 p, int seed, float a)
    {
        var r = new Random(seed ^ 0x2545f491);
        Color blood = Palette.Hex(0x7a1a14).Lerp(Palette.Hex(0x9a2a1e), (float)r.NextDouble());
        Vector2 m = p + new Vector2(ts * (0.3f + 0.4f * (float)r.NextDouble()), ts * (0.35f + 0.4f * (float)r.NextDouble()));
        c.DrawSetTransform(m, 0, new Vector2(1, 0.6f));
        c.DrawCircle(Vector2.Zero, ts * (0.1f + 0.06f * (float)r.NextDouble()), new Color(blood, 0.85f * a));
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        float ang = (float)(r.NextDouble() * MathF.Tau);
        for (int k = 0; k < 5; k++)
        {
            float d = ts * (0.14f + 0.08f * k);
            Vector2 q = m + new Vector2(MathF.Cos(ang + (float)(r.NextDouble() - 0.5) * 0.7f), MathF.Sin(ang + (float)(r.NextDouble() - 0.5) * 0.7f) * 0.6f) * d;
            c.DrawCircle(q, ts * (0.045f - 0.006f * k), new Color(blood, 0.8f * a));
        }
    }

    /// <summary>The slain beast where it fell, on its back, in its blood.</summary>
    private void Carcass(Control c, Vector2 p, Scar s, float a)
    {
        Vector2 feet = p + new Vector2(ts * 0.5f, ts * 0.85f);
        float L = ts * 0.95f;
        c.DrawSetTransform(feet, 0, new Vector2(1, 0.4f));
        c.DrawCircle(Vector2.Zero, L * 0.5f, new Color(Palette.Hex(0x6a1410), 0.75f * a));
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        // Drawn as it stood, turned over and flattened: its legs to the sky.
        c.DrawSetTransform(feet - new Vector2(0, ts * 0.32f), 0, new Vector2(s.Face, -0.6f));
        Beasts.Draw(c, (s.Spec ?? Beasts.Wolf) with { Aura = null, Embers = false }, L, 0f, false, s.Seed % 97, Math.Clamp(a + 0.1f, 0f, 1f));
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
