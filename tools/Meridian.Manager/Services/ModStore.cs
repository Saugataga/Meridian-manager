using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

/// <summary>A mod folder as found on disk. <see cref="Problem"/> is set when its manifest can't be used.</summary>
public sealed record ModInfo(
    string Id,
    string Name,
    string Version,
    string Author,
    string Description,
    string? Assembly,
    string? MinMeridian,
    string Directory,
    string? Problem = null,
    string? Updates = null)
{
    /// <summary>The mod changes the game's files when it is installed ("patcher" in its manifest).</summary>
    public bool HasPatcher { get; init; }

    /// <summary>Ids of mods this one can't run with ("conflicts" in its manifest).</summary>
    public IReadOnlyList<string> Conflicts { get; init; } = [];
}

/// <summary>Lists mods, turns them on and off (config/meridian.json DisabledMods), installs zips, removes folders.</summary>
public static class ModStore
{
    private static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static string ConfigPath(GameInstall game) => Path.Combine(Installer.ConfigDir(game), "meridian.json");

    public static IReadOnlyList<ModInfo> List(GameInstall game)
    {
        string dir = Installer.ModsDir(game);
        if (!Directory.Exists(dir))
            return [];
        var mods = new List<ModInfo>();
        foreach (string modDir in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(modDir).StartsWith('.'))
                continue; // our own temporary folders
            mods.Add(ReadManifest(modDir) ?? new ModInfo(Path.GetFileName(modDir), Path.GetFileName(modDir), "", "", "", null, null, modDir,
                "This folder has no manifest.json, so Meridian ignores it."));
        }
        return mods;
    }

    /// <summary>Reads &lt;dir&gt;/manifest.json the way the loader does. Null if there is no manifest; a ModInfo with Problem if it's broken.</summary>
    public static ModInfo? ReadManifest(string dir)
    {
        string path = Path.Combine(dir, "manifest.json");
        if (!File.Exists(path))
            return null;
        try
        {
            return ParseManifest(File.ReadAllText(path), dir);
        }
        catch (Exception e)
        {
            string name = Path.GetFileName(dir);
            return new ModInfo(name, name, "", "", "", null, null, dir, $"manifest.json can't be read: {e.Message}");
        }
    }

    private static ModInfo ParseManifest(string json, string dir)
    {
        JsonNode? node = JsonNode.Parse(json, documentOptions: DocOptions);
        if (node is not JsonObject obj)
            throw new InvalidDataException("it is not a JSON object");
        string? Get(string key) =>
            obj.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value is JsonValue v && v.TryGetValue(out string? s) ? s : null;

        string id = Get("id") ?? "";
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException("it has no \"id\"");
        string name = Get("name") is { Length: > 0 } n ? n : id;
        JsonNode? Node(string key) => obj.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        var conflicts = new List<string>();
        if (Node("conflicts") is JsonArray arr)
            foreach (JsonNode? item in arr)
                if (item is JsonValue v && v.TryGetValue(out string? other) && other.Length > 0)
                    conflicts.Add(other);
        return new ModInfo(id, name, Get("version") ?? "0.0.0", Get("author") ?? "", Get("description") ?? "", Get("assembly"), Get("meridian"), dir,
            Updates: Get("updates") is { Length: > 0 } u ? u.Trim() : null)
        {
            HasPatcher = Node("patcher") is JsonObject,
            Conflicts = conflicts,
        };
    }

    // ------------------------------------------------------------------ enable / disable

    public static HashSet<string> DisabledIds(GameInstall game)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (ReadConfig(game) is JsonObject obj && FindKey(obj, "DisabledMods") is { } key && obj[key] is JsonArray arr)
                foreach (JsonNode? item in arr)
                    if (item is JsonValue v && v.TryGetValue(out string? id))
                        set.Add(id);
        }
        catch (Exception)
        {
            // A broken config is reported when the user tries to change it.
        }
        return set;
    }

    /// <summary>Writes DisabledMods in config/meridian.json, keeping every other key exactly as it was.</summary>
    public static void SetEnabled(GameInstall game, string modId, bool enabled)
    {
        GameProcess.ThrowIfRunning(game); // the running game saves this file too and would undo the change

        JsonObject obj;
        try
        {
            obj = ReadConfig(game) as JsonObject ?? new JsonObject();
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"config\\meridian.json is damaged ({e.Message}), so it was left alone. Fix or delete it and try again.");
        }

        string key = FindKey(obj, "DisabledMods") ?? "DisabledMods";
        var list = new List<string>();
        if (obj[key] is JsonArray existing)
            foreach (JsonNode? item in existing)
                if (item is JsonValue v && v.TryGetValue(out string? id))
                    list.Add(id);

        list.RemoveAll(id => id.Equals(modId, StringComparison.OrdinalIgnoreCase));
        if (!enabled)
            list.Add(modId);
        obj[key] = new JsonArray(list.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray());

        string path = ConfigPath(game);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);

        // A mod that changes the game's files: put the game's files in step with the switch now.
        ModInfo? mod = List(game).FirstOrDefault(m => m.Id.Equals(modId, StringComparison.OrdinalIgnoreCase));
        if (mod is { HasPatcher: true } && Installer.RepatchForMods(game) is { } result && enabled
            && result.Failed.FirstOrDefault(f => f.Id.Equals(modId, StringComparison.OrdinalIgnoreCase)) is { } failed)
            throw new InvalidOperationException($"{mod.Name} is on, but its change to the game's files failed, so it won't load: {failed.Error}");
    }

    /// <summary>
    /// Pairs of enabled mods that say they conflict (either one naming the other in "conflicts").
    /// </summary>
    public static List<(ModInfo A, ModInfo B)> Conflicts(IReadOnlyList<ModInfo> mods, Func<ModInfo, bool> isEnabled)
    {
        var on = mods.Where(m => m.Problem == null && isEnabled(m)).ToList();
        var pairs = new List<(ModInfo, ModInfo)>();
        for (int i = 0; i < on.Count; i++)
            for (int j = i + 1; j < on.Count; j++)
                if (on[i].Conflicts.Contains(on[j].Id, StringComparer.OrdinalIgnoreCase) || on[j].Conflicts.Contains(on[i].Id, StringComparer.OrdinalIgnoreCase))
                    pairs.Add((on[i], on[j]));
        return pairs;
    }

    /// <summary>Why an enabled mod's change to the game's files is not in place, or null if it is (or it has none).</summary>
    public static string? PatchProblem(GameInstall game, ModInfo mod, PatchRecord? record)
    {
        if (!mod.HasPatcher)
            return null;
        if (record?.Failed.FirstOrDefault(f => f.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase)) is { } failed)
            return $"Its change to the game's files failed, so it won't load: {failed.Error}";
        if (record?.Mods.Any(a => a.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase) && a.Version == mod.Version) != true)
            return "Its change to the game's files is not applied yet. Press Repair on the Play page.";
        return null;
    }

    private static JsonNode? ReadConfig(GameInstall game)
    {
        string path = ConfigPath(game);
        return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path), documentOptions: DocOptions) : null;
    }

    private static string? FindKey(JsonObject obj, string key) =>
        obj.Select(p => p.Key).FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ zip install / remove

    /// <param name="PatchProblem">Set when the mod changes the game's files and that failed (the mod itself is installed).</param>
    public sealed record ZipResult(ModInfo Mod, ModInfo? Replaced, string? PatchProblem = null);

    /// <summary>
    /// Installs a mod zip. The zip must hold manifest.json at its top level or inside exactly one top folder.
    /// It is fully checked and extracted to a temporary folder before anything in mods/ changes.
    /// </summary>
    public static ZipResult InstallZip(GameInstall game, string zipPath, string? expectedId = null)
    {
        GameProcess.ThrowIfRunning(game);
        string name = Path.GetFileName(zipPath);
        if (!File.Exists(zipPath))
            throw new InvalidOperationException($"{name} wasn't installed: the file can't be found. Nothing changed.");

        using ZipArchive zip = OpenZip(zipPath, name);
        string prefix = FindManifestPrefix(zip, name);

        ModInfo manifest;
        try
        {
            using var reader = new StreamReader(zip.GetEntry(prefix + "manifest.json")!.Open());
            manifest = ParseManifest(reader.ReadToEnd(), "");
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"{name} wasn't installed: its manifest.json can't be read ({e.Message}). Nothing changed.");
        }
        if (expectedId != null && !manifest.Id.Equals(expectedId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{name} wasn't installed: it holds the mod \"{manifest.Id}\", not \"{expectedId}\". Nothing changed.");
        if (manifest.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || manifest.Id is "." or "..")
            throw new InvalidOperationException($"{name} wasn't installed: its id \"{manifest.Id}\" can't be a folder name. Nothing changed.");

        string modsDir = Installer.ModsDir(game);
        Directory.CreateDirectory(modsDir);
        string staging = Path.Combine(modsDir, ".installing-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string stagingFull = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.FullName.Length == prefix.Length)
                    continue;
                string relative = entry.FullName[prefix.Length..];
                string target = Path.GetFullPath(Path.Combine(staging, relative));
                if (!target.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"{name} wasn't installed: it contains a path that points outside its folder ({entry.FullName}). Nothing changed.");
                if (relative.EndsWith('/') || relative.EndsWith('\\'))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }

            ModInfo? replaced = List(game).FirstOrDefault(m => m.Id.Equals(manifest.Id, StringComparison.OrdinalIgnoreCase));
            string final = replaced?.Directory ?? Path.Combine(modsDir, manifest.Id);
            if (Directory.Exists(final))
                Directory.Delete(final, recursive: true);
            Directory.Move(staging, final);

            ModInfo installed = ReadManifest(final) ?? manifest with { Directory = final };
            string? patchProblem = null;
            if (installed.HasPatcher || replaced?.HasPatcher == true)
            {
                try
                {
                    if (Installer.RepatchForMods(game) is { } result
                        && result.Failed.FirstOrDefault(f => f.Id.Equals(installed.Id, StringComparison.OrdinalIgnoreCase)) is { } failed
                        && !DisabledIds(game).Contains(installed.Id))
                        patchProblem = $"{installed.Name} is installed, but its change to the game's files failed, so it won't load: {failed.Error}";
                }
                catch (Exception e) when (e is PatcherException or IOException or UnauthorizedAccessException)
                {
                    patchProblem = $"{installed.Name} is installed, but the game's files could not be patched for it: {e.Message}";
                }
            }
            return new ZipResult(installed, replaced, patchProblem);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    private static ZipArchive OpenZip(string path, string name)
    {
        try
        {
            return ZipFile.OpenRead(path);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{name} wasn't installed: it isn't a readable .zip ({e.Message}). Nothing changed.");
        }
    }

    /// <summary>"" when manifest.json is at the top, "Folder/" when it sits in the zip's only top folder.</summary>
    private static string FindManifestPrefix(ZipArchive zip, string name)
    {
        if (zip.GetEntry("manifest.json") != null)
            return "";
        var tops = zip.Entries
            .Select(e => e.FullName.Replace('\\', '/'))
            .Where(n => n.Length > 0)
            .Select(n => n.Split('/')[0])
            .Distinct()
            .ToList();
        if (tops.Count == 1 && zip.GetEntry(tops[0] + "/manifest.json") != null)
            return tops[0] + "/";
        throw new InvalidOperationException($"{name} wasn't installed: it has no manifest.json at its top level or inside a single folder. Nothing changed.");
    }

    public static void Remove(GameInstall game, ModInfo mod)
    {
        GameProcess.ThrowIfRunning(game);
        if (Directory.Exists(mod.Directory))
            Directory.Delete(mod.Directory, recursive: true);
        if (mod.HasPatcher)
            Installer.RepatchForMods(game); // takes its changes back out of the game's files
    }
}
