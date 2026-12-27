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
        private Toggle _showHoverDetailToggle;
        private Slider _scaleSlider;
        private Text _scaleText;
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
            GameObject mainCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_LandingThreat", 336f);
            Text title = XingShuUIFactory.CreateText(mainCard, "Title", "落点受击预警（PVE）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatEnabled", "启用", LandingThreatRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text desc = XingShuUIFactory.CreateText(mainCard, "Description",
                "你选择方向时，在每个落点旁边贴一张纸条，写出停在那里被怪物打到的可能性，头像是最可能打到你的怪物。用怪物突击门选怪物时，贴在每只怪物下面。红纸表示五成以上，“可能”表示它朝哪边走还不确定。屏幕右侧的“提示”按钮可以收起，再点恢复。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 56f, 40f);

            // Row 1 toggles
            _onlySelfToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatOnlySelf", "仅自己选方向时显示", LandingThreatRuntime.OnlySelf,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetOnlySelf(value); });
            XingShuViewCardHelper.PlaceTopLeft(_onlySelfToggle.GetComponent<RectTransform>(), new Vector2(20f, -114f), new Vector2(180f, 30f));

            _remoteDiceToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatRemoteDice", "遥控骰子选点时显示", LandingThreatRuntime.ShowOnRemoteDice,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetShowOnRemoteDice(value); });
            XingShuViewCardHelper.PlaceTopLeft(_remoteDiceToggle.GetComponent<RectTransform>(), new Vector2(216f, -114f), new Vector2(186f, 30f));

            // Row 2 toggle
            _showHoverDetailToggle = XingShuUIFactory.CreateToggle(mainCard, "LandingThreatHoverDetail", "指着落点时列出是哪几只怪物", LandingThreatRuntime.ShowHoverDetail,
                value => { if (!_suppressCallbacks) LandingThreatRuntime.SetShowHoverDetail(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showHoverDetailToggle.GetComponent<RectTransform>(), new Vector2(20f, -152f), new Vector2(260f, 30f));

            // Slider
            XingShuViewCardHelper.AddPercentSliderRow(mainCard, "LandingThreatScale", "纸条大小（60%–180%）", 194f,
                XingShuConfigKeys.LandingThreatScaleMin, XingShuConfigKeys.LandingThreatScaleMax,
                LandingThreatRuntime.BadgeScale,
                v => { LandingThreatRuntime.SetBadgeScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _scaleSlider, out _scaleText, _peek);

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(mainCard, "ResetLandingThreat", "恢复默认设置",
                () => { LandingThreatRuntime.ResetDefaults(); UpdateSync(); afterReset?.Invoke(); }, 156f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(resetBtn.GetComponent<RectTransform>(), new Vector2(20f, -280f), new Vector2(156f, 32f));
            afterReset = _peek.After(resetBtn);

            // Card 2: 每个落点的情况
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_LandingThreatOverview", 280f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "Title", "现在的落点", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -14f), new Vector2(320f, 26f));

            _summaryText = XingShuUIFactory.CreateText(infoCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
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
            if (_showHoverDetailToggle != null && _showHoverDetailToggle.isOn != LandingThreatRuntime.ShowHoverDetail)
                _showHoverDetailToggle.isOn = LandingThreatRuntime.ShowHoverDetail;

            float sc = LandingThreatRuntime.BadgeScale;
            if (_scaleSlider != null && Mathf.Abs(_scaleSlider.value - sc) > 0.005f) _scaleSlider.value = sc;
            if (_scaleText != null) _scaleText.text = $"{Mathf.RoundToInt(sc * 100f)}%";
            _suppressCallbacks = false;
        }
    }
}
