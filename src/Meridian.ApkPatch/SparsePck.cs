using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Meridian.ApkPatch;

/// <summary>
/// Reader/writer for Godot's sparse PCK index (assets/assets.sparsepck in an Android export), a port
/// of tools/android/sparsepck.py. A sparse pack (PCK v3/v4 with PACK_SPARSE_BUNDLE) holds only the
/// directory: each file's data is a separate APK asset at assets/&lt;path&gt;, and the size recorded here
/// is the size Godot reads. So every added or changed asset needs an entry with its size and MD5.
/// </summary>
public sealed class SparsePck
{
    private const uint PackDirEncrypted = 1, PackSparseBundle = 4;

    public sealed class Entry
    {
        public required string Path;
        public ulong Offset, Size;
        public required byte[] Md5;
        public uint Flags;
    }

    private readonly byte[] header, trailer;
    public List<Entry> Entries { get; } = new();

    public SparsePck(byte[] data)
    {
        if (data.Length < 40 || Encoding.ASCII.GetString(data, 0, 4) != "GDPC")
            throw new InvalidDataException("Not a Godot PCK file");
        uint version = Axml.U32(data, 4);
        uint flags = Axml.U32(data, 20);
        ulong dirOffset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(32));
        if (version is not (3 or 4))
            throw new InvalidDataException($"Unsupported PCK version {version}");
        if ((flags & PackSparseBundle) == 0)
            throw new InvalidDataException("Not a sparse PCK");
        if ((flags & PackDirEncrypted) != 0)
            throw new InvalidDataException("Encrypted PCK directories are not supported");
        int pos = (int)dirOffset;
        header = data[..pos];
        int count = (int)Axml.U32(data, pos);
        pos += 4;
        for (int i = 0; i < count; i++)
        {
            int n = (int)Axml.U32(data, pos);
            pos += 4;
            string path = Encoding.UTF8.GetString(data, pos, n).TrimEnd('\0');
            pos += n;
            var e = new Entry
            {
                Path = path,
                Offset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(pos)),
                Size = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(pos + 8)),
                Md5 = data[(pos + 16)..(pos + 32)],
                Flags = Axml.U32(data, pos + 32),
            };
            pos += 36;
            Entries.Add(e);
        }
        trailer = data[pos..];
    }

    public Entry? Find(string path) => Entries.FirstOrDefault(e => e.Path == path);

    /// <summary>Adds or updates the entry for res://&lt;path&gt; to describe <paramref name="content"/>.</summary>
    public void Put(string path, byte[] content)
    {
        byte[] md5 = MD5.HashData(content);
        Entry? e = Find(path);
        if (e == null)
            Entries.Add(new Entry { Path = path, Size = (ulong)content.Length, Md5 = md5 });
        else
        {
            e.Size = (ulong)content.Length;
            e.Md5 = md5;
        }
    }

    public byte[] Build()
    {
        var m = new MemoryStream();
        m.Write(header);
        Span<byte> b = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)Entries.Count);
        m.Write(b[..4]);
        foreach (Entry e in Entries)
        {
            byte[] raw = Encoding.UTF8.GetBytes(e.Path);
            int padded = (raw.Length + 3) & ~3; // Godot pads names to 4 bytes (no terminator when already aligned)
            BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)padded);
            m.Write(b[..4]);
            m.Write(raw);
            for (int i = raw.Length; i < padded; i++)
                m.WriteByte(0);
            BinaryPrimitives.WriteUInt64LittleEndian(b, e.Offset);
            BinaryPrimitives.WriteUInt64LittleEndian(b[8..], e.Size);
            m.Write(b);
            m.Write(e.Md5);
            BinaryPrimitives.WriteUInt32LittleEndian(b, e.Flags);
            m.Write(b[..4]);
        }
        m.Write(trailer);
        return m.ToArray();
    }
}
