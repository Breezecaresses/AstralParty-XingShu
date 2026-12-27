"""Read a fixed set of stills for the SDK canvas. No Unity runtime, exports or disk cache."""
import json
import queue
import re
import threading

from . import game_catalog
from .game_catalog import Catalog, discover, hot_catalog, local_path
from .project import require
from .visual_store import read


def _bundled(path, limit):
    import UnityPy
    from fsspec.implementations.memory import MemoryFileSystem

    raw = read(local_path(path), limit, allow_shared=True)
    require(raw.startswith(b"UnityFS\0"), "不支持的资源格式")
    # Keep UnityPy from looking for missing references in the SDK, project or cwd.
    return UnityPy.Environment(raw, fs=MemoryFileSystem()).objects


def _catalog(data, settings):
    doc = hot_catalog(settings, game_catalog.user_cache(data))
    if doc is None:
        objects = _bundled(data / "StreamingAssets/aa/catalog.bundle", 8 << 20)
        text = next(obj.read().m_Script for obj in objects if obj.type.name == "TextAsset")
        require(len(text) <= 24 << 20, "游戏内置清单过大")
        doc = json.loads(text)
    return Catalog(data, doc)


def _texture(obj, key):
    """Use a single resting sprite for a board piece, never an animation atlas."""
    if key.startswith("Monster"):
        if obj.type.name != "Sprite" or not re.fullmatch(r"Idle_0+", obj.peek_name() or ""):
            return None
        sprite = obj.read()
        require(sprite.m_RD.texture.m_FileID == 0, "棋子引用了外部文件")
        texture = sprite.m_RD.texture.read()
        require(0 < sprite.m_Rect.width <= 2048 and 0 < sprite.m_Rect.height <= 2048, "棋子尺寸无效")
    else:
        if obj.type.name != "Texture2D" or obj.peek_name() != key:
            return None
        sprite = None
        texture = obj.read()
    w, h = texture.m_Width, texture.m_Height
    require(0 < w <= 8192 and 0 < h <= 8192 and w*h <= 16_777_216, "贴图尺寸无效")
    image = (sprite or texture).image.convert("RGBA")
    if sprite or key.startswith("UT_Monster_Card_"):
        # Compressed atlases can have almost-invisible pixels several hundred
        # pixels from the feet. Keep the original alpha at the silhouette.
        box = image.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
        if not box:
            return None
        l, t, r, b = box
        image = image.crop((max(0, l-1), max(0, t-1), min(r+1, image.width), min(b+1, image.height)))
    # Bound retained pixels even when all seats, maps and monsters have been tried.
    image.thumbnail((800, 960))
    return image


def _picture(catalog, keys, stopped):
    for key in keys:
        for path in catalog.bundles(key):
            if stopped.is_set():
                return None
            try:
                for obj in _bundled(path, 32 << 20):
                    result = _texture(obj, key)
                    if result is not None:
                        return result
            except Exception:
                # A partially updated dependency or unsupported image must not
                # prevent later dependencies and other seats from being read.
                continue
    return None


def _worker(game, requests, results, stopped):
    """All disk and UnityPy work stays off Tk. Only plain values and PIL images cross."""
    try:
        found = discover(game)
        if not found:
            results.put((None, "所选目录未找到游戏" if game else "未检测到本机游戏"))
            return
        data, label, settings = found
        try:
            import UnityPy  # noqa: F401
        except (ImportError, OSError):
            results.put((None, "读取游戏图片需要 UnityPy"))
            return
        catalog = _catalog(data, settings)
    except Exception:
        results.put((None, "游戏素材清单不可用"))
        return
    results.put((None, label, True))
    while not stopped.is_set():
        request = requests.get()
        if request is None:
            return
        token, keys = request
        try:
            image = _picture(catalog, keys, stopped)
        except Exception:
            image = None
        results.put((token, image))


class GameArt:
    """One lazy reader per preview, requests deduplicated against a fixed allowlist."""

    def __init__(self, game, allowed):
        self.allowed = allowed
        self.requests, self.results = queue.SimpleQueue(), queue.SimpleQueue()
        self.stopped = threading.Event()
        self.pending, self.images = set(), {}
        self.label, self.error = "", ""
        threading.Thread(target=_worker, args=(game, self.requests, self.results, self.stopped),
                         name="SDK scene art", daemon=True).start()

    def get(self, token):
        if (token in self.allowed and token not in self.images and token not in self.pending
                and not self.error and not self.stopped.is_set()):
            self.pending.add(token)
            self.requests.put((token, self.allowed[token]))
        return self.images.get(token)

    def poll(self):
        changed = set()
        while True:
            try:
                event = self.results.get_nowait()
            except queue.Empty:
                return changed
            token, value = event[:2]
            if token is None:
                if len(event) == 3:
                    self.label = value
                else:
                    self.error = value
                    self.pending.clear()
            else:
                self.images[token] = value
                self.pending.discard(token)
            changed.add(token)

    def close(self):
        self.stopped.set()
        self.requests.put(None)
