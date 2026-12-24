# Install-time patchers

Most mods never need one. **Use Harmony** (your mod's `Harmony` property) for anything that can be
done while the game runs: prefixes, postfixes and transpilers on any game method, replacing a
result, skipping a method, changing a constant in its IL. Harmony patches come and go with the mod,
need nothing at install time, and two mods can patch the same method.

A patcher is for what Harmony can't do: **adding fields, properties, methods or types to the game's
classes**, or changing type metadata. It runs once, when Meridian Manager installs or repairs
Meridian, on the game's original assemblies, and its changes are written into the game's files.

## Declaring one

In `manifest.json`:

```json
{
  "id": "you.yourmod",
  "version": "1.0.0",
  "assembly": "YourMod.dll",
  "patcher": {
    "assembly": "patcher/YourMod.Patcher.dll",
    "targets": [ "Cultivation.Sim.dll" ],
    "type": "YourMod.Patcher.GamePatch"
  },
  "priority": 0,
  "dependencies": [ { "id": "other.mod", "optional": true } ],
  "conflicts": [ "someone.else" ]
}
```

- `assembly`: the patcher DLL, inside the mod's folder.
- `targets`: game assemblies it changes, by file name. Only the game's own assemblies
  (`SandboxCultivation.dll`, `Cultivation.Sim.dll`, ...) can be targets: not the .NET runtime,
  GodotSharp, Meridian or Harmony.
- `type` (optional): the class holding `Patch`, if the DLL has more than one.
- `priority` (optional, default 0): patchers run after the mods they depend on (optional
  dependencies too), then lower priority first, then by id.
- `conflicts` (optional): mods this one can't run with. The Manager warns when both are on.

## The entry point

```csharp
using Mono.Cecil;

public static class GamePatch
{
    // Called once per target, in the order of "targets".
    public static void Patch(ModuleDefinition module, IReadOnlyDictionary<string, string> info)
    {
        // info: target, modId, modVersion, modDir, gameDir, dataDir, meridian
    }
}
```

`Patch(ModuleDefinition module)` without `info` works too. The patcher project:

- targets `net8.0` (it runs inside Meridian Manager, which runs on .NET 8 or newer);
- references `Mono.Cecil` 0.11.x with `ExcludeAssets="runtime"`: the Manager's copy is used, so
  don't ship `Mono.Cecil.dll`. Other dependencies can sit next to the patcher DLL;
- must not reference the game or Meridian.

Modules of all targets of all patchers are open at once and resolve to each other, so a patcher
that runs later sees the types an earlier one added. Use `module.ImportReference` for anything from
another module, as Cecil requires.

## What Meridian does with it

On Install, Repair, and whenever a mod with a patcher is installed, updated, removed or switched on
or off in the Manager:

1. Reads every game file it will change from the original (`*.meridian-original`, or the file on
   disk if the game is unpatched or was just updated).
2. Adds Meridian's own start-up hook, writes ReadyToRun assemblies as plain IL, then runs the
   patchers of enabled mods in order.
3. Writes each changed file once (temporary file, then moved over), and records what it did in
   `data_*/meridian-patch.json`: hashes of the original and patched files, and which mod patchers
   (id, version, DLL hash) are in.

Files no longer changed by any mod are put back to the original. `Restore` (Uninstall in the
Manager, `Meridian.Patcher restore`) always puts back the exact original bytes.

**When a patcher fails** (it throws, or its changes can't be written), Meridian starts again from
the originals without it, so the game is never left half-patched. The mod's row in the Manager
shows "not patched" with the reason, and the loader skips the mod with the same reason in the log,
so its code never runs against a game without its fields. If the files can't be replaced (the game
is running, say), the ones already replaced are put back and nothing changes.

The loader also skips a mod whose patch is missing or is from another version of the mod (a mod
updated by hand without a Repair). The Play page shows **Repair** whenever the enabled patchers
differ from what the game's files carry.

## Using what you added

Your mod compiles against the unpatched game, so the new members aren't there at compile time.
Either reach them by reflection (cache the `FieldInfo` once), as
[`examples/Meridian.ExampleField`](../examples/Meridian.ExampleField) does, or compile against a
patched copy of the assembly kept in your repository (a "reference assembly"; don't ship it).

Fields you add are not saved by the game unless they are public properties (the game's save writer
reads properties). Prefer plain fields plus [ModData](save-data.md) to keep their values: saves stay
loadable without your mod, and other mods' changes to the save format can't collide with yours.

## Testing

```
dotnet run --project src/Meridian.Patcher -c Release -- patch  <game folder>   # runs enabled patchers
dotnet run --project src/Meridian.Patcher -c Release -- status <game folder>   # what is applied, what failed
dotnet run --project src/Meridian.Patcher -c Release -- restore <game folder>  # originals back
```

`patch` exits with 3 when a mod patcher was left out.
