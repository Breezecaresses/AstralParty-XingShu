using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Upgraded 4-card vertical scroll page for Color Dynamic Nickname (彩色动态名字, Tab 33, <c>color-nickname</c>).
    /// Works seamlessly in both Frosted Glass and Native UI skins, as well as touch-friendly Android mobile layout.
    /// </summary>
    internal sealed class XingShuColorNameView
    {
        private readonly GameObject _root;
        private GameObject _content;
        private RectTransform _contentRt;

        // Card 1: Overview, Mode, Alias Input & Live Preview
        private Toggle _masterToggle;
        private Button _modeFlowBtn;
        private Button _modeCustomBtn;
        private Toggle _profileEntryToggle;
        private Button _resetBtn;
        private InputField _aliasInput;
        private Text _previewText;
        private Text _statusText;

        // Card 2: Dynamic Flow (Mode 0)
        private GameObject _flowCard;
        private Button _scopeSelfBtn;
        private Button _scopeAllBtn;
        private readonly List<Button> _flowPresetBtns = new List<Button>(5);
        private Button _flowBoldBtn;
        private Button _flowItalicBtn;
        private Button _flowUnderlineBtn;
        private Slider _flowSpeedSlider;
        private Text _flowSpeedValueText;

        // Card 3: Palette & Gradients (Mode 1)
        private GameObject _paletteCard;
        private LayoutElement _paletteCardLe;
        private Button _tabSolidBtn;
        private Button _tabGradientBtn;
        private Text _paletteSelectedHint;
        private GameObject _solidGridGo;
        private GridLayoutGroup _solidGrid;
        private GameObject _gradGridGo;
        private GridLayoutGroup _gradGrid;
        private readonly List<Button> _solidSwatchBtns = new List<Button>(56);
        private readonly List<Button> _gradSwatchBtns = new List<Button>(50);
        private int _paletteSubTab; // 0 = 55 Solid Colors, 1 = 49 Gradients

        // Card 4: Effects, Font Sizes, Gradient Direction & Patterns (Mode 1)
        private GameObject _styleCard;
        private readonly List<Button> _effectBtns = new List<Button>(6);
        private readonly List<Button> _sizeBtns = new List<Button>(11);
        private readonly List<Button> _gradDirBtns = new List<Button>(3);
        private readonly List<Button> _patternBtns = new List<Button>(6);
        private Text _gradDirHintText;
        private Text _patternHintText;

        // Sync state caches (0-GC steady state)
        private bool _suppressCallbacks;
        private int _lastMode = -1;
        private int _lastSubTab = -1;
        private int _lastProfileVersion = -1;
        private int _lastSkinRevision = -1;
        private int _lastScope = -1;
        private int _lastPreset = -1;
        private bool _lastEnabled;
        private bool _lastProfileEntry;
        private bool _lastBold;
        private bool _lastItalic;
        private bool _lastUnderline;
        private float _lastGridWidth = -1f;
        private float _nextFlowPreviewAt;

        internal GameObject Root => _root;

        internal XingShuColorNameView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_ColorName", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ColorNameScrollView", out _content);
            _contentRt = _content.GetComponent<RectTransform>();

            BuildOverviewCard();
            BuildFlowCard();
            BuildPaletteCard();
            BuildStyleCard();

            ApplyModeVisibility(force: true);
            RefreshAllVisuals(force: true);
        }

        // =========================================================================
        // Card 1: Overview, Mode Switcher, Custom Alias Input & Live Preview
        // =========================================================================
        private void BuildOverviewCard()
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(_content, "Card_ColorName_Overview", 282f, featureHeader: true);

            Text title = XingShuUIFactory.CreateText(card, "Title", "彩色动态名字", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(280f, 26f));

            _masterToggle = XingShuUIFactory.CreateToggle(card, "ColorNameMasterToggle", "开启彩色动态名字",
                XingShuColorName.IsEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    XingShuColorName.IsEnabled = val;
                    RefreshAllVisuals(force: true);
                });
            XingShuViewCardHelper.PlaceTopRight(_masterToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(188f, 34f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "100% 本地炫彩昵称渲染，零官服发包风险；支持动态流光、55 种纯色、49 组渐变、分段字号透明度与花字排版，并自动修复局内彩色昵称截断。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 42f, 34f, 40f);

            // Mode & Profile Entry row
            Text modeLbl = XingShuUIFactory.CreateText(card, "ModeLabel", "渲染模式", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(modeLbl.rectTransform, new Vector2(20f, -84f), new Vector2(76f, 30f));

            _modeFlowBtn = XingShuViewCardHelper.CreateActionButton(card, "Btn_ModeFlow", "动态流光", () =>
            {
                XingShuColorName.Mode = 0;
                ApplyModeVisibility(force: true);
                RefreshAllVisuals(force: true);
            }, 102f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_modeFlowBtn.GetComponent<RectTransform>(), new Vector2(100f, -84f), new Vector2(102f, 30f));

            _modeCustomBtn = XingShuViewCardHelper.CreateActionButton(card, "Btn_ModeCustom", "自定义炫彩", () =>
            {
                XingShuColorName.Mode = 1;
                ApplyModeVisibility(force: true);
                RefreshAllVisuals(force: true);
            }, 112f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_modeCustomBtn.GetComponent<RectTransform>(), new Vector2(210f, -84f), new Vector2(112f, 30f));

            _profileEntryToggle = XingShuUIFactory.CreateToggle(card, "ProfileEntryToggle", "个人资料入口",
                XingShuColorName.ProfileEntryEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    XingShuColorName.ProfileEntryEnabled = val;
                });
            XingShuViewCardHelper.PlaceTopLeft(_profileEntryToggle.GetComponent<RectTransform>(), new Vector2(330f, -83f), new Vector2(154f, 32f));

            _resetBtn = XingShuViewCardHelper.CreateActionButton(card, "Btn_ResetColorName", "恢复原名", () =>
            {
                ColorNameProfileStore.ResetCurrent();
                XingShuColorName.NotifyProfileChanged();
                SyncAliasInputFromStore();
                RefreshAllVisuals(force: true);
            }, 96f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(_resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -84f), new Vector2(96f, 30f));

            // Custom Alias Input Row
            Text aliasLbl = XingShuUIFactory.CreateText(card, "AliasLabel", "展示文本", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(aliasLbl.rectTransform, new Vector2(20f, -124f), new Vector2(76f, 32f));

            _aliasInput = XingShuUIFactory.CreateInputField(
                card,
                "ColorName_AliasInput",
                "留空沿用当前昵称，支持 {字号} 或 {字号:不透明度} 分段",
                ColorNameProfileStore.Current.CustomText,
                "ColorName_Alias",
                null,
                val =>
                {
                    if (_suppressCallbacks) return;
                    ApplyAliasText(val);
                },
                12);
            RectTransform inRt = _aliasInput.GetComponent<RectTransform>();
            inRt.anchorMin = new Vector2(0f, 1f);
            inRt.anchorMax = new Vector2(1f, 1f);
            inRt.pivot = new Vector2(0f, 1f);
            inRt.anchoredPosition = new Vector2(100f, -124f);
            inRt.sizeDelta = new Vector2(-304f, 32f);

            Button applyBtn = XingShuViewCardHelper.CreateActionButton(card, "Btn_ApplyAlias", "应用文本", () =>
            {
                ApplyAliasText(_aliasInput != null ? _aliasInput.text : string.Empty);
            }, 86f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(applyBtn.GetComponent<RectTransform>(), new Vector2(-112f, -124f), new Vector2(86f, 32f));

            Button clearBtn = XingShuViewCardHelper.CreateActionButton(card, "Btn_ClearAlias", "清空文本", () =>
            {
                if (_aliasInput != null)
                {
                    _suppressCallbacks = true;
                    _aliasInput.text = string.Empty;
                    _suppressCallbacks = false;
                }
                ApplyAliasText(string.Empty);
            }, 84f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(clearBtn.GetComponent<RectTransform>(), new Vector2(-20f, -124f), new Vector2(84f, 32f));

            // Dark Frosted Live Preview Box ("Swatch" suffix prevents GlassSkin from washing out dark stage contrast)
            GameObject previewBox = XingShuUIFactory.CreateUIObject("PreviewStage_Swatch", card);
            RectTransform pbRt = previewBox.GetComponent<RectTransform>();
            XingShuViewCardHelper.PlaceStretchTop(pbRt, 166f, 74f, 40f);
            Image pbImg = previewBox.AddComponent<Image>();
            pbImg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(
                10,
                new Color(0.06f, 0.09f, 0.14f, 0.92f),
                new Color(0.55f, 0.72f, 0.96f, 0.32f),
                1.2f);
            pbImg.type = Image.Type.Sliced;
            pbImg.color = Color.white;
            pbImg.raycastTarget = false;
            LayoutElement pbLe = previewBox.AddComponent<LayoutElement>();
            pbLe.minHeight = 72f;
            pbLe.preferredHeight = 74f;

            _previewText = XingShuUIFactory.CreateText(previewBox, "PreviewText_Swatch", "", 24, Color.white, TextAnchor.MiddleCenter);
            _previewText.supportRichText = true;
            _previewText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _previewText.verticalOverflow = VerticalWrapMode.Truncate;
            RectTransform ptRt = _previewText.rectTransform;
            ptRt.anchorMin = Vector2.zero;
            ptRt.anchorMax = Vector2.one;
            ptRt.offsetMin = new Vector2(14f, 6f);
            ptRt.offsetMax = new Vector2(-14f, -6f);

            // Live Account & Length Status Line
            _statusText = XingShuUIFactory.CreateText(card, "Status", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 248f, 24f, 40f);
        }

        // =========================================================================
        // Card 2: Dynamic Flow Settings (Visible in Mode 0)
        // =========================================================================
        private void BuildFlowCard()
        {
            _flowCard = XingShuViewCardHelper.CreateCardContainer(_content, "Card_ColorName_Flow", 224f);

            Text title = XingShuUIFactory.CreateText(_flowCard, "Title", "动态流光设置", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(280f, 24f));

            Text scopeLbl = XingShuUIFactory.CreateText(_flowCard, "ScopeLabel", "作用范围", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(scopeLbl.rectTransform, new Vector2(20f, -46f), new Vector2(76f, 30f));

            _scopeSelfBtn = XingShuViewCardHelper.CreateActionButton(_flowCard, "FlowScope_Self", "仅自己", () =>
            {
                XingShuColorName.Scope = 0;
                RefreshFlowVisuals(force: true);
            }, 100f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_scopeSelfBtn.GetComponent<RectTransform>(), new Vector2(100f, -46f), new Vector2(100f, 30f));

            _scopeAllBtn = XingShuViewCardHelper.CreateActionButton(_flowCard, "FlowScope_All", "全员 (不含AI)", () =>
            {
                XingShuColorName.Scope = 1;
                RefreshFlowVisuals(force: true);
            }, 126f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_scopeAllBtn.GetComponent<RectTransform>(), new Vector2(208f, -46f), new Vector2(126f, 30f));

            Text presetLbl = XingShuUIFactory.CreateText(_flowCard, "PresetLabel", "流光配色", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(presetLbl.rectTransform, new Vector2(20f, -86f), new Vector2(76f, 34f));

            GameObject presetRow = XingShuUIFactory.CreateUIObject("FlowPresetRow", _flowCard);
            RectTransform prRt = presetRow.GetComponent<RectTransform>();
            prRt.anchorMin = new Vector2(0f, 1f);
            prRt.anchorMax = new Vector2(1f, 1f);
            prRt.pivot = new Vector2(0f, 1f);
            prRt.anchoredPosition = new Vector2(100f, -86f);
            prRt.sizeDelta = new Vector2(-120f, 34f);
            HorizontalLayoutGroup prHlg = presetRow.AddComponent<HorizontalLayoutGroup>();
            prHlg.spacing = 8f;
            prHlg.childAlignment = TextAnchor.MiddleLeft;
            prHlg.childForceExpandWidth = true;
            prHlg.childForceExpandHeight = true;

            _flowPresetBtns.Clear();
            for (int i = 0; i < ColorNamePalettes.FlowPresetNames.Length; i++)
            {
                int idx = i;
                Button pb = XingShuViewCardHelper.CreateActionButton(presetRow, "FlowPreset_" + idx, ColorNamePalettes.FlowPresetNames[idx], () =>
                {
                    XingShuColorName.Preset = idx;
                    RefreshFlowVisuals(force: true);
                    RefreshPreviewAndStatus();
                }, 96f, 34f, 12);
                AddFlowPresetAccentBar(pb.gameObject, idx);
                _flowPresetBtns.Add(pb);
            }

            Text styleLbl = XingShuUIFactory.CreateText(_flowCard, "FlowStyleLabel", "字体样式", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(styleLbl.rectTransform, new Vector2(20f, -130f), new Vector2(76f, 30f));

            _flowBoldBtn = XingShuViewCardHelper.CreateActionButton(_flowCard, "FlowStyle_Bold", "粗体", () =>
            {
                XingShuColorName.IsBold = !XingShuColorName.IsBold;
                RefreshFlowVisuals(force: true);
                RefreshPreviewAndStatus();
            }, 88f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_flowBoldBtn.GetComponent<RectTransform>(), new Vector2(100f, -130f), new Vector2(88f, 30f));

            _flowItalicBtn = XingShuViewCardHelper.CreateActionButton(_flowCard, "FlowStyle_Italic", "斜体", () =>
            {
                XingShuColorName.IsItalic = !XingShuColorName.IsItalic;
                RefreshFlowVisuals(force: true);
                RefreshPreviewAndStatus();
            }, 88f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_flowItalicBtn.GetComponent<RectTransform>(), new Vector2(196f, -130f), new Vector2(88f, 30f));

            _flowUnderlineBtn = XingShuViewCardHelper.CreateActionButton(_flowCard, "FlowStyle_Underline", "下划线", () =>
            {
                XingShuColorName.IsUnderline = !XingShuColorName.IsUnderline;
                RefreshFlowVisuals(force: true);
                RefreshPreviewAndStatus();
            }, 92f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(_flowUnderlineBtn.GetComponent<RectTransform>(), new Vector2(292f, -130f), new Vector2(92f, 30f));

            XingShuViewCardHelper.AddSliderRow(_flowCard, "ColorFlowSpeed", "流光速度", 168f,
                XingShuConfigKeys.ColorNameSpeedMin, XingShuConfigKeys.ColorNameSpeedMax,
                XingShuColorName.FlowSpeed, $"{XingShuColorName.FlowSpeed:F1}x",
                v =>
                {
                    XingShuColorName.FlowSpeed = Mathf.Round(v * 10f) / 10f;
                    UpdateSync();
                },
                () => _suppressCallbacks,
                out _flowSpeedSlider, out _flowSpeedValueText);
        }

        // =========================================================================
        // Card 3: 55 Solid Colors & 49 Curated Gradients (Visible in Mode 1)
        // =========================================================================
        private void BuildPaletteCard()
        {
            _paletteCard = XingShuViewCardHelper.CreateCardContainer(_content, "Card_ColorName_Palette", 360f);
            _paletteCardLe = _paletteCard.GetComponent<LayoutElement>();

            Text title = XingShuUIFactory.CreateText(_paletteCard, "Title", "调色板与渐变", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(220f, 26f));

            _tabSolidBtn = XingShuViewCardHelper.CreateActionButton(_paletteCard, "Tab_SolidColors", "55 种纯色", () =>
            {
                _paletteSubTab = 0;
                ApplyPaletteSubTabVisibility(force: true);
            }, 108f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(_tabSolidBtn.GetComponent<RectTransform>(), new Vector2(-136f, -10f), new Vector2(108f, 30f));

            _tabGradientBtn = XingShuViewCardHelper.CreateActionButton(_paletteCard, "Tab_Gradients", "49 组渐变", () =>
            {
                _paletteSubTab = 1;
                ApplyPaletteSubTabVisibility(force: true);
            }, 108f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(_tabGradientBtn.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(108f, 30f));

            _paletteSelectedHint = XingShuUIFactory.CreateText(_paletteCard, "Hint", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_paletteSelectedHint.rectTransform, 46f, 22f, 40f);

            // Solid Colors Grid: 1 clear ("原色") + 55 solid colors = 56 tiles (8 cols x 7 rows on desktop)
            _solidGridGo = XingShuUIFactory.CreateUIObject("SolidPaletteGrid", _paletteCard);
            RectTransform sgRt = _solidGridGo.GetComponent<RectTransform>();
            sgRt.anchorMin = new Vector2(0f, 1f);
            sgRt.anchorMax = new Vector2(1f, 1f);
            sgRt.pivot = new Vector2(0.5f, 1f);
            sgRt.anchoredPosition = new Vector2(0f, -76f);
            sgRt.sizeDelta = new Vector2(-40f, 262f);

            _solidGrid = _solidGridGo.AddComponent<GridLayoutGroup>();
            _solidGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _solidGrid.constraintCount = 8;
            _solidGrid.spacing = new Vector2(6f, 6f);
            _solidGrid.cellSize = new Vector2(88f, 32f);
            _solidGrid.childAlignment = TextAnchor.UpperLeft;

            _solidSwatchBtns.Clear();
            // Slot 0: Clear ("原色")
            Button clearSolidBtn = CreateSolidSwatchButton(_solidGridGo, "SolidSwatch_0", ColorNamePalettes.ClearEntryLabel, string.Empty, () =>
            {
                ColorNameProfileStore.MutateAndSave(p =>
                {
                    p.SolidColor = string.Empty;
                    p.GradStart = string.Empty;
                    p.GradEnd = string.Empty;
                });
                XingShuColorName.NotifyProfileChanged();
                RefreshCustomVisuals(force: true);
            });
            _solidSwatchBtns.Add(clearSolidBtn);

            for (int i = 0; i < ColorNamePalettes.SolidColors.Length; i++)
            {
                ColorNamePalettes.SolidColorEntry entry = ColorNamePalettes.SolidColors[i];
                string capturedHex = entry.Hex;
                Button btn = CreateSolidSwatchButton(_solidGridGo, "SolidSwatch_" + (i + 1), entry.Name, capturedHex, () =>
                {
                    ColorNameProfileStore.MutateAndSave(p =>
                    {
                        p.SolidColor = capturedHex;
                        p.GradStart = string.Empty;
                        p.GradEnd = string.Empty;
                    });
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                });
                _solidSwatchBtns.Add(btn);
            }

            // Gradient Grid: 1 clear ("原色/清除") + 49 gradients = 50 tiles (5 cols x 10 rows on desktop)
            _gradGridGo = XingShuUIFactory.CreateUIObject("GradientPaletteGrid", _paletteCard);
            RectTransform ggRt = _gradGridGo.GetComponent<RectTransform>();
            ggRt.anchorMin = new Vector2(0f, 1f);
            ggRt.anchorMax = new Vector2(1f, 1f);
            ggRt.pivot = new Vector2(0.5f, 1f);
            ggRt.anchoredPosition = new Vector2(0f, -76f);
            ggRt.sizeDelta = new Vector2(-40f, 374f);

            _gradGrid = _gradGridGo.AddComponent<GridLayoutGroup>();
            _gradGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _gradGrid.constraintCount = 5;
            _gradGrid.spacing = new Vector2(6f, 6f);
            _gradGrid.cellSize = new Vector2(142f, 32f);
            _gradGrid.childAlignment = TextAnchor.UpperLeft;

            _gradSwatchBtns.Clear();
            Button clearGradBtn = CreateSolidSwatchButton(_gradGridGo, "GradSwatch_0", "原色/清除", string.Empty, () =>
            {
                ColorNameProfileStore.MutateAndSave(p =>
                {
                    p.SolidColor = string.Empty;
                    p.GradStart = string.Empty;
                    p.GradEnd = string.Empty;
                });
                XingShuColorName.NotifyProfileChanged();
                RefreshCustomVisuals(force: true);
            });
            _gradSwatchBtns.Add(clearGradBtn);

            for (int i = 0; i < ColorNamePalettes.Gradients.Length; i++)
            {
                ColorNamePalettes.GradientEntry grad = ColorNamePalettes.Gradients[i];
                string capStart = grad.StartHex;
                string capEnd = grad.EndHex;
                Button btn = CreateGradientSwatchButton(_gradGridGo, "GradSwatch_" + (i + 1), grad.Name, capStart, capEnd, () =>
                {
                    ColorNameProfileStore.MutateAndSave(p =>
                    {
                        p.SolidColor = string.Empty;
                        p.GradStart = capStart;
                        p.GradEnd = capEnd;
                    });
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                });
                _gradSwatchBtns.Add(btn);
            }

            ApplyPaletteSubTabVisibility(force: true);
        }

        // =========================================================================
        // Card 4: Effects, Font Sizes, Gradient Direction & Patterns (Visible in Mode 1)
        // =========================================================================
        private void BuildStyleCard()
        {
            _styleCard = XingShuViewCardHelper.CreateCardContainer(_content, "Card_ColorName_Style", 292f);

            Text title = XingShuUIFactory.CreateText(_styleCard, "Title", "特效、字号与花字排版", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(280f, 24f));

            // Row 1: 6 atomic multi-select effects
            Text fxLbl = XingShuUIFactory.CreateText(_styleCard, "EffectsLabel", "文字特效", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(fxLbl.rectTransform, new Vector2(20f, -46f), new Vector2(76f, 30f));

            GameObject fxRow = CreateStretchRow(_styleCard, "EffectsRow", 100f, 46f, 30f, 8f);
            _effectBtns.Clear();
            for (int i = 0; i < ColorNamePalettes.AtomicEffects.Length; i++)
            {
                ColorNamePalettes.EffectEntry fx = ColorNamePalettes.AtomicEffects[i];
                string capKey = fx.Key;
                Button btn = XingShuViewCardHelper.CreateActionButton(fxRow, "Effect_" + capKey, fx.Label, () =>
                {
                    ColorNameProfileStore.MutateAndSave(p =>
                    {
                        p.Effects = ColorNameRenderer.ToggleEffect(p.Effects, capKey);
                    });
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                }, 84f, 30f, 12);
                _effectBtns.Add(btn);
            }

            // Row 2: 11 font size pills
            Text sizeLbl = XingShuUIFactory.CreateText(_styleCard, "SizeLabel", "字号大小", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(sizeLbl.rectTransform, new Vector2(20f, -86f), new Vector2(76f, 30f));

            GameObject sizeRow = CreateStretchRow(_styleCard, "SizesRow", 100f, 86f, 30f, 5f);
            _sizeBtns.Clear();
            for (int i = 0; i < ColorNamePalettes.FontSizes.Length; i++)
            {
                int capPx = ColorNamePalettes.FontSizes[i];
                Button btn = XingShuViewCardHelper.CreateActionButton(sizeRow, "FontSize_" + capPx, ColorNamePalettes.SizeLabel(capPx), () =>
                {
                    ColorNameProfileStore.MutateAndSave(p => p.FontSize = capPx);
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                }, 56f, 30f, 11);
                _sizeBtns.Add(btn);
            }

            Text sizeNote = XingShuUIFactory.CreateText(_styleCard, "SizeNote",
                "提示：局内左侧角色栏会自动去除 [size] 标签，保持与血量/增益面板完美对齐；支持在展示文本使用 {48} 或 {60:80} 分段。",
                11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(sizeNote.rectTransform, 120f, 22f, 40f);

            // Row 3: 3 gradient directions
            Text dirLbl = XingShuUIFactory.CreateText(_styleCard, "GradDirLabel", "渐变方向", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(dirLbl.rectTransform, new Vector2(20f, -152f), new Vector2(76f, 30f));

            GameObject dirRow = XingShuUIFactory.CreateUIObject("GradDirRow", _styleCard);
            RectTransform drRt = dirRow.GetComponent<RectTransform>();
            drRt.anchorMin = new Vector2(0f, 1f);
            drRt.anchorMax = new Vector2(0f, 1f);
            drRt.pivot = new Vector2(0f, 1f);
            drRt.anchoredPosition = new Vector2(100f, -152f);
            drRt.sizeDelta = new Vector2(276f, 30f);
            HorizontalLayoutGroup drHlg = dirRow.AddComponent<HorizontalLayoutGroup>();
            drHlg.spacing = 8f;
            drHlg.childForceExpandWidth = true;
            drHlg.childForceExpandHeight = true;

            _gradDirBtns.Clear();
            for (int i = 0; i < ColorNamePalettes.GradientDirectionLabels.Length; i++)
            {
                int capDir = i;
                Button btn = XingShuViewCardHelper.CreateActionButton(dirRow, "GradDir_" + capDir, ColorNamePalettes.GradientDirectionLabels[capDir], () =>
                {
                    ColorNameProfileStore.MutateAndSave(p => p.GradDirection = capDir);
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                }, 84f, 30f, 12);
                _gradDirBtns.Add(btn);
            }

            _gradDirHintText = XingShuUIFactory.CreateText(_styleCard, "GradDirHint", "", 11, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform gdhRt = _gradDirHintText.rectTransform;
            gdhRt.anchorMin = new Vector2(0f, 1f);
            gdhRt.anchorMax = new Vector2(1f, 1f);
            gdhRt.pivot = new Vector2(0f, 1f);
            gdhRt.anchoredPosition = new Vector2(388f, -152f);
            gdhRt.sizeDelta = new Vector2(-408f, 30f);

            // Row 4: 6 fancy patterns
            Text patLbl = XingShuUIFactory.CreateText(_styleCard, "PatternLabel", "花字排版", 12, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(patLbl.rectTransform, new Vector2(20f, -196f), new Vector2(76f, 32f));

            GameObject patRow = CreateStretchRow(_styleCard, "PatternsRow", 100f, 196f, 32f, 8f);
            _patternBtns.Clear();
            for (int i = 0; i < ColorNamePalettes.PatternLabels.Length; i++)
            {
                int capPat = i;
                Button btn = XingShuViewCardHelper.CreateActionButton(patRow, "Pattern_" + capPat, ColorNamePalettes.PatternLabels[capPat], () =>
                {
                    ColorNameProfileStore.MutateAndSave(p => p.Pattern = capPat);
                    XingShuColorName.NotifyProfileChanged();
                    RefreshCustomVisuals(force: true);
                }, 92f, 32f, 12);
                _patternBtns.Add(btn);
            }

            _patternHintText = XingShuUIFactory.CreateText(_styleCard, "PatternHint", "", 11, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_patternHintText.rectTransform, 236f, 24f, 40f);
        }

        // =========================================================================
        // Swatch Builders (XingShuGlassSkin "Swatch" safe!)
        // =========================================================================
        private static Button CreateSolidSwatchButton(GameObject parent, string name, string label, string hex, Action onClick)
        {
            Button btn = XingShuViewCardHelper.CreateActionButton(parent, name, string.Empty, onClick, 86f, 32f, 11);
            // Remove default button text so SwatchLabel renders cleanly above the color fill.
            Transform oldTxt = btn.transform.Find("Text");
            if (oldTxt != null) UnityEngine.Object.DestroyImmediate(oldTxt.gameObject);

            bool hasColor = ColorNamePalettes.TryParseHexRgb(hex, out byte r, out byte g, out byte b);
            Color fillCol = hasColor ? new Color(r / 255f, g / 255f, b / 255f, 1f) : new Color(0.20f, 0.25f, 0.34f, 0.94f);

            GameObject swatchGo = XingShuUIFactory.CreateUIObject("ColorSwatch", btn.gameObject);
            RectTransform swRt = swatchGo.GetComponent<RectTransform>();
            swRt.anchorMin = Vector2.zero;
            swRt.anchorMax = Vector2.one;
            swRt.offsetMin = new Vector2(3f, 3f);
            swRt.offsetMax = new Vector2(-3f, -3f);
            Image swImg = swatchGo.AddComponent<Image>();
            swImg.sprite = XingShuUIAssetService.WhiteSprite;
            swImg.color = fillCol;
            swImg.raycastTarget = false;

            double lum = hasColor ? ColorNamePalettes.GetRelativeLuminance(r, g, b) : 0.2d;
            Color textCol = lum >= 0.62d ? new Color(0.10f, 0.12f, 0.18f, 1f) : Color.white;

            Text lbl = XingShuUIFactory.CreateText(btn.gameObject, "SwatchLabel", label, 12, textCol, TextAnchor.MiddleCenter, FontStyle.Bold);
            lbl.raycastTarget = false;
            RectTransform lblRt = lbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(4f, 2f);
            lblRt.offsetMax = new Vector2(-4f, -2f);

            if (lum < 0.62d)
            {
                Shadow sh = lbl.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.45f);
                sh.effectDistance = new Vector2(0.8f, -0.8f);
            }

            return btn;
        }

        private static Button CreateGradientSwatchButton(GameObject parent, string name, string label, string startHex, string endHex, Action onClick)
        {
            Button btn = XingShuViewCardHelper.CreateActionButton(parent, name, string.Empty, onClick, 140f, 32f, 11);
            Transform oldTxt = btn.transform.Find("Text");
            if (oldTxt != null) UnityEngine.Object.DestroyImmediate(oldTxt.gameObject);

            ColorNamePalettes.TryParseHexRgb(startHex, out byte sr, out byte sg, out byte sb);
            ColorNamePalettes.TryParseHexRgb(endHex, out byte er, out byte eg, out byte eb);

            GameObject wrap = XingShuUIFactory.CreateUIObject("GradSwatchWrap", btn.gameObject);
            RectTransform wRt = wrap.GetComponent<RectTransform>();
            wRt.anchorMin = Vector2.zero;
            wRt.anchorMax = Vector2.one;
            wRt.offsetMin = new Vector2(3f, 3f);
            wRt.offsetMax = new Vector2(-3f, -3f);

            const int strips = 4;
            for (int s = 0; s < strips; s++)
            {
                double t = s / (double)(strips - 1);
                ColorNamePalettes.LerpRgb(sr, sg, sb, er, eg, eb, t, out byte cr, out byte cg, out byte cb);
                GameObject stripGo = XingShuUIFactory.CreateUIObject("Swatch_" + s, wrap);
                RectTransform stRt = stripGo.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(s / (float)strips, 0f);
                stRt.anchorMax = new Vector2((s + 1) / (float)strips, 1f);
                stRt.offsetMin = Vector2.zero;
                stRt.offsetMax = Vector2.zero;
                Image stImg = stripGo.AddComponent<Image>();
                stImg.sprite = XingShuUIAssetService.WhiteSprite;
                stImg.color = new Color(cr / 255f, cg / 255f, cb / 255f, 1f);
                stImg.raycastTarget = false;
            }

            double avgLum = (ColorNamePalettes.GetRelativeLuminance(sr, sg, sb)
                           + ColorNamePalettes.GetRelativeLuminance(er, eg, eb)) * 0.5d;
            Color textCol = avgLum >= 0.64d ? new Color(0.10f, 0.12f, 0.18f, 1f) : Color.white;

            Text lbl = XingShuUIFactory.CreateText(btn.gameObject, "SwatchLabel", label, 12, textCol, TextAnchor.MiddleCenter, FontStyle.Bold);
            lbl.raycastTarget = false;
            RectTransform lblRt = lbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(6f, 2f);
            lblRt.offsetMax = new Vector2(-6f, -2f);

            Shadow sh = lbl.gameObject.AddComponent<Shadow>();
            sh.effectColor = avgLum >= 0.64d ? new Color(1f, 1f, 1f, 0.45f) : new Color(0f, 0f, 0f, 0.55f);
            sh.effectDistance = new Vector2(0.8f, -0.8f);

            return btn;
        }

        private static void AddFlowPresetAccentBar(GameObject buttonGo, int presetIndex)
        {
            GameObject bar = XingShuUIFactory.CreateUIObject("FlowBarWrap", buttonGo);
            RectTransform bRt = bar.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f);
            bRt.anchorMax = new Vector2(1f, 0f);
            bRt.pivot = new Vector2(0.5f, 0f);
            bRt.offsetMin = new Vector2(6f, 2f);
            bRt.offsetMax = new Vector2(-6f, 5f);

            const int strips = 4;
            for (int s = 0; s < strips; s++)
            {
                ColorNamePolicy.EvaluatePresetColorAt(presetIndex, s * 0.22d, out byte r, out byte g, out byte b);
                GameObject st = XingShuUIFactory.CreateUIObject("Swatch_" + s, bar);
                RectTransform stRt = st.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(s / (float)strips, 0f);
                stRt.anchorMax = new Vector2((s + 1) / (float)strips, 1f);
                stRt.offsetMin = Vector2.zero;
                stRt.offsetMax = Vector2.zero;
                Image img = st.AddComponent<Image>();
                img.sprite = XingShuUIAssetService.WhiteSprite;
                img.color = new Color(r / 255f, g / 255f, b / 255f, 0.95f);
                img.raycastTarget = false;
            }
        }

        private static GameObject CreateStretchRow(GameObject card, string name, float leftX, float topY, float height, float spacing)
        {
            GameObject row = XingShuUIFactory.CreateUIObject(name, card);
            RectTransform rt = row.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(leftX, -topY);
            rt.sizeDelta = new Vector2(-(leftX + 20f), height);
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        // =========================================================================
        // State Sync, Mode/Tab Visibility & Live Preview
        // =========================================================================
        private void ApplyAliasText(string raw)
        {
            string cleaned = (raw ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            ColorNameProfileStore.MutateAndSave(p => p.CustomText = cleaned);
            XingShuColorName.NotifyProfileChanged();
            RefreshPreviewAndStatus();
        }

        private void SyncAliasInputFromStore()
        {
            if (_aliasInput == null) return;
            string wanted = ColorNameProfileStore.Current != null ? ColorNameProfileStore.Current.CustomText : string.Empty;
            if (!_aliasInput.isFocused && !string.Equals(_aliasInput.text, wanted, StringComparison.Ordinal))
            {
                _suppressCallbacks = true;
                _aliasInput.text = wanted;
                _suppressCallbacks = false;
            }
        }

        private void ApplyModeVisibility(bool force = false)
        {
            int mode = XingShuColorName.Mode;
            if (!force && mode == _lastMode) return;
            _lastMode = mode;

            bool isFlow = mode == 0;
            if (_flowCard != null) _flowCard.SetActive(isFlow);
            if (_paletteCard != null) _paletteCard.SetActive(!isFlow);
            if (_styleCard != null) _styleCard.SetActive(!isFlow);

            XingShuGlassSkin.ApplySelectableButton(_modeFlowBtn, isFlow);
            XingShuGlassSkin.ApplySelectableButton(_modeCustomBtn, !isFlow);

            if (!isFlow)
            {
                ApplyPaletteSubTabVisibility(force: true);
            }
            RebuildScrollLayout();
        }

        private void ApplyPaletteSubTabVisibility(bool force = false)
        {
            if (!force && _paletteSubTab == _lastSubTab) return;
            _lastSubTab = _paletteSubTab;

            bool showSolid = _paletteSubTab == 0;
            if (_solidGridGo != null) _solidGridGo.SetActive(showSolid);
            if (_gradGridGo != null) _gradGridGo.SetActive(!showSolid);

            XingShuGlassSkin.ApplySelectableButton(_tabSolidBtn, showSolid);
            XingShuGlassSkin.ApplySelectableButton(_tabGradientBtn, !showSolid);

            if (!XingShuMobileUIHelper.IsMobile && _paletteCardLe != null)
            {
                float cardH = showSolid ? 356f : 466f;
                _paletteCardLe.preferredHeight = cardH;
                _paletteCardLe.minHeight = cardH;
            }
            RebuildScrollLayout();
        }

        private void RebuildScrollLayout()
        {
            if (_contentRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRt);
            }
            XingShuGlassSkin.InvalidateRestyleCache(_root);
            XingShuVanillaSkin.InvalidateRestyleCache(_root);
            XingShuComicSkin.InvalidateRestyleCache(_root);
        }

        private void UpdateDesktopGridCellSizes()
        {
            if (XingShuMobileUIHelper.IsMobile || _paletteCard == null || !_paletteCard.activeInHierarchy) return;
            RectTransform cardRt = _paletteCard.GetComponent<RectTransform>();
            if (cardRt == null) return;
            float width = cardRt.rect.width;
            if (width < 120f || Mathf.Abs(width - _lastGridWidth) < 2f) return;
            _lastGridWidth = width;

            float avail = Mathf.Max(260f, width - 40f);
            if (_solidGrid != null)
            {
                int cols = 8;
                float cellW = Mathf.Floor((avail - (cols - 1) * _solidGrid.spacing.x) / cols);
                _solidGrid.cellSize = new Vector2(Mathf.Max(52f, cellW), 32f);
            }
            if (_gradGrid != null)
            {
                int cols = 5;
                float cellW = Mathf.Floor((avail - (cols - 1) * _gradGrid.spacing.x) / cols);
                _gradGrid.cellSize = new Vector2(Mathf.Max(82f, cellW), 32f);
            }
        }

        private void RefreshAllVisuals(bool force = false)
        {
            ApplyModeVisibility(force);
            RefreshFlowVisuals(force);
            RefreshCustomVisuals(force);
            RefreshPreviewAndStatus();
        }

        private void RefreshFlowVisuals(bool force = false)
        {
            int scope = XingShuColorName.Scope;
            int preset = XingShuColorName.Preset;
            bool bold = XingShuColorName.IsBold;
            bool italic = XingShuColorName.IsItalic;
            bool underline = XingShuColorName.IsUnderline;
            if (!force && scope == _lastScope && preset == _lastPreset
                && bold == _lastBold && italic == _lastItalic && underline == _lastUnderline)
            {
                return;
            }
            _lastScope = scope;
            _lastPreset = preset;
            _lastBold = bold;
            _lastItalic = italic;
            _lastUnderline = underline;

            XingShuGlassSkin.ApplySelectableButton(_scopeSelfBtn, scope == 0);
            XingShuGlassSkin.ApplySelectableButton(_scopeAllBtn, scope == 1);
            for (int i = 0; i < _flowPresetBtns.Count; i++)
            {
                XingShuGlassSkin.ApplySelectableButton(_flowPresetBtns[i], i == preset);
            }
            XingShuGlassSkin.ApplySelectableButton(_flowBoldBtn, bold);
            XingShuGlassSkin.ApplySelectableButton(_flowItalicBtn, italic);
            XingShuGlassSkin.ApplySelectableButton(_flowUnderlineBtn, underline);
        }

        private void RefreshCustomVisuals(bool force = false)
        {
            int ver = ColorNameProfileStore.Version;
            if (!force && ver == _lastProfileVersion) return;
            _lastProfileVersion = ver;

            ColorNameProfile p = ColorNameProfileStore.Current ?? new ColorNameProfile();
            bool hasSolid = !string.IsNullOrEmpty(p.SolidColor);
            bool hasGrad = !string.IsNullOrEmpty(p.GradStart) && !string.IsNullOrEmpty(p.GradEnd);

            // Highlight selected swatch button frame without touching child SwatchLabel color!
            if (_solidSwatchBtns.Count > 0)
            {
                ApplySwatchSelectionFrame(_solidSwatchBtns[0], !hasSolid && !hasGrad);
                for (int i = 0; i < ColorNamePalettes.SolidColors.Length && i + 1 < _solidSwatchBtns.Count; i++)
                {
                    bool sel = hasSolid && string.Equals(p.SolidColor, ColorNamePalettes.SolidColors[i].Hex, StringComparison.OrdinalIgnoreCase);
                    ApplySwatchSelectionFrame(_solidSwatchBtns[i + 1], sel);
                }
            }

            if (_gradSwatchBtns.Count > 0)
            {
                ApplySwatchSelectionFrame(_gradSwatchBtns[0], !hasSolid && !hasGrad);
                for (int i = 0; i < ColorNamePalettes.Gradients.Length && i + 1 < _gradSwatchBtns.Count; i++)
                {
                    var g = ColorNamePalettes.Gradients[i];
                    bool sel = hasGrad
                        && string.Equals(p.GradStart, g.StartHex, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(p.GradEnd, g.EndHex, StringComparison.OrdinalIgnoreCase);
                    ApplySwatchSelectionFrame(_gradSwatchBtns[i + 1], sel);
                }
            }

            if (_paletteSelectedHint != null)
            {
                if (hasGrad)
                {
                    string gName = ColorNamePalettes.FindGradientName(p.GradStart, p.GradEnd);
                    _paletteSelectedHint.text = $"当前色彩：{gName}渐变 ({p.GradStart} → {p.GradEnd})  ·  点击色块即时应用";
                }
                else if (hasSolid)
                {
                    string cName = ColorNamePalettes.FindSolidName(p.SolidColor);
                    _paletteSelectedHint.text = $"当前色彩：{cName} ({p.SolidColor})  ·  点击色块即时应用";
                }
                else
                {
                    _paletteSelectedHint.text = "当前色彩：原色（未染色）  ·  点击下方任意纯色或渐变即时生效";
                }
            }

            for (int i = 0; i < ColorNamePalettes.AtomicEffects.Length && i < _effectBtns.Count; i++)
            {
                bool active = ColorNameRenderer.HasEffect(p.Effects, ColorNamePalettes.AtomicEffects[i].Key);
                XingShuGlassSkin.ApplySelectableButton(_effectBtns[i], active);
            }

            for (int i = 0; i < ColorNamePalettes.FontSizes.Length && i < _sizeBtns.Count; i++)
            {
                XingShuGlassSkin.ApplySelectableButton(_sizeBtns[i], p.FontSize == ColorNamePalettes.FontSizes[i]);
            }

            for (int i = 0; i < ColorNamePalettes.GradientDirectionLabels.Length && i < _gradDirBtns.Count; i++)
            {
                XingShuGlassSkin.ApplySelectableButton(_gradDirBtns[i], p.GradDirection == i);
            }

            for (int i = 0; i < ColorNamePalettes.PatternLabels.Length && i < _patternBtns.Count; i++)
            {
                XingShuGlassSkin.ApplySelectableButton(_patternBtns[i], p.Pattern == i);
            }

            if (_gradDirHintText != null) _gradDirHintText.text = ColorNamePalettes.GradientDirectionHint(p.GradDirection);
            if (_patternHintText != null) _patternHintText.text = ColorNamePalettes.PatternHint(p.Pattern);

            RefreshPreviewAndStatus();
        }

        private static void ApplySwatchSelectionFrame(Button btn, bool selected)
        {
            if (btn == null) return;
            // Pass null for Text so SwatchLabel keeps its high-contrast dark/white color!
            XingShuGlassSkin.ApplySelectableButton(btn.GetComponent<Image>(), null, selected);
        }

        private void RefreshPreviewAndStatus()
        {
            long uid = ColorNameProfileStore.ActiveUid;
            string plainNick = ColorNameProfileStore.ActivePlainNick;
            string sampleBase = !string.IsNullOrEmpty(plainNick) ? plainNick : "星枢玩家";
            int mode = XingShuColorName.Mode;
            bool enabled = XingShuColorName.IsEnabled;
            ColorNameProfile p = ColorNameProfileStore.Current ?? new ColorNameProfile();

            if (_previewText != null)
            {
                if (!enabled)
                {
                    _previewText.text = "<color=#9AA8C0>" + sampleBase + " (已关闭)</color>";
                }
                else if (mode == 0)
                {
                    string flowText = !string.IsNullOrWhiteSpace(p.CustomText)
                        ? ColorNameRenderer.StripSegmentMarks(ColorNamePolicy.StripRichTags(p.CustomText))
                        : sampleBase;
                    if (string.IsNullOrEmpty(flowText)) flowText = sampleBase;
                    _previewText.text = ColorNameRenderer.FormatFlowPreviewForUnityRichText(
                        flowText,
                        XingShuColorName.Preset,
                        XingShuColorName.CurrentPhase01,
                        XingShuColorName.IsBold,
                        XingShuColorName.IsItalic);
                }
                else
                {
                    ColorNameRenderer.ComposeUbb(p, sampleBase, out string previewUbb, out _);
                    string rich = ColorNameRenderer.FormatPreviewForUnityRichText(previewUbb, 24);
                    _previewText.text = string.IsNullOrEmpty(rich) ? sampleBase : rich;
                }
            }

            if (_statusText != null)
            {
                string acctPart = uid > 0L
                    ? $"当前账号 UID: {uid} ({plainNick})"
                    : "未登录游戏账号（离线预览）";
                string modePart = mode == 0 ? "动态流光" : "自定义炫彩";
                ColorNameRenderer.ComposeUbb(p, sampleBase, out string compiledFull, out _);
                int charLen = compiledFull != null ? compiledFull.Length : 0;
                string fxNote = mode == 1 && !string.IsNullOrEmpty(p.Effects) ? $"  ·  特效: {p.Effects}" : string.Empty;
                _statusText.text = $"{acctPart}  ·  模式: {modePart}  ·  字符长度 {charLen}/{ColorNameRenderer.MaxLocalChars}{fxNote}";
            }
        }

        internal void UpdateSync()
        {
            bool enabled = XingShuColorName.IsEnabled;
            bool profileEntry = XingShuColorName.ProfileEntryEnabled;
            float colorSpd = XingShuColorName.FlowSpeed;

            _suppressCallbacks = true;
            if (_masterToggle != null && _masterToggle.isOn != enabled)
            {
                _masterToggle.isOn = enabled;
            }
            if (_profileEntryToggle != null && _profileEntryToggle.isOn != profileEntry)
            {
                _profileEntryToggle.isOn = profileEntry;
            }
            if (_flowSpeedSlider != null && Mathf.Abs(_flowSpeedSlider.value - colorSpd) > 0.05f)
            {
                _flowSpeedSlider.value = colorSpd;
            }
            _suppressCallbacks = false;

            if (_flowSpeedValueText != null) _flowSpeedValueText.text = $"{colorSpd:F1}x";

            SyncAliasInputFromStore();
            UpdateDesktopGridCellSizes();

            bool stateChanged = enabled != _lastEnabled
                || profileEntry != _lastProfileEntry
                || XingShuColorName.Mode != _lastMode
                || ColorNameProfileStore.Version != _lastProfileVersion;
            int skinRev = XingShuGlassSkin.PaletteRevision;
            bool skinChanged = skinRev != _lastSkinRevision;
            if (skinChanged) _lastSkinRevision = skinRev;

            _lastEnabled = enabled;
            _lastProfileEntry = profileEntry;

            ApplyModeVisibility(force: skinChanged);
            RefreshFlowVisuals(force: skinChanged);
            RefreshCustomVisuals(force: skinChanged);

            if (stateChanged)
            {
                RefreshPreviewAndStatus();
            }
            else if (enabled && XingShuColorName.Mode == 0 && Time.unscaledTime >= _nextFlowPreviewAt)
            {
                // Animate the Mode 0 shimmer preview box smoothly at ~15 FPS while page is open.
                _nextFlowPreviewAt = Time.unscaledTime + 0.066f;
                RefreshPreviewAndStatus();
            }
        }
    }
}
