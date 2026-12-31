using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// 怪物索敌与路径预测判定原因 (Phase 2D-5B)
    /// 明确分层：
    /// PROVEN GAME FACTS: 有向图、地块邻接、角色类型
    /// USER RULE MODEL: 有限步数、距离优先、位置靠前、红>蓝>绿分支决胜
    /// </summary>
    public enum PredictionReason
    {
        /// <summary>唯一最短图拓扑距离目标</summary>
        NearestTarget,

        /// <summary>距离并列，基于位置最靠前 (FrontMost / RouteProgress) 决胜</summary>
        FrontMostTieBreak,

        /// <summary>距离与位置均并列，基于房间玩家 Slot 保底决胜</summary>
        SlotTieBreak,

        /// <summary>等价候选路径在交叉路口由 红 > 黄 > 绿 分支优先级决胜</summary>
        BranchPriorityTieBreak,

        /// <summary>特殊机制锁定（嘲讽 / BossTargetId / 典狱长与看守罪证追击）</summary>
        SpecialTargetLock,

        /// <summary>怪物本回合已攻击过玩家，按内置路线继续移动</summary>
        DefaultRouteAlreadyAttacked,

        /// <summary>索敌步数范围内无存活可达目标，按内置路线继续移动</summary>
        DefaultRouteNoTarget,

        /// <summary>未决 (缺少搜索范围或路口映射)</summary>
        Unresolved
    }

    /// <summary>
    /// 预测置信度分级 (Phase 2D-5B)
    /// 严禁将所有预测声称为 Exact Server AI
    /// </summary>
    public enum PredictionConfidence
    {
        /// <summary>高置信度：唯一最近目标、实测 99%+ 分叉决胜或已攻击/无目标沿内置路线</summary>
        High,

        /// <summary>中置信度：触发了 Slot 顺位决胜或特殊怪机制推演</summary>
        Medium,

        /// <summary>低置信度：触发了分支默认顺位或同距双路/全员在身后随机分叉</summary>
        Low,

        /// <summary>未决：必要参数未知</summary>
        Unresolved
    }

    /// <summary>
    /// 交叉路口分支颜色优先级（全量 43,698 条录像实测核验：严格对齐官方 AdjacencyLandIds 顺位）
    /// RED (0, 第1优先) > YELLOW/BLUE (1, 第2优先) > GREEN (2, 第3优先) > FOURTH (3, 四岔路第4优先)
    /// </summary>
    public enum BranchColor
    {
        Red = 0,
        Yellow = 1,
        Blue = 1,
        Green = 2,
        Fourth = 3,
        None = -1
    }

    /// <summary>
    /// 交叉路口单点分支映射项（支持 3 岔口与 4 岔口）
    /// 严格基于真实 NodeId，严禁使用屏幕坐标
    /// </summary>
    public struct BranchPriorityEntry
    {
        public int RedNextNode;
        public int BlueNextNode;
        public int GreenNextNode;
        public int FourthNextNode;

        /// <summary>第 2 优先（黄色出口，与历史 BlueNextNode 同位兼容）</summary>
        public int YellowNextNode
        {
            get { return BlueNextNode; }
            set { BlueNextNode = value; }
        }

        public BranchPriorityEntry(int red, int yellowOrBlue, int green)
            : this(red, yellowOrBlue, green, -1)
        {
        }

        public BranchPriorityEntry(int red, int yellowOrBlue, int green, int fourth)
        {
            RedNextNode = red;
            BlueNextNode = yellowOrBlue;
            GreenNextNode = green;
            FourthNextNode = fourth;
        }

        public int GetPriority(int nextNodeId)
        {
            if (RedNextNode >= 0 && nextNodeId == RedNextNode) return 0;
            if (BlueNextNode >= 0 && nextNodeId == BlueNextNode) return 1;
            if (GreenNextNode >= 0 && nextNodeId == GreenNextNode) return 2;
            if (FourthNextNode >= 0 && nextNodeId == FourthNextNode) return 3;
            return 999;
        }

        public BranchColor GetColor(int nextNodeId)
        {
            int p = GetPriority(nextNodeId);
            switch (p)
            {
                case 0: return BranchColor.Red;
                case 1: return BranchColor.Yellow;
                case 2: return BranchColor.Green;
                case 3: return BranchColor.Fourth;
                default: return BranchColor.None;
            }
        }

        public List<int> GetOrderedExits()
        {
            var list = new List<int>(4);
            if (RedNextNode >= 0) list.Add(RedNextNode);
            if (BlueNextNode >= 0 && !list.Contains(BlueNextNode)) list.Add(BlueNextNode);
            if (GreenNextNode >= 0 && !list.Contains(GreenNextNode)) list.Add(GreenNextNode);
            if (FourthNextNode >= 0 && !list.Contains(FourthNextNode)) list.Add(FourthNextNode);
            return list;
        }
    }

    /// <summary>
    /// 单次分叉路口推演摘要（用于调试、详情卡与地图可视化）
    /// </summary>
    public struct ForkDecisionSummary
    {
        public int ForkNodeId;
        public int FromNodeId;
        public int ChosenExitNodeId;
        public BranchColor ChosenColor;
        public long TargetPlayerId;
        public int TargetDistance;
        public bool IsTurnStartDefault;
        public bool IsOnForkPostBattleDefault;
        public bool IsSlotTieBreak;
        public bool IsSameTargetRandomTie;
        public bool IsAllBehindRandom;
        public string Note;
    }

    /// <summary>
    /// 候选玩家输入结构
    /// </summary>
    public struct CandidatePlayer
    {
        public long PlayerId;
        public int NodeId;
        public float RouteProgress;
        public bool RouteProgressKnown;
        public int Slot;
        public bool SlotKnown;
        public bool IsAlive;
        public bool IsValid;
        public int CrimeNum;
        public bool IsProblemStudent;
        // Holds the card for which the officer (1018) makes everybody a problem student before it moves.
        public bool WillBeBlamed;
        public bool IsUntargetable;
        public bool IsTauntingMonster;
        // Carries the mark (Buff 10470101) that the mandarin duck goes after.
        public bool IsPairMarked;
        // Whoever comes past starts no fight (MonsterTargetMath.PassedInPeace). It may still steer there.
        public bool IsPassedInPeace;

        internal bool IsStudentForOfficer => IsProblemStudent || WillBeBlamed;

        internal void ReadBattleState(int? liveCrime, bool? liveNotSelectable,
            int initialCrime, bool initialNotSelectable)
        {
            CrimeNum = liveCrime ?? initialCrime;
            IsUntargetable = liveNotSelectable ?? initialNotSelectable;
        }

        public CandidatePlayer(long playerId, int nodeId, float routeProgress, bool routeProgressKnown, int slot, bool slotKnown, bool isAlive, bool isValid)
            : this(playerId, nodeId, routeProgress, routeProgressKnown, slot, slotKnown, isAlive, isValid, 0, false, false, false)
        {
        }

        public CandidatePlayer(long playerId, int nodeId, float routeProgress, int slot, bool isAlive, bool isValid)
            : this(playerId, nodeId, routeProgress, true, slot, true, isAlive, isValid, 0, false, false, false)
        {
        }

        public CandidatePlayer(
            long playerId,
            int nodeId,
            float routeProgress,
            bool routeProgressKnown,
            int slot,
            bool slotKnown,
            bool isAlive,
            bool isValid,
            int crimeNum,
            bool isProblemStudent,
            bool isUntargetable,
            bool isTauntingMonster)
        {
            PlayerId = playerId;
            NodeId = nodeId;
            RouteProgress = routeProgress;
            RouteProgressKnown = routeProgressKnown;
            Slot = slot;
            SlotKnown = slotKnown;
            IsAlive = isAlive;
            IsValid = isValid;
            CrimeNum = crimeNum;
            IsProblemStudent = isProblemStudent;
            IsUntargetable = isUntargetable;
            IsTauntingMonster = isTauntingMonster;
        }
    }

    /// <summary>
    /// 纯计算索敌预测输入
    /// </summary>
    public struct TargetPredictionInput
    {
        public long MonsterId;
        public int MonsterHeroId;
        public bool WardenRevealed;
        // The guard (1068) and the referee (1061) attack anybody once they have been provoked.
        public bool Provoked;
        public IReadOnlyList<int> MoveSegment;
        public int MoveCursor;
        public long BossTargetPlayerId;
        public int CurrentNode;
        public int PostMoveNode;
        public bool PostMoveNodeKnown;
        public bool HasAttackedThisTurn;
        public bool HasAttackedKnown;
        public bool AttackedOnCurrentFork;
        public int SearchRange;
        public bool SearchRangeKnown;
        public bool DefaultRouteKnown;
        public bool GraphKnown;
        public bool MonsterNodeKnown;
        public bool PlayersKnown;
        public IReadOnlyList<CandidatePlayer> Players;
        public IReadOnlyDictionary<int, List<int>> GraphEdges;
        public IReadOnlyDictionary<int, BranchPriorityEntry> BranchPriorities;
        public IReadOnlyList<int> DefaultRoute;
    }

    /// <summary>
    /// 索敌预测结果
    /// </summary>
    public struct MonsterTargetPrediction
    {
        public long MonsterId;
        public long TargetPlayerId;
        public int TargetNodeId;
        public int CurrentNodeId;
        public int PostMoveNodeId;
        public int Distance;
        public List<int> Path;
        public PredictionReason Reason;
        public PredictionConfidence Confidence;
        public string Details;
    }
}
