using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Meridian.ApkPatch;

/// <summary>
/// An RSA key and its self-signed certificate, for APK signing. Android lets an app be updated only
/// by an APK signed with the same key, so the same key must sign every later patch of the game.
/// </summary>
public sealed class SigningKey : IDisposable
{
    public RSA Rsa { get; }

    /// <summary>The X.509 certificate, DER.</summary>
    public byte[] Certificate { get; }

    private SigningKey(RSA rsa, byte[] certificate)
    {
        Rsa = rsa;
        Certificate = certificate;
    }

    /// <summary>A new 3072-bit RSA key with a self-signed certificate valid for 50 years.</summary>
    public static SigningKey Generate(string commonName = "Meridian Loader")
    {
        RSA rsa = RSA.Create(3072);
        var request = new CertificateRequest(new X500DistinguishedName($"CN={commonName}, O=Meridian"), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        byte[] serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F; // positive
        DateTimeOffset now = DateTimeOffset.UtcNow.AddDays(-1);
        // Build the certificate from the request with the key as signature generator: this needs no
        // platform certificate store (and works the same on Android).
        using X509Certificate2 cert = request.Create(request.SubjectName, X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1),
            now, now.AddYears(50), serial);
        return new SigningKey(rsa, cert.RawData);
    }

    /// <summary>Loads a PKCS#12 key store (a .pfx, or a keytool PKCS12 .keystore).</summary>
    public static SigningKey FromPkcs12(string path, string? password)
    {
        using var cert = new X509Certificate2(path, password, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
        RSA key = cert.GetRSAPrivateKey() ?? throw new InvalidDataException($"{path} holds no RSA private key");
        // Detach the key from the certificate object so it outlives it.
        RSA rsa = RSA.Create();
        rsa.ImportParameters(key.ExportParameters(true));
        key.Dispose();
        return new SigningKey(rsa, cert.RawData);
    }

    /// <summary>Loads a key saved by <see cref="ToPem"/> (PKCS#8 private key and certificate).</summary>
    public static SigningKey FromPem(string pem)
    {
        RSA rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        const string begin = "-----BEGIN CERTIFICATE-----", end = "-----END CERTIFICATE-----";
        int a = pem.IndexOf(begin, StringComparison.Ordinal), b = pem.IndexOf(end, StringComparison.Ordinal);
        if (a < 0 || b < a)
            throw new InvalidDataException("No certificate in the key file");
        byte[] cert = Convert.FromBase64String(pem[(a + begin.Length)..b]);
        return new SigningKey(rsa, cert);
    }

    public string ToPem()
    {
        var sb = new StringBuilder();
        sb.Append(PemEncoding.Write("PRIVATE KEY", Rsa.ExportPkcs8PrivateKey())).Append('\n');
        sb.Append(PemEncoding.Write("CERTIFICATE", Certificate)).Append('\n');
        return sb.ToString();
    }

    /// <summary>SHA-256 of the certificate, as apksigner prints it.</summary>
    public string CertificateSha256 => Convert.ToHexString(SHA256.HashData(Certificate)).ToLowerInvariant();

    public void Dispose() => Rsa.Dispose();
}
