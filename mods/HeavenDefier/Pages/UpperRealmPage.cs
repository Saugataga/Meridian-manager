using Cultivation.Sim.Characters;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class UpperRealmPage : IPage
{
    public int Order => 70;
    public string Id => "meridian.heavendefier.upper";
    public string Title => "Upper Realm";
    public string Subtitle => "Ascension, the world above the clouds, and the ways between worlds.";

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("The heavens", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Toggle("Sure ascension", "The Ascension Tribulation never refuses you: lose to the bolts or the trials before them and the golden staircase still comes down, and you climb it. To win the bolts themselves, see Tribulations on the Minigames page.",
                () => S.SureAscension,
                on => HeavenDefierMod.Set(() => S.SureAscension = on, $"Sure ascension {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(UpperRealmFeature.SureAscensionFeature))
            .Toggle("Cross from anywhere", "Step into another world you know from wherever you stand, with no gate to find and no qi spent on a rift. The void still tears apart anyone below Foundation Building, and one who has ascended must cross from above. Crossing ends this journey, as it always does.",
                () => S.FreeCrossing,
                on => HeavenDefierMod.Set(() => S.FreeCrossing = on, $"Cross from anywhere {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(UpperRealmFeature.FreeCrossingFeature));

        page.Section(() => Target.IsPlayer ? "Where you stand" : "Where they stand").RequiresJourney()
            .Text(() => Game.World is not { } w ? "Continue or load a journey to see the heavens."
                : UpperRealm.Exists(w)
                    ? $"The Upper Realm is open: {string.Join(", ", UpperRealm.Regions(w).Select(r => r.Name))}. {w.AscendedIds.Count} have ascended."
                    : "The Upper Realm has not opened yet. It opens when the first ascender climbs into it; any who ascend before then leave the world and wait for it.")
            .Text(() => Game.World is { } w && Target.Current is { } c ? $"{Target.Describe(c)}: {UpperRealmFeature.WhereNow(w, c)}" : "")
            .Text(() => Game.World is { } w && Target.Current is { } c ? UpperRealmFeature.Road(w, c) : "");

        page.Section("Through the clouds", "The game's own steps, so sect, family and chronicle follow as they would.").RequiresJourney()
            .Button("Ascend now", "Into the Upper Realm, no tribulation, opening it if no one has yet. Sect and family below are seen to as on any ascension. Below Deity Transformation, first raised to its peak: the heavens bear no one lower.", "Ascend",
                () => OnTarget((w, c) => Report(UpperRealmFeature.Ascend(w, c))))
            .Button("Walk below the clouds", "The game lets only this world's maker walk below as an immortal; everyone else sends avatars (the Avatars screen). An ascended one found below is drawn back up when the journey loads.", "Descend",
                () => OnTarget((w, c) =>
                {
                    if (UpperRealmFeature.CannotDescend(w, c) is { } why)
                        Ui.Toast(why, ToastKind.Warning);
                    else
                        Ui.Toast(UpperRealmFeature.Descend(w, c), ToastKind.Success);
                }));

        page.Section(() => $"Seats {Target.Who} can reach", "Straight to a sect's seat in the world they stand in. Seats across the clouds cannot be reached.").RequiresJourney()
            .Items(() => Game.World is { } w && Target.Current is { } c
                    ? UpperRealmFeature.Seats(w, c).Select(s => new ListItem(s.LocationId.ToString(), s.Name, s.Note)).ToList()
                    : Array.Empty<ListItem>(),
                "Go", key => OnTarget((w, c) => Report(UpperRealmFeature.GoToSeat(w, c, int.Parse(key)))),
                emptyText: "No seat in this world.");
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
