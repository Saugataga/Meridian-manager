using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Items;
using Cultivation.Sim.Worlds;
using Godot;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// "Learn an art": every art in the world that can be handed on and that the one being edited does
/// not know yet, highest grade first. Looks like the person picker, with the kind and grade to
/// narrow it. Stays open after learning, so several can be learned in turn.
/// </summary>
internal sealed class ArtPicker
{
    private const int MaxRows = 150;

    private static readonly (string Label, TechniqueKind? Kind)[] Kinds =
    {
        ("Every kind", null),
        ("Methods", TechniqueKind.Method),
        ("Attack arts", TechniqueKind.Attack),
        ("Defensive arts", TechniqueKind.Defense),
        ("Movement arts", TechniqueKind.Movement),
        ("Healing arts", TechniqueKind.Healing),
        ("Support arts", TechniqueKind.Support),
        ("Travel arts", TechniqueKind.Travel),
        ("Gathering arts", TechniqueKind.Gathering),
        ("Concealment arts", TechniqueKind.Concealment),
        ("Soul ward arts", TechniqueKind.SoulWard),
        ("Craft scriptures", TechniqueKind.Craft),
    };

    public Window Window { get; }

    private readonly Func<Technique, bool> picked;
    private readonly LineEdit search;
    private readonly OptionButton kind, grade;
    private readonly VBoxContainer list;
    private readonly ScrollContainer scroll;
    private readonly Label footer;
    private readonly List<Row> rows = new();
    private List<Entry> everything = new();

    private sealed record Entry(Technique T, string Key);

    private sealed class Row
    {
        public required HBoxContainer Root;
        public required Label Name, Kind, Detail;
        public Technique? T;
    }

    /// <param name="picked">Learns the art; true if it was learned (it then leaves the list).</param>
    public ArtPicker(Func<Technique, bool> picked)
    {
        this.picked = picked;
        Window = new Window
        {
            Visible = false,
            Title = "Learn an art",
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

        main.AddChild(new Label { Text = "Learn an art", ThemeTypeVariation = Styles.SectionTitle });
        main.AddChild(new Label
        {
            Text = "Every art in the world that can be handed on. Learned as from a manual: at no mastery, and a method becomes the one cultivated only if that path has none.",
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
        });

        search = new LineEdit { PlaceholderText = "Search by name", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        search.TextChanged += _ => Fill();
        kind = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        foreach ((string label, _) in Kinds)
            kind.AddItem(label);
        kind.ItemSelected += _ => Fill();
        grade = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        grade.AddItem("Any grade");
        for (int g = 1; g <= ArtsFeature.TopGrade; g++)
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

        everything = Gather(world, who);
        search.Text = "";
        Fill();
        Ui.PopupFitted(Window);
        search.GrabFocus();
    }

    public void Close() => Window.Hide();

    private void Pick(Technique t)
    {
        if (!picked(t))
            return;
        if (Game.World is { } w && Target.Current is { } who)
            everything = Gather(w, who);
        Fill();
    }

    /// <summary>Every art that can be handed on and that <paramref name="who"/> does not know: highest grade, then finest quality, first.</summary>
    private static List<Entry> Gather(World world, Character who)
    {
        var entries = new List<Entry>();
        foreach (Technique t in world.Techniques.Values)
        {
            if (!TechniqueForge.Passable(t) || who.Knows(t.Id) != null)
                continue;
            entries.Add(new Entry(t, t.Name.ToLowerInvariant()));
        }
        entries.Sort((a, b) =>
        {
            int r = b.T.Grade.CompareTo(a.T.Grade);
            if (r == 0) r = b.T.Quality.CompareTo(a.T.Quality);
            if (r == 0) r = string.CompareOrdinal(a.Key, b.Key);
            return r;
        });
        return entries;
    }

    private void Fill()
    {
        string query = search.Text.Trim().ToLowerInvariant();
        TechniqueKind? wantKind = Kinds[Math.Max(0, kind.Selected)].Kind;
        int wantGrade = Math.Max(0, grade.Selected);
        IEnumerable<Entry> matches = everything.Where(e =>
            (query.Length == 0 || e.Key.Contains(query))
            && (wantKind == null || e.T.Kind == wantKind)
            && (wantGrade == 0 || e.T.Grade == wantGrade));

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
            rows[i].T = null;
        }

        footer.Text = total == 0
            ? "No art left to learn here."
            : total > shown
                ? $"{total - shown} more: refine your search."
                : $"{total} found.";
        scroll.ScrollVertical = 0;
    }

    private static void Show(Row row, Entry e)
    {
        Technique t = e.T;
        row.T = t;
        row.Root.Visible = true;
        row.Name.Text = t.Name;
        row.Kind.Text = $"{Item.GradeName(t.Grade)} {t.KindName}";

        var parts = new List<string>(4) { $"quality {t.Quality:P0}" };
        if (t.Demonic)
            parts.Add("demonic");
        if (t.Forbidden != ForbiddenCost.None)
            parts.Add("forbidden");
        string detail = string.Join(", ", parts) + ". " + t.Summary + ".";
        if (Target.Current is { } who)
        {
            if (TechniqueForge.NotForBody(who, t) is { } notForBody)
                detail += $" Cannot be learned: {notForBody}.";
            else if (!TechniqueForge.CanComprehend(who, t))
                detail += $" {ArtEdits.Capital(TechniqueForge.Requirement(who, t))}; learned here all the same.";
        }
        row.Detail.Text = detail;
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

        var learn = new Button { Text = "Learn", FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        learn.AddThemeFontSizeOverride("font_size", 14);

        var root = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 16);
        root.AddChild(text);
        root.AddChild(learn);
        list.AddChild(root);

        var row = new Row { Root = root, Name = name, Kind = kindLabel, Detail = detail };
        learn.Pressed += () => { if (row.T != null) Pick(row.T); };
        return row;
    }
}
