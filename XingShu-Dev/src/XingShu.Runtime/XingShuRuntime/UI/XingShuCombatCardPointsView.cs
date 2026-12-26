using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Battle Card Points Hint (战斗牌点数提示, Tab 14, <c>combat-card-points</c>).
    /// </summary>
    internal sealed class XingShuCombatCardPointsView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _battleCardHintToggle;
        private Toggle _battleCardShowOthersToggle;
        private Toggle _battleCardLockToggle;
        private Slider _battleCardScaleSlider;
        private Slider _battleCardMarginXSlider;
        private Slider _battleCardYSlider;
        private Text _battleCardScaleText;
        private Text _battleCardMarginXText;
        private Text _battleCardYText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuCombatCardPointsView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_CombatCardPoints", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "CombatCardPointsScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_BattleCardPointHint", 332f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "战斗牌点数提示", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "战斗中展示原生已出卡面、卡牌实际点数、收窄后牌后数值、双全力攻击提醒与实时判定骰；未锁定时可局内拖动。",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 40f, 24f, 40f);

            _battleCardHintToggle = XingShuUIFactory.CreateToggle(card, "EnableBattleCardHint", "显示点数", BattleCardPointHint.IsEnabled,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_battleCardHintToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(165f, 34f));

            _battleCardLockToggle = XingShuUIFactory.CreateToggle(card, "BattleCardLockToggle", "锁定位置（禁止拖动）", BattleCardPointHint.Locked,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetLocked(value); });
            XingShuViewCardHelper.PlaceTopLeft(_battleCardLockToggle.GetComponent<RectTransform>(), new Vector2(20f, -70f), new Vector2(240f, 32f));

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetBattleCardLayout", "恢复默认",
                () => { BattleCardPointHint.ResetLayout(); UpdateSync(); afterReset?.Invoke(); }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -70f), new Vector2(104f, 30f));
            afterReset = _peek.After(resetBtn);

            _battleCardShowOthersToggle = XingShuUIFactory.CreateToggle(card, "BattleCardShowOthersToggle", "显示他人战斗点数", BattleCardPointHint.ShowForOthers,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetShowForOthers(value); });
            XingShuViewCardHelper.PlaceTopLeft(_battleCardShowOthersToggle.GetComponent<RectTransform>(), new Vector2(20f, -108f), new Vector2(240f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardScale", "显示大小（60%–180%）", 148f,
                XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax,
                BattleCardPointHint.Scale,
                v => { BattleCardPointHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardScaleSlider, out _battleCardScaleText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardMarginX", "两侧水平边距（0%–45%）", 202f,
                0f, 0.45f, Mathf.Clamp(BattleCardPointHint.AtkX, 0f, 0.45f),
                v => { BattleCardPointHint.SetMirrorMarginX(v); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardMarginXSlider, out _battleCardMarginXText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardY", "垂直位置 Y（上 → 下）", 256f,
                0f, 1f, BattleCardPointHint.AtkY,
                v => { BattleCardPointHint.SetUnifiedY(v); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardYSlider, out _battleCardYText, _peek);
        }

        internal void UpdateSync()
        {
            float scale = BattleCardPointHint.Scale;
            float marginX = Mathf.Clamp(BattleCardPointHint.AtkX, 0f, 0.45f);
            float posY = BattleCardPointHint.AtkY;
            bool locked = BattleCardPointHint.Locked;
            bool showOthers = BattleCardPointHint.ShowForOthers;
            _suppressCallbacks = true;
            if (_battleCardHintToggle != null && _battleCardHintToggle.isOn != BattleCardPointHint.IsEnabled)
                _battleCardHintToggle.isOn = BattleCardPointHint.IsEnabled;
            if (_battleCardShowOthersToggle != null && _battleCardShowOthersToggle.isOn != showOthers)
                _battleCardShowOthersToggle.isOn = showOthers;
            if (_battleCardScaleSlider != null && Mathf.Abs(_battleCardScaleSlider.value - scale) > 0.005f)
                _battleCardScaleSlider.value = scale;
            if (_battleCardMarginXSlider != null && Mathf.Abs(_battleCardMarginXSlider.value - marginX) > 0.005f)
                _battleCardMarginXSlider.value = marginX;
            if (_battleCardYSlider != null && Mathf.Abs(_battleCardYSlider.value - posY) > 0.005f)
                _battleCardYSlider.value = posY;
            if (_battleCardLockToggle != null && _battleCardLockToggle.isOn != locked)
                _battleCardLockToggle.isOn = locked;
            _suppressCallbacks = false;
            if (_battleCardScaleText != null) _battleCardScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_battleCardMarginXText != null) _battleCardMarginXText.text = $"{Mathf.RoundToInt(BattleCardPointHint.AtkX * 100f)}%";
            if (_battleCardYText != null) _battleCardYText.text = $"{Mathf.RoundToInt(posY * 100f)}%";
        }
    }
}
