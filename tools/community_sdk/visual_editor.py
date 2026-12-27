"""Local visual designer. The preview draws a schematic and never runs a plugin."""
import copy
from dataclasses import dataclass
import re
import secrets
import time

from .visual_code import TONES, INK, PLATE, TAPE, _RowIssue, ribbon_text, validate
from .hud_preview import Preview, fit_text, rounded, tape

_KINDS = {"label": "文字", "toggle": "设置开关", "slider": "滑动条", "button": "重置按钮",
          "quick": "快捷开关", "banner": "房间横幅", "badge": "角色徽章", "hint": "怪物提示"}
_SCENES = {"RoomWait": "等待房间", "HeroSelect": "选择角色", "Battle": "对局中"}
_EVENTS = {"round": "回合开始", "turn": "行动者切换", "skill": "使用技能"}
_OPS = {"any": "不限", "eq": "等于", "gte": "大于等于", "lte": "小于等于", "every": "每隔指定轮数"}
_ACTIONS = {"info": "记录普通日志", "warn": "记录警告日志", "on": "打开开关",
            "off": "关闭开关", "toggle": "切换开关"}
_LOG = {"round": "回合 {round}", "skill": "技能 {skill}", "turn": "行动者切换"}
_SWITCHES = ("toggle", "quick")
_INK, _MUTED, _ACCENT = "#292339", "#655D78", "#6246AE"


def bind_scrolling(view, panel):
    """Keep keyboard focus visible, including controls created after a tab change."""
    import tkinter as tk

    def contains(widget, wheel=False):
        while widget is not panel:
            if not isinstance(widget, tk.Misc):
                return False
            if wheel and isinstance(widget, (tk.Canvas, tk.Listbox, tk.Text)):
                return False  # The nested scroller owns this gesture.
            widget = widget.master
        return True

    def align(pos, length, start, span, total, move):
        if pos < start or pos + length > start + span:
            offset = pos - 4 if pos < start or length >= span else pos + length - span + 4
            move(max(offset, 0) / max(total, 1))

    def reveal(event):
        child = event.widget
        if not contains(child) or not child.winfo_ismapped():
            return
        align(child.winfo_rootx() - panel.winfo_rootx(), child.winfo_width(),
              view.canvasx(0), view.winfo_width(), panel.winfo_width(), view.xview_moveto)
        align(child.winfo_rooty() - panel.winfo_rooty(), child.winfo_height(),
              view.canvasy(0), view.winfo_height(), panel.winfo_height(), view.yview_moveto)

    def wheel(event):
        if contains(event.widget, wheel=True):
            direction = -1 if event.delta > 0 or event.num == 4 else 1
            view.yview_scroll(direction, "units")
            return "break"

    win = view.winfo_toplevel()
    win.bind("<FocusIn>", reveal, add="+")
    for sequence in ("<MouseWheel>", "<Button-4>", "<Button-5>"):
        win.bind(sequence, wheel, add="+")


def _operators(event):
    return {k: v for k, v in _OPS.items()
            if k == "any" or event == "round" or (event == "skill" and k != "every")}


def _key(controls, prefix):
    # Stored values outlive their controls, even across versions and machines.
    used = {c.get("key") for c in controls}
    while True:
        key = f"{prefix}_{secrets.token_hex(6)}"
        if key not in used:
            return key


def _new_control(controls, kind):
    row = dict(kind=kind, text={"label": "我的设置", "toggle": "启用提示", "slider": "提示强度",
                               "button": "恢复默认设置", "quick": "快捷提示", "banner": "出发前记得确认地图",
                               "badge": "队员", "hint": "留意反击"}[kind])
    if kind in _SWITCHES:
        row.update(key=_key(controls, kind), default=True)
    elif kind == "slider":
        row.update(key=_key(controls, kind), min=0, max=100, default=50)
    elif kind in ("banner", "badge"):
        row.update(scene="RoomWait", when="")
    elif kind == "hint":
        row.update(when="", tone="gold")
    return row


def _new_rule():
    return dict(event="round", op="any", value=1, when="", action="info", target="", text=_LOG["round"])


def _links(design, key):
    for section in ("controls", "rules"):
        for i, row in enumerate(design[section], 1):
            for field in ("when", "target"):
                if key and row.get(field) == key:
                    yield section, i, row, field


def _rename(design, control, name):
    """Change references together, never while a partially typed key is ambiguous."""
    if not re.fullmatch("[a-z][a-z0-9_]{0,31}", name):
        raise ValueError("配置键请用小写英文字母开头，仅限小写字母、数字和下划线，最多 32 位。")
    if any(c is not control and c.get("key") == name for c in design["controls"]):
        raise ValueError("这个配置键已被其他控件使用。")
    for _, _, row, field in _links(design, control["key"]):
        row[field] = name
    control["key"] = name


def _set_rule(rule, field, value, switches, drafts=None):
    """Keep inactive choices in the editing session, outside the saved schema."""
    if rule[field] == value:
        return
    if drafts is None:
        drafts = {}
    event, action, op = rule["event"], rule["action"], rule["op"]
    if field in ("event", "op") and op != "any":
        drafts["value", event, op] = rule["value"]
    if field in ("event", "action"):
        if action in ("info", "warn"):
            drafts["text", event, action] = rule["text"]
        else:
            drafts["target", event, action] = rule["target"]
    if field == "event":
        drafts["op", event] = op
        rule["op"] = drafts.get(("op", value), op if op in _operators(value) else "any")
    rule[field] = value
    if field in ("event", "op"):
        fallback = rule["value"] if field == "op" and op != "any" else 1
        rule["value"] = (1 if rule["op"] == "any" else
                         drafts.get(("value", rule["event"], rule["op"]), fallback))
    if field in ("event", "action"):
        event, action = rule["event"], rule["action"]
        if action in ("info", "warn"):
            fallback = rule["text"] if field == "action" and rule["text"] else _LOG[event]
            rule.update(target="", text=drafts.get(("text", event, action), fallback))
        else:
            target = drafts.get(("target", event, action), rule["target"])
            rule.update(target=target if target in switches else next(iter(switches)), text="")


def designer_font(parent):
    import tkinter as tk
    from tkinter import ttk
    style = ttk.Style(parent)
    scale = max(14, min(16, round(parent.winfo_fpixels("1i") * 0.14)))
    font = ("Microsoft YaHei UI", -scale)
    for kind in ("TButton", "TLabel", "TCombobox", "TEntry", "TCheckbutton"):
        style.configure("Designer." + kind, font=font, padding=(5, 3) if kind == "TButton" else 0)
    # Tk 9's clam theme scales checkbutton indicators in points, which outgrows pixel-sized fonts on high-DPI screens.
    if tk.TkVersion >= 9.0:
        top = parent.winfo_toplevel()
        if "Designer.Check.indicator" not in style.element_names():
            def box(border, fill, check=None):
                img = tk.PhotoImage(master=top, width=14, height=14)
                img.put(border, to=(0, 0, 14, 14))
                img.put(fill, to=(1, 1, 13, 13))
                if check:
                    for x, y in ((3, 7), (4, 8), (5, 9), (6, 10), (7, 9), (8, 8), (9, 7), (10, 6), (11, 5),
                                 (3, 6), (4, 7), (5, 8), (6, 9), (7, 8), (8, 7), (9, 6), (10, 5), (11, 4)):
                        img.put(check, to=(x, y, x + 1, y + 1))
                return img
            off = box("#9A92AE", "#FFFFFF")
            on = box("#6246AE", "#FFC83D", "#211D30")
            dis_off = box("#CBC5DB", "#ECE9F1")
            dis_on = box("#B5AEC6", "#E6DFCE", "#888198")
            top._xingshu_check_images = (off, on, dis_off, dis_on)
            style.element_create("Designer.Check.indicator", "image", off,
                                 ("disabled", "selected", dis_on), ("disabled", dis_off), ("selected", on),
                                 border=0, sticky="w", padding=(0, 0, 5, 0))
        style.layout("Designer.TCheckbutton", [
            ("Checkbutton.padding", {"sticky": "nswe", "children": [
                ("Designer.Check.indicator", {"side": "left", "sticky": ""}),
                ("Checkbutton.focus", {"side": "left", "sticky": "w", "children": [
                    ("Checkbutton.label", {"sticky": "nswe"})
                ]})
            ]})
        ])
    style.configure("Add.Designer.TButton", background=_ACCENT, foreground="white")
    style.map("Add.Designer.TButton", background=[("disabled", "#BEB8CB"), ("active", "#503798")])
    return font


@dataclass
class _Checkpoint:
    section: str
    field: str
    controls: list
    rules: list
    selection: tuple
    drafts: dict


class Editor:
    """A working copy shared by the layout and rule tabs; snapshot validates both."""

    def __init__(self, parent, design, on_change, preview_game=None):
        from tkinter import ttk

        self.design = copy.deepcopy(design)
        self.on_change = on_change
        self.past, self.future = [], []
        self.typing = None
        self.restore_field = None
        self.font = designer_font(parent)
        self.bold = (*self.font, "bold")
        self.tabs = ttk.Notebook(parent)
        self.tabs.pack(expand=True, fill="both")
        self.layout = _Panel(self, "controls", "界面设计")
        self.events = _Panel(self, "rules", "事件规则")
        self.preview = Preview(self.tabs, self.design, self.font, preview_game, edit_control=self._edit_control)
        scenes = {c.get("scene", "Battle") for c in self.design["controls"] if c["kind"] in ("hint", "banner", "badge")}
        self.preview.scene.set(next((s for s in ("Battle", "RoomWait", "HeroSelect") if s in scenes), "Battle"))
        if not self.design["controls"] and self.design["rules"]:
            self.tabs.select(1)
        self.tabs.bind("<<NotebookTabChanged>>", self._show)

    def _edit_control(self, index):
        self.preview.locator.selected = self.design["controls"][index]
        self.layout.index = index
        self.tabs.select(self.layout.page)
        self.layout.items.focus_set()

    def _show(self, _event):
        self.end_typing()
        index = self.tabs.index("current")
        if index == 2:
            self.preview.refresh()
            return
        page = (self.layout, self.events)[index]
        page.select(page.index)
        if self.restore_field is not None:
            target = page.entries.get(self.restore_field, page.items)
            self.restore_field = None
            target.focus_set()
            if target is not page.items:
                target.icursor("end")
                target.xview_moveto(1)

    def end_typing(self, _event=None):
        self.typing = None

    def _capture(self, section, field=""):
        # Schema 1 rows contain only scalar values. Keep their original identities
        # so the locator and inactive rule drafts survive reorder, rename and undo.
        return _Checkpoint(section, field,
                           [(row, row.copy()) for row in self.layout.rows],
                           [(row, row.copy()) for row in self.events.rows],
                           (self.layout.index, self.events.index), copy.deepcopy(self.events.drafts))

    def remember(self, panel, field="", before=None):
        if field:
            token = (panel.section, id(panel.rows[panel.index]), field)
            now = time.monotonic()
            previous, self.typing = self.typing, (token, now)
            if previous and previous[0] == token and now-previous[1] < 1:
                return
        else:
            self.end_typing()
        self.past.append(before or self._capture(panel.section, field))
        del self.past[:-80]
        self.future.clear()

    def history(self, redo=False):
        source, destination = (self.future, self.past) if redo else (self.past, self.future)
        if not source:
            return "break"
        self.end_typing()
        state = source.pop()
        destination.append(self._capture(state.section, state.field))
        for panel, rows, index in zip((self.layout, self.events), (state.controls, state.rules), state.selection):
            panel.drag = None
            panel.index = index
            for row, values in rows:
                row.clear()
                row.update(values)
            panel.rows[:] = [row for row, _ in rows]
        self.events.drafts = state.drafts
        self._reveal(state.section, state.field)
        self.on_change()
        return "break"

    def _reveal(self, section, field, index=None):
        page = self.layout if section == "controls" else self.events
        if index is not None:
            page.index = index
        self.restore_field = field
        if self.tabs.select() == str(page.page):
            self._show(None)
        else:
            self.tabs.select(page.page)

    def issue(self, *, locate=False):
        """Typing may leave a temporary invalid draft. Move focus only on request."""
        try:
            validate(self.design)
        except _RowIssue as exc:
            if locate:
                self._reveal(exc.section, exc.field, exc.index)
            return exc.guidance, True
        except ValueError as exc:
            return str(exc), False
        return "", False

    def snapshot(self):
        validate(self.design)
        return copy.deepcopy(self.design)


class _Panel:
    def __init__(self, editor, section, title):
        import tkinter as tk
        from tkinter import ttk
        self.editor, self.section = editor, section
        self.is_ui = section == "controls"
        self.rows = editor.design[section]
        self.index = 0 if self.rows else -1
        self.drag = None
        self.drafts = {}
        self.variables = []
        self.page = ttk.Frame(editor.tabs, padding=8)
        editor.tabs.add(self.page, text=title)
        self.page.rowconfigure(0, weight=1)
        for col, size, weight in ((0, 184, 1), (1, 268, 5), (2, 222, 2)):
            self.page.columnconfigure(col, minsize=size, weight=weight)
        rail = ttk.Frame(self.page)
        rail.grid(row=0, column=0, sticky="nsew")
        self.heading = self._label(rail, "", bold=True)
        self.heading.pack(anchor="w", pady=(1, 8))
        add = ttk.Frame(rail)
        add.pack(fill="x")
        self.add = self._button(add, "添加" if self.is_ui else "＋ 添加规则", self._add, primary=True)
        self.add.pack(side="right" if self.is_ui else "top", fill="x")
        if self.is_ui:
            self.kind = self._combo(add, _KINDS.values())
            self.kind.pack(side="left", fill="x", expand=True, padx=(0, 5))
            self.kind.current(0)
        self._label(rail, "拖动列表项调整顺序").pack(side="bottom", anchor="w", pady=(6, 0))
        actions = ttk.Frame(rail)
        actions.pack(side="bottom", fill="x")
        self.up = self._button(actions, "上移", lambda: self._move(self.index - 1))
        self.down = self._button(actions, "下移", lambda: self._move(self.index + 1))
        self.remove = self._button(actions, "删除", self._remove)
        for button in (self.up, self.down, self.remove):
            button.pack(side="left", expand=True, fill="x", padx=1)
        rail_list = ttk.Frame(rail)
        rail_list.pack(fill="both", expand=True, pady=8)
        self.items = tk.Listbox(rail_list, exportselection=False, relief="flat", height=1, width=1,
                                highlightthickness=1, highlightbackground="#DFDAEA", activestyle="none",
                                font=editor.font, foreground=_INK, selectbackground="#E6DFFF",
                                selectforeground="#493387")
        scroll = ttk.Scrollbar(rail_list, command=self.items.yview)
        self.items.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right", fill="y")
        self.items.pack(side="left", fill="both", expand=True)
        self.items.bind("<Configure>", self._list_rows)
        self.items.bind("<<ListboxSelect>>", self._selected)
        self.items.bind("<ButtonPress-1>", self._press)
        self.items.bind("<B1-Motion>", self._drag)
        self.items.bind("<ButtonRelease-1>", self._release)
        center = ttk.Frame(self.page)
        center.grid(row=0, column=1, sticky="nsew", padx=12)
        self.mobile = tk.BooleanVar(center)
        self.glass = tk.BooleanVar(center)
        if self.is_ui:
            modes = ttk.Frame(center)
            modes.pack(fill="x", pady=(0, 6))
            for text, value in (("手机宽度", self.mobile), ("毛玻璃", self.glass)):
                ttk.Checkbutton(modes, text=text, variable=value, style="Designer.TCheckbutton",
                                command=self._paint).pack(side="left", padx=(0, 6))
        else:
            self._label(center, "规则按列表顺序执行", bold=True).pack(anchor="w", pady=(1, 8))
        tip = "控件一览  ·  进入「场景预览」试用开关" if self.is_ui else "逻辑示意 · 不执行插件"
        self._label(center, tip).pack(side="bottom", pady=(6, 0))
        self.canvas = tk.Canvas(center, width=1, height=1, highlightthickness=0, background="#e0eaf5")
        bar = ttk.Scrollbar(center, command=self.canvas.yview)
        self.canvas.configure(yscrollcommand=bar.set, yscrollincrement=12)
        bar.pack(side="right", fill="y")
        self.canvas.pack(fill="both", expand=True)
        self.canvas.bind("<Configure>", self._paint)
        self.canvas.bind("<Button-1>", self._click)
        self.canvas.bind("<MouseWheel>", lambda e: self.canvas.yview_scroll(-3 if e.delta > 0 else 3, "units"))
        for number, distance in ((4, -3), (5, 3)):
            self.canvas.bind(f"<Button-{number}>", lambda e, d=distance: self.canvas.yview_scroll(d, "units"))
        self.bounds = []
        side = ttk.Frame(self.page)
        side.grid(row=0, column=2, sticky="nsew")
        self.viewport = tk.Canvas(side, width=1, height=1, highlightthickness=0,
                                  background=ttk.Style(side).lookup("TFrame", "background") or "#f1f5fa")
        vbar = ttk.Scrollbar(side, command=self.viewport.yview)
        vbar.pack(side="right", fill="y")
        self.viewport.configure(yscrollcommand=vbar.set)
        self.viewport.pack(fill="both", expand=True)
        self.form = ttk.Frame(self.viewport)
        slot = self.viewport.create_window(0, 0, anchor="nw", window=self.form)
        self.viewport.bind("<Configure>", lambda e: self.viewport.itemconfigure(slot, width=e.width))
        self.form.bind("<Configure>", lambda e: self.viewport.configure(scrollregion=self.viewport.bbox("all")))
        self.form.bind("<Destroy>", lambda _: self._clear_traces())
        bind_scrolling(self.viewport, self.form)
        self.select(self.index)

    def _label(self, parent, text, *, bold=False):
        from tkinter import ttk
        return ttk.Label(parent, text=text, font=self.editor.bold if bold else self.editor.font,
                         style="Designer.TLabel", foreground=_INK if bold else _MUTED)

    @staticmethod
    def _button(parent, text, command, primary=False):
        from tkinter import ttk
        return ttk.Button(parent, text=text, command=command, width=0,
                          style="Add.Designer.TButton" if primary else "Designer.TButton")

    def _combo(self, parent, choices):
        from tkinter import ttk
        combo = ttk.Combobox(parent, values=list(choices), state="readonly", width=1,
                             font=self.editor.font, style="Designer.TCombobox")
        # A wheel gesture over a closed combo must never change the design.
        for sequence in ("<MouseWheel>", "<Button-4>", "<Button-5>"):
            combo.bind(sequence, lambda _: "break")
        return combo

    def _summary(self, index, *, dialog=False):
        row = self.rows[index]
        if self.is_ui:
            text = row["text"][:80].strip() or "未填写"
            label = f" {index + 1}  {_KINDS[row['kind']]} · {text}"
        else:
            label = f" {index + 1}  {_EVENTS[row['event']]} · {_ACTIONS[row['action']]}"
        if dialog:
            return label
        width = self.items.winfo_width()
        return fit_text(self.items, label, self.editor.font, width - 10) if width > 40 else label

    def _list_rows(self, event=None):
        labels = tuple(self._summary(i) for i in range(len(self.rows)))
        if self.items.get(0, "end") == labels:
            return
        first = self.items.nearest(0)
        self.items.delete(0, "end")
        if labels:
            self.items.insert("end", *labels)
            self.items.yview(first)
            if event is not None and self.index >= 0:
                # Resizing the list must not recreate fields or lose partial edits.
                self.drag = None
                self.items.selection_set(self.index)
                self.items.activate(self.index)

    def select(self, index, changed=False, *, reveal=True):
        self.editor.end_typing()
        self.index = index
        self.heading.configure(text=("界面控件" if self.is_ui else "事件规则") + f"  {len(self.rows)}/32")
        self.add.configure(state="normal" if len(self.rows) < 32 else "disabled")
        self.up.configure(state="normal" if index > 0 else "disabled")
        self.down.configure(state="normal" if 0 <= index < len(self.rows) - 1 else "disabled")
        self.remove.configure(state="normal" if index >= 0 else "disabled")
        self._list_rows()
        self.items.selection_clear(0, "end")
        if index >= 0:
            self.items.selection_set(index)
            self.items.activate(index)
            if reveal:
                self.items.see(index)
        self._properties()
        self._paint()
        if changed:
            self.editor.on_change()

    def _selected(self, _event):
        selected = self.items.curselection()
        if selected and selected[0] != self.index:
            self.select(selected[0])

    def _press(self, event):
        self.items.focus_set()
        self.drag = None
        if self.rows:
            index = self.items.nearest(event.y)
            box = self.items.bbox(index)
            if box and box[1] <= event.y <= box[1] + box[3]:
                self.select(index, reveal=False)
                self.drag = event.y
        return "break"

    def _drag(self, event):
        if self.drag is not None:
            target = self._drop_index(event)
            self.items.selection_clear(0, "end")
            self.items.selection_set(target)
        return "break"

    def _drop_index(self, event):
        if (abs(event.y - self.drag) < max(4, self.items.winfo_pixels("1m"))
                or not 0 <= event.x < self.items.winfo_width()
                or not 0 <= event.y < self.items.winfo_height()):
            return self.index
        return self.items.nearest(event.y)

    def _release(self, event):
        if self.drag is not None:
            index, self.drag = self._drop_index(event), None
            self.items.selection_clear(0, "end")
            self.items.selection_set(self.index)
            self._move(index)
        return "break"

    def _click(self, event):
        y = self.canvas.canvasy(event.y)
        for i, (start, end) in enumerate(self.bounds):
            if start <= y <= end:
                self.select(i)
                break

    def _add(self):
        if len(self.rows) >= 32:
            return
        row = _new_control(self.rows, list(_KINDS)[self.kind.current()]) if self.is_ui else _new_rule()
        self.editor.remember(self)
        self.rows.append(row)
        self.select(len(self.rows) - 1, True)

    def _move(self, destination):
        if 0 <= destination < len(self.rows) and destination != self.index:
            self.editor.remember(self)
            self.rows.insert(destination, self.rows.pop(self.index))
            self.select(destination, True)

    def _remove(self):
        from tkinter import messagebox
        row = self.rows[self.index]
        used = next(_links(self.editor.design, row.get("key")), None)
        if used:
            item = "控件" if used[0] == "controls" else "规则"
            messagebox.showwarning("仍在使用", f"第 {used[1]} 个{item}引用了此开关，请先解除关联。", parent=self.page)
        elif messagebox.askyesno("删除", f"确定删除{self._summary(self.index, dialog=True)}？", parent=self.page):
            self.editor.remember(self)
            self.drafts.pop(id(row), None)
            if row.get("key"):
                self.editor.events._update_targets(row["key"], None)
            self.rows.pop(self.index)
            self.select(min(self.index, len(self.rows) - 1), True)

    def _update_targets(self, old, new):
        for draft in self.drafts.values():
            for key in list(draft):
                if key[0] == "target" and draft[key] == old:
                    if new is None:
                        del draft[key]
                    else:
                        draft[key] = new

    def _rename(self):
        from tkinter import messagebox, simpledialog
        row = self.rows[self.index]
        # simpledialog owns the grab while open. Restore the designer's modal
        # grab afterwards so the active studio project cannot change underneath.
        owner = self.page.grab_current()
        try:
            name = simpledialog.askstring("更改配置键", "使用小写字母、数字和下划线，以字母开头，最多 32 位。\n"
                                          "关联项会自动更新，旧配置的值不会迁移。请勿复用已发布的旧键，以免读到旧设置。",
                                          initialvalue=row["key"], parent=self.page.winfo_toplevel())
        finally:
            if owner is not None and owner.winfo_exists():
                owner.grab_set()
        if name is None or name == row["key"]:
            return
        try:
            old = row["key"]
            before = self.editor._capture(self.section)
            _rename(self.editor.design, row, name)
        except ValueError as exc:
            messagebox.showwarning("无法更改配置键", str(exc), parent=self.page)
        else:
            self.editor.remember(self, before=before)
            self.editor.events._update_targets(old, name)
            self.select(self.index, True)

    def _edit(self, field, value, *, rebuild=False, typing=False):
        row = self.rows[self.index]
        if row.get(field, "plain" if field == "tone" else None) == value:
            return
        self.editor.remember(self, field if typing else "")
        if self.is_ui:
            if field == "tone" and value == "plain" and row["kind"] != "hint":
                row.pop(field, None)
            else:
                row[field] = value
        else:
            _set_rule(row, field, value, self.switches, self.drafts.setdefault(id(row), {}))
        if rebuild:
            self.select(self.index, True)
        else:
            if self.is_ui and field == "text":
                self.items.delete(self.index)
                self.items.insert(self.index, self._summary(self.index))
                self.items.selection_set(self.index)
                self.items.activate(self.index)
            if field in ("text", "scene"):
                self._update_count()
            self._paint()
            self.editor.on_change()

    def _update_count(self):
        if self.count is None:
            return
        row = self.rows[self.index]
        text = row["text"]
        label = f"{len(text)}/80"
        color = _MUTED
        if not text.strip() or len(text) > 80:
            color = "#AD361F"
        elif row.get("kind") in ("banner", "badge", "hint"):
            caption = ribbon_text(row["kind"], text, row.get("scene", "Battle"))
            if len(caption) < len(text):
                label, color = "游戏内省略  " + label, "#94541A"
            elif caption != text:
                label, color = "转为全角  " + label, _ACCENT
        self.count.configure(text=label, foreground=color)

    def _entry(self, title, field, *, numeric=False):
        import tkinter as tk
        from tkinter import ttk
        if field == "text":
            line = ttk.Frame(self.form)
            line.pack(fill="x", pady=(4, 0))
            self._label(line, title).pack(side="left")
            self.count = self._label(line, "")
            self.count.configure(font=("Microsoft YaHei UI", -13))
            self.count.pack(side="right")
            self._update_count()
        else:
            self._label(self.form, title).pack(anchor="w", pady=(4, 0))
        value = tk.StringVar(self.form, value=self.rows[self.index][field])
        entry = ttk.Entry(self.form, textvariable=value, width=1, font=self.editor.font, style="Designer.TEntry")
        entry.pack(fill="x")
        self.entries[field] = entry
        entry.bind("<FocusOut>", self.editor.end_typing, add="+")

        def update(*_args):
            # Keep partial values (e.g. "-" or "") until corrected. Saving an
            # invalid draft must fail instead of reusing the last valid value.
            raw = value.get()
            parsed = int(raw) if numeric and re.fullmatch("-?[0-9]{1,10}", raw) else raw
            self._edit(field, parsed, typing=True)

        self.variables.append((value, value.trace_add("write", update)))

    def _choice(self, title, field, options, *, rebuild=False):
        self._label(self.form, title).pack(anchor="w", pady=(4, 0))
        combo = self._combo(self.form, options.values())
        keys = list(options)
        combo.current(keys.index(self.rows[self.index][field]))
        combo.pack(fill="x")
        combo.bind("<<ComboboxSelected>>", lambda _: self._edit(field, keys[combo.current()], rebuild=rebuild))

    def _palette(self):
        import tkinter as tk
        from tkinter import ttk
        self._label(self.form, "配色").pack(anchor="w", pady=(6, 3))
        grid = ttk.Frame(self.form)
        grid.pack(fill="x")
        tone = tk.StringVar(grid, value=self.rows[self.index].get("tone", "plain"))
        mark = tk.Frame(grid, background=_ACCENT, height=3)

        def select():
            mark.grid(column=list(TONES).index(tone.get()), row=1, sticky="ew", padx=(0, 3))

        def choose():
            self._edit("tone", tone.get())
            select()

        for i, (key, title) in enumerate(TONES.items()):
            grid.columnconfigure(i, weight=1, uniform="tone")
            choice = tk.Radiobutton(grid, variable=tone, value=key, text=title, indicatoron=False,
                                    font=("Microsoft YaHei UI", -13, "bold"), width=1, padx=0, pady=5,
                                    relief="flat", offrelief="flat", borderwidth=0, highlightthickness=1,
                                    highlightbackground=PLATE, highlightcolor=_ACCENT, cursor="hand2",
                                    background=TAPE, foreground=INK[key], selectcolor=PLATE,
                                    activebackground="#52486B", activeforeground=INK[key],
                                    command=choose)
            choice.grid(row=0, column=i, padx=(0, 3), sticky="ew")
        select()

    def _hint(self, message):
        hint = self._label(self.form, message)
        hint.configure(wraplength=215, justify="left", font=("Microsoft YaHei UI", -13))
        hint.pack(fill="x", pady=(8, 0))
        hint.bind("<Configure>", lambda e: hint.configure(wraplength=max(100, e.width - 6)))

    def _clear_traces(self):
        for value, callback in self.variables:
            value.trace_remove("write", callback)
        self.variables.clear()

    def _properties(self):
        self._clear_traces()
        self.entries = {}
        self.count = None
        self.viewport.yview_moveto(0)
        for widget in self.form.winfo_children():
            widget.destroy()
        if self.index < 0:
            self._hint("从左侧选择控件并添加到界面。" if self.is_ui else "添加规则，指定触发事件、条件和动作。")
            return
        row = self.rows[self.index]
        self.switches = {c["key"]: f"{number}  {c['text'][:12]} · {c['key']}"
                         for number, c in enumerate(self.editor.design["controls"], 1)
                         if c["kind"] in _SWITCHES}
        when = {"": "不限制", **self.switches}
        if not self.is_ui:
            self._label(self.form, f"规则 {self.index + 1}", bold=True).pack(anchor="w")
            self._choice("当", "event", _EVENTS, rebuild=True)
            event = row["event"]
            if event != "turn":
                self._choice("轮次条件" if event == "round" else "技能 ID 条件",
                             "op", _operators(event), rebuild=True)
                if row["op"] != "any":
                    self._entry("技能 ID · 允许 0" if event == "skill" else "比较值 · 正整数", "value", numeric=True)
            if self.switches:
                self._choice("且开关已开启", "when", when, rebuild=True)
            actions = {k: v for k, v in _ACTIONS.items() if self.switches or k in ("warn", "info")}
            self._choice("执行", "action", actions, rebuild=True)
            if row["target"]:
                self._choice("目标开关", "target", self.switches, rebuild=True)
                if row["when"] == row["target"] and row["action"] in ("on", "toggle"):
                    effect = "此规则无法开启开关。" if row["action"] == "on" else "此规则只能关闭开关。"
                    self._hint(effect + "请将「且开关已开启」设为「不限制」。")
                else:
                    self._hint("按收到事件的次数执行。变更会影响本次事件的后续规则。")
            else:
                self._entry("日志内容", "text")
                token = {"round": "可用 {round} 引用轮次。", "skill": "可用 {skill} 引用技能 ID。",
                         "turn": "不支持占位符。"}[event]
                self._hint("单行最多 80 字。" + token + ("" if self.switches else "添加开关后可关联规则。"))
            return
        kind = row["kind"]
        self._label(self.form, _KINDS[kind] + "属性", bold=True).pack(anchor="w")
        self._entry("显示文字", "text")
        if "key" in row:
            self._button(self.form, "更改配置键", self._rename).pack(fill="x", pady=(10, 0))
            self._hint(row["key"])
        if kind in _SWITCHES:
            self._choice("默认状态", "default", {True: "开", False: "关"})
            where = "插件设置页" if kind == "toggle" else "悬浮球快捷菜单"
            self._hint(f"显示在{where}，可控制横幅、徽章和怪物提示，也可关联事件规则。")
        elif kind == "slider":
            for title, field in (("最小值", "min"), ("最大值", "max"), ("默认值", "default")):
                self._entry(title, field, numeric=True)
            self._hint("填写 -10000 到 10000 的整数，默认值应在滑动范围内。")
        elif kind in ("banner", "badge", "hint"):
            if kind != "hint":
                scenes = {k: v for k, v in _SCENES.items() if kind == "badge" or k != "Battle"}
                self._choice("显示场景", "scene", scenes)
            self._palette()
            self._choice("仅在开关开启时显示", "when", when)
            self._button(self.form, "在场景中查看", self._show_scene).pack(fill="x", pady=(12, 0))
            detail = {"badge": "徽章对场景内所有角色卡生效。", "banner": "横幅显示在房间顶部。",
                      "hint": "显示在每个怪物名牌上。最多约 8 个汉字，配套核心支持右栏收纳。"}[kind]
            self._hint(detail + "游戏单行显示，超宽文字会省略，标记符号会转为全角。")
        elif kind == "button":
            if any("key" in control for control in self.rows):
                self._hint("点击后会恢复本插件的全部默认设置，包括快捷开关和滑动条。")
            else:
                self._hint("还没有可重置的配置。请添加开关或滑动条。")
        else:
            self._hint("显示在插件设置页，可用作分组标题或简短说明。")

    def _show_scene(self):
        self.editor.preview.locator.selected = self.rows[self.index]
        self.editor.preview.scene.set(self.rows[self.index].get("scene", "Battle"))
        self.editor.tabs.select(self.editor.preview.page)

    def _paint(self, _event=None):
        canvas = self.canvas
        canvas.delete("all")
        self.bounds.clear()
        width, height = canvas.winfo_width(), canvas.winfo_height()
        if width < 40 or height < 40:
            return
        dark = self.glass.get()
        card, ink, muted, accent = (("#233e5d", "#eff7ff", "#bdd2ea", "#75e1e3") if dark else
                                   ("#ffffff", _INK, _MUTED, _ACCENT))
        canvas.configure(background="#142740" if dark else "#EAE6F2")
        if not self.rows:
            canvas.configure(scrollregion=(0, 0, width, height))
            canvas.yview_moveto(0)
            canvas.create_text(width / 2, height / 2, text="还没有控件" if self.is_ui else "还没有规则",
                               font=self.editor.font, fill=muted)
            return
        margin = max(10, (width - min(312, int(width * 0.75))) // 2) if self.mobile.get() else 10
        names = {row["key"]: row["text"] for row in self.editor.design["controls"] if row["kind"] in _SWITCHES}
        left, right = margin + 12, width - margin - 12
        y = 12
        for i, row in enumerate(self.rows):
            kind = row.get("kind")
            selected = i == self.index
            start = y
            if self.is_ui:
                section = (_SCENES[row["scene"]] if "scene" in row else "怪物名牌" if kind == "hint"
                           else "快捷菜单" if kind == "quick" else "设置页")
                title = f"{section}  /  {_KINDS[kind]}"
                text = row["text"]
            else:
                op = row["op"]
                title = f"{i + 1:02d}  ·  {_EVENTS[row['event']]}"
                if op != "any":
                    name = "轮次" if row["event"] == "round" else "技能 ID"
                    title += (f"  /  每 {str(row['value'])[:12]} 轮" if op == "every" else
                              f"  /  {name}{_OPS[op]} {str(row['value'])[:12]}")
                text = _ACTIONS[row["action"]] + "   " + (row["text"] or row["target"])
            y = self._line(left, y + 9, right, title, accent if selected else muted, small=True)
            if row.get("when"):
                key = row["when"]
                y = self._line(left, y + 4, right, "需开启  " + (names.get(key) or key)[:80], muted, small=True)
            has_switch = kind in _SWITCHES
            if has_switch:
                fill = accent if row["default"] else "#8ea0b5"
                canvas.create_line(right - 27, y + 15, right - 10, y + 15, fill=fill, width=19, capstyle="round")
                x = right - (10 if row["default"] else 27)
                canvas.create_oval(x - 6, y + 9, x + 6, y + 21, outline="", fill=card)
            text = text[:110] or "未填写"
            if kind in ("button", "badge", "banner", "hint"):
                background = {"button": _ACCENT, "badge": "#172438", "banner": "#151F33", "hint": TAPE}[kind]
                tone = row.get("tone", "plain")
                if kind in ("badge", "banner") and tone != "plain":
                    background = PLATE
                if kind != "button":
                    rendered = ribbon_text(kind, text, row.get("scene", "Battle"))
                    if rendered != text:
                        y = self._line(left, y + 4, right, "单行显示 · 已缩短文字或转换标记", muted, small=True)
                    text = rendered
                y = self._ribbon(left, y + 6, right, text, background, kind, INK[tone])
            else:
                y = self._line(left, y + 6, right - (48 if has_switch else 0), text, ink)
            if kind == "slider":
                low, high, value = (row[k] for k in ("min", "max", "default"))
                if all(type(n) is int for n in (low, high, value)) and low < high and low <= value <= high:
                    x = left + (right - left) * (value - low) / (high - low)
                    canvas.create_line(left, y + 14, right, y + 14, width=4, fill="#94abc3")
                    canvas.create_line(left, y + 14, x, y + 14, width=4, fill=accent)
                    canvas.create_oval(x - 6, y + 8, x + 6, y + 20, fill=accent, outline="")
                    y = self._line(left, y + 24, right, f"{low} 至 {high}   默认 {value}", muted, small=True)
                else:
                    y = self._line(left, y + 6, right, "请检查滑动范围与默认值", "#cb5a32", small=True)
            y += 12
            self.bounds.append((start, y))
            bg = rounded(canvas, (margin, start, width - margin, y), 10, card, width=2,
                         outline=accent if selected else card)
            canvas.tag_lower(bg)
            y += 10
        canvas.configure(scrollregion=(0, 0, width, max(height, y)))
        top, bottom = self.bounds[self.index]
        view = canvas.canvasy(0)
        if top < view or bottom > view + height:
            offset = top - 8 if top < view or bottom - top >= height else bottom - height + 10
            canvas.yview_moveto(max(offset, 0) / max(height, y))

    def _line(self, x, y, right, text, color, *, small=False):
        font = ("Microsoft YaHei UI", -13) if small else self.editor.bold
        line = self.canvas.create_text(x, y, text=text, fill=color, font=font, anchor="nw", width=max(25, right - x))
        return self.canvas.bbox(line)[3]

    def _ribbon(self, left, top, right, text, color, kind, ink):
        stretch = kind == "banner"
        available = max(25, right - left - 20)
        x = (left + right) / 2 if stretch else left + 10
        label = self.canvas.create_text(x, top + 6, text=text, fill=ink, font=self.editor.font,
                                        width=available if kind == "button" else 0, anchor="n" if stretch else "nw")
        # Narrow previews may have less space than the host's character budget.
        if kind != "button":
            x1, _, x2, _ = self.canvas.bbox(label)
            if x2 - x1 > available:
                low, high = 0, len(text)
                while high - low > 1:
                    mid = (low + high) // 2
                    self.canvas.itemconfigure(label, text=text[:mid] + "…")
                    x1, _, x2, _ = self.canvas.bbox(label)
                    if x2 - x1 > available:
                        high = mid
                    else:
                        low = mid
                self.canvas.itemconfigure(label, text=text[:low] + "…")
        _, _, x2, y2 = self.canvas.bbox(label)
        if kind == "hint":
            block = tape(self.canvas, left+3, top, x2+7, y2+6)
        else:
            block = rounded(self.canvas, (left, top, right if stretch else x2 + 10, y2 + 6),
                            14, color, outline="")
        self.canvas.tag_lower(block, label)
        return y2 + 6
