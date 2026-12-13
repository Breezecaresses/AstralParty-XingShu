using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone settings view for Action Assist (行动辅助, Tab 26 / module `action-assist`).
    /// Adapts automatically to both Pure Glass and Native Game UI skins.
    /// </summary>
    internal sealed class XingShuActionAssistView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _iconsToggle;
        private Toggle _branchFilterToggle;
        private Toggle _boardPathToggle;
        private Toggle _summaryBarToggle;
        private Slider _iconScaleSlider;
        private Text _iconScaleText;
        private Text _statusText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuActionAssistView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_ActionAssist", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ActionAssistScrollView", out GameObject content);

            // Card 1: Master switch & status
            GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistHeader", 104f, featureHeader: true);

            Text title = XingShuUIFactory.CreateText(headerCard, "Title", "行动辅助 · 遥控骰子与选点多路预览", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(420f, 28f));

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

            // Card 2: Three-layer overlay switches & icon scale
            GameObject displayCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistDisplay", 268f);

            Text dispTitle = XingShuUIFactory.CreateText(displayCard, "DispTitle", "多岔路三联预览开关", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(dispTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 26f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(displayCard, "ResetActionAssistBtn", "恢复默认", () =>
            {
                ActionAssistRuntime.ResetDefaults();
                UpdateSync();
            }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(104f, 30f));

            _iconsToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowIconsToggle", "点数上方显示分色落点图标与移速步数", ActionAssistRuntime.ShowIcons,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowIcons(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_iconsToggle.GetComponent<RectTransform>(), new Vector2(20f, -50f), new Vector2(360f, 32f));

            _branchFilterToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowBranchFilterToggle", "岔路口自动显示路线筛选胶囊栏（左/右/上/下）", ActionAssistRuntime.ShowBranchFilter,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowBranchFilter(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_branchFilterToggle.GetComponent<RectTransform>(), new Vector2(20f, -88f), new Vector2(400f, 32f));

            _boardPathToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowBoardPathToggle", "棋盘 3D 实时绘制路线连线、步数点与落点光圈", ActionAssistRuntime.ShowBoardPath,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowBoardPath(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_boardPathToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(400f, 32f));

            _summaryBarToggle = XingShuUIFactory.CreateToggle(displayCard, "ShowSummaryBarToggle", "显示落点与途经商店/怪物/路障摘要条", ActionAssistRuntime.ShowSummaryBar,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ActionAssistRuntime.SetShowSummaryBar(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_summaryBarToggle.GetComponent<RectTransform>(), new Vector2(20f, -164f), new Vector2(380f, 32f));

            XingShuViewCardHelper.AddPercentSliderRow(displayCard, "ActionAssistScale", "落点图标与棋盘光圈缩放（70%–140%）", 206f,
                XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax,
                ActionAssistRuntime.IconScale,
                v =>
                {
                    ActionAssistRuntime.SetIconScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _iconScaleSlider, out _iconScaleText);

            // Card 3: Quick guide
            GameObject guideCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_ActionAssistGuide", 156f);

            Text gTitle = XingShuUIFactory.CreateText(guideCard, "GuideTitle", "功能说明（纯本地只读推演）", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(gTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            Text gBody = XingShuUIFactory.CreateText(guideCard, "GuideBody",
                "• 使用遥控骰子或选点数技能时自动生效，自动计入当前移速加减（实走步数至少 1 步）。\n" +
                "• 遇到岔路时按当前镜头方向分色区分各路（青/琥珀/粉紫/翠绿），可点顶部胶囊单看某条路线。\n" +
                "• 图标角标说明：红「怪」= 落点有怪，橙「障」= 陷阱/路障，蓝「人」= 其他玩家，右下黄点 = 途经商店/筹码/出生点等可停格。\n" +
                "• 直接点击落点图标即可选中对应点数；鼠标悬停或手机点选点数即在棋盘实时高亮整条路线。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(gBody.rectTransform, 42f, 104f, 40f);
        }

        internal void UpdateSync()
        {
            bool enabled = ActionAssistRuntime.IsEnabled;
            bool icons = ActionAssistRuntime.ShowIcons;
            bool filter = ActionAssistRuntime.ShowBranchFilter;
            bool board = ActionAssistRuntime.ShowBoardPath;
            bool summary = ActionAssistRuntime.ShowSummaryBar;
            float scale = ActionAssistRuntime.IconScale;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != enabled) _enabledToggle.isOn = enabled;
            if (_iconsToggle != null && _iconsToggle.isOn != icons) _iconsToggle.isOn = icons;
            if (_branchFilterToggle != null && _branchFilterToggle.isOn != filter) _branchFilterToggle.isOn = filter;
            if (_boardPathToggle != null && _boardPathToggle.isOn != board) _boardPathToggle.isOn = board;
            if (_summaryBarToggle != null && _summaryBarToggle.isOn != summary) _summaryBarToggle.isOn = summary;
            if (_iconScaleSlider != null && Mathf.Abs(_iconScaleSlider.value - scale) > 0.001f) _iconScaleSlider.value = scale;
            if (_iconScaleText != null) _iconScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_statusText != null)
            {
                _statusText.text = enabled
                    ? "已启用 · 遥控骰子与选点技能界面自动展示分色落点图标、分支筛选栏与棋盘实时路线投影"
                    : "已关闭 · 不会在选点数界面叠加任何图标或棋盘标记";
            }
            _suppressCallbacks = false;
        }
    }
}
