using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Standalone official module `action-assist` (行动辅助):
    /// Enhances remote dice &amp; skill point selection (UICardWindow_Com_SelectPoint) with:
    /// 1) Branch-colored native circular land icons above each dice number (with monster/hazard/player badges &amp; real speed-adjusted steps);
    /// 2) Auto-appearing multi-branch filter pill bar at forks (← 左路 / → 右路 / ↑ 上路 / ↓ 下路);
    /// 3) Live 3D board route projection (segments, step beads, pass-through stop markers, pulsing landing ring) + compact summary bar.
    /// Pure read-only local overlay — zero network modification and zero IL patches required.
    /// </summary>
    internal sealed class ActionAssistRuntime : MonoBehaviour
    {
        private static ActionAssistRuntime _instance;

        private const float PlanRefreshInterval = 0.12f;
        private const int MaxStackedIconsPerSlot = 3;

        private bool _enabled = XingShuConfigKeys.ActionAssistEnabledDefault;
        private bool _showIcons = XingShuConfigKeys.ActionAssistShowIconsDefault;
        private bool _showBranchFilter = XingShuConfigKeys.ActionAssistShowBranchFilterDefault;
        private bool _showBoardPath = XingShuConfigKeys.ActionAssistShowBoardPathDefault;
        private bool _showSummaryBar = XingShuConfigKeys.ActionAssistShowSummaryBarDefault;
        private float _iconScale = XingShuConfigKeys.ActionAssistIconScaleDefault;

        private bool _navBarEnabled = XingShuConfigKeys.ActionAssistNavBarEnabledDefault;
        private bool _autoGoEnabled = XingShuConfigKeys.ActionAssistAutoGoDefault;
        private bool _cameraPreviewEnabled = XingShuConfigKeys.ActionAssistCameraPreviewDefault;
        private float _navOffsetY = XingShuConfigKeys.ActionAssistNavOffsetYDefault;
        private float _navScale = XingShuConfigKeys.ActionAssistNavScaleDefault;
        private bool _handHoverPreviewEnabled = XingShuConfigKeys.ActionAssistHandHoverPreviewDefault;
        private bool _moveSpeedBadgeEnabled = XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault;
        private bool _hideUpgradeTipEnabled = XingShuConfigKeys.ActionAssistHideUpgradeTipDefault;
        private bool _autoSkipShopEnabled = XingShuConfigKeys.ActionAssistAutoSkipShopDefault;
        private bool _autoSkipMonsterEnabled = XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault;
        private bool _skipAsksFirst = XingShuConfigKeys.ActionAssistSkipAsksFirstDefault;
        // By ShopKind.
        private readonly bool[] _skipPoor = new bool[4];

        private readonly ActionAssistRouteNavController _routeNav = new ActionAssistRouteNavController();
        private readonly ActionAssistBattleHelpers _battleHelpers = new ActionAssistBattleHelpers();
        private LandingBoard _landingBoard;

        private CardWindow _attachedWindow;
        private UICardWindow _attachedUi;
        private GComponent _uiLayer;
        private GComponent _boardLayer;

        private MoveAssistPlan _currentPlan;
        private int _selectedBranch = -1; // -1 = all branches
        private int _hoveredDice = -1;
        private int _selectedDice = -1;
        private double _nextPlanTick;
        private double _nextErrorLog;
        private string _lastUiSig = "";

        private readonly Dictionary<int, string> _tileNameCache = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _tileIconCache = new Dictionary<int, string>();
        private readonly Dictionary<int, UnitLand> _tileObjCache = new Dictionary<int, UnitLand>();

        // Reusable visual pools for 3D board route projection
        private readonly List<GObject> _boardObjects = new List<GObject>(64);

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistEnabled, XingShuConfigKeys.ActionAssistEnabledDefault);

        internal static bool ShowIcons => _instance != null
            ? _instance._showIcons
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowIcons, XingShuConfigKeys.ActionAssistShowIconsDefault);

        internal static bool ShowBranchFilter => _instance != null
            ? _instance._showBranchFilter
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowBranchFilter, XingShuConfigKeys.ActionAssistShowBranchFilterDefault);

        internal static bool ShowBoardPath => _instance != null
            ? _instance._showBoardPath
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowBoardPath, XingShuConfigKeys.ActionAssistShowBoardPathDefault);

        internal static bool ShowSummaryBar => _instance != null
            ? _instance._showSummaryBar
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowSummaryBar, XingShuConfigKeys.ActionAssistShowSummaryBarDefault);

        internal static float IconScale => _instance != null
            ? _instance._iconScale
            : XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistIconScale, XingShuConfigKeys.ActionAssistIconScaleDefault,
                XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);

        internal static bool NavBarEnabled => _instance != null
            ? _instance._navBarEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistNavBarEnabled, XingShuConfigKeys.ActionAssistNavBarEnabledDefault);

        internal static bool AutoGoEnabled => _instance != null
            ? _instance._autoGoEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoGo, XingShuConfigKeys.ActionAssistAutoGoDefault);

        internal static bool CameraPreviewEnabled => _instance != null
            ? _instance._cameraPreviewEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistCameraPreview, XingShuConfigKeys.ActionAssistCameraPreviewDefault);

        internal static float NavOffsetY => _instance != null
            ? _instance._navOffsetY
            : XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistNavOffsetY, XingShuConfigKeys.ActionAssistNavOffsetYDefault,
                XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax);

        internal static float NavScale => _instance != null
            ? _instance._navScale
            : XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistNavScale, XingShuConfigKeys.ActionAssistNavScaleDefault,
                XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax);

        internal static bool HandHoverPreviewEnabled => _instance != null
            ? _instance._handHoverPreviewEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistHandHoverPreview, XingShuConfigKeys.ActionAssistHandHoverPreviewDefault);

        internal static bool MoveSpeedBadgeEnabled => _instance != null
            ? _instance._moveSpeedBadgeEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistMoveSpeedBadge, XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault);

        internal static bool HideUpgradeTipEnabled => _instance != null
            ? _instance._hideUpgradeTipEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistHideUpgradeTip, XingShuConfigKeys.ActionAssistHideUpgradeTipDefault);

        internal static bool AutoSkipShopEnabled => _instance != null
            ? _instance._autoSkipShopEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoSkipShop, XingShuConfigKeys.ActionAssistAutoSkipShopDefault);

        internal static bool AutoSkipMonsterEnabled => _instance != null
            ? _instance._autoSkipMonsterEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoSkipMonster, XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault);

        internal static void Install(GameObject host)
        {
            if (host == null || !LauncherModules.CanLoad(nameof(ActionAssistRuntime))) return;
            if (_instance == null)
            {
                _instance = host.GetComponent<ActionAssistRuntime>() ?? host.AddComponent<ActionAssistRuntime>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.ActionAssist",
                    "行动辅助",
                    () => SetEnabled(!IsEnabled),
                    34,
                    "移动寻路导航条与一键直达、遥控骰子/手牌悬停预览、移动速度加成与自动跳店/放怪",
                    "行动",
                    () => IsEnabled);
            }
            catch { }
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._enabled = value;
                if (!value) _instance.ClearOverlays();
                else _instance.ForceRebuild();
            }
        }

        internal static void SetShowIcons(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistShowIcons, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._showIcons = value; _instance.ForceRebuild(); }
        }

        internal static void SetShowBranchFilter(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistShowBranchFilter, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._showBranchFilter = value;
                if (!value) _instance._selectedBranch = -1;
                _instance.ForceRebuild();
            }
        }

        internal static void SetShowBoardPath(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistShowBoardPath, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._showBoardPath = value; _instance.ForceRebuild(); }
        }

        internal static void SetShowSummaryBar(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistShowSummaryBar, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._showSummaryBar = value; _instance.ForceRebuild(); }
        }

        internal static void SetIconScale(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ActionAssistIconScale, clamped,
                XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._iconScale = clamped;
                _instance.SyncSubsystems();
                _instance.ForceRebuild();
            }
        }

        internal static void SetNavBarEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistNavBarEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._navBarEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetAutoGoEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistAutoGo, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._autoGoEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetCameraPreviewEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistCameraPreview, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._cameraPreviewEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetNavOffsetY(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ActionAssistNavOffsetY, clamped,
                XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._navOffsetY = clamped; _instance.SyncSubsystems(); }
        }

        internal static void SetNavScale(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ActionAssistNavScale, clamped,
                XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._navScale = clamped; _instance.SyncSubsystems(); }
        }

        internal static void SetHandHoverPreviewEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistHandHoverPreview, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._handHoverPreviewEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetMoveSpeedBadgeEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistMoveSpeedBadge, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._moveSpeedBadgeEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetHideUpgradeTipEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistHideUpgradeTip, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._hideUpgradeTipEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static bool SkipsPoor(ShopKind kind) => _instance != null
            ? _instance._skipPoor[(int)kind]
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistSkipPoor[(int)kind], XingShuConfigKeys.ActionAssistSkipPoorDefault);

        internal static void SetSkipsPoor(ShopKind kind, bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistSkipPoor[(int)kind], value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._skipPoor[(int)kind] = value; _instance.SyncSubsystems(); }
        }

        internal static void SetAutoSkipShopEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistAutoSkipShop, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._autoSkipShopEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static void SetAutoSkipMonsterEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistAutoSkipMonster, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._autoSkipMonsterEnabled = value; _instance.SyncSubsystems(); }
        }

        internal static bool SkipAsksFirst => _instance != null
            ? _instance._skipAsksFirst
            : XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistSkipAsksFirst, XingShuConfigKeys.ActionAssistSkipAsksFirstDefault);

        internal static void SetSkipAsksFirst(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistSkipAsksFirst, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._skipAsksFirst = value; _instance.SyncSubsystems(); }
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.ActionAssistEnabledDefault);
            SetShowIcons(XingShuConfigKeys.ActionAssistShowIconsDefault);
            SetShowBranchFilter(XingShuConfigKeys.ActionAssistShowBranchFilterDefault);
            SetShowBoardPath(XingShuConfigKeys.ActionAssistShowBoardPathDefault);
            SetShowSummaryBar(XingShuConfigKeys.ActionAssistShowSummaryBarDefault);
            SetIconScale(XingShuConfigKeys.ActionAssistIconScaleDefault);
            SetNavBarEnabled(XingShuConfigKeys.ActionAssistNavBarEnabledDefault);
            SetAutoGoEnabled(XingShuConfigKeys.ActionAssistAutoGoDefault);
            SetCameraPreviewEnabled(XingShuConfigKeys.ActionAssistCameraPreviewDefault);
            SetNavOffsetY(XingShuConfigKeys.ActionAssistNavOffsetYDefault);
            SetNavScale(XingShuConfigKeys.ActionAssistNavScaleDefault);
            SetHandHoverPreviewEnabled(XingShuConfigKeys.ActionAssistHandHoverPreviewDefault);
            SetMoveSpeedBadgeEnabled(XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault);
            SetHideUpgradeTipEnabled(XingShuConfigKeys.ActionAssistHideUpgradeTipDefault);
            SetAutoSkipShopEnabled(XingShuConfigKeys.ActionAssistAutoSkipShopDefault);
            SetAutoSkipMonsterEnabled(XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault);
            SetSkipAsksFirst(XingShuConfigKeys.ActionAssistSkipAsksFirstDefault);
            for (int i = 0; i < XingShuConfigKeys.ActionAssistSkipPoor.Length; i++) SetSkipsPoor((ShopKind)i, XingShuConfigKeys.ActionAssistSkipPoorDefault);
        }

        private void Awake()
        {
            _landingBoard = new LandingBoard { Icon = ResolveLandIcon, Name = ResolveLandName, Home = IsSelfBornTile, Point = ResolveScreenPoint, Tile = ResolveTileBox, Others = NoteTaken, Look = LookAtTile };
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadPrefs();
            SyncSubsystems();
        }

        private void LoadPrefs()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistEnabled, XingShuConfigKeys.ActionAssistEnabledDefault);
            _showIcons = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowIcons, XingShuConfigKeys.ActionAssistShowIconsDefault);
            _showBranchFilter = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowBranchFilter, XingShuConfigKeys.ActionAssistShowBranchFilterDefault);
            _showBoardPath = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowBoardPath, XingShuConfigKeys.ActionAssistShowBoardPathDefault);
            _showSummaryBar = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistShowSummaryBar, XingShuConfigKeys.ActionAssistShowSummaryBarDefault);
            _iconScale = XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistIconScale, XingShuConfigKeys.ActionAssistIconScaleDefault,
                XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);

            _navBarEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistNavBarEnabled, XingShuConfigKeys.ActionAssistNavBarEnabledDefault);
            _autoGoEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoGo, XingShuConfigKeys.ActionAssistAutoGoDefault);
            _cameraPreviewEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistCameraPreview, XingShuConfigKeys.ActionAssistCameraPreviewDefault);
            _navOffsetY = XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistNavOffsetY, XingShuConfigKeys.ActionAssistNavOffsetYDefault,
                XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax);
            _navScale = XingShuConfigService.GetFloat(XingShuConfigKeys.ActionAssistNavScale, XingShuConfigKeys.ActionAssistNavScaleDefault,
                XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax);
            _handHoverPreviewEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistHandHoverPreview, XingShuConfigKeys.ActionAssistHandHoverPreviewDefault);
            _moveSpeedBadgeEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistMoveSpeedBadge, XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault);
            _hideUpgradeTipEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistHideUpgradeTip, XingShuConfigKeys.ActionAssistHideUpgradeTipDefault);
            _autoSkipShopEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoSkipShop, XingShuConfigKeys.ActionAssistAutoSkipShopDefault);
            _autoSkipMonsterEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistAutoSkipMonster, XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault);
            AskAboutSkipsAgain();
            _skipAsksFirst = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistSkipAsksFirst, XingShuConfigKeys.ActionAssistSkipAsksFirstDefault);
            for (int i = 0; i < _skipPoor.Length; i++)
                _skipPoor[i] = XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistSkipPoor[i], XingShuConfigKeys.ActionAssistSkipPoorDefault);
        }

        // Most of those who had these two on had touched a key by accident. They are turned off once, and are only on again for whoever
        // chooses them on their page.
        private void AskAboutSkipsAgain()
        {
            if (XingShuConfigService.GetBool(XingShuConfigKeys.ActionAssistSkipAskedAgain, false)) return;
            _autoSkipShopEnabled = _autoSkipMonsterEnabled = false;
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistAutoSkipShop, false);
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistAutoSkipMonster, false);
            XingShuConfigService.SetBool(XingShuConfigKeys.ActionAssistSkipAskedAgain, true);
            XingShuConfigService.Save();
        }

        private void SyncSubsystems()
        {
            _routeNav.Configure(_navBarEnabled, _autoGoEnabled, _cameraPreviewEnabled, _navOffsetY, _navScale);
            _battleHelpers.Configure(
                _handHoverPreviewEnabled,
                _moveSpeedBadgeEnabled,
                _hideUpgradeTipEnabled,
                _autoSkipShopEnabled,
                _autoSkipMonsterEnabled,
                _skipAsksFirst,
                _skipPoor,
                _iconScale);
        }

        private void ForceRebuild()
        {
            _lastUiSig = "";
            _nextPlanTick = 0d;
        }

        private void LateUpdate()
        {
            bool moduleAllowed = LauncherModules.CanLoad(nameof(ActionAssistRuntime));
            if (!moduleAllowed || !_enabled)
            {
                if (_uiLayer != null || _boardLayer != null) ClearOverlays();
                try { _routeNav.Tick(false); } catch { }
                try
                {
                    // Skipping shops and monsters is a feature of its own with its own switches, and goes on without the route.
                    if (moduleAllowed) _battleHelpers.Tick(false, null, null, SetAutoSkipShopEnabled, SetAutoSkipMonsterEnabled);
                    else _battleHelpers.Dispose();
                }
                catch { }
                return;
            }

            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                LogThrottledError("CardWindow", ex);
                ClearOverlays();
            }

            try
            {
                _routeNav.Tick(true);
            }
            catch (Exception ex)
            {
                LogThrottledError("RouteNav", ex);
            }

            try
            {
                _battleHelpers.Tick(
                    true,
                    ComputeCurrentPlan,
                    _landingBoard,
                    SetAutoSkipShopEnabled,
                    SetAutoSkipMonsterEnabled);
            }
            catch (Exception ex)
            {
                LogThrottledError("BattleHelpers", ex);
            }
        }

        private void LogThrottledError(string subsystem, Exception ex)
        {
            double now = ThinkingClock.RealSeconds();
            if (now >= _nextErrorLog)
            {
                _nextErrorLog = now + 10d;
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle($"[ActionAssist.{subsystem}] LateUpdate error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void Tick()
        {
            if (!SimpleSingletonProvider<SceneManager>.hasInstance
                || SimpleSingletonProvider<SceneManager>.inst.currentType == null
                || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
                || !SimpleSingletonProvider<GameLogicManager>.hasInstance
                || !SimpleSingletonProvider<UIManager>.hasInstance
                || !SimpleSingletonProvider<LandManager>.hasInstance)
            {
                ClearOverlays();
                return;
            }

            CardWindow cardWindow = ShownNativeWindows.Find<CardWindow>(SimpleSingletonProvider<UIManager>.inst);
            if (cardWindow == null || cardWindow.isDisposed || !cardWindow.isShowing
                || NativeHideUiHelper.IsWindowInHideUi(cardWindow))
            {
                ClearOverlays();
                return;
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
                ClearOverlays();
                return;
            }

            bool newlyAttached = (_attachedWindow != cardWindow || _attachedUi != ui);
            if (newlyAttached)
            {
                ClearOverlays();
                _attachedWindow = cardWindow;
                _attachedUi = ui;
                _selectedBranch = -1;
                _hoveredDice = -1;
                _selectedDice = -1;
                _nextPlanTick = 0d;
            }

            int maxPoint = listDice.numItems;
            _selectedDice = DetectSelectedDice(listDice, maxPoint);
            _hoveredDice = DetectHoveredDice(listDice, maxPoint);

            double now = ThinkingClock.RealSeconds();
            if (newlyAttached || _currentPlan == null || now >= _nextPlanTick)
            {
                _nextPlanTick = now + PlanRefreshInterval;
                _currentPlan = ComputeCurrentPlan(maxPoint);
                if (_currentPlan == null || !_currentPlan.HasFork || _selectedBranch >= _currentPlan.Branches.Count)
                {
                    _selectedBranch = -1;
                }
            }

            if (_currentPlan == null || _currentPlan.Slots.Count == 0)
            {
                ClearOverlays();
                return;
            }

            EnsureLayers(cardWindow, ui);

            int activeDice = _hoveredDice > 0 ? _hoveredDice : _selectedDice;
            string uiSig = BuildUiSignature(_currentPlan, listDice, activeDice);
            if (uiSig != _lastUiSig)
            {
                _lastUiSig = uiSig;
                RebuildUiOverlay(selectPoint, listDice, _currentPlan, activeDice);
            }

            if (_showBoardPath)
            {
                RenderBoardOverlay(_currentPlan, activeDice);
            }
            else
            {
                ClearBoardObjects();
            }
        }

        private static int DetectSelectedDice(GList listDice, int maxPoint)
        {
            if (listDice == null || listDice.isDisposed) return -1;
            int count = Math.Min(maxPoint, listDice.numChildren);
            // CardWindow.RefreshPointList initializes every dice button with grayed=true and toggles grayed=false on the chosen button.
            for (int i = 0; i < count; i++)
            {
                GObject btn = listDice.GetChildAt(i);
                if (btn != null && !btn.isDisposed && !btn.grayed)
                {
                    return i + 1;
                }
            }
            return -1;
        }

        private int DetectHoveredDice(GList listDice, int maxPoint)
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
                // Extend hit zone upward over the stacked icons so hovering icons also previews the route
                float extTop = minY - 170f * _iconScale;
                if (pos.x >= minX && pos.x <= maxX && pos.y >= extTop && pos.y <= maxY)
                {
                    return i + 1;
                }
            }
            return -1;
        }

        // What each kind of summon is does not change, so it is looked up once.
        private static readonly Dictionary<int, bool> SummonHazards = new Dictionary<int, bool>();

        // The tiles with a trap or an obstacle on them. The route bar uses it too.
        internal static void CollectHazardTiles(BattleLogic battle, HashSet<int> tiles)
        {
            try
            {
                var summons = battle?.summon?._landSummonDict;
                if (summons == null || summons.Count == 0) return;
                foreach (var kv in summons)
                {
                    var lbd = kv.Value;
                    if (lbd == null || lbd.LandId < 0 || !lbd.FinishSummon && (lbd.buffData == null || lbd.buffData.KeepRound == 0)) continue;
                    if (IsHazard(lbd.buffData)) tiles.Add(lbd.LandId);
                }
            }
            catch { }
        }

        private static bool IsHazard(party.model.Buff buff)
        {
            var source = buff?.Source;
            if (source == null || source.S != party.model.buff_source.Types.source.Summon) return true;
            int id = source.Id;
            if (SummonHazards.TryGetValue(id, out bool known)) return known;
            SummonInfoConfigure info = null;
            try { StaticConfigure.Summon.InfoDict.TryGetValue(id, out info); } catch { }
            bool hazard = MoveAssistMath.IsHazard(id, info != null ? (int)info.SummonType : -1);
            // The tables may not be there yet. Ask again then.
            if (info != null) SummonHazards[id] = hazard;
            return hazard;
        }

        private MoveAssistPlan ComputeCurrentPlan(int maxPoint)
        {
            var battle = SimpleSingletonProvider<GameLogicManager>.inst.battle;
            var landMgr = SimpleSingletonProvider<LandManager>.inst;
            if (battle == null || landMgr == null || landMgr.NodeDict == null || landMgr.NodeDict.Count == 0)
            {
                return null;
            }

            var self = battle.GetSelfPlayerData();
            var character = self?.CharacterInst;
            var standLand = character?.standLand;
            if (self == null || character == null || standLand == null)
            {
                return null;
            }

            _tileObjCache.Clear();
            _tileNameCache.Clear();
            _tileIconCache.Clear();

            var adjacency = new Dictionary<int, List<int>>(landMgr.NodeDict.Count);
            foreach (var kv in landMgr.NodeDict)
            {
                UnitLand land = kv.Value;
                if (land == null || land.Disable) continue;
                _tileObjCache[kv.Key] = land;
                var rawAdj = land.AdjacencyLandIds;
                var copy = new List<int>(rawAdj != null ? rawAdj.Count : 0);
                if (rawAdj != null)
                {
                    for (int i = 0; i < rawAdj.Count; i++) copy.Add(rawAdj[i]);
                }
                adjacency[kv.Key] = copy;
            }

            if (!adjacency.ContainsKey(standLand.Id)) return null;

            // Collect legal forward exits (ForceDir hero ignores fromLandId restriction; otherwise priority: visible ground arrows -> CanSelectedLandId -> FrontIds -> Adjacency)
            List<int> firstForward = null;
            bool forceDir = self.player?.Hero != null && self.player.Hero.ForceDir;
            if (forceDir)
            {
                if (adjacency.TryGetValue(standLand.Id, out var allAdj) && allAdj != null && allAdj.Count > 0)
                {
                    firstForward = new List<int>(allAdj);
                }
            }
            else
            {
                try
                {
                    firstForward = MonsterTargetContext.ExtractForwardSteps(self, adjacency);
                }
                catch { }

                if ((firstForward == null || firstForward.Count == 0) && character.fromLandId >= 0)
                {
                    try
                    {
                        var cand = standLand.CanSelectedLandId(character.fromLandId);
                        if (cand != null && cand.Count > 0) firstForward = new List<int>(cand);
                    }
                    catch { }
                }

                if ((firstForward == null || firstForward.Count == 0) && self.player?.FrontIds != null && self.player.FrontIds.Count > 0)
                {
                    firstForward = new List<int>(self.player.FrontIds);
                }
            }

            // Collect live tile occupants & summon hazards
            var monsterTiles = new HashSet<int>();
            var playerTiles = new HashSet<int>();
            var hazardTiles = new HashSet<int>();
            long selfId = self.player != null ? self.player.Id : 0L;

            if (battle.PlayerDatas != null)
            {
                for (int i = 0; i < battle.PlayerDatas.Count; i++)
                {
                    var p = battle.PlayerDatas[i];
                    if (p == null || p.player == null) continue;
                    bool alive = p.Property != null && p.Property.HP != null && p.Property.HP.Value > 0;
                    if (!alive) continue;
                    int nid = p.CharacterInst != null && p.CharacterInst.standLand != null
                        ? p.CharacterInst.standLand.Id
                        : p.player.NodeId;
                    if (nid < 0) continue;
                    if (p.characterType == CharacterType.Monster) monsterTiles.Add(nid);
                    else if (p.characterType == CharacterType.Hero && p.player.Id != selfId) playerTiles.Add(nid);
                }
            }

            CollectHazardTiles(battle, hazardTiles);

            // Remote dice (selectType == 0: "作为下次移动的最终点数") and skill fixed-point dice (selectType == 1)
            // set the exact final step count and do NOT add ExtraMovePoint.
            int extraMove = 0;
            Camera cam = ResolveBoardCamera();

            Func<int, MoveTileInfo> tileResolver = nodeId =>
            {
                bool needStop = false;
                if (_tileObjCache.TryGetValue(nodeId, out var l) && l != null)
                {
                    try { needStop = l.IsNeedStop(); } catch { }
                }
                return new MoveTileInfo
                {
                    NodeId = nodeId,
                    IsNeedStop = needStop,
                    HasMonster = monsterTiles.Contains(nodeId),
                    HasOtherPlayer = playerTiles.Contains(nodeId),
                    HasHazard = hazardTiles.Contains(nodeId),
                };
            };

            Func<int, ScreenVec2> projector = nodeId =>
                cam != null && _tileObjCache.TryGetValue(nodeId, out var l) ? Project(cam, l) : new ScreenVec2(0f, 0f, false);

            return MoveAssistMath.BuildPlan(adjacency, standLand.Id, firstForward, maxPoint, extraMove, tileResolver, projector);
        }

        private void EnsureLayers(CardWindow cardWindow, UICardWindow ui)
        {
            if (_uiLayer == null || _uiLayer.isDisposed || _uiLayer.parent != ui)
            {
                DisposeUiLayer();
                _uiLayer = new GComponent
                {
                    name = "XINGSHU_ActionAssist_UI",
                    touchable = true,
                    opaque = false,
                    sortingOrder = 260,
                };
                _uiLayer.SetSize(ui.width, ui.height);
                ui.AddChild(_uiLayer);
            }

            if (GRoot.inst != null && (_boardLayer == null || _boardLayer.isDisposed || _boardLayer.parent != GRoot.inst))
            {
                DisposeBoardLayer();
                _boardLayer = new GComponent
                {
                    name = "XINGSHU_ActionAssist_Board",
                    touchable = false,
                    opaque = false,
                };
                _boardLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                int cwIdx = GRoot.inst.GetChildIndex(cardWindow);
                if (cwIdx >= 0)
                {
                    GRoot.inst.AddChildAt(_boardLayer, cwIdx);
                }
                else
                {
                    GRoot.inst.AddChild(_boardLayer);
                }
            }
        }

        private string BuildUiSignature(MoveAssistPlan plan, GList listDice, int activeDice)
        {
            var sb = new StringBuilder(160);
            sb.Append(plan.StartNodeId).Append('|')
              .Append(plan.MaxDicePoint).Append('|')
              .Append(plan.ExtraMovePoint).Append('|')
              .Append(plan.HasFork ? 1 : 0).Append('|')
              .Append(_selectedBranch).Append('|')
              .Append(activeDice).Append('|')
              .Append(_showIcons ? 1 : 0).Append('|')
              .Append(_showBranchFilter ? 1 : 0).Append('|')
              .Append(_showSummaryBar ? 1 : 0).Append('|')
              .Append(Mathf.RoundToInt(_iconScale * 100f)).Append('|');
            for (int b = 0; b < plan.Branches.Count; b++)
            {
                sb.Append(plan.Branches[b].FirstStepNodeId).Append(':').Append(plan.Branches[b].Label).Append(',');
            }
            sb.Append('|');
            for (int s = 0; s < plan.Slots.Count; s++)
            {
                var slot = plan.Slots[s];
                for (int o = 0; o < slot.Outcomes.Count; o++)
                {
                    var outc = slot.Outcomes[o];
                    sb.Append(outc.BranchIndex).Append('.').Append(outc.LandingNodeId)
                      .Append(outc.LandingHasMonster ? 'M' : '_')
                      .Append(outc.LandingHasHazard ? 'H' : '_')
                      .Append(outc.LandingHasPlayer ? 'P' : '_').Append(';');
                }
            }
            if (listDice.numChildren > 0)
            {
                var first = listDice.GetChildAt(0);
                var last = listDice.GetChildAt(listDice.numChildren - 1);
                if (first != null && last != null)
                {
                    Vector2 p0 = first.LocalToGlobal(Vector2.zero);
                    Vector2 p1 = last.LocalToGlobal(new Vector2(last.width, last.height));
                    sb.Append(Mathf.RoundToInt(p0.x)).Append(',').Append(Mathf.RoundToInt(p0.y)).Append(',')
                      .Append(Mathf.RoundToInt(p1.x)).Append(',').Append(Mathf.RoundToInt(p1.y));
                }
            }
            return sb.ToString();
        }

        private void RebuildUiOverlay(UICardWindow_Com_SelectPoint selectPoint, GList listDice, MoveAssistPlan plan, int activeDice)
        {
            if (_uiLayer == null || _uiLayer.isDisposed) return;
            _uiLayer.RemoveChildren(0, -1, true);

            int count = Math.Min(plan.Slots.Count, listDice.numChildren);
            if (count <= 0) return;

            bool isMobile = XingShuMobileUIHelper.IsMobile;
            int maxStack = 1;
            for (int i = 0; i < count; i++)
            {
                int visCount = 0;
                var s = plan.Slots[i];
                for (int o = 0; o < s.Outcomes.Count; o++)
                {
                    if (s.Outcomes[o].MatchesBranchFilter(_selectedBranch)) visCount++;
                }
                if (visCount > maxStack) maxStack = visCount;
            }
            float baseIcon = maxStack >= 2 ? (isMobile ? 48f : 44f) : (isMobile ? 54f : 48f);
            float iconSize = Mathf.Clamp(baseIcon * _iconScale, 32f, 70f);
            float iconGap = Mathf.Clamp((maxStack >= 2 ? 4f : 6f) * _iconScale, 3f, 8f);

            float minBtnLeft = float.MaxValue;
            float maxBtnRight = float.MinValue;
            float topMostIconY = float.MaxValue;
            float maxBtnBottom = float.MinValue;

            // Layer 1: Branch-colored circular tile icons stacked directly above each dice number button
            for (int i = 0; i < count; i++)
            {
                GObject btn = listDice.GetChildAt(i);
                if (btn == null || btn.isDisposed || !btn.visible) continue;

                Vector2 tl = _uiLayer.GlobalToLocal(btn.LocalToGlobal(Vector2.zero));
                Vector2 br = _uiLayer.GlobalToLocal(btn.LocalToGlobal(new Vector2(btn.width, btn.height)));
                float btnLeft = Math.Min(tl.x, br.x);
                float btnRight = Math.Max(tl.x, br.x);
                float btnTop = Math.Min(tl.y, br.y);
                float btnBottom = Math.Max(tl.y, br.y);
                float centerX = (btnLeft + btnRight) * 0.5f;

                if (btnLeft < minBtnLeft) minBtnLeft = btnLeft;
                if (btnRight > maxBtnRight) maxBtnRight = btnRight;
                if (btnTop < topMostIconY) topMostIconY = btnTop;
                if (btnBottom > maxBtnBottom) maxBtnBottom = btnBottom;

                var slot = plan.Slots[i];
                int capturedSlotIdx = i;
                bool isSlotActive = (activeDice == slot.DicePoint);

                // Real speed-adjusted step badge below button whenever ExtraMovePoint != 0
                if (plan.ExtraMovePoint != 0)
                {
                    bool boosted = plan.ExtraMovePoint > 0;
                    int stepFace = boosted ? ComicChrome.MintDeep : ComicChrome.CrimsonDeep;
                    int stepRing = boosted ? ComicChrome.Mint : ComicChrome.Crimson;
                    string stepText = $"实走{slot.EffectiveSteps}步";
                    float pillW = Mathf.Clamp((btnRight - btnLeft) * 0.94f, 54f, 88f);
                    float pillH = isMobile ? 22f : 19f;

                    ComicChrome.AddPlate(_uiLayer, centerX - pillW * 0.5f, btnBottom + 3f, pillW, pillH,
                        faceRgb: stepFace, corner: 7f, rim: 2.0f, borderRgb: ComicChrome.Ink,
                        halftone: false, innerRingRgb: stepRing, innerRingW: 1.4f);

                    var lbl = CreateCrispLabel(stepText, isMobile ? 13 : 11, PanelParts.Color(boosted ? ComicChrome.MintSoft : ComicChrome.CrimsonSoft), bold: true);
                    lbl.autoSize = AutoSizeType.None;
                    lbl.align = AlignType.Center;
                    lbl.verticalAlign = VertAlignType.Middle;
                    lbl.SetSize(pillW, pillH);
                    lbl.SetXY(centerX - pillW * 0.5f, btnBottom + 3f);
                    _uiLayer.AddChild(lbl);
                }

                if (!_showIcons) continue;

                // Collect outcomes matching current branch filter
                var visibleOutcomes = new List<MoveRouteOutcome>(slot.Outcomes.Count);
                for (int o = 0; o < slot.Outcomes.Count; o++)
                {
                    if (slot.Outcomes[o].MatchesBranchFilter(_selectedBranch))
                    {
                        visibleOutcomes.Add(slot.Outcomes[o]);
                    }
                }

                int renderCount = Math.Min(visibleOutcomes.Count, MaxStackedIconsPerSlot);
                int overflow = visibleOutcomes.Count - renderCount;

                for (int k = 0; k < renderCount; k++)
                {
                    var outc = visibleOutcomes[k];
                    float y = btnTop - 8f - (k + 1) * iconSize - k * iconGap;
                    if (y < topMostIconY) topMostIconY = y;

                    var branch = plan.GetBranch(outc.BranchIndex);
                    Color ringCol = outc.IsSharedStem
                        ? new Color(0.94f, 0.96f, 1f, 0.95f)
                        : ParseHexColor(branch != null ? branch.ColorHex : "#38BDF8", Color.cyan);
                    string shortArrow = (plan.HasFork && !outc.IsSharedStem && branch != null) ? branch.ShortArrow : "";

                    var tileBadge = CreateTileIconBadge(
                        outc,
                        iconSize,
                        ringCol,
                        shortArrow,
                        highlighted: isSlotActive,
                        onClick: delegate
                        {
                            SelectDiceButton(listDice, capturedSlotIdx);
                        });
                    tileBadge.SetXY(centerX - iconSize * 0.5f, y);
                    _uiLayer.AddChild(tileBadge);
                }

                if (overflow > 0)
                {
                    float moreY = btnTop - 8f - renderCount * (iconSize + iconGap) - 20f;
                    if (moreY < topMostIconY) topMostIconY = moreY;
                    ComicChrome.AddPill(_uiLayer, centerX - 18f, moreY, 36f, 18f,
                        faceRgb: ComicChrome.Plate, borderRgb: ComicChrome.Ink, rim: 2.0f, halftone: false);

                    var moreTxt = CreateCrispLabel("+" + overflow, 11, PanelParts.Color(ComicChrome.Text), bold: true);
                    moreTxt.autoSize = AutoSizeType.None;
                    moreTxt.align = AlignType.Center;
                    moreTxt.verticalAlign = VertAlignType.Middle;
                    moreTxt.SetSize(36f, 18f);
                    moreTxt.SetXY(centerX - 18f, moreY);
                    _uiLayer.AddChild(moreTxt);
                }
            }

            if (minBtnLeft >= maxBtnRight) return;
            float rowCenterX = (minBtnLeft + maxBtnRight) * 0.5f;

            // Layer 2: Multi-branch filter pill bar (auto-appears ONLY when a fork exists!)
            if (plan.HasFork && _showBranchFilter && plan.Branches.Count > 1)
            {
                BuildBranchFilterBar(plan, rowCenterX, topMostIconY - 8f, isMobile);
            }

            // Layer 3b: Compact summary strip cleanly positioned without blocking 确定 / 返回 buttons
            if (_showSummaryBar)
            {
                BuildSummaryBar(selectPoint, plan, activeDice, rowCenterX, maxBtnBottom, plan.ExtraMovePoint != 0, isMobile);
            }
        }

        private GComponent CreateTileIconBadge(
            MoveRouteOutcome outc,
            float size,
            Color ringColor,
            string shortArrow,
            bool highlighted,
            Action onClick)
        {
            var holder = new GComponent
            {
                touchable = true,
                opaque = true,
            };
            holder.SetSize(size, size);
            holder.onClick.Set((EventCallback0)delegate { onClick?.Invoke(); });

            // Crisp comic circular backing (outer dark ink rim + branch color ring + solid purple-charcoal face)
            if (highlighted)
            {
                ComicChrome.AddRingCircle(holder, size * 0.5f, size * 0.5f, size + 6f,
                    faceRgb: ComicChrome.Face, ringRgb: ComicChrome.Edge, ringWidth: 2.2f, outerInk: true);
            }

            ComicChrome.AddRingCircle(holder, size * 0.5f, size * 0.5f, size,
                faceRgb: ComicChrome.Plate, ringRgb: ComicChrome.Rgb(ringColor),
                ringWidth: highlighted ? 3.2f : 2.6f, outerInk: true);

            // Native circular tile icon via UnitLand.GetLandIcon() using game's UI.TextureLoader (Addressables UT_Platform_*)
            string iconUrl = ResolveLandIcon(outc.LandingNodeId);
            if (!string.IsNullOrEmpty(iconUrl))
            {
                GLoader loader = new global::UI.TextureLoader
                {
                    touchable = false,
                    autoSize = false,
                    fill = FillType.Scale,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                };
                float inset = 2.5f;
                loader.SetXY(inset, inset);
                loader.SetSize(size - inset * 2f, size - inset * 2f);
                holder.AddChild(loader);
                // Assign url AFTER SetSize + AddChild so synchronous cache hits scale cleanly
                loader.url = iconUrl;
            }
            else
            {
                string shortName = TrimText(ResolveLandName(outc.LandingNodeId), 2);
                var fallback = CreateCrispLabel(shortName, Mathf.RoundToInt(size * 0.28f), Color.white, bold: true);
                fallback.autoSize = AutoSizeType.None;
                fallback.align = AlignType.Center;
                fallback.verticalAlign = VertAlignType.Middle;
                fallback.SetSize(size - 4f, size - 4f);
                fallback.SetXY(2f, 2f);
                holder.AddChild(fallback);
            }

            // Direction mini-pill at bottom-left when multiple branches exist
            if (!string.IsNullOrEmpty(shortArrow))
            {
                float dSize = Mathf.Clamp(size * 0.36f, 16f, 22f);
                ComicChrome.AddRingCircle(holder, -2f + dSize * 0.5f, size - dSize * 0.5f + 2f, dSize,
                    faceRgb: PanelInk.Shade(ComicChrome.Rgb(ringColor), 0.85f),
                    ringRgb: ComicChrome.Edge, ringWidth: 1.4f, outerInk: true);

                var dirTxt = CreateCrispLabel(shortArrow, Mathf.Clamp(Mathf.RoundToInt(dSize * 0.68f), 10, 14), Color.white, bold: true);
                dirTxt.autoSize = AutoSizeType.None;
                dirTxt.align = AlignType.Center;
                dirTxt.verticalAlign = VertAlignType.Middle;
                dirTxt.SetSize(dSize, dSize);
                dirTxt.SetXY(-2f, size - dSize + 2f);
                holder.AddChild(dirTxt);
            }

            // Entity warning mini-badge at top-right (Monster > Hazard > Player)
            string warnGlyph = null;
            int warnRgb = 0;
            if (outc.LandingHasMonster) { warnGlyph = "怪"; warnRgb = ComicChrome.Crimson; }
            else if (outc.LandingHasHazard) { warnGlyph = "障"; warnRgb = ComicChrome.Amber; }
            else if (outc.LandingHasPlayer) { warnGlyph = "人"; warnRgb = ComicChrome.Sky; }

            if (warnGlyph != null)
            {
                float wSize = Mathf.Clamp(size * 0.38f, 17f, 23f);
                ComicChrome.AddRingCircle(holder, size - wSize * 0.5f + 2f, -3f + wSize * 0.5f, wSize,
                    faceRgb: warnRgb, ringRgb: ComicChrome.Edge, ringWidth: 1.5f, outerInk: true);

                var wTxt = CreateCrispLabel(warnGlyph, Mathf.Clamp(Mathf.RoundToInt(wSize * 0.62f), 10, 13), Color.white, bold: true);
                wTxt.autoSize = AutoSizeType.None;
                wTxt.align = AlignType.Center;
                wTxt.verticalAlign = VertAlignType.Middle;
                wTxt.SetSize(wSize, wSize);
                wTxt.SetXY(size - wSize + 2f, -3f);
                holder.AddChild(wTxt);
            }

            // Pass-through stoppable special tile dot at bottom-right
            if (outc.PassThroughStopNodes.Count > 0)
            {
                float dot = Mathf.Clamp(size * 0.24f, 10f, 14f);
                float cx = size - dot * 0.5f + 1f;
                float cy = size - dot * 0.5f + 1f;
                ComicChrome.AddRingCircle(holder, cx, cy, dot,
                    faceRgb: ComicChrome.Lit, ringRgb: ComicChrome.Edge, ringWidth: 1.4f, outerInk: true);
            }

            return holder;
        }

        private void BuildBranchFilterBar(MoveAssistPlan plan, float centerX, float bottomY, bool isMobile)
        {
            float pillH = isMobile ? 32f : 28f;
            float gap = 8f;
            float padX = 14f;
            int fontSize = isMobile ? 15 : 14;

            var labels = new List<string>(plan.Branches.Count + 1) { "全部路线" };
            var colors = new List<Color>(plan.Branches.Count + 1) { new Color(0.86f, 0.90f, 0.98f, 1f) };
            for (int i = 0; i < plan.Branches.Count; i++)
            {
                var b = plan.Branches[i];
                labels.Add("● " + b.Label);
                colors.Add(ParseHexColor(b.ColorHex, Color.cyan));
            }

            var txtFields = new GTextField[labels.Count];
            var widths = new float[labels.Count];
            float totalW = 16f; // outer bar padding
            for (int i = 0; i < labels.Count; i++)
            {
                int targetBranch = i == 0 ? -1 : plan.Branches[i - 1].BranchIndex;
                bool active = (_selectedBranch == targetBranch);
                Color accent = colors[i];
                Color txtCol = active
                    ? Color.white
                    : new Color(accent.r * 0.85f + 0.15f, accent.g * 0.85f + 0.15f, accent.b * 0.85f + 0.15f, 0.96f);
                var measured = CreateCrispLabel(labels[i], fontSize, txtCol, bold: active);
                measured.autoSize = AutoSizeType.Both;
                txtFields[i] = measured;
                widths[i] = Math.Max(isMobile ? 96f : 84f, measured.width + padX * 2f);
                totalW += widths[i];
                if (i > 0) totalW += gap;
            }

            float barH = pillH + 10f;
            float barX = Mathf.Clamp(centerX - totalW * 0.5f, 12f, Math.Max(12f, _uiLayer.width - totalW - 12f));
            float barY = Math.Max(8f, bottomY - barH);

            ComicChrome.AddPill(_uiLayer, barX, barY, totalW, barH,
                faceRgb: ComicChrome.Face, borderRgb: ComicChrome.Ink, rim: 2.6f, dieCut: true, halftone: true);

            float cursorX = barX + 8f;
            float pillY = barY + 5f;
            for (int i = 0; i < labels.Count; i++)
            {
                int targetBranch = i == 0 ? -1 : plan.Branches[i - 1].BranchIndex;
                bool active = (_selectedBranch == targetBranch);
                int accentRgb = ComicChrome.Rgb(colors[i]);

                var btn = new GComponent { touchable = true, opaque = true };
                btn.SetSize(widths[i], pillH);
                btn.SetXY(cursorX, pillY);

                int faceRgb = active ? ComicChrome.Mix(ComicChrome.Plate, accentRgb, 0.36f) : ComicChrome.Card;
                ComicChrome.AddPill(btn, 0f, 0f, widths[i], pillH,
                    faceRgb: faceRgb, borderRgb: ComicChrome.Ink, rim: 2.1f, dieCut: false, halftone: true,
                    innerRingRgb: active ? accentRgb : -1, innerRingW: 1.8f);

                var txt = txtFields[i];
                txt.SetXY((widths[i] - txt.width) * 0.5f, (pillH - txt.height) * 0.5f);
                btn.AddChild(txt);

                int capturedBranch = targetBranch;
                btn.onClick.Set((EventCallback0)delegate
                {
                    _selectedBranch = capturedBranch;
                    _lastUiSig = "";
                });

                _uiLayer.AddChild(btn);
                cursorX += widths[i] + gap;
            }
        }

        private float ResolveSummaryBarY(UICardWindow_Com_SelectPoint selectPoint, float maxBtnBottom, bool hasSpeedBadge, bool isMobile)
        {
            float baseBelow = maxBtnBottom + (hasSpeedBadge ? (isMobile ? 30f : 26f) : 10f);
            float maxActionBottom = float.MinValue;

            bool isSkillMode = selectPoint.selectType != null && selectPoint.selectType.selectedIndex == 1;
            GObject[] actionButtons = isSkillMode
                ? new GObject[] { selectPoint.btn_OK, selectPoint.btn_Cancel }
                : new GObject[] { selectPoint.btn_SurePoint };

            for (int i = 0; i < actionButtons.Length; i++)
            {
                var ab = actionButtons[i];
                if (ab == null || ab.isDisposed || !ab.visible || ab.height < 8f) continue;
                Vector2 tl = _uiLayer.GlobalToLocal(ab.LocalToGlobal(Vector2.zero));
                Vector2 br = _uiLayer.GlobalToLocal(ab.LocalToGlobal(new Vector2(ab.width, ab.height)));
                float bot = Math.Max(tl.y, br.y);
                if (bot > maxBtnBottom && bot > maxActionBottom)
                {
                    maxActionBottom = bot;
                }
            }

            if (maxActionBottom > float.MinValue)
            {
                // Anchor consistently right below 返回/确定 so buttons & native prompt are never overlapped and the bar never jumps between 1-line and multi-line summaries
                return maxActionBottom + 10f;
            }
            return baseBelow;
        }

        private void BuildSummaryBar(UICardWindow_Com_SelectPoint selectPoint, MoveAssistPlan plan, int activeDice, float centerX, float maxBtnBottom, bool hasSpeedBadge, bool isMobile)
        {
            string ubb = FormatSummaryUbb(plan, activeDice);
            if (string.IsNullOrEmpty(ubb)) return;

            int fontSize = isMobile ? 16 : 14;
            var txt = CreateCrispLabel(ubb, fontSize, Color.white, bold: false, ubb: true);
            txt.autoSize = AutoSizeType.Both;
            txt.align = AlignType.Center;

            float maxW = Math.Min(_uiLayer.width - 36f, 760f);
            if (txt.width > maxW - 32f)
            {
                txt.autoSize = AutoSizeType.Height;
                txt.SetSize(maxW - 32f, 0f);
            }

            float barW = Mathf.Clamp(txt.width + 32f, 220f, maxW);
            float barH = Mathf.Max(isMobile ? 34f : 30f, txt.height + 14f);
            float desiredY = ResolveSummaryBarY(selectPoint, maxBtnBottom, hasSpeedBadge, isMobile);
            float barX = Mathf.Clamp(centerX - barW * 0.5f, 18f, Math.Max(18f, _uiLayer.width - barW - 18f));
            float barY = Mathf.Clamp(desiredY, 8f, Math.Max(8f, _uiLayer.height - barH - 12f));

            ComicChrome.AddPlate(_uiLayer, barX, barY, barW, barH,
                faceRgb: ComicChrome.Plate, corner: 10f, rim: 2.6f, dieCut: true, halftone: true);

            txt.SetXY(barX + (barW - txt.width) * 0.5f, barY + (barH - txt.height) * 0.5f);
            _uiLayer.AddChild(txt);
        }

        private string FormatSummaryUbb(MoveAssistPlan plan, int activeDice)
        {
            var sb = new StringBuilder(160);
            if (activeDice <= 0)
            {
                if (plan.ExtraMovePoint != 0)
                {
                    string sign = plan.ExtraMovePoint > 0 ? "+" : "";
                    string col = plan.ExtraMovePoint > 0 ? "#6EE7B7" : "#FB7185";
                    sb.Append($"[color={col}][b]当前移速 {sign}{plan.ExtraMovePoint}[/b][/color]  ·  ");
                }
                if (plan.HasFork)
                {
                    sb.Append("[color=#CBD5E1]前方有岔路：点上方胶囊筛选路线，悬停或点选点数预览棋盘路线[/color]");
                }
                else
                {
                    sb.Append("[color=#CBD5E1]悬停或点选点数，可在棋盘实时高亮路线与落点[/color]");
                }
                return sb.ToString();
            }

            var slot = plan.GetSlot(activeDice);
            if (slot == null) return "";

            var visible = new List<MoveRouteOutcome>(slot.Outcomes.Count);
            for (int i = 0; i < slot.Outcomes.Count; i++)
            {
                if (slot.Outcomes[i].MatchesBranchFilter(_selectedBranch)) visible.Add(slot.Outcomes[i]);
            }
            if (visible.Count == 0) return "";

            bool multiLine = visible.Count >= 2;
            sb.Append($"[color=#FDE047][b]点数 {slot.DicePoint}[/b][/color]");
            if (plan.ExtraMovePoint != 0)
            {
                string sign = plan.ExtraMovePoint > 0 ? "+" : "";
                sb.Append($"[color=#94A3B8]（实走 {slot.EffectiveSteps} 步，移速 {sign}{plan.ExtraMovePoint}）[/color]");
            }
            sb.Append(multiLine ? "\n" : "：");

            int limit = Math.Min(visible.Count, 3);
            for (int i = 0; i < limit; i++)
            {
                var outc = visible[i];
                if (i > 0) sb.Append("\n");

                var branch = plan.GetBranch(outc.BranchIndex);
                if (plan.HasFork && !outc.IsSharedStem && branch != null)
                {
                    sb.Append($"[color={branch.ColorHex}][b]{branch.Label}[/b][/color] → ");
                }

                string landName = ResolveLandName(outc.LandingNodeId);
                sb.Append($"[b]{landName}[/b]");

                var tags = new List<string>(4);
                if (outc.LandingHasMonster) tags.Add("[color=#FCA5A5]落点有怪[/color]");
                else if (outc.PassThroughMonster) tags.Add("[color=#FCA5A5]途经怪物[/color]");
                if (outc.LandingHasHazard) tags.Add("[color=#FDBA74]落点陷阱/路障[/color]");
                else if (outc.PassThroughHazard) tags.Add("[color=#FDBA74]途经路障[/color]");
                if (outc.LandingHasPlayer) tags.Add("[color=#93C5FD]落点有玩家[/color]");
                if (outc.PassThroughStopNodes.Count > 0)
                {
                    string stopName = ResolveLandName(outc.PassThroughStopNodes[0]);
                    tags.Add($"[color=#FDE68A]途经{stopName}[/color]");
                }
                if (tags.Count > 0)
                {
                    sb.Append("（").Append(string.Join(" · ", tags.ToArray())).Append("）");
                }
            }
            if (visible.Count > limit)
            {
                sb.Append($"\n[color=#94A3B8]另有 {visible.Count - limit} 条分支（点上方路线胶囊可单独查看）[/color]");
            }
            return sb.ToString();
        }

        private void RenderBoardOverlay(MoveAssistPlan plan, int activeDice)
        {
            if (_boardLayer == null || _boardLayer.isDisposed || GRoot.inst == null) return;
            Camera cam = ResolveBoardCamera();
            if (cam == null)
            {
                ClearBoardObjects();
                return;
            }

            ClearBoardObjects();
            float pulse = 1f + 0.10f * Mathf.Sin((float)(ThinkingClock.RealSeconds() * 5.2));

            // If no dice point is hovered/selected yet, still mark the fork branches on the 3D board so the player sees left vs right instantly!
            if (activeDice <= 0)
            {
                if (!plan.HasFork) return;
                for (int b = 0; b < plan.Branches.Count; b++)
                {
                    var br = plan.Branches[b];
                    if (_selectedBranch >= 0 && br.BranchIndex != _selectedBranch) continue;
                    if (!TryProjectLand(cam, br.ForkNodeId, out Vector2 forkPt)) continue;
                    if (!TryProjectLand(cam, br.FirstStepNodeId, out Vector2 exitPt)) continue;
                    Color col = ParseHexColor(br.ColorHex, Color.cyan);
                    DrawBoardSegment(forkPt, exitPt, col, 4.5f);
                    DrawBoardPill(exitPt + new Vector2(0f, -22f), br.Label, col, isLanding: false);
                }
                return;
            }

            var slot = plan.GetSlot(activeDice);
            if (slot == null || slot.Outcomes.Count == 0) return;

            var visibleOutcomes = new List<MoveRouteOutcome>(slot.Outcomes.Count);
            for (int i = 0; i < slot.Outcomes.Count; i++)
            {
                var outc = slot.Outcomes[i];
                if (!outc.MatchesBranchFilter(_selectedBranch)) continue;
                if (outc.PathNodeIds == null || outc.PathNodeIds.Length < 2) continue;
                visibleOutcomes.Add(outc);
            }
            if (visibleOutcomes.Count == 0) return;

            // Count edge & intermediate bead multiplicity so shared pre-fork stem draws ONCE in clean ice-cyan
            var edgeCounts = new Dictionary<long, int>(32);
            var beadCounts = new Dictionary<int, int>(32);
            for (int i = 0; i < visibleOutcomes.Count; i++)
            {
                var path = visibleOutcomes[i].PathNodeIds;
                for (int k = 0; k < path.Length - 1; k++)
                {
                    long key = (((long)path[k]) << 32) | (uint)path[k + 1];
                    edgeCounts[key] = edgeCounts.TryGetValue(key, out int c) ? (c + 1) : 1;
                }
                for (int k = 1; k < path.Length - 1; k++)
                {
                    int nid = path[k];
                    beadCounts[nid] = beadCounts.TryGetValue(nid, out int c) ? (c + 1) : 1;
                }
            }

            Color sharedStemCol = new Color(0.86f, 0.94f, 1f, 1f);
            var drawnEdges = new HashSet<long>();
            var drawnBeads = new HashSet<int>();
            var drawnLandingNodes = new HashSet<int>();

            // Pass 1: All connecting segments (underneath beads & landing rings)
            for (int i = 0; i < visibleOutcomes.Count; i++)
            {
                var outc = visibleOutcomes[i];
                var branch = plan.GetBranch(outc.BranchIndex);
                Color branchCol = outc.IsSharedStem
                    ? new Color(0.22f, 0.74f, 0.97f, 1f)
                    : ParseHexColor(branch != null ? branch.ColorHex : "#38BDF8", Color.cyan);

                for (int k = 0; k < outc.PathNodeIds.Length - 1; k++)
                {
                    int u = outc.PathNodeIds[k];
                    int v = outc.PathNodeIds[k + 1];
                    long key = (((long)u) << 32) | (uint)v;
                    if (!drawnEdges.Add(key)) continue;
                    if (!TryProjectLand(cam, u, out Vector2 a)) continue;
                    if (!TryProjectLand(cam, v, out Vector2 b)) continue;
                    bool isShared = edgeCounts.TryGetValue(key, out int ec) && ec > 1;
                    DrawBoardSegment(a, b, isShared ? sharedStemCol : branchCol, 5f);
                }
            }

            // Pass 2: Intermediate step beads (1..n-1)
            for (int i = 0; i < visibleOutcomes.Count; i++)
            {
                var outc = visibleOutcomes[i];
                var branch = plan.GetBranch(outc.BranchIndex);
                Color branchCol = outc.IsSharedStem
                    ? new Color(0.22f, 0.74f, 0.97f, 1f)
                    : ParseHexColor(branch != null ? branch.ColorHex : "#38BDF8", Color.cyan);

                int lastIdx = outc.PathNodeIds.Length - 1;
                for (int k = 1; k < lastIdx; k++)
                {
                    int nid = outc.PathNodeIds[k];
                    if (!drawnBeads.Add(nid)) continue;
                    if (!TryProjectLand(cam, nid, out Vector2 pt)) continue;
                    bool isStop = outc.PassThroughStopNodes.Contains(nid);
                    bool isShared = beadCounts.TryGetValue(nid, out int bc) && bc > 1;
                    Color beadCol = isStop
                        ? new Color(0.98f, 0.80f, 0.20f, 1f)
                        : (isShared ? new Color(0.45f, 0.58f, 0.74f, 1f) : branchCol);
                    DrawStepBead(pt, k.ToString(), beadCol);
                }
            }

            // Pass 3: Final landing pulsing rings + floating tile pills (always on top)
            for (int i = 0; i < visibleOutcomes.Count; i++)
            {
                var outc = visibleOutcomes[i];
                var branch = plan.GetBranch(outc.BranchIndex);
                Color branchCol = outc.IsSharedStem
                    ? new Color(0.22f, 0.74f, 0.97f, 1f)
                    : ParseHexColor(branch != null ? branch.ColorHex : "#38BDF8", Color.cyan);

                int landingId = outc.LandingNodeId;
                if (TryProjectLand(cam, landingId, out Vector2 landPt))
                {
                    DrawLandingRing(landPt, branchCol, pulse);
                    if (drawnLandingNodes.Add(landingId))
                    {
                        string prefix = (plan.HasFork && !outc.IsSharedStem && branch != null) ? (branch.ShortArrow + " ") : "";
                        string warn = outc.LandingHasMonster ? " [怪]" : (outc.LandingHasHazard ? " [障]" : (outc.LandingHasPlayer ? " [人]" : ""));
                        DrawBoardPill(landPt + new Vector2(0f, -30f), prefix + ResolveLandName(landingId) + warn, branchCol, isLanding: true);
                    }
                }
            }
        }

        private void DrawBoardSegment(Vector2 a, Vector2 b, Color col, float thickness)
        {
            Vector2 delta = b - a;
            float dist = delta.magnitude;
            if (dist < 4f) return;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            var shadow = new GGraph { touchable = false };
            shadow.SetPivot(0f, 0.5f, true);
            shadow.SetXY(a.x, a.y);
            shadow.rotation = angle;
            float sh = thickness + 3.5f;
            shadow.DrawRoundRect(dist, sh, new Color(0.03f, 0.05f, 0.09f, 0.82f), new[] { sh * 0.5f, sh * 0.5f, sh * 0.5f, sh * 0.5f });
            AddBoardObject(shadow);

            var line = new GGraph { touchable = false };
            line.SetPivot(0f, 0.5f, true);
            line.SetXY(a.x, a.y);
            line.rotation = angle;
            line.DrawRoundRect(dist, thickness, new Color(col.r, col.g, col.b, 0.94f), new[] { thickness * 0.5f, thickness * 0.5f, thickness * 0.5f, thickness * 0.5f });
            AddBoardObject(line);
        }

        private void DrawStepBead(Vector2 pt, string stepNum, Color col)
        {
            float d = XingShuMobileUIHelper.IsMobile ? 24f : 20f;
            var ring = ComicChrome.AddRingCircle(_boardLayer, pt.x, pt.y, d,
                faceRgb: PanelInk.Shade(ComicChrome.Rgb(col), 0.88f),
                ringRgb: ComicChrome.Edge, ringWidth: 1.8f, outerInk: true);
            _boardObjects.Add(ring.Graph);

            var txt = CreateCrispLabel(stepNum, XingShuMobileUIHelper.IsMobile ? 13 : 11, Color.white, bold: true);
            txt.autoSize = AutoSizeType.None;
            txt.align = AlignType.Center;
            txt.verticalAlign = VertAlignType.Middle;
            txt.SetSize(d, d);
            txt.SetXY(pt.x - d * 0.5f, pt.y - d * 0.5f);
            AddBoardObject(txt);
        }

        private void DrawLandingRing(Vector2 pt, Color col, float pulse)
        {
            float rw = (XingShuMobileUIHelper.IsMobile ? 54f : 48f) * _iconScale;
            float rh = rw * 0.58f;
            const int segs = 28;
            var pts = new List<Vector2>(segs);
            float rx = rw * 0.5f;
            float ry = rh * 0.5f;
            for (int i = 0; i < segs; i++)
            {
                float a = (Mathf.PI * 2f * i) / segs;
                pts.Add(new Vector2(rx + Mathf.Cos(a) * rx, ry + Mathf.Sin(a) * ry));
            }
            var ring = new GGraph { touchable = false };
            ring.SetPivot(0.5f, 0.5f, true);
            ring.SetXY(pt.x, pt.y + 4f);
            ring.SetScale(pulse, pulse);
            ring.DrawPolygon(rw, rh, pts, new Color(col.r, col.g, col.b, 0.24f), 3.5f, col);
            AddBoardObject(ring);
        }

        private void DrawBoardPill(Vector2 pt, string label, Color col, bool isLanding)
        {
            int fontSize = XingShuMobileUIHelper.IsMobile ? 16 : 14;
            var txt = CreateCrispLabel(label, fontSize, Color.white, bold: true);
            txt.autoSize = AutoSizeType.Both;
            float pw = Mathf.Max(56f, txt.width + 20f);
            float ph = Mathf.Max(26f, txt.height + 10f);
            float px = pt.x - pw * 0.5f;
            float py = pt.y - ph * 0.5f;

            var plate = ComicChrome.AddPill(_boardLayer, px, py, pw, ph,
                faceRgb: isLanding ? ComicChrome.Plate : ComicChrome.Face,
                borderRgb: ComicChrome.Ink,
                rim: 2.3f,
                dieCut: false,
                halftone: true,
                innerRingRgb: ComicChrome.Rgb(col),
                innerRingW: isLanding ? 1.8f : 1.4f);
            _boardObjects.Add(plate.Graph);

            txt.SetXY(px + (pw - txt.width) * 0.5f, py + (ph - txt.height) * 0.5f);
            AddBoardObject(txt);
        }

        private void AddBoardObject(GObject obj)
        {
            if (_boardLayer == null || _boardLayer.isDisposed) return;
            _boardLayer.AddChild(obj);
            _boardObjects.Add(obj);
        }

        private void ClearBoardObjects()
        {
            if (_boardObjects.Count == 0) return;
            if (_boardLayer != null && !_boardLayer.isDisposed)
            {
                _boardLayer.RemoveChildren(0, -1, true);
            }
            _boardObjects.Clear();
        }

        private bool TryProjectLand(Camera cam, int nodeId, out Vector2 local)
        {
            local = Vector2.zero;
            if (!_tileObjCache.TryGetValue(nodeId, out var land) || land == null) return false;
            Vector3 scr = cam.WorldToScreenPoint(land.transform.position);
            if (scr.z <= 0.1f) return false;
            local = GRoot.inst.GlobalToLocal(new Vector2(scr.x, Screen.height - scr.y));
            return true;
        }

        private static void SelectDiceButton(GList listDice, int index)
        {
            if (listDice == null || listDice.isDisposed || index < 0 || index >= listDice.numChildren) return;
            GObject btn = listDice.GetChildAt(index);
            if (btn == null || btn.isDisposed) return;
            if (!btn.grayed) return; // Already actively selected in CardWindow
            listDice.selectedIndex = index;
            listDice.onClickItem.Call(btn);
        }

        private bool IsSelfBornTile(int nodeId)
        {
            if (!_tileObjCache.TryGetValue(nodeId, out var land) || land == null) return false;
            if (land.LandType != LandType.Born) return false;
            var battle = SimpleSingletonProvider<GameLogicManager>.hasInstance
                ? SimpleSingletonProvider<GameLogicManager>.inst?.battle
                : null;
            var self = battle?.GetSelfPlayerData();
            if (self?.player == null) return false;
            return land.PlayerSerialNumber == self.player.Slot;
        }

        private string ResolveLandIcon(int nodeId)
        {
            if (_tileIconCache.TryGetValue(nodeId, out string cached)) return cached;
            string url = "";
            if (_tileObjCache.TryGetValue(nodeId, out var land) && land != null)
            {
                try { url = land.GetLandIcon() ?? ""; } catch { }
                if (string.IsNullOrEmpty(url))
                {
                    try
                    {
                        if (StaticConfigure.Land.InfoDict.TryGetValue((int)land.LandType, out var cfg) && cfg != null)
                        {
                            url = cfg.LandIcon ?? "";
                        }
                    }
                    catch { }
                }
            }
            _tileIconCache[nodeId] = url;
            return url;
        }

        private string ResolveLandName(int nodeId)
        {
            if (_tileNameCache.TryGetValue(nodeId, out string cached)) return cached;
            string name = "地块#" + nodeId;
            if (_tileObjCache.TryGetValue(nodeId, out var land) && land != null)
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
                if (name.StartsWith("地块#"))
                {
                    name = FallbackLandTypeName(land.LandType);
                }
            }
            _tileNameCache[nodeId] = name;
            return name;
        }

        private static string FallbackLandTypeName(LandType t)
        {
            switch (t)
            {
                case LandType.Born: return "出生点";
                case LandType.FillingStation: return "加油站";
                case LandType.Portal: return "传送门";
                case LandType.Pursuit: return "飞门";
                case LandType.OfferAreward: return "悬赏";
                case LandType.Divination: return "占卜";
                case LandType.Shop: return "商店";
                case LandType.Event: return "事件";
                case LandType.Lottery: return "彩票";
                case LandType.Gamble: return "赌博";
                case LandType.Battery: return "炮台";
                case LandType.MoveAgain: return "再动";
                case LandType.Hospital: return "医院";
                case LandType.DrawCard: return "抽卡";
                case LandType.RollGold: return "星币";
                case LandType.Destiny: return "命运";
                case LandType.BloodLoss: return "掉血";
                case LandType.Jump: return "跳跃";
                case LandType.Monster: return "怪物";
                case LandType.Heal: return "回血";
                case LandType.MonsterPursuit: return "怪物突击";
                case LandType.Pveshop: return "PVE商店";
                case LandType.Gift: return "礼物";
                case LandType.Relic: return "筹码";
                case LandType.Gimmick: return "机关";
                case LandType.Vendor: return "贩卖机";
                case LandType.MindTraining: return "思维训练";
                case LandType.PlantBuildingShop: return "建筑商店";
                default: return "普通格";
            }
        }

        private ScreenVec2 ResolveScreenPoint(int nodeId)
        {
            Camera cam = ResolveBoardCamera();
            return cam != null && _tileObjCache.TryGetValue(nodeId, out var land) ? Project(cam, land) : new ScreenVec2(0f, 0f, false);
        }

        // What the window with the ways better leaves free, besides the tiles.
        private static void NoteTaken(List<PanelBox> boxes)
        {
            Engine.MonsterHeadBadgeHost.Occupied(boxes);
            RightEdge.Statistics(boxes);
            RightEdge.Chips(boxes);
        }

        private PanelBox ResolveTileBox(int nodeId)
        {
            Camera cam = ResolveBoardCamera();
            if (cam == null || !_tileObjCache.TryGetValue(nodeId, out var land) || land == null) return default;
            // A tile is a flat block: its upper side is above its origin.
            float size = land.transform.localScale.y, radius = 7.1f * size;
            Vector3 middle = land.transform.position + Vector3.up * (1.85f * size), forward = cam.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > .0001f ? forward.normalized * radius : Vector3.forward * radius;
            Vector3 at = cam.WorldToScreenPoint(middle), side = cam.WorldToScreenPoint(middle + cam.transform.right * radius);
            Vector3 near = cam.WorldToScreenPoint(middle - forward), far = cam.WorldToScreenPoint(middle + forward);
            if (!(at.z > .1f) || !(near.z > .1f)) return default;
            float wide = Mathf.Abs(side.x - at.x);
            Vector2 a = GRoot.inst.GlobalToLocal(new Vector2(at.x - wide, Screen.height - far.y));
            Vector2 b = GRoot.inst.GlobalToLocal(new Vector2(at.x + wide, Screen.height - near.y));
            return new PanelBox(a.x, a.y, Mathf.Max(0f, b.x - a.x), Mathf.Max(1f, b.y - a.y));
        }

        // What it looks at is in the middle of the screen. The camera only slides, so the way from there to
        // another place of the screen is the same wherever it is.
        private bool LookAtTile(int nodeId, Vector2 place)
        {
            if (ActionAssistRouteBridge.IsCameraBlending()) return false;
            Camera cam = ResolveBoardCamera();
            if (cam == null || !_tileObjCache.TryGetValue(nodeId, out var land) || land == null || !SimpleSingletonProvider<global::Core.Camera.CameraManager>.hasInstance) return true;
            Vector3 to = land.transform.position;
            var board = new Plane(Vector3.up, to);
            Vector2 at = GRoot.inst.LocalToGlobal(place);
            Ray middle = cam.ScreenPointToRay(new Vector3(Screen.width * .5f, Screen.height * .5f)), there = cam.ScreenPointToRay(new Vector3(at.x, Screen.height - at.y));
            if (board.Raycast(middle, out float a) && board.Raycast(there, out float b)) to += middle.GetPoint(a) - there.GetPoint(b);
            MapCameraGUI.JumpToFreeCameraTarget(SimpleSingletonProvider<global::Core.Camera.CameraManager>.inst, to);
            return true;
        }

        private static ScreenVec2 Project(Camera cam, UnitLand land)
        {
            if (land == null) return new ScreenVec2(0f, 0f, false);
            Vector3 scr = cam.WorldToScreenPoint(land.transform.position);
            return scr.z > 0.1f ? new ScreenVec2(scr.x, scr.y, true) : new ScreenVec2(0f, 0f, false);
        }

        private static Camera ResolveBoardCamera()
        {
            if (BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null)
            {
                return BattleSceneController.inst.mainCamera;
            }
            return Camera.main;
        }

        private static GTextField CreateCrispLabel(string text, int size, Color color, bool bold, bool ubb = false)
        {
            return ComicChrome.CreateComicLabel(text, size, ComicChrome.Rgb(color), bold, ubb, stroke: 1.5f);
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return fallback;
            try
            {
                int r = Convert.ToInt32(s.Substring(0, 2), 16);
                int g = Convert.ToInt32(s.Substring(2, 2), 16);
                int b = Convert.ToInt32(s.Substring(4, 2), 16);
                return new Color(r / 255f, g / 255f, b / 255f, 1f);
            }
            catch
            {
                return fallback;
            }
        }

        private static string TrimText(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length > maxLen ? s.Substring(0, maxLen) : s;
        }

        private void DisposeUiLayer()
        {
            if (_uiLayer != null && !_uiLayer.isDisposed) _uiLayer.Dispose();
            _uiLayer = null;
            _lastUiSig = "";
        }

        private void DisposeBoardLayer()
        {
            ClearBoardObjects();
            if (_boardLayer != null && !_boardLayer.isDisposed) _boardLayer.Dispose();
            _boardLayer = null;
        }

        private void ClearOverlays()
        {
            DisposeUiLayer();
            DisposeBoardLayer();
            _attachedWindow = null;
            _attachedUi = null;
            _currentPlan = null;
            _selectedBranch = -1;
            _hoveredDice = -1;
            _selectedDice = -1;
        }

        private void OnDestroy()
        {
            ClearOverlays();
            try { _routeNav.Dispose(); } catch { }
            try { _battleHelpers.Dispose(); } catch { }
            if (_instance == this)
            {
                _instance = null;
                try { AssistBall.Unregister("XingShu.ActionAssist"); } catch { }
            }
        }
    }
}
