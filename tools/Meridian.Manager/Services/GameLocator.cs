using System.Text.RegularExpressions;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

/// <summary>Finds Ascension Sandbox: the remembered folder first, then every Steam library.</summary>
public static partial class GameLocator
{
    public sealed record Searched(string Path, string Result);

    public sealed record Result(GameInstall? Game, IReadOnlyList<Searched> Searched);

    public static bool IsGameFolder(string dir)
    {
        try
        {
            GameInstall.Find(dir);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static Result Locate(string? remembered)
    {
        var searched = new List<Searched>();

        if (!string.IsNullOrWhiteSpace(remembered))
        {
            if (TryFind(remembered, out GameInstall? game, out string why))
                return new Result(game, searched);
            searched.Add(new Searched(remembered, why));
        }

        foreach (string library in SteamLibraries())
        {
            string common = Path.Combine(library, "steamapps", "common");
            if (!Directory.Exists(common))
                continue;

            string[] candidates;
            try
            {
                candidates = Directory.GetDirectories(common);
            }
            catch (Exception)
            {
                continue;
            }

            // Prefer the obvious folder names, but accept any folder that holds the game.
            foreach (string dir in candidates.OrderByDescending(d => Path.GetFileName(d).Contains("Ascension", StringComparison.OrdinalIgnoreCase)))
            {
                if (!Path.GetFileName(dir).Contains("Ascension", StringComparison.OrdinalIgnoreCase) && !HasGameData(dir))
                    continue;
                if (TryFind(dir, out GameInstall? game, out _))
                    return new Result(game, searched);
            }
            searched.Add(new Searched(Path.Combine(common, "Ascension Sandbox"), "not there"));
        }

        return new Result(null, searched);
    }

    private static bool HasGameData(string dir)
    {
        try
        {
            return Directory.EnumerateDirectories(dir, "data_SandboxCultivation*").Any();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryFind(string dir, out GameInstall? game, out string why)
    {
        game = null;
        if (!Directory.Exists(dir))
        {
            why = "folder missing";
            return false;
        }
        try
        {
            game = GameInstall.Find(dir);
            why = "";
            return true;
        }
        catch (Exception)
        {
            why = "not the game";
            return false;
        }
    }

    /// <summary>Steam library roots from libraryfolders.vdf (plus Steam's own folder).</summary>
    public static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        foreach (string steam in SteamRoots())
        {
            roots.Add(steam);
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
                vdf = Path.Combine(steam, "config", "libraryfolders.vdf");
            if (!File.Exists(vdf))
                continue;
            try
            {
                foreach (Match m in VdfPath().Matches(File.ReadAllText(vdf)))
                    roots.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch (Exception)
            {
                // Unreadable vdf: Steam's own folder is still searched.
            }
        }
        return roots
            .Select(r => r.TrimEnd('\\', '/'))
            .Where(Directory.Exists)
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    private static IEnumerable<string> SteamRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            string? fromRegistry = null;
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                fromRegistry = (key?.GetValue("SteamPath") as string)?.Replace('/', '\\');
            }
            catch (Exception)
            {
            }
            if (fromRegistry != null)
                yield return fromRegistry;
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam");
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            yield return Path.Combine(home, ".steam", "steam");
            yield return Path.Combine(home, ".local", "share", "Steam");
            yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VdfPath();
}
