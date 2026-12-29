using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Defense &amp; Evade Hint Assistant (防御闪避提示助手, Tab 13, <c>defense-hint</c>).
    /// Decoupled from <c>combat-card-points</c> (BattleCardPointHint).
    /// </summary>
    internal sealed class XingShuCombatPointsView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _defenseHintToggle;
        private Slider _defenseHintScaleSlider;
        private Text _defenseHintScaleText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuCombatPointsView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_DefenseHint", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "DefenseHintScrollView", out GameObject content);

            GameObject defCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_DefenseHint", 204f);
            Text defTitle = XingShuUIFactory.CreateText(defCard, "Title", "防御闪避提示助手", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(defTitle.rectTransform, new Vector2(20f, -14f), new Vector2(450f, 28f));

            Text defDesc = XingShuUIFactory.CreateText(defCard, "Description",
                "选牌阶段结合手里的牌和等效血量（含赤红之毒/食品中毒与减伤）给出出牌建议，进攻和防守都有；没有牌可出时不提示。\n进入骰子阶段后仅对比防御与闪避存活率，选完自动隐藏。",
                13, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(defDesc.rectTransform, 50f, 52f, 40f);

            _defenseHintToggle = XingShuUIFactory.CreateToggle(defCard, "EnableDefenseHint", "显示提示", DefensePointHint.IsEnabled,
                value => { if (!_suppressCallbacks) DefensePointHint.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_defenseHintToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(160f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(defCard, "DefenseHintScale", "提示面板大小（70%–160%）", 118f,
                XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax,
                DefensePointHint.Scale,
                v => { DefensePointHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _defenseHintScaleSlider, out _defenseHintScaleText, _peek);
        }

        internal void UpdateSync()
        {
            float defScale = DefensePointHint.Scale;
            _suppressCallbacks = true;
            if (_defenseHintToggle != null && _defenseHintToggle.isOn != DefensePointHint.IsEnabled)
                _defenseHintToggle.isOn = DefensePointHint.IsEnabled;
            if (_defenseHintScaleSlider != null && Mathf.Abs(_defenseHintScaleSlider.value - defScale) > 0.005f)
                _defenseHintScaleSlider.value = defScale;
            _suppressCallbacks = false;
            if (_defenseHintScaleText != null) _defenseHintScaleText.text = $"{Mathf.RoundToInt(defScale * 100f)}%";
        }
    }
}
