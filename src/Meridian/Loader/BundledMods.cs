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
            if (!DirAccess.DirExistsAbsolute(root))
            {
                Log.Info($"No mods bundled in the app ({root} not found)");
                return;
            }
            int written = 0, total = 0;
            CopyTree(root, MeridianPaths.ModsDir, ref written, ref total);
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
        {
            byte[] data = Godot.FileAccess.GetFileAsBytes(source + "/" + name);
            if (data.Length == 0)
            {
                Log.Warn($"Bundled file {source}/{name} could not be read ({Godot.FileAccess.GetOpenError()})");
                continue;
            }
            total++;
            string path = Path.Combine(target, name);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(data))
                continue;
            File.WriteAllBytes(path, data);
            written++;
        }
        foreach (string dir in DirAccess.GetDirectoriesAt(source))
            CopyTree(source + "/" + dir, Path.Combine(target, dir), ref written, ref total);
    }
}
