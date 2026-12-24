using Cultivation.Sim.Characters;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class CharacterPage : IPage
{
    public int Order => 10;
    public string Id => "meridian.heavendefier.character";
    public string Title => "Character";
    public string Subtitle => "Purse, name and condition of the one you are editing. Every change shows in the game at once.";

    /// <summary>The player, or the NPC chosen in the bar above.</summary>
    private static Character? Who => Target.Current;

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.RequiresJourney();

        page.Section(() => $"{Target.Whose} purse")
            .Number("Spirit stones", "Type an amount and press Set. 250k and 1.5m work too.", 0, 1e15,
                () => Who?.SpiritStones ?? 0,
                v => { if (Who is { } c) c.SpiritStones = (long)v; },
                ("+10k", 10_000), ("+1m", 1_000_000));

        page.Section(() => $"{Target.Whose} karma and name", "Karma runs from -1,000 to 1,000. At 700 or more either way, heaven and the world take notice.")
            .Number("Karma", "Good deeds raise it; killing and cruelty lower it.", -1000, 1000,
                () => Math.Round(Who?.Karma ?? 0),
                v => { if (Who is { } c) c.Karma = v; },
                ("-100", -100), ("+100", 100))
            .Text(() => Who is { } c ? $"Karma now: {c.Karma:0}, {Karma.Name(c.Karma)}." : "")
            .Number("Fame", "How widely the name is known and honoured.", 0, int.MaxValue,
                () => Who?.Fame ?? 0,
                v => { if (Who is { } c) c.Fame = (int)v; },
                ("+100", 100), ("+1k", 1_000))
            .Number("Infamy", "How widely the name is feared and hated.", 0, int.MaxValue,
                () => Who?.Infamy ?? 0,
                v => { if (Who is { } c) c.Infamy = (int)v; },
                ("+100", 100), ("Clear", -int.MaxValue));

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
            .Text(() => Who is { } c ? $"Toxin now: {c.PillToxin:0.#} of 100" : "")
            .Button("Pill tolerance", "A pill with a lasting gift (years of life, a mended foundation, immortal qi) works less well each time one of its kind and grade is taken again.", "Clear",
                () => Target.WithTarget(c =>
                {
                    c.PillTolerance.Clear();
                    Ui.Toast(Target.IsPlayer ? "Your pill tolerance is gone." : $"{c.FullName}'s pill tolerance is gone.", ToastKind.Success);
                }))
            .Text(() => Who is { } c ? PillFeature.ToleranceText(c) : "");

        page.Section("Your karma and pills", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Toggle("Steady karma", "Your deeds no longer move your karma, good or ill. You can still set it above. A few rare happenings still set it outright.",
                () => S.SteadyKarma,
                on => HeavenDefierMod.Set(() => S.SteadyKarma = on, $"Steady karma {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(KarmaFeature.SteadyFeature))
            .Toggle("No pill tolerance", "Pills taken again keep their full strength. The tolerance you have built is set aside while this is on, and counts again when it is off.",
                () => S.NoPillTolerance,
                on => HeavenDefierMod.Set(() => S.NoPillTolerance = on, $"No pill tolerance {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(PillFeature.ToleranceFeature))
            .Toggle("No pill toxin", "Pills leave no toxin in you. Toxin already there fades as usual, or purge it above.",
                () => S.NoPillToxin,
                on => HeavenDefierMod.Set(() => S.NoPillToxin = on, $"No pill toxin {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(PillFeature.ToxinFeature));
    }
}
