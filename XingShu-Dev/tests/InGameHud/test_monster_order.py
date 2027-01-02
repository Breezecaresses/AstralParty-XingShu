import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
RUNTIME = (ROOT / "Utilities/MonsterOrderRuntime.cs").read_text(encoding="utf-8-sig")
VIEW = (ROOT / "Utilities/OrderQueueView.cs").read_text(encoding="utf-8-sig")
HOST = (ROOT / "Engine/MonsterHeadBadgeHost.cs").read_text(encoding="utf-8-sig")
BUTTON = (ROOT / "Utilities/OrderButton.cs").read_text(encoding="utf-8-sig")
HEADS = (ROOT / "Utilities/PlayerCombatStatusHud.cs").read_text(encoding="utf-8-sig")
COLUMN = (ROOT / "Utilities/SideColumn.cs").read_text(encoding="utf-8-sig")
INPUT = (ROOT / "Utilities/XingShuOverlayInput.cs").read_text(encoding="utf-8-sig")


class MonsterOrderSourceTests(unittest.TestCase):
    def test_the_turns_stay_while_the_game_says_whose_turn_it_is(self):
        self.assertIn("MonsterHeadBadgeHost.BoardCovered(false)", RUNTIME)
        self.assertIn("internal static bool BadgesCovered() => BoardCovered(true);", HOST)
        self.assertIn("if (words && window is TipsWindow", HOST)

    def test_large_words_of_the_game_come_first(self):
        under = RUNTIME.split("private bool Under(", 1)[1].split("private bool Meets(", 1)[0]
        for words in ("yourRoundStart", "txt_DicePoint", "com_LandTip"):
            self.assertIn(words, under)

    def test_what_is_on_the_board_makes_room_for_it(self):
        placing = HOST.split("void BeginPlacement(", 1)[1].split("internal static void Occupied(", 1)[0]
        self.assertIn("MonsterOrderRuntime.Occupied(_slips);", placing)
        self.assertIn("AddHeadCover(GRoot.inst?.GetChild(OrderQueueView.Name), margin);", HEADS)

    def test_it_does_not_ask_those_who_make_room_for_it(self):
        around = RUNTIME.split("private void LookAround(", 1)[1].split("internal static PanelBox BoxOf(", 1)[0]
        for name in ("MonsterHeadBadgeHost.Occupied", "LandingThreatRuntime", "ChipPriceRuntime", "EventMonsterSpawnRuntime"):
            self.assertNotIn(name, around)

    def test_it_makes_room_for_the_names_that_stand_still(self):
        plates = RUNTIME.split("private void LookAtPlates(", 1)[1].split("private void HideQueue(", 1)[0]
        self.assertIn("MonsterHeadBadgeHost.NativePlates(", plates)
        self.assertIn("if (!still || now < _held || _pointed >= 0) return;", plates)
        choose = RUNTIME.split("private void Choose(", 1)[1].split("private void LookAtPlates(", 1)[0]
        self.assertLess(choose.index("_aside.Reject();"), choose.index("_aside.Choose(home, _around,"))

    def test_the_plates_say_who_acts_when(self):
        self.assertIn("MonsterOrderRuntime.TurnOf(pd, out OrderStep step)", HOST)
        turn = RUNTIME.split("internal static int TurnOf(", 1)[1].split("private int IndexOf(", 1)[0]
        self.assertIn("!_instance._button.Open", turn)

    def test_nothing_is_left_on_the_plates_without_the_button(self):
        self.assertIn("!_instance._button.Visible", RUNTIME)
        self.assertIn("if (!MonsterCooldownRuntime.IsEnabled) _button.Forget();", RUNTIME)

    def test_plates_make_room_for_the_button(self):
        self.assertIn("GetChild(OrderButton.Name)", HOST.split("void BeginPlacement(", 1)[1].split("internal static void Occupied(", 1)[0])
        self.assertIn("AddHeadCover(GRoot.inst?.GetChild(OrderButton.Name), margin);", HEADS)

    def test_nothing_is_there_until_the_button_is_pressed(self):
        turns = RUNTIME.split("private void ShowQueue(", 1)[1].split("private void Pick(", 1)[0]
        self.assertIn("!_button.Open", turns)
        stacks = RUNTIME.split("private void ListStacks(", 1)[1].split("private static UIBattleInfoPanel Info(", 1)[0]
        self.assertIn("!_button.Open", stacks)
        self.assertIn("Open = _had = false;", BUTTON)

    def test_the_column_is_as_long_as_the_buttons_in_it(self):
        self.assertIn("SideColumn.TakeLast();", BUTTON)
        self.assertIn("SideColumn.LastFree", BUTTON)
        self.assertIn("internal static int End => LastFree +", COLUMN)

    def test_a_monster_of_the_turns_moves_the_camera(self):
        self.assertIn("_queue.OnPicked = Pick;", RUNTIME)
        self.assertIn("MapCameraGUI.ReturnCameraToCharacter", RUNTIME.split("private void Pick(", 1)[1].split("// ──", 1)[0])

    def test_the_next_ones_show_what_the_question_of_the_game_shows(self):
        told = RUNTIME.split("private static OrderCell Told(", 1)[1].split("private static OrderCell CellOf(", 1)[0]
        for value in ("ATK?.Value", "DEF?.Value", "HP.Value"):
            self.assertIn("Property." + value, told)

    def test_it_makes_room_for_everything_that_comes_up(self):
        around = RUNTIME.split("private void LookAround(", 1)[1]
        for name in ("__xs_action_nav_bar__", "XINGSHU_SpeedPad", "XINGSHU_EventSpawnBannerRoot"):
            self.assertIn('GetChild("' + name + '")', around)
        for name in ("RightEdge.Messages", "RightEdge.Lists", "RightEdge.Statistics", "RightEdge.Table", "RightEdge.Clues", "RightEdge.Chips",
                     "RightEdge.Tiles", "VoiceSubtitleRuntime.Occupied", "MutatorAidRuntime.Occupied", "TeamPickView.Cover", "PlayerPanelRows.OpenTasks",
                     "hand.btn_Move", "hand.com_Skill", "XINGSHU_HandPanelTouch", "UIHandCard_Button_Card", "AssistBallGUI.BallShare", "XingShuOverlayInput.AddOpenWindows"):
            self.assertIn(name, around)

    def test_only_the_monsters_keep_clicks_from_the_board(self):
        self.assertIn("hitArea is OrderQueueView queue && !queue.Covers(vector)", INPUT)
        self.assertIn("=> Covers(localPoint);", VIEW)

    def test_ally_monsters_and_hidden_fight_window_are_handled(self):
        look = RUNTIME.split("private void Look(", 1)[1].split("private static bool HasPeace(", 1)[0]
        self.assertIn("Hero.Types.MonsterType.PveAllyMonster", look)
        fighting = RUNTIME.split("private static bool Fighting()", 1)[1].split("private bool Under(", 1)[0]
        self.assertIn("ui.step?.selectedIndex != 0", fighting)
        self.assertIn("!NativeHideUiHelper.IsWindowInHideUi(window)", fighting)
        way = (ROOT / "Targeting/MonsterWayRuntime.cs").read_text(encoding="utf-8-sig")
        board = way.split("private static BattleLogic Board()", 1)[1].split("// ---- who stands where", 1)[0]
        self.assertIn("ui.step?.selectedIndex != 0", board)
        self.assertIn("!NativeHideUiHelper.IsWindowInHideUi(window)", board)


if __name__ == "__main__":
    unittest.main()
