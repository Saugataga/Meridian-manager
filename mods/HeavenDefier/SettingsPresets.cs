using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meridian.Config;

namespace HeavenDefier;

/// <summary>
/// A named copy of every switch (the same set <see cref="Settings.ResetSwitches"/> turns off), so a
/// player can keep several ways of playing and move between them. Values are kept as JSON by
/// property name, so a preset saved by an older or newer Heaven Defier still applies what it can.
/// </summary>
public sealed class Preset
{
    public string Name { get; set; } = "";

    /// <summary>Left out of shared text: the time would tell others the sharer's time zone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DateTime Saved { get; set; }

    /// <summary>The Heaven Defier version that saved it.</summary>
    public string Version { get; set; } = "";

    /// <summary>
    /// True when <see cref="Switches"/> holds only the switches that were on (shared presets, to keep
    /// the text short). Then a missing switch simply means the game's own way and is not worth a remark.
    /// </summary>
    public bool OnlyChanged { get; set; }

    public Dictionary<string, JsonElement> Switches { get; set; } = new();
}

/// <summary>Meridian/config/meridian.heavendefier.presets.json: every preset, oldest first.</summary>
public sealed class PresetFile
{
    public List<Preset> Presets { get; set; } = new();
}

/// <summary>What applying a preset did, for the toast.</summary>
public readonly record struct PresetReport(int On, int Unknown, int Missing, int Bad)
{
    /// <summary>"" when everything applied cleanly; otherwise a short note of what could not.</summary>
    public string Notes()
    {
        var notes = new List<string>();
        if (Unknown > 0)
            notes.Add($"{Unknown} setting{(Unknown == 1 ? "" : "s")} this Heaven Defier does not know {(Unknown == 1 ? "was" : "were")} skipped");
        if (Bad > 0)
            notes.Add($"{Bad} setting{(Bad == 1 ? "" : "s")} could not be read and {(Bad == 1 ? "was" : "were")} left as {(Bad == 1 ? "it was" : "they were")}");
        if (Missing > 0)
            notes.Add($"{Missing} newer switch{(Missing == 1 ? "" : "es")} the preset does not hold {(Missing == 1 ? "follows" : "follow")} the game's own way");
        return notes.Count == 0 ? "" : string.Join(". ", notes) + ".";
    }
}

public sealed partial class Settings
{
    /// <summary>Every switch as it stands now, under a name. Reuses <see cref="Switches"/>, so switches added later are included.</summary>
    public Preset ToPreset(string name, string version, bool onlyChanged = false)
    {
        var defaults = new Settings();
        var preset = new Preset { Name = name, Saved = DateTime.Now, Version = version, OnlyChanged = onlyChanged };
        foreach (PropertyInfo p in Switches())
        {
            object? value = p.GetValue(this);
            if (onlyChanged && Same(value, p.GetValue(defaults)))
                continue;
            preset.Switches[p.Name] = JsonSerializer.SerializeToElement(value, p.PropertyType, JsonFile.Options);
        }
        return preset;
    }

    /// <summary>
    /// Sets every switch as the preset holds it. A switch the preset does not hold (it was saved before
    /// that switch existed) goes back to the game's own way; a value that no longer fits is left alone.
    /// </summary>
    public PresetReport ApplyPreset(Preset preset)
    {
        var defaults = new Settings();
        var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, JsonElement json) in preset.Switches)
            values[key] = json;
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int missing = 0, bad = 0;
        foreach (PropertyInfo p in Switches())
        {
            known.Add(p.Name);
            if (!values.TryGetValue(p.Name, out JsonElement json))
            {
                if (!preset.OnlyChanged)
                    missing++;
                p.SetValue(this, p.GetValue(defaults));
                continue;
            }
            try
            {
                p.SetValue(this, json.Deserialize(p.PropertyType, JsonFile.Options));
            }
            catch (Exception)
            {
                bad++;
            }
        }
        int unknown = values.Keys.Count(k => !known.Contains(k));
        return new PresetReport(SwitchesOn(), unknown, missing, bad);
    }

    /// <summary>How many switches a preset turns on, without touching the live settings.</summary>
    public static int SwitchesOnIn(Preset preset)
    {
        var scratch = new Settings();
        scratch.ApplyPreset(preset);
        return scratch.SwitchesOn();
    }

    /// <summary>Whether the live switches are exactly as the preset would set them.</summary>
    public bool Matches(Preset preset)
    {
        var scratch = new Settings();
        scratch.ApplyPreset(preset);
        return Switches().All(p => SameJson(p, p.GetValue(this), p.GetValue(scratch)));
    }

    /// <summary>The names of the switches a preset turns on, in the order the settings are declared.</summary>
    public static IEnumerable<string> OnIn(Preset preset)
    {
        var scratch = new Settings();
        scratch.ApplyPreset(preset);
        var defaults = new Settings();
        return Switches().Where(p => !Same(p.GetValue(scratch), p.GetValue(defaults))).Select(p => p.Name);
    }

    private static bool SameJson(PropertyInfo p, object? a, object? b) =>
        JsonSerializer.Serialize(a, p.PropertyType, JsonFile.Options) == JsonSerializer.Serialize(b, p.PropertyType, JsonFile.Options);
}

/// <summary>Saving, loading and sharing presets.</summary>
internal static class Presets
{
    /// <summary>Shared text starts with this, so a paste of anything else is refused politely.</summary>
    private const string TextPrefix = "HeavenDefier-preset:";

    private static PresetFile? file;

    private static string FilePath => Path.ChangeExtension(HeavenDefierMod.Instance.ConfigPath, null) + ".presets.json";

    private static string ModVersion => HeavenDefierMod.Instance.Manifest.Version;

    public static IReadOnlyList<Preset> All => Load().Presets;

    private static PresetFile Load()
    {
        if (file != null)
            return file;
        file = JsonFile.Load<PresetFile>(FilePath);
        file.Presets.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name));
        foreach (Preset p in file.Presets)
            p.Switches ??= new();
        return file;
    }

    private static void Save() => JsonFile.Save(FilePath, Load());

    public static Preset? Find(string name) =>
        Load().Presets.FirstOrDefault(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Saves the live switches under the name, over a preset of the same name if there is one.</summary>
    public static Preset SaveCurrent(string name)
    {
        name = name.Trim();
        Preset fresh = HeavenDefierMod.Settings.ToPreset(name, ModVersion);
        List<Preset> list = Load().Presets;
        int at = list.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
            list[at] = fresh; // keeps its place, so its hotkey stays
        else
            list.Add(fresh);
        Save();
        return fresh;
    }

    public static PresetReport Apply(Preset preset)
    {
        PresetReport report = HeavenDefierMod.Settings.ApplyPreset(preset);
        HeavenDefierMod.Save();
        return report;
    }

    public static void Rename(Preset preset, string name)
    {
        preset.Name = name.Trim();
        Save();
    }

    public static void Delete(Preset preset)
    {
        Load().Presets.Remove(preset);
        Save();
    }

    /// <summary>A free name: "Name", else "Name (2)", "Name (3)"...</summary>
    public static string FreeName(string name)
    {
        name = string.IsNullOrWhiteSpace(name) ? "Shared preset" : name.Trim();
        if (Find(name) == null)
            return name;
        for (int i = 2; ; i++)
            if (Find($"{name} ({i})") == null)
                return $"{name} ({i})";
    }

    // --- Sharing as one line of text -------------------------------------------------------------

    /// <summary>One line to paste anywhere: only the switches that are on, as JSON, in base64.</summary>
    public static string ToText(Preset preset)
    {
        var settings = new Settings();
        settings.ApplyPreset(preset);
        Preset shared = settings.ToPreset(preset.Name, preset.Version, onlyChanged: true);
        shared.Saved = default;
        string json = JsonSerializer.Serialize(shared, new JsonSerializerOptions(JsonFile.Options) { WriteIndented = false });
        return TextPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    /// <summary>Reads shared text (or the plain JSON of a preset). Null when it is not a preset.</summary>
    public static Preset? FromText(string text)
    {
        text = text.Trim();
        try
        {
            string json;
            if (text.StartsWith(TextPrefix, StringComparison.OrdinalIgnoreCase))
                json = Encoding.UTF8.GetString(Convert.FromBase64String(text[TextPrefix.Length..].Trim()));
            else if (text.StartsWith('{'))
                json = text;
            else
                return null;
            Preset? preset = JsonSerializer.Deserialize<Preset>(json, JsonFile.Options);
            if (preset == null)
                return null;
            preset.Switches ??= new();
            return preset;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Adds a pasted preset under a free name. The live switches are not touched.</summary>
    public static Preset Add(Preset preset)
    {
        preset.Name = FreeName(preset.Name);
        if (preset.Saved == default)
            preset.Saved = DateTime.Now;
        Load().Presets.Add(preset);
        Save();
        return preset;
    }
}
