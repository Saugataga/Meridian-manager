using System.Collections.Concurrent;
using System.Reflection;
using Cultivation.Sim.Combat;
using Cultivation.Sim.Minigames;
using Godot;
using SandboxCultivation;

namespace HeavenDefier;

/// <summary>
/// The game screen and what is open on it, in either of the game's looks. Since 0.14.16 the game
/// has two copies of its screens: the Classic UI (SandboxCultivation.Classic, the default) and the
/// new look (SandboxCultivation.Ui), switched in Settings at any time. Both keep the same private
/// members (GameScreen.overlay, CombatOverlay.session, MinigameOverlay.game, Render, AfterAction),
/// so they are read by name from whichever class is on screen.
/// </summary>
internal static class GameScreens
{
    private static readonly ConcurrentDictionary<(Type, string), FieldInfo?> fields = new();
    private static readonly ConcurrentDictionary<(Type, string), MethodInfo?> methods = new();

    /// <summary>The game screen of a loaded journey (either look), or null on the menus.</summary>
    public static Control? Current()
    {
        Control? screen = Main.Instance?.Screen;
        return screen is IHub && GodotObject.IsInstanceValid(screen) ? screen : null;
    }

    /// <summary>What is open over the game screen (a fight, an event, a minigame...), or null.</summary>
    public static Control? Overlay(Control screen) =>
        Field(screen.GetType(), "overlay")?.GetValue(screen) is Control o && GodotObject.IsInstanceValid(o) ? o : null;

    /// <summary>The battle screen open over the game screen, or null.</summary>
    public static Control? CombatOverlay() =>
        Current() is { } screen && Overlay(screen) is { } o && o.GetType().Name == "CombatOverlay" ? o : null;

    /// <summary>The fight a battle screen shows.</summary>
    public static CombatSession? Session(Control combatOverlay) =>
        Field(combatOverlay.GetType(), "session")?.GetValue(combatOverlay) as CombatSession;

    /// <summary>The game a minigame screen plays.</summary>
    public static Minigame? Game(object minigameOverlay) =>
        Field(minigameOverlay.GetType(), "game")?.GetValue(minigameOverlay) as Minigame;

    /// <summary>True when the members read here are found in both looks.</summary>
    public static bool Check(out string? problem)
    {
        foreach (string look in new[] { "SandboxCultivation.Classic", "SandboxCultivation.Ui" })
        {
            Assembly game = typeof(Main).Assembly;
            Type? screen = game.GetType($"{look}.GameScreen");
            Type? combat = game.GetType($"{look}.Overlays.CombatOverlay");
            Type? minigame = game.GetType($"{look}.Overlays.MinigameOverlay");
            problem = screen == null || Field(screen, "overlay") == null ? $"{look}.GameScreen.overlay"
                : combat == null || Field(combat, "session") == null ? $"{look}.Overlays.CombatOverlay.session"
                : Method(combat, "Render") == null ? $"{look}.Overlays.CombatOverlay.Render"
                : Method(screen, "AfterAction") == null ? $"{look}.GameScreen.AfterAction"
                : minigame == null || Field(minigame, "game") == null ? $"{look}.Overlays.MinigameOverlay.game"
                : null;
            if (problem != null)
                return false;
        }
        problem = null;
        return true;
    }

    /// <summary>The minigame screens of both looks, whose Render the minigame switches hook.</summary>
    public static IEnumerable<string> MinigameRenders() => new[]
    {
        "SandboxCultivation.Classic.Overlays.MinigameOverlay:Render",
        "SandboxCultivation.Ui.Overlays.MinigameOverlay:Render",
    };

    /// <summary>Calls a screen's own parameterless method (Render, AfterAction).</summary>
    public static void Call(Control target, string method) => Method(target.GetType(), method)?.Invoke(target, null);

    private static FieldInfo? Field(Type type, string name) =>
        fields.GetOrAdd((type, name), k => HarmonyLib.AccessTools.Field(k.Item1, k.Item2));

    private static MethodInfo? Method(Type type, string name) =>
        methods.GetOrAdd((type, name), k => HarmonyLib.AccessTools.Method(k.Item1, k.Item2, Type.EmptyTypes));
}
