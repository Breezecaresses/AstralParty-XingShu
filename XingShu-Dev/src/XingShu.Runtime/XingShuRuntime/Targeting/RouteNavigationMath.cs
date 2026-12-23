using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    public struct RouteNavTileMeta
    {
        public int NodeId;
        public int LandType;
        public string TypeName;
        public string IconUrl;
        public bool IsSelfBorn;
        public bool IsFillingStation;
        public bool HasMonster;
        public bool HasHazard;
        public bool HasOtherPlayer;
    }

    public sealed class RouteNavOption
    {
        public int LandId;
        public int LandType;
        public string TypeName = string.Empty;
        public string DisplayLabel = string.Empty;
        public string IconUrl = string.Empty;
        public bool IsSelfBorn;
        public bool IsPassThrough;
        public int PassSteps;
        public int IndexInGroup;
        public bool HasMonster;
        public bool HasHazard;
        public bool HasOtherPlayer;
        public readonly List<int> ValidFirstSteps = new List<int>();
    }

    public sealed class RouteNavGroup
    {
        public int LandType;
        public string TypeName = string.Empty;
        public string IconUrl = string.Empty;
        public readonly List<RouteNavOption> Options = new List<RouteNavOption>();
    }

    /// <summary>
    /// Pure deterministic board-graph route navigation solver for normal dice movement.
    /// Computes all reachable final destinations + pass-through FillingStation/own-Born stops,
    /// reconciles with native RoadLineManager terminals, maps each destination to its legal
    /// first-step fork arrows, and groups/sorts options by strategic priority.
    /// Zero Unity dependencies — 100% unit-testable.
    /// </summary>
    public static class RouteNavigationMath
    {
        private readonly struct StepState : IEquatable<StepState>
        {
            public readonly int Cur;
            public readonly int Pre;

            public StepState(int cur, int pre)
            {
                Cur = cur;
                Pre = pre;
            }

            public bool Equals(StepState other) => Cur == other.Cur && Pre == other.Pre;
            public override bool Equals(object obj) => obj is StepState other && Equals(other);
            public override int GetHashCode() => (Cur * 397) ^ Pre;
        }

        private sealed class LandOutcomeAccum
        {
            public readonly HashSet<int> FinalFirstSteps = new HashSet<int>();
            public readonly HashSet<int> PassFirstSteps = new HashSet<int>();
            public int MinPassSteps = int.MaxValue;
        }

        /// <summary>
        /// Strategic display priority for grouped LandType buttons (mirrors QuickRoute's
        /// high-value-first ordering: own Born -> FillingStation -> MoveAgain -> Shops -> Relic/Gift -> ... -> Hazards).
        /// </summary>
        public static int GetLandTypeSortPriority(int landType)
        {
            switch (landType)
            {
                case 1: return 1;    // Born (起点/出生点)
                case 2: return 2;    // FillingStation (保障点/补给站)
                case 12: return 3;   // MoveAgain (再行动/疾行)
                case 8: return 4;    // Shop (商店)
                case 24: return 5;   // PveShop (PVE商店)
                case 25: return 6;   // Relic (筹码)
                case 9: return 7;    // Gift (礼物/宝箱)
                case 5: return 8;    // RollGold (金币)
                case 3: return 9;    // DrawCard (抽牌)
                case 4: return 10;   // Heal (治疗)
                case 14: return 11;  // Hospital (医院)
                case 18: return 12;  // Pray (祈祷)
                case 13: return 13;  // Gamble / Casino
                case 15: return 14;  // Lottery
                case 19: return 15;  // Divination
                case 10: return 16;  // Event (随机事件)
                case 7: return 17;   // Teleport (传送)
                case 11: return 18;  // Battery / Special
                case 20: return 19;  // Vendor / BuildShop
                case 21: return 20;
                case 22: return 21;
                case 23: return 22;
                case 6: return 23;   // Blank / Normal
                case 16: return 24;  // Monster / Danger
                case 17: return 25;  // Gimmick
                case 26: return 26;  // MindTraining
                case 27: return 27;  // BloodLoss
                default: return 100 + landType;
            }
        }

        /// <summary>
        /// Solves grouped reachable destinations from (standLandId, fromLandId, steps).
        /// </summary>
        /// <param name="standLandId">Current tile ID.</param>
        /// <param name="fromLandId">Previous tile ID (ignored when forceDir == true).</param>
        /// <param name="forceDir">True when player.Hero.ForceDir == true (all exits allowed).</param>
        /// <param name="steps">Remaining movement steps (canStep).</param>
        /// <param name="nextStepResolver">Given (curNodeId, prevNodeId), returns legal next node IDs.</param>
        /// <param name="tileMetaResolver">Resolves metadata (LandType, TypeName, IconUrl, IsSelfBorn, IsFillingStation, occupants).</param>
        /// <param name="allowedFirstSteps">Optional active fork arrow EndLandIds (used when selecting at a fork with >= 2 arrows).</param>
        /// <param name="nativeStopTerminals">Optional terminal IDs from RoadLineManager.stopEffects to reconcile edge-case routes.</param>
        /// <param name="nativeFirstStepsForTerminal">Optional resolver returning path[1] first steps from RoadLineManager.GetTargetPathsByTerminal.</param>
        public static List<RouteNavGroup> SolveGroups(
            int standLandId,
            int fromLandId,
            bool forceDir,
            int steps,
            Func<int, int, IList<int>> nextStepResolver,
            Func<int, RouteNavTileMeta> tileMetaResolver,
            IList<int> allowedFirstSteps = null,
            IList<int> nativeStopTerminals = null,
            Func<int, IList<int>> nativeFirstStepsForTerminal = null)
        {
            var groups = new List<RouteNavGroup>();
            if (standLandId < 0 || steps <= 0 || nextStepResolver == null || tileMetaResolver == null)
            {
                return groups;
            }

            int effectiveFrom = forceDir ? -1 : fromLandId;
            var accums = new Dictionary<int, LandOutcomeAccum>();

            RunLayeredDp(standLandId, effectiveFrom, steps, nextStepResolver, tileMetaResolver, allowedFirstSteps, accums);

            // Reconcile against native RoadLineManager.stopEffects terminals if any native terminal wasn't reached
            if (nativeStopTerminals != null && nativeStopTerminals.Count > 0)
            {
                bool anyMissing = false;
                for (int i = 0; i < nativeStopTerminals.Count; i++)
                {
                    int term = nativeStopTerminals[i];
                    if (term >= 0 && (!accums.TryGetValue(term, out var a) || a.FinalFirstSteps.Count == 0))
                    {
                        anyMissing = true;
                        break;
                    }
                }

                // Retry without fromLandId restriction if no explicit fork arrows constrained us
                if (anyMissing && effectiveFrom != -1 && (allowedFirstSteps == null || allowedFirstSteps.Count == 0))
                {
                    RunLayeredDp(standLandId, -1, steps, nextStepResolver, tileMetaResolver, null, accums);
                }

                // Direct fallback from native RoadLineManager paths for any remaining terminal
                if (nativeFirstStepsForTerminal != null)
                {
                    for (int i = 0; i < nativeStopTerminals.Count; i++)
                    {
                        int term = nativeStopTerminals[i];
                        if (term < 0) continue;
                        if (accums.TryGetValue(term, out var existing) && existing.FinalFirstSteps.Count > 0) continue;
                        IList<int> nativeFirsts = nativeFirstStepsForTerminal(term);
                        if (nativeFirsts != null && nativeFirsts.Count > 0)
                        {
                            var acc = GetOrCreateAccum(accums, term);
                            for (int j = 0; j < nativeFirsts.Count; j++)
                            {
                                if (nativeFirsts[j] >= 0) acc.FinalFirstSteps.Add(nativeFirsts[j]);
                            }
                        }
                    }
                }
            }

            if (accums.Count == 0) return groups;

            // Group outcomes by LandType
            var byType = new Dictionary<int, RouteNavGroup>();
            foreach (var kv in accums)
            {
                int landId = kv.Key;
                var acc = kv.Value;
                bool isFinal = acc.FinalFirstSteps.Count > 0;
                if (!isFinal && acc.PassFirstSteps.Count == 0) continue;

                RouteNavTileMeta meta = tileMetaResolver(landId);
                if (meta.NodeId < 0) continue;

                if (!byType.TryGetValue(meta.LandType, out var grp))
                {
                    grp = new RouteNavGroup
                    {
                        LandType = meta.LandType,
                        TypeName = string.IsNullOrEmpty(meta.TypeName) ? $"地块{meta.LandType}" : meta.TypeName,
                        IconUrl = meta.IconUrl ?? string.Empty,
                    };
                    byType[meta.LandType] = grp;
                }
                else if (string.IsNullOrEmpty(grp.IconUrl) && !string.IsNullOrEmpty(meta.IconUrl))
                {
                    grp.IconUrl = meta.IconUrl;
                }

                var opt = new RouteNavOption
                {
                    LandId = landId,
                    LandType = meta.LandType,
                    TypeName = grp.TypeName,
                    IconUrl = !string.IsNullOrEmpty(meta.IconUrl) ? meta.IconUrl : grp.IconUrl,
                    IsSelfBorn = meta.IsSelfBorn,
                    IsPassThrough = !isFinal,
                    PassSteps = isFinal ? steps : acc.MinPassSteps,
                    HasMonster = meta.HasMonster,
                    HasHazard = meta.HasHazard,
                    HasOtherPlayer = meta.HasOtherPlayer,
                };
                var srcSet = isFinal ? acc.FinalFirstSteps : acc.PassFirstSteps;
                foreach (int fs in srcSet) opt.ValidFirstSteps.Add(fs);
                opt.ValidFirstSteps.Sort();
                grp.Options.Add(opt);
            }

            foreach (var kv in byType)
            {
                var grp = kv.Value;
                grp.Options.Sort((a, b) =>
                {
                    if (a.IsSelfBorn != b.IsSelfBorn) return a.IsSelfBorn ? -1 : 1;
                    if (a.IsPassThrough != b.IsPassThrough) return a.IsPassThrough ? 1 : -1;
                    return a.LandId.CompareTo(b.LandId);
                });

                int count = grp.Options.Count;
                for (int i = 0; i < count; i++)
                {
                    var opt = grp.Options[i];
                    opt.IndexInGroup = i + 1;
                    string suffix;
                    if (opt.IsSelfBorn && opt.IsPassThrough) suffix = "(己·途经)";
                    else if (opt.IsSelfBorn) suffix = "(己)";
                    else if (opt.IsPassThrough) suffix = "(途经)";
                    else suffix = string.Empty;

                    opt.DisplayLabel = count == 1
                        ? grp.TypeName + suffix
                        : grp.TypeName + opt.IndexInGroup + suffix;
                }
                groups.Add(grp);
            }

            groups.Sort((a, b) =>
            {
                int pa = GetLandTypeSortPriority(a.LandType);
                int pb = GetLandTypeSortPriority(b.LandType);
                if (pa != pb) return pa.CompareTo(pb);
                return a.LandType.CompareTo(b.LandType);
            });

            return groups;
        }

        /// <summary>
        /// Picks up to <paramref name="maxCount"/> representative paths prioritizing distinct first steps (path[1]).
        /// </summary>
        public static List<int> SelectRepresentativePathIndices(IList<IList<int>> paths, int maxCount)
        {
            var picked = new List<int>();
            if (paths == null || paths.Count == 0 || maxCount <= 0) return picked;

            var seenFirstSteps = new HashSet<int>();
            var used = new HashSet<int>();

            // Pass 1: one path per unique first step
            for (int i = 0; i < paths.Count && picked.Count < maxCount; i++)
            {
                var p = paths[i];
                if (p == null || p.Count < 2) continue;
                if (seenFirstSteps.Add(p[1]))
                {
                    picked.Add(i);
                    used.Add(i);
                }
            }

            // Pass 2: fill remaining budget
            for (int i = 0; i < paths.Count && picked.Count < maxCount; i++)
            {
                if (used.Contains(i)) continue;
                var p = paths[i];
                if (p == null || p.Count < 2) continue;
                picked.Add(i);
                used.Add(i);
            }

            return picked;
        }

        private static void RunLayeredDp(
            int standLandId,
            int fromLandId,
            int steps,
            Func<int, int, IList<int>> nextStepResolver,
            Func<int, RouteNavTileMeta> tileMetaResolver,
            IList<int> allowedFirstSteps,
            Dictionary<int, LandOutcomeAccum> accums)
        {
            IList<int> initialExits = (allowedFirstSteps != null && allowedFirstSteps.Count > 0)
                ? allowedFirstSteps
                : nextStepResolver(standLandId, fromLandId);

            if (initialExits == null || initialExits.Count == 0) return;

            var distinctFirst = new List<int>(initialExits.Count);
            var seenFirst = new HashSet<int>();
            for (int i = 0; i < initialExits.Count; i++)
            {
                int n = initialExits[i];
                if (n >= 0 && seenFirst.Add(n)) distinctFirst.Add(n);
            }

            for (int fi = 0; fi < distinctFirst.Count; fi++)
            {
                int firstStep = distinctFirst[fi];
                var layer = new HashSet<StepState> { new StepState(firstStep, standLandId) };

                if (steps == 1)
                {
                    GetOrCreateAccum(accums, firstStep).FinalFirstSteps.Add(firstStep);
                    continue;
                }

                // Step 1 intermediate pass-through check
                TryRecordPassThrough(firstStep, firstStep, 1, tileMetaResolver, accums);

                for (int stepIdx = 2; stepIdx <= steps; stepIdx++)
                {
                    var nextLayer = new HashSet<StepState>();
                    foreach (var st in layer)
                    {
                        var nexts = nextStepResolver(st.Cur, st.Pre);
                        if (nexts == null || nexts.Count == 0) continue;
                        for (int k = 0; k < nexts.Count; k++)
                        {
                            int nxt = nexts[k];
                            if (nxt < 0) continue;
                            nextLayer.Add(new StepState(nxt, st.Cur));
                        }
                    }

                    layer = nextLayer;
                    if (layer.Count == 0) break;

                    if (stepIdx < steps)
                    {
                        foreach (var st in layer)
                        {
                            TryRecordPassThrough(st.Cur, firstStep, stepIdx, tileMetaResolver, accums);
                        }
                    }
                    else
                    {
                        foreach (var st in layer)
                        {
                            GetOrCreateAccum(accums, st.Cur).FinalFirstSteps.Add(firstStep);
                        }
                    }
                }
            }
        }

        private static void TryRecordPassThrough(
            int landId,
            int firstStep,
            int stepIdx,
            Func<int, RouteNavTileMeta> tileMetaResolver,
            Dictionary<int, LandOutcomeAccum> accums)
        {
            RouteNavTileMeta meta = tileMetaResolver(landId);
            if (!meta.IsFillingStation && !meta.IsSelfBorn) return;
            var acc = GetOrCreateAccum(accums, landId);
            acc.PassFirstSteps.Add(firstStep);
            if (stepIdx < acc.MinPassSteps) acc.MinPassSteps = stepIdx;
        }

        private static LandOutcomeAccum GetOrCreateAccum(Dictionary<int, LandOutcomeAccum> map, int landId)
        {
            if (!map.TryGetValue(landId, out var acc))
            {
                acc = new LandOutcomeAccum();
                map[landId] = acc;
            }
            return acc;
        }
    }
}
