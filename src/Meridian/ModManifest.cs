using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meridian;

/// <summary>
/// mods/&lt;folder&gt;/manifest.json
/// <code>
/// {
///   "id": "author.mymod",
///   "name": "My Mod",
///   "version": "1.0.0",
///   "author": "Me",
///   "description": "What it does.",
///   "assembly": "MyMod.dll",
///   "meridian": "0.1.0",
///   "dependencies": [ { "id": "other.mod", "version": "1.2.0" } ]
/// }
/// </code>
/// "assembly" is optional (content-only mods have none). "meridian" is the minimum Meridian version.
/// A dependency's "version" is the minimum version; "optional": true only orders, it does not require.
/// </summary>
public sealed class ModManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "0.0.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Assembly { get; set; }

    [JsonPropertyName("meridian")]
    public string? MinMeridianVersion { get; set; }

    public List<ModDependency> Dependencies { get; set; } = new();

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static ModManifest Read(string path)
    {
        ModManifest manifest = JsonSerializer.Deserialize<ModManifest>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException("manifest.json is empty");
        if (string.IsNullOrWhiteSpace(manifest.Id))
            throw new InvalidDataException("manifest.json has no \"id\"");
        if (string.IsNullOrWhiteSpace(manifest.Name))
            manifest.Name = manifest.Id;
        return manifest;
    }

    public override string ToString() => $"{Name} {Version} ({Id})";
}

public sealed class ModDependency
{
    public string Id { get; set; } = "";
    public string? Version { get; set; }
    public bool Optional { get; set; }
}

internal static class Versions
{
    /// <summary>Parses "1.2", "1.2.3", "1.2.3-beta" leniently; null if unparseable.</summary>
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        string core = text.Split('-', '+')[0].Trim().TrimStart('v', 'V');
        return System.Version.TryParse(core.Contains('.') ? core : core + ".0", out Version? v) ? v : null;
    }

    public static bool AtLeast(string? actual, string? minimum)
    {
        Version? min = Parse(minimum);
        if (min == null)
            return true;
        Version? act = Parse(actual);
        return act != null && Normalize(act) >= Normalize(min);
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
}
