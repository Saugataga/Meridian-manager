using Cultivation.Sim.Characters;
using Cultivation.Sim.Social;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// "With whom": every living soul but the one being edited, those they know first, then by realm.
/// Looks like the target picker; calls back with the person chosen instead of changing the target.
/// </summary>
internal sealed class PersonPicker
{
    private const int MaxRows = 150;

    public Window Window { get; }

    private readonly Action<Character> picked;
    private readonly LineEdit search;
    private readonly VBoxContainer list;
    private readonly ScrollContainer scroll;
    private readonly Label footer;
    private readonly List<Row> rows = new();
    private List<Entry> everyone = new();

    private sealed record Entry(Character C, int Closeness, string Bond, string Key);

    private sealed class Row
    {
        public required HBoxContainer Root;
        public required Label Name, Bond, Detail;
        public Character? C;
    }

    public PersonPicker(Action<Character> picked)
    {
        this.picked = picked;
        Window = new Window
        {
            Visible = false,
            Title = "With whom",
            Borderless = true,
            Transient = true,
            Exclusive = true,
            WrapControls = false,
            Size = new Vector2I(720, 620),
            MinSize = new Vector2I(520, 400),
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

        main.AddChild(new Label { Text = "With whom", ThemeTypeVariation = Styles.SectionTitle });
        main.AddChild(new Label
        {
            Text = "Whose bond to change. Those already known come first.",
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
        });

        search = new LineEdit { PlaceholderText = "Search by name", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        search.TextChanged += _ => Fill();
        search.TextSubmitted += _ =>
        {
            if (rows.Count > 0 && rows[0].Root.Visible && rows[0].C is { } first)
                Pick(first);
        };
        main.AddChild(search);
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

        everyone = Gather(world, who);
        search.Text = "";
        Fill();
        Ui.PopupFitted(Window);
        search.GrabFocus();
    }

    public void Close() => Window.Hide();

    private void Pick(Character c)
    {
        if (!c.Alive)
        {
            Ui.Toast($"{c.FullName} is no longer of this world.", ToastKind.Warning);
            if (Game.World is { } w && Target.Current is { } who)
                everyone = Gather(w, who);
            Fill();
            return;
        }
        Close();
        picked(c);
    }

    /// <summary>Everyone living but <paramref name="who"/>: family and close bonds, other bonds, their sect, then the rest; higher realms first.</summary>
    private static List<Entry> Gather(World world, Character who)
    {
        var entries = new List<Entry>();
        foreach (Character c in world.Living)
        {
            if (ReferenceEquals(c, who))
                continue;
            RelationFlags flags = who.Relations.GetValueOrDefault(c.Id)?.Flags ?? RelationFlags.None;
            bool close = SocialSystem.AreFamily(who, c) || who.MasterId == c.Id || c.MasterId == who.Id
                || (flags & (RelationFlags.Spouse | RelationFlags.Lover | RelationFlags.Master | RelationFlags.Disciple
                    | RelationFlags.SwornSibling | RelationFlags.Consort | RelationFlags.ConsortOf)) != 0;
            bool known = flags != RelationFlags.None || who.Relations.ContainsKey(c.Id) || c.Relations.ContainsKey(who.Id);
            bool sect = who.FactionId is int f && c.FactionId == f;
            int closeness = close ? 1 : known ? 2 : sect ? 3 : 4;
            string bond = closeness < 4 ? BondsPage.BondWords(world, who, c) : "";
            if (ReferenceEquals(c, Game.Player))
                bond = bond.Length > 0 ? $"{bond}, you" : "you";
            entries.Add(new Entry(c, ReferenceEquals(c, Game.Player) ? 0 : closeness, bond, c.FullName.ToLowerInvariant()));
        }
        entries.Sort((a, b) =>
        {
            int r = a.Closeness.CompareTo(b.Closeness);
            if (r == 0) r = b.C.Realm.CompareTo(a.C.Realm);
            if (r == 0) r = b.C.RealmStage.CompareTo(a.C.RealmStage);
            if (r == 0) r = string.CompareOrdinal(a.Key, b.Key);
            return r;
        });
        return entries;
    }

    private void Fill()
    {
        string query = search.Text.Trim().ToLowerInvariant();
        IEnumerable<Entry> matches = query.Length == 0 ? everyone : everyone.Where(e => e.Key.Contains(query));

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
            rows[i].C = null;
        }

        footer.Text = total == 0
            ? "No one living goes by that name."
            : total > shown
                ? $"{total - shown} more: refine your search."
                : query.Length == 0 ? $"{total} living." : $"{total} found.";
        scroll.ScrollVertical = 0;
    }

    private static void Show(Row row, Entry e)
    {
        Character c = e.C;
        row.C = c;
        row.Root.Visible = true;
        row.Name.Text = c.IsBeast || string.IsNullOrEmpty(c.SexSymbol) ? c.FullName : $"{c.FullName} {c.SexSymbol}";
        row.Bond.Text = e.Bond;
        row.Bond.Visible = e.Bond.Length > 0;

        var parts = new List<string>(4);
        if (c.IsBeast)
            parts.Add("beast");
        parts.Add(c.RealmTitle);
        if (Game.World is { } world)
        {
            parts.Add($"age {c.AgeYears(world.Date)}");
            parts.Add(world.FactionOf(c)?.Name ?? (c.IsBeast ? "wild" : "rogue"));
        }
        if (Target.Current is { } who)
            parts.Add($"opinion {c.OpinionOf(who.Id):+0;-0;0}");
        row.Detail.Text = string.Join(", ", parts);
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
        var bond = new Label { ThemeTypeVariation = Styles.Value };
        bond.AddThemeFontSizeOverride("font_size", 15);
        var top = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("h_separation", 10);
        top.AddChild(name);
        top.AddChild(bond);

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

        var choose = new Button { Text = "Choose", FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        choose.AddThemeFontSizeOverride("font_size", 14);

        var root = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        root.AddThemeConstantOverride("separation", 16);
        root.AddChild(text);
        root.AddChild(choose);
        list.AddChild(root);

        var row = new Row { Root = root, Name = name, Bond = bond, Detail = detail };
        choose.Pressed += () => { if (row.C != null) Pick(row.C); };
        root.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && row.C != null)
            {
                root.AcceptEvent();
                Pick(row.C);
            }
        };
        return row;
    }
}
