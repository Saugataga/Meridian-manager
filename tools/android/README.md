# Meridian on Android

Two ways to get Meridian into the Android game. Both run the same code
(`src/Meridian.ApkPatch`), and neither ships any game files.

- **Meridian Loader** (`src/Meridian.LoaderApp`): an app for players. It patches the game
  already installed on the phone.
- **make-apk.ps1**: builds the patched game APK on a PC, for testing.

## For players: using Meridian Loader

1. Install Ascension Sandbox as usual, then install `MeridianLoader.apk`.
2. Open Meridian Loader. It shows the game version on your phone, and whether a Meridian copy is
   installed.
3. Under **Mods**, switch mods on or off. Heaven Defier comes with the loader. **Add a mod from a
   .zip file** adds another one. The zip must contain the mod's `manifest.json`, either at the top
   or inside one folder.
4. Tap **Patch and install**. The first time, Android asks you to allow installs from Meridian
   Loader: turn on "Allow from this source" and come back. The loader builds the patched game
   (this needs about 200 MB free, and can take a minute on slower phones) and Android asks you to confirm the
   install.
5. Tap **Open the game**. The patched game is a separate app called "Ascension Sandbox (Meridian)".
   It has its own saves. The official game and its saves are not changed.

When the game updates, update the official game first, then open the loader and tap **Patch
again**. Turning a mod on or off also takes effect on the next patch.

**The signing key.** The loader signs the patched game with a key it makes the first time you
patch, and keeps inside itself. Android only accepts an update to the Meridian copy if it is signed
with the same key. If you uninstall the loader, the key is lost, so use **Back up the key** and
keep the file somewhere safe. After you reinstall the loader, use **Restore a key from a backup**.
Without the key you have to uninstall the Meridian copy, and lose its saves, before you can patch
again. The same applies to a Meridian copy installed from a ready-made APK: the loader cannot
update it, and offers to uninstall it.

**Limits.** If the game was installed as split APKs (some stores do this), the loader cannot patch
the installed copy. Use **Use an APK file instead** and pick the game's full APK. The game ships
for arm64 phones only.

## For developers

### Layout

| Path | What it is |
| --- | --- |
| `src/Meridian.ApkPatch` | The full pipeline as a plain .NET library (net8.0, Mono.Cecil only), used by the CLI and the app. It patches `SandboxCultivation.dll` (`GamePatcher`, including the Android-only `EngineReady` call), adds the payload to `assets/.godot/mono/publish/<arch>/`, updates Godot's sparse pack index (`SparsePck`) and the `.dotnet-publish-manifest`, and renames the package and label in the binary manifest (`Axml`). It then writes the zip in one streamed pass, aligned as `zipalign -p 4` does, and signs it with APK Signature Scheme v2 and v3 (`ApkSigner`). No v1 is needed, because the game's minSdk is 24. `HarmonyFix` makes Harmony 3 work on Android's Mono. |
| `src/Meridian.Patcher` | CLI. `make-apk <game.apk> <out.apk> --key <pfx\|pem> [--key-pass-file f] --meridian <dll> --harmony <dll> [--mod <folder>]...` and `apk-info <apk>`. A `.pem` key that does not exist yet is created. |
| `src/Meridian.LoaderApp` | The Android app (net10.0-android, minSdk 24, no AndroidX). Its `MeridianPayload` target builds Meridian and Heaven Defier with Harmony 3.0.0-rc.10, runs `fix-harmony`, and bundles the results as `assets/payload/`. |
| `tools/android/make-apk.ps1` | PC build of the patched game, checked with Google's apksigner, zipalign and aapt2, plus `make_apk.py verify`. |
| `tools/android/build-loader.ps1` | Builds and signs the loader APK. |
| `tools/android/make_apk.py`, `axml.py`, `sparsepck.py` | The earlier Python pipeline. `make_apk.py verify` is still used as an independent check. |

Inside the app, the loader keeps everything in app-private storage: `files/signing-key.pem` (an
RSA 3072 key and its self-signed certificate), `files/mods/<id>/` for added mods, and preferences
for the on/off switches. The patched APK is built in the app's cache and deleted after the install.
In the patched game, `Meridian.Loader.BundledMods` copies the bundled mods into Meridian's mods
folder at start, and removes mods that an earlier patch bundled but this one does not (listed in
`mods/.bundled`).

### Testing the phone layout on a PC

Two environment variables, both off unless set, make the desktop game use the phone layout:
`MERIDIAN_FORCE_MOBILE=1` (the Meridian button, the window drawn inside the game, the phone page
layout) and `MERIDIAN_FORCE_MOBILE_SCALE=2` (the game drawn at a phone's UI scale for that run, so
the canvas is as narrow as a phone's; the game's own UI scale setting is not changed). A portrait
window shows a phone held upright:

```powershell
$env:MERIDIAN_FORCE_MOBILE = '1'; $env:MERIDIAN_FORCE_MOBILE_SCALE = '2'
& <game>\AscensionSandbox.exe --resolution 540x1000
```

### Toolchain (user-local, no admin)

Everything lives under `E:\aiconverse\meridian-android\tools`:

```powershell
# .NET SDK 10 (official script from https://dot.net/v1/dotnet-install.ps1)
powershell -File dotnet-install.ps1 -Channel 10.0 -InstallDir E:\aiconverse\meridian-android\tools\dotnet -NoPath
# JDK 21 (Temurin zip from https://adoptium.net), unpacked into tools\jdk
# Then, with tools\env.ps1 dot-sourced (it sets DOTNET_ROOT, PATH, NUGET_PACKAGES, JAVA_HOME):
dotnet workload install android
dotnet build src/Meridian.LoaderApp -t:InstallAndroidDependencies -f net10.0-android `
  -p:AndroidSdkDirectory=E:\aiconverse\meridian-android\tools\android-sdk `
  -p:JavaSdkDirectory=<jdk-21 folder> -p:AcceptAndroidSDKLicenses=True -p:SkipMeridianPayload=true
```

Google's build-tools in `tools\build-tools` (zipalign, apksigner, aapt2) are only used to check
the results.

### Build

```powershell
# The loader app -> E:\aiconverse\meridian-android\MeridianLoader.apk
powershell -ExecutionPolicy Bypass -File tools/android/build-loader.ps1

# A patched game APK on the PC (same code as the app), checked with Google's tools
powershell -ExecutionPolicy Bypass -File tools/android/make-apk.ps1 -Apk E:\aiconverse\AscensionSandbox-0.14.6-android.apk
```
