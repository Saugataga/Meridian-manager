using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class CharacterPage : IPage
{
    public int Order => 10;
    public string Id => "meridian.heavendefier.character";
    public string Title => "Character";
    public string Subtitle => "Your character's purse and condition. Every change shows in the game at once.";

    private static Settings S => HeavenDefierMod.Settings;
    private static Character? Player => Game.Player;

    public void Build(PageBuilder page)
    {
        page.RequiresJourney();

        page.Section("Purse")
            .Number("Spirit stones", "Type an amount and press Set. 250k and 1.5m work too.", 0, 1e15,
                () => Player?.SpiritStones ?? 0,
                v => { if (Player is { } p) p.SpiritStones = (long)v; },
                ("+10k", 10_000), ("+1m", 1_000_000));

        page.Section("Condition")
            .Number("Dao Heart", "Your resolve on the path, 0 to 100.", 0, 100,
                () => Math.Round(Player?.DaoHeart ?? 0),
                v => { if (Player is { } p) p.DaoHeart = v; },
                ("Max", 100))
            .Button("Pill toxin", "Pills leave toxin that builds to 100 and slows your cultivation.", "Purge",
                () => HeavenDefierMod.WithPlayer(p =>
                {
                    p.PillToxin = 0;
                    Ui.Toast("Pill toxin purged.", ToastKind.Success);
                }))
            .Text(() => Player is { } p ? $"Toxin now: {p.PillToxin:0.#} of 100" : "");
    }
}
