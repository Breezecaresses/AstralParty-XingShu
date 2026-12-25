using System;
using XingShuRuntime.UI;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// What the windows for hand cards, shops and chips are made of. The statistics themselves are drawn by
    /// <see cref="StatsBoardView"/>.
    /// </summary>
    internal static class StatsWidgetView
    {
        internal static readonly Color HeaderTint = new Color(0.50f, 0.58f, 0.74f, 0.48f);
        internal static readonly Color BtnNeutralBg = new Color(0.21f, 0.27f, 0.39f, 0.94f);
        internal static readonly Color BtnAccentBg = new Color(0.14f, 0.46f, 0.56f, 0.96f);
        internal static readonly Color BtnActiveBg = new Color(0.13f, 0.58f, 0.66f, 0.98f);
        internal static readonly Color BtnCloseBg = new Color(0.58f, 0.19f, 0.27f, 0.94f);
        internal static readonly Color TextPrimaryLight = new Color(0.96f, 0.98f, 1f, 1f);
        internal static readonly Color TextSubtleLight = new Color(0.72f, 0.79f, 0.88f, 1f);

        private static Sprite _solidSprite;
        private static Sprite _roundedPillSprite;

        private static Sprite GetSolidSprite()
        {
            if (_solidSprite != null) return _solidSprite;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply(false, true);
            _solidSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
            return _solidSprite;
        }

        /// <summary>
        /// Crisp 9-sliced procedural rounded-rectangle sprite (32x32, 8px radius, subtle 1.3px inner rim)
        /// so touch buttons never stretch into squished ovals at any width/height ratio.
        /// </summary>
        internal static Sprite GetRoundedPillSprite()
        {
            if (_roundedPillSprite != null) return _roundedPillSprite;
            const int size = 32;
            const float radius = 8f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float half = (size - 1) * 0.5f;
            float innerHalf = half - radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Max(Math.Abs(x - half) - innerHalf, 0f);
                    float dy = Math.Max(Math.Abs(y - half) - innerHalf, 0f);
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy) - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    // Subtle bright top/outer rim for crisp button separation on dark glass
                    float rim = (dist > -1.8f && dist <= 0.2f) ? 1.0f : 0.88f;
                    tex.SetPixel(x, y, new Color(rim, rim, rim, alpha));
                }
            }
            tex.Apply(false, true);
            _roundedPillSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            return _roundedPillSprite;
        }

        internal static Image AddSolidRect(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = XingShuDetailLayout.Box(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GetSolidSprite();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// Touch-friendly rounded button of the windows for hand cards, shops and chips.
        /// </summary>
        internal static Button CreateTouchButton(
            Transform parent,
            string name,
            string caption,
            float w,
            float h,
            int fontSize,
            Color bgColor,
            Color textColor,
            Action action)
        {
            var go = XingShuUIFactory.CreateUIObject(name, parent.gameObject);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);

            var img = go.AddComponent<Image>();
            img.sprite = GetRoundedPillSprite();
            img.type = Image.Type.Sliced;
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.14f, 1.14f, 1.18f, 1f);
            colors.pressedColor = new Color(0.82f, 0.86f, 0.92f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            if (action != null) btn.onClick.AddListener(() => action());

            var label = XingShuUIFactory.CreateText(go, "Label", caption, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(5f, 1f);
            lrt.offsetMax = new Vector2(-5f, -1f);
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Math.Max(9, fontSize - 3);
            label.resizeTextMaxSize = fontSize;
            return btn;
        }
    }
}
