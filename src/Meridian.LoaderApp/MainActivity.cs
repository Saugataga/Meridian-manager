using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Meridian.ApkPatch;
using Meridian.Patcher;
using Uri = Android.Net.Uri;

namespace Meridian.LoaderApp;

/// <summary>
/// The one screen: the game (official and Meridian copy), the mods, and Patch and install.
///
/// Patching reads the official game's APK (or a file the player picked), builds the Meridian copy
/// in the app's cache with <see cref="ApkPatcher"/>, signs it with the loader's own key, and hands it
/// to Android's package installer, which asks the player to confirm. The copy is a separate app
/// (package com.ascensionsandbox.game.meridian) with its own saves.
/// </summary>
[Activity(Label = "Meridian Loader", MainLauncher = true, Exported = true,
    Theme = "@android:style/Theme.Material.NoActionBar",
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
public class MainActivity : Activity
{
    private const string InstallAction = "io.github.saugataga.meridianloader.INSTALL_STATUS";
    private const int PickApk = 1, PickMod = 2, SaveKey = 3, LoadKeyFile = 4;

    private Ui ui = null!;
    private Store store = null!;

    private InstalledApp? official, copy;
    private string? pickedPath;
    private ApkInfo? pickedInfo;
    private string? pickedName;
    private bool busy;
    private bool installing;
    private string? builtApk;
    private string? pendingSummary;

    private TextView officialText = null!, copyText = null!, sourceText = null!, statusText = null!, stepText = null!, keyText = null!;
    private TextView sourceButton = null!, patchButton = null!, openButton = null!, uninstallButton = null!;
    private LinearLayout modList = null!;
    private ProgressBar progress = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ui = new Ui(this);
        store = new Store(this);
        SetContentView(BuildViews());
        HandleIntent(Intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        Refresh();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleIntent(intent);
    }

    // --- Views -----------------------------------------------------------------------------------

    private View BuildViews()
    {
        Window!.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Ui.Ink));
        EdgeToEdge();

        var scroll = new ScrollView(this) { FillViewport = true };
        scroll.SetBackgroundColor(Ui.Ink);
        scroll.SetOnApplyWindowInsetsListener(new InsetsPadding());
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetPadding(ui.Dp(16), ui.Dp(20), ui.Dp(16), ui.Dp(24));
        scroll.AddView(root);

        root.AddView(ui.Heading("Meridian Loader", 32));
        root.AddView(ui.Text("Mods for Ascension Sandbox, made on your phone.", Ui.Dim, 15));
        root.AddView(ui.Rule());

        // The game
        LinearLayout game = ui.Panel();
        game.AddView(ui.Heading("The game", 22));
        game.AddView(ui.Rule());
        officialText = ui.Text("");
        copyText = ui.Text("");
        sourceText = ui.Text("", Ui.Dim, 14);
        copyText.SetPadding(0, ui.Dp(6), 0, 0);
        sourceText.SetPadding(0, ui.Dp(6), 0, 0);
        game.AddView(officialText);
        game.AddView(copyText);
        game.AddView(sourceText);
        sourceButton = ui.Button("Use an APK file instead", OnSourceButton);
        game.AddView(sourceButton);
        uninstallButton = ui.Button("Uninstall the old Meridian copy", UninstallCopy);
        game.AddView(uninstallButton);
        root.AddView(game);

        // Mods
        LinearLayout mods = ui.Panel();
        mods.AddView(ui.Heading("Mods", 22));
        mods.AddView(ui.Rule());
        modList = new LinearLayout(this) { Orientation = Orientation.Vertical };
        mods.AddView(modList);
        mods.AddView(ui.Button("Add a mod from a .zip file", () => Pick(PickMod, "application/zip", "application/x-zip-compressed", "application/octet-stream")));
        root.AddView(mods);

        // Patch
        LinearLayout patch = ui.Panel();
        patch.AddView(ui.Heading("Patch", 22));
        patch.AddView(ui.Rule());
        patch.AddView(ui.Text(
            "The patched game installs as a separate app, \"" + Games.CopyLabel + "\", beside the official one. " +
            "It has its own saves. The official game and its saves are not changed.\n\n" +
            "When the game updates: update the official game first, then come back here and tap Patch again.", Ui.Parchment, 15));
        patchButton = ui.Button("Patch and install", StartPatch, primary: true);
        ((LinearLayout.LayoutParams)patchButton.LayoutParameters!).TopMargin = ui.Dp(16);
        patch.AddView(patchButton);
        progress = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 1000, Visibility = ViewStates.Gone };
        progress.ProgressTintList = Android.Content.Res.ColorStateList.ValueOf(Ui.Gold);
        progress.ProgressBackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Ui.GoldDeep);
        progress.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = ui.Dp(12) };
        patch.AddView(progress);
        stepText = ui.Text("", Ui.Dim, 14);
        patch.AddView(stepText);
        statusText = ui.Text("", Ui.Parchment, 15);
        statusText.SetPadding(0, ui.Dp(8), 0, 0);
        patch.AddView(statusText);
        openButton = ui.Button("Open the game", OpenGame);
        patch.AddView(openButton);
        root.AddView(patch);

        // Key
        LinearLayout key = ui.Panel();
        key.AddView(ui.Heading("Signing key", 22));
        key.AddView(ui.Rule());
        key.AddView(ui.Text(
            "The loader signs the patched game with its own key, kept inside the loader. Android lets only the same key " +
            "update the Meridian copy. If you uninstall the loader, the key goes with it: back it up, and restore it after " +
            "you install the loader again. Without it you have to uninstall the Meridian copy, and its saves, before patching again.",
            Ui.Parchment, 15));
        keyText = ui.Text("", Ui.Dim, 13);
        keyText.SetPadding(0, ui.Dp(8), 0, 0);
        key.AddView(keyText);
        key.AddView(ui.Button("Back up the key", BackUpKey));
        key.AddView(ui.Button("Restore a key from a backup", () => Pick(LoadKeyFile, "*/*")));
        root.AddView(key);

        root.AddView(ui.Text($"Meridian {SafeMeridianVersion()}, Meridian Loader {AppVersion()}", Ui.Disabled, 12));
        return scroll;
    }

    private void EdgeToEdge()
    {
#pragma warning disable CA1422, CS0618
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            Window!.SetDecorFitsSystemWindows(false);
        else
            Window!.DecorView.SystemUiVisibility = (StatusBarVisibility)(SystemUiFlags.LayoutStable | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation);
        Window.SetStatusBarColor(Ui.Ink);
        Window.SetNavigationBarColor(Ui.Ink);
#pragma warning restore CA1422, CS0618
    }

    private sealed class InsetsPadding : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
#pragma warning disable CA1422, CS0618
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            v.SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
            return insets;
        }
#pragma warning restore CA1422, CS0618
    }

    private string SafeMeridianVersion()
    {
        try { return store.MeridianVersion; } catch (Exception) { return "?"; }
    }

    private string AppVersion()
    {
#pragma warning disable CA1422, CS0618
        try { return PackageManager!.GetPackageInfo(PackageName!, 0)!.VersionName ?? "?"; } catch (Exception) { return "?"; }
#pragma warning restore CA1422, CS0618
    }

    // --- State -----------------------------------------------------------------------------------

    private string CopyPackage => (pickedInfo?.Package ?? Games.OfficialPackage) + Games.Suffix;

    private void Refresh()
    {
        official = Games.Find(this, Games.OfficialPackage);
        copy = Games.Find(this, CopyPackage);
        byte[]? cert = null;
        try
        {
            using SigningKey? k = store.LoadKey();
            cert = k?.Certificate;
            keyText.Text = k == null ? "No key yet: it is made the first time you patch." : "Key fingerprint (SHA-256): " + k.CertificateSha256[..16] + "...";
        }
        catch (Exception e)
        {
            keyText.Text = "The saved key cannot be read: " + e.Message;
        }

        if (official == null)
            Set(officialText, "Official game: not installed on this phone.", Ui.Dim);
        else if (official.Split)
            Set(officialText, $"Official game: {official.VersionName}, installed as split APKs. The loader cannot patch a split install: pick the game's APK file instead.", Ui.Blood);
        else
            Set(officialText, $"Official game: {official.VersionName}", Ui.Parchment);

        bool foreignCopy = copy != null && (cert == null || !Games.SignedBy(copy, cert));
        string? sourceVersion = pickedInfo?.VersionName ?? (official is { Split: false } ? official.VersionName : null);
        if (copy == null)
            Set(copyText, "Meridian copy: not installed.", Ui.Dim);
        else if (foreignCopy)
            Set(copyText, $"Meridian copy: {copy.VersionName}, but signed with another key (for example a ready-made APK, or a loader installed before). " +
                "This loader cannot update it. Uninstall it first; its saves are deleted with it.", Ui.Blood);
        else if (sourceVersion != null && sourceVersion != copy.VersionName)
            Set(copyText, $"Meridian copy: {copy.VersionName}. The game is now {sourceVersion}: tap Patch again.", Ui.Gold);
        else
            Set(copyText, $"Meridian copy: {copy.VersionName}" + (store.LastInstall is { } last ? $" ({last})" : ""), Ui.Jade);
        uninstallButton.Visibility = foreignCopy ? ViewStates.Visible : ViewStates.Gone;

        if (pickedInfo != null)
        {
            sourceText.Text = $"Patching from the file {pickedName}: {pickedInfo.Package} {pickedInfo.VersionName}.";
            sourceText.Visibility = ViewStates.Visible;
            sourceButton.Text = "Use the installed game instead";
        }
        else
        {
            sourceText.Visibility = ViewStates.Gone;
            sourceButton.Text = "Use an APK file instead";
        }

        RefreshMods();
        bool haveSource = pickedInfo != null || official is { Split: false };
        patchButton.Text = copy != null && !foreignCopy ? "Patch again" : "Patch and install";
        patchButton.Enabled = !busy && haveSource && !foreignCopy;
        sourceButton.Enabled = !busy;
        openButton.Visibility = copy != null && !busy ? ViewStates.Visible : ViewStates.Gone;
        if (!busy && !haveSource && string.IsNullOrEmpty(statusText.Text))
            Set(statusText, "Install Ascension Sandbox first, or pick its APK file.", Ui.Dim);
    }

    private static void Set(TextView t, string text, Android.Graphics.Color color)
    {
        t.Text = text;
        t.SetTextColor(color);
    }

    private void RefreshMods()
    {
        modList.RemoveAllViews();
        var problems = new List<string>();
        List<ModEntry> mods;
        try
        {
            mods = store.Mods(problems);
        }
        catch (Exception e)
        {
            modList.AddView(ui.Text("The mods cannot be read: " + e.Message, Ui.Blood, 14));
            return;
        }
        if (mods.Count == 0)
            modList.AddView(ui.Text("No mods. Meridian alone will be installed.", Ui.Dim, 15));
        string meridian = SafeMeridianVersion();
        foreach (ModEntry mod in mods)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetPadding(0, ui.Dp(6), 0, ui.Dp(10));
            var text = new LinearLayout(this) { Orientation = Orientation.Vertical };
            text.AddView(ui.Text($"{mod.Package.Name} {mod.Package.Version}", Ui.Parchment, 17));
            string about = mod.BuiltIn ? "Comes with the loader." : "Added by you.";
            if (!string.IsNullOrWhiteSpace(mod.Package.Description))
                about = mod.Package.Description + " " + about;
            text.AddView(ui.Text(about, Ui.Dim, 14));
            if (NewerThan(mod.Package.MinMeridian, meridian))
                text.AddView(ui.Text($"Needs Meridian {mod.Package.MinMeridian}; this loader has {meridian}.", Ui.Blood, 14));
            if (!mod.BuiltIn)
            {
                TextView remove = ui.Text("Remove", Ui.GoldDark, 14);
                remove.SetPadding(0, ui.Dp(6), 0, 0);
                remove.Clickable = true;
                string id = mod.Id;
                string name = mod.Package.Name;
                remove.Click += (_, _) => Confirm($"Remove {name}?",
                    "It is taken out of the next patch. The copy of it inside the installed game stays until you patch again.", "Remove", () =>
                    {
                        store.RemoveMod(id);
                        Refresh();
                    });
                text.AddView(remove);
            }
            row.AddView(text, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            string modId = mod.Id;
            TextView toggle = ui.Toggle(store.IsOn(modId), on => store.SetOn(modId, on));
            toggle.Enabled = !busy;
            row.AddView(toggle, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = ui.Dp(12) });
            modList.AddView(row);
        }
        foreach (string p in problems)
            modList.AddView(ui.Text("Skipped " + p, Ui.Blood, 14));
    }

    private static bool NewerThan(string? need, string have)
    {
        static Version? V(string? s) => Version.TryParse((s ?? "").Split('-', '+')[0].Trim().TrimStart('v', 'V'), out Version? v) ? v : null;
        Version? n = V(need), h = V(have);
        return n != null && h != null && n > h;
    }

    // --- Picking files ---------------------------------------------------------------------------

    private void OnSourceButton()
    {
        if (pickedInfo != null)
        {
            pickedInfo = null;
            pickedName = null;
            if (pickedPath != null)
                TryDelete(pickedPath);
            pickedPath = null;
            statusText.Text = "";
            Refresh();
            return;
        }
        Pick(PickApk, "application/vnd.android.package-archive", "application/octet-stream", "application/zip");
    }

    private void Pick(int request, params string[] types)
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        if (types.Length > 0 && types[0] != "*/*")
            intent.PutExtra(Intent.ExtraMimeTypes, types);
        try
        {
            StartActivityForResult(intent, request);
        }
        catch (ActivityNotFoundException)
        {
            Set(statusText, "This phone has no file picker.", Ui.Blood);
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        Uri? uri = data?.Data;
        if (resultCode != Result.Ok || uri == null)
            return;
        switch (requestCode)
        {
            case PickApk:
                LoadPickedApk(uri);
                break;
            case PickMod:
                try
                {
                    using Stream s = ContentResolver!.OpenInputStream(uri)!;
                    ModPackage p = store.AddMod(s);
                    Set(statusText, $"Added {p.Name} {p.Version}. It goes into the game the next time you patch.", Ui.Jade);
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    Set(statusText, "That mod cannot be added. " + e.Message, Ui.Blood);
                }
                Refresh();
                break;
            case SaveKey:
                try
                {
                    using Stream s = ContentResolver!.OpenOutputStream(uri, "wt")!;
                    using var w = new StreamWriter(s);
                    w.Write(store.KeyText());
                    Set(statusText, "Key backed up. Keep that file private: anyone with it can sign apps as this loader.", Ui.Jade);
                }
                catch (Exception e)
                {
                    Set(statusText, "The key could not be saved. " + e.Message, Ui.Blood);
                }
                break;
            case LoadKeyFile:
                RestoreKey(uri);
                break;
        }
    }

    private void LoadPickedApk(Uri uri)
    {
        string name = DisplayName(uri) ?? "chosen file";
        RunBusy("Reading " + name, () =>
        {
            string path = Path.Combine(CacheDir!.AbsolutePath, "picked.apk");
            using (Stream input = ContentResolver!.OpenInputStream(uri)!)
            using (FileStream output = File.Create(path))
                input.CopyTo(output);
            ApkInfo info;
            try
            {
                info = ApkInfo.Read(path);
            }
            catch (Exception)
            {
                TryDelete(path);
                throw;
            }
            RunOnUiThread(() =>
            {
                if (info.HasMeridian)
                {
                    TryDelete(path);
                    Set(statusText, "That file already has Meridian in it. Pick the official game's APK.", Ui.Blood);
                    return;
                }
                pickedPath = path;
                pickedInfo = info;
                pickedName = name;
                Set(statusText, $"Using {name}: {info.Package} {info.VersionName}.", Ui.Parchment);
            });
        });
    }

    private string? DisplayName(Uri uri)
    {
        try
        {
            using Android.Database.ICursor? c = ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (c != null && c.MoveToFirst())
                return c.GetString(0);
        }
        catch (Exception)
        {
        }
        return null;
    }

    // --- Key -------------------------------------------------------------------------------------

    private void BackUpKey()
    {
        if (!store.HasKey)
        {
            Set(statusText, "There is no key yet. It is made the first time you patch.", Ui.Dim);
            return;
        }
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/x-pem-file");
        intent.PutExtra(Intent.ExtraTitle, "meridian-loader-key.pem");
        try
        {
            StartActivityForResult(intent, SaveKey);
        }
        catch (ActivityNotFoundException)
        {
            Set(statusText, "This phone has no file picker.", Ui.Blood);
        }
    }

    private void RestoreKey(Uri uri)
    {
        string pem;
        try
        {
            using var r = new StreamReader(ContentResolver!.OpenInputStream(uri)!);
            pem = r.ReadToEnd();
            using (SigningKey.FromPem(pem)) { }
        }
        catch (Exception)
        {
            Set(statusText, "That file is not a Meridian Loader key.", Ui.Blood);
            return;
        }
        void Save()
        {
            store.SaveKeyText(pem);
            Set(statusText, "Key restored.", Ui.Jade);
            Refresh();
        }
        if (store.HasKey)
            Confirm("Replace the key?", "The loader's current key is replaced. A Meridian copy signed with the current key can then no longer be updated.", "Replace", Save);
        else
            Save();
    }

    // --- Patch and install -----------------------------------------------------------------------

    private void StartPatch()
    {
        if (busy)
            return;
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && !PackageManager!.CanRequestPackageInstalls())
        {
            Confirm("Allow installs from this app",
                "Android asks once before an app may install other apps. On the next screen, turn on \"Allow from this source\" " +
                "for Meridian Loader, then come back and tap Patch again.",
                "Open settings", () =>
                {
                    try
                    {
                        if (OperatingSystem.IsAndroidVersionAtLeast(26))
                            StartActivity(new Intent(Settings.ActionManageUnknownAppSources, Uri.Parse("package:" + PackageName)));
                    }
                    catch (ActivityNotFoundException)
                    {
                        StartActivity(new Intent(Settings.ActionSecuritySettings));
                    }
                });
            return;
        }
        string? source = pickedPath ?? (official is { Split: false } ? official.SourceDir : null);
        if (source == null)
            return;

        List<ModPackage> mods;
        try
        {
            mods = store.Mods([]).Where(m => store.IsOn(m.Id)).Select(m => m.Package).ToList();
        }
        catch (Exception e)
        {
            Set(statusText, "The mods cannot be read: " + e.Message, Ui.Blood);
            return;
        }

        RunBusy("Starting", () =>
        {
            string output = Path.Combine(CacheDir!.AbsolutePath, "meridian-game.apk");
            TryDelete(output);
            long need = new FileInfo(source).Length + (64L << 20);
            long free = new StatFs(CacheDir.AbsolutePath).AvailableBytes;
            if (free < need)
                throw new PatcherException($"Not enough free space: the patched game needs about {need >> 20} MB, the phone has {free >> 20} MB free.");

            if (!store.HasKey)
                Step("Making the loader's signing key (first time only)", 0);
            using SigningKey key = store.LoadOrCreateKey();

            ApkPatchResult result = ApkPatcher.Patch(new ApkPatchOptions
            {
                InputApk = source,
                OutputApk = output,
                MeridianDll = store.Asset("payload/Meridian.dll"),
                HarmonyDll = store.Asset("payload/0Harmony.dll"),
                Mods = mods,
                Key = key,
                PackageSuffix = Games.Suffix,
                Label = Games.CopyLabel,
                Progress = p => Step(p.Step, p.Fraction * 0.85),
            });
            builtApk = output;
            string summary = $"Meridian {store.MeridianVersion}" + (mods.Count > 0 ? ", " + string.Join(", ", mods.Select(m => m.Name)) : ", no mods");
            Install(output, result.Package, summary);
        }, keepBusy: true);
    }

    /// <summary>Hands the APK to Android's installer; the result arrives in <see cref="HandleIntent"/>.</summary>
    private void Install(string apk, string package, string summary)
    {
        PackageInstaller installer = PackageManager!.PackageInstaller;
        var p = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        p.SetAppPackageName(package);
        long length = new FileInfo(apk).Length;
        p.SetSize(length);
        int id = installer.CreateSession(p);
        using PackageInstaller.Session session = installer.OpenSession(id);
        try
        {
            using (Stream output = session.OpenWrite("base.apk", 0, length))
            using (FileStream input = File.OpenRead(apk))
            {
                byte[] buffer = new byte[1 << 20];
                long done = 0;
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    done += n;
                    Step("Handing the game to Android", 0.85 + 0.15 * done / length);
                }
                session.Fsync(output);
            }
            pendingSummary = summary;
            var intent = new Intent(this, typeof(MainActivity)).SetAction(InstallAction);
            PendingIntentFlags flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            PendingIntent pending = PendingIntent.GetActivity(this, id, intent, flags)!;
            installing = true;
            session.Commit(pending.IntentSender);
            Step("Waiting for Android to install it", 1);
        }
        catch
        {
            session.Abandon();
            throw;
        }
    }

    private void HandleIntent(Intent? intent)
    {
        if (intent?.Action != InstallAction)
            return;
        int status = intent.GetIntExtra(PackageInstaller.ExtraStatus, -999);
        string message = intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? "";
        if (status == -1) // STATUS_PENDING_USER_ACTION: Android's own confirmation screen
        {
#pragma warning disable CA1422, CS0618
            if (intent.GetParcelableExtra(Intent.ExtraIntent) is Intent confirm)
#pragma warning restore CA1422, CS0618
            {
                Step("Confirm the install on Android's screen", 1);
                StartActivity(confirm);
                return;
            }
        }
        installing = false;
        EndBusy();
        if (builtApk != null)
            TryDelete(builtApk);
        switch (status)
        {
            case 0: // STATUS_SUCCESS
                store.LastInstall = pendingSummary;
                Set(statusText, "Installed. Open the game below; Meridian's button is on its screen.", Ui.Jade);
                break;
            case 3: // STATUS_FAILURE_ABORTED
                Set(statusText, "The install was cancelled. Tap Patch again to try once more.", Ui.Dim);
                break;
            case 6: // STATUS_FAILURE_STORAGE
                Set(statusText, "Android had no room to install it. Free some space and try again.", Ui.Blood);
                break;
            default:
                if (message.Contains("UPDATE_INCOMPATIBLE", StringComparison.Ordinal) || message.Contains("signatures", StringComparison.OrdinalIgnoreCase))
                    Set(statusText, "Android refused: the Meridian copy on this phone was signed with another key. Uninstall it first (its saves go with it), or restore this loader's key from a backup.", Ui.Blood);
                else if (message.Contains("VERSION_DOWNGRADE", StringComparison.Ordinal))
                    Set(statusText, "Android refused: the Meridian copy on this phone is a newer game version than this one. Update the official game first, or uninstall the copy.", Ui.Blood);
                else
                    Set(statusText, "Android did not install it. " + message, Ui.Blood);
                break;
        }
        Refresh();
    }

    private void OpenGame()
    {
        Intent? launch = PackageManager!.GetLaunchIntentForPackage(CopyPackage);
        if (launch == null)
        {
            Set(statusText, "The Meridian copy is not installed.", Ui.Dim);
            return;
        }
        StartActivity(launch);
    }

    private void UninstallCopy()
    {
#pragma warning disable CA1422, CS0618
        StartActivity(new Intent(Intent.ActionDelete, Uri.Parse("package:" + CopyPackage)));
#pragma warning restore CA1422, CS0618
    }

    // --- Background work -------------------------------------------------------------------------

    /// <summary>Runs <paramref name="work"/> off the UI thread with the progress bar showing.</summary>
    private void RunBusy(string first, Action work, bool keepBusy = false)
    {
        busy = true;
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        progress.Visibility = ViewStates.Visible;
        progress.Progress = 0;
        statusText.Text = "";
        stepText.Text = first;
        Refresh();
        Task.Run(() =>
        {
            try
            {
                work();
                if (!keepBusy)
                    RunOnUiThread(() =>
                    {
                        EndBusy();
                        Refresh();
                    });
            }
            catch (Exception e)
            {
                string text = e switch
                {
                    PatcherException or InvalidDataException => e.Message,
                    IOException => "A file could not be read or written: " + e.Message,
                    _ => $"Something went wrong ({e.GetType().Name}): {e.Message}",
                };
                try { File.WriteAllText(Path.Combine(FilesDir!.AbsolutePath, "last-error.txt"), e.ToString()); } catch (Exception) { }
                RunOnUiThread(() =>
                {
                    installing = false;
                    EndBusy();
                    if (builtApk != null)
                        TryDelete(builtApk);
                    Set(statusText, text, Ui.Blood);
                    Refresh();
                });
            }
        });
    }

    private void EndBusy()
    {
        if (installing)
            return;
        busy = false;
        Window!.ClearFlags(WindowManagerFlags.KeepScreenOn);
        progress.Visibility = ViewStates.Gone;
        stepText.Text = "";
    }

    private long lastStepUpdate;

    private void Step(string text, double fraction)
    {
        long now = System.Environment.TickCount64;
        if (now - Interlocked.Read(ref lastStepUpdate) < 100 && fraction < 1)
            return;
        Interlocked.Exchange(ref lastStepUpdate, now);
        RunOnUiThread(() =>
        {
            stepText.Text = $"{text}  {fraction:P0}";
            progress.Progress = (int)(fraction * 1000);
        });
    }

    private void Confirm(string title, string message, string ok, Action action)
    {
        new AlertDialog.Builder(this, Android.Resource.Style.ThemeDeviceDefaultDialogAlert)
            .SetTitle(title)!
            .SetMessage(message)!
            .SetPositiveButton(ok, (_, _) => action())!
            .SetNegativeButton("Cancel", (_, _) => { })!
            .Show();
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception) { }
    }
}
