using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Landing Tile Threat Counter (落点受击预警, Tab 35, <c>landing-threat-count</c>).
    /// Strictly gated by its own <c>.module</c>; completely hidden and unloaded when uninstalled.
    /// </summary>
    internal sealed class XingShuLandingThreatView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;
        private Toggle _onlySelfToggle;
        private Toggle _remoteDiceToggle;
        private Toggle _includeSpeedToggle;
        private Toggle _showDistanceToggle;
        private Toggle _showHoverDetailToggle;
        private Slider _budgetSlider;
        private Text _budgetText;
        private Slider _scaleSlider;
        private Text _scaleText;
        private Slider _offsetYSlider;
        private Text _offsetYText;
        private Text _summaryText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuLandingThreatView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_LandingThreat", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "LandingThreatScrollView", out GameObject content);

            // Card 1: 落点受击预警主设置
            GameObject mainCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_LandingThreat", 494f);
            Text title = XingShuUIFactory.CreateText(mainCard, "Title", "寻路落点受击预警（PVE）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatEnabled", "启用落点预警", LandingThreatRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text desc = XingShuUIFactory.CreateText(mainCard, "Description",
                "在玩家投骰寻路（及遥控骰子选点）的每个最终落点上，实时推演并标注「有多少只怪能打到你」。算法会将你的站位反事实模拟至该落点，完整结合 4.3 万场实测分叉索敌顺位、队友挡路/分担、嘲讽、罪证追击与隐匿免战，并区分必追与分叉随机（如 1~2怪）。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 56f, 40f);

            // Row 1 toggles
            _onlySelfToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatOnlySelf", "仅自己寻路时显示", LandingThreatRuntime.OnlySelf,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetOnlySelf(value); });
            XingShuViewCardHelper.PlaceTopLeft(_onlySelfToggle.GetComponent<RectTransform>(), new Vector2(20f, -114f), new Vector2(180f, 30f));

            _remoteDiceToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatRemoteDice", "联动遥控骰子选点", LandingThreatRuntime.ShowOnRemoteDice,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetShowOnRemoteDice(value); });
            XingShuViewCardHelper.PlaceTopLeft(_remoteDiceToggle.GetComponent<RectTransform>(), new Vector2(216f, -114f), new Vector2(186f, 30f));

            // Row 2 toggles
            _includeSpeedToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatIncludeSpeed", "计入怪物移速增减益", LandingThreatRuntime.IncludeMonsterSpeed,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetIncludeMonsterSpeed(value); });
            XingShuViewCardHelper.PlaceTopLeft(_includeSpeedToggle.GetComponent<RectTransform>(), new Vector2(20f, -152f), new Vector2(180f, 30f));

            _showDistanceToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatShowDist", "落点显示最近距离", LandingThreatRuntime.ShowDistance,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetShowDistance(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showDistanceToggle.GetComponent<RectTransform>(), new Vector2(216f, -152f), new Vector2(186f, 30f));

            // Row 3 toggle
            _showHoverDetailToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatHoverDetail", "悬停落点展开威胁怪物明细", LandingThreatRuntime.ShowHoverDetail,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetShowHoverDetail(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showHoverDetailToggle.GetComponent<RectTransform>(), new Vector2(20f, -190f), new Vector2(260f, 30f));

            // Sliders
            XingShuViewCardHelper.AddSliderRow(mainCard, "LandingThreatBudget", "怪物基础最大推演步数（6–12 格，默认 10 格）", 232f,
                LandingThreatMath.MinBudgetSteps, LandingThreatMath.MaxBudgetSteps,
                LandingThreatRuntime.MaxDiceBudget,
                LandingThreatRuntime.MaxDiceBudget + " 格",
                v => { LandingThreatRuntime.SetMaxDiceBudget(Mathf.RoundToInt(v)); UpdateSync(); },
                () => _suppressCallbacks,
                out _budgetSlider, out _budgetText);
            if (_budgetSlider != null) _budgetSlider.wholeNumbers = true;

            XingShuViewCardHelper.AddPercentSliderRow(mainCard, "LandingThreatScale", "落点胶囊缩放（60%–180%）", 292f,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax,
                LandingThreatRuntime.BadgeScale,
                v => { LandingThreatRuntime.SetBadgeScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _scaleSlider, out _scaleText, _peek);

            XingShuViewCardHelper.AddSliderRow(mainCard, "LandingThreatOffsetY", "胶囊垂直位置微调（-60 ~ +60 px）", 352f,
                XingShuConfigKeys.LandingThreatOffsetYMin, XingShuConfigKeys.LandingThreatOffsetYMax,
                LandingThreatRuntime.BadgeOffsetY,
                Mathf.RoundToInt(LandingThreatRuntime.BadgeOffsetY) + " px",
                v => { LandingThreatRuntime.SetBadgeOffsetY(Mathf.Round(v)); UpdateSync(); },
                () => _suppressCallbacks,
                out _offsetYSlider, out _offsetYText, _peek);

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(mainCard, "ResetLandingThreat", "恢复默认设置",
                () => { LandingThreatRuntime.ResetDefaults(); UpdateSync(); afterReset?.Invoke(); }, 156f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(resetBtn.GetComponent<RectTransform>(), new Vector2(20f, -438f), new Vector2(156f, 32f));
            afterReset = _peek.After(resetBtn);

            // Card 2: 当前落点受击明细
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_LandingThreatOverview", 280f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "Title", "当前寻路落点威胁明细", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -14f), new Vector2(320f, 26f));

            _summaryText = XingShuUIFactory.CreateText(infoCard, "Summary", "等待进入 PVE 对局", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _summaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_summaryText.rectTransform, 48f, 216f, 40f);
        }

        internal void UpdateSync()
        {
            if (_summaryText != null && _summaryText.text != LandingThreatRuntime.Summary)
                _summaryText.text = LandingThreatRuntime.Summary;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != LandingThreatRuntime.IsEnabled)
                _enabledToggle.isOn = LandingThreatRuntime.IsEnabled;
            if (_onlySelfToggle != null && _onlySelfToggle.isOn != LandingThreatRuntime.OnlySelf)
                _onlySelfToggle.isOn = LandingThreatRuntime.OnlySelf;
            if (_remoteDiceToggle != null && _remoteDiceToggle.isOn != LandingThreatRuntime.ShowOnRemoteDice)
                _remoteDiceToggle.isOn = LandingThreatRuntime.ShowOnRemoteDice;
            if (_includeSpeedToggle != null && _includeSpeedToggle.isOn != LandingThreatRuntime.IncludeMonsterSpeed)
                _includeSpeedToggle.isOn = LandingThreatRuntime.IncludeMonsterSpeed;
            if (_showDistanceToggle != null && _showDistanceToggle.isOn != LandingThreatRuntime.ShowDistance)
                _showDistanceToggle.isOn = LandingThreatRuntime.ShowDistance;
            if (_showHoverDetailToggle != null && _showHoverDetailToggle.isOn != LandingThreatRuntime.ShowHoverDetail)
                _showHoverDetailToggle.isOn = LandingThreatRuntime.ShowHoverDetail;

            int budget = LandingThreatRuntime.MaxDiceBudget;
            if (_budgetSlider != null && Mathf.Abs(_budgetSlider.value - budget) > 0.1f) _budgetSlider.value = budget;
            if (_budgetText != null) _budgetText.text = budget + " 格";

            float sc = LandingThreatRuntime.BadgeScale;
            if (_scaleSlider != null && Mathf.Abs(_scaleSlider.value - sc) > 0.005f) _scaleSlider.value = sc;
            if (_scaleText != null) _scaleText.text = $"{Mathf.RoundToInt(sc * 100f)}%";

            float oy = LandingThreatRuntime.BadgeOffsetY;
            if (_offsetYSlider != null && Mathf.Abs(_offsetYSlider.value - oy) > 0.5f) _offsetYSlider.value = oy;
            if (_offsetYText != null) _offsetYText.text = $"{Mathf.RoundToInt(oy)} px";
            _suppressCallbacks = false;
        }
    }
}
