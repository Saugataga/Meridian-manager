using Godot;

namespace Meridian.Loader;

/// <summary>
/// Android: mods shipped inside the APK live in the game's pack, under
/// res://.godot/mono/publish/&lt;arch&gt;/Meridian/mods/&lt;mod&gt;/. Godot only reads pack files through
/// its own FileAccess, and mods are loaded from real files, so they are copied into
/// <see cref="MeridianPaths.ModsDir"/> at every start (only files that changed are written).
/// Mods the player added to the mods folder are left alone.
/// </summary>
internal static class BundledMods
{
    public static void Sync()
    {
        try
        {
            string root = MeridianPaths.PackedAssembliesDir + "/Meridian/mods";
            int written = 0, total = 0;
            // The APK builder writes a list of the bundled files next to them: listing folders inside
            // an APK is not something every Android build of Godot does reliably.
            string index = Godot.FileAccess.FileExists(root + ".index") ? Godot.FileAccess.GetFileAsString(root + ".index") : "";
            if (index.Length > 0)
            {
                foreach (string line in index.Split('\n'))
                {
                    string rel = line.Trim();
                    if (rel.Length > 0 && !rel.Contains(".."))
                        CopyFile(root + "/" + rel, Path.Combine(MeridianPaths.ModsDir, rel.Replace('/', Path.DirectorySeparatorChar)), ref written, ref total);
                }
            }
            else if (DirAccess.DirExistsAbsolute(root))
                CopyTree(root, MeridianPaths.ModsDir, ref written, ref total);
            else
            {
                Log.Info($"No mods bundled in the app ({root} not found)");
                return;
            }
            Log.Info($"Bundled mods: {total} file(s) in {root}, {written} updated in {MeridianPaths.ModsDir}");
        }
        catch (Exception e)
        {
            Log.Error("Could not copy the bundled mods", e);
        }
    }

    private static void CopyTree(string source, string target, ref int written, ref int total)
    {
        System.IO.Directory.CreateDirectory(target);
        foreach (string name in DirAccess.GetFilesAt(source))
            CopyFile(source + "/" + name, Path.Combine(target, name), ref written, ref total);
        foreach (string dir in DirAccess.GetDirectoriesAt(source))
            CopyTree(source + "/" + dir, Path.Combine(target, dir), ref written, ref total);
    }

    /// <summary>Copies one bundled file out of the pack, unless the copy already holds the same bytes.</summary>
    private static void CopyFile(string source, string path, ref int written, ref int total)
    {
        byte[] data = Godot.FileAccess.GetFileAsBytes(source);
        if (data.Length == 0)
        {
            Log.Warn($"Bundled file {source} could not be read ({Godot.FileAccess.GetOpenError()})");
            return;
        }
        total++;
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(data))
            return;
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        written++;
    }
}
