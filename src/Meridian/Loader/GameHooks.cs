using Godot;
using HarmonyLib;

namespace Meridian.Loader;

/// <summary>Meridian's own patches on the game, used to drive lifecycle events.</summary>
internal static class GameHooks
{
    public const string HarmonyId = "meridian.core";

    private static object? lastWorld;
    private static object? lastPlayer;

    public static void Install()
    {
        GameErrors.Install();
        var harmony = new Harmony(HarmonyId);
        Hook(harmony, "SandboxCultivation.Main:_Ready", nameof(MainReadyPostfix), "GameReady will not fire");
        Hook(harmony, "SandboxCultivation.GameSession:Save", nameof(SavePostfix), "Events.Saved will not fire");
        SaveHooks.Install(harmony);
    }

    private static void Hook(Harmony harmony, string target, string postfix, string consequence)
    {
        try
        {
            var method = AccessTools.Method(target);
            if (method == null)
            {
                Log.Error($"Hook target {target} not found: {consequence}. Meridian needs an update for this game version.");
                return;
            }
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(GameHooks), postfix));
            Log.Info($"Hooked {target}");
        }
        catch (Exception e)
        {
            Log.Error($"Could not hook {target}: {consequence}.", e);
        }
    }

    private static void MainReadyPostfix()
    {
        if (Game.IsReady)
            return;
        Game.IsReady = true;
        Game.CaptureVersion();
        Log.Info($"Game ready: Ascension Sandbox {Game.Version}");

        SceneTree tree = Game.Root!.GetTree();
        tree.ProcessFrame += OnFrame;

        UI.Ui.Start();
        ModLoader.GameReady();
        WritePatchList();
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
