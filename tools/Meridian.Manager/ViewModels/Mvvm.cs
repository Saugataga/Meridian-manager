using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Meridian.Manager.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>Re-reads every property (used after a refresh replaces the underlying state).</summary>
    protected void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

public sealed class RelayCommand(Func<object?, Task> run, Func<bool>? canRun = null) : ICommand
{
    private bool running;

    public RelayCommand(Action run, Func<bool>? canRun = null) : this(_ => { run(); return Task.CompletedTask; }, canRun) { }

    public RelayCommand(Func<Task> run, Func<bool>? canRun = null) : this(_ => run(), canRun) { }

    public static RelayCommand WithParameter<T>(Action<T> run) => new(p => { if (p is T t) run(t); return Task.CompletedTask; });

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !running && (canRun?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;
        running = true;
        RaiseCanExecuteChanged();
        try
        {
            await run(parameter);
        }
        finally
        {
            running = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
