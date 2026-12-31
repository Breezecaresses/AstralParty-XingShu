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
            var land20 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 20, monsters, 4);
            // Three steps away is a throw of 3 or more, so 80% for each of them, and 96% that at least one comes.
            AssertCheck("Case 63: 反事实落点模拟：两只怪各隔 3 格，各 80%，合计 96%",
                land20.Threats.Count == 2 && land20.Threats[0].Distance == 3 && land20.Threats[1].Distance == 3 &&
                Near(land20.Threats[0].Chance, .8) && Near(land20.Threats[1].Chance, .8) && land20.Percent == 96 && !land20.AnyUnsure,
                Describe(land20));

            // Case 64: Landing tile 31 is shielded by teammate at 30 -> 0 monsters can hit self!
            var land31 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 31, monsters, 4);
            AssertCheck("Case 64: 队友在#30挡路时，怪物打不到落点#31",
                land31.Threats.Count == 0 && land31.Percent == 0 && LandingThreatMath.Title(land31) == "停在这一格，怪物打不到",
                Describe(land31));

            // Case 65: Random-fork uncertainty (all players behind monster at fork) -> half of 60%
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
            var landBehind = LandingThreatMath.EvaluateLandingTile(behindBoard, null, behindPlayers, 100L, 0, behindMonsters, 2);
            AssertCheck("Case 65: 全员在身后时岔路随机：隔 5 格是 60%，两边各一半，所以是 30%",
                landBehind.Threats.Count == 1 && landBehind.Threats[0].ByChance && !landBehind.AnyUnsure &&
                landBehind.Threats[0].Distance == 5 && landBehind.Percent == 30 &&
                LandingThreatMath.Say(landBehind.Threats[0], true) == "隔 5 格，它在岔路上随机选一边走",
                Describe(landBehind));

            // Case 66: Monster speed modifier: -2 reduces the reach from 10 steps to 8, +2 takes it to 12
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
            var slowAt9 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 9, slowMonster);
            var slowAt8 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 8, slowMonster);
            var fastMonster = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9004L, HeroId = 1006, Name = "加速怪", CurrentNode = 0, ForwardSteps = new[] { 1 }, ExtraMovePoint = 2 }
            };
            var fastAt12 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 12, fastMonster);
            var fastAt3 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, fastMonster);
            AssertCheck("Case 66: 减速 2 最远只到 8 格（掷出 10 点），加速 2 能到 12 格，隔 3 格掷几点都到",
                slowAt9.Threats.Count == 0 && slowAt8.Percent == 10 && slowAt8.Threats[0].Need == 10 &&
                fastAt12.Percent == 10 && fastAt3.Percent == 100 &&
                LandingThreatMath.Say(slowAt8.Threats[0], true) == "隔 8 格，掷出 10 点才会打到你" &&
                LandingThreatMath.Say(fastAt3.Threats[0], true) == "隔 3 格，掷出几点都会打到你" &&
                LandingThreatMath.Title(fastAt3) == "停在这一格，一定会被怪物打到",
                Describe(slowAt8) + " / " + Describe(fastAt12) + " / " + Describe(fastAt3));

            // Case 67: Taunt overrides onto teammate -> self landing tile is safe (0 threats)
            var tauntMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9005L, HeroId = 1005, Name = "嘲讽受控怪", CurrentNode = 0, ForwardSteps = new[] { 1 }, TauntTargetIds = new[] { 200L } }
            };
            var tauntLand20 = LandingThreatMath.EvaluateLandingTile(board, prios, livePlayers, 100L, 20, tauntMonsters);
            AssertCheck("Case 67: 怪物被队友嘲讽时，不会把落点上的自己计入受击",
                tauntLand20.Threats.Count == 0,
                string.Format("total={0}", tauntLand20.Threats.Count));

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
            var wardenRes = LandingThreatMath.EvaluateLandingTile(board, prios, crimePlayers, 100L, 20, wardenList);
            AssertCheck("Case 68: 典狱长优先追有罪证队友，无罪证玩家在#20不受击(0怪)",
                wardenRes.Threats.Count == 0,
                string.Format("total={0}", wardenRes.Threats.Count));

            // Case 69: Untargetable self (隐匿/免战) -> nobody starts a fight, and it says so
            var stealthPlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) { IsUntargetable = true }
            };
            var stealthMonster = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9007L, HeroId = 1007, Name = "近身怪", CurrentNode = 0, ForwardSteps = new[] { 1 } }
            };
            var stealthRes = LandingThreatMath.EvaluateLandingTile(line12, null, stealthPlayers, 100L, 3, stealthMonster);
            AssertCheck("Case 69: 不能被挑战时写“不会被怪物挑战”，并说明状态消失以后会变",
                stealthRes.TargetUntargetable && stealthRes.Threats.Count == 0 &&
                LandingThreatMath.Title(stealthRes) == "停在这一格，不会被怪物挑战" &&
                LandingThreatMath.Remark(stealthRes, false) == "不能被挑战的状态消失以后，结果会变。怪物的技能不算在内。",
                LandingThreatMath.Title(stealthRes));

            // Case 70: Without a known direction there is no number, only that it may come. One that cannot get here either way is left out
            var unknownDirMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9008L, HeroId = 1006, Name = "未同步怪", CurrentNode = 1, ForwardSteps = null },
                new LandingMonsterActor { MonsterId = 9009L, HeroId = 1009, Name = "推估怪", CurrentNode = 1, ForwardSteps = new[] { 2 }, DirectionInferred = true },
            };
            var unkRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, unknownDirMonsters);
            var unkFar = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 12, unknownDirMonsters);
            AssertCheck("Case 70: 方向没读到的怪只写“可能”，不编数字；哪边都到不了的不算",
                unkRes.Threats.Count == 2 && unkRes.OnlyUnsure && unkRes.Percent == 0 && unkRes.Threats[0].Chance == 0.0 &&
                unkRes.Threats[0].DirectionInferred && LandingThreatMath.Title(unkRes) == "停在这一格，可能会被怪物打到" &&
                LandingThreatMath.Say(unkRes.Threats[0], true).EndsWith("它朝哪边走还没读到") && unkFar.Threats.Count == 0,
                Describe(unkRes) + " / " + Describe(unkFar));

            // Case 71: Three monsters 5, 4 and 3 steps away, the nearest first
            var tripleMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9010L, HeroId = 1002, Name = "怪一", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9011L, HeroId = 1011, Name = "怪二", CurrentNode = 1, ForwardSteps = new[] { 2 } },
                new LandingMonsterActor { MonsterId = 9012L, HeroId = 1013, Name = "怪三", CurrentNode = 2, ForwardSteps = new[] { 3 } },
            };
            var critRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 5, tripleMonsters, 5);
            AssertCheck("Case 71: 三只怪合计 1 - 0.4 * 0.3 * 0.2 = 98%，按可能性从大到小列出",
                critRes.Threats.Count == 3 && critRes.Percent == 98 && critRes.Threats[0].MonsterName == "怪三" && critRes.Threats[2].MonsterName == "怪一" &&
                LandingThreatMath.Title(critRes) == "停在这一格，被打的可能性是 98%" &&
                LandingThreatMath.Say(critRes.Threats[0], true) == "隔 3 格，掷出 3 点以上就会打到你" &&
                LandingThreatMath.Say(critRes.Threats[0], false) == "隔 3 格，掷出 3 点以上就会打到队友",
                Describe(critRes));

            // Case 72: Treasure Barrel (1059) has 0 movement budget -> never counts as attack threat (and doesn't pollute unknown dir)
            var barrelMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9013L, HeroId = 1059, Name = "宝藏桶", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9014L, HeroId = 1059, Name = "无向宝藏桶", CurrentNode = 1, ForwardSteps = null },
            };
            var barrelRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 2, barrelMonsters);
            AssertCheck("Case 72: 宝藏桶(1059)固定 0 步，不计受击威胁",
                barrelRes.Threats.Count == 0, Describe(barrelRes));

            // Case 73: Red Spirit (1008) fixed 3 steps (self-destruct on pass-by): hits at 3 steps, safe at 4 steps
            var redSpirit = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9015L, HeroId = 1008, Name = "狂躁红灵", CurrentNode = 0, ForwardSteps = new[] { 1 }, ExtraMovePoint = 5 }
            };
            var redAt3 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, redSpirit);
            var redAt4 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, redSpirit);
            AssertCheck("Case 73: 狂躁红灵(1008)固定 3 步：3 格内一定碰到，4 格碰不到，不受加速影响",
                redAt3.Percent == 100 && redAt3.Threats[0].FixedSteps == 3 && redAt4.Threats.Count == 0 &&
                LandingThreatMath.Say(redAt3.Threats[0], true) == "隔 3 格，它每次固定走 3 格，一定会碰到你",
                Describe(redAt3) + " / " + Describe(redAt4));

            // Case 74: Passive / LeavesAlone monsters (1010, unprovoked Referee 1061) and coin-stealing pass-through (1001/1070) do not count as attack threats;
            // provoked Referee (1061) attacks within fixed 6 steps and misses at 7 steps
            var passiveMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9016L, HeroId = 1010, Name = "温和怪", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9017L, HeroId = 1061, Name = "未激怒裁判", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = false },
                new LandingMonsterActor { MonsterId = 9018L, HeroId = 1001, Name = "偷币小贼", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9019L, HeroId = 1070, Name = "劫匪", CurrentNode = 0, ForwardSteps = new[] { 1 } },
            };
            var passiveRes = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 2, passiveMonsters);
            var provokedRef = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9020L, HeroId = 1061, Name = "激怒裁判", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = true }
            };
            var refAt6 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 6, provokedRef);
            var refAt7 = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 7, provokedRef);
            AssertCheck("Case 74: 温和怪、未激怒裁判、只偷钱的怪不计受击；激怒的裁判(1061)固定 6 步",
                passiveRes.Threats.Count == 0 && refAt6.Percent == 100 && refAt6.Threats[0].Distance == 6 && refAt7.Threats.Count == 0,
                Describe(passiveRes) + " / " + Describe(refAt6) + " / " + Describe(refAt7));

            // Case 75: Unprovoked Guard (1068) & Unrevealed Warden (1067) skip innocent player even when alone;
            // provoked Guard / revealed Warden / criminal player ARE threats
            var lawMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9021L, HeroId = 1068, Name = "看守", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = false },
                new LandingMonsterActor { MonsterId = 9022L, HeroId = 1067, Name = "典狱长", CurrentNode = 1, ForwardSteps = new[] { 2 }, WardenRevealed = false },
            };
            var lawInnocent = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, lawMonsters);
            var criminalSelf = new List<CandidatePlayer> { new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) { CrimeNum = 1 } };
            var lawCriminal = LandingThreatMath.EvaluateLandingTile(line12, null, criminalSelf, 100L, 3, lawMonsters);
            var unboundLawMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9021L, HeroId = 1068, Name = "看守", CurrentNode = 0, ForwardSteps = new[] { 1 }, Provoked = true },
                new LandingMonsterActor { MonsterId = 9022L, HeroId = 1067, Name = "典狱长", CurrentNode = 1, ForwardSteps = new[] { 2 }, WardenRevealed = true },
            };
            var lawUnbound = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 3, unboundLawMonsters);
            AssertCheck("Case 75: 未激怒看守/未揭示典狱长不打无罪玩家；有罪或激怒/揭示后均计受击威胁",
                lawInnocent.Threats.Count == 0 && lawCriminal.Threats.Count == 2 && lawUnbound.Threats.Count == 2,
                Describe(lawInnocent) + " / " + Describe(lawCriminal) + " / " + Describe(lawUnbound));

            // Case 76: Mandarin Duck (1047) with PairMark (10470101) turns freely without explicit ForwardSteps
            var markedSelf = new List<CandidatePlayer> { new CandidatePlayer(100L, 10, 0f, false, 0, true, true, true) { IsPairMarked = true } };
            var duckMonsters = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9023L, HeroId = MonsterTargetMath.MonsterHeroIdDuck, Name = "鸳鸯", CurrentNode = 5, ForwardSteps = null }
            };
            var duckRes = LandingThreatMath.EvaluateLandingTile(line12, null, markedSelf, 100L, 2, duckMonsters);
            AssertCheck("Case 76: 鸳鸯(1047)存在连理标记时无箭头亦可自由掉头追击落点",
                duckRes.Threats.Count == 1 && duckRes.Threats[0].Distance == 3 && duckRes.Percent == 80 && !duckRes.AnyUnsure,
                Describe(duckRes));

            // Case 77: The pirate king is not on the list of attackers, but once awake it fights everybody
            LandingThreatResult King(bool awake, bool rests) => LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4,
                new List<LandingMonsterActor>
                {
                    new LandingMonsterActor { MonsterId = 9024L, HeroId = 1004, Name = "海盗王嘎呜", CurrentNode = 0, ForwardSteps = new[] { 1 }, AwakeBoss = awake, Rests = rests }
                });
            AssertCheck("Case 77: 海盗王嘎呜醒着算 70%，没醒时不算",
                King(true, false).Percent == 70 && King(false, false).Threats.Count == 0 && King(false, true).Threats.Count == 0,
                Describe(King(true, false)));

            // Case 78: Any other one that rests stays where it is
            var resting = new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9025L, HeroId = 1003, Name = "睡着的怪", CurrentNode = 0, ForwardSteps = new[] { 1 }, Rests = true }
            };
            AssertCheck("Case 78: 暂时不动的怪不算",
                LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 2, resting).Threats.Count == 0, "resting monster counted");

            // Case 79: One with a known way and one without: the number holds for the first, and is the least it can be
            var mixed = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, new List<LandingMonsterActor>
            {
                new LandingMonsterActor { MonsterId = 9026L, HeroId = 1003, Name = "甲", CurrentNode = 0, ForwardSteps = new[] { 1 } },
                new LandingMonsterActor { MonsterId = 9027L, HeroId = 1003, Name = "乙", CurrentNode = 8, ForwardSteps = null },
            });
            AssertCheck("Case 79: 有一只方向没读到时，标题写“至少”，说得出数字的排前面",
                mixed.Percent == 70 && mixed.AnyUnsure && !mixed.OnlyUnsure && mixed.Threats[0].MonsterName == "甲" &&
                LandingThreatMath.Title(mixed) == "停在这一格，被打的可能性至少是 70%",
                Describe(mixed));

            // Case 80: Two forks one after the other. Whoever is behind the monster only meets it on one of four ways
            var twoForks = new Dictionary<int, List<int>>
            {
                { 0, new List<int> { 1 } }, { 1, new List<int> { 0, 2, 3 } }, { 2, new List<int> { 1, 4, 5 } }, { 3, new List<int> { 1 } },
                { 4, new List<int> { 2, 6 } }, { 5, new List<int> { 2 } }, { 6, new List<int> { 4, 7 } }, { 7, new List<int> { 6, 8 } },
                { 8, new List<int> { 7, 0 } },
            };
            var quarter = LandingThreatMath.EvaluateLandingTile(twoForks, null, behindPlayers, 100L, 0, behindMonsters);
            AssertCheck("Case 80: 连过两个随机岔路只有四分之一，隔 7 格是 40%，合起来 10%",
                quarter.Percent == 10 && quarter.Threats[0].ByChance && quarter.Threats[0].Distance == 7, Describe(quarter));

            // Case 81: The die itself, and the numbers that are written down
            AssertCheck("Case 81: 十面骰的可能性和取整",
                Near(LandingThreatMath.Reach(1, -5), 1) && Near(LandingThreatMath.Reach(2, 0), .9) && Near(LandingThreatMath.Reach(10, 0), .1) &&
                LandingThreatMath.Reach(11, 0) == 0.0 && Near(LandingThreatMath.Reach(11, 1), .1) &&
                LandingThreatMath.Percent(0.0) == 0 && LandingThreatMath.Percent(.001) == 1 && LandingThreatMath.Percent(.999) == 99 && LandingThreatMath.Percent(1.0) == 100,
                "die or rounding is off");

            // Case 82: What is written on the page with the settings, and under the list
            string page = LandingThreatMath.FormatSummaryOverview(new[] { land20, land31, unkRes, stealthRes }, node => node == 20 ? "商店" : "");
            AssertCheck("Case 82: 设置页概况和补充说明",
                page.StartsWith("现在有 4 个落点：") && page.Contains("商店（4 步）：被打的可能性 96%，") && page.Contains("怪物打不到") &&
                page.Contains("可能会被打到") && page.Contains("不会被打") &&
                LandingThreatMath.FormatSummaryOverview(null, null).StartsWith("现在没有要选的落点") &&
                LandingThreatMath.Remark(land31, true) == "怪物的技能和新出现的怪物不算在内。后面还有人没走，结果可能会变。" &&
                LandingThreatMath.Remark(land20, false) == "怪物的技能不算在内。", page);

            // Case 83: The pinata hurts whoever it passes and walks on. Any other one stops at the first it meets
            var inTheWay = new List<CandidatePlayer> { new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true), new CandidatePlayer(200L, 2, 0f, false, 1, true, true, true) };
            LandingThreatResult Past(int hero, int node) => LandingThreatMath.EvaluateLandingTile(line12, null, inTheWay, 100L, node,
                new List<LandingMonsterActor> { new LandingMonsterActor { MonsterId = 9028L, HeroId = hero, Name = "怪", CurrentNode = 0, ForwardSteps = new[] { 1 } } });
            AssertCheck("Case 83: 队友挡在前面时，糖果皮纳塔(1040)仍会走满 4 格碰到你，别的怪打不到",
                Past(1040, 4).Percent == 100 && Past(1040, 5).Threats.Count == 0 && Past(1003, 4).Threats.Count == 0 && Past(1008, 3).Threats.Count == 0,
                Describe(Past(1040, 4)) + " / " + Describe(Past(1003, 4)));

            // Case 84: A gate sends one to the tile of a monster. Whoever stands there with it is not in its way,
            // because it starts by walking on. On a small ring it can come back, unless it has been beaten
            var ring = new Dictionary<int, List<int>>();
            for (int i = 0; i < 6; i++) ring[i] = new List<int> { (i + 1) % 6, (i + 5) % 6 };
            LandingThreatResult Gate(Dictionary<int, List<int>> board, int node, int step) => LandingThreatMath.EvaluateLandingTile(board, null, singlePlayer, 100L, node,
                new List<LandingMonsterActor> { new LandingMonsterActor { MonsterId = 9029L, HeroId = 1003, Name = "玩具恐龙 1号", CurrentNode = node, ForwardSteps = new[] { step } } });
            var fought = Gate(line12, 3, 4);
            fought.Goal = "玩具恐龙 1号";
            var again = Gate(ring, 0, 1);
            again.Goal = "玩具恐龙 1号";
            foreach (var threat in again.Threats) threat.FoughtFirst = true;
            AssertCheck("Case 84: 突击后和怪物同一格不算被打；绕一圈能回来的写明“没被打倒的话”",
                fought.Threats.Count == 0 && LandingThreatMath.Title(fought) == "突击后停在它那一格，怪物打不到" &&
                again.Percent == 50 && LandingThreatMath.Title(again) == "突击后停在它那一格，被打的可能性是 50%" &&
                LandingThreatMath.Say(again.Threats[0], true) == "没被打倒的话，隔 6 格，掷出 6 点以上就会打到你" &&
                LandingThreatMath.FormatSummaryOverview(new[] { again }, node => "商店").Contains("玩具恐龙 1号那一格：被打的可能性 50%"),
                Describe(fought) + " / " + Describe(again));

            // Case 85: Whoever stops at the gate itself will not stay there
            var atGate = LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, 4, new List<LandingMonsterActor>());
            atGate.OnGate = true;
            AssertCheck("Case 85: 停在突击门上时，说明会换到怪物那一格",
                LandingThreatMath.Title(atGate) == "停在这一格，怪物打不到" &&
                LandingThreatMath.Remark(atGate, false) == "这一格是怪物突击门，选了怪物会换到它那一格。怪物的技能和新出现的怪物不算在内。", LandingThreatMath.Remark(atGate, false));

            // Case 86: "No fight when others come past": nobody fights, but what does harm in passing still does
            var floatingPlayers = new List<CandidatePlayer>
            {
                new CandidatePlayer(100L, 12, 0f, false, 0, true, true, true) { IsPassedInPeace = true },
                new CandidatePlayer(200L, 5, 0f, false, 1, true, true, true),
            };
            LandingThreatResult Float(int hero, int node, long who = 100L) => LandingThreatMath.EvaluateLandingTile(line12, null, floatingPlayers, who, node,
                new List<LandingMonsterActor> { new LandingMonsterActor { MonsterId = 9030L, HeroId = hero, Name = "怪", CurrentNode = 0, ForwardSteps = new[] { 1 } } });
            AssertCheck("Case 86: 飘浮、交战回避时怪物经过不打，说明状态消失以后会变；狂躁红灵(1008)、糖果皮纳塔(1040)照样提醒",
                Float(1003, 3).TargetUntargetable && Float(1003, 3).Threats.Count == 0 &&
                LandingThreatMath.Title(Float(1003, 3)) == "停在这一格，不会被怪物挑战" &&
                LandingThreatMath.Remark(Float(1003, 3), false) == "不能被挑战的状态消失以后，结果会变。怪物的技能不算在内。" &&
                Float(1008, 3).Percent == 100 && Float(1040, 3).Percent == 100,
                Describe(Float(1003, 3)) + " / " + Describe(Float(1008, 3)));

            // Case 87: They do not shield whoever stands behind them
            floatingPlayers[0] = new CandidatePlayer(100L, 2, 0f, false, 0, true, true, true) { IsPassedInPeace = true };
            AssertCheck("Case 87: 飘浮的人不挡路，后面的队友照样会被打到",
                Float(1003, 5, 200L).Percent == 60 && !Float(1003, 5, 200L).TargetUntargetable, Describe(Float(1003, 5, 200L)));

            // Case 88: The badge and the landing note look as far as each other
            bool sameRange = true;
            foreach (int extra in new[] { -12, -9, -2, 0, 2 })
            {
                int reach = MonsterTargetPreview.Budget(1006, -1, true, extra);
                slowMonster[0].ExtraMovePoint = extra;
                for (int node = 1; node <= 12; node++)
                    sameRange &= (LandingThreatMath.EvaluateLandingTile(line12, null, singlePlayer, 100L, node, slowMonster).Threats.Count == 1) == (node <= reach);
            }
            AssertCheck("Case 88: 名牌投骰前推演的格数和落点预告最远能到的格数一致，带上移动加减", sameRange, "reach");

            // Case 89: How many problem students the officer needs before it challenges them all
            var lockdown = new[] { 2101001, 3, 500, 2 };
            AssertCheck("Case 89: 戒严(101812)要 3 个问题学生，生命值低于一半时 2 个，读不到就不算",
                LandingThreatMath.LockdownNeed(lockdown, 100, 100) == 3 && LandingThreatMath.LockdownNeed(lockdown, 50, 100) == 3 &&
                LandingThreatMath.LockdownNeed(lockdown, 49, 100) == 2 && LandingThreatMath.LockdownNeed(null, 10, 100) == 0 &&
                LandingThreatMath.LockdownNeed(new[] { 2101001, 3 }, 10, 100) == 0 && LandingThreatMath.LockdownNeed(lockdown, 10, 0) == 0, "need");

            // Case 90: No way leads to tile 12, but the officer needs none
            CandidatePlayer Pupil(long id, int node, bool student, bool card = false) =>
                new CandidatePlayer(id, node, 0f, false, (int)id, true, true, true) { IsProblemStudent = student, WillBeBlamed = card };
            LandingThreatResult Lockdown(int need, params CandidatePlayer[] pupils) => LandingThreatMath.EvaluateLandingTile(line12, null, pupils, 1L, 12,
                new List<LandingMonsterActor> { new LandingMonsterActor { MonsterId = 9031L, HeroId = 1018, Name = "学院安全官", CurrentNode = 0, ForwardSteps = new[] { 1 }, LockdownNeed = need, HasAttackedThisTurn = true } });
            var enough = Lockdown(3, Pupil(1, 5, true), Pupil(2, 6, true), Pupil(3, 7, false, true));
            var more = Lockdown(2, Pupil(1, 5, false, true), Pupil(2, 6, true), Pupil(3, 7, true));
            AssertCheck("Case 90: 自己是问题学生且人数够，写安全官会远程挑战，不写怪物打不到；刚好够数时写可能",
                enough.Lockdown == LandingLockdown.Maybe && more.Lockdown == LandingLockdown.Sure &&
                LandingThreatMath.Title(more) == "停在这一格，会被安全官远程挑战" && LandingThreatMath.Title(enough) == "停在这一格，可能会被安全官远程挑战" &&
                LandingThreatMath.FromAfar(more, true) == "安全官回合结束时会远程挑战你。" && LandingThreatMath.FromAfar(enough, false) == "安全官回合结束时可能会远程挑战队友。" &&
                LandingThreatMath.Remark(more, false) == "怪物的其他技能和新出现的怪物不算在内。" &&
                !LandingThreatMath.FormatSummaryOverview(new[] { more, enough }, null).Contains("怪物打不到"),
                LandingThreatMath.Title(more) + " / " + LandingThreatMath.Title(enough));

            // Case 91: Everybody else is left alone by it
            var gone = Pupil(3, 7, true);
            gone.IsAlive = false;
            var hidden = Pupil(1, 5, true);
            hidden.IsUntargetable = true;
            var floating = Pupil(1, 5, true);
            floating.IsPassedInPeace = true;
            AssertCheck("Case 91: 自己不是问题学生、人数不够、没有这个技能、不能被挑战时都不提戒严",
                Lockdown(2, Pupil(1, 5, false), Pupil(2, 6, true), Pupil(3, 7, true)).Lockdown == LandingLockdown.None &&
                Lockdown(3, Pupil(1, 5, true), Pupil(2, 6, true), gone).Lockdown == LandingLockdown.None &&
                Lockdown(0, Pupil(1, 5, true), Pupil(2, 6, true), Pupil(3, 7, true)).Lockdown == LandingLockdown.None &&
                Lockdown(2, hidden, Pupil(2, 6, true), Pupil(3, 7, true)).Lockdown == LandingLockdown.None &&
                Lockdown(2, floating, Pupil(2, 6, true), Pupil(3, 7, true)).Lockdown == LandingLockdown.Maybe &&
                LandingThreatMath.FromAfar(land31, true) == "" && LandingThreatMath.Title(Lockdown(3, Pupil(1, 5, true))) == "停在这一格，怪物打不到", "lockdown");

            // Case 92: With others that walk there the number is only the least it can be
            var pupilsHere = new List<CandidatePlayer> { Pupil(1, 5, true), Pupil(2, 9, true), Pupil(3, 10, true) };
            var walks = LandingThreatMath.EvaluateLandingTile(line12, null, pupilsHere, 1L, 4,
                new List<LandingMonsterActor> { new LandingMonsterActor { MonsterId = 9032L, HeroId = 1018, Name = "学院安全官", CurrentNode = 0, ForwardSteps = new[] { 1 }, LockdownNeed = 2 } });
            AssertCheck("Case 92: 走得到又会戒严时写“至少”，远程挑战只写可能：先被它走过来打了就不再是问题学生",
                walks.Percent == 70 && walks.Lockdown == LandingLockdown.Maybe && LandingThreatMath.Title(walks) == "停在这一格，被打的可能性至少是 70%" && LandingThreatMath.Remark(walks, false) == "怪物的其他技能不算在内。", Describe(walks));
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        private static string Describe(LandingThreatResult result)
        {
            var text = new System.Text.StringBuilder().Append(result.Percent).Append('%').Append(result.AnyUnsure ? " unsure" : "");
            foreach (var t in result.Threats)
                text.AppendFormat(" [{0} d={1} p={2:0.###}{3}{4}]", t.MonsterName, t.Distance, t.Chance, t.Unsure ? " unsure" : "", t.ByChance ? " chance" : "");
            return text.ToString();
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
