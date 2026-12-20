"""Interaction tests use hidden Tk windows and temporary data. No SDK or compiler."""
import copy
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from community_sdk import visual_editor as editor
from community_sdk.visual_code import validate


def example():
    controls = []
    for kind in editor._KINDS:
        control = editor._new_control(controls, kind)
        if "key" in control:
            control["key"] = kind + "_1"  # Loaded projects keep their existing keys.
        controls.append(control)
    return dict(schema=1, controls=controls, rules=[editor._new_rule()])


class EditingTests(unittest.TestCase):
    def test_rename_propagates_only_exact_keys_and_rejects_collisions_atomically(self):
        data = example()
        toggle = data["controls"][1]
        data["controls"][5]["when"] = toggle["key"]
        rule = data["rules"][0]
        rule.update(when=toggle["key"], target=toggle["key"], action="toggle", text="")
        data["rules"].append(dict(editor._new_rule(), text=toggle["key"]))
        before = copy.deepcopy(data)
        for bad in ("A", "", "2x", "k" * 33, "quick_1", "slider_1", "a.b"):
            with self.subTest(key=bad), self.assertRaises(ValueError):
                editor._rename(data, toggle, bad)
            self.assertEqual(data, before)
        editor._rename(data, toggle, "enabled")
        self.assertEqual(len(list(editor._links(data, "enabled"))), 3)
        self.assertEqual(data["controls"][5]["when"], "enabled")
        self.assertEqual(rule["when"], "enabled")
        self.assertEqual(rule["target"], "enabled")
        self.assertEqual(data["rules"][1]["text"], "toggle_1")
        validate(data)

    def test_event_and_action_choices_keep_a_valid_rule(self):
        data = example()
        row = data["rules"][0]
        for event in ("round", "skill", "turn"):
            editor._set_rule(row, "event", event, {})
            self.assertEqual(row["text"], editor._LOG[event])
            self.assertEqual(len(editor._operators(event)), {"round": 5, "skill": 4, "turn": 1}[event])
            for op in editor._operators(event):
                editor._set_rule(row, "op", op, {})
                for action in ("toggle", "on", "off", "warn", "info"):
                    editor._set_rule(row, "action", action, {"quick_1": "快捷开关"})
                    validate(data)
                    self.assertNotEqual(bool(row["text"]), bool(row["target"]))
        self.assertEqual(row["op"], "any")

    def test_auto_keys_avoid_existing_removed_and_renamed_keys_after_reload(self):
        data = example()
        for kind in ("toggle", "quick", "slider"):
            controls = data["controls"]
            used = {c.get("key") for c in controls}
            new = editor._new_control(controls, kind)
            self.assertNotIn(new["key"], used)
            controls.append(new)
            used.add(new["key"])
            with patch.object(editor.secrets, "token_hex", side_effect=[new["key"].split("_")[1], "abcdef123456"]):
                self.assertEqual(editor._new_control(controls, kind)["key"], kind + "_abcdef123456")
            editor._rename(data, new, kind + "_old")
            used.add(new["key"])
            controls.append(editor._new_control(controls, kind))
            self.assertNotIn(controls[-1]["key"], used)
            used.add(controls.pop()["key"])
            data = json.loads(json.dumps(data))
            self.assertNotIn(editor._new_control(data["controls"], kind)["key"], used)
            validate(data)

    def test_rule_drafts_preserve_conditions_targets_and_custom_logs_without_serializing_them(self):
        data = example()
        row = data["rules"][0]
        drafts = {}

        def choose(field, value):
            editor._set_rule(row, field, value, {"quick_1": "", "toggle_1": ""}, drafts)
            validate(data)

        row.update(text="每到 {round} 轮进行测试", op="every", value=7)
        initial = copy.deepcopy(row)
        choose("op", "any")
        choose("op", "every")
        self.assertEqual(row, initial)
        choose("action", "on")
        choose("target", "toggle_1")
        choose("action", "warn")
        choose("text", "仅警告")
        choose("action", "on")
        self.assertEqual(row["target"], "toggle_1")
        choose("action", "info")
        self.assertEqual(row, initial)
        choose("event", "skill")
        choose("op", "eq")
        choose("value", 0)
        choose("text", "技能编号 {skill}")
        choose("event", "turn")
        choose("event", "round")
        self.assertEqual(row, initial)
        choose("event", "skill")
        self.assertEqual((row["op"], row["value"], row["text"]), ("eq", 0, "技能编号 {skill}"))
        choose("event", "round")
        choose("action", "warn")
        self.assertEqual(row["text"], "仅警告")


def walk(parent):
    for child in parent.winfo_children():
        yield child
        yield from walk(child)


def button(win, name):
    from tkinter import ttk
    return next(b for b in walk(win) if isinstance(b, ttk.Button) and b["text"] == name)


def reveal(win):
    win.attributes("-alpha", 0.0)
    win.deiconify()
    win.update()


@unittest.skipUnless(sys.platform == "win32", "Windows Tk interaction")
class WindowTests(unittest.TestCase):
    def open(self, dpi=96, design=None):
        try:
            import tkinter as tk
            from tkinter import ttk
        except ImportError:
            self.skipTest("Tk unavailable")
        try:
            root = tk.Tk()
        except tk.TclError:
            self.skipTest("Desktop session unavailable")
        self.addCleanup(root.destroy)
        # A regression must fail the test, never leave an invisible modal prompt.
        for name in ("showwarning", "askyesno", "askyesnocancel"):
            dialog = patch("tkinter.messagebox." + name, side_effect=AssertionError)
            dialog.start()
            self.addCleanup(dialog.stop)
        root.withdraw()
        root.overrideredirect(True)
        root.attributes("-alpha", 0.0)
        root.tk.call("tk", "scaling", dpi / 72)
        root.geometry("850x500")
        style = ttk.Style(root)
        if "clam" in style.theme_names():
            style.theme_use("clam")
        style.configure(".", font=("Microsoft YaHei UI", 10))
        style.configure("TButton", width=0, padding=(10, 3 if dpi >= 156 else 5))
        style.configure("TNotebook.Tab", padding=(16, 5 if dpi >= 156 else 7))
        self.failures, self.changes = [], []
        root.report_callback_exception = lambda *error: self.failures.append(error[1])
        self.original = design or example()
        ui = editor.Editor(root, self.original, lambda: self.changes.append(True))
        root.deiconify()
        root.update()
        return root, ui

    def test_hidden_editor_drag_reorder_rename_and_references(self):
        root, ui = self.open()
        from tkinter import messagebox, simpledialog
        panel = ui.layout
        first = panel.items.bbox(0)
        second = panel.items.bbox(1)
        for event, box in (("<ButtonPress-1>", first), ("<B1-Motion>", second), ("<ButtonRelease-1>", second)):
            panel.items.event_generate(event, x=10, y=box[1] + 3)
            root.update()
        self.assertEqual(ui.snapshot()["controls"][0]["kind"], "toggle")
        self.assertEqual(self.original["controls"][0]["kind"], "label")
        panel.select(5)
        panel._edit("when", "toggle_1")
        panel.select(0)
        with patch.object(simpledialog, "askstring", return_value="enabled"):
            panel._rename()
        self.assertEqual(ui.snapshot()["controls"][5]["when"], "enabled")
        with patch.object(messagebox, "showwarning") as warn, patch.object(messagebox, "askyesno") as confirm:
            panel.remove.invoke()
            warn.assert_called_once()
            confirm.assert_not_called()
        panel.select(5)
        with patch.object(messagebox, "askyesno", return_value=True):
            panel.remove.invoke()
        self.assertEqual(len(ui.snapshot()["controls"]), 6)
        panel.add.invoke()
        self.assertEqual(len(ui.snapshot()["controls"]), 7)
        self.assertTrue(self.changes)
        self.assertFalse(self.failures)

    def test_incomplete_values_never_reuse_previous_defaults(self):
        root, ui = self.open()
        ui.layout.select(2)
        root.update()
        value = ui.layout.variables[-1][0]
        value.set("-")
        with self.assertRaisesRegex(ValueError, "滑条"):
            ui.snapshot()
        ui.tabs.select(1)
        root.update()
        ui.tabs.select(0)
        root.update()
        self.assertEqual(ui.layout.variables[-1][0].get(), "-")
        ui.layout.variables[-1][0].set("17")
        snapshot = ui.snapshot()
        self.assertEqual(snapshot["controls"][2]["default"], 17)
        snapshot["controls"].clear()
        self.assertTrue(ui.snapshot()["controls"])
        self.assertFalse(self.failures)

    def test_scrolled_mouse_jitter_and_outside_drop_do_not_reorder(self):
        data = example()
        data["controls"] = [dict(kind="label", text=str(i)) for i in range(32)]
        data["rules"] = [dict(editor._new_rule(), text=str(i)) for i in range(32)]
        root, ui = self.open(design=data)
        for panel in (ui.layout, ui.events):
            ui.tabs.select(panel.page)
            root.update()
            items = panel.items
            items.yview(7)
            root.update()
            top = items.nearest(0)
            source = top + 1
            y = items.bbox(source)[1] + 4
            for dx, dy in ((1, 0), (0, 1), (-30, 25), (0, -100), (0, items.winfo_height())):
                items.event_generate("<ButtonPress-1>", x=10, y=y)
                root.update()
                for event in ("<B1-Motion>", "<ButtonRelease-1>"):
                    items.event_generate(event, x=10 + dx, y=y + dy)
                    root.update()
                self.assertEqual(items.nearest(0), top)
                self.assertEqual(items.curselection(), (source,))
                self.assertEqual(ui.snapshot(), data)
        self.assertFalse(self.changes)
        target = source + 2
        items.event_generate("<ButtonPress-1>", x=10, y=y)
        for event in ("<B1-Motion>", "<ButtonRelease-1>"):
            items.event_generate(event, x=10, y=items.bbox(target)[1] + 3)
            root.update()
        self.assertEqual(ui.snapshot()["rules"][target]["text"], str(source))
        self.assertEqual(len(self.changes), 1)
        self.assertFalse(self.failures)

    def test_combo_wheel_rule_hints_and_inactive_drafts(self):
        from tkinter import simpledialog, ttk
        root, ui = self.open()
        ui.tabs.select(1)
        root.update()
        panel = ui.events
        rule = panel.rows[0]
        panel._edit("text", "每到 {round} 轮进行测试")
        initial = ui.snapshot()
        combo = [w for w in panel.form.winfo_children() if isinstance(w, ttk.Combobox)][-1]
        for delta in (-120, -120, 120):
            combo.event_generate("<MouseWheel>", delta=delta)
            root.update()
        self.assertEqual(ui.snapshot(), initial)
        panel._edit("when", "toggle_1", rebuild=True)
        panel._edit("action", "on", rebuild=True)
        self.assertIn("无法开启", panel.form.winfo_children()[-1]["text"])
        panel._edit("target", "quick_1", rebuild=True)
        self.assertNotIn("无法开启", panel.form.winfo_children()[-1]["text"])
        panel._edit("action", "info", rebuild=True)
        self.assertEqual(rule["text"], initial["rules"][0]["text"])
        ui.tabs.select(0)
        root.update()
        ui.layout.select(4)
        with patch.object(simpledialog, "askstring", return_value="renamed"):
            ui.layout._rename()
        ui.tabs.select(1)
        root.update()
        panel._edit("action", "on", rebuild=True)
        self.assertEqual(ui.snapshot()["rules"][0]["target"], "renamed")
        panel._edit("action", "info", rebuild=True)
        ui.tabs.select(0)
        root.update()
        with patch("tkinter.messagebox.askyesno", return_value=True):
            ui.layout.remove.invoke()
        ui.tabs.select(1)
        root.update()
        self.assertNotIn("renamed", panel.drafts[id(rule)].values())
        panel._edit("action", "on", rebuild=True)
        self.assertEqual(ui.snapshot()["rules"][0]["target"], "toggle_1")
        panel._edit("event", "skill", rebuild=True)
        panel._edit("op", "eq", rebuild=True)
        self.assertIn("允许 0", [w["text"] for w in panel.form.winfo_children()
                               if isinstance(w, ttk.Label) and "技能 ID ·" in w["text"]][0])
        panel.variables[0][0].set("0")
        self.assertEqual(ui.snapshot()["rules"][0]["value"], 0)
        self.assertFalse(self.failures)

    def test_reset_hint_and_single_line_normalized_ribbon_preview(self):
        data = example()
        data["controls"] = [dict(kind="button", text="重置"),
                            dict(kind="banner", text="[b]" + "长" * 70, when="", scene="RoomWait"),
                            dict(kind="badge", text="我的称号过长", when="", scene="Battle")]
        root, ui = self.open(design=data)
        panel = ui.layout
        self.assertIn("没有可重置", panel.form.winfo_children()[-1]["text"])
        panel.mobile.set(True)
        panel.select(2)
        root.update()
        self.assertIn("全角", panel.form.winfo_children()[-1]["text"])
        canvas = panel.canvas
        captions = [i for i in canvas.find_all() if canvas.type(i) == "text"
                    and canvas.itemcget(i, "text").endswith("…")]
        self.assertEqual(len(captions), 2)
        self.assertTrue(canvas.itemcget(captions[0], "text").startswith("［b］"))
        for item in captions:
            x1, _, x2, _ = canvas.bbox(item)
            self.assertGreater(x1, 0)
            self.assertLess(x2, canvas.winfo_width())
            self.assertEqual(float(canvas.itemcget(item, "width")), 0)
        self.assertEqual(ui.snapshot(), data)
        self.assertFalse(self.failures)

    def test_wizard_only_accepts_current_page_input_and_reveals_focus(self):
        from tkinter import ttk
        from community_sdk import designer
        root, _ = self.open(192)
        wizard = designer.Wizard(root)
        win = wizard.win
        reveal(win)
        author = wizard.first.grid_slaves(row=1, column=1)[0]
        author.insert(0, "Test")
        author.focus_set()
        original = wizard.fields["id"].get()
        with patch.object(designer.messagebox, "showwarning") as warn:
            wizard._enter(SimpleNamespace(widget=author))
            root.update()
            self.assertTrue(wizard.second.winfo_ismapped())
            self.assertTrue(author.instate(["disabled"]))
            self.assertIsInstance(win.focus_lastfor(), ttk.Checkbutton)
            author.insert("end", "a")
            wizard._enter(SimpleNamespace(widget=author))
            self.assertEqual(wizard.fields["author"].get(), "Test")
            self.assertEqual(wizard.fields["id"].get(), original)
            self.assertIn(original, wizard.identity["text"])
            folder = wizard.second.grid_slaves(row=7, column=1)[0]
            wizard.view.yview_moveto(0)
            root.update()
            folder.event_generate("<FocusIn>")
            root.update()
            self.assertLessEqual(folder.winfo_rooty() + folder.winfo_height(),
                                 wizard.view.winfo_rooty() + wizard.view.winfo_height())
            wizard.view.yview_moveto(0)
            root.update()
            folder.event_generate("<MouseWheel>", delta=-120)
            root.update()
            self.assertGreater(wizard.view.yview()[0], 0)
            wizard.folder.set("MyFolder")
            wizard.previous()
            root.update()
            self.assertTrue(folder.instate(["disabled"]))
            self.assertIs(win.focus_lastfor(), author)
            wizard.fields["author"].set("新署名")
            wizard.advance()
            self.assertEqual(wizard.folder.get(), "MyFolder")
            with tempfile.TemporaryDirectory() as tmp:
                wizard.parent.set(tmp)
                wizard.advance()
                meta = json.loads((Path(tmp) / "MyFolder/plugin.json").read_bytes())
                self.assertEqual(meta["author"], "新署名")
                self.assertEqual(meta["id"], wizard.fields["id"].get())
            warn.assert_not_called()
        self.assertFalse(self.failures)

    def test_trial_controls_fit_small_window_for_all_event_types_at_250_percent(self):
        from tkinter import ttk
        from community_sdk import designer
        root, _ = self.open(240)

        def check(win):
            win.geometry("640x480")
            reveal(win)
            choice = next(w for w in walk(win) if isinstance(w, ttk.Combobox))
            entry = next(w for w in walk(win) if type(w) is ttk.Entry)
            for event in ("回合开始", "使用技能", "行动者切换"):
                with self.subTest(event=event):
                    choice.set(event)
                    choice.event_generate("<<ComboboxSelected>>")
                    win.update()
                    for control in (choice, entry, button(win, "触发一次"), button(win, "重置")):
                        self.assertTrue(control.winfo_ismapped())
                        self.assertGreaterEqual(control.winfo_width(), control.winfo_reqwidth())
                        self.assertLessEqual(control.winfo_x() + control.winfo_width(), control.master.winfo_width())
                    button(win, "触发一次").invoke()
                    button(win, "重置").invoke()
            button(win, "返回设计").invoke()

        with patch.object(designer, "_modal", check):
            designer._trial(root, self.original)
        self.assertFalse(self.failures)

    def test_many_switches_never_push_trial_results_below_window(self):
        import tkinter as tk
        from community_sdk import designer
        data = example()
        data["controls"] = [dict(kind="toggle", key="switch_" + "w" * 22 + str(i), text="测试" * 5, default=True)
                            for i in range(32)]
        root, _ = self.open(192, data)

        def check(win):
            win.geometry("640x480")
            reveal(win)
            trigger = button(win, "触发一次")
            self.assertGreaterEqual(trigger.winfo_width(), trigger.winfo_reqwidth())
            trigger.invoke()
            win.update()
            output = next(w for w in walk(win) if isinstance(w, tk.Text))
            self.assertIn("命中 1 条", output.get("1.0", "end"))
            self.assertGreaterEqual(output.winfo_height(), 90)
            self.assertLessEqual(output.winfo_rooty() + output.winfo_height(),
                                 win.winfo_rooty() + win.winfo_height())
            view = next(w for w in walk(win) if isinstance(w, tk.Canvas))
            last = [w for w in walk(win) if w.winfo_class() == "TCheckbutton"][-1]
            last.event_generate("<FocusIn>")
            win.update()
            self.assertLessEqual(last.winfo_rooty() + last.winfo_height(),
                                 view.winfo_rooty() + view.winfo_height())
            self.assertLessEqual(last.winfo_rootx() + last.winfo_width(),
                                 view.winfo_rootx() + view.winfo_width())
            button(win, "返回设计").invoke()

        with patch.object(designer, "_modal", check):
            designer._trial(root, data)
        self.assertFalse(self.failures)

    def test_last_save_conflict_allows_draft_export_and_does_not_report_success(self):
        from community_sdk import designer, visual_project as vp
        root, _ = self.open(240)
        with tempfile.TemporaryDirectory() as tmp:
            meta = vp.metadata("org.test.note", "姓名" * 20, "测试", "测试保存草稿", "1.0.0", ["windows"])
            initial = vp.starter()
            project = vp.create(Path(tmp) / "P", meta, initial)
            draft = Path(tmp) / "草稿.json"
            original = project / "Plugin.cs"

            def check(win):
                win.geometry("640x480")
                reveal(win)
                for name in ("返回项目", "保存并生成", "试用规则", "预览源码", "导出草稿"):
                    control = button(win, name)
                    self.assertTrue(control.winfo_ismapped())
                    self.assertGreaterEqual(control.winfo_width(), control.winfo_reqwidth())
                button(win, "保存并生成").invoke()
                button(win, "添加").invoke()
                original.write_text("// external edit", encoding="utf-8")
                button(win, "保存并生成").invoke()
                with patch.object(designer.filedialog, "asksaveasfilename",
                                  side_effect=[str(project / "design.json"), str(draft), str(draft)]):
                    button(win, "导出草稿").invoke()
                    button(win, "导出草稿").invoke()
                    button(win, "添加").invoke()
                    button(win, "导出草稿").invoke()
                button(win, "返回项目").invoke()

            with patch.object(designer, "_modal", check), patch.object(designer.messagebox, "showwarning") as warn, \
                    patch.object(designer.messagebox, "askyesnocancel", return_value=False):
                self.assertFalse(designer.design_project(root, project))
                self.assertEqual(warn.call_count, 3)
            self.assertEqual(len(json.loads(draft.read_bytes())["controls"]), len(initial["controls"]) + 1)
            self.assertEqual(vp.load(project).design, initial)
            self.assertEqual(original.read_text(encoding="utf-8"), "// external edit")
        self.assertFalse(self.failures)

    def test_missing_source_recovery_ide_guidance_and_external_edits_after_last_save(self):
        import tkinter as tk
        from tkinter import ttk
        from community_sdk import designer, visual_project as vp
        root, _ = self.open()

        def labels(win):
            return " ".join(w.cget("text") for w in walk(win) if isinstance(w, ttk.Label))

        with tempfile.TemporaryDirectory() as tmp:
            meta = vp.metadata("org.test.restore", "项目提醒", "作者", "恢复生成源码", "1.0.0", ["windows"])
            project = vp.create(Path(tmp) / "P", meta, example())
            source = project / "Plugin.cs"
            source.unlink()

            def restore(win):
                win.geometry("640x480")
                reveal(win)
                self.assertIn("缺少 Plugin.cs", labels(win))
                viewport = next(w for w in walk(win) if isinstance(w, tk.Canvas))
                items = next(w for w in walk(win) if isinstance(w, tk.Listbox))
                items.selection_clear(0, "end")
                items.selection_set(2)  # Slider properties sit inside another scroll canvas.
                items.event_generate("<<ListboxSelect>>")
                win.update()
                last = next(w for w in walk(win) if type(w) is ttk.Entry and w.get() == "50")
                last.event_generate("<FocusIn>")
                win.update()
                self.assertLessEqual(last.winfo_rootx() + last.winfo_width(),
                                     viewport.winfo_rootx() + viewport.winfo_width())
                self.assertLessEqual(last.winfo_rooty() + last.winfo_height(),
                                     viewport.winfo_rooty() + viewport.winfo_height())
                button(win, "保存并生成").invoke()
                self.assertTrue(vp.load(project).current)
                button(win, "返回项目").invoke()

            def external_edit(win):
                reveal(win)
                button(win, "保存并生成").invoke()
                self.assertIn("已同步", labels(win))
                source.write_text("// external edit", encoding="utf-8")
                button(win, "返回项目").invoke()

            def interrupted(win):
                reveal(win)
                self.assertIn("核对备份", labels(win))
                self.assertNotIn("已同步", labels(win))
                button(win, "返回项目").invoke()

            def review(win):
                reveal(win)
                self.assertIn("重新运行 ide", labels(win))
                win.destroy()

            with patch.object(designer, "_modal", restore):
                self.assertTrue(designer.design_project(root, project))
            lock = project / vp.LOCK
            lock.mkdir()
            with patch.object(designer, "_modal", interrupted):
                self.assertFalse(designer.design_project(root, project))
            lock.rmdir()
            with patch.object(designer, "_modal", external_edit):
                self.assertFalse(designer.design_project(root, project))
            with patch.object(designer, "_modal", review), \
                    patch.object(designer.environment, "editors", return_value={"VS Code": "mock"}), \
                    patch.object(designer.environment, "open_editor") as launch:
                designer.choose_editor(root, project)
                launch.assert_not_called()
        self.assertFalse(self.failures)

    def test_high_dpi_layout_preview_and_rule_widgets(self):
        root, ui = self.open(192)
        from tkinter import ttk
        layout = ui.layout
        self.assertEqual(len(layout.bounds), 7)
        old_box = layout.canvas.bbox("all")
        layout.mobile.set(True)
        layout.glass.set(True)
        layout._paint()
        self.assertGreater(layout.canvas.bbox("all")[0], old_box[0])
        self.assertEqual(layout.canvas["background"], "#142740")
        self.assertFalse(self.changes)
        ui.tabs.select(1)
        root.update()
        rules = ui.events

        def choose(index, choice):
            widgets = [w for w in rules.form.winfo_children() if isinstance(w, ttk.Combobox)]
            combo = widgets[index]
            combo.current(choice)
            combo.event_generate("<<ComboboxSelected>>")
            root.update()

        choose(1, 4)
        rules.variables[0][0].set("5")
        choose(2, 1)
        choose(3, 4)
        self.assertLessEqual(rules.form.winfo_height(), rules.viewport.winfo_height())
        self.assertEqual(ui.snapshot()["rules"][0], dict(event="round", op="every", value=5,
                         when="toggle_1", action="toggle", target="toggle_1", text=""))
        choose(0, 1)
        self.assertEqual(ui.snapshot()["rules"][0]["op"], "any")
        self.assertFalse(self.failures)

    def test_rules_only_project_empty_then_repopulate(self):
        data = example()
        data["controls"].clear()
        root, ui = self.open(design=data)
        self.assertEqual(ui.tabs.index("current"), 1)
        with patch("tkinter.messagebox.askyesno", return_value=True):
            ui.events.remove.invoke()
        with self.assertRaisesRegex(ValueError, "至少"):
            ui.snapshot()
        ui.events.add.invoke()
        root.update()
        self.assertEqual(ui.snapshot(), data)
        self.assertFalse(self.failures)


if __name__ == "__main__":
    unittest.main()
