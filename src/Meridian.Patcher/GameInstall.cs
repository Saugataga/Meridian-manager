namespace Meridian.Patcher;

/// <summary>Locates the pieces of an Ascension Sandbox install.</summary>
public sealed class GameInstall
{
    public const string GameAssemblyName = "SandboxCultivation.dll";

    public string GameDir { get; }
    public string DataDir { get; }
    public string GameAssemblyPath => Path.Combine(DataDir, GameAssemblyName);
    public string BackupPath => GameAssemblyPath + ".meridian-original";
    public string MeridianDir => Path.Combine(GameDir, "Meridian");

    private GameInstall(string gameDir, string dataDir)
    {
        GameDir = gameDir;
        DataDir = dataDir;
    }

    public static GameInstall Find(string gameDir)
    {
        gameDir = Path.GetFullPath(gameDir);
        if (!Directory.Exists(gameDir))
            throw new PatcherException($"Folder not found: {gameDir}");

        // data_SandboxCultivation_windows_x86_64, data_SandboxCultivation_linux_x86_64, ...
        string? dataDir = Directory.GetDirectories(gameDir, "data_*")
            .FirstOrDefault(d => File.Exists(Path.Combine(d, GameAssemblyName)));

        if (dataDir == null)
            throw new PatcherException($"This does not look like an Ascension Sandbox folder (no data_*/{GameAssemblyName}): {gameDir}");

        return new GameInstall(gameDir, dataDir);
    }
}

public sealed class PatcherException(string message) : Exception(message);
