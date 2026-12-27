using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Refined procedural high-DPI Vanilla UI skin (CenterStyle = 0) for XingShu Function Center.
    /// Preserves the signature Astral Party Setting identity (deep charcoal shell, clean porcelain cards,
    /// Star-Gold active tabs, Astral Rose-Pink interactive accents) while eliminating stretched native
    /// button gradients, invisible white-on-white slider rails, harsh diagonal bleed, and muddy outlines.
    /// Pure UnityEngine.UI procedural SDF sprites — identical across PC and Android/HarmonyOS.
    /// </summary>
    internal static class XingShuVanillaSkin
    {
        // Core refined Astral palette
        internal static readonly Color BackdropDim = new Color(0.05f, 0.06f, 0.11f, 0.52f);
        internal static readonly Color ShellFill = new Color(0.110f, 0.125f, 0.173f, 0.97f);
        internal static readonly Color ShellBorder = new Color(0.245f, 0.278f, 0.376f, 0.92f);
        internal static readonly Color RailFill = new Color(0.137f, 0.157f, 0.216f, 0.98f);
        internal static readonly Color RailBorder = new Color(0.220f, 0.251f, 0.345f, 0.85f);
        internal static readonly Color HeaderFill = new Color(0.153f, 0.176f, 0.243f, 0.98f);
        internal static readonly Color HeaderBorder = new Color(0.255f, 0.290f, 0.392f, 0.85f);
        internal static readonly Color FooterFill = new Color(0.094f, 0.106f, 0.149f, 0.96f);
        internal static readonly Color FooterBorder = new Color(0.200f, 0.227f, 0.314f, 0.78f);

        internal static readonly Color CardFill = new Color(0.973f, 0.978f, 0.992f, 0.99f);
        internal static readonly Color CardBorder = new Color(0.812f, 0.847f, 0.910f, 1f);
        internal static readonly Color CardAccentFill = new Color(0.933f, 0.953f, 0.992f, 0.99f);
        internal static readonly Color CardAccentBorder = new Color(0.718f, 0.784f, 0.902f, 1f);
        internal static readonly Color CardShadow = new Color(0.05f, 0.07f, 0.13f, 0.18f);

        internal static readonly Color StarGold = new Color(1.000f, 0.776f, 0.165f, 1f);
        internal static readonly Color StarGoldRim = new Color(1.000f, 0.910f, 0.560f, 1f);
        internal static readonly Color RosePink = new Color(0.910f, 0.149f, 0.455f, 1f);
        internal static readonly Color RosePinkRim = new Color(1.000f, 0.510f, 0.710f, 0.78f);
        internal static readonly Color CloseCrimson = new Color(0.843f, 0.165f, 0.345f, 1f);
        internal static readonly Color CloseCrimsonRim = new Color(1.000f, 0.520f, 0.620f, 0.65f);

        internal static readonly Color TabNormalFill = new Color(0.180f, 0.204f, 0.278f, 0.96f);
        internal static readonly Color TabNormalBorder = new Color(0.265f, 0.298f, 0.400f, 0.78f);
        internal static readonly Color TabHoverFill = new Color(0.255f, 0.196f, 0.306f, 0.98f);
        internal static readonly Color TabHoverBorder = new Color(0.910f, 0.180f, 0.470f, 0.68f);

        internal static readonly Color ButtonFill = new Color(0.918f, 0.937f, 0.969f, 1f);
        internal static readonly Color ButtonBorder = new Color(0.761f, 0.808f, 0.886f, 1f);
        internal static readonly Color ButtonDarkFill = new Color(0.204f, 0.235f, 0.322f, 0.98f);
        internal static readonly Color ButtonDarkBorder = new Color(0.310f, 0.353f, 0.471f, 0.88f);
        internal static readonly Color InputFill = new Color(1f, 1f, 1f, 1f);
        internal static readonly Color InputBorder = new Color(0.714f, 0.769f, 0.863f, 1f);

        internal static readonly Color SliderTrackFill = new Color(0.831f, 0.867f, 0.925f, 1f);
        internal static readonly Color SliderTrackBorder = new Color(0.694f, 0.749f, 0.839f, 1f);
        internal static readonly Color ToggleBgFill = new Color(0.906f, 0.929f, 0.969f, 1f);
        internal static readonly Color ToggleBgBorder = new Color(0.608f, 0.667f, 0.776f, 1f);

        internal static readonly Color TextOnDark = new Color(0.955f, 0.968f, 0.996f, 1f);
        internal static readonly Color TextOnDarkSoft = new Color(0.745f, 0.784f, 0.875f, 1f);
        internal static readonly Color TextOnGold = new Color(0.106f, 0.114f, 0.165f, 1f);
        internal static readonly Color TextPrimary = new Color(0.118f, 0.133f, 0.192f, 1f);
        internal static readonly Color TextSecondary = new Color(0.325f, 0.357f, 0.443f, 1f);
        internal static readonly Color TextMuted = new Color(0.455f, 0.490f, 0.576f, 1f);

        private static Sprite _shellSprite;
        private static Sprite _railSprite;
        private static Sprite _headerBarSprite;
        private static Sprite _footerBarSprite;
        private static Sprite _titleTagSprite;
        private static Sprite _tabNormalSprite;
        private static Sprite _tabHoverSprite;
        private static Sprite _tabSelectedSprite;
        private static Sprite _cardSprite;
        private static Sprite _cardAccentSprite;
        private static Sprite _buttonSprite;
        private static Sprite _buttonAccentSprite;
        private static Sprite _buttonDarkSprite;
        private static Sprite _buttonCloseSprite;
        private static Sprite _inputSprite;
        private static Sprite _sliderTrackSprite;
        private static Sprite _sliderFillSprite;
        private static Sprite _sliderHandleSprite;
        private static Sprite _toggleBgSprite;
        private static Sprite _toggleCheckSprite;
        private static Sprite _pillBadgeSprite;
        private static Sprite _darkPillBadgeSprite;
        private static Sprite _scrollbarTrackSprite;
        private static Sprite _scrollbarHandleSprite;

        private sealed class CachedNodes
        {
            internal int ChildCount;
            internal float NextScanAt;
            internal Image[] Images;
            internal Text[] Texts;
        }

        private static readonly Dictionary<int, CachedNodes> _pageNodeCache = new Dictionary<int, CachedNodes>();

        internal static bool IsActive => XingShuUICenter.CenterStyle == 0;

        internal static Sprite ShellSprite => _shellSprite ?? (_shellSprite = XingShuGlassSkin.GetRoundedPanelSprite(20, ShellFill, ShellBorder, 1.5f));
        internal static Sprite RailSprite => _railSprite ?? (_railSprite = XingShuGlassSkin.GetRoundedPanelSprite(16, RailFill, RailBorder, 1.2f));
        internal static Sprite HeaderBarSprite => _headerBarSprite ?? (_headerBarSprite = XingShuGlassSkin.GetRoundedPanelSprite(12, HeaderFill, HeaderBorder, 1.2f));
        internal static Sprite FooterBarSprite => _footerBarSprite ?? (_footerBarSprite = XingShuGlassSkin.GetRoundedPanelSprite(10, FooterFill, FooterBorder, 1.0f));
        internal static Sprite TitleTagSprite => _titleTagSprite ?? (_titleTagSprite = XingShuGlassSkin.GetRoundedPanelSprite(11, StarGold, StarGoldRim, 1.5f));
        internal static Sprite TabNormalSprite => _tabNormalSprite ?? (_tabNormalSprite = XingShuGlassSkin.GetRoundedPanelSprite(10, TabNormalFill, TabNormalBorder, 1.1f));
        internal static Sprite TabHoverSprite => _tabHoverSprite ?? (_tabHoverSprite = XingShuGlassSkin.GetRoundedPanelSprite(10, TabHoverFill, TabHoverBorder, 1.3f));
        internal static Sprite TabSelectedSprite => _tabSelectedSprite ?? (_tabSelectedSprite = XingShuGlassSkin.GetRoundedPanelSprite(10, StarGold, StarGoldRim, 1.4f));
        internal static Sprite CardSprite => _cardSprite ?? (_cardSprite = CreateElevatedCardSprite(12, CardFill, CardBorder, CardShadow));
        internal static Sprite CardAccentSprite => _cardAccentSprite ?? (_cardAccentSprite = CreateElevatedCardSprite(12, CardAccentFill, CardAccentBorder, CardShadow));
        internal static Sprite ButtonSprite => _buttonSprite ?? (_buttonSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, ButtonFill, ButtonBorder, 1.2f));
        internal static Sprite ButtonAccentSprite => _buttonAccentSprite ?? (_buttonAccentSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, RosePink, RosePinkRim, 1.3f));
        internal static Sprite ButtonDarkSprite => _buttonDarkSprite ?? (_buttonDarkSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, ButtonDarkFill, ButtonDarkBorder, 1.1f));
        internal static Sprite ButtonCloseSprite => _buttonCloseSprite ?? (_buttonCloseSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, CloseCrimson, CloseCrimsonRim, 1.2f));
        internal static Sprite InputSprite => _inputSprite ?? (_inputSprite = XingShuGlassSkin.GetRoundedPanelSprite(8, InputFill, InputBorder, 1.4f));
        internal static Sprite SliderTrackSprite => _sliderTrackSprite ?? (_sliderTrackSprite = XingShuGlassSkin.GetRoundedPanelSprite(7, SliderTrackFill, SliderTrackBorder, 1.2f));
        internal static Sprite SliderFillSprite => _sliderFillSprite ?? (_sliderFillSprite = XingShuGlassSkin.GetRoundedPanelSprite(7, RosePink, Color.clear, 1f));
        internal static Sprite SliderHandleSprite => _sliderHandleSprite ?? (_sliderHandleSprite = CreateStarMedallionKnobSprite());
        internal static Sprite ToggleBgSprite => _toggleBgSprite ?? (_toggleBgSprite = XingShuGlassSkin.GetRoundedPanelSprite(7, ToggleBgFill, ToggleBgBorder, 1.5f));
        internal static Sprite ToggleCheckSprite => _toggleCheckSprite ?? (_toggleCheckSprite = CreateToggleCheckSprite());
        internal static Sprite PillBadgeSprite => _pillBadgeSprite ?? (_pillBadgeSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, new Color(0.902f, 0.925f, 0.969f, 1f), new Color(0.733f, 0.784f, 0.878f, 1f), 1.1f));
        internal static Sprite DarkPillBadgeSprite => _darkPillBadgeSprite ?? (_darkPillBadgeSprite = XingShuGlassSkin.GetRoundedPanelSprite(9, new Color(0.145f, 0.169f, 0.235f, 0.96f), new Color(0.32f, 0.37f, 0.50f, 0.72f), 1.1f));
        internal static Sprite ScrollbarTrackSprite => _scrollbarTrackSprite ?? (_scrollbarTrackSprite = XingShuGlassSkin.GetRoundedPanelSprite(4, new Color(0.84f, 0.87f, 0.93f, 0.35f), Color.clear, 0.6f));
        internal static Sprite ScrollbarHandleSprite => _scrollbarHandleSprite ?? (_scrollbarHandleSprite = XingShuGlassSkin.GetRoundedPanelSprite(4, new Color(0.91f, 0.24f, 0.52f, 0.78f), Color.clear, 0.6f));

        internal static void InvalidateRestyleCache(GameObject pageRoot = null)
        {
            if (pageRoot == null)
            {
                _pageNodeCache.Clear();
                return;
            }
            _pageNodeCache.Remove(pageRoot.GetInstanceID());
        }

        internal static void ApplySelectableButton(Image img, Text txt, bool selected)
        {
            if (img != null)
            {
                ApplySprite(img, selected ? ButtonAccentSprite : ButtonSprite, Image.Type.Sliced, false);
            }
            if (txt != null)
            {
                txt.color = selected ? Color.white : TextPrimary;
                txt.fontStyle = selected ? FontStyle.Bold : txt.fontStyle;
                XingShuUITheme.ApplyCrispFont(txt, false);
            }
        }

        internal static void ApplyStatusBadge(Image bg, Text txt, Color vanillaBgColor, Color vanillaTextColor)
        {
            if (bg != null)
            {
                bg.sprite = DarkPillBadgeSprite;
                bg.type = Image.Type.Sliced;
                // Preserve semantic hue tint while giving crisp rounded pill geometry
                float lum = 0.299f * vanillaBgColor.r + 0.587f * vanillaBgColor.g + 0.114f * vanillaBgColor.b;
                bg.color = lum < 0.35f ? Color.white : vanillaBgColor;
            }
            if (txt != null)
            {
                txt.color = vanillaTextColor;
            }
        }

        internal static void RestylePage(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            InvalidateRestyleCache(pageRoot);
            RestyleInternal(pageRoot, forceRescan: true);
        }

        internal static void RestylePageFast(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            RestyleInternal(pageRoot, forceRescan: false);
        }

        private static void RestyleInternal(GameObject pageRoot, bool forceRescan)
        {
            int key = pageRoot.GetInstanceID();
            int childCount = pageRoot.transform.childCount;
            float now = Time.unscaledTime;

            if (!_pageNodeCache.TryGetValue(key, out CachedNodes nodes)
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

                nodes = new CachedNodes
                {
                    ChildCount = childCount,
                    NextScanAt = now + 0.50f,
                    Images = pageRoot.GetComponentsInChildren<Image>(true),
                    Texts = pageRoot.GetComponentsInChildren<Text>(true),
                };
                _pageNodeCache[key] = nodes;
            }

            ApplyVanillaStylingToNodes(nodes);
        }

        private static void ApplyVanillaStylingToNodes(CachedNodes nodes)
        {
            Sprite sliderTrack = SliderTrackSprite;
            Sprite sliderFill = SliderFillSprite;
            Sprite sliderHandle = SliderHandleSprite;
            Sprite toggleBg = ToggleBgSprite;
            Sprite toggleCheck = ToggleCheckSprite;
            Sprite inputSp = InputSprite;
            Sprite pillSp = PillBadgeSprite;
            Sprite btnNormal = ButtonSprite;
            Sprite btnAccent = ButtonAccentSprite;
            Sprite cardNormal = CardSprite;
            Sprite cardAccent = CardAccentSprite;
            Sprite sbTrack = ScrollbarTrackSprite;
            Sprite sbHandle = ScrollbarHandleSprite;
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

                // 1. Sliders: crisp visible rail, rounded rose bar (never pointed needle), tidy medallion thumb
                if (img.GetComponentInParent<Slider>() != null)
                {
                    if (n.Equals("Trail", StringComparison.OrdinalIgnoreCase) || sp.IndexOf("SliderTrail", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (img.enabled) img.enabled = false;
                        continue;
                    }
                    if (n.Equals("Background", StringComparison.OrdinalIgnoreCase) || sp.IndexOf("SliderBg", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderTrack, Image.Type.Sliced, false);
                        if (!isMobile)
                        {
                            RectTransform rt = img.rectTransform;
                            if (Mathf.Abs(rt.sizeDelta.y - 12f) > 0.5f) rt.sizeDelta = new Vector2(rt.sizeDelta.x, 12f);
                        }
                        continue;
                    }
                    if (n.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 && img.transform.parent != null && img.transform.parent.name.IndexOf("Fill Area", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderFill, Image.Type.Sliced, false);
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
                        ApplySprite(img, sliderHandle, Image.Type.Simple, true);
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

                // 2. Toggles: crisp squircle box + rose check badge
                if (img.GetComponentInParent<Toggle>() != null)
                {
                    if (n.Equals("Background", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleBg, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 29f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(26f, 26f);
                        }
                        continue;
                    }
                    if (n.Equals("Checkmark", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleCheck, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 21f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(18f, 18f);
                        }
                        continue;
                    }
                }

                // 3. Buttons: clean neutral pill vs rose-pink accent pill (replaces stretched neon green BtnSmallOk!)
                if (img.GetComponent<Button>() != null)
                {
                    if (n.IndexOf("Swatch", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    bool isAccentBtn = XingShuGlassSkin.IsAccentButton(img.GetInstanceID())
                        || img.sprite == btnAccent
                        || sp.IndexOf("button_selected", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("button_primary", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("BtnSmallOk", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("BtnLargeOk", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("BtnLarge", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("TabGold", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isAccentBtn) XingShuGlassSkin.MarkAccentButton(img, true);
                    ApplySprite(img, isAccentBtn ? btnAccent : btnNormal, Image.Type.Sliced, false);
                    continue;
                }

                // 4. InputFields
                if (img.GetComponent<InputField>() != null)
                {
                    ApplySprite(img, inputSp, Image.Type.Sliced, false);
                    continue;
                }

                // 5. Scrollbars
                Scrollbar sb = img.GetComponentInParent<Scrollbar>();
                if (sb != null)
                {
                    if (sb.handleRect != null && img.rectTransform == sb.handleRect)
                        ApplySprite(img, sbHandle, Image.Type.Sliced, false);
                    else if (img.GetComponent<Scrollbar>() != null)
                        ApplySprite(img, sbTrack, Image.Type.Sliced, false);
                    continue;
                }

                // 6. Small decorative / color swatch elements
                bool isSmallDeco = n.IndexOf("Dot", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Swatch", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Divider", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.Equals("Picture", StringComparison.OrdinalIgnoreCase);
                if (isSmallDeco) continue;

                // 7. Hotkey / Status badges (keep dark StatusBadge dark)
                if ((n.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("hotkey_badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("UidPill", StringComparison.OrdinalIgnoreCase) >= 0)
                    && n.IndexOf("Card", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (img.sprite == DarkPillBadgeSprite || n.IndexOf("StatusBadge", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (img.sprite != DarkPillBadgeSprite)
                        {
                            img.sprite = DarkPillBadgeSprite;
                            img.type = Image.Type.Sliced;
                        }
                    }
                    else
                    {
                        ApplySprite(img, pillSp, Image.Type.Sliced, false);
                    }
                    continue;
                }

                // 8. Cards & section containers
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
                    || sp.IndexOf("LightPattern", StringComparison.OrdinalIgnoreCase) >= 0;

                if (looksLikeCard)
                {
                    bool accent = n.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Feature", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("EngineSelector", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("card_feature", StringComparison.OrdinalIgnoreCase) >= 0;
                    ApplySprite(img, accent ? cardAccent : cardNormal, Image.Type.Sliced, false);
                }
            }

            // Ensure crisp text contrast on accent vs neutral buttons
            Text[] texts = nodes.Texts;
            for (int i = 0; i < texts.Length; i++)
            {
                Text txt = texts[i];
                if (txt == null)
                {
                    nodes.NextScanAt = 0f;
                    continue;
                }
                Button parentBtn = txt.GetComponentInParent<Button>();
                if (parentBtn != null)
                {
                    if (XingShuGlassSkin.HasSwatchAncestor(txt.transform)) continue;
                    Image btnImg = parentBtn.GetComponent<Image>();
                    if (btnImg != null && btnImg.sprite == btnAccent)
                    {
                        if (txt.color != Color.white) txt.color = Color.white;
                    }
                    else if (btnImg != null && btnImg.sprite == btnNormal)
                    {
                        Color c = txt.color;
                        float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                        if (lum > 0.72f) txt.color = TextPrimary;
                    }
                }
            }
        }

        private static void ApplySprite(Image img, Sprite sprite, Image.Type type, bool preserveAspect)
        {
            if (img.sprite != sprite) img.sprite = sprite;
            if (img.type != type) img.type = type;
            if (img.preserveAspect != preserveAspect) img.preserveAspect = preserveAspect;
            if (img.color != Color.white) img.color = Color.white;
        }

        private static Sprite CreateElevatedCardSprite(int radius, Color fill, Color border, Color shadow)
        {
            const int size = 64;
            const int shadowBottom = 3;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_VanillaCard_Tex",
            };

            Color32[] pixels = new Color32[size * size];
            float cx = size * 0.5f;
            float bodyCenterY = (size + shadowBottom) * 0.5f;
            float halfW = size * 0.5f - 0.5f;
            float halfH = (size - shadowBottom) * 0.5f - 0.5f;
            float r = Mathf.Clamp(radius, 4, 20);

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    // Body rounded box SDF
                    float bdx = Mathf.Max(Mathf.Abs(px - cx) - (halfW - r), 0f);
                    float bdy = Mathf.Max(Mathf.Abs(py - bodyCenterY) - (halfH - r), 0f);
                    float bDist = Mathf.Sqrt(bdx * bdx + bdy * bdy) - r;
                    float bodyA = Mathf.Clamp01(0.5f - bDist);

                    // Soft drop shadow shifted down by shadowBottom
                    float sdy = Mathf.Max(Mathf.Abs(py - (bodyCenterY - shadowBottom)) - (halfH - r), 0f);
                    float sDist = Mathf.Sqrt(bdx * bdx + sdy * sdy) - r;
                    float shadA = Mathf.Clamp01(0.5f - sDist * 0.65f) * shadow.a;

                    Color outCol = new Color(shadow.r, shadow.g, shadow.b, shadA);
                    if (bodyA > 0.001f)
                    {
                        float borderBlend = Mathf.Clamp01((bDist + 1.35f) / 1.35f);
                        // Subtle top inner highlight (1px inside top edge)
                        float topDist = (bodyCenterY + halfH) - py;
                        float topHighlight = (topDist > 1.2f && topDist < 2.6f && bDist < -1.3f) ? 0.45f : 0f;
                        Color face = Color.Lerp(fill, Color.white, topHighlight);
                        Color bodyCol = Color.Lerp(face, border, borderBlend);
                        bodyCol.a = fill.a * bodyA;

                        float invA = 1f - bodyCol.a;
                        float finalA = bodyCol.a + outCol.a * invA;
                        if (finalA > 0.001f)
                        {
                            outCol.r = (bodyCol.r * bodyCol.a + outCol.r * outCol.a * invA) / finalA;
                            outCol.g = (bodyCol.g * bodyCol.a + outCol.g * outCol.a * invA) / finalA;
                            outCol.b = (bodyCol.b * bodyCol.a + outCol.b * outCol.a * invA) / finalA;
                            outCol.a = finalA;
                        }
                    }

                    pixels[y * size + x] = (Color32)outCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            float b = r + 3f;
            Sprite sp = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(b, b + shadowBottom, b, b));
            sp.name = "XINGSHU_VanillaCard";
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static Sprite CreateStarMedallionKnobSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_VanillaKnob_Tex",
            };
            Color32[] pixels = new Color32[size * size];
            float c = size * 0.5f;
            float outerR = 25f;
            float ringInnerR = 20.5f;
            float starR = 11.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float shadDist = Mathf.Sqrt(dx * dx + (dy + 2.5f) * (dy + 2.5f));

                    float shadA = Mathf.Clamp01((outerR + 2.2f - shadDist) / 4.0f) * 0.28f;
                    Color outCol = new Color(0.08f, 0.06f, 0.14f, shadA);

                    float discA = Mathf.Clamp01(outerR + 0.5f - dist);
                    if (discA > 0.001f)
                    {
                        float ringBlend = Mathf.Clamp01(dist - ringInnerR + 0.5f);
                        Color face = Color.Lerp(Color.white, RosePink, ringBlend);

                        // Crisp 4-point sparkle star in center (|x|^0.65 + |y|^0.65 <= R^0.65)
                        float ax = Mathf.Abs(dx) / starR;
                        float ay = Mathf.Abs(dy) / starR;
                        float starMetric = Mathf.Pow(ax, 0.62f) + Mathf.Pow(ay, 0.62f);
                        float starA = Mathf.Clamp01((1.0f - starMetric) * 7.5f);
                        if (starA > 0.001f)
                        {
                            face = Color.Lerp(face, StarGold, starA);
                        }

                        face.a = discA;
                        float invA = 1f - face.a;
                        float finalA = face.a + outCol.a * invA;
                        if (finalA > 0.001f)
                        {
                            outCol.r = (face.r * face.a + outCol.r * outCol.a * invA) / finalA;
                            outCol.g = (face.g * face.a + outCol.g * outCol.a * invA) / finalA;
                            outCol.b = (face.b * face.a + outCol.b * outCol.a * invA) / finalA;
                            outCol.a = finalA;
                        }
                    }

                    pixels[y * size + x] = (Color32)outCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "XINGSHU_VanillaKnob";
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static Sprite CreateToggleCheckSprite()
        {
            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_VanillaCheck_Tex",
            };
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float r = 9f;
            float innerHalf = half - r - 1f;

            // Checkmark segments in normalized [0..1] box (Unity Y-up)
            Vector2 p0 = new Vector2(size * 0.25f, size * 0.50f);
            Vector2 p1 = new Vector2(size * 0.43f, size * 0.31f);
            Vector2 p2 = new Vector2(size * 0.76f, size * 0.69f);

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f;
                float dy = Mathf.Max(Mathf.Abs(py - half) - innerHalf, 0f);
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float dx = Mathf.Max(Mathf.Abs(px - half) - innerHalf, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float shapeA = Mathf.Clamp01(0.5f - dist);
                    if (shapeA <= 0.001f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Vector2 pt = new Vector2(px, py);
                    float dSeg = Mathf.Min(DistToSegment(pt, p0, p1), DistToSegment(pt, p1, p2));
                    float checkA = Mathf.Clamp01(3.4f - dSeg);
                    Color col = Color.Lerp(RosePink, Color.white, checkA);
                    col.a = shapeA;
                    pixels[y * size + x] = (Color32)col;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10f, 10f, 10f, 10f));
            sp.name = "XINGSHU_VanillaCheck";
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        internal static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-5f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
