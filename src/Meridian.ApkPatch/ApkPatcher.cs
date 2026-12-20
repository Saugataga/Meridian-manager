using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Meridian.Patcher;
using Mono.Cecil;

namespace Meridian.ApkPatch;

public sealed record ApkProgress(string Step, double Fraction);

public sealed class ApkPatchOptions
{
    /// <summary>The official game APK (base.apk).</summary>
    public required string InputApk { get; init; }

    /// <summary>Where the signed, aligned Meridian APK is written.</summary>
    public required string OutputApk { get; init; }

    public required byte[] MeridianDll { get; init; }

    /// <summary>0Harmony.dll, already fixed for Android (see <see cref="HarmonyFix"/>).</summary>
    public required byte[] HarmonyDll { get; init; }

    public IReadOnlyList<ModPackage> Mods { get; init; } = [];
    public required SigningKey Key { get; init; }
    public string PackageSuffix { get; init; } = ".meridian";
    public string Label { get; init; } = "Ascension Sandbox (Meridian)";
    public Action<ApkProgress>? Progress { get; init; }
    public Action<string>? Log { get; init; }
}

public sealed record ApkPatchResult(string OutputApk, string OriginalPackage, string Package, string VersionName, long VersionCode, long Size);

/// <summary>
/// Turns the official game APK into the Meridian one, in one pass over the file (a port of
/// tools/android/make_apk.py plus zipalign and apksigner):
/// <list type="bullet">
/// <item>patches SandboxCultivation.dll (<see cref="GamePatcher"/>, with the Android engine-ready call);</item>
/// <item>adds Meridian.dll, 0Harmony.dll and the mods to assets/.godot/mono/publish/&lt;arch&gt;/;</item>
/// <item>updates Godot's sparse pack index (assets/assets.sparsepck: sizes and MD5s) and the
/// .dotnet-publish-manifest (SHA-512, base64) for every changed or added publish file;</item>
/// <item>renames the package (+".meridian") and sets the app label in the binary AndroidManifest.xml,
/// so it installs beside the original game;</item>
/// <item>drops the old v1 signature files; every other entry keeps its original compressed bytes;</item>
/// <item>aligns stored entries to 4 bytes (stored .so files to 4096, as zipalign -p) and signs with
/// APK Signature Scheme v2 and v3.</item>
/// </list>
/// The APK is streamed: only the files that change are held in memory.
/// </summary>
public static class ApkPatcher
{
    public const string ManifestName = "AndroidManifest.xml";
    private const string PackName = "assets/assets.sparsepck";
    private static readonly Regex SignatureFile = new(@"^META-INF/([^/]+\.(SF|RSA|DSA|EC)|MANIFEST\.MF)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static ApkPatchResult Patch(ApkPatchOptions o)
    {
        void Report(string step, double f) => o.Progress?.Invoke(new ApkProgress(step, Math.Clamp(f, 0, 1)));
        void Log(string line) => o.Log?.Invoke(line);

        Report("Reading the game", 0);
        using var zip = new ApkZip(o.InputApk);
        ApkInfo info = ApkInfo.Read(zip);
        if (info.HasMeridian || info.Package.EndsWith(o.PackageSuffix, StringComparison.Ordinal))
            throw new PatcherException("This APK already has Meridian in it. Use the official game.");
        if (info.MinSdk < 24)
            throw new PatcherException($"This APK supports Android versions older than 7.0 (minSdk {info.MinSdk}), which would need a v1 signature. Not supported.");
        string pub = info.PublishDir;

        // --- The game assembly ---------------------------------------------------------------------
        Report("Patching the game code", 0.03);
        byte[] patchedGame;
        using (var resolver = new ApkAssemblyResolver(zip, pub))
        {
            patchedGame = GamePatcher.PatchBytes(zip.Read(pub + "/SandboxCultivation.dll"), resolver, android: true)
                ?? throw new PatcherException("This APK's game code already has Meridian in it. Use the official game.");
        }

        var assets = new List<(string Target, byte[] Data)>
        {
            ("publish/SandboxCultivation.dll", patchedGame),
            ("publish/Meridian.dll", o.MeridianDll),
            ("publish/0Harmony.dll", o.HarmonyDll),
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModPackage mod in o.Mods)
        {
            if (!seen.Add(mod.Id))
                throw new PatcherException($"Two mods have the id {mod.Id}. Turn one of them off.");
            foreach (var (rel, data) in mod.Files)
                assets.Add(($"publish/Meridian/mods/{mod.Id}/{rel}", data));
        }

        // --- Entries -----------------------------------------------------------------------------
        Report("Preparing the files", 0.15);
        var kept = zip.Entries.Where(e => !SignatureFile.IsMatch(e.Name)).ToList();
        Log("Removed old signature files: " + string.Join(", ", zip.Entries.Where(e => SignatureFile.IsMatch(e.Name)).Select(e => e.Name)));
        var byName = kept.ToDictionary(e => e.Name, StringComparer.Ordinal);
        ApkEntry template = zip.Get(pub + "/SandboxCultivation.dll");

        var pack = new SparsePck(zip.Read(PackName));
        string manifestName = pub + "/.dotnet-publish-manifest";
        var publishLines = Encoding.UTF8.GetString(zip.Read(manifestName)).Split('\n').ToList();
        if (publishLines.Count > 0 && publishLines[^1] == "")
            publishLines.RemoveAt(publishLines.Count - 1); // as Python's splitlines
        for (int i = 0; i < publishLines.Count; i++)
            publishLines[i] = publishLines[i].TrimEnd('\r');
        var publishIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < publishLines.Count; i++)
            publishIndex.TryAdd(publishLines[i].Split('\t', 2)[0], i);

        foreach (var (target, content) in assets)
        {
            string rel = target["publish/".Length..];
            string name = pub + "/" + rel;
            string line = $"{rel}\t{Convert.ToBase64String(SHA512.HashData(content))}";
            if (publishIndex.TryGetValue(rel, out int at))
                publishLines[at] = line;
            else
            {
                publishIndex[rel] = publishLines.Count;
                publishLines.Add(line);
            }
            if (byName.TryGetValue(name, out ApkEntry? existing))
            {
                existing.Replace(content);
                Log($"Replaced {name} ({content.Length} bytes)");
            }
            else
            {
                var e = new ApkEntry { Name = name, Method = template.Method, Flags = 0, Time = template.Time, Date = template.Date, MadeBy = template.MadeBy };
                e.Replace(content);
                kept.Add(e);
                byName[name] = e;
                Log($"Added    {name} ({content.Length} bytes)");
            }
            pack.Put(name["assets/".Length..], content);
        }

        byte[] manifestBytes = Encoding.UTF8.GetBytes(string.Join("\n", publishLines) + "\n");
        byName[manifestName].Replace(manifestBytes);
        pack.Put(manifestName["assets/".Length..], manifestBytes);
        Log($"Updated  {manifestName} ({publishLines.Count} lines)");

        byName[PackName].Replace(pack.Build());
        Log($"Updated  {PackName} ({pack.Entries.Count} entries)");

        var (androidManifest, oldPackage, newPackage, changes) = RenameManifest(zip.Read(ManifestName), o.PackageSuffix, o.Label);
        byName[ManifestName].Replace(androidManifest);
        foreach (string c in changes)
            Log("Manifest " + c);

        // --- Write, align, sign ------------------------------------------------------------------
        string? dir = Path.GetDirectoryName(Path.GetFullPath(o.OutputApk));
        if (dir != null)
            Directory.CreateDirectory(dir);
        long totalBytes = kept.Sum(e => (long)e.CompressedSize), done = 0;
        try
        {
            using (var output = new FileStream(o.OutputApk, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            using (var digest = new ChunkDigester())
            {
                var section = new DigestingStream(output, digest);
                var central = new MemoryStream();
                byte[] buffer = new byte[1 << 20];
                double lastReported = 0;
                foreach (ApkEntry e in kept)
                {
                    uint offset = checked((uint)section.Written);
                    WriteLocalHeader(section, e);
                    zip.CopyRaw(e, section, buffer, n =>
                    {
                        done += n;
                        double f = 0.2 + 0.75 * done / Math.Max(1, totalBytes);
                        if (f - lastReported >= 0.005)
                        {
                            lastReported = f;
                            Report("Writing the patched game", f);
                        }
                    });
                    WriteCentralHeader(central, e, offset);
                }
                digest.EndSection();
                long cdOffset = section.Written;
                byte[] cd = central.ToArray();
                digest.Append(cd);
                digest.EndSection();
                // The end record is digested with the central directory offset pointing at the signing block.
                digest.Append(EndRecord(kept.Count, cd.Length, cdOffset));
                digest.EndSection();

                Report("Signing", 0.96);
                byte[] block = ApkSigner.BuildSigningBlock(digest, o.Key);
                output.Write(block);
                output.Write(cd);
                output.Write(EndRecord(kept.Count, cd.Length, cdOffset + block.Length));
            }
        }
        catch
        {
            try { File.Delete(o.OutputApk); } catch { }
            throw;
        }
        long size = new FileInfo(o.OutputApk).Length;
        Log($"Wrote {o.OutputApk} ({kept.Count} entries, {size} bytes), package {newPackage}");
        Report("Done", 1);
        return new ApkPatchResult(o.OutputApk, oldPackage, newPackage, info.VersionName, info.VersionCode, size);
    }

    // --- Zip writing ---------------------------------------------------------------------------------

    private const ushort AlignmentExtraId = 0xD935; // as apksigner: id, size, alignment, zero padding

    private static void WriteLocalHeader(DigestingStream s, ApkEntry e)
    {
        byte[] name = Encoding.UTF8.GetBytes(e.Name);
        ushort flags = (ushort)((e.Flags & ~0x0008) | 0x0800); // sizes in the local header, UTF-8 names
        int extraLen = 0;
        int alignment = 0;
        if (e.Method == ApkZip.Stored)
        {
            // zipalign -p 4: stored data on 4 bytes, stored native libraries on a memory page.
            alignment = e.Name.EndsWith(".so", StringComparison.Ordinal) ? 4096 : 4;
            long dataStart = s.Written + 30 + name.Length;
            int pad = (int)((alignment - dataStart % alignment) % alignment);
            if (pad > 0)
                while (pad < 6)
                    pad += alignment;
            extraLen = pad;
        }
        byte[] h = new byte[30 + name.Length + extraLen];
        var span = h.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, ApkZip.LocalHeaderSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(span[4..], 20);
        BinaryPrimitives.WriteUInt16LittleEndian(span[6..], flags);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], e.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], e.Time);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], e.Date);
        BinaryPrimitives.WriteUInt32LittleEndian(span[14..], e.Crc);
        BinaryPrimitives.WriteUInt32LittleEndian(span[18..], e.CompressedSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[22..], e.UncompressedSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span[26..], (ushort)name.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(span[28..], (ushort)extraLen);
        name.CopyTo(h, 30);
        if (extraLen > 0)
        {
            var extra = span[(30 + name.Length)..];
            BinaryPrimitives.WriteUInt16LittleEndian(extra, AlignmentExtraId);
            BinaryPrimitives.WriteUInt16LittleEndian(extra[2..], (ushort)(extraLen - 4));
            BinaryPrimitives.WriteUInt16LittleEndian(extra[4..], (ushort)alignment);
        }
        s.Write(h);
    }

    private static void WriteCentralHeader(Stream s, ApkEntry e, uint offset)
    {
        byte[] name = Encoding.UTF8.GetBytes(e.Name);
        ushort flags = (ushort)((e.Flags & ~0x0008) | 0x0800);
        byte[] h = new byte[46 + name.Length];
        var span = h.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, ApkZip.CentralHeaderSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(span[4..], e.MadeBy);
        BinaryPrimitives.WriteUInt16LittleEndian(span[6..], 20);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], flags);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], e.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], e.Time);
        BinaryPrimitives.WriteUInt16LittleEndian(span[14..], e.Date);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], e.Crc);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], e.CompressedSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], e.UncompressedSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span[28..], (ushort)name.Length);
        // extra, comment, disk, internal attributes: 0
        BinaryPrimitives.WriteUInt32LittleEndian(span[38..], e.ExternalAttributes);
        BinaryPrimitives.WriteUInt32LittleEndian(span[42..], offset);
        name.CopyTo(h, 46);
        s.Write(h);
    }

    private static byte[] EndRecord(int count, int cdSize, long cdOffset)
    {
        if (count > 0xFFFF)
            throw new PatcherException("Too many files for a zip without zip64");
        byte[] r = new byte[22];
        var span = r.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, ApkZip.EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], (ushort)count);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], (ushort)count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)cdSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], checked((uint)cdOffset));
        return r;
    }

    // --- AndroidManifest.xml -------------------------------------------------------------------------

    private static readonly HashSet<string> ClassAttributes = ["name", "targetActivity", "appComponentFactory", "backupAgent", "manageSpaceActivity", "parentActivityName"];
    private static readonly HashSet<string> PermissionElements = ["permission", "permission-group", "permission-tree", "uses-permission", "uses-permission-sdk-23"];

    /// <summary>
    /// Renames the package and everything that must be unique per installed app (permissions,
    /// provider authorities, ...). Component class names keep pointing at the classes in classes.dex,
    /// which still live under their original Java packages, so they are never renamed.
    /// </summary>
    public static (byte[] Data, string OldPackage, string NewPackage, List<string> Changes) RenameManifest(byte[] data, string suffix, string label)
    {
        var doc = new Axml(data);
        string old = (doc.Find("manifest", "package") is { } p ? doc.AttrValue(p) : null)
            ?? throw new InvalidDataException("The manifest has no package attribute");
        string @new = old + suffix;
        var changes = new List<string>();
        foreach (var (name, el, _) in doc.Elements())
        {
            foreach (Axml.Attribute a in el.Attributes)
            {
                string an = doc.AttrName(a);
                string? v = doc.AttrValue(a);
                if (v == null)
                    continue;
                if (name == "manifest" && an == "package")
                {
                    doc.SetString(a, @new);
                    changes.Add($"manifest package: {v} -> {@new}");
                }
                else if (ClassAttributes.Contains(an) && !PermissionElements.Contains(name))
                {
                    if (v.StartsWith('.'))
                        throw new InvalidDataException($"Relative class name {v} on <{name}>: expand it before renaming");
                }
                else if (v == old || v.StartsWith(old + ".", StringComparison.Ordinal))
                {
                    string nv = @new + v[old.Length..];
                    doc.SetString(a, nv);
                    changes.Add($"<{name} {an}>: {v} -> {nv}");
                }
                else if (an == "authorities" && v.Contains(old, StringComparison.Ordinal))
                {
                    string nv = string.Join(";", v.Split(';').Select(x => x.StartsWith(old, StringComparison.Ordinal) ? @new + x[old.Length..] : x));
                    doc.SetString(a, nv);
                    changes.Add($"<{name} {an}>: {v} -> {nv}");
                }
            }
            if (name == "application" && !string.IsNullOrEmpty(label))
            {
                foreach (Axml.Attribute a in el.Attributes)
                {
                    if (doc.AttrName(a) != "label")
                        continue;
                    string before = doc.AttrValue(a) ?? $"@0x{a.Data:x8}";
                    doc.SetString(a, label);
                    changes.Add($"<application label>: {before} -> '{label}' (inline string)");
                }
            }
        }
        return (doc.Build(), old, @new, changes);
    }
}

/// <summary>Resolves the game's references from the APK's own publish folder, read on demand.</summary>
internal sealed class ApkAssemblyResolver(ApkZip zip, string publishDir) : IAssemblyResolver
{
    private readonly Dictionary<string, AssemblyDefinition> cache = new(StringComparer.OrdinalIgnoreCase);

    public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());

    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        if (cache.TryGetValue(name.Name, out AssemblyDefinition? found))
            return found;
        ApkEntry entry = zip.Find($"{publishDir}/{name.Name}.dll") ?? throw new AssemblyResolutionException(name);
        parameters.AssemblyResolver = this;
        parameters.ReadSymbols = false;
        parameters.InMemory = true;
        AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(new MemoryStream(zip.Read(entry)), parameters);
        cache[name.Name] = asm;
        return asm;
    }

    public void Dispose()
    {
        foreach (AssemblyDefinition a in cache.Values)
            a.Dispose();
        cache.Clear();
    }
}
