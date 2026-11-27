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

    public static void Register()
    {
        Ui.AddPage("meridian.heavendefier.character", "Character", Group, Character,
            "Your character's resources and condition. Changes apply instantly.");
        Ui.AddPage("meridian.heavendefier.dao", "Dao", Group, Dao,
            "Comprehension of the 26 Daos. Affects your character only.");
        Ui.AddPage("meridian.heavendefier.arts", "Arts", Group, Arts,
            "Tempering the moves that become your arts. Affects your character only.");
        Ui.AddPage("meridian.heavendefier.professions", "Professions", Group, Professions,
            "Crafting and profession mastery. Affects your character only.");
    }

    // --- Character -------------------------------------------------------------------------------

    private static void Character(PageBuilder page)
    {
        page.RequiresJourney();

        page.Section("Resources")
            .Number("Spirit stones", "The currency of cultivators.", 0, 1_000_000_000_000,
                () => Player?.SpiritStones ?? 0,
                v => { if (Player is { } p) p.SpiritStones = (long)v; },
                ("+10k", 10_000), ("+1M", 1_000_000));

        page.Section("Heart and body")
            .Slider("Dao Heart", "Your resolve on the path, from 0 to 100.", 0, 100, 1,
                () => Player?.DaoHeart ?? 0,
                v => { if (Player is { } p) p.DaoHeart = v; })
            .Button("Pill toxin", "Toxin left by pills builds up to 100 and slows you. Clearing it is instant.", "Clear toxin",
                () => HeavenDefierMod.WithPlayer(p =>
                {
                    p.PillToxin = 0;
                    Ui.Toast("Pill toxin cleared.", ToastKind.Success);
                }))
            .Text(() => Player is { } p ? $"Current pill toxin: {p.PillToxin:0.#} / 100" : "");
    }

    // --- Dao -------------------------------------------------------------------------------------

    private static void Dao(PageBuilder page)
    {
        string[] daoNames = DaoFeature.All.Select(d => $"Dao of {d}").ToArray();

        page.Section("Comprehension", "How fast you gain insight, from contemplation, practice, making arts and everything else.")
            .Slider("Comprehension speed", "Multiplies every Dao gain you make. 1× is the normal pace.", 1, 100, 1,
                () => S.DaoSpeed,
                v => { S.DaoSpeed = v; HeavenDefierMod.Save(); },
                v => $"{v:0}×")
            .Unavailable(Hooks.Why(DaoFeature.SpeedFeature))
            .Toggle("Instant insight", "Any insight into a Dao masters it at once: one contemplation brings it to 100.",
                () => S.InstantDao,
                on => HeavenDefierMod.Set(() => S.InstantDao = on, $"Instant insight {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(DaoFeature.InstantFeature));

        page.Section("Master now").RequiresJourney()
            .Button("Every Dao", "Brings all 26 Daos to 100 now.", "Master all", () => HeavenDefierMod.WithPlayer(p =>
            {
                int n = DaoFeature.MasterAll(p);
                Ui.Toast(n == 0 ? "Every Dao is already mastered." : $"Mastered {n} Dao(s).", ToastKind.Success);
            }), primary: true)
            .ChoiceAction("One Dao", "Brings the chosen Dao to 100 now.", daoNames, "Master", i => HeavenDefierMod.WithPlayer(p =>
            {
                DaoPath path = DaoFeature.All[i];
                DaoFeature.Master(p, path);
                Ui.Toast($"Mastered the Dao of {path}.", ToastKind.Success);
            }));

        page.Section("Your Daos", "Your comprehension of each Dao, out of 100.")
            .Meters(() => Player is { } p
                ? DaoFeature.All.Select(d => new Meter(d.ToString(), p.DaoLevel(d), DaoFeature.Max, p.DaoLevel(d).ToString("0.#"))).ToList()
                : Array.Empty<Meter>(), emptyText: "Load a journey to see your Daos.");
    }

    // --- Arts ------------------------------------------------------------------------------------

    private static void Arts(PageBuilder page)
    {
        page.Section("Move tempering",
                "Every tempered move keeps three measures out of 100: attack moves have power, accuracy and effect; " +
                "defense moves guard, hold and answer; movement speed, evasion and trick; support reach, span and ease.")
            .Toggle("Perfect tempering", "Every move you temper keeps 100 in all three measures. (A plain attack release, with no effect chosen, has no effect to raise.)",
                () => S.PerfectTempering,
                on => HeavenDefierMod.Set(() => S.PerfectTempering = on, $"Perfect tempering {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.PerfectFeature))
            .Toggle("No backlash harm", "Releasing a strained move never cracks your meridians. (Backlash that reaches 100 still loses the move.)",
                () => S.NoBacklashHarm,
                on => HeavenDefierMod.Set(() => S.NoBacklashHarm = on, $"No backlash harm {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(TemperingFeature.BacklashFeature));
    }

    // --- Professions -----------------------------------------------------------------------------

    private static void Professions(PageBuilder page)
    {
        string[] names = CraftingFeature.All.Select(p => p.ToString()).ToArray();

        page.Section("Crafting")
            .Toggle("Always masterpiece", "Everything you craft becomes a masterpiece, with no skill, scripture or abode requirements. As in the game, a masterpiece is made as a single item.",
                () => S.AlwaysMasterpiece,
                on => HeavenDefierMod.Set(() => S.AlwaysMasterpiece = on, $"Always masterpiece {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CraftingFeature.MasterpieceFeature));

        page.Section("Mastery", "Profession skill runs to 100. From 95 you are a Saint.").RequiresJourney()
            .Button("Every profession", "Makes you a Saint (100) in all 11 professions.", "Make Saint", () => HeavenDefierMod.WithPlayer(p =>
            {
                int n = CraftingFeature.MakeAllSaint(p);
                Ui.Toast(n == 0 ? "You are already a Saint in every profession." : $"Saint in {n} more profession(s).", ToastKind.Success);
            }), primary: true)
            .ChoiceAction("One profession", "Makes you a Saint (100) in the chosen profession.", names, "Make Saint", i => HeavenDefierMod.WithPlayer(p =>
            {
                Profession prof = CraftingFeature.All[i];
                CraftingFeature.MakeSaint(p, prof);
                Ui.Toast($"You are a Saint of {prof}.", ToastKind.Success);
            }))
            .Toggle("Keep at Saint", "Holds every profession at 100, whatever the game does to your skills.",
                () => S.KeepSaint,
                on => HeavenDefierMod.Set(() => S.KeepSaint = on, $"Keep at Saint {(on ? "on" : "off")}"));

        page.Section("Your professions")
            .Meters(() => Player is { } p
                ? CraftingFeature.All.Select(prof =>
                {
                    double level = p.SkillLevel(prof);
                    return new Meter(prof.ToString(), level, CraftingFeature.Saint, $"{level:0} · {CraftingFeature.RankName(level)}");
                }).ToList()
                : Array.Empty<Meter>(), emptyText: "Load a journey to see your professions.");
    }

    private static Character? Player => Game.Player;
}
