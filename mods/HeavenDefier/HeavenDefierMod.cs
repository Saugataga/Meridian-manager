using Cultivation.Sim.Characters;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier;

public sealed class HeavenDefierMod : Mod
{
    public const string Group = "Heaven Defier";

    internal static HeavenDefierMod Instance { get; private set; } = null!;
    internal static Settings Settings { get; private set; } = new();

    public override void OnLoad()
    {
        Instance = this;
        Settings = Config<Settings>();

        Target.Install();
        FeatureRegistry.InstallAll(Harmony);
        Pages.PageRegistry.Register();
        RegisterHotkeys();

        Log.Info("Heaven Defier ready");
    }

    /// <summary>Every cheat affects only the player's own character, never NPCs.</summary>
    internal static bool IsPlayer(Character? c) => c != null && ReferenceEquals(c, Game.Player);

    internal static void Save() => Instance.SaveConfig();

    /// <summary>Changes a setting, saves it, and confirms in the status bar.</summary>
    internal static void Set(Action change, string message)
    {
        change();
        Save();
        Ui.Toast(message, ToastKind.Success);
    }

    private static void RegisterHotkeys()
    {
        // Unbound by default: players pick their own keys on the Hotkeys page.
        Hotkeys.Register("meridian.heavendefier.max-daos", "Master every Dao", KeyCombo.None, () => WithPlayer(p =>
        {
            int n = DaoFeature.MasterAll(p);
            Ui.Toast(n == 0 ? "Every Dao is already mastered." : $"Mastered {n} Dao(s).", ToastKind.Success);
        }), Group);

        Hotkeys.Register("meridian.heavendefier.reset-switches", "Reset all switches", KeyCombo.None, () =>
        {
            int changed = Settings.ResetSwitches();
            Save();
            Ui.Toast(changed == 0 ? "Every switch already follows the game's own way." : $"All switches reset: {changed} back to the game's own way.", ToastKind.Success);
        }, Group);

        // The first presets in the Presets page's list, in the order they were first saved.
        for (int slot = 1; slot <= Pages.PresetsPage.HotkeySlots; slot++)
        {
            int index = slot - 1;
            Hotkeys.Register($"meridian.heavendefier.preset-{slot}", $"Apply preset {slot}", KeyCombo.None, () =>
            {
                if (index < Presets.All.Count)
                    Pages.PresetsPage.ApplyAndTell(Presets.All[index]);
                else
                    Ui.Toast($"There is no preset {index + 1}. Save one on the Presets page.", ToastKind.Warning);
            }, Group);
        }

        Hotkeys.Register("meridian.heavendefier.perfect-tempering", "Turn perfect tempering on / off", KeyCombo.None, () =>
            Set(() => Settings.PerfectTempering = !Settings.PerfectTempering,
                $"Perfect tempering {(Settings.PerfectTempering ? "off" : "on")}"), Group);

        Hotkeys.Register("meridian.heavendefier.masterpiece", "Turn always masterpiece on / off", KeyCombo.None, () =>
            Set(() => Settings.AlwaysMasterpiece = !Settings.AlwaysMasterpiece,
                $"Always masterpiece {(Settings.AlwaysMasterpiece ? "off" : "on")}"), Group);
    }

    /// <summary>Runs an action on the player's character, then redraws the game so it shows at once.</summary>
    internal static void WithPlayer(Action<Character> action)
    {
        if (Game.Player is { } player)
        {
            action(player);
            Game.RefreshScreen();
        }
        else
            Ui.Toast("Load a journey first.", ToastKind.Warning);
    }
}
