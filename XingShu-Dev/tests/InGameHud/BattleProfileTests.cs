using System;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

internal static class BattleProfileTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    private static void TestEligibilityAndSafetyPolicy()
    {
        Check(BattleProfilePolicy.CanInspectPlayer(1681134L, false), "real human player is inspectable");
        Check(!BattleProfilePolicy.CanInspectPlayer(1681134L, true), "bot player is skipped");
        Check(!BattleProfilePolicy.CanInspectPlayer(0L, false), "zero UID is skipped");
        Check(!BattleProfilePolicy.CanInspectPlayer(-5L, false), "negative UID is skipped");

        Check(BattleProfilePolicy.ShouldGuardBattleAccountWindow(true, false, false, false), "guard active in battle scene");
        Check(BattleProfilePolicy.ShouldGuardBattleAccountWindow(false, true, false, false), "guard active during active room battle");
        Check(BattleProfilePolicy.ShouldGuardBattleAccountWindow(false, false, true, false), "guard active during spectate");
        Check(BattleProfilePolicy.ShouldGuardBattleAccountWindow(false, false, false, true), "guard active during replay");
        Check(!BattleProfilePolicy.ShouldGuardBattleAccountWindow(false, false, false, false), "lobby/room wait does not hide replay/progression/chat");

        Check(BattleProfilePolicy.ShouldHidePlayReplayButton(true), "Play Replay hidden during battle");
        Check(!BattleProfilePolicy.ShouldHidePlayReplayButton(false), "Play Replay preserved outside battle");
        Check(BattleProfilePolicy.ShouldHideGameProgressionButton(true), "Game Progression hidden during battle");
        Check(!BattleProfilePolicy.ShouldHideGameProgressionButton(false), "Game Progression preserved outside battle");
        Check(BattleProfilePolicy.ShouldHideChatOperator(true, BattleProfilePolicy.OperatorMsgIdChat), "Chat operator hidden in battle/spectate");
        Check(!BattleProfilePolicy.ShouldHideChatOperator(true, 8), "Modify Remark (msgId=8) preserved in battle");
        Check(!BattleProfilePolicy.ShouldHideChatOperator(true, 5), "Remove Friend (msgId=5) preserved in battle");
        Check(!BattleProfilePolicy.ShouldHideChatOperator(true, 1), "Add Friend (msgId=1) preserved in battle");
        Check(!BattleProfilePolicy.ShouldHideChatOperator(false, BattleProfilePolicy.OperatorMsgIdChat), "Chat preserved outside battle");

        Check(BattleProfilePolicy.ShouldAutoCloseOnContextChange(true, true, false), "auto-closes on leaving battle if opened by module");
        Check(!BattleProfilePolicy.ShouldAutoCloseOnContextChange(false, true, false), "does not interfere if not opened by module");
        Check(!BattleProfilePolicy.ShouldAutoCloseOnContextChange(true, true, true), "stays open while still in battle");
        Check(!BattleProfilePolicy.ShouldAutoCloseOnContextChange(true, false, false), "stays open in room/hero select");

        Check(BattleProfilePolicy.ResolveDisplayNick("  璀璨  ", 1681134L) == "璀璨", "trims valid nick");
        Check(BattleProfilePolicy.ResolveDisplayNick("", 1681134L) == "UID:1681134", "falls back to UID string");
        Check(BattleProfilePolicy.ResolveDisplayLevel(38) == 38, "keeps positive level");
        Check(BattleProfilePolicy.ResolveDisplayLevel(0) == 1, "clamps zero level to 1");
    }

    private static void TestRequestGate()
    {
        var gate = new BattleProfileRequestGate();
        Check(!gate.IsBusy(10.0), "starts idle");
        Check(gate.TryBegin(1001L, 10.0, 4.0), "first request succeeds");
        Check(gate.IsBusy(10.5) && gate.PendingPlayerId(10.5) == 1001L, "busy while in flight");
        Check(!gate.TryBegin(1002L, 11.0, 4.0), "blocks rapid duplicate click while in flight");
        Check(!gate.IsBusy(14.0), "auto-releases after timeout");
        Check(gate.TryBegin(1002L, 14.0, 4.0), "accepts new request after timeout");
        gate.Complete(1001L);
        Check(gate.IsBusy(14.5), "stale callback for previous player does not clear active request");
        gate.Complete(1002L);
        Check(!gate.IsBusy(14.5), "matching callback clears gate immediately");
    }

    private static void TestPanelProfileLayout()
    {
        for (int percent = 70; percent <= 140; percent += 5)
        {
            foreach (bool phone in new[] { false, true })
            {
                float scale = percent / 100f;
                float size = PanelProfile.Size(scale, phone);
                PanelBox icon = PanelProfile.Around(PanelProfile.Picture * size);
                PanelBox reach = PanelProfile.Reach(scale, phone);
                Check(reach.X <= icon.X && reach.Right >= icon.Right && reach.Y <= icon.Y && reach.Bottom >= icon.Bottom,
                    "click reach covers entire profile badge");
                Check(!phone || (reach.W >= 52f && reach.H >= 52f), "mobile tap target >= 52u");
                Check(reach.Y >= 0f && reach.Bottom <= PanelGrid.Pitch, "stays inside its own player row");
            }
        }

        // Default placement does not collide with Like medal, Hand card, or Strip left edge
        PanelBox profileIcon = PanelProfile.Around(PanelProfile.Picture);
        PanelBox profileReach = PanelProfile.Reach(1f, false);
        PanelBox medalReach = PanelMedal.Reach(1f, false);
        PanelBox handReach = PanelHand.Reach(1f, false);
        Check(!profileReach.Meets(medalReach), "profile button never overlaps like medal");
        Check(!profileReach.Meets(handReach), "profile button never overlaps hand card");
        Check(profileIcon.Right <= 112f, "profile badge stays left of the strip/chips/name column");
        Check(profileIcon.Y >= PanelOffline.MiddleY + PanelOffline.Height * 0.5f, "profile badge stays below offline tape");
        Check(PanelProfile.Size(1f, true) > PanelProfile.Size(1f, false), "mobile icon scales larger than desktop");
    }

    private static void Main()
    {
        TestEligibilityAndSafetyPolicy();
        TestRequestGate();
        TestPanelProfileLayout();
        Console.WriteLine("PASS: " + _checks + " battle-profile policy, gate & layout checks");
    }
}
