using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Meridian.ApkPatch;

/// <summary>One entry of the input APK, as its central directory describes it.</summary>
public sealed class ApkEntry
{
    public required string Name { get; init; }
    public ushort MadeBy { get; init; }
    public ushort Flags { get; init; }
    public ushort Method { get; internal set; }
    public ushort Time { get; init; }
    public ushort Date { get; init; }
    public uint Crc { get; internal set; }
    public uint CompressedSize { get; internal set; }
    public uint UncompressedSize { get; internal set; }
    public uint ExternalAttributes { get; init; }

    /// <summary>Where the entry's local header starts in the input; -1 for an added entry.</summary>
    internal long LocalHeaderOffset { get; init; } = -1;

    /// <summary>Compressed bytes replacing the input's (a changed or added entry), or null to copy them.</summary>
    internal byte[]? NewRaw { get; private set; }

    /// <summary>New content, kept in the entry's compression method (stored or deflated).</summary>
    internal void Replace(byte[] content)
    {
        UncompressedSize = (uint)content.Length;
        Crc = Crc32.Compute(content);
        if (Method == ApkZip.Deflated)
        {
            var m = new MemoryStream();
            using (var d = new DeflateStream(m, CompressionLevel.SmallestSize, leaveOpen: true))
                d.Write(content);
            NewRaw = m.ToArray();
        }
        else if (Method == ApkZip.Stored)
            NewRaw = content;
        else
            throw new InvalidDataException($"Unsupported compression method {Method} for {Name}");
        CompressedSize = (uint)NewRaw.Length;
    }
}

/// <summary>
/// Reads an APK (a zip) without loading it: the central directory is read once, entry data is read
/// or copied on demand. No zip64 (an APK this size never needs it).
/// </summary>
public sealed class ApkZip : IDisposable
{
    public const ushort Stored = 0, Deflated = 8;
    internal const uint LocalHeaderSignature = 0x04034B50, CentralHeaderSignature = 0x02014B50, EndSignature = 0x06054B50;

    private readonly FileStream file;
    public IReadOnlyList<ApkEntry> Entries { get; }
    private readonly Dictionary<string, ApkEntry> byName = new(StringComparer.Ordinal);

    public ApkZip(string path)
    {
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        try
        {
            Entries = ReadCentralDirectory();
            foreach (ApkEntry e in Entries)
                byName.TryAdd(e.Name, e);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public ApkEntry? Find(string name) => byName.GetValueOrDefault(name);

    public ApkEntry Get(string name) => Find(name) ?? throw new InvalidDataException($"{name} is not in the APK");

    private List<ApkEntry> ReadCentralDirectory()
    {
        long length = file.Length;
        int tail = (int)Math.Min(length, 22 + 0xFFFF);
        byte[] buf = new byte[tail];
        file.Position = length - tail;
        file.ReadExactly(buf);
        int end = -1;
        for (int i = tail - 22; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i)) == EndSignature)
            {
                end = i;
                break;
            }
        }
        if (end < 0)
            throw new InvalidDataException("Not an APK: no zip end record");
        var eocd = buf.AsSpan(end);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(eocd[10..]);
        uint cdSize = BinaryPrimitives.ReadUInt32LittleEndian(eocd[12..]);
        uint cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(eocd[16..]);
        if (count == 0xFFFF || cdSize == 0xFFFFFFFF || cdOffset == 0xFFFFFFFF)
            throw new InvalidDataException("Zip64 APKs are not supported");

        byte[] cd = new byte[cdSize];
        file.Position = cdOffset;
        file.ReadExactly(cd);
        var entries = new List<ApkEntry>(count);
        int pos = 0;
        for (int n = 0; n < count; n++)
        {
            var h = cd.AsSpan(pos);
            if (BinaryPrimitives.ReadUInt32LittleEndian(h) != CentralHeaderSignature)
                throw new InvalidDataException("Damaged APK: bad central directory");
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(h[8..]);
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(h[28..]);
            int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(h[30..]);
            int commentLen = BinaryPrimitives.ReadUInt16LittleEndian(h[32..]);
            byte[] nameBytes = h.Slice(46, nameLen).ToArray();
            entries.Add(new ApkEntry
            {
                MadeBy = BinaryPrimitives.ReadUInt16LittleEndian(h[4..]),
                Flags = flags,
                Method = BinaryPrimitives.ReadUInt16LittleEndian(h[10..]),
                Time = BinaryPrimitives.ReadUInt16LittleEndian(h[12..]),
                Date = BinaryPrimitives.ReadUInt16LittleEndian(h[14..]),
                Crc = BinaryPrimitives.ReadUInt32LittleEndian(h[16..]),
                CompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(h[20..]),
                UncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(h[24..]),
                ExternalAttributes = BinaryPrimitives.ReadUInt32LittleEndian(h[38..]),
                LocalHeaderOffset = BinaryPrimitives.ReadUInt32LittleEndian(h[42..]),
                // Names without the UTF-8 flag are CP437; APK names are ASCII, where both agree.
                Name = Encoding.UTF8.GetString(nameBytes),
            });
            pos += 46 + nameLen + extraLen + commentLen;
        }
        return entries;
    }

    /// <summary>Offset of the entry's compressed data in the input.</summary>
    private long DataOffset(ApkEntry e)
    {
        Span<byte> h = stackalloc byte[30];
        file.Position = e.LocalHeaderOffset;
        file.ReadExactly(h);
        if (BinaryPrimitives.ReadUInt32LittleEndian(h) != LocalHeaderSignature)
            throw new InvalidDataException($"Damaged APK: bad local header for {e.Name}");
        return e.LocalHeaderOffset + 30 + BinaryPrimitives.ReadUInt16LittleEndian(h[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(h[28..]);
    }

    /// <summary>The entry's content, uncompressed (for the small files the patcher changes or reads).</summary>
    public byte[] Read(ApkEntry e)
    {
        if (e.NewRaw != null)
            return e.Method == Stored ? e.NewRaw : Inflate(e.NewRaw, e.UncompressedSize);
        byte[] raw = new byte[e.CompressedSize];
        file.Position = DataOffset(e);
        file.ReadExactly(raw);
        byte[] data = e.Method switch
        {
            Stored => raw,
            Deflated => Inflate(raw, e.UncompressedSize),
            _ => throw new InvalidDataException($"Unsupported compression method {e.Method} for {e.Name}"),
        };
        if (Crc32.Compute(data) != e.Crc)
            throw new InvalidDataException($"Damaged APK: {e.Name} fails its CRC check");
        return data;
    }

    public byte[] Read(string name) => Read(Get(name));

    private static byte[] Inflate(byte[] raw, uint size)
    {
        byte[] data = new byte[size];
        using var d = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress);
        d.ReadExactly(data);
        return data;
    }

    /// <summary>Copies the entry's compressed bytes, as they are, to <paramref name="output"/>.</summary>
    internal void CopyRaw(ApkEntry e, Stream output, byte[] buffer, Action<long>? copied = null)
    {
        if (e.NewRaw != null)
        {
            output.Write(e.NewRaw);
            copied?.Invoke(e.NewRaw.Length);
            return;
        }
        file.Position = DataOffset(e);
        long left = e.CompressedSize;
        while (left > 0)
        {
            int n = file.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
            if (n <= 0)
                throw new EndOfStreamException($"Damaged APK: {e.Name} is cut short");
            output.Write(buffer, 0, n);
            left -= n;
            copied?.Invoke(n);
        }
    }

    public void Dispose() => file.Dispose();
}
