using System.Text.RegularExpressions;
using Godot;
using Meridian.Config;

namespace Meridian.UI;

/// <summary>
/// The Meridian window, laid out like the game's own screen: a framed header line, then a framed
/// panel with a row of tabs (one per mod), a row of sub-tabs (that mod's pages), the page title
/// and the page itself. Built from plain nodes and signals (no Godot script subclasses).
/// </summary>
internal sealed class Panel
{
    private const double RefreshSeconds = 0.25;

    /// <summary>Pages stop growing past this width, so a row's label and its control stay close
    /// together on wide or maximized windows.</summary>
    private const float MaxPageWidth = 940;

    public Window Window { get; }
    public bool IsOpen => Window.Visible;

    private sealed class PageEntry
    {
        public required PageSpec Spec;
        public Button? Tab;
        public PageBuilder? Built;
        public Control? Root;
        public bool Failed;
        public bool? LastEnabled;
    }

    private sealed class GroupEntry
    {
        public required string Name;
        public required Button Tab;
        public required Control PageTabs;
        public readonly List<PageEntry> Pages = new();
    }

    private readonly List<GroupEntry> groups = new();
    private PageEntry? current;

    private readonly Label heading, headerInfo, pageTitle, pageSubtitle, notice, toast, hint;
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
            Size = new Vector2I(1000, 720),
            MinSize = new Vector2I(780, 540),
            Theme = MeridianTheme.Build(),
        };
        if (MeridianInfo.IsMobile)
        {
            // Phones have no native windows: an embedded window that covers the safe area, with
            // its own Close button (there is no title bar and no Home key).
            Window.MinSize = Vector2I.Zero;
            Window.Borderless = true;
        }
        else
        {
            Window.ForceNative = true; // a real OS window; only settable while hidden
        }
        Window.CloseRequested += Close;
        Window.WindowInput += OnWindowInput;

        var background = new Godot.Panel { ThemeTypeVariation = "MWindowBg" };
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Window.AddChild(background);

        var outer = new MarginContainer();
        outer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Margins(outer, 10, 10, 10, 10);
        Window.AddChild(outer);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        outer.AddChild(root);

        // --- Header frame: "Yang Dao, Nascent Soul 3" ··· "485 spirit stones · Meridian 0.1.0" -------
        var header = new PanelContainer();
        heading = new Label { ThemeTypeVariation = Styles.Heading };
        headerInfo = new Label { ThemeTypeVariation = Styles.Dim, HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
        headerInfo.AddThemeFontSizeOverride("font_size", 16);
        HBoxContainer headerRow = SectionBuilder.HBox(20, heading, headerInfo);
        if (MeridianInfo.IsMobile)
        {
            var close = new Button { Text = "Close", FocusMode = Control.FocusModeEnum.None };
            close.Pressed += Close;
            headerRow.AddChild(close);
        }
        header.AddChild(headerRow);
        root.AddChild(header);

        // --- Main frame ------------------------------------------------------------------------
        var frame = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var main = new VBoxContainer();
        main.AddThemeConstantOverride("separation", 8);
        frame.AddChild(main);
        root.AddChild(frame);

        var groupTabs = new HFlowContainer();
        groupTabs.AddThemeConstantOverride("h_separation", 4);
        groupTabs.AddThemeConstantOverride("v_separation", 4);
        main.AddChild(groupTabs);
        var pageTabHost = new VBoxContainer();
        main.AddChild(pageTabHost);

        var titleMargin = new MarginContainer();
        Margins(titleMargin, 0, 6, 0, 0);
        var titles = new VBoxContainer();
        titles.AddThemeConstantOverride("separation", 0);
        pageTitle = new Label { ThemeTypeVariation = Styles.PageTitle };
        pageSubtitle = PageBuilder.Wrapped("", Styles.Dim);
        titles.AddChild(pageTitle);
        titles.AddChild(pageSubtitle);
        titleMargin.AddChild(titles);
        main.AddChild(titleMargin);

        notice = PageBuilder.Wrapped("No journey is loaded: what changes your character waits until you continue or load one.", Styles.Notice);
        notice.Visible = false;
        main.AddChild(notice);

        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var scrollMargin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Margins(scrollMargin, 0, 10, 16, 16); // air above the first section; room for the scrollbar
        pageHost = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        scrollMargin.AddChild(pageHost);
        scroll.Resized += FitPageWidth;
        scroll.AddChild(scrollMargin);
        main.AddChild(scroll);

        main.AddChild(new HSeparator());
        toast = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
        toast.AddThemeFontSizeOverride("font_size", 15);
        hint = new Label { ThemeTypeVariation = Styles.Dim };
        main.AddChild(SectionBuilder.HBox(16, toast, hint));

        BuildTabs(groupTabs, pageTabHost, pages);
        UpdateHint();
    }

    // --- Tabs -----------------------------------------------------------------------------------------

    private void BuildTabs(HFlowContainer groupTabs, VBoxContainer pageTabHost, IReadOnlyList<PageSpec> pages)
    {
        var groupButtons = new ButtonGroup();
        // Mods in the order they registered; Meridian's own pages last.
        IEnumerable<string> names = pages.Select(p => p.Group).Distinct().OrderBy(g => g == Ui.MeridianGroup ? 1 : 0);

        foreach (string name in names)
        {
            var tab = new Button { Text = name, ThemeTypeVariation = Styles.GroupTab, ToggleMode = true, ButtonGroup = groupButtons, FocusMode = Control.FocusModeEnum.None };
            var pageTabs = new HFlowContainer();
            pageTabs.AddThemeConstantOverride("h_separation", 4);
            pageTabs.AddThemeConstantOverride("v_separation", 4);
            // The group's page tabs, then its bar if it has one; shown together when the group is.
            var groupArea = new VBoxContainer { Visible = false };
            groupArea.AddThemeConstantOverride("separation", 8);
            groupArea.AddChild(pageTabs);
            if (Ui.GroupBars.TryGetValue(name, out Func<Control>? buildBar))
            {
                try
                {
                    groupArea.AddChild(buildBar());
                }
                catch (Exception e)
                {
                    Log.Error($"The {name} bar failed to build", e);
                }
            }
            var group = new GroupEntry { Name = name, Tab = tab, PageTabs = groupArea };

            var pageButtons = new ButtonGroup();
            foreach (PageSpec spec in pages.Where(p => p.Group == name))
            {
                var entry = new PageEntry { Spec = spec };
                var pageTab = new Button { Text = "> " + spec.Title, ThemeTypeVariation = Styles.PageTab, ToggleMode = true, ButtonGroup = pageButtons, FocusMode = Control.FocusModeEnum.None };
                pageTab.Pressed += () => Show(entry);
                entry.Tab = pageTab;
                pageTabs.AddChild(pageTab);
                group.Pages.Add(entry);
            }

            tab.Pressed += () => Show(group.Pages.First());
            groupTabs.AddChild(tab);
            pageTabHost.AddChild(groupArea);
            groups.Add(group);
        }

        PageEntry? start = groups.SelectMany(g => g.Pages).FirstOrDefault(e => e.Spec.Id == MeridianSettings.Current.LastPage)
            ?? groups.FirstOrDefault()?.Pages.FirstOrDefault();
        if (start != null)
            Show(start);
    }

    private void Show(PageEntry entry)
    {
        if (current?.Root != null)
            current.Root.Visible = false;
        current = entry;

        foreach (GroupEntry group in groups)
        {
            bool owns = group.Pages.Contains(entry);
            group.PageTabs.Visible = owns;
            if (owns)
                group.Tab.SetPressedNoSignal(true);
        }
        entry.Tab?.SetPressedNoSignal(true);

        pageTitle.Text = entry.Spec.Title;
        pageSubtitle.Text = entry.Spec.Subtitle ?? "";
        pageSubtitle.Visible = !string.IsNullOrEmpty(entry.Spec.Subtitle);

        if (entry.Root == null)
            BuildPage(entry);
        entry.Root!.Visible = true;
        FitPageWidth();
        // Wrapped text settles its height a frame later, which can nudge the scroll: reset after.
        scroll.ScrollVertical = 0;
        Callable.From(() => scroll.ScrollVertical = 0).CallDeferred();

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

    private void FitPageWidth()
    {
        const float scrollbarRoom = 16;
        pageHost.CustomMinimumSize = new Vector2(Math.Min(scroll.Size.X - scrollbarRoom, MaxPageWidth), 0);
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
        string meridian = $"Meridian {MeridianInfo.VersionText}";
        if (player == null)
        {
            heading.Text = "Meridian";
            headerInfo.Text = $"No journey loaded  ·  Ascension Sandbox {Game.Version}";
        }
        else
        {
            heading.Text = $"{player.FullName}, {RealmName(player)}";
            headerInfo.Text = $"{player.SpiritStones:N0} spirit stones  ·  {meridian}";
        }

        PageEntry? entry = current;
        if (entry?.Built == null || entry.Failed)
        {
            notice.Visible = false;
            return;
        }

        bool hasJourney = player != null;
        notice.Visible = !hasJourney && entry.Built.HasJourneyRows;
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

    private static string RealmName(Cultivation.Sim.Characters.Character c) =>
        $"{Regex.Replace(c.Realm.ToString(), "(?<=[a-z])(?=[A-Z])", " ")} {c.Cultivation.Stage}";

    // --- Open / close -------------------------------------------------------------------------------

    public void Open()
    {
        if (MeridianInfo.IsMobile)
        {
            if (!placed)
            {
                placed = true;
                Window.GetTree().Root.SizeChanged += FitToScreen; // rotation, split screen
            }
            FitToScreen();
            Window.Show();
            Window.GrabFocus();
            Log.Info($"Meridian window opened ({Window.Size.X}x{Window.Size.Y} at {Window.Position.X},{Window.Position.Y}, shown: {Window.Visible})");
            return;
        }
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
        var rect = new Rect2I(r[0], r[1], Math.Max(r[2], 780), Math.Max(r[3], 540));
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

    /// <summary>Mobile: the window fills the screen's safe area.</summary>
    private void FitToScreen()
    {
        Viewport host = Window.GetTree().Root;
        Vector2 size = host.GetVisibleRect().Size;
        (float left, float top, float right, float bottom) = MobileUi.SafeInsets(host);
        Window.Position = new Vector2I((int)left, (int)top);
        Window.Size = new Vector2I((int)Math.Max(320, size.X - left - right), (int)Math.Max(240, size.Y - top - bottom));
    }

    private void SaveRect()
    {
        if (!Window.Visible || MeridianInfo.IsMobile)
            return;
        MeridianSettings.Current.PanelRect = new[] { Window.Position.X, Window.Position.Y, Window.Size.X, Window.Size.Y };
        MeridianSettings.Save();
    }

    // --- Messages -----------------------------------------------------------------------------------

    /// <summary>A line at the foot of the window, coloured like the game's chronicle, that fades.</summary>
    public void Toast(string message, ToastKind kind)
    {
        toast.Text = message;
        toast.AddThemeColorOverride("font_color", kind switch
        {
            ToastKind.Success => UiColors.Gold,
            ToastKind.Warning => UiColors.GoldDark,
            ToastKind.Error => UiColors.Blood,
            _ => UiColors.Parchment,
        });
        toastTween?.Kill();
        toast.Modulate = new Color(1, 1, 1, 1);
        toastTween = Window.CreateTween();
        toastTween.TweenInterval(kind == ToastKind.Error ? 8.0 : 4.0);
        toastTween.TweenProperty(toast, "modulate:a", 0.0, 0.6);
    }

    public void UpdateHint()
    {
        Hotkey? key = Ui.ToggleHotkey;
        hint.Text = key == null || key.Combo.IsNone || MeridianInfo.IsMobile ? "" : $"{key.Combo}: show or hide";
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

    private static void Margins(MarginContainer m, int left, int top, int right, int bottom)
    {
        m.AddThemeConstantOverride("margin_left", left);
        m.AddThemeConstantOverride("margin_top", top);
        m.AddThemeConstantOverride("margin_right", right);
        m.AddThemeConstantOverride("margin_bottom", bottom);
    }
}
