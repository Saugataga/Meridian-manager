using System.Diagnostics;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

public sealed class GameRunningException() : Exception("Ascension Sandbox is running. Close the game first, then try again.");

/// <summary>Finding, launching and detecting the running game.</summary>
public static class GameProcess
{
    private static readonly string[] ProcessNames = ["AscensionSandbox", "AscensionSandbox.x86_64"];
    private static readonly string[] Executables = ["AscensionSandbox.exe", "AscensionSandbox.x86_64", "AscensionSandbox"];

    /// <summary>
    /// Is this install of the game running? Another copy elsewhere doesn't count. When a process's path
    /// can't be read, it is assumed to be this install: refusing a change is safer than corrupting files.
    /// With no install known there is nothing to protect, so the answer is no.
    /// </summary>
    public static bool IsRunning(GameInstall? game)
    {
        if (game == null)
            return false;
        string dir = Path.GetFullPath(game.GameDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (string name in ProcessNames)
        {
            foreach (Process p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    string? exe;
                    try
                    {
                        exe = p.MainModule?.FileName;
                    }
                    catch (Exception)
                    {
                        return true;
                    }
                    if (exe == null || exe.StartsWith(dir, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                        return true;
                }
            }
        }
        return false;
    }

    public static void ThrowIfRunning(GameInstall game)
    {
        if (IsRunning(game))
            throw new GameRunningException();
    }

    public static string? FindExecutable(GameInstall game)
    {
        foreach (string name in Executables)
        {
            string path = Path.Combine(game.GameDir, name);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    /// <summary>Starts the game. Safe mode sets MERIDIAN_SAFE_MODE=1 and passes --meridian-safe (either is enough for the loader).</summary>
    public static void Launch(GameInstall game, bool safeMode)
    {
        string exe = FindExecutable(game) ?? throw new FileNotFoundException("The AscensionSandbox executable is not in the game folder.");
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = game.GameDir,
            UseShellExecute = false,
        };
        if (safeMode)
        {
            start.Environment["MERIDIAN_SAFE_MODE"] = "1";
            start.ArgumentList.Add("--meridian-safe");
        }
        else
        {
            start.Environment.Remove("MERIDIAN_SAFE_MODE");
        }
        Process.Start(start)?.Dispose();
    }

    /// <summary>Opens a folder or file with the system's default handler (Explorer, xdg-open, Finder).</summary>
    public static void Open(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            throw new FileNotFoundException($"Not found: {path}");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>Opens a web page in the default browser. Only http(s) addresses, so a catalog entry can't start a program.</summary>
    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"{url} isn't a web address.");
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }
}
