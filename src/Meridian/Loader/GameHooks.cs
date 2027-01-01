using Godot;
using HarmonyLib;

namespace Meridian.Loader;

/// <summary>Meridian's own patches on the game, used to drive lifecycle events.</summary>
internal static class GameHooks
{
    public const string HarmonyId = "meridian.core";

    private static object? lastWorld;
    private static object? lastPlayer;

    private const string ReadyTarget = "SandboxCultivation.Main:_Ready";

    /// <summary>Outcome of hooking Main._Ready with Harmony ("Hooked ..." or the error), for the start-up report.</summary>
    internal static string ReadyHookResult { get; private set; } = "not attempted";
    internal static bool ReadyHooked { get; private set; }

    /// <summary>True when GameReady came from the Harmony postfix, false when the mobile watchdog had to step in.</summary>
    internal static bool ReadyViaHarmony { get; private set; }

    public static void Install()
    {
        GameErrors.Install();
        var harmony = new Harmony(HarmonyId);
        ReadyHooked = Hook(harmony, ReadyTarget, nameof(MainReadyPostfix), "GameReady will not fire", out string result);
        ReadyHookResult = result;
        Hook(harmony, "SandboxCultivation.GameSession:Save", nameof(SavePostfix), "Events.Saved will not fire", out _);
        SaveHooks.Install(harmony);
    }

    internal static void InstallFailed(Exception e)
    {
        ReadyHookResult = $"Harmony unavailable: {e.GetType().Name}: {e.Message}";
        Log.Error("Could not set up Harmony; Meridian's hooks are not installed.", e);
    }

    private static bool Hook(Harmony harmony, string target, string postfix, string consequence, out string result)
    {
        try
        {
            var method = AccessTools.Method(target);
            if (method == null)
            {
                result = $"Hook target {target} not found";
                Log.Error($"{result}: {consequence}. Meridian needs an update for this game version.");
                return false;
            }
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(GameHooks), postfix));
            result = $"Hooked {target}";
            Log.Info(result);
            return true;
        }
        catch (Exception e)
        {
            result = $"Could not hook {target}: {e.GetType().Name}: {e.Message}";
            Log.Error($"Could not hook {target}: {consequence}.", e);
            return false;
        }
    }

    private static void MainReadyPostfix() => OnGameReady(viaHarmony: true);

    /// <summary>
    /// The game's main screen is ready. Normally called by the Harmony postfix on Main._Ready; on
    /// mobile the watchdog calls it if that postfix never runs, so the start-up report still shows.
    /// </summary>
    internal static void OnGameReady(bool viaHarmony)
    {
        if (Game.IsReady)
            return;
        Game.IsReady = true;
        ReadyViaHarmony = viaHarmony;
        Game.CaptureVersion();
        Log.Info($"Game ready: Ascension Sandbox {Game.Version}{(viaHarmony ? "" : " (detected without Harmony: the _Ready postfix did not run)")}");

        SceneTree tree = Game.Root!.GetTree();
        tree.ProcessFrame += OnFrame;

        UI.Ui.Start();
        ModLoader.GameReady();
        try
        {
            WritePatchList();
        }
        catch (Exception e)
        {
            Log.Warn($"Could not write the patch list: {e.Message}"); // e.g. Harmony failed to load
        }

        if (MeridianInfo.IsMobile)
            UI.Ui.ShowStartupReport(StartupReport.Build());
    }

    /// <summary>
    /// Writes every game method patched this run, and by whom, to Meridian/logs/patches.txt. The
    /// update check (tools/update-check.ps1) reads it to show which hooked methods a game update changed.
    /// One line per method: "Namespace.Type|Method|ParamType,ParamType|owner,owner".
    /// </summary>
    private static void WritePatchList()
    {
        try
        {
            var lines = new List<string>();
            foreach (System.Reflection.MethodBase method in Harmony.GetAllPatchedMethods())
            {
                Patches? info = Harmony.GetPatchInfo(method);
                if (info == null || method.DeclaringType == null)
                    continue;
                string args = string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name));
                string owners = string.Join(",", info.Owners.Distinct().OrderBy(o => o));
                lines.Add($"{method.DeclaringType.FullName}|{method.Name}|{args}|{owners}");
            }
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(Path.Combine(MeridianPaths.LogsDir, "patches.txt"),
                new[] { $"# Ascension Sandbox {Game.Version}, Meridian {MeridianInfo.VersionText}: {lines.Count} patched methods" }.Concat(lines));
        }
        catch (Exception e)
        {
            Log.Warn($"Could not write the patch list: {e.Message}");
        }
    }

    private static void SavePostfix() => Events.RaiseSaved();

    private static void OnFrame()
    {
        Hotkeys.Poll();

        object? world = Game.World;
        object? player = Game.Player;
        if (!ReferenceEquals(world, lastWorld) || !ReferenceEquals(player, lastPlayer))
        {
            lastWorld = world;
            lastPlayer = player;
            Events.RaiseJourneyChanged();
        }

        Events.RaiseFrame();
        UI.Ui.Frame();
        GameErrors.Frame();
    }
}
