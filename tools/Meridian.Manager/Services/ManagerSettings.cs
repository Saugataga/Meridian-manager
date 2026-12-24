using System.Text.Json;

namespace Meridian.Manager.Services;

/// <summary>The Manager's own settings: %APPDATA%\MeridianManager\settings.json (~/.config/MeridianManager on Linux).</summary>
public sealed class ManagerSettings
{
    public string? GamePath { get; set; }
    public bool AlwaysSafeMode { get; set; }
    public bool MinimizeOnLaunch { get; set; } = true;

    /// <summary>"System" (follow the OS, live), "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>Look for a newer Meridian (and mod updates) on GitHub when the Manager starts.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>When the last check ran and what it found, in words (shown on the Settings page).</summary>
    public DateTime? LastUpdateCheck { get; set; }
    public string? LastUpdateResult { get; set; }

    /// <summary>When itch.io was last asked for the newest game, and the Windows build it listed (see GameUpdateViewModel).</summary>
    public DateTime? LastGameCheck { get; set; }
    public string? LatestGameVersion { get; set; }
    public string? LastGameCheckResult { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>Overridable with --settings &lt;file&gt; (used for testing against a copy of the game).</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeridianManager", "settings.json");

    public static ManagerSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ManagerSettings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception)
        {
            // A broken settings file only costs the remembered path; start fresh.
        }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception)
        {
            // Not worth interrupting the player over.
        }
    }
}
