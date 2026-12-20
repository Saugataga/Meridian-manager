using Cultivation.Sim.Worlds;
using Godot;
using Wanderer.Core;

namespace Wanderer.View;

/// <summary>Place markers, drawn as small pictures in the game's colours: crisp at any zoom.</summary>
internal static class MapIcons
{
    public static string TypeName(LocationType t) => t switch
    {
        LocationType.MortalTown => "Mortal town",
        LocationType.City => "City",
        LocationType.SectGate => "Sect",
        LocationType.ClanEstate => "Clan estate",
        LocationType.Wilderness => "Wilds",
        LocationType.SpiritVein => "Spirit vein",
        LocationType.Ruins => "Ruins",
        LocationType.SecretRealm => "Secret realm",
        LocationType.Abode => "Abode",
        LocationType.Netherworld => "Netherworld",
        LocationType.DemonRealm => "Demon realm",
        LocationType.InnerWorld => "Inner world",
        LocationType.RealmChamber => "Realm chamber",
        LocationType.SacredMountain => "Sacred mountain",
        LocationType.SpiritWaterfall => "Spirit waterfall",
        _ => t.ToString(),
    };

    /// <summary>Higher first when labels compete for room.</summary>
    public static int Priority(Place p) => p.Type switch
    {
        LocationType.City => p.CultivatorCity ? 100 : 90,
        LocationType.SectGate => 85,
        LocationType.ClanEstate => 70,
        LocationType.SacredMountain => 65,
        LocationType.SecretRealm => 60,
        LocationType.MortalTown => 55,
        LocationType.Ruins => 45,
        LocationType.SpiritWaterfall => 40,
        LocationType.SpiritVein => 35,
        LocationType.Abode => 30,
        _ => 20,
    };

    /// <summary>From how close (screen pixels per land cell) a place's name is shown.</summary>
    public static float LabelFrom(Place p) => p.Type switch
    {
        LocationType.City or LocationType.SectGate => 0f,
        LocationType.ClanEstate or LocationType.SacredMountain or LocationType.SecretRealm => 7f,
        LocationType.MortalTown => 9f,
        _ => 18f,
    };

    public static Color ColorOf(LocationType t)
    {
        try
        {
            return SandboxCultivation.Ui.Widgets.MapView.TypeColor(t);
        }
        catch
        {
            return Palette.Parchment;
        }
    }

    /// <summary>Draws a place's marker centred at <paramref name="c"/>, about <paramref name="s"/> pixels across.</summary>
    public static void Draw(CanvasItem ci, Place p, Vector2 c, float s, float time)
    {
        Color accent = ColorOf(p.Type);
        Color ink = Palette.Ink;
        Color stone = Palette.Hex(0x4a4238), roof = Palette.Hex(0x7a3424), wall = Palette.Hex(0xcdbf9c);
        float h = s / 2;
        // A soft shadow keeps the marker readable on any ground.
        ci.DrawSetTransform(c + new Vector2(h * 0.15f, h * 0.55f), 0, new Vector2(1, 0.38f));
        ci.DrawCircle(Vector2.Zero, h * 1.05f, new Color(0, 0, 0, 0.35f));
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        switch (p.Type)
        {
            case LocationType.City:
                {
                    // A walled city: wall ring, gate towers, roofs inside.
                    var r = new Rect2(c - new Vector2(h, h * 0.8f), new Vector2(s, s * 0.8f));
                    ci.DrawRect(r.Grow(1.5f), ink);
                    ci.DrawRect(r, stone);
                    ci.DrawRect(r.Grow(-h * 0.18f), Palette.Hex(0x6b6050));
                    for (int i = 0; i < 3; i++)
                    {
                        float x = c.X - h * 0.55f + i * h * 0.55f, y = c.Y + h * (i == 1 ? -0.05f : 0.15f);
                        House(ci, new Vector2(x, y), h * 0.42f, wall, i == 1 ? accent.Darkened(0.2f) : roof, ink);
                    }
                    foreach (float tx in new[] { r.Position.X, r.End.X })
                        foreach (float ty in new[] { r.Position.Y, r.End.Y })
                        {
                            ci.DrawRect(new Rect2(tx - h * 0.16f, ty - h * 0.16f, h * 0.32f, h * 0.32f).Grow(1), ink);
                            ci.DrawRect(new Rect2(tx - h * 0.16f, ty - h * 0.16f, h * 0.32f, h * 0.32f), stone.Lightened(0.15f));
                        }
                    if (p.CultivatorCity)
                        ci.DrawArc(c, h * 1.35f, 0, MathF.Tau, 32, new Color(accent, 0.55f + 0.2f * MathF.Sin(time * 2)), 1.5f, true);
                    break;
                }
            case LocationType.MortalTown:
                House(ci, c + new Vector2(-h * 0.45f, h * 0.1f), h * 0.5f, wall, roof, ink);
                House(ci, c + new Vector2(h * 0.4f, h * 0.2f), h * 0.45f, wall, roof.Lightened(0.1f), ink);
                House(ci, c + new Vector2(0, -h * 0.25f), h * 0.55f, wall, accent.Darkened(0.35f), ink);
                break;
            case LocationType.SectGate:
                Pagoda(ci, c, h, accent, ink);
                break;
            case LocationType.ClanEstate:
                {
                    var r = new Rect2(c - new Vector2(h * 0.9f, h * 0.55f), new Vector2(h * 1.8f, h * 1.1f));
                    ci.DrawRect(r.Grow(1.2f), ink);
                    ci.DrawRect(r, Palette.Hex(0x5a4a3a));
                    House(ci, c + new Vector2(0, h * 0.05f), h * 0.6f, wall, accent.Darkened(0.3f), ink);
                    break;
                }
            case LocationType.Wilderness:
                {
                    // A few trees and a path mark: wild land worth a look.
                    Color dark = Palette.Hex(0x1c2e1a), lit = accent.Darkened(0.25f);
                    foreach (var o in new[] { new Vector2(-0.45f, 0.2f), new Vector2(0.45f, 0.25f), new Vector2(0, -0.2f) })
                    {
                        Vector2 q = c + o * h;
                        ci.DrawCircle(q, h * 0.42f + 1.2f, ink);
                        ci.DrawCircle(q, h * 0.42f, dark);
                        ci.DrawCircle(q + new Vector2(-h * 0.12f, -h * 0.12f), h * 0.2f, lit);
                    }
                    break;
                }
            case LocationType.SpiritVein:
                {
                    float pulse = 0.5f + 0.5f * MathF.Sin(time * 2.2f + p.Id);
                    ci.DrawCircle(c, h * (1.1f + 0.25f * pulse), new Color(accent, 0.18f));
                    Diamond(ci, c, h * 0.75f, accent.Lightened(0.2f), ink);
                    break;
                }
            case LocationType.Ruins:
                {
                    Color col = Palette.Hex(0x9a958a);
                    for (int i = -1; i <= 1; i++)
                    {
                        float tall = i == 0 ? 1.0f : 0.6f + 0.15f * i;
                        var r = new Rect2(c.X + i * h * 0.55f - h * 0.14f, c.Y + h * 0.5f - h * tall, h * 0.28f, h * tall);
                        ci.DrawRect(r.Grow(1), ink);
                        ci.DrawRect(r, col);
                    }
                    ci.DrawRect(new Rect2(c.X - h * 0.8f, c.Y + h * 0.45f, h * 1.6f, h * 0.2f), col.Darkened(0.3f));
                    break;
                }
            case LocationType.SecretRealm:
            case LocationType.RealmChamber:
            case LocationType.InnerWorld:
            case LocationType.Netherworld:
            case LocationType.DemonRealm:
                {
                    // A turning gate between worlds.
                    float a = time * 0.8f + p.Id;
                    ci.DrawCircle(c, h * 0.95f, new Color(ink, 0.8f));
                    ci.DrawCircle(c, h * 0.8f, new Color(accent.Darkened(0.6f), 0.95f));
                    for (int i = 0; i < 3; i++)
                        ci.DrawArc(c, h * (0.3f + 0.22f * i), a + i * 1.7f, a + i * 1.7f + 3.6f, 16, accent.Lightened(0.15f * i), 1.6f, true);
                    break;
                }
            case LocationType.Abode:
                House(ci, c, h * 0.8f, wall, accent.Darkened(0.2f), ink);
                break;
            case LocationType.SacredMountain:
                {
                    var l = c + new Vector2(-h * 1.1f, h * 0.6f);
                    var t = c + new Vector2(0, -h * 1.1f);
                    var r = c + new Vector2(h * 1.1f, h * 0.6f);
                    ci.DrawColoredPolygon(new[] { l + new Vector2(-1.5f, 1), t + new Vector2(0, -2), r + new Vector2(1.5f, 1) }, ink);
                    ci.DrawColoredPolygon(new[] { l, t, c + new Vector2(0, h * 0.6f) }, Palette.Hex(0x8a8274));
                    ci.DrawColoredPolygon(new[] { c + new Vector2(0, h * 0.6f), t, r }, Palette.Hex(0x4e483f));
                    ci.DrawColoredPolygon(new[] { t.Lerp(l, 0.35f), t, t.Lerp(r, 0.35f) }, accent);
                    break;
                }
            case LocationType.SpiritWaterfall:
                {
                    var r = new Rect2(c - new Vector2(h * 0.7f, h * 0.8f), new Vector2(h * 1.4f, h * 1.3f));
                    ci.DrawRect(r.Grow(1.2f), ink);
                    ci.DrawRect(r, Palette.Hex(0x3e3a34));
                    for (int i = 0; i < 3; i++)
                    {
                        float x = c.X - h * 0.35f + i * h * 0.35f;
                        float off = (time * 30 + i * 7) % (h * 0.6f);
                        ci.DrawLine(new Vector2(x, r.Position.Y + 2), new Vector2(x, r.End.Y - 2), accent, Math.Max(1.5f, h * 0.14f), true);
                        ci.DrawLine(new Vector2(x, r.Position.Y + off), new Vector2(x, r.Position.Y + off + h * 0.15f), Colors.White, Math.Max(1f, h * 0.08f), true);
                    }
                    ci.DrawRect(new Rect2(r.Position.X - h * 0.2f, r.End.Y - h * 0.15f, r.Size.X + h * 0.4f, h * 0.3f), accent.Lightened(0.3f));
                    break;
                }
            default:
                Diamond(ci, c, h * 0.7f, accent, ink);
                break;
        }
    }

    private static void House(CanvasItem ci, Vector2 c, float s, Color wall, Color roof, Color ink)
    {
        var body = new Rect2(c.X - s * 0.5f, c.Y - s * 0.1f, s, s * 0.6f);
        ci.DrawRect(body.Grow(1), ink);
        ci.DrawRect(body, wall);
        var roofPts = new[] { new Vector2(c.X - s * 0.75f, c.Y - s * 0.05f), new Vector2(c.X, c.Y - s * 0.75f), new Vector2(c.X + s * 0.75f, c.Y - s * 0.05f) };
        ci.DrawColoredPolygon(new[] { roofPts[0] + new Vector2(-1.2f, 1), roofPts[1] + new Vector2(0, -1.5f), roofPts[2] + new Vector2(1.2f, 1) }, ink);
        ci.DrawColoredPolygon(roofPts, roof);
        ci.DrawRect(new Rect2(c.X - s * 0.12f, c.Y + s * 0.18f, s * 0.24f, s * 0.32f), ink);
    }

    private static void Pagoda(CanvasItem ci, Vector2 c, float h, Color accent, Color ink)
    {
        Color roof = accent.Darkened(0.35f), wall = Palette.Hex(0xd8ccae);
        ci.DrawRect(new Rect2(c.X - h * 0.95f, c.Y + h * 0.55f, h * 1.9f, h * 0.25f).Grow(1), ink);
        ci.DrawRect(new Rect2(c.X - h * 0.95f, c.Y + h * 0.55f, h * 1.9f, h * 0.25f), Palette.Hex(0x6b6050));
        for (int i = 0; i < 3; i++)
        {
            float y = c.Y + h * (0.45f - i * 0.5f), w = h * (0.95f - i * 0.22f);
            ci.DrawRect(new Rect2(c.X - w * 0.55f, y - h * 0.22f, w * 1.1f, h * 0.24f).Grow(1), ink);
            ci.DrawRect(new Rect2(c.X - w * 0.55f, y - h * 0.22f, w * 1.1f, h * 0.24f), wall);
            var pts = new[] { new Vector2(c.X - w, y - h * 0.18f), new Vector2(c.X - w * 0.6f, y - h * 0.42f), new Vector2(c.X + w * 0.6f, y - h * 0.42f), new Vector2(c.X + w, y - h * 0.18f) };
            ci.DrawColoredPolygon(new[] { pts[0] + new Vector2(-1.5f, 1), pts[1] + new Vector2(0, -1.5f), pts[2] + new Vector2(0, -1.5f), pts[3] + new Vector2(1.5f, 1) }, ink);
            ci.DrawColoredPolygon(pts, roof);
        }
        ci.DrawLine(new Vector2(c.X, c.Y - h * 1.05f), new Vector2(c.X, c.Y - h * 1.45f), Palette.Gold, Math.Max(1.5f, h * 0.1f), true);
    }

    private static void Diamond(CanvasItem ci, Vector2 c, float r, Color fill, Color ink)
    {
        ci.DrawColoredPolygon(new[] { c + new Vector2(0, -r - 1.5f), c + new Vector2(r + 1.5f, 0), c + new Vector2(0, r + 1.5f), c + new Vector2(-r - 1.5f, 0) }, ink);
        ci.DrawColoredPolygon(new[] { c + new Vector2(0, -r), c + new Vector2(r, 0), c + new Vector2(0, r), c + new Vector2(-r, 0) }, fill);
    }

    /// <summary>How a figure is drawn: their sex, the colours of their robe, and their skin and hair.</summary>
    public readonly record struct Look(bool Female, Color Robe, Color Trim, Color? Skin = null, Color? Hair = null);

    /// <summary>A character as their portrait shows them (see <see cref="Looks"/>).</summary>
    public static Look LookOf(Cultivation.Sim.Characters.Character c) => Looks.Of(c);

    /// <summary>
    /// A cultivator standing with feet at <paramref name="feet"/>, <paramref name="tall"/> pixels high: flared robe,
    /// wide sleeves, crossed white collar, sash, topknot with a pin and a sword across the back.
    /// </summary>
    /// <param name="walk">The stride's phase while walking; below zero when standing.</param>
    /// <param name="face">1 facing right, -1 facing left.</param>
    /// <param name="flying">Standing on a flying sword, a little above the ground.</param>
    public static void Cultivator(CanvasItem ci, Vector2 feet, float tall, float time, Look look, float walk = -1f, int face = 1, bool flying = false, bool quiet = false)
    {
        float H = tall;
        Color ink = Palette.Ink, skin = look.Skin ?? Palette.Hex(0xe2c39c), hair = look.Hair ?? Palette.Hex(0x16120f);
        Color robe = look.Robe, robeLit = look.Robe.Lightened(0.22f), inner = Palette.Hex(0xe8e0cc);
        Vector2 ground = feet;
        bool walking = walk >= 0f;
        float stride = walking ? MathF.Sin(walk * MathF.PI) : 0f;
        if (flying)
            feet -= new Vector2(0, H * (0.24f + 0.025f * MathF.Sin(time * 2.2f)));
        float fx = face < 0 ? -1f : 1f;
        Vector2 P(float x, float y) => feet + new Vector2(x * H * fx, y * H);
        float sway = walking && !flying ? stride * 0.045f : MathF.Sin(time * 2.6f) * 0.018f;   // the hem stirs
        float bob = walking && !flying ? -MathF.Abs(stride) * 0.022f : MathF.Sin(time * 1.7f) * 0.008f; // step, or breathing
        if (walking)
            sway -= 0.02f; // the hem trails behind

        // The shadow on the ground, and qi gathering at the feet while standing.
        float pulse = (time * 0.5f) % 1f;
        ci.DrawSetTransform(ground, 0, new Vector2(1, 0.38f));
        ci.DrawCircle(Vector2.Zero, H * (flying ? 0.22f : 0.28f), new Color(0, 0, 0, flying ? 0.3f : 0.42f));
        if (!walking && !quiet)
            ci.DrawArc(Vector2.Zero, H * (0.3f + 0.45f * pulse), 0, MathF.Tau, 40, new Color(Palette.Gold, 0.65f * (1 - pulse)), Math.Max(1.5f, H * 0.03f), true);
        ci.DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        // The flying sword underfoot, with a faint trail of light.
        if (flying)
        {
            float bw = Math.Max(2f, H * 0.045f);
            ci.DrawLine(P(-0.36f, 0.02f), P(0.38f, 0.02f), ink, bw + 2f, true);
            ci.DrawLine(P(-0.36f, 0.02f), P(0.38f, 0.02f), Palette.Hex(0xc8d0d8), bw, true);
            ci.DrawLine(P(0.38f, 0.02f), P(0.46f, 0.02f), Palette.Hex(0xe8eef2), bw * 0.6f, true);
            ci.DrawLine(P(-0.36f, 0.02f), P(-0.3f, 0.02f), Palette.Hex(0x3a2418), bw + 1f, true);
            if (walking)
                ci.DrawLine(P(-0.4f, 0.02f), P(-0.95f, 0.05f), new Color(Palette.Hex(0xbfe6ff), 0.35f), bw * 0.8f, true);
        }
        // Walking: the feet show under the hem, one stepping out as the other pushes off.
        else if (walking)
        {
            float shoe = Math.Max(1.5f, H * 0.05f);
            Color boot = Palette.Hex(0x1d1712);
            ci.DrawLine(P(stride * 0.13f - 0.04f, -0.01f), P(stride * 0.13f + 0.06f, -0.01f), boot, shoe, true);
            ci.DrawLine(P(-stride * 0.13f - 0.04f, -0.01f - MathF.Max(0, stride) * 0.02f), P(-stride * 0.13f + 0.06f, -0.01f), boot, shoe, true);
        }

        void Shape(Vector2[] pts, Color fill)
        {
            Vector2 mid = Vector2.Zero;
            foreach (var q in pts) mid += q;
            mid /= pts.Length;
            float grow = Math.Max(1.1f, H * 0.018f);
            var edge = new Vector2[pts.Length];
            for (int k = 0; k < pts.Length; k++)
                edge[k] = pts[k] + (pts[k] - mid).Normalized() * grow;
            ci.DrawColoredPolygon(edge, ink);
            ci.DrawColoredPolygon(pts, fill);
        }

        // Behind: the sword across the back (hilt over the right shoulder) and, for a woman, her long hair.
        float sw = Math.Max(1.5f, H * 0.035f);
        ci.DrawLine(P(0.21f, -0.93f + bob), P(-0.2f, -0.22f + bob), ink, sw + 2f, true);
        ci.DrawLine(P(0.21f, -0.93f + bob), P(-0.2f, -0.22f + bob), Palette.Hex(0xb8bcc0), sw, true);
        ci.DrawLine(P(0.21f, -0.93f + bob), P(0.14f, -0.81f + bob), Palette.Hex(0x3a2418), sw + 0.6f, true);
        ci.DrawLine(P(0.10f, -0.84f + bob), P(0.19f, -0.78f + bob), look.Trim, sw, true);
        ci.DrawLine(P(0.21f, -0.93f + bob), P(0.26f, -0.80f + bob + sway), Palette.Hex(0xa8262a), Math.Max(1f, H * 0.02f), true);
        if (look.Female)
            Shape(new[] { P(-0.09f, -0.84f + bob), P(0.09f, -0.84f + bob), P(0.11f, -0.48f + bob), P(-0.11f, -0.48f + bob) }, hair);

        // The robe, flaring to the hem.
        Shape(new[]
        {
            P(-0.25f + sway, 0), P(0.25f + sway, 0), P(0.12f, -0.44f + bob), P(0.17f, -0.66f + bob),
            P(0.05f, -0.72f + bob), P(-0.05f, -0.72f + bob), P(-0.17f, -0.66f + bob), P(-0.12f, -0.44f + bob),
        }, robe);
        // Light down the left of the robe, the fold down the middle.
        ci.DrawColoredPolygon(new[] { P(-0.25f + sway, 0), P(-0.08f + sway * 0.5f, 0), P(-0.04f, -0.44f + bob), P(-0.12f, -0.44f + bob) }, new Color(robeLit, 0.55f));
        ci.DrawLine(P(0.02f, -0.44f + bob), P(0.04f + sway, -0.02f), new Color(ink, 0.6f), Math.Max(1f, H * 0.015f), true);

        // Wide sleeves hanging from the shoulders, hands folded inside them.
        Shape(new[] { P(-0.16f, -0.66f + bob), P(-0.29f, -0.40f + bob + sway * 0.5f), P(-0.17f, -0.33f + bob), P(-0.09f, -0.50f + bob) }, robeLit);
        Shape(new[] { P(0.16f, -0.66f + bob), P(0.29f, -0.40f + bob - sway * 0.5f), P(0.17f, -0.33f + bob), P(0.09f, -0.50f + bob) }, robe.Lightened(0.08f));

        // Crossed white collar, the left side over the right.
        ci.DrawColoredPolygon(new[] { P(-0.07f, -0.71f + bob), P(0.03f, -0.53f + bob), P(0.07f, -0.71f + bob), P(0f, -0.66f + bob) }, inner);
        ci.DrawLine(P(-0.07f, -0.71f + bob), P(0.04f, -0.52f + bob), look.Trim, Math.Max(1f, H * 0.018f), true);

        // Sash, and its ends hanging.
        var sash = new Rect2(feet + new Vector2(-0.125f * H, (-0.475f + bob) * H), new Vector2(0.25f * H, 0.055f * H));
        ci.DrawRect(sash.Grow(Math.Max(0.8f, H * 0.012f)), ink);
        ci.DrawRect(sash, look.Trim.Darkened(0.15f));
        ci.DrawLine(P(0.05f, -0.43f + bob), P(0.07f + sway * 1.5f, -0.28f + bob), look.Trim.Darkened(0.25f), Math.Max(1f, H * 0.025f), true);

        // Head: hair framing the face, then the topknot (or a bun) held by a gold pin.
        Vector2 head = P(0, -0.81f + bob);
        float r = 0.085f * H;
        ci.DrawCircle(head, r + Math.Max(1.1f, H * 0.018f), ink);
        ci.DrawCircle(head, r, hair);
        ci.DrawCircle(head + new Vector2(walking ? r * 0.12f * fx : 0f, r * 0.28f), r * 0.74f, skin);
        Vector2 knot = look.Female ? head + new Vector2(0, -r * 0.95f) : head + new Vector2(0, -r * 1.25f);
        float kr = (look.Female ? 0.6f : 0.48f) * r;
        ci.DrawCircle(knot, kr + Math.Max(1f, H * 0.015f), ink);
        ci.DrawCircle(knot, kr, hair);
        ci.DrawLine(knot + new Vector2(-kr * 1.7f, kr * 0.3f), knot + new Vector2(kr * 1.7f, -kr * 0.3f), look.Trim, Math.Max(1f, H * 0.02f), true);
    }
}
