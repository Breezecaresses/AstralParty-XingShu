using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Shared base class for the two independent floating windows:
    /// MatchShopPanel (商店购牌) and MatchChipPanel (筹码选择).
    /// </summary>
    internal abstract class MatchEconomyWindowBase : MonoBehaviour
    {
        protected const float PadX = 12f;
        protected static readonly Color ActiveEventBg = new Color(0.11f, 0.34f, 0.44f, 0.84f);
        protected static readonly Color CardBgEven = new Color(0.08f, 0.12f, 0.19f, 0.82f);
        protected static readonly Color CardBgOdd = new Color(0.06f, 0.10f, 0.16f, 0.72f);
        protected static readonly Color ScrollTrayBg = new Color(0.05f, 0.08f, 0.14f, 0.48f);

        protected GameObject _root;
        protected GameObject _body;
        protected GameObject _scrollContent;
        protected RectTransform _panelRt;
        protected RectTransform _headerRt;
        protected RectTransform _dragHandleRt;
        protected RectTransform _scrollRt;
        protected Image _background;
        protected Image _headerBg;
        protected Image _accentBar;
        protected Image _scrollBg;
        protected Text _titleText;
        protected Text _roundText;
        protected Text _footerText;
        protected Button _btnCollapse;
        protected Button _btnLock;
        protected Image _btnLockBg;
        protected Text _btnLockLabel;
        protected Button _btnSettings;
        protected Button _btnClose;

        private bool _skinInitialized;
        private bool _lastSkinGlass;
        private int _lastSkinRevision = -1;

        protected readonly Button[] _modeBtns = new Button[2];
        protected readonly Image[] _modeBgs = new Image[2];
        protected readonly Button[] _playerBtns = new Button[5];
        protected readonly Image[] _playerBgs = new Image[5];
        protected readonly Text[] _playerLabels = new Text[5];
        protected readonly long[] _playerIds = new long[5];

        private readonly List<GameObject> _rowPool = new List<GameObject>(24);
        private readonly List<Image> _rowBgs = new List<Image>(24);
        private readonly List<Text> _rowTexts = new List<Text>(24);

        protected bool _userVisible;
        protected bool _collapsed;
        protected int _modeIndex;
        protected long _filterPlayerId;
        protected float _posX;
        protected float _posY;
        protected float _bgAlpha = 0.80f;
        protected float _textAlpha = 0.96f;
        protected float _userScale = 1.0f;
        protected int _fontDelta;
        protected bool _locked;

        private bool _dragging;
        private int _dragPointerId;
        private int _lastLedgerVersion = -1;
        private int _lastRenderedMode = -1;
        private long _lastRenderedPlayer = -1;
        private float _nextLayoutTick;

        protected abstract string RootObjectName { get; }
        protected abstract int CanvasSortingOrder { get; }
        protected abstract string WindowTitle { get; }
        protected abstract string FooterHint { get; }
        protected abstract string Mode0Title { get; }
        protected abstract string Mode1Title { get; }
        protected abstract Color AccentColor { get; }
        protected abstract string VisibleConfigKey { get; }
        protected abstract bool VisibleDefault { get; }
        protected abstract string PosXConfigKey { get; }
        protected abstract float DefaultPosX { get; }
        protected abstract string PosYConfigKey { get; }
        protected abstract float DefaultPosY { get; }
        protected abstract string ScaleConfigKey { get; }
        protected abstract float DefaultScale { get; }
        protected abstract string LockedConfigKey { get; }
        protected abstract bool DefaultLocked { get; }
        // The switch of the whole feature. The window has a switch of its own.
        protected abstract bool FeatureOn { get; }

        protected bool Mobile => XingShuMobileUIHelper.IsMobile;
        protected virtual float PanelWidth => Mobile ? 548f : 520f;
        protected float HeaderHeight => Mobile ? 52f : 46f;
        protected float ModeRowHeight => Mobile ? 40f : 34f;
        protected float PlayerRowHeight => Mobile ? 40f : 34f;
        protected virtual float ExpandedHeight => Mobile ? 464f : 426f;
        protected float CurrentHeight => _collapsed ? HeaderHeight : ExpandedHeight;

        internal bool InstanceVisible => _userVisible;
        internal float InstanceScale => _userScale;
        internal bool InstanceLocked => _locked;
        internal float InstanceX => _posX;
        internal float InstanceY => _posY;

        protected virtual void InitState()
        {
            if (!XingShuConfigService.HasKey(VisibleConfigKey) && XingShuConfigService.HasKey(XingShuConfigKeys.MatchEconomyPanelVisible))
            {
                bool legacy = XingShuConfigService.GetBool(XingShuConfigKeys.MatchEconomyPanelVisible, VisibleDefault);
                XingShuConfigService.SetBool(VisibleConfigKey, legacy);
                XingShuConfigService.Save();
            }
            _userVisible = XingShuConfigService.GetBool(VisibleConfigKey, VisibleDefault);
            _posX = XingShuConfigService.GetFloat(PosXConfigKey, DefaultPosX);
            _posY = XingShuConfigService.GetFloat(PosYConfigKey, DefaultPosY);
            LoadAppearancePrefs();
            XingShuOverlayInput.Register(this, IsActuallyShowing, () => _panelRt != null ? XingShuOverlayInput.ScreenRect(_panelRt) : default(Rect));
        }

        internal void ApplyUserVisibility(bool value)
        {
            _userVisible = value;
            if (value && _collapsed)
            {
                _collapsed = false;
                var lbl = _btnCollapse != null ? _btnCollapse.GetComponentInChildren<Text>() : null;
                if (lbl != null) lbl.text = "−";
            }
            SyncVisibilityAndRefresh(force: true);
        }

        internal void RefreshAppearanceNow()
        {
            LoadAppearancePrefs();
            ApplyAppearanceAndLayout(forceContent: true);
        }

        internal void ResetPositionNow()
        {
            _posX = DefaultPosX;
            _posY = DefaultPosY;
            ApplyLayout();
        }

        internal void SetScaleNow(float scale)
        {
            _userScale = Mathf.Clamp(scale, 0.60f, 1.60f);
            ApplyLayout();
        }

        internal void SetPositionNow(float x, float y)
        {
            _posX = x;
            _posY = y;
            ApplyLayout();
        }

        internal void SetLockedNow(bool locked)
        {
            _locked = locked;
            if (locked) _dragging = false;
            SyncLockVisuals();
        }

        internal void ResetLayoutNow()
        {
            _posX = DefaultPosX;
            _posY = DefaultPosY;
            _userScale = DefaultScale;
            _locked = DefaultLocked;
            _dragging = false;
            SyncLockVisuals();
            ApplyLayout();
        }

        protected virtual void OnDestroy()
        {
            if (_root != null)
            {
                Destroy(_root);
                _root = null;
            }
        }

        private bool IsActuallyShowing()
        {
            return _root != null && _root.activeInHierarchy && _userVisible && FeatureOn && BattleStatsOverlay.IsInMatch && !BattleStatsOverlay.IsReportOpen;
        }

        private void LateUpdate()
        {
            SyncVisibilityAndRefresh(force: false);
        }

        protected void SyncVisibilityAndRefresh(bool force)
        {
            // The report is a picture of its own, and is saved from the screen.
            bool shouldShow = _userVisible && FeatureOn && BattleStatsOverlay.IsInMatch && !BattleStatsOverlay.IsReportOpen;
            if (!shouldShow)
            {
                if (_root != null && _root.activeSelf)
                {
                    _dragging = false;
                    _root.SetActive(false);
                }
                return;
            }

            if (_root == null)
            {
                BuildUI();
            }

            if (!_root.activeSelf)
            {
                _root.SetActive(true);
                force = true;
            }

            if (force || Time.unscaledTime >= _nextLayoutTick)
            {
                _nextLayoutTick = Time.unscaledTime + 0.25f;
                bool skinChanged = EnsureSkinSynced(force: false);
                RefreshContent(force || skinChanged);
                ApplyLayout();
            }
        }

        private void BuildUI()
        {
            XingShuCentralInputManager.EnsureEventSystemAvailable(RootObjectName);
            _root = new GameObject(RootObjectName, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_root);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;

            float w = PanelWidth;
            float h = CurrentHeight;
            _panelRt = XingShuDetailLayout.Box(_root.transform, "Panel", 0f, 0f, w, h);
            _background = XingShuDetailLayout.Panel(_panelRt, "window_frame.png", _bgAlpha);

            _headerRt = XingShuDetailLayout.Box(_panelRt, "Header", 0f, 0f, w, HeaderHeight);
            _headerBg = XingShuDetailLayout.Panel(_headerRt, "header_bar.png", StatsWidgetView.HeaderTint.a);

            _accentBar = StatsWidgetView.AddSolidRect(_headerRt, "Accent", 12f, (HeaderHeight - 20f) * 0.5f, 3.5f, 20f, AccentColor);
            _titleText = XingShuDetailLayout.Text(_headerRt, WindowTitle, 22f, (HeaderHeight - 30f) * 0.5f, 108f, 30f, Mobile ? 16 : 15);
            _titleText.color = StatsWidgetView.TextPrimaryLight;
            _titleText.fontStyle = FontStyle.Bold;

            _roundText = XingShuDetailLayout.Text(_headerRt, "第1回合 · 实时", 122f, (HeaderHeight - 28f) * 0.5f, 148f, 28f, Mobile ? 13 : 11);
            _roundText.color = AccentColor;

            _dragHandleRt = XingShuDetailLayout.Box(_headerRt, "DragHandle", 0f, 0f, w - 180f, HeaderHeight);
            var dragImg = _dragHandleRt.gameObject.AddComponent<Image>();
            dragImg.color = Color.clear;
            dragImg.raycastTarget = true;
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.BeginDrag, data => OnBeginDrag((PointerEventData)data));
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.Drag, data => OnDrag((PointerEventData)data));
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.EndDrag, data => OnEndDrag((PointerEventData)data));

            float iconBtnW = Mobile ? 44f : 38f;
            float lockBtnW = Mobile ? 62f : 54f;
            float settingsBtnW = Mobile ? 62f : 54f;
            float headBtnH = Mobile ? 38f : 32f;
            int iconFont = Mobile ? 18 : 15;
            int btnFont = Mobile ? 13 : 12;

            _btnCollapse = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Collapse", "−", iconBtnW, headBtnH, iconFont,
                StatsWidgetView.BtnNeutralBg, StatsWidgetView.TextPrimaryLight, ToggleCollapse);
            _btnLock = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Lock", _locked ? "已锁" : "锁定", lockBtnW, headBtnH, btnFont,
                _locked ? StatsWidgetView.BtnActiveBg : StatsWidgetView.BtnNeutralBg, StatsWidgetView.TextPrimaryLight, ToggleLockClicked);
            _btnLockBg = _btnLock.GetComponent<Image>();
            _btnLockLabel = _btnLock.GetComponentInChildren<Text>();
            _btnSettings = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Settings", "设置", settingsBtnW, headBtnH, btnFont,
                StatsWidgetView.BtnAccentBg, StatsWidgetView.TextPrimaryLight, OnSettingsClicked);
            _btnClose = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Close", "×", iconBtnW, headBtnH, iconFont,
                StatsWidgetView.BtnCloseBg, StatsWidgetView.TextPrimaryLight, OnCloseClicked);

            _body = XingShuUIFactory.CreateUIObject("Body", _panelRt.gameObject);
            XingShuDetailLayout.Fill(_body.GetComponent<RectTransform>());

            string[] modeTitles = { Mode0Title, Mode1Title };
            for (int m = 0; m < _modeBtns.Length; m++)
            {
                int idx = m;
                var btn = StatsWidgetView.CreateTouchButton(_body.transform, "Mode_" + m, modeTitles[m], 200f, ModeRowHeight,
                    Mobile ? 14 : 12, StatsWidgetView.BtnNeutralBg, StatsWidgetView.TextPrimaryLight, () => SelectMode(idx));
                _modeBtns[m] = btn;
                _modeBgs[m] = btn.GetComponent<Image>();
            }

            for (int p = 0; p < _playerBtns.Length; p++)
            {
                int idx = p;
                var btn = StatsWidgetView.CreateTouchButton(_body.transform, "Player_" + p, p == 0 ? "全部" : ("P" + p), 96f, PlayerRowHeight,
                    Mobile ? 13 : 12, StatsWidgetView.BtnNeutralBg, StatsWidgetView.TextPrimaryLight, () => SelectPlayer(idx));
                _playerBtns[p] = btn;
                _playerBgs[p] = btn.GetComponent<Image>();
                _playerLabels[p] = btn.GetComponentInChildren<Text>();
            }

            _scrollRt = XingShuDetailLayout.Box(_body.transform, "ScrollBox", PadX, 146f, w - 2f * PadX, 250f);
            _scrollBg = _scrollRt.gameObject.AddComponent<Image>();
            _scrollBg.sprite = StatsWidgetView.GetRoundedPillSprite();
            _scrollBg.type = Image.Type.Sliced;
            _scrollBg.color = ScrollTrayBg;
            _scrollBg.raycastTarget = false;

            XingShuUIFactory.CreateVerticalScrollView(_scrollRt.gameObject, RootObjectName + "_Scroll", out _scrollContent);
            var vlg = _scrollContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = 6f;
                vlg.padding = new RectOffset(6, 10, 6, 6);
            }

            _footerText = XingShuDetailLayout.Text(_body.transform, FooterHint, PadX + 2f, ExpandedHeight - 22f, w - 2f * PadX - 4f, 18f, Mobile ? 11 : 10);
            _footerText.color = StatsWidgetView.TextSubtleLight;

            EnsureSkinSynced(force: true);
            ApplyAppearanceAndLayout(forceContent: true);
        }

        protected abstract void OnCloseClicked();
        protected virtual void OnSettingsClicked() => XingShuUICenter.OpenBattleStatsPage();

        private void ToggleLockClicked()
        {
            _locked = !_locked;
            if (_locked)
            {
                _dragging = false;
                XingShuConfigService.SetFloat(PosXConfigKey, _posX);
                XingShuConfigService.SetFloat(PosYConfigKey, _posY);
            }
            XingShuConfigService.SetBool(LockedConfigKey, _locked);
            XingShuConfigService.Save();
            SyncLockVisuals();
        }

        protected void SyncLockVisuals()
        {
            if (_btnLockLabel != null) _btnLockLabel.text = _locked ? "已锁" : "锁定";
            XingShuGlassSkin.ApplyFloatingButton(_btnLock,
                _locked ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            if (_footerText != null)
            {
                _footerText.text = _locked
                    ? FooterHint + "（位置已锁定，点「已锁」可解锁）"
                    : FooterHint + " · 点「锁定」固定位置";
            }
        }

        protected bool EnsureSkinSynced(bool force)
        {
            if (_root == null) return false;
            XingShuGlassSkin.EnsurePaletteInitialized();
            if (XingShuUICenter.IsComicActive) XingShuComicSkin.EnsurePaletteInitialized();
            bool glass = XingShuGlassSkin.IsActive;
            bool comic = XingShuUICenter.IsComicActive;
            int rev = XingShuGlassSkin.PaletteRevision;
            if (!force && _skinInitialized && _lastSkinGlass == glass && _lastSkinRevision == rev) return false;
            _skinInitialized = true;
            _lastSkinGlass = glass;
            _lastSkinRevision = rev;

            XingShuGlassSkin.ApplyFloatingShell(_background, _bgAlpha);
            XingShuGlassSkin.ApplyFloatingHeader(_headerBg);
            XingShuGlassSkin.ApplyFloatingRowCard(_scrollBg, 3);
            XingShuGlassSkin.ApplyFloatingScrollbars(_root);

            if (_accentBar != null) _accentBar.color = comic ? XingShuComicSkin.HeaderAccent : AccentColor;
            if (_titleText != null) _titleText.color = glass ? XingShuGlassSkin.TextPrimary : (comic ? XingShuComicSkin.HeaderAccent : Color.white);
            if (_roundText != null) _roundText.color = comic ? XingShuComicSkin.HeaderSubText : AccentColor;
            if (_footerText != null)
            {
                Color fc = glass ? XingShuGlassSkin.TextMuted : (comic ? XingShuComicSkin.TextMuted : StatsWidgetView.TextSubtleLight);
                _footerText.color = new Color(fc.r, fc.g, fc.b, _textAlpha);
            }

            XingShuGlassSkin.ApplyFloatingButton(_btnCollapse, XingShuGlassSkin.FloatingButtonRole.Neutral);
            XingShuGlassSkin.ApplyFloatingButton(_btnLock,
                _locked ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            XingShuGlassSkin.ApplyFloatingButton(_btnSettings, XingShuGlassSkin.FloatingButtonRole.Primary);
            XingShuGlassSkin.ApplyFloatingButton(_btnClose, XingShuGlassSkin.FloatingButtonRole.Close);

            for (int m = 0; m < _modeBtns.Length; m++)
            {
                XingShuGlassSkin.ApplyFloatingButton(_modeBtns[m],
                    _modeIndex == m ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            }
            for (int i = 0; i < _playerBtns.Length; i++)
            {
                bool selected = (i == 0 && _filterPlayerId == 0L) || (i > 0 && _playerIds[i] == _filterPlayerId);
                XingShuGlassSkin.ApplyFloatingButton(_playerBtns[i],
                    selected ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            }

            XingShuUITheme.RefreshFonts(_root, glassMode: glass || comic);
            return true;
        }

        private void ToggleCollapse()
        {
            _collapsed = !_collapsed;
            var lbl = _btnCollapse != null ? _btnCollapse.GetComponentInChildren<Text>() : null;
            if (lbl != null) lbl.text = _collapsed ? "+" : "−";
            ApplyLayout();
        }

        private void SelectMode(int idx)
        {
            _modeIndex = idx == 1 ? 1 : 0;
            RefreshContent(force: true);
        }

        private void SelectPlayer(int buttonIdx)
        {
            if (buttonIdx <= 0 || buttonIdx >= _playerIds.Length)
            {
                _filterPlayerId = 0L;
            }
            else
            {
                long pid = _playerIds[buttonIdx];
                _filterPlayerId = pid > 0 ? pid : 0L;
            }
            RefreshContent(force: true);
        }

        private void OnBeginDrag(PointerEventData e)
        {
            if (_locked || _dragging || e.button != PointerEventData.InputButton.Left) return;
            _dragging = true;
            _dragPointerId = e.pointerId;
            e.Use();
        }

        private void OnDrag(PointerEventData e)
        {
            if (!_dragging || e.pointerId != _dragPointerId) return;
            _posX += e.delta.x;
            _posY -= e.delta.y;
            ApplyLayout();
            e.Use();
        }

        private void OnEndDrag(PointerEventData e)
        {
            if (!_dragging || e.pointerId != _dragPointerId) return;
            _dragging = false;
            XingShuConfigService.SetFloat(PosXConfigKey, _posX);
            XingShuConfigService.SetFloat(PosYConfigKey, _posY);
            XingShuConfigService.Save();
            e.Use();
        }

        private static string Key(string pc, string mobile) => XingShuMobileUIHelper.IsMobile ? mobile : pc;

        protected void LoadAppearancePrefs()
        {
            _bgAlpha = Mathf.Clamp(
                XingShuConfigService.GetFloat(Key(XingShuConfigKeys.StatsWidgetPcBackground, XingShuConfigKeys.StatsWidgetAndroidBackground), 0.80f),
                0.20f, 1.0f);
            _textAlpha = Mathf.Clamp(
                XingShuConfigService.GetFloat(Key(XingShuConfigKeys.StatsWidgetPcText, XingShuConfigKeys.StatsWidgetAndroidText), 0.96f),
                0.55f, 1.0f);
            _userScale = Mathf.Clamp(
                XingShuConfigService.HasKey(ScaleConfigKey)
                    ? XingShuConfigService.GetFloat(ScaleConfigKey, DefaultScale)
                    : DefaultScale,
                0.60f, 1.60f);
            _locked = XingShuConfigService.HasKey(LockedConfigKey)
                ? XingShuConfigService.GetBool(LockedConfigKey, DefaultLocked)
                : DefaultLocked;
            _fontDelta = MatchEconomyPreferences.FontDelta;
        }

        private void ApplyAppearanceAndLayout(bool forceContent)
        {
            if (_root == null) return;
            EnsureSkinSynced(force: true);
            SyncLockVisuals();
            if (forceContent) RefreshContent(force: true);
            ApplyLayout();
        }

        protected void ApplyLayout()
        {
            if (_root == null || _panelRt == null) return;

            float w = PanelWidth;
            float h = CurrentHeight;
            _body.SetActive(!_collapsed);
            _panelRt.sizeDelta = new Vector2(w, h);
            _headerRt.sizeDelta = new Vector2(w, HeaderHeight);

            float iconBtnW = Mobile ? 44f : 38f;
            float lockBtnW = Mobile ? 62f : 54f;
            float settingsBtnW = Mobile ? 62f : 54f;
            float headBtnH = Mobile ? 38f : 32f;
            float gap = 6f;
            float rightPad = 12f;
            float btnY = -(HeaderHeight - headBtnH) * 0.5f;

            float closeX = w - rightPad - iconBtnW;
            float settingsX = closeX - gap - settingsBtnW;
            float lockX = settingsX - gap - lockBtnW;
            float collapseX = lockX - gap - iconBtnW;

            _btnClose.GetComponent<RectTransform>().anchoredPosition = new Vector2(closeX, btnY);
            _btnSettings.GetComponent<RectTransform>().anchoredPosition = new Vector2(settingsX, btnY);
            if (_btnLock != null) _btnLock.GetComponent<RectTransform>().anchoredPosition = new Vector2(lockX, btnY);
            _btnCollapse.GetComponent<RectTransform>().anchoredPosition = new Vector2(collapseX, btnY);
            _dragHandleRt.sizeDelta = new Vector2(Math.Max(90f, collapseX - 8f), HeaderHeight);

            if (!_collapsed)
            {
                float innerW = w - 2f * PadX;
                float modeY = HeaderHeight + 8f;
                float modeGap = 8f;
                float modeW = Mathf.Floor((innerW - modeGap) * 0.5f);
                for (int m = 0; m < _modeBtns.Length; m++)
                {
                    var rt = _modeBtns[m].GetComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(PadX + m * (modeW + modeGap), -modeY);
                    rt.sizeDelta = new Vector2(modeW, ModeRowHeight);
                }

                float playerY = modeY + ModeRowHeight + 8f;
                int visiblePlayers = 1;
                for (int p = 1; p < _playerBtns.Length; p++)
                {
                    if (_playerIds[p] > 0) visiblePlayers++;
                }
                float pGap = 6f;
                float pW = Mathf.Floor((innerW - (visiblePlayers - 1) * pGap) / Math.Max(1, visiblePlayers));
                float px = PadX;
                for (int p = 0; p < _playerBtns.Length; p++)
                {
                    bool active = (p == 0 || _playerIds[p] > 0);
                    _playerBtns[p].gameObject.SetActive(active);
                    if (!active) continue;
                    var rt = _playerBtns[p].GetComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(px, -playerY);
                    rt.sizeDelta = new Vector2(pW, PlayerRowHeight);
                    px += pW + pGap;
                }

                float scrollY = playerY + PlayerRowHeight + 8f;
                float footerH = 22f;
                float scrollH = Math.Max(120f, ExpandedHeight - scrollY - footerH - 6f);
                _scrollRt.anchoredPosition = new Vector2(PadX, -scrollY);
                _scrollRt.sizeDelta = new Vector2(innerW, scrollH);

                _footerText.rectTransform.anchoredPosition = new Vector2(PadX + 2f, -(ExpandedHeight - footerH));
                _footerText.rectTransform.sizeDelta = new Vector2(innerW - 4f, footerH - 2f);
            }

            Rect safe = XingShuMobileUIHelper.SafeScreenRect;
            float safeTop = Screen.height - safe.yMax;
            float margin = Math.Min(12f, Math.Min(safe.width, safe.height) * 0.025f);
            float availW = Math.Max(1f, safe.width - 2f * margin);
            float availH = Math.Max(1f, safe.height - 2f * margin);
            float baseScale = Mobile ? Math.Max(1.0f, XingShuMobileUIHelper.WidgetScaleFactor) : 1.0f;
            float scale = Math.Min(baseScale * _userScale, Math.Min(availW / w, availH / ExpandedHeight));
            scale = Mathf.Clamp(scale, 0.55f, 2.0f);

            float scaledW = w * scale;
            float scaledH = h * scale;
            float minX = safe.x + margin;
            float maxX = Math.Max(minX, safe.x + safe.width - margin - scaledW);
            float minY = safeTop + margin;
            float maxY = Math.Max(minY, safeTop + safe.height - margin - scaledH);
            _posX = Mathf.Clamp(_posX, minX, maxX);
            _posY = Mathf.Clamp(_posY, minY, maxY);

            _panelRt.anchoredPosition = new Vector2(_posX, -_posY);
            _panelRt.localScale = new Vector3(scale, scale, 1f);
        }

        private void RefreshContent(bool force)
        {
            if (_scrollContent == null) return;
            var ledger = MatchProtocolObserver.EconomyLedger;
            int round = Math.Max(1, ledger.CurrentRound);
            if (_roundText != null) _roundText.text = $"第{round}回合 · 实时";

            int version = ledger.Version;
            if (!force && _lastLedgerVersion == version && _lastRenderedMode == _modeIndex && _lastRenderedPlayer == _filterPlayerId)
            {
                return;
            }
            _lastLedgerVersion = version;
            _lastRenderedMode = _modeIndex;
            _lastRenderedPlayer = _filterPlayerId;

            for (int m = 0; m < _modeBtns.Length; m++)
            {
                XingShuGlassSkin.ApplyFloatingButton(_modeBtns[m],
                    _modeIndex == m ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            }

            var snapshots = ledger.GetPlayerSnapshots();
            bool filterStillValid = _filterPlayerId == 0L;
            _playerIds[0] = 0L;
            for (int i = 1; i < _playerBtns.Length; i++)
            {
                int sIdx = i - 1;
                if (sIdx < snapshots.Count)
                {
                    var s = snapshots[sIdx];
                    _playerIds[i] = s.PlayerId;
                    if (_filterPlayerId == s.PlayerId) filterStillValid = true;
                    string shortLabel = !string.IsNullOrEmpty(s.HeroName)
                        ? TrimLabel(s.HeroName, 5)
                        : TrimLabel(s.PlayerName, 6);
                    if (_playerLabels[i] != null) _playerLabels[i].text = shortLabel;
                }
                else
                {
                    _playerIds[i] = 0L;
                }
            }
            if (!filterStillValid) _filterPlayerId = 0L;

            for (int i = 0; i < _playerBtns.Length; i++)
            {
                bool selected = (i == 0 && _filterPlayerId == 0L) || (i > 0 && _playerIds[i] == _filterPlayerId);
                XingShuGlassSkin.ApplyFloatingButton(_playerBtns[i],
                    selected ? XingShuGlassSkin.FloatingButtonRole.Selected : XingShuGlassSkin.FloatingButtonRole.Neutral);
            }

            int usedRows = 0;
            RenderDomainRows(ledger, snapshots, ref usedRows);

            for (int i = usedRows; i < _rowPool.Count; i++)
            {
                if (_rowPool[i] != null) _rowPool[i].SetActive(false);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollContent.GetComponent<RectTransform>());
        }

        protected abstract void RenderDomainRows(MatchEconomyLedger ledger, List<PlayerEconomySnapshot> snapshots, ref int usedRows);

        protected void BindRow(ref int idx, Color bgColor, string richContent)
        {
            int fontSize = Mathf.Clamp((Mobile ? 13 : 12) + _fontDelta, 10, 18);
            while (_rowPool.Count <= idx)
            {
                var card = XingShuUIFactory.CreateUIObject("Row_" + _rowPool.Count, _scrollContent);
                var img = card.AddComponent<Image>();
                img.sprite = StatsWidgetView.GetRoundedPillSprite();
                img.type = Image.Type.Sliced;
                img.raycastTarget = false;

                var vlg = card.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(10, 10, 7, 7);
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                var txt = XingShuUIFactory.CreateText(card, "Label", "", fontSize,
                    new Color(StatsWidgetView.TextPrimaryLight.r, StatsWidgetView.TextPrimaryLight.g, StatsWidgetView.TextPrimaryLight.b, _textAlpha),
                    TextAnchor.UpperLeft);
                txt.lineSpacing = 1.24f;
                txt.supportRichText = true;
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                txt.verticalOverflow = VerticalWrapMode.Overflow;
                txt.raycastTarget = false;

                _rowPool.Add(card);
                _rowBgs.Add(img);
                _rowTexts.Add(txt);
            }

            _rowPool[idx].SetActive(true);
            int rowKind = (bgColor == ActiveEventBg) ? 2 : ((bgColor == CardBgOdd) ? 1 : 0);
            XingShuGlassSkin.ApplyFloatingRowCard(_rowBgs[idx], rowKind);
            var label = _rowTexts[idx];
            label.fontSize = fontSize;
            Color textBase = XingShuGlassSkin.IsActive
                ? XingShuGlassSkin.TextPrimary
                : (XingShuUICenter.IsComicActive ? XingShuComicSkin.TextPrimary : StatsWidgetView.TextPrimaryLight);
            label.color = new Color(textBase.r, textBase.g, textBase.b, _textAlpha);
            XingShuUITheme.ApplyCrispFont(label, XingShuGlassSkin.IsActive || XingShuUICenter.IsComicActive);
            label.text = richContent;
            idx++;
        }

        protected static string FormatPlayerHero(string playerName, string heroName)
        {
            if (string.IsNullOrEmpty(heroName)) return string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
            if (string.IsNullOrEmpty(playerName)) return heroName;
            return $"{playerName} · {heroName}";
        }

        protected static string FormatSeatPlayerHero(int seatIndex, string playerName, string heroName)
        {
            string floor = MatchEconomyPreferences.FormatSeatFloor(seatIndex);
            string pName = string.IsNullOrEmpty(playerName) ? "" : playerName;
            string hName = string.IsNullOrEmpty(heroName) ? "" : heroName;
            if (!string.IsNullOrEmpty(pName) && !string.IsNullOrEmpty(hName))
            {
                return $"{floor}{pName} ({hName})";
            }
            if (!string.IsNullOrEmpty(pName)) return $"{floor}{pName}";
            if (!string.IsNullOrEmpty(hName)) return $"{floor}{hName}";
            return string.IsNullOrEmpty(floor) ? "玩家" : (floor + "玩家");
        }

        private static string TrimLabel(string value, int maxChars)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length > maxChars ? value.Substring(0, maxChars) : value;
        }
    }

    /// <summary>
    /// Coordinator facade that installs and synchronizes both separated floating windows:
    /// MatchShopPanel (商店购牌) and MatchChipPanel (筹码选择).
    /// </summary>
    internal static class MatchEconomyPanel
    {
        internal static bool IsVisible => MatchShopPanel.IsVisible || MatchChipPanel.IsVisible;

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            MatchProtocolObserver.EnsureInstalled(host);
            MatchShopPanel.Install(host);
            MatchChipPanel.Install(host);
        }

        internal static void RefreshAppearance()
        {
            MatchShopPanel.RefreshAppearance();
            MatchChipPanel.RefreshAppearance();
        }

        internal static void ResetPosition()
        {
            MatchShopPanel.ResetPosition();
            MatchChipPanel.ResetPosition();
        }
    }
}
