using Godot;

namespace Meridian.UI;

/// <summary>A labelled bar for <see cref="SectionBuilder.Meters"/>.</summary>
public readonly record struct Meter(string Label, double Value, double Max = 100, string? Text = null);

/// <summary>
/// Builds a page out of sections (cards) and rows. Every row has the same shape - a title and a
/// short description on the left, its control on the right - so all pages, from any mod, look alike.
///
/// Values are bound with getters: the page re-reads them a few times a second while it is visible,
/// so what you see always matches the game.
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
        Root.AddThemeConstantOverride("separation", 16);
    }

    /// <summary>Every control on this page works on the loaded journey: they are disabled on the menus.
    /// For only some sections, use <see cref="SectionBuilder.RequiresJourney"/> instead.</summary>
    public PageBuilder RequiresJourney()
    {
        NeedsJourney = true;
        return this;
    }

    /// <summary>Adds a card with a heading.</summary>
    public SectionBuilder Section(string title, string? description = null)
    {
        var card = new PanelContainer { ThemeTypeVariation = Styles.Card };
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 12);
        card.AddChild(body);

        var header = new VBoxContainer();
        header.AddThemeConstantOverride("separation", 2);
        header.AddChild(new Label { Text = title, ThemeTypeVariation = Styles.SectionTitle });
        if (!string.IsNullOrEmpty(description))
            header.AddChild(Wrapped(description, Styles.SectionDesc));
        body.AddChild(header);

        Root.AddChild(card);
        return new SectionBuilder(this, body);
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
    private readonly VBoxContainer body;
    private RowState? last;
    private bool needsJourney;

    private sealed class RowState
    {
        public readonly Control Row;
        public readonly Label? Desc;
        public readonly List<Control> Inputs = new();
        public string? Unavailable;
        public RowState(Control row, Label? desc) { Row = row; Desc = desc; }
    }

    internal SectionBuilder(PageBuilder page, VBoxContainer body)
    {
        this.page = page;
        this.body = body;
    }

    /// <summary>This section's controls work on the loaded journey: they are disabled on the menus.
    /// Call right after <see cref="PageBuilder.Section"/>.</summary>
    public SectionBuilder RequiresJourney()
    {
        needsJourney = true;
        return this;
    }

    // --- Rows -------------------------------------------------------------------------------------

    /// <summary>An on/off switch.</summary>
    public SectionBuilder Toggle(string title, string description, Func<bool> get, Action<bool> set)
    {
        var toggle = new CheckButton { FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        toggle.Toggled += on => Guard(title, () => set(on));
        Row(title, description, toggle);
        Track(toggle);
        page.Refreshers.Add(() => toggle.SetPressedNoSignal(get()));
        return this;
    }

    /// <summary>A slider with its value shown beside it.</summary>
    public SectionBuilder Slider(string title, string description, double min, double max, double step,
        Func<double> get, Action<double> set, Func<double, string>? format = null)
    {
        format ??= v => v.ToString(step >= 1 ? "0" : "0.0#");
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step,
            CustomMinimumSize = new Vector2(220, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.Click,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        var value = new Label
        {
            ThemeTypeVariation = Styles.Value,
            CustomMinimumSize = new Vector2(64, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        slider.ValueChanged += v =>
        {
            value.Text = format(v);
            Guard(title, () => set(v));
        };
        var box = HBox(14, slider, value);
        Row(title, description, box);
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
    public SectionBuilder Button(string title, string description, string buttonText, Action onClick, bool primary = false)
    {
        var button = MakeButton(buttonText, primary);
        button.Pressed += () => Guard(title, onClick);
        Row(title, description, button);
        Track(button);
        return this;
    }

    /// <summary>A dropdown.</summary>
    public SectionBuilder Choice(string title, string description, IReadOnlyList<string> options, Func<int> get, Action<int> set)
    {
        var option = MakeOption(options);
        option.ItemSelected += i => Guard(title, () => set((int)i));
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
    public SectionBuilder ChoiceAction(string title, string description, IReadOnlyList<string> options, string buttonText, Action<int> onClick, bool primary = false)
    {
        var option = MakeOption(options);
        option.Select(0);
        var button = MakeButton(buttonText, primary);
        button.Pressed += () => Guard(title, () => onClick(option.Selected));
        Row(title, description, HBox(8, option, button));
        Track(option);
        Track(button);
        return this;
    }

    /// <summary>A number field, with optional quick buttons such as ("+10k", 10000).</summary>
    public SectionBuilder Number(string title, string description, double min, double max, Func<double> get, Action<double> set,
        params (string Label, double Delta)[] quick)
    {
        var spin = new SpinBox
        {
            MinValue = min, MaxValue = max, Step = 1, Rounded = true,
            AllowGreater = false, CustomMinimumSize = new Vector2(150, 0),
            SelectAllOnFocus = true,
        };
        spin.ValueChanged += v => Guard(title, () => set(v));
        var box = HBox(8, spin);
        foreach ((string label, double delta) in quick)
        {
            var b = MakeButton(label, primary: false);
            b.Pressed += () => Guard(title, () => set(Math.Clamp(get() + delta, min, max)));
            box.AddChild(b);
            Track(b);
        }
        Row(title, description, box);
        Track(spin);
        page.Refreshers.Add(() =>
        {
            if (!spin.GetLineEdit().HasFocus())
                spin.SetValueNoSignal(get());
        });
        return this;
    }

    /// <summary>A line of live text, e.g. a status read-out.</summary>
    public SectionBuilder Text(Func<string> text)
    {
        var label = PageBuilder.Wrapped("", Styles.RowDesc);
        Separator();
        body.AddChild(label);
        page.Refreshers.Add(() => label.Text = text());
        last = null;
        return this;
    }

    /// <summary>A grid of labelled bars, re-read on every refresh. <paramref name="emptyText"/> shows when there are none.</summary>
    public SectionBuilder Meters(Func<IReadOnlyList<Meter>> items, int columns = 3, string emptyText = "Nothing to show yet.")
    {
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 12);
        var empty = PageBuilder.Wrapped(emptyText, Styles.RowDesc);
        Separator();
        body.AddChild(grid);
        body.AddChild(empty);

        var cells = new List<(Label Name, Label Value, ProgressBar Bar)>();
        page.Refreshers.Add(() =>
        {
            IReadOnlyList<Meter> list = items();
            empty.Visible = list.Count == 0;
            grid.Visible = list.Count > 0;
            while (cells.Count < list.Count)
            {
                var name = new Label { ThemeTypeVariation = Styles.RowDesc, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
                var value = new Label { ThemeTypeVariation = Styles.Value, HorizontalAlignment = HorizontalAlignment.Right };
                var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                var cell = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                cell.AddThemeConstantOverride("separation", 4);
                cell.AddChild(HBox(8, name, value));
                cell.AddChild(bar);
                grid.AddChild(cell);
                cells.Add((name, value, bar));
            }
            for (int i = 0; i < cells.Count; i++)
            {
                bool shown = i < list.Count;
                ((Control)cells[i].Bar.GetParent()).Visible = shown;
                if (!shown)
                    continue;
                Meter m = list[i];
                cells[i].Name.Text = m.Label;
                cells[i].Value.Text = m.Text ?? m.Value.ToString("0");
                cells[i].Bar.MaxValue = m.Max;
                cells[i].Bar.Value = m.Value;
            }
        });
        last = null;
        return this;
    }

    /// <summary>A row with any control on the right. Use for custom widgets.</summary>
    public SectionBuilder Row(string title, string description, Control control)
    {
        Separator();
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        text.AddThemeConstantOverride("separation", 2);
        text.AddChild(new Label { Text = title, ThemeTypeVariation = Styles.RowTitle });
        Label? desc = null;
        if (!string.IsNullOrEmpty(description))
        {
            desc = PageBuilder.Wrapped(description, Styles.RowDesc);
            text.AddChild(desc);
        }
        control.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var row = HBox(24, text, control);
        body.AddChild(row);

        var state = new RowState(row, desc);
        last = state;
        bool requires = page.NeedsJourney || needsJourney;
        if (requires)
            page.HasJourneyRows = true;
        page.Enablers.Add(hasJourney =>
        {
            bool on = (!requires || hasJourney) && state.Unavailable == null;
            foreach (Control input in state.Inputs)
                SetEnabled(input, on);
            row.Modulate = new Color(1, 1, 1, on ? 1f : 0.55f);
        });
        return this;
    }

    /// <summary>
    /// Marks the last row unavailable (e.g. its game hook failed in this game version): it is shown
    /// greyed out with the reason instead of its description.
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

    // --- Helpers ----------------------------------------------------------------------------------

    private void Track(Control input) => last?.Inputs.Add(input);

    private void Separator()
    {
        // The first row follows the header directly; later rows get a hairline between them.
        if (body.GetChildCount() > 1)
            body.AddChild(new HSeparator());
    }

    internal static HBoxContainer HBox(int separation, params Control[] children)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (Control child in children)
            box.AddChild(child);
        return box;
    }

    internal static Button MakeButton(string text, bool primary) => new()
    {
        Text = text,
        ThemeTypeVariation = primary ? Styles.PrimaryButton : "",
        MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        FocusMode = Control.FocusModeEnum.None,
    };

    private static OptionButton MakeOption(IReadOnlyList<string> options)
    {
        var option = new OptionButton { CustomMinimumSize = new Vector2(180, 0), FocusMode = Control.FocusModeEnum.None, FitToLongestItem = true };
        for (int i = 0; i < options.Count; i++)
            option.AddItem(options[i], i);
        return option;
    }

    internal static void SetEnabled(Control control, bool enabled)
    {
        switch (control)
        {
            case BaseButton b: b.Disabled = !enabled; break;
            case SpinBox s: s.Editable = enabled; break;
            case Godot.Slider r: r.Editable = enabled; break;
            case LineEdit l: l.Editable = enabled; break;
        }
    }

    private static void Guard(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error($"'{what}' failed", e);
            Ui.Toast($"{what} failed: {e.Message}", ToastKind.Error);
        }
    }
}
