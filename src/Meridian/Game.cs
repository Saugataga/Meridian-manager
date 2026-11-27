using Cultivation.Sim.Characters;
using Cultivation.Sim.Worlds;
using Godot;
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
