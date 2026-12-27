"""CLI and desktop workflow contracts. Mock all compilation and execution paths."""
import io
import json
import re
import subprocess
import sys
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import patch

import xingshu_sdk as cli
from community_sdk import deploy, studio


class DevToolsTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.project = self.root / "示例 项目 & 子目录"
        self.game = self.root / "模拟游戏"
        self.recording = cli.SDK / "examples/replay.json"
        cli.new_project(self.project, "org.demo.events", template="events", show_commands=False)
        self.meta = cli.devtools.read_identity(self.project)
        self.fake = patch.object(cli, "Compiler")
        self.addCleanup(self.fake.stop)
        self.compiler = self.fake.start()

    @staticmethod
    def invoke(*args):
        with patch("sys.stdout", new=io.StringIO()) as stream:
            cli.main(list(map(str, args)))
            return stream.getvalue()

    def test_scaffold_keeps_local_recordings_out_of_source_control(self):
        ignores = (self.project / ".gitignore").read_text(encoding="utf-8").splitlines()
        for rule in ("/fixtures/", "*.rep", "xingshu-analysis-*.json", "/references/"):
            self.assertIn(rule, ignores)
        readme = (self.project / "README.md").read_text(encoding="utf-8")
        self.assertIn('studio "."', readme)
        self.assertIn('回合 2', readme)
        self.assertIn('studio "' + str(self.project) + '"', cli.commands(self.project, False))

    def test_studio_subprocess_text_has_only_tk_newlines(self):
        raw = "提示 · 第一行\r\n第二行\n第三行\r\n".encode()
        self.assertEqual(studio._bounded_output(io.BytesIO(raw)), "提示 · 第一行\n第二行\n第三行\n")

    def test_preview_filters_and_never_loads_plugins(self):
        result = json.loads(self.invoke("replay", self.recording, "--from-round", 2, "--json"))
        self.assertEqual(result["eventCount"], 3)
        self.assertNotIn("events", result)
        self.assertEqual(result["counts"], dict(RoundStarted=1, ActionActorChanged=1, SkillUsed=1))
        self.assertIn("参与者 2", self.invoke("replay", self.recording, "--events"))
        self.compiler.assert_not_called()

    def test_only_explicit_run_and_apply_are_accepted(self):
        for args in (["deploy", self.project, "--game", self.game, "--app"],
                     ["replay", self.recording, "--ru", self.project],
                     ["replay", self.recording, "--run", self.project, "--json"]):
            with self.subTest(args=args), patch("sys.stderr", new=io.StringIO()), self.assertRaises(SystemExit):
                self.invoke(*args)
        with self.assertRaises(ValueError):
            self.invoke("replay", self.recording, "--expect-log", "回合 2")
        self.compiler.assert_not_called()

    def test_replay_only_passes_anonymous_selected_events(self):
        report = json.loads(self.recording.read_text(encoding="utf-8"))
        report["steps"][1].update(actorPid="private-user-id", title="private-title")
        path = self.root / "private-file.json"
        path.write_text(json.dumps(report), encoding="utf-8")
        with patch.object(cli, "smoke") as runner:
            self.invoke("replay", path, "--to-round", 1, "--platform", "both", "--run", self.project,
                        "--expect-log", "回合 1", "--events")
        self.assertEqual(runner.call_args.kwargs["platforms"], ("desktop", "mobile"))
        recording = runner.call_args.kwargs["replay"]
        self.assertNotIn("private-", json.dumps(recording))
        self.assertEqual(recording["expectedLog"], "回合 1")
        self.assertTrue(recording["trace"])
        self.assertEqual([e["index"] for e in recording["events"]], [0, 1, 2])

    def test_smoke_receives_a_private_copy_for_each_platform(self):
        runner = self.compiler.return_value
        fixture = self.root / "fake.dll"
        fixture.write_bytes(b"fixture")
        runner.build.side_effect = [self.root / "Smoke.dll", fixture]
        event = {"index": 1, "type": "ActionActorChanged", "actor": 2, "round": 1, "skill": 0}
        payload = {"trace": True, "events": [event], "expectedLog": None}
        def log(work, exe, dll, pid, version, plugins, platform, path, timeout):
            self.assertEqual(path.parent, self.root / platform)
            self.assertEqual(json.loads(path.read_bytes()), payload)
            path.write_bytes(b"changed")
        runner.run.side_effect = log
        with patch("sys.stdout", new=io.StringIO()):
            cli.smoke(runner, self.root, self.meta, [], host="fake", replay=payload)
        self.assertEqual(runner.run.call_count, 2)

    def test_platform_failures_are_independent_and_reported_together(self):
        stub = self.root / "stub.dll"
        stub.write_bytes(b"fixture")
        for i, failures in enumerate([(ValueError("first"), None),
                                      (None, OSError("second")),
                                      (subprocess.TimeoutExpired("fake", 90), ValueError("second"))]):
            with self.subTest(case=i), patch("sys.stdout", new=io.StringIO()):
                runner = self.compiler.return_value
                runner.run.reset_mock()
                runner.build.side_effect = [self.root / "Smoke.dll", stub]
                runner.run.side_effect = failures
                with self.assertRaises(cli.SdkProblem) as failure:
                    cli.smoke(runner, self.root / str(i), self.meta, [], host="fake", replay={"events": []})
                self.assertEqual(failure.exception.code, "simulation_failed")
                self.assertEqual([x.args[6] for x in runner.run.call_args_list], ["desktop", "mobile"])
                for platform, error in zip(("desktop", "mobile"), failures):
                    self.assertIn(f"[{platform}] " + (f"失败 · {error}" if error else "通过"), str(failure.exception))

    def test_bounded_preview_keeps_summary_warnings_and_whole_rows(self):
        path = self.root / "长回放.json"
        data = {"meta": {"modeId": 5}, "steps": [
            {"index": i, "round": 1, "kind": "turn" if i else "skill", "actorPid": "A"} for i in range(5001)]}
        path.write_text(json.dumps(data), encoding="utf-8")
        args = studio.command(Path(cli.__file__), "inspect", recording=str(path))
        code, text = studio.run_command(args)
        self.assertEqual(code, 0, text[:500])
        self.assertIn("PVP", text)
        self.assertIn("5000 个事件", text)
        self.assertIn("提示 ·", text)
        self.assertIn("未执行插件", text)
        self.assertNotIn("\ufffd", text)
        removed = int(re.search(r"已省略 (\d+) 行", text)[1])
        rows = [line for line in text.splitlines() if line.startswith("#")]
        self.assertEqual(removed + len(rows), 5000)
        self.assertIn("#5000 ·", rows[-1])
        huge = io.BytesIO(("摘要\n" + "中" * 1000 + "\n结束").encode())
        limited = studio._bounded_output(huge, 128)
        self.assertTrue(limited.startswith("摘要\n"))
        self.assertTrue(limited.endswith("结束"))
        self.assertIn("已省略 1 行", limited)
        self.compiler.assert_not_called()

    def test_long_second_platform_keeps_first_failure(self):
        trace = "步骤 #123 · 第 30 轮 · RoundStarted\n" * 1000
        text = studio._bounded_output(io.BytesIO((
            "PVE · 1000 个事件\n" + trace + "[error] primary\n"
            "[XingShu Engine] Event handler error (RoundStarted): handler failed\nFAIL [desktop] 步骤 #999\n"
            "   ---> secondary\n[mobile #1]\n" + trace + "PASS mobile\n").encode()), 8192)
        for marker in ("PVE", "[error] primary", "handler failed", "FAIL [desktop] 步骤 #999", "secondary", "PASS mobile"):
            self.assertIn(marker, text)

    def test_studio_follow_keeps_activation_until_project_changes(self):
        view = studio._LogView()
        pid = self.meta["id"]
        log = self.root / "session.log"
        options = dict(log=log, tail=2)
        stamp = "[2026-01-03 04:05:06.789] "
        log.write_text(stamp + f"[XingShuPluginEngine] 外部插件已激活: {pid} (1.1.0, asm={pid}.v1_1_0)\n",
                       encoding="utf-8")
        self.assertEqual(view.snapshot(self.project, True, options)["runtime"]["state"], "activated")
        for i in range(10):
            with log.open("a", encoding="utf-8") as stream:
                stream.write(("x" * 550 + "\n") * 100 + stamp + f"[Plugin:{pid}] event{i}\n")
            report = view.snapshot(self.project, True, options)
            self.assertEqual(report["runtime"]["state"], "activated")
            self.assertLessEqual(len(report["events"]), 2)
        self.assertEqual(report["events"][-1]["message"], "event9")
        self.assertEqual(view.snapshot(self.project, False, options)["runtime"]["state"], "unknown")
        view.snapshot(self.project, True, options)
        self.meta = {"id": "org.demo.changed", "description": ""}
        (self.project / "plugin.json").write_text(json.dumps(self.meta), encoding="utf-8")
        fresh = view.snapshot(self.project, True, options)
        self.assertEqual(fresh["id"], "org.demo.changed")
        self.assertEqual(fresh["events"], [])

    def test_deploy_defaults_to_preview_and_never_publishes(self):
        with patch.object(cli, "build_zip", return_value=self.root / "verified.zip") as build, \
                patch.object(deploy, "deploy", return_value={"applied": False}) as action:
            result = json.loads(self.invoke("deploy", self.project, "--game", self.game, "--json"))
        self.assertFalse(result["applied"])
        self.assertTrue(build.called)
        self.assertEqual(action.call_args.args, (self.game, self.project, self.meta, build.return_value))
        self.assertFalse(action.call_args.kwargs["apply"])
        self.assertFalse((self.project / "dist").exists())

    def test_restore_with_broken_sources_needs_no_compiler(self):
        (self.project / "Plugin.cs").write_bytes(b"broken")
        config = self.project / "plugin.json"
        config.write_text(json.dumps(dict(self.meta, description="")), encoding="utf-8")
        with patch.object(deploy, "deploy", return_value={"applied": True}) as undo:
            result = self.invoke("deploy", self.project, "--game", self.game, "--json", "--restore", "--apply")
        self.assertTrue(json.loads(result)["applied"])
        undo.assert_called_once_with(self.game, self.project, {"id": self.meta["id"]}, None, apply=True, restore=True)
        config.write_text('{"id":"../other"}', encoding="utf-8")
        with patch.object(deploy, "deploy") as undo, self.assertRaises(ValueError):
            cli.prepare_deployment(self.project, self.game, restore=True, apply=True)
        undo.assert_not_called()
        self.compiler.assert_not_called()

    def test_deploy_platform_checked_before_compiler(self):
        self.meta["platforms"] = ["android"]
        (self.project / "plugin.json").write_text(json.dumps(self.meta), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "windows"):
            self.invoke("deploy", self.project, "--game", self.game, "--apply")
        self.compiler.assert_not_called()

    def test_studio_dispatch_keeps_paths_literal_and_previews_read_only(self):
        script = cli.TOOLS / "xingshu_sdk.py"
        for path in (self.project / "plugin.json", self.root, self.root / "missing"):
            with self.assertRaisesRegex(ValueError, "上级目录"):
                studio.command(script, "check", project=str(path))
        self.assertEqual(studio.command(script, "check", project=str(self.project))[-2:], ["check", str(self.project)])
        args = studio.command(script, "test", project=str(self.project))
        self.assertIn(str(self.project), args)
        self.assertNotIn("--apply", args)
        args = studio.command(script, "inspect", recording=str(self.recording), first="2")
        self.assertNotIn("--run", args)
        self.assertIn("--events", args)
        with self.assertRaises(ValueError):
            studio.command(script, "deploy", project="x")
        with self.assertRaises(ValueError):
            studio.command(script, "inspect", recording="sample", first="--run")
        self.compiler.assert_not_called()

    def test_cli_mistaken_manifest_is_not_compiled_and_zip_still_verifies(self):
        with self.assertRaisesRegex(ValueError, "上级目录"):
            self.invoke("check", self.project / "plugin.json")
        self.compiler.assert_not_called()
        archive = self.root / "sample.zip"
        archive.write_bytes(b"PK\x05\x06" + bytes(18))  # Empty ZIP, verifier mocked.
        with patch.object(cli, "verify") as verify:
            self.invoke("check", archive)
        self.assertEqual(verify.call_args.args[-1], archive)
        self.assertTrue(verify.call_args.kwargs["stage"])

    def test_studio_entry_does_not_invoke_a_build(self):
        with patch.object(studio, "open_studio") as open_ui:
            self.invoke("studio", self.project, "--game", self.game)
        open_ui.assert_called_once_with(Path(cli.__file__).absolute(), self.project, self.game, cli.prepare_deployment)
        self.compiler.assert_not_called()

    def test_confirm_can_cancel_undo_and_uses_disk_plan(self):
        preview = {"plan": "record", "action": "remove", "blocked": None}
        with patch.object(deploy, "deploy", return_value=preview) as call:
            result = cli.prepare_deployment(self.project, self.game, restore=True, apply=True, confirm=lambda p: False)
            self.assertEqual(result, preview)
            call.assert_called_once_with(self.game, self.project, {"id": self.meta["id"]}, None, apply=False, restore=True)
        with patch.object(deploy, "deploy", return_value=preview) as call:
            cli.prepare_deployment(self.project, self.game, restore=True, apply=True, confirm=lambda p: True)
            self.assertEqual(call.call_count, 2)
            self.assertEqual(call.call_args.kwargs, {"expected": "record", "apply": True, "restore": True})
        self.compiler.assert_not_called()

    def test_same_verified_artifact_is_used_after_confirmation(self):
        plan = {"plan": "record", "action": "install", "blocked": None}
        with patch.object(deploy, "deploy", return_value=plan) as call, \
                patch.object(cli, "build_zip", return_value=self.root / "verified.zip") as build:
            cli.prepare_deployment(self.project, self.game, apply=True, confirm=lambda p: True)
            self.assertEqual(build.call_count, 1)
            self.assertEqual(call.call_args_list[0].args, call.call_args_list[1].args)
            self.assertEqual(call.call_args.kwargs, {"expected": "record", "apply": True})

    def test_deployment_outcomes_and_user_file_disclosure(self):
        plan = dict(id="org.sample.test", action="remove", extraFiles=1, extraDirectories=2, applied=False,
                    blocked=None, backup="archive/example", changes=dict(added=[], modified=[], removed=[]))
        self.assertEqual(studio._deployment_outcome(plan, True), "已预览，未写入")
        self.assertEqual(studio._deployment_outcome(plan, False), "已取消")
        text = cli.devtools.describe_deployment(plan, studio=True)
        self.assertIn("1 个用户文件、2 个用户目录", text)
        self.assertIn("移至备份目录", text)
        self.assertIn("archive/example", text)
        self.assertEqual(studio._deployment_outcome(dict(plan, applied=True), False), 0)
        plan["action"] = "unchanged"
        self.assertEqual(studio._deployment_outcome(plan, False), "内容一致，未写入")
        self.assertEqual(studio._deployment_outcome(dict(plan, blocked="进程运行中"), False), "已阻止写入")

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout and interaction")
    def test_try_scene_and_invalidate_previous_project_results(self):
        try:
            import tkinter as tk
            from tkinter import ttk
            from community_sdk import designer, environment
            from test_sdk_visual_editor import walk, reveal
            win = tk.Tk()
        except ImportError:
            self.skipTest("Tk not installed")
        except tk.TclError:
            self.skipTest("Desktop unavailable")
        win.withdraw()
        win.attributes("-alpha", 0)
        errors = []
        win.report_callback_exception = lambda kind, exc, tb: errors.append(str(exc))
        before = set(self.root.rglob("*"))
        examples = []

        def demo(dialog):
            reveal(dialog)
            scenes = {w["text"]: w for w in walk(dialog) if isinstance(w, tk.Radiobutton)}
            for name in ("等待房间", "选择角色", "合作对局"):
                scenes[name].invoke()
                dialog.update()
                examples.append(name)
            dialog.destroy()

        def exercise():
            reveal(win)
            widgets = list(walk(win))
            buttons = {w["text"]: w for w in widgets if isinstance(w, ttk.Button)}
            project, game = [w for w in widgets if type(w) is ttk.Entry][:2]
            output = next(w for w in widgets if isinstance(w, tk.Text))
            self.assertTrue(buttons["体验场景预览"].winfo_ismapped())
            self.assertTrue(buttons["发布前检查"].instate(["disabled"]))
            buttons["体验场景预览"].invoke()
            self.assertEqual(len(examples), 3)
            self.assertEqual(project.get(), "")
            self.assertEqual(before, set(self.root.rglob("*")))
            with patch.object(designer, "wizard", return_value=self.project), \
                    patch.object(designer, "design_project", return_value=True):
                buttons["新建项目"].invoke()
                win.update()
                self.assertIn("已同步", output.get("1.0", "end"))
                self.assertFalse(buttons["发布前检查"].instate(["disabled"]))
                self.assertTrue(buttons["部署并查看日志"].instate(["disabled"]))
                game.insert(0, str(self.game))
                self.assertNotIn("已同步", output.get("1.0", "end"))
                self.assertFalse(buttons["部署并查看日志"].instate(["disabled"]))
                buttons["可视化设计"].invoke()
                self.assertIn("已同步", output.get("1.0", "end"))
                with patch.object(environment, "open_environment", return_value=True):
                    buttons["开发环境"].invoke()
                self.assertNotIn("已同步", output.get("1.0", "end"))
                buttons["可视化设计"].invoke()
                project.delete(0, "end")
                win.update()
                self.assertNotIn("已同步", output.get("1.0", "end"))
                self.assertTrue(buttons["体验场景预览"].winfo_ismapped())
            self.assertEqual(errors, [])

        try:
            with patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="1", XINGSHU_SDK_NO_PROFILE="1"), \
                    patch.object(tk, "Tk", return_value=win), patch.object(win, "mainloop", side_effect=exercise), \
                    patch.object(designer, "_modal", side_effect=demo), patch("subprocess.Popen", side_effect=AssertionError), \
                    patch("tkinter.messagebox.showwarning", side_effect=AssertionError):
                studio.open_studio(Path(cli.__file__), None, None, None)
            self.compiler.assert_not_called()
        finally:
            for token in win.tk.call("after", "info"):
                win.after_cancel(token)
            win.destroy()

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout and interaction")
    def test_sample_wizard_cancel_then_create_only_the_shown_features(self):
        try:
            import tkinter as tk
            from tkinter import ttk
            from community_sdk import designer, visual_project
            from test_sdk_visual_editor import walk, reveal
            parent = tk.Tk()
        except ImportError:
            self.skipTest("Tk not installed")
        except tk.TclError:
            self.skipTest("Desktop unavailable")
        self.addCleanup(parent.destroy)
        reveal(parent)
        studio.style_studio(ttk.Style(parent), False, False)
        target = self.root / "场景示例"
        windows = []
        original = designer.Wizard
        errors = []
        parent.report_callback_exception = lambda kind, exc, tb: errors.append(str(exc))

        def wizard(*args):
            instance = original(*args)
            windows.append(instance)
            return instance

        def exercise(window):
            reveal(window)
            if "场景体验" in window.title():
                button = next(w for w in walk(window) if isinstance(w, ttk.Button) and w["text"] == "用示例新建")
                button.invoke()
                self.assertFalse(target.exists())
                self.assertTrue(window.winfo_exists())
                button.invoke()
            else:
                dialog = windows[-1]
                if len(windows) == 1:
                    dialog.previous()
                    return
                dialog.fields["author"].set("示例作者")
                dialog.advance()
                dialog.parent.set(str(target.parent))
                dialog.folder.set(target.name)
                self.assertFalse(target.exists())
                dialog.advance()

        with patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="1", XINGSHU_SDK_NO_PROFILE="1"), \
                patch.object(designer, "_modal", side_effect=exercise), patch.object(designer, "Wizard", side_effect=wizard), \
                patch("tkinter.messagebox.showwarning", side_effect=AssertionError), patch("subprocess.Popen", side_effect=AssertionError):
            self.assertEqual(designer.sample_scene(parent), target)
        self.assertEqual(errors, [])
        self.assertEqual(visual_project.load(target).design,
                         visual_project.starter(badge=True, hint=True, events=False))
        self.assertEqual({f.suffix for f in target.rglob("*") if f.is_file()}, {"", ".json", ".cs", ".md"})
        self.compiler.assert_not_called()

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk layout and interaction")
    def test_hidden_studio_dpi_blocked_deploy_and_follow_scroll(self):
        try:
            import tkinter as tk
            from tkinter import ttk
        except ImportError:
            self.skipTest("Tk not installed")

        def widgets(parent):
            for child in parent.winfo_children():
                yield child
                yield from widgets(child)

        def wait_for_idle(button):
            until = time.monotonic() + 5
            while button.instate(["disabled"]) and time.monotonic() < until:
                root.update()
                time.sleep(0.01)
            self.assertFalse(button.instate(["disabled"]))
            root.update()

        def exercise():
            root.deiconify()
            root.update()
            self.assertLessEqual(root.minsize()[1], root.winfo_screenheight() - 70)
            nodes = list(widgets(root))
            tabs = next(w for w in nodes if isinstance(w, ttk.Notebook))
            buttons = {w["text"]: w for w in nodes if isinstance(w, ttk.Button)}
            output = next(w for w in nodes if isinstance(w, tk.Text))
            follow = next(w for w in nodes if isinstance(w, ttk.Checkbutton))
            for width in (790, 950):
                root.geometry(f"{width}x560")
                for index in range(4):
                    tabs.select(index)
                    root.update()
                    self.assertTrue(output.winfo_ismapped())
                    self.assertGreaterEqual(output.winfo_height(), output.winfo_reqheight())
                    for w in widgets(tabs.nametowidget(tabs.select())):
                        if isinstance(w, (ttk.Button, ttk.Checkbutton, ttk.Combobox)):
                            self.assertTrue(w.winfo_ismapped(), str(w))
                            self.assertGreaterEqual(w.winfo_width(), w.winfo_reqwidth())
                            self.assertGreaterEqual(w.winfo_height(), w.winfo_reqheight())
                            self.assertLessEqual(w.winfo_x() + w.winfo_width(), w.master.winfo_width())
            if dpi != 192:
                return
            tabs.select(0)
            root.update()
            with patch("community_sdk.designer.design_project", side_effect=[True, False]):
                buttons["可视化设计"].invoke()
                self.assertIn("已同步", output.get("1.0", "end"))
                buttons["可视化设计"].invoke()
                self.assertNotIn("已同步", output.get("1.0", "end"))
            deploy_button = buttons["部署并查看日志"]
            self.assertEqual(deploy_button.tk_focusNext(), buttons["恢复上版"])
            deploy_button.invoke()
            wait_for_idle(deploy_button)
            self.assertEqual(tabs.index(tabs.select()), 0)
            self.assertFalse(follow.instate(["selected"]))
            self.assertIn("已阻止写入", output.get("1.0", "end"))
            self.assertNotIn("启动游戏", output.get("1.0", "end"))
            tabs.select(1)
            root.update()
            lines = [f"日志 {i:03d}" for i in range(100)]
            with patch.object(studio._LogView, "snapshot", return_value={}), \
                    patch("community_sdk.console.format_snapshot", side_effect=[
                        "\n".join(lines), "\n".join(lines[1:] + ["日志 100"])]):
                follow.invoke()
                wait_for_idle(buttons["刷新日志"])
                output.yview("25.0")
                root.update()
                self.assertEqual(output.get("@0,0 linestart", "@0,0 lineend"), "日志 024")
                buttons["刷新日志"].invoke()
                wait_for_idle(buttons["刷新日志"])
                self.assertEqual(output.get("@0,0 linestart", "@0,0 lineend"), "日志 024")
                follow.invoke()
                self.assertFalse(follow.instate(["selected"]))

        def blocked(*args, **kwargs):
            return dict(id="org.demo.events", action="unchanged", applied=False,
                        blocked="请先退出游戏", changes=dict(added=[], modified=[], removed=[]))

        for dpi in (96, 144, 192, 240):
            try:
                root = tk.Tk()
            except tk.TclError:
                self.skipTest("Desktop session unavailable")
            try:
                root.withdraw()
                root.overrideredirect(True)
                root.attributes("-alpha", 0.0)
                root.tk.call("tk", "scaling", dpi / 72)
                with self.subTest(dpi=dpi), patch("tkinter.Tk", return_value=root), \
                        patch.object(root, "winfo_screenheight", return_value=720 if dpi >= 192 else 900), \
                        patch.object(root, "mainloop", side_effect=exercise):
                    studio.open_studio(Path(cli.__file__), self.project, self.game, blocked)
            finally:
                for token in root.tk.call("after", "info"):
                    root.after_cancel(token)
                root.destroy()
        self.compiler.assert_not_called()


if __name__ == "__main__":
    unittest.main()
