using System.Diagnostics;
using System.IO.Compression;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

/// <summary>
/// Replaces this Manager (and the payload next to it) with a downloaded release.
///
/// How: Windows refuses to overwrite or delete a running .exe, but allows renaming it within its folder.
///   1. The release zip is checked and unpacked in %TEMP%.
///   2. The new exe and payload are written next to the Manager as MeridianManager.new.exe and payload.new
///      (this is where a read-only folder fails, before anything has changed).
///   3. Commit, four renames in one folder: payload → payload.old, payload.new → payload,
///      MeridianManager.exe → MeridianManager.old.exe, MeridianManager.new.exe → MeridianManager.exe.
///   4. If Meridian is installed in the game, the new payload is installed into it the way Repair does.
///   5. The new exe is started from the original path with --after-update &lt;pid&gt;; this process exits.
///      The new process waits for it to exit and deletes the .old leftovers (any later start also does).
/// Any failure in 3, 4 or 5 undoes the renames, so the original exe and payload are always back in place.
/// The new version needs no special code to finish: a leftover .old file is harmless.
/// </summary>
/// <summary>An update that didn't happen; the message is a whole sentence for the update line.</summary>
public sealed class UpdateFailedException(string message, Exception? inner = null) : Exception(message, inner);

public static class SelfUpdater
{
    public const string ExeName = "MeridianManager.exe";

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, ExeName);
    public static string Dir => Path.GetDirectoryName(ExePath)!;
    private static string NewExe => Path.Combine(Dir, "MeridianManager.new.exe");
    private static string OldExe => Path.Combine(Dir, "MeridianManager.old.exe");
    private static string Payload => Path.Combine(Dir, "payload");
    private static string PayloadNew => Path.Combine(Dir, "payload.new");
    private static string PayloadOld => Path.Combine(Dir, "payload.old");

    /// <summary>A checked, unpacked release: &lt;Root&gt;/MeridianManager.exe and &lt;Root&gt;/payload/.</summary>
    public sealed record Prepared(string Root, string? ExeVersion)
    {
        public string Exe => Path.Combine(Root, ExeName);
        public string PayloadDir => Path.Combine(Root, "payload");
    }

    /// <summary>Checks the zip holds a Manager and a payload (at its top or in one top folder) and unpacks it.</summary>
    public static Prepared Unpack(string zipPath, string into, string expectedVersion)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(zipPath);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            throw new InvalidOperationException("the download isn't a readable .zip");
        }
        using (zip)
        {
            string? prefix = null;
            foreach (string candidate in zip.Entries.Select(e => e.FullName.Replace('\\', '/'))
                         .Where(n => n.EndsWith("/" + ExeName, StringComparison.OrdinalIgnoreCase) || n.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                         .Select(n => n[..^ExeName.Length]))
            {
                if (candidate.Count(c => c == '/') <= 1 && zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals(candidate + "payload/Meridian.dll", StringComparison.OrdinalIgnoreCase)))
                {
                    prefix = candidate;
                    break;
                }
            }
            if (prefix == null)
                throw new InvalidOperationException("the download has no MeridianManager.exe with a payload folder");

            string root = Path.GetFullPath(into);
            string rootSlash = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length == prefix.Length)
                    continue;
                string target = Path.GetFullPath(Path.Combine(root, name[prefix.Length..]));
                if (!target.StartsWith(rootSlash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("the download contains a path outside its folder");
                if (name.EndsWith('/'))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
        }

        var prepared = new Prepared(into, null);
        string? exeVersion = ExeVersion(prepared.Exe);
        if (exeVersion != null && !Installer.IsNewer(exeVersion, UpdateService.CurrentVersion))
            throw new InvalidOperationException($"the download holds Manager {exeVersion}, which isn't newer than this one");
        if (exeVersion != null && Installer.ParseVersion(exeVersion) != Installer.ParseVersion(expectedVersion))
            throw new InvalidOperationException($"the download holds Manager {exeVersion}, not {expectedVersion}");
        return prepared with { ExeVersion = exeVersion };
    }

    private static string? ExeVersion(string exe)
    {
        try
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(exe);
            string? v = info.ProductVersion ?? info.FileVersion;
            return Installer.ParseVersion(v) is { } parsed ? $"{parsed.Major}.{parsed.Minor}.{parsed.Build}" : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Steps 2 to 5 (see the class summary). Installs into <paramref name="game"/> only when given (Meridian is already there).
    /// On failure everything next to the Manager is put back and an <see cref="UpdateFailedException"/> says what happened.
    /// On success the caller exits.
    /// </summary>
    public static void Apply(Prepared update, string version, GameInstall? game, IEnumerable<string> relaunchArgs)
    {
        string current = UpdateService.CurrentVersion;
        if (!OperatingSystem.IsWindows())
            throw new UpdateFailedException($"Meridian {version} wasn't installed: the Manager updates itself on Windows only. Download the release instead.");
        if (!Path.GetFileName(ExePath).Equals(ExeName, StringComparison.OrdinalIgnoreCase))
            throw new UpdateFailedException($"Meridian {version} wasn't installed: this Manager isn't running as {ExeName}, so it can't replace itself. Nothing changed.");

        CleanUp();
        DeleteFile(NewExe);
        DeleteDir(PayloadNew);

        // 2. Stage next to the Manager.
        try
        {
            File.Copy(update.Exe, NewExe, overwrite: true);
            Installer.CopyDirectory(update.PayloadDir, PayloadNew);
        }
        catch (Exception e)
        {
            DeleteFile(NewExe);
            DeleteDir(PayloadNew);
            throw new UpdateFailedException($"Meridian {version} wasn't installed: the Manager's folder can't be written ({e.Message.TrimEnd('.')}). Nothing changed.", e);
        }

        // 3. Commit next to the Manager: four renames in one folder.
        bool hadPayload = Directory.Exists(Payload);
        try
        {
            if (hadPayload)
                Directory.Move(Payload, PayloadOld);
            Directory.Move(PayloadNew, Payload);
            File.Move(ExePath, OldExe);
            File.Move(NewExe, ExePath);
        }
        catch (Exception e)
        {
            Undo(hadPayload);
            throw new UpdateFailedException($"Meridian {version} wasn't installed: the Manager couldn't replace its own files ({e.Message.TrimEnd('.')}). Nothing changed.", e);
        }

        // 4. The game, exactly like Repair, from the payload now in place.
        if (game != null)
        {
            try
            {
                Installer.InstallOrRepair(game, Payload);
            }
            catch (Exception e)
            {
                Undo(hadPayload);
                string why = e is GameRunningException ? "the game is running" : e.Message.TrimEnd('.');
                throw new UpdateFailedException($"Meridian {version} couldn't go into the game ({why}). This Manager stays {current}; press Repair if the game misbehaves.", e);
            }
        }

        // 5. Restart from the original path.
        try
        {
            var start = new ProcessStartInfo(ExePath) { WorkingDirectory = Dir, UseShellExecute = false };
            foreach (string arg in relaunchArgs)
                start.ArgumentList.Add(arg);
            start.ArgumentList.Add("--after-update");
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            using Process? started = Process.Start(start);
            if (started == null)
                throw new InvalidOperationException("it didn't start");
        }
        catch (Exception e)
        {
            Undo(hadPayload);
            throw new UpdateFailedException(game != null
                ? $"The game has Meridian {version}, but the new Manager couldn't start ({e.Message.TrimEnd('.')}). This Manager stays {current}."
                : $"Meridian {version} wasn't installed: the new Manager couldn't start ({e.Message.TrimEnd('.')}). Nothing changed.", e);
        }
    }

    /// <summary>Puts the original exe and payload back, whatever point the commit reached.</summary>
    private static void Undo(bool hadPayload)
    {
        try
        {
            if (File.Exists(OldExe))
            {
                if (File.Exists(ExePath))
                    File.Move(ExePath, NewExe, overwrite: true);
                File.Move(OldExe, ExePath);
            }
        }
        catch (Exception)
        {
        }
        try
        {
            if (Directory.Exists(PayloadOld))
            {
                DeleteDir(Payload);
                Directory.Move(PayloadOld, Payload);
            }
            else if (!hadPayload)
            {
                DeleteDir(Payload);
            }
        }
        catch (Exception)
        {
        }
        DeleteFile(NewExe);
        DeleteDir(PayloadNew);
    }

    /// <summary>
    /// After a restart: waits for the old process to exit, then removes the leftovers.
    /// Also called on every start (without waiting), in case an earlier clean-up was interrupted.
    /// </summary>
    public static async Task FinishAsync(int? oldPid)
    {
        if (oldPid is { } pid)
        {
            try
            {
                using Process old = Process.GetProcessById(pid);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await old.WaitForExitAsync(timeout.Token);
            }
            catch (Exception)
            {
                // Already gone, or still closing after 30 s: try anyway, a later start retries.
            }
        }
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (CleanUp())
                return;
            await Task.Delay(500);
        }
    }

    /// <summary>True when no leftovers remain.</summary>
    private static bool CleanUp()
    {
        DeleteFile(OldExe);
        DeleteDir(PayloadOld);
        return !File.Exists(OldExe) && !Directory.Exists(PayloadOld);
    }

    private static void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception)
        {
        }
    }

    private static void DeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception)
        {
        }
    }
}
