using Cultivation.Sim.Arts;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Items;
using Cultivation.Sim.Worlds;
using Godot;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class ArtsPage : IPage
{
    public int Order => 40;
    public string Id => "meridian.heavendefier.arts";
    public string Title => "Arts";
    public string Subtitle => "Methods, arts, mastery, and the moves you temper.";

    private static readonly double[] Speeds = { 1, 2, 3, 5, 10, 25, 50, 100 };

    private static Settings S => HeavenDefierMod.Settings;

    /// <summary>The art the last section acts on, chosen from the list of known arts.</summary>
    private static int? chosenId;

    /// <summary>Forgetting asks for a second press on the same art.</summary>
    private static int? forgetAsked;

    private static bool subscribed;

    public void Build(PageBuilder page)
    {
        if (!subscribed)
        {
            subscribed = true;
            Target.Changed += () => { chosenId = null; forgetAsked = null; };
        }

        BuildPractice(page);
        BuildCreating(page);
        BuildTempering(page);
        BuildPrices(page);
        BuildLearn(page);
        BuildKnown(page);
        BuildChosen(page);
    }

    // --- Settings -----------------------------------------------------------------------------------

    private static void BuildPractice(PageBuilder page)
    {
        page.Section("Practice and study", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Choice("Mastery speed", "Multiplies the mastery you gain from a month of practice and from using an art in battle. Mastery still stops at 100%.",
                Speeds.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(Speeds, S.MasteryRate)),
                i => { S.MasteryRate = Speeds[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(ArtsFeature.MasteryFeature))
            .Toggle("Learned at a glance", "Learning an art from a manual, a sect's pavilion, a guest elder or an ally takes no time, and neither does attuning one. Copying an art you saw still takes a month.",
                () => S.InstantStudy,
                on => HeavenDefierMod.Set(() => S.InstantStudy = on, $"Learned at a glance {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.InstantStudyFeature))
            .Toggle("No meaning escapes you", "The comprehension an art asks never stands in your way. An art your body cannot hold, such as a beast's own or one of a sealed path, still escapes you.",
                () => S.ComprehendAny,
                on => HeavenDefierMod.Set(() => S.ComprehendAny = on, $"No meaning escapes you {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.ComprehendFeature))
            .Toggle("Steady meridians", "Practising an art whose qi clashes with yours never ends in a qi deviation. The clash still slows your practice.",
                () => S.SafePractice,
                on => HeavenDefierMod.Set(() => S.SafePractice = on, $"Steady meridians {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.SafePracticeFeature))
            .Toggle("Unstrained copying", "Working out an art you saw in battle never tears your sea of consciousness: the copy always starts at 15% mastery.",
                () => S.UnstrainedCopy,
                on => HeavenDefierMod.Set(() => S.UnstrainedCopy = on, $"Unstrained copying {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.CopyFeature));
    }

    private static void BuildCreating(PageBuilder page)
    {
        page.Section("Creating arts", "Arts and methods you create in seclusion, and the traits you forge into a method.")
            .Toggle("Sure creation", "An art you create in seclusion always comes together. A single tempered move still fails 2 times in 100: the game caps it there.",
                () => S.SureCreation,
                on => HeavenDefierMod.Set(() => S.SureCreation = on, $"Sure creation {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.SureCreationFeature))
            .Toggle("Beyond your realm", "Create arts and temper moves of any grade your grade list offers, whatever your realm, as an enlightenment allows for one grade. The insight each grade asks still holds, and a grade above your realm still spends an enlightenment poured into a move.",
                () => S.NoArtGradeCap,
                on => HeavenDefierMod.Set(() => S.NoArtGradeCap = on, $"Beyond your realm {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.GradeCapFeature))
            .Toggle("Endless forging", $"Forging a method's traits, after creating or refining it: {ArtsFeature.PlentyRerolls} rerolls, and a lock for every slot but one.",
                () => S.ForgingPlenty,
                on => HeavenDefierMod.Set(() => S.ForgingPlenty = on, $"Endless forging {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.ForgingFeature))
            .Toggle("Flawless traits", "Every trait in a method you forge comes out at its strongest, and stays so through every reroll. Which traits it holds is still yours to choose.",
                () => S.BestMethodTraits,
                on => HeavenDefierMod.Set(() => S.BestMethodTraits = on, $"Flawless traits {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtsFeature.BestTraitsFeature));
    }

    private static void BuildTempering(PageBuilder page)
    {
        page.Section("Tempering",
                "A tempered move keeps three measures, each out of 100. Attack: power, accuracy, effect. " +
                "Defense: guard, hold, answer. Movement: speed, evasion, trick. Support: reach, span, ease.")
            .Toggle("Perfect measures", "Every move you temper keeps 100 in all three. A plain attack release, with no effect chosen, keeps its effect at 0, as the game rules.",
                () => S.PerfectTempering,
                on => HeavenDefierMod.Set(() => S.PerfectTempering = on, $"Perfect measures {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.PerfectFeature))
            .Toggle("Unscathed release", "Releasing a strained move never cracks your meridians. Backlash that reaches 100 still loses the move.",
                () => S.NoBacklashHarm,
                on => HeavenDefierMod.Set(() => S.NoBacklashHarm = on, $"Unscathed release {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.BacklashFeature));
    }

    private static void BuildPrices(PageBuilder page)
    {
        page.Section("Forbidden and demonic", "The prices these arts ask, waived for you alone.")
            .Toggle("No price to pay", "Your forbidden arts burn no years of life, no blood essence and no cultivation. Their full force remains.",
                () => S.NoForbiddenPrice,
                on => HeavenDefierMod.Set(() => S.NoForbiddenPrice = on, $"No price to pay {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtPriceFeature.ForbiddenFeature))
            .Toggle("Untainted", "Giving form to a demonic art or move costs no karma or infamy, and a demonic method no longer wears your foundation, stirs rumours or adds failed breakthroughs each year. Other demonic deeds are judged as ever.",
                () => S.NoDemonicToll,
                on => HeavenDefierMod.Set(() => S.NoDemonicToll = on, $"Untainted {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ArtPriceFeature.DemonicFeature));
    }

    // --- Learning -----------------------------------------------------------------------------------

    private static void BuildLearn(PageBuilder page)
    {
        var picker = new ArtPicker(t =>
        {
            if (Game.World is not { } w || Target.Current is not { } c)
                return false;
            if (ArtEdits.CannotLearn(c, t) is { } why)
            {
                Ui.Toast(why, ToastKind.Warning);
                return false;
            }
            Ui.Toast(ArtEdits.Learn(w, c, t), ToastKind.Success);
            Game.RefreshScreen();
            return true;
        });
        var open = new Button { Text = "Choose…", FocusMode = Control.FocusModeEnum.None };
        open.Pressed += picker.Open;
        var box = new HBoxContainer();
        box.AddChild(open);
        box.AddChild(picker.Window);

        page.Section("Learn", "Any art in the world that can be handed on, learned as from a manual.").RequiresJourney()
            .Text(() => Target.Current is { } c ? $"For {Target.Describe(c)}." : "")
            .Row("Learn an art", "Search the world's arts by name, kind and grade. Comprehension is not asked; an art the body cannot hold is refused.", box);
    }

    // --- Known arts ---------------------------------------------------------------------------------

    private static void BuildKnown(PageBuilder page)
    {
        page.Section(() => $"{Target.Whose} arts", "Choose one to act on it below.").RequiresJourney()
            .Button("Perfect them all", "Every art known to 100% mastery, as if practised to the end; each newly perfected adds its grade to fame, as the game gives. Lone moves are left as they are: they are mastered in the art they are bound into.", "Perfect all",
                () => Target.WithTarget(c =>
                {
                    if (Game.World is not { } w)
                        return;
                    int n = ArtEdits.MasterAll(w, c);
                    Ui.Toast(n == 0 ? "Every art is already perfected." : $"{n} art{(n == 1 ? "" : "s")} perfected.", ToastKind.Success);
                }))
            .Items(KnownArts, "Choose", key =>
            {
                if (int.TryParse(key, out int id))
                {
                    chosenId = id;
                    forgetAsked = null;
                }
            }, "No arts known.");
    }

    private static IReadOnlyList<ListItem> KnownArts()
    {
        if (Game.World is not { } w || Target.Current is not { } c)
            return Array.Empty<ListItem>();
        var known = new List<(KnownTechnique K, Technique T)>();
        foreach (KnownTechnique k in c.Techniques)
            if (w.Techniques.GetValueOrDefault(k.TechniqueId) is { } t)
                known.Add((k, t));
        return known
            .OrderByDescending(x => c.Practises(x.T.Id))
            .ThenBy(x => x.T.IsLoneMove)
            .ThenBy(x => x.T.Kind)
            .ThenByDescending(x => x.T.Grade)
            .ThenBy(x => x.T.Name, StringComparer.Ordinal)
            .Select(x => new ListItem(x.T.Id.ToString(), x.T.Id == chosenId ? $"{x.T.Name}  (chosen)" : x.T.Name, Line(c, x.T, x.K)))
            .ToList();
    }

    private static string Line(Character c, Technique t, KnownTechnique k)
    {
        string text = $"{Item.GradeName(t.Grade)} {t.KindName}, quality {t.Quality:P0}. ";
        text += t.IsLoneMove ? "A lone move." : $"Mastery {k.Mastery:0}%, {ArtMastery.Stage(k.Mastery)}.";
        if (c.Practises(t.Id))
            text += " The method cultivated.";
        if (!ArtStudy.Fits(c, t))
            text += " Not yet attuned.";
        return text;
    }

    // --- The chosen art -----------------------------------------------------------------------------

    private static Technique? Chosen(out Character? c, out KnownTechnique? known)
    {
        c = Target.Current;
        known = null;
        if (chosenId is not int id || c == null || Game.World is not { } w)
            return null;
        known = c.Knows(id);
        return known != null ? w.Techniques.GetValueOrDefault(id) : null;
    }

    private static void BuildChosen(PageBuilder page)
    {
        page.Section(() => Chosen(out _, out _) is { } t ? t.Name : "The chosen art").RequiresJourney()
            .Text(ChosenText)
            .Button("Perfect mastery", "To 100%, as if practised to the end.", "Perfect",
                () => OnChosen((w, c, t, _) =>
                {
                    if (t.IsLoneMove)
                        Ui.Toast("A lone move is mastered in the art it is bound into.", ToastKind.Info);
                    else if (!ArtEdits.Master(w, c, t.Id))
                        Ui.Toast($"The {t.Name} is already perfected.", ToastKind.Info);
                    else
                        Ui.Toast($"The {t.Name} is perfected.", ToastKind.Success);
                }))
            .Button("Raise a grade", "As refinement does when it breaks through: one grade up, its quality eased back as the game sets it, and a method gains a trait. An art made by another becomes their own version first, keeping the mastery. Neither realm nor insight is asked.", "Raise",
                () => OnChosen((w, c, t, k) => Report(k, ArtEdits.RaiseGrade(w, c, t.Id))))
            .Unavailable(Hooks.Why(ArtEdits.RefineFeature))
            .Button("Refine to full quality", "Refined to the best its grade allows, as many seasons of refinement would. An art made by another becomes their own version first.", "Refine",
                () => OnChosen((w, c, t, k) => Report(k, ArtEdits.FullQuality(w, c, t.Id))))
            .Unavailable(Hooks.Why(ArtEdits.RefineFeature))
            .Button("Forget", "Let it fade, as the game's Forget does: the mastery is gone, and a method being cultivated leaves its path without one. Press twice.", "Forget",
                () => OnChosen((w, c, t, _) =>
                {
                    if (forgetAsked != t.Id)
                    {
                        forgetAsked = t.Id;
                        string lost = ArtCreation.IsLastKeeper(w, c, t.Id) ? " No one else carries it: it will be lost to the world." : "";
                        Ui.Toast($"Press Forget again to let the {t.Name} go.{lost}", ToastKind.Warning);
                        return;
                    }
                    forgetAsked = null;
                    string text = ArtEdits.Forget(w, c, t.Id);
                    bool gone = c.Knows(t.Id) == null;
                    if (gone)
                        chosenId = null;
                    Ui.Toast(text, gone ? ToastKind.Success : ToastKind.Warning);
                }));
    }

    private static string ChosenText()
    {
        if (Chosen(out Character? c, out KnownTechnique? k) is not { } t || c == null || k == null)
            return "Choose an art from the list above.";
        string text = $"{Item.GradeName(t.Grade)} {t.KindName}, quality {t.Quality:P0}: {t.Summary}.";
        if (!t.IsLoneMove)
        {
            text += $" Mastery {k.Mastery:0}%, {ArtMastery.Stage(k.Mastery)}.";
            if (ArtMastery.Next(k.Mastery, t.Kind) is { } next)
                text += $" Next: {next}.";
        }
        if (t.CreatorId == c.Id)
            text += " Of their own making.";
        if (ArtStudy.UnfitLine(c, t) is { } unfit)
            text += " " + unfit;
        return text;
    }

    private static void OnChosen(Action<World, Character, Technique, KnownTechnique> action)
    {
        if (Chosen(out Character? c, out KnownTechnique? k) is { } t && c != null && k != null && Game.World is { } w)
        {
            action(w, c, t, k);
            Game.RefreshScreen();
        }
        else
            Ui.Toast(Game.World == null ? "Load a journey first." : "Choose an art from the list first.", ToastKind.Warning);
    }

    /// <summary>
    /// Refining another's art swaps their own version into the same known entry
    /// (ArtRefinement.Variant), so the choice follows that entry.
    /// </summary>
    private static void Report(KnownTechnique known, (bool Done, string Message) result)
    {
        chosenId = known.TechniqueId;
        Ui.Toast(result.Message, result.Done ? ToastKind.Success : ToastKind.Info);
    }
}
