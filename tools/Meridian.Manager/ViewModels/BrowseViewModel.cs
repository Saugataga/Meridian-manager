using System.Collections.ObjectModel;
using Meridian.Manager.Services;

namespace Meridian.Manager.ViewModels;

/// <summary>A tag in the filter line above the list ("All" has a null tag).</summary>
public sealed class TagFilterViewModel(string text, string? tag, bool active, RelayCommand choose)
{
    public string Text { get; } = text;
    public string? Tag { get; } = tag;
    public bool IsActive { get; } = active;
    public RelayCommand Choose { get; } = choose;
}

public sealed class CatalogRowViewModel : ObservableObject
{
    public CatalogRowViewModel(BrowseViewModel owner, CatalogEntry entry, ModInfo? installed, CatalogRelease? latest, string? releaseProblem,
        bool checking, string? progress, string? note, string? error, GameStatus status)
    {
        Entry = entry;
        Installed = installed;
        Latest = latest;
        Progress = progress;
        Note = note;
        Error = error;

        string? have = status.InstalledMeridian ?? status.PayloadMeridian;
        NeedsMeridian = entry.MinMeridian is { } min && have != null && Installer.IsNewer(min, have) ? min : null;

        (StateText, StateTone) = installed switch
        {
            { Problem: not null } => ("installed, can't be read", Tone.Error),
            not null when latest != null && Installer.IsNewer(latest.Version, installed.Version) => ($"update available, {latest.Version}", Tone.Attention),
            not null => ($"installed {installed.Version}", Tone.Healthy),
            _ => ("not installed", Tone.Muted),
        };

        if (latest != null && (installed == null || installed.Problem != null || Installer.IsNewer(latest.Version, installed.Version)))
            ActionText = installed == null ? $"Install {latest.Version}" : $"Update to {latest.Version}";

        var facts = new List<string>();
        bool otherGame = entry.Games.Count > 0 && status.GameVersion is { } game && !entry.Games.Contains(game, StringComparer.OrdinalIgnoreCase);
        if (NeedsMeridian != null)
            facts.Add($"Needs Meridian {NeedsMeridian} or newer. Update Meridian on the Settings page first.");
        if (otherGame)
            facts.Add($"Made for game {string.Join(", ", entry.Games)}. You have {status.GameVersion}, so it may not work.");
        if (latest == null && !checking && releaseProblem != null)
            facts.Add($"Its release can't be checked: {releaseProblem}.");
        Facts = string.Join(" ", facts);
        FactsTone = NeedsMeridian != null ? Tone.Error : otherGame ? Tone.Attention : Tone.Muted;

        Act = new RelayCommand(() => owner.InstallAsync(this), () => ActionText != null && Progress == null && NeedsMeridian == null && owner.CanChange);
        OpenPage = new RelayCommand(() => owner.OpenPage(this));
        Checking = checking && latest == null;
    }

    public CatalogEntry Entry { get; }
    public ModInfo? Installed { get; }
    public CatalogRelease? Latest { get; }

    public string Name => Entry.Name;
    public string Author => Entry.Author.Length > 0 ? Entry.Author : "unknown";
    public string Description => Entry.Description.Length > 0 ? Entry.Description : "No description.";
    public string TagsText => string.Join(" · ", Entry.Tags);
    public bool HasTags => Entry.Tags.Count > 0;

    public string StateText { get; }
    public Tone StateTone { get; }

    /// <summary>"Install 1.0.7" or "Update to 1.0.7"; null when there is nothing to do (or no release to do it with).</summary>
    public string? ActionText { get; }
    public bool HasAction => ActionText != null && Progress == null;
    public RelayCommand Act { get; }
    public RelayCommand OpenPage { get; }

    public bool Checking { get; }
    public string? NeedsMeridian { get; }

    public string Facts { get; }
    public Tone FactsTone { get; }
    public bool HasFacts => Facts.Length > 0;

    public string? Progress { get; }
    public bool IsWorking => Progress != null;
    public string? Note { get; }
    public bool HasNote => Note != null;
    public string? Error { get; }
    public bool HasError => Error != null;
}

/// <summary>
/// The Browse page: the mod catalog, searchable and filtered by tag, with one-click install and update.
/// Installs go through <see cref="ModStore.InstallZip"/> with the listing's id expected, so a release that
/// holds some other mod is refused before anything in mods/ changes.
/// </summary>
public sealed class BrowseViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private CatalogResult? result;
    private bool loading;
    private bool checkingReleases;
    private string search = "";
    private string? tag;
    private Task loadTask = Task.CompletedTask;
    private DateTime? releasesChecked;
    private readonly Dictionary<string, CatalogRelease> releases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> releaseProblems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> progress = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> notes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> errors = new(StringComparer.OrdinalIgnoreCase);

    public BrowseViewModel(MainViewModel main)
    {
        this.main = main;
        Reload = new RelayCommand(() => LoadAsync(force: true), () => !loading && !checkingReleases);
    }

    public ObservableCollection<CatalogRowViewModel> Rows { get; } = new();
    public ObservableCollection<TagFilterViewModel> Tags { get; } = new();
    public RelayCommand Reload { get; }

    /// <summary>The first load (or the one in progress), for scripted checks.</summary>
    public Task LoadTask => loadTask;

    public bool CanChange => main.HasGame && !main.IsGameRunning && !main.Busy;

    public string Search
    {
        get => search;
        set
        {
            if (Set(ref search, value ?? ""))
                Update();
        }
    }

    public string Summary
    {
        get
        {
            if (loading && result?.Catalog == null)
                return "Reading the catalog…";
            if (result?.Catalog is not { } catalog)
                return "";
            int all = catalog.Mods.Count;
            string count = Rows.Count == all ? HomeViewModel.Plural(all, "mod") : $"{Rows.Count} of {HomeViewModel.Plural(all, "mod")}";
            if (IsOffline)
                return $"{count} in the catalog.";
            string when = checkingReleases ? "Checking for new releases…" : $"Checked {Ago(releasesChecked ?? catalog.Fetched)}.";
            return $"{count} in the catalog. {when}";
        }
    }

    /// <summary>Shown in the attention colour when the live catalog failed and the cached copy is on screen.</summary>
    public string? OfflineText => result is { FromCache: true, Catalog: { } c, Problem: { } p }
        ? $"The catalog can't be reached right now ({p}), so this is the copy from {c.Fetched.ToLocalTime():d MMM, HH:mm}."
        : null;

    public bool IsOffline => OfflineText != null;

    /// <summary>No catalog at all: the first read failed and nothing is cached.</summary>
    public string? FailedText => !loading && result is { Catalog: null, Problem: { } p }
        ? $"The catalog can't be read right now: {p}. Check your connection and press Refresh."
        : null;

    public bool HasFailed => FailedText != null;

    public string? LockedText => main.IsGameRunning && main.HasGame
        ? "Ascension Sandbox is running, so installs are locked until you close it."
        : !main.HasGame ? "Find the game on the Play page first; there's nowhere to install mods yet." : null;

    public bool IsLocked => LockedText != null;
    public bool HasRows => Rows.Count > 0;
    public bool ShowNoMatch => result?.Catalog is { Mods.Count: > 0 } && Rows.Count == 0;
    public bool HasTagFilters => Tags.Count > 1;

    /// <summary>Opening the page reads the catalog once; the cache makes repeat visits instant.</summary>
    public void EnsureLoaded()
    {
        if (result == null && !loading)
            loadTask = LoadAsync(force: false);
    }

    public async Task LoadAsync(bool force)
    {
        if (loading)
            return;
        loading = true;
        Changed();
        try
        {
            result = await CatalogService.LoadAsync(force);
        }
        finally
        {
            loading = false;
            Changed();
        }
        await CheckReleasesAsync(force);
    }

    /// <summary>
    /// One GitHub read per listing. Results are kept for <see cref="CatalogService.FreshFor"/> so moving between
    /// pages doesn't spend the hourly limit GitHub gives unauthenticated checks.
    /// </summary>
    private async Task CheckReleasesAsync(bool force)
    {
        if (result?.Catalog is not { } catalog || catalog.Mods.Count == 0)
            return;
        if (!force && releasesChecked is { } at && DateTime.UtcNow - at < CatalogService.FreshFor)
            return;
        checkingReleases = true;
        Changed();
        try
        {
            var found = await Task.WhenAll(catalog.Mods.Select(async e => (e, await CatalogService.LatestAsync(e))));
            releases.Clear();
            releaseProblems.Clear();
            foreach ((CatalogEntry entry, (CatalogRelease? release, string? problem)) in found)
            {
                if (release != null)
                    releases[entry.Id] = release;
                else if (problem != null)
                    releaseProblems[entry.Id] = problem;
            }
            releasesChecked = DateTime.UtcNow;
            // Mods installed from the catalog usually have no "updates" field; let their Mods rows offer updates too.
            foreach (ModInfo mod in main.Mods)
                main.ModsPage.SetCatalogUpdate(mod.Id, releases.GetValueOrDefault(mod.Id)?.Release);
        }
        finally
        {
            checkingReleases = false;
            Changed();
        }
    }

    private void Changed()
    {
        Update();
        Reload.RaiseCanExecuteChanged();
    }

    /// <summary>Rebuilds the rows from the catalog, the installed mods and the search; called after every refresh.</summary>
    public void Update()
    {
        CatalogData? catalog = result?.Catalog;
        IReadOnlyList<CatalogEntry> all = catalog?.Mods ?? [];

        var tagNames = all.SelectMany(e => e.Tags).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        if (tag != null && !tagNames.Contains(tag, StringComparer.OrdinalIgnoreCase))
            tag = null;
        Tags.Clear();
        Tags.Add(new TagFilterViewModel("All", null, tag == null, new RelayCommand(() => ChooseTag(null))));
        foreach (string t in tagNames)
            Tags.Add(new TagFilterViewModel(Capitalize(t), t, t.Equals(tag, StringComparison.OrdinalIgnoreCase), new RelayCommand(() => ChooseTag(t))));

        string query = search.Trim();
        Rows.Clear();
        foreach (CatalogEntry entry in all)
        {
            if (tag != null && !entry.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                continue;
            if (query.Length > 0 && !Matches(entry, query))
                continue;
            ModInfo? installed = main.Mods.FirstOrDefault(m => m.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
            Rows.Add(new CatalogRowViewModel(this, entry, installed, releases.GetValueOrDefault(entry.Id), releaseProblems.GetValueOrDefault(entry.Id),
                checkingReleases, progress.GetValueOrDefault(entry.Id), notes.GetValueOrDefault(entry.Id), errors.GetValueOrDefault(entry.Id), main.Status));
        }
        RaiseAll();
    }

    private static bool Matches(CatalogEntry e, string query) =>
        e.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || e.Author.Contains(query, StringComparison.OrdinalIgnoreCase)
        || e.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
        || e.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
        || e.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase));

    private void ChooseTag(string? chosen)
    {
        tag = chosen;
        Update();
    }

    internal void OpenPage(CatalogRowViewModel row)
    {
        try
        {
            GameProcess.OpenUrl(row.Entry.Page);
        }
        catch (Exception e)
        {
            errors[row.Entry.Id] = $"The page couldn't be opened: {e.Message}";
            Update();
        }
    }

    /// <summary>Downloads the listing's release file and installs it like "Install from .zip", expecting the listing's id.</summary>
    internal async Task InstallAsync(CatalogRowViewModel row)
    {
        if (row.Latest is not { } latest || main.Game is not { } game)
            return;
        string id = row.Entry.Id;
        string name = row.Name;
        string temp = UpdateService.NewTempFolder();
        notes.Remove(id);
        errors.Remove(id);
        try
        {
            SetProgress(id, "Downloading…");
            string zip = Path.Combine(temp, Path.GetFileName(latest.Asset.Name));
            int shown = -1;
            bool downloaded = false;
            var report = new Progress<double>(p =>
            {
                if (!downloaded && (int)(p * 100) != shown)
                {
                    shown = (int)(p * 100);
                    SetProgress(id, $"Downloading, {shown}%");
                }
            });
            try
            {
                await UpdateService.DownloadAsync(latest.Asset, zip, report);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
            {
                downloaded = true;
                errors[id] = $"{name} wasn't installed: the download didn't finish. Nothing changed.";
                SetProgress(id, null);
                return;
            }
            downloaded = true;
            SetProgress(id, "Installing…");

            ModStore.ZipResult? installed = null;
            string? error = await main.RunAsync(() => installed = ModStore.InstallZip(game, zip, expectedId: id));
            progress.Remove(id);
            if (error != null)
                errors[id] = error;
            else if (installed != null)
                notes[id] = installed.Replaced != null
                    ? $"Updated to {installed.Mod.Version}. It loads the next time the game starts."
                    : $"Installed {installed.Mod.Version}. It loads the next time the game starts.";
            Update();
        }
        finally
        {
            progress.Remove(id);
            UpdateService.TryDelete(temp);
        }
    }

    private void SetProgress(string id, string? text)
    {
        if (text == null)
            progress.Remove(id);
        else
            progress[id] = text;
        Update();
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Ago(DateTime utc)
    {
        TimeSpan span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1)
            return "just now";
        if (span.TotalHours < 1)
            return $"{HomeViewModel.Plural((int)span.TotalMinutes, "minute")} ago";
        if (span.TotalDays < 1)
            return $"{HomeViewModel.Plural((int)span.TotalHours, "hour")} ago";
        return $"on {utc.ToLocalTime():d MMM}";
    }
}
