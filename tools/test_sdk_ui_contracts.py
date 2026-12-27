"""Settings API coverage. Use only synthetic in-memory inputs and a recording compiler."""
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import xingshu_sdk as cli
from community_sdk import environment, game_references, ui_contracts as ui, visual_project, workspace
from community_sdk.project import sha


class SettingsContracts(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.project = self.root / "设置 示例"
        self.inputs = {name: name.encode() for name in game_references._NEEDED}
        self.selection = game_references.Selection("本机游戏 · 示例", images=self.inputs)
        self.compiler = Mock(quiet=True)
        self.compiler.build.side_effect = lambda folder, name, *a, **k: folder / (name + ".dll")
        for guard in (patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1"),
                      patch.object(ui, "_BASE", {k: sha(self.inputs[k]) for k in ui._BASE}),
                      patch.object(environment, "_profile_file", return_value=self.root / "prefs/sdk/config.json"),
                      patch.object(environment, "_sdk_dirs", return_value=[]),
                      patch.object(environment, "editors", return_value={}),
                      patch("subprocess.Popen", side_effect=AssertionError("unexpected process")),
                      patch("urllib.request.urlopen", side_effect=AssertionError("unexpected download")),
                      patch("sys.stdout", new=io.StringIO())):
            guard.start()
            self.addCleanup(guard.stop)

    def test_require_matched_framework_and_core_no_partial_or_manual_mix(self):
        self.assertTrue(ui.available(self.selection))
        self.assertFalse(ui.available(game_references.Selection(manual=(Path("mscorlib.dll"),))))
        for name in game_references._NEEDED:
            partial = self.inputs.copy()
            del partial[name]
            self.assertFalse(ui.available(game_references.Selection(images=partial)))
        for key in ui._BASE:
            changed = dict(self.inputs, **{key: b"another release"})
            self.assertFalse(ui.available(game_references.Selection(images=changed)))
        for module in ui.MODULES:
            partial = {**self.inputs, module + ".dll": b"real"}
            self.assertFalse(ui.available(game_references.Selection(images=partial)))
        with patch.object(ui, "DIRECTORY", self.root):
            self.assertFalse(ui.available(self.selection))

    def test_environment_separates_game_dll_inventory_from_compiler_declarations(self):
        cli.new_project(self.project, "org.example.settings", show_commands=False, template="settings")
        report, _ = environment._diagnose(self.project, local=self.selection)
        self.assertEqual(len(report["missingUi"]), 3)
        self.assertEqual(report["sdkUiContracts"], list(ui.MODULES))
        self.assertTrue(report["uiRequired"])
        self.assertEqual(report["compile"], "untested")
        self.assertTrue(any(status == "随包提供" for _, status, _ in environment._rows(report)))
        cli.require_ui_references(self.project, self.selection)
        self.inputs["mscorlib.dll"] = b"changed"
        with self.assertRaises(cli.SdkProblem):
            cli.require_ui_references(self.project, self.selection)

    def test_basic_plugin_needs_no_contracts_but_an_extension_can_use_the_page_api(self):
        cli.new_project(self.project, "org.example.simple", show_commands=False)
        paths = [self.project / "Plugin.cs"]
        self.assertFalse(cli.require_ui_references(self.project, self.selection, paths))
        paths.append(self.project / "Page.cs")
        paths[-1].write_text("using UnityEngine.UI;", encoding="utf-8")
        self.assertTrue(cli.require_ui_references(self.project, self.selection, paths))

    def test_validate_first_and_use_refonly_for_each_module_in_dependency_order(self):
        refs = cli.checked_references(self.compiler, self.root, "Inspect", self.selection, with_ui=True)
        self.assertEqual([p.stem for p in refs[-3:]], list(ui.MODULES))
        self.assertEqual([c.args[2] for c in self.compiler.run.call_args_list], ["refs", "ui", "ui-contracts"])
        self.assertEqual([c[0] for c in self.compiler.method_calls],
                         ["run", "run", "build", "build", "build", "run"])
        for i, call in enumerate(self.compiler.build.call_args_list):
            self.assertTrue(call.kwargs["ref_only"])
            self.assertTrue(call.args[0].is_relative_to(self.root))
            self.assertEqual(call.args[1], ui.MODULES[i])
            self.assertEqual(call.args[2], [ui.DIRECTORY / (ui.MODULES[i]+".cs")])
            self.assertEqual([p.name for p in call.kwargs["references"]],
                             [*ui._BASE, *[m+".dll" for m in ui.MODULES[:i]]])
        self.assertEqual(len(self.selection.images), 4)

    def test_mismatch_and_full_sets_never_generate_replacements(self):
        self.compiler.run.side_effect = [None, ValueError("identity mismatch")]
        with self.assertRaisesRegex(ValueError, "identity mismatch"):
            cli.checked_references(self.compiler, self.root, "Inspect", self.selection, with_ui=True)
        self.compiler.build.assert_not_called()
        self.compiler.run.side_effect = None
        self.inputs.update({name+".dll": b"client" for name in ui.MODULES})
        refs = cli.checked_references(self.compiler, self.root, "Inspect", self.selection, with_ui=True)
        self.assertEqual(len(refs), len(self.inputs))
        self.compiler.build.assert_not_called()

    def test_ide_cache_gets_complete_set_only_and_never_touches_project(self):
        checked = self.selection.materialize(self.root)
        for module in ui.MODULES:
            path = self.root / (module + ".dll")
            path.write_bytes(b"fixture")
            checked.append(path)
        with self.assertRaises(ValueError):
            ui.editor_references(self.selection, checked[:-1])
        files = ui.editor_references(self.selection, checked)
        self.assertEqual(len(files), 7)
        self.assertTrue(all(path.is_relative_to(self.root / "prefs") for path in files))
        self.assertFalse(self.project.exists())
        self.assertEqual(len(self.selection.images), 4)

    def test_distribution_contains_only_sources_and_covers_generated_calls(self):
        names = workspace.kit_files()
        self.assertFalse(any(f.lower().endswith(".dll") for f in names))
        sources = []
        for module in ui.MODULES:
            filename = "tools/community_sdk/contracts/" + module + ".cs"
            self.assertIn(filename, names)
            sources.append((cli.TOOLS.parent / filename).read_text(encoding="utf-8"))
        self.assertIn('AssemblyVersion("1.0.0.0")', sources[-1])
        generated = visual_project.source(visual_project.starter(settings=True)).decode()
        generated += (cli.SDK / "examples/settings.cs").read_text(encoding="utf-8")
        for member in ("MiddleLeft", "Bold", "Wrap", "willRenderCanvases", "rectTransform",
                       "SetIsOnWithoutNotify", "SetValueWithoutNotify", "wholeNumbers",
                       "resizeTextForBestFit", "resizeTextMinSize", "resizeTextMaxSize",
                       "fontSize", "horizontalOverflow", "supportRichText"):
            self.assertIn(member, generated)
            self.assertIn(member, "\n".join(sources))


if __name__ == "__main__":
    unittest.main()
