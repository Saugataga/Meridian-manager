using Godot;
using Meridian.UI;

namespace Meridian.Example;

/// <summary>
/// A minimal Meridian mod: settings, a page in the Meridian window, a hotkey and an event.
/// Copy this project to start your own.
/// </summary>
public sealed class ExampleMod : Mod
{
    public sealed class Settings
    {
        public bool Greet { get; set; } = true;
        public double Volume { get; set; } = 50;
    }

    private int saves;

    public override void OnLoad()
    {
        Settings settings = Config<Settings>();

        // React to the game: count saves.
        Events.Saved += () => saves++;

        // A hotkey players can rebind on the Hotkeys page.
        Hotkeys.Register("meridian.example.hello", "Say hello", new KeyCombo(Key.H, Ctrl: true, Shift: true),
            () => Ui.Toast($"Hello, {Game.Player?.FullName ?? "wanderer"}!", ToastKind.Success), "Example");

        // A page in the Meridian window.
        Ui.AddPage("meridian.example.page", "Example", "Example", page =>
        {
            page.Section("Settings", "Saved to Meridian/config/meridian.example.json.")
                .Toggle("Greet", "Say hello when a journey loads.", () => settings.Greet, on => { settings.Greet = on; SaveConfig(); })
                .Slider("Volume", "A slider bound to a setting.", 0, 100, 1, () => settings.Volume, v => { settings.Volume = v; SaveConfig(); });

            page.Section("Live game state", "Re-read a few times a second while the page is open.").RequiresJourney()
                .Text(() => Game.Player is { } p ? $"{p.FullName}: karma {p.Karma:0.#}, {saves} save(s) this run." : "No journey loaded.");
        }, "Shows every part of the Meridian mod API.");

        Events.JourneyChanged += () =>
        {
            if (settings.Greet && Game.Player is { } p)
                Ui.Toast($"Welcome back, {p.FullName}.");
        };
    }
}
