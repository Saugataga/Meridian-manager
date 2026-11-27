using Avalonia.Threading;
using Meridian.Manager.Services;

namespace Meridian.Manager.ViewModels;

public enum LogFilter { Everything, Problems, Errors }

public sealed class LogLineViewModel(LogEntry entry)
{
    public LogEntry Entry { get; } = entry;
    public string Time => Entry.Time.Length >= 8 ? Entry.Time[..8] : Entry.Time;
    public string Source => Entry.Level switch
    {
        LogLevel.Warn => $"{ShortSource} · warning",
        LogLevel.Error => $"{ShortSource} · error",
        _ => ShortSource,
    };
    private string ShortSource => Entry.Source.StartsWith("meridian.", StringComparison.Ordinal) ? Entry.Source["meridian.".Length..] : Entry.Source;
    public string Message => Entry.Message;
    public string Detail => Entry.Detail;
    public bool HasDetail => Entry.HasDetail;
    public Tone SourceTone => Entry.Level switch { LogLevel.Warn => Tone.Attention, LogLevel.Error => Tone.Error, _ => Tone.Muted };
    public Tone MessageTone => Entry.Level switch { LogLevel.Warn => Tone.Attention, LogLevel.Error => Tone.Error, LogLevel.Debug => Tone.Muted, _ => Tone.Text };
    public bool IsError => Entry.Level == LogLevel.Error;
}

/// <summary>The Logs page: meridian.log / meridian.prev.log, filterable, refreshed while the game writes.</summary>
public sealed class LogsViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private readonly DispatcherTimer timer;
    private bool previous;
    private LogFilter filter = LogFilter.Everything;
    private IReadOnlyList<LogEntry> entries = [];
    private IReadOnlyList<LogLineViewModel> lines = [];
    private DateTime loadedStamp;
    private string? error;
    private string? note;

    public LogsViewModel(MainViewModel main)
    {
        this.main = main;
        ShowCurrent = new RelayCommand(() => Previous = false);
        ShowPrevious = new RelayCommand(() => Previous = true);
        ShowEverything = new RelayCommand(() => Filter = LogFilter.Everything);
        ShowProblems = new RelayCommand(() => Filter = LogFilter.Problems);
        ShowErrors = new RelayCommand(() => Filter = LogFilter.Errors);
        Copy = new RelayCommand(CopyAsync, () => lines.Count > 0);
        OpenFile = new RelayCommand(() => { if (PathOnDisk is { } p) main.Open(p, e => Error = e); }, () => FileExists);
        OpenFolder = new RelayCommand(() => { if (main.Game != null) main.Open(Installer.LogsDir(main.Game), e => Error = e); });

        // While the page is open, follow the log the game is writing.
        timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) =>
        {
            if (main.Page == Page.Logs)
                Reload(onlyIfChanged: true);
        });
        timer.Start();
    }

    public RelayCommand ShowCurrent { get; }
    public RelayCommand ShowPrevious { get; }
    public RelayCommand ShowEverything { get; }
    public RelayCommand ShowProblems { get; }
    public RelayCommand ShowErrors { get; }
    public RelayCommand Copy { get; }
    public RelayCommand OpenFile { get; }
    public RelayCommand OpenFolder { get; }

    public bool Previous
    {
        get => previous;
        set
        {
            if (Set(ref previous, value))
            {
                Raise(nameof(IsCurrent));
                Reload();
            }
        }
    }

    public bool IsCurrent => !previous;

    public LogFilter Filter
    {
        get => filter;
        set
        {
            if (Set(ref filter, value))
            {
                Raise(nameof(IsEverything));
                Raise(nameof(IsProblems));
                Raise(nameof(IsErrors));
                ApplyFilter();
            }
        }
    }

    public bool IsEverything => filter == LogFilter.Everything;
    public bool IsProblems => filter == LogFilter.Problems;
    public bool IsErrors => filter == LogFilter.Errors;

    public IReadOnlyList<LogLineViewModel> Lines => lines;
    public bool HasLines => lines.Count > 0;

    public string? PathOnDisk => main.Game == null ? null : previous ? LogReader.PreviousLog(main.Game) : LogReader.CurrentLog(main.Game);
    public bool FileExists => PathOnDisk is { } p && File.Exists(p);
    public string RelativePath => previous ? Path.Combine("Meridian", "logs", "meridian.prev.log") : Path.Combine("Meridian", "logs", "meridian.log");

    public string Summary
    {
        get
        {
            if (main.Game == null)
                return "Find the game first; logs live in its Meridian folder.";
            if (!FileExists)
                return previous ? "There's no previous session yet." : "No log yet. Meridian writes one each time the game starts with it.";
            int warnings = entries.Count(e => e.Level == LogLevel.Warn);
            int errors = entries.Count(e => e.Level == LogLevel.Error);
            string started = loadedStamp == default ? "" : $" started {HomeViewModel.When(loadedStamp)}";
            string which = previous ? "The session before that" : main.IsGameRunning ? "This session" : "Last session";
            return $"{which}{started}. {HomeViewModel.Plural(warnings, "warning")}, {HomeViewModel.Plural(errors, "error")}.";
        }
    }

    public string EmptyText => !FileExists ? "" : filter switch
    {
        LogFilter.Errors => "No errors in this session.",
        LogFilter.Problems => "No warnings or errors in this session.",
        _ => "The log is empty.",
    };

    public bool ShowEmpty => FileExists && lines.Count == 0;

    public string? Error
    {
        get => error;
        private set
        {
            Set(ref error, value);
            Raise(nameof(HasError));
        }
    }

    public bool HasError => error != null;

    public string? Note
    {
        get => note;
        private set
        {
            Set(ref note, value);
            Raise(nameof(HasNote));
        }
    }

    public bool HasNote => note != null;

    private DateTime lastWrite;

    public void Reload(bool onlyIfChanged = false)
    {
        string? path = PathOnDisk;
        DateTime write = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
        if (onlyIfChanged && write == lastWrite)
            return;
        lastWrite = write;
        Error = null;

        if (path == null || write == default)
        {
            entries = [];
        }
        else
        {
            try
            {
                entries = LogReader.Parse(LogReader.ReadShared(path));
                SessionSummary? s = LogReader.Summarize(path, []);
                loadedStamp = s?.Started ?? default;
            }
            catch (IOException e)
            {
                entries = [];
                Error = $"Couldn't read the log: {e.Message}";
            }
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<LogEntry> shown = filter switch
        {
            LogFilter.Errors => entries.Where(e => e.Level == LogLevel.Error),
            LogFilter.Problems => entries.Where(e => e.Level >= LogLevel.Warn),
            _ => entries,
        };
        lines = shown.Select(e => new LogLineViewModel(e)).ToList();
        RaiseAll();
        Copy.RaiseCanExecuteChanged();
        OpenFile.RaiseCanExecuteChanged();
    }

    private async Task CopyAsync()
    {
        if (main.Host == null)
            return;
        await main.Host.CopyAsync(string.Join(Environment.NewLine, lines.Select(l => l.Entry.FullText)));
        Note = filter == LogFilter.Everything ? "Copied the whole log." : $"Copied {HomeViewModel.Plural(lines.Count, "line")}.";
    }
}
