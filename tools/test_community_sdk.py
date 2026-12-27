"""Run with python -B tools/test_community_sdk.py. No network or Unity needed."""
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import xingshu_sdk as cli
from community_sdk.project import assembly, inputs, inspect_package, manifest, sha, write_package
from community_sdk.workspace import publish


class CommunityTests(unittest.TestCase):
    def setUp(self):
        profile = patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1", XINGSHU_SDK_NO_GAME_REFS="1")
        profile.start()
        self.addCleanup(profile.stop)
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.p = self.root / "示例 项目"
        with patch("sys.stdout", new=io.StringIO()):
            cli.new_project(self.p, "org.party.example")
        self.config = self.p / "plugin.json"
        self.m = json.loads(self.config.read_bytes())

    def test_scaffold_does_not_replace_work(self):
        (self.p / "Plugin.cs").write_text("mine")
        with self.assertRaises(ValueError):
            cli.new_project(self.p, self.m["id"])
        self.assertEqual((self.p / "Plugin.cs").read_text(), "mine")

    def test_demo_refuses_existing_directory_before_compiling(self):
        source = self.p / "Plugin.cs"
        source.write_text("do not run")
        with patch.object(cli, "Compiler") as compiler, self.assertRaisesRegex(ValueError, "已存在"):
            cli.main(["demo", str(self.p)])
        compiler.assert_not_called()
        self.assertEqual(source.read_text(), "do not run")

    def test_manifest(self):
        for key, wrong in {
            "id": ["../x", "org..x", "con.foo", "xingshu.runtime2", "com.X", "a" * 64 + ".x"],
            "version": ["1.0", "1.02.3", "v2.0.0", "../4"],
            "platforms": [None, [], ["windows", "windows"], ["ios"], [{}]],
            "apiVersion": [True, "1", 2], "name": ["x", "ab\ncd"], "author": [""],
            "file": ["other.dll"], "entryAssembly": ["old.dll"],
        }.items():
            for value in wrong:
                with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                    manifest(json.dumps({**self.m, key: value}).encode())
        with self.assertRaisesRegex(ValueError, "多次"):
            manifest(b'{"id":"a","id":"b"}')

    def test_opt_in_sources_and_resources(self):
        for folder in ("src/sub", "assets/maps", "references", "obj", "dist"):
            (self.p / folder).mkdir(parents=True)
        for file in ("src/sub/X.cs", "obj/Y.cs", "references/UnityEngine.dll", "dist/Old.dll", "assets/maps/提示.txt"):
            (self.p / file).write_bytes(b"test")
        _, sources, assets = inputs(self.p)
        self.assertEqual({i.name for i in sources}, {"X.cs", "Plugin.cs"})
        self.assertEqual(assets, {"assets/maps/提示.txt": b"test"})
        for file in ("assets/Other.dll", "assets/tool.ps1", "assets/y/a/b.txt"):
            path = self.p / file
            path.parent.mkdir(parents=True, exist_ok=True)
            path.touch()
            with self.assertRaises(ValueError):
                inputs(self.p)
            path.unlink()

    def test_case_mistakes(self):
        for folder in ("Assets", "Src"):
            (self.p / folder).mkdir()
            with self.assertRaisesRegex(ValueError, "小写"):
                inputs(self.p)
            (self.p / folder).rmdir()

    def test_same_id_version_reproducible_no_clobber(self):
        one, two = self.root / "1.zip", self.root / "2.zip"
        write_package(one, self.m, b"MZ123", {})
        write_package(two, dict(reversed(list(self.m.items()))), b"MZ123", {})
        self.assertEqual(sha(one.read_bytes()), sha(two.read_bytes()))
        dest = self.root / "other" / "release.zip"
        publish(one, dest)
        publish(two, dest)
        two.write_bytes(b"another")
        with self.assertRaises(ValueError):
            publish(two, dest)
        self.assertEqual(dest.read_bytes(), one.read_bytes())

    def test_release_can_reuse_only_identical_contents_and_metadata(self):
        source = self.root / "source.zip"
        assets = {"assets/notes.txt": b"notes" * 2048}
        write_package(source, self.m, b"MZ" + b"abc" * 2048, assets)
        m, files, _ = inputs(self.p)
        actual = cli.release_path(self.p, m)
        actual.parent.mkdir()
        for change in ("compression", "dll", "asset", "manifest", "comment", "suffix", "permissions",
                       "order", "local_date", "reserved", "volume", "disk_count", "padded_stream"):
            with self.subTest(change=change), tempfile.TemporaryDirectory(dir=self.root) as tmp:
                rebuilt = Path(tmp) / "plugin.zip"
                rebuilt.write_bytes(source.read_bytes())
                with zipfile.ZipFile(rebuilt) as src, zipfile.ZipFile(actual, "w") as dst:
                    entries = src.infolist()
                    if change == "order":
                        entries.reverse()
                    for entry in entries:
                        data = src.read(entry)
                        if change == "manifest" and entry.filename.endswith("plugin.json"):
                            data += b" "
                        if change == "asset" and entry.filename.endswith("notes.txt"):
                            data += b"x"
                        if change == "permissions":
                            entry.external_attr = 0o100755 << 16
                        dst.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=0)
                    if change == "comment":
                        dst.comment = b"unexpected"
                if change == "suffix":
                    with actual.open("ab") as stream:
                        stream.write(b"unexpected")
                if change in ("local_date", "reserved", "volume", "disk_count"):
                    raw = bytearray(actual.read_bytes())
                    central = raw.index(b"PK\x01\x02")
                    end = raw.rindex(b"PK\x05\x06")
                    # These fields can disagree with the logical entries returned by ZipFile.
                    offset = {"local_date": 12, "reserved": central + 7, "volume": central + 34,
                              "disk_count": end + 8}[change]
                    raw[offset] ^= 1
                    actual.write_bytes(raw)
                if change == "padded_stream":
                    # Append one byte inside the last compressed entry, keeping
                    # the declared lengths and central directory offset in sync.
                    raw = bytearray(actual.read_bytes())
                    central = raw.index(b"PK\x01\x02")
                    with zipfile.ZipFile(actual) as z:
                        last = z.infolist()[-1]
                    struct.pack_into("<I", raw, last.header_offset + 18, last.compress_size + 1)
                    struct.pack_into("<I", raw, raw.rindex(b"PK\x01\x02") + 20, last.compress_size + 1)
                    struct.pack_into("<I", raw, raw.rindex(b"PK\x05\x06") + 16, central + 1)
                    raw[central:central] = b"!"
                    actual.write_bytes(raw)
                if change == "dll":
                    rebuilt.unlink()
                    write_package(rebuilt, m, b"MZdifferent", assets)
                self.assertNotEqual(rebuilt.read_bytes(), actual.read_bytes())
                chosen = cli.release_candidate(rebuilt, actual)
                if change != "compression":
                    self.assertEqual(chosen, rebuilt)
                    with self.assertRaises(ValueError):
                        publish(chosen, actual)
                    continue
                self.assertNotEqual(chosen, actual)
                self.assertEqual(chosen.read_bytes(), actual.read_bytes())
                self.assertEqual(cli.preflight(self.p, m, files, assets, [], compiled=chosen)["archive"]["sha256"],
                                 sha(actual.read_bytes()))
                # The verified copy cannot be silently replaced between staging and publication.
                actual.write_bytes(source.read_bytes())
                with self.assertRaises(ValueError):
                    publish(chosen, actual)
                with self.assertRaisesRegex(ValueError, "不一致"):
                    cli.preflight(self.p, m, files, assets, [], compiled=chosen)

    def test_archive_layout_and_integrity(self):
        path = self.root / "ok.zip"
        write_package(path, self.m, b"MZ123", {"assets/image.png": b"image"})
        with zipfile.ZipFile(path) as z:
            data = {n: z.read(n) for n in z.namelist()}
        prefix = self.m["id"] + "/"
        dll = prefix + assembly(self.m) + ".dll"
        self.assertEqual(set(data), {dll, prefix + "plugin.json", prefix + "assets/image.png"})
        self.assertEqual(inspect_package(path)[1], b"MZ123")
        for extra in [dll, "readme.txt", "fake/a.txt", prefix + "extra.dll", prefix + "assets/IMAGE.PNG",
                      prefix + "assets/../file.ini", prefix + "assets/file.exe", prefix + "assets/.hidden.txt"]:
            with self.subTest(path=extra):
                broken = self.root / "broken.zip"
                with zipfile.ZipFile(broken, "w") as z:
                    for k, v in {**data, extra: b"MZ456"}.items():
                        z.writestr(k, v)
                with self.assertRaises(ValueError):
                    inspect_package(broken)

    def test_invalid_ref_path_cannot_fall_back_to_automatic_mode(self):
        with self.assertRaisesRegex(ValueError, "XingShu.Runtime.dll"):
            cli.references(self.p, self.root / "missing")

    def test_kit_excludes_local_material(self):
        output = self.root / "kit.zip"
        with patch("sys.stdout", new=io.StringIO()):
            cli.bundle(cli.TOOLS.parent, output)
        with zipfile.ZipFile(output) as z:
            self.assertIn("XingShu-SDK/tools/xingshu_sdk.py", z.namelist())
            self.assertIn("XingShu-SDK/docs/community-sdk.md", z.namelist())
            self.assertIn("XingShu-SDK/LICENSE", z.namelist())
            notices = "XingShu-SDK/tools/community_sdk/THIRD_PARTY_NOTICES.txt"
            python_notices = "XingShu-SDK/tools/community_sdk/PYTHON_NOTICES.txt"
            self.assertIn(notices, z.namelist())
            self.assertIn(python_notices, z.namelist())
            self.assertIn("XingShu-SDK/tools/community_sdk/REFERENCES.md", z.namelist())
            self.assertTrue(all(Path(n).suffix in ("", ".cs", ".py", ".md", ".in")
                                or n in (notices, python_notices, "XingShu-SDK/tools/community_sdk/examples/replay.json")
                                for n in z.namelist()))

    def test_examples_are_complete_and_standalone(self):
        for key in cli.TEMPLATES:
            with self.subTest(key=key), patch("sys.stdout", new=io.StringIO()):
                path = self.root / key
                cli.main(["new", str(path), "--template", key, "--id", "org.demo." + key])
                m, src, assets = inputs(path)
                self.assertEqual(len(src), 1)
                self.assertEqual(m["name"], cli.TEMPLATES[key])
                self.assertEqual(bool(assets), key == "assets")
                if key == "settings":
                    self.assertIn("CreateToggle", src[0].read_text(encoding="utf-8"))
                    self.assertIn("UnityEngine.UI", (path / "README.md").read_text(encoding="utf-8"))
        out = self.root / "kit.zip"
        with patch("sys.stdout", new=io.StringIO()):
            cli.bundle(cli.TOOLS.parent, out)
        with zipfile.ZipFile(out) as archive:
            for name in set(cli.TEMPLATES) - {"reminder"}:
                self.assertIn("XingShu-SDK/tools/community_sdk/examples/" + name + ".cs", archive.namelist())
            self.assertTrue(any(f.endswith("/PluginInstallTransaction.cs") for f in archive.namelist()))
            self.assertIn("XingShu-SDK/tools/community_sdk/release.py", archive.namelist())
            archive.extractall(self.root / "standalone")
        # Exercise only the source kit in an empty checkout. No compiler, game
        # references, inherited PYTHONPATH, network, or original repository.
        checkout = self.root / "standalone/XingShu-SDK"

        def standalone(*args):
            env = dict(os.environ, PYTHONUTF8="1", PYTHONPATH="", XINGSHU_SDK_REFS="", PATH="")
            proc = subprocess.run([sys.executable, "-B", "tools/xingshu_sdk.py", *args],
                                  cwd=checkout, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                  encoding="utf-8", timeout=15)
            self.assertEqual(proc.returncode, 0, proc.stdout)
            return proc.stdout

        self.assertIn(cli.VERSION, standalone("--version"))
        self.assertIn("assets", standalone("examples"))
        for action in ("studio", "console", "deploy", "replay", "design", "env"):
            self.assertIn(action, standalone(action, "--help"))
        self.assertEqual(json.loads(standalone("replay", "tools/community_sdk/examples/replay.json",
                                              "--json"))["eventCount"], 6)
        standalone("new", "作品 A", "--template", "assets", "--id", "org.demo.one")
        standalone("new", "作品 B", "--id", "org.demo.two")
        standalone("new", "作品 C", "--id", "org.demo.visual", "--template", "visual")
        self.assertIn("一致", standalone("design", "作品 C"))
        self.assertIn("org.demo.visual", standalone("check", "作品 C"))
        for project, pid in (("作品 A", "org.demo.one"), ("作品 B", "org.demo.two")):
            self.assertIn(pid, standalone("check", project))
            report = json.loads(standalone("preflight", project, "--json"))
            self.assertEqual(report["submission"]["targetInfo"], "xingshu/plugins/" + pid + "/")
            self.assertEqual(report["checks"]["compile"], "untested")
            self.assertEqual(report["checks"]["archive"], "untested")
            self.assertEqual(report["checks"]["inGame"], "untested")
            self.assertFalse((checkout / project / "dist").exists())

    def test_simulated_assets_use_installed_layout_and_copy(self):
        (self.p / "assets/icons").mkdir(parents=True)
        original = self.p / "assets/icons/提示.txt"
        original.write_text("作者文件", encoding="utf-8")
        m, _, assets = inputs(self.p)
        dll = self.root / (assembly(m) + ".dll")
        dll.write_bytes(b"MZprobe")
        root = cli.simulate_layout(self.root, m, dll, assets)
        installed = root / m["id"]
        self.assertEqual(json.loads((installed / "plugin.json").read_bytes())["file"], dll.name)
        copied = installed / "assets/icons/提示.txt"
        self.assertEqual(copied.read_bytes(), original.read_bytes())
        copied.write_bytes(b"edited")
        self.assertEqual(original.read_text(encoding="utf-8"), "作者文件")

    def test_simulator_runs_platforms_with_separate_working_files(self):
        plugin = self.root / (assembly(self.m) + ".dll")
        plugin.write_bytes(b"MZexample")
        seen = []

        def fake_run(work, runner, copied, pid, version, plugins, platform, timeout):
            self.assertEqual(work, self.root / platform)
            self.assertEqual(copied.parent, plugins / pid)
            self.assertEqual(copied.read_bytes(), b"MZexample")
            asset = copied.parent / "assets/example.txt"
            self.assertEqual(asset.read_bytes(), b"original")
            asset.write_bytes(b"edited")
            seen.append(platform)

        with patch.object(cli, "Compiler") as compiler, patch("sys.stdout", new=io.StringIO()):
            compiler.build.side_effect = [self.root / "Smoke.dll", plugin]
            compiler.run.side_effect = fake_run
            cli.smoke(compiler, self.root, self.m, [], host="fake", resources={"assets/example.txt": b"original"})
        self.assertEqual(seen, ["desktop", "mobile"])

    def test_portable_paths_include_ancestors(self):
        from community_sdk.project import asset
        for leaf in ("conout$.txt", "CoNiN$.json", "abc\u009f.txt"):
            with self.assertRaises(ValueError):
                asset("org.project/assets/" + leaf)
        for entries in ({"assets/title.txt": b"a", "assets/title.txt/text.txt": b"b"},
                        {"assets/Art/a.png": b"a", "assets/art/b.png": b"b"}):
            package = self.root / (str(len(list(self.root.iterdir()))) + ".zip")
            write_package(package, self.m, b"MZsdk", entries)
            with self.assertRaisesRegex(ValueError, "冲突"):
                inspect_package(package)

    def test_project_reference_selection_and_extra_modules(self):
        ref = self.p / "references"
        ref.mkdir()
        names = {"UnityEngine.ImageConversionModule.dll", "UnityEngine.JSONSerializeModule.dll",
                 "XingShu.Runtime.dll", "mscorlib.dll"}
        for name in names | {"ignored.dll"}:
            (ref / name).touch()
        with patch.dict(os.environ, XINGSHU_SDK_REFS=""):
            self.assertEqual({p.name for p in cli.references(self.p, None)}, names)
            with self.assertRaises(ValueError):
                cli.references(self.p, self.root / "wrong")
            with patch.object(cli, "doctor") as doctor:
                cli.main(["doctor", str(self.p)])
                doctor.assert_called_once_with(self.p.absolute(), None, False, None)
                doctor.reset_mock()
                cli.main(["doctor", str(self.p), "--game", str(self.root)])
                doctor.assert_called_once_with(self.p.absolute(), None, False, self.root)

    def test_sdk_search_skips_runtime_only_and_preview(self):
        empty, full = self.root / "runtime", self.root / "sdk"
        name = "dotnet.exe" if os.name == "nt" else "dotnet"
        for directory in (empty, full):
            directory.mkdir()
            (directory / name).touch()
        for leaf in ("sdk/8.0.450/Roslyn/bincore/csc.dll",
                     "sdk/9.0.100/Roslyn/bincore/csc.dll",
                     "packs/Microsoft.NETCore.App.Ref/9.0.1-preview/ref/net9.0/System.Runtime.dll",
                     "packs/Microsoft.NETCore.App.Ref/8.0.9/ref/net8.0/partial",
                     "packs/Microsoft.NETCore.App.Ref/8.0.2/ref/net8.0/System.Runtime.dll"):
            path = full / leaf
            path.parent.mkdir(parents=True)
            path.touch()
        output = f"9.0.200-preview [{full / 'sdk'}]\n9.0.100 [{full / 'sdk'}]\n8.0.450 [{full / 'sdk'}]\n"
        with patch.object(os, "get_exec_path", return_value=[str(empty), str(full)]), \
                patch.object(subprocess, "check_output", side_effect=["", output]):
            selected, version, path = cli.select_sdk()
            self.assertEqual(selected, str(full / name))
            self.assertEqual(version, (8, 0, 450))
            self.assertEqual(path, full / "sdk/8.0.450")
            with patch.object(cli, "select_sdk", return_value=(selected, version, path)):
                self.assertEqual(cli.Compiler().ref.parent.parent.name, "8.0.2")
        with patch.object(os, "get_exec_path", return_value=[str(empty)]), \
                patch.dict(os.environ, DOTNET_ROOT=str(full)), \
                patch.object(subprocess, "check_output", side_effect=["", output]):
            self.assertEqual(cli.select_sdk()[0], str(full / name))

    def test_preflight_has_no_machine_paths_or_private_metadata(self):
        m = dict(self.m, id="com.example.hello", description="private notes", name="A" * 81)
        self.config.write_text(json.dumps(m))
        with patch("sys.stdout", new=io.StringIO()) as log, patch.dict(os.environ, XINGSHU_SDK_REFS=""), \
                patch.object(cli, "Compiler") as compiler:
            with self.assertRaises(SystemExit) as result:
                cli.main(["preflight", str(self.p), "--strict", "--json"])
            self.assertEqual(result.exception.code, 2)
            compiler.assert_not_called()
            self.assertNotIn(str(self.root), log.getvalue())
            self.assertNotIn("private notes", log.getvalue())
            report = json.loads(log.getvalue())
            self.assertEqual(report["checks"]["compile"], "untested")
            self.assertIn("source=sdk", report["submission"]["creator"])
            self.assertTrue(any("示例 ID" in issue for issue in report["warnings"]))
            self.assertTrue(any("80" in issue for issue in report["warnings"]))

    def test_preflight_compares_packages_and_rejects_stale_resources(self):
        old = self.root / "old.zip"
        write_package(old, dict(self.m, version="0.9.9"), b"MZold", {"assets/old.txt": b"1", "assets/same.txt": b"1"})
        folder = self.p / "assets"
        folder.mkdir()
        (folder / "new.txt").write_bytes(b"2")
        (folder / "same.txt").write_bytes(b"2")
        m, files, assets = inputs(self.p)
        package = cli.release_path(self.p, m)
        package.parent.mkdir()
        write_package(package, m, b"MZnew", assets)
        report = cli.preflight(self.p, m, files, assets, [], old)
        self.assertEqual(report["changes"]["added"], ["assets/new.txt"])
        self.assertEqual(report["changes"]["removed"], ["assets/old.txt"])
        self.assertEqual(report["changes"]["modified"], ["assets/same.txt"])
        self.assertEqual(report["checks"]["archive"], "pass")
        with self.assertRaisesRegex(ValueError, "资源已过期"):
            cli.preflight(self.p, m, files, {}, [])
        with self.assertRaisesRegex(ValueError, "不一致"):
            cli.preflight(self.p, m, files, assets, [], compiled=old)

    def test_dev_can_restore_without_replacing_release_or_running_code(self):
        release = cli.release_path(self.p, self.m)
        release.parent.mkdir()
        release.write_bytes(b"untouched")
        a, b = self.root / "a.zip", self.root / "b.zip"
        write_package(a, self.m, b"MZone", {})
        write_package(b, self.m, b"MZtwo", {"assets/old.txt": b"abc"})
        with patch("sys.stdout", new=io.StringIO()), patch.object(cli, "Compiler") as compiler:
            one = cli.dev_snapshot(self.p, self.m, a)
            two = cli.dev_snapshot(self.p, self.m, b)
            self.assertNotEqual(one, two)
            self.assertEqual(cli.dev_snapshot(self.p, self.m), one)
            (two / self.m["id"] / "assets/old.txt").write_bytes(b"edited")
            with self.assertRaisesRegex(ValueError, "本地改动"):
                cli.main(["dev", str(self.p), "--restore"])
            self.assertEqual(release.read_bytes(), b"untouched")
            compiler.assert_not_called()

    def test_snapshot_rejects_extras_and_invalid_pointer_without_deleting_work(self):
        package = self.root / "preview.zip"
        write_package(package, self.m, b"MZtest", {})
        with patch("sys.stdout", new=io.StringIO()):
            preview = cli.dev_snapshot(self.p, self.m, package)
            extra = preview / "local"
            extra.mkdir()
            (extra / "notes.txt").write_bytes(b"notes")
            state = self.p / "dist/dev/active.json"
            original = state.read_bytes()
            with self.assertRaisesRegex(ValueError, "本地改动"):
                cli.dev_snapshot(self.p, self.m, package)
            self.assertEqual(original, state.read_bytes())
            state.write_text(json.dumps({"id": self.m["id"], "current": "../invalid"}))
            with self.assertRaisesRegex(ValueError, "记录损坏"):
                cli.dev_snapshot(self.p, self.m, package)
            self.assertEqual((extra / "notes.txt").read_bytes(), b"notes")

    def test_json_failure_hides_private_paths(self):
        refs = self.root / "private-author"
        proc = subprocess.run([sys.executable, "-B", cli.__file__, "preflight", self.p,
                               "--refs", refs, "--json"], env=dict(os.environ, PYTHONUTF8="1"),
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, encoding="utf-8", timeout=15)
        self.assertEqual(proc.returncode, 1)
        self.assertNotIn("private-author", proc.stdout)
        self.assertNotIn(str(self.root), proc.stdout)
        failure = json.loads(proc.stdout)
        self.assertEqual(failure["status"], "failed")
        self.assertEqual(failure["error"], "missing_references")
        self.assertIn("XingShu.Runtime.dll", failure["hint"])

    @unittest.skipUnless(os.environ.get("XINGSHU_TEST_SDK") == "1", "set XINGSHU_TEST_SDK=1 for Roslyn integration")
    def test_compiler_and_actual_installer(self):
        def run(*args, expected=0):
            env = dict(os.environ, PYTHONUTF8="1")
            env.pop("XINGSHU_SDK_REFS", None)
            proc = subprocess.run([sys.executable, "-B", cli.__file__, *args], env=env, timeout=160,
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, encoding="utf-8", errors="replace")
            self.assertEqual(proc.returncode, expected, proc.stdout)
            return proc.stdout
        (self.p / "assets").mkdir()
        (self.p / "assets/中文.txt").write_text("示例", encoding="utf8")
        self.assertIn("dotnet", json.loads(run("doctor", self.p, "--json")))
        for key in ("events", "assets", "migration", "legacy", "settings", "visual"):
            project = self.root / ("模板 " + key)
            run("new", project, "--id", "org.examples." + key, "--template", key)
            result = run("test", project)
            self.assertIn("PASS org.examples.", result)
            if key == "events":
                self.assertEqual(result.count("回合 1"), 4)
                self.assertEqual(result.count("回合 2"), 4)
            elif key == "assets":
                self.assertIn("欢迎使用自定义提示", result)
                resource = project / "assets/提示.txt"
                resource.rename(resource.with_suffix(".md"))
                run("test", project, expected=1)
                resource.with_suffix(".md").rename(resource)
            elif key == "migration":
                self.assertEqual(result.count("点击次数 2"), 2)
            elif key == "settings":
                if cli.framework_library():
                    self.assertIn("UI 引用", run("check", project, "--compile", expected=1))
                refs = os.environ.get("XINGSHU_SDK_REFS")
                if refs and (Path(refs) / "UnityEngine.UI.dll").is_file():
                    run("check", project, "--compile", "--refs", refs)
            if key != "settings" and cli.framework_library():
                run("check", project, "--compile")
                self.assertFalse((project / "dist").exists())
            if key == "visual":
                from community_sdk import visual_project
                visual_project.load(project).save(visual_project.starter(settings=True, badge=True))
                self.assertIn("PASS org.examples.visual", run("test", project))
                refs = os.environ.get("XINGSHU_SDK_REFS")
                if refs and (Path(refs) / "UnityEngine.UI.dll").is_file():
                    run("check", project, "--compile", "--refs", refs)
        trial = self.root / "第一次 使用"
        self.assertIn("PASS com.example.hello", run("demo", trial))
        sample = cli.SDK / "examples/replay.json"
        fixture = self.root / "事件验证"
        run("new", fixture, "--template", "events", "--id", "org.demo.events")
        trace = run("replay", sample, "--from-round", "2", "--run", fixture,
                    "--events", "--expect-log", "回合 2", "--platform", "both")
        self.assertEqual(trace.count("PASS org.demo.events"), 2)
        self.assertEqual(trace.count("已匹配预期插件日志"), 2)
        self.assertNotIn("[info] 回合 1", trace)
        self.assertEqual(trace.count("· SkillUsed ·"), 2)
        run("replay", sample, "--run", fixture, "--expect-log", "回合 12", expected=1)
        source = fixture / "Plugin.cs"
        original = source.read_text(encoding="utf-8")
        source.write_text(original.replace("context.Events.RoundStarted += OnRound;", ""), encoding="utf-8")
        self.assertIn("未验证插件是否响应", run("replay", sample, "--run", fixture))
        trace = run("replay", sample, "--run", fixture, "--expect-log", "回合 2", expected=1)
        self.assertIn("未收到预期插件日志", trace)
        source.write_text(original.replace('context.LogInfo("回合 " + round);', 'context.LogError("primary");')
                          .replace("context = null;", 'throw new System.Exception("secondary");'), encoding="utf-8")
        trace = run("replay", sample, "--run", fixture, "--platform", "both", expected=1)
        for detail in ("步骤 #0", "secondary", "[desktop] 失败", "[mobile] 失败"):
            self.assertIn(detail, trace)
        source.write_text(original.replace(
            "context = value;", 'context = value; context.LogError("初始化失败");'), encoding="utf-8")
        trace = run("replay", sample, "--run", fixture, "--events", expected=1)
        self.assertIn("插件初始化时报告错误，未开始回放", trace)
        self.assertNotIn("步骤 #", trace)
        self.assertTrue((trial / "XingShu.Plugin.csproj").is_file())
        self.assertFalse((trial / "dist/com.example.hello-1.0.0.zip").exists())
        if cli.framework_library():
            self.assertTrue((trial / "dist/demo/com.example.hello-1.0.0.zip").is_file())
        run("check", self.p)
        run("ide", self.p)
        self.assertTrue((self.p / "XingShu.Plugin.csproj").is_file())
        log = run("test", self.p)
        self.assertEqual(log.count("(True → False)"), 2)
        self.assertEqual(log.count("(False → True)"), 2)
        self.assertEqual(log.count("[RoomWait] 横幅 org.party.example.reminder · 出发前记得确认地图"), 4)
        self.assertNotIn("[HeroSelect] 横幅", log)
        refs = os.environ.get("XINGSHU_SDK_REFS")
        if cli.framework_library() or refs:
            if cli.framework_library():
                run("pack", self.p)
            if refs:
                # The sample should produce precisely the same ZIP in both modes.
                run("pack", self.p, "--refs", refs)
            archive, = (self.p / "dist").glob("*.zip")
            self.assertIn("临时试装通过", run("check", archive))
            args = ["--refs", refs] if refs else []
            report = json.loads(run("preflight", self.p, "--compile", "--json", *args))
            self.assertEqual(report["checks"]["trialInstall"], "pass")
            # A different DEFLATE implementation can encode an otherwise identical release.
            previous_bytes = archive.read_bytes()
            with zipfile.ZipFile(archive) as src:
                contents = [(i, src.read(i)) for i in src.infolist()]
            with zipfile.ZipFile(archive, "w") as target:
                for entry, data in contents:
                    target.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=0)
            original = archive.read_bytes()
            checked = json.loads(run("preflight", self.p, "--compile", "--json", *args))
            self.assertEqual(checked["checks"]["trialInstall"], "pass")
            self.assertEqual(checked["archive"]["sha256"], sha(original))
            self.assertEqual(checked["archive"]["rebuiltSha256"], report["archive"]["sha256"])
            self.assertIn("保留原发行包", run("pack", self.p, *args))
            self.assertEqual(archive.read_bytes(), original)
            archive.write_bytes(previous_bytes)
            run("dev", self.p, *args)
            self.assertTrue((self.p / "dist/dev/active.json").is_file())
            if refs:
                damaged = self.root / "badrefs"
                diagnostic = json.loads(run("doctor", self.p, "--json", "--refs", refs))
                if {"System.Core.dll", "System.dll"} <= set(diagnostic["references"]):
                    self.assertEqual(diagnostic["moduleCompile"], "pass")
                if "UnityEngine.UI.dll" in diagnostic["references"]:
                    self.assertEqual(diagnostic["uiCompile"], "pass")
                for module, call in (("UnityEngine.ImageConversionModule", "UnityEngine.ImageConversion.LoadImage(null, new byte[0]);"),
                                     ("UnityEngine.JSONSerializeModule", "UnityEngine.JsonUtility.ToJson(new object());")):
                    if (Path(refs) / (module + ".dll")).is_file():
                        example = self.root / module
                        run("new", example, "--id", "org.demo.module")
                        code = example / "Plugin.cs"
                        code.write_text(code.read_text(encoding="utf-8").replace("this.context = context;", call), encoding="utf-8")
                        run("check", example, "--compile", "--refs", refs)
                damaged.mkdir()
                (damaged / "XingShu.Runtime.dll").write_bytes((Path(refs) / "XingShu.Runtime.dll").read_bytes())
                (damaged / "mscorlib.dll").write_bytes(b"broken")
                run("doctor", self.p, "--refs", damaged, expected=1)
            with zipfile.ZipFile(archive) as z:
                self.assertEqual(len(z.namelist()), 3)
                self.assertFalse(any("XingShu.Runtime" in n for n in z.namelist()))
            fake = self.root / "fake.zip"
            write_package(fake, self.m, b"MZ123", {})
            run("check", fake, expected=1)
        src = self.p / "Plugin.cs"
        original = src.read_text(encoding="utf-8")
        counting = original.replace("this.context = context;", """this.context = context;
        int n = context.Config.GetInt("count", 0) + 1;
        context.Config.SetInt("count", n);
        context.Config.Save();
        context.LogInfo("activation-" + n);""")
        src.write_text(counting, encoding="utf-8")
        self.assertEqual(run("test", self.p).count("activation-2"), 2)
        src.write_text(counting.replace("context.Config.Save();", ""), encoding="utf-8")
        self.assertEqual(run("test", self.p).count("activation-1"), 4)
        if cli.framework_library():
            src.write_text(original.replace("this.context = context;",
                           "this.context = context; context.LogInfo(System.DateOnly.MinValue.ToString());"), encoding="utf-8")
            run("test", self.p)
            run("check", self.p, "--compile", expected=1)
        src.write_text(original.replace("public sealed class", "public class") +
                       "\npublic class Extra : Plugin {}\n", encoding="utf-8")
        run("test", self.p, expected=1)
        if cli.framework_library():
            run("pack", self.p, expected=1)
        src.write_text(original.replace("public sealed class", "public class") +
                       "\npublic abstract class Parent<T> : Plugin {}\npublic sealed class Other : Parent<int> {}\n",
                       encoding="utf-8")
        run("test", self.p, expected=1)
        if cli.framework_library() or refs:
            self.assertIn("PluginBase", run("check", self.p, "--compile", *args, expected=1))
        src.write_text(original.replace("this.context = context;", 'throw new System.Exception("fixture");'),
                       encoding="utf-8")
        self.assertIn("fixture", run("test", self.p, expected=1))


if __name__ == "__main__":
    unittest.main()
