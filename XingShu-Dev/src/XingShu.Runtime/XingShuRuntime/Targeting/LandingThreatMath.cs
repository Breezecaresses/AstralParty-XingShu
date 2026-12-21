using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Targeting
{
    public enum LandingThreatSeverity
    {
        Safe = 0,
        PossibleOnly = 1,
        Danger1 = 2,
        Danger2 = 3,
        Critical3Plus = 4
    }

    public sealed class LandingMonsterActor
    {
        public long MonsterId;
        public int HeroId;
        public string Name = "";
        public int CurrentNode = -1;
        public long BossTargetPlayerId;
        public IReadOnlyList<int> ForwardSteps;
        public bool DirectionInferred;
        public IReadOnlyList<long> TauntTargetIds;
        public int ExtraMovePoint;
        public bool HasAttackedThisTurn;
        public bool AttackedOnCurrentFork;
    }

    public sealed class LandingMonsterThreatDetail
    {
        public long MonsterId;
        public string MonsterName = "";
        public int Distance;
        public bool IsConfirmed;
        public bool DirectionInferred;
        public string SpecialAiTag = "";
        public string Note = "";
    }

    public sealed class LandingThreatResult
    {
        public int LandingNodeId = -1;
        public int TotalStep = -1;
        public int ConfirmedCount;
        public int PossibleCount;
        public int TotalPossibleCount => ConfirmedCount + PossibleCount;
        public int StandingMonsterCount;
        public int UnknownDirectionMonsterCount;
        public int MinDistance = -1;
        public bool TargetUntargetable;
        public LandingThreatSeverity Severity;
        public readonly List<LandingMonsterThreatDetail> Threats = new List<LandingMonsterThreatDetail>();
    }

    /// <summary>
    /// Pure deterministic counterfactual evaluator for "how many monsters can hit you
    /// if you land on tile L". Zero Unity/GameLogic dependencies so it can be verified
    /// directly in headless unit test runners.
    ///
    /// Reuses <see cref="MonsterTargetPreview.Calculate"/> (calibrated on 43,698 real PVE
    /// server fork decisions) after relocating the moving player to each candidate
    /// final landing tile while keeping all teammates at their live board positions.
    /// </summary>
    public static class LandingThreatMath
    {
        public const int MinBudgetSteps = 6;
        public const int MaxBudgetSteps = 12;
        public const int DefaultBudgetSteps = MonsterTargetPreview.MaximumDiceBudget;
        private const int MaxEffectiveBudgetSteps = 16;

        public static int ComputeEffectiveMonsterBudget(int baseBudget, int extraMovePoint, bool includeMonsterSpeed)
        {
            int clampedBase = baseBudget < 1 ? 1 : (baseBudget > MaxEffectiveBudgetSteps ? MaxEffectiveBudgetSteps : baseBudget);
            if (!includeMonsterSpeed) return clampedBase;
            int total = clampedBase + extraMovePoint;
            if (total < 1) return 1;
            if (total > MaxEffectiveBudgetSteps) return MaxEffectiveBudgetSteps;
            return total;
        }

        public static LandingThreatSeverity ClassifySeverity(int confirmedCount, int possibleCount)
        {
            if (confirmedCount >= 3) return LandingThreatSeverity.Critical3Plus;
            if (confirmedCount == 2) return LandingThreatSeverity.Danger2;
            if (confirmedCount == 1) return LandingThreatSeverity.Danger1;
            if (possibleCount > 0) return LandingThreatSeverity.PossibleOnly;
            return LandingThreatSeverity.Safe;
        }

        public static LandingThreatResult EvaluateLandingTile(
            IReadOnlyDictionary<int, List<int>> graphEdges,
            IReadOnlyDictionary<int, BranchPriorityEntry> branchPriorities,
            IReadOnlyList<CandidatePlayer> livePlayers,
            long actorPlayerId,
            int landingNodeId,
            IReadOnlyList<LandingMonsterActor> monsters,
            int baseDiceBudget = DefaultBudgetSteps,
            bool includeMonsterSpeed = true,
            int totalStep = -1)
        {
            var result = new LandingThreatResult
            {
                LandingNodeId = landingNodeId,
                TotalStep = totalStep,
                Severity = LandingThreatSeverity.Safe,
            };

            if (graphEdges == null || graphEdges.Count == 0 || landingNodeId < 0 || !graphEdges.ContainsKey(landingNodeId) || actorPlayerId == 0)
            {
                return result;
            }

            // Build counterfactual hero roster with actor relocated onto landingNodeId.
            var hypotheticalPlayers = new List<CandidatePlayer>(livePlayers != null ? livePlayers.Count + 1 : 1);
            bool foundActor = false;
            bool actorUntargetable = false;

            if (livePlayers != null)
            {
                for (int i = 0; i < livePlayers.Count; i++)
                {
                    var cp = livePlayers[i];
                    if (cp.PlayerId == actorPlayerId)
                    {
                        foundActor = true;
                        cp.NodeId = landingNodeId;
                        cp.IsAlive = true;
                        cp.IsValid = true;
                        actorUntargetable = cp.IsUntargetable;
                    }
                    hypotheticalPlayers.Add(cp);
                }
            }

            if (!foundActor)
            {
                hypotheticalPlayers.Add(new CandidatePlayer(actorPlayerId, landingNodeId, 0f, false, 0, true, true, true));
            }

            result.TargetUntargetable = actorUntargetable;

            if (monsters == null || monsters.Count == 0)
            {
                return result;
            }

            for (int m = 0; m < monsters.Count; m++)
            {
                var monster = monsters[m];
                if (monster == null || monster.CurrentNode < 0 || !graphEdges.ContainsKey(monster.CurrentNode))
                {
                    continue;
                }

                if (monster.CurrentNode == landingNodeId)
                {
                    result.StandingMonsterCount++;
                }

                if (monster.HasAttackedThisTurn)
                {
                    continue;
                }

                if (monster.ForwardSteps == null || monster.ForwardSteps.Count == 0)
                {
                    result.UnknownDirectionMonsterCount++;
                    continue;
                }

                var playersForMonster = ApplyTaunt(hypotheticalPlayers, monster.TauntTargetIds);
                var input = new TargetPredictionInput
                {
                    MonsterId = monster.MonsterId,
                    MonsterHeroId = monster.HeroId,
                    BossTargetPlayerId = monster.BossTargetPlayerId,
                    CurrentNode = monster.CurrentNode,
                    MonsterNodeKnown = true,
                    PostMoveNode = monster.CurrentNode,
                    PostMoveNodeKnown = false,
                    HasAttackedKnown = monster.HasAttackedThisTurn,
                    HasAttackedThisTurn = monster.HasAttackedThisTurn,
                    AttackedOnCurrentFork = monster.AttackedOnCurrentFork,
                    GraphKnown = true,
                    GraphEdges = graphEdges,
                    BranchPriorities = branchPriorities,
                    PlayersKnown = true,
                    Players = playersForMonster,
                    SearchRangeKnown = false,
                    DefaultRouteKnown = false,
                };

                int budget = ComputeEffectiveMonsterBudget(baseDiceBudget, monster.ExtraMovePoint, includeMonsterSpeed);
                var preview = MonsterTargetPreview.Calculate(input, monster.ForwardSteps, budget);
                if (!preview.IsValid || preview.AlreadyAttacked || preview.Candidates.Count == 0)
                {
                    continue;
                }

                int hitDist = int.MaxValue;
                bool hitsActor = false;
                for (int c = 0; c < preview.Candidates.Count; c++)
                {
                    var cand = preview.Candidates[c];
                    if (cand.TargetPlayerId == actorPlayerId && cand.TargetNodeId == landingNodeId)
                    {
                        hitsActor = true;
                        if (cand.Distance < hitDist) hitDist = cand.Distance;
                    }
                }

                if (!hitsActor)
                {
                    continue;
                }

                bool confirmed = !monster.DirectionInferred && preview.HasSingleTargetGroup;
                if (confirmed) result.ConfirmedCount++;
                else result.PossibleCount++;

                if (result.MinDistance < 0 || hitDist < result.MinDistance)
                {
                    result.MinDistance = hitDist;
                }

                string note;
                if (monster.DirectionInferred)
                {
                    note = "方向推估";
                }
                else if (confirmed)
                {
                    note = string.IsNullOrEmpty(preview.SpecialAiTag)
                        ? "必追"
                        : ("必追·" + preview.SpecialAiTag);
                }
                else if (preview.HasRandomNoFrontFork || preview.HasSameTargetMultiExitTie)
                {
                    note = "分叉随机";
                }
                else
                {
                    note = "分叉候选";
                }

                result.Threats.Add(new LandingMonsterThreatDetail
                {
                    MonsterId = monster.MonsterId,
                    MonsterName = string.IsNullOrEmpty(monster.Name) ? ("怪物#" + monster.MonsterId) : monster.Name,
                    Distance = hitDist,
                    IsConfirmed = confirmed,
                    DirectionInferred = monster.DirectionInferred,
                    SpecialAiTag = preview.SpecialAiTag ?? "",
                    Note = note,
                });
            }

            result.Threats.Sort((a, b) =>
            {
                int cCmp = b.IsConfirmed.CompareTo(a.IsConfirmed);
                if (cCmp != 0) return cCmp;
                int dCmp = a.Distance.CompareTo(b.Distance);
                if (dCmp != 0) return dCmp;
                return a.MonsterId.CompareTo(b.MonsterId);
            });

            result.Severity = ClassifySeverity(result.ConfirmedCount, result.PossibleCount);
            return result;
        }

        private static List<CandidatePlayer> ApplyTaunt(List<CandidatePlayer> basePlayers, IReadOnlyList<long> tauntTargetIds)
        {
            if (tauntTargetIds == null || tauntTargetIds.Count == 0)
            {
                return basePlayers;
            }

            var set = new HashSet<long>();
            for (int i = 0; i < tauntTargetIds.Count; i++)
            {
                if (tauntTargetIds[i] > 0) set.Add(tauntTargetIds[i]);
            }
            if (set.Count == 0) return basePlayers;

            var copy = new List<CandidatePlayer>(basePlayers.Count);
            for (int i = 0; i < basePlayers.Count; i++)
            {
                var cp = basePlayers[i];
                if (set.Contains(cp.PlayerId)) cp.IsTauntingMonster = true;
                copy.Add(cp);
            }
            return copy;
        }

        public static string FormatBadgeText(LandingThreatResult result, bool showDistance, bool compact = false)
        {
            if (result == null) return "0怪";

            if (result.TargetUntargetable && result.TotalPossibleCount == 0)
            {
                return result.StandingMonsterCount > 0 ? "免战·踩怪" : "免战·0怪";
            }

            string countPart;
            if (result.TotalPossibleCount == 0)
            {
                countPart = compact ? "0怪" : "0怪 安全";
            }
            else if (result.PossibleCount == 0)
            {
                countPart = result.ConfirmedCount + "怪可打";
                if (compact) countPart = result.ConfirmedCount + "怪";
            }
            else
            {
                countPart = result.ConfirmedCount + "~" + result.TotalPossibleCount + "怪";
            }

            var sb = new StringBuilder(32);
            sb.Append(countPart);

            if (showDistance && result.TotalPossibleCount > 0 && result.MinDistance > 0)
            {
                sb.Append(" · ").Append(result.MinDistance).Append("格");
            }

            if (result.StandingMonsterCount > 0)
            {
                sb.Append(" · 踩怪");
            }

            return sb.ToString();
        }

        public static string FormatHoverDetailText(LandingThreatResult result, string tileName = null)
        {
            if (result == null) return "";
            var sb = new StringBuilder(160);
            sb.Append("落点 #").Append(result.LandingNodeId);
            if (!string.IsNullOrEmpty(tileName)) sb.Append(' ').Append(tileName);
            if (result.TotalStep > 0) sb.Append("（").Append(result.TotalStep).Append("步）");

            if (result.TargetUntargetable)
            {
                sb.Append("\n当前处于隐匿/免战状态，怪物无法主动锁定");
            }
            else if (result.TotalPossibleCount == 0)
            {
                sb.Append("\n安全：推演步程内无怪物能打到你");
            }
            else
            {
                sb.Append('\n');
                if (result.PossibleCount == 0)
                {
                    sb.Append("共 ").Append(result.ConfirmedCount).Append(" 只怪可打到你：");
                }
                else
                {
                    sb.Append("预计 ").Append(result.ConfirmedCount).Append("~").Append(result.TotalPossibleCount).Append(" 只怪可打到你：");
                }

                int shown = Math.Min(result.Threats.Count, 5);
                for (int i = 0; i < shown; i++)
                {
                    var t = result.Threats[i];
                    sb.Append("\n• ").Append(t.MonsterName)
                      .Append("  ").Append(t.Distance).Append("格（").Append(t.Note).Append("）");
                }
                if (result.Threats.Count > shown)
                {
                    sb.Append("\n… 另有 ").Append(result.Threats.Count - shown).Append(" 只怪");
                }
            }

            if (result.StandingMonsterCount > 0)
            {
                sb.Append("\n提示：该落点格上当前已有 ").Append(result.StandingMonsterCount).Append(" 只怪停留");
            }
            if (result.UnknownDirectionMonsterCount > 0)
            {
                sb.Append("\n注：有 ").Append(result.UnknownDirectionMonsterCount).Append(" 只怪方向暂未同步");
            }
            return sb.ToString();
        }

        public static string FormatSummaryOverview(IReadOnlyList<LandingThreatResult> results, string sourceLabel, int baseBudget, bool includeSpeed)
        {
            var sb = new StringBuilder(256);
            sb.Append("推演步程：最大 ").Append(baseBudget).Append(" 格");
            if (includeSpeed) sb.Append("（已含怪物移速增减益）");
            if (!string.IsNullOrEmpty(sourceLabel)) sb.Append("  ·  来源：").Append(sourceLabel);

            if (results == null || results.Count == 0)
            {
                sb.Append("\n当前未处于玩家寻路阶段（投骰选择路线或遥控骰子选点时自动标注各最终落点）。");
                return sb.ToString();
            }

            sb.Append("\n当前共有 ").Append(results.Count).Append(" 个最终寻路落点：");
            int shown = Math.Min(results.Count, 8);
            for (int i = 0; i < shown; i++)
            {
                var r = results[i];
                sb.Append("\n• 格 #").Append(r.LandingNodeId);
                if (r.TotalStep > 0) sb.Append("（").Append(r.TotalStep).Append("步）");
                sb.Append("：").Append(FormatBadgeText(r, showDistance: true, compact: false));
                if (r.Threats.Count > 0)
                {
                    sb.Append(" [");
                    int ms = Math.Min(r.Threats.Count, 3);
                    for (int k = 0; k < ms; k++)
                    {
                        if (k > 0) sb.Append("、");
                        sb.Append(r.Threats[k].MonsterName).Append('(').Append(r.Threats[k].Distance).Append("格)");
                    }
                    if (r.Threats.Count > ms) sb.Append("等");
                    sb.Append(']');
                }
            }
            if (results.Count > shown)
            {
                sb.Append("\n… 其余 ").Append(results.Count - shown).Append(" 个落点已在棋盘标注");
            }
            return sb.ToString();
        }
    }
}
