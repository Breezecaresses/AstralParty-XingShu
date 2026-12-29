import re
import unittest
from pathlib import Path


UTILITIES = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime/Utilities"


def read(name):
    return re.sub(r"//[^\n]*", "", (UTILITIES / name).read_text(encoding="utf-8-sig"))


def calls(code, name):
    """What is handed over in every call of this method, whatever else is called in there."""
    found = []
    for match in re.finditer(re.escape(name) + r"\(", code):
        depth, end = 1, match.end()
        while depth:
            depth += {"(": 1, ")": -1}.get(code[end], 0)
            end += 1
        found.append(code[match.end():end - 1])
    return found


class FightHudReachTests(unittest.TestCase):
    """
    After an update of the game, every module is paused that reaches something the game no longer
    has, and with more than half of them paused the whole plugin is. Reaching HandCardDisplayManager
    means reaching the panel of a match, the map and the settings of the hand cards. The column of
    the players is used by almost as many modules.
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

    def test_a_fight_does_not_need_the_column_of_the_players(self):
        rests = []
        for path in sorted(UTILITIES.glob("FightHud*.cs")):
            with self.subTest(name=path.name):
                code = read(path.name)
                rests += calls(code, "PanelTip.Rest")
                self.assertNotIn("PanelTip.Tick()", code)
                # A tip that is attached to a part never belongs to a window.
                self.assertNotRegex(code, r"PanelTip\.Attach\(|new Panel(Spot|Button)\(")
                self.assertNotRegex(code, r"PlayerPanelRows\.(Clickable|Choosing|Find|Look|All|OpenTasks)\b")
        self.assertIn("PanelTip.TickWindow();", read("FightHudRuntime.cs"))
        # All tips of a fight say that they belong to a window, or nothing would show them.
        self.assertTrue(rests)
        for rest in rests:
            self.assertRegex(rest, r",\s*(window:\s*)?true$")
        tip = read("PlayerPanelTip.cs")
        shared = tip.split("internal static void TickWindow()", 1)[1].split("internal static void ReleaseOwner(", 1)[0]
        self.assertIn("if (_window) Go();", shared)
        self.assertEqual(set(re.findall(r"PlayerPanelRows\.(\w+)", shared)), {"Pixel"})

    def test_the_hand_cards_ask_for_the_same_pictures(self):
        manager = read("HandCardDisplayManager.cs")
        self.assertRegex(manager, r"List<string> GetCardImageCandidates\([^)]*\) =>\s+CardPictures\.Of\(")


if __name__ == "__main__":
    unittest.main()
