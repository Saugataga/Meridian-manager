using System.Reflection;
using Cultivation.Sim.Systems;
using SandboxCultivation;

namespace HeavenDefier.Features;

/// <summary>
/// Deeds (0.13.91+): earned across lives, kept in the game's own user://deeds.json, and opening
/// new starts on the fate screen. Granted here into the same store the game writes.
/// </summary>
internal static class DeedsFeature
{
    private static readonly MethodInfo? SaveMethod =
        typeof(DeedStore).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes);

    public static IReadOnlyList<DeedEntry> All => DeedBook.All;

    public static bool Earned(string id) => DeedStore.Current.Earned.Contains(id);

    public static int EarnedCount => All.Count(d => Earned(d.Id));

    /// <summary>Null when the game's store can't be written (its save method changed).</summary>
    public static string? Why => SaveMethod == null ? "Unavailable in this game version (the game changed how deeds are saved). Check for a Heaven Defier update." : null;

    public static bool Grant(string id)
    {
        bool added = DeedStore.Current.Earned.Add(id);
        if (added)
            Save();
        return added;
    }

    public static int GrantAll()
    {
        int n = All.Count(d => DeedStore.Current.Earned.Add(d.Id));
        if (n > 0)
            Save();
        return n;
    }

    public static bool Forget(string id)
    {
        bool removed = DeedStore.Current.Earned.Remove(id);
        DeedStore.Current.Ironman.Remove(id);
        if (removed)
            Save();
        return removed;
    }

    private static void Save() => SaveMethod?.Invoke(null, null);
}
