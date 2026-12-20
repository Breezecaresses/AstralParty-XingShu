"""Visual authoring paths only. No compiler, build, game, editors or real user preferences."""
from codecs import BOM_UTF8
from concurrent.futures import ThreadPoolExecutor
from contextlib import redirect_stdout
import io
import itertools
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

import xingshu_sdk as cli
from community_sdk import visual_project as vp
from community_sdk import visual_store as store
from community_sdk.workspace import kit_files


class VisualProjects(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.project = self.root / "示例 & 作品"
        self.meta = vp.metadata("org.me.round", "回合提醒", "星", "显示回合日志", "1.0.0", ["windows", "android"])
        for mock in (patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1"),
                     patch.object(cli, "Compiler", side_effect=AssertionError("compiler invoked"))):
            mock.start()
            self.addCleanup(mock.stop)

    def cli(self, *args):
        buf = io.StringIO()
        with redirect_stdout(buf):
            cli.main([str(a) for a in args])
        return buf.getvalue()

    def create(self):
        return vp.create(self.project, self.meta, vp.starter())

    def test_all_initial_combinations_round_trip(self):
        fields = ("quick", "banner", "badge", "settings", "events")
        for i, enabled in enumerate(itertools.product((False, True), repeat=5)):
            flags = dict(zip(fields, enabled))
            if i == 0:
                with self.assertRaises(ValueError):
                    vp.starter(**flags)
                continue
            with self.subTest(modules=flags):
                path = vp.create(self.root / str(i), dict(self.meta, id=f"org.demo.p{i}"), vp.starter(**flags))
                doc = vp.load(path)
                self.assertTrue(doc.current)
                self.assertEqual(doc.design, vp.starter(**flags))
                meta, files, assets = cli.inputs(path)
                self.assertEqual(meta["platforms"], ["windows", "android"])
                self.assertEqual({f.name for f in files}, {"Plugin.cs", "Extensions.cs"})
                self.assertEqual(assets, {})
                self.assertIn("partial void OnReady()", (path / "src/Extensions.cs").read_text("utf8"))
                self.assertIn("partial void OnBeforeSettings()", (path / "src/Extensions.cs").read_text("utf8"))
                self.assertEqual((path / vp.MARKER).read_bytes(), store.IDENTITY)
                # With something to control, every generated reminder switch must have a consumer.
                if flags["banner"] or flags["badge"] or flags["events"]:
                    keys = {c["key"] for c in doc.design["controls"] if c["kind"] in ("toggle", "quick")}
                    consumers = {c.get("when") for c in doc.design["controls"] + doc.design["rules"]}
                    self.assertLessEqual(keys, consumers)
                self.assertIn("/fixtures/", (path / ".gitignore").read_text("utf8"))

    def test_quick_and_settings_explain_their_independent_roles(self):
        layout = vp.starter(settings=True, badge=True)
        controls = {c["kind"]: c for c in layout["controls"]}
        self.assertIn("日志", controls["toggle"]["text"])
        self.assertEqual(controls["toggle"]["key"], layout["rules"][0]["when"])
        for kind in ("banner", "badge"):
            self.assertEqual(controls[kind]["when"], controls["quick"]["key"])
            self.assertNotEqual(controls[kind]["when"], controls["toggle"]["key"])
        self.assertNotIn("toggle", [c["kind"] for c in vp.starter(settings=True, events=False)["controls"]])

    def test_deterministic_non_ascii_id_and_manifest_guards(self):
        for name in ("🎲 下次见", "01", "My Notes", "a" * 70):
            pid = vp.suggest_id("晚星", name)
            self.assertEqual(pid, vp.suggest_id("晚星", name))
            self.assertNotEqual(pid, vp.suggest_id("另一个人", name))
            self.assertEqual(vp.metadata(pid, name, "作者", "这是一个示例", "1.0.0", ["android"])["id"], pid)
        for key, bad in (("name", "a"), ("name", "🎲" * 41), ("author", ""), ("version", "v2"),
                         ("platforms", []), ("pid", "system.test")):
            fields = dict(pid="org.me.demo", name="示例", author="作者", description="测试用途",
                          version="1.0.0", platforms=["windows"])
            fields[key] = bad
            with self.subTest(key=key), self.assertRaises(ValueError):
                vp.metadata(**fields)

    def test_conflicting_names_and_ids_are_not_overwritten(self):
        self.create()
        before = vp.load(self.project)
        for path in (self.project, self.project / "src/child", self.root / "same id"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                vp.create(path, self.meta, vp.starter())
        self.assertEqual(vp.load(self.project), before)
        self.assertEqual(list(self.root.iterdir()), [self.project])

    def test_game_conflict_prevents_creation(self):
        game = self.root / "sample"
        plugins = game / "xingshu/plugins"
        existing = plugins / "another"
        existing.mkdir(parents=True)
        old = plugins / "org.me.round.v2_1_0.dll"
        old.touch()
        with self.assertRaisesRegex(ValueError, "冲突"):
            vp.create(self.project, self.meta, vp.starter(), game=game)
        old.unlink()
        (existing / "mod.json").write_text('{"Id":"ORG.ME.ROUND"}', encoding="utf8")
        with self.assertRaisesRegex(ValueError, "同一 ID"):
            vp.create(self.project, self.meta, vp.starter(), game=game)
        self.assertFalse(self.project.exists())
        with self.assertRaisesRegex(ValueError, "游戏目录之外"):
            vp.create(game / "child", self.meta, vp.starter(), game=game)

    def test_wizard_detects_loose_entries_and_implicit_game_destinations(self):
        game = self.root / "game"
        plugins = game / "xingshu/plugins"
        old = plugins / "OldVersion"
        old.mkdir(parents=True)
        loose = old / "org.me.round.v1_0_2.dll"
        loose.touch()
        with self.assertRaisesRegex(ValueError, "候选入口"):
            vp.create(self.project, self.meta, vp.starter(), game=game)
        with self.assertRaisesRegex(ValueError, "游戏目录之外"):
            self.cli("new", plugins / "unsafe", "--template", "visual")
        (game / "AstralParty_CN.exe").touch()
        with self.assertRaisesRegex(ValueError, "游戏目录之外"):
            vp.create(game / "test", self.meta, vp.starter())
        self.assertFalse((plugins / "unsafe").exists())
        # A declared, present entry takes priority over leftover DLLs.
        (old / "mod.json").write_text('{"File":"other.dll"}')
        (old / "other.dll").touch()
        self.assertTrue(vp.create(self.project, self.meta, vp.starter(), game=game).is_dir())
        self.assertEqual(loose.read_bytes(), b"")

    def test_same_id_is_serialized_across_sibling_directories(self):
        scanned, release = threading.Event(), threading.Event()
        check = vp._check_conflicts

        def delayed(*args):
            check(*args)
            scanned.set()
            self.assertTrue(release.wait(5))

        with patch.object(vp, "_check_conflicts", delayed), ThreadPoolExecutor(max_workers=1) as pool:
            first = pool.submit(self.create)
            try:
                self.assertTrue(scanned.wait(5))
                with self.assertRaisesRegex(ValueError, "同一 ID"):
                    vp.create(self.root / "another", self.meta, vp.starter())
            finally:
                release.set()
            self.assertEqual(first.result(), self.project)
        self.assertEqual(list(self.root.iterdir()), [self.project])

    def test_scaffold_rejects_plugin_root_and_shared_sibling_identity(self):
        xingshu = self.root / "game/xingshu"
        xingshu.mkdir(parents=True)
        with self.assertRaisesRegex(ValueError, "游戏目录之外"):
            vp.create(xingshu / "plugins", self.meta, vp.starter())
        old = self.root / "old"
        self.cli("new", old, "--id", self.meta["id"])
        os.link(old / "plugin.json", self.root / "shared.json")
        self.assertEqual(cli.inputs(old)[0]["id"], self.meta["id"])
        with self.assertRaisesRegex(ValueError, "同一 ID"):
            self.create()

    def test_save_with_manual_extension_and_stale_window(self):
        doc = vp.load(self.create())
        ext = self.project / "src/Extensions.cs"
        ext.write_bytes(b"// private customization")
        changed = doc.save(vp.starter(settings=True))
        self.assertTrue(changed.current)
        self.assertEqual(vp.load(self.project), changed)
        with self.assertRaisesRegex(ValueError, "其他窗口"):
            doc.save(vp.starter(badge=True))
        self.assertEqual(ext.read_bytes(), b"// private customization")
        self.assertEqual(changed, vp.load(self.project))

    def test_bom_crlf_and_hand_edits(self):
        path = self.create()
        source = path / "Plugin.cs"
        source.write_bytes(BOM_UTF8 + source.read_bytes().replace(b"\n", b"\r\n"))
        self.assertTrue(vp.load(path).current)
        (path / "design.json").write_text(json.dumps(vp.starter(badge=True)), encoding="utf8")
        with self.assertRaisesRegex(ValueError, "不一致"):
            cli.inputs(path)
        self.cli("design", path, "--write")
        self.assertTrue(vp.load(path).current)
        custom = source.read_bytes() + b"// edit\n"
        source.write_bytes(custom)
        with self.assertRaisesRegex(ValueError, "手动修改"):
            self.cli("design", path, "--write")
        self.assertEqual(source.read_bytes(), custom)

    def test_save_rollback_on_failure_or_external_edit(self):
        path = self.create()
        doc = vp.load(path)
        move = store._move
        for race in (False, True):
            def intervene(src, dest):
                if dest.name == "design.json" and src.name == "design.new" and race:
                    (path / "Plugin.cs").write_bytes(b"// modified")
                if dest.name == "Plugin.cs" and src.name == "source.new":
                    if race:
                        self.fail("overwriting external change")
                    raise PermissionError("locked")
                move(src, dest)
            with self.subTest(race=race), patch.object(store, "_move", intervene), \
                    self.assertRaises((PermissionError, ValueError)):
                doc.save(vp.starter(settings=True))
            self.assertEqual((path / "design.json").read_bytes(), doc.original[1])
            self.assertEqual((path / "Plugin.cs").read_bytes(), b"// modified" if race else doc.original[2])
            self.assertFalse((path / ".xingshu-design-saving").exists())

    def test_lock_duplicate_json_and_hard_link(self):
        path = self.create()
        doc = vp.load(path)
        lock = path / ".xingshu-design-saving"
        lock.mkdir()
        with self.assertRaisesRegex(ValueError, "正在保存"):
            doc.save(doc.design)
        with self.assertRaisesRegex(ValueError, "正在保存"):
            cli.inputs(path)
        lock.rmdir()
        design = path / "design.json"
        design.write_bytes(b'{"schema":1,"schema":1,"rules":[],"controls":[]}')
        with self.assertRaisesRegex(ValueError, "重复"):
            vp.load(path)
        design.write_bytes(doc.original[1])
        os.link(design, self.root / "link")
        with self.assertRaises(ValueError):
            vp.load(path)

    def test_external_writes_immediately_before_capture_survive(self):
        move = store._move
        path = self.create()
        doc = vp.load(path)
        for i, name in enumerate(("design.json", "Plugin.cs"), 1):
            def at_capture(src, dest):
                if src == path / name and dest.suffix == ".bak":
                    src.write_bytes(b"external")
                move(src, dest)
            with self.subTest(name=name), patch.object(store, "_move", at_capture), self.assertRaises(ValueError):
                doc.save(vp.starter(badge=True))
            self.assertEqual((path / name).read_bytes(), b"external")
            (path / name).write_bytes(doc.original[i])
            self.assertEqual(vp.load(path), doc)
            self.assertFalse((path / store.LOCK).exists())

    def test_external_writes_immediately_before_publish_survive_with_draft(self):
        move = store._move
        updated = vp.starter(badge=True)
        for name, key, i in (("design.json", "design", 1), ("Plugin.cs", "source", 2)):
            parent = self.root / key
            parent.mkdir()
            path = vp.create(parent / "test", self.meta, vp.starter())
            doc = vp.load(path)
            def at_publish(src, dest):
                if dest == path / name and src.suffix == ".new":
                    dest.write_bytes(b"external")
                move(src, dest)
            with self.subTest(name=name), patch.object(store, "_move", at_publish), self.assertRaisesRegex(
                    ValueError, "冲突"):
                doc.save(updated)
            self.assertEqual((path / name).read_bytes(), b"external")
            self.assertEqual((path / store.LOCK / (key + ".bak")).read_bytes(), doc.original[i])
            self.assertEqual(json.loads((path / store.LOCK / "design.draft").read_bytes()), updated)
            with self.assertRaisesRegex(ValueError, "中断"):
                cli.inputs(path)

    def test_write_during_rollback_keeps_latest_version_and_original(self):
        move = store._move
        doc = vp.load(self.create())
        design = self.project / "design.json"
        def intervene(src, dest):
            if src.name == "source.new":
                raise PermissionError("locked")
            if src == design and dest.name == "design.new":
                src.write_bytes(b"third party")
            move(src, dest)
        with patch.object(store, "_move", intervene), self.assertRaisesRegex(ValueError, "冲突"):
            doc.save(vp.starter(settings=True))
        self.assertEqual(design.read_bytes(), b"third party")
        self.assertEqual((self.project / store.LOCK / "design.bak").read_bytes(), doc.original[1])
        self.assertEqual((self.project / "Plugin.cs").read_bytes(), doc.original[2])

    def test_independent_visual_identity_and_safe_recovery(self):
        path = self.create()
        entry = path / "Plugin.cs"
        original = entry.read_bytes()
        for prefix in (b"\n", b"// Copyright\n", b" "):
            entry.write_bytes(prefix + original)
            with self.assertRaisesRegex(ValueError, "不一致"):
                self.cli("check", path)
            with self.assertRaisesRegex(ValueError, "手动修改"):
                self.cli("design", path, "--write")
            self.assertEqual(entry.read_bytes(), prefix + original)
        entry.write_bytes(original)
        old = entry.rename(path / "Moved.cs")
        with self.assertRaisesRegex(ValueError, "缺少 Plugin.cs"):
            cli.inputs(path)
        with self.assertRaisesRegex(ValueError, "改名"):
            self.cli("design", path, "--write")
        old.unlink()
        doc = vp.load(path)
        self.assertFalse(doc.current)
        self.assertEqual(self.cli("design", path, "--print"), original.decode())
        self.assertFalse(entry.exists())
        entry.write_bytes(b"// handwritten")
        with self.assertRaisesRegex(ValueError, "其他窗口"):
            doc.save(doc.design)
        self.assertEqual(entry.read_bytes(), b"// handwritten")
        entry.unlink()
        extension = path / "src/Extensions.cs"
        extension.write_bytes(b"// user")
        self.cli("design", path, "--write")
        self.assertEqual(entry.read_bytes(), original)
        self.assertEqual(extension.read_bytes(), b"// user")
        (path / "design.json").unlink()
        with self.assertRaisesRegex(ValueError, "缺少 design.json"):
            cli.inputs(path)

    def test_legacy_designer_projects_upgrade_without_claiming_manual_code(self):
        path = self.create()
        marker, entry = path / vp.MARKER, path / "Plugin.cs"
        marker.unlink()
        cli.inputs(path)
        entry.write_bytes(b"// Copyright\n" + entry.read_bytes())
        with self.assertRaisesRegex(ValueError, "不一致"):
            cli.inputs(path)
        entry.unlink()
        with self.assertRaisesRegex(ValueError, "缺少 Plugin.cs"):
            cli.inputs(path)
        self.cli("design", path, "--write")
        self.assertTrue(marker.exists())
        self.assertTrue(vp.load(path).current)
        marker.write_bytes(b"XingShu Designer v9")
        with self.assertRaisesRegex(ValueError, "标记"):
            cli.inputs(path)

    def test_nested_copies_cannot_be_compiled_or_duplicated_during_recovery(self):
        p = self.create()
        nested = p / "src/sub/old"
        nested.mkdir(parents=True)
        entry = p / "Plugin.cs"
        moved = entry.rename(nested / "Moved.cs")
        with self.assertRaisesRegex(ValueError, "改名"):
            self.cli("design", p, "--write")
        self.assertFalse(entry.exists())
        entry.write_bytes(moved.read_bytes())
        with self.assertRaisesRegex(ValueError, "副本"):
            cli.inputs(p)
        moved.rename(p / "archived.cs.bak")
        self.assertEqual(len(cli.inputs(p)[1]), 2)

    def test_read_only_file_rejected_before_publication(self):
        doc = vp.load(self.create())
        for name in ("Plugin.cs", "design.json"):
            entry = self.project / name
            mode = entry.stat().st_mode
            try:
                entry.chmod(0o444)
                with self.subTest(name=name), patch.object(store, "_move", side_effect=AssertionError), \
                        self.assertRaisesRegex(ValueError, "只读"):
                    doc.save(vp.starter(badge=True))
            finally:
                entry.chmod(mode)
            self.assertFalse((self.project / store.LOCK).exists())
            self.assertEqual(vp.load(self.project), doc)

    def test_repeat_save_checks_disk_without_another_exchange(self):
        doc = vp.load(self.create())
        with patch.object(Path, "mkdir", side_effect=AssertionError):
            self.assertTrue(doc.save(doc.design).current)
            (self.project / "Plugin.cs").write_bytes(b"// external")
            with self.assertRaisesRegex(ValueError, "其他窗口"):
                doc.save(doc.design)

    @unittest.skipUnless(os.name == "nt", "Windows share flags")
    def test_old_writable_handle_with_share_delete_prevents_commit(self):
        import ctypes
        from ctypes import wintypes
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.CreateFileW.restype = wintypes.HANDLE
        doc = vp.load(self.create())
        for name in ("design.json", "Plugin.cs"):
            handle = kernel.CreateFileW(str(self.project / name), 0x40000000, 7, None, 3, 0, None)
            self.assertNotIn(handle, (None, ctypes.c_void_p(-1).value))
            try:
                with self.assertRaisesRegex(ValueError, "锁定"):
                    doc.save(vp.starter(badge=True))
            finally:
                kernel.CloseHandle(wintypes.HANDLE(handle))
            self.assertFalse((self.project / store.LOCK).exists())
            self.assertEqual(vp.load(self.project), doc)
        self.assertTrue(doc.save(vp.starter(badge=True)).current)

    def test_cleanup_error_does_not_roll_back_verified_pair(self):
        doc = vp.load(self.create())
        original_unlink = Path.unlink
        def delayed_unlink(path, *args, **kwargs):
            if path.name == "source.bak":
                raise PermissionError("delayed")
            return original_unlink(path, *args, **kwargs)
        with patch.object(Path, "unlink", delayed_unlink), self.assertRaisesRegex(ValueError, "已写入"):
            doc.save(vp.starter(badge=True))
        after = vp.load(self.project)
        self.assertTrue(after.current)
        self.assertEqual(after.design, vp.starter(badge=True))
        self.assertTrue((self.project / store.LOCK / "source.bak").is_file())
        with self.assertRaisesRegex(ValueError, "中断"):
            cli.inputs(self.project)

    @unittest.skipUnless(os.name == "nt", "Windows share flags")
    def test_writer_cannot_change_backup_or_rollback_file_at_unlink(self):
        doc = vp.load(self.create())
        unlink, move = Path.unlink, store._move
        attempts = []
        def intervene(path, *args, **kwargs):
            if path.name in ("design.new", "design.bak", "source.bak") and path.is_file():
                with self.assertRaises(PermissionError):
                    path.write_bytes(b"intervening edit")
                attempts.append(path.name)
            return unlink(path, *args, **kwargs)
        def interrupt(src, dest):
            if src.name == "source.new":
                raise PermissionError("locked")
            move(src, dest)
        with patch.object(Path, "unlink", intervene):
            with patch.object(store, "_move", interrupt), self.assertRaises(PermissionError):
                doc.save(vp.starter(badge=True))
            self.assertEqual(doc, vp.load(self.project))
            self.assertTrue(doc.save(vp.starter(badge=True)).current)
        self.assertEqual(attempts, ["design.new", "design.bak", "source.bak"])

    def test_cp936_redirect_keeps_path_and_source_lossless(self):
        def run(*args):
            result = subprocess.run([sys.executable, "-B", cli.__file__, *args],
                                    env=dict(os.environ, PYTHONIOENCODING="cp936"),
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=20)
            self.assertEqual(result.returncode, 0, result.stderr)
            return result.stdout.decode("utf8").replace("\r\n", "\n")
        folder = self.root / "项目🔔"
        self.assertIn("项目🔔", run("new", folder, "--template", "visual"))
        design = vp.starter()
        design["controls"][0]["text"] = "开关🔔"
        vp.load(folder).save(design)
        self.assertEqual(run("design", folder, "--print"), vp.source(design).decode())

    def test_old_source_project_stays_independent(self):
        self.cli("new", self.project)
        s = self.project / "Plugin.cs"
        before = s.read_bytes()
        (self.project / "design.json").write_text("{}", encoding="utf8")
        self.assertIn("通过", self.cli("check", self.project))
        with self.assertRaises(ValueError):
            self.cli("design", self.project, "--write")
        self.assertEqual(s.read_bytes(), before)

    def test_cli_and_export_list(self):
        self.cli("new", self.project, "--id", self.meta["id"], "--template", "visual")
        self.assertIn("一致", self.cli("design", self.project))
        self.assertIn("OnRound", self.cli("design", self.project, "--print"))
        self.assertIn("通过", self.cli("check", self.project))
        self.assertFalse((self.project / "dist").exists())
        for name in ("environment", "visual_code", "visual_project", "visual_store", "visual_editor", "designer"):
            self.assertIn(f"tools/community_sdk/{name}.py", kit_files())

    def test_trial_conditions_are_sequential_and_ephemeral(self):
        d = vp.starter()
        rule = d["rules"][0]
        d["rules"].insert(0, dict(rule, when="", op="every", value=2, action="toggle", target="reminder", text=""))
        defaults = {}
        states, hits = vp.preview_step(d, "round", 2, defaults)
        self.assertEqual(len(hits), 1)
        self.assertFalse(states["reminder"])
        self.assertEqual(vp.preview_step(d, "round", 3, states)[1], [])
        self.assertEqual(vp.preview_step(d, "round", 4, states)[1][-1], "规则 2  ·  日志  回合 4")
        self.assertEqual(defaults, {})
        self.assertTrue(d["controls"][0]["default"])
        self.assertFalse(states["reminder"])

    def test_trial_values_and_event_filters(self):
        d = vp.starter()
        for op, expected in (("eq", [5]), ("lte", [4, 5]), ("gte", [5, 6]), ("any", [4, 5, 6])):
            d["rules"][0].update(event="skill", op=op, value=5, text="技能 {skill}", action="warn")
            self.assertEqual([x for x in range(4, 7) if vp.preview_step(d, "skill", x, {})[1]], expected)
            self.assertEqual(vp.preview_step(d, "turn", 0, {})[1], [])
        with self.assertRaises(ValueError):
            vp.preview_step(d, "skill", -1, {})

    def test_trial_distinguishes_matching_rules_from_state_changes(self):
        d = vp.starter()
        d["rules"][0].update(action="on", target="reminder", when="", text="")
        self.assertIn("状态未变化", vp.preview_step(d, "round", 1, {})[1][0])
        live, hits = vp.preview_step(d, "round", 1, {"reminder": False})
        self.assertTrue(live["reminder"])
        self.assertNotIn("未变化", hits[0])
        d["rules"][0].update(event="skill", op="eq", value=0, action="toggle")
        self.assertFalse(vp.preview_step(d, "skill", 0, {})[0]["reminder"])
        self.assertFalse(vp.preview_step(d, "skill", 1, {})[1])

    @unittest.skipUnless(sys.platform == "win32", "Windows Tk interaction")
    def test_wizard_designer_preview_and_save(self):
        try:
            import tkinter as tk
            from tkinter import messagebox, ttk
            from community_sdk import designer
            root = tk.Tk()
        except ImportError:
            self.skipTest("Tk unavailable")
        except tk.TclError:
            self.skipTest("Desktop session unavailable")
        self.addCleanup(root.destroy)
        root.attributes("-alpha", 0.0)
        root.overrideredirect(True)
        root.tk.call("tk", "scaling", 192 / 72)
        root.update()
        failures = []
        root.report_callback_exception = lambda *args: failures.append(args)

        def walk(parent):
            for child in parent.winfo_children():
                yield child
                yield from walk(child)

        def click(win, text):
            button = next(b for b in walk(win) if isinstance(b, ttk.Button) and b["text"] == text)
            self.assertTrue(button.winfo_ismapped(), text)
            self.assertGreaterEqual(button.winfo_width(), button.winfo_reqwidth())
            button.invoke()
            root.update()

        def run(win):
            win.attributes("-alpha", 0.0)
            win.deiconify()
            root.update()
            if "可视化设计" in win.title():
                click(win, "添加")
                click(win, "试用规则")
                click(win, "预览源码")
                click(win, "保存并生成")
                click(win, "返回项目")
            elif "试用规则" in win.title():
                click(win, "触发一次")
                output = next(w for w in walk(win) if isinstance(w, tk.Text))
                self.assertIn("命中 1 条", output.get("1.0", "end"))
                click(win, "返回设计")
            else:
                output = next(w for w in walk(win) if isinstance(w, tk.Text))
                self.assertIn("OnReady", output.get("1.0", "end"))
                click(win, "关闭")

        with patch.object(designer, "_modal", run), patch.object(messagebox, "showwarning", side_effect=AssertionError):
            wizard = designer.Wizard(root)
            wizard.win.attributes("-alpha", 0.0)
            wizard.win.deiconify()
            root.update()
            self.assertTrue(wizard.first.winfo_ismapped())
            wizard.fields["author"].set("星")
            wizard.fields["id"].set("org.me.custom")
            wizard.fields["name"].set("活动提醒")
            self.assertEqual(wizard.fields["id"].get(), "org.me.custom")
            wizard.advance()
            root.update()
            self.assertTrue(wizard.second.winfo_ismapped())
            wizard.parent.set(str(self.root))
            wizard.folder.set(self.project.name)
            wizard.modules["settings"].set(True)
            wizard.advance()
            initial = vp.load(self.project)
            self.assertTrue(designer.design_project(root, self.project))
            self.assertEqual(failures, [])
            self.assertEqual(len(vp.load(self.project).design["controls"]), len(initial.design["controls"]) + 1)


if __name__ == "__main__":
    unittest.main()
