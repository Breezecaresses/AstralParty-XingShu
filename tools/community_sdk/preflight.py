"""Read-only publication review shared by the CLI and Studio. Never load plugin code."""
from pathlib import Path
import stat
import zipfile
import zlib

from . import project as package, release, visual_code, visual_project
from .visual_store import read

_LEVELS = {"error": "需修复", "warning": "请核对", "info": "提示"}
_INVALID = (OSError, ValueError, RecursionError, OverflowError, zipfile.BadZipFile, zlib.error, NotImplementedError)


def _problem(exc, stage):
    """Do not echo arbitrary JSON keys, local paths, archive entries or replay identifiers."""
    if isinstance(exc, package.ReplayAssetError):
        return exc.code, exc.hint
    reason = str(exc)
    if stage == "manifest":
        if reason.startswith(("id 请", "version 请", "名称至少", "当前 SDK 仅支持", "platforms 请",
                              "plugin.json 第", "plugin.json 缺少")):
            return stage, reason
        if reason.startswith("plugin.json 多余"):
            return stage, "请核对 plugin.json 字段名。file、assembly 和 sha256 由打包器生成，请勿手填。"
        if reason.startswith("plugin.json 的 ") and reason.endswith("出现多次"):
            return stage, "plugin.json 中有重复字段，请核实后每个字段只保留一份。"
        if any(reason.startswith(f"plugin.json 的 {key} 须") for key in package.FIELDS):
            return stage, reason
        if reason.startswith("不支持的目录或文件名"):
            return stage, "请调整插件 ID，避开 Windows 设备保留名。"
        return stage, ("请检查根目录的 plugin.json。使用不超过 16 KiB 的 UTF-8 JSON 对象，"
                       "字段不能重复，文字须为非空单行，首尾不留空格。")
    if stage == "inputs":
        if reason == "项目在检查期间发生变化":
            return stage, "检查期间 plugin.json 有变化，请保存后重新检查。"
        if reason.startswith(("控件", "规则", "可视化", "不支持该设计", "请至少添加", "设计正在保存",
                              "设计与生成", "缺少 design.json", "缺少 Plugin.cs")):
            return "design", reason
        if reason.startswith(("design.json", "发现副本")):
            return "design", "请检查 design.json 格式和重复字段，生成源码仅保留根目录的 Plugin.cs。"
        if "缺少 .cs 源文件" in reason:
            return "sources", "请把插件的 C# 源文件放在项目根目录或 src/ 内。"
        if reason.startswith("资源路径超过"):
            return "assets", "资源路径含插件 ID 最多 200 个 UTF-8 字节，请缩短资源名或子目录名。"
        if reason.startswith("资源文件过多"):
            return "assets", ("请精简资源。单个资源最多 48 MiB，含 DLL 和清单在内的整包"
                              "解压后最多 256 项、96 MiB。")
        if reason.startswith("工坊不支持"):
            return "assets", "资源格式不受工坊支持。请转成 SDK 支持的格式，勿把 DLL 或脚本放入 assets/。"
        if reason.startswith(("资源", "src 内")):
            return "assets", "请把 C# 文件放在根目录或 src/，受支持的资源放在 assets/ 或其一级子目录。"
        return stage, ("请检查源码、设计文件和资源目录。src/ 与 assets/ 须小写，"
                       "避免链接、保留名和仅大小写不同的路径。可用 check 在本机定位。")
    if stage == "archive":
        if reason.startswith("上一版 ZIP 的 ID 不匹配"):
            return "previous_id", "上一版 ZIP 的 ID 不匹配，请选择同一插件的旧发行包。"
        if reason.startswith("发行包") and "已过期" in reason:
            return "stale_archive", "发行包清单或资源与项目不一致。请先保留旧包，发布更新时提高 version 并重新打包。"
        return stage, ("请检查 dist 中的当前版本及指定的上一版 ZIP。使用本机普通文件，"
                       "核对目录、清单、摘要及 32 MiB 上传限制，损坏的包请从备份恢复。")
    return "project", "请选择包含 plugin.json 的本机普通项目目录，避免链接或联接点。"


def _local_folder(path):
    path = Path(path).absolute()
    package.require(not path.drive.startswith("\\\\"), "请选择本机目录")
    for folder in (*reversed(path.parents), path):
        package.require(stat.S_ISDIR(package.plain(folder).st_mode), "请选择普通目录")
    return path


def _design_notes(design, add):
    controls, rules = design["controls"], design["rules"]
    kinds = {row["kind"] for row in controls}
    conditions = {row.get("when") for row in controls + rules}
    if "quick" in kinds:
        add("info", "quick_menu", "部分旧版核心不显示外部快捷按钮。请在目标核心核对入口，重要功能可另设设置页。")
    if kinds.intersection(visual_code._PAGE):
        add("info", "settings_ui", "请在开发环境中核对宿主和 Unity UI 引用。匹配的客户端可使用随包设置页编译声明。")
    if any(c["kind"] in ("badge", "banner") and c.get("tone", "plain") != "plain" for c in controls):
        add("info", "tone", "已选彩色样式，请核对发行用的 Unity 引用，并在实际游戏背景上检查文字对比度。")
    if "hint" in kinds:
        add("info", "monster_hint", "怪物提示需要匹配的游戏类型引用。请在有怪物的对局中核对名牌缩放、贴边和多条提示并存的效果。")
        if sum(row["kind"] == "hint" for row in controls) > 1:
            add("info", "shared_tape", "多条怪物提示共用名牌纸条，空间不足时整组暂时隐藏。请在手机宽度下同时打开相关开关核对。")
    for number, row in enumerate(controls, 1):
        kind = row["kind"]
        if kind in ("banner", "badge", "hint"):
            text = row["text"]
            rendered = visual_code.ribbon_text(kind, text, row.get("scene", "Battle"))
            # Full-width substitutions preserve the character count. Clipping reserves
            # two width units for the ellipsis and always removes at least two characters.
            clipped = len(rendered) < len(text)
            if clipped:
                add("warning", "caption", f"控件 {number} 的文字会被省略，请精简文案或将重点放在开头。")
            if not text.startswith(rendered[:-1] if clipped else rendered):
                add("info", "plain_text", f"控件 {number} 的特殊符号已转为全角，请在预览中核对显示。")
        if kind in ("toggle", "quick") and row["key"] not in conditions:
            add("info", "switch", f"控件 {number} 的开关未作为显示或规则的前置条件。若扩展代码也未使用，请核对关联。")
        if kind == "button" and not any("key" in c for c in controls):
            add("warning", "reset", f"控件 {number} 的重置按钮没有可重置的设置，请添加开关或滑条，或移除按钮。")
    for number, rule in enumerate(rules, 1):
        if rule["action"] == "on" and rule["when"] == rule["target"]:
            add("warning", "unchanged", f"规则 {number} 只在目标开关已开启时要求开启，状态不会变化。请修改前置条件。")


def _archive(project, meta, sources, assets, previous):
    # Guard the parent before probing a nested path, even if the package does not exist.
    current = release.release_path(project, meta)
    try:
        info = package.plain(current.parent)
    except FileNotFoundError:
        pass
    else:
        package.require(stat.S_ISDIR(info.st_mode), "dist 目录无效")
        try:
            entry = package.plain(current)
        except FileNotFoundError:
            pass
        else:
            package.require(stat.S_ISREG(entry.st_mode), "发行包类型无效")
    if previous is not None:
        previous = Path(previous).absolute()
        _local_folder(previous.parent)
        package.require(stat.S_ISREG(package.plain(previous).st_mode), "上一版类型无效")
    return release.preflight(project, meta, sources, assets, [], previous)


def review_project(project, *, previous=None):
    """Return a JSON-ready local review. 'ok' means no static errors, never a build or playtest."""
    checks = dict.fromkeys(("project", "archive", "compile", "trialInstall", "inGame"), "untested")
    issues = []
    result = {"sdk": release.VERSION, "id": "", "version": "", "issues": issues, "checks": checks}

    def add(level, code, message):
        issues.append({"level": level, "code": code, "message": message})

    stage = "project"
    try:
        root = _local_folder(project)
        stage = "manifest"
        meta = package.manifest(read(root / "plugin.json", 16384, allow_shared=True))
        result.update(id=meta["id"], version=meta["version"], platforms=meta["platforms"])
        submission = release.submission_warnings(meta)
        for message in submission:
            add("warning", "submission", message)
        if "windows" not in meta["platforms"]:
            add("info", "deployment", "本机部署只支持声明 Windows 的插件。仅面向 Android 时请在目标设备另测。")

        stage = "inputs"
        verified, sources, assets = package.inputs(root)
        package.require(meta == verified, "项目在检查期间发生变化")
        if visual_project._recognized(root, sources):
            document = visual_project.load(root)
            package.require(document.meta == meta and document.current, "设计与生成源码不一致，请核对后重新检查。")
            _design_notes(document.design, add)
        checks["project"] = "pass"
        result.update(sources=len(sources), assets=len(assets))
        stage = "archive"
        report = _archive(root, meta, sources, assets, previous)
        checks.update(report["checks"])
        result["submission"] = report["submission"]
        if report["changes"]:
            result["previous"] = report["changes"]["previous"]
        for message in report["warnings"]:
            if message not in submission:
                add("warning", "release", message)
    except _INVALID as exc:
        checks["archive" if stage == "archive" else "project"] = "failed"
        add("error", *_problem(exc, stage))

    issues.sort(key=lambda i: tuple(_LEVELS).index(i["level"]))
    counts = {level: sum(i["level"] == level for i in issues) for level in _LEVELS}
    result.update(ok=not counts["error"], counts=counts)
    return result


def format_review(report):
    """Concise plain text for both the terminal and Studio."""
    lines = ["发布前检查  " + (f"{report['id']}  {report['version']}" if report["id"] else "项目")]
    lines.append("  ·  ".join(f"{label} {report['counts'][key]}" for key, label in _LEVELS.items()))
    lines.extend(f"{_LEVELS[item['level']]}  {item['message']}" for item in report["issues"])
    if report["checks"]["archive"] == "pass":
        lines.append("已核对发行包清单、资源及入口摘要，未比对源码编译结果。")
    lines.append("仅做静态检查，未编译、运行插件、试装或进游戏。投稿时请只选实测过的渠道。")
    return "\n".join(lines)
