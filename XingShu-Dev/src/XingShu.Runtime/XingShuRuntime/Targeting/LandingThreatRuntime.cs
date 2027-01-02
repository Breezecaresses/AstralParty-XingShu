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
using XingShuRuntime.Engine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;
using party.model;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Standalone official module `landing-threat-count` (落点受击预警):
    /// While the player chooses a way, or a point of the remote dice, it reads the tiles where that
    /// ends from <see cref="RoadLineManager"/> or <see cref="CardWindow"/>, works out with
    /// <see cref="LandingThreatMath"/> how likely it is that a monster gets to each of them, and puts a
    /// slip of paper with that at the tile. The pointer finds the monsters behind the number.
    /// When a gate sends the player to a monster, the same is said at the card of each monster.
    /// Pure read-only local overlay: zero network modification and zero IL patches required.
    /// </summary>
    [DefaultExecutionOrder(107)] // After the plates of the monsters (105). Those of the players (110) make room for the notes.
    public sealed class LandingThreatRuntime : MonoBehaviour
    {
        private sealed class LandingTargetEntry
        {
            public int NodeId;
            public int TotalStep;
            public bool NativeHovered;
            // The monster there, when a gate would send the player to it.
            public long Monster;
        }

        private static readonly FieldInfo RoadRunningCharField = typeof(RoadLineManager).GetField(
            "_RunningCharacter", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo RoadStopEffectsField = typeof(RoadLineManager).GetField(
            "stopEffects", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo RoadSearchTerminalsField = typeof(RoadLineManager).GetField(
            "_SearchTerminals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo RoadPathsField = typeof(RoadLineManager).GetField(
            "_SearchPossiblePaths", BindingFlags.Instance | BindingFlags.NonPublic);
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

        private const double RecalcInterval = 0.25;
        // A teammate who walks by every tile on the way does not choose anything there.
        private const double Halt = 0.25;
        private const int MaxRenderedTargets = 24;

        private static LandingThreatRuntime _instance;

        private bool _enabled = XingShuConfigKeys.LandingThreatEnabledDefault;
        private bool _onlySelf = XingShuConfigKeys.LandingThreatOnlySelfDefault;
        private bool _showOnRemoteDice = XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault;
        private bool _showHoverDetail = XingShuConfigKeys.LandingThreatShowHoverDetailDefault;
        private float _badgeScale = XingShuConfigKeys.LandingThreatScaleDefault;

        private object _room;
        private double _nextRecalcReal;
        private string _lastTargetSig = "";
        private string _summary = "等待进入 PVE 对局";

        private GComponent _layer;
        private readonly LandingCardView _card = new LandingCardView();
        private readonly List<LandingMark> _marks = new List<LandingMark>(8);
        private readonly List<PanelBox> _blocked = new List<PanelBox>(24), _figures = new List<PanelBox>(12);
        private readonly PanelGuard _guard = new PanelGuard("LandingThreat");
        private Func<PanelBox, int> _crowd;
        private Func<PanelBox, bool> _onScreen;
        private double _nextGlance, _haltFrom;
        private long _haltPlayer;
        private int _haltNode = -1;
        private bool _shown;
        private readonly List<LandingThreatResult> _latestResults = new List<LandingThreatResult>(12);
        private readonly Dictionary<int, string> _tileNameCache = new Dictionary<int, string>();
        private readonly MonsterAttackWindow _attack = new MonsterAttackWindow();

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatEnabled, XingShuConfigKeys.LandingThreatEnabledDefault);

        internal static bool OnlySelf => _instance != null
            ? _instance._onlySelf
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatOnlySelf, XingShuConfigKeys.LandingThreatOnlySelfDefault);

        internal static bool ShowOnRemoteDice => _instance != null
            ? _instance._showOnRemoteDice
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowOnRemoteDice, XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);

        internal static bool ShowHoverDetail => _instance != null
            ? _instance._showHoverDetail
            : XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, XingShuConfigKeys.LandingThreatShowHoverDetailDefault);

        internal static float BadgeScale => _instance != null
            ? _instance._badgeScale
            : XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatScale, XingShuConfigKeys.LandingThreatScaleDefault,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);

        // For the button that puts all hints on the board away.
        internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled && _instance._enabled;

        internal static string Summary => _instance == null ? "等待落点受击预警初始化" : _instance._summary;

        public static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(LandingThreatRuntime))) return;
            if (host != null && host.GetComponent<LandingThreatRuntime>() == null)
            {
                host.AddComponent<LandingThreatRuntime>();
            }
            // It hears the gate ask for a monster. Nobody else may have brought it.
            MatchProtocolObserver.EnsureInstalled(host);
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.LandingThreat",
                    "落点受击预警",
                    () => SetEnabled(!IsEnabled),
                    35,
                    "选择方向时，在每个落点旁边写出被怪物打到的可能性",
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
                if (!value) _instance.HideMarks();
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

        internal static void SetShowHoverDetail(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._showHoverDetail = value;
                if (!value) _instance.LeaveCard();
            }
        }

        internal static void SetBadgeScale(float scale)
        {
            float clamped = Mathf.Clamp(scale, XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.LandingThreatScale, clamped,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._badgeScale = clamped; _instance.InvalidateNow(); }
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.LandingThreatEnabledDefault);
            SetOnlySelf(XingShuConfigKeys.LandingThreatOnlySelfDefault);
            SetShowOnRemoteDice(XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);
            SetShowHoverDetail(XingShuConfigKeys.LandingThreatShowHoverDetailDefault);
            SetBadgeScale(XingShuConfigKeys.LandingThreatScaleDefault);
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
            // Everybody asks it where something is already.
            MonsterHeadBadgeHost.Install(gameObject);
            Debug.Log("[XingShu Targeting] 落点受击预警模块已初始化 (landing-threat-count)");
        }

        private void OnDisable()
        {
            DropMarks();
        }

        private void OnDestroy()
        {
            DropMarks();
            if (_instance == this) _instance = null;
        }

        private void LoadPrefs()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatEnabled, XingShuConfigKeys.LandingThreatEnabledDefault);
            _onlySelf = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatOnlySelf, XingShuConfigKeys.LandingThreatOnlySelfDefault);
            _showOnRemoteDice = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowOnRemoteDice, XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);
            _showHoverDetail = XingShuConfigService.GetBool(XingShuConfigKeys.LandingThreatShowHoverDetail, XingShuConfigKeys.LandingThreatShowHoverDetailDefault);
            _badgeScale = XingShuConfigService.GetFloat(XingShuConfigKeys.LandingThreatScale, XingShuConfigKeys.LandingThreatScaleDefault,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax);
        }

        private void InvalidateNow()
        {
            _nextRecalcReal = 0.0;
            _lastTargetSig = "";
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
                DropMarks();
                return;
            }

            if (!_enabled)
            {
                HideMarks();
                _summary = "落点受击预警已停用。";
                return;
            }

            if (!_guard.Ready) return;
            try
            {
                Tick();
                if (_shown) PanelTip.Tick();
            }
            catch (Exception ex)
            {
                DropMarks();
                _lastTargetSig = "";
                _guard.Report(ex);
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
                ClearBattleSession("进入有怪物的对局后，这里会列出每个落点的情况。");
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || logic.battle?.PlayerDatas == null)
            {
                ClearBattleSession("进入有怪物的对局后，这里会列出每个落点的情况。");
                return;
            }

            if (!HandCardDisplayManager.IsPVEMode())
            {
                ClearBattleSession("这一局没有怪物，不需要落点受击预警。");
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;
            if (inCombat || MonsterHeadBadgeHost.HintsCollapsed || XingShuRuntime.UI.XingShuUICenter.Covers)
            {
                HideMarks();
                return;
            }

            var landMgr = SimpleSingletonProvider<LandManager>.inst;
            var nodeDict = landMgr?.NodeDict;
            if (nodeDict == null || nodeDict.Count == 0)
            {
                ClearActiveState("正在读取地图。");
                return;
            }

            var self = logic.battle.GetSelfPlayerData();
            long selfId = self?.player != null ? self.player.Id : 0L;
            // Then the game takes the player who is being followed for the one at this screen.
            bool watching = logic.replay?.Session?.IsReplay == true
                || logic.watch?.PlayerIsWatcher() == true
                || XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();

            long actorId = 0L;
            GList dice = null;
            BattleSelectMonsterWindow gate = null;
            var targets = new List<LandingTargetEntry>(8);

            // The window for the remote dice lies over the board, and nobody chooses a way under it.
            if (!watching && _showOnRemoteDice && ui != null && TryCollectRemoteDiceTargets(ui, nodeDict, self, targets, out dice)) actorId = selfId;
            else if (!watching && ui != null && TryCollectGateTargets(ui, logic.battle, selfId, targets, out gate)) actorId = selfId;
            else if (!TryCollectRoadLineTargets(selfId, watching, targets, out actorId)) targets.Clear();

            if (targets.Count == 0 || actorId == 0L)
            {
                HideMarks();
                _latestResults.Clear();
                _lastTargetSig = "";
                _summary = LandingThreatMath.FormatSummaryOverview(null, null);
                return;
            }

            int nativeHoveredNode = -1;
            var sigSb = new StringBuilder(64);
            sigSb.Append(actorId).Append('|').Append(dice != null ? 'R' : gate != null ? 'G' : 'P').Append('|');
            for (int i = 0; i < targets.Count; i++)
            {
                if (i > 0) sigSb.Append(',');
                sigSb.Append(targets[i].NodeId).Append(':').Append(targets[i].TotalStep).Append(':').Append(targets[i].Monster);
                if (targets[i].NativeHovered) nativeHoveredNode = targets[i].NodeId;
            }
            string targetSig = sigSb.ToString();

            double now = ThinkingClock.RealSeconds();
            if (targetSig != _lastTargetSig || now >= _nextRecalcReal)
            {
                RecomputeThreats(logic.battle, room.Round, nodeDict, !watching && (actorId == selfId || selfId == 0L), actorId, targets);
                _lastTargetSig = targetSig;
                _nextRecalcReal = now + RecalcInterval;
            }

            if (gate != null) PresentCards(gate);
            else PresentMarks(nodeDict, nativeHoveredNode, dice, now);
        }

        // The gate that sends one to a monster asks which one, in a window with a card for each of them.
        // gate: that window, unless it has been put out of the way to look at the board.
        private static bool TryCollectGateTargets(UIManager ui, BattleLogic battle, long selfId, List<LandingTargetEntry> output, out BattleSelectMonsterWindow gate)
        {
            gate = null;
            if (!MatchProtocolObserver.AsksForMonster(selfId)) return false;
            var window = ShownNativeWindows.Find<BattleSelectMonsterWindow>(ui);
            GList cards = (window?.contentPane as UIBattleSelectMonsterWindow)?.list_Monster;
            if (cards == null || cards.isDisposed) return false;
            bool away = NativeHideUiHelper.IsWindowInHideUi(window);
            for (int i = 0; i < cards.numChildren && output.Count < MaxRenderedTargets; i++)
            {
                if (!(cards.GetChildAt(i) is UIButton_MonsterItem card) || !TryReadMonsterId(card.data, out long id)) continue;
                BattlePlayerData monster = battle.GetPlayerDataById(id);
                UnitLand land = monster?.CharacterInst != null ? monster.CharacterInst.standLand : null;
                // On the board, one note for each tile.
                if (land == null || away && output.Exists(entry => entry.NodeId == land.Id)) continue;
                output.Add(new LandingTargetEntry { NodeId = land.Id, TotalStep = -1, Monster = id });
            }
            if (!away) gate = window;
            return output.Count > 0;
        }

        private static bool TryReadMonsterId(object data, out long id)
        {
            if (data is long l) { id = l; return true; }
            if (data is int i) { id = i; return true; }
            if (data != null && long.TryParse(data.ToString(), out id)) return true;
            id = 0L;
            return false;
        }

        private bool TryCollectRoadLineTargets(long selfId, bool watching, List<LandingTargetEntry> output, out long actorId)
        {
            actorId = 0L;
            if (!SimpleSingletonProvider<RoadLineManager>.hasInstance) return false;
            var rlm = SimpleSingletonProvider<RoadLineManager>.inst;
            if (rlm == null || RoadRunningCharField == null) return false;

            var runningChar = RoadRunningCharField.GetValue(rlm) as global::Core.Unit.Character;
            if (runningChar == null || runningChar.player == null) return false;
            if (runningChar.player.characterType != CharacterType.Hero) return false;

            long runningId = runningChar.player.Id;
            if (runningId == 0L) return false;
            if (_onlySelf && selfId != 0L && runningId != selfId) return false;

            // The lines are there all the way to the end. There is something to decide only while somebody
            // stands in front of a fork: for us that is when the game has put up its arrows.
            bool own = runningId == selfId && !watching;
            bool chooses = own ? ActionAssistRouteBridge.IsForkSelecting() : Halts(runningChar) && ForksAt(rlm, runningChar.standLand.Id);
            if (!chooses || MonsterHeadBadgeHost.BadgesCovered()) return false;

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

            // With one place to go there is nothing to choose.
            if (output.Count == 0 || !own && output.Count < 2) return false;
            actorId = runningId;
            return true;
        }

        // Whether the lines begin at this tile, and in more than one direction. In a shop or next to a
        // monster they are still those of the fork before.
        private static bool ForksAt(RoadLineManager roads, int node)
        {
            if (!(RoadPathsField?.GetValue(roads) is List<RoadLineData> paths)) return false;
            int first = -1;
            bool forks = false;
            foreach (RoadLineData line in paths)
            {
                if (line?.Path == null || line.PreLines != null || line.Path.Count < 2) continue;
                if (line.Path[0] != node) return false;
                if (first < 0) first = line.Path[1];
                else if (line.Path[1] != first) forks = true;
            }
            return forks;
        }

        // Has steps left, but has been standing on a tile for a moment. Several on one tile move aside.
        private bool Halts(global::Core.Unit.Character character)
        {
            double now = ThinkingClock.RealSeconds();
            UnitLand land = character.standLand;
            Vector3 off = land != null ? character.transform.position - land.transform.position : Vector3.zero;
            bool stands = character.canStep > 0 && land != null && off.x * off.x + off.z * off.z < 50f;
            if (!stands || _haltPlayer != character.player.Id || _haltNode != land.Id)
            {
                _haltPlayer = character.player.Id;
                _haltNode = stands ? land.Id : -1;
                _haltFrom = now;
            }
            return stands && now - _haltFrom >= Halt;
        }

        private bool TryCollectRemoteDiceTargets(
            UIManager uiMgr,
            Dictionary<int, UnitLand> nodeDict,
            BattlePlayerData self,
            List<LandingTargetEntry> output,
            out GList dice)
        {
            dice = null;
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
            // All numbers at once would be up to twenty tiles, and none of them says which number it takes.
            if (activeDice <= 0) return false;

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
            var slot = plan.GetSlot(activeDice);
            if (slot == null) return false;
            for (int i = 0; i < slot.Outcomes.Count && output.Count < MaxRenderedTargets; i++)
            {
                var outc = slot.Outcomes[i];
                if (outc.LandingNodeId >= 0 && seen.Add(outc.LandingNodeId))
                {
                    output.Add(new LandingTargetEntry { NodeId = outc.LandingNodeId, TotalStep = outc.EffectiveSteps });
                }
            }
            if (output.Count == 0) return false;
            dice = listDice;
            return true;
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
            bool self,
            long actorId,
            List<LandingTargetEntry> targets)
        {
            var graph = BuildActiveAdjacency(nodeDict);
            string _sc, _disp;
            bool _fb;
            var branchPriorities = MonsterBranchProfiles.ResolveForLiveBoard(graph, out _sc, out _disp, out _fb);

            // Pass 1: Build live enriched hero roster
            var data = battle.PlayerDatas;
            var liveHeroes = new List<CandidatePlayer>(4);
            var monsters = new List<LandingMonsterActor>(8);
            // All players move before the monsters do, in the order of their slots.
            int actorSlot = -1, lastSlot = -1;
            int blamed = MonsterTargetRuntime.CardToBlame(data);

            for (int i = 0; i < data.Count; i++)
            {
                var bpd = data[i];
                if (bpd?.player == null || bpd.characterType != CharacterType.Hero) continue;

                bool isAlive = bpd.Property != null && bpd.Property.HP != null && bpd.Property.HP.Value > 0;
                if (bpd.player.Id == actorId) actorSlot = bpd.player.Slot;
                else if (isAlive) lastSlot = Math.Max(lastSlot, bpd.player.Slot);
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
                        if (MonsterTargetMath.PassedInPeace(bid)) cp.IsPassedInPeace = true;
                    }
                }
                cp.WillBeBlamed = MonsterTargetRuntime.Holds(bpd, blamed);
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
                    Rests = MonsterTargetRuntime.Rests(bpd, data),
                    AwakeBoss = MonsterTargetRuntime.IsAwakeBoss(bpd, data),
                    LockdownNeed = LandingThreatMath.LockdownNeed(MonsterKillProbability.PassiveParams(heroId, LandingThreatMath.LockdownSkill),
                        bpd.Property.HP.Value, bpd.Property.maxHP),
                });
            }

            _latestResults.Clear();
            int count = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var entry = targets[i];
                var res = LandingThreatMath.EvaluateLandingTile(graph, branchPriorities, liveHeroes, actorId, entry.NodeId, monsters, entry.TotalStep);
                _latestResults.Add(res);
                if (!nodeDict.TryGetValue(entry.NodeId, out UnitLand land) || land == null) continue;
                if (entry.Monster != 0L)
                {
                    res.Goal = monsters.Find(monster => monster.MonsterId == entry.Monster)?.Name ?? "怪物";
                    foreach (LandingMonsterThreatDetail threat in res.Threats) threat.FoughtFirst = threat.MonsterId == entry.Monster;
                }
                else res.OnGate = land.LandType == LandType.MonsterPursuit;

                // Whoever is still there keeps the mark it had, so that nothing blinks.
                int at = _marks.FindIndex(count, mark => mark.NodeId == entry.NodeId && mark.Monster == entry.Monster);
                LandingMark found = at >= 0 ? _marks[at] : new LandingMark(_card);
                found.Monster = entry.Monster;
                found.Self = self;
                found.Waiting = actorSlot >= 0 && lastSlot > actorSlot;
                found.Tell(res, _badgeScale);
                if (at >= 0) _marks.RemoveAt(at);
                _marks.Insert(count++, found);
            }
            ClearMarks(count);
            _nextGlance = 0.0;
            _summary = LandingThreatMath.FormatSummaryOverview(_latestResults, node => ResolveLandName(nodeDict, node));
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

        // window: the points of the remote dice while their window is open. It lies over the whole board.
        private void PresentMarks(Dictionary<int, UnitLand> nodeDict, int nativeHoveredNode, GList window, double now)
        {
            if (_marks.Count == 0 || GRoot.inst == null || GRoot.inst.isDisposed)
            {
                HideMarks();
                return;
            }
            if (window != null && HandCardVisibility.BlockingWindow != nameof(CardWindow))
            {
                HideMarks();
                return;
            }
            EnsureLayer(window != null ? 160 : 0);
            Camera camera = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                ? BattleSceneController.inst.mainCamera
                : Camera.main;
            bool glance = now >= _nextGlance;
            if (glance) _nextGlance = now + .1;
            // Drawing one takes a while, so there are never many of them in one frame.
            int work = 2;
            foreach (LandingMark mark in _marks)
            {
                mark.Chosen = mark.NodeId == nativeHoveredNode;
                // Some platforms move.
                if (nodeDict.TryGetValue(mark.NodeId, out UnitLand land) && land != null)
                {
                    // A tile is a flat block: its upper side is above its origin.
                    float size = land.transform.localScale.y;
                    mark.At = land.transform.position + Vector3.up * (1.85f * size);
                    mark.Radius = 7.1f * size;
                    if (glance) mark.Taken = window != null || EventMonsterSpawnRuntime.IsTaken(mark.At);
                }
                mark.Project(camera, _layer, ref work);
            }
            // The tiles come first: they are what it is about, and nothing is to lie on them.
            foreach (LandingMark mark in _marks)
                if (mark.Seen) Reserve(mark.Tile);
            NoteBlocked(window);
            NoteFigures(camera);
            _crowd ??= Crowd;
            _onScreen ??= IsOnScreen;
            foreach (LandingMark mark in _marks)
            {
                mark.PlaceNote(_crowd, _onScreen);
                if (mark.HasNote) Reserve(mark.Note);
                mark.Show();
            }
            _shown = true;
            LookCloser(window != null);
        }

        // At the cards of the window that asks for a monster. That one lies over everything on the board.
        private void PresentCards(BattleSelectMonsterWindow gate)
        {
            var parts = gate.contentPane as UIBattleSelectMonsterWindow;
            if (parts == null || _marks.Count == 0 || GRoot.inst == null || GRoot.inst.isDisposed)
            {
                HideMarks();
                return;
            }
            EnsureLayer(gate.sortingOrder + 1);
            _blocked.Clear();
            GList cards = parts.list_Monster;
            if (cards == null || cards.isDisposed)
            {
                HideMarks();
                return;
            }
            PanelBox shown = Box(cards);
            float sureBottom = parts.btn_Sure != null && !parts.btn_Sure.isDisposed ? Box(parts.btn_Sure).Bottom : shown.Bottom;
            float cancelBottom = parts.btn_Cancel != null && !parts.btn_Cancel.isDisposed ? Box(parts.btn_Cancel).Bottom : shown.Bottom;
            float floor = Math.Max(sureBottom, cancelBottom);
            bool buffs = false;
            for (int i = 0; i < cards.numChildren; i++)
                if (cards.GetChildAt(i) is UIButton_MonsterItem card && card.list_buff != null && !card.list_buff.isDisposed && card.list_buff.visible && card.list_buff.numItems > 0) buffs = true;
            int work = 2;
            foreach (LandingMark mark in _marks)
            {
                UIButton_MonsterItem own = null;
                for (int i = 0; i < cards.numChildren && own == null; i++)
                    if (cards.GetChildAt(i) is UIButton_MonsterItem card && TryReadMonsterId(card.data, out long id) && id == mark.Monster) own = card;
                if (own == null)
                {
                    mark.Hide();
                    continue;
                }
                mark.Chosen = own.status != null && own.status.selectedIndex == 1;
                mark.ProjectCard(Box(own), shown, buffs, floor, _layer, ref work);
                mark.Show();
            }
            _shown = true;
            // Its tip lies over everything, so it must not open through what covers the cards: the menu of the
            // match, the window with the buffs of a monster, or our own settings beside it.
            GObject under = GRoot.inst.touchTarget;
            if (HandCardVisibility.BlockingWindow == nameof(BattleSelectMonsterWindow) && !XingShuRuntime.UI.XingShuUICenter.UnderPointer &&
                (under == null || gate.IsAncestorOf(under))) LookCloser(true);
            else LeaveCard();
        }

        // window: a window that belongs to the choice lies over the match.
        private void LookCloser(bool window)
        {
            LandingMark pointed = _showHoverDetail ? Pointed(window) : null;
            if (pointed != null && PanelTip.Free(pointed)) pointed.Rest(window);
            else LeaveCard();
        }

        // Every other plate on the board makes room for it, or looks for another place.
        private static void Reserve(PanelBox box)
        {
            Vector2 from = GRoot.inst.LocalToGlobal(new Vector2(box.X, box.Y)), to = GRoot.inst.LocalToGlobal(new Vector2(box.Right, box.Bottom));
            MonsterHeadBadgeHost.BoardPlacement()?.Reserve(new PlateBox(from.x, from.y, to.x - from.x, to.y - from.y));
        }

        // What the plates do not know of, but a note would be hidden by it: the display of the game with
        // the hand, the bar with the destinations, the coming monsters, and the points of the dice.
        private void NoteBlocked(GList window)
        {
            _blocked.Clear();
            Blocked(window, _blocked);
        }

        internal static void Blocked(GObject window, List<PanelBox> into)
        {
            if (GRoot.inst == null || GRoot.inst.isDisposed) return;
            Block(into, GRoot.inst.GetChild("__xs_action_nav_bar__"));
            Block(into, window);
            Block(into, GRoot.inst.GetChild("XINGSHU_EventSpawnBannerRoot"));
            Block(into, GRoot.inst.GetChild(OrderButton.Name));
            Block(into, GRoot.inst.GetChild(OrderQueueView.Name));
            BlockParts(into, TeamPickView.Cover);
            // What is left of the window that asks for a monster while it is out of the way: a line of text and the eye.
            var asks = SimpleSingletonProvider<UIManager>.hasInstance
                ? ShownNativeWindows.Find<BattleSelectMonsterWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane as UIBattleSelectMonsterWindow
                : null;
            Block(into, asks?.txt_HideTip);
            Block(into, asks?.GetChild("n37"));
            BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.battle : null;
            UIBattleInfoPanel info = battle?.battleInfo?.UIObject;
            if (info != null && !info.isDisposed)
            {
                Block(into, info.btn_ESC);
                Block(into, info.btn_RoundCondition);
                Block(into, info.btn_VictoryCondition);
                Block(into, info.com_MapInfo?.com_Minimap);
                Block(into, info.btn_WatchFollowSwitch);
                Block(into, info.btn_ShowRelic);
                Block(into, info.txt_ATK);
                Block(into, info.txt_DEF);
                BlockParts(into, info.list_Buff);
                BlockParts(into, info.com_MapInfo?.btn_ShowMap);
                BlockParts(into, info.com_GameModeComponent);
                BlockParts(into, info.com_CampaignTask);
                // Older versions of the game do not have these two.
                BlockParts(into, (info.GetChild("com_btns") as GComponent)?.GetChild("list_btns") as GComponent);
                BlockParts(into, info.GetChild("com_HeroTrial") as GComponent);
            }
            UIHandCardPanel hand = battle?.handCard?.UIObject;
            if (hand == null || hand.isDisposed) return;
            Block(into, hand.btn_Move);
            Block(into, hand.com_Skill);
            // The panel around the hand, which is as large as the screen among the cards.
            Block(into, hand.GetChild("XINGSHU_HandPanelTouch"));
            GComponent cards = hand.container_Card;
            if (cards == null || cards.isDisposed) return;
            for (int i = 0; i < cards.numChildren; i++)
                if (cards.GetChildAt(i) is UIHandCard_Button_Card card) Block(into, card);
        }

        private static void BlockParts(List<PanelBox> into, GComponent parts)
        {
            if (parts == null || parts.isDisposed || !MonsterHeadBadgeHost.OnScreen(parts)) return;
            for (int i = 0; i < parts.numChildren; i++) Block(into, parts.GetChildAt(i));
        }

        private static void Block(List<PanelBox> into, GObject part)
        {
            if (!MonsterHeadBadgeHost.OnScreen(part)) return;
            PanelBox box = Box(part);
            // What covers most of the screen is a ground for something else, and leaves no place to go to.
            if (box.W < GRoot.inst.width * .6f || box.H < GRoot.inst.height * .6f) into.Add(box);
        }

        private static PanelBox Box(GObject part)
        {
            // The local origin is the pivot when that is the anchor.
            Vector2 size = new Vector2(part.width, part.height), corner = part.pivotAsAnchor ? -Vector2.Scale(part.pivot, size) : Vector2.zero;
            Vector2 a = part.TransformPoint(corner, GRoot.inst), b = part.TransformPoint(corner + size, GRoot.inst);
            return new PanelBox(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Abs(b.x - a.x), Math.Abs(b.y - a.y));
        }

        // Whoever is on the board, from head to feet. About so tall is a character, and that is enough here.
        private void NoteFigures(Camera camera)
        {
            _figures.Clear();
            Figures(camera, _figures);
        }

        internal static void Figures(Camera camera, List<PanelBox> into)
        {
            var players = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.PlayerDatas;
            if (players == null || camera == null) return;
            for (int i = 0; i < players.Count; i++)
            {
                BattlePlayerData player = players[i];
                var animator = player?.CharacterInst != null ? player.CharacterInst.characterAnimator : null;
                if (animator == null || animator.IsHide() ||
                    player.characterType == CharacterType.Monster && player.Property?.HP != null && player.Property.HP.Value <= 0) continue;
                Transform sprite = animator.transform;
                float grown = Math.Abs(sprite.localScale.y);
                if (grown < .001f) continue;
                Vector3 feet = camera.WorldToScreenPoint(sprite.position);
                Vector3 head = camera.WorldToScreenPoint(sprite.TransformPoint(0f, PlayerHeadTop.TypicalHeight / grown, 0f));
                if (!(feet.z > .1f) || !(head.z > .1f) || !BadgePlate.Real(feet.x + feet.y + head.x + head.y)) continue;
                Vector2 low = GRoot.inst.GlobalToLocal(new Vector2(feet.x, Screen.height - feet.y));
                Vector2 high = GRoot.inst.GlobalToLocal(new Vector2(head.x, Screen.height - head.y));
                float tall = low.y - high.y, wide = tall * .6f;
                if (tall > 1f) into.Add(new PanelBox((low.x + high.x - wide) * .5f, high.y, wide, tall));
            }
        }

        // 2: the note could not be read there, or would lie on another plate. 1: over somebody. 0: nothing is there.
        private int Crowd(PanelBox box)
        {
            if (MonsterHeadBadgeHost.IntersectsHud(box.X, box.Y, box.W, box.H)) return 2;
            foreach (PanelBox other in _blocked)
                if (box.Meets(other)) return 2;
            foreach (PanelBox other in _figures)
                if (box.Meets(other)) return 1;
            return 0;
        }

        private static bool IsOnScreen(PanelBox box) =>
            box.X >= 4f && box.Y >= 4f && box.Right <= GRoot.inst.width - 4f && box.Bottom <= GRoot.inst.height - 4f;

        // For other plates on the board: where the notes are.
        internal static void Occupied(List<PanelBox> boxes)
        {
            if (_instance == null || !_instance._shown) return;
            foreach (LandingMark mark in _instance._marks)
                if (mark.Seen && mark.HasNote) boxes.Add(mark.Note);
        }

        // The board takes every click, so the notes only look where the pointer is.
        private LandingMark Pointed(bool window)
        {
            Stage stage = Stage.inst;
            if (stage == null || XingShuRuntime.UI.XingShuUICenter.UnderPointer) return null;
            if (Stage.touchScreen && stage.touchCount == 0)
            {
                // The game keeps the tile or the card that has been tapped.
                foreach (LandingMark mark in _marks)
                    if (mark.HasNote && mark.Chosen) return mark;
                return null;
            }
            if (Stage.touchScreen ? stage.touchCount != 1 : Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return null;
            // The window of the dice takes the pointer everywhere, also where one looks through it.
            if (!window && GRoot.inst.touchTarget != null) return null;
            foreach (PanelBox other in _blocked)
                if (PanelTip.Points(other)) return null;
            foreach (LandingMark mark in _marks)
                if (mark.Under()) return mark;
            return null;
        }

        private void EnsureLayer(int order)
        {
            if (PanelParts.Lost(_layer, GRoot.inst))
            {
                PanelParts.Drop(ref _layer);
                _layer = new GComponent { name = "XINGSHU_LandingThreatLayer", touchable = false, opaque = false };
                GRoot.inst.AddChild(_layer);
            }
            // All panels of the game have an order of their own. Without one it stays below them.
            if (_layer.sortingOrder != order) _layer.sortingOrder = order;
            if (_layer.width != GRoot.inst.width || _layer.height != GRoot.inst.height) _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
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

        private void ClearBattleSession(string statusText)
        {
            DropMarks();
            _latestResults.Clear();
            _lastTargetSig = "";
            _room = null;
            _attack.Clear();
            _tileNameCache.Clear();
            _haltPlayer = 0L;
            _haltNode = -1;
            _haltFrom = 0.0;
            _summary = statusText;
        }

        private void ClearActiveState(string statusText)
        {
            HideMarks();
            _latestResults.Clear();
            _lastTargetSig = "";
            _summary = statusText;
        }

        private void HideMarks()
        {
            if (!_shown) return;
            _shown = false;
            foreach (LandingMark mark in _marks) mark.Hide();
        }

        private void LeaveCard()
        {
            foreach (LandingMark mark in _marks) PanelTip.Leave(mark);
        }

        private void ClearMarks(int from)
        {
            for (int i = from; i < _marks.Count; i++) _marks[i].Dispose();
            _marks.RemoveRange(from, _marks.Count - from);
        }

        private void DropMarks()
        {
            _shown = false;
            ClearMarks(0);
            PanelTip.ReleaseOwner(_card.Fill);
            PanelParts.Drop(ref _layer);
        }
    }
}
