"""Wiring of what XingShu shows in the room before a match. RoomSeatTests covers the layout and the words."""
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


VIEW = read("Utilities/RoomSeatView.cs")
HOST = read("Engine/PlayerCardBadgeHost.cs")
CREDIT = read("Utilities/CreditGuardRuntime.cs")
PARTY = read("Utilities/PartyDetectorRuntime.cs")
RECORD = read("Social/RoomRecordRuntime.cs")


class RoomSeatContracts(unittest.TestCase):
    def test_nothing_is_put_into_a_card_or_over_one(self):
        # The game has its buttons there, the one for quick messages for instance.
        self.assertIn("panel.AddChildAt(_below, panel.GetChildIndex(_board));", VIEW)
        for operation in ("Card.SetXY(", "Card.x =", "Card.y =", "Card.visible =", "Card.alpha =", "Card.touchable =", "Card.AddChild("):
            self.assertNotIn(operation, VIEW)
        for gone in ("RenderCardStack", "XINGSHU_CardBadge_"):
            self.assertNotIn(gone, HOST)
        for gone in ("UpdateSingleCardBadge", "RenderRoomWaitCardOverlays", "XINGSHU_CreditCardBadge", "XINGSHU_RoomLowCreditBanner"):
            self.assertNotIn(gone, CREDIT)

    def test_the_chip_can_be_pointed_at(self):
        # It lies below the card. In the layer below the list of the game it would never hear of the pointer.
        self.assertIn("IsSideTab(int slot) => slot == PickColumn.Credit || slot == PickColumn.Star || slot == PickColumn.Team;", VIEW)
        self.assertIn("IsSideTab(slot) ? _tabsIn : _tagsIn", VIEW)

    def test_it_runs_and_ends_with_the_host(self):
        self.assertIn("RoomSeatView.Tick();", HOST.split("private void LateUpdate()", 1)[1].split("private void Update()", 1)[0])
        self.assertIn("RoomSeatView.Close();", HOST.split("private void OnDestroy()", 1)[1].split("private void LateUpdate()", 1)[0])
        # It also has to come without a plugin and without the party module.
        self.assertIn("PlayerCardBadgeHost.Mount();", CREDIT.split("private void PrepareRoomWait(", 1)[1].split("private void AddMissing(", 1)[0])
        self.assertIn("PlayerCardScene.RoomWait", VIEW)

    def test_the_strip_takes_over_when_it_fails(self):
        self.assertIn("_cardOverlayActive = !RoomSeatView.InTrouble;", CREDIT)
        tick = VIEW.split("internal static void Tick()", 1)[1].split("internal static void Close()", 1)[0]
        self.assertIn("Guard.Report(ex);", tick)
        self.assertIn("Close();", tick)

    def test_showing_somebody_asks_no_server(self):
        for word in ("Fetch", "UnityWebRequest", "StartCoroutine", "Upload"):
            self.assertNotIn(word, VIEW)
        self.assertIn("FetchMissing(missingUids);", CREDIT.split("private void PrepareRoomWait(", 1)[1].split("private void AddMissing(", 1)[0])

    def test_the_panel_turns_what_lies_in_it_off_and_on(self):
        for layer in ("_below", "_above"):
            self.assertIn("if (!%s.touchable) %s.touchable = true;" % (layer, layer), VIEW)

    def test_a_message_of_the_game_does_not_silence_the_notice(self):
        # Its windows for short messages stay above everything after the first one, with nothing in them.
        covered = read("Utilities/HeroPickView.cs").split("internal static bool Covered()", 1)[1].split("return false;", 1)[0]
        self.assertIn("if (part is TipsWindow || part is SystemTipsWindow) continue;", covered)
        self.assertIn("if (XingShuUICenter.Covers) return true;", covered)

    def test_what_is_at_the_top_gives_way_to_the_notice(self):
        self.assertIn("RoomSeatView.NoticeLeft", HOST.split("private void RenderBannerStack(", 1)[1].split("private static PillVisual EnsureVisual(", 1)[0])

    def test_teams_are_said_once(self):
        # Next to the players already, so not at the top as well.
        banner = PARTY.split("private RoomBannerSpec ProvideRoomBanner(", 1)[1].split("private static int GroupColorIndex(", 1)[0]
        self.assertRegex(banner, r"if \(_showInRoom\)\s+return null;")

    def test_the_row_for_empty_seats_reads_whole(self):
        # The label of a row has room for four characters: the fifth one of the old text was cut off.
        label = re.search(r'row\.txt_Type\.text = "([^"]+)";', RECORD).group(1)
        self.assertLessEqual(len(label), 4)
        self.assertIn('GetMethod("ShowRoomSetting_ComboBox_popup"', RECORD)
        self.assertLess(RECORD.index("list.EnsureBoundsCorrect();"), RECORD.index("RoomRecordPolicy.ComputeNoBotRowY(listBottom"))


if __name__ == "__main__":
    unittest.main()
