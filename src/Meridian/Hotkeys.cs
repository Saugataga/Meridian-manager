using Godot;
using Meridian.Config;

namespace Meridian;

/// <summary>A key plus modifiers, written like "F8" or "Ctrl+Shift+D".</summary>
public readonly record struct KeyCombo(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    public static readonly KeyCombo None = new(Key.None);

    public bool IsNone => Key == Key.None;

    public override string ToString()
    {
        if (IsNone)
            return "Unbound";
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    public static bool TryParse(string? text, out KeyCombo combo)
    {
        combo = None;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        if (text.Equals("Unbound", StringComparison.OrdinalIgnoreCase))
            return true;

        bool ctrl = false, shift = false, alt = false;
        Key key = Key.None;
        foreach (string raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": ctrl = true; break;
                case "shift": shift = true; break;
                case "alt": alt = true; break;
                default:
                    if (!Enum.TryParse(raw, ignoreCase: true, out key))
                        return false;
                    break;
            }
        }
        if (key == Key.None)
            return false;
        combo = new KeyCombo(key, ctrl, shift, alt);
        return true;
    }

    private static string KeyName(Key key) => key switch
    {
        >= Key.Key0 and <= Key.Key9 => ((int)(key - Key.Key0)).ToString(),
        _ => key.ToString(),
    };

    /// <summary>Modifier keys on their own cannot be a hotkey.</summary>
    public static bool IsModifier(Key key) =>
        key is Key.Ctrl or Key.Shift or Key.Alt or Key.Meta or Key.Capslock;
}

/// <summary>A registered hotkey. Players can rebind it on the Hotkeys page.</summary>
public sealed class Hotkey
{
    public string Id { get; }
    public string Label { get; }
    public string Group { get; }
    public KeyCombo Default { get; }
    public KeyCombo Combo { get; internal set; }
    internal Action Action { get; }
    internal bool WasDown;

    internal Hotkey(string id, string label, string group, KeyCombo defaultCombo, Action action)
    {
        Id = id;
        Label = label;
        Group = group;
        Default = defaultCombo;
        Combo = defaultCombo;
        Action = action;
    }
}

/// <summary>
/// Global hotkeys. They fire while any of the game's windows (including Meridian's) has focus,
/// never while you are in another program.
/// </summary>
public static class Hotkeys
{
    private static readonly List<Hotkey> all = new();

    public static IReadOnlyList<Hotkey> All => all;

    /// <summary>Set while a key is being captured for rebinding, so hotkeys don't fire.</summary>
    internal static bool Suspended { get; set; }

    /// <summary>Registers a hotkey. Call from OnLoad. Ids should be prefixed with your mod id.</summary>
    public static Hotkey Register(string id, string label, KeyCombo defaultCombo, Action action, string group = "General")
    {
        if (all.Any(h => h.Id == id))
            throw new ArgumentException($"Hotkey {id} is already registered.");
        var hotkey = new Hotkey(id, label, group, defaultCombo, action);
        if (MeridianSettings.Current.Hotkeys.TryGetValue(id, out string? saved) && KeyCombo.TryParse(saved, out KeyCombo combo))
            hotkey.Combo = combo;
        all.Add(hotkey);
        return hotkey;
    }

    public static void Rebind(Hotkey hotkey, KeyCombo combo)
    {
        hotkey.Combo = combo;
        if (combo == hotkey.Default)
            MeridianSettings.Current.Hotkeys.Remove(hotkey.Id);
        else
            MeridianSettings.Current.Hotkeys[hotkey.Id] = combo.ToString();
        MeridianSettings.Save();
    }

    /// <summary>Other hotkeys already using this combo.</summary>
    public static IEnumerable<Hotkey> ConflictsWith(Hotkey hotkey) =>
        hotkey.Combo.IsNone ? Enumerable.Empty<Hotkey>() : all.Where(h => h != hotkey && h.Combo == hotkey.Combo);

    internal static void Poll()
    {
        bool ctrl = Input.IsKeyPressed(Key.Ctrl);
        bool shift = Input.IsKeyPressed(Key.Shift);
        bool alt = Input.IsKeyPressed(Key.Alt);

        foreach (Hotkey hotkey in all)
        {
            KeyCombo c = hotkey.Combo;
            bool down = !c.IsNone && Input.IsKeyPressed(c.Key) && c.Ctrl == ctrl && c.Shift == shift && c.Alt == alt;
            if (down && !hotkey.WasDown && !Suspended)
            {
                try
                {
                    hotkey.Action();
                }
                catch (Exception e)
                {
                    Log.Error($"Hotkey {hotkey.Id} failed", e);
                }
            }
            hotkey.WasDown = down;
        }
    }
}
