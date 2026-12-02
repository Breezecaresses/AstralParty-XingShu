using System;
using System.Collections.Generic;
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
    /// EaseOutCubic fan motion, crisp stack-count badges, and a dual-skin collapsible & draggable
    /// FairyGUI toolbar for both PC and Android PE.
    /// Never mutates underlying CardContainer._HandCards or server card order.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HandCardOrganizerRuntime : MonoBehaviour
    {
        private const string LogPrefix = "[XingShu HandOrganizer] ";
        private const float NativeFanRadius = 918f;
        private const float NativeFanCenterOffsetY = 810f;
        private const float NativeZoomLiftY = 100f;
        private const float NativeCardBaseScale = 0.44f;
        private const double ErrorBackoffSeconds = 5.0;

        private static HandCardOrganizerRuntime _instance;

        // Persisted settings (loaded once, updated live from F1 UI Center or in-battle toolbar)
        private static bool _configLoaded;
        private static bool _enabled = XingShuConfigKeys.HandOrganizerEnabledDefault;
        private static bool _defaultMerge = XingShuConfigKeys.HandOrganizerDefaultMergeDefault;
        private static HandCardSortMode _defaultSort = (HandCardSortMode)XingShuConfigKeys.HandOrganizerDefaultSortDefault;
        private static bool _showToolbar = XingShuConfigKeys.HandOrganizerShowToolbarDefault;
        private static bool _toolbarCollapsed = XingShuConfigKeys.HandOrganizerToolbarCollapsedDefault;
        private static bool _toolbarLocked = XingShuConfigKeys.HandOrganizerToolbarLockedDefault;
        private static float _toolbarScale = XingShuConfigKeys.HandOrganizerToolbarScaleDefault;
        private static float _toolbarOffsetX = XingShuConfigKeys.HandOrganizerToolbarOffsetXDefault;
        private static float _toolbarOffsetY = XingShuConfigKeys.HandOrganizerToolbarOffsetYDefault;
        private static HandBadgePlacement _badgePlacement = (HandBadgePlacement)XingShuConfigKeys.HandOrganizerBadgePlacementDefault;
        private static float _badgeScale = XingShuConfigKeys.HandOrganizerBadgeScaleDefault;
        private static HandBadgeColorPreset _badgeColor = (HandBadgeColorPreset)XingShuConfigKeys.HandOrganizerBadgeColorDefault;
        private static bool _badgeShowBg = XingShuConfigKeys.HandOrganizerBadgeShowBgDefault;
        private static bool _playableAutoFallback = XingShuConfigKeys.HandOrganizerPlayableFallbackDefault;

        // Live match state (reset cleanly per match/player)
        private UIHandCardPanel _ui;
        private HandCardPanel _attachedPanel;
        private List<HandCardData> _attachedData;
        private BattlePlayerData _attachedPlayer;
        private bool _attachedReplay;
        private bool _replayRefreshPending;
        private CardSignal _signals;
        private Stage _stage;
        private long _playerId;
        private bool _sessionBound;

        private HandCardFilterMode _filter = HandCardFilterMode.All;
        private bool _merge = true;
        private HandCardSortMode _sort = HandCardSortMode.Original;

        private HandCardFilterMode _lastFilter = HandCardFilterMode.All;
        private bool _lastMerge;
        private HandCardSortMode _lastSort = HandCardSortMode.Original;
        private bool _lastPlayableFallback = true;
        private bool _dirty = true;
        private bool _ticking;
        private bool _failedLogged;
        private double _retryAfterUtc;

        // Reusable zero-GC buffers
        private readonly Dictionary<int, UIHandCard_Button_Card> _byGuid = new Dictionary<int, UIHandCard_Button_Card>(16);
        private readonly List<UIHandCard_Button_Card> _ordered = new List<UIHandCard_Button_Card>(16);
        private readonly List<HandCardDescriptor> _descriptors = new List<HandCardDescriptor>(16);
        private readonly List<HandCardDescriptor> _lastDescriptors = new List<HandCardDescriptor>(16);
        private HandCardLayoutPlan _lastPlan;

        private readonly HandFanPresenter _presenter = new HandFanPresenter();
        private readonly OrganizerToolbar _toolbar = new OrganizerToolbar();

        // Live telemetry for F1 UI Center status readout
        private int _liveTotalCards;
        private int _liveEffectCount;
        private int _liveBattleCount;
        private int _livePlayableCount;
        private int _liveVisibleSlots;
        private int? _liveHandLimit;

        #region Static Public / Internal API (for F1 View, AssistBall, RuntimeHost)

        public static HandCardOrganizerRuntime Instance => _instance;

        internal static bool IsEnabled
        {
            get { EnsureConfigLoaded(); return _enabled; }
        }

        internal static bool DefaultMerge
        {
            get { EnsureConfigLoaded(); return _defaultMerge; }
        }

        internal static HandCardSortMode DefaultSort
        {
            get { EnsureConfigLoaded(); return _defaultSort; }
        }

        internal static bool ShowToolbar
        {
            get { EnsureConfigLoaded(); return _showToolbar; }
        }

        internal static bool ToolbarCollapsed
        {
            get { EnsureConfigLoaded(); return _toolbarCollapsed; }
        }

        internal static bool ToolbarLocked
        {
            get { EnsureConfigLoaded(); return _toolbarLocked; }
        }

        internal static float ToolbarScale
        {
            get { EnsureConfigLoaded(); return _toolbarScale; }
        }

        internal static float ToolbarOffsetX
        {
            get { EnsureConfigLoaded(); return _toolbarOffsetX; }
        }

        internal static float ToolbarOffsetY
        {
            get { EnsureConfigLoaded(); return _toolbarOffsetY; }
        }

        internal static HandBadgePlacement BadgePlacement
        {
            get { EnsureConfigLoaded(); return _badgePlacement; }
        }

        internal static float BadgeScale
        {
            get { EnsureConfigLoaded(); return _badgeScale; }
        }

        internal static HandBadgeColorPreset BadgeColor
        {
            get { EnsureConfigLoaded(); return _badgeColor; }
        }

        internal static bool BadgeShowBg
        {
            get { EnsureConfigLoaded(); return _badgeShowBg; }
        }

        internal static bool PlayableAutoFallback
        {
            get { EnsureConfigLoaded(); return _playableAutoFallback; }
        }

        internal static bool IsInMatchSession => _instance != null && _instance._sessionBound;
        internal static HandCardFilterMode ActiveFilter => _instance != null ? _instance._filter : HandCardFilterMode.All;
        internal static bool ActiveMerge => _instance != null ? _instance._merge : DefaultMerge;
        internal static HandCardSortMode ActiveSort => _instance != null ? _instance._sort : DefaultSort;

        internal static string GetLiveStatusSummary()
        {
            if (_instance == null || !_instance._sessionBound)
            {
                return IsEnabled
                    ? "待命中 · 进入对局后将在手牌上方自动生效"
                    : "已关闭 · 打开总开关即可在局内启用";
            }
            string cap = _instance._liveHandLimit.HasValue ? ("/" + _instance._liveHandLimit.Value) : "";
            return $"对局中 · 手牌 {_instance._liveTotalCards}{cap}（效果 {_instance._liveEffectCount} / 战斗 {_instance._liveBattleCount} / 可出 {_instance._livePlayableCount}）· 显示 {_instance._liveVisibleSlots} 叠";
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

        internal static void SetDefaultMerge(bool value)
        {
            EnsureConfigLoaded();
            if (_defaultMerge == value) return;
            _defaultMerge = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._merge = value;
                _instance.MarkDirtyAndRefresh();
            }
        }

        internal static void SetDefaultSort(HandCardSortMode value)
        {
            EnsureConfigLoaded();
            if (_defaultSort == value) return;
            _defaultSort = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerDefaultSort, (int)value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._sort = value;
                _instance.MarkDirtyAndRefresh();
            }
        }

        internal static void SetShowToolbar(bool value)
        {
            EnsureConfigLoaded();
            if (_showToolbar == value) return;
            _showToolbar = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerShowToolbar, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetToolbarCollapsed(bool value)
        {
            EnsureConfigLoaded();
            if (_toolbarCollapsed == value) return;
            _toolbarCollapsed = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerToolbarCollapsed, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetToolbarLocked(bool value)
        {
            EnsureConfigLoaded();
            if (_toolbarLocked == value) return;
            _toolbarLocked = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerToolbarLocked, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetToolbarScale(float value)
        {
            EnsureConfigLoaded();
            float clamped = ClampFinite(value, XingShuConfigKeys.HandOrganizerToolbarScaleMin, XingShuConfigKeys.HandOrganizerToolbarScaleMax, XingShuConfigKeys.HandOrganizerToolbarScaleDefault);
            if (Mathf.Abs(_toolbarScale - clamped) < 0.004f) return;
            _toolbarScale = clamped;
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarScale, clamped);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetToolbarOffset(float x, float y, bool saveNow = true)
        {
            EnsureConfigLoaded();
            float cx = ClampFinite(x, XingShuConfigKeys.HandOrganizerToolbarOffsetXMin, XingShuConfigKeys.HandOrganizerToolbarOffsetXMax, XingShuConfigKeys.HandOrganizerToolbarOffsetXDefault);
            float cy = ClampFinite(y, XingShuConfigKeys.HandOrganizerToolbarOffsetYMin, XingShuConfigKeys.HandOrganizerToolbarOffsetYMax, XingShuConfigKeys.HandOrganizerToolbarOffsetYDefault);
            _toolbarOffsetX = cx;
            _toolbarOffsetY = cy;
            if (saveNow)
            {
                XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetX, cx);
                XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetY, cy);
                XingShuConfigService.Save();
            }
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetBadgePlacement(HandBadgePlacement value)
        {
            EnsureConfigLoaded();
            if (_badgePlacement == value) return;
            _badgePlacement = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerBadgePlacement, (int)value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetBadgeScale(float value)
        {
            EnsureConfigLoaded();
            float clamped = ClampFinite(value, XingShuConfigKeys.HandOrganizerBadgeScaleMin, XingShuConfigKeys.HandOrganizerBadgeScaleMax, XingShuConfigKeys.HandOrganizerBadgeScaleDefault);
            if (Mathf.Abs(_badgeScale - clamped) < 0.004f) return;
            _badgeScale = clamped;
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerBadgeScale, clamped);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetBadgeColor(HandBadgeColorPreset value)
        {
            EnsureConfigLoaded();
            if (_badgeColor == value) return;
            _badgeColor = value;
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerBadgeColor, (int)value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetBadgeShowBg(bool value)
        {
            EnsureConfigLoaded();
            if (_badgeShowBg == value) return;
            _badgeShowBg = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerBadgeShowBg, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetPlayableAutoFallback(bool value)
        {
            EnsureConfigLoaded();
            if (_playableAutoFallback == value) return;
            _playableAutoFallback = value;
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerPlayableFallback, value);
            XingShuConfigService.Save();
            _instance?.MarkDirtyAndRefresh();
        }

        internal static void SetLiveFilter(HandCardFilterMode mode)
        {
            if (_instance == null) return;
            _instance.SelectFilter(mode);
        }

        internal static void ToggleLiveMerge()
        {
            if (_instance == null) return;
            _instance.ToggleMerge();
        }

        internal static void CycleLiveSort()
        {
            if (_instance == null) return;
            _instance.CycleSort();
        }

        internal static void ResetDefaults()
        {
            EnsureConfigLoaded();
            _enabled = XingShuConfigKeys.HandOrganizerEnabledDefault;
            _defaultMerge = XingShuConfigKeys.HandOrganizerDefaultMergeDefault;
            _defaultSort = (HandCardSortMode)XingShuConfigKeys.HandOrganizerDefaultSortDefault;
            _showToolbar = XingShuConfigKeys.HandOrganizerShowToolbarDefault;
            _toolbarCollapsed = XingShuConfigKeys.HandOrganizerToolbarCollapsedDefault;
            _toolbarLocked = XingShuConfigKeys.HandOrganizerToolbarLockedDefault;
            _toolbarScale = XingShuConfigKeys.HandOrganizerToolbarScaleDefault;
            _toolbarOffsetX = XingShuConfigKeys.HandOrganizerToolbarOffsetXDefault;
            _toolbarOffsetY = XingShuConfigKeys.HandOrganizerToolbarOffsetYDefault;
            _badgePlacement = (HandBadgePlacement)XingShuConfigKeys.HandOrganizerBadgePlacementDefault;
            _badgeScale = XingShuConfigKeys.HandOrganizerBadgeScaleDefault;
            _badgeColor = (HandBadgeColorPreset)XingShuConfigKeys.HandOrganizerBadgeColorDefault;
            _badgeShowBg = XingShuConfigKeys.HandOrganizerBadgeShowBgDefault;
            _playableAutoFallback = XingShuConfigKeys.HandOrganizerPlayableFallbackDefault;

            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerEnabled, _enabled);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, _defaultMerge);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerDefaultSort, (int)_defaultSort);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerShowToolbar, _showToolbar);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerToolbarCollapsed, _toolbarCollapsed);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerToolbarLocked, _toolbarLocked);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarScale, _toolbarScale);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetX, _toolbarOffsetX);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetY, _toolbarOffsetY);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerBadgePlacement, (int)_badgePlacement);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandOrganizerBadgeScale, _badgeScale);
            XingShuConfigService.SetInt(XingShuConfigKeys.HandOrganizerBadgeColor, (int)_badgeColor);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerBadgeShowBg, _badgeShowBg);
            XingShuConfigService.SetBool(XingShuConfigKeys.HandOrganizerPlayableFallback, _playableAutoFallback);
            XingShuConfigService.Save();

            if (_instance != null)
            {
                _instance._filter = HandCardFilterMode.All;
                _instance._merge = _defaultMerge;
                _instance._sort = _defaultSort;
                _instance.MarkDirtyAndRefresh();
            }
        }

        private static void EnsureConfigLoaded()
        {
            if (_configLoaded) return;
            _configLoaded = true;
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerEnabled, XingShuConfigKeys.HandOrganizerEnabledDefault);
            _defaultMerge = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerDefaultMerge, XingShuConfigKeys.HandOrganizerDefaultMergeDefault);
            int rawSort = XingShuConfigService.GetInt(XingShuConfigKeys.HandOrganizerDefaultSort, XingShuConfigKeys.HandOrganizerDefaultSortDefault);
            _defaultSort = Enum.IsDefined(typeof(HandCardSortMode), rawSort) ? (HandCardSortMode)rawSort : HandCardSortMode.Original;
            _showToolbar = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerShowToolbar, XingShuConfigKeys.HandOrganizerShowToolbarDefault);
            _toolbarCollapsed = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerToolbarCollapsed, XingShuConfigKeys.HandOrganizerToolbarCollapsedDefault);
            _toolbarLocked = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerToolbarLocked, XingShuConfigKeys.HandOrganizerToolbarLockedDefault);
            _toolbarScale = ClampFinite(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerToolbarScale, XingShuConfigKeys.HandOrganizerToolbarScaleDefault), XingShuConfigKeys.HandOrganizerToolbarScaleMin, XingShuConfigKeys.HandOrganizerToolbarScaleMax, XingShuConfigKeys.HandOrganizerToolbarScaleDefault);
            _toolbarOffsetX = ClampFinite(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetX, XingShuConfigKeys.HandOrganizerToolbarOffsetXDefault), XingShuConfigKeys.HandOrganizerToolbarOffsetXMin, XingShuConfigKeys.HandOrganizerToolbarOffsetXMax, XingShuConfigKeys.HandOrganizerToolbarOffsetXDefault);
            _toolbarOffsetY = ClampFinite(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerToolbarOffsetY, XingShuConfigKeys.HandOrganizerToolbarOffsetYDefault), XingShuConfigKeys.HandOrganizerToolbarOffsetYMin, XingShuConfigKeys.HandOrganizerToolbarOffsetYMax, XingShuConfigKeys.HandOrganizerToolbarOffsetYDefault);
            int rawPos = XingShuConfigService.GetInt(XingShuConfigKeys.HandOrganizerBadgePlacement, XingShuConfigKeys.HandOrganizerBadgePlacementDefault);
            _badgePlacement = Enum.IsDefined(typeof(HandBadgePlacement), rawPos) ? (HandBadgePlacement)rawPos : HandBadgePlacement.TopRightCorner;
            _badgeScale = ClampFinite(XingShuConfigService.GetFloat(XingShuConfigKeys.HandOrganizerBadgeScale, XingShuConfigKeys.HandOrganizerBadgeScaleDefault), XingShuConfigKeys.HandOrganizerBadgeScaleMin, XingShuConfigKeys.HandOrganizerBadgeScaleMax, XingShuConfigKeys.HandOrganizerBadgeScaleDefault);
            int rawCol = XingShuConfigService.GetInt(XingShuConfigKeys.HandOrganizerBadgeColor, XingShuConfigKeys.HandOrganizerBadgeColorDefault);
            _badgeColor = Enum.IsDefined(typeof(HandBadgeColorPreset), rawCol) ? (HandBadgeColorPreset)rawCol : HandBadgeColorPreset.StarGold;
            _badgeShowBg = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerBadgeShowBg, XingShuConfigKeys.HandOrganizerBadgeShowBgDefault);
            _playableAutoFallback = XingShuConfigService.GetBool(XingShuConfigKeys.HandOrganizerPlayableFallback, XingShuConfigKeys.HandOrganizerPlayableFallbackDefault);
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
            _merge = _defaultMerge;
            _sort = _defaultSort;
        }

        private void Update()
        {
            if (_enabled && _sessionBound && XingShuHotkeys.TryConsume(XingShuShortcut.HandOrganizerToggle, "XingShu.HandOrganizer"))
            {
                if (!_showToolbar)
                {
                    SetShowToolbar(true);
                    SetToolbarCollapsed(false);
                }
                else
                {
                    SetToolbarCollapsed(!_toolbarCollapsed);
                }
            }
            TickSafe();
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
            _retryAfterUtc = 0.0;
            _failedLogged = false;
            TickSafe();
        }

        private void TickSafe()
        {
            double now = GetUtcSeconds();
            if (_ticking || now < _retryAfterUtc)
            {
                return;
            }
            _ticking = true;
            try
            {
                TickCore(now);
                _failedLogged = false;
            }
            catch (Exception ex)
            {
                try { ClearSession(restoreLayout: true); } catch { }
                if (!_failedLogged)
                {
                    Debug.LogWarning(LogPrefix + "手牌整理异常，已安全还原原版显示并将自动重试：" + ex.Message);
                    _failedLogged = true;
                }
                _retryAfterUtc = now + ErrorBackoffSeconds;
            }
            finally
            {
                _ticking = false;
            }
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
                HandCardFilterMode prevFilter = _filter;
                bool prevMerge = _merge;
                HandCardSortMode prevSort = _sort;

                ClearSession(restoreLayout: !sessionChanged);

                _ui = panel.UIObject;
                _attachedPanel = panel;
                _attachedPlayer = self;
                _attachedData = handCards;
                _attachedReplay = isReplay;
                _replayRefreshPending = isReplay;
                _sessionBound = true;
                _filter = preserveMode ? prevFilter : HandCardFilterMode.All;
                _merge = preserveMode ? prevMerge : _defaultMerge;
                _sort = preserveMode ? prevSort : _defaultSort;

                BindNativeSignals(game.card.signal, self.player.Id);
            }

            if (!_sessionBound)
            {
                return;
            }

            if (!_enabled)
            {
                _toolbar.Hide();
                RestoreDisplay(restoreLayout: true);
                return;
            }

            if (panel == null || panel.UIObject == null || panel.UIObject.isDisposed)
            {
                _toolbar.Hide();
                return;
            }

            GComponent container = panel.UIObject.container_Card;
            bool draggingCard = IsCardDragging(panel);
            bool blockingWindow = HasBlockingWindow();
            bool handReady = CanArrangeCards(panel, draggingCard);
            bool handVisible = CanShowToolbar(panel);

            var gate = new HandToolbarGate(
                _enabled,
                _sessionBound,
                _showToolbar,
                blockingWindow,
                draggingCard,
                handReady,
                handVisible);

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
                if (collected || (game.room?.curRoomInfo != null && !game.room.curRoomInfo.IsPVE()))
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

            bool zoomed = (int)CardPool.ShowCardStatus == 1;
            bool needsLayout = _filter != HandCardFilterMode.All
                || _merge
                || _sort != HandCardSortMode.Original
                || _presenter.Active;

            if (collected)
            {
                bool quickResponse = IsQuickResponseWindow();
                BuildDescriptors(handCards, quickResponse);
                HandCardLayoutPlan plan = GetOrBuildPlan();

                _liveTotalCards = plan.TotalCards;
                _liveEffectCount = plan.EffectCount;
                _liveBattleCount = plan.BattleCount;
                _livePlayableCount = plan.PlayableCount;
                _liveVisibleSlots = plan.VisibleSlots.Length;

                if (needsLayout)
                {
                    _presenter.Apply(
                        container,
                        _ordered,
                        _descriptors,
                        plan,
                        zoomed,
                        now,
                        _badgePlacement,
                        _badgeScale,
                        _badgeColor,
                        _badgeShowBg);

                    if (_filter == HandCardFilterMode.All
                        && !_merge
                        && _sort == HandCardSortMode.Original
                        && _presenter.CanReleaseLayout(_ordered))
                    {
                        _presenter.Forget();
                    }
                }
            }
            else if (_presenter.Active)
            {
                _presenter.Hold(
                    container,
                    draggingCard || (int)CardPool.ShowCardStatus == 2,
                    now,
                    _badgePlacement,
                    _badgeScale,
                    _badgeColor,
                    _badgeShowBg);
            }

            int? handLimit = GetHandLimit(game);
            _liveHandLimit = handLimit;

            if (gate.ToolbarVisible)
            {
                int? handCount = (isReplay && (!collected || (handCards.Count == 0 && self.cardContainer.CardCount > 0)))
                    ? (int?)null
                    : handCards.Count;

                _toolbar.SyncAndShow(
                    panel.UIObject,
                    _filter,
                    _merge,
                    _sort,
                    handCount,
                    handLimit,
                    _livePlayableCount,
                    _lastPlan != null && _lastPlan.PlayableFallbackActive,
                    zoomed,
                    gate.ToolbarInteractive,
                    _toolbarCollapsed,
                    _toolbarLocked,
                    _toolbarScale,
                    _toolbarOffsetX,
                    _toolbarOffsetY,
                    SelectFilter,
                    ToggleMerge,
                    CycleSort,
                    ToggleCollapsedFromToolbar,
                    OpenSettingsFromToolbar,
                    CommitToolbarDragOffset);
            }
            else
            {
                _toolbar.Hide();
            }
        }

        private void BuildDescriptors(List<HandCardData> data, bool quickResponse)
        {
            _descriptors.Clear();
            for (int i = 0; i < data.Count; i++)
            {
                UIHandCard_Button_Card card = _ordered[i];
                HandCardData datum = data[i];
                bool isPending = card.com_Card == null || !card.com_Card.visible;
                bool draggable = card.draggable;
                CardInfoConfigure cfg = datum.Config;
                bool isCurse = cfg != null && (int)cfg.CardType == 8;
                HandCardCategory category = cfg != null
                    ? HandCardOrganizerPolicy.ClassifyCard((int)cfg.CardType, (int)cfg.EffectType)
                    : HandCardCategory.Other;
                bool quickProtected = quickResponse && draggable;

                _descriptors.Add(new HandCardDescriptor(
                    i,
                    datum.CardId,
                    datum.IsTemp,
                    datum.PurifyNum,
                    datum.BattleCost,
                    draggable,
                    isPending,
                    category,
                    quickProtected,
                    isCurse));
            }
        }

        private HandCardLayoutPlan GetOrBuildPlan()
        {
            bool changed = _dirty
                || _lastPlan == null
                || _lastFilter != _filter
                || _lastMerge != _merge
                || _lastSort != _sort
                || _lastPlayableFallback != _playableAutoFallback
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
                    _filter,
                    _merge,
                    _sort,
                    _playableAutoFallback);
                _lastDescriptors.Clear();
                for (int i = 0; i < _descriptors.Count; i++)
                {
                    _lastDescriptors.Add(_descriptors[i]);
                }
                _lastFilter = _filter;
                _lastMerge = _merge;
                _lastSort = _sort;
                _lastPlayableFallback = _playableAutoFallback;
                _dirty = false;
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

        private void SelectFilter(HandCardFilterMode mode)
        {
            if (_filter == mode) return;
            _filter = mode;
            _dirty = true;
            TickSafe();
        }

        private void ToggleMerge()
        {
            _merge = !_merge;
            _dirty = true;
            TickSafe();
        }

        private void CycleSort()
        {
            _sort = HandCardOrganizerPolicy.NextSortMode(_sort);
            _dirty = true;
            TickSafe();
        }

        private void ToggleCollapsedFromToolbar()
        {
            SetToolbarCollapsed(!_toolbarCollapsed);
        }

        private void OpenSettingsFromToolbar()
        {
            XingShuUICenter.OpenHandOrganizerPage();
        }

        private void CommitToolbarDragOffset(float offX, float offY)
        {
            SetToolbarOffset(offX, offY, saveNow: true);
        }

        private void RestoreDisplay(bool restoreLayout)
        {
            if (!_presenter.Active) return;
            if (_ui == null || _ui.isDisposed || _ui.container_Card == null || _ui.container_Card.isDisposed)
            {
                _presenter.Forget();
                return;
            }
            bool canCollect = restoreLayout
                && _attachedPanel != null
                && _attachedData != null
                && !IsCardDragging(_attachedPanel)
                && TryCollectCards(_attachedPanel, _attachedData, _byGuid, _ordered);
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
                    _toolbar.Dispose();
                }
                finally
                {
                    _ui = null;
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
                    _sessionBound = false;
                    _dirty = true;
                    _liveTotalCards = 0;
                    _liveEffectCount = 0;
                    _liveBattleCount = 0;
                    _livePlayableCount = 0;
                    _liveVisibleSlots = 0;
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
            if (!isReplay)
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
                    if (!(win.contentPane is UIFightWindow fight) || fight.step == null || fight.step.selectedIndex != 0)
                    {
                        return true;
                    }
                    continue;
                }
                if (win is CardWindow
                    || win is SkillWindow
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
                    || win is BattlePlayerInfoWindow)
                {
                    return true;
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

        private bool IsCardDragging(HandCardPanel panel)
        {
            GObject dragging = GObject.draggingObject;
            if (dragging != null && !_toolbar.IsOwnedObject(dragging))
            {
                return true;
            }
            return panel?.UIObject?.launchHotZone != null && panel.UIObject.launchHotZone.selectedIndex != 0;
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

        private static Color GetBadgeAccentColor(HandBadgeColorPreset preset)
        {
            switch (preset)
            {
                case HandBadgeColorPreset.FrostCyan: return new Color(0.42f, 0.90f, 1.00f, 1f);
                case HandBadgeColorPreset.MintEmerald: return new Color(0.36f, 0.95f, 0.69f, 1f);
                case HandBadgeColorPreset.BlazePink: return new Color(1.00f, 0.47f, 0.71f, 1f);
                default: return new Color(1.00f, 0.88f, 0.40f, 1f);
            }
        }

        #endregion

        #region Hand Fan Presentation & Crisp Stack-Count Badges

        private sealed class HandFanPresenter
        {
            private sealed class CardState
            {
                internal readonly int Guid;
                internal readonly HandFanMotionState Motion;
                internal bool Hidden;
                internal bool Hovered;
                internal bool HasKey;
                internal bool Pending;
                internal HandCardMergeKey Key;
                internal int StackCount;
                internal int VisualOrder;
                internal readonly StackBadgeVisual Badge = new StackBadgeVisual();

                internal CardState(UIHandCard_Button_Card card, double now)
                {
                    Guid = card.CardData.Guid;
                    Motion = new HandFanMotionState(ReadPose(card), now);
                }
            }

            private readonly Dictionary<UIHandCard_Button_Card, CardState> _states = new Dictionary<UIHandCard_Button_Card, CardState>(16);
            private readonly List<UIHandCard_Button_Card> _expired = new List<UIHandCard_Button_Card>(16);
            private readonly HashSet<UIHandCard_Button_Card> _currentSet = new HashSet<UIHandCard_Button_Card>();
            private readonly Dictionary<HandCardMergeKey, OrganizerCardPose> _prevGroupPoses = new Dictionary<HandCardMergeKey, OrganizerCardPose>(16);
            private readonly Dictionary<HandCardMergeKey, OrganizerCardPose> _repPoses = new Dictionary<HandCardMergeKey, OrganizerCardPose>(16);
            private GComponent _badgeLayerNormal;
            private GComponent _badgeLayerHovered;

            internal bool Active => _states.Count > 0;

            private void EnsureBadgeLayers(GComponent container)
            {
                if (container == null || container.isDisposed) return;
                if (_badgeLayerNormal == null || _badgeLayerNormal.isDisposed || _badgeLayerNormal.parent != container)
                {
                    DisposeBadgeLayer(ref _badgeLayerNormal);
                    _badgeLayerNormal = new GComponent
                    {
                        name = "XINGSHU_HandBadgeLayer_Normal",
                        sortingOrder = 50,
                        touchable = false,
                        opaque = false,
                    };
                    container.AddChild(_badgeLayerNormal);
                }
                if (_badgeLayerHovered == null || _badgeLayerHovered.isDisposed || _badgeLayerHovered.parent != container)
                {
                    DisposeBadgeLayer(ref _badgeLayerHovered);
                    _badgeLayerHovered = new GComponent
                    {
                        name = "XINGSHU_HandBadgeLayer_Hovered",
                        sortingOrder = 101,
                        touchable = false,
                        opaque = false,
                    };
                    container.AddChild(_badgeLayerHovered);
                }
            }

            private static void DisposeBadgeLayer(ref GComponent layer)
            {
                if (layer != null && !layer.isDisposed)
                {
                    layer.RemoveFromParent();
                    layer.Dispose();
                }
                layer = null;
            }

            internal void Apply(
                GComponent container,
                IReadOnlyList<UIHandCard_Button_Card> ordered,
                IReadOnlyList<HandCardDescriptor> descriptors,
                HandCardLayoutPlan plan,
                bool zoomed,
                double now,
                HandBadgePlacement badgePlacement,
                float badgeScale,
                HandBadgeColorPreset badgeColor,
                bool badgeShowBg)
            {
                _prevGroupPoses.Clear();
                foreach (CardState st in _states.Values)
                {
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
                        DropBadge(kv.Value);
                        _expired.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _expired.Count; i++) _states.Remove(_expired[i]);

                // 1. Handle pending & non-visible (filtered or merged-away) cards
                for (int i = 0; i < ordered.Count; i++)
                {
                    UIHandCard_Button_Card card = ordered[i];
                    CardState st = GetOrCreateState(card, now);
                    st.Pending = descriptors[i].IsPending;

                    if (st.Pending)
                    {
                        st.Hovered = false;
                        DropBadge(st);
                        continue;
                    }

                    if (plan.SlotToVisualIndex[i] >= 0)
                    {
                        continue;
                    }

                    st.Key = descriptors[i].Key;
                    st.HasKey = true;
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
                    }
                    card.visible = false;
                }

                // 2. Position & badge every visible slot in left-to-right visual order
                EnsureBadgeLayers(container);
                _repPoses.Clear();
                int visibleCount = plan.VisibleSlots.Length;
                for (int vIdx = 0; vIdx < visibleCount; vIdx++)
                {
                    HandCardSlotPlan slot = plan.VisibleSlots[vIdx];
                    UIHandCard_Button_Card card = ordered[slot.RepresentativeSlot];
                    CardState st = GetOrCreateState(card, now);
                    OrganizerCardPose targetPose = ComputeNativeFanPose(vIdx, visibleCount, container, zoomed);

                    // Seamless representative handoff: if this card was hidden inside a merged stack
                    // and just took over as representative (e.g., previous copy was played or unmerged),
                    // start right from the previous group's fan pose!
                    if ((!st.HasKey || st.Hidden) && _prevGroupPoses.TryGetValue(slot.Key, out OrganizerCardPose groupPose))
                    {
                        st.Motion.Snap(groupPose, now);
                    }

                    st.Key = slot.Key;
                    st.HasKey = true;
                    st.VisualOrder = vIdx;

                    if (st.Hidden)
                    {
                        st.Hidden = false;
                        card.visible = true;
                    }

                    st.Motion.Retarget(targetPose, now);
                    PresentCard(card, st, vIdx, now);

                    st.StackCount = slot.StackCount;
                    GComponent badgeLayer = (card.sortingOrder >= 100 || st.Hovered) ? _badgeLayerHovered : _badgeLayerNormal;
                    st.Badge.Update(badgeLayer, card, slot.StackCount, badgePlacement, badgeScale, badgeColor, badgeShowBg);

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
                        if (repSlot >= 0 && _repPoses.TryGetValue(descriptors[i].Key, out OrganizerCardPose repPose))
                        {
                            _states[ordered[i]].Motion.Snap(repPose, now);
                        }
                    }
                }
            }

            internal void Hold(
                GComponent container,
                bool suspendMotion,
                double now,
                HandBadgePlacement badgePlacement,
                float badgeScale,
                HandBadgeColorPreset badgeColor,
                bool badgeShowBg)
            {
                PruneInvalid(container);
                EnsureBadgeLayers(container);
                foreach (KeyValuePair<UIHandCard_Button_Card, CardState> kv in _states)
                {
                    UIHandCard_Button_Card card = kv.Key;
                    CardState st = kv.Value;
                    if (GObject.draggingObject == card)
                    {
                        DropBadge(st);
                        continue;
                    }
                    if (st.Pending || card.com_Card == null || !card.com_Card.visible)
                    {
                        DropBadge(st);
                        continue;
                    }
                    if (st.Hidden)
                    {
                        card.visible = false;
                        continue;
                    }
                    if (!suspendMotion)
                    {
                        PresentCard(card, st, st.VisualOrder, now);
                    }
                    GComponent badgeLayer = (card.sortingOrder >= 100 || st.Hovered) ? _badgeLayerHovered : _badgeLayerNormal;
                    st.Badge.Update(badgeLayer, card, st.StackCount, badgePlacement, badgeScale, badgeColor, badgeShowBg);
                }
            }

            internal bool CanReleaseLayout(IReadOnlyList<UIHandCard_Button_Card> ordered)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    UIHandCard_Button_Card card = ordered[i];
                    if (!_states.TryGetValue(card, out CardState st)
                        || st.Hidden
                        || st.Hovered
                        || st.Pending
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
                        OrganizerCardPose target = ComputeNativeFanPose(i, ordered.Count, container, zoomed);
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
                foreach (CardState st in _states.Values)
                {
                    DropBadge(st);
                }
                _states.Clear();
                _expired.Clear();
                _currentSet.Clear();
                _prevGroupPoses.Clear();
                _repPoses.Clear();
                DisposeBadgeLayer(ref _badgeLayerNormal);
                DisposeBadgeLayer(ref _badgeLayerHovered);
            }

            private CardState GetOrCreateState(UIHandCard_Button_Card card, double now)
            {
                if (!_states.TryGetValue(card, out CardState st) || st.Guid != card.CardData.Guid)
                {
                    if (st != null) DropBadge(st);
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

            private static OrganizerCardPose ComputeNativeFanPose(int index, int count, GComponent container, bool zoomed)
            {
                float angle = CardHelper.CalculateRotation(index, count);
                (float x, float y) pos = CardHelper.CalculatePosition(
                    new Vector2(container.width * 0.5f, container.height + NativeFanCenterOffsetY),
                    NativeFanRadius,
                    angle);
                return new OrganizerCardPose(pos.x, pos.y - (zoomed ? NativeZoomLiftY : 0f), angle);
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
                    return;
                }

                // Ensure sorted cards overlap left-to-right cleanly!
                if (card.sortingOrder != visualOrder)
                {
                    card.sortingOrder = visualOrder;
                }

                if (st.Hovered)
                {
                    if (GTween.IsTweening(card, TweenPropType.XY) || GTween.IsTweening(card, TweenPropType.Rotation))
                    {
                        return;
                    }
                    st.Hovered = false;
                    st.Motion.Snap(ReadPose(card), now);
                    st.Motion.Retarget(target, now);
                }

                OrganizerCardPose next = st.Motion.Advance(now);
                if (!ReadPose(card).IsNear(next))
                {
                    card.SetXY(next.X, next.Y);
                    card.rotation = next.Angle;
                    card.InvalidateBatchingState();
                }
            }

            private static void DropBadge(CardState st)
            {
                st.Badge.Clear();
                st.StackCount = 0;
            }
        }

        /// <summary>
        /// Renders a crisp rounded frosted capsule badge (TopRightCorner / TopCenter)
        /// or UBB inline stack suffix (CardNameInline) on a stacked hand card.
        /// </summary>
        private sealed class StackBadgeVisual
        {
            private GComponent _pillRoot;
            private GGraph _rimBg;
            private GGraph _fillBg;
            private GTextField _label;
            private float _lastPillW = -1f;
            private float _lastPillH = -1f;
            private bool _lastShowBg;
            private HandBadgeColorPreset _lastColorPreset;
            private bool _lastGlassMode;

            private GTextField _titleField;
            private string _origText = string.Empty;
            private string _appliedText = string.Empty;
            private bool _origUbb;
            private bool _origSingleLine;
            private AutoSizeType _origAutoSize;

            internal void Update(
                GComponent badgeLayer,
                UIHandCard_Button_Card card,
                int count,
                HandBadgePlacement placement,
                float scaleMultiplier,
                HandBadgeColorPreset colorPreset,
                bool showBg)
            {
                GButton face = card.com_Card;
                if (count <= 1 || face == null || face.isDisposed || !face.visible || !card.visible)
                {
                    Clear();
                    return;
                }

                if (placement == HandBadgePlacement.CardNameInline)
                {
                    if (face is UICom_Card uiCard && uiCard.txt_Name != null && !uiCard.txt_Name.isDisposed && uiCard.txt_Name.visible)
                    {
                        DropPill();
                        UpdateInlineName(uiCard.txt_Name, count, HandCardOrganizerPolicy.GetBadgeColorHex(colorPreset));
                        return;
                    }
                }

                RestoreInlineName();
                GComponent targetParent = (badgeLayer != null && !badgeLayer.isDisposed) ? badgeLayer : (GComponent)card;
                UpdatePill(targetParent, card, face, count, placement, scaleMultiplier, colorPreset, showBg);
            }

            private void UpdatePill(
                GComponent targetParent,
                UIHandCard_Button_Card card,
                GComponent face,
                int count,
                HandBadgePlacement placement,
                float scaleMultiplier,
                HandBadgeColorPreset colorPreset,
                bool showBg)
            {
                bool rebuilt = false;
                if (_pillRoot == null || _pillRoot.isDisposed || _label == null || _label.isDisposed)
                {
                    DropPill();
                    _pillRoot = new GComponent
                    {
                        name = "XINGSHU_HandStackBadge",
                        opaque = false,
                        touchable = false,
                    };
                    _pillRoot.SetPivot(0.5f, 0.5f, true);
                    _rimBg = new GGraph { name = "Rim", touchable = false };
                    _fillBg = new GGraph { name = "Fill", touchable = false };
                    _label = new GTextField
                    {
                        name = "Count",
                        touchable = false,
                        autoSize = AutoSizeType.None,
                        align = AlignType.Center,
                        verticalAlign = VertAlignType.Middle,
                        stroke = 1.6f,
                        strokeColor = new Color(0.03f, 0.04f, 0.08f, 0.96f),
                    };
                    _pillRoot.AddChild(_rimBg);
                    _pillRoot.AddChild(_fillBg);
                    _pillRoot.AddChild(_label);
                    targetParent.AddChild(_pillRoot);
                    rebuilt = true;
                }
                else if (_pillRoot.parent != targetParent)
                {
                    targetParent.AddChild(_pillRoot);
                }

                int fontSize = Mathf.Clamp(Mathf.RoundToInt(22f * scaleMultiplier), 15, 36);
                Color accent = GetBadgeAccentColor(colorPreset);
                bool glass = XingShuUICenter.IsGlassActive;
                TextFormat tf = _label.textFormat;
                bool styleChanged = rebuilt || tf.size != fontSize || tf.color != accent || !tf.bold;
                if (styleChanged)
                {
                    tf.size = fontSize;
                    tf.bold = true;
                    tf.color = accent;
                    _label.textFormat = tf;
                }

                string text = "×" + count;
                bool textChanged = _label.text != text;
                if (textChanged)
                {
                    _label.text = text;
                }

                if (rebuilt || styleChanged || textChanged)
                {
                    float h = Mathf.Max(28f * scaleMultiplier, fontSize + 10f * scaleMultiplier);
                    float w = Mathf.Max(h + 10f * scaleMultiplier, Mathf.Max(_label.textWidth, text.Length * fontSize * 0.68f) + 18f * scaleMultiplier);
                    _pillRoot.SetSize(w, h);
                    _label.SetSize(w, h);
                    _label.SetXY(0f, -0.5f);
                }

                float pw = _pillRoot.width;
                float ph = _pillRoot.height;
                if (rebuilt || _lastShowBg != showBg || _lastColorPreset != colorPreset || _lastGlassMode != glass
                    || Mathf.Abs(_lastPillW - pw) > 0.25f || Mathf.Abs(_lastPillH - ph) > 0.25f)
                {
                    _lastPillW = pw;
                    _lastPillH = ph;
                    _lastShowBg = showBg;
                    _lastColorPreset = colorPreset;
                    _lastGlassMode = glass;

                    if (showBg)
                    {
                        float r = ph * 0.48f;
                        float rIn = Mathf.Max(2f, r - 1f);
                        Color rimCol = new Color(accent.r, accent.g, accent.b, glass ? 0.68f : 0.78f);
                        Color fillCol = glass
                            ? new Color(0.05f, 0.08f, 0.14f, 0.90f)
                            : new Color(0.08f, 0.09f, 0.16f, 0.92f);
                        _rimBg.SetXY(0f, 0f);
                        _rimBg.DrawRoundRect(pw, ph, rimCol, new[] { r, r, r, r });
                        _rimBg.visible = true;

                        _fillBg.SetXY(1.2f, 1.2f);
                        _fillBg.DrawRoundRect(Mathf.Max(2f, pw - 2.4f), Mathf.Max(2f, ph - 2.4f), fillCol, new[] { rIn, rIn, rIn, rIn });
                        _fillBg.visible = true;
                    }
                    else
                    {
                        _rimBg.visible = false;
                        _fillBg.visible = false;
                    }
                }

                // Anchor in target overlay layer (above all unhovered cards so neighboring cards NEVER clip it!)
                float localLeft = face.pivotAsAnchor ? (-face.width * face.pivotX) : 0f;
                float localTop = face.pivotAsAnchor ? (-face.height * face.pivotY) : 0f;
                float faceScaleRatio = Mathf.Max(0.15f, Mathf.Abs(face.scaleX) / NativeCardBaseScale);

                Vector2 localAnchor = placement == HandBadgePlacement.TopCenter
                    ? new Vector2(localLeft + face.width * 0.5f, localTop - 10f)
                    : new Vector2(localLeft + face.width - 42f, localTop - 6f);

                Vector2 anchor = face.TransformPoint(localAnchor, targetParent);
                float totalScaleRatio = (targetParent == card)
                    ? faceScaleRatio
                    : Mathf.Max(0.15f, faceScaleRatio * Mathf.Abs(card.scaleX));
                _pillRoot.SetScale(totalScaleRatio, totalScaleRatio);
                _pillRoot.rotation = (targetParent == card) ? 0f : card.rotation;
                _pillRoot.SetXY(anchor.x, anchor.y);
                _pillRoot.visible = true;
            }

            private void UpdateInlineName(GTextField field, int count, string hexColor)
            {
                if (_titleField != field)
                {
                    RestoreInlineName();
                    _titleField = field;
                    _origText = field.text ?? string.Empty;
                    _origUbb = field.UBBEnabled;
                    _origSingleLine = field.singleLine;
                    _origAutoSize = field.autoSize;
                }
                else if (field.text != _appliedText)
                {
                    _origText = field.text ?? string.Empty;
                }

                string escaped = _origUbb ? _origText : _origText.Replace("[", "\\[");
                string composed = escaped + " [color=" + hexColor + "]×" + count + "[/color]";
                if (field.text != composed || !field.UBBEnabled || !field.singleLine || field.autoSize != AutoSizeType.Shrink)
                {
                    field.UBBEnabled = true;
                    field.singleLine = true;
                    field.autoSize = AutoSizeType.Shrink;
                    _appliedText = composed;
                    field.text = composed;
                }
            }

            private void DropPill()
            {
                if (_pillRoot != null && !_pillRoot.isDisposed)
                {
                    _pillRoot.RemoveFromParent();
                    _pillRoot.Dispose();
                }
                _pillRoot = null;
                _rimBg = null;
                _fillBg = null;
                _label = null;
                _lastPillW = -1f;
                _lastPillH = -1f;
            }

            private void RestoreInlineName()
            {
                if (_titleField != null && !_titleField.isDisposed)
                {
                    string restore = _titleField.text == _appliedText ? _origText : _titleField.text;
                    _titleField.UBBEnabled = _origUbb;
                    _titleField.singleLine = _origSingleLine;
                    _titleField.autoSize = _origAutoSize;
                    _titleField.text = restore;
                }
                _titleField = null;
                _origText = string.Empty;
                _appliedText = string.Empty;
            }

            internal void Clear()
            {
                DropPill();
                RestoreInlineName();
            }
        }

        #endregion

        #region Sleek Dual-Skin Collapsible & Draggable FairyGUI Toolbar

        private sealed class OrganizerToolbar
        {
            private const float ExpandedWidth = 574f;
            private const float ExpandedHeight = 40f;
            private const float CollapsedWidth = 190f;
            private const float CollapsedHeight = 38f;

            private sealed class PillButton
            {
                internal readonly GComponent Root;
                internal readonly GGraph Bg;
                internal readonly GTextField Label;
                internal readonly float Width;
                internal readonly float Height;
                private Color _lastFill;
                private bool _hasFill;

                internal PillButton(string name, string text, float width, float height, int fontSize, Action onClick)
                {
                    Width = width;
                    Height = height;
                    Root = new GComponent
                    {
                        name = name,
                        touchable = true,
                        opaque = true,
                    };
                    Root.SetSize(width, height);

                    Bg = new GGraph { touchable = false };
                    Root.AddChild(Bg);

                    Label = new GTextField
                    {
                        touchable = false,
                        autoSize = AutoSizeType.None,
                        align = AlignType.Center,
                        verticalAlign = VertAlignType.Middle,
                        text = text,
                        stroke = 0.8f,
                        strokeColor = new Color(0f, 0f, 0f, 0.65f),
                    };
                    Label.SetSize(width, height);
                    TextFormat tf = Label.textFormat;
                    tf.size = fontSize;
                    tf.bold = true;
                    tf.color = Color.white;
                    Label.textFormat = tf;
                    Root.AddChild(Label);

                    Root.onTouchBegin.Add((EventCallback1)(ctx => ctx?.StopPropagation()));
                    Root.onClick.Add((EventCallback1)(ctx =>
                    {
                        ctx?.StopPropagation();
                        onClick?.Invoke();
                    }));
                }

                internal void ApplyVisual(string text, Color fill, Color textColor)
                {
                    if (Label.text != text)
                    {
                        Label.text = text;
                    }
                    if (!_hasFill || _lastFill != fill)
                    {
                        _hasFill = true;
                        _lastFill = fill;
                        float r = Height * 0.48f;
                        Bg.DrawRoundRect(Width, Height, fill, new[] { r, r, r, r });
                    }
                    TextFormat tf = Label.textFormat;
                    if (tf.color != textColor)
                    {
                        tf.color = textColor;
                        Label.textFormat = tf;
                    }
                }
            }

            private UIHandCardPanel _owner;
            private GComponent _root;
            private GGraph _rimBg;
            private GGraph _shellBg;
            private GGraph _filterTrackBg;
            private GGraph _div1;
            private GGraph _div2;
            private GComponent _expandedGroup;
            private GComponent _collapsedGroup;

            private PillButton _btnCollapse;
            private readonly PillButton[] _filterButtons = new PillButton[4];
            private PillButton _btnMerge;
            private PillButton _btnSort;
            private GTextField _countLabel;
            private PillButton _btnSettings;

            private GGraph _collapsedDot;
            private GTextField _collapsedLabel;
            private PillButton _btnExpand;

            private Action<HandCardFilterMode> _onSelectFilter;
            private Action _onToggleMerge;
            private Action _onCycleSort;
            private Action _onToggleCollapsed;
            private Action _onOpenSettings;
            private Action<float, float> _onCommitDragOffset;

            private bool _draggingSelf;
            private double _dragEndedAtUtc;
            private Vector2 _lastAutoAnchor;
            private float _lastAppliedScale = 1f;
            private bool _lastBuiltGlass;
            private bool _lastCollapsedState;
            private bool _shellDrawn;

            internal bool IsOwnedObject(GObject obj)
            {
                if (obj == null || _root == null || _root.isDisposed) return false;
                return obj == _root || _root.IsAncestorOf(obj);
            }

            internal void SyncAndShow(
                UIHandCardPanel owner,
                HandCardFilterMode filter,
                bool merge,
                HandCardSortMode sort,
                int? count,
                int? limit,
                int playableCount,
                bool playableFallbackActive,
                bool zoomed,
                bool interactive,
                bool collapsed,
                bool locked,
                float userScale,
                float offsetX,
                float offsetY,
                Action<HandCardFilterMode> onSelectFilter,
                Action onToggleMerge,
                Action onCycleSort,
                Action onToggleCollapsed,
                Action onOpenSettings,
                Action<float, float> onCommitDragOffset)
            {
                _onSelectFilter = onSelectFilter;
                _onToggleMerge = onToggleMerge;
                _onCycleSort = onCycleSort;
                _onToggleCollapsed = onToggleCollapsed;
                _onOpenSettings = onOpenSettings;
                _onCommitDragOffset = onCommitDragOffset;

                if (_root == null || _root.isDisposed || _owner != owner || _root.parent != owner)
                {
                    Dispose();
                    Build(owner);
                }

                if (_root == null || _root.isDisposed) return;

                bool glass = XingShuUICenter.IsGlassActive;
                bool modeChanged = !_shellDrawn || _lastBuiltGlass != glass || _lastCollapsedState != collapsed;

                float w = collapsed ? CollapsedWidth : ExpandedWidth;
                float h = collapsed ? CollapsedHeight : ExpandedHeight;

                if (modeChanged)
                {
                    _lastBuiltGlass = glass;
                    _lastCollapsedState = collapsed;
                    _shellDrawn = true;

                    _root.SetSize(w, h);
                    float rOut = h * 0.5f;
                    float rIn = Mathf.Max(2f, rOut - 1.2f);
                    Color rimColor = glass
                        ? new Color(0.56f, 0.80f, 1.00f, 0.34f)
                        : new Color(0.95f, 0.44f, 0.66f, 0.42f);
                    Color shellColor = glass
                        ? new Color(0.055f, 0.085f, 0.145f, 0.85f)
                        : new Color(0.085f, 0.095f, 0.165f, 0.88f);

                    _rimBg.SetXY(0f, 0f);
                    _rimBg.DrawRoundRect(w, h, rimColor, new[] { rOut, rOut, rOut, rOut });

                    _shellBg.SetXY(1.2f, 1.2f);
                    _shellBg.DrawRoundRect(w - 2.4f, h - 2.4f, shellColor, new[] { rIn, rIn, rIn, rIn });

                    _expandedGroup.visible = !collapsed;
                    _collapsedGroup.visible = collapsed;

                    if (!collapsed)
                    {
                        Color trackColor = glass
                            ? new Color(0.02f, 0.04f, 0.08f, 0.52f)
                            : new Color(0.04f, 0.05f, 0.10f, 0.56f);
                        _filterTrackBg.DrawRoundRect(244f, 30f, trackColor, new[] { 15f, 15f, 15f, 15f });

                        Color divCol = new Color(1f, 1f, 1f, 0.15f);
                        _div1.DrawRect(1f, 18f, 0, Color.clear, divCol);
                        _div2.DrawRect(1f, 18f, 0, Color.clear, divCol);
                    }
                }

                // Update interactive pills & live counters
                Color inactivePillFill = new Color(1f, 1f, 1f, 0.07f);
                Color inactivePillText = new Color(0.84f, 0.89f, 0.96f, 0.92f);
                Color filterActiveFill = glass
                    ? new Color(0.20f, 0.55f, 0.93f, 0.94f)
                    : new Color(0.90f, 0.31f, 0.55f, 0.94f);
                Color mergeActiveFill = glass
                    ? new Color(0.13f, 0.67f, 0.52f, 0.94f)
                    : new Color(0.18f, 0.62f, 0.92f, 0.94f);
                Color sortActiveFill = glass
                    ? new Color(0.49f, 0.39f, 0.88f, 0.92f)
                    : new Color(0.90f, 0.58f, 0.16f, 0.94f);
                Color utilityPillFill = glass
                    ? new Color(0.18f, 0.25f, 0.36f, 0.82f)
                    : new Color(0.20f, 0.22f, 0.34f, 0.85f);

                HandCapSeverity severity = HandCardOrganizerPolicy.EvaluateCapSeverity(count, limit);
                Color countColor = GetCountColor(severity);

                if (!collapsed)
                {
                    _btnCollapse.ApplyVisual("−", utilityPillFill, Color.white);

                    string playableLabel = playableCount > 0
                        ? ("可出·" + playableCount)
                        : (filter == HandCardFilterMode.PlayableOnly && playableFallbackActive ? "可出·0" : "可出");

                    string[] labels = { "全部", "效果", "战斗", playableLabel };
                    for (int i = 0; i < 4; i++)
                    {
                        bool active = (int)filter == i;
                        Color fill = active
                            ? (i == 3 && playableFallbackActive ? new Color(0.46f, 0.52f, 0.62f, 0.85f) : filterActiveFill)
                            : Color.clear;
                        _filterButtons[i].ApplyVisual(labels[i], fill, active ? Color.white : inactivePillText);
                    }

                    _btnMerge.ApplyVisual(merge ? "合并·开" : "合并", merge ? mergeActiveFill : inactivePillFill, merge ? Color.white : inactivePillText);

                    bool sortActive = sort != HandCardSortMode.Original;
                    _btnSort.ApplyVisual(HandCardOrganizerPolicy.GetSortLabel(sort), sortActive ? sortActiveFill : inactivePillFill, sortActive ? Color.white : inactivePillText);

                    string countText = HandCardOrganizerPolicy.FormatCountSummary(count, limit, collapsed: false);
                    if (_countLabel.text != countText) _countLabel.text = countText;
                    TextFormat ctf = _countLabel.textFormat;
                    if (ctf.color != countColor)
                    {
                        ctf.color = countColor;
                        _countLabel.textFormat = ctf;
                    }

                    _btnSettings.ApplyVisual("设", utilityPillFill, new Color(0.88f, 0.93f, 1f, 0.95f));
                }
                else
                {
                    string compactText = HandCardOrganizerPolicy.FormatCountSummary(count, limit, collapsed: true);
                    if (_collapsedLabel.text != compactText) _collapsedLabel.text = compactText;
                    TextFormat ctf = _collapsedLabel.textFormat;
                    if (ctf.color != countColor)
                    {
                        ctf.color = countColor;
                        _collapsedLabel.textFormat = ctf;
                    }

                    bool anyEffectActive = merge || filter != HandCardFilterMode.All || sort != HandCardSortMode.Original;
                    Color dotColor = anyEffectActive ? mergeActiveFill : new Color(0.62f, 0.68f, 0.78f, 0.72f);
                    _collapsedDot.DrawRoundRect(8f, 8f, dotColor, new[] { 4f, 4f, 4f, 4f });
                    _btnExpand?.ApplyVisual("展开", filterActiveFill, Color.white);
                }

                // Scale & Position
                float mobileBase = XingShuMobileUIHelper.IsMobile ? 1.12f : 1.0f;
                float targetScale = Mathf.Clamp(userScale * mobileBase, 0.68f, 1.55f);
                float maxFitScale = owner.width > 80f ? ((owner.width * 0.94f) / w) : targetScale;
                float finalScale = Mathf.Min(targetScale, maxFitScale);
                _lastAppliedScale = finalScale;

                _root.SetScale(finalScale, finalScale);
                _root.draggable = !locked && interactive;
                _root.touchable = interactive;

                if (TryComputeAnchor(owner, zoomed, out Vector2 anchor))
                {
                    _lastAutoAnchor = anchor;
                    if (!_draggingSelf)
                    {
                        float sw = w * finalScale;
                        float sh = h * finalScale;
                        float x = Mathf.Clamp(anchor.x - sw * 0.5f + offsetX, 8f, Mathf.Max(8f, owner.width - sw - 8f));
                        float y = Mathf.Clamp(anchor.y - sh - 10f + offsetY, 8f, Mathf.Max(8f, owner.height - sh - 8f));
                        _root.SetXY(x, y);
                    }
                    _root.visible = true;
                }
                else
                {
                    _root.visible = false;
                }
            }

            private void Build(UIHandCardPanel owner)
            {
                _owner = owner;
                _shellDrawn = false;

                _root = new GComponent
                {
                    name = "XINGSHU_HandOrganizerToolbar",
                    touchable = true,
                    opaque = true,
                    sortingOrder = 104,
                };
                XingShuOverlayInput.Protect(_root);

                _rimBg = new GGraph { name = "Rim", touchable = false };
                _shellBg = new GGraph { name = "Shell", touchable = false };
                _root.AddChild(_rimBg);
                _root.AddChild(_shellBg);

                _root.onDragStart.Add((EventCallback0)(() => _draggingSelf = true));
                _root.onDragMove.Add((EventCallback0)ClampWhileDragging);
                _root.onDragEnd.Add((EventCallback0)FinishDragging);

                // --- Expanded group ---
                _expandedGroup = new GComponent { name = "Expanded", touchable = true, opaque = false };
                _expandedGroup.SetSize(ExpandedWidth, ExpandedHeight);
                _root.AddChild(_expandedGroup);

                _btnCollapse = new PillButton("BtnCollapse", "−", 28f, 28f, 16, () => _onToggleCollapsed?.Invoke());
                _btnCollapse.Root.SetXY(7f, 6f);
                _expandedGroup.AddChild(_btnCollapse.Root);

                _filterTrackBg = new GGraph { name = "FilterTrack", touchable = false };
                _filterTrackBg.SetXY(41f, 5f);
                _expandedGroup.AddChild(_filterTrackBg);

                float[] fWidths = { 54f, 54f, 54f, 70f };
                float fx = 44f;
                for (int i = 0; i < 4; i++)
                {
                    HandCardFilterMode captured = (HandCardFilterMode)i;
                    var btn = new PillButton("Filter_" + i, HandCardOrganizerPolicy.GetFilterLabel(captured), fWidths[i], 26f, 13, () => _onSelectFilter?.Invoke(captured));
                    btn.Root.SetXY(fx, 7f);
                    _expandedGroup.AddChild(btn.Root);
                    _filterButtons[i] = btn;
                    fx += fWidths[i] + 2f;
                }

                _div1 = new GGraph { name = "Div1", touchable = false };
                _div1.SetXY(292f, 11f);
                _expandedGroup.AddChild(_div1);

                _btnMerge = new PillButton("BtnMerge", "合并", 74f, 28f, 13, () => _onToggleMerge?.Invoke());
                _btnMerge.Root.SetXY(300f, 6f);
                _expandedGroup.AddChild(_btnMerge.Root);

                _btnSort = new PillButton("BtnSort", "原序", 58f, 28f, 13, () => _onCycleSort?.Invoke());
                _btnSort.Root.SetXY(380f, 6f);
                _expandedGroup.AddChild(_btnSort.Root);

                _div2 = new GGraph { name = "Div2", touchable = false };
                _div2.SetXY(445f, 11f);
                _expandedGroup.AddChild(_div2);

                _countLabel = new GTextField
                {
                    name = "HandCount",
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                    text = "—/—",
                    stroke = 0.9f,
                    strokeColor = new Color(0f, 0f, 0f, 0.72f),
                };
                _countLabel.SetSize(74f, 28f);
                _countLabel.SetXY(452f, 6f);
                TextFormat ctf = _countLabel.textFormat;
                ctf.size = 15;
                ctf.bold = true;
                ctf.color = Color.white;
                _countLabel.textFormat = ctf;
                _expandedGroup.AddChild(_countLabel);

                _btnSettings = new PillButton("BtnSettings", "设", 34f, 28f, 13, () => _onOpenSettings?.Invoke());
                _btnSettings.Root.SetXY(532f, 6f);
                _expandedGroup.AddChild(_btnSettings.Root);

                // --- Collapsed mini capsule (with explicit quick-open button!) ---
                _collapsedGroup = new GComponent { name = "Collapsed", touchable = true, opaque = false };
                _collapsedGroup.SetSize(CollapsedWidth, CollapsedHeight);
                _root.AddChild(_collapsedGroup);

                _collapsedDot = new GGraph { name = "ActiveDot", touchable = false };
                _collapsedDot.SetXY(14f, 15f);
                _collapsedGroup.AddChild(_collapsedDot);

                _collapsedLabel = new GTextField
                {
                    name = "CollapsedCount",
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Left,
                    verticalAlign = VertAlignType.Middle,
                    text = "手牌 —/—",
                    stroke = 0.9f,
                    strokeColor = new Color(0f, 0f, 0f, 0.72f),
                };
                _collapsedLabel.SetSize(96f, CollapsedHeight);
                _collapsedLabel.SetXY(28f, 0f);
                TextFormat colTf = _collapsedLabel.textFormat;
                colTf.size = 14;
                colTf.bold = true;
                colTf.color = Color.white;
                _collapsedLabel.textFormat = colTf;
                _collapsedGroup.AddChild(_collapsedLabel);

                _btnExpand = new PillButton("BtnExpand", "展开", 56f, 26f, 13, () => _onToggleCollapsed?.Invoke());
                _btnExpand.Root.SetXY(CollapsedWidth - 62f, 6f);
                _collapsedGroup.AddChild(_btnExpand.Root);

                _collapsedGroup.onClick.Add((EventCallback1)(ctx =>
                {
                    ctx?.StopPropagation();
                    if (!_draggingSelf && (GetUtcSeconds() - _dragEndedAtUtc) > 0.25)
                    {
                        _onToggleCollapsed?.Invoke();
                    }
                }));

                _root.visible = false;
                owner.AddChild(_root);
            }

            private void ClampWhileDragging()
            {
                if (_root == null || _root.isDisposed || _owner == null || _owner.isDisposed) return;
                float sw = _root.width * _lastAppliedScale;
                float sh = _root.height * _lastAppliedScale;
                _root.SetXY(
                    Mathf.Clamp(_root.x, 8f, Mathf.Max(8f, _owner.width - sw - 8f)),
                    Mathf.Clamp(_root.y, 8f, Mathf.Max(8f, _owner.height - sh - 8f)));
            }

            private void FinishDragging()
            {
                _draggingSelf = false;
                _dragEndedAtUtc = GetUtcSeconds();
                if (_root == null || _root.isDisposed || _owner == null || _owner.isDisposed) return;
                ClampWhileDragging();
                float sw = _root.width * _lastAppliedScale;
                float sh = _root.height * _lastAppliedScale;
                float defaultX = _lastAutoAnchor.x - sw * 0.5f;
                float defaultY = _lastAutoAnchor.y - sh - 10f;
                _onCommitDragOffset?.Invoke(Mathf.Round(_root.x - defaultX), Mathf.Round(_root.y - defaultY));
            }

            private static bool TryComputeAnchor(UIHandCardPanel owner, bool zoomed, out Vector2 anchor)
            {
                anchor = Vector2.zero;
                GComponent container = owner.container_Card;
                if (container == null || container.isDisposed) return false;

                float left = container.pivotAsAnchor ? (-container.width * container.pivotX) : 0f;
                float top = container.pivotAsAnchor ? (-container.height * container.pivotY) : 0f;

                Vector2 tl = container.TransformPoint(new Vector2(left, top), owner);
                Vector2 br = container.TransformPoint(new Vector2(left + container.width, top + container.height), owner);
                if (!IsFinite(tl.x) || !IsFinite(tl.y) || !IsFinite(br.x) || !IsFinite(br.y) || br.x <= tl.x || br.y <= tl.y)
                {
                    return false;
                }

                float cardClearance = 132f;
                int childCount = container.numChildren;
                for (int i = 0; i < childCount; i++)
                {
                    if (container.GetChildAt(i) is UIHandCard_Button_Card card && !card.isDisposed && !card.IsRelease)
                    {
                        float upper = (card.pivotAsAnchor ? (card.height * Mathf.Max(0f, card.pivotY)) : 0f) * Mathf.Abs(card.scaleY)
                            + Mathf.Abs(card.width * card.scaleX) * 0.27f;
                        cardClearance = Mathf.Max(cardClearance, upper + 14f);
                    }
                }

                float localY = top + container.height - 108f - cardClearance - (zoomed ? NativeZoomLiftY : 0f);
                Vector2 fanTop = container.TransformPoint(new Vector2(left, localY), owner);
                float anchorY = IsFinite(fanTop.y) ? fanTop.y : tl.y;
                if (tl.y >= owner.height * 0.35f)
                {
                    anchorY = Mathf.Min(tl.y, anchorY);
                }

                anchor = new Vector2((tl.x + br.x) * 0.5f, anchorY);
                return true;
            }

            private static Color GetCountColor(HandCapSeverity severity)
            {
                switch (severity)
                {
                    case HandCapSeverity.AtOrOverCap: return new Color(1.00f, 0.45f, 0.48f, 1f);
                    case HandCapSeverity.Warning: return new Color(1.00f, 0.82f, 0.36f, 1f);
                    default: return new Color(0.95f, 0.98f, 1.00f, 1f);
                }
            }

            private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

            internal void Hide()
            {
                if (_root != null && !_root.isDisposed)
                {
                    _root.touchable = false;
                    _root.visible = false;
                }
                _draggingSelf = false;
            }

            internal void Dispose()
            {
                if (_root != null && !_root.isDisposed)
                {
                    _root.RemoveFromParent();
                    _root.Dispose();
                }
                _root = null;
                _owner = null;
                _rimBg = null;
                _shellBg = null;
                _filterTrackBg = null;
                _div1 = null;
                _div2 = null;
                _expandedGroup = null;
                _collapsedGroup = null;
                _btnCollapse = null;
                _btnMerge = null;
                _btnSort = null;
                _countLabel = null;
                _btnSettings = null;
                _collapsedDot = null;
                _collapsedLabel = null;
                _btnExpand = null;
                Array.Clear(_filterButtons, 0, _filterButtons.Length);
                _draggingSelf = false;
                _shellDrawn = false;
            }
        }

        #endregion
    }
}
