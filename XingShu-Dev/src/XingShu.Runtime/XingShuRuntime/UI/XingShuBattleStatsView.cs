using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// The page for the statistics of a match (对局统计, Tab 7, <c>battle-stats</c>): how they look, which numbers there
    /// are, and the numbers of the last match. Shops and chips have pages and modules of their own.
    /// </summary>
    internal sealed class XingShuBattleStatsView
    {
        // Every row says on the left what it is about. The rest of it starts here.
        private const float Edge = 20f, Column = 128f;
        private const float StyleWidth = 200f, StyleHeight = 76f, StyleGap = 12f, StylesWidth = 3f * StyleWidth + 2f * StyleGap;
        private const float RowHeight = 40f, NoteHeight = 22f, ValueWidth = 72f;
        private const float LeastBackground = .25f, LeastText = .55f;

        // In the order of StatsBoardStyle.
        private static readonly string[] StyleNames = { "领奖台", "赛跑", "左栏拉开" };
        private static readonly string[] StyleNotes =
        {
            "四人按当前项目的高低站在领奖台上。点击左右箭头切换项目，点击人物展开全部数据。",
            "四人按当前项目的高低排在跑道上。点击右端切换项目，点击跑道后每个项目各显示一条跑道。",
            "平时只在画面右侧多一个按钮。点击后，数据从左侧四人信息栏旁边拉出。"
        };

        private static string BackgroundKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidBackground : XingShuConfigKeys.StatsWidgetPcBackground;
        private static string TextKey => XingShuMobileUIHelper.IsMobile ? XingShuConfigKeys.StatsWidgetAndroidText : XingShuConfigKeys.StatsWidgetPcText;

        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private readonly XingShuMatchPlayerCard[] _players = new XingShuMatchPlayerCard[4];
        private readonly LayoutElement[] _playerLayouts = new LayoutElement[4];
        private readonly Button[] _styleButtons = new Button[StyleNames.Length];
        private XingShuStatsMetricsPanel _metrics;
        private Text _status, _styleNote, _keyNote, _sizeText, _alphaText, _posXText, _posYText, _backgroundText, _lettersText;
        private Toggle _shownToggle, _lockedToggle, _reportToggle, _keepFightToggle, _observeToggle;
        private Slider _sizeSlider, _alphaSlider, _posXSlider, _posYSlider, _backgroundSlider, _lettersSlider;
        private bool _syncing;
        private float _next;

        internal GameObject Root => _root;

        internal XingShuBattleStatsView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_BattleStats", parent.gameObject);
            _peek = _root.AddComponent<XingShuHandPanelPeek>();
            _peek.InSight = () => BattleStatsOverlay.IsBoardInSight;
            XingShuViewCardHelper.CreatePageScroll(_root, "MatchDetails", out GameObject content);
            BuildHeader(content);
            BuildLook(content);
            BuildNumbers(content);
            BuildPlayers(content);
            BuildSource(content);
            if (LauncherModules.CanLoad("MatchShopPanel") || LauncherModules.CanLoad("MatchChipPanel")) BuildWindows(content);
            Sync();
        }

        private void BuildHeader(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "MatchHeaderCard", 92f, featureHeader: true);
            Text title = XingShuUIFactory.CreateText(card, "Title", "对局统计", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(22f, -14f), new Vector2(360f, 28f));
            _status = XingShuUIFactory.CreateText(card, "LiveStatus", "等待有效对局", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_status.rectTransform, 46f, 24f, 36f);
            _shownToggle = XingShuUIFactory.CreateToggle(card, "Shown", "在对局中显示", BattleStatsOverlay.AutoShowPreference,
                Change<bool>(value => BattleStatsOverlay.AutoShowPreference = value));
            XingShuViewCardHelper.PlaceTopRight(_shownToggle.GetComponent<RectTransform>(), new Vector2(-18f, -14f), new Vector2(166f, 32f));
        }

        private void BuildLook(GameObject content)
        {
            const float styles = 126f, note = styles + StyleHeight + 4f, sliders = note + NoteHeight + 8f, end = sliders + 4f * RowHeight;
            GameObject card = AddCard(content, "StatsLookCard", "对局中的样子", end + NoteHeight + 12f);
            Action restyled = null, sized = null, faded = null, movedX = null, movedY = null, broughtHome = null;

            _lockedToggle = XingShuUIFactory.CreateToggle(card, "LockedToggle", "锁定位置", StatsBoardSettings.Locked,
                Change<bool>(value => StatsBoardSettings.Locked = value));
            XingShuViewCardHelper.PlaceTopLeft(_lockedToggle.GetComponent<RectTransform>(), new Vector2(Edge, -46f), new Vector2(150f, 32f));
            _reportToggle = XingShuUIFactory.CreateToggle(card, "ReportToggle", "结算时提供本局战报", StatsBoardSettings.Report,
                Change<bool>(value => StatsBoardSettings.Report = value));
            XingShuViewCardHelper.PlaceTopLeft(_reportToggle.GetComponent<RectTransform>(), new Vector2(184f, -46f), new Vector2(230f, 32f));
            Button homeBtn = XingShuViewCardHelper.CreateActionButton(card, "HomeBtn", "恢复大小和位置", () =>
            {
                StatsBoardSettings.BringHome();
                Sync();
                broughtHome?.Invoke();
            }, 132f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(homeBtn.GetComponent<RectTransform>(), new Vector2(428f, -47f), new Vector2(132f, 30f));
            broughtHome = _peek.After(homeBtn);

            _keepFightToggle = XingShuUIFactory.CreateToggle(card, "KeepFightToggle", "队友/本人进战时保持显示", StatsBoardSettings.KeepDuringFight,
                Change<bool>(value => StatsBoardSettings.KeepDuringFight = value));
            XingShuViewCardHelper.PlaceTopLeft(_keepFightToggle.GetComponent<RectTransform>(), new Vector2(Edge, -82f), new Vector2(280f, 32f));

            AddLabel(card, "StyleLabel", "样式", styles, StyleHeight);
            for (int i = 0; i < _styleButtons.Length; i++)
            {
                var style = (StatsBoardStyle)i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "Style_" + i, StyleNames[i], () =>
                {
                    StatsBoardSettings.Style = style;
                    Sync();
                    restyled?.Invoke();
                }, StyleWidth, StyleHeight, 15);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(Column + (StyleWidth + StyleGap) * i, -styles), new Vector2(StyleWidth, StyleHeight));
                AddSketch(btn, style);
                _styleButtons[i] = btn;
            }
            restyled = _peek.After(_styleButtons);
            _styleNote = AddNote(card, "StyleNote", "", Column, note, NoteHeight);

            XingShuViewCardHelper.AddPercentSliderRow(card, "Size", "大小", sliders, StatsBoardSettings.LeastSize, StatsBoardSettings.MostSize, StatsBoardSettings.Size,
                value =>
                {
                    StatsBoardSettings.Size = Mathf.Round(value * 20f) / 20f;
                    Sync();
                    sized?.Invoke();
                }, () => _syncing, out _sizeSlider, out _sizeText);
            sized = PlaceSlider(_sizeSlider, _sizeText, sliders);
            XingShuViewCardHelper.AddPercentSliderRow(card, "Alpha", "不透明度", sliders + RowHeight, StatsBoardSettings.LeastAlpha, 1f, StatsBoardSettings.Alpha,
                value =>
                {
                    StatsBoardSettings.Alpha = value;
                    Sync();
                    faded?.Invoke();
                }, () => _syncing, out _alphaSlider, out _alphaText);
            faded = PlaceSlider(_alphaSlider, _alphaText, sliders + RowHeight);
            XingShuViewCardHelper.AddSliderRow(card, "PosX", "水平位置", sliders + 2f * RowHeight,
                StatsBoardSettings.LeastX, StatsBoardSettings.MostX, Mathf.Clamp(StatsBoardSettings.X, StatsBoardSettings.LeastX, StatsBoardSettings.MostX),
                Units(StatsBoardSettings.X),
                value =>
                {
                    StatsBoardSettings.SetX(Mathf.Round(value));
                    Sync();
                    movedX?.Invoke();
                }, () => _syncing, out _posXSlider, out _posXText);
            movedX = PlaceSlider(_posXSlider, _posXText, sliders + 2f * RowHeight);
            XingShuViewCardHelper.AddSliderRow(card, "PosY", "垂直位置", sliders + 3f * RowHeight,
                StatsBoardSettings.LeastY, StatsBoardSettings.MostY, Mathf.Clamp(StatsBoardSettings.Y, StatsBoardSettings.LeastY, StatsBoardSettings.MostY),
                Units(StatsBoardSettings.Y),
                value =>
                {
                    StatsBoardSettings.SetY(Mathf.Round(value));
                    Sync();
                    movedY?.Invoke();
                }, () => _syncing, out _posYSlider, out _posYText);
            movedY = PlaceSlider(_posYSlider, _posYText, sliders + 3f * RowHeight);
            _keyNote = AddNote(card, "KeyNote", "", Edge, end, NoteHeight);
        }

        private void BuildNumbers(GameObject content)
        {
            GameObject card = AddCard(content, "StatsNumbersCard", "数据", 248f);
            _observeToggle = XingShuUIFactory.CreateToggle(card, "ObserveToggle", "采集对局数据",
                XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault), Change<bool>(Observe));
            XingShuViewCardHelper.PlaceTopLeft(_observeToggle.GetComponent<RectTransform>(), new Vector2(Edge, -42f), new Vector2(166f, 32f));
            AddNote(card, "ObserveNote", "关闭后不再累计，本局已有的数据会清空。", 196f, 42f, 32f);
            _metrics = new XingShuStatsMetricsPanel(card, -82f, RefreshPlayers);
        }

        private void BuildPlayers(GameObject content)
        {
            float height = PlayerHeight(XingShuStatsMetricsPanel.ReadMask());
            for (int i = 0; i < 4; i++)
            {
                GameObject slot = XingShuUIFactory.CreateUIObject("PlayerSlot" + i, content);
                LayoutElement layout = slot.AddComponent<LayoutElement>();
                layout.minHeight = layout.preferredHeight = height;
                layout.flexibleHeight = 0f;
                _playerLayouts[i] = layout;
                _players[i] = new XingShuMatchPlayerCard(slot, false);
            }
        }

        private static void BuildSource(GameObject content)
        {
            GameObject card = AddCard(content, "RatingSourceCard", "数据说明", 44f + 4f * NoteHeight + 12f);
            AddNote(card, "RatingNote", "星枢评分 v3：取输出、辅助（含队友增益：徽章×美工刀/A药喂牌/鼓舞护盾/标记等）、综合三项最高分，再按死亡扣分，满分 10。", Edge, 44f, NoteHeight);
            AddNote(card, "DamageNote", "输出包含溢出的伤害；实际伤害按目标真实减少的生命累计并参与评分。", Edge, 44f + NoteHeight, NoteHeight);
            AddNote(card, "SettledNote", "收到服务器结算后，除实际伤害与局内队友增益外均以结算数据为准。", Edge, 44f + 2f * NoteHeight, NoteHeight);
            AddNote(card, "UnknownNote", "没有来源的数据显示为“—”，不会记作 0。", Edge, 44f + 3f * NoteHeight, NoteHeight);
        }

        // Both of those windows still take these two values from here.
        private void BuildWindows(GameObject content)
        {
            GameObject card = AddCard(content, "TrackerWindowsCard", "商店追踪和筹码追踪的窗口", 46f + 2f * RowHeight + 10f);
            Action bgPeek = null, lettersPeek = null;
            XingShuViewCardHelper.AddPercentSliderRow(card, "Background", "背景不透明度", 46f, LeastBackground, 1f, Background,
                value =>
                {
                    SetShared(BackgroundKey, value);
                    bgPeek?.Invoke();
                }, () => _syncing, out _backgroundSlider, out _backgroundText);
            bgPeek = PlaceSlider(_backgroundSlider, _backgroundText, 46f, XingShuHandPanelPeek.IsInBattleScene);
            XingShuViewCardHelper.AddPercentSliderRow(card, "Letters", "文字不透明度", 46f + RowHeight, LeastText, 1f, Letters,
                value =>
                {
                    SetShared(TextKey, value);
                    lettersPeek?.Invoke();
                }, () => _syncing, out _lettersSlider, out _lettersText);
            lettersPeek = PlaceSlider(_lettersSlider, _lettersText, 46f + RowHeight, XingShuHandPanelPeek.IsInBattleScene);
        }

        private static float Background => XingShuConfigService.GetFloat(BackgroundKey, XingShuConfigKeys.StatsWidgetBackgroundDefault);
        private static float Letters => XingShuConfigService.GetFloat(TextKey, XingShuConfigKeys.StatsWidgetTextAlphaDefault);

        private void SetShared(string key, float value)
        {
            XingShuConfigService.SetFloat(key, value);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
            Sync();
        }

        private static void Observe(bool value)
        {
            if (BattleStatsOverlay.Instance != null) BattleStatsOverlay.IsObserving = value;
            else
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.MatchObserveEnabled, value);
                XingShuConfigService.Save();
            }
        }

        private static string KeyNote()
        {
            const string where = "解锁后可在对局中拖动。每种样式的大小和位置分别保存。";
            if (XingShuMobileUIHelper.IsMobile || XingShuHotkeys.Get(XingShuShortcut.StatsBoardHold).Key == KeyCode.None) return where;
            return where + "按住 " + XingShuHotkeys.Display(XingShuShortcut.StatsBoardHold) + " 键展开，松开收起，可在“快捷键”页修改。";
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
        private static void AddSketch(Button btn, StatsBoardStyle style)
        {
            const float space = 14f, height = 60f, width = height * XingShuStatsBoardSketch.Width / XingShuStatsBoardSketch.Height;
            RectTransform rt = XingShuStatsBoardSketch.Create(btn.gameObject, style).rectTransform;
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
        private Action PlaceSlider(Slider slider, Text value, float top, Func<bool> condition = null)
        {
            var pair = (RectTransform)value.transform.parent;
            XingShuViewCardHelper.PlaceTopLeft(pair, new Vector2(Edge, -top), new Vector2(Column - Edge + StylesWidth + ValueWidth, RowHeight - 8f));
            XingShuViewCardHelper.PlaceTopLeft(slider.GetComponent<RectTransform>(), new Vector2(Column, -top - 3f), new Vector2(StylesWidth, 26f));
            Text name = pair.GetChild(0).GetComponent<Text>();
            name.fontSize = 13;
            name.fontStyle = FontStyle.Bold;
            name.color = XingShuUITheme.SecondaryText;
            // Where nothing is filled the end of the bar would stick out to the left of the track.
            slider.fillRect.parent.gameObject.AddComponent<RectMask2D>().padding = new Vector4(0f, -4f, -8f, -4f);
            return _peek.AfterWhen(condition, slider, pair);
        }

        private Action<T> Change<T>(Action<T> set)
        {
            return value =>
            {
                if (_syncing) return;
                set(value);
                Sync();
            };
        }

        private void Sync()
        {
            _syncing = true;
            try
            {
                Set(_shownToggle, BattleStatsOverlay.AutoShowPreference);
                Set(_lockedToggle, StatsBoardSettings.Locked);
                Set(_reportToggle, StatsBoardSettings.Report);
                Set(_keepFightToggle, StatsBoardSettings.KeepDuringFight);
                Set(_observeToggle, XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault));
                Set(_sizeSlider, _sizeText, StatsBoardSettings.Size);
                Set(_alphaSlider, _alphaText, StatsBoardSettings.Alpha);
                SetUnits(_posXSlider, _posXText, StatsBoardSettings.X, StatsBoardSettings.LeastX, StatsBoardSettings.MostX);
                SetUnits(_posYSlider, _posYText, StatsBoardSettings.Y, StatsBoardSettings.LeastY, StatsBoardSettings.MostY);
                Set(_backgroundSlider, _backgroundText, Background);
                Set(_lettersSlider, _lettersText, Letters);
                _metrics.SyncFromConfig();
            }
            finally
            {
                _syncing = false;
            }
            int style = (int)StatsBoardSettings.Style;
            for (int i = 0; i < _styleButtons.Length; i++) XingShuHandOrganizerView.StylePresetButton(_styleButtons[i], i == style);
            _styleNote.text = StyleNotes[style];
            _keyNote.text = KeyNote();
        }

        private static void Set(Toggle toggle, bool value)
        {
            if (toggle != null && toggle.isOn != value) toggle.isOn = value;
        }

        private static void Set(Slider slider, Text text, float value)
        {
            if (slider == null) return;
            if (Mathf.Abs(slider.value - value) > .004f) slider.value = value;
            text.text = Mathf.RoundToInt(value * 100f) + "%";
        }

        private static void SetUnits(Slider slider, Text text, float value, float min, float max)
        {
            if (slider == null) return;
            float clamped = Mathf.Clamp(value, min, max);
            if (Mathf.Abs(slider.value - clamped) > .5f) slider.value = clamped;
            text.text = Units(value);
        }

        private static string Units(float value)
        {
            int whole = Mathf.RoundToInt(value);
            return (whole > 0 ? "+" : "") + whole;
        }

        private static float PlayerHeight(int mask) => XingShuMatchPlayerCard.PreferredHeight(false, XingShuMobileUIHelper.IsMobile, mask);

        private void RefreshPlayers()
        {
            var frame = BattleStatsOverlay.GetCurrentFrame();
            _status.text = frame == null ? "等待有效对局" : frame.Status + " · " + frame.Footer;
            int mask = XingShuStatsMetricsPanel.ReadMask();
            float height = PlayerHeight(mask);
            for (int i = 0; i < 4; i++)
            {
                if (_playerLayouts[i] == null) continue;
                _playerLayouts[i].minHeight = _playerLayouts[i].preferredHeight = height;
                _players[i].Refresh(frame?.Players[i], i, mask);
            }
        }

        internal void UpdateSync()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .25f;
            Sync();
            RefreshPlayers();
        }
    }
}
