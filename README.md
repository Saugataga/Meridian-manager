# Meridian

A mod loader for **Ascension Sandbox**, with **Heaven Defier**, a trainer built on it, and **Meridian Manager**, a desktop app that installs and updates everything.

Meridian is in development. Built and tested on Ascension Sandbox **0.13.70** (Windows).

## Install

1. Download `Meridian-x.y.z.zip` from [Releases](https://github.com/Saugataga/Meridian-manager/releases) and unzip it anywhere.
2. Run `MeridianManager.exe`. Nothing else needs installing.
3. If the game isn't found automatically, choose its folder (the one with `AscensionSandbox.exe`).
4. Press **Install**, then **Play**. In the game, press **Home** to show or hide the Meridian window.

After a game update, open the Manager and press **Repair**. Your mods and settings stay as they are.

To remove everything, press **Uninstall** in the Manager: the game's original file is put back.

## What's inside

**Meridian** loads mods from `<game>/Meridian/mods`. It never ships the game's files: it adds one small hook to the player's own copy and keeps a backup. A mod that breaks, or a hook that a game update breaks, disables only itself.

**Heaven Defier** is single-player only. Its switches affect only your own character; its edits can target anyone you pick.

- Character, Origins (attributes like Charm, root, physique, traits, destinies, vows)
- Body (undying, unharmed, ageless, heal), Cultivation (speed, sure breakthroughs, enlightenment)
- Dao, Arts (perfect tempering), Professions (masterpieces, Saint), Bonds (opinions, marriages, disciples), Minigames (perfect results)

**Meridian Manager** finds the game, installs and repairs Meridian, manages mods (including installing from a `.zip`), shows logs, and launches the game, normally or in safe mode.

## Making a mod

See [`examples/Meridian.Example`](examples/Meridian.Example): a complete small mod with a Harmony patch, its own page in the Meridian window, a hotkey and saved settings. A mod is a folder in `Meridian/mods` with a `manifest.json` and a .NET 8 DLL containing one class that derives from `Meridian.Mod`.

To let players update your mod from the Manager, add `"updates": "github:you/your-repo"` to `manifest.json`. The Manager then checks that repository's latest release: when its tag (`v1.2.0`) is newer than the installed `"version"`, the mod's row offers **Update to 1.2.0**, which installs the release's first `.zip` asset (it must hold the same mod `id`).

## Building

Needs the .NET 8 SDK (or newer) and a copy of the game to compile against (its DLLs are referenced from your install, never copied).

```
# Tell the build where the game is:
#   GamePath.user.props  ->  <Project><PropertyGroup><GameDir>C:\path\to\game</GameDir></PropertyGroup></Project>
dotnet build
pwsh build/package.ps1     # release zips in artifacts/
pwsh build/release.ps1 -NotesFile notes.md [-Draft]   # package, then publish v<version> on GitHub (needs gh)
```

The Manager checks this repository's latest release on start (Settings > Updates) and can update itself and the game's Meridian in place.

## Notes

Meridian is a fan project and is not affiliated with the developers of Ascension Sandbox. Single-player use only. Back up your saves (`%APPDATA%\SandboxCultivation`) before using the trainer.

Licensed under the MIT License (see `LICENSE`).
