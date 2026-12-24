using System.Diagnostics;
using Meridian.Manager.Services;
using Meridian.Patcher;

namespace Meridian.Manager.ViewModels;

public enum GameUpdateStage { None, Available, BackingUp, Downloading, Unpacking, Installing, Patching, Failed, Updated }

/// <summary>
/// Updates of the game itself, for itch.io copies: one plain line on the Play page under Meridian's own
/// ("Game update available: 0.14.9 → 0.14.11. Update game · Changelog"), and a row on the Settings page.
///
/// Nothing happens without a click. Updating asks first, naming the folder the saves are copied to, then:
/// backs up the saves, downloads the Windows zip from itch.io (resumable), checks and unpacks it, swaps the
/// files into the game folder (reversibly), and runs Repair so Meridian hooks the new build.
/// Steam copies are never touched: Steam updates them, and the Settings page says so.
///
/// itch.io is asked at most every few hours (on start, if update checks are on); "Check now" asks at once.
/// </summary>
public sealed class GameUpdateViewModel : ObservableObject
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);

    private readonly MainViewModel main;
    private GameUpdateStage stage;
    private GameBuild? build;
    private string? failure;
    private bool checking;
    private Task checkTask = Task.CompletedTask;
    private (long Done, long Total) bytes;
    private (int Done, int Total) files;
    private string? backupFolder;
    /// <summary>"game folder|version" whose saves were backed up this session: Try again doesn't copy them twice.</summary>
    private string? backedUpFor;
    private string? updatedTo;
    private CancellationTokenSource? cancel;
    private string? steamCheckedFor;
    private bool steam;

    public GameUpdateViewModel(MainViewModel main)
    {
        this.main = main;
        Update = new RelayCommand(RunUpdateAsync, () => CanUpdate);
        Changelog = new RelayCommand(() => OpenUrl(GameUpdateService.DevlogPage));
        CancelDownload = new RelayCommand(() => cancel?.Cancel(), () => stage == GameUpdateStage.Downloading);
        OpenBackup = new RelayCommand(() => main.Open(backupFolder ?? GameUpdater.BackupRoot, e => SetStage(GameUpdateStage.Failed, e)));
        OpenBackups = new RelayCommand(() => main.Open(GameUpdater.BackupRoot, _ => { }));
        CheckNow = new RelayCommand(() => CheckAsync(), () => !checking && Applies);
    }

    public RelayCommand Update { get; }
    public RelayCommand Changelog { get; }
    public RelayCommand CancelDownload { get; }
    public RelayCommand OpenBackup { get; }
    public RelayCommand OpenBackups { get; }
    public RelayCommand CheckNow { get; }

    public Task CheckTask => checkTask;

    private GameInstall? Game => main.Game;
    private string Installed => main.Status.GameVersion ?? "";
    private string Latest => build?.Version ?? main.Settings.LatestGameVersion ?? "";

    /// <summary>A Steam copy: Steam updates it, so the Manager offers nothing.</summary>
    public bool IsSteam
    {
        get
        {
            if (Game == null)
                return false;
            if (steamCheckedFor != Game.GameDir)
            {
                steamCheckedFor = Game.GameDir;
                steam = GameUpdater.IsSteamInstall(Game);
            }
            return steam;
        }
    }

    /// <summary>The Manager can update this copy: a Windows itch.io (standalone) install.</summary>
    private bool Applies => Game != null && GameUpdater.Supported(Game) && !IsSteam;

    private bool Newer => Applies && Installer.IsNewer(Latest, Installed) && Installer.ParseVersion(Installed) != null;

    /// <summary>Downloading or installing: the Play page holds its own buttons until this is over.</summary>
    public bool InProgress => stage is GameUpdateStage.BackingUp or GameUpdateStage.Downloading or GameUpdateStage.Unpacking
        or GameUpdateStage.Installing or GameUpdateStage.Patching;

    private GameUpdateStage Shown => stage == GameUpdateStage.None && Newer ? GameUpdateStage.Available : stage;

    // ------------------------------------------------------------------ the line on the Play page

    public bool ShowLine => Shown != GameUpdateStage.None && (Applies || stage == GameUpdateStage.Updated);

    public string LineText => Shown switch
    {
        GameUpdateStage.Available => $"Game update available: {Installed} → {Latest}.",
        GameUpdateStage.BackingUp => files.Total > 0
            ? $"Backing up your saves to {backupFolder}, {files.Done} of {files.Total} files."
            : $"Backing up your saves to {backupFolder}.",
        GameUpdateStage.Downloading => bytes.Total > 0
            ? $"Downloading Ascension Sandbox {Latest}, {Mb(bytes.Done)} of {Mb(bytes.Total)} MB."
            : $"Downloading Ascension Sandbox {Latest}.",
        GameUpdateStage.Unpacking => $"Checking the download and unpacking {Latest}.",
        GameUpdateStage.Installing => $"Installing Ascension Sandbox {Latest} into the game folder.",
        GameUpdateStage.Patching => "Adding Meridian back into the new build.",
        GameUpdateStage.Failed => failure ?? "",
        GameUpdateStage.Updated => updatedTo ?? "",
        _ => "",
    };

    public Tone LineTone => Shown switch
    {
        GameUpdateStage.Failed => Tone.Error,
        GameUpdateStage.Updated => Tone.Healthy,
        GameUpdateStage.Available => Tone.Text,
        _ => Tone.Muted,
    };

    public bool ShowUpdateButton => Shown is GameUpdateStage.Available || (stage == GameUpdateStage.Failed && Newer);
    public string UpdateText => stage == GameUpdateStage.Failed ? "Try again" : "Update game";
    public bool ShowChangelog => Shown is GameUpdateStage.Available or GameUpdateStage.Failed or GameUpdateStage.Downloading;
    public bool ShowCancel => stage == GameUpdateStage.Downloading;
    public bool ShowOpenBackup => stage == GameUpdateStage.Updated && backupFolder != null && Directory.Exists(backupFolder);

    private bool CanUpdate => Newer && !main.Busy && !InProgress;

    // ------------------------------------------------------------------ Settings

    public bool ShowSettingsRow => Game != null && GameUpdater.Supported(Game) || IsSteam;

    public string SettingsText
    {
        get
        {
            if (IsSteam)
                return "Steam updates this game.";
            if (checking)
                return "Checking itch.io…";
            if (main.Settings.LastGameCheck is not { } when)
                return "Not checked yet.";
            return $"Checked {HomeViewModel.When(when)}: {main.Settings.LastGameCheckResult ?? "no answer"}.";
        }
    }

    public string BackupNote => $"Before an update your saves are copied to {GameUpdater.BackupRoot}. The last {GameUpdater.BackupsKept} backups are kept.";

    // ------------------------------------------------------------------ state

    private void Changed()
    {
        RaiseAll();
        Update.RaiseCanExecuteChanged();
        CancelDownload.RaiseCanExecuteChanged();
        CheckNow.RaiseCanExecuteChanged();
    }

    /// <summary>Called by the main view model when Busy or the game's state changes.</summary>
    public void Refresh() => Changed();

    private void SetStage(GameUpdateStage value, string? why = null)
    {
        stage = value;
        failure = why;
        Changed();
        main.Home.Update();
    }

    // ------------------------------------------------------------------ checking

    /// <summary>On start, if update checks are on and itch.io wasn't asked in the last few hours.</summary>
    public void CheckOnStart()
    {
        if (!main.Settings.CheckForUpdates || !Applies)
            return;
        if (main.Settings.LastGameCheck is { } last && DateTime.Now - last < CheckEvery && GameUpdateService.Feed == null)
        {
            Changed(); // the remembered answer is enough
            return;
        }
        _ = CheckAsync();
    }

    public Task CheckAsync()
    {
        if (checking)
            return checkTask;
        checkTask = RunCheckAsync();
        return checkTask;
    }

    private async Task RunCheckAsync()
    {
        checking = true;
        Changed();
        GameCheckResult result = await GameUpdateService.LatestAsync();
        checking = false;

        string words;
        if (result.Latest is { } latest)
        {
            build = latest;
            main.Settings.LatestGameVersion = latest.Version;
            words = Installer.IsNewer(latest.Version, Installed)
                ? $"Ascension Sandbox {latest.Version} is available"
                : $"up to date, {latest.Version} is the newest on itch.io";
        }
        else
        {
            words = result.Problem ?? "no answer";
        }

        main.Settings.LastGameCheck = DateTime.Now;
        main.Settings.LastGameCheckResult = words;
        main.Settings.Save();
        Changed();
        main.Home.Update();
    }

    // ------------------------------------------------------------------ updating

    public async Task RunUpdateAsync()
    {
        if (!CanUpdate || Game is not { } game)
            return;
        string from = Installed;

        // The upload id comes from a fresh look at the page (the remembered answer only has the version).
        if (build == null || build.Version != Latest)
        {
            await CheckAsync();
            if (build == null)
            {
                SetStage(GameUpdateStage.Failed, $"itch.io couldn't be read: {main.Settings.LastGameCheckResult}. Nothing was changed.");
                return;
            }
            if (!Newer)
                return;
        }
        GameBuild target = build;

        if (GameProcess.IsRunning(game))
        {
            SetStage(GameUpdateStage.Failed, $"Close Ascension Sandbox to update it to {target.Version}. Nothing was changed.");
            return;
        }

        string key = $"{game.GameDir}|{target.Version}";
        bool haveBackup = backedUpFor == key && backupFolder != null && Directory.Exists(backupFolder);
        string backup = haveBackup ? backupFolder! : GameUpdater.NextBackupFolder(target.Version);
        bool meridian = main.Status.InstalledMeridian != null || main.Status.Patch == PatchState.Patched;
        var go = new ConfirmChoice(haveBackup ? "Update" : "Back up saves and update", true, false);
        ConfirmChoice? choice = await main.AskAsync(
            $"Update Ascension Sandbox to {target.Version}?",
            (haveBackup ? $"1. Your saves were already backed up to:\n{backup}\n\n" : $"1. Your saves are copied to:\n{backup}\n\n") +
            $"2. Version {target.Version} downloads from itch.io and goes into {game.GameDir}. " +
            "The Meridian folder, your mods and their settings stay as they are.\n\n" +
            (meridian ? "3. Meridian is added back into the new build.\n\n" : "") +
            "Keep the game closed until this is done.",
            go, new ConfirmChoice("Cancel", false, false));
        if (choice != go)
            return;

        // 1. Saves.
        backupFolder = backup;
        files = (0, 0);
        if (!haveBackup && !await BackUpAsync(backup, from))
            return;
        backedUpFor = key;

        // 2. Download (kept in the game folder's work folder, so a failed try resumes).
        string work = GameUpdater.WorkDir(game);
        string zip = Path.Combine(work, target.FileName);
        bytes = (0, 0);
        SetStage(GameUpdateStage.Downloading);
        var byteProgress = new Progress<(long Done, long Total)>(p =>
        {
            // Words change in whole megabytes only, so the line doesn't flicker.
            bool redraw = p.Done / 1_000_000 != bytes.Done / 1_000_000;
            bytes = p;
            if (redraw)
                Raise(nameof(LineText));
        });
        cancel = new CancellationTokenSource();
        try
        {
            await GameUpdateService.DownloadAsync(target, zip, byteProgress, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            SetStage(GameUpdateStage.Failed, "Download stopped. The game wasn't changed. Try again to pick up where it stopped.");
            return;
        }
        catch (Exception e)
        {
            SetStage(GameUpdateStage.Failed, $"Ascension Sandbox {target.Version} didn't download: {e.Message.TrimEnd('.')}. The game wasn't changed.");
            return;
        }
        finally
        {
            cancel.Dispose();
            cancel = null;
        }

        // 3. Unpack and check, then swap the files in, then hook the new build.
        SetStage(GameUpdateStage.Unpacking);
        string staging = Path.Combine(work, "new");
        string? patchError = null, error = null;
        string? refused = await main.RunAsync(() =>
        {
            try
            {
                GameUpdater.Unpack(zip, staging);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => SetStage(GameUpdateStage.Installing));
                GameUpdater.SwapIn(game, staging, Path.Combine(work, "old"));
            }
            catch (GameUpdateException e)
            {
                error = e.Message;
                return;
            }
            catch (GameRunningException)
            {
                error = $"Close Ascension Sandbox to update it to {target.Version}. The game wasn't changed.";
                return;
            }
            catch (Exception e)
            {
                error = $"Ascension Sandbox {target.Version} wasn't installed: {MainViewModel.Describe(e).TrimEnd('.')}. The game wasn't changed.";
                return;
            }
            finally
            {
                if (error != null)
                    GameUpdater.CleanStaging(game);
            }

            GameUpdater.Clean(game);
            if (!meridian)
                return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => SetStage(GameUpdateStage.Patching));
            try
            {
                Installer.InstallOrRepair(game);
            }
            catch (Exception e)
            {
                patchError = MainViewModel.Describe(e);
            }
        }, refresh: true);

        if (refused != null || error != null)
        {
            SetStage(GameUpdateStage.Failed, refused ?? error);
            return;
        }

        build = null;
        updatedTo = patchError == null
            ? $"Updated to Ascension Sandbox {main.Status.GameVersion ?? target.Version}{(meridian ? " and Meridian added back" : "")}. Saves backed up to {backup}."
            : $"Updated to Ascension Sandbox {target.Version}, but Meridian couldn't be added back: {patchError.TrimEnd('.')}. Use Repair.";
        SetStage(patchError == null ? GameUpdateStage.Updated : GameUpdateStage.Failed, patchError == null ? null : updatedTo);
    }

    /// <summary>Copies the saves off the UI thread, counting files on the line. False (with the reason shown) if it failed.</summary>
    private async Task<bool> BackUpAsync(string backup, string from)
    {
        SetStage(GameUpdateStage.BackingUp);
        var fileProgress = new Progress<(int Done, int Total)>(p =>
        {
            files = p;
            Raise(nameof(LineText));
        });
        string? error = null;
        string? refused = await main.RunAsync(() =>
        {
            try
            {
                GameUpdater.BackupSaves(backup, from, fileProgress);
            }
            catch (GameUpdateException e)
            {
                error = e.Message;
            }
        }, refresh: false);
        if (refused == null && error == null)
            return true;
        SetStage(GameUpdateStage.Failed, refused ?? error);
        return false;
    }

    // ------------------------------------------------------------------ helpers

    private static string Mb(long bytes) => (bytes / 1_000_000.0).ToString("0");

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception)
        {
            // No browser registered: nothing useful to say.
        }
    }
}
