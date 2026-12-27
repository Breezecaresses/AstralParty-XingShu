"""Static review using synthetic projects and ZIP fixtures. No compiler, game or real DLL."""
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from community_sdk import project, release, studio, visual_project
from community_sdk.preflight import format_review, review_project


class PublicationReview(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.folder = self.root / "示例"
        self.folder.mkdir()
        self.meta = visual_project.metadata("org.me.notice", "本地提醒", "星", "仅供离线测试", "1.2.0", ["windows"])
        self.save()
        self.entry = self.folder / "Plugin.cs"
        self.entry.write_text("// No code should be executed.", encoding="utf-8")
        for target in ("subprocess.Popen", "socket.create_connection", "os.system"):
            guard = patch(target, side_effect=AssertionError(target))
            guard.start()
            self.addCleanup(guard.stop)

    def save(self, **fields):
        (self.folder / "plugin.json").write_text(json.dumps({**self.meta, **fields}), encoding="utf-8")

    def design(self, controls, rules=()):
        layout = dict(schema=1, controls=controls, rules=list(rules))
        (self.folder / "design.json").write_text(json.dumps(layout), encoding="utf-8")
        self.entry.write_bytes(visual_project.source(layout))

    def fixture(self, path, *, assets=None, **fields):
        # Deliberately non-executable. Only the SDK's static envelope should be checked.
        data = b"MZfixture"
        meta = {**self.meta, **fields}
        name = project.assembly(meta)
        meta.update(assembly=name, file=name + ".dll", sha256=project.sha(data))
        path.parent.mkdir(exist_ok=True)
        with zipfile.ZipFile(path, "x") as archive:
            for file, body in {"plugin.json": json.dumps(meta), meta["file"]: data, **(assets or {})}.items():
                archive.writestr(meta["id"] + "/" + file, body)
        return path

    def snapshot(self):
        return {p.relative_to(self.root): (p.stat().st_mtime_ns, p.read_bytes() if p.is_file() else None)
                for p in self.root.rglob("*")}

    def review(self, **kwargs):
        before = self.snapshot()
        result = review_project(str(self.folder), **kwargs)
        self.assertEqual(self.snapshot(), before)
        json.dumps(result, ensure_ascii=False)
        self.assertNotIn(str(self.root), format_review(result))
        self.assertNotIn(self.root.name, str(result))
        self.assertEqual(result["ok"], result["counts"]["error"] == 0)
        self.assertEqual(sum(result["counts"].values()), len(result["issues"]))
        for key in ("compile", "trialInstall", "inGame"):
            self.assertEqual(result["checks"][key], "untested")
        return result

    @staticmethod
    def codes(report):
        return [item["code"] for item in report["issues"]]

    def test_existing_archive_is_read_only_without_loading_code(self):
        self.fixture(release.release_path(self.folder, self.meta))
        result = self.review()
        self.assertEqual(result["issues"], [])
        self.assertEqual(result["checks"]["archive"], "pass")
        self.assertIn("未编译", format_review(result))
        self.assertIn("org.me.notice", format_review(result))
        self.assertNotIn(self.meta["description"], str(result))

    def test_studio_review_only_requests_static_checks(self):
        project_path = self.root / "示例 & 测试"
        project_path.mkdir()
        (project_path / "plugin.json").write_bytes(b"{}")
        args = studio.command("sdk.py", "review", project=str(project_path), game="unrelated", recording="example")
        self.assertEqual(args[1:], ["-B", "-u", "sdk.py", "preflight", str(project_path), "--review"])
        for invalid in ("", str(self.root), str(project_path / "plugin.json")):
            with self.assertRaisesRegex(ValueError, "plugin.json"):
                studio.command("sdk.py", "review", project=invalid)
        review = format_review(self.review())
        self.assertIn("发布前检查", review)
        self.assertIn("请核对", review)
        self.assertIn("仅做静态检查", review)

    def test_sample_and_form_limits_are_advisory_in_utf16_units(self):
        self.save(id=release.SAMPLE_ID, author="Community", name="🎲" * 41, description="长" * 601)
        report = self.review()
        self.assertTrue(report["ok"])
        self.assertEqual(self.codes(report).count("submission"), 4)
        for keyword in ("示例 ID", "署名", "80", "600", "ZIP"):
            self.assertIn(keyword, format_review(report))
        self.save(name="🎲" * 40, author="高" * 40, description="字" * 600)
        self.assertNotIn("submission", self.codes(self.review()))

    def test_invalid_manifest_is_actionable_without_private_values(self):
        self.assertFalse(review_project(self.folder / "missing")["ok"])
        for bad, token in (({"id": "unityengine.demo"}, "id"), ({"version": "1.2"}, "version"),
                           ({"apiVersion": 2}, "apiVersion"), ({"platforms": ["linux"]}, "platforms"),
                           ({"secret-private": "not for output"}, "sha256")):
            with self.subTest(field=token):
                self.save(**bad)
                result = self.review()
                self.assertFalse(result["ok"])
                self.assertIn(token, format_review(result))
                self.assertNotIn("secret-private", str(result))
                self.assertNotIn("not for output", str(result))
        for raw in (b"{", b"\xff", b"[]" * 9000, b'{"a":1,"a":2}'):
            (self.folder / "plugin.json").write_bytes(raw)
            self.assertEqual(self.codes(self.review()), ["manifest"])

    def test_android_is_not_rejected_for_lack_of_desktop_deploy(self):
        self.save(platforms=["android"])
        result = self.review()
        self.assertTrue(result["ok"])
        self.assertIn("deployment", self.codes(result))
        self.assertEqual(result["issues"][-1]["level"], "info")

    def test_private_replay_is_blocked_without_disclosing_name_or_contents(self):
        self.save(author="Community")
        folder = self.folder / "assets"
        folder.mkdir()
        (folder / "private-token.json").write_bytes(b'{"meta":{"watchCode":"secret"},"steps":[]}')
        result = self.review()
        self.assertEqual(self.codes(result), ["replay_asset", "submission"])
        self.assertIn("fixtures/", format_review(result))
        for private in ("secret", "private-token", "watchCode"):
            self.assertNotIn(private, str(result))

    def test_sources_and_asset_rules_agree_with_package_inputs(self):
        self.entry.unlink()
        self.assertIn("sources", self.codes(self.review()))
        self.entry.write_text("// sample", encoding="utf-8")
        folder = self.folder / "assets"
        folder.mkdir()
        for name in ("extra.dll", "字" * 68 + ".txt", "voices/subdir/clip.wav"):
            with self.subTest(asset=name):
                asset = folder / name
                asset.parent.mkdir(exist_ok=True, parents=True)
                asset.write_bytes(b"data")
                self.assertIn("assets", self.codes(self.review()))
                asset.unlink()

    def test_handwritten_project_is_not_claimed_by_a_design_filename(self):
        (self.folder / "design.json").write_bytes(b"{}")
        self.assertTrue(self.review()["ok"])

    def test_designer_drift_and_missing_design_are_blocking(self):
        self.design([dict(kind="label", text="测试")])
        self.entry.write_text(self.entry.read_text(encoding="utf-8") + "// custom", encoding="utf-8")
        result = self.review()
        self.assertFalse(result["ok"])
        self.assertIn("设计与生成源码", format_review(result))
        (self.folder / "design.json").unlink()
        self.assertIn("缺少 design.json", format_review(self.review()))

    def test_layout_and_rule_advice_do_not_expose_captions(self):
        self.design([dict(kind="badge", scene="Battle", text="特别长的名字", when="x"),
                     dict(kind="banner", scene="RoomWait", text="[文字]", when="x"),
                     dict(kind="toggle", key="x", text="切换", default=True),
                     dict(kind="quick", key="y", text="快捷", default=False)],
                    [dict(event="turn", op="any", value=1, when="x", action="on", target="x", text="")])
        result = self.review()
        self.assertTrue(result["ok"])
        self.assertTrue({"caption", "plain_text", "unchanged", "settings_ui",
                         "quick_menu", "switch"} <= set(self.codes(result)))
        self.assertEqual(self.codes(result).count("caption"), 1)
        self.assertIn("控件 1", format_review(result))
        self.assertIn("规则 1", format_review(result))
        self.assertNotIn("特别长", str(result))
        self.design([dict(kind="button", text="重置")])
        self.assertIn("reset", self.codes(self.review()))

    def test_previous_release_uses_numeric_version_and_matching_identity(self):
        older = self.fixture(self.root / "old.zip", version="1.1.99")
        newer = self.fixture(self.root / "new.zip", version="1.10.0")
        other = self.fixture(self.root / "other.zip", id="org.me.other")
        self.fixture(release.release_path(self.folder, self.meta))
        self.assertEqual(self.review(previous=older)["counts"]["warning"], 0)
        result = self.review(previous=str(newer))
        self.assertTrue(result["ok"])
        self.assertIn("版本号", format_review(result))
        self.assertEqual(self.codes(self.review(previous=other)), ["previous_id"])
        self.assertFalse(self.review(previous=self.root / "absent.zip")["ok"])

    def test_hint_uses_its_own_width_and_reference_requirements(self):
        hint = dict(kind="hint", text="留意每次反击伤害", when="", tone="gold")
        self.design([hint])
        report = self.review()
        self.assertIn("monster_hint", self.codes(report))
        self.assertIn("游戏类型引用", format_review(report))
        for absent in ("caption", "settings_ui", "tone"):
            self.assertNotIn(absent, self.codes(report))
        self.design([dict(hint, text=hint["text"] + "值"),
                     dict(kind="banner", text="横幅", when="", scene="RoomWait", tone="mint")])
        report = self.review()
        self.assertIn("tone", self.codes(report))
        self.assertIn("caption", self.codes(report))
        self.assertTrue(report["ok"])

    def test_hint_normalization_and_clipping_are_distinct(self):
        self.design([dict(kind="hint", text="提醒\\", when="", tone="gold"),
                     dict(kind="hint", text="[提醒]超过八个汉字", when="", tone="mint"),
                     dict(kind="hint", text="提示…", when="", tone="plain")])
        report = self.review()
        messages = format_review(report)
        self.assertIn("shared_tape", self.codes(report))
        self.assertEqual(self.codes(report).count("plain_text"), 2)
        self.assertEqual(self.codes(report).count("caption"), 1)
        self.assertIn("控件 1 的特殊符号已转为全角", messages)
        self.assertIn("控件 2 的文字会被省略", messages)
        self.assertNotIn("控件 3", messages)

    def test_stale_data_is_blocking_but_timestamps_are_advisory(self):
        path = self.fixture(release.release_path(self.folder, self.meta))
        os.utime(path, (1000000000, 1000000000))
        result = self.review()
        self.assertTrue(result["ok"])
        self.assertIn("源码比发行包新", format_review(result))
        (self.folder / "assets").mkdir()
        (self.folder / "assets/sample.txt").write_bytes(b"x")
        self.assertEqual(self.codes(self.review()), ["stale_archive"])
        path.write_bytes(b"broken")
        self.assertEqual(self.codes(self.review()), ["archive"])

    def test_rejects_directory_in_place_of_archive_and_checks_parent_first(self):
        path = release.release_path(self.folder, self.meta)
        path.mkdir(parents=True)
        self.assertFalse(self.review()["ok"])
        path.rmdir()
        # A reparse point can exist even on PCs without permission to make symlinks.
        original = project.plain

        def guarded(candidate):
            if candidate == path.parent:
                raise ValueError("dist 联接点")
            return original(candidate)

        with patch.object(project, "plain", guarded), patch.object(
                release, "preflight", side_effect=AssertionError("followed an unsafe parent")):
            self.assertEqual(self.codes(self.review()), ["archive"])


if __name__ == "__main__":
    unittest.main()
