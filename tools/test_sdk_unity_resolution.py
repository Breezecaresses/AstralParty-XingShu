"""Synthetic Roslyn results only. Never invoke a compiler or write a package here."""
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import xingshu_sdk as cli
from community_sdk import game_references as gr, ui_contracts as ui, unity_resolution as resolve
from community_sdk.project import sha
from test_sdk_game_references import header


def diagnostic(code, message, level="error"):
    return {"ruleId": code, "level": level, "message": {"text": message}}


def sarif(path, *errors):
    path.write_text(json.dumps({"version": "2.1.0", "runs": [{"results": errors}]}), encoding="utf-8")


class DemandTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.log = self.root / "result.sarif"
        self.src = self.root / "Plugin.cs"
        self.src.write_text("// Input GUI Physics UnityEngine.UI\nclass Plugin { }", encoding="utf-8")
        self.images = {key: header() for key in (*gr._NEEDED, *ui._PHYSICS_SOURCES)}
        self.selected = gr.Selection("自动样例", images=self.images)
        self.refs = self.selected.materialize(self.root)
        self.used = []
        self.compiler = Mock(quiet=True)
        for guard in (patch("subprocess.Popen", side_effect=AssertionError("unexpected process")),
                      patch("urllib.request.urlopen", side_effect=AssertionError("unexpected download")),
                      patch.object(ui, "_BASE", {k: sha(header()) for k in ui._BASE}),
                      patch.object(ui, "_GAME", sha(header())),
                      patch.object(ui, "_PHYSICS_SOURCES", {k: sha(header()) for k in ui._PHYSICS_SOURCES}),
                      patch("sys.stdout", new=io.StringIO())):
            guard.start()
            self.addCleanup(guard.stop)
        self.remaining = resolve.candidates(self.selected)

    def choose(self, *rows):
        sarif(self.log, *rows)
        return resolve.next_modules(self.log, self.remaining)

    def simulate(self, attempts, *, refs=None):
        def fake(folder, name, files, **options):
            if options.get("ref_only"):
                return folder / (name + ".dll")
            errors = attempts.pop(0)
            if errors:
                if options.get("report"):
                    sarif(options["report"], *errors)
                raise cli.SdkProblem("compile", "fail", "Plugin.cs(9,7): " + errors[-1]["ruleId"])
            return folder / "test-result"
        self.compiler.build.side_effect = fake
        return cli.compile_release(self.compiler, self.root, "Inspect", self.selected,
                                   refs if refs is not None else self.refs, "Example", [self.src], self.used)

    def test_exact_assembly_display_names_and_chinese_quotes(self):
        mod = "UnityEngine.PhysicsModule"
        for code in ("CS0012", "CS1068", "CS1069", "CS1070"):
            with self.subTest(code):
                msg = f"请引用程序集“{mod}, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null”。"
                self.assertEqual(self.choose(diagnostic(code, msg)), (mod,))
        self.assertEqual(self.choose(diagnostic("CS0246", "未能找到类型或命名空间名“Rigidbody”")), (mod,))
        self.assertEqual(self.choose(diagnostic("CS0103", "The name 'Input' does not exist in the current context")),
                         ("UnityEngine.InputLegacyModule",))

    def test_missing_namespace_and_extension_method(self):
        self.assertEqual(self.choose(diagnostic("CS0234", "'UI' is missing from 'UnityEngine'")), ui.MODULES)
        self.assertFalse(self.choose(diagnostic("CS0234", "'UI' is missing from 'ThirdParty'")))
        self.assertEqual(self.choose(diagnostic("CS1061", "“Texture2D”未包含“LoadImage”的定义")),
                         ("UnityEngine.ImageConversionModule",))
        self.assertFalse(self.choose(diagnostic("CS1061", "'Input' has no member 'Typo'")))

    def test_structured_data_only_no_path_or_unsupported_name(self):
        self.assertEqual(len(self.remaining), 18)
        for code, text in (("CS0012", "'../../UnityEngine.PhysicsModule'"),
                           ("CS0012", "'UnityEditor'"), ("CS0246", "'RigidbodyUnknown'"),
                           ("CS0246", "'Arbitrary.User.Input'"), ("CS0117", "'GUI' has no 'unknown'")):
            with self.subTest(text):
                self.assertFalse(self.choose(diagnostic(code, text)))
        self.assertFalse(self.choose(diagnostic("CS0103", "'Input'", "warning")))
        self.assertFalse(self.choose(diagnostic("CS0103", "'Input'"), diagnostic("CS1002", "; expected")))
        for invalid in ("", "not-json", "[]", '{"version":"2.1.0","runs":[{"results":[null]}]}'):
            self.log.write_text(invalid, encoding="utf-8")
            self.assertFalse(resolve.next_modules(self.log, self.remaining))
        with patch.object(resolve, "_MAX_LOG", 10):
            self.assertFalse(self.choose(diagnostic("CS0246", "'Rigidbody'")))

    def test_first_success_never_resolves_comments_or_string_literals(self):
        self.assertEqual(self.simulate([[]]), self.root / "test-result")
        self.assertFalse(self.used)
        self.assertEqual(self.compiler.build.call_count, 1)
        self.compiler.run.assert_not_called()

    def test_batch_and_secondary_failure_use_only_new_contracts(self):
        first = [diagnostic("CS0246", "'VideoPlayer'"), diagnostic("CS0103", "'GUI'"),
                 diagnostic("CS0246", "'VideoPlayer'")]
        second = [diagnostic("CS0012", "'UnityEngine.UI, Version=1.0.0.0'")]
        self.assertEqual(self.simulate([first, second, []]), self.root / "test-result")
        self.assertEqual(self.used, ["UnityEngine.IMGUIModule", "UnityEngine.VideoModule", *ui.MODULES])
        self.assertEqual([c.args[2] for c in self.compiler.run.call_args_list],
                         ["ui", "ui-contracts", "ui", "ui-contracts"])
        self.assertEqual([p.stem for p in self.refs[-5:]], self.used)
        self.assertTrue(all(not p.exists() for p in self.refs[-5:]))

    def test_texture_module_requires_request_from_same_set_or_previous_round(self):
        req = "UnityEngine.UnityWebRequestModule"
        texture = "UnityEngine.UnityWebRequestTextureModule"
        rows = [diagnostic("CS0246", "'DownloadHandlerTexture'")]
        self.assertEqual(self.choose(*rows), (req, texture))
        self.simulate([[diagnostic("CS0246", "'UnityWebRequest'")], rows, []])
        call = next(c for c in self.compiler.build.call_args_list if c.args[1] == texture)
        self.assertIn(self.refs[-2], call.kwargs["references"])
        self.assertEqual(self.used, [req, texture])
        self.images[req + ".dll"] = header()
        self.assertNotIn(req, resolve.candidates(self.selected))
        self.assertEqual(resolve.next_modules(self.log, resolve.candidates(self.selected)), (texture,))

    def test_missing_real_framework_or_changed_dependency_fails_closed(self):
        self.images["Cinemachine.dll"] = b"changed"
        self.assertNotIn("UnityEngine.Physics2DModule", resolve.candidates(self.selected))
        self.images["mscorlib.dll"] = b"changed"
        self.assertFalse(resolve.candidates(self.selected))
        self.assertFalse(resolve.candidates(gr.Selection(manual=(self.src,))))
        with self.assertRaisesRegex(cli.SdkProblem, "CS0103"):
            self.simulate([[diagnostic("CS0103", "'Input'")]])
        self.compiler.run.assert_not_called()
        self.assertNotIn("report", self.compiler.build.call_args.kwargs)

    def test_repeat_and_mixed_errors_terminate(self):
        row = diagnostic("CS0246", "'Rigidbody'")
        with self.assertRaisesRegex(cli.SdkProblem, r"Plugin.cs\(9,7\): CS0246"):
            self.simulate([[row], [row]])
        self.assertEqual(self.used, ["UnityEngine.PhysicsModule"])
        self.assertEqual(self.compiler.build.call_count, 3)

    def test_preflight_reports_actual_modules_instead_of_guessing_from_comments(self):
        project = self.root / "Test"
        cli.new_project(project, "org.example.unit", show_commands=False)
        (project / "Plugin.cs").write_text("// Input GUI Physics UnityEngine.UI", encoding="utf-8")
        def fake_build(*args, **kwargs):
            kwargs["used"].extend(["UnityEngine.ParticleSystemModule", *ui.MODULES])
            return args[1] / "plugin.zip"
        with patch.object(cli, "Compiler", return_value=self.compiler), \
                patch.object(cli, "reference_set", return_value=self.selected), \
                patch.object(cli, "build_zip", side_effect=fake_build), \
                patch.object(cli, "preflight", return_value={"checks": {"compile": "pass"}, "warnings": []}), \
                patch.object(cli, "display") as display:
            cli.main(["preflight", str(project), "--compile", "--json"])
        report = display.call_args.args[0]
        self.assertEqual(report["sdkUiContracts"], list(ui.MODULES))
        self.assertEqual(report["sdkUnityContracts"], ["UnityEngine.ParticleSystemModule"])
        self.assertFalse((project / "dist").exists())

    def test_identity_errors_are_preserved_even_if_a_page_was_requested(self):
        self.src.write_text("class Example { /* XingShuCenterPluginHost */ }", encoding="utf-8")
        self.compiler.run.side_effect = [None, cli.SdkProblem("references", "bad", "identity mismatch")]
        def fail_once(*args, **kwargs):
            sarif(kwargs["report"], diagnostic("CS0234", "'UI' is missing from 'UnityEngine'"))
            raise cli.SdkProblem("compile", "fail", "Plugin.cs(9,7): CS0234")
        self.compiler.build.side_effect = fail_once
        with self.assertRaisesRegex(cli.SdkProblem, "identity mismatch") as failure:
            cli.build_zip(self.compiler, self.root, self.root, {"id": "org.example.unit", "version": "1.0.0"},
                          [self.src], {}, None, selected=self.selected)
        self.assertEqual(failure.exception.code, "references")
        self.assertEqual(self.compiler.build.call_count, 1)
        self.assertFalse((self.root / "plugin.zip").exists())

    def test_bad_identity_does_not_retry_or_publish(self):
        self.compiler.run.side_effect = cli.SdkProblem("references", "bad", "identity mismatch")
        with self.assertRaisesRegex(cli.SdkProblem, "identity mismatch"):
            self.simulate([[diagnostic("CS0246", "'Rigidbody'")]])
        self.assertEqual(self.compiler.build.call_count, 1)
        self.assertFalse(self.used)
        self.assertFalse((self.root / "plugin.zip").exists())

    def test_bounded_even_when_new_symbols_keep_appearing(self):
        stages = [[diagnostic("CS0246", repr(n))] for n in ("Animator", "Rigidbody", "Collider2D", "Input")]
        with self.assertRaisesRegex(cli.SdkProblem, "CS0246"):
            self.simulate(stages)
        self.assertEqual(len(self.used), resolve.MAX_RETRIES)
        self.assertNotIn("UnityEngine.InputLegacyModule", self.used)

    def test_large_diagnostic_stream_and_first_error_do_not_leak_on_success(self):
        # The CLI runner is mocked. No csc, reference build, package or application is launched.
        compiler = object.__new__(cli.Compiler)
        compiler.quiet, compiler.dotnet, compiler.roslyn = False, self.root / "unused", self.root / "csc"
        def fake_run(_args, **kwargs):
            kwargs["stdout"].write(b"error CS0012: first\n" + b"x"*9000)
            return Mock(returncode=1)
        with patch("subprocess.run", side_effect=fake_run), patch.object(cli.dotnet_runtime, "child_env", return_value={}), \
                patch("sys.stdout", new=io.StringIO()) as output, self.assertRaises(cli.SdkProblem) as failure:
            compiler.run(self.root, compiler.roslyn, "fixture", defer=True)
        self.assertIn("CS0012: first", str(failure.exception))
        self.assertFalse(output.getvalue())


if __name__ == "__main__":
    unittest.main()
