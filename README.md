# Meridian

A mod loader for **Ascension Sandbox**, with **Heaven Defier**, a trainer built on it, and **Meridian Manager**, a desktop app that installs and updates everything.

Current version **0.3.8**. Made for Ascension Sandbox **0.14.18**. For 0.14.14, use Meridian 0.3.6; for 0.14.11, Meridian 0.3.5; for 0.14.8 or 0.14.9, Meridian 0.3.3; for 0.13.71 to 0.13.93, Meridian 0.3.1. Windows, and Android through Meridian Loader.

- [Install](#install)
- [Heaven Defier: every page](#heaven-defier-every-page)
- [Meridian Manager](#meridian-manager)
- [Making a mod](#making-a-mod)
- [Building](#building)

## Install

1. Back up your saves: copy `%APPDATA%\SandboxCultivation` somewhere safe. From 0.13.80 on, the game permanently trims an old save the first time it loads it.
2. Download `Meridian-x.y.z.zip` from [Releases](https://github.com/Saugataga/Meridian-manager/releases) and unzip it anywhere.
3. Run `MeridianManager.exe`. Nothing else needs installing. Windows may warn because the app isn't signed yet: **More info → Run anyway**.
4. If the game isn't found automatically, choose its folder (the one with `AscensionSandbox.exe`).
5. Press **Install**, then **Play**. In the game, press **Home** to show or hide the Meridian window.

After a game update, open the Manager and press **Repair**. Your mods and settings stay as they are.

To remove everything, press **Uninstall** in the Manager: the game's original file is put back.

Meridian 0.3.x needs game 0.13.71 or newer (the game moved to .NET 9 there). For an older game, use Meridian 0.2.0.

## How it works

**Meridian** loads mods from `<game>/Meridian/mods`. It never ships the game's files: it adds one small hook to the player's own copy and keeps a backup. A mod that breaks, or a hook that a game update breaks, disables only itself: that one feature greys out in the window and says why, and everything else keeps working.

The Meridian window is drawn with the game's own theme, so it looks like part of the game.

**Heaven Defier** is single-player only. Its switches (speeds, undying, masterpieces...) affect only your own character, and **Reset all switches** under the tabs puts them all back to the game's own way. Its edits (set, add, learn, make...) act on whoever the pages are editing: you, or any person you pick with **Choose…** at the top of the window.

## Heaven Defier: every page

### Character
- Spirit stones (set exactly, or add), Dao Heart, pill toxin

### Origins
What birth gave.
- **Attributes:** set each one, or max all in one click
- **Dao foundation**
- **Spiritual root:** grade, purity, every element
- **Physique:** any body, secret ones included; a sleeping constitution, and wake it; grow what the body was born without
- **Blood and talent:** bloodline, blood purity, battle talent (up to Heaven-Defying)
- **Traits** and **destinies:** add or grant any
- **Identity:** name, title, epithet, sex, difficulty, life vows

### Remaking
- **Compose a physique:** start from your own body, a blank, or any body in the game (secret ones too). Fold in others to keep the best of each, then set cultivation speed, every attribute, years of life, breakthrough and tribulation chance, element and gifts (fast healing, vast sea, crafting talents and the rest). Take it at once.
- **Found a bloodline:** start from your blood, a blank, or any beast line. Combine beast lines, carry a body's traits, then set every attribute, healing, years of life, travel, arts element and power, a Dao and its insight, and a body the pure-blooded may be born with. You become its founder: descendants inherit it and you can grant it to your house.
- Both are the game's own kinds of body and blood, so they save, show on the game's screens and pass to descendants.

### Body
- **Protection:** undying, unharmed, ageless
- **Mend:** heal fully, clear afflictions
- **Lifespan:** extra years

### Cultivation
- **Cultivating:** cultivation speed ×1 to ×100, sure breakthroughs, heavenly realms (every realm of Heavenly quality)
- **Enlightenment:** become enlightened now, one that never fades, one that comes more often
- **Advance:** next stage, fill to the bottleneck, break through
- **Core and image:** choose your golden core (any of the twenty, Primordial and Space-Time included), set your Dharma Image stage

### Three Bodies
- **Cultivating the three:** the other two paths alongside, sure Three as One
- **Each path:** take up the missing paths, fill to the bottleneck, break through
- **Three as one:** bring all three to the peak, unite now

### Roads
The paths beyond Golden Immortal.
- **Both roads:** walk both roads
- **Take a road:** choose the road ahead, step onto a road, next realm on the road, take up the other road

### Dao
- Insight speed ×1 to ×100, instant insight
- **Devotion:** unbound devotion (a vow to one dao no longer holds the others at 20), unswear the vow
- Master one Dao, or all twenty-six

### Arts
- **Practice and study:** mastery speed ×1 to ×100, learned at a glance, no meaning escapes you, steady meridians (no qi deviation), unstrained copying
- **Creating arts:** sure creation, beyond your realm (no grade cap), endless forging (set a refined method's traits anew), flawless traits
- **Tempering:** perfect tempering, unscathed release
- **Forbidden and demonic:** no price to pay, untainted
- **On anyone:** learn any art in the world, perfect them all, perfect mastery, raise a grade, refine to full quality, forget

### Combat
- **In battle:** damage you deal ×1 to ×100, damage you take cut or none, speed ×1 to ×10, endless qi and divine sense, no cooldowns, never miss, sure escape, no escape for foes, an epiphany every fight
- **Spoils:** rob them bare, more spirit stones taken
- **Fights you do not see:** win them
- **The fight at hand:** end it as a victory (the game's own victory screen and mercy choices follow), restore yourself, refill qi, with live readings of you and every foe

### Professions
- Every craft a masterpiece
- Master one profession, or all eleven, and stay Saint

### Items
- **How much:** amount and quality of what is added
- **Materials:** add any material, or every material of a grade
- **Crafted goods and manuals:** any crafted good from the world's recipes, any art as a manual
- **Heaven treasures:** root treasures and body treasures
- **The bag:** see and remove what is carried

### Heaven's Forge
- **Made to order:** choose the piece (weapon, armour, accessory, crafting tool, pill, poison, talisman, formation disk, puppet), its grade, weapon form, slot, served craft, element and main virtue. The game's own master designer works it out and it arrives as a masterpiece, with no skill, materials, abode or time needed. Learn the recipe, choose whose seal it bears, name it. Or make it heaven-tempered, as if it had come through heaven's tribulation.
- **Spirit flames:** any grade from Yellow to Primordial, up to three natures, any quality and name. Take one into the body, remake the flame you hold, set one burning in the wild, take any wild flame with no trial, or put yours out.

### Bonds
- Opinion of them, their opinion, or both ways
- Make a bond devoted or hostile, or break bonds
- Everyone at once: everyone admires them, forget enemies

### Standing
- **Rank:** set any rank in a sect or clan
- **Contribution:** contribution points
- **Treasury:** spirit stones, prestige, mandate, face
- **Join:** join any sect or clan, and as what
- **In the sect:** trials without realm, more contribution earned, free exchange

### Fate
- The odds of rare events (the grandpa in the ring, arranged marriages and the rest), or back to the game's odds
- The ring, again
- Make one happen now
- **Deeds across lives:** grant any deed, or all of them, to open every new start on the fate screen; forget one again

### Minigames
- Perfect results in every minigame, or skip to the result

### World Cultivation
Your inner world.
- **Its lands:** each land's qi, and each land's long account behind a switch
- **At once:** open an inner world, feed it full, lay out every land, next era, bring the phases together, qi to its height, fill the wilds, people to what it feeds, full devotion, sink every ward, open every vein, a year of tending
- **Growth:** qi rises faster, people grow faster, eras deepen faster, no disasters
- **Tending:** keep what you tend and feed with, no limit to one pour, shape a people freely

### Upper Realm
- **The heavens:** sure ascension, cross from anywhere
- **Through the clouds:** ascend now, walk below the clouds

## Meridian Manager

- Finds the game; installs, repairs and uninstalls Meridian
- Says plainly when the game is too old for the Meridian it carries, and refuses to install it
- Manages mods: turn them on or off, install from a `.zip`, update mods that publish releases, warn about mods that conflict
- Runs mods' install-time patchers on the original game files, and takes them out again when a mod is turned off
- Browse: a catalog of community mods, searchable by name or tag, installed or updated in one click
- Shows the logs; launches the game, normally or in safe mode (no mods)
- Updates itself and the game's Meridian from this repository's releases
- Updates the game itself for itch.io copies: backs up your saves first, installs the new version in place and adds Meridian back
- Light and dark themes

## Making a mod

See [`examples/Meridian.Example`](examples/Meridian.Example): a complete small mod with a Harmony patch, its own page in the Meridian window, a hotkey and saved settings. A mod is a folder in `Meridian/mods` with a `manifest.json` and a .NET 9 DLL containing one class that derives from `Meridian.Mod`.

To let players update your mod from the Manager, add `"updates": "github:you/your-repo"` to `manifest.json`. The Manager then checks that repository's latest release: when its tag (`v1.2.0`) is newer than the installed `"version"`, the mod's row offers **Update to 1.2.0**, which installs the release's first `.zip` asset (it must hold the same mod `id`).

To list your mod on the **Browse** page, add an entry to the catalog (`catalog/catalog.json` here is the sample and describes the format; the published list is `Saugataga/Meridian-mods`). The entry names your repository and the release file to install, e.g. `"asset": "YourMod-*.zip"`; the `id` must match your manifest.

For bigger mods:

- **Per-save data** ([`docs/save-data.md`](docs/save-data.md)): `ModData.Of(character).Set("key", value)` keeps values tied to one journey and to its people, items, sects and places, in a file next to the game's save. No change to the game's save format.
- **Install-time patchers** ([`docs/patchers.md`](docs/patchers.md)): a mod can ship a patcher that adds fields or types to the game's assemblies, run by the Manager on the original game files when Meridian is installed or repaired, and taken out again when the mod is turned off. [`examples/Meridian.ExampleField`](examples/Meridian.ExampleField) uses both.
- `"conflicts": ["other.mod"]` in `manifest.json`: the Manager warns when both mods are on.

## Building

Needs the .NET 9 SDK (or newer) and a copy of the game to compile against (its DLLs are referenced from your install, never copied).

```
# Tell the build where the game is:
#   GamePath.user.props  ->  <Project><PropertyGroup><GameDir>C:\path\to\game</GameDir></PropertyGroup></Project>
dotnet build
pwsh build/package.ps1     # release zips in artifacts/
pwsh build/release.ps1 -NotesFile notes.md [-Draft]   # package, then publish v<version> on GitHub (needs gh)
pwsh tools/update-check.ps1 -OldGame <old> -NewGame <new>   # after a game update: which hooked methods changed
```

The Manager checks this repository's latest release on start (Settings > Updates) and can update itself and the game's Meridian in place.

To test the Manager against a copy of the game without touching your own settings, start it with overrides (all optional; see `tools/Meridian.Manager/Program.cs`):

```
MeridianManager.exe --game <game copy> --settings <folder>\settings.json --catalog catalog\catalog.json --update-feed <folder> --page browse
```

`--settings` also moves the catalog cache (`catalog-cache.json` sits beside it). `--catalog` (or `MERIDIAN_CATALOG`) reads a local file or another URL instead of the published catalog. `--update-feed` (or `MERIDIAN_UPDATE_FEED`) reads `<folder>/<owner>/<repo>.json`, shaped like GitHub's release response (one release or a list), instead of GitHub. `--invoke catalog:<mod id>` installs a listing as if clicked.

## Notes

Meridian is a fan project and is not affiliated with the developers of Ascension Sandbox. Single-player use only. Back up your saves (`%APPDATA%\SandboxCultivation`) before using the trainer.

Licensed under the MIT License (see `LICENSE`).
