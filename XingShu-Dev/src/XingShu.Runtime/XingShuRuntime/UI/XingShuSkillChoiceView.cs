using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Skill Choice Showcase (技能选牌透视, Tab 29, <c>skill-choice-showcase</c>):
    /// native teammate card-choice overlays for Emma's 3-choice skill and Fanny's 2-choice event skill.
    /// </summary>
    internal sealed class XingShuSkillChoiceView
    {
        private readonly GameObject _root;
        private Toggle _emmaShowcaseToggle;
        private Toggle _fannyShowcaseToggle;
        private Toggle _showcaseAutoHideToggle;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuSkillChoiceView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_SkillChoiceShowcase", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "SkillChoiceScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkillChoiceShowcase", 252f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "队友技能选牌与事件原生卡框透视", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(460f, 28f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "队友发动艾玛「可能性」三选一、芬妮「潜能激发」事件二选一或奖励选牌时，居中弹出游戏原生 UICom_Card 选卡框，实时高亮已选卡牌，支持点底栏关闭。",
                13, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 44f, 40f);

            _emmaShowcaseToggle = XingShuUIFactory.CreateToggle(card, "EmmaShowcaseToggle", "艾玛选牌原生卡框展示", SelectionShowcaseOverlay.EmmaEnabled,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetEmmaEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_emmaShowcaseToggle.GetComponent<RectTransform>(), new Vector2(20f, -104f), new Vector2(260f, 34f));

            _fannyShowcaseToggle = XingShuUIFactory.CreateToggle(card, "FannyShowcaseToggle", "芬妮事件二选一原生卡框", SelectionShowcaseOverlay.FannyEnabled,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetFannyEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_fannyShowcaseToggle.GetComponent<RectTransform>(), new Vector2(20f, -146f), new Vector2(280f, 34f));

            _showcaseAutoHideToggle = XingShuUIFactory.CreateToggle(card, "ShowcaseAutoHideToggle", "选定后 10 秒自动收起（关闭则常驻直至点我关闭）", SelectionShowcaseOverlay.AutoHide,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetAutoHide(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showcaseAutoHideToggle.GetComponent<RectTransform>(), new Vector2(20f, -188f), new Vector2(460f, 34f));
        }

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_emmaShowcaseToggle != null && _emmaShowcaseToggle.isOn != SelectionShowcaseOverlay.EmmaEnabled)
                _emmaShowcaseToggle.isOn = SelectionShowcaseOverlay.EmmaEnabled;
            if (_fannyShowcaseToggle != null && _fannyShowcaseToggle.isOn != SelectionShowcaseOverlay.FannyEnabled)
                _fannyShowcaseToggle.isOn = SelectionShowcaseOverlay.FannyEnabled;
            if (_showcaseAutoHideToggle != null && _showcaseAutoHideToggle.isOn != SelectionShowcaseOverlay.AutoHide)
                _showcaseAutoHideToggle.isOn = SelectionShowcaseOverlay.AutoHide;
            _suppressCallbacks = false;
        }
    }
}
