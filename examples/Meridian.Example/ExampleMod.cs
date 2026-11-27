using Cultivation.Sim.Worlds;
using Godot;
using HarmonyLib;
using Meridian.UI;
using SandboxCultivation;

namespace Meridian.Example;

/// <summary>
/// A small test mod that exercises every part of Meridian's mod support, each with something
/// you can see in the game:
///   - a Harmony patch on the game: every save writes a line in your chronicle;
///   - its own page in the Meridian window ("Example" tab), with saved settings and live game state;
///   - a hotkey (Ctrl+Shift+H) that players can rebind on Meridian's Hotkeys page;
///   - events: a greeting when a journey loads.
/// Copy this project to start your own mod.
/// </summary>
public sealed class ExampleMod : Mod
{
    public sealed class Settings
    {
        public bool Greet { get; set; } = true;
        public bool ChronicleOnSave { get; set; } = true;
        public double Blessings { get; set; } = 3;
    }

    private static ExampleMod instance = null!;
    private Settings settings = null!;
    private int saves;
    private int hellos;

    public override void OnLoad()
    {
        instance = this;
        settings = Config<Settings>();

        // 1. Patch the game itself: run our code after every save.
        Harmony.Patch(
            AccessTools.Method(typeof(GameSession), nameof(GameSession.Save)),
            postfix: new HarmonyMethod(typeof(ExampleMod), nameof(AfterSave)));

        // 2. A hotkey players can rebind.
        Hotkeys.Register("meridian.example.hello", "Say hello", new KeyCombo(Key.H, Ctrl: true, Shift: true), () =>
        {
            hellos++;
            Ui.Toast($"Hello, {Game.Player?.FullName ?? "wanderer"}! (Example mod, hello #{hellos})", ToastKind.Success);
        }, "Example");

        // 3. A page in the Meridian window.
        Ui.AddPage("meridian.example.page", "Example", "Example", BuildPage,
            "This page comes from the Example mod: proof that mods can add their own pages.");

        // 4. React to the game.
        Events.JourneyChanged += () =>
        {
            if (settings.Greet && Game.Player is { } p)
                Ui.Toast($"The Example mod greets {p.FullName}.");
        };

        Log.Info("Example mod loaded: patched GameSession.Save, added a page and a hotkey.");
    }

    private void BuildPage(PageBuilder page)
    {
        page.Section("Is mod support working?", "Each line below is one part of Meridian, tested by this mod.")
            .Text(() => "Loaded: this page exists, so the mod loaded and added a page.")
            .Text(() => $"Hotkey: press Ctrl+Shift+H in the game. Pressed {hellos} time(s) this run.")
            .Text(() => $"Game patch: save the game (Ctrl+S); each save adds a line to your chronicle. Saves seen this run: {saves}.")
            .Text(() => Game.Player is { } p
                ? $"Game state: you are {p.FullName}, with {p.SpiritStones:N0} spirit stones."
                : "Game state: continue or load a journey to see your character here.");

        page.Section("Settings", "Saved to Meridian/config/meridian.example.json, and kept between runs.")
            .Toggle("Greet on load", "A message when a journey loads.", () => settings.Greet, on => { settings.Greet = on; SaveConfig(); })
            .Toggle("Chronicle on save", "Write a line to your chronicle each time the game saves.", () => settings.ChronicleOnSave, on => { settings.ChronicleOnSave = on; SaveConfig(); })
            .Slider("Blessings", "A number setting, used in the chronicle line.", 1, 9, 1, () => settings.Blessings, v => { settings.Blessings = v; SaveConfig(); });
    }

    private static void AfterSave()
    {
        ExampleMod mod = instance;
        mod.saves++;
        if (!mod.settings.ChronicleOnSave || Game.World is not { } world || Game.Player is not { } player)
            return;
        world.Note(player, $"[Example mod] The journey is saved. {mod.settings.Blessings:0} blessings upon {player.FullName}.", LogCategory.General);
        Game.RefreshScreen();
    }
}
