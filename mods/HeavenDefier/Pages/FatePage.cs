using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class FatePage : IPage
{
    public int Order => 57;
    public string Id => "meridian.heavendefier.fate";
    public string Title => "Fate";
    public string Subtitle => "How often rare events find you.";

    private static readonly double[] Overall = { 1, 2, 5, 10, 25, 100 };

    private static readonly string[] OddsNames = { "Never", "Normal", "×5", "×25", "Always when it can" };
    private static readonly double[] OddsValues = { 0, 1, 5, 25, FateFeature.Always };

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("Fate", "Settings: they hold for every journey until you change them. They touch only what comes to your own character. "
                + "Once a month, if you are not in seclusion, the game may send you one event among those whose conditions hold. Nothing here sends one whose conditions do not.")
            .Choice("Rare events", "How often every event on this page comes to you. Bandits, beasts and the rest keep their usual pace. The game sends at most one event a month, so high settings fill that up.",
                Overall.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(Overall, S.FateOverall)),
                i => { S.FateOverall = Overall[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(FateFeature.OddsFeature))
            .Button("Back to the game's odds", "Every event below to Normal and rare events to 1×.", "Reset",
                () => HeavenDefierMod.Set(() => { S.FateOdds.Clear(); S.FateOverall = 1; }, "Fate follows the game's odds again"))
            .Unavailable(Hooks.Why(FateFeature.OddsFeature));

        foreach ((string title, FateEvent[] events) in FateEvents.Groups)
        {
            SectionBuilder section = page.Section(title, title == "Fortunes"
                ? "Times are rough, counting only years spent where the event can come; on the road everything comes about twice as often. "
                  + "×5 and ×25 add to the setting above. Always: the first month it can, it comes, and repeatable ones keep coming every month."
                : null);
            foreach (FateEvent e in events)
            {
                string id = e.Id;
                section.Choice(e.Name, e.Description, OddsNames,
                        () => Math.Max(0, Array.IndexOf(OddsValues, S.FateOdds.TryGetValue(id, out double v) ? v : 1)),
                        i =>
                        {
                            if (OddsValues[i] == 1)
                                S.FateOdds.Remove(id);
                            else
                                S.FateOdds[id] = OddsValues[i];
                            HeavenDefierMod.Save();
                        })
                    .Unavailable(Hooks.Why(FateFeature.OddsFeature));

                if (id == FateFeature.Ring)
                    section.Toggle("The ring, again", "Lets the voice in the ring come again after the first, each time with a new method and art to teach. The game allows one a life.",
                            () => S.RingAgain,
                            on => HeavenDefierMod.Set(() => S.RingAgain = on, $"The ring, again {(on ? "on" : "off")}"))
                        .Unavailable(Hooks.Why(FateFeature.RingFeature));
            }
        }

        page.Section("Happen now", "Events that can come to you here and now, started the way the game starts them. The window closes so you can answer. "
                + "A Proposal, A Torn Map, The Stolen Heirloom, A Youth Kneels and A Dark Invitation are not here: the game checks their conditions only inside the monthly roll.")
            .RequiresJourney()
            .Text(() => Hooks.Why(FateFeature.NowFeature)
                ?? (Game.World is { } w && Game.Player is { } p ? FateFeature.Blocked(w, p) ?? "" : ""))
            .Items(() =>
                {
                    if (Hooks.Why(FateFeature.NowFeature) != null || Game.World is not { } w || Game.Player is not { } p)
                        return Array.Empty<ListItem>();
                    return FateFeature.PossibleNow(w, p)
                        .Select(id => new ListItem(id, FateEvents.ById[id].Name))
                        .ToList();
                }, "Happen now",
                id =>
                {
                    if (FateFeature.HappenNow(id) is { } why)
                        Ui.Toast(why, ToastKind.Warning);
                },
                "Nothing on this page can come about here and now.");
    }
}
