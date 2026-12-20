"""Console integration with synthetic logs and inert files. No game, SDK build or process required."""
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from community_sdk import console, deploy
from xingshu_sdk import main


PID = "org.party.note"
STAMP = "[2026-01-03 04:05:06.789] "
ENGINE = STAMP + "[XingShuPluginEngine] "
INFO = STAMP + f"[Plugin:{PID}] "
UNITY = f"[XingShu Plugin:{PID}] "
LOADED = ENGINE + f"外部插件已激活: {PID} (1.1.0, asm={PID}.v1_1_0)"


def diagnostic(kind, detail, pid=PID, version="1.1.0"):
    return ENGINE + f"[plugin={pid} version={version} event={kind}] {detail}"


class ConsoleTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.log = self.root / "生命周期 测试.log"
        self.player = self.root / "Player.log"
        self.game = self.root / "模拟游戏"
        self.install = self.game / "xingshu/plugins" / PID
        self.install.mkdir(parents=True)
        (self.game / "AstralParty_CN.exe").touch()

    def snapshot(self, **kwargs):
        return console.console_snapshot(PID, log=self.log, player_log=self.player, **kwargs)

    def test_exact_id_disk_and_session_are_independent(self):
        (self.install / "plugin.json").write_text(json.dumps({"id": PID, "version": "1.2.0"}))
        (self.install / ".xingshu-disabled").touch()
        self.log.write_text("\n".join([
            STAMP + "[XingShuRuntimeHost] RuntimeIdentity: playerId=48160, Name='private'",
            LOADED, LOADED.replace(PID, PID + "s"), INFO + "一切正常",
            INFO.replace(PID, PID + ".other") + "private",
            ENGINE + "外部插件初始化异常 (Plugin): private",
            STAMP + "[Plugin:org.other] " + INFO + "private",
        ]), encoding="utf-8-sig")
        report = self.snapshot(game=self.game)
        self.assertEqual(report["installed"], {"version": "1.2.0", "state": "manual", "disabled": True,
                                                "integrity": "missing"})
        self.assertIn("入口缺失", console.format_snapshot(report))
        self.assertEqual(report["runtime"], {"version": "1.1.0", "state": "activated", "time": STAMP[1:-2]})
        self.assertEqual([x["message"] for x in report["events"]], ["外部插件已激活", "一切正常"])
        self.assertIn("磁盘版本与日志版本不同", console.format_snapshot(report))
        self.assertNotIn("private", json.dumps(report))

    def test_historical_activation_cleared_on_new_host(self):
        self.log.write_text(LOADED + "\n" + STAMP + "[XingShuRuntimeHost.Shutdown] 运行时正在关闭\n", encoding="utf8")
        self.assertEqual(self.snapshot()["runtime"]["state"], "ended")
        with self.log.open("a", encoding="utf8") as f:
            f.write(STAMP + "[XingShuRuntimeHost.Initialize] 规范运行时核心初始化完成; PID=12\n" + INFO + "hello")
        report = self.snapshot(tail=1)
        self.assertEqual(report["runtime"]["state"], "unknown")
        self.assertEqual(len(report["events"]), 1)

    def test_bad_receipt_keeps_log_following_and_does_not_weaken_deployment(self):
        receipts = self.game / ".xingshu-mods/workshop-receipts"
        receipts.mkdir(parents=True)
        receipt = receipts / "other.json"
        receipt.write_text("{", encoding="utf8")
        self.log.write_text(LOADED + "\n", encoding="utf8")
        watcher = console._Console(PID, self.game, self.log, None, "info", 10)
        with patch.object(console.time, "monotonic", return_value=31) as clock, \
                patch.object(deploy, "deployment_status", wraps=deploy.deployment_status) as probe:
            report = watcher.poll(True)
            self.assertEqual(report["installed"], {"state": "unavailable", "disabled": None, "version": None,
                                                    "integrity": "unknown"})
            self.assertEqual(report["runtime"]["state"], "activated")
            self.assertIn("磁盘状态暂不可用", console.format_snapshot(report))
            self.assertEqual(self.snapshot(game=self.game)["installed"]["state"], "unavailable")
            with self.log.open("a", encoding="utf8") as stream:
                stream.write(INFO + "still following\n")
            self.assertEqual(watcher.poll(True, False)["events"][0]["message"], "still following")
            self.assertEqual(probe.call_count, 1)
            with self.assertRaises(ValueError):
                deploy.deployment_status(self.game, PID)
            receipt.write_text("{}", encoding="utf8")
            clock.return_value = 47
            self.assertEqual(watcher.poll(True, False)["installed"]["state"], "manual")

    def test_disk_snapshot_refreshes_when_manifest_or_disabled_marker_changes(self):
        descriptor = self.install / "plugin.json"
        descriptor.write_text("{", encoding="utf8")
        self.log.write_text(INFO + "diagnostic", encoding="utf8")
        with patch.object(console.time, "monotonic", return_value=4), \
                patch.object(deploy, "deployment_status", wraps=deploy.deployment_status) as probe:
            self.assertEqual(self.snapshot(game=self.game)["installed"]["state"], "unavailable")
            descriptor.write_text(json.dumps({"id": PID, "version": "1.1.0"}), encoding="utf8")
            before = self.snapshot(game=self.game)
            self.assertEqual(before["installed"]["version"], "1.1.0")
            before["installed"]["version"] = "mutated by caller"
            self.assertEqual(self.snapshot(game=self.game)["installed"]["version"], "1.1.0")
            self.assertEqual(probe.call_count, 2)
            (self.install / ".xingshu-disabled").touch()
            self.assertTrue(self.snapshot(game=self.game)["installed"]["disabled"])
            self.assertEqual(probe.call_count, 3)
            report = self.snapshot(game=self.game / "moved")
            self.assertEqual(report["installed"]["state"], "unavailable")
            self.assertEqual(report["events"][0]["message"], "diagnostic")

    def test_transition_shapes_and_filters(self):
        for line, state, version in (
            (f"外部 DLL 加载失败 ({PID}.v2_3_0): invalid", "failed", "2.3.0"),
            (f"外部插件初始化异常 (asm={PID}.v3_1_0): Plugin: invalid", "failed", "3.1.0"),
            (f"检测到同名程序集更新，已标记待重启: {PID}.v1_1_0 -> 1.1.0", "pending", "1.1.0"),
            (f"已热卸载外部插件: C:\\games\\plugins\\{PID}\\{PID}.v1_1_0.dll", "unloaded", None),
        ):
            with self.subTest(state=state):
                # Legacy assembly-only failures need an unambiguous activation mapping.
                prior = LOADED.replace("1.1.0", version or "1.1.0").replace("1_1_0", (version or "1.1.0").replace(".", "_"))
                self.log.write_text(prior + "\n" + ENGINE + line, encoding="utf8")
                report = self.snapshot(level="error", tail=1)
                self.assertEqual(report["runtime"]["state"], state)
                self.assertEqual(report["runtime"]["version"], version)
                self.assertEqual(len(report["events"]), int(state == "failed"))

    def test_scoped_callbacks_and_active_errors_leave_activation_intact(self):
        self.log.write_text("\n".join([
            diagnostic("activated", "外部插件已激活"), INFO + "[version=1.1.0] started",
            diagnostic("callback", "RoundStarted：InvalidOperationException: failure"),
            diagnostic("callback", "SkillUsed：UserId=9876"),
            diagnostic("failed", "读取 DLL 失败：private", PID + ".other"),
        ]), encoding="utf8")
        self.player.write_text("\n".join(["[XingShu Engine] Event handler error (RoundStarted): private",
                                          UNITY + "[ERROR] [version=1.1.0] reported"]), encoding="utf8")
        report = self.snapshot(level="error")
        self.assertEqual(report["runtime"]["state"], "activated")
        self.assertEqual([x["kind"] for x in report["events"]], ["callback", "callback", "message"])
        self.assertTrue(all(x["version"] == "1.1.0" for x in report["events"]))
        self.assertIn("RoundStarted", report["events"][0]["message"])
        self.assertIn("SkillUsed", report["events"][1]["message"])
        self.assertEqual(report["unassigned"]["unity"], 1)
        self.assertNotIn("private", json.dumps(report))
        self.assertNotIn("9876", json.dumps(report))
        self.assertIn("宿主级", console.format_snapshot(report))
        self.assertEqual(self.snapshot()["events"][1]["message"], "started")

    def test_explicit_diagnostics_never_guess_version_shaped_ids(self):
        other = PID + ".v1_1_0"
        line = ENGINE + f"外部插件初始化异常 (asm={other}): Plugin: legacy"
        self.log.write_text(line, encoding="utf8")
        for pid in (PID, other):
            report = console.console_snapshot(pid, log=self.log)
            self.assertEqual(report["runtime"]["state"], "unknown")
            self.assertFalse(report["events"])
            self.assertEqual(report["unassigned"]["lifecycle"], 1)
        self.log.write_text("\n".join([
            diagnostic("failed", r"读取 DLL 失败：C:\private\old.dll"),
            diagnostic("pending", "等待重启", other, "2.0.0"), diagnostic("failed", "private", "?"),
        ]), encoding="utf8")
        report = self.snapshot()
        self.assertEqual(report["runtime"]["state"], "failed")
        self.assertEqual(report["runtime"]["version"], "1.1.0")
        self.assertEqual(len(report["events"]), 1)
        self.assertIn("读取 DLL 失败", report["events"][0]["message"])
        self.assertNotIn("private", json.dumps(report))
        sibling = console.console_snapshot(other, log=self.log)
        self.assertEqual(sibling["runtime"]["state"], "pending")
        self.assertEqual(sibling["runtime"]["version"], "2.0.0")
        self.assertEqual(len(sibling["events"]), 1)

    def test_shared_legacy_assembly_does_not_identify_either_plugin(self):
        sibling = PID + ".v1_1_0"
        self.log.write_text("\n".join([
            LOADED, LOADED.replace(PID, sibling, 1),
            ENGINE + f"外部 DLL 加载失败 ({sibling}): private",
        ]), encoding="utf8")
        for plugin in (PID, sibling):
            report = console.console_snapshot(plugin, log=self.log)
            self.assertEqual(report["runtime"]["state"], "activated")
            self.assertEqual(report["unassigned"]["lifecycle"], 1)
            self.assertNotIn("private", json.dumps(report))

    def test_disk_does_not_conflate_source_and_entry_health(self):
        manifest = self.install / "plugin.json"
        manifest.write_text(json.dumps({"id": PID, "version": "1.2.0", "file": "entry.dll"}))
        (self.install / "entry.dll").touch()
        (self.install / "unrelated.dll.disabled").touch()
        hot = self.install / "hotpatches"
        hot.mkdir()
        before = self.snapshot(game=self.game)
        self.assertIn("未校验哈希", console.format_snapshot(before))
        self.assertFalse(before["installed"]["disabled"])
        (hot / "old.dll.disabled").write_text("disabled-by-xingshu-engine\n" + PID, encoding="utf8")
        self.assertTrue(self.snapshot(game=self.game)["installed"]["disabled"])
        (self.install / deploy.OWNER).touch()
        manifest.write_text(json.dumps({"id": "org.invalid", "version": "9.9.9"}))
        malformed = self.snapshot(game=self.game)
        self.assertIn("安装来源待核实", console.format_snapshot(malformed))
        self.assertIn("记录异常", console.format_snapshot(malformed))
        self.assertNotIn("9.9.9", console.format_snapshot(malformed))

    def test_poll_notices_legacy_flags_and_dlls_even_with_identical_directory_times(self):
        hot = self.install / "hotpatches"
        hot.mkdir()
        entry = self.install / "entry.dll"
        with patch.object(console.time, "monotonic", return_value=31):
            root = self.install.stat()
            self.assertEqual(self.snapshot(game=self.game)["installed"]["integrity"], "missing")
            entry.touch()
            os.utime(self.install, ns=(root.st_atime_ns, root.st_mtime_ns))
            self.assertEqual(self.snapshot(game=self.game)["installed"]["integrity"], "present")
            for folder in (hot, self.install):
                stamp = folder.stat()
                flag = folder / "old.dll.disabled"
                flag.write_text("disabled-by-xingshu-engine\n" + PID, encoding="utf8")
                os.utime(folder, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
                self.assertTrue(self.snapshot(game=self.game)["installed"]["disabled"])
                flag.unlink()
                os.utime(folder, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
                self.assertFalse(self.snapshot(game=self.game)["installed"]["disabled"])

    def test_old_ambiguous_warning_level_remains_unknown(self):
        self.player.write_text("\n".join((UNITY + "old", UNITY + "[WARN] low", UNITY + "[ERROR] high",
                                         UNITY.replace(PID, PID + ".copy") + "[ERROR] other")), encoding="utf8")
        self.assertEqual([v["level"] for v in self.snapshot()["events"]], ["unknown", "warn", "error"])
        self.assertEqual([v["message"] for v in self.snapshot(level="warn")["events"]], ["low", "high"])
        self.assertEqual(self.snapshot(level="error")["events"][0]["message"], "high")

    def test_json_and_terminal_do_not_echo_sensitive_fields(self):
        raw = ["token=private", "https://private", "name@private", "uid:private", "账号 private",
               "PID=123456", "C:\\Users\\private\\game", "File '/home/private/pp'", "Bearer private",
               "UserId=9876", "玩家ID：1234", "OpenId=private", "qq号：private", "union_id: private"]
        self.log.write_text("\n".join([INFO + x for x in raw] + [INFO + "ok\x1b[31m\u202e", INFO + "x" * 800]), encoding="utf8")
        (self.install / "plugin.json").write_text(json.dumps({"id": PID, "version": "\x1bprivate"}))
        report = self.snapshot(game=self.game)
        self.assertIsNone(report["installed"]["version"])
        for output in (json.dumps(report, ensure_ascii=False), console.format_snapshot(report)):
            for leaked in ("private", "\x1b", "\u202e", "123456", "x" * 361, "9876", "1234"):
                self.assertNotIn(leaked, output)
            self.assertIn("ok", output)
            self.assertIn("分享前", output)
        self.assertIn("耗时", console._message("任务耗时 123456 毫秒"))

    def test_follow_split_utf8_truncate_replace_and_no_duplicates(self):
        view = console._Console(PID, None, self.log, None, "info", 0)
        self.assertEqual(view.poll(True)["sources"]["lifecycle"], "missing")
        data = (LOADED + "\r\n" + INFO + "示例").encode()
        self.log.write_bytes(data[:-2])
        result = view.poll(True, False)
        self.assertEqual(len(result["events"]), 1)
        self.assertEqual(result["runtime"]["state"], "activated")
        self.assertFalse(view.poll(True, False)["events"])
        with self.log.open("ab") as stream:
            stream.write(data[-2:] + b"\r\n")
        self.assertEqual(view.poll(True, False)["events"][0]["message"], "示例")
        self.log.write_bytes((INFO + "again\n").encode())
        self.assertEqual(view.poll(True, False)["runtime"]["state"], "unknown")
        replacement = self.root / "rotation.log"
        replacement.write_bytes((INFO + "rotated\n").encode())
        replacement.replace(self.log)
        self.assertEqual(view.poll(True, False)["events"][0]["message"], "rotated")

    def test_bounded_scan_rejects_partial_record_and_oversize(self):
        self.log.write_bytes(("prefix" + INFO + "partial\n" + INFO + "next\n").encode())
        with patch.object(console, "_MAX_BYTES", self.log.stat().st_size - len("prefix")):
            report = self.snapshot()
            self.assertEqual(report["sources"]["lifecycle"], "limited")
            self.assertGreater(report["omitted"]["lifecycle"]["bytes"], 0)
            self.assertEqual([r["message"] for r in report["events"]], ["next"])
        self.log.write_bytes((INFO + "x" * 9000 + "\n" + LOADED + "\n").encode())
        self.assertEqual(len(self.snapshot()["events"]), 1)
        self.assertEqual(self.snapshot()["omitted"]["lifecycle"]["oversized"], 1)
        self.assertEqual(self.snapshot(tail=0)["runtime"]["state"], "activated")
        self.assertFalse(self.snapshot(tail=0)["events"])

    def test_clipped_partial_record_does_not_count_twice_or_reappear(self):
        self.log.write_bytes(b"x" * 100)
        watch = console.ConsoleFollow(PID, log=self.log)
        with patch.object(console, "_MAX_BYTES", 32):
            self.assertEqual(watch.poll()["omitted"]["lifecycle"], {"bytes": 100})
        hidden = (INFO + "hidden\n").encode()
        with self.log.open("ab") as stream:
            stream.write(hidden + (INFO + "ok\n").encode())
        report = watch.poll()
        self.assertEqual(report["omitted"]["lifecycle"], {"bytes": 100 + len(hidden)})
        self.assertEqual([x["message"] for x in report["events"]], ["ok"])

    def test_studio_does_not_finish_previous_sessions_unity_message(self):
        self.log.write_bytes((LOADED + "\n").encode())
        self.player.write_bytes((UNITY + "[ERROR] stale").encode())
        watch = console.ConsoleFollow(PID, log=self.log, player_log=self.player)
        watch.poll()
        with self.log.open("ab") as stream:
            stream.write((STAMP + "[XingShuRuntimeHost.Initialize] 规范运行时核心初始化完成\n").encode())
        with self.player.open("ab") as stream:
            stream.write(("still stale\n" + UNITY + "[ERROR] current\n").encode())
        report = watch.poll()
        self.assertEqual([x["message"] for x in report["events"]], ["current"])
        self.assertFalse(report["omitted"]["unity"])

    def test_studio_retains_activation_across_large_logs_and_resets_on_restart(self):
        self.log.write_text(LOADED + "\n", encoding="utf8")
        watch = console.ConsoleFollow(PID, log=self.log)
        watch.poll()["events"][0]["message"] = "changed"
        for _ in range(10):
            with self.log.open("ab") as stream:
                stream.write((b"x" * 99 + b"\n") * 540)
            report = watch.poll()
        self.assertEqual(report["runtime"]["state"], "activated")
        self.assertEqual(report["events"][0]["message"], "外部插件已激活")
        chunk = (INFO + "示例").encode()
        with self.log.open("ab") as stream:
            stream.write(chunk[:-2])
        self.assertEqual(len(watch.poll()["events"]), 1)
        with self.log.open("ab") as stream:
            stream.write(chunk[-2:] + b"\n")
        self.assertEqual(watch.poll()["events"][-1]["message"], "示例")
        with self.log.open("a", encoding="utf8") as stream:
            stream.write(STAMP + "[XingShuRuntimeHost.Initialize] 规范运行时核心初始化完成\n")
        restart = watch.poll()
        self.assertEqual(restart["runtime"]["state"], "unknown")
        self.assertFalse(restart["events"])

    def test_follow_counts_omissions_by_reason_and_source(self):
        self.log.write_text((INFO + "initial\n") * 6, encoding="utf8")
        cli = console._Console(PID, None, self.log, None, "info", 3)
        studio = console.ConsoleFollow(PID, log=self.log, tail=100)
        self.assertEqual(cli.poll(True)["omitted"]["lifecycle"], {"tail": 3})
        studio.poll()
        with self.log.open("a", encoding="utf8") as stream:
            stream.write("".join(INFO + str(i) + "\n" for i in range(510)))
        burst = cli.poll(True, False)
        self.assertEqual(burst["omitted"]["lifecycle"], {"burst": 10})
        self.assertEqual(burst["events"][0]["message"], "10")
        self.assertIn("增量条数限制 10 条", console.format_snapshot(burst))
        report = studio.poll()
        self.assertEqual(report["omitted"]["lifecycle"], {"burst": 10, "history": 406})
        self.assertFalse(report["omitted"]["unity"])
        self.assertEqual([x["message"] for x in report["events"]], list(map(str, range(410, 510))))
        self.assertEqual(report, studio.poll())
        self.assertFalse(cli.poll(True, False)["omitted"]["lifecycle"])
        with patch("sys.stdout", new=io.StringIO()) as output:
            main(["console", PID, "--log", str(self.log), "--json", "--tail", "1"])
        self.assertEqual(json.loads(output.getvalue())["omitted"]["lifecycle"]["tail"], 515)

    def test_rotate_between_stat_and_open_and_transient_busy(self):
        self.log.write_text(LOADED + "\n", encoding="utf8")
        watch = console.ConsoleFollow(PID, log=self.log)
        self.assertEqual(watch.poll()["runtime"]["state"], "activated")
        replacement = self.root / "replacement.log"
        replacement.write_text(INFO + "new\n", encoding="utf8")
        ordinary = console._ordinary

        def rotate(path):
            current = ordinary(path)
            if replacement.exists():
                replacement.replace(path)
            return current

        with patch.object(console, "_ordinary", side_effect=rotate):
            report = watch.poll()
        self.assertEqual(report["runtime"]["state"], "unknown")
        self.assertEqual([x["message"] for x in report["events"]], ["new"])
        with patch.object(console.os.path, "samestat", return_value=False) as compare:
            self.assertEqual(watch.poll()["sources"]["lifecycle"], "busy")
            self.assertEqual(compare.call_count, 2)
        self.assertEqual(watch.poll(), report)

    def test_project_selector_cli_and_explicit_log_isolation(self):
        project = self.root / "源码 示例"
        project.mkdir()
        (project / "plugin.json").write_text(json.dumps({
            "id": PID, "version": "1.0.0", "name": "Note", "category": "Demo",
            "author": "Local", "description": "Demo", "apiVersion": 1, "platforms": ["windows"],
        }))
        fake_home = self.root / "mock_user"
        profile = fake_home / "AppData/LocalLow/feimo/AstralParty_CN"
        profile.mkdir(parents=True)
        (profile / "xingshu_runtime_lifecycle.log").write_text(LOADED, encoding="utf8")
        with patch.dict(os.environ, USERPROFILE=str(fake_home)), patch("sys.stdout", new=io.StringIO()) as output:
            main(["console", str(project), "--game", str(self.game), "--json"])
            report = json.loads(output.getvalue())
            self.assertEqual(report["runtime"]["state"], "activated")
            self.assertEqual(report["id"], PID)
            self.assertNotIn("mock_user", output.getvalue())
            self.assertEqual(self.snapshot(game=self.game)["runtime"]["state"], "unknown")

    def test_console_needs_only_a_valid_manifest_id_while_editing(self):
        project = self.root / "editing"
        project.mkdir()
        cfg = project / "plugin.json"
        cfg.write_text(json.dumps({"id": PID, "version": "WIP", "description": None}))
        self.log.write_text(LOADED + "\n", encoding="utf8")
        watch = console.ConsoleFollow(project, log=self.log)
        self.assertEqual(watch.poll()["runtime"]["state"], "activated")
        for invalid in ('{"id":"org.a","id":"org.b"}', '{"id":false}', '{"id":"../demo"}', '{}'):
            cfg.write_text(invalid)
            with self.assertRaises(ValueError):
                console._plugin_id(project)
        cfg.unlink()
        self.player.write_text(json.dumps({"id": PID}))
        try:
            cfg.hardlink_to(self.player)
        except OSError:
            self.skipTest("No hard link support")
        with self.assertRaises(ValueError):
            console._plugin_id(project)

    def test_recovery_failure_precedes_restored_activation_without_overwriting_it(self):
        self.log.write_text("\n".join([
            diagnostic("failed", "待激活入口校验失败：入口与记录不一致", version="2.0.0"),
            diagnostic("failed", "已撤回未完成或入口损坏的插件更新", version="2.1.0"),
            diagnostic("failed", "插件恢复失败：旧记录损坏", "?", "?"),
            diagnostic("activated", "外部插件已激活", version="1.2.0"),
        ]), encoding="utf8")
        report = self.snapshot(level="error")
        self.assertEqual([x["version"] for x in report["events"]], ["2.0.0", "2.1.0"])
        self.assertEqual(report["unassigned"]["lifecycle"], 1)
        self.assertEqual(report["runtime"]["version"], "1.2.0")
        self.assertEqual(report["runtime"]["state"], "activated")

    def test_cli_follow_stops_at_interrupt(self):
        self.log.write_text(LOADED + "\n", encoding="utf8")
        with patch("sys.stdout", new=io.StringIO()) as output, patch("time.sleep", side_effect=KeyboardInterrupt):
            main(["console", PID, "--log", str(self.log), "--json", "--follow", "--tail", "0"])
            self.assertEqual(json.loads(output.getvalue())["events"], [])

    def test_bad_args_and_links(self):
        with self.assertRaises(ValueError):
            console.console_snapshot(PID)
        with self.assertRaises(ValueError):
            self.snapshot(tail=501)
        for target in ("../../not-an-id", "org.not valid", "con.foo", "org.test\n"):
            with self.assertRaises(ValueError):
                console.console_snapshot(target, log=self.log)
        self.player.write_text("test")
        try:
            self.log.hardlink_to(self.player)
        except OSError:
            self.skipTest("No hard link support")
        with self.assertRaises(ValueError):
            self.snapshot()


if __name__ == "__main__":
    unittest.main()
