"""Reader/writer for Godot's sparse PCK index (assets/assets.sparsepck in an Android export).

A sparse pack (PCK format v3/v4 with the PACK_SPARSE_BUNDLE flag) holds only the directory: each
file's data is a separate APK asset at assets/<path>, opened by Godot as res://<path> with
FileAccess::SKIP_PACK, and the size recorded here is the size Godot reads (FileAccessPack::get_length).
See core/io/file_access_pack.cpp (PackedSourcePCK::try_open_pack, FileAccessPack::FileAccessPack)
in godotengine/godot 4.7-stable. So every added or changed asset needs an entry with its size.
"""

import hashlib
import struct

MAGIC = b"GDPC"
PACK_DIR_ENCRYPTED = 1
PACK_REL_FILEBASE = 2
PACK_SPARSE_BUNDLE = 4


class Entry:
    def __init__(self, path, offset, size, md5, flags):
        self.path, self.offset, self.size, self.md5, self.flags = path, offset, size, md5, flags


class SparsePck:
    def __init__(self, data):
        if data[:4] != MAGIC:
            raise ValueError("not a PCK file")
        (self.version, self.major, self.minor, self.patch, self.flags, self.file_base,
         dir_offset) = struct.unpack_from("<IIIIIQQ", data, 4)
        if self.version not in (3, 4):
            raise ValueError("unsupported PCK version %d" % self.version)
        if not self.flags & PACK_SPARSE_BUNDLE:
            raise ValueError("not a sparse PCK")
        if self.flags & PACK_DIR_ENCRYPTED:
            raise ValueError("encrypted PCK directories are not supported")
        self.header = data[:dir_offset]  # includes the reserved block
        pos = dir_offset
        count = struct.unpack_from("<I", data, pos)[0]
        pos += 4
        self.entries = []
        for _ in range(count):
            n = struct.unpack_from("<I", data, pos)[0]
            pos += 4
            path = data[pos:pos + n].rstrip(b"\0").decode("utf-8")
            pos += n
            offset, size = struct.unpack_from("<QQ", data, pos)
            pos += 16
            md5 = data[pos:pos + 16]
            pos += 16
            flags = struct.unpack_from("<I", data, pos)[0]
            pos += 4
            self.entries.append(Entry(path, offset, size, md5, flags))
        self.trailer = data[pos:]

    def find(self, path):
        for e in self.entries:
            if e.path == path:
                return e
        return None

    def put(self, path, content):
        """Adds or updates the entry for res://<path> to describe <content>."""
        md5 = hashlib.md5(content).digest()
        e = self.find(path)
        if e is None:
            self.entries.append(Entry(path, 0, len(content), md5, 0))
        else:
            e.size, e.md5 = len(content), md5

    def build(self):
        out = [self.header, struct.pack("<I", len(self.entries))]
        for e in self.entries:
            raw = e.path.encode("utf-8")
            raw += b"\0" * (-len(raw) % 4)  # Godot pads names to 4 bytes (no terminator when already aligned)
            out.append(struct.pack("<I", len(raw)) + raw + struct.pack("<QQ", e.offset, e.size) + e.md5 + struct.pack("<I", e.flags))
        out.append(self.trailer)
        return b"".join(out)
