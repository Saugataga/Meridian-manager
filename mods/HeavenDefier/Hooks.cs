using HarmonyLib;

namespace HeavenDefier;

/// <summary>
/// Applies Harmony patches one feature at a time. If the game changes and a hook no longer fits,
/// only that feature is marked unavailable (and shown greyed out with the reason); everything else
/// keeps working.
/// </summary>
internal static class Hooks
{
    private static readonly Dictionary<string, string> unavailable = new();

    /// <summary>Why a feature is unavailable, or null if it works.</summary>
    public static string? Why(string feature) => unavailable.GetValueOrDefault(feature);

    /// <param name="args">
    /// The target's parameter types, when the game has (or may add) several methods of that name.
    /// Without them a game update that adds an overload makes the name ambiguous and the hook fails.
    /// </param>
    public static void Patch(Harmony harmony, string feature, string target, Type patches,
        string? prefix = null, string? postfix = null, string? finalizer = null, Type[]? args = null)
    {
        if (unavailable.ContainsKey(feature))
            return;
        try
        {
            var method = AccessTools.Method(target, args) ?? throw new MissingMethodException(target);
            harmony.Patch(method,
                prefix: prefix == null ? null : new HarmonyMethod(patches, prefix),
                postfix: postfix == null ? null : new HarmonyMethod(patches, postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(patches, finalizer),
                transpiler: Meridian.MonoHooks.Transpiler);
        }
        catch (Exception e)
        {
            MarkUnavailable(feature, target, e);
        }
    }

    public static void MarkUnavailable(string feature, string target, Exception e)
    {
        string member = target.Split(':', '.').Last();
        unavailable[feature] = $"Unavailable in this game version (the game changed {member}). Check for a Heaven Defier update.";
        HeavenDefierMod.Instance.Log.Warn($"Feature '{feature}' disabled: could not hook {target}: {e.Message}");
    }
}
