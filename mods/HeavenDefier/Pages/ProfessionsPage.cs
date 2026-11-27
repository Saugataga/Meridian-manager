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

    /// <summary>The player, or the NPC chosen in the bar above.</summary>
    private static Character? Who => Target.Current;

    public void Build(PageBuilder page)
    {
        string[] names = CraftingFeature.All.Select(p => p.ToString()).ToArray();

        page.Section("Crafting", "Works on you alone.")
            .Toggle("Every craft a masterpiece", "No skill, scripture or abode needed. As in the game, a masterpiece comes out as a single piece.",
                () => S.AlwaysMasterpiece,
                on => HeavenDefierMod.Set(() => S.AlwaysMasterpiece = on, $"Every craft a masterpiece {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CraftingFeature.MasterpieceFeature));

        page.Section(() => Target.IsPlayer ? "Mastery" : $"Mastery, for {Target.Who}", "Skill runs to 100. From 95, the game calls one Saint.").RequiresJourney()
            .Button("All eleven", "Saint (100) in every profession, now.", "Make Saint", () => Target.WithTarget(c =>
            {
                int n = CraftingFeature.MakeAllSaint(c);
                string who = Target.IsPlayer ? "" : $"{c.FullName}: ";
                Ui.Toast(n == 0 ? $"{who}already a Saint in every profession." : $"{who}Saint in {n} more profession(s).", ToastKind.Success);
            }))
            .ChoiceAction("One", "Saint (100) in the profession you choose.", names, "Make Saint", i => Target.WithTarget(c =>
            {
                Profession prof = CraftingFeature.All[i];
                CraftingFeature.MakeSaint(c, prof);
                Ui.Toast(Target.IsPlayer ? $"A Saint of {prof}." : $"{c.FullName}, a Saint of {prof}.", ToastKind.Success);
            }))
            .Toggle("Stay Saint", "Holds your every profession at 100, whatever the game does to your skills. Works on you alone.",
                () => S.KeepSaint,
                on => HeavenDefierMod.Set(() => S.KeepSaint = on, $"Stay Saint {(on ? "on" : "off")}"));

        page.Section(() => $"Where {Target.They} stand")
            .Meters(() => Who is { } c
                ? CraftingFeature.All.Select(prof =>
                {
                    double level = c.SkillLevel(prof);
                    return new Meter(prof.ToString(), level, CraftingFeature.Saint, $"{level:0}  {CraftingFeature.RankName(level)}");
                }).ToList()
                : Array.Empty<Meter>(), emptyText: "Continue or load a journey to see the professions.");
    }
}
