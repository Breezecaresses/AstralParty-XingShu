"""Authoring, project identity and synchronization of XingShu visual projects."""
from codecs import BOM_UTF8
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import stat
import tempfile

from .project import manifest, plain, require, segment, sha, source_files
from .visual_code import generate, validate
from .visual_store import LOCK, MARKER, IDENTITY, commit, read as _read, snapshot as _snapshot


HEADER = "// XingShu Designer v1 · "
EXTENSIONS = """// 自定义逻辑请写在这里。可视化编辑器不会覆盖本文件。
public sealed partial class Plugin
{
    partial void OnBeforeSettings()
    {
        // 如需迁移旧配置，请在此使用 context.Config，早于控件读取设置。
    }

    partial void OnReady()
    {
        // 初始化完成。可以使用 context.LogInfo(Name);
    }

    partial void OnStopping()
    {
        // 释放你自己的订阅与资源。请兼容只完成部分初始化的情况。
    }
}
"""


def suggest_id(author, name):
    """Provide a stable, valid suggestion even for names with no ASCII letters."""
    def token(text, fallback):
        ascii_part = re.sub("[^a-z0-9]+", "-", text.lower()).strip("-")[:18].rstrip("-")
        return ascii_part if ascii_part and ascii_part[0].isalpha() else fallback

    digest = sha((author.strip() + "\n" + name.strip()).encode())[:8]
    return f"org.{token(author, 'creator')}.{token(name, 'plugin')}-{digest}"


def starter(*, quick=True, banner=True, badge=False, settings=False, events=True, hint=False):
    controls, rules = [], []
    display = banner or badge or hint
    # Assign distinct responsibilities when the user requests both surfaces.
    split = quick and settings and display and events
    switch = "reminder" if quick else ("enabled" if settings else "")
    title = ("横幅和徽章" if badge and banner else "角色徽章" if badge else "房间横幅" if banner else "")
    if hint:
        title = "局内提示" if title else "怪物提示"
    if events and not split:
        title = (title + "与" if title else "") + "回合日志"
    if quick:
        controls.append(dict(kind="quick", key="reminder", text=title or "示例快捷开关", default=True))
    if settings:
        controls.append(dict(kind="label", text="插件设置"))
        if not quick or split:
            controls.append(dict(kind="toggle", key="enabled",
                                 text="记录回合日志" if split else title or "示例开关", default=True))
        controls.extend([dict(kind="slider", key="amount", text="示例数值", min=0, max=100, default=60),
                         dict(kind="button", text="恢复默认设置")])
    if banner:
        controls.append(dict(kind="banner", text="出发前记得确认地图", scene="RoomWait", when=switch))
    if badge:
        controls.append(dict(kind="badge", text="队员", scene="HeroSelect", when=switch))
    if hint:
        controls.append(dict(kind="hint", text="留意反击", tone="gold", when=switch))
    if events:
        rules.append(dict(event="round", op="any", value=1, when="enabled" if split else switch,
                          action="info", target="", text="回合 {round}"))
    design = dict(schema=1, controls=controls, rules=rules)
    validate(design)
    return design


def preview_step(design, event, value, switches):
    """Apply one sample event locally, without running plugin code or touching stored preferences."""
    validate(design)
    require(event in ("round", "skill", "turn"), "请选择要模拟的事件")
    require(type(value) is int and 0 <= value <= 2147483647, "请输入 0 到 2147483647 的整数")
    live = {c["key"]: switches.get(c["key"], c["default"]) for c in design["controls"]
            if c["kind"] in ("quick", "toggle")}
    hits = []
    for index, rule in enumerate(design["rules"], 1):
        if rule["event"] != event or (rule["when"] and not live[rule["when"]]):
            continue
        n = rule["value"]
        if not {"any": True, "eq": value == n, "lte": value <= n, "gte": value >= n,
                 "every": n > 0 and value > 0 and value % n == 0}[rule["op"]]:
            continue
        action, key = rule["action"], rule["target"]
        if action in ("info", "warn"):
            result = ("警告" if action == "warn" else "日志") + "  " + rule["text"].replace(
                "{" + event + "}", str(value))
        else:
            previous = live[key]
            live[key] = not previous if action == "toggle" else action == "on"
            result = key + ("  已开启" if live[key] else "  已关闭")
            if previous == live[key]:
                result += "（状态未变化）"
        hits.append(f"规则 {index}  ·  {result}")
    return live, hits


def _json(obj):
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode()


def metadata(pid, name, author, description, version, platforms):
    for text, label, limit in ((name, "名称", 80), (author, "作者", 40), (description, "简介", 600)):
        require(len(text.encode("utf-16-le")) // 2 <= limit, f"{label}超过投稿长度限制 {limit}")
    return manifest(_json(dict(id=pid, name=name, author=author, description=description,
                               version=version, category="扩展插件", apiVersion=1, platforms=platforms)))


def _folder(path):
    path = Path(path).absolute()
    for folder in (*reversed(path.parents), path):
        require(stat.S_ISDIR(plain(folder).st_mode), "请选择普通项目目录")
    return path


def _outside_game(path, game):
    from .deploy import EXES
    base = path.parent.resolve(strict=True)
    require(not (base.name.casefold() == "xingshu" and path.name.casefold() == "plugins"),
            "请将开发目录放在游戏目录之外")
    for folder in (base, *base.parents):
        installed = folder.name.casefold() == "plugins" and folder.parent.name.casefold() == "xingshu"
        require(not installed and not any((folder / exe).is_file() for exe in EXES),
                "请将开发目录放在游戏目录之外")
    if game:
        require(not base.is_relative_to(_folder(game).resolve()), "开发目录应在游戏目录之外")


def _check_conflicts(parent, pid, game):
    for folder in parent.iterdir():
        if folder.name.casefold() == pid or re.fullmatch(
                re.escape(pid) + r"(?:\.v[0-9]+_[0-9]+_[0-9]+)?\.dll", folder.name, re.I):
            raise ValueError(f"{folder.name} 与项目 ID 冲突，请更换 ID")
        try:
            if not stat.S_ISDIR(plain(folder).st_mode):
                continue
            row = json.loads(_read(folder / "plugin.json", 16384, allow_shared=True).decode("utf-8-sig"))
        except (OSError, ValueError, RecursionError):
            continue  # Unrelated siblings may be inaccessible or not SDK projects.
        if isinstance(row, dict) and any(k.casefold() == "id" and str(v).casefold() == pid
                                         for k, v in row.items()):
            raise ValueError(f"同一 ID 已被 {folder.name} 使用。更新旧项目请直接打开原目录。")
    if game:
        from .deploy import _check_candidates
        plugins = _folder(game) / "xingshu/plugins"
        if plugins.is_dir():
            target = _folder(plugins) / pid
            require(not os.path.lexists(target), f"{pid} 与游戏内插件 ID 冲突")
            try:
                _check_candidates(target, pid)
            except ValueError as exc:
                raise ValueError(f"所选游戏目录存在插件冲突或无法核对。{exc}") from exc


def source(design):
    code = generate(design).replace("\r\n", "\n").rstrip() + "\n"
    return (HEADER + sha(code.encode()) + "\n" + code).encode()


def create(path, meta, design, *, game=None):
    """Create in a sibling temporary directory. Never populate an existing project."""
    path = Path(path).absolute()
    segment(path.name)
    parent = _folder(path.parent)
    require(not os.path.lexists(path), "目标目录已存在，请换一个新目录名")
    require(not any((folder / "plugin.json").exists() for folder in path.parents),
            "请勿在现有插件项目中嵌套新项目")
    meta = manifest(_json(meta))
    code = source(design)
    _outside_game(path, game)
    files = {
        "plugin.json": _json(meta), "Plugin.cs": code, "design.json": _json(design),
        MARKER: IDENTITY,
        "src/Extensions.cs": EXTENSIONS.encode(),
        ".gitignore": (b"/dist/\n/references/\n/bin/\n/obj/\n/XingShu.Plugin.csproj\n"
                       b"/fixtures/\n*.rep\nxingshu-analysis-*.json\n/.xingshu-design-saving/\n"),
        "README.md": ("# 星枢可视化插件\n\n在 SDK 根目录运行 python tools/xingshu_sdk.py studio，"
                      "选择本目录，再点击「可视化设计」。设计保存在 design.json，保存时同步生成 Plugin.cs。\n\n"
                      "在 plugin.json 维护署名、版本和目标平台，发布后请保持 ID 不变。"
                      "自定义代码写入 src/Extensions.cs，不要手改 Plugin.cs。"
                      "请将 .xingshu-designer 和设计文件一起提交。迁移旧配置请使用 OnBeforeSettings。"
                       "手动修改设计文件或误删 Plugin.cs 后请使用 design 项目目录 --write 同步源码。\n\n"
                      "使用「开发环境」检查本机依赖。匹配本机游戏和星枢宿主后，内置设置页控件无需手配引用。"
                      "怪物提示需游戏类型引用，自定义配色需 Unity 引用。可用「发布前检查」查看建议。"
                      "离线试跑会执行插件，请仅运行可信代码。"
                      "回放和战报放入 fixtures/，请勿放进 assets/ 或随插件发布。\n").encode(),
    }
    with tempfile.TemporaryDirectory(dir=parent, prefix=".xingshu-new-") as tmp:
        stage = Path(tmp) / "project"
        stage.mkdir()
        (stage / "src").mkdir()
        for name, data in files.items():
            (stage / name).write_bytes(data)
        # Serialize only the final sibling ID scan and publish, even across Studio processes.
        lock = parent / (".xingshu-create-" + sha(meta["id"].encode())[:24])
        try:
            lock.mkdir()
        except FileExistsError as exc:
            raise ValueError(f"同一 ID 正在创建。若上次中断，请确认无其他创建任务后检查 {lock.name}。") from exc
        try:
            _check_conflicts(parent, meta["id"], game)
            require(not os.path.lexists(path), "目标目录已存在，未覆盖")
            stage.rename(path)
        finally:
            lock.rmdir()
    return path


def _pairs(items):
    result = {}
    for key, value in items:
        require(key not in result, "design.json 中有重复字段")
        result[key] = value
    return result


def _normalized(raw):
    return raw.removeprefix(BOM_UTF8).replace(b"\r\n", b"\n")


@dataclass(frozen=True)
class Document:
    folder: Path
    meta: dict
    design: dict
    original: tuple

    @property
    def current(self):
        return self.original[2] is not None and _normalized(self.original[2]) == source(self.design)

    def save(self, design):
        """Keep handwritten extensions intact. An absent entry can be restored explicitly."""
        code = source(design)
        root = _folder(self.folder)
        if self.original[2] is not None:
            header, _, body = _normalized(self.original[2]).partition(b"\n")
            require(header == (HEADER + sha(body)).encode(),
                    "Plugin.cs 已被手动修改或不属于设计器。请先备份，移出手改的生成文件，"
                    "将自定义逻辑放入 src/Extensions.cs 后再生成。")
        else:
            require(_recognized(root), "缺少可视化项目身份标记，请先从版本库恢复项目。")
        _check_extra_entries(root, source_files(root))
        saved = commit(root, self.original, _json(design), code)
        return Document(root, self.meta, design, saved)


def load(path):
    folder = _folder(path)
    if not (folder / "design.json").is_file():
        if _recognized(folder):
            raise ValueError("缺少 design.json，请从备份或版本库恢复设计文件。")
        raise ValueError("这是普通源码项目。请用「新建项目」创建可视化项目，已有代码不会被覆盖。")
    raw = _snapshot(folder)
    meta = manifest(raw[0])
    try:
        design = json.loads(raw[1].decode("utf-8-sig"), object_pairs_hook=_pairs)
    except (ValueError, RecursionError) as exc:
        raise ValueError(f"design.json 格式无效。{exc}") from exc
    validate(design)
    return Document(folder, meta, design, raw)


def _has_header(path):
    if not stat.S_ISREG(plain(path).st_mode):
        return False
    with path.open("rb") as stream:
        return any(line.startswith(HEADER.encode()) for line in
                   stream.read(65536).removeprefix(BOM_UTF8).splitlines())


def _recognized(path, sources=()):
    if os.path.lexists(path / MARKER):
        return True
    # Pre-marker projects can have a copyright notice, renamed code, or a
    # deleted entry. Do not claim ordinary projects just for having design.json.
    entry = path / "Plugin.cs"
    if entry.is_file() and _has_header(entry):
        return True
    if not (path / "design.json").is_file():
        return False
    if any(item != entry and _has_header(item) for item in sources):
        return True
    try:
        return (b"/.xingshu-design-saving/" in _read(path / ".gitignore", 65536)
                and (path / "src/Extensions.cs").is_file())
    except (OSError, ValueError):
        return False


def _check_extra_entries(path, sources):
    for item in sources:
        if item != path / "Plugin.cs" and _has_header(item):
            raise ValueError(f"发现副本或改名的生成文件 {item.relative_to(path)}，请核对后仅保留根目录的 Plugin.cs。")


def check_sync(path, sources=None):
    """Before checking, running or publishing, verify visual identity independently of file names."""
    require(not os.path.lexists(path / LOCK), f"设计正在保存或上次写入中断。请先核对 {LOCK} 备份。")
    if sources is None:
        sources = list(source_files(path))
    if not _recognized(path, sources):
        return
    document = load(path)
    require(document.original[2] is not None and path / "Plugin.cs" in sources,
            "缺少 Plugin.cs。若文件已改名请先还原，误删可用 design 项目目录 --write 恢复。")
    _check_extra_entries(path, sources)
    require(document.current, "设计与生成源码不一致。请先备份自定义改动，再运行 design 项目目录 --write。")
