"""Static local art and layout tests. Never read an actual preference or run Unity."""
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from community_sdk import scene_assets as scenes, scene_layout as layout, workspace


class SceneLayout(unittest.TestCase):
    def test_banner_anchors_and_clearance_match_the_host(self):
        self.assertEqual(layout.banner_anchor(False, 400, 96, 324), 76)
        self.assertEqual(layout.banner_anchor(True, 400, 96, 324), 34)
        self.assertEqual(layout.banner_anchor(True, 400, 32, 324), 3)
        self.assertEqual(layout.banner_anchor(True, 400, 20, 300), 306)
        self.assertEqual(layout.banner_anchor(True, 400, 20, 365), 6)
        self.assertEqual(layout.banner_anchor(True, 400, 96, 324, 78), 84)
        short = layout.room_layout(370, 291, True, 1)
        self.assertEqual(short.banners, (short.cards[-1][3]+6,))
        self.assertEqual(layout.room_layout(370, 283, False, 1, 78, True).banners, (84,))

    def test_credit_flow_wraps_only_in_hero_select_and_never_partially_draws_a_row(self):
        credit = layout.credit_rect(240, True, False)
        self.assertEqual(credit, (64, 8, 230, 34))
        widths = [48, 70, 80]
        flow = list(layout.card_badges(240, 91, widths, True, credit, False))
        self.assertEqual(flow, [(64, 39, 112, 63), (118, 39, 188, 63), (64, 67, 144, 91)])
        self.assertEqual(list(layout.card_badges(240, 90, widths, True, credit, False)), flow[:2])
        vertical = [(182, 8, 230, 34), (160, 38, 230, 64), (150, 68, 230, 94)]
        for hero, mark in ((True, None), (False, None), (False, layout.credit_rect(240, False, False))):
            self.assertEqual(list(layout.card_badges(240, 94, widths, hero, mark, False)), vertical)
        compact = layout.credit_rect(174, True, True)
        long_text = next(layout.card_badges(174, 85, [330], True, compact, True))
        self.assertEqual(long_text, (compact[0], compact[3]+5, 164, compact[3]+25))

    def test_waiting_card_shares_top_edge_between_portrait_credit_and_badge(self):
        self.assertEqual(layout.credit_rect(382, False, False), (130, 6, 266, 34))
        for width in (176, 198, 205, 244, 276, 382, 475, 600):
            mark = layout.credit_rect(width, False, True)
            self.assertGreaterEqual(mark[0], 40)
            badge = next(layout.card_badges(width, 46, [98], False, mark, True))
            self.assertGreaterEqual(badge[0], mark[2]+4)
            self.assertTrue(badge[0] < badge[2] <= width-10)

    def test_banner_stack_stays_clear_of_seats_and_credit_warning_at_breakpoints(self):
        from itertools import product

        widths = (291, 370, 499, 500, 568, 590, 591, 828, 1100)
        heights = (229, 270, 291, 329, 330, 391, 516, 670)
        flags = (False, True)
        for w, h, hero, credit, warning, n in product(widths, heights, flags, flags, flags, range(7)):
            end = (78 if w < 500 else 60) if warning else 0
            grid = layout.room_layout(w, h, hero, n, end, credit)
            self.assertEqual(len(grid.cards), 4)
            self.assertLessEqual(len(grid.banners), n)
            self.assertEqual(grid.banner_height, 28 if hero else 32)
            for left, top, right, bottom in grid.cards:
                self.assertTrue(0 <= left < right <= w and end < top < bottom <= h, (w, h, grid))
            for i, y in enumerate(grid.banners):
                self.assertTrue(end+6 <= y <= h-grid.banner_height, (w, h, grid))
                self.assertTrue(y+grid.banner_height <= grid.head or y >= grid.cards[-1][3]+6, grid)
                self.assertEqual(y, grid.banners[0] + i*(grid.banner_height+6))

    def test_fork_prefers_clear_map_sockets_and_yields_when_obstructed(self):
        area = (10, 20, 300, 240)
        sockets = [(226, 190, 24), (100, 100, 22)]
        self.assertEqual(layout.fork_sample(area, sockets, [])[:2], sockets[0][:2])
        self.assertEqual(layout.fork_sample(area, sockets, [None, (205, 178, 272, 210)])[:2], sockets[1][:2])
        self.assertIsNotNone(layout.fork_sample(area, [], []))
        self.assertIsNone(layout.fork_sample(area, sockets, [(10, 20, 310, 260)]))
        self.assertIsNone(layout.fork_sample((0, 0, 18, 19), [], []))


class SceneSources(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        for guard in (patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="0"),
                      patch.object(scenes.environment, "_profile_file", return_value=self.root / "host.json")):
            guard.start()
            self.addCleanup(guard.stop)
        self.profile = self.root / "host.scenes.json"

    def test_isolation_and_local_coordinates(self):
        raw = json.dumps(dict(board=str(self.root / "board.png"), pieces="../character", public="//remote/folder",
                              frame=[40, 50, 440, 350], anchor=[240, 200])).encode()
        self.profile.write_bytes(raw)
        sources = scenes.local_sources()
        self.assertNotIn("pieces", sources)
        self.assertEqual(sources["public"], scenes._PUBLIC)
        self.assertEqual(sources["board"], self.root / "board.png")
        art = scenes.Art(None, sources)
        self.assertEqual(art.board_point(600, 300), (300, 150))
        self.assertEqual(art.board_point(300, 600), (150, 300))
        with patch.dict(os.environ, XINGSHU_SDK_NO_PROFILE="1"):
            self.assertEqual(scenes.local_sources(), {"public": scenes._PUBLIC})
        self.assertEqual(self.profile.read_bytes(), raw)

    def test_rejects_bad_frame_or_anchor_and_oversize_preferences(self):
        for frame in ([True, 1, 200, 201], [-1, 1, 200, 201], [0, 0, 0, 0], ["x"], None):
            self.profile.write_text(json.dumps({"frame": frame, "anchor": [12, 22]}), encoding="utf-8")
            self.assertEqual(scenes.local_sources(), {"public": scenes._PUBLIC})
        self.profile.write_text('{"frame":[1,1,100,100],"anchor":[0,10]}', encoding="utf-8")
        self.assertNotIn("anchor", scenes.local_sources())
        self.profile.write_bytes(b"[]"*9500)
        self.assertEqual(scenes.local_sources(), {"public": scenes._PUBLIC})

    def test_missing_decoder_and_missing_or_bad_locals_are_nonfatal(self):
        with patch.dict("sys.modules", {"PIL": None}):
            art = scenes.Art(None, {})
            self.assertFalse(art.draw("board", None, 0, 0, 40, 20))
            self.assertIn("Pillow", art.reason)
        for name in ("absent.jpg", "broken.png", "video.mp4"):
            path = self.root / name
            if name != "absent.jpg":
                path.write_bytes(b"not an image")
            art = scenes.Art(None, {"board": path})
            for _ in range(2):
                art.begin()
                self.assertFalse(art.draw("board", None, 0, 0, 60, 30))
                self.assertTrue(art.reason)
            art.enabled = False
            self.assertIsNone(art.source("board", None))

    def test_one_decoded_frame_is_reused_and_never_opens_project_files(self):
        art = scenes.Art(None, {"board": self.root / "test.png"})
        if not art.Image:
            self.skipTest("No optional image decoder")
        from unittest.mock import Mock
        art.canvas = Mock()
        source = art.Image.new("RGBA", (30, 20))
        with patch.object(scenes, "read", return_value=b"fixture") as load, \
                patch.object(art.Image, "open", return_value=source), \
                patch.object(art.ImageTk, "PhotoImage") as create:
            create.return_value.width.return_value = 120
            create.return_value.height.return_value = 50
            for _ in range(3):
                art.begin()
                self.assertTrue(art.draw("board", None, 12, 12, 120, 50, cover=True))
            self.assertEqual(load.call_count, 1)
            self.assertEqual(create.call_count, 1)
            self.assertEqual(len(art.frame), 1)
            self.assertEqual(art.canvas.create_image.call_count, 3)
            self.assertEqual(list(self.root.iterdir()), [])

    def test_center_crop_preserves_ratio_without_leaking_outside_frame(self):
        for w, h in ((1024, 400), (370, 390), (320, 920), (1920, 1080)):
            l, t, r, b = scenes.viewport((3, 5, 771, 579), w, h)
            self.assertTrue(3 <= l < r <= 771 and 5 <= t < b <= 579)
            self.assertAlmostEqual((r-l)/(b-t), w/h)
            self.assertAlmostEqual((r+l)/2, 387)
            self.assertAlmostEqual((t+b)/2, 292)

    def test_kit_excludes_personal_pictures_and_hub_catalog(self):
        files = workspace.kit_files()
        self.assertIn("tools/community_sdk/scene_assets.py", files)
        self.assertIn("tools/community_sdk/scene_controls.py", files)
        self.assertIn("tools/community_sdk/scene_layout.py", files)
        self.assertNotIn("AstralParty-Hub", str(files))
        self.assertFalse(any(f.lower().endswith((".webp", ".png", ".jpg", ".jpeg", ".scenes.json")) for f in files))

    def test_full_checkout_matches_character_skin_map_and_monster_keys(self):
        hub = scenes._PUBLIC.parent
        catalog = hub / "src/shared/gameCatalog.generated.json"
        if not catalog.is_file():
            self.skipTest("Standalone SDK has no game catalog")
        data = json.loads(catalog.read_bytes())
        characters = {c["name"]: c for c in data["characters"]}
        maps = {m["name"]: m["sceneImage"] for m in data["maps"] if m.get("sceneImage")}
        monsters = json.loads((hub / "src/pages/player/replay/replayMonsterPortraits.generated.json").read_bytes())
        for name, card, pixel, _ in scenes.ROLES:
            row = characters[name]
            self.assertEqual(row["hp"], scenes.BASE_HP[name])
            self.assertEqual(row["image"], pixel)
            self.assertEqual(next(s["image"] for s in row["skins"] if s["default"]), card)
            for key in (pixel, card):
                self.assertEqual(data["assets"][key], "/catalog/" + key + ".webp")
        for name, entry in scenes.MAPS.items():
            self.assertEqual(maps[name], "UT_MapScene_" + entry)
        for name, entry in scenes.MONSTERS.items():
            self.assertIn((name, int(entry[1:])), [(m["name"], m["id"]) for m in monsters])


if __name__ == "__main__":
    unittest.main()
