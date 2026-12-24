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
    ///   --page play|mods|browse|logs|settings
    ///   --theme System|Light|Dark   override the saved theme for this run
    ///   --invoke primary | toggle:&lt;mod id&gt; | zip:&lt;file&gt; | expand:&lt;mod id&gt; | update | whatsnew | modupdate:&lt;mod id&gt;
    ///            | catalog:&lt;mod id&gt; (install or update that listing from the Browse page)
    ///            | gameupdate | confirm:&lt;choice text&gt;
    ///                       run these as if clicked, after the first refresh (scripted checks)
    ///   --update-feed &lt;file|folder|url&gt;   check this instead of GitHub (also MERIDIAN_UPDATE_FEED; see UpdateService)
    ///   --catalog &lt;file|url&gt;   read this mod catalog instead of the published one (also MERIDIAN_CATALOG; see CatalogService)
    ///   --game-feed &lt;ascension-sandbox-windows-x.y.z.zip&gt;   offer this zip as the newest game instead of asking itch.io
    ///                       (also MERIDIAN_GAME_FEED; see GameUpdateService)
    ///   --save-backups &lt;folder&gt;   back saves up here before a game update (also MERIDIAN_SAVE_BACKUPS; see GameUpdater)
    ///   --after-update &lt;pid&gt;   set by an update when it restarts the Manager: finish it once that process exits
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
                case "--update-feed":
                    UpdateService.Feed = args[++i];
                    break;
                case "--catalog":
                    string catalog = args[++i];
                    CatalogService.Source = catalog.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? catalog : Path.GetFullPath(catalog);
                    break;
                case "--game-feed":
                    GameUpdateService.Feed = args[++i];
                    break;
                case "--save-backups":
                    GameUpdater.BackupRoot = Path.GetFullPath(args[++i]);
                    break;
                case "--after-update":
                    if (int.TryParse(args[++i], out int pid))
                        App.Options.AfterUpdatePid = pid;
                    break;
            }
        }

        // Restarting after an update keeps the options that say where things are, but not one-off actions.
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--invoke" or "--after-update" && i + 1 < args.Length)
                i++;
            else
                App.Options.RelaunchArgs.Add(args[i]);
        }

        _ = SelfUpdater.FinishAsync(App.Options.AfterUpdatePid);

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
