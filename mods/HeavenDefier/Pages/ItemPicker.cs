using Cultivation.Sim.Characters;
using Cultivation.Sim.Items;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// "Add a material" / "Add a crafted good" / "Add a manual": a searchable list of what can be put
/// in the bag, highest grade first, with the kind and grade to narrow it. Looks like the art
/// picker. Stays open after adding, so several can be added in turn.
/// </summary>
internal sealed class ItemPicker
{
    private const int MaxRows = 150;

    /// <summary>One thing that can be added. <paramref name="Detail"/> is read only for the rows shown.</summary>
    public sealed record Entry(object Value, string Name, string Kind, int Grade, string Search, Func<string> Detail);

    public Window Window { get; }

    private readonly Func<World, Character, List<Entry>> gather;
    private readonly Func<Entry, bool> picked;
    private readonly Func<string> note;
    private readonly string buttonText;
    private readonly string emptyText;
    private readonly LineEdit search;
    private readonly OptionButton kind, grade;
    private readonly Label noteLabel;
    private readonly VBoxContainer list;
    private readonly ScrollContainer scroll;
    private readonly Label footer;
    private readonly List<Row> rows = new();
    private List<Entry> everything = new();
    private List<string> kinds = new();

    private sealed class Row
    {
        public required HBoxContainer Root;
        public required Label Name, Kind, Detail;
        public Entry? E;
    }

    /// <param name="gather">Everything that can be added, in the order to show.</param>
    /// <param name="picked">Adds the entry; true if it was added.</param>
    /// <param name="note">A live line under the title, e.g. how many each Add gives.</param>
    public ItemPicker(string title, string blurb, string buttonText, string emptyText,
        Func<World, Character, List<Entry>> gather, Func<Entry, bool> picked, Func<string> note)
    {
        this.gather = gather;
        this.picked = picked;
        this.note = note;
        this.buttonText = buttonText;
        this.emptyText = emptyText;
        Window = new Window
        {
            Visible = false,
            Title = title,
            Borderless = true,
            Transient = true,
            Exclusive = true,
            WrapControls = false,
            Size = new Vector2I(760, 640),
            MinSize = new Vector2I(540, 420),
        };
        Window.CloseRequested += Close;
        Window.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                Window.SetInputAsHandled();
                Close();
            }
        };

        var background = new Godot.Panel { ThemeTypeVariation = "MWindowBg" };
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Window.AddChild(background);

        var outer = new MarginContainer();
        outer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "top", "right", "bottom" })
            outer.AddThemeConstantOverride("margin_" + side, 10);
        Window.AddChild(outer);

        var frame = new PanelContainer();
        outer.AddChild(frame);
        var main = new VBoxContainer();
        main.AddThemeConstantOverride("separation", 8);
        frame.AddChild(main);

        main.AddChild(new Label { Text = title, ThemeTypeVariation = Styles.SectionTitle });
        main.AddChild(new Label
        {
            Text = blurb,
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
        });
        noteLabel = new Label { ThemeTypeVariation = Styles.Value, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(120, 0) };
        noteLabel.AddThemeFontSizeOverride("font_size", 15);
        main.AddChild(noteLabel);

        search = new LineEdit { PlaceholderText = "Search by name, kind, element or grade", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        search.TextChanged += _ => Fill();
        kind = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        kind.ItemSelected += _ => Fill();
        grade = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        grade.AddItem("Any grade");
        for (int g = 1; g <= Item.TopGrade; g++)
            grade.AddItem(Item.GradeName(g));
        grade.ItemSelected += _ => Fill();

        // Search on its own line, the dropdowns beneath at a set width: sized to their longest
        // option, the three side by side could be wider than the window and push the list's
        // buttons out of sight.
        foreach (OptionButton o in new[] { kind, grade })
        {
            o.FitToLongestItem = false;
            o.ClipText = true;
            o.CustomMinimumSize = new Vector2(220, 0);
        }
        var filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 8);
        filters.AddChild(kind);
        filters.AddChild(grade);
        main.AddChild(search);
        main.AddChild(filters);
        main.AddChild(new HSeparator());

        scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var listMargin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        listMargin.AddThemeConstantOverride("margin_right", 16);
        list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 10);
        listMargin.AddChild(list);
        scroll.AddChild(listMargin);
        main.AddChild(scroll);

        main.AddChild(new HSeparator());
        footer = new Label { ThemeTypeVariation = Styles.Dim, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var close = new Button { Text = "Close", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += Close;
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 12);
        bottom.AddChild(footer);
        bottom.AddChild(close);
        main.AddChild(bottom);
    }

    public void Open()
    {
        if (Game.World is not { } world || Target.Current is not { } who)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return;
        }
        if (Window.Theme == null && Window.GetParent() is Control parent && parent.IsInsideTree())
            Window.Theme = parent.GetWindow()?.Theme;

        everything = gather(world, who);
        int keep = kind.Selected;
        string kept = keep > 0 && keep - 1 < kinds.Count ? kinds[keep - 1] : "";
        kinds = everything.Select(e => e.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        kind.Clear();
        kind.AddItem("Every kind");
        foreach (string k in kinds)
            kind.AddItem(k);
        kind.Select(Math.Max(0, kinds.IndexOf(kept) + 1));

        noteLabel.Text = note();
        search.Text = "";
        Fill();
        Window.PopupCentered();
        search.GrabFocus();
    }

    public void Close() => Window.Hide();

    private void Pick(Entry e)
    {
        if (picked(e))
            noteLabel.Text = note();
    }

    private void Fill()
    {
        string query = search.Text.Trim().ToLowerInvariant();
        string? wantKind = kind.Selected > 0 && kind.Selected - 1 < kinds.Count ? kinds[kind.Selected - 1] : null;
        int wantGrade = Math.Max(0, grade.Selected);
        IEnumerable<Entry> matches = everything.Where(e =>
            (query.Length == 0 || e.Search.Contains(query))
            && (wantKind == null || e.Kind == wantKind)
            && (wantGrade == 0 || e.Grade == wantGrade));

        int shown = 0, total = 0;
        foreach (Entry e in matches)
        {
            total++;
            if (shown >= MaxRows)
                continue;
            Show(RowAt(shown), e);
            shown++;
        }
        for (int i = shown; i < rows.Count; i++)
        {
            rows[i].Root.Visible = false;
            rows[i].E = null;
        }

        footer.Text = total == 0
            ? emptyText
            : total > shown
                ? $"{total - shown} more: refine your search."
                : $"{total} found.";
        scroll.ScrollVertical = 0;
    }

    private static void Show(Row row, Entry e)
    {
        row.E = e;
        row.Root.Visible = true;
        row.Name.Text = e.Name;
        row.Kind.Text = $"{Item.GradeName(e.Grade)} {e.Kind}";
        row.Detail.Text = e.Detail();
        row.Detail.Visible = row.Detail.Text.Length > 0;
    }

    private Row RowAt(int i)
    {
        while (rows.Count <= i)
            rows.Add(MakeRow());
        return rows[i];
    }

    private Row MakeRow()
    {
        var name = new Label();
        var kindLabel = new Label { ThemeTypeVariation = Styles.Value };
        kindLabel.AddThemeFontSizeOverride("font_size", 15);
        var top = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("h_separation", 10);
        top.AddChild(name);
        top.AddChild(kindLabel);

        var detail = new Label
        {
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(top);
        text.AddChild(detail);

        var add = new Button { Text = buttonText, FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        add.AddThemeFontSizeOverride("font_size", 14);

        var root = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 16);
        root.AddChild(text);
        root.AddChild(add);
        list.AddChild(root);

        var row = new Row { Root = root, Name = name, Kind = kindLabel, Detail = detail };
        add.Pressed += () => { if (row.E != null) Pick(row.E); };
        return row;
    }
}
