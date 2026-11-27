using Godot;
using Meridian.Config;
using Meridian.Loader;

namespace Meridian.UI;

/// <summary>Meridian's own pages: Mods, Hotkeys, Settings.</summary>
internal static class BuiltinPages
{
    private static bool registered;

    public static void Register()
    {
        if (registered)
            return;
        registered = true;

        Ui.AddPage("meridian.mods", "Mods", Ui.MeridianGroup, BuildMods,
            "What Meridian found in Meridian/mods. Turning a mod on or off takes effect the next time you start the game.");
        Ui.AddPage("meridian.hotkeys", "Hotkeys", Ui.MeridianGroup, BuildHotkeys,
            "Click a key, then press the new one. Esc cancels, Backspace clears. The game already uses F1-F12, Enter, Esc, the number keys and most letters.");
        Ui.AddPage("meridian.settings", "Settings", Ui.MeridianGroup, BuildSettings);
    }

    private static void BuildMods(PageBuilder page)
    {
        IReadOnlyList<ModInfo> mods = ModLoader.Mods;
        int running = mods.Count(m => m.State == ModState.Loaded);
        SectionBuilder section = page.Section("Installed",
            mods.Count == 0
                ? "No mods installed. Put a mod's folder inside Meridian/mods and restart the game."
                : $"{running} of {mods.Count} running." + (ModLoader.SafeMode ? " Safe mode is on: no mods were loaded." : ""));

        foreach (ModInfo mod in mods)
        {
            ModManifest m = mod.Manifest;
            var lines = new List<string>();
            if (!string.IsNullOrEmpty(m.Description))
                lines.Add(m.Description);
            lines.Add($"{StateText(mod)}  ·  version {m.Version}" + (string.IsNullOrEmpty(m.Author) ? "" : $"  ·  by {m.Author}"));

            section.Toggle(m.Name, string.Join("\n", lines),
                () => ModLoader.IsEnabled(m.Id),
                on =>
                {
                    ModLoader.SetEnabled(m.Id, on);
                    Ui.Toast($"{m.Name} will be {(on ? "on" : "off")} after you restart the game.", ToastKind.Warning);
                });
        }
    }

    private static string StateText(ModInfo mod) => mod.State switch
    {
        ModState.Loaded => "Running",
        ModState.Disabled => "Off",
        ModState.Failed => $"Failed: {mod.Problem}",
        _ => $"Not loaded: {mod.Problem}",
    };

    private static void BuildHotkeys(PageBuilder page)
    {
        foreach (IGrouping<string, Hotkey> group in Hotkeys.All.GroupBy(h => h.Group))
        {
            SectionBuilder section = page.Section(group.Key);
            foreach (Hotkey hotkey in group)
            {
                Button keyButton = SectionBuilder.MakeButton("");
                keyButton.ThemeTypeVariation = Styles.KeyField;
                keyButton.CustomMinimumSize = new Vector2(150, 0);
                Button reset = SectionBuilder.MakeButton("Reset");
                reset.TooltipText = $"Back to {hotkey.Default}";
                void ShowCombo() => ShowKey(keyButton, hotkey.Combo);
                ShowCombo();

                keyButton.Pressed += () =>
                {
                    keyButton.Text = "press a key…";
                    keyButton.AddThemeColorOverride("font_color", UiColors.Parchment);
                    Ui.CaptureKey(combo =>
                    {
                        if (combo is KeyCombo chosen)
                        {
                            Hotkeys.Rebind(hotkey, chosen);
                            Hotkey? clash = Hotkeys.ConflictsWith(hotkey).FirstOrDefault();
                            Ui.Toast(clash == null
                                    ? $"{hotkey.Label}: {chosen}"
                                    : $"{chosen} is also used by \"{clash.Label}\": both will run.",
                                clash == null ? ToastKind.Success : ToastKind.Warning);
                        }
                        ShowCombo();
                    });
                };
                reset.Pressed += () =>
                {
                    Hotkeys.Rebind(hotkey, hotkey.Default);
                    ShowCombo();
                };
                section.Row(hotkey.Label, "", SectionBuilder.HBox(6, keyButton, reset));
            }
        }
    }

    /// <summary>A bound key reads in gold; "unbound" is dimmed so it isn't mistaken for a key.</summary>
    private static void ShowKey(Button button, KeyCombo combo)
    {
        button.Text = combo.IsNone ? "unbound" : combo.ToString();
        if (combo.IsNone)
        {
            button.AddThemeColorOverride("font_color", UiColors.Disabled);
            button.AddThemeColorOverride("font_hover_color", UiColors.Dim);
        }
        else
        {
            button.RemoveThemeColorOverride("font_color");
            button.RemoveThemeColorOverride("font_hover_color");
        }
    }

    private static void BuildSettings(PageBuilder page)
    {
        page.Section("Window")
            .Toggle("Open with the game", "Show this window as soon as the game reaches its main menu.",
                () => MeridianSettings.Current.OpenPanelOnStart,
                on =>
                {
                    MeridianSettings.Current.OpenPanelOnStart = on;
                    MeridianSettings.Save();
                });

        page.Section("Folders", "Meridian keeps everything in one folder beside the game.")
            .Button("Mods", "To install a mod, put its folder here and restart the game.", "Open", () => OpenFolder(MeridianPaths.ModsDir))
            .Button("Logs", "meridian.log is this run, meridian.prev.log the one before. Attach both to bug reports.", "Open", () => OpenFolder(MeridianPaths.LogsDir))
            .Button("Settings", "Each mod's settings, one JSON file per mod.", "Open", () => OpenFolder(MeridianPaths.ConfigDir));

        page.Section("About")
            .Text(() => $"Meridian {MeridianInfo.VersionText} on Ascension Sandbox {Game.Version}. " +
                        $"{ModLoader.Mods.Count(m => m.State == ModState.Loaded)} mod(s) running." +
                        (ModLoader.SafeMode ? " Safe mode is on." : "") +
                        (MeridianTheme.Native ? "" : " The game's UI theme was unavailable, so a plain one is in use."));
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Error result = OS.ShellOpen(path);
        if (result != Error.Ok)
            Ui.Toast($"Could not open {path}", ToastKind.Error);
    }
}
