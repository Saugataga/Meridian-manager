using Godot;
using Meridian.Config;

namespace Meridian.UI;

public enum ToastKind { Info, Success, Warning, Error }

/// <summary>A page in the Meridian window, registered with <see cref="Ui.AddPage"/>.</summary>
public sealed class PageSpec
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Group { get; init; }
    public string? Subtitle { get; init; }
    public required Action<PageBuilder> Build { get; init; }
}

/// <summary>
/// The Meridian window: one native window shared by all mods. Each mod adds pages to it, grouped
/// in the sidebar under the mod's name.
/// </summary>
public static class Ui
{
    public const string MeridianGroup = "Meridian";

    private static readonly List<PageSpec> pages = new();
    internal static readonly Dictionary<string, Func<Control>> GroupBars = new();
    private static Panel? panel;

    public static IReadOnlyList<PageSpec> Pages => pages;

    /// <summary>Hotkey that shows/hides the window (Home by default: the game uses F1-F12 and most letters).</summary>
    public static Hotkey? ToggleHotkey { get; private set; }

    public static bool IsOpen => panel?.IsOpen ?? false;

    /// <summary>
    /// Adds a page. Call from OnLoad. <paramref name="build"/> runs the first time the page is shown.
    /// Ids should start with your mod id, e.g. "author.mymod.settings".
    /// </summary>
    public static void AddPage(string id, string title, string group, Action<PageBuilder> build, string? subtitle = null)
    {
        if (pages.Any(p => p.Id == id))
            throw new ArgumentException($"A page with id {id} already exists.");
        pages.Add(new PageSpec { Id = id, Title = title, Group = group, Subtitle = subtitle, Build = build });
    }

    /// <summary>
    /// Adds a bar under a group's page tabs, shown on all of that group's pages (e.g. a picker for
    /// whose character the pages edit). Call from OnLoad; <paramref name="build"/> runs once, when
    /// the window is built. The bar keeps itself up to date (e.g. via <see cref="Events.Frame"/>).
    /// </summary>
    public static void SetGroupBar(string group, Func<Control> build) => GroupBars[group] = build;

    /// <summary>
    /// Opens a dialog window (a picker, a chooser) centred over the Meridian window. On a phone it is
    /// shrunk to fit the screen, which is far smaller than a desktop window; elsewhere it opens at
    /// its own size. Use instead of <c>Window.PopupCentered()</c>.
    /// </summary>
    public static void PopupFitted(Window window)
    {
        if (!MeridianInfo.IsMobile)
        {
            window.PopupCentered();
            return;
        }
        const int margin = 6;
        Viewport host = (window.IsInsideTree() ? window.GetParent()?.GetViewport() : null) ?? window.GetTree()?.Root ?? (Viewport)window; // the window it opens in
        Vector2 area = host.GetVisibleRect().Size;
        window.MinSize = Vector2I.Zero;
        var size = new Vector2I(
            (int)Math.Max(200, Math.Min(window.Size.X, area.X - 2 * margin)),
            (int)Math.Max(160, Math.Min(window.Size.Y, area.Y - 2 * margin)));
        window.PopupCentered(size);
    }

    /// <summary>Shows a short message in the window's status bar.</summary>
    public static void Toast(string message, ToastKind kind = ToastKind.Info)
    {
        Log.Info($"[toast] {message}");
        panel?.Toast(message, kind);
        // Mobile: the window is usually closed, so show it over the game as well.
        if (MeridianInfo.IsMobile && !IsOpen)
            Callable.From(() => MobileUi.ShowMessage(message, kind)).CallDeferred();
    }

    public static void Open() => panel?.Open();
    public static void Close() => panel?.Close();
    public static void Toggle() => panel?.Toggle();

    /// <summary>Called by the loader before mods load: registers Meridian's own hotkey.</summary>
    internal static void Init()
    {
        ToggleHotkey = Hotkeys.Register("meridian.toggle", "Show / hide the Meridian window", new KeyCombo(Key.Home), Toggle, MeridianGroup);
    }

    /// <summary>Called once the game is ready: builds the window.</summary>
    internal static void Start()
    {
        BuiltinPages.Register();
        Callable.From(() =>
        {
            if (MeridianInfo.IsMobile)
            {
                // No Home key on a phone: an always-on-top button opens the window.
                try
                {
                    // Phones draw every window inside the game's own screen. A desktop testing the
                    // phone layout (MERIDIAN_FORCE_MOBILE) is made to do the same.
                    Window gameWindow = Game.Root!.GetTree().Root;
                    if (!gameWindow.GuiEmbedSubwindows)
                    {
                        Log.Info("Testing the phone layout on a desktop: windows drawn inside the game");
                        gameWindow.GuiEmbedSubwindows = true;
                    }
                    // A phone also draws the game larger (its UI scale is 1.3 to 2 by default), so its
                    // canvas is much narrower than a desktop's. MERIDIAN_FORCE_MOBILE_SCALE=2 does the
                    // same on a desktop for this run only; the game's own setting is left alone.
                    if (!OperatingSystem.IsAndroid()
                        && double.TryParse(System.Environment.GetEnvironmentVariable("MERIDIAN_FORCE_MOBILE_SCALE"),
                            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double scale)
                        && scale is >= 0.5 and <= 4)
                    {
                        Log.Info($"Testing the phone layout on a desktop: UI scale {scale}");
                        gameWindow.ContentScaleFactor = (float)scale;
                    }
                    MobileUi.Start(Game.Root!.GetTree().Root, Toggle);
                }
                catch (Exception e)
                {
                    Log.Error("Could not create the Meridian button", e);
                }
            }
            try
            {
                panel = new Panel(pages);
                Game.Root!.GetTree().Root.AddChild(panel.Window);
                // On mobile the window covers the screen: it waits for the Meridian button.
                if (MeridianSettings.Current.OpenPanelOnStart && !MeridianInfo.IsMobile)
                    panel.Open();
                Log.Info($"Meridian window ready ({pages.Count} pages)");
            }
            catch (Exception e)
            {
                Log.Error("Could not create the Meridian window", e);
            }
        }).CallDeferred();
    }

    /// <summary>Mobile: shows what Meridian found at start over the game (and in the window's status bar).</summary>
    internal static void ShowStartupReport(Loader.StartupReport.Report report)
    {
        Callable.From(() =>
        {
            try
            {
                MobileUi.ShowReport(report.Text, report.Ok);
                panel?.Toast(report.Ok ? "Meridian loaded; Harmony works." : "Meridian loaded with problems: see the start-up report.",
                    report.Ok ? ToastKind.Success : ToastKind.Error);
            }
            catch (Exception e)
            {
                Log.Error("Could not show the start-up report", e);
            }
        }).CallDeferred();
    }

    internal static void Frame() => panel?.Frame();

    internal static void CaptureKey(Action<KeyCombo?> done) => panel?.CaptureKey(done);
}
