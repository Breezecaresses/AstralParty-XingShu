using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    internal readonly struct ScreenVec2
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly bool Valid;

        internal ScreenVec2(float x, float y, bool valid = true)
        {
            X = x;
            Y = y;
            Valid = valid;
        }
    }

    internal struct MoveTileInfo
    {
        internal int NodeId;
        internal bool IsNeedStop;
        internal bool HasMonster;
        internal bool HasOtherPlayer;
        internal bool HasHazard;
    }

    internal sealed class MoveBranchInfo
    {
        internal int BranchIndex;
        internal int ForkNodeId;
        internal int FirstStepNodeId;
        internal string Label;
        internal string ShortArrow;
        internal string ColorHex;
    }

    internal sealed class MoveRouteOutcome
    {
        internal int DicePoint;
        internal int EffectiveSteps;
        internal int BranchIndex;
        internal bool IsSharedStem;
        internal bool HasSubFork;
        internal int LandingNodeId;
        internal int[] PathNodeIds;
        // Where the last step comes from. More than one if ways of the same branch meet here.
        internal readonly List<int> PreviousNodeIds = new List<int>();
        internal readonly List<int> PassThroughStopNodes = new List<int>();
        internal bool LandingHasMonster;
        internal bool PassThroughMonster;
        internal bool LandingHasPlayer;
        internal bool PassThroughPlayer;
        internal bool LandingHasHazard;
        internal bool PassThroughHazard;

        internal bool MatchesBranchFilter(int selectedBranch)
        {
            if (selectedBranch < 0) return true;
            return IsSharedStem || BranchIndex == selectedBranch;
        }
    }

    internal sealed class MoveDiceSlotPreview
    {
        internal int DicePoint;
        internal int EffectiveSteps;
        internal readonly List<MoveRouteOutcome> Outcomes = new List<MoveRouteOutcome>();
    }

    internal sealed class MoveAssistPlan
    {
        internal int StartNodeId;
        internal int MaxDicePoint;
        internal int ExtraMovePoint;
        internal int PrimaryForkNodeId;
        internal bool HasFork;
        internal readonly List<MoveBranchInfo> Branches = new List<MoveBranchInfo>();
        internal readonly List<MoveDiceSlotPreview> Slots = new List<MoveDiceSlotPreview>();

        internal MoveBranchInfo GetBranch(int branchIndex)
        {
            for (int i = 0; i < Branches.Count; i++)
            {
                if (Branches[i].BranchIndex == branchIndex) return Branches[i];
            }
            return null;
        }

        internal MoveDiceSlotPreview GetSlot(int dicePoint)
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                if (Slots[i].DicePoint == dicePoint) return Slots[i];
            }
            return null;
        }
    }

    /// <summary>
    /// Pure deterministic board-graph solver for remote dice and skill point selection.
    /// Computes speed-adjusted effective steps, first-fork branch classification, screen-space
    /// directional labels, pass-through stoppable tiles, and monster/player/hazard presence.
    /// </summary>
    internal static class MoveAssistMath
    {
        private const int MaxPathsPerStep = 64;

        private static readonly string[] BranchPaletteHex =
        {
            "#38BDF8", // Cyan (Branch 0 / Left)
            "#F59E0B", // Amber (Branch 1 / Right)
            "#E879F9", // Fuchsia (Branch 2)
            "#34D399", // Emerald (Branch 3)
        };

        private sealed class WalkState
        {
            internal int NodeId;
            internal int PrevNodeId;
            internal int PrimaryForkNodeId;
            internal int PrimaryBranchExitNodeId;
            internal bool HasSubFork;
            internal int[] Path;
        }

        internal static int ComputeEffectiveSteps(int dicePoint, int extraMovePoint)
        {
            int raw = dicePoint + extraMovePoint;
            return raw < 1 ? 1 : raw;
        }

        // Whether something that was put on a tile is a trap or an obstacle to a player.
        // kind: its SummonType, or below 0 when that cannot be read. Better one mark too many then.
        internal static bool IsHazard(int summonId, int kind)
        {
            if (summonId == 12922) return false; // 魔渊区域 in PVE. It only slows monsters down (STRSkill 129020).
            if (summonId == 11111) return true; // 影子 is told to be something to pick up, but hurts the other side (STRSkill 111110).
            switch (kind)
            {
                case 3: // Gold
                case 4: // Pickup
                case 5: // ControllableUnit
                    return false;
                default: return true; // Trap, Barricade, and whatever has no kind.
            }
        }

        internal static string GetBranchColorHex(int branchIndex)
        {
            if (branchIndex < 0) return BranchPaletteHex[0];
            return BranchPaletteHex[branchIndex % BranchPaletteHex.Length];
        }

        internal static MoveAssistPlan BuildPlan(
            Dictionary<int, List<int>> adjacency,
            int startNodeId,
            IList<int> firstForwardNodes,
            int maxDicePoint,
            int extraMovePoint,
            Func<int, MoveTileInfo> tileInfoResolver = null,
            Func<int, ScreenVec2> screenProjector = null)
        {
            var plan = new MoveAssistPlan
            {
                StartNodeId = startNodeId,
                MaxDicePoint = maxDicePoint > 0 ? maxDicePoint : 0,
                ExtraMovePoint = extraMovePoint,
                PrimaryForkNodeId = -1,
                HasFork = false,
            };

            if (adjacency == null || adjacency.Count == 0 || startNodeId < 0 || maxDicePoint <= 0)
            {
                return plan;
            }

            // Sanitize legal first steps from StartNodeId
            var validFirst = new List<int>();
            if (firstForwardNodes != null)
            {
                for (int i = 0; i < firstForwardNodes.Count; i++)
                {
                    int nxt = firstForwardNodes[i];
                    if (nxt >= 0 && nxt != startNodeId && adjacency.ContainsKey(nxt) && !validFirst.Contains(nxt))
                    {
                        validFirst.Add(nxt);
                    }
                }
            }
            if (validFirst.Count == 0 && adjacency.TryGetValue(startNodeId, out var startAdj) && startAdj != null)
            {
                for (int i = 0; i < startAdj.Count; i++)
                {
                    int nxt = startAdj[i];
                    if (nxt >= 0 && nxt != startNodeId && adjacency.ContainsKey(nxt) && !validFirst.Contains(nxt))
                    {
                        validFirst.Add(nxt);
                    }
                }
            }
            if (validFirst.Count == 0)
            {
                return plan;
            }

            int maxEffSteps = 1;
            for (int d = 1; d <= maxDicePoint; d++)
            {
                int eff = ComputeEffectiveSteps(d, extraMovePoint);
                if (eff > maxEffSteps) maxEffSteps = eff;
            }

            // Step-by-step forward walk from step 1..maxEffSteps
            var statesByStep = new Dictionary<int, List<WalkState>>(maxEffSteps);
            var step1 = new List<WalkState>(validFirst.Count);
            bool startIsFork = validFirst.Count > 1;
            int firstForkNodeId = startIsFork ? startNodeId : -1;
            var primaryExitOrder = new List<int>();

            for (int i = 0; i < validFirst.Count; i++)
            {
                int nxt = validFirst[i];
                if (startIsFork)
                {
                    primaryExitOrder.Add(nxt);
                }
                step1.Add(new WalkState
                {
                    NodeId = nxt,
                    PrevNodeId = startNodeId,
                    PrimaryForkNodeId = startIsFork ? startNodeId : -1,
                    PrimaryBranchExitNodeId = startIsFork ? nxt : -1,
                    HasSubFork = false,
                    Path = new[] { startNodeId, nxt },
                });
            }
            statesByStep[1] = step1;

            for (int s = 2; s <= maxEffSteps; s++)
            {
                var prevList = statesByStep[s - 1];
                var nextList = new List<WalkState>(prevList.Count * 2);
                for (int i = 0; i < prevList.Count; i++)
                {
                    var st = prevList[i];
                    var exits = GetForwardExits(adjacency, st.NodeId, st.PrevNodeId);
                    if (exits.Count == 0) continue;

                    bool isForkHere = exits.Count > 1;
                    bool isPrimaryForkHere = isForkHere && st.PrimaryForkNodeId < 0;
                    if (isPrimaryForkHere && firstForkNodeId < 0)
                    {
                        firstForkNodeId = st.NodeId;
                    }

                    for (int e = 0; e < exits.Count; e++)
                    {
                        if (nextList.Count >= MaxPathsPerStep) break;
                        int nxt = exits[e];
                        int forkId = st.PrimaryForkNodeId;
                        int branchExit = st.PrimaryBranchExitNodeId;
                        bool subFork = st.HasSubFork;

                        if (isPrimaryForkHere)
                        {
                            forkId = st.NodeId;
                            branchExit = nxt;
                            if (st.NodeId == firstForkNodeId && !primaryExitOrder.Contains(nxt))
                            {
                                primaryExitOrder.Add(nxt);
                            }
                        }
                        else if (isForkHere && forkId >= 0)
                        {
                            subFork = true;
                        }

                        var nextPath = new int[st.Path.Length + 1];
                        Array.Copy(st.Path, nextPath, st.Path.Length);
                        nextPath[st.Path.Length] = nxt;

                        nextList.Add(new WalkState
                        {
                            NodeId = nxt,
                            PrevNodeId = st.NodeId,
                            PrimaryForkNodeId = forkId,
                            PrimaryBranchExitNodeId = branchExit,
                            HasSubFork = subFork,
                            Path = nextPath,
                        });
                    }
                    if (nextList.Count >= MaxPathsPerStep) break;
                }
                statesByStep[s] = nextList;
            }

            // Build branches with deterministic screen-space left-to-right ordering & non-colliding directional names
            plan.PrimaryForkNodeId = firstForkNodeId;
            plan.HasFork = firstForkNodeId >= 0 && primaryExitOrder.Count > 1;
            var exitToBranchIdx = new Dictionary<int, int>();

            if (plan.HasFork)
            {
                BuildForkBranches(plan, firstForkNodeId, primaryExitOrder, screenProjector, exitToBranchIdx);
            }
            else
            {
                plan.Branches.Add(new MoveBranchInfo
                {
                    BranchIndex = 0,
                    ForkNodeId = -1,
                    FirstStepNodeId = validFirst[0],
                    Label = "主路线",
                    ShortArrow = "→",
                    ColorHex = BranchPaletteHex[0],
                });
            }

            // Build per-dice outcomes
            for (int d = 1; d <= maxDicePoint; d++)
            {
                int eff = ComputeEffectiveSteps(d, extraMovePoint);
                var slot = new MoveDiceSlotPreview
                {
                    DicePoint = d,
                    EffectiveSteps = eff,
                };

                if (statesByStep.TryGetValue(eff, out var states) && states != null)
                {
                    var dedup = new Dictionary<long, MoveRouteOutcome>();
                    for (int i = 0; i < states.Count; i++)
                    {
                        var st = states[i];
                        bool isSharedStem = !plan.HasFork || st.PrimaryForkNodeId < 0;
                        int bIdx = 0;
                        if (!isSharedStem && exitToBranchIdx.TryGetValue(st.PrimaryBranchExitNodeId, out int mapped))
                        {
                            bIdx = mapped;
                        }

                        var outcome = CreateOutcome(d, eff, bIdx, isSharedStem, st, tileInfoResolver);
                        long dedupKey = ((long)(isSharedStem ? -1 : bIdx) << 32) | (uint)st.NodeId;
                        if (!dedup.TryGetValue(dedupKey, out var existing))
                        {
                            dedup[dedupKey] = outcome;
                            slot.Outcomes.Add(outcome);
                        }
                        else
                        {
                            if (st.HasSubFork) existing.HasSubFork = true;
                            if (!existing.PreviousNodeIds.Contains(st.PrevNodeId)) existing.PreviousNodeIds.Add(st.PrevNodeId);
                        }
                    }

                    slot.Outcomes.Sort((a, b) =>
                    {
                        int cmp = a.BranchIndex.CompareTo(b.BranchIndex);
                        return cmp != 0 ? cmp : a.LandingNodeId.CompareTo(b.LandingNodeId);
                    });
                }

                plan.Slots.Add(slot);
            }

            return plan;
        }

        private static List<int> GetForwardExits(Dictionary<int, List<int>> adjacency, int nodeId, int prevNodeId)
        {
            var exits = new List<int>(3);
            if (!adjacency.TryGetValue(nodeId, out var neighbors) || neighbors == null) return exits;
            for (int i = 0; i < neighbors.Count; i++)
            {
                int n = neighbors[i];
                if (n >= 0 && n != nodeId && n != prevNodeId && adjacency.ContainsKey(n) && !exits.Contains(n))
                {
                    exits.Add(n);
                }
            }
            return exits;
        }

        private sealed class BranchCandidate
        {
            internal int ExitNodeId;
            internal int OriginalOrder;
            internal float DirX;
            internal float DirY;
            internal bool HasDir;
            internal string PrimaryLabel;
            internal string ShortArrow;
        }

        private static void BuildForkBranches(
            MoveAssistPlan plan,
            int forkNodeId,
            List<int> exits,
            Func<int, ScreenVec2> screenProjector,
            Dictionary<int, int> exitToBranchIdx)
        {
            var cands = new List<BranchCandidate>(exits.Count);
            ScreenVec2 forkPt = screenProjector != null ? screenProjector(forkNodeId) : new ScreenVec2(0f, 0f, false);

            for (int i = 0; i < exits.Count; i++)
            {
                int exitId = exits[i];
                var bc = new BranchCandidate { ExitNodeId = exitId, OriginalOrder = i };
                if (forkPt.Valid && screenProjector != null)
                {
                    ScreenVec2 exitPt = screenProjector(exitId);
                    if (exitPt.Valid)
                    {
                        float dx = exitPt.X - forkPt.X;
                        float dy = exitPt.Y - forkPt.Y;
                        float len = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (len > 1e-3f)
                        {
                            bc.DirX = dx / len;
                            bc.DirY = dy / len;
                            bc.HasDir = true;
                        }
                    }
                }
                cands.Add(bc);
            }

            // Sort intuitively left-to-right (then top-to-bottom) when screen projection is available
            bool allProjected = true;
            for (int i = 0; i < cands.Count; i++)
            {
                if (!cands[i].HasDir) { allProjected = false; break; }
            }
            if (allProjected)
            {
                cands.Sort((a, b) =>
                {
                    int cx = a.DirX.CompareTo(b.DirX);
                    if (Math.Abs(a.DirX - b.DirX) > 0.08f) return cx;
                    int cy = b.DirY.CompareTo(a.DirY);
                    return cy != 0 ? cy : a.OriginalOrder.CompareTo(b.OriginalOrder);
                });
            }

            // Assign clean primary directional labels
            for (int i = 0; i < cands.Count; i++)
            {
                var c = cands[i];
                if (!c.HasDir)
                {
                    c.PrimaryLabel = "路线" + (i + 1);
                    c.ShortArrow = (i + 1).ToString();
                }
                else if (Math.Abs(c.DirX) >= Math.Abs(c.DirY))
                {
                    c.PrimaryLabel = c.DirX < 0f ? "← 左路" : "→ 右路";
                    c.ShortArrow = c.DirX < 0f ? "←" : "→";
                }
                else
                {
                    c.PrimaryLabel = c.DirY >= 0f ? "↑ 上路" : "↓ 下路";
                    c.ShortArrow = c.DirY >= 0f ? "↑" : "↓";
                }
            }

            // Disambiguate colliding directional labels (e.g., two leftward exits -> ↖ 左上 & ↙ 左下)
            var labelCounts = new Dictionary<string, int>();
            for (int i = 0; i < cands.Count; i++)
            {
                string l = cands[i].PrimaryLabel;
                labelCounts[l] = labelCounts.TryGetValue(l, out int cnt) ? cnt + 1 : 1;
            }
            for (int i = 0; i < cands.Count; i++)
            {
                var c = cands[i];
                if (c.HasDir && labelCounts.TryGetValue(c.PrimaryLabel, out int cnt) && cnt > 1)
                {
                    if (c.DirX < 0f && c.DirY >= 0f) { c.PrimaryLabel = "↖ 左上"; c.ShortArrow = "↖"; }
                    else if (c.DirX < 0f && c.DirY < 0f) { c.PrimaryLabel = "↙ 左下"; c.ShortArrow = "↙"; }
                    else if (c.DirX >= 0f && c.DirY >= 0f) { c.PrimaryLabel = "↗ 右上"; c.ShortArrow = "↗"; }
                    else { c.PrimaryLabel = "↘ 右下"; c.ShortArrow = "↘"; }
                }
            }

            // Final collision guard: append index if still identical
            var used = new Dictionary<string, int>();
            for (int i = 0; i < cands.Count; i++)
            {
                var c = cands[i];
                string baseLbl = c.PrimaryLabel;
                if (used.TryGetValue(baseLbl, out int seen))
                {
                    used[baseLbl] = seen + 1;
                    c.PrimaryLabel = baseLbl + (seen + 1);
                }
                else
                {
                    used[baseLbl] = 1;
                }

                exitToBranchIdx[c.ExitNodeId] = i;
                plan.Branches.Add(new MoveBranchInfo
                {
                    BranchIndex = i,
                    ForkNodeId = forkNodeId,
                    FirstStepNodeId = c.ExitNodeId,
                    Label = c.PrimaryLabel,
                    ShortArrow = c.ShortArrow,
                    ColorHex = GetBranchColorHex(i),
                });
            }
        }

        private static MoveRouteOutcome CreateOutcome(
            int dicePoint,
            int effSteps,
            int branchIndex,
            bool isSharedStem,
            WalkState st,
            Func<int, MoveTileInfo> tileInfoResolver)
        {
            var outcome = new MoveRouteOutcome
            {
                DicePoint = dicePoint,
                EffectiveSteps = effSteps,
                BranchIndex = branchIndex,
                IsSharedStem = isSharedStem,
                HasSubFork = st.HasSubFork,
                LandingNodeId = st.NodeId,
                PathNodeIds = st.Path,
            };
            outcome.PreviousNodeIds.Add(st.PrevNodeId);

            if (tileInfoResolver != null && st.Path != null && st.Path.Length > 1)
            {
                int lastIdx = st.Path.Length - 1;
                for (int k = 1; k < lastIdx; k++)
                {
                    var info = tileInfoResolver(st.Path[k]);
                    if (info.IsNeedStop && !outcome.PassThroughStopNodes.Contains(st.Path[k]))
                    {
                        outcome.PassThroughStopNodes.Add(st.Path[k]);
                    }
                    if (info.HasMonster) outcome.PassThroughMonster = true;
                    if (info.HasOtherPlayer) outcome.PassThroughPlayer = true;
                    if (info.HasHazard) outcome.PassThroughHazard = true;
                }

                var landInfo = tileInfoResolver(st.Path[lastIdx]);
                outcome.LandingHasMonster = landInfo.HasMonster;
                outcome.LandingHasPlayer = landInfo.HasOtherPlayer;
                outcome.LandingHasHazard = landInfo.HasHazard;
            }

            return outcome;
        }
    }
}
