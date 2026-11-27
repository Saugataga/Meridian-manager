namespace Meridian.Config;

/// <summary>Meridian's own settings: Meridian/config/meridian.json.</summary>
public sealed class MeridianSettings
{
    /// <summary>Ids of mods the player turned off. Applied at the next start.</summary>
    public List<string> DisabledMods { get; set; } = new();

    /// <summary>Hotkey id -> combo text ("F8", "Ctrl+Shift+D"). Only rebinds are stored.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = new();

    public bool OpenPanelOnStart { get; set; } = true;

    /// <summary>Last panel position and size: x, y, width, height.</summary>
    public int[]? PanelRect { get; set; }

    public string? LastPage { get; set; }

    private static string FilePath => Path.Combine(MeridianPaths.ConfigDir, "meridian.json");

    public static MeridianSettings Current { get; private set; } = new();

    internal static void Load() => Current = JsonFile.Load<MeridianSettings>(FilePath);

    public static void Save() => JsonFile.Save(FilePath, Current);
}
