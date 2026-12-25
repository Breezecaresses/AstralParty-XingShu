using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using party.model;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Standalone official module `landing-threat-count` (落点受击预警):
    /// Reads the player's live pathfinding final destination tiles from <see cref="RoadLineManager"/>
    /// (and optionally remote/fixed dice selection in <see cref="CardWindow"/>), runs counterfactual
    /// monster targeting simulation (<see cref="LandingThreatMath"/>) for each candidate landing tile,
    /// and renders crisp threat-count badges ("0怪 安全" / "2怪可打 · 3格" / "1~2怪") directly on each
    /// final landing tile with expandable hover detail.
    /// Pure read-only local overlay — zero network modification and zero IL patches required.
    /// </summary>
    public sealed class LandingThreatRuntime : MonoBehaviour
    {
        private sealed class LandingTargetEntry
        {
            public int NodeId;
            public int TotalStep;
            public bool NativeHovered;
        }

        private sealed class BadgeVisual
        {
            public GGraph OuterBg;
            public GGraph InnerBg;
            public GGraph Dot;
            public GTextField Label;
            public int NodeId = -1;
            public Vector3 WorldPos;
            public bool HasWorldPos;
            public float Width;
            public float Height;
            public LandingThreatResult Result;
            public string LastStyleSig = "";
        }

        private static readonly FieldInfo RoadRunningCharField = typeof(RoadLineManager).GetField(
            "_RunningCharacter", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo RoadStopEffectsField = typeof(RoadLineManager).GetField(
            "stopEffects", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo RoadSearchTerminalsField = typeof(RoadLineManager).GetField(
            "_SearchTerminals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo StopEffectWalkField = typeof(StopEffectData).GetField(
            "WalkStopEffect", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo WalkSelectedLandField = typeof(WalkStopEffect).GetField(
            "_SelectedLand", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly HashSet<int> UntargetableBuffIds = new HashSet<int>
        {
            20000,    // 无敌
            1030101,  // 铁壁（无法被挑战）
            1030201,  // 遮蔽气息（无法被挑战）
            1270202,  // 隐匿（无法被挑战）
            10331101, // 深度改造（无法被攻击或选中）
        };
        private const int BuffIdTaunt = 10011;            // 嘲讽
        private const int BuffIdProblemStudent = 2101001; // 问题学生
        private const int BuffIdPairMark = 10470101;      // 鸳鸯连理

        private const double RecalcInterval = 0.14;
        private const int MaxRenderedTargets = 24;

        private static LandingThreatRuntime _instance;

        private bool _enabled = XingShuConfigKeys.LandingThreatEnabledDefault;
        private bool _onlySelf = XingShuConfigKeys.LandingThreatOnlySelfDefault;
        private bool _showOnRemoteDice = XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault;
        private bool _includeMonsterSpeed = XingShuConfigKeys.LandingThreatIncludeSpeedDefault;
        private bool _showDistance = XingShuConfigKeys.LandingThreatShowDistanceDefault;
        private bool _showHoverDetail = XingShuConfigKeys.LandingThreatShowHoverDetailDefault;
        private int _maxDiceBudget = XingShuConfigKeys.LandingThreatMaxBudgetDefault;
        private float _badgeScale = XingShuConfigKeys.LandingThreatScaleDefault;
        private float _badgeOffsetY = XingShuConfigKeys.LandingThreatOffsetYDefault;

        private object _room;
        private double _nextRecalcReal;
        private double _nextErrorLogReal;
        private string _lastTargetSig = "";
        private string _summary = "等待进入 PVE 对局";

        private readonly List<BadgeVisual> _pool = new List<BadgeVisual>(12);
        private int _activeVisualCount;
        private readonly List<LandingThreatResult> _latestResults = new List<LandingThreatResult>(12);
        private readonly Dictionary<int, string> _tileNameCache = new Dictionary<int, string>();
        private readonly MonsterAttackWindow _attack = new MonsterAttackWindow();

        // Reusable hover detail card
        private GGraph _detailOuter;
        private GGraph _detailInner;
        private GTextField _detailText;
        private string _lastDetailText = "";

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatEnabled, XingShuConfigKeys.LandingThreatEnabledDefault);

        internal static bool OnlySelf => _instance != null
            ? _instance._onlySelf
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatOnlySelf, XingShuConfigKeys.LandingThreatOnlySelfDefault);

        internal static bool ShowOnRemoteDice => _instance != null
            ? _instance._showOnRemoteDice
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowOnRemoteDice, XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);

        internal static bool IncludeMonsterSpeed => _instance != null
            ? _instance._includeMonsterSpeed
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatIncludeSpeed, XingShuConfigKeys.LandingThreatIncludeSpeedDefault);

        internal static bool ShowDistance => _instance != null
            ? _instance._showDistance
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowDistance, XingShuConfigKeys.LandingThreatShowDistanceDefault);

        internal static bool ShowHoverDetail => _instance != null
            ? _instance._showHoverDetail
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, XingShuConfigKeys.LandingThreatShowHoverDetailDefault);

        internal static int MaxDiceBudget => _instance != null
            ? _instance._maxDiceBudget
            : ClampBudget(XingShuConfigService.GetInt(XingShuConfigKeys.LandingThreatMaxBudget, XingShuConfigKeys.LandingThreatMaxBudgetDefault));

        internal static float BadgeScale => _instance != null
            ? _instance._badgeScale
            : XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatScale, XingShuConfigKeys.LandingThreatScaleDefault,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);

        internal static float BadgeOffsetY => _instance != null
            ? _instance._badgeOffsetY
            : XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatOffsetY, XingShuConfigKeys.LandingThreatOffsetYDefault,
                XingShuConfigKeys.LandingThreatOffsetYMin, XingShuConfigKeys.LandingThreatOffsetYMax);

        internal static string Summary => _instance == null ? "等待落点受击预警初始化" : _instance._summary;

        public static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(LandingThreatRuntime))) return;
            if (host != null && host.GetComponent<LandingThreatRuntime>() == null)
            {
                host.AddComponent<LandingThreatRuntime>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.LandingThreat",
                    "落点受击预警",
                    () => SetEnabled(!IsEnabled),
                    35,
                    "在玩家最终寻路落点实时显示有多少只怪能打到你",
                    "落点",
                    () => IsEnabled);
            }
            catch { }
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._enabled = value;
                _instance.InvalidateNow();
                if (!value) _instance.HideAllVisuals();
            }
        }

        internal static void SetOnlySelf(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatOnlySelf, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._onlySelf = value; _instance.InvalidateNow(); }
        }

        internal static void SetShowOnRemoteDice(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatShowOnRemoteDice, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._showOnRemoteDice = value; _instance.InvalidateNow(); }
        }

        internal static void SetIncludeMonsterSpeed(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatIncludeSpeed, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._includeMonsterSpeed = value; _instance.InvalidateNow(); }
        }

        internal static void SetShowDistance(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatShowDistance, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._showDistance = value; _instance.InvalidateNow(); }
        }

        internal static void SetShowHoverDetail(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._showHoverDetail = value;
                if (!value) _instance.HideDetailCard();
            }
        }

        internal static void SetMaxDiceBudget(int steps)
        {
            int clamped = ClampBudget(steps);
            XingShuConfigService.SetInt(XingShuConfigKeys.LandingThreatMaxBudget, clamped);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._maxDiceBudget = clamped; _instance.InvalidateNow(); }
        }

        internal static void SetBadgeScale(float scale)
        {
            float clamped = Mathf.Clamp(scale, XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.LandingThreatScale, clamped,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._badgeScale = clamped; _instance.InvalidateNow(); }
        }

        internal static void SetBadgeOffsetY(float offsetY)
        {
            float clamped = Mathf.Clamp(offsetY, XingShuConfigKeys.LandingThreatOffsetYMin, XingShuConfigKeys.LandingThreatOffsetYMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.LandingThreatOffsetY, clamped,
                XingShuConfigKeys.LandingThreatOffsetYMin, XingShuConfigKeys.LandingThreatOffsetYMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._badgeOffsetY = clamped; }
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.LandingThreatEnabledDefault);
            SetOnlySelf(XingShuConfigKeys.LandingThreatOnlySelfDefault);
            SetShowOnRemoteDice(XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);
            SetIncludeMonsterSpeed(XingShuConfigKeys.LandingThreatIncludeSpeedDefault);
            SetShowDistance(XingShuConfigKeys.LandingThreatShowDistanceDefault);
            SetShowHoverDetail(XingShuConfigKeys.LandingThreatShowHoverDetailDefault);
            SetMaxDiceBudget(XingShuConfigKeys.LandingThreatMaxBudgetDefault);
            SetBadgeScale(XingShuConfigKeys.LandingThreatScaleDefault);
            SetBadgeOffsetY(XingShuConfigKeys.LandingThreatOffsetYDefault);
        }

        private static int ClampBudget(int steps)
        {
            if (steps < LandingThreatMath.MinBudgetSteps) return LandingThreatMath.MinBudgetSteps;
            if (steps > LandingThreatMath.MaxBudgetSteps) return LandingThreatMath.MaxBudgetSteps;
            return steps;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadPrefs();
            Debug.Log("[XingShu Targeting] 落点受击预警模块已初始化 (landing-threat-count)");
        }

        private void OnDestroy()
        {
            DisposeAllVisuals();
            if (_instance == this) _instance = null;
        }

        private void LoadPrefs()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatEnabled, XingShuConfigKeys.LandingThreatEnabledDefault);
            _onlySelf = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatOnlySelf, XingShuConfigKeys.LandingThreatOnlySelfDefault);
            _showOnRemoteDice = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowOnRemoteDice, XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);
            _includeMonsterSpeed = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatIncludeSpeed, XingShuConfigKeys.LandingThreatIncludeSpeedDefault);
            _showDistance = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowDistance, XingShuConfigKeys.LandingThreatShowDistanceDefault);
            _showHoverDetail = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, XingShuConfigKeys.LandingThreatShowHoverDetailDefault);
            _maxDiceBudget = ClampBudget(XingShuConfigService.GetInt(XingShuConfigKeys.LandingThreatMaxBudget, XingShuConfigKeys.LandingThreatMaxBudgetDefault));
            _badgeScale = XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatScale, XingShuConfigKeys.LandingThreatScaleDefault,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
            _badgeOffsetY = XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatOffsetY, XingShuConfigKeys.LandingThreatOffsetYDefault,
                XingShuConfigKeys.LandingThreatOffsetYMin, XingShuConfigKeys.LandingThreatOffsetYMax);
        }

        private void InvalidateNow()
        {
            _nextRecalcReal = 0.0;
            _lastTargetSig = "";
            for (int i = 0; i < _pool.Count; i++)
            {
                _pool[i].LastStyleSig = "";
            }
        }

        private void Update()
        {
            if (!_enabled || !LauncherModules.CanLoad(nameof(LandingThreatRuntime))) return;
            try { ObserveMonsterAttackWindow(); } catch { }
        }

        private void LateUpdate()
        {
            if (!LauncherModules.CanLoad(nameof(LandingThreatRuntime)))
            {
                DisposeAllVisuals();
                return;
            }

            if (!_enabled)
            {
                HideAllVisuals();
                _summary = "落点受击预警已关闭（可在功能中心或悬浮球中重新开启）";
                return;
            }

            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                HideAllVisuals();
                double now = ThinkingClock.RealSeconds();
                if (now >= _nextErrorLogReal)
                {
                    _nextErrorLogReal = now + 10.0;
                    XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[LandingThreat] LateUpdate error: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        private void ObserveMonsterAttackWindow()
        {
            if (!HandCardDisplayManager.IsPVEMode() || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (!ReferenceEquals(_room, room))
            {
                _attack.Clear();
                _tileNameCache.Clear();
                _room = room;
            }
            if (room == null || logic.battle?.PlayerDatas == null) return;
            long turn = PveTurnContext.CurrentPlayerId();
            _attack.ObserveTurn(room.Round, turn);
            var fight = logic.fight?.battleFightData;
            if (fight == null || fight.isEnd || fight.attackerInfo == null || fight.attackerInfo.PlayerId != turn) return;
            var data = logic.battle.PlayerDatas;
            for (int i = 0; i < data.Count; i++)
            {
                var monster = data[i];
                if (monster?.player != null && monster.player.Id == turn && monster.characterType == CharacterType.Monster)
                {
                    int attackNode = monster.CharacterInst?.standLand != null ? monster.CharacterInst.standLand.Id : monster.player.NodeId;
                    _attack.ObserveAttack(turn, attackNode);
                    break;
                }
            }
        }

        private void Tick()
        {
            if (!SimpleSingletonProvider<SceneManager>.hasInstance
                || SimpleSingletonProvider<SceneManager>.inst.currentType == null
                || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
                || !SimpleSingletonProvider<GameLogicManager>.hasInstance
                || !SimpleSingletonProvider<LandManager>.hasInstance)
            {
                ClearActiveState("等待进入 PVE 对局");
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || logic.battle?.PlayerDatas == null)
            {
                ClearActiveState("等待进入 PVE 对局");
                return;
            }

            if (!HandCardDisplayManager.IsPVEMode())
            {
                ClearActiveState("当前非 PVE 合作模式（仅在 PVE 怪物对局中生效）");
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;
            if (inCombat)
            {
                HideAllVisuals();
                return;
            }

            var landMgr = SimpleSingletonProvider<LandManager>.inst;
            var nodeDict = landMgr?.NodeDict;
            if (nodeDict == null || nodeDict.Count == 0)
            {
                ClearActiveState("等待地图格点加载");
                return;
            }

            var self = logic.battle.GetSelfPlayerData();
            long selfId = self?.player != null ? self.player.Id : 0L;

            long actorId = 0L;
            string sourceLabel = "";
            bool isRemoteDiceSource = false;
            var targets = new List<LandingTargetEntry>(8);

            // Priority 1: Native pathfinding final landing tiles from Core.RoadLineManager
            if (!TryCollectRoadLineTargets(selfId, targets, out actorId, out sourceLabel))
            {
                // Priority 2: Remote dice / skill fixed-point preview (CardWindow com_SelectPoint)
                if (_showOnRemoteDice && ui != null)
                {
                    if (TryCollectRemoteDiceTargets(ui, logic.battle, nodeDict, self, targets, out sourceLabel))
                    {
                        actorId = selfId;
                        isRemoteDiceSource = true;
                    }
                }
            }

            if (targets.Count == 0 || actorId == 0L)
            {
                if (_activeVisualCount > 0 || _latestResults.Count > 0)
                {
                    HideAllVisuals();
                    _latestResults.Clear();
                    _lastTargetSig = "";
                }
                _summary = LandingThreatMath.FormatSummaryOverview(null, "", _maxDiceBudget, _includeMonsterSpeed);
                return;
            }

            int nativeHoveredNode = -1;
            var sigSb = new StringBuilder(64);
            sigSb.Append(actorId).Append('|').Append(isRemoteDiceSource ? 'R' : 'P').Append('|');
            for (int i = 0; i < targets.Count; i++)
            {
                if (i > 0) sigSb.Append(',');
                sigSb.Append(targets[i].NodeId).Append(':').Append(targets[i].TotalStep);
                if (targets[i].NativeHovered) nativeHoveredNode = targets[i].NodeId;
            }
            string targetSig = sigSb.ToString();

            double now = ThinkingClock.RealSeconds();
            if (targetSig != _lastTargetSig || now >= _nextRecalcReal)
            {
                _lastTargetSig = targetSig;
                _nextRecalcReal = now + RecalcInterval;
                RecomputeThreats(logic.battle, room.Round, nodeDict, actorId, targets, sourceLabel, isRemoteDiceSource);
            }

            UpdateScreenPositionsAndHover(nodeDict, nativeHoveredNode, isRemoteDiceSource);
        }

        private bool TryCollectRoadLineTargets(long selfId, List<LandingTargetEntry> output, out long actorId, out string sourceLabel)
        {
            actorId = 0L;
            sourceLabel = "";
            if (!SimpleSingletonProvider<RoadLineManager>.hasInstance) return false;
            var rlm = SimpleSingletonProvider<RoadLineManager>.inst;
            if (rlm == null || RoadRunningCharField == null) return false;

            var runningChar = RoadRunningCharField.GetValue(rlm) as global::Core.Unit.Character;
            if (runningChar == null || runningChar.player == null) return false;
            if (runningChar.player.characterType != CharacterType.Hero) return false;

            long runningId = runningChar.player.Id;
            if (runningId == 0L) return false;
            if (_onlySelf && selfId != 0L && runningId != selfId) return false;

            var stopList = RoadStopEffectsField?.GetValue(rlm) as IList;
            if (stopList == null || stopList.Count == 0)
            {
                // Brief 1-2 frame fallback while CreateEffect async spawns 3D landing VFX
                if (runningChar.canStep > 0)
                {
                    stopList = RoadSearchTerminalsField?.GetValue(rlm) as IList;
                }
            }
            if (stopList == null || stopList.Count == 0) return false;

            var seen = new HashSet<int>();
            for (int i = 0; i < stopList.Count && output.Count < MaxRenderedTargets; i++)
            {
                var sed = stopList[i] as StopEffectData;
                if (sed == null || sed.Terminal < 0 || !seen.Add(sed.Terminal)) continue;

                bool hovered = false;
                try
                {
                    var wse = StopEffectWalkField?.GetValue(sed) as WalkStopEffect;
                    if (wse != null && WalkSelectedLandField != null)
                    {
                        var selLand = WalkSelectedLandField.GetValue(wse) as UnitLand;
                        if (selLand != null && selLand.Id == sed.Terminal) hovered = true;
                    }
                }
                catch { }

                output.Add(new LandingTargetEntry
                {
                    NodeId = sed.Terminal,
                    TotalStep = sed.TotalStep,
                    NativeHovered = hovered,
                });
            }

            if (output.Count == 0) return false;
            actorId = runningId;
            sourceLabel = runningId == selfId ? "官方寻路落点" : ("队友寻路 · " + runningChar.player.GetNick());
            return true;
        }

        private bool TryCollectRemoteDiceTargets(
            UIManager uiMgr,
            BattleLogic battle,
            Dictionary<int, UnitLand> nodeDict,
            BattlePlayerData self,
            List<LandingTargetEntry> output,
            out string sourceLabel)
        {
            sourceLabel = "";
            if (self == null || self.CharacterInst == null || self.CharacterInst.standLand == null) return false;

            CardWindow cardWindow = ShownNativeWindows.Find<CardWindow>(uiMgr);
            if (cardWindow == null || cardWindow.isDisposed || !cardWindow.isShowing
                || NativeHideUiHelper.IsWindowInHideUi(cardWindow))
            {
                return false;
            }

            var ui = cardWindow.contentPane as UICardWindow;
            var selectPoint = ui?.com_UseCard?.com_SelectPoint;
            var listDice = selectPoint?.list_DiceNum;
            if (ui == null || ui.isDisposed
                || ui.showContent == null || ui.showContent.selectedIndex != 1
                || ui.com_UseCard == null || ui.com_UseCard.type == null || ui.com_UseCard.type.selectedIndex != 3
                || selectPoint == null || selectPoint.isDisposed
                || listDice == null || listDice.isDisposed || listDice.numItems <= 0)
            {
                return false;
            }

            int maxPoint = listDice.numItems;
            int hoveredDice = DetectHoveredRemoteDice(listDice, maxPoint);
            int selectedDice = DetectSelectedRemoteDice(listDice, maxPoint);
            int activeDice = hoveredDice > 0 ? hoveredDice : selectedDice;

            var adjacency = BuildActiveAdjacency(nodeDict);
            int startNode = self.CharacterInst.standLand.Id;
            if (!adjacency.ContainsKey(startNode)) return false;

            List<int> firstForward = null;
            try { firstForward = MonsterTargetContext.ExtractForwardSteps(self, adjacency); } catch { }
            if ((firstForward == null || firstForward.Count == 0) && self.CharacterInst.fromLandId >= 0)
            {
                try
                {
                    var cand = self.CharacterInst.standLand.CanSelectedLandId(self.CharacterInst.fromLandId);
                    if (cand != null && cand.Count > 0) firstForward = new List<int>(cand);
                }
                catch { }
            }
            if ((firstForward == null || firstForward.Count == 0) && self.player?.FrontIds != null && self.player.FrontIds.Count > 0)
            {
                firstForward = new List<int>(self.player.FrontIds);
            }

            // Remote dice (selectType == 0) and fixed skill dice (selectType == 1) do NOT add ExtraMovePoint.
            var plan = MoveAssistMath.BuildPlan(adjacency, startNode, firstForward, maxPoint, 0);
            if (plan == null || plan.Slots.Count == 0) return false;

            var seen = new HashSet<int>();
            if (activeDice > 0)
            {
                var slot = plan.GetSlot(activeDice);
                if (slot != null)
                {
                    for (int i = 0; i < slot.Outcomes.Count && output.Count < MaxRenderedTargets; i++)
                    {
                        var outc = slot.Outcomes[i];
                        if (outc.LandingNodeId >= 0 && seen.Add(outc.LandingNodeId))
                        {
                            output.Add(new LandingTargetEntry
                            {
                                NodeId = outc.LandingNodeId,
                                TotalStep = outc.EffectiveSteps,
                                NativeHovered = false,
                            });
                        }
                    }
                }
                sourceLabel = "遥控骰子 · " + activeDice + "点";
            }
            else
            {
                for (int s = 0; s < plan.Slots.Count && output.Count < MaxRenderedTargets; s++)
                {
                    var slot = plan.Slots[s];
                    for (int i = 0; i < slot.Outcomes.Count && output.Count < MaxRenderedTargets; i++)
                    {
                        var outc = slot.Outcomes[i];
                        if (outc.LandingNodeId >= 0 && seen.Add(outc.LandingNodeId))
                        {
                            output.Add(new LandingTargetEntry
                            {
                                NodeId = outc.LandingNodeId,
                                TotalStep = outc.EffectiveSteps,
                                NativeHovered = false,
                            });
                        }
                    }
                }
                sourceLabel = "遥控骰子 · 全点数落点";
            }

            return output.Count > 0;
        }

        private static int DetectSelectedRemoteDice(GList listDice, int maxPoint)
        {
            if (listDice == null || listDice.isDisposed) return -1;
            int count = Math.Min(maxPoint, listDice.numChildren);
            for (int i = 0; i < count; i++)
            {
                GObject btn = listDice.GetChildAt(i);
                if (btn != null && !btn.isDisposed && !btn.grayed) return i + 1;
            }
            return -1;
        }

        private static int DetectHoveredRemoteDice(GList listDice, int maxPoint)
        {
            if (XingShuMobileUIHelper.IsMobile || Stage.inst == null) return -1;
            Vector2 pos = Stage.inst.touchPosition;
            int count = Math.Min(maxPoint, listDice.numChildren);
            for (int i = 0; i < count; i++)
            {
                GObject btn = listDice.GetChildAt(i);
                if (btn == null || btn.isDisposed || !btn.visible) continue;
                Vector2 tl = btn.LocalToGlobal(Vector2.zero);
                Vector2 br = btn.LocalToGlobal(new Vector2(btn.width, btn.height));
                float minX = Math.Min(tl.x, br.x);
                float maxX = Math.Max(tl.x, br.x);
                float minY = Math.Min(tl.y, br.y);
                float maxY = Math.Max(tl.y, br.y);
                if (pos.x >= minX && pos.x <= maxX && pos.y >= minY - 140f && pos.y <= maxY)
                {
                    return i + 1;
                }
            }
            return -1;
        }

        private static Dictionary<int, List<int>> BuildActiveAdjacency(Dictionary<int, UnitLand> nodeDict)
        {
            var graph = new Dictionary<int, List<int>>(nodeDict.Count);
            foreach (var kv in nodeDict)
            {
                UnitLand land = kv.Value;
                if (land == null) continue;
                graph[kv.Key] = land.AdjacencyLandIds != null
                    ? new List<int>(land.AdjacencyLandIds)
                    : new List<int>();
            }
            return graph;
        }

        private void RecomputeThreats(
            BattleLogic battle,
            int round,
            Dictionary<int, UnitLand> nodeDict,
            long actorId,
            List<LandingTargetEntry> targets,
            string sourceLabel,
            bool isRemoteDiceSource)
        {
            var graph = BuildActiveAdjacency(nodeDict);
            string _sc, _disp;
            bool _fb;
            var branchPriorities = MonsterBranchProfiles.ResolveForLiveBoard(graph, out _sc, out _disp, out _fb);

            // Pass 1: Build live enriched hero roster
            var data = battle.PlayerDatas;
            var liveHeroes = new List<CandidatePlayer>(4);
            var monsters = new List<LandingMonsterActor>(8);

            for (int i = 0; i < data.Count; i++)
            {
                var bpd = data[i];
                if (bpd?.player == null || bpd.characterType != CharacterType.Hero) continue;

                bool isAlive = bpd.Property != null && bpd.Property.HP != null && bpd.Property.HP.Value > 0;
                int nodeId = bpd.CharacterInst?.standLand != null ? bpd.CharacterInst.standLand.Id : bpd.player.NodeId;
                var cp = new CandidatePlayer(bpd.player.Id, nodeId, 0f, false, bpd.player.Slot, true, isAlive, isAlive && nodeId >= 0);

                var hero = bpd.player.Hero;
                // BattleLogic updates reactive properties independently of the join snapshot.
                // A live zero / false must clear stale data, and HP already filters hospitalized players.
                cp.ReadBattleState(
                    bpd.Property?.CrimeNum?.property?.Value,
                    bpd.Property?.NotSelect?.Value,
                    hero?.CrimeNum ?? 0,
                    hero?.NotSelect ?? false);

                var buffDict = bpd.buffContainer?._buffDict;
                if (buffDict != null && buffDict.Count > 0)
                {
                    foreach (var kv in buffDict)
                    {
                        var buff = kv.Value;
                        if (buff == null) continue;
                        int bid = buff.BuffId;
                        if (bid == BuffIdProblemStudent) cp.IsProblemStudent = true;
                        if (bid == BuffIdPairMark) cp.IsPairMarked = true;
                        if (UntargetableBuffIds.Contains(bid)) cp.IsUntargetable = true;
                    }
                }
                liveHeroes.Add(cp);
            }

            // Pass 2: Build live monster actors after hero marks are populated (needed for TurnsFreely)
            for (int i = 0; i < data.Count; i++)
            {
                var bpd = data[i];
                if (bpd?.player == null || bpd.characterType != CharacterType.Monster) continue;
                if (bpd.player.Hero == null || bpd.Property?.HP == null || bpd.Property.HP.Value <= 0) continue;
                if (bpd.player.Hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster) continue;

                int mNode = bpd.CharacterInst?.standLand != null ? bpd.CharacterInst.standLand.Id : bpd.player.NodeId;
                if (mNode < 0 || !graph.ContainsKey(mNode)) continue;

                int heroId = bpd.player.Hero.HeroId;
                bool wardenRevealed = heroId == MonsterTargetMath.MonsterHeroIdWarden && MonsterCooldownRuntime.IsWardenRevealed(bpd);
                bool provoked = MonsterTargetRuntime.IsProvoked(bpd);

                bool dirInferred = false;
                var fwd = MonsterTargetContext.ExtractForwardSteps(bpd, graph);
                if (fwd == null || fwd.Count == 0)
                {
                    var turnCheck = new TargetPredictionInput
                    {
                        MonsterHeroId = heroId,
                        Players = liveHeroes,
                    };
                    if (MonsterTargetMath.TurnsFreely(turnCheck) &&
                        graph.TryGetValue(mNode, out var around) && around != null && around.Count > 0)
                    {
                        fwd = new List<int>(around);
                    }
                    else
                    {
                        // Conservative fallback if ground arrows are still animating after spawn/reconnect
                        fwd = TryInferMonsterForwardFallback(bpd, mNode, graph);
                        if (fwd != null && fwd.Count > 0) dirInferred = true;
                    }
                }

                List<long> taunts = null;
                var mBuffs = bpd.buffContainer?._buffDict;
                if (mBuffs != null && mBuffs.Count > 0)
                {
                    foreach (var kv in mBuffs)
                    {
                        var buff = kv.Value;
                        if (buff == null || buff.BuffId != BuffIdTaunt || buff.TargetIds == null) continue;
                        for (int t = 0; t < buff.TargetIds.Count; t++)
                        {
                            if (buff.TargetIds[t] > 0)
                            {
                                if (taunts == null) taunts = new List<long>();
                                taunts.Add(buff.TargetIds[t]);
                            }
                        }
                    }
                }

                int extraMove = 0;
                try { extraMove = bpd.Property.ExtraMovePoint; } catch { }

                long mid = bpd.player.Id;
                monsters.Add(new LandingMonsterActor
                {
                    MonsterId = mid,
                    HeroId = heroId,
                    Name = bpd.player.GetNick(),
                    CurrentNode = mNode,
                    BossTargetPlayerId = bpd.player.Hero.BossTargetId,
                    ForwardSteps = fwd,
                    DirectionInferred = dirInferred,
                    TauntTargetIds = taunts,
                    ExtraMovePoint = extraMove,
                    HasAttackedThisTurn = _attack.HasAttacked(mid, round),
                    AttackedOnCurrentFork = _attack.AttackedOnNode(mid, round, mNode),
                    WardenRevealed = wardenRevealed,
                    Provoked = provoked,
                });
            }

            _latestResults.Clear();
            bool compact = isRemoteDiceSource && targets.Count > 4;

            EnsurePoolSize(targets.Count);
            _activeVisualCount = targets.Count;

            for (int i = 0; i < targets.Count; i++)
            {
                var entry = targets[i];
                var res = LandingThreatMath.EvaluateLandingTile(
                    graph,
                    branchPriorities,
                    liveHeroes,
                    actorId,
                    entry.NodeId,
                    monsters,
                    _maxDiceBudget,
                    _includeMonsterSpeed,
                    entry.TotalStep);
                _latestResults.Add(res);

                var vis = _pool[i];
                vis.NodeId = entry.NodeId;
                vis.Result = res;

                if (nodeDict.TryGetValue(entry.NodeId, out var land) && land != null)
                {
                    vis.WorldPos = land.transform.position + Vector3.up * 0.40f;
                    vis.HasWorldPos = true;
                }
                else
                {
                    vis.HasWorldPos = false;
                }

                ApplyBadgeStyle(vis, res, compact);
            }

            for (int i = _activeVisualCount; i < _pool.Count; i++)
            {
                SetBadgeVisible(_pool[i], false);
            }

            _summary = LandingThreatMath.FormatSummaryOverview(_latestResults, sourceLabel, _maxDiceBudget, _includeMonsterSpeed);
        }

        private static List<int> TryInferMonsterForwardFallback(BattlePlayerData monster, int currentNode, Dictionary<int, List<int>> graph)
        {
            if (monster == null || !graph.TryGetValue(currentNode, out var neighbors) || neighbors == null || neighbors.Count == 0)
            {
                return null;
            }

            // 1. Try Character.standLand.CanSelectedLandId(fromLandId)
            var ch = monster.CharacterInst;
            if (ch != null && ch.standLand != null && ch.fromLandId >= 0)
            {
                try
                {
                    var cand = ch.standLand.CanSelectedLandId(ch.fromLandId);
                    if (cand != null && cand.Count > 0)
                    {
                        var valid = new List<int>(cand.Count);
                        for (int i = 0; i < cand.Count; i++)
                        {
                            int n = cand[i];
                            if (n >= 0 && n != currentNode && neighbors.Contains(n) && graph.ContainsKey(n) && !valid.Contains(n))
                            {
                                valid.Add(n);
                            }
                        }
                        if (valid.Count > 0) return valid;
                    }
                }
                catch { }
            }

            // 2. Try server FrontIds validated against live adjacency
            var frontIds = monster.player?.FrontIds;
            if (frontIds != null && frontIds.Count > 0)
            {
                var valid = new List<int>(frontIds.Count);
                for (int i = 0; i < frontIds.Count; i++)
                {
                    int n = frontIds[i];
                    if (n >= 0 && n != currentNode && neighbors.Contains(n) && graph.ContainsKey(n) && !valid.Contains(n))
                    {
                        valid.Add(n);
                    }
                }
                if (valid.Count > 0) return valid;
            }

            return null;
        }

        private void EnsurePoolSize(int needed)
        {
            if (GRoot.inst == null) return;
            while (_pool.Count < needed)
            {
                var outer = new GGraph { name = "XINGSHU_LandingThreat_Outer", touchable = false, sortingOrder = 160 };
                var inner = new GGraph { name = "XINGSHU_LandingThreat_Inner", touchable = false, sortingOrder = 161 };
                var dot = new GGraph { name = "XINGSHU_LandingThreat_Dot", touchable = false, sortingOrder = 162 };
                var label = new GTextField
                {
                    name = "XINGSHU_LandingThreat_Label",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    sortingOrder = 163,
                    stroke = 1.2f,
                    strokeColor = new Color(0.03f, 0.04f, 0.08f, 0.95f),
                };
                outer.SetPivot(0.5f, 0.5f, true);
                inner.SetPivot(0.5f, 0.5f, true);
                dot.SetPivot(0.5f, 0.5f, true);
                label.SetPivot(0.5f, 0.5f, true);

                GRoot.inst.AddChild(outer);
                GRoot.inst.AddChild(inner);
                GRoot.inst.AddChild(dot);
                GRoot.inst.AddChild(label);

                _pool.Add(new BadgeVisual
                {
                    OuterBg = outer,
                    InnerBg = inner,
                    Dot = dot,
                    Label = label,
                });
            }
        }

        private void ApplyBadgeStyle(BadgeVisual vis, LandingThreatResult res, bool compact)
        {
            if (vis == null || vis.OuterBg == null || vis.OuterBg.isDisposed) return;

            string text = LandingThreatMath.FormatBadgeText(res, _showDistance && !compact, compact);
            float scale = _badgeScale * (XingShuMobileUIHelper.IsMobile ? 1.18f : 1.0f);
            int fontSize = Mathf.Clamp(Mathf.RoundToInt((XingShuMobileUIHelper.IsMobile ? 18f : 15f) * scale), 11, 30);

            string styleSig = text + "|" + (int)res.Severity + "|" + fontSize + "|" + (res.TargetUntargetable ? "U" : "N");
            if (vis.LastStyleSig == styleSig) return;
            vis.LastStyleSig = styleSig;

            Color borderCol, fillCol, dotCol, textCol;
            GetSeverityPalette(res.Severity, res.TargetUntargetable, out borderCol, out fillCol, out dotCol, out textCol);

            var tf = vis.Label.textFormat;
            tf.size = fontSize;
            tf.bold = true;
            tf.color = textCol;
            vis.Label.textFormat = tf;
            vis.Label.text = text;

            float dotSize = Mathf.Max(7f, fontSize * 0.48f);
            float padX = Mathf.Max(9f, fontSize * 0.62f);
            float padY = Mathf.Max(4f, fontSize * 0.30f);
            float gap = Mathf.Max(5f, fontSize * 0.34f);

            float w = padX + dotSize + gap + vis.Label.width + padX;
            float h = Mathf.Max(22f, vis.Label.height + padY * 2f);
            float border = 2.0f;
            float r = h * 0.5f;

            vis.Width = w;
            vis.Height = h;

            vis.OuterBg.DrawRoundRect(w, h, borderCol, new[] { r, r, r, r });
            float iw = Math.Max(4f, w - border * 2f);
            float ih = Math.Max(4f, h - border * 2f);
            float ir = Math.Max(2f, r - border);
            vis.InnerBg.DrawRoundRect(iw, ih, fillCol, new[] { ir, ir, ir, ir });
            vis.Dot.DrawEllipse(dotSize, dotSize, dotCol);
        }

        private static void GetSeverityPalette(
            LandingThreatSeverity severity,
            bool untargetable,
            out Color borderCol,
            out Color fillCol,
            out Color dotCol,
            out Color textCol)
        {
            if (untargetable && severity == LandingThreatSeverity.Safe)
            {
                borderCol = new Color(0.45f, 0.78f, 0.98f, 0.96f); // 天蓝免战
                fillCol = new Color(0.06f, 0.16f, 0.27f, 0.92f);
                dotCol = new Color(0.49f, 0.83f, 0.99f, 1f);
                textCol = new Color(0.92f, 0.97f, 1f, 1f);
                return;
            }

            switch (severity)
            {
                case LandingThreatSeverity.Safe:
                    borderCol = new Color(0.20f, 0.83f, 0.60f, 0.96f); // 翠绿 #34D399
                    fillCol = new Color(0.03f, 0.24f, 0.18f, 0.91f);
                    dotCol = new Color(0.20f, 0.88f, 0.62f, 1f);
                    textCol = new Color(0.92f, 1f, 0.96f, 1f);
                    break;
                case LandingThreatSeverity.PossibleOnly:
                    borderCol = new Color(0.98f, 0.75f, 0.15f, 0.98f); // 琥珀黄 #FBBF24
                    fillCol = new Color(0.27f, 0.14f, 0.02f, 0.93f);
                    dotCol = new Color(0.99f, 0.80f, 0.22f, 1f);
                    textCol = new Color(1f, 0.96f, 0.85f, 1f);
                    break;
                case LandingThreatSeverity.Danger1:
                    borderCol = new Color(0.98f, 0.57f, 0.24f, 0.98f); // 警戒橙 #FB923C
                    fillCol = new Color(0.36f, 0.13f, 0.04f, 0.94f);
                    dotCol = new Color(1f, 0.62f, 0.24f, 1f);
                    textCol = Color.white;
                    break;
                case LandingThreatSeverity.Danger2:
                    borderCol = new Color(0.98f, 0.44f, 0.44f, 0.98f); // 危险红 #F87171
                    fillCol = new Color(0.47f, 0.09f, 0.10f, 0.95f);
                    dotCol = new Color(1f, 0.42f, 0.42f, 1f);
                    textCol = Color.white;
                    break;
                default: // Critical3Plus
                    borderCol = new Color(1f, 0.65f, 0.65f, 1f);       // 深绯高危
                    fillCol = new Color(0.62f, 0.07f, 0.11f, 0.97f);
                    dotCol = new Color(1f, 0.88f, 0.30f, 1f);
                    textCol = Color.white;
                    break;
            }
        }

        private void UpdateScreenPositionsAndHover(Dictionary<int, UnitLand> nodeDict, int nativeHoveredNode, bool isRemoteDiceSource)
        {
            if (_activeVisualCount <= 0 || GRoot.inst == null)
            {
                HideAllVisuals();
                return;
            }

            Camera cam = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                ? BattleSceneController.inst.mainCamera
                : Camera.main;
            if (cam == null)
            {
                HideAllVisuals();
                return;
            }

            float extraY = _badgeOffsetY * (XingShuMobileUIHelper.IsMobile ? 1.15f : 1.0f);
            // When ActionAssist renders a pill at -30 above the tile during remote dice selection,
            // keep our threat badge cleanly below tile center (+22) unless user customized offset.
            if (isRemoteDiceSource && Mathf.Approximately(_badgeOffsetY, XingShuConfigKeys.LandingThreatOffsetYDefault))
            {
                extraY = 24f * (XingShuMobileUIHelper.IsMobile ? 1.15f : 1.0f);
            }

            double realNow = ThinkingClock.RealSeconds();
            float dangerPulse = 1f + 0.055f * Mathf.Sin((float)(realNow * 6.0));

            var placed = new List<Vector4>(_activeVisualCount); // (cx, cy, w, h)
            var screenCenters = new Vector2[_activeVisualCount];
            var screenVisible = new bool[_activeVisualCount];

            for (int i = 0; i < _activeVisualCount; i++)
            {
                var vis = _pool[i];
                if (!vis.HasWorldPos)
                {
                    SetBadgeVisible(vis, false);
                    continue;
                }

                // Refresh live world coordinate in case board/platform moved
                if (nodeDict.TryGetValue(vis.NodeId, out var land) && land != null)
                {
                    vis.WorldPos = land.transform.position + Vector3.up * 0.40f;
                }

                Vector3 scr = cam.WorldToScreenPoint(vis.WorldPos);
                if (scr.z <= 0.1f)
                {
                    SetBadgeVisible(vis, false);
                    continue;
                }

                Vector2 pt = GRoot.inst.GlobalToLocal(new Vector2(scr.x, Screen.height - scr.y));
                float cx = pt.x;
                float cy = pt.y + extraY;

                // Gentle anti-overlap separation when two landing tiles project very close together
                for (int tries = 0; tries < 3; tries++)
                {
                    bool collided = false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        var o = placed[p];
                        if (Mathf.Abs(cx - o.x) < (vis.Width + o.z) * 0.48f &&
                            Mathf.Abs(cy - o.y) < (vis.Height + o.w) * 0.88f)
                        {
                            cy = (cy >= o.y) ? (o.y + (vis.Height + o.w) * 0.5f + 4f) : (o.y - (vis.Height + o.w) * 0.5f - 4f);
                            collided = true;
                        }
                    }
                    if (!collided) break;
                }

                cx = Mathf.Clamp(cx, vis.Width * 0.5f + 8f, Math.Max(vis.Width * 0.5f + 8f, GRoot.inst.width - vis.Width * 0.5f - 8f));
                cy = Mathf.Clamp(cy, vis.Height * 0.5f + 8f, Math.Max(vis.Height * 0.5f + 8f, GRoot.inst.height - vis.Height * 0.5f - 8f));

                placed.Add(new Vector4(cx, cy, vis.Width, vis.Height));
                screenCenters[i] = new Vector2(cx, cy);
                screenVisible[i] = true;

                bool pulse = vis.Result != null && vis.Result.Severity >= LandingThreatSeverity.Danger2;
                float s = pulse ? dangerPulse : 1f;

                vis.OuterBg.SetXY(cx, cy);
                vis.OuterBg.SetScale(s, s);
                vis.InnerBg.SetXY(cx, cy);
                vis.InnerBg.SetScale(s, s);

                float dotSize = vis.Dot.width;
                float padX = Mathf.Max(9f, vis.Label.textFormat.size * 0.62f);
                float gap = Mathf.Max(5f, vis.Label.textFormat.size * 0.34f);
                float leftEdge = -vis.Width * 0.5f;
                float dotLocalX = leftEdge + padX + dotSize * 0.5f;
                float lblLocalX = leftEdge + padX + dotSize + gap + vis.Label.width * 0.5f;

                vis.Dot.SetXY(cx + dotLocalX * s, cy);
                vis.Dot.SetScale(s, s);
                vis.Label.SetXY(cx + lblLocalX * s, cy);
                vis.Label.SetScale(s, s);

                SetBadgeVisible(vis, true);
            }

            // Hover detail card
            if (!_showHoverDetail)
            {
                HideDetailCard();
                return;
            }

            int hoveredIdx = -1;
            if (nativeHoveredNode >= 0)
            {
                for (int i = 0; i < _activeVisualCount; i++)
                {
                    if (screenVisible[i] && _pool[i].NodeId == nativeHoveredNode)
                    {
                        hoveredIdx = i;
                        break;
                    }
                }
            }

            if (hoveredIdx < 0 && !XingShuMobileUIHelper.IsMobile && Stage.inst != null)
            {
                Vector2 cursor = GRoot.inst.GlobalToLocal(Stage.inst.touchPosition);
                float bestDistSq = float.MaxValue;
                for (int i = 0; i < _activeVisualCount; i++)
                {
                    if (!screenVisible[i]) continue;
                    var vis = _pool[i];
                    float halfW = vis.Width * 0.5f + 12f;
                    float halfH = vis.Height * 0.5f + 16f;
                    float dx = cursor.x - screenCenters[i].x;
                    float dy = cursor.y - screenCenters[i].y;
                    if (Mathf.Abs(dx) <= halfW && Mathf.Abs(dy) <= halfH)
                    {
                        float d2 = dx * dx + dy * dy;
                        if (d2 < bestDistSq)
                        {
                            bestDistSq = d2;
                            hoveredIdx = i;
                        }
                    }
                }
            }

            if (hoveredIdx >= 0 && _pool[hoveredIdx].Result != null)
            {
                var vis = _pool[hoveredIdx];
                string tileName = ResolveLandName(nodeDict, vis.NodeId);
                ShowDetailCard(vis.Result, tileName, screenCenters[hoveredIdx], vis.Height);
            }
            else
            {
                HideDetailCard();
            }
        }

        private void ShowDetailCard(LandingThreatResult result, string tileName, Vector2 anchorCenter, float badgeHeight)
        {
            if (GRoot.inst == null) return;
            if (_detailOuter == null || _detailOuter.isDisposed)
            {
                _detailOuter = new GGraph { name = "XINGSHU_LandingThreat_DetailOuter", touchable = false, sortingOrder = 175 };
                _detailInner = new GGraph { name = "XINGSHU_LandingThreat_DetailInner", touchable = false, sortingOrder = 176 };
                _detailText = new GTextField
                {
                    name = "XINGSHU_LandingThreat_DetailText",
                    touchable = false,
                    singleLine = false,
                    autoSize = AutoSizeType.Both,
                    sortingOrder = 177,
                    stroke = 0.8f,
                    strokeColor = new Color(0.03f, 0.04f, 0.08f, 0.88f),
                };
                GRoot.inst.AddChild(_detailOuter);
                GRoot.inst.AddChild(_detailInner);
                GRoot.inst.AddChild(_detailText);
                _lastDetailText = "";
            }

            string text = LandingThreatMath.FormatHoverDetailText(result, tileName);
            if (_lastDetailText != text)
            {
                _lastDetailText = text;
                var tf = _detailText.textFormat;
                tf.size = XingShuMobileUIHelper.IsMobile ? 16 : 13;
                tf.bold = false;
                tf.lineSpacing = 4;
                tf.color = new Color(0.95f, 0.97f, 1f, 1f);
                _detailText.textFormat = tf;
                _detailText.text = text;

                Color borderCol, _fill, _dot, _txt;
                GetSeverityPalette(result.Severity, result.TargetUntargetable, out borderCol, out _fill, out _dot, out _txt);
                float w = Mathf.Max(180f, _detailText.width + 24f);
                float h = Mathf.Max(46f, _detailText.height + 18f);
                float r = 10f;
                _detailOuter.DrawRoundRect(w, h, borderCol, new[] { r, r, r, r });
                _detailInner.DrawRoundRect(w - 3f, h - 3f, new Color(0.06f, 0.09f, 0.15f, 0.94f), new[] { r - 1.5f, r - 1.5f, r - 1.5f, r - 1.5f });
            }

            float cardW = _detailOuter.width;
            float cardH = _detailOuter.height;
            float rawX = anchorCenter.x - cardW * 0.5f;
            float rawY = anchorCenter.y - badgeHeight * 0.5f - cardH - 10f;
            if (rawY < 10f)
            {
                rawY = anchorCenter.y + badgeHeight * 0.5f + 10f;
            }

            FloatingHintLayoutMath.ClampXYToBounds(
                GRoot.inst.width, GRoot.inst.height,
                cardW, cardH,
                1f, rawX, rawY, 10f,
                out float cx, out float cy);

            _detailOuter.SetXY(cx, cy);
            _detailInner.SetXY(cx + 1.5f, cy + 1.5f);
            _detailText.SetXY(cx + 12f, cy + 9f);

            _detailOuter.visible = true;
            _detailInner.visible = true;
            _detailText.visible = true;
        }

        private string ResolveLandName(Dictionary<int, UnitLand> nodeDict, int nodeId)
        {
            if (_tileNameCache.TryGetValue(nodeId, out string cached)) return cached;
            string name = "";
            if (nodeDict != null && nodeDict.TryGetValue(nodeId, out var land) && land != null)
            {
                try
                {
                    if (StaticConfigure.Land.InfoDict.TryGetValue((int)land.LandType, out var cfg) && cfg != null && cfg.NameID > 0)
                    {
                        string local = cfg.NameID.GetLocal(UIStringType.Land);
                        if (!string.IsNullOrEmpty(local)) name = local;
                    }
                }
                catch { }
            }
            _tileNameCache[nodeId] = name;
            return name;
        }

        private void ClearActiveState(string statusText)
        {
            HideAllVisuals();
            _latestResults.Clear();
            _lastTargetSig = "";
            _summary = statusText;
        }

        private void HideAllVisuals()
        {
            _activeVisualCount = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                SetBadgeVisible(_pool[i], false);
            }
            HideDetailCard();
        }

        private void HideDetailCard()
        {
            if (_detailOuter != null && !_detailOuter.isDisposed) _detailOuter.visible = false;
            if (_detailInner != null && !_detailInner.isDisposed) _detailInner.visible = false;
            if (_detailText != null && !_detailText.isDisposed) _detailText.visible = false;
        }

        private static void SetBadgeVisible(BadgeVisual vis, bool visible)
        {
            if (vis == null) return;
            if (vis.OuterBg != null && !vis.OuterBg.isDisposed) vis.OuterBg.visible = visible;
            if (vis.InnerBg != null && !vis.InnerBg.isDisposed) vis.InnerBg.visible = visible;
            if (vis.Dot != null && !vis.Dot.isDisposed) vis.Dot.visible = visible;
            if (vis.Label != null && !vis.Label.isDisposed) vis.Label.visible = visible;
        }

        private void DisposeAllVisuals()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                var v = _pool[i];
                if (v.OuterBg != null && !v.OuterBg.isDisposed) v.OuterBg.Dispose();
                if (v.InnerBg != null && !v.InnerBg.isDisposed) v.InnerBg.Dispose();
                if (v.Dot != null && !v.Dot.isDisposed) v.Dot.Dispose();
                if (v.Label != null && !v.Label.isDisposed) v.Label.Dispose();
            }
            _pool.Clear();
            _activeVisualCount = 0;
            if (_detailOuter != null && !_detailOuter.isDisposed) _detailOuter.Dispose();
            if (_detailInner != null && !_detailInner.isDisposed) _detailInner.Dispose();
            if (_detailText != null && !_detailText.isDisposed) _detailText.Dispose();
            _detailOuter = null;
            _detailInner = null;
            _detailText = null;
            _lastDetailText = "";
        }
    }
}
