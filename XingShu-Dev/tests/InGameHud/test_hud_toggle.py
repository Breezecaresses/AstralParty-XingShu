"""Board control integration contracts. The standalone C# suite exercises state and geometry."""
from pathlib import Path
import unittest


def read(name):
    runtime = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
    return (runtime / name).read_text(encoding="utf-8-sig")


TOGGLE = read("Engine/MonsterHudToggle.cs")
HOST = read("Engine/MonsterHeadBadgeHost.cs")
MODEL = read("Engine/MonsterBadgeModel.cs")
COLUMN = read("Utilities/SideColumn.cs")
TIP = read("Utilities/PlayerPanelTip.cs")
TARGET = read("Targeting/MonsterTargetRuntime.cs")
SPAWN = read("Targeting/EventMonsterSpawnRuntime.cs")
FORKS = read("Targeting/MonsterForkArrowRuntime.cs")


class MonsterBoardControl(unittest.TestCase):
    def test_first_in_the_side_column_also_between_turns(self):
        for part in ("logic.battle?.handCard", "panel.IsOpen()", "OnScreen(hand.btn_Move)",
                     "SideColumn.TryPlace(0, ref _move, out PanelBox place)", "root.AddChild(_button)"):
            self.assertIn(part, TOGGLE)
        # The place is taken for the whole match, so that whoever is below never moves up.
        refresh = TOGGLE.split("internal void Refresh(", 1)[1].split("private bool TryPlace(", 1)[0]
        self.assertIn("if (wanted) SideColumn.TakeFirst();", refresh)
        self.assertLess(refresh.index("TakeFirst()"), refresh.index("Allowed(logic, covered)"))
        # It comes out once in a match: a window over it is no reason to do so again.
        self.assertIn("else _move.Leave();", refresh)
        self.assertEqual(TOGGLE.count("_move.Leave()"), 2)
        self.assertIn("PanelTip.Tick();", refresh)
        self.assertNotIn("btn_Move.", TOGGLE)
        self.assertNotIn(".grayed", TOGGLE)
        self.assertNotIn("OperatorDice", TOGGLE)
        self.assertIn("_placement.Reserve(Bounds(button))", HOST)

    def test_the_column_of_the_game_is_only_looked_at(self):
        # The lazy factory of the game would open the window in a match that has none.
        self.assertNotIn(".expression", COLUMN)
        self.assertIn("ShownNativeWindows.Find<ExpressionWindow>(", COLUMN)
        # Some of its buttons are hidden for a while, and have no place on the screen then.
        self.assertNotIn("last.TransformPoint(", COLUMN)
        measure = COLUMN.split("private static bool Measure(", 1)[1].split("private static ExpressionWindow Window(", 1)[0]
        self.assertEqual(measure.count("last.visible"), 1)
        self.assertLess(measure.index("place = new SideColumnPlace("), measure.index("seen = last.visible;"))
        # They shrink as long as they are held down.
        self.assertNotIn("last.scale", COLUMN)
        # It is opened after the hand, and only in some matches.
        self.assertIn("room.MapType == 10 || !room.IsSingleGameModel()", COLUMN)
        self.assertIn("if (_early && !move.Started) return false;", COLUMN)
        self.assertEqual(COLUMN.count("column.TransformPoint("), 2)
        # The one of the game has 9910. Ours stay in this order, right below it.
        self.assertIn("FirstOrder = 9903, NextOrder = 9902, LastOrder = 9901;", COLUMN)
        for operation in ("AddChild(", ".SetXY(", ".SetSize(", ".visible =", ".onClick"):
            self.assertNotIn(operation, COLUMN)
        # Other modules use it on their own, without this button or anything it belongs to.
        for name in ("MonsterHudToggle", "MonsterHeadBadgeHost", "MonsterBadge"):
            self.assertNotIn(name, COLUMN)

    def test_stays_as_long_as_those_of_the_game(self):
        order = read("Utilities/OrderButton.cs")
        stats = read("Utilities/StatsBoardView.cs")
        self.assertIn("if (SideColumn.Stays) return true;", TOGGLE)
        self.assertIn("covered && !SideColumn.Stays", order)
        self.assertIn("_board.Stays || StatsBoardSource.BoardShown", read("Utilities/BattleStatsOverlay.cs"))
        self.assertIn("SideColumn.Raise(_button, SideColumn.FirstOrder, LowOrder);", TOGGLE)
        self.assertIn("SideColumn.Raise(_button, SideColumn.LastOrder, LowOrder);", order)
        self.assertIn("if (SideColumn.Over() || covered && !SideColumn.Stays || !Place())", order)
        self.assertIn("SideColumn.NextOrder", stats)
        # It is only as high as the open table is not, and only as long as the game has its own up there.
        self.assertIn("bool above = Stays && !Open && !_shownOpen;", stats)
        stays = COLUMN.split("internal static bool Stays", 1)[1].split("internal static bool Over()", 1)[0]
        for part in ("!XingShuUICenter.Covers", "!Over()", "&& seen"):
            self.assertIn(part, stays)
        # What can be pressed in a window of the game comes first.
        for text in (TOGGLE, order, stats):
            self.assertIn("SideColumn.Pressed(", text)

    def test_no_touch_through_or_drag_release_shortcut(self):
        self.assertIn("XingShuOverlayInput.Protect(_button)", TOGGLE)
        self.assertIn("_button.onClick.Add(", TOGGLE)
        self.assertNotIn("_button.onTouchEnd", TOGGLE)
        self.assertIn("context.StopPropagation()", TOGGLE)
        self.assertIn("VisibleButton == null", TOGGLE)
        self.assertIn("ReferenceEquals(context.sender, _button)", TOGGLE)
        self.assertIn("MonsterHeadBadgeHost.BadgesCovered()", TOGGLE)
        self.assertIn("_button.parent != root", TOGGLE)
        self.assertIn("_button.Dispose()", TOGGLE)
        self.assertIn("if (host == null || _instance != null) return;", HOST)
        self.assertIn("_toggle.LeaveBoard()", HOST.split("private void OnDisable()", 1)[1].split("private void OnDestroy()", 1)[0])

    def test_its_tip_goes_with_it(self):
        # When the match is left there may be nobody else to call PanelTip.Tick(), and FairyGUI does not say that the
        # pointer has left a button that is gone.
        leave = TOGGLE.split("internal void LeaveBoard()", 1)[1].split("internal void Refresh(", 1)[0]
        self.assertIn("PanelTip.Leave(_button);", leave)
        self.assertLess(leave.index("PanelTip.Leave(_button);"), leave.index("_button = null;"))
        close = TIP.split("internal static void Leave(object ", 1)[1].split("private static void Hide()", 1)[0]
        for owner in ("_spot", "_part"):
            self.assertIn(owner + " == ", close)
        self.assertIn("End();", close)

    def test_session_scoped_and_never_touches_preferences(self):
        for text in ("room != _room", "started != _started"):
            self.assertIn(text, MODEL)
        self.assertIn('_caption.Write("提示"', TOGGLE)
        for text in ("_session.Observe(info.Id, info.StartTime)", "_session.Toggle(info.Id, info.StartTime)",
                     "IsPVEMode()", "IsReplay != true", "!fight.isEnd", "covered ||", "(Collapsed || HasHints)"):
            self.assertIn(text, TOGGLE)
        for operation in ("XingShuConfig", "SetEnabled(", "Save(", "ClearSession(", "PlayerPrefs"):
            self.assertNotIn(operation, TOGGLE)

    def test_modules_remain_independent_and_plugins_still_render(self):
        for module in ("MonsterTargetRuntime", "EventMonsterSpawnRuntime", "MonsterCooldownRuntime", "MonsterKillProbability",
                       "MonsterForkArrowRuntime"):
            self.assertIn(module, TOGGLE)
        self.assertIn("MonsterHeadBadgeHost.Install(gameObject)", SPAWN)
        self.assertLess(HOST.index("_toggle.Refresh(logic, covered)"), HOST.index("if (snapshot.Length == 0)"))
        self.assertIn("if (!collapsed) snapshot[p].BuiltIn(pd, ref data);", HOST)
        self.assertIn("seg = snapshot[p].Provider(pd)", HOST)
        self.assertNotIn("HintsCollapsed", HOST.split("internal static bool BadgesCovered()", 1)[1].split("return false;", 1)[0])

    def test_collapsed_marker_cleanup_and_restore(self):
        self.assertIn("if (MonsterHeadBadgeHost.HintsCollapsed || !_arrowBoostEnabled", TARGET)
        self.assertIn("_pathMarkersEnabled && !MonsterHeadBadgeHost.HintsCollapsed", TARGET)
        reproject = TARGET.split("private void PlaceAllStepMarkers()", 1)[1].split("for (int", 1)[0]
        self.assertIn("if (MonsterHeadBadgeHost.HintsCollapsed)", reproject)
        self.assertIn("ClearStepMarkers();", reproject)
        self.assertIn("_arrowBoost.RestoreAll()", TARGET)
        self.assertEqual(SPAWN.count("MonsterHeadBadgeHost.HintsCollapsed || MonsterHeadBadgeHost.BadgesCovered()"), 2)
        refresh = SPAWN.split("private void LateUpdate()", 1)[1].split("if (now >= _nextTick)", 1)[0]
        self.assertLess(refresh.index("FlushExpiredCapture"), refresh.index("HintsCollapsed"))
        self.assertIn("if (covered != _covered)", refresh)
        self.assertIn("_nextTick = 0", refresh)
        self.assertIn("_shown = !inCombat && !_covered;", SPAWN)

    def test_the_arrows_at_the_forks_go_with_the_rest(self):
        update = FORKS.split("private void LateUpdate()", 1)[1].split("private void SyncBoardTopology()", 1)[0]
        self.assertIn("if (!_enabled || inCombat || MonsterHeadBadgeHost.HintsCollapsed)", update)
        self.assertLess(update.index("HintsCollapsed"), update.index("HideAllArrows();\n                if (!_enabled)"))
        # This module alone brings the button along, and in every match that has arrows.
        self.assertIn("MonsterHeadBadgeHost.Install(host);", FORKS)
        self.assertIn("(HandCardDisplayManager.IsPVEMode() || MonsterForkArrowRuntime.HasBoardHints)", TOGGLE)
        # Or the button would go away with the first click.
        hints = FORKS.split("internal static bool HasBoardHints =>", 1)[1].split(";", 1)[0]
        self.assertNotIn("Collapsed", hints)
        self.assertIn("!_pveOnly || HandCardDisplayManager.IsPVEMode()", hints)
        # They have no switch of their own on the board, and take no click from it.
        for part in ("touchable = true", "onTouch", "onClick", "XingShuOverlayInput", "PanelCanvas"):
            self.assertNotIn(part, FORKS)


if __name__ == "__main__":
    unittest.main()
