using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class HandRosterPolicyTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool cond, string message)
    {
        _checks++;
        if (!cond)
        {
            _failed++;
            Console.WriteLine("FAIL: " + message);
        }
    }

    public static int Main()
    {
        TestGrouping();
        TestLiveSyncEvaluation();
        TestAutoCollapseAndHoverPause();

        Console.WriteLine($"HandRosterPolicyTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestGrouping()
    {
        var items = new List<HandRosterCardItem>
        {
            new HandRosterCardItem { OriginalIndex = 0, CardId = 10004, PurifyNum = 0, IsTemp = false, BattleCost = 1 },
            new HandRosterCardItem { OriginalIndex = 1, CardId = 10003, PurifyNum = 0, IsTemp = false, BattleCost = 1 },
            new HandRosterCardItem { OriginalIndex = 2, CardId = 10004, PurifyNum = 0, IsTemp = false, BattleCost = 1 },
            new HandRosterCardItem { OriginalIndex = 3, CardId = 10004, PurifyNum = 0, IsTemp = true, BattleCost = 1 },
            new HandRosterCardItem { OriginalIndex = 4, CardId = 21022, PurifyNum = 1, IsTemp = false, BattleCost = 0 },
            new HandRosterCardItem { OriginalIndex = 5, CardId = 21022, PurifyNum = 2, IsTemp = false, BattleCost = 0 },
            new HandRosterCardItem { OriginalIndex = 6, CardId = 0, PurifyNum = 0, IsTemp = false, BattleCost = 0 },
        };

        var merged = HandRosterPolicy.GroupCards(items, mergeSame: true);
        Check(merged.Count == 5, $"merged count expected 5 got {merged.Count}");
        Check(merged[0].CardId == 10004 && merged[0].Count == 2 && merged[0].RepresentativeIndex == 0, "identical cards merge in first-seen order");
        Check(merged[1].CardId == 10003 && merged[1].Count == 1, "single card preserved");
        Check(merged[2].CardId == 10004 && merged[2].IsTemp && merged[2].Count == 1, "temp card stays distinct from permanent");
        Check(merged[3].PurifyNum == 1 && merged[4].PurifyNum == 2, "different purify progress stays distinct");

        var unmerged = HandRosterPolicy.GroupCards(items, mergeSame: false);
        Check(unmerged.Count == 6 && unmerged[0].Count == 1 && unmerged[2].Count == 1, "unmerged preserves all known cards individually and skips CardId<=0");

        // Effective cost normalization merges cards where one snapshot carries BattleCost=-1 and another carries cfg.Cost
        Check(HandRosterPolicy.NormalizeEffectiveCost(-1, 2) == 2 && HandRosterPolicy.NormalizeEffectiveCost(1, 2) == 1, "NormalizeEffectiveCost resolves fallback cleanly");
        var normItems = new List<HandRosterCardItem>
        {
            new HandRosterCardItem { OriginalIndex = 0, CardId = 10001, BattleCost = HandRosterPolicy.NormalizeEffectiveCost(-1, 1) },
            new HandRosterCardItem { OriginalIndex = 1, CardId = 10001, BattleCost = HandRosterPolicy.NormalizeEffectiveCost(1, 1) },
        };
        var normMerged = HandRosterPolicy.GroupCards(normItems, mergeSame: true);
        Check(normMerged.Count == 1 && normMerged[0].Count == 2, "normalized effective cost merges identical cards");
    }

    private static void TestLiveSyncEvaluation()
    {
        var selfView = HandRosterPolicy.EvaluateSync(4, 4, 5, isLatest: false, isFetching: true, isSelf: true);
        Check(!selfView.IsOutdated && !selfView.IsWarning && selfView.BadgeText == "", "self player never shows stale warning");

        var drew = HandRosterPolicy.EvaluateSync(4, 4, 6, isLatest: true, isFetching: false, isSelf: false);
        Check(drew.UnknownTailCount == 2 && drew.MissingFromLocalCount == 0 && drew.IsWarning && drew.BadgeText == "待同步 +2", "teammate draw creates +2 unknown tail and warning");

        var played = HandRosterPolicy.EvaluateSync(5, 5, 3, isLatest: true, isFetching: false, isSelf: false);
        Check(played.UnknownTailCount == 0 && played.MissingFromLocalCount == 2 && played.IsWarning && played.BadgeText == "已出牌 -2", "teammate play creates -2 stale warning");

        var fetchingDelta = HandRosterPolicy.EvaluateSync(3, 3, 4, isLatest: false, isFetching: true, isSelf: false);
        Check(fetchingDelta.BadgeText == "同步中 +1" && fetchingDelta.IsWarning, "fetching with delta shows 同步中 +1");

        var fresh = HandRosterPolicy.EvaluateSync(4, 4, 4, isLatest: true, isFetching: false, isSelf: false);
        Check(!fresh.IsOutdated && !fresh.IsWarning && fresh.BadgeText == "" && fresh.UnknownTailCount == 0, "exact match shows clean fresh state");
    }

    private static void TestAutoCollapseAndHoverPause()
    {
        var state = new HandRosterState();
        state.BeginSession("room1/100");
        Check(state.ShouldAutoExpandSession("room1/100"), "new session eligible for auto-expand");
        state.MarkSessionAutoExpanded("room1/100");
        Check(!state.ShouldAutoExpandSession("room1/100"), "auto-expand is strictly one-shot per session");

        Check(HandRosterPolicy.EntryCollapseSeconds(0) == 0, "entry collapse disabled when auto-collapse=0");
        Check(HandRosterPolicy.EntryCollapseSeconds(5) == 30, "entry collapse uses 30s when auto-collapse>0");

        // Manual toggle with 5s auto-collapse
        state.Toggle(2001L, now: 10f, autoCollapseSeconds: 5);
        Check(state.IsExpanded(2001L), "expanded after toggle");
        Check(!state.TickTimers(14.5f) && state.IsExpanded(2001L), "stays open before 5s deadline");

        // Hover pauses timer at t=14.5 (remaining = max(1.0, 0.5) = 1.0s grace)
        state.SetHovered(2001L, true, 14.5f);
        Check(!state.TickTimers(25.0f) && state.IsExpanded(2001L), "stays open indefinitely while hovered");

        // Fresh snapshot while hovered resets remaining pause to full 5s
        state.ExtendOnSnapshot(2001L, 25.0f);
        state.SetHovered(2001L, false, 26.0f);
        Check(!state.TickTimers(30.5f) && state.IsExpanded(2001L), "extended to 5s after unhovering");
        Check(state.TickTimers(31.1f) && !state.IsExpanded(2001L), "auto-collapses cleanly after extended deadline");

        // Entry auto-expand with 30s timer
        state.OpenForEntry(2002L, now: 50f, collapseSeconds: 30);
        Check(!state.TickTimers(79.5f) && state.IsExpanded(2002L), "entry auto-expand stays open for 30s");
        Check(state.TickTimers(80.1f) && !state.IsExpanded(2002L), "entry auto-expand closes after 30s");
    }
}
