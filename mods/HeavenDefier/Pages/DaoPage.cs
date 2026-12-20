using Cultivation.Sim.Characters;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class DaoPage : IPage
{
    public int Order => 30;
    public string Id => "meridian.heavendefier.dao";
    public string Title => "Dao";
    public string Subtitle => "Comprehension of the twenty-six Daos.";

    private static readonly string[] DaoNames = DaoFeature.All.Select(d => $"Dao of {d}").ToArray();

    private static readonly double[] Speeds = { 1, 2, 3, 5, 10, 25, 50, 100 };

    private static Settings S => HeavenDefierMod.Settings;

    /// <summary>The player, or the NPC chosen in the bar above.</summary>
    private static Character? Who => Target.Current;

    public void Build(PageBuilder page)
    {
        // Switches: they work on the player alone, whoever is being edited.
        page.Section("Comprehension", "Settings: they hold for every journey until you change them, and work on you alone.")
            .Choice("Insight speed", "Multiplies every gain in Dao insight: contemplation, practice, making arts, all of it.",
                Speeds.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(Speeds, S.DaoSpeed)),
                i => { S.DaoSpeed = Speeds[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(DaoFeature.SpeedFeature))
            .Toggle("Instant insight", "The first insight into any Dao masters it: one contemplation and it stands at 100.",
                () => S.InstantDao,
                on => HeavenDefierMod.Set(() => S.InstantDao = on, $"Instant insight {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(DaoFeature.InstantFeature))
            .Toggle("Unbound devotion", "A vow to one dao lays every other down to 20 insight and holds it there. On: the others keep what they hold and grow to 100 as before, and the vow keeps its gifts.",
                () => S.UnboundDevotion,
                on => HeavenDefierMod.Set(() => S.UnboundDevotion = on, $"Unbound devotion {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(DaoFeature.DevotionFeature));

        page.Section(() => Target.IsPlayer ? "Master" : $"Master, for {Target.Who}").RequiresJourney()
            .Button("All twenty-six", "Every Dao to 100, now.", "Master all", () => Target.WithTarget(c =>
            {
                int n = DaoFeature.MasterAll(c);
                string who = Target.IsPlayer ? "" : $"{c.FullName}: ";
                Ui.Toast(n == 0 ? $"{who}Every Dao already stands at 100." : $"{who}Mastered {n} Dao(s).", ToastKind.Success);
            }))
            .ChoiceAction("One", "The Dao you choose to 100, now.", DaoNames, "Master", i => Target.WithTarget(c =>
            {
                DaoPath path = DaoFeature.All[i];
                DaoFeature.Master(c, path);
                Ui.Toast(Target.IsPlayer ? $"Mastered the Dao of {path}." : $"{c.FullName} has mastered the Dao of {path}.", ToastKind.Success);
            }));

        page.Section("Devotion", "A vow to one dao, sworn on the game's Dao section from 50 insight. The game says it can never be unsworn.").RequiresJourney()
            .Text(() => Who is { } c
                ? c.DevotedDao is { } d ? $"{Target.Describe(c)} is sworn to the Dao of {d}." : $"{Target.Describe(c)} is sworn to no dao."
                : "")
            .Button("Unswear the vow", "The vow and its gifts are gone; every dao grows to 100 again.", "Unswear", () => Target.WithTarget(c =>
            {
                DaoPath? was = DaoFeature.BreakVow(c);
                Ui.Toast(was is { } d ? $"{c.FullName} is no longer sworn to the Dao of {d}." : $"{c.FullName} is sworn to no dao.", was != null ? ToastKind.Success : ToastKind.Info);
            }));

        page.Section(() => $"Where {Target.They} stand")
            .Meters(() => Who is { } c
                ? DaoFeature.All.Select(d => new Meter(d.ToString(), c.DaoLevel(d), DaoFeature.Max, c.DaoLevel(d).ToString("0.#"))).ToList()
                : Array.Empty<Meter>(), emptyText: "Continue or load a journey to see the Daos.");
    }
}
