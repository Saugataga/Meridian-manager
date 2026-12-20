using System.IO.Compression;

namespace Meridian.Loader;

/// <summary>
/// Android: mods shipped inside the APK sit in its .NET publish folder,
/// assets/.godot/mono/publish/&lt;arch&gt;/Meridian/mods/&lt;mod&gt;/. Mods are loaded from real files, so
/// at every start they are copied into <see cref="MeridianPaths.ModsDir"/> (only files that changed
/// are written). Mods the player added to the mods folder are left alone. A mod that came from the
/// app before but is no longer in it (switched off in the Meridian Loader, then patched again) is
/// removed: the folders copied from the app are listed in mods/.bundled.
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
            var folders = new SortedSet<string>(StringComparer.Ordinal);
            using ZipArchive zip = ZipFile.OpenRead(apk);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.FullName.EndsWith('/'))
                    continue;
                string rel = entry.FullName[prefix.Length..];
                if (rel.Contains(".."))
                    continue;
                total++;
                int slash = rel.IndexOf('/');
                if (slash > 0)
                    folders.Add(rel[..slash]);
                if (Copy(entry, Path.Combine(MeridianPaths.ModsDir, rel.Replace('/', Path.DirectorySeparatorChar))))
                    written++;
            }
            Log.Info(total == 0
                ? $"No mods bundled in the app ({prefix} in {apk})"
                : $"Bundled mods: {total} file(s) in the app, {written} updated in {MeridianPaths.ModsDir}");
            RemoveDropped(folders);
        }
        catch (Exception e)
        {
            Log.Error("Could not copy the bundled mods", e);
        }
    }

    /// <summary>Removes mod folders an earlier version of the app bundled and this one does not.</summary>
    private static void RemoveDropped(SortedSet<string> folders)
    {
        string list = Path.Combine(MeridianPaths.ModsDir, ".bundled");
        if (File.Exists(list))
        {
            foreach (string line in File.ReadAllLines(list))
            {
                string name = line.Trim();
                if (name.Length == 0 || folders.Contains(name) || name.Contains("..") || name.IndexOfAny(['/', '\\']) >= 0)
                    continue;
                string dir = Path.Combine(MeridianPaths.ModsDir, name);
                if (!Directory.Exists(dir))
                    continue;
                Directory.Delete(dir, recursive: true);
                Log.Info($"Removed {name}: no longer bundled in the app");
            }
        }
        File.WriteAllLines(list, folders);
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
