"""Read-only local plugin diagnostics. Does not load DLLs or attach to a game process."""
import json
import os
import re
import stat
import time
from collections import deque
from functools import lru_cache
from pathlib import Path

from .project import plain, require


_MAX_BYTES = 512 * 1024
_MAX_LINE = 8192
_LEVEL = {"info": 0, "unknown": 0, "warn": 1, "error": 2}
_STAMP = re.compile(r"^\[([0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3})\] ")
_VERSION = r"[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}"
_RUNTIME = {
    "unknown": "未见激活记录", "activated": "曾激活", "failed": "加载或初始化失败",
    "pending": "等待重启", "unloaded": "已热卸载", "ended": "宿主已结束",
}
_DISK = {
    "missing": "未安装", "manual": "手动安装", "workshop": "工坊管理",
    "sdk": "SDK 部署", "recovery": "待恢复", "unchecked": "未指定游戏目录",
    "unavailable": "磁盘状态暂不可用，请检查游戏目录和安装记录",
    "unknown": "安装来源待核实",
}
_INTEGRITY = {
    "present": "入口存在，未校验哈希", "missing": "入口缺失", "invalid": "清单或安装记录异常",
    "offline": "工坊已移出入口", "pending": "恢复尚未完成", "unknown": "入口状态待核实",
}
_OMISSIONS = {"tail": "首次条数限制", "burst": "增量条数限制", "history": "显示历史上限",
              "oversized": "行长超限", "bytes": "读取字节上限"}
_SHARING = "诊断仅做部分隐藏，分享前请检查内容。"
_SOURCES = {
    "missing": "尚无文件", "busy": "暂时无法读取", "ready": "已读取",
    "limited": "只读末尾 512 KiB", "unset": "未指定",
}


def _local(path):
    path = Path(path)
    require(not str(path).startswith(("\\\\", "//")) and ":" not in str(path)[len(path.drive):],
            "请使用本机普通路径")
    return Path(os.path.abspath(path))


def _ordinary(path):
    for parent in reversed(path.parents):
        plain(parent)
    info = plain(path)
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, "请选择普通文件，不支持硬链接")
    return info


def _plugin_id(target):
    """Keep diagnostics available while unrelated manifest fields are being edited."""
    from .deploy import _check_id, read_restore_id
    path = _local(target)
    if path.is_dir():
        return read_restore_id(path)
    pid = str(target)
    _check_id(pid)
    return pid


def _logs(game, log, player_log):
    if log or player_log:
        return {"lifecycle": _local(log) if log else None, "unity": _local(player_log) if player_log else None}
    require(game, "请指定 --game 或使用 --log、--player-log 分析本机日志")
    from .deploy import EXES
    games = [Path(exe).stem for exe in EXES if (game / exe).is_file()]
    # Never choose a different installation just because its file is newer.
    if len(games) != 1 or not os.environ.get("USERPROFILE"):
        return {"lifecycle": None, "unity": None}
    root = _local(os.environ["USERPROFILE"]) / "AppData/LocalLow/feimo" / games[0]
    return {"lifecycle": root / "xingshu_runtime_lifecycle.log", "unity": root / "Player.log"}


def _stamp(path, *, entries=False):
    try:
        info = plain(path)
    except FileNotFoundError:
        return None
    stamp = info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns
    if entries and stat.S_ISDIR(info.st_mode):
        # A DLL or legacy flag can appear in the same filesystem tick as its
        # directory. Observe just the two host locations, without reading DLLs.
        return stamp, frozenset((p.name, _stamp(p)) for p in path.iterdir()
                                if p.name.lower().endswith((".dll", ".dll.disabled")))
    return stamp


@lru_cache(maxsize=8)
def _read_installation(game, pid, signature, period):
    # Cache only the console summary, never a deployment check or a caller-owned dict.
    # Receipt validation may read many files. A bad receipt should not stop live logs.
    from .deploy import deployment_status
    try:
        status = deployment_status(game, pid)
    except (OSError, ValueError, RecursionError):
        return "unavailable", None, None, "unknown"
    version = status["version"]
    return (status["state"], version if re.fullmatch(_VERSION, version or "") else None,
            status["disabled"], status["integrity"])


def _disk_status(game, pid):
    from .deploy import DISABLED, OWNER, WORKSHOP, _layout
    try:
        target, state = _layout(game, pid)
        mods = game / ".xingshu-mods"
        # Notice folder swaps, updated manifests, flags and journal transitions on the next poll.
        # In-place edits to unrelated receipts are picked up within 15 seconds.
        signature = (_stamp(target, entries=True), _stamp(target / "hotpatches", entries=True))
        signature += tuple(_stamp(path) for path in (
            target / "plugin.json", target / "mod.json",
            target / DISABLED, target / OWNER,
            *(target / name for name in WORKSHOP), state / "pending",
            target.parent / ".xingshu-transactions" / pid,
            mods / "workshop-receipts", mods / "workshop-plugin-recovery.json",
        ))
        mode, version, disabled, integrity = _read_installation(game, pid, signature, int(time.monotonic() // 15))
    except (OSError, ValueError, RecursionError):
        mode, version, disabled, integrity = "unavailable", None, None, "unknown"
    return {"state": mode, "version": version, "disabled": disabled, "integrity": integrity}


class _Reader:
    """Bound the initial scan and every poll. Reopen so Unity can rotate its files."""
    def __init__(self, path):
        self.path = path
        self.identity = None
        self.pos = 0
        self.anchor = self.partial = b""
        self.discard = None
        self.status = "unset"

    def read(self, follow):
        self.skipped_bytes = self.oversized = 0
        if self.path is None:
            return False, []
        try:
            for attempt in range(2):
                # The engine may rotate between lstat and open. Revalidate every
                # component on retry. Links and invalid inputs still fail closed.
                info = _ordinary(self.path)
                with self.path.open("rb") as stream:
                    current = os.fstat(stream.fileno())
                    if not os.path.samestat(info, current):
                        continue
                    require(stat.S_ISREG(current.st_mode) and current.st_nlink == 1, "请选择普通日志文件")
                    size = current.st_size
                    identity = current.st_dev, current.st_ino
                    reset = self.identity != identity or size < self.pos
                    if not reset and self.anchor:
                        stream.seek(self.pos - len(self.anchor))
                        reset = stream.read(len(self.anchor)) != self.anchor
                    start = 0 if reset else self.pos
                    skipped = max(0, size - start - _MAX_BYTES)
                    boundary = True
                    if skipped:
                        start += skipped
                        stream.seek(start - 1)
                        boundary = stream.read(1) == b"\n"
                    stream.seek(start)
                    raw = stream.read(size - start)
                    if len(raw) == size - start:
                        break
            else:
                self.status = "busy"
                return False, []
        except FileNotFoundError:
            self.identity = None
            self.status = "missing"
            return True, []
        except OSError:
            self.status = "busy"
            return False, []
        prefix = b"" if reset else self.partial
        if skipped:
            self.skipped_bytes = skipped + len(prefix)
            prefix = b""
        self.pos = start + len(raw)
        self.anchor = ((b"" if reset or skipped else self.anchor) + raw)[-64:]
        self.identity = identity
        if reset or skipped or self.status != "limited":
            self.status = "limited" if skipped else "ready"
        lines = (prefix + raw).split(b"\n")
        discard = None if reset or skipped else self.discard
        if not boundary:
            discard = "clipped"
        self.discard = discard if follow and len(lines) == 1 else None
        if discard:
            # A clipped record may span several polls. Drop through its newline
            # without fabricating a second oversized message in the next poll.
            if discard == "clipped":
                self.skipped_bytes += len(lines[0]) + int(len(lines) > 1)
            lines[0] = b""
        if follow:
            self.partial = lines.pop()[:_MAX_LINE + 1]
        self.oversized = sum(1 for line in lines if len(line) > _MAX_LINE)
        return reset or bool(skipped), (line.rstrip(b"\r").decode("utf-8-sig", "replace")
                                        for line in lines if 0 < len(line) <= _MAX_LINE)


def _message(raw):
    # A plugin controls arbitrary free text. Treat logs as local diagnostics, not safe-to-share telemetry.
    text = "".join(c for c in raw if c.isprintable())
    if re.search(r"(?i)(?:password|passwd|secret|token|(?:api|access)[_-]?key|cookie|authorization|bearer|"
                 r"session[_-]?id|[a-z]:[\\/]|\\\\|(?:^|[\s=:('\"<>])/|://|@|"
                 r"(?:(?:user|player|open|union|game|account|玩家|用户|游戏)[ _-]?(?:id|uid|编号|名)|"
                 r"user(?:name)?|uid|pid|account|qq号?|auth|session|pwd|账户|帐号)\s*['\"]?\s*[:=：]|"
                 r"密码|令牌|账号|手机号|验证码|昵称|[0-9a-f]{24,})", text):
        return "（已隐藏可能含身份、路径或凭据的消息）"
    text = re.sub(r"[0-9]{6,}", "（数字已隐藏）", text)
    return text if len(text) <= 360 else text[:359] + "…"


_DIAGNOSTIC = re.compile(r"\[plugin=([^]\s]+) version=([^]\s]+) event=(activated|unloaded|pending|failed|callback|warning)\] (.*)")
_LOG_VERSION = re.compile(r"\[version=(" + _VERSION + r"|\?)\] ")
_LEGACY_LOADED = re.compile(r"外部插件已激活: ([^ ()]+) \(([^,()]+), asm=([^()\r\n]+)\)")
_LEGACY_ASM = re.compile(r"(?:外部 DLL 加载失败 \(|外部插件初始化异常 \(asm=)([^()\s]+)\): (.*)")
_LEGACY_PENDING = re.compile(r"检测到同名程序集更新，已标记待重启: ([^ ]+) -> (" + _VERSION + r")")
_SDK_SUFFIX = re.compile(r"\.v[0-9]{1,5}_[0-9]{1,5}_[0-9]{1,5}$")
# Keep the operation when a path or other sensitive detail must be hidden.
_PHASES = {"读取 DLL 失败", "初始化异常", "程序集加载失败", "扫描插件入口失败", "插件资源或安装确认失败", "候选插件加载异常",
           "开始插件更新失败", "待激活入口校验失败", "延后插件更新失败", "插件恢复失败", "已撤回未完成或入口损坏的插件更新",
           "插件部分类型无法加载，已取消激活", "部分插件类型无法加载", "读取停用状态失败", "静态入口异常",
           "RoundStarted", "SkillUsed", "ActionActorChanged", "MapEventTriggered", "Shutdown"}


def _diagnostic_text(raw):
    phase, _, detail = raw.partition("：")
    return phase + "：" + _message(detail) if phase in _PHASES else _message(raw)


class _Session:
    """Only explicit host records change the last observed activation state."""
    def __init__(self, pid):
        self.pid = pid
        self.reset()

    def reset(self):
        self.runtime = {"state": "unknown", "time": None, "version": None}
        self.assembly = None
        self.other_assemblies = set()

    def parse(self, line, source):
        time_match = _STAMP.match(line)
        stamp = time_match[1] if time_match else None
        text = line[time_match.end():] if time_match else line

        def event(level, message, kind="message", version=None):
            if kind in ("activated", "failed", "pending", "unloaded", "ended"):
                self.runtime = {"state": kind, "version": version, "time": stamp}
                if kind in ("unloaded", "ended"):
                    self.assembly = None
            return {"source": source, "kind": kind, "time": stamp, "level": level,
                    "version": version, "message": message}

        def plugin_log(level, raw):
            tag = _LOG_VERSION.match(raw)
            version = tag[1] if tag and tag[1] != "?" else None
            return event(level, _message(raw[tag.end():] if tag else raw), version=version)

        if source == "unity":
            if text.startswith("[XingShu Engine] Event handler error ("):
                return "host"
            prefix = f"[XingShu Plugin:{self.pid}] "
            if text.startswith(prefix):
                raw = text[len(prefix):]
                for tag, level in (("[WARN] ", "warn"), ("[ERROR] ", "error")):
                    if raw.startswith(tag):
                        return plugin_log(level, raw[len(tag):])
                # Older hosts used identical text for warnings and errors.
                return plugin_log("unknown", raw)
            return None

        if not stamp:
            return None
        if text.startswith("[XingShuRuntimeHost.Initialize] 规范运行时核心初始化完成"):
            self.reset()
            return "start"
        if text.startswith(("[XingShuRuntimeHost.Shutdown] ", "[XingShuRuntimeHost.OnApplicationQuit] ",
                            "[XingShuRuntimeHost.OnDestroy] ")):
            if self.runtime["state"] not in ("unknown", "ended"):
                return event("info", "宿主已结束", "ended")
            return None
        prefix = f"[Plugin:{self.pid}] "
        if text.startswith(prefix):
            return plugin_log("info", text[len(prefix):])
        if not text.startswith("[XingShuPluginEngine] "):
            return None
        text = text.removeprefix("[XingShuPluginEngine] ")
        if match := _DIAGNOSTIC.fullmatch(text):
            pid, version, kind, message = match.groups()
            if pid == "?":
                return "host"
            if pid != self.pid:
                return None
            if kind == "activated":
                self.assembly = None
            level = {"failed": "error", "callback": "error", "pending": "warn", "warning": "warn"}.get(kind, "info")
            return event(level, _diagnostic_text(message), kind, version if re.fullmatch(_VERSION, version) else None)
        if match := _LEGACY_LOADED.fullmatch(text):
            pid, version, assembly = match.groups()
            if pid != self.pid:
                # Bound the legacy disambiguation table. If it fills, prefer
                # leaving old assembly-only errors unassigned to guessing an ID.
                if self.other_assemblies is not None:
                    self.other_assemblies.add(assembly)
                    if len(self.other_assemblies) > 128:
                        self.other_assemblies = None
                if self.assembly == assembly or self.other_assemblies is None:
                    self.assembly = None
                return None
            unique = self.other_assemblies is not None and assembly not in self.other_assemblies
            self.assembly = assembly if unique else None
            return event("info", "外部插件已激活", "activated", version if re.fullmatch(_VERSION, version) else None)

        # Older engines wrote assembly names instead of IDs. A suffix-shaped
        # ID alone is ambiguous. Only an explicit prior activation binds it.
        if match := _LEGACY_PENDING.fullmatch(text):
            if match[1] != self.assembly:
                return "host"
            return event("warn", "同名程序集有更新，需重启游戏", "pending", match[2])
        if match := _LEGACY_ASM.fullmatch(text):
            if match[1] != self.assembly:
                return "host"
            version = None
            suffix = _SDK_SUFFIX.search(match[1])
            if suffix and match[1][:suffix.start()] == self.pid:
                version = suffix[0][2:].replace("_", ".")
            reason = "DLL 加载失败" if text.startswith("外部 DLL") else "初始化异常"
            return event("error", reason + " " + _message(match[2]), "failed", version)
        if text.startswith(("外部插件初始化异常 (", "静态 Install 入口调用异常 (")):
            return "host"
        if text.startswith("已热卸载外部插件: "):
            parts = text.removeprefix("已热卸载外部插件: ").replace("\\", "/").rstrip("/").split("/")
            if parts[-1] == self.pid or (len(parts) > 1 and parts[-2] == self.pid and parts[-1].endswith(".dll")):
                return event("info", "已热卸载外部插件", "unloaded")
        return None


class _Console:
    def __init__(self, target, game, log, player_log, level, tail):
        require(type(tail) is int and 0 <= tail <= 500, "--tail 请填 0 到 500")
        require(level in _LEVEL and level != "unknown", "日志级别应为 info、warn 或 error")
        self.pid = _plugin_id(target)
        self.game = _local(game) if game else None
        self.level, self.tail = level, tail
        self.session = _Session(self.pid)
        self.logs = {key: _Reader(path) for key, path in _logs(self.game, log, player_log).items()}
        self.history = {name: deque(maxlen=tail) for name in self.logs}
        self.omitted = {name: {} for name in self.logs}
        self.host = {name: 0 for name in self.logs}

    def _clear(self, source):
        self.history[source].clear()
        self.omitted[source].clear()
        self.host[source] = 0

    def _drop(self, source, reason, count):
        if count:
            stats = self.omitted[source]
            stats[reason] = stats.get(reason, 0) + count

    def poll(self, follow=False, initial=True, *, keep_history=False):
        disk = _disk_status(self.game, self.pid) if self.game else {
            "state": "unchecked", "version": None, "disabled": None, "integrity": "unknown",
        }
        events = []
        for source, reader in self.logs.items():
            reset, lines = reader.read(follow)
            if source == "lifecycle" and reset:
                self.session.reset()
            if reset or not keep_history:
                self._clear(source)
            recent = deque(maxlen=self.tail if initial else 500)
            matched = 0
            for line in lines:
                item = self.session.parse(line, source)
                if item == "start":
                    if keep_history:
                        # Keep only this host session in Studio. The CLI can
                        # still be used to inspect historical log snapshots.
                        for name in self.logs:
                            self._clear(name)
                        # Do not finish an old, unterminated Player.log line
                        # with bytes from the next host session.
                        unity = self.logs["unity"]
                        if unity.partial:
                            unity.partial = b""
                            unity.discard = "previous-session"
                        recent.clear()
                        matched = 0
                    continue
                if item == "host":
                    self.host[source] += 1
                elif item and _LEVEL[item["level"]] >= _LEVEL[self.level]:
                    recent.append(item)
                    matched += 1
            self._drop(source, "tail" if initial else "burst", matched - len(recent))
            self._drop(source, "bytes", reader.skipped_bytes)
            self._drop(source, "oversized", reader.oversized)
            if keep_history:
                history = self.history[source]
                self._drop(source, "history", max(0, len(history) + len(recent) - self.tail))
                history.extend(recent)
                events.extend(item.copy() for item in history)
            else:
                events.extend(recent)
        return {"id": self.pid, "installed": disk, "runtime": self.session.runtime.copy(),
                "sources": {name: reader.status for name, reader in self.logs.items()}, "events": events,
                "omitted": {name: item.copy() for name, item in self.omitted.items()},
                "unassigned": self.host.copy(), "sharing": _SHARING}


class ConsoleFollow:
    """One Studio selection. Keep the stream position and bounded history per source."""
    def __init__(self, target, *, game=None, log=None, player_log=None, level="info", tail=100):
        self._console = _Console(target, game, log, player_log, level, tail)
        self._initial = True

    def poll(self):
        report = self._console.poll(True, self._initial, keep_history=True)
        self._initial = False
        return report


def console_snapshot(target, *, game=None, log=None, player_log=None, level="info", tail=50):
    return _Console(target, game, log, player_log, level, tail).poll()


def format_snapshot(report):
    disk, last = report["installed"], report["runtime"]
    version = disk["version"] or ""
    lines = [f"{report['id']}  {_DISK[disk['state']]} {version}" + ("（磁盘已停用）" if disk["disabled"] else ""),
             f"最近日志  {_RUNTIME[last['state']]} {last['version'] or ''} {last['time'] or ''}（不代表当前进程）"]
    if disk["state"] not in ("unchecked", "unavailable", "missing"):
        lines.insert(1, _INTEGRITY[disk["integrity"]])
    if version and last["version"] and version != last["version"]:
        lines.append("磁盘版本与日志版本不同，请核对游戏目录和最近启动记录。")
    lines.append("  ·  ".join(name + " " + _SOURCES[value] for name, value in report["sources"].items()))
    if not any(value in ("ready", "limited") for value in report["sources"].values()):
        lines.append("找不到可读日志。可用 --log 或 --player-log 指定文件。")
    elif report["sources"]["lifecycle"] not in ("ready", "limited"):
        lines.append("查看激活记录和 LogInfo 需提供 xingshu_runtime_lifecycle.log。")
    for source, stats in report["omitted"].items():
        if stats:
            detail = "，".join(f"{_OMISSIONS[key]} {num} {'字节' if key == 'bytes' else '条'}"
                               for key, num in stats.items())
            lines.append(f"{source} 已省略 · {detail}")
        count = report["unassigned"][source]
        if count:
            lines.append(f"{source} 宿主级记录 {count} 条，无法确认所属插件，未计入该插件。")
    lines.append(report["sharing"])
    for item in report["events"]:
        lines.append(f"{item['time'] or '-'} [{item['source']}/{item['level']}] "
                     f"{item['version'] or ''} {item['message']}")
    return "\n".join(lines)


def add_console_parser(subparsers):
    parser = subparsers.add_parser("console", allow_abbrev=False, help="只读查看插件安装状态与最近运行日志")
    parser.add_argument("target", help="项目目录或完整插件 ID")
    parser.add_argument("--game", type=Path, help="包含游戏 exe 和 xingshu/plugins 的目录")
    parser.add_argument("--log", type=Path, help="指定 xingshu_runtime_lifecycle.log")
    parser.add_argument("--player-log", type=Path, help="指定 Unity Player.log")
    parser.add_argument("--level", choices=("info", "warn", "error"), default="info", help="最低等级")
    parser.add_argument("--tail", type=int, default=50, help="各日志最近 N 条匹配记录（0 到 500）")
    parser.add_argument("--follow", action="store_true", help="持续查看新增日志，Ctrl+C 结束")
    parser.add_argument("--json", action="store_true", help="以 JSON 输出，跟随时每次更新一行")


def run_console(args):
    console = _Console(args.target, args.game, args.log, args.player_log, args.level, args.tail)
    previous = None
    try:
        while True:
            report = console.poll(args.follow, previous is None)
            state = {k: report[k] for k in ("installed", "runtime", "sources")}
            if (report["events"] or previous != state or any(report["omitted"].values())
                    or any(report["unassigned"].values())):
                print(json.dumps(report, ensure_ascii=False) if args.json else format_snapshot(report), flush=True)
            if not args.follow:
                return
            previous = state
            time.sleep(1)
    except KeyboardInterrupt:
        return
