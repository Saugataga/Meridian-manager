using System.Runtime.CompilerServices;
using Cultivation.Sim.Arts;
using Cultivation.Sim.Minigames;
using HarmonyLib;
using Meridian;
using SandboxCultivation.Ui.Overlays;

namespace HeavenDefier.Features;

/// <summary>
/// Minigames. Every minigame derives from Minigame and ends through its protected Finish(success,
/// score, message), which sets Finished, Succeeded and Score (0-1). What follows reads those two
/// values (crafting quality, breakthrough chance, mastery gain, exam pass...), plus a few games'
/// own state: a tribulation's body and spirit left (TribulationToll), the fish on the line
/// (Fishing.Finish), and a tempered move's measures, backlash and release (ArtCreation.TemperMove).
///
/// The player plays a minigame on screen in MinigameOverlay; nothing else opens one. NPCs, and the
/// player's own quick ways ("by instinct", quick crafts), call AutoPlay/Instinct directly and never
/// reach the overlay. So we hook MinigameOverlay.Render, which runs when the overlay opens and after
/// every move, and before its Continue button (the only way the result is handed on) exists:
/// once the game is finished there, we make the result perfect, before anything reads it.
/// </summary>
[Feature]
internal static class MinigameFeature
{
    public const string PerfectFeature = "minigames.perfect";

    /// <summary>A kind of minigame with its own switch. Key is what the settings store.</summary>
    internal sealed record Kind(string Key, string Group, string Name, string Description, Type Type)
    {
        public string Feature => $"{PerfectFeature}.{Key}";
    }

    public const string Cultivation = "Cultivation";
    public const string Crafts = "Crafts";
    public const string Arts = "Arts";
    public const string Other = "Other";

    public static readonly Kind[] All =
    {
        new("Breakthrough", Cultivation, "Breaking through",
            "Every realm's breakthrough, the defiant roads too. A perfect attempt gives your chance its full bonus; the breakthrough itself is still heaven's to grant.",
            typeof(BreakthroughMinigame)),
        new("Tribulation", Cultivation, "Tribulations",
            "Every bolt survived, body and spirit whole: the Ascension and the heavens' reckoning too. Shields and treasures you used are still spent.",
            typeof(TribulationGame)),
        new("Seal", Cultivation, "The hidden seal",
            "The seal above your peak shatters.",
            typeof(SealGame)),
        new("QiCycle", Cultivation, "Circulating before seclusion",
            "The circuit closes whole, for the best focus the seclusion allows.",
            typeof(QiCycleGame)),
        new("Dao", Cultivation, "Dao contemplation",
            "Understanding comes whole: in contemplation, Dao trials and debates.",
            typeof(DaoGame)),

        new("Alchemy", Crafts, "Alchemy",
            "A flawless batch. Your skill, materials and fire still set what comes out of the cauldron.",
            typeof(AlchemyGame)),
        new("Forging", Crafts, "Forging",
            "Flawless work. Your skill and materials still set what comes off the anvil.",
            typeof(ForgingGame)),
        new("Talismans", Crafts, "Talismans",
            "A flawless inscription. Your skill and materials still set the talisman.",
            typeof(TalismanGame)),
        new("Formations", Crafts, "Formations",
            "A flawless array, and unravelling a grand formation too.",
            typeof(FormationGame)),
        new("ArrayRaising", Crafts, "Raising arrays",
            "A flawless array raised on its board (formation crafts since 0.13.91).",
            typeof(ArrayRaisingGame)),
        new("Puppetry", Crafts, "Puppetry",
            "A flawless puppet. Your skill and materials still set what it becomes.",
            typeof(PuppetGame)),
        new("Cooking", Crafts, "Cooking",
            "Lifted from the fire at its moment.",
            typeof(CookingGame)),
        new("Fields", Crafts, "Herb fields",
            "The beds come through the season at full vigour.",
            typeof(FieldGame)),
        new("Fishing", Crafts, "Fishing",
            "Every cast lands its catch at its finest. What bites is still luck, beasts of the water too.",
            typeof(FishingGame)),
        new("Taming", Crafts, "Taming",
            "It lowers its head at once.",
            typeof(TamingGame)),
        new("Artwork", Crafts, "Calligraphy, painting, music",
            "The work lives: the dao looks out of it.",
            typeof(ArtworkGame)),

        new("Tempering", Arts, "Tempering a move",
            "All three measures at 100 and no backlash, released as you chose. Whether the move holds is still a roll.",
            typeof(MoveTemperingGame)),
        new("Practice", Arts, "Practising an art",
            "A flawless performance of the full form.",
            typeof(ArtPracticeGame)),

        new("Go", Other, "Weiqi",
            "You win, and win wide. In a friendly game, a win by a hair would have warmed them more.",
            typeof(GoGame)),
        new("Divination", Other, "Divination",
            "The clearest reading the coins can give, for rites of causality too.",
            typeof(HexagramGame)),
        new("Rewriting", Other, "Rewriting blood and body",
            "The new pattern seals at full strength.",
            typeof(RewritingGame)),
        new("Shaping", Other, "Shaping a world",
            "A golden world of nine lands.",
            typeof(ShapingGame)),
    };

    private static Settings S => HeavenDefierMod.Settings;

    public static Kind? KindOf(Minigame game) => All.FirstOrDefault(k => k.Type.IsInstanceOfType(game));

    public static bool IsOn(Kind kind) => S.PerfectMinigames?.Contains(kind.Key) == true;

    public static void SetOn(Kind kind, bool on)
    {
        S.PerfectMinigames ??= new();
        if (on)
            S.PerfectMinigames.Add(kind.Key);
        else
            S.PerfectMinigames.Remove(kind.Key);
    }

    /// <summary>Whether this game, played by the player, should end perfect.</summary>
    private static bool Wanted(Minigame game, Kind? kind)
    {
        if (kind != null && Hooks.Why(kind.Feature) != null)
            return false;
        return S.PerfectAllMinigames || (kind != null && IsOn(kind));
    }

    // --- Game internals ------------------------------------------------------------------------

    private static AccessTools.FieldRef<MinigameOverlay, Minigame>? overlayGame;
    private static Action<Minigame, bool>? setSucceeded;
    private static Action<Minigame, double>? setScore;
    private static AccessTools.FieldRef<Minigame, List<string>>? log;

    private static AccessTools.FieldRef<TribulationGame, double>? tribulationBody;
    private static AccessTools.FieldRef<TribulationGame, double>? tribulationSpirit;

    private static AccessTools.FieldRef<FishingGame, List<(CatchKind Kind, double Quality)>>? catches;
    private static AccessTools.FieldRef<FishingGame, int>? casts;

    private static AccessTools.FieldRef<MoveTemperingGame, double>? temperFirst, temperSecond, temperInfusion, temperBacklash;
    private static Action<MoveTemperingGame, string?>? setReleased;
    private static Action<MoveTemperingGame, bool>? setBacklashed;

    /// <summary>Games already made perfect, and games already played out by "skip".</summary>
    private static readonly ConditionalWeakTable<Minigame, object> perfected = new();
    private static readonly ConditionalWeakTable<Minigame, object> skipped = new();
    private static readonly object Done = new();

    private const string RenderTarget = "SandboxCultivation.Ui.Overlays.MinigameOverlay:Render";
    private const int SkipSteps = 600;

    public static void Install(Harmony harmony)
    {
        try
        {
            overlayGame = AccessTools.FieldRefAccess<MinigameOverlay, Minigame>("game");
            setSucceeded = Setter<Minigame, bool>(nameof(Minigame.Succeeded));
            setScore = Setter<Minigame, double>(nameof(Minigame.Score));
            log = AccessTools.FieldRefAccess<Minigame, List<string>>("Log");
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable(PerfectFeature, "Minigame internals", e);
            return;
        }

        // A game whose own state we can't reach is left alone (and greyed out), never half-perfected.
        Guard("Tribulation", "TribulationGame.body", () =>
        {
            tribulationBody = AccessTools.FieldRefAccess<TribulationGame, double>("body");
            tribulationSpirit = AccessTools.FieldRefAccess<TribulationGame, double>("spirit");
        });
        Guard("Fishing", "FishingGame.catches", () =>
        {
            catches = AccessTools.FieldRefAccess<FishingGame, List<(CatchKind Kind, double Quality)>>("catches");
            casts = AccessTools.FieldRefAccess<FishingGame, int>("casts");
        });
        Guard("Tempering", "MoveTemperingGame.first", () =>
        {
            temperFirst = AccessTools.FieldRefAccess<MoveTemperingGame, double>("first");
            temperSecond = AccessTools.FieldRefAccess<MoveTemperingGame, double>("second");
            temperInfusion = AccessTools.FieldRefAccess<MoveTemperingGame, double>("infusion");
            temperBacklash = AccessTools.FieldRefAccess<MoveTemperingGame, double>("backlash");
            setReleased = Setter<MoveTemperingGame, string?>(nameof(MoveTemperingGame.Released));
            setBacklashed = Setter<MoveTemperingGame, bool>(nameof(MoveTemperingGame.Backlashed));
        });

        Hooks.Patch(harmony, PerfectFeature, RenderTarget, typeof(MinigameFeature), prefix: nameof(RenderPrefix));
    }

    private static void Guard(string key, string target, Action resolve)
    {
        try
        {
            resolve();
        }
        catch (Exception e)
        {
            Hooks.MarkUnavailable($"{PerfectFeature}.{key}", target, e);
        }
    }

    private static Action<T, TValue> Setter<T, TValue>(string property) =>
        AccessTools.MethodDelegate<Action<T, TValue>>(
            AccessTools.PropertySetter(typeof(T), property) ?? throw new MissingMethodException(typeof(T).Name, property));

    // --- The hook ------------------------------------------------------------------------------

    private static bool failedOnce;

    /// <summary>Runs as the overlay opens and after every move, before it draws the game (and,
    /// once the game is over, before it offers Continue, which hands the result on).</summary>
    private static void RenderPrefix(MinigameOverlay __instance)
    {
        try
        {
            if (Game.Player == null)
                return;
            Minigame game = overlayGame!(__instance);
            if (game == null)
                return;
            Kind? kind = KindOf(game);
            if (!Wanted(game, kind))
                return;

            if (!game.Finished && S.SkipMinigames && !skipped.TryGetValue(game, out _))
            {
                skipped.Add(game, Done);
                PlayOut(game);
            }

            if (game.Finished && !perfected.TryGetValue(game, out _))
            {
                perfected.Add(game, Done);
                Perfect(game);
            }
        }
        catch (Exception e)
        {
            if (!failedOnce)
            {
                failedOnce = true;
                HeavenDefierMod.Instance.Log.Error("Perfect minigames failed; the game's own result stands", e);
            }
        }
    }

    /// <summary>
    /// "Skip": plays the game's own best moves (what its tips suggest, the same path the game's own
    /// instinct and test tools take) until it ends. Tempering stops short of the release so the
    /// player still chooses what the move becomes. If the game doesn't end, the player finishes it.
    /// </summary>
    private static void PlayOut(Minigame game)
    {
        for (int i = 0; i < SkipSteps && !game.Finished; i++)
        {
            string best = game.Suggest();
            if (game is MoveTemperingGame && best.StartsWith("release:", StringComparison.Ordinal))
                return;
            string? move = Spends(best) ? OtherMove(game) : best;
            if (move == null)
                return;
            game.Apply(move);
        }
    }

    /// <summary>Moves that use up the player's things: breakthrough pills, shield talismans,
    /// treasures sacrificed to the lightning. The result is perfect anyway, so skip never spends them.</summary>
    private static bool Spends(string move) => move is "pill" or "shield" or "sacrifice";

    /// <summary>Any other move the game allows now, or null if there is none.</summary>
    private static string? OtherMove(Minigame game)
    {
        MinigameView view = game.View();
        return view.Moves.Where(m => m.Enabled).Select(m => m.Id)
            .Concat(view.Cells.Where(c => c.Clickable).Select(c => $"cell:{c.X},{c.Y}"))
            .FirstOrDefault(id => !Spends(id) && id != "resign" && !id.StartsWith("release:", StringComparison.Ordinal));
    }

    /// <summary>Makes a finished game a success at its best score, with its own state to match.</summary>
    private static void Perfect(Minigame game)
    {
        bool wasPerfect = game.Succeeded && game.Score >= 1.0;
        double score = 1.0;

        switch (game)
        {
            case TribulationGame t:
                // TribulationToll turns body and spirit lost into injuries: none are lost.
                // Score = 0.4 + 0.6 * min(1, body / 80) = 1.
                tribulationBody!(t) = 100;
                tribulationSpirit!(t) = 100;
                break;

            case FishingGame f:
                score = PerfectCatch(f);
                break;

            case MoveTemperingGame m:
                PerfectMove(m);
                break;
        }

        setSucceeded!(game, true);
        setScore!(game, score);
        if (!wasPerfect)
            log!(game).Add("The heavens bend: it could not have gone better.");
    }

    /// <summary>
    /// Every cast lands its catch at quality 1. A beast of the water ends the outing when it bites,
    /// so with one on the line nothing more is added and the score is the game's own sum.
    /// </summary>
    private static double PerfectCatch(FishingGame f)
    {
        List<(CatchKind Kind, double Quality)> list = catches!(f);
        for (int i = 0; i < list.Count; i++)
            list[i] = (list[i].Kind, 1.0);
        int total = casts!(f);
        if (!list.Any(c => c.Kind == CatchKind.Beast))
            while (list.Count < total)
                list.Add((CatchKind.Fish, 1.0));
        // FishingGame.End: mean quality * min(1, 0.4 + 0.6 * catches / casts).
        return list.Count == 0 ? 0 : Math.Min(1.0, 0.4 + 0.6 * list.Count / Math.Max(1, total));
    }

    /// <summary>
    /// Measures at 100 and no backlash (so TemperMove neither loses the move nor cracks the
    /// meridians). The release is the player's if they made one; otherwise it is the one the game
    /// itself would choose (the wanted one, else the first effect, as ReleaseChoice does).
    /// </summary>
    private static void PerfectMove(MoveTemperingGame m)
    {
        temperFirst!(m) = 100;
        temperSecond!(m) = 100;
        temperInfusion!(m) = 100;
        temperBacklash!(m) = 0;
        setBacklashed!(m, false);
        if (m.Released == null && m.Releases.Count > 0)
        {
            string release = m.WantedRelease != null && m.Releases.Any(r => r.Id == m.WantedRelease)
                ? m.WantedRelease
                : m.Releases[m.Releases.Count > 1 ? 1 : 0].Id;
            setReleased!(m, release);
        }
    }
}
