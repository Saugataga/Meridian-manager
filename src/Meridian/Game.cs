using System.Reflection;
using System.Runtime.CompilerServices;
using Cultivation.Sim.Characters;
using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using SandboxCultivation;

namespace Meridian;

/// <summary>Convenient, null-safe access to the running game's state.</summary>
public static class Game
{
    /// <summary>The game's version, e.g. "0.13.70". Available from <see cref="Events.GameReady"/>.</summary>
    public static string Version { get; internal set; } = "unknown";

    /// <summary>True once the main screen is ready.</summary>
    public static bool IsReady { get; internal set; }

    /// <summary>The loaded world, or null on the menus.</summary>
    public static World? World => GameSession.World;

    /// <summary>The player's character, or null when no journey is loaded.</summary>
    public static Character? Player => GameSession.World?.Player;

    /// <summary>The game's root node (SandboxCultivation.Main).</summary>
    public static Node? Root => SandboxCultivation.Main.Instance;

    private static bool refreshQueued;
    private static bool refreshBroken;
    private static FieldInfo? screenField;

    /// <summary>
    /// Redraws the game's main screen so changes made by mods show at once (the game itself only
    /// redraws after its own actions). Cheap to call often: calls in one frame are merged.
    /// Meridian's page controls call this automatically after every change.
    /// </summary>
    public static void RefreshScreen()
    {
        if (refreshQueued || refreshBroken || !IsReady)
            return;
        refreshQueued = true;
        Callable.From(() =>
        {
            refreshQueued = false;
            try
            {
                RefreshCore();
            }
            catch (Exception e)
            {
                refreshBroken = true; // don't retry every frame; changes still apply, they just show later
                Log.Warn($"Could not refresh the game screen (changes will show after the game's next update): {e.Message}");
            }
        }).CallDeferred();
    }

    /// <summary>
    /// Since 0.14.16 the game has two game screens, the Classic UI (SandboxCultivation.Classic, the
    /// default) and the new look (SandboxCultivation.Ui); both are an IHub.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RefreshCore()
    {
        if (World == null || Root == null)
            return;
        screenField ??= AccessTools.Field(typeof(SandboxCultivation.Main), "currentScreen")
            ?? throw new MissingFieldException("Main.currentScreen");
        if (screenField.GetValue(Root) is IHub screen && screen is GodotObject o && GodotObject.IsInstanceValid(o))
            screen.Refresh();
    }

    internal static void CaptureVersion()
    {
        try
        {
            Version = ProjectSettings.GetSetting("application/config/version").AsString();
        }
        catch (Exception e)
        {
            Log.Warn($"Could not read the game version: {e.Message}");
        }
    }
}
