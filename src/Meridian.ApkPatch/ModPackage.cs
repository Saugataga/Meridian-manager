using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Meridian.ApkPatch;

/// <summary>
/// A Meridian mod to put into the APK: its manifest.json and files, keyed by path relative to the
/// mod's folder (forward slashes). Bundled into publish/&lt;arch&gt;/Meridian/mods/&lt;id&gt;/, from where
/// Meridian copies it into its mods folder at start (see Meridian.Loader.BundledMods).
/// </summary>
public sealed class ModPackage
{
    public string Id { get; }
    public string Name { get; }
    public string Version { get; }
    public string Author { get; }
    public string Description { get; }

    /// <summary>Files by relative path, in ordinal order.</summary>
    public SortedDictionary<string, byte[]> Files { get; }

    private static readonly Regex SafeId = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", RegexOptions.CultureInvariant);

    private ModPackage(SortedDictionary<string, byte[]> files)
    {
        Files = files;
        if (!files.TryGetValue("manifest.json", out byte[]? json))
            throw new InvalidDataException("This is not a Meridian mod: it has no manifest.json.");
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The mod's manifest.json is not valid JSON: {e.Message}");
        }
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The mod's manifest.json is not a JSON object.");
        string? Get(string name)
        {
            foreach (JsonProperty p in root.EnumerateObject())
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                    return p.Value.GetString();
            return null;
        }
        Id = Get("id") ?? throw new InvalidDataException("The mod's manifest.json has no \"id\".");
        if (!SafeId.IsMatch(Id))
            throw new InvalidDataException($"The mod id \"{Id}\" can only use letters, digits, dots, dashes and underscores.");
        Name = string.IsNullOrWhiteSpace(Get("name")) ? Id : Get("name")!;
        Version = Get("version") ?? "0.0.0";
        Author = Get("author") ?? "";
        Description = Get("description") ?? "";
        MinMeridian = Get("meridian");
        string? assembly = Get("assembly");
        if (!string.IsNullOrEmpty(assembly) && !files.ContainsKey(assembly.Replace('\\', '/')))
            throw new InvalidDataException($"The mod names {assembly} in manifest.json, but the file is missing.");
    }

    /// <summary>A mod from files already in memory, keyed by relative path (forward slashes).</summary>
    public static ModPackage FromFiles(IEnumerable<KeyValuePair<string, byte[]>> files) =>
        new(new SortedDictionary<string, byte[]>(files.ToDictionary(f => f.Key, f => f.Value), StringComparer.Ordinal));

    /// <summary>The "meridian" field: the oldest Meridian version the mod works with, if given.</summary>
    public string? MinMeridian { get; private set; }

    /// <summary>A mod folder on disk (manifest.json and its files; .pdb files are left out).</summary>
    public static ModPackage FromFolder(string dir)
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, path).Replace('\\', '/');
            if (Skip(rel))
                continue;
            files[rel] = File.ReadAllBytes(path);
        }
        return new ModPackage(files);
    }

    /// <summary>
    /// A mod in a .zip: manifest.json at the top, or inside one folder at the top (as a mod's folder
    /// zipped whole). Limits: 200 MB unpacked, 2000 files.
    /// </summary>
    public static ModPackage FromZip(Stream zipStream)
    {
        using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        var entries = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
        ZipArchiveEntry manifest = entries
            .Where(e => e.FullName.Replace('\\', '/').Split('/') is { Length: <= 2 } parts && parts[^1] == "manifest.json")
            .OrderBy(e => e.FullName.Length)
            .FirstOrDefault()
            ?? throw new InvalidDataException("This zip is not a Meridian mod: there is no manifest.json at its top or in its top folder.");
        string full = manifest.FullName.Replace('\\', '/');
        string prefix = full[..^"manifest.json".Length];
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        foreach (ZipArchiveEntry e in entries)
        {
            string name = e.FullName.Replace('\\', '/');
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            string rel = name[prefix.Length..];
            if (Skip(rel))
                continue;
            if (rel.Split('/').Any(p => p is "" or "." or ".."))
                throw new InvalidDataException($"The zip has a file with an unsafe path: {name}");
            total += e.Length;
            if (total > 200L << 20 || files.Count >= 2000)
                throw new InvalidDataException("The mod is too large (over 200 MB or 2000 files).");
            using Stream s = e.Open();
            var m = new MemoryStream();
            s.CopyTo(m);
            files[rel] = m.ToArray();
        }
        return new ModPackage(files);
    }

    private static bool Skip(string rel) =>
        rel.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("__MACOSX/", StringComparison.Ordinal) || rel.EndsWith("/.DS_Store", StringComparison.Ordinal) || rel == ".DS_Store";

    /// <summary>Writes the mod as a folder (the loader app keeps added mods this way).</summary>
    public void WriteTo(string dir)
    {
        foreach (var (rel, data) in Files)
        {
            string path = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
        }
    }

    public override string ToString() => $"{Name} {Version} ({Id})";
}
