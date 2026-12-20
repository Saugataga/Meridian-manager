using System.Text.RegularExpressions;

namespace Meridian.ApkPatch;

/// <summary>What the patcher needs to know about a game APK, read from its manifest and file list.</summary>
public sealed record ApkInfo(
    string Package,
    long VersionCode,
    string VersionName,
    int MinSdk,
    string PublishDir,
    bool HasMeridian)
{
    /// <summary>The .NET publish folder's architecture name (arm64, x86_64, ...).</summary>
    public string Architecture => PublishDir[(PublishDir.LastIndexOf('/') + 1)..];

    public static ApkInfo Read(string apkPath)
    {
        using var zip = new ApkZip(apkPath);
        return Read(zip);
    }

    public static ApkInfo Read(ApkZip zip)
    {
        var manifest = new Axml(zip.Read(ApkPatcher.ManifestName));
        string package = (manifest.Find("manifest", "package") is { } p ? manifest.AttrValue(p) : null)
            ?? throw new InvalidDataException("The APK's manifest has no package name");
        long versionCode = manifest.Find("manifest", "versionCode") is { } vc && vc.ValueType is Axml.TypeIntDec or Axml.TypeIntHex ? vc.Data : 0;
        string versionName = (manifest.Find("manifest", "versionName") is { } vn ? manifest.AttrValue(vn) : null) ?? "?";
        int minSdk = manifest.Find("uses-sdk", "minSdkVersion") is { } ms && ms.ValueType is Axml.TypeIntDec or Axml.TypeIntHex ? (int)ms.Data : 1;
        string publish = FindPublishDir(zip)
            ?? throw new Patcher.PatcherException("This APK has no .NET game files (assets/.godot/mono/publish). Is it Ascension Sandbox?");
        return new ApkInfo(package, versionCode, versionName, minSdk, publish, zip.Find(publish + "/Meridian.dll") != null);
    }

    private static readonly Regex PublishManifest = new(@"^(assets/\.godot/mono/publish/[^/]+)/\.dotnet-publish-manifest$", RegexOptions.CultureInvariant);

    internal static string? FindPublishDir(ApkZip zip)
    {
        foreach (ApkEntry e in zip.Entries)
        {
            Match m = PublishManifest.Match(e.Name);
            if (m.Success)
                return m.Groups[1].Value;
        }
        return null;
    }
}
