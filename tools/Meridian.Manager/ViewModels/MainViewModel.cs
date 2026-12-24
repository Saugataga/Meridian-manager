using Avalonia.Threading;
using Meridian.Manager.Services;
using Meridian.Patcher;

namespace Meridian.Manager.ViewModels;

public enum Page { Play, Mods, Browse, Logs, Settings }

/// <summary>Colour roles for text; see Theme/Tokens.axaml.</summary>
public enum Tone { Text, Muted, Faint, Primary, Healthy, Attention, Error }

/// <summary>What the window does for the view models (pickers, clipboard, minimise).</summary>
public interface IUiHost
{
    Task<string?> PickFolderAsync(string title);
    Task<string?> PickZipAsync();
    Task CopyAsync(string text);
    void Minimize();
}

public sealed class ConfirmChoice(string text, bool primary, bool danger)
{
    public string Text { get; } = text;
    public bool IsPrimary { get; } = primary;
    public bool IsDanger { get; } = danger;
}

/// <summary>A question shown over the window; awaited by the caller.</summary>
public sealed class ConfirmRequest(string title, string message, IReadOnlyList<ConfirmChoice> choices)
{
    private readonly TaskCompletionSource<ConfirmChoice?> done = new();
    public string Title { get; } = title;
    public string Message { get; } = message;
    public IReadOnlyList<ConfirmChoice> Choices { get; } = choices;
    public Task<ConfirmChoice?> Result => done.Task;
    public RelayCommand Choose => RelayCommand.WithParameter<ConfirmChoice>(c => done.TrySetResult(c));
    public RelayCommand Cancel => new(() => done.TrySetResult(null));
}

/// <summary>Owns the app state (where the game is, what's installed, what the last session did) and the pages.</summary>
public sealed class MainViewModel : ObservableObject
{
    private Page page = Page.Play;
    private GameStatus status = new(InstallState.Checking, null, null, null, null, null, null);
    private IReadOnlyList<ModInfo> mods = [];
    private HashSet<string> disabled = new(StringComparer.OrdinalIgnoreCase);
    private SessionSummary? lastSession;
    private IReadOnlyList<GameLocator.Searched> searched = [];
    private bool gameRunning;
    private bool busy;
    private ConfirmRequest? confirm;
    private readonly DispatcherTimer processTimer;

    public MainViewModel(ManagerSettings settings, string? gameOverride, Page startPage)
    {
        Settings = settings;
        GameOverride = gameOverride;
        page = startPage;
        AfterUpdate = App.Options.AfterUpdatePid != null;
        Home = new HomeViewModel(this);
        ModsPage = new ModsViewModel(this);
        Browse = new BrowseViewModel(this);
        Logs = new LogsViewModel(this);
        SettingsPage = new SettingsViewModel(this);
        Updates = new UpdateViewModel(this);
        GameUpdates = new GameUpdateViewModel(this);

        ShowPlay = new RelayCommand(() => Page = Page.Play);
        ShowMods = new RelayCommand(() => Page = Page.Mods);
        ShowBrowse = new RelayCommand(() => Page = Page.Browse);
        ShowLogs = new RelayCommand(() => Page = Page.Logs);
        ShowSettings = new RelayCommand(() => Page = Page.Settings);

        gameRunning = false; // known after the first refresh
        processTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => PollGame());
        processTimer.Start();
    }

    public ManagerSettings Settings { get; }
    public string? GameOverride { get; private set; }
    public IUiHost? Host { get; set; }

    public HomeViewModel Home { get; }
    public ModsViewModel ModsPage { get; }
    public BrowseViewModel Browse { get; }
    public LogsViewModel Logs { get; }
    public SettingsViewModel SettingsPage { get; }
    public UpdateViewModel Updates { get; }
    public GameUpdateViewModel GameUpdates { get; }

    /// <summary>This start finishes an update (the Manager restarted itself).</summary>
    public bool AfterUpdate { get; }

    public RelayCommand ShowPlay { get; }
    public RelayCommand ShowMods { get; }
    public RelayCommand ShowBrowse { get; }
    public RelayCommand ShowLogs { get; }
    public RelayCommand ShowSettings { get; }

    public Page Page
    {
        get => page;
        set
        {
            if (Set(ref page, value))
            {
                Raise(nameof(CurrentPage));
                Raise(nameof(IsPlay));
                Raise(nameof(IsMods));
                Raise(nameof(IsBrowse));
                Raise(nameof(IsLogs));
                Raise(nameof(IsSettings));
                if (value == Page.Logs)
                    Logs.Reload();
                if (value == Page.Browse)
                    Browse.EnsureLoaded();
            }
        }
    }

    public object CurrentPage => page switch
    {
        Page.Mods => ModsPage,
        Page.Browse => Browse,
        Page.Logs => Logs,
        Page.Settings => SettingsPage,
        _ => Home,
    };

    public bool IsPlay => page == Page.Play;
    public bool IsMods => page == Page.Mods;
    public bool IsBrowse => page == Page.Browse;
    public bool IsLogs => page == Page.Logs;
    public bool IsSettings => page == Page.Settings;

    public GameStatus Status => status;
    public GameInstall? Game => status.Game;
    public bool HasGame => status.Game != null;
    public IReadOnlyList<ModInfo> Mods => mods;
    public SessionSummary? LastSession => lastSession;
    public IReadOnlyList<GameLocator.Searched> Searched => searched;
    public bool IsEnabled(ModInfo mod) => !disabled.Contains(mod.Id);
    public int EnabledCount => mods.Count(m => m.Problem == null && IsEnabled(m));

    public string ModCountText => HasGame && mods.Count > 0 ? mods.Count.ToString() : "";

    public bool IsGameRunning
    {
        get => gameRunning;
        private set
        {
            if (Set(ref gameRunning, value))
            {
                Raise(nameof(GameProcessText));
                Notify();
            }
        }
    }

    public string GameProcessText => gameRunning ? "Game running" : "Game closed";

    /// <summary>True while an install, repair or similar runs; buttons that change files are disabled.</summary>
    public bool Busy
    {
        get => busy;
        private set
        {
            if (Set(ref busy, value))
                Notify();
        }
    }

    public ConfirmRequest? Confirm
    {
        get => confirm;
        private set
        {
            Set(ref confirm, value);
            Raise(nameof(HasConfirm));
        }
    }

    public bool HasConfirm => confirm != null;

    public async Task<ConfirmChoice?> AskAsync(string title, string message, params ConfirmChoice[] choices)
    {
        var request = new ConfirmRequest(title, message, choices);
        Confirm = request;
        try
        {
            return await request.Result;
        }
        finally
        {
            Confirm = null;
        }
    }

    public void UseGameFolder(string dir)
    {
        GameOverride = null;
        Settings.GamePath = dir;
        Settings.Save();
    }

    /// <summary>Re-reads everything from disk. File work runs off the UI thread.</summary>
    public async Task RefreshAsync()
    {
        if (status.State != InstallState.Checking && status.Game == null)
        {
            status = status with { State = InstallState.Checking };
            Notify();
        }

        string? remembered = GameOverride ?? Settings.GamePath;
        var result = await Task.Run(() =>
        {
            GameLocator.Result located = GameLocator.Locate(remembered);
            if (located.Game == null)
                return (located, new GameStatus(InstallState.GameNotFound, null, null, null, Installer.PayloadVersion, null, null),
                    (IReadOnlyList<ModInfo>)[], new HashSet<string>(StringComparer.OrdinalIgnoreCase), (SessionSummary?)null);

            GameStatus s = Installer.GetStatus(located.Game);
            IReadOnlyList<ModInfo> list = ModStore.List(located.Game);
            HashSet<string> off = ModStore.DisabledIds(located.Game);
            SessionSummary? session = LogReader.Summarize(LogReader.CurrentLog(located.Game), list);
            return (located, s, list, off, session);
        });

        searched = result.located.Searched;
        status = result.Item2;
        mods = result.Item3;
        disabled = result.Item4;
        lastSession = result.Item5;
        gameRunning = GameProcess.IsRunning(status.Game);

        // Remember a folder that was found automatically, so the next start is instant.
        if (status.Game != null && GameOverride == null && !string.Equals(Settings.GamePath, status.Game.GameDir, StringComparison.OrdinalIgnoreCase))
        {
            Settings.GamePath = status.Game.GameDir;
            Settings.Save();
        }

        Notify();
        if (page == Page.Logs)
            Logs.Reload();
    }

    /// <summary>
    /// Runs a file-changing operation off the UI thread. Refuses while the game runs. Returns the error
    /// sentence (or null on success) so the page can show it next to the control that caused it.
    /// </summary>
    public async Task<string?> RunAsync(Action work, bool refresh = true)
    {
        if (GameProcess.IsRunning(Game))
        {
            IsGameRunning = true; // rebuilds the pages from the unchanged state, undoing any optimistic switch flip
            return "Ascension Sandbox is running. Close the game first; nothing was changed.";
        }
        Busy = true;
        try
        {
            await Task.Run(work);
            return null;
        }
        catch (Exception e)
        {
            return Describe(e);
        }
        finally
        {
            Busy = false;
            if (refresh)
                await RefreshAsync();
        }
    }

    public static string Describe(Exception e) => e switch
    {
        GameRunningException => "Ascension Sandbox is running. Close the game first; nothing was changed.",
        UnauthorizedAccessException => $"Windows refused access ({e.Message}). If the game is in Program Files, run the Manager as administrator.",
        IOException io => $"{io.Message} Is the game still running?",
        _ => e.Message,
    };

    public string? Launch(bool safeMode)
    {
        if (Game == null)
            return "The game folder isn't set.";
        try
        {
            GameProcess.Launch(Game, safeMode || Settings.AlwaysSafeMode);
            IsGameRunning = true;
            if (Settings.MinimizeOnLaunch)
                Host?.Minimize();
            return null;
        }
        catch (Exception e)
        {
            return $"The game didn't start: {e.Message}";
        }
    }

    public void Open(string path, Action<string> onError)
    {
        try
        {
            if (!File.Exists(path))
                Directory.CreateDirectory(path);
            GameProcess.Open(path);
        }
        catch (Exception e)
        {
            onError($"Couldn't open {path}: {e.Message}");
        }
    }

    private void PollGame()
    {
        bool running = GameProcess.IsRunning(Game);
        if (running == gameRunning)
            return;
        IsGameRunning = running;
        if (!running)
            _ = RefreshAsync(); // the session just ended: the log has news
    }

    private void Notify()
    {
        RaiseAll();
        Home.Update();
        ModsPage.Update();
        Browse?.Update(); // null while the constructor runs
        SettingsPage.Update();
        Updates?.Refresh(); // null while the constructor runs
        GameUpdates?.Refresh();
    }
}
