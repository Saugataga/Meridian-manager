# Per-save mod data

`ModData` keeps values that belong to one journey: to the world, or to a character, item, sect,
place, abode or prison in it. They are saved and loaded with the game's own save, in a file next to
it, so the game's save format never changes and a save still opens without your mod.

## The API

```csharp
using Meridian;

// From your mod's code (the calling mod is found by its assembly):
DataBag world = ModData.Of(Game.World!);
DataBag hero  = ModData.Of(Game.Player!);           // a character of the current journey
DataBag hero2 = ModData.Of(character, someWorld);   // a character of another world object
DataBag sect  = ModData.Of(faction);
DataBag place = ModData.Of(location);
DataBag ring  = ModData.Of(item);
DataBag home  = ModData.Of(abode);
DataBag cell  = ModData.Of(prison);

// The same, without the caller lookup (inside your Mod class, or from a shared library):
Data.Of(character);                                  // Mod.Data
ModData.For("you.yourmod").Of(character);

// DataBag
T    Get<T>(string key, T fallback = default)
bool TryGet<T>(string key, out T value)
void Set<T>(string key, T value)                     // null removes the key
bool Has(string key)
bool Remove(string key)
void Clear()
IReadOnlyList<string> Keys
int  Count

// Events (main thread)
ModData.Saving += world => ...;                      // or override Mod.OnSaving(World)
ModData.Loaded += world => ...;                      // or override Mod.OnLoaded(World)
ModData.For("you.yourmod").Forget(item);             // drop an item's data now
```

- Values are anything `System.Text.Json` can write: numbers, strings, bools, enums (as names),
  arrays, lists, dictionaries with string keys, small classes. Public fields are included.
- Each mod's values are filed under its id, so two mods can use the same key without meeting.
- The object you `Set`, or got from `Get`, is the one written at the next save. Changing a list you
  got from `Get` is enough; you don't need to `Set` it again.
- `Get` is a couple of dictionary lookups. It is fine in a combat hook, but if you call it for every
  hit, cache the value in a field and refresh it in `OnLoaded`.
- `DataBag` is thread-safe. Don't keep a bag across journeys: ask again after `Loaded`.

## When things happen

| Game action | What Meridian does |
|---|---|
| New journey, loaded journey, back from a slot | `Loaded` / `OnLoaded(world)`. Data is empty for a new world or for a save made without Meridian. |
| Any save (manual, autosave, quick or numbered slot, world records) | `Saving` / `OnSaving(world)`, then the data is written next to the save file. |
| Copy of a save (slots, the journey copied into its world's record) | The data file is copied with it. |
| Journey or world deleted in the game | Its data files are deleted. |
| A person, sect, abode or prison removed from the world | Its data is dropped at the next save. Places stay as long as the map has them. |
| Items | Kept until you `Remove` or `Forget` them. The game has no list of every item, so Meridian can't tell when one is gone. |
| Your mod is turned off or removed | Its data is kept, untouched, and is there again when it comes back. |

`OnSaving` runs on the main thread just before the game writes the world; anything you store then
goes into the same save.

## The file

`%APPDATA%\SandboxCultivation\saves\<slot>.save.meridian.json` (and `<slot>.slot1.sav.meridian.json`
and so on for slots, `worlds\<id>.living.meridian.json` for world records). Written to a temporary
file, flushed to disk, then moved over the old one, as the game writes its own saves. The game's
"export all journeys" pack takes it along; a single exported `.ascsave` does not.

```json
{
  "format": 1, "meridian": "0.3.4", "game": "0.14.11", "seed": "424242", "year": 122,
  "saved": "2026-12-24T08:29:15Z",
  "mods": {
    "cobadevet.ascensionmenu": {
      "world":      { "fame": 12 },
      "characters": { "5704": { "slay": true, "damage": 2.5 } },
      "items":      { "8812": { "lodge": "north" } }
    }
  }
}
```

`format` is 1. A file from a newer Meridian, from another world (its `seed` doesn't match), or that
can't be read is not used: the journey starts with empty mod data and the file is kept as
`.newer`, `.other` or `.bad` before the next save writes a new one.

## Example: moving a patched property to ModData

Ascension Menu's installer adds `bool ModSlay` (and about thirty more) to `Character` as real
properties, so they are written into the game's save. With ModData the value lives beside the save
instead:

```csharp
public sealed class AscensionMenuMod : Mod
{
    // Before: hero.ModSlay (a property added to Character by the installer).
    public static bool Slay(Character c) => ModData.For("cobadevet.ascensionmenu").Of(c).Get("slay", false);
    public static void SetSlay(Character c, bool on) => ModData.For("cobadevet.ascensionmenu").Of(c).Set("slay", on);
}

// Rules.Harm, as a Harmony postfix instead of a spliced call:
//   if (Slay(a.C)) __result = 100000000;
```

`Body` has no id of its own; keep `Body.ModBones` and the like under the character
(`Of(character).Set("body.bones", true)`). Several values for one character can also go in one
small class:

```csharp
public sealed class Cheats { public bool Slay, Crit, Dodge; public double Damage = 1, Defense = 1; }

Cheats cheats = Data.Of(hero).Get<Cheats>("cheats") ?? new Cheats();
cheats.Slay = true;
Data.Of(hero).Set("cheats", cheats);   // once; later changes to `cheats` are saved too
```

If a hot path reads the value on every hit and the lookup shows up in a profile, a field added by
an [install-time patcher](patchers.md) can hold it at run time, filled from ModData in `OnLoaded`
and written back in `OnSaving`. `examples/Meridian.ExampleField` does exactly that.

## Saves from the full Ascension Menu installer

Saves made with the old installer carry the extra properties inside the save file itself. The game
ignores JSON it doesn't know, so they still load; the values are lost unless a mod reads them first.
A migration can read them in a Harmony postfix on `SaveSystem.Load` (parse the save's JSON for the
known names) and move them into ModData once.
