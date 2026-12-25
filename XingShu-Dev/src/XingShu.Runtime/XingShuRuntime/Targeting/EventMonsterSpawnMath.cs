using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Targeting
{
    internal enum EventSpawnSourceKind
    {
        StaticExact = 0,
        RecordedExact = 1,
        RecordedCandidate = 2,
        MonsterTileCandidate = 3,
    }

    internal enum EventSpawnScheduleSource
    {
        Map,
        RoomSnapshot,
        ServerUpdate,
    }

    internal sealed class EventSpawnSpec
    {
        public int EventId;
        public string EventName = "";
        public string EventDesc = "";
        public int TriggerProgress;
        public bool IsDelayedSchedule;
        public EventSpawnScheduleSource ScheduleSource;
        public List<int> Params1 = new List<int>();
        public List<int> Params2 = new List<int>();
        public List<int> TriggerLandUnits = new List<int>();
        public List<int> LandUnitGroupIds = new List<int>();
        public List<int> ActiveBossIds = new List<int>();
        public List<int> RandomMonsterIds = new List<int>();
        public bool HasCreateMonsterEffect;
    }

    internal sealed class EventSpawnObservation
    {
        public int NodeId;
        public int MonsterId;
        public int ObservedHits;
        public int TotalRuns;

        // A verified tile can have several possible occupants. Never infer a
        // fixed species from the location's sample count or a single local run.
        public bool VerifiedTile;
        public bool IsConsistentFixed => TotalRuns >= 2 && ObservedHits == TotalRuns;
    }

    internal sealed class ResolvedSpawnPoint
    {
        public int NodeId;
        public int TurnsAhead;
        public int TriggerProgress;
        public int EventId;
        public string EventName = "";
        public int MonsterId;
        public string MonsterName = "";
        public EventSpawnSourceKind SourceKind;
        public bool VariableMonster;
        public int ObservationCount;

        public string DisplayName => string.IsNullOrEmpty(MonsterName) ? "" :
            (VariableMonster || SourceKind == EventSpawnSourceKind.RecordedCandidate ? MonsterName + "?" : MonsterName);
    }

    internal sealed class UpcomingEventSpawnPlan
    {
        public int EventId;
        public string EventName = "";
        public string EventDesc = "";
        public int TriggerProgress;
        public int TurnsAhead;
        public bool IsDelayedSchedule;
        public bool UsesMonsterTileFallback;
        public bool IsFixedKnown;
        public bool IsRandomTileEvent;
        public readonly List<ResolvedSpawnPoint> Points = new List<ResolvedSpawnPoint>();
        public readonly List<KeyValuePair<string, int>> RandomRoster = new List<KeyValuePair<string, int>>();
    }

    internal sealed class TileSpawnBadgeGroup
    {
        public int NodeId;
        public int MinTurnsAhead;
        public EventSpawnSourceKind PrimarySourceKind;
        public readonly List<ResolvedSpawnPoint> Points = new List<ResolvedSpawnPoint>();
    }

    /// <summary>
    /// Pure, Unity-independent resolver for upcoming PVE map event monster spawn positions within a lookahead window.
    /// Follows strict truth semantics:
    /// 1. Exact static tiles from MapEventInfoConfigure Params1/Params2 when encoded in client tables.
    /// 2. Previously observed spawn tiles recorded from real MonsterRefreshS2C callbacks for server-defined LandUnits events.
    /// 3. Live board LandType.Monster candidate tiles only for random spawns. Unknown server-defined positions stay unmarked.
    /// Non-spawning events (pure stat buffs, boss wake-up without spawn, train damage) are excluded cleanly.
    /// </summary>
    internal static class EventMonsterSpawnMath
    {
        internal const int DefaultLookaheadRounds = 2;

        internal static bool IsLikelyMonsterUnitId(int id)
        {
            return id >= 1000 && id < 20000;
        }

        internal static bool IsSmallAttrBuffTail(IReadOnlyList<int> list, int startIndex)
        {
            if (list == null || startIndex < 0 || startIndex + 2 != list.Count) return false;
            int a = list[startIndex];
            int b = list[startIndex + 1];
            return a >= 0 && a <= 5 && b >= 0 && b <= 5;
        }

        internal static bool IsMonsterSpawningEvent(EventSpawnSpec spec)
        {
            if (spec == null) return false;
            if (spec.HasCreateMonsterEffect) return true;
            if (spec.LandUnitGroupIds != null && spec.LandUnitGroupIds.Count > 0) return true;
            if (spec.TriggerLandUnits != null && spec.TriggerLandUnits.Count > 0) return true;
            if (spec.ActiveBossIds != null && spec.ActiveBossIds.Count > 0) return true;
            if (spec.RandomMonsterIds != null && spec.RandomMonsterIds.Count > 0) return true;
            if (spec.Params1 != null && spec.Params1.Count > 0 && IsLikelyMonsterUnitId(spec.Params1[0])) return true;
            return false;
        }

        /// <summary>
        /// True when a spawning event places monsters on random board tiles rather than fixed server-defined LandUnits
        /// or static Params2 tile coordinates. Random-tile events must NEVER be memorized as "fixed points" after 1 match.
        /// </summary>
        internal static bool IsRandomTileSpawnEvent(
            EventSpawnSpec spec,
            ICollection<int> validBoardNodeIds = null,
            Func<int, bool> isKnownMonsterId = null)
        {
            if (spec == null) return false;
            bool hasLandUnits = (spec.LandUnitGroupIds != null && spec.LandUnitGroupIds.Count > 0)
                || (spec.TriggerLandUnits != null && spec.TriggerLandUnits.Count > 0);
            if (spec.HasCreateMonsterEffect && !hasLandUnits) return true;
            if (hasLandUnits) return false;

            if (spec.Params1 == null || spec.Params1.Count < 2 || !IsLikelyMonsterUnitId(spec.Params1[0])) return false;

            // If validBoardNodeIds is supplied, check whether Params1/Params2 encode exact static tiles.
            if (validBoardNodeIds != null && validBoardNodeIds.Count > 0)
            {
                if (TryExtractStaticExactSpawns(spec, validBoardNodeIds, isKnownMonsterId).Count > 0) return false;
            }
            else if (spec.Params2 != null && spec.Params2.Count == 1 && spec.Params1[1] >= 1 && spec.Params1[1] <= 20)
            {
                // Single fixed tile spawn like 32001/32007 p1=[1004,1,1] p2=[27]
                return false;
            }

            // Count-style random spawns: p1=[1002,4,8] p2=[], or p1=[1007,2,1008,1] p2=[], or p1=[1021,2,1022,2] p2=[1,2]
            return spec.Params1[1] >= 1 && spec.Params1[1] <= 20;
        }

        /// <summary>
        /// Extract (monsterId, count) roster for random-tile spawn events so players still see WHICH monsters
        /// and HOW MANY will spawn even when exact landing tiles are random.
        /// </summary>
        internal static List<KeyValuePair<int, int>> TryExtractRandomSpawnRoster(
            EventSpawnSpec spec,
            Func<int, bool> isKnownMonsterId = null)
        {
            var roster = new List<KeyValuePair<int, int>>();
            if (spec == null) return roster;

            if (spec.RandomMonsterIds != null && spec.RandomMonsterIds.Count > 0)
            {
                // MapEventEffectType.CreateMonster: [mon1, mon2, ...]; CreateMonsterOneKind: [monId, count, ...]
                if (spec.RandomMonsterIds.Count >= 2 && IsLikelyMonsterUnitId(spec.RandomMonsterIds[0])
                    && spec.RandomMonsterIds[1] >= 1 && spec.RandomMonsterIds[1] <= 20)
                {
                    if (MatchesMonster(spec.RandomMonsterIds[0], isKnownMonsterId))
                    {
                        roster.Add(new KeyValuePair<int, int>(spec.RandomMonsterIds[0], spec.RandomMonsterIds[1]));
                    }
                    return roster;
                }
                for (int i = 0; i < spec.RandomMonsterIds.Count; i++)
                {
                    int mid = spec.RandomMonsterIds[i];
                    if (IsLikelyMonsterUnitId(mid) && MatchesMonster(mid, isKnownMonsterId))
                    {
                        AddRosterCount(roster, mid, 1);
                    }
                }
                if (roster.Count > 0) return roster;
            }

            var p1 = spec.Params1;
            if (p1 == null || p1.Count < 2 || !IsLikelyMonsterUnitId(p1[0])) return roster;

            // Parse alternating (monsterId, count) pairs, e.g. [1002,4,8], [1007,2,1008,1], [1005,2,1025,1], [1028,3]
            int idx = 0;
            while (idx + 1 < p1.Count)
            {
                int id = p1[idx];
                int cnt = p1[idx + 1];
                if (!IsLikelyMonsterUnitId(id) || cnt < 1 || cnt > 20) break;
                if (MatchesMonster(id, isKnownMonsterId))
                {
                    AddRosterCount(roster, id, cnt);
                }
                idx += 2;
            }
            return roster;
        }

        private static void AddRosterCount(List<KeyValuePair<int, int>> roster, int monsterId, int add)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i].Key == monsterId)
                {
                    roster[i] = new KeyValuePair<int, int>(monsterId, roster[i].Value + add);
                    return;
                }
            }
            roster.Add(new KeyValuePair<int, int>(monsterId, add));
        }

        /// <summary>
        /// Extract exact static (monsterId, nodeId) pairs encoded in MapEventInfoConfigure.Params1/Params2.
        /// Returns empty list for random-pool or server-side LandUnits events.
        /// </summary>
        internal static List<KeyValuePair<int, int>> TryExtractStaticExactSpawns(
            EventSpawnSpec spec,
            ICollection<int> validBoardNodeIds,
            Func<int, bool> isKnownMonsterId = null)
        {
            var result = new List<KeyValuePair<int, int>>();
            if (spec == null || validBoardNodeIds == null || validBoardNodeIds.Count == 0) return result;
            var p1 = spec.Params1;
            var p2 = spec.Params2;
            if (p1 == null || p1.Count == 0 || p2 == null || p2.Count == 0) return result;

            if (!IsLikelyMonsterUnitId(p1[0])) return result;

            // Case A: p1 = [monsterId, count, ...] where p1[1] is a small count (1..20) and p2 = [singleNodeId]
            // Examples: 32001/32007 p1=[1004,1,1] p2=[27]; 34010/34012/34013 p1=[1002,1] p2=[21]
            if (p1.Count >= 2 && p1[1] >= 1 && p1[1] <= 20)
            {
                if (p2.Count == 1 && validBoardNodeIds.Contains(p2[0]) && MatchesMonster(p1[0], isKnownMonsterId))
                {
                    result.Add(new KeyValuePair<int, int>(p1[0], p2[0]));
                }
                return result;
            }

            // Case B: p1 starts with consecutive unit/monster IDs (e.g. [1015, 1016, 1016, 1016] or [1018, 21010])
            var unitIds = new List<int>();
            for (int i = 0; i < p1.Count; i++)
            {
                int val = p1[i];
                if (IsLikelyMonsterUnitId(val))
                {
                    unitIds.Add(val);
                }
                else
                {
                    break;
                }
            }
            if (unitIds.Count == 0) return result;

            int k = unitIds.Count;
            int nodeCount;
            if (p2.Count == k)
            {
                nodeCount = k;
            }
            else if (p2.Count == k + 2 && IsSmallAttrBuffTail(p2, k))
            {
                // Trailing [atkAdd, defAdd], e.g. 32024 p1=[1009,1010] p2=[55,60,1,1], 32044 p1=[1022,1021] p2=[24,0,1,1],
                // 32051 p1=[1026,2027,1029,1029,1029] p2=[47,27,15,9,3,1,1]
                nodeCount = k;
            }
            else if (p2.Count > k && k >= 2 && !(p2.Count == k + 2 && IsSmallAttrBuffTail(p2, k)))
            {
                // Extra nodes reuse the last monster ID, e.g. 32021 p1=[1011,1007] p2=[48,8,32]
                nodeCount = p2.Count;
            }
            else if (k == 1 && p2.Count == 1)
            {
                nodeCount = 1;
            }
            else
            {
                return result;
            }

            for (int i = 0; i < nodeCount; i++)
            {
                int nodeId = p2[i];
                if (!validBoardNodeIds.Contains(nodeId)) continue;
                int unitId = i < unitIds.Count ? unitIds[i] : unitIds[unitIds.Count - 1];
                if (!MatchesMonster(unitId, isKnownMonsterId)) continue;
                result.Add(new KeyValuePair<int, int>(unitId, nodeId));
            }
            return result;
        }

        private static bool MatchesMonster(int unitId, Func<int, bool> isKnownMonsterId)
        {
            if (isKnownMonsterId == null) return unitId >= 1000 && unitId < 2000;
            return isKnownMonsterId(unitId);
        }

        internal static List<UpcomingEventSpawnPlan> BuildUpcomingPlans(
            int currentProgress,
            int maxObservedProgress,
            int progressLimit,
            int lookaheadRounds,
            IReadOnlyList<EventSpawnSpec> events,
            ICollection<int> validBoardNodeIds,
            IReadOnlyList<int> monsterLandNodeIds,
            Func<int, IReadOnlyList<EventSpawnObservation>> lookupRecordedObservations,
            Func<int, string> resolveMonsterName,
            Func<int, bool> isKnownMonsterId = null,
            IReadOnlyDictionary<int, int> triggeredEventProgress = null)
        {
            var plans = new List<UpcomingEventSpawnPlan>();
            if (events == null || events.Count == 0 || validBoardNodeIds == null || validBoardNodeIds.Count == 0)
            {
                return plans;
            }

            int horizon = Math.Max(1, lookaheadRounds);
            int baseProgress = Math.Max(0, currentProgress);
            int maxAlreadyReached = Math.Max(baseProgress, maxObservedProgress);

            // One event ID denotes one wave. Resolve changes before filtering by
            // horizon, so a postponement outside the next two turns cancels the old tip.
            var schedules = new Dictionary<int, EventSpawnSpec>();
            for (int i = 0; i < events.Count; i++)
            {
                var candidate = events[i];
                if (candidate == null || candidate.EventId <= 0 || candidate.TriggerProgress <= 0) continue;
                if (!schedules.TryGetValue(candidate.EventId, out var previous) ||
                    (int)candidate.ScheduleSource >= (int)previous.ScheduleSource)
                    schedules[candidate.EventId] = candidate;
            }
            foreach (var spec in schedules.Values)
            {
                if (!IsMonsterSpawningEvent(spec)) continue;
                // MapEvent can precede the progress update. Each wave has its own event
                // ID, even when a later wave reuses the same monster and tile.
                if (triggeredEventProgress != null && triggeredEventProgress.ContainsKey(spec.EventId)) continue;

                int trigger = spec.TriggerProgress;
                if (progressLimit > 0 && trigger > progressLimit) continue;

                int delta = trigger - baseProgress;
                // Show strictly upcoming events within [1, lookaheadRounds] that have not already triggered.
                if (delta < 1 || delta > horizon) continue;
                if (trigger <= maxAlreadyReached && !spec.IsDelayedSchedule) continue;

                var plan = new UpcomingEventSpawnPlan
                {
                    EventId = spec.EventId,
                    EventName = string.IsNullOrEmpty(spec.EventName) ? ("事件#" + spec.EventId) : spec.EventName,
                    EventDesc = spec.EventDesc ?? "",
                    TriggerProgress = trigger,
                    TurnsAhead = delta,
                    IsDelayedSchedule = spec.IsDelayedSchedule,
                };

                // Tier 1A: Authoritative static exact node IDs from client MapEvent config
                var staticPairs = TryExtractStaticExactSpawns(spec, validBoardNodeIds, isKnownMonsterId);
                if (staticPairs.Count > 0)
                {
                    plan.IsFixedKnown = true;
                    for (int s = 0; s < staticPairs.Count; s++)
                    {
                        int monId = staticPairs[s].Key;
                        int nodeId = staticPairs[s].Value;
                        plan.Points.Add(new ResolvedSpawnPoint
                        {
                            NodeId = nodeId,
                            TurnsAhead = delta,
                            TriggerProgress = trigger,
                            EventId = spec.EventId,
                            EventName = plan.EventName,
                            MonsterId = monId,
                            MonsterName = SafeMonsterName(monId, resolveMonsterName),
                            SourceKind = EventSpawnSourceKind.StaticExact,
                            ObservationCount = 0,
                        });
                    }
                    plans.Add(plan);
                    continue;
                }

                bool isRandomEvent = IsRandomTileSpawnEvent(spec, validBoardNodeIds, isKnownMonsterId);
                plan.IsRandomTileEvent = isRandomEvent;

                // Tier 1B: Previously observed / Bot-verified exact/candidate tiles for server-side LandUnits events.
                // Never treat a random-tile spawn event as fixed even if stale local memory has an old entry.
                if (!isRandomEvent)
                {
                    IReadOnlyList<EventSpawnObservation> recorded = lookupRecordedObservations != null
                        ? lookupRecordedObservations(spec.EventId)
                        : null;
                    if (recorded != null && recorded.Count > 0)
                    {
                        bool allConsistent = true;
                        for (int r = 0; r < recorded.Count; r++)
                        {
                            var obs = recorded[r];
                            if (obs == null || !validBoardNodeIds.Contains(obs.NodeId) ||
                                !MatchesMonster(obs.MonsterId, isKnownMonsterId)) continue;
                            if (!obs.IsConsistentFixed) allConsistent = false;
                            plan.Points.Add(new ResolvedSpawnPoint
                            {
                                NodeId = obs.NodeId,
                                TurnsAhead = delta,
                                TriggerProgress = trigger,
                                EventId = spec.EventId,
                                EventName = plan.EventName,
                                MonsterId = obs.MonsterId,
                                MonsterName = SafeMonsterName(obs.MonsterId, resolveMonsterName),
                                SourceKind = obs.VerifiedTile || obs.IsConsistentFixed
                                    ? EventSpawnSourceKind.RecordedExact
                                    : EventSpawnSourceKind.RecordedCandidate,
                                VariableMonster = obs.VerifiedTile && !obs.IsConsistentFixed,
                                ObservationCount = obs.ObservedHits,
                            });
                        }
                        if (plan.Points.Count > 0)
                        {
                            plan.IsFixedKnown = allConsistent;
                            plans.Add(plan);
                            continue;
                        }
                    }
                    // A server-side tile group is not drawn from LandType.Monster.
                    // Keep the event in the banner and F1 until we know its position.
                    plans.Add(plan);
                    continue;
                }

                // Tier 2: Random spawns only.
                plan.UsesMonsterTileFallback = true;
                var roster = TryExtractRandomSpawnRoster(spec, isKnownMonsterId);
                for (int r = 0; r < roster.Count; r++)
                {
                    plan.RandomRoster.Add(new KeyValuePair<string, int>(
                        SafeMonsterName(roster[r].Key, resolveMonsterName),
                        roster[r].Value));
                }
                if (monsterLandNodeIds != null && monsterLandNodeIds.Count > 0)
                {
                    for (int m = 0; m < monsterLandNodeIds.Count; m++)
                    {
                        int nodeId = monsterLandNodeIds[m];
                        if (!validBoardNodeIds.Contains(nodeId)) continue;
                        plan.Points.Add(new ResolvedSpawnPoint
                        {
                            NodeId = nodeId,
                            TurnsAhead = delta,
                            TriggerProgress = trigger,
                            EventId = spec.EventId,
                            EventName = plan.EventName,
                            MonsterId = 0,
                            MonsterName = "",
                            SourceKind = EventSpawnSourceKind.MonsterTileCandidate,
                            ObservationCount = 0,
                        });
                    }
                }
                plans.Add(plan);
            }

            plans.Sort((a, b) =>
            {
                int cmp = a.TurnsAhead.CompareTo(b.TurnsAhead);
                if (cmp != 0) return cmp;
                return a.EventId.CompareTo(b.EventId);
            });
            return plans;
        }

        internal static List<TileSpawnBadgeGroup> GroupByTile(IReadOnlyList<UpcomingEventSpawnPlan> plans)
        {
            var map = new Dictionary<int, TileSpawnBadgeGroup>();
            if (plans != null)
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    var plan = plans[i];
                    if (plan == null) continue;
                    for (int j = 0; j < plan.Points.Count; j++)
                    {
                        var pt = plan.Points[j];
                        TileSpawnBadgeGroup group;
                        // Only the nearest wave belongs on the board. The full
                        // plans (including the next wave on this tile) remain in F1.
                        if (!map.TryGetValue(pt.NodeId, out group) || pt.TurnsAhead < group.MinTurnsAhead)
                        {
                            group = new TileSpawnBadgeGroup
                            {
                                NodeId = pt.NodeId,
                                MinTurnsAhead = pt.TurnsAhead,
                                PrimarySourceKind = pt.SourceKind,
                            };
                            map[pt.NodeId] = group;
                        }
                        if (pt.TurnsAhead != group.MinTurnsAhead) continue;
                        if ((int)pt.SourceKind < (int)group.PrimarySourceKind) group.PrimarySourceKind = pt.SourceKind;
                        group.Points.Add(pt);
                    }
                }
            }

            var list = new List<TileSpawnBadgeGroup>(map.Values);
            list.Sort((a, b) =>
            {
                int cmp = a.MinTurnsAhead.CompareTo(b.MinTurnsAhead);
                if (cmp != 0) return cmp;
                return a.NodeId.CompareTo(b.NodeId);
            });
            return list;
        }

        internal static string FormatTileBadgeText(TileSpawnBadgeGroup group)
        {
            if (group == null || group.Points.Count == 0) return "";
            string turnTag = group.MinTurnsAhead <= 1 ? "下回合" : (group.MinTurnsAhead + "回合后");

            // Aggregate named monsters on this tile (preserving order)
            var counts = new Dictionary<string, int>();
            var order = new List<string>();

            for (int i = 0; i < group.Points.Count; i++)
            {
                var pt = group.Points[i];
                string displayName = pt.DisplayName;
                if (!string.IsNullOrEmpty(displayName))
                {
                    int cur;
                    if (!counts.TryGetValue(displayName, out cur))
                    {
                        order.Add(displayName);
                        counts[displayName] = 1;
                    }
                    else
                    {
                        counts[displayName] = cur + 1;
                    }
                }
            }

            if (order.Count == 0)
            {
                return turnTag + " 刷怪候选 #" + group.NodeId;
            }

            var sb = new StringBuilder();
            sb.Append(turnTag).Append(" · ");
            int shown = Math.Min(order.Count, 2);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(" / ");
                string name = order[i];
                sb.Append(name);
                if (counts[name] > 1) sb.Append("×").Append(counts[name]);
            }
            if (order.Count > shown) sb.Append(" 等");
            return sb.ToString();
        }

        internal static string PositionSummary(UpcomingEventSpawnPlan plan)
        {
            if (plan.Points.Count == 0) return "落点待定";
            var locations = new HashSet<int>();
            bool candidate = false;
            foreach (var pt in plan.Points)
            {
                locations.Add(pt.NodeId);
                if (pt.SourceKind == EventSpawnSourceKind.RecordedCandidate) candidate = true;
            }
            if (plan.IsFixedKnown) return locations.Count + "处固定点";
            return candidate ? "历史候选" + locations.Count + "处" : "固定格，种类待定";
        }

        internal static string FormatPlanSummaryLine(UpcomingEventSpawnPlan plan)
        {
            if (plan == null) return "";
            string turnTag = plan.TurnsAhead <= 1 ? "下回合" : (plan.TurnsAhead + "回合后");
            var sb = new StringBuilder();
            sb.Append("• 第").Append(plan.TriggerProgress).Append("轮（").Append(turnTag).Append("）");
            sb.Append("【").Append(plan.EventName).Append("】");

            if (plan.UsesMonsterTileFallback)
            {
                if (plan.RandomRoster.Count > 0)
                {
                    sb.Append("（随机位置）：");
                    for (int i = 0; i < plan.RandomRoster.Count; i++)
                    {
                        if (i > 0) sb.Append("、");
                        sb.Append(plan.RandomRoster[i].Key).Append("×").Append(plan.RandomRoster[i].Value);
                    }
                    if (plan.Points.Count > 0) sb.Append("，标出 ").Append(plan.Points.Count).Append(" 处怪物格");
                    return sb.ToString();
                }
                sb.Append(plan.IsRandomTileEvent ? "：随机刷怪，标出 " : "：随机/待实测，标出 ")
                  .Append(plan.Points.Count).Append(" 处怪物格候选");
                if (!string.IsNullOrEmpty(plan.EventDesc))
                {
                    sb.Append("（").Append(TrimShort(plan.EventDesc, 32)).Append("）");
                }
                return sb.ToString();
            }

            sb.Append("（").Append(PositionSummary(plan)).Append("）");
            if (plan.Points.Count == 0) return sb.ToString();
            sb.Append(" ");
            int limit = Math.Min(plan.Points.Count, 6);
            for (int i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append("、");
                var pt = plan.Points[i];
                sb.Append(string.IsNullOrEmpty(pt.MonsterName) ? "怪物" : pt.DisplayName)
                  .Append("#").Append(pt.NodeId);
            }
            if (plan.Points.Count > limit) sb.Append(" 等").Append(plan.Points.Count).Append("处");
            return sb.ToString();
        }

        // Keep the tip near its ring. Try the other side of a busy tile rather
        // than pushing a label across the board or over native status bars.
        internal static bool TryPlaceLabel(float cx, float cy, float width, float height,
            float screenWidth, float screenHeight, Func<float, float, float, float, bool> occupied,
            out float x, out float y)
        {
            x = y = 0;
            if (!(width > 0 && height > 0 && cx >= 0 && cy >= 0 &&
                  cx <= screenWidth && cy <= screenHeight && width <= screenWidth && height <= screenHeight))
                return false;
            x = Math.Max(0, Math.Min(cx - width * .5f, screenWidth - width));
            for (int i = 0; i < 4; i++)
            {
                float gap = i < 2 ? 0f : height + 4f;
                y = i % 2 == 0 ? cy - height - 6f - gap : cy + 20f + gap;
                if (y >= 0f && y + height <= screenHeight && !occupied(x, y, width, height)) return true;
            }
            return false;
        }

        private static string SafeMonsterName(int monsterId, Func<int, string> resolveMonsterName)
        {
            if (monsterId <= 0) return "";
            if (resolveMonsterName != null)
            {
                string resolved = resolveMonsterName(monsterId);
                if (!string.IsNullOrEmpty(resolved)) return resolved;
            }
            return "怪物" + monsterId;
        }

        private static string TrimShort(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen) + "…";
        }
    }
}
