using System.Reflection;
using Meridian.Manager.Services;

namespace Meridian.Manager.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private string? folderError;

    public SettingsViewModel(MainViewModel main)
    {
        this.main = main;
        Browse = new RelayCommand(BrowseAsync);
        FindAgain = new RelayCommand(FindAgainAsync);
        OpenGame = new RelayCommand(() => OpenIn(g => g.GameDir));
        OpenMeridian = new RelayCommand(() => OpenIn(g => g.MeridianDir));
        OpenMods = new RelayCommand(() => OpenIn(Installer.ModsDir));
        OpenLogs = new RelayCommand(() => OpenIn(Installer.LogsDir));
        OpenConfig = new RelayCommand(() => OpenIn(Installer.ConfigDir));
        OpenManagerSettings = new RelayCommand(() => main.Open(Path.GetDirectoryName(ManagerSettings.FilePath)!, e => FolderError = e));
        UseSystemTheme = new RelayCommand(() => SetTheme("System"));
        UseLightTheme = new RelayCommand(() => SetTheme("Light"));
        UseDarkTheme = new RelayCommand(() => SetTheme("Dark"));
        if (Avalonia.Application.Current is { } app)
            app.ActualThemeVariantChanged += (_, _) => Raise(nameof(ThemeNote));
    }

    public RelayCommand UseSystemTheme { get; }
    public RelayCommand UseLightTheme { get; }
    public RelayCommand UseDarkTheme { get; }

    private string Theme => main.Settings.Theme is "Light" or "Dark" ? main.Settings.Theme : "System";
    public bool IsSystemTheme => Theme == "System";
    public bool IsLightTheme => Theme == "Light";
    public bool IsDarkTheme => Theme == "Dark";

    public string ThemeNote
    {
        get
        {
            if (!IsSystemTheme)
                return "";
            bool dark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
            string os = OperatingSystem.IsWindows() ? "Windows" : "the system";
            return $"Follows {os}: {(dark ? "dark" : "light")} right now.";
        }
    }

    private void SetTheme(string theme)
    {
        main.Settings.Theme = theme;
        main.Settings.Save();
        App.ApplyTheme(theme);
        RaiseAll();
    }

    public RelayCommand Browse { get; }
    public RelayCommand FindAgain { get; }
    public RelayCommand OpenGame { get; }
    public RelayCommand OpenMeridian { get; }
    public RelayCommand OpenMods { get; }
    public RelayCommand OpenLogs { get; }
    public RelayCommand OpenConfig { get; }
    public RelayCommand OpenManagerSettings { get; }

    public UpdateViewModel Updates => main.Updates;
    public GameUpdateViewModel GameUpdates => main.GameUpdates;

    public string GamePath => main.Game?.GameDir ?? main.Settings.GamePath ?? "Not set";

    public string FolderStatus => main.Status.State switch
    {
        InstallState.Checking => "Checking…",
        InstallState.GameNotFound => "Ascension Sandbox isn't there.",
        _ => main.Status.GameVersion is { } v ? $"Ascension Sandbox {v} is here." : "Ascension Sandbox is here.",
    };

    public Tone FolderStatusTone => main.Status.State switch
    {
        InstallState.Checking => Tone.Muted,
        InstallState.GameNotFound or InstallState.Error => Tone.Error,
        _ => Tone.Healthy,
    };

    public string? FolderError
    {
        get => folderError;
        private set
        {
            Set(ref folderError, value);
            Raise(nameof(HasFolderError));
        }
    }

    public bool HasFolderError => folderError != null;
    public bool HasGame => main.HasGame;

    public bool AlwaysSafeMode
    {
        get => main.Settings.AlwaysSafeMode;
        set
        {
            main.Settings.AlwaysSafeMode = value;
            main.Settings.Save();
            Raise();
            main.Home.Update();
        }
    }

    public bool MinimizeOnLaunch
    {
        get => main.Settings.MinimizeOnLaunch;
        set
        {
            main.Settings.MinimizeOnLaunch = value;
            main.Settings.Save();
            Raise();
        }
    }

    public string ManagerVersion
    {
        get
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
    }

    public string Carries
    {
        get
        {
            if (!Installer.HasPayload)
                return "This copy carries no payload, so it can manage an install but not create one.";
            var parts = new List<string> { $"Meridian {Installer.PayloadVersion}" };
            if (Installer.PayloadHarmonyVersion is { } h)
                parts.Add($"Harmony {h}");
            parts.AddRange(Installer.BundledMods().Select(m => $"{m.Name} {m.Version}"));
            return "Carries " + (parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1]) + ".";
        }
    }

    public void Update() => RaiseAll();

    private void OpenIn(Func<Patcher.GameInstall, string> pick)
    {
        FolderError = null;
        if (main.Game is { } game)
            main.Open(pick(game), e => FolderError = e);
        else
            FolderError = "Find the game first.";
    }

    private async Task BrowseAsync()
    {
        FolderError = null;
        string? dir = main.Host == null ? null : await main.Host.PickFolderAsync("Choose the Ascension Sandbox folder");
        if (dir == null)
            return;
        if (!GameLocator.IsGameFolder(dir))
        {
            FolderError = "That folder doesn't have the game in it. Pick the one with AscensionSandbox.exe and a data_SandboxCultivation folder.";
            return;
        }
        main.UseGameFolder(dir);
        await main.RefreshAsync();
    }

    /// <summary>Searches the Steam libraries again; keeps the current folder if nothing is found.</summary>
    private async Task FindAgainAsync()
    {
        FolderError = null;
        GameLocator.Result found = await Task.Run(() => GameLocator.Locate(null));
        if (found.Game == null)
        {
            FolderError = "No Steam library has the game, so the current folder stays.";
            return;
        }
        main.UseGameFolder(found.Game.GameDir);
        await main.RefreshAsync();
    }
}
