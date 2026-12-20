using System.Buffers.Binary;
using System.Text;

namespace Meridian.ApkPatch;

/// <summary>
/// Minimal reader/writer for Android binary XML (AXML), as used by AndroidManifest.xml in an APK
/// (a port of tools/android/axml.py). Reads the string pool and elements, changes attribute values,
/// appends strings and writes the file back. Chunks it does not understand are kept as they are.
/// </summary>
public sealed class Axml
{
    private const ushort StringPoolType = 0x0001, XmlType = 0x0003, StartElementType = 0x0102, EndElementType = 0x0103, ResourceMapType = 0x0180;
    public const byte TypeReference = 0x01, TypeString = 0x03, TypeIntDec = 0x10, TypeIntHex = 0x11;
    public const uint NoIndex = 0xFFFFFFFF;

    private readonly byte[] header;
    private readonly List<(ushort Type, object Chunk)> chunks = new();
    public StringPool Pool { get; }

    public Axml(byte[] data)
    {
        ushort type = U16(data, 0), hsize = U16(data, 2);
        uint size = U32(data, 4);
        if (type != XmlType)
            throw new InvalidDataException("Not a binary XML file");
        header = data[..hsize];
        StringPool? pool = null;
        int pos = hsize;
        while (pos < size)
        {
            ushort ctype = U16(data, pos);
            int csize = (int)U32(data, pos + 4);
            byte[] chunk = data[pos..(pos + csize)];
            if (ctype == StringPoolType && pool == null)
            {
                pool = new StringPool(chunk);
                chunks.Add((ctype, pool));
            }
            else if (ctype == StartElementType)
                chunks.Add((ctype, new Element(chunk)));
            else
                chunks.Add((ctype, chunk));
            pos += csize;
        }
        Pool = pool ?? throw new InvalidDataException("Binary XML without a string pool");
    }

    /// <summary>(element name, element, depth) in document order.</summary>
    public IEnumerable<(string Name, Element Element, int Depth)> Elements()
    {
        int depth = 0;
        foreach (var (type, chunk) in chunks)
        {
            if (type == StartElementType)
            {
                var e = (Element)chunk;
                yield return (Pool.Strings[(int)e.Name], e, depth);
                depth++;
            }
            else if (type == EndElementType)
                depth--;
        }
    }

    public string AttrName(Attribute a) => Pool.Strings[(int)a.Name];

    /// <summary>The attribute's string value, or null if it is not a string (references, ints, ...).</summary>
    public string? AttrValue(Attribute a)
    {
        if (a.ValueType == TypeString)
            return Pool.Strings[(int)a.Data];
        if (a.Raw != NoIndex)
            return Pool.Strings[(int)a.Raw];
        return null;
    }

    /// <summary>First attribute called <paramref name="name"/> on the first element called <paramref name="element"/>.</summary>
    public Attribute? Find(string element, string name)
    {
        foreach (var (n, e, _) in Elements())
            if (n == element)
                foreach (Attribute a in e.Attributes)
                    if (AttrName(a) == name)
                        return a;
        return null;
    }

    /// <summary>Makes the attribute an inline string (replacing a resource reference if it was one).</summary>
    public void SetString(Attribute a, string value)
    {
        int idx = Pool.Strings.IndexOf(value, FirstFree());
        if (idx < 0)
            idx = Pool.Add(value);
        a.Raw = (uint)idx;
        a.ValueSize = 8;
        a.Res0 = 0;
        a.ValueType = TypeString;
        a.Data = (uint)idx;
    }

    /// <summary>Strings mapped to attribute resource ids (resource map) must not be reused as values.</summary>
    private int FirstFree()
    {
        foreach (var (type, chunk) in chunks)
            if (type == ResourceMapType)
                return (((byte[])chunk).Length - 8) / 4;
        return 0;
    }

    public byte[] Build()
    {
        var body = new MemoryStream();
        foreach (var (type, chunk) in chunks)
        {
            byte[] bytes = chunk switch
            {
                StringPool p => p.Build(),
                Element e => e.Pack(),
                _ => (byte[])chunk,
            };
            body.Write(bytes);
        }
        ushort hsize = U16(header, 2);
        byte[] result = new byte[hsize + body.Length];
        header.CopyTo(result, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(0), XmlType);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)result.Length);
        body.ToArray().CopyTo(result, hsize);
        return result;
    }

    internal static ushort U16(byte[] d, int pos) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(pos));
    internal static uint U32(byte[] d, int pos) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos));

    public sealed class StringPool
    {
        private const uint Utf8Flag = 0x100;
        private readonly uint flags;
        private readonly byte[] extraHeader;
        private readonly bool utf8;
        public List<string> Strings { get; }

        internal StringPool(byte[] data)
        {
            ushort headerSize = U16(data, 2);
            int count = (int)U32(data, 8);
            uint styleCount = U32(data, 12);
            flags = U32(data, 16);
            int stringsStart = (int)U32(data, 20);
            if (styleCount != 0)
                throw new InvalidDataException("Styled strings in the manifest string pool are not supported");
            utf8 = (flags & Utf8Flag) != 0;
            extraHeader = data[28..headerSize];
            Strings = new List<string>(count);
            for (int i = 0; i < count; i++)
                Strings.Add(ReadString(data, stringsStart + (int)U32(data, headerSize + 4 * i)));
        }

        private string ReadString(byte[] data, int pos)
        {
            if (utf8)
            {
                (_, pos) = Len8(data, pos);      // length in UTF-16 units
                (int n, pos) = Len8(data, pos);  // length in bytes
                return Encoding.UTF8.GetString(data, pos, n);
            }
            (int units, pos) = Len16(data, pos);
            return Encoding.Unicode.GetString(data, pos, 2 * units);
        }

        private static (int, int) Len8(byte[] d, int pos)
        {
            int n = d[pos];
            return (n & 0x80) != 0 ? (((n & 0x7F) << 8) | d[pos + 1], pos + 2) : (n, pos + 1);
        }

        private static (int, int) Len16(byte[] d, int pos)
        {
            int n = U16(d, pos);
            return (n & 0x8000) != 0 ? (((n & 0x7FFF) << 16) | U16(d, pos + 2), pos + 4) : (n, pos + 2);
        }

        /// <summary>Appends a string (existing indices, including the resource-map ones, stay valid).</summary>
        public int Add(string s)
        {
            Strings.Add(s);
            return Strings.Count - 1;
        }

        internal byte[] Build()
        {
            var body = new MemoryStream();
            var offsets = new List<int>();
            foreach (string s in Strings)
            {
                offsets.Add((int)body.Length);
                if (utf8)
                {
                    byte[] raw = Encoding.UTF8.GetBytes(s);
                    WriteLen8(body, s.Length); // UTF-16 units
                    WriteLen8(body, raw.Length);
                    body.Write(raw);
                    body.WriteByte(0);
                }
                else
                {
                    byte[] raw = Encoding.Unicode.GetBytes(s);
                    WriteLen16(body, raw.Length / 2);
                    body.Write(raw);
                    body.WriteByte(0);
                    body.WriteByte(0);
                }
            }
            while (body.Length % 4 != 0)
                body.WriteByte(0);
            int headerSize = 28 + extraHeader.Length;
            int stringsStart = headerSize + 4 * Strings.Count;
            int size = stringsStart + (int)body.Length;
            byte[] result = new byte[size];
            var span = result.AsSpan();
            BinaryPrimitives.WriteUInt16LittleEndian(span, StringPoolType);
            BinaryPrimitives.WriteUInt16LittleEndian(span[2..], (ushort)headerSize);
            BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)size);
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)Strings.Count);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], flags & ~1u); // no longer sorted
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)stringsStart);
            BinaryPrimitives.WriteUInt32LittleEndian(span[24..], 0);
            extraHeader.CopyTo(result, 28);
            for (int i = 0; i < offsets.Count; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(span[(headerSize + 4 * i)..], (uint)offsets[i]);
            body.ToArray().CopyTo(result, stringsStart);
            return result;
        }

        private static void WriteLen8(Stream s, int n)
        {
            if (n > 0x7F)
            {
                if (n > 0x7FFF)
                    throw new InvalidDataException("String too long");
                s.WriteByte((byte)(0x80 | (n >> 8)));
            }
            s.WriteByte((byte)(n & 0xFF));
        }

        private static void WriteLen16(Stream s, int n)
        {
            Span<byte> b = stackalloc byte[4];
            if (n > 0x7FFF)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)(0x8000 | (n >> 16)));
                BinaryPrimitives.WriteUInt16LittleEndian(b[2..], (ushort)(n & 0xFFFF));
                s.Write(b);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)n);
                s.Write(b[..2]);
            }
        }
    }

    public sealed class Attribute
    {
        public uint Namespace, Name, Raw, Data;
        public ushort ValueSize;
        public byte Res0, ValueType;

        internal Attribute(byte[] d, int pos)
        {
            Namespace = U32(d, pos);
            Name = U32(d, pos + 4);
            Raw = U32(d, pos + 8);
            ValueSize = U16(d, pos + 12);
            Res0 = d[pos + 14];
            ValueType = d[pos + 15];
            Data = U32(d, pos + 16);
        }

        internal void Pack(Span<byte> d)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(d, Namespace);
            BinaryPrimitives.WriteUInt32LittleEndian(d[4..], Name);
            BinaryPrimitives.WriteUInt32LittleEndian(d[8..], Raw);
            BinaryPrimitives.WriteUInt16LittleEndian(d[12..], ValueSize);
            d[14] = Res0;
            d[15] = ValueType;
            BinaryPrimitives.WriteUInt32LittleEndian(d[16..], Data);
        }
    }

    /// <summary>A start-element chunk; attributes can be edited in place (their count never changes).</summary>
    public sealed class Element
    {
        private readonly byte[] data;
        private readonly int attrStart, attrSize;
        public uint Name { get; }
        public IReadOnlyList<Attribute> Attributes { get; }

        internal Element(byte[] chunk)
        {
            data = chunk;
            Name = U32(chunk, 20);
            attrStart = U16(chunk, 24);
            attrSize = U16(chunk, 26);
            int count = U16(chunk, 28);
            var list = new List<Attribute>(count);
            for (int i = 0; i < count; i++)
                list.Add(new Attribute(chunk, 16 + attrStart + i * attrSize));
            Attributes = list;
        }

        internal byte[] Pack()
        {
            for (int i = 0; i < Attributes.Count; i++)
                Attributes[i].Pack(data.AsSpan(16 + attrStart + i * attrSize, 20));
            return data;
        }
    }
}
