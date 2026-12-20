"""Pure Python replay regression tests. No game, compiler or DLL execution."""
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipInfo

from community_sdk import project, release, replay
from community_sdk.replay import load_replay


CLI = Path(__file__).resolve().with_name("xingshu_sdk.py")


def json_failure(*args):
    result = subprocess.run([sys.executable, "-B", "-X", "utf8", CLI, *args, "--json"],
                            capture_output=True, encoding="utf-8", timeout=10)
    if result.returncode != 1 or result.stderr:
        raise AssertionError((result.returncode, result.stdout, result.stderr))
    return json.loads(result.stdout)


def frame(cmd, payload):
    return struct.pack(">hi", cmd, len(payload)) + payload


def running(mode=4, state=25, turn=0):
    # Synthetic local recording, no raw player data or assets.
    room = b"\x58" + bytes([state]) + b"\x75" + struct.pack("<i", turn)
    room += b"\xa5\x02" + struct.pack("<i", mode)
    return frame(1003, b"\x0a" + bytes([len(room)]) + room)


def settlement(mode=4):
    return frame(1016, b"\x6d" + struct.pack("<i", mode))


def actor(pid):
    return b"\x09" + struct.pack("<q", pid)


def new_round(turn):
    return frame(1015, b"\x0d" + struct.pack("<i", turn))


def card(pid, skill_id, use=1):
    return frame(5056, actor(pid) + b"\x40" + bytes([use]) + b"\x4d" + struct.pack("<i", skill_id))


class ReplayTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)

    def recording(self, data, **kwargs):
        path = self.root / "本机 回放.REP"
        path.write_bytes(data)
        return load_replay(path, **kwargs)

    def report(self, steps, mode_id=4, **kwargs):
        path = self.root / "我的分析报告.json"
        report = {"meta": {"modeId": mode_id, "watchCode": "PRIVATE"},
                  "players": [{"nick": "PRIVATE"}], "steps": steps}
        path.write_text(json.dumps({"report": report}), encoding="utf-8-sig")
        return load_replay(path, **kwargs)

    def test_example(self):
        example = Path(__file__).parent / "community_sdk/examples/replay.json"
        full = load_replay(example)
        self.assertEqual(full["format"], "analysis-json")
        self.assertEqual((full["mode"], full["steps"], full["actors"]), ("PVE", 7, 2))
        self.assertEqual([e["index"] for e in full["events"]], [0, 1, 2, 4, 5, 6])
        second = load_replay(example, start_round=2, end_round=2)
        self.assertEqual(second["events"], full["events"][3:])
        self.assertEqual(second["actors"], 1)
        self.assertEqual(second["events"][-1],
                         dict(index=6, type="SkillUsed", actor=2, round=2, skill=202))

    def test_report_uses_offsets_and_strips_all_free_text(self):
        opaque = "PRIVATE-NAME"
        steps = [
            {"index": 20, "round": 1, "kind": "round", "actorPid": opaque},
            {"index": 20, "round": 1, "kind": "turn", "actorPid": opaque},
            {"index": 3, "round": 1, "kind": "turn", "actorPid": opaque},
            {"index": 7, "round": 1, "kind": "skill", "actorPid": "9007199254740993", "skillId": 700},
            {"index": 8, "round": 1, "kind": "skill", "actorPid": "9007199254740992", "skillId": 701},
            {"index": 4, "round": 1, "kind": "skill", "actorPid": opaque, "title": "技能 999"},
            {"index": 6, "round": 2, "kind": "turn", "targetPid": opaque},
            {"index": 9, "round": 2, "kind": "mission", "actorPid": opaque, "skillId": 800},
        ]
        report = self.report(steps, 11)
        self.assertEqual(report["mode"], "PVP")
        self.assertEqual([e["actor"] for e in report["events"]], [0, 1, 1, 2, 3])
        self.assertEqual([e["skill"] for e in report["events"]], [0, 0, 0, 700, 701])
        self.assertEqual([e["index"] for e in report["events"]], list(range(5)))
        self.assertEqual(report["actors"], 3)
        self.assertIn("缺少技能编号", str(report["warnings"]))
        self.assertIn("缺少行动者", str(report["warnings"]))
        self.assertNotRegex(json.dumps(report), "PRIVATE|900719925474099[23]|999")

    def test_modes_and_round_selection(self):
        steps = [{"kind": "round", "round": 0}, {"kind": "round", "round": 1}]
        for mode, ids in [("PVE", [4, 6, 9, 10, 12, 13]), ("PVP", [1, 3, 5, 7, 8, 11]),
                          ("unknown", [0, 2, 999])]:
            for i in ids:
                self.assertEqual(self.report(steps, i)["mode"], mode)
                self.assertEqual(self.recording(running(i) + new_round(1) + settlement(i))["mode"], mode)
        self.assertEqual(self.report(steps, end_round=0)["events"][0]["round"], 0)
        for args in ({"start_round": 3}, {"start_round": 2, "end_round": 1},
                     {"end_round": -1}, {"start_round": True}, {"end_round": 2**31}):
            with self.assertRaises(ValueError):
                self.report(steps, **args)

    def test_invalid_reports(self):
        path = self.root / "PRIVATE.json"
        for raw in (b"", b"\xff", b"[]", b'{"meta":{},"steps":[]}',
                    b'{"steps":[],"meta":{"PRIVATE":1,"PRIVATE":2}}',
                    b'{"meta":{},"steps":[{"kind":"round","round":1}],"x":NaN}',
                    b'{"meta":{},"steps":[{"kind":"round","round":1}],"x":1e999}',
                    b"[" * 1500 + b"]" * 1500):
            path.write_bytes(raw)
            with self.assertRaises(ValueError) as error:
                load_replay(path)
            self.assertNotIn("PRIVATE", str(error.exception))
        for bad in (None, {}, {"kind": "round", "round": 1.5},
                    {"kind": "turn", "round": -1}, {"kind": "round", "round": True},
                    {"kind": "round", "round": 2**31}, {"kind": 7, "round": 3},
                    {"kind": "turn", "round": 2, "actorPid": {}},
                    {"kind": "turn", "round": 2, "actorPid": False},
                    {"kind": "skill", "round": 2, "actorPid": "abc", "skillId": "123"},
                    {"kind": "round", "round": 1, "index": "x"}):
            with self.assertRaises(ValueError):
                self.report([{"kind": "round", "round": 1}, bad])
        with self.assertRaises(ValueError):
            self.report([{"kind": "roll", "round": 2, "actorPid": "abc"}])
        with self.assertRaises(ValueError):
            self.report([{"kind": "round", "round": 2}], mode_id=False)

    def test_rep_game_sequence_and_skill_gate(self):
        # Waiting and trailing notifications must not be forwarded. A useful
        # replay may repeat the round notification once for each actor.
        player, monster = 2**60 + 1, -401122
        data = (running(state=1) + new_round(99) + running() + new_round(1) + new_round(1) +
                frame(1026, actor(player)) + card(player, 20, use=0) + card(player, 45) +
                frame(999, b"PRIVATE") + new_round(2) + frame(1026, actor(monster)) +
                card(monster, 51) + settlement() + new_round(88))
        report = self.recording(data)
        self.assertEqual(report["format"], "rep")
        self.assertEqual((report["mode"], report["actors"], report["steps"]), ("PVE", 2, 14))
        events = report["events"]
        self.assertEqual([e["index"] for e in events], [3, 4, 5, 7, 9, 10, 11])
        self.assertEqual([e["actor"] for e in events], [0, 0, 1, 1, 0, -2, -2])
        self.assertEqual([e["skill"] for e in events], [0, 0, 0, 45, 0, 0, 51])
        self.assertEqual(self.recording(data, start_round=2)["events"], events[4:])
        self.assertNotRegex(json.dumps(report), "PRIVATE|401122|" + str(player))

    def test_rep_round_scope_starts_at_running_room(self):
        data = (running(0, turn=3) + frame(1026, actor(77)) + new_round(4)
                + card(77, 55) + settlement(1))
        report = self.recording(data)
        self.assertEqual(report["mode"], "PVP")
        self.assertEqual([e["round"] for e in report["events"]], [3, 4, 4])
        self.assertEqual(report["events"][0]["type"], "ActionActorChanged")

    def test_rep_keeps_explicit_zero_but_not_missing_fields(self):
        data = (running(turn=1) + frame(1026, actor(0)) + card(0, 0) +
                frame(1026, b"") + frame(5056, actor(51) + b"\x40\x01") +
                frame(1026, actor(-401122)) + card(58, 0) +
                new_round(2) + card(-401122, 72) + settlement())
        result = self.recording(data)
        self.assertEqual(result["actors"], 2)
        self.assertEqual(result["skipped"], dict(missingActor=1, missingSkill=1))
        self.assertEqual([(e["index"], e["actor"], e["skill"]) for e in result["events"]],
                         [(1, 0, 0), (2, 0, 0), (5, -1, 0), (6, 2, 0), (7, 0, 0), (8, -1, 72)])
        second = self.recording(data, start_round=2)
        self.assertEqual(second["events"], result["events"][-2:])
        self.assertEqual(second["skipped"], dict(missingActor=0, missingSkill=0))
        self.assertEqual(second["totalSkipped"], result["skipped"])
        self.assertFalse(second["warnings"])

    def test_analysis_json_uses_skip_markers_and_stable_signed_aliases(self):
        steps = [dict(round=1, kind="turn", actorPid="0"),
                 dict(round=1, kind="skill", actorPid="p", skillId=0),
                 dict(round=1, kind="turn", actorPid="-5555"),
                 dict(round=1, kind="turn", actorPid="-alias"),
                 dict(round=2, kind="skill", actorPid="-5555", skillId=7)]
        result = self.report(steps)
        self.assertEqual([e["actor"] for e in result["events"]], [-1, 2, -1])
        self.assertEqual(result["skipped"], dict(missingActor=1, missingSkill=1))
        second = self.report(steps, start_round=2)
        self.assertEqual(second["events"], result["events"][-1:])
        self.assertEqual(second["totalSkipped"], result["skipped"])
        self.assertNotIn("跳过", "".join(second["warnings"]))

    def test_illegal_command_rejected_only_inside_playback(self):
        for cmd in (0, -1):
            bad = frame(cmd, b"PRIVATE")
            with self.assertRaises(replay.ReplayError) as error:
                self.recording(running() + new_round(1) + bad + new_round(2) + settlement(), start_round=2)
            self.assertEqual(error.exception.code, "replay_invalid_command")
            self.assertIn("帧号 2", error.exception.hint)
            self.assertNotIn("PRIVATE", error.exception.hint)
            report = self.recording(bad + running() + frame(2222, b"") + new_round(1) + settlement() + bad)
            self.assertEqual([e["index"] for e in report["events"]], [3])

    def test_range_errors_describe_only_selected_steps(self):
        steps = [dict(kind="turn", round=1, actorPid="PRIVATE"),
                 dict(kind="turn", round=1),
                 dict(kind="skill", round=2, actorPid="PRIVATE"),
                 dict(kind="roll", round=3)]
        report = self.report(steps, end_round=1)
        self.assertEqual(report["skipped"], dict(missingActor=1, missingSkill=0))
        self.assertEqual(report["totalSkipped"], dict(missingActor=1, missingSkill=1))
        self.assertIn("缺少行动者", "".join(report["warnings"]))
        self.assertNotIn("缺少技能编号", "".join(report["warnings"]))
        for start, end, code in [(2, 2, "replay_missing_fields"), (3, 3, "replay_unsupported"),
                                 (4, 5, "replay_range_empty"), (3, 2, "replay_range_invalid")]:
            with self.subTest(start=start, end=end), self.assertRaises(replay.ReplayError) as error:
                self.report(steps, start_round=start, end_round=end)
            self.assertEqual(error.exception.code, code)
            self.assertNotIn("PRIVATE", error.exception.hint)
        path = self.root / "PRIVATE.json"
        path.write_text(json.dumps({"meta": {}, "steps": steps}))
        error = json_failure("replay", path, "--from-round", "2", "--to-round", "2")
        self.assertEqual(error["error"], "replay_missing_fields")
        self.assertIn("缺少技能编号", error["hint"])
        self.assertNotIn("缺少行动者", error["hint"])
        self.assertNotIn("PRIVATE", str(error))

    def test_initial_snapshot_does_not_imply_a_round_callback(self):
        steps = [dict(kind="init", round=1), dict(kind="turn", round=1, actorPid="P"),
                 dict(kind="round", round=2), dict(kind="turn", round=2, actorPid="P")]
        report = self.report(steps)
        self.assertEqual([e["type"] for e in report["events"]],
                         ["ActionActorChanged", "RoundStarted", "ActionActorChanged"])
        message = "".join(report["warnings"])
        self.assertIn("第 1 轮", message)
        self.assertIn("init", message)
        self.assertIn("RoundStarted", message)
        self.assertNotIn("RoundStarted", "".join(self.report(steps, start_round=2)["warnings"]))
        steps.insert(1, dict(kind="round", round=1))
        self.assertNotIn("RoundStarted", "".join(self.report(steps)["warnings"]))

    def test_missing_round_start_warning_is_bounded_and_not_a_skip(self):
        report = self.report([dict(kind="turn", round=i, actorPid="P") for i in range(1, 2001)])
        self.assertEqual(len(report["events"]), 2000)
        self.assertEqual(report["skipped"], dict(missingActor=0, missingSkill=0))
        self.assertIn("2000", "".join(report["warnings"]))
        self.assertLess(len("".join(report["warnings"])), 200)
        recorded = self.recording(running(turn=3) + card(12, 9) + new_round(4) + settlement())
        self.assertIn("第 3 轮", "".join(recorded["warnings"]))
        self.assertNotIn("init", "".join(recorded["warnings"]))

    def test_bad_source_and_out_of_scope_turn_have_distinct_codes(self):
        for data, code in ((b'{"meta":{}}', "replay_missing_fields"),
                           (b'{"meta":{},"steps":[{"kind":"turn"}]}', "replay_missing_fields"),
                           (b'{"meta":{},"steps":[]}', "replay_unsupported"),
                           (b'{"meta":{"watchCode":"PRIVATE"}', "replay_invalid_json")):
            path = self.root / "PRIVATE.json"
            path.write_bytes(data)
            with self.assertRaises(replay.ReplayError) as error:
                load_replay(path)
            self.assertEqual(error.exception.code, code)
            self.assertNotIn("PRIVATE", error.exception.hint)
        # A default opening-room round is not itself a replay event.
        with self.assertRaises(replay.ReplayError) as error:
            self.recording(running() + new_round(1) + settlement(), end_round=0)
        self.assertEqual(error.exception.code, "replay_range_empty")
        with self.assertRaises(replay.ReplayError) as error:
            self.recording(running() + card(5, 6, use=0) + new_round(1) + settlement(), end_round=0)
        self.assertEqual(error.exception.code, "replay_unsupported")

    def test_incomplete_or_corrupt_recording(self):
        ok = running() + new_round(1) + settlement()
        for bad in (ok[:-1], ok + b"\x00", running() + new_round(1),
                    running(state=1) + new_round(1) + settlement(),
                    running() + settlement(), running() + new_round(1) + settlement(3),
                    running() + new_round(-1) + settlement(), running() + new_round(1) + frame(1016, b""),
                    struct.pack(">hi", 123, -1), frame(1003, b"\x0a\x01") + ok):
            with self.assertRaises(ValueError):
                self.recording(bad)
        for malformed in (b"\x00", b"\x09\xff", b"\x08\x01", b"\x12\x08\x01", b"\x0f",
                          b"\x40\x02", b"\x40\x80", b"\x40" + b"\xff" * 10, actor(1) * 2):
            with self.assertRaises(ValueError):
                self.recording(running() + new_round(1) + frame(5056, malformed) + settlement())

    def test_resource_limits_apply_before_filtering(self):
        with patch.object(replay, "MAX_STEPS", 1):
            with self.assertRaises(ValueError):
                self.recording(running() + new_round(1) + settlement())
            with self.assertRaises(ValueError):
                self.report([{"round": 1, "kind": "round"}] * 2)
        with patch.object(replay, "MAX_EVENTS", 1), self.assertRaises(ValueError):
            self.recording(running() + new_round(1) + new_round(2) + settlement(), end_round=1)
        with patch.object(replay, "MAX_ACTORS", 1), self.assertRaises(ValueError):
            self.report([{"kind": "turn", "round": i, "actorPid": str(i)} for i in (1, 2)])
        with patch.dict(replay._LIMITS, {".rep": 2}), self.assertRaises(ValueError):
            self.recording(running() + new_round(1) + settlement())

    def test_original_cache_path_and_rep_have_identical_bytes(self):
        data = (running() + new_round(1) + frame(1026, actor(77)) + card(77, 12) + settlement())
        cache = self.root / "Temp/Replay/0000000000000001/0000000000000001"
        cache.parent.mkdir(parents=True)
        cache.write_bytes(data)
        self.assertEqual(load_replay(cache), self.recording(data))
        self.assertEqual(cache.read_bytes(), data)
        # A same-name cache path is not a free pass for unrelated input.
        cache.write_bytes(b'{"meta":{},"steps":[{"kind":"round","round":1}]}')
        with self.assertRaises(ValueError):
            load_replay(cache)
        stray = cache.with_name("stray")
        stray.write_bytes(data)
        with self.assertRaises(ValueError):
            load_replay(stray)

    def test_missing_skill_id_never_uses_card_or_display_text(self):
        report = self.report([
            {"kind": "turn", "index": 1, "round": 1, "actorPid": "x"},
            {"kind": "skill", "index": 2, "round": 1, "actorPid": "x",
             "cardId": 201, "title": "技能 101", "detail": "skillId=100"},
        ])
        self.assertEqual([e["type"] for e in report["events"]], ["ActionActorChanged"])
        self.assertIn("缺少技能编号", str(report["warnings"]))
        rep = self.recording(running() + new_round(1) +
                             frame(5056, actor(7) + b"\x15\x65\x00\x00\x00\x40\x01") + settlement())
        self.assertEqual([e["type"] for e in rep["events"]], ["RoundStarted"])
        self.assertIn("缺少技能编号", str(rep["warnings"]))

    def test_no_following_links_or_directories(self):
        path = self.root / "PRIVATE.rep"
        path.mkdir()
        for target in (path, self.root / "missing.json", self.root / "other.exe",
                       r"\\example\share\remote.rep", "a.json:data.rep"):
            with self.assertRaises(ValueError) as error:
                load_replay(target)
            self.assertNotIn("PRIVATE", str(error.exception))
        link = self.root / "alias.json"
        try:
            link.symlink_to(Path(__file__).parent / "community_sdk/examples/replay.json")
        except OSError:
            return  # Windows accounts without symlink privileges.
        with self.assertRaises(ValueError):
            load_replay(link)


class ReplayResourceTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.meta = dict(id="org.example.events", name="Round Check", version="1.0.0", author="Tester",
                         description="Test plugin", category="Tools", apiVersion=1, platforms=["windows"])
        (self.root / "plugin.json").write_text(json.dumps(self.meta))
        (self.root / "Plugin.cs").write_text("// fixture")
        (self.root / "assets").mkdir()
        self.report = dict(meta=dict(modeId=4, watchCode="PRIVATE"), players=[dict(nick="PRIVATE")],
                           steps=[dict(round=1, kind="round")])
        self.raw = json.dumps(self.report).encode("utf-8-sig")

    def test_analysis_is_not_a_resource_even_after_renaming(self):
        file = self.root / "assets/xingshu-analysis-PRIVATE.json"
        file.write_bytes(self.raw)
        with self.assertRaises(project.ReplayAssetError):
            project.inputs(self.root)
        error = json_failure("preflight", self.root)
        self.assertEqual(error["error"], "replay_asset")
        self.assertIn("fixtures/", error["hint"])
        self.assertNotIn("PRIVATE", str(error))
        resource = "assets/data/notes.txt"
        data = json.dumps({"report": self.report}).encode()
        (self.root / "assets/data").mkdir()
        file.rename(self.root / resource)
        (self.root / resource).write_bytes(data)
        with self.assertRaises(project.ReplayAssetError):
            project.inputs(self.root)
        with self.assertRaises(project.ReplayAssetError):
            release.preflight(self.root, self.meta, [], {resource: data}, [])
        # Refuse before opening an archive. This regression never builds or publishes a ZIP.
        with patch.object(project.zipfile, "ZipFile") as archive:
            with self.assertRaises(project.ReplayAssetError):
                project.write_package(self.root / "x.zip", self.meta, b"placeholder", {resource: data})
            archive.assert_not_called()
        with self.assertRaises(project.ReplayAssetError):
            project.check_resource("assets/raw.rep", b"sample")

    def test_existing_archive_inspection_also_checks_resource_content(self):
        dll = b"MZfixture"
        pid = self.meta["id"]
        asm = project.assembly(self.meta)
        packed = dict(self.meta, file=asm + ".dll", sha256=project.sha(dll), assembly=asm)
        files = {pid + "/plugin.json": json.dumps(packed).encode(),
                 pid + "/" + packed["file"]: dll, pid + "/assets/config.json": self.raw}
        entries = {name: ZipInfo(name) for name in files}
        for name, entry in entries.items():
            entry.file_size = len(files[name])
        with patch.object(project.zipfile, "ZipFile") as archive:
            z = archive.return_value.__enter__.return_value
            z.namelist.return_value = list(files)
            z.getinfo.side_effect = entries.__getitem__
            z.infolist.return_value = list(entries.values())
            z.read.side_effect = lambda entry: files[entry.filename if isinstance(entry, ZipInfo) else entry]
            with self.assertRaises(project.ReplayAssetError):
                project.inspect_package(self.root / "plugin.json")

    def test_fixtures_are_isolated_and_ordinary_configs_remain_valid(self):
        (self.root / "fixtures").mkdir()
        sample = self.root / "fixtures/xingshu-analysis-example.json"
        sample.write_bytes(self.raw)
        self.assertEqual(load_replay(sample)["events"][0]["type"], "RoundStarted")
        normal = {"meta": {"version": 1}, "steps": [{"kind": "show", "round": 1}], "players": 4}
        filename = "assets/xingshu-analysis-config.json"
        data = json.dumps(normal).encode()
        (self.root / filename).write_bytes(data)
        self.assertEqual(project.inputs(self.root)[2], {filename: data})

    def test_replay_checks_recognize_windows_copies_and_summary_without_overmatching(self):
        summary = {"report": dict(meta=dict(modeId=4), players=[dict(nick="PRIVATE")], replayId="PRIVATE")}
        for data in (json.dumps(self.report).encode("utf-16"), self.raw[:-1], json.dumps(summary).encode()):
            with self.assertRaises(project.ReplayAssetError) as error:
                project.check_resource("assets/data.bytes", data)
            self.assertNotIn("PRIVATE", str(error.exception))
        for data in (b'{"meta": {}, "steps": [], "modeId":1}',
                     b'{"meta":{"modeId":1},"players":[],"steps":[{"kind":"welcome"}]}',
                     b'{"translations":{"meta":{},"steps":[],"watchCode":"Code"}}'):
            project.check_resource("assets/ordinary.json", data)


if __name__ == "__main__":
    unittest.main()
