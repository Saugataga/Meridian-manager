using Godot;

namespace Meridian.UI;

/// <summary>
/// Mobile only. Phones have no Home key and no native windows, so Meridian puts a small
/// "Meridian" button in a corner of the screen (inside the safe area, above the game) that opens
/// and closes the window, plus a framed card for the start-up report and short messages.
/// Built from plain nodes and signals, styled with the game's own theme.
/// </summary>
internal static class MobileUi
{
    private const float Gap = 12;

    private static Control? root;
    private static Button? toggle;
    private static PanelContainer? card;
    private static Label? cardTitle, cardBody;
    private static PanelContainer? message;
    private static Label? messageText;
    private static Tween? cardTween, messageTween;

    // Dragging the button: where the finger went down, and whether it has moved far enough to count.
    private const float DragThreshold = 14;
    private static Vector2? pressedAt;
    private static bool dragged;

    public static void Start(Window gameRoot, Action onToggle)
    {
        if (root != null)
            return;

        var layer = new CanvasLayer { Name = "MeridianOverlay", Layer = 120 };
        root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = MeridianTheme.Build() };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);

        toggle = new Button
        {
            Text = "Meridian",
            ThemeTypeVariation = Styles.GroupTab,
            FocusMode = Control.FocusModeEnum.None,
            GrowHorizontal = Control.GrowDirection.Begin,
            Modulate = new Color(1, 1, 1, 0.9f),
        };
        toggle.AddThemeFontSizeOverride("font_size", 18);
        toggle.Pressed += () =>
        {
            if (dragged)
                dragged = false; // the finger moved the button: that was no tap
            else
                onToggle();
        };
        toggle.GuiInput += Drag;
        root.AddChild(toggle);

        // Start-up report: a small framed card in the bottom-left corner; tap it to close. Only the
        // gist (it runs, which mods loaded, or what went wrong): the full report is in the log.
        card = new PanelContainer { Visible = false, GrowVertical = Control.GrowDirection.Begin, MouseFilter = Control.MouseFilterEnum.Stop };
        var cardBox = new VBoxContainer();
        cardBox.AddThemeConstantOverride("separation", 2);
        cardTitle = new Label();
        cardTitle.AddThemeFontSizeOverride("font_size", 16);
        cardBody = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        cardBody.AddThemeFontSizeOverride("font_size", 13);
        var cardHint = new Label { Text = "Tap to close", ThemeTypeVariation = Styles.Dim };
        cardHint.AddThemeFontSizeOverride("font_size", 12);
        cardBox.AddChild(cardTitle);
        cardBox.AddChild(cardBody);
        cardBox.AddChild(cardHint);
        card.AddChild(cardBox);
        PanelContainer tapToClose = card;
        card.GuiInput += e =>
        {
            // Every touch on the card is the card's: none reaches the game underneath.
            tapToClose.AcceptEvent();
            if (IsTap(e))
                Hide(tapToClose, ref cardTween);
        };
        root.AddChild(card);

        // Short messages (toasts) while the window is closed: one line along the top edge.
        message = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        messageText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
        messageText.AddThemeFontSizeOverride("font_size", 16);
        message.AddChild(messageText);
        root.AddChild(message);

        gameRoot.AddChild(layer);
        gameRoot.SizeChanged += Layout;
        Layout();
        Log.Info("Meridian button ready");
    }

    public static void ShowReport(string text, bool ok)
    {
        if (card == null || cardTitle == null || cardBody == null)
            return;
        cardTitle.Text = ok ? "Meridian is running" : "Meridian started with problems";
        cardTitle.AddThemeColorOverride("font_color", ok ? UiColors.Gold : UiColors.Blood);
        cardBody.Text = Gist(text, ok);
        Show(card, ref cardTween, ok ? 30 : 0); // a problem report stays until tapped
    }

    public static void ShowMessage(string text, ToastKind kind)
    {
        if (message == null || messageText == null)
            return;
        messageText.Text = text;
        messageText.AddThemeColorOverride("font_color", kind switch
        {
            ToastKind.Success => UiColors.Gold,
            ToastKind.Warning => UiColors.GoldDark,
            ToastKind.Error => UiColors.Blood,
            _ => UiColors.Parchment,
        });
        Show(message, ref messageTween, kind == ToastKind.Error ? 8 : 4);
    }

    /// <summary>
    /// The report's lines that matter on a small screen: which mods loaded, and any problem.
    /// Paths, runtime and the like stay in the log.
    /// </summary>
    private static string Gist(string report, bool ok)
    {
        string[] lines = report.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var keep = lines.Where(l => l.StartsWith("Mods:", StringComparison.Ordinal)
            || (!ok && !l.StartsWith("Log:", StringComparison.Ordinal) && !l.StartsWith("Settings:", StringComparison.Ordinal)
                && !l.StartsWith("Runtime:", StringComparison.Ordinal) && !l.StartsWith("Loaded from", StringComparison.Ordinal))).ToList();
        if (keep.Count == 0)
            keep.Add(lines.FirstOrDefault() ?? "");
        return string.Join("\n", keep);
    }

    private static void Show(Control control, ref Tween? tween, double seconds)
    {
        tween?.Kill();
        control.Modulate = new Color(1, 1, 1, 1);
        control.Visible = true;
        Layout();
        if (seconds <= 0)
            return;
        tween = control.CreateTween();
        tween.TweenInterval(seconds);
        tween.TweenProperty(control, "modulate:a", 0.0, 0.6);
        tween.TweenCallback(Callable.From(() => control.Visible = false));
    }

    private static void Hide(Control control, ref Tween? tween)
    {
        tween?.Kill();
        control.Visible = false;
    }

    private static bool IsTap(InputEvent e) =>
        e is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true };

    /// <summary>Places everything inside the display's safe area (notches, rounded corners, nav bar).</summary>
    private static void Layout()
    {
        if (root == null || toggle == null || card == null || message == null)
            return;
        (float left, float top, float right, float bottom) = SafeInsets(root.GetViewport());

        PlaceToggle(left, top, right, bottom);

        card.AnchorLeft = card.AnchorRight = 0;
        card.AnchorTop = card.AnchorBottom = 1;
        card.OffsetLeft = left + Gap;
        card.OffsetRight = left + Gap + Math.Min(340, root.GetViewportRect().Size.X - left - right - 2 * Gap);
        card.OffsetBottom = -(bottom + Gap);
        card.OffsetTop = card.OffsetBottom;

        message.AnchorLeft = 0;
        message.AnchorRight = 1;
        message.AnchorTop = message.AnchorBottom = 0;
        message.OffsetLeft = left + Gap + 140; // leave the Meridian button clear
        message.OffsetRight = -(right + Gap + 140);
        message.OffsetTop = top + Gap;
        message.OffsetBottom = message.OffsetTop;
    }

    /// <summary>
    /// The button sits where it was last dragged (kept as fractions of the screen, so it survives
    /// rotation), inside the safe area. By default: the right edge, a third of the way down, clear of
    /// the game's top bar and its Actions button.
    /// </summary>
    private static void PlaceToggle(float left, float top, float right, float bottom)
    {
        if (root == null || toggle == null)
            return;
        Vector2 screen = root.GetViewportRect().Size;
        Vector2 size = toggle.GetCombinedMinimumSize();
        float[] at = Config.MeridianSettings.Current.MobileButton is { Length: 2 } saved ? saved : new[] { 1f, 0.33f };
        float x = at[0] * screen.X - size.X / 2, y = at[1] * screen.Y - size.Y / 2;
        x = Math.Clamp(x, left + Gap, Math.Max(left + Gap, screen.X - right - Gap - size.X));
        y = Math.Clamp(y, top + Gap, Math.Max(top + Gap, screen.Y - bottom - Gap - size.Y));
        toggle.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        toggle.Position = new Vector2(x, y);
        toggle.Size = size;
    }

    private static void Drag(InputEvent e)
    {
        if (root == null || toggle == null)
            return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b when b.Pressed:
            case InputEventScreenTouch { Pressed: true } t:
                pressedAt = toggle.GetGlobalMousePosition();
                dragged = false;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
            case InputEventScreenTouch { Pressed: false }:
                if (dragged)
                {
                    Vector2 screen = root.GetViewportRect().Size;
                    Vector2 centre = toggle.Position + toggle.Size / 2;
                    Config.MeridianSettings.Current.MobileButton = new[] { centre.X / screen.X, centre.Y / screen.Y };
                    Config.MeridianSettings.Save();
                }
                pressedAt = null;
                break;
            case InputEventMouseMotion or InputEventScreenDrag when pressedAt is { } start:
                Vector2 now = toggle.GetGlobalMousePosition();
                if (!dragged && now.DistanceTo(start) < DragThreshold)
                    break;
                dragged = true;
                Vector2 screenSize = root.GetViewportRect().Size;
                (float l, float t2, float r, float b2) = SafeInsets(root.GetViewport());
                Vector2 c = now;
                Config.MeridianSettings.Current.MobileButton = new[] { c.X / screenSize.X, c.Y / screenSize.Y };
                PlaceToggle(l, t2, r, b2);
                break;
        }
    }

    /// <summary>
    /// The safe area's insets in the viewport's own units (the game may stretch its canvas, so the
    /// display's pixel insets are scaled to the visible rect).
    /// </summary>
    internal static (float Left, float Top, float Right, float Bottom) SafeInsets(Viewport viewport)
    {
        try
        {
            Vector2 visible = viewport.GetVisibleRect().Size;
            Vector2I window = DisplayServer.WindowGetSize();
            Vector2I origin = DisplayServer.WindowGetPosition();
            Rect2I safe = DisplayServer.GetDisplaySafeArea();
            if (window.X <= 0 || window.Y <= 0 || safe.Size.X <= 0 || safe.Size.Y <= 0)
                return (0, 0, 0, 0);
            // The safe area is in screen coordinates: measure it from the game window's own edges.
            // A notch or a navigation bar never takes more than a quarter of a side, so anything
            // larger is a reading that does not fit this window (a desktop, a split screen): ignored.
            float sx = visible.X / window.X, sy = visible.Y / window.Y;
            float Inset(int pixels, int side) => pixels > 0 && pixels <= side / 4 ? pixels : 0;
            return (Inset(safe.Position.X - origin.X, window.X) * sx,
                    Inset(safe.Position.Y - origin.Y, window.Y) * sy,
                    Inset(origin.X + window.X - safe.End.X, window.X) * sx,
                    Inset(origin.Y + window.Y - safe.End.Y, window.Y) * sy);
        }
        catch
        {
            return (0, 0, 0, 0);
        }
    }
}
