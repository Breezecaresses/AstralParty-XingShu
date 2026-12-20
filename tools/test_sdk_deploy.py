"""Pure filesystem tests. No game, compiler or DLL execution."""
from contextlib import nullcontext
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from community_sdk import deploy as sdk
from community_sdk.deploy import _blocked as check_processes, _lock as workshop_lock
from community_sdk.project import assembly, write_package


def header():
    # A non-executable fixture with just the PE and CLR directory fields.
    blob = bytearray(512)
    blob[:2] = b"MZ"
    blob[60] = 64
    blob[64:68] = b"PE\0\0"
    blob[84] = 224
    blob[87] = 32
    blob[88:90] = b"\x0b\x01"
    blob[180] = 16
    blob[296] = 1
    blob[300] = 72
    return bytes(blob)


class DeploymentTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.game = self.root / "模拟游戏"
        self.project = self.root / "示例 项目"
        self.project.mkdir()
        self.m = dict(id="org.party.example", name="提醒", version="1.0.0", author="SDK",
                      category="插件", description="测试房间提醒", apiVersion=1, platforms=["windows"])
        self.pid = self.m["id"]
        self.target = self.game / "xingshu/plugins" / self.pid
        self.target.parent.mkdir(parents=True)
        (self.game / sdk.EXES[0]).touch()
        self.state = self.game / "xingshu/.sdk-deploy" / self.pid
        self.prepare()
        for name, result in (("_blocked", None), ("_lock", nullcontext())):
            mock = patch.object(sdk, name, return_value=result)
            setattr(self, name, mock.start())
            self.addCleanup(mock.stop)

    def prepare(self, version="1.0.0", data=b"one", dll=None, extras=None):
        self.m["version"] = version
        (self.project / "plugin.json").write_text(json.dumps(self.m), encoding="utf-8")
        self.archive = self.root / f"{len(list(self.root.glob('*.zip')))}.zip"
        write_package(self.archive, self.m, dll or header(), {"assets/提示.txt": data, **(extras or {})})

    def action(self, restore=False, apply=True):
        return sdk.deploy(self.game, self.project, self.m, None if restore else self.archive,
                          apply=apply, restore=restore)

    def test_preview_and_redeployment(self):
        before = list(self.game.rglob("*"))
        preview = self.action(apply=False)
        self.assertEqual(preview["action"], "install")
        self.assertNotIn(str(self.root), json.dumps(preview))
        self.assertEqual(before, list(self.game.rglob("*")))
        self._lock.assert_not_called()
        self.assertEqual(self.action()["action"], "install")
        self.assertEqual(self.action()["action"], "unchanged")
        self.prepare(data=b"change")
        self.assertEqual(self.action()["changes"]["modified"], ["assets/提示.txt"])
        self.assertEqual(sdk.deployment_status(self.game, self.pid)["state"], "sdk")

    def test_upgrade_restore_and_remove_preserve_user_files_and_disabled(self):
        self.action()
        mark = assembly(self.m) + ".dll.disabled"
        (self.target / mark).touch()
        (self.target / "notes.txt").write_bytes(b"first")
        self.prepare("1.1.0", data=b"new")
        result = self.action()
        self.assertTrue(result["disabled"])
        self.assertEqual((self.game / result["backup"] / "notes.txt").read_bytes(), b"first")
        self.assertTrue((self.target / (assembly(self.m) + ".dll.disabled")).is_file())
        (self.target / "notes.txt").write_bytes(b"updated")
        (self.target / sdk.DISABLED).touch()
        self.prepare("1.2.0", data=b"third")
        self.action()
        self.assertEqual(self.action(restore=True)["version"], "1.1.0")
        self.assertEqual(self.action(restore=True)["version"], "1.0.0")
        self.assertEqual((self.target / "assets/提示.txt").read_bytes(), b"one")
        self.assertTrue((self.target / mark).is_file())
        self.assertTrue((self.target / sdk.DISABLED).is_file())
        result = self.action(restore=True)
        self.assertEqual(result["action"], "remove")
        self.assertFalse(self.target.exists())
        self.assertEqual((self.game / result["backup"] / "notes.txt").read_bytes(), b"updated")

    def test_windows_marker_spelling_survives_upgrade_and_undo(self):
        self.action()
        legacy = assembly(self.m) + ".dll.disabled"
        marker = self.target / ".XingShu-Disabled"
        marker.write_text("disabled-by-xingshu-engine\norg.else", encoding="utf8")
        with self.assertRaisesRegex(ValueError, "停用记录属于其他插件"):
            self.action(restore=True)
        marker.write_bytes(b"")
        (self.target / legacy.upper()).write_bytes(b"legacy")
        self.prepare("1.1.0")
        self.assertTrue(self.action()["disabled"])
        self.assertEqual((self.target / (assembly(self.m) + ".dll.disabled")).read_bytes(), b"legacy")
        self.assertTrue(self.action(restore=True)["disabled"])
        self.assertTrue((self.target / sdk.DISABLED).is_file())
        self.assertEqual((self.target / legacy).read_bytes(), b"legacy")

    def test_running_unknown_and_race(self):
        self._blocked.return_value = "请先退出"
        self.assertEqual(self.action(apply=False)["blocked"], "请先退出")
        with self.assertRaisesRegex(ValueError, "先退出"):
            self.action()
        self._blocked.side_effect = [None, "进程未知"]
        with self.assertRaisesRegex(ValueError, "进程未知"):
            self.action()
        self.assertFalse(self.target.exists())

    def test_native_wrong_game_and_platform(self):
        self.prepare(dll=b"MZnative")
        with self.assertRaisesRegex(ValueError, "托管"):
            self.action()
        self.m["platforms"] = ["android"]
        self.prepare()
        with self.assertRaisesRegex(ValueError, "windows"):
            self.action()
        self.m["platforms"] = ["windows"]
        self.prepare()
        (self.game / sdk.EXES[0]).unlink()
        with self.assertRaisesRegex(ValueError, "exe"):
            self.action()
        self.assertFalse(self.target.exists())

    def test_unmanaged_and_workshop(self):
        self.target.mkdir()
        with self.assertRaisesRegex(ValueError, "手动安装"):
            self.action()
        self.target.rmdir()
        folder = self.game / ".xingshu-mods/workshop-receipts"
        folder.mkdir(parents=True)
        receipt = {"installKind": "plugin_mod", "phase": "disabled",
                   "files": [{"target": "xingshu/plugins/" + self.pid + "/plugin.json"}]}
        path = folder / "test.json"
        path.write_text(json.dumps(receipt), encoding="utf-8-sig")
        self.assertEqual(sdk.deployment_status(self.game, self.pid)["state"], "workshop")
        with self.assertRaisesRegex(ValueError, "工坊"):
            self.action()
        path.write_text(json.dumps(dict(receipt, phase="restored")), encoding="utf-8")
        self.action()
        (self.target / sdk.WORKSHOP[0]).touch()
        with self.assertRaisesRegex(ValueError, "工坊"):
            self.action(restore=True)

    def test_different_project_and_modified_file(self):
        self.action()
        other = self.root / "other"
        other.mkdir()
        (other / "plugin.json").write_text(json.dumps(self.m), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "其他项目"):
            sdk.deploy(self.game, other, self.m, self.archive, apply=True)
        (self.target / "assets/提示.txt").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "本地修改"):
            self.action(restore=True)
        self.assertTrue(self.target.exists())

    def test_ownership_change_and_user_asset_collision(self):
        self.action()
        user = self.target / "assets/test.txt"
        user.write_bytes(b"mine")
        self.prepare(extras={"assets/test.txt": b"new"})
        with self.assertRaisesRegex(ValueError, "用户文件"):
            self.action()
        self.assertEqual(user.read_bytes(), b"mine")
        self._lock.side_effect = ValueError("busy")
        with self.assertRaisesRegex(ValueError, "busy"):
            self.action()

    def test_bad_path_and_hard_link(self):
        with self.assertRaises(ValueError):
            sdk.deployment_status(self.game, "../x")
        self.action()
        secret = self.root / "outside"
        secret.write_bytes(b"user")
        os.link(secret, self.target / "user.txt")
        with self.assertRaisesRegex(ValueError, "硬链接"):
            self.action(restore=True)
        self.assertEqual(secret.read_bytes(), b"user")

    def test_interruption_and_recovery(self):
        self.action()
        self.target.rename(self.state / "pending")
        self.assertEqual(sdk.deployment_status(self.game, self.pid)["state"], "recovery")
        with self.assertRaisesRegex(ValueError, "中断"):
            self.action()
        self.assertEqual(self.action(restore=True)["action"], "recover")
        self.assertEqual((self.target / "assets/提示.txt").read_bytes(), b"one")

    def test_existing_duplicate_id_in_another_folder(self):
        other = self.target.parent / "another"
        other.mkdir()
        (other / "plugin.json").write_text(json.dumps(self.m), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "同一 ID"):
            self.action()
        self.assertFalse(self.target.exists())

    def test_candidate_scan_uses_declared_entry_and_falls_back_to_loose_dlls(self):
        other = self.target.parent / "legacy"
        other.mkdir()
        (other / f"{self.pid}.v0_8_0.dll").touch()
        with self.assertRaisesRegex(ValueError, "同 ID"):
            self.action(apply=False)
        patch_dir = other / "hotpatches"
        patch_dir.mkdir()
        (patch_dir / "current.dll").touch()
        (other / "mod.json").write_text(json.dumps({"id": "org.other", "activeDll": "hotpatches/current.dll"}))
        self.assertEqual(self.action()["action"], "install")
        (patch_dir / "current.dll").unlink()
        with self.assertRaisesRegex(ValueError, "同 ID"):
            self.action()
        (other / f"{self.pid}.v0_8_0.dll").unlink()
        (other / f"{self.pid}.copy.v0_8_0.dll").touch()
        self.assertEqual(self.action()["action"], "unchanged")
        (other / (self.pid.upper() + ".DLL")).touch()
        with self.assertRaisesRegex(ValueError, "同 ID"):
            self.action()

    def test_host_dot_names_are_valid_for_declared_entries_only(self):
        other = self.target.parent / "other"
        patches = other / ".hotpatches"
        patches.mkdir(parents=True)
        (patches / ".addon.dll").touch()
        (other / (self.pid + ".dll")).touch()
        manifest = other / "mod.json"
        manifest.write_text(json.dumps({"activeDll": r".hotpatches\.addon.dll"}))
        self.assertEqual(self.action(apply=False)["action"], "install")
        for invalid in ("../entry.dll", "./entry.dll", "/entry.dll", "C:/entry.dll", "aux.dll",
                        ".hotpatches/../entry.dll", "dir./entry.dll", "dir /entry.dll"):
            with self.subTest(path=invalid), self.assertRaises(ValueError):
                sdk._entry(other, invalid)
        with self.assertRaises(ValueError):
            sdk.asset(self.pid + "/assets/.private.txt")

    def test_host_sidecar_keys_are_case_insensitive_for_candidates_and_status(self):
        other = self.target.parent / "legacy"
        patches = other / "hotpatches"
        patches.mkdir(parents=True)
        name = f"{self.pid}.v0_8_0.dll"
        (patches / name).touch()
        sidecar = other / "mod.json"
        sidecar.write_text(json.dumps({"Id": "org.other", "ActiveDll": "hotpatches/" + name}))
        with self.assertRaisesRegex(ValueError, "同 ID"):
            self.action(apply=False)
        (patches / name).rename(patches / "plugin.dll")
        sidecar.write_text(json.dumps({"ID": self.pid, "File": "hotpatches/plugin.dll",
                                       "Version": "0.8.0", "PreviousFile": "old.dll"}))
        with self.assertRaisesRegex(ValueError, "同一 ID"):
            self.action(apply=False)
        other.rename(self.target)
        (self.target / "old.dll.disabled").touch()
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["version"], status["integrity"], status["disabled"]), ("0.8.0", "present", True))

    def test_host_sidecar_rejects_case_duplicate_keys_without_relaxing_source(self):
        other = self.target.parent / "legacy"
        other.mkdir()
        (other / "mod.json").write_text(json.dumps({"id": "org.other", "Id": self.pid}))
        with self.assertRaisesRegex(ValueError, "legacy/mod.json"):
            self.action(apply=False)
        (self.project / "plugin.json").write_text(json.dumps({"Id": self.pid}))
        with self.assertRaisesRegex(ValueError, "ID"):
            sdk.read_restore_id(self.project)

    def test_undo_own_first_install_with_broken_neighbor_and_incomplete_source(self):
        self.action()
        neighbor = self.target.parent / "broken"
        neighbor.mkdir()
        (neighbor / "plugin.json").write_text("{")
        (neighbor / (self.pid + ".dll")).touch()
        with self.assertRaisesRegex(ValueError, r"broken/plugin.json"):
            self.action(apply=False)
        config = self.project / "plugin.json"
        config.write_text(json.dumps({"id": self.pid, "description": "", "file": "ignored"}), encoding="utf-8-sig")
        identity = {"id": sdk.read_restore_id(self.project)}
        preview = sdk.deploy(self.game, self.project, identity, None, restore=True)
        self.assertEqual(preview["action"], "remove")
        result = sdk.deploy(self.game, self.project, identity, None, restore=True, apply=True, expected=preview["plan"])
        self.assertTrue(result["applied"])
        self.assertFalse(self.target.exists())
        self.assertEqual((neighbor / "plugin.json").read_text(), "{")

    def test_restore_of_previous_version_still_checks_collision_and_ownership(self):
        self.action()
        self.prepare("1.1.0")
        self.action()
        other = self.target.parent / "another"
        other.mkdir()
        (other / (self.pid + ".dll")).touch()
        with self.assertRaisesRegex(ValueError, "同 ID"):
            self.action(restore=True)
        (other / (self.pid + ".dll")).unlink()
        project = self.root / "wrong"
        project.mkdir()
        (project / "plugin.json").write_text(json.dumps({"id": self.pid}))
        with self.assertRaisesRegex(ValueError, "其他项目"):
            sdk.deploy(self.game, project, {"id": self.pid}, None, restore=True, apply=True)
        (self.project / "plugin.json").write_text(json.dumps({"id": self.pid}))
        self.assertEqual(self.action(restore=True)["version"], "1.0.0")

    def test_undo_checks_id_format_json_and_links(self):
        path = self.project / "plugin.json"
        for bad in ('{"id":"org.x","id":"org.y"}', '{"id":"org.x","value":NaN}', '{"id":"org.x"', '{}',
                    '{"id":"org.x_"}', '{"id":"../x"}', '{"id":"system.plugin"}', '{"id":false}'):
            path.write_text(bad)
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                sdk.read_restore_id(self.project)
        path.write_text(json.dumps({"id": "other.plugin"}))
        with self.assertRaisesRegex(ValueError, "ID"):
            self.action(restore=True)
        os.link(path, self.root / "copy.json")
        with self.assertRaisesRegex(ValueError, "硬链接"):
            sdk.read_restore_id(self.project)

    def test_profile_and_empty_directories_follow_the_rollback_chain(self):
        self.action()
        (self.target / ".prefs.ini").write_bytes(b"untouched")
        (self.target / ".cache/empty").mkdir(parents=True)
        (self.target / "assets/empty").mkdir()
        (self.target / sdk.DISABLED).touch()
        self.prepare("1.1.0")
        for restore in (False, True):
            preview = self.action(apply=False, restore=restore)
            self.assertEqual((preview["extraFiles"], preview["extraDirectories"]), (1, 3))
            self.action(restore=restore)
            self.assertEqual((self.target / ".prefs.ini").read_bytes(), b"untouched")
            self.assertTrue((self.target / ".cache/empty").is_dir())
            self.assertTrue((self.target / "assets/empty").is_dir())
        result = self.action(restore=True)
        self.assertEqual((result["extraFiles"], result["extraDirectories"]), (1, 3))
        self.assertEqual((self.game / result["backup"] / ".prefs.ini").read_bytes(), b"untouched")

    def test_asset_cannot_replace_empty_user_directory(self):
        self.action()
        cache = self.target / "assets/cache.txt"
        cache.mkdir()
        self.prepare(extras={"assets/cache.txt": b"resource"})
        with self.assertRaisesRegex(ValueError, "用户目录"):
            self.action()
        self.assertTrue(cache.is_dir())

    def test_user_directory_survives_temporary_shared_assets_and_restore(self):
        self.action()
        marker = self.target / sdk.OWNER
        self.assertNotIn("sharedDirectories", json.loads(marker.read_bytes()))
        shared = self.target / "assets/empty"
        shared.mkdir()
        self.prepare("1.1.0", extras={"assets/empty/resource.txt": b"one", "assets/owned/tmp.txt": b"new"})
        self.assertEqual(self.action()["extraDirectories"], 1)
        self.assertEqual(json.loads(marker.read_bytes())["sharedDirectories"], ["assets/empty"])
        self.prepare("1.2.0")
        for restore in (False, True, True):
            preview = self.action(apply=False, restore=restore)
            self.assertEqual(preview["extraDirectories"], 1)
            self.action(restore=restore)
            self.assertTrue(shared.is_dir())
        self.assertFalse(any(shared.iterdir()))
        self.assertFalse((self.target / "assets/owned").exists())
        self.assertNotIn("sharedDirectories", json.loads(marker.read_bytes()))

    def test_shared_directories_are_bounded_metadata_not_staging_paths(self):
        self.action()
        (self.target / "assets/empty").mkdir()
        self.prepare("1.1.0", extras={"assets/empty/resource.txt": b"one"})
        _, files = sdk._payload(self.archive, self.m)
        limit = len(sdk._record_bytes("a" * 64, files, "b" * 32))
        with patch.object(sdk, "RECORD_LIMIT", limit), self.assertRaisesRegex(ValueError, "记录过大"):
            self.action(apply=False)
        self.action()
        marker = self.target / sdk.OWNER
        original = json.loads(marker.read_bytes())
        outside = self.target.parent / "outside"
        for paths in (["../outside"], ["assets/missing"], [str(outside)], ["assets", "assets"], [None], {}):
            marker.write_text(json.dumps(dict(original, sharedDirectories=paths)))
            with self.subTest(paths=paths), self.assertRaisesRegex(ValueError, "共享目录"):
                self.action(restore=True)
            self.assertFalse(outside.exists())

    def test_asset_cannot_replace_parent_of_nested_empty_user_directory(self):
        self.prepare(extras={"assets/cache.txt/initial.txt": b"resource"})
        self.action()
        empty = self.target / "assets/cache.txt/empty"
        empty.mkdir()
        self.prepare(extras={"assets/cache.txt": b"resource"})
        with self.assertRaisesRegex(ValueError, "用户目录"):
            self.action(apply=False)
        self.assertTrue(empty.is_dir())

    def test_unicode_record_is_bounded_even_at_package_entry_limit(self):
        resources = {f"assets/图{'é' * 78}{i:03}.txt": b"sample" for i in range(253)}
        self.prepare(extras=resources)
        preview = self.action(apply=False)
        self.assertEqual(len(preview["changes"]["added"]), 256)
        with patch.object(sdk, "RECORD_LIMIT", 1024), self.assertRaisesRegex(ValueError, "记录过大"):
            self.action(apply=False)
        self.assertFalse(self.target.exists())
        self.action()
        raw = (self.target / sdk.OWNER).read_bytes()
        self.assertLessEqual(len(raw), sdk.RECORD_LIMIT)
        self.assertGreater(len(json.dumps(json.loads(raw))), sdk.RECORD_LIMIT)
        self.assertEqual(self.action(restore=True)["action"], "remove")

    def test_disk_checks_presence_and_identity_without_reading_dll(self):
        self.action()
        dll = self.target / (assembly(self.m) + ".dll")
        with patch.object(sdk, "_read", wraps=sdk._read) as read:
            status = sdk.deployment_status(self.game, self.pid)
            self.assertEqual((status["state"], status["integrity"]), ("sdk", "present"))
            self.assertNotIn(dll, [c.args[0] for c in read.call_args_list])
        dll.unlink()
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["state"], status["integrity"]), ("sdk", "missing"))
        (self.target / sdk.OWNER).write_text("{}")
        (self.target / "plugin.json").write_text(json.dumps({"id": "org.other", "version": "9.9.9"}))
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["state"], status["integrity"], status["version"]), ("unknown", "invalid", None))
        (self.target / sdk.OWNER).unlink()
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["state"], status["integrity"], status["version"]), ("manual", "invalid", None))

    def test_workshop_cache_and_engine_owned_orphan_flags(self):
        folder = self.game / ".xingshu-mods/workshop-receipts"
        folder.mkdir(parents=True)
        receipt = {"installKind": "plugin_mod", "phase": "disabled",
                   "files": [{"target": "xingshu/plugins/" + self.pid + "/plugin.json"}]}
        path = folder / "test.json"
        path.write_text(json.dumps(receipt))
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["state"], status["integrity"], status["disabled"]), ("workshop", "offline", True))
        path.write_text(json.dumps(dict(receipt, phase="restored")))
        self.action()
        (self.target / "hotpatches").mkdir()
        orphan = self.target / "hotpatches/old.dll.disabled"
        orphan.write_text("unrelated")
        self.assertFalse(sdk.deployment_status(self.game, self.pid)["disabled"])
        orphan.write_text("disabled-by-xingshu-engine\n", encoding="utf-8-sig")
        self.assertTrue(sdk.deployment_status(self.game, self.pid)["disabled"])
        self.prepare("1.1.0")
        self.assertTrue(self.action()["disabled"])
        self.assertTrue(orphan.exists())
        orphan.unlink()
        current = self.target / (assembly(self.m) + ".dll.disabled")
        current.touch()
        self.assertTrue(sdk.deployment_status(self.game, self.pid)["disabled"])
        (self.target / sdk.DISABLED).write_text("disabled-by-xingshu-engine\norg.else")
        self.assertEqual(sdk.deployment_status(self.game, self.pid)["integrity"], "invalid")
        with self.assertRaisesRegex(ValueError, "停用记录属于其他插件"):
            self.action(restore=True)

    def test_declared_previous_flag_is_effective_even_without_old_dll(self):
        self.target.mkdir()
        (self.target / "current.dll").touch()
        (self.target / "mod.json").write_text(json.dumps({
            "id": self.pid, "activeDll": "current.dll", "previousFile": "old.dll",
        }))
        (self.target / "ignored.dll.disabled").touch()
        (self.target / "ignored.dll").touch()
        status = sdk.deployment_status(self.game, self.pid)
        self.assertEqual((status["state"], status["integrity"], status["disabled"]), ("manual", "present", False))
        (self.target / "old.dll.disabled").touch()
        self.assertTrue(sdk.deployment_status(self.game, self.pid)["disabled"])

    def test_plan_protects_previous_link_on_same_version_rebuild_and_restore(self):
        self.action()
        self.prepare("1.1.0")
        self.action()
        self.prepare("1.2.0")
        result = self.action()
        self.prepare("1.2.0", data=b"new bytes")
        for restore in (False, True):
            path = (self.game / result["backup"] if restore else self.target) / sdk.OWNER
            old = path.read_bytes()
            preview = self.action(restore=restore, apply=False)
            path.write_text(json.dumps(dict(json.loads(old), previous=None)))
            with self.assertRaisesRegex(ValueError, "重新预览"):
                sdk.deploy(self.game, self.project, self.m, None if restore else self.archive,
                           apply=True, restore=restore, expected=preview["plan"])
            path.write_bytes(old)
        self.assertEqual(self.action(restore=True)["version"], "1.1.0")
        self.assertEqual(self.action(restore=True)["version"], "1.0.0")

    def test_recover_rechecks_pending_identity_and_contents(self):
        self.action()
        pending = self.state / "pending"
        self.target.rename(pending)
        preview = self.action(restore=True, apply=False)
        marker = pending / sdk.OWNER
        meta = json.loads(marker.read_bytes())
        marker.write_text(json.dumps(dict(meta, key="a" * 32)))
        with self.assertRaisesRegex(ValueError, "重新预览"):
            sdk.deploy(self.game, self.project, self.m, None, restore=True, apply=True, expected=preview["plan"])
        self.assertFalse(self.target.exists())
        self.assertTrue(pending.exists())

    def test_plan_protects_deep_links_but_does_not_read_archived_resources_or_orphans(self):
        self.action()
        self.prepare("1.1.0")
        oldest = self.game / self.action()["backup"]
        self.prepare("1.2.0")
        earlier = self.game / self.action()["backup"]
        self.prepare("1.3.0")
        self.action()
        self.prepare("1.4.0")
        orphan = self.state / ("f" * 32)
        orphan.mkdir()
        (orphan / sdk.OWNER).write_text("{")
        marker = earlier / sdk.OWNER
        original = marker.read_bytes()
        for restore in (False, True):
            with patch.object(sdk, "_read", wraps=sdk._read) as read:
                preview = self.action(restore=restore, apply=False)
            archived = {c.args[0] for c in read.call_args_list if c.args[0].is_relative_to(self.state)}
            self.assertIn(oldest / sdk.OWNER, archived)
            self.assertIn(marker, archived)
            self.assertFalse(any(p.is_relative_to(orphan) for p in archived))
            self.assertFalse(any(p.name != sdk.OWNER and (p.is_relative_to(earlier) or p.is_relative_to(oldest))
                                 for p in archived))
            marker.write_text(json.dumps(dict(json.loads(original), previous=None)))
            with self.assertRaisesRegex(ValueError, "重新预览"):
                sdk.deploy(self.game, self.project, self.m, None if restore else self.archive,
                           apply=True, restore=restore, expected=preview["plan"])
            marker.write_bytes(original)
        self.assertEqual(self.action(restore=True)["version"], "1.2.0")

    def test_history_rejects_cycles_wrong_owner_and_missing_markers_before_publish(self):
        self.action()
        self.prepare("1.1.0")
        oldest = self.game / self.action()["backup"]
        self.prepare("1.2.0")
        self.action()
        current = json.loads((self.target / sdk.OWNER).read_bytes())
        marker = oldest / sdk.OWNER
        original = json.loads(marker.read_bytes())
        for change, message in ((dict(previous=current["key"]), "循环引用"), (dict(owner="0" * 64), "其他项目"),
                                (dict(key="1" * 32), "备份与当前版本"), (dict(previous="2" * 32), "缺失或损坏")):
            marker.write_text(json.dumps(dict(original, **change)))
            for restore in (False, True):
                with self.subTest(change=change, restore=restore), self.assertRaisesRegex(ValueError, message):
                    self.action(restore=restore)
            self.assertEqual(json.loads((self.target / sdk.OWNER).read_bytes()), current)

    def test_interruption_confirmation_also_checks_pending_ancestry(self):
        self.action()
        self.prepare("1.1.0")
        self.action()
        self.prepare("1.2.0")
        earlier = self.game / self.action()["backup"]
        pending = self.state / "pending"
        self.target.rename(pending)
        preview = self.action(restore=True, apply=False)
        marker = earlier / sdk.OWNER
        original = marker.read_bytes()
        marker.write_text(json.dumps(dict(json.loads(original), previous=None)))
        with self.assertRaisesRegex(ValueError, "重新预览"):
            sdk.deploy(self.game, self.project, self.m, None, apply=True, restore=True, expected=preview["plan"])
        self.assertFalse(self.target.exists())
        marker.write_bytes(original)
        self.assertEqual(self.action(restore=True)["action"], "recover")
        self.assertEqual(self.action(restore=True)["version"], "1.1.0")

    def test_preview_rejects_duplicate_pending_key_before_archiving_live_version(self):
        self.action()
        self.prepare("1.1.0")
        previous = self.game / self.action()["backup"]
        pending = self.state / "pending"
        previous.rename(pending)
        marker = pending / sdk.OWNER
        original = marker.read_bytes()
        current = json.loads((self.target / sdk.OWNER).read_bytes())
        marker.write_text(json.dumps(dict(json.loads(original), key=current["key"])))
        with self.assertRaisesRegex(ValueError, "标识冲突"):
            self.action(apply=False)
        marker.write_bytes(original)
        previous.mkdir()
        with self.assertRaisesRegex(ValueError, "标识冲突"):
            self.action(restore=True, apply=False)
        self.assertEqual(json.loads((self.target / sdk.OWNER).read_bytes()), current)
        previous.rmdir()
        self.assertEqual(self.action(restore=True)["version"], "1.0.0")

    def test_backup_is_rechecked_after_staging_before_swap(self):
        self.action()
        self.prepare("1.1.0")
        result = self.action()
        original = sdk._inventory

        def inject(folder, *args):
            data = original(folder, *args)
            if folder.name == "new":
                (self.game / result["backup"] / ".prefs.ini").write_bytes(b"new")
            return data

        with patch.object(sdk, "_inventory", side_effect=inject), self.assertRaisesRegex(ValueError, "重新预览"):
            self.action(restore=True)
        self.assertEqual(sdk.deployment_status(self.game, self.pid)["version"], "1.1.0")

    def test_backup_cannot_choose_arbitrary_path(self):
        self.action()
        marker = self.target / sdk.OWNER
        meta = json.loads(marker.read_bytes())
        marker.write_text(json.dumps(dict(meta, previous="../outside")), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "备份标识"):
            self.action(restore=True)

    def test_rejects_pending_workshop_recovery(self):
        journal = self.target.parent / ".xingshu-transactions" / self.pid
        journal.mkdir(parents=True)
        with self.assertRaisesRegex(ValueError, "工坊恢复"):
            self.action()

    def test_parallel_deploy_guard_in_fake_install(self):
        if os.name != "nt":
            self.skipTest("Win32 exclusive workshop handle")
        with workshop_lock(self.game):
            with self.assertRaisesRegex(ValueError, "工坊锁") as conflict:
                with workshop_lock(self.game):
                    self.fail("overlapping lock")
            self.assertEqual(conflict.exception.code, "workshop_busy")
            self.assertIn("稍后重试", conflict.exception.hint)
            self.assertNotIn(str(self.game), conflict.exception.hint)
        with workshop_lock(self.game):
            self.assertTrue((self.game / ".xingshu-mods/operation.lock").is_file())

    def test_inaccessible_lock_does_not_report_another_installer(self):
        denied = sdk._WorkshopLockError(5)
        self.assertEqual(denied.code, "workshop_lock_unavailable")
        self.assertIn("权限", denied.hint)
        self.assertNotIn(str(self.game), denied.hint)

    def test_process_check_fails_closed(self):
        if os.name != "nt":
            self.assertIn("Windows", check_processes())
            return
        with patch.object(sdk, "_running", side_effect=[False, True, OSError("permission denied")]):
            self.assertIsNone(check_processes())
            self.assertIn("先关闭游戏", check_processes())
            self.assertIn("无法确认", check_processes())

    def test_legacy_marker_survives_without_resetting_user_choice(self):
        self.action()
        (self.target / sdk.DISABLED).touch()
        self.prepare("1.1.0")
        self.action()
        (self.target / sdk.DISABLED).unlink()
        self.assertFalse(self.action(restore=True)["disabled"])
        self.assertFalse((self.target / sdk.DISABLED).exists())

    def test_plan_rejects_a_concurrent_same_version_revision(self):
        self.action()
        before = self.action(restore=True, apply=False)
        self.prepare(data=b"changed")
        self.action()
        with self.assertRaisesRegex(ValueError, "重新预览"):
            sdk.deploy(self.game, self.project, self.m, None, apply=True, restore=True, expected=before["plan"])
        self.assertEqual((self.target / "assets/提示.txt").read_bytes(), b"changed")

    def test_publish_failure_rolls_back(self):
        self.action()
        self.prepare(data=b"new")
        rename = Path.rename

        def fail(source, dest):
            if source.name == "new":
                raise OSError("locked")
            return rename(source, dest)

        with patch.object(Path, "rename", fail), self.assertRaisesRegex(OSError, "locked"):
            self.action()
        self.assertEqual((self.target / "assets/提示.txt").read_bytes(), b"one")
        self.assertEqual(self.action()["action"], "update")

    def test_finalizing_old_archive_can_be_retried(self):
        self.action()
        self.prepare(data=b"new")
        rename = Path.rename

        def fail(source, dest):
            if source.name == "pending":
                raise OSError("locked")
            return rename(source, dest)

        with patch.object(Path, "rename", fail):
            result = self.action()
        self.assertTrue(result["backup"].endswith("pending"))
        self.assertEqual(self.action(restore=True)["action"], "restore")
        self.assertEqual((self.target / "assets/提示.txt").read_bytes(), b"one")


if __name__ == "__main__":
    unittest.main()
