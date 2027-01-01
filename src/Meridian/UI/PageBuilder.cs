using System.Globalization;
using Godot;

namespace Meridian.UI;

/// <summary>A labelled bar for <see cref="SectionBuilder.Meters"/>.</summary>
public readonly record struct Meter(string Label, double Value, double Max = 100, string? Text = null);

/// <summary>One entry of <see cref="SectionBuilder.Items"/>: <paramref name="Key"/> is passed back when its button is pressed.</summary>
public readonly record struct ListItem(string Key, string Title, string Description = "");

/// <summary>
/// Builds a page out of sections and rows, using the game's own controls, so pages from any mod
/// look like part of Ascension Sandbox.
///
/// Values are bound with getters: the page re-reads them a few times a second while it is shown.
/// After any change made through a row, the game's screen is redrawn so the change shows at once.
/// </summary>
public sealed class PageBuilder
{
    internal readonly VBoxContainer Root = new();
    internal readonly List<Action> Refreshers = new();
    internal readonly List<Action<bool>> Enablers = new();
    internal bool NeedsJourney;
    internal bool HasJourneyRows;

    internal PageBuilder()
    {
        Root.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Root.AddThemeConstantOverride("separation", 30);
    }

    /// <summary>Every control on this page works on the loaded journey: they are disabled on the menus.
    /// For only some sections, use <see cref="SectionBuilder.RequiresJourney"/> instead.</summary>
    public PageBuilder RequiresJourney()
    {
        NeedsJourney = true;
        return this;
    }

    /// <summary>Adds a section: a gold heading with a rule beneath, then its rows.</summary>
    public SectionBuilder Section(string title, string? description = null)
    {
        var section = new VBoxContainer();
        section.AddThemeConstantOverride("separation", 6);
        section.AddChild(new Label { Text = title, ThemeTypeVariation = Styles.SectionTitle });
        if (!string.IsNullOrEmpty(description))
            section.AddChild(Wrapped(description, Styles.Dim));
        section.AddChild(new HSeparator());

        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 14);
        var rowsMargin = new MarginContainer();
        rowsMargin.AddThemeConstantOverride("margin_top", 6);
        rowsMargin.AddChild(rows);
        section.AddChild(rowsMargin);

        Root.AddChild(section);
        return new SectionBuilder(this, rows);
    }

    /// <summary>A section whose heading is re-read on every refresh, e.g. "Where you stand" / "Where they stand".</summary>
    public SectionBuilder Section(Func<string> title, string? description = null)
    {
        SectionBuilder section = Section(title(), description);
        var heading = (Label)Root.GetChild(Root.GetChildCount() - 1).GetChild(0);
        Refreshers.Add(() => heading.Text = title());
        return section;
    }

    /// <summary>Runs <paramref name="refresh"/> whenever the page refreshes.</summary>
    public PageBuilder OnRefresh(Action refresh)
    {
        Refreshers.Add(refresh);
        return this;
    }

    internal static Label Wrapped(string text, string style) => new()
    {
        Text = text,
        ThemeTypeVariation = style,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(120, 0),
    };
}

public sealed class SectionBuilder
{
    private readonly PageBuilder page;
    private readonly VBoxContainer rows;
    private RowState? last;
    private bool needsJourney;

    private sealed class RowState
    {
        public readonly Label? Desc;
        public readonly List<Control> Inputs = new();
        public string? Unavailable;
        public RowState(Label? desc) => Desc = desc;
    }

    internal SectionBuilder(PageBuilder page, VBoxContainer rows)
    {
        this.page = page;
        this.rows = rows;
    }

    /// <summary>This section's controls work on the loaded journey: they are disabled on the menus.
    /// Call right after <see cref="PageBuilder.Section(string, string?)"/>.</summary>
    public SectionBuilder RequiresJourney()
    {
        needsJourney = true;
        return this;
    }

    // --- Rows -------------------------------------------------------------------------------------

    /// <summary>An on/off setting, shown as a game button that reads "On" or "Off".</summary>
    public SectionBuilder Toggle(string title, string description, Func<bool> get, Action<bool> set)
    {
        Button toggle = MakeToggle(on => Apply(title, () => set(on)));
        Row(title, description, toggle);
        Track(toggle);
        page.Refreshers.Add(() => ShowToggle(toggle, get()));
        return this;
    }

    /// <summary>A slider with its value shown beside it.</summary>
    public SectionBuilder Slider(string title, string description, double min, double max, double step,
        Func<double> get, Action<double> set, Func<double, string>? format = null)
    {
        format ??= v => v.ToString(step >= 1 ? "0" : "0.0#", CultureInfo.InvariantCulture);
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step,
            CustomMinimumSize = new Vector2(200, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.Click,
        };
        var value = new Label { ThemeTypeVariation = Styles.Value, CustomMinimumSize = new Vector2(56, 0), HorizontalAlignment = HorizontalAlignment.Right };
        slider.ValueChanged += v =>
        {
            value.Text = format(v);
            Apply(title, () => set(v));
        };
        Row(title, description, HBox(12, slider, value));
        Track(slider);
        page.Refreshers.Add(() =>
        {
            if (slider.HasFocus() && Input.IsMouseButtonPressed(MouseButton.Left))
                return; // don't fight the player while they drag
            double v = get();
            slider.SetValueNoSignal(v);
            value.Text = format(v);
        });
        return this;
    }

    /// <summary>A button that runs an action.</summary>
    public SectionBuilder Button(string title, string description, string buttonText, Action onClick)
    {
        Button button = MakeButton(buttonText);
        button.Pressed += () => Apply(title, onClick);
        Row(title, description, button);
        Track(button);
        return this;
    }

    /// <summary>A dropdown.</summary>
    public SectionBuilder Choice(string title, string description, IReadOnlyList<string> options, Func<int> get, Action<int> set)
    {
        OptionButton option = MakeOption(options);
        option.ItemSelected += i => Apply(title, () => set((int)i));
        Row(title, description, option);
        Track(option);
        page.Refreshers.Add(() =>
        {
            int i = get();
            if (option.Selected != i && !option.GetPopup().Visible)
                option.Select(i);
        });
        return this;
    }

    /// <summary>A dropdown plus a button that acts on the chosen entry.</summary>
    public SectionBuilder ChoiceAction(string title, string description, IReadOnlyList<string> options, string buttonText, Action<int> onClick)
    {
        OptionButton option = MakeOption(options);
        option.Select(0);
        Button button = MakeButton(buttonText);
        button.Pressed += () => Apply(title, () => onClick(option.Selected));
        Row(title, description, HBox(6, option, button));
        Track(option);
        Track(button);
        return this;
    }

    /// <summary>
    /// A number: type a value and press Set (or Enter) to apply it. Optional quick buttons add to
    /// the current value, e.g. ("+10k", 10_000); they are clamped to min/max.
    /// </summary>
    public SectionBuilder Number(string title, string description, double min, double max, Func<double> get, Action<double> set,
        params (string Label, double Delta)[] quick)
    {
        var field = new LineEdit { CustomMinimumSize = new Vector2(150, 0), SelectAllOnFocus = true, Alignment = HorizontalAlignment.Right };
        Button setButton = MakeButton("Set");

        void Commit()
        {
            if (!TryParseNumber(field.Text, out double value))
            {
                Ui.Toast($"{title}: \"{field.Text}\" is not a number.", ToastKind.Error);
                return;
            }
            value = Math.Clamp(Math.Round(value), min, max);
            Apply(title, () => set(value));
            field.Text = Format(value);
            field.ReleaseFocus();
            Ui.Toast($"{title} set to {Format(value)}.", ToastKind.Success);
        }

        setButton.Pressed += Commit;
        field.TextSubmitted += _ => Commit();

        HBoxContainer box = HBox(6, field, setButton);
        var quickButtons = new List<Button>();
        foreach ((string label, double delta) in quick)
        {
            Button b = MakeButton(label);
            b.Pressed += () => Apply(title, () => set(Math.Clamp(get() + delta, min, max)));
            box.AddChild(b);
            quickButtons.Add(b);
        }
        Row(title, description, box);
        Track(field);
        Track(setButton);
        foreach (Button b in quickButtons)
            Track(b);
        page.Refreshers.Add(() =>
        {
            if (!field.HasFocus())
                field.Text = Format(get());
        });
        return this;
    }

    /// <summary>A line of live text, e.g. a status read-out.</summary>
    public SectionBuilder Text(Func<string> text)
    {
        Label label = PageBuilder.Wrapped("", Styles.Dim);
        rows.AddChild(label);
        page.Refreshers.Add(() => label.Text = text());
        last = null;
        return this;
    }

    /// <summary>A grid of labelled bars, re-read on every refresh. <paramref name="emptyText"/> shows when there are none.</summary>
    public SectionBuilder Meters(Func<IReadOnlyList<Meter>> items, int columns = 3, string emptyText = "Nothing to show yet.")
    {
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 28);
        grid.AddThemeConstantOverride("v_separation", 10);
        Label empty = PageBuilder.Wrapped(emptyText, Styles.Dim);
        rows.AddChild(grid);
        rows.AddChild(empty);

        // A name and value that fit on one line share it; a long pair ("Qi Refinement" with
        // "Peak Deity Transformation") puts the value on its own line, so neither is cut off and the
        // grid never grows wider than the page.
        const int OneLine = 30;
        var cells = new List<(Control Cell, Label Name, Label Value, Label Below, ProgressBar Bar)>();
        page.Refreshers.Add(() =>
        {
            IReadOnlyList<Meter> list = items();
            empty.Visible = list.Count == 0;
            grid.Visible = list.Count > 0;
            while (cells.Count < list.Count)
            {
                var name = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
                name.AddThemeFontSizeOverride("font_size", 15);
                var value = new Label { ThemeTypeVariation = Styles.Value, HorizontalAlignment = HorizontalAlignment.Right };
                value.AddThemeFontSizeOverride("font_size", 15);
                var below = new Label { ThemeTypeVariation = Styles.Value, ClipText = true, Visible = false };
                below.AddThemeFontSizeOverride("font_size", 15);
                var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                var cell = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                cell.AddThemeConstantOverride("separation", 2);
                cell.AddChild(HBox(8, name, value));
                cell.AddChild(below);
                cell.AddChild(bar);
                grid.AddChild(cell);
                cells.Add((cell, name, value, below, bar));
            }
            for (int i = 0; i < cells.Count; i++)
            {
                cells[i].Cell.Visible = i < list.Count;
                if (i >= list.Count)
                    continue;
                Meter m = list[i];
                string text = m.Text ?? m.Value.ToString("0");
                bool split = m.Label.Length + text.Length > OneLine;
                cells[i].Name.Text = m.Label;
                cells[i].Value.Text = split ? "" : text;
                cells[i].Value.Visible = !split;
                cells[i].Below.Text = split ? text : "";
                cells[i].Below.Visible = split;
                cells[i].Bar.MaxValue = m.Max;
                cells[i].Bar.Value = m.Value;
            }
        });
        last = null;
        return this;
    }

    /// <summary>
    /// A list that changes, re-read on every refresh: one row per entry, each with a button (e.g.
    /// "Remove") that passes the entry's key to <paramref name="onClick"/>. <paramref name="emptyText"/>
    /// shows when there are none.
    /// </summary>
    public SectionBuilder Items(Func<IReadOnlyList<ListItem>> items, string buttonText, Action<string> onClick, string emptyText = "None.")
    {
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 14);
        Label empty = PageBuilder.Wrapped(emptyText, Styles.Dim);
        rows.AddChild(list);
        rows.AddChild(empty);

        bool requires = page.NeedsJourney || needsJourney;
        if (requires)
            page.HasJourneyRows = true;
        bool enabled = !requires;
        var buttons = new List<Button>();
        page.Enablers.Add(hasJourney =>
        {
            enabled = !requires || hasJourney;
            foreach (Button b in buttons)
                b.Disabled = !enabled;
        });

        string shown = "\0";
        var labels = new List<(Label Title, Label Desc)>();
        page.Refreshers.Add(() =>
        {
            IReadOnlyList<ListItem> current = items();
            empty.Visible = current.Count == 0;
            list.Visible = current.Count > 0;
            string keys = string.Join("\n", current.Select(i => i.Key));
            if (keys != shown)
            {
                shown = keys;
                foreach (Node child in list.GetChildren())
                {
                    list.RemoveChild(child);
                    child.QueueFree();
                }
                buttons.Clear();
                labels.Clear();
                foreach (ListItem item in current)
                {
                    string key = item.Key;
                    var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                    text.AddThemeConstantOverride("separation", 0);
                    // The title wraps too: a long name ("Ten Thousand Battles Indestructible Body
                    // Sutra") would otherwise hold the whole page wider than a phone's screen.
                    Label title = PageBuilder.Wrapped("", "");
                    Label desc = PageBuilder.Wrapped("", Styles.Dim);
                    text.AddChild(title);
                    text.AddChild(desc);
                    Button button = MakeButton(buttonText);
                    button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                    button.Disabled = !enabled;
                    button.Pressed += () => Apply(buttonText, () => onClick(key));
                    list.AddChild(HBox(24, text, button));
                    buttons.Add(button);
                    labels.Add((title, desc));
                }
            }
            for (int i = 0; i < labels.Count && i < current.Count; i++)
            {
                labels[i].Title.Text = current[i].Title;
                labels[i].Desc.Text = current[i].Description;
                labels[i].Desc.Visible = current[i].Description.Length > 0;
            }
        });
        last = null;
        return this;
    }

    /// <summary>A row with any control on the right. Use for custom widgets.</summary>
    public SectionBuilder Row(string title, string description, Control control)
    {
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(new Label { Text = title });
        Label? desc = null;
        if (!string.IsNullOrEmpty(description))
        {
            desc = PageBuilder.Wrapped(description, Styles.Dim);
            text.AddChild(desc);
        }
        control.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        Container row;
        if (MeridianInfo.IsMobile && !(control is BaseButton and not OptionButton))
        {
            // A phone's page column is narrow: a field, a list or a row of buttons goes on its own line
            // under the text, so the text keeps the column's whole width. A lone button stays beside it.
            var stack = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            stack.AddThemeConstantOverride("separation", 4);
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            text.Visible = !string.IsNullOrEmpty(title) || desc != null; // no empty line above a bare list
            stack.AddChild(text);
            if (control is HBoxContainer strip)
            {
                // Even on its own line a strip (a field, Set and quick buttons) can be wider than the
                // screen, and one control wider than the column makes the whole page wider: every
                // text on it then runs off the edge. So the strip wraps onto more lines.
                HFlowContainer flow = Flowing(strip);
                stack.AddChild(flow);
                stack.AddChild(strip); // hidden, it hands on whatever is added to it later
            }
            else
            {
                control.SizeFlagsHorizontal = HasOption(control) ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin;
                stack.AddChild(control);
            }
            row = stack;
        }
        else
        {
            row = HBox(24, text, control);
        }
        rows.AddChild(row);

        var state = new RowState(desc);
        last = state;
        bool requires = page.NeedsJourney || needsJourney;
        if (requires)
            page.HasJourneyRows = true;
        page.Enablers.Add(hasJourney =>
        {
            bool on = (!requires || hasJourney) && state.Unavailable == null;
            foreach (Control input in state.Inputs)
                SetEnabled(input, on);
            row.Modulate = new Color(1, 1, 1, on ? 1f : 0.5f);
        });
        return this;
    }

    /// <summary>
    /// Marks the last row unavailable (e.g. its game hook failed in this game version): it is
    /// greyed out and its description is replaced with the reason.
    /// </summary>
    public SectionBuilder Unavailable(string? reason)
    {
        if (last == null || reason == null)
            return this;
        last.Unavailable = reason;
        if (last.Desc != null)
        {
            last.Desc.Text = reason;
            last.Desc.AddThemeColorOverride("font_color", UiColors.Blood);
        }
        return this;
    }

    // --- Building blocks, also used by Meridian's own pages ---------------------------------------

    private void Track(Control input) => last?.Inputs.Add(input);

    internal static HBoxContainer HBox(int separation, params Control[] children)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (Control child in children)
            box.AddChild(child);
        return box;
    }

    internal static Button MakeButton(string text) => new()
    {
        Text = text,
        FocusMode = Control.FocusModeEnum.None,
    };

    internal static Button MakeToggle(Action<bool> onToggled)
    {
        var toggle = new Button { ToggleMode = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(84, 0) };
        toggle.Toggled += on =>
        {
            toggle.Text = on ? "On" : "Off";
            onToggled(on);
        };
        ShowToggle(toggle, false);
        return toggle;
    }

    internal static void ShowToggle(Button toggle, bool on)
    {
        toggle.SetPressedNoSignal(on);
        toggle.Text = on ? "On" : "Off";
    }

    /// <summary>
    /// Phone: the controls of a strip move into a flow that fills the line and wraps, so a strip is
    /// never wider than its widest control. A strip nested in it (e.g. quick buttons after a field and
    /// Set) gives up its controls too, so they wrap one by one. The strip itself stays, hidden: a
    /// control added to it later moves into the flow.
    /// </summary>
    private static HFlowContainer Flowing(HBoxContainer strip)
    {
        var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        flow.AddThemeConstantOverride("h_separation", strip.GetThemeConstant("separation"));
        flow.AddThemeConstantOverride("v_separation", 4);

        void Take(Node box)
        {
            foreach (Node child in box.GetChildren())
            {
                box.RemoveChild(child);
                if (child is HBoxContainer inner)
                {
                    Take(inner);
                    inner.QueueFree();
                    continue;
                }
                if (child is Control c)
                    c.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                flow.AddChild(child);
            }
        }

        Take(strip);
        strip.Visible = false;
        strip.ChildEnteredTree += child => Callable.From(() =>
        {
            if (child.GetParent() == strip)
            {
                strip.RemoveChild(child);
                flow.AddChild(child);
            }
        }).CallDeferred();
        return flow;
    }

    private static bool HasOption(Control control) =>
        control is OptionButton || control.GetChildren().Any(c => c is OptionButton);

    private const int MaxOptionChars = 34;

    private static OptionButton MakeOption(IReadOnlyList<string> options)
    {
        var option = new OptionButton { CustomMinimumSize = new Vector2(190, 0), FocusMode = Control.FocusModeEnum.None, FitToLongestItem = true };
        if (MeridianInfo.IsMobile)
        {
            // Sized to the longest choice, some lists are wider than a phone: the list fills its line
            // instead and a long choice ends in "…" (the open list shows it whole).
            option.FitToLongestItem = false;
            option.ClipText = true;
            option.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            option.CustomMinimumSize = new Vector2(220, 0);
            option.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        for (int i = 0; i < options.Count; i++)
            option.AddItem(options[i], i);
        // One very long item (a game list grows with each version) would widen the whole page past
        // the window: such a list gets a fixed width and cuts the shown text short; the open list
        // still shows every item whole.
        if (options.Any(o => o.Length > MaxOptionChars))
        {
            option.FitToLongestItem = false;
            option.ClipText = true;
            option.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            option.CustomMinimumSize = new Vector2(320, 0);
        }
        return option;
    }

    internal static void SetEnabled(Control control, bool enabled)
    {
        switch (control)
        {
            case BaseButton b: b.Disabled = !enabled; break;
            case Godot.Slider s: s.Editable = enabled; break;
            case LineEdit l: l.Editable = enabled; break;
        }
    }

    private static string Format(double value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Accepts "1,000,000", "1000000", "250k", "1.5m", "2b".</summary>
    internal static bool TryParseNumber(string text, out double value)
    {
        string s = text.Trim().Replace(",", "").Replace(" ", "").Replace("_", "").ToLowerInvariant();
        double multiplier = 1;
        if (s.EndsWith('k')) multiplier = 1e3;
        else if (s.EndsWith('m')) multiplier = 1e6;
        else if (s.EndsWith('b')) multiplier = 1e9;
        if (multiplier != 1)
            s = s[..^1];
        bool ok = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        value *= multiplier;
        return ok;
    }

    /// <summary>Runs a change from a control; then redraws the game so it shows at once.</summary>
    private static void Apply(string what, Action action)
    {
        try
        {
            action();
            Game.RefreshScreen();
        }
        catch (Exception e)
        {
            Log.Error($"'{what}' failed", e);
            Ui.Toast($"{what} failed: {e.Message}", ToastKind.Error);
        }
    }
}
