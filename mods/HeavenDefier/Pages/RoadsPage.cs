using Cultivation.Sim.Characters;
using Cultivation.Sim.Cultivation;
using Cultivation.Sim.Systems;
using Cultivation.Sim.Worlds;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class RoadsPage : IPage
{
    public int Order => 22;
    public string Id => "meridian.heavendefier.roads";
    public string Title => "Roads";
    public string Subtitle => "Past Golden Immortal: the three bodies as one, and world cultivation.";

    private static Settings S => HeavenDefierMod.Settings;

    private static readonly string Defiance = RoadsFeature.DefianceName;
    private static readonly string Faith = RoadsFeature.FaithName;

    public void Build(PageBuilder page)
    {
        page.Section("Both roads", "A setting: it holds for every journey until you change it. It helps your own character only.")
            .Toggle("Walk both roads",
                $"Be one of the three bodies made one and a world's keeper at once. Stepping past Golden Immortal on one road takes the other too, if you stand ready for it. " +
                "The two share one realm, so the realm climbs by your qi or by your world, whichever is further. Breakthroughs are made as one who defies: three trials, and Heaven's Jealousy rises. " +
                "Heaven still tests your world every 500 years. Switch it off and a realm held on both stands on the world alone, and gathers no qi.",
                () => S.WalkBothRoads,
                on => HeavenDefierMod.Set(() => S.WalkBothRoads = on, $"Walk both roads {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(RoadsFeature.BothFeature));

        page.Section(() => Target.IsPlayer ? "Your road" : "Their road").RequiresJourney()
            .Text(() => Target.Current is { } c ? $"{Target.Describe(c)}: {RoadsFeature.Walking(c)}" : "Continue or load a journey to see the roads.")
            .Text(() => Target.Current is { } c ? OnTheRoad(c) : "");

        page.Section($"{Defiance} (Defiance)",
                "Qi, Body and Soul each full at the peak of Golden Immortal; the breakthrough makes them one path. " +
                "Three as One, Unfettered, Limitless, Transcendent. It fights far above its realm; every tribulation is three trials, Heaven's Jealousy sends hunters, and the heavens reckon every 500 years.")
            .RequiresJourney()
            .Text(() => Target.Current is { } c ? DefianceLine(c) : "")
            .Meters(() => Target.Current is { } c && !c.IsUnited
                ? Cultivation.Sim.Cultivation.Faith.DefianceGate(c).Select(Step).ToList()
                : Array.Empty<Meter>(), columns: 3, emptyText: "");

        page.Section($"{Faith} (Faith)",
                "Any one path full at the peak of Golden Immortal, the inner world grown to level 10 and a thousand mortals living in it. " +
                "World Bearer, World Emperor, World Sovereign, Dao Ancestor. The realm stands on the world's land, laws, people and eras; heaven's tribulations strike the world. Tend the world itself on the World Cultivation page.")
            .RequiresJourney()
            .Text(() => Target.Current is { } c ? FaithLine(c) : "")
            .Meters(() => Target.Current is not { } c ? Array.Empty<Meter>()
                : c.Faithful
                    ? Cultivation.Sim.Cultivation.Faith.Measures(c).Select(m => new Meter(m.Name, m.Now, Math.Max(1e-9, m.Need), $"{Num(m.Now)} of {Num(m.Need)} {m.Unit}")).ToList()
                    : Cultivation.Sim.Cultivation.Faith.Gate(c).Select(Step).ToList(),
                columns: 3, emptyText: "");

        page.Section("Take a road", "The game's own steps, so chronicle, methods and the rest follow as they would. No roll, no tribulation.").RequiresJourney()
            .ChoiceAction("Choose the road ahead", "Which road the breakthrough past Golden Immortal takes, as the game's own fork sets it. It can be changed until a road is walked.",
                new[] { $"{Defiance}", $"{Faith}" }, "Choose",
                i => OnTarget((w, c) =>
                {
                    if (c.IsUnited || c.Faithful)
                    {
                        Ui.Toast("Already past the fork: the road walked is fixed.", ToastKind.Warning);
                        return;
                    }
                    Cultivation.Sim.Cultivation.Faith.ChooseRoad(w, c, i == 0 ? Road.Defiance : Road.Faith);
                    Ui.Toast($"{c.FullName} is set on {(i == 0 ? Defiance : Faith).ToLowerInvariant()}.", ToastKind.Success);
                }))
            .ChoiceAction("Step onto a road", "From the peak of Golden Immortal, break through onto the road now. What the road asks still holds: " +
                    "the three full and a concept forged into a dao of one's own, or the world grown and peopled.",
                new[] { $"{Defiance}", $"{Faith}" }, "Break through",
                i => OnTarget((w, c) => Report(RoadsFeature.TakeRoad(w, c, i == 0 ? Road.Defiance : Road.Faith))))
            .Unavailable(Hooks.Why(CultivationFeature.AdvanceFeature))
            .Button("Next realm on the road", "Breaks into the next realm of the road walked: no roll, no tribulation. A realm that stands on the world climbs even if the world is not yet whole; its stage then follows the world.", "Break through",
                () => OnTarget((w, c) => Report(RoadsFeature.NextRealm(w, c))))
            .Unavailable(Hooks.Why(CultivationFeature.AdvanceFeature));

        page.Section("Take up the other road", "For one already past the fork. The three cannot be parted again once made one: the game keeps no Qi, Body or Soul apart after the uniting, so a road can be added, never left.").RequiresJourney()
            .Button($"Take up {Faith.ToLowerInvariant()}", "For one of the three bodies made one: the game's own step to World Bearer, keeping the realm. Needs an inner world (World Cultivation page). " +
                    "Without the switch above, or for anyone but you, the realm then stands on the world alone.", "Take up",
                () => OnTarget((w, c) => Report(RoadsFeature.BeginKeeping(w, c))))
            .Button($"Take up {Defiance.ToLowerInvariant()}", "For a world's keeper: Qi, Body and Soul made one by the game's own uniting, keeping the realm the world carried you to. " +
                    "Each of the three must stand full at the peak of Golden Immortal first (Three Bodies page). Heaven's Jealousy rises and the reckoning begins.", "Unite",
                () => OnTarget((w, c) => Report(ThreeBodiesFeature.UniteNow(w, c))));
    }

    private static Meter Step(Cultivation.Sim.Cultivation.Faith.GateStep s) =>
        new(s.Name, Math.Min(s.Now, s.Need), Math.Max(1e-9, s.Need), s.Value);

    private static string Num(double v) => v >= 1000 ? v.ToString("N0") : v.ToString("0.#");

    private static string OnTheRoad(Character c)
    {
        if (c.IsUnited && c.Faithful)
            return S.WalkBothRoads && Target.IsPlayer
                ? "The realm climbs by qi or by the world, whichever is further."
                : "The realm stands on the world alone and gathers no qi" + (Target.IsPlayer ? ": turn on Walk both roads to let qi count too." : ".");
        return "";
    }

    private static string DefianceLine(Character c)
    {
        if (!c.IsUnited)
            return Cultivation.Sim.Cultivation.Defiance.Ready(c)
                ? "The three stand full at the peak: ready."
                : "Each of the three, to the peak of Golden Immortal, full:";
        string text = $"Walked. Heaven's Jealousy {HeavensJealousy.Level(c)} of 5.";
        if (Game.World is { } w)
        {
            (int years, _) = Cultivation.Sim.Cultivation.Defiance.UntilReckoning(w, c);
            text += $" The reckoning comes in {years} years.";
        }
        if (!Realms.IsMax(c.Cultivation.Realm))
            text += $" A dao of one's own: {ForgedDaos.Count(c)} concepts forged, {ForgedDaos.Needed(c.Cultivation.Realm + 1)} asked before {Realms.NameOn(c.Cultivation.Realm + 1, CultivationPath.United)}.";
        return text;
    }

    private static string FaithLine(Character c)
    {
        if (!c.Faithful)
            return Cultivation.Sim.Cultivation.Faith.Ready(c) ? "The world stands ready." : "To bear a world:";
        string text = "Walked. The realm's stage waits on the lowest of the four.";
        if (Game.World is { } w)
        {
            text += " " + Cultivation.Sim.Cultivation.Faith.NextStep(w, c);
            (int years, _) = Cultivation.Sim.Cultivation.Faith.UntilTribulation(w, c);
            if (c.InnerWorld is { NextTribulation: > 0 })
                text += $" Heaven tests the world in {years} years.";
        }
        return text;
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
