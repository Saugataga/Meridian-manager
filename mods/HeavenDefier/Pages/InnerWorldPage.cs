using System.Text;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class InnerWorldPage : IPage
{
    public int Order => 65;
    public string Id => "meridian.heavendefier.inner";
    public string Title => "World Cultivation";
    public string Subtitle => "The inner world you bear: its lands, era and people.";

    private static readonly double[] QiPaces = { 1, 2, 3, 5, 10 };
    private static readonly double[] PeoplePaces = { 1, 2, 3, 5, 10, 25 };
    private static readonly double[] EraPaces = { 1, 2, 3, 5, 10, 25, 50 };

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section(() => $"{Target.Whose} inner world")
            .Text(() => Target.Current is { } c ? Summary(c) : "Continue or load a journey to see the inner world.")
            .Meters(() => Target.Current?.InnerWorld is { } iw ? WorldMeters(iw) : Array.Empty<Meter>(), columns: 3, emptyText: "");

        page.Section("Its lands", "Each land's qi against what it can reach.")
            .Meters(() => Target.Current?.InnerWorld is { } iw
                ? iw.Lands.Select(l => new Meter(l.Name, l.Qi, Math.Max(1, InnerWorld.QiCap(iw, l)), $"{l.Qi:0} / {InnerWorld.QiCap(iw, l):0}")).ToList()
                : Array.Empty<Meter>(), columns: 3, emptyText: "No lands.")
            .Toggle("Each land in full", "The game's own account of every land: its phases, plants and herds, people, wards and vein.",
                () => showLands, on => showLands = on)
            .Text(() => showLands && Target.Current?.InnerWorld is { } iw ? Lands(iw) : "");

        page.Section(() => Target.IsPlayer ? "Shape it" : $"Shape it, for {Target.Who}",
                "Done at once. A world grows on its own each year from what these leave it.").RequiresJourney()
            .Button("Open an inner world", $"The game opens one from {Realm(MajorRealm.DeityTransformation)} with 30 insight into the Dao of Space, after a year of seclusion. This opens it now, at any realm, with the same name and chronicle line.", "Open",
                () => OnTarget((w, c) =>
                {
                    if (c.InnerWorld != null)
                    {
                        Ui.Toast($"The {c.InnerWorld.Name} is already open.", ToastKind.Info);
                        return;
                    }
                    Ui.Toast(InnerWorldFeature.Open(w, c), ToastKind.Success);
                }, needsWorld: false))
            .Button("Feed it full", $"Its growth to the last of the four steps feeding gives. Its level also rises with the Dao of Space (to 5 levels at 100) and one more at {Realm(MajorRealm.TrueImmortal)}. New lands are laid out.", "Feed",
                () => OnTarget((w, c) =>
                {
                    int n = InnerWorldFeature.GrowFull(w, c);
                    Ui.Toast(n == 0 ? "Feeding can make it no larger." : $"The {c.InnerWorld!.Name} widens: level {InnerWorld.Level(c)}, {c.InnerWorld.Lands.Count} lands.", ToastKind.Success);
                }))
            .Button("Lay out every land", "One land for each level, two more for each faithful realm past Golden Immortal. The game lays them out at the turn of the year.", "Lay out",
                () => OnTarget((w, c) =>
                {
                    int n = InnerWorldFeature.SettleLands(w, c);
                    Ui.Toast(n == 0 ? $"All {c.InnerWorld!.Lands.Count} lands its level allows are laid out. More come as it grows." : $"{n} new land{(n == 1 ? "" : "s")}.", ToastKind.Success);
                }))
            .Button("Next era", "The era deepens by a whole step. Each lifts every land's qi cap by 10 and multiplies the people it feeds.", "Deepen",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.NextEra(w, c);
                    Ui.Toast($"The {c.InnerWorld!.Name} enters era {c.InnerWorld.Era:0}.", ToastKind.Success);
                }))
            .Button("Bring the phases together", "Each land's five phases drawn to their own average, and plants raised to 10 where lower: balance at 100%. Terrain and woven daos pull them apart again, slowly.", "Balance",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.Balance(w, c);
                    Ui.Toast($"Balance {InnerWorld.Balance(c.InnerWorld!):P0}.", ToastKind.Success);
                }))
            .Button("Qi to its height", "Every land's qi to its cap. Each year it drifts toward where its phases let it go.", "Fill",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.FillQi(w, c);
                    Ui.Toast("Every land's qi stands at its height.", ToastKind.Success);
                }))
            .Button("Fill the wilds", "Plants to what each land can grow, herds to eight tenths of its plants, beasts of prey to half its herds: where they settle on their own. Never lowers them.", "Fill",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.FillWilds(w, c);
                    Ui.Toast("Every land is green and full of herds.", ToastKind.Success);
                }))
            .Button("People to what it feeds", "Every land's people raised to what its plants and herds feed. A land with nothing growing feeds no one: fill the wilds first.", "Settle",
                () => OnTarget((w, c) =>
                {
                    long n = InnerWorldFeature.FillPeople(w, c);
                    Ui.Toast(n == 0 ? "Every land already holds all it feeds." : $"{n:N0} more people live in the {c.InnerWorld!.Name}.", ToastKind.Success);
                }))
            .Button("Full devotion", "Its people's devotion to 100: what answers a heresy.", "Raise",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.FullDevotion(w, c);
                    Ui.Toast("Devotion 100 of 100.", ToastKind.Success);
                }))
            .Button("Sink every ward", $"{InnerWorld.MaxWard} ward arrays in every land, without the disks: qi caps 30 higher. A quake can still crack one.", "Sink",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.SinkWards(w, c);
                    Ui.Toast($"Every land holds {InnerWorld.MaxWard} ward arrays.", ToastKind.Success);
                }))
            .Button("Open every vein", "A spirit vein under every land, without the month or the Earth it costs. A vein yields only while its land's Earth stands above 20, and wears 3 away each year.", "Open",
                () => OnTarget((w, c) =>
                {
                    int n = InnerWorldFeature.OpenVeins(w, c);
                    Ui.Toast(n == 0 ? "A vein runs under every land already." : $"{n} new vein{(n == 1 ? "" : "s")}.", ToastKind.Success);
                }))
            .Button("A year of tending", "The lands turn one year now, as they do at the turn of every year: phases flow, qi and life move, veins pay, the era deepens if balanced. A land far out of balance may suffer a disaster.", "Turn",
                () => OnTarget((w, c) =>
                {
                    InnerWorldFeature.TendYear(w, c);
                    Ui.Toast($"A year turns in the {c.InnerWorld!.Name}. Era {c.InnerWorld.Era:0.00}, balance {InnerWorld.Balance(c.InnerWorld):P0}.", ToastKind.Success);
                }));

        page.Section("Growth", "Settings for your own world only. They hold for every journey until you change them.")
            .Choice("Qi rises faster", "Each year a land's qi climbs a tenth of the way to where it is headed. At 10× it gets there in one year. Falling qi falls at the game's pace.",
                Paces(QiPaces), () => Math.Max(0, Array.IndexOf(QiPaces, S.InnerQiPace)),
                i => { S.InnerQiPace = QiPaces[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(InnerWorldFeature.QiPaceFeature))
            .Choice("People grow faster", "Multiplies each land's yearly growth in people, never past what it feeds. A land must hold someone to grow.",
                Paces(PeoplePaces), () => Math.Max(0, Array.IndexOf(PeoplePaces, S.InnerPeoplePace)),
                i => { S.InnerPeoplePace = PeoplePaces[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(InnerWorldFeature.PeoplePaceFeature))
            .Choice("Eras deepen faster", "Multiplies how fast the era deepens. It deepens only while balance stands above 60%.",
                Paces(EraPaces), () => Math.Max(0, Array.IndexOf(EraPaces, S.InnerEraPace)),
                i => { S.InnerEraPace = EraPaces[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(InnerWorldFeature.EraPaceFeature))
            .Toggle("No disasters", "No frost, flood, drought or quake strikes your lands, however far apart their phases stand. An unbalanced world still does not deepen its era.",
                () => S.InnerNoDisasters,
                on => HeavenDefierMod.Set(() => S.InnerNoDisasters = on, $"No disasters {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(InnerWorldFeature.CalmFeature));

        page.Section("Tending", "Settings for your own world only. The game's own buttons, on the Character tab, Inner World.")
            .Toggle("Keep what you tend with", "Pouring an element, sowing, stocking from beast cores and sinking a ward leave the item in your bag.",
                () => S.InnerKeepTending,
                on => HeavenDefierMod.Set(() => S.InnerKeepTending = on, $"Keep what you tend with {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(InnerWorldFeature.KeepTendingFeature))
            .Toggle("Keep what you feed", "Feeding your world leaves the materials in your bag. It still grows by their worth.",
                () => S.InnerKeepFeeding,
                on => HeavenDefierMod.Set(() => S.InnerKeepFeeding = on, $"Keep what you feed {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(InnerWorldFeature.KeepFeedingFeature))
            .Toggle("No limit to one pour", $"A pour, sowing or stocking adds all its worth gives, not {InnerWorldFeature.PourCap:0} at most. Each phase, plants and herds still stop at 100.",
                () => S.InnerNoPourCap,
                on => HeavenDefierMod.Set(() => S.InnerNoPourCap = on, $"No limit to one pour {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(InnerWorldFeature.NoCapFeature))
            .Toggle("Shape a people freely", $"Shaping a first people costs no years of life and can be done again at once. It still needs {Realm(MajorRealm.GoldenImmortal)}; the game's message still names the years.",
                () => S.InnerFreeShaping,
                on => HeavenDefierMod.Set(() => S.InnerFreeShaping = on, $"Shape a people freely {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(InnerWorldFeature.ShapingFeature));
    }

    private static string[] Paces(double[] steps) =>
        steps.Select(s => $"{s:0}×{(s == 1 ? "  (the game's pace)" : "")}").ToArray();

    private static string Realm(MajorRealm r) => Realms.Get(r).Name;

    private static string Summary(Character c)
    {
        InnerWorldState? iw = c.InnerWorld;
        string who = Target.IsPlayer ? "You have" : $"{c.FullName} has";
        if (iw == null)
        {
            string? why = InnerWorld.CannotOpen(c);
            return $"{who} no inner world. " + (why != null ? $"The game's way: {why}" : $"The game lets {Target.They} open one now, on the Character tab.");
        }

        var sb = new StringBuilder();
        sb.Append($"The {iw.Name}, opened in {iw.Opened}. Level {InnerWorld.Level(c)} of {InnerWorld.MaxLevel}, ");
        sb.Append($"{iw.Lands.Count} of {InnerWorld.LandsOf(c)} lands laid out, {InnerWorld.People(iw):N0} people, ");
        sb.Append($"{InnerWorld.Residents(Game.World!, c).Count} of {InnerWorld.Capacity(c)} living inside");
        sb.Append(iw.Stores.Count > 0 ? $", {iw.Stores.Sum(s => s.Count)} materials ripe.\n" : ".\n");
        sb.Append(InnerWorld.Describe(c)).Append(".\n");
        sb.Append(InnerWorld.EraOutlook(iw));
        long veins = iw.Lands.Sum(InnerWorld.VeinYield);
        if (veins > 0)
            sb.Append($" Its veins yield about {veins:N0} spirit stones a year.");
        if (iw.LastDisaster != null)
            sb.Append($" Last disaster: {iw.LastDisaster}.");
        return sb.ToString();
    }

    private static IReadOnlyList<Meter> WorldMeters(InnerWorldState iw)
    {
        double balance = InnerWorld.Balance(iw);
        return new List<Meter>
        {
            new("Era", iw.Era - Math.Floor(iw.Era), 1, $"{iw.Era:0.00}"),
            new("Balance", balance * 100, 100, $"{balance:P0}"),
            new("Devotion", iw.Devotion, 100, $"{iw.Devotion:0} of 100"),
            new("Growth", Math.Min(iw.Growth, InnerWorld.GrowthSteps[^1]), InnerWorld.GrowthSteps[^1], $"{InnerWorld.GrowthLevel(iw)} of {InnerWorld.GrowthSteps.Length}"),
            new("Land qi", InnerWorld.LandQi(iw), Math.Max(1, iw.Lands.Count == 0 ? 1 : iw.Lands.Average(l => InnerWorld.QiCap(iw, l))), $"{InnerWorld.LandQi(iw):0} on average"),
            new("People", InnerWorld.People(iw), Math.Max(1, iw.Lands.Sum(l => InnerWorld.PeopleCap(iw, l))), $"{InnerWorld.People(iw):N0}"),
        };
    }

    /// <summary>The full land accounts are long (a paragraph per land), so they show only on request.</summary>
    private static bool showLands;

    private static string Lands(InnerWorldState iw)
    {
        if (iw.Lands.Count == 0)
            return "";
        var sb = new StringBuilder();
        foreach (WorldLand land in iw.Lands)
        {
            if (sb.Length > 0)
                sb.Append("\n\n");
            sb.Append($"{land.Name}, {InnerWorld.TerrainName(land.Terrain)}: ");
            sb.Append(InnerWorld.DescribeLand(iw, land)).Append('.');
        }
        return sb.ToString();
    }

    /// <summary>Runs a one-shot edit on the character the pages edit, then redraws the game.</summary>
    private static void OnTarget(Action<World, Character> action, bool needsWorld = true)
    {
        if (Target.Current is not { } c || Game.World is not { } w)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return;
        }
        if (needsWorld && c.InnerWorld == null)
        {
            Ui.Toast($"{(Target.IsPlayer ? "You have" : $"{c.FullName} has")} no inner world. Open one first.", ToastKind.Warning);
            return;
        }
        action(w, c);
        Game.RefreshScreen();
    }
}
