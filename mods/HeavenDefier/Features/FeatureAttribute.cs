using System.Reflection;
using HarmonyLib;

namespace HeavenDefier.Features;

/// <summary>
/// Marks a static feature class with a <c>static void Install(Harmony harmony)</c> method.
/// Heaven Defier finds and installs every marked class at load, so adding a feature is just
/// adding a file. Patch through <see cref="Hooks.Patch"/> so a broken hook only greys out
/// that feature.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class FeatureAttribute : Attribute { }

internal static class FeatureRegistry
{
    public static void InstallAll(Harmony harmony)
    {
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.GetCustomAttribute<FeatureAttribute>() != null))
        {
            MethodInfo? install = type.GetMethod("Install", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, new[] { typeof(Harmony) });
            if (install == null)
            {
                HeavenDefierMod.Instance.Log.Error($"Feature {type.Name} has no static Install(Harmony) method");
                continue;
            }
            try
            {
                install.Invoke(null, new object[] { harmony });
            }
            catch (Exception e)
            {
                HeavenDefierMod.Instance.Log.Error($"Feature {type.Name} failed to install", e.InnerException ?? e);
            }
        }
    }
}
