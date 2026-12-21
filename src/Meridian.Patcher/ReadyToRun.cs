using System.Buffers.Binary;

namespace Meridian.Patcher;

/// <summary>
/// From 0.14.9 the game ships ReadyToRun assemblies: IL plus code compiled ahead of time (flagged
/// IL_LIBRARY instead of ILONLY). Cecil refuses to write them as they are ("Writing mixed-mode
/// assemblies is not supported"), and code compiled ahead can carry a small game method copied into
/// its callers, so a Harmony hook on that method never runs from them. Before 0.14.9 everything was
/// compiled at run time, where Harmony prevents that. The patcher writes the game assemblies it
/// touches as plain IL again (see GamePatcher); the runtime then compiles them as before, and only
/// the game's start is a little slower.
/// </summary>
public static class ReadyToRun
{
    private const uint IlLibrary = 0x4;

    /// <summary>Whether the file at <paramref name="path"/> carries ReadyToRun code.</summary>
    public static bool IsOn(string path) => IsOn(File.ReadAllBytes(path));

    /// <summary>Whether the PE image carries ReadyToRun code.</summary>
    public static bool IsOn(byte[] data) => Header(data) is { } h && h.On;

    private readonly record struct Cli(int Offset, bool On);

    /// <summary>Finds the CLI header (COR20) of a PE file; null if it has none.</summary>
    private static Cli? Header(byte[] b)
    {
        if (b.Length < 0x40 || b[0] != 'M' || b[1] != 'Z')
            return null;
        int pe = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(0x3c));
        if (pe <= 0 || pe + 24 > b.Length)
            return null;
        int sections = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(pe + 6));
        int optSize = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(pe + 20));
        int opt = pe + 24;
        bool pe32Plus = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(opt)) == 0x20b;
        int dir = opt + (pe32Plus ? 112 : 96) + 14 * 8; // data directory 14: CLR runtime header
        uint rva = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(dir));
        if (rva == 0)
            return null;

        int table = opt + optSize;
        for (int i = 0; i < sections; i++)
        {
            int s = table + i * 40;
            uint vsize = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s + 8));
            uint va = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s + 12));
            uint rawSize = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s + 16));
            uint raw = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s + 20));
            if (rva < va || rva >= va + Math.Max(vsize, rawSize))
                continue;
            int o = (int)(rva - va + raw);
            if (o + 72 > b.Length)
                return null;
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 16));
            uint native = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 64));
            return new Cli(o, native != 0 || (flags & IlLibrary) != 0);
        }
        return null;
    }
}
