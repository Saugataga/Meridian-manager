using Meridian.Patcher;

const string Usage = """
    Meridian Patcher

    Usage:
      Meridian.Patcher status  <game folder>
      Meridian.Patcher patch   <game folder>
      Meridian.Patcher restore <game folder>

      Meridian.Patcher patch-file <SandboxCultivation.dll> <output.dll> [reference folder]
      Meridian.Patcher fix-harmony <0Harmony.dll> <output.dll>

    patch is safe to run again at any time: after a game update it backs up the new
    game files and re-applies the hook.

    patch-file patches a loose game assembly (e.g. from an Android APK) into a new file;
    the reference folder holds the assemblies it references (default: the input's folder).
    """;

if (args.Length == 3 && args[0].Equals("fix-harmony", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        bool fixedNow = Meridian.Patcher.HarmonyFix.Apply(args[1], args[2]);
        Console.WriteLine(fixedNow ? $"Fixed for Android: {args[2]}" : "Already fixed, nothing written.");
        return fixedNow ? 0 : 3;
    }
    catch (Exception e) when (e is PatcherException or IOException or BadImageFormatException)
    {
        Console.Error.WriteLine($"Error: {e.Message}");
        return 1;
    }
}

if (args.Length is 3 or 4 && args[0].Equals("patch-file", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        bool patched = GamePatcher.PatchFile(args[1], args[2], args.Length == 4 ? args[3] : null);
        Console.WriteLine(patched ? $"Patched: {args[2]}" : "Already patched, nothing written.");
        return patched ? 0 : 3;
    }
    catch (Exception e) when (e is PatcherException or Mono.Cecil.AssemblyResolutionException or IOException)
    {
        Console.Error.WriteLine($"Error: {e.Message}");
        return 1;
    }
}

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
