namespace Meridian.Patcher;

/// <summary>Patches and restores the game assembly of a desktop install, in place.</summary>
public static class DesktopPatcher
{
    public static PatchState GetState(GameInstall game) => GamePatcher.GetState(game.GameAssemblyPath, game.DataDir);

    /// <summary>Patches the game. Returns false if it was already patched.</summary>
    public static bool Patch(GameInstall game)
    {
        byte[] original = File.ReadAllBytes(game.GameAssemblyPath);
        byte[]? patched = GamePatcher.PatchBytes(original, game.DataDir);
        if (patched == null)
        {
            EnsureWritable(game);
            return TurnOffReadyToRun(game);
        }

        EnsureWritable(game);
        TurnOffReadyToRun(game);

        // The file on disk is the game's own, unpatched build (fresh install or a game update):
        // it becomes the backup that Restore puts back.
        File.WriteAllBytes(game.BackupPath, original);

        string temp = game.GameAssemblyPath + ".meridian-tmp";
        try
        {
            File.WriteAllBytes(temp, patched);
            File.Move(temp, game.GameAssemblyPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        return true;
    }

    /// <summary>Puts the original game assembly back. Returns false if there was nothing to restore.</summary>
    public static bool Restore(GameInstall game)
    {
        if (GetState(game) == PatchState.Unpatched)
            return false;
        if (!File.Exists(game.BackupPath))
            throw new PatcherException("The game is patched but the backup is missing. Verify the game files in your launcher to restore it.");

        EnsureWritable(game);
        File.Copy(game.BackupPath, game.GameAssemblyPath, overwrite: true);
        foreach (string path in HookedAssemblies(game))
            RestorePlainIl(game, path);
        return true;
    }

    /// <summary>The game's other assemblies that Heaven Defier and other mods hook.</summary>
    private static IEnumerable<string> HookedAssemblies(GameInstall game) =>
        new[] { "Cultivation.Sim.dll" }.Select(n => Path.Combine(game.DataDir, n)).Where(File.Exists);

    /// <summary>
    /// Rewrites the hooked assemblies that carry ReadyToRun code as plain IL, unchanged otherwise
    /// (see <see cref="ReadyToRun"/>), keeping each original next to it. Returns whether any changed.
    /// </summary>
    private static bool TurnOffReadyToRun(GameInstall game)
    {
        bool changed = false;
        foreach (string path in HookedAssemblies(game))
        {
            byte[] original = File.ReadAllBytes(path);
            if (GamePatcher.PlainIl(original, game.DataDir) is not { } plain)
                continue;
            File.WriteAllBytes(path + ".meridian-original", original);
            WriteReplacing(path, plain);
            changed = true;
        }
        return changed;
    }

    /// <summary>Puts back an original that <see cref="TurnOffReadyToRun"/> replaced (same module id), then drops the backup.</summary>
    private static void RestorePlainIl(GameInstall game, string path)
    {
        string backup = path + ".meridian-original";
        if (!File.Exists(backup))
            return;
        if (!ReadyToRun.IsOn(path) && GamePatcher.Mvid(path, game.DataDir) == GamePatcher.Mvid(backup, game.DataDir))
            File.Copy(backup, path, overwrite: true);
        File.Delete(backup);
    }

    private static void WriteReplacing(string path, byte[] data)
    {
        string temp = path + ".meridian-tmp";
        try
        {
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    /// <summary>Fails early, with a clear message, when the game (or anything else) holds the assembly open.</summary>
    private static void EnsureWritable(GameInstall game)
    {
        try
        {
            using var _ = new FileStream(game.GameAssemblyPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PatcherException("The game's files are in use. Close Ascension Sandbox and try again.");
        }
    }
}
