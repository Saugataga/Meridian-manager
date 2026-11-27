using System.Runtime.CompilerServices;
using Godot;

namespace Meridian.UI;

/// <summary>
/// Theme type variations available to every page. Set <c>ThemeTypeVariation</c> on a control to use one.
/// Everything else (buttons, frames, fields, bars) uses the game's own look.
/// </summary>
public static class Styles
{
    public const string Heading = "MHeading";        // the big gold serif line in the header
    public const string PageTitle = "MPageTitle";    // a page's title, like the game's "Chronicle"
    public const string SectionTitle = "MSectionTitle";
    public const string Dim = "DimLabel";            // the game's own dim text
    public const string Value = "MValue";            // a gold value
    public const string Notice = "MNotice";          // a gold line of guidance
    public const string GroupTab = "TabButton";      // the game's tab buttons
    public const string PageTab = "MPageTab";        // the game's "> Chronicle" sub-tabs
    public const string KeyField = "MKeyField";      // a key shown like an input field
}

internal static class MeridianTheme
{
    public static Font? TitleFont { get; private set; }

    /// <summary>True when the game's own theme (its frames and buttons) is in use.</summary>
    public static bool Native { get; private set; }

    public static Theme Build()
    {
        Theme theme;
        try
        {
            theme = GameTheme();
            Native = true;
        }
        catch (Exception e)
        {
            Log.Warn($"The game's UI theme is unavailable ({e.Message}); using Meridian's plain theme.");
            theme = Fallback();
        }
        AddMeridianStyles(theme);
        return theme;
    }

    /// <summary>The game's own theme: its pixel frames, buttons, bars and fonts.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Theme GameTheme()
    {
        Theme theme = SandboxCultivation.Ui.UiTheme.Build();
        TitleFont = SandboxCultivation.Ui.UiTheme.TitleFont;
        return theme;
    }

    /// <summary>A plain stand-in with the same palette and shapes, in case a game update renames the theme.</summary>
    private static Theme Fallback()
    {
        TitleFont = LoadTitleFont();
        var t = new Theme { DefaultFontSize = 17 };
        t.SetStylebox("panel", "PanelContainer", Box(UiColors.InkPanel, UiColors.GoldDark, 2, 20, 18));
        foreach (string type in new[] { "Button", "TabButton" })
        {
            int pad = type == "Button" ? 16 : 8;
            t.SetStylebox("normal", type, Box(UiColors.InkPanel, UiColors.GoldDeep, 2, pad, 6));
            t.SetStylebox("hover", type, Box(UiColors.Hover, UiColors.GoldDark, 2, pad, 6));
            t.SetStylebox("pressed", type, Box(UiColors.Hover, UiColors.Gold, 2, pad, 6));
            t.SetStylebox("hover_pressed", type, Box(UiColors.Hover, UiColors.Gold, 2, pad, 6));
            t.SetStylebox("disabled", type, Box(UiColors.Input, UiColors.Disabled, 2, pad, 6));
            t.SetStylebox("focus", type, new StyleBoxEmpty());
        }
        t.SetTypeVariation("TabButton", "Button");
        t.SetFontSize("font_size", "TabButton", 14);
        t.SetColor("font_color", "Button", UiColors.Parchment);
        t.SetColor("font_hover_color", "Button", UiColors.Gold);
        t.SetColor("font_pressed_color", "Button", UiColors.Gold);
        t.SetColor("font_hover_pressed_color", "Button", UiColors.Gold);
        t.SetColor("font_disabled_color", "Button", UiColors.Disabled);
        t.SetColor("font_color", "Label", UiColors.Parchment);
        t.SetTypeVariation("DimLabel", "Label");
        t.SetFontSize("font_size", "DimLabel", 15);
        t.SetColor("font_color", "DimLabel", UiColors.Dim);
        t.SetStylebox("background", "ProgressBar", Box(UiColors.Input, UiColors.GoldDeep, 1, 0, 0));
        t.SetStylebox("fill", "ProgressBar", Box(UiColors.Jade, null, 0, 0, 0));
        t.SetStylebox("normal", "LineEdit", Box(UiColors.Input, UiColors.GoldDeep, 2, 10, 6));
        t.SetStylebox("focus", "LineEdit", Box(UiColors.Input, UiColors.GoldDark, 2, 10, 6));
        t.SetColor("font_color", "LineEdit", UiColors.Parchment);
        t.SetColor("caret_color", "LineEdit", UiColors.Gold);
        t.SetStylebox("panel", "PopupMenu", Box(UiColors.InkPanel, UiColors.GoldDark, 2, 6, 6));
        t.SetStylebox("hover", "PopupMenu", Box(UiColors.Hover, null, 0, 4, 2));
        t.SetColor("font_color", "PopupMenu", UiColors.Parchment);
        t.SetColor("font_hover_color", "PopupMenu", UiColors.Gold);
        t.SetStylebox("scroll", "VScrollBar", Box(UiColors.Input, null, 0, 4, 0));
        t.SetStylebox("grabber", "VScrollBar", Box(UiColors.GoldDeep, null, 0, 4, 0));
        t.SetStylebox("grabber_highlight", "VScrollBar", Box(UiColors.GoldDark, null, 0, 4, 0));
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = UiColors.GoldDeep, Thickness = 2 });
        return t;
    }

    private static void AddMeridianStyles(Theme t)
    {
        Label(t, Styles.Heading, 30, UiColors.Gold, TitleFont);
        Label(t, Styles.PageTitle, 26, UiColors.Gold, TitleFont);
        Label(t, Styles.SectionTitle, 21, UiColors.Gold, TitleFont);
        Label(t, Styles.Value, 17, UiColors.Gold);
        Label(t, Styles.Notice, 16, UiColors.Gold);

        // The game's "> Chronicle" sub-tabs: ordinary buttons, a little smaller.
        t.SetTypeVariation(Styles.PageTab, "Button");
        t.SetFontSize("font_size", Styles.PageTab, 15);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            if (t.HasStylebox(state, "TabButton"))
                t.SetStylebox(state, Styles.PageTab, t.GetStylebox(state, "TabButton"));

        // A hotkey reads like the game's filter field.
        t.SetTypeVariation(Styles.KeyField, "Button");
        StyleBox field = t.HasStylebox("normal", "LineEdit") ? t.GetStylebox("normal", "LineEdit") : Box(UiColors.Input, UiColors.GoldDeep, 2, 10, 6);
        StyleBox fieldFocus = t.HasStylebox("focus", "LineEdit") ? t.GetStylebox("focus", "LineEdit") : field;
        t.SetStylebox("normal", Styles.KeyField, field);
        t.SetStylebox("hover", Styles.KeyField, fieldFocus);
        t.SetStylebox("pressed", Styles.KeyField, fieldFocus);
        t.SetStylebox("hover_pressed", Styles.KeyField, fieldFocus);
        t.SetStylebox("disabled", Styles.KeyField, field);
        t.SetColor("font_color", Styles.KeyField, UiColors.Gold);
        t.SetColor("font_hover_color", Styles.KeyField, UiColors.Gold);

        // The game has no style for read-only fields; without one they lose their frame when disabled.
        if (t.HasStylebox("normal", "LineEdit") && !t.HasStylebox("read_only", "LineEdit"))
        {
            var readOnly = (StyleBox)t.GetStylebox("normal", "LineEdit").Duplicate();
            if (readOnly is StyleBoxFlat flat)
                flat.BorderColor = UiColors.Disabled;
            t.SetStylebox("read_only", "LineEdit", readOnly);
        }
        t.SetColor("font_uneditable_color", "LineEdit", UiColors.Dim);

        // The game hides Godot's tooltips (it draws its own); Meridian uses the plain ones, so restore them.
        t.SetStylebox("panel", "TooltipPanel", Box(UiColors.InkPanel, UiColors.GoldDark, 2, 10, 8));
        t.SetColor("font_color", "TooltipLabel", UiColors.Parchment);
        t.SetFontSize("font_size", "TooltipLabel", 15);

        // A slider in the same square pixel language as the game's bars.
        var track = Box(UiColors.Input, UiColors.GoldDeep, 1, 0, 0);
        track.ContentMarginTop = track.ContentMarginBottom = 3;
        var fill = Box(UiColors.GoldDark, null, 0, 0, 0);
        fill.ContentMarginTop = fill.ContentMarginBottom = 3;
        t.SetStylebox("slider", "HSlider", track);
        t.SetStylebox("grabber_area", "HSlider", fill);
        t.SetStylebox("grabber_area_highlight", "HSlider", fill);
        t.SetIcon("grabber", "HSlider", Shapes.Grabber(UiColors.Gold));
        t.SetIcon("grabber_highlight", "HSlider", Shapes.Grabber(UiColors.Parchment));
        t.SetIcon("grabber_disabled", "HSlider", Shapes.Grabber(UiColors.Disabled));
        t.SetStylebox("focus", "HSlider", new StyleBoxEmpty());

        t.SetStylebox("panel", "MWindowBg", Box(UiColors.Ink, null, 0, 0, 0));
        t.SetTypeVariation("MWindowBg", "Panel");
    }

    private static Font? LoadTitleFont()
    {
        const string path = "res://fonts/EBGaramond.ttf";
        try
        {
            if (!ResourceLoader.Exists(path))
                return null;
            return new FontVariation
            {
                BaseFont = GD.Load<FontFile>(path),
                VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = 600 },
            };
        }
        catch
        {
            return null;
        }
    }

    private static void Label(Theme t, string name, int size, Color color, Font? font = null)
    {
        t.SetTypeVariation(name, "Label");
        t.SetFontSize("font_size", name, size);
        t.SetColor("font_color", name, color);
        if (font != null)
            t.SetFont("font", name, font);
    }

    internal static StyleBoxFlat Box(Color bg, Color? border, int borderWidth, int padX, int padY)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border ?? bg,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY,
        };
        box.SetBorderWidthAll(borderWidth);
        return box;
    }
}
