using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Meridian.Manager.Services;

/// <summary>One downloadable build of the game on itch.io.</summary>
public sealed record GameBuild(string Version, string FileName, string UploadId, string? LocalZip = null);

/// <summary>What a check found: the newest Windows build, or why there is none (in words).</summary>
public sealed record GameCheckResult(GameBuild? Latest, string? Problem);

/// <summary>
/// Reads the game's itch.io page and downloads the Windows build, the way a browser does for a free game:
///   1. GET the game page (keeping its cookies). The page carries a csrf_token and one entry per upload:
///      data-upload_id="NNN" next to the file name, e.g. "ascension-sandbox-windows-0.14.11.zip".
///   2. POST /file/&lt;upload id&gt; with that csrf_token (as itch's own download button does). The JSON answer's
///      "url" is a CDN link that works for about a minute, so every download attempt asks for a fresh one.
/// The CDN honours Range requests, so a broken download resumes where it stopped.
///
/// Only a plain browser User-Agent is sent; nothing about the player. If itch changes its page, the check
/// fails with a sentence saying so rather than guessing.
///
/// For testing, <see cref="Feed"/> (--game-feed or MERIDIAN_GAME_FEED) names a local
/// ascension-sandbox-windows-&lt;version&gt;.zip to offer instead of asking itch.io.
/// </summary>
public static partial class GameUpdateService
{
    public const string GamePage = "https://ascensionsandbox.itch.io/ascension-sandbox";
    public const string DevlogPage = GamePage + "/devlog";

    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

    public static string? Feed { get; set; } = Environment.GetEnvironmentVariable("MERIDIAN_GAME_FEED") is { Length: > 0 } f ? f : null;

    /// <summary>A new client per check or download keeps itch's cookies to that one conversation.</summary>
    private static HttpClient NewClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        return client;
    }

    private sealed class ItchException(string message) : Exception(message);

    // ------------------------------------------------------------------ checking

    /// <summary>The newest Windows build. Never throws: offline and odd pages come back as a <see cref="GameCheckResult.Problem"/>.</summary>
    public static async Task<GameCheckResult> LatestAsync(CancellationToken cancel = default)
    {
        if (Feed != null)
            return FromFeed(Feed);
        try
        {
            using HttpClient http = NewClient(TimeSpan.FromSeconds(20));
            (_, IReadOnlyList<GameBuild> builds) = await ReadPageAsync(http, cancel);
            GameBuild? windows = builds
                .Where(b => b.Version.Length > 0)
                .OrderByDescending(b => Installer.ParseVersion(b.Version))
                .FirstOrDefault();
            return windows == null
                ? new GameCheckResult(null, "itch.io's page lists no Windows build")
                : new GameCheckResult(windows, null);
        }
        catch (ItchException e)
        {
            return new GameCheckResult(null, e.Message);
        }
        catch (HttpRequestException)
        {
            return new GameCheckResult(null, "couldn't reach itch.io");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new GameCheckResult(null, "itch.io didn't answer in time");
        }
    }

    private static GameCheckResult FromFeed(string zip)
    {
        string name = Path.GetFileName(zip);
        Match m = WindowsZip().Match(name);
        if (!File.Exists(zip) || !m.Success)
            return new GameCheckResult(null, $"the game feed {zip} isn't an ascension-sandbox-windows-<version>.zip");
        return new GameCheckResult(new GameBuild(m.Groups[1].Value, name, "", Path.GetFullPath(zip)), null);
    }

    /// <summary>Reads the csrf token and the Windows uploads from the game page.</summary>
    private static async Task<(string Csrf, IReadOnlyList<GameBuild> Windows)> ReadPageAsync(HttpClient http, CancellationToken cancel)
    {
        using HttpResponseMessage response = await http.GetAsync(GamePage, cancel);
        if (!response.IsSuccessStatusCode)
            throw new ItchException($"itch.io answered {(int)response.StatusCode}");
        string html = await response.Content.ReadAsStringAsync(cancel);

        Match csrf = CsrfToken().Match(html);
        if (!csrf.Success)
            throw new ItchException("itch.io's page has changed (no download token); update from itch.io in your browser");

        // Each file name belongs to the nearest upload id before it on the page.
        var ids = UploadId().Matches(html).Select(m => (m.Index, Id: m.Groups[1].Value)).ToList();
        var builds = new List<GameBuild>();
        foreach (Match title in UploadTitle().Matches(html))
        {
            string file = WebUtility.HtmlDecode(title.Groups[1].Value);
            Match version = WindowsZip().Match(file);
            if (!version.Success)
                continue;
            var owner = ids.LastOrDefault(i => i.Index < title.Index);
            if (owner.Id == null || title.Index - owner.Index > 2000)
                continue;
            if (!builds.Any(b => b.UploadId == owner.Id))
                builds.Add(new GameBuild(version.Groups[1].Value, file, owner.Id));
        }
        if (ids.Count == 0)
            throw new ItchException("itch.io's page has changed (no downloads found); update from itch.io in your browser");
        return (csrf.Groups[1].Value, builds);
    }

    /// <summary>Asks itch.io for a fresh CDN link to the build (valid about a minute).</summary>
    private static async Task<Uri> ResolveAsync(HttpClient http, GameBuild build, CancellationToken cancel)
    {
        (string csrf, _) = await ReadPageAsync(http, cancel);
        string url = $"{GamePage}/file/{build.UploadId}?source=view_game&as_props=1&after_download_lightbox=true";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("csrf_token", csrf)]),
        };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        request.Headers.Referrer = new Uri(GamePage);
        using HttpResponseMessage response = await http.SendAsync(request, cancel);
        if (!response.IsSuccessStatusCode)
            throw new ItchException($"itch.io refused the download ({(int)response.StatusCode})");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            if (doc.RootElement.TryGetProperty("url", out JsonElement u) && u.ValueKind == JsonValueKind.String
                && Uri.TryCreate(u.GetString(), UriKind.Absolute, out Uri? link) && link.Scheme == "https")
                return link;
        }
        catch (JsonException)
        {
        }
        throw new ItchException("itch.io's download answer has changed (no link); update from itch.io in your browser");
    }

    // ------------------------------------------------------------------ downloading

    /// <summary>
    /// Downloads <paramref name="build"/> to <paramref name="target"/>, reporting (bytes done, bytes total).
    /// The bytes land in target + ".part" first: a broken or cancelled download is resumed by the next call,
    /// even after the Manager restarts. A few retries with a fresh link each; a stalled connection counts as broken.
    /// </summary>
    public static async Task DownloadAsync(GameBuild build, string target, IProgress<(long Done, long Total)>? progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target))
            return;

        if (build.LocalZip != null)
        {
            await using var source = File.OpenRead(build.LocalZip);
            await CopyAsync(source, target + ".part", 0, source.Length, progress, cancel);
            File.Move(target + ".part", target, overwrite: true);
            return;
        }

        string part = target + ".part";
        using HttpClient http = NewClient(Timeout.InfiniteTimeSpan);
        Exception? last = null;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancel);
            try
            {
                Uri link = await WithTimeout(t => ResolveAsync(http, build, t), TimeSpan.FromSeconds(30), cancel);
                long have = File.Exists(part) ? new FileInfo(part).Length : 0;
                using var request = new HttpRequestMessage(HttpMethod.Get, link);
                if (have > 0)
                    request.Headers.Range = new RangeHeaderValue(have, null);
                using HttpResponseMessage response = await WithTimeout(
                    t => http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, t), TimeSpan.FromSeconds(30), cancel);

                long total;
                if (response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange is { Length: { } whole, From: { } from } && from == have)
                {
                    total = whole;
                }
                else if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    // The part file is already whole (or bigger than the file): start over to be sure.
                    File.Delete(part);
                    last = new IOException("the download had to start over");
                    continue;
                }
                else if (response.IsSuccessStatusCode)
                {
                    have = 0; // the server sent the whole file
                    total = response.Content.Headers.ContentLength ?? 0;
                }
                else
                {
                    throw new IOException($"the download failed (HTTP {(int)response.StatusCode})");
                }

                await using Stream body = await response.Content.ReadAsStreamAsync(cancel);
                await CopyAsync(body, part, have, total, progress, cancel);
                if (total > 0 && new FileInfo(part).Length != total)
                    throw new IOException("the download ended early");
                File.Move(part, target, overwrite: true);
                return;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or TimeoutException)
            {
                last = e;
            }
        }
        throw last switch
        {
            ItchException itch => itch,
            IOException io => io,
            _ => new IOException("the download kept breaking off; try again later"),
        };
    }

    private static async Task<T> WithTimeout<T>(Func<CancellationToken, Task<T>> run, TimeSpan timeout, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            return await run(limit.Token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new TimeoutException();
        }
    }

    /// <summary>Appends <paramref name="source"/> to <paramref name="part"/> from byte <paramref name="have"/>; 30 s without data counts as a broken connection.</summary>
    private static async Task CopyAsync(Stream source, string part, long have, long total, IProgress<(long, long)>? progress, CancellationToken cancel)
    {
        await using var output = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[1 << 17];
        long done = have;
        progress?.Report((done, total));
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            int read;
            try
            {
                read = await source.ReadAsync(buffer, stall.Token);
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new TimeoutException();
            }
            if (read == 0)
                break;
            await output.WriteAsync(buffer.AsMemory(0, read), cancel);
            done += read;
            progress?.Report((done, total));
        }
    }

    [GeneratedRegex("name=\"csrf_token\"\\s+value=\"([^\"]+)\"")]
    private static partial Regex CsrfToken();

    [GeneratedRegex("data-upload_id=\"(\\d+)\"")]
    private static partial Regex UploadId();

    [GeneratedRegex("title=\"([^\"]+\\.(?:zip|apk))\"", RegexOptions.IgnoreCase)]
    private static partial Regex UploadTitle();

    [GeneratedRegex("^ascension-sandbox-windows-(\\d+\\.\\d+\\.\\d+)\\.zip$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsZip();
}
