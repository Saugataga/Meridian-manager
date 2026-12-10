using System.IO.Compression;

namespace Meridian.Loader;

/// <summary>
/// Android: mods shipped inside the APK sit in its .NET publish folder,
/// assets/.godot/mono/publish/&lt;arch&gt;/Meridian/mods/&lt;mod&gt;/. Mods are loaded from real files, so
/// at every start they are copied into <see cref="MeridianPaths.ModsDir"/> (only files that changed
/// are written). Mods the player added to the mods folder are left alone.
///
/// The APK is read as the zip it is, with .NET alone: Meridian starts before Godot's file and
/// folder classes can be used on Android (touching Godot then ends the process).
/// </summary>
internal static class BundledMods
{
    public static void Sync()
    {
        try
        {
            string? apk = InstalledApk();
            if (apk == null)
            {
                Log.Warn("Could not find the app's own APK: bundled mods not copied");
                return;
            }
            string prefix = $"assets/.godot/mono/publish/{MeridianPaths.ArchitectureName()}/Meridian/mods/";
            int written = 0, total = 0;
            using ZipArchive zip = ZipFile.OpenRead(apk);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.FullName.EndsWith('/'))
                    continue;
                string rel = entry.FullName[prefix.Length..];
                if (rel.Contains(".."))
                    continue;
                total++;
                if (Copy(entry, Path.Combine(MeridianPaths.ModsDir, rel.Replace('/', Path.DirectorySeparatorChar))))
                    written++;
            }
            Log.Info(total == 0
                ? $"No mods bundled in the app ({prefix} in {apk})"
                : $"Bundled mods: {total} file(s) in the app, {written} updated in {MeridianPaths.ModsDir}");
        }
        catch (Exception e)
        {
            Log.Error("Could not copy the bundled mods", e);
        }
    }

    /// <summary>Copies one file out of the APK, unless the copy already holds the same bytes.</summary>
    private static bool Copy(ZipArchiveEntry entry, string path)
    {
        byte[] data;
        using (Stream s = entry.Open())
        using (var m = new MemoryStream())
        {
            s.CopyTo(m);
            data = m.ToArray();
        }
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(data))
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return true;
    }

    /// <summary>The installed APK this process runs from: the base.apk mapped into it.</summary>
    private static string? InstalledApk()
    {
        foreach (string line in File.ReadLines("/proc/self/maps"))
        {
            int at = line.IndexOf('/');
            if (at < 0)
                continue;
            string path = line[at..].Trim();
            if (path.EndsWith("/base.apk", StringComparison.Ordinal) && File.Exists(path))
                return path;
        }
        return null;
    }
}
