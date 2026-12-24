using Meridian.Patcher;

const string Usage = """
    Meridian Patcher

    Usage:
      Meridian.Patcher status  <game folder>
      Meridian.Patcher patch   <game folder>
      Meridian.Patcher restore <game folder>

      Meridian.Patcher patch-file <SandboxCultivation.dll> <output.dll> [reference folder]
      Meridian.Patcher fix-harmony <0Harmony.dll> <output.dll>

      Meridian.Patcher make-apk <game.apk> <output.apk> --key <key.pfx|key.pem> [--key-pass-file <file>]
                                --meridian <Meridian.dll> --harmony <0Harmony.dll> [--mod <mod folder>]...
                                [--suffix .meridian] [--label "Ascension Sandbox (Meridian)"]
      Meridian.Patcher apk-info <game.apk>

    patch is safe to run again at any time: after a game update it backs up the new
    game files and re-applies the hook. It also runs the patchers of enabled mods
    (manifest.json "patcher"), always on the original game files.
    restore puts back the original game files, byte for byte.

    make-apk builds the Meridian APK from the official game APK: patched game code, Meridian,
    Harmony (fixed for Android here if it is not yet) and the mods, renamed package, aligned and
    signed (v2 + v3). A .pem key that does not exist yet is created.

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

if (args.Length >= 1 && args[0].Equals("make-apk", StringComparison.OrdinalIgnoreCase))
    return MakeApk.Run(args[1..]);

if (args.Length == 2 && args[0].Equals("apk-info", StringComparison.OrdinalIgnoreCase))
{
    var info = Meridian.ApkPatch.ApkInfo.Read(args[1]);
    Console.WriteLine($"Package:  {info.Package}\nVersion:  {info.VersionName} ({info.VersionCode})\nMinSdk:   {info.MinSdk}\nPublish:  {info.PublishDir}\nMeridian: {(info.HasMeridian ? "yes" : "no")}");
    return 0;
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
            Console.WriteLine($"State: {DesktopPatcher.GetState(game)}");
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
            if (DesktopPatcher.PendingModPatches(game) is { } pending)
                Console.WriteLine($"Needs patching: {pending}");
            return 0;

        case "patch":
        {
            PatchResult result = DesktopPatcher.Patch(game);
            Console.WriteLine(result.Changed ? "Patched. The original files are kept next to them (*.meridian-original)." : "Already patched, nothing to do.");
            foreach (ModPatcher mod in result.Applied)
                Console.WriteLine($"Mod patch applied: {mod.ModId} {mod.Version} ({string.Join(", ", mod.Targets)})");
            foreach (FailedPatcher mod in result.Failed)
                Console.Error.WriteLine($"Mod patch NOT applied: {mod.Id} {mod.Version}: {mod.Error}");
            return result.Failed.Count > 0 ? 3 : 0;
        }

        case "restore":
            Console.WriteLine(DesktopPatcher.Restore(game) ? "Restored the original game files." : "Not patched, nothing to do.");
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
