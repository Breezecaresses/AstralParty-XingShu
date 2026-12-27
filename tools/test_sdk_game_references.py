"""Reference discovery with synthetic data only. No game, downloads, builds or DLL execution."""
import io
import json
import os
from pathlib import Path
import struct
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

import xingshu_sdk as cli
from community_sdk import environment as env, game_art, game_catalog, game_references as gr


def header():
    # Shape fixture only. No machine code, CLR metadata or executable content.
    raw = bytearray(512)
    raw[:2] = b"MZ"
    struct.pack_into("<I", raw, 60, 128)
    raw[128:132] = b"PE\0\0"
    struct.pack_into("<HHH", raw, 148, 224, 0x2000, 0x10b)
    struct.pack_into("<II", raw, 128+24+96+14*8, 4096, 72)
    return bytes(raw)


def asset(name):
    text = header().decode("utf-8", "surrogateescape")
    return SimpleNamespace(type=SimpleNamespace(name="TextAsset"),
                           read=lambda: SimpleNamespace(m_Name=name, m_Script=text))


class AutoReferences(unittest.TestCase):
    def mocked(self, item):
        self.addCleanup(item.stop)
        return item.start()

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        home = self.home = Path(temp.name).resolve()
        self.project = home / "本机示例"
        self.game = home / "选中 & 客户端"
        self.data = self.game / "AstralParty_CN_Data"
        self.data.mkdir(parents=True)
        self.mocked(patch.dict(os.environ, XINGSHU_SDK_REFS="", XINGSHU_SDK_NO_GAME_REFS="0",
                               XINGSHU_SDK_NO_PROFILE="1"))
        self.mocked(patch("subprocess.Popen", side_effect=AssertionError("unexpected process")))
        self.mocked(patch("urllib.request.urlopen", side_effect=AssertionError("unexpected network")))
        self.mocked(patch.object(env, "_profile_file", return_value=home / "local/CommunitySDK/sdk.json"))
        self.mocked(patch.object(env, "_sdk_dirs", return_value=[]))
        self.mocked(patch.object(env, "editors", return_value={}))
        self.find = self.mocked(patch.object(game_catalog, "discover", return_value=(self.data, "Steam 国服", {})))
        self.index = Mock()
        self.index.keys = {gr._ADDRESS: (1,)}
        self.index.bundles.return_value = [home / "active"]
        self.mocked(patch.object(game_art, "_catalog", return_value=self.index))
        self.objects = self.mocked(patch.object(game_art, "_bundled",
                                                return_value=[asset(n) for n in reversed(gr._NEEDED)]))

    def test_explicit_choice_is_authoritative_even_when_incomplete(self):
        self.project.mkdir()
        manual = self.project / "references"
        manual.mkdir()
        with self.assertRaises(cli.SdkProblem):
            cli.reference_set(self.project, None, self.game)
        for name in gr._ALLOWED[:2]:
            (manual / name).touch()
        self.assertEqual(cli.reference_set(self.project, None).source, "项目目录")
        with patch.dict(os.environ, XINGSHU_SDK_REFS=str(manual)):
            self.assertEqual(cli.reference_set(self.project, None).source, "环境变量")
            self.assertEqual(cli.reference_set(self.project, manual).source, "参数")
        self.find.assert_not_called()

    def test_static_probe_reuses_selected_game_without_writes_or_path_leaks(self):
        before = list(self.home.rglob("*"))
        with patch("sys.stdout", new=io.StringIO()) as output:
            cli.main(["env", "--game", str(self.game), "--json"])
            report = json.loads(output.getvalue())
        self.find.assert_called_once_with(self.game)
        self.assertEqual(report["referenceSource"], "本机游戏 · Steam 国服")
        self.assertEqual(report["gameReferences"][:2], list(gr._ALLOWED[:2]))
        self.assertNotIn(str(self.home), str(report))
        self.assertEqual(report["missingReferences"], [])
        self.assertEqual(len(report["missingUi"]), 3)
        self.assertEqual(report["compile"], "untested")
        self.assertEqual(before, list(self.home.rglob("*")))

    def test_clean_and_ambiguous_installs_never_borrow_from_another_game(self):
        self.objects.return_value = [asset(name) for name in gr._NEEDED if name != "XingShu.Runtime.dll"]
        self.assertIn("XingShu.Runtime.dll", gr.probe(self.game).notice)
        self.find.assert_called_once_with(self.game)
        self.index.bundles.return_value = ["one", "two"]
        self.assertFalse(gr.probe().images)
        self.index.keys[gr._ADDRESS] = (1, 2)
        self.assertFalse(gr.probe().images)
        self.objects.assert_called_once()
        self.find.return_value = None
        self.assertIn("所选目录", gr.probe(self.game).notice)

    def test_only_allowlisted_managed_files_are_selected_and_bad_input_fails_closed(self):
        self.objects.return_value.extend([asset("../evil.dll"), asset("unrelated.dll")])
        result = gr.probe()
        self.assertEqual(set(result.names), set(gr._NEEDED))
        self.objects.return_value.append(asset("mscorlib.dll"))
        self.assertFalse(gr.probe().images)
        self.assertFalse(gr._managed(b"MZ" + bytes(400)))
        self.assertFalse(gr._managed(header()[:260]))
        self.objects.side_effect = ValueError(str(self.home))
        self.assertNotIn(str(self.home), gr.probe().notice)
        self.objects.side_effect = ImportError()
        self.assertIn("UnityPy", gr.probe().notice)

    def test_no_game_scan_for_opt_out_offline_or_review(self):
        with patch.dict(os.environ, XINGSHU_SDK_NO_GAME_REFS="1"):
            self.assertFalse(gr.probe().images)
        with patch("sys.stdout", new=io.StringIO()), patch.object(cli, "Compiler") as compiler:
            cli.new_project(self.project, "org.example.game", show_commands=False)
            cli.main(["check", str(self.project)])
            cli.main(["preflight", str(self.project), "--review"])
            compiler.assert_not_called()
        self.find.assert_not_called()

    def test_loose_managed_install_must_be_self_contained(self):
        managed = self.data / "Managed"
        managed.mkdir()
        for name in (*gr._NEEDED, "UnityEngine.UI.dll"):
            (managed / name).write_bytes(header())
        self.assertIn("UnityEngine.UI.dll", gr.probe().names)
        self.objects.assert_not_called()
        (managed / "XingShu.Runtime.dll").unlink()
        self.assertNotIn("UnityEngine.UI.dll", gr.probe().names)

    def test_compiler_uses_one_temporary_set_and_editor_cache_is_separate(self):
        self.objects.return_value.append(asset("System.dll"))
        selected = cli.reference_set(self.project, None, self.game)
        compiler = Mock(quiet=True)
        with tempfile.TemporaryDirectory(dir=self.home) as tmp:
            paths = cli.checked_references(compiler, Path(tmp), "inspector", selected)
            self.assertTrue(all(path.is_relative_to(Path(tmp)) and path.read_bytes() == header() for path in paths))
            compiler.run.assert_called_once_with(Path(tmp), "inspector", "refs", paths[1], paths[0], *paths[2:])
        self.assertFalse(any(path.exists() for path in paths))
        self.assertFalse(self.project.exists())
        cached = selected.for_editor()
        self.assertEqual(cached, selected.for_editor())
        self.assertTrue(all(p.is_relative_to(self.home / "local") for p in cached))
        cached[0].write_bytes(b"changed")
        with self.assertRaises(ValueError):
            selected.for_editor()

    def test_il2cpp_ignores_stale_managed_and_relative_game_is_explicit(self):
        managed = self.data / "Managed"
        managed.mkdir()
        (self.data / "il2cpp_data").mkdir()
        for name in (*gr._NEEDED, "UnityEngine.UI.dll"):
            (managed / name).write_bytes(header())
        result = gr.probe(Path("."))
        self.find.assert_called_once_with(Path.cwd())
        self.assertNotIn("UnityEngine.UI.dll", result.names)
        self.index.bundles.assert_called_once_with("AstralParty.Runtime.dll")

    def test_localized_channel_excludes_shared_bundle_cache(self):
        localized = self.game / "吉星派对_Data"
        self.find.return_value = (localized, "TapTap 目录", {})
        self.index.caches = (localized / "com.unity.addressables", self.home / "shared")
        gr.probe(self.game)
        self.assertEqual(self.index.caches, (localized / "com.unity.addressables",))

    def test_incomplete_settings_references_explain_missing_modules_before_compiler(self):
        cli.new_project(self.project, "org.example.game", show_commands=False, template="settings")
        selected = cli.reference_set(self.project, None)
        with self.assertRaisesRegex(cli.SdkProblem, "UnityEngine.UI.dll"):
            cli.require_ui_references(self.project, selected)
        self.assertFalse((self.project / "dist").exists())


if __name__ == "__main__":
    unittest.main()
