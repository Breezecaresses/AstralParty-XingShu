using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    // A long list on a page to tick things in: a search, filters, and eight lines at a time.
    internal sealed class XingShuTickList
    {
        internal struct Line
        {
            internal int Id;
            internal string Name;
            // Put together for the lines in sight only.
            internal Func<string> Note;
            internal bool On;
        }

        private const int Lines = 8;
        private const float Step = 28f, FiltersAt = 36f, LinesAt = FiltersAt + 32f, PagesAt = LinesAt + Lines * Step;

        // Down to the end of a card.
        internal const float Height = PagesAt + 34f;

        private readonly Func<string, int, List<Line>> _read;
        private readonly Button[] _filters;
        private readonly Toggle[] _ticks = new Toggle[Lines];
        private readonly Text[] _names = new Text[Lines], _notes = new Text[Lines];
        private readonly Text _pages;
        private List<Line> _found = new List<Line>();
        private string _search = "";
        private int _filter, _page, _palette;
        private bool _quiet;

        // Nothing at all, although nobody has asked for something special.
        internal bool Empty => _found.Count == 0 && _filter == 0 && _search.Length == 0;

        // read: all lines for a search and a filter. set: somebody has ticked a line.
        internal XingShuTickList(GameObject card, string id, string hint, string[] filters, float top,
            Func<string, int, List<Line>> read, Action<int, bool> set)
        {
            _read = read;
            InputField search = XingShuUIFactory.CreateInputField(card, id + "Search", hint, "", id + "Search",
                text => { _search = text?.Trim() ?? ""; Refresh(true); }, null, 12);
            XingShuViewCardHelper.PlaceStretchTop(search.GetComponent<RectTransform>(), top, 30f, 40f);

            _filters = new Button[filters.Length];
            float x = 20f;
            for (int i = 0; i < filters.Length; i++)
            {
                int filter = i;
                float width = Mathf.Max(60f, filters[i].Length * 12f + 28f);
                _filters[i] = XingShuViewCardHelper.CreateActionButton(card, id + "Filter_" + i, filters[i],
                    () => { _filter = filter; Refresh(true); }, width, 26f, 11);
                XingShuViewCardHelper.PlaceTopLeft(_filters[i].GetComponent<RectTransform>(), new Vector2(x, -(top + FiltersAt)), new Vector2(width, 26f));
                x += width + 4f;
            }

            bool phone = XingShuMobileUIHelper.IsMobile;
            for (int i = 0; i < Lines; i++)
            {
                int line = i;
                Toggle tick = XingShuUIFactory.CreateToggle(card, id + "Row_" + i, "", false, value =>
                {
                    int index = _page * Lines + line;
                    if (!_quiet && index < _found.Count) set(_found[index].Id, value);
                });
                XingShuViewCardHelper.PlaceStretchTop(tick.GetComponent<RectTransform>(), top + LinesAt + i * Step, 26f, 40f);
                _ticks[i] = tick;
                // Usually a tick is higher than a line here. A phone gives it a size of its own.
                var box = (RectTransform)tick.transform.Find("Background");
                box.sizeDelta = new Vector2(24f, 24f);
                ((RectTransform)box.Find("Checkmark")).sizeDelta = new Vector2(16f, 16f);
                _names[i] = tick.GetComponentInChildren<Text>();
                _names[i].fontSize = 13;
                _notes[i] = phone ? Below(_names[i], tick.gameObject) : Beside(_names[i], tick.gameObject);
            }

            Button back = XingShuViewCardHelper.CreateActionButton(card, id + "Back", "上一页", () => Turn(-1), 86f, 26f, 12);
            XingShuViewCardHelper.PlaceTopLeft(back.GetComponent<RectTransform>(), new Vector2(20f, -(top + PagesAt)), new Vector2(86f, 26f));
            Button next = XingShuViewCardHelper.CreateActionButton(card, id + "Next", "下一页", () => Turn(1), 86f, 26f, 12);
            XingShuViewCardHelper.PlaceTopRight(next.GetComponent<RectTransform>(), new Vector2(-20f, -(top + PagesAt)), new Vector2(86f, 26f));
            _pages = XingShuUIFactory.CreateText(card, id + "Pages", "", 12, XingShuUITheme.SecondaryText);
            RectTransform pages = _pages.rectTransform;
            pages.anchorMin = pages.anchorMax = new Vector2(.5f, 1f);
            pages.pivot = new Vector2(.5f, 1f);
            // Starts a little higher than the buttons, for a phone to put it above both of them.
            pages.anchoredPosition = new Vector2(0f, -(top + PagesAt - 8f));
            pages.sizeDelta = new Vector2(260f, 42f);
        }

        private static Text Beside(Text name, GameObject line)
        {
            name.rectTransform.offsetMin = new Vector2(34f, 0f);
            Text note = XingShuUIFactory.CreateText(line, "Note", "", 12, XingShuUITheme.SecondaryText,
                TextAnchor.MiddleLeft, FontStyle.Normal, HorizontalWrapMode.Wrap);
            note.rectTransform.anchorMin = Vector2.zero;
            note.rectTransform.anchorMax = Vector2.one;
            note.rectTransform.offsetMin = new Vector2(220f, 3f);
            note.rectTransform.offsetMax = new Vector2(0f, -3f);
            return note;
        }

        // On a phone the letters are as large as somebody likes, and the tick is at the right
        // end. The name gets the upper half of a line, the note the lower one.
        private static Text Below(Text name, GameObject line)
        {
            // The layout for phones would put a "Label" into the middle.
            name.gameObject.name = "Name";
            Half(name.rectTransform, .5f);
            GameObject window = XingShuUIFactory.CreateUIObject("NoteWindow", line);
            window.AddComponent<RectMask2D>();
            Half(window.GetComponent<RectTransform>(), 0f);
            Text note = XingShuUIFactory.CreateText(window, "Note", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            // So wide that it never starts a second line. The window cuts it off.
            note.rectTransform.anchorMin = Vector2.zero;
            note.rectTransform.anchorMax = new Vector2(0f, 1f);
            note.rectTransform.offsetMin = Vector2.zero;
            note.rectTransform.offsetMax = new Vector2(6000f, 0f);
            return note;
        }

        private static void Half(RectTransform part, float bottom)
        {
            part.anchorMin = new Vector2(0f, bottom);
            part.anchorMax = new Vector2(1f, bottom + .5f);
            part.offsetMin = new Vector2(4f, 0f);
            part.offsetMax = new Vector2(-58f, 0f);
        }

        // For the background of a chosen button the game has a light green, on which only dark letters can be read.
        internal static void Choose(Button button, bool chosen)
        {
            XingShuGlassSkin.ApplySelectableButton(button, chosen);
            if (!XingShuGlassSkin.IsActive) button.GetComponentInChildren<Text>().color = XingShuUITheme.PrimaryText;
        }

        // With other colours the glass look no longer knows which of its buttons was the chosen one.
        internal void Sync()
        {
            if (_palette != XingShuGlassSkin.PaletteRevision) Highlight();
        }

        private void Highlight()
        {
            _palette = XingShuGlassSkin.PaletteRevision;
            for (int i = 0; i < _filters.Length; i++) Choose(_filters[i], i == _filter);
        }

        private int LastPage => Math.Max(0, (_found.Count - 1) / Lines);

        private void Turn(int by)
        {
            _page = Mathf.Clamp(_page + by, 0, LastPage);
            Show();
        }

        internal void Refresh(bool fromStart = false)
        {
            _found = _read(_search, _filter);
            _page = fromStart ? 0 : Math.Min(_page, LastPage);
            Highlight();
            Show();
        }

        private void Show()
        {
            _quiet = true;
            for (int i = 0; i < Lines; i++)
            {
                int index = _page * Lines + i;
                bool used = index < _found.Count;
                _ticks[i].gameObject.SetActive(used);
                if (!used) continue;
                Line line = _found[index];
                _ticks[i].isOn = line.On;
                _names[i].text = line.Name;
                _notes[i].text = line.Note();
            }
            _quiet = false;
            _pages.text = _found.Count == 0 ? "没有符合条件的项目" : $"第 {_page + 1} / {LastPage + 1} 页（共 {_found.Count} 项）";
        }
    }
}
