using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

namespace XingShu.Tests
{
    internal static class Program
    {
        private static int _passedCount = 0;
        private static int _totalCount = 0;

        private static void AssertCheck(string name, bool condition, string details)
        {
            _totalCount++;
            if (condition)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("  [PASS] " + name);
                Console.ResetColor();
                _passedCount++;
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  [FAIL] " + name + " - " + details);
                Console.ResetColor();
            }
        }

        public static int Main(string[] args)
        {
            Console.WriteLine("==================================================");
            Console.WriteLine("MonsterTargetMath + Directional Maximum Dice Preview");
            Console.WriteLine("==================================================");

            // --- Case 1: 直线单目标（唯一最短距离） ---
            var c1Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 2 } },
                    { 2, new List<int> { 3 } },
                    { 3, new List<int> { 4 } }
                },
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 3, 10f, 0, true, true)
                }
            };
            var r1 = MonsterTargetMath.Predict(c1Input);
            bool c1Ok = r1.TargetPlayerId == 1001L && r1.Distance == 2 && r1.Reason == PredictionReason.NearestTarget && r1.Confidence == PredictionConfidence.High;
            AssertCheck("Case 1: 直线单目标（唯一最短距离）", c1Ok, string.Format("Target={0}, Dist={1}, Reason={2}", r1.TargetPlayerId, r1.Distance, r1.Reason));

            // --- Case 2: 距离并列，FrontMost 决胜 ---
            var c2Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 2, 4 } },
                    { 2, new List<int> { 3 } },
                    { 4, new List<int> { 5 } }
                },
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 3, 50f, 1, true, true), // P1 progress 50
                    new CandidatePlayer(1002L, 5, 20f, 0, true, true)  // P2 progress 20
                }
            };
            var r2 = MonsterTargetMath.Predict(c2Input);
            bool c2Ok = r2.TargetPlayerId == 1001L && r2.Distance == 2 && r2.Reason == PredictionReason.FrontMostTieBreak && r2.Confidence == PredictionConfidence.Medium;
            AssertCheck("Case 2: 距离并列，FrontMost 决胜", c2Ok, string.Format("Target={0}, Dist={1}, Reason={2}", r2.TargetPlayerId, r2.Distance, r2.Reason));

            // --- Case 3: 距离并列，FrontMost 仍并列，同路径无分叉，Slot 决胜 ---
            var c3Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 3, 30f, 0, true, true), // Slot 0
                    new CandidatePlayer(1002L, 3, 30f, 1, true, true)  // Slot 1
                }
            };
            var r3 = MonsterTargetMath.Predict(c3Input);
            bool c3Ok = r3.TargetPlayerId == 1001L && r3.Distance == 2 && r3.Reason == PredictionReason.SlotTieBreak && r3.Confidence == PredictionConfidence.Medium;
            AssertCheck("Case 3: 距离并列，FrontMost 仍并列，Slot 决胜", c3Ok, string.Format("Target={0}, Reason={1}", r3.TargetPlayerId, r3.Reason));

            // --- Case 4: 分叉路口 RED 优先 ---
            var c4Branches = new Dictionary<int, BranchPriorityEntry>
            {
                { 1, new BranchPriorityEntry(10, 20, 0) } // 10=RED, 20=BLUE
            };
            var c4Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 10, 20 } },
                    { 10, new List<int> { 11 } },
                    { 20, new List<int> { 21 } }
                },
                BranchPriorities = c4Branches,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 11, 25f, 1, true, true), // P1 on RED, slot 1
                    new CandidatePlayer(1002L, 21, 25f, 0, true, true)  // P2 on BLUE, slot 0
                }
            };
            var r4 = MonsterTargetMath.Predict(c4Input);
            bool c4Ok = r4.TargetPlayerId == 1001L && r4.Distance == 2 && r4.Reason == PredictionReason.BranchPriorityTieBreak && r4.Confidence == PredictionConfidence.Low;
            AssertCheck("Case 4: 分叉路口 RED 优先", c4Ok, string.Format("Target={0}, Reason={1}", r4.TargetPlayerId, r4.Reason));

            // --- Case 5: 分叉路口 BLUE 优先（RED 不通/无目标） ---
            var c5Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 10, 20 } },
                    { 10, new List<int>() }, // dead end
                    { 20, new List<int> { 21 } }
                },
                BranchPriorities = c4Branches,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1002L, 21, 25f, 0, true, true) // Only P2 on BLUE
                }
            };
            var r5 = MonsterTargetMath.Predict(c5Input);
            bool c5Ok = r5.TargetPlayerId == 1002L && r5.Distance == 2 && r5.Reason == PredictionReason.NearestTarget && r5.Confidence == PredictionConfidence.High;
            AssertCheck("Case 5: 分叉路口 BLUE 优先（RED 不通/无目标）", c5Ok, string.Format("Target={0}, Reason={1}", r5.TargetPlayerId, r5.Reason));

            // --- Case 6: 分叉路口 GREEN 优先（RED/BLUE 不通/无目标） ---
            var c6Branches = new Dictionary<int, BranchPriorityEntry>
            {
                { 1, new BranchPriorityEntry(10, 20, 30) } // 10=RED, 20=BLUE, 30=GREEN
            };
            var c6Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 10, 20, 30 } },
                    { 10, new List<int>() },
                    { 20, new List<int>() },
                    { 30, new List<int> { 31 } }
                },
                BranchPriorities = c6Branches,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1003L, 31, 25f, 0, true, true) // Only P3 on GREEN
                }
            };
            var r6 = MonsterTargetMath.Predict(c6Input);
            bool c6Ok = r6.TargetPlayerId == 1003L && r6.Distance == 2 && r6.Reason == PredictionReason.NearestTarget && r6.Confidence == PredictionConfidence.High;
            AssertCheck("Case 6: 分叉路口 GREEN 优先（RED/BLUE 不通/无目标）", c6Ok, string.Format("Target={0}, Reason={1}", r6.TargetPlayerId, r6.Reason));

            // --- Case 7: 超出 SearchRange，Fallback 到 DefaultRouteNoTarget ---
            var c7Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = true,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 2 } },
                    { 2, new List<int> { 3 } },
                    { 3, new List<int> { 4 } },
                    { 4, new List<int> { 5 } },
                    { 5, new List<int> { 6 } }
                },
                DefaultRoute = new List<int> { 1, 2, 3 },
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1005L, 6, 60f, 0, true, true) // distance 5 > SearchRange 3
                }
            };
            var r7 = MonsterTargetMath.Predict(c7Input);
            bool c7Ok = r7.TargetPlayerId == 0L && r7.Reason == PredictionReason.DefaultRouteNoTarget && r7.Confidence == PredictionConfidence.High;
            AssertCheck("Case 7: 超出 SearchRange，Fallback 到 DefaultRouteNoTarget", c7Ok, string.Format("Target={0}, Reason={1}", r7.TargetPlayerId, r7.Reason));

            // --- Case 8: HasAttackedThisTurn == true，Fallback 到 DefaultRouteAlreadyAttacked ---
            var c8Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = true, // Monster already attacked
                DefaultRouteKnown = true,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                DefaultRoute = new List<int> { 1, 2 },
                Players = c1Input.Players
            };
            var r8 = MonsterTargetMath.Predict(c8Input);
            bool c8Ok = r8.TargetPlayerId == 0L && r8.Reason == PredictionReason.DefaultRouteAlreadyAttacked && r8.Confidence == PredictionConfidence.High;
            AssertCheck("Case 8: HasAttackedThisTurn == true，Fallback 到 DefaultRouteAlreadyAttacked", c8Ok, string.Format("Target={0}, Reason={1}", r8.TargetPlayerId, r8.Reason));

            // --- Case 9: SearchRange 未知或未决，返回 Unresolved ---
            var c9Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = false, // Unknown
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r9 = MonsterTargetMath.Predict(c9Input);
            bool c9Ok = r9.TargetPlayerId == 0L && r9.Reason == PredictionReason.Unresolved && r9.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 9: SearchRange 未知或未决，返回 Unresolved", c9Ok, string.Format("Target={0}, Reason={1}", r9.TargetPlayerId, r9.Reason));

            // --- Case 10: 环形拓扑无死循环，正确找到目标 ---
            var c10Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 5,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                DefaultRouteKnown = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 2 } },
                    { 2, new List<int> { 3 } },
                    { 3, new List<int> { 1, 4 } }, // 3 -> 1 cycle, 3 -> 4 path to target
                    { 4, new List<int>() }
                },
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1004L, 4, 10f, 0, true, true)
                }
            };
            var r10 = MonsterTargetMath.Predict(c10Input);
            string c10PathStr = string.Join("->", r10.Path != null ? r10.Path.ConvertAll(i => i.ToString()).ToArray() : new string[0]);
            bool c10Ok = r10.TargetPlayerId == 1004L && r10.Distance == 3 && c10PathStr == "1->2->3->4" && r10.Reason == PredictionReason.NearestTarget;
            AssertCheck("Case 10: 环形拓扑无死循环，正确找到目标", c10Ok, string.Format("Target={0}, Dist={1}, Path={2}", r10.TargetPlayerId, r10.Distance, c10PathStr));

            // --- Case 11: SearchRange Unknown -> Unresolved ---
            var c11Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 0,
                SearchRangeKnown = false, // Unknown
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r11 = MonsterTargetMath.Predict(c11Input);
            bool c11Ok = r11.TargetPlayerId == 0L && r11.Reason == PredictionReason.Unresolved && r11.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 11: SearchRange Unknown -> Unresolved", c11Ok, string.Format("Reason={0}, Confidence={1}", r11.Reason, r11.Confidence));

            // --- Case 12: HasAttacked Unknown -> Unresolved ---
            var c12Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = false, // Unknown
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r12 = MonsterTargetMath.Predict(c12Input);
            bool c12Ok = r12.TargetPlayerId == 0L && r12.Reason == PredictionReason.Unresolved && r12.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 12: HasAttacked Unknown -> Unresolved", c12Ok, string.Format("Reason={0}, Confidence={1}", r12.Reason, r12.Confidence));

            // --- Case 13: PostMoveNode Unknown -> Unresolved ---
            var c13Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 0,
                PostMoveNodeKnown = false, // Unknown
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r13 = MonsterTargetMath.Predict(c13Input);
            bool c13Ok = r13.TargetPlayerId == 0L && r13.Reason == PredictionReason.Unresolved && r13.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 13: PostMoveNode Unknown -> Unresolved", c13Ok, string.Format("Reason={0}, Confidence={1}", r13.Reason, r13.Confidence));

            // --- Case 14: Branch Mapping Missing (不同分支路径但无 BranchPriorityEntry -> 严禁使用 SlotTieBreak，必须 Unresolved) ---
            var c14Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 10, 20 } },
                    { 10, new List<int> { 11 } },
                    { 20, new List<int> { 21 } }
                },
                BranchPriorities = null, // Missing mapping!
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 11, 25f, 1, true, true), // P1 on branch 10, slot 1
                    new CandidatePlayer(1002L, 21, 25f, 0, true, true)  // P2 on branch 20, slot 0
                }
            };
            var r14 = MonsterTargetMath.Predict(c14Input);
            bool c14Ok = r14.TargetPlayerId == 0L && r14.Reason == PredictionReason.Unresolved && r14.Confidence == PredictionConfidence.Unresolved && r14.Reason != PredictionReason.SlotTieBreak;
            AssertCheck("Case 14: Branch Mapping Missing -> Unresolved (严禁 SlotTieBreak)", c14Ok, string.Format("Target={0}, Reason={1}, Confidence={2}", r14.TargetPlayerId, r14.Reason, r14.Confidence));

            // --- Case 15: Branch Mapping Known 且全平局 -> 允许 SlotTieBreak ---
            var c15Branches = new Dictionary<int, BranchPriorityEntry>
            {
                { 1, new BranchPriorityEntry(10, 20, 0) } // Node 1 mapped: 10=RED(0), 20=BLUE(1)
            };
            var c15Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = new Dictionary<int, List<int>>
                {
                    { 1, new List<int> { 10, 20 } },
                    { 10, new List<int> { 11 } },
                    { 20, new List<int> { 21 } }
                },
                BranchPriorities = c15Branches,
                Players = new List<CandidatePlayer>
                {
                    // 两位玩家均在 RED 分支终点 11（已知且分支得分全为 0 平局）
                    new CandidatePlayer(1001L, 11, 25f, 1, true, true), // Slot 1
                    new CandidatePlayer(1002L, 11, 25f, 0, true, true)  // Slot 0
                }
            };
            var r15 = MonsterTargetMath.Predict(c15Input);
            bool c15Ok = r15.TargetPlayerId == 1002L && r15.Reason == PredictionReason.SlotTieBreak && r15.Confidence == PredictionConfidence.Medium;
            AssertCheck("Case 15: Branch Mapping Known 且全平局 -> 允许 SlotTieBreak", c15Ok, string.Format("Target={0}, Reason={1}, Confidence={2}", r15.TargetPlayerId, r15.Reason, r15.Confidence));

            // --- Case 16: Known HasAttacked = false -> 正常流程 ---
            var c16Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true, // Known
                HasAttackedThisTurn = false, // Not attacked
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r16 = MonsterTargetMath.Predict(c16Input);
            bool c16Ok = r16.TargetPlayerId == 1001L && r16.Distance == 2 && r16.Reason == PredictionReason.NearestTarget && r16.Confidence == PredictionConfidence.High;
            AssertCheck("Case 16: Known HasAttacked = false -> 正常流程", c16Ok, string.Format("Target={0}, Dist={1}, Reason={2}", r16.TargetPlayerId, r16.Distance, r16.Reason));

            // --- Case 17: GraphKnown = false 但 GraphEdges 有数据 -> Unresolved ---
            var c17Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = false, // False!
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r17 = MonsterTargetMath.Predict(c17Input);
            bool c17Ok = r17.TargetPlayerId == 0L && r17.Reason == PredictionReason.Unresolved && r17.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 17: GraphKnown = false 但 GraphEdges 有数据 -> Unresolved", c17Ok, string.Format("Reason={0}, Confidence={1}", r17.Reason, r17.Confidence));

            // --- Case 18: MonsterNodeKnown = false -> Unresolved ---
            var c18Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = false, // False!
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r18 = MonsterTargetMath.Predict(c18Input);
            bool c18Ok = r18.TargetPlayerId == 0L && r18.Reason == PredictionReason.Unresolved && r18.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 18: MonsterNodeKnown = false -> Unresolved", c18Ok, string.Format("Reason={0}, Confidence={1}", r18.Reason, r18.Confidence));

            // --- Case 19: PlayersKnown = false 且 Players 为空 -> Unresolved (严禁误判为 DefaultRouteNoTarget) ---
            var c19Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = false, // False!
                GraphEdges = c1Input.GraphEdges,
                DefaultRouteKnown = true,
                DefaultRoute = new List<int> { 1, 2 },
                Players = new List<CandidatePlayer>() // Empty list
            };
            var r19 = MonsterTargetMath.Predict(c19Input);
            bool c19Ok = r19.TargetPlayerId == 0L && r19.Reason == PredictionReason.Unresolved && r19.Confidence == PredictionConfidence.Unresolved && r19.Reason != PredictionReason.DefaultRouteNoTarget;
            AssertCheck("Case 19: PlayersKnown = false 且 Players empty -> Unresolved (严禁 DefaultRouteNoTarget)", c19Ok, string.Format("Reason={0}, Confidence={1}", r19.Reason, r19.Confidence));

            // --- Case 20: PlayersKnown = true 且已知没有有效玩家 -> DefaultRouteNoTarget ---
            var c20Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true, // Known!
                DefaultRouteKnown = true,
                DefaultRoute = new List<int> { 1, 2 },
                GraphEdges = c1Input.GraphEdges,
                Players = new List<CandidatePlayer>() // Empty known list
            };
            var r20 = MonsterTargetMath.Predict(c20Input);
            bool c20Ok = r20.TargetPlayerId == 0L && r20.Reason == PredictionReason.DefaultRouteNoTarget && r20.Confidence == PredictionConfidence.High;
            AssertCheck("Case 20: PlayersKnown = true 且已知没有有效玩家 -> DefaultRouteNoTarget", c20Ok, string.Format("Reason={0}, Confidence={1}", r20.Reason, r20.Confidence));

            // --- Case 21: 距离并列，一个候选 RouteProgressKnown = false -> Unresolved (前级证据缺失严禁跳级) ---
            var c21Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c2Input.GraphEdges,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 3, 50f, true, 1, true, true, true), // Known progress
                    new CandidatePlayer(1002L, 5, 20f, false, 0, true, true, true)  // RouteProgressKnown = false!
                }
            };
            var r21 = MonsterTargetMath.Predict(c21Input);
            bool c21Ok = r21.TargetPlayerId == 0L && r21.Reason == PredictionReason.Unresolved && r21.Confidence == PredictionConfidence.Unresolved;
            AssertCheck("Case 21: 距离并列，候选 RouteProgressKnown = false -> Unresolved", c21Ok, string.Format("Reason={0}, Confidence={1}", r21.Reason, r21.Confidence));

            // --- Case 22: 需要 SlotTieBreak，一个候选 SlotKnown = false -> Unresolved (严禁数组 index fallback) ---
            var c22Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = new List<CandidatePlayer>
                {
                    new CandidatePlayer(1001L, 3, 30f, true, 0, true, true, true),  // SlotKnown = true
                    new CandidatePlayer(1002L, 3, 30f, true, -1, false, true, true) // SlotKnown = false!
                }
            };
            var r22 = MonsterTargetMath.Predict(c22Input);
            bool c22Ok = r22.TargetPlayerId == 0L && r22.Reason == PredictionReason.Unresolved && r22.Confidence == PredictionConfidence.Unresolved && r22.Reason != PredictionReason.SlotTieBreak;
            AssertCheck("Case 22: 需要 SlotTieBreak，候选 SlotKnown = false -> Unresolved", c22Ok, string.Format("Reason={0}, Confidence={1}", r22.Reason, r22.Confidence));

            // --- Case 23: HasAttackedKnown = true 且 HasAttackedThisTurn = true，即使 SearchRangeKnown = false 也返回 DefaultRouteAlreadyAttacked ---
            var c23Input = new TargetPredictionInput
            {
                MonsterId = 1L,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 0,
                SearchRangeKnown = false, // SearchRange is unknown!
                HasAttackedKnown = true,
                HasAttackedThisTurn = true, // Monster already attacked!
                DefaultRouteKnown = true,
                DefaultRoute = new List<int> { 1, 2 },
                GraphKnown = false,
                PlayersKnown = false,
                GraphEdges = null,
                Players = null
            };
            var r23 = MonsterTargetMath.Predict(c23Input);
            bool c23Ok = r23.TargetPlayerId == 0L && r23.Reason == PredictionReason.DefaultRouteAlreadyAttacked && r23.Confidence == PredictionConfidence.High;
            AssertCheck("Case 23: HasAttacked=True + SearchRange=Unknown -> DefaultRouteAlreadyAttacked", c23Ok, string.Format("Reason={0}, Confidence={1}", r23.Reason, r23.Confidence));

            // --- Case 24: long MonsterId roundtrip (> Int32.MaxValue) 验证无截断 ---
            long largeMonsterId = 5000000000L; // > Int32.MaxValue (2147483647)
            var c24Input = new TargetPredictionInput
            {
                MonsterId = largeMonsterId,
                CurrentNode = 1,
                MonsterNodeKnown = true,
                PostMoveNode = 1,
                PostMoveNodeKnown = true,
                SearchRange = 3,
                SearchRangeKnown = true,
                HasAttackedKnown = true,
                HasAttackedThisTurn = false,
                GraphKnown = true,
                PlayersKnown = true,
                GraphEdges = c1Input.GraphEdges,
                Players = c1Input.Players
            };
            var r24 = MonsterTargetMath.Predict(c24Input);
            bool c24Ok = r24.MonsterId == largeMonsterId && r24.TargetPlayerId == 1001L;
            AssertCheck("Case 24: long MonsterId roundtrip (> Int32.MaxValue) 验证无截断", c24Ok, string.Format("MonsterId={0}", r24.MonsterId));

            RunMaximumDicePreviewTests();
            RunDirectionTests();

            Console.WriteLine("==================================================");
            Console.WriteLine(string.Format("Results: {0} / {1} Passed", _passedCount, _totalCount));
            Console.WriteLine("==================================================");

            return _passedCount == _totalCount ? 0 : 1;
        }

        private static void RunDirectionTests()
        {
            var graph = new Dictionary<int, List<int>>();
            for (int node = 1; node <= 12; node++)
            {
                graph[node] = new List<int>();
                if (node > 1) graph[node].Add(node - 1);
                if (node < 12) graph[node].Add(node + 1);
            }
            var input = new TargetPredictionInput
            {
                MonsterId = 7, CurrentNode = 3, MonsterNodeKnown = true,
                GraphKnown = true, PlayersKnown = true, GraphEdges = graph,
                Players = new[] { new CandidatePlayer(10, 1, 0, false, 0, true, true, true) }
            };
            var behind = MonsterTargetPreview.Calculate(input, new[] { 4 });
            AssertCheck("Case 34: 前向箭头不索敌身后玩家", behind.IsValid && behind.Candidates.Count == 0, "search reversed after the mandatory first move");
            input.Players = new[] { new CandidatePlayer(10, 5, 0, false, 0, true, true, true) };
            var ahead = MonsterTargetPreview.Calculate(input, new[] { 4 });
            AssertCheck("Case 35: 双向邻接仍能沿箭头找到前方目标", ahead.Candidates.Count == 1 && ahead.Candidates[0].Distance == 2, "forward target lost");
            var reversed = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 36: 箭头反向后不沿旧方向找玩家", reversed.IsValid && reversed.Candidates.Count == 0, "old facing was retained");
            input.Players = new[] { new CandidatePlayer(10, 3, 0, false, 0, true, true, true) };
            var originalTile = MonsterTargetPreview.Calculate(input, new[] { 4 });
            AssertCheck("Case 37: 先行一格后不掉头攻击原格玩家", originalTile.IsValid && originalTile.Candidates.Count == 0, "post-move search returned to the original tile");

            // A genuine forward loop can approach a previously visited tile from
            // another edge. Node-only visitation would incorrectly prune this route.
            input.CurrentNode = 9;
            input.GraphEdges = new Dictionary<int, List<int>>
            {
                { 9, new List<int> { 1, 10 } }, { 10, new List<int> { 9 } },
                { 1, new List<int> { 9, 2, 3 } }, { 2, new List<int> { 1, 3 } },
                { 3, new List<int> { 2, 1 } }
            };
            input.Players = new[] { new CandidatePlayer(10, 10, 0, false, 0, true, true, true) };
            var loop = MonsterTargetPreview.Calculate(input, new[] { 1 });
            AssertCheck("Case 38: 环路允许沿前向绕行，不能把掉头当捷径", loop.Candidates.Count == 1 && loop.Candidates[0].Distance == 6, "route state collapsed or illegal reverse shortcut used");
            input.CurrentNode = 1;
            input.GraphEdges = graph;
            input.Players = new[] { new CandidatePlayer(10, 11, 0, false, 0, true, true, true) };
            var ten = MonsterTargetPreview.Calculate(input, new[] { 2 });
            input.Players = new[] { new CandidatePlayer(10, 12, 0, false, 0, true, true, true) };
            var eleven = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 39: 有来向的双向地图仍严格限制10格", ten.Candidates.Count == 1 && ten.Candidates[0].Distance == 10 && eleven.Candidates.Count == 0, "directional range boundary incorrect");
            input.Players = new[] { new CandidatePlayer(10, 2, 0, false, 0, true, true, true) };
            var one = MonsterTargetPreview.Calculate(input, new[] { 2 }, 1);
            AssertCheck("Case 40: 前向首格目标不需要额外一步", one.Candidates.Count == 1 && one.Candidates[0].Distance == 1, "first step target lost");
            input.CurrentNode = 3;
            input.PostMoveNode = 4;
            input.PostMoveNodeKnown = input.SearchRangeKnown = input.HasAttackedKnown = true;
            input.SearchRange = 9;
            input.Players = new[] { new CandidatePlayer(10, 1, 0, false, 0, true, true, true) };
            var prediction = MonsterTargetMath.Predict(input);
            AssertCheck("Case 41: 单目标预测同样排除首步之后的回头路", prediction.TargetPlayerId == 0 && prediction.Reason == PredictionReason.DefaultRouteNoTarget, "single-target engine reversed direction");
        }

        private static void RunMaximumDicePreviewTests()
        {
            var graph = new Dictionary<int, List<int>>();
            for (int node = 1; node <= 12; node++) graph[node] = node < 12 ? new List<int> { node + 1 } : new List<int>();
            var input = new TargetPredictionInput
            {
                MonsterId = 5000000000L, CurrentNode = 1, MonsterNodeKnown = true,
                GraphKnown = true, PlayersKnown = true, GraphEdges = graph,
                Players = new List<CandidatePlayer> { new CandidatePlayer(9000000000L, 11, 0f, false, 0, true, true, true) }
            };
            var edge = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 25: 最大10格含先行1格，边界目标可达", edge.IsValid && edge.Candidates.Count == 1 && edge.Candidates[0].Distance == 10 && edge.Candidates[0].Path.Count == 11, "10-step boundary failed");

            input.Players = new[] { new CandidatePlayer(1001L, 12, 0f, false, 0, true, true, true) };
            var outside = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 26: 第11格不误报为10格内", outside.IsValid && outside.Candidates.Count == 0, "budget off by one");

            var fork = new Dictionary<int, List<int>>
            {
                { 1, new List<int> { 2, 3 } }, { 2, new List<int> { 4 } },
                { 3, new List<int> { 5 } }, { 4, new List<int>() }, { 5, new List<int>() }
            };
            input.GraphEdges = fork;
            input.Players = new[]
            {
                new CandidatePlayer(1001L, 4, 0f, false, 0, true, true, true),
                new CandidatePlayer(1002L, 5, 0f, false, 1, true, true, true)
            };
            var branches = MonsterTargetPreview.Calculate(input, new[] { 2, 3 });
            AssertCheck("Case 27: 未映射岔路保留不同目标", branches.IsValid && branches.AmbiguousFirstStep && branches.Candidates.Count == 2, "fork was guessed");

            input.GraphEdges = new Dictionary<int, List<int>> { { 1, new List<int> { 2 } }, { 2, new List<int> { 4, 5 } }, { 4, new List<int>() }, { 5, new List<int>() } };
            var slotBrokenTie = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 28a: 同距离异玩家按1~4号位顺位决胜（全量录像实测）", !slotBrokenTie.TiedTargets && slotBrokenTie.Candidates.Count == 1 && slotBrokenTie.Candidates[0].TargetPlayerId == 1001L && slotBrokenTie.Candidates[0].Reason == PredictionReason.SlotTieBreak, "slot tie-break did not select Slot 0");

            input.Players = new[] { new CandidatePlayer(1001L, 4, 0f, false, -1, false, true, true), new CandidatePlayer(1002L, 5, 0f, false, -1, false, true, true) };
            var tied = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 28b: 同距离且顺位与分支映射均未知，保留双方", tied.TiedTargets && tied.Candidates.Count == 2 && tied.Candidates.TrueForAll(p => p.Confidence == PredictionConfidence.Unresolved), "tie collapsed");

            input.Players = new[] { new CandidatePlayer(1001L, 4, 0f, false, 0, true, false, true), new CandidatePlayer(1002L, 5, 0f, false, 1, true, true, true) };
            var dead = MonsterTargetPreview.Calculate(input, new[] { 2 });
            AssertCheck("Case 29: 死亡玩家不参与索敌", dead.Candidates.Count == 1 && dead.Candidates[0].TargetPlayerId == 1002L, "dead target included");

            input.HasAttackedKnown = input.HasAttackedThisTurn = true;
            var attacked = MonsterTargetPreview.Calculate(input, null);
            AssertCheck("Case 30: 本回合已攻击时停止追击推演", attacked.IsValid && attacked.AlreadyAttacked && attacked.Candidates.Count == 0, "attack state ignored");
            input.HasAttackedKnown = input.HasAttackedThisTurn = false;
            var invalid = MonsterTargetPreview.Calculate(input, new[] { 99 });
            AssertCheck("Case 31: 非邻接或缺失首步不当作当前格", !invalid.IsValid && invalid.Candidates.Count == 0, "invalid first step accepted");

            input.GraphEdges = fork;
            input.Players = new[] { new CandidatePlayer(1001L, 4, 0f, false, 0, true, true, true) };
            var partial = MonsterTargetPreview.Calculate(input, new[] { 2, 3, 2 });
            AssertCheck("Case 32: 部分岔路无目标时保留不确定性", partial.AmbiguousFirstStep && partial.SomeRoutesHaveNoTarget && partial.Candidates.Count == 1 && partial.HasUncertainTarget && !partial.HasSingleTargetGroup, "partial fork uncertainty lost");

            input.Players = new[] { new CandidatePlayer(1001L, 2, 0f, false, 0, true, true, true) };
            var firstStep = MonsterTargetPreview.Calculate(input, new[] { 2 }, 1);
            AssertCheck("Case 33: 首步即到目标且无剩余步数", firstStep.IsValid && firstStep.Candidates.Count == 1 && firstStep.Candidates[0].Distance == 1, "zero remaining budget failed");

            // Occupants are one attack group; a farther tile never becomes a second attack.
            input.GraphEdges = new Dictionary<int, List<int>> { { 0, new List<int> { 1 } }, { 1, new List<int> { 0, 2 } }, { 2, new List<int> { 1, 3 } }, { 3, new List<int> { 2 } } };
            input.CurrentNode = 0;
            for (int count = 2; count <= 4; count++)
            {
                var players = new List<CandidatePlayer>();
                for (int i = 0; i < count; i++) players.Add(new CandidatePlayer(1001L + i, 1, 0f, false, i, true, true, true));
                players.Add(new CandidatePlayer(9999L, 2, 0f, false, 3, true, true, true)); input.Players = players;
                var group = MonsterTargetPreview.Calculate(input, new[] { 1 });
                AssertCheck("同格全体 " + count + "人仅为一个目标格", group.Candidates.Count == count && group.TargetTileCount == 1 && !group.TiedTargets && group.Candidates.TrueForAll(p => p.TargetNodeId == 1), "occupants split or farther tile selected");
            }
            input.CurrentNode = 1;
            input.Players = new[] { new CandidatePlayer(1001L, 0, 0, false, 0, true, true, true) };
            var zero = MonsterTargetPreview.Calculate(input, new[] { 0 });
            AssertCheck("编号0的地块可作为出口和目标格", zero.Candidates.Count == 1 && zero.Candidates[0].Distance == 1, "node zero rejected");
            input.CurrentNode = 0;
            input.GraphEdges = new Dictionary<int, List<int>> { {0,new List<int>{1}}, {1,new List<int>{0,2,3}}, {2,new List<int>{1,4}}, {3,new List<int>{1,5}}, {4,new List<int>{2}}, {5,new List<int>{3}} };
            input.BranchPriorities = new Dictionary<int, BranchPriorityEntry> { {1,new BranchPriorityEntry(2,3,0)} };
            input.Players = new[] { new CandidatePlayer(1001L,4,0,false,0,true,true,true), new CandidatePlayer(1002L,5,0,false,1,true,true,true) };
            var red = MonsterTargetPreview.Calculate(input,new[]{1});
            AssertCheck("同距岔路红优先于蓝", red.Candidates.Count == 1 && red.Candidates[0].TargetPlayerId == 1001 && !red.TiedTargets, "priority ignored");
            input.Players = new[] { new CandidatePlayer(1001L,4,0,false,0,true,true,true), new CandidatePlayer(1002L,3,0,false,1,true,true,true) };
            var near = MonsterTargetPreview.Calculate(input,new[]{1});
            AssertCheck("最近格优先于更远红色路线", near.Candidates.Count == 1 && near.Candidates[0].TargetPlayerId == 1002, "colour overrode distance");
            input.BranchPriorities = new Dictionary<int,BranchPriorityEntry> { {1,new BranchPriorityEntry(0,3,2)} };
            input.Players = new[] { new CandidatePlayer(1001L,2,0,false,0,true,true,true),new CandidatePlayer(1002L,3,0,false,1,true,true,true) };
            var slotBeatsBranch = MonsterTargetPreview.Calculate(input,new[]{1});
            AssertCheck("同距异玩家顺位优先于分支颜色（Slot 0胜黄路Slot 1）", slotBeatsBranch.Candidates.Count == 1 && slotBeatsBranch.Candidates[0].TargetPlayerId == 1001, "slot did not beat branch color");
            input.Players = new[] { new CandidatePlayer(1001L,2,0,false,-1,false,true,true),new CandidatePlayer(1002L,3,0,false,-1,false,true,true) };
            var yellowOverGreen = MonsterTargetPreview.Calculate(input,new[]{1});
            AssertCheck("红色为来路时不掉头，顺位未知时黄优先于绿", yellowOverGreen.Candidates.Count == 1 && yellowOverGreen.Candidates[0].TargetPlayerId == 1002, "incoming red used or yellow lost to green");
            var priorities = new Dictionary<int,BranchPriorityEntry> { {1,new BranchPriorityEntry(2,3,4)}, {2,new BranchPriorityEntry(5,6,7)} };
            AssertCheck("嵌套岔路比较真正分叉处", MonsterTargetMath.ComparePaths(new[]{0,1,2,5},new[]{0,1,2,6},priorities)<0 && MonsterTargetMath.ComparePaths(new[]{0,1,2,7},new[]{0,1,3,8},priorities)<0, "nested route priorities flattened");

            input.CurrentNode = 0;
            input.BranchPriorities = null;
            input.GraphEdges = new Dictionary<int,List<int>> {
                {0,new List<int>{1,2}}, {1,new List<int>{0,3}}, {2,new List<int>{0,3}},
                {3,new List<int>{1,2,4}}, {4,new List<int>{3,5}}, {5,new List<int>{4}}
            };
            input.Players = new[] {
                new CandidatePlayer(1001L,3,0,false,0,true,true,true),
                new CandidatePlayer(1003L,3,0,false,2,true,true,true),
                new CandidatePlayer(1002L,4,0,false,1,true,true,true)
            };
            var mergedGroup = MonsterTargetPreview.Calculate(input,new[]{1,2});
            AssertCheck("多箭头汇合到同格全体，不显示互斥候选", mergedGroup.Candidates.Count == 2 && mergedGroup.AmbiguousFirstStep && mergedGroup.HasSingleTargetGroup && !mergedGroup.HasUncertainTarget && mergedGroup.Candidates.TrueForAll(p=>p.TargetNodeId==3), "route ambiguity was confused with target ambiguity");
            AssertCheck("同格全体停止在最近格，不继续到更远玩家", !mergedGroup.Candidates.Exists(p=>p.TargetPlayerId==1002L), "farther tile joined the attack group");

            input.GraphEdges = new Dictionary<int,List<int>> {
                {0,new List<int>{1,2}}, {1,new List<int>{0,3}}, {2,new List<int>{0,4}},
                {4,new List<int>{2,3}}, {3,new List<int>{1,4}}
            };
            input.Players = new[] {
                new CandidatePlayer(1001L,3,0,false,0,true,true,true),
                new CandidatePlayer(1003L,3,0,false,2,true,true,true)
            };
            var unequalRoutes = MonsterTargetPreview.Calculate(input,new[]{1,2});
            AssertCheck("同目标组但路线长度不同，仍保留路线未决状态", unequalRoutes.HasSingleTargetGroup && unequalRoutes.AmbiguousFirstStep && !unequalRoutes.HasUncertainTarget, "route ambiguity was lost or occupants became mutually exclusive");

            input.GraphEdges = new Dictionary<int,List<int>> {
                {0,new List<int>{1,2}}, {1,new List<int>{0,3}}, {2,new List<int>{0,4}},
                {3,new List<int>{1}}, {4,new List<int>{2}}
            };
            input.Players = new[] {
                new CandidatePlayer(1001L,3,0,false,0,true,true,true),
                new CandidatePlayer(1002L,4,0,false,1,true,true,true)
            };
            var separateRoutes = MonsterTargetPreview.Calculate(input,new[]{1,2});
            AssertCheck("多箭头去往不同目标格，继续显示候选", separateRoutes.TargetTileCount == 2 && separateRoutes.HasUncertainTarget && !separateRoutes.HasSingleTargetGroup, "different target tiles incorrectly confirmed");
            var attack = new MonsterAttackWindow(); attack.ObserveTurn(1,5000000000L);attack.ObserveAttack(5000000000L);attack.ObserveTurn(1,0);
            AssertCheck("攻击后临时空行动者不会重新索敌", attack.HasAttacked(5000000000L,1), "attack lost on transient zero");
            attack.ObserveTurn(2,5000000000L);
            AssertCheck("新一轮同怪物允许重新索敌", !attack.HasAttacked(5000000000L,2), "attack leaked between rounds");
            attack.ObserveAttack(5000000000L);attack.ObserveTurn(2,1001);
            AssertCheck("下一行动者清除上次攻击窗口", !attack.HasAttacked(5000000000L,2), "attack leaked into next turn");
            attack.Clear();
            AssertCheck("退出房间清除攻击状态", !attack.HasAttacked(5000000000L,2), "attack leaked into next room");
            int forkCount=0;
            foreach (int scene in new[]{7,8,10,12,13,14,15,16,17})
            {
                var graphFixture = new Dictionary<int,List<int>>();
                foreach (string line in System.IO.File.ReadAllLines(System.IO.Path.Combine("XingShu-Dev/tools/TargetingFixtures", "scene_"+scene+".txt")))
                {
                    var pair=line.Split(':');var exits=new List<int>();
                    foreach(string n in pair[1].Split(',')) if(n.Length>0) exits.Add(int.Parse(n));
                    graphFixture[int.Parse(pair[0])]=exits;
                }
                var profile=MonsterBranchProfiles.Match(graphFixture);forkCount+=profile.Count;
                AssertCheck("官方场景"+scene+"完整拓扑匹配参考颜色",profile.Count>0,"profile missing");
                graphFixture[0].Reverse();
                AssertCheck("场景"+scene+"不依赖邻接数组顺序",MonsterBranchProfiles.Match(graphFixture).Count==profile.Count,"order mistaken for colour");
                graphFixture[0].Add(9999);
                AssertCheck("场景"+scene+"结构变动停用旧顺位",MonsterBranchProfiles.Match(graphFixture).Count==0,"changed map accepted");
            }
            AssertCheck("参考地图共46个岔路",forkCount==46,"fork coverage mismatch");
            RunEmpiricalServerRuleTests();
        }

        private static void RunEmpiricalServerRuleTests()
        {
            // 1. Verify corrected Map_010 forks (#6: 5>7>38, #14: 13>29>15) and Map_013 forks (#9: 8>47>11, #28: 33>27>30)
            var g10 = LoadFixture("scene_10.txt");
            var p10 = MonsterBranchProfiles.Match(g10);
            AssertCheck("Case 42: Map_010 #6 实测修正红>黄>绿 = 5>7>38",
                p10[6].RedNextNode == 5 && p10[6].YellowNextNode == 7 && p10[6].GreenNextNode == 38, "Map_010 #6 mismatch");
            AssertCheck("Case 43: Map_010 #14 实测修正红>黄>绿 = 13>29>15",
                p10[14].RedNextNode == 13 && p10[14].YellowNextNode == 29 && p10[14].GreenNextNode == 15, "Map_010 #14 mismatch");

            var g13 = LoadFixture("scene_13.txt");
            var p13 = MonsterBranchProfiles.Match(g13);
            AssertCheck("Case 44: Map_013 #9/#28 实测修正顺位",
                p13[9].RedNextNode == 8 && p13[9].YellowNextNode == 47 && p13[9].GreenNextNode == 11 &&
                p13[28].RedNextNode == 33 && p13[28].YellowNextNode == 27 && p13[28].GreenNextNode == 30, "Map_013 mismatch");

            // 2. Live-board fallback on unseen map graph uses AdjacencyLandIds order (Red > Yellow > Green > Fourth)
            var unseen = new Dictionary<int, List<int>>
            {
                { 1, new List<int> { 2, 3, 4, 5 } },
                { 2, new List<int> { 1 } }, { 3, new List<int> { 1 } }, { 4, new List<int> { 1 } }, { 5, new List<int> { 1 } }
            };
            string scName, dispName; bool usedFb;
            var liveProf = MonsterBranchProfiles.ResolveForLiveBoard(unseen, out scName, out dispName, out usedFb);
            AssertCheck("Case 45: 未知新图动态回落实时邻接顺位（含4岔口）",
                usedFb && liveProf.Count == 1 && liveProf[1].RedNextNode == 2 && liveProf[1].YellowNextNode == 3 &&
                liveProf[1].GreenNextNode == 4 && liveProf[1].FourthNextNode == 5, "live adjacency fallback failed");

            // 3. Undirected Behind Filter on loop map:
            // Loop 0-1-2-3-4-5-6-7-0 with shortcut fork at 2 -> {1, 3, 8}, 8 -> {2, 6}.
            // Monster walks 1 -> 2. Player A at 0 (behind via 1 at undir dist=2, forward via 3->4->5->6->7->0 dist=6).
            // Player B at 4 (in front via 3 at dist=2). Even if Player A were closer forward via 8 than B, A is BEHIND so ignored!
            var loopGraph = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 7, 1 } },
                { 1, new List<int> { 0, 2 } },
                { 2, new List<int> { 1, 3, 8 } },
                { 3, new List<int> { 2, 4 } },
                { 4, new List<int> { 3, 5 } },
                { 5, new List<int> { 4, 6 } },
                { 6, new List<int> { 5, 7, 8 } },
                { 7, new List<int> { 6, 0 } },
                { 8, new List<int> { 2, 6 } }
            };
            // Player A at node 0 (undir dist from fork 2 is 2 via `1` = BEHIND! Forward via 8->6->7->0 is 4).
            // Player B at node 5 (undir dist from fork 2 is 3 via `3->4->5` or `8->6->5`, wait make B at 4 so via `3->4` dist=2 vs `8->6->5->4` dist=4 -> uniquely in front via `3`!)
            // Better: make Player A at 0 (behind via 1, dist=2; forward via 8->6->7->0 = 4) and Player B at 4 (in front via 3, dist=2; wait let's put B on a branch of 3 at dist 5 so forward to A=4 < B=5!)
            var behindGraph = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 7, 1 } },
                { 1, new List<int> { 0, 2 } },
                { 2, new List<int> { 1, 3, 8 } },
                { 3, new List<int> { 2, 4 } },
                { 4, new List<int> { 3, 5 } },
                { 5, new List<int> { 4, 9 } },
                { 9, new List<int> { 5, 10 } },
                { 10, new List<int> { 9, 11 } },
                { 11, new List<int> { 10 } },
                { 8, new List<int> { 2, 7 } },
                { 7, new List<int> { 8, 0 } }
            };
            // From fork 2 entered from 1:
            //   - Player A at node 0: undir shortest path = 2->1->0 (dist 2, STRICTLY behind `1`!), forward via 8->7->0 = 3!
            //   - Player B at node 10: undir shortest path = 2->3->4->5->9->10 (dist 5, IN FRONT via `3`!)
            // Old forward BFS picked A via `8` (3 < 5); REAL SERVER ignores behind A and chases B via `3`!
            var behindDecision = MonsterTargetMath.ResolveMidMoveForkDecision(
                behindGraph,
                new Dictionary<int, BranchPriorityEntry> { { 2, new BranchPriorityEntry(1, 8, 3) } },
                2, 1,
                new[]
                {
                    new CandidatePlayer(101L, 0, 0f, false, 0, true, true, true),  // Behind!
                    new CandidatePlayer(102L, 10, 0f, false, 1, true, true, true)  // In front via 3!
                });
            AssertCheck("Case 46: 无向身后过滤（忽略来路方向更近的玩家，追击前方目标）",
                behindDecision.ChosenExits.Count == 1 && behindDecision.ChosenExits[0] == 3 && behindDecision.TargetPlayerId == 102L,
                "behind player was chased via loop instead of in-front player");

            // 4. All players behind -> mid-move fork flagged as IsAllBehindRandom (50/50)
            var allBehindDecision = MonsterTargetMath.ResolveMidMoveForkDecision(
                behindGraph,
                new Dictionary<int, BranchPriorityEntry> { { 2, new BranchPriorityEntry(1, 8, 3) } },
                2, 1,
                new[] { new CandidatePlayer(101L, 0, 0f, false, 0, true, true, true) });
            AssertCheck("Case 47: 全员在身后时途中分叉标记为随机选路",
                allBehindDecision.IsAllBehindRandom && allBehindDecision.ChosenExits.Count == 2 && allBehindDecision.ChosenExits[0] == 8,
                "all-behind random flag missing");

            // 5. Same player reachable equally via 2 forward exits -> IsSameTargetRandomTie
            var diamondGraph = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 1 } },
                { 1, new List<int> { 0, 2, 3 } },
                { 2, new List<int> { 1, 4 } },
                { 3, new List<int> { 1, 4 } },
                { 4, new List<int> { 2, 3 } }
            };
            var sameTargetTie = MonsterTargetMath.ResolveMidMoveForkDecision(
                diamondGraph,
                new Dictionary<int, BranchPriorityEntry> { { 1, new BranchPriorityEntry(2, 3, 0) } },
                1, 0,
                new[] { new CandidatePlayer(201L, 4, 0f, false, 0, true, true, true) });
            AssertCheck("Case 48: 同目标双路等距标记为50/50随机且保持目标一致",
                sameTargetTie.IsSameTargetRandomTie && sameTargetTie.ChosenExits.Count == 2 && sameTargetTie.TargetPlayerId == 201L,
                "same-target 2-exit tie not flagged");

            // 6. Warden (1067 典狱长) prioritizes CrimeNum > 0 over closer innocent player
            var fork3 = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 1 } },
                { 1, new List<int> { 0, 2, 3 } },
                { 2, new List<int> { 1, 4 } },
                { 3, new List<int> { 1, 5 } },
                { 4, new List<int> { 2 } },
                { 5, new List<int> { 3, 6 } },
                { 6, new List<int> { 5 } }
            };
            var wardenInput = new TargetPredictionInput
            {
                MonsterId = 500L, MonsterHeroId = MonsterTargetMath.MonsterHeroIdWarden,
                CurrentNode = 0, MonsterNodeKnown = true, GraphKnown = true, PlayersKnown = true,
                GraphEdges = fork3,
                BranchPriorities = new Dictionary<int, BranchPriorityEntry> { { 1, new BranchPriorityEntry(2, 3, 0) } },
                Players = new[]
                {
                    new CandidatePlayer(301L, 2, 0f, false, 0, true, true, true, 0, false, false, false), // Closer (2 steps), innocent
                    new CandidatePlayer(302L, 6, 0f, false, 1, true, true, true, 2, false, false, false)  // Farther (4 steps), CrimeNum=2!
                }
            };
            var wardenPrev = MonsterTargetPreview.Calculate(wardenInput, new[] { 1 });
            AssertCheck("Case 49: 典狱长(1067)优先追击有罪证玩家而非更近无辜玩家",
                wardenPrev.SpecialAiTag == "罪证" && wardenPrev.Candidates.Count == 1 && wardenPrev.Candidates[0].TargetPlayerId == 302L,
                "warden did not prioritize crime player");

            // 7. BossTargetId (1018 学院安全官) locks onto specified player
            var bossLockInput = wardenInput;
            bossLockInput.MonsterHeroId = 1018;
            bossLockInput.BossTargetPlayerId = 302L;
            bossLockInput.Players = new[]
            {
                new CandidatePlayer(301L, 2, 0f, false, 0, true, true, true),
                new CandidatePlayer(302L, 6, 0f, false, 1, true, true, true)
            };
            var bossLockPrev = MonsterTargetPreview.Calculate(bossLockInput, new[] { 1 });
            AssertCheck("Case 50: BossTargetId(学院安全官1018)锁定指定目标",
                bossLockPrev.SpecialAiTag == "锁定" && bossLockPrev.Candidates.Count == 1 && bossLockPrev.Candidates[0].TargetPlayerId == 302L,
                "BossTargetPlayerId lock failed");

            // 8. Stealth / Untargetable player skipped
            var stealthInput = bossLockInput;
            stealthInput.BossTargetPlayerId = 0;
            stealthInput.MonsterHeroId = 1069;
            stealthInput.Players = new[]
            {
                new CandidatePlayer(301L, 2, 0f, false, 0, true, true, true, 0, false, true, false),  // Untargetable (隐匿/无敌)
                new CandidatePlayer(302L, 6, 0f, false, 1, true, true, true, 0, false, false, false)
            };
            var stealthPrev = MonsterTargetPreview.Calculate(stealthInput, new[] { 1 });
            AssertCheck("Case 51: 隐匿/免战/不可选中玩家自动过滤不追击",
                stealthPrev.Candidates.Count == 1 && stealthPrev.Candidates[0].TargetPlayerId == 302L,
                "untargetable player was chased");

            // 9. Taunt (Buff 10011) allows U-turn at fork toward taunting player behind
            var tauntInput = new TargetPredictionInput
            {
                MonsterId = 501L, MonsterHeroId = 1069,
                CurrentNode = 2, MonsterNodeKnown = true, GraphKnown = true, PlayersKnown = true,
                GraphEdges = behindGraph,
                BranchPriorities = new Dictionary<int, BranchPriorityEntry> { { 2, new BranchPriorityEntry(1, 8, 3) } },
                Players = new[]
                {
                    new CandidatePlayer(401L, 0, 0f, false, 0, true, true, true, 0, false, false, true),  // Taunting behind!
                    new CandidatePlayer(402L, 3, 0f, false, 1, true, true, true, 0, false, false, false)
                }
            };
            var tauntPrev = MonsterTargetPreview.Calculate(tauntInput, new[] { 1, 3 });
            AssertCheck("Case 52: 嘲讽(Buff 10011)强制锁定嘲讽目标",
                tauntPrev.SpecialAiTag == "嘲讽" && tauntPrev.Candidates.Count == 1 && tauntPrev.Candidates[0].TargetPlayerId == 401L,
                "taunt did not override target");

            // 10. Post-battle ON fork vs BEFORE fork
            var atkWin = new MonsterAttackWindow();
            atkWin.ObserveTurn(3, 888L);
            atkWin.ObserveAttack(888L, 1);
            AssertCheck("Case 53: 攻击窗口精确记录战斗发生格位",
                atkWin.HasAttacked(888L, 3) && atkWin.AttackedOnNode(888L, 3, 1) && !atkWin.AttackedOnNode(888L, 3, 2),
                "attack node tracking failed");

            var onForkAtkInput = new TargetPredictionInput
            {
                MonsterId = 888L, MonsterHeroId = 1069,
                CurrentNode = 1, MonsterNodeKnown = true, GraphKnown = true, PlayersKnown = true,
                HasAttackedKnown = true, HasAttackedThisTurn = true, AttackedOnCurrentFork = true,
                GraphEdges = fork3,
                BranchPriorities = new Dictionary<int, BranchPriorityEntry> { { 1, new BranchPriorityEntry(2, 3, 0) } },
                Players = new[]
                {
                    new CandidatePlayer(501L, 3, 0f, false, 0, true, true, true) // 1 step away on YELLOW (3), while RED is (2)!
                }
            };
            var onForkPrev = MonsterTargetPreview.Calculate(onForkAtkInput, new[] { 2, 3 });
            AssertCheck("Case 54: 本格战后在分叉口起步固定走红>黄>绿(不走黄路近距玩家)",
                onForkPrev.AlreadyAttacked && onForkPrev.ResumedOnForkAfterBattle && onForkPrev.Candidates.Count == 0 &&
                onForkPrev.ForkDecisions.Count == 1 && onForkPrev.ForkDecisions[0].ChosenExitNodeId == 2,
                "on-fork post-battle did not take default Red exit");

            var beforeForkAtkInput = onForkAtkInput;
            beforeForkAtkInput.CurrentNode = 0;
            beforeForkAtkInput.AttackedOnCurrentFork = false;
            var beforeForkPrev = MonsterTargetPreview.Calculate(beforeForkAtkInput, new[] { 1 });
            AssertCheck("Case 55: 非分叉格战后继续移动，经后续分叉仍朝前方玩家转向",
                beforeForkPrev.AlreadyAttacked && !beforeForkPrev.ResumedOnForkAfterBattle &&
                beforeForkPrev.Candidates.Count == 1 && beforeForkPrev.Candidates[0].TargetPlayerId == 501L,
                "before-fork post-battle failed to continue steering");

            // 11. MonsterForkArrowMath: build Red/Yellow/Green arrows on verified official map (Map_010) & 4-way unseen map
            string aSc, aDisp; bool aFb; int aForks;
            var arrows10 = MonsterForkArrowMath.BuildForkArrows(g10, out aSc, out aDisp, out aFb, out aForks);
            AssertCheck("Case 56: 分叉箭头构建完整覆盖 Map_010 8处分叉 (24支红黄绿箭头)",
                !aFb && aSc == "Map_010" && aForks == 8 && arrows10.Count == 24,
                string.Format("sc={0}, forks={1}, arrows={2}, fb={3}", aSc, aForks, arrows10.Count, aFb));

            // Verify Map_010 fork #6 emits exact Red(#5) -> Yellow(#7) -> Green(#38)
            var f6 = arrows10.FindAll(a => a.ForkNodeId == 6);
            AssertCheck("Case 57: Map_010 #6 红黄绿箭头顺位与颜色严格匹配实测",
                f6.Count == 3 &&
                f6[0].ExitNodeId == 5 && f6[0].Color == BranchColor.Red && f6[0].RankLabel == "1" &&
                f6[1].ExitNodeId == 7 && f6[1].Color == BranchColor.Yellow && f6[1].RankLabel == "2" &&
                f6[2].ExitNodeId == 38 && f6[2].Color == BranchColor.Green && f6[2].RankLabel == "3",
                "Map_010 #6 fork arrows order/color wrong");

            // Verify 4-way unseen fork emits Red/Yellow/Green/Fourth
            var arrows4 = MonsterForkArrowMath.BuildForkArrows(unseen, out aSc, out aDisp, out aFb, out aForks);
            AssertCheck("Case 58: 未知新图四岔口生成红/黄/绿/蓝4支箭头",
                aFb && aForks == 1 && arrows4.Count == 4 &&
                arrows4[0].Color == BranchColor.Red && arrows4[1].Color == BranchColor.Yellow &&
                arrows4[2].Color == BranchColor.Green && arrows4[3].Color == BranchColor.Fourth,
                "4-way fallback fork arrows mismatch");

            // Verify screen projection math
            float ang, sx, sy, bx, by;
            bool okProj = MonsterForkArrowMath.ComputeScreenArrowTransform(100f, 100f, 140f, 100f, 1.0f, out ang, out sx, out sy, out bx, out by);
            AssertCheck("Case 59: 屏幕向量箭头旋转角与缩放计算精确（+X=0度）",
                okProj && Math.Abs(ang) < 0.01f && sx > 0.5f && bx > 100f && Math.Abs(by - 100f) < 0.01f,
                string.Format("ok={0}, ang={1}, sx={2}", okProj, ang, sx));
            bool okDeg = MonsterForkArrowMath.ComputeScreenArrowTransform(100f, 100f, 100f, 140f, 1.0f, out ang, out sx, out sy, out bx, out by);
            AssertCheck("Case 60: 屏幕向量箭头向下方向 (+Y=90度) 计算精确",
                okDeg && Math.Abs(ang - 90f) < 0.01f && Math.Abs(bx - 100f) < 0.01f && by > 100f,
                string.Format("ok={0}, ang={1}", okDeg, ang));
            bool zeroCollapsed = MonsterForkArrowMath.ComputeScreenArrowTransform(100f, 100f, 100.1f, 100.1f, 1.0f, out ang, out sx, out sy, out bx, out by);
            AssertCheck("Case 61: 起终点重合时安全跳过不除零", !zeroCollapsed, "collapsed arrow should return false");

            string overview = MonsterForkArrowMath.FormatForkOverview(arrows10, "水乡古镇", false, aForks);
            AssertCheck("Case 62: 分叉总览文案含红黄绿顺位明细",
                overview.Contains("水乡古镇") && overview.Contains("#6：红#5 ＞ 黄#7 ＞ 绿#38"),
                overview);

            // 12. LandingThreatMath: counterfactual landing-tile threat counter (landing-threat-count)
            RunLandingThreatTests(fork3);
        }

        private static void RunLandingThreatTests(Dictionary<int, List<int>> fork3)
        {
            // Graph: linear + fork (0 - 1 - {2-20, 3-30}; 10-11-12-20 so two monsters converge on 20)
            var board = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 1 } },
                { 1, new List<int> { 0, 2, 3 } },
                { 2, new List<int> { 1, 20 } },
                { 20, new List<int> { 2, 12, 21 } },
                { 21, new List<int> { 20 } },
                { 3, new List<int> { 1, 30 } },
                { 30, new List<int> { 3, 31 } },
                { 31, new List<int> { 30 } },
                { 10, new List<int> { 11 } },
                { 11, new List<int> { 10, 12 } },
                { 12, new List<int> { 11, 20 } },
            };
            var prios = new Dictionary<int, BranchPriorityEntry>
            {
                { 1, new BranchPriorityEntry(2, 3, 0) },
                { 20, new BranchPriorityEntry(21, 12, 2) },
            };

            // Self player 100 currently stands at 31 (far away); teammate 200 stands at 30.
            // Monster A at 0 heading -> 1 (can reach 20 in 3 steps, or 30 in 3 steps; if self lands on 20, slot 0 beats teammate slot 1!)
            // Monster B at 10 heading -> 11 (reaches 20 in 3 steps; cannot reach 31 within 10? Wait: 10->11->12->20->2->1->3->30 stops at teammate 200!)
            var livePlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 31, 0f, false, 0, true, true, true), // Self (Slot 0)
                new CandidatePlayer(200L, 30, 0f, false, 1, true, true, true), // Teammate (Slot 1) at 30
            };
            var monsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9001L, HeroId = 1003, Name = "小怪A", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9002L, HeroId = 1002, Name = "小怪B", CurrentNode = 10, ForwardSteps = new[] { 11 } },
            };

            // Case 63: Counterfactual relocation to landing tile 20 -> BOTH Monster A (3 steps, Slot 0 tie-break) and Monster B (3 steps) hit self!
            var land20 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 20, monsters, 10, true, 4);
            AssertCheck("Case 63: 反事实落点模拟：落点#20被双怪集火(Confirmed=2, MinDist=3)",
                land20.ConfirmedCount == 2 && land20.PossibleCount == 0 && land20.MinDistance == 3 && land20.Severity == LandingThreatSeverity.Danger2,
                string.Format("conf={0}, poss={1}, minD={2}, sev={3}", land20.ConfirmedCount, land20.PossibleCount, land20.MinDistance, land20.Severity));

            // Case 64: Landing tile 31 is shielded by teammate at 30 -> 0 monsters can hit self!
            var land31 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 31, monsters, 10, true, 4);
            AssertCheck("Case 64: 队友在#30挡路时，落点#31安全(0怪)",
                land31.ConfirmedCount == 0 && land31.PossibleCount == 0 && land31.Severity == LandingThreatSeverity.Safe,
                string.Format("conf={0}, poss={1}", land31.ConfirmedCount, land31.PossibleCount));

            // Case 65: Random-fork uncertainty (all players behind monster at fork) -> PossibleCount=1 (0~1怪)
            var behindBoard = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 1 } },
                { 1, new List<int> { 0, 2, 3 } },
                { 2, new List<int> { 1, 4 } },
                { 4, new List<int> { 2, 5 } },
                { 5, new List<int> { 4, 0 } }, // loop back via 2->4->5->0->... so 0 is BEHIND fork 1 (dist 1 via 0 vs 3 via 2)
                { 3, new List<int> { 1, 6 } },
                { 6, new List<int> { 3 } },
            };
            // Monster walks 0 -> 1; player lands on 0 (1 step behind fork 1 via 0, so behind-filtered -> fork 1 chooses 2 or 3 at random; branch 2 loops 2->4->5->0 in 5 steps!)
            var behindMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9003L, HeroId = 1003, Name = "随机怪", CurrentNode = 0, ForwardSteps = new[] { 1 } }
            };
            var behindPlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 6, 0f, false, 0, true, true, true)
            };
            var landBehind = LandingThreatMath.EvaluateLandingTile(behindBoard, null, behindPlayers, 100L, 0, behindMonsters, 10, true, 2);
            AssertCheck("Case 65: 环路全员在身后触发随机分叉，记为可能受击(0~1怪)且同时标记同格怪",
                landBehind.ConfirmedCount == 0 && landBehind.PossibleCount == 1 && landBehind.StandingMonsterCount == 1 &&
                landBehind.Severity == LandingThreatSeverity.PossibleOnly &&
                LandingThreatMath.FormatBadgeText(landBehind, false).Contains("0~1怪") &&
                LandingThreatMath.FormatBadgeText(landBehind, false).Contains("踩怪"),
                string.Format("conf={0}, poss={1}, stand={2}, txt={3}", landBehind.ConfirmedCount, landBehind.PossibleCount, landBehind.StandingMonsterCount, LandingThreatMath.FormatBadgeText(landBehind, false)));

            // Case 66: Monster speed modifier (ExtraMovePoint -2 reduces 10-step reach to 8, blocking a 9-step target; +2 expands 6-step budget to 8)
            var line12 = new Dictionary<int, List<int>>();
            for (int n = 0; n <= 12; n++)
            {
                var adj = new List<int>();
                if (n > 0) adj.Add(n - 1);
                if (n < 12) adj.Add(n + 1);
                line12[n] = adj;
            }
            var slowMonster = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9004L, HeroId = 1006, Name = "减速怪", CurrentNode = 0, ForwardSteps = new[] { 1 }, ExtraMovePoint = -2 }
            };
            var singlePlayer = new List<CandidatePlayer> { new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) };
            var hitAt9WithSpeed = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 9, slowMonster, 10, includeMonsterSpeed: true);
            var hitAt9NoSpeed = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 9, slowMonster, 10, includeMonsterSpeed: false);
            AssertCheck("Case 66: 怪物减速(-2)使10格推演缩至8格，9格落点不再误报；关移速时恢复10格",
                hitAt9WithSpeed.TotalPossibleCount == 0 && hitAt9NoSpeed.ConfirmedCount == 1 && hitAt9NoSpeed.MinDistance == 9,
                string.Format("withSpd={0}, noSpd={1}", hitAt9WithSpeed.TotalPossibleCount, hitAt9NoSpeed.ConfirmedCount));

            // Case 67: Taunt overrides onto teammate -> self landing tile is safe (0 threats)
            var tauntMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9005L, HeroId = 1005, Name = "嘲讽受控怪", CurrentNode = 0, ForwardSteps = new[] { 1 }, TauntTargetIds = new[] { 200L } }
            };
            var tauntLand20 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 20, tauntMonsters, 10, true);
            AssertCheck("Case 67: 怪物被队友嘲讽时，不会把落点上的自己计入受击",
                tauntLand20.TotalPossibleCount == 0,
                string.Format("total={0}", tauntLand20.TotalPossibleCount));

            // Case 68: Warden (1067) chases teammate with CrimeNum > 0 over closer non-criminal self
            var crimePlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 20, 0f, false, 0, true, true, true), // Self (no crime) at 20 (3 steps)
                new CandidatePlayer(200L, 30, 0f, false, 1, true, true, true) { CrimeNum = 2 }, // Criminal teammate at 30
            };
            var wardenList = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9006L, HeroId = MonsterTargetMath.MonsterHeroIdWarden, Name = "典狱长", CurrentNode = 0, ForwardSteps = new[] { 1 } }
            };
            var wardenRes = LandingThreatMath.EvaluateLandingTile(board, prios, crimePlayers, 100L, 20, wardenList, 10, true);
            AssertCheck("Case 68: 典狱长优先追有罪证队友，无罪证玩家在#20不受击(0怪)",
                wardenRes.TotalPossibleCount == 0,
                string.Format("total={0}", wardenRes.TotalPossibleCount));

            // Case 69: Untargetable self (隐匿/免战) -> 0 threats & badge marks 免战·0怪
            var stealthPlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) { IsUntargetable = true }
            };
            var stealthMonster = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9007L, HeroId = 1007, Name = "近身怪", CurrentNode = 0, ForwardSteps = new[] { 1 } }
            };
            var stealthRes = LandingThreatMath.EvaluateLandingTile(line12, null, stealthPlayers, 100L, 3, stealthMonster, 10, true);
            AssertCheck("Case 69: 玩家隐匿/免战时落点安全并标注免战·0怪",
                stealthRes.TargetUntargetable && stealthRes.TotalPossibleCount == 0 &&
                LandingThreatMath.FormatBadgeText(stealthRes, true) == "免战·0怪",
                LandingThreatMath.FormatBadgeText(stealthRes, true));

            // Case 70: Unknown direction monster never fabricates false threat & increments UnknownDirectionMonsterCount
            var unknownDirMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9008L, HeroId = 1006, Name = "未同步怪", CurrentNode = 0, ForwardSteps = null },
                new LandingMonsterActor { MonsterId = 9009L, HeroId = 1009, Name = "推估怪", CurrentNode = 1, ForwardSteps = new[] { 2 }, DirectionInferred = true },
            };
            var unkRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, unknownDirMonsters, 10, true);
            AssertCheck("Case 70: 未知方向怪不虚报，推估方向怪降级为可能受击(PossibleCount=1)",
                unkRes.UnknownDirectionMonsterCount == 1 && unkRes.ConfirmedCount == 0 && unkRes.PossibleCount == 1 &&
                unkRes.Threats.Count == 1 && unkRes.Threats[0].Note == "方向推估",
                string.Format("unk={0}, conf={1}, poss={2}", unkRes.UnknownDirectionMonsterCount, unkRes.ConfirmedCount, unkRes.PossibleCount));

            // Case 71: 3+ monsters -> Critical3Plus severity & hover detail lists all monster names
            var tripleMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9010L, HeroId = 1002, Name = "怪一", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9011L, HeroId = 1011, Name = "怪二", CurrentNode = 1, ForwardSteps = new[] { 2 } },
                new LandingMonsterActor { MonsterId = 9012L, HeroId = 1013, Name = "怪三", CurrentNode = 2, ForwardSteps = new[] { 3 } },
            };
            var critRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 5, tripleMonsters, 10, true, 5);
            string detail = LandingThreatMath.FormatHoverDetailText(critRes, "商店格");
            AssertCheck("Case 71: 3怪集火判定为 Critical3Plus 且悬停明细按近→远列出全部怪物",
                critRes.ConfirmedCount == 3 && critRes.Severity == LandingThreatSeverity.Critical3Plus &&
                critRes.MinDistance == 3 && critRes.Threats[0].MonsterName == "怪三" &&
                detail.Contains("商店格") && detail.Contains("共 3 只怪可打到你") && detail.Contains("怪一") && detail.Contains("怪三"),
                detail);

            // Case 72: Treasure Barrel (1059) has 0 movement budget -> never counts as attack threat (and doesn't pollute unknown dir)
            var barrelMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9013L, HeroId = 1059, Name = "宝藏桶", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9014L, HeroId = 1059, Name = "无向宝藏桶", CurrentNode = 1, ForwardSteps = null },
            };
            var barrelRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 2, barrelMonsters, 10, true);
            AssertCheck("Case 72: 宝藏桶(1059)固定0步不计受击威胁且不误报未知方向",
                barrelRes.TotalPossibleCount == 0 && barrelRes.UnknownDirectionMonsterCount == 0 && barrelRes.Severity == LandingThreatSeverity.Safe,
                string.Format("total={0}, unk={1}", barrelRes.TotalPossibleCount, barrelRes.UnknownDirectionMonsterCount));

            // Case 73: Red Spirit (1008) fixed 3 steps (self-destruct on pass-by): hits at 3 steps, safe at 4 steps
            var redSpirit = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9015L, HeroId = 1008, Name = "狂躁红灵", CurrentNode = 0, ForwardSteps = new[] { 1 }, ExtraMovePoint = 5 }
            };
            var redAt3 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, redSpirit, 10, true);
            var redAt4 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, redSpirit, 10, true);
            AssertCheck("Case 73: 狂躁红灵(1008)固定3步：3格内记为受击预警，4格安全不受额外移速/10步影响",
                redAt3.ConfirmedCount == 1 && redAt3.MinDistance == 3 && redAt4.TotalPossibleCount == 0,
                string.Format("at3={0}(d={1}), at4={2}", redAt3.ConfirmedCount, redAt3.MinDistance, redAt4.TotalPossibleCount));

            // Case 74: Passive / LeavesAlone monsters (1010, unprovoked Referee 1061) and coin-stealing pass-through (1001/1070) do not count as attack threats;
            // provoked Referee (1061) attacks within fixed 6 steps and misses at 7 steps
            var passiveMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9016L, HeroId = 1010, Name = "温和怪", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9017L, HeroId = 1061, Name = "未激怒裁判", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = false },
                new LandingMonsterActor { MonsterId = 9018L, HeroId = 1001, Name = "偷币小贼", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9019L, HeroId = 1070, Name = "劫匪", CurrentNode = 0, ForwardSteps = new[] { 1 } },
            };
            var passiveRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 2, passiveMonsters, 10, true);
            var provokedRef = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9020L, HeroId = 1061, Name = "激怒裁判", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = true }
            };
            var refAt6 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 6, provokedRef, 10, true);
            var refAt7 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 7, provokedRef, 10, true);
            AssertCheck("Case 74: 温和怪/未激怒裁判/纯偷币途经怪不计受击；激怒裁判(1061)按固定6步推演",
                passiveRes.TotalPossibleCount == 0 && refAt6.ConfirmedCount == 1 && refAt6.MinDistance == 6 && refAt7.TotalPossibleCount == 0,
                string.Format("passive={0}, ref6={1}, ref7={2}", passiveRes.TotalPossibleCount, refAt6.ConfirmedCount, refAt7.TotalPossibleCount));

            // Case 75: Unprovoked Guard (1068) & Unrevealed Warden (1067) skip innocent player even when alone;
            // provoked Guard / revealed Warden / criminal player ARE threats
            var lawMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9021L, HeroId = 1068, Name = "看守", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = false },
                new LandingMonsterActor { MonsterId = 9022L, HeroId = 1067, Name = "典狱长", CurrentNode = 1, ForwardSteps = new[] { 2 }, WardenRevealed = false },
            };
            var lawInnocent = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, lawMonsters, 10, true);
            var criminalSelf = new List<CandidatePlayer> { new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) { CrimeNum = 1 } };
            var lawCriminal = LandingThreatMath.EvaluateLandingTile(line12, null, criminalSelf, 100L, 3, lawMonsters, 10, true);
            var unboundLawMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9021L, HeroId = 1068, Name = "看守", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = true },
                new LandingMonsterActor { MonsterId = 9022L, HeroId = 1067, Name = "典狱长", CurrentNode = 1, ForwardSteps = new[] { 2 }, WardenRevealed = true },
            };
            var lawUnbound = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, unboundLawMonsters, 10, true);
            AssertCheck("Case 75: 未激怒看守/未揭示典狱长不打无罪玩家；有罪或激怒/揭示后均计受击威胁",
                lawInnocent.TotalPossibleCount == 0 && lawCriminal.ConfirmedCount == 2 && lawUnbound.ConfirmedCount == 2,
                string.Format("innocent={0}, criminal={1}, unbound={2}", lawInnocent.TotalPossibleCount, lawCriminal.ConfirmedCount, lawUnbound.ConfirmedCount));

            // Case 76: Mandarin Duck (1047) with PairMark (10470101) turns freely without explicit ForwardSteps
            var markedSelf = new List<CandidatePlayer> { new CandidatePlayer(100L, 10, 0f, false, 0, true, true, true) { IsPairMarked = true } };
            var duckMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9023L, HeroId = MonsterTargetMath.MonsterHeroIdDuck, Name = "鸳鸯", CurrentNode = 5, ForwardSteps = null }
            };
            var duckRes = LandingThreatMath.EvaluateLandingTile(line12, null, markedSelf, 100L, 2, duckMonsters, 10, true);
            AssertCheck("Case 76: 鸳鸯(1047)存在连理标记时无箭头亦可自由掉头追击落点",
                duckRes.ConfirmedCount == 1 && duckRes.MinDistance == 3 && duckRes.UnknownDirectionMonsterCount == 0,
                string.Format("conf={0}, dist={1}, unk={2}", duckRes.ConfirmedCount, duckRes.MinDistance, duckRes.UnknownDirectionMonsterCount));
        }

        private static Dictionary<int, List<int>> LoadFixture(string fileName)
        {
            var g = new Dictionary<int, List<int>>();
            foreach (string line in System.IO.File.ReadAllLines(System.IO.Path.Combine("XingShu-Dev/tools/TargetingFixtures", fileName)))
            {
                var pair = line.Split(':');
                var exits = new List<int>();
                foreach (string n in pair[1].Split(',')) if (n.Length > 0) exits.Add(int.Parse(n));
                g[int.Parse(pair[0])] = exits;
            }
            return g;
        }
    }
}
