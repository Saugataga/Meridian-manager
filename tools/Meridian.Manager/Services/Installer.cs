using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Meridian.Patcher;

namespace Meridian.Manager.Services;

public enum InstallState
{
    Checking,
    GameNotFound,
    NotInstalled,
    Installed,
    /// <summary>Meridian's files are present but the game assembly is not hooked (usually a game update).</summary>
    NeedsRepair,
    /// <summary>Installed, but the payload this Manager carries is newer.</summary>
    OutOfDate,
    /// <summary>The game could not be read (unexpected build, unreadable files).</summary>
    Error,
    /// <summary>The Meridian this Manager carries is built for a newer .NET than the game runs on (an older game).</summary>
    Incompatible,
}

public sealed record GameStatus(
    InstallState State,
    GameInstall? Game,
    string? GameVersion,
    string? InstalledMeridian,
    string? PayloadMeridian,
    PatchState? Patch,
    string? Problem);

/// <summary>Reads and changes a Meridian install: status, install/repair/update, uninstall.</summary>
public static class Installer
{
    public static readonly string[] LoaderFiles = ["Meridian.dll", "0Harmony.dll", "Meridian.pdb", "Meridian.xml"];

    /// <summary>Bundled files next to the Manager: payload/Meridian.dll, payload/0Harmony.dll, payload/mods/&lt;id&gt;/.</summary>
    public static string PayloadDir => Path.Combine(AppContext.BaseDirectory, "payload");

    public static bool HasPayload => File.Exists(Path.Combine(PayloadDir, "Meridian.dll"));

    public static string? PayloadVersion => HasPayload ? AssemblyVersion(Path.Combine(PayloadDir, "Meridian.dll")) : null;

    public static string? PayloadHarmonyVersion =>
        File.Exists(Path.Combine(PayloadDir, "0Harmony.dll")) ? AssemblyVersion(Path.Combine(PayloadDir, "0Harmony.dll")) : null;

    public static string ModsDir(GameInstall game) => Path.Combine(game.MeridianDir, "mods");
    public static string LogsDir(GameInstall game) => Path.Combine(game.MeridianDir, "logs");
    public static string ConfigDir(GameInstall game) => Path.Combine(game.MeridianDir, "config");

    public static GameStatus GetStatus(GameInstall game)
    {
        string? gameVersion = GameVersion(game);
        string loader = Path.Combine(game.MeridianDir, "Meridian.dll");
        string? installed = File.Exists(loader) ? AssemblyVersion(loader) ?? "unknown" : null;
        string? payload = PayloadVersion;

        PatchState patch;
        try
        {
            patch = DesktopPatcher.GetState(game);
        }
        catch (Exception e)
        {
            return new GameStatus(InstallState.Error, game, gameVersion, installed, payload, null, e.Message);
        }

        if (Incompatibility(game) is { } why)
            return new GameStatus(InstallState.Incompatible, game, gameVersion, installed, payload, patch, why);

        InstallState state;
        string? problem = null;
        if (installed == null)
            state = patch == PatchState.Patched ? InstallState.NeedsRepair : InstallState.NotInstalled;
        else if (patch == PatchState.Unpatched)
            state = InstallState.NeedsRepair;
        else if (payload != null && IsNewer(payload, installed))
            state = InstallState.OutOfDate;
        else if (PendingModPatches(game) is { } pending)
        {
            // A mod that changes the game's files was added, changed, or turned on or off outside the Manager.
            state = InstallState.NeedsRepair;
            problem = pending;
        }
        else
            state = InstallState.Installed;

        return new GameStatus(state, game, gameVersion, installed, payload, patch, problem);
    }

    private static string? PendingModPatches(GameInstall game)
    {
        try
        {
            return DesktopPatcher.PendingModPatches(game);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Patches the game again for its mods' install-time patchers, if Meridian is installed (an
    /// install or repair patches anyway). Returns null when nothing was run.
    /// </summary>
    public static PatchResult? RepatchForMods(GameInstall game)
    {
        if (!File.Exists(Path.Combine(game.MeridianDir, "Meridian.dll")) || DesktopPatcher.GetState(game) != PatchState.Patched)
            return null;
        return DesktopPatcher.Patch(game);
    }

    /// <summary>
    /// Install, repair and update are one operation: copy the payload, then (re)apply the hook. Idempotent.
    /// <paramref name="payloadDir"/> is another payload to install from (a Manager update's, before it replaces ours).
    /// </summary>
    public static void InstallOrRepair(GameInstall game, string? payloadDir = null)
    {
        GameProcess.ThrowIfRunning(game);
        payloadDir ??= PayloadDir;
        if (Incompatibility(game, payloadDir) is { } why)
            throw new InvalidOperationException(why);
        bool hasPayload = File.Exists(Path.Combine(payloadDir, "Meridian.dll"));
        bool loaderPresent = File.Exists(Path.Combine(game.MeridianDir, "Meridian.dll"));
        if (!hasPayload && !loaderPresent)
            throw new InvalidOperationException("This copy of Meridian Manager has no payload folder, so there is nothing to install. Download the full release.");

        if (hasPayload)
        {
            Directory.CreateDirectory(game.MeridianDir);
            foreach (string file in Directory.GetFiles(payloadDir))
                File.Copy(file, Path.Combine(game.MeridianDir, Path.GetFileName(file)), overwrite: true);

            string payloadMods = Path.Combine(payloadDir, "mods");
            if (Directory.Exists(payloadMods))
                foreach (string modDir in Directory.GetDirectories(payloadMods))
                    InstallBundledMod(game, modDir, force: false);
        }

        Directory.CreateDirectory(ModsDir(game));
        Directory.CreateDirectory(LogsDir(game));
        Directory.CreateDirectory(ConfigDir(game));

        DesktopPatcher.Patch(game);
    }

    /// <summary>
    /// Why the Meridian in <paramref name="payloadDir"/> can't run in this game, or null if it can.
    /// Meridian compiles against the game's own files, so it is built for the .NET the game runs on
    /// (Ascension Sandbox moved from .NET 8 to .NET 9 in 0.13.71). A Meridian built for a newer .NET
    /// than the game's never loads, and the game would simply start without mods.
    /// </summary>
    public static string? Incompatibility(GameInstall game, string? payloadDir = null)
    {
        string dll = Path.Combine(payloadDir ?? PayloadDir, "Meridian.dll");
        int? needs = File.Exists(dll) ? DotNetMajorOf(dll) : null;
        int? has = GameDotNetMajor(game);
        if (needs == null || has == null || needs <= has)
            return null;
        string firstGame = needs switch { 9 => "0.13.71", _ => "a newer version" };
        return $"This Meridian is made for Ascension Sandbox {firstGame} or newer (it runs on .NET {needs}; this game runs on .NET {has}). " +
               "Update the game, or use the Meridian release made for this version.";
    }

    /// <summary>The .NET major version an assembly was built against, from its System.Runtime reference.</summary>
    private static int? DotNetMajorOf(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader md = pe.GetMetadataReader();
            foreach (AssemblyReferenceHandle handle in md.AssemblyReferences)
            {
                AssemblyReference reference = md.GetAssemblyReference(handle);
                if (md.GetString(reference.Name) == "System.Runtime")
                    return reference.Version.Major;
            }
        }
        catch (Exception)
        {
            // Unreadable: don't block on it.
        }
        return null;
    }

    /// <summary>The .NET major version the game runs on: "tfm": "net9.0" in its runtimeconfig.</summary>
    private static int? GameDotNetMajor(GameInstall game)
    {
        try
        {
            string config = Path.Combine(game.DataDir, "SandboxCultivation.runtimeconfig.json");
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(config));
            string tfm = doc.RootElement.GetProperty("runtimeOptions").GetProperty("tfm").GetString() ?? "";
            return int.TryParse(tfm.Replace("net", "").Split('.')[0], out int major) ? major : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Copies the bundled mods back (the "Put back Heaven Defier" action on an empty mod list).</summary>
    public static int RestoreBundledMods(GameInstall game)
    {
        GameProcess.ThrowIfRunning(game);
        string payloadMods = Path.Combine(PayloadDir, "mods");
        if (!Directory.Exists(payloadMods))
            return 0;
        int count = 0;
        foreach (string modDir in Directory.GetDirectories(payloadMods))
            if (InstallBundledMod(game, modDir, force: true))
                count++;
        return count;
    }

    public static IReadOnlyList<ModInfo> BundledMods()
    {
        string payloadMods = Path.Combine(PayloadDir, "mods");
        if (!Directory.Exists(payloadMods))
            return [];
        return Directory.GetDirectories(payloadMods).Select(ModStore.ReadManifest).OfType<ModInfo>().ToList();
    }

    /// <summary>Copies one bundled mod unless a same-or-newer version is already installed (or force).</summary>
    private static bool InstallBundledMod(GameInstall game, string bundledDir, bool force)
    {
        ModInfo? bundled = ModStore.ReadManifest(bundledDir);
        if (bundled == null)
            return false;

        ModInfo? existing = ModStore.List(game).FirstOrDefault(m => m.Id.Equals(bundled.Id, StringComparison.OrdinalIgnoreCase));
        if (!force && existing != null && !IsNewer(bundled.Version, existing.Version))
            return false;

        string target = existing?.Directory ?? Path.Combine(ModsDir(game), bundled.Id);
        CopyDirectory(bundledDir, target);
        return true;
    }

    /// <summary>Puts the original game assembly back and removes the loader. Mods, config and logs go only if asked.</summary>
    public static void Uninstall(GameInstall game, bool deleteEverything)
    {
        GameProcess.ThrowIfRunning(game);
        DesktopPatcher.Restore(game);

        if (deleteEverything)
        {
            if (Directory.Exists(game.MeridianDir))
                Directory.Delete(game.MeridianDir, recursive: true);
            return;
        }
        foreach (string name in LoaderFiles)
        {
            string path = Path.Combine(game.MeridianDir, name);
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    public static string? GameVersion(GameInstall game)
    {
        string? exe = GameProcess.FindExecutable(game);
        if (exe != null && OperatingSystem.IsWindows())
        {
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(exe);
                string? v = info.ProductVersion ?? info.FileVersion;
                if (!string.IsNullOrWhiteSpace(v))
                    return ShortVersion(v);
            }
            catch (Exception)
            {
            }
        }
        // Elsewhere (or no version resource): the loader logs it once the game is up.
        return LogReader.GameVersionFromLog(game);
    }

    public static string? AssemblyVersion(string path)
    {
        try
        {
            Version? v = AssemblyName.GetAssemblyName(path).Version;
            return v == null ? null : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ShortVersion(string v)
    {
        string core = v.Split('+', ' ')[0];
        return System.Version.TryParse(core, out Version? parsed) && parsed.Revision <= 0
            ? $"{parsed.Major}.{parsed.Minor}.{Math.Max(parsed.Build, 0)}"
            : core;
    }

    public static bool IsNewer(string? candidate, string? than)
    {
        Version? a = ParseVersion(candidate), b = ParseVersion(than);
        return a != null && (b == null || a > b);
    }

    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        string core = text.Split('-', '+')[0].Trim().TrimStart('v', 'V');
        if (!System.Version.TryParse(core.Contains('.') ? core : core + ".0", out Version? v))
            return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
    }

    public static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        foreach (string dir in Directory.GetDirectories(from))
            CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
