using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Procedural anti-aliased SDF rounded-glass sprite and theme renderer for XingShu Function Center v2.
    /// Designed cleanly on pure UnityEngine.UI (zero shaders/native P/Invoke) so both PC & Android render
    /// frosted translucent cards, hairline borders, and external IXingShuExternalPage plugin mounts identically.
    /// </summary>
    internal static class XingShuGlassSkin
    {
        internal static readonly string[] GlassPresetNames = new string[]
        {
            "星夜深蓝",
            "星樱绯紫",
            "极光青雾",
            "琥珀暖金",
            "曜石纯黑",
            "自定义色调",
        };

        internal static Color BackdropDim { get; private set; } = new Color(0.02f, 0.04f, 0.08f, 0.56f);
        internal static Color ShellFill { get; private set; } = new Color(0.06f, 0.09f, 0.14f, 0.86f);
        internal static Color ShellBorder { get; private set; } = new Color(1f, 1f, 1f, 0.24f);
        internal static Color RailFill { get; private set; } = new Color(0.09f, 0.13f, 0.21f, 0.82f);
        internal static Color RailBorder { get; private set; } = new Color(1f, 1f, 1f, 0.16f);
        internal static Color HeaderFill { get; private set; } = new Color(0.14f, 0.19f, 0.28f, 0.80f);

        internal static Color CardFill { get; private set; } = new Color(0.13f, 0.18f, 0.27f, 0.78f);
        internal static Color CardAccentFill { get; private set; } = new Color(0.17f, 0.34f, 0.55f, 0.82f);
        internal static Color CardBorder { get; private set; } = new Color(1f, 1f, 1f, 0.22f);
        internal static Color CardAccentBorder { get; private set; } = new Color(0.45f, 0.78f, 1f, 0.44f);

        internal static Color TabNormalFill { get; private set; } = new Color(1f, 1f, 1f, 0.06f);
        internal static Color TabHoverFill { get; private set; } = new Color(1f, 1f, 1f, 0.14f);
        internal static Color TabSelectedFill { get; private set; } = new Color(0.28f, 0.58f, 0.92f, 0.42f);
        internal static Color TabSelectedBorder { get; private set; } = new Color(0.55f, 0.82f, 1f, 0.72f);

        internal static Color ButtonFill { get; private set; } = new Color(0.22f, 0.29f, 0.40f, 0.86f);
        internal static Color ButtonAccentFill { get; private set; } = new Color(0.20f, 0.52f, 0.90f, 0.92f);
        internal static Color InputFill { get; private set; } = new Color(0.05f, 0.08f, 0.13f, 0.78f);

        internal static readonly Color TextPrimary = new Color(0.96f, 0.98f, 1.00f, 1f);
        internal static readonly Color TextSecondary = new Color(0.84f, 0.89f, 0.96f, 1f);
        internal static readonly Color TextMuted = new Color(0.68f, 0.76f, 0.86f, 1f);
        internal static readonly Color TextDanger = new Color(1.00f, 0.48f, 0.54f, 1f);
        internal static readonly Color TextWarning = new Color(0.99f, 0.82f, 0.38f, 1f);
        internal static readonly Color TextPinkAccent = new Color(1.00f, 0.56f, 0.78f, 1f);
        internal static Color AccentBlue { get; private set; } = new Color(0.48f, 0.80f, 1.00f, 1f);
        internal static Color AccentMint { get; private set; } = new Color(0.36f, 0.89f, 0.69f, 1f);
        internal static readonly Color DividerLine = new Color(1f, 1f, 1f, 0.16f);

        private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
        private static readonly HashSet<int> _accentButtonIds = new HashSet<int>();
        private static int _paletteRevision;
        private static int _controlSpritesRevision = -1;
        private static Sprite _cachedSliderTrackSprite;
        private static Sprite _cachedSliderFillSprite;
        private static Sprite _cachedSliderHandleSprite;
        private static Sprite _cachedToggleBgSprite;
        private static Sprite _cachedToggleCheckSprite;
        private static Sprite _cachedInputSprite;

        private sealed class CachedPageNodes
        {
            internal int ChildCount;
            internal float NextScanAt;
            internal Image[] Images;
            internal Text[] Texts;
        }

        private static readonly Dictionary<int, CachedPageNodes> _pageNodeCache = new Dictionary<int, CachedPageNodes>();

        internal static bool IsActive => XingShuUICenter.IsGlassActive;
        internal static bool IsDarkSurfaceActive => XingShuUICenter.IsGlassActive || (XingShuUICenter.IsComicActive && XingShuComicSkin.IsDark);
        internal static bool IsAccentButton(int imageInstanceId) => _accentButtonIds.Contains(imageInstanceId);
        internal static void MarkAccentButton(Image img, bool accent)
        {
            if (img == null) return;
            int id = img.GetInstanceID();
            if (accent) _accentButtonIds.Add(id);
            else _accentButtonIds.Remove(id);
        }

        internal static bool HasSwatchAncestor(Transform tr)
        {
            Transform cur = tr;
            for (int depth = 0; cur != null && depth < 4; depth++, cur = cur.parent)
            {
                if (cur.gameObject.name.IndexOf("Swatch", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
        internal static int PaletteRevision => _paletteRevision + XingShuComicSkin.PaletteRevision * 1000 + XingShuUICenter.SkinStyle * 100000;

        internal static void RestyleActivePage(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            int style = XingShuUICenter.SkinStyle;
            if (style == 1) RestylePageForGlass(pageRoot);
            else if (style == 2) XingShuComicSkin.RestylePageForComic(pageRoot);
            else XingShuVanillaSkin.RestylePage(pageRoot);
        }

        internal static void EnsurePaletteInitialized()
        {
            if (_paletteRevision == 0)
            {
                RefreshPaletteFromConfig();
            }
        }

        internal static void RefreshPaletteFromConfig()
        {
            int preset = XingShuConfigService.GetInt(XingShuConfigKeys.UiGlassThemePreset, XingShuConfigKeys.UiGlassThemePresetDefault);
            if (preset < 0 || preset > 5) preset = XingShuConfigKeys.UiGlassThemePresetDefault;

            float customHue = XingShuMobileUIHelper.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.UiGlassCustomHue, XingShuConfigKeys.UiGlassCustomHueDefault),
                XingShuConfigKeys.UiGlassCustomHueMin,
                XingShuConfigKeys.UiGlassCustomHueMax,
                XingShuConfigKeys.UiGlassCustomHueDefault);
            float shellAlpha = XingShuMobileUIHelper.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.UiGlassShellAlpha, XingShuConfigKeys.UiGlassShellAlphaDefault),
                XingShuConfigKeys.UiGlassShellAlphaMin,
                XingShuConfigKeys.UiGlassShellAlphaMax,
                XingShuConfigKeys.UiGlassShellAlphaDefault);
            float cardAlpha = XingShuMobileUIHelper.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.UiGlassCardAlpha, XingShuConfigKeys.UiGlassCardAlphaDefault),
                XingShuConfigKeys.UiGlassCardAlphaMin,
                XingShuConfigKeys.UiGlassCardAlphaMax,
                XingShuConfigKeys.UiGlassCardAlphaDefault);

            // Quantize alpha to 2.5% steps & hue to 5-degree steps to keep generated SDF sprite cache bounded.
            float qShellA = Mathf.Round(shellAlpha * 40f) / 40f;
            float qCardA = Mathf.Round(cardAlpha * 40f) / 40f;

            float hueDeg;
            float baseSat;
            float accentSat;
            switch (preset)
            {
                case 1: // 星樱绯紫
                    hueDeg = 328f; baseSat = 0.44f; accentSat = 0.68f;
                    break;
                case 2: // 极光青雾
                    hueDeg = 186f; baseSat = 0.48f; accentSat = 0.70f;
                    break;
                case 3: // 琥珀暖金
                    hueDeg = 34f; baseSat = 0.46f; accentSat = 0.74f;
                    break;
                case 4: // 曜石纯黑
                    hueDeg = 220f; baseSat = 0.06f; accentSat = 0.18f;
                    break;
                case 5: // 自定义色调
                    hueDeg = Mathf.Round(customHue / 5f) * 5f; baseSat = 0.46f; accentSat = 0.72f;
                    break;
                default: // 0 星夜深蓝
                    hueDeg = 214f; baseSat = 0.50f; accentSat = 0.70f;
                    break;
            }

            float h = (hueDeg % 360f) / 360f;
            Color shellRgb = Color.HSVToRGB(h, baseSat * 0.95f, preset == 4 ? 0.08f : 0.14f);
            Color railRgb = Color.HSVToRGB(h, baseSat, preset == 4 ? 0.11f : 0.19f);
            Color headerRgb = Color.HSVToRGB(h, baseSat * 0.85f, preset == 4 ? 0.14f : 0.25f);
            Color cardRgb = Color.HSVToRGB(h, baseSat * 0.82f, preset == 4 ? 0.13f : 0.24f);
            Color cardAccentRgb = Color.HSVToRGB(h, Mathf.Min(0.75f, accentSat * 0.78f), preset == 4 ? 0.22f : 0.42f);
            Color btnRgb = Color.HSVToRGB(h, baseSat * 0.68f, preset == 4 ? 0.24f : 0.36f);
            Color btnAccentRgb = Color.HSVToRGB(h, accentSat, preset == 4 ? 0.36f : 0.78f);
            Color inputRgb = Color.HSVToRGB(h, baseSat * 0.9f, 0.10f);
            Color accentLight = preset == 4 ? new Color(0.84f, 0.88f, 0.95f, 1f) : Color.HSVToRGB(h, 0.52f, 0.98f);
            Color secondaryAccent = preset == 1 ? new Color(1.00f, 0.62f, 0.84f, 1f)
                : (preset == 3 ? new Color(1.00f, 0.82f, 0.42f, 1f) : new Color(0.36f, 0.89f, 0.69f, 1f));

            BackdropDim = new Color(shellRgb.r * 0.35f, shellRgb.g * 0.35f, shellRgb.b * 0.35f, Mathf.Clamp(qShellA * 0.65f, 0.28f, 0.62f));
            ShellFill = new Color(shellRgb.r, shellRgb.g, shellRgb.b, qShellA);
            RailFill = new Color(railRgb.r, railRgb.g, railRgb.b, Mathf.Clamp(qShellA - 0.04f, 0.40f, 0.94f));
            HeaderFill = new Color(headerRgb.r, headerRgb.g, headerRgb.b, Mathf.Clamp(qCardA + 0.04f, 0.38f, 0.94f));
            CardFill = new Color(cardRgb.r, cardRgb.g, cardRgb.b, qCardA);
            CardAccentFill = new Color(cardAccentRgb.r, cardAccentRgb.g, cardAccentRgb.b, Mathf.Clamp(qCardA + 0.06f, 0.42f, 0.95f));
            ButtonFill = new Color(btnRgb.r, btnRgb.g, btnRgb.b, Mathf.Clamp(qCardA + 0.08f, 0.55f, 0.94f));
            ButtonAccentFill = new Color(btnAccentRgb.r, btnAccentRgb.g, btnAccentRgb.b, 0.92f);
            InputFill = new Color(inputRgb.r, inputRgb.g, inputRgb.b, Mathf.Clamp(qCardA + 0.02f, 0.45f, 0.90f));
            TabSelectedFill = new Color(accentLight.r * 0.55f, accentLight.g * 0.55f, accentLight.b * 0.55f, 0.44f);
            TabSelectedBorder = new Color(accentLight.r, accentLight.g, accentLight.b, 0.76f);
            CardAccentBorder = new Color(accentLight.r, accentLight.g, accentLight.b, 0.48f);
            ShellBorder = new Color(Mathf.Lerp(1f, accentLight.r, 0.25f), Mathf.Lerp(1f, accentLight.g, 0.25f), Mathf.Lerp(1f, accentLight.b, 0.25f), 0.24f);
            AccentBlue = accentLight;
            AccentMint = secondaryAccent;
            _paletteRevision++;
        }

        private static void EnsureControlSprites()
        {
            if (_controlSpritesRevision == _paletteRevision && _cachedSliderTrackSprite != null) return;
            _controlSpritesRevision = _paletteRevision;
            _cachedSliderTrackSprite = GetRoundedPanelSprite(6, InputFill, DividerLine, 1f);
            _cachedSliderFillSprite = GetRoundedPanelSprite(6, AccentBlue, Color.clear, 1f);
            _cachedSliderHandleSprite = GetRoundedPanelSprite(12, Color.white, AccentBlue, 1.5f);
            _cachedToggleBgSprite = GetRoundedPanelSprite(8, new Color(1f, 1f, 1f, 0.12f), new Color(1f, 1f, 1f, 0.44f), 1.4f);
            _cachedToggleCheckSprite = GetRoundedPanelSprite(6, AccentMint, Color.clear, 1f);
            _cachedInputSprite = GetRoundedPanelSprite(8, InputFill, new Color(1f, 1f, 1f, 0.28f), 1.2f);
        }

        internal static Sprite GetRoundedPanelSprite(int radius, Color fill, Color border, float borderThickness = 1.5f)
        {
            string key = $"{radius}|{ColorToKey(fill)}|{ColorToKey(border)}|{borderThickness:0.0}";
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null)
            {
                return cached;
            }

            int r = Mathf.Clamp(radius, 4, 28);
            int size = Mathf.Max(r * 2 + 12, 48);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float innerHalf = half - r - 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = Mathf.Max(Mathf.Abs((y + 0.5f) - half) - innerHalf, 0f);
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs((x + 0.5f) - half) - innerHalf, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;

                    // Outer anti-aliased edge
                    float shapeAlpha = Mathf.Clamp01(0.5f - dist);
                    if (shapeAlpha <= 0.001f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Inner border blend near outer perimeter
                    float borderBlend = border.a > 0.001f
                        ? Mathf.Clamp01((dist + borderThickness) / borderThickness)
                        : 0f;

                    Color px = Color.Lerp(fill, border, borderBlend);
                    px.a *= shapeAlpha;
                    pixels[y * size + x] = (Color32)px;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            float b = r + 2f;
            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(b, b, b, b));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sprite;
            return sprite;
        }

        private static int ColorToKey(Color c)
        {
            Color32 c32 = c;
            return (c32.r << 24) | (c32.g << 16) | (c32.b << 8) | c32.a;
        }

        internal static Sprite ShellSprite => GetRoundedPanelSprite(20, ShellFill, ShellBorder, 1.5f);
        internal static Sprite RailSprite => GetRoundedPanelSprite(16, RailFill, RailBorder, 1.2f);
        internal static Sprite CardSprite => GetRoundedPanelSprite(12, CardFill, CardBorder, 1.2f);
        internal static Sprite CardAccentSprite => GetRoundedPanelSprite(12, CardAccentFill, CardAccentBorder, 1.4f);
        internal static Sprite TabNormalSprite => GetRoundedPanelSprite(10, TabNormalFill, new Color(1f, 1f, 1f, 0.08f), 1f);
        internal static Sprite TabHoverSprite => GetRoundedPanelSprite(10, TabHoverFill, new Color(1f, 1f, 1f, 0.18f), 1f);
        internal static Sprite TabSelectedSprite => GetRoundedPanelSprite(10, TabSelectedFill, TabSelectedBorder, 1.4f);
        internal static Sprite ButtonSprite => GetRoundedPanelSprite(9, ButtonFill, new Color(1f, 1f, 1f, 0.22f), 1.2f);
        internal static Sprite ButtonAccentSprite => GetRoundedPanelSprite(9, ButtonAccentFill, new Color(0.75f, 0.90f, 1f, 0.45f), 1.2f);
        internal static Sprite PillBadgeSprite => GetRoundedPanelSprite(10, new Color(0.32f, 0.65f, 1f, 0.22f), new Color(0.52f, 0.80f, 1f, 0.42f), 1f);
        internal static Sprite ScrollbarHandleSprite => GetRoundedPanelSprite(4, new Color(AccentBlue.r, AccentBlue.g, AccentBlue.b, 0.56f), new Color(1f, 1f, 1f, 0.22f), 0.8f);
        internal static Sprite ScrollbarTrackSprite => GetRoundedPanelSprite(4, new Color(1f, 1f, 1f, 0.06f), new Color(1f, 1f, 1f, 0.08f), 0.6f);
        internal static Sprite HeaderBarSprite => GetRoundedPanelSprite(12, HeaderFill, new Color(1f, 1f, 1f, 0.14f), 1f);
        internal static Sprite GlassCardAltSprite => GetRoundedPanelSprite(10,
            new Color(CardFill.r * 0.82f, CardFill.g * 0.82f, CardFill.b * 0.82f, Mathf.Clamp01(CardFill.a * 0.86f)),
            new Color(CardBorder.r, CardBorder.g, CardBorder.b, CardBorder.a * 0.68f), 1f);
        internal static Sprite GlassTraySprite => GetRoundedPanelSprite(10,
            new Color(InputFill.r, InputFill.g, InputFill.b, Mathf.Clamp01(InputFill.a * 0.68f)),
            new Color(1f, 1f, 1f, 0.10f), 1f);
        internal static Sprite GlassCloseButtonSprite => GetRoundedPanelSprite(9,
            new Color(0.66f, 0.19f, 0.29f, 0.88f),
            new Color(1f, 0.62f, 0.68f, 0.42f), 1.1f);

        // Native / Vanilla floating HUD sprites: XingShu dark-charcoal shell + warm gold/pink accents
        internal static Sprite VanillaFloatingShellSprite => GetRoundedPanelSprite(16, new Color(0.165f, 0.173f, 0.212f, 0.96f), new Color(1f, 0.78f, 0.18f, 0.52f), 1.5f);
        internal static Sprite VanillaFloatingHeaderSprite => GetRoundedPanelSprite(12, new Color(0.115f, 0.122f, 0.155f, 0.96f), new Color(1f, 1f, 1f, 0.10f), 1f);
        internal static Sprite VanillaFloatingCardSprite => GetRoundedPanelSprite(10, new Color(0.215f, 0.224f, 0.275f, 0.92f), new Color(1f, 1f, 1f, 0.12f), 1f);
        internal static Sprite VanillaFloatingCardAltSprite => GetRoundedPanelSprite(10, new Color(0.185f, 0.194f, 0.242f, 0.88f), new Color(1f, 1f, 1f, 0.08f), 1f);
        internal static Sprite VanillaFloatingCardAccentSprite => GetRoundedPanelSprite(10, new Color(0.25f, 0.22f, 0.15f, 0.94f), new Color(1f, 0.78f, 0.18f, 0.56f), 1.2f);
        internal static Sprite VanillaFloatingTraySprite => GetRoundedPanelSprite(10, new Color(0.11f, 0.115f, 0.148f, 0.78f), new Color(1f, 1f, 1f, 0.08f), 1f);
        internal static Sprite VanillaFloatingPillSprite => GetRoundedPanelSprite(8, new Color(0.12f, 0.128f, 0.168f, 0.94f), new Color(1f, 0.78f, 0.18f, 0.34f), 1f);
        internal static Sprite VanillaFloatingBtnSprite => GetRoundedPanelSprite(8, new Color(0.24f, 0.252f, 0.312f, 0.96f), new Color(1f, 1f, 1f, 0.18f), 1f);
        internal static Sprite VanillaFloatingBtnSelectedSprite => GetRoundedPanelSprite(8, new Color(0.95f, 0.72f, 0.06f, 0.96f), new Color(1f, 0.92f, 0.55f, 0.72f), 1.2f);
        internal static Sprite VanillaFloatingBtnPrimarySprite => GetRoundedPanelSprite(8, new Color(0.90f, 0.16f, 0.50f, 0.96f), new Color(1f, 0.62f, 0.80f, 0.52f), 1.2f);
        internal static Sprite VanillaFloatingBtnCloseSprite => GetRoundedPanelSprite(8, new Color(0.76f, 0.16f, 0.28f, 0.96f), new Color(1f, 0.56f, 0.64f, 0.45f), 1.1f);
        internal static Sprite VanillaScrollbarHandleSprite => GetRoundedPanelSprite(4, new Color(1f, 0.75f, 0.15f, 0.58f), new Color(1f, 0.90f, 0.50f, 0.25f), 0.8f);

        internal enum FloatingButtonRole
        {
            Neutral = 0,
            Primary = 1,
            Selected = 2,
            Close = 3,
        }

        internal static void ApplyFloatingShell(Image bg, float userAlpha)
        {
            if (bg == null) return;
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyFloatingShell(bg, userAlpha);
                return;
            }
            EnsurePaletteInitialized();
            Sprite sp = IsActive ? ShellSprite : VanillaFloatingShellSprite;
            if (bg.sprite != sp) bg.sprite = sp;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, Mathf.Clamp(userAlpha, 0.25f, 1f));
        }

        internal static void ApplyFloatingHeader(Image bg)
        {
            if (bg == null) return;
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyFloatingHeader(bg);
                return;
            }
            EnsurePaletteInitialized();
            Sprite sp = IsActive ? HeaderBarSprite : VanillaFloatingHeaderSprite;
            ApplySprite(bg, sp, Image.Type.Sliced, false);
        }

        /// <summary>
        /// Styles a floating HUD inner card/surface for Glass, Comic Sticker, and Vanilla skins.
        /// styleKind: 0 = even card, 1 = odd card, 2 = active/accent card, 3 = scroll tray, 4 = pill header.
        /// </summary>
        internal static void ApplyFloatingRowCard(Image bg, int styleKind)
        {
            if (bg == null) return;
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyFloatingRowCard(bg, styleKind);
                return;
            }
            EnsurePaletteInitialized();
            Sprite sp;
            if (IsActive)
            {
                switch (styleKind)
                {
                    case 1: sp = GlassCardAltSprite; break;
                    case 2: sp = CardAccentSprite; break;
                    case 3: sp = GlassTraySprite; break;
                    case 4: sp = PillBadgeSprite; break;
                    default: sp = CardSprite; break;
                }
            }
            else
            {
                switch (styleKind)
                {
                    case 1: sp = VanillaFloatingCardAltSprite; break;
                    case 2: sp = VanillaFloatingCardAccentSprite; break;
                    case 3: sp = VanillaFloatingTraySprite; break;
                    case 4: sp = VanillaFloatingPillSprite; break;
                    default: sp = VanillaFloatingCardSprite; break;
                }
            }
            ApplySprite(bg, sp, Image.Type.Sliced, false);
        }

        internal static void ApplyFloatingButton(Button btn, FloatingButtonRole role)
        {
            if (btn == null) return;
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyFloatingButton(btn, role);
                return;
            }
            EnsurePaletteInitialized();
            Image img = btn.GetComponent<Image>();
            Text txt = btn.GetComponentInChildren<Text>();
            bool glass = IsActive;
            if (img != null)
            {
                Sprite sp;
                if (glass)
                {
                    switch (role)
                    {
                        case FloatingButtonRole.Primary:
                        case FloatingButtonRole.Selected:
                            sp = ButtonAccentSprite;
                            break;
                        case FloatingButtonRole.Close:
                            sp = GlassCloseButtonSprite;
                            break;
                        default:
                            sp = ButtonSprite;
                            break;
                    }
                }
                else
                {
                    switch (role)
                    {
                        case FloatingButtonRole.Primary:
                            sp = VanillaFloatingBtnPrimarySprite;
                            break;
                        case FloatingButtonRole.Selected:
                            sp = VanillaFloatingBtnSelectedSprite;
                            break;
                        case FloatingButtonRole.Close:
                            sp = VanillaFloatingBtnCloseSprite;
                            break;
                        default:
                            sp = VanillaFloatingBtnSprite;
                            break;
                    }
                }
                ApplySprite(img, sp, Image.Type.Sliced, false);
            }
            if (txt != null)
            {
                if (glass)
                {
                    txt.color = role == FloatingButtonRole.Neutral ? TextSecondary : TextPrimary;
                }
                else
                {
                    txt.color = role == FloatingButtonRole.Selected ? XingShuUITheme.PrimaryText : Color.white;
                }
                XingShuUITheme.ApplyCrispFont(txt, glass);
            }
        }

        internal static void ApplyFloatingScrollbars(GameObject root)
        {
            if (root == null) return;
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyFloatingScrollbars(root);
                return;
            }
            EnsurePaletteInitialized();
            bool glass = IsActive;
            Scrollbar[] bars = root.GetComponentsInChildren<Scrollbar>(true);
            for (int i = 0; i < bars.Length; i++)
            {
                Scrollbar sb = bars[i];
                if (sb == null) continue;
                Image trackImg = sb.GetComponent<Image>();
                if (trackImg != null)
                {
                    ApplySprite(trackImg, ScrollbarTrackSprite, Image.Type.Sliced, false);
                }
                if (sb.handleRect != null)
                {
                    Image handleImg = sb.handleRect.GetComponent<Image>();
                    if (handleImg != null)
                    {
                        ApplySprite(handleImg, glass ? ScrollbarHandleSprite : VanillaScrollbarHandleSprite, Image.Type.Sliced, false);
                    }
                }
            }
        }
        internal static Sprite ToggleBgSprite
        {
            get { EnsureControlSprites(); return _cachedToggleBgSprite; }
        }
        internal static Sprite ToggleCheckSprite
        {
            get { EnsureControlSprites(); return _cachedToggleCheckSprite; }
        }

        internal static void ApplySelectableButton(Button btn, bool selected)
        {
            if (btn == null) return;
            ApplySelectableButton(btn.GetComponent<Image>(), btn.GetComponentInChildren<Text>(), selected);
        }

        internal static void ApplySelectableButton(Image img, Text txt, bool selected)
        {
            if (img != null)
            {
                int id = img.GetInstanceID();
                if (selected) _accentButtonIds.Add(id);
                else _accentButtonIds.Remove(id);
            }
            if (IsActive)
            {
                if (img != null)
                {
                    ApplySprite(img, selected ? ButtonAccentSprite : ButtonSprite, Image.Type.Sliced, false);
                }
                if (txt != null)
                {
                    txt.color = selected ? TextPrimary : TextSecondary;
                    XingShuUITheme.ApplyCrispFont(txt, true);
                }
                return;
            }
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplySelectableButton(img, txt, selected);
                return;
            }

            XingShuVanillaSkin.ApplySelectableButton(img, txt, selected);
        }

        internal static void ApplyStatusBadge(Image bg, Text txt, Color vanillaBgColor, Color vanillaTextColor, Color glassTextColor)
        {
            if (IsActive)
            {
                if (bg != null) ApplySprite(bg, PillBadgeSprite, Image.Type.Sliced, false);
                if (txt != null)
                {
                    txt.color = glassTextColor;
                    XingShuUITheme.ApplyCrispFont(txt, true);
                }
                return;
            }
            if (XingShuUICenter.IsComicActive)
            {
                XingShuComicSkin.ApplyStatusBadge(bg, txt, vanillaBgColor, vanillaTextColor, glassTextColor);
                return;
            }

            XingShuVanillaSkin.ApplyStatusBadge(bg, txt, vanillaBgColor, vanillaTextColor);
        }

        internal static void InvalidateRestyleCache(GameObject pageRoot = null)
        {
            if (pageRoot == null)
            {
                _pageNodeCache.Clear();
                return;
            }
            _pageNodeCache.Remove(pageRoot.GetInstanceID());
        }

        /// <summary>
        /// Walks existing module page GameObjects and translates opaque light/game-colored surfaces,
        /// outlines, and dark text into clean translucent frosted glass styling so all 22+ views work
        /// seamlessly inside the Glassmorphism v2 container.
        /// </summary>
        internal static void RestylePageForGlass(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            InvalidateRestyleCache(pageRoot);
            RestylePageInternal(pageRoot, forceRescan: true);
        }

        /// <summary>
        /// Zero-GC steady-state LateUpdate pass so dynamic controls clicked or refreshed during Update
        /// never flash vanilla artwork or dark text for even a single frame.
        /// </summary>
        internal static void RestylePageForGlassFast(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            RestylePageInternal(pageRoot, forceRescan: false);
        }

        private static void RestylePageInternal(GameObject pageRoot, bool forceRescan)
        {
            EnsureControlSprites();
            int key = pageRoot.GetInstanceID();
            int childCount = pageRoot.transform.childCount;
            float now = Time.unscaledTime;

            if (!_pageNodeCache.TryGetValue(key, out CachedPageNodes nodes)
                || nodes == null
                || forceRescan
                || nodes.ChildCount != childCount
                || now >= nodes.NextScanAt)
            {
                XingShuNativeGameUI.ClearPendingBindingsUnder(pageRoot);
                Outline[] outlines = pageRoot.GetComponentsInChildren<Outline>(true);
                for (int i = 0; i < outlines.Length; i++)
                {
                    if (outlines[i] != null) UnityEngine.Object.Destroy(outlines[i]);
                }

                nodes = new CachedPageNodes
                {
                    ChildCount = childCount,
                    NextScanAt = now + 0.50f,
                    Images = pageRoot.GetComponentsInChildren<Image>(true),
                    Texts = pageRoot.GetComponentsInChildren<Text>(true),
                };
                _pageNodeCache[key] = nodes;
            }

            ApplyGlassStylingToNodes(nodes);
        }

        private static void ApplyGlassStylingToNodes(CachedPageNodes nodes)
        {
            Sprite sliderTrackSprite = _cachedSliderTrackSprite;
            Sprite sliderFillSprite = _cachedSliderFillSprite;
            Sprite sliderHandleSprite = _cachedSliderHandleSprite;
            Sprite toggleBgSprite = _cachedToggleBgSprite;
            Sprite toggleCheckSprite = _cachedToggleCheckSprite;
            Sprite inputSprite = _cachedInputSprite;
            Sprite pillBadgeSprite = PillBadgeSprite;
            Sprite btnNormalSprite = ButtonSprite;
            Sprite btnAccentSprite = ButtonAccentSprite;
            Sprite cardNormalSprite = CardSprite;
            Sprite cardAccentSprite = CardAccentSprite;
            bool isMobile = XingShuMobileUIHelper.IsMobile;

            Image[] images = nodes.Images;
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img == null)
                {
                    nodes.NextScanAt = 0f;
                    continue;
                }
                if (img.GetComponent<Mask>() != null || img.GetComponent<RectMask2D>() != null) continue;

                string n = img.gameObject.name;
                if (n.Equals("Viewport", StringComparison.OrdinalIgnoreCase)) continue;
                if (n.Equals("MobileSliderInput", StringComparison.OrdinalIgnoreCase)) continue;
                string sp = img.sprite != null ? (img.sprite.name ?? "") : "";

                // 1. Sliders (track, fill, hide star trail, crisp handle; unify desktop sizing with Vanilla/Comic)
                if (img.GetComponentInParent<Slider>() != null)
                {
                    if (n.Equals("Trail", StringComparison.OrdinalIgnoreCase) || sp.IndexOf("SliderTrail", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (img.enabled) img.enabled = false;
                        continue;
                    }
                    if (n.Equals("Background", StringComparison.OrdinalIgnoreCase) || sp.IndexOf("SliderBg", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderTrackSprite, Image.Type.Sliced, false);
                        if (!isMobile)
                        {
                            RectTransform rt = img.rectTransform;
                            if (Mathf.Abs(rt.sizeDelta.y - 12f) > 0.5f) rt.sizeDelta = new Vector2(rt.sizeDelta.x, 12f);
                        }
                        continue;
                    }
                    if (n.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 && img.transform.parent != null && img.transform.parent.name.IndexOf("Fill Area", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderFillSprite, Image.Type.Sliced, false);
                        if (!isMobile)
                        {
                            RectTransform pRt = img.transform.parent as RectTransform;
                            if (pRt != null && Mathf.Abs(pRt.offsetMax.y - 6f) > 0.5f)
                            {
                                pRt.offsetMin = new Vector2(18f, -6f);
                                pRt.offsetMax = new Vector2(-18f, 6f);
                            }
                        }
                        continue;
                    }
                    if (n.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) >= 0 && img.transform.parent != null && img.transform.parent.name.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderHandleSprite, Image.Type.Simple, true);
                        if (!isMobile)
                        {
                            RectTransform hRt = img.rectTransform;
                            if (hRt.sizeDelta.x > 30f) hRt.sizeDelta = new Vector2(28f, 0f);
                            RectTransform pRt = img.transform.parent as RectTransform;
                            if (pRt != null && pRt.offsetMax.y > 16f)
                            {
                                pRt.offsetMin = new Vector2(18f, -14f);
                                pRt.offsetMax = new Vector2(-18f, 14f);
                            }
                        }
                        continue;
                    }
                }

                // 2. Toggles (box background & checkmark; unify desktop sizing with Vanilla/Comic)
                if (img.GetComponentInParent<Toggle>() != null)
                {
                    if (n.Equals("Background", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleBgSprite, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 29f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(26f, 26f);
                        }
                        continue;
                    }
                    if (n.Equals("Checkmark", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleCheckSprite, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 21f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(18f, 18f);
                        }
                        continue;
                    }
                }

                // 3. Buttons (distinguish selected/primary vs standard glass pill; preserve selected state across PaletteRevision)
                if (img.GetComponent<Button>() != null)
                {
                    if (n.IndexOf("Swatch", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    bool isAccentBtn = _accentButtonIds.Contains(img.GetInstanceID())
                        || img.sprite == btnAccentSprite
                        || sp.IndexOf("button_selected", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("button_primary", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("BtnSmallOk", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("BtnLargeOk", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("TabGold", StringComparison.OrdinalIgnoreCase) >= 0
                        || (img.sprite != btnNormalSprite && img.color.r > 0.72f && img.color.b > 0.30f && img.color.g < 0.52f);
                    if (isAccentBtn) _accentButtonIds.Add(img.GetInstanceID());
                    ApplySprite(img, isAccentBtn ? btnAccentSprite : btnNormalSprite, Image.Type.Sliced, false);
                    continue;
                }

                // 4. InputFields
                if (img.GetComponent<InputField>() != null)
                {
                    ApplySprite(img, inputSprite, Image.Type.Sliced, false);
                    continue;
                }

                // 5. Scrollbar parts (tint handle & track with active glass palette instead of hardcoded vanilla pink)
                Scrollbar sb = img.GetComponentInParent<Scrollbar>();
                if (sb != null)
                {
                    if (sb.handleRect != null && img.rectTransform == sb.handleRect)
                    {
                        ApplySprite(img, ScrollbarHandleSprite, Image.Type.Sliced, false);
                    }
                    else if (img.GetComponent<Scrollbar>() != null)
                    {
                        ApplySprite(img, ScrollbarTrackSprite, Image.Type.Sliced, false);
                    }
                    continue;
                }

                // 6. Small decorative / color swatch elements MUST be skipped before badge/card rules
                bool isSmallDeco = n.IndexOf("Dot", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Swatch", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Divider", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isSmallDeco) continue;

                // 7. Hotkey / Status badges
                if ((n.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("hotkey_badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("UidPill", StringComparison.OrdinalIgnoreCase) >= 0)
                    && n.IndexOf("Card", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    ApplySprite(img, pillBadgeSprite, Image.Type.Sliced, false);
                    continue;
                }

                // 8. Cards & section containers (including EngineSelectorCard, EnableRowCard, Header, Status, Shortcut_*, Native_RoundedLightCard)

                bool looksLikeCard = n.IndexOf("Card", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.Equals("Header", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("Status", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("Shortcut_", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("Row_", StringComparison.OrdinalIgnoreCase)
                    || n.IndexOf("Feature", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Panel", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Section", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("card_base", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("card_feature", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("RoundedLightCard", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("RoundedDarkFrame", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("LightPattern", StringComparison.OrdinalIgnoreCase) >= 0
                    || (img.color.a > 0.08f && sp.IndexOf("UISprite", StringComparison.OrdinalIgnoreCase) >= 0 && img.rectTransform.rect.height >= 36f);

                if (looksLikeCard)
                {
                    bool accent = n.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Feature", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("EngineSelector", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("card_feature", StringComparison.OrdinalIgnoreCase) >= 0;
                    ApplySprite(img, accent ? cardAccentSprite : cardNormalSprite, Image.Type.Sliced, false);
                    continue;
                }

                if (img.color.a > 0.08f && sp.IndexOf("button_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ApplySprite(img, btnNormalSprite, Image.Type.Sliced, false);
                }
            }

            Text[] texts = nodes.Texts;
            for (int i = 0; i < texts.Length; i++)
            {
                Text txt = texts[i];
                if (txt == null)
                {
                    nodes.NextScanAt = 0f;
                    continue;
                }
                XingShuUITheme.ApplyCrispFont(txt, true);

                Color c = txt.color;
                float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                string name = txt.gameObject.name;

                if (HasSwatchAncestor(txt.transform))
                {
                    continue;
                }

                if (name.Equals("Placeholder", StringComparison.OrdinalIgnoreCase))
                {
                    if (c != TextMuted) txt.color = TextMuted;
                    continue;
                }

                if (txt.GetComponentInParent<Button>() != null)
                {
                    if (IsDangerRed(c))
                    {
                        if (c != TextDanger) txt.color = TextDanger;
                    }
                    else if (lum < 0.58f && c != TextPrimary)
                    {
                        txt.color = TextPrimary;
                    }
                    continue;
                }

                bool isBadgeText = name.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0
                    || (txt.transform.parent != null && txt.transform.parent.name.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0);
                if (isBadgeText)
                {
                    if (IsDangerRed(c)) txt.color = TextDanger;
                    else if (IsWarningAmber(c)) txt.color = TextWarning;
                    else if (lum < 0.55f) txt.color = AccentMint;
                    continue;
                }

                bool hasSemantic = TryMapSemanticTextColor(c, lum, out Color semanticMapped, out bool isPinkAccent);

                if (name.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Speed", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Zoom", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (hasSemantic && !isPinkAccent)
                    {
                        if (c != semanticMapped) txt.color = semanticMapped;
                    }
                    else if (c != AccentBlue)
                    {
                        txt.color = AccentBlue;
                    }
                }
                else if (name.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Hint", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Indicator", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (hasSemantic)
                    {
                        if (c != semanticMapped) txt.color = semanticMapped;
                    }
                    else if (lum < 0.62f && c != AccentMint)
                    {
                        txt.color = AccentMint;
                    }
                }
                else if (hasSemantic)
                {
                    if (c != semanticMapped) txt.color = semanticMapped;
                }
                else if (txt.fontStyle == FontStyle.Bold
                    || name == "Title"
                    || name == "Text"
                    || name == "Name"
                    || name == "CardTitle"
                    || name == "Label"
                    || name == "EngineLabel")
                {
                    if (lum < 0.75f && c != TextPrimary) txt.color = TextPrimary;
                }
                else if (lum < 0.75f && c != TextSecondary)
                {
                    txt.color = TextSecondary;
                }
            }
        }

        private static bool IsDangerRed(Color c)
        {
            return c.r >= 0.68f && c.g <= 0.50f && c.b <= 0.56f && (c.r - c.g) >= 0.32f && (c.b - c.g) <= 0.15f;
        }

        private static bool IsWarningAmber(Color c)
        {
            return c.r >= 0.55f && c.g >= 0.30f && c.g <= 0.86f && c.b <= 0.42f && (c.r - c.g) >= 0.08f && (c.g - c.b) >= 0.14f;
        }

        private static bool TryMapSemanticTextColor(Color c, float lum, out Color mapped, out bool isPinkAccent)
        {
            isPinkAccent = false;
            if (IsDangerRed(c))
            {
                mapped = TextDanger;
                return true;
            }
            if (IsWarningAmber(c))
            {
                mapped = TextWarning;
                return true;
            }
            // Positive green (matches XingShuUITheme.Positive (0.02, 0.44, 0.32) and brighter greens)
            if (c.g >= 0.40f && c.g >= c.r + 0.14f && c.g >= c.b + 0.08f)
            {
                mapped = AccentMint;
                return true;
            }
            // Vivid pink / rose accent (matches XingShuUITheme.NumericAccent (0.87, 0.04, 0.43) & Pink)
            if (c.r >= 0.72f && c.b >= 0.36f && c.g <= 0.42f)
            {
                mapped = TextPinkAccent;
                isPinkAccent = true;
                return true;
            }
            // Neutral muted/secondary ink from Vanilla theme (SecondaryText lum ~0.34, MutedText lum ~0.45)
            float chroma = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            if (chroma <= 0.14f && lum >= 0.28f && lum <= 0.64f)
            {
                mapped = lum >= 0.42f ? TextMuted : TextSecondary;
                return true;
            }
            mapped = default;
            return false;
        }

        private static void ApplySprite(Image img, Sprite sprite, Image.Type type, bool preserveAspect)
        {
            if (img.sprite != sprite) img.sprite = sprite;
            if (img.type != type) img.type = type;
            if (img.preserveAspect != preserveAspect) img.preserveAspect = preserveAspect;
            if (img.color != Color.white) img.color = Color.white;
        }
    }

    /// <summary>
    /// Built-in Core Engine &amp; Plugin Manager page (Tab 23, available in BOTH Native &amp; Glass skins)
    /// showing active XingShu Core Engine status, HybridCLR dynamic assembly slot budget,
    /// external DLL plugins with live hot-reload / instant toggle / hot-uninstall, and
    /// in-game XingShu Workshop online plugin discovery &amp; one-click hot-update.
    /// </summary>
    internal sealed class XingShuPluginHubView
    {
        private readonly GameObject _root;
        private readonly Action _onSwitchStyle;
        private Text _pluginSummaryText;
        private Text _actionStatusText;
        private GameObject _content;
        private int _lastPageCount = -1;
        private int _lastEngineRevision = -1;
        private int _lastUpdaterRevision = -1;
        private int _lastCoreUpdaterRevision = -1;
        private int _lastActiveModCount = -1;
#if XINGSHU_ANDROID_PREVIEW
        private bool _showOfficialModulesPanel;
#endif
        private Text _androidCoreStatusText;
        private string _localStatusBanner = string.Empty;
        private string _pendingUninstallPath = string.Empty;
        private float _lastProgressTick;

        internal GameObject Root => _root;

        internal XingShuPluginHubView(Transform parent, Action onSwitchStyle)
        {
            _onSwitchStyle = onSwitchStyle;
            _root = XingShuUIFactory.CreateUIObject("Page_PluginHub", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "PluginHubScroll", out _content);

            bool darkSurface = XingShuGlassSkin.IsDarkSurfaceActive;
            Color primary = darkSurface ? XingShuGlassSkin.TextPrimary : XingShuUITheme.PrimaryText;
            Color secondary = darkSurface ? XingShuGlassSkin.TextSecondary : XingShuUITheme.SecondaryText;
            Color accent = darkSurface ? XingShuGlassSkin.AccentMint : new Color(0.10f, 0.56f, 0.36f, 1f);

            GameObject hero = XingShuViewCardHelper.CreateCardContainer(_content, "Card_GlassFrameworkHeader", 216f, featureHeader: true);
            Text title = XingShuUIFactory.CreateText(hero, "Title", $"星枢核心框架引擎 v{XingShuPluginEngine.EngineVersion}  ·  局内热载宿主 (API v{XingShuPluginEngine.ApiVersion})", 18, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(680f, 28f));

            Text desc = XingShuUIFactory.CreateText(
                hero,
                "Description",
                "支持社区第三方 C# 插件（xingshu/plugins/）局内免重启热扫描、即时启停、热卸载与星枢工坊在线热安装/热更新；内置 HybridCLR 槽位安全账本与事务化回滚。",
                12,
                secondary,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 42f, 38f, 40f);

            _pluginSummaryText = XingShuUIFactory.CreateText(hero, "Status", "", 12, accent, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_pluginSummaryText.rectTransform, 84f, 38f, 40f);

            _actionStatusText = XingShuUIFactory.CreateText(hero, "ActionStatus", XingShuPluginHotUpdater.StatusMessage, 12, primary, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_actionStatusText.rectTransform, 124f, 26f, 40f);

            // Clean horizontal action bar inside header card
            GameObject btnRow = XingShuUIFactory.CreateUIObject("HeaderActionRow", hero);
            RectTransform rowRt = btnRow.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(1f, 1f);
            rowRt.pivot = new Vector2(0.5f, 1f);
            rowRt.anchoredPosition = new Vector2(0f, -162f);
            rowRt.sizeDelta = new Vector2(-40f, 36f);
            HorizontalLayoutGroup hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            XingShuViewCardHelper.CreateActionButton(btnRow, "RescanHotLoad", "扫描热加载", () =>
            {
                _pendingUninstallPath = string.Empty;
                bool modsChanged = XingShuRuntime.Utilities.UtilityRuntime.ReloadAndMountOfficialModules();
                string extMsg = XingShuPluginEngine.RescanAndHotReloadAll();
                _localStatusBanner = modsChanged
                    ? ($"官方模块已同步（{LauncherModules.GetActiveModuleIds().Length} 项）；" + extMsg)
                    : extMsg;
                RebuildMountedPluginCards();
            }, 136f, 34f, 13);

            XingShuViewCardHelper.CreateActionButton(btnRow, "CheckWorkshop", "检查工坊插件", () =>
            {
                _pendingUninstallPath = string.Empty;
                _localStatusBanner = string.Empty;
                if (!XingShuPluginHotUpdater.RefreshCatalog())
                    _localStatusBanner = "正在执行工坊任务，请稍候…";
                RefreshActionStatusLine();
            }, 148f, 34f, 13);

            // The new window has the styles on its own page.
            string styleBtnLabel = "切换" + XingShuUICenter.NextStyleLabel(XingShuUICenter.CenterStyle);
            if (_onSwitchStyle != null) XingShuViewCardHelper.CreateActionButton(btnRow, "SwitchSkinStyle", styleBtnLabel, () => _onSwitchStyle?.Invoke(), 144f, 34f, 13);

            RebuildMountedPluginCards();
        }

        private void RefreshActionStatusLine()
        {
            if (_actionStatusText == null) return;
            if (XingShuPluginHotUpdater.IsBusy && !string.IsNullOrEmpty(XingShuPluginHotUpdater.ActiveInstallModId))
            {
                int pct = Mathf.RoundToInt(XingShuPluginHotUpdater.DownloadProgress * 100f);
                _actionStatusText.text = $"{XingShuPluginHotUpdater.StatusMessage} ({pct}%)";
            }
            else if (!string.IsNullOrEmpty(_localStatusBanner))
            {
                _actionStatusText.text = _localStatusBanner;
            }
            else
            {
                _actionStatusText.text = XingShuPluginHotUpdater.StatusMessage;
            }
        }

        private void RebuildMountedPluginCards()
        {
            IXingShuExternalPage[] pages = XingShuCenterPluginHost.GetPagesSnapshot();
            XingShuPluginRecord[] dlls = XingShuPluginEngine.GetExternalPluginSnapshot();
            XingShuWorkshopPluginItem[] remoteItems = XingShuPluginHotUpdater.GetCatalogSnapshot();
            string[] activeMods = LauncherModules.GetActiveModuleIds();
            _lastPageCount = pages.Length;
            _lastEngineRevision = XingShuPluginEngine.Revision;
            _lastUpdaterRevision = XingShuPluginHotUpdater.Revision;
            _lastCoreUpdaterRevision = AndroidCoreHotUpdater.Revision;
            _lastActiveModCount = activeMods.Length;
            _androidCoreStatusText = null;

            bool darkSurface = XingShuGlassSkin.IsDarkSurfaceActive;
            Color primary = darkSurface ? XingShuGlassSkin.TextPrimary : XingShuUITheme.PrimaryText;
            Color secondary = darkSurface ? XingShuGlassSkin.TextSecondary : XingShuUITheme.SecondaryText;

            if (_pluginSummaryText != null)
            {
                XingShuPluginEngine.GetLoadBudgetStats(out int usedSlots, out int maxSlots);
                string activePart = LauncherModules.TotalCatalogModuleCount > 0
                    ? $"官方模块：{activeMods.Length}/{LauncherModules.TotalCatalogModuleCount}"
                    : "运行模式：全量开发";
                string probeWarn = string.IsNullOrEmpty(LauncherModules.LastProbeError)
                    ? ""
                    : $"  ·  诊断：{LauncherModules.LastProbeError}";
                string dirShown = !string.IsNullOrEmpty(LauncherModules.ActivePluginsDirectory)
                    ? LauncherModules.ActivePluginsDirectory
                    : XingShuPluginEngine.PluginsDirectory;
                _pluginSummaryText.text = $"{activePart}  ·  外部插件：{dlls.Length}  ·  外部页：{pages.Length}  ·  热载槽位：{usedSlots}/{maxSlots}\n运行时：{XingShuRuntimeHost.RuntimeVersion}  ·  目录：{dirShown}{probeWarn}";
            }
            RefreshActionStatusLine();

            if (_content == null) return;
            for (int i = _content.transform.childCount - 1; i >= 1; i--)
            {
                UnityEngine.Object.Destroy(_content.transform.GetChild(i).gameObject);
            }

#if XINGSHU_ANDROID_PREVIEW
            BuildAndroidCoreSelfUpdateCards(primary, secondary);
#endif

            // 1. Installed External DLL Plugins discovered in xingshu/plugins/
            if (dlls.Length > 0)
            {
                for (int i = 0; i < dlls.Length; i++)
                {
                    XingShuPluginRecord rec = dlls[i];
                    GameObject card = XingShuViewCardHelper.CreateCardContainer(_content, "Card_Dll_" + i, 146f);
                    string stateLabel;
                    switch (rec.State)
                    {
                        case XingShuPluginState.Loaded: stateLabel = "运行中"; break;
                        case XingShuPluginState.Disabled: stateLabel = rec.IsLegacyEntry ? "重启后停用" : "已停用"; break;
                        case XingShuPluginState.PendingRestart:
                            stateLabel = string.IsNullOrEmpty(rec.PendingVersion) ? "已更新 · 重启生效" : $"已更新 v{rec.PendingVersion} · 重启生效";
                            break;
                        case XingShuPluginState.Stopped: stateLabel = "没有运行"; break;
                        default: stateLabel = "加载异常（已隔离）"; break;
                    }

                    Text t = XingShuUIFactory.CreateText(card, "Title", $"{rec.Name} v{rec.Version}  [{stateLabel}]", 15, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
                    XingShuViewCardHelper.PlaceStretchTop(t.rectTransform, 12f, 24f, 40f);

                    string asmPart = string.IsNullOrEmpty(rec.AssemblyName) ? "" : $"  ·  程序集：{rec.AssemblyName}";
                    string detail = $"作者：{rec.Author}  ·  分类：{rec.Category}{asmPart}";
                    if (!string.IsNullOrEmpty(rec.ErrorMessage))
                    {
                        detail += "\n异常：" + rec.ErrorMessage;
                    }
                    else if (!string.IsNullOrEmpty(rec.StatusNote) && (rec.State == XingShuPluginState.PendingRestart || rec.State == XingShuPluginState.Stopped || rec.IsLegacyEntry))
                    {
                        detail += "\n提示：" + rec.StatusNote;
                    }
                    else if (!string.IsNullOrEmpty(rec.Description))
                    {
                        detail += "\n" + rec.Description;
                    }
                    Text d = XingShuUIFactory.CreateText(card, "Description", detail, 12, secondary, TextAnchor.UpperLeft);
                    XingShuViewCardHelper.PlaceStretchTop(d.rectTransform, 38f, 52f, 40f);

                    // Action row at bottom of card
                    GameObject row = XingShuUIFactory.CreateUIObject("DllActions_" + i, card);
                    RectTransform rowRt = row.GetComponent<RectTransform>();
                    rowRt.anchorMin = new Vector2(0f, 1f);
                    rowRt.anchorMax = new Vector2(1f, 1f);
                    rowRt.pivot = new Vector2(0.5f, 1f);
                    rowRt.anchoredPosition = new Vector2(0f, -98f);
                    rowRt.sizeDelta = new Vector2(-40f, 34f);
                    HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
                    hlg.spacing = 8f;
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = true;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;

                    string capturedPath = rec.FilePath;
                    bool currentlyDisabled = rec.State == XingShuPluginState.Disabled;

                    // Hot-reload button
                    if (!currentlyDisabled && !rec.IsLegacyEntry && rec.State != XingShuPluginState.Stopped)
                    {
                        XingShuViewCardHelper.CreateActionButton(row, "ReloadDll_" + i, "热重载", () =>
                        {
                            _pendingUninstallPath = string.Empty;
                            XingShuPluginEngine.HotReloadPlugin(capturedPath, forceRestart: true, out string msg);
                            _localStatusBanner = msg;
                            RebuildMountedPluginCards();
                        }, 88f, 30f, 12);
                    }

                    // Instant disable / enable button
                    string toggleText = rec.IsLegacyEntry ? (currentlyDisabled ? "取消停用" : "重启后停用")
                        : (currentlyDisabled ? "即时启用" : "即时停用");
                    XingShuViewCardHelper.CreateActionButton(row, "ToggleDll_" + i, toggleText, () =>
                    {
                        _pendingUninstallPath = string.Empty;
                        XingShuPluginEngine.HotSetPluginDisabled(capturedPath, !currentlyDisabled, out string msg);
                        _localStatusBanner = msg;
                        RebuildMountedPluginCards();
                    }, 98f, 30f, 12);

                    // Check if Workshop catalog has an update for this plugin
                    XingShuWorkshopPluginItem matchedRemote = null;
                    for (int r = 0; r < remoteItems.Length; r++)
                    {
                        XingShuPluginRecord m = XingShuPluginHotUpdater.MatchInstalledRecord(remoteItems[r], new[] { rec });
                        if (m != null)
                        {
                            matchedRemote = remoteItems[r];
                            break;
                        }
                    }
                    if (matchedRemote != null && XingShuPluginMetadata.CompareVersions(rec.Version, matchedRemote.Version) < 0)
                    {
                        XingShuWorkshopPluginItem capturedRemote = matchedRemote;
                        string updateText = rec.IsLegacyEntry ? $"更新后重启 v{capturedRemote.Version}" : $"热更新 v{capturedRemote.Version}";
                        XingShuViewCardHelper.CreateActionButton(row, "UpdateDll_" + i, updateText, () =>
                        {
                            _pendingUninstallPath = string.Empty;
                            _localStatusBanner = string.Empty;
                            XingShuPluginHotUpdater.StartInstallOrUpdate(capturedRemote);
                            RefreshActionStatusLine();
                        }, 132f, 30f, 12);
                    }

                    // Two-tap safe hot-uninstall button
                    if (rec.IsLegacyEntry) continue;
                    bool awaitingConfirm = string.Equals(_pendingUninstallPath, capturedPath, StringComparison.OrdinalIgnoreCase);
                    XingShuViewCardHelper.CreateActionButton(row, "UninstallDll_" + i, awaitingConfirm ? "确认卸载" : "热卸载", () =>
                    {
                        if (!string.Equals(_pendingUninstallPath, capturedPath, StringComparison.OrdinalIgnoreCase))
                        {
                            _pendingUninstallPath = capturedPath;
                            _localStatusBanner = $"再次点击「确认卸载」将立即停止并移除 {rec.Name}。";
                            RebuildMountedPluginCards();
                            return;
                        }
                        _pendingUninstallPath = string.Empty;
                        XingShuPluginEngine.HotUninstallPlugin(capturedPath, out string msg);
                        _localStatusBanner = msg;
                        RebuildMountedPluginCards();
                    }, 92f, 30f, 12);
                }
            }

            // 2. Online Workshop Community Plugins (in-game one-click install / hot-update)
            if (remoteItems.Length > 0)
            {
                for (int i = 0; i < remoteItems.Length; i++)
                {
                    XingShuWorkshopPluginItem item = remoteItems[i];
                    XingShuPluginRecord installed = XingShuPluginHotUpdater.MatchInstalledRecord(item, dlls);
                    bool isInstalled = installed != null;
                    bool hasUpdate = isInstalled && XingShuPluginMetadata.CompareVersions(installed.Version, item.Version) < 0;
                    bool isDownloadingThis = XingShuPluginHotUpdater.IsBusy
                        && string.Equals(XingShuPluginHotUpdater.ActiveInstallModId, item.Id, StringComparison.OrdinalIgnoreCase);

                    string badge = isInstalled
                        ? (hasUpdate ? $"工坊有更新 · v{installed.Version} → v{item.Version}" : $"工坊已同步 · 已装 v{installed.Version}")
                        : "星枢工坊 · 未安装";
                    string sizeLabel = item.SizeBytes > 0 ? $"  ·  {item.SizeBytes / 1048576f:F1} MB" : "";

                    GameObject card = XingShuViewCardHelper.CreateCardContainer(_content, "Card_Workshop_" + i, 126f);
                    Text t = XingShuUIFactory.CreateText(card, "Title", $"{item.Name} v{item.Version}  [{badge}]", 15, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
                    t.horizontalOverflow = HorizontalWrapMode.Wrap;
                    t.verticalOverflow = VerticalWrapMode.Truncate;
                    t.rectTransform.anchorMin = new Vector2(0f, 1f);
                    t.rectTransform.anchorMax = new Vector2(1f, 1f);
                    t.rectTransform.pivot = new Vector2(0f, 1f);
                    t.rectTransform.offsetMin = new Vector2(20f, -38f);
                    t.rectTransform.offsetMax = new Vector2(-168f, -10f);

                    Text d = XingShuUIFactory.CreateText(
                        card,
                        "Description",
                        $"作者：{item.Author}{sizeLabel}\n{item.Description}",
                        12,
                        secondary,
                        TextAnchor.UpperLeft);
                    d.horizontalOverflow = HorizontalWrapMode.Wrap;
                    d.verticalOverflow = VerticalWrapMode.Truncate;
                    d.rectTransform.anchorMin = new Vector2(0f, 1f);
                    d.rectTransform.anchorMax = new Vector2(1f, 1f);
                    d.rectTransform.pivot = new Vector2(0f, 1f);
                    d.rectTransform.offsetMin = new Vector2(20f, -114f);
                    d.rectTransform.offsetMax = new Vector2(-168f, -42f);

                    string btnText = isDownloadingThis
                        ? "下载中…"
                        : (hasUpdate ? "局内热更新" : (isInstalled ? "重新热装" : "局内一键安装"));
                    XingShuWorkshopPluginItem capturedItem = item;
                    Button actBtn = XingShuViewCardHelper.CreateActionButton(card, "InstallWs_" + i, btnText, () =>
                    {
                        if (XingShuPluginHotUpdater.IsBusy)
                        {
                            _localStatusBanner = "当前已有下载任务进行中，请稍候…";
                            RefreshActionStatusLine();
                            return;
                        }
                        _pendingUninstallPath = string.Empty;
                        _localStatusBanner = string.Empty;
                        XingShuPluginHotUpdater.StartInstallOrUpdate(capturedItem);
                        RebuildMountedPluginCards();
                    }, 126f, 34f, 12);
                    XingShuViewCardHelper.PlaceTopRight(actBtn.GetComponent<RectTransform>(), new Vector2(-20f, -38f), new Vector2(126f, 34f));
                }
            }

            // 3. Registered external UI pages
            for (int i = 0; i < pages.Length; i++)
            {
                IXingShuExternalPage p = pages[i];
                GameObject card = XingShuViewCardHelper.CreateCardContainer(_content, "Card_Ext_" + p.Id, 86f);
                Text t = XingShuUIFactory.CreateText(card, "Title", $"外部设置页：{p.Title}  ({p.Category})", 15, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
                XingShuViewCardHelper.PlaceTopLeft(t.rectTransform, new Vector2(20f, -12f), new Vector2(560f, 24f));

                Text s = XingShuUIFactory.CreateText(card, "Description", string.IsNullOrEmpty(p.Subtitle) ? $"标识：{p.Id} · 排序：{p.Order}" : p.Subtitle, 12, secondary, TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceStretchTop(s.rectTransform, 42f, 30f, 40f);
            }

            // 4. SDK & Hot-Swap integration guide card
            GameObject guide = XingShuViewCardHelper.CreateCardContainer(_content, "Card_PluginSdkHint", 204f);
            Text gTitle = XingShuUIFactory.CreateText(guide, "Title", "第三方插件接入与免重启热替换规范（PC & 安卓/鸿蒙通用）", 16, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceStretchTop(gTitle.rectTransform, 12f, 24f, 40f);

            Text gDesc = XingShuUIFactory.CreateText(
                guide,
                "Description",
                "1. 插件放进 xingshu/plugins/<插件目录>/（零 P/Invoke 即双端通用），局内点「扫描热加载」或「检查工坊插件」即可免重启装载；\n" +
                "2. 实现 IXingShuPlugin 接口即可获得引擎自动作用域回收（停用/热替换自动释放组件、设置页、悬浮球按钮与徽章）；\n" +
                "3. 若希望版本升级时免重启秒级热替换：请为新版 DLL 编译唯一 AssemblyName 并通过 plugin.json 指向 hotpatches/<新版>.dll（同名程序集更新将安全落盘并标记重启生效）；\n" +
                    "4. 旧式静态 Install 需重启才能停用。迁移时将 Install(host) 的初始化放入 Initialize(context)，改用 context.HostObject，在 Shutdown 中清理自行创建的资源。",
                12,
                secondary,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(gDesc.rectTransform, 42f, 150f, 40f);

            XingShuGlassSkin.RestyleActivePage(_root);
        }

        internal void UpdateSync()
        {
            IXingShuExternalPage[] pages = XingShuCenterPluginHost.GetPagesSnapshot();
            string[] activeMods = LauncherModules.GetActiveModuleIds();
            if (pages.Length != _lastPageCount
                || XingShuPluginEngine.Revision != _lastEngineRevision
                || XingShuPluginHotUpdater.Revision != _lastUpdaterRevision
                || AndroidCoreHotUpdater.Revision != _lastCoreUpdaterRevision
                || activeMods.Length != _lastActiveModCount)
            {
                RebuildMountedPluginCards();
            }
            else if ((XingShuPluginHotUpdater.IsBusy || AndroidCoreHotUpdater.IsDownloading) && Time.unscaledTime - _lastProgressTick >= 0.15f)
            {
                _lastProgressTick = Time.unscaledTime;
                RefreshActionStatusLine();
                RefreshAndroidCoreStatusLine();
            }
        }

        private void RefreshAndroidCoreStatusLine()
        {
            if (_androidCoreStatusText == null) return;
            if (AndroidCoreHotUpdater.IsDownloading)
            {
                int pct = Mathf.RoundToInt(AndroidCoreHotUpdater.DownloadProgress * 100f);
                _androidCoreStatusText.text = $"{AndroidCoreHotUpdater.StatusMessage} ({pct}%)";
            }
            else
            {
                _androidCoreStatusText.text = AndroidCoreHotUpdater.StatusMessage;
            }
        }

#if XINGSHU_ANDROID_PREVIEW
        private void BuildAndroidCoreSelfUpdateCards(Color primary, Color secondary)
        {
            AndroidCoreManifest remote = AndroidCoreHotUpdater.LatestManifest;
            string localShort = AndroidCoreHotUpdaterCore.ShortVersionLabel(XingShuRuntimeHost.RuntimeVersion);
            string remoteShort = remote != null ? AndroidCoreHotUpdaterCore.ShortVersionLabel(remote.RuntimeVersion) : "未检测";
            string stateBadge;
            switch (AndroidCoreHotUpdater.State)
            {
                case AndroidCoreUpdateState.UpdateAvailable: stateBadge = $"发现新版 {remoteShort}"; break;
                case AndroidCoreUpdateState.PendingRestart: stateBadge = "已更新 · 重启游戏生效"; break;
                case AndroidCoreUpdateState.UpToDate: stateBadge = "已是最新"; break;
                case AndroidCoreUpdateState.IncompatibleGameVersion: stateBadge = "等待适配新版游戏"; break;
                case AndroidCoreUpdateState.UnknownBundleConflict: stateBadge = "文件指纹冲突 · 已暂停"; break;
                default: stateBadge = AndroidCoreHotUpdater.IsBusy ? "检测中…" : "待检查"; break;
            }

            GameObject coreCard = XingShuViewCardHelper.CreateCardContainer(_content, "Card_AndroidCoreSelfUpdate", 184f);
            Text cTitle = XingShuUIFactory.CreateText(coreCard, "Title", $"安卓核心局内热更新（免启动器 / 免权限）  [{stateBadge}]", 16, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceStretchTop(cTitle.rectTransform, 12f, 26f, 40f);

            Text cInfo = XingShuUIFactory.CreateText(coreCard, "CoreMeta",
                $"当前运行：{XingShuRuntimeHost.RuntimeVersion} ({localShort})  ·  远端最新：{(remote != null ? remote.RuntimeVersion : "尚未获取")}\n游戏进程自带读写自身数据目录权限，更新完直接重启游戏即可生效，无需重新开 Shizuku 或无线调试。",
                12, secondary, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(cInfo.rectTransform, 42f, 40f, 40f);

            _androidCoreStatusText = XingShuUIFactory.CreateText(coreCard, "CoreStatus", "", 12,
                AndroidCoreHotUpdater.HasUpdateAvailable || AndroidCoreHotUpdater.IsPendingRestart
                    ? XingShuUITheme.Positive
                    : primary,
                TextAnchor.UpperLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceStretchTop(_androidCoreStatusText.rectTransform, 86f, 36f, 40f);
            RefreshAndroidCoreStatusLine();

            GameObject btnRow = XingShuUIFactory.CreateUIObject("CoreUpdateActions", coreCard);
            RectTransform rowRt = btnRow.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(1f, 1f);
            rowRt.pivot = new Vector2(0.5f, 1f);
            rowRt.anchoredPosition = new Vector2(0f, -132f);
            rowRt.sizeDelta = new Vector2(-40f, 36f);
            HorizontalLayoutGroup hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            XingShuViewCardHelper.CreateActionButton(btnRow, "CheckAndroidCore", AndroidCoreHotUpdater.IsBusy ? "检测/下载中…" : "检查核心更新", () =>
            {
                AndroidCoreHotUpdater.CheckNow(userInitiated: true);
                RebuildMountedPluginCards();
            }, 136f, 34f, 13);

            if (AndroidCoreHotUpdater.HasUpdateAvailable && !AndroidCoreHotUpdater.IsBusy)
            {
                Button hotBtn = XingShuViewCardHelper.CreateActionButton(btnRow, "ApplyAndroidCore", $"局内一键热更新 ({remoteShort})", () =>
                {
                    AndroidCoreHotUpdater.StartHotUpdate();
                    RebuildMountedPluginCards();
                }, 196f, 34f, 13);
                XingShuHandOrganizerView.StylePresetButton(hotBtn, true);
            }

            string toggleModsLabel = _showOfficialModulesPanel
                ? "收起官方模块开关"
                : $"局内开关官方模块 ({LauncherModules.GetActiveModuleIds().Length}/{LauncherModules.TotalCatalogModuleCount})";
            XingShuViewCardHelper.CreateActionButton(btnRow, "ToggleAndroidOfficialMods", toggleModsLabel, () =>
            {
                _showOfficialModulesPanel = !_showOfficialModulesPanel;
                RebuildMountedPluginCards();
            }, 214f, 34f, 13);

            if (_showOfficialModulesPanel)
            {
                BuildAndroidOfficialModulesCard(primary, secondary);
            }
        }

        private void BuildAndroidOfficialModulesCard(Color primary, Color secondary)
        {
            var specs = AndroidCoreHotUpdater.GetRemoteOfficialModules();
            var rows = new List<(string Id, string Name, string Group)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < specs.Length; i++)
            {
                if (specs[i] != null && !string.IsNullOrEmpty(specs[i].Id) && seen.Add(specs[i].Id))
                {
                    rows.Add((specs[i].Id, string.IsNullOrEmpty(specs[i].Name) ? specs[i].Id : specs[i].Name, specs[i].Group ?? ""));
                }
            }
            if (rows.Count == 0)
            {
#if XINGSHU_MODULAR_LAUNCHER
                for (int i = 0; i < LauncherModuleCatalog.Modules.Length; i++)
                {
                    string[] mod = LauncherModuleCatalog.Modules[i];
                    if (mod != null && mod.Length > 0 && seen.Add(mod[0]))
                    {
                        rows.Add((mod[0], mod[0], ""));
                    }
                }
#endif
            }

            float rowH = 38f;
            float cardH = 82f + rows.Count * rowH;
            GameObject modCard = XingShuViewCardHelper.CreateCardContainer(_content, "Card_AndroidOfficialModules", cardH);
            Text mTitle = XingShuUIFactory.CreateText(modCard, "Title", "官方功能模块局内开关（新开启即时生效，关闭后重启停用）", 15, primary, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceStretchTop(mTitle.rectTransform, 12f, 24f, 40f);
            Text mTip = XingShuUIFactory.CreateText(modCard, "Description",
                "直接读写本游戏目录 xingshu/plugins/*.module；新版新增模块（如「更详细的进战数据」）无需再开手机启动器即可在此开启。",
                12, secondary, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(mTip.rectTransform, 38f, 32f, 40f);

            for (int i = 0; i < rows.Count; i++)
            {
                var item = rows[i];
                bool active = LauncherModules.IsModuleActive(item.Id);
                float y = 76f + i * rowH;
                string labelText = string.IsNullOrEmpty(item.Group) ? $"{item.Name} ({item.Id})" : $"[{item.Group}] {item.Name}";
                Text lbl = XingShuUIFactory.CreateText(modCard, "ModName_" + i, labelText, 13, primary, TextAnchor.MiddleLeft, active ? FontStyle.Bold : FontStyle.Normal);
                XingShuViewCardHelper.PlaceTopLeft(lbl.rectTransform, new Vector2(20f, -y), new Vector2(420f, 32f));

                string capturedId = item.Id;
                bool capturedActive = active;
                Button btn = XingShuViewCardHelper.CreateActionButton(modCard, "ModToggle_" + i, capturedActive ? "已开启 · 点击关闭" : "未开启 · 点击启用", () =>
                {
                    AndroidCoreHotUpdater.ToggleOfficialModuleInGame(capturedId, !capturedActive, out string msg);
                    _localStatusBanner = msg;
                    RebuildMountedPluginCards();
                }, 152f, 30f, 12);
                XingShuViewCardHelper.PlaceTopRight(btn.GetComponent<RectTransform>(), new Vector2(-20f, -y - 1f), new Vector2(152f, 30f));
                XingShuHandOrganizerView.StylePresetButton(btn, capturedActive);
            }
        }
#endif
    }
}
