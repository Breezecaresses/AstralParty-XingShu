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
        private Toggle _windowVisibleToggle;
        private Toggle _shopShowcaseToggle;
        private Toggle _autoHideToggle;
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
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ShopTrackerScrollView", out GameObject content);

            // Card 1: 商店购牌浮窗与他人选卡框
            GameObject card1 = XingShuViewCardHelper.CreateCardContainer(content, "Card_ShopWindowControl", 232f);
            Text title1 = XingShuUIFactory.CreateText(card1, "Title", "商店购牌浮窗与他人货架透视", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title1.rectTransform, new Vector2(20f, -14f), new Vector2(400f, 28f));

            _windowVisibleToggle = XingShuUIFactory.CreateToggle(card1, "ShopWindowVisible", "显示购牌记录窗", MatchShopPanel.IsVisible,
                v => { if (!_suppressCallbacks) MatchShopPanel.SetVisible(v); });
            XingShuViewCardHelper.PlaceTopRight(_windowVisibleToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 32f));

            Text desc1 = XingShuUIFactory.CreateText(card1, "Description",
                "独立追踪 PVE / PVP / 贩卖机商店货架、购入卡牌、免费张数与队友 ATM 转账记录；他人逛店时弹出游戏原生 UICom_Card 选卡框实时高亮已购卡牌。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc1.rectTransform, 48f, 40f, 40f);

            _shopShowcaseToggle = XingShuUIFactory.CreateToggle(card1, "ShopShowcaseToggle", "他人逛店弹出原生选卡框", SelectionShowcaseOverlay.ShopEnabled,
                v => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetShopEnabled(v); });
            XingShuViewCardHelper.PlaceTopLeft(_shopShowcaseToggle.GetComponent<RectTransform>(), new Vector2(20f, -96f), new Vector2(280f, 32f));

            _autoHideToggle = XingShuUIFactory.CreateToggle(card1, "ShopAutoHideToggle", "选定/关店后 10 秒自动收起", SelectionShowcaseOverlay.AutoHide,
                v => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetAutoHide(v); });
            XingShuViewCardHelper.PlaceTopLeft(_autoHideToggle.GetComponent<RectTransform>(), new Vector2(20f, -134f), new Vector2(300f, 32f));

            Button resetPosBtn = XingShuViewCardHelper.CreateActionButton(card1, "ResetShopPos", "重置浮窗位置",
                () => MatchShopPanel.ResetPosition(), 132f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(resetPosBtn.GetComponent<RectTransform>(), new Vector2(20f, -182f), new Vector2(132f, 32f));

            // Card 2: 商店记录显示选项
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
                out _fontSlider, out _fontValueText);
        }

        private static string FormatFontDelta(int delta) => delta > 0 ? $"+{delta}px" : (delta < 0 ? $"{delta}px" : "标准");

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_windowVisibleToggle != null) _windowVisibleToggle.SetIsOnWithoutNotify(MatchShopPanel.IsVisible);
            if (_shopShowcaseToggle != null) _shopShowcaseToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ShopEnabled);
            if (_autoHideToggle != null) _autoHideToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.AutoHide);
            if (_shopColorToggle != null) _shopColorToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopColorByCardType);
            if (_shopCostToggle != null) _shopCostToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowCardCost);
            if (_shopUnboughtToggle != null) _shopUnboughtToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopShowUnboughtShelf);
            if (_shopAggregateToggle != null) _shopAggregateToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopAggregateCards);
            if (_shopHideEmptyToggle != null) _shopHideEmptyToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ShopHideEmptyVisits);
            if (_fontSlider != null) _fontSlider.SetValueWithoutNotify(MatchEconomyPreferences.FontDelta);
            _suppressCallbacks = false;

            if (_fontValueText != null) _fontValueText.text = FormatFontDelta(MatchEconomyPreferences.FontDelta);
        }
    }
}
