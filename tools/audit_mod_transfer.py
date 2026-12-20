"""Reproduce the two-channel bundle registry from local original files only.

Install UnityPy to verify original bundles. Pass --source-data and --target-data (Unity *_Data directories) and the two
active catalog JSON paths. Candidates are the source/target/key triples in
the checked-in registry; --candidates accepts a new JSON array for review.
No downloading or installing. The output contains identifiers and digests only.
"""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import re
import struct

REGISTRY = Path(__file__).resolve().parents[1] / "AstralParty-Hub/src-tauri/src/mod_resources/compat_data.json"
ID = re.compile("[0-9a-f]{32}")


def require(value, message):
    if not value:
        raise ValueError(message)


def catalog(path):
    # Offline registry tests and --help do not need UnityPy or the game schema.
    from export_game_catalog import parse_addressable_catalog

    doc = json.loads(path.read_bytes())
    entries = base64.b64decode(doc["m_EntryDataString"], validate=True)
    extra = base64.b64decode(doc["m_ExtraDataString"], validate=True)
    bundles, groups = {}, set()
    for rec in struct.iter_unpack("<7i", entries[4:]):
        name = doc["m_InternalIds"][rec[0]]
        if not name.endswith(".bundle") or rec[4] < 0:
            continue
        i = rec[4]
        require(extra[i] == 7, "unexpected request")
        i += 1
        for _ in range(2):
            i += 1 + extra[i]
        length, = struct.unpack_from("<I", extra, i)
        opt = json.loads(extra[i + 4:i + 4 + length].decode("utf-16le"))
        h = name.replace("\\", "/").split("/")[-1][:-7]
        group = opt["m_BundleName"]
        require(ID.fullmatch(h) and h == opt["m_Hash"] and h not in bundles, h)
        require(re.fullmatch(r"[a-z0-9_]+", group) and group not in groups, group)
        groups.add(group)
        remote = name.startswith("{App.WebServerConfig.Path}")
        bundles[h] = (group, remote, opt.get("m_BundleSize", 0))
    keys, records, buckets = parse_addressable_catalog(doc)

    def dependencies(key):
        todo, seen, found = list(keys.get(key, [])), set(), set()
        while todo:
            i = todo.pop()
            if i in seen:
                continue
            seen.add(i)
            name, dep = records[i]
            if name.endswith(".bundle"):
                found.add(name.replace("\\", "/").split("/")[-1][:-7])
            if dep >= 0:
                todo.extend(buckets[dep])
        return found

    return bundles, dependencies


def original(data, bundles, h):
    group, remote, size = bundles[h]
    path = (data / "com.unity.addressables/AssetBundles" / group / h / "__data"
            if remote else data / "StreamingAssets/aa/StandaloneWindows64" / (h + ".bundle"))
    require(path.resolve().is_relative_to(data.resolve()), "unexpected path")
    require(0 < path.stat().st_size <= 256 * 1024**2, h)
    blob = path.read_bytes()
    require(not size or size == len(blob), "original length " + h)
    return blob


def unpack(blob):
    import UnityPy
    env = UnityPy.load(blob)
    require(len(env.files) == len(env.assets) == 1, "expected one serialized file")
    return next(iter(env.files.values())), next(iter(env.assets))


def mono(data, bundles):
    h, = [h for h, (group, _, _) in bundles.items() if group.endswith("_monoscripts")]
    _, asset = unpack(original(data, bundles, h))
    return asset.name


def signature(blob, group, script):
    """Normalize only the allowed metadata fields. Compare every other byte,
    including serialized type trees, script references, object tables and streams.
    """
    bundle, asset = unpack(blob)
    cab = asset.name
    require(re.fullmatch("CAB-[a-f0-9]{32}", cab), cab)
    ab, = [obj for obj in asset.objects.values() if obj.type.name == "AssetBundle"]
    fields = ab.read_typetree()
    name = group + ".bundle"
    require(fields["m_Name"] == name, "bundle name")
    ext = [ref.path for ref in asset.externals]
    dep = f"archive:/{script}/{script}"
    require(ext and ext[0] == dep and ext.count(dep) == 1, "script reference")
    require(fields["m_Dependencies"].count(script.lower()) == 1, "script dependency")
    data = asset.reader.bytes
    metadata = data[:asset.header.data_offset]
    require(metadata.count(dep.encode()) == 1, "unexpected script layout")
    body = bytearray(data[asset.header.data_offset:])
    payload = ab.get_raw_data()
    canonical = payload.replace(script.lower().encode(), b"s" * len(script))
    canonical = canonical.replace(group.encode(), b"g" * len(group))
    start = ab.byte_start - asset.header.data_offset
    require(start >= 0 and body[start:start+len(payload)] == payload, "object layout")
    body[start:start+len(payload)] = canonical
    digest = hashlib.sha256(metadata.replace(dep.encode(), b"e" * len(dep)))
    digest.update(body)
    streams = {key.removeprefix(cab): hashlib.sha256(obj.bytes).hexdigest()
               for key, obj in bundle.files.items() if key != cab}
    return (digest.hexdigest(), streams), dict(group=group, cab=cab, externals=ext,
                                               sha256=hashlib.sha256(blob).hexdigest())


def prove(candidates, source_data, target_data, source_catalog, target_catalog):
    src, skeys = catalog(source_catalog)
    dst, tkeys = catalog(target_catalog)
    sm, tm = mono(source_data, src), mono(target_data, dst)
    result, known = [], set()
    for item in sorted(candidates, key=lambda x: x["source"]):
        s, t, key = (item[k] for k in ("source", "target", "key"))
        require(s != t and s not in known and t not in known, "ambiguous pair")
        known.update([s, t])
        require(s in skeys(key) and t in tkeys(key), "missing asset key " + key)
        a, left = signature(original(source_data, src, s), src[s][0], sm)
        b, right = signature(original(target_data, dst, t), dst[t][0], tm)
        require(a == b, "unverified layout " + key)
        result.append(dict(source=s, target=t, key=key, steam=left, tap=right))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source-data", "target-data", "source-catalog", "target-catalog"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--candidates", type=Path, default=REGISTRY)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    pairs = json.loads(args.candidates.read_bytes())
    result = prove(pairs, args.source_data, args.target_data, args.source_catalog, args.target_catalog)
    if args.output:
        args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    else:
        require(result == pairs, "registry differs from originals")
    print(f"{len(result)} verified pairs")


if __name__ == "__main__":
    main()
