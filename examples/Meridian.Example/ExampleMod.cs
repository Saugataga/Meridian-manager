using Godot;
using HarmonyLib;
using SandboxCultivation;

namespace Meridian.Example;

public sealed class ExampleMod : Mod
{
    private static ExampleMod? instance;
    private Label? info;
    private int saves;

    public override void OnLoad()
    {
        instance = this;

        // A Harmony patch: run our code after every save.
        Harmony.Patch(
            AccessTools.Method(typeof(GameSession), nameof(GameSession.Save)),
            postfix: new HarmonyMethod(typeof(ExampleMod), nameof(AfterSave)));

        Log.Info("Loaded and patched GameSession.Save");
    }

    private static void AfterSave()
    {
        if (instance == null)
            return;
        instance.saves++;
        instance.Log.Info($"Journey saved ({instance.saves} this run) - player: {Game.Player?.FullName ?? "none"}");
    }

    public override void OnGameReady()
    {
        // A real OS window (ForceNative), separate from the game's own window and pop-ups.
        // Godot only accepts ForceNative while the window is hidden, and windows start visible:
        // so hide it first, and show it once it is in the scene tree.
        var window = new Window
        {
            Visible = false,
            Title = "Meridian",
            Size = new Vector2I(460, 240),
            Transient = false,
            Unresizable = false,
        };
        window.ForceNative = true;
        window.CloseRequested += window.Hide;

        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 16);
        info = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };

        margin.AddChild(info);
        panel.AddChild(margin);
        window.AddChild(panel);

        var timer = new Godot.Timer { WaitTime = 0.5, Autostart = true };
        timer.Timeout += Refresh;
        window.AddChild(timer);

        // The game is still building its scene tree inside _Ready: add our window on the next idle frame.
        Callable.From(() =>
        {
            Game.Root!.GetTree().Root.AddChild(window);
            window.PopupCentered();
            Refresh();
            Log.Info("Window opened");
        }).CallDeferred();
    }

    private void Refresh()
    {
        if (info == null)
            return;

        var player = Game.Player;
        string playerText = player == null
            ? "No journey loaded. Start or load one."
            : $"{player.FullName}\nRealm: {player.Realm} (stage {player.Cultivation.Stage})\nKarma: {player.Karma:0.#}   Dao Heart: {player.DaoHeart:0.#}";

        info.Text =
            $"Meridian {MeridianInfo.VersionText} is running.\n" +
            $"Ascension Sandbox {Game.Version}, {Loader.ModLoader.Mods.Count} mod(s)\n\n" +
            playerText +
            (saves > 0 ? $"\n\nSaves seen this run: {saves}" : "");
    }
}
