using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Monster Status (怪物状态, Tab 12, <c>monster-status</c>).
    /// Renders each monster's real-time HP, ATK/DEF, Counter status (可反击/不反击), and active skill CD
    /// above its nameplate via <c>MonsterHeadBadgeHost</c>, completely decoupled from <c>knockback-preview</c>.
    /// </summary>
    internal sealed class XingShuMonsterCooldownView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _showHpToggle;
        private Toggle _showAtkDefToggle;
        private Toggle _showCounterToggle;
        private Toggle _showCooldownToggle;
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
            Text title = XingShuUIFactory.CreateText(card, "Title", "怪物状态头顶显示（独立模块）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "MonsterStatusEnabled", "头顶显示状态", MonsterCooldownRuntime.IsEnabled, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetEnabled(value);
            });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 32f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "在怪物头顶胶囊实时展示血量、攻击/防御（含 Buff 实时变化）、是否反击（可反击/不反击）与主动技能冷却。\n本模块与「击飞预测」完全解耦：未安装或关闭击飞预测时正常显示；同时安装时自动紧凑双行合胶囊，不重叠。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 44f, 40f);

            _showHpToggle = XingShuUIFactory.CreateToggle(card, "ShowHp", "显示血量（当前 / 最大生命）", MonsterCooldownRuntime.ShowHp, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowHp(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showHpToggle.GetComponent<RectTransform>(), new Vector2(20f, -104f), new Vector2(260f, 30f));

            _showAtkDefToggle = XingShuUIFactory.CreateToggle(card, "ShowAtkDef", "显示攻击与防御（实时攻/防）", MonsterCooldownRuntime.ShowAtkDef, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowAtkDef(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showAtkDefToggle.GetComponent<RectTransform>(), new Vector2(290f, -104f), new Vector2(280f, 30f));

            _showCounterToggle = XingShuUIFactory.CreateToggle(card, "ShowCounter", "显示是否反击（可反击/不反击）", MonsterCooldownRuntime.ShowCounter, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowCounter(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showCounterToggle.GetComponent<RectTransform>(), new Vector2(20f, -146f), new Vector2(280f, 30f));

            _showCooldownToggle = XingShuUIFactory.CreateToggle(card, "ShowCooldown", "显示主动技能冷却", MonsterCooldownRuntime.ShowCooldown, value =>
            {
                if (!_suppressCallbacks) MonsterCooldownRuntime.SetShowCooldown(value);
            });
            XingShuViewCardHelper.PlaceTopLeft(_showCooldownToggle.GetComponent<RectTransform>(), new Vector2(290f, -146f), new Vector2(240f, 30f));

            Text tip = XingShuUIFactory.CreateText(card, "Tip",
                "说明：无主动技能的普通怪物也会显示血量、攻防与是否反击；数据直接同步游戏权威 BattleProperty 属性。",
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
            if (_showHpToggle != null && _showHpToggle.isOn != MonsterCooldownRuntime.ShowHp)
                _showHpToggle.isOn = MonsterCooldownRuntime.ShowHp;
            if (_showAtkDefToggle != null && _showAtkDefToggle.isOn != MonsterCooldownRuntime.ShowAtkDef)
                _showAtkDefToggle.isOn = MonsterCooldownRuntime.ShowAtkDef;
            if (_showCounterToggle != null && _showCounterToggle.isOn != MonsterCooldownRuntime.ShowCounter)
                _showCounterToggle.isOn = MonsterCooldownRuntime.ShowCounter;
            if (_showCooldownToggle != null && _showCooldownToggle.isOn != MonsterCooldownRuntime.ShowCooldown)
                _showCooldownToggle.isOn = MonsterCooldownRuntime.ShowCooldown;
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
