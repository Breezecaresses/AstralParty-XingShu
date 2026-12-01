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
    /// Standalone floating panel showing shop card offers/purchases AND chip/relic choices together,
    /// cleanly separated from Battle Stats with mobile-friendly touch controls.
    /// </summary>
    internal sealed class MatchEconomyPanel : MonoBehaviour
    {
        private const float PadX = 12f;
        private static readonly Color GoldAccent = new Color(0.96f, 0.78f, 0.35f, 1f);
        private static readonly Color ActiveEventBg = new Color(0.13f, 0.38f, 0.46f, 0.78f);
        private static readonly Color CardBgEven = new Color(0.13f, 0.18f, 0.27f, 0.72f);
        private static readonly Color CardBgOdd = new Color(0.10f, 0.14f, 0.22f, 0.58f);
        private static readonly Color ScrollTrayBg = new Color(0.05f, 0.08f, 0.14f, 0.48f);

        private static MatchEconomyPanel _instance;

        private GameObject _root;
        private GameObject _body;
        private GameObject _scrollContent;
        private RectTransform _panelRt;
        private RectTransform _headerRt;
        private RectTransform _dragHandleRt;
        private RectTransform _scrollRt;
        private Image _background;
        private Text _titleText;
        private Text _roundText;
        private Text _footerText;
        private Button _btnCollapse;
        private Button _btnSettings;
        private Button _btnClose;

        // 2 unified view modes: 0 = 实时总览（购牌+筹码合体卡片）, 1 = 回合记录（商店+筹码时间线）
        private readonly Button[] _modeBtns = new Button[2];
        private readonly Image[] _modeBgs = new Image[2];
        private readonly Button[] _playerBtns = new Button[5];
        private readonly Image[] _playerBgs = new Image[5];
        private readonly Text[] _playerLabels = new Text[5];
        private readonly long[] _playerIds = new long[5];

        private readonly List<GameObject> _rowPool = new List<GameObject>(24);
        private readonly List<Image> _rowBgs = new List<Image>(24);
        private readonly List<Text> _rowTexts = new List<Text>(24);

        private bool _userVisible;
        private bool _collapsed;
        private int _modeIndex; // 0 = overview, 1 = combined timeline
        private long _filterPlayerId;
        private float _posX;
        private float _posY;
        private float _bgAlpha = 0.80f;
        private float _textAlpha = 0.96f;
        private float _userScale = 1.0f;
        private bool _locked;

        private bool _dragging;
        private int _dragPointerId;
        private int _lastLedgerVersion = -1;
        private int _lastRenderedMode = -1;
        private long _lastRenderedPlayer = -1;
        private float _nextLayoutTick;

        internal static bool IsVisible => _instance != null
            ? _instance._userVisible
            : XingShuConfigService.GetBool(XingShuConfigKeys.MatchEconomyPanelVisible, XingShuConfigKeys.MatchEconomyPanelVisibleDefault);

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            MatchProtocolObserver.EnsureInstalled(host);
            if (_instance == null)
            {
                _instance = host.GetComponent<MatchEconomyPanel>() ?? host.AddComponent<MatchEconomyPanel>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.MatchEconomy",
                    "购牌与筹码",
                    Toggle,
                    32,
                    "独立浮窗：商店购牌与筹码选择合体展示（总览与回合记录）",
                    "购牌",
                    () => IsVisible);
            }
            catch { }
        }

        internal static void Toggle()
        {
            SetVisible(!IsVisible);
        }

        internal static void SetVisible(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchEconomyPanelVisible, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._userVisible = value;
                if (value && _instance._collapsed)
                {
                    _instance._collapsed = false;
                    var lbl = _instance._btnCollapse != null ? _instance._btnCollapse.GetComponentInChildren<Text>() : null;
                    if (lbl != null) lbl.text = "−";
                }
                _instance.SyncVisibilityAndRefresh(force: true);
            }
        }

        internal static void RefreshAppearance()
        {
            if (_instance != null)
            {
                _instance.LoadAppearancePrefs();
                _instance.ApplyAppearanceAndLayout(forceContent: true);
            }
        }

        internal static void ResetPosition()
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchEconomyPanelX, XingShuConfigKeys.MatchEconomyPanelXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchEconomyPanelY, XingShuConfigKeys.MatchEconomyPanelYDefault);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._posX = XingShuConfigKeys.MatchEconomyPanelXDefault;
                _instance._posY = XingShuConfigKeys.MatchEconomyPanelYDefault;
                _instance.ApplyLayout();
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            _userVisible = XingShuConfigService.GetBool(XingShuConfigKeys.MatchEconomyPanelVisible, XingShuConfigKeys.MatchEconomyPanelVisibleDefault);
            _posX = XingShuConfigService.GetFloat(XingShuConfigKeys.MatchEconomyPanelX, XingShuConfigKeys.MatchEconomyPanelXDefault);
            _posY = XingShuConfigService.GetFloat(XingShuConfigKeys.MatchEconomyPanelY, XingShuConfigKeys.MatchEconomyPanelYDefault);
            LoadAppearancePrefs();
            XingShuOverlayInput.Register(this, IsActuallyShowing, () => _panelRt != null ? XingShuOverlayInput.ScreenRect(_panelRt) : default(Rect));
        }

        private void OnDestroy()
        {
            if (_root != null)
            {
                Destroy(_root);
                _root = null;
            }
            if (_instance == this) _instance = null;
        }

        private bool IsActuallyShowing()
        {
            return _root != null && _root.activeInHierarchy && _userVisible && BattleStatsOverlay.HasActiveBattleContext;
        }

        private void LateUpdate()
        {
            SyncVisibilityAndRefresh(force: false);
        }

        private void SyncVisibilityAndRefresh(bool force)
        {
            bool shouldShow = _userVisible && BattleStatsOverlay.HasActiveBattleContext;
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
                RefreshContent(force);
                ApplyLayout();
            }
        }

        private bool Mobile => XingShuMobileUIHelper.IsMobile;
        private float PanelWidth => Mobile ? 572f : 544f;
        private float HeaderHeight => Mobile ? 52f : 46f;
        private float ModeRowHeight => Mobile ? 40f : 34f;
        private float PlayerRowHeight => Mobile ? 40f : 34f;
        private float ExpandedHeight => Mobile ? 470f : 430f;
        private float CurrentHeight => _collapsed ? HeaderHeight : ExpandedHeight;

        private void BuildUI()
        {
            XingShuCentralInputManager.EnsureEventSystemAvailable("MatchEconomyPanel");
            _root = new GameObject("XINGSHU_MatchEconomyPanel", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_root);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30021;

            float w = PanelWidth;
            float h = CurrentHeight;
            _panelRt = XingShuDetailLayout.Box(_root.transform, "Panel", 0f, 0f, w, h);
            _background = XingShuDetailLayout.Panel(_panelRt, "window_frame.png", _bgAlpha);
            _background.color = new Color(StatsWidgetView.PanelTint.r, StatsWidgetView.PanelTint.g, StatsWidgetView.PanelTint.b, _bgAlpha);

            _headerRt = XingShuDetailLayout.Box(_panelRt, "Header", 0f, 0f, w, HeaderHeight);
            var headImg = XingShuDetailLayout.Panel(_headerRt, "header_bar.png", StatsWidgetView.HeaderTint.a);
            headImg.color = StatsWidgetView.HeaderTint;

            StatsWidgetView.AddSolidRect(_headerRt, "Accent", 12f, (HeaderHeight - 20f) * 0.5f, 3.5f, 20f, GoldAccent);
            _titleText = XingShuDetailLayout.Text(_headerRt, "购牌与筹码", 22f, (HeaderHeight - 30f) * 0.5f, 108f, 30f, Mobile ? 16 : 15);
            _titleText.color = StatsWidgetView.TextPrimaryLight;
            _titleText.fontStyle = FontStyle.Bold;

            _roundText = XingShuDetailLayout.Text(_headerRt, "第1回合 · 实时", 126f, (HeaderHeight - 28f) * 0.5f, 140f, 28f, Mobile ? 13 : 11);
            _roundText.color = GoldAccent;

            _dragHandleRt = XingShuDetailLayout.Box(_headerRt, "DragHandle", 0f, 0f, w - 180f, HeaderHeight);
            var dragImg = _dragHandleRt.gameObject.AddComponent<Image>();
            dragImg.color = Color.clear;
            dragImg.raycastTarget = true;
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.BeginDrag, data => OnBeginDrag((PointerEventData)data));
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.Drag, data => OnDrag((PointerEventData)data));
            XingShuTouchEvents.Add(_dragHandleRt.gameObject, EventTriggerType.EndDrag, data => OnEndDrag((PointerEventData)data));

            float iconBtnW = Mobile ? 46f : 38f;
            float settingsBtnW = Mobile ? 68f : 56f;
            float headBtnH = Mobile ? 38f : 32f;
            int iconFont = Mobile ? 18 : 15;
            int btnFont = Mobile ? 14 : 12;

            _btnCollapse = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Collapse", "−", iconBtnW, headBtnH, iconFont,
                StatsWidgetView.BtnNeutralBg, StatsWidgetView.TextPrimaryLight, ToggleCollapse);
            _btnSettings = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Settings", "设置", settingsBtnW, headBtnH, btnFont,
                StatsWidgetView.BtnAccentBg, StatsWidgetView.TextPrimaryLight, XingShuUICenter.OpenBattleStatsPage);
            _btnClose = StatsWidgetView.CreateTouchButton(_headerRt, "Btn_Close", "×", iconBtnW, headBtnH, iconFont,
                StatsWidgetView.BtnCloseBg, StatsWidgetView.TextPrimaryLight, () => SetVisible(false));

            _body = XingShuUIFactory.CreateUIObject("Body", _panelRt.gameObject);
            XingShuDetailLayout.Fill(_body.GetComponent<RectTransform>());

            string[] modeTitles = { "总览 · 购牌与筹码", "回合记录 · 商店+筹码" };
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
            var scrollBg = _scrollRt.gameObject.AddComponent<Image>();
            scrollBg.sprite = StatsWidgetView.GetRoundedPillSprite();
            scrollBg.type = Image.Type.Sliced;
            scrollBg.color = ScrollTrayBg;
            scrollBg.raycastTarget = false;

            XingShuUIFactory.CreateVerticalScrollView(_scrollRt.gameObject, "EconomyScroll", out _scrollContent);
            var vlg = _scrollContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = 6f;
                vlg.padding = new RectOffset(6, 10, 6, 6);
            }

            _footerText = XingShuDetailLayout.Text(_body.transform, "商店购牌与筹码三选一实时同步 · 拖动标题栏移动", PadX + 2f, ExpandedHeight - 22f, w - 2f * PadX - 4f, 18f, Mobile ? 11 : 10);
            _footerText.color = StatsWidgetView.TextSubtleLight;

            XingShuUITheme.RefreshFonts(_root);
            ApplyAppearanceAndLayout(forceContent: true);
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
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchEconomyPanelX, _posX);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchEconomyPanelY, _posY);
            XingShuConfigService.Save();
            e.Use();
        }

        private static string Key(string pc, string mobile) => XingShuMobileUIHelper.IsMobile ? mobile : pc;

        private void LoadAppearancePrefs()
        {
            _bgAlpha = Mathf.Clamp(
                XingShuConfigService.GetFloat(Key(XingShuConfigKeys.StatsWidgetPcBackground, XingShuConfigKeys.StatsWidgetAndroidBackground), 0.80f),
                0.20f, 1.0f);
            _textAlpha = Mathf.Clamp(
                XingShuConfigService.GetFloat(Key(XingShuConfigKeys.StatsWidgetPcText, XingShuConfigKeys.StatsWidgetAndroidText), 0.96f),
                0.55f, 1.0f);
            _userScale = Mathf.Clamp(
                XingShuConfigService.GetFloat(Key(XingShuConfigKeys.StatsWidgetPcScale, XingShuConfigKeys.StatsWidgetAndroidScale),
                    Mobile ? XingShuConfigKeys.StatsWidgetAndroidScaleDefault : XingShuConfigKeys.StatsWidgetScaleDefault),
                0.65f, 1.60f);
            _locked = XingShuConfigService.GetBool(Key(XingShuConfigKeys.StatsWidgetPcLock, XingShuConfigKeys.StatsWidgetAndroidLock), false);
        }

        private void ApplyAppearanceAndLayout(bool forceContent)
        {
            if (_root == null) return;
            if (_background != null)
            {
                _background.color = new Color(StatsWidgetView.PanelTint.r, StatsWidgetView.PanelTint.g, StatsWidgetView.PanelTint.b, _bgAlpha);
            }
            if (forceContent) RefreshContent(force: true);
            ApplyLayout();
        }

        private void ApplyLayout()
        {
            if (_root == null || _panelRt == null) return;

            float w = PanelWidth;
            float h = CurrentHeight;
            _body.SetActive(!_collapsed);
            _panelRt.sizeDelta = new Vector2(w, h);
            _headerRt.sizeDelta = new Vector2(w, HeaderHeight);

            float iconBtnW = Mobile ? 46f : 38f;
            float settingsBtnW = Mobile ? 68f : 56f;
            float headBtnH = Mobile ? 38f : 32f;
            float gap = 8f;
            float rightPad = 12f;
            float btnY = -(HeaderHeight - headBtnH) * 0.5f;

            float closeX = w - rightPad - iconBtnW;
            float settingsX = closeX - gap - settingsBtnW;
            float collapseX = settingsX - gap - iconBtnW;

            _btnClose.GetComponent<RectTransform>().anchoredPosition = new Vector2(closeX, btnY);
            _btnSettings.GetComponent<RectTransform>().anchoredPosition = new Vector2(settingsX, btnY);
            _btnCollapse.GetComponent<RectTransform>().anchoredPosition = new Vector2(collapseX, btnY);
            _dragHandleRt.sizeDelta = new Vector2(Math.Max(100f, collapseX - 8f), HeaderHeight);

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

            for (int m = 0; m < _modeBgs.Length; m++)
            {
                if (_modeBgs[m] != null)
                {
                    _modeBgs[m].color = (_modeIndex == m) ? StatsWidgetView.BtnActiveBg : StatsWidgetView.BtnNeutralBg;
                }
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
                    // Keep player button text concise & legible (prefer clean Hero name; fall back to trimmed player name).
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

            for (int i = 0; i < _playerBgs.Length; i++)
            {
                if (_playerBgs[i] != null)
                {
                    bool selected = (i == 0 && _filterPlayerId == 0L) || (i > 0 && _playerIds[i] == _filterPlayerId);
                    _playerBgs[i].color = selected ? StatsWidgetView.BtnActiveBg : StatsWidgetView.BtnNeutralBg;
                }
            }

            int usedRows = 0;
            if (_modeIndex == 0)
            {
                // Mode 0: Unified Overview (Live offers + Per-player Shop Purchases AND Owned Chips together!)
                for (int i = 0; i < snapshots.Count; i++)
                {
                    var s = snapshots[i];
                    if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;

                    if (s.ActiveShopVisit != null && s.ActiveShopVisit.IsActive)
                    {
                        var v = s.ActiveShopVisit;
                        string bought = v.BoughtCardIds.Count > 0 ? JoinCardNames(v.BoughtCardIds) : "尚未购买";
                        string shelf = v.OfferedCardIds != null && v.OfferedCardIds.Length > 0 ? JoinCardNames(v.OfferedCardIds) : "无";
                        BindRow(ref usedRows, ActiveEventBg,
                            $"<b><color=#6EE7B7>[正在逛店 · 第{v.Round}回合]</color> {FormatPlayerHero(s.PlayerName, s.HeroName)} · {v.ShopKind}</b>\n" +
                            $"<color=#6EE7B7>已购卡牌:</color> {bought}\n" +
                            $"<color=#FDE68A>货架候选:</color> {shelf}");
                    }
                    if (s.ActiveRelicChoice != null && s.ActiveRelicChoice.IsPending)
                    {
                        var r = s.ActiveRelicChoice;
                        string pool = r.OfferedRelicIds != null && r.OfferedRelicIds.Length > 0 ? JoinRelicNames(r.OfferedRelicIds) : "无";
                        BindRow(ref usedRows, ActiveEventBg,
                            $"<b><color=#7DD3FC>[正在选筹码 · 第{r.Round}回合]</color> {FormatPlayerHero(s.PlayerName, s.HeroName)}</b>\n" +
                            $"<color=#7DD3FC>当前三选一:</color> {pool}");
                    }
                }

                if (snapshots.Count == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        "<b>等待商店与筹码事件</b>\n对局开始后将实时汇总每位玩家的已购卡牌、商店货架及筹码选择记录。");
                }
                else
                {
                    for (int i = 0; i < snapshots.Count; i++)
                    {
                        var s = snapshots[i];
                        if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;
                        string boughtText = s.BoughtCardIds.Count > 0 ? JoinCardNames(s.BoughtCardIds) : "暂无购牌";
                        string ownedText = s.OwnedRelicIds.Count > 0 ? JoinRelicNames(s.OwnedRelicIds) : "暂无筹码";
                        BindRow(ref usedRows, (i % 2 == 0) ? CardBgEven : CardBgOdd,
                            $"<b>{FormatPlayerHero(s.PlayerName, s.HeroName)}</b>  " +
                            $"<color=#94A3B8>购牌 {s.TotalBoughtCards} 张 · 选筹码 {s.TotalChosenRelics} 个 · 跳过 {s.TotalSkippedRelics} 个</color>\n" +
                            $"<color=#6EE7B7>商店购牌({s.BoughtCardIds.Count}):</color> {boughtText}\n" +
                            $"<color=#FDE68A>持有筹码({s.OwnedRelicIds.Count}):</color> {ownedText}");
                    }
                }
            }
            else
            {
                // Mode 1: Combined Chronological Timeline (Shop + Chips together, newest first)
                var entries = ledger.GetFilteredHistory(_filterPlayerId, 0, newestFirst: true);
                if (entries.Count == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        "<b>暂无回合记录</b>\n玩家进入商店或触发筹码三选一后，将在此按回合合并记录商店购牌与筹码选择。");
                }
                else
                {
                    int limit = Math.Min(entries.Count, 80);
                    for (int i = 0; i < limit; i++)
                    {
                        var e = entries[i];
                        Color bgColor = (i % 2 == 0) ? CardBgEven : CardBgOdd;
                        if (e.Kind == EconomyEventKind.ShopVisit && e.ShopVisit != null)
                        {
                            var v = e.ShopVisit;
                            string stateTag = v.IsActive ? " [浏览中]" : "";
                            string assistTag = "";
                            if (v.AssistPlayerIds.Count > 0)
                            {
                                var names = new List<string>(v.AssistPlayerIds.Count);
                                for (int a = 0; a < v.AssistPlayerIds.Count; a++)
                                {
                                    GameTextResolver.ResolvePlayerLabels(v.AssistPlayerIds[a], out string an, out _);
                                    names.Add(an);
                                }
                                assistTag = " · 代付:" + string.Join("、", names.ToArray());
                            }
                            string bought = v.BoughtCardIds.Count > 0 ? JoinCardNames(v.BoughtCardIds) : "未购牌";
                            string shelf = v.OfferedCardIds != null && v.OfferedCardIds.Length > 0 ? JoinCardNames(v.OfferedCardIds) : "无";
                            BindRow(ref usedRows, v.IsActive ? ActiveEventBg : bgColor,
                                $"<b><color=#6EE7B7>[商店 · 第{v.Round}回合]</color> {FormatPlayerHero(v.PlayerName, v.HeroName)} · {v.ShopKind}{stateTag}{assistTag}</b>\n" +
                                $"<color=#6EE7B7>已购:</color> {bought}\n" +
                                $"<color=#CBD5E1>货架:</color> {shelf}");
                        }
                        else if (e.RelicChoice != null)
                        {
                            var r = e.RelicChoice;
                            if (r.IsShopBuy)
                            {
                                BindRow(ref usedRows, bgColor,
                                    $"<b><color=#FDE68A>[筹码 · 第{r.Round}回合]</color> {FormatPlayerHero(r.PlayerName, r.HeroName)} · 筹码商店</b>\n" +
                                    $"<color=#FDE68A>购买:</color> {GameTextResolver.GetRelicName(r.ChosenRelicId)}");
                            }
                            else if (r.IsPending)
                            {
                                BindRow(ref usedRows, ActiveEventBg,
                                    $"<b><color=#7DD3FC>[筹码 · 第{r.Round}回合]</color> {FormatPlayerHero(r.PlayerName, r.HeroName)} · 三选一中</b>\n" +
                                    $"<color=#7DD3FC>候选:</color> {JoinRelicNames(r.OfferedRelicIds)}");
                            }
                            else if (r.IsReroll || r.ChosenRelicId <= 0)
                            {
                                BindRow(ref usedRows, bgColor,
                                    $"<b><color=#FDE68A>[筹码 · 第{r.Round}回合]</color> {FormatPlayerHero(r.PlayerName, r.HeroName)} · 刷新/跳过</b>\n" +
                                    $"<color=#FCA5A5>未选:</color> {JoinRelicNames(r.UnchosenRelicIds)}");
                            }
                            else
                            {
                                string unchosen = r.UnchosenRelicIds != null && r.UnchosenRelicIds.Length > 0 ? JoinRelicNames(r.UnchosenRelicIds) : "无";
                                BindRow(ref usedRows, bgColor,
                                    $"<b><color=#FDE68A>[筹码 · 第{r.Round}回合]</color> {FormatPlayerHero(r.PlayerName, r.HeroName)} · 三选一</b>\n" +
                                    $"<color=#6EE7B7>已选:</color> {GameTextResolver.GetRelicName(r.ChosenRelicId)}   " +
                                    $"<color=#FCA5A5>未选:</color> {unchosen}");
                            }
                        }
                    }
                }
            }

            for (int i = usedRows; i < _rowPool.Count; i++)
            {
                if (_rowPool[i] != null) _rowPool[i].SetActive(false);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollContent.GetComponent<RectTransform>());
        }

        private void BindRow(ref int idx, Color bgColor, string richContent)
        {
            while (_rowPool.Count <= idx)
            {
                var card = XingShuUIFactory.CreateUIObject("EconRow_" + _rowPool.Count, _scrollContent);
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

                var txt = XingShuUIFactory.CreateText(card, "Label", "", Mobile ? 13 : 12,
                    new Color(StatsWidgetView.TextPrimaryLight.r, StatsWidgetView.TextPrimaryLight.g, StatsWidgetView.TextPrimaryLight.b, _textAlpha),
                    TextAnchor.UpperLeft);
                txt.lineSpacing = 1.22f;
                txt.supportRichText = true;
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                txt.verticalOverflow = VerticalWrapMode.Overflow;
                txt.raycastTarget = false;

                _rowPool.Add(card);
                _rowBgs.Add(img);
                _rowTexts.Add(txt);
            }

            _rowPool[idx].SetActive(true);
            _rowBgs[idx].color = bgColor;
            var label = _rowTexts[idx];
            label.color = new Color(StatsWidgetView.TextPrimaryLight.r, StatsWidgetView.TextPrimaryLight.g, StatsWidgetView.TextPrimaryLight.b, _textAlpha);
            label.text = richContent;
            idx++;
        }

        private static string FormatPlayerHero(string playerName, string heroName)
        {
            if (string.IsNullOrEmpty(heroName)) return string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
            if (string.IsNullOrEmpty(playerName)) return heroName;
            return $"{playerName} · {heroName}";
        }

        private static string TrimLabel(string value, int maxChars)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length > maxChars ? value.Substring(0, maxChars) : value;
        }

        private static string JoinCardNames(IList<int> ids)
        {
            if (ids == null || ids.Count == 0) return "无";
            var parts = new string[ids.Count];
            for (int i = 0; i < ids.Count; i++) parts[i] = GameTextResolver.GetCardName(ids[i]);
            return string.Join("、", parts);
        }

        private static string JoinRelicNames(IList<int> ids)
        {
            if (ids == null || ids.Count == 0) return "无";
            var parts = new string[ids.Count];
            for (int i = 0; i < ids.Count; i++) parts[i] = GameTextResolver.GetRelicName(ids[i]);
            return string.Join("、", parts);
        }
    }
}
