using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    internal sealed class XingShuBattleStatsView
    {
        private static string StatsBgKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidBackground : XingShuConfigKeys.StatsWidgetPcBackground;
        private static string StatsTextKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidText : XingShuConfigKeys.StatsWidgetPcText;
        private static string StatsScaleKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidScale : XingShuConfigKeys.StatsWidgetPcScale;
        private static float StatsScaleDefault => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidScaleDefault : XingShuConfigKeys.StatsWidgetScaleDefault;
        private static string StatsLockKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidLock : XingShuConfigKeys.StatsWidgetPcLock;
        private static string StatsXKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidX : XingShuConfigKeys.StatsWidgetPcX;
        private static string StatsYKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidY : XingShuConfigKeys.StatsWidgetPcY;

        private readonly struct ColorPreset
        {
            internal readonly string Name;
            internal readonly string Hex;
            internal ColorPreset(string name, string hex) { Name = name; Hex = hex; }
        }

        private readonly GameObject _root;
        private readonly XingShuMatchPlayerCard[] _players = new XingShuMatchPlayerCard[4];
        private readonly LayoutElement[] _playerLayouts = new LayoutElement[4];
        private Toggle _observeToggle;
        private Toggle _widgetLockToggle;
        private Slider _widgetBgSlider;
        private Text _widgetBgValueText;
        private Slider _widgetTextSlider;
        private Text _widgetTextValueText;
        private Slider _widgetScaleSlider;
        private Text _widgetScaleValueText;
        private XingShuStatsMetricsPanel _metricsPanel;
        private readonly Text _status;
        private readonly Toggle _floating;
        private readonly Toggle _shopFloating;
        private readonly Toggle _chipFloating;

        // Economy (Shop & Chip) customization UI controls
        private Text _economyPreviewText;
        private Toggle _chipColorToggle;
        private Toggle _chipBoldToggle;
        private Toggle _chipBadgeToggle;
        private Toggle _chipUnchosenToggle;
        private Toggle _chipRerollToggle;
        private Toggle _chipSortToggle;
        private Toggle _chipKeywordToggle;
        private Toggle _shopColorToggle;
        private Toggle _shopCostToggle;
        private Toggle _shopUnboughtToggle;
        private Toggle _shopAggregateToggle;
        private Toggle _shopHideEmptyToggle;
        private Toggle _shopShowcaseToggle;
        private Toggle _chipShowcaseToggle;
        private Toggle _showcaseAutoHideToggle;
        private InputField _chipBlueInput;
        private Image _chipBlueSwatch;
        private Text _chipBlueErr;
        private InputField _chipPurpleInput;
        private Image _chipPurpleSwatch;
        private Text _chipPurpleErr;
        private InputField _chipOrangeInput;
        private Image _chipOrangeSwatch;
        private Text _chipOrangeErr;
        private Slider _economyFontSlider;
        private Text _economyFontValueText;

        private bool _suppressCallbacks;
        private bool? _lastObservedObserve;
        private bool? _lastObservedLock;
        private float _lastObservedBg = -1f;
        private float _lastObservedTextAlpha = -1f;
        private float _lastObservedScale = -1f;
        private float _next;
        internal GameObject Root => _root;

        internal XingShuBattleStatsView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_BattleStats", parent.gameObject);
            XingShuDetailLayout.Fill(_root.GetComponent<RectTransform>());
            XingShuUIFactory.CreateVerticalScrollView(_root, "MatchDetails", out GameObject content);
            var header = Card(content, "MatchHeader", 116);
            XingShuDetailLayout.Text(header.transform, "对局数据 · 星枢评分 v2", 20, 12, 480, 30, 18);
            _status = XingShuDetailLayout.Text(header.transform, "等待有效对局", 20, 44, 700, 24, 12, true);
            _floating = XingShuUIFactory.CreateToggle(header, "Floating", "显示对局统计挂件", BattleStatsOverlay.AutoShowPreference,
                value => BattleStatsOverlay.AutoShowPreference = value);
            var toggleRt = _floating.GetComponent<RectTransform>();
            toggleRt.anchorMin = toggleRt.anchorMax = toggleRt.pivot = new Vector2(0, 1);
            toggleRt.anchoredPosition = new Vector2(20, -76); toggleRt.sizeDelta = new Vector2(196, 28);

            _shopFloating = XingShuUIFactory.CreateToggle(header, "ShopFloating", "显示商店购牌窗口", MatchShopPanel.IsVisible,
                value => MatchShopPanel.SetVisible(value));
            var shopToggleRt = _shopFloating.GetComponent<RectTransform>();
            shopToggleRt.anchorMin = shopToggleRt.anchorMax = shopToggleRt.pivot = new Vector2(0, 1);
            shopToggleRt.anchoredPosition = new Vector2(224, -76); shopToggleRt.sizeDelta = new Vector2(196, 28);

            _chipFloating = XingShuUIFactory.CreateToggle(header, "ChipFloating", "显示筹码选择窗口", MatchChipPanel.IsVisible,
                value => MatchChipPanel.SetVisible(value));
            var chipToggleRt = _chipFloating.GetComponent<RectTransform>();
            chipToggleRt.anchorMin = chipToggleRt.anchorMax = chipToggleRt.pivot = new Vector2(0, 1);
            chipToggleRt.anchoredPosition = new Vector2(428, -76); chipToggleRt.sizeDelta = new Vector2(196, 28);
            BuildWidgetSettingsCard(content);
            BuildEconomyCustomizationCard(content);
            int mask = XingShuStatsMetricsPanel.ReadMask();
            float cardHeight = XingShuMatchPlayerCard.PreferredHeight(false, XingShuMobileUIHelper.IsMobile, mask);
            for (int i = 0; i < 4; i++)
            {
                var cardGo = Card(content, "Player" + i, cardHeight);
                _playerLayouts[i] = cardGo.GetComponent<LayoutElement>();
                _players[i] = new XingShuMatchPlayerCard(cardGo, false);
            }
            var note = Card(content, "RatingSource", 146);
            var text = XingShuDetailLayout.Text(note.transform,
                "评分与 Hub 相同：取综合、输出、辅助三项最高分，再按死亡次数扣分。\n输出统计含官方溢伤（以结算为准）；「实际伤害」按目标真实扣血累计，剔除溢伤，需开启局内实时观察。\n收到服务器结算后保留已观测实际伤害，其余切换为整局数据；缺失指标显示 —，不补成 0。\n辅助转账达到 20 时有基础贡献；星枢评分属于项目参考值。",
                20, 14, 0, 0, 12, true);
            XingShuDetailLayout.Fill(text.rectTransform, 20, 14, 20, 14);
            SyncWidgetSettingsFromConfig();
        }

        private void BuildWidgetSettingsCard(GameObject parent)
        {
            _suppressCallbacks = true;
            try
            {
                var cardGo = Card(parent, "Card_StatsWidgetSettings", 528f);

                Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "对局数据挂件设置", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
                RectTransform ctRt = cardTitle.rectTransform;
                ctRt.anchorMin = new Vector2(0f, 1f);
                ctRt.anchorMax = new Vector2(0f, 1f);
                ctRt.pivot = new Vector2(0f, 1f);
                ctRt.anchoredPosition = new Vector2(24f, -14f);
                ctRt.sizeDelta = new Vector2(240f, 22f);

                Text subtitle = XingShuUIFactory.CreateText(cardGo, "Subtitle", "轻量对局统计悬浮挂件独立采集、透明度、缩放与停靠锁定", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
                RectTransform stRt = subtitle.rectTransform;
                stRt.anchorMin = new Vector2(0f, 1f);
                stRt.anchorMax = new Vector2(0f, 1f);
                stRt.pivot = new Vector2(0f, 1f);
                stRt.anchoredPosition = new Vector2(24f, -38f);
                stRt.sizeDelta = new Vector2(460f, 18f);

                bool initObserve = XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault);
                _observeToggle = XingShuUIFactory.CreateToggleRow(cardGo, "ObserveToggle", "开启数据采集", initObserve, OnObserveToggleChanged);
                RectTransform otRt = _observeToggle.GetComponent<RectTransform>();
                otRt.anchoredPosition = new Vector2(0f, -64f);
                otRt.sizeDelta = new Vector2(0f, 32f);

                bool initLock = XingShuConfigService.GetBool(StatsLockKey, XingShuConfigKeys.StatsWidgetLockDefault);
                _widgetLockToggle = XingShuUIFactory.CreateToggleRow(cardGo, "LockToggle", "锁定挂件位置", initLock, OnWidgetLockToggleChanged);
                RectTransform ltRt = _widgetLockToggle.GetComponent<RectTransform>();
                ltRt.anchoredPosition = new Vector2(0f, -100f);
                ltRt.sizeDelta = new Vector2(0f, 32f);

                Text bgLabel = XingShuUIFactory.CreateText(cardGo, "BgLabel", "背景不透明度", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
                RectTransform bglRt = bgLabel.rectTransform;
                bglRt.anchorMin = new Vector2(0f, 1f);
                bglRt.anchorMax = new Vector2(0f, 1f);
                bglRt.pivot = new Vector2(0f, 1f);
                bglRt.anchoredPosition = new Vector2(24f, -138f);
                bglRt.sizeDelta = new Vector2(160f, 20f);

                float initBg = XingShuConfigService.GetFloat(StatsBgKey, XingShuConfigKeys.StatsWidgetBackgroundDefault);
                _widgetBgValueText = XingShuUIFactory.CreateText(cardGo, "BgValue", $"{Mathf.RoundToInt(initBg * 100f)}%", 13, XingShuUITheme.CyanAccent, TextAnchor.MiddleRight, FontStyle.Bold);
                RectTransform bgvRt = _widgetBgValueText.rectTransform;
                bgvRt.anchorMin = new Vector2(1f, 1f);
                bgvRt.anchorMax = new Vector2(1f, 1f);
                bgvRt.pivot = new Vector2(1f, 1f);
                bgvRt.anchoredPosition = new Vector2(-24f, -138f);
                bgvRt.sizeDelta = new Vector2(80f, 20f);

                _widgetBgSlider = XingShuUIFactory.CreateSlider(cardGo, "BgSlider", 0.15f, 1.0f, initBg, OnWidgetBgSliderChanged);
                RectTransform bgsRt = _widgetBgSlider.GetComponent<RectTransform>();
                bgsRt.anchorMin = new Vector2(0f, 1f);
                bgsRt.anchorMax = new Vector2(1f, 1f);
                bgsRt.pivot = new Vector2(0.5f, 1f);
                bgsRt.anchoredPosition = new Vector2(0f, -160f);
                bgsRt.sizeDelta = new Vector2(-48f, 24f);

                Text textLabel = XingShuUIFactory.CreateText(cardGo, "TextLabel", "文字不透明度", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
                RectTransform tlRt = textLabel.rectTransform;
                tlRt.anchorMin = new Vector2(0f, 1f);
                tlRt.anchorMax = new Vector2(0f, 1f);
                tlRt.pivot = new Vector2(0f, 1f);
                tlRt.anchoredPosition = new Vector2(24f, -190f);
                tlRt.sizeDelta = new Vector2(160f, 20f);

                float initText = XingShuConfigService.GetFloat(StatsTextKey, XingShuConfigKeys.StatsWidgetTextAlphaDefault);
                _widgetTextValueText = XingShuUIFactory.CreateText(cardGo, "TextValue", $"{Mathf.RoundToInt(initText * 100f)}%", 13, XingShuUITheme.CyanAccent, TextAnchor.MiddleRight, FontStyle.Bold);
                RectTransform tvRt = _widgetTextValueText.rectTransform;
                tvRt.anchorMin = new Vector2(1f, 1f);
                tvRt.anchorMax = new Vector2(1f, 1f);
                tvRt.pivot = new Vector2(1f, 1f);
                tvRt.anchoredPosition = new Vector2(-24f, -190f);
                tvRt.sizeDelta = new Vector2(80f, 20f);

                _widgetTextSlider = XingShuUIFactory.CreateSlider(cardGo, "TextSlider", 0.55f, 1.0f, initText, OnWidgetTextSliderChanged);
                RectTransform tsRt = _widgetTextSlider.GetComponent<RectTransform>();
                tsRt.anchorMin = new Vector2(0f, 1f);
                tsRt.anchorMax = new Vector2(1f, 1f);
                tsRt.pivot = new Vector2(0.5f, 1f);
                tsRt.anchoredPosition = new Vector2(0f, -212f);
                tsRt.sizeDelta = new Vector2(-48f, 24f);

                Text scaleLabel = XingShuUIFactory.CreateText(cardGo, "ScaleLabel", "挂件缩放比例", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
                RectTransform sclRt = scaleLabel.rectTransform;
                sclRt.anchorMin = new Vector2(0f, 1f);
                sclRt.anchorMax = new Vector2(0f, 1f);
                sclRt.pivot = new Vector2(0f, 1f);
                sclRt.anchoredPosition = new Vector2(24f, -242f);
                sclRt.sizeDelta = new Vector2(160f, 20f);

                float initScale = XingShuConfigService.GetFloat(StatsScaleKey, StatsScaleDefault);
                _widgetScaleValueText = XingShuUIFactory.CreateText(cardGo, "ScaleValue", $"{Mathf.RoundToInt(initScale * 100f)}%", 13, XingShuUITheme.CyanAccent, TextAnchor.MiddleRight, FontStyle.Bold);
                RectTransform scvRt = _widgetScaleValueText.rectTransform;
                scvRt.anchorMin = new Vector2(1f, 1f);
                scvRt.anchorMax = new Vector2(1f, 1f);
                scvRt.pivot = new Vector2(1f, 1f);
                scvRt.anchoredPosition = new Vector2(-24f, -242f);
                scvRt.sizeDelta = new Vector2(80f, 20f);

                _widgetScaleSlider = XingShuUIFactory.CreateSlider(cardGo, "ScaleSlider", 0.60f, 2.00f, initScale, OnWidgetScaleSliderChanged);
                RectTransform scsRt = _widgetScaleSlider.GetComponent<RectTransform>();
                scsRt.anchorMin = new Vector2(0f, 1f);
                scsRt.anchorMax = new Vector2(1f, 1f);
                scsRt.pivot = new Vector2(0.5f, 1f);
                scsRt.anchoredPosition = new Vector2(0f, -264f);
                scsRt.sizeDelta = new Vector2(-48f, 24f);

                Sprite btnSprite = XingShuUIAssetService.GetSprite("button_secondary.png");
                Button shopPosBtn = XingShuUIFactory.CreateButton(cardGo, "ResetShopPosBtn", "重置商店窗口位置",
                    btnSprite,
                    XingShuUIAssetService.IsFallbackSprite(btnSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.PrimaryText,
                    MatchShopPanel.ResetPosition, 12);
                RectTransform spbRt = shopPosBtn.GetComponent<RectTransform>();
                spbRt.anchorMin = new Vector2(0f, 1f);
                spbRt.anchorMax = new Vector2(0f, 1f);
                spbRt.pivot = new Vector2(0f, 1f);
                spbRt.anchoredPosition = new Vector2(24f, -298f);
                spbRt.sizeDelta = new Vector2(150f, 32f);

                Button chipPosBtn = XingShuUIFactory.CreateButton(cardGo, "ResetChipPosBtn", "重置筹码窗口位置",
                    btnSprite,
                    XingShuUIAssetService.IsFallbackSprite(btnSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.PrimaryText,
                    MatchChipPanel.ResetPosition, 12);
                RectTransform cpbRt = chipPosBtn.GetComponent<RectTransform>();
                cpbRt.anchorMin = new Vector2(0f, 1f);
                cpbRt.anchorMax = new Vector2(0f, 1f);
                cpbRt.pivot = new Vector2(0f, 1f);
                cpbRt.anchoredPosition = new Vector2(184f, -298f);
                cpbRt.sizeDelta = new Vector2(150f, 32f);

                Button resetPosBtn = XingShuUIFactory.CreateButton(cardGo, "ResetPosBtn", "重置统计挂件位置",
                    btnSprite,
                    XingShuUIAssetService.IsFallbackSprite(btnSprite) ? XingShuUITheme.ButtonSecondaryBase : Color.white,
                    XingShuUITheme.PrimaryText,
                    OnResetWidgetPositionClicked, 12);
                RectTransform rpbRt = resetPosBtn.GetComponent<RectTransform>();
                rpbRt.anchorMin = new Vector2(1f, 1f);
                rpbRt.anchorMax = new Vector2(1f, 1f);
                rpbRt.pivot = new Vector2(1f, 1f);
                rpbRt.anchoredPosition = new Vector2(-24f, -298f);
                rpbRt.sizeDelta = new Vector2(150f, 32f);

                _metricsPanel = new XingShuStatsMetricsPanel(cardGo, -340f, RefreshCardsNow);

                Text noteText = XingShuUIFactory.CreateText(cardGo, "Note", "位置重置为屏幕右上默认停靠点 (X: 1.0, Y: 0.12)；缩放范围为 0.60x ~ 2.00x", 11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
                RectTransform ntRt = noteText.rectTransform;
                ntRt.anchorMin = new Vector2(0f, 0f);
                ntRt.anchorMax = new Vector2(1f, 0f);
                ntRt.pivot = new Vector2(0f, 0f);
                ntRt.anchoredPosition = new Vector2(24f, 8f);
                ntRt.sizeDelta = new Vector2(-48f, 18f);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void BuildEconomyCustomizationCard(GameObject parent)
        {
            _suppressCallbacks = true;
            try
            {
                var cardGo = Card(parent, "Card_EconomyCustomization", 592f);

                Text cardTitle = XingShuUIFactory.CreateText(cardGo, "CardTitle", "商店购牌与筹码选择自定义", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
                XingShuViewCardHelper.PlaceTopLeft(cardTitle.rectTransform, new Vector2(24f, -14f), new Vector2(320f, 22f));

                Text subtitle = XingShuUIFactory.CreateText(cardGo, "Subtitle", "自定义筹码品质字体色（蓝/紫/金）、商店卡类着色、筛选与窗口字号", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceTopLeft(subtitle.rectTransform, new Vector2(24f, -38f), new Vector2(560f, 18f));

                _economyPreviewText = XingShuUIFactory.CreateText(cardGo, "PreviewText", "", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
                _economyPreviewText.supportRichText = true;
                XingShuViewCardHelper.PlaceTopLeft(_economyPreviewText.rectTransform, new Vector2(24f, -62f), new Vector2(640f, 22f));

                // Chip options (2 columns x 3 rows)
                _chipColorToggle = CreateCompactToggle(cardGo, "ChipColorToggle", "按筹码品质着色", 24f, -92f, 220f, MatchEconomyPreferences.ChipColorByQuality,
                    v => { MatchEconomyPreferences.ChipColorByQuality = v; OnEconomyCustomizationChanged(); });
                _chipBadgeToggle = CreateCompactToggle(cardGo, "ChipBadgeToggle", "显示品质前缀 [金/紫/蓝]", 296f, -92f, 240f, MatchEconomyPreferences.ChipShowQualityBadge,
                    v => { MatchEconomyPreferences.ChipShowQualityBadge = v; OnEconomyCustomizationChanged(); });

                _chipUnchosenToggle = CreateCompactToggle(cardGo, "ChipUnchosenToggle", "显示未选候选筹码", 24f, -124f, 220f, MatchEconomyPreferences.ChipShowUnchosen,
                    v => { MatchEconomyPreferences.ChipShowUnchosen = v; OnEconomyCustomizationChanged(); });
                _chipRerollToggle = CreateCompactToggle(cardGo, "ChipRerollToggle", "显示刷新/跳过记录", 296f, -124f, 240f, MatchEconomyPreferences.ChipShowReroll,
                    v => { MatchEconomyPreferences.ChipShowReroll = v; OnEconomyCustomizationChanged(); });

                _chipSortToggle = CreateCompactToggle(cardGo, "ChipSortToggle", "总览按品质排序 (金→紫→蓝)", 24f, -156f, 250f, MatchEconomyPreferences.ChipSortByQuality,
                    v => { MatchEconomyPreferences.ChipSortByQuality = v; OnEconomyCustomizationChanged(); });
                _chipKeywordToggle = CreateCompactToggle(cardGo, "ChipKeywordToggle", "显示筹码关键词 (治愈/充能)", 296f, -156f, 250f, MatchEconomyPreferences.ChipShowKeyword,
                    v => { MatchEconomyPreferences.ChipShowKeyword = v; OnEconomyCustomizationChanged(); });

                // Per-rarity custom font colors (Blue / Purple / Gold)
                CreateChipColorRow(cardGo, "ChipBlue", "蓝色筹码", -196f, 1,
                    new[] { new ColorPreset("亮蓝", "#58B8FF"), new ColorPreset("冰青", "#38BDF8"), new ColorPreset("钴蓝", "#60A5FA"), new ColorPreset("碧青", "#2DD4BF") },
                    out _chipBlueInput, out _chipBlueSwatch, out _chipBlueErr);

                CreateChipColorRow(cardGo, "ChipPurple", "紫色筹码", -232f, 2,
                    new[] { new ColorPreset("霓紫", "#D56BFF"), new ColorPreset("浅紫", "#C985FF"), new ColorPreset("丁香", "#D8B4FE"), new ColorPreset("玫紫", "#F472B6") },
                    out _chipPurpleInput, out _chipPurpleSwatch, out _chipPurpleErr);

                CreateChipColorRow(cardGo, "ChipOrange", "金色筹码", -268f, 3,
                    new[] { new ColorPreset("耀金", "#FFAA2B"), new ColorPreset("亮黄", "#FDE047"), new ColorPreset("琥珀", "#FB923C"), new ColorPreset("烈橙", "#F97316") },
                    out _chipOrangeInput, out _chipOrangeSwatch, out _chipOrangeErr);

                // Shop optimization & style toggles (2 columns x 3 rows)
                _shopColorToggle = CreateCompactToggle(cardGo, "ShopColorToggle", "商店按卡牌类型着色", 24f, -310f, 220f, MatchEconomyPreferences.ShopColorByCardType,
                    v => { MatchEconomyPreferences.ShopColorByCardType = v; OnEconomyCustomizationChanged(); });
                _shopCostToggle = CreateCompactToggle(cardGo, "ShopCostToggle", "显示卡牌费用 (X)", 296f, -310f, 220f, MatchEconomyPreferences.ShopShowCardCost,
                    v => { MatchEconomyPreferences.ShopShowCardCost = v; OnEconomyCustomizationChanged(); });

                _shopUnboughtToggle = CreateCompactToggle(cardGo, "ShopUnboughtToggle", "显示完整货架 (含未购)", 24f, -342f, 220f, MatchEconomyPreferences.ShopShowUnboughtShelf,
                    v => { MatchEconomyPreferences.ShopShowUnboughtShelf = v; OnEconomyCustomizationChanged(); });
                _shopAggregateToggle = CreateCompactToggle(cardGo, "ShopAggregateToggle", "总览合并同名卡牌 (×N)", 296f, -342f, 240f, MatchEconomyPreferences.ShopAggregateCards,
                    v => { MatchEconomyPreferences.ShopAggregateCards = v; OnEconomyCustomizationChanged(); });

                _shopHideEmptyToggle = CreateCompactToggle(cardGo, "ShopHideEmptyToggle", "流水隐藏未购牌逛店", 24f, -374f, 220f, MatchEconomyPreferences.ShopHideEmptyVisits,
                    v => { MatchEconomyPreferences.ShopHideEmptyVisits = v; OnEconomyCustomizationChanged(); });
                _chipBoldToggle = CreateCompactToggle(cardGo, "ChipBoldToggle", "筹码字体加粗显示", 296f, -374f, 220f, MatchEconomyPreferences.ChipBoldFont,
                    v => { MatchEconomyPreferences.ChipBoldFont = v; OnEconomyCustomizationChanged(); });

                // Native-card live showcase toggles (Shop cards & Relic 3-choose-1)
                _shopShowcaseToggle = CreateCompactToggle(cardGo, "ShopShowcaseToggle", "他人商店弹出原生选卡框", 24f, -406f, 248f, SelectionShowcaseOverlay.ShopEnabled,
                    v => SelectionShowcaseOverlay.SetShopEnabled(v));
                _chipShowcaseToggle = CreateCompactToggle(cardGo, "ChipShowcaseToggle", "他人筹码弹出原生选卡框", 296f, -406f, 248f, SelectionShowcaseOverlay.ChipEnabled,
                    v => SelectionShowcaseOverlay.SetChipEnabled(v));
                _showcaseAutoHideToggle = CreateCompactToggle(cardGo, "ShowcaseAutoHideToggle", "选卡框选定后 10 秒自动收起（关闭则常驻直至点我关闭）", 24f, -438f, 520f, SelectionShowcaseOverlay.AutoHide,
                    v => SelectionShowcaseOverlay.SetAutoHide(v));

                // Font delta slider for both Shop & Chip windows
                Text fontLbl = XingShuUIFactory.CreateText(cardGo, "EconFontLabel", "购牌 / 筹码窗口字号微调", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceTopLeft(fontLbl.rectTransform, new Vector2(24f, -476f), new Vector2(220f, 20f));

                int initDelta = MatchEconomyPreferences.FontDelta;
                _economyFontValueText = XingShuUIFactory.CreateText(cardGo, "EconFontVal", FormatFontDelta(initDelta), 13, XingShuUITheme.CyanAccent, TextAnchor.MiddleRight, FontStyle.Bold);
                XingShuViewCardHelper.PlaceTopRight(_economyFontValueText.rectTransform, new Vector2(-24f, -476f), new Vector2(90f, 20f));

                _economyFontSlider = XingShuUIFactory.CreateSlider(cardGo, "EconFontSlider",
                    XingShuConfigKeys.EconomyPanelFontDeltaMin,
                    XingShuConfigKeys.EconomyPanelFontDeltaMax,
                    initDelta,
                    OnEconomyFontSliderChanged);
                _economyFontSlider.wholeNumbers = true;
                XingShuViewCardHelper.PlaceStretchTop(_economyFontSlider.GetComponent<RectTransform>(), 498f, 24f, 48f);

                Button resetEconStyleBtn = XingShuViewCardHelper.CreateActionButton(cardGo, "ResetEconStyleBtn", "恢复筹码配色与商店显示默认", delegate
                {
                    MatchEconomyPreferences.ResetAllCustomizationDefaults();
                    if (_chipBlueErr != null) _chipBlueErr.text = "";
                    if (_chipPurpleErr != null) _chipPurpleErr.text = "";
                    if (_chipOrangeErr != null) _chipOrangeErr.text = "";
                    SyncEconomyCustomizationFromConfig();
                    MatchEconomyPanel.RefreshAppearance();
                }, 240f, 30f, 12);
                XingShuViewCardHelper.PlaceTopLeft(resetEconStyleBtn.GetComponent<RectTransform>(), new Vector2(24f, -536f), new Vector2(240f, 30f));

                RefreshEconomyPreviewText();
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private Toggle CreateCompactToggle(GameObject parent, string name, string label, float x, float y, float w, bool initial, System.Action<bool> onChanged)
        {
            var t = XingShuUIFactory.CreateToggle(parent, name, label, initial, val =>
            {
                if (!_suppressCallbacks) onChanged(val);
            });
            XingShuViewCardHelper.PlaceTopLeft(t.GetComponent<RectTransform>(), new Vector2(x, y), new Vector2(w, 26f));
            return t;
        }

        private void CreateChipColorRow(
            GameObject parent,
            string rowName,
            string labelTitle,
            float yPos,
            int quality,
            ColorPreset[] presets,
            out InputField inputField,
            out Image swatchImg,
            out Text errorText)
        {
            Text label = XingShuUIFactory.CreateText(parent, rowName + "_Label", labelTitle, 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(label.rectTransform, new Vector2(24f, yPos), new Vector2(72f, 28f));

            string initHex = MatchEconomyPreferences.GetChipColorHex(quality);
            GameObject swatchObj = XingShuUIFactory.CreateUIObject(rowName + "_Swatch", parent);
            XingShuViewCardHelper.PlaceTopLeft(swatchObj.GetComponent<RectTransform>(), new Vector2(100f, yPos + 1f), new Vector2(26f, 26f));
            Sprite swatchSprite = XingShuUIAssetService.GetSprite("hotkey_badge.png") ?? XingShuUIAssetService.WhiteSprite;
            swatchImg = swatchObj.AddComponent<Image>();
            swatchImg.sprite = swatchSprite;
            swatchImg.type = (swatchSprite != null && swatchSprite.border != Vector4.zero) ? Image.Type.Sliced : Image.Type.Simple;
            MatchEconomyPreferences.TryParseColor(initHex, out Color initCol, out _);
            swatchImg.color = initCol;

            inputField = XingShuUIFactory.CreateInputField(parent, rowName + "_Input", "#RRGGBB", initHex, "Economy." + rowName, null, null, 12);
            XingShuViewCardHelper.PlaceTopLeft(inputField.GetComponent<RectTransform>(), new Vector2(134f, yPos), new Vector2(92f, 28f));

            InputField capInput = inputField;
            Image capSwatch = swatchImg;

            errorText = XingShuUIFactory.CreateText(parent, rowName + "_Error", "", 11, XingShuUITheme.Danger, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(errorText.rectTransform, new Vector2(456f, yPos), new Vector2(170f, 28f));
            Text capErr = errorText;

            float pStartX = 234f;
            float pW = 50f;
            float pGap = 5f;
            for (int i = 0; i < presets.Length; i++)
            {
                var p = presets[i];
                Button pBtn = XingShuViewCardHelper.CreateActionButton(parent, $"{rowName}_Preset_{i}", p.Name, delegate
                {
                    MatchEconomyPreferences.SetChipColorHex(quality, p.Hex);
                    _suppressCallbacks = true;
                    try { capInput.text = p.Hex; } finally { _suppressCallbacks = false; }
                    if (MatchEconomyPreferences.TryParseColor(p.Hex, out Color col, out _)) capSwatch.color = col;
                    capErr.text = "";
                    OnEconomyCustomizationChanged();
                }, pW, 26f, 11);
                XingShuViewCardHelper.PlaceTopLeft(pBtn.GetComponent<RectTransform>(), new Vector2(pStartX + i * (pW + pGap), yPos + 1f), new Vector2(pW, 26f));
            }

            capInput.onValueChanged.AddListener(delegate(string val)
            {
                if (_suppressCallbacks) return;
                if (MatchEconomyPreferences.TryParseColor(val, out Color col, out string norm))
                {
                    capSwatch.color = col;
                    capErr.text = "";
                    MatchEconomyPreferences.SetChipColorHex(quality, norm);
                    OnEconomyCustomizationChanged();
                }
            });

            capInput.onEndEdit.AddListener(delegate(string val)
            {
                if (_suppressCallbacks) return;
                if (MatchEconomyPreferences.TryParseColor(val, out Color col, out string norm))
                {
                    _suppressCallbacks = true;
                    try { capInput.text = norm; } finally { _suppressCallbacks = false; }
                    capSwatch.color = col;
                    capErr.text = "";
                    MatchEconomyPreferences.SetChipColorHex(quality, norm);
                    OnEconomyCustomizationChanged();
                }
                else
                {
                    capErr.text = "格式需 #RRGGBB";
                }
            });
        }

        private void OnEconomyFontSliderChanged(float val)
        {
            int delta = Mathf.RoundToInt(val);
            if (_economyFontValueText != null) _economyFontValueText.text = FormatFontDelta(delta);
            if (_suppressCallbacks) return;
            MatchEconomyPreferences.FontDelta = delta;
            MatchEconomyPanel.RefreshAppearance();
        }

        private void OnEconomyCustomizationChanged()
        {
            RefreshEconomyPreviewText();
            MatchEconomyPanel.RefreshAppearance();
        }

        private void RefreshEconomyPreviewText()
        {
            if (_economyPreviewText == null) return;
            string sampleGold = MatchEconomyPreferences.FormatChipRichText(1, _ => "金色飞星", _ => 3, _ => "标记");
            string samplePurple = MatchEconomyPreferences.FormatChipRichText(2, _ => "大背包", _ => 2, _ => "");
            string sampleBlue = MatchEconomyPreferences.FormatChipRichText(3, "★", "(已选)", _ => "医疗箱", _ => 1, _ => "治愈");
            string sampleAtk = MatchEconomyPreferences.FormatCardRichText(10001, 1, false, _ => "暗影突袭", _ => 1, _ => 2);
            string sampleEff = MatchEconomyPreferences.FormatCardRichText(10002, 2, false, _ => "加急加快", _ => 3, _ => 1);
            _economyPreviewText.text = $"<color=#94A3B8>效果预览:</color> {sampleGold}、{samplePurple}、{sampleBlue}  <color=#64748B>|</color>  {sampleAtk} {sampleEff}";
        }

        private void SyncEconomyCustomizationFromConfig()
        {
            bool prev = _suppressCallbacks;
            _suppressCallbacks = true;
            try
            {
                if (_chipColorToggle != null) _chipColorToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipColorByQuality);
                if (_chipBoldToggle != null) _chipBoldToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipBoldFont);
                if (_chipBadgeToggle != null) _chipBadgeToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowQualityBadge);
                if (_chipUnchosenToggle != null) _chipUnchosenToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowUnchosen);
                if (_chipRerollToggle != null) _chipRerollToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowReroll);
                if (_chipSortToggle != null) _chipSortToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipSortByQuality);
                if (_chipKeywordToggle != null) _chipKeywordToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowKeyword);

                if (_shopColorToggle != null) _shopColorToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopColorByCardType);
                if (_shopCostToggle != null) _shopCostToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowCardCost);
                if (_shopUnboughtToggle != null) _shopUnboughtToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowUnboughtShelf);
                if (_shopAggregateToggle != null) _shopAggregateToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopAggregateCards);
                if (_shopHideEmptyToggle != null) _shopHideEmptyToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopHideEmptyVisits);
                if (_shopShowcaseToggle != null) _shopShowcaseToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopEnabled);
                if (_chipShowcaseToggle != null) _chipShowcaseToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ChipEnabled);
                if (_showcaseAutoHideToggle != null) _showcaseAutoHideToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.AutoHide);

                SyncColorRowField(1, _chipBlueInput, _chipBlueSwatch);
                SyncColorRowField(2, _chipPurpleInput, _chipPurpleSwatch);
                SyncColorRowField(3, _chipOrangeInput, _chipOrangeSwatch);

                int delta = MatchEconomyPreferences.FontDelta;
                if (_economyFontSlider != null) _economyFontSlider.SetValueWithoutNotify(delta);
                if (_economyFontValueText != null) _economyFontValueText.text = FormatFontDelta(delta);

                RefreshEconomyPreviewText();
            }
            finally
            {
                _suppressCallbacks = prev;
            }
        }

        private static void SyncColorRowField(int quality, InputField input, Image swatch)
        {
            string hex = MatchEconomyPreferences.GetChipColorHex(quality);
            if (input != null && !input.isFocused && input.text != hex) input.text = hex;
            if (swatch != null && MatchEconomyPreferences.TryParseColor(hex, out Color col, out _)) swatch.color = col;
        }

        private static string FormatFontDelta(int delta)
        {
            if (delta == 0) return "默认 (0)";
            return delta > 0 ? $"+{delta} px" : $"{delta} px";
        }

        private void SyncWidgetSettingsFromConfig()
        {
            if (_suppressCallbacks) return;
            _suppressCallbacks = true;
            try
            {
                bool obs = XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault);
                if (!_lastObservedObserve.HasValue || _lastObservedObserve.Value != obs)
                {
                    _lastObservedObserve = obs;
                    if (_observeToggle != null) XingShuUIFactory.SetToggleRowStateWithoutNotify(_observeToggle, obs);
                }

                bool lockPos = XingShuConfigService.GetBool(StatsLockKey, XingShuConfigKeys.StatsWidgetLockDefault);
                if (!_lastObservedLock.HasValue || _lastObservedLock.Value != lockPos)
                {
                    _lastObservedLock = lockPos;
                    if (_widgetLockToggle != null) XingShuUIFactory.SetToggleRowStateWithoutNotify(_widgetLockToggle, lockPos);
                }

                float bg = XingShuConfigService.GetFloat(StatsBgKey, XingShuConfigKeys.StatsWidgetBackgroundDefault);
                if (!Mathf.Approximately(_lastObservedBg, bg))
                {
                    _lastObservedBg = bg;
                    if (_widgetBgSlider != null) _widgetBgSlider.SetValueWithoutNotify(bg);
                    if (_widgetBgValueText != null) _widgetBgValueText.text = $"{Mathf.RoundToInt(bg * 100f)}%";
                }

                float textAlpha = XingShuConfigService.GetFloat(StatsTextKey, XingShuConfigKeys.StatsWidgetTextAlphaDefault);
                if (!Mathf.Approximately(_lastObservedTextAlpha, textAlpha))
                {
                    _lastObservedTextAlpha = textAlpha;
                    if (_widgetTextSlider != null) _widgetTextSlider.SetValueWithoutNotify(textAlpha);
                    if (_widgetTextValueText != null) _widgetTextValueText.text = $"{Mathf.RoundToInt(textAlpha * 100f)}%";
                }

                float scale = XingShuConfigService.GetFloat(StatsScaleKey, StatsScaleDefault);
                if (!Mathf.Approximately(_lastObservedScale, scale))
                {
                    _lastObservedScale = scale;
                    if (_widgetScaleSlider != null) _widgetScaleSlider.SetValueWithoutNotify(scale);
                    if (_widgetScaleValueText != null) _widgetScaleValueText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
                }

                _metricsPanel?.SyncFromConfig();
                SyncEconomyCustomizationFromConfig();
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void OnObserveToggleChanged(bool val)
        {
            if (_suppressCallbacks) return;
            if (BattleStatsOverlay.Instance != null)
            {
                BattleStatsOverlay.IsObserving = val;
            }
            else
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.MatchObserveEnabled, val);
                XingShuConfigService.Save();
            }
        }

        private void OnWidgetLockToggleChanged(bool val)
        {
            if (_suppressCallbacks) return;
            XingShuConfigService.SetBool(StatsLockKey, val);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        }

        private void OnWidgetBgSliderChanged(float val)
        {
            if (_widgetBgValueText != null) _widgetBgValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
            if (_suppressCallbacks) return;
            XingShuConfigService.SetFloat(StatsBgKey, val);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        }

        private void OnWidgetTextSliderChanged(float val)
        {
            if (_widgetTextValueText != null) _widgetTextValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
            if (_suppressCallbacks) return;
            XingShuConfigService.SetFloat(StatsTextKey, val);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        }

        private void OnWidgetScaleSliderChanged(float val)
        {
            if (_widgetScaleValueText != null) _widgetScaleValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
            if (_suppressCallbacks) return;
            XingShuConfigService.SetFloat(StatsScaleKey, val);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        }

        private void OnResetWidgetPositionClicked()
        {
            XingShuConfigService.SetFloat(StatsXKey, XingShuConfigKeys.StatsWidgetXDefault);
            XingShuConfigService.SetFloat(StatsYKey, XingShuConfigKeys.StatsWidgetYDefault);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        }

        private static GameObject Card(GameObject parent, string name, float height)
        {
            var go = XingShuUIFactory.CreateUIObject(name, parent);
            go.AddComponent<LayoutElement>().preferredHeight = height;
            XingShuDetailLayout.Panel(go.GetComponent<RectTransform>());
            return go;
        }

        private void RefreshCardsNow()
        {
            var frame = BattleStatsOverlay.GetCurrentFrame();
            int mask = XingShuStatsMetricsPanel.ReadMask();
            float cardHeight = XingShuMatchPlayerCard.PreferredHeight(false, XingShuMobileUIHelper.IsMobile, mask);
            for (int i = 0; i < 4; i++)
            {
                if (_playerLayouts[i] != null) _playerLayouts[i].preferredHeight = cardHeight;
                _players[i].Refresh(frame?.Players[i], i, mask);
            }
        }

        internal void UpdateSync()
        {
            if (Time.unscaledTime < _next) return; _next = Time.unscaledTime + .25f;
            var frame = BattleStatsOverlay.GetCurrentFrame();
            _floating.SetIsOnWithoutNotify(BattleStatsOverlay.AutoShowPreference);
            if (_shopFloating != null) _shopFloating.SetIsOnWithoutNotify(MatchShopPanel.IsVisible);
            if (_chipFloating != null) _chipFloating.SetIsOnWithoutNotify(MatchChipPanel.IsVisible);
            _status.text = frame == null ? "等待有效对局" : frame.Status + " · " + frame.Footer;
            SyncWidgetSettingsFromConfig();
            int mask = XingShuStatsMetricsPanel.ReadMask();
            float cardHeight = XingShuMatchPlayerCard.PreferredHeight(false, XingShuMobileUIHelper.IsMobile, mask);
            for (int i = 0; i < 4; i++)
            {
                if (_playerLayouts[i] != null) _playerLayouts[i].preferredHeight = cardHeight;
                _players[i].Refresh(frame?.Players[i], i, mask);
            }
        }
    }
}
