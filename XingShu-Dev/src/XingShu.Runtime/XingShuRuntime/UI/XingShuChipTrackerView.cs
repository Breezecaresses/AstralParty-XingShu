using System;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Chip / Relic Choice Tracker (筹码选择追踪, Tab 31, <c>chip-tracker</c>).
    /// Manages MatchChipPanel floating window, official circular Battle Token multi-player showcase,
    /// and custom Blue / Purple / Gold rarity font colors.
    /// </summary>
    internal sealed class XingShuChipTrackerView
    {
        private readonly struct ColorPreset
        {
            public readonly string Name;
            public readonly string Hex;
            public ColorPreset(string name, string hex) { Name = name; Hex = hex; }
        }

        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _windowVisibleToggle;
        private Toggle _panelLockToggle;
        private Slider _panelScaleSlider;
        private Text _panelScaleValueText;
        private Toggle _chipShowcaseToggle;
        private Toggle _autoHideToggle;
        private Slider _autoHideSecSlider;
        private Text _autoHideSecValueText;
        private Slider _showcaseScaleSlider;
        private Text _showcaseScaleValueText;
        private Toggle _showcaseLockToggle;
        private Text _showcasePosStatusText;
        private Toggle _chipColorToggle;
        private Toggle _chipBoldToggle;
        private Toggle _chipBadgeToggle;
        private Toggle _chipUnchosenToggle;
        private Toggle _chipRerollToggle;
        private Toggle _chipSortToggle;
        private Toggle _chipKeywordToggle;
        private InputField _chipBlueInput;
        private InputField _chipPurpleInput;
        private InputField _chipOrangeInput;
        private Image _chipBlueSwatch;
        private Image _chipPurpleSwatch;
        private Image _chipOrangeSwatch;
        private Text _chipBlueErr;
        private Text _chipPurpleErr;
        private Text _chipOrangeErr;
        private Text _previewText;
        private Slider _fontSlider;
        private Text _fontValueText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuChipTrackerView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_ChipTracker", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ChipTrackerScrollView", out GameObject content);

            // Card 1: 队友选筹码官方圆形弹窗（自动关闭秒数 / 大小缩放 / 拖动定位 / 确认锁定）
            GameObject card1 = XingShuViewCardHelper.CreateCardContainer(content, "Card_ChipShowcaseControl", 338f);
            Text title1 = XingShuUIFactory.CreateText(card1, "Title", "他人选筹码弹窗（官方圆形徽章）", 17, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title1.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 28f));

            _chipShowcaseToggle = XingShuUIFactory.CreateToggle(card1, "ChipShowcaseToggle", "开启选筹码弹窗", SelectionShowcaseOverlay.ChipEnabled,
                v => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetChipEnabled(v); });
            XingShuViewCardHelper.PlaceTopRight(_chipShowcaseToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 28f));

            Text desc1 = XingShuUIFactory.CreateText(card1, "Description",
                "队友选筹码时弹出官方圆形 Battle Token 徽章（多人同屏按楼层合并）。未锁定时可直接按住弹窗拖动位置，满意后点击「确认并锁定位置」防止误触。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc1.rectTransform, 46f, 38f, 40f);

            _autoHideToggle = XingShuUIFactory.CreateToggle(card1, "ChipAutoHideToggle", "全部选定后自动关闭", SelectionShowcaseOverlay.ChipAutoHide,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetChipAutoHide(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_autoHideToggle.GetComponent<RectTransform>(), new Vector2(20f, -92f), new Vector2(240f, 30f));

            _showcaseLockToggle = XingShuUIFactory.CreateToggle(card1, "ChipShowcaseLockToggle", "锁定弹窗位置（防误触拖动）", SelectionShowcaseOverlay.ChipPosLocked,
                v =>
                {
                    if (_suppressCallbacks) return;
                    SelectionShowcaseOverlay.SetChipPosLocked(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_showcaseLockToggle.GetComponent<RectTransform>(), new Vector2(276f, -92f), new Vector2(260f, 30f));

            XingShuViewCardHelper.AddSliderRow(card1, "ChipAutoHideSec", "自动关闭时长（1–60 秒）", 132f,
                XingShuConfigKeys.ShowcaseAutoHideSecMin, XingShuConfigKeys.ShowcaseAutoHideSecMax,
                SelectionShowcaseOverlay.ChipAutoHideSeconds, FormatAutoHideSeconds(SelectionShowcaseOverlay.ChipAutoHide, SelectionShowcaseOverlay.ChipAutoHideSeconds),
                v =>
                {
                    SelectionShowcaseOverlay.SetChipAutoHideSeconds(Mathf.RoundToInt(v));
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _autoHideSecSlider, out _autoHideSecValueText);
            if (_autoHideSecSlider != null) _autoHideSecSlider.wholeNumbers = true;

            XingShuViewCardHelper.AddPercentSliderRow(card1, "ChipShowcaseScale", "弹窗大小缩放（50%–135%）", 192f,
                SelectionShowcaseLayoutPolicy.ScaleMin, SelectionShowcaseLayoutPolicy.ScaleMax,
                SelectionShowcaseOverlay.ChipScale,
                v =>
                {
                    SelectionShowcaseOverlay.SetChipScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _showcaseScaleSlider, out _showcaseScaleValueText, _peek);

            _showcasePosStatusText = XingShuUIFactory.CreateText(card1, "ChipShowcasePosStatus", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_showcasePosStatusText.rectTransform, 252f, 22f, 40f);

            Button previewPosBtn = XingShuViewCardHelper.CreateActionButton(card1, "PreviewChipShowcasePos", "拖动调整位置与大小",
                () => SelectionShowcaseOverlay.StartPositionPreview(SelectionShowcaseKind.RelicChoices, reopenTab: 31), 178f, 34f, 12);
            XingShuViewCardHelper.PlaceTopLeft(previewPosBtn.GetComponent<RectTransform>(), new Vector2(20f, -286f), new Vector2(178f, 34f));

            Action afterResetShowcase = null;
            Button resetShowcaseBtn = XingShuViewCardHelper.CreateActionButton(card1, "ResetChipShowcaseLayout", "重置弹窗位置与大小",
                () =>
                {
                    SelectionShowcaseOverlay.ResetChipLayout();
                    UpdateSync();
                    afterResetShowcase?.Invoke();
                }, 162f, 34f, 12);
            XingShuViewCardHelper.PlaceTopLeft(resetShowcaseBtn.GetComponent<RectTransform>(), new Vector2(210f, -286f), new Vector2(162f, 34f));
            afterResetShowcase = _peek.After(resetShowcaseBtn);

            // Card 2: 筹码记录浮窗（显示 / 缩放 / 拖动锁定）
            GameObject cardPanel = XingShuViewCardHelper.CreateCardContainer(content, "Card_ChipWindowControl", 196f);
            Text titlePanel = XingShuUIFactory.CreateText(cardPanel, "Title", "筹码记录浮窗（历史与三选一流水）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(titlePanel.rectTransform, new Vector2(20f, -12f), new Vector2(310f, 26f));

            _windowVisibleToggle = XingShuUIFactory.CreateToggle(cardPanel, "ChipWindowVisible", "显示筹码记录窗", MatchChipPanel.IsVisible,
                v => { if (!_suppressCallbacks) MatchChipPanel.SetVisible(v); });
            XingShuViewCardHelper.PlaceTopRight(_windowVisibleToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(180f, 26f));

            _panelLockToggle = XingShuUIFactory.CreateToggle(cardPanel, "ChipPanelLockToggle", "锁定记录窗位置（禁止标题栏拖动）", MatchChipPanel.Locked,
                v =>
                {
                    if (_suppressCallbacks) return;
                    MatchChipPanel.SetLocked(v);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopLeft(_panelLockToggle.GetComponent<RectTransform>(), new Vector2(20f, -46f), new Vector2(300f, 28f));

            XingShuViewCardHelper.AddPercentSliderRow(cardPanel, "ChipPanelScale", "记录窗大小缩放（60%–160%）", 82f,
                XingShuConfigKeys.MatchChipPanelScaleMin, XingShuConfigKeys.MatchChipPanelScaleMax,
                MatchChipPanel.Scale,
                v =>
                {
                    MatchChipPanel.SetScale(Mathf.Round(v * 20f) / 20f);
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _panelScaleSlider, out _panelScaleValueText, _peek);

            Action afterResetPos = null;
            Button resetPosBtn = XingShuViewCardHelper.CreateActionButton(cardPanel, "ResetChipPos", "重置记录窗位置与大小",
                () =>
                {
                    MatchChipPanel.ResetLayout();
                    UpdateSync();
                    afterResetPos?.Invoke();
                }, 168f, 32f, 12);
            XingShuViewCardHelper.PlaceTopLeft(resetPosBtn.GetComponent<RectTransform>(), new Vector2(20f, -146f), new Vector2(168f, 32f));
            afterResetPos = _peek.After(resetPosBtn);

            // Card 3: 筹码品质配色与显示自定义
            GameObject card2 = XingShuViewCardHelper.CreateCardContainer(content, "Card_ChipStyleCustom", 438f);
            Text title2 = XingShuUIFactory.CreateText(card2, "Title", "筹码品质配色与记录自定义", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title2.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            Button resetColorBtn = XingShuViewCardHelper.CreateActionButton(card2, "ResetChipStyle", "恢复默认配色", () =>
            {
                MatchEconomyPreferences.ResetAllCustomizationDefaults();
                UpdateSync();
                MatchChipPanel.RefreshAppearance();
            }, 124f, 28f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetColorBtn.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(124f, 28f));

            _chipColorToggle = XingShuUIFactory.CreateToggle(card2, "ChipColorToggle", "按蓝/紫/金品质着色", MatchEconomyPreferences.ChipColorByQuality,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipColorByQuality = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipColorToggle.GetComponent<RectTransform>(), new Vector2(20f, -46f), new Vector2(230f, 28f));

            _chipBoldToggle = XingShuUIFactory.CreateToggle(card2, "ChipBoldToggle", "筹码名称加粗", MatchEconomyPreferences.ChipBoldFont,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipBoldFont = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipBoldToggle.GetComponent<RectTransform>(), new Vector2(276f, -46f), new Vector2(210f, 28f));

            _chipBadgeToggle = XingShuUIFactory.CreateToggle(card2, "ChipBadgeToggle", "显示品质前缀 [蓝/紫/金]", MatchEconomyPreferences.ChipShowQualityBadge,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipShowQualityBadge = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipBadgeToggle.GetComponent<RectTransform>(), new Vector2(20f, -78f), new Vector2(230f, 28f));

            _chipUnchosenToggle = XingShuUIFactory.CreateToggle(card2, "ChipUnchosenToggle", "显示未选候选筹码", MatchEconomyPreferences.ChipShowUnchosen,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipShowUnchosen = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipUnchosenToggle.GetComponent<RectTransform>(), new Vector2(276f, -78f), new Vector2(210f, 28f));

            _chipRerollToggle = XingShuUIFactory.CreateToggle(card2, "ChipRerollToggle", "显示刷新跳过记录", MatchEconomyPreferences.ChipShowReroll,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipShowReroll = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipRerollToggle.GetComponent<RectTransform>(), new Vector2(20f, -110f), new Vector2(230f, 28f));

            _chipSortToggle = XingShuUIFactory.CreateToggle(card2, "ChipSortToggle", "总览按品质排序 (金→紫→蓝)", MatchEconomyPreferences.ChipSortByQuality,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipSortByQuality = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipSortToggle.GetComponent<RectTransform>(), new Vector2(276f, -110f), new Vector2(240f, 28f));

            _chipKeywordToggle = XingShuUIFactory.CreateToggle(card2, "ChipKeywordToggle", "显示关键词 (治愈/充能)", MatchEconomyPreferences.ChipShowKeyword,
                v => { if (_suppressCallbacks) return; MatchEconomyPreferences.ChipShowKeyword = v; OnChanged(); });
            XingShuViewCardHelper.PlaceTopLeft(_chipKeywordToggle.GetComponent<RectTransform>(), new Vector2(20f, -142f), new Vector2(230f, 28f));

            CreateChipColorRow(card2, "ChipBlue", "蓝色筹码", -182f, 1,
                new[] { new ColorPreset("亮蓝", "#58B8FF"), new ColorPreset("冰青", "#38BDF8"), new ColorPreset("钴蓝", "#60A5FA"), new ColorPreset("碧青", "#2DD4BF") },
                out _chipBlueInput, out _chipBlueSwatch, out _chipBlueErr);

            CreateChipColorRow(card2, "ChipPurple", "紫色筹码", -218f, 2,
                new[] { new ColorPreset("霓紫", "#D56BFF"), new ColorPreset("浅紫", "#C985FF"), new ColorPreset("丁香", "#D8B4FE"), new ColorPreset("玫紫", "#F472B6") },
                out _chipPurpleInput, out _chipPurpleSwatch, out _chipPurpleErr);

            CreateChipColorRow(card2, "ChipOrange", "金色筹码", -254f, 3,
                new[] { new ColorPreset("耀金", "#FFAA2B"), new ColorPreset("亮黄", "#FDE047"), new ColorPreset("琥珀", "#FB923C"), new ColorPreset("烈橙", "#F97316") },
                out _chipOrangeInput, out _chipOrangeSwatch, out _chipOrangeErr);

            XingShuViewCardHelper.AddSliderRow(card2, "ChipFontDelta", "记录窗字号微调", 298f,
                XingShuConfigKeys.EconomyPanelFontDeltaMin, XingShuConfigKeys.EconomyPanelFontDeltaMax,
                MatchEconomyPreferences.FontDelta, FormatFontDelta(MatchEconomyPreferences.FontDelta),
                v =>
                {
                    MatchEconomyPreferences.FontDelta = Mathf.RoundToInt(v);
                    MatchChipPanel.RefreshAppearance();
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _fontSlider, out _fontValueText, _peek);

            GameObject previewStage = XingShuUIFactory.CreateUIObject("ChipPreviewStage_Swatch", card2);
            XingShuViewCardHelper.PlaceStretchTop(previewStage.GetComponent<RectTransform>(), 374f, 40f, 40f);
            Image stageImg = previewStage.AddComponent<Image>();
            stageImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(
                8,
                new Color(0.08f, 0.11f, 0.17f, 0.94f),
                new Color(0.55f, 0.72f, 0.96f, 0.30f),
                1.1f);
            stageImg.type = Image.Type.Sliced;
            stageImg.color = Color.white;
            stageImg.raycastTarget = false;
            LayoutElement stageLe = previewStage.AddComponent<LayoutElement>();
            stageLe.minHeight = 40f;
            stageLe.preferredHeight = 40f;

            _previewText = XingShuUIFactory.CreateText(previewStage, "ChipPreview_Swatch", "", 13, Color.white, TextAnchor.MiddleLeft);
            _previewText.supportRichText = true;
            XingShuDetailLayout.Fill(_previewText.rectTransform, 12f, 4f, 12f, 4f);
        }

        private void CreateChipColorRow(
            GameObject parent,
            string rowName,
            string labelText,
            float yPos,
            int quality,
            ColorPreset[] presets,
            out InputField hexInput,
            out Image swatch,
            out Text errText)
        {
            Text lbl = XingShuUIFactory.CreateText(parent, rowName + "_Lbl", labelText, 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(lbl.rectTransform, new Vector2(20f, yPos), new Vector2(72f, 28f));

            GameObject swGo = XingShuUIFactory.CreateUIObject(rowName + "_Swatch", parent);
            swatch = swGo.AddComponent<Image>();
            swatch.sprite = XingShuUIAssetService.WhiteSprite;
            XingShuViewCardHelper.PlaceTopLeft(swatch.rectTransform, new Vector2(96f, yPos - 4f), new Vector2(20f, 20f));

            string curHex = MatchEconomyPreferences.GetChipColorHex(quality);
            if (MatchEconomyPreferences.TryParseColor(curHex, out Color initCol, out _)) swatch.color = initCol;

            hexInput = XingShuUIFactory.CreateInputField(parent, rowName + "_Hex", "#RRGGBB", curHex, rowName, null, null, 12);
            hexInput.characterLimit = 9;
            XingShuViewCardHelper.PlaceTopLeft(hexInput.GetComponent<RectTransform>(), new Vector2(124f, yPos), new Vector2(92f, 28f));

            errText = XingShuUIFactory.CreateText(parent, rowName + "_Err", "", 11, new Color(0.95f, 0.36f, 0.36f, 1f), TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(errText.rectTransform, new Vector2(456f, yPos), new Vector2(110f, 28f));

            InputField capInput = hexInput;
            Image capSwatch = swatch;
            Text capErr = errText;

            float pStartX = 224f;
            for (int i = 0; i < presets.Length; i++)
            {
                ColorPreset p = presets[i];
                Button pBtn = XingShuViewCardHelper.CreateActionButton(parent, $"{rowName}_P{i}", p.Name, () =>
                {
                    MatchEconomyPreferences.SetChipColorHex(quality, p.Hex);
                    _suppressCallbacks = true;
                    try { capInput.text = p.Hex; } finally { _suppressCallbacks = false; }
                    if (MatchEconomyPreferences.TryParseColor(p.Hex, out Color col, out _)) capSwatch.color = col;
                    capErr.text = "";
                    OnChanged();
                }, 52f, 26f, 11);
                XingShuViewCardHelper.PlaceTopLeft(pBtn.GetComponent<RectTransform>(), new Vector2(pStartX + i * 57f, yPos - 1f), new Vector2(52f, 26f));
            }

            capInput.onValueChanged.AddListener(val =>
            {
                if (_suppressCallbacks) return;
                if (MatchEconomyPreferences.TryParseColor(val, out Color col, out string norm))
                {
                    capSwatch.color = col;
                    capErr.text = "";
                    MatchEconomyPreferences.SetChipColorHex(quality, norm);
                    OnChanged();
                }
            });

            capInput.onEndEdit.AddListener(val =>
            {
                if (_suppressCallbacks) return;
                if (MatchEconomyPreferences.TryParseColor(val, out Color col, out string norm))
                {
                    _suppressCallbacks = true;
                    try { capInput.text = norm; } finally { _suppressCallbacks = false; }
                    capSwatch.color = col;
                    capErr.text = "";
                    MatchEconomyPreferences.SetChipColorHex(quality, norm);
                    OnChanged();
                }
                else
                {
                    capErr.text = "格式需 #RRGGBB";
                }
            });
        }

        private void OnChanged()
        {
            RefreshPreview();
            MatchChipPanel.RefreshAppearance();
        }

        private void RefreshPreview()
        {
            if (_previewText == null) return;
            string gold = MatchEconomyPreferences.FormatChipRichText(1, _ => "金色飞星", _ => 3, _ => "标记", forDarkPreview: true);
            string purple = MatchEconomyPreferences.FormatChipRichText(2, _ => "大背包", _ => 2, _ => "", forDarkPreview: true);
            string blue = MatchEconomyPreferences.FormatChipRichText(3, "★", "(已选)", _ => "医疗箱", _ => 1, _ => "治愈", forDarkPreview: true);
            _previewText.text = $"<color=#B8C8DE>配色预览：</color>{gold}  ·  {purple}  ·  {blue}";
        }

        private static string FormatFontDelta(int delta) => delta > 0 ? $"+{delta}px" : (delta < 0 ? $"{delta}px" : "标准");
        private static string FormatAutoHideSeconds(bool enabled, int sec) => enabled ? $"{sec} 秒" : "常驻";

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_windowVisibleToggle != null) _windowVisibleToggle.SetIsOnWithoutNotify(MatchChipPanel.IsVisible);
            if (_panelLockToggle != null) _panelLockToggle.SetIsOnWithoutNotify(MatchChipPanel.Locked);
            if (_panelScaleSlider != null) _panelScaleSlider.SetValueWithoutNotify(MatchChipPanel.Scale);
            if (_chipShowcaseToggle != null) _chipShowcaseToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ChipEnabled);
            if (_autoHideToggle != null) _autoHideToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ChipAutoHide);
            if (_autoHideSecSlider != null) _autoHideSecSlider.SetValueWithoutNotify(SelectionShowcaseOverlay.ChipAutoHideSeconds);
            if (_showcaseScaleSlider != null) _showcaseScaleSlider.SetValueWithoutNotify(SelectionShowcaseOverlay.ChipScale);
            if (_showcaseLockToggle != null) _showcaseLockToggle.SetIsOnWithoutNotify(SelectionShowcaseOverlay.ChipPosLocked);
            if (_chipColorToggle != null) _chipColorToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipColorByQuality);
            if (_chipBoldToggle != null) _chipBoldToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipBoldFont);
            if (_chipBadgeToggle != null) _chipBadgeToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowQualityBadge);
            if (_chipUnchosenToggle != null) _chipUnchosenToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowUnchosen);
            if (_chipRerollToggle != null) _chipRerollToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowReroll);
            if (_chipSortToggle != null) _chipSortToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipSortByQuality);
            if (_chipKeywordToggle != null) _chipKeywordToggle.SetIsOnWithoutNotify(MatchEconomyPreferences.ChipShowKeyword);
            if (_fontSlider != null) _fontSlider.SetValueWithoutNotify(MatchEconomyPreferences.FontDelta);
            SyncColorInput(_chipBlueInput, _chipBlueSwatch, 1);
            SyncColorInput(_chipPurpleInput, _chipPurpleSwatch, 2);
            SyncColorInput(_chipOrangeInput, _chipOrangeSwatch, 3);
            _suppressCallbacks = false;

            if (_autoHideSecValueText != null) _autoHideSecValueText.text = FormatAutoHideSeconds(SelectionShowcaseOverlay.ChipAutoHide, SelectionShowcaseOverlay.ChipAutoHideSeconds);
            if (_showcaseScaleValueText != null) _showcaseScaleValueText.text = $"{Mathf.RoundToInt(SelectionShowcaseOverlay.ChipScale * 100f)}%";
            if (_panelScaleValueText != null) _panelScaleValueText.text = $"{Mathf.RoundToInt(MatchChipPanel.Scale * 100f)}%";
            if (_showcasePosStatusText != null)
            {
                string posLabel = SelectionShowcaseOverlay.ChipPosCustom
                    ? $"自定义 ({Mathf.RoundToInt(SelectionShowcaseOverlay.ChipPosX * 100f)}%, {Mathf.RoundToInt(SelectionShowcaseOverlay.ChipPosY * 100f)}%)"
                    : "默认居中";
                string lockLabel = SelectionShowcaseOverlay.ChipPosLocked ? "已锁定位置" : "未锁定（可直接拖动）";
                _showcasePosStatusText.text = $"弹窗当前状态：{posLabel} · {lockLabel}";
            }
            if (_fontValueText != null) _fontValueText.text = FormatFontDelta(MatchEconomyPreferences.FontDelta);
            RefreshPreview();
        }

        private static void SyncColorInput(InputField input, Image swatch, int quality)
        {
            string hex = MatchEconomyPreferences.GetChipColorHex(quality);
            if (input != null && !input.isFocused && input.text != hex) input.text = hex;
            if (swatch != null && MatchEconomyPreferences.TryParseColor(hex, out Color col, out _)) swatch.color = col;
        }
    }
}
