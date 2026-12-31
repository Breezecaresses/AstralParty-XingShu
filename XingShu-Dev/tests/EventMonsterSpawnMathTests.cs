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
            case 1072: return "玩具恐龙";
            case 1073: return "采集小熊";
            case 1075: return "急救兔兔";
            default: return "怪物" + id;
        }
    }

    public static int Main()
    {
        var board65 = Board(65);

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

        // 7. A single observed run is only a candidate, and unseen server groups
        // must never borrow unrelated LandType.Monster positions.
        var mem = new EventMonsterSpawnMemory();
        mem.RecordRun(82017, "Map_024", 32132, new List<KeyValuePair<int, int>>
        {
            new KeyValuePair<int, int>(1071, 25),
            new KeyValuePair<int, int>(1073, 15),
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
            lookupRecordedObservations: id => memReloaded.Lookup(82017, "Map_024", id),
            resolveMonsterName: MonsterName);

        Assert(plans.Count == 2, "Only events within 1..2 turns ahead included (got " + plans.Count + ")");
        Assert(plans[0].EventId == 32132 && plans[0].TurnsAhead == 1 && !plans[0].IsFixedKnown && plans[0].Points.Count == 2
            && EventMonsterSpawnMath.PositionSummary(plans[0]).Contains("历史候选"),
            "One local observation cannot prove a fixed position");
        Assert(plans[1].EventId == 32133 && plans[1].TurnsAhead == 2 && !plans[1].IsRandomTileEvent
            && plans[1].Points.Count == 0 && EventMonsterSpawnMath.FormatPlanSummaryLine(plans[1]).Contains("落点待定"),
            "Unobserved server groups keep the event in F1 without highlighting generic tiles");

        // 7b. What the card of the event says stands beside a place that is not known
        plans[1].EventDesc = "刷新2个果冻护卫。\n所有怪物攻击力+1";
        Assert(EventMonsterSpawnMath.FormatPlanSummaryLine(plans[1]).EndsWith("（落点待定）：刷新2个果冻护卫。 所有怪物攻击力+1"), "The card is on the page: " + EventMonsterSpawnMath.FormatPlanSummaryLine(plans[1]));
        plans[1].EventDesc = "";
        Assert(EventMonsterSpawnMath.FormatPlanSummaryLine(plans[1]).EndsWith("（落点待定）"), "Nothing to add without a card");

        // 7c. A boss that waits for the vote. No event is known by its number here
        var elected = new EventSpawnSpec { EventId = 40001, ActiveBossIds = { 1018 } };
        var wakes = new EventSpawnSpec { EventId = 40002, HasCreateMonsterEffect = true };
        Assert(EventMonsterSpawnMath.IsElectedBossEvent(new[] { 1021 }, elected, 18), "A monster as the trigger and a boss to activate");
        Assert(!EventMonsterSpawnMath.IsElectedBossEvent(new[] { 1021 }, wakes, 18) && !EventMonsterSpawnMath.IsElectedBossEvent(new[] { 7 }, elected, 18)
            && !EventMonsterSpawnMath.IsElectedBossEvent(new[] { 32151, 3 }, elected, 18) && !EventMonsterSpawnMath.IsElectedBossEvent(new int[0], elected, 18)
            && !EventMonsterSpawnMath.IsElectedBossEvent(null, elected, 18) && !EventMonsterSpawnMath.IsElectedBossEvent(new[] { 1021 }, elected, 0),
            "No boss, a progress, another event, or nothing at all is no vote");
        var candidates = new List<EventSpawnSpec> { elected, new EventSpawnSpec { EventId = 40003, ActiveBossIds = { 1019 } } };
        var begun = new Dictionary<int, int>();
        var scheduled = new List<EventSpawnSpec> { ev32132, ev32133 };
        Assert(EventMonsterSpawnMath.AwaitsElectedBoss(candidates, scheduled, begun), "Nobody has been elected yet");
        Assert(!EventMonsterSpawnMath.AwaitsElectedBoss(new List<EventSpawnSpec>(), scheduled, begun) && !EventMonsterSpawnMath.AwaitsElectedBoss(null, null, null), "Other maps have no vote");
        scheduled.Add(new EventSpawnSpec { EventId = 40010, AfterEventId = 40003, TriggerProgress = 9 });
        Assert(!EventMonsterSpawnMath.AwaitsElectedBoss(candidates, scheduled, begun), "What follows one of them is scheduled already");
        begun[40001] = 5;
        Assert(!EventMonsterSpawnMath.AwaitsElectedBoss(candidates, null, begun), "One of them has begun");

        // 8. Tile badge grouping & formatting
        var groups = EventMonsterSpawnMath.GroupByTile(plans);
        var tile15 = groups.Find(g => g.NodeId == 15);
        Assert(tile15 != null && tile15.MinTurnsAhead == 1 && tile15.Points[0].SourceKind == EventSpawnSourceKind.RecordedCandidate,
            "Tile #15 is a recorded candidate");
        Assert(tile15.Points[0].DisplayName == "可能是采集小熊", "Tile #15 has only been seen: " + tile15.Points[0].DisplayName);

        // 9. Built-in Bot-verified catalog for all 4 modern LandUnits maps (82014/82015/82016/82017)
        Assert(EventMonsterSpawnCatalog.BuiltInEventCount >= 22, "Built-in catalog has 22 verified events");
        var lib32121 = EventMonsterSpawnCatalog.Lookup(82016, 32121);
        Assert(lib32121.Count == 5 && lib32121.Exists(x => x.MonsterId == 1067 && x.NodeId == 29 && x.IsConsistentFixed)
            && lib32121.Exists(x => x.MonsterId == 1068 && x.NodeId == 26)
            && lib32121.Exists(x => x.MonsterId == 1023 && x.NodeId == 32),
            "82016 Ev 32121 (异变图书馆第2期 Wave 1) exact built-in spawns");
        var lib32122 = EventMonsterSpawnCatalog.Lookup(82016, 32122);
        var lib32123 = EventMonsterSpawnCatalog.Lookup(82016, 32123);
        var lib32124 = EventMonsterSpawnCatalog.Lookup(82016, 32124);
        Assert(lib32122.Count == 4 && lib32123.Count == 4 && lib32124.Count == 3,
            "82016 all 4 waves (32121..32124) present in built-in catalog");
        Assert(EventMonsterSpawnCatalog.Lookup(82017, 32132).Exists(x => x.MonsterId == 1071 && x.NodeId == 4),
            "82017 Ev 32132 exact built-in spawns");
        Assert(EventMonsterSpawnCatalog.Lookup(82015, 32088).Count == 4 && EventMonsterSpawnCatalog.Lookup(82014, 32060).Count == 5,
            "82015 & 82014 verified built-in spawns");

        // Repeated partial runs do not override the complete catalog.
        var liveMem = new EventMonsterSpawnMemory();
        liveMem.RecordRun(82016, "Map_023", 32124, new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(1068, 1) });
        var merged1 = EventMonsterSpawnCatalog.LookupWithFallback(82016, 32124, liveMem.Lookup(82016, "Map_023", 32124));
        Assert(merged1.Count == 3 && merged1[0].NodeId == 29, "1 local run keeps verified catalog");
        liveMem.RecordRun(82016, "Map_023", 32124, new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(1068, 1) });
        var merged2 = EventMonsterSpawnCatalog.LookupWithFallback(82016, 32124, liveMem.Lookup(82016, "Map_023", 32124));
        Assert(merged2.Count == 3 && merged2[0].NodeId == 29, "Incomplete captures never replace a complete catalog");
        var newLayout = new EventMonsterSpawnMemory();
        for (int i = 0; i < 2; i++)
            newLayout.RecordRun(82016, "Map_023", 32124, new List<KeyValuePair<int, int>> {
                new KeyValuePair<int, int>(1068, 1), new KeyValuePair<int, int>(1076, 8),
                new KeyValuePair<int, int>(1076, 11) });
        var stable = newLayout.Lookup(82016, "Map_023", 32124);
        Assert(EventMonsterSpawnCatalog.LookupWithFallback(82016, 32124, stable, board65)[0].NodeId == 1,
            "Complete and repeated changed layout can override the catalog");
        Assert(EventMonsterSpawnCatalog.LookupWithFallback(82016, 32124, stable, Board(10))[0].NodeId == 29,
            "Stale off-map observations must not override a verified wave");

        // 10. Random-tile spawn guard: random events MUST NOT become false fixed points from stale memory
        var ev32002 = new EventSpawnSpec
        {
            EventId = 32002,
            EventName = "大逃鲨",
            TriggerProgress = 1,
            Params1 = new List<int> { 1002, 4, 8 },
        };
        var ev32047 = new EventSpawnSpec
        {
            EventId = 32047,
            EventName = "茶话会",
            TriggerProgress = 10,
            Params1 = new List<int> { 1021, 2, 1022, 2 },
            Params2 = new List<int> { 1, 2 },
        };
        Assert(EventMonsterSpawnMath.IsRandomTileSpawnEvent(ev32002, board65), "32002 detected as random-tile spawn");
        Assert(EventMonsterSpawnMath.IsRandomTileSpawnEvent(ev32047, board65), "32047 detected as random-tile spawn");
        Assert(!EventMonsterSpawnMath.IsRandomTileSpawnEvent(ev32132, board65), "32132 LandUnits is NOT random-tile");
        Assert(!EventMonsterSpawnMath.IsRandomTileSpawnEvent(ev32021, board65), "32021 static Params2 is NOT random-tile");
        var randMem = new EventMonsterSpawnMemory();
        randMem.RecordRun(82007, "Map_007", 32002, new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(1002, 42) });
        var randPlans = EventMonsterSpawnMath.BuildUpcomingPlans(
            currentProgress: 0,
            maxObservedProgress: 0,
            progressLimit: 18,
            lookaheadRounds: 2,
            events: new List<EventSpawnSpec> { ev32002 },
            validBoardNodeIds: board65,
            lookupRecordedObservations: id => randMem.Lookup(82007, "Map_007", id),
            resolveMonsterName: id => id == 1002 ? "鲨鱼" : MonsterName(id));
        Assert(randPlans.Count == 1 && randPlans[0].IsRandomTileEvent && !randPlans[0].IsFixedKnown && randPlans[0].Points.Count == 0
            && randPlans[0].RandomRoster.Count == 1 && randPlans[0].RandomRoster[0].Key == "鲨鱼" && randPlans[0].RandomRoster[0].Value == 4,
            "32002 ignores stale memory and exposes random roster (鲨鱼×4)");
        string randSummary = EventMonsterSpawnMath.FormatPlanSummaryLine(randPlans[0]);
        Assert(randSummary.Contains("随机位置") && randSummary.Contains("鲨鱼×4"), "Random summary format: " + randSummary);
        Assert(randSummary.Contains("1轮后（进度 1）") && !randSummary.Contains("处"), "Nothing is marked for it: " + randSummary);

        // 11. Progress rollback protection (e.g., Hero 307 二阶堂希罗 passive reduces GameProgress by 1)
        var ev32122 = new EventSpawnSpec
        {
            EventId = 32122,
            EventName = "异变茶壶",
            TriggerProgress = 4,
            LandUnitGroupIds = new List<int> { 2 },
        };
        var rollbackPlans = EventMonsterSpawnMath.BuildUpcomingPlans(
            currentProgress: 3,
            maxObservedProgress: 4, // Already reached progress 4 before 307 rolled progress back to 3!
            progressLimit: 17,
            lookaheadRounds: 2,
            events: new List<EventSpawnSpec> { ev32122 },
            validBoardNodeIds: board65,
            lookupRecordedObservations: id => EventMonsterSpawnCatalog.Lookup(82016, id),
            resolveMonsterName: MonsterName);
        Assert(rollbackPlans.Count == 0, "Already-triggered event at progress 4 does not falsely re-trigger after 307 rollback");

        // 12. 水乡古镇: 32035 can arrive before the first progress update. The
        // four opening markers give way to exactly two points from 32036.
        var opening = new EventSpawnSpec
        {
            EventId = 32035, TriggerProgress = 1,
            Params1 = new List<int> { 1015, 1016, 1016, 1016 },
            Params2 = new List<int> { 51, 33, 24, 42 },
        };
        var next = new EventSpawnSpec
        {
            EventId = 32036, TriggerProgress = 3,
            Params1 = new List<int> { 1013, 1014 }, Params2 = new List<int> { 33, 42 },
        };
        var schedule = new List<EventSpawnSpec> { opening, next };
        var triggered = new Dictionary<int, int>();
        List<TileSpawnBadgeGroup> Forecast(int progress) => EventMonsterSpawnMath.GroupByTile(
            EventMonsterSpawnMath.BuildUpcomingPlans(progress, progress, 18, 2, schedule, board65,
                null, MonsterName, triggeredEventProgress: triggered));
        var firstWave = Forecast(0);
        Assert(firstWave.Count == 4 && firstWave[3].NodeId == 51 && firstWave[3].Points[0].MonsterId == 1015,
            "First wave contains the robot on tile 51");
        triggered[32035] = 0;
        Assert(Forecast(0).Count == 0, "A received event is no longer upcoming even at progress zero");
        var secondWave = Forecast(1);
        Assert(secondWave.Count == 2 && secondWave[0].NodeId == 33 && secondWave[1].NodeId == 42 &&
            secondWave.TrueForAll(g => g.MinTurnsAhead == 2), "Only the next two markers remain");
        Assert(Forecast(3).Count == 0, "Both waves over");

        // 13. An outdated delayed schedule cannot resurrect an observed event.
        // A different event may still spawn the same monster on the same tile.
        opening.IsDelayedSchedule = true;
        schedule.Add(new EventSpawnSpec
        {
            EventId = 99999, TriggerProgress = 2, IsDelayedSchedule = true,
            Params1 = new List<int> { 1015, 1, 1 }, Params2 = new List<int> { 51 },
        });
        var repeat = Forecast(0);
        Assert(repeat.Count == 1 && repeat[0].NodeId == 51 && repeat[0].Points.Count == 1 &&
            repeat[0].Points[0].EventId == 99999, "A distinct later spawn at the same spot remains visible");
        triggered.Clear();
        Assert(Forecast(0).Count == 4, "A new match can show the opening wave again");

        // 14. Even when the input is reversed, a candidate next turn must not
        // inherit an exact name, count or color from the following turn.
        var near = new UpcomingEventSpawnPlan { EventId = 36001, TurnsAhead = 1 };
        var far = new UpcomingEventSpawnPlan { EventId = 36002, TurnsAhead = 2 };
        near.Points.Add(new ResolvedSpawnPoint { NodeId = 7, TurnsAhead = 1, SourceKind = EventSpawnSourceKind.RecordedCandidate });
        far.Points.Add(new ResolvedSpawnPoint { NodeId = 7, TurnsAhead = 2, SourceKind = EventSpawnSourceKind.StaticExact, MonsterName = "后波怪物" });
        foreach (var pair in new[] { new[] { near, far }, new[] { far, near } })
        {
            var nearest = EventMonsterSpawnMath.GroupByTile(pair);
            Assert(nearest.Count == 1 && nearest[0].Points[0].SourceKind == EventSpawnSourceKind.RecordedCandidate
                && nearest[0].Points.Count == 1 && nearest[0].Points[0].MonsterName != "后波怪物",
                "Only the closest wave is projected on a shared tile");
        }
        Assert(EventMonsterSpawnMath.FormatPlanSummaryLine(far).Contains("后波怪物"), "F1 still lists later waves");
        near.Points.Clear();
        near.Points.Add(new ResolvedSpawnPoint { NodeId = 7, TurnsAhead = 1, SourceKind = EventSpawnSourceKind.RecordedCandidate, MonsterName = "候选怪" });
        near.Points.Add(new ResolvedSpawnPoint { NodeId = 7, TurnsAhead = 1, SourceKind = EventSpawnSourceKind.StaticExact, MonsterName = "确定怪" });
        var mixed = EventMonsterSpawnMath.GroupByTile(new[] { near, far })[0].Points;
        Assert(mixed.Count == 2 && mixed[0].DisplayName == "可能是候选怪" && mixed[1].DisplayName == "确定怪",
            "Same-turn exact and candidate names retain separate confidence");

        // 15. Garden: inferred timing and room state yield to a server reschedule.
        EventSpawnSpec Garden(int at, EventSpawnScheduleSource source) => new EventSpawnSpec {
            EventId = 32089, TriggerProgress = at, TriggerLandUnits = new List<int> { 10 },
            IsDelayedSchedule = true, ScheduleSource = source };
        List<UpcomingEventSpawnPlan> GardenPlans(params EventSpawnSpec[] specs) =>
            EventMonsterSpawnMath.BuildUpcomingPlans(8, 8, 18, 2, specs, board65,
                id => EventMonsterSpawnCatalog.Lookup(82015, id), MonsterName);
        var inferred = Garden(9, EventSpawnScheduleSource.Map);
        var room = Garden(10, EventSpawnScheduleSource.RoomSnapshot);
        var live = Garden(9, EventSpawnScheduleSource.ServerUpdate);
        var roomPlans = GardenPlans(room, inferred);
        Assert(roomPlans.Count == 1 && roomPlans[0].TriggerProgress == 10 && roomPlans[0].Points.Count == 2,
            "32089 has one authoritative time and one spawn on each of #13 and #14");
        var changed = GardenPlans(live, inferred, room);
        Assert(changed.Count == 1 && changed[0].TriggerProgress == 9 &&
            EventMonsterSpawnMath.GroupByTile(changed).TrueForAll(g => g.Points.Count == 1),
            "Live schedule wins regardless of input order and never doubles counts");
        Assert(GardenPlans(inferred, room, Garden(11, EventSpawnScheduleSource.ServerUpdate)).Count == 0,
            "Moving a wave beyond the horizon removes the previous tip");

        // 16. Forest: the location is verified even when the species can vary.
        foreach (int id in new[] { 32133, 32134 })
        {
            var wave = new EventSpawnSpec { EventId = id, TriggerProgress = 1, LandUnitGroupIds = new List<int> { 3 } };
            var plan = EventMonsterSpawnMath.BuildUpcomingPlans(0, 0, 18, 2, new[] { wave }, board65,
                k => EventMonsterSpawnCatalog.Lookup(82017, k), MonsterName)[0];
            var forest = EventMonsterSpawnMath.GroupByTile(new[] { plan }).Find(g => g.NodeId == (id == 32133 ? 31 : 9));
            Assert(forest.Points[0].SourceKind == EventSpawnSourceKind.RecordedExact &&
                forest.Points[0].DisplayName == "急救兔兔" && forest.Points[0].VariableMonster &&
                EventMonsterSpawnMath.PositionSummary(plan).Contains("种类待定"), "Forest variant " + id);
        }

        if (_failed == 0)
        {
            Console.WriteLine("ALL EventMonsterSpawnMathTests PASSED (16 groups)");
            return 0;
        }
        Console.Error.WriteLine("FAILED count: " + _failed);
        return 1;
    }
}
