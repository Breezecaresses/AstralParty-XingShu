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
            public GComponent Root;
            public PanelCanvas Plate;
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

        private GComponent _badgeLayer;
        private readonly List<BadgeVisual> _pool = new List<BadgeVisual>(12);
        private int _activeVisualCount;
        private readonly List<LandingThreatResult> _latestResults = new List<LandingThreatResult>(12);
        private readonly Dictionary<int, string> _tileNameCache = new Dictionary<int, string>();
        private readonly MonsterAttackWindow _attack = new MonsterAttackWindow();

        // Reusable hover detail card
        private GComponent _detailLayer;
        private GComponent _detailRoot;
        private PanelCanvas _detailPlate;
        private GTextField _detailText;
        private float _detailW;
        private float _detailH;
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
                    Name = ResolveMonsterDisplayName(bpd, heroId),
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

        private void EnsureBadgeLayer()
        {
            if (GRoot.inst == null) return;
            if (_badgeLayer != null && !_badgeLayer.isDisposed && _badgeLayer.parent == GRoot.inst)
            {
                _badgeLayer.SetXY(0f, 0f);
                if (_badgeLayer.width != GRoot.inst.width || _badgeLayer.height != GRoot.inst.height)
                {
                    _badgeLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                }
                return;
            }
            for (int i = 0; i < _pool.Count; i++)
            {
                var v = _pool[i];
                if (v.Root != null && !v.Root.isDisposed) v.Root.Dispose();
            }
            _pool.Clear();
            if (_badgeLayer != null && !_badgeLayer.isDisposed) _badgeLayer.Dispose();
            _badgeLayer = new GComponent
            {
                name = "XINGSHU_LandingThreatLayer",
                touchable = false,
                opaque = false,
                sortingOrder = 160,
            };
            _badgeLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(_badgeLayer);
        }

        private void EnsurePoolSize(int needed)
        {
            if (GRoot.inst == null) return;
            EnsureBadgeLayer();
            if (_badgeLayer == null || _badgeLayer.isDisposed) return;
            while (_pool.Count < needed)
            {
                var root = new GComponent
                {
                    name = "XINGSHU_LandingThreat_Badge",
                    touchable = false,
                    opaque = false,
                };
                root.SetPivot(0.5f, 0.5f, true);
                var plate = new PanelCanvas(root);
                var label = new GTextField
                {
                    name = "XINGSHU_LandingThreat_Label",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                };
                label.SetPivot(0.5f, 0.5f, true);
                root.AddChild(label);
                _badgeLayer.AddChild(root);

                _pool.Add(new BadgeVisual
                {
                    Root = root,
                    Plate = plate,
                    Label = label,
                });
            }
        }

        private void ApplyBadgeStyle(BadgeVisual vis, LandingThreatResult res, bool compact)
        {
            if (vis == null || vis.Root == null || vis.Root.isDisposed) return;

            string text = LandingThreatMath.FormatBadgeText(res, _showDistance && !compact, compact);
            float scale = _badgeScale * (XingShuMobileUIHelper.IsMobile ? 1.18f : 1.0f);
            int fontSize = Mathf.Clamp(Mathf.RoundToInt((XingShuMobileUIHelper.IsMobile ? 18f : 15f) * scale), 11, 30);

            string styleSig = text + "|" + (int)res.Severity + "|" + fontSize + "|" + (res.TargetUntargetable ? "U" : "N");
            if (vis.LastStyleSig == styleSig) return;
            vis.LastStyleSig = styleSig;

            GetSeverityPalette(res.Severity, res.TargetUntargetable, out int ringRgb, out int fillRgb, out int dotRgb, out int textRgb, out bool dieCut);
            ComicChrome.ApplyLabelStyle(vis.Label, fontSize, textRgb, bold: true, stroke: 1.5f);
            vis.Label.text = text;

            float dotSize = Mathf.Max(8f, fontSize * 0.50f);
            float padX = Mathf.Max(11f, fontSize * 0.68f);
            float padY = Mathf.Max(5f, fontSize * 0.34f);
            float gap = Mathf.Max(5f, fontSize * 0.36f);

            float w = padX + dotSize + gap + vis.Label.width + padX;
            float h = Mathf.Max(26f, vis.Label.height + padY * 2f);

            vis.Width = w;
            vis.Height = h;
            vis.Root.SetSize(w, h);

            // Single-draw-call PR #13 comic sticker pill + crisp ringed status dot inside
            ComicChrome.PaintPill(vis.Plate, 0f, 0f, w, h,
                faceRgb: fillRgb,
                borderRgb: ComicChrome.Ink,
                rim: dieCut ? 2.6f : 2.3f,
                dieCut: dieCut,
                halftone: true,
                innerRingRgb: dieCut ? -1 : ringRgb,
                innerRingW: 1.8f);

            float dotCx = padX + dotSize * 0.5f;
            float dotCy = h * 0.5f;
            vis.Plate.Mesh.Disc(dotCx, dotCy, dotSize * 0.5f + 1.4f, ComicChrome.Ink);
            vis.Plate.Mesh.Disc(dotCx, dotCy, dotSize * 0.5f, dotRgb);
            vis.Plate.Paint(new PanelBox(0f, 0f, w, h).Grow(PlayerPanelRows.Pixel));

            vis.Label.SetXY(padX + dotSize + gap + vis.Label.width * 0.5f, h * 0.5f);
        }

        private static void GetSeverityPalette(
            LandingThreatSeverity severity,
            bool untargetable,
            out int ringRgb,
            out int fillRgb,
            out int dotRgb,
            out int textRgb,
            out bool dieCut)
        {
            if (untargetable && severity == LandingThreatSeverity.Safe)
            {
                ringRgb = ComicChrome.Sky;
                fillRgb = ComicChrome.SkyDeep;
                dotRgb = ComicChrome.SkySoft;
                textRgb = ComicChrome.Text;
                dieCut = false;
                return;
            }

            switch (severity)
            {
                case LandingThreatSeverity.Safe:
                    ringRgb = ComicChrome.Mint;
                    fillRgb = ComicChrome.MintDeep;
                    dotRgb = ComicChrome.Up;
                    textRgb = ComicChrome.MintSoft;
                    dieCut = false;
                    break;
                case LandingThreatSeverity.PossibleOnly:
                    ringRgb = ComicChrome.Lit;
                    fillRgb = ComicChrome.AmberDeep;
                    dotRgb = ComicChrome.Lit;
                    textRgb = ComicChrome.AmberSoft;
                    dieCut = false;
                    break;
                case LandingThreatSeverity.Danger1:
                    ringRgb = ComicChrome.Amber;
                    fillRgb = 0xB85212;
                    dotRgb = ComicChrome.Lit;
                    textRgb = ComicChrome.Text;
                    dieCut = false;
                    break;
                case LandingThreatSeverity.Danger2:
                    ringRgb = ComicChrome.Crimson;
                    fillRgb = ComicChrome.Crimson;
                    dotRgb = ComicChrome.Edge;
                    textRgb = ComicChrome.Text;
                    dieCut = true;
                    break;
                default: // Critical3Plus
                    ringRgb = ComicChrome.Lit;
                    fillRgb = 0xC61D2A;
                    dotRgb = ComicChrome.Lit;
                    textRgb = ComicChrome.Text;
                    dieCut = true;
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

            if (_badgeLayer != null && !_badgeLayer.isDisposed)
            {
                _badgeLayer.SetXY(0f, 0f);
                if (_badgeLayer.width != GRoot.inst.width || _badgeLayer.height != GRoot.inst.height)
                {
                    _badgeLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                }
                _badgeLayer.visible = true;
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

                vis.Root.SetXY(cx, cy);
                vis.Root.SetScale(s, s);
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
            if (_detailLayer == null || _detailLayer.isDisposed || _detailLayer.parent != GRoot.inst
                || _detailRoot == null || _detailRoot.isDisposed || _detailRoot.parent != _detailLayer)
            {
                if (_detailRoot != null && !_detailRoot.isDisposed) _detailRoot.Dispose();
                if (_detailLayer != null && !_detailLayer.isDisposed) _detailLayer.Dispose();
                _detailLayer = new GComponent
                {
                    name = "XINGSHU_LandingThreatDetailLayer",
                    touchable = false,
                    opaque = false,
                    sortingOrder = 175,
                };
                _detailLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                GRoot.inst.AddChild(_detailLayer);

                _detailRoot = new GComponent
                {
                    name = "XINGSHU_LandingThreat_DetailCard",
                    touchable = false,
                    opaque = false,
                };
                _detailPlate = new PanelCanvas(_detailRoot);
                _detailText = new GTextField
                {
                    name = "XINGSHU_LandingThreat_DetailText",
                    touchable = false,
                    singleLine = false,
                    autoSize = AutoSizeType.Both,
                };
                _detailRoot.AddChild(_detailText);
                _detailLayer.AddChild(_detailRoot);
                _lastDetailText = "";
            }
            _detailLayer.SetXY(0f, 0f);
            if (_detailLayer.width != GRoot.inst.width || _detailLayer.height != GRoot.inst.height)
            {
                _detailLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
            }
            _detailLayer.visible = true;

            string text = LandingThreatMath.FormatHoverDetailText(result, tileName);
            if (_lastDetailText != text)
            {
                _lastDetailText = text;
                ComicChrome.ApplyLabelStyle(_detailText, XingShuMobileUIHelper.IsMobile ? 16 : 13, ComicChrome.Text, bold: false, stroke: 1.0f);
                var tf = _detailText.textFormat;
                tf.lineSpacing = 4;
                _detailText.textFormat = tf;
                _detailText.text = text;

                GetSeverityPalette(result.Severity, result.TargetUntargetable, out int ringRgb, out _, out _, out _, out _);
                _detailW = Mathf.Max(184f, _detailText.width + 26f);
                _detailH = Mathf.Max(48f, _detailText.height + 20f);
                _detailRoot.SetSize(_detailW, _detailH);
                ComicChrome.PaintPlate(_detailPlate, 0f, 0f, _detailW, _detailH,
                    faceRgb: ComicChrome.Face, corner: 10f, rim: 2.5f, dieCut: false, halftone: true,
                    innerRingRgb: ringRgb, innerRingW: 1.6f);
                _detailText.SetXY(13f, 10f);
            }

            float rawX = anchorCenter.x - _detailW * 0.5f;
            float rawY = anchorCenter.y - badgeHeight * 0.5f - _detailH - 10f;
            if (rawY < 10f)
            {
                rawY = anchorCenter.y + badgeHeight * 0.5f + 10f;
            }

            FloatingHintLayoutMath.ClampXYToBounds(
                GRoot.inst.width, GRoot.inst.height,
                _detailW, _detailH,
                1f, rawX, rawY, 10f,
                out float cx, out float cy);

            _detailRoot.SetXY(cx, cy);
            _detailRoot.visible = true;
        }

        private static string ResolveMonsterDisplayName(BattlePlayerData bpd, int heroId)
        {
            string numberTag = "";
            string baseName = "";

            try
            {
                var info = bpd?.CharacterInst?.window?.Com_AttrInfo;
                if (info != null && !info.isDisposed)
                {
                    if (info.txt_Number != null && !info.txt_Number.isDisposed && info.txt_Number.visible)
                    {
                        string numRaw = (info.txt_Number.text ?? "").Trim();
                        if (!string.IsNullOrEmpty(numRaw) && numRaw != "0")
                        {
                            numberTag = numRaw;
                        }
                    }
                    if (info.txt_Name != null && !info.txt_Name.isDisposed)
                    {
                        string uiName = CleanMonsterName(info.txt_Name.text);
                        if (!string.IsNullOrEmpty(uiName))
                        {
                            baseName = uiName;
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(baseName))
            {
                try
                {
                    if (bpd?.player?.characterConfig != null)
                    {
                        baseName = CleanMonsterName(CharacterHandle.GetCharacterName(bpd.player.characterConfig.Id, bpd.player.characterConfig.CharacterType));
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(baseName) && heroId > 0)
            {
                try
                {
                    baseName = CleanMonsterName(CharacterHandle.GetCharacterName(heroId, CharacterType.Monster));
                }
                catch { }
            }

            if (string.IsNullOrEmpty(baseName) && heroId > 0)
            {
                try
                {
                    string hName = CleanMonsterName(XingShuRuntime.MatchPort.GameTextResolver.GetHeroName(heroId));
                    if (!string.IsNullOrEmpty(hName) && hName != "未知角色")
                    {
                        baseName = hName;
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(baseName))
            {
                try
                {
                    baseName = CleanMonsterName(bpd?.player?.GetNick());
                }
                catch { }
            }

            if (string.IsNullOrEmpty(baseName))
            {
                baseName = "敌方怪物";
            }

            if (!string.IsNullOrEmpty(numberTag) && !baseName.EndsWith(numberTag + "号", StringComparison.Ordinal))
            {
                return baseName + " " + numberTag + "号";
            }
            return baseName;
        }

        private static string CleanMonsterName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = XingShuRuntime.Social.ColorNamePolicy.StripRichTags(raw).Trim();
            if (string.IsNullOrEmpty(s)) return "";
            bool allDigits = true;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                {
                    allDigits = false;
                    break;
                }
            }
            return allDigits ? "" : s;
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
            if (_detailLayer != null && !_detailLayer.isDisposed) _detailLayer.visible = false;
            if (_detailRoot != null && !_detailRoot.isDisposed) _detailRoot.visible = false;
        }

        private static void SetBadgeVisible(BadgeVisual vis, bool visible)
        {
            if (vis == null) return;
            if (vis.Root != null && !vis.Root.isDisposed) vis.Root.visible = visible;
        }

        private void DisposeAllVisuals()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                var v = _pool[i];
                if (v.Root != null && !v.Root.isDisposed) v.Root.Dispose();
            }
            _pool.Clear();
            _activeVisualCount = 0;
            if (_badgeLayer != null && !_badgeLayer.isDisposed) _badgeLayer.Dispose();
            _badgeLayer = null;
            if (_detailRoot != null && !_detailRoot.isDisposed) _detailRoot.Dispose();
            _detailRoot = null;
            if (_detailLayer != null && !_detailLayer.isDisposed) _detailLayer.Dispose();
            _detailLayer = null;
            _detailPlate = null;
            _detailText = null;
            _lastDetailText = "";
        }
    }
}
