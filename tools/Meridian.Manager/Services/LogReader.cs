using System.Text.RegularExpressions;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>One log entry: its first line plus any continuation lines (stack traces).</summary>
public sealed record LogEntry(string Time, LogLevel Level, string Source, string Message, string Detail)
{
    public bool HasDetail => Detail.Length > 0;
    public string FullText => $"{Time} [{Level.ToString().ToUpperInvariant()}] [{Source}] {Message}" + (HasDetail ? "\n" + Detail : "");
}

public enum ModRunState { Unknown, Loaded, Off, Skipped, Failed }

public sealed record ModRun(ModRunState State, string? Reason);

/// <summary>What the last session's log says.</summary>
public sealed record SessionSummary(
    DateTime Started,
    bool SafeMode,
    int Warnings,
    int Errors,
    bool GameReady,
    IReadOnlyDictionary<string, ModRun> Mods);

/// <summary>Reads Meridian/logs/meridian.log (written by the loader; format in src/Meridian/Log.cs).</summary>
public static partial class LogReader
{
    public static string CurrentLog(GameInstall game) => Path.Combine(Installer.LogsDir(game), "meridian.log");
    public static string PreviousLog(GameInstall game) => Path.Combine(Installer.LogsDir(game), "meridian.prev.log");

    /// <summary>Reads a log the game may still be writing to.</summary>
    public static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<LogEntry> Parse(string text)
    {
        var entries = new List<LogEntry>();
        string? time = null, source = null, message = null;
        LogLevel level = LogLevel.Info;
        var detail = new List<string>();

        void Flush()
        {
            if (time != null)
                entries.Add(new LogEntry(time, level, source!, message!, string.Join("\n", detail)));
            detail.Clear();
        }

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            Match m = LineRegex().Match(line);
            if (m.Success)
            {
                Flush();
                time = m.Groups[1].Value;
                level = m.Groups[2].Value.Trim() switch
                {
                    "DEBUG" => LogLevel.Debug,
                    "WARN" => LogLevel.Warn,
                    "ERROR" => LogLevel.Error,
                    _ => LogLevel.Info,
                };
                source = m.Groups[3].Value;
                message = m.Groups[4].Value;
            }
            else if (time != null)
            {
                if (line.Length > 0)
                    detail.Add(line);
            }
            else if (line.Length > 0)
            {
                // Text before the first recognisable line: keep it rather than drop it.
                entries.Add(new LogEntry("", LogLevel.Info, "", line, ""));
            }
        }
        Flush();
        return entries;
    }

    public static SessionSummary? Summarize(string path, IEnumerable<ModInfo> mods)
    {
        if (!File.Exists(path))
            return null;
        IReadOnlyList<LogEntry> entries;
        try
        {
            entries = Parse(ReadShared(path));
        }
        catch (IOException)
        {
            return null;
        }

        var runs = new Dictionary<string, ModRun>(StringComparer.OrdinalIgnoreCase);
        foreach (ModInfo mod in mods)
        {
            string tag = $"({mod.Id})";
            ModRun run = new(ModRunState.Unknown, null);
            foreach (LogEntry e in entries.Where(e => e.Source == "Meridian" && e.Message.Contains(tag, StringComparison.OrdinalIgnoreCase)))
            {
                if (e.Message.StartsWith("Loading ", StringComparison.Ordinal))
                    run = new(ModRunState.Loaded, null);
                else if (e.Message.EndsWith(" is turned off", StringComparison.Ordinal))
                    run = new(ModRunState.Off, null);
                else if (e.Message.StartsWith("Skipping ", StringComparison.Ordinal))
                    run = new(ModRunState.Skipped, After(e.Message, tag + ": "));
                else if (e.Message.Contains(tag + " disabled: ", StringComparison.Ordinal))
                    run = new(ModRunState.Failed, After(e.Message, tag + " disabled: "));
            }
            runs[mod.Id] = run;
        }

        // Lines only carry the time of day; the file's date supplies the rest.
        DateTime started = File.GetLastWriteTime(path);
        if (entries.FirstOrDefault(e => e.Time.Length > 0) is { } first && TimeSpan.TryParse(first.Time, out TimeSpan t))
            started = started.Date + t > started ? started.Date.AddDays(-1) + t : started.Date + t;

        return new SessionSummary(
            started,
            entries.Any(e => e.Message.StartsWith("Safe mode", StringComparison.Ordinal)),
            entries.Count(e => e.Level == LogLevel.Warn),
            entries.Count(e => e.Level == LogLevel.Error),
            entries.Any(e => e.Message.StartsWith("Game ready", StringComparison.Ordinal)),
            runs);
    }

    private static string? After(string text, string marker)
    {
        int i = text.IndexOf(marker, StringComparison.Ordinal);
        return i < 0 ? null : text[(i + marker.Length)..];
    }

    public static string? GameVersionFromLog(GameInstall game)
    {
        foreach (string path in new[] { CurrentLog(game), PreviousLog(game) })
        {
            if (!File.Exists(path))
                continue;
            try
            {
                Match m = GameReadyRegex().Match(ReadShared(path));
                if (m.Success)
                    return m.Groups[1].Value;
            }
            catch (IOException)
            {
            }
        }
        return null;
    }

    // 18:41:31.704 [INFO ] [Meridian] message
    [GeneratedRegex(@"^(\d{2}:\d{2}:\d{2}(?:\.\d+)?) \[(\w+)\s*\] \[([^\]]*)\] ?(.*)$")]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"Game ready: .*? (\d+\.\d+(?:\.\d+)*)")]
    private static partial Regex GameReadyRegex();
}
