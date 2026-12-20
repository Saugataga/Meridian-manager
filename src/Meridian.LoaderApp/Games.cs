using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace Meridian.LoaderApp;

/// <summary>An installed app: the official game or its Meridian copy.</summary>
internal sealed record InstalledApp(string Package, string VersionName, long VersionCode, string SourceDir, bool Split, List<byte[]> Signers);

internal static class Games
{
    public const string OfficialPackage = "com.ascensionsandbox.game";
    public const string Suffix = ".meridian";
    public const string CopyLabel = "Ascension Sandbox (Meridian)";

#pragma warning disable CA1422, CS0618 // older APIs for older Android versions
    public static InstalledApp? Find(Context ctx, string package)
    {
        PackageManager pm = ctx.PackageManager!;
        try
        {
            bool modern = OperatingSystem.IsAndroidVersionAtLeast(28);
            PackageInfo info = pm.GetPackageInfo(package, modern ? PackageInfoFlags.SigningCertificates : PackageInfoFlags.Signatures)!;
            ApplicationInfo app = info.ApplicationInfo!;
            var signers = new List<byte[]>();
            if (modern && info.SigningInfo is { } si)
            {
                Signature[]? sigs = si.HasMultipleSigners ? si.GetApkContentsSigners() : si.GetSigningCertificateHistory();
                foreach (Signature s in sigs ?? [])
                    signers.Add(s.ToByteArray()!);
            }
            else
            {
                foreach (Signature s in info.Signatures ?? [])
                    signers.Add(s.ToByteArray()!);
            }
            long code = modern ? info.LongVersionCode : info.VersionCode;
            bool split = app.SplitSourceDirs is { Count: > 0 };
            return new InstalledApp(package, info.VersionName ?? "?", code, app.SourceDir!, split, signers);
        }
        catch (PackageManager.NameNotFoundException)
        {
            return null;
        }
    }
#pragma warning restore CA1422, CS0618

    public static bool SignedBy(InstalledApp app, byte[] certificate) => app.Signers.Any(s => s.AsSpan().SequenceEqual(certificate));
}
