using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier;

/// <summary>Heaven Defier's pages in the Meridian window.</summary>
internal static class Pages
{
    private const string Group = HeavenDefierMod.Group;
    private static Settings S => HeavenDefierMod.Settings;

    private static readonly double[] Speeds = { 1, 2, 3, 5, 10, 25, 50, 100 };

    public static void Register()
    {
        Ui.AddPage("meridian.heavendefier.character", "Character", Group, Character,
            "Your character's purse and condition. Every change shows in the game at once.");
        Ui.AddPage("meridian.heavendefier.dao", "Dao", Group, Dao,
            "Your comprehension of the twenty-six Daos.");
        Ui.AddPage("meridian.heavendefier.arts", "Arts", Group, Arts,
            "The moves you temper into arts.");
        Ui.AddPage("meridian.heavendefier.professions", "Professions", Group, Professions,
            "Crafts and the eleven professions.");
    }

    // --- Character -------------------------------------------------------------------------------

    private static void Character(PageBuilder page)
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

    // --- Dao -------------------------------------------------------------------------------------

    private static void Dao(PageBuilder page)
    {
        string[] daoNames = DaoFeature.All.Select(d => $"Dao of {d}").ToArray();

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
            .ChoiceAction("One", "The Dao you choose to 100, now.", daoNames, "Master", i => HeavenDefierMod.WithPlayer(p =>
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

    // --- Arts ------------------------------------------------------------------------------------

    private static void Arts(PageBuilder page)
    {
        page.Section("Tempering",
                "A tempered move keeps three measures, each out of 100. Attack: power, accuracy, effect. " +
                "Defense: guard, hold, answer. Movement: speed, evasion, trick. Support: reach, span, ease.")
            .Toggle("Perfect measures", "Every move you temper keeps 100 in all three. A plain attack release, with no effect chosen, keeps its effect at 0, as the game rules.",
                () => S.PerfectTempering,
                on => HeavenDefierMod.Set(() => S.PerfectTempering = on, $"Perfect measures {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.PerfectFeature))
            .Toggle("Unscathed release", "Releasing a strained move never cracks your meridians. Backlash that reaches 100 still loses the move.",
                () => S.NoBacklashHarm,
                on => HeavenDefierMod.Set(() => S.NoBacklashHarm = on, $"Unscathed release {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.BacklashFeature));
    }

    // --- Professions -----------------------------------------------------------------------------

    private static void Professions(PageBuilder page)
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

    private static Character? Player => Game.Player;
}
