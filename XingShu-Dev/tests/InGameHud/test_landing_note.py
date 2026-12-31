"""Runtime wiring checks. The independent C# runners cover the odds and the layout."""
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


RUNTIME = read("Targeting/LandingThreatRuntime.cs")
VIEW = read("Targeting/LandingNoteView.cs")
TIP = read("Utilities/PlayerPanelTip.cs")


class LandingNoteContracts(unittest.TestCase):
    def test_only_while_somebody_chooses(self):
        road = RUNTIME.split("bool TryCollectRoadLineTargets(", 1)[1].split("bool Halts(", 1)[0]
        self.assertIn("bool own = runningId == selfId && !watching;", road)
        self.assertIn("own ? ActionAssistRouteBridge.IsForkSelecting() : Halts(runningChar) && ForksAt(rlm, runningChar.standLand.Id)", road)
        self.assertIn("if (!chooses || MonsterHeadBadgeHost.BadgesCovered()) return false;", road)
        self.assertIn("!own && output.Count < 2", road)
        dice = RUNTIME.split("bool TryCollectRemoteDiceTargets(", 1)[1].split("int DetectSelectedRemoteDice(", 1)[0]
        self.assertIn("if (activeDice <= 0) return false;", dice)

    def test_only_the_gate_writes_at_the_cards_of_the_monsters(self):
        # Cards and skills open the same window, and there nobody goes to the monster to stay.
        gate = RUNTIME.split("bool TryCollectGateTargets(", 1)[1].split("bool TryCollectRoadLineTargets(", 1)[0]
        self.assertIn("if (!MatchProtocolObserver.AsksForMonster(selfId)) return false;", gate)
        self.assertIn("if (!away) gate = window;", gate)
        self.assertIn("else if (!watching && ui != null && TryCollectGateTargets(", RUNTIME)
        # With this module alone nobody else would listen to the server.
        self.assertIn("MatchProtocolObserver.EnsureInstalled(host);", RUNTIME.split("void Install(GameObject host)", 1)[1].split("AssistBall.RegisterAction", 1)[0])
        observer = read("MatchPort/MatchProtocolObserver.cs")
        self.assertIn("MonsterGateAction = 5213", observer)
        asks = observer.split("bool AsksForMonster(", 1)[1].split("void ObserveMonsterGate(", 1)[0]
        self.assertIn("!room._finishSn.Contains(_gateSn)", asks)
        noted = observer.split("void ObserveMonsterGate(", 1)[1].split("void ObservePredictExternal(", 1)[0]
        self.assertIn("else if (action.PlayerId == _gatePlayer) _gatePlayer = 0L;", noted)

    def test_the_notes_at_the_cards_lie_over_their_window_only(self):
        cards = RUNTIME.split("void PresentCards(", 1)[1].split("void LookCloser(", 1)[0]
        self.assertIn("EnsureLayer(gate.sortingOrder + 1);", cards)
        # Nothing on the board has to make room for them.
        self.assertNotIn("Reserve(", cards)
        # The tip is above every window, so nothing may cover the cards.
        self.assertIn("HandCardVisibility.BlockingWindow == nameof(BattleSelectMonsterWindow)", cards)
        self.assertIn("gate.IsAncestorOf(under)", cards)

    def test_the_button_for_all_hints_puts_it_away(self):
        self.assertIn("inCombat || MonsterHeadBadgeHost.HintsCollapsed", RUNTIME)
        self.assertIn("LandingThreatRuntime.HasBoardHints", read("Engine/MonsterHudToggle.cs"))

    def test_plates_make_room_for_it(self):
        # After the plates of the monsters, before those of the players and the spawn labels.
        self.assertIn("[DefaultExecutionOrder(107)]", RUNTIME)
        self.assertIn("[DefaultExecutionOrder(105)]", read("Engine/MonsterHeadBadgeHost.cs"))
        self.assertIn("[DefaultExecutionOrder(110)]", read("Utilities/PlayerCombatStatusHud.cs"))
        present = RUNTIME.split("void PresentMarks(", 1)[1].split("static void Reserve(", 1)[0]
        self.assertLess(present.index("Reserve(mark.Tile)"), present.index("mark.PlaceNote("))
        self.assertLess(present.index("mark.PlaceNote("), present.index("Reserve(mark.Note)"))
        self.assertIn("BoardPlacement()?.Reserve(", RUNTIME)

    def test_only_real_parts_are_in_its_way(self):
        # Among the cards is a panel as large as the screen. With that in the way no place would be free.
        blocked = RUNTIME.split("void NoteBlocked(", 1)[1].split("void NoteFigures(", 1)[0]
        self.assertIn("cards.GetChildAt(i) is UIHandCard_Button_Card card) Block(into, card)", blocked)
        self.assertIn('Block(into, hand.GetChild("XINGSHU_HandPanelTouch"))', blocked)
        self.assertIn('name = "XINGSHU_HandPanelTouch"', read("Utilities/HandPanelView.cs"))
        self.assertIn("box.W < GRoot.inst.width * .6f || box.H < GRoot.inst.height * .6f", blocked)

    def test_it_does_not_cover_anybody_on_the_board(self):
        self.assertIn("NoteFigures(camera);", RUNTIME)
        # Whoever stands on the tile itself can be pointed at.
        self.assertNotIn("_figures", RUNTIME.split("LandingMark Pointed(", 1)[1].split("void EnsureLayer(", 1)[0])

    def test_the_board_keeps_every_click(self):
        self.assertIn('name = "XINGSHU_LandingThreatLayer", touchable = false', RUNTIME)
        self.assertNotIn("touchable = true", RUNTIME + VIEW)

    def test_every_monster_that_counts_is_told_apart(self):
        self.assertIn("Rests = MonsterTargetRuntime.Rests(bpd, data)", RUNTIME)
        self.assertIn("AwakeBoss = MonsterTargetRuntime.IsAwakeBoss(bpd, data)", RUNTIME)

    def test_what_the_officer_does_from_afar_is_told(self):
        self.assertIn("LandingThreatMath.LockdownNeed(MonsterKillProbability.PassiveParams(heroId, LandingThreatMath.LockdownSkill)", RUNTIME)
        self.assertIn("Append(LandingThreatMath.FromAfar(result, mark.Self))", VIEW)
        self.assertIn("_extra.Write(LandingThreatMath.FromAfar(result, _mark.Self)", VIEW)
        walk = read("UI/Center/CenterCatalog.cs").split('Id = "landing-threat-count"', 1)[1].split("new CenterFeature", 1)[0]
        self.assertIn("怪物的技能不算在内。", walk)

    def test_the_tip_goes_back_to_texts_for_everybody_else(self):
        end = TIP.split("private static void End()", 1)[1].split("internal static bool Points(", 1)[0]
        self.assertIn("_fill = null;", end)
        self.assertIn("_window = false;", end)
        write = TIP.split("private static void Write(", 1)[1].split("private static void Build()", 1)[0]
        self.assertIn("PanelParts.Show(_text, _fill == null);", write)
        self.assertIn("PanelParts.Show(_inside, _fill != null);", write)
        self.assertIn("!PlayerPanelRows.Clickable && !_window", TIP)

    def test_settings_nobody_reads_are_gone(self):
        keys = read("Core/XingShuConfigKeys.cs")
        for name in ("IncludeSpeed", "ShowDistance", "MaxBudget", "OffsetY"):
            self.assertNotIn("LandingThreat" + name, keys + RUNTIME + read("UI/XingShuLandingThreatView.cs"))
        binds = read("UI/Center/CenterBindings.Walk.cs")
        for name in ("near", "speed", "reach", "height"):
            self.assertNotIn("landing-threat-count/" + name, binds)


if __name__ == "__main__":
    unittest.main()
