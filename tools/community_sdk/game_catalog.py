"""Read the installed client's Addressables index. Never probe the network or run the game."""
import base64
import json
import os
from pathlib import Path
import re
import stat
import struct

from . import environment
from .deploy import EXES
from .project import plain, require
from .visual_store import read

_BAD = (ValueError, OSError, RuntimeError, OverflowError)
_APP = "2622000"
_CACHE = "com.unity.addressables"
_HEX = r"[0-9a-f]{32}"
_LABELS = {"AstralParty_CN": "Steam 国服", "AstralParty_INT": "Steam 国际服",
           "AstralParty": "Steam", "吉星派对": "本机游戏"}


def local_path(path):
    path = Path(path)
    require(environment._local(path) and ".." not in path.parts, "请选择本机绝对路径")
    if os.name == "nt":
        import ctypes
        require(ctypes.windll.kernel32.GetDriveTypeW(path.anchor) in (2, 3), "请选择本机磁盘")
    for folder in reversed(path.parents):
        require(stat.S_ISDIR(plain(folder).st_mode), "请选择本机普通目录")
    return path


def _bytes(path, limit):
    return read(local_path(path), limit, allow_shared=True)


def _windows_roots():
    if os.name != "nt":
        return [], []
    import ctypes
    import winreg
    steam = []
    for hive, key, value in (
        (winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam", "SteamPath"),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Valve\Steam", "InstallPath"),
    ):
        try:
            with winreg.OpenKey(hive, key) as handle:
                folder, kind = winreg.QueryValueEx(handle, value)
                if kind == winreg.REG_SZ:
                    steam.append(Path(folder))
        except OSError:
            pass
    drives = [Path(f"{letter}:/") for letter in "CDEFGHIJKLMNOPQRSTUVWXYZ"
              if ctypes.windll.kernel32.GetDriveTypeW(f"{letter}:\\") == 3]
    for drive in drives:
        steam.extend(drive / name for name in ("Steam", "SteamLibrary", "Program Files (x86)/Steam"))
    return list(dict.fromkeys(steam)), drives


def _fields(path):
    try:
        text = _bytes(path, 2 << 20).decode("utf-8-sig")
    except _BAD:
        return
    for key, value in re.findall(r'(?im)^[ \t]*"(path|appid|installdir)"[ \t]+"([^"\r\n]{1,512})"', text):
        yield key.lower(), value.replace("\\\\", "\\")


def _candidates():
    steam, drives = _windows_roots()
    libraries = dict.fromkeys(steam)
    for root in steam:
        for key, value in _fields(root / "steamapps/libraryfolders.vdf"):
            if key == "path" and len(libraries) < 160:
                libraries[Path(value)] = None
    for root in libraries:
        folder = root / "steamapps"
        app = dict(_fields(folder / f"appmanifest_{_APP}.acf"))
        name = app.get("installdir", "")
        if app.get("appid") == _APP and re.fullmatch(r'[^\\/:*?"<>|\x00-\x1f]{1,120}', name) and name.rstrip(" ."):
            yield folder / "common" / name
    # Match the launcher's versioned TapTap layout. No recursive drive scans.
    versions = []
    for drive in drives:
        for parent in ("TapTap/PC Games/524022", "PC Games/524022", "TapTap", "Games"):
            try:
                base = local_path(drive / parent)
                if not stat.S_ISDIR(plain(base).st_mode):
                    continue
                for item in base.glob("CN_TAPTAP_V*"):
                    match = re.fullmatch(r"CN_TAPTAP_V(\d{1,5}(?:\.\d{1,5}){1,3})", item.name, re.I)
                    if match:
                        versions.append((tuple(map(int, match[1].split("."))), item))
            except _BAD:
                pass
    for _, folder in sorted(versions, reverse=True):
        yield folder


def discover(game=None):
    """An explicit studio choice is authoritative, even if it is now unavailable."""
    for root in ([Path(game)] if game else _candidates()):
        for exe in EXES:
            sub = {"AstralParty_CN.exe": "8vJXn6CN", "AstralParty_INT.exe": "8vJXnINT"}.get(exe)
            for folder in ([root, root / sub] if sub else [root]):
                try:
                    if not stat.S_ISREG(plain(local_path(folder / exe)).st_mode):
                        continue
                    title = Path(exe).stem
                    data = folder / (title + "_Data")
                    if _bytes(data / "app.info", 1024).decode("utf-8-sig").splitlines() != ["feimo", title]:
                        continue
                    settings = json.loads(_bytes(data / "StreamingAssets/aa/settings.json", 256 << 10))
                    if title in _LABELS and isinstance(settings, dict) and settings.get("m_buildTarget") == "StandaloneWindows64":
                        label = _LABELS[title]
                        if title == "吉星派对" and folder.name.upper().startswith("CN_TAPTAP_V"):
                            label = "TapTap 目录"
                        return data, label, settings
                except _BAD:
                    continue
    return None


def hot_catalog(settings, cache):
    # Only the version named by this install. An invalid existing catalog must
    # not cause a silent rollback to an older bundle or another channel.
    for entry in settings.get("m_CatalogLocations", []):
        ident = entry.get("m_InternalId", "").replace("\\", "/")
        match = re.fullmatch(r".*/(catalog_[0-9.]{1,32})\.hash", ident)
        if match:
            try:
                doc = json.loads(_bytes(cache / (match[1] + ".json"), 24 << 20))
                require(isinstance(doc, dict), "无效的更新清单")
                return doc
            except FileNotFoundError:
                return None
    return None


class Catalog:
    """Compact Addressables tables, as in tools/export_game_catalog.py, with bounded lookups."""

    def __init__(self, data, doc):
        self.aa = data / "StreamingAssets/aa/StandaloneWindows64"
        self.caches = (data / _CACHE, user_cache(data))
        self.ids = doc["m_InternalIds"]
        kb, bb, self.entries, self.extra = (base64.b64decode(doc[f"m_{k}DataString"], validate=True)
                                            for k in ("Key", "Bucket", "Entry", "Extra"))
        count, = struct.unpack_from("<I", self.entries)
        n, = struct.unpack_from("<I", bb)
        require(0 < count <= 200000 and len(self.entries) == 4 + 28*count and 0 < n <= 200000, "清单大小无效")
        self.buckets, self.keys = [], {}
        pos = 4
        for _ in range(n):
            off, length = struct.unpack_from("<II", bb, pos)
            pos += 8
            require(length <= count and pos + 4*length <= len(bb), "清单索引超出范围")
            indexes = struct.unpack_from(f"<{length}I", bb, pos)
            require(all(i < count for i in indexes), "无效的资源编号")
            self.buckets.append(indexes)
            pos += 4*length
            if kb[off] in (0, 1):
                size, = struct.unpack_from("<I", kb, off+1)
                require(off+5+size <= len(kb), "无效的资源名")
                if size <= 192:
                    key = kb[off+5:off+5+size].decode("utf-8" if kb[off] == 0 else "utf-16le")
                    self.keys[key] = indexes

    def _options(self, offset):
        # Serialized AssetBundleRequestOptions: type tag, two length-prefixed
        # type names and one UTF-16 JSON record. Never resolve a supplied URL.
        buf = self.extra
        require(0 <= offset < len(buf) and buf[offset] == 7, "不支持的资源描述")
        pos = offset + 1
        for _ in range(2):
            pos += 1 + buf[pos]
        size, = struct.unpack_from("<I", buf, pos)
        require(size <= 16384 and pos+4+size <= len(buf), "资源描述超出范围")
        return json.loads(buf[pos+4:pos+4+size].decode("utf-16le"))

    def bundles(self, key):
        todo, seen = list(self.keys.get(key, ())), set()
        while todo:
            index = todo.pop()
            if index in seen:
                continue
            seen.add(index)
            require(len(seen) <= 64, "资源依赖过多")
            internal, _, dep, _, off, _, _ = struct.unpack_from("<7i", self.entries, 4+index*28)
            require(0 <= internal < len(self.ids), "未知的资源标识")
            location = self.ids[internal].replace("\\", "/")
            name = location.rsplit("/", 1)[-1]
            if re.fullmatch(_HEX + r"\.bundle", name):
                opts = self._options(off)
                folder, version = opts["m_BundleName"], opts["m_Hash"]
                if not re.fullmatch(_HEX, folder):
                    continue  # e.g. shared _monoscripts, never an illustration
                require(version == name[:-7], "资源版本不匹配")
                paths = [] if "Addressables.RuntimePath}" in location else [
                    c / "AssetBundles" / folder / version / "__data" for c in self.caches]
                for path in [*paths, self.aa / name]:
                    try:
                        if stat.S_ISREG(plain(local_path(path)).st_mode):
                            yield path
                            break
                    except _BAD:
                        pass
            if dep >= 0:
                require(dep < len(self.buckets) and len(self.buckets[dep]) <= 64, "无效的资源依赖")
                todo.extend(self.buckets[dep])


def user_cache(data):
    return Path.home() / "AppData/LocalLow/feimo" / data.name.removesuffix("_Data") / _CACHE
