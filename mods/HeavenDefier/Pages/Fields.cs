using System.Text.RegularExpressions;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>Small pieces the creation pages share: a name field, readable enum names, the target guard.</summary>
internal static class Fields
{
    private static readonly Regex Words = new("(?<=[a-z])(?=[A-Z])", RegexOptions.Compiled);

    /// <summary>"SoulSearing" to "Soul searing", "HiddenWeapon" to "Hidden weapon".</summary>
    public static string Spaced(object value)
    {
        string[] parts = Words.Split(value.ToString() ?? "");
        return string.Join(" ", parts.Select((p, i) => i == 0 ? p : p.ToLowerInvariant()));
    }

    /// <summary>"fast_healing" to "Fast healing".</summary>
    public static string Tag(string tag)
    {
        string s = tag.Replace('_', ' ');
        return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>A row with a text box. What is typed is kept as it is typed; nothing is applied until a button uses it.</summary>
    public static SectionBuilder TextField(this SectionBuilder section, string title, string description, string placeholder,
        Func<string> get, Action<string> set)
    {
        var field = new LineEdit { CustomMinimumSize = new Vector2(220, 0), PlaceholderText = placeholder, Text = get() };
        field.TextChanged += t => set(t);
        return section.Row(title, description, field);
    }

    /// <summary>Runs a one-shot edit on the target (the player, or the NPC chosen) and redraws the game.</summary>
    public static void OnTarget(Action<Cultivation.Sim.Worlds.World, Cultivation.Sim.Characters.Character> action)
    {
        if (Game.World is { } w && Target.Current is not null)
            Target.WithTarget(c => action(w, c));
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }
}
