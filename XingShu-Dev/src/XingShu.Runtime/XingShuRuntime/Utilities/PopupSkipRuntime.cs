using System;
using System.Collections;
using System.Reflection;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using XingShu.Runtime;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Standalone official module <c>popup-skip-boost</c> (弹窗跳过加速):
    /// One-shot cold-start 3-stage state machine (Notice -> AutoStart -> HomePopups -> Done)
    /// that cleanly closes the UGUI login NoticeWindow via its real Button.onClick (never breaking
    /// LoginSceneController's await), waits for BnSdkManager.Sid readiness instead of blind delays,
    /// prunes selected HomeLogic.homeMessages on EVERY fresh HomeLogic instance (including the one
    /// constructed inside GameLogicManager.InitAccount right before HomePanel.Show), closes any
    /// already-opened lobby collab/promo panel (e.g. MGWTStorePanel), and halts permanently once
    /// cold start finishes or the player navigates away from Home.
    /// </summary>
    internal sealed class PopupSkipRuntime : MonoBehaviour
    {
        private const float PollIntervalSeconds = 0.10f;
        private const float NoticeStageTimeoutSeconds = 45f;
        private const float AutoStartTimeoutSeconds = 90f;
        private const float HomePopupWindowSeconds = 15f;
        private const float DismissCooldownSeconds = 0.40f;

        private const BindingFlags AnyInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy;
        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy;

        private static readonly FieldInfo FieldHomeMessages = typeof(HomeLogic).GetField("homeMessages", AnyInst);
        private static readonly FieldInfo FieldHomeMessageIndex = typeof(HomeLogic).GetField("messageIndex", AnyInst);
        private static readonly FieldInfo FieldUiPropUpWindows = typeof(UIManager).GetField("propUpWindows", BindingFlags.Instance | BindingFlags.Public);

        private static PropertyInfo _bnSdkInstanceProp;
        private static PropertyInfo _bnSdkSidProp;
        private static FieldInfo _bnSdkSidField;
        private static Type _bnSdkType;

        private static PopupSkipRuntime _instance;

        private PopupSkipOptions _options;
        private PopupSkipStage _stage = PopupSkipStage.Done;
        private float _startedAt;
        private float _autoStartStageAt = -1f;
        private float _nextPollAt;
        private float _lastNoticeClickAt = -10f;
        private float _sdkReadyAt = -1f;
        private int _autoStartAttempts;
        private float _lastAutoStartAt = -10f;
        private float _homeEnteredAt = -1f;
        private float _lastHomeDismissAt = -10f;
        private HomeLogic _prunedHomeInstance;
        private int _lastHomeMessageCount = -1;
        private bool _panelSignalBound;

        // Telemetry for F1 Settings UI
        private int _skippedNoticeCount;
        private bool _didAutoStart;
        private int _skippedHomeMessageCount;
        private int _closedLobbyPopupCount;
        private int _stateRevision;

        internal static PopupSkipRuntime Instance => _instance;
        internal static bool IsEnabled => _instance != null ? _instance._options.Enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipEnabled, XingShuConfigKeys.PopupSkipEnabledDefault);
        internal static bool SkipNotice => _instance != null ? _instance._options.SkipNotice
            : XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipNotice, XingShuConfigKeys.PopupSkipNoticeDefault);
        internal static bool AutoClickStart => _instance != null ? _instance._options.AutoClickStart
            : XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipAutoStart, XingShuConfigKeys.PopupSkipAutoStartDefault);
        internal static bool SkipCollabPopups => _instance != null ? _instance._options.SkipCollabPopups
            : XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipCollabPopups, XingShuConfigKeys.PopupSkipCollabPopupsDefault);
        internal static bool SkipPromoAndGift => _instance != null ? _instance._options.SkipPromoAndGift
            : XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipPromoAndGift, XingShuConfigKeys.PopupSkipPromoAndGiftDefault);

        internal static PopupSkipStage CurrentStage => _instance != null ? _instance._stage : PopupSkipStage.Done;
        internal static int StateRevision => _instance != null ? _instance._stateRevision : 0;

        internal static string GetStatusSummary()
        {
            if (_instance == null) return "弹窗跳过加速未启用";
            if (!_instance._options.Enabled) return "已关闭（下次启动生效）";
            string stageText = PopupSkipPolicy.DescribeStage(_instance._stage);
            int totalHome = _instance._skippedHomeMessageCount + _instance._closedLobbyPopupCount;
            return $"当前状态：{stageText}  ·  已跳过公告 {_instance._skippedNoticeCount} 次  ·  自动进大厅 {(_instance._didAutoStart ? "已触发" : "未触发")}  ·  拦截大厅弹窗 {totalHome} 项";
        }

        internal static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(PopupSkipRuntime))) return;
            if (host == null || _instance != null) return;
            _instance = host.GetComponent<PopupSkipRuntime>() ?? host.AddComponent<PopupSkipRuntime>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadConfig();
            _startedAt = Time.unscaledTime;
            _stage = PopupSkipPolicy.ResolveInitialStage(_options);
            if (_stage == PopupSkipStage.AutoStart) _autoStartStageAt = _startedAt;
            _stateRevision++;
            Log($"[PopupSkip] Initialized: stage={_stage}, notice={_options.SkipNotice}, autoStart={_options.AutoClickStart}, collab={_options.SkipCollabPopups}, promo={_options.SkipPromoAndGift}");
        }

        private void OnEnable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnUnitySceneLoaded;
            TryBindPanelSignal();
        }

        private void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnUnitySceneLoaded;
            UnbindPanelSignal();
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnUnitySceneLoaded;
            UnbindPanelSignal();
            if (_instance == this) _instance = null;
        }

        private void LoadConfig()
        {
            _options = new PopupSkipOptions
            {
                Enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipEnabled, XingShuConfigKeys.PopupSkipEnabledDefault),
                SkipNotice = XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipNotice, XingShuConfigKeys.PopupSkipNoticeDefault),
                AutoClickStart = XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipAutoStart, XingShuConfigKeys.PopupSkipAutoStartDefault),
                SkipCollabPopups = XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipCollabPopups, XingShuConfigKeys.PopupSkipCollabPopupsDefault),
                SkipPromoAndGift = XingShuConfigService.GetBool(XingShuConfigKeys.PopupSkipPromoAndGift, XingShuConfigKeys.PopupSkipPromoAndGiftDefault)
            };
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PopupSkipEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._options.Enabled = value;
            if (!value) _instance.Transition(PopupSkipStage.Done, "user-disabled");
            _instance._stateRevision++;
        }

        internal static void SetSkipNotice(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PopupSkipNotice, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._options.SkipNotice = value; _instance._stateRevision++; }
        }

        internal static void SetAutoClickStart(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PopupSkipAutoStart, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._options.AutoClickStart = value; _instance._stateRevision++; }
        }

        internal static void SetSkipCollabPopups(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PopupSkipCollabPopups, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._options.SkipCollabPopups = value; _instance._stateRevision++; }
        }

        internal static void SetSkipPromoAndGift(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PopupSkipPromoAndGift, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._options.SkipPromoAndGift = value; _instance._stateRevision++; }
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.PopupSkipEnabledDefault);
            SetSkipNotice(XingShuConfigKeys.PopupSkipNoticeDefault);
            SetAutoClickStart(XingShuConfigKeys.PopupSkipAutoStartDefault);
            SetSkipCollabPopups(XingShuConfigKeys.PopupSkipCollabPopupsDefault);
            SetSkipPromoAndGift(XingShuConfigKeys.PopupSkipPromoAndGiftDefault);
        }

        // ============================================================
        // Event Hooks (Instant reaction on Scene load / Panel show)
        // ============================================================

        private void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_options.Enabled || _stage == PopupSkipStage.Done) return;
            TryPruneHomeMessages();
            _nextPollAt = 0f;
        }

        private void TryBindPanelSignal()
        {
            if (_panelSignalBound) return;
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr?.signal?.showPanel == null) return;
                uiMgr.signal.showPanel.AddListener(OnShowPanelSignal);
                _panelSignalBound = true;
            }
            catch { }
        }

        private void UnbindPanelSignal()
        {
            if (!_panelSignalBound) return;
            _panelSignalBound = false;
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    SimpleSingletonProvider<UIManager>.inst?.signal?.showPanel?.RemoveListener(OnShowPanelSignal);
                }
            }
            catch { }
        }

        private void OnShowPanelSignal(UIPanelType panelType)
        {
            if (!_options.Enabled || _stage == PopupSkipStage.Done) return;
            int pv = (int)panelType;
            TryPruneHomeMessages();
            if (pv == PopupSkipPolicy.PanelTypeHome || PopupSkipPolicy.ShouldDismissLobbyPanel(pv, panelType.ToString(), _options))
            {
                if (_stage != PopupSkipStage.HomePopups)
                {
                    AdvanceAfterAutoStart("signal-panel-" + pv);
                }
                _nextPollAt = 0f;
            }
            else if (_homeEnteredAt >= 0f && PopupSkipPolicy.IsUserNavigationPanel(pv))
            {
                Transition(PopupSkipStage.Done, "user-nav-panel-" + pv);
            }
        }

        // ============================================================
        // One-Shot Cold-Start State Machine
        // ============================================================

        private void Update()
        {
            if (!_options.Enabled || _stage == PopupSkipStage.Done) return;

            // Zero-allocation per-frame check so fresh HomeLogic created in InitAccount()
            // is pruned BEFORE HomePanel.Show() -> TriggerMessage() fires MGWTStorePanel!
            if (_options.SkipCollabPopups || _options.SkipPromoAndGift)
            {
                TryPruneHomeMessages();
            }

            float now = Time.unscaledTime;
            if (now < _nextPollAt) return;
            _nextPollAt = now + PollIntervalSeconds;

            try
            {
                TryBindPanelSignal();

                // If Hub/Android auto-enter is taking over navigation, stop touching lobby panels immediately.
                if (NativeRoomAutoEnter.IsBusy && _stage == PopupSkipStage.HomePopups)
                {
                    Transition(PopupSkipStage.Done, "auto-enter-busy");
                    return;
                }

                // Universal fast-forward: if HomePanel or a lobby collab/promo panel is ALREADY active
                // (e.g., player logged in manually or HomePanel jumped straight to MGWTStorePanel),
                // advance immediately to HomePopups and handle it in this very tick!
                if (_stage == PopupSkipStage.Notice || _stage == PopupSkipStage.AutoStart)
                {
                    if (TryGetCurrentPanelInfo(out int curType, out string curName)
                        && PopupSkipPolicy.ShouldFastForwardToHomePopups(curType, curName, _options))
                    {
                        AdvanceAfterAutoStart("fast-forward-" + curName + "(" + curType + ")");
                    }
                }

                switch (_stage)
                {
                    case PopupSkipStage.Notice:
                        TickNoticeStage(now);
                        break;
                    case PopupSkipStage.AutoStart:
                        TickAutoStartStage(now);
                        break;
                    case PopupSkipStage.HomePopups:
                        TickHomePopupsStage(now);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log("[PopupSkip] 状态机轮询异常: " + ex.Message);
            }
        }

        private void Transition(PopupSkipStage next, string reason)
        {
            if (_stage == next) return;
            PopupSkipStage prev = _stage;
            _stage = next;
            if (next == PopupSkipStage.AutoStart && _autoStartStageAt < 0f)
            {
                _autoStartStageAt = Time.unscaledTime;
            }
            _stateRevision++;
            Log($"[PopupSkip] Stage {prev} -> {next} ({reason})");
            if (next == PopupSkipStage.Done)
            {
                UnbindPanelSignal();
            }
        }

        private void AdvanceAfterNotice(string reason)
        {
            if (_options.AutoClickStart) Transition(PopupSkipStage.AutoStart, reason);
            else if (_options.SkipCollabPopups || _options.SkipPromoAndGift) Transition(PopupSkipStage.HomePopups, reason);
            else Transition(PopupSkipStage.Done, reason);
        }

        private void AdvanceAfterAutoStart(string reason)
        {
            Transition(PopupSkipPolicy.ResolveStageAfterAutoStartTimeout(_options), reason);
        }

        // ============================================================
        // Stage 1: Dismiss Official Login NoticeWindow (UGUI + FairyGUI)
        // ============================================================

        private void TickNoticeStage(float now)
        {
            if (!_options.SkipNotice)
            {
                AdvanceAfterNotice("notice-disabled");
                return;
            }

            // 1. Check UGUI NoticeWindow (UGUIRoot(Clone)/Canvas/NoticeWindow)
            GameObject uguiNotice = GameObject.Find("UGUIRoot(Clone)/Canvas/NoticeWindow");
            if (uguiNotice != null && uguiNotice.activeInHierarchy)
            {
                if (now - _lastNoticeClickAt >= 0.45f && TryInvokeUguiCloseButton(uguiNotice))
                {
                    _lastNoticeClickAt = now;
                    _skippedNoticeCount++;
                    _stateRevision++;
                    Log("[PopupSkip] 已通过原生关闭回调关闭登录公告窗 (UGUI NoticeWindow)");
                }
                return;
            }

            // 2. Check FairyGUI NoticeWindow if present
            if (SimpleSingletonProvider<UIManager>.hasInstance)
            {
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
                NoticeWindow fguiNotice = ShownNativeWindows.Find<NoticeWindow>(uiMgr);
                if (fguiNotice != null && now - _lastNoticeClickAt >= 0.45f)
                {
                    _lastNoticeClickAt = now;
                    if (TryCloseBaseWindow(fguiNotice))
                    {
                        _skippedNoticeCount++;
                        _stateRevision++;
                        Log("[PopupSkip] 已关闭 FairyGUI 公告窗");
                    }
                    return;
                }

                // Once LoginPanel's ILoginComponent is already mounted, NoticeWindow phase is done.
                if (uiMgr?.currentPanel is LoginPanel loginPanel && loginPanel.ILoginComponent != null)
                {
                    AdvanceAfterNotice("login-interaction-ready");
                    if (_stage == PopupSkipStage.AutoStart)
                    {
                        TickAutoStartStage(now);
                    }
                    return;
                }
            }

            if (now - _startedAt >= NoticeStageTimeoutSeconds)
            {
                AdvanceAfterNotice("notice-timeout");
            }
        }

        private static bool TryInvokeUguiCloseButton(GameObject root)
        {
            if (root == null) return false;
            Transform[] children = root.GetComponentsInChildren<Transform>(includeInactive: false);
            if (children == null || children.Length == 0) return false;

            // Pass 1: Score UnityEngine.UI.Button components strictly by close/return/mask name
            Button bestBtn = null;
            int bestBtnScore = 0;
            GameObject bestGenericGo = null;
            int bestGenericScore = 0;

            for (int i = 0; i < children.Length; i++)
            {
                Transform tr = children[i];
                if (tr == null || tr.gameObject == root || !tr.gameObject.activeInHierarchy) continue;
                int score = PopupSkipPolicy.RankCloseButtonName(tr.gameObject.name);
                if (score <= 0 && tr.parent != null && tr.parent.gameObject != root)
                {
                    score = PopupSkipPolicy.RankCloseButtonName(tr.parent.gameObject.name);
                }
                if (score <= 0) continue;

                Button uguiBtn = tr.GetComponent<Button>();
                if (uguiBtn != null && uguiBtn.isActiveAndEnabled && uguiBtn.interactable)
                {
                    if (score > bestBtnScore)
                    {
                        bestBtnScore = score;
                        bestBtn = uguiBtn;
                    }
                    continue;
                }

                if (score > bestGenericScore && HasClickableComponent(tr.gameObject))
                {
                    bestGenericScore = score;
                    bestGenericGo = tr.gameObject;
                }
            }

            if (bestBtn != null)
            {
                bestBtn.onClick?.Invoke();
                return true;
            }
            if (bestGenericGo != null)
            {
                return TryInvokeGenericClick(bestGenericGo);
            }
            return false;
        }

        private static bool HasClickableComponent(GameObject go)
        {
            if (go == null) return false;
            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                Component c = comps[i];
                if (c == null) continue;
                if (c is IPointerClickHandler) return true;
                string tn = c.GetType().Name;
                if (tn.IndexOf("Button", StringComparison.OrdinalIgnoreCase) >= 0
                    || tn.IndexOf("DisplayObjectInfo", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryInvokeGenericClick(GameObject go)
        {
            if (go == null) return false;
            try
            {
                Component[] comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    Component c = comps[i];
                    if (c == null) continue;
                    Type ct = c.GetType();
                    if (ct.Name.IndexOf("Button", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo onClickProp = ct.GetProperty("onClick", AnyInst);
                        object ev = onClickProp?.GetValue(c, null);
                        MethodInfo invokeMi = ev?.GetType().GetMethod("Invoke", Type.EmptyTypes);
                        if (invokeMi != null)
                        {
                            invokeMi.Invoke(ev, null);
                            return true;
                        }
                    }
                }
            }
            catch { }

            try
            {
                if (EventSystem.current != null)
                {
                    var ped = new PointerEventData(EventSystem.current)
                    {
                        button = PointerEventData.InputButton.Left
                    };
                    if (ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerClickHandler))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        // ============================================================
        // Stage 2: Safe Auto-Click Start Game on LoginPanel
        // ============================================================

        private void TickAutoStartStage(float now)
        {
            if (!_options.AutoClickStart)
            {
                AdvanceAfterAutoStart("autostart-disabled");
                return;
            }

            float stageStart = _autoStartStageAt >= 0f ? _autoStartStageAt : _startedAt;
            if (now - stageStart >= AutoStartTimeoutSeconds)
            {
                // IMPORTANT: Timeout on AutoStart NEVER kills Stage 3 (HomePopups)!
                // Player may still manually log in later and enter Home.
                AdvanceAfterAutoStart("autostart-timeout-keep-home-guard");
                return;
            }

            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
            if (uiMgr == null) return;

            IBasePanel cur = uiMgr.currentPanel;
            if (cur != null && !(cur is LoginPanel))
            {
                int pv = GetPanelTypeInt(cur);
                string pname = cur.GetType().Name;
                if (PopupSkipPolicy.ShouldFastForwardToHomePopups(pv, pname, _options))
                {
                    AdvanceAfterAutoStart("left-login-to-" + pname);
                    if (_stage == PopupSkipStage.HomePopups) TickHomePopupsStage(now);
                }
                else if (PopupSkipPolicy.IsUserNavigationPanel(pv))
                {
                    Transition(PopupSkipStage.Done, "left-login-to-user-panel-" + pname);
                }
                return;
            }

            LoginPanel loginPanel = cur as LoginPanel;
            ILoginComponent loginComp = loginPanel?.ILoginComponent;
            if (loginComp == null) return;

            // Double-check if NoticeWindow re-opened late before clicking Start
            if (_options.SkipNotice)
            {
                GameObject lateNotice = GameObject.Find("UGUIRoot(Clone)/Canvas/NoticeWindow");
                if (lateNotice != null && lateNotice.activeInHierarchy)
                {
                    if (now - _lastNoticeClickAt >= 0.45f && TryInvokeUguiCloseButton(lateNotice))
                    {
                        _lastNoticeClickAt = now;
                        _skippedNoticeCount++;
                        _stateRevision++;
                        Log("[PopupSkip] 关闭延迟出现的登录公告窗");
                    }
                    return;
                }
            }

            bool rootTouchable = GRoot.inst != null && GRoot.inst.touchable;
            bool hasBlockingModal = HasAnyBlockingLoginModal(uiMgr);
            bool isCn = loginComp is UILogin_Com_Interaction_CN;
            GButton startBtn = ResolveStartButton(loginComp);
            bool startBtnReady = startBtn != null && !startBtn.isDisposed && startBtn.visible && startBtn.touchable && !startBtn.grayed;

            bool hasSid = !isCn || HasBnSdkSid();
            if (hasSid)
            {
                if (_sdkReadyAt < 0f) _sdkReadyAt = now;
            }
            else
            {
                _sdkReadyAt = -1f;
            }

            float elapsedSinceSdk = _sdkReadyAt >= 0f ? (now - _sdkReadyAt) : 0f;
            float elapsedSinceAttempt = now - _lastAutoStartAt;

            if (PopupSkipPolicy.ShouldTriggerAutoStart(
                _stage,
                _options,
                rootTouchable,
                hasBlockingModal,
                startBtnReady,
                isCn,
                hasSid,
                elapsedSinceSdk,
                _autoStartAttempts,
                elapsedSinceAttempt))
            {
                _autoStartAttempts++;
                _lastAutoStartAt = now;
                _didAutoStart = true;
                _stateRevision++;
                Log("[PopupSkip] SDK 与登录按钮已就绪，自动点击「开始游戏」 (attempt=" + _autoStartAttempts + ")");
                startBtn.onClick.Call();
            }
        }

        private static GButton ResolveStartButton(ILoginComponent comp)
        {
            if (comp is UILogin_Com_Interaction_CN cn) return cn.btn_StartGame;
            if (comp is UILogin_Com_Interaction intl) return intl.btn_StartGame;
            try
            {
                FieldInfo f = comp.GetType().GetField("btn_StartGame", AnyInst);
                return f?.GetValue(comp) as GButton;
            }
            catch
            {
                return null;
            }
        }

        private static bool HasBnSdkSid()
        {
            try
            {
                if (_bnSdkType == null)
                {
                    // BnSdkManager is defined directly inside AstralParty.Runtime (same assembly as HomeLogic).
                    _bnSdkType = typeof(HomeLogic).Assembly.GetType("BnSdkManager", false, false);
                    if (_bnSdkType == null)
                    {
                        Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                        for (int i = 0; i < asms.Length; i++)
                        {
                            try { _bnSdkType = asms[i].GetType("BnSdkManager", false, false); } catch { }
                            if (_bnSdkType != null) break;
                        }
                    }
                    if (_bnSdkType != null)
                    {
                        _bnSdkInstanceProp = _bnSdkType.GetProperty("Instance", AnyStatic);
                        _bnSdkSidProp = _bnSdkType.GetProperty("Sid", AnyInst);
                        _bnSdkSidField = _bnSdkType.GetField("Sid", AnyInst);
                    }
                }
                if (_bnSdkInstanceProp == null) return false;
                object inst = _bnSdkInstanceProp.GetValue(null, null);
                if (inst == null) return false;
                if (inst is UnityEngine.Object uo && uo == null) return false;
                string sid = _bnSdkSidProp != null
                    ? _bnSdkSidProp.GetValue(inst, null) as string
                    : _bnSdkSidField?.GetValue(inst) as string;
                return !string.IsNullOrEmpty(sid);
            }
            catch
            {
                return false;
            }
        }

        private static bool HasAnyBlockingLoginModal(UIManager uiMgr)
        {
            if (uiMgr == null) return false;
            try
            {
                if (uiMgr.existMessageBox) return true;
            }
            catch { }

            try
            {
                var windows = FieldUiPropUpWindows?.GetValue(uiMgr) as IEnumerable;
                if (windows == null) return false;
                foreach (object item in windows)
                {
                    if (item is BaseWindow w && !w.isDisposed && w.isShowing && w.contentPane != null)
                    {
                        if (PopupSkipPolicy.IsBlockingLoginModal(w.GetType().Name))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        // ============================================================
        // Stage 3: Universal First-Entry Lobby Popup Pruning & Closing
        // ============================================================

        private void TryPruneHomeMessages()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                HomeLogic home = SimpleSingletonProvider<GameLogicManager>.inst?.home;
                if (home == null || FieldHomeMessages == null || FieldHomeMessageIndex == null) return;
                IList list = FieldHomeMessages.GetValue(home) as IList;
                if (list == null) return;

                // Fast path: already pruned this exact HomeLogic instance and no new messages were appended.
                if (ReferenceEquals(_prunedHomeInstance, home) && list.Count == _lastHomeMessageCount)
                {
                    return;
                }

                int msgIdx = FieldHomeMessageIndex.GetValue(home) is int idx ? idx : 0;
                if (msgIdx < 0) msgIdx = 0;

                int removed = 0;
                for (int i = list.Count - 1; i >= msgIdx; i--)
                {
                    object item = list[i];
                    if (item == null) continue;
                    string typeName = item.GetType().Name;
                    if (PopupSkipPolicy.ShouldSkipHomeMessageType(typeName, _options))
                    {
                        list.RemoveAt(i);
                        removed++;
                    }
                }

                _prunedHomeInstance = home;
                _lastHomeMessageCount = list.Count;
                if (removed > 0)
                {
                    _skippedHomeMessageCount += removed;
                    _stateRevision++;
                    Log($"[PopupSkip] 已预先移除 {removed} 个 HomeLogic.homeMessages 弹窗队列项（剩余 {list.Count}，msgIdx={msgIdx}）");
                }
            }
            catch { }
        }

        private void TickHomePopupsStage(float now)
        {
            if (!_options.SkipCollabPopups && !_options.SkipPromoAndGift)
            {
                Transition(PopupSkipStage.Done, "home-skip-disabled");
                return;
            }

            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
            IBasePanel cur = uiMgr?.currentPanel;
            if (cur == null) return;

            int panelTypeVal = GetPanelTypeInt(cur);
            string panelName = cur.GetType().Name;

            // Keep pruning any newly added HomeMessages (e.g. NewYearSignIn via HomeLogic.AddMessage)
            TryPruneHomeMessages();

            // Record first entry into HomePanel (or direct promo panel right after HomePanel.Show)
            if (panelTypeVal == PopupSkipPolicy.PanelTypeHome)
            {
                if (_homeEnteredAt < 0f)
                {
                    _homeEnteredAt = now;
                    Log("[PopupSkip] 已进入 HomePanel，开启 15s 首进弹窗清理窗口");
                }
            }
            else if (_homeEnteredAt >= 0f && PopupSkipPolicy.IsUserNavigationPanel(panelTypeVal))
            {
                Transition(PopupSkipStage.Done, "user-navigated-" + panelName);
                return;
            }
            else if (_homeEnteredAt < 0f && PopupSkipPolicy.ShouldDismissLobbyPanel(panelTypeVal, panelName, _options))
            {
                _homeEnteredAt = now;
                Log($"[PopupSkip] 首进直接检测到推广面板 {panelName} (type={panelTypeVal})，开启清理窗口");
            }

            if (_homeEnteredAt < 0f)
            {
                // Still on Login screen (e.g., AutoStart disabled or timed out) -> wait patiently for Home!
                return;
            }

            // 1. Close active lobby promo panel (e.g., MGWTStorePanel = 62, ProductRecommendationPanel = 25)
            if (now - _lastHomeDismissAt >= DismissCooldownSeconds
                && PopupSkipPolicy.ShouldDismissLobbyPanel(panelTypeVal, panelName, _options))
            {
                if (TryDismissPanel(uiMgr, cur))
                {
                    _lastHomeDismissAt = now;
                    _closedLobbyPopupCount++;
                    _stateRevision++;
                    Log($"[PopupSkip] 已关闭首进推广面板：{panelName} (type={panelTypeVal})");
                    return;
                }
            }

            // 2. Close active lobby collab/promo windows (NEVER protected windows!)
            if (now - _lastHomeDismissAt >= DismissCooldownSeconds && TryDismissTopLobbyWindow(uiMgr))
            {
                _lastHomeDismissAt = now;
                _closedLobbyPopupCount++;
                _stateRevision++;
                return;
            }

            // 3. Fallback: if MGWTStorePanel is mounted on GRoot while currentPanel is stale
            if (_options.SkipCollabPopups && now - _lastHomeDismissAt >= DismissCooldownSeconds && TryDismissGRootCollabPanel())
            {
                _lastHomeDismissAt = now;
                _closedLobbyPopupCount++;
                _stateRevision++;
                Log("[PopupSkip] 已通过 GRoot 兜底关闭联动面板 (MGWTStorePanel)");
                return;
            }

            if (now - _homeEnteredAt >= HomePopupWindowSeconds)
            {
                Transition(PopupSkipStage.Done, "home-window-complete");
            }
        }

        private static bool TryDismissPanel(UIManager uiMgr, IBasePanel panel)
        {
            if (panel == null) return false;
            try
            {
                Type t = panel.GetType();
                // For MGWTStorePanel: if page.selectedIndex == 1 (goods sub-page), reset to 0 so OnReturn exits cleanly.
                if (string.Equals(t.Name, "MGWTStorePanel", StringComparison.Ordinal))
                {
                    object uiObj = t.GetProperty("UIObject", AnyInst)?.GetValue(panel, null)
                        ?? t.GetProperty("ui", AnyInst)?.GetValue(panel, null);
                    if (uiObj != null)
                    {
                        Controller pageCtrl = uiObj.GetType().GetField("page", AnyInst)?.GetValue(uiObj) as Controller;
                        if (pageCtrl != null && pageCtrl.selectedIndex != 0)
                        {
                            pageCtrl.selectedIndex = 0;
                        }
                        GButton closeBtn = uiObj.GetType().GetField("btn_Close", AnyInst)?.GetValue(uiObj) as GButton;
                        if (closeBtn != null && !closeBtn.isDisposed && closeBtn.visible && closeBtn.touchable)
                        {
                            closeBtn.onClick.Call();
                            return true;
                        }
                    }
                }

                foreach (string methodName in new[] { "OnReturn", "ReturnPanel", "OnReturnPanel" })
                {
                    MethodInfo m = t.GetMethod(methodName, AnyInst, null, Type.EmptyTypes, null);
                    if (m != null)
                    {
                        m.Invoke(panel, null);
                        return true;
                    }
                }
            }
            catch { }

            try
            {
                uiMgr?.ReturnToLastPanel(panel, Array.Empty<object>());
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryDismissGRootCollabPanel()
        {
            try
            {
                GRoot root = GRoot.inst;
                if (root == null || root.isDisposed) return false;
                GComponent comp = root.GetChild("MGWTStorePanel") as GComponent;
                if (comp == null || comp.isDisposed || !comp.visible) return false;
                GObject closeObj = comp.GetChild("btn_Close");
                if (closeObj != null && !closeObj.isDisposed && closeObj.visible && closeObj.touchable)
                {
                    closeObj.onClick.Call();
                    return true;
                }
            }
            catch { }
            return false;
        }

        private bool TryDismissTopLobbyWindow(UIManager uiMgr)
        {
            if (uiMgr == null) return false;
            try
            {
                var windows = FieldUiPropUpWindows?.GetValue(uiMgr) as IEnumerable;
                if (windows == null) return false;
                foreach (object item in windows)
                {
                    if (!(item is BaseWindow w) || w.isDisposed || !w.isShowing || w.contentPane == null) continue;
                    string typeName = w.GetType().Name;
                    if (!PopupSkipPolicy.ShouldDismissLobbyWindow(typeName, _options)) continue;
                    if (TryCloseBaseWindow(w))
                    {
                        Log("[PopupSkip] 已关闭首进弹窗：" + typeName);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryCloseBaseWindow(BaseWindow window)
        {
            if (window == null || window.isDisposed) return false;
            try
            {
                Type t = window.GetType();
                foreach (string methodName in new[] { "OnReturn", "ClosePopup" })
                {
                    MethodInfo m = t.GetMethod(methodName, AnyInst, null, Type.EmptyTypes, null);
                    if (m != null)
                    {
                        m.Invoke(window, null);
                        return true;
                    }
                }
            }
            catch { }

            try
            {
                if (window.TryHide()) return true;
                window.Hide();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetCurrentPanelInfo(out int panelTypeVal, out string panelName)
        {
            panelTypeVal = 0;
            panelName = "";
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
                IBasePanel cur = SimpleSingletonProvider<UIManager>.inst?.currentPanel;
                if (cur == null) return false;
                panelTypeVal = GetPanelTypeInt(cur);
                panelName = cur.GetType().Name;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int GetPanelTypeInt(IBasePanel panel)
        {
            try
            {
                return panel?.config != null ? (int)panel.config.PanelType : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static void Log(string message)
        {
            try { XingShuRuntimeHost.LogLifecycle(message); } catch { }
        }
    }
}
