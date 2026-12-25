"""Board control integration contracts. The standalone C# suite exercises state and geometry."""
from pathlib import Path
import unittest


def read(name):
    runtime = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
    return (runtime / name).read_text(encoding="utf-8-sig")


TOGGLE = read("Engine/MonsterHudToggle.cs")
HOST = read("Engine/MonsterHeadBadgeHost.cs")
MODEL = read("Engine/MonsterBadgeModel.cs")
TARGET = read("Targeting/MonsterTargetRuntime.cs")
SPAWN = read("Targeting/EventMonsterSpawnRuntime.cs")


class MonsterBoardControl(unittest.TestCase):
    def test_move_anchor_is_read_only_and_works_between_turns(self):
        for part in ("logic.battle?.handCard", "panel.IsOpen()", "hand.btn_Move",
                     "obj.pivotAsAnchor", "obj.TransformPoint(", "MonsterHudSession.TryAbove(",
                     "hand.com_Skill", "hand.txt_CardState", "UICom_SuggestMove", "root.AddChild(_button)"):
            self.assertIn(part, TOGGLE)
        self.assertNotIn("btn_Move.", TOGGLE)
        self.assertNotIn(".grayed", TOGGLE)
        self.assertNotIn("OperatorDice", TOGGLE)
        self.assertIn("_placement.Reserve(Bounds(button))", HOST)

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

    def test_session_scoped_and_never_touches_preferences(self):
        for text in ("收纳提示", "展开提示", "room != _room", "started != _started"):
            self.assertIn(text, MODEL)
        for text in ("_session.Observe(info.Id, info.StartTime)", "_session.Toggle(info.Id, info.StartTime)",
                     "IsPVEMode()", "IsReplay != true", "!fight.isEnd", "covered ||", "(!Collapsed && !HasHints)"):
            self.assertIn(text, TOGGLE)
        for operation in ("XingShuConfig", "SetEnabled(", "Save(", "ClearSession(", "PlayerPrefs"):
            self.assertNotIn(operation, TOGGLE)

    def test_modules_remain_independent_and_plugins_still_render(self):
        for module in ("MonsterTargetRuntime", "EventMonsterSpawnRuntime", "MonsterCooldownRuntime", "MonsterKillProbability"):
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
        self.assertIn("EnsureTogglePill(inCombat || _covered)", SPAWN)
        self.assertIn("if (!_enabled || inCombat || _covered)", SPAWN)


if __name__ == "__main__":
    unittest.main()
