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
        // Every row says on the left what it is about. The rest of it starts here.
        private const float Edge = 20f, Column = 128f;
        private const float StyleWidth = 200f, StyleHeight = 76f, StyleGap = 12f, StylesWidth = 3f * StyleWidth + 2f * StyleGap;
        private const float RowHeight = 40f, NoteHeight = 22f, ValueWidth = 72f;

        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;

        private Text _statusText;
        private Text _moreNote;
        private Text _dragNote;
        private Toggle _enabledToggle;
        private Toggle _mergeToggle;
        private Toggle _sortToggle;
        private Toggle _showPanelToggle;
        private Toggle _lockedToggle;

        // In the order of HandPanelStyle.
        private static readonly string[] StyleNames = { "书签", "横条", "浮标" };
        private readonly Button[] _styleButtons = new Button[StyleNames.Length];

        private Slider _sizeSlider;
        private Text _sizeText;
        private Slider _sideSlider;
        private Text _sideText;
        private Slider _liftSlider;
        private Text _liftText;

        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuHandOrganizerView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_HandOrganizer", parent.gameObject);
            _peek = _root.AddComponent<XingShuHandPanelPeek>();
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "HandOrganizerScrollView", out GameObject content);

            BuildHeaderCard(content);
            BuildPanelCard(content);
            BuildCardsCard(content);
            BuildUsageCard(content);
        }

        private void BuildHeaderCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "HandOrgHeaderCard", 104f, featureHeader: true);

            Text title = XingShuUIFactory.CreateText(card, "Title", "手牌整理", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(22f, -14f), new Vector2(360f, 28f));

            _statusText = XingShuUIFactory.CreateText(card, "LiveStatus", HandCardOrganizerRuntime.GetLiveStatusSummary(), 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 46f, 24f, 44f);

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "EnableHandOrganizer", "启用整理", HandCardOrganizerRuntime.IsEnabled,
                Change<bool>(HandCardOrganizerRuntime.SetEnabled));
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -14f), new Vector2(138f, 32f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetHandOrgBtn", "恢复全部默认", () =>
            {
                HandCardOrganizerRuntime.ResetDefaults();
                UpdateSync();
            }, 116f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -66f), new Vector2(116f, 30f));
        }

        private void BuildPanelCard(GameObject content)
        {
            float row = 90f + StyleHeight + 14f;
            GameObject card = AddCard(content, "HandOrgPanelCard", "手牌上方的面板", row + 3f * RowHeight + 8f);
            Action shown = null, broughtHome = null, restyled = null, sized = null, moved = null, lifted = null;

            _showPanelToggle = XingShuUIFactory.CreateToggle(card, "ShowToggle", "显示面板", HandCardOrganizerRuntime.ShowPanel,
                Change<bool>(value =>
                {
                    HandCardOrganizerRuntime.SetShowPanel(value);
                    shown?.Invoke();
                }));
            shown = _peek.After(_showPanelToggle);
            XingShuViewCardHelper.PlaceTopLeft(_showPanelToggle.GetComponent<RectTransform>(), new Vector2(Edge, -46f), new Vector2(198f, 32f));

            _lockedToggle = XingShuUIFactory.CreateToggle(card, "LockedToggle", "锁定面板位置", HandCardOrganizerRuntime.PanelLocked,
                Change<bool>(HandCardOrganizerRuntime.SetPanelLocked));
            XingShuViewCardHelper.PlaceTopLeft(_lockedToggle.GetComponent<RectTransform>(), new Vector2(228f, -46f), new Vector2(186f, 32f));

            Button homeBtn = XingShuViewCardHelper.CreateActionButton(card, "PanelHomeBtn", "面板回到原位", () =>
            {
                HandCardOrganizerRuntime.SetPanelPlace(0f, 0f);
                UpdateSync();
                broughtHome?.Invoke();
            }, 116f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(homeBtn.GetComponent<RectTransform>(), new Vector2(424f, -47f), new Vector2(116f, 30f));
            broughtHome = _peek.After(homeBtn);

            AddLabel(card, "StyleLabel", "样式", 90f, StyleHeight);
            for (int i = 0; i < _styleButtons.Length; i++)
            {
                HandPanelStyle captured = (HandPanelStyle)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "PanelStyle_" + i, StyleNames[i], () =>
                {
                    HandCardOrganizerRuntime.SetPanelStyle(captured);
                    UpdateSync();
                    restyled?.Invoke();
                }, StyleWidth, StyleHeight, 15);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(Column + (StyleWidth + StyleGap) * i, -90f), new Vector2(StyleWidth, StyleHeight));
                AddSketch(btn, captured);
                _styleButtons[i] = btn;
            }
            restyled = _peek.After(_styleButtons);

            XingShuViewCardHelper.AddPercentSliderRow(card, "Size", "大小", row,
                XingShuConfigKeys.HandOrganizerPanelSizeMin, XingShuConfigKeys.HandOrganizerPanelSizeMax,
                HandCardOrganizerRuntime.PanelSize,
                v =>
                {
                    HandCardOrganizerRuntime.SetPanelSize(v);
                    UpdateSync();
                    sized?.Invoke();
                },
                () => _suppressCallbacks,
                out _sizeSlider, out _sizeText);
            sized = PlaceSlider(_sizeSlider, _sizeText, row);

            XingShuViewCardHelper.AddSliderRow(card, "Side", "左右移动", row + RowHeight,
                -XingShuConfigKeys.HandOrganizerPanelSideMax, XingShuConfigKeys.HandOrganizerPanelSideMax,
                HandCardOrganizerRuntime.PanelSide, string.Empty,
                v =>
                {
                    HandCardOrganizerRuntime.SetPanelPlace(v, HandCardOrganizerRuntime.PanelLift);
                    UpdateSync();
                    moved?.Invoke();
                },
                () => _suppressCallbacks,
                out _sideSlider, out _sideText);
            moved = PlaceSlider(_sideSlider, _sideText, row + RowHeight);

            XingShuViewCardHelper.AddSliderRow(card, "Lift", "向上移动", row + 2f * RowHeight,
                0f, XingShuConfigKeys.HandOrganizerPanelLiftMax,
                HandCardOrganizerRuntime.PanelLift, string.Empty,
                v =>
                {
                    HandCardOrganizerRuntime.SetPanelPlace(HandCardOrganizerRuntime.PanelSide, v);
                    UpdateSync();
                    lifted?.Invoke();
                },
                () => _suppressCallbacks,
                out _liftSlider, out _liftText);
            lifted = PlaceSlider(_liftSlider, _liftText, row + 2f * RowHeight);
        }

        private void BuildCardsCard(GameObject content)
        {
            GameObject card = AddCard(content, "HandOrgBehaviorCard", "手牌的摆放", 180f);

            _mergeToggle = XingShuUIFactory.CreateToggle(card, "MergeToggle", "合并相同的牌", HandCardOrganizerRuntime.Merge,
                Change<bool>(HandCardOrganizerRuntime.SetMerge));
            XingShuViewCardHelper.PlaceTopLeft(_mergeToggle.GetComponent<RectTransform>(), new Vector2(Edge, -46f), new Vector2(198f, 32f));
            AddNote(card, "MergeNote", "相同的牌叠成一摞，并标出张数。费用不同的牌不会合并，临时牌不与普通牌合并。", 228f, 46f, 32f);

            _sortToggle = XingShuUIFactory.CreateToggle(card, "SortToggle", "按类型排列", HandCardOrganizerRuntime.Sort == HandCardSortMode.Category,
                Change<bool>(val => HandCardOrganizerRuntime.SetSort(val ? HandCardSortMode.Category : HandCardSortMode.Original)));
            XingShuViewCardHelper.PlaceTopLeft(_sortToggle.GetComponent<RectTransform>(), new Vector2(Edge, -84f), new Vector2(198f, 32f));
            AddNote(card, "SortNote", "从左到右依次为攻击、防御、效果，同类中费用低的在前。反制、建筑、诅咒等不能在战斗中使用的牌归入效果。", 228f, 84f, 32f);

            AddNote(card, "SameNote", "这两项与面板上的是同一设置，只影响显示，不改变手牌的实际顺序。", Edge, 124f, NoteHeight);
            Text credit = AddNote(card, "CreditNote",
                "灵感来源与致谢：原作者 一路走来 (Glyceryl6) · github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git", Edge, 146f, NoteHeight);
            credit.color = XingShuUITheme.MutedText;
        }

        private void BuildUsageCard(GameObject content)
        {
            GameObject card = AddCard(content, "HandOrgUsageCard", "面板的用法", 44f + 3f * NoteHeight + 12f);

            AddLabel(card, "KindLabel", "点击攻、守、效", 44f, NoteHeight);
            AddNote(card, "KindNote", "只显示这一类手牌，再次点击恢复全部。若新摸的牌或轮到自己时可出的牌被隐藏，或这一类用完，会自动恢复全部。", Column, 44f, NoteHeight);
            AddLabel(card, "MoreLabel", "点击三个点", 44f + NoteHeight, NoteHeight);
            _moreNote = AddNote(card, "MoreNote", GetMoreNote(), Column, 44f + NoteHeight, NoteHeight);
            AddLabel(card, "CountLabel", "按住张数", 44f + 2f * NoteHeight, NoteHeight);
            _dragNote = AddNote(card, "CountNote", GetDragNote(), Column, 44f + 2f * NoteHeight, NoteHeight);
        }

        private static string GetDragNote() => HandCardOrganizerRuntime.PanelLocked
            ? "面板位置已锁定，关闭“锁定面板位置”后可以拖动。"
            : "可以拖动面板，放到原位附近会自动对齐。";

        private static string GetMoreNote()
        {
            const string opens = "展开第二排，可以合并、排列手牌或打开本页，";
            if (XingShuMobileUIHelper.IsMobile) return opens + "数秒内没有操作会自动收起。";
            bool hasKey = XingShuHotkeys.Get(XingShuShortcut.HandOrganizerToggle).Key != KeyCode.None;
            return opens + "鼠标移开后自动收起。"
                + (hasKey ? "快捷键：" + XingShuHotkeys.Display(XingShuShortcut.HandOrganizerToggle) + "，可在“快捷键”页修改。" : "");
        }

        private static GameObject AddCard(GameObject content, string name, string title, float height)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, name, height);
            Text heading = XingShuUIFactory.CreateText(card, "Heading", title, 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(heading.rectTransform, new Vector2(Edge, -12f), new Vector2(360f, 26f));
            return card;
        }

        private static void AddLabel(GameObject card, string name, string text, float top, float height)
        {
            Text label = XingShuUIFactory.CreateText(card, name, text, 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(label.rectTransform, new Vector2(Edge, -top), new Vector2(Column - Edge - 4f, height));
        }

        // One line, up to the right end of the card. The glass skin goes by the names: a "Hint" turns green, a "Panel" gets a frame.
        private static Text AddNote(GameObject card, string name, string text, float left, float top, float height)
        {
            Text note = XingShuUIFactory.CreateText(card, name, text, 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform rt = note.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(-left - Edge, height);
            return note;
        }

        // The name moves to the right of the drawing. On a phone the page puts it into the middle again.
        private static void AddSketch(Button btn, HandPanelStyle style)
        {
            const float space = 14f, height = 60f, width = height * XingShuHandPanelSketch.Width / XingShuHandPanelSketch.Height;
            RectTransform rt = XingShuHandPanelSketch.Create(btn.gameObject, style).rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(space, 0f);
            // The buttons of a phone are less high.
            rt.sizeDelta = new Vector2(width, XingShuMobileUIHelper.IsMobile ? -4f : height - StyleHeight);

            Text name = btn.GetComponentInChildren<Text>();
            name.alignment = TextAnchor.MiddleLeft;
            name.rectTransform.offsetMin = new Vector2(space + width + space, 0f);
        }

        // Name, slider and value in one row. On a phone the name and the value stand above the slider: they come first here.
        // Gives what is to be done each time it has been moved.
        private Action PlaceSlider(Slider slider, Text value, float top)
        {
            var pair = (RectTransform)value.transform.parent;
            XingShuViewCardHelper.PlaceTopLeft(pair, new Vector2(Edge, -top), new Vector2(Column - Edge + StylesWidth + ValueWidth, RowHeight - 8f));
            XingShuViewCardHelper.PlaceTopLeft(slider.GetComponent<RectTransform>(), new Vector2(Column, -top - 3f), new Vector2(StylesWidth, 26f));
            Text name = pair.GetChild(0).GetComponent<Text>();
            name.fontSize = 13;
            name.fontStyle = FontStyle.Bold;
            name.color = XingShuUITheme.SecondaryText;
            // The largest letters of a phone need this much for "-420 px". Otherwise it takes two lines.
            value.GetComponent<LayoutElement>().preferredWidth = 150f;
            // Where nothing is filled the end of the bar would stick out to the left of the track.
            slider.fillRect.parent.gameObject.AddComponent<RectMask2D>().padding = new Vector4(0f, -4f, -8f, -4f);
            return _peek.After(slider, pair);
        }

        private Action<T> Change<T>(Action<T> set)
        {
            return value =>
            {
                if (_suppressCallbacks) return;
                set(value);
                UpdateSync();
            };
        }

        internal void UpdateSync()
        {
            if (_statusText != null)
            {
                _statusText.text = HandCardOrganizerRuntime.GetLiveStatusSummary();
            }
            if (_moreNote != null)
            {
                _moreNote.text = GetMoreNote();
            }
            if (_dragNote != null)
            {
                _dragNote.text = GetDragNote();
            }

            _suppressCallbacks = true;
            try
            {
                SyncToggle(_enabledToggle, HandCardOrganizerRuntime.IsEnabled);
                SyncToggle(_mergeToggle, HandCardOrganizerRuntime.Merge);
                SyncToggle(_sortToggle, HandCardOrganizerRuntime.Sort == HandCardSortMode.Category);
                SyncToggle(_showPanelToggle, HandCardOrganizerRuntime.ShowPanel);
                SyncToggle(_lockedToggle, HandCardOrganizerRuntime.PanelLocked);

                SyncSlider(_sizeSlider, HandCardOrganizerRuntime.PanelSize, 0.005f);
                SyncSlider(_sideSlider, HandCardOrganizerRuntime.PanelSide, 0.5f);
                SyncSlider(_liftSlider, HandCardOrganizerRuntime.PanelLift, 0.5f);
            }
            finally
            {
                _suppressCallbacks = false;
            }

            if (_sizeText != null) _sizeText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.PanelSize * 100f)}%";
            if (_sideText != null) _sideText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.PanelSide)} px";
            if (_liftText != null) _liftText.text = $"{Mathf.RoundToInt(HandCardOrganizerRuntime.PanelLift)} px";

            int style = (int)HandCardOrganizerRuntime.PanelStyle;
            for (int i = 0; i < _styleButtons.Length; i++)
            {
                StylePresetButton(_styleButtons[i], i == style);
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

        internal static void StylePresetButton(Button btn, bool selected)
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
                    // The selected button of the game is a small pill. Drawn this large it loses its shape.
                    // Asked for with a border, even the usual one, GetSprite gives out our own picture instead.
                    Sprite sp = selected
                        ? XingShuUIAssetService.GetSprite("button_selected.png", new Vector4(16f, 16f, 16f, 16f))
                        : XingShuUIAssetService.GetSprite("button_secondary.png");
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
