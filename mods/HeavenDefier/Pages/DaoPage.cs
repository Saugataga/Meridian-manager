using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class DaoPage : IPage
{
    public int Order => 30;
    public string Id => "meridian.heavendefier.dao";
    public string Title => "Dao";
    public string Subtitle => "Your comprehension of the twenty-six Daos.";

    private static readonly string[] DaoNames = DaoFeature.All.Select(d => $"Dao of {d}").ToArray();

    private static readonly double[] Speeds = { 1, 2, 3, 5, 10, 25, 50, 100 };

    private static Settings S => HeavenDefierMod.Settings;
    private static Character? Player => Game.Player;

    public void Build(PageBuilder page)
    {
        
        page.Section("Comprehension", "Settings: they hold for every journey until you change them.")
            .Choice("Insight speed", "Multiplies every gain in Dao insight: contemplation, practice, making arts, all of it.",
                Speeds.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(Speeds, S.DaoSpeed)),
                i => { S.DaoSpeed = Speeds[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(DaoFeature.SpeedFeature))
            .Toggle("Instant insight", "The first insight into any Dao masters it: one contemplation and it stands at 100.",
                () => S.InstantDao,
                on => HeavenDefierMod.Set(() => S.InstantDao = on, $"Instant insight {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(DaoFeature.InstantFeature));

        page.Section("Master").RequiresJourney()
            .Button("All twenty-six", "Every Dao to 100, now.", "Master all", () => HeavenDefierMod.WithPlayer(p =>
            {
                int n = DaoFeature.MasterAll(p);
                Ui.Toast(n == 0 ? "Every Dao already stands at 100." : $"Mastered {n} Dao(s).", ToastKind.Success);
            }))
            .ChoiceAction("One", "The Dao you choose to 100, now.", DaoNames, "Master", i => HeavenDefierMod.WithPlayer(p =>
            {
                DaoPath path = DaoFeature.All[i];
                DaoFeature.Master(p, path);
                Ui.Toast($"Mastered the Dao of {path}.", ToastKind.Success);
            }));

        page.Section("Where you stand")
            .Meters(() => Player is { } p
                ? DaoFeature.All.Select(d => new Meter(d.ToString(), p.DaoLevel(d), DaoFeature.Max, p.DaoLevel(d).ToString("0.#"))).ToList()
                : Array.Empty<Meter>(), emptyText: "Continue or load a journey to see your Daos.");
    }
}
