using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Meridian.Manager.Services;
using Meridian.Manager.ViewModels;
using Meridian.Manager.Views;

namespace Meridian.Manager;

public partial class App : Application
{
    public static StartOptions Options { get; set; } = new();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ManagerSettings settings = ManagerSettings.Load();
            ApplyTheme(Options.Theme ?? settings.Theme);
            var vm = new MainViewModel(settings, Options.GameDir, Options.Page);
            var window = new MainWindow { DataContext = vm };
            vm.Host = window;
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Closes the Manager (after an update has started its replacement).</summary>
    public static void Exit()
    {
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    /// <summary>"System" follows the OS live (Avalonia's Default variant); "Light"/"Dark" pin it.</summary>
    public static void ApplyTheme(string theme)
    {
        if (Current == null)
            return;
        Current.RequestedThemeVariant = theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}

public sealed class StartOptions
{
    public string? GameDir { get; set; }
    public Page Page { get; set; } = Page.Play;
    public string? Theme { get; set; }

    /// <summary>The process an update replaced (--after-update): this start finishes that update.</summary>
    public int? AfterUpdatePid { get; set; }

    /// <summary>This start's arguments, minus one-off actions: passed on when an update restarts the Manager.</summary>
    public List<string> RelaunchArgs { get; } = new();

    /// <summary>Actions to run after the first refresh, as if clicked (for scripted checks of a test install).</summary>
    public List<string> Invoke { get; } = new();
}
