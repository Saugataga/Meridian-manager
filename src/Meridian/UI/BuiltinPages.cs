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
            "Everything Meridian found in Meridian/mods. Turning a mod on or off takes effect the next time you start the game.");
        Ui.AddPage("meridian.hotkeys", "Hotkeys", Ui.MeridianGroup, BuildHotkeys,
            "Click a key to change it, then press the new key. Esc cancels, Backspace clears.");
        Ui.AddPage("meridian.settings", "Settings", Ui.MeridianGroup, BuildSettings);
    }

    private static void BuildMods(PageBuilder page)
    {
        IReadOnlyList<ModInfo> mods = ModLoader.Mods;
        int loaded = mods.Count(m => m.State == ModState.Loaded);
        SectionBuilder section = page.Section("Installed mods",
            mods.Count == 0
                ? "No mods installed. Put a mod's folder inside Meridian/mods and restart the game."
                : $"{loaded} of {mods.Count} running." + (ModLoader.SafeMode ? " Safe mode is on: no mods were loaded." : ""));

        foreach (ModInfo mod in mods)
        {
            ModManifest m = mod.Manifest;
            string byline = string.IsNullOrEmpty(m.Author) ? $"v{m.Version}" : $"v{m.Version}  ·  by {m.Author}";
            string description = string.IsNullOrEmpty(m.Description) ? byline : $"{m.Description}\n{byline}";
            if (mod.Problem != null && mod.State != ModState.Disabled)
                description += $"\n{(mod.State == ModState.Failed ? "Failed" : "Not loaded")}: {mod.Problem}";

            var status = new Label { Text = StateText(mod), ThemeTypeVariation = Styles.Caption };
            status.AddThemeColorOverride("font_color", StateColor(mod));
            var chip = new PanelContainer { ThemeTypeVariation = Styles.Chip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            chip.AddChild(status);

            var toggle = new CheckButton
            {
                ButtonPressed = ModLoader.IsEnabled(m.Id),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                TooltipText = "Turn this mod on or off (applies after a restart)",
            };
            toggle.Toggled += on =>
            {
                ModLoader.SetEnabled(m.Id, on);
                Ui.Toast($"{m.Name} will be {(on ? "on" : "off")} after you restart the game.", ToastKind.Warning);
            };
            section.Row(m.Name, description, SectionBuilder.HBox(16, chip, toggle));
        }
    }

    private static string StateText(ModInfo mod) => mod.State switch
    {
        ModState.Loaded => "Running",
        ModState.Failed => "Failed",
        ModState.Disabled => "Off",
        _ => "Not loaded",
    };

    private static Color StateColor(ModInfo mod) => mod.State switch
    {
        ModState.Loaded => UiColors.Jade,
        ModState.Failed => UiColors.Blood,
        ModState.Disabled => UiColors.Dim,
        _ => UiColors.Gold,
    };

    private static void BuildHotkeys(PageBuilder page)
    {
        foreach (IGrouping<string, Hotkey> group in Hotkeys.All.GroupBy(h => h.Group))
        {
            SectionBuilder section = page.Section(group.Key);
            foreach (Hotkey hotkey in group)
            {
                var keyButton = SectionBuilder.MakeButton("", primary: false);
                keyButton.ThemeTypeVariation = Styles.KeyButton;
                keyButton.CustomMinimumSize = new Vector2(120, 0);
                void ShowCombo() => ShowKey(keyButton, hotkey.Combo);
                ShowCombo();
                var reset = SectionBuilder.MakeButton("Reset", primary: false);
                reset.TooltipText = $"Back to {hotkey.Default}";

                keyButton.Pressed += () =>
                {
                    keyButton.Text = "Press a key…";
                    keyButton.RemoveThemeColorOverride("font_color");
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
                section.Row(hotkey.Label, "", SectionBuilder.HBox(8, keyButton, reset));
            }
        }
    }

    /// <summary>Bound keys read in gold; "Unbound" is dimmed so it doesn't look like a key.</summary>
    private static void ShowKey(Button button, KeyCombo combo)
    {
        button.Text = combo.ToString();
        if (combo.IsNone)
        {
            button.AddThemeColorOverride("font_color", UiColors.Faint);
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
            .Toggle("Open when the game starts", "Show this window as soon as the game reaches its main menu.",
                () => MeridianSettings.Current.OpenPanelOnStart,
                on =>
                {
                    MeridianSettings.Current.OpenPanelOnStart = on;
                    MeridianSettings.Save();
                });

        page.Section("Folders", "Meridian keeps everything in one folder next to the game.")
            .Button("Mods", "Install a mod by putting its folder here, then restart the game.", "Open folder", () => OpenFolder(MeridianPaths.ModsDir))
            .Button("Logs", "meridian.log has this run; meridian.prev.log has the one before. Attach them to bug reports.", "Open folder", () => OpenFolder(MeridianPaths.LogsDir))
            .Button("Settings", "Each mod's settings are a JSON file here.", "Open folder", () => OpenFolder(MeridianPaths.ConfigDir));

        page.Section("About")
            .Text(() => $"Meridian {MeridianInfo.VersionText} on Ascension Sandbox {Game.Version}. " +
                        $"{ModLoader.Mods.Count(m => m.State == ModState.Loaded)} mod(s) running." +
                        (ModLoader.SafeMode ? " Safe mode is on." : ""));
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Error result = OS.ShellOpen(path);
        if (result != Error.Ok)
            Ui.Toast($"Could not open {path}", ToastKind.Error);
    }
}
