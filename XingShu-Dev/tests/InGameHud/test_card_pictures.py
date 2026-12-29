import re
import unittest
from pathlib import Path


UTILITIES = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime/Utilities"


def read(name):
    return re.sub(r"//[^\n]*", "", (UTILITIES / name).read_text(encoding="utf-8-sig"))


class CardPicturesTests(unittest.TestCase):
    """
    After an update of the game, every module is paused that reaches something the game no longer
    has, and with more than half of them paused the whole plugin is. Reaching HandCardDisplayManager
    means reaching the panel of a match, the map and the settings of the hand cards.
    """

    def test_a_picture_does_not_need_the_hand_cards(self):
        code = read("CardPictures.cs")
        self.assertIn("internal static class CardPictures", code)
        self.assertNotIn("HandCardDisplayManager", code)
        self.assertNotIn("static CardPictures()", code)

    def test_the_advice_for_defending_does_not_need_the_hand_cards(self):
        self.assertIn("CardPictures.Of(", read("DefensePointHint.cs"))
        shown = sorted(path.name for path in UTILITIES.glob("FightHud*.cs"))
        self.assertIn("FightHudRuntime.cs", shown)
        for name in ["DefensePointHint.cs", "MonsterKillProbability.cs", "PlayerPanelTip.cs", *shown]:
            with self.subTest(name=name):
                self.assertNotIn("HandCardDisplayManager", read(name))

    def test_the_hand_cards_ask_for_the_same_pictures(self):
        manager = read("HandCardDisplayManager.cs")
        self.assertRegex(manager, r"List<string> GetCardImageCandidates\([^)]*\) =>\s+CardPictures\.Of\(")


if __name__ == "__main__":
    unittest.main()
