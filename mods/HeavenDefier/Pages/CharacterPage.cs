using Cultivation.Sim.Characters;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class CharacterPage : IPage
{
    public int Order => 10;
    public string Id => "meridian.heavendefier.character";
    public string Title => "Character";
    public string Subtitle => "Purse and condition of the one you are editing. Every change shows in the game at once.";

    /// <summary>The player, or the NPC chosen in the bar above.</summary>
    private static Character? Who => Target.Current;

    public void Build(PageBuilder page)
    {
        page.RequiresJourney();

        page.Section(() => $"{Target.Whose} purse")
            .Number("Spirit stones", "Type an amount and press Set. 250k and 1.5m work too.", 0, 1e15,
                () => Who?.SpiritStones ?? 0,
                v => { if (Who is { } c) c.SpiritStones = (long)v; },
                ("+10k", 10_000), ("+1m", 1_000_000));

        page.Section(() => $"{Target.Whose} condition")
            .Number("Dao Heart", "Resolve on the path, 0 to 100.", 0, 100,
                () => Math.Round(Who?.DaoHeart ?? 0),
                v => { if (Who is { } c) c.DaoHeart = v; },
                ("Max", 100))
            .Button("Pill toxin", "Pills leave toxin that builds to 100 and slows cultivation.", "Purge",
                () => Target.WithTarget(c =>
                {
                    c.PillToxin = 0;
                    Ui.Toast(Target.IsPlayer ? "Pill toxin purged." : $"{c.FullName}'s pill toxin purged.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? $"Toxin now: {c.PillToxin:0.#} of 100" : "");
    }
}
