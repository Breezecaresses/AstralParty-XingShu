"""Handwritten Unity plugin references. Fixtures only, no compiler, network or game."""
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import xingshu_sdk as cli
from community_sdk import environment, game_references as gr, game_art, studio, ui_contracts as ui, workspace
from community_sdk.project import sha
from test_sdk_game_references import asset, header


class PlayerModules(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.data = self.root / "Game_Data"
        self.data.mkdir()
        self.images = {key: header() for key in gr._NEEDED}
        self.selected = gr.Selection("本机游戏 · 示例", images=self.images)
        self.src = self.root / "Plugin.cs"
        self.compiler = Mock(quiet=True)
        self.compiler.build.side_effect = lambda folder, name, *a, **k: folder / (name + ".dll")
        for guard in (patch("subprocess.Popen", side_effect=AssertionError("unexpected process")),
                      patch("urllib.request.urlopen", side_effect=AssertionError("unexpected network")),
                      patch.object(ui, "_BASE", {k: sha(header()) for k in ui._BASE}),
                      patch.object(ui, "_GAME", sha(header())),
                      patch.object(environment, "_profile_file", return_value=self.root / "home/sdk/prefs.json"),
                      patch("sys.stdout", new=io.StringIO())):
            guard.start()
            self.addCleanup(guard.stop)

    def test_expanded_list_keeps_order_and_excludes_untrusted_assemblies(self):
        more = ("UnityEngine.Physics2DModule.dll", "UnityEngine.UnityWebRequestTextureModule.dll",
                "UnityEngine.SharedInternalsModule.dll", "Unity.ResourceManager.dll", "spine-unity.dll")
        selected = gr._select("本机", ((n, header()) for n in
                              (*more, "UnityEditor.dll", "UnityEngine.FakeModule.dll", *reversed(gr._NEEDED))))
        self.assertEqual(len(gr._ALLOWED), len(set(gr._ALLOWED)))
        self.assertEqual(set(selected.names), {*more, *gr._NEEDED})
        self.assertEqual(selected.names[:2], ["mscorlib.dll", "XingShu.Runtime.dll"])
        self.assertTrue(all(path.parent.parent == self.root for path in selected.materialize(self.root)))

    def test_split_bundles_only_accept_the_addressed_files_once(self):
        cat = Mock()
        x, y = "UnityEngine.AudioModule.dll", "UnityEngine.Physics2DModule.dll"
        cat.keys = {x: (0,), y: (1,), "UnityEngine.UI.dll": (2, 3)}
        cat.bundles.return_value = ["modules"]
        with patch.object(game_art, "_bundled", side_effect=[
                [asset(n) for n in gr._NEEDED], [asset(n) for n in (x, y, "UnityEngine.UI.dll")]
        ]) as reader:
            files = dict(gr._catalog_files(cat, "core"))
        self.assertEqual(reader.call_count, 2)
        self.assertEqual(set(files), {*gr._NEEDED, x, y})
        cat.bundles.return_value = ["modules", "stale"]
        with patch.object(game_art, "_bundled", return_value=[asset(n) for n in gr._NEEDED]) as reader:
            self.assertEqual(dict(gr._catalog_files(cat, "core")), self.images)
            reader.assert_called_once()

    def test_companion_must_be_self_contained_and_same_build(self):
        root = self.root / "xingshu/references"
        root.mkdir(parents=True)
        more = "UnityEngine.AudioModule.dll"
        manifest = self.data / "ScriptingAssemblies.json"
        manifest.write_text(json.dumps({"names": [more]}), encoding="utf-8")
        for name in (*self.images, more, "UnityEngine.PhysicsModule.dll"):
            (root / name).write_bytes(header())
        selected = gr._companion(self.data, self.selected)
        self.assertEqual(set(selected.names), {*self.images, more})
        self.assertIn("配套", selected.source)
        self.assertNotIn(more, self.images)
        manifest.write_text(json.dumps({"names": [more, "UnityEngine.UI.dll"]}), encoding="utf-8")
        (root / "UnityEngine.UI.dll").write_bytes(header())
        self.assertIs(gr._companion(self.data, self.selected), self.selected)
        manifest.write_text(json.dumps({"names": [more]}), encoding="utf-8")
        for key in self.images:
            path = root / key
            path.write_bytes(header() + b"mismatch")
            self.assertIs(gr._companion(self.data, self.selected), self.selected)
            path.unlink()
            self.assertIs(gr._companion(self.data, self.selected), self.selected)
            path.write_bytes(header())
        manifest.write_text("invalid", encoding="utf-8")
        self.assertIs(gr._companion(self.data, self.selected), self.selected)

    def test_detect_handwritten_calls_and_keep_genuine_modules_first(self):
        for marker, module in (("UnityEngine.Input.GetKeyDown", "InputLegacy"),
                               ("TouchPhase.Moved", "InputLegacy"), ("img.LoadImage(data)", "ImageConversion"),
                               ("tex.EncodeToPNG()", "ImageConversion"), ("Animator.StringToHash", "Animation"),
                               ("GUI.Label", "IMGUI"), ("UnityWebRequest.Get", "UnityWebRequest")):
            self.src.write_text(marker, encoding="utf-8")
            name = "UnityEngine." + module + "Module"
            self.assertEqual(ui.extensions(self.selected, [self.src]), (name,))
            self.images[name + ".dll"] = header()
            self.assertEqual(ui.extensions(self.selected, [self.src]), ())
            del self.images[name + ".dll"]
        self.src.write_text("MyInput; InputEvents; class MyGUI {}", encoding="utf-8")
        self.assertEqual(ui.extensions(self.selected, [self.src]), ())
        self.assertEqual(len(ui.extensions(self.selected)), len(ui._HANDWRITTEN) - 1)
        self.images[gr._ADDRESS] = b"unrecognized"
        self.assertEqual(ui.extensions(self.selected), ())
        self.assertFalse(ui.extensions(gr.Selection(manual=(self.src,))))

    def test_compile_only_subset_and_ide_use_the_same_checked_identities(self):
        self.src.write_text("Input.mousePosition; texture.EncodeToPNG();", encoding="utf-8")
        subset = ui.extensions(self.selected, [self.src])
        refs = cli.checked_references(self.compiler, self.root, "Inspect", self.selected, extensions=subset)
        self.assertEqual([p.stem for p in refs[len(self.images):]], list(subset))
        self.assertEqual(self.compiler.run.call_args_list[1].args[5:], subset)
        self.assertTrue(all(call.kwargs["ref_only"] for call in self.compiler.build.call_args_list))
        with self.assertRaises(ValueError):
            cli.checked_references(self.compiler, self.root, "Inspect", self.selected, extensions=("../Test",))
        all_modules = ui.extensions(self.selected)
        checked = cli.checked_references(self.compiler, self.root, "Inspect", self.selected,
                                         with_ui=True, extensions=all_modules)
        for path in checked[len(self.images):]:
            path.write_bytes(b"fixture")
        ide = ui.editor_references(self.selected, checked)
        self.assertEqual({p.name for p in ide}, set(self.images) | {m + ".dll" for m in (*ui.MODULES, *all_modules)})
        self.assertTrue(all(p.is_relative_to(self.root / "home") for p in ide))
        self.assertFalse((self.root / "references").exists())
        self.assertEqual(len(self.images), 4)

    def test_namespace_alias_and_unavailable_api_do_not_generate_a_package(self):
        self.src.write_text("using U = UnityEngine  .  UI; using Net = UnityEngine.Networking;", encoding="utf-8")
        self.assertTrue(cli.require_ui_references(self.root, self.selected, [self.src]))
        self.assertEqual(ui.extensions(self.selected, [self.src]), ("UnityEngine.UnityWebRequestModule",))
        self.src.write_text("using UnityEngine; class P { Cloth cloth; }", encoding="utf-8")
        self.compiler.build.side_effect = cli.SdkProblem("compile", "fail", "CS0246 Cloth")
        with patch.object(cli, "write_package", side_effect=AssertionError("unexpected package")), \
                self.assertRaisesRegex(cli.SdkProblem, "CS0246 Cloth") as error:
            cli.build_zip(self.compiler, self.root, self.root, {"id": "org.example.unit", "version": "1.0.0"},
                          [self.src], {}, None, selected=self.selected)
        self.assertEqual(error.exception.code, "unity_api")
        self.assertIn("同版引用", error.exception.hint)
        self.assertFalse((self.root / "plugin.zip").exists())

    def test_doctor_checks_handwritten_calls_without_running_probes(self):
        self.compiler.sdk = self.root / "10.0.405"
        builds = []
        def check(folder, name, files, **kwargs):
            if name == "Modules":
                builds.append(files[0].read_text(encoding="utf-8"))
            return folder / (name + ".dll")
        self.compiler.build.side_effect = check
        self.images["System.dll"] = header()
        with patch.object(cli, "Compiler", return_value=self.compiler), patch.object(
                cli, "reference_set", return_value=self.selected), patch("sys.stdout", new=io.StringIO()) as out:
            cli.doctor(self.root, None, True)
            result = json.loads(out.getvalue())
        self.assertEqual(len(result["sdkUnityContracts"]), len(ui._HANDWRITTEN) - 1)
        self.assertEqual(len(builds), 1)
        for marker in ("onClick", "LoadImage", "GetMouseButtonDown", "StringToHash", "GUI.Label", "UnityWebRequest.Get",
                       "Physics.Raycast", "GetTexture", "PlayableDirector", "VideoPlayer", "ParticleSystem", "ScreenCapture",
                       "GlyphMetrics", "AudioClip", "AndroidJavaObject"):
            self.assertIn(marker, builds[0])
        self.assertTrue(all(c.args[2] in ("refs", "ui", "ui-contracts") for c in self.compiler.run.call_args_list))

    def test_kit_has_only_declared_sources(self):
        files = workspace.kit_files()
        for module in (*ui.MODULES, *ui.extensions(self.selected)):
            self.assertIn("tools/community_sdk/contracts/" + module + ".cs", files)
        self.assertFalse(any(f.lower().endswith((".dll", ".exe")) for f in files))

    def test_release_tab_respects_selected_installation_without_deploy_or_run(self):
        project = self.root / "示例 & 扩展"
        project.mkdir()
        (project / "plugin.json").touch()
        game = self.root / "游戏 % 目录"
        for action, command in (("doctor", "doctor"), ("ide", "ide"), ("verify", "check"), ("pack", "pack")):
            argv = studio.command("sdk.py", action, project=str(project), game=str(game))
            expected = [command, str(project)] + (["--compile"] if action == "verify" else [])
            self.assertEqual(argv[4:], [*expected, "--game", str(game)])
            self.assertEqual(studio.command("sdk.py", action, project=str(project))[4:], expected)
        self.assertFalse((project / "dist").exists())

    def test_release_tab_actions_dispatch_only_on_click(self):
        try:
            import tkinter as tk
            from tkinter import ttk
        except ImportError:
            self.skipTest("Desktop session unavailable")
        try:
            root = tk.Tk()
        except tk.TclError:
            self.skipTest("Desktop session unavailable")
        import time
        from test_sdk_visual_editor import walk
        root.withdraw()
        root.overrideredirect(True)
        root.attributes("-alpha", 0.0)
        (self.root / "plugin.json").touch()
        def exercise():
            root.deiconify()
            root.update()
            tabs = next(w for w in walk(root) if isinstance(w, ttk.Notebook))
            tabs.select(next(i for i in tabs.tabs() if tabs.tab(i, "text") == "发行打包"))
            root.update()
            buttons = {b.cget("text"): b for b in walk(root) if isinstance(b, ttk.Button)}
            run.assert_not_called()
            for label, action in (("验证引用", "doctor"), ("生成编辑器工程", "ide"),
                                  ("验证发行编译", "check"), ("生成发行 ZIP", "pack")):
                btn = buttons[label]
                self.assertTrue(btn.winfo_ismapped())
                btn.invoke()
                until = time.monotonic() + 5
                while btn.instate(["disabled"]) and time.monotonic() < until:
                    root.update()
                    time.sleep(.01)
                self.assertFalse(btn.instate(["disabled"]))
                self.assertEqual(run.call_args.args[0][4], action)
            self.assertEqual(run.call_count, 4)
        try:
            with patch("tkinter.Tk", return_value=root), patch.object(root, "mainloop", side_effect=exercise), \
                    patch.object(studio, "run_command", return_value=(0, "fixture")) as run:
                studio.open_studio("sdk.py", self.root, "", None)
        finally:
            for token in root.tk.call("after", "info"):
                root.after_cancel(token)
            root.destroy()
        self.assertFalse((self.root / "dist").exists())


if __name__ == "__main__":
    unittest.main()
