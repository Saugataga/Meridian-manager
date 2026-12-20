using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;
using Noise = Wanderer.Core.Noise;

namespace Wanderer.View;

/// <summary>
/// Life on the land, drawn only near the view and only when close enough to see it: beasts that step out of the
/// bushes, look about, wander and slip back in; birds crossing in flocks with their shadows on the ground; smoke
/// from the chimneys of towns; fish rising near the shore. Where a beast lives, what kind it is and when it comes
/// out are worked out from the land and the time, so it is always the same and costs nothing when unseen.
/// Beasts near dangerous wild places are bigger, and the strongest glow with spirit qi.
/// </summary>
internal sealed class LifeLayer
{
    private enum Kind : byte { Wolf, Deer, Boar, Tiger, Leopard, Goat, Serpent, Scorpion, Crane, Hound }

    private enum Home : byte { Bush, Reeds, Rocks, Thorns }

    private readonly record struct Den(Vector2 P, Home Home, Kind? Beast, float Phase, float Period, float Size, int Spirit, Vector2 Out, int Seed);

    private readonly record struct Ripple(Vector2 P, float Phase, float Period);

    private readonly Atlas atlas;
    private readonly Node2D node;
    private readonly Dictionary<(int, int), (Den[] Dens, Ripple[] Ripples)> cells = new();
    private Rect2 view;
    private float ppc, time;

    /// <summary>From this close (screen pixels per land cell) the beasts, bushes and fish are drawn.</summary>
    private const float BeastsFrom = 80f;
    /// <summary>Birds and smoke show a little further out.</summary>
    private const float SkyFrom = 28f;

    public LifeLayer(Atlas atlas, Node2D node)
    {
        this.atlas = atlas;
        this.node = node;
        node.Draw += OnDraw;
    }

    public void Update(Rect2 view, float ppc, float time)
    {
        this.view = view;
        this.ppc = ppc;
        this.time = time;
        bool on = ppc >= SkyFrom;
        node.Visible = on;
        if (on)
            node.QueueRedraw();
        if (cells.Count > 3000)
            cells.Clear();
    }

    private float Cell => atlas.Land.Cell;
    /// <summary>World units per screen pixel.</summary>
    private float Px => Cell / ppc;

    private void OnDraw()
    {
        if (ppc < SkyFrom)
            return;
        float fade = Smooth(BeastsFrom, BeastsFrom * 1.5f, ppc);
        int x0 = (int)MathF.Floor(view.Position.X / Cell) - 1, x1 = (int)MathF.Floor(view.End.X / Cell) + 1;
        int y0 = (int)MathF.Floor(view.Position.Y / Cell) - 1, y1 = (int)MathF.Floor(view.End.Y / Cell) + 1;

        if (fade > 0 && (x1 - x0 + 1) * (y1 - y0 + 1) <= 900)
        {
            // Back to front, so nearer things stand in front.
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var (dens, ripples) = CellAt(x, y);
                    foreach (Ripple r in ripples)
                        DrawRipple(r, fade);
                }
            var all = new List<Den>();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    all.AddRange(CellAt(x, y).Dens);
            foreach (Den d in all.OrderBy(d => d.P.Y))
                DrawDen(d, fade);
        }

        DrawSmoke();
        DrawBirds(x0, y0, x1, y1);
    }

    // --- Where life is --------------------------------------------------------------------------

    private (Den[] Dens, Ripple[] Ripples) CellAt(int cx, int cy)
    {
        if (cells.TryGetValue((cx, cy), out var got))
            return got;
        var dens = new List<Den>();
        var ripples = new List<Ripple>();
        var sh = atlas.Shader;
        uint seed = (uint)atlas.Land.Seed;
        float c = Cell;
        var rect = new Rect2(cx * c, cy * c, c, c);
        List<Clearing>? clear = null;

        for (int k = 0; k < 2; k++)
        {
            float r1 = Noise.Hash(cx * 2 + k, cy, seed + 301), r2 = Noise.Hash(cx, cy * 2 + k, seed + 302);
            float r3 = Noise.Hash(cx + k * 7, cy - k * 3, seed + 303), r4 = Noise.Hash(cx - k, cy + k * 5, seed + 304);
            var p = new Vector2((cx + 0.1f + 0.8f * r1) * c, (cy + 0.1f + 0.8f * r2) * c);
            float h = sh.Height(p.X, p.Y, true);
            if (h < 0)
            {
                if (h > -0.9f && r3 < 0.3f)
                    ripples.Add(new Ripple(p, r4 * 20f, 5f + 5f * r3));
                continue;
            }
            if (h < 0.06f)
                continue; // the beach
            clear ??= atlas.ClearingsIn(rect);
            if (InClearing(p, clear))
                continue;
            Ground g = sh.Dominant(p.X, p.Y);
            (Home home, Kind[] kinds, float chance) = g switch
            {
                Ground.Forest => (Home.Bush, new[] { Kind.Wolf, Kind.Deer, Kind.Boar, Kind.Tiger, Kind.Deer }, 0.55f),
                Ground.Grass or Ground.Isle => (Home.Bush, new[] { Kind.Deer, Kind.Boar, Kind.Wolf }, 0.28f),
                Ground.Hills => (Home.Bush, new[] { Kind.Boar, Kind.Wolf, Kind.Goat }, 0.3f),
                Ground.Jade => (Home.Bush, new[] { Kind.Deer, Kind.Crane }, 0.3f),
                Ground.Mountain or Ground.Snow => (Home.Rocks, new[] { Kind.Leopard, Kind.Goat, Kind.Goat }, 0.3f),
                Ground.Desert => (Home.Rocks, new[] { Kind.Scorpion, Kind.Serpent }, 0.22f),
                Ground.Marsh or Ground.Lake => (Home.Reeds, new[] { Kind.Crane, Kind.Serpent, Kind.Crane }, 0.4f),
                Ground.Ash or Ground.Nether or Ground.Demon => (Home.Thorns, new[] { Kind.Hound, Kind.Serpent }, 0.3f),
                _ => (Home.Bush, new[] { Kind.Deer }, 0.2f),
            };
            if (r3 > chance)
                continue;
            int danger = DangerNear(p);
            Kind? beast = r4 < 0.7f ? kinds[(int)(Noise.Hash(cx, cy, seed + 305u + (uint)k) * kinds.Length) % kinds.Length] : null;
            // Tigers and hounds keep to dangerous country; elsewhere they are wolves.
            if (beast is Kind.Tiger or Kind.Hound && danger < 2 && g != Ground.Demon)
                beast = Kind.Wolf;
            float ang = r1 * MathF.Tau;
            dens.Add(new Den(p, home, beast, r2 * 40f, 9f + 8f * r4, 1f + Math.Min(danger, 6) * 0.1f, danger,
                new Vector2(MathF.Cos(ang), MathF.Sin(ang) * 0.6f) * c * (0.12f + 0.1f * r3), cx * 31 + cy * 17 + k));
        }
        var result = (dens.ToArray(), ripples.ToArray());
        cells[(cx, cy)] = result;
        return result;
    }

    private static bool InClearing(Vector2 p, List<Clearing> clear)
    {
        foreach (Clearing k in clear)
        {
            Vector2 ab = k.B - k.A;
            float t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp((p - k.A).Dot(ab) / ab.LengthSquared(), 0, 1);
            if ((k.A + ab * t).DistanceTo(p) < k.Radius * 0.9f)
                return true;
        }
        return false;
    }

    /// <summary>The danger of the nearest wild place within a few cells: beasts grow stronger near it.</summary>
    private int DangerNear(Vector2 p)
    {
        int best = 0;
        float reach = Cell * 3.5f;
        foreach (Place pl in atlas.Places)
            if (pl.Type is LocationType.Wilderness or LocationType.SecretRealm && pl.P.DistanceTo(p) < reach)
                best = Math.Max(best, pl.Danger);
        return best;
    }

    // --- Beasts and their dens ------------------------------------------------------------------

    private readonly record struct Pose(Vector2 At, float Alpha, bool Moving, bool Behind, float Facing, float Rustle);

    /// <summary>Where a den's beast is in its round (out, about, back in) and how its home rustles.</summary>
    private Pose PoseOf(Den d)
    {
        float t = (time + d.Phase) % d.Period;
        float rustle = 0f;
        Vector2 at = d.P;
        float alpha = 0f;
        bool moving = false, behind = false;
        float facing = d.Out.X >= 0 ? 1 : -1;
        float wander = d.Period * 0.68f;
        if (d.Beast != null)
        {
            if (t < 0.9f)
                rustle = MathF.Sin(t * 40f) * (1 - t / 0.9f);
            else if (t < 1.7f)
            {
                float u = Ease((t - 0.9f) / 0.8f);
                at = d.P + d.Out * u;
                alpha = u;
                moving = true;
                behind = u < 0.6f;
                rustle = MathF.Sin(t * 30f) * (1 - u) * 0.6f;
            }
            else if (t < wander)
            {
                // Wander about the den's mouth, stopping now and then to look around.
                float u = (t - 1.7f) / (wander - 1.7f);
                float step = MathF.Sin(u * MathF.PI * 2f + d.Seed) * 0.5f + 0.5f;
                Vector2 side = new Vector2(-d.Out.Y, d.Out.X) * 0.8f;
                Vector2 target = d.P + d.Out + side * (step - 0.5f);
                at = target;
                alpha = 1f;
                float vel = MathF.Cos(u * MathF.PI * 2f + d.Seed);
                moving = MathF.Abs(vel) > 0.3f;
                float sideFacing = (side * vel).X;
                if (MathF.Abs(sideFacing) > 1e-4f)
                    facing = sideFacing >= 0 ? 1 : -1;
            }
            else if (t < wander + 0.8f)
            {
                float u = Ease((t - wander) / 0.8f);
                at = d.P + d.Out * (1 - u);
                alpha = 1 - u;
                moving = true;
                behind = u > 0.4f;
                facing = d.Out.X >= 0 ? -1 : 1;
                rustle = MathF.Sin(t * 30f) * u * 0.6f;
            }
            else if (t < wander + 1.4f)
                rustle = MathF.Sin(t * 40f) * (1 - (t - wander - 0.8f) / 0.6f) * 0.5f;
        }
        rustle += MathF.Sin(time * 1.3f + d.Seed) * 0.08f; // the wind
        return new Pose(at, alpha, moving, behind, facing, rustle);
    }

    private void DrawDen(Den d, float fade)
    {
        float bush = 0.05f * Cell / Px; // den size in screen pixels
        Pose q = PoseOf(d);
        float alpha = q.Alpha * fade;
        if (d.Beast is Kind beast && alpha > 0.01f && q.Behind)
            DrawBeast(beast, q.At, q.Facing, q.Moving, alpha, d);
        DrawHome(node, Transform2D.Identity, d, bush, q.Rustle, fade);
        if (d.Beast is Kind beast2 && alpha > 0.01f && !q.Behind)
            DrawBeast(beast2, q.At, q.Facing, q.Moving, alpha, d);
    }

    // --- What a walker meets: dens stand in the way, and in front of whoever is behind them --------

    /// <summary>A den's size, in map units.</summary>
    private float DenSize => 0.05f * Cell;

    private IEnumerable<Den> DensNear(Vector2 at, float reach)
    {
        int x0 = (int)MathF.Floor((at.X - reach) / Cell), x1 = (int)MathF.Floor((at.X + reach) / Cell);
        int y0 = (int)MathF.Floor((at.Y - reach) / Cell), y1 = (int)MathF.Floor((at.Y + reach) / Cell);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                foreach (Den d in CellAt(x, y).Dens)
                    if (d.P.DistanceSquaredTo(at) < reach * reach)
                        yield return d;
    }

    /// <summary>Is <paramref name="q"/> inside a bush, a thicket of thorns or a pile of rocks (reeds are walked through)?</summary>
    public bool Blocks(Vector2 q, float feet)
    {
        float s = DenSize;
        foreach (Den d in DensNear(q, s * 2f))
        {
            if (d.Home == Home.Reeds)
                continue;
            Vector2 v = q - d.P;
            float ax = s * 0.8f + feet, ay = s * 0.3f + feet * 0.5f;
            if (v.X * v.X / (ax * ax) + v.Y * v.Y / (ay * ay) < 1f)
                return true;
        }
        return false;
    }

    /// <summary>How the life about a point slows a walker: wading through reeds.</summary>
    public float Drag(Vector2 q)
    {
        float s = DenSize;
        foreach (Den d in DensNear(q, s * 1.2f))
            if (d.Home == Home.Reeds)
                return 0.7f;
        return 1f;
    }

    /// <summary>
    /// Draws again, onto the map's canvas, the dens standing in front of someone at <paramref name="feet"/> whose
    /// figure covers <paramref name="figure"/> on screen, so they pass behind a bush rather than over it.
    /// True when one was drawn.
    /// </summary>
    public bool DrawInFront(CanvasItem ci, Func<Vector2, Vector2> toScreen, float scale, Vector2 feet, Rect2 figure)
    {
        if (ppc < BeastsFrom)
            return false;
        float fade = Smooth(BeastsFrom, BeastsFrom * 1.5f, ppc);
        float s = DenSize, bush = s / Px;
        var xf = new Transform2D(0f, new Vector2(scale, scale), 0f, toScreen(Vector2.Zero));
        bool drew = false;
        foreach (Den d in DensNear(feet, s * 3f).OrderBy(d => d.P.Y))
        {
            if (d.P.Y <= feet.Y)
                continue;
            float w = d.Home == Home.Rocks ? 0.95f : 1.1f, h = d.Home == Home.Reeds ? 1.3f : 1.15f;
            var art = new Rect2(toScreen(d.P + new Vector2(-w * s, -h * s)), new Vector2(w * 2f, h) * s * scale);
            if (!art.Intersects(figure))
                continue;
            DrawHome(ci, xf, d, bush, PoseOf(d).Rustle, fade);
            drew = true;
        }
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        return drew;
    }

    private void DrawHome(CanvasItem ci, Transform2D xf, Den d, float s, float rustle, float fade)
    {
        float px = Px;
        void At(Vector2 pos, float rot, Vector2 sc) => ci.DrawSetTransformMatrix(xf * new Transform2D(rot, sc, 0f, pos));
        At(d.P, rustle * 0.05f, new Vector2(px, px));
        Color A(Color c, float a = 1f) => new(c, c.A * a * fade);
        Color ink = A(Palette.Ink, 0.9f);
        switch (d.Home)
        {
            case Home.Bush:
            case Home.Thorns:
                {
                    bool thorn = d.Home == Home.Thorns;
                    Color dark = thorn ? Palette.Hex(0x2a1c1a) : Palette.Hex(0x1f3519), mid = thorn ? Palette.Hex(0x3e2622) : Palette.Hex(0x34552a), lit = thorn ? Palette.Hex(0x5a302a) : Palette.Hex(0x4f7a3a);
                    At(d.P + new Vector2(s * 0.15f, s * 0.15f) * px, 0, new Vector2(px, px * 0.4f));
                    ci.DrawCircle(Vector2.Zero, s * 0.9f, A(new Color(0, 0, 0, 0.35f)));
                    At(d.P, rustle * 0.05f, new Vector2(px, px));
                    var blobs = new[] { new Vector3(-0.45f, -0.25f, 0.5f), new Vector3(0.45f, -0.22f, 0.48f), new Vector3(0f, -0.5f, 0.58f), new Vector3(-0.15f, -0.1f, 0.5f), new Vector3(0.2f, -0.05f, 0.45f) };
                    foreach (var b in blobs)
                        ci.DrawCircle(new Vector2(b.X * s + rustle * s * 0.08f * -b.Y, b.Y * s), b.Z * s + 1.2f, ink);
                    foreach (var b in blobs)
                        ci.DrawCircle(new Vector2(b.X * s + rustle * s * 0.08f * -b.Y, b.Y * s), b.Z * s, A(dark));
                    foreach (var b in blobs)
                        ci.DrawCircle(new Vector2(b.X * s - b.Z * s * 0.15f + rustle * s * 0.1f * -b.Y, b.Y * s - b.Z * s * 0.2f), b.Z * s * 0.7f, A(mid));
                    foreach (var b in blobs)
                        ci.DrawCircle(new Vector2(b.X * s - b.Z * s * 0.3f + rustle * s * 0.12f * -b.Y, b.Y * s - b.Z * s * 0.38f), b.Z * s * 0.32f, A(lit));
                    if (thorn)
                        for (int i = 0; i < 4; i++)
                        {
                            float a = -2.6f + i * 0.6f;
                            Vector2 from = new(MathF.Cos(a) * s * 0.4f, -s * 0.3f + MathF.Sin(a) * s * 0.3f);
                            ci.DrawLine(from, from * 1.9f, A(Palette.Hex(0x8a2a14)), Math.Max(1f, s * 0.06f), true);
                        }
                    else if ((d.Seed & 3) == 0)
                        for (int i = 0; i < 3; i++) // berries
                            ci.DrawCircle(new Vector2((-0.3f + 0.3f * i) * s, (-0.35f + 0.12f * (i % 2)) * s), Math.Max(1f, s * 0.07f), A(Palette.Hex(0xb0302a)));
                    break;
                }
            case Home.Reeds:
                {
                    Color stem = Palette.Hex(0x6d7a3e), head = Palette.Hex(0x5a3a22);
                    for (int i = 0; i < 7; i++)
                    {
                        float x = (-0.5f + i / 6f) * s, hgt = s * (0.8f + 0.4f * ((i * 37 + d.Seed) % 5) / 5f);
                        Vector2 top = new(x + rustle * s * 0.25f + MathF.Sin(time * 2f + i) * s * 0.04f, -hgt);
                        ci.DrawLine(new Vector2(x, 0), top, ink, Math.Max(1.6f, s * 0.09f), true);
                        ci.DrawLine(new Vector2(x, 0), top, A(stem), Math.Max(1f, s * 0.05f), true);
                        if (i % 2 == 0)
                            ci.DrawLine(top, top + new Vector2(0, s * 0.22f), A(head), Math.Max(1.4f, s * 0.09f), true);
                    }
                    break;
                }
            case Home.Rocks:
                {
                    Color lit = Palette.Hex(0x8a8276), dark = Palette.Hex(0x4a453e);
                    void Stone(Vector2 c, float r)
                    {
                        var pts = new[] { c + new Vector2(-r, 0), c + new Vector2(-r * 0.7f, -r * 0.75f), c + new Vector2(r * 0.1f, -r), c + new Vector2(r * 0.8f, -r * 0.55f), c + new Vector2(r, 0) };
                        ci.DrawColoredPolygon(pts.Select(q => q + (q - c - new Vector2(0, -r * 0.4f)).Normalized() * 1.2f).ToArray(), ink);
                        ci.DrawColoredPolygon(pts, A(dark));
                        ci.DrawColoredPolygon(new[] { pts[0], pts[1], pts[2], c + new Vector2(0, -r * 0.3f) }, A(lit));
                    }
                    At(d.P + new Vector2(s * 0.2f, 0) * px, 0, new Vector2(px, px * 0.35f));
                    ci.DrawCircle(Vector2.Zero, s * 0.9f, A(new Color(0, 0, 0, 0.3f)));
                    At(d.P, 0, new Vector2(px, px));
                    Stone(new Vector2(-s * 0.35f, 0), s * 0.5f);
                    Stone(new Vector2(s * 0.3f, s * 0.05f), s * 0.42f);
                    Stone(new Vector2(0, -s * 0.15f), s * 0.6f);
                    break;
                }
        }
        ci.DrawSetTransformMatrix(xf);
    }

    private void DrawBeast(Kind kind, Vector2 at, float facing, bool moving, float alpha, Den d)
    {
        var ci = node;
        float px = Px;
        // A beast's length in screen pixels: about a person's height for a wolf, bigger near danger.
        float L = Cell * WorldScale.Person * d.Size / px * kind switch
        {
            Kind.Tiger or Kind.Leopard => 1.25f,
            Kind.Deer or Kind.Hound => 1.05f,
            Kind.Boar or Kind.Goat => 0.85f,
            Kind.Serpent => 1.2f,
            Kind.Scorpion => 0.55f,
            Kind.Crane => 0.9f,
            _ => 1f,
        };
        float walk = moving ? time * 9f + d.Seed : 0f;
        float bob = moving ? MathF.Abs(MathF.Sin(walk)) * L * 0.025f : MathF.Sin(time * 2f + d.Seed) * L * 0.006f;
        Color A(Color c) => new(c, c.A * alpha);

        // Shadow, then a spirit beast's glow.
        ci.DrawSetTransform(at, 0, new Vector2(px, px * 0.35f));
        ci.DrawCircle(Vector2.Zero, L * 0.42f, A(new Color(0, 0, 0, 0.35f)));
        if (d.Spirit >= 3 && kind != Kind.Scorpion)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(time * 2.4f + d.Seed);
            Color glow = kind == Kind.Hound ? Palette.Hex(0xd04a20) : Palette.Hex(0x8fdcef);
            ci.DrawCircle(Vector2.Zero, L * (0.6f + 0.12f * pulse), A(new Color(glow, 0.18f + 0.1f * pulse)));
        }
        ci.DrawSetTransform(at - new Vector2(0, bob * px), 0, new Vector2(px * facing, px));

        Beasts.Draw(ci, kind switch
        {
            Kind.Wolf => Beasts.Wolf,
            Kind.Deer => Beasts.Deer,
            Kind.Boar => Beasts.Boar,
            Kind.Tiger => Beasts.Tiger,
            Kind.Leopard => Beasts.Leopard,
            Kind.Goat => Beasts.Goat,
            Kind.Hound => Beasts.Hound,
            Kind.Serpent => Beasts.Serpent,
            Kind.Scorpion => Beasts.Scorpion,
            _ => Beasts.Crane,
        }, L, walk, moving, time + d.Seed, alpha);
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    // --- Water, smoke, birds --------------------------------------------------------------------

    private void DrawRipple(Ripple r, float fade)
    {
        float t = (time + r.Phase) % r.Period;
        if (t > 2.2f)
            return;
        float u = t / 2.2f, px = Px;
        float R = Cell * 0.06f / px;
        node.DrawSetTransform(r.P, 0, new Vector2(px, px * 0.45f));
        var white = new Color(0.85f, 0.92f, 1f);
        node.DrawArc(Vector2.Zero, R * (0.3f + u), 0, MathF.Tau, 24, new Color(white, 0.55f * (1 - u) * fade), 1.5f, true);
        if (u > 0.25f)
            node.DrawArc(Vector2.Zero, R * (0.3f + (u - 0.25f) * 1.2f), 0, MathF.Tau, 24, new Color(white, 0.35f * (1 - u) * fade), 1.2f, true);
        node.DrawSetTransform(r.P, 0, new Vector2(px, px));
        if (u < 0.35f)
        {
            // The fish, mid-leap.
            float a = u / 0.35f;
            Vector2 f = new(-R * 0.6f + R * 1.2f * a, -MathF.Sin(a * MathF.PI) * R * 0.9f);
            node.DrawSetTransform(r.P + f * px, (a - 0.5f) * 1.6f, new Vector2(px, px));
            node.DrawColoredPolygon(new[] { new Vector2(-R * 0.3f, 0), new Vector2(0, -R * 0.1f), new Vector2(R * 0.3f, 0), new Vector2(0, R * 0.1f) }, new Color(Palette.Hex(0xc8d4dc), fade));
            node.DrawColoredPolygon(new[] { new Vector2(-R * 0.3f, 0), new Vector2(-R * 0.45f, -R * 0.12f), new Vector2(-R * 0.45f, R * 0.12f) }, new Color(Palette.Hex(0x8aa0ac), fade));
        }
        node.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private void DrawSmoke()
    {
        float px = Px;
        float fade = Smooth(SkyFrom, SkyFrom * 1.6f, ppc);
        foreach (Place p in atlas.Places)
        {
            int chimneys = p.Type switch
            {
                LocationType.City => 3,
                LocationType.MortalTown => 2,
                LocationType.ClanEstate or LocationType.SectGate => 1,
                _ => 0,
            };
            if (chimneys == 0 || !view.Grow(Cell).HasPoint(p.P))
                continue;
            float size = WorldScale.PlaceSize(p.Type) * Cell;
            for (int k = 0; k < chimneys; k++)
            {
                float h1 = Noise.Hash(p.Id, k, 911), h2 = Noise.Hash(k, p.Id, 912);
                Vector2 from = p.P + new Vector2((h1 - 0.5f) * size * 0.6f, -size * (0.25f + 0.15f * h2));
                for (int i = 0; i < 6; i++)
                {
                    float u = ((time * 0.22f + h2 + i / 6f) % 1f);
                    Vector2 q = from + new Vector2(MathF.Sin(u * 3f + h1 * 6f) * Cell * 0.02f + u * Cell * 0.08f, -u * Cell * 0.3f);
                    float r = Math.Max(1.5f * px, Cell * (0.012f + 0.035f * u));
                    node.DrawCircle(q, r, new Color(0.78f, 0.76f, 0.72f, 0.32f * (1 - u) * MathF.Min(1, u * 6f) * fade));
                }
            }
        }
    }

    private void DrawBirds(int x0, int y0, int x1, int y1)
    {
        float px = Px;
        float fade = Smooth(SkyFrom, SkyFrom * 1.6f, ppc);
        uint seed = (uint)atlas.Land.Seed;
        const int Block = 6; // one flock may cross each block of 6×6 cells
        float span = Block * Cell;
        for (int by = (int)MathF.Floor(y0 / (float)Block) - 1; by <= y1 / Block + 1; by++)
            for (int bx = (int)MathF.Floor(x0 / (float)Block) - 1; bx <= x1 / Block + 1; bx++)
            {
                float r1 = Noise.Hash(bx, by, seed + 401);
                if (r1 > 0.45f)
                    continue;
                float r2 = Noise.Hash(by, bx, seed + 402), r3 = Noise.Hash(bx + by, bx - by, seed + 403);
                float ang = r2 * MathF.Tau;
                Vector2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
                float speed = Cell * (0.25f + 0.2f * r3);
                float u = (time * speed / (span * 2f) + r3) % 1f;
                Vector2 centre = new Vector2((bx + 0.5f) * span, (by + 0.5f) * span) + dir * (u - 0.5f) * span * 2f;
                if (atlas.Shader.Height(centre.X, centre.Y, false) < -1.5f)
                    continue; // they keep near land
                int n = 3 + (int)(r1 * 10) % 5;
                float bird = Math.Max(4f, Cell * 0.03f / px);
                Vector2 side = new(-dir.Y, dir.X);
                for (int i = 0; i < n; i++)
                {
                    int row = (i + 1) / 2;
                    float sgn = i % 2 == 0 ? 1 : -1;
                    Vector2 p = centre - dir * row * bird * 1.6f * px + side * sgn * row * bird * 1.3f * px;
                    if (!view.Grow(Cell).HasPoint(p))
                        continue;
                    float flap = MathF.Sin(time * 9f + i * 1.7f + r2 * 10f);
                    // The shadow far below, then the bird.
                    Vector2 sh = p + new Vector2(Cell * 0.12f, Cell * 0.22f);
                    Wings(sh, bird * 0.9f, flap, new Color(0, 0, 0, 0.18f * fade), 1.4f);
                    Wings(p, bird, flap, new Color(Palette.Ink, 0.85f * fade), 2.2f);
                    Wings(p, bird, flap, new Color(Palette.Hex(0x3a3530), 0.95f * fade), 1.2f);
                }
            }

        void Wings(Vector2 p, float s, float flap, Color c, float w)
        {
            node.DrawSetTransform(p, 0, new Vector2(px, px));
            float lift = flap * s * 0.35f;
            var left = new[] { new Vector2(-s, -lift), new Vector2(-s * 0.45f, -s * 0.25f - lift * 0.4f), Vector2.Zero };
            var right = new[] { Vector2.Zero, new Vector2(s * 0.45f, -s * 0.25f - lift * 0.4f), new Vector2(s, -lift) };
            node.DrawPolyline(left, c, w, true);
            node.DrawPolyline(right, c, w, true);
            node.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private static float Ease(float t) => t * t * (3 - 2 * t);
}
