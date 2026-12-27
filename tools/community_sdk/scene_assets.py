"""Read local preview art on demand. No downloads, Unity runtime or plugin files."""
from collections import OrderedDict
from io import BytesIO
import json
import os
from pathlib import Path

from . import environment
from .game_art import GameArt
from .game_catalog import local_path as _local
from .project import require
from .visual_store import read

# A small set of matched samples from gameCatalog.generated.json (initial skins).
# Do not infer the portrait key from the character id or use a plugin-provided path.
ROLES = (
    ("米米", "UT_Hero_Card_108", "UT_AccountHeadShot_70908", "h108"),
    ("派德曼", "UT_Hero_Card_105", "UT_AccountHeadShot_70905", None),
    ("美咲", "UT_Hero_Card_115", "UT_AccountHeadShot_70915", "h115"),
    ("帕露南", "UT_Hero_Card_101", "UT_AccountHeadShot_70901", None),
    ("娜蒂斯", "UT_Hero_Card_116", "UT_AccountHeadShot_70916", "h116"),
    ("凛", "UT_Hero_Card_121", "UT_AccountHeadShot_70921", "h121"),
    ("芬妮", "UT_Hero_Card_102", "UT_AccountHeadShot_70902", None),
    ("赛克斯", "UT_Hero_Card_129", "UT_AccountHeadShot_70929", "h129"),
)
MAPS = {"森秋幻境": "017", "水乡古镇": "010", "魔法学院": "012", "樱花小镇": "005"}
BASE_HP = {"米米": 9, "派德曼": 9, "美咲": 9, "帕露南": 10, "娜蒂斯": 9, "凛": 9, "芬妮": 10, "赛克斯": 9}
MONSTERS = {"玩具恐龙": "g1072", "采集小熊": "g1073", "闹钟猫头鹰": "g1074", "急救兔兔": "g1075"}
# Monster.characterMap and base attack/defence, independent of player seating.
MONSTER_INFO = {
    "g1072": ("UT_AccountHeadShot_Monster_49", 4, 1),
    "g1073": ("UT_AccountHeadShot_Monster_50", 5, 2),
    "g1074": ("UT_AccountHeadShot_Monster_51", 4, 1),
    "g1075": ("UT_AccountHeadShot_Monster_52", 5, 3),
}
# Sample HP from the HUD design reference, reward and rank from Monster.Infos.
# Actual HP depends on the encounter. These labels never drive game logic.
SAMPLES = {"玩具恐龙": ("16 / 19", 13, True), "采集小熊": ("12 / 22", 8, True),
           "闹钟猫头鹰": ("7 / 7", 6, False), "急救兔兔": ("15 / 15", 8, True)}
_PUBLIC = Path(__file__).resolve().parents[2] / "AstralParty-Hub" / "public"
_LIMIT = 16 * 1024 * 1024
_FORMATS = (".png", ".jpg", ".jpeg", ".webp")
_ERRORS = (ValueError, OSError, OverflowError, RuntimeError, SyntaxError, KeyError)


def game_images():
    """Only sample keys selected by the SDK. No strings from an open plugin."""
    catalog = [key for _, card, face, _ in ROLES for key in (card, face)]
    catalog += ["UT_Map" + kind + "_" + code for code in MAPS.values() for kind in ("Scene", "Preview")]
    images = {("catalog", key): (key,) for key in catalog}
    for tile in ("Event", "Card", "Monster", "Heal", "Gold"):
        key = "UT_Platform_" + tile
        images["platform-tiles", key] = (key,)
    for key in MONSTERS.values():
        images["pieces", key] = ("Monster" + key[1:] + "_PC", "UT_Monster_Card_" + key[1:])
        face = MONSTER_INFO[key][0]
        images["catalog", face] = (face,)
    return images


def local_sources():
    """Only this SDK installation's preview preferences, never from the open project."""
    sources = {"public": _PUBLIC}
    if os.environ.get("XINGSHU_SDK_NO_PROFILE") == "1":
        return sources
    try:
        path = _local(environment._profile_file().with_suffix(".scenes.json"))
        data = json.loads(read(path, 16384))
        require(isinstance(data, dict), "无效的预览配置")
        for key in ("public", "pieces", "board"):
            value = data.get(key)
            if isinstance(value, str) and environment._local(Path(value)):
                sources[key] = Path(value)
        # Optional viewport, in original screenshot pixels, to omit captured HUD.
        frame = data.get("frame")
        if (isinstance(frame, list) and len(frame) == 4 and all(type(i) is int for i in frame)
                and 0 <= frame[0] < frame[2] and 0 <= frame[1] < frame[3]):
            sources["frame"] = tuple(frame)
            anchor = data.get("anchor")
            if (isinstance(anchor, list) and len(anchor) == 2 and all(type(i) is int for i in anchor)
                    and frame[0] <= anchor[0] < frame[2] and frame[1] <= anchor[1] < frame[3]):
                sources["anchor"] = tuple(anchor)
    except _ERRORS:
        pass
    return sources


def viewport(box, width, height):
    """Cover a viewport with an undistorted centre section of the selected frame."""
    l, t, r, b = box
    scale = min((r-l) / width, (b-t) / height)
    dx, dy = ((r-l)-width*scale)/2, ((b-t)-height*scale)/2
    return max(l, l+dx), max(t, t+dy), min(r, r-dx), min(b, b-dy)


class Art:
    """Bounded, per-window image caches. Only source files used in the scene are opened."""

    def __init__(self, canvas, sources=None):
        self.canvas = canvas
        self.paths = local_sources() if sources is None else dict(sources)
        self.enabled = True
        self.reader = None
        self.from_game = False
        self.raw, self.photos = OrderedDict(), OrderedDict()
        self.frame = []
        self.piece = None
        self.reason = ""
        try:
            from PIL import Image, ImageTk
            self.Image, self.ImageTk = Image, ImageTk
        except (ImportError, OSError):
            self.Image = None
            self.reason = "读取本机图片需要 Pillow，游戏素材还需要 UnityPy"

    @classmethod
    def automatic(cls, canvas):
        return cls(canvas, {"public": _PUBLIC})

    def connect(self, game):
        if (self.enabled and self.Image and self.reader is None and self.paths
                and os.environ.get("XINGSHU_SDK_NO_GAME_ART") != "1"):
            self.reader = GameArt(game, game_images())

    def close(self):
        if self.reader:
            self.reader.close()
            self.reader = None
            self.photos.clear()

    def _auto(self, group, key):
        if not self.reader or (group, key) not in self.reader.allowed:
            return False
        if group == "pieces":
            return not self.paths.get("pieces")
        return self.paths.get("public") == _PUBLIC

    def begin(self):
        self.frame.clear()
        self.piece = None
        self.from_game = False
        if self.Image:
            self.reason = ""

    def source(self, group, key):
        if not self.enabled or not self.Image:
            return None
        if self._auto(group, key) and not self.reader.error:
            return self.reader.get((group, key))
        if group == "board":
            path = self.paths.get("board")
        elif group == "pieces":
            root = self.paths.get("pieces")
            path = root / (key + ".png") if root and key else None
        else:
            root = self.paths.get("public")
            path = root / group / (key + ".webp") if root and key else None
        if not path:
            return None
        if path in self.raw:
            self.raw.move_to_end(path)
            image = self.raw[path]
            if image is None and group == "board":
                self.reason = "棋盘图不可用，已改用备用画面"
            return image
        image = None
        try:
            require(path.suffix.lower() in _FORMATS, "请选择静态图片")
            data = read(_local(path), _LIMIT, allow_shared=True)
            with self.Image.open(BytesIO(data), formats=("PNG", "JPEG", "WEBP")) as img:
                require(img.width * img.height <= 12_000_000 and max(img.size) <= 8192
                        and not getattr(img, "is_animated", False), "图片过大或包含动画")
                image = img.convert("RGBA")
        except _ERRORS + (self.Image.DecompressionBombError,):
            if group == "board":
                self.reason = "棋盘图不可用，已改用备用画面"
        self.raw[path] = image
        # A collection of portraits, or up to two large frames.
        pixels = sum(i.width*i.height for i in self.raw.values() if i is not None)
        while len(self.raw) > 28 or pixels > 16_000_000:
            _, old = self.raw.popitem(last=False)
            if old is not None:
                pixels -= old.width * old.height
        return image

    def draw(self, group, key, x, y, w, h, *, cover=False, pixel=False, anchor="center", region=None):
        """Draw within a box. A missing image leaves the caller's schematic intact."""
        if not self.enabled or not self.Image or w < 1 or h < 1:
            return False
        w, h = round(w), round(h)
        if w * h > 8_500_000:
            return False
        auto = self._auto(group, key) and not self.reader.error
        token = group, key, w, h, cover, pixel, region, auto
        if token not in self.photos:
            image = self.source(group, key)
            if image is None:
                return False
            box = region or (0, 0, *image.size)
            if group == "board" and "frame" in self.paths:
                box = self.paths["frame"]
                if box[2] > image.width or box[3] > image.height:
                    self.reason = "棋盘图尺寸已变化，请重新选择"
                    return False
            if cover:
                box = viewport(box, w, h)
                if key and key.startswith("UT_Hero_Card_"):
                    # Card art is tall. Keep the top of the original composition
                    # in view even with four short cards on a phone.
                    box = (box[0], 0, box[2], box[3]-box[1])
            elif not region:
                scale = min(w/image.width, h/image.height)
                w, h = max(1, round(image.width*scale)), max(1, round(image.height*scale))
            modes = getattr(self.Image, "Resampling", self.Image)
            method = modes.NEAREST if pixel else modes.LANCZOS
            resized = image.resize((w, h), method, box)
            # The portable runtime ships Tk 9. Pass pixels through its PNG reader
            # without depending on the native Pillow/Tk bridge's ABI.
            import tkinter as tk
            if tk.TkVersion >= 9 and isinstance(self.canvas, tk.Misc):
                stream = BytesIO()
                resized.save(stream, format="PNG", compress_level=1)
                photo = tk.PhotoImage(data=stream.getvalue(), format="png", master=self.canvas)
            else:
                photo = self.ImageTk.PhotoImage(resized, master=self.canvas)
            # Only the draggable piece needs an alpha mask, at the exact displayed
            # size. Pointer motion must not touch disk or re-decode any source.
            mask = resized.getchannel("A") if group == "pieces" and key in MONSTER_INFO else None
            self.photos[token] = (photo, mask, w*h)
            while len(self.photos) > 48 or sum(i[2] for i in self.photos.values()) > 10_000_000:
                self.photos.popitem(last=False)
        self.photos.move_to_end(token)
        self.from_game |= auto
        photo, mask, _ = self.photos[token]
        self.frame.append(photo)
        item = self.canvas.create_image(x, y, anchor=anchor, image=photo)
        if mask is not None:
            self.piece = self.canvas.bbox(item), mask
        return True

    def on_piece(self, x, y):
        if not self.piece:
            return False
        (left, top, right, bottom), mask = self.piece
        return (left <= x < right and top <= y < bottom
                and mask.getpixel((int(x-left), int(y-top))) > 8)

    def board_point(self, w, h):
        frame, foot = self.paths.get("frame"), self.paths.get("anchor")
        if frame and foot:
            left, top, right, bottom = viewport(frame, w, h)
            return w*(foot[0]-left)/(right-left), h*(foot[1]-top)/(bottom-top)
        return w*.6, h*.63
