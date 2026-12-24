using System.Globalization;
using Godot;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// Presets: every switch of Heaven Defier kept under a name, to bring back later or share as text.
/// A preset holds what Reset all switches turns off, nothing more: edits already made stay.
/// </summary>
internal sealed class PresetsPage : IPage
{
    public int Order => 95;
    public string Id => "meridian.heavendefier.presets";
    public string Title => "Presets";
    public string Subtitle => "Keep your switches under a name and bring them back.";

    /// <summary>How many presets the "Apply preset N" hotkeys reach, first in the list first.</summary>
    public const int HotkeySlots = 3;

    private static string typedName = "";
    private static string? chosen;

    /// <summary>The action waiting for a second press ("save:name", "over:name", "delete:name").</summary>
    private static string? asked;

    private static Settings S => HeavenDefierMod.Settings;

    public void Build(PageBuilder page)
    {
        page.Section("Save a preset",
                "A preset holds every switch, speed and odds setting of Heaven Defier: the ones Reset all switches turns off. " +
                "Edits already made, such as stones, realms or items, are not part of it.")
            .Text(() => S.SwitchesOn() is var on && on == 0 ? "Every switch follows the game's own way now." : $"{on} switch{(on == 1 ? "" : "es")} on now.")
            .TextField("Name", "Also the new name when you rename a preset below.", "My preset", () => typedName, t => typedName = t)
            .Button("Save", "Keeps the switches as they are now under this name. A preset of the same name is replaced after a second press.", "Save", SavePressed);

        page.Section("Your presets", "Choose one to act on it below.")
            .Items(List, "Choose", key =>
            {
                chosen = key;
                asked = null;
            }, "No presets yet. Set your switches, give them a name above and press Save.");

        page.Section(() => Chosen() is { } p ? p.Name : "The chosen preset")
            .Text(ChosenText)
            .Button("Apply", "Sets every switch as the preset holds it. Switches it does not hold go back to the game's own way.", "Apply", () =>
                WithChosen(p => ApplyAndTell(p)))
            .Button("Save over it", "Replaces the preset with the switches as they are now. Asks for a second press.", "Save over", () =>
                WithChosen(p =>
                {
                    if (Confirm("over", p, $"Press Save over again to replace {p.Name} with the switches as they are now."))
                        return;
                    Presets.SaveCurrent(p.Name);
                    Ui.Toast($"{p.Name} saved over.", ToastKind.Success);
                }))
            .Button("Rename", "Gives the preset the name typed above.", "Rename", () =>
                WithChosen(p =>
                {
                    string name = typedName.Trim();
                    if (name.Length == 0)
                    {
                        Ui.Toast("Type the new name above first.", ToastKind.Warning);
                        return;
                    }
                    if (Presets.Find(name) is { } other && other != p)
                    {
                        Ui.Toast($"There is already a preset called {other.Name}.", ToastKind.Warning);
                        return;
                    }
                    string old = p.Name;
                    Presets.Rename(p, name);
                    chosen = p.Name;
                    Ui.Toast($"{old} is now {p.Name}.", ToastKind.Success);
                }))
            .Button("Copy as text", "Puts the preset on the clipboard as one line of text, to share with others.", "Copy", () =>
                WithChosen(p =>
                {
                    DisplayServer.ClipboardSet(Presets.ToText(p));
                    Ui.Toast($"{p.Name} copied. Paste it anywhere; others add it with Paste below.", ToastKind.Success);
                }))
            .Button("Delete", "Removes the preset. Your switches stay as they are. Asks for a second press.", "Delete", () =>
                WithChosen(p =>
                {
                    if (Confirm("delete", p, $"Press Delete again to remove {p.Name} for good."))
                        return;
                    Presets.Delete(p);
                    chosen = null;
                    Ui.Toast($"{p.Name} deleted.", ToastKind.Success);
                }));

        page.Section("Shared presets", "A preset someone copied as text.")
            .Button("Paste", "Adds the preset on the clipboard to your list. Nothing changes until you apply it.", "Paste", () =>
            {
                if (Presets.FromText(DisplayServer.ClipboardGet()) is not { } p)
                {
                    Ui.Toast("The clipboard holds no Heaven Defier preset. Copy the whole line and try again.", ToastKind.Warning);
                    return;
                }
                Presets.Add(p);
                chosen = p.Name;
                asked = null;
                Ui.Toast($"{p.Name} added: {Settings.SwitchesOnIn(p)} switch{(Settings.SwitchesOnIn(p) == 1 ? "" : "es")} on. Apply it to use it.", ToastKind.Success);
            });
    }

    /// <summary>Applies a preset and says what came back and what could not. Used by the page and the hotkeys.</summary>
    public static void ApplyAndTell(Preset p)
    {
        PresetReport report = Presets.Apply(p);
        string head = report.On == 0
            ? $"{p.Name} applied: every switch follows the game's own way."
            : $"{p.Name} applied: {report.On} switch{(report.On == 1 ? "" : "es")} on.";
        string notes = report.Notes();
        Ui.Toast(notes.Length == 0 ? head : $"{head} {notes}", notes.Length == 0 ? ToastKind.Success : ToastKind.Warning);
    }

    private static void SavePressed()
    {
        string name = typedName.Trim();
        if (name.Length == 0)
        {
            Ui.Toast("Give the preset a name first.", ToastKind.Warning);
            return;
        }
        if (Presets.Find(name) is { } old && Confirm("save", old, $"Press Save again to replace {old.Name} with the switches as they are now."))
            return;
        bool replaced = Presets.Find(name) != null;
        Preset p = Presets.SaveCurrent(name);
        chosen = p.Name;
        asked = null;
        int on = S.SwitchesOn();
        Ui.Toast($"{p.Name} {(replaced ? "saved over" : "saved")}: {on} switch{(on == 1 ? "" : "es")} on.", ToastKind.Success);
    }

    /// <summary>True when this press only asks: the first press of a lasting change warns, the second does it.</summary>
    private static bool Confirm(string action, Preset p, string warning)
    {
        string key = $"{action}:{p.Name}";
        if (asked == key)
        {
            asked = null;
            return false;
        }
        asked = key;
        Ui.Toast(warning, ToastKind.Warning);
        return true;
    }

    private static Preset? Chosen() => chosen == null ? null : Presets.Find(chosen);

    private static void WithChosen(Action<Preset> action)
    {
        if (Chosen() is { } p)
            action(p);
        else
            Ui.Toast("Choose a preset above first.", ToastKind.Warning);
    }

    private static IReadOnlyList<ListItem> List()
    {
        IReadOnlyList<Preset> all = Presets.All;
        var items = new List<ListItem>(all.Count);
        for (int i = 0; i < all.Count; i++)
        {
            Preset p = all[i];
            string title = p.Name;
            if (S.Matches(p))
                title += "  (as now)";
            if (chosen != null && string.Equals(p.Name, chosen, StringComparison.OrdinalIgnoreCase))
                title += "  (chosen)";
            int on = Settings.SwitchesOnIn(p);
            string desc = $"{(on == 0 ? "Every switch off" : $"{on} switch{(on == 1 ? "" : "es")} on")}. Saved {Saved(p)}.";
            if (i < HotkeySlots)
                desc += $" Hotkey: Apply preset {i + 1}.";
            items.Add(new ListItem(p.Name, title, desc));
        }
        return items;
    }

    private static string ChosenText()
    {
        if (Chosen() is not { } p)
            return "Choose a preset above.";
        string[] on = Settings.OnIn(p).Select(Fields.Spaced).ToArray();
        string text = on.Length == 0 ? "Turns every switch off." : $"Turns on: {string.Join(", ", on)}.";
        if (p.Version.Length > 0 && p.Version != HeavenDefierMod.Instance.Manifest.Version)
            text += $" Saved by Heaven Defier {p.Version}.";
        return text;
    }

    private static string Saved(Preset p) =>
        p.Saved == default ? "some time ago" : p.Saved.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
}
