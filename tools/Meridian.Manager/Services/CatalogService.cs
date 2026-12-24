using System.Text.Json;
using System.Text.RegularExpressions;

namespace Meridian.Manager.Services;

/// <summary>
/// One listing in the mod catalog. <see cref="Id"/> is the mod's manifest id: an install is refused if the
/// downloaded zip holds another mod. <see cref="Asset"/> is a file name pattern where "*" stands for the version,
/// e.g. "meridian.example-*.zip".
/// </summary>
public sealed record CatalogEntry(
    string Id,
    string Name,
    string Author,
    string Description,
    string Repo,
    string Asset,
    IReadOnlyList<string> Tags,
    string? MinMeridian,
    IReadOnlyList<string> Games,
    string? Homepage,
    bool Prerelease)
{
    public string Page => Homepage ?? $"https://github.com/{Repo}";
}

public sealed record CatalogData(int Schema, IReadOnlyList<CatalogEntry> Mods, DateTime Fetched);

/// <summary>The catalog and where it came from. <see cref="Problem"/> says why the live copy couldn't be read.</summary>
public sealed record CatalogResult(CatalogData? Catalog, bool FromCache, string? Problem);

/// <summary>The newest release of a catalog entry that carries its asset, and the version read from the asset's name.</summary>
public sealed record CatalogRelease(string Version, ReleaseInfo Release, ReleaseAsset Asset);

/// <summary>
/// Reads the mod catalog: a JSON index in a GitHub repository listing mods by repository and asset name.
/// The Manager installs a listing by finding the newest matching release asset and handing it to
/// <see cref="ModStore.InstallZip"/>, the same checks as "Install from .zip".
///
/// Schema (catalog/catalog.json in this repository is the sample):
///   { "schema": 1, "mods": [ { "id", "name", "author", "description", "repo": "owner/name",
///     "asset": "name-*.zip", "tags": [..], "meridian": "0.3.0", "games": ["0.14.11"], "homepage", "prerelease": false } ] }
/// "schema" goes up only when an old Manager would misread the file; new optional fields keep it.
///
/// For testing, --catalog &lt;file|url&gt; or MERIDIAN_CATALOG replaces <see cref="DefaultUrl"/>.
/// The last good copy is cached next to settings.json and used for <see cref="FreshFor"/>, or whenever the catalog can't be reached.
/// </summary>
public static class CatalogService
{
    public const int SchemaVersion = 1;
    public const string DefaultUrl = "https://raw.githubusercontent.com/Saugataga/Meridian-mods/main/catalog.json";
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(30);

    public static string Source { get; set; } = Environment.GetEnvironmentVariable("MERIDIAN_CATALOG") is { Length: > 0 } c ? c : DefaultUrl;

    /// <summary>Beside settings.json, so --settings keeps a test run's cache apart too.</summary>
    public static string CachePath => Path.Combine(Path.GetDirectoryName(ManagerSettings.FilePath)!, "catalog-cache.json");

    private static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private sealed record CacheFile(string Source, DateTime Fetched, string Json);

    /// <summary>Never throws. Uses the cache while it is fresh (unless forced) and when the live catalog fails.</summary>
    public static async Task<CatalogResult> LoadAsync(bool force, CancellationToken cancel = default)
    {
        CacheFile? cache = ReadCache();
        CatalogData? cached = null;
        if (cache != null)
        {
            try
            {
                cached = Parse(cache.Json, cache.Fetched);
            }
            catch (Exception)
            {
                // A cache from a newer schema or a damaged file: read the live one.
            }
        }
        if (!force && cached != null && DateTime.UtcNow - cache!.Fetched < FreshFor)
            return new CatalogResult(cached, false, null);

        string? problem;
        try
        {
            string json = await ReadSourceAsync(cancel);
            DateTime now = DateTime.UtcNow;
            CatalogData data = Parse(json, now);
            WriteCache(new CacheFile(Source, now, json));
            return new CatalogResult(data, false, null);
        }
        catch (CatalogException e)
        {
            problem = e.Message;
        }
        catch (HttpRequestException)
        {
            problem = "couldn't reach it";
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            problem = "it didn't answer in time";
        }
        catch (JsonException)
        {
            problem = "its file couldn't be read";
        }
        catch (IOException e)
        {
            problem = $"its file can't be read ({e.Message})";
        }
        catch (UnauthorizedAccessException e)
        {
            problem = $"its file can't be read ({e.Message})";
        }
        return new CatalogResult(cached, cached != null, problem);
    }

    private sealed class CatalogException(string message) : Exception(message);

    private static async Task<string> ReadSourceAsync(CancellationToken cancel)
    {
        if (Uri.TryCreate(Source, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https")
        {
            using HttpResponseMessage response = await UpdateService.Client.GetAsync(uri, cancel);
            if (!response.IsSuccessStatusCode)
                throw new CatalogException($"it answered {(int)response.StatusCode}");
            return await response.Content.ReadAsStringAsync(cancel);
        }
        string path = uri is { IsFile: true } ? uri.LocalPath : Path.GetFullPath(Source);
        if (!File.Exists(path))
            throw new CatalogException("its file can't be found");
        return await File.ReadAllTextAsync(path, cancel);
    }

    /// <summary>Entries that can't be used (no id, bad repo, no asset pattern) are left out rather than failing the whole list.</summary>
    public static CatalogData Parse(string json, DateTime fetched)
    {
        using JsonDocument doc = JsonDocument.Parse(json, DocOptions);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new CatalogException("its file isn't a catalog");
        int schema = Prop(root, "schema") is { ValueKind: JsonValueKind.Number } s && s.TryGetInt32(out int n) ? n : 0;
        if (schema < 1)
            throw new CatalogException("its file has no schema number");
        if (schema > SchemaVersion)
            throw new CatalogException("it needs a newer Manager (update it on the Settings page)");

        var mods = new List<CatalogEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Prop(root, "mods") is { ValueKind: JsonValueKind.Array } list)
        {
            foreach (JsonElement e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object)
                    continue;
                string id = Str(e, "id") ?? "";
                string repo = (Str(e, "repo") ?? "").Trim().Trim('/');
                string asset = Str(e, "asset") ?? "";
                if (id.Length == 0 || UpdateService.ParseGitHub("github:" + repo) == null || !asset.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    || !seen.Add(id))
                    continue;
                string? homepage = Str(e, "homepage") is { } h && Uri.TryCreate(h, UriKind.Absolute, out Uri? u) && u.Scheme is "http" or "https" ? h : null;
                mods.Add(new CatalogEntry(
                    id,
                    Str(e, "name") is { Length: > 0 } name ? name : id,
                    Str(e, "author") ?? "",
                    Str(e, "description") ?? "",
                    repo,
                    asset,
                    Strings(e, "tags").Select(t => t.ToLowerInvariant()).Distinct().ToList(),
                    Str(e, "meridian"),
                    Strings(e, "games"),
                    homepage,
                    Prop(e, "prerelease") is { ValueKind: JsonValueKind.True }));
            }
        }
        return new CatalogData(schema, mods, fetched);
    }

    private static JsonElement? Prop(JsonElement obj, string key)
    {
        foreach (JsonProperty p in obj.EnumerateObject())
            if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase))
                return p.Value;
        return null;
    }

    private static string? Str(JsonElement obj, string key) =>
        Prop(obj, key) is { ValueKind: JsonValueKind.String } v ? v.GetString()?.Trim() : null;

    private static List<string> Strings(JsonElement obj, string key) =>
        Prop(obj, key) is { ValueKind: JsonValueKind.Array } arr
            ? arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
            : [];

    private static CacheFile? ReadCache()
    {
        try
        {
            if (!File.Exists(CachePath))
                return null;
            CacheFile? cache = JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(CachePath));
            // A cache of another catalog (a test override) isn't this one.
            return cache != null && cache.Source == Source ? cache : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteCache(CacheFile cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            string temp = CachePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(cache));
            File.Move(temp, CachePath, overwrite: true);
        }
        catch (Exception)
        {
            // Only costs the offline copy.
        }
    }

    // ------------------------------------------------------------------ releases

    /// <summary>
    /// The newest release carrying a file that matches the entry's pattern. Pre-releases count only when the entry
    /// says so. The version comes from the part of the file name that "*" matched, else from the tag.
    /// </summary>
    public static async Task<(CatalogRelease? Release, string? Problem)> LatestAsync(CatalogEntry entry, CancellationToken cancel = default)
    {
        ReleaseListResult result = await UpdateService.ReleasesAsync(entry.Repo, cancel);
        if (result.Problem != null)
            return (null, result.Problem);
        Regex pattern = PatternRegex(entry.Asset);
        CatalogRelease? best = null;
        foreach (ReleaseInfo release in result.Releases)
        {
            if (release.Prerelease && !entry.Prerelease)
                continue;
            foreach (ReleaseAsset asset in release.Assets)
            {
                Match m = pattern.Match(asset.Name);
                if (!m.Success)
                    continue;
                string? version = m.Groups.Count > 1 && Installer.ParseVersion(m.Groups[1].Value) != null ? m.Groups[1].Value
                    : Installer.ParseVersion(release.Version) != null ? release.Version : null;
                if (version == null)
                    continue;
                if (best == null || Installer.IsNewer(version, best.Version))
                    best = new CatalogRelease(version, release with { Version = version, Assets = [asset] }, asset);
                break;
            }
        }
        return best == null ? (null, "no release has its file yet") : (best, null);
    }

    /// <summary>"meridian.example-*.zip" → ^meridian\.example-(.+?)\.zip$ (case-insensitive).</summary>
    public static Regex PatternRegex(string pattern)
    {
        string[] parts = pattern.Split('*');
        string body = string.Join("(.+?)", parts.Select(Regex.Escape));
        return new Regex("^" + body + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
