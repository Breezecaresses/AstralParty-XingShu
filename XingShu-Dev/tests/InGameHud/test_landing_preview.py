"""How the landing preview is wired to the game. LandingPreviewLayoutTests exercises its rules."""
from pathlib import Path
import unittest


def read(name):
    runtime = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
    return (runtime / name).read_text(encoding="utf-8-sig")


VIEW = read("Utilities/LandingPreviewView.cs")
HELPERS = read("Utilities/ActionAssistBattleHelpers.cs")
RUNTIME = read("Utilities/ActionAssistRuntime.cs")
PICKS = read("Utilities/TeamPickView.cs")
STRIP = read("Utilities/InsightLayout.cs")


def body(text, start):
    begin = text.index(start)
    return text[begin:text.index("\n    }", begin)]


class LandingPreview(unittest.TestCase):
    def test_resting_on_the_card_never_rebuilds_the_window(self):
        show = body(VIEW, "internal void Show(")
        self.assertIn("if (lost) Build();", show)
        self.assertIn("!_next.Same(_shown)", show)
        self.assertNotIn("Drop();", show[:show.index("catch")])
        self.assertNotIn("Drop()", body(VIEW, "private void Draw("))
        self.assertIn("if (picture.url != url) picture.url = url;", VIEW)
        self.assertEqual(VIEW.count("new global::UI.TextureLoader"), 1)

    def test_hiding_keeps_it_and_leaving_the_match_drops_it(self):
        self.assertIn("internal void Hide() => _wanted = false;", VIEW)
        dispose = HELPERS[HELPERS.index("private void DisposeVisuals()"):]
        self.assertIn("_landingPreview.Drop();", dispose[:dispose.index("\n        }")])

    def test_only_the_window_itself_takes_clicks(self):
        self.assertIn("var layer = new GComponent { name = name, touchable = false, opaque = false", read("Utilities/PlayerPanelParts.cs"))
        self.assertIn("_layer.touchable = _wanted && (Stage.touchScreen || !_onCard) && GObject.draggingObject == null;", VIEW)
        self.assertIn("_box = PanelParts.Group(_layer, true);", VIEW)
        self.assertEqual(VIEW.count("PanelParts.Group(_layer, true)"), 1)
        self.assertIn("_markGroup = PanelParts.Group(_layer);", VIEW)

    def test_a_click_makes_the_camera_look_there(self):
        self.assertIn("Look = LookAtTile", RUNTIME)
        look = RUNTIME[RUNTIME.index("private bool LookAtTile("):]
        look = look[:look.index("\n        }")]
        # The game ignores it while the camera is still on its way, so that has to wait.
        self.assertLess(look.index("if (ActionAssistRouteBridge.IsCameraBlending()) return false;"), look.index("MapCameraGUI.JumpToFreeCameraTarget("))
        self.assertIn("_board.Look(_looked, Beside(_looked))", VIEW)

    def test_the_card_is_looked_for_in_every_frame_but_the_board_is_not_read(self):
        tick = HELPERS[HELPERS.index("private void TickHandHoverPreview("):]
        self.assertLess(tick.index("FindStepControlCard(gm, out bool inHand)"), tick.index("if (now < _nextHoverPlan) return;"))
        self.assertLess(tick.index("if (now < _nextHoverPlan) return;"), tick.index("planBuilder(_hoverSkill ? most : 6)"))

    def test_the_traps_are_told_from_the_rest_in_one_place(self):
        nav = read("Utilities/ActionAssistRouteNavController.cs")
        self.assertIn("CollectHazardTiles(battle, hazardTiles);", RUNTIME)
        self.assertIn("ActionAssistRuntime.CollectHazardTiles(gm.battle, hazardTiles);", nav)
        self.assertNotIn("_landSummonDict", nav)
        self.assertEqual(RUNTIME.count("_landSummonDict"), 1)
        self.assertIn("if (info != null) SummonHazards[id] = hazard;", RUNTIME)

    def test_nothing_of_it_stays_once_something_new_begins(self):
        self.assertIn("free = MayLinger(gm);", HELPERS)
        self.assertIn("free && (_hoverSkill ? most > 0 : inHand)", HELPERS)
        self.assertIn("(self == null || self.canStep == 0) && !PlayerPanelRows.Covered", HELPERS)

    def test_the_skill_that_lets_one_choose_the_steps(self):
        self.assertIn("SkillCharge = 12801, SkillChargePve = 12802", HELPERS)
        steps = HELPERS[HELPERS.index("private static int SkillSteps("):HELPERS.index("private static bool OnSkillButton(")]
        self.assertIn("!self.activeSkillVail", steps)
        # As many as the game offers: another number for each mode.
        self.assertIn("numbers[1]", steps)
        self.assertIn("if (Stage.touchScreen ||", HELPERS)

    def test_a_dragged_card_does_not_point(self):
        self.assertIn("GObject.draggingObject != null", VIEW)
        self.assertIn("!(pressed && (_onCard || GObject.draggingObject != null))", VIEW)

    def test_it_does_not_move_away_from_the_pointer(self):
        self.assertIn("if (_onCard || !_layer.visible) Choose(over);", VIEW)
        self.assertEqual(VIEW.count("Choose(over);"), 1)

        self.assertIn("if (_onCard && !card) _spot = _at;", VIEW)

    def test_the_way_goes_when_nothing_is_pointed_at(self):
        mark = body(VIEW, "private void Mark(bool some)")
        self.assertLess(mark.index("if (_legs.Count == 0) Route();"), mark.index("Follow();"))

    def test_a_tile_it_lies_on_can_be_seen_while_it_is_pointed_out(self):
        self.assertIn("foreach (LandingTile goal in _goals) hides |= LandingPreviewPlace.Covered(box, _board.Tile(goal.Node))", VIEW)
        self.assertIn("_box.alpha = Mathf.Lerp(1f, Veiled, _veil);", VIEW)

    def test_nothing_on_the_board_lies_on_the_picture_of_a_tile(self):
        self.assertNotIn(".Ring(", VIEW[VIEW.index("private void Mark(bool some)"):])
        self.assertIn("LandingPreviewPlace.Between(from, to,", VIEW)

    def test_the_way_on_the_board_has_no_arrows(self):
        # The game has its own there, which one clicks on at a fork.
        leg = body(VIEW, "private void Leg(")
        self.assertIn("mesh.Disc(", leg)
        for shape in ("Rounded", "Wedge", "Stroke"):
            self.assertNotIn(shape, leg)

    def test_it_knows_the_board(self):
        for part in ("Icon = ResolveLandIcon", "Name = ResolveLandName", "Home = IsSelfBornTile", "Point = ResolveScreenPoint",
                     "Tile = ResolveTileBox", "Others = NoteTaken", "Engine.MonsterHeadBadgeHost.Occupied(boxes)", "RightEdge.Statistics(boxes)", "RightEdge.Chips(boxes)"):
            self.assertIn(part, RUNTIME)

    def test_the_tickets_of_the_others_leave_the_chips_free(self):
        room = PICKS.split("private void MakeRoom(", 1)[1].split("_aside.Choose(", 1)[0]
        self.assertIn("RightEdge.Chips(_others)", room.split("if (!_preview)", 1)[1])
        # TeamPickTests has these two written out.
        self.assertIn("Width = 78f", STRIP)
        self.assertIn("Over = 14f", STRIP)


if __name__ == "__main__":
    unittest.main()
