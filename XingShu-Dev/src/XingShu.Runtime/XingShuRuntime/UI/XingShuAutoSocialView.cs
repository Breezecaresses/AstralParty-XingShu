using XingShuRuntime.Social;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Auto Quick Thanks (自动快捷致谢, Tab 18, <c>auto-thanks</c>).
    /// Decoupled from Auto Praise, Auto Settlement Screenshot, and Color Dynamic Nickname.
    /// </summary>
    internal sealed class XingShuAutoSocialView
    {
        private readonly GameObject _root;
        private Toggle _autoThanksToggle;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuAutoSocialView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_AutoThanks", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "AutoThanksScrollView", out GameObject content);

            GameObject thanksCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_AutoThanks", 132f);
            Text thanksTitle = XingShuUIFactory.CreateText(thanksCard, "ThanksTitle", "自动快捷致谢", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(thanksTitle.rectTransform, new Vector2(20f, -14f), new Vector2(300f, 26f));

            Text thanksDesc = XingShuUIFactory.CreateText(thanksCard, "ThanksDesc",
                "收到队友赠送卡牌、星币转账或治疗时，自动触发游戏原生快捷感谢表情与语音回应。",
                13, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(thanksDesc.rectTransform, 50f, 54f, 40f);

            _autoThanksToggle = XingShuUIFactory.CreateToggle(thanksCard, "AutoThanksToggle", "开启自动致谢", XingShuAutoThanks.IsEnabled,
                v => { if (!_suppressCallbacks) XingShuAutoThanks.IsEnabled = v; });
            XingShuViewCardHelper.PlaceTopRight(_autoThanksToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(165f, 32f));
        }

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_autoThanksToggle != null && _autoThanksToggle.isOn != XingShuAutoThanks.IsEnabled)
                _autoThanksToggle.isOn = XingShuAutoThanks.IsEnabled;
            _suppressCallbacks = false;
        }
    }
}
