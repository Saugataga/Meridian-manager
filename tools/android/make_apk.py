"""Builds the Meridian Android APK from the game's original APK (run with `python -I`).

  make_apk.py build  --apk IN.apk --out OUT-unsigned.apk --package-suffix .meridian --label "..."
                     --asset publish/SandboxCultivation.dll=patched.dll --asset ...
  make_apk.py verify --apk FINAL.apk --package NAME

build:
  * replaces / adds assets (paths relative to assets/.godot/mono/publish/<arch>/ when they start
    with "publish/", otherwise relative to the APK root),
  * updates assets/assets.sparsepck (Godot reads files through this index: sizes must match) and
    the .dotnet-publish-manifest (SHA-512, base64) for every changed or added publish file,
  * renames the package and sets an inline app label in the binary AndroidManifest.xml,
  * drops the old v1 signature files and writes a new, unsigned, unaligned zip in which every
    untouched entry keeps its original compressed bytes and compression method.
Then zipalign and apksigner finish the job (see make-apk.ps1).
"""

import argparse
import base64
import hashlib
import os
import re
import struct
import sys
import zlib

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import axml  # noqa: E402
import sparsepck  # noqa: E402

LFH = 0x04034B50
CDH = 0x02014B50
EOCD = 0x06054B50
SIGNATURE_FILE = re.compile(r"^META-INF/([^/]+\.(SF|RSA|DSA|EC)|MANIFEST\.MF)$", re.I)
PACK = "assets/assets.sparsepck"
MANIFEST = "AndroidManifest.xml"


# --- zip, raw ------------------------------------------------------------------------------------

class ZipEntry:
    def __init__(self, name, method, flags, time, date, crc, csize, usize, raw, attr_ext=0, made_by=20):
        self.name, self.method, self.flags, self.time, self.date = name, method, flags, time, date
        self.crc, self.csize, self.usize, self.raw = crc, csize, usize, raw
        self.attr_ext, self.made_by = attr_ext, made_by

    def data(self):
        if self.method == 0:
            return self.raw
        if self.method == 8:
            return zlib.decompress(self.raw, -15)
        raise ValueError("unsupported compression %d for %s" % (self.method, self.name))

    def replace(self, content):
        """New content, same compression method as before."""
        self.usize = len(content)
        self.crc = zlib.crc32(content) & 0xFFFFFFFF
        if self.method == 8:
            c = zlib.compressobj(9, zlib.DEFLATED, -15)
            self.raw = c.compress(content) + c.flush()
        else:
            self.raw = content
        self.csize = len(self.raw)


def read_zip(path):
    with open(path, "rb") as f:
        buf = f.read()
    end = buf.rfind(struct.pack("<I", EOCD))
    if end < 0:
        raise ValueError("no end of central directory")
    _, _, _, _, count, cd_size, cd_off, _ = struct.unpack_from("<IHHHHIIH", buf, end)
    entries, pos = [], cd_off
    for _ in range(count):
        (sig, made_by, _need, flags, method, time, date, crc, csize, usize, nlen, xlen, clen,
         _disk, _iattr, eattr, lho) = struct.unpack_from("<IHHHHHHIIIHHHHHII", buf, pos)
        if sig != CDH:
            raise ValueError("bad central directory")
        name = buf[pos + 46:pos + 46 + nlen].decode("utf-8" if flags & 0x800 else "cp437")
        pos += 46 + nlen + xlen + clen
        lnlen, lxlen = struct.unpack_from("<HH", buf, lho + 26)
        start = lho + 30 + lnlen + lxlen
        entries.append(ZipEntry(name, method, flags, time, date, crc, csize, usize, buf[start:start + csize], eattr, made_by))
    return entries


def write_zip(path, entries):
    with open(path, "wb") as f:
        central = []
        for e in entries:
            name = e.name.encode("utf-8")
            flags = (e.flags & ~0x0008) | 0x0800  # sizes in the local header, UTF-8 names
            offset = f.tell()
            f.write(struct.pack("<IHHHHHIIIHH", LFH, 20, flags, e.method, e.time, e.date, e.crc, e.csize, e.usize, len(name), 0))
            f.write(name)
            f.write(e.raw)
            central.append(struct.pack("<IHHHHHHIIIHHHHHII", CDH, e.made_by, 20, flags, e.method, e.time, e.date,
                                       e.crc, e.csize, e.usize, len(name), 0, 0, 0, 0, e.attr_ext, offset) + name)
        cd_off = f.tell()
        for c in central:
            f.write(c)
        cd_size = f.tell() - cd_off
        f.write(struct.pack("<IHHHHIIH", EOCD, 0, 0, len(entries), len(entries), cd_size, cd_off, 0))


# --- build ---------------------------------------------------------------------------------------

def publish_dir(entries):
    for e in entries:
        m = re.match(r"^(assets/\.godot/mono/publish/[^/]+)/\.dotnet-publish-manifest$", e.name)
        if m:
            return m.group(1)
    raise ValueError("no assets/.godot/mono/publish/<arch>/.dotnet-publish-manifest in this APK")


def rename_manifest(data, suffix, label):
    doc = axml.Axml(data)
    old = None
    for name, el, _ in doc.elements():
        if name == "manifest":
            for a in el.attributes:
                if doc.attr_name(a) == "package":
                    old = doc.attr_value(a)
    if not old:
        raise ValueError("manifest has no package attribute")
    new = old + suffix
    changes = []

    # Component class names (activity, service, provider, receiver, application...) keep pointing at
    # the classes in classes.dex, which still live under their original Java packages, so they are
    # never renamed. Everything that must be unique per installed app is.
    class_attrs = {"name", "targetActivity", "appComponentFactory", "backupAgent", "manageSpaceActivity", "parentActivityName"}
    permission_elements = {"permission", "permission-group", "permission-tree", "uses-permission", "uses-permission-sdk-23"}
    for name, el, _ in doc.elements():
        for a in el.attributes:
            an, v = doc.attr_name(a), doc.attr_value(a)
            if v is None:
                continue
            if name == "manifest" and an == "package":
                doc.set_string(a, new)
                changes.append("manifest package: %s -> %s" % (v, new))
            elif an in class_attrs and name not in permission_elements:
                if v.startswith("."):
                    raise ValueError("relative class name %s on <%s>: expand it before renaming" % (v, name))
                continue
            elif v == old or v.startswith(old + "."):
                nv = new + v[len(old):]
                doc.set_string(a, nv)
                changes.append("<%s %s>: %s -> %s" % (name, an, v, nv))
            elif an == "authorities" and old in v:
                nv = ";".join(new + p[len(old):] if p.startswith(old) else p for p in v.split(";"))
                doc.set_string(a, nv)
                changes.append("<%s %s>: %s -> %s" % (name, an, v, nv))
        if name == "application" and label:
            for a in el.attributes:
                if doc.attr_name(a) == "label":
                    before = doc.attr_value(a) or ("@0x%08x" % a.vdata)
                    doc.set_string(a, label)
                    changes.append("<application label>: %s -> %r (inline string)" % (before, label))
    return doc.build(), old, new, changes


def build(args):
    entries = read_zip(args.apk)
    by_name = {e.name: e for e in entries}
    pub = publish_dir(entries)
    template = by_name[pub + "/SandboxCultivation.dll"]  # compression and timestamp for added files

    kept = [e for e in entries if not SIGNATURE_FILE.match(e.name)]
    print("Removed old signature files: %s" % ", ".join(e.name for e in entries if SIGNATURE_FILE.match(e.name)))

    pack = sparsepck.SparsePck(by_name[PACK].data())
    manifest_name = pub + "/.dotnet-publish-manifest"
    publish_lines = by_name[manifest_name].data().decode("utf-8").splitlines()
    publish_index = {line.split("\t", 1)[0]: i for i, line in enumerate(publish_lines)}

    for spec in args.asset:
        target, source = spec.split("=", 1)
        content = open(source, "rb").read()
        if target.startswith("publish/"):
            rel = target[len("publish/"):]
            name = pub + "/" + rel
            line = "%s\t%s" % (rel, base64.b64encode(hashlib.sha512(content).digest()).decode())
            if rel in publish_index:
                publish_lines[publish_index[rel]] = line
            else:
                publish_index[rel] = len(publish_lines)
                publish_lines.append(line)
        else:
            name = target
        if not name.startswith("assets/"):
            raise ValueError("only assets can be added: %s" % name)
        if name in by_name:
            by_name[name].replace(content)
            print("Replaced %s (%d bytes)" % (name, len(content)))
        else:
            e = ZipEntry(name, template.method, 0, template.time, template.date, 0, 0, 0, b"", 0, template.made_by)
            e.replace(content)
            kept.append(e)
            by_name[name] = e
            print("Added    %s (%d bytes)" % (name, len(content)))
        pack.put(name[len("assets/"):], content)

    manifest_bytes = ("\n".join(publish_lines) + "\n").encode("utf-8")
    by_name[manifest_name].replace(manifest_bytes)
    pack.put(manifest_name[len("assets/"):], manifest_bytes)
    print("Updated  %s (%d lines)" % (manifest_name, len(publish_lines)))

    by_name[PACK].replace(pack.build())
    print("Updated  %s (%d entries)" % (PACK, len(pack.entries)))

    data, old, new, changes = rename_manifest(by_name[MANIFEST].data(), args.package_suffix, args.label)
    by_name[MANIFEST].replace(data)
    for c in changes:
        print("Manifest " + c)

    write_zip(args.out, kept)
    print("Wrote %s (%d entries)" % (args.out, len(kept)))


# --- verify --------------------------------------------------------------------------------------

def verify(args):
    entries = read_zip(args.apk)
    by_name = {e.name: e for e in entries}
    ok = True

    for e in entries:
        if zlib.crc32(e.data()) & 0xFFFFFFFF != e.crc:
            print("CRC MISMATCH %s" % e.name)
            ok = False

    doc = axml.Axml(by_name[MANIFEST].data())
    for name, el, _ in doc.elements():
        for a in el.attributes:
            an, v = doc.attr_name(a), doc.attr_value(a)
            if (name == "manifest" and an == "package") or an == "authorities" or (name == "application" and an == "label"):
                print("Manifest <%s %s> = %s" % (name, an, v))
                if name == "manifest" and an == "package" and v != args.package:
                    print("  expected %s" % args.package)
                    ok = False

    pub = publish_dir(entries)
    pack = sparsepck.SparsePck(by_name[PACK].data())
    pack_by_path = {p.path: p for p in pack.entries}
    lines = by_name[pub + "/.dotnet-publish-manifest"].data().decode("utf-8").splitlines()
    bad = 0
    for line in lines:
        rel, digest = line.split("\t")
        e = by_name.get(pub + "/" + rel)
        if e is None or base64.b64encode(hashlib.sha512(e.data()).digest()).decode() != digest:
            print("PUBLISH MANIFEST MISMATCH %s" % rel)
            bad += 1
    print("Publish manifest: %d lines, %d mismatches" % (len(lines), bad))
    ok &= bad == 0

    bad = 0
    for p in pack.entries:
        e = by_name.get("assets/" + p.path)
        if e is None or e.usize != p.size or hashlib.md5(e.data()).digest() != p.md5:
            print("PACK INDEX MISMATCH %s" % p.path)
            bad += 1
    missing = [e.name for e in entries if e.name.startswith(pub + "/") and e.name[len("assets/"):] not in pack_by_path]
    for m in missing:
        print("NOT IN PACK INDEX %s" % m)
    print("Sparse pack: %d entries, %d mismatches, %d publish files missing from it" % (len(pack.entries), bad, len(missing)))
    ok &= bad == 0 and not missing

    print("Publish folder (%s), Meridian files:" % pub)
    for e in entries:
        if e.name.startswith(pub + "/") and ("Meridian" in e.name or "Harmony" in e.name or "HeavenDefier" in e.name or e.name.endswith("SandboxCultivation.dll")):
            print("  %-70s %9d  %s" % (e.name[len(pub) + 1:], e.usize, "stored" if e.method == 0 else "deflated"))
    print("VERIFY " + ("OK" if ok else "FAILED"))
    return 0 if ok else 1


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("build")
    b.add_argument("--apk", required=True)
    b.add_argument("--out", required=True)
    b.add_argument("--package-suffix", default=".meridian")
    b.add_argument("--label", default="")
    b.add_argument("--asset", action="append", default=[])
    v = sub.add_parser("verify")
    v.add_argument("--apk", required=True)
    v.add_argument("--package", required=True)
    args = ap.parse_args()
    if args.cmd == "build":
        build(args)
        return 0
    return verify(args)


if __name__ == "__main__":
    sys.exit(main())
