using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Merged page view for Monster Action Visibility (怪物行动可视, Tab 11):
    /// combines 10-step Monster Targeting, real-time Dice Roll &amp; Path Selection visualization,
    /// and Monster Skill Cooldown Ledger.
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
        private Toggle _eventSpawnToggle;
        private Text _eventSpawnSummaryText;
        private Text _cooldownSummaryText;
        private double _nextCooldownRefresh;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuMonsterActionView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MonsterAction", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MonsterActionScrollView", out GameObject content);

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

            // Card 3: 后续事件刷怪位置预警（2回合内）
            GameObject spawnCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_EventMonsterSpawn", 252f);
            Text spawnTitle = XingShuUIFactory.CreateText(spawnCard, "Title", "后续事件刷怪位置预警（2回合内）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(spawnTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _eventSpawnToggle = XingShuUIFactory.CreateToggle(spawnCard, "EventSpawnToggle", "显示刷怪位置", EventMonsterSpawnRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_eventSpawnToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text spawnHint = XingShuUIFactory.CreateText(spawnCard, "Description",
                "开启后在棋盘标注未来 2 回合内即将触发的事件刷怪位置（下回合红橙、2回合后琥珀）。配置固定格直接标出；服务端单位组波次首次实测后自动记住固定点，未实测或随机波次先标出场上怪物格候选。局内顶部也提供快捷开关。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(spawnHint.rectTransform, 46f, 52f, 40f);

            _eventSpawnSummaryText = XingShuUIFactory.CreateText(spawnCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _eventSpawnSummaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_eventSpawnSummaryText.rectTransform, 102f, 96f, 40f);

            Button clearMem = XingShuViewCardHelper.CreateActionButton(spawnCard, "ClearSpawnMemory", "清空实测点位缓存", () => EventMonsterSpawnRuntime.ClearLearnedMemory(), 168f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(clearMem.GetComponent<RectTransform>(), new Vector2(20f, -206f), new Vector2(168f, 32f));

            // Card 4: 怪物技能冷却与状态推演
            GameObject cdCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_MonsterCooldown", 246f);
            Text cdTitle = XingShuUIFactory.CreateText(cdCard, "Title", "怪物技能冷却推演", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(cdTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            Text cdDesc = XingShuUIFactory.CreateText(cdCard, "Description",
                "只读监听怪物主动技能施放与服务端推送，按真实回合演进冷却状态并与击飞预测浮字共享。",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(cdDesc.rectTransform, 46f, 22f, 40f);

            _cooldownSummaryText = XingShuUIFactory.CreateText(cdCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_cooldownSummaryText.rectTransform, 78f, 152f, 40f);
        }

        internal void UpdateSync()
        {
            if (_targetingSummary != null && _targetingSummary.text != MonsterTargetRuntime.Summary)
                _targetingSummary.text = MonsterTargetRuntime.Summary;
            if (_actionSummaryText != null && _actionSummaryText.text != MonsterTargetRuntime.ActionSummary)
                _actionSummaryText.text = MonsterTargetRuntime.ActionSummary;
            if (_eventSpawnSummaryText != null && _eventSpawnSummaryText.text != EventMonsterSpawnRuntime.Summary)
                _eventSpawnSummaryText.text = EventMonsterSpawnRuntime.Summary;

            _suppressCallbacks = true;
            if (_targetingToggle != null && _targetingToggle.isOn != MonsterTargetRuntime.IsEnabled)
                _targetingToggle.isOn = MonsterTargetRuntime.IsEnabled;
            if (_arrowBoostToggle != null && _arrowBoostToggle.isOn != MonsterTargetRuntime.ArrowBoostEnabled)
                _arrowBoostToggle.isOn = MonsterTargetRuntime.ArrowBoostEnabled;
            if (_rollMoveToggle != null && _rollMoveToggle.isOn != MonsterTargetRuntime.RollMoveEnabled)
                _rollMoveToggle.isOn = MonsterTargetRuntime.RollMoveEnabled;
            if (_pathMarkersToggle != null && _pathMarkersToggle.isOn != MonsterTargetRuntime.PathMarkersEnabled)
                _pathMarkersToggle.isOn = MonsterTargetRuntime.PathMarkersEnabled;
            if (_eventSpawnToggle != null && _eventSpawnToggle.isOn != EventMonsterSpawnRuntime.IsEnabled)
                _eventSpawnToggle.isOn = EventMonsterSpawnRuntime.IsEnabled;
            _suppressCallbacks = false;

            double now = ThinkingClock.RealSeconds();
            if (now >= _nextCooldownRefresh)
            {
                _nextCooldownRefresh = now + 0.25;
                if (_cooldownSummaryText != null)
                {
                    string next = MonsterCooldownRuntime.GetStatusSummary();
                    if (_cooldownSummaryText.text != next) _cooldownSummaryText.text = next;
                }
            }
        }
    }
}
