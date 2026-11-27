using Avalonia.Threading;
using Meridian.Manager.Services;

namespace Meridian.Manager.ViewModels;

public enum UpdateStage { None, Available, Downloading, Installing, Restarting, Failed, Updated }

/// <summary>
/// Meridian's own updates: one plain line on the Play page ("Meridian 0.2.0 is out. Update · What's new"),
/// and the check settings on the Settings page.
/// </summary>
public sealed class UpdateViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private UpdateStage stage;
    private ReleaseInfo? latest;
    private double progress;
    private string? failure;
    private bool checking;
    private Task checkTask = Task.CompletedTask;

    public UpdateViewModel(MainViewModel main)
    {
        this.main = main;
        Update = new RelayCommand(RunUpdateAsync, () => CanUpdate);
        WhatsNew = new RelayCommand(ShowWhatsNewAsync, () => latest != null);
        CheckNow = new RelayCommand(() => CheckAsync(), () => !checking);
        if (main.AfterUpdate)
            stage = UpdateStage.Updated;
    }

    public RelayCommand Update { get; }
    public RelayCommand WhatsNew { get; }
    public RelayCommand CheckNow { get; }

    public Task CheckTask => checkTask;
    private string Version => latest?.Version ?? "";

    // ------------------------------------------------------------------ the line on the Play page

    public bool ShowLine => stage != UpdateStage.None;

    public string LineText => stage switch
    {
        UpdateStage.Available => $"Meridian {Version} is out.",
        UpdateStage.Downloading => progress > 0 ? $"Downloading Meridian {Version}, {progress:P0}." : $"Downloading Meridian {Version}.",
        UpdateStage.Installing => $"Installing Meridian {Version}.",
        UpdateStage.Restarting => $"Restarting as Meridian {Version}.",
        UpdateStage.Failed => failure ?? "",
        UpdateStage.Updated => $"Updated to Meridian {UpdateService.CurrentVersion}.",
        _ => "",
    };

    public Tone LineTone => stage switch
    {
        UpdateStage.Failed => Tone.Error,
        UpdateStage.Updated => Tone.Healthy,
        UpdateStage.Available => Tone.Text,
        _ => Tone.Muted,
    };

    public bool ShowUpdateButton => stage is UpdateStage.Available or UpdateStage.Failed;
    public string UpdateText => stage == UpdateStage.Failed ? "Try again" : "Update";
    public bool ShowWhatsNew => latest != null && stage is UpdateStage.Available or UpdateStage.Failed or UpdateStage.Downloading;

    private bool CanUpdate => latest != null && !main.Busy && stage is UpdateStage.Available or UpdateStage.Failed;

    // ------------------------------------------------------------------ Settings

    public bool CheckForUpdates
    {
        get => main.Settings.CheckForUpdates;
        set
        {
            main.Settings.CheckForUpdates = value;
            main.Settings.Save();
            Raise();
        }
    }

    public string LastCheckText
    {
        get
        {
            if (checking)
                return "Checking…";
            if (main.Settings.LastUpdateCheck is not { } when)
                return main.Settings.CheckForUpdates ? "Not checked yet." : "Never checked.";
            return $"Checked {HomeViewModel.When(when)}: {main.Settings.LastUpdateResult ?? "no answer"}.";
        }
    }

    public string ManagerVersion => UpdateService.CurrentVersion;

    private void Changed()
    {
        RaiseAll();
        Update.RaiseCanExecuteChanged();
        WhatsNew.RaiseCanExecuteChanged();
        CheckNow.RaiseCanExecuteChanged();
    }

    /// <summary>Called by the main view model when Busy or the game's state changes.</summary>
    public void Refresh() => Changed();

    // ------------------------------------------------------------------ checking

    /// <summary>On start, if allowed. Mods with an "updates" field are checked at the same time.</summary>
    public void CheckOnStart()
    {
        if (main.Settings.CheckForUpdates)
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
        Task mods = main.ModsPage.CheckUpdatesAsync();
        CheckResult result = await UpdateService.LatestAsync(UpdateService.MeridianRepo);
        checking = false;

        string words;
        if (result.Release is { } release)
        {
            bool newer = Installer.IsNewer(release.Version, UpdateService.CurrentVersion);
            words = newer ? $"Meridian {release.Version} is available" : $"up to date, {UpdateService.CurrentVersion} is the newest";
            if (newer)
            {
                latest = release;
                if (stage is UpdateStage.None or UpdateStage.Updated or UpdateStage.Available)
                    stage = UpdateStage.Available;
            }
        }
        else
        {
            words = result.Problem ?? "no answer";
        }

        main.Settings.LastUpdateCheck = DateTime.Now;
        main.Settings.LastUpdateResult = words;
        main.Settings.Save();
        Changed();
        await mods;
    }

    // ------------------------------------------------------------------ updating

    private async Task ShowWhatsNewAsync()
    {
        if (latest is not { } release)
            return;
        string body = release.Body.Length > 0 ? release.Body : "This release has no notes.";
        var update = new ConfirmChoice("Update", true, false);
        var close = new ConfirmChoice("Close", false, false);
        ConfirmChoice? choice = CanUpdate
            ? await main.AskAsync($"What's new in Meridian {release.Version}", body, update, close)
            : await main.AskAsync($"What's new in Meridian {release.Version}", body, close);
        if (choice == update)
            await RunUpdateAsync();
    }

    private void SetStage(UpdateStage value, string? why = null)
    {
        stage = value;
        failure = why;
        Changed();
    }

    public async Task RunUpdateAsync()
    {
        if (latest is not { } release || !CanUpdate)
            return;
        if (GameProcess.IsRunning(main.Game))
        {
            SetStage(UpdateStage.Failed, $"Close Ascension Sandbox to update to Meridian {release.Version}. Nothing was changed.");
            return;
        }
        if (release.Zip($"Meridian-{release.Version}.zip") is not { } asset)
        {
            SetStage(UpdateStage.Failed, $"Meridian {release.Version} wasn't installed: the release has no Meridian zip to download.");
            return;
        }

        string temp = UpdateService.NewTempFolder();
        try
        {
            progress = 0;
            SetStage(UpdateStage.Downloading);
            string zip = Path.Combine(temp, "Meridian-" + release.Version + ".zip");
            var report = new Progress<double>(p =>
            {
                // Words change in whole percents only, so the line doesn't flicker.
                if ((int)(p * 100) != (int)(progress * 100))
                {
                    progress = p;
                    Raise(nameof(LineText));
                }
            });
            try
            {
                await UpdateService.DownloadAsync(asset, zip, report);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
            {
                SetStage(UpdateStage.Failed, e is HttpRequestException or TaskCanceledException
                    ? $"Meridian {release.Version} wasn't installed: the download didn't finish. Nothing changed."
                    : $"Meridian {release.Version} wasn't installed: {e.Message.TrimEnd('.')}. Nothing changed.");
                return;
            }

            SetStage(UpdateStage.Installing);
            // Meridian goes into the game only if it is already there; otherwise Install uses the new payload later.
            var game = main.Status.InstalledMeridian != null || main.Status.State is InstallState.NeedsRepair ? main.Game : null;
            string? error = null;
            string? refused = await main.RunAsync(() =>
            {
                try
                {
                    SelfUpdater.Prepared prepared = SelfUpdater.Unpack(zip, Path.Combine(temp, "release"), release.Version);
                    SelfUpdater.Apply(prepared, release.Version, game, App.Options.RelaunchArgs);
                }
                catch (UpdateFailedException e)
                {
                    error = e.Message;
                }
                catch (Exception e)
                {
                    error = $"Meridian {release.Version} wasn't installed: {e.Message.TrimEnd('.')}. Nothing changed.";
                }
            }, refresh: false);

            if (refused != null || error != null)
            {
                SetStage(UpdateStage.Failed, refused != null ? $"Close Ascension Sandbox to update to Meridian {release.Version}. Nothing was changed." : error);
                await main.RefreshAsync();
                return;
            }

            SetStage(UpdateStage.Restarting);
            UpdateService.TryDelete(temp);
            await Task.Delay(400);
            App.Exit();
        }
        finally
        {
            if (stage != UpdateStage.Restarting)
                UpdateService.TryDelete(temp);
        }
    }
}
