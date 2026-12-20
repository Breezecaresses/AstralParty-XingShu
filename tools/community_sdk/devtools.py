"""Input/output for the optional local developer tools. Never discovers a game to write to."""
from collections import Counter
import json
from pathlib import Path
import stat

from .project import manifest, plain, require


def add_commands(commands):
    from .console import add_console_parser
    add_console_parser(commands)
    studio = commands.add_parser("studio", help="打开可视化项目向导、界面与规则设计器、环境配置和调试工具")
    studio.add_argument("project", nargs="?", type=Path, help="可在窗口内选择项目")
    studio.add_argument("--game", type=Path, help="预填游戏目录，不会自动部署")

    deploy = commands.add_parser("deploy", allow_abbrev=False, help="编译并预览 Windows 安装变化，显式 --apply 才写游戏")
    deploy.add_argument("project", type=Path)
    deploy.add_argument("--game", required=True, type=Path, help="含游戏 EXE 和 xingshu/plugins 的目录")
    deploy.add_argument("--apply", action="store_true", help="退出游戏后部署可信插件或执行恢复")
    deploy.add_argument("--restore", action="store_true", help="恢复上次部署前的文件，初装则撤回")
    deploy.add_argument("--refs", type=Path, help="可选的真实引用目录")
    deploy.add_argument("--json", action="store_true", help="只输出部署摘要")

    replay = commands.add_parser("replay", allow_abbrev=False, help="查看匿名回放事件，显式 --run 才会执行可信项目")
    replay.add_argument("recording", type=Path, help="本地对局回放文件")
    replay.add_argument("--from-round", dest="start_round", type=int, help="起始轮（含）")
    replay.add_argument("--to-round", dest="end_round", type=int, help="结束轮（含）")
    replay.add_argument("--events", action="store_true", help="列出每次回调及源步骤")
    output = replay.add_mutually_exclusive_group()
    output.add_argument("--json", action="store_true", help="输出只读报告，搭配 --events 可包含事件列表")
    output.add_argument("--run", metavar="PROJECT", type=Path, help="用回放驱动此可信项目的事件订阅")
    replay.add_argument("--platform", choices=("desktop", "mobile", "both"), help="回调模拟标志，默认 desktop")
    replay.add_argument("--expect-log", metavar="TEXT", help="要求每个模拟平台至少输出一条完全匹配的插件日志")


def read_identity(project):
    require(stat.S_ISDIR(plain(project).st_mode), "请选择插件工程目录")
    config = project / "plugin.json"
    info = plain(config)
    require(stat.S_ISREG(info.st_mode) and info.st_size <= 16384, "请检查 plugin.json")
    return manifest(config.read_bytes())


def deployment_extras(result):
    files, directories = result.get("extraFiles", 0), result.get("extraDirectories", 0)
    if not (files or directories):
        return ""
    counts = f"另有 {files} 个用户文件、{directories} 个用户目录"
    if result["action"] == "remove":
        return counts + "，撤回时随插件移至备份目录。"
    return counts + "，保留在插件目录。"


def describe_deployment(result, *, studio=False):
    actions = {"install": "首次部署", "update": "替换开发版", "restore": "恢复上版",
               "remove": "撤回初装", "recover": "修复中断的部署", "unchanged": "内容一致"}
    mode = "已执行" if result["applied"] else "未写入"
    lines = [f"{mode} · {actions[result['action']]} · {result['id']}",
             f"版本 {result.get('previousVersion') or '无'} → {result.get('version') or '无'}"]
    for group, label in (("added", "新增"), ("modified", "替换"), ("removed", "移出")):
        values = result["changes"][group]
        if values:
            lines.append(label + "  " + "、".join(values))
    if result.get("disabled"):
        lines.append("插件保持停用，请在游戏内确认后启用。")
    if extras := deployment_extras(result):
        lines.append(extras)
    if result.get("backup"):
        lines.append(("备份位置  " if result["applied"] else "计划备份位置  ") + result["backup"])
    if result.get("blocked"):
        lines.append("已阻止写入 · " + result["blocked"])
    elif not studio and not result["applied"] and result["action"] != "unchanged":
        lines.append("仅预览。确认目标后，退出游戏并追加 --apply 执行。")
    return "\n".join(lines)


def read_replay(args):
    from .replay import load_replay

    require(args.run is not None or not (args.platform or args.expect_log is not None),
            "--platform 和 --expect-log 需配合 --run 使用")
    if args.expect_log is not None:
        require(args.expect_log.isprintable() and args.expect_log.strip() and len(args.expect_log) <= 512,
                "--expect-log 请填写不超过 512 字的单行日志正文")
    report = load_replay(args.recording, start_round=args.start_round, end_round=args.end_round)
    events = report.pop("events")
    require(events, "选中范围没有可回放的事件，请核对文件与轮次")
    counts = dict(Counter(e["type"] for e in events))
    report.update(counts=counts, eventCount=len(events), firstRound=events[0]["round"], lastRound=events[-1]["round"])
    if args.json:
        if args.events:
            report["events"] = events
        print(json.dumps(report, ensure_ascii=False))
    else:
        print(f"{report['mode']} · {report['format']} · {len(events)} 个事件 · 原始步骤 {report['steps']}")
        print("  ".join(f"{key} × {count}" for key, count in counts.items()))
        for warning in report["warnings"]:
            print("提示 ·", warning)
        if args.start_round is not None:
            print("从选择的轮次初始化插件，不预演此前状态。")
        if args.run is None:
            if args.events:
                for e in events:
                    who = f" · 参与者 {e['actor']}" if e["type"] != "RoundStarted" else ""
                    skill = f" · 技能 {e['skill']}" if e["type"] == "SkillUsed" else ""
                    print(f"#{e['index']} · 第 {e['round']} 轮 · {e['type']}{who}{skill}")
            print("只读预览，未执行插件。")
    return events
