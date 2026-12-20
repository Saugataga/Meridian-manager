using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Meridian.ApkPatch;

/// <summary>
/// APK Signature Scheme v2 and v3 (https://source.android.com/docs/security/features/apksigning/v2
/// and /v3), with RSASSA-PKCS1-v1_5 over SHA-256 (algorithm 0x0103). No v1 (JAR) signature: it is
/// only read by Android 6 and older, and the game needs Android 7 (minSdk 24).
///
/// The APK is digested in 1 MiB chunks over three sections: the entries (everything before the
/// central directory), the central directory, and the end record with its central directory offset
/// pointing at where the signing block starts. The signing block then goes between the entries and
/// the central directory.
/// </summary>
public static class ApkSigner
{
    private const uint V2BlockId = 0x7109871A, V3BlockId = 0xF05368C0;
    private const uint RsaPkcs1Sha256 = 0x0103;
    private const uint StrippingProtectionAttr = 0xBEEFF00D; // v2 attribute: "also signed with v3"
    private const int V3MinSdk = 28, V3MaxSdk = int.MaxValue;
    public const int ChunkSize = 1 << 20;

    /// <summary>Builds the APK Signing Block for an APK whose sections have been digested by <paramref name="digest"/>.</summary>
    public static byte[] BuildSigningBlock(ChunkDigester digest, SigningKey key)
    {
        byte[] contentDigest = digest.Final();
        byte[] publicKey = key.Rsa.ExportSubjectPublicKeyInfo();

        byte[] digests = Seq(Cat(U32(RsaPkcs1Sha256), Lp(contentDigest)));
        byte[] certs = Seq(key.Certificate);

        // v2
        byte[] v2Attrs = Seq(Cat(U32(StrippingProtectionAttr), U32(3)));
        byte[] v2Signed = Cat(digests, certs, v2Attrs);
        byte[] v2Signer = Cat(Lp(v2Signed), Seq(Cat(U32(RsaPkcs1Sha256), Lp(Sign(key, v2Signed)))), Lp(publicKey));
        byte[] v2 = Seq(v2Signer);

        // v3
        byte[] v3Signed = Cat(digests, certs, U32(V3MinSdk), U32(V3MaxSdk), Seq());
        byte[] v3Signer = Cat(Lp(v3Signed), U32(V3MinSdk), U32(V3MaxSdk), Seq(Cat(U32(RsaPkcs1Sha256), Lp(Sign(key, v3Signed)))), Lp(publicKey));
        byte[] v3 = Seq(v3Signer);

        byte[] pairs = Cat(Pair(V2BlockId, v2), Pair(V3BlockId, v3));
        ulong size = (ulong)(pairs.Length + 8 + 16);
        return Cat(U64(size), pairs, U64(size), "APK Sig Block 42"u8.ToArray());
    }

    private static byte[] Sign(SigningKey key, byte[] data) => key.Rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

    private static byte[] Pair(uint id, byte[] value) => Cat(U64((ulong)value.Length + 4), U32(id), value);

    /// <summary>A length-prefixed sequence of length-prefixed items.</summary>
    private static byte[] Seq(params byte[][] items) => Lp(Cat(items.Select(Lp).ToArray()));

    private static byte[] Lp(byte[] data) => Cat(U32((uint)data.Length), data);

    private static byte[] U32(uint v)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        return b;
    }

    private static byte[] U32(int v) => U32((uint)v);

    private static byte[] U64(ulong v)
    {
        byte[] b = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(b, v);
        return b;
    }

    private static byte[] Cat(params byte[][] parts)
    {
        byte[] result = new byte[parts.Sum(p => p.Length)];
        int pos = 0;
        foreach (byte[] p in parts)
        {
            p.CopyTo(result, pos);
            pos += p.Length;
        }
        return result;
    }
}

/// <summary>
/// The v2/v3 content digest, computed as the bytes go by: SHA-256 of each 1 MiB chunk (0xa5, its
/// length, its bytes), chunks never crossing a section boundary; then SHA-256 over 0x5a, the chunk
/// count and all chunk digests.
/// </summary>
public sealed class ChunkDigester : IDisposable
{
    private readonly byte[] chunk = new byte[ApkSigner.ChunkSize];
    private int filled;
    private readonly MemoryStream digests = new();
    private int count;
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public void Append(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int n = Math.Min(data.Length, chunk.Length - filled);
            data[..n].CopyTo(chunk.AsSpan(filled));
            filled += n;
            data = data[n..];
            if (filled == chunk.Length)
                Flush();
        }
    }

    /// <summary>Ends a section: its last, shorter chunk is digested on its own.</summary>
    public void EndSection()
    {
        if (filled > 0)
            Flush();
    }

    private void Flush()
    {
        Span<byte> prefix = stackalloc byte[5];
        prefix[0] = 0xA5;
        BinaryPrimitives.WriteUInt32LittleEndian(prefix[1..], (uint)filled);
        hash.AppendData(prefix);
        hash.AppendData(chunk, 0, filled);
        digests.Write(hash.GetHashAndReset());
        count++;
        filled = 0;
    }

    public byte[] Final()
    {
        EndSection();
        Span<byte> prefix = stackalloc byte[5];
        prefix[0] = 0x5A;
        BinaryPrimitives.WriteUInt32LittleEndian(prefix[1..], (uint)count);
        hash.AppendData(prefix);
        hash.AppendData(digests.ToArray());
        return hash.GetHashAndReset();
    }

    public void Dispose() => hash.Dispose();
}

/// <summary>Writes through to a stream and feeds every byte to a <see cref="ChunkDigester"/>.</summary>
internal sealed class DigestingStream(Stream inner, ChunkDigester digest) : Stream
{
    public long Written { get; private set; }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        digest.Append(buffer);
        Written += buffer.Length;
    }

    public override void WriteByte(byte value) => Write([value]);
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => Written;
    public override long Position { get => Written; set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
