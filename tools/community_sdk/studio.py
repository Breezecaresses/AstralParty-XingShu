"""Small, optional Tk front end to the same local CLI. No shell, server or persisted paths."""
from collections import deque
import os
from pathlib import Path
import queue
import subprocess
import sys
import threading

from .devtools import deployment_extras, describe_deployment, read_identity
from .project import require


def command(cli, action, *, project="", game="", recording="", first="", last="", expected="", platform="desktop"):
    """Build an argv vector, keeping even paths with spaces and shell characters literal."""
    args = [sys.executable, "-B", "-u", str(cli)]
    release = ("doctor", "verify", "pack", "ide")
    require(action in ("check", "compile", "review", "test", "inspect", "replay", *release), "未知操作")
    if action != "inspect":
        require(project.strip(), "请先选择包含 plugin.json 的项目目录")
        project = str(Path(project).absolute())
    if action in ("check", "review") or action in release:
        require(Path(project).is_dir() and (Path(project) / "plugin.json").is_file(),
                "请选择包含 plugin.json 的项目目录。若选中了清单文件，请改选它的上级目录。")
    if action in release:
        args += ["check" if action == "verify" else action, project]
        if action == "verify":
            args.append("--compile")
        if game.strip():
            args += ["--game", str(Path(game).absolute())]
        return args
    if action == "review":
        return args + ["preflight", project, "--review"]
    if action in ("check", "compile", "test"):
        return args + [action, project]
    require(recording.strip(), "请选择回放文件")
    args += ["replay", str(Path(recording).absolute()), "--events"]
    for flag, value in (("--from-round", first), ("--to-round", last)):
        if value.strip():
            require(value.strip().isascii() and value.strip().isdigit(), "轮次请填非负整数，留空表示不限")
            args += [flag, value.strip()]
    if action == "replay":
        args += ["--run", project, "--platform", platform]
        if expected:
            args.append("--expect-log=" + expected)
    return args


def _bounded_output(stream, limit=256 * 1024):
    """Keep the summary and final diagnostics without splitting a UTF-8 line."""
    header = bytearray()
    tail = deque()
    used = omitted = 0
    in_failure = False
    diagnostics = (b"[error] ", b"PASS ", b"[XingShu Engine] Event handler error (")
    while line := stream.readline(limit + 1):
        if len(line) > limit:
            while line and not line.endswith(b"\n"):
                line = stream.readline(limit + 1)
            omitted += 1
            continue
        if not tail and not omitted and len(header) + len(line) <= limit // 8:
            header.extend(line)
            continue
        tail.append(line)
        used += len(line)
        while used + len(header) > limit:
            dropped = tail.popleft()
            used -= len(dropped)
            # A verbose mobile run must not bury the preceding desktop failure.
            in_failure = dropped.startswith(b"FAIL ") or (in_failure and dropped.startswith(b" "))
            if ((in_failure or dropped.startswith(diagnostics))
                    and len(header) + len(dropped) <= limit // 4):
                header.extend(dropped)
            else:
                omitted += 1
    if omitted:
        header.extend(f"\n… 输出过长，已省略 {omitted} 行。可缩小轮次范围后重试。\n\n".encode())
    # Tk uses LF internally. Retaining CRLF would duplicate CR when copied on Windows.
    return (header + b"".join(tail)).decode("utf-8", errors="replace").replace("\r\n", "\n")


def run_command(argv):
    # Keep draining the output even after the visible tail fills. Never pipe this into a shell.
    options = {"creationflags": subprocess.CREATE_NO_WINDOW} if os.name == "nt" else {}
    with subprocess.Popen(argv, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                          env=dict(os.environ, PYTHONUTF8="1", PYTHONIOENCODING="utf-8"), **options) as proc:
        text = _bounded_output(proc.stdout)
        status = proc.wait()
    return status, text


def _deployment_outcome(plan, preview):
    if plan["blocked"]:
        return "已阻止写入"
    if plan["action"] == "unchanged":
        return "内容一致，未写入"
    if preview:
        return "已预览，未写入"
    return 0 if plan["applied"] else "已取消"


class _LogView:
    """One reader per watched project, path pair and severity. Called by one worker at a time."""
    def __init__(self):
        self.key = self.reader = None

    def snapshot(self, target, follow, options):
        from .console import ConsoleFollow, _plugin_id, console_snapshot
        if not follow:
            self.key = self.reader = None
            return console_snapshot(target, **options)
        key = (target, _plugin_id(target), options)
        if key != self.key:
            self.reader = ConsoleFollow(target, **options)
            self.key = key
        return self.reader.poll()


def style_studio(style, compact, short_screen):
    """Keep the editor, setup dialogs and preview in the same paper and ink palette."""
    if "clam" in style.theme_names():
        style.theme_use("clam")
    paper, ink, line, accent = "#F7F6FA", "#292339", "#DDD9E7", "#6246AE"
    style.configure(".", font=("Microsoft YaHei UI", -16 if short_screen else -17 if compact else -15),
                    background=paper, foreground=ink, bordercolor=line, lightcolor=paper,
                    darkcolor=paper, focuscolor=accent, selectbackground=accent, selectforeground="white")
    style.configure("TButton", width=0, padding=(10, 3 if compact else 6), borderwidth=0,
                    background="#E7E1F2", relief="flat")
    style.map("TButton", background=[("pressed", "#D1C4F1"), ("active", "#DCD3F2")],
              foreground=[("disabled", "#888198")])
    for primary in ("Action.TButton", "New.Tool.TButton"):
        style.configure(primary, background="#FFC83D", foreground="#211D30")
        style.map(primary, background=[("disabled", "#E6DFCE"), ("pressed", "#F8B221"), ("active", "#FFD664")])
    style.configure("TNotebook", background=paper, borderwidth=0, tabmargins=(0, 0, 0, 6))
    style.configure("TNotebook.Tab", padding=(18, 5 if compact else 8), font=("Microsoft YaHei UI", -15, "bold"),
                    background="#EDE9F5", foreground="#665D77", borderwidth=0)
    style.map("TNotebook.Tab", background=[("selected", "#332E46"), ("active", "#E3DAF5")],
              padding=[("selected", (18, 5 if compact else 8))],
              foreground=[("selected", "white")])
    for name in ("TEntry", "TCombobox"):
        style.configure(name, fieldbackground="white", padding=(6, 4), arrowsize=13)
        style.map(name, fieldbackground=[("disabled", "#ECE9F1"), ("readonly", "white")],
                  foreground=[("readonly", ink)], bordercolor=[("focus", accent)])
    for name in ("TCheckbutton", "TRadiobutton"):
        style.configure(name, padding=(2, 1), indicatormargin=(1, 1, 4, 1))
        style.map(name, indicatorbackground=[("selected", "#FFC83D"), ("!selected", "white")],
                  background=[("active", "#EDE9F5")])
    for direction in ("Horizontal", "Vertical"):
        style.configure(direction + ".TScrollbar", troughcolor=paper, background="#DAD3E7",
                        arrowsize=11, borderwidth=0, gripcount=0, arrowcolor="#665D77")
    style.configure("Bar.TFrame", background="#292339")
    style.configure("Bar.TLabel", foreground="white", background="#292339")


def title_mark(parent, text):
    from tkinter import Canvas, ttk
    c = Canvas(parent, width=28, height=28, background="#292339", highlightthickness=0)
    c.pack(side="left", padx=(0, 9))
    c.create_polygon(13, 1, 17, 10, 26, 14, 17, 18, 13, 27, 9, 18, 0, 14, 9, 10, fill="#FFC83D")
    c.create_polygon(23, 0, 25, 4, 28, 5, 25, 6, 23, 10, 22, 6, 18, 5, 22, 4, fill="white")
    ttk.Label(parent, text=text, style="Bar.TLabel", font=("Microsoft YaHei UI", -19, "bold")).pack(side="left")


def _welcome(area, start_preview):
    """Local illustration only. The game reader starts when the user requests a scene."""
    from tkinter import Canvas, ttk
    from .hud_preview import _pawn, _star
    canvas = Canvas(area, background="#282339", highlightthickness=0, width=1, height=1)
    button = ttk.Button(canvas, text="体验场景预览", command=start_preview, style="New.Tool.TButton")

    def paint(event):
        w, h = event.width, event.height
        canvas.delete("all")
        inset = 32 if h >= 200 else 20
        mid = h // 2
        face = "Microsoft YaHei UI"
        # A floating, three-quarter view board in the same palette as the preview.
        if w >= 650 and h >= 120:
            cx, cy = int(w * .77), mid + 10
            u = min(40, max(17, h // 6), w // 21)
            for dx, dy, size, tint in ((-3.5, -.8, 8, "#FFC83D"), (2.9, -1.5, 6, "white"),
                                        (3.3, 1.1, 10, "#FFC83D"), (-2.4, -1.8, 5, "#ACA3D3"),
                                        (-3.7, 1.3, 4, "#ACA3D3"), (3.9, -.6, 4, "#ACA3D3")):
                _star(canvas, cx + u*dx, cy + u*dy, size, tint)
            for i in range(3):
                for j in range(3):
                    x = cx + (i-j)*u
                    y = cy + (i+j-2)*u//2
                    for depth, tint in ((10, "#171427"), (7, "#615392"), (3, "#9587C6"),
                                        (0, ("#E7DFFF", "#B9A8EF", "#84E6CB", "#B9A8EF",
                                             "#FFC83D", "#E7DFFF", "#C6B3F9", "#E7DFFF", "#A38ADD")[3*i+j])):
                        b = y + depth
                        canvas.create_polygon(x, b-u//2+1, x+u-2, b, x, b+u//2-1, x-u+2, b, fill=tint)
            unit = max(2, u//7)
            _pawn(canvas, cx, cy-6*unit, unit, "#8961D8")
            _star(canvas, cx+6*unit, cy-12*unit, 7, "#FFC83D")
        if h >= 208:
            canvas.create_text(inset, mid-80, anchor="w", text="星枢  /  示例插件", fill="#FFC83D",
                               font=(face, -14, "bold"))
        if h >= 130:
            canvas.create_text(inset, mid-43, anchor="w", text="先在棋盘上试一试", fill="white",
                               font=(face, -25 if h >= 180 else -20, "bold"))
        if h >= 100:
            canvas.create_text(inset, mid-5 if h >= 130 else mid-24, anchor="w",
                               text="切换房间、选角与对局，试用横幅和名牌。", fill="#DBD5EE", font=(face, -15))
        line = mid + (50 if h >= 180 else 33 if h >= 130 else 18 if h >= 100 else 0)
        canvas.create_window(inset, line, anchor="w", window=button)
        if w >= 500:
            canvas.create_text(inset+button.winfo_reqwidth()+14, line,
                               text="无需创建项目或启动游戏", anchor="w", fill="#BCB4D3", font=(face, -13))

    canvas.bind("<Configure>", paint)
    return canvas, button


def open_studio(cli, project, game, prepare_deployment):
    try:
        import tkinter as tk
        from tkinter import filedialog, messagebox, ttk
    except ImportError as exc:
        raise ValueError("此 Python 缺少 Tk。可用命令行 deploy、console、replay，或安装 Python 的 Tcl/Tk 组件。") from exc
    from . import component_terms, console
    from .release import VERSION
    from .visual_code import INK
    try:
        window = tk.Tk()
    except tk.TclError as exc:
        raise ValueError("无法初始化图形窗口。请在桌面会话中启动，或使用命令行工具。") from exc
    window.title("星枢 · 社区插件开发")
    dpi, screen = window.winfo_fpixels("1i"), window.winfo_screenheight()
    compact = dpi >= 156
    # Reserve room for the title bar and taskbar on short, highly scaled screens.
    short_screen = screen < 800 and dpi > 198
    window.geometry(f"950x{min(705, screen - 90)}")
    window.minsize(790, 560)
    window.configure(background="#F7F6FA")
    style = ttk.Style(window)
    style_studio(style, compact, short_screen)
    show_window = window.state() != "withdrawn"
    window.withdraw()
    try:
        terms = component_terms.ensure(Path(cli).resolve().parents[1], parent=window)
    except component_terms.TermsError as exc:
        if exc.code not in ("component_terms_declined", "component_terms_cancelled"):
            messagebox.showerror("星枢 · 组件许可", exc.hint, parent=window)
        window.destroy()
        raise
    top = ttk.Frame(window, style="Bar.TFrame", padding=(22, 8 if compact else 12))
    top.pack(fill="x")
    title_mark(top, "星枢开发者工具")
    ttk.Label(top, text="SDK " + VERSION, style="Bar.TLabel", foreground="#FFC83D",
              font=("Microsoft YaHei UI", -13, "bold")).pack(side="left", padx=12)
    controls = []
    project_actions = {}
    if terms:
        style.configure("License.TButton", font=("Microsoft YaHei UI", -15),
                        background="#49415E", foreground="#F5F1FF")
        style.map("License.TButton", background=[("active", "#5C5076")])
        license_view = ttk.Button(top, text="组件许可", style="License.TButton",
                                  command=lambda: component_terms.dialog(window, terms, review=True))
        license_view.pack(side="right", padx=(7, 0))
        controls.append(license_view)
    body = ttk.Frame(window, padding=(22, 8 if compact else 16))
    body.pack(fill="both", expand=True)
    state = tk.StringVar(value="就绪")
    style.configure("Tool.TButton", font=("Microsoft YaHei UI", -15))

    def picker(parent, label, initial="", types=None, hint=""):
        row = ttk.Frame(parent)
        row.pack(fill="x", pady=3)
        ttk.Label(row, text=label, width=9).pack(side="left")
        value = tk.StringVar(value=str(initial or ""))
        entry = ttk.Entry(row, textvariable=value, font=("Microsoft YaHei UI", -15))
        entry.pack(side="left", fill="x", expand=True, padx=(0, 8))
        if hint:
            placeholder = tk.Label(entry, text=hint, font=("Microsoft YaHei UI", -14),
                                   foreground="#7A718E", background="white", bd=0, cursor="xterm")

            def update_hint(*_):
                if value.get() or entry.focus_get() == entry:
                    placeholder.place_forget()
                else:
                    placeholder.place(x=7, rely=.5, anchor="w")

            value.trace_add("write", update_hint)
            entry.bind("<FocusIn>", lambda _: placeholder.place_forget())
            entry.bind("<FocusOut>", update_hint)
            placeholder.bind("<Button-1>", lambda _: entry.focus_set())
            update_hint()

        def choose():
            path = (filedialog.askopenfilename(parent=window, filetypes=types) if types else
                    filedialog.askdirectory(parent=window, mustexist=True))
            if path:
                value.set(path)

        pick = ttk.Button(row, text="选择", command=choose)
        pick.pack(side="right")
        controls.extend([entry, pick])
        return value

    source = picker(body, "项目目录", project, hint="选择包含 plugin.json 的文件夹，或点击上方「新建项目」")
    root = picker(body, "游戏目录", game, hint="留空自动查找，部署时请指定游戏 EXE 所在的文件夹")
    tabs = ttk.Notebook(body)
    tabs.pack(fill="x", pady=(5, 5) if compact else (12, 8))

    def tab(title, hint):
        page = ttk.Frame(tabs, padding=10)
        tabs.add(page, text=title)
        ttk.Label(page, text=hint, wraplength=705, foreground="#48637d").pack(anchor="w", pady=(0, 7))
        return page

    deploy = tab("部署与调试", "离线编译只检查代码，离线试跑会执行插件。预览变更会临时试装，部署前请退出游戏。")
    logs = tab("开发者控制台", "留空时自动查找日志，手选时仅读取所选文件。分享前请检查隐私信息。")
    replay = tab("回放模拟器", "预览只读。运行时填写预期日志可验证插件响应，留空只检查事件派发。")
    release = tab("发行打包", "游戏目录可留空。验证时只做临时试装，生成的 ZIP 保存到项目 dist 目录。不会部署或上传。")
    lifecycle = picker(logs, "生命周期", types=[("生命周期日志", "*.log"), ("全部", "*")])
    log = picker(logs, "Unity 日志", types=[("Unity 日志", "*.log"), ("全部", "*")])
    recording = picker(replay, "回放文件", types=[("对局回放", "*.rep *.json"), ("全部", "*")])
    settings = ttk.Frame(replay)
    settings.pack(fill="x", pady=4)

    def option(parent, label, width, choices=(), expand=False):
        ttk.Label(parent, text=label).pack(side="left", padx=(0, 4))
        value = tk.StringVar(value=choices[0] if choices else "")
        widget = (ttk.Combobox(parent, values=choices, textvariable=value, width=width, state="readonly")
                  if choices else ttk.Entry(parent, textvariable=value, width=width))
        widget.pack(side="left", padx=(0, 0 if expand else 12), expand=expand, fill="x" if expand else "none")
        controls.append(widget)
        return value

    first = option(settings, "起始轮", 4)
    last = option(settings, "结束轮", 4)
    platform = option(settings, "平台", 8, ("desktop", "mobile", "both"))
    expected = option(settings, "预期日志", 8, expand=True)
    watch = tk.BooleanVar(value=False)
    footer = ttk.Frame(body)
    footer.pack(fill="x", side="bottom", pady=(8, 0))
    area = ttk.Frame(body)
    area.pack(fill="both", expand=True)
    output = tk.Text(area, background="#211D30", foreground="#F2EFFA", font=("Microsoft YaHei UI", -16 if compact else -15),
                     relief="flat", wrap="word", padx=18, pady=14, spacing3=4, state="disabled", selectbackground="#6246AE")
    scroll = ttk.Scrollbar(area, command=output.yview)
    output.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    output.pack(fill="both", expand=True)
    welcome, sample_button = _welcome(area, lambda: project_tool("sample"))
    controls.append(sample_button)

    output.tag_configure("review", foreground="white", spacing3=9, font=("Microsoft YaHei UI", -18, "bold"))
    output.tag_configure("totals", foreground="#D9D3EB", spacing3=12)
    output.tag_configure("scope", foreground="#C2BCD5", spacing1=12)
    for level, colour in (("需修复", "#FF9FA9"), ("请核对", INK["gold"]), ("提示", INK["mint"])):
        output.tag_configure(level, foreground=colour, font=("Microsoft YaHei UI", -15, "bold"))

    def show(message, *, follow=False, summary=False, review=False):
        welcome.place_forget()
        if follow and output.get("1.0", "end-1c") == message:
            return
        pinned = not follow or output.yview()[1] >= 0.999
        if not pinned:
            top_index = output.index("@0,0")
            anchor = output.get(top_index + " linestart", top_index + " lineend")
        output.configure(state="normal")
        output.delete("1.0", "end")
        output.insert("1.0", message)
        if review and message.startswith("发布前检查  "):
            output.tag_add("review", "1.0", "1.end")
            output.tag_add("totals", "2.0", "2.end")
            for line, text in enumerate(message.splitlines()[2:], 3):
                label = text.partition("  ")[0]
                if label in ("需修复", "请核对", "提示"):
                    output.tag_add(label, f"{line}.0", f"{line}.{len(label)}")
                elif text.startswith("仅做静态检查"):
                    output.tag_add("scope", f"{line}.0", f"{line}.end")
        output.configure(state="disabled")
        if summary:
            output.yview_moveto(0)
        elif pinned:
            output.see("end")
        else:
            match = output.search(anchor, "1.0", stopindex="end", exact=True) if anchor else ""
            output.yview(match or top_index)

    def clear_output():
        show("")
        if not source.get().strip():
            welcome.place(x=0, y=0, relwidth=1, relheight=1)

    if source.get().strip():
        show("当前项目  " + source.get() + "\n\n可在「可视化设计」里预览场景，或点击「发布前检查」静态核对项目。", summary=True)
    else:
        clear_output()
    ttk.Button(footer, text="清空显示", command=clear_output).pack(side="right")
    ttk.Label(footer, textvariable=state, foreground="#165fbd", wraplength=255).pack(side="left")
    ttk.Label(footer, text="无沙箱保护，仅运行可信项目。", font=("Microsoft YaHei UI", -14),
              foreground="#52677a").pack(side="right", padx=12)
    results = queue.SimpleQueue()
    busy = False
    view = _LogView()
    following = False
    log_visible = False

    def project_tool(action):
        nonlocal busy, log_visible
        if busy:
            return
        from . import designer, environment
        busy = True
        watch.set(False)
        log_visible = False
        state.set("就绪")
        try:
            path = Path(source.get()).absolute() if source.get().strip() else None
            preview_game = Path(root.get()).absolute() if root.get().strip() else None
            if action == "environment":
                if environment.open_environment(window, path, preview_game):
                    reset_context()
                    state.set("开发环境已更新 · 请重新检查")
                return
            if action in ("create", "sample"):
                dialog = designer.wizard if action == "create" else designer.sample_scene
                path = dialog(window, preview_game)
                if path is None:
                    return
                source.set(str(path))
                tabs.select(deploy)
                state.set("项目已创建")
            require(path and path.is_dir(), "请先新建项目或选择包含 plugin.json 的项目目录")
            if action == "editor":
                designer.choose_editor(window, path)
            else:
                # Never leave the previous session's confirmation visible after a conflict.
                show("项目  " + str(path) + "\n返回项目后，可用「检查源码」核对磁盘上的设计与生成文件。")
                if designer.design_project(window, path, preview_game):
                    state.set("设计已保存")
                    show(f"项目  {path}\n已同步 design.json 和 Plugin.cs。自定义代码请写入 src/Extensions.cs。\n"
                         "可以检查源码，或在「回放模拟器」中选取样例验证事件。")
        except (ValueError, OSError, tk.TclError) as exc:
            messagebox.showwarning("星枢开发者工具", str(exc), parent=window)
        finally:
            busy = False
            update_actions()

    actions = ttk.Frame(top, style="Bar.TFrame")
    actions.pack(side="right")
    for label, action in (("新建项目", "create"), ("可视化设计", "design"), ("打开编辑器", "editor"),
                          ("开发环境", "environment")):
        button = ttk.Button(actions, text=label, command=lambda key=action: project_tool(key),
                            style="New.Tool.TButton" if action == "create" else "Tool.TButton")
        button.pack(side="left", padx=(7, 0))
        controls.append(button)
        if action in ("design", "editor"):
            project_actions[action] = button

    def start(action):
        nonlocal busy, following, log_visible
        if busy:
            return
        if action != "logs":
            watch.set(False)
            log_visible = False
        try:
            if action in ("preview", "deploy", "undo"):
                require(source.get().strip() and root.get().strip(), "请先选择项目目录和游戏 EXE 所在目录")
                project_path = Path(source.get()).absolute()
                game_path = Path(root.get()).absolute()
                def confirm(plan):
                    # The worker keeps the already verified temporary package alive.
                    # Tk itself and the confirmation dialog run only on the main thread.
                    answer = queue.Queue(maxsize=1)
                    results.put(("confirm", answer, (game_path, project_path, plan)))
                    return answer.get()

                def job():
                    result = prepare_deployment(project_path, game_path, restore=action == "undo",
                                                apply=action != "preview", quiet=True, confirm=confirm)
                    return _deployment_outcome(result, action == "preview"), describe_deployment(result, studio=True)
            elif action == "logs":
                require(source.get().strip(), "请选择项目目录")
                require(root.get().strip() or log.get().strip() or lifecycle.get().strip(), "请选择游戏目录或日志文件")
                target = Path(source.get()).absolute()
                options = dict(game=Path(root.get()).absolute() if root.get() else None,
                               log=Path(lifecycle.get()).absolute() if lifecycle.get() else None,
                               player_log=Path(log.get()).absolute() if log.get() else None, level=level.get(), tail=100)
                following = watch.get()
                session = view
                def job():
                    return 0, console.format_snapshot(session.snapshot(target, following, options))
            else:
                argv = command(cli, action, project=source.get(), game=root.get(), recording=recording.get(),
                               first=first.get(), last=last.get(), expected=expected.get(), platform=platform.get())
                if action in ("replay", "test"):
                    info = read_identity(Path(source.get()).absolute())
                    prompt = f"{info['name']}  ·  {info['id']}  ·  {info['version']}\n{Path(source.get()).absolute()}\n\n"
                    prompt += "将以当前用户权限运行插件源码。只继续运行自己信任的项目。"
                    if not messagebox.askokcancel("确认操作", prompt, parent=window, default="cancel"):
                        return
                def job():
                    return run_command(argv)
        except (ValueError, OSError) as exc:
            watch.set(False)
            show(str(exc))
            state.set("请核对输入")
            return

        def worker():
            try:
                code, text = job()
            except Exception as exc:
                code, text = 1, str(exc)
            results.put((action, code, text))

        busy = True
        for widget in controls:
            widget.state(["disabled"])
        if action != "logs" or not following or not log_visible:
            state.set("正在读取日志" if action == "logs" else "执行中…")
        threading.Thread(target=worker, daemon=True).start()
        window.after(100, finish)

    def finish():
        nonlocal busy, view, log_visible
        try:
            action, code, text = results.get_nowait()
        except queue.Empty:
            window.after(100, finish)
            return
        if action == "confirm":
            game_path, project_path, plan = text
            summary = describe_deployment(plan, studio=True)
            show(summary, summary=True)
            prompt = (f"项目  {project_path}\n游戏  {game_path}\n\n"
                      + "\n".join(summary.splitlines()[:2]) + "\n"
                      + "    ".join(f"{label} {len(plan['changes'][field])}" for field, label in
                                    (("added", "新增"), ("modified", "替换"), ("removed", "移出")))
                      + ("\n" + extras if (extras := deployment_extras(plan)) else "")
                      + ("\n备份位置  " + str(game_path / plan["backup"]) if plan.get("backup") else "")
                      + "\n\n请确认你信任该插件，且游戏已退出。")
            answer = code
            approved = False
            try:
                approved = messagebox.askokcancel("确认游戏目录变更", prompt, parent=window, default="cancel")
            finally:
                answer.put(approved)
                window.after(100, finish)
            return
        busy = False
        for widget in controls:
            widget.state(["!disabled"])
        update_actions()
        if action == "logs" and (tabs.select() != str(logs) or (following and not watch.get())):
            state.set("已暂停")
            return
        if code:
            watch.set(False)
        if action == "logs" and not code and watch.get():
            state.set("跟随日志 · 每 3 秒刷新")
        elif action == "pack" and not code:
            state.set("发行包已保存到 dist")
        elif action == "verify" and not code:
            state.set("发行编译通过 · 未写入正式包")
        else:
            state.set(code if isinstance(code, str) else ("操作未完成" if code else "已完成"))
        show(text, follow=action == "logs" and following and log_visible and not code,
             summary=action in ("inspect", "review"), review=action == "review")
        log_visible = action == "logs" and not code
        if not code and action in ("deploy", "undo"):
            view = _LogView()
        if not code and action == "deploy":
            lifecycle.set("")
            log.set("")
            level.set("info")
            tabs.select(logs)
            show(text + "\n请用原启动器启动游戏。控制台将自动刷新最近日志。")
            watch.set(True)

    def fit_tab():
        if tabs.select():
            height = tabs.nametowidget(tabs.select()).winfo_reqheight()
            if height > 1 and int(tabs.cget("height")) != height:
                tabs.configure(height=height)

    def buttons(page, items):
        row = ttk.Frame(page)
        row.pack(fill="x", pady=(6, 0))
        for name, action, accent in items:
            button = ttk.Button(row, text=name, command=lambda a=action: start(a),
                                style="Action.TButton" if accent else "TButton")
            if page not in (deploy, release):
                button.pack(side="left", padx=(0, 7))
            controls.append(button)
            project_actions[action] = button
        if page in (deploy, release):
            # Size from the actual Tk theme, font and DPI. Keep tab traversal in creation order.
            previous = 0

            def reflow(event):
                nonlocal previous
                widgets = row.winfo_children()
                widths = [b.winfo_reqwidth() + 7 for b in widgets]
                # Grid shares each column's largest request across all rows. Keep
                # checks and deployment on separate lines when the single row wraps.
                columns = len(widgets)
                if sum(widths) > event.width:
                    columns = 4
                    while columns > 1 and sum(max(widths[j::columns]) for j in range(columns)) > event.width:
                        columns -= 1
                if columns == previous:
                    return
                previous = columns
                for index, button in enumerate(widgets):
                    line, column = divmod(index, columns)
                    button.grid(row=line, column=column, padx=(0, 7), pady=2, sticky="ew")
                # Grid computes the row request, then the page's packer propagates it.
                row.after_idle(lambda: row.after_idle(fit_tab))
            row.bind("<Configure>", reflow)
        return row

    buttons(deploy, [("检查源码", "check", False), ("离线编译", "compile", False), ("离线试跑", "test", False),
                     ("发布前检查", "review", False),
                     ("预览变更", "preview", False), ("部署并查看日志", "deploy", True), ("恢复上版", "undo", False)])
    buttons(release, [("验证引用", "doctor", False), ("生成编辑器工程", "ide", False),
                      ("验证发行编译", "verify", False), ("生成发行 ZIP", "pack", True)])
    log_buttons = buttons(logs, [("刷新日志", "logs", True)])
    level = option(log_buttons, "最低等级", 7, ("info", "warn", "error"))
    follow = ttk.Checkbutton(log_buttons, text="跟随最新日志", variable=watch,
                             command=lambda: start("logs") if watch.get() else state.set("已暂停"))
    follow.pack(side="left")
    row = buttons(replay, [("预览事件", "inspect", False), ("用回放运行插件", "replay", True)])
    sample = ttk.Button(row, text="选择示例", command=lambda: recording.set(
        str(Path(__file__).parent / "examples/replay.json")))
    sample.pack(side="left")
    controls.append(sample)

    def update_actions(*_):
        project_present = bool(source.get().strip())
        has_game = bool(root.get().strip())
        has_logs = has_game or bool(lifecycle.get().strip() or log.get().strip())
        for action, button in project_actions.items():
            available = project_present or action == "inspect"
            if action in ("deploy", "undo", "preview"):
                available &= has_game
            elif action == "logs":
                available &= has_logs
            elif action in ("inspect", "replay"):
                available &= bool(recording.get().strip())
            button.state(["!disabled" if available and not busy else "disabled"])
        if not (project_present and has_logs):
            watch.set(False)
        follow.state(["!disabled" if project_present and has_logs else "disabled"])

    for field in (source, root, lifecycle, log, recording):
        field.trace_add("write", update_actions)
    update_actions()

    def reset_logs(*_):
        nonlocal view, log_visible
        view = _LogView()
        if log_visible:
            show("")
            state.set("等待刷新" if watch.get() else "就绪")
            log_visible = False

    def reset_context(*_):
        watch.set(False)
        reset_logs()
        clear_output()
        if source.get().strip():
            state.set("目录已更改 · 请重新检查")
            show("当前项目  " + source.get() + "\n\n可用「发布前检查」核对源码和设计，或在「开发环境」检查本机引用。", summary=True)
        else:
            state.set("就绪")

    for field in (source, root):
        field.trace_add("write", reset_context)
    for field in (lifecycle, log, level):
        field.trace_add("write", reset_logs)

    def tab_changed(_):
        fit_tab()
        if tabs.select() != str(logs) and watch.get():
            watch.set(False)
            state.set("已暂停")

    tabs.bind("<<NotebookTabChanged>>", tab_changed)

    def poll():
        if not busy and watch.get() and tabs.select() == str(logs):
            start("logs")
        window.after(3000, poll)

    def close():
        if busy:
            state.set("操作进行中，请等待结束后关闭")
        else:
            window.destroy()

    window.protocol("WM_DELETE_WINDOW", close)
    # Reserve log space even when scaled fonts require multiple rows of controls.
    output.configure(height=2 if compact and screen < 768 else 3)
    window.update_idletasks()
    window.minsize(790, max(560, top.winfo_reqheight() + body.winfo_reqheight()))
    window.after(3000, poll)
    if show_window:
        window.deiconify()
    window.mainloop()
