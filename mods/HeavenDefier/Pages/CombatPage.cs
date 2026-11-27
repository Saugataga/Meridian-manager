using Cultivation.Sim.Combat;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class CombatPage : IPage
{
    public int Order => 45;
    public string Id => "meridian.heavendefier.combat";
    public string Title => "Combat";
    public string Subtitle => "Battles, blows and spoils.";

    private static readonly double[] DealtSteps = { 1, 2, 3, 5, 10, 100 };
    private static readonly double[] TakenSteps = { 1, 0.5, 0.25, 0.1, 0 };
    private static readonly string[] TakenNames = { "1×  (the game's)", "Half", "A quarter", "A tenth", "None" };
    private static readonly double[] SpeedSteps = { 1, 1.5, 2, 3, 5, 10 };
    private static readonly double[] StoneSteps = { 1, 2, 5, 10 };

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("In battle", "Settings: they hold for every journey until you change them. They help your own character only; fights between others are left alone.")
            .Choice("Damage you deal", "Multiplies the force of your blows, arts, counters and domain in battle. Soul strikes keep their own measure.",
                Steps(DealtSteps),
                () => Math.Max(0, Array.IndexOf(DealtSteps, S.CombatDamageDealt)),
                i => { S.CombatDamageDealt = DealtSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(CombatFeature.DealtFeature))
            .Choice("Damage you take", "Scales the force of what your foes land on you in battle. Soul strikes keep their own measure. For no wound at all, in battle or out, use Unharmed on the Body page.",
                TakenNames,
                () => Math.Max(0, Array.IndexOf(TakenSteps, S.CombatDamageTaken)),
                i => { S.CombatDamageTaken = TakenSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(CombatFeature.TakenFeature))
            .Choice("Speed", "The quickest act first each round, so from 5× you nearly always lead; guards and barriers still take hold before any blow, as the game rules. Speed also makes you harder to hit and quicker to get away.",
                Steps(SpeedSteps),
                () => Math.Max(0, Array.IndexOf(SpeedSteps, S.CombatSpeed)),
                i => { S.CombatSpeed = SpeedSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(CombatFeature.SpeedFeature))
            .Toggle("Endless qi", "Your combat qi and divine sense are full again before each of your actions and as each round ends. Arts, domains and quick actions cost you nothing in the end.",
                () => S.CombatEndlessQi,
                on => HeavenDefierMod.Set(() => S.CombatEndlessQi = on, $"Endless qi {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.QiFeature))
            .Toggle("No cooldowns", "Soul arts and your natal treasure are ready every round, quick actions come as often as you like, and a domain or a dao perfection can be called again once the last has faded.",
                () => S.CombatNoCooldowns,
                on => HeavenDefierMod.Set(() => S.CombatNoCooldowns = on, $"No cooldowns {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.CooldownFeature))
            .Toggle("Never miss", "Your strikes always find their mark. A foe's afterimage, phantom, whirling staff or deflection can still turn one aside.",
                () => S.CombatNeverMiss,
                on => HeavenDefierMod.Set(() => S.CombatNeverMiss = on, $"Never miss {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.HitFeature))
            .Toggle("Sure escape", "When you flee, you get away. A stun or a faltering step can still keep you from acting that round.",
                () => S.CombatSureEscape,
                on => HeavenDefierMod.Set(() => S.CombatSureEscape = on, $"Sure escape {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.EscapeFeature))
            .Toggle("No escape for foes", "Foes who run from you, on their legs, by an art or a talisman, are pulled back into the fight. A spirit carried off in its broken vessel stays gone.",
                () => S.CombatFoesCannotFlee,
                on => HeavenDefierMod.Set(() => S.CombatFoesCannotFlee = on, $"No escape for foes {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.NoFlightFeature))
            .Toggle("Epiphany every fight", "As the first round of each fight ends, enlightenment comes to you: blows half again as hard for three rounds, insight into the dao of your art, and weapon intent. Once a fight, and never in a spar, as the game rules.",
                () => S.CombatEpiphany,
                on => HeavenDefierMod.Set(() => S.CombatEpiphany = on, $"Epiphany every fight {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.EpiphanyFeature));

        page.Section("Spoils", "What you take from those you beat.")
            .Toggle("Rob them bare", "Robbing a beaten foe takes everything they carry and every spirit stone, as killing them would, instead of half their stones and their two finest things.",
                () => S.CombatFullPlunder,
                on => HeavenDefierMod.Set(() => S.CombatFullPlunder = on, $"Rob them bare {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.PlunderFeature))
            .Choice("Spirit stones taken", "Multiplies the spirit stones you take from the beaten, robbed or slain. The extra comes from nowhere; they lose only what they carried.",
                Steps(StoneSteps),
                () => Math.Max(0, Array.IndexOf(StoneSteps, S.CombatStones)),
                i => { S.CombatStones = StoneSteps[i]; HeavenDefierMod.Save(); })
            .Unavailable(Hooks.Why(CombatFeature.StonesFeature));

        page.Section("Fights you do not see")
            .Toggle("Win unseen fights", "Some fights are settled without the battle screen: a formal duel that comes due, a foe who finds you while time passes. You win every one, your foes beaten down before a blow lands. What becomes of them is then decided as the game decides it in such fights.",
                () => S.CombatWinUnseen,
                on => HeavenDefierMod.Set(() => S.CombatWinUnseen = on, $"Win unseen fights {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(CombatFeature.UnseenFeature));

        SectionBuilder live = page.Section("The fight at hand", "Comes alive while you are on the battle screen.").RequiresJourney()
            .Text(() => CombatFeature.LiveFight() is { } s ? Status(s) : "You are not in a fight.")
            .Meters(() => CombatFeature.LiveFight() is { } s ? Readout(s) : Array.Empty<Meter>(), columns: 2, emptyText: "");

        string? why = Hooks.Why(CombatFeature.LiveFeature);
        LiveButton(page, live, why, "End the fight", "Every foe still standing is beaten down and the fight ends as your victory. Choose their fate on the battle screen as usual. In a spar, they concede the bout.", "Win",
            s =>
            {
                int n = CombatFeature.DefeatFoes(s, $"A will from beyond the heavens presses down, and {Game.Player!.FullName}'s foes fall.");
                Ui.Toast(n == 0 ? "No foe is left standing." : s.Over ? $"Victory: {n} foe(s) beaten." : $"{n} foe(s) beaten, but the fight goes on.", ToastKind.Success);
            });
        LiveButton(page, live, why, "Restore yourself", "Body mended as Heal fully does, combat qi and divine sense full, and stuns, seals and bindings shaken off.", "Restore",
            s =>
            {
                CombatFeature.Restore(CombatFeature.PlayerIn(s)!);
                Ui.Toast("You stand whole, your qi brimming.", ToastKind.Success);
            });
        LiveButton(page, live, why, "Refill qi", "Combat qi and divine sense filled to the brim.", "Refill",
            s =>
            {
                CombatFeature.RefillQi(CombatFeature.PlayerIn(s)!);
                Ui.Toast("Your qi is full.", ToastKind.Success);
            });
    }

    private static string[] Steps(double[] steps) =>
        steps.Select(s => $"{s:0.##}×{(s == 1 ? "  (the game's)" : "")}").ToArray();

    /// <summary>
    /// A button that acts on the fight on the battle screen: enabled only while there is one, and
    /// the battle screen is redrawn after it so the change shows at once.
    /// </summary>
    private static void LiveButton(PageBuilder page, SectionBuilder section, string? why, string title, string description, string buttonText, Action<CombatSession> action)
    {
        var button = new Godot.Button { Text = buttonText, FocusMode = Godot.Control.FocusModeEnum.None, Disabled = true };
        button.Pressed += () =>
        {
            if (CombatFeature.LiveFight() is not { } s)
            {
                Ui.Toast("You are not in a fight.", ToastKind.Warning);
                return;
            }
            try
            {
                action(s);
                CombatFeature.RedrawFight();
                Game.RefreshScreen();
            }
            catch (Exception e)
            {
                HeavenDefierMod.Instance.Log.Error($"'{title}' failed", e);
                Ui.Toast($"{title} failed: {e.Message}", ToastKind.Error);
            }
        };
        section.Row(title, description, button).Unavailable(why);
        page.OnRefresh(() => button.Disabled = why != null || CombatFeature.LiveFight() == null);
    }

    private static string Status(CombatSession s)
    {
        Combatant? me = CombatFeature.PlayerIn(s);
        int standing = me == null ? 0 : s.Fighters.Count(f => f.Side != me.Side && !f.Out);
        return $"Round {s.Round}{(s.Spar ? ", a spar" : "")}: {standing} foe(s) standing.";
    }

    private static IReadOnlyList<Meter> Readout(CombatSession s)
    {
        if (CombatFeature.PlayerIn(s) is not { } me)
            return Array.Empty<Meter>();
        var meters = new List<Meter>
        {
            new("Your qi", me.Qi, Math.Max(1, me.MaxQi), $"{me.Qi:N0} / {me.MaxQi:N0}"),
            new("Your blood", me.C.Body.Blood, 100, $"{me.C.Body.Blood:0}, body {me.C.Body.OverallHealth:0}%"),
        };
        if (me.MaxSense > 0)
            meters.Add(new("Your divine sense", me.Sense, me.MaxSense, $"{me.Sense:N0} / {me.MaxSense:N0}"));
        foreach (Combatant f in s.Fighters.Where(f => f.Side != me.Side))
        {
            string state = f.Fled ? ", fled" : f.Surrendered ? ", yielded" : f.Down ? ", down" : "";
            meters.Add(new(f.C.FullName, f.C.Body.OverallHealth, 100,
                $"{f.C.RealmTitle}: body {f.C.Body.OverallHealth:0}%, blood {f.C.Body.Blood:0}{state}"));
        }
        return meters;
    }
}
