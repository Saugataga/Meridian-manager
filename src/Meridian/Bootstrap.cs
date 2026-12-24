using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Meridian;

/// <summary>
/// Entry point called by the patched game (see Meridian.Patcher). Runs inside the game's .NET
/// startup, before any game code, so it must never throw and must not touch Harmony types until
/// assembly resolution is set up.
/// </summary>
public static class Bootstrap
{
    private static int started;

    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) == 1)
            return;

        AndroidLog.Line("bootstrap: entered");
        try
        {
            // Godot on Android loads assemblies from the APK into memory: Location is then empty or
            // just the bare name ("Meridian.dll"). Only a real file is a location.
            string location = typeof(Bootstrap).Assembly.Location;
            if (!Path.IsPathRooted(location) || !File.Exists(location))
                location = "";
            AndroidLog.Line($"bootstrap: location '{typeof(Bootstrap).Assembly.Location}' -> '{location}'");
            Log.MirrorToGodot = string.IsNullOrEmpty(location);
            MeridianPaths.Init(location);
            AndroidLog.Line($"bootstrap: paths ready, data in {MeridianPaths.MeridianDir}");
            // Harmony's detour engine writes a small native helper to /tmp, which Android lacks.
            if (OperatingSystem.IsAndroid() && Environment.GetEnvironmentVariable("MONOMOD_HelperDropPath") == null)
                Environment.SetEnvironmentVariable("MONOMOD_HelperDropPath", Path.Combine(MeridianPaths.MeridianDir, "native"));
            Log.Init();
            AndroidLog.Line("bootstrap: log file open");
            Log.Info($"Meridian {MeridianInfo.Version} starting ({RuntimeInformationText()})");
            Log.Info($"Loaded from {MeridianPaths.LoadedFrom}; data folder {MeridianPaths.MeridianDir} ({MeridianPaths.DataDirSource})");
            Config.MeridianSettings.Load();
            AndroidLog.Line("bootstrap: settings loaded");
            InstallResolver();
            if (MeridianPaths.IsPacked)
                Loader.BundledMods.Sync();
            if (OperatingSystem.IsAndroid())
            {
                // On Android this runs before the engine is up: compiling any game method that uses
                // Godot types now (as patching does) ends the process. The patched game calls
                // EngineReady from its main scene once the engine runs; the loader starts there.
                waiting = 1;
                Log.Info("Waiting for the engine before loading mods");
                return;
            }
            AndroidLog.Line("bootstrap: starting the loader");
            Run();
            AndroidLog.Line("bootstrap: loader started");
        }
        catch (Exception e)
        {
            // Last line of defence: never take the game down with us.
            AndroidLog.Line($"bootstrap: failed: {e}", error: true);
            try { Log.Error("Meridian failed to start; the game continues without mods.", e); } catch { }
            if (Log.MirrorToGodot)
                try { Godot.GD.PrintErr($"[Meridian] failed to start: {e}"); } catch { }
        }
    }

    private static int waiting;

    /// <summary>
    /// Android: called by the patched game at the start of its main scene's constructor, when the
    /// engine is up. Starts the loader that <see cref="Start"/> held back. Safe to call more than once.
    /// </summary>
    public static void EngineReady()
    {
        if (Interlocked.Exchange(ref waiting, 0) != 1)
            return;
        try
        {
            AndroidLog.Line("bootstrap: engine ready, starting the loader");
            Run();
            AndroidLog.Line("bootstrap: loader started");
        }
        catch (Exception e)
        {
            AndroidLog.Line($"bootstrap: failed: {e}", error: true);
            try { Log.Error("Meridian failed to start; the game continues without mods.", e); } catch { }
        }
    }

    // Separate, non-inlined method so the JIT does not resolve Harmony before the resolver exists.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run() => Loader.ModLoader.Start();

    /// <summary>
    /// Meridian and mods live in the same load context as the game, so they share the game's types.
    /// That context only knows the game's own dependencies, so we teach it to find ours.
    /// </summary>
    private static void InstallResolver()
    {
        AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(typeof(Bootstrap).Assembly)!;
        Log.Info($"Load context: {context.Name ?? context.GetType().Name}");

        context.Resolving += (alc, name) =>
        {
            foreach (string dir in MeridianPaths.AssemblySearchDirs())
            {
                string candidate = Path.Combine(dir, name.Name + ".dll");
                if (File.Exists(candidate))
                    return alc.LoadFromAssemblyPath(candidate);
            }
            return null;
        };
    }

    private static string RuntimeInformationText() =>
        $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}";
}

public static class MeridianInfo
{
    public static Version Version { get; } =
        typeof(MeridianInfo).Assembly.GetName().Version ?? new Version(0, 0, 0);

    /// <summary>Informational version string, e.g. "0.1.0".</summary>
    public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";

    private static bool? mobile;

    /// <summary>True on phones and tablets (Godot's "mobile" feature): no hotkeys, no native windows.</summary>
    public static bool IsMobile => mobile ??= DetectMobile();

    private static bool DetectMobile()
    {
        // For testing the phone layout on a desktop: MERIDIAN_FORCE_MOBILE=1, and MERIDIAN_FORCE_MOBILE_SCALE=2
        // for a phone's UI scale (a portrait window, e.g. --resolution 540x1200, for a phone held upright).
        if (Environment.GetEnvironmentVariable("MERIDIAN_FORCE_MOBILE") == "1")
            return true;
        // Answered from .NET: this is asked at start, and on Android Godot's OS does not exist yet then.
        return OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
    }
}
