using System.Runtime.InteropServices;

namespace Meridian;

/// <summary>
/// Android's own system log (adb logcat, tag "Meridian"), written through liblog directly: it works
/// before Godot, the log file or anything else is ready, and whatever happens to the process after.
/// </summary>
internal static class AndroidLog
{
    [DllImport("log", EntryPoint = "__android_log_write")]
    private static extern int Write(int priority, string tag, string text);

    private static bool broken;

    public static void Line(string text, bool error = false)
    {
        if (!OperatingSystem.IsAndroid())
            return;
        if (!broken)
        {
            try
            {
                Write(error ? 6 : 4, "Meridian", text);
                return;
            }
            catch (Exception e)
            {
                broken = true;
                Godot.GD.PrintErr($"[Meridian] liblog unavailable: {e.GetType().Name}: {e.Message}");
            }
        }
        try
        {
            if (error)
                Godot.GD.PrintErr("[Meridian] " + text);
            else
                Godot.GD.Print("[Meridian] " + text);
        }
        catch { }
    }
}
