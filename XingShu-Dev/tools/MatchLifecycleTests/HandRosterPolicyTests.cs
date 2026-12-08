using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace UnityEngine
{
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin => x;
        public float xMax => x + width;
        public float yMin => y;
        public float yMax => y + height;
        public Vector2 center => new Vector2(x + width * 0.5f, y + height * 0.5f);
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
}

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
        TestCompactLabelAndBadgeSizing();
        TestLiveSyncEvaluation();
        TestDoubleRowLayout();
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

    private static void TestCompactLabelAndBadgeSizing()
    {
        // Regression for PC card=46.4px (innerW=43.4px): "攻击(中)", "攻击(大)", "防御(特大)" must NOT truncate to "攻击(" / "防御(特"
        string n1 = HandRosterPolicy.FormatCompactCardName("攻击(中)", 41.4f, 11, 8, out int f1);
        Check(n1 == "攻击(中)" && f1 >= 8, $"攻击(中) should keep full name, got '{n1}' @ {f1}px");

        string n2 = HandRosterPolicy.FormatCompactCardName("攻击(大)", 41.4f, 11, 8, out int f2);
        Check(n2 == "攻击(大)" && f2 >= 8, $"攻击(大) should keep full name, got '{n2}' @ {f2}px");

        string n3 = HandRosterPolicy.FormatCompactCardName("防御(特大)", 41.4f, 11, 8, out int f3);
        Check(n3 == "防御(特大)" && f3 >= 8, $"防御(特大) should keep full name, got '{n3}' @ {f3}px");

        string nLong = HandRosterPolicy.FormatCompactCardName("名刀：嘎呜切超长测试", 41.4f, 11, 8, out int fLong);
        Check(nLong.EndsWith("…") && fLong == 8, $"very long name trims cleanly with ellipsis, got '{nLong}'");

        // Regression for count badge clipping "×2" / "×3" -> "×"
        float w2 = HandRosterPolicy.ComputeCountBadgeWidth("×2", 11, 1f, 46.4f);
        float w3 = HandRosterPolicy.ComputeCountBadgeWidth("+3", 11, 1f, 46.4f);
        float w12 = HandRosterPolicy.ComputeCountBadgeWidth("×12", 11, 1f, 46.4f);
        Check(w2 >= 22f && w2 <= 34f, $"×2 badge width should fit cleanly without wrapping, got {w2}");
        Check(w3 >= 22f && w3 <= 34f, $"+3 badge width should fit cleanly without wrapping, got {w3}");
        Check(w12 >= 28f && w12 <= 34f, $"×12 badge width should expand cleanly, got {w12}");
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

    private static void TestDoubleRowLayout()
    {
        Check(HandRosterPolicy.CardsPerRow(1, true) == 1, "1 item -> 1 per row");
        Check(HandRosterPolicy.CardsPerRow(5, true) == 3, "5 items doubleRow -> 3 per row");
        Check(HandRosterPolicy.CardsPerRow(8, true) == 4, "8 items doubleRow -> 4 per row");
        Check(HandRosterPolicy.CardsPerRow(8, false) == 8, "8 items singleRow -> 8 per row");

        var safe = new Rect(0, 0, 1920, 1080);
        float ratio = Math.Min(1920f / 1600f, 1080f / 900f);
        var plans = new HandRosterPlan[4];
        for (int i = 0; i < 4; i++)
        {
            var head = new Rect(60 * ratio, (90 + i * 112) * ratio, 250 * ratio, 106 * ratio);
            var p = HandRosterLayout.Build(head, safe, 112 * ratio, 8, 0.9f, expanded: true, mobile: false, doubleRow: true);
            plans[i] = p;
            Check(p.Valid && p.Rows == 2 && p.PerRow == 4, $"doubleRow row {i} valid 2x4");
            Check(p.Bounds.height <= 112 * ratio + 0.01f, $"doubleRow row {i} fits within player lane");
            for (int idx = 0; idx < 8; idx++)
            {
                float x = HandRosterLayout.CardX(p, idx, 0f);
                float y = HandRosterLayout.CardY(p, idx);
                Check(x >= p.Gap - 0.01f && x + p.CardWidth <= p.GridWidth - p.Gap + 0.01f, $"doubleRow card {idx} X inside grid");
                Check(y >= p.Gap - 0.01f && y + p.CardHeight <= p.GridHeight - p.Gap + 0.01f, $"doubleRow card {idx} Y inside grid");
            }
        }
        for (int i = 0; i < 3; i++)
        {
            Check(plans[i].Bounds.yMax < plans[i + 1].Bounds.yMin, $"doubleRow adjacent rows {i} and {i + 1} do not overlap");
        }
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
