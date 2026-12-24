using System.Collections.ObjectModel;
using Meridian.Manager.Services;
using Meridian.Patcher;

namespace Meridian.Manager.ViewModels;

public sealed class ModRowViewModel : ObservableObject
{
    private readonly ModsViewModel owner;
    private bool enabled;
    private bool expanded;
    private string? rowError;

    public ModRowViewModel(ModsViewModel owner, ModInfo info, bool enabled, ModRun? run, bool gameRunning, bool hasSession,
        ReleaseInfo? update = null, string? updateProgress = null, string? conflict = null, string? patchProblem = null)
    {
        this.owner = owner;
        Info = info;
        Update = update;
        UpdateProgress = updateProgress;
        this.enabled = enabled;
        (SessionText, SessionTone, SessionReason) = Describe(info, enabled, run, gameRunning, hasSession);
        if (enabled && info.Problem == null && patchProblem != null)
            (SessionText, SessionTone, SessionReason) = ("not patched", Tone.Error, patchProblem);
        else if (enabled && info.Problem == null && conflict != null)
            (SessionText, SessionTone) = ("conflict", Tone.Attention);
        Warning = enabled ? conflict : null;
        ToggleExpanded = new RelayCommand(() => owner.Expand(this));
        OpenFolder = new RelayCommand(() => owner.OpenModFolder(this));
        Remove = new RelayCommand(() => owner.RemoveAsync(this));
        SeeLog = new RelayCommand(() => owner.SeeLog());
        UpdateMod = new RelayCommand(() => owner.UpdateModAsync(this), () => Update != null && UpdateProgress == null && owner.CanChange);
    }

    /// <summary>A newer release from the repository in the manifest's "updates" field.</summary>
    public ReleaseInfo? Update { get; }
    public string? UpdateProgress { get; }
    public RelayCommand UpdateMod { get; }
    public bool HasUpdate => Update != null && UpdateProgress == null;
    public bool IsUpdating => UpdateProgress != null;
    public string UpdateText => Update == null ? "" : $"Update to {Update.Version}";

    public ModInfo Info { get; }
    public string Name => Info.Name;
    public string Version => Info.Version;
    public string Author => Info.Author.Length > 0 ? Info.Author : "unknown";
    public string Description => Info.Description.Length > 0 ? Info.Description : "No description.";
    public string FolderText => Path.Combine("mods", Path.GetFileName(Info.Directory));
    public string Facts => Info.Problem ?? $"id {Info.Id}" + (Info.MinMeridian is { Length: > 0 } min ? $" · needs Meridian {min} or newer" : "");
    public Tone FactsTone => Info.Problem != null ? Tone.Error : Tone.Muted;

    public string SessionText { get; }
    public Tone SessionTone { get; }
    public string? SessionReason { get; }
    public bool HasSessionReason => SessionReason != null;

    /// <summary>Another enabled mod says it can't run with this one.</summary>
    public string? Warning { get; }
    public bool HasWarning => Warning != null;
    public bool ShowSeeLog => SessionTone == Tone.Error && Info.Problem == null;

    public RelayCommand ToggleExpanded { get; }
    public RelayCommand OpenFolder { get; }
    public RelayCommand Remove { get; }
    public RelayCommand SeeLog { get; }

    public bool CanToggle => Info.Problem == null && owner.CanChange;
    public bool CanRemove => owner.CanChange;

    public bool IsEnabled
    {
        get => enabled;
        set
        {
            if (enabled == value)
                return;
            bool previous = enabled;
            enabled = value;
            Raise();
            Raise(nameof(NameTone));
            _ = owner.SetEnabledAsync(this, value, previous);
        }
    }

    /// <summary>Puts the switch back without writing anything (used when a write is refused).</summary>
    public Tone NameTone => enabled && Info.Problem == null ? Tone.Text : Tone.Muted;

    public bool IsExpanded
    {
        get => expanded;
        set => Set(ref expanded, value);
    }

    public string? RowError
    {
        get => rowError;
        set
        {
            Set(ref rowError, value);
            Raise(nameof(HasRowError));
        }
    }

    public bool HasRowError => rowError != null;

    internal void RaiseCanChange()
    {
        Raise(nameof(CanToggle));
        Raise(nameof(CanRemove));
    }

    private static (string, Tone, string?) Describe(ModInfo info, bool enabled, ModRun? run, bool gameRunning, bool hasSession)
    {
        if (info.Problem != null)
            return ("can't be read", Tone.Error, null);
        if (!enabled)
            return run?.State == ModRunState.Loaded && gameRunning ? ("running, off next time", Tone.Attention, null) : ("off", Tone.Muted, null);
        return run?.State switch
        {
            ModRunState.Failed => ("failed", Tone.Error, run.Reason),
            ModRunState.Skipped => ("skipped", Tone.Error, run.Reason),
            ModRunState.Loaded => (gameRunning ? "running" : "loaded", Tone.Healthy, null),
            ModRunState.Off => (gameRunning ? "on next time" : "on, was off", Tone.Muted, null),
            _ => (hasSession ? "new, not run yet" : "not run yet", Tone.Muted, null),
        };
    }
}

/// <summary>The Mods page: a table with inline switches; a row opens in place for details.</summary>
public sealed class ModsViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private string? installError;
    private string? installNote;
    private bool dragging;
    private string dragText = "";
    private readonly Dictionary<string, ReleaseInfo> updates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> updating = new(StringComparer.OrdinalIgnoreCase);

    public ModsViewModel(MainViewModel main)
    {
        this.main = main;
        InstallZip = new RelayCommand(PickZipAsync, () => CanChange);
        OpenModsFolder = new RelayCommand(() =>
        {
            if (main.Game != null)
                main.Open(Installer.ModsDir(main.Game), e => InstallError = e);
        });
        RestoreBundled = new RelayCommand(RestoreBundledAsync, () => CanChange);
    }

    public ObservableCollection<ModRowViewModel> Rows { get; } = new();

    public RelayCommand InstallZip { get; }
    public RelayCommand OpenModsFolder { get; }
    public RelayCommand RestoreBundled { get; }

    public bool HasGame => main.HasGame;
    public bool IsEmpty => main.HasGame && Rows.Count == 0;
    public bool HasRows => Rows.Count > 0;

    /// <summary>Mods can change only when Meridian's folder exists and the game is closed.</summary>
    public bool CanChange => main.HasGame && !main.IsGameRunning && !main.Busy;

    public string Summary
    {
        get
        {
            if (!main.HasGame)
                return "Find the game on the Play page first.";
            if (Rows.Count == 0)
                return "Nothing installed yet.";
            int on = main.EnabledCount;
            return $"{HomeViewModel.Plural(Rows.Count, "mod")} installed, {on} on. Changes apply the next time the game starts.";
        }
    }

    public string? LockedText => main.IsGameRunning && main.HasGame
        ? "Ascension Sandbox is running, so mods are locked until you close it."
        : null;

    public bool IsLocked => LockedText != null;
    public bool ShowSummary => !IsLocked;

    public string BundledName => Installer.BundledMods().FirstOrDefault()?.Name is { } n ? $"Put back {n}" : "";
    public bool CanRestoreBundled => BundledName.Length > 0;

    public string? InstallError
    {
        get => installError;
        set
        {
            Set(ref installError, value);
            Raise(nameof(HasInstallError));
        }
    }

    public bool HasInstallError => installError != null;

    public string? InstallNote
    {
        get => installNote;
        set
        {
            Set(ref installNote, value);
            Raise(nameof(HasInstallNote));
        }
    }

    public bool HasInstallNote => installNote != null;

    public bool IsDragging
    {
        get => dragging;
        set => Set(ref dragging, value);
    }

    public string DragText
    {
        get => dragText;
        set => Set(ref dragText, value);
    }

    public string DragDetail { get; private set; } = "";

    /// <summary>Enabled mods that say they can't run together, as one line; null when there are none.</summary>
    public string? ConflictText { get; private set; }
    public bool HasConflicts => ConflictText != null;

    public void Update()
    {
        string? open = Rows.FirstOrDefault(r => r.IsExpanded)?.Info.Id;
        Rows.Clear();
        List<(ModInfo A, ModInfo B)> conflicts = ModStore.Conflicts(main.Mods, main.IsEnabled);
        ConflictText = conflicts.Count == 0 ? null
            : string.Join(" ", conflicts.Select(c => $"{c.A.Name} and {c.B.Name} don't work together. Turn one of them off."));
        PatchRecord? record = main.Game == null ? null : PatchRecord.Read(main.Game);
        foreach (ModInfo mod in main.Mods)
        {
            ModRun? run = main.LastSession?.Mods.GetValueOrDefault(mod.Id);
            ReleaseInfo? update = updates.GetValueOrDefault(mod.Id) is { } u && Installer.IsNewer(u.Version, mod.Version) ? u : null;
            string? conflict = conflicts.Where(c => c.A == mod || c.B == mod).Select(c => c.A == mod ? c.B : c.A)
                .Select(other => $"{other.Name} is also on, and the two don't work together. Turn one of them off.").FirstOrDefault();
            string? patchProblem = main.Game == null ? null : ModStore.PatchProblem(main.Game, mod, record);
            var row = new ModRowViewModel(this, mod, main.IsEnabled(mod), run, main.IsGameRunning, main.LastSession != null,
                update, updating.GetValueOrDefault(mod.Id), conflict, patchProblem);
            if (mod.Id == open)
                row.IsExpanded = true;
            Rows.Add(row);
        }
        RaiseAll();
        InstallZip.RaiseCanExecuteChanged();
        RestoreBundled.RaiseCanExecuteChanged();
    }

    internal void Expand(ModRowViewModel row)
    {
        bool open = !row.IsExpanded;
        foreach (ModRowViewModel r in Rows)
            r.IsExpanded = false;
        row.IsExpanded = open;
    }

    internal async Task SetEnabledAsync(ModRowViewModel row, bool enabled, bool previous)
    {
        if (main.Game is not { } game)
            return;
        string id = row.Info.Id;
        string? error = await main.RunAsync(() => ModStore.SetEnabled(game, id, enabled));
        ShowRowError(id, error);
    }

    /// <summary>Rows are rebuilt after every refresh, so errors are attached to the new row by id.</summary>
    private void ShowRowError(string id, string? error)
    {
        if (error == null || Rows.FirstOrDefault(r => r.Info.Id == id) is not { } row)
            return;
        foreach (ModRowViewModel r in Rows)
            r.IsExpanded = false;
        row.RowError = error;
        row.IsExpanded = true;
    }

    internal void OpenModFolder(ModRowViewModel row) => main.Open(row.Info.Directory, e => row.RowError = e);

    internal async Task RemoveAsync(ModRowViewModel row)
    {
        if (main.Game == null)
            return;
        var remove = new ConfirmChoice($"Remove {row.Name}", false, true);
        ConfirmChoice? choice = await main.AskAsync(
            $"Remove {row.Name}?",
            $"Its folder ({row.FolderText}) is deleted, including any settings it saved there.",
            remove, new ConfirmChoice("Keep it", true, false));
        if (choice != remove)
            return;
        string id = row.Info.Id;
        ShowRowError(id, await main.RunAsync(() => ModStore.Remove(main.Game!, row.Info)));
    }

    internal void SeeLog() => main.Page = Page.Logs;

    private async Task PickZipAsync()
    {
        string? zip = main.Host == null ? null : await main.Host.PickZipAsync();
        if (zip != null)
            await InstallFromAsync(zip);
    }

    /// <summary>Also used by drag and drop.</summary>
    public async Task InstallFromAsync(string zipPath, string? expectedId = null)
    {
        InstallError = null;
        InstallNote = null;
        if (main.Game is not { } game)
        {
            InstallError = "Find the game first; there's nowhere to install the mod yet.";
            return;
        }
        if (!zipPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            InstallError = $"{Path.GetFileName(zipPath)} wasn't installed: only .zip files can be installed. Nothing changed.";
            return;
        }
        ModStore.ZipResult? result = null;
        string? error = await main.RunAsync(() => result = ModStore.InstallZip(game, zipPath, expectedId));
        if (error != null)
        {
            InstallError = error;
            return;
        }
        if (result?.PatchProblem != null)
        {
            InstallError = result.PatchProblem;
            return;
        }
        if (result != null)
        {
            InstallNote = result.Replaced != null
                ? $"Installed {result.Mod.Name} {result.Mod.Version}, replacing {result.Replaced.Version}."
                : $"Installed {result.Mod.Name} {result.Mod.Version}.";
            foreach (ModRowViewModel r in Rows)
                r.IsExpanded = r.Info.Id == result.Mod.Id;
        }
    }

    public void BeginDrag(string? fileName)
    {
        DragText = fileName == null ? "Drop to install" : "Drop to install";
        DragDetail = fileName == null
            ? "Only .zip files can be installed."
            : main.IsGameRunning
                ? $"{fileName}: close the game first, or this will be refused."
                : $"{fileName}. It is checked for a manifest.json before anything is written.";
        Raise(nameof(DragDetail));
        IsDragging = true;
    }

    // ------------------------------------------------------------------ mod updates ("updates": "github:owner/repo")

    /// <summary>Checks every mod whose manifest names a GitHub repository. Silent: a failed check shows nothing.</summary>
    public async Task CheckUpdatesAsync()
    {
        var targets = main.Mods
            .Where(m => m.Problem == null && UpdateService.ParseGitHub(m.Updates) != null)
            .Select(m => (m.Id, Repo: UpdateService.ParseGitHub(m.Updates)!))
            .ToList();
        if (targets.Count == 0)
            return;
        CheckResult[] results = await Task.WhenAll(targets.Select(t => UpdateService.LatestAsync(t.Repo)));
        for (int i = 0; i < targets.Count; i++)
        {
            if (results[i].Release is { } release && release.Zip() != null)
                updates[targets[i].Id] = release;
            else
                updates.Remove(targets[i].Id);
        }
        Update();
    }

    /// <summary>
    /// A newer release found through the catalog (Browse page). Only for mods whose manifest has no "updates" field:
    /// a mod that names its own repository is checked there.
    /// </summary>
    internal void SetCatalogUpdate(string id, ReleaseInfo? release)
    {
        if (main.Mods.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is not { Problem: null } mod
            || UpdateService.ParseGitHub(mod.Updates) != null)
            return;
        if (release != null)
            updates[id] = release;
        else
            updates.Remove(id);
        Update();
    }

    /// <summary>Downloads the release's first .zip and installs it like "Install from .zip", checking it is the same mod.</summary>
    internal async Task UpdateModAsync(ModRowViewModel row)
    {
        if (row.Update?.Zip() is not { } asset || main.Game == null)
            return;
        string id = row.Info.Id;
        string name = row.Name;
        string temp = UpdateService.NewTempFolder();
        try
        {
            InstallError = null;
            InstallNote = null;
            SetUpdating(id, "Downloading…");
            string zip = Path.Combine(temp, Path.GetFileName(asset.Name).EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(asset.Name) : id + ".zip");
            int shown = -1;
            bool downloaded = false;
            // Progress<T> posts to the UI thread, so a last report can arrive after the download ended.
            var report = new Progress<double>(p =>
            {
                if (!downloaded && (int)(p * 100) != shown)
                {
                    shown = (int)(p * 100);
                    SetUpdating(id, $"Downloading, {shown}%");
                }
            });
            try
            {
                await UpdateService.DownloadAsync(asset, zip, report);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
            {
                downloaded = true;
                SetUpdating(id, null);
                ShowRowError(id, $"{name} wasn't updated: the download didn't finish. Nothing changed.");
                return;
            }
            downloaded = true;
            SetUpdating(id, null);
            await InstallFromAsync(zip, expectedId: id);
            if (InstallError != null)
                ShowRowError(id, InstallError);
        }
        finally
        {
            UpdateService.TryDelete(temp);
        }
    }

    private void SetUpdating(string id, string? text)
    {
        if (text == null)
            updating.Remove(id);
        else
            updating[id] = text;
        Update();
    }

    private async Task RestoreBundledAsync()
    {
        if (main.Game is not { } game)
            return;
        InstallError = await main.RunAsync(() => Installer.RestoreBundledMods(game));
    }
}
