"""Static runtime and command checks only. No package creation, downloads or installs."""
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch
from zipfile import ZipInfo

import xingshu_sdk as cli
from community_sdk import component_terms as ct, portable as p, workspace
from community_sdk.portable_lock import Input
from community_sdk.project import sha


class PortableInputs(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        guard = patch.dict(os.environ, XINGSHU_REQUIRE_SDK="0")
        guard.start()
        self.addCleanup(guard.stop)
        os.environ.pop("XINGSHU_SDK_RUNTIME_CACHE", None)
        home = patch.object(p.environment, "_profile_file", return_value=self.root / "example.json")
        home.start()
        self.addCleanup(home.stop)

    def test_release_and_source_cli_dispatch_without_writing_any_zip(self):
        with patch.object(cli, "bundle") as bundle:
            cli.main(["bundle"])
            self.assertFalse(bundle.call_args.kwargs["include_runtime"])
            cli.main(["bundle", "--portable"])
            self.assertTrue(bundle.call_args.kwargs["include_runtime"])
            with patch.dict(os.environ, XINGSHU_REQUIRE_SDK="1"):
                cli.main(["bundle", "example.zip"])
                self.assertTrue(bundle.call_args.kwargs["include_runtime"])
                cli.main(["bundle", "--source-only"])
                self.assertFalse(bundle.call_args.kwargs["include_runtime"])
            p.cache_dir().mkdir()
            cli.main(["bundle"])
            self.assertTrue(bundle.call_args.kwargs["include_runtime"])
            self.assertEqual(list(p.cache_dir().iterdir()), [])

    def test_explicit_hub_flags_win_over_cache_and_requirements_with_an_output_path(self):
        editions = (("--source-only", False, False), ("--portable", True, False), ("--full", True, True))
        target = self.root / "发行 校验" / "XingShu-SDK.zip"
        with patch.object(cli, "bundle") as dispatch, patch.object(p, "cache_dir", side_effect=AssertionError):
            for required in ("0", "1"):
                for cache in ("", str(self.root)):
                    with patch.dict(os.environ, XINGSHU_REQUIRE_SDK=required, XINGSHU_SDK_RUNTIME_CACHE=cache):
                        for flag, runtime, dotnet in editions:
                            cli.main(["bundle", flag, str(target)])
                            dispatch.assert_called_once_with(cli.TOOLS.parent, target,
                                                             include_runtime=runtime, include_dotnet=dotnet)
                            dispatch.reset_mock()
        self.assertFalse(target.parent.exists())

    def test_network_is_opt_in_for_maintainers_only(self):
        with patch.object(p, "check") as check, patch.object(cli, "bundle") as bundle:
            cli.main(["runtime"])
            check.assert_called_once_with(fetch=False)
            cli.main(["runtime", "--fetch"])
            check.assert_called_with(fetch=True)
            bundle.assert_not_called()
        with patch.object(p, "_fetch", side_effect=AssertionError), self.assertRaisesRegex(ValueError, "runtime --fetch"):
            list(p.contents(self.root))

    def test_input_identity_is_pinned_before_zip_parsing(self):
        sample = b"example"
        item = Input("A", "1", "https://files.pythonhosted.org/a.whl", len(sample), sha(sample))
        self.assertIs(p.verified(item, sample), sample)
        for value in (sample.upper(), sample[:-1], sample+b"\x00"):
            with self.assertRaises(ValueError):
                p.verified(item, value)
        (self.root / item.filename).write_bytes(sample.upper())
        with patch.object(p, "_fetch", side_effect=AssertionError), self.assertRaises(ValueError):
            p._input(self.root, item, True)
        with patch.dict(os.environ, XINGSHU_SDK_RUNTIME_CACHE="relative/path"):
            with self.assertRaises(ValueError):
                p.cache_dir()

    def test_invalid_fetch_does_not_create_or_replace_inputs(self):
        item = Input("A", "1", "https://files.pythonhosted.org/a.whl", 3, sha(b"new"))
        dest = self.root / item.filename
        for url, body in (("https://example.invalid/swap", b"new"), (item.url, b"bad")):
            response = io.BytesIO(body)
            response.geturl = lambda: url
            with patch("urllib.request.urlopen", return_value=response), self.assertRaises(ValueError):
                p._fetch(item, dest)
            self.assertFalse(dest.exists())

    def test_windows_only_runtime_does_not_consult_user_site_or_project(self):
        self.assertEqual(p._PATHS.decode().splitlines(), [".", "DLLs", "Lib", "Lib\\site-packages", "..\\tools"])
        self.assertIn('"%~dp0runtime\\pythonw.exe"', p._LAUNCHER)
        self.assertIn('"%~dp0tools\\xingshu_sdk.py" studio', p._LAUNCHER)
        for unexpected in ("pip ", "curl ", "powershell", "%*", "PYTHONPATH", "http:"):
            self.assertNotIn(unexpected, p._LAUNCHER)
        self.assertIn("启动星枢 SDK.cmd", workspace.kit_intro(True))
        self.assertNotIn("启动星枢 SDK.cmd", workspace.kit_intro(False))

    def test_lock_is_complete_and_excludes_audio_and_installers(self):
        self.assertEqual({i.name for i in p.INPUTS},
                         {"CPython", "Pillow", "UnityPy", "Brotli", "lz4", "attrs", "fsspec", "texture2ddecoder"})
        for item in p.INPUTS:
            self.assertRegex(item.digest, "^[0-9a-f]{64}$")
            self.assertTrue(item.url.startswith(("https://www.python.org/", "https://files.pythonhosted.org/")))
            self.assertGreater(item.size, 0)
            self.assertTrue(item.filename.endswith(("amd64.zip", "win_amd64.whl", "none-any.whl")))
        self.assertIn("tools/community_sdk/portable_lock.py", workspace.kit_files())
        self.assertFalse(any(f.lower().endswith((".whl", ".exe", ".dll")) for f in workspace.kit_files()))

    def test_double_click_checks_only_shipped_files_before_starting_pythonw(self):
        names = p._LAUNCHER.split("for %%F in (")[1].split(") do")[0].replace("\\", "/").split()
        shipped = set(workspace.kit_files()) | {"runtime/" + name for name in p._REQUIRED}
        shipped.add("runtime/python314._pth")
        self.assertFalse(set(names) - shipped)
        self.assertIn("runtime/Lib/encodings/__init__.py", names)
        self.assertIn("tools/community_sdk/studio.py", names)
        self.assertLess(p._LAUNCHER.index("echo Missing SDK file"), p._LAUNCHER.index("start "))
        self.assertTrue(p._LAUNCHER.isascii())

    def test_bad_member_names_and_unknown_layouts_fail(self):
        for name in ("../anything", "/root", "Lib\\bad", "Lib//oops", "C:/bad", "foo:bar", "a./data"):
            with self.assertRaises(ValueError):
                p._path(name)
        for name in ("Doc/index.html", "Lib/ensurepip/pip.whl", "Lib/site-packages/user.py", "Scripts/pip.exe"):
            self.assertFalse(p._python_file(name))
        for name in ("DLLs/_tkinter.pyd", "DLLs/tcl90.dll", "Lib/tkinter/__init__.py", "python314.dll"):
            self.assertTrue(p._python_file(name))
        for name in ("UnityPy/export/__init__.py", "UnityPy/export/Texture2DConverter.py",
                     "UnityPy/helpers/Tpk.py", "UnityPy/helpers/TypeTreeNode.py"):
            with self.assertRaises(ValueError):
                p.adapt_unity(name, b"unexpected upstream layout")

    def test_self_contained_reader_never_includes_external_type_data_or_avif(self):
        cases = {
            "UnityPy": ("UnityPy/resources/lzma.tpk", "UnityPy/__main__.py", "UnityPy/cli/update_tpk.py",
                        "UnityPy/tools/TpkClassGenerator.py", "UnityPy/export/AudioClipConverter.py"),
            "Pillow": ("PIL/_avif.cp314-win_amd64.pyd", "PIL/_avif.pyi"),
        }
        for package, omitted in cases.items():
            license_file = package+".dist-info/licenses/LICENSE"
            names = [license_file, package+".dist-info/RECORD", *omitted]
            with patch.object(p.zipfile, "ZipFile") as reader:
                source = reader.return_value.__enter__.return_value
                source.infolist.return_value = [ZipInfo(key) for key in names]
                source.read.return_value = b"Original notice"
                item = next(i for i in p.INPUTS if i.name == package)
                self.assertEqual(list(p._members(item, b"")),
                                 [("Lib/site-packages/"+license_file, b"Original notice")])
                source.read.assert_called_once()
        stub = p.adapt_unity("UnityPy/helpers/Tpk.py", b'def get_typetree_node():\n    open("lzma.tpk")')
        self.assertIn(b"raise TypeTreeError", stub)
        self.assertNotIn(b"open(", stub)
        table = p.adapt_unity("UnityPy/helpers/TypeTreeNode.py",
                              b"COMMONSTRING_CACHE:\ndef get_common_strings():\n    return TPKTYPETREE\n"
                              b"def _get_blob_node_struct():\n    pass")
        self.assertIn(b"from ..enums.CommonString import CommonString", table)
        self.assertNotIn(b"TPKTYPETREE", table)

    def test_tk_notices_are_copied_from_the_selected_runtime(self):
        for lib, dll in (("tcl", "tcl90"), ("tk", "tcl9tk90")):
            outer, nested = Mock(), Mock()
            outer.infolist.return_value = [ZipInfo("DLLs/"+dll+".dll"), ZipInfo("LICENSE.txt")]
            outer.read.return_value = b"fixture"
            nested.read.return_value = b"Original terms"
            with patch.object(p.zipfile, "ZipFile") as reader:
                reader.return_value.__enter__.side_effect = [outer, nested]
                contents = dict(p._members(next(i for i in p.INPUTS if i.name == "CPython"), b""))
                self.assertEqual(contents["licenses/"+lib+".terms"], b"Original terms")
                nested.read.assert_called_once_with(lib+"_library/license.terms")

    def test_reference_guide_and_notices_stay_in_every_edition(self):
        root = Path(__file__).resolve().parents[1]
        guide = "tools/community_sdk/REFERENCES.md"
        notice = "tools/community_sdk/THIRD_PARTY_NOTICES.txt"
        files = workspace.kit_files()
        self.assertIn(guide, files)
        self.assertIn(notice, files)
        for author in ("Yann Collet", "Perfare", "Ishotihadus", "Georgia Institute of Technology",
                       "Richard Geldreich"):
            self.assertIn(author, (root / notice).read_text(encoding="utf-8"))
        for runtime, dotnet in ((False, False), (True, False), (True, True)):
            intro = workspace.kit_intro(runtime, dotnet)
            self.assertIn(guide, intro)
            self.assertIn("Breezecaresses/AstralParty-XingShu", intro)
            self.assertEqual("runtime/LICENSE.txt" in intro, runtime)
            self.assertEqual(ct.PYTHON_NOTICES in intro, runtime)
            self.assertEqual("dotnet/LICENSE.txt" in intro, dotnet)
            self.assertEqual("dotnet/ThirdPartyNotices.txt" in intro, dotnet)

    def test_reviewed_python_notices_cover_embedded_components_and_versioned_credits(self):
        root = Path(__file__).resolve().parents[1]
        self.assertIn(ct.PYTHON_NOTICES, workspace.kit_files())
        self.assertIn(ct.PYTHON_NOTICES, p._LAUNCHER.replace("\\", "/"))
        raw = ct.python_notices(root)
        text = raw.decode("utf-8")
        for credit in ("2001-2025 Expat maintainers", "2008-2024 Stefan Krah", "Makoto Matsumoto",
                       "Ma Lin and contributors", "Daan Leijen", "UNICODE LICENSE V3", "Don Owens",
                       "Marek Majkowski", "Lucent Technologies", "Jeffrey Roberson",
                       "HACL* Contributors", "INRIA and Microsoft Corporation", "zlib-ng 2.2.5",
                       "1995-2026 Jean-loup Gailly", "LibTomMath", "Bob Ippolito", "liblzma",
                       "SQLite 3.50.4", "OpenSSL 3.5.10"):
            self.assertIn(credit, text)
        for n in range(1, 24):
            self.assertIn(f"\n{n:02}. ", text)
        with patch.object(ct, "_PYTHON", "0.0"):
            with self.assertRaisesRegex(ValueError, "Python 版本"):
                ct.python_notices(root)
        # A Windows checkout may use CRLF. Only the canonical file may reach a kit.
        path = self.root / ct.PYTHON_NOTICES
        path.parent.mkdir(parents=True)
        path.write_bytes(raw.replace(b"\n", b"\r\n"))
        self.assertEqual(ct.python_notices(self.root), raw)
        for name in (b"Jeffrey Roberson", b"HACL* Contributors"):
            path.write_bytes(raw.replace(name, b""))
            with self.assertRaisesRegex(ValueError, "PYTHON_NOTICES"):
                ct.python_notices(self.root)

    def test_maintainer_check_validates_python_notices_before_reading_inputs(self):
        with patch.object(ct, "python_notices", side_effect=ValueError("notices")) as check, \
                patch.object(p, "contents", side_effect=AssertionError), self.assertRaisesRegex(ValueError, "notices"):
            p.check()
        check.assert_called_once_with(Path(__file__).resolve().parents[1])

    def test_selected_edition_matches_member_list_before_publication(self):
        source = set(workspace.kit_files())
        portable = source | {"启动星枢 SDK.cmd", ct.NOTICE, "runtime/python.exe", "runtime/LICENSE.txt",
                             "runtime/NOTICE.md"}
        full = portable | {"dotnet/dotnet.exe", "dotnet/LICENSE.txt", "dotnet/ThirdPartyNotices.txt", "DOTNET.md"}

        def members(names):
            return ["XingShu-SDK/" + n for n in names]

        for expected, runtime, dotnet in ((source, False, False), (portable, True, False), (full, True, True)):
            for actual in (source, portable, full):
                names = members(actual)
                if actual == expected:
                    workspace._check_edition(names, runtime, dotnet)
                else:
                    with self.assertRaises(ValueError):
                        workspace._check_edition(names, runtime, dotnet)
            for missing in (expected - source) | {ct.PYTHON_NOTICES}:
                with self.assertRaises(ValueError):
                    workspace._check_edition(members(expected - {missing}), runtime, dotnet)
        for stray in ("runtime/unexpected", "DOTNET/unexpected", "DOTNET.md", "dotnet.MD",
                      ct.NOTICE.lower(), ct.PYTHON_NOTICES.upper(), "runtime\\python.exe"):
            with self.assertRaises(ValueError):
                workspace._check_edition(members(source | {stray}), False, False)
        with self.assertRaises(ValueError):
            workspace._check_edition(members(full) + ["outside/dotnet.exe"], True, True)


if __name__ == "__main__":
    unittest.main()
