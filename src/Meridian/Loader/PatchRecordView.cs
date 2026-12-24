using System.Text.Json;

namespace Meridian.Loader;

/// <summary>
/// Reads data_*/meridian-patch.json, which Meridian.Patcher writes when it patches the game. A mod
/// with an install-time patcher expects the game changes it made (new fields, types); if they are
/// not in the game files, its code would fail on first use, so the loader skips it instead.
/// </summary>
internal static class PatchRecordView
{
    private static bool read;
    private static readonly Dictionary<string, string> applied = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> failed = new(StringComparer.OrdinalIgnoreCase);

    public static string? Problem(ModManifest manifest)
    {
        Read();
        if (failed.TryGetValue(manifest.Id, out string? error))
            return $"its change to the game's files failed ({error})";
        if (!applied.TryGetValue(manifest.Id, out string? version))
            return "its change to the game's files is not applied; open Meridian Manager and press Repair";
        if (version != manifest.Version)
            return $"the game's files carry the change of version {version}, not {manifest.Version}; open Meridian Manager and press Repair";
        return null;
    }

    private static void Read()
    {
        if (read)
            return;
        read = true;
        try
        {
            string dataDir = Path.GetDirectoryName(typeof(SandboxCultivation.Main).Assembly.Location)!;
            string path = Path.Combine(dataDir, "meridian-patch.json");
            if (!File.Exists(path))
                return;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("mods", out JsonElement mods) && mods.ValueKind == JsonValueKind.Array)
                foreach (JsonElement m in mods.EnumerateArray())
                    applied[m.GetProperty("id").GetString() ?? ""] = m.TryGetProperty("version", out JsonElement v) ? v.GetString() ?? "" : "";
            if (doc.RootElement.TryGetProperty("failed", out JsonElement bad) && bad.ValueKind == JsonValueKind.Array)
                foreach (JsonElement m in bad.EnumerateArray())
                    failed[m.GetProperty("id").GetString() ?? ""] = m.TryGetProperty("error", out JsonElement e) ? e.GetString() ?? "" : "";
        }
        catch (Exception e)
        {
            Log.Warn($"Could not read the patch record: {e.Message}");
        }
    }
}
