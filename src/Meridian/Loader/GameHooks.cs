using HarmonyLib;

namespace Meridian.Loader;

/// <summary>Meridian's own patches on the game, used to drive lifecycle events.</summary>
internal static class GameHooks
{
    public const string HarmonyId = "meridian.core";

    public static void Install()
    {
        var harmony = new Harmony(HarmonyId);
        var ready = AccessTools.Method("SandboxCultivation.Main:_Ready");
        if (ready == null)
        {
            Log.Error("Hook target SandboxCultivation.Main._Ready not found: GameReady will not fire. Meridian needs an update for this game version.");
            return;
        }
        harmony.Patch(ready, postfix: new HarmonyMethod(typeof(GameHooks), nameof(MainReadyPostfix)));
        Log.Info("Hooked SandboxCultivation.Main._Ready");
    }

    private static void MainReadyPostfix()
    {
        if (Game.IsReady)
            return;
        Game.IsReady = true;
        Game.CaptureVersion();
        Log.Info($"Game ready: Ascension Sandbox {Game.Version}");
        ModLoader.GameReady();
    }
}
