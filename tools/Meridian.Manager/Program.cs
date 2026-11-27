using Avalonia;
using Meridian.Manager.Services;
using Meridian.Manager.ViewModels;

namespace Meridian.Manager;

internal static class Program
{
    /// <summary>
    /// Options (mainly for testing against a copy of the game):
    ///   --game &lt;folder&gt;      use this game folder for this run (not remembered)
    ///   --settings &lt;file&gt;    use another settings.json
    ///   --page play|mods|logs|settings
    ///   --theme System|Light|Dark   override the saved theme for this run
    ///   --invoke primary | toggle:&lt;mod id&gt; | zip:&lt;file&gt; | expand:&lt;mod id&gt;
    ///                       run these as if clicked, after the first refresh (scripted checks)
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i++)
        {
            switch (args[i])
            {
                case "--game":
                    App.Options.GameDir = args[++i];
                    break;
                case "--settings":
                    ManagerSettings.FilePath = Path.GetFullPath(args[++i]);
                    break;
                case "--page":
                    if (Enum.TryParse(args[++i], ignoreCase: true, out Page page))
                        App.Options.Page = page;
                    break;
                case "--theme":
                    App.Options.Theme = args[++i];
                    break;
                case "--invoke":
                    App.Options.Invoke.Add(args[++i]);
                    break;
            }
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
