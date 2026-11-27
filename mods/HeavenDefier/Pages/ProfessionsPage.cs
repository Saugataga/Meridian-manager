using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class ProfessionsPage : IPage
{
    public int Order => 50;
    public string Id => "meridian.heavendefier.professions";
    public string Title => "Professions";
    public string Subtitle => "Crafts and the eleven professions.";

    private static Settings S => HeavenDefierMod.Settings;
    private static Character? Player => Game.Player;

    public void Build(PageBuilder page)
    {
        string[] names = CraftingFeature.All.Select(p => p.ToString()).ToArray();

        page.Section("Crafting")
            .Toggle("Every craft a masterpiece", "No skill, scripture or abode needed. As in the game, a masterpiece comes out as a single piece.",
                () => S.AlwaysMasterpiece,
                on => HeavenDefierMod.Set(() => S.AlwaysMasterpiece = on, $"Every craft a masterpiece {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CraftingFeature.MasterpieceFeature));

        page.Section("Mastery", "Skill runs to 100. From 95, the game calls you Saint.").RequiresJourney()
            .Button("All eleven", "Saint (100) in every profession, now.", "Make Saint", () => HeavenDefierMod.WithPlayer(p =>
            {
                int n = CraftingFeature.MakeAllSaint(p);
                Ui.Toast(n == 0 ? "Already a Saint in every profession." : $"Saint in {n} more profession(s).", ToastKind.Success);
            }))
            .ChoiceAction("One", "Saint (100) in the profession you choose.", names, "Make Saint", i => HeavenDefierMod.WithPlayer(p =>
            {
                Profession prof = CraftingFeature.All[i];
                CraftingFeature.MakeSaint(p, prof);
                Ui.Toast($"A Saint of {prof}.", ToastKind.Success);
            }))
            .Toggle("Stay Saint", "Holds every profession at 100, whatever the game does to your skills.",
                () => S.KeepSaint,
                on => HeavenDefierMod.Set(() => S.KeepSaint = on, $"Stay Saint {(on ? "on" : "off")}"));

        page.Section("Where you stand")
            .Meters(() => Player is { } p
                ? CraftingFeature.All.Select(prof =>
                {
                    double level = p.SkillLevel(prof);
                    return new Meter(prof.ToString(), level, CraftingFeature.Saint, $"{level:0}  {CraftingFeature.RankName(level)}");
                }).ToList()
                : Array.Empty<Meter>(), emptyText: "Continue or load a journey to see your professions.");
    }
}
