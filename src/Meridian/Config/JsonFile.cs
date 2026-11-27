using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meridian.Config;

/// <summary>Reads and writes small JSON files safely (atomic writes; a corrupt file is set aside, not lost).</summary>
public static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Load<T>(string path) where T : new()
    {
        if (!File.Exists(path))
            return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
        }
        catch (Exception e)
        {
            string aside = path + ".bad";
            Log.Warn($"{Path.GetFileName(path)} could not be read ({e.Message}); using defaults. The old file was kept as {Path.GetFileName(aside)}.");
            try { File.Copy(path, aside, overwrite: true); } catch { }
            return new T();
        }
    }

    public static void Save<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e)
        {
            Log.Error($"Could not save {Path.GetFileName(path)}", e);
        }
    }
}
