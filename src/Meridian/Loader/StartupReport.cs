using System.Runtime.InteropServices;
using System.Text;

namespace Meridian.Loader;

/// <summary>
/// What Meridian found at start, in a few lines: shown on screen on mobile (there is no console)
/// and written to Meridian's log and Godot's log (adb logcat, tag "godot").
/// </summary>
internal static class StartupReport
{
    public sealed record Report(bool Ok, string Text);

    public static Report Build()
    {
        bool harmonyOk = GameHooks.ReadyHooked && GameHooks.ReadyViaHarmony;
        IReadOnlyList<ModInfo> mods = ModLoader.Mods;
        int loaded = mods.Count(m => m.State == ModState.Loaded);

        string harmony = harmonyOk
            ? $"Harmony works: {GameHooks.ReadyHookResult}, and its postfix ran."
            : GameHooks.ReadyHooked
                ? $"Harmony FAILED: {GameHooks.ReadyHookResult}, but the postfix never ran."
                : $"Harmony FAILED: {GameHooks.ReadyHookResult}.";

        string modList = mods.Count == 0
            ? ""
            : " (" + string.Join(", ", mods.Select(m => m.State == ModState.Loaded ? m.Manifest.Name : $"{m.Manifest.Name}: {m.State.ToString().ToLowerInvariant()}{(m.Problem != null ? ", " + m.Problem : "")}")) + ")";

        var text = new StringBuilder()
            .AppendLine($"Meridian {MeridianInfo.VersionText} is running on Ascension Sandbox {Game.Version}.")
            .AppendLine($"Loaded from {MeridianPaths.LoadedFrom}")
            .AppendLine(harmony)
            .AppendLine(ModLoader.SafeMode ? "Safe mode: mods were not loaded." : $"Mods: {loaded} of {mods.Count} loaded{modList}.")
            .AppendLine($"Log: {Path.Combine(MeridianPaths.LogsDir, "meridian.log")}")
            .AppendLine($"Settings: {MeridianPaths.ConfigDir}")
            .Append($"Runtime: {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.OSDescription}")
            .ToString();

        bool ok = harmonyOk && (ModLoader.SafeMode || loaded == mods.Count);
        foreach (string line in text.Split('\n'))
            Log.Info($"[proof] {line.TrimEnd()}");
        // Godot's own log too (Log mirrors there on Android already; this makes sure on any mobile build).
        if (!Log.MirrorToGodot)
            try { Godot.GD.Print("[Meridian proof]\n" + text); } catch { }
        return new Report(ok, text);
    }
}
