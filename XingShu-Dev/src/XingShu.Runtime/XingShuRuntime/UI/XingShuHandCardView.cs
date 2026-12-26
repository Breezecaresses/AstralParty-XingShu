using System;
using System.Collections.Generic;
using System.Text;
using XingShuRuntime.Utilities;
using XingShu.Cards;
using XingShu.Truth;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// 功能中心 - 局内手牌监视 Modern UI 页面 (Phase 2C-3A)
    /// 纯粹的 View 层，100% 委托 HandCardDisplayManager 底层状态与控制逻辑
    /// 遵循 Pure Glass 视觉框架，集成垂直 ScrollView 滚动视图与状态动态投影
    /// </summary>
    internal sealed class XingShuHandCardView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Action _afterScalePeek;
        private Action _afterBtnSizePeek;

        // Switch Card
        private Toggle _enableToggle;
        private Text _enableHintText;
        private Toggle _spectatorAutoOpenToggle;
        private Text _spectatorAutoOpenHintText;
        private Text _dockButtonText;
#if !XINGSHU_ANDROID_PREVIEW
        private Text _streamPrivacyStatus;
#endif
#if XINGSHU_ANDROID_PREVIEW
        private Text _cloudHandStatus;
        private Text _cloudHandButton;
        private Button _disconnectCloudHands;
        private Button _copyCloudHandButton;
        private Text _copyCloudHandLabel;
#endif
        private Toggle _rosterToggle, _rosterMergeToggle, _rosterNamesToggle, _rosterAutoExpandToggle;
        private XingShuPanelPlaceRows _rosterBackPlace, _rosterTrayPlace;
        private readonly List<Button> _rosterCollapseButtons = new List<Button>();
        private readonly List<Image> _rosterCollapseImages = new List<Image>();
        private readonly List<Text> _rosterCollapseTexts = new List<Text>();
        private static readonly int[] ROSTER_COLLAPSE_PRESETS = new int[] { 0, 5, 8, 15 };
        private static readonly string[] ROSTER_COLLAPSE_LABELS = new string[] { "不收回", "5秒", "8秒", "15秒" };

        // Card Scale Card
        private Slider _scaleSlider;
        private Text _scaleValueText;
        private readonly List<Button> _scalePresetButtons = new List<Button>();
        private readonly List<Image> _scalePresetImages = new List<Image>();
        private readonly List<Text> _scalePresetTexts = new List<Text>();
        private static readonly float[] SCALE_PRESETS = new float[] { .4f, HandCardDock.DefaultScale, .8f, 1f, 1.2f };
        private static readonly string[] SCALE_PRESET_LABELS = new string[] { "40%", XingShuMobileUIHelper.IsMobile ? "50% 默认" : "60% 默认", "80%", "100%", "120%" };

        // Play Button Size Card
        private Slider _btnSizeSlider;
        private Text _btnSizeValueText;
        private readonly List<Button> _btnSizePresetButtons = new List<Button>();
        private readonly List<Image> _btnSizePresetImages = new List<Image>();
        private readonly List<Text> _btnSizePresetTexts = new List<Text>();
        private static readonly float[] BTN_SIZE_PRESETS = new float[] { 20f, 24f, 36f, 60f, 100f };
        private static readonly string[] BTN_SIZE_PRESET_LABELS = new string[] { "20px (紧凑)", "24px (标准)", "36px (清晰)", "60px (特大)", "100px (醒目)" };

        // Sync & Runtime Status Card
        private Text _syncStatusText;
        private Text _serverResponseText;
        private Button _syncButton;
        private Image _syncButtonImage;
        private Text _syncButtonText;

        // Players Hand Status Card
        private Text _playersHeaderLabel;
        private Text _playersListText;
        private LayoutElement _playersCardLayoutElement;

        // Observed State for 0 GC projection
        private bool _suppressCallbacks;
        private bool _lastObservedEnabled;
        private bool _lastObservedSpectatorAutoOpen;
        private float _lastObservedScale = -1f;
        private float _lastObservedBtnSize = -1f;
        private bool _lastObservedNeedFetch;
        private bool _lastObservedActiveDisplay;
        private bool _lastObservedPveMode;
        private bool _lastObservedSpectatorMode;
        private HandTruthSourceMode _lastObservedTruthMode = HandTruthSourceMode.None;
        private string _lastObservedResponse = "";
        private string _lastObservedBridgeSummary = "";
        private bool _lastObservedGlass;
        private int _lastObservedPlayersCount = -1;
        private string _lastObservedHandsSignature = "";

        internal GameObject Root => _root;

        internal XingShuHandCardView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_HandCard", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            RectTransform rootRt = _root.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            BuildUI();
        }

        private void BuildUI()
        {
            ScrollRect scrollRect = XingShuUIFactory.CreateVerticalScrollView(_root, "HandCardScrollView", out GameObject contentArea);
            VerticalLayoutGroup vlg = contentArea.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = 14f;
                vlg.padding = new RectOffset(0, 10, 0, 24);
            }

            // 0. 特色功能卡片 (Feature Header Card: 76px)
            BuildHeaderCard(contentArea);

            // 1. 全局总开关控制 (Switch Card: 96px)
            BuildSwitchCard(contentArea);
#if XINGSHU_ANDROID_PREVIEW
            BuildCloudHandsCard(contentArea);
#else
            if (StreamPrivacyHands.IsSupported) BuildStreamPrivacyCard(contentArea);
#endif

            BuildRosterCard(contentArea);

            // 2. 卡牌尺寸缩放设置 (Scale Card: 148px)
            BuildCardScaleCard(contentArea);

            // The roster grid has its own controls; the movable detail dock stays available.

            // 4. 同步与运行时状态卡片 (Status & Sync Card: 154px)
            BuildSyncStatusCard(contentArea);

            // 5. 战局玩家手牌状态监控区 (Players Hands Card: min 200px)
            BuildPlayersHandCard(contentArea);
        }

#if !XINGSHU_ANDROID_PREVIEW
        private void BuildStreamPrivacyCard(GameObject parent)
        {
            var card = CreateCardContainer(parent, "StreamPrivacyHands", 90f);
            XingShuDetailLayout.Text(card.transform, "直播隐私模式（手牌试用）", 24, 12, 330, 24, 16).fontStyle = FontStyle.Bold;
            _streamPrivacyStatus = XingShuDetailLayout.Text(card.transform, StreamPrivacyHands.Status, 24, 40, 530, 20, 13);
            XingShuDetailLayout.Text(card.transform, "直播姬请选择「窗口捕捉」并先检查预览。", 24, 61, 520, 19, 12);
            var toggle = XingShuUIFactory.CreateToggle(card, "StreamPrivacyToggle", "直播隐私", StreamPrivacyHands.Enabled,
                StreamPrivacyHands.SetEnabled).GetComponent<RectTransform>();
            toggle.anchorMin = toggle.anchorMax = toggle.pivot = new Vector2(1, 1);
            toggle.anchoredPosition = new Vector2(-24, -17);
            toggle.sizeDelta = new Vector2(150, 32);
        }
#endif

#if XINGSHU_ANDROID_PREVIEW
        private void BuildCloudHandsCard(GameObject parent)
        {
            var card = CreateCardContainer(parent, "CloudHands", 164f);
            XingShuDetailLayout.Text(card.transform, "云端手牌与账号同步", 24, 12, 330, 24, 16).fontStyle = FontStyle.Bold;
            _cloudHandStatus = XingShuUIFactory.CreateText(card, "Status", XingShu.Runtime.AndroidCloudHands.Status,
                15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            var status = _cloudHandStatus.rectTransform;
            status.anchorMin = new Vector2(0, 1);
            status.anchorMax = new Vector2(1, 1);
            status.pivot = new Vector2(.5f, 1);
            status.anchoredPosition = new Vector2(0, -46);
            status.sizeDelta = new Vector2(-48, 44);

            var sprite = XingShuUIAssetService.GetSprite("button_secondary.png");
            var buttonColor = XingShuUIAssetService.IsFallbackSprite(sprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white;
            _disconnectCloudHands = XingShuUIFactory.CreateButton(card, "DisconnectCloudHands", "退出同步",
                sprite, buttonColor, XingShuUITheme.SecondaryText, XingShu.Runtime.AndroidCloudHands.Disconnect, 12);
            var disconnectRect = _disconnectCloudHands.GetComponent<RectTransform>();
            disconnectRect.anchorMin = disconnectRect.anchorMax = disconnectRect.pivot = new Vector2(1, 1);
            disconnectRect.anchoredPosition = new Vector2(-24, -12);
            disconnectRect.sizeDelta = new Vector2(100, 28);
            _disconnectCloudHands.gameObject.SetActive(XingShu.Runtime.AndroidCloudHands.CanDisconnect);
            var button = XingShuUIFactory.CreateButton(card, "CloudHandsButton", XingShu.Runtime.AndroidCloudHands.ButtonLabel,
                sprite, buttonColor,
                XingShuUITheme.PrimaryText, XingShu.Runtime.AndroidCloudHands.Toggle, 16);
            _cloudHandButton = button.GetComponentInChildren<Text>();
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(.5f, 0);
            rect.offsetMin = new Vector2(24, 14);
            rect.offsetMax = new Vector2(-6, 57);

            _copyCloudHandButton = XingShuUIFactory.CreateButton(card, "CopyCloudHandsCommand", "复制指令",
                sprite, buttonColor, XingShuUITheme.PrimaryText, XingShu.Runtime.AndroidCloudHands.TriggerSecondaryAction, 16);
            _copyCloudHandLabel = _copyCloudHandButton.GetComponentInChildren<Text>();
            var copyRect = _copyCloudHandButton.GetComponent<RectTransform>();
            copyRect.anchorMin = new Vector2(.5f, 0);
            copyRect.anchorMax = new Vector2(1, 0);
            copyRect.offsetMin = new Vector2(6, 14);
            copyRect.offsetMax = new Vector2(-24, 57);
            _copyCloudHandButton.gameObject.SetActive(false);
        }
#endif

        private GameObject CreateCardContainer(GameObject parent, string name, float height)
        {
            GameObject cardGo = XingShuUIFactory.CreateUIObject(name, parent);
            LayoutElement le = cardGo.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleHeight = 0f;

            Sprite cardSprite = XingShuUIAssetService.GetSprite("card_base.png");
            Image cardBg = cardGo.AddComponent<Image>();
            cardBg.sprite = cardSprite;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = XingShuUIAssetService.IsFallbackSprite(cardSprite) ? XingShuUITheme.Card : Color.white;

            return cardGo;
        }

        private void BuildHeaderCard(GameObject parent)
        {
            GameObject headerGo = XingShuUIFactory.CreateUIObject("FeatureHeaderCard", parent);
            LayoutElement le = headerGo.AddComponent<LayoutElement>();
            le.preferredHeight = 76f;
            le.minHeight = 76f;
            le.flexibleHeight = 0f;

            Sprite cfhSprite = XingShuUIAssetService.GetSprite("card_feature_header.png");
            Image headerBg = headerGo.AddComponent<Image>();
            headerBg.sprite = cfhSprite;
            headerBg.type = Image.Type.Sliced;
            headerBg.color = XingShuUIAssetService.IsFallbackSprite(cfhSprite) ? XingShuUITheme.CardFeatureBase : Color.white;

            Text titleText = XingShuUIFactory.CreateText(headerGo, "Title", "局内手牌监视与同步", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform titleRt = titleText.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0.5f);
            titleRt.anchorMax = new Vector2(0f, 0.5f);
            titleRt.pivot = new Vector2(0f, 0.5f);
            titleRt.anchoredPosition = new Vector2(24f, 12f);
            titleRt.sizeDelta = new Vector2(360f, 28f);

            Text descText = XingShuUIFactory.CreateText(headerGo, "Description", "在左侧玩家栏旁展开牌面，也可以使用独立的手牌悬浮窗", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform descRt = descText.rectTransform;
            descRt.anchorMin = new Vector2(0f, 0.5f);
            descRt.anchorMax = new Vector2(0f, 0.5f);
            descRt.pivot = new Vector2(0f, 0.5f);
            descRt.anchoredPosition = new Vector2(24f, -14f);
            descRt.sizeDelta = new Vector2(500f, 22f);

            GameObject badgeGo = XingShuUIFactory.CreateUIObject("OpenHandDockButton", headerGo);
            RectTransform badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(1f, 0.5f);
            badgeRt.anchorMax = new Vector2(1f, 0.5f);
            badgeRt.pivot = new Vector2(1f, 0.5f);
            badgeRt.anchoredPosition = new Vector2(-24f, 0f);
            badgeRt.sizeDelta = new Vector2(130f, 32f);

            Sprite badgeSprite = XingShuUIAssetService.GetSprite("button_selected.png");
            Image badgeImg = badgeGo.AddComponent<Image>();
            badgeImg.sprite = badgeSprite;
            badgeImg.type = Image.Type.Sliced;
            badgeImg.color = XingShuUIAssetService.IsFallbackSprite(badgeSprite) ? new Color(0.15f, 0.18f, 0.24f, 0.85f) : Color.white;

            var openDock = badgeGo.AddComponent<Button>();
            openDock.targetGraphic = badgeImg;
            openDock.onClick.AddListener(() => HandCardDock.Toggle());
            Text badgeText = XingShuUIFactory.CreateText(badgeGo, "Text", "打开手牌悬浮窗", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            _dockButtonText = badgeText;
            RectTransform btRt = badgeText.rectTransform;
            btRt.anchorMin = Vector2.zero;
            btRt.anchorMax = Vector2.one;
            btRt.offsetMin = Vector2.zero;
            btRt.offsetMax = Vector2.zero;
        }

        private void BuildSwitchCard(GameObject parent)
        {
            GameObject cardGo = CreateCardContainer(parent, "SwitchCard", 148f);

            // Row 1: 实时手牌悬浮窗控制
            Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "实时手牌同步", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform ctRt = cardTitle.rectTransform;
            ctRt.anchorMin = new Vector2(0f, 1f);
            ctRt.anchorMax = new Vector2(0f, 1f);
            ctRt.pivot = new Vector2(0f, 1f);
            ctRt.anchoredPosition = new Vector2(24f, -16f);
            ctRt.sizeDelta = new Vector2(240f, 24f);

            _enableHintText = XingShuUIFactory.CreateText(cardGo, "HintText", "玩家栏手牌和独立悬浮窗共用同步数据；关闭同步会隐藏两种显示", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform htRt = _enableHintText.rectTransform;
            htRt.anchorMin = new Vector2(0f, 1f);
            htRt.anchorMax = new Vector2(0f, 1f);
            htRt.pivot = new Vector2(0f, 1f);
            htRt.anchoredPosition = new Vector2(24f, -42f);
            htRt.sizeDelta = new Vector2(460f, 20f);

            _enableToggle = XingShuUIFactory.CreateToggle(cardGo, "EnableToggle", "手牌同步", HandCardDisplayManager.IsEnabled, OnEnableToggleChanged);
            RectTransform etRt = _enableToggle.GetComponent<RectTransform>();
            etRt.anchorMin = new Vector2(1f, 1f);
            etRt.anchorMax = new Vector2(1f, 1f);
            etRt.pivot = new Vector2(1f, 1f);
            etRt.anchoredPosition = new Vector2(-24f, -22f);
            etRt.sizeDelta = new Vector2(150f, 32f);

            // Row 2: 进入观战自动开启偏好
            Text autoTitle = XingShuUIFactory.CreateText(cardGo, "AutoOpenTitle", "进入观战自动开启", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform atRt = autoTitle.rectTransform;
            atRt.anchorMin = new Vector2(0f, 1f);
            atRt.anchorMax = new Vector2(0f, 1f);
            atRt.pivot = new Vector2(0f, 1f);
            atRt.anchoredPosition = new Vector2(24f, -80f);
            atRt.sizeDelta = new Vector2(240f, 24f);

            _spectatorAutoOpenHintText = XingShuUIFactory.CreateText(cardGo, "AutoOpenHintText", "检测到加入新观战房间时自动启用实时手牌悬浮窗；对局中若手动关闭则当局保持关闭，下局观战自动恢复开启", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform ahtRt = _spectatorAutoOpenHintText.rectTransform;
            ahtRt.anchorMin = new Vector2(0f, 1f);
            ahtRt.anchorMax = new Vector2(0f, 1f);
            ahtRt.pivot = new Vector2(0f, 1f);
            ahtRt.anchoredPosition = new Vector2(24f, -106f);
            ahtRt.sizeDelta = new Vector2(460f, 20f);

            _spectatorAutoOpenToggle = XingShuUIFactory.CreateToggle(cardGo, "SpectatorAutoOpenToggle", "观战自动开启", HandCardDisplayManager.SpectatorAutoOpen, OnSpectatorAutoOpenToggleChanged);
            RectTransform satRt = _spectatorAutoOpenToggle.GetComponent<RectTransform>();
            satRt.anchorMin = new Vector2(1f, 1f);
            satRt.anchorMax = new Vector2(1f, 1f);
            satRt.pivot = new Vector2(1f, 1f);
            satRt.anchoredPosition = new Vector2(-24f, -86f);
            satRt.sizeDelta = new Vector2(150f, 32f);
        }

        private void BuildRosterCard(GameObject parent)
        {
            const float backAt = 162f;
            const float trayAt = backAt + PlaceHeight + 8f;
            var card = CreateCardContainer(parent, "RosterHandCard", trayAt + PlaceHeight + 6f);
            XingShuDetailLayout.Text(card.transform, "左侧玩家栏手牌", 24, 16, 320, 28, 16).fontStyle = FontStyle.Bold;
            XingShuDetailLayout.Text(card.transform, "在合作模式和观战中显示每位玩家的手牌。点击卡背可以展开或收起牌面，指向或按住牌面可以查看说明", 24, 50, 640, 22, 12, true);
            _rosterToggle = AddRosterToggle(card, "RosterHandToggle", "显示手牌", 0, 16, 150, HandCardRoster.Enabled,
                value => HandCardRoster.Enabled = value);
            var toggle = _rosterToggle.GetComponent<RectTransform>();
            toggle.anchorMin = toggle.anchorMax = toggle.pivot = new Vector2(1, 1);
            toggle.anchoredPosition = new Vector2(-24, -16);

            _rosterMergeToggle = AddRosterToggle(card, "RosterMergeSameToggle", "合并相同的牌 (×N)", 24, 82, 200, HandCardRoster.MergeSameCards,
                value => HandCardRoster.MergeSameCards = value);
            _rosterNamesToggle = AddRosterToggle(card, "RosterNamesToggle", "显示牌名", 240, 82, 130, HandCardRoster.ShowNames,
                value => HandCardRoster.ShowNames = value);
            _rosterAutoExpandToggle = AddRosterToggle(card, "RosterAutoExpandToggle", "开局自动展开其他玩家的手牌", 386, 82, 300, HandCardRoster.AutoExpandOnEnter,
                value => HandCardRoster.AutoExpandOnEnter = value);

            XingShuDetailLayout.Text(card.transform, "展开后自动收回", 24, 124, 150, 24, 13);
            GameObject collapseRow = XingShuUIFactory.CreateUIObject("RosterCollapsePresets", card);
            var crRt = collapseRow.GetComponent<RectTransform>();
            crRt.anchorMin = new Vector2(0, 1); crRt.anchorMax = new Vector2(1, 1); crRt.pivot = new Vector2(.5f, 1);
            crRt.anchoredPosition = new Vector2(72, -120); crRt.sizeDelta = new Vector2(-192, 30);
            HorizontalLayoutGroup crHlg = collapseRow.AddComponent<HorizontalLayoutGroup>();
            crHlg.spacing = 8f;
            crHlg.childControlWidth = true;
            crHlg.childControlHeight = true;
            crHlg.childForceExpandWidth = true;
            crHlg.childForceExpandHeight = true;
            Sprite collapseBtnSprite = XingShuUIAssetService.GetSprite("button_secondary.png");
            for (int i = 0; i < ROSTER_COLLAPSE_PRESETS.Length; i++)
            {
                int sec = ROSTER_COLLAPSE_PRESETS[i];
                Button cbtn = XingShuUIFactory.CreateButton(collapseRow, "CollapsePreset_" + sec, ROSTER_COLLAPSE_LABELS[i],
                    collapseBtnSprite,
                    XingShuUIAssetService.IsFallbackSprite(collapseBtnSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.SecondaryText,
                    () => { HandCardRoster.AutoCollapseSeconds = sec; UpdateRosterCollapsePresetHighlight(sec); }, 12);
                _rosterCollapseButtons.Add(cbtn);
                _rosterCollapseImages.Add(cbtn.GetComponent<Image>());
                _rosterCollapseTexts.Add(cbtn.GetComponentInChildren<Text>());
            }
            UpdateRosterCollapsePresetHighlight(HandCardRoster.AutoCollapseSeconds);

            _rosterBackPlace = AddRosterPlace(card, "RosterBack", "卡背和手牌张数", "卡背", PanelPlace.Hand, backAt);
            _rosterTrayPlace = AddRosterPlace(card, "RosterTray", "展开的牌面（跟随卡背移动）", "展开的牌面", PanelPlace.Tray, trayAt);
        }

        private const float PlaceTitle = 28f, PlaceHeight = PlaceTitle + XingShuPanelPlaceRows.Height;

        // A box of its own keeps the rows below their title on a phone.
        private static XingShuPanelPlaceRows AddRosterPlace(GameObject card, string id, string title, string part, PanelPlace place, float top)
        {
            GameObject box = XingShuUIFactory.CreateUIObject(id + "Place", card);
            // The rows have a margin of 20, the cards of this page one of 24.
            XingShuViewCardHelper.PlaceStretchTop(box.GetComponent<RectTransform>(), top, PlaceHeight, 8f);
            XingShuDetailLayout.Text(box.transform, title, 20, 0, 480, 22, 13).fontStyle = FontStyle.Bold;
            return new XingShuPanelPlaceRows(box, id, part, place, PlaceTitle);
        }

        private Toggle AddRosterToggle(GameObject card, string id, string label, float x, float y, float width, bool value, Action<bool> changed)
        {
            Toggle toggle = XingShuUIFactory.CreateToggle(card, id, label, value, on => { if (!_suppressCallbacks) changed(on); });
            XingShuViewCardHelper.PlaceTopLeft(toggle.GetComponent<RectTransform>(), new Vector2(x, -y), new Vector2(width, 30f));
            return toggle;
        }

        private void BuildCardScaleCard(GameObject parent)
        {
            GameObject cardGo = CreateCardContainer(parent, "CardScaleCard", 148f);

            Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "独立手牌悬浮窗大小（40%–120%）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform ctRt = cardTitle.rectTransform;
            ctRt.anchorMin = new Vector2(0f, 1f);
            ctRt.anchorMax = new Vector2(0f, 1f);
            ctRt.pivot = new Vector2(0f, 1f);
            ctRt.anchoredPosition = new Vector2(24f, -16f);
            ctRt.sizeDelta = new Vector2(360f, 24f);

            _scaleValueText = XingShuUIFactory.CreateText(cardGo, "ScaleValueText", $"{HandCardDock.Scale:P0}", 16, XingShuUITheme.NumericAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            RectTransform svtRt = _scaleValueText.rectTransform;
            svtRt.anchorMin = new Vector2(1f, 1f);
            svtRt.anchorMax = new Vector2(1f, 1f);
            svtRt.pivot = new Vector2(1f, 1f);
            svtRt.anchoredPosition = new Vector2(-24f, -16f);
            svtRt.sizeDelta = new Vector2(100f, 24f);

            _scaleSlider = XingShuUIFactory.CreateSlider(cardGo, "ScaleSlider", HandCardDock.MinScale, HandCardDock.MaxScale, HandCardDock.Scale, OnScaleSliderChanged);
            RectTransform ssRt = _scaleSlider.GetComponent<RectTransform>();
            ssRt.anchorMin = new Vector2(0f, 1f);
            ssRt.anchorMax = new Vector2(1f, 1f);
            ssRt.pivot = new Vector2(0.5f, 1f);
            ssRt.anchoredPosition = new Vector2(0f, -50f);
            ssRt.sizeDelta = new Vector2(-48f, 28f);
            _afterScalePeek = _peek.After(_scaleSlider, cardTitle, _scaleValueText);

            // 整体缩放同步影响窗口、按钮和卡牌。
            GameObject presetsGo = XingShuUIFactory.CreateUIObject("ScalePresets", cardGo);
            RectTransform prt = presetsGo.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.anchoredPosition = new Vector2(0f, 16f);
            prt.sizeDelta = new Vector2(-48f, 36f);

            HorizontalLayoutGroup hlg = presetsGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Action afterScalePresets = null;
            Sprite btnSecSprite = XingShuUIAssetService.GetSprite("button_secondary.png");
            for (int i = 0; i < SCALE_PRESETS.Length; i++)
            {
                int index = i;
                float targetScale = SCALE_PRESETS[i];
                string label = SCALE_PRESET_LABELS[i];

                Button btn = XingShuUIFactory.CreateButton(presetsGo, $"Preset_{index}", label,
                    btnSecSprite,
                    XingShuUIAssetService.IsFallbackSprite(btnSecSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.SecondaryText,
                    delegate
                    {
                        HandCardDock.Scale = targetScale;
                        afterScalePresets?.Invoke();
                    }, 14);

                _scalePresetButtons.Add(btn);
                _scalePresetImages.Add(btn.GetComponent<Image>());
                _scalePresetTexts.Add(btn.GetComponentInChildren<Text>());
            }
            afterScalePresets = _peek.After(presetsGo.transform, cardTitle, _scaleValueText);
        }

        private void BuildPlayBtnSizeCard(GameObject parent)
        {
            GameObject cardGo = CreateCardContainer(parent, "PlayBtnSizeCard", 148f);

            Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "播放标识大小 (Play Button Size)", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform ctRt = cardTitle.rectTransform;
            ctRt.anchorMin = new Vector2(0f, 1f);
            ctRt.anchorMax = new Vector2(0f, 1f);
            ctRt.pivot = new Vector2(0f, 1f);
            ctRt.anchoredPosition = new Vector2(24f, -16f);
            ctRt.sizeDelta = new Vector2(300f, 24f);

            _btnSizeValueText = XingShuUIFactory.CreateText(cardGo, "BtnSizeValueText", $"{HandCardDisplayManager.PlayBtnSize:F0} px", 16, XingShuUITheme.NumericAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            RectTransform bsvtRt = _btnSizeValueText.rectTransform;
            bsvtRt.anchorMin = new Vector2(1f, 1f);
            bsvtRt.anchorMax = new Vector2(1f, 1f);
            bsvtRt.pivot = new Vector2(1f, 1f);
            bsvtRt.anchoredPosition = new Vector2(-24f, -16f);
            bsvtRt.sizeDelta = new Vector2(100f, 24f);

            _btnSizeSlider = XingShuUIFactory.CreateSlider(cardGo, "BtnSizeSlider", 16f, 200f, HandCardDisplayManager.PlayBtnSize, OnBtnSizeSliderChanged);
            RectTransform bssRt = _btnSizeSlider.GetComponent<RectTransform>();
            bssRt.anchorMin = new Vector2(0f, 1f);
            bssRt.anchorMax = new Vector2(1f, 1f);
            bssRt.pivot = new Vector2(0.5f, 1f);
            bssRt.anchoredPosition = new Vector2(0f, -50f);
            bssRt.sizeDelta = new Vector2(-48f, 28f);
            _afterBtnSizePeek = _peek.After(_btnSizeSlider, cardTitle, _btnSizeValueText);

            // 预设按钮行 (20px, 24px, 36px, 60px, 100px)
            GameObject presetsGo = XingShuUIFactory.CreateUIObject("BtnSizePresets", cardGo);
            RectTransform prt = presetsGo.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.anchoredPosition = new Vector2(0f, 16f);
            prt.sizeDelta = new Vector2(-48f, 36f);

            HorizontalLayoutGroup hlg = presetsGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Action afterBtnPresets = null;
            Sprite btnSecSprite = XingShuUIAssetService.GetSprite("button_secondary.png");
            for (int i = 0; i < BTN_SIZE_PRESETS.Length; i++)
            {
                int index = i;
                float targetSize = BTN_SIZE_PRESETS[i];
                string label = BTN_SIZE_PRESET_LABELS[i];

                Button btn = XingShuUIFactory.CreateButton(presetsGo, $"BtnPreset_{index}", label,
                    btnSecSprite,
                    XingShuUIAssetService.IsFallbackSprite(btnSecSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.SecondaryText,
                    delegate
                    {
                        HandCardDisplayManager.PlayBtnSize = targetSize;
                        afterBtnPresets?.Invoke();
                    }, 13);

                _btnSizePresetButtons.Add(btn);
                _btnSizePresetImages.Add(btn.GetComponent<Image>());
                _btnSizePresetTexts.Add(btn.GetComponentInChildren<Text>());
            }
            afterBtnPresets = _peek.After(presetsGo.transform, cardTitle, _btnSizeValueText);
        }

        private void BuildSyncStatusCard(GameObject parent)
        {
            GameObject cardGo = CreateCardContainer(parent, "SyncStatusCard", 154f);

            Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "战局同步与状态反馈", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform ctRt = cardTitle.rectTransform;
            ctRt.anchorMin = new Vector2(0f, 1f);
            ctRt.anchorMax = new Vector2(0f, 1f);
            ctRt.pivot = new Vector2(0f, 1f);
            ctRt.anchoredPosition = new Vector2(24f, -16f);
            ctRt.sizeDelta = new Vector2(240f, 24f);

            // 状态指示文本
            _syncStatusText = XingShuUIFactory.CreateText(cardGo, "SyncStatusText", "状态检测中...", 14, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            RectTransform sstRt = _syncStatusText.rectTransform;
            sstRt.anchorMin = new Vector2(0f, 1f);
            sstRt.anchorMax = new Vector2(1f, 1f);
            sstRt.pivot = new Vector2(0f, 1f);
            sstRt.anchoredPosition = new Vector2(24f, -48f);
            sstRt.sizeDelta = new Vector2(-48f, 22f);

            // 服务端最近报文
            _serverResponseText = XingShuUIFactory.CreateText(cardGo, "ServerResponseText", "服务端报文: 无", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform srtRt = _serverResponseText.rectTransform;
            srtRt.anchorMin = new Vector2(0f, 1f);
            srtRt.anchorMax = new Vector2(1f, 1f);
            srtRt.pivot = new Vector2(0f, 1f);
            srtRt.anchoredPosition = new Vector2(24f, -74f);
            srtRt.sizeDelta = new Vector2(-48f, 20f);

            // 手动同步按钮
            Sprite btnSecSprite = XingShuUIAssetService.GetSprite("button_secondary.png");
            _syncButton = XingShuUIFactory.CreateButton(cardGo, "ManualSyncButton", "🔄 手动同步房间手牌",
                btnSecSprite,
                XingShuUIAssetService.IsFallbackSprite(btnSecSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                XingShuUITheme.SecondaryText,
                OnManualSyncClicked, 14);

            _syncButtonImage = _syncButton.GetComponent<Image>();
            _syncButtonText = _syncButton.GetComponentInChildren<Text>();
            RectTransform sbrt = _syncButton.GetComponent<RectTransform>();
            sbrt.anchorMin = new Vector2(0f, 0f);
            sbrt.anchorMax = new Vector2(0f, 0f);
            sbrt.pivot = new Vector2(0f, 0f);
            sbrt.anchoredPosition = new Vector2(24f, 14f);
            sbrt.sizeDelta = new Vector2(200f, 36f);
        }

        private void BuildPlayersHandCard(GameObject parent)
        {
            GameObject cardGo = CreateCardContainer(parent, "PlayersHandCard", 220f);
            _playersCardLayoutElement = cardGo.GetComponent<LayoutElement>();

            _playersHeaderLabel = XingShuUIFactory.CreateText(cardGo, "PlayersHeaderLabel", "当前战局玩家手牌状态 (0 人)", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform phlRt = _playersHeaderLabel.rectTransform;
            phlRt.anchorMin = new Vector2(0f, 1f);
            phlRt.anchorMax = new Vector2(1f, 1f);
            phlRt.pivot = new Vector2(0f, 1f);
            phlRt.anchoredPosition = new Vector2(24f, -16f);
            phlRt.sizeDelta = new Vector2(-48f, 24f);

            _playersListText = XingShuUIFactory.CreateText(cardGo, "PlayersListText", "(当前未在支持的战局中，无活跃玩家手牌监控数据)", 13, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            RectTransform pltRt = _playersListText.rectTransform;
            pltRt.anchorMin = new Vector2(0f, 0f);
            pltRt.anchorMax = new Vector2(1f, 1f);
            pltRt.pivot = new Vector2(0.5f, 1f);
            pltRt.anchoredPosition = Vector2.zero;
            pltRt.offsetMin = new Vector2(24f, 16f);
            pltRt.offsetMax = new Vector2(-24f, -48f);
        }

        private void OnEnableToggleChanged(bool val)
        {
            if (_suppressCallbacks) return;
            HandCardDisplayManager.IsEnabled = val;
            if (val && XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession())
            {
                HandCardDisplayManager.RefreshAllWidgets();
            }
        }

        private void OnSpectatorAutoOpenToggleChanged(bool val)
        {
            if (_suppressCallbacks) return;
            HandCardDisplayManager.SpectatorAutoOpen = val;
        }

        private void OnScaleSliderChanged(float val)
        {
            if (_suppressCallbacks) return;
            HandCardDock.Scale = val;
            _afterScalePeek?.Invoke();
        }

        private void OnBtnSizeSliderChanged(float val)
        {
            if (_suppressCallbacks) return;
            HandCardDisplayManager.PlayBtnSize = val;
            _afterBtnSizePeek?.Invoke();
        }

        private void OnManualSyncClicked()
        {
            try
            {
                XingShu.Runtime.XingShuRuntimeHost.Instance?.CheckAndEmitIdentityUpdate(force: true);
                XingShu.Runtime.XingShuRuntimeHost.Instance?.EvaluateAndPublishMatchContext(force: true);
            }
            catch { }
            if (XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession())
            {
                HandCardDisplayManager.MarkOverlayDirty("ManualSyncGUI");
                HandCardDisplayManager.RefreshAllWidgets();
                return;
            }
            if (HandCardDisplayManager.IsPVEMode())
            {
                HandCardDisplayManager.MarkOverlayDirty("ManualSyncPVE");
                HandCardDisplayManager.TriggerFetchCards("ManualGUI");
            }
        }

        /// <summary>
        /// 每帧由 XingShuUICenter.Update() 驱动同步，投影底层状态
        /// 具备变化检测机制，无变更时执行 0 次 UI 写入与 0 GC 分配
        /// </summary>
        internal void UpdateSync()
        {
#if !XINGSHU_ANDROID_PREVIEW
            if (_streamPrivacyStatus != null && _streamPrivacyStatus.text != StreamPrivacyHands.Status)
                _streamPrivacyStatus.text = StreamPrivacyHands.Status;
#endif
#if XINGSHU_ANDROID_PREVIEW
            if (_cloudHandStatus.text != XingShu.Runtime.AndroidCloudHands.Status)
                _cloudHandStatus.text = XingShu.Runtime.AndroidCloudHands.Status;
            if (_cloudHandButton.text != XingShu.Runtime.AndroidCloudHands.ButtonLabel)
                _cloudHandButton.text = XingShu.Runtime.AndroidCloudHands.ButtonLabel;
            if (_disconnectCloudHands.gameObject.activeSelf != XingShu.Runtime.AndroidCloudHands.CanDisconnect)
                _disconnectCloudHands.gameObject.SetActive(XingShu.Runtime.AndroidCloudHands.CanDisconnect);
            bool showSecondary = XingShu.Runtime.AndroidCloudHands.ShowSecondaryButton;
            if (_copyCloudHandButton.gameObject.activeSelf != showSecondary)
            {
                _copyCloudHandButton.gameObject.SetActive(showSecondary);
            }
            string secLabel = XingShu.Runtime.AndroidCloudHands.SecondaryButtonLabel;
            if (showSecondary && _copyCloudHandLabel.text != secLabel)
                _copyCloudHandLabel.text = secLabel;
#endif
            bool curEnabled = HandCardDisplayManager.IsEnabled;
            _suppressCallbacks = true;
            if (_rosterToggle != null && _rosterToggle.isOn != HandCardRoster.Enabled) _rosterToggle.isOn = HandCardRoster.Enabled;
            if (_rosterMergeToggle != null && _rosterMergeToggle.isOn != HandCardRoster.MergeSameCards) _rosterMergeToggle.isOn = HandCardRoster.MergeSameCards;
            if (_rosterNamesToggle != null && _rosterNamesToggle.isOn != HandCardRoster.ShowNames) _rosterNamesToggle.isOn = HandCardRoster.ShowNames;
            if (_rosterAutoExpandToggle != null && _rosterAutoExpandToggle.isOn != HandCardRoster.AutoExpandOnEnter) _rosterAutoExpandToggle.isOn = HandCardRoster.AutoExpandOnEnter;
            _suppressCallbacks = false;
            UpdateRosterCollapsePresetHighlight(HandCardRoster.AutoCollapseSeconds);
            _rosterBackPlace.Sync();
            _rosterTrayPlace.Sync();
            bool curSpectatorAutoOpen = HandCardDisplayManager.SpectatorAutoOpen;
            float curScale = HandCardDock.Scale;
            float curBtnSize = HandCardDisplayManager.PlayBtnSize;
            bool curNeedFetch = HandCardDisplayManager.NeedFetchFromServer;
            bool curActiveDisplay = HandCardDock.IsOpen || HandCardRoster.HasExpanded;
            if (_dockButtonText != null)
            {
                string dockLabel = StreamPrivacyHands.Enabled ? "已切换到私密手牌" :
                    HandCardDock.IsOpen ? "收起手牌悬浮窗" : "打开手牌悬浮窗";
                if (_dockButtonText.text != dockLabel)
                {
                    _dockButtonText.text = dockLabel;
                    _dockButtonText.GetComponentInParent<Button>().interactable = !StreamPrivacyHands.Enabled;
                }
            }
            bool curPveMode = HandCardDisplayManager.IsPVEMode();
            bool curSpectatorMode = XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();
            HandTruthSourceMode curTruthMode = HandTruthSource.CurrentMode;
            bool privateHands = StreamPrivacyHands.Enabled;
            if (_serverResponseText != null && _serverResponseText.enabled == privateHands)
                _serverResponseText.enabled = !privateHands;
            string curResponse = privateHands ? "" : HandCardDisplayManager.LastServerResponseText ?? "";
            var playerHands = HandCardDisplayManager.PlayerHands;

            // Roster Invariant Filter: Strictly constrain playerHands to the active authoritative room roster
            var truthPids = HandTruthSource.GetActiveRoomPlayerIds();
            if (truthPids != null && truthPids.Count > 0)
            {
                var filtered = new Dictionary<long, TrackedPlayerHand>();
                if (playerHands != null)
                {
                    foreach (var kvp in playerHands)
                    {
                        if (truthPids.Contains(kvp.Key))
                        {
                            filtered[kvp.Key] = kvp.Value;
                        }
                    }
                }
                playerHands = filtered;
            }
            else if (curSpectatorMode)
            {
                var validPids = XingShu.Spectator.SpectatorStateStore.GetCurrentRoomPlayerIds();
                var filtered = new Dictionary<long, TrackedPlayerHand>();
                if (playerHands != null)
                {
                    foreach (var kvp in playerHands)
                    {
                        if (validPids.Contains(kvp.Key))
                        {
                            filtered[kvp.Key] = kvp.Value;
                        }
                    }
                }
                playerHands = filtered;
            }
            int curPlayersCount = playerHands != null ? playerHands.Count : 0;

            // 1. 同步开关状态
            if (_lastObservedEnabled != curEnabled)
            {
                _lastObservedEnabled = curEnabled;
                _suppressCallbacks = true;
                if (_enableToggle != null)
                {
                    _enableToggle.isOn = curEnabled;
                }
                _suppressCallbacks = false;
            }

            // 1b. 同步进入观战自动开启偏好
            if (_lastObservedSpectatorAutoOpen != curSpectatorAutoOpen)
            {
                _lastObservedSpectatorAutoOpen = curSpectatorAutoOpen;
                _suppressCallbacks = true;
                if (_spectatorAutoOpenToggle != null)
                {
                    _spectatorAutoOpenToggle.isOn = curSpectatorAutoOpen;
                }
                _suppressCallbacks = false;
            }

            // 2. 同步卡牌缩放
            if (Mathf.Abs(_lastObservedScale - curScale) > 0.005f)
            {
                _lastObservedScale = curScale;
                _suppressCallbacks = true;
                if (_scaleSlider != null)
                {
                    _scaleSlider.value = curScale;
                }
                if (_scaleValueText != null)
                {
                    _scaleValueText.text = $"{curScale:P0}";
                }
                UpdateScalePresetHighlight(curScale);
                _suppressCallbacks = false;
            }

            // 3. 同步按钮尺寸
            if (Mathf.Abs(_lastObservedBtnSize - curBtnSize) > 0.1f)
            {
                _lastObservedBtnSize = curBtnSize;
                _suppressCallbacks = true;
                if (_btnSizeSlider != null)
                {
                    _btnSizeSlider.value = curBtnSize;
                }
                if (_btnSizeValueText != null)
                {
                    _btnSizeValueText.text = $"{curBtnSize:F0} px";
                }
                UpdateBtnSizePresetHighlight(curBtnSize);
                _suppressCallbacks = false;
            }

            // 4. 同步状态指示与同步按钮状态
#if !XINGSHU_ANDROID_PREVIEW
            bool hubLinked = XingShu.Bridge.XingShuBridgeClient.Instance.IsHandshakeComplete;
            string hubPlat = XingShu.Bridge.XingShuBridgeClient.DetectPlatform();
            long hubUid = XingShu.Runtime.XingShuRuntimeHost.CurrentLocalPlayerId;
            var curCloudDiag = HandTruthSource.GetActiveCloudHandStatus(HandSessionLifecycle.ActiveRoomId(), out int curPoolW, out int curPoolT);
            string curBridgeSummary = string.Concat(hubLinked ? "1" : "0", "|", hubPlat, "|", hubUid, "|", (int)curCloudDiag, "|", curPoolW, "/", curPoolT);
#else
            string curBridgeSummary = "";
#endif
            bool curGlass = XingShuGlassSkin.IsActive;
            if (_lastObservedNeedFetch != curNeedFetch ||
                _lastObservedActiveDisplay != curActiveDisplay ||
                _lastObservedPveMode != curPveMode ||
                _lastObservedSpectatorMode != curSpectatorMode ||
                _lastObservedTruthMode != curTruthMode ||
                _lastObservedResponse != curResponse ||
                _lastObservedBridgeSummary != curBridgeSummary ||
                _lastObservedGlass != curGlass ||
                _lastObservedEnabled != curEnabled)
            {
                _lastObservedNeedFetch = curNeedFetch;
                _lastObservedActiveDisplay = curActiveDisplay;
                _lastObservedPveMode = curPveMode;
                _lastObservedSpectatorMode = curSpectatorMode;
                _lastObservedTruthMode = curTruthMode;
                _lastObservedResponse = curResponse;
                _lastObservedBridgeSummary = curBridgeSummary;
                _lastObservedGlass = curGlass;

                if (_syncStatusText != null)
                {
                    string cOk = curGlass ? "#5CE2B0" : "#087059";
                    string cMuted = curGlass ? "#9FB2CA" : "#64748B";
                    string cWarn = curGlass ? "#FCD34D" : "#B45309";
                    string cCyan = curGlass ? "#67E8F9" : "#0369A1";
                    string cPurple = curGlass ? "#C4B5FD" : "#7E22CE";

                    string overlayTag = curEnabled
                        ? $"<color={cOk}>同步已启用</color>"
                        : $"<color={cMuted}>同步已关闭</color>";
                    string fetchTag = curNeedFetch ? $"<color={cWarn}>🟡 存在变动</color>" : $"<color={cOk}>🟢 最新</color>";
                    string displayTag = curActiveDisplay ? $"<color={cCyan}>详情挂件已开启</color>" : $"<color={cMuted}>详情挂件已收起</color>";
                    string envTag;
                    if (curTruthMode == HandTruthSourceMode.LOCAL_SPECTATOR || curSpectatorMode)
                    {
                        var (rId, epoch, seq) = XingShu.Spectator.SpectatorStateStore.GetSessionInfo();
                        envTag = $"<color={cCyan}>👁️ 官方观战 (房号: {rId})</color>";
                    }
                    else if (curTruthMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR)
                    {
                        var snap = HandTruthSource.CurrentSnapshot;
                        envTag = $"<color={cPurple}>🪞 观战镜像 (房号: {snap?.RoomId})</color>";
                    }
                    else if (curTruthMode == HandTruthSourceMode.LOCAL_PVE_AUTHORITATIVE || curPveMode)
                    {
                        envTag = $"<color={cOk}>🎮 PVE 战斗中</color>";
                    }
                    else
                    {
                        envTag = $"<color={cMuted}>⏸ 未在支持局内</color>";
                    }
#if !XINGSHU_ANDROID_PREVIEW
                    string hubTag = hubLinked
                        ? $"<color={cOk}>🟢 已连启动器 ({hubPlat}{(hubUid > 0 ? " · UID " + hubUid : "")})</color>"
                        : $"<color={cWarn}>🔴 未连桌面启动器</color>";
                    _syncStatusText.text = $"[{overlayTag}]  [{hubTag}]  [挂件: {displayTag}]  [{envTag}]";
#else
                    _syncStatusText.text = $"[显示: {overlayTag}]  [待拉取: {fetchTag}]  [挂件: {displayTag}]  [环境: {envTag}]";
#endif
                }

                if (_serverResponseText != null)
                {
                    var snap = HandTruthSource.CurrentSnapshot;
                    if (curTruthMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR)
                    {
                        _serverResponseText.text = $"<b>星枢观战镜像:</b> {snap?.GetSourceDescription()}, Epoch={snap?.Epoch}, Seq={snap?.Sequence}, 玩家数={snap?.TotalPlayers}";
                    }
                    else if (curSpectatorMode)
                    {
                        var (rId, epoch, seq) = XingShu.Spectator.SpectatorStateStore.GetSessionInfo();
                        _serverResponseText.text = $"<b>观战状态仓:</b> RoomId={rId}, Epoch={epoch}, Seq={seq}, 玩家数={XingShu.Spectator.SpectatorStateStore.RoomPlayers}";
                    }
#if !XINGSHU_ANDROID_PREVIEW
                    else if (!hubLinked)
                    {
                        _serverResponseText.text = "<b>启动器联动:</b> 未连接到星枢桌面启动器。请保持星枢 Hub 运行并在「游戏账号」页登录游戏账号以同步队友手牌。";
                    }
                    else if (curCloudDiag != XingShu.Runtime.CloudHandDiagnosticState.None)
                    {
                        string diagText = XingShu.Runtime.MobileCloudPollPolicy.DescribeStatusForUi(
                            curCloudDiag, HandTruthSource.AllTeammatesBotInActiveRoom(), curPoolW, curPoolT);
                        _serverResponseText.text = $"<b>启动器云端手牌:</b> {diagText}";
                    }
#endif
                    else if (curTruthMode == HandTruthSourceMode.LOCAL_PVE_AUTHORITATIVE)
                    {
                        _serverResponseText.text = $"<b>本地PVE真相源:</b> {snap?.GetSourceDescription()}, 玩家数={snap?.TotalPlayers}";
                    }
                    else if (string.IsNullOrEmpty(curResponse))
                    {
                        _serverResponseText.text = "服务端最近报文: 暂无报文";
                    }
                    else
                    {
                        _serverResponseText.text = $"<b>服务端最近报文:</b> {curResponse}";
                    }
                }

                if (_syncButton != null)
                {
                    bool isSupported = (curPveMode || curSpectatorMode || curTruthMode != HandTruthSourceMode.None);
                    _syncButton.interactable = isSupported;
                    if (_syncButtonImage != null && !curGlass)
                    {
                        _syncButtonImage.color = isSupported ? Color.white : new Color(0.4f, 0.4f, 0.4f, 0.6f);
                    }
                    if (_syncButtonText != null)
                    {
                        _syncButtonText.color = curGlass
                            ? (isSupported ? XingShuGlassSkin.TextPrimary : XingShuGlassSkin.TextMuted)
                            : (isSupported ? XingShuUITheme.PrimaryText : XingShuUITheme.SecondaryText);
                    }
                }
            }

            // 5. 同步战局玩家手牌列表
            UpdatePlayerHandsProjection(playerHands, curPlayersCount);
        }

        private void UpdatePlayerHandsProjection(IReadOnlyDictionary<long, TrackedPlayerHand> playerHands, int curPlayersCount)
        {
            if (StreamPrivacyHands.Enabled)
            {
                _lastObservedPlayersCount = -1;
                if (_playersListText != null && _playersListText.text != "直播隐私模式已开启，请在独立窗口查看手牌。")
                {
                    _playersHeaderLabel.text = "当前战局玩家手牌状态";
                    _playersListText.text = "直播隐私模式已开启，请在独立窗口查看手牌。";
                }
                return;
            }
            if (playerHands == null || curPlayersCount == 0)
            {
                if (_lastObservedPlayersCount != 0)
                {
                    _lastObservedPlayersCount = 0;
                    _lastObservedHandsSignature = "";
                    if (_playersHeaderLabel != null)
                    {
                        _playersHeaderLabel.text = "当前战局玩家手牌状态 (0 人)";
                    }
                    if (_playersListText != null)
                    {
                        _playersListText.text = "(当前未在支持的战局中，无活跃玩家手牌监控数据)";
                    }
                    if (_playersCardLayoutElement != null && !XingShuMobileUIHelper.IsMobile)
                    {
                        _playersCardLayoutElement.preferredHeight = 120f;
                        _playersCardLayoutElement.minHeight = 120f;
                    }
                }
                return;
            }

            // 计算简要指纹以避免每帧字符串重构
            StringBuilder sbSig = new StringBuilder();
            foreach (var kvp in playerHands)
            {
                TrackedPlayerHand h = kvp.Value;
                if (h != null)
                {
                    sbSig.Append(h.PlayerId).Append(':').Append(h.SyncState).Append(':').Append(h.Cards.Count).Append(':').Append(h.MaskedHandCount).Append(';');
                }
            }
            string curSig = sbSig.ToString();

            if (_lastObservedPlayersCount == curPlayersCount && _lastObservedHandsSignature == curSig)
            {
                return; // 无数据变更，0 写入
            }

            _lastObservedPlayersCount = curPlayersCount;
            _lastObservedHandsSignature = curSig;

            if (_playersHeaderLabel != null)
            {
                _playersHeaderLabel.text = $"当前战局玩家手牌状态 ({curPlayersCount} 人):";
            }

            StringBuilder sb = new StringBuilder();
            foreach (var kvp in playerHands)
            {
                TrackedPlayerHand h = kvp.Value;
                if (h == null) continue;

                string statusTag = h.IsBot ? "<color=#00e5ff>[🤖Bot]</color>" :
                    ((h.SyncState == HandSyncState.Latest) ? "<color=#10b981>[🟢最新]</color>" :
                    ((h.SyncState == HandSyncState.Pending) ? "<color=#f59e0b>[🟡待更新]</color>" :
                    "<color=#94a3b8>[⚪仅数量]</color>"));

                int knownCount = 0;
                int unknownCount = 0;
                StringBuilder cardsDesc = new StringBuilder();

                for (int i = 0; i < h.Cards.Count; i++)
                {
                    TrackedCard tc = h.Cards[i];
                    if (tc != null && tc.CardId > 0)
                    {
                        knownCount++;
                        string cardDisplay = CardRegistryGenerated.FormatCardDisplay(tc.CardId);
                        if (tc.BattleCost > 0)
                        {
                            cardsDesc.Append($"[{cardDisplay} 费:{tc.BattleCost}] ");
                        }
                        else
                        {
                            cardsDesc.Append($"[{cardDisplay}] ");
                        }
                    }
                    else
                    {
                        unknownCount++;
                    }
                }

                int totalCount = Math.Max(h.Cards.Count, h.MaskedHandCount);
                string displayText;
                if (knownCount > 0 && unknownCount == 0 && h.MaskedHandCount <= knownCount)
                {
                    displayText = $"{knownCount} 张已识别: {cardsDesc}";
                }
                else if (knownCount > 0)
                {
                    int remainingMasked = Math.Max(unknownCount, h.MaskedHandCount - knownCount);
                    string pendingReason = HandTruthSource.GetPendingHandReason();
                    displayText = $"{knownCount} 张已识别: {cardsDesc}+ <color=#f59e0b>[{pendingReason}]</color> <color=#94a3b8>(另持有 {remainingMasked} 张)</color>";
                }
                else if (totalCount > 0)
                {
                    string pendingReason = HandTruthSource.GetPendingHandReason();
                    displayText = $"<color=#f59e0b>[{pendingReason}]</color> <color=#94a3b8>(持有 {totalCount} 张)</color>";
                }
                else
                {
                    displayText = "无手牌 (0 张)";
                }

                sb.AppendLine($"• {statusTag} 玩家 {h.PlayerName} / {h.PlayerId} (Slot={h.Slot}) [手牌: {totalCount}张]: {displayText}");
            }

            if (_playersListText != null)
            {
                _playersListText.text = sb.ToString();
            }

            // 动态调节卡片高度以容纳玩家行
            float targetHeight = Mathf.Max(140f, 60f + (curPlayersCount * 42f));
            if (_playersCardLayoutElement != null && !XingShuMobileUIHelper.IsMobile)
            {
                _playersCardLayoutElement.preferredHeight = targetHeight;
                _playersCardLayoutElement.minHeight = targetHeight;
            }
        }

        private void UpdateScalePresetHighlight(float currentScale)
        {
            for (int i = 0; i < _scalePresetButtons.Count; i++)
            {
                if (i >= SCALE_PRESETS.Length) break;
                bool isSelected = Mathf.Abs(SCALE_PRESETS[i] - currentScale) < 0.05f;
                Image img = i < _scalePresetImages.Count ? _scalePresetImages[i] : null;
                Text txt = i < _scalePresetTexts.Count ? _scalePresetTexts[i] : null;
                XingShuGlassSkin.ApplySelectableButton(img, txt, isSelected);
                if (txt != null && !XingShuGlassSkin.IsActive)
                {
                    txt.color = isSelected ? XingShuUITheme.PrimaryText : XingShuUITheme.SecondaryText;
                    txt.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                }
            }
        }

        private void UpdateRosterCollapsePresetHighlight(int currentSeconds)
        {
            for (int i = 0; i < _rosterCollapseButtons.Count; i++)
            {
                if (i >= ROSTER_COLLAPSE_PRESETS.Length) break;
                bool isSelected = ROSTER_COLLAPSE_PRESETS[i] == currentSeconds;
                Image img = i < _rosterCollapseImages.Count ? _rosterCollapseImages[i] : null;
                Text txt = i < _rosterCollapseTexts.Count ? _rosterCollapseTexts[i] : null;
                XingShuGlassSkin.ApplySelectableButton(img, txt, isSelected);
                if (txt != null && !XingShuGlassSkin.IsActive)
                {
                    txt.color = isSelected ? XingShuUITheme.PrimaryText : XingShuUITheme.SecondaryText;
                    txt.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                }
            }
        }

        private void UpdateBtnSizePresetHighlight(float currentSize)
        {
            for (int i = 0; i < _btnSizePresetButtons.Count; i++)
            {
                if (i >= BTN_SIZE_PRESETS.Length) break;
                bool isSelected = Mathf.Abs(BTN_SIZE_PRESETS[i] - currentSize) < 1.0f;
                Image img = i < _btnSizePresetImages.Count ? _btnSizePresetImages[i] : null;
                Text txt = i < _btnSizePresetTexts.Count ? _btnSizePresetTexts[i] : null;
                XingShuGlassSkin.ApplySelectableButton(img, txt, isSelected);
                if (txt != null && !XingShuGlassSkin.IsActive)
                {
                    txt.color = isSelected ? XingShuUITheme.PrimaryText : XingShuUITheme.SecondaryText;
                    txt.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                }
            }
        }
    }
}
