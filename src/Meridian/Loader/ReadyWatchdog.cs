using Godot;

namespace Meridian.Loader;

/// <summary>
/// Mobile only: notices the game's main screen becoming ready without relying on Harmony. If the
/// Harmony postfix on Main._Ready has not fired a few seconds after Main is ready, it raises
/// GameReady itself, so the start-up report still appears and says that patching did not work.
///
/// Meridian starts before Godot's main loop exists, so a thread-pool timer waits for the game's
/// Main node (a plain managed static, safe to read from any thread), then hands over to the main
/// thread with a deferred call (Godot's call queue accepts calls from any thread).
/// </summary>
internal static class ReadyWatchdog
{
    private const int GraceFrames = 180; // ~3 s at 60 fps after Main is ready
    private static System.Threading.Timer? timer;
    private static int ticks;
    private static int attached;
    private static int readyFrames;
    private static SceneTree? tree;

    public static void Start()
    {
        timer = new System.Threading.Timer(_ => Poll(), null, 500, 500);
    }

    private static void Poll()
    {
        try
        {
            if (Game.IsReady || ++ticks > 1200) // ready, or give up after 10 minutes
            {
                timer?.Dispose();
                return;
            }
            if (SandboxCultivation.Main.Instance == null || Interlocked.Exchange(ref attached, 1) == 1)
                return;
            timer?.Dispose();
            Callable.From(Attach).CallDeferred();
        }
        catch (Exception e)
        {
            timer?.Dispose();
            Log.Warn($"Ready watchdog stopped: {e.Message}");
        }
    }

    private static void Attach()
    {
        try
        {
            tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null)
            {
                Log.Warn("Ready watchdog: no scene tree");
                return;
            }
            tree.ProcessFrame += Frame;
        }
        catch (Exception e)
        {
            Log.Warn($"Ready watchdog could not attach: {e.Message}");
        }
    }

    private static void Frame()
    {
        try
        {
            if (Game.IsReady)
            {
                Detach();
                return;
            }
            Node? main = SandboxCultivation.Main.Instance;
            if (main == null || !GodotObject.IsInstanceValid(main) || !main.IsNodeReady())
                return;
            if (++readyFrames < GraceFrames)
                return;
            Detach();
            Log.Warn("Main._Ready finished but Meridian's Harmony postfix never ran; raising GameReady without it.");
            GameHooks.OnGameReady(viaHarmony: false);
        }
        catch (Exception e)
        {
            Detach();
            Log.Error("Ready watchdog failed", e);
        }
    }

    private static void Detach()
    {
        if (tree != null)
            tree.ProcessFrame -= Frame;
        tree = null;
    }
}
