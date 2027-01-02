"""The ball on the desk: the wiring in the game, checked against the source text."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


def method(source, head):
    start = source.index(head)
    margin = source[source.rindex("\n", 0, start) + 1:start]
    return source[start:source.index("\n" + margin + "}", start)]


BALL = read("XingShuRuntime/Utilities/AssistBallGUI.cs")
GREETING = read("XingShuRuntime/Utilities/AssistBallGUI.Greeting.cs")
LINK = read("XingShuRuntime/Utilities/DeskBallLink.cs")
POLICY = read("XingShuRuntime/Utilities/DeskBallPolicy.cs")
HOST = read("XingShu/Runtime/XingShuRuntimeHost.cs")
HUB = read("XingShu/Bridge/XingShuBridgeClient.cs")


class DeskBall(unittest.TestCase):
    def test_a_phone_has_nothing_of_it(self):
        for source in (LINK, POLICY):
            self.assertTrue(source.startswith("#if !XINGSHU_ANDROID_PREVIEW"))
            self.assertTrue(source.rstrip().endswith("#endif"))
        outside = re.sub(r"#if !XINGSHU_ANDROID_PREVIEW.*?#(?:endif|else)", "", HOST, flags=re.S)
        self.assertNotIn("DeskBall", outside)
        self.assertIn("if (XingShuMobileUIHelper.IsMobile || _away == away) return;", method(BALL, "internal void SetAway(bool away)"))

    def test_only_a_launcher_that_knows_it_is_told(self):
        self.assertIn('_hubHasDeskBall = HubCan(env, "desk_ball");', HUB)
        self.assertIn("_hubHasDeskBall = false;", HUB[HUB.index("private void CleanupSession()"):HUB.index("private void ApplyBackoff(")])
        # An older launcher turns away whoever says more about themselves.
        self.assertNotIn("desk_ball", HUB[HUB.index("private void SendHello()"):HUB.index("private void SendHeartbeatInternal()")])
        self.assertIn("if (!linked ||", method(LINK, "internal static void Tick()"))
        self.assertIn("if (!XingShuBridgeClient.Instance.HubHasDeskBall) return;", method(LINK, "internal static void Execute("))

    def test_the_main_thread_does_what_the_launcher_asks_for(self):
        queue = HUB[HUB.index("case BridgeProtocol.TypeHandTruthMirrorEnd:"):HUB.index("case BridgeProtocol.TypeError:")]
        self.assertIn("case BridgeProtocol.TypeBallCommand:", queue)
        self.assertIn("message.messageType == XingShuBridgeClient.LinkLost) XingShuRuntime.Utilities.DeskBallLink.Lost();", HOST)
        self.assertIn("message.messageType == BridgeProtocol.TypeBallCommand) XingShuRuntime.Utilities.DeskBallLink.Execute(message);", HOST)
        self.assertLess(HOST.index("DeskBallLink.Linked();"), HOST.index("DeskBallLink.Execute("))

    def test_the_launcher_reads_every_message(self):
        # The word belongs to the connection, and the launcher looks for it in the text.
        self.assertNotIn("generation", POLICY + LINK)

    def test_on_the_desk_it_is_neither_seen_nor_clicked_in_the_game(self):
        self.assertIn("internal bool IsHere => _visible && !_away;", BALL)
        self.assertIn("_ballRootObj.SetActive(IsHere);", method(BALL, "private void ApplyBallVisibility()"))
        self.assertIn("if (IsHere && _pointerId == int.MinValue)", method(BALL, "internal void PointerDown("))
        self.assertIn("Register(this, () => IsHere, ", BALL)
        drawn = method(BALL, "private void OnGUI()")
        self.assertLess(drawn.index("if (_away)"), drawn.index("DrawModernBall();"))

    def test_what_makes_room_for_it_does_not_move(self):
        share = next(line for line in BALL.splitlines() if "internal static Rect BallShare" in line)
        self.assertIn("!Instance._visible", share)
        self.assertNotIn("_away", share)

    def test_the_launcher_hears_from_it_before_there_is_a_ball(self):
        say = method(LINK, "private static void Say(bool anyway)")
        self.assertLess(say.index('["ready"] = false'), say.index("News.Tell("))
        self.assertIn("_greeted = false;", method(LINK, "private static void Begin()"))

    def test_a_new_ball_waits_for_the_one_on_the_desk(self):
        say = method(LINK, "private static void Say(bool anyway)")
        self.assertIn("_greeted && !_met", LINK)
        self.assertIn("if (first) ball.SetAway(true);", say)
        # In the same frame, or both would be seen until the next look.
        self.assertIn("&& !(ball != null && IsNew)) return;", method(LINK, "internal static void Tick()"))
        self.assertLess(say.index("ball.SetAway(true);"), say.index("News.Tell("))
        self.assertIn("_met = false;", method(LINK, "private static void Begin()"))
        # What was never drawn has no place, and the launcher would take it for a ball that is not ready.
        away = method(BALL, "internal void SetAway(bool away)")
        self.assertLess(away.index("DrawBall();"), away.index("_away = away;"))

    def test_a_change_of_size_does_not_bring_back_a_hidden_ball(self):
        self.assertNotIn("_visible", method(BALL, "private void LoadConfig()"))

    def test_a_medal_waits_until_the_ball_is_back(self):
        tells = method(GREETING, "private bool TellsMedal(double now)")
        self.assertIn("if (_away || !CanGreet()", tells)
        self.assertLess(tells.index("if (_away"), tells.index("Case.Tell("))

    def test_the_centre_stays_open(self):
        away = method(BALL, "internal void SetAway(bool away)")
        self.assertIn("SetMenuOpen(open: false);", away)
        self.assertNotIn("XingShuUICenter.Close", away)


if __name__ == "__main__":
    unittest.main()
