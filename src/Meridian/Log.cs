using System.Text;

namespace Meridian;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>
/// Meridian's log: Meridian/logs/meridian.log (the previous run is kept as meridian.prev.log).
/// Independent of Godot so it works from the first instant of startup.
/// </summary>
public static class Log
{
    private static readonly object gate = new();
    private static StreamWriter? writer;

    /// <summary>Also print every line to Godot's log (on Android: adb logcat, tag godot), where stdout goes nowhere.</summary>
    internal static bool MirrorToGodot { get; set; }

    internal static void Init()
    {
        string path = Path.Combine(MeridianPaths.LogsDir, "meridian.log");
        string previous = Path.Combine(MeridianPaths.LogsDir, "meridian.prev.log");
        try
        {
            if (File.Exists(path))
                File.Move(path, previous, overwrite: true);
        }
        catch (IOException) { }

        writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
        {
            AutoFlush = true,
        };
    }

    public static void Debug(string message) => Write(LogLevel.Debug, "Meridian", message);
    public static void Info(string message) => Write(LogLevel.Info, "Meridian", message);
    public static void Warn(string message) => Write(LogLevel.Warn, "Meridian", message);
    public static void Error(string message, Exception? e = null) =>
        Write(LogLevel.Error, "Meridian", e == null ? message : $"{message}\n{e}");

    internal static void Write(LogLevel level, string source, string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff} [{level.ToString().ToUpperInvariant(),-5}] [{source}] {message}";
        lock (gate)
        {
            writer?.WriteLine(line);
            if (level >= LogLevel.Warn)
                Console.Error.WriteLine(line);
            else
                Console.WriteLine(line);
        }
        if (MirrorToGodot)
        {
            try { Godot.GD.Print(line); } catch { }
        }
    }
}

/// <summary>A log that tags every line with its mod's id. Each mod gets one as <see cref="Mod.Log"/>.</summary>
public sealed class ModLog
{
    private readonly string source;

    internal ModLog(string source) => this.source = source;

    public void Debug(string message) => Log.Write(LogLevel.Debug, source, message);
    public void Info(string message) => Log.Write(LogLevel.Info, source, message);
    public void Warn(string message) => Log.Write(LogLevel.Warn, source, message);
    public void Error(string message, Exception? e = null) =>
        Log.Write(LogLevel.Error, source, e == null ? message : $"{message}\n{e}");
}
