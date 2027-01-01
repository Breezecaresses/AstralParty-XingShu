"""Source-level contracts for the hands of the others: what only the game itself could run."""
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


HOST = read("XingShu/Runtime/XingShuRuntimeHost.cs")
HUB = read("XingShu/Bridge/XingShuBridgeClient.cs")
PHONE = read("XingShu/Runtime/AndroidCloudHands.cs")
PAGE = read("XingShuRuntime/Utilities/HandsPhonePage.cs")
ROSTER = read("XingShuRuntime/Utilities/HandCardRoster.cs")


def method(source, head):
    start = source.index(head)
    margin = start - source.rindex("\n", 0, start) - 1
    return source[start:source.index("\n" + " " * margin + "}", start)]


class HandsRelay(unittest.TestCase):
    def test_the_main_thread_ends_the_hands_that_were_passed_on(self):
        self.assertIn("message.messageType == BridgeProtocol.TypeHandTruthMirrorEnd) XingShuBridgeClient.Instance.HandleHandTruthMirrorEnd(message)", HOST)
        self.assertIn("message.messageType == XingShuBridgeClient.LinkLost) XingShuBridgeClient.Instance.HandleLinkLost()", HOST)
        # The thread that notices the loss only leaves a message.
        cleanup = HUB[HUB.index("private void CleanupSession()"):HUB.index("private void ApplyBackoff(")]
        self.assertNotIn("EndRelayedHands", cleanup)
        self.assertLess(cleanup.index("_mainThreadMessages.Clear()"), cleanup.index("Create(LinkLost"))

    def test_hands_that_are_passed_on_are_marked(self):
        self.assertIn("SpectatorStateStore.RecordRelayedSnapshot(payload)", HUB)
        self.assertNotIn("SpectatorStateStore.RecordSnapshot(", HUB)

    def test_a_phone_tells_an_expired_binding_from_none(self):
        self.assertEqual(len(re.findall(r"ExpireSession\((?:uid|_authorizedUid)\);", PHONE)), 2)
        # Reset forgets the account, so the mark has to come after it.
        expire = PHONE[PHONE.index("private static void ExpireSession("):]
        self.assertLess(expire.index("Reset("), expire.index("MarkExpired("))
        self.assertIn("ForgetExpired(_authorizedUid)", PHONE)

    def test_a_phone_is_not_told_what_it_cannot_use(self):
        said = [line for line in PHONE.splitlines() if ("Status" in line or "Reset(" in line or '? "' in line or ': "' in line) and "LogLifecycle" not in line]
        for word in ("QQ Bot", "启动器", "席位", "快照", "全端同步", "云端"):
            self.assertFalse([line for line in said if word in line], word)


    def test_a_new_code_takes_the_place_of_one_that_cannot_be_sent(self):
        fetch = method(PAGE, "private void Fetch()")
        self.assertIn("AndroidCloudHands.RenewPairingCode();", fetch)
        self.assertNotIn("IsPairing", fetch)
        for done in ("IsBound", "PairingCommand != null", "IsFetchingCode"):
            self.assertIn("AndroidCloudHands." + done, fetch)
        renew = method(PHONE, "internal static void RenewPairingCode()")
        self.assertIn("_fetchingCode || PairingCommand != null) return;", renew)
        self.assertLess(renew.index("_requestId = _verifier = _pairingCommand"), renew.index("StartPairingCode();"))
        # Only the question about the old code is dropped, not a binding by the helper app.
        self.assertIn("_onComplete == CompleteLogin", renew)
        self.assertIn("Status = CodeExpired;", method(PHONE, "internal static void Tick()"))

    def test_the_steps_stay_until_somebody_leaves_them(self):
        self.assertEqual(re.findall(r"_steps = (?:_instance\._pressed = )?(\w+);", PAGE), ["false", "true", "false"])

    def test_no_tag_in_a_replay_or_in_a_match_of_others(self):
        run = method(ROSTER, "private bool Run()")
        self.assertIn("PlayerPanelRows.Tutorial) return false;", run)
        self.assertIn("bool playing = !HandSessionLifecycle.Watching() && !HandSessionLifecycle.Replaying();", run)
        self.assertIn("AutoExpandOnEnter || OpenedOnce)", run)

    def test_nobody_is_told_that_the_hands_open_by_themselves(self):
        for path in ROOT.rglob("*.cs"):
            text = path.read_text(encoding="utf-8-sig")
            for word in ("会自动显示队友的手牌", "手牌会自动显示", "允许观战"):
                self.assertNotIn(word, text, path.name)


class HandsTagRoomTests(unittest.TestCase):
    # Of everything on the screen the tag is the one that makes room, so none of the others may look for it.
    def test_the_tag_keeps_off_everything_else(self):
        tag = read("XingShuRuntime/Utilities/HandsTag.cs")
        around = tag.split("private void Around(", 1)[1].split("private static readonly Predicate", 1)[0]
        for part in ("RightEdge.Statistics", "RightEdge.Table", "RightEdge.Chips", "RightEdge.Tiles", "RightEdge.Clues", "RightEdge.Messages",
                     "RightEdge.Lists", "TeamPickView.Cover", "VoiceSubtitleRuntime.Occupied", "GetChild(ActionBar)", "GetChild(Speed)", "speed.width > 0f",
                     "MutatorAidRuntime.Occupied", "BonnieStagesRuntime.Occupied"):
            self.assertIn(part, around)
        for other in ("MutatorAidRuntime", "BonnieStagesRuntime"):
            self.assertNotIn("HandsTag", read("XingShuRuntime/Utilities/" + other + ".cs"))


if __name__ == "__main__":
    unittest.main()
