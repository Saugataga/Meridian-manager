using System.IO.Compression;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

/// <summary>A step of a game update that failed, said in a sentence the Play page can show as it is.</summary>
public sealed class GameUpdateException(string message) : Exception(message);

/// <summary>
/// Updates an itch.io (standalone) copy of the game in place: back up the saves, unpack the new build next
/// to the game, swap the files in, then let Meridian hook the new build.
///
/// Swapping is reversible until it finishes: every file about to be replaced is first moved into
/// &lt;game&gt;\meridian-game-update\old, so a failure halfway (a locked file, a full disk) puts the old game
/// back exactly. The Meridian folder and anything the player added are never touched; files the old build
/// had and the new one doesn't are left alone too (the game ignores them).
///
/// The patcher keeps the game's own SandboxCultivation.dll and Cultivation.Sim.dll as *.meridian-original.
/// After an update those backups belong to the old build, so they go with the old files: the new DLLs are
/// the originals now, and the patcher backs them up afresh when it hooks the new build.
/// </summary>
public static class GameUpdater
{
    public const string WorkFolderName = "meridian-game-update";

    /// <summary>The game's saves and settings (Godot's user:// folder for this game).</summary>
    public static string SavesDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SandboxCultivation");

    /// <summary>
    /// Where save backups go: %APPDATA%\MeridianManager\save-backups, or --save-backups &lt;folder&gt; /
    /// MERIDIAN_SAVE_BACKUPS (for testing). Only folders the Manager made (they hold <see cref="BackupMarker"/>) are ever pruned.
    /// </summary>
    public static string BackupRoot
    {
        get => backupRoot
            ?? (Environment.GetEnvironmentVariable("MERIDIAN_SAVE_BACKUPS") is { Length: > 0 } env ? Path.GetFullPath(env) : null)
            ?? Path.Combine(Path.GetDirectoryName(ManagerSettings.FilePath)!, "save-backups");
        set => backupRoot = value;
    }

    private static string? backupRoot;

    public const int BackupsKept = 5;
    private const string BackupMarker = "meridian-save-backup.txt";

    public static string WorkDir(GameInstall game) => Path.Combine(game.GameDir, WorkFolderName);

    /// <summary>
    /// Steam keeps its copy up to date itself, and replacing its files would only make Steam "repair" them,
    /// so the Manager never updates a game that lives in a Steam library.
    /// </summary>
    public static bool IsSteamInstall(GameInstall game)
    {
        string dir = Path.GetFullPath(game.GameDir);
        if (dir.Replace('/', '\\').Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase))
            return true;
        if (File.Exists(Path.Combine(dir, "steam_appid.txt")) || File.Exists(Path.Combine(dir, "steam_api64.dll")))
            return true;
        return GameLocator.SteamLibraries().Any(lib =>
            dir.StartsWith(Path.GetFullPath(lib).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Only the Windows build is offered (it's what the itch.io zip holds).</summary>
    public static bool Supported(GameInstall game) =>
        OperatingSystem.IsWindows() && File.Exists(Path.Combine(game.GameDir, "AscensionSandbox.exe"));

    // ------------------------------------------------------------------ saves

    /// <summary>The folder the next backup will go to (shown to the player before anything happens).</summary>
    public static string NextBackupFolder(string toVersion) =>
        Path.Combine(BackupRoot, $"SandboxCultivation-{DateTime.Now:yyyyMMdd-HHmm}-before-{toVersion}");

    /// <summary>
    /// Copies the whole save folder (except the game's own logs) to <paramref name="target"/>, checks the copy
    /// has every file at its size, then removes the oldest Manager-made backups beyond <see cref="BackupsKept"/>.
    /// The saves themselves are only read.
    /// </summary>
    public static void BackupSaves(string target, string fromVersion, IProgress<(int Done, int Total)>? progress)
    {
        string source = SavesDir;
        if (!Directory.Exists(source))
            return; // nothing saved yet: nothing to lose
        if (Directory.Exists(target))
            target += "-" + DateTime.Now.ToString("ss");

        string logs = Path.Combine(source, "logs") + Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(logs, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Directory.CreateDirectory(target);
        for (int i = 0; i < files.Count; i++)
        {
            string rel = Path.GetRelativePath(source, files[i]);
            string to = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            try
            {
                File.Copy(files[i], to, overwrite: true);
            }
            catch (FileNotFoundException)
            {
                continue; // removed while copying (the game is closed, so only a stray temp file)
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new GameUpdateException($"Your saves couldn't be backed up ({rel}: {e.Message.TrimEnd('.')}). Nothing was changed.");
            }
            if ((i & 15) == 0 || i == files.Count - 1)
                progress?.Report((i + 1, files.Count));
        }

        foreach (string file in files.Where(File.Exists))
        {
            var copy = new FileInfo(Path.Combine(target, Path.GetRelativePath(source, file)));
            if (!copy.Exists || copy.Length != new FileInfo(file).Length)
                throw new GameUpdateException($"The save backup in {target} doesn't match your saves. Nothing was changed.");
        }

        File.WriteAllText(Path.Combine(target, BackupMarker),
            $"Saves backed up by Meridian Manager before updating Ascension Sandbox {fromVersion}.{Environment.NewLine}" +
            $"Copy these files back into {source} to restore them.{Environment.NewLine}");
        PruneBackups();
    }

    private static void PruneBackups()
    {
        try
        {
            var ours = new DirectoryInfo(BackupRoot).GetDirectories()
                .Where(d => File.Exists(Path.Combine(d.FullName, BackupMarker)))
                .OrderByDescending(d => d.CreationTimeUtc)
                .Skip(BackupsKept);
            foreach (DirectoryInfo old in ours)
                old.Delete(recursive: true);
        }
        catch (Exception)
        {
            // An old backup that won't go away only costs disk space.
        }
    }

    // ------------------------------------------------------------------ the new build

    /// <summary>
    /// Opens the downloaded zip, checks it is a Windows build of the game, and unpacks it into a fresh
    /// staging folder. Reading every entry also checks every file's CRC, so a damaged download stops here.
    /// A zip with everything inside one top folder is accepted too.
    /// </summary>
    public static string Unpack(string zip, string staging)
    {
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zip);
            var names = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToList();
            string prefix = "";
            if (!names.Contains("AscensionSandbox.exe", StringComparer.OrdinalIgnoreCase))
            {
                string? exe = names.FirstOrDefault(n => n.EndsWith("/AscensionSandbox.exe", StringComparison.OrdinalIgnoreCase) && n.Count(c => c == '/') == 1);
                if (exe == null)
                    throw new GameUpdateException("The download isn't the Windows game (no AscensionSandbox.exe inside). Nothing was changed.");
                prefix = exe[..(exe.IndexOf('/') + 1)];
            }
            if (!names.Any(n => n.StartsWith(prefix + "data_", StringComparison.OrdinalIgnoreCase) && n.EndsWith("/" + GameInstall.GameAssemblyName, StringComparison.OrdinalIgnoreCase)))
                throw new GameUpdateException($"The download has no {GameInstall.GameAssemblyName}; it isn't a full build. Nothing was changed.");

            string root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.EndsWith('/'))
                    continue;
                string to = Path.GetFullPath(Path.Combine(staging, name[prefix.Length..]));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new GameUpdateException("The download has a file that points outside the game folder. Nothing was changed.");
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                entry.ExtractToFile(to, overwrite: true);
            }
        }
        catch (InvalidDataException)
        {
            File.Delete(zip); // damaged: the next try downloads it again
            throw new GameUpdateException("The download is damaged and was deleted. Try again to download it afresh. Nothing was changed.");
        }
        return staging;
    }

    // ------------------------------------------------------------------ swapping the files

    /// <summary>
    /// Moves the new build's files into the game folder. Replaced files (and the patcher's backups of the old
    /// build) go to <paramref name="old"/> first; on any failure everything is moved back and the error rethrown.
    /// On success <paramref name="old"/> is deleted.
    /// </summary>
    public static void SwapIn(GameInstall game, string staging, string old)
    {
        GameProcess.ThrowIfRunning(game);
        if (Directory.Exists(old))
            Directory.Delete(old, recursive: true);
        Directory.CreateDirectory(old);

        // (target, where the previous file went or null if there was none)
        var done = new List<(string Target, string? Previous)>();
        try
        {
            // The old build's originals: stale once the new build is in place.
            foreach (string stale in Directory.GetFiles(game.DataDir, "*.meridian-original").Concat(Directory.GetFiles(game.DataDir, "*.meridian-tmp")))
                done.Add((stale, MoveAside(game, stale, old)));

            foreach (string file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(staging, file);
                string first = rel.Split(Path.DirectorySeparatorChar)[0];
                if (first.Equals("Meridian", StringComparison.OrdinalIgnoreCase) || first.Equals(WorkFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                string target = Path.Combine(game.GameDir, rel);
                string? previous = File.Exists(target) ? MoveAside(game, target, old) : null;
                done.Add((target, previous));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(file, target);
            }
        }
        catch (Exception e)
        {
            string? stuck = null;
            for (int i = done.Count - 1; i >= 0; i--)
            {
                (string target, string? previous) = done[i];
                try
                {
                    if (previous == null)
                    {
                        if (File.Exists(target))
                            File.Delete(target);
                    }
                    else if (File.Exists(previous))
                    {
                        File.Move(previous, target, overwrite: true);
                    }
                }
                catch (Exception)
                {
                    stuck ??= target;
                }
            }
            if (stuck != null)
                throw new GameUpdateException($"The update stopped halfway ({e.Message.TrimEnd('.')}) and {stuck} couldn't be put back. " +
                                              $"The old files are in {old}; or update again to finish.");
            throw new GameUpdateException($"The game files couldn't be replaced, so the old game was put back as it was. {e.Message.TrimEnd('.')}. Close anything using the game folder and try again.");
        }

        try
        {
            Directory.Delete(old, recursive: true);
        }
        catch (Exception)
        {
            // Left for the next update to clear.
        }
    }

    private static string MoveAside(GameInstall game, string path, string old)
    {
        string aside = Path.Combine(old, Path.GetRelativePath(game.GameDir, path));
        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
        File.Move(path, aside, overwrite: true);
        return aside;
    }

    /// <summary>
    /// After a failed try: drops the unpacked build but keeps the download for the next try. The old-files
    /// folder goes only if it is empty (it holds files only when putting the old game back failed).
    /// </summary>
    public static void CleanStaging(GameInstall game)
    {
        try
        {
            string staging = Path.Combine(WorkDir(game), "new");
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
            string old = Path.Combine(WorkDir(game), "old");
            if (Directory.Exists(old) && !Directory.EnumerateFiles(old, "*", SearchOption.AllDirectories).Any())
                Directory.Delete(old, recursive: true);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Removes the work folder (download, staging, old files) once an update is done.</summary>
    public static void Clean(GameInstall game)
    {
        try
        {
            string dir = WorkDir(game);
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception)
        {
        }
    }
}
