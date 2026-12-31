using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Targeting
{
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
        public bool WardenRevealed;
        public bool Provoked;
        // It does not move for now, however near somebody is.
        public bool Rests;
        // A boss that starts a fight once it is awake. The list of attackers does not know it.
        public bool AwakeBoss;
        // With so many problem students it challenges all of them at the end of its turn, wherever they
        // are. 0: it does nothing like that.
        public int LockdownNeed;
    }

    public enum LandingLockdown { None, Maybe, Sure }

    public sealed class LandingMonsterThreatDetail
    {
        public long MonsterId;
        public int HeroId;
        public string MonsterName = "";
        // Along its shortest way.
        public int Distance;
        // How likely it is to get to this tile, from 0 to 1. Nothing while Unsure.
        public double Chance;
        // Which way it goes cannot be told, so there is no number for it.
        public bool Unsure;
        public bool DirectionInferred;
        // A fork on its way is up to chance.
        public bool ByChance;
        // The least it has to throw for its shortest way.
        public int Need;
        // It always walks this far, or 0 when it throws the die.
        public int FixedSteps;
        // The one that is fought there first. Whether it still comes depends on how that ends.
        public bool FoughtFirst;
    }

    public sealed class LandingThreatResult
    {
        public int LandingNodeId = -1;
        public int TotalStep = -1;
        // That at least one of those comes whose way is known.
        public double Chance;
        // There is somebody among them whose way is not known.
        public bool AnyUnsure;
        public bool TargetUntargetable;
        // The monster on this tile, when a gate would send one to it.
        public string Goal;
        // It is such a gate. Whoever stops there may go on to a monster.
        public bool OnGate;
        // Whether the officer challenges whoever stands there from afar. No way leads out of its reach.
        public LandingLockdown Lockdown;
        // The likeliest first.
        public readonly List<LandingMonsterThreatDetail> Threats = new List<LandingMonsterThreatDetail>();

        // Only a possibility, nothing that could be put into a number.
        public bool OnlyUnsure => AnyUnsure && Chance <= 0.0;
        // There is more to it than what the number says.
        public bool AtLeast => AnyUnsure || Lockdown != LandingLockdown.None;
        public int Percent => LandingThreatMath.Percent(Chance);
    }

    /// <summary>
    /// Pure deterministic counterfactual evaluator for "how likely is it that monsters hit you
    /// if you land on tile L". Zero Unity/GameLogic dependencies so it can be verified
    /// directly in headless unit test runners.
    ///
    /// Reuses <see cref="MonsterTargetPreview.Calculate"/> (calibrated on 43,698 real PVE
    /// server fork decisions) after relocating the moving player to each candidate
    /// final landing tile while keeping all teammates at their live board positions.
    /// </summary>
    public static class LandingThreatMath
    {
        // Monsters throw a die with ten sides, whatever the players have.
        public const int DieSides = MonsterTargetPreview.MaximumDiceBudget;
        // A way of ten and a few steps does not come past more forks than that.
        private const int MostForks = 5;
        public const int CardRows = 5;

        // It fights whoever is in its way, so it only has to get there.
        public static double Reach(int distance, int extraMovePoint)
        {
            if (distance <= 1) return 1.0;
            int enough = DieSides + 1 + extraMovePoint - distance;
            return Math.Max(0, Math.Min(DieSides, enough)) / (double)DieSides;
        }

        // Never "100" or "0" for something that is not certain.
        public static int Percent(double chance)
        {
            if (chance <= 0.0) return 0;
            if (chance >= 1.0 - 1e-9) return 100;
            return Math.Max(1, Math.Min(99, (int)Math.Round(chance * 100.0, MidpointRounding.AwayFromZero)));
        }

        public static LandingThreatResult EvaluateLandingTile(
            IReadOnlyDictionary<int, List<int>> graphEdges,
            IReadOnlyDictionary<int, BranchPriorityEntry> branchPriorities,
            IReadOnlyList<CandidatePlayer> livePlayers,
            long actorPlayerId,
            int landingNodeId,
            IReadOnlyList<LandingMonsterActor> monsters,
            int totalStep = -1)
        {
            var result = new LandingThreatResult
            {
                LandingNodeId = landingNodeId,
                TotalStep = totalStep,
            };

            if (graphEdges == null || graphEdges.Count == 0 || landingNodeId < 0 || !graphEdges.ContainsKey(landingNodeId) || actorPlayerId == 0)
            {
                return result;
            }

            // Build counterfactual hero roster with actor relocated onto landingNodeId.
            var hypotheticalPlayers = new List<CandidatePlayer>(livePlayers != null ? livePlayers.Count + 1 : 1);
            bool foundActor = false;
            bool actorUntargetable = false;
            bool actorHasCrime = false;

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
                        actorUntargetable = cp.IsUntargetable || cp.IsPassedInPeace;
                        actorHasCrime = cp.CrimeNum > 0 || cp.IsProblemStudent;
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
            foreach (LandingMonsterActor monster in monsters)
                if (monster != null && monster.LockdownNeed > 0) result.Lockdown = Lockdown(monster.LockdownNeed, hypotheticalPlayers, actorPlayerId);

            double spared = 1.0;
            for (int m = 0; m < monsters.Count; m++)
            {
                var threat = Judge(monsters[m], graphEdges, branchPriorities, hypotheticalPlayers, actorPlayerId, landingNodeId, actorHasCrime);
                if (threat == null) continue;
                result.Threats.Add(threat);
                // Whoever it has fought on its way is no problem student any more when its turn ends.
                if (monsters[m].LockdownNeed > 0 && result.Lockdown == LandingLockdown.Sure) result.Lockdown = LandingLockdown.Maybe;
                if (threat.Unsure) result.AnyUnsure = true;
                else spared *= 1.0 - threat.Chance;
            }
            result.Chance = 1.0 - spared;

            result.Threats.Sort((a, b) =>
            {
                int order = b.Chance.CompareTo(a.Chance);
                if (order == 0) order = a.Distance.CompareTo(b.Distance);
                return order != 0 ? order : a.MonsterId.CompareTo(b.MonsterId);
            });
            return result;
        }

        // "Lockdown" of the officer (STRSkill 101812). values: the state, how many of them it takes, a
        // share of its HP in thousandths, and how many it takes below that.
        public const int LockdownSkill = 101812;

        public static int LockdownNeed(IReadOnlyList<int> values, int hp, int maxHp)
        {
            if (values == null || values.Count < 4 || maxHp <= 0) return 0;
            return Math.Max(0, hp * 1000L < maxHp * (long)values[2] ? values[3] : values[1]);
        }

        private static LandingLockdown Lockdown(int need, List<CandidatePlayer> players, long actorPlayerId)
        {
            int students = 0;
            bool concerned = false, sure = false;
            foreach (CandidatePlayer player in players)
            {
                if (!player.IsValid || !player.IsAlive || !player.IsStudentForOfficer) continue;
                students++;
                if (player.PlayerId != actorPlayerId) continue;
                concerned = !player.IsUntargetable;
                sure = !player.IsPassedInPeace;
            }
            if (!concerned || students < need) return LandingLockdown.None;
            // Whoever it fights on its way is no problem student any more, and then there is one less.
            return sure && students > need ? LandingLockdown.Sure : LandingLockdown.Maybe;
        }

        // Null when it cannot get there, or does nothing to whoever is there.
        private static LandingMonsterThreatDetail Judge(
            LandingMonsterActor monster,
            IReadOnlyDictionary<int, List<int>> graphEdges,
            IReadOnlyDictionary<int, BranchPriorityEntry> branchPriorities,
            List<CandidatePlayer> players,
            long actorPlayerId,
            int landingNodeId,
            bool actorHasCrime)
        {
            if (monster == null || monster.CurrentNode < 0 || !graphEdges.ContainsKey(monster.CurrentNode) ||
                monster.HasAttackedThisTurn || monster.Rests) return null;

            // Skip passive monsters that never initiate combat and non-threatening pass-through monsters
            // (e.g. coin thieves 1001/1070, Treasure Barrel 1059, unprovoked Guard/Warden/Referee).
            // Pass-by damage hazards (Red Spirit 1008 = 3 steps, Candy Pinata 1040 = 4 steps) remain threats
            // within their fixed step budget.
            if (MonsterTargetPreview.LeavesAlone(monster.HeroId, monster.Provoked)) return null;
            bool unbound = monster.WardenRevealed || monster.Provoked;
            bool harmfulPassBy = monster.HeroId == 1008 || monster.HeroId == 1040;
            if (!monster.AwakeBoss && !harmfulPassBy &&
                !MonsterTargetPreview.Challenges(monster.HeroId, actorHasCrime, unbound)) return null;

            int budget = MonsterTargetPreview.Budget(monster.HeroId, -1, monster.Provoked, monster.ExtraMovePoint);
            if (budget <= 0) return null;
            int fixedSteps = Math.Max(0, MonsterTargetPreview.FixedSteps(monster.HeroId, monster.Provoked));

            var input = new TargetPredictionInput
            {
                MonsterId = monster.MonsterId,
                MonsterHeroId = monster.HeroId,
                WardenRevealed = monster.WardenRevealed,
                Provoked = monster.Provoked,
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
                Players = ApplyTaunt(players, monster.TauntTargetIds),
                SearchRangeKnown = false,
                DefaultRouteKnown = false,
            };

            IReadOnlyList<int> forwardSteps = monster.ForwardSteps;
            bool inferred = monster.DirectionInferred;
            if (forwardSteps == null || forwardSteps.Count == 0)
            {
                // Without a direction it may go any way. That it can get here is still worth knowing.
                if (!graphEdges.TryGetValue(monster.CurrentNode, out var around) || around == null || around.Count == 0) return null;
                forwardSteps = around;
                inferred = !MonsterTargetMath.TurnsFreely(input);
            }

            var preview = MonsterTargetPreview.Calculate(input, forwardSteps, budget, MostForks, monster.HeroId == 1040);
            if (!preview.IsValid || preview.AlreadyAttacked) return null;

            int nearest = int.MaxValue, farthest = 0;
            double share = 0.0, chance = 0.0;
            foreach (var arrival in preview.Arrivals)
            {
                if (arrival.PlayerId != actorPlayerId || arrival.NodeId != landingNodeId) continue;
                nearest = Math.Min(nearest, arrival.Distance);
                farthest = Math.Max(farthest, arrival.Distance);
                share += arrival.Share;
                chance += arrival.Share * (fixedSteps > 0 ? 1.0 : Reach(arrival.Distance, monster.ExtraMovePoint));
            }
            if (nearest == int.MaxValue) return null;

            // Whichever way it takes, it comes here after as many steps. A guessed direction leaves some out.
            bool sameEverywhere = share > .999 && nearest == farthest && !monster.DirectionInferred;
            bool unsure = !sameEverywhere && (inferred || preview.AmbiguousFirstStep || preview.UnreadFork);
            return new LandingMonsterThreatDetail
            {
                MonsterId = monster.MonsterId,
                HeroId = monster.HeroId,
                MonsterName = string.IsNullOrWhiteSpace(monster.Name) ? "怪物" : monster.Name.Trim(),
                Distance = nearest,
                Chance = unsure ? 0.0 : Math.Min(1.0, chance),
                Unsure = unsure,
                DirectionInferred = inferred,
                ByChance = !unsure && !sameEverywhere,
                Need = nearest - monster.ExtraMovePoint,
                FixedSteps = fixedSteps,
            };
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

        public static string Title(LandingThreatResult result)
        {
            string there = result.Goal != null ? "突击后停在它那一格，" : "停在这一格，";
            if (result.Threats.Count == 0 && result.Lockdown != LandingLockdown.None) return there + Called(result) + "被安全官远程挑战";
            if (result.Threats.Count == 0) return there + (result.TargetUntargetable ? "不会被怪物挑战" : "怪物打不到");
            if (result.OnlyUnsure) return there + "可能会被怪物打到";
            if (result.Percent >= 100) return there + "一定会被怪物打到";
            return there + "被打的可能性" + (result.AtLeast ? "至少是 " : "是 ") + result.Percent + "%";
        }

        private static string Called(LandingThreatResult result) => result.Lockdown == LandingLockdown.Sure ? "会" : "可能会";

        // The line about the officer, or nothing.
        public static string FromAfar(LandingThreatResult result, bool self) =>
            result.Lockdown == LandingLockdown.None ? "" : "安全官回合结束时" + Called(result) + "远程挑战" + (self ? "你" : "队友") + "。";

        // self: the reader is the one who is going to stand there, and not a teammate.
        public static string Say(LandingMonsterThreatDetail threat, bool self)
        {
            string whom = self ? "你" : "队友", far = (threat.FoughtFirst ? "没被打倒的话，" : "") + "隔 " + threat.Distance + " 格，";
            if (threat.Unsure) return threat.DirectionInferred ? far + "它朝哪边走还没读到" : far + "它走哪条岔路还不确定";
            if (threat.ByChance) return far + "它在岔路上随机选一边走";
            if (threat.FixedSteps > 0) return far + "它每次固定走 " + threat.FixedSteps + " 格，一定会碰到" + whom;
            if (threat.Distance <= 1) return "就在旁边，一定会经过" + whom;
            if (threat.Need <= 1) return far + "掷出几点都会打到" + whom;
            return far + (threat.Need >= DieSides ? "掷出 " + DieSides + " 点才会打到" : "掷出 " + threat.Need + " 点以上就会打到") + whom;
        }

        // What may still change it. waiting: somebody else moves before the monsters do.
        public static string Remark(LandingThreatResult result, bool waiting)
        {
            int more = result.Threats.Count - CardRows;
            // The challenge from afar is a skill as well, and that one is counted.
            string skills = result.Lockdown != LandingLockdown.None ? "怪物的其他技能" : "怪物的技能";
            string text = (more > 0 ? "另外还有 " + more + " 只。" : "") + skills + "不算在内。";
            if (result.Threats.Count == 0) text = result.TargetUntargetable ? "不能被挑战的状态消失以后，结果会变。" + skills + "不算在内。" : skills + "和新出现的怪物不算在内。";
            if (result.OnGate) text = "这一格是怪物突击门，选了怪物会换到它那一格。" + text;
            return waiting ? text + "后面还有人没走，结果可能会变。" : text;
        }

        // For the page with the settings. name: what the tile is called, if it has a name.
        public static string FormatSummaryOverview(IReadOnlyList<LandingThreatResult> results, Func<int, string> name)
        {
            if (results == null || results.Count == 0) return "现在没有要选的落点。轮到你选方向时，这里会列出每个落点的情况。";
            var text = new StringBuilder(256);
            text.Append("现在有 ").Append(results.Count).Append(" 个落点：");
            int shown = Math.Min(results.Count, 8);
            for (int i = 0; i < shown; i++)
            {
                var result = results[i];
                string called = result.Goal != null ? result.Goal + "那一格" : name?.Invoke(result.LandingNodeId);
                text.Append('\n').Append(string.IsNullOrEmpty(called) ? "落点" : called);
                if (result.TotalStep > 0) text.Append("（").Append(result.TotalStep).Append(" 步）");
                text.Append("：");
                if (result.Threats.Count == 0 && result.Lockdown != LandingLockdown.None) text.Append(Called(result)).Append("被安全官远程挑战");
                else if (result.Threats.Count == 0) text.Append(result.TargetUntargetable ? "不会被打" : "怪物打不到");
                else if (result.OnlyUnsure) text.Append("可能会被打到");
                else text.Append("被打的可能性").Append(result.AtLeast ? "至少 " : " ").Append(result.Percent).Append('%');
                for (int k = 0; k < result.Threats.Count && k < 3; k++)
                    text.Append(k == 0 ? "，" : "、").Append(result.Threats[k].MonsterName);
                if (result.Threats.Count > 3) text.Append("等 ").Append(result.Threats.Count).Append(" 只");
            }
            if (results.Count > shown) text.Append("\n其余 ").Append(results.Count - shown).Append(" 个落点请直接看棋盘。");
            return text.ToString();
        }
    }
}
