using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Merged page view for Defense &amp; Battle Card Points (防御与卡牌点数, Tab 13):
    /// combines DefensePointHint and BattleCardPointHint settings in one scrollable panel.
    /// </summary>
    internal sealed class XingShuCombatPointsView
    {
        private readonly GameObject _root;
        private Toggle _defenseHintToggle;
        private Slider _defenseHintScaleSlider;
        private Text _defenseHintScaleText;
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

        internal XingShuCombatPointsView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_CombatPoints", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "CombatPointsScrollView", out GameObject content);

            // Card 1: 防御点数提示
            GameObject defCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_DefenseHint", 192f);
            Text defTitle = XingShuUIFactory.CreateText(defCard, "Title", "防御与出牌建议提示", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(defTitle.rectTransform, new Vector2(20f, -14f), new Vector2(450f, 28f));

            Text defDesc = XingShuUIFactory.CreateText(defCard, "Description",
                "选牌阶段自动结合可用防御牌、等效血量（含毒伤与减伤）给出出牌建议；无防牌时不冗余提示出防卡。\n进入骰子阶段后仅对比防御与闪避存活率，选完自动隐藏。",
                13, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(defDesc.rectTransform, 50f, 52f, 40f);

            _defenseHintToggle = XingShuUIFactory.CreateToggle(defCard, "EnableDefenseHint", "显示提示", DefensePointHint.IsEnabled,
                value => { if (!_suppressCallbacks) DefensePointHint.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_defenseHintToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(160f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(defCard, "DefenseHintScale", "提示面板大小（70%–160%）", 114f,
                XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax,
                DefensePointHint.Scale,
                v => { DefensePointHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _defenseHintScaleSlider, out _defenseHintScaleText);

            // Card 2: 战斗卡牌点数提示
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_BattleCardPointHint", 322f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "战斗卡牌点数提示", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "战斗中展示原生已出卡面、卡牌实际点数、收窄后牌后数值与实时判定骰；未锁定时可局内拖动",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 40f, 20f, 40f);

            _battleCardHintToggle = XingShuUIFactory.CreateToggle(card, "EnableBattleCardHint", "显示点数", BattleCardPointHint.IsEnabled,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_battleCardHintToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(165f, 34f));

            _battleCardLockToggle = XingShuUIFactory.CreateToggle(card, "BattleCardLockToggle", "锁定位置（禁止拖动）", BattleCardPointHint.Locked,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetLocked(value); });
            XingShuViewCardHelper.PlaceTopLeft(_battleCardLockToggle.GetComponent<RectTransform>(), new Vector2(20f, -66f), new Vector2(240f, 32f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetBattleCardLayout", "恢复默认",
                () => { BattleCardPointHint.ResetLayout(); UpdateSync(); }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -66f), new Vector2(104f, 30f));

            _battleCardShowOthersToggle = XingShuUIFactory.CreateToggle(card, "BattleCardShowOthersToggle", "显示他人战斗点数", BattleCardPointHint.ShowForOthers,
                value => { if (!_suppressCallbacks) BattleCardPointHint.SetShowForOthers(value); });
            XingShuViewCardHelper.PlaceTopLeft(_battleCardShowOthersToggle.GetComponent<RectTransform>(), new Vector2(20f, -104f), new Vector2(240f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardScale", "显示大小（60%–180%）", 144f,
                XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax,
                BattleCardPointHint.Scale,
                v => { BattleCardPointHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardScaleSlider, out _battleCardScaleText);

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardMarginX", "两侧水平边距（0%–45%）", 198f,
                0f, 0.45f, Mathf.Clamp(BattleCardPointHint.AtkX, 0f, 0.45f),
                v => { BattleCardPointHint.SetMirrorMarginX(v); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardMarginXSlider, out _battleCardMarginXText);

            XingShuViewCardHelper.AddPercentSliderRow(card, "BattleCardY", "垂直位置 Y（上 → 下）", 252f,
                0f, 1f, BattleCardPointHint.AtkY,
                v => { BattleCardPointHint.SetUnifiedY(v); UpdateSync(); },
                () => _suppressCallbacks,
                out _battleCardYSlider, out _battleCardYText);
        }

        internal void UpdateSync()
        {
            float defScale = DefensePointHint.Scale;
            float scale = BattleCardPointHint.Scale;
            float marginX = Mathf.Clamp(BattleCardPointHint.AtkX, 0f, 0.45f);
            float posY = BattleCardPointHint.AtkY;
            bool locked = BattleCardPointHint.Locked;
            bool showOthers = BattleCardPointHint.ShowForOthers;
            _suppressCallbacks = true;
            if (_defenseHintToggle != null && _defenseHintToggle.isOn != DefensePointHint.IsEnabled)
                _defenseHintToggle.isOn = DefensePointHint.IsEnabled;
            if (_defenseHintScaleSlider != null && Mathf.Abs(_defenseHintScaleSlider.value - defScale) > 0.005f)
                _defenseHintScaleSlider.value = defScale;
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
            if (_defenseHintScaleText != null) _defenseHintScaleText.text = $"{Mathf.RoundToInt(defScale * 100f)}%";
            if (_battleCardScaleText != null) _battleCardScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_battleCardMarginXText != null) _battleCardMarginXText.text = $"{Mathf.RoundToInt(BattleCardPointHint.AtkX * 100f)}%";
            if (_battleCardYText != null) _battleCardYText.text = $"{Mathf.RoundToInt(posY * 100f)}%";
        }
    }
}
