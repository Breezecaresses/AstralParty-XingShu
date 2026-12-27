"""Static checks only. Block subprocesses, package creation and network access."""
import hashlib
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch
from zipfile import ZipInfo

import xingshu_sdk as cli
from community_sdk import dotnet_runtime as dr, environment, portable, studio, workspace


class OfflineDevelopment(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve() / "程序 & 组件"
        for guard in (patch.object(dr, "ROOT", self.root / "dotnet"),
                      patch.object(environment, "_load", return_value={}),
                      patch("subprocess.Popen", side_effect=AssertionError("unexpected process")),
                      patch("urllib.request.urlopen", side_effect=AssertionError("unexpected download")),
                      patch("sys.stdout", new=io.StringIO())):
            guard.start()
            self.addCleanup(guard.stop)

    def layout(self, root):
        for name in (*dr.REQUIRED, *dr.NOTICES):
            path = root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"fixture")
        return root

    def test_digest_checks_both_length_and_identity(self):
        sample = b"abc"
        with patch.object(dr, "SIZE", 3), patch.object(dr, "SHA512", hashlib.sha512(sample).hexdigest()):
            output = io.BytesIO()
            dr._digest(io.BytesIO(sample), output)
            self.assertEqual(output.getvalue(), sample)
            for data in (b"ab", b"abd", b"abcd"):
                with self.assertRaises(ValueError):
                    dr._digest(io.BytesIO(data))
        with self.assertRaisesRegex(ValueError, "runtime --full"):
            dr.check(self.root)

    def test_inventory_preserves_notices_and_rejects_bad_names(self):
        source = Mock()
        items = [ZipInfo(key) for key in (*dr.REQUIRED, "LICENSE.txt", "ThirdPartyNotices.txt")]
        source.infolist.return_value = items
        self.assertEqual(len(dr.inventory(source)), len(items))
        for bad in (items[:-1], items[1:], items+[ZipInfo("../outer")],
                    items+[ZipInfo("DotNet.EXE")], items+[ZipInfo("a\\..\\b")]):
            source.infolist.return_value = bad
            with self.assertRaises(ValueError):
                dr.inventory(source)

    @unittest.skipUnless(os.name == "nt", "Windows x64 layout")
    def test_pinned_host_precedes_path_but_honors_saved_choice(self):
        self.layout(dr.ROOT)
        other = self.layout(self.root / "另一个")
        with patch.object(environment, "_path_dirs", return_value=[other]):
            self.assertEqual(environment._discover(None), (dr.ROOT, dr.SDK))
            self.assertEqual(environment._discover(None, str(other)), (other, dr.SDK))
            self.assertEqual(cli.select_sdk(), (str(dr.ROOT / "dotnet.exe"),
                                               tuple(map(int, dr.SDK.split("."))), dr.ROOT / "sdk" / dr.SDK))
            decoy = dr.ROOT / "packs/Microsoft.NETCore.App.Ref/10.0.999/ref/net10.0/System.Runtime.dll"
            decoy.parent.mkdir(parents=True)
            decoy.touch()
            package = cli.reference_pack(dr.ROOT / "sdk" / dr.SDK, 10)
            self.assertEqual(package.name, dr.APP)
            self.assertIsNone(environment._sdk_version(dr.ROOT, self.root))
            (dr.ROOT / dr.REQUIRED[-1]).write_bytes(b"")
            self.assertFalse(dr.complete(dr.ROOT))
            self.assertEqual(environment._discover(None), (other, dr.SDK))

    def test_child_settings_only_apply_to_bundled_host(self):
        with patch.dict(os.environ, DOTNET_ROOT="elsewhere", DOTNET_STARTUP_HOOKS="old", MSBuildSDKsPath="old"):
            child = dr.child_env(dr.ROOT / "dotnet.exe")
            self.assertEqual(child["DOTNET_ROOT"], str(dr.ROOT))
            self.assertNotIn("DOTNET_STARTUP_HOOKS", child)
            self.assertNotIn("MSBUILDSDKSPATH", {key.upper() for key in child})
            self.assertEqual(os.environ["DOTNET_ROOT"], "elsewhere")
            self.assertEqual(dr.child_env("dotnet")["DOTNET_ROOT"], "elsewhere")

    def test_incomplete_license_is_not_an_available_bundled_host(self):
        for name in dr.NOTICES:
            self.layout(dr.ROOT)
            self.assertTrue(dr.complete(dr.ROOT))
            (dr.ROOT / name).write_bytes(b"")
            self.assertFalse(dr.complete(dr.ROOT))
            self.assertEqual(dr.layout_issue(dr.ROOT), "dotnet/" + name)

    def test_environment_explains_fallback_without_disclosing_absolute_paths(self):
        from community_sdk.game_references import Selection
        with patch.object(environment, "_discover", return_value=(self.root / "external", "8.0.400")), \
                patch.object(environment, "editors", return_value={}):
            report, _ = environment._diagnose(local=Selection())
        self.assertFalse(any(name == "随包 .NET" for name, *_ in environment._rows(report)))
        self.layout(dr.ROOT)
        self.assertFalse(any(name == "随包 .NET" for name, *_ in environment._rows(report)))
        target = f"sdk/{dr.SDK}/Roslyn/bincore/csc.dll"
        (dr.ROOT / target).unlink()
        issue, = [text for name, state, text in environment._rows(report) if state == "待修复"]
        self.assertIn("dotnet/" + target, issue)
        self.assertIn("其他本机 SDK 8.0.400", issue)
        self.assertNotIn(str(self.root), issue)
        report["dotnet"] = None
        self.assertIn("未找到可用的替代 SDK", str(list(environment._rows(report))))

    def test_full_is_opt_in_and_separate_from_standard_download(self):
        with patch.object(portable, "check") as python, patch.object(dr, "check") as sdk:
            cli.main(["runtime", "--full"])
            python.assert_called_once_with(fetch=False)
            sdk.assert_called_once_with(portable.cache_dir(), fetch=False)
        with patch.object(cli, "bundle") as dispatch:
            cli.main(["bundle", "--full"])
            self.assertEqual(dispatch.call_args.args[1].name, "XingShu-SDK-Full-win-x64.zip")
            self.assertEqual(dispatch.call_args.kwargs, {"include_runtime": True, "include_dotnet": True})
            for variant in ([], ["--portable"], ["--source-only"]):
                cli.main(["bundle", *variant])
                self.assertFalse(dispatch.call_args.kwargs["include_dotnet"])

    def test_compile_command_is_simulated_and_does_not_run_plugin(self):
        project = self.root / "示例"
        cli.new_project(project, "org.party.example", show_commands=False)
        with patch.object(cli, "Compiler") as factory, patch.object(cli, "smoke") as smoke, \
                patch.object(cli, "build_zip") as package:
            compiler = factory.return_value
            compiler.sdk = Path(dr.SDK)
            compiler.build.side_effect = lambda folder, name, *a, **k: folder / (name + ".dll")
            cli.main(["compile", str(project)])
            host, plugin = compiler.build.call_args_list
            self.assertEqual(host.args[1], "XingShu.Runtime")
            self.assertTrue(plugin.kwargs["simulated"])
            self.assertEqual(plugin.kwargs["extra"], [host.args[0] / "XingShu.Runtime.dll"])
            compiler.run.assert_not_called()
            smoke.assert_not_called()
            package.assert_not_called()
            self.assertFalse((project / "dist").exists())

    def test_powershell_and_studio_keep_local_paths_literal(self):
        project = self.root / "文档'$示例"
        binary = self.root / "runtime" / "python.exe"
        binary.parent.mkdir(parents=True)
        binary.touch()
        (binary.parent / "python314._pth").touch()
        with patch.object(cli, "TOOLS", self.root / "tools"):
            lines = cli.commands(project, False).splitlines()
        example = next(line for line in lines if " compile " in line)
        self.assertTrue(example.startswith("& '"))
        self.assertIn("python.exe'", example)
        self.assertIn("文档''$示例", example)
        args = studio.command("tool.py", "compile", project=str(project))
        self.assertEqual(args[-2:], ["compile", str(project)])

    def test_trial_dispatches_both_mock_platforms_without_real_host(self):
        project = self.root / "示例"
        cli.new_project(project, "org.party.example", show_commands=False)
        with patch.object(cli, "Compiler") as factory, patch.object(cli, "simulate_layout") as layout, \
                patch.object(cli, "build_zip") as package:
            compiler = factory.return_value
            compiler.build.side_effect = lambda folder, name, *a, **k: folder / (name + ".dll")
            layout.side_effect = lambda folder, *a: folder / "plugins"
            cli.main(["test", str(project)])
            self.assertEqual([call.args[-1] for call in compiler.run.call_args_list], ["desktop", "mobile"])
            self.assertTrue(all(call.args[1].name == "Smoke.dll" for call in compiler.run.call_args_list))
            package.assert_not_called()

    def test_compare_large_inputs_in_chunks_detects_different_tail(self):
        self.root.mkdir()
        left, right = self.root / "left", self.root / "right"
        prefix = b"x" * (1024*1024)
        left.write_bytes(prefix + b"1")
        right.write_bytes(prefix + b"1")
        with patch.object(Path, "read_bytes", side_effect=AssertionError("read entire file")):
            self.assertTrue(workspace._same_contents(left, right))
            right.write_bytes(prefix + b"2")
            self.assertFalse(workspace._same_contents(left, right))


if __name__ == "__main__":
    unittest.main()
