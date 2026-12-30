using System;
using System.Collections.Generic;
using XingShuRuntime.Social;
using XingShuRuntime.Targeting;

internal static class WatchAndRouteNavTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool cond, string label)
    {
        _checks++;
        if (!cond)
        {
            _failed++;
            Console.WriteLine("FAIL: " + label);
        }
    }

    public static int Main()
    {
        TestWatchPhaseClassification();
        TestWatchTargetInputParsing();
        TestWatchAutoFollowSelection();
        TestWatchSingleShotExitSuppression();
        TestWatchProbeTrackerConcurrencyAndTimeout();
        TestWatchBadgeAndSummaryFormatting();

        TestRouteNavLinearExactSteps();
        TestRouteNavPassThroughStops();
        TestRouteNavForkConvergenceAndGrouping();
        TestRouteNavForceDirAndBacktrackPrevention();
        TestRouteNavNativeTerminalReconciliation();
        TestRouteNavRepresentativePathSelection();

        Console.WriteLine($"WatchAndRouteNavTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestWatchPhaseClassification()
    {
        Check(WatchAssistantPolicy.ClassifyRoomState(1) == WatchRoomPhase.Waiting, "state 1 -> Waiting");
        Check(WatchAssistantPolicy.ClassifyRoomState(10) == WatchRoomPhase.Picking, "state 10 -> Picking");
        Check(WatchAssistantPolicy.ClassifyRoomState(15) == WatchRoomPhase.Picking, "state 15 -> Picking");
        Check(WatchAssistantPolicy.ClassifyRoomState(20) == WatchRoomPhase.Picking, "state 20 -> Picking");
        Check(WatchAssistantPolicy.ClassifyRoomState(25) == WatchRoomPhase.Running, "state 25 -> Running");
        Check(WatchAssistantPolicy.ClassifyRoomState(30) == WatchRoomPhase.Finished, "state 30 -> Finished");
        Check(WatchAssistantPolicy.ClassifyRoomState(0) == WatchRoomPhase.Unknown, "state 0 -> Unknown");
        Check(WatchAssistantPolicy.ClassifyRoomState(999) == WatchRoomPhase.Unknown, "unknown state -> Unknown");
    }

    private static void TestWatchTargetInputParsing()
    {
        Check(WatchAssistantPolicy.TryParseTargetInput("12345678", out long rid, out string code) && rid == 12345678L && code == string.Empty, "plain numeric roomId");
        Check(WatchAssistantPolicy.TryParseTargetInput("房号：987654", out rid, out code) && rid == 987654L && code == string.Empty, "Chinese label roomId");
        Check(WatchAssistantPolicy.TryParseTargetInput("观战码: AB12CD", out rid, out code) && rid == 0L && code == "AB12CD", "labeled watchCode");
        Check(WatchAssistantPolicy.TryParseTargetInput("  WXYZ99  ", out rid, out code) && rid == 0L && code == "WXYZ99", "trimmed watchCode");
        Check(WatchAssistantPolicy.TryParseTargetInput("1234", out rid, out code) && rid == 0L && code == "1234", "4-digit string treated as watchCode not roomId");
        Check(!WatchAssistantPolicy.TryParseTargetInput("  ", out _, out _), "blank input rejected");
        Check(!WatchAssistantPolicy.TryParseTargetInput("ab", out _, out _), "too short input rejected");
        Check(!WatchAssistantPolicy.TryParseTargetInput("房号：", out _, out _), "label-only input rejected");
    }

    private static void TestWatchAutoFollowSelection()
    {
        var players = new long[] { 1001L, 2002L, 3003L, 4004L };
        Check(WatchAssistantPolicy.ChooseSubscribePlayerId(3003L, players, 1001L) == 3003L, "prefers clicked friend when in room");
        Check(WatchAssistantPolicy.ChooseSubscribePlayerId(9999L, players, 2002L) == 2002L, "keeps current subscribe when friend not found");
        Check(WatchAssistantPolicy.ChooseSubscribePlayerId(9999L, players, 8888L) == 1001L, "falls back to first valid player");
        Check(WatchAssistantPolicy.ChooseSubscribePlayerId(3003L, Array.Empty<long>(), 1001L) == 3003L, "empty list returns preferred friend");
    }

    private static void TestWatchSingleShotExitSuppression()
    {
        Check(WatchAssistantPolicy.ShouldSuppressExitCallback(10001L, 100f, 10001L, 102f, isDispatch: false), "suppresses matching roomId within window");
        Check(WatchAssistantPolicy.ShouldSuppressExitCallback(10001L, 100f, 0L, 102f, isDispatch: false), "suppresses empty-protobuf WatchExitRoomS2C (incomingRoomId=0)");
        Check(!WatchAssistantPolicy.ShouldSuppressExitCallback(10001L, 100f, 20002L, 102f, isDispatch: false), "never suppresses a different roomId");
        Check(!WatchAssistantPolicy.ShouldSuppressExitCallback(10001L, 100f, 10001L, 109f, isDispatch: false), "expires after ExitSuppressMaxSeconds");
        Check(!WatchAssistantPolicy.ShouldSuppressExitCallback(10001L, 100f, 10001L, 101f, isDispatch: true), "never suppresses explicit dispatch");
        Check(!WatchAssistantPolicy.ShouldSuppressExitCallback(0L, 100f, 0L, 101f, isDispatch: false), "inactive guard does not suppress");
    }

    private static void TestWatchProbeTrackerConcurrencyAndTimeout()
    {
        var tracker = new WatchProbeTracker();
        Check(tracker.CanSendProbe(50001L, 10f, 2f), "fresh room can send probe");
        Check(!tracker.CanSendProbe(0L, 10f, 2f), "invalid roomId 0 cannot probe");

        tracker.RegisterProbe(50001L, 2, 10f, autoEnterOnReply: false, preferredFriendId: 0L);
        tracker.RegisterProbe(50002L, 3, 10.5f, autoEnterOnReply: true, preferredFriendId: 777L);
        Check(tracker.PendingCount == 2, "supports concurrent per-room probes without clobbering");
        Check(!tracker.CanSendProbe(50001L, 11f, 2f), "in-flight room blocked from duplicate probe");

        // Reply for room 50002 arrives first (out-of-order!)
        Check(tracker.TryConsumeProbeReply(50002L, out var t2) && t2.AutoEnterOnReply && t2.PreferredFriendId == 777L && t2.RoomServerId == 3,
            "out-of-order reply matches exact ticket");
        Check(tracker.PendingCount == 1 && tracker.IsPendingProbe(50001L), "other pending probe stays intact");

        var snap = tracker.RecordSnapshot(50002L, 3, 25, "CODE88", 7, 4, 2, 82017, 4, "车队房", 0, 11f);
        Check(snap != null && snap.CanSpectateNow && snap.Round == 7, "recorded running snapshot is spectatable");
        Check(tracker.IsFresh(50002L, 20f, 15f), "snapshot fresh within TTL");
        Check(!tracker.IsFresh(50002L, 27f, 15f), "snapshot stale past TTL");
        Check(!tracker.CanSendProbe(50002L, 12f, 2f), "min repeat interval respected after reply");
        Check(tracker.CanSendProbe(50002L, 13f, 2f), "can re-probe after min interval");

        // Timeout pruning for unanswered 50001
        var noneExpired = tracker.PruneExpired(15f, 8f);
        Check(noneExpired == null && tracker.PendingCount == 1, "not expired before timeout");
        var expired = tracker.PruneExpired(19f, 8f);
        Check(expired != null && expired.Count == 1 && expired[0].RoomId == 50001L && tracker.PendingCount == 0, "expired probe pruned cleanly");

        // Error reply with roomId=0 matches single in-flight probe
        tracker.RegisterProbe(50003L, 1, 30.0, autoEnterOnReply: true, preferredFriendId: 888L);
        Check(tracker.TryConsumeProbeReply(0L, out var t3) && t3.RoomId == 50003L && t3.AutoEnterOnReply, "roomId=0 error reply matches single pending probe");

        // Regression test: real-world DateTime.UtcNow.Ticks / 1e7 (~6.393e10 seconds) MUST preserve sub-second precision!
        double utcBase = 63933715400.125;
        tracker.RegisterProbe(60001L, 2, utcBase, autoEnterOnReply: true, preferredFriendId: 123L);
        Check(tracker.PruneExpired(utcBase + 7.9, 8.0) == null, "UtcNow scale probe does not expire at +7.9s");
        var utcExpired = tracker.PruneExpired(utcBase + 8.1, 8.0);
        Check(utcExpired != null && utcExpired.Count == 1 && utcExpired[0].RoomId == 60001L, "UtcNow scale probe expires accurately at +8.1s");
        Check(WatchAssistantPolicy.ShouldSuppressExitCallback(60001L, utcBase, 60001L, utcBase + 2.5, false), "UtcNow scale exit suppression active at +2.5s");
        Check(!WatchAssistantPolicy.ShouldSuppressExitCallback(60001L, utcBase, 60001L, utcBase + 9.0, false), "UtcNow scale exit suppression expires at +9.0s");
    }

    private static void TestWatchBadgeAndSummaryFormatting()
    {
        var running = new WatchRoomSnapshot { RoomId = 1, Phase = WatchRoomPhase.Running, WatchCode = "ABC", Round = 5, PlayerCount = 4, WatchCount = 1 };
        string summary = WatchAssistantPolicy.FormatPhaseSummary(running, "森秋幻境", 10);
        Check(summary.Contains("第5回合") && summary.Contains("森秋幻境") && summary.Contains("观战 1/10"), "running summary formatted cleanly");

        var picking = new WatchRoomSnapshot { RoomId = 2, Phase = WatchRoomPhase.Picking, PlayerCount = 4 };
        string Badge(WatchRoomSnapshot snap, double now, bool asking = false, bool entering = false) =>
            WatchAssistantPolicy.BadgeText(snap, asking, entering, now, out WatchBadgeTone tone) + "/" + tone;
        Check(Badge(null, 0) == "观战/Open", "a room nobody has asked about can be tried");
        Check(Badge(running, 5) == "第 5 轮/Open", "a running match shows its round");
        Check(Badge(running, 61) == "观战/Open", "an old round is not shown");
        Check(Badge(running, 5, asking: true) == "查询中/Busy" && Badge(running, 5, true, true) == "进入中/Busy", "what is going on comes first");
        Check(Badge(picking, 14) == "选人中/Closed" && Badge(picking, 15) == "观战/Open", "a reason goes away, people finish picking");
        Check(Badge(new WatchRoomSnapshot { Phase = WatchRoomPhase.Waiting }, 1) == "未开局/Closed", "waiting badge");
        Check(Badge(new WatchRoomSnapshot { Phase = WatchRoomPhase.Finished }, 1) == "已结束/Closed", "finished badge");
        var errored = new WatchRoomSnapshot { RoomId = 3, Phase = WatchRoomPhase.Running, WatchCode = "ABC", LastErrId = 11001 };
        Check(!errored.CanSpectateNow && Badge(errored, 1) == "无法观战/Closed", "an error says so");
        Check(Badge(new WatchRoomSnapshot { Phase = WatchRoomPhase.Running }, 1) == "无法观战/Closed", "a match without a code cannot be watched");
    }

    // ---- RouteNavigationMath tests ----

    private static Func<int, int, IList<int>> MakeAdjacencyResolver(Dictionary<int, int[]> graph)
    {
        return (cur, pre) =>
        {
            var res = new List<int>();
            if (!graph.TryGetValue(cur, out var adj) || adj == null) return res;
            for (int i = 0; i < adj.Length; i++)
            {
                if (pre < 0 || adj[i] != pre) res.Add(adj[i]);
            }
            if (res.Count == 0 && pre >= 0)
            {
                for (int i = 0; i < adj.Length; i++) res.Add(adj[i]);
            }
            return res;
        };
    }

    private static void TestRouteNavLinearExactSteps()
    {
        // 1 -- 2 -- 3 -- 4 -- 5
        var graph = new Dictionary<int, int[]>
        {
            [1] = new[] { 2 },
            [2] = new[] { 1, 3 },
            [3] = new[] { 2, 4 },
            [4] = new[] { 3, 5 },
            [5] = new[] { 4 },
        };
        var metas = new Dictionary<int, RouteNavTileMeta>
        {
            [1] = new RouteNavTileMeta { NodeId = 1, LandType = 6, TypeName = "普通" },
            [2] = new RouteNavTileMeta { NodeId = 2, LandType = 10, TypeName = "事件" },
            [3] = new RouteNavTileMeta { NodeId = 3, LandType = 8, TypeName = "商店" },
            [4] = new RouteNavTileMeta { NodeId = 4, LandType = 25, TypeName = "筹码" },
            [5] = new RouteNavTileMeta { NodeId = 5, LandType = 12, TypeName = "疾行" },
        };

        var groups = RouteNavigationMath.SolveGroups(2, 1, false, 3, MakeAdjacencyResolver(graph), id => metas[id]);
        Check(groups.Count == 1 && groups[0].LandType == 12 && groups[0].Options.Count == 1 && groups[0].Options[0].LandId == 5,
            "linear 3 steps from 2 (from 1) reaches exact tile 5 only");
        Check(!groups[0].Options[0].IsPassThrough && groups[0].Options[0].ValidFirstSteps.Count == 1 && groups[0].Options[0].ValidFirstSteps[0] == 3,
            "linear option records exact first step 3");
    }

    private static void TestRouteNavPassThroughStops()
    {
        // 1 -> 2 (FillingStation) -> 3 (Enemy Born) -> 4 (Self Born) -> 5 (Normal)
        var graph = new Dictionary<int, int[]>
        {
            [1] = new[] { 2 },
            [2] = new[] { 1, 3 },
            [3] = new[] { 2, 4 },
            [4] = new[] { 3, 5 },
            [5] = new[] { 4 },
        };
        var metas = new Dictionary<int, RouteNavTileMeta>
        {
            [1] = new RouteNavTileMeta { NodeId = 1, LandType = 6, TypeName = "普通" },
            [2] = new RouteNavTileMeta { NodeId = 2, LandType = 2, TypeName = "保障点", IsFillingStation = true },
            [3] = new RouteNavTileMeta { NodeId = 3, LandType = 1, TypeName = "起点", IsSelfBorn = false },
            [4] = new RouteNavTileMeta { NodeId = 4, LandType = 1, TypeName = "起点", IsSelfBorn = true },
            [5] = new RouteNavTileMeta { NodeId = 5, LandType = 6, TypeName = "普通" },
        };

        var groups = RouteNavigationMath.SolveGroups(1, -1, false, 4, MakeAdjacencyResolver(graph), id => metas[id]);
        // Expect 3 groups sorted by strategic priority: Born (4, self pass-through) -> FillingStation (2, pass-through) -> Normal (5, final)
        Check(groups.Count == 3, "pass-through stops + final destination yield 3 groups (enemy Born excluded!)");
        Check(groups[0].LandType == 1 && groups[0].Options.Count == 1 && groups[0].Options[0].LandId == 4 && groups[0].Options[0].IsPassThrough && groups[0].Options[0].IsSelfBorn,
            "self Born included as pass-through first in priority");
        Check(groups[0].Options[0].DisplayLabel == "起点(己·途经)", "self Born pass-through label exact");
        Check(groups[1].LandType == 2 && groups[1].Options[0].LandId == 2 && groups[1].Options[0].IsPassThrough && groups[1].Options[0].PassSteps == 1,
            "FillingStation included as pass-through at step 1");
        Check(groups[2].LandType == 6 && groups[2].Options[0].LandId == 5 && !groups[2].Options[0].IsPassThrough,
            "final tile 5 included as non-pass-through");
    }

    private static void TestRouteNavForkConvergenceAndGrouping()
    {
        // Diamond + side branch from tile 10:
        // 10 -> 11 -> 13 (Shop)
        // 10 -> 12 -> 13 (Shop)  [converges on 13!]
        // 10 -> 12 -> 14 (Shop)  [second Shop!]
        var graph = new Dictionary<int, int[]>
        {
            [10] = new[] { 11, 12 },
            [11] = new[] { 10, 13 },
            [12] = new[] { 10, 13, 14 },
            [13] = new[] { 11, 12 },
            [14] = new[] { 12 },
        };
        var metas = new Dictionary<int, RouteNavTileMeta>
        {
            [10] = new RouteNavTileMeta { NodeId = 10, LandType = 6, TypeName = "普通" },
            [11] = new RouteNavTileMeta { NodeId = 11, LandType = 6, TypeName = "普通" },
            [12] = new RouteNavTileMeta { NodeId = 12, LandType = 6, TypeName = "普通" },
            [13] = new RouteNavTileMeta { NodeId = 13, LandType = 8, TypeName = "商店", HasMonster = true },
            [14] = new RouteNavTileMeta { NodeId = 14, LandType = 8, TypeName = "商店" },
        };

        var groups = RouteNavigationMath.SolveGroups(10, -1, false, 2, MakeAdjacencyResolver(graph), id => metas[id]);
        Check(groups.Count == 1 && groups[0].LandType == 8 && groups[0].Options.Count == 2, "two distinct shops grouped under Shop");
        var opt13 = groups[0].Options[0];
        var opt14 = groups[0].Options[1];
        Check(opt13.LandId == 13 && opt13.ValidFirstSteps.Count == 2 && opt13.ValidFirstSteps[0] == 11 && opt13.ValidFirstSteps[1] == 12,
            "convergent tile 13 merges both valid first steps [11, 12]");
        Check(opt13.DisplayLabel == "商店1" && opt14.DisplayLabel == "商店2", "multiple options in same group numbered 商店1 / 商店2");
        Check(opt13.HasMonster && !opt14.HasMonster, "occupant flags preserved per option");
    }

    private static void TestRouteNavForceDirAndBacktrackPrevention()
    {
        // 1 -- 2 -- 3, standing on 2 with fromLandId = 1
        var graph = new Dictionary<int, int[]>
        {
            [1] = new[] { 2 },
            [2] = new[] { 1, 3 },
            [3] = new[] { 2 },
        };
        var metas = new Dictionary<int, RouteNavTileMeta>
        {
            [1] = new RouteNavTileMeta { NodeId = 1, LandType = 8, TypeName = "商店" },
            [2] = new RouteNavTileMeta { NodeId = 2, LandType = 6, TypeName = "普通" },
            [3] = new RouteNavTileMeta { NodeId = 3, LandType = 25, TypeName = "筹码" },
        };

        // Normal (forceDir = false): cannot turn back to 1
        var normal = RouteNavigationMath.SolveGroups(2, 1, forceDir: false, 1, MakeAdjacencyResolver(graph), id => metas[id]);
        Check(normal.Count == 1 && normal[0].Options[0].LandId == 3, "normal move prevents backtrack to fromLandId=1");

        // ForceDir = true: can turn back to 1 AND go forward to 3!
        var forced = RouteNavigationMath.SolveGroups(2, 1, forceDir: true, 1, MakeAdjacencyResolver(graph), id => metas[id]);
        Check(forced.Count == 2, "forceDir=true ignores fromLandId and allows both 1 and 3");
    }

    private static void TestRouteNavNativeTerminalReconciliation()
    {
        // 1 -- 2 -- 3, standing on 2 with stale fromLandId=1, but native RoadLineManager says terminal 1 IS reachable!
        var graph = new Dictionary<int, int[]>
        {
            [1] = new[] { 2 },
            [2] = new[] { 1, 3 },
            [3] = new[] { 2 },
        };
        var metas = new Dictionary<int, RouteNavTileMeta>
        {
            [1] = new RouteNavTileMeta { NodeId = 1, LandType = 8, TypeName = "商店" },
            [2] = new RouteNavTileMeta { NodeId = 2, LandType = 6, TypeName = "普通" },
            [3] = new RouteNavTileMeta { NodeId = 3, LandType = 25, TypeName = "筹码" },
        };

        var reconciled = RouteNavigationMath.SolveGroups(
            2, 1, forceDir: false, 1,
            MakeAdjacencyResolver(graph), id => metas[id],
            allowedFirstSteps: null,
            nativeStopTerminals: new[] { 1, 3 },
            nativeFirstStepsForTerminal: term => new[] { term });
        Check(reconciled.Count == 2, "native terminal reconciliation recovers terminal 1 when fromLandId was stale");
    }

    private static void TestRouteNavRepresentativePathSelection()
    {
        var paths = new List<IList<int>>
        {
            new[] { 10, 11, 20, 30 },
            new[] { 10, 11, 21, 30 },
            new[] { 10, 12, 22, 30 },
            new[] { 10, 13, 23, 30 },
        };
        var picked = RouteNavigationMath.SelectRepresentativePathIndices(paths, 3);
        Check(picked.Count == 3 && picked[0] == 0 && picked[1] == 2 && picked[2] == 3,
            "prioritizes distinct first-step branches [11, 12, 13] before duplicate first-step [11]");
    }
}
