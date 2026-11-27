using Cultivation.Sim.Characters;
using Cultivation.Sim.Professions;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

internal sealed class ArtsPage : IPage
{
    public int Order => 40;
    public string Id => "meridian.heavendefier.arts";
    public string Title => "Arts";
    public string Subtitle => "The moves you temper into arts.";

    private static Settings S => HeavenDefierMod.Settings;
    private static Character? Player => Game.Player;

    public void Build(PageBuilder page)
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
}
