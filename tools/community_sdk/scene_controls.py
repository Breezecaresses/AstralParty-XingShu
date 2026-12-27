"""Link the designer to the plugin labels actually painted in a preview frame."""
from dataclasses import dataclass

from .visual_code import INK, ribbon_text


_KIND = {"banner": "房间横幅", "badge": "角色徽章", "hint": "怪物提示"}
_ACTION = {"switch": "临时开启", "popup": "关闭弹窗", "fold": "恢复提示", "stats": "收起统计"}


@dataclass(frozen=True)
class ControlHit:
    index: int
    bounds: tuple


def _short(text, limit):
    line = " ".join(text[:80].split())
    return line if len(line) <= limit else line[:limit-1] + "…"


class Locator:
    """Track controls by object identity. Captions and even entire rows can repeat."""

    def __init__(self, preview, bar, scenes, edit):
        import tkinter as tk
        from tkinter import ttk

        self.preview = preview
        self.scenes = scenes
        self.edit = edit
        self.selected = None
        self.index = None
        self.hits = []
        self.cropped = set()
        self.menu_button = ttk.Menubutton(bar, text="定位控件", style="Art.TMenubutton")
        self.menu = tk.Menu(self.menu_button, tearoff=False, font=preview.font)
        self.menu_button.configure(menu=self.menu)
        self.menu_button.pack(side="left", padx=(0, 10))
        self.edit_button = ttk.Button(bar, text="编辑此项", style="Add.Designer.TButton", width=0,
                                      command=self.open_selected)
        self.reveal_button = ttk.Button(bar, style="Designer.TButton", width=0, command=self.reveal)

    @property
    def rows(self):
        return self.preview.design["controls"]

    def refresh(self):
        p = self.preview
        self.menu.delete(0, "end")
        self.menu.add_command(label="查看整个场景", command=lambda: self.locate(None))
        self.index = None
        any_rows = False
        for scene, title in self.scenes.items():
            first = True
            for i, row in enumerate(self.rows):
                if row["kind"] not in _KIND or row.get("scene", "Battle") != scene:
                    continue
                if first:
                    self.menu.add_separator()
                    first, any_rows = False, True
                kind = _KIND[row["kind"]]
                text = _short(row["text"], 18) or "未填写"
                self.menu.add_command(label=f"{i+1:02}   {title}  /  {kind}  ·  {text}",
                                      command=lambda index=i: self.locate(index))
                if row is self.selected and scene == p.scene.get():
                    self.index = i
        if not any_rows:
            self.clear()
            self.menu_button.pack_forget()
            return
        if not self.menu_button.winfo_manager():
            self.menu_button.pack(side="left", before=p.note, padx=(0, 10))
        if self.index is None:
            self.clear()
        else:
            self.menu_button.configure(text=f"{self.index+1:02}  {_KIND[self.selected['kind']]}")
            self.edit_button.pack(side="right", padx=(8, 0))

    def clear(self):
        self.selected = self.index = None
        self.menu_button.configure(text="定位控件")
        self.edit_button.pack_forget()
        self.reveal_button.pack_forget()

    def locate(self, index):
        self.selected = self.rows[index] if index is not None else None
        if self.selected is not None:
            self.preview.scene.set(self.selected.get("scene", "Battle"))
        self.preview.refresh()

    def open_selected(self):
        if self.index is not None and self.index < len(self.rows) and self.rows[self.index] is self.selected:
            self.edit(self.index)

    def begin(self):
        self.hits.clear()
        self.cropped.clear()

    def record(self, index, box, clipped=False):
        self.hits.append(ControlHit(index, box))
        if clipped:
            self.cropped.add(index)

    def hit(self, event):
        for hit in reversed(self.hits):
            l, t, r, b = hit.bounds
            if l <= event.x <= r and t <= event.y <= b:
                return hit
        return None

    def _reason(self):
        p, row = self.preview, self.selected
        if not row["text"].strip():
            return "还没有显示文字", ""
        key = row["when"]
        if key and key not in p.values:
            return "关联开关不存在，请检查显示条件", ""
        if key and not p.values[key].get():
            label = next(r["text"] for r in self.rows if r.get("key") == key)
            return f"关联开关「{_short(label or key, 14)}」已关闭", "switch"
        kind = row["kind"]
        if kind == "hint":
            if p.covered.get():
                return "弹窗打开时，怪物提示暂时隐藏", "popup"
            if p.folded and not p.legacy.get():
                return "已收起怪物提示", "fold"
            if p.obstructed:
                if p.stats_collision:
                    return "名牌空间不足，已避让统计面板", "stats"
                return "名牌空间不足，尝试移动怪物或缩短提示", ""
        count = sum(hit.index == self.index for hit in self.hits)
        if not count:
            if kind == "badge" and p.scene.get() == "Battle" and p.tag_spots:
                return "徽章栏已满，查看末枚徽章的详情", ""
            return "空间不足，此项已省略。可调整顺序或缩短文字", ""
        caption = ribbon_text(kind, row["text"][:80], p.scene.get())
        text = f"已显示在 {count} / 4 个席位" if kind == "badge" else "已显示"
        if self.index in self.cropped or len(caption) < len(row["text"]):
            text += "   ·   文字已省略"
        elif caption != row["text"]:
            text += "   ·   标记已转为全角"
        return text + "   ·   " + _short(caption, 18), ""

    def reveal(self):
        # Re-evaluate the live state in case the layout changed after the click.
        if self.selected is None:
            return
        p = self.preview
        _, action = self._reason()
        if action == "switch":
            key = self.selected["when"]
            p.values[key].set(True)
            p._switch(key)
        elif action == "fold":
            p.toggle()
        elif action in ("popup", "stats"):
            (p.covered if action == "popup" else p.stats).set(False)
            p.paint()

    def annotate(self, note):
        p = self.preview
        hover = p.highlighted if isinstance(p.highlighted, ControlHit) else None
        action = ""
        if self.selected is not None:
            note, action = self._reason()
        if action:
            self.reveal_button.configure(text=_ACTION[action])
            if not self.reveal_button.winfo_manager():
                self.reveal_button.pack(side="right", padx=(8, 0))
        elif self.reveal_button.winfo_manager():
            self.reveal_button.pack_forget()
        if hover not in self.hits:
            hover = None
        if hover:
            row = self.rows[hover.index]
            note = f"点击编辑  {hover.index+1:02}  {_KIND[row['kind']]}   ·   {_short(row['text'], 16)}"
        if p.tip:
            return note
        marked = (hover,) if hover else (hit for hit in self.hits if hit.index == self.index)
        for hit in marked:
            left, top, right, bottom = hit.bounds
            for x, dx in ((left-2, 1), (right+2, -1)):
                for y, dy in ((top-2, 1), (bottom+2, -1)):
                    for colour, weight in (("#211D30", 4), (INK["gold"], 2)):
                        p.canvas.create_line(x+dx*6, y, x, y, x, y+dy*5, fill=colour, width=weight,
                                             capstyle="round", tags="control-marker")
        return note
