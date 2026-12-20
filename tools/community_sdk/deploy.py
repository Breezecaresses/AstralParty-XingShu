"""Opt-in deployment of a locally compiled project, outside both workshop channels."""
from contextlib import contextmanager, nullcontext
import ctypes
import json
import os
from pathlib import Path
import re
import stat
import tempfile
from typing import NamedTuple
import uuid
import zipfile

from .project import (MAX_TOTAL, MIB, RESERVED, asset, check_resource, inspect_package, manifest, pairs, plain,
                      register_path, require, segment, sha)

EXES = ("AstralParty_CN.exe", "AstralParty_INT.exe", "AstralParty.exe", "吉星派对.exe")
OWNER = ".xingshu-sdk-deploy.json"
DISABLED = ".xingshu-disabled"
WORKSHOP = (".xingshu-desktop-owner.json", ".xingshu-plugin-meta.json")
RECORD_LIMIT = 128 * 1024
ENGINE_MARK = "disabled-by-xingshu-engine"


class _ProcessBlocked(ValueError):
    """Safe to expose even in the machine-readable diagnostics."""
    code = "game_process"

    def __init__(self, hint):
        super().__init__(hint)
        self.hint = hint


class _WorkshopLockError(ValueError):
    """Distinguish a concurrent writer from an inaccessible lock without printing paths."""
    def __init__(self, winerror):
        if winerror in (32, 33):  # ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
            self.code = "workshop_busy"
            self.hint = "工坊锁正被占用，未部署。其他安装或恢复操作尚未完成，请稍后重试。"
        else:
            self.code = "workshop_lock_unavailable"
            self.hint = "无法取得工坊锁，未部署。请检查游戏目录的写入权限。"
        super().__init__(self.hint)


def _present(path):
    try:
        plain(path)
        return True
    except FileNotFoundError:
        return False


def _read(path, limit):
    info = plain(path)
    require(stat.S_ISREG(info.st_mode) and info.st_size <= limit and info.st_nlink == 1,
            f"拒绝超限、硬链接或非常规文件 {path.name}")
    return path.read_bytes()


def _json(path, limit=RECORD_LIMIT, *, object_pairs_hook=pairs):
    def reject_constant(value):
        raise ValueError("JSON 数字无效")
    try:
        result = json.loads(_read(path, limit).decode("utf-8-sig"), object_pairs_hook=object_pairs_hook,
                            parse_constant=reject_constant)
    except (ValueError, RecursionError) as exc:
        raise ValueError(f"无法核对 {path.parent.name}/{path.name}，请检查文件格式和来源。{exc}") from exc
    require(isinstance(result, dict), f"{path.name} 记录损坏")
    return result


def _directory(path):
    path = path.absolute()
    require(".." not in path.parts and not path.drive.startswith("\\\\"), "请选择本机绝对目录，避免 .. 和网络路径")
    for p in (*reversed(path.parents), path):
        require(stat.S_ISDIR(plain(p).st_mode), "目录无效")
    # Normalize 8.3 aliases before the project/game containment and ownership checks.
    return path.resolve(strict=True)


def _check_id(pid):
    require(isinstance(pid, str) and len(pid) <= 64
            and not pid.endswith("_") and not pid.startswith(RESERVED)
            and re.fullmatch(r"[a-z][a-z0-9_-]*(?:\.[a-z][a-z0-9_-]*)+", pid), "插件 ID 无效")
    segment(pid)


def read_restore_id(project: Path) -> str:
    """Undo may be needed mid-edit. Only trust the ID, never paths or file lists from source."""
    pid = _json(_directory(project) / "plugin.json", 16384).get("id")
    _check_id(pid)
    return pid


def _layout(game, pid):
    _check_id(pid)
    root = _directory(game)
    require(any(_present(root / exe) and (root / exe).is_file() for exe in EXES),
            "请指定 AstralParty_CN.exe、AstralParty_INT.exe、AstralParty.exe 或吉星派对.exe 所在目录")
    plugins = _directory(root / "xingshu/plugins")
    target = plugins / pid
    state = plugins.parent / ".sdk-deploy" / pid
    for d in (state.parent, state, root / ".xingshu-mods", plugins / ".xingshu-transactions", target):
        if _present(d):
            require(d.is_dir(), f"{d.name} 应为普通目录")
    return target, state


def _receipt_phase(root, pid):
    folder = root / ".xingshu-mods/workshop-receipts"
    if not _present(folder):
        return None
    for p in folder.iterdir():
        if p.suffix.lower() != ".json":
            continue
        row = _json(p, 4 * MIB)
        if row.get("installKind") != "plugin_mod" or row.get("phase") == "restored":
            continue
        files = row.get("files")
        require(isinstance(files, list) and files, "请先检查桌面工坊安装记录")
        for entry in files:
            require(isinstance(entry, dict) and isinstance(entry.get("target"), str), "桌面插件记录不完整")
            if entry["target"].replace("\\", "/").lower().startswith(f"xingshu/plugins/{pid}/"):
                return row.get("phase") or "unknown"
    return None


def _sidecar(folder):
    """Same first-nonempty precedence as XingShuPluginMetadata.TryReadSidecar."""
    def host_pairs(items):
        # Host metadata uses OrdinalIgnoreCase, including for duplicate checks.
        # Keep SDK manifests, owner records and desktop receipts case-sensitive.
        return pairs((name.lower(), value) for name, value in items)

    meta = {}
    for name in ("plugin.json", "mod.json", WORKSHOP[1]):
        if not _present(folder / name):
            continue
        row = _json(folder / name, object_pairs_hook=host_pairs)
        for field in ("id", "file", "activeDll", "assembly", "version", "previousFile", "workshopModId"):
            value = row.get(field.lower())
            if isinstance(value, str) and value.strip() and (field != "workshopModId" or name == WORKSHOP[1]):
                meta.setdefault("file" if field == "activeDll" else field, value.strip())
    return meta


def _entry(folder, relative):
    if not relative or not relative.lower().endswith(".dll"):
        return None
    parts = relative.replace("\\", "/").split("/")
    path = folder
    for part in parts:
        # A manifest can declare a DLL in hotpatches/. Check parents before accessing any child.
        segment(part, host_entry=True)
        path /= part
        _present(path)
    return path


def _loose(folder):
    return (p for p in folder.iterdir() if p.suffix.lower() == ".dll"
            and not p.name.lower().startswith(RESERVED) and stat.S_ISREG(plain(p).st_mode))


def _is_engine_marker(path):
    info = plain(path)
    return (stat.S_ISREG(info.st_mode) and info.st_size <= 1024
            and _read(path, 1024).decode("utf-8-sig", "replace").startswith(ENGINE_MARK))


def _check_disabled_owner(data, meta):
    if len(data) <= 1024:
        lines = data.decode("utf-8-sig", "replace").splitlines()
        identity = meta.get("workshopModId") or meta.get("id")
        if len(lines) > 1 and lines[0] == ENGINE_MARK and lines[1] and identity:
            require(lines[1].casefold() == identity.casefold(), "停用记录属于其他插件，请核对后再操作")


def _disk_disabled(folder, meta, entries):
    marker = folder / DISABLED
    if _present(marker) and marker.is_file():
        if marker.stat().st_size <= 1024:
            _check_disabled_owner(_read(marker, 1024), meta)
        return True
    # Current and previous entries accept legacy flags. Orphan flags must be host-authored.
    for dll in (*entries, _entry(folder, meta.get("file")), _entry(folder, meta.get("previousFile"))):
        if dll:
            flag = dll.with_name(dll.name + ".disabled")
            if _present(flag) and flag.is_file():
                return True
    for parent in (folder, folder / "hotpatches"):
        if _present(parent) and parent.is_dir():
            for flag in parent.iterdir():
                if flag.name.lower().endswith(".dll.disabled") and _is_engine_marker(flag):
                    return True
    return False


def deployment_status(game: Path, pid: str) -> dict:
    """Report source and entry presence separately. No DLL loads or full asset hashing on polls."""
    target, state = _layout(game, pid)
    exists = _present(target)
    phase = _receipt_phase(game, pid)
    workshop = phase is not None or any(_present(target / name) for name in WORKSHOP)
    result = {"id": pid, "state": "workshop" if workshop else "missing", "version": None,
              "disabled": phase == "disabled", "integrity": "offline" if phase == "disabled" else "missing"}
    if (_present(game / ".xingshu-mods/workshop-plugin-recovery.json")
            or _present(target.parent / ".xingshu-transactions" / pid)
            or (not exists and _present(state / "pending"))):
        return dict(result, state="recovery", integrity="pending", disabled=None)
    if not exists:
        return result
    if _present(target / OWNER):
        try:
            require(not workshop, "安装来源冲突")
            _, meta = _sdk_record(target, pid)
        except (ValueError, FileNotFoundError):
            return dict(result, state="unknown", integrity="invalid", disabled=None)
        result["state"] = "sdk"
    else:
        if not workshop:
            result["state"] = "manual"
        meta = _sidecar(target)
    if meta.get("id", pid).casefold() != pid.casefold():
        return dict(result, integrity="invalid", disabled=None)
    try:
        declared = _entry(target, meta.get("file"))
        present = declared and declared.is_file()
        entries = [declared] if present else list(_loose(target))
        if phase != "disabled":
            result["disabled"] = _disk_disabled(target, meta, entries)
            if meta.get("file") and not declared:
                return dict(result, integrity="invalid")
            if present or (not declared and entries):
                result["integrity"] = "present"
    except ValueError:
        return dict(result, integrity="invalid", disabled=None)
    result["version"] = meta.get("version")
    return result


def _running():
    # Toolhelp returns Unicode image names, including 吉星派对.exe on non-Chinese Windows.
    from ctypes import wintypes as w

    class Entry(ctypes.Structure):
        _fields_ = [("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD),
                    ("heap", ctypes.c_size_t), ("module", w.DWORD), ("threads", w.DWORD),
                    ("parent", w.DWORD), ("priority", w.LONG), ("flags", w.DWORD), ("name", w.WCHAR * 260)]

    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.CreateToolhelp32Snapshot.restype = w.HANDLE
    handle = api.CreateToolhelp32Snapshot(2, 0)
    if handle in (None, ctypes.c_void_p(-1).value):
        raise ctypes.WinError(ctypes.get_last_error())
    handle = w.HANDLE(handle)
    names = {x.lower() for x in EXES} | {"astral-mod-manager.exe", "astral-updater.exe"}
    try:
        entry = Entry()
        entry.size = ctypes.sizeof(entry)
        if not api.Process32FirstW(handle, ctypes.byref(entry)):
            raise ctypes.WinError(ctypes.get_last_error())
        while True:
            if entry.name.lower() in names:
                return True
            if not api.Process32NextW(handle, ctypes.byref(entry)):
                if ctypes.get_last_error() != 18:  # ERROR_NO_MORE_FILES
                    raise ctypes.WinError(ctypes.get_last_error())
                return False
    finally:
        api.CloseHandle(handle)


def _blocked():
    if os.name != "nt":
        return "只支持在 Windows 部署"
    try:
        return "请先关闭游戏和正在更新的模组管理器" if _running() else None
    except (OSError, AttributeError):
        return "无法确认游戏是否已退出，未部署"


@contextmanager
def _lock(game):
    # Same non-truncating, exclusive handle as workshop::operation_lock.
    folder = game / ".xingshu-mods"
    folder.mkdir(exist_ok=True)
    plain(folder)
    path = folder / "operation.lock"
    if _present(path):
        require(path.is_file() and path.stat().st_nlink == 1, "工坊锁文件异常")
    from ctypes import wintypes as w
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.CreateFileW.restype = w.HANDLE
    handle = api.CreateFileW(str(path), 0x40000000, 0, None, 4, 0x00200000, None)
    if handle in (None, ctypes.c_void_p(-1).value):
        raise _WorkshopLockError(ctypes.get_last_error())
    try:
        yield
    finally:
        api.CloseHandle(w.HANDLE(handle))


def _managed(data):
    # build_zip already verifies .NET metadata and the entry class. Also check the
    # CLR directory on disk when restoring without loading or compiling anything.
    def uint(offset, size=4):
        return int.from_bytes(data[offset:offset+size], "little")
    pe = uint(60)
    opt = pe + 24
    directory = {0x10b: 96, 0x20b: 112}.get(uint(opt, 2), 0)
    clr = opt + directory + 14 * 8
    require(data[:2] == b"MZ" and data[pe:pe+4] == b"PE\0\0" and directory and clr + 8 <= len(data)
            and uint(pe + 20, 2) >= directory + 15 * 8 and uint(pe + 22, 2) & 0x2000
            and uint(opt + directory - 4) >= 15 and uint(clr) and uint(clr + 4) >= 72,
            "入口不是托管插件 DLL")


def _payload(package, expected):
    plain(package)
    row, dll = inspect_package(package)
    _managed(dll)
    require(all(row[k] == v for k, v in expected.items()), "编译产物与项目清单不一致")
    prefix = row["id"] + "/"
    # Never extract paths from a second ZIP open without checking them. The
    # staging directory may be on a different volume from the build directory.
    files = {}
    with zipfile.ZipFile(package) as z:
        require(sum(p.file_size for p in z.infolist()) <= MAX_TOTAL, "部署资源超限")
        for item in z.infolist():
            path = item.filename.removeprefix(prefix)
            require(item.filename == prefix + path and path not in files, "部署包路径异常")
            if path not in ("plugin.json", row["file"]):
                asset(item.filename)
            files[path] = z.read(item)
            if path not in ("plugin.json", row["file"]):
                check_resource(path, files[path])
    require(files.get(row["file"]) == dll and manifest(files.get("plugin.json", b""), packed=True) == row,
            "部署包在检查时被修改")
    return row, files


def _token(value):
    require(isinstance(value, str) and re.fullmatch("[a-f0-9]{32}", value), "备份标识无效")
    return value


def _asset_directories(files):
    # asset() only permits assets/<file> and assets/<folder>/<file>.
    parents = set()
    for name in files:
        if name.startswith("assets/"):
            parents.add("assets")
            parents.add(name.rsplit("/", 1)[0])
    return parents


def _marker(folder, owner):
    plain(folder)
    require(_present(folder / OWNER), "目标已由手动安装或工坊管理，请勿覆盖")
    marker = _json(folder / OWNER, RECORD_LIMIT)
    require(marker.keys() - {"sharedDirectories"} == {"owner", "key", "previous", "files"},
            "SDK 部署记录不完整，已保留原目录")
    require(isinstance(marker["owner"], str) and re.fullmatch("[a-f0-9]{64}", marker["owner"]), "SDK 归属无效")
    if owner is not None:
        require(marker["owner"] == owner, "部署来自其他项目，请使用原项目恢复")
    _token(marker.get("key"))
    if marker.get("previous") is not None:
        require(_token(marker["previous"]) != marker["key"], "备份记录循环引用")
    hashes = marker["files"]
    require(isinstance(hashes, dict) and "plugin.json" in hashes, "部署记录不完整")
    # Older deployments have no shared-directory field. These names are only
    # membership hints, never paths to read, create or trust from the marker.
    shared = marker.get("sharedDirectories", [])
    require(isinstance(shared, list) and all(isinstance(name, str) for name in shared)
            and len(shared) == len(set(shared)) and set(shared) <= _asset_directories(hashes),
            "部署记录中的共享目录无效，请核对备份")
    for name in shared:
        if name != "assets":
            segment(name.removeprefix("assets/"))
    return marker


def _sdk_record(folder, pid, owner=None):
    marker = _marker(folder, owner)
    raw = _read(folder / "plugin.json", 16384)
    row = manifest(raw, packed=True)
    require(row["id"] == pid and "windows" in row["platforms"], "已安装插件 ID 或平台不一致")
    hashes = marker["files"]
    require(row["file"] in hashes, "部署记录不完整")
    require(hashes["plugin.json"] == sha(raw) and hashes[row["file"]] == row["sha256"],
            "已安装清单与 SDK 部署记录不符")
    return marker, row


class _Snapshot(NamedTuple):
    record: dict
    meta: dict
    files: dict
    extras: dict
    directories: list


def _inventory(folder, pid, owner):
    """Keep regular user files and empty directories separate from the SDK-owned payload."""
    marker, row = _sdk_record(folder, pid, owner)
    hashes = marker["files"]
    # Windows resolves both marker names case-insensitively. Keep a single
    # spelling for the ownership check and for renaming a legacy flag on upgrade.
    flags = {DISABLED, row["file"] + ".disabled"}
    files, extras = {}, {}
    directories = set()
    total = 0
    pending = [folder]
    while pending:
        parent = pending.pop()
        for path in parent.iterdir():
            rel = path.relative_to(folder).as_posix()
            if rel == OWNER:
                continue
            info = plain(path)
            if rel.lower() in flags:
                rel = rel.lower()
                require(rel not in extras, "同一停用标志存在多个大小写版本，请先核对并备份")
            if rel != DISABLED:
                # Leading dots are valid for user preferences but reserved markers still belong
                # to the installers. The stricter package naming rules remain in asset().
                require(not path.name.lower().startswith(".xingshu-"), f"发现保留标志 {rel}，请检查安装来源")
                try:
                    segment(path.name.removeprefix("."))
                except ValueError as exc:
                    raise ValueError(f"不支持用户路径 {rel}，请先备份并移出插件目录") from exc
            if stat.S_ISDIR(info.st_mode):
                require(rel != DISABLED and not rel.lower().endswith(".dll.disabled"), "停用记录应为文件")
                require(len(path.relative_to(folder).parts) <= 16 and len(directories) < 2048,
                        "插件子目录过深或过多，请先归档部分目录")
                directories.add(rel)
                pending.append(path)
                continue
            total += info.st_size
            require(total <= 2 * MAX_TOTAL and len(files) + len(extras) < 2048, "请先归档较大的插件用户文件")
            data = _read(path, MAX_TOTAL)
            if rel in hashes:
                if rel not in (row["file"], "plugin.json"):
                    asset(pid + "/" + rel)
                require(sha(data) == hashes[rel], f"已部署文件有本地修改，未覆盖 {rel}")
                files[rel] = data
            else:
                if rel == DISABLED:
                    _check_disabled_owner(data, row)
                legacy = rel.lower().endswith(".dll.disabled")
                require(rel.lower() != "mod.json" and not rel.lower().endswith((".dll", ".module", ".exe"))
                        and (not legacy or rel == row["file"] + ".disabled"
                             or (parent in (folder, folder / "hotpatches") and _is_engine_marker(path))),
                        f"发现其他入口或停用标志 {rel}，请核实来源并先备份移出")
                extras[rel] = data
    require(files.keys() == hashes.keys() and sha(files[row["file"]]) == row["sha256"], "部署内容已缺失或变更")
    _managed(files[row["file"]])
    # Only retain directories observed and checked on disk. A formerly empty
    # user directory can contain a bundled resource for just one revision.
    directories -= _asset_directories(files) - set(marker.get("sharedDirectories", []))
    return _Snapshot(marker, row, files, extras, sorted(directories))


def _disabled(extras):
    return DISABLED in extras or any(path.lower().endswith(".dll.disabled") for path in extras)


def _check_owner(game, target, pid):
    require(not _present(game / ".xingshu-mods/workshop-plugin-recovery.json")
            and not _present(target.parent / ".xingshu-transactions" / pid), "请先从原工坊恢复中断的安装")
    require(not any(_present(target / name) for name in WORKSHOP) and _receipt_phase(game, pid) is None,
            "该插件由工坊管理，不能混用安装渠道")
    require(all(p.name.lower() != pid or p.name == pid for p in target.parent.iterdir()),
            "已有不同大小写的同名插件")


def _check_candidates(target, pid):
    """Mirror the host's candidate selection without loading any assemblies."""
    collision = re.compile(re.escape(pid) + r"(?:\.v[0-9]+_[0-9]+_[0-9]+)?\.dll", re.I).fullmatch
    for p in target.parent.iterdir():
        require(not collision(p.name), f"检测到同名独立 DLL {p.name}，请先移出")
        if p == target or p.name.startswith(".") or not stat.S_ISDIR(p.lstat().st_mode):
            continue
        plain(p)
        meta = _sidecar(p)
        require(meta.get("id", "").lower() != pid, f"{p.name} 插件目录已使用同一 ID")
        declared = _entry(p, meta.get("file"))
        if declared and declared.is_file() and not declared.name.lower().startswith(RESERVED):
            entries = [declared]
        else:
            # Missing/undeclared entry: the engine scans direct child DLLs in this folder.
            entries = _loose(p)
        for dll in entries:
            require(not collision(dll.name) and not collision(meta.get("assembly", "") + ".dll"),
                    f"检测到同 ID 候选入口 {p.name}/{dll.name}，请核实后移出旧版")


def _hashes(files):
    return {k: sha(v) for k, v in files.items()}


def _history(target, state, pid, owner, restore):
    pending = state / "pending"
    old = _inventory(target, pid, owner) if _present(target) else None
    interrupted = _inventory(pending, pid, owner) if _present(pending) else None
    if old and interrupted:
        # _publish must archive pending before reusing the slot. Neither the active
        # version nor a prior archive may already own the same destination.
        pending_key = interrupted.record["key"]
        require(pending_key != old.record["key"] and not _present(state / pending_key),
                "中断记录与现有备份标识冲突，请保留并核对 pending 和对应备份后重新预览")
    previous = None
    head = old or interrupted
    chain = []
    if head:
        # Follow only the active history. Restoring leaves archived branches
        # behind, and a pending swap can hold the first link instead of its key.
        seen = {head.record["key"]}
        key = head.record["previous"]
        while key is not None:
            require(key not in seen, "备份记录循环引用，已停止操作，请核对恢复链")
            seen.add(key)
            use_payload = restore and old is not None and not chain
            try:
                if interrupted and interrupted.record["key"] == key:
                    marker = interrupted.record
                    if use_payload:
                        previous = interrupted
                elif use_payload:
                    previous = _inventory(state / key, pid, owner)
                    marker = previous.record
                else:
                    # Deep history is metadata only. Never load every archived DLL or asset.
                    marker = _marker(state / key, owner)
            except (OSError, ValueError) as exc:
                raise ValueError(f"历史备份 {key} 缺失或损坏，请核对备份后重新预览。{exc}") from exc
            require(marker["key"] == key, "备份与当前版本不匹配，未写入")
            chain.append(sha(json.dumps(marker, sort_keys=True).encode()))
            key = marker["previous"]
    return old, interrupted, previous, chain


def _fingerprint(snapshot):
    # Each record contains the checked file hashes, owner, key and previous link.
    return (snapshot.record, _hashes(snapshot.extras), snapshot.directories) if snapshot else None


def _record_bytes(owner, contents, previous, directories=()):
    marker = {"owner": owner, "key": uuid.uuid4().hex, "files": _hashes(contents), "previous": previous}
    shared = _asset_directories(contents).intersection(directories)
    if shared:
        marker["sharedDirectories"] = sorted(shared)
    raw = json.dumps(marker, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    require(len(raw) <= RECORD_LIMIT, "部署记录过大，请缩短资源名或减少文件数量")
    return raw


def _publish(target, state, staged, old, interrupted):
    # A single rename publishes the complete tree. If killed in the gap between
    # renames, the untouched old tree is still recoverable via --restore.
    pending = state / "pending"
    if interrupted:
        # A previous swap committed but its backup could not be renamed.
        pending.rename(state / interrupted.record["key"])
    if not staged:
        target.rename(state / old.record["key"])
        return
    if old:
        target.rename(pending)
    try:
        staged.rename(target)
    except OSError:
        if old and not _present(target):
            pending.rename(target)
        raise
    if old:
        try:
            pending.rename(state / old.record["key"])
        except OSError:
            return pending  # Already committed. Keep the intact previous version here.


def deploy(game: Path, project: Path, m: dict, package: Path | None, *, apply=False, restore=False, expected=None):
    """Preview by default. Only CLI-built and verified packages may reach this function."""
    game, project = _directory(game), _directory(project)
    require(not (game.is_relative_to(project) or project.is_relative_to(game)), "请将开发项目与游戏目录分开存放")
    pid = m["id"]
    if restore:
        require(read_restore_id(project) == pid, "项目 ID 已变化")
    else:
        require(manifest(_read(project / "plugin.json", 16384)) == m, "项目清单已变化")
    require(restore == (package is None), "恢复与部署参数不一致")
    require(restore or "windows" in m["platforms"], "仅支持声明 windows 的插件")
    owner = sha(os.fsencode(os.path.normcase(str(project)) + "\0" + os.path.normcase(str(game)) + "\0" + pid))
    _layout(game, pid)
    blocked = _blocked()
    if apply and blocked:
        raise _ProcessBlocked(blocked)
    with _lock(game) if apply else nullcontext():
        target, state = _layout(game, pid)
        _check_owner(game, target, pid)
        pending = state / "pending"
        history = _history(target, state, pid, owner, restore)
        old, interrupted, previous, chain = history
        before, row, files, extras, directories = old or ({}, {}, {}, {}, [])
        if not old and interrupted:
            require(restore, "检测到中断的部署，请先用 --restore 恢复")
            action = "recover"
            _, nxt, contents, extras, directories = interrupted
        elif restore:
            require(old, "没有可恢复的 SDK 部署")
            action = "restore" if previous else "remove"
            nxt, contents = (previous.meta, previous.files) if previous else ({}, {})
        else:
            nxt, contents = _payload(package, m)
            action = ("unchanged" if contents == files else "update") if old else "install"
        # Removing an owned directory introduces no candidate. A broken neighbor must not trap it.
        if action != "remove":
            _check_candidates(target, pid)
        changes = {"added": sorted(contents.keys() - files.keys()), "removed": sorted(files.keys() - contents.keys()),
                   "modified": sorted(k for k in files.keys() & contents.keys() if files[k] != contents[k])}
        if old and contents and row["file"] + ".disabled" in extras:
            extras = dict(extras)
            flag = extras.pop(row["file"] + ".disabled")
            require(nxt["file"] + ".disabled" not in extras, "新旧入口均有停用标志，请先核对并备份")
            extras[nxt["file"] + ".disabled"] = flag
        tree = {}
        for name in contents:
            register_path(tree, name)
        for name in directories:
            # Unlike files, a user folder and a resource folder can be shared.
            for directory in (Path(name), *Path(name).parents):
                if not directory.parts:
                    continue
                entry = directory.as_posix()
                key = entry.casefold()
                require(key not in tree or tree[key] == (entry, True), f"新增资源会覆盖用户目录 {entry}，已阻止")
                tree[key] = (entry, True)
        for name in extras:
            try:
                register_path(tree, name)
            except ValueError as exc:
                raise ValueError(f"新增资源会覆盖用户文件 {name}，已阻止") from exc
        backup = None
        if action in ("update", "restore", "remove"):
            backup = state / before["key"]
            require(not _present(backup), "部署备份已存在，未覆盖")
        record = None
        if action in ("install", "update", "restore"):
            record = _record_bytes(owner, contents, previous.record["previous"] if restore else before.get("key"),
                                   directories)
        result = {"id": pid, "action": action, "version": nxt.get("version"), "previousVersion": row.get("version"),
                  "disabled": bool(nxt) and _disabled(extras), "changes": changes, "applied": False, "blocked": blocked,
                  "extraFiles": sum(k != DISABLED and not k.lower().endswith(".dll.disabled") for k in extras),
                  "extraDirectories": len(directories),
                  "backup": backup.relative_to(game).as_posix() if backup else None}
        # A GUI preview releases the lock while the developer checks the file list.
        # Revalidate the exact source and destination on confirmation, even for
        # two different development builds that use the same semantic version.
        snapshots = [_fingerprint(item) for item in (old, interrupted, previous)]
        result["plan"] = sha(json.dumps([owner, action, snapshots, chain, _hashes(contents)],
                                        sort_keys=True).encode())
        require(expected is None or expected == result["plan"], "确认期间文件或安装记录发生变化。请重新预览。")
        if not apply or action == "unchanged":
            return result
        for folder in (state.parent, state):
            folder.mkdir(exist_ok=True)
            plain(folder)
        with tempfile.TemporaryDirectory(dir=state) as work:
            staged = None
            if record is not None:
                staged = Path(work) / "new"
                staged.mkdir()
                for name in directories:
                    (staged / name).mkdir(parents=True, exist_ok=True)
                for name, data in (*contents.items(), *extras.items()):
                    path = staged / name
                    path.parent.mkdir(parents=True, exist_ok=True)
                    with path.open("xb") as stream:
                        stream.write(data)
                (staged / OWNER).write_bytes(record)
                _inventory(staged, pid, owner)
            # Recheck the process, target and channel immediately before the swap.
            _layout(game, pid)
            _check_owner(game, target, pid)
            if action != "remove":
                _check_candidates(target, pid)
            require(read_restore_id(project) == pid, "项目 ID 已变化")
            require(_history(target, state, pid, owner, restore) == history, "安装文件或备份发生变化，请重新预览")
            reason = _blocked()
            if reason:
                raise _ProcessBlocked(reason)
            if action == "recover":
                pending.rename(target)
            else:
                fallback = _publish(target, state, staged, old, interrupted)
                if fallback:
                    result["backup"] = fallback.relative_to(game).as_posix()
        result["applied"] = True
        return result
