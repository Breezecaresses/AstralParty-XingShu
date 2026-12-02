using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Dedicated F1 UI Center configuration page for Hand Card Organizer (手牌整理, Tab 25).
    /// Automatically adapts to both Pure Glass and Native Game skins.
    /// </summary>
    internal sealed class XingShuHandOrganizerView
    {
        private readonly GameObject _root;

        private Text _statusText;
        private Toggle _enabledToggle;
        private Toggle _defaultMergeToggle;
        private Toggle _showToolbarToggle;
        private Toggle _playableFallbackToggle;
        private Toggle _collapsedToggle;
        private Toggle _lockedToggle;
        private Toggle _badgeShowBgToggle;

        private readonly Button[] _sortPresetButtons = new Button[3];
        private readonly Button[] _liveFilterButtons = new Button[4];
        private Button _liveMergeButton;
        private Text _liveMergeButtonText;

        private readonly Button[] _badgePlacementButtons = new Button[3];
        private readonly Button[] _badgeColorButtons = new Button[4];

        private Slider _badgeScaleSlider;
        private Text _badgeScaleText;
        private Slider _toolbarScaleSlider;
        private Text _toolbarScaleText;
        private Slider _offsetXSlider;
        private Text _offsetXText;
        private Slider _offsetYSlider;
        private Text _offsetYText;

        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuHandOrganizerView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_HandOrganizer", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "HandOrganizerScrollView", out GameObject content);

            BuildHeaderCard(content);
            BuildBehaviorCard(content);
            BuildBadgeCard(content);
            BuildToolbarLayoutCard(content);
        }

        private void BuildHeaderCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "HandOrgHeaderCard", 88f, featureHeader: true);

            Text title = XingShuUIFactory.CreateText(card, "Title", "手牌整理与合并", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(22f, -14f), new Vector2(360f, 28f));

            _statusText = XingShuUIFactory.CreateText(card, "LiveStatus", HandCardOrganizerRuntime.GetLiveStatusSummary(), 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 46f, 24f, 44f);

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "EnableHandOrganizer", "启用整理", HandCardOrganizerRuntime.IsEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -14f), new Vector2(138f, 32f));
        }

        private void BuildBehaviorCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "HandOrgBehaviorCard", 292f);

            Text heading = XingShuUIFactory.CreateText(card, "Heading", "筛选、合并与视觉排序（纯表现层整理，绝不改动真实出牌与弃牌顺序）", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(heading.rectTransform, new Vector2(20f, -12f), new Vector2(560f, 26f));

            _defaultMergeToggle = XingShuUIFactory.CreateToggle(card, "DefaultMergeToggle", "对局默认合并同牌", HandCardOrganizerRuntime.DefaultMerge,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetDefaultMerge(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_defaultMergeToggle.GetComponent<RectTransform>(), new Vector2(20f, -46f), new Vector2(198f, 32f));

            _showToolbarToggle = XingShuUIFactory.CreateToggle(card, "ShowToolbarToggle", "显示局内悬浮栏", HandCardOrganizerRuntime.ShowToolbar,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetShowToolbar(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_showToolbarToggle.GetComponent<RectTransform>(), new Vector2(228f, -46f), new Vector2(186f, 32f));

            _playableFallbackToggle = XingShuUIFactory.CreateToggle(card, "PlayableFallbackToggle", "0张可出时自动全显", HandCardOrganizerRuntime.PlayableAutoFallback,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetPlayableAutoFallback(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_playableFallbackToggle.GetComponent<RectTransform>(), new Vector2(424f, -46f), new Vector2(206f, 32f));

            _collapsedToggle = XingShuUIFactory.CreateToggle(card, "CollapsedToggle", "工具栏收起为迷你胶囊", HandCardOrganizerRuntime.ToolbarCollapsed,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetToolbarCollapsed(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_collapsedToggle.GetComponent<RectTransform>(), new Vector2(20f, -86f), new Vector2(236f, 32f));

            _lockedToggle = XingShuUIFactory.CreateToggle(card, "LockedToggle", "锁定工具栏位置（禁止拖动）", HandCardOrganizerRuntime.ToolbarLocked,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetToolbarLocked(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_lockedToggle.GetComponent<RectTransform>(), new Vector2(272f, -86f), new Vector2(260f, 32f));

            Text sortLbl = XingShuUIFactory.CreateText(card, "SortPresetLabel", "默认视觉排序", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(sortLbl.rectTransform, new Vector2(20f, -132f), new Vector2(120f, 30f));

            string[] sortLabels = { "原序（不重排）", "按类型归类", "按费用升序" };
            float sx = 148f;
            for (int i = 0; i < 3; i++)
            {
                HandCardSortMode captured = (HandCardSortMode)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "SortPreset_" + i, sortLabels[i], () =>
                {
                    HandCardOrganizerRuntime.SetDefaultSort(captured);
                    UpdateSync();
                }, 130f, 32f, 13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(sx, -132f), new Vector2(130f, 32f));
                _sortPresetButtons[i] = btn;
                sx += 140f;
            }

            Text liveLbl = XingShuUIFactory.CreateText(card, "LiveControlLabel", "对局实时切换", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(liveLbl.rectTransform, new Vector2(20f, -184f), new Vector2(120f, 30f));

            string[] filterLabels = { "全部", "效果", "战斗", "可出" };
            float fx = 148f;
            for (int i = 0; i < 4; i++)
            {
                HandCardFilterMode captured = (HandCardFilterMode)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "LiveFilter_" + i, filterLabels[i], () =>
                {
                    HandCardOrganizerRuntime.SetLiveFilter(captured);
                    UpdateSync();
                }, 76f, 32f, 13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(fx, -184f), new Vector2(76f, 32f));
                _liveFilterButtons[i] = btn;
                fx += 84f;
            }

            _liveMergeButton = XingShuViewCardHelper.CreateActionButton(card, "LiveMergeToggleBtn", "切换合并", () =>
            {
                HandCardOrganizerRuntime.ToggleLiveMerge();
                UpdateSync();
            }, 106f, 32f, 13);
            XingShuViewCardHelper.PlaceTopLeft(_liveMergeButton.GetComponent<RectTransform>(), new Vector2(fx + 6f, -184f), new Vector2(106f, 32f));
            _liveMergeButtonText = _liveMergeButton.GetComponentInChildren<Text>();

            Text safetyHint = XingShuUIFactory.CreateText(card, "SafetyHint",
                "说明：游戏内战斗牌自左向右消耗、新牌从右侧进手牌；本模块绝不修改底层顺序，同类诅咒牌（如灰烬之羽）自动合并并优先展示净化进度最高的一张，临时/变费/不可出牌互不误合，战斗与弃牌窗自动安全让位。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(safetyHint.rectTransform, 224f, 34f, 40f);

            Text creditHint = XingShuUIFactory.CreateText(card, "CreditHint",
                "灵感来源与致谢：原作者 一路走来 (Glyceryl6) · github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git",
                11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(creditHint.rectTransform, 260f, 22f, 40f);
        }

        private void BuildBadgeCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "HandOrgBadgeCard", 230f);

            Text heading = XingShuUIFactory.CreateText(card, "Heading", "堆叠数量角标（×N）外观", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(heading.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 26f));

            _badgeShowBgToggle = XingShuUIFactory.CreateToggle(card, "BadgeShowBgToggle", "显示胶囊底衬", HandCardOrganizerRuntime.BadgeShowBg,
                val =>
                {
                    if (_suppressCallbacks) return;
                    HandCardOrganizerRuntime.SetBadgeShowBg(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopRight(_badgeShowBgToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(168f, 30f));

            Text posLbl = XingShuUIFactory.CreateText(card, "BadgePosLabel", "角标位置", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(posLbl.rectTransform, new Vector2(20f, -52f), new Vector2(100f, 30f));

            float px = 128f;
            for (int i = 0; i < 3; i++)
            {
                HandBadgePlacement captured = (HandBadgePlacement)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "BadgePos_" + i, HandCardOrganizerPolicy.GetBadgePlacementLabel(captured), () =>
                {
                    HandCardOrganizerRuntime.SetBadgePlacement(captured);
                    UpdateSync();
                }, 122f, 32f, 13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(px, -52f), new Vector2(122f, 32f));
                _badgePlacementButtons[i] = btn;
                px += 132f;
            }

            Text colLbl = XingShuUIFactory.CreateText(card, "BadgeColLabel", "角标配色", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(colLbl.rectTransform, new Vector2(20f, -100f), new Vector2(100f, 30f));

            float cx = 128f;
            for (int i = 0; i < 4; i++)
            {
                HandBadgeColorPreset captured = (HandBadgeColorPreset)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "BadgeCol_" + i, HandCardOrganizerPolicy.GetBadgeColorLabel(captured), () =>
                {
                    HandCardOrganizerRuntime.SetBadgeColor(captured);
                    UpdateSync();
                }, 98f, 32f, 13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(cx, -100f), new Vector2(98f, 32f));
                _badgeColorButtons[i] = btn;
                cx += 108f;
            }

            XingShuViewCardHelper.AddPercentSliderRow(card, "BadgeScale", "角标字号与胶囊缩放（75% - 150%）", 150f,
                XingShuConfigKeys.HandOrganizerBadgeScaleMin, XingShuConfigKeys.HandOrganizerBadgeScaleMax,
                HandCardOrganizerRuntime.BadgeScale,
                v =>
                {
                    HandCardOrganizerRuntime.SetBadgeScale(v);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _badgeScaleSlider, out _badgeScaleText);
        }

        private void BuildToolbarLayoutCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "HandOrgLayoutCard", 244f);

            Text heading = XingShuUIFactory.CreateText(card, "Heading",
                "局内悬浮工具栏缩放与位置偏移（未锁定可拖动；快捷键 " + XingShuHotkeys.Display(XingShuShortcut.HandOrganizerToggle) + " 展开/收起，可在快捷键设置修改）",
                14, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(heading.rectTransform, new Vector2(20f, -12f), new Vector2(560f, 26f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetHandOrgBtn", "恢复全部默认", () =>
            {
                HandCardOrganizerRuntime.ResetDefaults();
                UpdateSync();
            }, 116f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(116f, 30f));

            XingShuViewCardHelper.AddPercentSliderRow(card, "ToolbarScale", "工具栏整体缩放（75% - 145%）", 50f,
                XingShuConfigKeys.HandOrganizerToolbarScaleMin, XingShuConfigKeys.HandOrganizerToolbarScaleMax,
                HandCardOrganizerRuntime.ToolbarScale,
                v =>
                {
                    HandCardOrganizerRuntime.SetToolbarScale(v);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _toolbarScaleSlider, out _toolbarScaleText);

            XingShuViewCardHelper.AddSliderRow(card, "ToolbarOffX", "水平位置偏移 X（-480 ~ +480 px）", 110f,
                XingShuConfigKeys.HandOrganizerToolbarOffsetXMin, XingShuConfigKeys.HandOrganizerToolbarOffsetXMax,
                HandCardOrganizerRuntime.ToolbarOffsetX, $"{Mathf.RoundToInt(HandCardOrganizerRuntime.ToolbarOffsetX)} px",
                v =>
                {
                    HandCardOrganizerRuntime.SetToolbarOffset(Mathf.Round(v), HandCardOrganizerRuntime.ToolbarOffsetY);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _offsetXSlider, out _offsetXText);

            XingShuViewCardHelper.AddSliderRow(card, "ToolbarOffY", "垂直位置偏移 Y（-260 ~ +220 px）", 170f,
                XingShuConfigKeys.HandOrganizerToolbarOffsetYMin, XingShuConfigKeys.HandOrganizerToolbarOffsetYMax,
                HandCardOrganizerRuntime.ToolbarOffsetY, $"{Mathf.RoundToInt(HandCardOrganizerRuntime.ToolbarOffsetY)} px",
                v =>
                {
                    HandCardOrganizerRuntime.SetToolbarOffset(HandCardOrganizerRuntime.ToolbarOffsetX, Mathf.Round(v));
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _offsetYSlider, out _offsetYText);
        }

        internal void UpdateSync()
        {
            if (_statusText != null)
            {
                _statusText.text = HandCardOrganizerRuntime.GetLiveStatusSummary();
            }

            _suppressCallbacks = true;
            try
            {
                SyncToggle(_enabledToggle, HandCardOrganizerRuntime.IsEnabled);
                SyncToggle(_defaultMergeToggle, HandCardOrganizerRuntime.DefaultMerge);
                SyncToggle(_showToolbarToggle, HandCardOrganizerRuntime.ShowToolbar);
                SyncToggle(_playableFallbackToggle, HandCardOrganizerRuntime.PlayableAutoFallback);
                SyncToggle(_collapsedToggle, HandCardOrganizerRuntime.ToolbarCollapsed);
                SyncToggle(_lockedToggle, HandCardOrganizerRuntime.ToolbarLocked);
                SyncToggle(_badgeShowBgToggle, HandCardOrganizerRuntime.BadgeShowBg);

                SyncSlider(_badgeScaleSlider, HandCardOrganizerRuntime.BadgeScale, 0.005f);
                SyncSlider(_toolbarScaleSlider, HandCardOrganizerRuntime.ToolbarScale, 0.005f);
                SyncSlider(_offsetXSlider, HandCardOrganizerRuntime.ToolbarOffsetX, 0.5f);
                SyncSlider(_offsetYSlider, HandCardOrganizerRuntime.ToolbarOffsetY, 0.5f);
            }
            finally
            {
                _suppressCallbacks = false;
            }

            if (_badgeScaleText != null) _badgeScaleText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.BadgeScale * 100f)}%";
            if (_toolbarScaleText != null) _toolbarScaleText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.ToolbarScale * 100f)}%";
            if (_offsetXText != null) _offsetXText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.ToolbarOffsetX)} px";
            if (_offsetYText != null) _offsetYText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.ToolbarOffsetY)} px";

            int activeSort = (int)HandCardOrganizerRuntime.DefaultSort;
            for (int i = 0; i < _sortPresetButtons.Length; i++)
            {
                StylePresetButton(_sortPresetButtons[i], i == activeSort);
            }

            int activeFilter = (int)HandCardOrganizerRuntime.ActiveFilter;
            for (int i = 0; i < _liveFilterButtons.Length; i++)
            {
                StylePresetButton(_liveFilterButtons[i], i == activeFilter);
            }

            bool activeMerge = HandCardOrganizerRuntime.ActiveMerge;
            if (_liveMergeButtonText != null)
            {
                _liveMergeButtonText.text = activeMerge ? "合并：已开" : "合并：已关";
            }
            StylePresetButton(_liveMergeButton, activeMerge);

            int activePos = (int)HandCardOrganizerRuntime.BadgePlacement;
            for (int i = 0; i < _badgePlacementButtons.Length; i++)
            {
                StylePresetButton(_badgePlacementButtons[i], i == activePos);
            }

            int activeColor = (int)HandCardOrganizerRuntime.BadgeColor;
            for (int i = 0; i < _badgeColorButtons.Length; i++)
            {
                StylePresetButton(_badgeColorButtons[i], i == activeColor);
            }
        }

        private static void SyncToggle(Toggle toggle, bool value)
        {
            if (toggle != null && toggle.isOn != value)
            {
                toggle.isOn = value;
            }
        }

        private static void SyncSlider(Slider slider, float value, float eps)
        {
            if (slider != null && Mathf.Abs(slider.value - value) > eps)
            {
                slider.value = value;
            }
        }

        private static void StylePresetButton(Button btn, bool selected)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            Text lbl = btn.GetComponentInChildren<Text>();
            bool glass = XingShuUICenter.IsGlassActive;
            if (img != null)
            {
                if (glass)
                {
                    img.sprite = selected ? XingShuGlassSkin.ButtonAccentSprite : XingShuGlassSkin.ButtonSprite;
                    img.color = Color.white;
                }
                else
                {
                    Sprite sp = XingShuUIAssetService.GetSprite(selected ? "button_selected.png" : "button_secondary.png");
                    img.sprite = sp;
                    img.color = XingShuUIAssetService.IsFallbackSprite(sp)
                        ? (selected ? XingShuUITheme.PresetSelectedLime : XingShuUITheme.Card)
                        : Color.white;
                }
            }
            if (lbl != null)
            {
                lbl.color = selected
                    ? (glass ? Color.white : XingShuUITheme.PrimaryText)
                    : (glass ? XingShuGlassSkin.TextSecondary : XingShuUITheme.SecondaryText);
            }
        }
    }
}
