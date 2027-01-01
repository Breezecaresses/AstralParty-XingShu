using System;
using UI;
using UnityEngine;
using UnityEngine.UI;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Interactive UGUI modal prompt for Android in-game core self-hot-updates.
    /// Automatically appears once per newly published runtime version after the player
    /// enters the lobby (never during a match or splash screen), shows live download progress,
    /// and guides a one-tap restart once the verified bundle has been swapped.
    /// Compiled safely across all targets; active only under <c>XINGSHU_ANDROID_PREVIEW</c>.
    /// </summary>
    public sealed class AndroidCoreUpdatePrompt : MonoBehaviour
    {
#if XINGSHU_ANDROID_PREVIEW
        private const string PrefDismissedVersion = "XINGSHU_ANDROID_CORE_PROMPT_DISMISSED_VER";
        private const float LobbySettleDelaySeconds = 1.2f;
        private const float CardWidth = 760f;

        private static AndroidCoreUpdatePrompt _instance;
        private static bool _autoShownThisSession;
        private static string _pendingAutoVersion = string.Empty;
        private static float _lobbyVisibleSince = -1f;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private GraphicRaycaster _raycaster;
        private CanvasGroup _group;
        private RectTransform _cardRt;
        private bool _visible;
        private bool _isManualOpen;
        private int _lastRevision = -1;
        private float _lastProgressRefresh;
        private int _lastScreenWidth;
        private int _lastScreenHeight;
        private Rect _lastSafeArea;

        private Text _badgeText;
        private Text _titleText;
        private Text _versionText;
        private Text _subtitleText;
        private Text _statusText;
        private GameObject _progressTrackObj;
        private RectTransform _progressFillRt;
        private Text _progressPctText;

        private Button _primaryBtn;
        private Image _primaryBtnImg;
        private Text _primaryBtnText;
        private Button _secondaryBtn;
        private Text _secondaryBtnText;
        private Button _openEngineBtn;

        private static readonly Color BackdropColor = new Color(0.04f, 0.03f, 0.08f, 0.66f);
        private static readonly Color CardBgColor = new Color(0.12f, 0.105f, 0.17f, 0.985f);
        private static readonly Color CardBorderColor = new Color(0.28f, 0.24f, 0.39f, 1f);
        private static readonly Color InsetBgColor = new Color(0.165f, 0.145f, 0.23f, 1f);
        private static readonly Color TextPrimaryColor = new Color(0.955f, 0.945f, 0.98f, 1f);
        private static readonly Color TextSecondaryColor = new Color(0.74f, 0.71f, 0.82f, 1f);
        private static readonly Color YellowAccent = new Color(1.00f, 0.784f, 0.239f, 1f);
        private static readonly Color OnYellowText = new Color(0.12f, 0.10f, 0.17f, 1f);
        private static readonly Color PinkAccent = new Color(0.847f, 0.122f, 0.408f, 1f);
        private static readonly Color SoftPinkText = new Color(1.00f, 0.54f, 0.71f, 1f);
        private static readonly Color SuccessGreen = new Color(0.235f, 0.902f, 0.620f, 1f);
        private static readonly Color SecondaryBtnBg = new Color(0.20f, 0.175f, 0.28f, 1f);
        private static readonly Color SecondaryBtnBorder = new Color(0.34f, 0.30f, 0.46f, 1f);
#endif

        public static bool IsShowing
        {
            get
            {
#if XINGSHU_ANDROID_PREVIEW
                return _instance != null && _instance._visible;
#else
                return false;
#endif
            }
        }

        public static void NotifyUpdateAvailable(AndroidCoreManifest manifest)
        {
#if XINGSHU_ANDROID_PREVIEW
            if (manifest == null || string.IsNullOrEmpty(manifest.RuntimeVersion)) return;
            _pendingAutoVersion = manifest.RuntimeVersion;
            if (_instance != null && _instance._visible)
            {
                _instance.SyncUi(force: true);
            }
#endif
        }

        public static void NotifyStateUpdated()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (_instance != null && _instance._visible)
            {
                _instance.SyncUi(force: true);
            }
#endif
        }

        public static void OpenManual()
        {
#if XINGSHU_ANDROID_PREVIEW
            EnsureInstance();
            if (_instance == null) return;
            _instance._isManualOpen = true;
            _instance.SetVisible(true);
            _instance.SyncUi(force: true);
#endif
        }

        public static void NotifyCommitCompleted()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (_instance != null && _instance._visible)
            {
                _instance.SyncUi(force: true);
                return;
            }
            if (!BattleStatsOverlay.IsInMatch)
            {
                OpenManual();
            }
#endif
        }

        public static void Close()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (_instance != null)
            {
                _instance.SetVisible(false);
            }
#endif
        }

        public static void Tick()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (_instance != null && _instance._visible)
            {
                _instance.TickVisible();
                return;
            }

            if (_autoShownThisSession || string.IsNullOrEmpty(_pendingAutoVersion)) return;
            if (!AndroidCoreHotUpdater.HasUpdateAvailable || AndroidCoreHotUpdater.LatestManifest == null) return;
            if (!string.Equals(AndroidCoreHotUpdater.LatestManifest.RuntimeVersion, _pendingAutoVersion, StringComparison.OrdinalIgnoreCase))
            {
                _pendingAutoVersion = AndroidCoreHotUpdater.LatestManifest.RuntimeVersion;
            }

            string dismissed = PlayerPrefs.GetString(PrefDismissedVersion, string.Empty);
            if (string.Equals(dismissed, _pendingAutoVersion, StringComparison.OrdinalIgnoreCase))
            {
                _autoShownThisSession = true;
                return;
            }

            if (BattleStatsOverlay.IsInMatch || XingShuUICenter.IsOpen || !IsLobbyPanelActive())
            {
                _lobbyVisibleSince = -1f;
                return;
            }

            if (_lobbyVisibleSince < 0f)
            {
                _lobbyVisibleSince = Time.unscaledTime;
                return;
            }

            if (Time.unscaledTime - _lobbyVisibleSince < LobbySettleDelaySeconds) return;

            _autoShownThisSession = true;
            EnsureInstance();
            if (_instance != null)
            {
                _instance._isManualOpen = false;
                _instance.SetVisible(true);
                _instance.SyncUi(force: true);
            }
#endif
        }

        internal static bool IsLobbyPanelActive()
        {
            try
            {
                UIManager mgr = UIManager.inst;
                if (mgr == null) return false;
                if (mgr.currentPanel is HomePanel home)
                {
                    return home.IsOpen() && home.UIObject != null && !home.UIObject.isDisposed && home.UIObject.visible && home.UIObject.onStage;
                }
            }
            catch
            {
            }
            return false;
        }

#if XINGSHU_ANDROID_PREVIEW
        private static void EnsureInstance()
        {
            if (_instance != null) return;
            GameObject host = new GameObject("XINGSHU_AndroidCoreUpdatePrompt");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<AndroidCoreUpdatePrompt>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            BuildUi();
            XingShuOverlayInput.Register(this, () => _visible, () => new Rect(0f, 0f, Screen.width, Screen.height));
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void BuildUi()
        {
            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;
            _lastSafeArea = XingShuMobileUIHelper.SafeScreenRect;

            GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32500;
            _canvas.pixelPerfect = false;

            _scaler = canvasGo.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1920f, 1080f);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 1f;

            _raycaster = canvasGo.AddComponent<GraphicRaycaster>();
            _group = canvasGo.AddComponent<CanvasGroup>();

            // Fullscreen backdrop (blocks touches from reaching the lobby)
            GameObject backdropGo = XingShuUIFactory.CreateUIObject("Backdrop", canvasGo);
            Image backdropImg = backdropGo.AddComponent<Image>();
            backdropImg.sprite = XingShuUIAssetService.WhiteSprite;
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = true;
            RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero;
            backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero;
            backdropRt.offsetMax = Vector2.zero;

            // Centered modal card
            GameObject cardGo = XingShuUIFactory.CreateUIObject("Card", canvasGo);
            Image cardImg = cardGo.AddComponent<Image>();
            cardImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(22, CardBgColor, CardBorderColor, 2.0f);
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Color.white;
            cardImg.raycastTarget = true;
            _cardRt = cardGo.GetComponent<RectTransform>();
            _cardRt.anchorMin = _cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRt.pivot = new Vector2(0.5f, 0.5f);
            _cardRt.anchoredPosition = Vector2.zero;
            _cardRt.sizeDelta = new Vector2(CardWidth, 438f);

            // Top cream-yellow accent strip
            GameObject accentStrip = XingShuUIFactory.CreateUIObject("TopAccent", cardGo);
            Image accentImg = accentStrip.AddComponent<Image>();
            accentImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(4, YellowAccent, Color.clear, 0f);
            accentImg.type = Image.Type.Sliced;
            accentImg.color = Color.white;
            accentImg.raycastTarget = false;
            RectTransform accentRt = accentStrip.GetComponent<RectTransform>();
            accentRt.anchorMin = new Vector2(0f, 1f);
            accentRt.anchorMax = new Vector2(1f, 1f);
            accentRt.pivot = new Vector2(0.5f, 1f);
            accentRt.anchoredPosition = new Vector2(0f, -14f);
            accentRt.sizeDelta = new Vector2(-64f, 5f);

            // Badge chip (top-left)
            GameObject badgeGo = XingShuUIFactory.CreateUIObject("Badge", cardGo);
            Image badgeImg = badgeGo.AddComponent<Image>();
            badgeImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(8, PinkAccent, Color.clear, 0f);
            badgeImg.type = Image.Type.Sliced;
            badgeImg.color = Color.white;
            badgeImg.raycastTarget = false;
            RectTransform badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(0f, 1f);
            badgeRt.pivot = new Vector2(0f, 1f);
            badgeRt.anchoredPosition = new Vector2(32f, -34f);
            badgeRt.sizeDelta = new Vector2(124f, 32f);
            _badgeText = XingShuUIFactory.CreateText(badgeGo, "Label", "发现新核心", 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            StretchFill(_badgeText.rectTransform);

            // Version pill (top-right)
            GameObject verGo = XingShuUIFactory.CreateUIObject("VersionPill", cardGo);
            Image verImg = verGo.AddComponent<Image>();
            verImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(8, InsetBgColor, CardBorderColor, 1.5f);
            verImg.type = Image.Type.Sliced;
            verImg.color = Color.white;
            verImg.raycastTarget = false;
            RectTransform verRt = verGo.GetComponent<RectTransform>();
            verRt.anchorMin = verRt.anchorMax = new Vector2(1f, 1f);
            verRt.pivot = new Vector2(1f, 1f);
            verRt.anchoredPosition = new Vector2(-32f, -34f);
            verRt.sizeDelta = new Vector2(210f, 32f);
            _versionText = XingShuUIFactory.CreateText(verGo, "Label", "p9.00 → p9.02", 16, YellowAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StretchFill(_versionText.rectTransform);

            // Title
            _titleText = XingShuUIFactory.CreateText(cardGo, "Title", "星枢安卓核心发现新版本", 30, TextPrimaryColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            PlaceTopStretch(_titleText.rectTransform, 32f, 32f, 78f, 44f);

            // Subtitle
            _subtitleText = XingShuUIFactory.CreateText(
                cardGo, "Subtitle",
                "免打开星枢启动器 · 免重开 Shizuku 或无线调试 · 校验 SHA-256 并在替换前自动备份回滚。",
                18, TextSecondaryColor, TextAnchor.UpperLeft, FontStyle.Normal, HorizontalWrapMode.Wrap, VerticalWrapMode.Overflow);
            PlaceTopStretch(_subtitleText.rectTransform, 32f, 32f, 130f, 54f);

            // Inset status & progress container
            GameObject statusBox = XingShuUIFactory.CreateUIObject("StatusBox", cardGo);
            Image statusBoxImg = statusBox.AddComponent<Image>();
            statusBoxImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(14, InsetBgColor, CardBorderColor, 1.5f);
            statusBoxImg.type = Image.Type.Sliced;
            statusBoxImg.color = Color.white;
            statusBoxImg.raycastTarget = false;
            PlaceTopStretch(statusBox.GetComponent<RectTransform>(), 32f, 32f, 194f, 120f);

            _statusText = XingShuUIFactory.CreateText(
                statusBox, "StatusText", "", 18, TextPrimaryColor, TextAnchor.UpperLeft, FontStyle.Bold, HorizontalWrapMode.Wrap, VerticalWrapMode.Overflow);
            PlaceTopStretch(_statusText.rectTransform, 20f, 20f, 16f, 56f);

            // Progress bar track
            _progressTrackObj = XingShuUIFactory.CreateUIObject("ProgressTrack", statusBox);
            Image trackImg = _progressTrackObj.AddComponent<Image>();
            trackImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(6, new Color(0.24f, 0.21f, 0.33f, 1f), Color.clear, 0f);
            trackImg.type = Image.Type.Sliced;
            trackImg.color = Color.white;
            trackImg.raycastTarget = false;
            RectTransform trackRt = _progressTrackObj.GetComponent<RectTransform>();
            trackRt.anchorMin = new Vector2(0f, 0f);
            trackRt.anchorMax = new Vector2(1f, 0f);
            trackRt.pivot = new Vector2(0.5f, 0f);
            trackRt.offsetMin = new Vector2(20f, 18f);
            trackRt.offsetMax = new Vector2(-92f, 32f);

            GameObject fillGo = XingShuUIFactory.CreateUIObject("ProgressFill", _progressTrackObj);
            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(6, YellowAccent, Color.clear, 0f);
            fillImg.type = Image.Type.Sliced;
            fillImg.color = Color.white;
            fillImg.raycastTarget = false;
            _progressFillRt = fillGo.GetComponent<RectTransform>();
            _progressFillRt.anchorMin = new Vector2(0f, 0f);
            _progressFillRt.anchorMax = new Vector2(0f, 1f);
            _progressFillRt.offsetMin = Vector2.zero;
            _progressFillRt.offsetMax = Vector2.zero;

            _progressPctText = XingShuUIFactory.CreateText(_progressTrackObj, "Pct", "0%", 16, YellowAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            RectTransform pctRt = _progressPctText.rectTransform;
            pctRt.anchorMin = new Vector2(1f, 0.5f);
            pctRt.anchorMax = new Vector2(1f, 0.5f);
            pctRt.pivot = new Vector2(0f, 0.5f);
            pctRt.anchoredPosition = new Vector2(10f, 0f);
            pctRt.sizeDelta = new Vector2(64f, 26f);

            // Button row (bottom)
            GameObject btnRow = XingShuUIFactory.CreateUIObject("Buttons", cardGo);
            RectTransform btnRowRt = btnRow.GetComponent<RectTransform>();
            btnRowRt.anchorMin = new Vector2(0f, 0f);
            btnRowRt.anchorMax = new Vector2(1f, 0f);
            btnRowRt.pivot = new Vector2(0.5f, 0f);
            btnRowRt.offsetMin = new Vector2(32f, 28f);
            btnRowRt.offsetMax = new Vector2(-32f, 88f);

            // Left text link button: open Plugin & Engine page
            _openEngineBtn = CreateFlatButton(btnRow, "OpenEngineBtn", "插件与引擎", SecondaryBtnBg, SecondaryBtnBorder, TextSecondaryColor, 18, OnOpenEngineClicked, out _, out _);
            RectTransform openEngRt = _openEngineBtn.GetComponent<RectTransform>();
            openEngRt.anchorMin = new Vector2(0f, 0f);
            openEngRt.anchorMax = new Vector2(0f, 1f);
            openEngRt.pivot = new Vector2(0f, 0.5f);
            openEngRt.anchoredPosition = Vector2.zero;
            openEngRt.sizeDelta = new Vector2(154f, 0f);

            // Secondary button (middle-right)
            _secondaryBtn = CreateFlatButton(btnRow, "SecondaryBtn", "稍后再说", SecondaryBtnBg, SecondaryBtnBorder, TextPrimaryColor, 19, OnSecondaryClicked, out _, out _secondaryBtnText);
            RectTransform secRt = _secondaryBtn.GetComponent<RectTransform>();
            secRt.anchorMin = new Vector2(1f, 0f);
            secRt.anchorMax = new Vector2(1f, 1f);
            secRt.pivot = new Vector2(1f, 0.5f);
            secRt.anchoredPosition = new Vector2(-282f, 0f);
            secRt.sizeDelta = new Vector2(174f, 0f);

            // Primary CTA button (rightmost)
            _primaryBtn = CreateFlatButton(btnRow, "PrimaryBtn", "立即局内热更新", YellowAccent, Color.clear, OnYellowText, 21, OnPrimaryClicked, out _primaryBtnImg, out _primaryBtnText);
            RectTransform priRt = _primaryBtn.GetComponent<RectTransform>();
            priRt.anchorMin = new Vector2(1f, 0f);
            priRt.anchorMax = new Vector2(1f, 1f);
            priRt.pivot = new Vector2(1f, 0.5f);
            priRt.anchoredPosition = Vector2.zero;
            priRt.sizeDelta = new Vector2(266f, 0f);

            FitCardToSafeArea();
        }

        private void FitCardToSafeArea()
        {
            if (_cardRt == null || Screen.height <= 0) return;
            float logicalW = Screen.width * 1080f / Screen.height;
            Rect safe = XingShuMobileUIHelper.SafeScreenRect;
            float safeW = safe.width > 0f ? safe.width * 1080f / Screen.height : logicalW;
            float maxCardW = Mathf.Clamp(safeW - 80f, 540f, CardWidth);
            _cardRt.sizeDelta = new Vector2(maxCardW, _cardRt.sizeDelta.y);
            float safeCenterX = ((safe.xMin + safe.xMax) * 0.5f - Screen.width * 0.5f) * (1080f / Screen.height);
            _cardRt.anchoredPosition = new Vector2(safeCenterX, 0f);
        }

        private void SetVisible(bool show)
        {
            _visible = show;
            if (show)
            {
                XingShuCentralInputManager.EnsureEventSystemAvailable("XingShu.AndroidCoreUpdatePrompt");
                FitCardToSafeArea();
            }
            if (_canvas != null) _canvas.enabled = show;
            if (_raycaster != null) _raycaster.enabled = show;
            if (_group != null)
            {
                _group.alpha = show ? 1f : 0f;
                _group.interactable = show;
                _group.blocksRaycasts = show;
            }
        }

        private void TickVisible()
        {
            if (_lastScreenWidth != Screen.width || _lastScreenHeight != Screen.height
                || _lastSafeArea != XingShuMobileUIHelper.SafeScreenRect)
            {
                _lastScreenWidth = Screen.width;
                _lastScreenHeight = Screen.height;
                _lastSafeArea = XingShuMobileUIHelper.SafeScreenRect;
                FitCardToSafeArea();
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnSecondaryClicked();
                return;
            }

            bool revChanged = _lastRevision != AndroidCoreHotUpdater.Revision;
            bool downloadingTick = AndroidCoreHotUpdater.IsDownloading && (Time.unscaledTime - _lastProgressRefresh >= 0.08f);
            if (revChanged || downloadingTick)
            {
                _lastProgressRefresh = Time.unscaledTime;
                SyncUi(force: revChanged);
            }
        }

        private void SyncUi(bool force)
        {
            if (!force && !AndroidCoreHotUpdater.IsDownloading && _lastRevision == AndroidCoreHotUpdater.Revision) return;
            _lastRevision = AndroidCoreHotUpdater.Revision;

            AndroidCoreManifest manifest = AndroidCoreHotUpdater.LatestManifest;
            string localShort = AndroidCoreHotUpdaterCore.ShortVersionLabel(XingShuRuntimeHost.RuntimeVersion);
            string remoteShort = manifest != null ? AndroidCoreHotUpdaterCore.ShortVersionLabel(manifest.RuntimeVersion) : "检测中";
            _versionText.text = string.IsNullOrEmpty(remoteShort) ? localShort : $"{localShort} → {remoteShort}";

            if (AndroidCoreHotUpdater.IsDownloading)
            {
                float progress = Mathf.Clamp01(AndroidCoreHotUpdater.DownloadProgress);
                int pct = Mathf.RoundToInt(progress * 100f);
                _badgeText.text = "正在热更新";
                _titleText.text = $"正在下载安卓核心 {remoteShort}";
                _statusText.color = TextPrimaryColor;
                _statusText.text = $"{AndroidCoreHotUpdater.StatusMessage}\n请保持网络畅通，下载校验完成后会自动原子替换。";
                _progressTrackObj.SetActive(true);
                _progressFillRt.anchorMax = new Vector2(Mathf.Max(0.02f, progress), 1f);
                _progressPctText.text = pct + "%";

                _secondaryBtn.gameObject.SetActive(false);
                _primaryBtn.interactable = true;
                SetButtonStyle(_primaryBtnImg, _primaryBtnText, SecondaryBtnBg, TextPrimaryColor, "后台继续下载");
                return;
            }

            if (AndroidCoreHotUpdater.IsPendingRestart)
            {
                _badgeText.text = "热更已完成";
                _titleText.text = $"安卓核心 {remoteShort} 已就绪";
                _statusText.color = SuccessGreen;
                _statusText.text = "新核心文件已通过 SHA-256 双重校验并写入游戏目录。\n请完全退出并重新打开游戏，即可体验最新星枢功能。";
                _progressTrackObj.SetActive(true);
                _progressFillRt.anchorMax = new Vector2(1f, 1f);
                _progressPctText.text = "100%";

                _secondaryBtn.gameObject.SetActive(true);
                _secondaryBtnText.text = "稍后手动重启";
                _primaryBtn.interactable = true;
                SetButtonStyle(_primaryBtnImg, _primaryBtnText, SuccessGreen, OnYellowText, "退出游戏重启生效");
                return;
            }

            if (AndroidCoreHotUpdater.HasUpdateAvailable)
            {
                string sizeStr = manifest != null && manifest.CandidateSize > 0
                    ? $"{manifest.CandidateSize / (1024f * 1024f):0.0} MB"
                    : "约 10 MB";
                bool looksError = !string.IsNullOrEmpty(AndroidCoreHotUpdater.StatusMessage)
                    && (AndroidCoreHotUpdater.StatusMessage.Contains("失败") || AndroidCoreHotUpdater.StatusMessage.Contains("异常"));

                _badgeText.text = "发现新核心";
                _titleText.text = $"星枢安卓核心新版 {remoteShort}";
                _statusText.color = looksError ? SoftPinkText : TextPrimaryColor;
                _statusText.text = looksError
                    ? AndroidCoreHotUpdater.StatusMessage
                    : $"适配游戏 {manifest?.GameVersion ?? "3.3.0"}（res {manifest?.ResourceVersion ?? "-"}） · 载荷大小 {sizeStr}\n点击下方按钮即可直接在游戏内下载并安全替换核心。";
                _progressTrackObj.SetActive(false);

                _secondaryBtn.gameObject.SetActive(true);
                _secondaryBtnText.text = "稍后再说";
                _primaryBtn.interactable = !AndroidCoreHotUpdater.IsBusy;
                SetButtonStyle(_primaryBtnImg, _primaryBtnText, YellowAccent, OnYellowText, looksError ? "重试局内热更新" : "立即局内热更新");
                return;
            }

            // Fallback manual open state (UpToDate / Checking / Incompatible)
            _badgeText.text = AndroidCoreHotUpdater.IsBusy ? "检查中" : "核心状态";
            _titleText.text = AndroidCoreHotUpdater.State == AndroidCoreUpdateState.UpToDate
                ? $"当前已是最新核心 {localShort}"
                : "星枢安卓核心热更新";
            _statusText.color = AndroidCoreHotUpdater.State == AndroidCoreUpdateState.UpToDate ? SuccessGreen : TextPrimaryColor;
            _statusText.text = AndroidCoreHotUpdater.StatusMessage;
            _progressTrackObj.SetActive(false);

            _secondaryBtn.gameObject.SetActive(true);
            _secondaryBtnText.text = "关闭";
            _primaryBtn.interactable = !AndroidCoreHotUpdater.IsBusy;
            SetButtonStyle(_primaryBtnImg, _primaryBtnText, YellowAccent, OnYellowText, AndroidCoreHotUpdater.IsBusy ? "检查中…" : "重新检查更新");
        }

        private void OnPrimaryClicked()
        {
            if (AndroidCoreHotUpdater.IsDownloading)
            {
                SetVisible(false);
                AssistBallGUI.Instance?.ShowToast("安卓核心正在后台下载，完成后会自动提醒", 3.5f);
                return;
            }
            if (AndroidCoreHotUpdater.IsPendingRestart)
            {
                SetVisible(false);
                try { Application.Quit(); } catch { }
                return;
            }
            if (AndroidCoreHotUpdater.HasUpdateAvailable)
            {
                AndroidCoreHotUpdater.StartHotUpdate();
                SyncUi(force: true);
                return;
            }
            AndroidCoreHotUpdater.CheckNow(userInitiated: true);
            SyncUi(force: true);
        }

        private void OnSecondaryClicked()
        {
            if (!_isManualOpen && AndroidCoreHotUpdater.HasUpdateAvailable && AndroidCoreHotUpdater.LatestManifest != null)
            {
                try
                {
                    PlayerPrefs.SetString(PrefDismissedVersion, AndroidCoreHotUpdater.LatestManifest.RuntimeVersion);
                    PlayerPrefs.Save();
                }
                catch { }
            }
            SetVisible(false);
        }

        private void OnOpenEngineClicked()
        {
            SetVisible(false);
            XingShuUICenter.OpenFullPage(23);
        }

        private static Button CreateFlatButton(
            GameObject parent,
            string name,
            string label,
            Color bg,
            Color border,
            Color textColor,
            int fontSize,
            Action onClick,
            out Image img,
            out Text txt)
        {
            GameObject go = XingShuUIFactory.CreateUIObject(name, parent);
            img = go.AddComponent<Image>();
            img.sprite = XingShuGlassSkin.GetRoundedPanelSprite(12, bg, border, border.a > 0.01f ? 1.5f : 0f);
            img.type = Image.Type.Sliced;
            img.color = Color.white;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.05f, 1.05f, 1.05f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.88f, 1f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.65f, 0.55f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
            if (onClick != null) btn.onClick.AddListener(new UnityEngine.Events.UnityAction(onClick));

            txt = XingShuUIFactory.CreateText(go, "Label", label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            StretchFill(txt.rectTransform);
            return btn;
        }

        private static void SetButtonStyle(Image img, Text txt, Color bg, Color fg, string label)
        {
            if (img != null)
            {
                img.sprite = XingShuGlassSkin.GetRoundedPanelSprite(12, bg, Color.clear, 0f);
                img.type = Image.Type.Sliced;
                img.color = Color.white;
            }
            if (txt != null)
            {
                txt.color = fg;
                txt.text = label;
            }
        }

        private static void StretchFill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void PlaceTopStretch(RectTransform rt, float left, float right, float top, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2((left - right) * 0.5f, -top);
            rt.sizeDelta = new Vector2(-(left + right), height);
        }
#endif
    }
}
