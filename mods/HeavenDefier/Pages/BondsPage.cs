using System.Globalization;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Social;
using Cultivation.Sim.Worlds;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// Opinion and bonds between the one being edited and anyone else: with one chosen person, with
/// everyone they know, and with all at once.
/// </summary>
internal sealed class BondsPage : IPage
{
    public int Order => 55;
    public string Id => "meridian.heavendefier.bonds";
    public string Title => "Bonds";
    public string Subtitle => "Opinion, friends, dao companions, masters, sworn siblings and enemies. Each side keeps its own opinion.";

    private const int MaxRows = 40;
    private const ulong ListRefreshMs = 1000;

    private static int? otherId;
    private static bool listDirty = true;
    private static ulong nextListMs;
    private static bool subscribed;

    /// <summary>Controls that act on the chosen person: off until someone is chosen.</summary>
    private readonly List<BaseButton> needOther = new();
    private readonly List<LineEdit> needOtherFields = new();
    private readonly List<KnownRow> known = new();
    private VBoxContainer? knownList;
    private Label? knownFooter;

    private static Character? Who => Target.Current;

    /// <summary>The person chosen to edit bonds with, while alive and not the one being edited.</summary>
    private static Character? Other =>
        otherId is int id && Game.World?.Find(id) is { Alive: true } c && !ReferenceEquals(c, Target.Current) ? c : null;

    public void Build(PageBuilder page)
    {
        page.RequiresJourney();
        if (!subscribed)
        {
            subscribed = true;
            Target.Changed += () => listDirty = true;
            Events.JourneyChanged += () =>
            {
                otherId = null;
                listDirty = true;
            };
        }

        BuildWithSomeone(page);
        BuildBonds(page);
        BuildKnown(page);
        BuildEveryone(page);

        page.OnRefresh(RefreshEnabled);
        page.OnRefresh(RefreshKnown);
    }

    // --- With someone -------------------------------------------------------------------------------

    private void BuildWithSomeone(PageBuilder page)
    {
        var name = new Label { ThemeTypeVariation = Styles.Value, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var choose = new Button { Text = "Choose…", FocusMode = Control.FocusModeEnum.None };
        var picker = new PersonPicker(c =>
        {
            otherId = c.Id;
            listDirty = true;
            Ui.Toast($"Bonds with {c.FullName}.", ToastKind.Success);
        });
        choose.Pressed += picker.Open;
        HBoxContainer box = HBox(12, name, choose);
        box.AddChild(picker.Window);

        page.Section(() => $"{Target.Whose} bond with {Other?.FullName ?? "someone"}")
            .Row("Person", "Anyone living. Those already known come first.", box)
            .Text(Status)
            .Row("Opinion of them", "How the one you edit regards them, -100 to 100. At 50 they count them a friend; below 20 that ends. Devoted is 100, Hostile -60.",
                OpinionControl(() => Who is { } t && Other is { } o ? t.OpinionOf(o.Id) : 0,
                    (w, t, o, v) => BondEdits.SetOpinion(w, t, o, v)))
            .Row("Their opinion", "How they regard the one you edit. The game keeps each side apart.",
                OpinionControl(() => Who is { } t && Other is { } o ? o.OpinionOf(t.Id) : 0,
                    (w, t, o, v) => BondEdits.SetOpinion(w, o, t, v)))
            .Row("Both ways", "Sets both opinions at once.", QuickButtons((w, t, o, v) =>
            {
                BondEdits.SetOpinion(w, t, o, v);
                BondEdits.SetOpinion(w, o, t, v);
            }));

        page.OnRefresh(() => name.Text = Other is { } o ? o.FullName : "no one chosen");
    }

    private static string Status()
    {
        if (Game.World is not { } world || Who is not { } t)
            return "";
        if (Other is not { } o)
            return "Choose someone to see and change their bond.";
        string theirs = Target.IsPlayer ? "you" : t.FullName;
        return $"Bond: {BondWords(world, t, o)}. {Target.Whose} opinion of them {t.OpinionOf(o.Id):+0;-0;0}; theirs of {theirs} {o.OpinionOf(t.Id):+0;-0;0}.";
    }

    /// <summary>A number field with Set, then Devoted / Neutral / Hostile.</summary>
    private Control OpinionControl(Func<double> get, Action<World, Character, Character, int> set)
    {
        var field = new LineEdit { CustomMinimumSize = new Vector2(90, 0), SelectAllOnFocus = true, Alignment = HorizontalAlignment.Right };
        var setButton = new Button { Text = "Set", FocusMode = Control.FocusModeEnum.None };
        void Commit()
        {
            if (!double.TryParse(field.Text.Trim().Replace("+", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                Ui.Toast($"\"{field.Text}\" is not a number.", ToastKind.Error);
                return;
            }
            int value = (int)Math.Clamp(Math.Round(v), BondEdits.Min, BondEdits.Max);
            if (Edit((w, t, o) => set(w, t, o, value)))
                Ui.Toast($"Opinion set to {value:+0;-0;0}.", ToastKind.Success);
            field.ReleaseFocus();
        }
        setButton.Pressed += Commit;
        field.TextSubmitted += _ => Commit();
        needOther.Add(setButton);
        needOtherFields.Add(field);

        HBoxContainer box = HBox(6, field, setButton);
        box.AddChild(QuickButtons(set));
        opinionFields.Add((field, get));
        return box;
    }

    private readonly List<(LineEdit Field, Func<double> Get)> opinionFields = new();

    private HBoxContainer QuickButtons(Action<World, Character, Character, int> set)
    {
        HBoxContainer box = HBox(6);
        foreach ((string label, int value) in new[] { ("Devoted", BondEdits.Devoted), ("Neutral", BondEdits.Neutral), ("Hostile", BondEdits.Hostile) })
        {
            Button b = MakeButton(label);
            b.Pressed += () =>
            {
                if (Edit((w, t, o) => set(w, t, o, value)))
                    Ui.Toast($"{label}: opinion {value:+0;-0;0}.", ToastKind.Success);
            };
            needOther.Add(b);
            box.AddChild(b);
        }
        return box;
    }

    // --- Bonds --------------------------------------------------------------------------------------

    private delegate Outcome BondEdit(World world, Character who, Character other);

    private void BuildBonds(PageBuilder page)
    {
        SectionBuilder s = page.Section("Bonds", "Made and broken through the game's own rites where it has them, on both sides at once. Hard rules stay; persuasion is skipped.");

        Bond(s, "Friends", "Both opinions rise to at least 50. Ending it clears the mark and lowers both to 40 at most, or it would return.",
            BondEdits.Friends, "Befriend", "End friendship", BondEdits.MakeFriends, BondEdits.BreakFriends);
        Bond(s, "Dao companions", "The game's own wedding, in the chronicle. Both 18 or older, not kin or sworn, one of them unwed; regard, realm and terms are not asked. A second companion hurts the first, as in the game. Parting is the game's own: both lose regard.",
            BondEdits.Wed, "Wed", "Part", BondEdits.Wed, BondEdits.Part);
        Bond(s, "Lovers", "Lovers without wedding. Not between kin. Dao companions and consorts are lovers too: part or dismiss them instead.",
            BondEdits.Lovers, "Make lovers", "End it", BondEdits.MakeLovers, BondEdits.BreakLovers);
        Bond(s, "Their master", "They become master of the one you edit, by the game's rite: both gain regard. No one serves more than 3 masters, and a new one slights the others. Realm and regard are not asked.",
            (t, o) => BondEdits.MasterOf(o, t), "Kneel to them", "Leave them",
            (w, t, o) => BondEdits.TakeDisciple(w, o, t), (w, t, o) => BondEdits.EndDiscipleship(w, o, t));
        Bond(s, "Their disciple", "They become disciple of the one you edit, by the same rite and rules. The usual count of disciples is not enforced.",
            (t, o) => BondEdits.MasterOf(t, o), "Take as disciple", "Cast out",
            (w, t, o) => BondEdits.TakeDisciple(w, t, o), (w, t, o) => BondEdits.EndDiscipleship(w, t, o));
        Bond(s, "Sworn siblings", "The oath before heaven and earth: friends, +10 both ways, in the chronicle. Not with family or lovers. Sworn siblings count as kin and cannot wed.",
            BondEdits.Sworn, "Swear", "Break the oath", BondEdits.Swear, BondEdits.Unswear);
        Bond(s, "Rivals", "The game's own rivalry: -15 opinion both ways.",
            BondEdits.Rivals, "Make rivals", "End rivalry", BondEdits.MakeRivals, BondEdits.BreakRivals);
        Bond(s, "Enemy", "The one you edit counts them an enemy, with a grudge on record and opinion -60 at most. Enmity runs one way.",
            (t, o) => BondEdits.Has(t, o, RelationFlags.Enemy), "Count an enemy", "Let it go",
            (w, t, o) => BondEdits.MakeEnemy(w, t, o), (w, t, o) => BondEdits.LetGo(w, t, o));
        Bond(s, "Their enmity", "They count the one you edit an enemy.",
            (t, o) => BondEdits.Has(o, t, RelationFlags.Enemy), "Count an enemy", "Let it go",
            (w, t, o) => BondEdits.MakeEnemy(w, o, t), (w, t, o) => BondEdits.LetGo(w, o, t));
        Bond(s, "Consort", "Only rulers keep consorts, taken through the game's Court. Dismissing is the game's own: the consort loses 25 opinion.",
            BondEdits.Consorts, "Dismiss", "Dismiss", null, BondEdits.DismissConsort);
        Bond(s, "Every bond", "Breaks all of the above between them. Blood family stays family.",
            BondEdits.AnyBreakable, "Break all", "Break all", null, BondEdits.BreakAll);
    }

    /// <summary>A bond row: one button that makes the bond, or breaks it once it holds.</summary>
    private void Bond(SectionBuilder s, string title, string desc, Func<Character, Character, bool> holds,
        string make, string brk, BondEdit? doMake, BondEdit doBreak)
    {
        Button button = MakeButton(make);
        button.CustomMinimumSize = new Vector2(160, 0);
        button.Pressed += () =>
        {
            if (Who is not { } t || Other is not { } o)
            {
                Edit((_, _, _) => { });
                return;
            }
            bool on = holds(t, o);
            BondEdit? edit = on ? doBreak : doMake;
            if (edit != null)
                Run(edit);
        };
        s.Row(title, desc, button);
        bondButtons.Add((button, holds, make, brk, doMake != null));
    }

    private readonly List<(Button Button, Func<Character, Character, bool> Holds, string Make, string Break, bool CanMake)> bondButtons = new();

    // --- Everyone they know -------------------------------------------------------------------------

    private sealed class KnownRow
    {
        public required BoxContainer Root;
        public required Label Name, Bond, Detail;
        public required Button BreakAll;
        public Character? C;
    }

    private void BuildKnown(PageBuilder page)
    {
        SectionBuilder s = page.Section(() => $"Everyone {Target.Who} {(Target.IsPlayer ? "know" : "knows")}",
            "Those with a bond or a strong opinion either way, as in the game's Relations tab. Devoted and Hostile set both sides.");

        knownList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        knownList.AddThemeConstantOverride("separation", 10);
        knownFooter = new Label { ThemeTypeVariation = Styles.Dim };
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 10);
        column.AddChild(knownList);
        column.AddChild(knownFooter);

        s.Row("", "", column);
        // The list takes the whole width: hide the row's empty title column.
        if (column.GetParent() is HBoxContainer row && row.GetChildCount() > 0 && row.GetChild(0) is Control titleColumn)
            titleColumn.Visible = false;
    }

    private void RefreshKnown()
    {
        if (knownList == null || knownFooter == null || !knownList.IsVisibleInTree())
            return;
        ulong now = Time.GetTicksMsec();
        if (!listDirty && now < nextListMs)
            return;
        listDirty = false;
        nextListMs = now + ListRefreshMs;

        if (Game.World is not { } world || Who is not { } t)
        {
            HideRows(0);
            knownFooter.Text = "Continue or load a journey first.";
            return;
        }

        List<Character> people;
        try
        {
            people = Interactions.Known(world, t).Where(c => c.Alive).ToList();
        }
        catch (Exception e)
        {
            HeavenDefierMod.Instance.Log.Warn($"Bonds: could not list who {t.FullName} knows: {e.Message}");
            people = new();
        }

        int shown = Math.Min(people.Count, MaxRows);
        for (int i = 0; i < shown; i++)
            ShowKnown(world, t, KnownAt(i), people[i]);
        HideRows(shown);
        knownFooter.Text = people.Count == 0
            ? $"{(Target.IsPlayer ? "You know" : t.FullName + " knows")} no one yet."
            : people.Count > shown
                ? $"{people.Count - shown} more. Choose them above to change their bond."
                : $"{people.Count} in all.";
    }

    private void HideRows(int from)
    {
        for (int i = from; i < known.Count; i++)
        {
            known[i].Root.Visible = false;
            known[i].C = null;
        }
    }

    private static void ShowKnown(World world, Character t, KnownRow row, Character c)
    {
        row.C = c;
        row.Root.Visible = true;
        row.Name.Text = c.IsBeast || string.IsNullOrEmpty(c.SexSymbol) ? c.FullName : $"{c.FullName} {c.SexSymbol}";
        row.Bond.Text = BondWords(world, t, c);
        string mine = Target.IsPlayer ? "Your opinion" : "Opinion of them";
        string theirs = Target.IsPlayer ? "theirs of you" : $"theirs of {t.FullName}";
        row.Detail.Text = $"{c.RealmTitle}. {mine} {t.OpinionOf(c.Id):+0;-0;0}, {theirs} {c.OpinionOf(t.Id):+0;-0;0}.";
        row.BreakAll.Disabled = !BondEdits.AnyBreakable(t, c);
    }

    private KnownRow KnownAt(int i)
    {
        while (known.Count <= i)
            known.Add(MakeKnownRow());
        return known[i];
    }

    private KnownRow MakeKnownRow()
    {
        var name = new Label();
        var bond = new Label { ThemeTypeVariation = Styles.Value };
        bond.AddThemeFontSizeOverride("font_size", 15);
        Container top;
        if (MeridianInfo.IsMobile)
        {
            // The bond words ("Dao companion, sworn sibling") go under the name when both do not fit.
            top = new HFlowContainer();
            top.AddThemeConstantOverride("h_separation", 10);
            top.AddChild(name);
            top.AddChild(bond);
        }
        else
        {
            top = HBox(10, name, bond);
        }
        var detail = new Label
        {
            ThemeTypeVariation = Styles.Dim,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(120, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(top);
        text.AddChild(detail);

        Button select = SmallButton("Select");
        Button devoted = SmallButton("Devoted");
        Button hostile = SmallButton("Hostile");
        Button breakAll = SmallButton("Break bonds");
        BoxContainer root;
        if (MeridianInfo.IsMobile)
        {
            // A phone's page is narrow: four buttons beside the name would hold the whole page wider
            // than the screen. The buttons go under the text and wrap.
            var buttons = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            buttons.AddThemeConstantOverride("h_separation", 6);
            buttons.AddThemeConstantOverride("v_separation", 4);
            foreach (Button b in new[] { select, devoted, hostile, breakAll })
                buttons.AddChild(b);
            root = new VBoxContainer();
            root.AddThemeConstantOverride("separation", 4);
            root.AddChild(text);
            root.AddChild(buttons);
        }
        else
        {
            HBoxContainer buttons = HBox(6, select, devoted, hostile, breakAll);
            buttons.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            root = HBox(16, text, buttons);
        }
        root.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        knownList!.AddChild(root);

        var row = new KnownRow { Root = root, Name = name, Bond = bond, Detail = detail, BreakAll = breakAll };
        select.Pressed += () =>
        {
            if (row.C is not { } c)
                return;
            otherId = c.Id;
            Ui.Toast($"Bonds with {c.FullName}: see above.", ToastKind.Success);
        };
        devoted.Pressed += () => OnRow(row, (w, t, c) => Both(w, t, c, BondEdits.Devoted, "Devoted"));
        hostile.Pressed += () => OnRow(row, (w, t, c) => Both(w, t, c, BondEdits.Hostile, "Hostile"));
        breakAll.Pressed += () => OnRow(row, BondEdits.BreakAll);
        return row;
    }

    private static Outcome Both(World w, Character t, Character c, int value, string label)
    {
        BondEdits.SetOpinion(w, t, c, value);
        BondEdits.SetOpinion(w, c, t, value);
        return Outcome.Done($"{label}: {t.FullName} and {c.FullName}, both at {value:+0;-0;0}.");
    }

    private static void OnRow(KnownRow row, BondEdit edit)
    {
        if (row.C is not { Alive: true } c)
            return;
        RunWith(c, edit);
    }

    // --- Everyone at once ---------------------------------------------------------------------------

    private static void BuildEveryone(PageBuilder page)
    {
        page.Section("Everyone at once")
            .Button("Everyone admires them", "All living who know the one you edit think at least 80 of them. Those who count them an enemy are left out.", "Admire",
                () => Target.WithTarget(t =>
                {
                    int n = BondEdits.Admire(Game.World!, t);
                    listDirty = true;
                    Ui.Toast(n == 0 ? "No one who knows them thinks less than 80 of them." : $"{n} now admire {Target.Who}.", ToastKind.Success);
                }))
            .Button("Forget enemies", "Every enmity both ways is let go, and hatred eases to 0. Past grudges stay in the record.", "Forget",
                () => Target.WithTarget(t =>
                {
                    int n = BondEdits.ForgetEnemies(Game.World!, t);
                    listDirty = true;
                    Ui.Toast(n == 0 ? "There was no enmity to forget." : $"{n} enmities let go.", ToastKind.Success);
                }));
    }

    // --- Shared -------------------------------------------------------------------------------------

    /// <summary>The game's own words for the bond, as its Relations tab shows them ("Father, Friend", else Admirer or Acquaintance).</summary>
    internal static string BondWords(World world, Character who, Character c)
    {
        string words = "";
        try
        {
            words = Interactions.Describe(world, who, c);
        }
        catch (Exception)
        {
            // Wording only.
        }
        if (words.Length > 0)
            return Readable(words);
        if (!who.Relations.ContainsKey(c.Id) && !c.Relations.ContainsKey(who.Id))
            return "Strangers";
        return c.OpinionOf(who.Id) >= 40 && !who.Relations.ContainsKey(c.Id) ? "Admirer" : "Acquaintance";
    }

    /// <summary>The game describes some bonds by their code names ("SwornSibling", "ConsortOf"): space them into words.</summary>
    private static string Readable(string words) => string.Join(", ", words.Split(", ").Select(w => w switch
    {
        "ConsortOf" => "Consort of",
        "SwornSibling" => "Sworn sibling",
        _ => System.Text.RegularExpressions.Regex.Replace(w, "(?<=[a-z])(?=[A-Z])", " ").Replace(" Of", " of"),
    }));

    private void RefreshEnabled()
    {
        bool on = Game.World != null && Who != null && Other != null;
        foreach (BaseButton b in needOther)
            b.Disabled = !on;
        foreach (LineEdit f in needOtherFields)
            f.Editable = on;
        foreach ((LineEdit field, Func<double> get) in opinionFields)
            if (!field.HasFocus())
                field.Text = on ? get().ToString("+0;-0;0", CultureInfo.InvariantCulture) : "";

        Character? t = Who, o = Other;
        foreach ((Button button, Func<Character, Character, bool> holds, string make, string brk, bool canMake) in bondButtons)
        {
            bool holding = on && holds(t!, o!);
            button.Text = holding ? brk : make;
            button.Disabled = !on || (!holding && !canMake);
        }
    }

    /// <summary>Runs an opinion edit on the one edited and the chosen person; false if it could not run.</summary>
    private static bool Edit(Action<World, Character, Character> edit)
    {
        if (Game.World is not { } world || Who is not { } t)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return false;
        }
        if (Other is not { } o)
        {
            Ui.Toast("Choose someone first.", ToastKind.Warning);
            return false;
        }
        try
        {
            edit(world, t, o);
            listDirty = true;
            Game.RefreshScreen();
            return true;
        }
        catch (Exception e)
        {
            HeavenDefierMod.Instance.Log.Error("Bonds: edit failed", e);
            Ui.Toast($"That failed: {e.Message}", ToastKind.Error);
            return false;
        }
    }

    private static void Run(BondEdit edit)
    {
        if (Other is { } o)
            RunWith(o, edit);
        else
            Edit((_, _, _) => { });
    }

    /// <summary>Runs a bond edit between the one edited and <paramref name="other"/>, and says what came of it.</summary>
    private static void RunWith(Character other, BondEdit edit)
    {
        if (Game.World is not { } world || Who is not { } t)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return;
        }
        try
        {
            Outcome r = edit(world, t, other);
            listDirty = true;
            if (r.Ok)
                Game.RefreshScreen();
            Ui.Toast(r.Text, r.Ok ? ToastKind.Success : ToastKind.Warning);
        }
        catch (Exception e)
        {
            HeavenDefierMod.Instance.Log.Error("Bonds: edit failed", e);
            Ui.Toast($"That failed: {e.Message}", ToastKind.Error);
        }
    }

    private static HBoxContainer HBox(int separation, params Control[] children)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (Control child in children)
            box.AddChild(child);
        return box;
    }

    private static Button MakeButton(string text) => new() { Text = text, FocusMode = Control.FocusModeEnum.None };

    /// <summary>The game's small list buttons, as in the pickers.</summary>
    private static Button SmallButton(string text)
    {
        Button b = MakeButton(text);
        b.AddThemeFontSizeOverride("font_size", 14);
        return b;
    }
}
