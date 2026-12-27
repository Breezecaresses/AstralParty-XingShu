"""Use empty stand-ins for every tool and DLL. No SDK commands or editors may execute."""
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import patch

import xingshu_sdk as cli
from community_sdk import environment as env, visual_project


class EnvironmentTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.profile = self.root / "prefs/tool/settings.json"
        self.project = self.root / "示例 & 项目"
        self.project.mkdir()
        (self.project / "plugin.json").write_text("{}")
        self.tools = self.root / "程序 & SDK"
        self.refs = self.root / "本机引用"
        self.search = [self.tools]
        self.mock(patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="", XINGSHU_SDK_REFS="", DOTNET_ROOT="",
                             XINGSHU_SDK_NO_GAME_REFS="1"))
        self.mock(patch.object(env, "_profile_file", return_value=self.profile))
        self.mock(patch.object(env, "_locations", return_value=[]))
        self.mock(patch.object(env, "_path_dirs", return_value=[]))
        self.mock(patch.object(env, "_sdk_dirs", side_effect=lambda: self.search))
        self.blocked = self.mock(patch.object(subprocess, "Popen", side_effect=AssertionError("unexpected launch")))

    def mock(self, patcher):
        self.addCleanup(patcher.stop)
        return patcher.start()

    @staticmethod
    def file(path):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.touch()
        path.chmod(0o700)
        return path

    def sdk(self, version="8.0.400", pack="8.0.7", root=None):
        root = root or self.tools
        self.file(root / env._HOST)
        self.file(root / "sdk" / version / "Roslyn/bincore/csc.dll")
        self.file(root / "packs/Microsoft.NETCore.App.Ref" / pack /
                  ("ref/net" + pack.split(".")[0] + ".0/System.Runtime.dll"))
        return root

    def libraries(self, root, ui=False):
        for name in env._BASE + (env._UI if ui else ()):
            self.file(root / (name + ".dll"))
        return root

    def cli(self, *args):
        with patch("sys.stdout", new=io.StringIO()) as output:
            cli.main(["env", *map(str, args), "--json"])
        self.assertNotIn(self.root.name, output.getvalue())
        self.assertNotIn(self.project.name, output.getvalue())
        return json.loads(output.getvalue())

    def test_only_stable_roslyn_and_matching_pack_are_reported(self):
        self.file(self.tools / env._HOST)
        self.assertIsNone(self.cli()["dotnet"])  # runtime alone
        self.sdk("9.0.100-preview", "9.0.1")
        self.sdk("7.0.400", "7.0.4")
        self.sdk("8.0.409", "8.0.9-preview")
        self.assertIsNone(self.cli()["dotnet"])
        self.sdk("8.0.30")
        report = self.cli()
        self.assertEqual(report["dotnet"], "8.0.409")
        self.assertEqual((report["compile"], report["game"]), ("untested", "untested"))
        self.assertFalse(self.profile.exists())
        self.blocked.assert_not_called()

    def test_save_uses_trusted_host_and_resets_to_original_search(self):
        portable = self.sdk("9.0.100", "9.0.1", self.root / "portable")
        self.sdk()
        self.assertEqual(self.cli("--dotnet", portable)["dotnet"], "9.0.100")
        self.assertEqual(self.cli()["dotnet"], "8.0.400")
        saved = self.cli("--save", "--dotnet", portable)
        self.assertEqual((saved["action"], saved["dotnet"]), ("saved", "9.0.100"))
        output = f"9.0.100 [{portable / 'sdk'}]\n"
        with patch.object(subprocess, "check_output", return_value=output) as probe:
            self.assertEqual(cli.select_sdk()[2], portable / "sdk/9.0.100")
            self.assertEqual(probe.call_args[0][0], [str(portable / env._HOST), "--list-sdks"])
        (portable / env._HOST).unlink()
        fallback = self.cli()
        self.assertTrue(fallback["sdkFallback"])
        self.assertEqual(fallback["dotnet"], "8.0.400")
        self.assertEqual(self.cli("--reset")["profile"], [])
        self.assertFalse(self.profile.exists())
        self.assertTrue((portable / "sdk").is_dir())

    def test_auto_selection_never_persists_project_data(self):
        self.sdk()
        self.libraries(self.project / "references")
        old = dict(os.environ)
        report = self.cli(self.project, "--save")
        self.assertEqual(report["profile"], ["dotnet"])
        self.assertEqual(report["referenceSource"], "项目目录")
        self.assertEqual(json.loads(self.profile.read_bytes()), {"dotnet": str(self.tools)})
        self.assertEqual(dict(os.environ), old)
        self.assertEqual(sorted(p.name for p in self.project.iterdir()), ["plugin.json", "references"])

    def test_reference_priority_matches_all_compiler_calls(self):
        self.sdk()
        self.libraries(self.refs)
        self.cli("--save", "--refs", self.refs)
        self.assertEqual(cli.references(self.project, None)[0].parent, self.refs)
        local = self.libraries(self.project / "references")
        self.assertTrue(self.cli(self.project)["refsOverridden"])
        self.assertEqual(cli.references(self.project, None)[0].parent, local)
        global_refs = self.libraries(self.root / "global")
        explicit = self.libraries(self.root / "explicit")
        with patch.dict(os.environ, XINGSHU_SDK_REFS=str(global_refs)):
            self.assertEqual(self.cli(self.project)["referenceSource"], "环境变量")
            self.assertEqual(cli.references(self.project, None)[0].parent, global_refs)
            self.assertEqual(cli.references(self.project, explicit)[0].parent, explicit)
            self.assertEqual(self.cli(self.project, "--refs", explicit)["referenceSource"], "参数")

    def test_implicit_project_matches_doctor_and_skips_unrelated_references(self):
        self.cli("--save", "--refs", self.libraries(self.refs))
        local = self.libraries(self.project / "references")
        previous = Path.cwd()
        try:
            os.chdir(self.project)
            self.assertEqual(self.cli()["referenceSource"], env.reference_source(Path.cwd(), None))
            self.assertEqual(self.cli()["referenceSource"], "项目目录")
            self.assertEqual(cli.references(Path.cwd(), None)[0].parent, local)
            with patch.dict(os.environ, XINGSHU_SDK_REFS=str(self.refs)):
                self.assertEqual(self.cli()["referenceSource"], "环境变量")
                self.assertEqual(self.cli("--refs", local)["referenceSource"], "参数")
            os.chdir(self.root)
            self.libraries(self.root / "references")
            self.assertEqual(self.cli()["referenceSource"], "本机偏好")
        finally:
            os.chdir(previous)

    @staticmethod
    def ui_status(report):
        return next(status for name, status, detail in env._rows(report) if name == "设置页发行")

    def test_settings_template_requires_ui_unknown_source_never_claims_optional(self):
        project = self.root / "设置页"
        cli.new_project(project, "org.example.ui", template="settings", show_commands=False)
        source = project / "Plugin.cs"
        text = source.read_text(encoding="utf-8-sig")
        self.libraries(project / "references")
        for raw in (source.read_bytes(), text.replace("\n", "\r\n").encode("utf-8-sig")):
            source.write_bytes(raw)
            report = self.cli(project)
            self.assertIs(report["uiRequired"], True)
            self.assertEqual(self.ui_status(report), "待配置")
        source.write_text("// XingShuCenterPluginHost.CreateLabel\n", encoding="utf-8")
        self.assertIsNone(self.cli(project)["uiRequired"])
        self.assertEqual(self.ui_status(self.cli(project)), "未判定")
        # A handwritten project can own an unrelated design file, even one
        # with the same shape. Only the designer can claim a project.
        design = project / "design.json"
        design.write_text(json.dumps(visual_project.starter(settings=True)), encoding="utf-8")
        self.assertEqual(self.ui_status(self.cli(project)), "未判定")
        source.unlink()
        self.file(project / "src/Extensions.cs")
        self.assertEqual(self.ui_status(self.cli(project)), "未判定")
        self.blocked.assert_not_called()

    def test_stale_saved_paths_can_be_repaired_independently(self):
        portable = self.sdk(root=self.root / "old sdk")
        self.sdk()
        self.cli("--save", "--dotnet", portable)
        portable.rename(self.root / "moved sdk")
        report = self.cli("--save", "--refs", self.libraries(self.refs))
        self.assertTrue(report["sdkFallback"])
        self.assertEqual(report["dotnet"], "8.0.400")
        self.assertEqual(env._load(), {"dotnet": str(portable), "refs": str(self.refs)})
        self.refs.rename(self.root / "moved refs")
        before = self.profile.read_bytes()
        with self.assertRaises((ValueError, OSError)):
            self.cli("--save", "--dotnet", self.tools, "--refs", self.refs)
        self.assertEqual(self.profile.read_bytes(), before)
        report = self.cli("--save", "--dotnet", self.tools)
        self.assertEqual(report["referenceSource"], "本机偏好")
        self.assertIn("XingShu.Runtime.dll", report["missingReferences"])
        self.assertEqual(env._load(), {"dotnet": str(self.tools), "refs": str(self.refs)})
        with patch("sys.stdout", new=io.StringIO()) as output:
            cli.main(["env", "--save"])
        self.assertIn("ide", output.getvalue())
        self.assertEqual(env._load()["refs"], str(self.refs))
        self.blocked.assert_not_called()

    def test_unchanged_sdk_draft_still_discovers_fallback(self):
        old = self.sdk(root=self.root / "portable")
        self.cli("--save", "--dotnet", old)
        old.rename(self.root / "moved sdk")
        self.sdk()
        for refs in ("", str(self.libraries(self.refs))):
            report, paths = env._diagnose(self.project, str(old), refs, draft=True)
            self.assertTrue(report["sdkFallback"])
            self.assertEqual(report["dotnet"], "8.0.400")
            self.assertEqual(paths["dotnet"], self.tools)
        self.assertIsNone(self.cli("--dotnet", old)["dotnet"])
        self.assertEqual(env._load(), {"dotnet": str(old)})

    def test_project_override_does_not_conceal_a_broken_default(self):
        self.cli("--save", "--refs", self.libraries(self.refs))
        local = self.libraries(self.project / "references", ui=True)
        self.refs.rename(self.root / "moved refs")
        report = self.cli(self.project)
        self.assertEqual(report["referenceSource"], "项目目录")
        self.assertEqual(report["missingReferences"], [])
        self.assertTrue(report["invalidOverriddenRefs"])
        self.assertIn(("默认发行引用", "待配置"), [(name, status) for name, status, _ in env._rows(report)])
        draft, paths = env._diagnose(self.project, "", str(self.root / "new"), draft=True)
        self.assertTrue(draft["invalidOverriddenRefs"])
        self.assertEqual(paths["refs"], local)
        repaired = self.libraries(self.root / "new")
        draft, _ = env._diagnose(self.project, "", str(repaired), draft=True)
        self.assertFalse(draft["invalidOverriddenRefs"])
        self.assertEqual(env._load(), {"refs": str(self.refs)})

    def test_ui_references_are_required_only_for_page_controls(self):
        self.libraries(self.refs)
        controls = [dict(kind="banner", text="提醒", scene="RoomWait", when=""),
                    dict(kind="slider", text="强度", key="amount", min=0, max=100, default=20),
                    dict(kind="button", text="重置"), dict(kind="quick", key="active", text="启用", default=False)]
        for control in controls:
            kind = control["kind"]
            needed = kind in ("slider", "button")
            meta = visual_project.metadata("org.example." + kind, "预检示例", "社区", "显示设置页面", "1.0.0", ["windows"])
            design = {"schema": 1, "controls": [control], "rules": []}
            project = visual_project.create(self.root / kind, meta, design)
            report = self.cli(project, "--refs", self.refs)
            self.assertEqual(report["uiRequired"], needed)
            self.assertEqual(self.ui_status(report), "待配置" if needed else "可选")
            self.assertIn("UnityEngine.UI.dll", report["missingUi"])
            self.assertEqual(report["missingReferences"], [])
            (project / visual_project.MARKER).unlink()
            self.assertEqual(self.cli(project, "--refs", self.refs)["uiRequired"], needed)
        path = project / "design.json"
        for raw in ("{", '{"schema":1,"controls":[null]}', '{"schema":1,"controls":[{"kind":"typo"}]}'):
            path.write_text(raw, encoding="utf-8")
            self.assertEqual(self.ui_status(self.cli(project)), "未判定")
        self.libraries(self.refs, ui=True)
        report = self.cli(project, "--refs", self.refs)
        self.assertIsNone(report["uiRequired"])
        self.assertEqual(report["missingUi"], [])
        self.assertEqual(report["compile"], "untested")

    def test_project_specific_guidance_distinguishes_game_colour_and_page_files(self):
        import queue
        from community_sdk import game_references
        project = self.root / "场景设计"
        meta = visual_project.metadata("org.example.scene", "预检示例", "社区", "显示提示", "1.0.0", ["windows"])
        design = visual_project.starter(hint=True, badge=True)
        visual_project.create(project, meta, design)
        self.libraries(project / "references")

        def scan():
            sink = queue.SimpleQueue()
            with patch.object(game_references, "probe", side_effect=AssertionError("must not mix installations")):
                env._scan_environment(sink, project, None, {}, False, False)
            report, paths, rows = sink.get_nowait()
            self.assertEqual(report["compile"], "untested")
            self.assertEqual(paths["refs"], project / "references")
            self.assertNotIn("design", report)
            return rows[0]

        name, status, detail = scan()
        self.assertEqual((name, status), ("设计引用", "待配置"))
        self.assertIn("AstralParty.Runtime.dll", detail)
        self.assertNotIn("UnityEngine", detail)  # Hint inks use inline markup.
        self.file(project / "references/AstralParty.Runtime.dll")
        self.assertEqual(scan()[1], "已检测")
        design["controls"][1]["tone"] = "mint"
        visual_project.load(project).save(design)
        self.assertIn("UnityEngine.CoreModule.dll", scan()[2])
        self.file(project / "references/UnityEngine.CoreModule.dll")
        self.assertEqual(scan()[1], "已检测")
        design["controls"].append({"kind": "label", "text": "已启用"})
        visual_project.load(project).save(design)
        self.assertIn("UnityEngine.UI.dll", scan()[2])
        self.libraries(project / "references", ui=True)
        self.assertEqual(scan()[1], "已检测")
        self.blocked.assert_not_called()

    def test_draft_missing_files_are_grouped_by_usage_once_without_overriding_saved_paths(self):
        import queue
        project = self.root / "界面与场景"
        meta = visual_project.metadata("org.example.panels", "依赖", "社区", "窗口检查", "1.0.0", ["windows"])
        design = visual_project.starter(hint=True, settings=True)
        next(c for c in design["controls"] if c["kind"] == "banner")["tone"] = "mint"
        visual_project.create(project, meta, design)
        saved = self.libraries(self.refs, ui=True)
        self.cli("--save", "--refs", saved)
        before = self.profile.read_bytes()
        proposed = self.libraries(self.root / "临时目录")
        sink = queue.SimpleQueue()
        env._scan_environment(sink, project, None, {"refs": str(proposed)}, True, False)
        report, paths, rows = sink.get_nowait()
        self.assertEqual(paths["refs"], proposed)
        self.assertEqual(report["referenceSource"], "草稿目录")
        self.assertFalse(report["refsOverridden"])
        self.assertEqual(rows[0][:2], ("设计引用", "待配置"))
        detail = rows[0][2]
        self.assertIn("缺少 5 项", detail)
        self.assertIn("怪物提示    AstralParty.Runtime.dll", detail)
        self.assertIn("自定义配色、设置页    UnityEngine.CoreModule.dll", detail)
        self.assertEqual(len(detail.splitlines()), 6)
        for name in [*report["missingUi"], "AstralParty.Runtime.dll"]:
            self.assertEqual(sum(row[2].count(name) for row in rows), 1)
        self.assertEqual(self.profile.read_bytes(), before)
        original, _ = env._diagnose(project, "", str(saved), draft=True)
        self.assertEqual(original["referenceSource"], "本机偏好")
        self.blocked.assert_not_called()

    def test_unsynced_interrupted_and_invalid_design_never_claim_release_readiness(self):
        project = self.root / "设计"
        meta = visual_project.metadata("org.example.guide", "示例", "社区", "显示提示", "1.0.0", ["windows"])
        visual_project.create(project, meta, visual_project.starter(hint=True))
        report = self.cli(project)
        def current():
            return env._design_row(env._project_usage(project), report, None)
        self.assertEqual(current()[1], "待配置")
        (project / visual_project.LOCK).mkdir()
        self.assertIn("备份", current()[2])
        (project / visual_project.LOCK).rmdir()
        (project / "Plugin.cs").write_text("// external edit", encoding="utf-8")
        self.assertIn("尚未同步", current()[2])
        (project / "design.json").write_text("{", encoding="utf-8")
        self.assertIn("发布前检查", current()[2])
        self.assertIsNone(env._design_row(env._project_usage(self.project), report, None))
        self.assertIsNone(env._design_row(env._project_usage(None), report, None))
        self.assertEqual((project / "Plugin.cs").read_text(encoding="utf-8"), "// external edit")

    def test_auto_contracts_apply_to_matched_game_only_and_never_fill_missing_host(self):
        report = self.cli(self.project)
        report.update(basicFramework=True)
        self.assertEqual(env._design_row(env._Usage(page=False), report, None)[1], "基础模式")
        self.assertEqual(env._design_row(env._Usage(page=False, hints=True), report, None)[1], "待配置")
        usage = env._Usage(page=True, hints=True, colours=True)
        report.update(gameReferences=["AstralParty.Runtime.dll", "UnityEngine.CoreModule.dll"],
                      sdkUiContracts=["UnityEngine.UI"], missingUi=["UnityEngine.UI.dll"])
        self.assertIn("XingShu.Runtime.dll", env._design_row(usage, report, None)[2])
        report["missingReferences"] = []
        self.assertEqual(env._design_row(usage, report, None)[1], "按需补齐")
        self.assertEqual(report["compile"], "untested")

    def test_invalid_save_preserves_previous_preferences(self):
        self.sdk()
        self.cli("--save")
        before = self.profile.read_bytes()
        for option, path in (("--dotnet", "relative"), ("--dotnet", self.project),
                             ("--refs", self.root), ("--dotnet", self.root)):
            with self.subTest(path=path, option=option), self.assertRaises((ValueError, OSError)):
                self.cli("--save", option, path)
            self.assertEqual(self.profile.read_bytes(), before)
        with patch.object(Path, "replace", side_effect=PermissionError("busy")), self.assertRaises(OSError):
            self.cli("--save", "--dotnet", self.tools)
        self.assertEqual(self.profile.read_bytes(), before)
        self.assertEqual(list(self.profile.parent.iterdir()), [self.profile])

    def test_malformed_profile_is_recoverable_without_using_untrusted_paths(self):
        self.profile.parent.mkdir(parents=True)
        for content in ('{"dotnet":"."}', '["test"]', '{"refs":"x","refs":"y"}', "!" * 35000):
            self.profile.write_text(content)
            with self.assertRaisesRegex(ValueError, "env --reset"):
                self.cli()
            self.assertEqual(self.cli("--reset")["action"], "reset")
        self.sdk()
        self.cli("--save")
        other = self.root / "user-file"
        os.link(self.profile, other)
        with self.assertRaises(ValueError):
            self.cli("--reset")
        self.assertTrue(self.profile.exists())
        self.assertEqual(self.profile.read_bytes(), other.read_bytes())

    def test_isolation_ignores_saved_data_without_removing_it(self):
        self.sdk()
        self.cli("--save")
        with patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1"):
            self.assertEqual(self.cli()["profile"], [])
            with self.assertRaises(ValueError):
                self.cli("--reset")
        self.assertEqual(self.cli()["profile"], ["dotnet"])

    def test_project_dotnet_and_editor_are_not_discovered_or_saved(self):
        injection = self.sdk(root=self.project / "tools")
        self.search[:] = [injection]
        self.assertEqual(list(env.sdk_roots()), [])
        self.assertIsNone(self.cli(self.project)["dotnet"])
        with self.assertRaises(ValueError):
            self.cli("--save", "--dotnet", injection)
        local_editor = self.file(injection / ("Code.exe" if os.name == "nt" else "code"))
        with patch.object(env, "_path_dirs", return_value=[injection]):
            self.assertNotIn(local_editor, env.editors().values())
        with patch.object(env, "editors", return_value={"VS Code": local_editor}), self.assertRaises(ValueError):
            env.open_editor(self.project, "VS Code")
        self.blocked.assert_not_called()

    def test_editor_uses_explicit_executable_and_arguments_only(self):
        exe = self.file(self.tools / ("Code.exe" if os.name == "nt" else "code"))
        with patch.object(env, "_path_dirs", return_value=[self.tools]):
            self.assertEqual(env.editors().get("VS Code"), exe)
        with patch.object(env, "editors", return_value={"VS Code": exe, "Rider": exe}), \
                patch.object(subprocess, "Popen") as start:
            with self.assertRaises(ValueError):
                env.open_editor(self.project, "other")
            start.assert_not_called()
            env.open_editor(self.project, "VS Code")
            start.assert_called_once_with([str(exe), str(self.project)], cwd=self.tools, shell=False)
            csproj = self.file(self.project / "XingShu.Plugin.csproj")
            env.open_editor(self.project, "Rider")
            self.assertEqual(start.call_args.args[0], [str(exe), str(csproj)])

    def test_draft_does_not_override_project_references_or_reuse_cleared_values(self):
        self.sdk()
        self.libraries(self.refs)
        self.cli("--save", "--refs", self.refs, "--dotnet", self.tools)
        self.search.clear()
        before = self.profile.read_bytes()
        report, _ = env._diagnose(self.project, "", "", draft=True)
        self.assertIsNone(report["dotnet"])
        self.assertEqual(report["referenceSource"], "自动")
        local = self.libraries(self.project / "references")
        report, paths = env._diagnose(self.project, str(self.tools), str(self.refs), draft=True)
        self.assertEqual(paths["refs"], local)
        self.assertTrue(report["refsOverridden"])
        self.assertEqual(self.profile.read_bytes(), before)

    def hidden_window(self, exercise, confirmations, *, errors=0, project=True):
        try:
            import tkinter as tk
            from tkinter import ttk
        except ImportError:
            self.skipTest("Tk unavailable")
        try:
            parent = tk.Tk()
        except tk.TclError:
            self.skipTest("Desktop session unavailable")
        self.addCleanup(parent.destroy)
        parent.withdraw()
        parent.overrideredirect(True)
        parent.attributes("-alpha", 0.0)
        parent.tk.call("tk", "scaling", 192 / 72)
        style = ttk.Style(parent)
        style.theme_use("clam")
        style.configure(".", font=("Microsoft YaHei UI", 10))
        style.configure("TButton", width=0, padding=(10, 3))
        parent.deiconify()
        parent.update()
        child = tk.Toplevel(parent)
        child.withdraw()
        child.overrideredirect(True)
        child.attributes("-alpha", 0.0)
        child.deiconify()
        self.sdk()

        def nodes(widget):
            for sub in widget.winfo_children():
                yield sub
                yield from nodes(sub)

        def verify(window):
            window.geometry("550x445")
            parent.update()
            buttons = {}
            for button in (w for w in nodes(child) if isinstance(w, ttk.Button)):
                buttons[button["text"]] = button
                self.assertTrue(button.winfo_ismapped())
                self.assertGreaterEqual(button.winfo_width(), button.winfo_reqwidth(), button["text"])
                self.assertLessEqual(button.winfo_x() + button.winfo_width(), button.master.winfo_width())
            output = next(w for w in nodes(child) if isinstance(w, tk.Text))
            self.assertGreaterEqual(output.winfo_height(), 48)
            def read_output():
                until = time.monotonic() + 5
                while "正在检查 SDK" in output.get("1.0", "end") and time.monotonic() < until:
                    parent.update()
                    time.sleep(.01)
                return output.get("1.0", "end")

            self.assertIn("8.0.400", read_output())
            fields = [w for w in nodes(child) if isinstance(w, ttk.Entry)]
            self.assertTrue(all(w.winfo_width() > 80 for w in fields))
            labels = [w for w in nodes(child) if isinstance(w, ttk.Label)]
            exercise(buttons, fields, read_output, labels)
            buttons["关闭"].invoke()

        with patch.object(tk, "Toplevel", return_value=child), \
                patch.object(parent, "wait_window", side_effect=verify), \
                patch("tkinter.messagebox.askyesno", side_effect=confirmations), \
                patch("tkinter.messagebox.showerror") as error:
            env.open_environment(parent, self.project if project else None)
            self.assertEqual(error.call_count, errors, error.call_args_list)
        self.assertIsNone(parent.grab_current())
        self.blocked.assert_not_called()

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout")
    def test_hidden_window_detect_confirm_save_reset_and_close(self):
        def exercise(buttons, fields, output, labels):
            buttons["自动选择 SDK"].invoke()
            self.assertTrue(buttons["保存偏好"].instate(["disabled"]))
            self.assertIn("8.0.400", output())
            self.assertFalse(buttons["保存偏好"].instate(["disabled"]))
            self.assertEqual(fields[0].get(), str(self.tools))
            buttons["重新检查"].invoke()
            buttons["保存偏好"].invoke()
            self.assertFalse(self.profile.exists())
            buttons["保存偏好"].invoke()
            self.assertEqual(env._load(), {"dotnet": str(self.tools)})
            self.assertTrue(any("ide" in str(label["text"]) for label in labels))
            buttons["清除偏好"].invoke()
            self.assertFalse(self.profile.exists())

        self.hidden_window(exercise, [False, True, True])

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout")
    def test_hidden_window_recheck_draft_clear_one_path_and_external_change(self):
        old = self.sdk(root=self.root / "portable")
        self.cli("--save", "--dotnet", old)
        old.rename(self.root / "moved sdk")
        self.libraries(self.refs)

        def exercise(buttons, fields, output, labels):
            sdk, refs = fields
            self.assertEqual(sdk.get(), str(old))
            self.assertIn(str(self.tools), output())
            self.assertIn("已保存的 SDK 不可用", output())
            before = output()
            buttons["重新检查"].invoke()
            self.assertEqual(output(), before)
            refs.insert(0, str(self.refs))
            buttons["重新检查"].invoke()
            self.assertIn("草稿", output())
            self.assertIn("8.0.400", output())
            self.assertIn(str(self.refs), output())
            self.assertEqual(env._load(), {"dotnet": str(old)})
            buttons["保存偏好"].invoke()
            self.assertEqual(env._load(), {"dotnet": str(old), "refs": str(self.refs)})
            self.assertNotIn("草稿", output())
            sdk.delete(0, "end")
            buttons["保存偏好"].invoke()
            self.assertEqual(env._load(), {"refs": str(self.refs)})
            self.cli("--save", "--dotnet", self.tools)
            refs.delete(0, "end")
            buttons["保存偏好"].invoke()
            self.assertEqual(env._load(), {"dotnet": str(self.tools), "refs": str(self.refs)})

        self.hidden_window(exercise, [True, True, True], errors=1)

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout")
    def test_empty_studio_field_ignores_cwd_and_does_not_clear_newer_preferences(self):
        self.libraries(self.project / "references")

        def exercise(buttons, fields, output, labels):
            self.assertIn("检查全局环境", output())
            self.assertNotIn(str(self.project), output())
            env._save(None, self.tools, None)
            buttons["清除偏好"].invoke()
            self.assertEqual(env._load(), {"dotnet": str(self.tools)})

        with patch.object(Path, "cwd", return_value=self.project):
            self.hidden_window(exercise, [True], errors=1, project=False)

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout")
    def test_rescan_drops_stale_worker_and_recovers_from_failure(self):
        from community_sdk import game_references
        entered, release, completed = threading.Event(), threading.Event(), threading.Event()
        self.libraries(self.refs)

        def slow(*args):
            entered.set()
            release.wait(5)
            completed.set()
            return game_references.Selection(notice="过期结果")

        def exercise(buttons, fields, output, labels):
            with patch.dict(os.environ, XINGSHU_SDK_NO_GAME_REFS="0"), \
                    patch.object(game_references, "probe", side_effect=slow):
                try:
                    buttons["重新检查"].invoke()
                    until = time.monotonic() + 3
                    while not entered.wait(.01) and time.monotonic() < until:
                        fields[1].update()
                    self.assertTrue(entered.is_set())
                    fields[1].insert(0, str(self.refs))
                    self.assertNotIn("8.0.400", output())
                    buttons["重新检查"].invoke()
                    self.assertIn(str(self.refs), output())
                finally:
                    release.set()
                self.assertTrue(completed.wait(2))
            fields[1].delete(0, "end")
            with patch.object(game_references, "probe", side_effect=RuntimeError("模拟扫描中断")):
                buttons["重新检查"].invoke()
                self.assertIn("模拟扫描中断", output())
            with patch.object(game_references, "probe", return_value=game_references.Selection(notice="最新结果")):
                buttons["重新检查"].invoke()
                self.assertIn("最新结果", output())
                self.assertNotIn("过期结果", output())

        self.hidden_window(exercise, [])


if __name__ == "__main__":
    unittest.main()
