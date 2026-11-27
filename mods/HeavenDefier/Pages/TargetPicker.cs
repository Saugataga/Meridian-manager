using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Social;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// The "whom to edit" list: every living soul in the world, those you know first, then by realm.
/// A child window of the Meridian window, so it wears the same theme.
/// </summary>
internal sealed class TargetPicker
{
    private const int MaxRows = 150;

    public Window Window { get; }

    private readonly LineEdit search;
    private readonly VBoxContainer list;
    private readonly ScrollContainer scroll;
    private readonly Label footer;
    private readonly List<Row> rows = new();

    /// <summary>Everyone living, sorted once per opening: known first, then by realm.</summary>
    private List<Entry> everyone = new();

    private sealed record Entry(Character C, int Closeness, string Bond, string Key);

    private sealed class Row
    {
        public required HBoxContainer Root;
        public required Label Name, Bond, Detail;
        public Character? C;
    }

    public TargetPicker()
    {
        Window = new Window
        {
            Visible = false,
            Title = "Whom to edit",
            Borderless = true, // the picker draws the game's own frame and has its own Close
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

        main.AddChild(new Label { Text = "Whom to edit", ThemeTypeVariation = Styles.SectionTitle });
        main.AddChild(new Label
        {
            Text = "The Character, Dao and Professions pages will change them. Those you know come first.",
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
        });

        search = new LineEdit { PlaceholderText = "Search by name", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        search.TextChanged += _ => Fill();
        search.TextSubmitted += _ =>
        {
            // Enter takes the first match.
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
        listMargin.AddThemeConstantOverride("margin_right", 16); // room for the scrollbar
        list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 10);
        listMargin.AddChild(list);
        scroll.AddChild(listMargin);
        main.AddChild(scroll);

        main.AddChild(new HSeparator());
        footer = new Label { ThemeTypeVariation = Styles.Dim, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var close = new Button { Text = "Close", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += Close;
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 12);
        footer.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        bottom.AddChild(footer);
        bottom.AddChild(close);
        main.AddChild(bottom);
    }

    public void Open()
    {
        if (Game.World is not { } world || Game.Player is not { } player)
            return;
        // A child window takes its parent's theme; set it outright in case it is shown before that settles.
        if (Window.Theme == null && Window.GetParent() is Control parent && parent.IsInsideTree())
            Window.Theme = parent.GetWindow()?.Theme;

        everyone = Gather(world, player);
        search.Text = "";
        Fill();
        Window.PopupCentered();
        search.GrabFocus();
    }

    public void Close() => Window.Hide();

    private void Pick(Character c)
    {
        if (!c.Alive)
        {
            Ui.Toast($"{c.FullName} is no longer of this world.", ToastKind.Warning);
            everyone = Game.World is { } w && Game.Player is { } p ? Gather(w, p) : new();
            Fill();
            return;
        }
        Target.Choose(c);
        Close();
        Game.RefreshScreen();
        Ui.Toast(HeavenDefierMod.IsPlayer(c) ? "Editing you again." : $"Now editing {c.FullName}.", ToastKind.Success);
    }

    // --- The list ---------------------------------------------------------------------------------

    /// <summary>
    /// Everyone living, those you know first: family and sworn bonds, then any other bond
    /// (friend, rival, enemy...), then your sect; within each, the highest realm first.
    /// </summary>
    private static List<Entry> Gather(World world, Character player)
    {
        var entries = new List<Entry>();
        foreach (Character c in world.Living)
        {
            if (ReferenceEquals(c, player))
                continue;
            RelationFlags flags = player.Relations.GetValueOrDefault(c.Id)?.Flags ?? RelationFlags.None;
            bool family = SocialSystem.AreFamily(player, c);
            bool close = family || player.MasterId == c.Id || c.MasterId == player.Id
                || (flags & (RelationFlags.Spouse | RelationFlags.Lover | RelationFlags.Master | RelationFlags.Disciple
                    | RelationFlags.SwornSibling | RelationFlags.Consort | RelationFlags.ConsortOf)) != 0;
            bool sect = player.FactionId is int f && c.FactionId == f;
            int closeness = close ? 1 : flags != RelationFlags.None ? 2 : sect ? 3 : 4;
            string bond = closeness < 4 ? Bond(world, player, c, sect) : "";
            entries.Add(new Entry(c, closeness, bond, c.FullName.ToLowerInvariant()));
        }
        entries.Sort((a, b) =>
        {
            int r = a.Closeness.CompareTo(b.Closeness);
            if (r == 0) r = b.C.Realm.CompareTo(a.C.Realm);
            if (r == 0) r = b.C.RealmStage.CompareTo(a.C.RealmStage);
            if (r == 0) r = string.CompareOrdinal(a.Key, b.Key);
            return r;
        });
        entries.Insert(0, new Entry(player, 0, "you", player.FullName.ToLowerInvariant()));
        return entries;
    }

    /// <summary>The game's own words for a bond ("Father, Friend"), or "of your sect".</summary>
    private static string Bond(World world, Character player, Character c, bool sect)
    {
        string words = "";
        try
        {
            words = Interactions.Describe(world, player, c);
        }
        catch (Exception)
        {
            // Wording only; the list still works without it.
        }
        if (words.Length == 0 && sect)
            words = "of your sect";
        return words;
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

    private void Show(Row row, Entry e)
    {
        Character c = e.C;
        World? world = Game.World;
        row.C = c;
        row.Root.Visible = true;
        row.Name.Text = c.IsBeast || string.IsNullOrEmpty(c.SexSymbol) ? c.FullName : $"{c.FullName} {c.SexSymbol}";
        bool editing = ReferenceEquals(c, Target.Current);
        row.Bond.Text = editing ? (e.Bond.Length > 0 ? $"{e.Bond}, editing" : "editing") : e.Bond;
        row.Bond.Visible = row.Bond.Text.Length > 0;

        var parts = new List<string>(5);
        if (c.IsBeast)
            parts.Add("beast");
        parts.Add(c.RealmTitle);
        if (world != null)
        {
            parts.Add($"age {c.AgeYears(world.Date)}");
            parts.Add(Affiliation(world, c));
            if (Place(world, c) is { } place)
                parts.Add($"at {place}");
        }
        row.Detail.Text = string.Join(", ", parts);
    }

    private static string Affiliation(World world, Character c)
    {
        try
        {
            return Leadership.Affiliation(world, c, c.IsBeast ? "wild" : "rogue");
        }
        catch (Exception)
        {
            return world.FactionOf(c)?.Name ?? (c.IsBeast ? "wild" : "rogue");
        }
    }

    private static string? Place(World world, Character c)
    {
        List<Location> locations = world.Map.Locations;
        return c.LocationId >= 0 && c.LocationId < locations.Count ? locations[c.LocationId].Name : null;
    }

    private Row RowAt(int i)
    {
        while (rows.Count <= i)
            rows.Add(MakeRow());
        return rows[i];
    }

    /// <summary>A text row like the game's own lists: name and bond, then a dim line; click anywhere on it, or Edit.</summary>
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

        var edit = new Button { Text = "Edit", FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        edit.AddThemeFontSizeOverride("font_size", 14); // the game's small list buttons

        var root = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        root.AddThemeConstantOverride("separation", 16);
        root.AddChild(text);
        root.AddChild(edit);
        list.AddChild(root);

        var row = new Row { Root = root, Name = name, Bond = bond, Detail = detail };
        edit.Pressed += () => { if (row.C != null) Pick(row.C); };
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
