using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Step-by-step directional preview using the empirically verified server fork-selection rules
    /// (backtested on 43,698 real PVE server fork decisions across 11 scenes).
    /// </summary>
    public sealed class MonsterTargetPreview
    {
        public const int MaximumDiceBudget = 10;
        private const int MostSteps = 24;
        private const int MaxRandomForkSplits = 2;

        public bool IsValid;
        public bool AlreadyAttacked;
        public bool ResumedOnForkAfterBattle;
        public bool AmbiguousFirstStep;
        public bool TiedTargets;
        public bool SomeRoutesHaveNoTarget;
        public bool HasRandomNoFrontFork;
        public bool HasSameTargetMultiExitTie;
        public int TargetTileCount;
        public string SpecialAiTag = "";
        public MonsterTargetPrediction? SteeringTargetBeyondBudget;
        public readonly List<MonsterTargetPrediction> SteeringCandidates = new List<MonsterTargetPrediction>();
        public bool SteeringUncertain;
        public bool DifferentDistances;
        private bool _missingDirection;

        // Once the dice have landed, use the actual budget (including zero). Before that it may get as
        // far as the highest throw takes it, with what speeds it up or slows it down.
        internal static int Budget(int hero, int remaining, bool provoked = true, int extraMovePoint = 0)
        {
            int always = FixedSteps(hero, provoked);
            if (always == 0) return 0;
            if (remaining >= 0) return Math.Min(remaining, 64);
            if (always > 0) return always;
            return Math.Max(1, Math.Min(MostSteps, MaximumDiceBudget + extraMovePoint));
        }

        // It always walks this far, 0 when it stays where it is, or -1 when it throws the die.
        // STRSkill 100811 / 104011 specify the final movement, not an ATK bonus.
        internal static int FixedSteps(int hero, bool provoked)
        {
            if (hero == 1059) return 0; // 宝藏桶
            if (hero == 1008) return 3;
            if (hero == 1040) return 4;
            if (hero == 1061) return provoked ? 6 : 2; // STRSkill 106111, before and after it joins in.
            return -1;
        }

        internal static bool PassesPlayers(int hero)
        {
            return hero == 1001 || hero == 1008 || hero == 1040 || hero == 1070;
        }

        // Only use a challenge reticle for known attackers (STRMonster, 3.3.0).
        // Never infer that a new monster attacks merely because it can counter.
        // unbound: the warden after the reveal, the guard and the referee after they were provoked.
        internal static bool Challenges(int hero, bool hasCrime, bool unbound)
        {
            if (hero == 1067 || hero == 1068) return hasCrime || unbound;
            if (hero == 1061) return unbound;
            switch (hero)
            {
                case 1002: case 1003: case 1005: case 1006: case 1007: case 1009:
                case 1011: case 1013: case 1015: case 1018: case 1019:
                case 1020: case 1021: case 1022: case 1023: case 1024:
                case 1025: case 1026: case 1027: case 1028: case 1029:
                case 1030: case 1031: case 1034: case 1035: case 1036:
                case 1037: case 1038: case 1039: case 1041: case 1043:
                case 1044: case 1045: case 1046: case 1047: case 1048:
                case 1049: case 1052: case 1053: case 1055: case 1056: case 1057: case 1062:
                case 1063: case 1064: case 1065: case 1066: case 1069:
                case 1071: case 1072: case 1073: case 1074: case 1075:
                case 1076: case 1077: case 1078:
                case 3001: case 3002: case 3003: case 3004: case 3005: case 3006: case 3051:
                    return true;
                default: return false;
            }
        }

        // They never start a fight, whoever is in their way (STRMonster, 3.3.0). Those that do harm
        // in passing are not among them. The referee joins in once somebody has challenged it.
        internal static bool LeavesAlone(int hero, bool provoked)
        {
            return hero == 1010 || hero == 1014 || hero == 1016 || hero == 1017 || hero == 1032 ||
                hero == 1033 || hero == 1042 || hero == 1054 || hero == 1058 || hero == 1061 && !provoked;
        }
        public readonly List<MonsterTargetPrediction> Candidates = new List<MonsterTargetPrediction>();
        public readonly List<ForkDecisionSummary> ForkDecisions = new List<ForkDecisionSummary>();

        // Every way on which it meets somebody, with how likely it is to take that way. Candidates only
        // keep the shortest one for each player.
        internal struct Arrival
        {
            internal long PlayerId;
            internal int NodeId, Distance;
            internal double Share;
        }

        internal readonly List<Arrival> Arrivals = new List<Arrival>();
        // It came to a fork where nothing tells which way it takes, not even that it is up to chance.
        internal bool UnreadFork;

        // Route alternatives do not necessarily mean different attack targets.
        // If every legal first step reaches the same tile, all occupants are one
        // confirmed target group even though the exact route remains uncertain.
        public bool HasUncertainTarget => TargetTileCount > 1 || SomeRoutesHaveNoTarget;
        public bool HasSingleTargetGroup => Candidates.Count > 0 && TargetTileCount == 1 && !SomeRoutesHaveNoTarget;

        private sealed class WalkBranch
        {
            public int PrevNode;
            public int CurrNode;
            public int Dist;
            public int RandomSplits;
            public double Share;
            public bool UsedSlotTie;
            public bool UsedRandomTie;
            public bool UsedDefaultPriority;
            public bool SawSteering;
            public List<int> Path;
        }

        public static MonsterTargetPreview Calculate(TargetPredictionInput input, IReadOnlyList<int> firstSteps, int totalBudget = MaximumDiceBudget,
            int mostRandomSplits = MaxRandomForkSplits, bool goesOn = false)
        {
            var preview = new MonsterTargetPreview();
            if (totalBudget <= 0) return preview;
            // A confirmed move remains usable while the game hides its arrows.
            if (input.MoveSegment != null && input.MoveCursor >= 0 && input.MoveCursor < input.MoveSegment.Count)
                firstSteps = new[] { input.MoveSegment[input.MoveCursor] };
            bool hasAttacked = input.HasAttackedKnown && input.HasAttackedThisTurn;
            if (hasAttacked && (firstSteps == null || firstSteps.Count == 0))
            {
                preview.IsValid = true;
                preview.AlreadyAttacked = true;
                return preview;
            }

            if (!input.GraphKnown || input.GraphEdges == null || !input.MonsterNodeKnown ||
                !input.PlayersKnown || input.Players == null)
            {
                return preview;
            }

            List<int> adjacent;
            if (!input.GraphEdges.TryGetValue(input.CurrentNode, out adjacent) || adjacent == null) return preview;

            if (firstSteps == null) return preview;
            var validSteps = new List<int>();
            for (int i = 0; i < firstSteps.Count; i++)
            {
                int step = firstSteps[i];
                if (step >= 0 && adjacent.Contains(step) && input.GraphEdges.ContainsKey(step) && !validSteps.Contains(step))
                {
                    validSteps.Add(step);
                }
            }
            if (validSteps.Count == 0) return preview;

            preview.IsValid = true;
            preview.AlreadyAttacked = hasAttacked;
            preview.ResumedOnForkAfterBattle = hasAttacked && input.AttackedOnCurrentFork;

            string specialTag;
            bool allowUTurn;
            var eligiblePlayers = MonsterTargetMath.FilterEligibleTargets(input, out specialTag, out allowUTurn);
            preview.SpecialAiTag = specialTag;

            // Step 0 (standing on a fork at turn start OR resuming immediately after battle on that fork):
            // Empirically verified 4,311/4,324 = 99.70% (turn start) and 48/48 = 100.0% (on-fork post-battle):
            // server ALWAYS takes Red > Yellow > Green default exit without running pursuit!
            // Exception: Taunt (allowUTurn) overrides toward the taunting player if standing on a fork.
            bool onlyAtForks = allowUTurn && MonsterTargetMath.TurnsOnlyAtForks(input, eligiblePlayers);
            List<int> chase = null;
            // Nobody has recorded yet which of the two rules the officer follows when it starts on a
            // fork, so both ways stay open. Whoever stands right there gives it no direction.
            if (onlyAtForks && input.MoveSegment == null && adjacent.Count > 2 && eligiblePlayers.Exists(p => p.NodeId != input.CurrentNode))
                chase = MonsterTargetMath.ResolveMidMoveForkDecision(
                    input.GraphEdges, input.BranchPriorities, input.CurrentNode, -1, eligiblePlayers, true).ChosenExits;
            if (validSteps.Count > 1 && (!allowUTurn || onlyAtForks) && input.BranchPriorities != null)
            {
                BranchPriorityEntry forkEntry;
                if (input.BranchPriorities.TryGetValue(input.CurrentNode, out forkEntry))
                {
                    int bestPrio = 999;
                    int bestStep = -1;
                    bool complete = true;
                    for (int i = 0; i < validSteps.Count; i++)
                    {
                        int prio = forkEntry.GetPriority(validSteps[i]);
                        if (prio >= 999) complete = false;
                        if (prio < bestPrio) { bestPrio = prio; bestStep = validSteps[i]; }
                    }
                    if (complete && bestStep >= 0)
                    {
                        preview.ForkDecisions.Add(new ForkDecisionSummary
                        {
                            ForkNodeId = input.CurrentNode,
                            FromNodeId = -1,
                            ChosenExitNodeId = bestStep,
                            ChosenColor = forkEntry.GetColor(bestStep),
                            TargetPlayerId = 0,
                            TargetDistance = -1,
                            IsTurnStartDefault = !preview.ResumedOnForkAfterBattle,
                            IsOnForkPostBattleDefault = preview.ResumedOnForkAfterBattle,
                            Note = preview.ResumedOnForkAfterBattle
                                ? "本格战后起步：红>黄>绿默认出口"
                                : "回合初站在分叉口：红>黄>绿默认出口"
                        });
                        validSteps = new List<int> { bestStep };
                    }
                }
            }
            else if (validSteps.Count > 1 && allowUTurn && !onlyAtForks && eligiblePlayers.Count > 0)
            {
                var tauntFork = MonsterTargetMath.ResolveMidMoveForkDecision(
                    input.GraphEdges, input.BranchPriorities, input.CurrentNode, -1, eligiblePlayers, true);
                var filtered = new List<int>();
                for (int i = 0; i < tauntFork.ChosenExits.Count; i++)
                {
                    if (validSteps.Contains(tauntFork.ChosenExits[i])) filtered.Add(tauntFork.ChosenExits[i]);
                }
                if (filtered.Count > 0) validSteps = filtered;
            }
            for (int i = 0; chase != null && i < chase.Count; i++)
                if (!validSteps.Contains(chase[i])) validSteps.Add(chase[i]);

            preview.AmbiguousFirstStep = validSteps.Count > 1;

            // Index whoever stops it by tile for O(1) encounter checks along the walk
            var inTheWay = MonsterTargetMath.FilterPlayersInTheWay(input, eligiblePlayers);
            var aimsByNode = IndexByTile(inTheWay);
            // It still steers to somebody it will only walk past, so the forks keep them.
            var stopsIt = PassesPlayers(input.MonsterHeroId) ? inTheWay : MonsterTargetMath.WithoutPassedInPeace(inTheWay);
            var playersByNode = ReferenceEquals(stopsIt, inTheWay) ? aimsByNode : IndexByTile(stopsIt);

            var targets = new Dictionary<long, MonsterTargetPrediction>();
            var recordedForks = new HashSet<long>();
            var queue = new List<WalkBranch>();

            for (int i = 0; i < validSteps.Count; i++)
            {
                int step = validSteps[i];
                queue.Add(new WalkBranch
                {
                    PrevNode = input.CurrentNode,
                    CurrNode = step,
                    Dist = 1,
                    RandomSplits = 0,
                    Share = 1.0 / validSteps.Count,
                    UsedDefaultPriority = preview.ForkDecisions.Count > 0,
                    Path = new List<int> { input.CurrentNode, step }
                });
            }

            int head = 0;
            while (head < queue.Count)
            {
                var branch = queue[head++];

                // 1. Encounter check: landing on an eligible target stops this branch immediately
                // (all living eligible occupants on that tile form one target group).
                List<CandidatePlayer> occupants;
                if (playersByNode.TryGetValue(branch.CurrNode, out occupants) && occupants.Count > 0)
                {
                    PredictionReason reason;
                    PredictionConfidence conf;
                    if (!string.IsNullOrEmpty(specialTag))
                    {
                        reason = PredictionReason.SpecialTargetLock;
                        conf = branch.UsedRandomTie ? PredictionConfidence.Low : PredictionConfidence.High;
                    }
                    else if (branch.UsedRandomTie)
                    {
                        reason = PredictionReason.Unresolved;
                        conf = PredictionConfidence.Low;
                    }
                    else if (branch.UsedSlotTie)
                    {
                        reason = PredictionReason.SlotTieBreak;
                        conf = PredictionConfidence.High;
                    }
                    else if (branch.UsedDefaultPriority)
                    {
                        reason = PredictionReason.BranchPriorityTieBreak;
                        conf = PredictionConfidence.High;
                    }
                    else
                    {
                        reason = PredictionReason.NearestTarget;
                        conf = PredictionConfidence.High;
                    }

                    for (int i = 0; i < occupants.Count; i++)
                    {
                        var occ = occupants[i];
                        var pred = new MonsterTargetPrediction
                        {
                            MonsterId = input.MonsterId,
                            TargetPlayerId = occ.PlayerId,
                            TargetNodeId = occ.NodeId,
                            CurrentNodeId = input.CurrentNode,
                            PostMoveNodeId = branch.Path.Count > 1 ? branch.Path[1] : branch.CurrNode,
                            Distance = branch.Dist,
                            Path = new List<int>(branch.Path),
                            Reason = reason,
                            Confidence = conf
                        };
                        // When a goesOn monster revisits the same tile within one walk, count this branch once.
                        bool revisited = false;
                        if (goesOn && branch.Path.Count > 1)
                        {
                            for (int pi = 1; pi < branch.Path.Count - 1; pi++)
                            {
                                if (branch.Path[pi] == occ.NodeId)
                                {
                                    revisited = true;
                                    break;
                                }
                            }
                        }
                        if (!revisited)
                        {
                            preview.Arrivals.Add(new Arrival
                            {
                                PlayerId = occ.PlayerId,
                                NodeId = occ.NodeId,
                                Distance = branch.Dist,
                                Share = branch.Share
                            });
                        }
                        MonsterTargetPrediction existing;
                        bool known = targets.TryGetValue(occ.PlayerId, out existing);
                        if (known && pred.Distance != existing.Distance) preview.DifferentDistances = true;
                        if (!known || pred.Distance < existing.Distance)
                        {
                            targets[occ.PlayerId] = pred;
                        }
                    }
                    // goesOn: it hurts whoever it passes, and still walks all of its steps.
                    if (!goesOn) continue;
                }

                // 2. Dice budget exhausted without hitting a target
                if (branch.Dist >= totalBudget)
                {
                    preview.SomeRoutesHaveNoTarget = true;
                    if (!branch.SawSteering) preview._missingDirection = true;
                    continue;
                }

                // 3. Determine legal forward exits from CurrNode
                List<int> nextNeighbors;
                if (!input.GraphEdges.TryGetValue(branch.CurrNode, out nextNeighbors) || nextNeighbors == null)
                {
                    preview.SomeRoutesHaveNoTarget = true;
                    if (!branch.SawSteering) preview._missingDirection = true;
                    continue;
                }

                int moveIndex = input.MoveCursor + branch.Dist;
                // On a plain road it goes on as it has decided before. To look around on every tile
                // would take a search through the whole map each time.
                bool decided = input.MoveSegment != null ? moveIndex > input.MoveSegment.Count : branch.Dist > 1;
                var legalNext = new List<int>();
                for (int i = 0; i < nextNeighbors.Count; i++)
                {
                    int nxt = nextNeighbors[i];
                    if (nxt < 0 || nxt == branch.CurrNode) continue;
                    if (nxt == branch.PrevNode && (!allowUTurn || decided && nextNeighbors.Count == 2 || onlyAtForks && nextNeighbors.Count <= 2)) continue;
                    if (!input.GraphEdges.ContainsKey(nxt)) continue;
                    if (!legalNext.Contains(nxt)) legalNext.Add(nxt);
                }

                if (input.MoveSegment != null && moveIndex >= 0 && moveIndex < input.MoveSegment.Count)
                {
                    int chosen = input.MoveSegment[moveIndex];
                    legalNext.Clear();
                    if (chosen >= 0 && nextNeighbors.Contains(chosen) && input.GraphEdges.ContainsKey(chosen))
                        legalNext.Add(chosen);
                }

                if (legalNext.Count == 0)
                {
                    preview.SomeRoutesHaveNoTarget = true;
                    if (!branch.SawSteering) preview._missingDirection = true;
                    continue;
                }

                // Corridor: single legal exit
                if (legalNext.Count == 1)
                {
                    int nxt = legalNext[0];
                    var nextPath = new List<int>(branch.Path) { nxt };
                    queue.Add(new WalkBranch
                    {
                        PrevNode = branch.CurrNode,
                        CurrNode = nxt,
                        Dist = branch.Dist + 1,
                        RandomSplits = branch.RandomSplits,
                        Share = branch.Share,
                        UsedSlotTie = branch.UsedSlotTie,
                        UsedRandomTie = branch.UsedRandomTie,
                        UsedDefaultPriority = branch.UsedDefaultPriority,
                        SawSteering = branch.SawSteering,
                        Path = nextPath
                    });
                    continue;
                }

                // Mid-move fork (2+ legal forward exits): invoke empirically verified server rule!
                var forkDecision = MonsterTargetMath.ResolveMidMoveForkDecision(
                    input.GraphEdges,
                    input.BranchPriorities,
                    branch.CurrNode,
                    branch.PrevNode,
                    eligiblePlayers,
                    allowUTurn);

                long forkKey = ((long)(uint)branch.CurrNode << 32) | (uint)branch.PrevNode;
                if (recordedForks.Add(forkKey) && forkDecision.ChosenExits.Count > 0)
                {
                    preview.ForkDecisions.Add(new ForkDecisionSummary
                    {
                        ForkNodeId = branch.CurrNode,
                        FromNodeId = branch.PrevNode,
                        ChosenExitNodeId = forkDecision.ChosenExits[0],
                        ChosenColor = forkDecision.PrimaryExitColor,
                        TargetPlayerId = forkDecision.TargetPlayerId,
                        TargetDistance = forkDecision.TargetDistance,
                        IsSlotTieBreak = forkDecision.IsSlotTieBreak,
                        IsSameTargetRandomTie = forkDecision.IsSameTargetRandomTie,
                        IsAllBehindRandom = forkDecision.IsAllBehindRandom,
                        Note = forkDecision.Note
                    });
                }

                // A fork can steer toward someone beyond the current movement budget.
                // Keep all such groups; a single chosen exit does not prove a unique target.
                if (forkDecision.TargetPlayerId > 0 && forkDecision.TargetDistance > 0 &&
                    branch.Dist + forkDecision.TargetDistance > totalBudget &&
                    forkDecision.ChosenExits.Count > 0)
                {
                    var direction = new MonsterTargetPrediction
                    {
                        MonsterId = input.MonsterId,
                        TargetPlayerId = forkDecision.TargetPlayerId,
                        TargetNodeId = forkDecision.TargetNodeId,
                        CurrentNodeId = input.CurrentNode,
                        PostMoveNodeId = branch.Path.Count > 1 ? branch.Path[1] : branch.CurrNode,
                        Distance = branch.Dist + forkDecision.TargetDistance,
                        Path = new List<int>(branch.Path) { forkDecision.ChosenExits[0] },
                        Reason = !string.IsNullOrEmpty(specialTag)
                            ? PredictionReason.SpecialTargetLock
                            : (forkDecision.IsSlotTieBreak ? PredictionReason.SlotTieBreak : PredictionReason.NearestTarget),
                        Confidence = forkDecision.IsSameTargetRandomTie ? PredictionConfidence.Low : PredictionConfidence.Medium,
                        Details = forkDecision.Note
                    };
                    branch.SawSteering = true;
                    foreach (int tile in forkDecision.TargetTiles)
                    {
                        List<CandidatePlayer> group;
                        if (!aimsByNode.TryGetValue(tile, out group)) continue;
                        direction.TargetNodeId = tile;
                        foreach (var player in group)
                        {
                            direction.TargetPlayerId = player.PlayerId;
                            preview.AddSteering(direction);
                        }
                    }
                }

                if (forkDecision.IsSameTargetRandomTie) preview.HasSameTargetMultiExitTie = true;
                if (forkDecision.IsUnresolvedTie) preview.UnreadFork = true;
                if (forkDecision.IsAllBehindRandom) preview.HasRandomNoFrontFork = true;

                bool multiSplit = forkDecision.ChosenExits.Count > 1;
                if (multiSplit && branch.RandomSplits >= mostRandomSplits)
                {
                    // Unexplored branches must never become a certain threat or exact under-reported chance.
                    preview.SomeRoutesHaveNoTarget = true;
                    preview.SteeringUncertain = true;
                    preview.UnreadFork = true;
                    int primary = forkDecision.ChosenExits[0];
                    var nextPath = new List<int>(branch.Path) { primary };
                    queue.Add(new WalkBranch
                    {
                        PrevNode = branch.CurrNode,
                        CurrNode = primary,
                        Dist = branch.Dist + 1,
                        RandomSplits = branch.RandomSplits,
                        Share = branch.Share / forkDecision.ChosenExits.Count,
                        UsedSlotTie = branch.UsedSlotTie || forkDecision.IsSlotTieBreak,
                        UsedRandomTie = true,
                        UsedDefaultPriority = branch.UsedDefaultPriority,
                        SawSteering = branch.SawSteering,
                        Path = nextPath
                    });
                    continue;
                }

                for (int i = 0; i < forkDecision.ChosenExits.Count; i++)
                {
                    int nxt = forkDecision.ChosenExits[i];
                    var nextPath = new List<int>(branch.Path) { nxt };
                    queue.Add(new WalkBranch
                    {
                        PrevNode = branch.CurrNode,
                        CurrNode = nxt,
                        Dist = branch.Dist + 1,
                        RandomSplits = branch.RandomSplits + (multiSplit ? 1 : 0),
                        Share = branch.Share / forkDecision.ChosenExits.Count,
                        UsedSlotTie = branch.UsedSlotTie || forkDecision.IsSlotTieBreak,
                        UsedRandomTie = branch.UsedRandomTie || multiSplit || forkDecision.IsUnresolvedTie,
                        UsedDefaultPriority = branch.UsedDefaultPriority,
                        SawSteering = branch.SawSteering,
                        Path = nextPath
                    });
                }
            }

            preview.Candidates.AddRange(targets.Values);
            if (preview.SteeringCandidates.Count > 0)
            {
                preview.SteeringUncertain |= preview._missingDirection || preview.HasRandomNoFrontFork;
                if (!preview.SteeringUncertain && preview.SteeringCandidates.Count == 1)
                    preview.SteeringTargetBeyondBudget = preview.SteeringCandidates[0];
            }

            var tiles = new HashSet<int>();
            for (int i = 0; i < preview.Candidates.Count; i++)
            {
                tiles.Add(preview.Candidates[i].TargetNodeId);
            }
            preview.TargetTileCount = tiles.Count;
            if (tiles.Count > 1)
            {
                preview.TiedTargets = true;
                for (int i = 0; i < preview.Candidates.Count; i++)
                {
                    var c = preview.Candidates[i];
                    c.Confidence = PredictionConfidence.Unresolved;
                    preview.Candidates[i] = c;
                }
            }
            // If all explored branches hit the same target group, SomeRoutesHaveNoTarget is false unless
            // at least one branch truly reached nothing while another reached a target.
            if (preview.Candidates.Count == 0)
            {
                preview.SomeRoutesHaveNoTarget = false;
            }

            // Display ordering is stable only; it does not break target-selection ties.
            preview.Candidates.Sort((a, b) => a.TargetPlayerId.CompareTo(b.TargetPlayerId));
            return preview;
        }

        private static Dictionary<int, List<CandidatePlayer>> IndexByTile(List<CandidatePlayer> players)
        {
            var byNode = new Dictionary<int, List<CandidatePlayer>>();
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p.PlayerId == 0) continue;
                List<CandidatePlayer> bucket;
                if (!byNode.TryGetValue(p.NodeId, out bucket))
                {
                    byNode[p.NodeId] = bucket = new List<CandidatePlayer>();
                }
                bucket.Add(p);
            }
            return byNode;
        }

        private void AddSteering(MonsterTargetPrediction direction)
        {
            foreach (var existing in SteeringCandidates)
            {
                if (existing.TargetNodeId != direction.TargetNodeId) SteeringUncertain = true;
                if (existing.TargetPlayerId != direction.TargetPlayerId) continue;
                if (existing.Distance != direction.Distance) DifferentDistances = true;
                return;
            }
            SteeringCandidates.Add(direction);
        }
    }
}
