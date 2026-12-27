"""Offline consent for the Microsoft components of the two Windows kits."""
from dataclasses import dataclass
from pathlib import Path
import stat
import sys
import tempfile

from . import dotnet_runtime, environment
from .portable_lock import INPUTS
from .project import plain, require, sha
from .visual_store import read


NOTICE = "COMPONENT-TERMS.txt"
PYTHON_NOTICES = "tools/community_sdk/PYTHON_NOTICES.txt"
_PYTHON = next(item.version for item in INPUTS if item.name == "CPython")
# Archive originals plus the reviewed plain-text notices from this checkout.
# Review these together with the corresponding runtime versions.
_FILES = (
    ("Python 许可", "runtime/LICENSE.txt", "935cf13e19f8c31b497d20b05d73623431a226b230c3599bc30fa3348979bc68"),
    ("Python 声明", PYTHON_NOTICES, "3664bdcc4484d191fae149fec5d398258a19133f5d120476afd834033eaee3c1"),
    (".NET 许可", "dotnet/LICENSE.txt", "7f6839a61ce892b79c6549e2dc5a81fdbd240a0b260f8881216b45b7fda8b45d"),
    (".NET 声明", "dotnet/ThirdPartyNotices.txt", "387f2a4d457d0885d65589c117dab1bb9f36f2b8e0dfdcf807855078b05f5450"),
)
_AGREEMENT = "我已阅读并同意本包的微软组件使用条款及随附的适用许可。"
_REQUIRED = "请先双击「启动星枢 SDK.cmd」，或在交互终端运行不带 --json 的 SDK 命令，阅读并确认组件许可。"


def edition(full):
    return "Windows x64 离线开发包" if full else "Windows x64 便携版"


def notice(full):
    """The same text is readable before launch, in the dialog and in the terminal."""
    text = f"""星枢社区 SDK  ·  {edition(full)}  ·  微软组件使用条款

适用范围
请按适用许可使用随包的微软组件，在 Windows 上开发和测试插件。
本约定只适用于这些组件。你的插件代码、Python 本身及其他独立许可的软件各自遵循其许可。法律强制保障的权利及单独许可明确授予的权利予以保留。

Python {_PYTHON} 运行环境
本包包含微软运行库及 Python 二进制文件中链接的微软代码。请阅读「Python 许可」页中的 Windows 附加条件，原文位于 runtime/LICENSE.txt。
Python 所含第三方组件另见「Python 声明」页，离线原文位于 {PYTHON_NOTICES}。各组件按各自的许可使用。
请保留版权、专利和商标声明。不得借用微软商标为产品命名或暗示微软背书，不得用于恶意、欺骗或违法程序。仅在获准的微软平台范围内分发。
"""
    if full:
        text += f"""
.NET SDK {dotnet_runtime.SDK}
请阅读 dotnet/LICENSE.txt 的适用许可及 dotnet/ThirdPartyNotices.txt 中的声明。
.NET 可能收集使用信息并发送给微软，使用即表示同意适用的数据处理条款。星枢为调用的 .NET CLI 子进程设置遥测退出选项，系统错误报告及其他程序可能有不同设置。

Windows 桌面组件
D3DCompiler_47_cor3.dll 受 Windows SDK 条款约束。仅随传统 Windows 桌面应用原样分发。未经微软事先书面批准，不得向第三方披露该组件的基准测试结果。详见 https://learn.microsoft.com/en-us/legal/windows-sdk/license
"""
    text += """
使用限制
除适用法律或许可另有允许外，不得绕过技术限制、逆向工程、反编译、反汇编、超量复制、单独公开供人复制、出租、出借、转让微软组件或将其用于商业软件托管。按适用许可仅可留一份用于重装的备份。遵守适用的出口、目的地、最终用户和用途限制。组件按现状提供，支持、担保和责任限制以适用许可及法律为准。

如果你还要分发这些组件
单独发布自己的插件无需附带这些组件。若另行分发，须先取得相应权利，仅随有显著独立主要功能的程序按许可分发获准的目标代码，展示有效版权并保留公告。不得让微软代码受要求公开源代码或授予修改权的排除性许可约束。须要求下游分销方和外部使用者同意至少同等保护的条款，并依适用许可承担对微软的抗辩、赔偿及免责义务。交付前请核对 tools/community_sdk/REFERENCES.md。

星枢社区 SDK
Copyright (c) 2026 Breezecaresses. All rights reserved.
https://github.com/Breezecaresses/AstralParty-XingShu
"""
    return text.encode("utf-8-sig")


def verify_document(name, data):
    """Keep release checks and the installed reader on the same reviewed inputs."""
    digest = sha(data)
    require(any(path == name and expected == digest for _, path, expected in _FILES),
            f"{name} 与已审阅的许可或声明不符，请重新核对分发条件")
    return digest


def python_notices(root):
    """Canonicalize Git checkout line endings once, before writing the reviewed bytes."""
    data = read(root / PYTHON_NOTICES, 1024 * 1024).replace(b"\r\n", b"\n")
    require(data.startswith(f"CPython {_PYTHON} / Windows x64\n".encode()),
            f"{PYTHON_NOTICES} 与当前 Python 版本不符，请重新核对第三方声明")
    verify_document(PYTHON_NOTICES, data)
    return data


class TermsError(ValueError):
    def __init__(self, code, hint):
        super().__init__(hint)
        self.code, self.hint = code, hint


@dataclass(frozen=True)
class Terms:
    full: bool
    pages: tuple
    digest: str


def _load(root):
    try:
        raw = read(root / NOTICE, 32768)
    except FileNotFoundError:
        # A checkout / source kit has no embedded interpreter. Never infer consent
        # from a missing notice in a partially extracted Windows distribution.
        for marker in ("启动星枢 SDK.cmd", "runtime/python314._pth", "runtime/pythonw.exe", "runtime/python.exe",
                       "runtime/NOTICE.md", "DOTNET.md", "dotnet/dotnet.exe"):
            if (root / marker).exists():
                raise ValueError("缺少组件条款")
        return None
    full = raw == notice(True)
    require(full or raw == notice(False), "微软组件条款不匹配")
    require(full or not any((root / name).exists() for name in ("DOTNET.md", "dotnet/dotnet.exe")),
            "请勿混用两种 Windows 包")
    pages = [("使用条款", raw.decode("utf-8-sig"))]
    hashes = [sha(raw), sha(_AGREEMENT.encode())]
    for title, name, _ in _FILES:
        if not full and name.startswith("dotnet/"):
            continue
        path = root / name
        try:
            for folder in reversed(path.relative_to(root).parents):
                if folder.parts:
                    require(stat.S_ISDIR(plain(root / folder).st_mode), "许可目录异常")
            data = read(path, 1024 * 1024)
            hashes.append(verify_document(name, data))
        except (OSError, ValueError) as exc:
            raise TermsError("component_terms_invalid",
                             f"无法核对 {name}。请从可信来源重新完整解压到空目录，保留原始许可文件。") from exc
        pages.append((title, data.decode("utf-8-sig").replace("\r\n", "\n")))
    return Terms(full, tuple(pages), sha("".join(hashes).encode()))


def _checked(root):
    try:
        return _load(root)
    except TermsError:
        raise
    except (OSError, ValueError) as exc:
        raise TermsError("component_terms_invalid",
                         f"{NOTICE} 缺失或与当前包型不符。请完整解压到空目录，勿混用两种 Windows 包。") from exc


def _receipt(root, terms, *, save=False):
    # Independent of the extraction path and of the optional compiler preferences.
    try:
        base = environment._profile_file().parent
        path = base / f"consent-{terms.digest}.txt"
        require(environment._local(path) and ".." not in path.parts
                and not path.resolve().is_relative_to(root.resolve()) and environment._outside_project(path),
                "请使用独立的本机用户目录")
        environment._user_file(path)
        expected = f"accepted-v1 {terms.digest}\n".encode("ascii")
        if not save:
            try:
                # Reject damaged records without reading unbounded data. Only an
                # explicit new acceptance can replace an independent regular file.
                return plain(path).st_size == len(expected) and read(path, len(expected)) == expected
            except FileNotFoundError:
                return False
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=base) as temp:
            new = Path(temp) / "consent"
            new.write_bytes(expected)
            new.replace(path)
        return True
    except (OSError, ValueError, RuntimeError) as exc:
        raise TermsError("component_terms_storage", "无法读取或保存组件许可确认。请检查本机用户目录的权限和磁盘空间后重试。") from exc


def _terminal(terms):
    if not all(stream and stream.isatty() for stream in (sys.stdin, sys.stdout, sys.stderr)):
        raise TermsError("component_terms_required", _REQUIRED)
    # stdout may carry generated source or other machine-readable results.
    print(terms.pages[0][1], file=sys.stderr)
    choices = {str(i): page for i, page in enumerate(terms.pages, 1)}
    menu = "    ".join(f"{key}  {item[0]}" for key, item in choices.items())
    while True:
        print(f"{menu}\n{_AGREEMENT}\n输入页码查看全文，输入 AGREE 同意并继续，其他输入退出。", file=sys.stderr, flush=True)
        try:
            answer = sys.stdin.readline().strip()
        except (KeyboardInterrupt, EOFError):
            return False
        if answer not in choices:
            return answer == "AGREE"
        print(choices[answer][1], file=sys.stderr)


def ensure(root, *, parent=None, machine=False):
    """Gate the studio before its first scan and CLI commands before dispatch."""
    terms = _checked(root)
    if terms is None or _receipt(root, terms):
        return terms
    if machine:
        raise TermsError("component_terms_required", _REQUIRED)
    accepted = dialog(parent, terms) if parent is not None else _terminal(terms)
    if not accepted:
        raise TermsError("component_terms_declined", "未同意组件许可，已退出。")
    while True:
        if _checked(root) != terms:
            raise TermsError("component_terms_invalid", "确认期间组件条款已变化，请重新打开 SDK。")
        try:
            _receipt(root, terms, save=True)
            return terms
        except TermsError as exc:
            if parent is None or exc.code != "component_terms_storage":
                raise
            from tkinter import messagebox
            if not messagebox.askretrycancel("无法保存确认记录", exc.hint + "\n修复后可直接重试，取消将退出。",
                                             parent=parent, default="cancel"):
                raise TermsError("component_terms_cancelled", "未能保存确认，已退出。") from exc


def _reading_controls(win, row, tabs, views):
    """Local, literal search and session-only text sizing for long license files."""
    import tkinter as tk
    from tkinter import ttk

    face = "Microsoft YaHei UI"
    style = ttk.Style(row)
    style.configure("Read.TButton", font=(face, -14), padding=(9, 4))
    style.configure("Read.TEntry", padding=(6, 4))
    style.configure("Read.TLabel", font=(face, -14), foreground="#655A79")
    ttk.Label(row, text="页内查找", style="Read.TLabel").pack(side="left", padx=(0, 8))
    query = tk.StringVar(row)
    field = ttk.Entry(row, font=(face, -14), style="Read.TEntry", textvariable=query, width=6)
    field.pack(side="left", fill="x", expand=True)
    count = ttk.Label(row, text="Ctrl+F", style="Read.TLabel", anchor="center", width=11)
    count.pack(side="left")
    matches = ()
    current = 0
    percent = 100

    def active():
        return views[tabs.index("current")]

    def show(step=0):
        nonlocal current
        view = active()
        view.tag_remove("hit", "1.0", "end")
        if matches:
            current = (current + step) % len(matches)
            pos = matches[current]
            view.tag_add("hit", pos, f"{pos} + {len(query.get())} chars")
            view.see(pos)
            count.configure(text=f"{current + 1} / {len(matches)}")
        else:
            count.configure(text="无匹配" if query.get() else "Ctrl+F")
        return "break"

    def find(*_):
        nonlocal current, matches
        word = query.get()
        view = active()
        # Tcl can find all offsets in one pass, including in the 90 KiB notices.
        matches = view.tk.splitlist(view.tk.call(view, "search", "-all", "-exact", "-nocase",
                                                 "--", word, "1.0", "end-1c")) if word else ()
        current = 0
        for button in navigation:
            button.state(["!disabled" if len(matches) > 1 else "disabled"])
        show()

    def focus(*_):
        field.focus_set()
        field.selection_range(0, "end")
        return "break"

    def escape(event):
        if query.get() or event.widget == field:
            query.set("")
            tabs.focus_set()
        else:
            win.destroy()
        return "break"

    def zoom(step):
        nonlocal percent
        percent = min(150, max(80, percent + step)) if step else 100
        size = round(15 * percent / 100)
        for view in views:
            pos = view.index("@0,0")
            view.configure(font=(face, -size))
            view.tag_configure("heading", font=(face, -size - 1, "bold"))
            view.yview(pos)
        reset.configure(text=f"{percent}%")
        smaller.state(["disabled" if percent == 80 else "!disabled"])
        larger.state(["disabled" if percent == 150 else "!disabled"])
        if matches:
            active().see(matches[current])
        return "break"

    def action(label, command):
        button = ttk.Button(row, text=label, command=command, style="Read.TButton")
        button.pack(side="left", padx=(2, 0))
        return button

    navigation = (action("上一处", lambda: show(-1)), action("下一处", lambda: show(1)))
    ttk.Separator(row, orient="vertical").pack(side="left", fill="y", padx=10, pady=4)
    smaller = action("A−", lambda: zoom(-10))
    reset = action("100%", lambda: zoom(0))
    larger = action("A+", lambda: zoom(10))
    query.trace_add("write", find)
    tabs.bind("<<NotebookTabChanged>>", find)
    win.bind("<Control-f>", focus)
    win.bind("<Escape>", escape)
    for widget, event, step in ((field, "<Return>", 1), (field, "<Shift-Return>", -1),
                                (win, "<F3>", 1), (win, "<Shift-F3>", -1)):
        widget.bind(event, lambda _, step=step: show(step))
    for key, step in (("plus", 10), ("equal", 10), ("minus", -10), ("0", 0)):
        win.bind(f"<Control-{key}>", lambda _, step=step: zoom(step))
    find()


def dialog(parent, terms, *, review=False):
    """Use the studio theme and one explicit action. Closing never grants consent."""
    import tkinter as tk
    from tkinter import ttk
    from .studio import title_mark

    win = tk.Toplevel(parent)
    win.withdraw()
    win.title("星枢 · 组件许可")
    if review:
        win.transient(parent)
    width = min(800, parent.winfo_screenwidth() - 48)
    height = min(686, parent.winfo_screenheight() - 96)
    small = height < 540 or width < 650
    x, y = (parent.winfo_screenwidth() - width) // 2, (parent.winfo_screenheight() - height) // 2
    win.geometry(f"{width}x{height}+{x}+{y}")
    win.minsize(min(620, width), min(430, height))
    bar = ttk.Frame(win, style="Bar.TFrame", padding=(14, 6) if small else (22, 12))
    bar.pack(fill="x")
    title_mark(bar, "组件许可" if review else "欢迎使用星枢开发者工具")
    face = "Microsoft YaHei UI"
    ttk.Label(bar, text=edition(terms.full), style="Bar.TLabel", foreground="#FFC83D",
              font=(face, -14, "bold")).pack(side="right")
    body = ttk.Frame(win, padding=(12, 8) if small else (22, 14))
    body.pack(fill="both", expand=True)
    style = ttk.Style(win)
    style.configure("Terms.TButton", font=(face, -15), padding=(16, 8))
    style.configure("Terms.Action.TButton", font=(face, -15, "bold"), padding=(20, 8))
    accepted = False

    def accept():
        nonlocal accepted
        accepted = True
        win.destroy()

    footer = ttk.Frame(body)
    footer.pack(side="bottom", fill="x", pady=(12, 0))
    if review:
        ttk.Button(footer, text="关闭", command=win.destroy, style="Terms.TButton").pack(side="right")
    else:
        ttk.Button(footer, text="同意并继续", command=accept, style="Terms.Action.TButton").pack(side="right")
        ttk.Button(footer, text="不同意，退出", command=win.destroy, style="Terms.TButton").pack(side="right", padx=10)
        ttk.Label(body, text=_AGREEMENT, font=(face, -15, "bold"),
                  wraplength=min(width - 50, 570)).pack(side="bottom", anchor="w", pady=(12, 0))
    ttk.Label(footer, text="确认记录仅保存在本机" if small else "确认记录仅保存在当前用户的本机目录", foreground="#695F7C",
              font=(face, -13)).pack(side="left")
    row = ttk.Frame(body)
    row.pack(side="bottom", fill="x", pady=(6, 0))
    # All five full-kit titles need to fit when the desktop is only 640 px wide.
    tab_pad = (11, 5 if small else 8)
    style.configure("Terms.TNotebook.Tab", padding=tab_pad)
    style.map("Terms.TNotebook.Tab", padding=[("selected", tab_pad)])
    tabs = ttk.Notebook(body, style="Terms.TNotebook")
    tabs.pack(fill="both", expand=True)
    views = []
    for index, (title, text) in enumerate(terms.pages):
        frame = ttk.Frame(tabs)
        tabs.add(frame, text=title)
        view = tk.Text(frame, wrap="word" if index else "char", borderwidth=0, highlightthickness=0, background="white",
                       foreground="#362F47", selectbackground="#6246AE", selectforeground="white",
                       font=(face, -15), padx=18, pady=10, spacing2=4, width=1, height=1)
        scroll = ttk.Scrollbar(frame, command=view.yview)
        view.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right", fill="y")
        view.pack(fill="both", expand=True)
        view.insert("1.0", text)
        views.append(view)
        view.tag_configure("heading", foreground="#6246AE", font=(face, -16, "bold"), spacing3=4)
        view.tag_configure("hit", foreground="#211D30", background="#FFE286")
        if index == 0:
            previous = ""
            for n, line in enumerate(text.splitlines(), 1):
                if line and not previous:
                    view.tag_add("heading", f"{n}.0", f"{n}.end")
                previous = line
        elif index == 1:
            # Keep the entire license accessible above and below the Windows section.
            start = view.search("Additional Conditions for this Windows binary build", "1.0")
            if start:
                view.tag_add("heading", start, start + " lineend")
                view.yview(start)
        elif title == "Python 声明":
            # Preserve the reviewed text verbatim, including its section numbers.
            lines = text.splitlines()
            for n, line in enumerate(lines, 1):
                # The Windows entries have a title followed by the upstream URL.
                title_url = (n < len(lines) and lines[n].startswith("https://")
                             and n > 1 and not lines[n-2] and line)
                if n == 1 or title_url or (line[:2].isdigit() and line[2:4] == ". "):
                    view.tag_add("heading", f"{n}.0", f"{n}.end")
        view.configure(state="disabled")
        view.bind("<Tab>", lambda e: e.widget.tk_focusNext().focus_set() or "break")
    _reading_controls(win, row, tabs, views)
    win.protocol("WM_DELETE_WINDOW", win.destroy)
    win.update_idletasks()
    win.deiconify()
    win.grab_set()
    tabs.focus_set()
    parent.wait_window(win)
    return accepted
