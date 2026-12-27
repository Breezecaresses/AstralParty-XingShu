using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Pop-Art Manga &amp; Die-Cut Vinyl Sticker UI skin (CenterStyle = 2) for XingShu Function Center
    /// and floating HUD panels. Built on pure procedural UnityEngine.UI SDF sprites + seamless tiled
    /// Ben-Day halftone dots (zero shaders/P/Invoke — 100% identical across PC and Android/HarmonyOS).
    /// Features thick comic ink contours, crisp offset pop drop-shadows, die-cut white vinyl sticker
    /// rims, starburst slider knobs, and 4 curated comic palettes (3 bright manga + 1 dark arcade zine).
    /// </summary>
    internal static class XingShuComicSkin
    {
        internal static readonly string[] ComicPresetNames = new string[]
        {
            "派对明彩",
            "霓虹漫夜",
            "蜜桃汽水",
            "赛博青柠",
        };

        internal static bool IsDark { get; private set; }
        internal static int ActivePreset { get; private set; }
        internal static int PaletteRevision { get; private set; }

        internal static Color BackdropDim { get; private set; }
        internal static Color InkColor { get; private set; }
        internal static Color ShadowColor { get; private set; }
        internal static Color DieCutWhite { get; private set; } = new Color(1f, 1f, 1f, 1f);

        internal static Color ShellFill { get; private set; }
        internal static Color ShellHalftone { get; private set; }
        internal static Color RailFill { get; private set; }
        internal static Color RailHalftone { get; private set; }
        internal static Color HeaderFill { get; private set; }
        internal static Color HeaderAccent { get; private set; }
        internal static Color FooterFill { get; private set; }

        internal static Color CardFill { get; private set; }
        internal static Color CardAccentFill { get; private set; }
        internal static Color TabNormalFill { get; private set; }
        internal static Color TabHoverFill { get; private set; }
        internal static Color TabSelectedFill { get; private set; }
        internal static Color TabSelectedText { get; private set; }

        internal static Color ButtonFill { get; private set; }
        internal static Color ButtonAccentFill { get; private set; }
        internal static Color ButtonAccentText { get; private set; }
        internal static Color ButtonGoldFill { get; private set; }
        internal static Color ButtonGoldText { get; private set; }
        internal static Color ButtonCloseFill { get; private set; }
        internal static Color InputFill { get; private set; }

        internal static Color SliderTrackFill { get; private set; }
        internal static Color SliderFill { get; private set; }
        internal static Color SliderKnobFill { get; private set; }
        internal static Color SliderKnobStar { get; private set; }
        internal static Color ToggleOffFill { get; private set; }
        internal static Color ToggleOnFill { get; private set; }
        internal static Color ToggleCheckMark { get; private set; }

        internal static Color TextPrimary { get; private set; }
        internal static Color TextSecondary { get; private set; }
        internal static Color TextMuted { get; private set; }
        internal static Color TextAccent { get; private set; }
        internal static Color TextPositive { get; private set; }
        internal static Color TextWarning { get; private set; }
        internal static Color TextDanger { get; private set; }
        internal static Color HeaderText { get; private set; } = Color.white;
        internal static Color HeaderSubText { get; private set; } = new Color(0.84f, 0.87f, 0.96f, 1f);

        private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
        private static int _controlsRevision = -1;
        private static Sprite _sliderTrackSprite;
        private static Sprite _sliderFillSprite;
        private static Sprite _sliderKnobSprite;
        private static Sprite _toggleBgSprite;
        private static Sprite _toggleCheckSprite;
        private static Sprite _inputSprite;

        private sealed class CachedNodes
        {
            internal int ChildCount;
            internal float NextScanAt;
            internal Image[] Images;
            internal Text[] Texts;
        }

        private static readonly Dictionary<int, CachedNodes> _pageNodeCache = new Dictionary<int, CachedNodes>();

        internal static bool IsActive => XingShuUICenter.IsComicActive;

        internal static void EnsurePaletteInitialized()
        {
            if (PaletteRevision == 0)
            {
                RefreshPaletteFromConfig();
            }
        }

        internal static void RefreshPaletteFromConfig()
        {
            int preset = XingShuConfigService.GetInt(XingShuConfigKeys.UiComicThemePreset, XingShuConfigKeys.UiComicThemePresetDefault);
            if (preset < 0 || preset >= ComicPresetNames.Length) preset = XingShuConfigKeys.UiComicThemePresetDefault;
            ActivePreset = preset;

            if (XingShuUICenter.CenterStyle >= 3)
            {
                UseBoardPalette();
                PaletteRevision++;
                return;
            }

            switch (preset)
            {
                case 1: // 霓虹漫夜 (Dark Arcade Comic matching ComicChrome)
                    IsDark = true;
                    BackdropDim = new Color(0.04f, 0.03f, 0.08f, 0.62f);
                    InkColor = Hex(0x100E18);
                    ShadowColor = Hex(0x090710);
                    ShellFill = Hex(0x231F35);
                    ShellHalftone = HexA(0x463D69, 0.44f);
                    RailFill = Hex(0x1C182B);
                    RailHalftone = HexA(0x3B3259, 0.40f);
                    HeaderFill = Hex(0x151222);
                    HeaderAccent = Hex(0xFFC83D);
                    FooterFill = Hex(0x171426);
                    CardFill = Hex(0x312C46);
                    CardAccentFill = Hex(0x3E3561);
                    TabNormalFill = Hex(0x393352);
                    TabHoverFill = Hex(0x4B426E);
                    TabSelectedFill = Hex(0xFFC83D);
                    TabSelectedText = Hex(0x14111F);
                    ButtonFill = Hex(0x443E5E);
                    ButtonAccentFill = Hex(0xE62980);
                    ButtonAccentText = Color.white;
                    ButtonGoldFill = Hex(0xFFC83D);
                    ButtonGoldText = Hex(0x14111F);
                    ButtonCloseFill = Hex(0xEB2F4B);
                    InputFill = Hex(0x1E1A2E);
                    SliderTrackFill = Hex(0x1C182C);
                    SliderFill = Hex(0x24B8CE);
                    SliderKnobFill = Hex(0xFFC83D);
                    SliderKnobStar = Hex(0xE62980);
                    ToggleOffFill = Hex(0x252038);
                    ToggleOnFill = Hex(0xE62980);
                    ToggleCheckMark = Hex(0xFFF3B0);
                    TextPrimary = Color.white;
                    TextSecondary = Hex(0xD8D2EB);
                    TextMuted = Hex(0xA69EC2);
                    TextAccent = Hex(0xFFC83D);
                    TextPositive = Hex(0x92F78C);
                    TextWarning = Hex(0xFFB84D);
                    TextDanger = Hex(0xFF6E7A);
                    break;

                case 2: // 蜜桃汽水 (Peach Soda Pop Manga)
                    IsDark = false;
                    BackdropDim = new Color(0.11f, 0.05f, 0.11f, 0.50f);
                    InkColor = Hex(0x231426);
                    ShadowColor = Hex(0x231426);
                    ShellFill = Hex(0xFFF1F6);
                    ShellHalftone = HexA(0xF6B1CA, 0.42f);
                    RailFill = Hex(0xFFF7DF);
                    RailHalftone = HexA(0xF6D37B, 0.38f);
                    HeaderFill = Hex(0x2A1830);
                    HeaderAccent = Hex(0xFF4D88);
                    FooterFill = Hex(0xFFE7F0);
                    CardFill = Hex(0xFFFFFF);
                    CardAccentFill = Hex(0xFFE4EF);
                    TabNormalFill = Hex(0xFFFFFF);
                    TabHoverFill = Hex(0xFFE3EE);
                    TabSelectedFill = Hex(0xFF4D88);
                    TabSelectedText = Color.white;
                    ButtonFill = Hex(0xFFF6FA);
                    ButtonAccentFill = Hex(0xFF4D88);
                    ButtonAccentText = Color.white;
                    ButtonGoldFill = Hex(0xFFD23F);
                    ButtonGoldText = Hex(0x231426);
                    ButtonCloseFill = Hex(0xE82E54);
                    InputFill = Hex(0xFFFFFF);
                    SliderTrackFill = Hex(0xF5DDE8);
                    SliderFill = Hex(0xFF4D88);
                    SliderKnobFill = Hex(0xFFD23F);
                    SliderKnobStar = Hex(0xFF2E74);
                    ToggleOffFill = Hex(0xFFFFFF);
                    ToggleOnFill = Hex(0x20C493);
                    ToggleCheckMark = Color.white;
                    TextPrimary = Hex(0x231426);
                    TextSecondary = Hex(0x553B5E);
                    TextMuted = Hex(0x806689);
                    TextAccent = Hex(0xD61C65);
                    TextPositive = Hex(0x0A855F);
                    TextWarning = Hex(0xB85A00);
                    TextDanger = Hex(0xD61F3C);
                    break;

                case 3: // 赛博青柠 (Cyber Lime Street Zine)
                    IsDark = false;
                    BackdropDim = new Color(0.04f, 0.07f, 0.11f, 0.52f);
                    InkColor = Hex(0x121622);
                    ShadowColor = Hex(0x121622);
                    ShellFill = Hex(0xEFF5F9);
                    ShellHalftone = HexA(0xB0D2E2, 0.42f);
                    RailFill = Hex(0xE7F9C4);
                    RailHalftone = HexA(0xB3DF60, 0.40f);
                    HeaderFill = Hex(0x151B2B);
                    HeaderAccent = Hex(0xA6F024);
                    FooterFill = Hex(0xE2EDF4);
                    CardFill = Hex(0xFFFFFF);
                    CardAccentFill = Hex(0xECFAC8);
                    TabNormalFill = Hex(0xFFFFFF);
                    TabHoverFill = Hex(0xDFF7A8);
                    TabSelectedFill = Hex(0xA6F024);
                    TabSelectedText = Hex(0x121622);
                    ButtonFill = Hex(0xF2F7FB);
                    ButtonAccentFill = Hex(0x4338CA);
                    ButtonAccentText = Color.white;
                    ButtonGoldFill = Hex(0xA6F024);
                    ButtonGoldText = Hex(0x121622);
                    ButtonCloseFill = Hex(0xEB2F4B);
                    InputFill = Hex(0xFFFFFF);
                    SliderTrackFill = Hex(0xDCE7EE);
                    SliderFill = Hex(0x4338CA);
                    SliderKnobFill = Hex(0xA6F024);
                    SliderKnobStar = Hex(0x121622);
                    ToggleOffFill = Hex(0xFFFFFF);
                    ToggleOnFill = Hex(0x4338CA);
                    ToggleCheckMark = Hex(0xA6F024);
                    TextPrimary = Hex(0x121622);
                    TextSecondary = Hex(0x3B465E);
                    TextMuted = Hex(0x63718D);
                    TextAccent = Hex(0x3B30B8);
                    TextPositive = Hex(0x0B8457);
                    TextWarning = Hex(0xC2530A);
                    TextDanger = Hex(0xDC2626);
                    break;

                default: // 0: 派对明彩 (Party Pop Bright Manga Paper & Stickers)
                    IsDark = false;
                    BackdropDim = new Color(0.05f, 0.06f, 0.13f, 0.50f);
                    InkColor = Hex(0x17141F);
                    ShadowColor = Hex(0x17141F);
                    ShellFill = Hex(0xEDF3FF);
                    ShellHalftone = HexA(0xB4CCF8, 0.44f);
                    RailFill = Hex(0xFFF8DB);
                    RailHalftone = HexA(0xF2D370, 0.40f);
                    HeaderFill = Hex(0x1D2134);
                    HeaderAccent = Hex(0xFFD22E);
                    FooterFill = Hex(0xE1EBFF);
                    CardFill = Hex(0xFFFFFF);
                    CardAccentFill = Hex(0xFFF3B8);
                    TabNormalFill = Hex(0xFFFFFF);
                    TabHoverFill = Hex(0xFFF1A8);
                    TabSelectedFill = Hex(0xFFD22E);
                    TabSelectedText = Hex(0x17141F);
                    ButtonFill = Hex(0xF5F8FF);
                    ButtonAccentFill = Hex(0xFF2E7E);
                    ButtonAccentText = Color.white;
                    ButtonGoldFill = Hex(0xFFD22E);
                    ButtonGoldText = Hex(0x17141F);
                    ButtonCloseFill = Hex(0xEF2D56);
                    InputFill = Hex(0xFFFFFF);
                    SliderTrackFill = Hex(0xE2EAF9);
                    SliderFill = Hex(0x12B6F2);
                    SliderKnobFill = Hex(0xFFD22E);
                    SliderKnobStar = Hex(0xFF2E7E);
                    ToggleOffFill = Hex(0xFFFFFF);
                    ToggleOnFill = Hex(0xFF2E7E);
                    ToggleCheckMark = Hex(0xFFF5B8);
                    TextPrimary = Hex(0x17141F);
                    TextSecondary = Hex(0x3E3B54);
                    TextMuted = Hex(0x666280);
                    TextAccent = Hex(0xD81868);
                    TextPositive = Hex(0x098A60);
                    TextWarning = Hex(0xB85D00);
                    TextDanger = Hex(0xD91E36);
                    break;
            }

            PaletteRevision++;
        }

        // The colours of the board and the side panel, for the pages and windows that wear this skin beside them.
        private static void UseBoardPalette()
        {
            IsDark = true;
            BackdropDim = HexA(CenterInk.Ink, 0.62f);
            InkColor = ShadowColor = Hex(CenterInk.Ink);
            ShellFill = Hex(CenterInk.Plate);
            RailFill = HeaderFill = FooterFill = Hex(CenterInk.Deep);
            ShellHalftone = RailHalftone = HexA(CenterInk.Dots, 0.44f);
            HeaderAccent = Hex(CenterInk.Yellow);
            CardFill = Hex(CenterInk.Deep);
            CardAccentFill = Hex(CenterInk.Cell);
            TabNormalFill = Hex(CenterInk.Deep);
            TabHoverFill = Hex(CenterInk.Lift);
            TabSelectedFill = Hex(CenterInk.Yellow);
            TabSelectedText = Hex(CenterInk.OnYellow);
            ButtonFill = Hex(CenterInk.Cell);
            ButtonAccentFill = ButtonGoldFill = Hex(CenterInk.Yellow);
            ButtonAccentText = ButtonGoldText = Hex(CenterInk.OnYellow);
            ButtonCloseFill = Hex(CenterInk.Cell);
            InputFill = Hex(CenterInk.Well);
            SliderTrackFill = Hex(CenterInk.Well);
            SliderFill = Hex(CenterInk.Yellow);
            SliderKnobFill = Hex(CenterInk.White);
            SliderKnobStar = Hex(CenterInk.Pink);
            ToggleOffFill = Hex(CenterInk.Well);
            ToggleOnFill = Hex(CenterInk.Yellow);
            ToggleCheckMark = Hex(CenterInk.OnYellow);
            TextPrimary = Color.white;
            TextSecondary = Hex(CenterInk.Soft);
            TextMuted = Hex(CenterInk.Faint);
            TextAccent = Hex(CenterInk.Yellow);
            TextPositive = Hex(0x92F78C);
            TextWarning = Hex(0xFFB84D);
            TextDanger = Hex(0xFF6E7A);
        }

        private static void EnsureControlSprites()
        {
            if (_controlsRevision == PaletteRevision && _sliderTrackSprite != null) return;
            _controlsRevision = PaletteRevision;
            _sliderTrackSprite = GetComicBoxSprite(7, SliderTrackFill, InkColor, 2.0f, Color.clear, 0, 0, false);
            _sliderFillSprite = GetComicBoxSprite(7, SliderFill, InkColor, 1.5f, Color.clear, 0, 0, false);
            _sliderKnobSprite = GetComicStarKnobSprite(InkColor, DieCutWhite, SliderKnobFill, SliderKnobStar);
            _toggleBgSprite = GetComicBoxSprite(7, ToggleOffFill, InkColor, 2.2f, ShadowColor, 2, 2, false);
            _toggleCheckSprite = GetComicToggleCheckSprite(ToggleOnFill, InkColor, ToggleCheckMark);
            _inputSprite = GetComicBoxSprite(8, InputFill, InkColor, 2.0f, ShadowColor, 2, 2, false);
        }

        // Core cached comic sprites
        internal static Sprite ShellSprite => GetComicBoxSprite(20, ShellFill, InkColor, 3.0f, ShadowColor, 5, 5, false);
        internal static Sprite RailSprite => GetComicBoxSprite(16, RailFill, InkColor, 2.5f, ShadowColor, 3, 3, false);
        internal static Sprite HeaderBarSprite => GetComicBoxSprite(13, HeaderFill, InkColor, 2.5f, ShadowColor, 3, 3, false);
        internal static Sprite FooterBarSprite => GetComicBoxSprite(10, FooterFill, InkColor, 2.0f, Color.clear, 0, 0, false);
        internal static Sprite CardSprite => GetComicBoxSprite(12, CardFill, InkColor, 2.3f, ShadowColor, 4, 4, false);
        internal static Sprite CardAccentSprite => GetComicBoxSprite(12, CardAccentFill, InkColor, 2.5f, ShadowColor, 4, 4, false);
        internal static Sprite TabNormalSprite => GetComicBoxSprite(10, TabNormalFill, InkColor, 2.0f, ShadowColor, 3, 3, dieCutWhiteRim: true);
        internal static Sprite TabHoverSprite => GetComicBoxSprite(10, TabHoverFill, InkColor, 2.2f, ShadowColor, 3, 3, dieCutWhiteRim: true);
        internal static Sprite TabSelectedSprite => GetComicBoxSprite(10, TabSelectedFill, InkColor, 2.3f, ShadowColor, 4, 4, dieCutWhiteRim: true);
        internal static Sprite TitleStickerSprite => GetComicBoxSprite(11, HeaderAccent, InkColor, 2.2f, ShadowColor, 3, 3, dieCutWhiteRim: true);
        internal static Sprite TapeDividerSprite => GetComicBoxSprite(6, InkColor, Color.clear, 0f, Color.clear, 0, 0, false);
        internal static Sprite ButtonSprite => GetComicBoxSprite(9, ButtonFill, InkColor, 2.0f, ShadowColor, 3, 3, false);
        internal static Sprite ButtonAccentSprite => GetComicBoxSprite(9, ButtonAccentFill, InkColor, 2.2f, ShadowColor, 3, 3, false);
        internal static Sprite ButtonGoldSprite => GetComicBoxSprite(9, ButtonGoldFill, InkColor, 2.2f, ShadowColor, 3, 3, false);
        internal static Sprite ButtonCloseSprite => GetComicBoxSprite(9, ButtonCloseFill, InkColor, 2.2f, ShadowColor, 3, 3, false);
        internal static Sprite PillBadgeSprite => GetComicBoxSprite(9, CardAccentFill, InkColor, 1.8f, ShadowColor, 2, 2, false);
        internal static Sprite ScrollbarTrackSprite => GetComicBoxSprite(4, IsDark ? HexA(0x120F1C, 0.70f) : HexA(0x17141F, 0.14f), Color.clear, 0f, Color.clear, 0, 0, false);
        internal static Sprite ScrollbarHandleSprite => GetComicBoxSprite(4, ButtonAccentFill, InkColor, 1.2f, Color.clear, 0, 0, false);
        internal static Sprite ShellHalftoneSprite => GetHalftoneTileSprite(ShellHalftone, 18, 2.4f);
        internal static Sprite RailHalftoneSprite => GetHalftoneTileSprite(RailHalftone, 16, 2.2f);
        internal static Sprite ToggleBgSprite { get { EnsureControlSprites(); return _toggleBgSprite; } }
        internal static Sprite ToggleCheckSprite { get { EnsureControlSprites(); return _toggleCheckSprite; } }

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
            EnsurePaletteInitialized();
            if (img != null)
            {
                ApplySprite(img, selected ? ButtonAccentSprite : ButtonSprite, Image.Type.Sliced, false);
            }
            if (txt != null)
            {
                txt.color = selected ? ButtonAccentText : TextPrimary;
                txt.fontStyle = FontStyle.Bold;
                XingShuUITheme.ApplyCrispFont(txt, true);
            }
        }

        internal static void ApplyStatusBadge(Image bg, Text txt, Color vanillaBgColor, Color vanillaTextColor, Color darkTextColor)
        {
            EnsurePaletteInitialized();
            if (bg != null)
            {
                ApplySprite(bg, PillBadgeSprite, Image.Type.Sliced, false);
            }
            if (txt != null)
            {
                if (IsDark)
                {
                    txt.color = darkTextColor;
                }
                else
                {
                    float lum = 0.299f * vanillaTextColor.r + 0.587f * vanillaTextColor.g + 0.114f * vanillaTextColor.b;
                    txt.color = lum > 0.62f ? TextPrimary : vanillaTextColor;
                }
                XingShuUITheme.ApplyCrispFont(txt, true);
            }
        }

        // Floating HUD styling (HandCardDock, MatchShopPanel, MatchChipPanel)
        internal static void ApplyFloatingShell(Image bg, float userAlpha)
        {
            if (bg == null) return;
            EnsurePaletteInitialized();
            Sprite sp = ShellSprite;
            if (bg.sprite != sp) bg.sprite = sp;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, Mathf.Clamp(userAlpha, 0.35f, 1f));
        }

        internal static void ApplyFloatingHeader(Image bg)
        {
            if (bg == null) return;
            EnsurePaletteInitialized();
            ApplySprite(bg, HeaderBarSprite, Image.Type.Sliced, false);
        }

        internal static void ApplyFloatingRowCard(Image bg, int styleKind)
        {
            if (bg == null) return;
            EnsurePaletteInitialized();
            Sprite sp;
            switch (styleKind)
            {
                case 2: sp = CardAccentSprite; break;
                case 3: sp = GetComicBoxSprite(10, RailFill, InkColor, 2.0f, Color.clear, 0, 0, false); break;
                case 4: sp = PillBadgeSprite; break;
                default: sp = CardSprite; break;
            }
            ApplySprite(bg, sp, Image.Type.Sliced, false);
        }

        internal static void ApplyFloatingButton(Button btn, XingShuGlassSkin.FloatingButtonRole role)
        {
            if (btn == null) return;
            EnsurePaletteInitialized();
            Image img = btn.GetComponent<Image>();
            Text txt = btn.GetComponentInChildren<Text>();
            if (img != null)
            {
                Sprite sp;
                switch (role)
                {
                    case XingShuGlassSkin.FloatingButtonRole.Primary: sp = ButtonAccentSprite; break;
                    case XingShuGlassSkin.FloatingButtonRole.Selected: sp = ButtonGoldSprite; break;
                    case XingShuGlassSkin.FloatingButtonRole.Close: sp = ButtonCloseSprite; break;
                    default: sp = ButtonSprite; break;
                }
                ApplySprite(img, sp, Image.Type.Sliced, false);
            }
            if (txt != null)
            {
                switch (role)
                {
                    case XingShuGlassSkin.FloatingButtonRole.Primary:
                        txt.color = ButtonAccentText;
                        break;
                    case XingShuGlassSkin.FloatingButtonRole.Close:
                        txt.color = Color.white;
                        break;
                    case XingShuGlassSkin.FloatingButtonRole.Selected:
                        txt.color = ButtonGoldText;
                        break;
                    default:
                        txt.color = TextPrimary;
                        break;
                }
                XingShuUITheme.ApplyCrispFont(txt, true);
            }
        }

        internal static void ApplyFloatingScrollbars(GameObject root)
        {
            if (root == null) return;
            EnsurePaletteInitialized();
            Scrollbar[] bars = root.GetComponentsInChildren<Scrollbar>(true);
            for (int i = 0; i < bars.Length; i++)
            {
                Scrollbar sb = bars[i];
                if (sb == null) continue;
                Image trackImg = sb.GetComponent<Image>();
                if (trackImg != null) ApplySprite(trackImg, ScrollbarTrackSprite, Image.Type.Sliced, false);
                if (sb.handleRect != null)
                {
                    Image handleImg = sb.handleRect.GetComponent<Image>();
                    if (handleImg != null) ApplySprite(handleImg, ScrollbarHandleSprite, Image.Type.Sliced, false);
                }
            }
        }

        internal static void RestylePageForComic(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            InvalidateRestyleCache(pageRoot);
            RestyleInternal(pageRoot, forceRescan: true);
        }

        internal static void RestylePageForComicFast(GameObject pageRoot)
        {
            if (pageRoot == null) return;
            RestyleInternal(pageRoot, forceRescan: false);
        }

        private static void RestyleInternal(GameObject pageRoot, bool forceRescan)
        {
            EnsurePaletteInitialized();
            EnsureControlSprites();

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

            ApplyComicStylingToNodes(nodes);
        }

        private static void ApplyComicStylingToNodes(CachedNodes nodes)
        {
            Sprite sliderTrack = _sliderTrackSprite;
            Sprite sliderFill = _sliderFillSprite;
            Sprite sliderKnob = _sliderKnobSprite;
            Sprite toggleBg = _toggleBgSprite;
            Sprite toggleCheck = _toggleCheckSprite;
            Sprite inputSp = _inputSprite;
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

                // 1. Sliders: thick ink-rimmed track, pop fill bar, die-cut starburst sticker knob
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
                            if (Mathf.Abs(rt.sizeDelta.y - 14f) > 0.5f) rt.sizeDelta = new Vector2(rt.sizeDelta.x, 14f);
                        }
                        continue;
                    }
                    if (n.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 && img.transform.parent != null && img.transform.parent.name.IndexOf("Fill Area", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderFill, Image.Type.Sliced, false);
                        if (!isMobile)
                        {
                            RectTransform pRt = img.transform.parent as RectTransform;
                            if (pRt != null && Mathf.Abs(pRt.offsetMax.y - 7f) > 0.5f)
                            {
                                pRt.offsetMin = new Vector2(18f, -7f);
                                pRt.offsetMax = new Vector2(-18f, 7f);
                            }
                        }
                        continue;
                    }
                    if (n.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) >= 0 && img.transform.parent != null && img.transform.parent.name.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ApplySprite(img, sliderKnob, Image.Type.Simple, true);
                        if (!isMobile)
                        {
                            RectTransform hRt = img.rectTransform;
                            if (hRt.sizeDelta.x > 32f) hRt.sizeDelta = new Vector2(30f, 0f);
                            RectTransform pRt = img.transform.parent as RectTransform;
                            if (pRt != null && pRt.offsetMax.y > 16f)
                            {
                                pRt.offsetMin = new Vector2(18f, -15f);
                                pRt.offsetMax = new Vector2(-18f, 15f);
                            }
                        }
                        continue;
                    }
                }

                // 2. Toggles: thick ink comic box + pop check sticker
                if (img.GetComponentInParent<Toggle>() != null)
                {
                    if (n.Equals("Background", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleBg, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 29f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(28f, 28f);
                        }
                        continue;
                    }
                    if (n.Equals("Checkmark", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySprite(img, toggleCheck, Image.Type.Sliced, false);
                        if (!isMobile && img.rectTransform.sizeDelta.x > 22f)
                        {
                            img.rectTransform.sizeDelta = new Vector2(20f, 20f);
                        }
                        continue;
                    }
                }

                // 3. Buttons: ink-bordered comic sticker buttons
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

                // 7. Hotkey / Status badges
                if ((n.IndexOf("Badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("hotkey_badge", StringComparison.OrdinalIgnoreCase) >= 0
                     || sp.IndexOf("UidPill", StringComparison.OrdinalIgnoreCase) >= 0)
                    && n.IndexOf("Card", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    ApplySprite(img, pillSp, Image.Type.Sliced, false);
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
                    || sp.IndexOf("RoundedDarkFrame", StringComparison.OrdinalIgnoreCase) >= 0
                    || sp.IndexOf("LightPattern", StringComparison.OrdinalIgnoreCase) >= 0
                    || (img.color.a > 0.08f && sp.IndexOf("UISprite", StringComparison.OrdinalIgnoreCase) >= 0 && img.rectTransform.rect.height >= 36f);

                if (looksLikeCard)
                {
                    bool accent = n.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Feature", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("EngineSelector", StringComparison.OrdinalIgnoreCase) >= 0
                        || sp.IndexOf("card_feature", StringComparison.OrdinalIgnoreCase) >= 0;
                    ApplySprite(img, accent ? cardAccent : cardNormal, Image.Type.Sliced, false);
                }
            }

            // Text styling for both Light Comic presets and Dark Arcade Comic preset
            Text[] texts = nodes.Texts;
            bool dark = IsDark;
            for (int i = 0; i < texts.Length; i++)
            {
                Text txt = texts[i];
                if (txt == null)
                {
                    nodes.NextScanAt = 0f;
                    continue;
                }
                XingShuUITheme.ApplyCrispFont(txt, true);

                string name = txt.gameObject.name;
                if (XingShuGlassSkin.HasSwatchAncestor(txt.transform)) continue;

                Color c = txt.color;
                float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

                if (name.Equals("Placeholder", StringComparison.OrdinalIgnoreCase))
                {
                    if (c != TextMuted) txt.color = TextMuted;
                    continue;
                }

                Button parentBtn = txt.GetComponentInParent<Button>();
                if (parentBtn != null)
                {
                    Image btnImg = parentBtn.GetComponent<Image>();
                    if (btnImg != null && btnImg.sprite == btnAccent)
                    {
                        if (txt.color != ButtonAccentText) txt.color = ButtonAccentText;
                    }
                    else if (IsDangerRed(c))
                    {
                        if (txt.color != TextDanger) txt.color = TextDanger;
                    }
                    else if (txt.color != TextPrimary)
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
                    else if (IsWarningAmber(c) && c != TextAccent) txt.color = TextWarning;
                    else if (dark ? lum < 0.55f : lum > 0.65f) txt.color = dark ? TextPositive : TextAccent;
                    continue;
                }

                if (name.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Speed", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Zoom", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (IsDangerRed(c))
                    {
                        if (txt.color != TextDanger) txt.color = TextDanger;
                    }
                    else if (IsWarningAmber(c) && c != TextAccent)
                    {
                        if (txt.color != TextWarning) txt.color = TextWarning;
                    }
                    else if (txt.color != TextAccent)
                    {
                        txt.color = TextAccent;
                    }
                    continue;
                }

                if (dark)
                {
                    if (IsDangerRed(c)) { if (c != TextDanger) txt.color = TextDanger; }
                    else if (IsWarningAmber(c) && c != TextAccent) { if (c != TextWarning) txt.color = TextWarning; }
                    else if (c.g >= 0.40f && c.g >= c.r + 0.14f && c.g >= c.b + 0.08f) { if (c != TextPositive) txt.color = TextPositive; }
                    else if (c.r >= 0.72f && c.b >= 0.36f && c.g <= 0.42f) { if (c != TextAccent) txt.color = TextAccent; }
                    else if (txt.fontStyle == FontStyle.Bold || name == "Title" || name == "Text" || name == "Name" || name == "CardTitle" || name == "Label")
                    {
                        if (lum < 0.75f && c != TextPrimary) txt.color = TextPrimary;
                    }
                    else if (lum < 0.75f && c != TextSecondary)
                    {
                        txt.color = TextSecondary;
                    }
                }
                else
                {
                    // Light comic paper: keep deep crisp ink & semantic colors readable (and cleanly invert Dark Comic text on live preset switch)
                    if (IsDangerRed(c)) { if (c != TextDanger) txt.color = TextDanger; }
                    else if (IsWarningAmber(c) && c != TextAccent) { if (c != TextWarning) txt.color = TextWarning; }
                    else if (c.g >= 0.38f && c.g >= c.r + 0.12f && c.g >= c.b + 0.06f) { if (c != TextPositive) txt.color = TextPositive; }
                    else if (lum > 0.56f)
                    {
                        bool isPrimaryRole = txt.fontStyle == FontStyle.Bold
                            || name == "Title"
                            || name == "Text"
                            || name == "Name"
                            || name == "CardTitle"
                            || name == "Label";
                        Color target = isPrimaryRole ? TextPrimary : TextSecondary;
                        if (c != target) txt.color = target;
                    }
                }
            }
        }

        private static bool IsDangerRed(Color c) => c.r >= 0.68f && c.g <= 0.50f && c.b <= 0.56f && (c.r - c.g) >= 0.32f && (c.b - c.g) <= 0.15f;
        private static bool IsWarningAmber(Color c) => c.r >= 0.55f && c.g >= 0.30f && c.g <= 0.86f && c.b <= 0.42f && (c.r - c.g) >= 0.08f && (c.g - c.b) >= 0.14f;

        private static void ApplySprite(Image img, Sprite sprite, Image.Type type, bool preserveAspect)
        {
            if (img.sprite != sprite) img.sprite = sprite;
            if (img.type != type) img.type = type;
            if (img.preserveAspect != preserveAspect) img.preserveAspect = preserveAspect;
            if (img.color != Color.white) img.color = Color.white;
        }

        /// <summary>
        /// Generates a procedural anti-aliased 9-slice comic panel or die-cut vinyl sticker sprite
        /// with crisp ink border, optional pure-white die-cut outer sticker rim, top print highlight,
        /// and solid pop-art hard offset drop shadow (+shadowX right, -shadowY down).
        /// </summary>
        internal static Sprite GetComicBoxSprite(
            int radius,
            Color fill,
            Color inkBorder,
            float borderThickness,
            Color shadowColor,
            int shadowX,
            int shadowY,
            bool dieCutWhiteRim)
        {
            string key = $"cb|{radius}|{ColorKey(fill)}|{ColorKey(inkBorder)}|{borderThickness:0.0}|{ColorKey(shadowColor)}|{shadowX}|{shadowY}|{(dieCutWhiteRim ? 1 : 0)}";
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            int r = Mathf.Clamp(radius, 3, 24);
            int sx = Mathf.Clamp(shadowX, 0, 8);
            int sy = Mathf.Clamp(shadowY, 0, 8);
            float whiteRim = dieCutWhiteRim ? 2.6f : 0f;
            float outerContour = dieCutWhiteRim ? 1.5f : 0f;
            float rimTotal = borderThickness + whiteRim + outerContour;
            int minSpan = Mathf.CeilToInt((r + rimTotal + 4f) * 2f);
            int w = Mathf.Max(minSpan + sx, 56);
            int h = Mathf.Max(minSpan + sy, 56);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_ComicBox_Tex",
            };

            Color32[] pixels = new Color32[w * h];
            float bw = w - sx;
            float bh = h - sy;
            float bodyCx = bw * 0.5f;
            float bodyCy = sy + bh * 0.5f;
            float halfW = bw * 0.5f - 0.5f;
            float halfH = bh * 0.5f - 0.5f;
            float innerHalfW = Mathf.Max(1f, halfW - r);
            float innerHalfH = Mathf.Max(1f, halfH - r);

            float shadCx = bodyCx + sx;
            float shadCy = bodyCy - sy;
            bool hasShadow = (sx > 0 || sy > 0) && shadowColor.a > 0.01f;

            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f;
                float bdy = Mathf.Max(Mathf.Abs(py - bodyCy) - innerHalfH, 0f);
                float sdy = Mathf.Max(Mathf.Abs(py - shadCy) - innerHalfH, 0f);
                float topInset = (bodyCy + halfH) - py;

                for (int x = 0; x < w; x++)
                {
                    float px = x + 0.5f;
                    float bdx = Mathf.Max(Mathf.Abs(px - bodyCx) - innerHalfW, 0f);
                    float bDist = Mathf.Sqrt(bdx * bdx + bdy * bdy) - r;
                    float bodyAlpha = Mathf.Clamp01(0.5f - bDist);

                    Color outCol = Color.clear;
                    if (hasShadow && shadowColor.a > 0.01f)
                    {
                        float sdx = Mathf.Max(Mathf.Abs(px - shadCx) - innerHalfW, 0f);
                        float sDist = Mathf.Sqrt(sdx * sdx + sdy * sdy) - r;
                        float shadAlpha = Mathf.Clamp01(0.5f - sDist) * shadowColor.a;
                        if (shadAlpha > 0.001f)
                        {
                            outCol = new Color(shadowColor.r, shadowColor.g, shadowColor.b, shadAlpha);
                        }
                    }

                    if (bodyAlpha > 0.001f)
                    {
                        Color col = fill;
                        // Subtle crisp comic top sheen inside fill area
                        if (topInset > rimTotal + 0.5f && topInset < rimTotal + 2.4f && bDist < -rimTotal)
                        {
                            col = Color.Lerp(col, Color.white, 0.22f);
                        }

                        if (dieCutWhiteRim)
                        {
                            // Inside -> inner ink -> white die-cut rim -> outer dark contour
                            float dFromOuter = -bDist;
                            if (dFromOuter < outerContour + 0.5f)
                            {
                                float t = Mathf.Clamp01(outerContour + 0.5f - dFromOuter);
                                col = Color.Lerp(DieCutWhite, inkBorder, t);
                            }
                            else if (dFromOuter < outerContour + whiteRim + 0.5f)
                            {
                                float t = Mathf.Clamp01((dFromOuter - (outerContour + whiteRim - 0.5f)));
                                col = Color.Lerp(DieCutWhite, inkBorder, t);
                            }
                            else if (borderThickness > 0.1f && dFromOuter < outerContour + whiteRim + borderThickness + 0.5f)
                            {
                                float t = Mathf.Clamp01((outerContour + whiteRim + borderThickness + 0.5f) - dFromOuter);
                                col = Color.Lerp(col, inkBorder, t);
                            }
                        }
                        else if (borderThickness > 0.1f && inkBorder.a > 0.01f)
                        {
                            float borderBlend = Mathf.Clamp01((bDist + borderThickness) / 1.15f);
                            col = Color.Lerp(col, inkBorder, borderBlend);
                        }

                        col.a *= bodyAlpha;
                        float invA = 1f - col.a;
                        float finalA = col.a + outCol.a * invA;
                        if (finalA > 0.001f)
                        {
                            outCol.r = (col.r * col.a + outCol.r * outCol.a * invA) / finalA;
                            outCol.g = (col.g * col.a + outCol.g * outCol.a * invA) / finalA;
                            outCol.b = (col.b * col.a + outCol.b * outCol.a * invA) / finalA;
                            outCol.a = finalA;
                        }
                    }

                    pixels[y * w + x] = (Color32)outCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            float pad = Mathf.Ceil(r + rimTotal + 2f);
            Vector4 border = new Vector4(pad, pad + sy, pad + sx, pad);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sp.name = "XINGSHU_ComicBox";
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        /// <summary>
        /// Generates a seamless 45-degree Ben-Day halftone dot tileable sprite (<c>Image.Type.Tiled</c>).
        /// </summary>
        internal static Sprite GetHalftoneTileSprite(Color dotColor, int cellSize = 18, float dotRadius = 2.3f)
        {
            string key = $"ht|{ColorKey(dotColor)}|{cellSize}|{dotRadius:0.0}";
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            int s = Mathf.Clamp(cellSize, 10, 32);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_Halftone_Tex",
            };

            Color32[] pixels = new Color32[s * s];
            float half = s * 0.5f;
            float r = dotRadius;

            for (int y = 0; y < s; y++)
            {
                float py = y + 0.5f;
                for (int x = 0; x < s; x++)
                {
                    float px = x + 0.5f;
                    // Two staggered dots per tile cell -> crisp 45-degree manga screen-tone lattice
                    float d1 = MinPeriodicDist(px, py, s * 0.25f, s * 0.25f, s);
                    float d2 = MinPeriodicDist(px, py, s * 0.75f, s * 0.75f, s);
                    float d = Mathf.Min(d1, d2);
                    float a = Mathf.Clamp01(r + 0.5f - d) * dotColor.a;
                    pixels[y * s + x] = (Color32)new Color(dotColor.r, dotColor.g, dotColor.b, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "XINGSHU_Halftone";
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        private static float MinPeriodicDist(float x, float y, float cx, float cy, int period)
        {
            float dx = Mathf.Abs(x - cx);
            if (dx > period * 0.5f) dx = period - dx;
            float dy = Mathf.Abs(y - cy);
            if (dy > period * 0.5f) dy = period - dy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static Sprite GetComicStarKnobSprite(Color ink, Color rimWhite, Color coreFill, Color starFill)
        {
            string key = $"knob|{ColorKey(ink)}|{ColorKey(coreFill)}|{ColorKey(starFill)}";
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_ComicKnob_Tex",
            };

            Color32[] pixels = new Color32[size * size];
            float cx = size * 0.5f - 1.5f;
            float cy = size * 0.5f + 1.5f;
            float outerR = 25.5f;
            float whiteR = 23.0f;
            float inkInnerR = 19.5f;
            float coreR = 16.5f;
            float starR = 11.2f;

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float dx = px - cx;
                    float dy = py - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    // Hard comic ink shadow shifted (+3, -3)
                    float sdx = px - (cx + 3f);
                    float sdy = py - (cy - 3f);
                    float sDist = Mathf.Sqrt(sdx * sdx + sdy * sdy);
                    float shadA = Mathf.Clamp01(outerR + 0.5f - sDist);
                    Color outCol = new Color(ink.r, ink.g, ink.b, shadA);

                    float discA = Mathf.Clamp01(outerR + 0.5f - dist);
                    if (discA > 0.001f)
                    {
                        Color col;
                        if (dist > whiteR)
                        {
                            col = Color.Lerp(rimWhite, ink, Mathf.Clamp01(dist - whiteR + 0.5f));
                        }
                        else if (dist > inkInnerR)
                        {
                            col = Color.Lerp(ink, rimWhite, Mathf.Clamp01(dist - inkInnerR + 0.5f));
                        }
                        else if (dist > coreR)
                        {
                            col = Color.Lerp(coreFill, ink, Mathf.Clamp01(dist - coreR + 0.5f));
                        }
                        else
                        {
                            col = coreFill;
                            float ax = Mathf.Abs(dx) / starR;
                            float ay = Mathf.Abs(dy) / starR;
                            float sm = Mathf.Pow(ax, 0.58f) + Mathf.Pow(ay, 0.58f);
                            float starA = Mathf.Clamp01((1.0f - sm) * 8.0f);
                            if (starA > 0.001f) col = Color.Lerp(col, starFill, starA);
                        }

                        col.a = discA;
                        float invA = 1f - col.a;
                        float finalA = col.a + outCol.a * invA;
                        if (finalA > 0.001f)
                        {
                            outCol.r = (col.r * col.a + outCol.r * outCol.a * invA) / finalA;
                            outCol.g = (col.g * col.a + outCol.g * outCol.a * invA) / finalA;
                            outCol.b = (col.b * col.a + outCol.b * outCol.a * invA) / finalA;
                            outCol.a = finalA;
                        }
                    }

                    pixels[y * size + x] = (Color32)outCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "XINGSHU_ComicKnob";
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        private static Sprite GetComicToggleCheckSprite(Color fill, Color ink, Color mark)
        {
            string key = $"chk|{ColorKey(fill)}|{ColorKey(ink)}|{ColorKey(mark)}";
            if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "XINGSHU_ComicCheck_Tex",
            };

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float r = 7f;
            float innerHalf = half - r - 1f;

            Vector2 p0 = new Vector2(size * 0.24f, size * 0.50f);
            Vector2 p1 = new Vector2(size * 0.43f, size * 0.29f);
            Vector2 p2 = new Vector2(size * 0.77f, size * 0.70f);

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

                    Color col = Color.Lerp(fill, ink, Mathf.Clamp01((dist + 1.8f) / 1.2f));
                    Vector2 pt = new Vector2(px, py);
                    float dSeg = Mathf.Min(XingShuVanillaSkin.DistToSegment(pt, p0, p1), XingShuVanillaSkin.DistToSegment(pt, p1, p2));
                    float checkA = Mathf.Clamp01(3.8f - dSeg);
                    if (checkA > 0.001f) col = Color.Lerp(col, mark, checkA);
                    col.a = shapeA;
                    pixels[y * size + x] = (Color32)col;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8f, 8f, 8f, 8f));
            sp.name = "XINGSHU_ComicCheck";
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
        }

        private static Color HexA(int rgb, float a)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        }

        private static int ColorKey(Color c)
        {
            Color32 c32 = c;
            return (c32.r << 24) | (c32.g << 16) | (c32.b << 8) | c32.a;
        }
    }
}
