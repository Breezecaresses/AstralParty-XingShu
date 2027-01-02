"""How the last matches and the likes after them are tied to the game, read from the source text."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "src" / "XingShu.Runtime"
RUNTIME = ROOT / "XingShuRuntime"


def read(path):
    return path.read_text(encoding="utf-8-sig")


class CreditMatchesTest(unittest.TestCase):
    matches = read(RUNTIME / "Utilities" / "CreditGuardRuntime.Matches.cs")
    guard = read(RUNTIME / "Utilities" / "CreditGuardRuntime.cs")

    def test_only_the_own_match_is_kept(self):
        text = read(ROOT / "XingShu" / "Runtime" / "GameLibraryExporter.cs")
        body = text[text.index("void ObserveSettlement(party.protocol.GameFinishS2C"):]
        for word in ("IsReplay", "PlayerIsWatcher"):
            self.assertLess(body.index(word), body.index("CreditGuardRuntime.KeepMatch("), word)

    def test_no_sticker_over_a_replay_or_another_room(self):
        body = self.matches[self.matches.index("UIBattleSettlementPanel PagesOf("):]
        for word in ("match.Room", "IsReplay", "PlayerIsWatcher"):
            self.assertIn(word, body)

    def test_nobody_is_asked_without_a_login(self):
        self.assertIn("while (_signed && _likes.Next(StandOf, _likeAlong,", self.matches)
        self.assertIn("known == null || !known.Signed ? LikeStand.Unknown", self.matches)

    def test_who_has_left_is_what_the_game_shows(self):
        self.assertIn("!player.Property.Online.Value", self.matches)

    def test_it_is_gone_before_a_picture_is_taken(self):
        body = self.matches[self.matches.index("void LateUpdate()"):]
        self.assertIn("TickLikes(", body[:body.index("\n        }")])

    def test_another_account_starts_afresh(self):
        body = self.guard[self.guard.index("nextLocalUid != _localUid"):]
        self.assertIn("_likes.Begin(null);", body[:body.index("_localUid = nextLocalUid;")])
        # Signing in on the last page must not lose the match.
        body = self.guard[self.guard.index("void ForgetAccount()"):]
        self.assertNotIn("_likes", body[:body.index("\n        }")])

    def test_the_stickers_go_with_the_module(self):
        body = self.guard[self.guard.index("void OnDestroy()"):]
        self.assertIn("_stickers?.Clear();", body[:body.index("\n        }")])

    def test_the_buttons_of_the_game_are_left_alone(self):
        # The module for the praise of the game presses them too, and the game locks them by itself.
        text = read(RUNTIME / "Utilities" / "CreditStickerView.cs")
        for word in ("btn_Praise", "btn_AddFriend"):
            self.assertNotIn(word, text)
        self.assertEqual(text.count("onClick"), 1)

    def test_it_takes_presses_only_while_it_can_be_taken_back(self):
        text = read(RUNTIME / "Utilities" / "CreditStickerView.cs")
        self.assertIn("_layer.touchable = held;", text)
        self.assertEqual(text.count("touchable"), 2)

    def test_what_still_waits_goes_out_with_the_page(self):
        self.assertIn("_likes.Pages(pages != null);", self.matches)


if __name__ == "__main__":
    unittest.main()
