using Godot;
using Wanderer.Core;

namespace Wanderer.View;

/// <summary>
/// Beasts of the land, drawn in local screen pixels with their feet at the origin, facing right, about
/// <c>L</c> pixels long. The caller's transform places, scales and turns them.
/// </summary>
internal static class Beasts
{
    internal enum Plan { Four, Serpent, Scorpion, Crane, Bird, Dragon, Spider, Insect, Centipede, Ape, Ghost, Turtle }

    /// <summary>
    /// How a beast is drawn. Size scales the whole beast; Aura sends motes of that colour up off it; Plates lays
    /// scales over the back; NoseHorn puts a horn on the snout; Ruff a mane round the head; Plumes long tail plumes
    /// (birds) or a crest; Wings wings (insects, wyverns); Leafy a crown of leaves (treants); Peak a little crag on a
    /// shell; Blades a mantis's raised forelegs.
    /// </summary>
    internal sealed record Spec(Plan Plan, Color Coat, Color Belly, Color Dark,
        float Leg = 0.32f, float Body = 0.3f, float Ears = 1f, bool Bushy = false, bool Stripes = false, bool Spots = false,
        bool Antlers = false, bool Horns = false, bool Tusks = false, bool Mane = false, bool Embers = false, float Tail = 0.35f,
        float Size = 1f, Color? Aura = null, bool Plates = false, bool NoseHorn = false, bool Ruff = false, bool Plumes = false,
        bool Wings = false, bool Leafy = false, bool Peak = false, bool Blades = false);

    public static readonly Spec Wolf = new(Plan.Four, Palette.Hex(0x7d7a74), Palette.Hex(0xc9c2b4), Palette.Hex(0x3e3b38), Bushy: true, Ears: 1.2f);
    public static readonly Spec Deer = new(Plan.Four, Palette.Hex(0x9a6a3e), Palette.Hex(0xe0cfae), Palette.Hex(0x5a3a20), Leg: 0.42f, Body: 0.26f, Antlers: true, Tail: 0.1f, Spots: true);
    public static readonly Spec Boar = new(Plan.Four, Palette.Hex(0x4e3a2c), Palette.Hex(0x6e5444), Palette.Hex(0x2a1e16), Leg: 0.22f, Body: 0.38f, Tusks: true, Mane: true, Ears: 0.8f, Tail: 0.15f);
    public static readonly Spec Tiger = new(Plan.Four, Palette.Hex(0xc8782a), Palette.Hex(0xf0e2c4), Palette.Hex(0x1e140c), Leg: 0.3f, Body: 0.3f, Stripes: true, Tail: 0.5f, Ears: 0.8f);
    public static readonly Spec Leopard = new(Plan.Four, Palette.Hex(0xd8d6ce), Palette.Hex(0xf4f2ec), Palette.Hex(0x3a3836), Leg: 0.28f, Body: 0.27f, Spots: true, Tail: 0.6f, Ears: 0.8f);
    public static readonly Spec Goat = new(Plan.Four, Palette.Hex(0xb8b0a0), Palette.Hex(0xe2dccc), Palette.Hex(0x4a443a), Leg: 0.34f, Body: 0.3f, Horns: true, Tail: 0.08f);
    public static readonly Spec Hound = new(Plan.Four, Palette.Hex(0x2e1c1c), Palette.Hex(0x4a2a24), Palette.Hex(0x120a0a), Leg: 0.34f, Bushy: true, Ears: 1.3f, Embers: true);
    public static readonly Spec Serpent = new(Plan.Serpent, Palette.Hex(0x4a6a34), Palette.Hex(0xc8c27a), Palette.Hex(0x22301a));
    public static readonly Spec Scorpion = new(Plan.Scorpion, Palette.Hex(0x8a5a2a), Palette.Hex(0xb8844a), Palette.Hex(0x3a2412));
    public static readonly Spec Crane = new(Plan.Crane, Palette.Hex(0xeeeae0), Palette.Hex(0xffffff), Palette.Hex(0x1a1a1a));

    // The rest of the game's spirit beasts.
    public static readonly Spec Lion = new(Plan.Four, Palette.Hex(0xc8963e), Palette.Hex(0xead6a8), Palette.Hex(0x6a3a1a), Leg: 0.31f, Body: 0.31f, Ruff: true, Tail: 0.5f, Ears: 0.7f);
    public static readonly Spec Fox = new(Plan.Four, Palette.Hex(0xc8642a), Palette.Hex(0xf2e6d4), Palette.Hex(0x3a1e10), Leg: 0.26f, Body: 0.24f, Bushy: true, Ears: 1.5f, Tail: 0.6f);
    public static readonly Spec Rhino = new(Plan.Four, Palette.Hex(0x7e7a72), Palette.Hex(0x9a968c), Palette.Hex(0x3a3834), Leg: 0.24f, Body: 0.42f, NoseHorn: true, Plates: true, Ears: 0.7f, Tail: 0.12f, Size: 1.15f);
    public static readonly Spec Pangolin = new(Plan.Four, Palette.Hex(0x7a6a48), Palette.Hex(0xb8a47a), Palette.Hex(0x3a3020), Leg: 0.16f, Body: 0.32f, Plates: true, Ears: 0.5f, Tail: 0.5f);
    public static readonly Spec Qilin = new(Plan.Four, Palette.Hex(0x4a8a6a), Palette.Hex(0xe8d8a0), Palette.Hex(0x1e3a2a), Leg: 0.42f, Body: 0.27f, Horns: true, Plates: true, Mane: true, Tail: 0.4f, Aura: Palette.Hex(0xffd27a));
    public static readonly Spec Cat = new(Plan.Four, Palette.Hex(0xf0ece4), Palette.Hex(0xfaf8f2), Palette.Hex(0x1a1a1a), Leg: 0.26f, Body: 0.25f, Spots: true, Tail: 0.55f, Ears: 1.1f, Size: 0.8f);
    public static readonly Spec Behemoth = new(Plan.Four, Palette.Hex(0x4a3a32), Palette.Hex(0x6a564a), Palette.Hex(0x1e1612), Leg: 0.26f, Body: 0.44f, Horns: true, Tusks: true, Plates: true, Ears: 0.6f, Tail: 0.15f, Size: 1.35f);
    public static readonly Spec Bird = new(Plan.Bird, Palette.Hex(0x3a3a40), Palette.Hex(0x5a5a62), Palette.Hex(0x16161a));
    public static readonly Spec Eagle = new(Plan.Bird, Palette.Hex(0x7a5a3a), Palette.Hex(0xeae2d2), Palette.Hex(0x2a1a10));
    public static readonly Spec Phoenix = new(Plan.Bird, Palette.Hex(0xd0402a), Palette.Hex(0xf0b030), Palette.Hex(0x5a1a10), Plumes: true, Aura: Palette.Hex(0xffa040), Size: 1.15f);
    public static readonly Spec Dragon = new(Plan.Dragon, Palette.Hex(0x3a6a8a), Palette.Hex(0xd8c890), Palette.Hex(0x16303e), Horns: true, Size: 1.3f);
    public static readonly Spec Spider = new(Plan.Spider, Palette.Hex(0x3a3a44), Palette.Hex(0x5a5a68), Palette.Hex(0x16161c));
    public static readonly Spec Mantis = new(Plan.Insect, Palette.Hex(0x6a9a4a), Palette.Hex(0xa8c878), Palette.Hex(0x2a3a1a), Blades: true);
    public static readonly Spec Cicada = new(Plan.Insect, Palette.Hex(0xb8902a), Palette.Hex(0xe8d070), Palette.Hex(0x4a3410), Wings: true);
    public static readonly Spec Centipede = new(Plan.Centipede, Palette.Hex(0x7a2a1e), Palette.Hex(0xc8a040), Palette.Hex(0x2a0e0a));
    public static readonly Spec Ape = new(Plan.Ape, Palette.Hex(0x5a5048), Palette.Hex(0xb8a48a), Palette.Hex(0x2a2420));
    public static readonly Spec Treant = new(Plan.Ape, Palette.Hex(0x6a5034), Palette.Hex(0x8a6a44), Palette.Hex(0x2e2014), Leafy: true, Size: 1.25f);
    public static readonly Spec Demon = new(Plan.Ape, Palette.Hex(0x8a2a22), Palette.Hex(0xb84a3a), Palette.Hex(0x2a0a08), Horns: true, Embers: true);
    public static readonly Spec Ghost = new(Plan.Ghost, Palette.Hex(0xc8d4dc), Palette.Hex(0xeef4f8), Palette.Hex(0x1a2028));
    public static readonly Spec Turtle = new(Plan.Turtle, Palette.Hex(0x5a6a3a), Palette.Hex(0xb8a878), Palette.Hex(0x26301a), Size: 1.2f);

    private static Color Ink => Palette.Ink;

    public static void Draw(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, float alpha)
    {
        Color A(Color c) => new(c, c.A * alpha);
        L *= s.Size;
        switch (s.Plan)
        {
            case Plan.Four: Four(ci, s, L, walk, moving, time, A); break;
            case Plan.Serpent: SerpentShape(ci, s, L, time, moving, A); break;
            case Plan.Scorpion: ScorpionShape(ci, s, L, walk, time, A); break;
            case Plan.Crane: CraneShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Bird: BirdShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Dragon: DragonShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Spider: SpiderShape(ci, s, L, walk, time, A); break;
            case Plan.Insect: InsectShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Centipede: CentipedeShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Ape: ApeShape(ci, s, L, walk, moving, time, A); break;
            case Plan.Ghost: GhostShape(ci, s, L, time, A); break;
            case Plan.Turtle: TurtleShape(ci, s, L, walk, moving, time, A); break;
        }
        if (s.Aura is { } aura)
            for (int i = 0; i < 4; i++)
            {
                float u = (time * 0.6f + i / 4f) % 1f;
                Vector2 f = new(-L * 0.3f + i * L * 0.2f + MathF.Sin(time * 2f + i) * L * 0.03f, -L * 0.25f - u * L * 0.45f);
                ci.DrawCircle(f, Math.Max(1f, L * 0.028f * (1 - u)), A(new Color(aura, 0.75f * (1 - u))));
            }
    }

    /// <summary>Fills a shape with an ink edge about a pixel wide.</summary>
    private static void Shape(CanvasItem ci, Vector2[] pts, Color fill, Func<Color, Color> A, float edge = 1.1f)
    {
        Vector2 mid = Vector2.Zero;
        foreach (var q in pts) mid += q;
        mid /= pts.Length;
        ci.DrawColoredPolygon(pts.Select(q => q + (q - mid).Normalized() * edge).ToArray(), A(Ink));
        ci.DrawColoredPolygon(pts, A(fill));
    }

    private static Vector2[] Ellipse(Vector2 c, float rx, float ry, int n = 16, float tilt = 0f)
    {
        var pts = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * MathF.Tau / n;
            var p = new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
            pts[i] = c + p.Rotated(tilt);
        }
        return pts;
    }

    private static void Four(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float legH = L * s.Leg, bodyH = L * s.Body;
        float lw = Math.Max(1.6f, L * 0.07f);
        Vector2 body = new(0, -legH - bodyH * 0.45f);
        float bx = L * 0.32f;
        Vector2 hip = body + new Vector2(-bx * 0.8f, bodyH * 0.25f), chest = body + new Vector2(bx * 0.8f, bodyH * 0.25f);

        void Leg(Vector2 top, float phase, bool far)
        {
            float swing = moving ? MathF.Sin(walk + phase) * L * 0.09f : 0f;
            float lift = moving ? MathF.Max(0, MathF.Cos(walk + phase)) * L * 0.04f : 0f;
            Vector2 knee = top + new Vector2(swing * 0.5f, legH * 0.55f);
            Vector2 foot = new(top.X + swing, -lift);
            Color c = far ? s.Dark : s.Coat.Darkened(0.12f);
            ci.DrawPolyline(new[] { top, knee, foot }, A(Ink), lw + 2f, true);
            ci.DrawPolyline(new[] { top, knee, foot }, A(c), lw, true);
        }

        // Far legs, tail, body, near legs, head.
        Leg(hip + new Vector2(L * 0.04f, 0), MathF.PI, true);
        Leg(chest + new Vector2(L * 0.04f, 0), 0f, true);

        float wag = MathF.Sin(time * (moving ? 6f : 2f)) * 0.25f;
        Vector2 tailRoot = body + new Vector2(-bx * 1.05f, -bodyH * 0.2f);
        if (s.Bushy)
            Shape(ci, Ellipse(tailRoot + new Vector2(-L * s.Tail * 0.5f, L * 0.02f + wag * L * 0.08f), L * s.Tail * 0.5f, L * 0.08f, 12, 0.5f + wag), s.Coat.Darkened(0.08f), A);
        else if (s.Tail > 0.12f)
        {
            var tail = new[] { tailRoot, tailRoot + new Vector2(-L * s.Tail * 0.5f, L * 0.05f), tailRoot + new Vector2(-L * s.Tail, -L * 0.08f + wag * L * 0.15f) };
            ci.DrawPolyline(tail, A(Ink), lw + 1.6f, true);
            ci.DrawPolyline(tail, A(s.Coat), lw * 0.75f, true);
            if (s.Stripes)
                ci.DrawCircle(tail[2], lw * 0.6f, A(s.Dark));
        }
        else
            Shape(ci, Ellipse(tailRoot + new Vector2(-L * 0.03f, 0), L * 0.05f, L * 0.035f, 8), s.Belly, A);

        var torso = Ellipse(body, bx * 1.12f, bodyH * 0.5f, 20);
        Shape(ci, torso, s.Coat, A);
        ci.DrawColoredPolygon(Ellipse(body + new Vector2(0, bodyH * 0.22f), bx * 0.85f, bodyH * 0.22f, 14), A(s.Belly));
        ci.DrawColoredPolygon(Ellipse(body + new Vector2(-bx * 0.1f, -bodyH * 0.22f), bx * 0.8f, bodyH * 0.16f, 14), A(new Color(s.Coat.Lightened(0.2f), 0.6f)));
        if (s.Mane)
            for (int i = 0; i < 6; i++)
            {
                Vector2 b = body + new Vector2(-bx * 0.5f + i * bx * 0.25f, -bodyH * 0.45f);
                ci.DrawLine(b, b + new Vector2(-L * 0.02f, -L * 0.06f), A(s.Dark), lw * 0.8f, true);
            }
        if (s.Stripes)
            for (int i = 0; i < 5; i++)
            {
                float x = body.X - bx * 0.8f + i * bx * 0.38f;
                ci.DrawPolyline(new[] { new Vector2(x, body.Y - bodyH * 0.48f), new Vector2(x + L * 0.03f, body.Y - bodyH * 0.1f), new Vector2(x - L * 0.01f, body.Y + bodyH * 0.15f) }, A(s.Dark), lw * 0.7f, true);
            }
        if (s.Spots)
            for (int i = 0; i < 7; i++)
            {
                float x = body.X - bx * 0.75f + (i % 4) * bx * 0.45f + (i / 4) * bx * 0.2f;
                float y = body.Y - bodyH * (0.25f - 0.2f * (i / 4));
                ci.DrawCircle(new Vector2(x, y), Math.Max(0.8f, L * 0.022f), A(s.Antlers ? s.Belly : s.Dark));
            }
        if (s.Plates)
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 5 - row; i++)
                {
                    Vector2 c = body + new Vector2(-bx * 0.8f + i * bx * 0.4f + row * bx * 0.2f, -bodyH * (0.32f - row * 0.22f));
                    var arc = new[] { c + new Vector2(-L * 0.045f, 0), c + new Vector2(0, -L * 0.035f), c + new Vector2(L * 0.045f, 0) };
                    ci.DrawPolyline(arc, A(s.Dark), Math.Max(1f, lw * 0.45f), true);
                }

        Leg(hip, 0f, false);
        Leg(chest, MathF.PI, false);

        // Head on a neck; a grazing beast lowers it when still.
        bool grazing = !moving && s.Antlers | s.Horns && MathF.Sin(time * 0.7f) > 0.3f;
        Vector2 neck = chest + new Vector2(L * 0.08f, -bodyH * 0.55f);
        Vector2 head = grazing ? chest + new Vector2(L * 0.24f, legH * 0.55f) : neck + new Vector2(L * 0.12f, -L * (s.Antlers ? 0.16f : 0.08f));
        ci.DrawLine(chest + new Vector2(0, -bodyH * 0.2f), head, A(Ink), L * 0.15f + 2f, true);
        ci.DrawLine(chest + new Vector2(0, -bodyH * 0.2f), head, A(s.Coat), L * 0.15f, true);
        float hr = L * 0.11f;
        if (s.Antlers)
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 b = head + new Vector2(-hr * 0.3f + side * hr * 0.25f, -hr * 0.7f);
                var beam = new[] { b, b + new Vector2(-hr * 0.4f, -hr * 1.2f), b + new Vector2(-hr * 0.1f, -hr * 2.1f) };
                ci.DrawPolyline(beam, A(Ink), lw + 1.4f, true);
                ci.DrawPolyline(beam, A(Palette.Hex(0xd8c8a0)), lw * 0.6f, true);
                ci.DrawLine(beam[1], beam[1] + new Vector2(hr * 0.6f, -hr * 0.4f), A(Palette.Hex(0xd8c8a0)), lw * 0.5f, true);
            }
        if (s.Horns)
        {
            var horn = new[] { head + new Vector2(-hr * 0.2f, -hr * 0.6f), head + new Vector2(-hr * 0.9f, -hr * 1.3f), head + new Vector2(-hr * 1.4f, -hr * 0.7f) };
            ci.DrawPolyline(horn, A(Ink), lw + 1.6f, true);
            ci.DrawPolyline(horn, A(Palette.Hex(0x8a7a5a)), lw * 0.8f, true);
        }
        // Ears.
        Vector2 ear = head + new Vector2(-hr * 0.35f, -hr * 0.65f);
        Shape(ci, new[] { ear + new Vector2(-hr * 0.3f, 0), ear + new Vector2(-hr * 0.05f, -hr * 0.75f * s.Ears), ear + new Vector2(hr * 0.3f, 0) }, s.Coat.Darkened(0.1f), A, 0.9f);
        // A lion's ruff round the head.
        if (s.Ruff)
            Shape(ci, Ellipse(head + new Vector2(-hr * 0.35f, hr * 0.05f), hr * 1.55f, hr * 1.45f, 16), s.Dark.Lerp(s.Coat, 0.45f), A);
        // Skull and snout.
        Shape(ci, Ellipse(head, hr, hr * 0.85f, 14), s.Coat, A);
        float snoutLen = s.Plan == Plan.Four && s.Tusks ? 0.75f : s.Stripes || s.Spots && !s.Antlers ? 0.5f : 0.7f;
        Shape(ci, new[] { head + new Vector2(hr * 0.3f, -hr * 0.45f), head + new Vector2(hr * (1 + snoutLen), -hr * 0.05f), head + new Vector2(hr * (0.95f + snoutLen), hr * 0.35f), head + new Vector2(hr * 0.2f, hr * 0.6f) }, s.Belly, A, 0.9f);
        ci.DrawCircle(head + new Vector2(hr * (0.95f + snoutLen), hr * 0.02f), Math.Max(0.9f, hr * 0.16f), A(Ink));
        if (s.NoseHorn)
            Shape(ci, new[] { head + new Vector2(hr * (0.55f + snoutLen), -hr * 0.3f), head + new Vector2(hr * (0.85f + snoutLen), -hr * 1.25f), head + new Vector2(hr * (0.95f + snoutLen), -hr * 0.2f) }, Palette.Hex(0xd8ccb0), A, 0.8f);
        if (s.Tusks)
            ci.DrawLine(head + new Vector2(hr * 1.2f, hr * 0.35f), head + new Vector2(hr * 1.45f, -hr * 0.25f), A(Palette.Hex(0xf0e8d0)), Math.Max(1f, lw * 0.6f), true);
        if (s.Goatee())
            ci.DrawLine(head + new Vector2(hr * 0.9f, hr * 0.5f), head + new Vector2(hr * 0.8f, hr * 1.2f), A(s.Belly.Darkened(0.2f)), lw * 0.6f, true);
        // The eye: ember-red for a demon hound, glowing.
        Vector2 eye = head + new Vector2(hr * 0.35f, -hr * 0.2f);
        if (s.Embers)
        {
            float pulse = 0.6f + 0.4f * MathF.Sin(time * 5f);
            ci.DrawCircle(eye, hr * 0.42f, A(new Color(1f, 0.35f, 0.1f, 0.35f * pulse)));
            ci.DrawCircle(eye, Math.Max(1f, hr * 0.18f), A(Palette.Hex(0xff6a20)));
            for (int i = 0; i < 3; i++)
            {
                float u = (time * 0.8f + i / 3f) % 1f;
                Vector2 f = body + new Vector2(-bx + i * bx * 0.8f, -bodyH * 0.5f - u * L * 0.25f);
                ci.DrawCircle(f, Math.Max(1f, L * 0.03f * (1 - u)), A(new Color(1f, 0.45f, 0.1f, 0.8f * (1 - u))));
            }
        }
        else
            ci.DrawCircle(eye, Math.Max(0.8f, hr * 0.14f), A(Ink));
    }

    private static bool Goatee(this Spec s) => s.Horns;

    private static void SerpentShape(CanvasItem ci, Spec s, float L, float time, bool moving, Func<Color, Color> A)
    {
        int n = 14;
        var pts = new Vector2[n];
        float speed = moving ? 7f : 2f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)(n - 1);
            pts[i] = new Vector2((u - 0.6f) * L, -MathF.Sin(u * 9f - time * speed) * L * 0.07f * (0.4f + u * 0.6f) - L * 0.03f);
        }
        float w = Math.Max(2f, L * 0.09f);
        ci.DrawPolyline(pts, A(Ink), w + 2f, true);
        ci.DrawPolyline(pts, A(s.Coat), w, true);
        for (int i = 1; i < n - 1; i += 2)
            ci.DrawCircle(pts[i] + new Vector2(0, -w * 0.15f), w * 0.22f, A(s.Dark));
        Vector2 head = pts[n - 1];
        bool raised = MathF.Sin(time * 0.9f) > 0.2f;
        if (raised)
            head += new Vector2(0, -L * 0.08f);
        ci.DrawLine(pts[n - 2], head, A(s.Coat), w, true);
        Shape(ci, Ellipse(head + new Vector2(w * 0.4f, 0), w * 0.95f, w * 0.65f, 12), s.Coat, A);
        ci.DrawCircle(head + new Vector2(w * 0.7f, -w * 0.2f), Math.Max(0.8f, w * 0.16f), A(Palette.Hex(0xe0c020)));
        if ((int)(time * 2f) % 3 == 0)
            ci.DrawPolyline(new[] { head + new Vector2(w * 1.3f, 0), head + new Vector2(w * 1.9f, 0), head + new Vector2(w * 2.2f, -w * 0.25f) }, A(Palette.Hex(0xc02020)), Math.Max(0.8f, w * 0.15f), true);
    }

    private static void ScorpionShape(CanvasItem ci, Spec s, float L, float walk, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(1.2f, L * 0.06f);
        Vector2 body = new(0, -L * 0.12f);
        for (int i = 0; i < 4; i++)
            foreach (float side in new[] { -1f, 1f })
            {
                float x = body.X - L * 0.2f + i * L * 0.13f;
                float sw = MathF.Sin(walk * 1.5f + i + side) * L * 0.03f;
                ci.DrawPolyline(new[] { new Vector2(x, body.Y), new Vector2(x + sw + side * L * 0.04f, body.Y + L * 0.06f), new Vector2(x + sw, 0) }, A(s.Dark), lw, true);
            }
        Shape(ci, Ellipse(body, L * 0.3f, L * 0.11f, 14), s.Coat, A);
        // The tail curls up over the back, the sting poised.
        float poise = MathF.Sin(time * 1.6f) * 0.15f;
        var tail = new Vector2[6];
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.PI * (0.05f + i * 0.17f + poise * i / 6f);
            tail[i] = body + new Vector2(-L * 0.28f - MathF.Sin(a) * L * 0.18f, -MathF.Sin(a * 0.9f) * L * 0.35f + MathF.Cos(a) * L * 0.02f);
        }
        ci.DrawPolyline(tail, A(Ink), lw * 2.2f + 2f, true);
        ci.DrawPolyline(tail, A(s.Belly), lw * 2.2f, true);
        ci.DrawLine(tail[5], tail[5] + new Vector2(L * 0.08f, L * 0.05f), A(s.Dark), lw * 1.2f, true);
        // Claws ahead.
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 arm = body + new Vector2(L * 0.28f, side * L * 0.02f);
            Vector2 claw = arm + new Vector2(L * 0.18f, side * L * 0.05f - L * 0.02f);
            ci.DrawLine(arm, claw, A(s.Dark), lw * 1.2f, true);
            Shape(ci, Ellipse(claw + new Vector2(L * 0.04f, 0), L * 0.07f, L * 0.04f, 10), s.Coat, A, 0.8f);
        }
    }

    private static void CraneShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(1.2f, L * 0.045f);
        float legH = L * 0.45f;
        float step = moving ? MathF.Sin(walk * 0.7f) * L * 0.08f : 0f;
        Vector2 body = new(0, -legH - L * 0.1f);
        foreach (float ph in new[] { 0f, 1f })
        {
            float sw = ph == 0 ? step : -step;
            var leg = new[] { body + new Vector2(0, L * 0.06f), new Vector2(sw * 0.5f + L * 0.03f, -legH * 0.45f), new Vector2(sw, 0) };
            ci.DrawPolyline(leg, A(Ink), lw + 1.4f, true);
            ci.DrawPolyline(leg, A(Palette.Hex(0x3a3a3a)), lw, true);
        }
        // The body, black tail feathers behind.
        Shape(ci, new[] { body + new Vector2(-L * 0.32f, -L * 0.02f), body + new Vector2(-L * 0.1f, -L * 0.14f), body + new Vector2(L * 0.2f, -L * 0.1f), body + new Vector2(L * 0.22f, L * 0.04f), body + new Vector2(-L * 0.1f, L * 0.1f) }, s.Coat, A);
        ci.DrawColoredPolygon(new[] { body + new Vector2(-L * 0.32f, -L * 0.02f), body + new Vector2(-L * 0.16f, -L * 0.06f), body + new Vector2(-L * 0.12f, L * 0.08f) }, A(s.Dark));
        // Neck and head: up, or down pecking at the shallows.
        bool peck = !moving && MathF.Sin(time * 1.3f) > 0.5f;
        Vector2 headAt = peck ? new Vector2(L * 0.42f, -L * 0.04f) : body + new Vector2(L * 0.3f, -L * 0.42f);
        var neck = new[] { body + new Vector2(L * 0.18f, -L * 0.06f), (body + new Vector2(L * 0.18f, -L * 0.06f) + headAt) / 2 + new Vector2(peck ? L * 0.1f : -L * 0.06f, 0), headAt };
        ci.DrawPolyline(neck, A(Ink), lw * 1.6f + 2f, true);
        ci.DrawPolyline(neck, A(s.Coat), lw * 1.6f, true);
        ci.DrawLine(neck[1], headAt, A(s.Dark), lw * 1.3f, true);
        ci.DrawCircle(headAt, L * 0.05f + 1f, A(Ink));
        ci.DrawCircle(headAt, L * 0.05f, A(s.Coat));
        ci.DrawCircle(headAt + new Vector2(0, -L * 0.03f), L * 0.025f, A(Palette.Hex(0xc81e1e))); // the red crown
        Vector2 dir = peck ? new Vector2(0.3f, 1f).Normalized() : new Vector2(1f, 0.1f).Normalized();
        ci.DrawLine(headAt + dir * L * 0.04f, headAt + dir * L * 0.16f, A(Palette.Hex(0x6a6a4a)), Math.Max(1f, lw * 0.8f), true);
    }

    /// <summary>A bird on the ground: crow, eagle, raven, phoenix. Long plumes and a crest for the phoenixes.</summary>
    private static void BirdShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(1.2f, L * 0.04f);
        float hop = moving ? MathF.Abs(MathF.Sin(walk * 0.8f)) * L * 0.05f : 0f;
        float legH = L * 0.16f;
        Vector2 body = new(0, -legH - L * 0.15f - hop);
        foreach (float dx in new[] { -L * 0.04f, L * 0.05f })
        {
            var leg = new[] { body + new Vector2(dx, L * 0.1f), new Vector2(dx + L * 0.01f, -hop), new Vector2(dx + L * 0.07f, -hop) };
            ci.DrawPolyline(leg, A(Ink), lw + 1.2f, true);
            ci.DrawPolyline(leg, A(Palette.Hex(0xb08a3a)), lw, true);
        }
        // The tail: long trailing plumes, or a short fan.
        if (s.Plumes)
            for (int i = 0; i < 3; i++)
            {
                float sway = MathF.Sin(time * 1.5f + i) * L * 0.04f;
                var plume = new[] { body + new Vector2(-L * 0.2f, 0), body + new Vector2(-L * (0.45f + i * 0.06f), L * (0.02f + i * 0.04f) + sway), body + new Vector2(-L * (0.7f + i * 0.08f), L * (0.12f + i * 0.05f) + sway * 1.5f) };
                ci.DrawPolyline(plume, A(Ink), lw * 1.6f + 2f, true);
                ci.DrawPolyline(plume, A(i == 1 ? s.Belly : s.Coat), lw * 1.6f, true);
                ci.DrawCircle(plume[2], lw * 1.4f, A(s.Belly));
            }
        else
            Shape(ci, new[] { body + new Vector2(-L * 0.14f, -L * 0.04f), body + new Vector2(-L * 0.42f, L * 0.02f), body + new Vector2(-L * 0.4f, L * 0.1f), body + new Vector2(-L * 0.12f, L * 0.06f) }, s.Dark, A);
        Shape(ci, Ellipse(body, L * 0.25f, L * 0.15f, 16, -0.25f), s.Coat, A);
        ci.DrawColoredPolygon(Ellipse(body + new Vector2(L * 0.06f, L * 0.04f), L * 0.12f, L * 0.08f, 12, -0.25f), A(s.Belly));
        // The wing: folded, or beating when it moves.
        float beat = moving ? MathF.Sin(walk * 1.6f) : 0f;
        Vector2 sh = body + new Vector2(L * 0.08f, -L * 0.06f);
        var wing = beat > 0.2f
            ? new[] { sh, sh + new Vector2(-L * 0.18f, -L * 0.34f * beat), sh + new Vector2(-L * 0.36f, -L * 0.22f * beat), sh + new Vector2(-L * 0.2f, L * 0.02f) }
            : new[] { sh, sh + new Vector2(-L * 0.16f, -L * 0.04f), sh + new Vector2(-L * 0.36f, L * 0.06f), sh + new Vector2(-L * 0.12f, L * 0.1f) };
        Shape(ci, wing, s.Coat.Darkened(0.18f), A);
        // Head, beak and eye.
        Vector2 head = body + new Vector2(L * 0.24f, -L * 0.17f);
        if (s.Plumes)
            for (int i = 0; i < 3; i++)
                ci.DrawLine(head + new Vector2(-L * 0.02f, -L * 0.06f), head + new Vector2(-L * (0.06f + i * 0.04f), -L * (0.16f - i * 0.02f)), A(s.Belly), lw, true);
        Shape(ci, Ellipse(head, L * 0.085f, L * 0.075f, 12), s.Coat, A);
        Shape(ci, new[] { head + new Vector2(L * 0.06f, -L * 0.03f), head + new Vector2(L * 0.17f, L * 0.01f), head + new Vector2(L * 0.06f, L * 0.03f) }, Palette.Hex(0xd8b048), A, 0.8f);
        ci.DrawCircle(head + new Vector2(L * 0.03f, -L * 0.015f), Math.Max(0.8f, L * 0.015f), A(Ink));
    }

    /// <summary>A dragon or wyrm: a long body rippling over the ground on short legs, horned, with a spined back.</summary>
    private static void DragonShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        int n = 16;
        var pts = new Vector2[n];
        float speed = moving ? 6f : 1.5f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)(n - 1);
            pts[i] = new Vector2((u - 0.62f) * L * 1.1f, -L * 0.16f - MathF.Sin(u * 7f - time * speed) * L * 0.07f);
        }
        float w = Math.Max(2.5f, L * 0.1f);
        float lw = Math.Max(1.2f, L * 0.045f);
        // Legs under the body, two pairs.
        foreach (int k in new[] { 5, 11 })
            foreach (float ph in new[] { 0f, MathF.PI })
            {
                float sw = moving ? MathF.Sin(walk + ph + k) * L * 0.05f : 0f;
                var leg = new[] { pts[k], pts[k] + new Vector2(sw * 0.5f + L * 0.02f, L * 0.08f), new Vector2(pts[k].X + sw, 0) };
                ci.DrawPolyline(leg, A(Ink), lw + 1.6f, true);
                ci.DrawPolyline(leg, A(ph == 0 ? s.Coat.Darkened(0.1f) : s.Dark), lw, true);
            }
        if (s.Wings)
        {
            Vector2 root = pts[9];
            float beat = MathF.Sin(time * (moving ? 6f : 1.5f)) * 0.5f + 0.5f;
            Shape(ci, new[] { root, root + new Vector2(-L * 0.15f, -L * (0.3f + 0.15f * beat)), root + new Vector2(-L * 0.4f, -L * (0.2f + 0.1f * beat)), root + new Vector2(-L * 0.22f, -L * 0.06f) }, s.Dark.Lerp(s.Coat, 0.4f), A);
        }
        ci.DrawPolyline(pts, A(Ink), w + 2f, true);
        ci.DrawPolyline(pts, A(s.Coat), w, true);
        ci.DrawPolyline(pts.Select(q => q + new Vector2(0, w * 0.25f)).ToArray(), A(s.Belly), w * 0.35f, true);
        for (int i = 1; i < n - 2; i++)
        {
            Vector2 b = pts[i] + new Vector2(0, -w * 0.45f);
            ci.DrawColoredPolygon(new[] { b + new Vector2(-w * 0.25f, 0), b + new Vector2(0, -w * 0.5f), b + new Vector2(w * 0.25f, 0) }, A(s.Dark));
        }
        Vector2 head = pts[n - 1] + new Vector2(w * 0.4f, -w * 0.1f);
        Shape(ci, new[] { head + new Vector2(-w * 0.7f, -w * 0.6f), head + new Vector2(w * 1.3f, -w * 0.25f), head + new Vector2(w * 1.35f, w * 0.3f), head + new Vector2(-w * 0.6f, w * 0.55f) }, s.Coat, A);
        if (s.Horns)
            foreach (float k in new[] { 0f, 0.4f })
            {
                var horn = new[] { head + new Vector2(-w * (0.3f + k), -w * 0.5f), head + new Vector2(-w * (0.9f + k), -w * 1.3f), head + new Vector2(-w * (1.4f + k), -w * 1.5f) };
                ci.DrawPolyline(horn, A(Ink), lw + 1.4f, true);
                ci.DrawPolyline(horn, A(Palette.Hex(0xe0d4a8)), lw * 0.8f, true);
            }
        // Whiskers, trailing.
        float whisk = MathF.Sin(time * 2f) * w * 0.3f;
        ci.DrawPolyline(new[] { head + new Vector2(w * 1.1f, w * 0.1f), head + new Vector2(w * 1.6f, w * 0.6f + whisk), head + new Vector2(w * 1.3f, w * 1.2f + whisk) }, A(s.Belly), Math.Max(0.8f, lw * 0.5f), true);
        ci.DrawCircle(head + new Vector2(w * 0.4f, -w * 0.2f), Math.Max(1f, w * 0.16f), A(Palette.Hex(0xe8c030)));
    }

    /// <summary>A great spider: a round body behind, eight bent legs.</summary>
    private static void SpiderShape(CanvasItem ci, Spec s, float L, float walk, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(1.2f, L * 0.045f);
        Vector2 head = new(L * 0.1f, -L * 0.14f), abdomen = new(-L * 0.14f, -L * 0.2f);
        for (int i = 0; i < 4; i++)
            foreach (float side in new[] { -1f, 1f })
            {
                float sw = MathF.Sin(walk * 1.4f + i * 1.3f + side) * L * 0.03f;
                float x = head.X - L * 0.06f + i * L * 0.04f;
                float reach = (i - 1.5f) * L * 0.14f;
                var leg = new[] { new Vector2(x, head.Y), new Vector2(x + reach * 0.6f + sw, head.Y - L * (side > 0 ? 0.16f : 0.12f)), new Vector2(x + reach + sw, 0) };
                ci.DrawPolyline(leg, A(Ink), lw + 1.4f, true);
                ci.DrawPolyline(leg, A(side > 0 ? s.Coat : s.Dark), lw, true);
            }
        Shape(ci, Ellipse(abdomen, L * 0.2f, L * 0.16f, 16), s.Coat, A);
        ci.DrawColoredPolygon(Ellipse(abdomen + new Vector2(-L * 0.02f, -L * 0.03f), L * 0.08f, L * 0.05f, 10), A(s.Belly));
        Shape(ci, Ellipse(head, L * 0.1f, L * 0.08f, 12), s.Coat.Darkened(0.1f), A);
        for (int i = 0; i < 3; i++)
            ci.DrawCircle(head + new Vector2(L * (0.04f + i * 0.02f), -L * 0.02f + (i % 2) * L * 0.015f), Math.Max(0.8f, L * 0.012f), A(Palette.Hex(0xd04030)));
    }

    /// <summary>A great insect: a mantis with its blades raised, or a cicada with its wings folded over.</summary>
    private static void InsectShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(1.1f, L * 0.035f);
        Vector2 thorax = new(L * 0.05f, -L * 0.18f);
        for (int i = 0; i < 3; i++)
        {
            if (s.Blades && i == 2)
                break;
            float sw = MathF.Sin(walk * 1.5f + i * 2f) * L * 0.03f;
            float x = thorax.X - L * 0.08f + i * L * 0.07f;
            var leg = new[] { new Vector2(x, thorax.Y), new Vector2(x + (i - 1) * L * 0.08f + sw, thorax.Y - L * 0.06f), new Vector2(x + (i - 1) * L * 0.14f + sw, 0) };
            ci.DrawPolyline(leg, A(Ink), lw + 1.2f, true);
            ci.DrawPolyline(leg, A(s.Dark), lw, true);
        }
        Shape(ci, Ellipse(thorax + new Vector2(-L * 0.22f, s.Blades ? -L * 0.02f : 0), L * (s.Blades ? 0.24f : 0.2f), L * (s.Blades ? 0.07f : 0.1f), 14, s.Blades ? -0.15f : 0f), s.Coat, A);
        if (s.Wings)
        {
            float flick = moving ? MathF.Sin(time * 30f) * 0.08f : 0f;
            var wing = new[] { thorax + new Vector2(0, -L * 0.04f), thorax + new Vector2(-L * 0.25f, -L * (0.14f + flick)), thorax + new Vector2(-L * 0.5f, -L * 0.04f), thorax + new Vector2(-L * 0.3f, L * 0.02f) };
            ci.DrawColoredPolygon(wing, A(new Color(Palette.Hex(0xe8f0f0), 0.55f)));
            ci.DrawPolyline(wing.Append(wing[0]).ToArray(), A(s.Dark), 1f, true);
        }
        Shape(ci, Ellipse(thorax, L * 0.08f, L * 0.06f, 12), s.Coat.Darkened(0.08f), A);
        Vector2 head = thorax + new Vector2(L * 0.1f, s.Blades ? -L * 0.16f : -L * 0.03f);
        if (s.Blades)
        {
            ci.DrawLine(thorax, head, A(Ink), lw * 1.6f + 2f, true);
            ci.DrawLine(thorax, head, A(s.Coat), lw * 1.6f, true);
            float strike = MathF.Max(0f, MathF.Sin(time * 1.2f) - 0.7f) * L * 0.3f;
            foreach (float side in new[] { 0f, 1f })
            {
                Vector2 elbow = head + new Vector2(L * (0.06f + side * 0.02f), L * 0.02f);
                var blade = new[] { thorax + new Vector2(L * 0.03f, -L * 0.08f), elbow + new Vector2(strike, -L * 0.04f), elbow + new Vector2(strike * 0.6f + L * 0.04f, L * 0.1f) };
                ci.DrawPolyline(blade, A(Ink), lw * 1.3f + 1.6f, true);
                ci.DrawPolyline(blade, A(side == 0 ? s.Belly : s.Coat), lw * 1.3f, true);
            }
        }
        Shape(ci, Ellipse(head, L * 0.055f, L * 0.05f, 10), s.Coat, A);
        ci.DrawCircle(head + new Vector2(L * 0.02f, -L * 0.01f), Math.Max(0.8f, L * 0.018f), A(s.Dark));
        ci.DrawLine(head + new Vector2(L * 0.02f, -L * 0.04f), head + new Vector2(L * 0.12f, -L * 0.14f), A(s.Dark), 1f, true);
    }

    /// <summary>A centipede, its segments rippling, its legs a fringe beneath.</summary>
    private static void CentipedeShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        int n = 11;
        float r = Math.Max(1.6f, L * 0.055f);
        var seg = new Vector2[n];
        float speed = moving ? 8f : 1.5f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)(n - 1);
            seg[i] = new Vector2((u - 0.6f) * L * 1.05f, -r * 1.2f - MathF.Sin(u * 8f - time * speed) * L * 0.025f);
        }
        float lw = Math.Max(1f, L * 0.02f);
        for (int i = 0; i < n - 1; i++)
        {
            float sw = MathF.Sin(walk * 2f + i * 1.1f) * L * 0.02f;
            ci.DrawLine(seg[i], new Vector2(seg[i].X + sw - L * 0.02f, 0), A(s.Belly.Darkened(0.2f)), lw, true);
            ci.DrawLine(seg[i], new Vector2(seg[i].X - sw + L * 0.02f, -r * 0.2f), A(s.Belly), lw, true);
        }
        for (int i = 0; i < n; i++)
        {
            ci.DrawCircle(seg[i], r + 1f, A(Ink));
            ci.DrawCircle(seg[i], r, A(i == n - 1 ? s.Dark : s.Coat));
        }
        Vector2 head = seg[n - 1];
        foreach (float side in new[] { -1f, 1f })
        {
            ci.DrawLine(head + new Vector2(r * 0.4f, -r * 0.6f), head + new Vector2(r * 2.2f, -r * (2f + side * 0.6f)), A(s.Dark), lw, true);
            ci.DrawLine(head + new Vector2(r * 0.8f, r * 0.2f), head + new Vector2(r * 1.7f, r * (0.5f + side * 0.3f)), A(s.Belly), lw * 1.5f, true);
        }
    }

    /// <summary>
    /// Anything that goes on two legs: an ape hunched on its long arms, a treant of bark and leaves, a demon with its
    /// horns, a guard of the underworld.
    /// </summary>
    private static void ApeShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(2f, L * 0.09f);
        float legH = L * 0.28f;
        Vector2 hip = new(-L * 0.02f, -legH);
        Vector2 chest = new(L * 0.08f, -legH - L * 0.3f);
        void Limb(Vector2 top, Vector2 end, float phase, bool far)
        {
            float swing = moving ? MathF.Sin(walk + phase) * L * 0.08f : 0f;
            Vector2 foot = end + new Vector2(swing, moving ? -MathF.Max(0, MathF.Cos(walk + phase)) * L * 0.03f : 0f);
            Vector2 knee = (top + foot) / 2 + new Vector2(L * 0.04f, 0);
            Color c = far ? s.Dark : s.Coat.Darkened(0.1f);
            ci.DrawPolyline(new[] { top, knee, foot }, A(Ink), lw + 2f, true);
            ci.DrawPolyline(new[] { top, knee, foot }, A(c), lw, true);
        }
        Limb(hip, new Vector2(-L * 0.08f, 0), MathF.PI, true);
        Limb(chest + new Vector2(-L * 0.04f, 0), new Vector2(L * 0.2f, s.Leafy ? -L * 0.12f : 0), 0f, true);
        // The trunk, leaning forward.
        var torso = new[] { hip + new Vector2(-L * 0.12f, 0), hip + new Vector2(L * 0.1f, 0), chest + new Vector2(L * 0.16f, 0), chest + new Vector2(L * 0.04f, -L * 0.1f), chest + new Vector2(-L * 0.18f, -L * 0.02f) };
        Shape(ci, torso, s.Coat, A);
        ci.DrawColoredPolygon(new[] { hip + new Vector2(-L * 0.02f, -L * 0.02f), hip + new Vector2(L * 0.08f, -L * 0.02f), chest + new Vector2(L * 0.1f, L * 0.04f), chest + new Vector2(0, L * 0.06f) }, A(s.Belly));
        if (s.Leafy)
            for (int i = 0; i < 4; i++)
                ci.DrawLine(hip + new Vector2(-L * 0.08f + i * L * 0.05f, -L * 0.02f), chest + new Vector2(-L * 0.1f + i * L * 0.06f, L * 0.02f), A(s.Dark), 1f, true);
        Limb(hip + new Vector2(L * 0.04f, 0), new Vector2(L * 0.06f, 0), 0f, false);
        Limb(chest + new Vector2(L * 0.04f, 0), new Vector2(L * 0.3f, s.Leafy ? -L * 0.14f : 0), MathF.PI, false);
        // The head, thrust forward.
        Vector2 head = chest + new Vector2(L * 0.14f, -L * 0.12f);
        float hr = L * 0.1f;
        if (s.Leafy)
            foreach (var (dx, dy, rr) in new[] { (-0.1f, -0.25f, 0.22f), (0.12f, -0.3f, 0.2f), (0f, -0.42f, 0.18f) })
            {
                ci.DrawCircle(head + new Vector2(L * dx, L * dy), L * rr + 1.5f, A(Ink));
                ci.DrawCircle(head + new Vector2(L * dx, L * dy), L * rr, A(Palette.Hex(0x3e6a2e).Lerp(Palette.Hex(0x5a8a3a), dx + 0.5f)));
            }
        if (s.Horns)
            foreach (float side in new[] { -1f, 1f })
            {
                var horn = new[] { head + new Vector2(side * hr * 0.4f, -hr * 0.7f), head + new Vector2(side * hr * 0.7f, -hr * 1.5f), head + new Vector2(side * hr * 0.3f, -hr * 2f) };
                ci.DrawPolyline(horn, A(Ink), lw * 0.5f + 1.6f, true);
                ci.DrawPolyline(horn, A(Palette.Hex(0xd8ccb0)), lw * 0.5f, true);
            }
        Shape(ci, Ellipse(head, hr, hr * 0.95f, 14), s.Coat, A);
        Shape(ci, Ellipse(head + new Vector2(hr * 0.45f, hr * 0.2f), hr * 0.55f, hr * 0.5f, 10), s.Belly, A, 0.8f);
        Vector2 eye = head + new Vector2(hr * 0.35f, -hr * 0.2f);
        if (s.Embers)
        {
            float pulse = 0.6f + 0.4f * MathF.Sin(time * 5f);
            ci.DrawCircle(eye, hr * 0.4f, A(new Color(1f, 0.3f, 0.1f, 0.35f * pulse)));
            ci.DrawCircle(eye, Math.Max(1f, hr * 0.17f), A(Palette.Hex(0xff6a20)));
        }
        else
            ci.DrawCircle(eye, Math.Max(0.8f, hr * 0.14f), A(s.Leafy ? Palette.Hex(0xc8e070) : Ink));
    }

    /// <summary>A ghost: a pale shroud drifting above the ground, trailing wisps, its eyes two hollows.</summary>
    private static void GhostShape(CanvasItem ci, Spec s, float L, float time, Func<Color, Color> A)
    {
        float bob = MathF.Sin(time * 2f) * L * 0.05f;
        Vector2 top = new(0, -L * 0.85f + bob);
        var shroud = new List<Vector2>();
        for (int k = 0; k <= 10; k++)
        {
            float a = MathF.PI * (1 + k / 10f);
            shroud.Add(top + new Vector2(MathF.Cos(a) * L * 0.2f, MathF.Sin(a) * L * 0.2f + L * 0.2f));
        }
        for (int k = 0; k <= 6; k++)
        {
            float u = k / 6f;
            float wave = MathF.Sin(time * 4f + k * 1.7f) * L * 0.04f;
            shroud.Add(new Vector2(L * (0.24f - u * 0.6f) + wave, -L * 0.18f + bob + (k % 2 == 0 ? 0 : -L * 0.1f)));
        }
        var pts = shroud.ToArray();
        ci.DrawColoredPolygon(pts, A(new Color(s.Coat, 0.75f)));
        ci.DrawPolyline(pts.Append(pts[0]).ToArray(), A(new Color(s.Dark, 0.6f)), 1.2f, true);
        ci.DrawColoredPolygon(Ellipse(top + new Vector2(0, L * 0.12f), L * 0.13f, L * 0.1f, 12), A(new Color(s.Belly, 0.6f)));
        foreach (float dx in new[] { -L * 0.03f, L * 0.08f })
            ci.DrawColoredPolygon(Ellipse(top + new Vector2(dx, L * 0.16f), L * 0.03f, L * 0.045f, 8), A(s.Dark));
        ci.DrawColoredPolygon(Ellipse(top + new Vector2(L * 0.03f, L * 0.28f), L * 0.04f, L * 0.025f, 8), A(s.Dark));
    }

    /// <summary>A tortoise under a domed shell; a little crag on its back for the mountain-bearers.</summary>
    private static void TurtleShape(CanvasItem ci, Spec s, float L, float walk, bool moving, float time, Func<Color, Color> A)
    {
        float lw = Math.Max(2f, L * 0.08f);
        Vector2 shell = new(-L * 0.04f, -L * 0.16f);
        foreach (float ph in new[] { 0f, MathF.PI })
            foreach (float x in new[] { -L * 0.2f, L * 0.14f })
            {
                float sw = moving ? MathF.Sin(walk * 0.6f + ph + x) * L * 0.03f : 0f;
                ci.DrawLine(new Vector2(x, shell.Y + L * 0.06f), new Vector2(x + sw, 0), A(Ink), lw + 2f, true);
                ci.DrawLine(new Vector2(x, shell.Y + L * 0.06f), new Vector2(x + sw, 0), A(ph == 0 ? s.Belly.Darkened(0.15f) : s.Belly.Darkened(0.35f)), lw, true);
            }
        Vector2 head = new(L * 0.34f, -L * 0.14f + MathF.Sin(time * 0.8f) * L * 0.015f);
        ci.DrawLine(shell + new Vector2(L * 0.2f, L * 0.04f), head, A(Ink), lw + 2f, true);
        ci.DrawLine(shell + new Vector2(L * 0.2f, L * 0.04f), head, A(s.Belly), lw, true);
        Shape(ci, Ellipse(head, L * 0.07f, L * 0.055f, 10), s.Belly, A);
        ci.DrawCircle(head + new Vector2(L * 0.03f, -L * 0.015f), Math.Max(0.8f, L * 0.013f), A(Ink));
        var dome = new List<Vector2>();
        for (int k = 0; k <= 14; k++)
        {
            float a = MathF.PI * k / 14f;
            dome.Add(shell + new Vector2(MathF.Cos(a) * L * 0.32f, -MathF.Sin(a) * L * 0.2f + L * 0.07f));
        }
        Shape(ci, dome.ToArray(), s.Coat, A);
        ci.DrawLine(shell + new Vector2(-L * 0.32f, L * 0.07f), shell + new Vector2(L * 0.32f, L * 0.07f), A(s.Belly), Math.Max(1.5f, L * 0.03f), true);
        for (int i = 0; i < 3; i++)
        {
            Vector2 c = shell + new Vector2(-L * 0.16f + i * L * 0.16f, -L * 0.04f);
            ci.DrawPolyline(Ellipse(c, L * 0.06f, L * 0.045f, 6).Append(Ellipse(c, L * 0.06f, L * 0.045f, 6)[0]).ToArray(), A(s.Dark), 1.2f, true);
        }
        if (s.Peak)
        {
            Vector2 b = shell + new Vector2(0, -L * 0.1f);
            var crag = new[] { b + new Vector2(-L * 0.18f, 0), b + new Vector2(-L * 0.06f, -L * 0.24f), b + new Vector2(0, -L * 0.18f), b + new Vector2(L * 0.08f, -L * 0.3f), b + new Vector2(L * 0.18f, 0) };
            Shape(ci, crag, Palette.Hex(0x8a8478), A);
            ci.DrawCircle(b + new Vector2(L * 0.08f, -L * 0.3f), L * 0.05f, A(Palette.Hex(0x3e6630)));
        }
    }
}
