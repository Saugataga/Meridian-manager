using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;
using Meridian.Config;

namespace Meridian.Loader;

public enum ModState { Loaded, Failed, Skipped, Disabled }

/// <summary>A discovered mod and what happened to it.</summary>
public sealed class ModInfo
{
    public ModManifest Manifest { get; }
    public string Directory { get; }
    public ModState State { get; internal set; } = ModState.Skipped;
    public string? Problem { get; internal set; }
    public Mod? Instance { get; internal set; }

    internal ModInfo(ModManifest manifest, string directory)
    {
        Manifest = manifest;
        Directory = directory;
    }
}

/// <summary>Finds, orders, loads and isolates mods.</summary>
public static class ModLoader
{
    private static readonly List<ModInfo> mods = new();
    private static readonly Dictionary<Assembly, string> modAssemblies = new();

    /// <summary>Every mod Meridian found this run, in load order, with its state.</summary>
    public static IReadOnlyList<ModInfo> Mods => mods;

    /// <summary>Set MERIDIAN_SAFE_MODE=1 or launch with --meridian-safe to start without mods.</summary>
    public static bool SafeMode { get; private set; }

    internal static void Start()
    {
        SafeMode = Environment.GetEnvironmentVariable("MERIDIAN_SAFE_MODE") == "1"
            || Environment.GetCommandLineArgs().Contains("--meridian-safe");

        // Mobile: notice the game becoming ready even if Harmony cannot load or patch, so the
        // start-up report can say what went wrong.
        if (MeridianInfo.IsMobile)
            ReadyWatchdog.Start();
        try
        {
            GameHooks.Install();
        }
        catch (Exception e)
        {
            // Install itself failed to compile or run: 0Harmony.dll missing or unusable on this runtime.
            GameHooks.InstallFailed(e);
        }
        UI.Ui.Init();

        if (SafeMode)
        {
            Log.Warn("Safe mode: mods are not loaded.");
            return;
        }

        List<ModInfo> found = Discover();
        mods.AddRange(Order(found));
        foreach (ModInfo mod in mods)
            Load(mod);

        int loaded = mods.Count(m => m.State == ModState.Loaded);
        Log.Info($"{loaded} of {mods.Count} mod(s) loaded.");
    }

    internal static void GameReady()
    {
        foreach (ModInfo mod in mods.Where(m => m.State == ModState.Loaded && m.Instance != null))
            Guard(mod, "OnGameReady", () => mod.Instance!.OnGameReady());
        Events.RaiseGameReady();
    }

    private static List<ModInfo> Discover()
    {
        var found = new List<ModInfo>();
        foreach (string dir in System.IO.Directory.GetDirectories(MeridianPaths.ModsDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                Log.Warn($"Ignoring {Path.GetFileName(dir)}: no manifest.json");
                continue;
            }
            try
            {
                found.Add(new ModInfo(ModManifest.Read(manifestPath), dir));
            }
            catch (Exception e)
            {
                Log.Error($"Ignoring {Path.GetFileName(dir)}: bad manifest.json: {e.Message}");
            }
        }

        // Duplicate ids: keep the first, skip the rest.
        foreach (var group in found.GroupBy(m => m.Manifest.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            foreach (ModInfo dup in group.Skip(1))
            {
                dup.Problem = $"Duplicate id {dup.Manifest.Id} (also in {Path.GetFileName(group.First().Directory)})";
                Log.Error($"Skipping {Path.GetFileName(dup.Directory)}: {dup.Problem}");
            }
        return found.Where(m => m.Problem == null).ToList();
    }

    /// <summary>Dependencies first; otherwise alphabetical. Mods with missing requirements or cycles are skipped.</summary>
    private static List<ModInfo> Order(List<ModInfo> found)
    {
        var byId = found.ToDictionary(m => m.Manifest.Id, StringComparer.OrdinalIgnoreCase);

        var disabled = new HashSet<string>(MeridianSettings.Current.DisabledMods, StringComparer.OrdinalIgnoreCase);
        foreach (ModInfo mod in found)
        {
            if (disabled.Contains(mod.Manifest.Id))
            {
                mod.Problem = "turned off";
                continue;
            }
            if (!Versions.AtLeast(MeridianInfo.VersionText, mod.Manifest.MinMeridianVersion))
                mod.Problem = $"needs Meridian {mod.Manifest.MinMeridianVersion} or newer (you have {MeridianInfo.VersionText})";
            if (mod.Manifest.Patcher != null)
                mod.Problem ??= PatchRecordView.Problem(mod.Manifest);

            foreach (ModDependency dep in mod.Manifest.Dependencies.Where(d => !d.Optional))
            {
                if (!byId.TryGetValue(dep.Id, out ModInfo? target))
                    mod.Problem ??= $"needs mod {dep.Id}, which is not installed";
                else if (!Versions.AtLeast(target.Manifest.Version, dep.Version))
                    mod.Problem ??= $"needs {dep.Id} {dep.Version} or newer (installed: {target.Manifest.Version})";
            }
        }

        // Skipping spreads to dependants.
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (ModInfo mod in found.Where(m => m.Problem == null))
                foreach (ModDependency dep in mod.Manifest.Dependencies.Where(d => !d.Optional))
                    if (byId[dep.Id].Problem != null)
                    {
                        mod.Problem = $"its dependency {dep.Id} was skipped";
                        changed = true;
                        break;
                    }
        }

        var ordered = new List<ModInfo>();
        var visiting = new HashSet<ModInfo>();
        var done = new HashSet<ModInfo>();

        bool Visit(ModInfo mod)
        {
            if (done.Contains(mod))
                return true;
            if (!visiting.Add(mod))
                return false; // cycle
            foreach (ModDependency dep in mod.Manifest.Dependencies)
                if (byId.TryGetValue(dep.Id, out ModInfo? target) && target.Problem == null && !Visit(target))
                {
                    mod.Problem ??= $"dependency cycle through {dep.Id}";
                    return false;
                }
            visiting.Remove(mod);
            done.Add(mod);
            ordered.Add(mod);
            return true;
        }

        foreach (ModInfo mod in found.Where(m => m.Problem == null))
            Visit(mod);

        foreach (ModInfo mod in ordered.Where(m => m.Problem == null))
            foreach (ModInfo other in ordered.Where(o => o.Problem == null && o != mod))
                if (mod.Manifest.Conflicts.Contains(other.Manifest.Id, StringComparer.OrdinalIgnoreCase))
                    Log.Warn($"{mod.Manifest} says it does not work with {other.Manifest}. Both are on; turn one off in Meridian Manager.");

        foreach (ModInfo mod in found.Where(m => m.Problem != null))
        {
            if (disabled.Contains(mod.Manifest.Id))
            {
                mod.State = ModState.Disabled;
                Log.Info($"{mod.Manifest} is turned off");
                continue;
            }
            mod.State = ModState.Skipped;
            Log.Warn($"Skipping {mod.Manifest}: {mod.Problem}");
        }

        // Skipped mods are still listed (for the Manager), after the loadable ones.
        return ordered.Where(m => m.Problem == null).Concat(found.Where(m => m.Problem != null)).ToList();
    }

    private static void Load(ModInfo mod)
    {
        if (mod.Problem != null)
            return;

        ModManifest manifest = mod.Manifest;
        Log.Info($"Loading {manifest}");

        if (string.IsNullOrWhiteSpace(manifest.Assembly))
        {
            mod.State = ModState.Loaded; // content-only mod
            return;
        }

        string assemblyPath = Path.Combine(mod.Directory, manifest.Assembly);
        if (!File.Exists(assemblyPath))
        {
            Fail(mod, $"assembly {manifest.Assembly} not found");
            return;
        }

        try
        {
            MeridianPaths.AddAssemblySearchDir(mod.Directory);
            AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(typeof(ModLoader).Assembly)!;
            Assembly assembly = context.LoadFromAssemblyPath(Path.GetFullPath(assemblyPath));
            lock (modAssemblies)
                modAssemblies[assembly] = manifest.Id;
            ReportMissingMembers(manifest, assembly);

            Type[] entryTypes = assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Mod)) && !t.IsAbstract).ToArray();
            if (entryTypes.Length != 1)
            {
                Fail(mod, entryTypes.Length == 0
                    ? $"{manifest.Assembly} has no class deriving from Meridian.Mod"
                    : $"{manifest.Assembly} has {entryTypes.Length} classes deriving from Meridian.Mod; it needs exactly one");
                return;
            }

            var instance = (Mod)Activator.CreateInstance(entryTypes[0])!;
            instance.Manifest = manifest;
            instance.Log = new ModLog(manifest.Id);
            instance.Harmony = new Harmony(manifest.Id);
            instance.Directory = mod.Directory;
            mod.Instance = instance;
            mod.State = ModState.Loaded;
        }
        catch (Exception e)
        {
            Fail(mod, "could not load its assembly", e);
            return;
        }

        Guard(mod, "OnLoad", () => mod.Instance!.OnLoad());
    }

    /// <summary>
    /// Lists, once at load, what a mod's code names that this game version doesn't have (a mod built
    /// for another version). The mod still loads; its patches are checked one by one as they go in
    /// (<see cref="PatchCheck"/>), and other code that names a missing member fails only when run.
    /// </summary>
    private static void ReportMissingMembers(ModManifest manifest, Assembly assembly)
    {
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<string> missing = PatchCheck.Audit(assembly);
            if (missing.Count == 0)
            {
                Log.Debug($"{manifest.Id}: every game member it names is here ({watch.ElapsedMilliseconds} ms).");
                return;
            }
            Log.Warn($"{manifest} was built for another game version: {missing.Count} of its methods name game members this version lacks. " +
                     "Patches that need them are left out; look for an update of the mod.\n  " + string.Join("\n  ", missing.Take(30)) +
                     (missing.Count > 30 ? $"\n  ...and {missing.Count - 30} more" : ""));
        }
        catch (Exception e)
        {
            Log.Debug($"Could not check {manifest.Id} against this game version: {e.Message}");
        }
    }

    /// <summary>The id of the mod whose assembly this is, or null.</summary>
    internal static string? ModIdOf(Assembly assembly)
    {
        lock (modAssemblies)
            return modAssemblies.GetValueOrDefault(assembly);
    }

    /// <summary>Calls every loaded mod; a mod that throws is logged and stays loaded.</summary>
    internal static void ForEachLoaded(string what, Action<Mod> action)
    {
        foreach (ModInfo mod in mods.Where(m => m.State == ModState.Loaded && m.Instance != null))
        {
            try
            {
                action(mod.Instance!);
            }
            catch (Exception e)
            {
                Log.Error($"{mod.Manifest} failed in {what}.", e);
            }
        }
    }

    /// <summary>Turns a mod on or off for the next start.</summary>
    public static void SetEnabled(string modId, bool enabled)
    {
        List<string> list = MeridianSettings.Current.DisabledMods;
        list.RemoveAll(id => id.Equals(modId, StringComparison.OrdinalIgnoreCase));
        if (!enabled)
            list.Add(modId);
        MeridianSettings.Save();
    }

    public static bool IsEnabled(string modId) =>
        !MeridianSettings.Current.DisabledMods.Contains(modId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs mod code; on failure, removes the mod's patches and marks it failed.</summary>
    private static void Guard(ModInfo mod, string phase, Action action)
    {
        if (mod.State != ModState.Loaded)
            return;
        try
        {
            action();
        }
        catch (Exception e)
        {
            Fail(mod, $"{phase} threw", e);
        }
    }

    private static void Fail(ModInfo mod, string problem, Exception? e = null)
    {
        mod.State = ModState.Failed;
        mod.Problem = problem;
        Log.Error($"{mod.Manifest} disabled: {problem}", e);
        try
        {
            mod.Instance?.Harmony.UnpatchAll(mod.Manifest.Id);
        }
        catch (Exception unpatch)
        {
            Log.Error($"Could not remove {mod.Manifest.Id}'s patches", unpatch);
        }
    }
}
