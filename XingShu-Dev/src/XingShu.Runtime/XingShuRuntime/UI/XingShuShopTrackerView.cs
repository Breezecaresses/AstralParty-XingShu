using System;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Shop Purchase Tracker (商店购牌追踪, Tab 30, <c>shop-tracker</c>).
    /// Manages MatchShopPanel floating history window, shop customization, and native shop card showcase.
    /// </summary>
    internal sealed class XingShuShopTrackerView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _windowVisibleToggle;
        private Toggle _panelLockToggle;
        private Slider _panelScaleSlider;
        private Text _panelScaleValueText;
        private Toggle _shopShowcaseToggle;
        private Toggle _selfVendorToggle;
        private Toggle _selfBuildShopToggle;
        private Toggle _autoHideToggle;
        private Slider _autoHideSecSlider;
        private Text _autoHideSecValueText;
        private Slider _showcaseScaleSlider;
        private Text _showcaseScaleValueText;
        private Toggle _showcaseLockToggle;
        private Text _showcasePosStatusText;
        private Toggle _shopColorToggle;
        private Toggle _shopCostToggle;
        private Toggle _shopUnboughtToggle;
        private Toggle _shopAggregateToggle;
        private Toggle _shopHideEmptyToggle;
        private Slider _fontSlider;
        private Text _fontValueText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuShopTrackerView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_ShopTracker", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ShopTrackerScrollView", out GameObject content);

            // Card 1: 逛店原生选卡弹窗与幽魂暗巷糖果商店己方透视（自动关闭秒数 / 大小缩放 / 拖动定位 / 确认锁定）
            GameObject card1 = XingShuViewCardHelper.CreateCardContainer(content, "Card_ShopShowcaseControl", 374f);
            Text title1 = XingShuUIFactory.CreateText(card1, "Title", "逛店弹窗与糖果商店透视（原生选卡框）", 17, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title1.rectTransform, new Vector2(20f, -12f), new Vector2(340f, 28f));

            _shopShowcaseToggle = XingShuUIFactory.CreateToggle(card1, "ShopShowcaseToggle", "开启他人逛店弹窗", SelectionShowcaseOverlay.ShopEnabled,
                v => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetShopEnabled(v); });
            XingShuViewCardHelper.PlaceTopRight(_shopShowcaseToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 28f));

            Text desc1 = XingShuUIFactory.CreateText(card1, "Description",
                "他人逛 PVE/PVP/贩卖机/植物商店时弹出原生选卡框；自己进幽魂暗巷糖果商店时透视在售卡，进森秋幻境植物建筑商店时展示可购卡池与建筑效果。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc1.rectTransform, 46f, 38f, 40f);

            _selfVendorToggle = XingShuUIFactory.CreateToggle(card1, "ShopSelfVendorToggle", "糖果商店透视在售卡（幽魂暗巷）", SelectionShowcaseOverlay.ShopSelfVendor,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetShopSelfVendor(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_selfVendorToggle.GetComponent<RectTransform>(), new Vector2(20f, -92f), new Vector2(246f, 30f));

            _selfBuildShopToggle = XingShuUIFactory.CreateToggle(card1, "ShopSelfBuildShopToggle", "植物商店显示可购卡池（森秋幻境）", SelectionShowcaseOverlay.ShopSelfBuildShop,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetShopSelfBuildShop(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_selfBuildShopToggle.GetComponent<RectTransform>(), new Vector2(276f, -92f), new Vector2(268f, 30f));

            _autoHideToggle = XingShuUIFactory.CreateToggle(card1, "ShopAutoHideToggle", "选定/关店后自动关闭", SelectionShowcaseOverlay.ShopAutoHide,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetShopAutoHide(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_autoHideToggle.GetComponent<RectTransform>(), new Vector2(20f, -128f), new Vector2(240f, 30f));

            _showcaseLockToggle = XingShuUIFactory.CreateToggle(card1, "ShopShowcaseLockToggle", "锁定弹窗位置（防误触拖动）", SelectionShowcaseOverlay.ShopPosLocked,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetShopPosLocked(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_showcaseLockToggle.GetComponent<RectTransform>(), new Vector2(276f, -128f), new Vector2(260f, 30f));

            XingShuViewCardHelper.AddSliderRow(card1, "ShopAutoHideSec", "自动关闭时长（1–60 秒）", 168f,
                XingShuConfigKeys.ShowcaseAutoHideSecMin, XingShuConfigKeys.ShowcaseAutoHideSecMax,
                SelectionShowcaseOverlay.ShopAutoHideSeconds, FormatAutoHideSeconds(SelectionShowcaseOverlay.ShopAutoHide, SelectionShowcaseOverlay.ShopAutoHideSeconds),
                v =>
                {
                    SelectionShowcaseOverlay.SetShopAutoHideSeconds(Mathf.RoundToInt(v));
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _autoHideSecSlider, out _autoHideSecValueText);
            if (_autoHideSecSlider != null) _autoHideSecSlider.wholeNumbers = true;

            XingShuViewCardHelper.AddPercentSliderRow(card1, "ShopShowcaseScale", "弹窗大小缩放（50%–135%）", 228f,
                SelectionShowcaseLayoutPolicy.ScaleMin, SelectionShowcaseLayoutPolicy.ScaleMax,
                SelectionShowcaseOverlay.ShopScale,
                v =>
                {
                    SelectionShowcaseOverlay.SetShopScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _showcaseScaleSlider, out _showcaseScaleValueText, _peek);

            _showcasePosStatusText = XingShuUIFactory.CreateText(card1, "ShopShowcasePosStatus", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_showcasePosStatusText.rectTransform, 288f, 22f, 40f);

            Button previewPosBtn = XingShuViewCardHelper.CreateActionButton(card1, "PreviewShopShowcasePos", "拖动调整位置与大小",
                () => SelectionShowcaseOverlay.StartPositionPreview(SelectionShowcaseKind.ShopCards, reopenTab: 30), 178f, 34f, 12);
            XingShuViewCardHelper.PlaceTopLeft(previewPosBtn.GetComponent<RectTransform>(), new Vector2(20f, -322f), new Vector2(178f, 34f));

            Action afterResetShowcase = null;
            Button resetShowcaseBtn = XingShuViewCardHelper.CreateActionButton(card1, "ResetShopShowcaseLayout", "重置弹窗位置与大小",
                () =>
                {
                    SelectionShowcaseOverlay.ResetShopLayout();
                    UpdateSync();
                    afterResetShowcase?.Invoke();
                }, 162f, 34f, 12);
            XingShuViewCardHelper.PlaceTopLeft(resetShowcaseBtn.GetComponent<RectTransform>(), new Vector2(210f, -322f), new Vector2(162f, 34f));
            afterResetShowcase = _peek.After(resetShowcaseBtn);

            // Card 2: 商店购牌记录浮窗（显示 / 缩放 / 拖动锁定）
            GameObject cardPanel = XingShuViewCardHelper.CreateCardContainer(content, "Card_ShopWindowControl", 196f);
            Text titlePanel = XingShuUIFactory.CreateText(cardPanel, "Title", "商店购牌记录浮窗（货架与购牌流水）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(titlePanel.rectTransform, new Vector2(20f, -12f), new Vector2(310f, 26f));

            _windowVisibleToggle = XingShuUIFactory.CreateToggle(cardPanel, "ShopWindowVisible", "显示购牌记录窗", MatchShopPanel.IsVisible,
                v => { if (!_suppressCallbacks) MatchShopPanel.SetVisible(v); });
            XingShuViewCardHelper.PlaceTopRight(_windowVisibleToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 26f));

            _panelLockToggle = XingShuUIFactory.CreateToggle(cardPanel, "ShopPanelLockToggle", "锁定记录窗位置（禁止标题栏拖动）", MatchShopPanel.Locked,
                v =>
                {
                    if (_suppressCallbacks) return;
                    MatchShopPanel.SetLocked(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_panelLockToggle.GetComponent<RectTransform>(), new Vector2(20f, -46f), new Vector2(300f, 28f));

            XingShuViewCardHelper.AddPercentSliderRow(cardPanel, "ShopPanelScale", "记录窗大小缩放（60%–160%）", 82f,
                XingShuConfigKeys.MatchShopPanelScaleMin, XingShuConfigKeys.MatchShopPanelScaleMax,
                MatchShopPanel.Scale,
                v =>
                {
                    MatchShopPanel.SetScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _panelScaleSlider, out _panelScaleValueText, _peek);

            Action afterResetPos = null;
            Button resetPosBtn = XingShuViewCardHelper.CreateActionButton(cardPanel, "ResetShopPos", "重置记录窗位置与大小",
                () =>
                {
                    MatchShopPanel.ResetLayout();
                    UpdateSync();
                    afterResetPos?.Invoke();
                }, 168f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(resetPosBtn.GetComponent<RectTransform>(), new Vector2(20f, -146f), new Vector2(168f, 32f));
            afterResetPos = _peek.After(resetPosBtn);

            // Card 3: 商店记录显示样式
            GameObject card2 = XingShuViewCardHelper.CreateCardContainer(content, "Card_ShopOptions", 232f);
            Text title2 = XingShuUIFactory.CreateText(card2, "Title", "购牌记录显示样式", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title2.rectTransform, new Vector2(20f, -12f), new Vector2(300f, 24f));

            _shopColorToggle = XingShuUIFactory.CreateToggle(card2, "ShopColorToggle", "按卡牌类型着色", MatchEconomyPreferences.ShopColorByCardType,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ShopColorByCardType = v; MatchShopPanel.RefreshAppearance(); });
            XingShuViewCardHelper.PlaceTopLeft(_shopColorToggle.GetComponent<RectTransform>(), new Vector2(20f, -48f), new Vector2(220f, 30f));

            _shopCostToggle = XingShuUIFactory.CreateToggle(card2, "ShopCostToggle", "显示卡牌费用", MatchEconomyPreferences.ShopShowCardCost,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ShopShowCardCost = v; MatchShopPanel.RefreshAppearance(); });
            XingShuViewCardHelper.PlaceTopLeft(_shopCostToggle.GetComponent<RectTransform>(), new Vector2(270f, -48f), new Vector2(220f, 30f));

            _shopUnboughtToggle = XingShuUIFactory.CreateToggle(card2, "ShopUnboughtToggle", "显示完整货架（含未购）", MatchEconomyPreferences.ShopShowUnboughtShelf,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ShopShowUnboughtShelf = v; MatchShopPanel.RefreshAppearance(); });
            XingShuViewCardHelper.PlaceTopLeft(_shopUnboughtToggle.GetComponent<RectTransform>(), new Vector2(20f, -84f), new Vector2(230f, 30f));

            _shopAggregateToggle = XingShuUIFactory.CreateToggle(card2, "ShopAggregateToggle", "总览合并同名卡牌（×N）", MatchEconomyPreferences.ShopAggregateCards,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ShopAggregateCards = v; MatchShopPanel.RefreshAppearance(); });
            XingShuViewCardHelper.PlaceTopLeft(_shopAggregateToggle.GetComponent<RectTransform>(), new Vector2(270f, -84f), new Vector2(240f, 30f));

            _shopHideEmptyToggle = XingShuUIFactory.CreateToggle(card2, "ShopHideEmptyToggle", "流水隐藏未购牌逛店", MatchEconomyPreferences.ShopHideEmptyVisits,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ShopHideEmptyVisits = v; MatchShopPanel.RefreshAppearance(); });
            XingShuViewCardHelper.PlaceTopLeft(_shopHideEmptyToggle.GetComponent<RectTransform>(), new Vector2(20f, -120f), new Vector2(230f, 30f));

            XingShuViewCardHelper.AddSliderRow(card2, "ShopFontDelta", "记录窗字号微调", 162f,
                XingShuConfigKeys.EconomyPanelFontDeltaMin, XingShuConfigKeys.EconomyPanelFontDeltaMax,
                MatchEconomyPreferences.FontDelta, FormatFontDelta(MatchEconomyPreferences.FontDelta),
                v =>
                {
                    MatchEconomyPreferences.FontDelta = Mathf.RoundToInt(v);
                    MatchShopPanel.RefreshAppearance();
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _fontSlider, out _fontValueText, _peek);
        }

        private static string FormatFontDelta(int delta) => delta > 0 ? $"+{delta}px" : (delta < 0 ? $"{delta}px" : "标准");
        private static string FormatAutoHideSeconds(bool enabled, int sec) => enabled ? $"{sec} 秒" : "常驻";

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_windowVisibleToggle != null) _windowVisibleToggle.SetIsOnWithoutNotify(MatchShopPanel.IsVisible);
            if (_panelLockToggle != null) _panelLockToggle.SetIsOnWithoutNotify(MatchShopPanel.Locked);
            if (_panelScaleSlider != null) _panelScaleSlider.SetValueWithoutNotify(MatchShopPanel.Scale);
            if (_shopShowcaseToggle != null) _shopShowcaseToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopEnabled);
            if (_selfVendorToggle != null) _selfVendorToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopSelfVendor);
            if (_selfBuildShopToggle != null) _selfBuildShopToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopSelfBuildShop);
            if (_autoHideToggle != null) _autoHideToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopAutoHide);
            if (_autoHideSecSlider != null) _autoHideSecSlider.SetValueWithoutNotify(SelectionShowcaseOverlay.ShopAutoHideSeconds);
            if (_showcaseScaleSlider != null) _showcaseScaleSlider.SetValueWithoutNotify(SelectionShowcaseOverlay.ShopScale);
            if (_showcaseLockToggle != null) _showcaseLockToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopPosLocked);
            if (_shopColorToggle != null) _shopColorToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopColorByCardType);
            if (_shopCostToggle != null) _shopCostToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowCardCost);
            if (_shopUnboughtToggle != null) _shopUnboughtToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowUnboughtShelf);
            if (_shopAggregateToggle != null) _shopAggregateToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopAggregateCards);
            if (_shopHideEmptyToggle != null) _shopHideEmptyToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopHideEmptyVisits);
            if (_fontSlider != null) _fontSlider.SetValueWithoutNotify(MatchEconomyPreferences.FontDelta);
            _suppressCallbacks = false;

            if (_autoHideSecValueText != null) _autoHideSecValueText.text = FormatAutoHideSeconds(SelectionShowcaseOverlay.ShopAutoHide, SelectionShowcaseOverlay.ShopAutoHideSeconds);
            if (_showcaseScaleValueText != null) _showcaseScaleValueText.text = $"{Mathf.RoundToInt(SelectionShowcaseOverlay.ShopScale * 100f)}%";
            if (_panelScaleValueText != null) _panelScaleValueText.text = $"{Mathf.RoundToInt(MatchShopPanel.Scale * 100f)}%";
            if (_showcasePosStatusText != null)
            {
                string posLabel = SelectionShowcaseOverlay.ShopPosCustom
                    ? $"自定义 ({Mathf.RoundToInt(SelectionShowcaseOverlay.ShopPosX * 100f)}%, {Mathf.RoundToInt(SelectionShowcaseOverlay.ShopPosY * 100f)}%)"
                    : "默认居中";
                string lockLabel = SelectionShowcaseOverlay.ShopPosLocked ? "已锁定位置" : "未锁定（可直接拖动）";
                _showcasePosStatusText.text = $"弹窗当前状态：{posLabel} · {lockLabel}";
            }
            if (_fontValueText != null) _fontValueText.text = FormatFontDelta(MatchEconomyPreferences.FontDelta);
        }
    }
}
