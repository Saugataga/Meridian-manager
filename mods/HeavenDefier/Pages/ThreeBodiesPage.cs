using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class ThreeBodiesPage : IPage
{
    public int Order => 21;
    public string Id => "meridian.heavendefier.threebodies";
    public string Title => "Three Bodies";
    public string Subtitle => "Qi, Body and Soul, and making the three one.";

    private static readonly CultivationPath[] Three = MortalPaths.Cultivating;
    private static readonly double[] Paces = { 0, 0.5, 1, 2, 5, 10 };

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("Cultivating the three", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Choice("The other two alongside", "In the game only the path you focus on gathers qi as you cultivate. With this, each other path of the three you walk gathers its own monthly qi too, times this, at the same time. Cultivation speed (Cultivation page) counts on top.",
                Paces.Select(p => p == 0 ? "Off  (the game's way)" : $"{p:0.#}× their own pace").ToArray(),
                () => Math.Max(0, Array.IndexOf(Paces, S.AlongsidePace)),
                i => { S.AlongsidePace = Paces[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(ThreeBodiesFeature.AlongsideFeature))
            .Toggle("Sure Three as One", "The breakthrough that makes Qi, Body and Soul one always succeeds, and its three trials are always survived. " +
                    "The minigame itself must still be passed: for that, Breaking through on the Minigames page. Sure breakthroughs on the Cultivation page covers this and every other realm.",
                () => S.SureUniting,
                on => HeavenDefierMod.Set(() => S.SureUniting = on, $"Sure Three as One {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(ThreeBodiesFeature.SureFeature));

        page.Section(() => Target.IsPlayer ? "Your three treasures" : "Their three treasures").RequiresJourney()
            .Text(() => Target.Current is not { } c ? "Continue or load a journey to see the three."
                : c.IsUnited ? $"{Target.Describe(c)}: the three are one, at {c.RealmTitle}. Push the one path on the Cultivation page."
                : $"{Target.Describe(c)}: {Standing(c)}")
            .Meters(() => Target.Current is { } c
                ? Three.Select(p => ThreeBodiesFeature.MeterOf(c, p)).OfType<Meter>().ToList()
                : Array.Empty<Meter>(), columns: 3, emptyText: "");

        page.Section("Each path", "The game's own steps, one path at a time, whatever the focus. No roll, no tribulation.").RequiresJourney()
            .Button("Take up the missing paths", "Every path of the three this body can walk but does not, from its first step, as the Arts tab does. What the game asks still holds (a root for Qi, Spirit 35 for Soul).", "Take up",
                () => OnTarget((w, c) => Report(ThreeBodiesFeature.TakeUpMissing(c))))
            .ChoiceAction("Fill to the bottleneck", "Every stage left in that path's realm, filled.",
                Names(), "Fill", i => OnTarget((w, c) => Report(ThreeBodiesFeature.Fill(w, c, Three[i]))))
            .ChoiceAction("Break through", "Fills that path and breaks it into its next realm. It stops at Golden Immortal: beyond it lies the road. What the game demands first still holds, such as ascending before immortality.",
                Names(), "Break through", i => OnTarget((w, c) => Report(ThreeBodiesFeature.BreakThrough(w, c, Three[i]))))
            .Unavailable(Hooks.Why(CultivationFeature.AdvanceFeature));

        page.Section("Three as one", "Each of the three full at the peak of Golden Immortal, then the breakthrough makes them one path. It cannot be undone: the three are never parted again.").RequiresJourney()
            .Button("Bring all three to the peak", "Each path this body can walk, taken up if need be and raised to the peak of Golden Immortal, full, as the game's own shortcut does. Never lowered. A path with no method is given one. Only above the clouds.", "Raise",
                () => OnTarget((w, c) => Report(ThreeBodiesFeature.ToPeak(w, c))))
            .Button("Unite now", "The game's own uniting: methods fused into one scripture, the chronicle told, Heaven's Jealousy and the reckoning begun. No roll, no trials. " +
                    "Chooses the defying road, and a dao of one's own still needs a forged concept. A world's keeper keeps the realm the world carried them to.", "Unite",
                () => OnTarget((w, c) => Report(ThreeBodiesFeature.UniteNow(w, c))))
            .Unavailable(Hooks.Why(CultivationFeature.AdvanceFeature));
    }

    private static string[] Names() => Three.Select(p => Paths.Get(p).Name).ToArray();

    private static string Standing(Character c)
    {
        if (Cultivation.Sim.Cultivation.Defiance.Ready(c))
            return "the three stand full at the peak of Golden Immortal, ready to be made one.";
        int walked = Three.Count(c.Walks);
        int asked = Cultivation.Sim.Cultivation.Defiance.Asked(c).Count;
        return $"walks {walked} of the {asked} this body can walk. Focus on {Paths.Get(c.ActivePath).Name}.";
    }

    private static void Report((bool Done, string Message) result) =>
        Ui.Toast(result.Message, result.Done ? ToastKind.Success : ToastKind.Warning);

    /// <summary>Runs a one-shot action on the character the pages edit, then redraws the game.</summary>
    private static void OnTarget(Action<World, Character> action)
    {
        if (Target.Current is { } c && Game.World is { } w)
        {
            action(w, c);
            Game.RefreshScreen();
        }
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }
}
