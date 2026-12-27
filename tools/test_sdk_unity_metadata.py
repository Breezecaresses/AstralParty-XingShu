"""CLI metadata fixtures in memory. All compiler calls are mocks, never actual builds."""
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import Mock, patch

import xingshu_sdk as cli
from community_sdk import game_references as gr, managed_signatures as ms, ui_contracts as ui
from community_sdk import unity_metadata as meta, unity_resolution as resolve
from community_sdk.project import sha
from test_sdk_game_references import header
from test_sdk_unity_resolution import diagnostic, sarif

UI = ui.MODULES[-1]
CORE = "UnityEngine.CoreModule"
VOID, BOOL, INT = (ms.Type("", name) for name in ("void", "bool", "int"))
SLIDER = ms.Type(UI, "UnityEngine.UI.Slider")
LAYOUT = ms.Type(UI, "UnityEngine.UI.LayoutRebuilder")


def fixture(name="AstralParty.Runtime", member="Refresh", version=1, wide=False):
    """Minimum table shapes consumed here, no code, native payload or executable file."""
    image = bytearray(header()) + bytearray(1024)
    struct.pack_into("<H", image, 134, 1)
    if wide:
        struct.pack_into("<HHH", image, 148, 240, 0x2000, 0x20b)
        struct.pack_into("<II", image, 152+112+112, 4096, 72)
    struct.pack_into("<III", image, 152+(240 if wide else 224)+12, 4096, 1024, 512)
    struct.pack_into("<II", image, 520, 4096+80, 944)
    root = 592
    image[root:root+4] = b"BSJB"
    struct.pack_into("<H", image, root+18, 3)
    strings = bytearray(b"\0")

    def index(text):
        start = len(strings)
        strings.extend(text.encode()+b"\0")
        return start

    tables = struct.pack("<IBBBBQQIIII", 0, 2, 0, 0, 1, (1 << 1)+(1 << 10)+(1 << 32)+(1 << 35), 0, 1, 1, 1, 1)
    tables += struct.pack("<HHH", 6, index("LayoutRebuilder"), index("UnityEngine.UI"))
    tables += struct.pack("<HHH", 9, index(member), 1)
    tables += struct.pack("<IHHHHIHHH", 0, 0, 0, 0, 0, 0, 0, index(name), 0)
    tables += struct.pack("<HHHHIHHHH", version, 0, 0, 0, 0, 0, index(UI), 0, 0)
    cursor = root+20
    for tag, offset, data in [(b"#~", 96, tables), (b"#Strings", 256, strings), (b"#Blob", 512, b"\0\3\0\0\1")]:
        struct.pack_into("<II", image, cursor, offset, len(data))
        image[cursor+8:cursor+8+len(tag)] = tag
        cursor += 8 + (len(tag)//4+1)*4
        image[root+offset:root+offset+len(data)] = data
    return bytes(image)


def render(*rows):
    return meta._render(ui.MODULES, {"UnityEngine.RectTransform"}, rows)


class SignatureTests(unittest.TestCase):
    def test_reads_both_pe_headers_and_direct_calls(self):
        for wide in (False, True):
            md = ms.Metadata(fixture(wide=wide), "AstralParty.Runtime")
            self.assertEqual(list(md.calls([UI])), [ms.Call(LAYOUT, "Refresh", True, VOID, ())])
            self.assertEqual(list(md.calls([])), [])

    def test_field_type_only_confirms_shape_and_cannot_create_properties(self):
        owner = ms.Type(UI, "UnityEngine.UI.InputField")
        md = Mock()
        md.rows.return_value = [(0, None, n) for n in range(4)]
        md.blob.side_effect = [bytes([6, 18, 5]), bytes([6, 16, 5]), bytes([6, 18, 9]), bytes([0, 0, 2])]
        fields = list(ms.Metadata.field_types(md, {1: owner}))
        self.assertEqual(fields, [owner])
        md.string.assert_not_called()
        self.assertFalse(meta._render(ui.MODULES, set(), [], fields).sources)
        calls = [ms.Call(owner, "get_isFocused", False, BOOL, ())]
        self.assertFalse(meta._render(ui.MODULES, set(), calls).sources)
        result = meta._render(ui.MODULES, set(), calls, fields)
        self.assertEqual(result.symbols, {"InputField": UI})
        self.assertIn("@isFocused { get => throw null; }", result.sources[UI])
        fields.append(ms.Type(UI, owner.name, True))
        self.assertFalse(meta._render(ui.MODULES, set(), calls, fields).sources)

    def test_malformed_streams_and_wrong_identity(self):
        data = fixture()
        for bad in (header(), data[:615], data[:-1], data[:612]+b"\xff"*4+data[616:],
                    data[:688+24]+b"\xff"*4+data[688+28:]):
            with self.assertRaises(ValueError):
                ms.Metadata(bad, "AstralParty.Runtime")
        with self.assertRaises(ValueError):
            ms.Metadata(data, "WrongAssembly")
        with self.assertRaises(ValueError):
            list(ms.Metadata(fixture(version=2), "AstralParty.Runtime").calls([UI]))

    def test_rejects_untrusted_names(self):
        for text in ("M(); class X", "A.B", "x\n#", ".ctor", "A"*82):
            md = ms.Metadata(fixture(member=text), "AstralParty.Runtime")
            self.assertFalse(list(md.calls([UI])))

    def test_array_staticness_and_compressed_typeref(self):
        refs = {33: SLIDER}
        self.assertEqual(ms.signature(bytes([32, 1, 29, 18, 128, 133, 8]), refs),
                         (False, ms.Type(UI, SLIDER.name, array=True), (INT,)))
        self.assertEqual(ms.signature(bytes([0, 0, 2]), refs), (True, BOOL, ()))

    def test_rejects_ambiguous_or_incomplete_abi(self):
        for blob in ([], [0, 0], [32, 1, 1, 16, 8], [16, 0, 1], [5, 0, 1], [6, 0, 2],
                     [0, 1, 1, 1], [0, 0, 18, 5], [0, 0, 29, 1], [0, 0, 17, 128], [0, 0, 1, 2]):
            with self.assertRaises(ValueError):
                ms.signature(bytes(blob), {})


class TemplateTests(unittest.TestCase):
    def test_property_direction_identity_and_duplicate_calls(self):
        setter = ms.Call(SLIDER, "set_manual", False, VOID, (BOOL,))
        getter = ms.Call(SLIDER, "get_manual", False, BOOL, ())
        self.assertIn("@manual { set => throw null; }", render(setter).sources[UI])
        self.assertIn("@manual { get => throw null; }", render(getter).sources[UI])
        plan = render(setter, getter, getter)
        self.assertEqual(plan.counts, {UI: 1})
        self.assertIn("@manual { get => throw null; set => throw null; }", plan.sources[UI])
        for conflict in (ms.Call(SLIDER, "set_manual", True, VOID, (BOOL,)),
                         ms.Call(SLIDER, "set_manual", False, VOID, (INT,)),
                         ms.Call(SLIDER, "manual", False, VOID, ())):
            self.assertFalse(render(getter, conflict).sources)

    def test_keep_existing_overloads_and_skip_unsupported_properties(self):
        self.assertFalse(render(ms.Call(SLIDER, "get_value", False, BOOL, ()),
                                ms.Call(SLIDER, "get_onValueChanged", False, INT, ()),
                                ms.Call(SLIDER, "get_Item", False, INT, (INT,)),
                                ms.Call(SLIDER, "set_invalid", False, BOOL, (INT,)),
                                ms.Call(SLIDER, "OnDisable", False, VOID, ()),
                                ms.Call(SLIDER, "add_clicked", False, VOID, (INT,))).sources)

    def test_allow_only_resolved_types_and_nonconflicting_overloads(self):
        item = ms.Type(CORE, "UnityEngine.RectTransform")
        calls = [ms.Call(LAYOUT, "class", True, VOID, (t,)) for t in
                 (item, INT, ms.Type(CORE, "UnityEngine.Unknown"), ms.Type("Else", SLIDER.name))]
        plan = render(*calls)
        self.assertEqual(plan.counts, {UI: 2})
        self.assertEqual(plan.sources, render(*reversed(calls)).sources)
        self.assertIn("void @class(global::@UnityEngine.@RectTransform arg0)", plan.sources[UI])
        self.assertFalse(render(calls[0], ms.Call(LAYOUT, "class", False, INT, (item,))).sources)

    def test_no_assumed_instance_shape_or_invented_constructor(self):
        owner = ms.Type(UI, "UnityEngine.EventSystems.EventSystem")
        rows = [ms.Call(owner, "Tick", False, VOID, ())]
        self.assertFalse(render(*rows).sources)
        self.assertFalse(render(*rows, ms.Call(owner, "get_current", True,
                                               ms.Type(UI, owner.name, True), ())).sources)
        text = render(*rows, ms.Call(owner, "get_current", True, owner, ())).sources[UI]
        self.assertIn("internal @EventSystem()", text)
        self.assertIn("@current { get", text)
        self.assertNotIn("public @EventSystem()", text)

    def test_unconfirmed_host_overload(self):
        owner = ms.Type("UnityEngine.IMGUIModule", "UnityEngine.GUILayoutUtility")
        call = ms.Call(owner, "GetRect", True, INT, (INT, INT, INT))
        self.assertFalse(meta._render((owner.assembly,), set(), [call]).sources)


class IntegrationTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.data = {name: fixture(name[:-4]) for name in gr._NEEDED}
        self.selected = gr.Selection(images=self.data)
        self.compiler = Mock(quiet=True)
        for guard in (patch.object(ui, "_BASE", {k: sha(self.data[k]) for k in ui._BASE}),
                      patch.object(ui, "_GAME", sha(self.data[gr._ADDRESS])),
                      patch("subprocess.Popen", side_effect=AssertionError("no compiler")),
                      patch("urllib.request.urlopen", side_effect=AssertionError("no network"))):
            guard.start()
            self.addCleanup(guard.stop)

    def test_selection_gates(self):
        self.assertEqual(meta.project(self.selected).symbols, {"LayoutRebuilder": UI})
        self.selected.manual = (self.root,)
        self.assertFalse(meta.project(self.selected).sources)
        self.selected.manual = ()
        self.data[UI+".dll"] = header()
        self.assertFalse(meta.project(self.selected).sources)
        del self.data[UI+".dll"]
        self.data[gr._ADDRESS] = header()
        self.assertFalse(meta.project(self.selected).sources)

    def test_dynamic_symbol_drives_release_with_local_sources_only(self):
        seen = []

        def fake(folder, name, files, **options):
            if options.get("ref_only"):
                if name == UI:
                    self.assertTrue(files[0].is_relative_to(self.root))
                    self.assertIn("static void @Refresh()", files[0].read_text("utf-8"))
                seen.append(name)
            elif not seen:
                sarif(options["report"], diagnostic("CS0103", "Missing 'LayoutRebuilder'"))
                raise cli.SdkProblem("compile", "error", "test")
            return folder / (name+".dll")

        self.compiler.build.side_effect = fake
        refs = self.selected.materialize(self.root)
        cli.compile_release(self.compiler, self.root, "Inspect", self.selected, refs, "Sample", [])
        self.assertEqual(seen, list(ui.MODULES))
        self.assertFalse((self.root/"Sample.dll").exists())
        self.assertEqual(self.compiler.run.call_args.args[2], "ui-contracts")

    def test_fallback_only_for_generated_compile_failure(self):
        for code in ("compile", "references"):
            sources = []

            def fake(folder, name, files, **options):
                if name == UI:
                    sources.append(files[0])
                    if len(sources) == 1:
                        raise cli.SdkProblem(code, "error", "test")
                return folder / (name+".dll")

            self.compiler.build.side_effect = fake
            if code == "compile":
                cli.checked_references(self.compiler, self.root, "Inspect", self.selected, with_ui=True)
                self.assertEqual(sources[1], ui.DIRECTORY/(UI+".cs"))
            else:
                with self.assertRaises(cli.SdkProblem):
                    cli.checked_references(self.compiler, self.root, "Inspect", self.selected, with_ui=True)
                self.assertEqual(len(sources), 1)

    def test_symbols_cannot_supply_a_path_or_an_unrelated_module(self):
        path = self.root / "example.sarif"
        sarif(path, diagnostic("CS0246", "Unknown 'Thing'"))
        self.assertEqual(resolve.next_modules(path, ui.MODULES, {"Thing": "../untrusted"}), ())
        self.assertEqual(resolve.next_modules(path, (), {"Thing": UI}), ())


if __name__ == "__main__":
    unittest.main()
