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
    require(action in ("check", "test", "inspect", "replay"), "未知操作")
    if action != "inspect":
        require(project.strip(), "请先选择包含 plugin.json 的项目目录")
        project = str(Path(project).absolute())
    if action == "check":
        require(Path(project).is_dir() and (Path(project) / "plugin.json").is_file(),
                "请选择包含 plugin.json 的项目目录。若选中了清单文件，请改选它的上级目录。")
    if action in ("check", "test"):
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


def open_studio(cli, project, game, prepare_deployment):
    try:
        import tkinter as tk
        from tkinter import filedialog, messagebox, ttk
    except ImportError as exc:
        raise ValueError("此 Python 缺少 Tk。可用命令行 deploy、console、replay，或安装 Python 的 Tcl/Tk 组件。") from exc
    from . import console
    try:
        window = tk.Tk()
    except tk.TclError as exc:
        raise ValueError("无法初始化图形窗口。请在桌面会话中启动，或使用命令行工具。") from exc
    window.title("星枢 · 社区插件开发")
    dpi, screen = window.winfo_fpixels("1i"), window.winfo_screenheight()
    compact = dpi >= 156
    # Reserve room for the title bar and taskbar on short, highly scaled screens.
    # Bound fonts in pixels only when the normal point sizes would overflow.
    short_screen = screen < 800 and dpi > 198
    window.geometry(f"950x{min(705, screen - 90)}")
    window.minsize(790, 560)
    window.configure(background="#f1f5fa")
    style = ttk.Style(window)
    if "clam" in style.theme_names():
        style.theme_use("clam")
    style.configure(".", font=("Microsoft YaHei UI", -27 if short_screen else 10),
                    background="#f1f5fa", foreground="#172d47")
    style.configure("TButton", width=0, padding=(10, 3 if compact else 5), background="#e1ebf6", borderwidth=0)
    style.map("TButton", background=[("focus", "#cddff4"), ("active", "#cddff4")])
    style.configure("Action.TButton", background="#165fbd", foreground="white")
    style.map("Action.TButton", background=[("focus", "#154d9e"), ("active", "#154d9e")])
    style.configure("TNotebook.Tab", padding=(16, 5 if compact else 7))
    style.map("TNotebook.Tab", background=[("selected", "white")], foreground=[("selected", "#1253a3")])
    body = ttk.Frame(window, padding=(22, 8 if compact else 16))
    body.pack(fill="both", expand=True)
    state = tk.StringVar(value="就绪")
    top = ttk.Frame(body)
    top.pack(fill="x", pady=(0, 6))
    ttk.Label(top, text="星枢开发者工具", font=("Microsoft YaHei UI", -21, "bold")).pack(side="left")
    style.configure("Tool.TButton", font=("Microsoft YaHei UI", -15))
    style.configure("New.Tool.TButton", background="#165fbd", foreground="white")
    style.map("New.Tool.TButton", background=[("disabled", "#94a9c1"), ("active", "#154d9e")])
    controls = []

    def picker(parent, label, initial="", types=None):
        row = ttk.Frame(parent)
        row.pack(fill="x", pady=3)
        ttk.Label(row, text=label, width=9).pack(side="left")
        value = tk.StringVar(value=str(initial or ""))
        entry = ttk.Entry(row, textvariable=value)
        entry.pack(side="left", fill="x", expand=True, padx=(0, 8))

        def choose():
            path = (filedialog.askopenfilename(parent=window, filetypes=types) if types else
                    filedialog.askdirectory(parent=window, mustexist=True))
            if path:
                value.set(path)

        pick = ttk.Button(row, text="选择", command=choose)
        pick.pack(side="right")
        controls.extend([entry, pick])
        return value

    source = picker(body, "项目目录", project)
    root = picker(body, "游戏目录", game)
    tabs = ttk.Notebook(body)
    tabs.pack(fill="x", pady=(5, 5) if compact else (12, 8))

    def tab(title, hint):
        page = ttk.Frame(tabs, padding=10)
        tabs.add(page, text=title)
        ttk.Label(page, text=hint, wraplength=705, foreground="#48637d").pack(anchor="w", pady=(0, 7))
        return page

    deploy = tab("部署与调试", "选择游戏程序所在目录。预览会编译并临时试装，部署前请退出游戏。")
    logs = tab("开发者控制台", "留空时自动查找日志，手选时仅读取所选文件。分享前请检查隐私信息。")
    replay = tab("回放模拟器", "预览只读。运行时填写预期日志可验证插件响应，留空只检查事件派发。")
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
    output = tk.Text(area, background="#102139", foreground="#dcecff", font=("Consolas", -29 if short_screen else 11),
                     relief="flat", wrap="word", padx=13, pady=10, state="disabled", selectbackground="#26588d")
    scroll = ttk.Scrollbar(area, command=output.yview)
    output.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    output.pack(fill="both", expand=True)

    def show(message, *, follow=False, summary=False):
        if follow and output.get("1.0", "end-1c") == message:
            return
        pinned = not follow or output.yview()[1] >= 0.999
        if not pinned:
            top_index = output.index("@0,0")
            anchor = output.get(top_index + " linestart", top_index + " lineend")
        output.configure(state="normal")
        output.delete("1.0", "end")
        output.insert("1.0", message)
        output.configure(state="disabled")
        if summary:
            output.yview_moveto(0)
        elif pinned:
            output.see("end")
        else:
            match = output.search(anchor, "1.0", stopindex="end", exact=True) if anchor else ""
            output.yview(match or top_index)

    show("第一次制作插件？点击「新建项目」选择功能，在「可视化设计」中调整界面和规则。\n"
         "已有项目请选择包含 plugin.json 的目录。「开发环境」可检查本机依赖，不会编译项目。\n\n"
         "设计和查看回放无需游戏目录。部署只管理本项目安装的开发版，保留其他插件。")
    ttk.Button(footer, text="清空显示", command=lambda: show("")).pack(side="right")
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
            if action == "environment":
                environment.open_environment(window, path)
                return
            if action == "create":
                path = designer.wizard(window, Path(root.get()) if root.get().strip() else None)
                if path is None:
                    return
                source.set(str(path))
                tabs.select(deploy)
                show("已创建项目  " + str(path) + "\n设计和源代码已保存。可在「开发环境」检查本机依赖。")
            require(path and path.is_dir(), "请先新建项目或选择包含 plugin.json 的项目目录")
            if action == "editor":
                designer.choose_editor(window, path)
            else:
                # Never leave the previous session's confirmation visible after a conflict.
                show("项目  " + str(path) + "\n返回项目后，可用「检查源码」核对磁盘上的设计与生成文件。")
                if designer.design_project(window, path):
                    state.set("设计已保存")
                    show("已同步 design.json 和 Plugin.cs。自定义代码请写入 src/Extensions.cs。\n"
                         "可以检查源码，或在「回放模拟器」中选取样例验证事件。")
        except (ValueError, OSError, tk.TclError) as exc:
            messagebox.showwarning("星枢开发者工具", str(exc), parent=window)
        finally:
            busy = False

    actions = ttk.Frame(top)
    actions.pack(side="right")
    for label, action in (("新建项目", "create"), ("可视化设计", "design"), ("打开编辑器", "editor"),
                          ("开发环境", "environment")):
        button = ttk.Button(actions, text=label, command=lambda key=action: project_tool(key),
                            style="New.Tool.TButton" if action == "create" else "Tool.TButton")
        button.pack(side="left", padx=(7, 0))
        controls.append(button)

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
        if action == "logs" and (tabs.select() != str(logs) or (following and not watch.get())):
            state.set("已暂停")
            return
        if code:
            watch.set(False)
        if action == "logs" and not code and watch.get():
            state.set("跟随日志 · 每 3 秒刷新")
        else:
            state.set(code if isinstance(code, str) else ("操作未完成" if code else "已完成"))
        show(text, follow=action == "logs" and following and log_visible and not code, summary=action == "inspect")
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

    def buttons(page, items):
        row = ttk.Frame(page)
        row.pack(fill="x", pady=(6, 0))
        for name, action, accent in items:
            button = ttk.Button(row, text=name, command=lambda a=action: start(a),
                                style="Action.TButton" if accent else "TButton")
            if page != deploy:
                button.pack(side="left", padx=(0, 7))
            controls.append(button)
        if page == deploy:
            # Size from the actual Tk theme, font and DPI. Keep tab traversal in creation order.
            def reflow(event):
                column = line = used = 0
                for button in row.winfo_children():
                    width = button.winfo_reqwidth() + 7
                    if used and used + width > event.width:
                        line += 1
                        column = used = 0
                    button.grid(row=line, column=column, padx=(0, 7), pady=2, sticky="w")
                    used += width
                    column += 1
            row.bind("<Configure>", reflow)
        return row

    buttons(deploy, [("检查源码", "check", False), ("离线试跑", "test", False),
                     ("预览变更", "preview", False), ("部署并查看日志", "deploy", True), ("恢复上版", "undo", False)])
    log_buttons = buttons(logs, [("刷新日志", "logs", True)])
    level = option(log_buttons, "最低等级", 7, ("info", "warn", "error"))
    ttk.Checkbutton(log_buttons, text="跟随最新日志", variable=watch,
                    command=lambda: start("logs") if watch.get() else state.set("已暂停")).pack(side="left")
    row = buttons(replay, [("预览事件", "inspect", False), ("用回放运行插件", "replay", True)])
    sample = ttk.Button(row, text="选择示例", command=lambda: recording.set(
        str(Path(__file__).parent / "examples/replay.json")))
    sample.pack(side="left")
    controls.append(sample)

    def reset_logs(*_):
        nonlocal view, log_visible
        view = _LogView()
        if log_visible:
            show("")
            state.set("等待刷新" if watch.get() else "就绪")
            log_visible = False

    for field in (source, root, lifecycle, log, level):
        field.trace_add("write", reset_logs)

    def tab_changed(_):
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
    window.minsize(790, max(560, body.winfo_reqheight()))
    window.after(3000, poll)
    window.mainloop()
