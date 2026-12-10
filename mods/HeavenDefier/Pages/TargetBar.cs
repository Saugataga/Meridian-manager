using Cultivation.Sim.Characters;
using Godot;
using HarmonyLib;
using HeavenDefier.Features;
using Meridian;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// The line under Heaven Defier's page tabs that says whose character the pages edit:
/// "Editing  Li Wei  Golden Core 3, age 212" with Choose… and Back to you.
/// </summary>
[Feature]
internal static class TargetBar
{
    private const ulong RefreshMs = 500;

    private static Label? name, detail, switches;
    private static Button? choose, back, reset;
    private static ulong confirmUntilMs; // a second press of Reset before this time resets
    private const ulong ConfirmMs = 4000;
    private static TargetPicker? picker;
    private static ulong nextRefreshMs;

    public static void Install(Harmony harmony)
    {
        Ui.SetGroupBar(HeavenDefierMod.Group, Build);
        Target.Changed += Refresh;
        Events.Frame += OnFrame;
    }

    private static Control Build()
    {
        var editing = new Label { Text = "Editing", ThemeTypeVariation = Styles.Dim };
        name = new Label { ThemeTypeVariation = Styles.Value };
        detail = new Label { ThemeTypeVariation = Styles.Dim }; // not expanding: the buttons sit right after the text
        choose = new Button { Text = "Choose…", FocusMode = Control.FocusModeEnum.None };
        back = new Button { Text = "Back to you", FocusMode = Control.FocusModeEnum.None };
        choose.Pressed += Open;
        back.Pressed += () => Target.Choose(null);
        reset = new Button { FocusMode = Control.FocusModeEnum.None, TooltipText = "Every switch, speed and odds setting of Heaven Defier back to the game's own way. Asks for a second press." };
        reset.Pressed += ResetPressed;

        // Wraps onto a second line when the window is narrow (a phone).
        var line = new HFlowContainer();
        line.AddThemeConstantOverride("h_separation", 12);
        line.AddThemeConstantOverride("v_separation", 4);
        foreach (Control c in new Control[] { editing, name, detail, choose, back, reset })
        {
            c.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            line.AddChild(c);
        }

        switches = new Label { Text = "Switches still work on you alone.", ThemeTypeVariation = Styles.Dim };

        var bar = new VBoxContainer();
        bar.AddThemeConstantOverride("separation", 2);
        bar.AddChild(line);
        bar.AddChild(switches);

        picker = new TargetPicker();
        bar.AddChild(picker.Window);

        Refresh();
        return bar;
    }

    /// <summary>First press arms it (the button asks to be pressed again); a second press within a few seconds resets.</summary>
    private static void ResetPressed()
    {
        ulong now = Time.GetTicksMsec();
        int on = HeavenDefierMod.Settings.SwitchesOn();
        if (on == 0)
        {
            Ui.Toast("Every switch already follows the game's own way.", ToastKind.Info);
            return;
        }
        if (now > confirmUntilMs)
        {
            confirmUntilMs = now + ConfirmMs;
            Ui.Toast($"Press again to turn off all {on} switch{(on == 1 ? "" : "es")}: speeds, protections, odds and the rest.", ToastKind.Warning);
            Refresh();
            return;
        }
        confirmUntilMs = 0;
        int changed = HeavenDefierMod.Settings.ResetSwitches();
        HeavenDefierMod.Save();
        Ui.Toast($"All switches reset: {changed} back to the game's own way. Edits already made (stones, realms, items...) stay.", ToastKind.Success);
        Refresh();
    }

    private static void Open()
    {
        if (Game.World == null)
        {
            Ui.Toast("Load a journey first.", ToastKind.Warning);
            return;
        }
        picker?.Open();
    }

    private static void OnFrame()
    {
        ulong now = Time.GetTicksMsec();
        if (picker != null && picker.Window.Visible && Game.World == null)
            picker.Close(); // the journey was left while choosing
        if (now < nextRefreshMs || name == null || !name.IsVisibleInTree())
            return;
        nextRefreshMs = now + RefreshMs;

        // The NPC may have died since it was chosen.
        if (Target.DropIfGone() is { } gone)
            Ui.Toast($"{gone.FullName} is gone. Back to you.", ToastKind.Warning);
        Refresh();
    }

    private static void Refresh()
    {
        if (name == null || detail == null || switches == null || choose == null || back == null)
            return;

        Character? c = Target.Current;
        bool npc = c != null && !Target.IsPlayer;
        name.Text = c == null ? "your character" : Target.Describe(c);
        detail.Text = c == null
            ? "Continue or load a journey first."
            : $"{c.RealmTitle}, age {(Game.World is { } w ? c.AgeYears(w.Date) : 0)}";
        choose.Disabled = Game.World == null;
        back.Visible = npc;
        switches.Visible = npc;

        if (reset != null)
        {
            int on = HeavenDefierMod.Settings.SwitchesOn();
            bool armed = Time.GetTicksMsec() <= confirmUntilMs;
            reset.Text = armed ? "Press again to reset" : on == 0 ? "Reset all switches" : $"Reset all switches ({on} on)";
            reset.Disabled = on == 0;
        }
    }
}
