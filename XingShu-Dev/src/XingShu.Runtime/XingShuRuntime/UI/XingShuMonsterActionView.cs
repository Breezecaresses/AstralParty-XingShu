using XingShuRuntime.Targeting;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Monster Route Preview (怪物索敌路线, Tab 11, <c>monster-route</c>):
    /// 10-step Monster Targeting prediction, arrow scaling, and real-time server dice/branch visualization.
    /// Completely decoupled from Monster Skill Cooldown and Event Spawn Preview.
    /// </summary>
    internal sealed class XingShuMonsterActionView
    {
        private readonly GameObject _root;
        private Toggle _targetingToggle;
        private Toggle _arrowBoostToggle;
        private Text _targetingSummary;
        private Toggle _rollMoveToggle;
        private Toggle _pathMarkersToggle;
        private Text _actionSummaryText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuMonsterActionView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MonsterRoute", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MonsterRouteScrollView", out GameObject content);

            // Card 1: 怪物索敌 · 10格推演与箭头放大
            GameObject targetCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterTarget", 308f);
            Text targetTitle = XingShuUIFactory.CreateText(targetCard, "Title", "怪物索敌 · 10格路径推演", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(targetTitle.rectTransform, new Vector2(20f, -14f), new Vector2(340f, 28f));

            _targetingToggle = XingShuUIFactory.CreateToggle(targetCard, "TargetingToggle", "地图索敌", MonsterTargetRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) MonsterTargetRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_targetingToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(150f, 32f));

            _arrowBoostToggle = XingShuUIFactory.CreateToggle(targetCard, "ArrowBoostToggle", "放大怪物箭头", MonsterTargetRuntime.ArrowBoostEnabled,
                value => { if (!_suppressCallbacks) MonsterTargetRuntime.SetArrowBoostEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_arrowBoostToggle.GetComponent<RectTransform>(), new Vector2(-180f, -12f), new Vector2(170f, 32f));

            Text targetHint = XingShuUIFactory.CreateText(targetCard, "Description",
                "沿怪物朝向推演至多 10 格（先行 1 格 + 剩余 9 格）：步数充足时优先追击 1 号位并攻击沿途首个玩家，不足则追最近玩家；同距按顺位锁定（护卫雅央与潜能熊猫嘲讽支持分岔倒车）。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(targetHint.rectTransform, 48f, 38f, 40f);

            _targetingSummary = XingShuUIFactory.CreateText(targetCard, "Summary", "等待进入 PVE 对局", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _targetingSummary.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_targetingSummary.rectTransform, 92f, 118f, 40f);

            Button previous = XingShuViewCardHelper.CreateActionButton(targetCard, "PreviousMonster", "◀ 上个怪物", () => MonsterTargetRuntime.Select(-1), 132f, 32f);
            Button next = XingShuViewCardHelper.CreateActionButton(targetCard, "NextMonster", "下个怪物 ▶", () => MonsterTargetRuntime.Select(1), 132f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(previous.GetComponent<RectTransform>(), new Vector2(20f, -220f), new Vector2(132f, 32f));
            XingShuViewCardHelper.PlaceTopLeft(next.GetComponent<RectTransform>(), new Vector2(166f, -220f), new Vector2(132f, 32f));

            Text creditLine = XingShuUIFactory.CreateText(targetCard, "Attribution",
                "灵感来源与致谢：原作者 一路走来 (Glyceryl6) · github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git",
                11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(creditLine.rectTransform, 268f, 24f, 40f);

            // Card 2: 怪物投点数与移动路径选择可视化
            GameObject moveCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterRollAndMove", 216f);
            Text moveTitle = XingShuUIFactory.CreateText(moveCard, "Title", "怪物投点数与移动选择可视", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(moveTitle.rectTransform, new Vector2(20f, -14f), new Vector2(320f, 28f));

            _rollMoveToggle = XingShuUIFactory.CreateToggle(moveCard, "RollMoveToggle", "投点与选路", MonsterTargetRuntime.RollMoveEnabled,
                value => { if (!_suppressCallbacks) MonsterTargetRuntime.SetRollMoveEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_rollMoveToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(150f, 32f));

            _pathMarkersToggle = XingShuUIFactory.CreateToggle(moveCard, "PathMarkersToggle", "地图步数气泡", MonsterTargetRuntime.PathMarkersEnabled,
                value => { if (!_suppressCallbacks) MonsterTargetRuntime.SetPathMarkersEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_pathMarkersToggle.GetComponent<RectTransform>(), new Vector2(-180f, -12f), new Vector2(170f, 32f));

            Text moveHint = XingShuUIFactory.CreateText(moveCard, "Description",
                "实时监听服务端投骰 (ThrowDiceS2C)、追击与移动路径 (MoveS2C)：怪物头顶同步展示骰点/剩步，棋盘格子标注行进步序（蓝）与追击/终点（红/橙）。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(moveHint.rectTransform, 48f, 38f, 40f);

            _actionSummaryText = XingShuUIFactory.CreateText(moveCard, "Status", "", 13, XingShuUITheme.NumericAccent, TextAnchor.UpperLeft);
            _actionSummaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_actionSummaryText.rectTransform, 94f, 108f, 40f);
        }

        internal void UpdateSync()
        {
            if (_targetingSummary != null && _targetingSummary.text != MonsterTargetRuntime.Summary)
                _targetingSummary.text = MonsterTargetRuntime.Summary;
            if (_actionSummaryText != null && _actionSummaryText.text != MonsterTargetRuntime.ActionSummary)
                _actionSummaryText.text = MonsterTargetRuntime.ActionSummary;

            _suppressCallbacks = true;
            if (_targetingToggle != null && _targetingToggle.isOn != MonsterTargetRuntime.IsEnabled)
                _targetingToggle.isOn = MonsterTargetRuntime.IsEnabled;
            if (_arrowBoostToggle != null && _arrowBoostToggle.isOn != MonsterTargetRuntime.ArrowBoostEnabled)
                _arrowBoostToggle.isOn = MonsterTargetRuntime.ArrowBoostEnabled;
            if (_rollMoveToggle != null && _rollMoveToggle.isOn != MonsterTargetRuntime.RollMoveEnabled)
                _rollMoveToggle.isOn = MonsterTargetRuntime.RollMoveEnabled;
            if (_pathMarkersToggle != null && _pathMarkersToggle.isOn != MonsterTargetRuntime.PathMarkersEnabled)
                _pathMarkersToggle.isOn = MonsterTargetRuntime.PathMarkersEnabled;
            _suppressCallbacks = false;
        }
    }
}
