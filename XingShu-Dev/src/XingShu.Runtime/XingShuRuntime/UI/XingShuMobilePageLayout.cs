using System.Collections.Generic;
using XingShuRuntime.Core;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    // Mobile presentation uses the same controls and callbacks as desktop. Only
    // the layout changes: no scaled-down desktop rectangles or duplicate state.
    internal sealed class XingShuMobilePageLayout : MonoBehaviour
    {
        internal const float ReferenceHeight = 540f;
        internal const float TouchHeight = 64f;
        internal const int BodyFont = 22;
        private readonly List<Text> _texts = new List<Text>();
        private readonly List<int> _fontSizes = new List<int>();
        private readonly List<GridLayoutGroup> _grids = new List<GridLayoutGroup>();

        internal static float TextScale => Utilities.XingShuMobileUIHelper.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MobileTextScale, XingShuConfigKeys.MobileTextScaleDefault),
            XingShuConfigKeys.MobileTextScaleMin, XingShuConfigKeys.MobileTextScaleMax, XingShuConfigKeys.MobileTextScaleDefault);

        internal static float PanelScale => Utilities.XingShuMobileUIHelper.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MobilePanelScale, 1f),
            XingShuConfigKeys.MobilePanelScaleMin, XingShuConfigKeys.MobilePanelScaleMax, 1f);

        internal static void Adapt(GameObject page)
        {
            var layout = page.AddComponent<XingShuMobilePageLayout>();
            ScrollRect scroll = page.GetComponentInChildren<ScrollRect>(true);
            if (scroll == null)
            {
                var cards = Children(page.transform);
                scroll = XingShuUIFactory.CreateVerticalScrollView(page, "MobileScroll", out GameObject content);
                foreach (Transform card in cards) card.SetParent(content.transform, false);
            }
            scroll.inertia = true;
            scroll.decelerationRate = .09f;
            scroll.scrollSensitivity = 48f;
            var viewportHit = scroll.viewport.GetComponent<Image>();
            if (viewportHit != null) viewportHit.color = new Color(0, 0, 0, .001f);
            layout.Flow(scroll.content.gameObject, true);
            // Capture after reflow; refresh never compounds a previous font scale.
            foreach (Text text in page.GetComponentsInChildren<Text>(true))
            {
                layout._texts.Add(text);
                layout._fontSizes.Add(text.fontSize);
            }
            layout.RefreshText();
        }

        internal static void RefreshAll(GameObject canvas)
        {
            if (canvas == null) return;
            foreach (var page in canvas.GetComponentsInChildren<XingShuMobilePageLayout>(true)) page.RefreshText();
        }

        private void RefreshText()
        {
            float scale = TextScale;
            for (int i = 0; i < _texts.Count; i++)
                if (_texts[i] != null) _texts[i].fontSize = Mathf.RoundToInt(_fontSizes[i] * scale);
        }

        private static List<Transform> Children(Transform root)
        {
            var result = new List<Transform>();
            for (int i = 0; i < root.childCount; i++) result.Add(root.GetChild(i));
            return result;
        }

        private static LayoutElement Element(GameObject go, float height = -1f)
        {
            var element = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            element.ignoreLayout = false;
            element.minWidth = 0;
            element.preferredWidth = -1;
            element.flexibleWidth = 1;
            element.minHeight = height < 0 ? 0 : height;
            element.preferredHeight = height;
            element.flexibleHeight = 0;
            return element;
        }

        private static void RemoveLayout(GameObject go)
        {
            foreach (var group in go.GetComponents<LayoutGroup>()) DestroyImmediate(group);
        }

        private void Flow(GameObject go, bool content = false)
        {
            // Player cards have an authored three-column mobile layout.
            if (go.transform.Find("PlayerDetailCard") != null) return;
            var children = Children(go.transform);
            bool ordered = go.GetComponent<LayoutGroup>() != null;
            if (!ordered)
            {
                // Desktop cards use anchored coordinates before Unity runs layout (parent rect is still 0x0).
                // Compute deterministic logical top-from-top & left-from-left from anchor/pivot/offset so bottom
                // notes, right-aligned values, and footer buttons never sort above titles on Mobile!
                LayoutElement parentLe = go.GetComponent<LayoutElement>();
                float refW = 700f;
                float refH = parentLe != null && parentLe.preferredHeight > 20f ? parentLe.preferredHeight : 400f;
                children.Sort((a, b) =>
                {
                    GetLogicalTopLeft((RectTransform)a, refW, refH, out float topA, out float leftA);
                    GetLogicalTopLeft((RectTransform)b, refW, refH, out float topB, out float leftB);
                    int rowA = Mathf.RoundToInt(topA / 8f);
                    int rowB = Mathf.RoundToInt(topB / 8f);
                    if (rowA != rowB) return rowA.CompareTo(rowB);
                    int colCmp = leftA.CompareTo(leftB);
                    return colCmp != 0 ? colCmp : a.GetSiblingIndex().CompareTo(b.GetSiblingIndex());
                });
            }
            RemoveLayout(go);
            var flow = go.AddComponent<VerticalLayoutGroup>();
            flow.padding = content ? new RectOffset(4, 6, 4, 32) : new RectOffset(16, 16, 14, 14);
            flow.spacing = content ? 14 : 10;
            flow.childControlWidth = flow.childControlHeight = true;
            flow.childForceExpandWidth = true;
            flow.childForceExpandHeight = false;
            flow.childAlignment = TextAnchor.UpperLeft;
            if (!content) Element(go);
            GameObject buttonRow = null;
            foreach (Transform child in children)
            {
                GameObject item = child.gameObject;
                // Hide keyboard hints, but never discard an actionable control
                // just because a desktop header named it a hotkey badge.
                bool keyboardHint = item.name.Contains("Hotkey") && item.GetComponentInChildren<Selectable>(true) == null;
                if (keyboardHint || item.name == "Btn_NativeEngine" || item.name == "EngineSelectorCard")
                {
                    item.SetActive(false);
                    continue;
                }
                child.SetAsLastSibling();
                if (item.name == "FileListItems")
                {
                    buttonRow = null;
                    RemoveLayout(item);
                    var listLayout = item.AddComponent<VerticalLayoutGroup>();
                    listLayout.spacing = 8f;
                    listLayout.childAlignment = TextAnchor.UpperCenter;
                    listLayout.childControlWidth = true;
                    listLayout.childControlHeight = true;
                    listLayout.childForceExpandWidth = true;
                    listLayout.childForceExpandHeight = false;
                    Element(item);
                    for (int r = 0; r < child.childCount; r++)
                    {
                        GameObject row = child.GetChild(r).gameObject;
                        Element(row, 54f);
                        foreach (Text rowText in row.GetComponentsInChildren<Text>(true)) Readable(rowText);
                    }
                    continue;
                }
                if (item.name.StartsWith("MetricPair_", System.StringComparison.Ordinal) && child.childCount == 2)
                {
                    buttonRow = null;
                    Element(item, 36f);
                    for (int t = 0; t < child.childCount; t++)
                    {
                        var pairText = child.GetChild(t).GetComponent<Text>();
                        if (pairText != null)
                        {
                            Readable(pairText);
                            pairText.alignment = t == 1 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                            if (t == 1)
                            {
                                pairText.horizontalOverflow = HorizontalWrapMode.Overflow;
                                var valLe = pairText.GetComponent<LayoutElement>() ?? pairText.gameObject.AddComponent<LayoutElement>();
                                valLe.minWidth = 104f;
                                valLe.preferredWidth = 124f;
                                valLe.flexibleWidth = 0f;
                            }
                            else
                            {
                                var lblLe = pairText.GetComponent<LayoutElement>();
                                if (lblLe != null)
                                {
                                    lblLe.minWidth = 120f;
                                    lblLe.flexibleWidth = 1f;
                                }
                            }
                        }
                    }
                    continue;
                }
                var button = item.GetComponent<Button>();
                if (button != null)
                {
                    if (buttonRow == null)
                    {
                        buttonRow = XingShuUIFactory.CreateUIObject("MobileActions", go);
                        Grid(buttonRow);
                    }
                    child.SetParent(buttonRow.transform, false);
                    Control(item);
                    continue;
                }
                buttonRow = null;
                if (item.GetComponent<Selectable>() != null) { Control(item); continue; }
                Text text = item.GetComponent<Text>();
                if (text != null)
                {
                    Readable(text);
                    Element(item);
                    continue;
                }
                if (child.childCount > 0) Flow(item);
                else
                {
                    // Color samples remain compact but visible; decorative lines
                    // do not inherit a desktop stretch height.
                    Element(item, item.name.Contains("Swatch") ? 32 : 8);
                }
            }
        }

        private void Grid(GameObject go)
        {
            Element(go);
            var grid = go.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.spacing = new Vector2(12, 12);
            grid.cellSize = new Vector2(300, TouchHeight);
            _grids.Add(grid);
        }

        private static void GetLogicalTopLeft(RectTransform rt, float parentW, float parentH, out float topFromTop, out float leftFromLeft)
        {
            if (rt == null)
            {
                topFromTop = 0f;
                leftFromLeft = 0f;
                return;
            }
            float yMaxFromBottom = Mathf.Abs(rt.anchorMax.y - rt.anchorMin.y) > 0.01f
                ? rt.anchorMax.y * parentH + rt.offsetMax.y
                : rt.anchorMax.y * parentH + rt.anchoredPosition.y + rt.sizeDelta.y * (1f - rt.pivot.y);
            float xMinFromLeft = Mathf.Abs(rt.anchorMax.x - rt.anchorMin.x) > 0.01f
                ? rt.anchorMin.x * parentW + rt.offsetMin.x
                : rt.anchorMin.x * parentW + rt.anchoredPosition.x - rt.sizeDelta.x * rt.pivot.x;
            topFromTop = parentH - yMaxFromBottom;
            leftFromLeft = xMinFromLeft;
        }

        private static void Readable(Text text)
        {
            text.fontSize = Mathf.Clamp(text.fontSize, BodyFont, 32);
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.1f;
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
        }

        private static void Control(GameObject go)
        {
            Element(go, TouchHeight);
            foreach (Text text in go.GetComponentsInChildren<Text>(true)) Readable(text);
            var button = go.GetComponent<Button>();
            if (button != null)
            {
                var text = go.GetComponentInChildren<Text>(true);
                if (text != null)
                {
                    bool hasLeadingVisual = go.transform.Find("Sketch") != null || go.transform.Find("Picture") != null;
                    if (hasLeadingVisual)
                    {
                        text.alignment = TextAnchor.MiddleLeft;
                        float keepLeft = Mathf.Max(14f, text.rectTransform.offsetMin.x);
                        text.rectTransform.offsetMin = new Vector2(keepLeft, 4f);
                        text.rectTransform.offsetMax = new Vector2(-14f, -4f);
                    }
                    else
                    {
                        text.alignment = TextAnchor.MiddleCenter;
                        text.rectTransform.offsetMin = new Vector2(14, 4);
                        text.rectTransform.offsetMax = new Vector2(-14, -4);
                    }
                }
                return;
            }
            var toggle = go.GetComponent<Toggle>();
            if (toggle != null)
            {
                var hit = go.GetComponent<Image>();
                if (hit != null) hit.color = new Color(0, 0, 0, .001f);
                var label = go.transform.Find("Label") as RectTransform;
                if (label != null)
                {
                    label.anchorMin = Vector2.zero; label.anchorMax = Vector2.one;
                    label.offsetMin = new Vector2(4, 0); label.offsetMax = new Vector2(-58, 0);
                }
                var track = go.transform.Find("Background") as RectTransform;
                if (track != null)
                {
                    track.anchorMin = track.anchorMax = new Vector2(1, .5f);
                    track.pivot = new Vector2(1, .5f);
                    track.anchoredPosition = new Vector2(-8, 0);
                    track.localScale = Vector3.one;
                    track.sizeDelta = new Vector2(36f, 36f);
                    var checkRt = track.Find("Checkmark") as RectTransform;
                    if (checkRt != null)
                    {
                        checkRt.anchorMin = checkRt.anchorMax = checkRt.pivot = new Vector2(0.5f, 0.5f);
                        checkRt.anchoredPosition = Vector2.zero;
                        checkRt.sizeDelta = new Vector2(24f, 24f);
                    }
                }
                return;
            }
            var slider = go.GetComponent<Slider>();
            if (slider != null)
            {
                var hit = go.GetComponent<Image>();
                if (hit != null) hit.color = new Color(0, 0, 0, .001f);
                var area = slider.handleRect.parent as RectTransform;
                area.offsetMin = new Vector2(28, -28); area.offsetMax = new Vector2(-28, 28);
                slider.handleRect.sizeDelta = new Vector2(56, 0);
                var fill = slider.fillRect.parent as RectTransform;
                fill.offsetMin = new Vector2(28, -8); fill.offsetMax = new Vector2(-28, 8);
                XingShuMobileSliderInput.Bind(slider);
            }
        }

        private void LateUpdate()
        {
            float scale = TextScale;
            foreach (var grid in _grids)
            {
                float width = ((RectTransform)grid.transform).rect.width;
                int columns = width < 500 ? 1 : 2;
                Vector2 cell = new Vector2(Mathf.Max(1, (width - (columns - 1) * 12) / columns), TouchHeight * scale);
                if (grid.constraintCount != columns) grid.constraintCount = columns;
                if (grid.cellSize != cell) grid.cellSize = cell;
            }
        }
    }
}
