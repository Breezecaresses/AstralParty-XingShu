"""Read the CLI reference tables used by the SDK. No IL, native code or assembly loading."""
from dataclasses import dataclass
import re
import struct

from .project import require


def _check(condition):
    require(condition, "不支持的托管引用元数据")


def _number(data, offset, fmt="I"):
    _check(0 <= offset <= len(data) - struct.calcsize("<" + fmt))
    return struct.unpack_from("<" + fmt, data, offset)[0]


def _streams(image):
    """CLI header and optimized metadata streams, bounded by the containing PE section."""
    _check(len(image) <= 48 << 20 and image[:2] == b"MZ")
    pe = _number(image, 60)
    _check(image[pe:pe+4] == b"PE\0\0")
    count, size = _number(image, pe+6, "H"), _number(image, pe+20, "H")
    start = pe+24
    dirs = {0x10b: 96, 0x20b: 112}.get(_number(image, start, "H"))
    _check(dirs and 0 < count <= 96 and size >= dirs+120 and start+size+count*40 <= len(image))

    def locate(rva, length):
        _check(rva and length)
        for pos in range(start+size, start+size+count*40, 40):
            address, raw, offset = struct.unpack_from("<III", image, pos+12)
            if 0 <= rva-address <= raw-length and offset+raw <= len(image):
                return offset + rva-address
        raise ValueError("找不到托管元数据段")

    cli = locate(_number(image, start+dirs+112), 72)
    length = _number(image, cli+12)
    root = locate(_number(image, cli+8), length)
    _check(image[root:root+4] == b"BSJB" and length >= 20)
    cursor = root+16+_number(image, root+12)
    _check(root+16 <= cursor <= root+length-4)
    count = _number(image, cursor+2, "H")
    _check(1 <= count <= 32)
    cursor += 4
    streams = {}
    for _ in range(count):
        _check(cursor+8 < root+length)
        offset, size = struct.unpack_from("<II", image, cursor)
        end = image.find(b"\0", cursor+8, min(cursor+40, root+length))
        _check(end >= 0 and offset+size <= length)
        name = image[cursor+8:end]
        _check(name not in streams)
        streams[name] = (root+offset, size)
        cursor = (end+4) & ~3
    _check({b"#~", b"#Strings", b"#Blob"} <= streams.keys())
    return streams


def _tables(counts, heaps):
    """ECMA-335 II.22–24. Only the layouts through AssemblyRef are needed."""
    def index(*tables, bits=0):
        return "I" if max(counts[n] for n in tables) >= 1 << (16-bits) else "H"

    s, g, b = ("I" if heaps & flag else "H" for flag in (1, 2, 4))
    type_ref = index(2, 1, 27, bits=2)
    has_attribute = index(6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27,
                          32, 35, 38, 39, 40, 42, 44, 43, bits=5)
    method = index(6, 10, bits=1)
    return (
        "H"+s+g*3, index(0, 26, 35, 1, bits=2)+s*2,
        "I"+s*2+type_ref+index(4)+index(6), index(4), "H"+s+b, index(6),
        "IHH"+s+b+index(8), index(8), "HH"+s, index(2)+type_ref,
        index(2, 1, 26, 6, 27, bits=3)+s+b, "H"+index(4, 8, 23, bits=2)+b,
        has_attribute+index(6, 10, bits=3)+b, index(4, 8, bits=1)+b,
        "H"+index(2, 6, 32, bits=2)+b, "HI"+index(2), "I"+index(4), b,
        index(2)+index(20), index(20), "H"+s+type_ref, index(2)+index(23), index(23),
        "H"+s+b, "H"+index(6)+index(20, 23, bits=1), index(2)+method*2, s, b,
        "H"+index(4, 6, bits=1)+s+index(26), "I"+index(4), "II", "I",
        "IHHHHI"+b+s*2, "I", "III", "HHHHI"+b+s*2+b,
    )


def _compressed(data, pos):
    _check(pos < len(data))
    first = data[pos]
    if first < 128:
        return first, pos+1
    width = 2 if first < 192 else 4
    _check(first < 224 and pos+width <= len(data))
    value = int.from_bytes(data[pos:pos+width], "big") & (0x3fff if width == 2 else 0x1fffffff)
    _check(value >= (128 if width == 2 else 16384))
    return value, pos+width


@dataclass(frozen=True)
class Type:
    assembly: str
    name: str
    value: bool = False
    array: bool = False


@dataclass(frozen=True)
class Call:
    owner: Type
    name: str
    static: bool
    result: Type
    args: tuple


_PRIMITIVES = {1: "void", 2: "bool", 3: "char", 4: "sbyte", 5: "byte", 6: "short", 7: "ushort",
               8: "int", 9: "uint", 10: "long", 11: "ulong", 12: "float", 13: "double",
               14: "string", 28: "object"}


def signature(data, references):
    """Decode a simple MethodRef. Reject byref, generic, vararg, modified and unsafe signatures."""
    _check(3 <= len(data) <= 256 and data[0] in (0, 32) and data[1] <= 12)
    pos = 2

    def read_type(allow_void):
        nonlocal pos
        _check(pos < len(data))
        array = data[pos] == 29
        pos += int(array)
        _check(pos < len(data))
        tag = data[pos]
        pos += 1
        if tag in _PRIMITIVES:
            _check(tag != 1 or (allow_void and not array))
            return Type("", _PRIMITIVES[tag], array=array)
        _check(tag in (17, 18))
        coded, pos = _compressed(data, pos)
        _check(coded & 3 == 1 and coded >> 2 in references)
        target = references[coded >> 2]
        return Type(target.assembly, target.name, tag == 17, array)

    result = read_type(True)
    args = tuple(read_type(False) for _ in range(data[1]))
    _check(pos == len(data))
    return data[0] == 0, result, args


class Metadata:
    """A read-only view over an already selected managed image."""
    def __init__(self, data, expected):
        self.data = data
        streams = _streams(data)
        self.strings, self.blobs = streams[b"#Strings"], streams[b"#Blob"]
        root, length = streams[b"#~"]
        _check(length >= 24 and not data[root+6] & 0xf8)
        valid = _number(data, root+8, "Q")
        counts = [0]*64
        pos = root+24
        for i in range(64):
            if valid & (1 << i):
                counts[i] = _number(data, pos)
                pos += 4
        _check(counts[32] == 1 and counts[35] <= 1024 and counts[1] <= 65536 and
               counts[10] <= 200000 and counts[2] <= 100000 and counts[4] <= 200000)
        self.tables = []
        for i, fmt in enumerate(_tables(counts, data[root+6])):
            layout = struct.Struct("<"+fmt)
            end = pos+counts[i]*layout.size
            _check(end <= root+length)
            self.tables.append((layout, pos, end))
            pos = end
        self.name = self.string(next(self.rows(32))[7])
        _check(self.name == expected)

    def rows(self, table):
        layout, start, end = self.tables[table]
        return layout.iter_unpack(memoryview(self.data)[start:end])

    def string(self, index):
        start, length = self.strings
        _check(0 <= index < length)
        end = self.data.find(b"\0", start+index, start+min(length, index+512))
        _check(end >= 0)
        return self.data[start+index:end].decode("utf-8")

    def blob(self, index):
        start, length = self.blobs
        _check(0 <= index < length)
        size, pos = _compressed(self.data, start+index)
        _check(size <= 1024 and pos+size <= start+length)
        return self.data[pos:pos+size]

    def public_types(self):
        for flags, name, ns, *_ in self.rows(2):
            if flags & 7 == 1:
                yield self.string(ns)+"."+self.string(name)

    def references(self, modules):
        """Only non-nested Unity types with unambiguous assembly identities."""
        assemblies = {}
        for i, row in enumerate(self.rows(35), 1):
            name = self.string(row[6])
            if name not in modules and name != "UnityEngine.CoreModule":
                continue
            _check(name not in assemblies.values())
            version = (int(name == "UnityEngine.UI"), 0, 0, 0)
            _check(row[:4] == version and not row[4] and not self.blob(row[5]) and not self.string(row[7]))
            assemblies[i] = name
        refs = {}
        for i, (scope, name, ns) in enumerate(self.rows(1), 1):
            if scope & 3 == 2 and scope >> 2 in assemblies:
                namespace, simple = self.string(ns), self.string(name)
                if (re.fullmatch(r"UnityEngine(?:\.[A-Za-z_][A-Za-z0-9_]*){0,6}", namespace)
                        and re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{0,80}", simple)):
                    refs[i] = Type(assemblies[scope >> 2], namespace+"."+simple)
        return refs

    def field_types(self, refs):
        """Read only FieldSig type tags. No field names, initializers or contents."""
        for _, _, blob in self.rows(4):
            try:
                data = self.blob(blob)
                if 3 <= len(data) <= 7 and data[0] == 6 and data[1] in (17, 18, 29):
                    # The type encoding is identical to a zero-argument method's return type.
                    _, typ, _ = signature(b"\0\0"+data[1:], refs)
                    if typ.assembly:
                        yield typ
            except ValueError:
                continue

    def calls(self, modules, refs=None):
        if refs is None:
            refs = self.references(modules)
        for parent, name, blob in self.rows(10):
            if parent & 7 != 1 or parent >> 3 not in refs:
                continue
            owner = refs[parent >> 3]
            if owner.assembly not in modules:
                continue
            member = self.string(name)
            if not re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{0,80}", member):
                continue
            try:
                parsed = signature(self.blob(blob), refs)
            except ValueError:
                continue
            yield Call(owner, member, *parsed)
