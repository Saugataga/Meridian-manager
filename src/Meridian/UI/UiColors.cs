using Godot;

namespace Meridian.UI;

/// <summary>
/// Meridian's design tokens. Taken from Ascension Sandbox's own palette (ink, parchment, gold)
/// so Meridian's windows feel like part of the game.
/// </summary>
public static class UiColors
{
    // Surfaces, darkest to lightest.
    public static readonly Color Window = new("0b0a0f");
    public static readonly Color Sidebar = new("0f0d15");
    public static readonly Color Surface = new("16131d");
    public static readonly Color SurfaceHover = new("1c1825");
    public static readonly Color Raised = new("231e2d");
    public static readonly Color Input = new("0c0a10");

    // Lines.
    public static readonly Color Border = new("2a2433");
    public static readonly Color BorderStrong = new("3a3146");

    // Text.
    public static readonly Color Text = new("e9dfc6");
    public static readonly Color Body = new("d9c9a3");
    public static readonly Color Dim = new("8a8070");
    public static readonly Color Faint = new("5e5750");

    public static readonly Color Transparent = new(0, 0, 0, 0);

    // Accents.
    public static readonly Color Gold = new("e8c66e");
    public static readonly Color GoldDark = new("b8913f");
    public static readonly Color GoldDeep = new("5a4520");
    public static readonly Color Jade = new("8fdecc");
    public static readonly Color Blood = new("d0573f");
    public static readonly Color Violet = new("b98cff");

    public static Color WithAlpha(this Color c, float a) => new(c.R, c.G, c.B, a);

    public static string Hex(Color c) => "#" + c.ToHtml(includeAlpha: false);
}
