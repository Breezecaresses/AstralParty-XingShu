using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

public static class EventMonsterSpawnMathTests
{
    private static int _failed;

    private static void Assert(bool cond, string message)
    {
        if (!cond)
        {
            Console.Error.WriteLine("FAIL: " + message);
            _failed++;
        }
    }

    private static HashSet<int> Board(int count)
    {
        var set = new HashSet<int>();
        for (int i = 0; i < count; i++) set.Add(i);
        return set;
    }

    private static string MonsterName(int id)
    {
        switch (id)
        {
            case 1004: return "海盗王嘎呜";
            case 1007: return "冰冷蓝灵";
            case 1009: return "刀剑灵体";
            case 1010: return "长戟灵体";
            case 1011: return "天王寺雅央";
            case 1013: return "舞狮嘎呜";
            case 1014: return "指挥平台";
            case 1018: return "学院安全官";
            case 1021: return "果冻护卫";
            case 1022: return "果冻巫师";
            case 1026: return "真梦梓";
            case 1029: return "虾布罗";
            case 1071: return "孩子王嘎呜";
            case 1072: return "采集小熊";
            default: return "怪物" + id;
        }
    }

    public static int Main()
    {
        var board65 = Board(65);
        var monsterTiles = new List<int> { 4, 15, 23, 31 };

        // 1. Classic exact single-node spawn with [monsterId, count, ...] + p2=[nodeId] (32001 休眠终止)
        var ev32001 = new EventSpawnSpec
        {
            EventId = 32001,
            EventName = "休眠终止",
            TriggerProgress = 3,
            Params1 = new List<int> { 1004, 1, 1 },
            Params2 = new List<int> { 27 },
        };
        var s32001 = EventMonsterSpawnMath.TryExtractStaticExactSpawns(ev32001, board65);
        Assert(s32001.Count == 1 && s32001[0].Key == 1004 && s32001[0].Value == 27, "32001 exact boss node #27");

        // 2. Classic exact multi-node with trailing monster reuse (32021 天王寺登场 p1=[1011,1007] p2=[48,8,32])
        var ev32021 = new EventSpawnSpec
        {
            EventId = 32021,
            EventName = "天王寺登场",
            TriggerProgress = 1,
            Params1 = new List<int> { 1011, 1007 },
            Params2 = new List<int> { 48, 8, 32 },
        };
        var s32021 = EventMonsterSpawnMath.TryExtractStaticExactSpawns(ev32021, board65);
        Assert(s32021.Count == 3 && s32021[0].Value == 48 && s32021[1].Key == 1007 && s32021[1].Value == 8 && s32021[2].Value == 32,
            "32021 exact boss + 2 blue spirits");

        // 3. Classic exact nodes with trailing [atk, def] attr buff (32024 强化精英出场 p1=[1009,1010] p2=[55,60,1,1])
        var ev32024 = new EventSpawnSpec
        {
            EventId = 32024,
            EventName = "强化精英出场",
            TriggerProgress = 6,
            Params1 = new List<int> { 1009, 1010 },
            Params2 = new List<int> { 55, 60, 1, 1 },
        };
        var s32024 = EventMonsterSpawnMath.TryExtractStaticExactSpawns(ev32024, board65);
        Assert(s32024.Count == 2 && s32024[0].Key == 1009 && s32024[0].Value == 55 && s32024[1].Key == 1010 && s32024[1].Value == 60,
            "32024 ignores trailing [1,1] buff");

        // 4. Classic exact spawn mixed with card reward (32046 检举揭发 p1=[1018, 21010] p2=[16])
        var ev32046 = new EventSpawnSpec
        {
            EventId = 32046,
            EventName = "检举揭发",
            TriggerProgress = 8,
            IsDelayedSchedule = true,
            Params1 = new List<int> { 1018, 21010 },
            Params2 = new List<int> { 16 },
        };
        var s32046 = EventMonsterSpawnMath.TryExtractStaticExactSpawns(ev32046, board65);
        Assert(s32046.Count == 1 && s32046[0].Key == 1018 && s32046[0].Value == 16, "32046 boss node #16 without card ID");

        // 5. Random-pool event (32008 p1=[1005,2,2] p2=[1,1]) must NOT misinterpret [1,1] as fixed tile #1
        var ev32008 = new EventSpawnSpec
        {
            EventId = 32008,
            EventName = "鲨手降临",
            TriggerProgress = 5,
            Params1 = new List<int> { 1005, 2, 2 },
            Params2 = new List<int> { 1, 1 },
        };
        var s32008 = EventMonsterSpawnMath.TryExtractStaticExactSpawns(ev32008, board65);
        Assert(s32008.Count == 0, "32008 random spawn must not treat [1,1] buff as node");

        // 6. Non-spawning buff/wakeup events must be excluded
        var ev32070 = new EventSpawnSpec
        {
            EventId = 32070,
            EventName = "人人为我",
            TriggerProgress = 10,
            Params1 = new List<int> { 2, 2 },
            Params2 = new List<int> { 1, 1, 5, 1009, 1010 },
        };
        Assert(!EventMonsterSpawnMath.IsMonsterSpawningEvent(ev32070), "32070 pure buff event excluded");

        // 7. Strict 2-round lookahead window + recorded memory + MonsterTile fallback
        var mem = new EventMonsterSpawnMemory();
        mem.RecordRun(82017, "Map_024", 32132, new List<KeyValuePair<int, int>>
        {
            new KeyValuePair<int, int>(1071, 25),
            new KeyValuePair<int, int>(1072, 15),
        });
        // Persistence roundtrip check
        string serialized = mem.SerializeToText();
        var memReloaded = new EventMonsterSpawnMemory();
        memReloaded.LoadFromText(serialized);
        Assert(memReloaded.BucketCount == 1, "memory roundtrip bucket count");

        var ev32132 = new EventSpawnSpec
        {
            EventId = 32132,
            EventName = "自由自在",
            TriggerProgress = 3,
            LandUnitGroupIds = new List<int> { 2 },
            ActiveBossIds = new List<int> { 1071 },
        };
        var ev32133 = new EventSpawnSpec
        {
            EventId = 32133,
            EventName = "潜伏",
            TriggerProgress = 4, // 2 turns ahead when curProgress = 2
            LandUnitGroupIds = new List<int> { 3 },
        };
        var evFar = new EventSpawnSpec
        {
            EventId = 32134,
            EventName = "游玩时光",
            TriggerProgress = 5, // 3 turns ahead -> must be excluded!
            LandUnitGroupIds = new List<int> { 4 },
        };

        var plans = EventMonsterSpawnMath.BuildUpcomingPlans(
            currentProgress: 2,
            maxObservedProgress: 2,
            progressLimit: 18,
            lookaheadRounds: 2,
            events: new List<EventSpawnSpec> { ev32021, ev32132, ev32133, evFar, ev32070 },
            validBoardNodeIds: board65,
            monsterLandNodeIds: monsterTiles,
            lookupRecordedObservations: id => memReloaded.Lookup(82017, "Map_024", id),
            resolveMonsterName: MonsterName);

        Assert(plans.Count == 2, "Only events within 1..2 turns ahead included (got " + plans.Count + ")");
        Assert(plans[0].EventId == 32132 && plans[0].TurnsAhead == 1 && plans[0].IsFixedKnown && plans[0].Points.Count == 2,
            "32132 uses recorded fixed positions at 1 turn ahead");
        Assert(plans[1].EventId == 32133 && plans[1].TurnsAhead == 2 && plans[1].UsesMonsterTileFallback && plans[1].Points.Count == 4,
            "32133 unobserved LandUnits falls back to 4 board Monster tiles at 2 turns ahead");

        // 8. Tile badge grouping & formatting
        var groups = EventMonsterSpawnMath.GroupByTile(plans);
        var tile15 = groups.Find(g => g.NodeId == 15);
        Assert(tile15 != null && tile15.MinTurnsAhead == 1 && tile15.PrimarySourceKind == EventSpawnSourceKind.RecordedExact,
            "Tile #15 merges next-turn recorded exact spawn with 2-turn candidate and keeps exact priority");
        string badge15 = EventMonsterSpawnMath.FormatTileBadgeText(tile15);
        Assert(badge15.Contains("下回合") && badge15.Contains("采集小熊"), "Tile #15 badge text: " + badge15);

        if (_failed == 0)
        {
            Console.WriteLine("ALL EventMonsterSpawnMathTests PASSED (8 groups)");
            return 0;
        }
        Console.Error.WriteLine("FAILED count: " + _failed);
        return 1;
    }
}
