"""Read-only, single-installation references for the SDK. No DLL loads or game writes."""
from dataclasses import dataclass, field
import json
import os
from pathlib import Path
import stat
import struct
import tempfile

from . import environment
from .project import plain, require, sha
from .visual_store import read

REFERENCE_NAMES = ("mscorlib", "XingShu.Runtime", "System", "System.Core", "UnityEngine.CoreModule",
                   "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.TextRenderingModule",
                   "UnityEngine.InputLegacyModule", "AstralParty.Runtime", "netstandard",
                   "UnityEngine.ImageConversionModule", "UnityEngine.JSONSerializeModule",
                   "UnityEngine.IMGUIModule", "UnityEngine.AnimationModule", "UnityEngine.AssetBundleModule",
                   "UnityEngine.AudioModule", "UnityEngine.ParticleSystemModule", "UnityEngine.VideoModule",
                   "UnityEngine.UnityWebRequestModule", "UnityEngine.DirectorModule", "UnityEngine.PhysicsModule",
                   "UniTask", "Google.Protobuf.Runtime", "DOTween", "Cinemachine",
                   "EasySave3.Runtime", "spine-unity", "spine-csharp", "UniTask.Addressables",
                   "Unity.Addressables", "Unity.ResourceManager", "Unity.RenderPipelines.Core.Runtime")
# Explicit player modules observed in ScriptingAssemblies.json. Never turn arbitrary
# catalog keys, editor assemblies or native plugins into compiler inputs.
_PLAYER = """AI AR Accessibility AndroidJNI Animation AssetBundle Audio Cloth ClusterInput ClusterRenderer
ContentLoad Core CrashReporting DSPGraph Director GI GameCenter Grid HotReload IMGUI ImageConversion Input
InputLegacy JSONSerialize Localization NVIDIA ParticleSystem PerformanceReporting Physics Physics2D Profiler
Properties RuntimeInitializeOnLoadManagerInitializer ScreenCapture SharedInternals SpriteMask SpriteShape
Streaming Substance Subsystems TLS Terrain TerrainPhysics TextCoreFontEngine TextCoreTextEngine TextRendering
Tilemap UI UIElements Umbra UnityAnalytics UnityAnalyticsCommon UnityConnect UnityCurl UnityTestProtocol
UnityWebRequest UnityWebRequestAssetBundle UnityWebRequestAudio UnityWebRequestTexture UnityWebRequestWWW
VFX VR Vehicles Video VirtualTexturing Wind XR""".split()
REFERENCE_NAMES += tuple(n for n in ("UnityEngine", *("UnityEngine." + m + "Module" for m in _PLAYER))
                         if n not in REFERENCE_NAMES)
_ALLOWED = tuple(name + ".dll" for name in REFERENCE_NAMES)
_ADDRESS = "AstralParty.Runtime.dll"
_NEEDED = (*_ALLOWED[:2], _ADDRESS, "UnityEngine.CoreModule.dll")
_LIMIT = 48 << 20


@dataclass
class Selection:
    source: str = "自动"
    notice: str = ""
    manual: tuple = ()
    images: dict = field(default_factory=dict)

    @property
    def names(self):
        return list(self.images) or [p.name for p in self.manual]

    def materialize(self, work):
        """One private temporary subdirectory per operation, never the project or game."""
        if not self.images:
            return list(self.manual)
        dest = Path(tempfile.mkdtemp(dir=work, prefix="game-refs-"))
        paths = []
        for name, data in self.images.items():
            require(name in _ALLOWED, "未知的游戏引用")
            path = dest / name
            with path.open("xb") as stream:
                stream.write(data)
            paths.append(path)
        return paths

    def for_editor(self):
        """Only for an explicit IDE project, after Inspect has validated the temporary set."""
        from .game_catalog import local_path
        if not self.images:
            return list(self.manual)
        # One content-addressed set, outside the project. Existing DLLs must match byte for byte.
        key = sha("".join(name + sha(data) for name, data in self.images.items()).encode())
        base = environment._profile_file().with_suffix(".ide")
        for path in (base.parent.parent, base.parent, base):
            local_path(path)
            path.mkdir(exist_ok=True)
            require(stat.S_ISDIR(plain(path).st_mode), "编辑器引用缓存异常")
        dest = base / key
        if not dest.exists():
            with tempfile.TemporaryDirectory(dir=base) as tmp:
                files = self.materialize(Path(tmp))
                try:
                    files[0].parent.rename(dest)
                except FileExistsError:
                    pass
        require(stat.S_ISDIR(plain(dest).st_mode), "编辑器引用目录异常")
        paths = []
        for name, data in self.images.items():
            path = dest / name
            require(read(local_path(path), _LIMIT) == data, "编辑器缓存与游戏不一致，请检查本机缓存")
            paths.append(path)
        return paths


def _managed(data):
    """Cheap PE/CLI shape check. Inspect.cs checks names and host API before compilation."""
    if len(data) < 256 or not data.startswith(b"MZ"):
        return False
    pe, = struct.unpack_from("<I", data, 60)
    if pe < 64 or pe + 26 > len(data) or data[pe:pe+4] != b"PE\0\0":
        return False
    size, flags, magic = struct.unpack_from("<HHH", data, pe+20)
    dirs = {0x10b: 96, 0x20b: 112}.get(magic)
    if not dirs or not flags & 0x2000 or size < dirs + 120 or pe + 24 + size > len(data):
        return False
    rva, length = struct.unpack_from("<II", data, pe+24+dirs+14*8)
    return rva != 0 and length >= 72


def _select(label, pairs):
    images = {}
    total = 0
    for name, data in pairs:
        if name not in _ALLOWED:
            continue
        require(name not in images, "同一资源包中存在重名程序集")
        total += len(data)
        require(total <= 96 << 20 and len(data) <= _LIMIT and _managed(data), "游戏引用不完整")
        images[name] = data
    missing = [key for key in _NEEDED if key not in images]
    if missing:
        return Selection(notice=label + " 缺少 " + "、".join(missing) + "，未采用这组游戏引用。")
    return Selection("本机游戏 · " + label, images={k: images[k] for k in _ALLOWED if k in images})


def _assets(objects):
    for obj in objects:
        if obj.type.name == "TextAsset":
            item = obj.read()
            if item.m_Name in _ALLOWED:
                script = item.m_Script
                require(len(script) <= _LIMIT, "游戏引用过大")
                yield item.m_Name, (script.encode("utf-8", "surrogateescape") if isinstance(script, str)
                                    else bytes(script))


def _catalog_files(catalog, main):
    """Some installations split Unity modules across multiple active bundles."""
    from .game_art import _bundled
    main_files = set()
    for name, image in _assets(_bundled(main, 64 << 20)):
        require(name not in main_files, "同一资源包中存在重名程序集")
        main_files.add(name)
        yield name, image
    # The framework, core, host and game must be co-located even on split clients.
    if not all(name in main_files for name in _NEEDED):
        return
    groups = {}
    for name in _ALLOWED:
        if name in main_files or not name.startswith("UnityEngine.") or name not in catalog.keys:
            continue
        if len(catalog.keys[name]) != 1:
            continue
        paths = set(catalog.bundles(name))
        if len(paths) == 1 and main not in paths:
            groups.setdefault(paths.pop(), set()).add(name)
    require(len(groups) <= 16, "Unity 引用资源包过多")
    for path, names in groups.items():
        for name, image in _assets(_bundled(path, 32 << 20)):
            if name in names:
                yield name, image


def _companion(data, current):
    """Prefer one self-contained local reference set only if it includes the entire live set unchanged."""
    from .game_catalog import local_path
    if not current.images:
        return current
    root = data.parent / "xingshu" / "references"
    try:
        require(stat.S_ISDIR(plain(local_path(root)).st_mode), "配套引用目录异常")
        names = json.loads(read(local_path(data / "ScriptingAssemblies.json"), 256 << 10))["names"]
        require(isinstance(names, list) and all(isinstance(n, str) for n in names), "模块清单异常")
        # Never borrow individual files from an older SDK, game, editor or mod backup.
        player = set(names)
        extra = [name for name in _ALLOWED if name.startswith("UnityEngine.") and
                 name not in current.images and name in player and (root / name).is_file()]
        if not extra:
            return current
        result = _select("星枢配套引用", ((name, read(local_path(root / name), _LIMIT))
                                      for name in _ALLOWED if name in current.images or name in extra))
        # A partial UI group must not displace a usable set of SDK page declarations.
        from .ui_contracts import MODULES
        ui = {module + ".dll" for module in MODULES}
        if ui.intersection(extra) and not ui.issubset(result.images):
            return current
        if all(result.images.get(k) == v for k, v in current.images.items()):
            result.source = current.source + " · 星枢配套引用"
            return result
    except (OSError, ValueError, KeyError, TypeError, RecursionError, OverflowError):
        pass
    return current


def probe(game=None):
    """Follow only the selected installation's active catalog, never search dump or backup trees."""
    if os.environ.get("XINGSHU_SDK_NO_GAME_REFS") == "1":
        return Selection(notice="已关闭本机游戏引用查找。")
    from . import game_art, game_catalog
    label = "本机游戏"
    try:
        found = game_catalog.discover(Path(game).absolute() if game else None)
        if not found:
            return Selection(notice="所选目录未识别到游戏。" if game else "未检测到本机游戏。")
        data, label, settings = found
        managed = data / "Managed"
        # Loose assemblies left beside an IL2CPP installation are not the live runtime.
        if (not (data / "il2cpp_data").exists() and not (data.parent / "GameAssembly.dll").exists()
                and managed.exists() and stat.S_ISDIR(plain(game_catalog.local_path(managed)).st_mode)
                and all((managed / name).is_file() for name in _NEEDED)):
            selected = _select(label, ((name, read(game_catalog.local_path(managed / name), _LIMIT))
                                       for name in _ALLOWED if (managed / name).is_file()))
            return _companion(data, selected)
        catalog = game_art._catalog(data, settings)
        # Localized clients share the same LocalLow product name across stores.
        # Only trust the version selected by the catalog if the bundle is in this installation.
        if data.name == "吉星派对_Data":
            catalog.caches = (data / "com.unity.addressables",)
        if len(catalog.keys.get(_ADDRESS, ())) != 1:
            return Selection(notice=label + " 没有唯一的游戏程序集地址。")
        paths = set(catalog.bundles(_ADDRESS))
        if len(paths) != 1:
            return Selection(notice=label + " 未找到唯一的当前版本程序集包，请检查本机游戏更新。")
        selected = _select(label, _catalog_files(catalog, paths.pop()))
        return _companion(data, selected)
    except ImportError:
        return Selection(notice="读取游戏引用需要 UnityPy，请使用完整解压的 Windows 便携版或离线开发包。")
    except Exception:
        # Keep malformed/corrupt, locked or currently updating clients out of diagnostics and builds.
        return Selection(notice=label + " 引用暂不可用，请检查清单、文件完整性与版本。")
