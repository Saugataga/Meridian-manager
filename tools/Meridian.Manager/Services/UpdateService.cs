using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace Meridian.Manager.Services;

public sealed record ReleaseAsset(string Name, string Url, long Size);

/// <summary>A GitHub release, as much of it as the Manager uses.</summary>
public sealed record ReleaseInfo(string Tag, string Version, string Name, string Body, IReadOnlyList<ReleaseAsset> Assets, bool Prerelease = false)
{
    /// <summary>"Meridian-0.2.0.zip" for Meridian itself; for a mod, the first .zip.</summary>
    public ReleaseAsset? Zip(string? preferredName = null) =>
        (preferredName == null ? null : Assets.FirstOrDefault(a => a.Name.Equals(preferredName, StringComparison.OrdinalIgnoreCase)))
        ?? Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
}

/// <summary>What a check found: the latest release, or why there is none (in words).</summary>
public sealed record CheckResult(ReleaseInfo? Release, string? Problem);

/// <summary>A repository's recent releases (newest first, as GitHub lists them), or why there are none.</summary>
public sealed record ReleaseListResult(IReadOnlyList<ReleaseInfo> Releases, string? Problem);

/// <summary>
/// Reads the latest GitHub release of a repository, unauthenticated, and downloads its assets.
/// Nothing about the player is sent: only a User-Agent naming the Manager and its version.
///
/// For testing without publishing, <see cref="Feed"/> (--update-feed or MERIDIAN_UPDATE_FEED) replaces GitHub:
///   a .json file shaped like GitHub's release response: used for Meridian's own repository;
///   a folder: &lt;folder&gt;/&lt;owner&gt;/&lt;repo&gt;.json for any repository (Meridian, mods and catalog entries);
///     the file may hold one release object or an array of them (what /releases returns);
///   an http(s) URL: used for Meridian's own repository.
/// An asset's browser_download_url may then be a local path, relative to the JSON file.
/// </summary>
public static class UpdateService
{
    public const string MeridianRepo = "Saugataga/Meridian-manager";

    public static string? Feed { get; set; } = Environment.GetEnvironmentVariable("MERIDIAN_UPDATE_FEED") is { Length: > 0 } f ? f : null;

    public static string CurrentVersion
    {
        get
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
    }

    internal static HttpClient Client => Http.Value;

    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MeridianManager", CurrentVersion));
        return client;
    });

    /// <summary>"github:owner/repo" → "owner/repo"; null if it isn't that form.</summary>
    public static string? ParseGitHub(string? updates)
    {
        if (updates == null || !updates.StartsWith("github:", StringComparison.OrdinalIgnoreCase))
            return null;
        string repo = updates["github:".Length..].Trim().Trim('/');
        string[] parts = repo.Split('/');
        return parts.Length == 2 && parts.All(p => p.Length > 0 && p.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.')) ? repo : null;
    }

    /// <summary>Never throws: offline, rate limits and odd answers come back as a <see cref="CheckResult.Problem"/>.</summary>
    public static async Task<CheckResult> LatestAsync(string repo, CancellationToken cancel = default)
    {
        (ReleaseInfo? release, string? problem) = await GuardAsync(async () =>
        {
            (string json, string? baseDir) = await ReadFeedAsync(repo, list: false, cancel);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            // A test feed may hold the whole list; the first entry is the latest.
            if (root.ValueKind == JsonValueKind.Array)
                root = root.EnumerateArray().FirstOrDefault();
            if (root.ValueKind != JsonValueKind.Object)
                throw new FeedException("no release yet");
            return ParseRelease(root, baseDir, requireVersion: true);
        }, cancel);
        return new CheckResult(release, problem);
    }

    /// <summary>
    /// The repository's recent releases, pre-releases included, newest first. Tags need not be versions here:
    /// catalog entries take the version from the asset's name, so a tag like "meridian-v1.0.7-preview" is fine.
    /// Never throws, like <see cref="LatestAsync"/>.
    /// </summary>
    public static async Task<ReleaseListResult> ReleasesAsync(string repo, CancellationToken cancel = default)
    {
        (List<ReleaseInfo>? list, string? problem) = await GuardAsync(async () =>
        {
            (string json, string? baseDir) = await ReadFeedAsync(repo, list: true, cancel);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            var releases = new List<ReleaseInfo>();
            IEnumerable<JsonElement> items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : [root];
            foreach (JsonElement item in items)
            {
                if (item.ValueKind != JsonValueKind.Object || (item.TryGetProperty("draft", out JsonElement d) && d.ValueKind == JsonValueKind.True))
                    continue;
                releases.Add(ParseRelease(item, baseDir, requireVersion: false));
            }
            return releases;
        }, cancel);
        return new ReleaseListResult((IReadOnlyList<ReleaseInfo>?)list ?? [], problem);
    }

    /// <summary>Runs a GitHub read and turns every expected failure into a sentence.</summary>
    private static async Task<(T? Value, string? Problem)> GuardAsync<T>(Func<Task<T>> read, CancellationToken cancel) where T : class
    {
        try
        {
            return (await read(), null);
        }
        catch (FeedException e)
        {
            return (null, e.Message);
        }
        catch (HttpRequestException)
        {
            return (null, "couldn't reach GitHub");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            return (null, "GitHub didn't answer in time");
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
        {
            return (null, "GitHub's answer couldn't be read");
        }
        catch (IOException e)
        {
            return (null, $"the update feed can't be read ({e.Message})");
        }
    }

    private sealed class FeedException(string message) : Exception(message);

    private static async Task<(string Json, string? BaseDir)> ReadFeedAsync(string repo, bool list, CancellationToken cancel)
    {
        string? local = null;
        string url = list ? $"https://api.github.com/repos/{repo}/releases?per_page=30" : $"https://api.github.com/repos/{repo}/releases/latest";
        if (Feed != null)
        {
            if (Directory.Exists(Feed))
                local = Path.Combine(Feed, repo.Replace('/', Path.DirectorySeparatorChar) + ".json");
            else if (repo.Equals(MeridianRepo, StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(Feed, UriKind.Absolute, out Uri? u) && u.Scheme is "http" or "https")
                    url = Feed;
                else
                    local = Path.GetFullPath(Feed);
            }
        }

        if (local != null)
        {
            if (!File.Exists(local))
                throw new FeedException("no release yet");
            return (await File.ReadAllTextAsync(local, cancel), Path.GetDirectoryName(local));
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using HttpResponseMessage response = await Http.Value.SendAsync(request, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new FeedException("no release yet");
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new FeedException("GitHub is limiting checks right now; try again later");
        if (!response.IsSuccessStatusCode)
            throw new FeedException($"GitHub answered {(int)response.StatusCode}");
        return (await response.Content.ReadAsStringAsync(cancel), null);
    }

    private static ReleaseInfo ParseRelease(JsonElement root, string? baseDir, bool requireVersion)
    {
        string Str(JsonElement e, string key) => e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        string tag = Str(root, "tag_name");
        if (requireVersion && Installer.ParseVersion(tag) == null)
            throw new FeedException("the latest release has no version tag");

        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement a in list.EnumerateArray())
            {
                string url = Str(a, "browser_download_url");
                if (url.Length == 0)
                    continue;
                // Local feeds (testing) may name a file next to the JSON.
                if (baseDir != null && !Uri.TryCreate(url, UriKind.Absolute, out _))
                    url = Path.GetFullPath(Path.Combine(baseDir, url));
                long size = a.TryGetProperty("size", out JsonElement s) && s.TryGetInt64(out long n) ? n : 0;
                assets.Add(new ReleaseAsset(Str(a, "name"), url, size));
            }
        }

        string version = tag.TrimStart('v', 'V');
        bool prerelease = root.TryGetProperty("prerelease", out JsonElement p) && p.ValueKind == JsonValueKind.True;
        return new ReleaseInfo(tag, version, Str(root, "name"), Str(root, "body").Replace("\r\n", "\n").Trim(), assets, prerelease);
    }

    /// <summary>Downloads an asset (http(s), file:// or a local path) to <paramref name="target"/>, reporting 0..1.</summary>
    public static async Task DownloadAsync(ReleaseAsset asset, string target, IProgress<double>? progress, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Stream source;
        long total = asset.Size;
        HttpResponseMessage? response = null;
        if (Uri.TryCreate(asset.Url, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https")
        {
            response = await Http.Value.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancel);
            if (!response.IsSuccessStatusCode)
            {
                int code = (int)response.StatusCode;
                response.Dispose();
                throw new IOException($"the download failed (HTTP {code})");
            }
            total = response.Content.Headers.ContentLength ?? total;
            source = await response.Content.ReadAsStreamAsync(cancel);
        }
        else
        {
            string path = uri is { IsFile: true } ? uri.LocalPath : asset.Url;
            source = File.OpenRead(path);
            total = source.Length;
        }

        try
        {
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                if (total > 0)
                    progress?.Report(Math.Min(1.0, (double)done / total));
            }
        }
        finally
        {
            await source.DisposeAsync();
            response?.Dispose();
        }
    }

    /// <summary>A fresh, empty folder for one download: %TEMP%\MeridianManager-update\&lt;random&gt;.</summary>
    public static string NewTempFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "MeridianManager-update", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void TryDelete(string? dir)
    {
        try
        {
            if (dir != null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception)
        {
            // %TEMP% is cleaned by Windows eventually.
        }
    }
}
