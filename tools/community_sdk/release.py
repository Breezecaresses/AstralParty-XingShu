"""Read-only publication checks and isolated, reversible local builds."""
import json
import re
import stat
import struct
import tempfile
import zipfile
import zlib
from pathlib import Path

from .project import MAX_DOWNLOAD, check_resource, inspect_package, plain, require, sha
from .workspace import publish

VERSION = "1.4.0"
SAMPLE_ID = "com.example.hello"
TEMPLATES = {
    "reminder": "地图提醒",
    "events": "回合事件",
    "assets": "资源读取",
    "settings": "设置页面",
    "migration": "配置迁移",
    "legacy": "旧入口迁移",
}


def file_list(package, m):
    prefix = m["id"] + "/"
    with zipfile.ZipFile(package) as archive:
        return {name[len(prefix):]: sha(archive.read(name)) for name in archive.namelist()}


def release_path(project, m):
    return project / "dist" / (m["id"] + "-" + m["version"] + ".zip")


def _same_deflate_stream(compressed, expected):
    """ZipFile.read can ignore extra bytes after an otherwise valid stream."""
    decoder = zlib.decompressobj(-zlib.MAX_WBITS)
    data = decoder.decompress(compressed, len(expected) + 1)
    return decoder.eof and not decoder.unused_data and data == expected


def release_candidate(rebuilt, existing):
    """Keep immutable release bytes when only the DEFLATE encoder differs.

    The caller must stage and inspect the returned file, then match the original
    archive to that verified snapshot again before publishing or reporting.
    """
    if not existing.exists():
        return rebuilt
    plain(existing.parent)
    info = plain(existing)
    require(stat.S_ISREG(info.st_mode) and info.st_size <= MAX_DOWNLOAD, "已有发行包类型或大小异常")
    with existing.open("rb") as stream:
        original = stream.read(MAX_DOWNLOAD + 1)
    require(len(original) <= MAX_DOWNLOAD, "已有发行包过大")
    if original == rebuilt.read_bytes():
        return rebuilt
    snapshot = rebuilt.with_name("existing-release.zip")
    with snapshot.open("xb") as stream:
        stream.write(original)
    inspect_package(snapshot)
    # Only compressed lengths, member offsets and the deflated data can vary.
    # Reject extra metadata, reordered entries, trailing data and non-SDK layouts.
    fields = ("filename", "date_time", "compress_type", "create_system", "create_version",
              "extract_version", "reserved", "volume", "flag_bits", "internal_attr", "external_attr",
              "file_size", "CRC", "extra", "comment")
    with zipfile.ZipFile(rebuilt) as fresh, zipfile.ZipFile(snapshot) as old:
        if fresh.namelist() != old.namelist() or old.comment:
            return rebuilt
        delta = end = 0
        for a, b in zip(fresh.infolist(), old.infolist()):
            if b.header_offset != a.header_offset + delta or any(getattr(a, k) != getattr(b, k) for k in fields):
                return rebuilt
            # ZipFile reads metadata from the central directory. Confirm the
            # corresponding local header, including the actual compressed size.
            header = b.FileHeader()
            if not original.startswith(header, b.header_offset):
                return rebuilt
            start = b.header_offset + len(header)
            end = start + b.compress_size
            if not _same_deflate_stream(memoryview(original)[start:end], fresh.read(a)):
                return rebuilt
            delta += b.compress_size - a.compress_size
        # SDK archives have a single disk, no ZIP64 records and no comment.
        footer = struct.Struct("<4s4H2LH")
        count = len(old.infolist())
        directory_size = len(original) - footer.size - end
        if (len(original) != rebuilt.stat().st_size + delta or directory_size < 0 or
                not original.endswith(footer.pack(b"PK\x05\x06", 0, 0, count, count, directory_size, end, 0))):
            return rebuilt
    return snapshot


def submission_warnings(m):
    """Fields that can be valid in a local manifest but need attention on the submission form."""
    issues = []
    if m["id"] == SAMPLE_ID:
        issues.append("请将示例 ID 换为独立插件 ID，再生成工程和发行包")
    if m["author"].casefold() == "community":
        issues.append("请将默认署名换为作者名")
    for key, limit in (("name", 80), ("author", 40), ("description", 600)):
        if len(m[key].encode("utf-16-le")) // 2 > limit:
            issues.append(f"{key} 超过投稿栏 {limit} 字符限制，请准备精简版")
    return issues


def preflight(project, m, sources, assets, refs, previous=None, compiled=None):
    """Only share relative resource names, manifest identity and known reference names."""
    for name, data in assets.items():
        check_resource(name, data)
    issues, changes = submission_warnings(m), {}
    package = release_path(project, m)
    result = {
        "sdk": VERSION, "api": m["apiVersion"], "id": m["id"], "version": m["version"],
        "platforms": m["platforms"], "sources": len(sources),
        "resources": {name: len(blob) for name, blob in assets.items()},
        "references": [p.name for p in refs], "changes": changes,
        "checks": {"project": "pass", "archive": "untested", "compile": "untested",
                   "trialInstall": "untested", "inGame": "untested"},
        "submission": {"category": "optimization", "tags": "星枢插件",
                       "targetInfo": "xingshu/plugins/" + m["id"] + "/",
                       "creator": "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/creator?source=sdk&pluginId=" + m["id"]},
        "warnings": issues,
    }
    if previous:
        older, _ = inspect_package(previous)
        require(older["id"] == m["id"], "上一版 ZIP 的 ID 不匹配")
        if tuple(map(int, older["version"].split("."))) >= tuple(map(int, m["version"].split("."))):
            issues.append("版本号应高于上个发行版")
        before = {k: v for k, v in file_list(previous, older).items() if k.startswith("assets/")}
        now = {k: sha(v) for k, v in assets.items()}
        changes.update(previous=older["version"], added=sorted(now.keys() - before.keys()),
                       removed=sorted(before.keys() - now.keys()),
                       modified=sorted(k for k in before.keys() & now.keys() if before[k] != now[k]),
                       fields=sorted(k for k in m if older[k] != m[k]))
    if compiled:
        result["checks"].update(compile="pass", trialInstall="pass")
    if package.exists():
        plain(package.parent)
        plain(package)
        packed, _ = inspect_package(package)
        require(all(packed[key] == value for key, value in m.items()), "发行包清单已过期，请重新 pack")
        files = file_list(package, m)
        require({k: v for k, v in files.items() if k.startswith("assets/")} ==
                {k: sha(v) for k, v in assets.items()}, "发行包资源已过期，请重新 pack")
        result["archive"] = {"bytes": package.stat().st_size, "sha256": sha(package.read_bytes())}
        result["checks"]["archive"] = "pass"
        if compiled:
            require(result["archive"]["sha256"] == sha(compiled.read_bytes()),
                    "当前源码重新生成的 ZIP 与发行包不一致，请检查版本和编译环境")
        elif any(p.stat().st_mtime_ns > package.stat().st_mtime_ns for p in sources):
            issues.append("源码比发行包新，请用 preflight --compile 复核")
    else:
        issues.append("缺少当前版本的正式 ZIP，请执行 pack")
    return result


def display(report, as_json=False):
    if as_json:
        print(json.dumps(report, ensure_ascii=False, indent=2))
        return
    print(f"星枢 SDK {VERSION} · {report['id']}  {report['version']} · API {report['api']}")
    print("声明平台", ", ".join(report["platforms"]), "· 投稿时请确认实际测试的渠道与游戏版本")
    if report.get("referenceNotice"):
        print(report["referenceNotice"])
    if report.get("referenceSource") and report["referenceSource"] != "自动":
        print("引用来源", report["referenceSource"])
    if report.get("sdkUiContracts"):
        print("SDK 提供设置页和常用 Unity UI 编译声明。")
    if report.get("sdkUnityContracts"):
        print("本次补齐的手写接口" if report["checks"]["compile"] == "pass" else "预计用到的手写接口",
              "、".join(report["sdkUnityContracts"]))
    print("编译引用", ", ".join(report["references"]) or "基础模式（需 Windows .NET Framework 4）")
    print(f"源码 {report['sources']} 个，资源 {len(report['resources'])} 个")
    for path, size in report["resources"].items():
        print(f"  {path}  {size} B")
    if "archive" in report:
        print("ZIP", report["archive"]["bytes"], "B · SHA-256", report["archive"]["sha256"])
        if "rebuiltSha256" in report["archive"]:
            print("压缩结果不同，逐文件核对一致。已验证并保留原发行包。")
    if report["changes"]:
        for key, label in zip(("previous", "added", "removed", "modified", "fields"),
                              ("上一版", "新增资源", "删除资源", "修改资源", "清单变化")):
            value = report["changes"][key]
            print(label, value if isinstance(value, str) else ", ".join(value) or "无")
    for key, label in zip(("project", "archive", "compile", "trialInstall", "inGame"),
                          ("项目结构", "ZIP 清单与资源", "发行编译", "临时试装", "游戏实测")):
        print(label, "通过" if report["checks"][key] == "pass" else "未验证")
    for issue in report["warnings"]:
        print("注意 ·", issue)
    info = report["submission"]
    print("投稿 · 优化 Mod ·", info["tags"], "·", info["targetInfo"])
    print(info["creator"])


def verify_preview(preview, snapshot):
    """Validate all names and lengths before reading; never descend through a junction."""
    message = "开发预览有本地改动，已保留文件，未切换"
    expected = {}
    folders = {preview}
    with zipfile.ZipFile(snapshot) as archive:
        for info in archive.infolist():
            path = preview / info.filename
            expected[info.filename] = info
            while path.parent != preview:
                folders.add(path.parent)
                path = path.parent
        pending = [preview]
        while pending:
            folder = pending.pop()
            require(stat.S_ISDIR(plain(folder).st_mode), message)
            for child in folder.iterdir():
                info = plain(child)
                if stat.S_ISDIR(info.st_mode):
                    require(child in folders, message)
                    pending.append(child)
                else:
                    entry = expected.pop(child.relative_to(preview).as_posix(), None)
                    require(entry and stat.S_ISREG(info.st_mode) and info.st_size == entry.file_size
                            and sha(child.read_bytes()) == sha(archive.read(entry)), message)
        require(not expected, message)


def dev_snapshot(project, m, package=None):
    """Immutable previews. Only the small selector is replaced. Never touch the game."""
    base = project / "dist" / "dev"
    for folder in (base.parent, base):
        folder.mkdir(exist_ok=True)
        plain(folder)
    state = base / "active.json"
    old = {}
    if state.exists() or state.is_symlink():
        plain(state)
        old = json.loads(state.read_text(encoding="utf-8"))
        require(isinstance(old, dict) and old.get("id") == m["id"], "开发目录中的插件 ID 已改变，请保留旧目录后重新开始")
        require(isinstance(old.get("current"), str) and re.fullmatch("[0-9a-f]{64}", old["current"]),
                "当前开发预览记录损坏，已保留文件，未切换")
    digest = sha(package.read_bytes()) if package else old.get("previous")
    require(isinstance(digest, str) and re.fullmatch("[0-9a-f]{64}", digest), "没有可恢复的开发包")
    dest = base / digest
    if package:
        publish(package, dest / "preview.zip")
    plain(dest)
    snapshot = dest / "preview.zip"
    plain(snapshot)
    packed, _ = inspect_package(snapshot)
    require(packed["id"] == m["id"] and sha(snapshot.read_bytes()) == digest, "开发快照已变化，请重新生成")
    # Only the strict SDK layout is accepted. Restore never executes plugin code.
    preview = dest / "plugins"
    if not preview.exists() and not preview.is_symlink():
        with tempfile.TemporaryDirectory(dir=dest) as tmp:
            tree = Path(tmp) / "plugins"
            with zipfile.ZipFile(snapshot) as archive:
                for name in archive.namelist():
                    out = tree / name
                    out.parent.mkdir(parents=True, exist_ok=True)
                    out.write_bytes(archive.read(name))
            tree.rename(preview)
    verify_preview(preview, snapshot)
    if digest != old.get("current"):
        with tempfile.TemporaryDirectory(dir=base) as tmp:
            new = Path(tmp) / "active.json"
            new.write_text(json.dumps({"id": m["id"], "current": digest, "previous": old.get("current")}), encoding="utf-8")
            new.replace(state)
    print(f"本地开发预览 {packed['version']} · {preview / packed['id']}\n仅切换本地预览，未安装到游戏。")
    return preview
