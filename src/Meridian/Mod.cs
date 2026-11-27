using HarmonyLib;

namespace Meridian;

/// <summary>
/// Base class for every Meridian mod. Put exactly one subclass in your mod's assembly.
///
/// Lifecycle:
///   <see cref="OnLoad"/>      - right at game start, before any game code runs. Apply Harmony patches
///                               here. Godot's scene tree does not exist yet: no nodes, no windows.
///   <see cref="OnGameReady"/> - once the game's main screen is ready (main thread). Safe for
///                               anything Godot: windows, nodes, timers.
///
/// An exception in either one disables only this mod (its patches are removed) and is logged.
/// </summary>
public abstract class Mod
{
    /// <summary>This mod's manifest.json.</summary>
    public ModManifest Manifest { get; internal set; } = null!;

    /// <summary>Log that tags lines with this mod's id.</summary>
    public ModLog Log { get; internal set; } = null!;

    /// <summary>A Harmony instance owned by this mod, using the mod id. Meridian unpatches it if the mod fails.</summary>
    public Harmony Harmony { get; internal set; } = null!;

    /// <summary>This mod's folder (Meridian/mods/&lt;folder&gt;).</summary>
    public string Directory { get; internal set; } = "";

    public virtual void OnLoad() { }

    public virtual void OnGameReady() { }
}
