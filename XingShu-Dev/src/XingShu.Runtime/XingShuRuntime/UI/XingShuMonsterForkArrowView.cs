using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Map Fork-Direction Priority Arrows (分叉路口走向箭头, Tab 34, <c>monster-fork-arrows</c>).
    /// Strictly gated by its own <c>.module</c>; completely hidden and unloaded when uninstalled.
    /// </summary>
    internal sealed class XingShuMonsterForkArrowView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _pveOnlyToggle;
        private Toggle _rankNumToggle;
        private Toggle _showQuickToggle;
        private Toggle _lockToggle;
        private Slider _scaleSlider;
        private Text _scaleText;
        private Slider _alphaSlider;
        private Text _alphaText;
        private Text _summaryText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuMonsterForkArrowView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MonsterForkArrows", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MonsterForkArrowScrollView", out GameObject content);

            // Card 1: 地图分叉路口红黄绿走向箭头设置
            GameObject mainCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterForkArrows", 386f);
            Text title = XingShuUIFactory.CreateText(mainCard, "Title", "分叉路口走向箭头（红 ＞ 黄 ＞ 绿）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(mainCard, "ForkArrowEnabled", "启用地图箭头", MonsterForkArrowRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) MonsterForkArrowRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text desc = XingShuUIFactory.CreateText(mainCard, "Description",
                "在棋盘所有分叉路口绘制高对比度方向箭头，直观标示怪物默认出口优先级：红色（第1优先）＞ 黄色（第2优先）＞ 绿色（第3优先）；四岔口第4出口为天蓝色。回合初或本格战后站在分叉口时怪物 99.7% 按此顺位起步；移动途中优先追击前方最近玩家。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 54f, 40f);

            // Row 1 toggles
            _pveOnlyToggle = XingShuUIFactory.CreateToggle(mainCard, "ForkArrowPveOnly", "仅 PVE 显示", MonsterForkArrowRuntime.PveOnly,
                value => { if (!_suppressCallbacks) MonsterForkArrowRuntime.SetPveOnly(value); });
            XingShuViewCardHelper.PlaceTopLeft(_pveOnlyToggle.GetComponent<RectTransform>(), new Vector2(20f, -112f), new Vector2(150f, 30f));

            _rankNumToggle = XingShuUIFactory.CreateToggle(mainCard, "ForkArrowRankNum", "显示 1/2/3 序号", MonsterForkArrowRuntime.ShowRankNumber,
                value => { if (!_suppressCallbacks) MonsterForkArrowRuntime.SetShowRankNumber(value); });
            XingShuViewCardHelper.PlaceTopLeft(_rankNumToggle.GetComponent<RectTransform>(), new Vector2(186f, -112f), new Vector2(170f, 30f));

            _showQuickToggle = XingShuUIFactory.CreateToggle(mainCard, "ForkArrowShowQuick", "局内快捷胶囊", MonsterForkArrowRuntime.ShowToggle,
                value => { if (!_suppressCallbacks) MonsterForkArrowRuntime.SetShowToggle(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showQuickToggle.GetComponent<RectTransform>(), new Vector2(20f, -150f), new Vector2(150f, 30f));

            _lockToggle = XingShuUIFactory.CreateToggle(mainCard, "ForkArrowLockQuick", "锁定胶囊位置", MonsterForkArrowRuntime.UiLocked,
                value => { if (!_suppressCallbacks) MonsterForkArrowRuntime.SetUiLocked(value); });
            XingShuViewCardHelper.PlaceTopLeft(_lockToggle.GetComponent<RectTransform>(), new Vector2(186f, -150f), new Vector2(170f, 30f));

            // Sliders
            XingShuViewCardHelper.AddPercentSliderRow(mainCard, "ForkArrowScale", "箭头大小缩放（60%–180%）", 194f,
                XingShuConfigKeys.MonsterForkArrowsScaleMin, XingShuConfigKeys.MonsterForkArrowsScaleMax,
                MonsterForkArrowRuntime.ArrowScale,
                v => { MonsterForkArrowRuntime.SetArrowScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _scaleSlider, out _scaleText);

            XingShuViewCardHelper.AddPercentSliderRow(mainCard, "ForkArrowAlpha", "箭头不透明度（35%–100%）", 252f,
                XingShuConfigKeys.MonsterForkArrowsAlphaMin, XingShuConfigKeys.MonsterForkArrowsAlphaMax,
                MonsterForkArrowRuntime.ArrowAlpha,
                v => { MonsterForkArrowRuntime.SetArrowAlpha(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _alphaSlider, out _alphaText);

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(mainCard, "ResetForkArrows", "重置默认外观与位置",
                () => { MonsterForkArrowRuntime.ResetLayout(); UpdateSync(); }, 182f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(resetBtn.GetComponent<RectTransform>(), new Vector2(20f, -330f), new Vector2(182f, 32f));

            // Card 2: 当前地图分叉口优先级明细
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterForkOverview", 270f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "Title", "当前地图分叉顺位核验表", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -14f), new Vector2(320f, 26f));

            _summaryText = XingShuUIFactory.CreateText(infoCard, "Summary", "等待进入对局", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _summaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_summaryText.rectTransform, 48f, 206f, 40f);
        }

        internal void UpdateSync()
        {
            if (_summaryText != null && _summaryText.text != MonsterForkArrowRuntime.Summary)
                _summaryText.text = MonsterForkArrowRuntime.Summary;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != MonsterForkArrowRuntime.IsEnabled)
                _enabledToggle.isOn = MonsterForkArrowRuntime.IsEnabled;
            if (_pveOnlyToggle != null && _pveOnlyToggle.isOn != MonsterForkArrowRuntime.PveOnly)
                _pveOnlyToggle.isOn = MonsterForkArrowRuntime.PveOnly;
            if (_rankNumToggle != null && _rankNumToggle.isOn != MonsterForkArrowRuntime.ShowRankNumber)
                _rankNumToggle.isOn = MonsterForkArrowRuntime.ShowRankNumber;
            if (_showQuickToggle != null && _showQuickToggle.isOn != MonsterForkArrowRuntime.ShowToggle)
                _showQuickToggle.isOn = MonsterForkArrowRuntime.ShowToggle;
            if (_lockToggle != null && _lockToggle.isOn != MonsterForkArrowRuntime.UiLocked)
                _lockToggle.isOn = MonsterForkArrowRuntime.UiLocked;

            float sc = MonsterForkArrowRuntime.ArrowScale;
            if (_scaleSlider != null && Mathf.Abs(_scaleSlider.value - sc) > 0.005f) _scaleSlider.value = sc;
            if (_scaleText != null) _scaleText.text = $"{Mathf.RoundToInt(sc * 100f)}%";

            float al = MonsterForkArrowRuntime.ArrowAlpha;
            if (_alphaSlider != null && Mathf.Abs(_alphaSlider.value - al) > 0.005f) _alphaSlider.value = al;
            if (_alphaText != null) _alphaText.text = $"{Mathf.RoundToInt(al * 100f)}%";
            _suppressCallbacks = false;
        }
    }
}
