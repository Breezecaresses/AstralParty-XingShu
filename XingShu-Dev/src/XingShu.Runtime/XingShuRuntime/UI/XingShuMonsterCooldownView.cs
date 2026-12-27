using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Monster Status (怪物状态, Tab 12, <c>monster-status</c>).
    /// </summary>
    internal sealed class XingShuMonsterCooldownView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;
        private Toggle _showRewardToggle;
        private Toggle _showCounterToggle;
        private Toggle _showCooldownToggle;
        private Toggle _showHeadToggle;
        private Slider _scaleSlider;
        private Text _scaleValue;
        private Text _summaryText;
        private bool _suppressCallbacks;
        private double _nextRefresh;

        internal GameObject Root => _root;

        internal XingShuMonsterCooldownView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MonsterStatus", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MonsterStatusScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterStatus", 326f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "怪物名牌", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "MonsterStatusEnabled", "头顶显示状态", MonsterCooldownRuntime.IsEnabled, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetEnabled(value);
            });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 32f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "怪物名上方依次显示它自己的像素头像与编号、技能冷却、击飞率、预计星币和反击图标，其中击飞率在「击飞预测」中开关。\n鼠标停在上面（手机上按住）可查看说明，拖动地图时除外。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 44f, 40f);

            _showRewardToggle = XingShuUIFactory.CreateToggle(card, "ShowReward", "预计击飞奖励", MonsterCooldownRuntime.ShowReward, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowReward(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showRewardToggle.GetComponent<RectTransform>(), new Vector2(290f, -104f), new Vector2(260f, 30f));

            _showCounterToggle = XingShuUIFactory.CreateToggle(card, "ShowCounter", "反击图标", MonsterCooldownRuntime.ShowCounter, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowCounter(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showCounterToggle.GetComponent<RectTransform>(), new Vector2(20f, -104f), new Vector2(280f, 30f));

            _showCooldownToggle = XingShuUIFactory.CreateToggle(card, "ShowCooldown", "显示主动技能冷却", MonsterCooldownRuntime.ShowCooldown, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowCooldown(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showCooldownToggle.GetComponent<RectTransform>(), new Vector2(20f, -146f), new Vector2(240f, 30f));

            _showHeadToggle = XingShuUIFactory.CreateToggle(card, "ShowHead", "像素头像与编号", MonsterCooldownRuntime.ShowHead, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowHead(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showHeadToggle.GetComponent<RectTransform>(), new Vector2(290f, -146f), new Vector2(260f, 30f));

            Text scaleLabel = XingShuUIFactory.CreateText(card, "ScaleLabel", "名牌与状态大小（70%–180%）", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(scaleLabel.rectTransform, new Vector2(20f, -188f), new Vector2(300f, 22f));

            _scaleValue = XingShuUIFactory.CreateText(card, "ScaleValue", FormatScale(MonsterCooldownRuntime.Scale), 13, XingShuUITheme.NumericAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopRight(_scaleValue.rectTransform, new Vector2(-148f, -188f), new Vector2(90f, 22f));

            Action afterReset = null;
            Button resetScaleBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetScaleBtn", "恢复默认大小", () =>
            {
                MonsterCooldownRuntime.ResetScale();
                UpdateSync();
                afterReset?.Invoke();
            }, 120f, 26f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetScaleBtn.GetComponent<RectTransform>(), new Vector2(-20f, -186f), new Vector2(120f, 26f));
            afterReset = _peek.After(resetScaleBtn);

            Action onPeekScale = null;
            _scaleSlider = XingShuUIFactory.CreateSlider(card, "ScaleSlider",
                Mathf.RoundToInt(XingShuConfigKeys.MonsterStatusScaleMin * 100f),
                Mathf.RoundToInt(XingShuConfigKeys.MonsterStatusScaleMax * 100f),
                Mathf.RoundToInt(MonsterCooldownRuntime.Scale * 100f),
                value =>
                {
                    if (_suppressCallbacks) return;
                    float s = value / 100f;
                    MonsterCooldownRuntime.SetScale(s);
                    if (_scaleValue != null) _scaleValue.text = FormatScale(MonsterCooldownRuntime.Scale);
                    onPeekScale?.Invoke();
                });
            _scaleSlider.wholeNumbers = true;
            XingShuViewCardHelper.PlaceStretchTop(_scaleSlider.GetComponent<RectTransform>(), 218f, 30f, 40f);
            onPeekScale = _peek.After(_scaleSlider, scaleLabel, _scaleValue);

            Text tip = XingShuUIFactory.CreateText(card, "Tip",
                "拖动大小滑条时面板会自动半透明，方便实时查看怪物头顶缩放效果。\n秒表中的数字为剩余轮数（含推算），外圈随冷却逐格填满。对勾表示冷却完毕，红叉表示本轮禁用，问号表示未知。",
                11, XingShuUITheme.MutedText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(tip.rectTransform, 256f, 54f, 40f);

            GameObject listCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterLiveList", 268f);
            Text listTitle = XingShuUIFactory.CreateText(listCard, "ListTitle", "场上存活怪物实时总览", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(listTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 26f));

            _summaryText = XingShuUIFactory.CreateText(listCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _summaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_summaryText.rectTransform, 48f, 206f, 40f);
        }

        private static string FormatScale(float scale) => Mathf.RoundToInt(scale * 100f) + "%";

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != MonsterCooldownRuntime.IsEnabled)
                _enabledToggle.isOn = MonsterCooldownRuntime.IsEnabled;
            if (_showRewardToggle != null && _showRewardToggle.isOn != MonsterCooldownRuntime.ShowReward)
                _showRewardToggle.isOn = MonsterCooldownRuntime.ShowReward;
            if (_showCounterToggle != null && _showCounterToggle.isOn != MonsterCooldownRuntime.ShowCounter)
                _showCounterToggle.isOn = MonsterCooldownRuntime.ShowCounter;
            if (_showCooldownToggle != null && _showCooldownToggle.isOn != MonsterCooldownRuntime.ShowCooldown)
                _showCooldownToggle.isOn = MonsterCooldownRuntime.ShowCooldown;
            if (_showHeadToggle != null && _showHeadToggle.isOn != MonsterCooldownRuntime.ShowHead)
                _showHeadToggle.isOn = MonsterCooldownRuntime.ShowHead;
            int pct = Mathf.RoundToInt(MonsterCooldownRuntime.Scale * 100f);
            if (_scaleSlider != null && Mathf.RoundToInt(_scaleSlider.value) != pct)
                _scaleSlider.value = pct;
            if (_scaleValue != null)
                _scaleValue.text = pct + "%";
            _suppressCallbacks = false;

            double now = ThinkingClock.RealSeconds();
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + 0.25;
                if (_summaryText != null)
                {
                    string next = MonsterCooldownRuntime.GetStatusSummary();
                    if (_summaryText.text != next) _summaryText.text = next;
                }
            }
        }
    }
}
