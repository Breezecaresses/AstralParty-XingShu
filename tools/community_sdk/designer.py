"""Modal studio tools. Import Tk only after the user opens a desktop window."""
import json
import os
from pathlib import Path
import tkinter as tk
from tkinter import filedialog, messagebox, ttk

from . import environment, visual_project as projects
from .project import require, segment
from .visual_editor import Editor, bind_scrolling
from .studio import title_mark


def _window(parent, title, width, height):
    win = tk.Toplevel(parent)
    win.withdraw()
    win.title("星枢 · " + title)
    win.transient(parent)
    win.configure(background="#f1f5fa")
    w = min(width, win.winfo_screenwidth() - 34)
    h = min(height, win.winfo_screenheight() - 88)
    x = max(0, min(parent.winfo_rootx() + (parent.winfo_width() - w) // 2, win.winfo_screenwidth() - w))
    y = max(0, min(parent.winfo_rooty() + (parent.winfo_height() - h) // 2, win.winfo_screenheight() - h - 78))
    win.geometry(f"{w}x{h}+{x}+{y}")
    win.minsize(min(640, w), min(480, h))
    return win


def _modal(win):
    parent = win.grab_current()
    try:
        win.deiconify()
        win.wait_visibility()
        win.grab_set()
        win.wait_window()
    finally:
        if parent is not None and parent.winfo_exists():
            parent.grab_set()


def _scroll(parent, width=0, height=0):
    """Provide an overflow fallback for large fonts and small laptop displays."""
    area = ttk.Frame(parent, width=1, height=1)
    area.pack(fill="both", expand=True)
    # Keep scrollbar pack/unpack from changing the outer container's requested size
    # (which otherwise oscillates at high DPI when a vertical scrollbar's min height
    # exceeds the viewport's initial share and makes the content suddenly fit).
    area.pack_propagate(False)
    view = tk.Canvas(area, highlightthickness=0, background="#f1f5fa", width=1, height=1)
    view.pack(fill="both", expand=True)
    vertical = ttk.Scrollbar(area, orient="vertical", command=view.yview)
    horizontal = ttk.Scrollbar(area, orient="horizontal", command=view.xview)
    panel = ttk.Frame(view)

    def scroll_x(first, last):
        horizontal.set(first, last)
        panel.place_configure(x=-int(view.canvasx(0)))

    def scroll_y(first, last):
        vertical.set(first, last)
        panel.place_configure(y=-int(view.canvasy(0)))

    view.configure(yscrollcommand=scroll_y, xscrollcommand=scroll_x)

    def fit(_=None):
        w = max(width, panel.winfo_reqwidth(), view.winfo_width())
        h = max(height, panel.winfo_reqheight(), view.winfo_height())
        panel.place_configure(width=w, height=h)
        view.configure(scrollregion=(0, 0, w, h))
        # A withdrawn Toplevel can deliver Configure while its children are
        # still being mapped. Keep the viewport managed throughout that pass.
        for bar, needed, side, fill in ((horizontal, w > view.winfo_width(), "bottom", "x"),
                                        (vertical, h > view.winfo_height(), "right", "y")):
            if needed and not bar.winfo_manager():
                bar.pack(side=side, fill=fill, before=view)
            elif not needed and bar.winfo_manager():
                bar.pack_forget()

    view.bind("<Configure>", fit)
    view.bind("<Map>", fit)
    panel.bind("<Configure>", fit)
    bind_scrolling(view, panel)
    return panel, view, fit


def _action(parent, text, callback, accent=False):
    style = "Action.TButton" if accent else "TButton"
    if parent.winfo_fpixels("1i") >= 156:
        style = "Compact." + style
        ttk.Style(parent).configure(style, font=("Microsoft YaHei UI", -18))
    button = ttk.Button(parent, text=text, style=style, command=callback, width=0)
    button.pack(side="right", padx=(7, 0))
    return button


def _header(win, title):
    row = ttk.Frame(win, padding=(18, 12), style="Bar.TFrame")
    row.pack(fill="x", pady=(0, 8))
    title_mark(row, title)
    return row


class Wizard:
    def __init__(self, parent, game=None):
        self.result = None
        self.game = game
        self.win = w = _window(parent, "新建项目", 758, 592)
        self.step = tk.StringVar(w)
        ttk.Label(_header(w, "新建可视化项目"), textvariable=self.step,
                  style="Bar.TLabel", foreground="#FFC83D").pack(side="right")
        footer = ttk.Frame(w, padding=(18, 10))
        footer.pack(side="bottom", fill="x")
        self.next = _action(footer, "下一步", self.advance, True)
        self.back = _action(footer, "取消", self.previous)
        self.note = tk.StringVar(w)
        ttk.Label(footer, textvariable=self.note, wraplength=355, foreground="#48637d").pack(side="left")
        content, self.view, self.fit = _scroll(w)
        self.first = page = ttk.Frame(content, padding=(24, 6))
        self.second = ttk.Frame(content, padding=(24, 6))
        page.columnconfigure(1, weight=1)
        self.fields = {}
        for i, (key, label, initial) in enumerate((
                ("name", "插件名称", "房间提醒"), ("author", "作者署名", ""),
                ("id", "插件 ID", ""), ("version", "版本", "1.0.0"),
                ("description", "简介", "显示房间横幅并记录回合开始。"))):
            ttk.Label(page, text=label).grid(row=i, column=0, sticky="w", padx=(0, 12), pady=8)
            self.fields[key] = tk.StringVar(w, value=initial)
            entry = ttk.Entry(page, textvariable=self.fields[key], width=22)
            entry.grid(row=i, column=1, sticky="ew", pady=5, ipady=3)
            if key == "author":
                self.author = entry
        self.auto = tk.BooleanVar(w, value=True)
        ttk.Checkbutton(page, variable=self.auto, text="自动生成", command=self.suggest).grid(
            row=2, column=2, padx=(8, 0))
        for key in ("author", "name"):
            self.fields[key].trace_add("write", self.suggest)
        self.fields["id"].trace_add("write", self.custom)
        self.suggest()
        ttk.Label(page, text="目标平台").grid(row=5, column=0, sticky="w", pady=8)
        row = ttk.Frame(page)
        row.grid(row=5, column=1, sticky="w")
        self.platforms = {}
        for key, label in (("windows", "Windows"), ("android", "Android")):
            var = self.platforms[key] = tk.BooleanVar(w, value=key == "windows")
            ttk.Checkbutton(row, variable=var, text=label).pack(side="left", padx=(0, 12))
        ttk.Label(page, text="ID 决定项目身份和配置归属。发布后请保持不变。创建时会检查同级项目和所选游戏目录，"
                             "不会联网查询工坊。Android 仅声明目标平台，本地部署仅支持 Windows。",
                  wraplength=540, foreground="#48637d").grid(row=6, column=0, columnspan=3, sticky="w", pady=(14, 0))
        panel = self.second
        panel.columnconfigure(1, weight=1)
        self.identity = ttk.Label(panel, foreground="#165fbd", wraplength=570)
        self.identity.grid(row=0, column=0, columnspan=3, sticky="w", pady=4)
        self.modules = {}
        for i, (key, label, detail) in enumerate((
                ("quick", "快捷开关", "控制所选提示或回合日志，保存玩家偏好"),
                ("banner", "房间横幅", "在等待房间顶部显示提示语"),
                ("badge", "角色徽章", "选角时在所有角色卡上显示标识"),
                ("settings", "设置页面", "含滑条、开关和重置按钮。匹配本机游戏后自动补齐设置页引用"),
                ("events", "事件规则", "在回合开始时写入日志，可配合回放模拟器验证"),
                ("hint", "怪物提示", "在怪物名牌上显示提示条，沿用棋盘避让。发行需要游戏类型引用")), 1):
            var = self.modules[key] = tk.BooleanVar(w, value=key in ("quick", "banner", "events"))
            option = ttk.Checkbutton(panel, text=label, variable=var)
            option.grid(row=i, column=0, sticky="w", padx=(0, 10), pady=6)
            if i == 1:
                self.first_option = option
            ttk.Label(panel, text=detail, wraplength=450, foreground="#48637d").grid(
                row=i, column=1, columnspan=2, sticky="w")
        self.parent = tk.StringVar(w)
        self.folder = tk.StringVar(w)
        location = len(self.modules) + 1
        for i, (label, var) in enumerate((("保存位置", self.parent), ("新目录名", self.folder)), location):
            ttk.Label(panel, text=label).grid(row=i, column=0, sticky="w", pady=8)
            ttk.Entry(panel, textvariable=var, width=20).grid(row=i, column=1, sticky="ew", padx=(0, 8), ipady=3)
        ttk.Button(panel, text="浏览…", command=self.browse).grid(row=location, column=2)
        ttk.Label(panel, text="仅在新目录中创建源码。之后可以继续添加控件和规则，无需启动游戏。",
                  foreground="#48637d", wraplength=550).grid(row=location + 2, column=0, columnspan=3, sticky="w", pady=8)
        self.page(False)
        w.bind("<Escape>", lambda _: self.previous())
        w.bind("<Return>", self._enter)

    def _enter(self, event):
        page = self.second if self.final else self.first
        if isinstance(event.widget, ttk.Entry) and event.widget.master is page and event.widget.winfo_ismapped():
            self.advance()
            return "break"

    def suggested(self):
        return projects.suggest_id(self.fields["author"].get(), self.fields["name"].get())

    def suggest(self, *_):
        if self.auto.get():
            self.fields["id"].set(self.suggested())

    def custom(self, *_):
        if self.fields["id"].get() != self.suggested():
            self.auto.set(False)

    def browse(self):
        directory = filedialog.askdirectory(parent=self.win, title="选择用于存放新项目的文件夹", mustexist=True)
        if directory:
            self.parent.set(directory)

    def page(self, second):
        self.final = second
        self.step.set("02 / 02   功能与位置" if second else "01 / 02   项目信息")
        self.next.configure(text="创建并设计" if second else "下一步")
        self.back.configure(text="上一步" if second else "取消")
        self.note.set("至少选一项功能，并选择保存位置。" if second else "填写名称和署名，或直接编辑插件 ID。")
        old, new = (self.first, self.second) if second else (self.second, self.first)
        for page, state in ((old, "disabled"), (new, "!disabled")):
            for entry in page.winfo_children():
                if isinstance(entry, ttk.Entry):
                    entry.state([state])
        old.pack_forget()
        new.pack(fill="both", expand=True)
        self.win.update_idletasks()
        self.fit()
        self.view.xview_moveto(0)
        self.view.yview_moveto(0)
        (self.first_option if second else self.author).focus_set()

    def previous(self):
        if self.final:
            self.page(False)
        else:
            self.win.destroy()

    def advance(self):
        try:
            values = {k: v.get().strip() for k, v in self.fields.items()}
            meta = projects.metadata(values.pop("id"), **values, platforms=[
                key for key, var in self.platforms.items() if var.get()])
            if not self.final:
                if self.folder.get() in ("", getattr(self, "previous_id", "")):
                    self.folder.set(meta["id"])
                self.previous_id = meta["id"]
                self.identity.configure(text=f"{meta['author']}  ·  {meta['id']}")
                self.page(True)
                return
            require(self.parent.get().strip(), "请选择保存位置")
            base = Path(self.parent.get())
            require(base.is_absolute(), "请填写保存位置的绝对路径")
            name = self.folder.get()
            segment(name)
            design = projects.starter(**{key: var.get() for key, var in self.modules.items()})
            self.result = projects.create(base / name, meta, design, game=self.game)
            self.win.destroy()
        except (ValueError, OSError) as exc:
            messagebox.showwarning("请检查项目信息", str(exc), parent=self.win)


_SCENE_FEATURES = {"quick": True, "banner": True, "badge": True, "hint": True,
                   "settings": False, "events": False}


def wizard(parent, game, *, from_sample=False):
    dialog = Wizard(parent, game)
    if from_sample:
        dialog.fields["name"].set("场景提示")
        dialog.fields["description"].set("用快捷开关控制房间横幅、角色徽章和怪物提示。")
        for key, enabled in _SCENE_FEATURES.items():
            dialog.modules[key].set(enabled)
        dialog.note.set("已预选示例功能，下一步仍可修改。")
    _modal(dialog.win)
    return dialog.result


def _preview(win, design):
    text = projects.source(design).decode()
    dialog = _window(win, "生成源码预览", 850, 620)
    _action(_header(dialog, "Plugin.cs  ·  只读预览"), "关闭", dialog.destroy)
    box = tk.Text(dialog, background="#102139", foreground="#e6f0ff", font=("Consolas", 11),
                  padx=15, pady=12, wrap="word", borderwidth=0)
    scroll = ttk.Scrollbar(dialog, command=box.yview)
    box.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    box.pack(fill="both", expand=True)
    box.insert("1.0", text)
    box.configure(state="disabled")
    dialog.bind("<Escape>", lambda _: dialog.destroy())
    _modal(dialog)


def _trial(win, design):
    require(design["rules"], "请先在「事件规则」中添加规则，再试用。")
    dialog = _window(win, "试用规则", 792, 570)
    top = _header(dialog, "试用规则")
    _action(top, "返回设计", dialog.destroy)
    ttk.Label(dialog, text="每次触发一次事件。开关状态在本窗口内保留，不运行 C#，不写入游戏或设计文件。",
              foreground="#48637d", wraplength=595).pack(fill="x", padx=18, pady=(0, 10))
    form = ttk.Frame(dialog, padding=(18, 8))
    form.pack(fill="both", expand=True)
    event_names = {"round": "回合开始", "turn": "行动者切换", "skill": "使用技能"}
    row = ttk.Frame(form)
    row.pack(fill="x")
    choice = ttk.Combobox(row, state="readonly", values=list(event_names.values()), width=10)
    choice.bind("<MouseWheel>", lambda _: "break")
    choice.pack(side="left")
    first = design["rules"][0]
    choice.set(event_names[first["event"]])
    hint = ttk.Label(row)
    hint.pack(side="left", padx=10)
    number = tk.StringVar(dialog, value=str(first["value"]))
    value = ttk.Entry(row, textvariable=number, width=10)
    # Match the compact action buttons on scaled displays. Keep enough room
    # for ten digits and the longest hint even at the minimum window width.
    if dialog.winfo_fpixels("1i") >= 156:
        for field in (choice, hint, value):
            field.configure(font=("Microsoft YaHei UI", -18))
    switches = {}
    settings = [c for c in design["controls"] if c["kind"] in ("quick", "toggle")]
    # Keep controls and results reachable even with 32 switches at high DPI.
    body = ttk.Frame(form)
    body.pack(fill="both", expand=True, pady=8)
    body.columnconfigure(0, weight=1)
    body.rowconfigure(0, weight=2 if settings else 0)
    body.rowconfigure(1, weight=3, minsize=94)
    if settings:
        area = ttk.Frame(body)
        area.grid(row=0, column=0, sticky="nsew", pady=(0, 6))
        opts, view, fit = _scroll(area)
        ttk.Style(opts).configure("Trial.TCheckbutton", font=("Microsoft YaHei UI", -15))
        buttons = []
        for control in settings:
            key = control["key"]
            var = switches[key] = tk.BooleanVar(dialog, value=control["default"])
            title = control["text"][:10] + " · " + key
            buttons.append(ttk.Checkbutton(opts, text=title, variable=var, style="Trial.TCheckbutton"))
        cell_width = max(b.winfo_reqwidth() for b in buttons) + 12

        def reflow(_=None):
            columns = 2 if view.winfo_width() >= 2 * cell_width else 1
            for i, btn in enumerate(buttons):
                btn.grid(row=i // columns, column=i % columns, padx=(0, 12), sticky="w")
            fit()

        reflow()
        view.bind("<Configure>", reflow, add="+")
    results = ttk.Frame(body)
    results.grid(row=1, column=0, sticky="nsew")
    output = tk.Text(results, background="#102139", foreground="#e6f0ff", font=("Microsoft YaHei UI", -15),
                     width=1, height=1, padx=14, pady=12, wrap="word", borderwidth=0, state="disabled")
    scroll = ttk.Scrollbar(results, command=output.yview)
    output.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    output.pack(fill="both", expand=True)

    def show(lines):
        output.configure(state="normal")
        output.delete("1.0", "end")
        output.insert("1.0", "\n".join(lines))
        output.yview_moveto(0)
        output.configure(state="disabled")

    def reset():
        for control in settings:
            switches[control["key"]].set(control["default"])
        show(["开关已恢复默认值，点击「触发一次」查看结果。"])

    def select(_=None):
        key = tuple(event_names)[choice.current()]
        hint.configure(text={"round": "轮次", "skill": "技能 ID", "turn": "无参数"}[key])
        value.configure(state="disabled" if key == "turn" else "normal")
        return key

    def trigger():
        event = select()
        try:
            n = 0 if event == "turn" else int(number.get())
            live, hits = projects.preview_step(design, event, n, {k: v.get() for k, v in switches.items()})
        except ValueError:
            show(["请输入 0 到 2147483647 的整数。"])
            return
        for key, enabled in live.items():
            switches[key].set(enabled)
        show([f"{choice.get()}  ·  命中 {len(hits)} 条规则", "", *hits] if hits else
             ["未命中规则。请核对事件、数值条件和前置开关。"])

    choice.bind("<<ComboboxSelected>>", select)
    _action(row, "触发一次", trigger, True)
    _action(row, "重置", reset)
    value.pack(side="left")
    select()
    reset()
    dialog.update_idletasks()
    if settings:
        fit()
    _modal(dialog)


def sample_scene(parent, game=None):
    """Keep the live example intact when the author cancels the optional wizard."""
    from .hud_preview import Preview
    from .visual_editor import designer_font

    win = _window(parent, "场景体验", 1110, 720)
    header = _header(win, "场景体验")
    result = None

    def create():
        nonlocal result
        result = wizard(win, game, from_sample=True)
        if result is not None:
            win.destroy()

    _action(header, "返回", win.destroy)
    _action(header, "用示例新建", create, True)
    ttk.Label(header, text="示例插件   ·   试用状态不保存", style="Bar.TLabel", foreground="#FFC83D",
              font=("Microsoft YaHei UI", -14)).pack(side="left", padx=14)
    panel, _, fit = _scroll(win, 850, 500)
    try:
        preview = Preview(panel, projects.starter(**_SCENE_FEATURES), designer_font(panel), game)
        win.update_idletasks()
        fit()
        preview.refresh()
        win.bind("<Escape>", lambda _: win.destroy())
        _modal(win)
        return result
    finally:
        if win.winfo_exists():
            win.destroy()


def design_project(parent, project, preview_game=None):
    document = projects.load(project)
    win = _window(parent, "可视化设计 · " + document.meta["name"], 1110, 725)
    header = _header(win, "可视化设计")
    status = tk.StringVar(win)
    footer = ttk.Frame(win, padding=(18, 10))
    footer.pack(fill="x", side="bottom")
    feedback = ttk.Frame(footer)
    feedback.pack(fill="x", pady=(0, 5))
    locate = ttk.Button(feedback, text="定位问题", style="Designer.TButton", width=0,
                        command=lambda: editor.issue(locate=True))
    note = ttk.Label(feedback, textvariable=status, width=1, wraplength=540, style="Designer.TLabel")
    feedback.columnconfigure(0, weight=1)
    note.grid(row=0, column=0, sticky="ew")
    locate.grid(row=0, column=1, padx=(10, 0))
    note.bind("<Configure>", lambda e: note.configure(wraplength=max(180, e.width - 4)))
    _action(footer, "保存并生成", lambda: perform(True), True)
    _action(footer, "预览源码", lambda: perform(False))
    _action(footer, "试用规则", lambda: perform(False, trial=True))
    _action(footer, "导出草稿", lambda: export())
    _action(header, "返回项目", lambda: close())
    style = ttk.Style(win)
    style.configure("History.TButton", font=("Microsoft YaHei UI", -14), padding=(10, 5),
                    background="#423A59", foreground="white", focuscolor="#FFC83D")
    style.map("History.TButton", background=[("disabled", "#362F49"), ("pressed", "#6246AE"),
                                              ("active", "#574B73")],
              foreground=[("disabled", "#BEB5D0"), ("active", "#FFE18C")])
    undo = ttk.Button(header, text="撤销", command=lambda: editor.history(), style="History.TButton", width=0)
    redo = ttk.Button(header, text="重做", command=lambda: editor.history(True), style="History.TButton", width=0)
    redo.pack(side="right", padx=(2, 8))
    undo.pack(side="right")
    ttk.Label(header, text=document.meta["name"], style="Bar.TLabel", foreground="#CBC5DB", width=1).pack(
        side="left", fill="x", expand=True, padx=12)
    panel, _, fit = _scroll(win, 850, 500)
    synced = document.current
    dirty = not synced
    saved = False

    def refresh():
        undo.state(["!disabled" if editor.past else "disabled"])
        redo.state(["!disabled" if editor.future else "disabled"])
        message, can_locate = editor.issue()
        if can_locate:
            locate.grid()
        else:
            locate.grid_remove()
        note.configure(foreground="#AD361F" if message else "#6246AE")
        if message:
            status.set(message)
            return
        controls = editor.design["controls"]
        refs = []
        if any(c["kind"] in ("label", "toggle", "slider", "button") for c in controls):
            refs.append("Unity UI")
        if any(c["kind"] == "hint" for c in controls):
            refs.append("游戏类型")
        if any(c["kind"] != "hint" and c.get("tone", "plain") != "plain" for c in controls):
            refs.append("Unity 颜色")
        state = "尚未保存" if dirty else "已同步"
        if document.original[2] is None:
            state = "缺少 Plugin.cs，核对无改名后可保存重建"
        elif not dirty and os.path.lexists(document.folder / projects.LOCK):
            state = "正在保存或上次写入中断，请先核对备份"
        status.set(state + ("  ·  发行时自动查找引用　" + "、".join(refs) if refs else "  ·  基础控件"))

    def change():
        nonlocal dirty
        dirty = not synced or editor.design != document.design
        refresh()

    def export():
        name = filedialog.asksaveasfilename(
            parent=win, title="将草稿导出到项目外的新文件", defaultextension=".json",
            initialdir=document.folder.parent, initialfile=document.meta["id"] + ".draft.json",
            filetypes=[("设计草稿", "*.json")])
        if not name:
            return
        try:
            path = Path(name)
            segment(path.name)
            require(path.suffix.lower() == ".json" and not path.resolve().is_relative_to(document.folder.resolve()),
                    "请在项目外选择新的 JSON 文件。")
            # Keep even partial numbers and empty fields so an unfinished edit is recoverable.
            raw = (json.dumps(editor.design, ensure_ascii=False, indent=2) + "\n").encode()
            with path.open("xb") as stream:
                stream.write(raw)
            status.set("草稿已导出，未修改项目。请与 design.json 对照合并。")
        except (ValueError, OSError, RuntimeError) as exc:
            messagebox.showwarning("未导出草稿", str(exc), parent=win)

    def perform(write, trial=False):
        nonlocal document, dirty, saved, synced
        editor.end_typing()
        try:
            design = editor.snapshot()
            if trial:
                _trial(win, design)
            elif write:
                # If a concurrent edit prevents the write, undoing to the previous
                # in-memory version cannot establish that the disk is up to date.
                synced = False
                document = document.save(design)
                dirty, saved, synced = False, True, True
                refresh()
            else:
                _preview(win, design)
            return True
        except (ValueError, OSError) as exc:
            if write:
                change()
            hint = "\n可以「导出草稿」保留当前内容，再重新打开项目。" if write else ""
            messagebox.showwarning("设计未完成", str(exc) + hint, parent=win)
            editor.issue(locate=True)
            return False

    def close():
        if dirty:
            answer = messagebox.askyesnocancel("返回项目", "保存设计并同步生成源码吗？", parent=win, default="cancel")
            if answer is None or (answer and not perform(True)):
                return
        win.destroy()

    try:
        editor = Editor(panel, document.design, change, preview_game)
        win.update_idletasks()
        feedback.rowconfigure(0, minsize=locate.winfo_reqheight())
        fit()
        refresh()
        win.protocol("WM_DELETE_WINDOW", close)
        win.bind("<Control-s>", lambda _: perform(True))
        win.bind("<Control-z>", lambda _: editor.history())
        win.bind("<Control-y>", lambda _: editor.history(True))
        win.bind("<Control-Shift-Z>", lambda _: editor.history(True))
        _modal(win)
    finally:
        if win.winfo_exists():
            win.destroy()
    if not saved or dirty:
        return False
    try:
        current = projects.load(project)
        return (current.original == document.original and current.current
                and not os.path.lexists(current.folder / projects.LOCK))
    except (OSError, ValueError):
        return False


def choose_editor(parent, project):
    choices = environment.editors()
    require(choices, "未检测到 VS Code、Visual Studio 或 Rider。请在「开发环境」检查本机编辑器。")
    win = _window(parent, "打开编辑器", 640, 480)
    _header(win, "选择本机编辑器")
    ttk.Label(win, text="仅打开可信项目，编辑器可能加载项目任务。更改 SDK、引用或清单后，请先重新运行 ide 生成工程。",
              wraplength=530).pack(anchor="w", padx=18, pady=(8, 10))
    location = ttk.Entry(win, state="readonly")
    path = tk.StringVar(win, value=str(project))
    location.configure(textvariable=path)
    location.pack(fill="x", padx=18, pady=(0, 10))

    def launch(name):
        try:
            environment.open_editor(project, name)
            win.destroy()
        except (ValueError, OSError) as exc:
            messagebox.showwarning("无法打开编辑器", str(exc), parent=win)

    for name in choices:
        ttk.Button(win, text=name, command=lambda n=name: launch(n)).pack(fill="x", padx=18, pady=5)
    _modal(win)
