"""Synthetic notices and local profiles only. Never accept real terms or run tools."""
import io
import json
import os
from pathlib import Path
import runpy
import sys
import tempfile
import unittest
from unittest.mock import patch

import xingshu_sdk as cli
from community_sdk import component_terms as ct, environment, studio, workspace


class ComponentTerms(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve() / "模拟工具 & SDK"
        self.profile = self.root.parent / "模拟用户/settings.json"
        files = []
        self.data = {}
        for title, name, _ in ct._FILES:
            data = ("Test only\nAdditional Conditions for this Windows binary build\n" + name).encode()
            self.data[name] = data
            files.append((title, name, ct.sha(data)))
        for mock in (patch.object(ct, "_FILES", tuple(files)),
                     patch.object(environment, "_profile_file", return_value=self.profile),
                     patch.object(cli, "TOOLS", self.root / "tools"),
                     patch("subprocess.Popen", side_effect=AssertionError("unexpected process")),
                     patch("urllib.request.urlopen", side_effect=AssertionError("unexpected network"))):
            mock.start()
            self.addCleanup(mock.stop)

    def kit(self, full=True):
        self.root.mkdir(exist_ok=True)
        (self.root / ct.NOTICE).write_bytes(ct.notice(full))
        (self.root / "启动星枢 SDK.cmd").touch()
        for name, data in self.data.items():
            if full or not name.startswith("dotnet/"):
                path = self.root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)

    def test_source_has_no_gate_or_profile_access(self):
        with patch.object(environment, "_profile_file", side_effect=AssertionError):
            self.assertIsNone(ct.ensure(self.root))
            with patch("sys.stdout", new=io.StringIO()):
                cli.main(["examples"])
        self.assertIn("tools/community_sdk/component_terms.py", workspace.kit_files())
        self.assertIn("tools/test_sdk_component_terms.py", workspace.kit_files())
        for portable, full in ((False, False), (True, False), (True, True)):
            self.assertEqual(ct.NOTICE in workspace.kit_intro(portable, full), portable)
        self.assertNotIn(ct.NOTICE, workspace.kit_files())

    def test_decline_stops_before_operation_and_is_not_remembered(self):
        self.kit()
        with patch.object(ct, "_terminal", return_value=False), patch.object(cli, "new_project") as new:
            with self.assertRaises(ct.TermsError) as raised:
                cli.main(["new", "unused"])
            self.assertEqual(raised.exception.code, "component_terms_declined")
            new.assert_not_called()
        self.assertFalse(self.profile.parent.exists())

    def test_once_per_user_across_locations_children_and_reset(self):
        self.kit()
        with patch.object(ct, "dialog", return_value=True) as dialog:
            terms = ct.ensure(self.root, parent=object())
            self.assertEqual(len(terms.pages), 5)
            self.assertIn("D3DCompiler", terms.pages[0][1])
            environment._store({})
            target = self.root.with_name("其他位置")
            self.root.rename(target)
            with patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1"):
                self.assertEqual(ct.ensure(target, machine=True), terms)
                self.assertEqual(ct.ensure(target, parent=object()), terms)
            dialog.assert_called_once()
            with patch.object(environment, "_profile_file", return_value=self.root.parent / "乙/settings.json"):
                with self.assertRaises(ct.TermsError):
                    ct.ensure(target, machine=True)
        receipt, = list(self.profile.parent.iterdir())
        self.assertEqual(receipt.read_text("ascii"), f"accepted-v1 {terms.digest}\n")
        self.assertFalse(list(target.rglob("consent*")))

    def test_full_upgrade_and_changed_protections_require_new_consent(self):
        self.kit(False)
        with patch.object(ct, "dialog", return_value=True) as ask:
            portable = ct.ensure(self.root, parent=object())
            self.assertEqual(len(portable.pages), 3)
            self.assertNotIn("D3DCompiler", portable.pages[0][1])
            self.kit()
            full = ct.ensure(self.root, parent=object())
            self.assertNotEqual(portable.digest, full.digest)
            with patch.object(ct, "_AGREEMENT", "test v2"):
                self.assertNotEqual(full.digest, ct.ensure(self.root, parent=object()).digest)
            self.assertEqual(ask.call_count, 3)

    def test_corrupt_record_is_not_consent(self):
        self.kit()
        with patch.object(ct, "dialog", return_value=True) as ask:
            ct.ensure(self.root, parent=object())
            receipt, = self.profile.parent.iterdir()
            for bad in (b"true", b"?" * receipt.stat().st_size, b"wrong" * 4096):
                receipt.write_bytes(bad)
                with self.assertRaises(ct.TermsError) as raised:
                    ct.ensure(self.root, machine=True)
                self.assertEqual(raised.exception.code, "component_terms_required")
                self.assertEqual(receipt.read_bytes(), bad)
                ct.ensure(self.root, parent=object())
            self.assertEqual(ask.call_count, 4)

    def test_receipt_hard_link_is_never_replaced(self):
        self.kit()
        with patch.object(ct, "dialog", return_value=True) as ask:
            ct.ensure(self.root, parent=object())
            receipt, = self.profile.parent.iterdir()
            original = receipt.read_bytes()
            try:
                os.link(receipt, self.root.parent / "other")
            except OSError:
                self.skipTest("hard links unavailable")
            with self.assertRaises(ct.TermsError) as raised:
                ct.ensure(self.root, parent=object())
            self.assertEqual(raised.exception.code, "component_terms_storage")
            self.assertEqual(receipt.read_bytes(), original)
            ask.assert_called_once()

    def test_storage_retry_rechecks_terms_without_repeating_the_agreement(self):
        self.kit()
        replace = Path.replace
        attempts = []

        def retry_once(src, dest):
            attempts.append(dest)
            if len(attempts) == 1:
                raise PermissionError
            return replace(src, dest)

        with patch.object(ct, "dialog", return_value=True) as ask, patch.object(Path, "replace", retry_once), \
                patch("tkinter.messagebox.askretrycancel", return_value=True) as retry:
            ct.ensure(self.root, parent=object())
            ct.ensure(self.root, machine=True)
            self.assertEqual(len(attempts), 2)
            ask.assert_called_once()
            retry.assert_called_once()

    def test_modified_terms_during_storage_retry_stop_the_session(self):
        self.kit()

        def change(*args, **kwargs):
            (self.root / "dotnet/LICENSE.txt").write_bytes(b"changed")
            return True

        with patch.object(ct, "dialog", return_value=True), patch.object(Path, "replace", side_effect=PermissionError), \
                patch("tkinter.messagebox.askretrycancel", side_effect=change), self.assertRaises(ct.TermsError) as error:
            ct.ensure(self.root, parent=object())
        self.assertIn("dotnet/LICENSE.txt", error.exception.hint)
        self.assertNotIn(str(self.root), error.exception.hint)
        self.assertEqual(list(self.profile.parent.iterdir()), [])

    def test_missing_or_changed_license_even_after_consent(self):
        self.kit()
        with patch.object(ct, "dialog", return_value=True) as ask:
            ct.ensure(self.root, parent=object())
            for name in (ct.NOTICE, *self.data):
                with self.subTest(name=name):
                    path = self.root / name
                    original = path.read_bytes()
                    path.unlink()
                    for contents in (None, b"", b"different"):
                        if contents is not None:
                            path.write_bytes(contents)
                        with self.assertRaises(ct.TermsError) as raised:
                            ct.ensure(self.root, parent=object())
                        self.assertEqual(raised.exception.code, "component_terms_invalid")
                    path.write_bytes(original)
            ask.assert_called_once()

    def test_both_windows_editions_require_the_python_notices_after_first_launch(self):
        for full in (False, True):
            with self.subTest(full=full), patch.object(ct, "dialog", return_value=True) as ask:
                self.kit(full)
                terms = ct.ensure(self.root, parent=object())
                page = dict(terms.pages)["Python 声明"]
                self.assertIn(ct.PYTHON_NOTICES, page)
                self.assertIn(ct.PYTHON_NOTICES, terms.pages[0][1])
                self.assertEqual(ct.ensure(self.root, machine=True), terms)
                (self.root / ct.PYTHON_NOTICES).unlink()
                with self.assertRaises(ct.TermsError) as err:
                    ct.ensure(self.root, machine=True)
                self.assertIn(ct.PYTHON_NOTICES, err.exception.hint)
                self.assertNotIn(str(self.root), err.exception.hint)
                ask.assert_called_once()

    def test_partial_install_with_only_a_host_is_not_a_source_checkout(self):
        for marker in ("runtime/python.exe", "dotnet/dotnet.exe"):
            path = self.root / marker
            path.parent.mkdir(parents=True)
            path.touch()
            with self.assertRaises(ct.TermsError) as raised:
                ct.ensure(self.root, machine=True)
            self.assertEqual(raised.exception.code, "component_terms_invalid")
            path.unlink()

    def test_terms_changed_during_review_are_not_saved(self):
        self.kit()

        def replace(*_):
            (self.root / ct.NOTICE).write_bytes(ct.notice(False))
            return True
        with patch.object(ct, "dialog", side_effect=replace), self.assertRaises(ct.TermsError):
            ct.ensure(self.root, parent=object())
        self.assertFalse(self.profile.parent.exists())

    def test_cannot_save_does_not_run_or_write_to_kit(self):
        self.kit()
        with patch.object(ct, "_terminal", return_value=True), patch.object(Path, "replace", side_effect=OSError), \
                patch.object(cli, "new_project") as new, self.assertRaises(ct.TermsError) as raised:
            cli.main(["new", "unused"])
        self.assertEqual(raised.exception.code, "component_terms_storage")
        new.assert_not_called()
        self.assertFalse(list(self.profile.parent.iterdir()))
        with patch.object(environment, "_profile_file", return_value=self.root / "bad/prefs.json"), \
                self.assertRaises(ct.TermsError):
            ct.ensure(self.root, machine=True)

    def test_terminal_requires_explicit_answer_and_keeps_stdout_clean(self):
        self.kit()
        for value in (None, "", "\n", "yes\n", "2\n3\nAGREE\n"):
            stream = io.StringIO("AGREE\n" if value is None else value)
            stream.isatty = lambda: value is not None
            errors = io.StringIO()
            errors.isatty = lambda: True
            with patch("sys.stdin", stream), patch("sys.stdout", io.StringIO()) as out, patch("sys.stderr", errors):
                out.isatty = lambda: True
                if value and value.endswith("AGREE\n"):
                    ct.ensure(self.root)
                    self.assertIn("runtime/LICENSE.txt", errors.getvalue())
                    self.assertIn("Test only", errors.getvalue())
                else:
                    with self.assertRaises(ct.TermsError):
                        ct.ensure(self.root)
                    self.assertFalse(self.profile.parent.exists())
                self.assertEqual(out.getvalue(), "")
        with patch.object(ct, "_terminal", side_effect=AssertionError):
            ct.ensure(self.root, parent=object())

    def test_captured_stdout_never_waits_for_interactive_consent(self):
        self.kit()
        with patch("sys.stdin") as stdin, patch("sys.stderr") as stderr, patch("sys.stdout", io.StringIO()), \
                self.assertRaises(ct.TermsError) as raised:
            stdin.isatty.return_value = stderr.isatty.return_value = True
            stdin.readline.side_effect = AssertionError("prompted while stdout redirected")
            ct.ensure(self.root)
        self.assertEqual(raised.exception.code, "component_terms_required")

    def test_automation_gets_one_json_error_without_prompt_or_user_path(self):
        self.kit()
        terms = ct._checked(self.root)
        for args in (["env", "--json"], ["preflight", "unused", "--review", "--js"]):
            with self.subTest(args=args), patch.object(ct, "_checked", return_value=terms), \
                    patch.object(ct, "_terminal", side_effect=AssertionError), \
                    patch.object(environment, "run", side_effect=AssertionError), patch("sys.stderr", io.StringIO()) as err, \
                    patch("sys.argv", [cli.__file__, *args]), patch("sys.stdout", io.StringIO()) as out, \
                    self.assertRaises(SystemExit) as status:
                runpy.run_path(cli.__file__, run_name="__main__")
            self.assertNotEqual(status.exception.code, 0)
            self.assertEqual(json.loads(out.getvalue())["error"], "component_terms_required")
            self.assertNotIn(str(self.root), out.getvalue())
            self.assertEqual(err.getvalue(), "")

    def hidden_root(self):
        try:
            import tkinter as tk
            parent = tk.Tk()
        except (ImportError, RuntimeError):
            self.skipTest("Tk unavailable")
        except tk.TclError:
            self.skipTest("Desktop unavailable")
        parent.attributes("-alpha", 0)
        parent.withdraw()
        return parent

    @unittest.skipUnless(sys.platform == "win32", "Windows pythonw diagnostic")
    def test_silent_launch_has_native_fallback_without_repeating_a_refusal(self):
        with patch("sys.stderr", None), patch("sys.excepthook"), patch("ctypes.windll.user32.MessageBoxW") as native, \
                patch("sys.argv", [cli.__file__, "studio"]), patch.object(studio, "open_studio") as open_studio:
            open_studio.side_effect = ValueError("could not initialize")
            with self.assertRaises(ValueError) as error:
                runpy.run_path(cli.__file__, run_name="__main__")
            sys.excepthook(ValueError, error.exception, None)
            self.assertIn("runtime\\python.exe", native.call_args.args[1])
            self.assertNotIn("could not initialize", native.call_args.args[1])
            open_studio.side_effect = ct.TermsError("component_terms_declined", "declined")
            with self.assertRaises(SystemExit):
                runpy.run_path(cli.__file__, run_name="__main__")
            native.assert_called_once()

    def test_studio_stops_before_a_project_or_main_window_on_refusal(self):
        self.kit()
        parent = self.hidden_root()
        with patch("tkinter.Tk", return_value=parent), patch.object(ct, "dialog", return_value=False) as prompt, \
                patch.object(studio, "title_mark", side_effect=AssertionError), \
                patch("tkinter.messagebox.showerror", side_effect=AssertionError), self.assertRaises(ct.TermsError):
            studio.open_studio(self.root / "tools/xingshu_sdk.py", None, None, None)
        prompt.assert_called_once()
        self.assertFalse(self.profile.parent.exists())

    def test_hidden_dialog_choices_and_read_only_review(self):
        parent = self.hidden_root()
        self.addCleanup(parent.destroy)
        import tkinter as tk
        from tkinter import ttk
        self.kit()
        terms = ct._checked(self.root)

        def widgets(widget):
            yield widget
            for child in widget.winfo_children():
                yield from widgets(child)

        def inspect(win):
            win.update()
            elements = list(widgets(win))
            buttons = {w.cget("text"): w for w in elements if isinstance(w, ttk.Button)}
            views = [w for w in elements if isinstance(w, tk.Text)]
            self.assertEqual(len(views), 5)
            self.assertTrue(all(w.cget("state") == "disabled" for w in views))
            self.assertFalse(win.bind("<Return>"))
            actions = {"关闭"} if review else {"同意并继续", "不同意，退出"}
            self.assertEqual(set(buttons), actions | {"上一处", "下一处", "A−", "100%", "A+"})
            for button in buttons.values():
                self.assertGreaterEqual(button.winfo_width(), button.winfo_reqwidth())
            if choice:
                buttons[choice].invoke()
            else:
                win.tk.call(win.protocol("WM_DELETE_WINDOW"))

        for dpi in (96, 192, 240):
            parent.tk.call("tk", "scaling", dpi / 72)
            studio.style_studio(ttk.Style(parent), dpi >= 156, dpi > 198)
            for choice in ("同意并继续", "不同意，退出", "", "关闭"):
                review = choice == "关闭"
                if review:
                    parent.deiconify()
                    parent.update()
                else:
                    parent.withdraw()
                with self.subTest(dpi=dpi, choice=choice), patch.object(parent, "wait_window", side_effect=inspect), \
                        patch.object(tk.Toplevel, "deiconify", lambda w: (w.attributes("-alpha", 0), w.wm_deiconify())):
                    self.assertEqual(ct.dialog(parent, terms, review=review), choice == "同意并继续")
        self.assertFalse(self.profile.parent.exists())

    def test_find_zoom_keyboard_and_small_desktop(self):
        parent = self.hidden_root()
        self.addCleanup(parent.destroy)
        import tkinter as tk
        from tkinter import ttk
        self.kit()
        terms = ct._checked(self.root)

        def all_widgets(widget):
            for child in widget.winfo_children():
                yield child
                yield from all_widgets(child)

        def inspect(win):
            win.update()
            items = list(all_widgets(win))
            field, = [w for w in items if isinstance(w, ttk.Entry)]
            tabs, = [w for w in items if isinstance(w, ttk.Notebook)]
            buttons = {w.cget("text"): w for w in items if isinstance(w, ttk.Button)}
            views = [w for w in items if isinstance(w, tk.Text)]
            self.assertGreater(views[0].winfo_height(), 100)
            self.assertEqual([tabs.tab(i, "text") for i in range(len(tabs.tabs()))],
                             ["使用条款", "Python 许可", "Python 声明", ".NET 许可", ".NET 声明"])
            self.assertLessEqual(tabs.winfo_reqwidth(), tabs.winfo_width())
            self.assertGreaterEqual(field.winfo_width(), 60)
            for button in buttons.values():
                self.assertGreaterEqual(button.winfo_width(), button.winfo_reqwidth())
            self.assertIn("disabled", buttons["下一处"].state())
            field.insert(0, "微软")
            first = views[0].tag_ranges("hit")
            self.assertEqual(views[0].get(*first), "微软")
            # Deliver synthetic Tk key events without taking desktop focus.
            win.event_generate("<FocusIn>")
            field.focus_set()
            field.event_generate("<FocusIn>")
            win.update()
            if win.focus_get() == field:
                field.event_generate("<Return>")
                self.assertNotEqual(first, views[0].tag_ranges("hit"))
                field.event_generate("<Shift-Return>")
                self.assertEqual(first, views[0].tag_ranges("hit"))
                field.event_generate("<Escape>")
                self.assertFalse(field.get())
                tabs.event_generate("<Control-f>")
                self.assertEqual(win.focus_get(), field)
                field.insert(0, "微软")
            buttons["下一处"].invoke()
            self.assertNotEqual(first, views[0].tag_ranges("hit"))
            buttons["上一处"].invoke()
            self.assertEqual(first, views[0].tag_ranges("hit"))
            tabs.select(1)
            win.update()
            self.assertFalse(views[1].tag_ranges("hit"))
            self.assertIn("disabled", buttons["下一处"].state())
            for word in ("[-.*]", "-nocase", "TEST ONLY"):
                field.delete(0, "end")
                field.insert(0, word)
                self.assertEqual(bool(views[1].tag_ranges("hit")), word == "TEST ONLY")
            for _ in range(8):
                buttons["A+"].invoke()
            self.assertEqual(buttons["100%"].cget("text"), "150%")
            self.assertIn("disabled", buttons["A+"].state())
            buttons["100%"].invoke()
            self.assertEqual(buttons["100%"].cget("text"), "100%")
            self.assertEqual(views[1].get("1.0", "end-1c"), terms.pages[1][1])
            tabs.select(2)
            win.update()
            field.delete(0, "end")
            field.insert(0, "PYTHON_NOTICES")
            self.assertEqual(views[2].get(*views[2].tag_ranges("hit")), "PYTHON_NOTICES")
            self.assertEqual(views[2].get("1.0", "end-1c"), terms.pages[2][1])
            self.assertTrue(field.bind("<Return>"))
            self.assertTrue(win.bind("<Control-f>"))
            self.assertTrue(win.bind("<Shift-F3>"))
            win.destroy()

        parent.tk.call("tk", "scaling", 240 / 72)
        studio.style_studio(ttk.Style(parent), True, True)
        with patch.object(parent, "wait_window", side_effect=inspect), \
                patch.object(parent, "winfo_screenwidth", return_value=640), \
                patch.object(parent, "winfo_screenheight", return_value=520), \
                patch.object(tk.Toplevel, "deiconify", lambda w: (w.attributes("-alpha", 0), w.wm_deiconify())):
            self.assertFalse(ct.dialog(parent, terms))
        self.assertFalse(self.profile.parent.exists())
