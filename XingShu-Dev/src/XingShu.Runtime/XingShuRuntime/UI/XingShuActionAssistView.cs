using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone settings view for Action Assist (行动辅助, Tab 26 / module `action-assist`).
    /// Covers normal-turn destination nav bar &amp; auto-walk, remote-dice / hand-hover preview,
    /// own move-speed bonus beside the move button, upgrade-tip suppression, and auto-skip shop/monster helpers.
    /// Adapts automatically to both Pure Glass and Native Game UI skins.
    /// </summary>
    internal sealed class XingShuActionAssistView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;

        // Card 2: Normal-turn route nav bar & auto-walk
        private Toggle _navBarToggle;
        private Toggle _autoGoToggle;
        private Toggle _cameraPreviewToggle;
        private Slider _navScaleSlider;
        private Text _navScaleText;
        private Slider _navOffsetSlider;
        private Text _navOffsetText;

        // Card 3: Remote dice & hand hover preview
        private Toggle _handHoverToggle;
        private Toggle _iconsToggle;
        private Toggle _branchFilterToggle;
        private Toggle _boardPathToggle;
        private Toggle _summaryBarToggle;
        private Slider _iconScaleSlider;
        private Text _iconScaleText;

        // Card 4: Battle QoL helpers
        private Toggle _speedBadgeToggle;
        private Toggle _hideUpgradeTipToggle;
        private Toggle _autoSkipShopToggle;
        private Toggle _autoSkipMonsterToggle;
        private Text _autoSkipShopLabel;
        private Text _autoSkipMonsterLabel;

        private Text _statusText;
        private bool _suppressCallbacks;
        private bool _hasSynced;
        private bool _lastEnabled, _lastNavBar, _lastAutoGo, _lastCamPreview;
        private bool _lastHandHover, _lastIcons, _lastFilter, _lastBoard, _lastSummary;
        private bool _lastSpeedBadge, _lastHideTip, _lastSkipShop, _lastSkipMonster;
        private float _lastNavScale, _lastNavOffsetY, _lastIconScale;
        private int _lastHotkeyRev = -1;

        internal GameObject Root => _root;

        internal XingShuActionAssistView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_ActionAssist", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ActionAssistScrollView", out GameObject content);

            // Card 1: Master switch & live status
            GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistHeader", 104f, featureHeader: true);

            Text title = XingShuUIFactory.CreateText(headerCard, "Title", "行动辅助 · 寻路导航 / 遥控预览 / 局内捷径", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(440f, 28f));

            _statusText = XingShuUIFactory.CreateText(headerCard, "StatusText", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 44f, 44f, 40f);

            _enabledToggle = XingShuUIFactory.CreateToggle(headerCard, "ActionAssistEnabledToggle", "启用行动辅助", ActionAssistRuntime.IsEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(168f, 34f));

            // Card 2: Normal-turn movement route navigation bar & auto-walk
            GameObject navCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistNav", 296f);

            Text navTitle = XingShuUIFactory.CreateText(navCard, "NavTitle", "移动阶段 · 最终落点导航条与多岔路直达", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(navTitle.rectTransform, new Vector2(20f, -12f), new Vector2(380f, 26f));

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(navCard, "ResetActionAssistBtn", "恢复默认", () =>
            {
                ActionAssistRuntime.ResetDefaults();
                UpdateSync();
                afterReset?.Invoke();
            }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(104f, 30f));
            afterReset = _peek.After(resetBtn);

            _navBarToggle = XingShuUIFactory.CreateToggle(navCard, "NavBarToggle", "移动时顶部显示目的地分组导航条（单击预览 / 再点自动走）", ActionAssistRuntime.NavBarEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetNavBarEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_navBarToggle.GetComponent<RectTransform>(), new Vector2(20f, -50f), new Vector2(460f, 32f));

            _autoGoToggle = XingShuUIFactory.CreateToggle(navCard, "AutoGoToggle", "多岔路自动续行（经过连续岔路口自动直达锁定目标）", ActionAssistRuntime.AutoGoEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetAutoGoEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_autoGoToggle.GetComponent<RectTransform>(), new Vector2(20f, -88f), new Vector2(440f, 32f));

            _cameraPreviewToggle = XingShuUIFactory.CreateToggle(navCard, "CameraPreviewToggle", "选中预览时镜头平滑移至落点（兼容自由镜头，取消自动归位）", ActionAssistRuntime.CameraPreviewEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetCameraPreviewEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_cameraPreviewToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(460f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(navCard, "ActionAssistNavScale", "导航条整体缩放（65%–160%）", 170f,
                XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax,
                ActionAssistRuntime.NavScale,
                v =>
                {
                    ActionAssistRuntime.SetNavScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _navScaleSlider, out _navScaleText, _peek);

            XingShuViewCardHelper.AddSliderRow(navCard, "ActionAssistNavOffsetY", "导航条垂直微调（-120 ~ +240 px）", 232f,
                XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax,
                ActionAssistRuntime.NavOffsetY,
                $"{Mathf.RoundToInt(ActionAssistRuntime.NavOffsetY)} px",
                v =>
                {
                    ActionAssistRuntime.SetNavOffsetY(Mathf.Round(v / 4f) * 4f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _navOffsetSlider, out _navOffsetText, _peek);

            // Card 3: Remote dice & hand-card hover preview
            GameObject displayCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistDisplay", 306f);

            Text dispTitle = XingShuUIFactory.CreateText(displayCard, "DispTitle", "遥控骰子 / 手牌悬停 · 多岔路三联预览", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(dispTitle.rectTransform, new Vector2(20f, -12f), new Vector2(400f, 26f));

            _handHoverToggle = XingShuUIFactory.CreateToggle(displayCard, "HandHoverPreviewToggle", "鼠标悬停手牌提前预览 1–6 点落点（遥控骰子 / 命运的指引）", ActionAssistRuntime.HandHoverPreviewEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetHandHoverPreviewEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_handHoverToggle.GetComponent<RectTransform>(), new Vector2(20f, -50f), new Vector2(460f, 32f));

            _iconsToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowIconsToggle", "选点数上方显示分色落点图标（固定步数，不叠加移速）", ActionAssistRuntime.ShowIcons,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowIcons(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_iconsToggle.GetComponent<RectTransform>(), new Vector2(20f, -88f), new Vector2(440f, 32f));

            _branchFilterToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowBranchFilterToggle", "岔路口自动显示路线筛选胶囊栏（左/右/上/下）", ActionAssistRuntime.ShowBranchFilter,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowBranchFilter(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_branchFilterToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(420f, 32f));

            _boardPathToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowBoardPathToggle", "棋盘 3D 实时绘制路线连线、步数点与落点光圈", ActionAssistRuntime.ShowBoardPath,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowBoardPath(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_boardPathToggle.GetComponent<RectTransform>(), new Vector2(20f, -164f), new Vector2(420f, 32f));

            _summaryBarToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowSummaryBarToggle", "显示落点与途经商店/怪物/路障摘要条", ActionAssistRuntime.ShowSummaryBar,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowSummaryBar(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_summaryBarToggle.GetComponent<RectTransform>(), new Vector2(20f, -202f), new Vector2(400f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(displayCard, "ActionAssistScale", "落点图标与棋盘光圈缩放（70%–140%）", 244f,
                XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax,
                ActionAssistRuntime.IconScale,
                v =>
                {
                    ActionAssistRuntime.SetIconScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _iconScaleSlider, out _iconScaleText, _peek);

            // Card 4: Battle QoL helpers + concise guide
            GameObject qolCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistQoL", 322f);

            Text qolTitle = XingShuUIFactory.CreateText(qolCard, "QolTitle", "局内便捷辅助（移动速度 / 升星提示 / 自动跳过）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(qolTitle.rectTransform, new Vector2(20f, -12f), new Vector2(440f, 26f));

            _speedBadgeToggle = XingShuUIFactory.CreateToggle(qolCard, "SpeedBadgeToggle", "“移动”按钮旁显示自己的移动速度加减（指向或按住可查看明细）", ActionAssistRuntime.MoveSpeedBadgeEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetMoveSpeedBadgeEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_speedBadgeToggle.GetComponent<RectTransform>(), new Vector2(20f, -50f), new Vector2(468f, 32f));

            _hideUpgradeTipToggle = XingShuUIFactory.CreateToggle(qolCard, "HideUpgradeTipToggle", "隐藏“可升星”顶部提示横幅（不影响其他回合提示）", ActionAssistRuntime.HideUpgradeTipEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetHideUpgradeTipEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_hideUpgradeTipToggle.GetComponent<RectTransform>(), new Vector2(20f, -88f), new Vector2(440f, 32f));

            _autoSkipShopToggle = XingShuUIFactory.CreateToggle(qolCard, "AutoSkipShopToggle", "自动跳过常规商店", ActionAssistRuntime.AutoSkipShopEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetAutoSkipShopEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_autoSkipShopToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(468f, 32f));
            _autoSkipShopLabel = _autoSkipShopToggle.GetComponentInChildren<Text>();

            _autoSkipMonsterToggle = XingShuUIFactory.CreateToggle(qolCard, "AutoSkipMonsterToggle", "自动放过主动挑战怪物", ActionAssistRuntime.AutoSkipMonsterEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetAutoSkipMonsterEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_autoSkipMonsterToggle.GetComponent<RectTransform>(), new Vector2(20f, -164f), new Vector2(468f, 32f));
            _autoSkipMonsterLabel = _autoSkipMonsterToggle.GetComponentInChildren<Text>();

            Text gBody = XingShuUIFactory.CreateText(qolCard, "GuideBody",
                "• 移动阶段：顶部导航条按格型聚合全部可达终点与途经加油站/己方出生点；单击预览 3D 路线与落点，再点一次自动沿岔路直达。\n" +
                "• 遥控骰子 / 命运的指引：悬停手牌或打开选点面板均可预览 1–6 固定步数落点（不叠加当前移速）；红「怪」/橙「障」/蓝「人」/右下黄点标注风险与途经可停格。\n" +
                "• 自动跳店 / 放怪：默认关闭；PC 端可按自定义快捷键（默认 O / K，可在「快捷键设置」修改）随时切换，开启后局内亦会显示可点击胶囊（手机端可直接触控开关）。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(gBody.rectTransform, 204f, 108f, 40f);
        }

        internal void UpdateSync()
        {
            bool enabled = ActionAssistRuntime.IsEnabled;
            bool navBar = ActionAssistRuntime.NavBarEnabled;
            bool autoGo = ActionAssistRuntime.AutoGoEnabled;
            bool camPreview = ActionAssistRuntime.CameraPreviewEnabled;
            float navScale = ActionAssistRuntime.NavScale;
            float navOffsetY = ActionAssistRuntime.NavOffsetY;

            bool handHover = ActionAssistRuntime.HandHoverPreviewEnabled;
            bool icons = ActionAssistRuntime.ShowIcons;
            bool filter = ActionAssistRuntime.ShowBranchFilter;
            bool board = ActionAssistRuntime.ShowBoardPath;
            bool summary = ActionAssistRuntime.ShowSummaryBar;
            float scale = ActionAssistRuntime.IconScale;

            bool speedBadge = ActionAssistRuntime.MoveSpeedBadgeEnabled;
            bool hideTip = ActionAssistRuntime.HideUpgradeTipEnabled;
            bool skipShop = ActionAssistRuntime.AutoSkipShopEnabled;
            bool skipMonster = ActionAssistRuntime.AutoSkipMonsterEnabled;

            string shopKey = XingShuHotkeys.Display(XingShuShortcut.ActionAssistSkipShop);
            string monsterKey = XingShuHotkeys.Display(XingShuShortcut.ActionAssistSkipMonster);
            int hkRev = XingShuHotkeys.Revision;

            if (_hasSynced
                && _lastEnabled == enabled
                && _lastNavBar == navBar
                && _lastAutoGo == autoGo
                && _lastCamPreview == camPreview
                && Mathf.Abs(_lastNavScale - navScale) < 0.001f
                && Mathf.Abs(_lastNavOffsetY - navOffsetY) < 0.1f
                && _lastHandHover == handHover
                && _lastIcons == icons
                && _lastFilter == filter
                && _lastBoard == board
                && _lastSummary == summary
                && Mathf.Abs(_lastIconScale - scale) < 0.001f
                && _lastSpeedBadge == speedBadge
                && _lastHideTip == hideTip
                && _lastSkipShop == skipShop
                && _lastSkipMonster == skipMonster
                && _lastHotkeyRev == hkRev)
            {
                return;
            }

            _hasSynced = true;
            _lastEnabled = enabled;
            _lastNavBar = navBar;
            _lastAutoGo = autoGo;
            _lastCamPreview = camPreview;
            _lastNavScale = navScale;
            _lastNavOffsetY = navOffsetY;
            _lastHandHover = handHover;
            _lastIcons = icons;
            _lastFilter = filter;
            _lastBoard = board;
            _lastSummary = summary;
            _lastIconScale = scale;
            _lastSpeedBadge = speedBadge;
            _lastHideTip = hideTip;
            _lastSkipShop = skipShop;
            _lastSkipMonster = skipMonster;
            _lastHotkeyRev = hkRev;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != enabled) _enabledToggle.isOn = enabled;

            if (_navBarToggle != null && _navBarToggle.isOn != navBar) _navBarToggle.isOn = navBar;
            if (_autoGoToggle != null && _autoGoToggle.isOn != autoGo) _autoGoToggle.isOn = autoGo;
            if (_cameraPreviewToggle != null && _cameraPreviewToggle.isOn != camPreview) _cameraPreviewToggle.isOn = camPreview;
            if (_navScaleSlider != null && Mathf.Abs(_navScaleSlider.value - navScale) > 0.001f) _navScaleSlider.value = navScale;
            if (_navScaleText != null) _navScaleText.text = $"{Mathf.RoundToInt(navScale * 100f)}%";
            if (_navOffsetSlider != null && Mathf.Abs(_navOffsetSlider.value - navOffsetY) > 0.1f) _navOffsetSlider.value = navOffsetY;
            if (_navOffsetText != null) _navOffsetText.text = $"{Mathf.RoundToInt(navOffsetY)} px";

            if (_handHoverToggle != null && _handHoverToggle.isOn != handHover) _handHoverToggle.isOn = handHover;
            if (_iconsToggle != null && _iconsToggle.isOn != icons) _iconsToggle.isOn = icons;
            if (_branchFilterToggle != null && _branchFilterToggle.isOn != filter) _branchFilterToggle.isOn = filter;
            if (_boardPathToggle != null && _boardPathToggle.isOn != board) _boardPathToggle.isOn = board;
            if (_summaryBarToggle != null && _summaryBarToggle.isOn != summary) _summaryBarToggle.isOn = summary;
            if (_iconScaleSlider != null && Mathf.Abs(_iconScaleSlider.value - scale) > 0.001f) _iconScaleSlider.value = scale;
            if (_iconScaleText != null) _iconScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";

            if (_speedBadgeToggle != null && _speedBadgeToggle.isOn != speedBadge) _speedBadgeToggle.isOn = speedBadge;
            if (_hideUpgradeTipToggle != null && _hideUpgradeTipToggle.isOn != hideTip) _hideUpgradeTipToggle.isOn = hideTip;
            if (_autoSkipShopToggle != null && _autoSkipShopToggle.isOn != skipShop) _autoSkipShopToggle.isOn = skipShop;
            if (_autoSkipMonsterToggle != null && _autoSkipMonsterToggle.isOn != skipMonster) _autoSkipMonsterToggle.isOn = skipMonster;
            if (_autoSkipShopLabel != null) _autoSkipShopLabel.text = $"自动跳过常规商店（快捷键：{shopKey} · 聊天打字自动屏蔽）";
            if (_autoSkipMonsterLabel != null) _autoSkipMonsterLabel.text = $"自动放过主动挑战怪物（快捷键：{monsterKey} · 聊天打字自动屏蔽）";

            if (_statusText != null)
            {
                _statusText.text = enabled
                    ? $"已启用 · 导航条{(navBar ? "开" : "关")} / 遥控与悬停预览{(icons || handHover ? "开" : "关")} / 移动速度{(speedBadge ? "开" : "关")} / 自动跳店{(skipShop ? "开" : "关")} / 自动放怪{(skipMonster ? "开" : "关")}"
                    : "已关闭 · 不在移动阶段、选点数或“移动”按钮旁叠加任何行动辅助控件";
            }
            _suppressCallbacks = false;
        }
    }
}
