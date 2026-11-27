using Meridian.Patcher;

const string Usage = """
    Meridian Patcher

    Usage:
      Meridian.Patcher status  <game folder>
      Meridian.Patcher patch   <game folder>
      Meridian.Patcher restore <game folder>

    patch is safe to run again at any time: after a game update it backs up the new
    game files and re-applies the hook.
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
            return 0;

        case "patch":
            Console.WriteLine(GamePatcher.Patch(game) ? "Patched. Backup saved next to the game assembly." : "Already patched, nothing to do.");
            return 0;

        case "restore":
            Console.WriteLine(GamePatcher.Restore(game) ? "Restored the original game assembly." : "Not patched, nothing to do.");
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
