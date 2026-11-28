"""Minimal reader/writer for Android binary XML (AXML), as used by AndroidManifest.xml in an APK.

Only what Meridian's APK builder needs: read the string pool and elements, change attribute
values, append strings, and write the file back. Chunks it does not understand are kept as-is.
"""

import struct

RES_STRING_POOL_TYPE = 0x0001
RES_XML_TYPE = 0x0003
RES_XML_START_NAMESPACE_TYPE = 0x0100
RES_XML_END_NAMESPACE_TYPE = 0x0101
RES_XML_START_ELEMENT_TYPE = 0x0102
RES_XML_END_ELEMENT_TYPE = 0x0103
RES_XML_RESOURCE_MAP_TYPE = 0x0180

UTF8_FLAG = 0x100
TYPE_REFERENCE = 0x01
TYPE_STRING = 0x03
NO_INDEX = 0xFFFFFFFF


class StringPool:
    def __init__(self, data):
        (self.type, self.header_size, self.size, count, style_count, self.flags,
         strings_start, styles_start) = struct.unpack_from("<HHIIIIII", data, 0)
        if style_count:
            raise ValueError("styled strings in the manifest string pool are not supported")
        self.utf8 = bool(self.flags & UTF8_FLAG)
        self.extra_header = data[28:self.header_size]
        offsets = struct.unpack_from("<%dI" % count, data, self.header_size)
        self.strings = [self._read(data, strings_start + o) for o in offsets]

    def _read(self, data, pos):
        if self.utf8:
            _, pos = _len8(data, pos)          # length in UTF-16 units
            n, pos = _len8(data, pos)          # length in bytes
            return data[pos:pos + n].decode("utf-8")
        n, pos = _len16(data, pos)
        return data[pos:pos + 2 * n].decode("utf-16-le")

    def add(self, s):
        """Appends a string (existing indices, including the resource-map ones, stay valid)."""
        self.strings.append(s)
        return len(self.strings) - 1

    def build(self):
        blobs, offsets, pos = [], [], 0
        for s in self.strings:
            if self.utf8:
                raw = s.encode("utf-8")
                b = _enc_len8(len(s.encode("utf-16-le")) // 2) + _enc_len8(len(raw)) + raw + b"\0"
            else:
                raw = s.encode("utf-16-le")
                b = _enc_len16(len(raw) // 2) + raw + b"\0\0"
            offsets.append(pos)
            blobs.append(b)
            pos += len(b)
        body = b"".join(blobs)
        body += b"\0" * (-len(body) % 4)
        header_size = 28 + len(self.extra_header)
        strings_start = header_size + 4 * len(self.strings)
        size = strings_start + len(body)
        header = struct.pack("<HHIIIIII", RES_STRING_POOL_TYPE, header_size, size, len(self.strings), 0,
                             self.flags & ~1, strings_start, 0)  # no longer sorted
        return header + self.extra_header + struct.pack("<%dI" % len(offsets), *offsets) + body


def _len8(data, pos):
    n = data[pos]
    if n & 0x80:
        return ((n & 0x7F) << 8) | data[pos + 1], pos + 2
    return n, pos + 1


def _len16(data, pos):
    n = struct.unpack_from("<H", data, pos)[0]
    if n & 0x8000:
        return ((n & 0x7FFF) << 16) | struct.unpack_from("<H", data, pos + 2)[0], pos + 4
    return n, pos + 2


def _enc_len8(n):
    if n > 0x7F:
        if n > 0x7FFF:
            raise ValueError("string too long")
        return bytes([0x80 | (n >> 8), n & 0xFF])
    return bytes([n])


def _enc_len16(n):
    if n > 0x7FFF:
        return struct.pack("<HH", 0x8000 | (n >> 16), n & 0xFFFF)
    return struct.pack("<H", n)


class Attribute:
    def __init__(self, data, pos):
        self.ns, self.name, self.raw, self.vsize, self.res0, self.vtype, self.vdata = struct.unpack_from("<IIIHBBI", data, pos)

    def pack(self):
        return struct.pack("<IIIHBBI", self.ns, self.name, self.raw, self.vsize, self.res0, self.vtype, self.vdata)


class Element:
    """A start-element chunk; attributes can be edited in place (their count never changes)."""

    def __init__(self, data):
        self.data = bytearray(data)
        (self.line, self.comment, self.ns, self.name, self.attr_start, self.attr_size,
         count, self.id_index, self.class_index, self.style_index) = struct.unpack_from("<IIIIHHHHHH", data, 8)
        base = 16 + self.attr_start
        self.attributes = [Attribute(data, base + i * self.attr_size) for i in range(count)]

    def pack(self):
        base = 16 + self.attr_start
        for i, a in enumerate(self.attributes):
            self.data[base + i * self.attr_size: base + i * self.attr_size + 20] = a.pack()
        return bytes(self.data)


class Axml:
    def __init__(self, data):
        typ, hsize, size = struct.unpack_from("<HHI", data, 0)
        if typ != RES_XML_TYPE:
            raise ValueError("not a binary XML file")
        self.header = data[:hsize]
        self.chunks = []   # list of [type, bytes or object]
        pos = hsize
        while pos < size:
            ctype, chsize, csize = struct.unpack_from("<HHI", data, pos)
            chunk = data[pos:pos + csize]
            if ctype == RES_STRING_POOL_TYPE and not hasattr(self, "pool"):
                self.pool = StringPool(chunk)
                self.chunks.append([ctype, self.pool])
            elif ctype == RES_XML_START_ELEMENT_TYPE:
                self.chunks.append([ctype, Element(chunk)])
            else:
                self.chunks.append([ctype, chunk])
            pos += csize

    def elements(self):
        """Yields (element name, Element, parent element names) in document order."""
        stack = []
        for ctype, c in self.chunks:
            if ctype == RES_XML_START_ELEMENT_TYPE:
                yield self.pool.strings[c.name], c, list(stack)
                stack.append(self.pool.strings[c.name])
            elif ctype == RES_XML_END_ELEMENT_TYPE:
                stack.pop()

    def string(self, index):
        return None if index == NO_INDEX else self.pool.strings[index]

    def attr_name(self, a):
        return self.pool.strings[a.name]

    def attr_value(self, a):
        """The attribute's string value, or None if it is not a string (references, ints, ...)."""
        if a.vtype == TYPE_STRING:
            return self.pool.strings[a.vdata]
        if a.raw != NO_INDEX:
            return self.pool.strings[a.raw]
        return None

    def set_string(self, a, value):
        """Makes the attribute an inline string (replacing a resource reference if it was one)."""
        try:
            idx = self.pool.strings.index(value, self._first_free())
        except ValueError:
            idx = self.pool.add(value)
        a.raw = idx
        a.vsize = 8
        a.res0 = 0
        a.vtype = TYPE_STRING
        a.vdata = idx

    def _first_free(self):
        # Strings mapped to attribute resource ids (resource map) must not be reused as values.
        for ctype, c in self.chunks:
            if ctype == RES_XML_RESOURCE_MAP_TYPE:
                return (len(c) - 8) // 4
        return 0

    def build(self):
        out = []
        for ctype, c in self.chunks:
            if ctype == RES_STRING_POOL_TYPE and c is self.pool:
                out.append(c.build())
            elif ctype == RES_XML_START_ELEMENT_TYPE:
                out.append(c.pack())
            else:
                out.append(c)
        body = b"".join(out)
        hsize = struct.unpack_from("<H", self.header, 2)[0]
        return struct.pack("<HHI", RES_XML_TYPE, hsize, hsize + len(body)) + self.header[8:] + body

    def dump(self):
        lines = []
        for name, el, parents in self.elements():
            attrs = []
            for a in el.attributes:
                v = self.attr_value(a)
                if v is None:
                    v = "@0x%08x" % a.vdata if a.vtype == TYPE_REFERENCE else "(type 0x%02x) 0x%x" % (a.vtype, a.vdata)
                attrs.append("%s=%r" % (self.attr_name(a), v))
            lines.append("  " * len(parents) + "<%s %s>" % (name, " ".join(attrs)))
        return "\n".join(lines)
