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
        private Toggle _enabledToggle;
        private Toggle _showRewardToggle;
        private Toggle _showCounterToggle;
        private Toggle _showCooldownToggle;
        private Toggle _showHeadToggle;
        private Text _summaryText;
        private bool _suppressCallbacks;
        private double _nextRefresh;

        internal GameObject Root => _root;

        internal XingShuMonsterCooldownView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MonsterStatus", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MonsterStatusScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterStatus", 232f);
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

            Text tip = XingShuUIFactory.CreateText(card, "Tip",
                "秒表中的数字为剩余轮数（含推算），外圈随冷却逐格填满。对勾表示冷却完毕，红叉表示本轮禁用，问号表示未知。",
                11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(tip.rectTransform, 188f, 24f, 40f);

            GameObject listCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterLiveList", 268f);
            Text listTitle = XingShuUIFactory.CreateText(listCard, "ListTitle", "场上存活怪物实时总览", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(listTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 26f));

            _summaryText = XingShuUIFactory.CreateText(listCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _summaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_summaryText.rectTransform, 48f, 206f, 40f);
        }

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
