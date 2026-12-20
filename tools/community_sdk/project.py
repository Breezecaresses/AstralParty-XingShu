"""The single-entry SDK format accepted by both the desktop and in-game installers."""
import hashlib
import json
import re
import stat
import zipfile
from pathlib import Path

MIB = 1024 * 1024
MAX_DOWNLOAD = 32 * MIB
MAX_TOTAL = 96 * MIB
MAX_FILES = 256
ASSETS = set("mp3 ogg wav m4a flac png jpg jpeg webp json txt ini cfg xml bytes ttf otf md".split())
FIELDS = {"id", "name", "version", "author", "description", "category", "apiVersion", "platforms"}
GENERATED = {"file", "assembly", "sha256"}
RESERVED = tuple("xingshu.runtime xingshu.live2d xingshu.spine xingshu.dynamic astralparty. "
                 "assembly-csharp unityengine unity. system. mscorlib. fairygui google. newtonsoft. "
                 "hybridclr dotween unitask easysave3 spine- cinemachine 0harmony bepinex melonloader".split())
DEVICE = re.compile(r"(?i)(?:con|conin\$|conout\$|nul|prn|aux|com[0-9¹²³]|lpt[0-9¹²³])")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def pairs(items):
    result = {}
    for key, value in items:
        require(key not in result, f"plugin.json 的 {key} 出现多次")
        result[key] = value
    return result


def segment(part, *, host_entry=False):
    # Existing sidecars follow IsSafeRelativePath. New packages have stricter names.
    require(part and not part.endswith((".", " "))
            and not DEVICE.fullmatch(part.split(".")[0].rstrip())
            and (host_entry or (not part.startswith((".", " ")) and part.lower() != "__macosx"))
            and not re.search(r'[\\/:<>|?*"\x00-\x1f\x7f-\x9f]', part), f"不支持的目录或文件名 {part!r}")


def register_path(tree, name):
    """Reject file/directory conflicts and inconsistent spelling in ancestor directories."""
    parts = name.split("/")
    for i in range(1, len(parts) + 1):
        prefix = "/".join(parts[:i])
        key = prefix.casefold()
        directory = i < len(parts)
        if key in tree:
            require(directory and tree[key] == (prefix, True), f"路径重复或文件与目录冲突 {name}")
        tree[key] = (prefix, directory)


def manifest(raw, *, packed=False):
    require(len(raw) <= 16384, "plugin.json 不应超过 16 KiB")
    try:
        m = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=pairs)
    except json.JSONDecodeError as exc:
        raise ValueError(f"plugin.json 第 {exc.lineno} 行第 {exc.colno} 列 JSON 无效") from exc
    require(isinstance(m, dict), "plugin.json 顶层应为对象")
    wanted = FIELDS | GENERATED if packed else FIELDS
    require(not wanted - m.keys(), f"plugin.json 缺少 {sorted(wanted - m.keys())}")
    require(not m.keys() - wanted, f"plugin.json 多余字段 {sorted(m.keys() - wanted)}，请核对拼写和自动生成项")
    for field in sorted(wanted - {"apiVersion", "platforms"}):
        v = m[field]
        require(isinstance(v, str) and v and v == v.strip() and v.isprintable(),
                f"plugin.json 的 {field} 须为非空单行文字，首尾不留空格")
    pid = m["id"]
    require(len(pid) <= 64 and re.fullmatch(r"[a-z][a-z0-9_-]*(?:\.[a-z][a-z0-9_-]*)+", pid)
            and not pid.endswith("_") and not pid.startswith(RESERVED),
            "id 请使用小写反向域名，如 com.example.hello，最多 64 个字符，避开系统前缀")
    segment(pid)
    require(re.fullmatch(r"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}", m["version"]),
            "version 请使用三段数字，如 1.0.0")
    require(len(m["name"]) >= 2 and len(m["description"]) >= 4, "名称至少 2 字，说明至少 4 字")
    require(type(m["apiVersion"]) is int and m["apiVersion"] == 1, "当前 SDK 仅支持 apiVersion 1")
    platforms = m["platforms"]
    require(isinstance(platforms, list) and platforms
            and all(p in ("windows", "android") for p in platforms)
            and len(platforms) == len(set(platforms)), "platforms 请填写 windows 或 android，不要重复")
    if packed:
        require(m["assembly"] == assembly(m) and m["file"] == assembly(m) + ".dll",
                "清单中的 file / assembly 与插件 ID、版本不匹配")
        require(re.fullmatch("[0-9a-f]{64}", m["sha256"]), "sha256 需为小写 SHA-256 摘要")
    return m


def assembly(m):
    # Versioned simple names let the runtime distinguish a new build from the live assembly.
    return m["id"] + ".v" + m["version"].replace(".", "_")


def plain(path):
    info = path.lstat()
    require(not stat.S_ISLNK(info.st_mode) and not getattr(info, "st_file_attributes", 0) & 0x400,
            f"请使用普通文件或目录，不能是链接或联接点 {path}")
    return info


class ReplayAssetError(ValueError):
    code = "replay_asset"
    hint = "发行资源中发现疑似对局回放，可能包含账号或观战码。请将回放移到项目根目录的 fixtures/ 或工程外，再重新检查。"

    def __init__(self):
        # Report filenames can contain the replay ID. Keep them out of shared diagnostics.
        super().__init__(self.hint)


def _is_replay_report(report):
    if not isinstance(report, dict) or not isinstance(report.get("meta"), dict):
        return False
    meta = report["meta"]
    players = report.get("players")
    if "replayId" in report and ("watchCode" in meta or isinstance(players, list)):
        return True  # A summary can still contain private player data without detailed steps.
    steps = report.get("steps")
    if not isinstance(steps, list):
        return False
    if "replayId" in report or "watchCode" in meta:
        return True
    if isinstance(players, list) and any(isinstance(p, dict) and ("nick" in p or "pid" in p) for p in players):
        return True
    return any(isinstance(s, dict) and ("actorPid" in s or "targetPid" in s or
                                       ("modeId" in meta and "kind" in s and "round" in s))
               for s in steps)


def check_resource(name: str, data: bytes):
    """Keep local analysis exports out of simulator assets, deployment and publication."""
    if Path(name).suffix.lower() == ".rep":
        raise ReplayAssetError()
    # Inspect the contents even when the user has renamed the original export.
    # Require replay markers, so ordinary config files can use meta and steps.
    # Windows editors may have saved a copy in UTF-16. The normalizer is
    # only a fast probe for ASCII keys. The parser sees the original bytes.
    probe = data.replace(b"\0", b"") if data.startswith((b"\xff\xfe", b"\xfe\xff")) else data
    if not re.match(rb"(?:\xef\xbb\xbf|\xff\xfe|\xfe\xff)?\s*\{", probe):
        return
    if b'"meta"' not in probe or (b'"steps"' not in probe and b'"replayId"' not in probe):
        return
    private = any(key in probe for key in (b'"replayId"', b'"watchCode"', b'"actorPid"', b'"targetPid"'))
    roster = b'"players"' in probe and (b'"nick"' in probe or b'"pid"' in probe)
    if not (private or roster or b'"modeId"' in probe):
        return
    # Apply the same complexity budget as the viewer before allocating nested objects.
    if len(data) > 16 * MIB or sum(data.count(c) for c in (b"{", b"[", b",")) > 1_000_000:
        if private or roster:
            raise ReplayAssetError()
        return
    try:
        document = json.loads(data)
    except (ValueError, RecursionError):
        # A truncated export is still private. Do not echo its contents.
        if private or roster:
            raise ReplayAssetError() from None
        return
    if _is_replay_report(document) or _is_replay_report(document.get("report")):
        raise ReplayAssetError()


def asset(name):
    parts = name.split("/")
    require(3 <= len(parts) <= 4 and parts[1] == "assets", f"资源只允许放在 assets 或其一级子目录下 {name}")
    for part in parts:
        segment(part)
    require(len(name.encode("utf-8")) <= 200, f"资源路径超过 200 字节 {name}")
    if Path(name).suffix.lower() == ".rep":
        raise ReplayAssetError()
    require(Path(name).suffix[1:].lower() in ASSETS, f"工坊不支持该资源格式 {name}")


def _project_files(project, *, include_assets):
    """Use the same opt-in tree for entry recovery and for compiler inputs."""
    seen = {}

    def visit(folder, kind):
        for item in sorted(folder.iterdir()):
            if kind == "root" and not include_assets and item.name.lower() == "assets":
                continue
            if kind == "root" and item.name.lower() in ("src", "assets"):
                require(item.name == item.name.lower(), f"目录名请使用小写 {item.name.lower()}/")
            if kind == "root" and item.name not in ("src", "assets") and item.suffix.lower() != ".cs":
                continue
            info = plain(item)
            rel = item.relative_to(project).as_posix()
            if stat.S_ISDIR(info.st_mode):
                if kind == "root":
                    require(item.name in ("src", "assets"), f"不能用 .cs 作为目录名 {rel}")
                if kind == "assets":
                    require(folder == project / "assets", f"资源子目录过深 {rel}")
                yield from visit(item, item.name if kind == "root" else kind)
                continue
            require(stat.S_ISREG(info.st_mode), f"仅支持普通文件 {rel}")
            register_path(seen, rel)
            if kind != "assets":
                require(item.suffix.lower() == ".cs", f"src 内只放 C# 文件，素材请放 assets/，发现 {rel}")
            yield item, rel, info, kind == "assets"
    yield from visit(project, "root")


def source_files(project):
    return (row[0] for row in _project_files(project, include_assets=False))


def inputs(project):
    """Snapshot only author-owned source and explicit assets. Do not follow links."""
    require(stat.S_ISDIR(plain(project).st_mode), f"找不到项目目录 {project}")
    config = project / "plugin.json"
    require(stat.S_ISREG(plain(config).st_mode) and config.stat().st_size <= 16384, "请检查 plugin.json")
    m = manifest(config.read_bytes())
    sources, resources = [], {}
    total = 0
    for item, rel, info, is_asset in _project_files(project, include_assets=True):
        if not is_asset:
            sources.append(item)
            continue
        asset(m["id"] + "/" + rel)
        total += info.st_size
        require(len(resources) + 3 <= MAX_FILES and info.st_size <= 48 * MIB and total <= MAX_TOTAL,
                "资源文件过多或超过游戏内解包上限")
        data = item.read_bytes()
        check_resource(rel, data)
        resources[rel] = data
    from .visual_project import check_sync
    check_sync(project, sources)
    require(sources, f"{project} 缺少 .cs 源文件，请先运行 new")
    return m, sources, resources


def write_package(dest, m, dll, resources):
    for name, data in resources.items():
        check_resource(name, data)
    packed = dict(m, assembly=assembly(m), file=assembly(m) + ".dll", sha256=sha(dll))
    files = {packed["file"]: dll, "plugin.json": json.dumps(packed, ensure_ascii=False, indent=2, sort_keys=True).encode()}
    files.update(resources)
    with zipfile.ZipFile(dest, "x", allowZip64=False) as archive:
        for name, data in files.items():
            entry = zipfile.ZipInfo(m["id"] + "/" + name)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)


def inspect_package(path):
    require(path.stat().st_size <= MAX_DOWNLOAD, "ZIP 超过工坊直接上传上限 32 MiB")
    with zipfile.ZipFile(path) as z:
        entries = z.infolist()
        require(2 <= len(entries) <= MAX_FILES, "ZIP 应有入口和清单，总计不超过 256 项")
        require(sum(i.file_size for i in entries) <= MAX_TOTAL, "解压总大小超过 96 MiB")
        seen, roots = {}, set()
        for i in entries:
            parts = i.filename.split("/")
            require(i.orig_filename == i.filename and len(parts) >= 2 and not i.is_dir()
                    and i.filename.casefold() not in seen, f"路径重复或格式不合法 {i.filename}")
            require(i.compress_type in (zipfile.ZIP_DEFLATED, zipfile.ZIP_STORED) and not i.flag_bits & 1
                    and stat.S_IFMT(i.external_attr >> 16) in (0, stat.S_IFREG),
                    f"仅支持普通 ZIP 文件条目 {i.filename}")
            require(i.file_size <= 48 * MIB, f"文件过大 {i.filename}")
            for part in parts:
                segment(part)
            roots.add(parts[0])
            register_path(seen, i.filename)
        require(len(roots) == 1, "ZIP 需要一个以插件 ID 命名的顶层文件夹")
        prefix = roots.pop() + "/"
        config = prefix + "plugin.json"
        require(config in z.namelist() and z.getinfo(config).file_size <= 16384, f"缺少有效的 {config}")
        m = manifest(z.read(config), packed=True)
        require(prefix == m["id"] + "/", "顶层目录和插件 ID 不一致")
        target = prefix + m["file"]
        require(target in z.namelist() and z.getinfo(target).file_size <= 16 * MIB, "入口 DLL 缺失或超过 16 MiB 上限")
        for i in entries:
            if i.filename not in (target, config):
                asset(i.filename)
                check_resource(i.filename, z.read(i))
        dll = z.read(target)
        require(dll.startswith(b"MZ") and sha(dll) == m["sha256"], "DLL 文件头或 SHA-256 与清单不符")
        # Each entry was fully read above and zipfile verified its CRC on read.
        return m, dll
