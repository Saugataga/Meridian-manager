using Cultivation.Sim.Characters;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class CultivationPage : IPage
{
    public int Order => 20;
    public string Id => "meridian.heavendefier.cultivation";
    public string Title => "Cultivation";
    public string Subtitle => "Qi, stages, realms and breakthroughs.";

    private static readonly double[] Speeds = { 1, 2, 3, 5, 10, 25, 50, 100 };
    private static readonly double[] RateSteps = { 1, 10, 50, 100, 500, 1000 };

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("Cultivating", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Choice("Cultivation speed", "Multiplies the qi you gather each month, and everything the game measures by it: pills, spirit stones, dual cultivation, path resources.",
                Speeds.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(Speeds, S.CultivationSpeed)),
                i => { S.CultivationSpeed = Speeds[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(CultivationFeature.SpeedFeature))
            .Toggle("Sure breakthroughs", "Every breakthrough succeeds and every tribulation is survived, the quick way or after the minigames. The breakthrough minigame itself must still be passed.",
                () => S.SureBreakthroughs,
                on => HeavenDefierMod.Set(() => S.SureBreakthroughs = on, $"Sure breakthroughs {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CultivationFeature.SureFeature))
            .Toggle("Heavenly realms", "Every realm you form is of Heavenly quality, at 100%, even without the hidden stage or perfected concepts the game asks for. Quality raises cultivation speed, combat power and lifespan.",
                () => S.HeavenlyQuality,
                on => HeavenDefierMod.Set(() => S.HeavenlyQuality = on, $"Heavenly realms {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CultivationFeature.QualityFeature));

        page.Section("Enlightenment", "Heaven and earth fall into place. Pour it into seclusion, a dao, a craft or your arts with the game's own Enlightenment button.")
            .Button("Become enlightened", "Yours now, just as when it comes on its own: the chronicle marks it and the game's Enlightenment button lights up. Only one can be held at a time.", "Receive",
                () => HeavenDefierMod.WithPlayer(p =>
                {
                    if (Enlightenment.Holds(p))
                    {
                        Meridian.UI.Ui.Toast("You already hold an enlightenment. Spend it with the game's Enlightenment button first.", ToastKind.Warning);
                        return;
                    }
                    EnlightenmentFeature.Grant(Game.World!, p);
                    Meridian.UI.Ui.Toast("Enlightenment! Choose how to use it with the game's Enlightenment button.", ToastKind.Success);
                }))
            .Text(() => Game.Player is not { } p ? ""
                : Enlightenment.Holds(p)
                    ? $"You hold one, since {p.EnlightenedSince}." + (S.EnlightenmentLasts ? " It will not fade." : $" Unspent, it fades in {Enlightenment.FadesOn(p)}.")
                    : "You hold none.")
            .Toggle("Never fades", "An enlightenment you hold waits for you as long as it takes, instead of fading after ten years.",
                () => S.EnlightenmentLasts,
                on => HeavenDefierMod.Set(() => S.EnlightenmentLasts = on, $"Never fades {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(EnlightenmentFeature.LastsFeature))
            .Choice("Comes more often", "Multiplies the chance of one arriving on its own each month (about once in 500 years at luck and comprehension 50).",
                RateSteps.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(RateSteps, S.EnlightenmentRate)),
                i => { S.EnlightenmentRate = RateSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(EnlightenmentFeature.RateFeature));

        page.Section("Advance", "The game's own steps, so realm, lifespan and the rest follow as they would.").RequiresJourney()
            .Text(() => Target.Current is { } c ? $"For {Target.Describe(c)}, on the {Paths.Get(c.ActivePath).Name} path." : "")
            .Button("Next stage", "Fills this stage's qi and climbs to the next. At the last stage, fills it to the bottleneck.", "Climb",
                () => OnTarget((w, c) =>
                {
                    if (!CultivationFeature.NextStage(w, c))
                        Ui.Toast("Already at the bottleneck. Break through to go on.", ToastKind.Info);
                    else
                        Ui.Toast($"{c.FullName} stands at {c.ActiveState.TitleOn(c.ActivePath)}.", ToastKind.Success);
                }))
            .Button("Fill to the bottleneck", "Every stage left in this realm, filled.", "Fill",
                () => OnTarget((w, c) =>
                {
                    int n = CultivationFeature.FillToPeak(w, c);
                    Ui.Toast(n == 0 ? "Already at the bottleneck." : $"{c.FullName} stands at the bottleneck of {c.ActiveState.TitleOn(c.ActivePath)}.", ToastKind.Success);
                }))
            .Button("Break through", "Fills to the bottleneck and breaks into the next realm: no roll, no tribulation. What the game demands first still holds: ascending before immortality, raw flesh to temper, a method's limit.", "Break through",
                () => OnTarget((w, c) =>
                {
                    (bool done, string message) = CultivationFeature.BreakThrough(w, c);
                    Ui.Toast(done ? $"{c.FullName} has entered {c.ActiveState.TitleOn(c.ActivePath)}." : message, done ? ToastKind.Success : ToastKind.Warning);
                }))
            .Unavailable(Hooks.Why(CultivationFeature.AdvanceFeature));

        page.Section("Core and image", "The golden core formed at Golden Core, and the Dharma Image that rises behind a cultivator from Deity Transformation. Set as the game would have formed them.").RequiresJourney()
            .Text(() => Target.Current is { } c ? CoreLine(c) : "")
            .ChoiceAction("Golden core", "Its kind, with the gifts the game gives it (shown on the Character tab). Needs a Qi cultivator at Golden Core or above. The quality the core was formed at is kept.",
                CoreKinds.All.Select(k => k.Name).ToArray(), "Form it", i => Fields.OnTarget((w, c) =>
                {
                    string? why = CoreFeature.SetCore(w, c, CoreKinds.All[i].Kind);
                    Ui.Toast(why ?? $"{c.FullName} holds a {CoreKinds.NameOf(c)}.", why == null ? ToastKind.Success : ToastKind.Warning);
                }))
            .ChoiceAction("Dharma Image", "Its stage, from the first to the peak. Needs Deity Transformation or above.",
                Enumerable.Range(0, 5).Select(DharmaImages.StageName).ToArray(), "Set", i => Fields.OnTarget((w, c) =>
                {
                    string? why = CoreFeature.SetDharma(c, i);
                    Ui.Toast(why ?? $"{c.FullName}'s Dharma Image stands at {DharmaImages.StageName(i)}.", why == null ? ToastKind.Success : ToastKind.Warning);
                }));

        page.Section("Where they stand")
            .Text(() => Target.Current is { } c ? Standing(c) : "Continue or load a journey to see cultivation.")
            .Meters(() => Target.Current is { } c
                ? c.AllPaths.Select(p => new Meter(
                    $"{Paths.Get(p.Path).Name}{(p.Path == c.ActivePath ? " (active)" : "")}",
                    p.State.Qi, Math.Max(1, p.State.QiRequired),
                    $"{p.State.TitleOn(p.Path)}  {p.State.Qi:N0} / {p.State.QiRequired:N0}")).ToList()
                : Array.Empty<Meter>(), columns: 2, emptyText: "");
    }

    private static string CoreLine(Character c)
    {
        string core = c.CoreQuality > 0 ? $"Core: {CoreKinds.NameOf(c)}, quality {c.CoreQuality:P0}." : "No golden core formed.";
        string image = DharmaImages.Has(c) ? $" Dharma Image: {DharmaImages.StageName(DharmaImages.Stage(c))}." : "";
        return core + image;
    }

    private static string Standing(Character c)
    {
        CultivationState s = c.ActiveState;
        string text = $"{c.FullName}: {c.RealmTitle}.";
        if (Game.World is { } w && c.Alive && c.CanCultivate)
        {
            text += $" Gathers {CultivationSystem.MonthlyCultivation(w, c):N1} qi a month.";
            if (s.AtBottleneck)
                text += $" At the bottleneck: breakthrough odds {CultivationSystem.BreakthroughChance(w, c):P0}.";
        }
        string quality = BreakthroughQuality.Describe(c.ActivePath, s);
        if (quality.Length > 0)
            text += $" Realms formed: {quality}.";
        return text;
    }

    /// <summary>Runs a one-shot action on the character the pages edit, then redraws the game.</summary>
    private static void OnTarget(Action<World, Character> action)
    {
        if (Target.Current is { } c && Game.World is { } w)
        {
            if (CultivationFeature.CannotCultivate(c) is { } why)
            {
                Ui.Toast(why, ToastKind.Warning);
                return;
            }
            action(w, c);
            Game.RefreshScreen();
        }
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }
}
