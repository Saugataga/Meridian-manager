using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Platform.Storage;
using Meridian.Manager.ViewModels;

namespace Meridian.Manager.Views;

public partial class MainWindow : Window, IUiHost
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ActualThemeVariantChanged += (_, _) => MatchTitleBar();
        Opened += async (_, _) =>
        {
            MatchTitleBar();
            await Vm.RefreshAsync();
            Vm.Updates.CheckOnStart();
            Vm.GameUpdates.CheckOnStart();
            if (Vm.Page == Page.Browse)
                Vm.Browse.EnsureLoaded();
            foreach (string action in App.Options.Invoke)
                await InvokeAsync(action);
        };
    }

    private MainViewModel Vm => (MainViewModel)DataContext!;

    // ------------------------------------------------------------------ drag and drop a mod zip

    private static string? DraggedFile(DragEventArgs e) =>
        e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null);

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        string? file = DraggedFile(e);
        if (file == null)
            return;
        bool zip = file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        Vm.ModsPage.BeginDrag(zip ? Path.GetFileName(file) : null);
        e.DragEffects = zip ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        string? file = DraggedFile(e);
        e.DragEffects = file != null && file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => Vm.ModsPage.IsDragging = false;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        Vm.ModsPage.IsDragging = false;
        string? file = DraggedFile(e);
        if (file == null)
            return;
        Vm.Page = Page.Mods;
        await Vm.ModsPage.InstallFromAsync(file);
    }

    /// <summary>Scripted clicks (--invoke), going through the same commands as the UI.</summary>
    private async Task InvokeAsync(string action)
    {
        string arg = action.Contains(':') ? action[(action.IndexOf(':') + 1)..] : "";
        switch (action.Split(':')[0])
        {
            case "primary":
                Vm.Home.Primary.Execute(null);
                break;
            case "toggle":
                if (Vm.ModsPage.Rows.FirstOrDefault(r => r.Info.Id == arg) is { } row)
                    row.IsEnabled = !row.IsEnabled;
                break;
            case "expand":
                if (Vm.ModsPage.Rows.FirstOrDefault(r => r.Info.Id == arg) is { } open)
                    open.ToggleExpanded.Execute(null);
                break;
            case "zip":
                await Vm.ModsPage.InstallFromAsync(arg);
                break;
            case "update":
                await Vm.Updates.CheckTask;
                await Vm.Updates.RunUpdateAsync();
                break;
            case "whatsnew":
                await Vm.Updates.CheckTask;
                Vm.Updates.WhatsNew.Execute(null);
                break;
            case "gameupdate":
                // Opens the same question as the button; answer it with confirm:<choice>.
                await Vm.GameUpdates.CheckTask;
                _ = Vm.GameUpdates.RunUpdateAsync();
                break;
            case "confirm":
                if (Vm.Confirm?.Choices.FirstOrDefault(c => c.Text.Equals(arg, StringComparison.OrdinalIgnoreCase)) is { } answer)
                    Vm.Confirm.Choose.Execute(answer);
                break;
            case "modupdate":
                await Vm.Updates.CheckTask;
                if (Vm.ModsPage.Rows.FirstOrDefault(r => r.Info.Id == arg) is { } updatable)
                    updatable.UpdateMod.Execute(null);
                break;
            case "catalog":
                Vm.Page = Page.Browse;
                await Vm.Browse.LoadTask;
                if (Vm.Browse.Rows.FirstOrDefault(r => r.Entry.Id == arg) is { } listing && listing.Act.CanExecute(null))
                    await Vm.Browse.InstallAsync(listing);
                break;
        }
        await Task.Delay(1500); // let the command finish its refresh
    }

    // ------------------------------------------------------------------ title bar

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Windows draws the title bar; ask it for the dark one when the app is dark (Windows 10 1809+).</summary>
    private void MatchTitleBar()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero)
            return;
        int dark = ActualThemeVariant == ThemeVariant.Dark ? 1 : 0;
        // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE; 19 on Windows 10 builds before 20H1.
        if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
    }

    // ------------------------------------------------------------------ IUiHost

    public async Task<string?> PickFolderAsync(string title)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickZipAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a mod .zip",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Mod archive") { Patterns = ["*.zip"] }],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task CopyAsync(string text)
    {
        if (Clipboard != null)
            await Clipboard.SetTextAsync(text);
    }

    public void Minimize() => WindowState = WindowState.Minimized;
}
