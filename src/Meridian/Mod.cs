using HarmonyLib;
using Meridian.Config;

namespace Meridian;

/// <summary>
/// Base class for every Meridian mod. Put exactly one subclass in your mod's assembly.
///
/// Lifecycle:
///   <see cref="OnLoad"/>      - right at game start, before any game code runs. Apply Harmony patches,
///                               register UI pages (<see cref="UI.Ui.AddPage"/>) and hotkeys here.
///                               Godot's scene tree does not exist yet: no nodes, no windows.
///   <see cref="OnGameReady"/> - once the game's main screen is ready (main thread). Safe for
///                               anything Godot.
///   <see cref="OnLoaded"/>    - a world became the current journey; its <see cref="ModData"/> is ready.
///   <see cref="OnSaving"/>    - the game is about to save a world; put state into <see cref="ModData"/>.
///
/// An exception in either one disables only this mod (its patches are removed) and is logged.
///
/// Note: mods are plain .NET assemblies, not Godot projects, so do not subclass Godot nodes to
/// override _Process/_Input (those overrides need Godot's source generators). Use
/// <see cref="Events.Frame"/>, signals and <see cref="Hotkeys"/> instead.
/// </summary>
public abstract class Mod
{
    private object? config;

    /// <summary>This mod's manifest.json.</summary>
    public ModManifest Manifest { get; internal set; } = null!;

    /// <summary>Log that tags lines with this mod's id.</summary>
    public ModLog Log { get; internal set; } = null!;

    /// <summary>A Harmony instance owned by this mod, using the mod id. Meridian unpatches it if the mod fails.</summary>
    public Harmony Harmony { get; internal set; } = null!;

    /// <summary>This mod's folder (Meridian/mods/&lt;folder&gt;).</summary>
    public string Directory { get; internal set; } = "";

    /// <summary>Where <see cref="Config{T}"/> lives: Meridian/config/&lt;mod id&gt;.json.</summary>
    public string ConfigPath => Path.Combine(MeridianPaths.ConfigDir, Manifest.Id + ".json");

    /// <summary>
    /// This mod's settings object, loaded on first use (defaults if the file is missing) and cached.
    /// Change its properties, then call <see cref="SaveConfig"/>.
    /// </summary>
    public T Config<T>() where T : class, new()
    {
        if (config is T typed)
            return typed;
        typed = JsonFile.Load<T>(ConfigPath);
        config = typed;
        return typed;
    }

    public void SaveConfig()
    {
        if (config != null)
            JsonFile.Save(ConfigPath, config);
    }

    /// <summary>This mod's per-save data (see <see cref="ModData"/>): <c>Data.Of(character).Get("key", 0)</c>.</summary>
    public ModDataScope Data => ModData.For(Manifest.Id);

    public virtual void OnLoad() { }

    public virtual void OnGameReady() { }

    /// <summary>
    /// A world became the current journey (loaded, newly made, or back from a slot); its mod data
    /// is ready to read. Main thread. An exception is logged; the mod stays loaded.
    /// </summary>
    public virtual void OnLoaded(Cultivation.Sim.Worlds.World world) { }

    /// <summary>
    /// The game is about to save <paramref name="world"/> (by hand, autosave, or to a slot). Write
    /// into ModData anything you keep elsewhere. Main thread. An exception is logged; the save goes on.
    /// </summary>
    public virtual void OnSaving(Cultivation.Sim.Worlds.World world) { }
}
