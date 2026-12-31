using System;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Scene;
using FairyGUI;
using GameLogic;
using GameLogic.Replay;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// XingShu-native Hand Card Organizer (手牌整理与合并).
    /// Pure presentation-layer filtering, safe duplicate merging, non-destructive visual sorting,
    /// EaseOutCubic fan motion, stack-count badges, and a panel above the hand (HandPanelView) for both PC
    /// and Android PE.
    /// Never mutates underlying CardContainer._HandCards or server card order.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-9000)] // Before the game moves its cards, and before the stage handles the pointer.
    public sealed class HandCardOrganizerRuntime : MonoBehaviour
    {
        private const string LogPrefix = "[XingShu HandOrganizer] ";
        private const float NativeFanRadius = 918f;
        private const float NativeRaisedShare = 0.7f;
        // How far the other cards sink into the fan while one kind of card is looked at.
        private const float PreviewSink = 16f;
        // Looks like 45 % black; the game blends in linear light, where that takes 0.73. It covers the face of a card,
        // 440 × 644, inside a border of 5 and with corners of 24.
        private static readonly Color ShadeColor = new Color(0f, 0f, 0f, 0.73f);
        private const float ShadeInset = 5f, ShadeRadius = 24f;
        private const double ErrorBackoffSeconds = 5.0, ErrorQuietSeconds = 60.0;

        // The frame in which the stage has last looked for what is under the pointer.
        private static readonly FieldInfo LookedField =
            typeof(Stage).GetField("_frameGotHitTarget", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly object NotYet = -1;
        // The game keeps this window from one fight to the next. Its property would make one.
        private static readonly FieldInfo FightField =
            typeof(UIManager).GetField("_cachedFightWindow", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static HandCardOrganizerRuntime _instance;

        // Persisted settings (loaded once, updated live from F1 UI Center or the panel above the hand)
        private static bool _configLoaded;
        private static bool _enabled = XingShuConfigKeys.HandOrganizerEnabledDefault;
        private static bool _merge = XingShuConfigKeys.HandOrganizerDefaultMergeDefault;
        private static HandCardSortMode _sort = HandCardOrganizerPolicy.ReadSort(XingShuConfigKeys.HandOrganizerDefaultSortDefault);
        private static bool _showPanel = XingShuConfigKeys.HandOrganizerShowPanelDefault;
        private static bool _panelLocked = XingShuConfigKeys.HandOrganizerPanelLockedDefault;
        private static HandPanelStyle _panelStyle = (HandPanelStyle)XingShuConfigKeys.HandOrganizerPanelStyleDefault;
        private static float _panelSize = XingShuConfigKeys.HandOrganizerPanelSizeDefault;
        private static float _panelSide, _panelLift;

        // Live match state (reset cleanly per match/player)
        private UIHandCardPanel _ui;
        // Its drag was ended by XingShuOverlayInput, and it has not been put back yet.
        private UIHandCard_Button_Card _stoppedCard;
        private HandCardPanel _attachedPanel;
        private List<HandCardData> _attachedData;
        private BattlePlayerData _attachedPlayer;
        private bool _attachedReplay;
        private bool _replayRefreshPending;
        private CardSignal _signals;
        private Stage _stage;
        private long _playerId;
        private bool _sessionBound;
        private bool _readyUnsaid;

        private readonly HandCardFilterState _filter = new HandCardFilterState();
        // The kind of card the pointer rests on in the panel: the others step back meanwhile.
        private HandCardFilterMode _preview = HandCardFilterMode.All;
        private readonly HandCardNews _news = new HandCardNews();
        private readonly HandCardPlaces _places = new HandCardPlaces();
        private readonly HandCardFaces _faces = new HandCardFaces();
        private int _tickedFrame = -1;

        private HandCardFilterMode _lastFilter = HandCardFilterMode.All;
        private bool _lastMerge;
        private HandCardSortMode _lastSort = HandCardSortMode.Original;
        private bool _dirty = true;
        private bool _ticking;
        private double _quietUntilUtc;
        private double _retryAfterUtc;

        // Reusable zero-GC buffers
        private readonly Dictionary<int, UIHandCard_Button_Card> _byGuid = new Dictionary<int, UIHandCard_Button_Card>(16);
        private readonly List<UIHandCard_Button_Card> _ordered = new List<UIHandCard_Button_Card>(16);
        private readonly List<HandCardDescriptor> _descriptors = new List<HandCardDescriptor>(16);
        private readonly List<HandCardDescriptor> _lastDescriptors = new List<HandCardDescriptor>(16);
        private readonly List<int> _guids = new List<int>(16);
        private HandCardLayoutPlan _lastPlan;

        private readonly HandFanPresenter _presenter = new HandFanPresenter();
        private readonly HandPanelView _panel = new HandPanelView();

        // What the panel shows, and the status text of the settings. A kind that has none of them cannot be picked.
        private HandCardCounts _liveCounts;
        private int? _liveHandLimit;

        #region Static Public / Internal API (for F1 View, AssistBall, RuntimeHost)

        public static HandCardOrganizerRuntime Instance => _instance;

        internal static bool IsEnabled
        {
            get { EnsureConfigLoaded(); return _enabled; }
        }

        internal static bool Merge
        {
            get { EnsureConfigLoaded(); return _merge; }
        }

        internal static HandCardSortMode Sort
        {
            get { EnsureConfigLoaded(); return _sort; }
        }

        internal static bool ShowPanel
        {
            get { EnsureConfigLoaded(); return _showPanel; }
        }

        internal static bool PanelLocked
        {
            get { EnsureConfigLoaded(); return _panelLocked; }
        }

        internal static HandPanelStyle PanelStyle
        {
            get { EnsureConfigLoaded(); return _panelStyle; }
        }

        internal static float PanelSize
        {
            get { EnsureConfigLoaded(); return _panelSize; }
        }

        internal static float PanelSide
        {
            get { EnsureConfigLoaded(); return _panelSide; }
        }

        internal static float PanelLift
        {
            get { EnsureConfigLoaded(); return _panelLift; }
        }

        /// <summary>A match is on, and the panel is above the hand.</summary>
        internal static bool IsPanelInSight => _instance != null && _instance._panel.Visible;

        internal static string GetLiveStatusSummary()
        {
            if (!IsEnabled) return "已停用。启用后在对局中生效。";
            if (_instance == null || !_instance._sessionBound)
            {
                return ShowPanel ? "已启用。进入对局后，面板显示在手牌上方；观战和新手教学中不显示。"
                    : "已启用，面板未显示。手牌仍按下面的设置合并和排列。";
            }
            HandCardCounts now = _instance._liveCounts;
            string limit = _instance._liveHandLimit.HasValue ? "，上限 " + _instance._liveHandLimit.Value + " 张" : "";
            return $"当前手牌 {now.Total} 张{limit}：攻击 {now.Attack}，防御 {now.Defense}，效果 {now.Effect}。"
                + (ShowPanel ? "" : "面板未显示，手牌仍按下面的设置合并和排列。");
        }

        public static void Install(GameObject host)
        {
            if (host == null) return;
            EnsureConfigLoaded();
            if (_instance != null) return;
            _instance = host.GetComponent<HandCardOrganizerRuntime>() ?? host.AddComponent<HandCardOrganizerRuntime>();
        }

        internal static void SetEnabled(bool value)
        {
            EnsureConfigLoaded();
            if (_enabled == value) return;
            _enabled = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerEnabled, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetMerge(bool value)
        {
            EnsureConfigLoaded();
            if (_merge == value) return;
            _merge = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetSort(HandCardSortMode value)
        {
            EnsureConfigLoaded();
            if (_sort == value) return;
            _sort = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerDefaultSort, (int)value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetShowPanel(bool value)
        {
            EnsureConfigLoaded();
            if (_showPanel == value) return;
            _showPanel = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerShowPanel, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetPanelLocked(bool value)
        {
            EnsureConfigLoaded();
            if (_panelLocked == value) return;
            _panelLocked = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerPanelLocked, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetPanelStyle(HandPanelStyle value)
        {
            EnsureConfigLoaded();
            if (_panelStyle == value) return;
            _panelStyle = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerPanelStyle, (int)value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetPanelSize(float value)
        {
            EnsureConfigLoaded();
            float clamped = ClampFinite(value, XingShuConfigKeys.HandOrganizerPanelSizeMin, XingShuConfigKeys.HandOrganizerPanelSizeMax, XingShuConfigKeys.HandOrganizerPanelSizeDefault);
            if (Mathf.Abs(_panelSize - clamped) < 0.004f) return;
            _panelSize = clamped;
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelSize, clamped);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        /// <summary>How far the panel is from its place above the hand: to the right, and up.</summary>
        internal static void SetPanelPlace(float side, float lift)
        {
            EnsureConfigLoaded();
            side = Mathf.Round(ClampSide(side));
            lift = Mathf.Round(ClampLift(lift));
            if (_panelSide == side && _panelLift == lift) return;
            _panelSide = side;
            _panelLift = lift;
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelSide, side);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelLift, lift);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        private static float ClampSide(float side) => ClampFinite(side, -XingShuConfigKeys.HandOrganizerPanelSideMax, XingShuConfigKeys.HandOrganizerPanelSideMax, 0f);
        private static float ClampLift(float lift) => ClampFinite(lift, 0f, XingShuConfigKeys.HandOrganizerPanelLiftMax, 0f);

        internal static void ResetDefaults()
        {
            EnsureConfigLoaded();
            _enabled = XingShuConfigKeys.HandOrganizerEnabledDefault;
            _merge = XingShuConfigKeys.HandOrganizerDefaultMergeDefault;
            _sort = HandCardOrganizerPolicy.ReadSort(XingShuConfigKeys.HandOrganizerDefaultSortDefault);
            _showPanel = XingShuConfigKeys.HandOrganizerShowPanelDefault;
            _panelLocked = XingShuConfigKeys.HandOrganizerPanelLockedDefault;
            _panelStyle = (HandPanelStyle)XingShuConfigKeys.HandOrganizerPanelStyleDefault;
            _panelSize = XingShuConfigKeys.HandOrganizerPanelSizeDefault;
            _panelSide = _panelLift = 0f;

            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerEnabled, _enabled);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, _merge);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerDefaultSort, (int)_sort);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerShowPanel, _showPanel);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerPanelLocked, _panelLocked);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerPanelStyle, (int)_panelStyle);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelSize, _panelSize);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelSide, _panelSide);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerPanelLift, _panelLift);
            XingShuConfigService.Save();

            if (_instance != null)
            {
                _instance._filter.ShowAll();
                _instance.MarkDirtyAndRefresh();
            }
        }

        private static void EnsureConfigLoaded()
        {
            if (_configLoaded) return;
            _configLoaded = true;
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerEnabled, XingShuConfigKeys.HandOrganizerEnabledDefault);
            _merge = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, XingShuConfigKeys.HandOrganizerDefaultMergeDefault);
            _sort = HandCardOrganizerPolicy.ReadSort(XingShuConfigService.GetInt(XingShuConfigKeys.HandOrganizerDefaultSort, XingShuConfigKeys.HandOrganizerDefaultSortDefault));
            _showPanel = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerShowPanel, XingShuConfigKeys.HandOrganizerShowPanelDefault);
            _panelLocked = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerPanelLocked, XingShuConfigKeys.HandOrganizerPanelLockedDefault);
            int style = XingShuConfigService.GetInt(XingShuConfigKeys.HandOrganizerPanelStyle, XingShuConfigKeys.HandOrganizerPanelStyleDefault);
            _panelStyle = (HandPanelStyle)(style >= (int)HandPanelStyle.Tabs && style <= (int)HandPanelStyle.Badges ? style : XingShuConfigKeys.HandOrganizerPanelStyleDefault);
            _panelSize = ClampFinite(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerPanelSize, XingShuConfigKeys.HandOrganizerPanelSizeDefault), XingShuConfigKeys.HandOrganizerPanelSizeMin, XingShuConfigKeys.HandOrganizerPanelSizeMax, XingShuConfigKeys.HandOrganizerPanelSizeDefault);
            _panelSide = ClampSide(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerPanelSide, 0f));
            _panelLift = ClampLift(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerPanelLift, 0f));
        }

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            EnsureConfigLoaded();
        }

        private void Update()
        {
            // Without the panel on screen the key belongs to whatever is there instead.
            if (_panel.Visible && XingShuHotkeys.TryConsume(XingShuShortcut.HandOrganizerToggle, "XingShu.HandOrganizer"))
            {
                _panel.ToggleSecondRow();
            }
            // The card that is taken has to be the one that is seen under the pointer, and the panel goes before the cards.
            // The stage looks once a frame, for whoever asks first: the camera does, after the game has moved cards of its
            // own accord. So this comes before it, and should the camera have been first, the stage looks once more.
            if (Stage.inst != null && (_presenter.Active || _panel.Visible || _stoppedCard != null))
            {
                double now = GetUtcSeconds();
                try
                {
                    EndLostDrag(now);
                    _presenter.ShowAgain(_ui?.container_Card);
                    _panel.Point(now);
                }
                catch (Exception ex)
                {
                    GiveUp(ex, now);
                }
                LookedField?.SetValue(Stage.inst, NotYet);
                _ = Stage.inst.touchTarget;
                _panel.Notice();
            }
            // The stage asks once a frame, right before it draws. This is for when it does not.
            if (Time.frameCount - _tickedFrame > 1) TickSafe();
        }

        private void LateUpdate()
        {
            // A card that is picked up now goes on from where it is seen, not from where the game has moved it since.
            if (_presenter.Active) _presenter.ShowAgain(_ui?.container_Card);
        }

        private void OnDestroy()
        {
            ClearSession(restoreLayout: true);
            if (_instance == this)
            {
                _instance = null;
            }
        }

        #endregion

        #region Core Tick & Native Synchronization

        private void MarkDirtyAndRefresh()
        {
            _dirty = true;
            _retryAfterUtc = _quietUntilUtc = 0.0;
            TickSafe();
        }

        private void TickSafe()
        {
            double now = GetUtcSeconds();
            _tickedFrame = Time.frameCount;
            if (_ticking || now < _retryAfterUtc)
            {
                return;
            }
            _ticking = true;
            try
            {
                TickCore(now);
                SayReady();
            }
            catch (Exception ex)
            {
                GiveUp(ex, now);
            }
            finally
            {
                _ticking = false;
            }
        }

        // Only after a turn that went well. While something keeps failing, every new try would look like a recovery.
        private void SayReady()
        {
            if (!_readyUnsaid) return;
            _readyUnsaid = false;
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(LogPrefix + "ready; enabled=" + _enabled + "; panel=" + _showPanel
                + "; style=" + _panelStyle + "; cards=" + (_attachedData?.Count ?? 0) + "; replay=" + _attachedReplay);
        }

        // Shows the hand as the game does, and tries again after a while.
        private void GiveUp(Exception ex, double now)
        {
            try { ClearSession(restoreLayout: true); } catch { }
            if (now >= _quietUntilUtc)
            {
                Report("手牌整理异常，已安全还原原版显示并将自动重试：", ex);
                _quietUntilUtc = now + ErrorQuietSeconds;
            }
            _retryAfterUtc = now + ErrorBackoffSeconds;
        }

        // The game has turned the log of Unity off by the time it loads us, so this goes to our own as well.
        internal static void Report(string what, Exception ex)
        {
            Debug.LogWarning(LogPrefix + what + ex.Message);
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(LogPrefix + what + ex);
        }

        private void TickCore(double now)
        {
            if (!TryGetBattleHandContext(out GameLogicManager game, out BattlePlayerData self, out HandCardPanel panel))
            {
                if (_sessionBound)
                {
                    ClearSession(restoreLayout: true);
                }
                return;
            }

            bool isReplay = game.replay?.Session?.IsReplay ?? false;
            List<HandCardData> handCards = self.cardContainer._HandCards;
            bool sessionChanged = _sessionBound && (
                _attachedPlayer != self
                || _playerId != self.player.Id
                || _attachedData != handCards
                || _attachedReplay != isReplay);
            bool uiChanged = panel != null && _ui != panel.UIObject;

            if (panel != null && (uiChanged || sessionChanged || _signals != game.card.signal))
            {
                bool preserveMode = _sessionBound && _attachedReplay == isReplay && !sessionChanged;
                ClearSession(restoreLayout: !sessionChanged);
                if (!preserveMode) _filter.ShowAll();

                _ui = panel.UIObject;
                _attachedPanel = panel;
                _attachedPlayer = self;
                _attachedData = handCards;
                _attachedReplay = isReplay;
                _replayRefreshPending = isReplay;
                _sessionBound = true;
                _readyUnsaid = true;

                BindNativeSignals(game.card.signal, self.player.Id);
            }

            if (!_sessionBound)
            {
                return;
            }

            if (!_enabled)
            {
                _filter.ShowAll();
                _panel.Hide();
                RestoreDisplay(restoreLayout: true);
                return;
            }

            if (panel == null || panel.UIObject == null || panel.UIObject.isDisposed)
            {
                _panel.Hide();
                return;
            }

            HearPanel(now);
            GComponent container = panel.UIObject.container_Card;
            bool draggingCard = IsCardDragging(panel);
            bool blockingWindow = HasBlockingWindow();
            bool handReady = CanArrangeCards(panel, draggingCard);
            bool handVisible = CanShowToolbar(panel) && (isReplay || handCards.Count > 0);

            var gate = new HandToolbarGate(
                _enabled,
                _sessionBound,
                _showPanel,
                blockingWindow,
                draggingCard,
                handReady,
                handVisible);

            // With the panel switched off nothing says that cards are hidden. A window that is in front of it for a
            // while is no reason to forget what has been chosen: playing a card at somebody opens one.
            if (!_showPanel) _filter.ShowAll();

            bool collected = gate.CanArrange && TryCollectCards(
                panel,
                handCards,
                _byGuid,
                _ordered,
                self.cardContainer.PreUseCardGuid,
                isReplay);

            // Replay PVE initial sync helper
            if (_replayRefreshPending && gate.CanArrange && !blockingWindow)
            {
                if (collected)
                {
                    _replayRefreshPending = false;
                }
                else if (handCards.Count > 0 && HasKnownReplayCards(handCards))
                {
                    _replayRefreshPending = false;
                    game.card.signal.resetSelfCardList.Dispatch(self.player.Id);
                    collected = TryCollectCards(
                        panel,
                        handCards,
                        _byGuid,
                        _ordered,
                        self.cardContainer.PreUseCardGuid,
                        requireExactData: true);
                }
            }

            HandCardLayoutPlan plan = null;
            if (collected)
            {
                BuildDescriptors(handCards, IsQuickResponseWindow(), now);
                FollowHand(game, isReplay, now);
                plan = GetOrBuildPlan();
                _liveCounts = plan.Counts;
            }
            _liveHandLimit = GetHandLimit(game);

            bool zoomed = (int)CardPool.ShowCardStatus == 1;
            // A replay knows the cards only once it has shown them.
            bool unknown = isReplay && (!collected || (handCards.Count == 0 && self.cardContainer.CardCount > 0));
            _panel.Step(panel.UIObject, new HandPanelOrder
            {
                Style = _panelStyle,
                Size = _panelSize,
                Side = _panelSide,
                Lift = _panelLift,
                Locked = _panelLocked,
                Merge = _merge,
                Sort = _sort != HandCardSortMode.Original,
                Enlarged = zoomed,
                Cards = unknown ? (int?)null : handCards.Count,
                Limit = _liveHandLimit,
                Filter = _filter.Filter,
                Counts = _liveCounts,
                Visible = gate.ToolbarVisible,
                Interactive = gate.ToolbarInteractive,
            }, now);
            _preview = _panel.Preview;

            if (collected)
            {
                bool arranged = _merge
                    || _sort != HandCardSortMode.Original
                    || _filter.Filter != HandCardFilterMode.All
                    || _preview != HandCardFilterMode.All;
                if (arranged || _presenter.Active)
                {
                    _presenter.Apply(
                        container,
                        _ordered,
                        _descriptors,
                        plan,
                        _preview,
                        zoomed,
                        now);

                    if (!arranged && _presenter.CanReleaseLayout(_ordered))
                    {
                        _presenter.Forget();
                    }
                }
            }
            else if (_presenter.Active)
            {
                _presenter.Hold(
                    container,
                    DraggedCard(panel),
                    (int)CardPool.ShowCardStatus == 2,
                    now);
            }
        }

        // What has been clicked on the panel since the last time, and where it has been put.
        private void HearPanel(double now)
        {
            if (_panel.TakePlace(out float side, out float lift)) SetPanelPlace(side, lift);
            HandPanelCell cell = _panel.TakeClick();
            switch (cell)
            {
                case HandPanelCell.None:
                    break;
                case HandPanelCell.Merge:
                    SetMerge(!_merge);
                    break;
                case HandPanelCell.Sort:
                    SetSort(_sort == HandCardSortMode.Original ? HandCardSortMode.Category : HandCardSortMode.Original);
                    break;
                case HandPanelCell.Settings:
                    XingShuUICenter.OpenHandOrganizerPage();
                    break;
                default:
                    _filter.Choose(HandCardPanelState.FilterOf(cell), _liveCounts, now);
                    break;
            }
        }

        private void BuildDescriptors(List<HandCardData> data, bool quickResponse, double now)
        {
            _guids.Clear();
            for (int i = 0; i < data.Count; i++) _guids.Add(data[i].Guid);
            _places.Look(_guids);
            _descriptors.Clear();
            for (int i = 0; i < data.Count; i++)
            {
                UIHandCard_Button_Card card = _ordered[i];
                HandCardData datum = data[i];
                bool isPending = card.com_Card == null || !card.com_Card.visible || _presenter.IsLeaving(card);
                bool draggable = card.draggable;
                CardInfoConfigure cfg = datum.Config;
                HandCardFace face = _faces.Of(datum.Guid, new HandCardFace(
                    datum.CardId,
                    datum.IsTemp,
                    datum.PurifyNum,
                    datum.BattleCost,
                    cfg != null
                        ? HandCardOrganizerPolicy.ClassifyCard((int)cfg.CardType, (int)cfg.EffectType)
                        : HandCardCategory.Effect,
                    cfg != null && (int)cfg.CardType == 8,
                    (card.com_Card as UICom_Card)?.txt_Name?.text), now);
                bool quickProtected = quickResponse && draggable;

                _descriptors.Add(new HandCardDescriptor(
                    i,
                    face.CardId,
                    face.IsTemp,
                    face.PurifyNum,
                    face.BattleCost,
                    draggable,
                    isPending,
                    face.Category,
                    quickProtected,
                    face.IsCurse,
                    _places.Of(datum.Guid)));
            }
        }

        private void FollowHand(GameLogicManager game, bool isReplay, double now)
        {
            bool lookedAt = false;
            for (int i = 0; i < _descriptors.Count; i++) lookedAt |= _ordered[i].sortingOrder == 100 && !_descriptors[i].IsPending;
            // A card that answers the card of somebody else can be dragged as well, and the game leaves it so when
            // the answer is no. Only this says that it is our turn.
            bool ourTurn = game.action.playerAction == PlayerActionEnum.CARD;
            bool news = _news.Look(_guids, _descriptors, _filter.Filter, ourTurn, game.room.curRoomInfo.Round);
            // Nobody plays a replay, and the cards of others keep coming in.
            _filter.Follow(_descriptors, news && !isReplay, lookedAt, now);
        }

        private HandCardLayoutPlan GetOrBuildPlan()
        {
            bool changed = _dirty
                || _lastPlan == null
                || _lastFilter != _filter.Filter
                || _lastMerge != _merge
                || _lastSort != _sort
                || _lastDescriptors.Count != _descriptors.Count;

            if (!changed)
            {
                for (int i = 0; i < _descriptors.Count; i++)
                {
                    if (!_lastDescriptors[i].Equals(_descriptors[i]))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed)
            {
                _lastPlan = HandCardOrganizerPolicy.BuildPlan(
                    _descriptors,
                    _filter.Filter,
                    _merge,
                    _sort);
                _lastDescriptors.Clear();
                for (int i = 0; i < _descriptors.Count; i++)
                {
                    _lastDescriptors.Add(_descriptors[i]);
                }
                _lastFilter = _filter.Filter;
                _lastMerge = _merge;
                _lastSort = _sort;
                _dirty = false;
                _places.Share(_guids, _lastPlan, _merge);
            }

            return _lastPlan;
        }

        private void BindNativeSignals(CardSignal cardSignals, long selfId)
        {
            _playerId = selfId;
            _signals = cardSignals;
            if (_signals != null)
            {
                _signals.resetCardList.AddListener(OnHandRefreshed);
                _signals.resetSelfCardList.AddListener(OnSelfHandRefreshed);
            }
            _stage = Stage.inst;
            if (_stage != null)
            {
                _stage.beforeUpdate += TickSafe;
            }
        }

        private void UnbindNativeSignals()
        {
            if (_signals != null)
            {
                try { _signals.resetCardList.RemoveListener(OnHandRefreshed); } catch { }
                try { _signals.resetSelfCardList.RemoveListener(OnSelfHandRefreshed); } catch { }
                _signals = null;
            }
            if (_stage != null)
            {
                try { _stage.beforeUpdate -= TickSafe; } catch { }
                _stage = null;
            }
            _playerId = 0L;
        }

        private void OnHandRefreshed()
        {
            _dirty = true;
            TickSafe();
        }

        private void OnSelfHandRefreshed(long id)
        {
            if (id == _playerId)
            {
                OnHandRefreshed();
            }
        }

        private void RestoreDisplay(bool restoreLayout)
        {
            if (!_presenter.Active) return;
            // The cards are gone before us when the game closes, and only what is drawn knows of it.
            if (_ui == null || _ui.displayObject.isDisposed || _ui.container_Card == null || _ui.container_Card.displayObject.isDisposed)
            {
                _presenter.Forget();
                return;
            }
            bool canCollect = restoreLayout
                && _attachedPanel != null
                && _attachedData != null
                && !IsCardDragging(_attachedPanel)
                && TryCollectCards(
                    _attachedPanel,
                    _attachedData,
                    _byGuid,
                    _ordered,
                    _attachedPlayer?.cardContainer?.PreUseCardGuid);
            _presenter.Restore(_ui.container_Card, canCollect ? _ordered : null, (int)CardPool.ShowCardStatus == 1);
        }

        private void ClearSession(bool restoreLayout)
        {
            try
            {
                UnbindNativeSignals();
                RestoreDisplay(restoreLayout);
            }
            finally
            {
                try
                {
                    _presenter.Forget();
                    _panel.Dispose();
                }
                finally
                {
                    _ui = null;
                    _stoppedCard = null;
                    _attachedPanel = null;
                    _attachedData = null;
                    _attachedPlayer = null;
                    _attachedReplay = false;
                    _replayRefreshPending = false;
                    _lastDescriptors.Clear();
                    _lastPlan = null;
                    _ordered.Clear();
                    _byGuid.Clear();
                    _descriptors.Clear();
                    _news.Forget();
                    _places.Forget();
                    _faces.Forget();
                    _preview = HandCardFilterMode.All;
                    _sessionBound = false;
                    _readyUnsaid = false;
                    _dirty = true;
                    _liveCounts = default;
                    _liveHandLimit = null;
                }
            }
        }

        #endregion

        #region Native Context Helpers

        private static bool TryGetBattleHandContext(out GameLogicManager game, out BattlePlayerData self, out HandCardPanel panel)
        {
            game = null;
            self = null;
            panel = null;

            if (!SimpleSingletonProvider<SceneManager>.hasInstance
                || (int)SimpleSingletonProvider<SceneManager>.inst.currentType.Value != 3
                || !SimpleSingletonProvider<GameLogicManager>.hasInstance
                || !SimpleSingletonProvider<UIManager>.hasInstance)
            {
                return false;
            }

            game = SimpleSingletonProvider<GameLogicManager>.inst;
            if (game == null || game.battle == null || game.card == null || game.action == null)
            {
                return false;
            }

            bool isReplay = game.replay?.Session?.IsReplay ?? false;
            RoomInfo roomInfo = game.room?.curRoomInfo;
            if (roomInfo == null)
            {
                return false;
            }
            if ((int)(game.room?.roomController?.roomStateType).GetValueOrDefault() == 5)
            {
                return false;
            }
            if (isReplay)
            {
                // The game lays out no hand in the replay of a match between players.
                if (!roomInfo.IsPVE())
                {
                    return false;
                }
            }
            else
            {
                // MapType 2 & 10 are non-standard modes without standard hand management
                if (roomInfo.MapType == 2 || roomInfo.MapType == 10)
                {
                    return false;
                }
                if (game.watch != null && game.watch.PlayerIsWatcher())
                {
                    return false;
                }
            }

            self = game.battle.GetSelfPlayerData();
            if (self == null || self.cardContainer == null || (!isReplay && !game.account.IsSelf(self.player.Id)))
            {
                return false;
            }

            HandCardPanel hc = game.battle.handCard;
            if ((!isReplay || game.battle.clientFinishReady)
                && hc != null
                && hc.IsOpen()
                && hc.UIObject != null
                && !hc.UIObject.isDisposed
                && hc.UIObject.onStage
                && hc.UIObject.container_Card != null
                && !hc.UIObject.container_Card.isDisposed)
            {
                panel = hc;
            }
            return true;
        }

        private static int? GetHandLimit(GameLogicManager game)
        {
            RoomInfo info = game?.room?.curRoomInfo;
            GameModeConfigure gm = StaticConfigure.GameMode;
            if (info == null || gm == null || gm.InfoDict == null) return null;
            if (!gm.InfoDict.TryGetValue(info.MapType, out GameModeInfoConfigure modeCfg) || modeCfg == null) return null;
            return modeCfg.CardInHandLimit >= 0 ? (int?)modeCfg.CardInHandLimit : null;
        }

        private static bool HasBlockingWindow()
        {
            GRoot root = GRoot.inst;
            if (root == null) return true;
            if (root.hasModalWindow || root.modalWaiting) return true;

            int count = root.numChildren;
            for (int i = 0; i < count; i++)
            {
                if (!(root.GetChildAt(i) is Window win) || win.isDisposed || !win.isShowing || !win.visible || !win.onStage)
                {
                    continue;
                }
                if (win is ExpressionWindow expr && expr.IsMapTool) return true;
                if (win is FightWindow)
                {
                    if (!(win.contentPane is UIFightWindow fight) || fight.step == null) return true;
                    // 1 asks whether to fight at all, and can be put aside to look at the board and the hand.
                    if (fight.step.selectedIndex != 0 && !NativeHideUiHelper.IsWindowInHideUi(win)) return true;
                    continue;
                }
                if (win is CardWindow)
                {
                    // 1 asks for a target, 3 for one of two cards. 2 shows a card that has been played: not in the way.
                    if (!(win.contentPane is UICardWindow asking) || asking.showContent == null) return true;
                    if (asking.showContent.selectedIndex == 1 || asking.showContent.selectedIndex == 3) return true;
                    continue;
                }
                if (win is SkillWindow
                    || win is LoseCardWindow
                    || win is BattleMonsterWindow
                    || win is ChooseRoundCardWindow
                    || win is DisplayCardWindow
                    || win is LandShopWindow
                    || win is LandBuildShopWindow
                    || win is ATMWindow
                    || win is LandLotteryWindow
                    || win is LandBatteryWindow
                    || win is LandPursuitWindow
                    || win is StoryWindow
                    || win is BattlePlayerInfoWindow
                    || win is AccountInfoWindow
                    || win is PlayerRenameWindow)
                {
                    // The shops, the bank and the like have a button to look past them.
                    if (!NativeHideUiHelper.IsWindowInHideUi(win)) return true;
                }
            }
            return false;
        }

        private static bool IsQuickResponseWindow()
        {
            GRoot root = GRoot.inst;
            if (root == null) return false;
            int count = root.numChildren;
            for (int i = 0; i < count; i++)
            {
                if (root.GetChildAt(i) is CardWindow cw && cw.isShowing && cw.visible
                    && cw.contentPane is UICardWindow uiCw
                    && uiCw.showContent != null && uiCw.showContent.selectedIndex == 2
                    && uiCw.com_CardResult?.btn_CancelQuickCard != null
                    && uiCw.com_CardResult.btn_CancelQuickCard.visible)
                {
                    return true;
                }
            }
            return false;
        }

        // The game takes a card from the pointer when time runs out, a skill is used or the hand changes. Nobody hears
        // then that it is let go of: it hangs there and counts as dragged until another one is, and the game ends that
        // drag along with it, which may play the card.
        // Only before the stage has handed out the events of the frame does this tell that nothing is held.
        private void EndLostDrag(double now)
        {
            var card = GObject.draggingObject as UIHandCard_Button_Card;
            if (Stage.inst.touchCount > 0)
            {
                // Picked up once more: this drag ends by itself.
                if (card != null && card == _stoppedCard) _stoppedCard = null;
                return;
            }
            if (card == null) card = _stoppedCard;
            _stoppedCard = null;
            if (card == null) return;
            if (!card.isDisposed) card.StopDrag();
            UIFight_Card table = FightTable();
            if (table != null) table.showHotZone.selectedIndex = 0;
            // Not only the hand that is arranged here: the maps for beginners have one as well.
            UIHandCardPanel hand = SimpleSingletonProvider<GameLogicManager>.hasInstance
                ? SimpleSingletonProvider<GameLogicManager>.inst.battle?.handCard?.UIObject : null;
            if (hand != null && hand.isDisposed) hand = null;
            if (hand != null && hand.launchHotZone != null) hand.launchHotZone.selectedIndex = 0;
            if (card.isDisposed || card.IsRelease || card.parent == null || card.sortingOrder != 100) return;
            if (card.parent != hand?.container_Card && card.parent != table) return;
            // There the game may play a card on its own accord, and moves it meanwhile.
            if (!card.touchable) return;
            card.ZoomOutCard(true);
            // Shut since the drag began.
            card.onRollOver.Release();
            card.onRollOut.Release();
            _presenter.TakeBack(card, now);
        }

        // A fight has cards and a drop zone of its own.
        private static UIFight_Card FightTable()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return null;
            var window = FightField?.GetValue(SimpleSingletonProvider<UIManager>.inst) as FightWindow;
            if (window == null || window.isDisposed || !(window.contentPane is UIFightWindow fight) || fight.isDisposed) return null;
            var cardTable = fight.com_Card;
            return cardTable != null && !cardTable.isDisposed && cardTable.showHotZone != null ? cardTable : null;
        }

        // The overlay input ends lost drags of every kind and may come first. The game does not hear of that either, so
        // the lit drop zone and the raised card are still to be seen to.
        internal static void NoteStoppedDrag(GObject dragged)
        {
            if (!(dragged is UIHandCard_Button_Card card)) return;
            // At once: the fight outlives the hand when the game connects anew.
            UIFight_Card table = FightTable();
            if (table != null) table.showHotZone.selectedIndex = 0;
            if (_instance != null) _instance._stoppedCard = card;
        }

        private static UIHandCard_Button_Card DraggedCard(HandCardPanel panel)
        {
            return GObject.draggingObject is UIHandCard_Button_Card card && card.draggable
                && card.parent != null && card.parent == panel?.UIObject?.container_Card ? card : null;
        }

        private static bool IsCardDragging(HandCardPanel panel)
        {
            GObject dragging = GObject.draggingObject;
            return dragging is UIHandCard_Button_Card ? DraggedCard(panel) != null : dragging != null;
        }

        private static bool CanShowToolbar(HandCardPanel panel)
        {
            UIHandCardPanel ui = panel.UIObject;
            GComponent container = ui.container_Card;
            return ui.visible && ui.onStage && ui.scaleX > 0.01f && ui.scaleY > 0.01f
                && container.visible && container.onStage && container.scaleX > 0.01f && container.scaleY > 0.01f
                && (int)CardPool.ShowCardStatus != 2;
        }

        private static bool CanArrangeCards(HandCardPanel panel, bool draggingCard)
        {
            UIHandCardPanel ui = panel.UIObject;
            GComponent container = ui.container_Card;
            return !ui.isDisposed && !container.isDisposed && container.onStage
                && !draggingCard
                && (int)CardPool.ShowCardStatus != 2;
        }

        private static bool TryCollectCards(
            HandCardPanel panel,
            List<HandCardData> data,
            Dictionary<int, UIHandCard_Button_Card> byGuid,
            List<UIHandCard_Button_Card> ordered,
            int? pendingGuid = null,
            bool requireExactData = false)
        {
            byGuid.Clear();
            ordered.Clear();
            GComponent container = panel.UIObject.container_Card;
            int childCount = container.numChildren;
            for (int i = 0; i < childCount; i++)
            {
                if (!(container.GetChildAt(i) is UIHandCard_Button_Card card) || card.isDisposed || card.IsRelease)
                {
                    continue;
                }
                if (card.CardData == null || card.com_Card == null
                    || (!card.com_Card.visible && card.CardData.Guid != pendingGuid)
                    || byGuid.ContainsKey(card.CardData.Guid))
                {
                    return false;
                }
                byGuid.Add(card.CardData.Guid, card);
            }

            for (int i = 0; i < data.Count; i++)
            {
                if (!byGuid.TryGetValue(data[i].Guid, out UIHandCard_Button_Card match)
                    || (requireExactData && match.CardData != data[i]))
                {
                    return false;
                }
                ordered.Add(match);
                byGuid.Remove(data[i].Guid);
            }

            foreach (UIHandCard_Button_Card leftover in byGuid.Values)
            {
                if (leftover.CardData.Guid != pendingGuid || leftover.com_Card.visible)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool HasKnownReplayCards(List<HandCardData> data)
        {
            for (int i = 0; i < data.Count; i++)
            {
                if (data[i].CardId <= 0 || data[i].Config == null) return false;
            }
            return true;
        }

        private static double GetUtcSeconds()
        {
            return DateTime.UtcNow.Ticks / 10000000.0;
        }

        private static float ClampFinite(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return Mathf.Clamp(v, min, max);
        }

        #endregion

        #region Hand Fan Presentation

        private sealed class HandFanPresenter
        {
            // A card that has been dragged out of the hand is Out until the game puts it back, unless it is played,
            // and then goes Home until it is there.
            private enum Trip { None, Out, Home }

            private sealed class CardState
            {
                internal readonly int Guid;
                internal readonly HandFanMotionState Motion;
                internal int Slot;
                internal bool Hidden;
                // It has had a place in the fan. Before that only the game knows where it is.
                internal bool Placed;
                internal bool Hovered;
                // Where the last frame showed it. It goes on from there, whatever the game has set since.
                internal OrganizerCardPose Shown;
                // That was up to the hand. A card that is raised, dragged or on its way down follows the game.
                internal bool Ours;
                internal Trip Trip;
                // The pointer rests on another kind of card in the panel: this one steps back.
                internal bool Aside;
                internal GGraph Shade;
                internal float Slid;
                internal bool HasKey;
                internal bool Pending;
                internal HandCardMergeKey Key;
                internal int StackCount;
                internal int VisualOrder;
                internal readonly HandCardBadge Badge = new HandCardBadge();

                internal CardState(UIHandCard_Button_Card card, double now)
                {
                    Guid = card.CardData.Guid;
                    Shown = ReadPose(card);
                    Motion = new HandFanMotionState(Shown, now);
                }
            }

            private readonly Dictionary<UIHandCard_Button_Card, CardState> _states = new Dictionary<UIHandCard_Button_Card, CardState>(16);
            private readonly List<UIHandCard_Button_Card> _expired = new List<UIHandCard_Button_Card>(16);
            private readonly HashSet<UIHandCard_Button_Card> _currentSet = new HashSet<UIHandCard_Button_Card>();
            private readonly Dictionary<HandCardMergeKey, OrganizerCardPose> _prevGroupPoses = new Dictionary<HandCardMergeKey, OrganizerCardPose>(16);
            private readonly Dictionary<HandCardMergeKey, OrganizerCardPose> _repPoses = new Dictionary<HandCardMergeKey, OrganizerCardPose>(16);

            internal bool Active => _states.Count > 0;

            /// <summary>
            /// Let go of where cards are played. The game takes it away a moment later, but the hand need not wait.
            /// Until then nothing in the hand can be touched. A card that is not played is put back at once.
            /// </summary>
            internal bool IsLeaving(UIHandCard_Button_Card card)
            {
                return _states.TryGetValue(card, out CardState st) && st.Trip == Trip.Out
                    && (card.sortingOrder == 100 || !card.parent.touchable);
            }

            /// <summary>Let go of without the game having heard of it: it goes home from where it is.</summary>
            internal void TakeBack(UIHandCard_Button_Card card, double now)
            {
                if (!_states.TryGetValue(card, out CardState st)) return;
                st.Trip = Trip.Home;
                st.Hovered = false;
                st.Shown = ReadPose(card);
                st.Motion.Snap(st.Shown, now);
            }

            internal void Apply(
                GComponent container,
                IReadOnlyList<UIHandCard_Button_Card> ordered,
                IReadOnlyList<HandCardDescriptor> descriptors,
                HandCardLayoutPlan plan,
                HandCardFilterMode preview,
                bool zoomed,
                double now)
            {
                _prevGroupPoses.Clear();
                foreach (CardState st in _states.Values)
                {
                    st.Ours = false;
                    if (!st.Hidden && !st.Pending && st.HasKey)
                    {
                        _prevGroupPoses[st.Key] = st.Motion.Current;
                    }
                }

                PruneInvalid(container);

                _currentSet.Clear();
                for (int i = 0; i < ordered.Count; i++) _currentSet.Add(ordered[i]);

                _expired.Clear();
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    if (!_currentSet.Contains(kv.Key))
                    {
                        SetAside(kv.Key, kv.Value, false);
                        DropBadge(kv.Value);
                        _expired.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _expired.Count; i++) _states.Remove(_expired[i]);

                int visibleCount = plan.VisibleSlots.Length;
                int awaited = -1;

                // 1. Handle pending & non-visible (filtered or merged-away) cards
                for (int i = 0; i < ordered.Count; i++)
                {
                    UIHandCard_Button_Card card = ordered[i];
                    CardState st = GetOrCreateState(card, now);
                    st.Slot = i;
                    st.Pending = descriptors[i].IsPending;

                    if (st.Pending)
                    {
                        st.Hovered = false;
                        SetAside(card, st, false);
                        DropBadge(st);
                        continue;
                    }

                    if (plan.SlotToVisualIndex[i] >= 0)
                    {
                        continue;
                    }

                    st.Key = descriptors[i].Key;
                    st.HasKey = true;
                    int top = plan.SlotToRepresentativeSlot[i];
                    if (!st.Hidden && top >= 0 && top != awaited && _states.TryGetValue(ordered[top], out CardState topState) && topState.Trip != Trip.None)
                    {
                        // The rest of a stack stays in sight until the card on its way back is there.
                        awaited = top;
                        int place = plan.SlotToVisualIndex[top];
                        Place(card, st, place, plan.VisibleSlots[place].StackCount - 1);
                        continue;
                    }
                    SetAside(card, st, false);
                    DropBadge(st);

                    if (!st.Hidden)
                    {
                        if (card.sortingOrder == 100)
                        {
                            card.ZoomOutCard(false);
                        }
                        st.Motion.Snap(ReadPose(card), now);
                        st.Hidden = true;
                        st.Hovered = false;
                        st.Trip = Trip.None;
                    }
                    card.visible = false;
                }

                // 2. Position & badge every visible slot in left-to-right visual order
                _repPoses.Clear();
                for (int vIdx = 0; vIdx < visibleCount; vIdx++)
                {
                    HandCardSlotPlan slot = plan.VisibleSlots[vIdx];
                    UIHandCard_Button_Card card = ordered[slot.RepresentativeSlot];
                    CardState st = GetOrCreateState(card, now);

                    // Seamless representative handoff: if this card was hidden inside a merged stack
                    // and just took over as representative (e.g., previous copy was played or unmerged),
                    // start right from the previous group's fan pose! A new card comes from where the game has it.
                    if (st.Hidden && _prevGroupPoses.TryGetValue(slot.Key, out OrganizerCardPose groupPose))
                    {
                        st.Motion.Snap(groupPose, now);
                    }
                    else if (st.Hidden && !st.Placed)
                    {
                        // Dealt while it was filtered out, after a fight for one, and never seen: it is in its
                        // place like the others that were, unless the game is still dealing it.
                        bool dealing = GTween.IsTweening(card, TweenPropType.XY);
                        st.Motion.Snap(dealing ? ReadPose(card) : ComputeNativeFanPose(vIdx, visibleCount, container, zoomed, 0f), now);
                    }

                    st.Key = slot.Key;
                    st.HasKey = true;

                    if (st.Hidden)
                    {
                        st.Hidden = false;
                        card.visible = true;
                    }

                    Place(card, st, vIdx, slot.RepresentativeSlot == awaited ? 1 : slot.StackCount);

                    if (slot.StackCount > 1)
                    {
                        _repPoses[slot.Key] = st.Motion.Current;
                    }
                }

                // 3. Keep merged-away duplicates snapped to their group representative's current pose
                // so unmerging fans them out smoothly from the stack!
                for (int i = 0; i < ordered.Count; i++)
                {
                    if (plan.SlotToVisualIndex[i] < 0 && !descriptors[i].IsPending)
                    {
                        int repSlot = plan.SlotToRepresentativeSlot[i];
                        CardState st = _states[ordered[i]];
                        if (st.Hidden && repSlot >= 0 && _repPoses.TryGetValue(descriptors[i].Key, out OrganizerCardPose repPose))
                        {
                            st.Motion.Snap(repPose, now);
                        }
                    }
                }
                Remember();

                void Place(UIHandCard_Button_Card card, CardState st, int place, int count)
                {
                    bool aside = !HandCardOrganizerPolicy.IsOf(descriptors[st.Slot], preview);
                    SetAside(card, st, aside);
                    if (aside) KeepAside(card);
                    st.VisualOrder = place;
                    st.Placed = true;
                    st.Motion.Retarget(ComputeNativeFanPose(place, visibleCount, container, zoomed, aside ? PreviewSink : 0f), now);
                    PresentCard(card, st, place, now);
                    st.StackCount = count;
                    ShowBadge(card, st);
                }
            }

            internal void Hold(
                GComponent container,
                UIHandCard_Button_Card dragged,
                bool suspendMotion,
                double now)
            {
                PruneInvalid(container);
                if (dragged != null && _states.TryGetValue(dragged, out CardState taken))
                {
                    // A card that is dragged away at once is still on its way up. That ends now: it hangs as far below the
                    // pointer as it still has to go, and only then does the game say what a building does. After that the
                    // game moves it only when the hand changes, into its place all the same and away from the pointer.
                    GTween.Kill(dragged, TweenPropType.XY, taken.Trip != Trip.Out);
                    if (taken.StackCount > 1) LeaveRest(taken, now);
                    taken.Trip = Trip.Out;
                }
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    UIHandCard_Button_Card card = kv.Key;
                    CardState st = kv.Value;
                    st.Ours = false;
                    if (card == dragged || st.Pending || card.com_Card == null || !card.com_Card.visible)
                    {
                        DropBadge(st);
                        continue;
                    }
                    if (st.Hidden)
                    {
                        card.visible = false;
                        continue;
                    }
                    if (st.Aside) KeepAside(card);
                    if (!suspendMotion)
                    {
                        PresentCard(card, st, st.VisualOrder, now);
                    }
                    ShowBadge(card, st);
                }
                Remember();
            }

            private void Remember()
            {
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states) kv.Value.Shown = ReadPose(kv.Key);
            }

            /// <summary>
            /// Puts the cards back where they were drawn last. One that is raised, dragged or on its way down follows
            /// the game, and is where the game has it.
            /// </summary>
            internal void ShowAgain(GComponent container)
            {
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    UIHandCard_Button_Card card = kv.Key;
                    CardState st = kv.Value;
                    if (st.Pending || !IsCurrentCard(card, st, container)) continue;
                    if (st.Hidden)
                    {
                        card.visible = false;
                        continue;
                    }
                    if (!st.Ours || card.sortingOrder == 100) continue;
                    card.SetXY(st.Shown.X, st.Shown.Y);
                    if (card.rotation != st.Shown.Angle) card.rotation = st.Shown.Angle;
                    card.sortingOrder = st.VisualOrder;
                }
            }

            // One card is dragged out of a stack: the rest of it stays where it is.
            private void LeaveRest(CardState taken, double now)
            {
                UIHandCard_Button_Card next = null;
                CardState rest = null;
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    CardState st = kv.Value;
                    if (st == taken || st.Pending || !st.HasKey || !st.Key.Equals(taken.Key)) continue;
                    if (!st.Hidden)
                    {
                        // Another one is still on its way back to it.
                        st.StackCount += taken.StackCount - 1;
                        return;
                    }
                    if (rest == null || st.Slot < rest.Slot)
                    {
                        next = kv.Key;
                        rest = st;
                    }
                }
                if (rest == null) return;
                rest.Hidden = false;
                rest.Motion.Snap(taken.Motion.Target, now);
                rest.VisualOrder = taken.VisualOrder;
                rest.StackCount = taken.StackCount - 1;
                next.visible = true;
            }

            /// <summary>Whether every card is where the game has it.</summary>
            internal bool CanReleaseLayout(IReadOnlyList<UIHandCard_Button_Card> ordered)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    UIHandCard_Button_Card card = ordered[i];
                    if (!_states.TryGetValue(card, out CardState st)
                        || st.Hidden
                        || st.Hovered
                        || st.Pending
                        || st.Aside
                        || st.VisualOrder != i
                        || !st.Motion.Current.IsNear(st.Motion.Target)
                        || GTween.IsTweening(card, TweenPropType.XY)
                        || GTween.IsTweening(card, TweenPropType.Rotation))
                    {
                        return false;
                    }
                }
                return true;
            }

            internal void Restore(GComponent container, IReadOnlyList<UIHandCard_Button_Card> ordered, bool zoomed)
            {
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    if (IsCurrentCard(kv.Key, kv.Value, container) && kv.Value.Hidden && !kv.Value.Pending)
                    {
                        kv.Key.visible = true;
                    }
                }
                if (ordered != null && Active)
                {
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        UIHandCard_Button_Card card = ordered[i];
                        OrganizerCardPose target = ComputeNativeFanPose(i, ordered.Count, container, zoomed, 0f);
                        SyncNativeTargets(card, target);
                        if (card.sortingOrder != 100)
                        {
                            card.sortingOrder = i;
                            card.TweenMove(new Vector2(target.X, target.Y), 0.18f).SetEase(EaseType.CubicOut);
                            card.TweenRotate(target.Angle, 0.18f).SetEase(EaseType.CubicOut);
                        }
                    }
                }
                Forget();
            }

            internal void Forget()
            {
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    SetAside(kv.Key, kv.Value, false);
                    DropBadge(kv.Value);
                }
                _states.Clear();
                _expired.Clear();
                _currentSet.Clear();
                _prevGroupPoses.Clear();
                _repPoses.Clear();
            }

            private CardState GetOrCreateState(UIHandCard_Button_Card card, double now)
            {
                if (!_states.TryGetValue(card, out CardState st) || st.Guid != card.CardData.Guid)
                {
                    if (st != null)
                    {
                        SetAside(card, st, false);
                        DropBadge(st);
                    }
                    st = new CardState(card, now);
                    _states[card] = st;
                }
                return st;
            }

            private void PruneInvalid(GComponent container)
            {
                _expired.Clear();
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    if (!IsCurrentCard(kv.Key, kv.Value, container))
                    {
                        SetAside(kv.Key, kv.Value, false);
                        DropBadge(kv.Value);
                        _expired.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _expired.Count; i++) _states.Remove(_expired[i]);
            }

            private static bool IsCurrentCard(UIHandCard_Button_Card card, CardState state, GComponent container)
            {
                return card != null
                    && !card.isDisposed
                    && !card.IsRelease
                    && card.parent == container
                    && card.CardData != null
                    && card.CardData.Guid == state.Guid;
            }

            private static OrganizerCardPose ComputeNativeFanPose(int index, int count, GComponent container, bool zoomed, float sink)
            {
                float angle = CardHelper.CalculateRotation(index, count);
                (float x, float y) pos = CardHelper.CalculatePosition(
                    new Vector2(container.width * 0.5f, container.height + HandPanelLook.FanMiddle),
                    NativeFanRadius - sink,
                    angle);
                return new OrganizerCardPose(pos.x, pos.y - (zoomed ? HandPanelLook.EnlargedLift : 0f), angle);
            }

            private static OrganizerCardPose ReadPose(UIHandCard_Button_Card card)
            {
                return new OrganizerCardPose(card.x, card.y, card.rotation);
            }

            private static void SyncNativeTargets(UIHandCard_Button_Card card, OrganizerCardPose target)
            {
                card.UpdateCustomRotation(target.Angle);
                card.UpdateCustomPosition((target.X, target.Y));
            }

            private static void PresentCard(UIHandCard_Button_Card card, CardState st, int visualOrder, double now)
            {
                OrganizerCardPose target = st.Motion.Target;
                SyncNativeTargets(card, target);

                // Respect native hover zoom (sortingOrder == 100) completely!
                if (card.sortingOrder == 100)
                {
                    st.Hovered = true;
                    if (st.Trip == Trip.Home) st.Trip = Trip.None;
                    // Lifting takes 0.1 seconds, moving the hand 0.2. What is left of a move would take the card to
                    // where it would be without sorting and merging.
                    float raised = GRoot.inst.height - card.height * NativeRaisedShare * card.scaleX;
                    if (IsFarther(card.x, st.Shown.X, target.X)) card.x = st.Shown.X;
                    if (IsFarther(card.y, st.Shown.Y, raised)) card.y = st.Shown.Y;
                    return;
                }

                // Ensure sorted cards overlap left-to-right cleanly!
                if (card.sortingOrder != visualOrder)
                {
                    card.sortingOrder = visualOrder;
                }

                if (st.Trip == Trip.Out)
                {
                    // The game takes it to where it would be without sorting and merging. We take it from here.
                    st.Trip = Trip.Home;
                    st.Hovered = false;
                    st.Motion.Snap(st.Shown, now);
                    st.Motion.Retarget(target, now);
                }
                else if (st.Hovered)
                {
                    // The game takes it straight down to its place. When the hand has changed it takes it elsewhere.
                    bool astray = Mathf.Abs(card.x - target.X) > 0.5f;
                    if (!astray && GTween.IsTweening(card, TweenPropType.XY)) return;
                    st.Hovered = false;
                    st.Motion.Snap(astray ? st.Shown : ReadPose(card), now);
                    st.Motion.Retarget(target, now);
                }

                st.Ours = true;
                OrganizerCardPose next = st.Motion.Advance(now), old = ReadPose(card);
                if (next.IsNear(target)) st.Trip = Trip.None;
                if (!old.IsNear(next))
                {
                    card.SetXY(next.X, next.Y);
                    card.rotation = next.Angle;
                    // Sorting all parts of the hand again is the dear part of a move. It matters once cards slide
                    // over each other, not while they only sink a little, and once more where they come to rest.
                    st.Slid += Mathf.Abs(next.X - old.X);
                    if (st.Slid > 12f || next.IsNear(target))
                    {
                        st.Slid = 0f;
                        card.InvalidateBatchingState();
                    }
                }
            }

            private static bool IsFarther(float now, float before, float place)
            {
                return Mathf.Abs(now - place) > Mathf.Abs(before - place) + 0.5f;
            }

            // Grey already means "cannot be used" in this game, so a card that steps back keeps its colours and
            // goes dark. The shade is a part of the card: cards lie on each other, and it must not fall on the next.
            private static void SetAside(UIHandCard_Button_Card card, CardState st, bool aside)
            {
                if (st.Aside == aside) return;
                st.Aside = aside;
                bool there = card != null && !card.isDisposed && card.com_Card != null && !card.com_Card.isDisposed;
                if (aside && there)
                {
                    st.Shade = new GGraph { name = "XINGSHU_HandCardShade", touchable = false };
                    GComponent face = card.com_Card;
                    st.Shade.DrawRoundRect(face.width - 2f * ShadeInset, face.height - 2f * ShadeInset, ShadeColor,
                        new[] { ShadeRadius, ShadeRadius, ShadeRadius, ShadeRadius });
                    st.Shade.SetXY(ShadeInset, ShadeInset);
                    face.AddChild(st.Shade);
                    return;
                }
                if (st.Shade != null && !st.Shade.isDisposed)
                {
                    st.Shade.RemoveFromParent();
                    st.Shade.Dispose();
                }
                st.Shade = null;
                if (there && !card.IsRelease) SetGlow(card, true);
            }

            // The game lights the cards that can be played up again whenever it looks at the hand.
            private static void KeepAside(UIHandCard_Button_Card card)
            {
                SetGlow(card, false);
            }

            // Around a dark card the glow would be the brightest thing in the hand.
            private static void SetGlow(UIHandCard_Button_Card card, bool on)
            {
                SetEffect(card.effectOutline, on && card.draggable);
                SetEffect(card.effectOutline_Suggest_Bottom, on && card.effectOutline_Suggest_Bottom?.visible == true);
                SetEffect(card.effectTempCard, on && card.CardData != null && card.CardData.IsTemp);
            }

            private static void SetEffect(GGraph effect, bool on)
            {
                GameObject body = effect?.displayObject?.gameObject;
                if (body != null && body.activeSelf != on) body.SetActive(on);
            }

            private static void ShowBadge(UIHandCard_Button_Card card, CardState st)
            {
                // The shade darkens all of the card.
                if (st.Badge.Show(card.com_Card, st.StackCount) && st.Shade != null && !st.Shade.isDisposed) card.com_Card.AddChild(st.Shade);
            }

            private static void DropBadge(CardState st)
            {
                st.Badge.Drop();
                st.StackCount = 0;
            }
        }

        #endregion
    }
}
