using System.Runtime.InteropServices;
using Godot;

namespace Meridian;

/// <summary>
/// Folder layout of a Meridian install.
///
/// Desktop: &lt;game&gt;/Meridian/{mods,logs,config}, next to Meridian.dll.
///
/// Android: Godot does not extract the game's assemblies; it reads them from the APK (the
/// res://.godot/mono/publish/&lt;arch&gt; folder of the pack) into memory, so Meridian.dll has no file
/// path and its folder is read-only. Meridian's writable folder is then
/// &lt;Godot user data dir&gt;/Meridian/{mods,logs,config}, and mods bundled in the APK (under
/// res://.godot/mono/publish/&lt;arch&gt;/Meridian/mods) are copied into its mods folder at start.
/// </summary>
public static class MeridianPaths
{
    public static string MeridianDir { get; private set; } = "";
    public static string GameDir { get; private set; } = "";
    public static string ModsDir => Path.Combine(MeridianDir, "mods");
    public static string LogsDir => Path.Combine(MeridianDir, "logs");
    public static string ConfigDir => Path.Combine(MeridianDir, "config");

    /// <summary>True when Meridian was loaded from the game's pack (Android) rather than from a file.</summary>
    public static bool IsPacked { get; private set; }

    /// <summary>Where Meridian.dll was loaded from: a file path, or a res:// path inside the APK.</summary>
    public static string LoadedFrom { get; private set; } = "";

    /// <summary>On Android, the pack folder holding the game's assemblies (res://.godot/mono/publish/&lt;arch&gt;).</summary>
    public static string PackedAssembliesDir { get; private set; } = "";

    /// <summary>How the writable folder was chosen (for the start-up report).</summary>
    public static string DataDirSource { get; private set; } = "";

    private static readonly List<string> extraSearchDirs = new();

    internal static void Init(string meridianAssemblyPath)
    {
        if (!string.IsNullOrEmpty(meridianAssemblyPath))
        {
            LoadedFrom = Path.GetFullPath(meridianAssemblyPath);
            MeridianDir = Path.GetDirectoryName(LoadedFrom)!;
            GameDir = Path.GetDirectoryName(MeridianDir)!;
            DataDirSource = "next to Meridian.dll";
        }
        else
        {
            IsPacked = true;
            PackedAssembliesDir = "res://.godot/mono/publish/" + ArchitectureName();
            LoadedFrom = PackedAssembliesDir + "/Meridian.dll";
            (GameDir, DataDirSource) = UserDataDir();
            MeridianDir = Path.Combine(GameDir, "Meridian");
        }
        Directory.CreateDirectory(ModsDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(ConfigDir);
    }

    /// <summary>The engine's architecture name, as used in the publish folder ("arm64", "x86_64", ...).</summary>
    private static string ArchitectureName()
    {
        try
        {
            string name = Engine.GetArchitectureName();
            if (!string.IsNullOrEmpty(name))
                return name;
        }
        catch { }
        return RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.Arm => "arm32",
            Architecture.X64 => "x86_64",
            Architecture.X86 => "x86_32",
            _ => "arm64",
        };
    }

    /// <summary>
    /// Godot's user data folder (on Android the app's private files folder). Falls back to the
    /// app's data folder derived from the process name, then to the temp folder.
    /// </summary>
    private static (string Dir, string Source) UserDataDir()
    {
        try
        {
            string dir = OS.GetUserDataDir();
            if (!string.IsNullOrEmpty(dir) && Path.IsPathRooted(dir) && Writable(dir))
                return (dir, "Godot user data folder");
        }
        catch { }

        try
        {
            string package = File.ReadAllText("/proc/self/cmdline").Split('\0', ':')[0].Trim();
            if (package.Length > 0)
            {
                string dir = $"/data/data/{package}/files";
                if (Writable(dir))
                    return (dir, "app files folder (from the process name)");
            }
        }
        catch { }

        return (Path.Combine(Path.GetTempPath(), "meridian-data"), "temp folder (fallback)");
    }

    private static bool Writable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".meridian-probe");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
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
