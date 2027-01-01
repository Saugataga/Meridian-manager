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

    /// <summary>The looks this game version has (Classic since 0.14.16, the new look since 0.14.15).</summary>
    private static IEnumerable<string> Looks() =>
        new[] { "SandboxCultivation.Classic", "SandboxCultivation.Ui" }
            .Where(look => typeof(Main).Assembly.GetType($"{look}.GameScreen") != null);

    /// <summary>
    /// True when every look the game has keeps the members read here. A look the game no longer
    /// ships is skipped, so dropping one doesn't cost the switches in the other; none at all fails.
    /// </summary>
    public static bool Check(out string? problem)
    {
        Assembly game = typeof(Main).Assembly;
        problem = "SandboxCultivation.Classic.GameScreen (no game screen of either look)";
        foreach (string look in Looks())
        {
            Type screen = game.GetType($"{look}.GameScreen")!;
            Type? combat = game.GetType($"{look}.Overlays.CombatOverlay");
            Type? minigame = game.GetType($"{look}.Overlays.MinigameOverlay");
            problem = Field(screen, "overlay") == null ? $"{look}.GameScreen.overlay"
                : combat == null || Field(combat, "session") == null ? $"{look}.Overlays.CombatOverlay.session"
                : Method(combat, "Render") == null ? $"{look}.Overlays.CombatOverlay.Render"
                : Method(screen, "AfterAction") == null ? $"{look}.GameScreen.AfterAction"
                : minigame == null || Field(minigame, "game") == null ? $"{look}.Overlays.MinigameOverlay.game"
                : null;
            if (problem != null)
                return false;
        }
        return problem == null;
    }

    /// <summary>The minigame screen of each look the game has, whose Render the minigame switches hook.</summary>
    public static IEnumerable<string> MinigameRenders() =>
        Looks().Select(look => $"{look}.Overlays.MinigameOverlay:Render").ToList();

    /// <summary>Calls a screen's own parameterless method (Render, AfterAction).</summary>
    public static void Call(Control target, string method) => Method(target.GetType(), method)?.Invoke(target, null);

    private static FieldInfo? Field(Type type, string name) =>
        fields.GetOrAdd((type, name), k => HarmonyLib.AccessTools.Field(k.Item1, k.Item2));

    private static MethodInfo? Method(Type type, string name) =>
        methods.GetOrAdd((type, name), k => HarmonyLib.AccessTools.Method(k.Item1, k.Item2, Type.EmptyTypes));
}
