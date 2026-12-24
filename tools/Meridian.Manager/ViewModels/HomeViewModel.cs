using Meridian.Manager.Services;

namespace Meridian.Manager.ViewModels;

/// <summary>How a point on the channel is drawn.</summary>
public enum PointKind
{
    /// <summary>Filled: this works.</summary>
    Healthy,
    /// <summary>Open ring, the line passes by: a mod that is turned off.</summary>
    Off,
    /// <summary>Broken ring, the line has a gap here but resumes: a mod that failed.</summary>
    Failed,
    /// <summary>Broken ring in attention colour; the channel stops here.</summary>
    Blocked,
    /// <summary>Broken ring in error colour; the channel stops here.</summary>
    Missing,
    /// <summary>Faint ring: not reached (after a stop, or still being checked).</summary>
    Waiting,
}

public sealed record ChannelPoint(string Code, string Title, string Detail, Tone DetailTone, string Detail2, PointKind Kind);

public sealed record SearchedRow(string Path, string Result, Tone ResultTone);

/// <summary>The Play page: the game's name, one sentence of state, the channel, one decisive action.</summary>
public sealed class HomeViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private string? error;

    public HomeViewModel(MainViewModel main)
    {
        this.main = main;
        Primary = new RelayCommand(RunPrimary, () => PrimaryEnabled);
        Secondary = new RelayCommand(RunSecondary, () => !main.Busy && !main.GameUpdates.InProgress);
        Repair = new RelayCommand(RepairAsync, () => !main.Busy);
        Uninstall = new RelayCommand(UninstallAsync, () => !main.Busy);
        Browse = new RelayCommand(BrowseAsync);
        ChangeFolder = new RelayCommand(() => main.Page = Page.Settings);
    }

    public RelayCommand Primary { get; }
    public RelayCommand Secondary { get; }
    public RelayCommand Repair { get; }
    public RelayCommand Uninstall { get; }
    public RelayCommand Browse { get; }
    public RelayCommand ChangeFolder { get; }

    /// <summary>The one line about a newer Meridian, under the channel.</summary>
    public UpdateViewModel Updates => main.Updates;

    /// <summary>The one line about a newer game (itch.io copies), under Meridian's.</summary>
    public GameUpdateViewModel GameUpdates => main.GameUpdates;

    private GameStatus S => main.Status;
    private InstallState State => S.State;

    public string Title => "Ascension Sandbox";

    /// <summary>The bold first words of the state sentence.</summary>
    public string Lead => State switch
    {
        InstallState.Checking => "",
        InstallState.GameNotFound => "Not found.",
        InstallState.Error => "Can't read the game.",
        InstallState.Incompatible => "Needs a newer game.",
        InstallState.NotInstalled => "Not modded yet.",
        InstallState.NeedsRepair => "Needs repair.",
        InstallState.OutOfDate => "Update ready.",
        _ => "Ready.",
    };

    public string Rest => State switch
    {
        InstallState.Checking => "Checking the game and Meridian's files…",
        InstallState.GameNotFound => "Show Meridian the folder that has AscensionSandbox.exe.",
        InstallState.Error => "Its files don't look like a build Meridian knows.",
        InstallState.Incompatible => $"Meridian {S.PayloadMeridian} doesn't run on this version of the game.",
        InstallState.NotInstalled => Installer.HasPayload
            ? $"Install adds Meridian {S.PayloadMeridian}{BundledPhrase()}."
            : "This copy of the Manager carries nothing to install.",
        InstallState.NeedsRepair when S.InstalledMeridian == null => "The hook is there but Meridian's files are gone.",
        InstallState.NeedsRepair when S.Problem != null => S.Problem,
        InstallState.NeedsRepair => "Meridian isn't hooked into this build of the game.",
        InstallState.OutOfDate => $"Meridian {S.InstalledMeridian} is installed; this Manager carries {S.PayloadMeridian}.",
        _ when main.Settings.AlwaysSafeMode => $"Meridian {S.InstalledMeridian} will start in safe mode, so no mods load.",
        _ when main.EnabledCount == 0 => $"Meridian {S.InstalledMeridian} will load, with no mods turned on.",
        _ => $"Meridian {S.InstalledMeridian} and {Plural(main.EnabledCount, "mod")} will load.",
    };

    public string SubLine => State switch
    {
        InstallState.GameNotFound => main.Searched.Count == 0
            ? "No Steam library was found on this computer."
            : $"Looked in {SearchedPhrase()}.",
        InstallState.Error or InstallState.Incompatible => S.Problem ?? "",
        InstallState.NotInstalled => "One small hook goes into the game's startup and the original file is backed up. Uninstall puts it back.",
        InstallState.NeedsRepair when S.Problem != null => "Repair changes the game's files to match your mods. Your saves, mods and settings stay as they are.",
        InstallState.NeedsRepair => "This usually means the game updated. Repair adds the hook back; your mods and settings stay as they are.",
        InstallState.OutOfDate => "Updating keeps your mods and settings.",
        _ => "",
    };

    public bool HasSubLine => SubLine.Length > 0;

    public string GamePath => S.Game?.GameDir ?? "";
    public bool HasGamePath => S.Game != null;

    public IReadOnlyList<ChannelPoint> Points => BuildPoints();

    public string PrimaryText => State switch
    {
        InstallState.GameNotFound or InstallState.Error or InstallState.Incompatible => "Browse…",
        InstallState.NotInstalled => "Install",
        InstallState.NeedsRepair => "Repair",
        InstallState.OutOfDate => "Update",
        _ => "Play",
    };

    public bool PrimaryEnabled => !main.Busy && !main.GameUpdates.InProgress && State switch
    {
        InstallState.Checking => false,
        InstallState.NotInstalled => Installer.HasPayload && !main.IsGameRunning,
        InstallState.NeedsRepair or InstallState.OutOfDate => !main.IsGameRunning,
        InstallState.Installed => !main.IsGameRunning,
        _ => true,
    };

    public string SecondaryText => State switch
    {
        InstallState.GameNotFound or InstallState.Error or InstallState.Incompatible => "Scan again",
        InstallState.NotInstalled or InstallState.NeedsRepair => "Play without mods",
        InstallState.OutOfDate => $"Play {S.InstalledMeridian} anyway",
        InstallState.Installed when main.Settings.AlwaysSafeMode => "Play with mods",
        InstallState.Installed => "Play in safe mode",
        _ => "",
    };

    public bool HasSecondary => SecondaryText.Length > 0 && !(main.IsGameRunning && State != InstallState.GameNotFound && State != InstallState.Error);

    /// <summary>The sentence under the action: why it can't run, or what went wrong last time.</summary>
    public string? Error
    {
        get => error ?? (main.IsGameRunning && State is InstallState.Installed or InstallState.NotInstalled or InstallState.NeedsRepair or InstallState.OutOfDate
            ? "The game is running."
            : null);
        private set
        {
            Set(ref error, value);
            Raise(nameof(HasError));
        }
    }

    public bool HasError => Error != null;
    public bool ErrorIsQuiet => error == null; // "the game is running" is information, not a failure

    public string FooterText => State switch
    {
        InstallState.Installed => S.PayloadMeridian == null
            ? $"Meridian {S.InstalledMeridian} installed."
            : $"Meridian {S.InstalledMeridian} installed, the newest this Manager carries.",
        InstallState.OutOfDate => "",
        InstallState.NeedsRepair => "A backup of the game's own file is kept before the hook goes back in.",
        _ => "",
    };

    public bool ShowMaintenance => State is InstallState.Installed or InstallState.OutOfDate or InstallState.NeedsRepair;
    public bool ShowRepairLink => State is InstallState.Installed or InstallState.OutOfDate;
    public bool ShowSearched => State == InstallState.GameNotFound && main.Searched.Count > 0;

    public IReadOnlyList<SearchedRow> SearchedRows => main.Searched
        .Select(s => new SearchedRow(s.Path, s.Result, s.Result == "folder missing" ? Tone.Error : Tone.Muted))
        .ToList();

    public void Update()
    {
        RaiseAll();
        Primary.RaiseCanExecuteChanged();
        Secondary.RaiseCanExecuteChanged();
        Repair.RaiseCanExecuteChanged();
        Uninstall.RaiseCanExecuteChanged();
    }

    // ------------------------------------------------------------------ actions

    private async Task RunPrimary()
    {
        Error = null;
        switch (State)
        {
            case InstallState.GameNotFound or InstallState.Error or InstallState.Incompatible:
                await BrowseAsync();
                break;
            case InstallState.NotInstalled or InstallState.NeedsRepair or InstallState.OutOfDate:
                await RepairAsync();
                break;
            case InstallState.Installed:
                Error = main.Launch(safeMode: false);
                break;
        }
    }

    private async Task RunSecondary()
    {
        Error = null;
        switch (State)
        {
            case InstallState.GameNotFound or InstallState.Error or InstallState.Incompatible:
                await main.RefreshAsync();
                break;
            case InstallState.Installed when main.Settings.AlwaysSafeMode:
                // "Play with mods" overrides the always-safe setting for this one launch.
                bool saved = main.Settings.AlwaysSafeMode;
                main.Settings.AlwaysSafeMode = false;
                Error = main.Launch(safeMode: false);
                main.Settings.AlwaysSafeMode = saved;
                break;
            default:
                // Without the hook Meridian doesn't load at all, so "without mods" is just a normal start.
                Error = main.Launch(safeMode: State == InstallState.Installed);
                break;
        }
    }

    private async Task RepairAsync()
    {
        Error = null;
        if (main.Game is not { } game)
            return;
        Error = await main.RunAsync(() => Installer.InstallOrRepair(game));
    }

    private async Task UninstallAsync()
    {
        Error = null;
        if (main.Game is not { } game)
            return;
        var keep = new ConfirmChoice("Uninstall, keep mods and settings", true, false);
        var all = new ConfirmChoice("Uninstall and delete everything", false, true);
        ConfirmChoice? choice = await main.AskAsync(
            "Uninstall Meridian?",
            "The game's original SandboxCultivation.dll goes back and Meridian.dll and Harmony are removed. " +
            "Your mods, their settings and the logs can stay in the Meridian folder for next time, or go too.",
            keep, all, new ConfirmChoice("Cancel", false, false));
        if (choice == null || choice.Text == "Cancel")
            return;
        Error = await main.RunAsync(() => Installer.Uninstall(game, deleteEverything: choice == all));
    }

    private async Task BrowseAsync()
    {
        Error = null;
        string? dir = main.Host == null ? null : await main.Host.PickFolderAsync("Choose the Ascension Sandbox folder");
        if (dir == null)
            return;
        if (!GameLocator.IsGameFolder(dir))
        {
            Error = "That folder doesn't have the game in it. Pick the one with AscensionSandbox.exe and a data_SandboxCultivation folder.";
            return;
        }
        main.UseGameFolder(dir);
        await main.RefreshAsync();
    }

    // ------------------------------------------------------------------ the channel

    private List<ChannelPoint> BuildPoints()
    {
        var points = new List<ChannelPoint>();
        string gameVersion = S.GameVersion ?? "";

        switch (State)
        {
            case InstallState.Checking:
                points.Add(new("MD-1", "Game", "looking…", Tone.Faint, "", PointKind.Waiting));
                points.Add(new("MD-2", "Hook", "", Tone.Faint, "", PointKind.Waiting));
                points.Add(new("MD-3", "Meridian", "", Tone.Faint, "", PointKind.Waiting));
                return points;

            case InstallState.Incompatible:
                // The game is there; it is just older than this Meridian: the channel stops at the hook.
                points.Add(new("MD-1", "Game", gameVersion.Length > 0 ? $"{gameVersion}, found" : "found", Tone.Muted, "", PointKind.Healthy));
                points.Add(new("MD-2", "Hook", "needs a newer game", Tone.Attention, "the channel stops here", PointKind.Blocked));
                points.Add(new("MD-3", $"Meridian {S.PayloadMeridian}".TrimEnd(), "won't run on this version", Tone.Faint, "", PointKind.Waiting));
                return points;

            case InstallState.GameNotFound or InstallState.Error:
                points.Add(new("MD-1", "Game", State == InstallState.Error ? "unreadable" : "not found", Tone.Error, "", PointKind.Missing));
                points.Add(new("MD-2", "Hook", "", Tone.Faint, "", PointKind.Waiting));
                points.Add(new("MD-3", "Meridian", "", Tone.Faint, "", PointKind.Waiting));
                return points;
        }

        points.Add(new("MD-1", "Game", gameVersion.Length > 0 ? $"{gameVersion}, found" : "found", Tone.Muted, "", PointKind.Healthy));

        if (State == InstallState.NotInstalled)
        {
            points.Add(new("MD-2", "Hook", "not added", Tone.Faint, "", PointKind.Waiting));
            points.Add(new("MD-3", $"Meridian {S.PayloadMeridian}".TrimEnd(), Installer.HasPayload ? "will be installed" : "nothing to install", Tone.Faint, "", PointKind.Waiting));
            int n = 4;
            foreach (ModInfo mod in Installer.BundledMods().Take(3))
                points.Add(new($"MD-{n++}", $"{mod.Name} {mod.Version}", "bundled, will be on", Tone.Faint, "", PointKind.Waiting));
            return points;
        }

        bool hooked = S.Patch == Patcher.PatchState.Patched;
        bool loaderPresent = S.InstalledMeridian != null;

        points.Add(hooked
            ? new("MD-2", "Hook", "in place", Tone.Healthy, "SandboxCultivation.dll", PointKind.Healthy)
            : new("MD-2", "Hook", "missing", Tone.Attention, "the channel stops here", PointKind.Blocked));

        bool flowing = hooked && loaderPresent;
        string meridianTitle = loaderPresent ? $"Meridian {S.InstalledMeridian}" : "Meridian";
        if (!loaderPresent)
            points.Add(new("MD-3", meridianTitle, "files missing", Tone.Attention, "the channel stops here", PointKind.Blocked));
        else if (!hooked)
            points.Add(new("MD-3", meridianTitle, "installed, won't load", Tone.Faint, "", PointKind.Waiting));
        else
            points.Add(MeridianPoint(meridianTitle));

        int code = 4;
        const int maxModPoints = 4;
        var shown = main.Mods.Take(main.Mods.Count > maxModPoints ? maxModPoints - 1 : maxModPoints).ToList();
        foreach (ModInfo mod in shown)
            points.Add(ModPoint($"MD-{code++}", mod, flowing));
        int hidden = main.Mods.Count - shown.Count;
        if (hidden > 0)
            points.Add(new($"MD-{code}+", $"{hidden} more mods", "see Mods", Tone.Primary, "", flowing ? PointKind.Healthy : PointKind.Waiting));

        return points;
    }

    private ChannelPoint MeridianPoint(string title)
    {
        SessionSummary? session = main.LastSession;
        if (main.IsGameRunning)
            return new("MD-3", title, "running now", Tone.Healthy, "", PointKind.Healthy);
        if (session == null)
            return new("MD-3", title, "not run yet", Tone.Muted, "", PointKind.Healthy);

        string when = When(session.Started);
        if (session.Errors > 0)
            return new("MD-3", title, $"{Plural(session.Errors, "error")} last session", Tone.Error, $"{when}, see Logs", PointKind.Healthy);
        if (session.SafeMode)
            return new("MD-3", title, "ran in safe mode", Tone.Attention, when, PointKind.Healthy);
        string extra = session.Warnings > 0 ? Plural(session.Warnings, "warning") : "no errors";
        return new("MD-3", title, "loaded last session", Tone.Healthy, $"{when}, {extra}", PointKind.Healthy);
    }

    private ChannelPoint ModPoint(string code, ModInfo mod, bool flowing)
    {
        string title = mod.Version.Length > 0 ? $"{mod.Name} {mod.Version}" : mod.Name;
        if (mod.Problem != null)
            return new(code, title, "can't be read", Tone.Error, "manifest.json", PointKind.Failed);
        if (!main.IsEnabled(mod))
            return new(code, title, "off", Tone.Muted, "", PointKind.Off);
        if (!flowing)
            return new(code, title, "on, waiting", Tone.Faint, "", PointKind.Waiting);

        ModRun? run = main.LastSession?.Mods.GetValueOrDefault(mod.Id);
        return run?.State switch
        {
            ModRunState.Failed => new(code, title, "failed", Tone.Error, run.Reason ?? "", PointKind.Failed),
            ModRunState.Skipped => new(code, title, "skipped", Tone.Error, run.Reason ?? "", PointKind.Failed),
            ModRunState.Loaded when main.IsGameRunning => new(code, title, "on, running", Tone.Healthy, "", PointKind.Healthy),
            ModRunState.Loaded => new(code, title, "on, loaded", Tone.Healthy, "", PointKind.Healthy),
            _ => new(code, title, "on", Tone.Healthy, main.LastSession == null ? "" : "new since last session", PointKind.Healthy),
        };
    }

    // ------------------------------------------------------------------ wording

    private static string BundledPhrase()
    {
        var names = Installer.BundledMods().Select(m => m.Name).ToList();
        return names.Count switch
        {
            0 => "",
            1 => $" and {names[0]}",
            _ => $" and {names.Count} mods",
        };
    }

    private string SearchedPhrase()
    {
        int libraries = main.Searched.Count(s => s.Result == "not there");
        bool remembered = main.Searched.Any(s => s.Result != "not there");
        var parts = new List<string>();
        if (remembered)
            parts.Add("the last folder you used");
        if (libraries > 0)
            parts.Add(Plural(libraries, "Steam library", "Steam libraries"));
        return string.Join(" and ", parts);
    }

    public static string Plural(int n, string one, string? many = null) => n == 1 ? $"1 {one}" : $"{n} {many ?? one + "s"}";

    public static string When(DateTime time)
    {
        DateTime today = DateTime.Today;
        string clock = time.ToString("HH:mm");
        if (time.Date == today)
            return $"today {clock}";
        if (time.Date == today.AddDays(-1))
            return $"yesterday {clock}";
        return time.ToString("d MMM HH:mm");
    }
}
