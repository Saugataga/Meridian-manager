using Godot;

namespace Meridian.UI;

/// <summary>
/// Theme type variations available to every page. Set <c>ThemeTypeVariation</c> on a control to use one.
/// </summary>
public static class Styles
{
    // Labels
    public const string Brand = "MBrand";
    public const string PageTitle = "MPageTitle";
    public const string PageSubtitle = "MPageSubtitle";
    public const string SectionTitle = "MSectionTitle";
    public const string SectionDesc = "MSectionDesc";
    public const string RowTitle = "MRowTitle";
    public const string RowDesc = "MRowDesc";
    public const string Caption = "MCaption";
    public const string Value = "MValue";
    public const string NavGroup = "MNavGroup";

    // Containers
    public const string WindowBg = "MWindowBg";
    public const string TopBar = "MTopBar";
    public const string StatusBar = "MStatusBar";
    public const string Sidebar = "MSidebar";
    public const string Card = "MCard";
    public const string Banner = "MBanner";
    public const string Chip = "MChip";

    // Buttons
    public const string NavButton = "MNavButton";
    public const string PrimaryButton = "MPrimaryButton";
    public const string KeyButton = "MKeyButton";
}

internal static class MeridianTheme
{
    public static Font? TitleFont { get; private set; }

    public static Theme Build()
    {
        TitleFont = LoadTitleFont();
        var t = new Theme { DefaultFontSize = 15 };

        // --- Labels -----------------------------------------------------------------------------
        t.SetColor("font_color", "Label", UiColors.Body);
        LabelVariation(t, Styles.Brand, 22, UiColors.Gold, TitleFont);
        LabelVariation(t, Styles.PageTitle, 30, UiColors.Gold, TitleFont);
        LabelVariation(t, Styles.PageSubtitle, 14, UiColors.Dim);
        LabelVariation(t, Styles.SectionTitle, 20, UiColors.Gold, TitleFont);
        LabelVariation(t, Styles.SectionDesc, 13, UiColors.Dim);
        LabelVariation(t, Styles.RowTitle, 15, UiColors.Text);
        LabelVariation(t, Styles.RowDesc, 13, UiColors.Dim);
        LabelVariation(t, Styles.Caption, 12, UiColors.Dim);
        LabelVariation(t, Styles.Value, 14, UiColors.Gold);
        LabelVariation(t, Styles.NavGroup, 11, UiColors.Faint);
        t.SetColor("font_color", "TooltipLabel", UiColors.Text);
        t.SetFontSize("font_size", "TooltipLabel", 13);
        t.SetStylebox("panel", "TooltipPanel", Box(UiColors.Raised, UiColors.BorderStrong, 1, 6, 10, 6));

        // --- Containers -------------------------------------------------------------------------
        PanelVariation(t, Styles.WindowBg, "Panel", Box(UiColors.Window));
        PanelVariation(t, Styles.TopBar, "PanelContainer", Box(UiColors.Window, UiColors.Border, 0, 0, 20, 12, bottom: 1));
        PanelVariation(t, Styles.StatusBar, "PanelContainer", Box(UiColors.Sidebar, UiColors.Border, 0, 0, 20, 7, top: 1));
        PanelVariation(t, Styles.Sidebar, "PanelContainer", Box(UiColors.Sidebar, UiColors.Border, 0, 0, 12, 14, right: 1));
        PanelVariation(t, Styles.Card, "PanelContainer", Box(UiColors.Surface, UiColors.Border, 1, 10, 22, 18));
        PanelVariation(t, Styles.Banner, "PanelContainer", Box(UiColors.GoldDeep.WithAlpha(0.22f), UiColors.GoldDeep, 1, 8, 16, 10));
        PanelVariation(t, Styles.Chip, "PanelContainer", Box(UiColors.Raised, UiColors.Border, 1, 12, 12, 4));
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = UiColors.Border, Thickness = 1 });
        t.SetConstant("separation", "HSeparator", 1);

        // --- Buttons ----------------------------------------------------------------------------
        StyleButton(t, "Button",
            normal: Box(UiColors.Raised, UiColors.BorderStrong, 1, 6, 14, 7),
            hover: Box(UiColors.Raised, UiColors.GoldDark, 1, 6, 14, 7),
            pressed: Box(UiColors.SurfaceHover, UiColors.Gold, 1, 6, 14, 7),
            disabled: Box(UiColors.Surface, UiColors.Border, 1, 6, 14, 7),
            text: UiColors.Text, hoverText: UiColors.Gold, pressedText: UiColors.Gold);

        t.SetTypeVariation(Styles.PrimaryButton, "Button");
        StyleButton(t, Styles.PrimaryButton,
            normal: Box(UiColors.GoldDark, UiColors.Gold, 1, 6, 16, 7),
            hover: Box(UiColors.Gold, UiColors.Gold, 1, 6, 16, 7),
            pressed: Box(UiColors.GoldDark, UiColors.GoldDark, 1, 6, 16, 7),
            disabled: Box(UiColors.GoldDeep, UiColors.GoldDeep, 1, 6, 16, 7),
            text: UiColors.Window, hoverText: UiColors.Window, pressedText: UiColors.Window, disabledText: UiColors.Dim);

        t.SetTypeVariation(Styles.KeyButton, "Button");
        StyleButton(t, Styles.KeyButton,
            normal: Box(UiColors.Input, UiColors.BorderStrong, 1, 6, 12, 6),
            hover: Box(UiColors.Input, UiColors.GoldDark, 1, 6, 12, 6),
            pressed: Box(UiColors.Input, UiColors.Gold, 1, 6, 12, 6),
            disabled: Box(UiColors.Surface, UiColors.Border, 1, 6, 12, 6),
            text: UiColors.Gold, hoverText: UiColors.Gold, pressedText: UiColors.Gold);
        t.SetFontSize("font_size", Styles.KeyButton, 13);

        t.SetTypeVariation(Styles.NavButton, "Button");
        var navSelected = Box(UiColors.Raised, UiColors.Gold, 0, 6, 14, 9, left: 3);
        StyleButton(t, Styles.NavButton,
            normal: Box(UiColors.Transparent, null, 0, 6, 14, 9, left: 3, borderColor: UiColors.Transparent),
            hover: Box(UiColors.SurfaceHover, UiColors.SurfaceHover, 0, 6, 14, 9, left: 3),
            pressed: navSelected,
            disabled: Box(UiColors.Transparent, null, 0, 6, 14, 9),
            text: UiColors.Dim, hoverText: UiColors.Text, pressedText: UiColors.Gold);
        t.SetStylebox("hover_pressed", Styles.NavButton, navSelected);
        t.SetColor("font_hover_pressed_color", Styles.NavButton, UiColors.Gold);

        // --- Switch (CheckButton) ---------------------------------------------------------------
        t.SetIcon("checked", "CheckButton", Shapes.Switch(on: true, disabled: false));
        t.SetIcon("unchecked", "CheckButton", Shapes.Switch(on: false, disabled: false));
        t.SetIcon("checked_disabled", "CheckButton", Shapes.Switch(on: true, disabled: true));
        t.SetIcon("unchecked_disabled", "CheckButton", Shapes.Switch(on: false, disabled: true));
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            t.SetStylebox(state, "CheckButton", new StyleBoxEmpty());
        t.SetConstant("h_separation", "CheckButton", 10);

        // --- Slider -----------------------------------------------------------------------------
        var track = Box(UiColors.Raised, null, 0, 3, 0, 0);
        track.ContentMarginTop = track.ContentMarginBottom = 3;
        var fill = Box(UiColors.GoldDark, null, 0, 3, 0, 0);
        fill.ContentMarginTop = fill.ContentMarginBottom = 3;
        var fillHover = Box(UiColors.Gold, null, 0, 3, 0, 0);
        fillHover.ContentMarginTop = fillHover.ContentMarginBottom = 3;
        t.SetStylebox("slider", "HSlider", track);
        t.SetStylebox("grabber_area", "HSlider", fill);
        t.SetStylebox("grabber_area_highlight", "HSlider", fillHover);
        t.SetIcon("grabber", "HSlider", Shapes.Knob(UiColors.Gold, UiColors.Window));
        t.SetIcon("grabber_highlight", "HSlider", Shapes.Knob(UiColors.Text, UiColors.Window));
        t.SetIcon("grabber_disabled", "HSlider", Shapes.Knob(UiColors.Faint, UiColors.Window));
        t.SetStylebox("focus", "HSlider", new StyleBoxEmpty());

        // --- Progress (meters) ------------------------------------------------------------------
        var meterBg = Box(UiColors.Raised, null, 0, 3, 0, 0);
        var meterFill = Box(UiColors.GoldDark, null, 0, 3, 0, 0);
        t.SetStylebox("background", "ProgressBar", meterBg);
        t.SetStylebox("fill", "ProgressBar", meterFill);

        // --- Inputs -----------------------------------------------------------------------------
        t.SetStylebox("normal", "LineEdit", Box(UiColors.Input, UiColors.BorderStrong, 1, 6, 10, 6));
        t.SetStylebox("focus", "LineEdit", Box(UiColors.Input, UiColors.GoldDark, 1, 6, 10, 6));
        t.SetStylebox("read_only", "LineEdit", Box(UiColors.Surface, UiColors.Border, 1, 6, 10, 6));
        t.SetColor("font_color", "LineEdit", UiColors.Text);
        t.SetColor("font_uneditable_color", "LineEdit", UiColors.Faint);
        t.SetColor("caret_color", "LineEdit", UiColors.Gold);
        t.SetColor("selection_color", "LineEdit", UiColors.GoldDark.WithAlpha(0.4f));

        StyleButton(t, "OptionButton",
            normal: Box(UiColors.Input, UiColors.BorderStrong, 1, 6, 12, 6),
            hover: Box(UiColors.Input, UiColors.GoldDark, 1, 6, 12, 6),
            pressed: Box(UiColors.Input, UiColors.Gold, 1, 6, 12, 6),
            disabled: Box(UiColors.Surface, UiColors.Border, 1, 6, 12, 6),
            text: UiColors.Text, hoverText: UiColors.Gold, pressedText: UiColors.Gold);

        t.SetStylebox("panel", "PopupMenu", Box(UiColors.Surface, UiColors.BorderStrong, 1, 8, 6, 6));
        t.SetStylebox("hover", "PopupMenu", Box(UiColors.Raised, null, 0, 4, 8, 4));
        t.SetColor("font_color", "PopupMenu", UiColors.Body);
        t.SetColor("font_hover_color", "PopupMenu", UiColors.Gold);
        t.SetColor("font_separator_color", "PopupMenu", UiColors.Dim);
        t.SetConstant("v_separation", "PopupMenu", 6);

        // --- Scrollbars -------------------------------------------------------------------------
        t.SetStylebox("scroll", "VScrollBar", Box(UiColors.Transparent, null, 0, 4, 4, 0));
        t.SetStylebox("grabber", "VScrollBar", Box(UiColors.BorderStrong, null, 0, 4, 4, 0));
        t.SetStylebox("grabber_highlight", "VScrollBar", Box(UiColors.GoldDeep, null, 0, 4, 4, 0));
        t.SetStylebox("grabber_pressed", "VScrollBar", Box(UiColors.GoldDark, null, 0, 4, 4, 0));

        return t;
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
        catch (Exception e)
        {
            Log.Warn($"Title font unavailable, using the default font: {e.Message}");
            return null;
        }
    }

    private static void LabelVariation(Theme t, string name, int size, Color color, Font? font = null)
    {
        t.SetTypeVariation(name, "Label");
        t.SetFontSize("font_size", name, size);
        t.SetColor("font_color", name, color);
        if (font != null)
            t.SetFont("font", name, font);
    }

    private static void PanelVariation(Theme t, string name, string baseType, StyleBox box)
    {
        t.SetTypeVariation(name, baseType);
        t.SetStylebox("panel", name, box);
    }

    private static void StyleButton(Theme t, string type, StyleBox normal, StyleBox hover, StyleBox pressed, StyleBox disabled,
        Color text, Color hoverText, Color pressedText, Color? disabledText = null)
    {
        t.SetStylebox("normal", type, normal);
        t.SetStylebox("hover", type, hover);
        t.SetStylebox("pressed", type, pressed);
        t.SetStylebox("hover_pressed", type, pressed);
        t.SetStylebox("disabled", type, disabled);
        t.SetStylebox("focus", type, new StyleBoxEmpty());
        t.SetColor("font_color", type, text);
        t.SetColor("font_hover_color", type, hoverText);
        t.SetColor("font_pressed_color", type, pressedText);
        t.SetColor("font_hover_pressed_color", type, pressedText);
        t.SetColor("font_focus_color", type, text);
        t.SetColor("font_disabled_color", type, disabledText ?? UiColors.Faint);
    }

    internal static StyleBoxFlat Box(Color bg, Color? border = null, int borderWidth = 0, int radius = 0, int padX = 0, int padY = 0,
        int left = -1, int top = -1, int right = -1, int bottom = -1, Color? borderColor = null)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = borderColor ?? border ?? UiColors.Transparent,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY,
            AntiAliasing = true,
        };
        box.SetBorderWidthAll(borderWidth);
        if (left >= 0) box.BorderWidthLeft = left;
        if (top >= 0) box.BorderWidthTop = top;
        if (right >= 0) box.BorderWidthRight = right;
        if (bottom >= 0) box.BorderWidthBottom = bottom;
        box.SetCornerRadiusAll(radius);
        return box;
    }
}
