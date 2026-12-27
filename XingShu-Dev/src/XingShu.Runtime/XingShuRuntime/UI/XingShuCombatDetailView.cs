using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone settings page for "更详细的进战数据" (Tab 41, <c>combat-detail-hud</c>).
    /// </summary>
    internal sealed class XingShuCombatDetailView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;
        private Toggle _showVfxToggle;
        private Toggle _showCaptionsToggle;
        private Toggle _challengeToggle;
        private Toggle _showOthersToggle;
        private Toggle _showRelicsToggle;
        private Toggle _showAllBuffsToggle;
        private Toggle _lockToggle;
        private Button _modeIconBtn;
        private Button _modeCardBtn;
        private Button _belowBtn;
        private Button _aboveBtn;
        private Button _edgeBtn;
        private Button _customBtn;
        private Slider _scaleSlider;
        private Text _scaleText;
        private Slider _offsetYSlider;
        private Text _offsetYText;
        private InputField _excludeBuffInput;
        private InputField _excludeVfxInput;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuCombatDetailView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_CombatDetailHud", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "CombatDetailScrollView", out GameObject content);

            // Card 1: Core controls, display mode, docking & layout
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_CombatDetailHud", 538f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "更详细的进战数据", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "EnableCombatDetail", "开启进战数据", CombatDetailHudRuntime.IsEnabled,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetEnabled(v); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(180f, 32f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "被挑战确认与战斗中，以原生状态图标徽章（悬停/点击看详情）或详细卡片展示双方关键 Buff、摩西精密/破绽、充能与气垫、鼠鼠护盾、反击与怪物标记，并支持战斗角色额外 Buff 特效。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 44f, 38f, 40f);

            // Row 1 toggles
            _showVfxToggle = XingShuUIFactory.CreateToggle(card, "ShowBattleVfx", "角色身上显示额外 Buff 特效", CombatDetailHudRuntime.ShowVfx,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowVfx(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showVfxToggle.GetComponent<RectTransform>(), new Vector2(20f, -90f), new Vector2(265f, 30f));

            _showCaptionsToggle = XingShuUIFactory.CreateToggle(card, "ShowIconCaptions", "图标下方显示极简短名", CombatDetailHudRuntime.ShowCaptions,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowCaptions(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showCaptionsToggle.GetComponent<RectTransform>(), new Vector2(296f, -90f), new Vector2(236f, 30f));

            // Row 2 toggles
            _challengeToggle = XingShuUIFactory.CreateToggle(card, "ShowOnChallenge", "被挑战/发起挑战时提前显示", CombatDetailHudRuntime.ShowOnChallenge,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowOnChallenge(v); });
            XingShuViewCardHelper.PlaceTopLeft(_challengeToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(265f, 30f));

            _showOthersToggle = XingShuUIFactory.CreateToggle(card, "ShowForOthers", "显示他人进战数据", CombatDetailHudRuntime.ShowForOthers,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowForOthers(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showOthersToggle.GetComponent<RectTransform>(), new Vector2(296f, -126f), new Vector2(236f, 30f));

            // Row 3 toggles
            _showRelicsToggle = XingShuUIFactory.CreateToggle(card, "ShowRelics", "显示关键筹码（气垫/剑盾/鹰眼）", CombatDetailHudRuntime.ShowRelics,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowRelics(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showRelicsToggle.GetComponent<RectTransform>(), new Vector2(20f, -162f), new Vector2(265f, 30f));

            _showAllBuffsToggle = XingShuUIFactory.CreateToggle(card, "ShowAllBuffs", "同时显示其余活跃 Buff", CombatDetailHudRuntime.ShowAllBuffs,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetShowAllBuffs(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showAllBuffsToggle.GetComponent<RectTransform>(), new Vector2(296f, -162f), new Vector2(236f, 30f));

            // Row 4: Lock + Reset
            _lockToggle = XingShuUIFactory.CreateToggle(card, "LockCombatDetail", "锁定位置（禁止局内拖动）", CombatDetailHudRuntime.Locked,
                v => { if (!_suppressCallbacks) CombatDetailHudRuntime.SetLocked(v); });
            XingShuViewCardHelper.PlaceTopLeft(_lockToggle.GetComponent<RectTransform>(), new Vector2(20f, -200f), new Vector2(260f, 30f));

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetCombatDetail", "恢复默认布局",
                () => { CombatDetailHudRuntime.ResetLayout(); UpdateSync(); afterReset?.Invoke(); }, 124f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -200f), new Vector2(124f, 30f));
            afterReset = _peek.After(resetBtn);

            // Display style selector
            Text modeLabel = XingShuUIFactory.CreateText(card, "DisplayModeLabel", "展示样式", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(modeLabel.rectTransform, new Vector2(20f, -242f), new Vector2(220f, 22f));

            _modeIconBtn = XingShuViewCardHelper.CreateActionButton(card, "ModeIconBadges", "图标徽章（默认·悬停看详情）",
                () => { CombatDetailHudRuntime.SetDisplayMode(0); UpdateSync(); }, 224f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_modeIconBtn.GetComponent<RectTransform>(), new Vector2(20f, -270f), new Vector2(224f, 32f));

            _modeCardBtn = XingShuViewCardHelper.CreateActionButton(card, "ModeDetailCards", "详细卡片列表（展开说明）",
                () => { CombatDetailHudRuntime.SetDisplayMode(1); UpdateSync(); }, 214f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_modeCardBtn.GetComponent<RectTransform>(), new Vector2(254f, -270f), new Vector2(214f, 32f));

            // Placement presets (4 compact buttons, fits cleanly inside desktop & mobile width)
            Text placeLabel = XingShuUIFactory.CreateText(card, "PlacementLabel", "停靠位置（自动避让出牌区卡面）", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(placeLabel.rectTransform, new Vector2(20f, -314f), new Vector2(320f, 22f));

            _belowBtn = XingShuViewCardHelper.CreateActionButton(card, "PlaceBelow", "出牌区下方", () => { CombatDetailHudRuntime.SetPlacement(0); UpdateSync(); }, 112f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_belowBtn.GetComponent<RectTransform>(), new Vector2(20f, -342f), new Vector2(112f, 32f));

            _aboveBtn = XingShuViewCardHelper.CreateActionButton(card, "PlaceAbove", "出牌区上方", () => { CombatDetailHudRuntime.SetPlacement(1); UpdateSync(); }, 112f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_aboveBtn.GetComponent<RectTransform>(), new Vector2(140f, -342f), new Vector2(112f, 32f));

            _edgeBtn = XingShuViewCardHelper.CreateActionButton(card, "PlaceSideEdges", "两侧中段", () => { CombatDetailHudRuntime.SetPlacement(2); UpdateSync(); }, 104f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_edgeBtn.GetComponent<RectTransform>(), new Vector2(260f, -342f), new Vector2(104f, 32f));

            _customBtn = XingShuViewCardHelper.CreateActionButton(card, "PlaceCustom", "自由拖动", () => { CombatDetailHudRuntime.SetPlacement(3); UpdateSync(); }, 104f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_customBtn.GetComponent<RectTransform>(), new Vector2(372f, -342f), new Vector2(104f, 32f));

            // Scale slider
            XingShuViewCardHelper.AddPercentSliderRow(card, "CombatDetailScale", "图标 / 卡片大小（70%–180%）", 392f,
                XingShuConfigKeys.CombatDetailHudScaleMin, XingShuConfigKeys.CombatDetailHudScaleMax,
                CombatDetailHudRuntime.Scale,
                v => { CombatDetailHudRuntime.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _scaleSlider, out _scaleText, _peek);

            // OffsetY slider
            Text offLabel = XingShuUIFactory.CreateText(card, "OffsetYLabel", "上下微调偏移（-240 ~ +240 px）", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(offLabel.rectTransform, new Vector2(20f, -456f), new Vector2(320f, 22f));

            _offsetYText = XingShuUIFactory.CreateText(card, "OffsetYValue", FormatOffset(CombatDetailHudRuntime.OffsetY), 13, XingShuUITheme.NumericAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopRight(_offsetYText.rectTransform, new Vector2(-20f, -456f), new Vector2(100f, 22f));

            Action onPeekOffset = null;
            _offsetYSlider = XingShuUIFactory.CreateSlider(card, "OffsetYSlider",
                XingShuConfigKeys.CombatDetailHudOffsetYMin,
                XingShuConfigKeys.CombatDetailHudOffsetYMax,
                CombatDetailHudRuntime.OffsetY,
                v =>
                {
                    if (_suppressCallbacks) return;
                    CombatDetailHudRuntime.SetOffsetY(Mathf.Round(v));
                    if (_offsetYText != null) _offsetYText.text = FormatOffset(CombatDetailHudRuntime.OffsetY);
                    onPeekOffset?.Invoke();
                });
            _offsetYSlider.wholeNumbers = true;
            XingShuViewCardHelper.PlaceStretchTop(_offsetYSlider.GetComponent<RectTransform>(), 486f, 30f, 40f);
            onPeekOffset = _peek.After(_offsetYSlider, offLabel, _offsetYText);

            // Card 2: Excluded Buff IDs filter (matching BattleBuffDisplay)
            GameObject filterCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_CombatDetailExclude", 184f);
            Text fTitle = XingShuUIFactory.CreateText(filterCard, "FilterTitle", "按 Buff 编号排除（可选）", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(fTitle.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 24f));

            Text fHint = XingShuUIFactory.CreateText(filterCard, "FilterHint",
                "鼠标悬停图标可查看每个 Buff 对应的 #编号；多个编号用英文逗号分隔，留空表示不过滤。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(fHint.rectTransform, 40f, 26f, 40f);

            Text exBuffLabel = XingShuUIFactory.CreateText(filterCard, "ExBuffLabel", "不显示图标的 Buff 编号", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(exBuffLabel.rectTransform, new Vector2(20f, -74f), new Vector2(170f, 32f));

            _excludeBuffInput = XingShuUIFactory.CreateInputField(filterCard, "ExBuffInput", "例如 10001,10002", CombatDetailHudRuntime.ExcludedBuffIdsRaw,
                "combat_detail_ex_buff",
                onEndEdit: text => { if (!_suppressCallbacks) { CombatDetailHudRuntime.SetExcludedBuffIds(text); UpdateSync(); } },
                fontSize: 13);
            XingShuViewCardHelper.PlaceTopLeft(_excludeBuffInput.GetComponent<RectTransform>(), new Vector2(194f, -74f), new Vector2(236f, 32f));

            Button applyBuffBtn = XingShuViewCardHelper.CreateActionButton(filterCard, "ApplyExBuff", "保存",
                () => { CombatDetailHudRuntime.SetExcludedBuffIds(_excludeBuffInput != null ? _excludeBuffInput.text : ""); UpdateSync(); }, 68f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(applyBuffBtn.GetComponent<RectTransform>(), new Vector2(-20f, -74f), new Vector2(68f, 32f));

            Text exVfxLabel = XingShuUIFactory.CreateText(filterCard, "ExVfxLabel", "不播放特效的 Buff 编号", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(exVfxLabel.rectTransform, new Vector2(20f, -120f), new Vector2(170f, 32f));

            _excludeVfxInput = XingShuUIFactory.CreateInputField(filterCard, "ExVfxInput", "例如 10001,10002", CombatDetailHudRuntime.ExcludedVfxIdsRaw,
                "combat_detail_ex_vfx",
                onEndEdit: text => { if (!_suppressCallbacks) { CombatDetailHudRuntime.SetExcludedVfxIds(text); UpdateSync(); } },
                fontSize: 13);
            XingShuViewCardHelper.PlaceTopLeft(_excludeVfxInput.GetComponent<RectTransform>(), new Vector2(194f, -120f), new Vector2(236f, 32f));

            Button applyVfxBtn = XingShuViewCardHelper.CreateActionButton(filterCard, "ApplyExVfx", "保存",
                () => { CombatDetailHudRuntime.SetExcludedVfxIds(_excludeVfxInput != null ? _excludeVfxInput.text : ""); UpdateSync(); }, 68f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(applyVfxBtn.GetComponent<RectTransform>(), new Vector2(-20f, -120f), new Vector2(68f, 32f));

            // Card 3: Highlights legend & attribution
            GameObject legendCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_CombatDetailLegend", 224f);
            Text lTitle = XingShuUIFactory.CreateText(legendCard, "LegendTitle", "图标识别清单与灵感致谢", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(lTitle.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 24f));

            Text lBody = XingShuUIFactory.CreateText(legendCard, "LegendBody",
                "• 图标角标规则：右下角 = 层数 / 充能进度 / 技能就绪✓，右上角 = 剩余轮数 / CD；PC 鼠标悬停或手机轻点任意图标即可展开完整描述。\n" +
                "• 摩西 & 蓝海晴专项：原生图标高亮精密技巧（层数/3）、精密攻击、破绽、虚弱印记/宿命回响以及双方主动技能冷却。\n" +
                "• 充能与气垫 / 护盾 / 反击：安全气囊筹码徽章（充能 ≥ 6 亮色免死，不足 6 灰暗标出进度）、鼠鼠护盾/无敌/格挡/坚固，及原生反击/禁反击图标。\n" +
                "• 战斗 Buff 展示与角色额外 Buff 特效灵感致谢：BattleBuffDisplay（原作者：一路走来 / Glyceryl6）。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(lBody.rectTransform, 42f, 168f, 40f);
        }

        private static string FormatOffset(float offset)
        {
            int v = Mathf.RoundToInt(offset);
            return v > 0 ? ("+" + v + " px") : (v + " px");
        }

        private static void StylePresetBtn(Button btn, bool active)
        {
            if (btn == null) return;
            XingShuHandOrganizerView.StylePresetButton(btn, active);
        }

        internal void UpdateSync()
        {
            int mode = CombatDetailHudRuntime.DisplayMode;
            float scale = CombatDetailHudRuntime.Scale;
            float offY = CombatDetailHudRuntime.OffsetY;
            int placement = CombatDetailHudRuntime.Placement;
            string exBuffs = CombatDetailHudRuntime.ExcludedBuffIdsRaw;
            string exVfx = CombatDetailHudRuntime.ExcludedVfxIdsRaw;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != CombatDetailHudRuntime.IsEnabled)
                _enabledToggle.isOn = CombatDetailHudRuntime.IsEnabled;
            if (_showVfxToggle != null && _showVfxToggle.isOn != CombatDetailHudRuntime.ShowVfx)
                _showVfxToggle.isOn = CombatDetailHudRuntime.ShowVfx;
            if (_showCaptionsToggle != null && _showCaptionsToggle.isOn != CombatDetailHudRuntime.ShowCaptions)
                _showCaptionsToggle.isOn = CombatDetailHudRuntime.ShowCaptions;
            if (_challengeToggle != null && _challengeToggle.isOn != CombatDetailHudRuntime.ShowOnChallenge)
                _challengeToggle.isOn = CombatDetailHudRuntime.ShowOnChallenge;
            if (_showOthersToggle != null && _showOthersToggle.isOn != CombatDetailHudRuntime.ShowForOthers)
                _showOthersToggle.isOn = CombatDetailHudRuntime.ShowForOthers;
            if (_showRelicsToggle != null && _showRelicsToggle.isOn != CombatDetailHudRuntime.ShowRelics)
                _showRelicsToggle.isOn = CombatDetailHudRuntime.ShowRelics;
            if (_showAllBuffsToggle != null && _showAllBuffsToggle.isOn != CombatDetailHudRuntime.ShowAllBuffs)
                _showAllBuffsToggle.isOn = CombatDetailHudRuntime.ShowAllBuffs;
            if (_lockToggle != null && _lockToggle.isOn != CombatDetailHudRuntime.Locked)
                _lockToggle.isOn = CombatDetailHudRuntime.Locked;
            if (_scaleSlider != null && Mathf.Abs(_scaleSlider.value - scale) > 0.005f)
                _scaleSlider.value = scale;
            if (_offsetYSlider != null && Mathf.Abs(_offsetYSlider.value - offY) > 0.5f)
                _offsetYSlider.value = offY;
            if (_excludeBuffInput != null && !_excludeBuffInput.isFocused && _excludeBuffInput.text != exBuffs)
                _excludeBuffInput.text = exBuffs;
            if (_excludeVfxInput != null && !_excludeVfxInput.isFocused && _excludeVfxInput.text != exVfx)
                _excludeVfxInput.text = exVfx;
            _suppressCallbacks = false;

            if (_scaleText != null) _scaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_offsetYText != null) _offsetYText.text = FormatOffset(offY);
            StylePresetBtn(_modeIconBtn, mode == 0);
            StylePresetBtn(_modeCardBtn, mode == 1);
            StylePresetBtn(_belowBtn, placement == 0);
            StylePresetBtn(_aboveBtn, placement == 1);
            StylePresetBtn(_edgeBtn, placement == 2);
            StylePresetBtn(_customBtn, placement == 3);
        }
    }
}
