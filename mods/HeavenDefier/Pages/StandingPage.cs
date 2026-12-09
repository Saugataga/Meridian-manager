using Cultivation.Sim.Characters;
using Cultivation.Sim.Factions;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>Rank in a sect or clan, contribution, the faction's treasury, and joining another.</summary>
internal sealed class StandingPage : IPage
{
    public int Order => 56;
    public string Id => "meridian.heavendefier.standing";
    public string Title => "Standing";
    public string Subtitle => "Rank in a sect or clan, contribution, and the treasury.";

    private static readonly string[] RankNames =
        { "Outer Disciple", "Inner Disciple", "Core Disciple", "Elder", "Grand Elder", "Sect Master" };

    private const string ClanNames = "In a clan the three disciple ranks are all Clan Member, a Grand Elder is an Ancestor, and the Sect Master is the Clan Head.";

    private static readonly double[] RateSteps = { 1, 2, 3, 5, 10, 25, 100 };

    private static int joinRank;

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section(() => Target.IsPlayer ? "Your sect or clan" : $"{Target.Whose} sect or clan").RequiresJourney()
            .Text(() => Game.World is { } w && Target.Current is { } c ? Seat(w, c) : "Continue or load a journey to see sects and clans.")
            .Text(() => Game.World is { } w && Target.Current is { } c && StandingFeature.FactionOf(w, c) is { } f ? Treasury(w, f) : "");

        page.Section("Rank", "The top seat goes through the game's succession: the old leader steps aside as the ancestor, and the chronicle records it. Below it, realm is not asked.").RequiresJourney()
            .ChoiceAction("Set rank", $"In the sect or clan of the one being edited. {ClanNames} Each year the game gives members the rank their realm earns; a rank set here is never lowered by it.",
                RankNames, "Set",
                i => OnTarget((w, c) => Report(StandingFeature.SetRank(w, c, StandingFeature.Ranks[i]))))
            .Text(() => Hooks.Why(StandingFeature.KeepRankFeature) is { } why
                ? $"A rank set here may slip back to what the realm gives at the turn of the year. {why}"
                : "");

        page.Section("Contribution", "Earned by serving the sect or clan, spent in its treasury and library.").RequiresJourney()
            .Number("Contribution points", "The one being edited.", 0, int.MaxValue,
                () => Target.Current?.Contribution ?? 0,
                v => { if (Target.Current is { } c) c.Contribution = (int)v; },
                ("+1k", 1_000), ("+10k", 10_000));

        page.Section(() => Game.World is { } w && Target.Current is { } c && StandingFeature.FactionOf(w, c) is { } f
                ? $"The {f.Name}'s treasury"
                : "The treasury", "The sect's or clan's own, not the member's. Stones come in as from outside the world, so a closed world's ledger stays true.").RequiresJourney()
            .Number("Spirit stones", "What the leader draws on for wages, buildings and wars.", 0, 1e15,
                () => Faction()?.SpiritStones ?? 0,
                v => OnFaction((w, f) => StandingFeature.SetTreasury(w, f, (long)v)),
                ("+100k", 100_000), ("+1m", 1_000_000))
            .Number("Prestige", "Draws members and raises how many it can hold. The game works it out again each year from its members' cultivation and fame.", 0, 1_000_000,
                () => Faction()?.Prestige ?? 0,
                v => OnFaction((_, f) => f.Prestige = (int)v))
            .Number("Mandate", "The record of the leader's rule, from -50 to 50. It adds to the elders' approval; low approval brings risings against the leader.", -50, 50,
                () => Faction()?.Mandate ?? 0,
                v => OnFaction((_, f) => f.Mandate = (int)v))
            .Number("Face", "How the world regards the house, from -500 to 1,000. Creed and deeds move it; it weighs on wars, and a war without cause costs it.", -500, 1000,
                () => Faction()?.Face ?? 0,
                v => OnFaction((_, f) => f.Face = (int)v), ("+100", 100));

        page.Section("Join", "Through the game's own joining: any other sect or clan is left first, and contribution starts again from nothing. Entrance trials and gates are not asked.").RequiresJourney()
            .Choice("Join as", ClanNames, RankNames, () => joinRank, i => joinRank = i)
            .Items(JoinList, "Join", key => OnTarget((w, c) =>
            {
                if (w.Factions.GetValueOrDefault(int.Parse(key)) is { } f)
                    Report(StandingFeature.Join(w, c, f, StandingFeature.Ranks[joinRank]));
            }), emptyText: "No other sect or clan stands.");

        page.Section("In the sect", "Settings: they hold for every journey until you change them. They help your own character only.")
            .Toggle("Trials without realm", "The Hall of Trials tests you for the next rank whatever your realm and standing, and you may ask the leader for the seat without the sect's backing. The offering is still paid and the bouts still fought. Clans hold no trials.",
                () => S.FreeRankTrials,
                on => HeavenDefierMod.Set(() => S.FreeRankTrials = on, $"Trials without realm {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(StandingFeature.FreeTrialsFeature))
            .Choice("Contribution earned", "Multiplies the contribution you earn from missions, donations, tournaments, wars and the sect's events.",
                RateSteps.Select(s => $"{s:0}×{(s == 1 ? "  (the game's)" : "")}").ToArray(),
                () => Math.Max(0, Array.IndexOf(RateSteps, S.ContributionRate)),
                i => { S.ContributionRate = RateSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(StandingFeature.RateFeature))
            .Toggle("Free exchange", "Arts from the library and treasures from the treasury cost you no contribution. Your rank still limits which grades you may take.",
                () => S.FreeSectExchange,
                on => HeavenDefierMod.Set(() => S.FreeSectExchange = on, $"Free exchange {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(StandingFeature.FreeExchangeFeature));
    }

    private static string Seat(World w, Character c)
    {
        string who = Target.Describe(c);
        if (StandingFeature.FactionOf(w, c) is not { } f)
            return $"{who}: no sect or clan. Contribution {c.Contribution:N0}.";
        Character? leader = w.Find(f.LeaderId);
        string led = f.LeaderId == c.Id ? "" : leader is { Alive: true } ? $" It is led by {leader.FullName} ({leader.RealmTitle})." : " Its seat is empty.";
        return $"{who}: {StandingFeature.RankText(f, c)} of the {f.Name}, a {StandingFeature.Kind(f)}. Contribution {c.Contribution:N0}, standing {c.Standing.GetValueOrDefault(f.Id):+0;-0;0}.{led}";
    }

    private static string Treasury(World w, Faction f) =>
        $"The {f.Name}: treasury {f.SpiritStones:N0} spirit stones, {f.Treasury.Count} treasures, {w.Members(f.Id).Count()} members, prestige {f.Prestige}, mandate {f.Mandate:+0;-0;0}.";

    private static IReadOnlyList<ListItem> joinItems = Array.Empty<ListItem>();
    private static ulong joinNextMs;
    private static int? joinFor;

    /// <summary>The sects and clans to join, worked out at most once a second (counting members walks the living).</summary>
    private static IReadOnlyList<ListItem> JoinList()
    {
        if (Game.World is not { } w || Target.Current is not { } c)
            return Array.Empty<ListItem>();
        ulong now = Godot.Time.GetTicksMsec();
        if (now < joinNextMs && joinFor == c.Id)
            return joinItems;
        joinNextMs = now + 1000;
        joinFor = c.Id;
        joinItems = StandingFeature.Joinable(w, c)
            .Select(f => new ListItem(f.Id.ToString(), f.Name, StandingFeature.Describe(w, f)))
            .ToList();
        return joinItems;
    }

    private static Faction? Faction() =>
        Game.World is { } w && Target.Current is { } c ? StandingFeature.FactionOf(w, c) : null;

    private static void OnFaction(Action<World, Faction> action) => OnTarget((w, c) =>
    {
        if (StandingFeature.FactionOf(w, c) is { } f)
            action(w, f);
        else
            Ui.Toast($"{Target.Describe(c)} belongs to no sect or clan.", ToastKind.Warning);
    });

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
