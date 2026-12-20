using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Items;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

// What the ground holds and what roams it (roadmap items 6 and 7). Owned by the land work.
//
// Gathering: each wild spot of the place shows what the game lets you gather there (Exploration.GatherableOn):
// herbs in thickets, by springs and in the open; ore and jade on rocky ground, ridges and hollows; spirit wood in
// thickets; the finest of everything at the heart. Facing one and pressing E is the game's own month of gathering
// that kind on the spot you stand on, as the Location tab's Gather does (Exploration.BeginGather, run as the game
// runs time). A node you gathered from looks picked over until the month turns.
//
// Hidden points: a spot's hidden point (a cache, a sealed spring, a hermit's cave) shows as a faint shimmer only to
// one whose divine sense has woken, the sense the game itself asks for to find what is hidden; E is the game's own
// search of that ground (Exploration.Search). Once found, it shows as what it is, to anyone.
//
// Beasts: each roaming beast is one of the game's own kinds, drawn after its body (anatomy), element and traits. Its
// realm is drawn as the game's own hunt for a particular beast draws one (Exploration.HuntFor), and the fight is
// with that beast at that realm.
internal sealed partial class PlaceScene
{
    private sealed record LandNode(Vector2I At, int Block, MaterialKind Kind, int Grade);

    private readonly Dictionary<Vector2I, LandNode> nodes = new();
    private readonly Dictionary<Vector2I, int> hiddenAt = new(); // a hidden point's square, and its spot
    private readonly Dictionary<Walker2, MajorRealm> beastRealm = new();

    // Nodes gathered from, for the life of this world: place, month, square.
    private static World? pickedWorld;
    private static readonly HashSet<(int Loc, int Month, Vector2I At)> picked = new();

    // Whether the player's sense has woken, worked out once a frame.
    private float senseAt = -1f;
    private bool senses;

    private static readonly Dictionary<string, Beasts.Spec> looks = new();

    /// <summary>After the place is laid out: anything more on its ground (herbs, ores, hidden points).</summary>
    private void Decorate(World world)
    {
        if (!ReferenceEquals(pickedWorld, world))
        {
            pickedWorld = world;
            picked.Clear();
        }
        if (!wild)
            return;
        foreach (Tile t in grid.Tiles)
        {
            Spot spot = LocalMap.At(world, Loc, t.Index);
            var kinds = Exploration.GatherableOn(spot).Select(m => m.Kind).ToHashSet();
            var r = new Random(unchecked(Loc.Id * 4813 + t.Index * 271 + 29));
            MaterialKind[] plan = t.Feature switch
            {
                TileFeature.Thicket => new[] { MaterialKind.Herb, MaterialKind.Herb, MaterialKind.Herb, MaterialKind.Wood },
                TileFeature.Spring => new[] { MaterialKind.Herb, MaterialKind.Herb },
                TileFeature.Rocks => new[] { MaterialKind.Ore, MaterialKind.Ore, MaterialKind.Jade },
                TileFeature.Ridge => new[] { MaterialKind.Ore, MaterialKind.Jade },
                TileFeature.Hollow => new[] { MaterialKind.Ore, MaterialKind.Herb },
                TileFeature.Heart => new[] { MaterialKind.Herb, MaterialKind.Ore, MaterialKind.Jade, MaterialKind.Wood },
                _ => new[] { MaterialKind.Herb },
            };
            foreach (MaterialKind k in plan)
            {
                if (!kinds.Contains(k))
                    continue;
                if (PlaceNode(t, k, r) is { } at)
                    nodes[at] = new LandNode(at, t.Index, k, spot.Grade);
            }
            if (t.Hidden != HiddenPoint.None && FreeSquare(t, r, s => obj[Idx(s.X, s.Y)] is O.None or O.TallGrass or O.Flower) is { } h)
                hiddenAt[h] = t.Index;
        }
    }

    /// <summary>The squares of a spot away from its roads and its edges, in a shuffled order of the place's own.</summary>
    private List<Vector2I> Squares(Tile t, Random r)
    {
        int ox = 1 + t.X * B, oy = 1 + t.Y * B;
        var all = new List<Vector2I>();
        for (int y = 1; y < B - 1; y++)
            for (int x = 1; x < B - 1; x++)
                if (x != Mid && y != Mid)
                    all.Add(new Vector2I(ox + x, oy + y));
        for (int i = all.Count - 1; i > 0; i--)
        {
            int j = r.Next(i + 1);
            (all[i], all[j]) = (all[j], all[i]);
        }
        return all;
    }

    private Vector2I? FreeSquare(Tile t, Random r, Func<Vector2I, bool> ok)
    {
        foreach (Vector2I s in Squares(t, r))
            if (ground[Idx(s.X, s.Y)] == G.Grass && !nodes.ContainsKey(s) && !hiddenAt.ContainsKey(s) && ok(s))
                return s;
        return null;
    }

    private bool NearWater(Vector2I s)
    {
        foreach (Vector2I d in new Vector2I[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
            if (In(s + d) && ground[Idx(s.X + d.X, s.Y + d.Y)] == G.Water)
                return true;
        return false;
    }

    /// <summary>Puts a node of the kind on the spot: ore and jade in its rocks, spirit wood on its trees, herbs on open ground.</summary>
    private Vector2I? PlaceNode(Tile t, MaterialKind k, Random r)
    {
        bool Open(Vector2I s) => obj[Idx(s.X, s.Y)] is O.None or O.TallGrass or O.Flower;
        switch (k)
        {
            case MaterialKind.Ore:
            case MaterialKind.Jade:
                if (FreeSquare(t, r, s => obj[Idx(s.X, s.Y)] == O.Rock) is { } rock)
                    return rock;
                if (FreeSquare(t, r, Open) is { } bare)
                {
                    obj[Idx(bare.X, bare.Y)] = O.Rock;
                    return bare;
                }
                return null;
            case MaterialKind.Wood:
                if (FreeSquare(t, r, s => obj[Idx(s.X, s.Y)] == O.Tree) is { } tree)
                    return tree;
                if (FreeSquare(t, r, Open) is { } sapling)
                {
                    obj[Idx(sapling.X, sapling.Y)] = O.Tree;
                    return sapling;
                }
                return null;
            default:
                // Herbs: by the water at a spring, else on open ground. A herb stands in the way, as a bush would.
                Vector2I? at = t.Feature == TileFeature.Spring ? FreeSquare(t, r, s => Open(s) && NearWater(s)) : null;
                at ??= FreeSquare(t, r, Open);
                if (at is { } h)
                    obj[Idx(h.X, h.Y)] = O.Fence; // solid, never drawn by the main scene: LandThing draws the herb
                return at;
        }
    }

    /// <summary>Whether a square holds something of the ground's to go up to (for clicks).</summary>
    private bool LandAt(Vector2I p) => nodes.ContainsKey(p) || hiddenAt.TryGetValue(p, out int tile) && (Found(knownWorld, tile) != HiddenPoint.None || senses);

    private bool Picked(World world, Vector2I at) => picked.Contains((Loc.Id, world.Date.TotalMonths, at));

    /// <summary>The point found on a spot, if one has been.</summary>
    private HiddenPoint Found(World? world, int tile)
    {
        if (world == null)
            return HiddenPoint.None;
        foreach (FoundPoint f in world.FoundPoints)
            if (f.LocationId == Loc.Id && f.Tile == tile)
                return f.Kind;
        return HiddenPoint.None;
    }

    private void Sense(World world)
    {
        if (senseAt == time)
            return;
        senseAt = time;
        senses = world.Player is { } p && DivineSense.Unlocked(p);
    }

    private static string KindWord(MaterialKind k) => k switch
    {
        MaterialKind.Herb => "herbs",
        MaterialKind.Wood => "spirit wood",
        _ => k.ToString().ToLowerInvariant(),
    };

    /// <summary>Something of the ground in front of you, if it has an action.</summary>
    private (string Text, Action Do)? LandAhead(World world, Character player, Vector2I at)
    {
        if (nodes.TryGetValue(at, out LandNode? n))
        {
            if (Picked(world, at))
                return ("Picked over  [E]", () => Say("You have picked this one over. It will bear again when the month turns."));
            return ($"Gather {KindWord(n.Kind)} (1 month)  [E]", () => GatherAt(world, player, n));
        }
        Sense(world);
        foreach (Vector2I p in new[] { at, me })
        {
            if (!hiddenAt.TryGetValue(p, out int tile))
                continue;
            HiddenPoint found = Found(world, tile);
            if (found != HiddenPoint.None)
            {
                string name = found switch { HiddenPoint.Spring => "The sealed spring", HiddenPoint.Cave => "The hermit's cave", _ => "The old cache" };
                return ($"{name}  [E]", () => Say(LocalMap.PointWords(found)));
            }
            if (senses && LocalMap.Unfound(world, Loc, tile) != HiddenPoint.None)
                return ("Search here (1 month)  [E]", () => SearchAt(world, player, tile));
        }
        return null;
    }

    /// <summary>The game's own month of gathering one kind of material on the spot you stand on.</summary>
    private void GatherAt(World world, Character player, LandNode n)
    {
        if (Busy(world))
            return;
        if (LocalMap.TileOf(world, player) != n.Block)
        {
            Say("Step onto that ground first: you gather on the ground you stand on.");
            return;
        }
        if (Exploration.CannotEnter(world, player, Loc) is { } why)
        {
            Say(why);
            return;
        }
        var mats = Exploration.GatherableOn(LocalMap.Here(world, player)).Where(m => m.Kind == n.Kind).OrderBy(m => m.Grade).ToList();
        if (mats.Count == 0)
        {
            Say("No " + n.Kind.ToString().ToLower() + " material can be found here.");
            return;
        }
        var screen = GameMap.ScreenOf(view);
        if (screen == null)
            return;
        int lo = mats[0].Grade, hi = mats[^1].Grade;
        string grows = $"{mats.Count} {(mats.Count == 1 ? "kind grows" : "kinds grow")} here, tier {(lo == hi ? $"{lo}" : $"{lo} to {hi}")}.";
        screen.Confirm($"Gather {n.Kind}", $"{grows} A month seeking {KindWord(n.Kind)} on this ground; anything that needs you ends the search early.", "Gather", () =>
        {
            int start = world.Date.TotalMonths;
            Exploration.LongSearch search = Exploration.BeginGather(world, player, n.Kind, null, 1);
            screen.RunTime(search.Time, "Gathering", _ =>
            {
                if (world.Date.TotalMonths != start)
                    picked.Add((Loc.Id, world.Date.TotalMonths, n.At));
                screen.Message("Gathering", search.Text);
                screen.AfterAction();
            });
        });
    }

    /// <summary>The game's own search of the ground you stand on, for what is hidden there.</summary>
    private void SearchAt(World world, Character player, int tile)
    {
        if (Busy(world))
            return;
        if (LocalMap.TileOf(world, player) != tile)
        {
            Say("Step onto that ground first: you search the ground you stand on.");
            return;
        }
        if (Exploration.CannotSearch(world, player) is { } why)
        {
            Say(why);
            return;
        }
        var screen = GameMap.ScreenOf(view);
        screen?.Confirm("Search Here", "Your divine sense brushes against something hidden on this ground. A month searching for anything buried or hidden here.", "Search", () =>
        {
            Tell(Exploration.Search(world, player));
            screen.AfterAction();
        });
    }

    // --- Drawing ---------------------------------------------------------------------------------

    /// <summary>Draws what Decorate put on a square (called back to front with the rest).</summary>
    private void LandThing(World world, Control c, int x, int y, Vector2 p)
    {
        var at = new Vector2I(x, y);
        if (nodes.TryGetValue(at, out LandNode? n))
            DrawNode(c, n, p, Picked(world, at));
        if (hiddenAt.TryGetValue(at, out int tile))
        {
            HiddenPoint found = Found(world, tile);
            if (found != HiddenPoint.None)
                DrawFound(c, found, p);
            else
            {
                Sense(world);
                if (senses && LocalMap.Unfound(world, Loc, tile) != HiddenPoint.None)
                    DrawShimmer(c, p, x, y);
            }
        }
    }

    private void DrawNode(Control c, LandNode n, Vector2 p, bool gone)
    {
        Vector2 foot = p + new Vector2(ts / 2f, ts * 0.92f);
        float tw = MathF.Sin(time * 3f + n.At.X * 1.3f + n.At.Y) * 0.5f + 0.5f;
        // The finer the ground, the brighter what grows on it.
        Color glow = n.Grade switch
        {
            <= 1 => Palette.Hex(0xe8f0d8),
            2 => Palette.Hex(0x9ae0c0),
            3 => Palette.Hex(0x8ac0ff),
            4 => Palette.Hex(0xc8a0ff),
            _ => Palette.Hex(0xffd070),
        };
        switch (n.Kind)
        {
            case MaterialKind.Ore:
            case MaterialKind.Jade:
            {
                // Veins in the rock (the rock is drawn already); chipped bare once worked.
                Color vein = n.Kind == MaterialKind.Jade ? Palette.Hex(0x5ac08a) : Palette.Hex(0xb8c4d0);
                if (gone)
                {
                    c.DrawLine(foot + new Vector2(-ts * 0.15f, -ts * 0.35f), foot + new Vector2(ts * 0.05f, -ts * 0.2f), Palette.Hex(0x5a554c), 1.5f);
                    c.DrawLine(foot + new Vector2(ts * 0.1f, -ts * 0.45f), foot + new Vector2(ts * 0.22f, -ts * 0.3f), Palette.Hex(0x5a554c), 1.5f);
                    c.DrawCircle(foot + new Vector2(ts * 0.3f, -ts * 0.04f), ts * 0.05f, Palette.Hex(0x8a8478));
                    c.DrawCircle(foot + new Vector2(-ts * 0.32f, -ts * 0.03f), ts * 0.04f, Palette.Hex(0x8a8478));
                    break;
                }
                var pts = new[] { foot + new Vector2(-ts * 0.22f, -ts * 0.12f), foot + new Vector2(-ts * 0.05f, -ts * 0.32f), foot + new Vector2(ts * 0.12f, -ts * 0.24f), foot + new Vector2(ts * 0.26f, -ts * 0.42f) };
                c.DrawPolyline(pts, Ink, 3.2f, true);
                c.DrawPolyline(pts, vein, 2f, true);
                if (n.Kind == MaterialKind.Jade)
                    foreach (Vector2 q in new[] { foot + new Vector2(-ts * 0.12f, -ts * 0.16f), foot + new Vector2(ts * 0.16f, -ts * 0.3f) })
                    {
                        var gem = new[] { q + new Vector2(-ts * 0.06f, 0), q + new Vector2(0, -ts * 0.12f), q + new Vector2(ts * 0.06f, 0) };
                        c.DrawColoredPolygon(gem, vein);
                        c.DrawPolyline(gem.Append(gem[0]).ToArray(), Ink, 1f, true);
                    }
                Vector2 spark = pts[(int)(time * 0.8f + n.At.X) % pts.Length];
                c.DrawCircle(spark, ts * 0.05f * tw + 1f, new Color(glow, 0.9f));
                c.DrawLine(spark - new Vector2(ts * 0.1f * tw, 0), spark + new Vector2(ts * 0.1f * tw, 0), new Color(1, 1, 1, 0.8f * tw), 1f);
                c.DrawLine(spark - new Vector2(0, ts * 0.1f * tw), spark + new Vector2(0, ts * 0.1f * tw), new Color(1, 1, 1, 0.8f * tw), 1f);
                break;
            }
            case MaterialKind.Wood:
            {
                // Spirit fruit and a glow in the crown of the tree (drawn already); a plain tree once picked.
                if (gone)
                    break;
                Vector2 crown = foot + new Vector2(0, -ts * 0.85f);
                c.DrawCircle(crown, ts * 0.6f, new Color(glow, 0.1f + 0.06f * tw));
                foreach (Vector2 d in new[] { new Vector2(-0.2f, -0.05f), new Vector2(0.18f, 0.1f), new Vector2(0.02f, -0.25f) })
                {
                    c.DrawCircle(crown + d * ts, ts * 0.08f, Ink);
                    c.DrawCircle(crown + d * ts, ts * 0.065f, glow.Lerp(Palette.Hex(0xe8c040), 0.5f));
                }
                break;
            }
            default:
            {
                // A spirit herb: a clump of leaves, its bud aglow; cut stalks once picked.
                c.DrawCircle(foot + new Vector2(ts * 0.05f, -ts * 0.02f), ts * 0.25f, new Color(0, 0, 0, 0.18f));
                Color leaf = Palette.Hex(0x3e7a3a), leafLit = Palette.Hex(0x5a9a48);
                if (gone)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        Vector2 b = foot + new Vector2(ts * (-0.18f + k * 0.12f), 0);
                        c.DrawLine(b, b + new Vector2(0, -ts * 0.12f), Palette.Hex(0x6a7a3a), 2f);
                    }
                    break;
                }
                for (int k = 0; k < 5; k++)
                {
                    float a = -MathF.PI / 2f + (k - 2) * 0.5f + MathF.Sin(time * 1.5f + k) * 0.05f;
                    Vector2 tip = foot + new Vector2(MathF.Cos(a), MathF.Sin(a)) * ts * (0.42f + (k % 2) * 0.08f);
                    Vector2 side = new Vector2(-MathF.Sin(a), MathF.Cos(a)) * ts * 0.07f;
                    var blade = new[] { foot - side * 0.5f, (foot + tip) / 2f + side, tip, (foot + tip) / 2f - side };
                    c.DrawColoredPolygon(blade, k % 2 == 0 ? leaf : leafLit);
                    c.DrawPolyline(blade.Append(blade[0]).ToArray(), Ink, 1f, true);
                }
                Vector2 bud = foot + new Vector2(0, -ts * 0.55f);
                c.DrawLine(foot + new Vector2(0, -ts * 0.1f), bud, Palette.Hex(0x3e6a2a), 2f);
                c.DrawCircle(bud, ts * (0.2f + 0.05f * tw), new Color(glow, 0.22f));
                c.DrawCircle(bud, ts * 0.09f, Ink);
                c.DrawCircle(bud, ts * 0.075f, glow);
                break;
            }
        }
    }

    /// <summary>A faint shimmer over ground where something lies hidden: only a woken sense sees it.</summary>
    private void DrawShimmer(Control c, Vector2 p, int x, int y)
    {
        Vector2 mid = p + new Vector2(ts / 2f, ts * 0.6f);
        float pulse = MathF.Sin(time * 1.4f + x + y) * 0.5f + 0.5f;
        c.DrawSetTransform(mid, 0, new Vector2(1, 0.45f));
        c.DrawCircle(Vector2.Zero, ts * (0.3f + 0.1f * pulse), new Color(Palette.Hex(0xe8f0ff), 0.08f + 0.06f * pulse));
        c.DrawArc(Vector2.Zero, ts * (0.32f + 0.12f * pulse), 0, MathF.Tau, 24, new Color(Palette.Hex(0xe8f0ff), 0.25f * (1 - pulse * 0.5f)), 1.2f, true);
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        for (int k = 0; k < 3; k++)
        {
            float u = (time * 0.35f + k / 3f + x * 0.13f) % 1f;
            Vector2 q = mid + new Vector2(ts * (-0.15f + k * 0.15f) + MathF.Sin(time + k) * ts * 0.04f, -u * ts * 0.7f);
            c.DrawCircle(q, Math.Max(1f, ts * 0.03f * (1 - u)), new Color(Palette.Hex(0xf4f8ff), 0.45f * (1 - u)));
        }
    }

    /// <summary>A hidden point once found: the spring flowing again, the hermit's cave opened, the cache dug up.</summary>
    private void DrawFound(Control c, HiddenPoint kind, Vector2 p)
    {
        Vector2 foot = p + new Vector2(ts / 2f, ts * 0.85f);
        switch (kind)
        {
            case HiddenPoint.Spring:
            {
                c.DrawSetTransform(foot + new Vector2(0, -ts * 0.2f), 0, new Vector2(1, 0.55f));
                c.DrawCircle(Vector2.Zero, ts * 0.42f, Palette.Hex(0x8a8478));
                c.DrawCircle(Vector2.Zero, ts * 0.34f, Palette.Hex(0x3f7f9a));
                float w = (time * 0.6f) % 1f;
                c.DrawArc(Vector2.Zero, ts * 0.3f * w + 0.5f, 0, MathF.Tau, 16, new Color(Palette.Hex(0xbfe6ff), 0.7f * (1 - w)), 1.2f, true);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                float q = (time * 0.4f) % 1f;
                c.DrawCircle(foot + new Vector2(0, -ts * (0.25f + q * 0.6f)), ts * 0.045f, new Color(Palette.Hex(0xd8f2ff), 0.7f * (1 - q)));
                break;
            }
            case HiddenPoint.Cave:
            {
                var mound = new[] { foot + new Vector2(-ts * 0.45f, 0), foot + new Vector2(-ts * 0.3f, -ts * 0.6f), foot + new Vector2(ts * 0.1f, -ts * 0.75f), foot + new Vector2(ts * 0.42f, -ts * 0.45f), foot + new Vector2(ts * 0.46f, 0) };
                c.DrawColoredPolygon(mound, Palette.Hex(0x6d5a44));
                c.DrawPolyline(mound.Append(mound[0]).ToArray(), Ink, 1.5f, true);
                var mouth = new List<Vector2>();
                for (int k = 0; k <= 10; k++)
                {
                    float a = MathF.PI * k / 10f;
                    mouth.Add(foot + new Vector2(-MathF.Cos(a) * ts * 0.2f, -MathF.Sin(a) * ts * 0.38f));
                }
                c.DrawColoredPolygon(mouth.ToArray(), Palette.Hex(0x120d0a));
                // the vines pulled aside
                c.DrawLine(foot + new Vector2(-ts * 0.3f, -ts * 0.55f), foot + new Vector2(-ts * 0.28f, -ts * 0.1f), Palette.Hex(0x3e6a2e), 2f);
                c.DrawLine(foot + new Vector2(ts * 0.25f, -ts * 0.5f), foot + new Vector2(ts * 0.3f, -ts * 0.15f), Palette.Hex(0x3e6a2e), 2f);
                break;
            }
            default:
            {
                c.DrawSetTransform(foot + new Vector2(0, -ts * 0.2f), 0, new Vector2(1, 0.5f));
                c.DrawCircle(Vector2.Zero, ts * 0.3f, Palette.Hex(0x5a4a34));
                c.DrawCircle(Vector2.Zero, ts * 0.2f, Palette.Hex(0x2a2018));
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                foreach (Vector2 d in new[] { new Vector2(-0.38f, -0.05f), new Vector2(0.36f, -0.1f), new Vector2(0.2f, 0.05f), new Vector2(-0.15f, -0.4f) })
                {
                    c.DrawCircle(foot + d * ts, ts * 0.08f, Ink);
                    c.DrawCircle(foot + d * ts, ts * 0.065f, Palette.Hex(0x9a9488));
                }
                break;
            }
        }
    }

    // --- Beasts -----------------------------------------------------------------------------------

    /// <summary>How a wild beast of the game's kind is drawn.</summary>
    private static Beasts.Spec BeastLook(BeastKind? kind)
    {
        if (kind == null)
            return Beasts.Wolf;
        if (looks.TryGetValue(kind.Name, out var s))
            return s;
        s = Tinted(BodyOf(kind), kind);
        looks[kind.Name] = s;
        return s;
    }

    /// <summary>The body of a beast of the kind, from its anatomy, then its name.</summary>
    private static Beasts.Spec BodyOf(BeastKind kind)
    {
        string n = kind.Name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(n.Contains);
        switch (kind.Anatomy)
        {
            case "serpent":
                return Beasts.Serpent;
            case "draconic":
                return Has("wyvern") ? Beasts.Dragon with { Wings = true, Size = 1.15f } : Beasts.Dragon;
            case "leviathan":
                return Beasts.Dragon with { Horns = false, Wings = true, Size = 1.6f };
            case "arachnid":
                return Has("centipede") ? Beasts.Centipede
                    : Has("mantis") ? Beasts.Mantis
                    : Has("cicada", "beetle", "moth") ? Beasts.Cicada
                    : Has("scorpion") ? Beasts.Scorpion
                    : Beasts.Spider;
            case "avian":
                return Has("crane", "heron") ? Beasts.Crane
                    : Has("phoenix", "vermilion") ? Beasts.Phoenix
                    : Has("eagle", "hawk", "falcon") ? Beasts.Eagle
                    : Beasts.Bird;
            case "arboreal":
                return Beasts.Treant;
            case "humanoid":
                return Has("ghost", "wraith", "spectre", "specter") ? Beasts.Ghost
                    : Has("treant", "tree") ? Beasts.Treant
                    : Has("corpse") ? Beasts.Ape with { Coat = Palette.Hex(0x7a8a72), Belly = Palette.Hex(0xb8c0a8), Dark = Palette.Hex(0x2a3024) }
                    : Has("ox-head") ? Beasts.Demon with { Coat = Palette.Hex(0x5a4030), Belly = Palette.Hex(0x8a6a50), Embers = false, Size = 1.2f }
                    : Has("horse-face") ? Beasts.Ape with { Coat = Palette.Hex(0x6a5040), Belly = Palette.Hex(0x9a8060), Size = 1.2f }
                    : Has("imp") ? Beasts.Demon with { Size = 0.7f }
                    : Has("demon", "asura", "rakshasa", "devil") ? Beasts.Demon
                    : Beasts.Ape;
        }
        if (Has("wolf")) return Beasts.Wolf;
        if (Has("boar", "pig")) return Beasts.Boar;
        if (Has("leopard", "panther")) return Beasts.Leopard;
        if (Has("tiger")) return Beasts.Tiger;
        if (Has("lion")) return Beasts.Lion;
        if (Has("qilin", "kirin")) return Beasts.Qilin;
        if (Has("rhino")) return Beasts.Rhino;
        if (Has("pangolin", "armadillo")) return Beasts.Pangolin;
        if (Has("fox")) return Beasts.Fox;
        if (Has("tortoise", "turtle")) return Beasts.Turtle with { Peak = Has("mountain") };
        if (Has("deer", "stag")) return Beasts.Deer;
        if (Has("cat")) return Beasts.Cat;
        if (Has("taotie", "behemoth")) return Beasts.Behemoth;
        if (Has("diting")) return Beasts.Hound with { Coat = Palette.Hex(0xe8e2d4), Belly = Palette.Hex(0xf8f4ea), Dark = Palette.Hex(0x4a443a), Embers = false, Horns = true };
        if (Has("hound", "dog")) return Beasts.Hound;
        if (Has("goat", "ram", "ox")) return Beasts.Goat;
        return SpecOf(kind.Name);
    }

    /// <summary>The kind's colours: what its name says it is, leaning to its element, and its traits.</summary>
    private static Beasts.Spec Tinted(Beasts.Spec s, BeastKind kind)
    {
        string n = kind.Name.ToLowerInvariant();
        Color? word = ReferenceEquals(s, Beasts.Cat) ? null // the fortune cat is black and white already
            : n.Contains("gold") ? Palette.Hex(0xd8a830)
            : n.Contains("jade") ? Palette.Hex(0x4a8a5a)
            : n.Contains("frost") || n.Contains("ice") ? Palette.Hex(0xb8d4e8)
            : n.Contains("white") ? Palette.Hex(0xeeeae2)
            : n.Contains("black") || n.Contains("shadow") || n.Contains("nether") ? Palette.Hex(0x2e2a34)
            : n.Contains("blood") || n.Contains("vermilion") ? Palette.Hex(0xa82a22)
            : n.Contains("iron") ? Palette.Hex(0x4e4c4a)
            : n.Contains("stone") ? Palette.Hex(0x8a8478)
            : n.Contains("bone") ? Palette.Hex(0xe0d8c0)
            : n.Contains("thunder") ? Palette.Hex(0x4a4a6a)
            : n.Contains("mirror") ? Palette.Hex(0xb8c0c8)
            : null;
        if (word is { } w)
            s = s with { Coat = w, Belly = w.Lightened(0.35f), Dark = w.Darkened(0.55f) };
        Color tint = s.Coat;
        Color? aura = null;
        switch (kind.Element)
        {
            case Element.Fire: tint = Palette.Hex(0xc8402a); aura = Palette.Hex(0xff8a30); break;
            case Element.Water: tint = Palette.Hex(0x2a6a9a); break;
            case Element.Wood: tint = Palette.Hex(0x3e7a3a); break;
            case Element.Metal: tint = Palette.Hex(0xc0c4c8); break;
            case Element.Earth: tint = Palette.Hex(0x8a6a3a); break;
            case Element.Wind: tint = Palette.Hex(0x7aa8a0); break;
            case Element.Lightning: tint = Palette.Hex(0x8a6ad8); aura = Palette.Hex(0xd8c8ff); break;
            case Element.Ice: tint = Palette.Hex(0xa8d8f0); aura = Palette.Hex(0xe8f8ff); break;
        }
        s = s with { Coat = s.Coat.Lerp(tint, 0.22f), Dark = s.Dark.Lerp(tint, 0.12f) };
        IReadOnlyList<BeastTrait> traits = kind.Traits ?? Array.Empty<BeastTrait>();
        if (traits.Contains(BeastTrait.Radiant))
            aura = Palette.Hex(0xffe08a);
        else if (traits.Contains(BeastTrait.Glacial))
            aura = Palette.Hex(0xe8f8ff);
        if (s.Aura == null && aura != null && !s.Embers)
            s = s with { Aura = aura };
        if (traits.Contains(BeastTrait.Shadowed))
            s = s with { Coat = s.Coat.Darkened(0.3f), Belly = s.Belly.Darkened(0.25f) };
        if (traits.Contains(BeastTrait.Shelled) && s.Plan == Beasts.Plan.Four)
            s = s with { Plates = true };
        if (traits.Contains(BeastTrait.Massive))
            s = s with { Size = s.Size * 1.2f };
        // The mightier kinds stand larger.
        float grand = Math.Clamp(1f + 0.05f * ((int)kind.MinRealm - 1), 1f, 1.25f);
        return s with { Size = Math.Min(1.9f, s.Size * grand) };
    }

    /// <summary>
    /// A roaming beast's realm: drawn as the game's own hunt for a particular beast draws it (Exploration.HuntFor),
    /// between its kind's least realm and the threat of the ground it roams, and fixed for the beast's life here.
    /// </summary>
    private MajorRealm RealmOf(World world, Walker2 w)
    {
        if (beastRealm.TryGetValue(w, out MajorRealm r))
            return r;
        Spot spot = LocalMap.At(world, Loc, Math.Clamp(w.Block, 0, grid.Count - 1));
        int lo = (int)(w.Kind?.MinRealm ?? Cultivation.Sim.Combat.Beasts.RealmForDanger(spot.Danger)), hi = Math.Max(lo, (int)spot.Threat);
        var rand = new Random(unchecked(Loc.Id * 7919 + world.Date.TotalMonths * 104729 + w.Index * 31 + 11));
        r = UpperRealm.BeastRealmAt(world, spot.Place, (MajorRealm)rand.Next(lo, hi + 1));
        beastRealm[w] = r;
        return r;
    }

    /// <summary>A wild beast's name over it when pointed at, or null to show none.</summary>
    private string? BeastName(World world, Walker2 w)
    {
        if (w.Who != null)
            return null;
        string name = w.Kind?.Name ?? "A spirit beast";
        if (world.Player is not { } p)
            return name;
        MajorRealm r = RealmOf(world, w);
        // As the game's own beast encounter tells it: a woken sense, or a realm above the beast's, gauges it.
        bool gauge = DivineSense.Unlocked(p) || p.Realm > r;
        return gauge ? $"{name}  ·  {Realms.Get(r).Name}" : $"{name}  ·  You cannot gauge its strength";
    }

    /// <summary>The game's beast event context for a fight (a roaming beast, or null from the grass).</summary>
    private Dictionary<string, long> FightContext(World world, Walker2? beast)
    {
        var ctx = new Dictionary<string, long> { ["hunt"] = 1L };
        if (beast is { Who: null, Kind: { } kind })
        {
            int index = Cultivation.Sim.Combat.Beasts.Kinds.ToList().IndexOf(kind);
            if (index >= 0)
            {
                ctx["kind"] = index;
                ctx["realm"] = (long)RealmOf(world, beast);
            }
        }
        return ctx;
    }
}
