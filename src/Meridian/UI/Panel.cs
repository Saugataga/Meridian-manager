using Godot;
using Meridian.Config;

namespace Meridian.UI;

/// <summary>The Meridian window. Built from plain nodes and signals (no Godot script subclasses).</summary>
internal sealed class Panel
{
    private const double RefreshSeconds = 0.25;

    public Window Window { get; }
    public bool IsOpen => Window.Visible;

    private sealed class PageEntry
    {
        public required PageSpec Spec;
        public required Button NavButton;
        public PageBuilder? Built;
        public Control? Root;
        public bool Failed;
        public bool? LastEnabled;
    }

    private readonly List<PageEntry> entries = new();
    private PageEntry? current;

    private readonly Label pageTitle, pageSubtitle, journeyText, journeyDot, toast, hint;
    private readonly PanelContainer banner;
    private readonly ScrollContainer scroll;
    private readonly VBoxContainer pageHost;
    private Tween? toastTween;
    private ulong nextRefreshMs;
    private bool placed;
    private Action<KeyCombo?>? capture;

    public Panel(IReadOnlyList<PageSpec> pages)
    {
        Window = new Window
        {
            Visible = false,
            Title = "Meridian",
            Transient = false,
            Size = new Vector2I(1060, 720),
            MinSize = new Vector2I(820, 560),
            Theme = MeridianTheme.Build(),
        };
        Window.ForceNative = true; // a real OS window; only settable while hidden
        Window.CloseRequested += Close;
        Window.WindowInput += OnWindowInput;

        var background = new Godot.Panel { ThemeTypeVariation = Styles.WindowBg };
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Window.AddChild(background);

        var root = new VBoxContainer();
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddThemeConstantOverride("separation", 0);
        Window.AddChild(root);

        // --- Top bar: brand + journey status ---------------------------------------------------
        var topBar = new PanelContainer { ThemeTypeVariation = Styles.TopBar };
        var brand = new Label { Text = "Meridian", ThemeTypeVariation = Styles.Brand };
        var version = new Label { Text = $"v{MeridianInfo.VersionText}", ThemeTypeVariation = Styles.Caption, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
        journeyDot = new Label { Text = "●", ThemeTypeVariation = Styles.Caption };
        journeyText = new Label { ThemeTypeVariation = Styles.Caption };
        var chip = new PanelContainer { ThemeTypeVariation = Styles.Chip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        chip.AddChild(SectionBuilder.HBox(6, journeyDot, journeyText));
        topBar.AddChild(SectionBuilder.HBox(10, brand, version, Spacer(), chip));
        root.AddChild(topBar);

        // --- Body: sidebar + content -----------------------------------------------------------
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 0);
        root.AddChild(body);

        var sidebar = new PanelContainer { ThemeTypeVariation = Styles.Sidebar, CustomMinimumSize = new Vector2(224, 0) };
        var navScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var nav = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nav.AddThemeConstantOverride("separation", 2);
        navScroll.AddChild(nav);
        sidebar.AddChild(navScroll);
        body.AddChild(sidebar);

        var contentMargin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Margins(contentMargin, 32, 24, 20, 0);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 16);
        contentMargin.AddChild(content);
        body.AddChild(contentMargin);

        var header = new VBoxContainer();
        header.AddThemeConstantOverride("separation", 2);
        pageTitle = new Label { ThemeTypeVariation = Styles.PageTitle };
        pageSubtitle = PageBuilder.Wrapped("", Styles.PageSubtitle);
        header.AddChild(pageTitle);
        header.AddChild(pageSubtitle);
        content.AddChild(header);

        banner = new PanelContainer { ThemeTypeVariation = Styles.Banner, Visible = false };
        banner.AddChild(new Label { Text = "No journey is loaded. Controls that change your character are greyed out until you continue or load one.", ThemeTypeVariation = Styles.RowTitle });
        content.AddChild(banner);

        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var scrollMargin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Margins(scrollMargin, 0, 0, 14, 24); // room for the scrollbar and a little air at the end
        pageHost = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scrollMargin.AddChild(pageHost);
        scroll.AddChild(scrollMargin);
        content.AddChild(scroll);

        // --- Status bar ------------------------------------------------------------------------
        var statusBar = new PanelContainer { ThemeTypeVariation = Styles.StatusBar };
        hint = new Label { ThemeTypeVariation = Styles.Caption };
        toast = new Label { ThemeTypeVariation = Styles.Caption, HorizontalAlignment = HorizontalAlignment.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var versions = new Label { Text = $"Ascension Sandbox {Game.Version}", ThemeTypeVariation = Styles.Caption };
        statusBar.AddChild(SectionBuilder.HBox(16, hint, toast, versions));
        root.AddChild(statusBar);

        BuildNav(nav, pages);
        UpdateHint();
    }

    // --- Navigation ---------------------------------------------------------------------------------

    private void BuildNav(VBoxContainer nav, IReadOnlyList<PageSpec> pages)
    {
        var group = new ButtonGroup();
        // Groups in the order mods registered them; Meridian's own pages always last.
        IEnumerable<string> groups = pages.Select(p => p.Group).Distinct()
            .OrderBy(g => g == Ui.MeridianGroup ? 1 : 0);

        bool first = true;
        foreach (string groupName in groups)
        {
            var heading = new Label { Text = groupName.ToUpperInvariant(), ThemeTypeVariation = Styles.NavGroup };
            var headingMargin = new MarginContainer();
            Margins(headingMargin, 14, first ? 2 : 18, 0, 6);
            headingMargin.AddChild(heading);
            nav.AddChild(headingMargin);
            first = false;

            foreach (PageSpec spec in pages.Where(p => p.Group == groupName))
            {
                var button = new Button
                {
                    Text = spec.Title,
                    ThemeTypeVariation = Styles.NavButton,
                    ToggleMode = true,
                    ButtonGroup = group,
                    Alignment = HorizontalAlignment.Left,
                    FocusMode = Control.FocusModeEnum.None,
                    MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                };
                var entry = new PageEntry { Spec = spec, NavButton = button };
                button.Pressed += () => Show(entry);
                nav.AddChild(button);
                entries.Add(entry);
            }
        }

        PageEntry? start = entries.FirstOrDefault(e => e.Spec.Id == MeridianSettings.Current.LastPage) ?? entries.FirstOrDefault();
        if (start != null)
            Show(start);
    }

    private void Show(PageEntry entry)
    {
        if (current != null && current.Root != null)
            current.Root.Visible = false;
        current = entry;
        entry.NavButton.SetPressedNoSignal(true);

        pageTitle.Text = entry.Spec.Title;
        pageSubtitle.Text = entry.Spec.Subtitle ?? "";
        pageSubtitle.Visible = !string.IsNullOrEmpty(entry.Spec.Subtitle);

        if (entry.Root == null)
            BuildPage(entry);
        entry.Root!.Visible = true;
        scroll.ScrollVertical = 0;

        if (MeridianSettings.Current.LastPage != entry.Spec.Id)
        {
            MeridianSettings.Current.LastPage = entry.Spec.Id;
            MeridianSettings.Save();
        }
        RefreshNow();
    }

    private void BuildPage(PageEntry entry)
    {
        var builder = new PageBuilder();
        try
        {
            entry.Spec.Build(builder);
            entry.Built = builder;
            entry.Root = builder.Root;
        }
        catch (Exception e)
        {
            Log.Error($"Page {entry.Spec.Id} failed to build", e);
            entry.Failed = true;
            var error = new PageBuilder();
            error.Section("This page could not be built", $"{e.GetType().Name}: {e.Message}. See Meridian/logs/meridian.log for details.");
            entry.Root = error.Root;
        }
        pageHost.AddChild(entry.Root);
    }

    // --- Refresh ------------------------------------------------------------------------------------

    public void Frame()
    {
        if (!Window.Visible)
            return;
        ulong now = Time.GetTicksMsec();
        if (now < nextRefreshMs)
            return;
        nextRefreshMs = now + (ulong)(RefreshSeconds * 1000);
        RefreshNow();
    }

    private void RefreshNow()
    {
        var player = Game.Player;
        if (player == null)
        {
            journeyDot.AddThemeColorOverride("font_color", UiColors.Faint);
            journeyText.Text = Game.World == null ? "No journey loaded" : "No character";
        }
        else
        {
            journeyDot.AddThemeColorOverride("font_color", UiColors.Jade);
            journeyText.Text = $"{player.FullName}  ·  {RealmName(player)}";
        }

        PageEntry? entry = current;
        if (entry?.Built == null || entry.Failed)
        {
            banner.Visible = false;
            return;
        }

        bool hasJourney = player != null;
        banner.Visible = !hasJourney && entry.Built.HasJourneyRows;
        if (entry.LastEnabled != hasJourney)
        {
            entry.LastEnabled = hasJourney;
            foreach (Action<bool> enabler in entry.Built.Enablers)
                enabler(hasJourney);
        }

        foreach (Action refresh in entry.Built.Refreshers)
        {
            try
            {
                refresh();
            }
            catch (Exception e)
            {
                // A page that keeps failing would flood the log: report and stop refreshing it.
                Log.Error($"Page {entry.Spec.Id} failed to refresh; it will stop updating.", e);
                entry.Failed = true;
                Toast($"The {entry.Spec.Title} page hit an error and stopped updating.", ToastKind.Error);
                return;
            }
        }
    }

    private static string RealmName(Cultivation.Sim.Characters.Character c)
    {
        string realm = System.Text.RegularExpressions.Regex.Replace(c.Realm.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
        return $"{realm} {c.Cultivation.Stage}";
    }

    // --- Open / close -------------------------------------------------------------------------------

    public void Open()
    {
        if (!placed)
        {
            placed = true;
            if (!RestoreRect())
            {
                Window.PopupCentered();
                return;
            }
        }
        Window.Show();
        Window.GrabFocus();
    }

    public void Close()
    {
        SaveRect();
        CancelCapture();
        Window.Hide();
    }

    public void Toggle()
    {
        if (Window.Visible)
            Close();
        else
            Open();
    }

    private bool RestoreRect()
    {
        int[]? r = MeridianSettings.Current.PanelRect;
        if (r is not { Length: 4 })
            return false;
        var rect = new Rect2I(r[0], r[1], Math.Max(r[2], 820), Math.Max(r[3], 560));
        // Only restore if the title bar is still on a connected screen.
        var titleBar = new Rect2I(rect.Position, new Vector2I(rect.Size.X, 32));
        bool visible = Enumerable.Range(0, DisplayServer.GetScreenCount())
            .Any(s => DisplayServer.ScreenGetUsableRect(s).Intersects(titleBar));
        if (!visible)
            return false;
        Window.Position = rect.Position;
        Window.Size = rect.Size;
        return true;
    }

    private void SaveRect()
    {
        if (!Window.Visible)
            return;
        MeridianSettings.Current.PanelRect = new[] { Window.Position.X, Window.Position.Y, Window.Size.X, Window.Size.Y };
        MeridianSettings.Save();
    }

    // --- Toasts -------------------------------------------------------------------------------------

    public void Toast(string message, ToastKind kind)
    {
        toast.Text = message;
        toast.AddThemeColorOverride("font_color", kind switch
        {
            ToastKind.Success => UiColors.Jade,
            ToastKind.Warning => UiColors.Gold,
            ToastKind.Error => UiColors.Blood,
            _ => UiColors.Text,
        });
        toastTween?.Kill();
        toast.Modulate = new Color(1, 1, 1, 1);
        toastTween = Window.CreateTween();
        toastTween.TweenInterval(kind == ToastKind.Error ? 6.0 : 3.0);
        toastTween.TweenProperty(toast, "modulate:a", 0.0, 0.5);
    }

    public void UpdateHint()
    {
        Hotkey? key = Ui.ToggleHotkey;
        hint.Text = key == null || key.Combo.IsNone ? "" : $"{key.Combo}  show / hide";
    }

    // --- Key capture (hotkey rebinding) ---------------------------------------------------------------

    public void CaptureKey(Action<KeyCombo?> done)
    {
        CancelCapture();
        capture = done;
        Hotkeys.Suspended = true;
    }

    private void CancelCapture()
    {
        if (capture == null)
            return;
        Action<KeyCombo?> done = capture;
        capture = null;
        Hotkeys.Suspended = false;
        done(null);
    }

    private void OnWindowInput(InputEvent e)
    {
        if (capture == null || e is not InputEventKey { Pressed: true, Echo: false } key)
            return;
        Window.SetInputAsHandled();

        Key code = key.Keycode;
        if (KeyCombo.IsModifier(code))
            return; // wait for the actual key
        if (code == Key.Escape)
        {
            CancelCapture();
            return;
        }

        Action<KeyCombo?> done = capture;
        capture = null;
        Hotkeys.Suspended = false;
        done(code is Key.Backspace or Key.Delete
            ? KeyCombo.None
            : new KeyCombo(code, key.CtrlPressed, key.ShiftPressed, key.AltPressed));
        UpdateHint();
    }

    // --- Small helpers ------------------------------------------------------------------------------

    private static Control Spacer() => new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

    private static void Margins(MarginContainer m, int left, int top, int right, int bottom)
    {
        m.AddThemeConstantOverride("margin_left", left);
        m.AddThemeConstantOverride("margin_top", top);
        m.AddThemeConstantOverride("margin_right", right);
        m.AddThemeConstantOverride("margin_bottom", bottom);
    }
}
