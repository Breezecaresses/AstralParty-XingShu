"""The "report a problem" button of the window in the game. Source text only."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
RUNTIME = ROOT / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"
WEB = ROOT / "AstralParty-Hub/src"


class ReportLink(unittest.TestCase):
    link = (RUNTIME / "Utilities/FeedbackLink.cs").read_text(encoding="utf-8-sig")
    form = (WEB / "shared/feedbackLink.ts").read_text(encoding="utf-8-sig")

    def test_the_form_knows_every_word_of_the_address(self):
        for name in re.findall(r"[?&](\w+)=", self.link):
            self.assertRegex(self.form, rf"write: '1'|params\.get\('{name}'\)", name)
            if name != "write":
                self.assertIn(f"params.get('{name}')", self.form)

    def test_both_cut_the_version_at_the_same_length(self):
        here = re.search(r"VersionMost = (\d+)", self.link)[1]
        there = re.search(r"VERSION_MOST = (\d+)", self.form)[1]
        self.assertEqual(here, there)

    def test_the_address_carries_versions_and_nothing_else(self):
        game = (RUNTIME / "UI/Center/CenterGame.cs").read_text(encoding="utf-8-sig")
        report = game[game.index("override Action Report"):game.index("override List<CenterDeed> QuickDeeds")]
        self.assertIn("FeedbackLink.Address(runtime, game, android)", report)
        self.assertNotRegex(report, r"(?i)uid|nick|account|dataPath|persistent")

    def test_the_launcher_knows_the_address_the_game_opens(self):
        address = re.search(r'InLauncher = "(xingshu://\w+)"', self.link)[1]
        hub = ROOT / "AstralParty-Hub/src-tauri/src"
        self.assertIn(f'build_payload("{address}")', (hub / "deep_link.rs").read_text(encoding="utf-8-sig"))
        self.assertIn('"feedback_form".to_string()', (hub / "xing_shu/bridge/server.rs").read_text(encoding="utf-8-sig"))
        client = RUNTIME.parent / "XingShu/Bridge/XingShuBridgeClient.cs"
        self.assertIn('HubCan(env, "feedback_form")', client.read_text(encoding="utf-8-sig"))


if __name__ == "__main__":
    unittest.main()
