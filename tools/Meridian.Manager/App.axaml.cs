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

    /// <summary>Actions to run after the first refresh, as if clicked (for scripted checks of a test install).</summary>
    public List<string> Invoke { get; } = new();
}
