using System.Collections.Concurrent;
using System.Reflection;

namespace Meridian.Loader;

/// <summary>
/// Tells the player when the game hits the kind of error a mod made for another game version causes:
/// a member that isn't there (MissingMethodException, MissingFieldException), a type that isn't there
/// (TypeLoadException), or a patch the runtime can't compile (InvalidProgramException). The game
/// catches many of these itself and only writes them to its own log (godot.log), so without this the
/// player sees an event that won't answer or a fight that won't start, and Meridian's log stays clean.
///
/// Each distinct error is written to meridian.log once, with the stack and the mods that patch the
/// game methods on it, and shown as a toast in Meridian's window (at most a few per session).
/// </summary>
internal static class GameErrors
{
    private const int MaxToasts = 3;

    private static readonly ConcurrentDictionary<string, bool> seen = new();
    private static readonly ConcurrentQueue<string> toasts = new();
    private static int toasted;

    [ThreadStatic] private static bool inside;

    /// <summary>How many distinct errors were reported this session.</summary>
    public static int Count => seen.Count;

    public static void Install() => AppDomain.CurrentDomain.FirstChanceException += (_, e) => OnException(e.Exception);

    private static void OnException(Exception e)
    {
        if (inside || PatchCheck.Scanning || e is not (MissingMemberException or TypeLoadException or InvalidProgramException))
            return;
        inside = true;
        try
        {
            // Only errors raised inside a patched game method ("Name_Patch1" on the stack) are the
            // game's. Mods also throw these types on purpose and catch them (Heaven Defier throws
            // MissingMethodException when a hook's target is gone, then leaves that switch out).
            string stack = Environment.StackTrace;
            if (!stack.Contains("_Patch", StringComparison.Ordinal))
                return;
            string key = $"{e.GetType().Name}: {e.Message}";
            if (!seen.TryAdd(key, true))
                return;
            string owners = Owners(stack);
            Log.Error($"The game hit an error that a mod made for another game version causes: {key}" +
                      (owners.Length > 0 ? $"\nGame methods on the stack are patched by: {owners}" : "") +
                      $"\n{stack}");
            if (Interlocked.Increment(ref toasted) <= MaxToasts)
                toasts.Enqueue($"The game hit an error{(owners.Length > 0 ? $" in a method patched by {owners}" : "")}: {e.Message} See Meridian/logs/meridian.log.");
        }
        catch
        {
            // Never let the report itself get in the game's way.
        }
        finally
        {
            inside = false;
        }
    }

    /// <summary>The mods whose patches are on the stack (Harmony names a patched method "Name_Patch1").</summary>
    private static string Owners(string stack)
    {
        var owners = new SortedSet<string>(StringComparer.Ordinal);
        foreach (MethodBase method in HarmonyLib.Harmony.GetAllPatchedMethods())
        {
            // A stack trace writes a nested type as Outer.Inner, where FullName has Outer+Inner.
            if (method.DeclaringType == null || !stack.Contains($"{method.DeclaringType.FullName?.Replace('+', '.')}.{method.Name}_Patch", StringComparison.Ordinal))
                continue;
            if (HarmonyLib.Harmony.GetPatchInfo(method) is { } info)
                owners.UnionWith(info.Owners.Where(o => o != GameHooks.HarmonyId));
        }
        return string.Join(", ", owners);
    }

    /// <summary>Shows queued toasts; called every frame on the main thread.</summary>
    public static void Frame()
    {
        while (toasts.TryDequeue(out string? message))
            UI.Ui.Toast(message, UI.ToastKind.Error);
    }
}
