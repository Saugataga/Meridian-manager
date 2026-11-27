namespace Meridian;

/// <summary>Folder layout of a Meridian install: &lt;game&gt;/Meridian/{mods,logs,config}.</summary>
public static class MeridianPaths
{
    public static string MeridianDir { get; private set; } = "";
    public static string GameDir { get; private set; } = "";
    public static string ModsDir => Path.Combine(MeridianDir, "mods");
    public static string LogsDir => Path.Combine(MeridianDir, "logs");
    public static string ConfigDir => Path.Combine(MeridianDir, "config");

    private static readonly List<string> extraSearchDirs = new();

    internal static void Init(string meridianAssemblyPath)
    {
        MeridianDir = Path.GetDirectoryName(Path.GetFullPath(meridianAssemblyPath))!;
        GameDir = Path.GetDirectoryName(MeridianDir)!;
        Directory.CreateDirectory(ModsDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(ConfigDir);
    }

    internal static void AddAssemblySearchDir(string dir)
    {
        lock (extraSearchDirs)
            if (!extraSearchDirs.Contains(dir))
                extraSearchDirs.Add(dir);
    }

    internal static IEnumerable<string> AssemblySearchDirs()
    {
        yield return MeridianDir;
        string[] extra;
        lock (extraSearchDirs)
            extra = extraSearchDirs.ToArray();
        foreach (string dir in extra)
            yield return dir;
    }
}
