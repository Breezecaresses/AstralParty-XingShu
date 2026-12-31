using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

internal static class MoveAssistMathTests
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
        TestStraightPathAndSpeedModifiers();
        TestForkOneStepAheadLikeScreenshot();
        TestStandingDirectlyOnThreeWayFork();
        TestPassThroughStopsAndEntities();
        TestHazardKinds();
        TestDiagonalDisambiguation();

        Console.WriteLine($"MoveAssistMathTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static Dictionary<int, List<int>> MakeLinear(int count)
    {
        var adj = new Dictionary<int, List<int>>();
        for (int i = 0; i < count; i++)
        {
            var list = new List<int>();
            if (i > 0) list.Add(i - 1);
            if (i + 1 < count) list.Add(i + 1);
            adj[i] = list;
        }
        return adj;
    }

    private static void TestStraightPathAndSpeedModifiers()
    {
        var adj = MakeLinear(12);
        // Speed +2: dice 1..6 walks 3..8 steps
        var plan = MoveAssistMath.BuildPlan(adj, startNodeId: 1, firstForwardNodes: new[] { 2 }, maxDicePoint: 6, extraMovePoint: 2);
        Check(!plan.HasFork && plan.Branches.Count == 1, "linear path has no fork");
        Check(plan.Slots.Count == 6, "6 dice slots generated");
        Check(plan.GetSlot(1).EffectiveSteps == 3 && plan.GetSlot(1).Outcomes[0].LandingNodeId == 4, "dice 1 with +2 speed lands 3 steps ahead");
        Check(plan.GetSlot(6).EffectiveSteps == 8 && plan.GetSlot(6).Outcomes[0].LandingNodeId == 9, "dice 6 with +2 speed lands 8 steps ahead");

        // Speed -3: dice 1..4 clamp to 1 step, dice 5 -> 2 steps, dice 6 -> 3 steps
        var slow = MoveAssistMath.BuildPlan(adj, startNodeId: 1, firstForwardNodes: new[] { 2 }, maxDicePoint: 6, extraMovePoint: -3);
        Check(slow.GetSlot(1).EffectiveSteps == 1 && slow.GetSlot(1).Outcomes[0].LandingNodeId == 2, "slowed dice 1 clamps to 1 step");
        Check(slow.GetSlot(4).EffectiveSteps == 1 && slow.GetSlot(4).Outcomes[0].LandingNodeId == 2, "slowed dice 4 clamps to 1 step");
        Check(slow.GetSlot(6).EffectiveSteps == 3 && slow.GetSlot(6).Outcomes[0].LandingNodeId == 4, "slowed dice 6 walks 3 steps");
    }

    private static void TestForkOneStepAheadLikeScreenshot()
    {
        // Start=0 -> Fork=1 -> Left branch: 10->11->12->13->14, Right branch: 20->21->22->23->24
        var adj = new Dictionary<int, List<int>>
        {
            [0] = new List<int> { 1 },
            [1] = new List<int> { 0, 20, 10 }, // intentionally unsorted
            [10] = new List<int> { 1, 11 },
            [11] = new List<int> { 10, 12 },
            [12] = new List<int> { 11, 13 },
            [13] = new List<int> { 12, 14 },
            [14] = new List<int> { 13 },
            [20] = new List<int> { 1, 21 },
            [21] = new List<int> { 20, 22 },
            [22] = new List<int> { 21, 23 },
            [23] = new List<int> { 22, 24 },
            [24] = new List<int> { 23 },
        };

        Func<int, ScreenVec2> proj = id =>
        {
            if (id == 1) return new ScreenVec2(500f, 300f);
            if (id == 10) return new ScreenVec2(320f, 310f); // Left of fork
            if (id == 20) return new ScreenVec2(690f, 290f); // Right of fork
            return new ScreenVec2(500f, 200f);
        };

        var plan = MoveAssistMath.BuildPlan(adj, 0, new[] { 1 }, 6, 0, null, proj);
        Check(plan.HasFork && plan.PrimaryForkNodeId == 1, "detects fork 1 step ahead");
        Check(plan.Branches.Count == 2, "2 branches created");
        Check(plan.Branches[0].Label == "← 左路" && plan.Branches[0].FirstStepNodeId == 10, "left branch sorted first with ← 左路");
        Check(plan.Branches[1].Label == "→ 右路" && plan.Branches[1].FirstStepNodeId == 20, "right branch sorted second with → 右路");

        // Dice 1: single shared stem outcome on Fork node 1, matches BOTH branch filters!
        var s1 = plan.GetSlot(1);
        Check(s1.Outcomes.Count == 1 && s1.Outcomes[0].LandingNodeId == 1 && s1.Outcomes[0].IsSharedStem, "dice 1 is shared stem at fork");
        Check(s1.Outcomes[0].MatchesBranchFilter(0) && s1.Outcomes[0].MatchesBranchFilter(1), "shared stem stays visible under any branch filter");

        // Dice 2..6: 2 outcomes each (branch 0 = left 10..14, branch 1 = right 20..24)
        var s2 = plan.GetSlot(2);
        Check(s2.Outcomes.Count == 2 && s2.Outcomes[0].LandingNodeId == 10 && s2.Outcomes[1].LandingNodeId == 20, "dice 2 splits cleanly into left(10) and right(20)");
        Check(s2.Outcomes[0].MatchesBranchFilter(0) && !s2.Outcomes[0].MatchesBranchFilter(1), "left outcome filters cleanly");
        Check(!s2.Outcomes[1].MatchesBranchFilter(0) && s2.Outcomes[1].MatchesBranchFilter(1), "right outcome filters cleanly");
        var s6 = plan.GetSlot(6);
        Check(s6.Outcomes.Count == 2 && s6.Outcomes[0].LandingNodeId == 14 && s6.Outcomes[1].LandingNodeId == 24, "dice 6 reaches 14 and 24");
    }

    private static void TestStandingDirectlyOnThreeWayFork()
    {
        var adj = new Dictionary<int, List<int>>
        {
            [0] = new List<int> { 10, 20, 30 },
            [10] = new List<int> { 0, 11 }, [11] = new List<int> { 10 },
            [20] = new List<int> { 0, 21 }, [21] = new List<int> { 20 },
            [30] = new List<int> { 0, 31 }, [31] = new List<int> { 30 },
        };
        Func<int, ScreenVec2> proj = id =>
        {
            if (id == 0) return new ScreenVec2(500f, 300f);
            if (id == 10) return new ScreenVec2(320f, 300f); // left
            if (id == 20) return new ScreenVec2(500f, 480f); // up
            if (id == 30) return new ScreenVec2(680f, 300f); // right
            return new ScreenVec2(0f, 0f, false);
        };
        var plan = MoveAssistMath.BuildPlan(adj, 0, new[] { 30, 10, 20 }, 2, 0, null, proj);
        Check(plan.HasFork && plan.PrimaryForkNodeId == 0 && plan.Branches.Count == 3, "3-way fork detected right on start tile");
        Check(plan.Branches[0].Label == "← 左路" && plan.Branches[1].Label == "↑ 上路" && plan.Branches[2].Label == "→ 右路",
            "3-way branches sorted left -> up -> right");
        Check(plan.GetSlot(1).Outcomes.Count == 3 && plan.GetSlot(2).Outcomes.Count == 3, "every dice point yields 3 distinct branch landings");
    }

    private static void TestPassThroughStopsAndEntities()
    {
        var adj = MakeLinear(6);
        Func<int, MoveTileInfo> info = id => new MoveTileInfo
        {
            NodeId = id,
            IsNeedStop = (id == 2), // Shop at node 2
            HasMonster = (id == 3 || id == 4),
            HasHazard = (id == 4),
        };
        var plan = MoveAssistMath.BuildPlan(adj, 0, new[] { 1 }, 5, 0, info);
        var o4 = plan.GetSlot(4).Outcomes[0];
        Check(o4.LandingNodeId == 4, "lands on 4");
        Check(o4.PassThroughStopNodes.Count == 1 && o4.PassThroughStopNodes[0] == 2, "detects pass-through shop at node 2");
        Check(o4.PassThroughMonster && o4.LandingHasMonster && o4.LandingHasHazard, "detects pass-through monster and landing monster+hazard");
        var o2 = plan.GetSlot(2).Outcomes[0];
        Check(o2.PassThroughStopNodes.Count == 0, "landing directly on shop is not counted as intermediate pass-through");
    }

    // The kinds are those of SummonType, the numbers those of the Summon table (3.3.0).
    private static void TestHazardKinds()
    {
        Check(MoveAssistMath.IsHazard(2001, 1) && MoveAssistMath.IsHazard(2100, 2), "a trap and a barricade are");
        Check(!MoveAssistMath.IsHazard(2200, 3) && !MoveAssistMath.IsHazard(2007, 4) && !MoveAssistMath.IsHazard(12912, 5),
            "coins, pickups and tentacles are not");
        Check(MoveAssistMath.IsHazard(11111, 4), "a shadow is called a pickup, but hurts");
        Check(MoveAssistMath.IsHazard(12921, 1) && !MoveAssistMath.IsHazard(12922, 1), "the PVE abyss only slows monsters");
        Check(MoveAssistMath.IsHazard(9999, -1) && MoveAssistMath.IsHazard(9999, 0) && MoveAssistMath.IsHazard(9999, 6),
            "unknown ones stay marked");
    }

    private static void TestDiagonalDisambiguation()
    {
        var adj = new Dictionary<int, List<int>>
        {
            [0] = new List<int> { 1, 2 },
            [1] = new List<int> { 0 },
            [2] = new List<int> { 0 },
        };
        // Both exits go left, one up-left and one down-left
        Func<int, ScreenVec2> proj = id =>
        {
            if (id == 0) return new ScreenVec2(500f, 300f);
            if (id == 1) return new ScreenVec2(320f, 380f); // up-left
            if (id == 2) return new ScreenVec2(320f, 220f); // down-left
            return new ScreenVec2(0f, 0f, false);
        };
        var plan = MoveAssistMath.BuildPlan(adj, 0, new[] { 1, 2 }, 1, 0, null, proj);
        Check(plan.Branches.Count == 2 && plan.Branches[0].Label == "↖ 左上" && plan.Branches[1].Label == "↙ 左下",
            "colliding left exits cleanly disambiguate into ↖ 左上 and ↙ 左下");
    }
}
