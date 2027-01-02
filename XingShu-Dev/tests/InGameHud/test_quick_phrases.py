"""Source-level contracts for talking to the team with the means of the game."""
import json
import unittest
from pathlib import Path


REPO = Path(__file__).resolve().parents[3]
ROOT = REPO / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


PHRASES = read("Utilities/QuickPhraseRuntime.cs")


class QuickPhrases(unittest.TestCase):
    def test_only_among_the_players_of_a_cooperative_match(self):
        together = PHRASES.split("private static bool Together(", 1)[1].split(";", 1)[0]
        for part in ("room.IsPVE()", "!room.IsSingleGameModel()", "PlayerIsWatcher() != true", "IsReplay != true", "!XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession()"):
            self.assertIn(part, together)
        self.assertIn("!Together(logic, room)", PHRASES.split("private static bool CanMark(", 1)[1].split("private static bool Together(", 1)[0])
        self.assertIn("!Together(logic, room)", PHRASES.split("private void Add(", 1)[1])

    def test_the_game_says_when_it_is_too_soon(self):
        say = PHRASES.split("private static void Say(", 1)[1].split("// ── a finger that rests", 1)[0]
        self.assertLess(say.index("SendChatLicense()"), say.index("new BattlePlayerMarkMessage("))
        self.assertEqual(1, PHRASES.count("RequestSendMessageC2S("))

    def test_a_finger_gets_the_wheel_of_the_game(self):
        hold = PHRASES.split("private void Hold()", 1)[1].split("// ── the wheel for a teammate", 1)[0]
        self.assertIn("expression.ShowPlayerMenu(target, who.player.Id)", hold)
        self.assertNotIn("Say(", hold)
        self.assertLess(hold.index("if (PanelTip.Open) return;"), hold.index("ShowPlayerMenu("))
        self.assertLess(hold.index("Stage.inst.CancelClick("), hold.index("ShowPlayerMenu("))

    def test_the_wheel_keeps_what_it_says_to_a_teammate(self):
        wheel = PHRASES.split("// ── the wheel for a teammate", 1)[1].split("// ── more sentences", 1)[0]
        for part in ("btn_", "RefreshPlayerMenuItem", "type.selectedIndex"):
            self.assertNotIn(part, wheel)
        for part in ("!Together(logic, room)", "player.TeamId != self.TeamId", "player.Id == self.Id", "menu.AddChild(middle)"):
            self.assertIn(part, wheel)

    def test_the_marking_of_the_game_goes_first(self):
        self.assertIn("MarkManager.IsActive) return false;", PHRASES)
        self.assertIn("theirs == key.Key) return false;", PHRASES)

    def test_the_list_of_the_game_itself_stays_as_it_is(self):
        add = PHRASES.split("private void Add(", 1)[1].split("private static QuickPhrase Phrase(", 1)[0]
        self.assertIn("new List<ChatInfoConfigure>(listed)", add)
        self.assertNotIn("listed.Add(", add)
        self.assertLess(add.index("Listed.SetValue(window, longer)"), add.index("Lengthen(list, style, listed.Count, longer, phone, content.height)"))

    def test_mobile_list_keeps_native_height_cap_and_no_rollout_leak(self):
        lengthen = PHRASES.split("private void Lengthen(", 1)[1].split("private static QuickPhrase Phrase(", 1)[0]
        self.assertIn("if (phone && contentHeight > 0f) room = Mathf.Min(room, contentHeight * 0.6f);", lengthen)
        self.assertIn("if (!phone)", lengthen)
        self.assertIn("_rollOutHooked = true;", lengthen)
        leave = PHRASES.split("private void Leave()", 1)[1].split("private static bool Within(", 1)[0]
        self.assertIn("if (_rollOutHooked) _list.onRollOut.Remove((EventCallback0)Left);", leave)
        self.assertIn("_style = null;", leave)
        self.assertIn("Leave();", PHRASES.split("private void OnDisable()", 1)[1].split("private void OnDestroy()", 1)[0])
        self.assertIn("Leave();", PHRASES.split("private void OnDestroy()", 1)[1].split("// ── the frame", 1)[0])
        self.assertIn("key.Modifiers == XingShuHotkeyModifiers.None", PHRASES.split("private static bool KeyIsOurs()", 1)[1].split("private static bool CanMark(", 1)[0])

    def test_its_key_is_none_that_the_game_starts_with(self):
        # Of both builds: skill Q, move E, marking G, measuring J or F, the camera, replays and the list of rooms.
        key = read("Core/XingShuHotkeys.cs").split("XingShuConfigKeys.QuickFocusHotkey, KeyCode.", 1)[1].split(")", 1)[0]
        self.assertNotIn(key, ("W", "A", "S", "D", "Q", "E", "G", "J", "F", "Z", "C", "Return", "Space", "F5", "None"))

    def test_the_module_is_known_everywhere(self):
        modules = json.loads((REPO / "AstralParty-Hub/src/shared/launcherModules.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(["quick-phrases"], [module["id"] for module in modules if "QuickPhraseRuntime" in module["types"]])
        for name in ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", "AstralParty-Hub/src/xs/launcher/glyphPaths.ts",
                     "AstralParty-Hub/src/xs/launcher/modCopy.ts", "AstralParty-Hub/src/xs/web/mods/words.ts",
                     "tools/generate_android_core_manifest.py"):
            self.assertIn("quick-phrases", (REPO / name).read_text(encoding="utf-8-sig"), name)


if __name__ == "__main__":
    unittest.main()
