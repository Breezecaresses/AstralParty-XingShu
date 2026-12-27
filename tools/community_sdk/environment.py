"""Static local diagnostics and opt-in preferences. Never run a project to discover tools."""
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile

from . import dotnet_runtime
from .project import pairs, plain, require, sha
from .release import VERSION


_HOST = "dotnet.exe" if os.name == "nt" else "dotnet"
_BASE = ("mscorlib", "XingShu.Runtime")
_UI = ("UnityEngine.CoreModule", "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.TextRenderingModule")
_VERSION = re.compile(r"(\d{1,4})\.\d{1,5}\.\d{1,6}")
_ISOLATED = "XINGSHU_SDK_NO_PROFILE"
_IDE_HINT = "已有编辑器工程请重新运行 ide"


def _profile_file():
    # Never consult a project or a current-directory config for a compiler path.
    # Different checkouts / standalone kits should not change each other's defaults.
    base = Path(os.environ.get("LOCALAPPDATA") or Path.home() / ".config")
    require(base.is_absolute(), "请检查本机用户目录配置")
    key = sha(os.fsencode(os.path.normcase(str(Path(__file__).resolve().parent))))[:20]
    return base / "XingShu" / "CommunitySDK" / (key + ".json")


def _profile_target():
    return _user_file(_profile_file())


def _user_file(path):
    for folder in (path.parent.parent, path.parent):
        if folder.exists() or folder.is_symlink():
            require(stat.S_ISDIR(plain(folder).st_mode), "配置目录异常")
    if path.exists() or path.is_symlink():
        info = plain(path)
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, "配置文件必须是独立的普通文件")
    return path


def _local(path):
    return path.is_absolute() and not str(path).startswith(("\\\\", "//"))


def _load():
    if os.environ.get(_ISOLATED) == "1":
        return {}
    try:
        path = _profile_target()
        if not path.exists():
            return {}
        require(path.stat().st_size <= 32768, "文件过大")
        data = json.loads(path.read_bytes(), object_pairs_hook=pairs)
        require(isinstance(data, dict) and data.keys() <= {"dotnet", "refs"}
                and all(isinstance(v, str) and v.isprintable() and _local(Path(v)) for v in data.values()),
                "无效的路径配置")
        return data
    except (OSError, ValueError, RecursionError) as exc:
        raise ValueError("本机 SDK 偏好无法读取。请检查权限或执行 env --reset 重置。") from exc


def _store(data):
    require(os.environ.get(_ISOLATED) != "1", f"当前已设置 {_ISOLATED}=1，不能更改本机偏好")
    path = _profile_target()
    if not data:
        path.unlink(missing_ok=True)
        return
    raw = json.dumps(data, ensure_ascii=False, indent=2).encode("utf-8")
    require(len(raw) <= 32768, "偏好路径过长")
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=path.parent) as tmp:
        new = Path(tmp) / "settings.json"
        new.write_bytes(raw)
        new.replace(path)


def _outside_project(path, project=None):
    if project and path.is_relative_to(Path(project).resolve()):
        return False
    return not any((parent / "plugin.json").exists() for parent in path.parents)


def _executable(path, project=None, *, check_access=True):
    """Check original and resolved names. Never search relative PATH entries or execute shims."""
    try:
        if not _local(path) or not path.is_file():
            return None
        real = path.resolve(strict=True)
        if (_local(real) and _outside_project(path, project) and _outside_project(real, project)
                and (not check_access or os.access(real, os.X_OK))):
            return real
    except (OSError, RuntimeError, ValueError):
        pass
    return None


def _path_dirs():
    for entry in os.get_exec_path():
        path = Path(entry.strip('"'))
        if _local(path):
            yield path


def _locations(*names):
    for name in names:
        path = Path(os.environ.get(name, "").strip('"'))
        if _local(path):
            yield path


def _sdk_dirs():
    if os.name == "nt":
        yield dotnet_runtime.ROOT
    yield from _path_dirs()
    yield from _locations("DOTNET_ROOT")
    if os.name == "nt":
        for root in _locations("ProgramFiles", "ProgramFiles(x86)"):
            yield root / "dotnet"
    else:
        yield from map(Path, ("/usr/share/dotnet", "/usr/local/share/dotnet"))
    yield Path.home() / ".dotnet"


def _roots(saved):
    seen = set()
    for path in ([Path(saved)] if saved else []) + list(_sdk_dirs()):
        # select_sdk() probes each host and can skip an unusable launcher.
        binary = _executable(path / _HOST, check_access=False)
        bundled = path == dotnet_runtime.ROOT or (binary and binary.parent == dotnet_runtime.ROOT)
        if bundled and not dotnet_runtime.complete(dotnet_runtime.ROOT):
            continue
        if binary and binary not in seen:
            seen.add(binary)
            # Keep the caller's spelling (including Windows short names) for
            # process arguments. Resolution above is for validation and deduplication.
            yield str(dotnet_runtime.ROOT if bundled else path)


def sdk_roots():
    """The CLI probes external hosts only. The bundled SDK has a pinned layout."""
    return _roots(_load().get("dotnet"))


def _reference_choice(project, location, saved):
    if location:
        return location, "参数"
    if value := os.environ.get("XINGSHU_SDK_REFS"):
        return value, "环境变量"
    if project and (Path(project) / "references").exists():
        return Path(project) / "references", "项目目录"
    return (saved, "本机偏好") if saved else (None, "自动")


def reference_root(project, location):
    return _reference_choice(project, location, _load().get("refs"))[0]


def reference_source(project, location):
    return _reference_choice(project, location, _load().get("refs"))[1]


def _sdk_version(root, project=None):
    """Require a stable SDK, Roslyn and a matching stable targeting pack, not only a runtime."""
    binary = _executable(root / _HOST, project)
    if not binary:
        return None
    root = binary.parent
    if root == dotnet_runtime.ROOT:
        return dotnet_runtime.SDK if dotnet_runtime.complete(root) else None
    packs = root / "packs/Microsoft.NETCore.App.Ref"
    choices = []
    for sdk in (root / "sdk").glob("*"):
        match = _VERSION.fullmatch(sdk.name)
        if not match or int(match[1]) < 8 or not (sdk / "Roslyn/bincore/csc.dll").is_file():
            continue
        major = match[1]
        if any(_VERSION.fullmatch(pack.name) and (pack / f"ref/net{major}.0/System.Runtime.dll").is_file()
               for pack in packs.glob(major + ".0.*")):
            choices.append(sdk.name)
    return max(choices, key=lambda version: tuple(map(int, version.split("."))), default=None)


def _discover(project, saved=None):
    for root in _roots(saved):
        if version := _sdk_version(Path(root), project):
            return Path(root), version
    return None, None


def _missing(root, names):
    return [name + ".dll" for name in names if not root or not (root / (name + ".dll")).is_file()]


def _save(project, dotnet, refs, *, expected=None):
    """Apply just the edited fields. None preserves a path, an empty GUI field clears it."""
    data = _load()
    require(expected is None or data == expected, "本机偏好已在其他窗口变化。请重新打开开发环境后再保存。")
    for key, value in (("dotnet", dotnet), ("refs", refs)):
        if value is None:
            continue
        if not value:
            data.pop(key, None)
            continue
        path = Path(value).expanduser()
        require(_local(path) and str(path).isprintable(), "请选择本机绝对目录")
        try:
            path = path.resolve(strict=True)
        except (OSError, RuntimeError) as exc:
            label = "SDK 目录" if key == "dotnet" else "发行引用目录"
            raise ValueError(f"{label}已移动或无法读取，请重新选择。") from exc
        require(_local(path) and path.is_dir(), "请选择本机目录")
        if key == "dotnet":
            require(_sdk_version(path, project), "请选择项目外、含 dotnet 和完整正式版 SDK 8+ 的可信目录")
        else:
            require(not _missing(path, _BASE), "发行引用目录须包含 mscorlib.dll 与 XingShu.Runtime.dll")
        data[key] = str(path)
    _store(data)


def editors():
    """Return full executable paths. Do not rely on Windows shell file associations."""
    result = {}

    def add(name, path):
        if name in result or (os.name == "nt" and path.suffix.lower() != ".exe"):
            return
        real = _executable(path)
        if (real and path.parent != Path.cwd().resolve() and real.parent != Path.cwd().resolve()
                and (os.name != "nt" or real.suffix.lower() == ".exe")):
            result[name] = real

    roots = list(_path_dirs())
    if os.name == "nt":
        for root in roots:
            add("VS Code", root / "Code.exe")
            if root.name.lower() == "bin" and "vs code" in root.parent.name.lower():
                add("VS Code", root.parent / "Code.exe")
            add("Visual Studio", root / "devenv.exe")
            add("Rider", root / "rider64.exe")
        programs = list(_locations("ProgramFiles", "ProgramFiles(x86)"))
        programs += [p / "Programs" for p in _locations("LOCALAPPDATA")]
        for root in programs:
            add("VS Code", root / "Microsoft VS Code/Code.exe")
            for path in sorted(root.glob("Microsoft Visual Studio/*/*/Common7/IDE/devenv.exe"), reverse=True):
                add("Visual Studio", path)
            for path in sorted(root.glob("JetBrains/*Rider*/bin/rider64.exe"), reverse=True):
                add("Rider", path)
            add("Rider", root / "Rider/bin/rider64.exe")
    else:
        for root in roots:
            add("VS Code", root / "code")
            add("Rider", root / "rider")
        if sys.platform == "darwin":
            add("VS Code", Path("/Applications/Visual Studio Code.app/Contents/Resources/app/bin/code"))
            add("Rider", Path("/Applications/Rider.app/Contents/MacOS/rider"))
    return result


def open_editor(project, editor=""):
    """Launch only on an explicit request for a trusted project."""
    path = Path(project).resolve(strict=True)
    require(path.is_dir() and (path / "plugin.json").is_file(), "请选择插件项目目录")
    options = editors()
    choice = editor or next(iter(options), "")
    exe = options.get(choice)
    require(exe and _executable(exe, path), "未找到所选编辑器。请检查安装位置，或手动打开插件项目。")
    csproj = path / "XingShu.Plugin.csproj"
    if choice != "VS Code" and csproj.is_file():
        plain(csproj)
        path = csproj
    subprocess.Popen([str(exe), str(path)], cwd=exe.parent, shell=False)


@dataclass(frozen=True)
class _Usage:
    page: bool | None = None
    hints: bool = False
    colours: bool = False
    problem: str = ""


def _project_usage(project):
    """Only make positive claims about known templates and the saved visual design."""
    if not project:
        return _Usage()
    from . import visual_code, visual_project
    from .visual_store import read

    project = Path(project)
    visual = False
    try:
        visual = visual_project._recognized(project)
        if visual:
            doc = visual_project.load(project)
            controls = doc.design["controls"]
            problem = ""
            if os.path.lexists(project / visual_project.LOCK):
                problem = "设计正在保存或上次写入中断。请先核对项目备份。"
            elif not doc.current:
                problem = "设计与生成源码尚未同步。请先在可视化设计中核对并保存。"
            return _Usage(any(c["kind"] in visual_code._PAGE for c in controls),
                          any(c["kind"] == "hint" for c in controls),
                          any(c["kind"] in ("badge", "banner") and c.get("tone", "plain") != "plain"
                              for c in controls), problem)
        # new --template settings copies this file verbatim. Handwritten source,
        # including a comment with the template's name, is not enough evidence.
        template = Path(__file__).with_name("examples") / "settings.cs"
        code = read(project / "Plugin.cs", 256 * 1024).decode("utf-8-sig")
        if code.replace("\r\n", "\n") == template.read_text(encoding="utf-8-sig"):
            return _Usage(page=True)
    except (OSError, ValueError, RecursionError):
        if visual:
            return _Usage(problem="无法读取当前设计。请先执行「发布前检查」核对文件。")
    return _Usage()


def _ui_needed(project):
    return _project_usage(project).page


def _design_row(usage, report, root):
    """Static dependency guidance only. Never combine a manual folder and a client."""
    if usage.problem:
        return "当前设计", "待核对", usage.problem
    if usage.page is None:
        return None
    features = []
    missing = {name: ["基础引用"] for name in report["missingReferences"]}
    if usage.hints:
        features.append("怪物提示")
        runtime = "AstralParty.Runtime.dll"
        found = (root / runtime).is_file() if root else runtime in report["gameReferences"]
        if not found:
            missing[runtime] = ["怪物提示"]
    if usage.colours:
        features.append("自定义配色")
        if "UnityEngine.CoreModule.dll" in report["missingUi"]:
            missing["UnityEngine.CoreModule.dll"] = ["自定义配色"]
    contracts = usage.page and report["sdkUiContracts"]
    if usage.page:
        features.append("设置页")
        if not contracts:
            for name in report["missingUi"]:
                missing.setdefault(name, []).append("设置页")
    if not features:
        if not root and not report["gameReferences"] and report["basicFramework"]:
            return "设计引用", "基础模式", "内置控件可用基础模式。手写扩展所需引用请另行核对。"
        features.append("基础控件")
    text = "、".join(features)
    if missing:
        remedy = ("只查当前目录，不从游戏补入。" if root else "请核对游戏目录和星枢核心版本。")
        lines = [f"缺少 {len(missing)} 项。{remedy}"]
        lines.extend("、".join(uses) + "    " + name for name, uses in missing.items())
        return "设计引用", "待配置", "\n".join(lines)
    if contracts:
        return "设计引用", "按需补齐", text + "。SDK 会补齐设置页声明。"
    return "设计引用", "已检测", text + "所需的引用文件已找到，兼容性仍需验证发行编译。"


def _diagnose(project=None, dotnet=None, refs=None, *, draft=False, game=None, local=None, usage=None):
    """Keep local paths separate from reports intended to be shared."""
    settings = _load()
    draft_refs = draft and refs != settings.get("refs")
    if draft:
        # A GUI preview simulates the proposed defaults, including fields the
        # user cleared. A CLI --refs argument, by contrast, overrides a project.
        same_sdk = dotnet == settings.get("dotnet")
        settings = {k: v for k, v in (("dotnet", dotnet), ("refs", refs)) if v}
        if same_sdk:
            dotnet = None  # Editing only references must keep the compiler's fallback search.
        refs = None
    if dotnet:
        sdk = Path(dotnet).expanduser()
        version = _sdk_version(sdk, project)
    else:
        sdk, version = _discover(project, settings.get("dotnet"))
    root, source = _reference_choice(project, refs, settings.get("refs"))
    root = Path(root).expanduser() if root else None
    overridden = bool(not refs and settings.get("refs") and source != "本机偏好")
    if draft_refs and source == "本机偏好":
        source = "草稿目录"
    invalid_default = False
    if overridden:
        # A healthy project may mask a broken default used by every other project.
        try:
            preferred = Path(settings["refs"]).expanduser()
            invalid_default = not _local(preferred) or bool(_missing(preferred, _BASE))
        except (OSError, RuntimeError, ValueError):
            invalid_default = True
    try:
        import tkinter
        tk_version = str(tkinter.TkVersion)
    except ImportError:
        tk_version = None
    libraries = _missing(root, _BASE)
    ui = _missing(root, _UI)
    notice = ""
    names = []
    contracts = []
    extensions = []
    if not root:
        from . import ui_contracts
        if local is None:
            from .game_references import probe
            local = probe(game)
        source, names, notice = local.source, local.names, local.notice
        if ui_contracts.available(local):
            contracts = list(ui_contracts.MODULES)
        extensions = list(ui_contracts.extensions(local))
        libraries = [f for f in libraries if f not in names]
        ui = [f for f in ui if f not in names]
    needs_ui = usage.page if usage is not None else _ui_needed(project)
    basic = any((p / f"Microsoft.NET/{arch}/v4.0.30319/mscorlib.dll").is_file()
                for p in _locations("WINDIR") for arch in ("Framework64", "Framework")) if os.name == "nt" else False
    tools = editors()
    report = {
        "sdk": VERSION, "api": 1, "python": sys.version.split()[0], "tk": tk_version,
        "dotnet": version, "referenceSource": source, "missingReferences": libraries,
        "gameReferences": names, "referenceNotice": notice, "sdkUiContracts": contracts,
        "sdkUnityContracts": extensions,
        "bundledDotnet": bool(version and sdk == dotnet_runtime.ROOT),
        "uiRequired": needs_ui, "missingUi": ui, "basicFramework": basic,
        "editors": list(tools), "compile": "untested", "game": "untested",
        "profile": sorted(settings), "isolated": os.environ.get(_ISOLATED) == "1",
        "sdkFallback": bool(not dotnet and settings.get("dotnet") and Path(settings["dotnet"]) != sdk),
        "refsOverridden": overridden, "invalidOverriddenRefs": invalid_default,
    }
    return report, {"dotnet": sdk, "refs": root, **tools}


def _rows(report):
    yield "Python", "已检测", report["python"]
    tk = report["tk"]
    yield "图形窗口", "已检测" if tk else "可选", f"Tk {tk} · 需要桌面会话" if tk else "请安装 Python 的 Tcl/Tk 组件，或继续使用命令行"
    version = report["dotnet"]
    if report["sdkFallback"]:
        yield "本机偏好", "待配置", "已保存的 SDK 不可用，已尝试自动查找。请重新选择 SDK 目录或清空该项后保存"
    if report["refsOverridden"]:
        yield "引用来源", "提示", report["referenceSource"] + "的优先级高于默认引用目录"
        if report["invalidOverriddenRefs"]:
            yield "默认发行引用", "待配置", "默认目录不可用或缺少基础引用，可能影响其他项目。请重新选择或清空该项后保存"
    bundled = report.get("bundledDotnet")
    root = dotnet_runtime.ROOT
    if not bundled and (root.exists() or (root.parent / "DOTNET.md").is_file()):
        issue = dotnet_runtime.layout_issue(root)
        if issue:
            selection = f"当前预检使用其他本机 SDK {version}。" if version else "当前未找到可用的替代 SDK。"
            yield "随包 .NET", "待修复", f"{issue} 缺失或不可用。{selection}请将离线开发包重新完整解压到空目录。"
    suffix = "随包提供，可离线编译与试跑" if bundled else "本机 SDK，含 Roslyn 和目标引用包"
    yield ".NET SDK", "已检测" if version else "待配置", (
        f"{version} · {suffix}" if version else "请完整解压离线开发包，或选择可信的正式版 SDK 8+。仅运行时和预览版不可用")
    if report["referenceSource"] == "自动":
        if report.get("referenceNotice"):
            yield "本机游戏", "提示", report["referenceNotice"]
        yield "基础发行", "已检测" if report["basicFramework"] else "待配置", (
            "Windows .NET Framework 4 · 仅基础插件" if report["basicFramework"] else
            "离线模拟无需真实引用。正式发行请先检查本机游戏和星枢核心，或指定完整同版引用。")
    elif report.get("gameReferences"):
        yield "发行引用", "已检测", (report["referenceSource"] + " · 已找到 " +
              str(len(report["gameReferences"])) + " 个程序集。无需手动复制 DLL，兼容性还需编译检查")
    else:
        missing = report["missingReferences"]
        remedy = ("。请重新选择发行引用或清空该项后保存"
                  if report["referenceSource"] in ("本机偏好", "草稿目录") else "")
        yield "基础引用", "待配置" if missing else "已检测", report["referenceSource"] + (
            " · 缺少 " + "、".join(missing) + remedy if missing else " · 已找到两项基础引用")
    missing_ui = report["missingUi"] + report["missingReferences"]
    requirement = {True: "待配置", False: "可选", None: "未判定"}[report["uiRequired"]]
    detail = {True: "此项目需要 Unity UI。", False: "当前设计无需设置页，自定义代码请另行核对。",
              None: "无法确定项目是否需要 Unity UI。"}[report["uiRequired"]]
    fix = ("如需设置页，请另选完整匹配的引用目录。\n本机游戏缺少 " + "、".join(missing_ui)
           if report.get("gameReferences") else "使用设置页请在同一引用目录补齐 " + "、".join(missing_ui))
    if report.get("sdkUiContracts"):
        yield "设置页发行", "随包提供", "标签、按钮、开关和滑条无需手配引用。支持图片和按钮点击等常用手写接口。"
    else:
        yield "设置页发行", requirement if missing_ui else "已检测", detail + (
            fix if missing_ui else
            "已找到主要 UI 模块，请用「验证引用」核对版本和编译兼容性")
    if report.get("sdkUnityContracts"):
        count = len(report["sdkUnityContracts"])
        yield "手写插件", "按需补齐", (f"{count} 个扩展模块有可用声明。发行编译按诊断选择，"
              "并从匹配的本机托管引用补充方法和属性。")
    yield "编辑器", "已检测" if report["editors"] else "可选", (
        "、".join(report["editors"]) or "可手动使用 VS Code、Visual Studio 或 Rider 打开项目")
    yield "实际编译", "未验证", "此处只做静态检查。请在「发行打包」点「验证发行编译」检查当前项目。"


def add_commands(commands):
    env = commands.add_parser("env", allow_abbrev=False, help="检查开发环境与配置本机偏好，不编译")
    env.add_argument("project", type=Path, nargs="?", help="可选项目目录，默认识别当前目录下的 plugin.json")
    env.add_argument("--dotnet", type=Path, help="可信 .NET SDK 根目录，包含 dotnet")
    env.add_argument("--refs", type=Path, help="可选发行引用目录")
    env.add_argument("--game", type=Path, help="仅在指定游戏目录查找自动引用，不保存游戏路径")
    group = env.add_mutually_exclusive_group()
    group.add_argument("--save", action="store_true", help="保存到此 SDK 副本。未指定目录时自动选择 SDK")
    group.add_argument("--reset", action="store_true", help="清除此 SDK 副本的本机偏好")
    env.add_argument("--json", action="store_true", help="输出不含本机路径的 JSON")


def _project_directory(path):
    if path:
        return Path(path).absolute()
    current = Path.cwd()
    return current if (current / "plugin.json").is_file() else None


def run(args):
    project = _project_directory(args.project)
    require(not project or project.is_dir(), "项目目录不存在")
    dotnet, refs = args.dotnet, args.refs
    if args.reset:
        require(not (dotnet or refs), "重置时不能同时指定路径")
        _store({})
    elif args.save:
        if not dotnet and not refs:
            dotnet, _ = _discover(project, _load().get("dotnet"))
            require(dotnet, "没有可保存的 .NET SDK，请用 --dotnet 选择正式版 SDK 8+")
        _save(project, dotnet, refs)
        dotnet = refs = None
    report, paths = _diagnose(project, dotnet, refs, game=args.game)
    report["action"] = "reset" if args.reset else "saved" if args.save else "preview"
    if args.json:
        print(json.dumps(report, ensure_ascii=False))
        return
    print("本机偏好已清除" if args.reset else "已保存本机偏好" if args.save else "环境预检 · 未修改配置")
    if args.reset or args.save:
        print(_IDE_HINT)
    for name, state, detail in _rows(report):
        print(f"{name} · {state} · {detail}")
    for key, value in paths.items():
        if value:
            print(key, value)
    if refs or args.save:
        print("引用优先级为 --refs、XINGSHU_SDK_REFS、项目 references/、本机偏好、本机游戏。")
    if report["isolated"]:
        print("当前已忽略本机偏好。")
    elif settings := report["profile"]:
        print("已保存", "、".join(settings), "· env --reset 恢复自动查找")


def _scan_environment(results, project, game, fields, draft, choose_sdk):
    """Run disk discovery without touching widgets or holding a reference to the window."""
    try:
        if choose_sdk:
            sdk, _ = _discover(project, _load().get("dotnet"))
            results.put(sdk)
            return
        usage = _project_usage(project)
        report, paths = _diagnose(project, **(fields if draft else {}), draft=draft, game=game, usage=usage)
        rows = list(_rows(report))
        design = _design_row(usage, report, paths["refs"])
        if design:
            if design[1] == "待配置":
                # The design row already names each required file and its users.
                redundant = {"基础引用"}
                if usage.page:
                    redundant.add("设置页发行")
                rows = [r for r in rows if r[1] != "待配置" or r[0] not in redundant]
            rows.insert(0, design)
        results.put((report, paths, rows))
    except Exception as exc:
        results.put(str(exc) or type(exc).__name__)


def open_environment(parent, project=None, game=None):
    """Modal preflight. Local paths are shown here, never in the JSON report."""
    import tkinter as tk
    import queue
    import threading
    import time
    from tkinter import filedialog, messagebox, ttk
    from .studio import title_mark

    # Only the CLI implicitly uses the working directory. Studio has an explicit field.
    project = Path(project).absolute() if project else None
    require(not project or (project / "plugin.json").is_file(), "项目目录中没有 plugin.json。请选择项目根目录，或清空后检查全局环境。")
    win = tk.Toplevel(parent)
    win.title("开发环境 · 星枢 SDK")
    win.transient(parent)
    width = min(780, win.winfo_screenwidth() - 48)
    height = min(625, win.winfo_screenheight() - 96)
    win.geometry(f"{width}x{height}")
    win.minsize(min(550, width), min(height, max(445, int(win.winfo_fpixels("1i") * 3))))
    header = ttk.Frame(win, padding=(14, 8), style="Bar.TFrame")
    header.pack(fill="x")
    title_mark(header, "本机开发环境")
    ttk.Label(header, text="当前项目" if project else "全局环境", font=("Microsoft YaHei UI", -14),
              style="Bar.TLabel", foreground="#FFC83D").pack(side="right")
    panel = ttk.Frame(win, padding=(14, 8, 14, 12))
    panel.pack(fill="both", expand=True)
    note = ttk.Label(panel, foreground="#655D78", font=("Microsoft YaHei UI", -14),
                     text="留空自动查找。偏好只保存在本机，不安装软件或修改系统变量。")
    note.pack(fill="x", pady=(2, 8))
    note.bind("<Configure>", lambda e: note.configure(wraplength=max(e.width, 240)))

    def field(name):
        row = ttk.Frame(panel)
        row.pack(fill="x", pady=2)
        ttk.Label(row, text=name, width=10).pack(side="left")
        var = tk.StringVar(win)
        entry = ttk.Entry(row, textvariable=var, width=1, font=("Microsoft YaHei UI", -14))

        def choose():
            path = filedialog.askdirectory(parent=win, title=f"选择{name}", mustexist=True)
            if path:
                var.set(path)
                entry.xview_moveto(1)
                check()

        ttk.Button(row, text="选择", command=choose).pack(side="right")
        # Reserve the picker first so long paths scroll in the entry on scaled displays.
        entry.pack(side="left", fill="x", expand=True, padx=(0, 6))
        return var

    dotnet, refs = field("SDK 目录"), field("发行引用")
    footer = ttk.Frame(panel)
    footer.pack(side="bottom", fill="x", pady=(10, 0))
    state = ttk.Label(panel, foreground="#6246AE", font=("Microsoft YaHei UI", -14))
    state.pack(fill="x", pady=(7, 3))
    area = ttk.Frame(panel)
    area.pack(fill="both", expand=True)
    output = tk.Text(area, wrap="char", height=5, width=20, padx=14, pady=10, borderwidth=0,
                     font=("Microsoft YaHei UI", -14), spacing2=2, spacing3=7,
                     foreground="#453C5B", background="white", selectbackground="#6246AE")
    scroll = ttk.Scrollbar(area, command=output.yview)
    output.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    output.pack(side="left", fill="both", expand=True)
    for tag, color in (("待配置", "#A6381A"), ("待修复", "#A6381A"), ("待核对", "#A6381A"),
                       ("已检测", "#08735A"), ("随包提供", "#6246AE"), ("按需补齐", "#6246AE"),
                       ("标题", "#292339"), ("分组", "#6246AE")):
        output.tag_configure(tag, foreground=color, font=("Microsoft YaHei UI", -14, "bold"))
    output.tag_configure("分组", spacing1=5, spacing3=8)
    output.tag_configure("路径", foreground="#655D78")
    output.tag_configure("缺件", lmargin1=16, lmargin2=36, spacing3=3, foreground="#655D78")

    baseline = {}
    invalid_profile = False
    saved = False
    pending = None
    scans = []

    def values():
        return {"dotnet": dotnet.get().strip(), "refs": refs.get().strip()}

    def cancel_scan():
        nonlocal pending
        if pending is not None:
            win.after_cancel(pending)
            pending = None

    def clear_report(text=""):
        output.configure(state="normal")
        output.delete("1.0", "end")
        if not project:
            output.insert("end", "未选择项目 · 检查全局环境\n", "标题")
        if text:
            output.insert("end", "\n" + text)
        output.configure(state="disabled")

    def present(message, draft, result):
        save_button.state(["!disabled"])
        if isinstance(result, str):
            clear_report(result)
            state.configure(text="检查未完成 · 可重新检查")
            return
        report, paths, rows = result
        clear_report()
        output.configure(state="normal")
        try:
            if not message:
                message = "草稿预检 · 尚未保存" if draft else "静态检查完成 · 编译仍需另行验证"
            priority = {"设计引用", "当前设计", ".NET SDK", "随包 .NET", "发行引用", "本机游戏"}
            heading = "开发与发行" + ("    /    " + project.name if project else "")
            for primary, title in ((True, heading), (False, "环境详情")):
                output.insert("end", title + "\n", "分组")
                for name, status, detail in rows:
                    if (name in priority) != primary:
                        continue
                    output.insert("end", status + "  ", status)
                    output.insert("end", name + "   ", "标题")
                    if name == "设计引用" and status == "待配置":
                        summary, _, files = detail.partition("\n")
                        output.insert("end", summary + "\n")
                        output.insert("end", files + "\n", "缺件")
                    else:
                        output.insert("end", detail + "\n")
            heading = "草稿预检使用的路径" if draft else "当前生效路径"
            output.insert("end", heading + "\n", "分组")
            if project:
                output.insert("end", f"项目目录    {project}\n", "路径")
            path_titles = {"dotnet": ".NET SDK", "refs": "发行引用"}
            for key, path in paths.items():
                if path:
                    output.insert("end", f"{path_titles.get(key, key)}    {path}\n", "路径")
            if not project and not any(paths.values()):
                output.insert("end", "暂无本机路径\n", "路径")
            output.insert("end", "\n保存后，命令行 --refs、XINGSHU_SDK_REFS 和项目 references/ 依次优先于这里的发行引用。")
            if report["isolated"]:
                message = "当前已忽略本机偏好，无法保存"
            state.configure(text=message)
        finally:
            output.configure(state="disabled")
            output.yview_moveto(0)

    def check(message=None, *, choose_sdk=False):
        nonlocal pending
        cancel_scan()
        save_button.state(["disabled" if choose_sdk else "!disabled"])
        fields = values()
        draft = any(value != baseline.get(key, "") for key, value in fields.items())
        state.configure(text=(message + " · 正在检查…" if message else "正在检查本机环境…"))
        clear_report("正在检查 SDK、编辑器和引用，检查期间可以修改路径或关闭窗口。")
        # A previous scan may still be inside a file read. Its private queue is
        # never consumed by a later request, even if the user reverts the fields.
        results = queue.SimpleQueue()

        def begin():
            nonlocal pending
            pending = None
            scans[:] = [item for item in scans if item.is_alive()]
            if len(scans) >= 2:
                # Coalesce rapid clicks instead of starting unbounded game readers.
                if time.monotonic() >= deadline:
                    present(message, draft, "上次读取耗时较长，请检查本机目录后重试。")
                else:
                    pending = win.after(80, begin)
                return
            worker = threading.Thread(target=_scan_environment, args=(results, project, game, fields, draft, choose_sdk),
                                      daemon=True)
            try:
                worker.start()
            except RuntimeError as exc:
                present(message, draft, str(exc))
                return
            scans.append(worker)
            pending = win.after(40, collect)

        def collect():
            nonlocal pending
            pending = None
            try:
                result = results.get_nowait()
            except queue.Empty:
                if time.monotonic() >= deadline:
                    present(message, draft, "读取超时，请检查 SDK 或游戏目录是否可访问，再重新检查。")
                else:
                    pending = win.after(60, collect)
                return
            if choose_sdk and not isinstance(result, str):
                if result:
                    dotnet.set(str(result))
                check("已选择检测到的 SDK · 尚未保存" if result else "未找到完整 SDK · 可手动选择目录")
                return
            present(message, draft, result)

        deadline = time.monotonic() + 30
        pending = win.after(35, begin)

    def apply(reset=False):
        nonlocal saved
        fields = values()
        clear = reset or not any(fields.values())
        prompt = ("清除本机偏好并恢复自动查找？" if clear else
                  "请仅使用可信的 SDK 目录。后续编译会运行其中的 dotnet。\n\n"
                  f"SDK　{fields['dotnet'] or '自动查找'}\n引用　{fields['refs'] or '自动查找'}\n\n"
                  "这些默认值将用于此份 SDK 的所有项目。确认保存？")
        if not messagebox.askyesno("清除偏好" if clear else "保存本机偏好", prompt, parent=win):
            return
        try:
            if reset and invalid_profile:
                # Keep the repair path for an unreadable profile, but don't
                # delete a valid replacement saved since this dialog opened.
                try:
                    _load()
                except ValueError:
                    _store({})
                else:
                    raise ValueError("本机偏好已在其他窗口变化。请重新打开开发环境。")
            elif reset:
                _save(project, "", "", expected=baseline)
            else:
                edits = {key: value if value != baseline.get(key, "") else None for key, value in fields.items()}
                _save(project, **edits, expected=baseline)
            saved = True
            load(("已恢复自动查找" if clear else "偏好已保存") + " · " + _IDE_HINT)
        except (OSError, ValueError, RuntimeError) as exc:
            messagebox.showerror("未保存偏好", str(exc), parent=win)

    def load(message):
        nonlocal baseline, invalid_profile
        try:
            baseline = _load()
            invalid_profile = False
            dotnet.set(baseline.get("dotnet", ""))
            refs.set(baseline.get("refs", ""))
        except ValueError:
            invalid_profile = True  # Preserve the recovery path for malformed settings.
        check(message)

    def changed(*_):
        cancel_scan()
        save_button.state(["!disabled"])
        clear_report("当前路径尚未检查。点击「重新检查」查看结果。")
        state.configure(text="路径已修改 · 请重新检查")

    for field_var in (dotnet, refs):
        field_var.trace_add("write", changed)
    ttk.Button(footer, text="自动选择 SDK", command=lambda: check(choose_sdk=True))
    ttk.Button(footer, text="重新检查", command=check)
    ttk.Button(footer, text="清除偏好", command=lambda: apply(True))
    save_button = ttk.Button(footer, text="保存偏好", command=apply, style="Action.TButton")
    ttk.Button(footer, text="关闭", command=win.destroy)

    def reflow(event):
        used = column = row = 0
        for button in footer.winfo_children():
            space = button.winfo_reqwidth() + 4
            if used and used + space > event.width:
                row += 1
                used = column = 0
            button.grid(row=row, column=column, padx=(0, 4), pady=1)
            used += space
            column += 1

    footer.bind("<Configure>", reflow)
    footer.configure(height=30)
    win.bind("<Destroy>", lambda event: cancel_scan() if event.widget is win else None, add="+")
    win.bind("<Escape>", lambda _: win.destroy())
    try:
        win.update_idletasks()
        win.grab_set()
        load(None)
        parent.wait_window(win)
        return saved
    finally:
        if win.winfo_exists():
            win.destroy()
