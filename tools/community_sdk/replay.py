"""Read local Astral Party .rep files and XingShu analysis exports without running the game.

Emit only the three events raised by MonsterCooldownRuntime. The SDK's long
actor argument represents any acting entity, including monsters. Never use a
roster position, target, card number or display text in place of that argument.
"""
from collections import Counter
import json
import math
import os
from pathlib import Path
import stat
import struct

from .project import DEVICE, MIB

_LIMITS = {".rep": 32 * MIB, ".json": 16 * MIB}
MAX_STEPS = 100_000
MAX_EVENTS = 20_000
MAX_ACTORS = 1024
_INT_MAX = 2**31 - 1


class ReplayError(ValueError):
    """Diagnostics shared by text and JSON consumers. Never include a filename or report value."""
    def __init__(self, code, hint):
        self.code = code
        self.hint = hint
        super().__init__(hint)


def require(ok, hint, code="replay_invalid"):
    if not ok:
        raise ReplayError(code, hint)


def _number(value, name, code="replay_invalid"):
    require(type(value) is int and 0 <= value <= _INT_MAX, f"{name} 必须是非负 32 位整数", code)
    return value


def _mode(mode_id):
    # PC 3.3.0-r232 MapModeType includes CampaignPvp (5) and PracticePvp (8).
    if mode_id in (4, 6, 9, 10, 12, 13):
        return "PVE"
    if mode_id in (1, 3, 5, 7, 8, 11):
        return "PVP"
    return "unknown"


class _Timeline:
    def __init__(self):
        self.events = []
        self.aliases = {}
        self.rounds = set()
        self.initialized = set()
        self.skipped_actor = Counter()
        self.skipped_skill = Counter()
        self.steps = 0
        self.mode = 0

    def add(self, index, kind, turn, actor=None, skill=None, *, raw=False):
        _number(turn, "轮次")
        alias = 0
        if kind != "RoundStarted":
            # Raw fixed-width zero is observable in the live event bus. Analysis
            # JSON uses empty/"0" identifiers and skill 0 as absence markers.
            if actor is None or (not raw and actor in ("", "0")):
                self.skipped_actor[turn] += 1
                return
            require((type(actor) is int and -(2**63) <= actor < 2**63) or
                    (isinstance(actor, str) and len(actor) <= 128 and actor.strip() == actor),
                    f"第 {index + 1} 步行动者标识格式不正确")
            if kind == "SkillUsed":
                if skill is None or (_number(skill, "技能编号") == 0 and not raw):
                    self.skipped_skill[turn] += 1
                    return
            if actor != 0:
                key = str(actor)
                alias = self.aliases.setdefault(key, len(self.aliases) + 1)
                require(alias <= MAX_ACTORS, f"不同参与者超过 {MAX_ACTORS} 个")
                if key.startswith("-") and key[1:].isascii() and key[1:].isdigit():
                    alias = -alias
        require(len(self.events) < MAX_EVENTS, f"回放事件超过 {MAX_EVENTS} 个")
        self.events.append(dict(type=kind, round=turn, actor=alias, skill=skill or 0, index=index))

    def result(self, fmt, start, end):
        # Assign aliases before filtering so a single-round rerun keeps the
        # same identities. The order and offsets refer to the unfiltered file.
        events = [event for event in self.events if start <= event["round"] <= end]
        selected = {turn for turn in self.rounds if start <= turn <= end}
        skipped = dict(missingActor=sum(self.skipped_actor[r] for r in selected),
                       missingSkill=sum(self.skipped_skill[r] for r in selected))
        total = dict(missingActor=sum(self.skipped_actor.values()), missingSkill=sum(self.skipped_skill.values()))
        require(not self.rounds or selected, "所选轮次不在现有回放记录中，请检查起止轮次。", "replay_range_empty")
        missing = []
        if skipped["missingActor"]:
            missing.append(f"跳过 {skipped['missingActor']} 个缺少行动者的事件。")
        if skipped["missingSkill"]:
            missing.append(f"跳过 {skipped['missingSkill']} 个缺少技能编号的技能事件。")
        if not events and missing:
            raise ReplayError("replay_missing_fields", "所选轮次缺少必要字段，无法派发回调。" + "".join(missing))
        require(events, "所选轮次没有支持的事件，仅支持轮次开始、行动者切换和使用技能。", "replay_unsupported")
        warnings = []
        mode = _mode(self.mode)
        if mode == "unknown":
            warnings.append("未识别对战模式，未按 PVP 或 PVE 归类。")
        if fmt == "analysis-json":
            warnings.append("分析报告只重放明确的轮次、行动和技能步骤，完整事件请使用原始 .rep。")
        # A match can begin with an init snapshot and live actions, then the
        # first recorded RoundStarted may be round 2. Never invent a callback.
        started = {e["round"] for e in events if e["type"] == "RoundStarted"}
        unmarked = sorted({e["round"] for e in events} - started)
        if unmarked:
            label = "第 " + "、".join(map(str, unmarked[:4])) + " 轮"
            if len(unmarked) > 4:
                label += f"等共 {len(unmarked)} 轮"
            note = "开局快照（init）不会触发轮次开始事件。" if self.initialized.intersection(unmarked) else ""
            warnings.append(f"{label}有行动或技能，但缺少轮次开始记录，不会派发 RoundStarted。{note}")
        warnings.extend(missing)
        actors = {event["actor"] for event in events if event["actor"]}
        return dict(mode=mode, format=fmt, events=events, steps=self.steps,
                    actors=len(actors), warnings=warnings, skipped=skipped, totalSkipped=total)


def _unique(items):
    result = {}
    for key, value in items:
        require(key not in result, "回放 JSON 中出现重复字段")
        result[key] = value
    return result


def _integer(raw):
    require(len(raw) <= 20, "整数过长")
    return int(raw)


def _finite(raw):
    value = float(raw)
    require(math.isfinite(value), "不能使用无穷大或 NaN")
    return value


def _report(raw):
    # Avoid allocating millions of tiny lists/dicts from a compact input.
    require(sum(raw.count(c) for c in (b"{", b"[", b",")) <= 1_000_000, "回放 JSON 过于复杂")
    try:
        data = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=_unique,
                          parse_constant=_finite, parse_float=_finite, parse_int=_integer)
    except (ValueError, RecursionError):
        raise ReplayError("replay_invalid_json", "回放 JSON 无效，请使用 UTF-8 的完整分析报告") from None
    if isinstance(data, dict) and "report" in data and "steps" not in data:
        data = data["report"]
    require(isinstance(data, dict) and isinstance(data.get("meta"), dict)
            and isinstance(data.get("steps"), list), "请选择回放分析导出的完整 JSON，摘要不含 steps",
            "replay_missing_fields")
    timeline = _Timeline()
    timeline.mode = _number(data["meta"].get("modeId", 0), "模式编号")
    if "rounds" in data["meta"]:
        _number(data["meta"]["rounds"], "总轮次")
    timeline.steps = len(data["steps"])
    require(timeline.steps, "分析报告没有步骤，请导出含事件的完整 JSON。", "replay_unsupported")
    require(timeline.steps <= MAX_STEPS, f"报告需包含 1 到 {MAX_STEPS} 个步骤")
    for pos, step in enumerate(data["steps"]):
        require(isinstance(step, dict) and "kind" in step and "round" in step,
                f"报告第 {pos + 1} 步缺少 kind 或 round。", "replay_missing_fields")
        require(isinstance(step["kind"], str) and 0 < len(step["kind"]) <= 64,
                f"报告第 {pos + 1} 步格式错误")
        turn = _number(step.get("round"), "轮次")
        timeline.rounds.add(turn)
        if "index" in step:
            _number(step["index"], "步骤编号")
        # Offset in the array is the viewer's navigation key. Older reports
        # can repeat step.index. Never sort steps or combine repeated turns.
        kind = step["kind"]
        if kind in ("turn", "skill"):
            require(step.get("actorPid") is None or isinstance(step["actorPid"], str),
                    f"第 {pos + 1} 步 actorPid 应为文本")
        if kind == "init":
            timeline.initialized.add(turn)
        elif kind == "round":
            timeline.add(pos, "RoundStarted", turn)
        elif kind == "turn":
            timeline.add(pos, "ActionActorChanged", turn, step.get("actorPid"))
        elif kind == "skill":
            # ReplayStep in webCloudClient.ts does not guarantee a skill ID.
            # Accept an explicit numeric extension, never derive it from a
            # localized title, card ID, active turn or another actor.
            timeline.add(pos, "SkillUsed", turn, step.get("actorPid"), step.get("skillId"))
    return timeline


def _varint(buf, pos):
    value = 0
    for shift in range(0, 64, 7):
        require(pos < len(buf), "回放字段被截断")
        octet = buf[pos]
        pos += 1
        require(shift < 63 or octet <= 1, "回放数字溢出")
        value |= (octet & 127) << shift
        if octet < 128:
            return value, pos
    raise ReplayError("replay_invalid", "回放数字溢出")


def _fields(buf, wanted):
    """Bounded protobuf projection. No generated game code or nested object graph."""
    result = {}
    pos = 0
    while pos < len(buf):
        key, pos = _varint(buf, pos)
        field, wire = key >> 3, key & 7
        require(0 < field < 2**29, "回放字段编号无效")
        if wire == 0:
            value, pos = _varint(buf, pos)
        else:
            if wire == 2:
                size, pos = _varint(buf, pos)
            else:
                require(wire in (1, 5), "不支持的回放字段类型")
                size = 8 if wire == 1 else 4
            require(size <= len(buf) - pos, "回放字段长度超过帧边界")
            value = buf[pos:pos + size]
            pos += size
        if field in wanted:
            require(wire == wanted[field] and field not in result, "回放关键字段类型不匹配或重复")
            result[field] = int.from_bytes(value, "little", signed=True) if wire in (1, 5) else value
    return result


def _recording(raw):
    # PC 3.3.0-r232. Frame header is big endian, while protobuf sfixed32 /
    # sfixed64 arguments are little endian. Do not infer events from snapshots.
    timeline = _Timeline()
    buf = memoryview(raw)
    pos, turn = 0, None
    finished = False
    while pos < len(buf):
        index = timeline.steps
        require(index < MAX_STEPS, f"原始回放超过 {MAX_STEPS} 帧")
        timeline.steps += 1
        require(len(buf) - pos >= 6, f"回放帧头被截断，帧号 {index}")
        cmd, size = struct.unpack_from(">hi", buf, pos)
        pos += 6
        require(0 <= size <= len(buf) - pos, f"回放帧长度无效，帧号 {index}")
        payload = buf[pos:pos + size]
        pos += size
        # Like the game player, start at RunningGame and stop at the first
        # settlement. Still check boundaries of any trailing frames.
        if finished:
            continue
        if turn is None:
            if cmd == 1003:
                room = _fields(payload, {1: 2}).get(1)
                if room:
                    info = _fields(room, {11: 0, 14: 5, 36: 5})
                    if info.get(11) == 25:
                        timeline.mode = _number(info.get(36, 0), "模式编号")
                        turn = _number(info.get(14, 0), "开局轮次")
            continue
        require(cmd > 0, f"回放命令无效，帧号 {index}。请重新获取完整回放。", "replay_invalid_command")
        if cmd == 1016:
            require(payload, "回放结算为空")
            mode = _number(_fields(payload, {13: 5}).get(13, 0), "结算模式编号")
            require(not (timeline.mode and mode and mode != timeline.mode), "回放开局与结算模式不一致")
            timeline.mode = timeline.mode or mode
            finished = True
        elif cmd == 1015:  # RoundStartS2C
            turn = _fields(payload, {1: 5}).get(1, 0)
            timeline.add(index, "RoundStarted", turn)
        elif cmd == 1026:  # ActionStartNotifyS2C
            timeline.add(index, "ActionActorChanged", turn, _fields(payload, {1: 1}).get(1), raw=True)
        elif cmd == 5056:  # UseEffectCardS2C covers cards as well as skills
            action = _fields(payload, {1: 1, 8: 0, 9: 5})
            require(action.get(8, 0) in (0, 1), "技能使用标记无效")
            if action.get(8):
                timeline.add(index, "SkillUsed", turn, action.get(1), action.get(9), raw=True)
        if not finished:
            # Unsupported frames still establish that the selected round exists.
            # Opening room metadata alone does not establish a playable round 0.
            timeline.rounds.add(turn)
    require(turn is not None and finished, "回放缺少运行中的房间或结算帧，请使用完整的 .rep 文件")
    return timeline


def load_replay(path: Path, *, start_round: int | None = None, end_round: int | None = None) -> dict:
    """Load a local file and return a bounded, anonymized event trace for a trusted plugin."""
    start = _number(0 if start_round is None else start_round, "起始轮次", "replay_range_invalid")
    end = _number(_INT_MAX if end_round is None else end_round, "结束轮次", "replay_range_invalid")
    require(start <= end, "起始轮次不能晚于结束轮次", "replay_range_invalid")
    path = Path(path)
    require(not str(path).startswith(("\\\\", "//")) and ":" not in str(path)[len(path.drive):],
            "请使用本机普通路径")
    path = Path(os.path.abspath(path))
    require(not DEVICE.fullmatch(path.name.split(".")[0].rstrip()), "请使用普通回放文件")
    ext = path.suffix.lower()
    # GameLogic.ReplayLogic stores the same byte stream without an extension
    # under Temp/Replay/<id>/<id>. A matching folder alone isn't validation:
    # the complete running room and settlement are checked in _recording.
    if not ext and path.parent.name == path.name and path.name:
        ext = ".rep"
    require(ext in _LIMITS, "请选择原始 .rep、同名目录内的无扩展名回放或星枢回放分析导出的 .json 文件")
    limit = _LIMITS[ext]
    try:
        for parent in reversed(path.parents):
            entry = parent.lstat()
            require(stat.S_ISDIR(entry.st_mode) and not getattr(entry, "st_file_attributes", 0) & 0x400,
                    "回放路径不能含链接或联接点")
        info = path.lstat()
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and not getattr(info, "st_file_attributes", 0) & 0x400,
                "请选择本地普通回放文件")
        require(0 < info.st_size <= limit, f"回放文件为空或超过 {limit // MIB} MiB")
        with path.open("rb") as source:
            raw = source.read(limit + 1)
        require(len(raw) == info.st_size, "文件在读取时发生变化，请稍后重试")
    except OSError:
        raise ReplayError("replay_io", "无法读取回放，请检查文件是否存在和可读") from None
    if ext == ".rep":
        return _recording(raw).result("rep", start, end)
    return _report(raw).result("analysis-json", start, end)
