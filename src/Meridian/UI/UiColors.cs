using Godot;

namespace Meridian.UI;

/// <summary>Ascension Sandbox's own palette (from the game's UiTheme), for mods that draw their own UI.</summary>
public static class UiColors
{
    public static readonly Color Ink = new("07060a");
    public static readonly Color InkPanel = new("14111b");
    public static readonly Color Input = new("0c0a10");
    public static readonly Color Hover = new("2a2336");

    public static readonly Color Parchment = new("d9c9a3");
    public static readonly Color Dim = new("8a8070");
    public static readonly Color Disabled = new("4a4352");

    public static readonly Color Gold = new("e8c66e");
    public static readonly Color GoldDark = new("b8913f");
    public static readonly Color GoldDeep = new("5a4520");

    public static readonly Color Jade = new("8fdecc");
    public static readonly Color Blood = new("d0573f");
    public static readonly Color Violet = new("b98cff");

    public static Color WithAlpha(this Color c, float a) => new(c.R, c.G, c.B, a);
}
