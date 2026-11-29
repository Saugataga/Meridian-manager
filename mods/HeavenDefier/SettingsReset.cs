using System.Collections;
using System.Reflection;

namespace HeavenDefier;

/// <summary>Every switch back to the game's own way, in one go.</summary>
public sealed partial class Settings
{
    /// <summary>Preferences of the pages, not cheats: a reset leaves them as they are.</summary>
    private static readonly HashSet<string> NotCheats = new() { nameof(ItemAmount), nameof(ItemQuality) };

    private static IEnumerable<PropertyInfo> Switches() =>
        typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && !NotCheats.Contains(p.Name));

    /// <summary>How many switches differ from the game's own way (a list or odds table counts as one).</summary>
    public int SwitchesOn()
    {
        var defaults = new Settings();
        return Switches().Count(p => !Same(p.GetValue(this), p.GetValue(defaults)));
    }

    /// <summary>Puts every switch back to its default. Returns how many were changed.</summary>
    public int ResetSwitches()
    {
        var defaults = new Settings();
        int changed = 0;
        foreach (PropertyInfo p in Switches())
        {
            object? mine = p.GetValue(this), fresh = p.GetValue(defaults);
            if (Same(mine, fresh))
                continue;
            p.SetValue(this, fresh); // the fresh instance's own (empty) collections: nothing shares them
            changed++;
        }
        return changed;
    }

    /// <summary>Values compare by value; lists and tables (HashSet is no ICollection) count as the same only while both are empty.</summary>
    private static bool Same(object? a, object? b) => (a, b) switch
    {
        (string, _) or (_, string) => Equals(a, b),
        (IEnumerable x, IEnumerable y) => !x.GetEnumerator().MoveNext() && !y.GetEnumerator().MoveNext(),
        _ => Equals(a, b),
    };
}
