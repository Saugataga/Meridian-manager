using HeavenDefier.Features;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class MinigamesPage : IPage
{
    public int Order => 60;
    public string Id => "meridian.heavendefier.minigames";
    public string Title => "Minigames";
    public string Subtitle => "Breakthroughs, crafts and every other trial you play.";

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        string? why = Hooks.Why(MinigameFeature.PerfectFeature);

        page.Section("Perfect results",
                "A minigame you play yourself ends in success, at 100%. What the game does with that is its own: " +
                "skill, materials and luck still count. The quick ways (by instinct, quick crafts) and other cultivators are untouched.")
            .Toggle("Every minigame", "All of them, whatever their own switch below says.",
                () => S.PerfectAllMinigames,
                on => HeavenDefierMod.Set(() => S.PerfectAllMinigames = on, $"Every minigame perfect {(on ? "on" : "off")}"))
            .Unavailable(why)
            .Toggle("Skip to the result", "A perfect minigame plays itself out the moment it opens, and only the result is left. " +
                    "It spends no pills, shields or treasures, and you can no longer back out. A tempered move still waits for you to release it.",
                () => S.SkipMinigames,
                on => HeavenDefierMod.Set(() => S.SkipMinigames = on, $"Skip to the result {(on ? "on" : "off")}"))
            .Unavailable(why);

        Group(page, MinigameFeature.Cultivation, why);
        Group(page, MinigameFeature.Crafts, why);
        Group(page, MinigameFeature.Arts, why);
        Group(page, MinigameFeature.Other, why);
    }

    private static void Group(PageBuilder page, string group, string? why)
    {
        SectionBuilder section = page.Section(group);
        foreach (MinigameFeature.Kind kind in MinigameFeature.All.Where(k => k.Group == group))
        {
            section.Toggle(kind.Name, kind.Description,
                    () => MinigameFeature.IsOn(kind),
                    on => HeavenDefierMod.Set(() => MinigameFeature.SetOn(kind, on), $"Perfect {kind.Name.ToLowerInvariant()} {(on ? "on" : "off")}"))
                .Unavailable(why ?? Hooks.Why(kind.Feature));
        }
    }
}
