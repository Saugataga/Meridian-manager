using Meridian.Patcher;

const string Usage = """
    Meridian Patcher

    Usage:
      Meridian.Patcher status  <game folder>
      Meridian.Patcher patch   <game folder>
      Meridian.Patcher restore <game folder>

    patch is safe to run again at any time: after a game update it backs up the new
    game files and re-applies the hook. It also runs the patchers of enabled mods
    (manifest.json "patcher"), always on the original game files.
    restore puts back the original game files, byte for byte.
    """;

if (args.Length != 2)
{
    Console.WriteLine(Usage);
    return 2;
}

try
{
    GameInstall game = GameInstall.Find(args[1]);
    Console.WriteLine($"Game:  {game.GameDir}");

    switch (args[0].ToLowerInvariant())
    {
        case "status":
            Console.WriteLine($"State: {GamePatcher.GetState(game)}");
            Console.WriteLine($"Meridian files: {(File.Exists(Path.Combine(game.MeridianDir, "Meridian.dll")) ? "installed" : "missing")}");
            if (PatchRecord.Read(game) is { } record)
            {
                foreach (var (file, entry) in record.Files)
                    Console.WriteLine($"File:  {file}: {string.Join(", ", entry.Changes)}");
                foreach (AppliedPatcher mod in record.Mods)
                    Console.WriteLine($"Mod patch applied: {mod.Id} {mod.Version}");
                foreach (FailedPatcher mod in record.Failed)
                    Console.WriteLine($"Mod patch NOT applied: {mod.Id} {mod.Version}: {mod.Error}");
            }
            if (GamePatcher.PendingModPatches(game) is { } pending)
                Console.WriteLine($"Needs patching: {pending}");
            return 0;

        case "patch":
        {
            PatchResult result = GamePatcher.Patch(game);
            Console.WriteLine(result.Changed ? "Patched. The original files are kept next to them (*.meridian-original)." : "Already patched, nothing to do.");
            foreach (ModPatcher mod in result.Applied)
                Console.WriteLine($"Mod patch applied: {mod.ModId} {mod.Version} ({string.Join(", ", mod.Targets)})");
            foreach (FailedPatcher mod in result.Failed)
                Console.Error.WriteLine($"Mod patch NOT applied: {mod.Id} {mod.Version}: {mod.Error}");
            return result.Failed.Count > 0 ? 3 : 0;
        }

        case "restore":
            Console.WriteLine(GamePatcher.Restore(game) ? "Restored the original game files." : "Not patched, nothing to do.");
            return 0;

        default:
            Console.WriteLine(Usage);
            return 2;
    }
}
catch (PatcherException e)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}
catch (Mono.Cecil.AssemblyResolutionException e)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}
catch (IOException e)
{
    Console.Error.WriteLine($"Error: {e.Message}\nIs the game still running? Close it and try again.");
    return 1;
}
