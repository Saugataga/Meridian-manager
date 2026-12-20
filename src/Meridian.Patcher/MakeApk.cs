using System.Diagnostics;
using Meridian.ApkPatch;

namespace Meridian.Patcher;

/// <summary>make-apk: the PC side of the Android pipeline, the same code the Meridian Loader app runs.</summary>
internal static class MakeApk
{
    public static int Run(string[] args)
    {
        var positional = new List<string>();
        var mods = new List<string>();
        string? key = null, keyPassFile = null, meridian = null, harmony = null;
        string suffix = ".meridian", label = "Ascension Sandbox (Meridian)";
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new PatcherException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--key": key = Next(); break;
                case "--key-pass-file": keyPassFile = Next(); break;
                case "--meridian": meridian = Next(); break;
                case "--harmony": harmony = Next(); break;
                case "--mod": mods.Add(Next()); break;
                case "--suffix": suffix = Next(); break;
                case "--label": label = Next(); break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                        throw new PatcherException($"Unknown option {args[i]}");
                    positional.Add(args[i]);
                    break;
            }
        }
        if (positional.Count != 2 || key == null || meridian == null || harmony == null)
        {
            Console.Error.WriteLine("Usage: make-apk <game.apk> <output.apk> --key <key.pfx|key.pem> [--key-pass-file <file>] --meridian <Meridian.dll> --harmony <0Harmony.dll> [--mod <folder>]...");
            return 2;
        }

        try
        {
            using SigningKey signingKey = LoadKey(key, keyPassFile);
            Console.WriteLine($"Signing certificate SHA-256: {signingKey.CertificateSha256}");

            byte[] harmonyBytes;
            string fixedHarmony = Path.Combine(Path.GetTempPath(), $"meridian-0Harmony-{Guid.NewGuid():N}.dll");
            try
            {
                harmonyBytes = HarmonyFix.Apply(harmony, fixedHarmony) ? File.ReadAllBytes(fixedHarmony) : File.ReadAllBytes(harmony);
            }
            finally
            {
                File.Delete(fixedHarmony);
            }

            var sw = Stopwatch.StartNew();
            string lastStep = "";
            ApkPatchResult result = ApkPatcher.Patch(new ApkPatchOptions
            {
                InputApk = positional[0],
                OutputApk = positional[1],
                MeridianDll = File.ReadAllBytes(meridian),
                HarmonyDll = harmonyBytes,
                Mods = mods.Select(ModPackage.FromFolder).ToList(),
                Key = signingKey,
                PackageSuffix = suffix,
                Label = label,
                Log = Console.WriteLine,
                Progress = p =>
                {
                    if (p.Step != lastStep)
                        Console.WriteLine($"[{p.Fraction,4:P0}] {lastStep = p.Step}");
                },
            });
            Console.WriteLine($"Done in {sw.Elapsed.TotalSeconds:F1} s: {result.OutputApk} ({result.Size / 1048576.0:F1} MB), {result.Package} {result.VersionName} ({result.VersionCode})");
            return 0;
        }
        catch (Exception e) when (e is PatcherException or IOException or InvalidDataException or Mono.Cecil.AssemblyResolutionException or System.Security.Cryptography.CryptographicException)
        {
            Console.Error.WriteLine($"Error: {e.Message}");
            return 1;
        }
    }

    private static SigningKey LoadKey(string path, string? passFile)
    {
        if (path.EndsWith(".pem", StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(path))
                return SigningKey.FromPem(File.ReadAllText(path));
            SigningKey created = SigningKey.Generate();
            File.WriteAllText(path, created.ToPem());
            Console.WriteLine($"Created signing key {path}");
            return created;
        }
        string? password = passFile != null ? File.ReadAllText(passFile).Trim() : null;
        return SigningKey.FromPkcs12(path, password);
    }
}
