"""Interactive, offline HUD preview. Never run plugins or modify the game."""
from pathlib import Path
import time

from .scene_assets import Art, BASE_HP, MAPS, MONSTER_INFO, MONSTERS, ROLES, SAMPLES
from .scene_controls import ControlHit, Locator
from .scene_layout import card_badges, credit_rect, fork_sample, room_layout
from .visual_code import INK, PLATE, TAPE, ribbon_text

SCENES = {"RoomWait": "等待房间", "HeroSelect": "选择角色", "Battle": "合作对局"}
DARK, LILAC, GOLD = "#211D30", "#CBC5DB", INK["gold"]
_SKILL_STATES = {
    "cooling": "冷却中 · 剩 1 轮", "full": "本轮刚使用", "ready": "已冷却完毕",
    "blocked": "本轮不可用", "unknown": "冷却数据未知",
}

# Preview samples on the painted white sockets of the four 380 px map thumbnails.
# First socket anchors the monster. Other sockets illustrate tile types, not a save.
_BOARDS = {
    "017": (248, 18, ((198, 263), (178, 263), (157, 263), (136, 262), (138, 245), (139, 229),
                      (141, 214), (142, 201), (143, 188), (161, 187), (179, 187), (197, 187),
                      (214, 187), (232, 188), (233, 201), (235, 214), (236, 229), (238, 244),
                      (240, 262), (218, 263))),
    "010": (212, 13, ((204, 260), (226, 260), (247, 260), (245, 243), (244, 227), (229, 227),
                      (215, 235), (197, 235), (179, 235), (162, 235), (148, 227), (133, 227),
                      (133, 243), (129, 260), (151, 260), (172, 260), (173, 247), (204, 247),
                      (162, 222), (163, 210), (164, 198), (180, 197), (196, 197), (213, 197),
                      (215, 210), (215, 222), (135, 205), (149, 205), (136, 191), (138, 178),
                      (156, 178), (175, 178), (174, 188), (202, 178), (203, 188), (221, 178),
                      (240, 178), (241, 191), (242, 205), (228, 205))),
    "012": (212, 15, ((204, 237), (189, 237), (169, 238), (170, 249), (169, 227), (154, 226),
                      (139, 227), (138, 238), (137, 250), (155, 214), (162, 205), (178, 205),
                      (194, 205), (210, 205), (227, 205), (236, 213), (224, 227), (239, 226),
                      (254, 227), (255, 238), (257, 250), (224, 238))),
    "005": (202, 15, ((206, 235), (187, 235), (170, 235), (153, 235), (133, 232), (134, 219),
                      (135, 205), (136, 192), (139, 181), (156, 176), (171, 176), (188, 176),
                      (204, 176), (221, 181), (223, 193), (224, 205), (225, 218), (222, 232),
                      (204, 220), (179, 220), (153, 220), (155, 202), (155, 188), (180, 188),
                      (204, 188), (204, 204))),
}


def visible(controls, scene, switches, *, folded=False, covered=False, legacy=False):
    """Use the generator's scene gates and single-line text budgets."""
    result = []
    for index, row in enumerate(controls):
        kind = row["kind"]
        if kind not in ("hint", "banner", "badge") or row.get("scene", "Battle") != scene:
            continue
        if row["when"] and not switches.get(row["when"], False):
            continue
        if kind == "hint" and (covered or (folded and not legacy)):
            continue
        caption = ribbon_text(kind, row["text"][:80], scene)
        result.append((index, kind, caption, row.get("tone", "plain")))
    return result


def share_badges(widths, room):
    """PanelTags.Share. Clip the longest labels equally, then drop trailing pills."""
    for count in range(len(widths), 0, -1):
        free = room + 8 - count * (12 + 8)
        limit = None
        for i, width in enumerate(sorted(widths[:count])):
            if width * (count-i) > free:
                limit = free / (count-i)
                break
            free -= width
        if limit is None:
            return widths[:count]
        if limit >= 39 or count == 1:
            return [max(0, min(w, limit)) for w in widths[:count]]
    return []


def rounded(c, box, radius, fill, **kwargs):
    x, y, r, b = box
    d = min(radius, (r - x) / 2, (b - y) / 2)
    return c.create_polygon(x+d, y, r-d, y, r, y, r, y+d, r, b-d, r, b, r-d, b,
                            x+d, b, x, b, x, b-d, x, y+d, x, y, smooth=True, fill=fill, **kwargs)


def _star(c, x, y, size, colour):
    c.create_polygon(*[v for px, py in ((0, -1), (.3, -.3), (1, 0), (.3, .3),
                                         (0, 1), (-.3, .3), (-1, 0), (-.3, -.3))
                       for v in (x + px * size, y + py * size)], fill=colour)


def tape(c, left, top, right, bottom):
    """Three small teeth on each end, as on the host's single-line BadgeTape."""
    third = (bottom-top)/3
    points = []
    for x, y, dx, dy in ((left, top, -4, third), (right, bottom, 4, -third)):
        points.extend((x, y))
        for i in range(3):
            points.extend((x+dx, y+dy*(i+.5), x, y+dy*(i+1)))
    return c.create_polygon(*points, fill=TAPE)


def _paper(c, left, right, base, face, dots, edge, tag):
    """BadgePaper, with three staggered rows of dots fading up from the sloping edge."""
    c.create_polygon(left+6, base-16, right+6, base-16, right, base+7, left, base+7,
                     fill=face, outline=edge, width=2, tags=tag)
    # Keep whole dots inside the outline, following the paper's 6 px slant.
    for row, radius in enumerate((1.6, 1.3, 1)):
        rise = 3 + row*2.3
        y = base+7-rise
        end = right+rise*6/23
        x = end-radius-1.5-(row % 2)*2.3
        while x-radius > end-min(47, right-left-1):
            c.create_oval(x-radius, y-radius, x+radius, y+radius, fill=dots, outline="")
            x -= 4.6


def _die(c, x, y, value, edge):
    """A 15 px version of BadgeDraw.Die, including its diagonal pair of pips."""
    rounded(c, (x-8, y-8, x+8, y+8), 4, "white", outline=edge, width=2)
    points = [(0, 0)] if value % 2 else []
    for sign in (-4, 4):
        if value > 1:
            points.append((sign, sign))
        if value > 3:
            points.append((-sign, sign))
        if value == 6:
            points.append((sign, 0))
    for dx, dy in points:
        c.create_oval(x+dx-1.6, y+dy-1.6, x+dx+1.6, y+dy+1.6, outline="", fill=edge, tags="die-pip")


def _skill_dial(c, x, y, state):
    """PanelMesh.Dial scaled to the strip. Each lit segment is a round already elapsed."""
    rim = "#0B0A10"
    for sign in (-1, 1):
        # Two buttons leaning out from the top of the stopwatch.
        c.create_line(x+sign*7, y-13, x+sign*12, y-8, width=5, fill="white")
        c.create_line(x+sign*7, y-13, x+sign*12, y-8, width=3, fill=rim)
    c.create_oval(x-14, y-14, x+14, y+14, fill=rim, outline="white")
    face = "#6BE65A" if state == "ready" else "#221E2E"
    c.create_oval(x-12, y-12, x+12, y+12, fill=face, outline="", tags="dial-face")
    total = 3
    note = f"冷却共 {total} 轮"
    if state == "ready":
        c.create_line(x-5, y, x-2, y+4, x+6, y-4, fill=rim, width=3, joinstyle="round", capstyle="round")
        return "技能已冷却完毕", "#92F78C", note
    if state == "blocked":
        c.create_oval(x-10, y-10, x+10, y+10, outline="#F0323C", width=3, tags="dial-blocked")
        for side in (-4, 4):
            c.create_line(x-4, y-side, x+4, y+side, fill="#F0323C", width=2, capstyle="round")
        return "本轮无法使用技能", "#FFB066", note
    if state == "unknown":
        c.create_oval(x-10, y-10, x+10, y+10, outline="#6A6482", width=3)
        _text(c, x, y, "?", 14, LILAC)
        return "技能冷却未知", "white", "尚未收到这只怪物的冷却数据"
    remaining = total if state == "full" else 1
    for i in range(total):
        colour = "#FFC83D" if i < total-remaining else "#6A6482"
        c.create_arc(x-10, y-10, x+10, y+10, start=81-i*120, extent=-102,
                     style="arc", outline=colour, width=3, tags="dial-round")
    _text(c, x, y, remaining, 13, "white")
    if state == "full":
        note += "，本轮刚使用过"
    return f"技能冷却中，还剩 {remaining} 轮", "#FFC83D", note


def _counter_sign(c, x, y):
    """BadgeDraw.Triangle with a drawn return arrow in place of the in-game icon."""
    points = (x, y-11, x+11, y+8, x-11, y+8)
    for width, colour in ((11, "#2B1F24"), (8, "white"), (5, "#17141F"), (1, "#FFC83D")):
        c.create_polygon(*points, fill=colour, outline=colour, width=width, joinstyle="round",
                         tags="counter-sign")
    c.create_line(x+5, y+6, x+4, y+1, x-3, y+1, smooth=True, width=2, fill="#17141F")
    c.create_polygon(x-6, y+1, x, y-4, x, y+5, fill="#17141F")


def _pawn(c, x, y, unit, coat):
    # A small demo piece with a white sticker edge, not a game character.
    pixels = ("....wwww....", "..wwkkkkww..", ".wkkggggkkw.", "wkgggyygggkw",
              "wkgwwwwwwgkw", "wkwkkwwkkwkw", "wkwkkwwkkwkw", "wkwyykkyywkw",
              ".wkgwwwwgkw.", "wkgggyygggkw", "wkkgkkkkgkkw", ".www....www.")
    colours = dict(w="white", k=DARK, g=coat, y=GOLD)
    c.create_oval(x-6*unit, y+4*unit, x+6*unit, y+7*unit, fill="#876644", outline="")
    for i, line in enumerate(pixels):
        j = 0
        while j < len(line):
            k = j + 1
            while k < len(line) and line[k] == line[j]:
                k += 1
            if line[j] != ".":
                c.create_rectangle(x+(j-6)*unit, y+(i-6)*unit, x+(k-6)*unit, y+(i-5)*unit,
                                   fill=colours[line[j]], outline="")
            j = k


def _island(c, x, y, w, h):
    """Keep the busy shoreline outside the plate's reading area."""
    rounded(c, (x, y, x+w, y+h), 12, "#FFE6BB")
    for j in range(0, h-16, 32):
        for i in range((j//32 % 2)*32, w-24, 64):
            c.create_rectangle(x+8+i, y+8+j, x+min(w-8, i+40), y+min(h-8, j+40),
                               fill="#FFDFAC", outline="")
    bottom = y+h
    depth = min(h//5, 85)
    for lift, colour in ((0, "#EEAD70"), (7, "#FFF6CC"), (13, "#70CECA"), (27, "#5CBCC7")):
        if lift >= depth - 10:
            break
        edge = bottom-depth+lift
        c.create_polygon(x, bottom-10, x, edge, x+w*.21, edge+depth*.45, x+w*.4, edge+depth*.25,
                         x+w*.75, edge+depth*.61, x+w, edge, x+w, bottom-10, x+w, bottom, x+w, bottom, x, bottom,
                         x, bottom, smooth=True, fill=colour)
    for offset in range(45, w-24, 91):
        xx, yy = x+offset, bottom-10-(offset%3)*4
        c.create_line(xx-9, yy, xx+9, yy, fill="#AFF1DE", width=3, capstyle="round")
    if h < 260:
        return
    for cx, cy, unit in ((x+26, bottom-depth, 4), (x+w-29, bottom-depth, 4), (x+w-61, bottom-depth+5, 3)):
        c.create_oval(cx-5*unit, cy-unit, cx+5*unit, cy+unit, fill="#CF9362", outline="")
        c.create_rectangle(cx-unit, cy-5*unit, cx+unit, cy, fill="#965946", outline="")
        for i, colour in enumerate(("#C1613B", "#EF8348", "#FFB447", "#FFDC67")):
            size = (5-i)*unit
            rounded(c, (cx-size, cy-(9+i)*unit, cx+size, cy-(2+2*i)*unit), unit*2, colour)
    for sx, sy, size in ((.17, .34, 8), (.19, .31, 4), (.76, .27, 9), (.34, .77, 7), (.63, .76, 5)):
        _star(c, x+w*sx, y+h*sy, size, "white")


def _eye(c, x, y, shut, hover, openness, size):
    # SideColumnDraw: greys at rest, light face when hidden. The hit area never grows.
    ink, face, edge = (("#343434", "#DEDEDE", "#767676") if shut else
                       ("#9B9B9B", "#212121", "#898989"))
    s = size * (1.06 if hover else 1) / 56
    r = 26*s
    rounded(c, (x-r, y-r, x+r, y+r), 8*s, edge)
    r -= 3*s
    rounded(c, (x-r, y-r, x+r, y+r), 6*s, face)
    _text(c, x, y+12*s, "提示", round(13*s), ink)
    y -= 7*s
    high = max(1.5, 12*s*openness)
    c.create_polygon(x-16*s, y, x-6*s, y-high, x+6*s, y-high, x+16*s, y,
                     x+6*s, y+high, x-6*s, y+high, smooth=True, fill=ink)
    if openness > .45:
        pupil = 6*s*openness
        c.create_oval(x-6*s, y-pupil, x+6*s, y+pupil, fill=face, outline="")
        c.create_oval(x, y-pupil, x+4*s, y-s, fill=ink, outline="")
    if shut:
        for colour, line in ((face, 6), (ink, 3)):
            c.create_line(x-11*s, y+12*s, x+11*s, y-12*s, width=line*s, fill=colour)


def _text(c, x, y, text, size, ink, anchor="center", **options):
    return c.create_text(x, y, text=text, fill=ink, anchor=anchor,
                         font=("Microsoft YaHei UI", -size, "bold"), **options)


def _width(c, text, size):
    return int(c.tk.call("font", "measure", ("Microsoft YaHei UI", -size, "bold"), text))


def _outlined(c, x, y, text, size, fill, edge, weight=1):
    for dx, dy in ((-1,-1), (-1,1), (1,-1), (1,1), (0,-1), (0,1), (-1,0), (1,0)):
        _text(c, x+dx*weight, y+dy*weight, text, size, edge)
    _text(c, x, y, text, size, fill)


def _ellipsize(c, text, size, width):
    return fit_text(c, text, ("Microsoft YaHei UI", -size, "bold"), width)


def fit_text(widget, text, font, width):
    """Ellipsize at the actual font width used by the current Tk display."""
    def fits(s):
        return int(widget.tk.call("font", "measure", font, "-displayof", widget, s)) <= width

    if fits(text):
        return text
    lo, hi = 0, len(text)
    while hi - lo > 1:
        mid = (hi + lo) // 2
        if fits(text[:mid] + "…"):
            lo = mid
        else:
            hi = mid
    return text[:lo] + "…"


class Preview:
    """Preview-only switches, separate from the author's editable control defaults."""

    def __init__(self, parent, design, font, game=None, *, edit_control=None):
        import tkinter as tk
        from tkinter import ttk
        from .visual_editor import bind_scrolling

        self.design = design
        self.font = font
        bold = (*font, "bold")
        self.game = game
        self.polling = None
        self.page = page = ttk.Frame(parent, padding=10)
        self.tabs = parent if isinstance(parent, ttk.Notebook) else None
        if self.tabs is not None:
            parent.add(page, text="场景预览")
        else:
            page.pack(fill="both", expand=True)
        self.overrides = {}
        self.folded = self.hover = False
        self.blink = None
        self.hit = None
        self.delay = self.pressed = None
        self.tip = self.held = False
        self.tip_target = None
        self.warm_until = 0
        self.tag_spots = {}
        self.plate_spots = {}
        self.cards = []
        self.spaces = {}
        self.highlighted = self.socket = None
        self.actor = self.position = self.drag = None
        self.seats = list(range(4))
        self.focused = False
        self.focus_seat = 0
        self.scene = tk.StringVar(page, value="Battle")
        self.map = tk.StringVar(page, value=next(iter(MAPS)))
        self.monster = tk.StringVar(page, value=next(iter(MONSTERS)))
        self.use_art = tk.BooleanVar(page, value=True)
        self.peers = tk.BooleanVar(page)
        self.credit = tk.BooleanVar(page)
        self.warning = tk.BooleanVar(page)
        self.target_me = tk.BooleanVar(page)
        self.moving = tk.BooleanVar(page)
        self.forks = tk.BooleanVar(page)
        self.fork_ranks = tk.BooleanVar(page, value=True)
        self.skill = tk.StringVar(page, value="cooling")
        self.counter = tk.BooleanVar(page)
        self.mobile, self.covered, self.legacy, self.stats = (tk.BooleanVar(page) for _ in range(4))
        bar = ttk.Frame(page)
        bar.pack(fill="x", pady=(0, 10))
        for key, title in SCENES.items():
            tk.Radiobutton(bar, text=title, value=key, variable=self.scene, indicatoron=False,
                           command=self.refresh, font=bold, relief="flat", offrelief="flat",
                           borderwidth=0, cursor="hand2", highlightthickness=1, highlightcolor="#6246AE",
                           background="#F7F6FA", highlightbackground="#F7F6FA", activebackground="#E8E3F8",
                           selectcolor="#DED5F7", foreground=PLATE, padx=10, pady=4).pack(side="left")
        self.sample = ttk.Combobox(bar, state="readonly", width=9, font=font)
        self.sample.pack(side="left", padx=12)
        self.sample.bind("<<ComboboxSelected>>", self._change_sample)
        source = ttk.Menubutton(bar, text="画面素材", style="Art.TMenubutton")
        ttk.Style(page).configure("Art.TMenubutton", font=font, width=0, padding=(7, 4), arrowsize=5, arrowpadding=3)
        menu = tk.Menu(source, tearoff=False, font=font)
        source.configure(menu=menu)
        menu.add_checkbutton(label="使用本机素材", variable=self.use_art, command=self.paint)
        menu.add_command(label="重新从游戏读取", command=lambda: self._choose("game"))
        menu.add_command(label="读取条件与安装说明…", command=self._requirements)
        menu.add_separator()
        for label, key in (("选择棋盘截图…", "board"), ("选择立绘与地格目录…", "public"),
                           ("选择棋子与名牌目录…", "pieces"), ("还原素材来源", None)):
            menu.add_command(label=label, command=lambda name=key: self._choose(name))
        source.pack(side="right", padx=(12, 0))
        ttk.Checkbutton(bar, text="手机宽度", variable=self.mobile, command=self.paint,
                        style="Designer.TCheckbutton").pack(side="right")
        footer = ttk.Frame(page)
        footer.pack(side="bottom", fill="x", pady=(6, 0))
        self.locator = Locator(self, footer, SCENES, edit_control) if edit_control else None
        self.note = ttk.Label(footer, text="", foreground="#655D78", width=1, font=("Microsoft YaHei UI", -13))
        self.note.pack(side="left", fill="both", expand=True)
        side = ttk.Frame(page, width=220)
        side.pack(side="right", fill="y", padx=(14, 0))
        side.pack_propagate(False)
        self.tight = None
        side.bind("<Configure>", self._fit_options)
        def heading(title):
            widget = ttk.Label(side, text=title, font=bold, foreground=DARK)
            widget.pack(anchor="w", pady=(4, 8))
            return widget
        self.state_title = heading("对局状态")
        self.battle_options = ttk.Frame(side)
        self.battle_options.pack(fill="x")
        targets = ttk.Frame(self.battle_options)
        targets.pack(fill="x", pady=(0, 4))
        ttk.Label(targets, text="怪物目标", font=font).pack(side="left", padx=(0, 6))
        self.target_buttons = []
        for value, label, tint in ((0, "1P 队友", "#DED5F7"), (1, "2P 自己", "#FFBBC2")):
            button = tk.Radiobutton(targets, text=label, value=value, variable=self.target_me,
                                    indicatoron=False, command=self._change_badge, font=bold,
                                    relief="flat", offrelief="flat", borderwidth=0, cursor="hand2",
                                    background="#F7F6FA", foreground=PLATE, selectcolor=tint,
                                    activebackground=tint, highlightthickness=1, highlightcolor="#6246AE",
                                    highlightbackground="#F7F6FA", padx=2, pady=2)
            button.pack(side="left", expand=True, fill="x")
            self.target_buttons.append(button)
        flags = ttk.Frame(self.battle_options)
        flags.pack(fill="x")
        self.battle_tools = []
        for index, (label, variable) in enumerate((("展开统计", self.stats), ("弹窗遮挡", self.covered),
                                                    ("旧核心兼容", self.legacy), ("模拟移动", self.moving))):
            button = ttk.Checkbutton(flags, text=label, variable=variable, command=self.paint,
                                     style="Designer.TCheckbutton")
            button.grid(row=index//2, column=index%2, sticky="w", padx=(0, 6), pady=3)
            self.battle_tools.append(button)
        self.battle_actions = actions = ttk.Frame(self.battle_options)
        actions.pack(fill="x", pady=(8, 12))
        status = ttk.Menubutton(actions, text="技能与箭头", style="Art.TMenubutton")
        self.status_menu = tk.Menu(status, tearoff=False, font=font)
        for state, label in _SKILL_STATES.items():
            self.status_menu.add_radiobutton(label=label, variable=self.skill, value=state, command=self._change_badge)
        self.status_menu.add_separator()
        self.status_menu.add_checkbutton(label="可以反击", variable=self.counter, command=self._change_badge)
        self.status_menu.add_separator()
        self.status_menu.add_checkbutton(label="模拟分叉箭头", variable=self.forks, command=self._change_badge)
        self.status_menu.add_checkbutton(label="显示箭头序号", variable=self.fork_ranks, command=self._change_badge)
        status.configure(menu=self.status_menu)
        status.pack(side="left", fill="x", expand=True)
        self.battle_tools.append(status)
        self.fold = ttk.Button(actions, text="收起提示", command=self.toggle, style="Designer.TButton")
        self.fold.pack(side="right", fill="x", expand=True, padx=(6, 0))
        self.board_map = ttk.Combobox(self.battle_options, state="readonly", textvariable=self.map, values=tuple(MAPS),
                                     font=font, width=12)
        self.board_map.bind("<<ComboboxSelected>>", self._change_map)
        for combo in (self.sample, self.board_map):
            for event in ("<MouseWheel>", "<Button-4>", "<Button-5>"):
                combo.bind(event, lambda _: "break")
        self.room_options = ttk.Frame(side)
        for label, variable in (("模拟内置徽章", self.peers), ("模拟信誉标记", self.credit), ("模拟信誉提醒", self.warning)):
            ttk.Checkbutton(self.room_options, text=label, variable=variable, command=self._change_badge,
                            style="Designer.TCheckbutton").pack(anchor="w", pady=2)
        ttk.Label(self.room_options, text="标记显示在卡片上，提醒显示在顶端。分数为示例，不查询玩家。",
                  wraplength=200, foreground="#655D78", font=("Microsoft YaHei UI", -13)).pack(
                      anchor="w", pady=(2, 14))
        self.divider = ttk.Separator(side)
        self.divider.pack(fill="x")
        self.switch_heading = heading("试用开关")
        self.restore = ttk.Button(side, text="还原预览状态", command=self.reset, style="Designer.TButton")
        self.restore.pack(side="bottom", fill="x", pady=(10, 0))
        self.source_note = ttk.Label(side, wraplength=205, foreground="#655D78", font=("Microsoft YaHei UI", -13))
        self.source_note.pack(side="bottom", anchor="w", pady=(10, 0))
        self.switch_area = view = tk.Canvas(side, width=1, height=1, highlightthickness=0,
                                           background=ttk.Style(page).lookup("TFrame", "background"))
        scroll = ttk.Scrollbar(side, command=view.yview)

        def scroll_switches(first, last):
            scroll.set(first, last)
            if float(first) <= 0 and float(last) >= 1:
                if scroll.winfo_manager():
                    scroll.pack_forget()
            elif not scroll.winfo_manager():
                scroll.pack(side="right", fill="y", before=view)

        view.configure(yscrollcommand=scroll_switches)
        view.pack(fill="both", expand=True)
        self.list = ttk.Frame(view)
        slot = view.create_window(0, 0, anchor="nw", window=self.list)
        view.bind("<Configure>", lambda e: view.itemconfigure(slot, width=e.width))
        self.list.bind("<Configure>", lambda _: view.configure(scrollregion=view.bbox("all")))
        bind_scrolling(view, self.list)
        self.canvas = c = tk.Canvas(page, width=1, height=1, background=DARK, highlightthickness=0, takefocus=True)
        self.art = None
        c.pack(fill="both", expand=True)
        c.bind("<Configure>", self.paint)
        c.bind("<Motion>", self._motion)
        c.bind("<Leave>", lambda _: self._stop_pointer())
        c.bind("<Unmap>", self._cancel)
        c.bind("<ButtonPress-1>", self._press)
        c.bind("<ButtonRelease-1>", self._release)
        c.bind("<FocusIn>", lambda _: self._focus(True))
        c.bind("<FocusOut>", lambda _: self._focus(False))
        for key in ("Left", "Right", "Up", "Down", "Home", "space", "Return"):
            c.bind("<KeyPress-" + key + ">", self._key)
        c.bind("<Destroy>", self._destroy)

    def _fit_options(self, event):
        # Preserve a usable row of trial switches even when a map and the
        # two-line source notice are visible on a short, high-DPI screen.
        tight = event.height < 427
        if self.tight == tight:
            return
        self.tight = tight
        for heading in (self.state_title, self.switch_heading):
            heading.pack_configure(pady=(0, 3) if tight else (4, 8))
        for widget in (self.restore, self.source_note):
            widget.pack_configure(pady=(4 if tight else 10, 0))
        self.battle_actions.pack_configure(pady=(3, 5) if tight else (8, 12))
        for flag in self.battle_tools[:4]:
            flag.grid_configure(pady=1 if tight else 3)
        if self.board_map.winfo_manager():
            self.board_map.pack_configure(pady=(0, 4 if tight else 10))

    def _change_sample(self, event):
        if self.scene.get() == "Battle":
            self._change_badge()
        else:
            self._change_map(event)

    def _change_map(self, _):
        self._stop_pointer(False)
        self.position = self.socket = None
        self.paint()

    def _disconnect(self):
        if self.polling is not None:
            self.canvas.after_cancel(self.polling)
            self.polling = None
        if self.art:
            self.art.close()

    def _destroy(self, event):
        self._cancel(event)
        self._disconnect()

    def _poll(self):
        self.polling = None
        # A late portrait must not draw against a stale selection or switch list.
        # Re-entering the tab refreshes the form first, then resumes pending reads.
        if self.tabs is not None and self.tabs.select() != str(self.page):
            return
        reader = self.art.reader
        if reader and reader.poll():
            self.paint()
        elif reader and (reader.pending or not (reader.label or reader.error)):
            self.polling = self.canvas.after(60, self._poll)

    def _requirements(self):
        from tkinter import messagebox
        import sys
        parent = self.page.winfo_toplevel()
        if (Path(sys.executable).parent / "python314._pth").is_file():
            messagebox.showinfo("Windows x64 便携版",
                "已随 SDK 提供 Python、Tk、Pillow 和 UnityPy。请保持 runtime 与 tools 在同一目录下。\n\n"
                "游戏目录可以留空。预览只读本机素材。如果组件缺失，请重新完整解压 SDK。", parent=parent)
            return
        # Use the current Python, even if the SDK runs in a virtual environment.
        python = Path(sys.executable)
        if python.name.lower() == "pythonw.exe":
            python = python.with_name("python.exe")
        command = "& '" + str(python).replace("'", "''") + "' -m pip install Pillow UnityPy==1.25.0"
        if messagebox.askyesno("读取本机素材",
                "游戏目录可以留空。预览会查找本机 Steam 游戏库和常见的 TapTap 安装目录。\n\n"
                "预览游戏图片需要 Pillow 和 UnityPy。缺少组件时，可以复制下方命令到 PowerShell，"
                "自行安装后重开工具。复制不会执行命令。\n\n" + command + "\n\n复制安装命令吗？",
                parent=parent, default="no"):
            parent.clipboard_clear()
            parent.clipboard_append(command)

    def _choose(self, group):
        from tkinter import filedialog, messagebox
        if group is None or group == "game":
            self._disconnect()
            self.art = Art.automatic(self.canvas) if group == "game" else Art(self.canvas)
        else:
            parent = self.page.winfo_toplevel()
            if group == "board":
                path = filedialog.askopenfilename(parent=parent, title="选择不含个人信息的棋盘截图",
                                                  filetypes=[("本地图片", "*.png *.jpg *.jpeg *.webp")])
            else:
                path = filedialog.askdirectory(parent=parent, mustexist=True, title=(
                    "选择含 catalog 和 platform-tiles 的 public 目录" if group == "public"
                    else "选择含 g1072.png 等棋子图的目录"))
            if not path:
                return
            candidate = Art(self.canvas, {**self.art.paths, group: Path(path)})
            if group == "board":
                candidate.paths.pop("frame", None)
                candidate.paths.pop("anchor", None)
                valid = candidate.source("board", None) is not None
            elif group == "public":
                valid = any(candidate.source("catalog", role[1]) for role in ROLES)
            else:
                valid = any(candidate.source("pieces", name) for name in MONSTERS.values())
            if not valid:
                messagebox.showwarning("画面素材", candidate.reason or "找不到可读取的本机素材，已保留原画面。", parent=parent)
                return
            self._disconnect()
            self.art = candidate
        self.position = self.socket = None
        self.use_art.set(True)
        self.refresh()

    def _on_piece(self, event):
        fx, fy, height, *_ = self.actor
        if self.dummy:
            extent = 6 * max(3, int(height/18)) + 3
            return abs(event.x-fx) <= extent and abs(event.y-fy+height*.27) <= extent
        # A cropped sprite can still be mostly transparent near its feet or
        # tail. Let a click on the visible tile pass through those pixels.
        return self.art.on_piece(event.x, event.y)

    def _target(self, e):
        if self.hit and max(abs(e.x-self.hit[0]), abs(e.y-self.hit[1])) <= self.size/2:
            return "eye"
        if self.locator and self.cards:
            hit = self.locator.hit(e)
            if hit:
                return hit
        for i, (l, t, r, b) in enumerate(self.cards):
            if l <= e.x <= r and t <= e.y <= b:
                return i
        if self.actor and not self.covered.get():
            def contains(rect):
                l, t, r, b = rect
                return l <= e.x <= r and t <= e.y <= b
            if self.stats_box and contains(self.stats_box):
                return None
            if (self.plate and contains(self.plate)) or (self.walk_box and contains(self.walk_box)):
                return "plate"
            if self._on_piece(e):
                return "piece"
            for token, (box, _) in self.tag_spots.items():
                if contains(box):
                    return token
            if self.locator:
                hit = self.locator.hit(e)
                if hit:
                    return hit
            if any(contains(rect) for rect in self.reserved):
                return None
            for key, (px, py, radius) in self.spaces.items():
                if (e.x-px)**2 + ((e.y-py)/.75)**2 <= radius**2:
                    return key
        return None

    def _move_piece(self, fx, fy):
        _, _, tall, x, y, w, h = self.actor
        self.socket = None
        self.position = (max(tall*.68, min(w-tall*.68, fx-x))/w,
                         max(tall+14, min(h-14, fy-y))/h)
        self.paint()

    def _swap(self, seat):
        # Rotate to an unused portrait. Keep all four seats distinct.
        current = self.seats[seat]
        self.seats[seat] = next((current+i) % len(ROLES) for i in range(1, len(ROLES))
                                if (current+i) % len(ROLES) not in self.seats)
        self.paint()

    def _focus(self, active):
        self.focused = active
        if not active:
            self._stop_pointer(False)
        if self.canvas.winfo_ismapped():
            self.paint()

    def _key(self, event):
        if self.pressed is not None or event.state & (0x4 | 0x8 | 0x20000):
            return
        key = event.keysym
        arrow = {"Left": (-1, 0), "Right": (1, 0), "Up": (0, -1), "Down": (0, 1)}
        self._stop_pointer(False)
        if self.cards:
            if key == "Home":
                self.focus_seat = 0
            elif key in arrow:
                dx, dy = arrow[key]
                stride = 1 if self.cards[0][1] == self.cards[2][1] else 2
                self.focus_seat = (self.focus_seat + dx + dy*stride) % 4
            self.highlighted = self.focus_seat
            if key in ("space", "Return"):
                self._swap(self.focus_seat)
            else:
                self.paint()
        elif self.actor and not self.covered.get():
            if key in ("space", "Return"):
                self.toggle()
            elif key == "Home":
                self.position = self.socket = None
                self.paint()
            else:
                dx, dy = arrow[key]
                step = 1 if event.state & 1 else 10
                self._move_piece(self.actor[0]+dx*step, self.actor[1]+dy*step)
        return "break"

    def _motion(self, e):
        if self.drag is not None and self.actor is not None:
            dx, dy = self.drag
            self._move_piece(e.x+dx, e.y+dy)
            return
        key = self._target(e)
        if self.pressed is not None and key != self.pressed:
            self._stop_pointer()
        target = key if key == "eye" or key in self.tag_spots else None
        if key == "plate":
            target = next((token for token, ((l, t, r, b), *_) in self.plate_spots.items()
                           if l <= e.x <= r and t <= e.y <= b), None)
        if target != self.tip_target:
            self._stop_pointer()
            if target:
                self.tip_target = target
                self.hover = target == "eye"
                if not self.mobile.get() and time.monotonic() < self.warm_until:
                    self._explain()
                else:
                    self.paint()
                    if not self.mobile.get():
                        self.delay = self.canvas.after(180, self._explain)
        highlight = key if isinstance(key, (tuple, int, ControlHit)) else None
        if self.highlighted != highlight:
            self.highlighted = highlight
            self.paint()
        self.canvas.configure(cursor="fleur" if key == "piece" else "hand2" if key is not None else "")

    def _explain(self):
        self.delay = None
        if self.hit and (self.hover or self.tip_target in self.tag_spots or self.tip_target in self.plate_spots):
            self.tip = True
            self.held = self.pressed is not None and self.mobile.get()
            self.paint()

    def _stop_pointer(self, repaint=True):
        if self.tip and not self.mobile.get():
            self.warm_until = time.monotonic()+.4
        if self.delay is not None:
            self.canvas.after_cancel(self.delay)
        changed = self.tip_target is not None or self.highlighted is not None or self.pressed == "plate"
        self.tip_target = None
        self.pressed = self.delay = self.drag = None
        self.highlighted = None
        self.hover = self.tip = self.held = False
        if repaint and changed:
            self.paint()

    def _press(self, e):
        self.canvas.focus_set()
        self._motion(e)
        self.pressed = self._target(e)
        if self.pressed == "piece":
            self.drag = self.actor[0]-e.x, self.actor[1]-e.y
        if self.pressed == "plate":
            self.paint()
        if self.tip_target and self.mobile.get():
            self.delay = self.canvas.after(400, self._explain)

    def _release(self, e):
        key = self._target(e)
        accepted = key is not None and key == self.pressed and not self.held
        self._stop_pointer()
        if not accepted or key in ("piece", "plate") or key in self.tag_spots:
            return
        if isinstance(key, ControlHit):
            self.locator.edit(key.index)
        elif key == "eye":
            self.toggle()
        elif isinstance(key, tuple):
            self.position, self.socket = None, key
            self.paint()
        else:
            self.focus_seat = key
            self._swap(key)

    def _cancel(self, _=None):
        self._stop_pointer(False)
        self.warm_until = 0
        if self.blink is not None:
            self.canvas.after_cancel(self.blink)
            self.blink = None

    def toggle(self):
        if self.hit is None:
            return
        self._cancel()
        self.folded = not self.folded
        self.started = time.monotonic()

        def step():
            self.blink = None
            if time.monotonic() - self.started < .2:
                self.blink = self.canvas.after(16, step)
            self.paint()

        step()

    def _change_badge(self):
        self._stop_pointer(False)
        self.paint()

    def reset(self):
        self._cancel()
        self.focus_seat = 0
        if self.locator:
            self.locator.clear()
        self.folded = False
        self.position = self.socket = None
        self.seats = list(range(4))
        self.map.set(next(iter(MAPS)))
        self.monster.set(next(iter(MONSTERS)))
        self.covered.set(False)
        self.stats.set(False)
        self.peers.set(False)
        self.credit.set(False)
        self.warning.set(False)
        self.target_me.set(False)
        self.moving.set(False)
        self.forks.set(False)
        self.fork_ranks.set(True)
        self.skill.set("cooling")
        self.counter.set(False)
        self.legacy.set(False)
        self.mobile.set(False)
        self.overrides.clear()
        self.refresh()

    def refresh(self):
        import tkinter as tk
        from tkinter import ttk
        self._cancel()
        self.canvas.configure(cursor="")
        board = self.scene.get() == "Battle"
        self.state_title.configure(text="对局状态" if board else "角色卡")
        active, inactive = ((self.battle_options, self.room_options) if board
                            else (self.room_options, self.battle_options))
        inactive.pack_forget()
        active.pack(before=self.divider, fill="x")
        self.sample.configure(textvariable=self.monster if board else self.map,
                              values=tuple(MONSTERS if board else MAPS))
        for widget in self.list.winfo_children():
            widget.destroy()
        rows = self.design["controls"]
        options = [row for row in rows if row["kind"] in ("quick", "toggle")]
        self.overrides = {row["key"]: self.overrides[row["key"]] for row in options if row["key"] in self.overrides}
        self.values = {}
        for row in options:
            key = row["key"]
            value = self.values[key] = tk.BooleanVar(self.list, value=self.overrides.get(key, row["default"]))
            label = _ellipsize(self.canvas, row["text"] or key, 16, 158)
            ttk.Checkbutton(self.list, text=label, variable=value, style="Designer.TCheckbutton",
                            command=lambda k=key: self._switch(k)).pack(anchor="w", pady=4)
        if not options:
            ttk.Label(self.list, text="未添加开关", font=self.font).pack(anchor="w")
        for tool in self.battle_tools:
            tool.state(["!disabled" if self.scene.get() == "Battle" else "disabled"])
        if self.locator:
            self.locator.refresh()
        self.paint()

    def _switch(self, key):
        self.overrides[key] = self.values[key].get()
        self.paint()

    def paint(self, _event=None):
        c = self.canvas
        w, h = c.winfo_width(), c.winfo_height()
        if not hasattr(self, "values"):
            return
        if self.art is None:
            self.art = Art(c)
        self.art.enabled = self.use_art.get()
        c.delete("all")
        self.art.begin()
        if self.locator:
            self.locator.begin()
        self.cards.clear()
        self.tag_spots.clear()
        self.plate_spots.clear()
        self.tape_box = None
        self.fork_origin = None
        self.spaces.clear()
        self.actor = None
        self.plate = self.walk_box = self.plate_tip_box = None
        self.hit = None
        self.obstructed = self.stats_collision = False
        self.dummy = False
        if w < 315 or h < 285:
            self._stop_pointer(False)
            self.fold.configure(state="disabled")
            self.note.configure(text="请放大窗口查看场景")
            return
        if self.art.enabled:
            self.art.connect(self.game)
        else:
            self._disconnect()
        scene = self.scene.get()
        is_board = scene == "Battle"
        covered = is_board and self.covered.get()
        narrow = self.mobile.get()
        width = min(w-24, 370) if narrow else w-24
        x, y = (w-width)//2, 42
        end = h-14
        _star(c, 24, 21, 10, GOLD)
        _text(c, 43, 21, SCENES[scene], 15, "white", "w")
        controls = self.design["controls"]
        rows = visible(controls, scene, {k: v.get() for k, v in self.values.items()},
                       folded=self.folded, covered=covered, legacy=self.legacy.get())
        if is_board:
            excess = self._board(x, y, width, end-y, rows, covered)
        else:
            excess = self._room(x, y, width, end-y, rows)
        reader = self.art.reader
        if reader and self.polling is None and (reader.pending or not (reader.label or reader.error)):
            self.polling = c.after(60, self._poll)
        if is_board and self.real_board:
            origin = "实机底图"
        elif self.art.from_game:
            origin = reader.label + (" · 地图预览" if is_board and self.mini_board else " · 本机素材")
        else:
            origin = "本机图库" if self.art.frame else "示意画面"
        if is_board and self.art.enabled and not self.real_board and (
                self.mini_board or (reader and reader.label) or self.board_map.winfo_manager()):
            if not self.board_map.winfo_manager():
                self.board_map.pack(fill="x", pady=(0, 4 if self.tight else 10))
        else:
            self.board_map.pack_forget()
        detail = "仅在本页试用。素材留在本机，数值与布局供预览。"
        if self.art.enabled and (not self.art.Image or (reader and "UnityPy" in reader.error)):
            detail = "缺少读图组件。在「画面素材」查看安装说明。"
        elif reader and reader.error:
            detail = reader.error + "。可继续使用本机图片或示意画面。"
        elif reader and reader.pending:
            detail = "正在读取游戏素材，可继续编辑。"
        elif reader and self.dummy:
            detail = "当前版本未找到这只怪物的图片，暂用训练木偶。"
        elif is_board and self.art.from_game and not self.real_board:
            detail = "棋盘取自地图预览图，地格类型和数值为示例。" if self.mini_board else "地图缺失，使用示意棋盘。"
        if is_board and self.forks.get() and not covered and not self.folded and not (reader and reader.error):
            detail = ("分叉方向与序号仅为示例，右栏眼睛可一起收起。"
                      if self.fork_origin else "分叉示例空间不足，请移动怪物或放大预览。")
        self.source_note.configure(text=detail)
        source = origin + ("   /   手机" if narrow else "   /   电脑")
        _text(c, w-18, 21, source, 12, LILAC, "e")
        if self.focused:
            c.create_rectangle(1, 1, w-2, h-2, outline=GOLD, width=2, tags="keyboard-focus")
            keys = ("方向键移动   ·   Home 归位   ·   空格收放" if is_board
                    else "方向键选座   ·   空格换人")
            if not covered and w > 155 + _width(c, source, 12) + _width(c, keys, 12):
                _text(c, 132, 21, keys, 12, GOLD, "w")
        self.fold.configure(text="恢复提示" if self.folded else "收起提示",
                            state="normal" if self.hit else "disabled")
        # A room has no eye button. Preserve the hovered seat and mouse press
        # while a background portrait finishes loading between press and release.
        if is_board and (not self.hit or (self.tip_target and not self.hover and
                         self.tip_target not in self.tag_spots and self.tip_target not in self.plate_spots)):
            self._stop_pointer(False)
            c.configure(cursor="")
        note = f"符合显示条件的控件有 {len(rows)} 项" if rows else "当前没有可见控件，请核对场景和关联开关"
        if covered:
            note = "弹窗打开时，怪物名牌上的插件提示暂时隐藏"
        elif is_board and self.legacy.get():
            note = "旧核心仍显示怪物提示，但右栏仅收起内置内容"
        elif is_board and self.folded:
            note = ("已收起怪物提示和分叉箭头" if self.forks.get() else "已收起怪物提示") + "，再次点击右栏眼睛可恢复"
        elif self.obstructed:
            note = "名牌空间不足，已避让统计面板" if self.stats_collision else "名牌空间不足，已暂时隐藏插件提示"
        elif is_board:
            note += "   ·   " + ("点格或拖动怪物" if self.spaces else "拖动怪物检查避让")
            note += "，" + ("长按" if narrow else "悬停") + "名牌看详情，按住看攻防"
        else:
            note += "   ·   点击角色卡可换人"
        if is_board and self.tag_spots and not covered:
            note += "   ·   " + ("长按" if narrow else "悬停") + "省略的徽章查看详情"
        elif excess:
            note += "   ·   预览空间不足，部分内容已省略"
        if self.locator:
            note = self.locator.annotate(note)
        self.note.configure(text=self.art.reason if self.art.enabled and self.art.reason else note,
                            wraplength=max(240, w-110 if self.locator else w+200))

    def _credit_warning(self, mid, top, w):
        """CreditGuard's crimson die-cut plate. No real player or score is implied."""
        c = self.canvas
        small = w < 500
        half = min(w//2-14, 180 if small else 209)
        left, right = mid-half, mid+half
        bottom = top+(60 if small else 42)
        cy = (top+bottom)//2
        rounded(c, (left-4, top-4, right+4, bottom+4), 15, "white")
        rounded(c, (left-2, top-2, right+2, bottom+2), 13, "#17141F")
        rounded(c, (left, top, right, bottom), 11, "#F0323C")
        for i in range(3):
            for dx in range(9+i%2*4, int(half*2)-6, 8):
                c.create_oval(left+dx, bottom-5-i*6, left+dx+2, bottom-3-i*6, fill="#CE2B37", outline="")
        c.create_oval(left+13, cy-12, left+37, cy+12, fill="#FFF6E2", outline="#661E2C", width=2)
        _text(c, left+25, cy, "!", 18, "#B72131")
        _text(c, left+48, cy-10 if small else cy, "低信誉风险警告", 16, "white", "w")
        _text(c, left+48 if small else right-16, cy+11 if small else cy,
              "预览示例  ·  不涉及真实玩家", 13, "#FFF1DE", "w" if small else "e")
        return bottom

    def _credit_mark(self, seat, x, y, box, risky):
        """CreditGuard sample using the host's Mint, Sky, Amber and Crimson plates."""
        c = self.canvas
        l, t, r, b = box
        l, t, r, b = x+l, y+t, x+r, y+b
        face, edge, ink, score = (
            ("#1E4B43", "#1FB886", "#92F7CE", "96"),
            ("#1E4B43", "#1FB886", "#92F7CE", "93"),
            ("#234264", "#2AA0EC", "#9BD9FF", "86"),
            ("#5E3619", "#F27A1A", "#FFE5A6", "78"),
        )[seat]
        if risky:
            face, edge, ink, score = "#F0323C", "#FFF4DD", "#FFF4DD", "62"
        size = 12 if b-t < 25 or r-l < 90 else 14
        labels = (("低信誉警告 · 62分", "低信誉 62", "低信誉", "风险") if risky else
                  (f"信誉 {score} · 拔线 0%", f"信誉 {score}", score))
        caption = next((s for s in labels if _width(c, s, size) <= r-l-26), None)
        rounded(c, (l-1, t-1, r+1, b+1), 9, "#17141F")
        rounded(c, (l+1, t+1, r-1, b-1), 8, face, outline=edge, width=1, tags=f"credit-{seat}")
        cy = (t+b)//2
        if caption is None:
            short = next((s for s in labels if _width(c, s, size) <= r-l-10), labels[-1])
            _text(c, (l+r)//2, cy, short, size, ink)
            return
        if risky:
            _text(c, l+11, cy, "!", size+1, ink)
        else:
            _star(c, l+11, cy, 6, ink)
        _text(c, (l+r+12)//2, cy, caption, size, ink)

    def _card_providers(self, i, badges, width, limit, hero, credit_box, compact):
        c = self.canvas
        # PlayerCardBadgeHost sorts built-in providers (20, 25) before SDK badges (100+).
        stack = []
        if self.peers.get():
            stack.append(("组队", "#084045", "#33E0DB", "white") if i < 2 else
                         ("单排", "#1F2430", "#73859E", "#C7D6E6"))
            if i in (0, 3):
                stack.append(("星枢在线", "#0F3875", "#6BD9FF", "white"))
        builtins = len(stack)
        stack.extend((text, PLATE if tone != "plain" else "#172438",
                      INK[tone] if tone != "plain" else "#38C7F2", INK[tone])
                     for _, _, text, tone in badges)
        flow = hero and credit_box is not None
        size = 12 if compact else 14 if flow else 15
        pad = 14 if flow else 16
        widths = [max(42 if compact else 48, _width(c, text, size)+pad) for text, *_ in stack]
        boxes = list(card_badges(width, limit, widths, hero, credit_box, compact))
        return builtins, stack, size, pad, boxes

    def _room(self, x, y, w, h, rows):
        c = self.canvas
        mid = x+w//2
        map_id = MAPS[self.map.get()]
        banners = [r for r in rows if r[1] == "banner"]
        badges = [r for r in rows if r[1] == "badge"]
        hero = self.scene.get() == "HeroSelect"
        warning, credit = self.warning.get(), self.credit.get()
        warning_bottom = 18 + (60 if w < 500 else 42) if warning else 0
        layout = room_layout(w, h, hero, len(banners), warning_bottom, credit)
        cropped = len(layout.banners) < len(banners)
        head = layout.head
        rounded(c, (x, y, x+w, y+h), 10, "#DDD8EE")
        self.art.draw("catalog", "UT_MapScene_"+map_id, mid, y, w, head+22, cover=True, anchor="n")
        title_visible = (head >= 46 and (not warning or w >= 730)
                         and (not layout.banners or layout.banners[0] >= 46 or w >= 500))
        if title_visible:
            title = self.map.get()
            rounded(c, (x+12, y+10, x+134, y+40), 15, PLATE, outline="white")
            _star(c, x+28, y+25, 8, GOLD)
            _text(c, x+43, y+25, title, 15, "white", "w")
        if warning:
            self._credit_warning(mid, y+18, w)
        font = 15 if hero else 16
        for dy, (index, _, text, tone) in zip(layout.banners, banners):
            shown = _ellipsize(c, text, font, w-(310 if title_visible and dy < 46 else 56))
            cropped |= shown != text
            half = max(48, _width(c, shown, font)+24)/2
            box = (mid-half, y+dy, mid+half, y+dy+layout.banner_height)
            rounded(c, box, layout.banner_height*.45, PLATE if tone != "plain" else "#141F33",
                    outline=INK[tone] if tone != "plain" else "#38C7F2", width=1, tags="room-banner")
            _text(c, mid, y+dy+layout.banner_height/2, shown, font, INK[tone] if tone != "plain" else "#EBF7FF")
            if self.locator:
                self.locator.record(index, box, shown != text)
        left, top, right, bottom = layout.cards[0]
        tall = bottom-top+layout.gap
        compact = tall < 150
        bar_height = min(34, max(21, tall//5))
        credit_box = credit_rect(right-left, hero, compact) if credit else None
        overlays = [self._card_providers(i, badges, right-left, bottom-top-bar_height-4, hero, credit_box, compact)
                    for i in range(4)]
        occupied = max([credit_box[3] if credit else 0] + [box[3] for *_, boxes in overlays for box in boxes])
        for i, (left, top, right, bottom) in enumerate(layout.cards):
            cx, r = x+(left+right)//2, (right-left)//2
            top, bottom = y+top, y+bottom
            self.cards.append((cx-r, top, cx+r, bottom))
            name, portrait, pixel, _ = ROLES[self.seats[i]]
            accent = ("#EF5570", "#6BBE28", "#3B8CDE", "#F6A42F")[i]
            tint = ("#FFCCD4", "#DAF0A9", "#BDDEFF", "#FFE6A5")[i]
            rounded(c, (cx-r, top+3, cx+r, bottom+3), 9, "#968DAF")
            hot = self.highlighted == i
            rounded(c, (cx-r, top, cx+r, bottom), 9, GOLD if hot else "white")
            rounded(c, (cx-r+4, top+4, cx+r-4, bottom-4), 6, tint)
            bar = bottom-bar_height
            builtins, stack, size, pad, boxes = overlays[i]
            flow = hero and credit
            # Reserve the actual painted chip rows. In a short two-row grid the
            # left slot remains usable even with several provider badges.
            portrait_top = top+5
            portrait_w = 2*r-10
            portrait_x = cx
            if flow and bar-top-occupied < 62:
                portrait_w = max(24, credit_box[0]-10)
                portrait_x = cx-r+6+portrait_w//2
            elif flow:
                portrait_top = top+occupied-5
                portrait_w = min(portrait_w, int((bar-portrait_top)*1.42))
            elif compact and credit_box and credit_box[0] >= 40 and all(box[0] >= credit_box[0] for box in boxes):
                # On short waiting-room cards the left slot can use the full
                # height. Tucking art below the credit plate would leave ~20 px.
                portrait_w = min(credit_box[0]-10, bar-portrait_top)
                portrait_x = cx-r+5+(credit_box[0]-10)//2
            else:
                if credit_box:
                    portrait_top = min(bar-22, top+credit_box[3]+3)
                if compact or (stack and r < 90):
                    portrait_w = min(portrait_w, max(24, int((bar-portrait_top)*1.23)))
                    if boxes:
                        portrait_w = min(portrait_w, max(24, min(box[0] for box in boxes)-6))
                        portrait_x = cx-r+6+portrait_w//2
            cy = (portrait_top+bar)//2
            ring = max(7, min(portrait_w//2-3, (bar-portrait_top-4)//2))
            c.create_oval(portrait_x-ring, cy-ring, portrait_x+ring, cy+ring, outline="white", width=2)
            for dx, dy in ((.8, -.6), (-.92, .4)):
                _star(c, portrait_x+ring*dx, cy+ring*dy, min(7, ring*.22), "white")
            if not self.art.draw("catalog", portrait, portrait_x, portrait_top, portrait_w, bar-portrait_top+1,
                                 cover=True, anchor="n"):
                _pawn(c, portrait_x, cy, max(1, ring//8), accent)
            rounded(c, (cx-r+4, bar, cx+r-4, bottom-4), 5, PLATE)
            c.create_polygon(cx-r+4, bar, cx-r+35, bar, cx-r+28, bottom-4, cx-r+4, bottom-4, fill=accent)
            _text(c, cx-r+18, (bar+bottom-4)//2, str(i+1), 14, "white")
            tight = compact or r < 70
            swap = hot and tight
            _text(c, cx+(8 if tight else 0), (bar+bottom-4)//2, "换人" if swap else name,
                  13 if tight else 15, GOLD if swap else "white")
            if not tight:
                self.art.draw("catalog", pixel, cx+r-23, bottom-24, 42, 42, pixel=True)
            if hot and not tight:
                rounded(c, (cx-31, bar-29, cx+31, bar-5), 10, PLATE, outline=GOLD)
                _text(c, cx, bar-17, "换人", 13, GOLD)
            if credit_box:
                risky = warning and i == 0
                if risky:
                    rounded(c, (cx-r+2, top+2, cx+r-2, bottom-2), 8, "", outline="#FF2938", width=4)
                self._credit_mark(i, cx-r, top, credit_box, risky)
            cropped |= len(stack) > len(boxes)
            for j, ((text, face, edge, ink), (l, t, right, b)) in enumerate(zip(stack, boxes)):
                shown = _ellipsize(c, text, size, right-l-pad)
                cropped |= shown != text
                box = (cx-r+l, top+t, cx-r+right, top+b)
                rounded(c, box, (b-t)*.45, face, outline=edge, width=1, tags=f"card-badge-{i}-{j}")
                _text(c, cx-r+(l+right)/2, top+(t+b)/2, shown, size, ink)
                if self.locator and j >= builtins:
                    self.locator.record(badges[j-builtins][0], box, shown != text)
            if flow and i == 1 and not hot and (boxes[-1][3] if boxes else credit_box[3]) + 36 <= bar-top:
                # The game's ready stamp occupies the lower part of the hero card.
                rounded(c, (cx-r+10, bar-32, cx-r+58, bar-8), 8, "#1E4B43", outline="white",
                        width=2, tags="ready-stamp")
                _text(c, cx-r+34, bar-20, "OK!", 15, "#92F7CE")
        return cropped

    def _map_board(self, x, y, w, h):
        code = MAPS[self.map.get()]
        key = "UT_MapPreview_" + code
        image = self.art.source("catalog", key)
        if image is None or image.size != (380, 380) or code not in _BOARDS:
            return None
        width, diameter, sockets = _BOARDS[code]
        ax, ay = sockets[0]
        scale = max(w / width, h / 128)
        # Keep both lanes in view on a phone. Preserve the monster's exact
        # socket when the crop changes between phone and desktop.
        xs = [sx for sx, _ in sockets]
        left = (min(xs)+max(xs)-w/scale)/2 if w < 480 else ax - w*.55/scale
        top = ay - h*.78/scale
        region = (left, top, left+w/scale, top+h/scale)
        c = self.canvas
        c.create_rectangle(x, y, x+w, y+h, fill="#453954", outline="")
        if not self.art.draw("catalog", key, x, y, w, h, region=region, anchor="nw"):
            return None
        r = min(53, diameter*scale*.45)
        for i, (sx, sy) in enumerate(sockets):
            px, py = x+(sx-left)*scale, y+(sy-top)*scale
            if not (x+r <= px <= x+w-r and y+r*.76 <= py <= y+h-r):
                continue
            icon = "Monster" if not i else ("Heal", "Event", "Gold", "Card", "Gold", "Heal", "Card")[i%7]
            tile = "UT_Platform_" + icon
            texture = self.art.source("platform-tiles", tile)
            token = (code, i)
            if py-y >= min(165, h*.35, w*.28)+14 and x+w*.09 < px < x+w*.91:
                self.spaces[token] = px, py, r
            for lift, ratio, colour in ((.22, 1, "#795D5C"), (.15, 1, "#669BC4"),
                                        (.08, 1, "#BDEEFF"), (0, .98, "#FFFFFF")):
                rx, ry = r*ratio, r*ratio*.73
                c.create_oval(px-rx, py-ry+lift*r, px+rx, py+ry+lift*r, fill=colour, outline="")
            if texture is None or not self.art.draw("platform-tiles", tile, px, py, r*1.83, r*1.33,
                                                    region=(0, 0, *texture.size)):
                self._tile(px, py, r, icon)
            self._hover_tile(token)
        if self.socket in self.spaces:
            return self.spaces[self.socket][:2]
        return x+(ax-left)*scale, y+h*.78

    def _hover_tile(self, token):
        if token == self.highlighted and token in self.spaces:
            px, py, r = self.spaces[token]
            self.canvas.create_oval(px-r, py-r*.73, px+r, py+r*.73, outline=GOLD, width=3)
            _star(self.canvas, px+r*.76, py-r*.65, 8, "white")

    def _tile(self, x, y, r, icon):
        """Local fallback for each missing tile. Retain the same clickable surface."""
        c = self.canvas
        fill, edge = {"Event": ("#F36AA5", "#B63678"), "Card": ("#4FBFFA", "#2C76CD"),
                      "Monster": ("#FF775B", "#C5374D"), "Heal": ("#2ED8B0", "#0FA593"),
                      "Gold": ("#FFC339", "#DF8618")}[icon]
        c.create_oval(x-r*.87, y-r*.59, x+r*.87, y+r*.59, fill=fill, outline=edge, width=1)
        c.create_arc(x-r*.71, y-r*.48, x+r*.71, y+r*.48, start=106, extent=48, outline="white",
                     width=2, style="arc")
        if icon == "Heal":
            for dx, dy in ((.29, 0), (0, .29)):
                c.create_line(x-r*dx, y-r*dy, x+r*dx, y+r*dy, fill="white", width=max(3, r*.22))
        elif icon == "Card":
            for dx, dy in ((-.06, -.05), (.08, .05)):
                l, t = x+r*(dx-.31), y+r*(dy-.28)
                c.create_polygon(l+r*.17, t, l+r*.63, t, l+r*.46, t+r*.55, l, t+r*.55, fill="white",
                                 outline=edge, width=1)
        elif icon == "Event":
            _text(c, x, y-1, "?", int(r*.78), "white")
        else:
            if icon == "Gold":
                c.create_oval(x-r*.44, y-r*.38, x+r*.44, y+r*.38, fill=edge, outline="white", width=1)
            _star(c, x, y, r*.34, "white")

    def _terrain(self, x, y, w, h):
        c = self.canvas
        self.mini_board = False
        self.real_board = self.art.draw("board", None, x, y, w, h, cover=True, anchor="nw")
        if self.real_board:
            dx, dy = self.art.board_point(w, h)
            return x+dx, y+dy
        anchor = self._map_board(x, y, w, h)
        if anchor:
            self.mini_board = True
            return anchor
        _island(c, x, y, w, h)
        # Leave space for the four player heads. In the previous diagram the
        # leftmost tile could sit completely under the third seat on a phone.
        cy = y+max(164, int(h*.74))
        start = x+(162 if w >= 460 else 79)
        edge = x+w-max(48, int(min(165, h*.35, w*.28)*.68)+1)
        radius = min(39, (edge-start)//10)
        spacing = (edge-start-radius)//4
        route = [(start+radius+i*spacing, cy-(i%2)*min(20, radius)) for i in range(5)]
        for width, colour in ((radius, "#DC9F66"), (radius-5, "#FFF5D6"), (4, "#FFC974")):
            c.create_line(*[coord for point in route for coord in point], width=width, fill=colour,
                          capstyle="round", joinstyle="round", dash=(7, 9) if width == 4 else ())
        for i, (px, py) in enumerate(route):
            token = ("sample", i)
            self.spaces[token] = (px, py, radius)
            for dy, r, colour in ((6, radius, "#AD7A61"), (3, radius, "#B8AAC0"), (0, radius, "white")):
                c.create_oval(px-r, py-r*.7+dy, px+r, py+r*.7+dy, fill=colour, outline="")
            icon = ("Event", "Card", "Monster", "Heal", "Gold")[i]
            if not self.art.draw("platform-tiles", "UT_Platform_"+icon, px, py, radius*2, radius*2):
                self._tile(px, py, radius, icon)
            self._hover_tile(token)
        if self.socket in self.spaces:
            return self.spaces[self.socket][:2]
        return route[2]

    def _players(self, x, y, w, h, tags):
        """Battle badges share a single row next to the four player heads."""
        c = self.canvas
        limits = share_badges([_width(c, r[2], 13) for r in tags], min(200, int(w*.3))-36)
        pills = []
        for j, limit in enumerate(limits):
            _, _, text, tone = tags[j]
            label = _ellipsize(c, text, 13, limit)
            details = tags[j:j+1] if label != text else []
            if j == len(limits)-1 and len(tags) > len(limits):
                details = tags[j:]
            pills.append((label, tone, _width(c, label, 13)+12, details))
        for i, seat in enumerate(self.seats):
            name, _, pixel, icon = ROLES[seat]
            cy = y+16+i*min(67, (h-8)//4)
            left = x+36
            rank = ("#FF535A", "#8FE344", "#67B9FF", "#FFB142")[i]
            wide = w >= 460
            bar_end = x+(145 if wide else 62)
            rounded(c, (x+5, cy+5, bar_end, cy+31), 13, PLATE, outline="white", width=2)
            _text(c, x+43, cy+18, name if wide else str(i+1), 13, rank, "w")
            if wide:
                _text(c, bar_end-45, cy+18, "♥", 16, "#FF4D85")
                _text(c, bar_end-24, cy+18, str(BASE_HP[name]), 15, "white")
            c.create_oval(x-1, cy-8, x+39, cy+32, outline="white", width=2, fill=PLATE)
            if not (self.art.draw("catalog", pixel, x+19, cy+11, 42, 42, pixel=True)
                    or self.art.draw("pieces", icon, x+19, cy+11, 44, 44)):
                _pawn(c, x+18, cy+12, 2, rank)
            self.reserved.append((x, cy-8, x+39, cy+32))
            self.reserved.append((x, cy+5, bar_end, cy+32))
            for j, (label, tone, width, details) in enumerate(pills):
                token = f"badge-{i}-{j}"
                if details:
                    self.tag_spots[token] = ((left-2, cy-17, left+width+2, cy+5), details)
                edge = GOLD if token == self.tip_target else "#17141F"
                rounded(c, (left-1, cy-16, left+width+1, cy+4), 6, edge, outline=edge, width=2)
                rounded(c, (left, cy-15, left+width, cy+2), 5, "#172438" if tone == "plain" else PLATE)
                _text(c, left+width/2, cy-6, label, 13, INK[tone])
                if self.locator:
                    self.locator.record(tags[j][0], (left, cy-15, left+width, cy+2), label != tags[j][2])
                left += width+8
            if tags:
                self.reserved.append((x, cy-15, left-8, cy+5))
        return bool(self.tag_spots)

    def _badge_tip(self, x, y, w, h):
        """Display exactly the captions supplied to the host, including overflow."""
        c = self.canvas
        (left, top, right, bottom), details = self.tag_spots[self.tip_target]
        # A long stack can use multiple columns, even at minimum phone width.
        for size in range(18, 9, -1):
            step = size + 5
            lines = min(len(details), max(1, (h-34)//step))
            cols = (len(details)+lines-1)//lines
            cell = max(_width(c, r[2], size) for r in details) + 12
            tw, th = cols*cell+12, lines*step+18
            if tw <= w-16:
                break
        tx = min(right+8, x+w-tw-8)
        ty = max(y+8, min((top+bottom-th)/2, y+h-th-8))
        if tx < right+8:
            ty = bottom+8 if bottom+th+16 <= y+h else max(y+8, top-th-8)
        rounded(c, (tx-2, ty-2, tx+tw+2, ty+th+2), 11, "#17141F")
        rounded(c, (tx, ty, tx+tw, ty+th), 9, "#2C273C")
        for j, (_, _, text, tone) in enumerate(details):
            _text(c, tx+12+(j//lines)*cell, ty+9+(j%lines+.5)*step, text, size, INK[tone], "w")

    def _fork_arrows(self, x, y, w, h, layer):
        """One simulated fork, using the same vector proportions and rank colors as the HUD."""
        c = self.canvas
        fx, fy, height = self.actor[:3]
        piece = (fx-height*.64, fy-height, fx+height*.64, fy+5)
        blocked = [*self.reserved, self.plate, self.walk_box, self.tape_box, piece]
        self.fork_origin = fork_sample((x, y, w, h), self.spaces.values(), blocked)
        if not self.fork_origin:
            return
        px, py, length = self.fork_origin
        sx = length / 42
        sy = .45 + .55*sx
        radius = 8*min(1.35, max(.72, sy*.92))
        shape = ((2, -4), (23, -4), (20, -11), (40, 0), (20, 11), (23, 4), (2, 4))
        exits = ((1, 0, "#F23D3D", "#AD1A1F"), (0, -1, "#FCD11C", "#B88508"), (-1, 0, "#29D166", "#148538"))
        for rank, (dx, dy, face, badge) in enumerate(exits, 1):
            points = [(px+dx*a*sx-dy*b*sy, py+dy*a*sx+dx*b*sy) for a, b in shape]
            c.create_polygon(points, fill=face, outline="#1C0E16", width=2, tags="fork-arrows")
            if self.fork_ranks.get():
                bx, by = px+dx*length*.34, py+dy*length*.34
                c.create_oval(bx-radius, by-radius, bx+radius, by+radius, fill=badge,
                              outline="#291C1F", tags="fork-arrows")
                _text(c, bx, by, rank, max(10, round(radius*1.55)), "white", tags=("fork-arrows", "fork-rank"))
        c.tag_raise("fork-arrows", layer)

    def _board(self, x, y, w, h, rows, covered):
        c = self.canvas
        right = x+w
        self.reserved = []
        self.stats_box = None
        fx, fy = self._terrain(x, y, w, h)
        terrain_layer = c.find_all()[-1] if self.forks.get() and not (covered or self.folded) else None
        height = min(165, h*.35, w*.28)
        if self.position:
            fx, fy = x+w*self.position[0], y+h*self.position[1]
        elif self.socket in self.spaces:
            # Keep the feet on the chosen socket even near the edge of a cropped map.
            height = min(height, (fx-x)/.68, (right-fx)/.68)
        if self.stats.get() and not covered and not self.folded and not self.position and fx+98 >= right-188:
            # In a short phone view the statistics panel forces the strip down.
            # Keep the sample portrait clear of the health line when space permits.
            height = min(height, max(65, fy-y-169))
        fx = max(x+height*.68, min(right-height*.68, fx))
        fy = max(y+height+14, min(y+h-14, fy))
        self.actor = (fx, fy, height, x, y, w, h)
        # Keep the text attached to the same foot position when checking another monster.
        offset = self.real_board or self.mini_board
        mid = round(max(x+105, min(right-105, fx-height*.93 if offset else fx)))
        if offset and not self.position and w < 460:
            mid = min(right-103, max(mid, x+180))
        # Clear the standing sprite's face and keep the route paper above its head.
        base = round(max(y+83, fy-height-35))
        hints = [r for r in rows if r[1] == "hint"]
        tags = [r for r in rows if r[1] == "badge"]
        cropped = self._players(x+8, y+10, w, h-20, tags)
        if not covered:
            player_end = max(r for _, _, r, _ in self.reserved)
            self.size = 54 if self.mobile.get() else 46
            self.hit = (round(right-self.size/2-5), round(y+h*(589 if self.mobile.get() else 403.6)/1080))
            hx, hy = self.hit
            half = self.size/2
            self.reserved.append((hx-half, hy-half, hx+half, hy+half))
        if self.stats.get() and not covered:
            # On phones the same panel occupies more of the available width.
            self.stats_box = (right-188, y+6, right-10, y+81)
            self.reserved.append(self.stats_box)
        if not covered:
            if not self.folded and (self.moving.get() or self.counter.get() or self.socket is not None):
                mid, base = self._fit_badge(mid, base, player_end, right)
            elif self.stats_box and mid+98 >= self.stats_box[0]:
                base = max(base, self.stats_box[3]+(20 if self.folded else 53))
            # The leader runs to the foot of the piece, behind its portrait.
            c.create_line(mid+58, base+7, fx, fy, fill="#190D19", width=2, tags="plate-leader")
            c.create_rectangle(fx-2, fy-2, fx+2, fy+2, fill="#E22938", outline="")
        c.create_oval(fx-height*.33, fy-height*.085, fx+height*.33, fy+height*.06,
                      fill="#63516B", stipple="gray50", outline="", tags="piece-shadow")
        name = self.monster.get()
        piece = MONSTERS[name]
        hp, coins, elite = SAMPLES[name]
        if not self.art.draw("pieces", piece, fx, fy+3, height*1.35, height, anchor="s"):
            self.dummy = True
            name = "训练木偶"
            _pawn(c, fx, fy-height*.27, max(3, int(height/18)), "#6DBD8A")
        if not covered:
            self._nameplate(mid, base, name, piece, hp, coins, elite)
        if hints:
            centre = base-(34 if self.folded else 65)
            cropped |= self._tape(mid, centre, (x, y, right, y+h), hints)
        if terrain_layer is not None:
            self._fork_arrows(x, y, w, h, terrain_layer)
        if self.stats.get() and not covered:
            self._statistics(right-10, y+6, y+81)
        if covered:
            mx, my = x+w//2, y+h//2
            rounded(c, (mx-98, my-65, mx+98, my+62), 14, PLATE, outline="white", width=3)
            _star(c, mx, my-36, 14, GOLD)
            _text(c, mx, my, "窗口已打开", 16, "white")
            _text(c, mx, my+30, "怪物提示暂时隐藏", 13, LILAC)
        else:
            elapsed = time.monotonic()-self.started if self.blink is not None else 1
            _eye(c, *self.hit, self.folded != (elapsed < .1), self.hover,
                 min(1, abs(10*elapsed-1)), self.size)
            if self.tip and self.tip_target in self.plate_spots:
                self._plate_tip(x, y, w, h)
            elif self.tip and self.tip_target in self.tag_spots:
                self._badge_tip(x, y, w, h)
            elif self.tip and self.hover:
                tx = hx-half-8
                rounded(c, (tx-213, hy-30, tx, hy+30), 9, DARK, outline="white", width=2)
                _text(c, tx-201, hy-11, "点击恢复显示" if self.folded else "点击收起棋盘提示", 14, GOLD, "w")
                _text(c, tx-201, hy+11, "角色、怪物、分叉箭头与刷怪预警", 13, "white", "w")
        return cropped

    def _fit_badge(self, mid, base, player_end, right):
        """Prefer a continuous strip. On narrow screens wrap the roll below the attack row."""
        hx, hy = self.hit
        half = self.size//2
        reach = 124 if self.counter.get() else 98
        # A monster dragged to the left can be under player cards. Test the
        # statistics panel against the corrected position, not the original one.
        mid = max(mid, player_end+104)
        if self.stats_box and mid+(188 if self.moving.get() else reach) >= self.stats_box[0]:
            base = max(base, self.stats_box[3]+53)

        def limit(top, bottom):
            return hx-half-4 if top <= hy+half and bottom >= hy-half else right-3

        # The counter triangle extends past the coin reward, above the target.
        strip_end = limit(base-50, base+33)-reach
        if not self.moving.get():
            return min(mid, strip_end), base
        # The strip reaches 101 px left of its anchor. The target ends at +91,
        # followed by two panes of 47 and 44 px plus a 6 px slant.
        stop = limit(base-16, base+7)
        if min(strip_end, stop-188) >= player_end+104:
            mid = min(mid, stop-188, strip_end)
            left = mid+91
            row = base
        else:
            mid = min(mid, strip_end)
            row = base+53
            left = min(mid+36, limit(row-16, row+7)-97)
        self.walk_box = (left, row-16, left+97, row+7)
        self.reserved.append(self.walk_box)
        return mid, base

    def _plate_tip(self, x, y, w, h):
        """Mirror MonsterBadgeView's individual strip cells and target paper."""
        c = self.canvas
        (l, t, r, b), title, ink, note = self.plate_spots[self.tip_target]
        width = max(_width(c, title, 17), _width(c, note, 13))+26
        height = 60
        left = max(x+8, min(x+w-width-8, (l+r-width)/2))
        pl, pt, pr, pb = self.plate
        above = (self.tape_box[1] if self.tape_box else pt)-height-8
        # A roll lengthens the target strip or wraps underneath it. Treat the whole
        # group as one obstacle, and keep the tooltip clear of the standing piece.
        if self.walk_box:
            pr, pb = max(pr, self.walk_box[2]), max(pb, self.walk_box[3])
        fx, fy, size, *_ = self.actor
        actor = (fx-.68*size, fy-size, fx+.68*size, fy+3)
        side = max(y+7, min((t+b-height)/2, y+h-height-7))
        candidates = ((left, above), (pr+9, side), (pl-width-9, side), (left, pb+9),
                      (left, y+8), (x+w-width-8, y+8), (x+8, y+8), (left, y+h-height-8))
        def hits(a, d, box):
            ml, mt, mr, mb = box
            return a-3 < mr and a+width+3 > ml and d-3 < mb and d+height+3 > mt

        free = [(a, d) for a, d in candidates if x+6 <= a <= x+w-width-6 and y+6 <= d <= y+h-height-6
                and not hits(a, d, self.plate) and not any(hits(a, d, box) for box in self.reserved)]
        tx, ty = next(((a, d) for a, d in free if not hits(a, d, actor)),
                      free[0] if free else (left, max(y+6, min(above, y+h-height-6))))
        self.plate_tip_box = (tx, ty, tx+width, ty+height)
        rounded(c, (tx-2, ty-2, tx+width+2, ty+height+2), 11, "#17141F")
        rounded(c, (tx, ty, tx+width, ty+height), 9, "#2C273C")
        _text(c, tx+13, ty+19, title, 17, ink, "w")
        _text(c, tx+13, ty+42, note, 13, LILAC, "w")

    def _nameplate(self, mid, base, name, piece, hp, coins, elite):
        """Per MonsterBadgeView: monster above, target seat on the slanted route paper."""
        c = self.canvas
        edge = "#190D19"
        face, attack, defence = MONSTER_INFO[piece]
        counter = self.counter.get()
        self.plate = ((mid-76, base-17, mid+62, base+30) if self.folded else
                      (mid-101, base-50, mid+(124 if counter else 98), base+30))
        c.create_line(mid-70, base+7, mid+63, base+7, fill=edge, width=2)
        _outlined(c, mid-10, base-6, name+"  1", 16, edge, "white", 2)
        if elite and not self.art.draw("pieces", "elite", mid-66, base-6, 20, 20):
            c.create_polygon(mid-77, base-16, mid-69, base-12, mid-62, base-12, mid-55, base-16,
                             mid-57, base-5, mid-61, base+2, mid-71, base+2, mid-76, base-5,
                             fill="#279FFF", outline=edge, width=2)
            c.create_oval(mid-70, base-10, mid-62, base-2, fill=edge, outline="")
        if self.pressed == "plate":
            _outlined(c, mid-45, base+21, hp, 16, "#FF2B34", edge)
            rounded(c, (mid-5, base+10, mid+92, base+33), 8, PLATE, outline="white")
            _text(c, mid+19, base+21, f"攻 {attack}", 14, "#FF9281")
            _text(c, mid+66, base+21, f"防 {defence}", 14, "#83DFFF")
        else:
            _outlined(c, mid-11, base+21, hp, 19, "#FF2B34", edge)
        if self.folded:
            return

        # The simulated local player is 2P. Choosing another hero keeps the same target seat.
        me = self.target_me.get()
        role = self.seats[1 if me else 0]
        target, _, pixel, _ = ROLES[role]
        paper, dots = ("#F0323C", "#BE1F2C") if me else ("#FFFFFF", "#CFC8DF")
        _paper(c, mid+36, mid+91, base, paper, dots, edge, "target-paper")
        if role != 0 or not self.art.draw("pieces", "px108", mid+54, base-6, 24, 24, pixel=True):
            if not self.art.draw("catalog", pixel, mid+54, base-6, 28, 28, pixel=True):
                _star(c, mid+54, base-5, 8, "white" if me else "#EE5479")
        ink = "white" if me else edge
        _text(c, mid+73, base-5, "6", 17, ink)
        _text(c, mid+85, base-3, "格", 11, ink)

        cy = base-34
        self.plate_spots.update({
            "head": ((mid-101, cy-15, mid-42, cy+13), name+" 1 号", "white", "同名的怪物以编号区分"),
            "odds": ((mid-12, cy-15, mid+45, cy+13), "击飞概率 33%", INK["orange"], "示例概率，以实际结果为准"),
            "coins": ((mid+46, cy-15, mid+92, cy+13), f"击飞可得 {coins} 星币", GOLD, "预计值，以实际结算为准"),
            "target": ((mid+37, base-16, mid+93, base+7), "行动目标 · "+("自己" if me else "队友"),
                       "#FF9299" if me else "white", target+"  ·  "+("红底表示它可能攻击你" if me else "相距 6 格")),
        })
        if self.walk_box:
            self._walk_paper(edge)
        end = mid+(108 if counter else 95)
        rounded(c, (mid-89, cy-14, end, cy+15), 13, edge)
        rounded(c, (mid-88, cy-14, end-1, cy+12), 12, PLATE, outline="white", width=2)
        if not (self.art.draw("pieces", "m"+piece[1:], mid-83, cy-4, 33, 33, pixel=True)
                or self.art.draw("catalog", face, mid-83, cy-4, 39, 39, pixel=True)):
            _star(c, mid-77, cy, 9, GOLD)
        # BadgeStrip uses a larger index and probability, with smaller, baseline-aligned units.
        # Measure each pair together so the stopwatch and coin keep their own hit areas.
        def number(x, value, unit, size, colour, tag):
            digits = _width(c, value, size)
            unit_size = 11
            left = x - (digits + _width(c, unit, unit_size) + 1) // 2
            _text(c, left, cy-1, value, size, colour, "w", tags=tag)
            _text(c, left+digits+1, cy-1+round((size-unit_size)*.35), unit, unit_size, colour, "w", tags=tag)

        number(mid-55, "1", "号", 17, "white", "strip-index")
        dial = _skill_dial(c, mid-27, cy-1, self.skill.get())
        self.plate_spots["cooldown"] = ((mid-41, cy-16, mid-13, cy+13), *dial)
        _text(c, mid, cy-1, "击飞", 11, LILAC)
        number(mid+29, "33", "%", 17, INK["orange"], "strip-odds")
        if not self.art.draw("pieces", "coin", mid+56, cy-1, 17, 17):
            c.create_oval(mid+49, cy-8, mid+63, cy+6, fill="#A65F17", outline=GOLD, width=2)
            _star(c, mid+56, cy-1, 5, GOLD)
        _text(c, mid+78, cy-1, "+"+str(coins), 14, "white")
        if counter:
            _counter_sign(c, end, cy)
            self.plate_spots["counter"] = ((mid+93, cy-16, mid+124, cy+14), "可以反击", "#FFC83D",
                                           "受到攻击后，它可以向攻击者反击。")
        if self.tip_target in self.plate_spots:
            (l, t, r, b), *_ = self.plate_spots[self.tip_target]
            c.create_line(l+4, b-2, r-4, b-2, fill=GOLD, width=2, capstyle="round")

    def _walk_paper(self, edge):
        """One offline MonsterWalk snapshot. The green tally and dice have separate tips."""
        c = self.canvas
        left, top, right, bottom = self.walk_box
        base = bottom-7
        dice, remaining = (2, 5), 3
        total = sum(dice)
        _paper(c, left, left+47, base, "#B9EC5C", "#93CB40", edge, "steps-paper")
        _text(c, left+12, base-4, "剩", 12, edge)
        _text(c, left+25, base-5, remaining, 18, edge)
        _text(c, left+39, base-4, f"/{total}", 13, edge)
        _paper(c, left+47, left+91, base, "#FFFFFF", "#CFC8DF", edge, "dice-paper")
        for i, value in enumerate(dice):
            _die(c, left+62+i*20, base-5, value, edge)
        self.plate_spots.update({
            "steps": ((left+3, top, left+49, bottom), f"还可移动 {remaining} 步", "white", f"本次共 {total} 步"),
            "dice": ((left+50, top, right, bottom), "骰子点数 "+" + ".join(map(str, dice)), "white", f"合计 {total} 点"),
        })

    def _statistics(self, right, top, bottom):
        c = self.canvas
        left = right - 178
        rounded(c, (left, top, right, bottom), 9, PLATE, outline="white", width=2)
        _text(c, left+10, top+13, "对局统计", 13, "white", "w")
        _text(c, right-10, top+13, "伤害", 12, LILAC, "e")
        for i, (value, colour) in enumerate(((84, GOLD), (62, INK["mint"]))):
            cy = top + 34 + i*20
            if cy > bottom - 8:
                break
            _text(c, left+14, cy, i+1, 12, "white")
            for size, ink in ((110, "#59516D"), (value*1.25, colour)):
                c.create_line(left+32, cy, left+32+size, cy, fill=ink, width=8, capstyle="round")
            _text(c, right-9, cy, value, 12, colour, "e")

    def _tape(self, mid, y, bounds, rows):
        c = self.canvas
        parts = []
        used = 0
        cropped = False
        x, top, right, bottom = bounds
        legacy = self.legacy.get()
        for index, _, text, tone in rows:
            if not text:
                continue
            if parts:
                parts.append((" · ", "#B9C9DB", _width(c, " · ", 14), None))
                used += parts[-1][2]
            shown = _ellipsize(c, text, 14, right-x-used-38) if legacy else text
            length = _width(c, shown, 14)
            parts.append((shown, INK[tone], length, index))
            used += length
            if shown != text:
                cropped = True
                break
        if not parts:
            return False
        # BadgeTape.Place starts just past the monster portrait. Extra text grows rightward.
        start = mid-51
        if legacy:
            start = max(x+15, min(right-used-15, mid-used//2))
        l, t, r, b = start-15, y-14, start+used+15, y+14
        def hits(box):
            ll, tt, rr, bb = box
            return l < rr and r > ll and t < bb and b > tt
        if not legacy and (l < x or r > right or t < top or b > bottom or any(map(hits, self.reserved))):
            self.stats_collision = self.stats_box is not None and hits(self.stats_box)
            self.obstructed = True
            return False
        shape = tape(c, start-10, y-12, start+used+10, y+12)
        self.tape_box = (l, t, r, b)
        self.reserved.append((l, t, r, b))
        c.itemconfigure(shape, outline="#211D30", width=1)
        for dx in range(start-7, start+used+9, 4):
            c.create_rectangle(dx, y+9, dx+1, y+10, outline="", fill="#79738D")
        for text, colour, length, index in parts:
            _text(c, start, y, text, 14, colour, "w")
            if self.locator and index is not None:
                self.locator.record(index, (start-3, y-10, start+length+3, y+10),
                                    cropped and index == parts[-1][3])
            start += length
        return cropped
