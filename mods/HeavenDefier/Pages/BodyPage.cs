using Cultivation.Sim.Bodies;
using Cultivation.Sim.Characters;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class BodyPage : IPage
{
    public int Order => 15;
    public string Id => "meridian.heavendefier.body";
    public string Title => "Body";
    public string Subtitle => "Life, wounds and years.";

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("Protection", "Settings: they hold for every journey until you change them. Only your own character is protected.")
            .Toggle("Undying", "You cannot die: not in battle, not to lightning, curses or old age. A fight you lose is still lost, but the victor spares you, a failed tribulation scorches without killing, and a soul that tries to take your body is destroyed. Where death should have come, you are left just whole enough to live.",
                () => S.Undying,
                on => HeavenDefierMod.Set(() => S.Undying = on, $"Undying {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(SurvivalFeature.UndyingFeature))
            .Toggle("Unharmed", "No wound reaches you: no cut, broken bone, lost limb, bleeding or harm to your soul, and no affliction takes hold. Some blows drain blood directly; it is restored as each round of a fight ends.",
                () => S.Unharmed,
                on => HeavenDefierMod.Set(() => S.Unharmed = on, $"Unharmed {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(SurvivalFeature.UnharmedFeature))
            .Toggle("Ageless", "Your years never run out. You still grow older, and the count may pass your lifespan; nothing comes of it.",
                () => S.Ageless,
                on => HeavenDefierMod.Set(() => S.Ageless = on, $"Ageless {(on ? "on" : "off")}"))
            .Unavailable(Hooks.Why(SurvivalFeature.AgelessFeature));

        page.Section("Mend").RequiresJourney()
            .Text(() => Target.Current is { } c ? $"For {Target.Describe(c)}." : "")
            .Button("Heal fully", "Every wound closed and the soul made whole. Lost limbs grow back as raw flesh, as the game rules; a part born missing stays missing.", "Heal",
                () => OnTarget(c =>
                {
                    SurvivalFeature.HealFully(c);
                    Ui.Toast($"{c.FullName} is whole again.", ToastKind.Success);
                }))
            .Button("Clear afflictions", "Poison, cold qi, cracked meridians, soul scars, heart demons: all of them gone.", "Clear",
                () => OnTarget(c =>
                {
                    int n = SurvivalFeature.ClearAfflictions(c);
                    Ui.Toast(n == 0 ? $"{c.FullName} has no afflictions." : $"Cleared {n} affliction(s).", ToastKind.Success);
                }))
            .Text(() => Target.Current is { } c ? Condition(c) : "");

        page.Section("Lifespan").RequiresJourney()
            .Text(() => Target.Current is { } c && Game.World is { } w ? Years(c, c.AgeYears(w.Date)) : "")
            .Number("Extra years", "Years added to the lifespan the realm and body give. The game uses the same count for longevity pills and for years a rite takes away.", -100_000, 1_000_000,
                () => Target.Current?.BonusLifespan ?? 0,
                v => { if (Target.Current is { } c) c.BonusLifespan = (int)v; },
                ("+100", 100), ("+1,000", 1000));
    }

    private static string Condition(Character c)
    {
        Body b = c.Body;
        string afflictions = c.Afflictions.Count == 0
            ? "no afflictions"
            : string.Join(", ", c.Afflictions.Select(a => $"{Afflictions.Name(a.Kind).ToLowerInvariant()} {a.Severity:0}"));
        int lost = b.LostParts.Count();
        return $"Body {b.OverallHealth:0}%, soul {b.SpiritualHealth:0}%, blood {b.Blood:0}" +
               (lost > 0 ? $", {lost} part(s) lost" : "") + $"; {afflictions}.";
    }

    private static string Years(Character c, int age)
    {
        int left = c.Lifespan - age;
        return $"{c.FullName} is {age}, of a lifespan of {c.Lifespan} years: " +
               (left > 0 ? $"{left} remain." : $"{-left} past it.");
    }

    /// <summary>Runs a one-shot action on the character the pages edit, then redraws the game.</summary>
    private static void OnTarget(Action<Character> action)
    {
        if (Target.Current is { } c)
        {
            action(c);
            Game.RefreshScreen();
        }
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }
}
