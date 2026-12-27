"""HUD designs and static CLI paths only. No compiler, plugin execution or game."""
from contextlib import redirect_stdout
from hashlib import sha256
import io
import itertools
import json
from pathlib import Path
import re
import tempfile
import unittest
from unittest.mock import patch

import xingshu_sdk as cli
from community_sdk import visual_project as vp
from community_sdk.visual_code import generate, ribbon_text, validate


HINT = dict(kind="hint", text="留意反击", tone="gold", when="")
BANNER = dict(kind="banner", text="准备出发", scene="RoomWait", when="")
BADGE = dict(kind="badge", text="注意", scene="Battle", when="")
SWITCH = dict(kind="quick", key="on", text="开启", default=True)


def layout(*controls):
    return dict(schema=1, controls=list(controls), rules=[])


class HudDesignTests(unittest.TestCase):
    def test_existing_130_source_is_byte_identical_including_designer_header(self):
        # Captured with the SDK 1.3.0 source generator at 1c0d3ed. No Git dependency.
        original = layout(dict(BANNER, when="on"), dict(BADGE, when="on"), SWITCH)
        original["rules"].append(dict(event="round", op="any", value=1, when="on",
                                      action="info", target="", text="回合 {round}"))
        expected = "602cdc7e3fb32c7f0b986848c34f3ff49b4f50fb696005421145e6e05f798248"
        self.assertEqual(sha256(vp.source(original)).hexdigest(), expected)
        for control in original["controls"][:2]:
            control["tone"] = "plain"
        self.assertEqual(sha256(vp.source(original)).hexdigest(), expected)

    def test_tones_and_hint_shape_are_strict(self):
        for row in (HINT, BANNER, BADGE):
            for tone in (None, [], False, "cyan", "#FFB066"):
                with self.subTest(row=row, tone=tone), self.assertRaises(ValueError):
                    validate(layout(dict(row, tone=tone)))
        for row in (dict(HINT, scene="Battle"), dict(HINT, when="missing"), dict(SWITCH, tone="gold"),
                    {k: v for k, v in HINT.items() if k != "tone"}):
            with self.subTest(row=row), self.assertRaises(ValueError):
                validate(layout(row))

    def test_each_hint_has_a_distinct_id_and_matching_cleanup(self):
        code = generate(layout(dict(HINT, when="on"), dict(HINT, text="先防御", tone="mint"), SWITCH))
        registered = re.findall(r'context\.RegisterMonsterHeadBadge\(([^,]+),', code)
        removed = re.findall(r'context\.UnregisterMonsterHeadBadge\(([^)]+)\)', code)
        self.assertEqual(len(set(registered)), 2)
        self.assertCountEqual(registered, removed)
        for key in registered:
            self.assertIn("Id", key)
            self.assertTrue(key.startswith('"xingshu:fold:1:"'))
        self.assertIn('option_on ? "[color=#FFC83D]留意反击[/color]" : null', code)
        self.assertIn('context != null ? "[color=#92F78C]先防御[/color]" : null', code)

    def test_hint_preview_and_csharp_share_single_line_plain_text(self):
        for text, expected in (("火" * 8, "火" * 8), ("火" * 9, "火" * 7 + "…"),
                               ("x" * 17, "x" * 14 + "…"), ('[b]<星>"', '［b］＜星＞"')):
            with self.subTest(text=text):
                self.assertEqual(ribbon_text("hint", text, "Battle"), expected)
                code = generate(layout(dict(HINT, text=text, tone="orange")))
                self.assertIn(json.dumps(f"[color=#FFB066]{expected}[/color]", ensure_ascii=False), code)

    def test_trailing_escape_cannot_consume_the_hosts_closing_colour_tag(self):
        caption = "小心\\"
        self.assertEqual(ribbon_text("hint", caption, "Battle"), "小心＼")
        self.assertIn("小心＼[/color]", generate(layout(dict(HINT, text=caption))))
        for kind, scene in (("banner", "RoomWait"), ("badge", "Battle")):
            self.assertEqual(ribbon_text(kind, caption, scene), caption)

    def test_styled_ribbons_preserve_scene_filters_and_use_api_one_colours(self):
        for row in (BANNER, BADGE):
            with self.subTest(kind=row["kind"]):
                code = generate(layout(dict(row, tone="gold")))
                self.assertIn("PlayerCardScene." + row["scene"], code)
                for field in ("BackgroundColor", "BorderColor", "TextColor"):
                    self.assertIn(f"{field} = new UnityEngine.Color(", code)
                self.assertNotIn("RegisterMonsterHeadBadge", code)

    def test_starter_wires_hint_to_an_available_switch_or_leaves_it_always_on(self):
        for quick, settings, events in itertools.product((False, True), repeat=3):
            with self.subTest(quick=quick, settings=settings, events=events):
                design = vp.starter(hint=True, banner=False, quick=quick, settings=settings, events=events)
                rows = {c["kind"]: c for c in design["controls"]}
                switch = rows.get("quick") or rows.get("toggle")
                self.assertEqual(rows["hint"]["when"], switch["key"] if switch else "")
                if quick and settings and events:
                    self.assertEqual(design["rules"][0]["when"], rows["toggle"]["key"])
                    self.assertNotEqual(design["rules"][0]["when"], rows["hint"]["when"])


class HudCommandTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.project = Path(tmp.name).resolve() / "棋盘 提示"
        for name in ("xingshu_sdk.Compiler", "subprocess.Popen", "socket.create_connection"):
            guard = patch(name, side_effect=AssertionError(name))
            guard.start()
            self.addCleanup(guard.stop)
        self.invoke("new", self.project, "--template", "hud", "--id", "org.demo.board")

    def invoke(self, *args, status=0):
        output = io.StringIO()
        with redirect_stdout(output):
            try:
                cli.main(list(map(str, args)))
                actual = 0
            except SystemExit as error:
                actual = error.code
        self.assertEqual(actual, status, output.getvalue())
        return output.getvalue()

    def test_hud_is_discoverable_and_creates_an_editable_api_one_project(self):
        self.assertRegex(self.invoke("examples"), r"(?m)^hud\s")
        document = vp.load(self.project)
        self.assertTrue(document.current)
        self.assertEqual(document.meta["id"], "org.demo.board")
        self.assertEqual(document.meta["apiVersion"], 1)
        kinds = {row["kind"] for row in document.design["controls"]}
        self.assertTrue({"banner", "badge", "hint"} <= kinds)
        self.assertTrue(kinds & {"toggle", "quick"})
        self.assertIn("round", [row["event"] for row in document.design["rules"]])
        self.assertEqual(self.invoke("design", self.project, "--print").encode(), vp.source(document.design))

    def test_review_warnings_only_block_strict_mode(self):
        args = ("preflight", self.project, "--review")
        report = json.loads(self.invoke(*args, "--json"))
        self.assertTrue(report["ok"])
        self.assertGreater(report["counts"]["warning"], 0)
        self.assertIn("monster_hint", {issue["code"] for issue in report["issues"]})
        for stage in ("compile", "trialInstall", "inGame"):
            self.assertEqual(report["checks"][stage], "untested")
        self.assertEqual(json.loads(self.invoke(*args, "--strict", "--json", status=2)), report)
        self.assertIn("未编译", self.invoke(*args))
        self.assertFalse((self.project / "dist").exists())

    def test_review_rejects_source_drift_without_repairing_it(self):
        path = self.project / "Plugin.cs"
        changed = path.read_bytes() + b"// local edit"
        path.write_bytes(changed)
        report = json.loads(self.invoke("preflight", self.project, "--review", "--json", status=2))
        self.assertFalse(report["ok"])
        self.assertGreater(report["counts"]["error"], 0)
        self.assertEqual(path.read_bytes(), changed)

    def test_strict_review_accepts_information_without_requiring_a_build(self):
        # A fresh project lacks a ZIP. Model an info-only review without producing one.
        report = {"ok": True, "counts": {"error": 0, "warning": 0, "info": 1},
                  "issues": [{"level": "info", "code": "monster_hint", "message": "核对提示"}],
                  "checks": {"compile": "untested"}}
        with patch("community_sdk.preflight.review_project", return_value=report):
            output = self.invoke("preflight", self.project, "--review", "--strict", "--json")
        self.assertEqual(json.loads(output), report)


if __name__ == "__main__":
    unittest.main()
