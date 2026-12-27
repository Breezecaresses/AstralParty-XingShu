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
        guard = patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="1")
        guard.start()
        self.addCleanup(guard.stop)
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

    def open_scene(self, dpi=96, design=None):
        from tkinter import ttk
        from community_sdk import studio, visual_project
        # Portable tests must not load a developer's personal screenshots.
        local = patch("community_sdk.scene_assets.local_sources", return_value={})
        local.start()
        self.addCleanup(local.stop)
        root, ui = self.open(dpi, design or visual_project.starter(hint=True, badge=True))
        studio.style_studio(ttk.Style(root), dpi >= 156, dpi >= 192)
        ui.layout.select(3)
        ui.layout._show_scene()
        root.update()
        self.assertEqual(self.failures, [])
        self.assertEqual(ui.tabs.index("current"), 2)
        return root, ui, ui.preview

    @staticmethod
    def texts(preview):
        c = preview.canvas
        return [c.itemcget(i, "text") for i in c.find_all() if c.type(i) == "text"]

    def test_eye_uses_stable_hit_area_and_trial_does_not_edit_design(self):
        root, ui, p = self.open_scene()
        self.assertIn("留意反击", self.texts(p))
        x, y = p.hit
        p.canvas.event_generate("<Motion>", x=x, y=y)
        root.update()
        self.assertTrue(p.hover)
        p.canvas.event_generate("<Button-1>", x=x+27, y=y)
        p.canvas.event_generate("<ButtonRelease-1>", x=x+27, y=y)
        self.assertFalse(p.folded)
        p.canvas.event_generate("<Button-1>", x=x, y=y)
        self.assertFalse(p.folded)
        p.canvas.event_generate("<ButtonRelease-1>", x=x, y=y)
        root.update()
        self.assertTrue(p.folded)
        self.assertNotIn("留意反击", self.texts(p))
        self.assertIn("16 / 19", self.texts(p))
        self.assertEqual(p.hit, (x, y))
        p.legacy.set(True)
        p.paint()
        self.assertIn("留意反击", self.texts(p))
        p.covered.set(True)
        p.paint()
        self.assertIsNone(p.hit)
        self.assertTrue(p.fold.instate(["disabled"]))
        self.assertNotIn("留意反击", self.texts(p))
        p.reset()
        self.assertFalse(p.folded)
        self.assertIsNone(p.blink)
        p.list.winfo_children()[0].invoke()
        self.assertNotIn("留意反击", self.texts(p))
        p.scene.set("RoomWait")
        p.refresh()
        self.assertNotIn("出发前记得确认地图", self.texts(p))
        self.assertTrue(all(b.instate(["disabled"]) for b in p.battle_tools))
        p.reset()
        self.assertIn("出发前记得确认地图", self.texts(p))
        p.scene.set("HeroSelect")
        p.refresh()
        self.assertIn("队员", self.texts(p))
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.changes, self.failures), ([], []))

    def test_game_preview_click_tile_change_map_and_release_reader(self):
        from community_sdk import scene_assets as scenes
        root, ui, p = self.open_scene()
        if not p.art.Image:
            self.skipTest("No optional Pillow")
        # A synthetic in-memory reader, no personal preferences or game paths.
        with patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="0"), \
                patch("community_sdk.scene_assets.GameArt") as make:
            reader = make.return_value
            reader.allowed = scenes.game_images()
            reader.label, reader.error, reader.pending = "示例游戏", "", set()
            board = p.art.Image.new("RGBA", (380, 380), "#e8d0b1")
            icon = p.art.Image.new("RGBA", (100, 100), "#40c8c0")
            reader.get.side_effect = lambda key: board if "MapPreview" in key[1] else icon
            p.game = Path("selected")
            p._choose("game")
            root.update()
            make.assert_called_once_with(p.game, reader.allowed)
            self.assertTrue(p.mini_board)
            self.assertTrue(p.art.from_game)
            x, y = p.actor[:2]
            token, (px, py, _) = max(p.spaces.items(), key=lambda item: item[1][0])
            self.assertGreater(px, x+30)
            for event in ("<Motion>", "<ButtonPress-1>", "<ButtonRelease-1>"):
                p.canvas.event_generate(event, x=round(px), y=round(py))
            self.assertEqual(p.socket, token)
            self.assertEqual(p.actor[:2], (px, py))
            p.map.set("樱花小镇")
            p.board_map.event_generate("<<ComboboxSelected>>")
            root.update()
            self.assertIsNone(p.socket)
            self.assertTrue(all(k[0] == "005" for k in p.spaces))
            p.scene.set("HeroSelect")
            p.refresh()
            self.assertFalse(p.board_map.winfo_manager())
            l, t, r, b = p.cards[0]
            p.canvas.event_generate("<Motion>", x=int((l+r)/2), y=int((t+b)/2))
            self.assertIn("换人", self.texts(p))
            p.canvas.event_generate("<Leave>")
            self.assertNotIn("换人", self.texts(p))
            p.canvas.event_generate("<ButtonPress-1>", x=int((l+r)/2), y=int((t+b)/2))
            p.paint()  # A pending portrait arrives.
            p.canvas.event_generate("<ButtonRelease-1>", x=int((l+r)/2), y=int((t+b)/2))
            self.assertEqual(p.seats[0], 4)
            p.use_art.set(False)
            p.paint()
            reader.close.assert_called_once()
            self.assertIsNone(p.art.reader)
            self.assertFalse(p.art.frame)
            self.assertEqual(ui.snapshot(), self.original)
            self.assertEqual(self.failures, [])

    def test_locate_duplicate_captions_by_row_and_edit_only_on_matching_release(self):
        from community_sdk import visual_project
        design = visual_project.starter(hint=True, badge=True)
        design["controls"].append(dict(design["controls"][3], text="留意反击"))
        root, ui, p = self.open_scene(design=design)
        nav, c = p.locator, p.canvas
        self.assertEqual(nav.index, 3)
        self.assertTrue(c.find_withtag("control-marker"))
        self.assertEqual([hit.index for hit in nav.hits], [3, 4])
        first, second = nav.hits
        def pointer(hit, event):
            l, t, r, b = hit.bounds
            c.event_generate(event, x=round((l+r)/2), y=round((t+b)/2))
        pointer(first, "<ButtonPress-1>")
        pointer(second, "<ButtonRelease-1>")
        root.update()
        self.assertEqual(ui.tabs.index("current"), 2)
        pointer(second, "<Motion>")
        self.assertIn("点击编辑  05", p.note["text"])
        pointer(second, "<ButtonPress-1>")
        pointer(second, "<ButtonRelease-1>")
        root.update()
        self.assertEqual(ui.tabs.index("current"), 0)
        self.assertEqual(ui.layout.index, 4)
        self.assertEqual(ui.layout.items.curselection(), (4,))
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.changes, self.failures), ([], []))
        # A reorder keeps the selected object. Deleting it must not select its identical neighbour.
        ui.layout._move(3)
        ui.tabs.select(2)
        root.update()
        self.assertEqual(nav.index, 3)
        ui.tabs.select(0)
        root.update()
        ui.design["controls"].pop(3)
        ui.tabs.select(2)
        root.update()
        self.assertIsNone(nav.index)
        self.assertFalse(nav.edit_button.winfo_ismapped())
        self.assertFalse(c.find_withtag("control-marker"))
        self.assertFalse(self.failures)

    def test_locate_recovers_each_missing_condition_without_writing_defaults(self):
        root, ui, p = self.open_scene(192)
        nav = p.locator
        p.mobile.set(True)
        p.stats.set(True)
        p.toggle()
        p.covered.set(True)
        p.list.winfo_children()[0].invoke()
        for label in ("临时开启", "关闭弹窗", "恢复提示", "收起统计"):
            root.update()
            self.assertFalse(p.canvas.find_withtag("control-marker"))
            self.assertTrue(nav.reveal_button.winfo_ismapped())
            self.assertEqual(nav.reveal_button["text"], label)
            nav.reveal_button.invoke()
        root.update()
        self.assertFalse(nav.reveal_button.winfo_ismapped())
        self.assertTrue(p.canvas.find_withtag("control-marker"))
        self.assertIn("已显示", p.note["text"])
        self.assertTrue(p.mobile.get())
        p.reset()
        self.assertIsNone(nav.index)
        self.assertFalse(p.overrides)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.changes, self.failures), ([], []))

    def test_cross_scene_menu_badge_hit_never_swaps_seats_and_shows_clipping(self):
        root, ui, p = self.open_scene(192)
        nav = p.locator
        p.mobile.set(True)
        p.peers.set(True)
        p.warning.set(True)
        nav.menu.invoke("03*")
        root.update()
        self.assertEqual(p.scene.get(), "HeroSelect")
        self.assertEqual(nav.index, 2)
        count = len(nav.hits)
        self.assertIn(f"{count} / 4", p.note["text"])
        self.assertGreater(count, 0)
        seats = p.seats[:]
        l, t, r, b = nav.hits[0].bounds
        for event in ("<ButtonPress-1>", "<ButtonRelease-1>"):
            p.canvas.event_generate(event, x=round((l+r)/2), y=round((t+b)/2))
        root.update()
        self.assertEqual(ui.layout.index, 2)
        self.assertEqual(ui.tabs.index("current"), 0)
        self.assertEqual(p.seats, seats)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.changes)
        ui.design["controls"][1]["text"] = "确认地图" * 17
        ui.tabs.select(2)
        root.update()
        nav.menu.invoke("02*")
        root.update()
        self.assertEqual(p.scene.get(), "RoomWait")
        self.assertIn("文字已省略", p.note["text"])
        nav.edit_button.invoke()
        root.update()
        self.assertEqual(ui.layout.index, 1)
        self.assertEqual(ui.tabs.index("current"), 0)
        self.assertFalse(self.failures)

    def test_late_image_waits_for_scene_refresh_and_the_leader_stays_behind_the_piece(self):
        root, ui, p = self.open_scene()
        c = p.canvas
        for mobile in (False, True):
            p.mobile.set(mobile)
            p.moving.set(True)
            p.paint()
            items = c.find_all()
            line, = c.find_withtag("plate-leader")
            shadow, = c.find_withtag("piece-shadow")
            self.assertLess(items.index(line), items.index(shadow))
            self.assertEqual(tuple(c.coords(line)[-2:]), p.actor[:2])
        p.locator.edit_button.invoke()
        root.update()
        with patch.object(p.art, "reader") as reader, patch.object(p, "paint") as repaint:
            p._poll()
            repaint.assert_not_called()
            reader.poll.assert_not_called()
        ui.layout._move(1)
        ui.tabs.select(2)
        root.update()
        self.assertIs(p.locator.selected, ui.layout.rows[1])
        self.assertEqual(p.locator.index, 1)
        self.assertFalse(self.failures)

    def test_text_count_follows_scene_and_distinguishes_literal_ellipsis_from_clipping(self):
        root, ui, p = self.open_scene(192)
        p.locator.edit_button.invoke()
        root.update()
        page = ui.layout
        field = page.entries["text"]
        field.delete(0, "end")
        field.insert(0, "[星]…")
        self.assertIn("转为全角", page.count["text"])
        page._show_scene()
        root.update()
        self.assertIn("转为全角", p.note["text"])
        self.assertNotIn("省略", p.note["text"])
        p.locator.locate(2)
        p.locator.open_selected()
        root.update()
        field = page.entries["text"]
        field.delete(0, "end")
        field.insert(0, "选角提示语")
        self.assertEqual(page.count["text"], "5/80")
        page._edit("scene", "Battle")
        self.assertIn("游戏内省略", page.count["text"])
        self.assertIs(field, page.entries["text"])
        field.insert("end", "星" * 76)
        self.assertEqual(page.count["text"], "81/80")
        self.assertTrue(ui.issue()[1])
        self.assertEqual(len(field.get()), 81)
        ui.history()
        self.assertIn("游戏内省略", page.count["text"])
        self.assertEqual(ui.issue(), ("", False))
        ui.history()
        self.assertEqual(page.count["text"], "5/80")
        self.assertFalse(self.failures)

    def test_high_dpi_map_switches_and_static_plate_remain_accessible(self):
        from community_sdk import scene_assets as scenes
        root, ui, p = self.open_scene(240)
        if not p.art.Image:
            self.skipTest("No optional Pillow")
        with patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="0"), \
                patch("community_sdk.scene_assets.GameArt") as make:
            reader = make.return_value
            reader.allowed = scenes.game_images()
            reader.label, reader.error, reader.pending = "示例游戏", "", set()
            reader.get.return_value = p.art.Image.new("RGBA", (380, 380), "#e8d0b1")
            p.mobile.set(True)
            p.stats.set(True)
            p._choose("game")
            for geometry in ("850x500", "1110x675", "850x500"):
                root.geometry(geometry)
                root.update()
                switch = p.list.winfo_children()[0]
                self.assertTrue(p.board_map.winfo_ismapped())
                self.assertTrue(switch.winfo_ismapped())
                self.assertGreaterEqual(p.switch_area.winfo_height(), switch.winfo_height()+4)
                self.assertGreater(p.plate[1], p.stats_box[3])
                self.assertIn("收起统计", p.locator.reveal_button["text"])
            self.assertEqual(ui.snapshot(), self.original)
            self.assertFalse(self.failures)

    def test_missing_game_image_components_keeps_controls_interactive(self):
        root, ui, p = self.open_scene()
        with patch.dict("sys.modules", {"PIL": None}), patch("community_sdk.scene_assets.GameArt") as make:
            p._choose("game")
            root.update()
            make.assert_not_called()
            self.assertIn("安装说明", p.source_note.cget("text"))
            self.assertIn("留意反击", self.texts(p))
            p.toggle()
            self.assertTrue(p.folded)
            self.assertEqual(ui.snapshot(), self.original)
            self.assertEqual(self.failures, [])

    def test_schematic_tiles_keyboard_positioning_and_card_swap_are_preview_only(self):
        root, ui, p = self.open_scene()
        p.use_art.set(False)
        p.mobile.set(True)
        p.paint()
        c = p.canvas
        self.assertTrue(c.cget("takefocus"))
        p._focus(True)
        self.assertTrue(c.find_withtag("keyboard-focus"))

        def key(name, modifier=0):
            return p._key(SimpleNamespace(keysym=name, state=modifier))

        fx, fy = p.actor[:2]
        self.assertEqual(len(p.spaces), 5)
        for i in (0, 1, 3, 4):
            px, py, _ = p.spaces["sample", i]
            for event in ("<ButtonPress-1>", "<ButtonRelease-1>"):
                c.event_generate(event, x=round(px), y=round(py))
            self.assertEqual(p.socket, ("sample", i))
            self.assertEqual(p.actor[:2], (px, py))
            key("Home")
            self.assertEqual(p.actor[:2], (fx, fy))
            self.assertIsNone(p.socket)
        key("Left")
        key("Down", 1)
        self.assertAlmostEqual(p.actor[0], fx-10)
        self.assertAlmostEqual(p.actor[1], fy+1)
        key("Right", 4)
        self.assertAlmostEqual(p.actor[0], fx-10)
        key("space")
        self.assertTrue(p.folded)
        p.covered.set(True)
        p.paint()
        key("Return")
        self.assertTrue(p.folded)
        p.scene.set("HeroSelect")
        p.refresh()
        before = p.seats[:]
        key("Right")
        key("Down")
        self.assertEqual(p.highlighted, 3)
        key("space")
        self.assertEqual(p.seats[:3], before[:3])
        self.assertNotEqual(p.seats[3], before[3])
        self.assertEqual(len(set(p.seats)), 4)
        p._focus(False)
        self.assertFalse(c.find_withtag("keyboard-focus"))
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.changes, self.failures), ([], []))

    def test_transparent_piece_pixels_pass_clicks_to_the_tile_without_loading_again(self):
        from community_sdk import scene_assets as scenes
        root, ui, p = self.open_scene()
        if not p.art.Image:
            self.skipTest("No optional Pillow")
        with patch.dict("os.environ", XINGSHU_SDK_NO_GAME_ART="0"), \
                patch("community_sdk.scene_assets.GameArt") as make:
            reader = make.return_value
            reader.allowed = scenes.game_images()
            reader.label, reader.error, reader.pending = "示例游戏", "", set()
            board = p.art.Image.new("RGBA", (380, 380), "#FFEBCE")
            sprite = p.art.Image.new("RGBA", (64, 64), (0, 0, 0, 0))
            sprite.paste((50, 90, 40, 255), (20, 0, 44, 64))
            # Missing platform textures must not disable clickable map sockets.
            reader.get.side_effect = lambda token: (sprite if token[0] == "pieces" else
                                                     board if "MapPreview" in token[1] else None)
            p._choose("game")
            root.update()
            self.assertTrue(p.spaces)
            for phone in (False, True, False):
                p.mobile.set(phone)
                p.paint()
                (left, top, right, bottom), mask = p.art.piece
                self.assertEqual((right-left, bottom-top), mask.size)
                x, y = left+5, bottom-10
                p.spaces.clear()
                p.spaces["test", 0] = (x, y, 20)
                with patch.object(p.art, "source", side_effect=AssertionError):
                    self.assertEqual(p._target(SimpleNamespace(x=x, y=y)), ("test", 0))
                    self.assertEqual(p._target(SimpleNamespace(x=(left+right)//2, y=y)), "piece")
            p.use_art.set(False)
            p.paint()
            self.assertIsNone(p.art.piece)
            self.assertEqual(ui.snapshot(), self.original)
            self.assertFalse(self.failures)

    def test_narrow_statistics_yield_and_recover_with_high_dpi(self):
        root, ui, p = self.open_scene(192)
        p.stats.set(True)
        p.paint()
        self.assertIn("对局统计", self.texts(p))
        self.assertIn("留意反击", self.texts(p))
        p.mobile.set(True)
        p.paint()
        self.assertNotIn("留意反击", self.texts(p))
        self.assertIn("避让", p.note.cget("text"))
        self.assertIn("击飞", self.texts(p))
        p.stats.set(False)
        p.paint()
        self.assertIn("留意反击", self.texts(p))
        p.toggle()
        self.assertIsNotNone(p.blink)
        ui.tabs.destroy()
        root.update()
        self.assertIsNone(p.blink)
        self.assertEqual(self.failures, [])

    def test_palette_matches_preview_and_plain_restores_old_design(self):
        import tkinter as tk
        from community_sdk import visual_project
        root, ui = self.open(240, visual_project.starter(hint=True, badge=True))

        def colour(tone):
            widget = next(w for w in walk(ui.layout.form) if isinstance(w, tk.Radiobutton) and w["value"] == tone)
            widget.invoke()
            root.update()
            self.assertEqual(widget["foreground"], editor.INK[tone])

        ui.layout.select(1)
        colour("orange")
        self.assertEqual(ui.snapshot()["controls"][1]["tone"], "orange")
        colour("plain")
        self.assertEqual(ui.snapshot(), self.original)
        ui.layout.select(3)
        colour("mint")
        self.assertEqual(ui.snapshot()["controls"][3]["tone"], "mint")
        ui.layout._show_scene()
        root.update()
        c = ui.preview.canvas
        item = next(i for i in c.find_all() if c.type(i) == "text" and c.itemcget(i, "text") == "留意反击")
        self.assertEqual(c.itemcget(item, "fill"), editor.INK["mint"])
        self.assertFalse(self.failures)

    def test_dense_preview_can_recover_when_controls_are_removed(self):
        from community_sdk import visual_project
        design = visual_project.starter(hint=True, badge=True)
        design["controls"].extend(dict(design["controls"][3], text="小心反击" * 5, when="") for _ in range(20))
        root, ui, p = self.open_scene(144, design)
        self.assertTrue(p.obstructed)
        self.assertIn("名牌空间不足", p.note.cget("text"))
        self.assertNotIn("留意反击", self.texts(p))
        ui.tabs.select(0)
        root.update()
        del ui.design["controls"][4:]
        ui.tabs.select(2)
        root.update()
        self.assertFalse(p.obstructed)
        self.assertIn("留意反击", self.texts(p))
        self.assertEqual(self.failures, [])

    def test_pointer_drag_long_press_and_scene_change_do_not_toggle(self):
        root, ui, p = self.open_scene()
        c = p.canvas
        p.mobile.set(True)
        p.paint()
        x, y = p.hit
        c.event_generate("<ButtonPress-1>", x=x, y=y)
        self.assertIsNotNone(p.delay)
        c.after_cancel(p.delay)
        p._explain()
        self.assertIn("点击收起棋盘提示", self.texts(p))
        c.event_generate("<ButtonRelease-1>", x=x, y=y)
        self.assertFalse(p.folded)
        c.event_generate("<ButtonPress-1>", x=x, y=y)
        c.event_generate("<B1-Motion>", x=x-45, y=y)
        c.event_generate("<ButtonRelease-1>", x=x, y=y)
        self.assertFalse(p.folded)
        self.assertIsNone(p.delay)
        fx, fy, height, *_ = p.actor
        c.event_generate("<ButtonPress-1>", x=int(fx), y=int(fy-height/2))
        c.event_generate("<B1-Motion>", x=int(fx)+30, y=int(fy-height/2)+23)
        c.event_generate("<ButtonRelease-1>", x=int(fx)+30, y=int(fy-height/2)+23)
        self.assertAlmostEqual(p.actor[0], fx+30)
        self.assertAlmostEqual(p.actor[1], fy+23)
        p.reset()
        self.assertIsNone(p.position)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_four_seats_swap_on_release_in_a_narrow_room_and_have_independent_labels(self):
        root, ui, p = self.open_scene()
        p.mobile.set(True)
        p.scene.set("HeroSelect")
        p.refresh()
        root.update()
        self.assertEqual(len(p.cards), 4)
        self.assertEqual(self.texts(p).count("队员"), 4)
        old = p.seats[:]
        c = p.canvas
        l, t, r, b = p.cards[0]
        c.event_generate("<ButtonPress-1>", x=(l+r)//2, y=(t+b)//2)
        c.event_generate("<ButtonRelease-1>", x=(l+r)//2, y=(t+b)//2)
        self.assertNotEqual(p.seats[0], old[0])
        self.assertEqual(len(set(p.seats)), 4)
        self.assertEqual(p.seats[1:], old[1:])
        p.sample.current(1)
        p.sample.event_generate("<<ComboboxSelected>>")
        root.update()
        self.assertEqual(p.map.get(), "水乡古镇")
        p.scene.set("Battle")
        p.refresh()
        p.sample.current(2)
        p.sample.event_generate("<<ComboboxSelected>>")
        self.assertEqual(p.monster.get(), "闹钟猫头鹰")
        self.assertIn("7 / 7", self.texts(p))
        self.assertIn("+6", self.texts(p))
        self.assertEqual(p.map.get(), "水乡古镇")
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_badges_give_spare_space_to_long_labels_before_hiding_the_tail(self):
        from community_sdk.hud_preview import share_badges
        self.assertEqual(share_badges([], 200), [])
        self.assertEqual(share_badges([26, 13, 14], 105), [26, 13, 14])
        self.assertEqual(share_badges([91, 13, 91], 143), [39, 13, 39])
        self.assertEqual(share_badges([91, 13, 91], 142), [91, 13])
        self.assertEqual(share_badges([91, 91], 70), [58])

    def test_badge_tip_follows_hover_and_touch_and_never_activates_board(self):
        from community_sdk import visual_project
        design = visual_project.starter(hint=True, badge=True)
        badge = design["controls"][2]
        badge.update(scene="Battle", text="留意反击")
        for label in ("优先支援", "恢复生命", "寻找金币"):
            design["controls"].append(dict(badge, text=label))
        root, ui, p = self.open_scene(design=design)
        c = p.canvas
        for phone in (False, True):
            p.mobile.set(phone)
            p.refresh()
            root.update()
            self.assertNotIn("寻找金币", self.texts(p))
            key = next(k for k, (_, rows) in p.tag_spots.items()
                       if k.startswith("badge-0-") and rows[-1][2] == "寻找金币")
            (x, y, r, b), _ = p.tag_spots[key]
            pos = dict(x=int((x+r)/2), y=int((y+b)/2))
            c.event_generate("<Motion>", **pos)
            self.assertEqual(p.tip_target, key)
            if phone:
                self.assertIsNone(p.delay)
                c.event_generate("<ButtonPress-1>", **pos)
            self.assertIsNotNone(p.delay)
            c.after_cancel(p.delay)
            p._explain()
            self.assertIn("寻找金币", self.texts(p))
            self.assertNotIn("点击收起棋盘提示", self.texts(p))
            if phone:
                c.event_generate("<ButtonRelease-1>", **pos)
            else:
                c.event_generate("<Leave>")
            self.assertFalse(p.tip or p.folded)
            self.assertIsNone(p.socket)
            self.assertNotIn("寻找金币", self.texts(p))
        p.scene.set("HeroSelect")
        p.refresh()
        self.assertFalse(p.tag_spots)
        self.assertEqual(ui.snapshot(), design)
        self.assertFalse(self.failures)

    def test_preview_builtin_badges_use_room_slots_without_changing_project(self):
        root, ui, p = self.open_scene()
        p.scene.set("HeroSelect")
        p.refresh()
        root.update()
        self.assertFalse(p.battle_options.winfo_manager())
        self.assertEqual(p.room_options.winfo_manager(), "pack")
        self.assertNotIn("组队", self.texts(p))
        p.peers.set(True)
        p.paint()
        labels = self.texts(p)
        self.assertEqual(labels.count("组队"), 2)
        self.assertEqual(labels.count("星枢在线"), 2)
        self.assertLess(labels.index("星枢在线"), labels.index("队员"))
        p.reset()
        self.assertNotIn("组队", self.texts(p))
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_battle_badges_survive_fold_for_all_four_seats(self):
        from community_sdk import visual_project
        design = visual_project.starter(hint=True, badge=True)
        design["controls"][2]["scene"] = "Battle"
        root, ui, p = self.open_scene(design=design)
        self.assertEqual(self.texts(p).count("队员"), 4)
        p.toggle()
        self.assertEqual(self.texts(p).count("队员"), 4)
        self.assertNotIn("留意反击", self.texts(p))
        self.assertEqual(ui.snapshot(), design)
        self.assertFalse(self.failures)

    def test_hero_credit_wraps_providers_and_keeps_each_plugin_hit_on_its_own_seat(self):
        root, ui, p = self.open_scene()
        root.geometry("1110x725")
        p.peers.set(True)
        p.credit.set(True)
        p.warning.set(True)
        p.locator.locate(2)
        root.update()
        self.assertIn("低信誉风险警告", self.texts(p))
        self.assertIn("OK!", self.texts(p))
        hits = [hit for hit in p.locator.hits if hit.index == 2]
        self.assertEqual(len(hits), 4)
        for i, hit in enumerate(hits):
            l, t, r, b = hit.bounds
            left, top, right, bottom = p.cards[i]
            self.assertTrue(left < l < r < right and top < t < b < bottom)
            self.assertLess(p.canvas.bbox(f"credit-{i}")[3], t)
            # First and last seat have a second built-in badge and wrap.
            self.assertEqual(t-top, 67 if i in (0, 3) else 39)
        seats = p.seats[:]
        l, t, r, b = hits[0].bounds
        for event in ("<ButtonPress-1>", "<ButtonRelease-1>"):
            p.canvas.event_generate(event, x=(l+r)//2, y=(t+b)//2)
        root.update()
        self.assertEqual(ui.layout.index, 2)
        self.assertEqual(ui.tabs.index("current"), 0)
        self.assertEqual(p.seats, seats)
        p.reset()
        self.assertFalse(p.credit.get() or p.warning.get() or p.peers.get())
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_phone_banner_anchor_and_credit_mark_are_independent_of_top_warning(self):
        root, ui, p = self.open_scene()
        first = ui.design["controls"][1]
        ui.design["controls"].append(dict(first, scene="HeroSelect", text="确认"))
        p.mobile.set(True)
        p.credit.set(True)
        p.scene.set("HeroSelect")
        p.refresh()
        root.update()
        footer = next(hit for hit in p.locator.hits if hit.index == 4)
        self.assertEqual(footer.bounds[1], p.cards[-1][3]+6)
        self.assertEqual(footer.bounds[3]-footer.bounds[1], 28)
        self.assertTrue(p.canvas.find_withtag("credit-0"))
        self.assertNotIn("低信誉风险警告", self.texts(p))
        p.warning.set(True)
        p.scene.set("RoomWait")
        p.refresh()
        root.update()
        room = next(hit for hit in p.locator.hits if hit.index == 1)
        self.assertEqual(room.bounds[1], 42+78+6)
        self.assertLess(room.bounds[3], p.cards[0][1])
        p.credit.set(False)
        p.paint()
        self.assertFalse(p.canvas.find_withtag("credit-0"))
        self.assertIn("低信誉风险警告", self.texts(p))
        ui.design["controls"].pop()
        p.reset()
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_fork_arrows_and_ranks_follow_eye_and_overlay_without_changing_map_or_design(self):
        root, ui, p = self.open_scene()
        root.geometry("1110x725")
        root.update()
        self.assertFalse(p.canvas.find_withtag("fork-arrows"))
        state = p.map.get(), p.socket, p.position
        p.status_menu.invoke("模拟分叉箭头")
        for mobile in (False, True):
            p.mobile.set(mobile)
            p.paint()
            root.update()
            self.assertIsNotNone(p.fork_origin)
            self.assertIn("仅为示例", p.source_note["text"])
            ranks = p.canvas.find_withtag("fork-rank")
            self.assertEqual([p.canvas.itemcget(item, "text") for item in ranks], ["1", "2", "3"])
            p.toggle()
            self.assertTrue(p.folded)
            self.assertIsNone(p.fork_origin)
            self.assertFalse(p.canvas.find_withtag("fork-arrows"))
            p.toggle()
            self.assertEqual(len(p.canvas.find_withtag("fork-rank")), 3)
        p.status_menu.invoke("显示箭头序号")
        self.assertFalse(p.canvas.find_withtag("fork-rank"))
        self.assertEqual(len(p.canvas.find_withtag("fork-arrows")), 3)
        p.covered.set(True)
        p.paint()
        self.assertFalse(p.canvas.find_withtag("fork-arrows"))
        self.assertEqual((p.map.get(), p.socket, p.position), state)
        p.reset()
        self.assertFalse(p.forks.get())
        self.assertTrue(p.fork_ranks.get())
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_room_banners_keep_anchor_and_yield_to_credit_warning(self):
        root, ui, p = self.open_scene()
        root.geometry("1110x725")
        p.scene.set("RoomWait")
        p.refresh()
        root.update()
        def line_y(text):
            return next(p.canvas.coords(i)[1] for i in p.canvas.find_all()
                        if p.canvas.type(i) == "text" and p.canvas.itemcget(i, "text") == text)
        first = ui.design["controls"][1]
        start = line_y(first["text"])
        ui.design["controls"].append(dict(first, text="检查第二条横幅", tone="gold"))
        p.paint()
        self.assertEqual(line_y(first["text"]), start)
        self.assertEqual(line_y("检查第二条横幅"), start+38)
        p.mobile.set(True)
        p.warning.set(True)
        p.paint()
        self.assertIn("低信誉风险警告", self.texts(p))
        self.assertGreaterEqual(line_y(first["text"])-16, 42+18+60+6)
        self.assertEqual(line_y("检查第二条横幅"), line_y(first["text"])+38)
        ui.design["controls"].pop()
        p.reset()
        self.assertFalse(p.warning.get())
        self.assertNotIn("低信誉风险警告", self.texts(p))
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_desktop_tooltips_switch_instantly_until_warm_window_expires(self):
        root, ui, p = self.open_scene()
        def point(key):
            (x, y, r, b), *_ = p.plate_spots[key]
            p.canvas.event_generate("<Motion>", x=int((x+r)/2), y=int((y+b)/2))
        with patch("community_sdk.hud_preview.time.monotonic", return_value=200) as clock:
            point("cooldown")
            self.assertIsNotNone(p.delay)
            p.canvas.after_cancel(p.delay)
            p._explain()
            point("coins")
            self.assertTrue(p.tip)
            self.assertIsNone(p.delay)
            p.canvas.event_generate("<Leave>")
            clock.return_value += .41
            point("odds")
            self.assertIsNotNone(p.delay)
            self.assertFalse(p.tip)
            p.reset()
        self.assertFalse(self.failures)

    def test_tape_grows_to_the_right_and_nameplate_spots_follow_touch_and_fold(self):
        root, ui, p = self.open_scene()
        c = p.canvas
        left, _, right, _ = p.tape_box
        row = ui.design["controls"][3]
        before = row["text"]
        row["text"] = "留意反击与陷阱"
        p.paint()
        self.assertEqual(p.tape_box[0], left)
        self.assertGreater(p.tape_box[2], right)
        row["text"] = before
        p.paint()
        for token in ("head", "cooldown", "odds", "coins", "target"):
            (x, y, r, b), title, _, note = p.plate_spots[token]
            pos = dict(x=int((x+r)/2), y=int((y+b)/2))
            c.event_generate("<Motion>", **pos)
            self.assertEqual(p.tip_target, token)
            if p.delay is not None:
                c.after_cancel(p.delay)
                p._explain()
            self.assertTrue(p.tip)
            self.assertIn(title, self.texts(p))
            self.assertIn(note, self.texts(p))
        p.mobile.set(True)
        p.refresh()
        (x, y, r, b), title, *_ = p.plate_spots["coins"]
        pos = dict(x=int((x+r)/2), y=int((y+b)/2))
        c.event_generate("<ButtonPress-1>", **pos)
        self.assertIsNotNone(p.delay)
        c.after_cancel(p.delay)
        p._explain()
        self.assertTrue(p.held)
        self.assertIn(title, self.texts(p))
        c.event_generate("<ButtonRelease-1>", **pos)
        self.assertFalse(p.tip or p.folded)
        self.assertIsNone(p.socket)
        p.toggle()
        self.assertFalse(p.plate_spots)
        self.assertIsNone(p.tip_target)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertFalse(self.failures)

    def test_target_paper_changes_ink_and_explains_the_red_warning_on_touch(self):
        root, ui, p = self.open_scene(240)
        c = p.canvas
        for button in p.target_buttons + p.battle_tools:
            self.assertGreaterEqual(button.winfo_width(), button.winfo_reqwidth())
            self.assertLessEqual(button.winfo_x()+button.winfo_width(), button.master.winfo_width())
        self.assertGreater(p.switch_area.winfo_height(), 1)
        self.assertEqual(c.itemcget("target-paper", "fill"), "#FFFFFF")
        self.assertIn("米米", p.plate_spots["target"][3])
        p.mobile.set(True)
        p.target_buttons[1].invoke()
        self.assertEqual(c.itemcget("target-paper", "fill"), "#F0323C")
        (l, t, r, b), title, _, note = p.plate_spots["target"]
        self.assertIn("自己", title)
        self.assertIn("派德曼", note)
        self.assertIn("红底表示它可能攻击你", note)
        self.assertEqual([c.itemcget(i, "fill") for i in c.find_overlapping(l, t, r, b)
                          if c.type(i) == "text" and c.itemcget(i, "text") in ("6", "格")], ["white", "white"])
        pos = dict(x=(l+r)//2, y=(t+b)//2)
        c.event_generate("<ButtonPress-1>", **pos)
        c.after_cancel(p.delay)
        p._explain()
        self.assertTrue(p.held)
        self.assertIn(note, self.texts(p))
        c.event_generate("<ButtonRelease-1>", **pos)
        self.assertIsNone(p.socket)
        p.toggle()
        self.assertFalse(c.find_withtag("target-paper"))
        p.toggle()
        p.covered.set(True)
        p.paint()
        self.assertFalse(c.find_withtag("target-paper"))
        p.covered.set(False)
        p.paint()
        self.assertEqual(c.itemcget("target-paper", "fill"), "#F0323C")
        p.reset()
        self.assertFalse(p.target_me.get())
        self.assertEqual(c.itemcget("target-paper", "fill"), "#FFFFFF")
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_target_portrait_tracks_the_selected_seat_after_swapping_heroes(self):
        from community_sdk.scene_assets import ROLES
        root, ui, p = self.open_scene()
        p.target_buttons[1].invoke()
        p.scene.set("HeroSelect")
        p.refresh()
        root.update()
        l, t, r, b = p.cards[1]
        for event in ("<ButtonPress-1>", "<ButtonRelease-1>"):
            p.canvas.event_generate(event, x=(l+r)//2, y=(t+b)//2)
        self.assertNotEqual(p.seats[1], 1)
        name, _, pixel, _ = ROLES[p.seats[1]]
        p.scene.set("Battle")
        with patch.object(p.art, "draw", return_value=False) as draw:
            p.refresh()
            self.assertIn(name, p.plate_spots["target"][3])
            self.assertTrue(any(call.args[:2] == ("catalog", pixel) and call.args[4:6] == (28, 28)
                                for call in draw.call_args_list))
            draw.reset_mock()
            p.target_buttons[0].invoke()
            self.assertTrue(any(call.args[:2] == ("pieces", "px108") for call in draw.call_args_list))
        self.assertIn("队友", p.plate_spots["target"][1])
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_moving_monster_roll_has_distinct_steps_and_dice_tips(self):
        root, ui, p = self.open_scene()
        c = p.canvas
        self.assertIsNone(p.walk_box)
        p.target_buttons[1].invoke()
        next(b for b in p.battle_tools if b["text"] == "模拟移动").invoke()
        self.assertEqual(c.itemcget("target-paper", "fill"), "#F0323C")
        self.assertEqual(c.itemcget("steps-paper", "fill"), "#B9EC5C")
        self.assertEqual(c.itemcget("dice-paper", "fill"), "#FFFFFF")
        self.assertEqual(len(c.find_withtag("die-pip")), 7)
        self.assertEqual(p.walk_box[1], p.plate_spots["target"][0][1])
        for key, title, note in (("steps", "还可移动 3 步", "本次共 7 步"), ("dice", "骰子点数 2 + 5", "合计 7 点")):
            (l, t, r, b), *_ = p.plate_spots[key]
            c.event_generate("<Motion>", x=(l+r)//2, y=(t+b)//2)
            self.assertEqual(p.tip_target, key)
            if p.delay is not None:
                c.after_cancel(p.delay)
                p._explain()
            self.assertIn(title, self.texts(p))
            self.assertIn(note, self.texts(p))
        p.toggle()
        self.assertFalse(p.tip or p.walk_box or c.find_withtag("die-pip"))
        p.toggle()
        self.assertIn("steps", p.plate_spots)
        p.covered.set(True)
        p.paint()
        self.assertFalse(p.walk_box or p.plate_spots)
        p.reset()
        self.assertFalse(p.moving.get() or p.walk_box)
        self.assertNotIn("dice", p.plate_spots)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_movement_tips_avoid_the_entire_strip_and_monster_on_wide_boards(self):
        root, ui, p = self.open_scene()
        root.geometry("1140x720")
        root.update()
        p.moving.set(True)
        p.position = (.53, .78)
        for key in ("target", "steps", "dice"):
            p.tip_target, p.tip = key, True
            p.paint()
            fx, fy, size, x, y, w, h = p.actor
            l, t, r, b = p.plate_tip_box
            self.assertTrue(x <= l < r <= x+w and y <= t < b <= y+h)
            for a, d, e, f in (p.plate, *p.reserved, (fx-.68*size, fy-size, fx+.68*size, fy+3)):
                self.assertTrue(l >= e or r <= a or b <= d or t >= f, key)
        p.reset()
        self.assertIsNone(p.plate_tip_box)
        self.assertEqual(self.failures, [])

    def test_walk_fits_small_windows_and_long_press_does_not_move_the_piece(self):
        root, ui, p = self.open_scene()
        root.geometry("800x480")
        root.update()
        c = p.canvas
        p.moving.set(True)
        for mobile, stats in ((False, True), (True, False), (True, True)):
            p.mobile.set(mobile)
            p.stats.set(stats)
            p.refresh()
            root.update()
            _, _, _, x, y, w, h = p.actor
            left, top, right, bottom = p.walk_box
            self.assertTrue(x <= left < right <= x+w and y <= top < bottom <= y+h)
            for l, t, r, b in p.reserved:
                if (l, t, r, b) != p.walk_box:
                    self.assertTrue(r <= left or l >= right or b <= top or t >= bottom)
            if not mobile:
                continue
            (l, t, r, b), title, *_ = p.plate_spots["dice"]
            pos = dict(x=(l+r)//2, y=(t+b)//2)
            p.spaces[("017", 5)] = (pos["x"], pos["y"], 32)
            c.event_generate("<ButtonPress-1>", **pos)
            self.assertEqual(p.pressed, "plate")
            c.after_cancel(p.delay)
            p._explain()
            self.assertTrue(p.held)
            self.assertIn(title, self.texts(p))
            c.event_generate("<ButtonRelease-1>", **pos)
            self.assertFalse(p.tip or p.folded or p.socket)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_skill_menu_matches_rounds_check_cross_and_unknown_without_changing_the_project(self):
        root, ui, p = self.open_scene(240)
        c = p.canvas
        self.assertGreaterEqual(p.fold.winfo_width(), p.fold.winfo_reqwidth())
        self.assertGreater(p.switch_area.winfo_height(), 1)
        self.assertEqual([c.itemcget(i, "outline") for i in c.find_withtag("dial-round")],
                         ["#FFC83D", "#FFC83D", "#6A6482"])
        p.status_menu.invoke("本轮刚使用")
        self.assertTrue(all(c.itemcget(i, "outline") == "#6A6482" for i in c.find_withtag("dial-round")))
        self.assertIn("还剩 3 轮", p.plate_spots["cooldown"][1])
        self.assertIn("本轮刚使用过", p.plate_spots["cooldown"][3])
        p.status_menu.invoke("已冷却完毕")
        self.assertEqual(c.itemcget("dial-face", "fill"), "#6BE65A")
        self.assertFalse(c.find_withtag("dial-round"))
        (l, t, r, b), *_ = p.plate_spots["cooldown"]
        c.event_generate("<Motion>", x=(l+r)//2, y=(t+b)//2)
        c.after_cancel(p.delay)
        p._explain()
        self.assertIn("技能已冷却完毕", self.texts(p))
        p.status_menu.invoke("本轮不可用")
        self.assertFalse(p.tip)
        self.assertEqual(c.itemcget("dial-blocked", "outline"), "#F0323C")
        self.assertEqual(p.plate_spots["cooldown"][1], "本轮无法使用技能")
        p.status_menu.invoke("冷却数据未知")
        self.assertIn("?", self.texts(p))
        self.assertEqual(p.plate_spots["cooldown"][3], "尚未收到这只怪物的冷却数据")
        p.reset()
        self.assertEqual(p.skill.get(), "cooling")
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_nameplate_number_and_unit_fit_their_cells_at_both_widths(self):
        root, ui, p = self.open_scene()
        c = p.canvas
        for mobile in (False, True):
            p.mobile.set(mobile)
            p.counter.set(True)
            p.paint()
            for tag, key, expected in (("strip-index", "head", ["1", "号"]), ("strip-odds", "odds", ["33", "%"])):
                pair = c.find_withtag(tag)
                self.assertEqual([c.itemcget(i, "text") for i in pair], expected)
                first, unit = pair
                self.assertGreater(c.coords(unit)[1], c.coords(first)[1])
                x, y, r, b = c.bbox(tag)
                left, top, right, bottom = p.plate_spots[key][0]
                self.assertTrue(left-1 <= x < r <= right+1 and top-1 <= y < b <= bottom+1, (key, c.bbox(tag)))
        self.assertEqual(ui.snapshot(), self.original)

    def test_counter_sign_and_long_press_avoid_eye_stats_and_dice_in_a_small_window(self):
        root, ui, p = self.open_scene()
        root.geometry("800x480")
        root.update()
        c = p.canvas
        p.mobile.set(True)
        p.position = (.95, .75)
        p.status_menu.invoke("已冷却完毕")
        p.status_menu.invoke("可以反击")
        self.assertTrue(p.counter.get())
        self.assertEqual(p.skill.get(), "ready")
        for stats, moving in ((False, False), (True, False), (True, True)):
            p.stats.set(stats)
            p.moving.set(moving)
            p.refresh()
            self.assertTrue(c.find_withtag("counter-sign"))
            (l, t, r, b), *_ = p.plate_spots["counter"]
            _, _, _, x, y, w, h = p.actor
            self.assertTrue(x <= l < r <= x+w and y <= t < b <= y+h)
            self.assertGreater(l, p.plate_spots["coins"][0][2])
            for a, d, e, f in p.reserved:
                self.assertTrue(l >= e or r <= a or b <= d or t >= f)
            pos = dict(x=(l+r)//2, y=(t+b)//2)
            c.event_generate("<ButtonPress-1>", **pos)
            self.assertEqual(p.tip_target, "counter")
            c.after_cancel(p.delay)
            p._explain()
            self.assertIn("可以反击", self.texts(p))
            self.assertIn("受到攻击后，它可以向攻击者反击。", self.texts(p))
            c.event_generate("<ButtonRelease-1>", **pos)
            self.assertFalse(p.tip or p.folded or p.socket)
        p.mobile.set(False)
        p.moving.set(False)
        p.position = (.05, .75)
        p.refresh()
        (l, t, r, b), *_ = p.plate_spots["counter"]
        self.assertTrue(r <= p.stats_box[0] or t >= p.stats_box[3])
        p.toggle()
        self.assertFalse(c.find_withtag("counter-sign") or p.plate_spots)
        p.toggle()
        self.assertIn("counter", p.plate_spots)
        p.covered.set(True)
        p.paint()
        self.assertFalse(c.find_withtag("counter-sign") or p.plate_spots)
        p.reset()
        self.assertFalse(p.counter.get())
        self.assertNotIn("counter", p.plate_spots)
        self.assertEqual(ui.snapshot(), self.original)
        self.assertEqual((self.failures, self.changes), ([], []))

    def test_press_nameplate_and_keep_players_when_plugin_labels_turn_off(self):
        from community_sdk import visual_project
        design = visual_project.starter(hint=True, badge=True)
        design["controls"][2]["scene"] = "Battle"
        root, ui, p = self.open_scene(design=design)
        p.list.winfo_children()[0].invoke()
        self.assertNotIn("队员", self.texts(p))
        self.assertIn("米米", self.texts(p))
        l, t, r, b = p.plate
        x, y = (l+r)//2, t+10
        p.spaces[("017", 5)] = (x, y, 35)
        p.canvas.event_generate("<ButtonPress-1>", x=x, y=y)
        self.assertEqual(p.pressed, "plate")
        self.assertIn("攻 4", self.texts(p))
        self.assertIn("防 1", self.texts(p))
        p.canvas.event_generate("<ButtonRelease-1>", x=x, y=y)
        self.assertIsNone(p.socket)
        self.assertNotIn("攻 4", self.texts(p))
        self.assertEqual(ui.snapshot(), design)
        self.assertFalse(self.failures)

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
        self.assertEqual(len(ui.snapshot()["controls"]), len(editor._KINDS) - 1)
        panel.add.invoke()
        self.assertEqual(len(ui.snapshot()["controls"]), len(editor._KINDS))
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

    def test_history_coalesces_typing_keeps_incomplete_numbers_and_drops_redo_on_edit(self):
        root, ui = self.open()
        panel = ui.layout
        original = ui.snapshot()
        with patch.object(editor.time, "monotonic", return_value=100):
            entry = panel.entries["text"]
            entry.delete(0, "end")
            for char in "准备出发":
                entry.insert("end", char)
        self.assertEqual(len(ui.past), 1)
        with patch.object(editor.time, "monotonic", return_value=102):
            entry.insert("end", "！")
        self.assertEqual(len(ui.past), 2)
        ui.history()
        self.assertEqual(panel.entries["text"].get(), "准备出发")
        ui.history()
        self.assertEqual(ui.snapshot(), original)
        ui.history(True)
        self.assertEqual(panel.entries["text"].get(), "准备出发")
        panel.select(2)
        panel.variables[-1][0].set("-")
        self.assertFalse(ui.future)
        with self.assertRaisesRegex(ValueError, "滑条"):
            ui.snapshot()
        ui.history()
        self.assertEqual(panel.entries["default"].get(), "50")
        ui.history(True)
        self.assertEqual(panel.entries["default"].get(), "-")
        ui.history()
        ui.history()
        self.assertEqual(ui.snapshot(), original)
        self.assertFalse(self.failures)

    def test_history_restores_references_and_hidden_event_drafts_as_one_edit(self):
        from tkinter import simpledialog, messagebox
        data = example()
        data["controls"][5]["when"] = "toggle_1"
        data["rules"][0].update(action="on", target="toggle_1", when="toggle_1", text="")
        root, ui = self.open(design=data)
        ui.tabs.select(1)
        root.update()
        rule = ui.events.rows[0]
        ui.events._edit("action", "warn", rebuild=True)
        ui.tabs.select(0)
        root.update()
        panel = ui.layout
        panel.select(1)
        with patch.object(simpledialog, "askstring", return_value="renamed"):
            panel._rename()
        self.assertEqual(rule["when"], "renamed")
        self.assertEqual(panel.rows[5]["when"], "renamed")
        self.assertEqual(ui.events.drafts[id(rule)]["target", "round", "on"], "renamed")
        self.assertEqual(len(ui.past), 2)
        with patch.object(messagebox, "showwarning") as warn:
            panel._remove()
            warn.assert_called_once()
        self.assertEqual(len(ui.past), 2)
        ui.history()
        self.assertEqual(rule["when"], "toggle_1")
        self.assertEqual(ui.events.drafts[id(rule)]["target", "round", "on"], "toggle_1")
        ui.history()
        root.update()
        self.assertEqual(ui.tabs.index("current"), 1)
        self.assertEqual(ui.snapshot(), data)
        ui.history(True)
        ui.history(True)
        root.update()
        self.assertEqual(ui.tabs.index("current"), 0)
        ui.tabs.select(1)
        root.update()
        ui.events._edit("action", "on", rebuild=True)
        self.assertEqual(ui.snapshot()["rules"][0]["target"], "renamed")
        self.assertFalse(self.failures)

    def test_history_recovers_removed_located_label_and_its_order_across_tabs(self):
        from tkinter import messagebox
        root, ui, p = self.open_scene()
        row = p.locator.selected
        p.locator.edit_button.invoke()
        root.update()
        ui.layout._move(1)
        with patch.object(messagebox, "askyesno", return_value=True):
            ui.layout.remove.invoke()
        self.assertNotIn(row, ui.layout.rows)
        ui.history()
        self.assertIs(ui.layout.rows[1], row)
        self.assertEqual(ui.layout.index, 1)
        ui.tabs.select(2)
        root.update()
        self.assertEqual(p.locator.index, 1)
        ui.history()
        root.update()
        self.assertEqual(ui.tabs.index("current"), 0)
        self.assertIs(ui.layout.rows[3], row)
        self.assertEqual(ui.snapshot(), self.original)
        ui.history(True)
        ui.history(True)
        self.assertNotIn(row, ui.layout.rows)
        self.assertFalse(self.failures)

    def test_inline_issues_navigate_across_tabs_and_do_not_change_files_or_steal_typing_focus(self):
        from community_sdk import designer, visual_project as vp
        root, _ = self.open(240)
        with tempfile.TemporaryDirectory() as tmp:
            meta = vp.metadata("org.test.issues", "校验", "测试", "测试定位", "1.0.0", ["windows"])
            project = vp.create(Path(tmp) / "新项目", meta, example())
            original = vp.load(project).original
            holder = []

            def create_editor(*args):
                result = editor.Editor(*args)
                holder.append(result)
                return result

            def check(win):
                win.geometry("640x480")
                reveal(win)
                ui, = holder
                viewport = ui.tabs.master.master

                def check_focus(entry):
                    self.assertIs(win.focus_lastfor(), entry)
                    for axis in ("x", "y"):
                        offset = getattr(entry, "winfo_root" + axis)() - getattr(viewport, "winfo_root" + axis)()
                        dimension = "winfo_width" if axis == "x" else "winfo_height"
                        self.assertGreaterEqual(offset, 0)
                        self.assertLessEqual(offset + getattr(entry, dimension)(), getattr(viewport, dimension)())

                locate = button(win, "定位问题")
                self.assertFalse(locate.winfo_ismapped())
                original_height = viewport.winfo_height()
                page = ui.layout
                page.select(2)
                field = page.entries["default"]
                field.focus_set()
                field.delete(0, "end")
                field.insert(0, "-")
                win.update()
                self.assertTrue(locate.winfo_ismapped())
                self.assertGreaterEqual(locate.winfo_width(), locate.winfo_reqwidth())
                self.assertIs(field, page.entries["default"])
                self.assertIs(win.focus_lastfor(), field)
                self.assertTrue(ui.issue()[0].startswith("控件 3 的默认值"))
                self.assertEqual(original_height, viewport.winfo_height())
                ui.tabs.select(1)
                win.update()
                ui.events.entries["text"].insert("end", "{turn}")
                win.update()
                self.assertEqual(ui.tabs.index("current"), 1)
                locate.invoke()
                win.update()
                self.assertEqual((ui.tabs.index("current"), page.index), (0, 2))
                check_focus(page.entries["default"])
                self.assertEqual(page.entries["default"].get(), "-")
                page.entries["default"].delete(0, "end")
                page.entries["default"].insert(0, "50")
                self.assertIn("规则 1", ui.issue()[0])
                with patch.object(designer.messagebox, "showwarning") as warn:
                    button(win, "保存并生成").invoke()
                    warn.assert_called_once()
                win.update()
                self.assertEqual(ui.tabs.index("current"), 1)
                check_focus(ui.events.entries["text"])
                self.assertEqual(vp.load(project).original, original)
                ui.events.entries["text"].delete(len("回合 {round}"), "end")
                win.update()
                self.assertFalse(locate.winfo_ismapped())
                self.assertEqual(ui.snapshot(), example())
                button(win, "返回项目").invoke()

            with patch.object(designer, "_modal", check), patch.object(designer, "Editor", create_editor):
                self.assertFalse(designer.design_project(root, project))
            self.assertEqual(vp.load(project).original, original)
        self.assertFalse(self.failures)

    def test_history_buttons_track_real_save_boundaries_without_touching_files_on_undo(self):
        from community_sdk import designer, visual_project as vp
        root, _ = self.open(240)
        with tempfile.TemporaryDirectory() as tmp:
            meta = vp.metadata("org.test.edits", "提示", "测试", "测试撤销", "1.0.0", ["windows"])
            project = vp.create(Path(tmp) / "新项目", meta, vp.starter())

            def check(win):
                win.geometry("640x480")
                reveal(win)
                undo, redo = button(win, "撤销"), button(win, "重做")
                for widget in (undo, redo, button(win, "返回项目")):
                    self.assertGreaterEqual(widget.winfo_width(), widget.winfo_reqwidth())
                self.assertTrue(undo.instate(["disabled"]) and redo.instate(["disabled"]))
                button(win, "添加").invoke()
                self.assertFalse(undo.instate(["disabled"]))
                button(win, "保存并生成").invoke()
                saved = vp.load(project)
                undo.invoke()
                self.assertTrue(undo.instate(["disabled"]))
                self.assertFalse(redo.instate(["disabled"]))
                self.assertEqual(vp.load(project).original, saved.original)
                redo.invoke()
                self.assertTrue(redo.instate(["disabled"]))
                button(win, "返回项目").invoke()

            with patch.object(designer, "_modal", check), patch.object(designer.messagebox, "askyesnocancel") as ask:
                self.assertTrue(designer.design_project(root, project))
                ask.assert_not_called()
        self.assertFalse(self.failures)

    def test_list_resize_fits_long_names_without_losing_selection_or_the_current_entry(self):
        root, ui = self.open(192)
        page = ui.layout
        page.select(5)
        entry = page.entries["text"]
        entry.delete(0, "end")
        entry.insert(0, "检查地图" * 17)
        entry.icursor(2)
        before = ui.snapshot()
        lengths = []
        for geometry in ("850x500", "1200x600", "850x500"):
            root.geometry(geometry)
            root.update()
            label = page.items.get(5)
            self.assertTrue(label.endswith("…"))
            self.assertLess(page.items.bbox(5)[2], page.items.winfo_width())
            lengths.append(len(label))
            self.assertEqual(page.items.curselection(), (5,))
            self.assertIs(entry, page.entries["text"])
            self.assertEqual(entry.index("insert"), 2)
            self.assertEqual(ui.snapshot(), before)
        self.assertLess(lengths[0], lengths[1])
        self.assertEqual(lengths[0], lengths[2])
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
            folder = wizard.second.grid_slaves(row=len(wizard.modules) + 2, column=1)[0]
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
            view = next(w for w in walk(win) if isinstance(w, tk.Canvas) and w.cget("xscrollcommand"))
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
                viewport = next(w for w in walk(win) if isinstance(w, tk.Canvas) and w.cget("xscrollcommand"))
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
        self.assertEqual(len(layout.bounds), len(editor._KINDS))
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
