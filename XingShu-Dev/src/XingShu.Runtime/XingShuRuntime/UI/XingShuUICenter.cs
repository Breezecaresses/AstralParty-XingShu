using System;
using System.Collections.Generic;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// 功能中心主控制器 (Phase 2B-R4 生产整合版)
    /// 参照游戏设置页的独立导航、深色主框和白色设置卡片构建。
    /// </summary>
    [DefaultExecutionOrder(-9900)]
    internal sealed partial class XingShuUICenter : MonoBehaviour
    {
        internal static XingShuUICenter Instance { get; private set; }

        internal static bool IsOpen => Instance != null && Instance._isOpen;

        private const string CenterScalePrefKey = "XINGSHU_UI_CENTER_SCALE";
        internal const float CenterScaleMin = 0.65f;
        internal const float CenterScaleMax = 1.00f;
        internal const float CenterScaleDefault = 1.00f;

        internal static float PanelScale => XingShuMobileUIHelper.FiniteClamp(
            XingShuConfigService.GetFloat(CenterScalePrefKey, CenterScaleDefault),
            CenterScaleMin,
            CenterScaleMax,
            CenterScaleDefault);

        internal static void SetPanelScale(float scale)
        {
            float clamped = XingShuMobileUIHelper.FiniteClamp(scale, CenterScaleMin, CenterScaleMax, CenterScaleDefault);
            XingShuConfigService.SetFloat(CenterScalePrefKey, clamped);
            XingShuConfigService.Save();
            if (Instance != null)
            {
                Instance.FitPanelToScreen();
                Instance.UpdateSizeCycleLabel();
                if (Instance._board != null) Instance._board.Stale = true;
            }
        }

        internal static void ResetWindowCenter()
        {
            XingShuConfigService.SetFloat(CenterScalePrefKey, CenterScaleDefault);
            XingShuConfigService.Save();
            if (Instance != null)
            {
                if (Instance._mainFrameRt != null) Instance._mainFrameRt.anchoredPosition = Vector2.zero;
                Instance.FitPanelToScreen();
                Instance.UpdateSizeCycleLabel();
            }
        }

        internal static int CenterStyle
        {
            get
            {
                return FittingStyle(XingShuConfigService.GetInt(XingShuConfigKeys.UiCenterDesktopStyle, XingShuConfigKeys.UiCenterDesktopStyleDefault));
            }
        }

        // Both PC and Mobile now use the unified board (3 = tiles, 4 = beside). Legacy UiCenterStyle (0..2) is left untouched for downgrades.
        private static int FittingStyle(int style) =>
            style == 3 || style == 4 ? style : XingShuConfigKeys.UiCenterDesktopStyleDefault;

        /// <summary>Which of the three skins the older pages and windows wear. The board and the side panel lend them the comic one, in their own colours.</summary>
        internal static int SkinStyle => Math.Min(CenterStyle, 2);

        internal static void SetCenterStyle(int style)
        {
            int next = FittingStyle(style);
            if (CenterStyle == next) return;
            XingShuConfigService.SetInt(XingShuConfigKeys.UiCenterDesktopStyle, next);
            XingShuConfigService.Save();
            if (BoardActive)
            {
                Instance._activeBuiltStyle = next;
                Instance._board.Stale = true;
                return;
            }
            if (Instance != null)
            {
                Instance.RebuildCenterUi();
            }
            AssistBallGUI.RefreshQuickMenuSkin();
        }

        internal static void CycleCenterStyle()
        {
            SetCenterStyle(CenterStyle >= 3 ? 7 - CenterStyle : (CenterStyle + 1) % 3);
        }

        internal static string StyleDisplayName(int style)
        {
            switch (style)
            {
                case 1: return "毛玻璃 UI";
                case 2: return "漫画贴纸 UI";
                case 3: return "格子";
                case 4: return "靠边";
                default: return "原版精致 UI";
            }
        }

        internal static string NextStyleLabel(int style)
        {
            switch (style)
            {
                case 0: return "毛玻璃 UI";
                case 1: return "漫画贴纸";
                case 3: return "靠边";
                case 4: return "格子";
                default: return "原版精致";
            }
        }

        internal static bool IsVanillaActive => Instance != null ? Instance._activeBuiltStyle == 0 : CenterStyle == 0;
        internal static bool IsGlassActive => Instance != null ? Instance._activeBuiltStyle == 1 : CenterStyle == 1;
        internal static bool IsComicActive => Instance != null ? Instance._activeBuiltStyle >= 2 : CenterStyle >= 2;

        internal static void ApplyGlassAppearanceLive()
        {
            XingShuGlassSkin.RefreshPaletteFromConfig();
            if (Instance == null || Instance._activeBuiltStyle != 1)
            {
                AssistBallGUI.RefreshQuickMenuSkin();
                return;
            }
            if (Instance._glassBackdropImage != null) Instance._glassBackdropImage.color = XingShuGlassSkin.BackdropDim;
            if (Instance._glassShellImage != null) Instance._glassShellImage.sprite = XingShuGlassSkin.ShellSprite;
            if (Instance._glassRailImage != null) Instance._glassRailImage.sprite = XingShuGlassSkin.RailSprite;
            if (Instance._glassHeaderImage != null)
            {
                Instance._glassHeaderImage.sprite = XingShuGlassSkin.GetRoundedPanelSprite(12, XingShuGlassSkin.HeaderFill, XingShuGlassSkin.DividerLine, 1f);
            }
            Sprite btnSprite = XingShuGlassSkin.ButtonSprite;
            if (Instance._glassBottomBackImg != null) Instance._glassBottomBackImg.sprite = btnSprite;
            if (Instance._glassOrigBtnImg != null) Instance._glassOrigBtnImg.sprite = btnSprite;
            if (Instance._glassSizeBtnImg != null) Instance._glassSizeBtnImg.sprite = btnSprite;
            if (Instance._glassCloseBtnImg != null) Instance._glassCloseBtnImg.sprite = XingShuGlassSkin.GlassCloseButtonSprite;
            if (Instance._glassVerText != null) Instance._glassVerText.color = XingShuGlassSkin.AccentBlue;
            if (Instance._glassBadgeText != null) Instance._glassBadgeText.color = XingShuGlassSkin.AccentMint;
            XingShuGlassSkin.InvalidateRestyleCache();
            Instance.SelectTab(Instance._currentTabIndex);
            AssistBallGUI.RefreshQuickMenuSkin();
        }

        internal static void ApplyComicAppearanceLive()
        {
            XingShuComicSkin.RefreshPaletteFromConfig();
            if (Instance == null || Instance._activeBuiltStyle != 2)
            {
                AssistBallGUI.RefreshQuickMenuSkin();
                return;
            }
            Color accentInk = ComicHeaderAccentTextColor();
            if (Instance._comicBackdropImage != null) Instance._comicBackdropImage.color = XingShuComicSkin.BackdropDim;
            if (Instance._comicShellImage != null) Instance._comicShellImage.sprite = XingShuComicSkin.ShellSprite;
            if (Instance._comicShellHalftone != null) Instance._comicShellHalftone.sprite = XingShuComicSkin.ShellHalftoneSprite;
            if (Instance._comicRailImage != null) Instance._comicRailImage.sprite = XingShuComicSkin.RailSprite;
            if (Instance._comicRailHalftone != null) Instance._comicRailHalftone.sprite = XingShuComicSkin.RailHalftoneSprite;
            if (Instance._comicHeaderImage != null) Instance._comicHeaderImage.sprite = XingShuComicSkin.HeaderBarSprite;
            if (Instance._comicFooterImage != null) Instance._comicFooterImage.sprite = XingShuComicSkin.FooterBarSprite;
            if (Instance._comicBrandSticker != null) Instance._comicBrandSticker.sprite = XingShuComicSkin.TitleStickerSprite;
            if (Instance._comicBrandText != null) Instance._comicBrandText.color = accentInk;
            if (Instance._comicTitleSticker != null) Instance._comicTitleSticker.sprite = XingShuComicSkin.TitleStickerSprite;
            if (Instance._pageTitle != null) Instance._pageTitle.color = accentInk;
            if (Instance._comicPresetBadgeBg != null) Instance._comicPresetBadgeBg.sprite = XingShuComicSkin.PillBadgeSprite;
            if (Instance._comicPresetBadgeText != null)
            {
                Instance._comicPresetBadgeText.text = XingShuComicSkin.ComicPresetNames[XingShuComicSkin.ActivePreset];
                Instance._comicPresetBadgeText.color = XingShuComicSkin.TextPrimary;
            }
            if (Instance._comicVerText != null) Instance._comicVerText.color = XingShuComicSkin.TextMuted;
            if (Instance._comicFooterVerText != null) Instance._comicFooterVerText.color = XingShuComicSkin.TextSecondary;
            if (Instance._comicFooterRepoText != null) Instance._comicFooterRepoText.color = XingShuComicSkin.TextMuted;
            if (Instance._comicBottomSwitchImg != null) Instance._comicBottomSwitchImg.sprite = XingShuComicSkin.ButtonGoldSprite;
            if (Instance._comicBottomSwitchText != null) Instance._comicBottomSwitchText.color = XingShuComicSkin.ButtonGoldText;
            if (Instance._comicSwitchBtnImg != null) Instance._comicSwitchBtnImg.sprite = XingShuComicSkin.ButtonGoldSprite;
            if (Instance._comicSwitchBtnText != null) Instance._comicSwitchBtnText.color = XingShuComicSkin.ButtonGoldText;
            if (Instance._comicSizeBtnImg != null) Instance._comicSizeBtnImg.sprite = XingShuComicSkin.ButtonSprite;
            if (Instance._sizeCycleLabel != null) Instance._sizeCycleLabel.color = XingShuComicSkin.TextPrimary;
            if (Instance._comicCloseBtnImg != null) Instance._comicCloseBtnImg.sprite = XingShuComicSkin.ButtonCloseSprite;
            if (Instance._comicFooterCloseImg != null) Instance._comicFooterCloseImg.sprite = XingShuComicSkin.ButtonAccentSprite;
            if (Instance._comicFooterCloseText != null) Instance._comicFooterCloseText.color = XingShuComicSkin.ButtonAccentText;
            for (int i = 0; i < Instance._comicDividerBgs.Count; i++)
            {
                Image bg = Instance._comicDividerBgs[i];
                if (bg == null) continue;
                bg.sprite = XingShuComicSkin.TapeDividerSprite;
                Text divTxt = bg.GetComponentInChildren<Text>();
                if (divTxt != null) divTxt.color = XingShuComicSkin.HeaderAccent;
            }
            XingShuComicSkin.InvalidateRestyleCache();
            Instance.SelectTab(Instance._currentTabIndex);
            AssistBallGUI.RefreshQuickMenuSkin();
        }

        private static Color ComicHeaderAccentTextColor()
        {
            Color c = XingShuComicSkin.HeaderAccent;
            float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            return lum > 0.62f ? XingShuComicSkin.InkColor : Color.white;
        }

        private bool _isOpen;
        private int _activeBuiltStyle;
        private Canvas _canvas;
        private CanvasScaler _canvasScaler;
        private GraphicRaycaster _raycaster;
        private CanvasGroup _canvasGroup;
        private RectTransform _logicalRootRt;
        private RectTransform _mainFrameRt;
        private Text _pageTitle;
        private Text _hotkeyHint;
        private Text _sizeCycleLabel;
        private int _hotkeyRevision = -1;
        private float _preferredScale = 1f;
        private GameObject _contentArea;
        private Image _glassBackdropImage;
        private Image _glassShellImage;
        private Image _glassRailImage;
        private Image _glassHeaderImage;
        private Image _glassBottomBackImg;
        private Image _glassOrigBtnImg;
        private Image _glassSizeBtnImg;
        private Image _glassCloseBtnImg;
        private Text _glassVerText;
        private Text _glassBadgeText;
        private Image _comicBackdropImage;
        private Image _comicShellImage;
        private Image _comicShellHalftone;
        private Image _comicRailImage;
        private Image _comicRailHalftone;
        private Image _comicHeaderImage;
        private Image _comicFooterImage;
        private Image _comicBrandSticker;
        private Text _comicBrandText;
        private Image _comicTitleSticker;
        private Image _comicPresetBadgeBg;
        private Text _comicPresetBadgeText;
        private Text _comicVerText;
        private Text _comicFooterVerText;
        private Text _comicFooterRepoText;
        private Image _comicBottomSwitchImg;
        private Text _comicBottomSwitchText;
        private Image _comicSwitchBtnImg;
        private Text _comicSwitchBtnText;
        private Image _comicSizeBtnImg;
        private Image _comicCloseBtnImg;
        private Image _comicFooterCloseImg;
        private Text _comicFooterCloseText;
        private readonly List<Image> _comicDividerBgs = new List<Image>();
        private XingShuGameSpeedView _gameSpeedView;
        private XingShuHandCardView _handCardView;
        private XingShuHandOrganizerView _handOrganizerView;
        private XingShuActionAssistView _actionAssistView;
        private XingShuKnockbackView _knockbackView;
        private XingShuMonsterActionView _monsterActionView;
        private XingShuMonsterForkArrowView _monsterForkArrowView;
        private XingShuLandingThreatView _landingThreatView;
        private XingShuWatchAssistantView _watchAssistantView;
        private XingShuMonsterCooldownView _monsterCooldownView;
        private XingShuEventSpawnView _eventSpawnView;
        private XingShuCombatPointsView _combatPointsView;
        private XingShuCombatCardPointsView _combatCardPointsView;
        private XingShuCombatDetailView _combatDetailView;
        private XingShuBattleProfileView _battleProfileView;
        private XingShuMegathDamageView _megathDamageView;
        private XingShuSkillChoiceView _skillChoiceView;
        private XingShuPartyDetectorView _partyDetectorView;
        private XingShuPlayerCombatHudView _playerCombatHudView;
        private XingShuPlayerStarBuffView _playerStarBuffView;
        private XingShuStaticPortraitView _staticPortraitView;
        private XingShuReplayView _replayView;
        private XingShuFreeCameraView _freeCameraView;
        private XingShuActionGuardView _actionGuardView;
        private XingShuAutoSocialView _autoSocialView;
        private XingShuAutoPraiseView _autoPraiseView;
        private XingShuAutoScreenshotView _autoScreenshotView;
        private XingShuColorNameView _colorNameView;
        private XingShuLazyHelperView _lazyHelperView;
        private XingShuSelectRoleMapView _selectRoleMapView;
        private XingShuBattleStatsView _battleStatsView;
        private XingShuShopTrackerView _shopTrackerView;
        private XingShuChipTrackerView _chipTrackerView;
        private XingShuVoiceSubtitleView _voiceSubtitleView;
        private XingShuFpsUnlockView _fpsUnlockView;
        private XingShuRoomRecordView _roomRecordView;
        private XingShuPopupSkipView _popupSkipView;
        private XingShuSkipAnimationView _skipAnimationView;
        private XingShuAdvancedSettingsView _advancedSettingsView;
        private XingShuHotkeySettingsView _hotkeySettingsView;
        private XingShuLobbyBgView _lobbyBgView;
        private XingShuPluginHubView _pluginHubView;
        private readonly Dictionary<int, IXingShuExternalPage> _externalPagesByTabId = new Dictionary<int, IXingShuExternalPage>();
        private readonly Dictionary<int, (GameObject Root, Action Sync)> _tabViews = new Dictionary<int, (GameObject, Action)>();
        private GameObject _comingSoonView;
        private Text _comingSoonText;

        private XingShuUIDragHandle _dragHandle;
        private int _lastScreenWidth;
        private int _lastScreenHeight;
        private Rect _lastSafeScreenRect;

        private struct TabNavEntry
        {
            internal int TabId;
            internal Button Button;
            internal Image Bg;
            internal Image Dot;
            internal Text Label;
            internal bool IsPill;
        }

        private readonly List<TabNavEntry> _tabEntries = new List<TabNavEntry>();
        private int _currentTabIndex = 0;

        private static readonly int[] DISPLAY_TAB_ORDER = new int[]
        {
            0,  // 游戏变速 (game-speed，含思考时间倍数)
            43, // 跳过动画 (skip-animation)
            1,  // 手牌监视 (hand-monitor)
            25, // 手牌整理 (hand-organizer)
            26, // 行动辅助 (action-assist)
            35, // 落点受击预警 (landing-threat-count)
            36, // 好友一键观战 (friend-watch)
            52, // 好友聊天 (friend-chat)
            2,  // 击飞预测 (knockback-preview)
            11, // 怪物索敌路线 (monster-route)
            34, // 分叉路口箭头 (monster-fork-arrows)
            12, // 怪物状态 (monster-status)
            28, // 事件刷怪预警 (event-spawn-preview)
            46, // 筹码价格 (chip-price)
            13, // 防御闪避提示助手 (defense-hint)
            14, // 战斗牌点数 (combat-card-points)
            41, // 更详细的进战数据 (combat-detail-hud)
            15, // 角色伤害理解 (megath-damage)
            29, // 技能选牌透视 (skill-choice-showcase)
            32, // 组队开黑查询 (party-detector)
            42, // 局内查看主页 (battle-profile)
            48, // 任务面板 (mission-panel)
            49, // 角色专属 (hero-tools)
            50, // 畸变辅助 (mutator-aid)
            19, // 信誉与车队 (credit-guard)
            16, // 角色状态 (player-combat-hud)
            17, // 角色Buff (player-star-buffs)
            7,  // 对局伤害统计 (battle-stats)
            30, // 商店购牌追踪 (shop-tracker)
            31, // 筹码选择追踪 (chip-tracker)
            22, // 选人地图 (select-map-name)
            6,  // 战局守护 (action-guard)
            18, // 自动致谢 (auto-thanks)
            51, // 快捷短语 (quick-phrases)
            20, // 结算点赞 (auto-praise)
            21, // 结算截图 (auto-screenshot)
            33, // 彩色名字 (color-nickname)
            37, // 角色语音字幕 (voice-subtitle)
            24, // 懒人助手 (lazy-helper)
            39, // 房间记录助手 (room-record-helper)
            40, // 弹窗跳过加速 (popup-skip-boost)
            47, // 自动置前 (bring-to-front)
            38, // 帧率解锁 (fps-unlock)
            5,  // 自由镜头 (free-camera)
            4,  // 录像回放 (replay-player)
            10, // 大厅背景 (lobby-background)
            44, // 立绘版本 (portrait-choice)
            45, // 自定义手牌 (card-art-choice)
            3,  // 立绘替换 (static-portraits)
            8,  // 高级设置
            9   // 快捷键
        };

        private static readonly string[] TAB_NAMES = new string[]
        {
            "游戏变速",       // 0
            "手牌监视",       // 1
            "击飞预测",       // 2
            "模组加载",       // 3
            "录像回放",       // 4
            "自由镜头",       // 5
            "战局守护",       // 6
            "对局伤害统计",   // 7
            "高级设置",       // 8
            "快捷键",         // 9
            "大厅背景",       // 10
            "怪物索敌路线",     // 11
            "怪物状态",         // 12
            "防御闪避提示助手", // 13
            "战斗牌点数",     // 14
            "角色伤害理解",   // 15
            "角色状态",       // 16
            "Buff与关键筹码", // 17
            "自动快捷致谢",   // 18
            "信誉与车队",     // 19
            "结算自动点赞",   // 20
            "结算自动截图",   // 21
            "选人地图",       // 22
            "插件与引擎",     // 23 (双皮肤通用核心引擎宿主总览)
            "懒人助手",       // 24
            "手牌整理",       // 25
            "行动辅助",       // 26
            "思考时间",       // 27
            "事件刷怪预警",   // 28
            "技能选牌透视",   // 29
            "商店购牌追踪",   // 30
            "筹码选择追踪",   // 31
            "组队开黑查询",   // 32
            "彩色动态名字",   // 33
            "分叉路口箭头",   // 34
            "落点受击预警",   // 35
            "好友一键观战",   // 36
            "角色语音字幕",   // 37
            "帧率解锁",       // 38
            "房间记录助手",   // 39
            "弹窗跳过加速",   // 40
            "进战详细数据",   // 41
            "局内查看主页",   // 42
            "跳过动画",       // 43
            "立绘版本",       // 44
            "自定义手牌",     // 45
            "筹码价格",        // 46
            "自动置前",        // 47
            "任务面板",        // 48
            "角色专属",        // 49
            "畸变辅助",        // 50
            "快捷短语",        // 51
            "好友聊天"         // 52
        };

        internal static void Install(GameObject host)
        {
            if (host != null && host.GetComponent<XingShuUICenter>() == null)
            {
                host.AddComponent<XingShuUICenter>();
                Debug.Log("[XingShu Plugin] 功能中心 (XingShuUICenter) 已成功初始化");
            }
            try
            {
                AssistBall.RegisterAction("xingshu_center", "星枢功能中心", Toggle, 10, "打开星枢玩家实用功能中心", "🛠", () => IsOpen);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu AssistBall] 注册功能中心动作异常: " + ex.Message);
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(this);
                return;
            }

            XingShuNativeGameUI.EnsureLoaded(ApplyNativeBindingsOnReady);
            XingShuCenterPluginHost.PagesChanged += OnExternalPagesChanged;
            XingShuRuntime.Engine.XingShuPluginEngine.PluginsChanged += OnExternalPagesChanged;
            _currentTabIndex = FirstAvailableTab();
            BuildCenterCanvas();
            SetOpenState(false);
            XingShuOverlayInput.Register(this, () => _board != null ? _boardCovers.width > 0f : _isOpen,
                () => _board != null ? _boardCovers : new Rect(0f, 0f, Screen.width, Screen.height));
            XingShuOverlayInput.Register(this, () => _board != null && _boardNews.width > 0f, () => _boardNews);
        }

        private void OnExternalPagesChanged()
        {
            if (this == null) return;
            if (_board != null)
            {
                _boardAnew = true;
                return;
            }
            RebuildCenterUi();
        }

        internal static void NotifyOfficialModulesChanged()
        {
            if (Instance == null) return;
            if (Instance._board != null)
            {
                Instance._boardAnew = Instance._boardModules = true;
                return;
            }
            if (!Instance.IsTabAvailableCurrentStyle(Instance._currentTabIndex) || Instance._currentTabIndex == 23)
            {
                Instance._currentTabIndex = FirstAvailableTab();
            }
            Instance.RebuildCenterUi();
        }

        private void RebuildCenterUi()
        {
            bool wasOpen = _isOpen;
            if (_canvas != null)
            {
                Destroy(_canvas.gameObject);
                _canvas = null;
            }
            _tabEntries.Clear();
            _tabViews.Clear();
            _externalPagesByTabId.Clear();
            _comicDividerBgs.Clear();
            XingShuGlassSkin.InvalidateRestyleCache();
            XingShuVanillaSkin.InvalidateRestyleCache();
            XingShuComicSkin.InvalidateRestyleCache();
            _canvasScaler = null;
            _raycaster = null;
            _canvasGroup = null;
            _logicalRootRt = null;
            _mainFrameRt = null;
            _dragHandle = null;
            _pageTitle = null;
            _hotkeyHint = null;
            _sizeCycleLabel = null;
            _pluginHubView = null;
            _glassBackdropImage = null;
            _glassShellImage = null;
            _glassRailImage = null;
            _glassHeaderImage = null;
            _glassBottomBackImg = null;
            _glassOrigBtnImg = null;
            _glassSizeBtnImg = null;
            _glassCloseBtnImg = null;
            _glassVerText = null;
            _glassBadgeText = null;
            _comicBackdropImage = null;
            _comicShellImage = null;
            _comicShellHalftone = null;
            _comicRailImage = null;
            _comicRailHalftone = null;
            _comicHeaderImage = null;
            _comicFooterImage = null;
            _comicBrandSticker = null;
            _comicBrandText = null;
            _comicTitleSticker = null;
            _comicPresetBadgeBg = null;
            _comicPresetBadgeText = null;
            _comicVerText = null;
            _comicFooterVerText = null;
            _comicFooterRepoText = null;
            _comicBottomSwitchImg = null;
            _comicBottomSwitchText = null;
            _comicSwitchBtnImg = null;
            _comicSwitchBtnText = null;
            _comicSizeBtnImg = null;
            _comicCloseBtnImg = null;
            _comicFooterCloseImg = null;
            _comicFooterCloseText = null;

            BuildCenterCanvas();
            SetOpenState(wasOpen);
        }

        private void ApplyNativeBindingsOnReady()
        {
            if (this == null || _canvas == null || _activeBuiltStyle != 0) return;
            SelectTab(_currentTabIndex);
        }

        private void OnDestroy()
        {
            XingShuCenterPluginHost.PagesChanged -= OnExternalPagesChanged;
            XingShuRuntime.Engine.XingShuPluginEngine.PluginsChanged -= OnExternalPagesChanged;
            if (Instance == this)
            {
                XingShuHotkeys.CancelCapture();
                XingShuUIAssetService.Cleanup();
                Instance = null;
            }
        }

        private void Update()
        {
            XingShuNativeGameUI.TickEnsureLoaded();
            XingShuHotkeys.PollCapture();
            if (XingShuHotkeys.TryConsume(XingShuShortcut.Center, "XingShu.UICenter"))
            {
                Toggle();
            }
            else if (_board != null && XingShuHotkeys.TryConsumeWhileTyping(XingShuShortcut.Center, "XingShu.UICenter"))
            {
                Toggle();
            }

            if (_board != null)
            {
                TickBoard();
                return;
            }
            if (_isOpen)
            {
                if (_hotkeyHint != null && _hotkeyRevision != XingShuHotkeys.Revision)
                {
                    _hotkeyRevision = XingShuHotkeys.Revision;
                    _hotkeyHint.text = XingShuMobileUIHelper.IsMobile ? "拖动顶部移动面板" : XingShuHotkeys.Display(XingShuShortcut.Center) + " 打开 / 收起";
                }
                // 分辨率变化自适应 Clamp (0 GC / 仅变化时触发)
                if (_lastScreenWidth != Screen.width || _lastScreenHeight != Screen.height || _lastSafeScreenRect != XingShuMobileUIHelper.SafeScreenRect)
                {
                    _lastScreenWidth = Screen.width;
                    _lastScreenHeight = Screen.height;
                    _lastSafeScreenRect = XingShuMobileUIHelper.SafeScreenRect;
                    FitPanelToScreen();
                    if (_dragHandle != null)
                    {
                        _dragHandle.ClampPosition();
                    }
                }

                // 页面数据同步 (无变更 0 GC / 0 UI 写入)
                if (_tabViews.TryGetValue(_currentTabIndex, out var activeView))
                {
                    if (activeView.Sync != null) activeView.Sync();
                }
            }
        }

        private void LateUpdate()
        {
            if (!_isOpen) return;
            if (_board != null)
            {
                if (_boardPageShown && _boardPageRoot != null) XingShuComicSkin.RestylePageForComicFast(_boardPageRoot);
                return;
            }
            if (_tabViews.TryGetValue(_currentTabIndex, out var activeView) && activeView.Root != null)
            {
                if (_activeBuiltStyle == 1)
                {
                    XingShuGlassSkin.RestylePageForGlassFast(activeView.Root);
                }
                else if (_activeBuiltStyle == 2)
                {
                    XingShuComicSkin.RestylePageForComicFast(activeView.Root);
                }
                else
                {
                    XingShuVanillaSkin.RestylePageFast(activeView.Root);
                }
            }
        }

        internal static void Open()
        {
            if (Instance != null)
            {
                Instance.SetOpenState(true);
            }
        }

        internal static void OpenHotkeySettingsPage()
        {
            if (Instance == null) return;
            Instance.SetOpenState(true);
            Instance.SelectTab(9);
        }

        internal static void OpenGameSpeedPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(0);
            }
        }

        internal static void ToggleGameSpeedPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT GameSpeed
                Instance.SetOpenState(true);
                Instance.SelectTab(0);
            }
            else if (Instance._currentTabIndex == 0)
            {
                // CASE B: Center OPEN && Current Page == GameSpeed -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != GameSpeed -> KEEP OPEN, SELECT GameSpeed
                Instance.SelectTab(0);
            }
        }

        internal static void OpenHandCardPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(1);
            }
        }

        internal static void ToggleHandCardPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT HandCard
                Instance.SetOpenState(true);
                Instance.SelectTab(1);
            }
            else if (Instance._currentTabIndex == 1)
            {
                // CASE B: Center OPEN && Current Page == HandCard -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != HandCard -> KEEP OPEN, SELECT HandCard
                Instance.SelectTab(1);
            }
        }

        internal static void OpenHandOrganizerPage()
        {
            if (Instance != null && TabAvailable(25))
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(25);
            }
        }

        internal static void ToggleHandOrganizerPage()
        {
            if (Instance == null || !TabAvailable(25)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(25);
            }
            else if (Instance._currentTabIndex == 25)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(25);
            }
        }

        internal static void OpenLazyHelperPage()
        {
            if (Instance != null && TabAvailable(24))
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(24);
            }
        }

        internal static void ToggleFriendWatchPage()
        {
            if (Instance == null || !TabAvailable(36)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(36);
            }
            else if (Instance._currentTabIndex == 36)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(36);
            }
        }

        internal static void ToggleLazyHelperPage()
        {
            if (Instance == null || !TabAvailable(24)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(24);
            }
            else if (Instance._currentTabIndex == 24)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(24);
            }
        }

        internal static void OpenKnockbackPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(2);
            }
        }

        internal static void OpenStaticPortraitPage()
        {
            if (!TabAvailable(3)) return;
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(3);
            }
        }

        internal static void ToggleStaticPortraitPage()
        {
            if (!TabAvailable(3)) return;
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT StaticPortrait
                Instance.SetOpenState(true);
                Instance.SelectTab(3);
            }
            else if (Instance._currentTabIndex == 3)
            {
                // CASE B: Center OPEN && Current Page == StaticPortrait -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != StaticPortrait -> KEEP OPEN, SELECT StaticPortrait
                Instance.SelectTab(3);
            }
        }

        internal static void OpenReplayPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(4);
            }
        }

        internal static void ToggleReplayPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT Replay
                Instance.SetOpenState(true);
                Instance.SelectTab(4);
            }
            else if (Instance._currentTabIndex == 4)
            {
                // CASE B: Center OPEN && Current Page == Replay -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != Replay -> KEEP OPEN, SELECT Replay
                Instance.SelectTab(4);
            }
        }

        internal static void OpenFreeCameraPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(5);
            }
        }

        internal static void ToggleFreeCameraPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT FreeCamera
                Instance.SetOpenState(true);
                Instance.SelectTab(5);
            }
            else if (Instance._currentTabIndex == 5)
            {
                // CASE B: Center OPEN && Current Page == FreeCamera -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != FreeCamera -> KEEP OPEN, SELECT FreeCamera
                Instance.SelectTab(5);
            }
        }

        internal static void OpenActionGuardPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(6);
            }
        }

        internal static void ToggleActionGuardPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                // CASE A: Center CLOSED -> OPEN and SELECT ActionGuard
                Instance.SetOpenState(true);
                Instance.SelectTab(6);
            }
            else if (Instance._currentTabIndex == 6)
            {
                // CASE B: Center OPEN && Current Page == ActionGuard -> CLOSE Center
                Instance.SetOpenState(false);
            }
            else
            {
                // CASE C: Center OPEN && Current Page != ActionGuard -> KEEP OPEN, SELECT ActionGuard
                Instance.SelectTab(6);
            }
        }

        internal static void OpenBattleStatsPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(7);
            }
        }

        internal static void OpenShopTrackerPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(30);
            }
        }

        internal static void OpenChipTrackerPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(31);
            }
        }

        internal static void OpenGameInsightPage()
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(15);
            }
        }

        internal static void OpenPartyDetectorPage()
        {
            if (Instance != null && TabAvailable(32))
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(32);
            }
        }

        internal static void ToggleBattleStatsPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(7);
            }
            else if (Instance._currentTabIndex == 7)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(7);
            }
        }

        internal static void OpenLobbyBgPage()
        {
            if (Instance == null || !TabAvailable(10)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
            }
            Instance.SelectTab(10);
        }

        internal static void OpenColorNamePage()
        {
            if (Instance == null || !TabAvailable(33)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
            }
            Instance.SelectTab(33);
        }

        internal static void ToggleLobbyBgPage()
        {
            if (Instance == null || !TabAvailable(10)) return;
            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(10);
            }
            else if (Instance._currentTabIndex == 10)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(10);
            }
        }

        internal static void OpenAdvancedSettings(string focusSection = null)
        {
            if (Instance != null)
            {
                if (!Instance._isOpen)
                {
                    Instance.SetOpenState(true);
                }
                Instance.SelectTab(8);
                if (Instance._advancedSettingsView != null && !string.IsNullOrEmpty(focusSection))
                {
                    Instance._advancedSettingsView.FocusSection(focusSection);
                }
            }
        }

        internal static void OpenAdvancedSettingsPage()
        {
            OpenAdvancedSettings(null);
        }

        internal static void ApplyUserScale(float scale)
        {
            if (Instance != null && Instance._mainFrameRt != null)
            {
                if (!XingShuMobileUIHelper.IsMobile)
                {
                    scale = XingShuMobileUIHelper.FiniteClamp(scale, XingShuConfigKeys.FunctionCenterDesktopScaleMin, XingShuConfigKeys.FunctionCenterDesktopScaleMax, XingShuConfigKeys.FunctionCenterDesktopScaleDefault);
                }
                else
                {
                    scale = Mathf.Clamp(scale, XingShuConfigKeys.MobileUserScaleMin, XingShuConfigKeys.MobileUserScaleMax);
                }
                Instance._preferredScale = scale;
                Instance.FitPanelToScreen();
                if (Instance._dragHandle != null)
                {
                    Instance._dragHandle.ClampPosition();
                }
            }
        }

        internal static void ToggleAdvancedSettingsPage()
        {
            if (Instance == null) return;

            if (!Instance._isOpen)
            {
                Instance.SetOpenState(true);
                Instance.SelectTab(8);
            }
            else if (Instance._currentTabIndex == 8)
            {
                Instance.SetOpenState(false);
            }
            else
            {
                Instance.SelectTab(8);
            }
        }

        internal static void Close()
        {
            if (Instance != null)
            {
                Instance.SetOpenState(false);
            }
        }

        internal static void Toggle()
        {
            if (Instance != null)
            {
                Instance.SetOpenState(!Instance._isOpen);
            }
        }

        private void SetOpenState(bool open)
        {
            if (_board != null)
            {
                SetBoardOpen(open);
                return;
            }
            if (!open) XingShuHotkeys.CancelCapture();
            _isOpen = open;
            if (_canvas != null)
            {
                _canvas.enabled = open;
            }
            if (_raycaster != null)
            {
                _raycaster.enabled = open;
            }
            if (_canvasGroup != null)
            {
                _canvasGroup.interactable = open;
                _canvasGroup.blocksRaycasts = open;
            }
            if (!open) DropSelection();

            if (open)
            {
                XingShuUITheme.RefreshFonts(_canvas != null ? _canvas.gameObject : null, _activeBuiltStyle != 0);
                XingShuCentralInputManager.EnsureEventSystemAvailable("XingShu.UICenter");
                SelectTab(_currentTabIndex);
                FitPanelToScreen();
                if (PanelScale < 0.99f && _dragHandle != null)
                {
                    _dragHandle.ClampPosition();
                }

                // 互斥门禁: 打开新功能中心时确保关闭旧功能助手菜单 (Simultaneous Visible: 0)
                try
                {
                    XingShuRuntime.Utilities.AssistBallGUI assistBall = UnityEngine.Object.FindObjectOfType<XingShuRuntime.Utilities.AssistBallGUI>();
                    if (assistBall != null)
                    {
                        assistBall.SetMenuOpen(false);
                    }
                }
                catch { }
            }
        }

        private bool IsTypedInto()
        {
            EventSystem es = EventSystem.current;
            GameObject selected = es != null ? es.currentSelectedGameObject : null;
            if (selected == null || _canvas == null || !selected.transform.IsChildOf(_canvas.transform)) return false;
            // It stays selected after Enter or Esc has ended the typing.
            InputField input = selected.GetComponent<InputField>();
            return input != null && input.isFocused;
        }

        private void DropSelection()
        {
            try
            {
                EventSystem es = EventSystem.current ?? XingShuCentralInputManager.Instance?.CurrentAvailableEventSystem;
                if (es != null && _canvas != null && es.currentSelectedGameObject != null
                    && es.currentSelectedGameObject.transform.IsChildOf(_canvas.transform))
                {
                    InputField input = es.currentSelectedGameObject.GetComponent<InputField>();
                    if (input != null) input.DeactivateInputField();
                    es.SetSelectedGameObject(null);
                }
            }
            catch { }
        }

        internal static string GetShortRuntimeVersion()
        {
            string shortVer = XingShu.Runtime.XingShuRuntimeHost.RuntimeVersion;
            int rIdx = shortVer.LastIndexOf("-r", StringComparison.OrdinalIgnoreCase);
            if (rIdx >= 0 && rIdx + 1 < shortVer.Length) return shortVer.Substring(rIdx + 1);
            int pIdx = shortVer.LastIndexOf("preview", StringComparison.OrdinalIgnoreCase);
            if (pIdx >= 0) return "p" + shortVer.Substring(pIdx + 7);
            return shortVer;
        }

        private void BuildCenterCanvas()
        {
            _activeBuiltStyle = CenterStyle;
            if (_activeBuiltStyle >= 3)
            {
                BuildBoardCanvas();
                return;
            }
            if (_activeBuiltStyle == 1)
            {
                BuildGlassCenterCanvas();
                return;
            }
            if (_activeBuiltStyle == 2)
            {
                BuildComicCenterCanvas();
                return;
            }

            // 0. 核心生产资产运行时确定性自检
            XingShuUIAssetService.ValidateCoreAssets();

            // 1. Root Canvas (1920x1080 双端统一适配)
            GameObject canvasGo = new GameObject("XINGSHU_UICenter_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 31000;
            _canvas.pixelPerfect = false;

            float ss = ComputeCanvasSupersample(Screen.height);
            CanvasScaler scaler = _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            _raycaster = canvasGo.AddComponent<GraphicRaycaster>();
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            GameObject logicalRoot = XingShuUIFactory.CreateUIObject("LogicalRoot_1080p", canvasGo);
            _logicalRootRt = Place(logicalRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));

            // 2. 柔和深幕遮罩，点击空白处收起
            GameObject backdropGo = XingShuUIFactory.CreateUIObject("Backdrop", logicalRoot);
            RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero;
            backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero;
            backdropRt.offsetMax = Vector2.zero;

            Image backdropImg = backdropGo.AddComponent<Image>();
            backdropImg.sprite = XingShuUIAssetService.WhiteSprite;
            backdropImg.color = XingShuVanillaSkin.BackdropDim;
            backdropImg.type = Image.Type.Simple;

            Button backdropBtn = backdropGo.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            // 3. 精致一体化居中主框架（保留星引擎深炭灰+星光金+玫粉基因，不再与大厅底部信息/侧栏碰撞）
            GameObject mainFrame = XingShuUIFactory.CreateUIObject("MainFrame_Vanilla", logicalRoot);
            _mainFrameRt = mainFrame.GetComponent<RectTransform>();
            _mainFrameRt.anchorMin = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchorMax = new Vector2(0.5f, 0.5f);
            _mainFrameRt.pivot = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchoredPosition = Vector2.zero;
            _mainFrameRt.sizeDelta = new Vector2(1480f, 920f);

            float userScale = XingShuConfigService.GetFloat(XingShuConfigKeys.MobileUserScale, XingShuConfigKeys.MobileUserScaleDefault);
            if (!XingShuMobileUIHelper.IsMobile)
            {
                float safeScale = XingShuMobileUIHelper.FiniteClamp(userScale, XingShuConfigKeys.FunctionCenterDesktopScaleMin, XingShuConfigKeys.FunctionCenterDesktopScaleMax, XingShuConfigKeys.FunctionCenterDesktopScaleDefault);
                if (safeScale != userScale)
                {
                    XingShuConfigService.SetFloat(XingShuConfigKeys.MobileUserScale, safeScale);
                    XingShuConfigService.Save();
                    userScale = safeScale;
                }
            }
            else
            {
                userScale = Mathf.Clamp(userScale, XingShuConfigKeys.MobileUserScaleMin, XingShuConfigKeys.MobileUserScaleMax);
            }
            _preferredScale = userScale;
            FitPanelToScreen();

            Image shellImg = mainFrame.AddComponent<Image>();
            shellImg.sprite = XingShuVanillaSkin.ShellSprite;
            shellImg.type = Image.Type.Sliced;
            shellImg.color = Color.white;
            XingShuUIFactory.AddShadow(mainFrame, new Color(0f, 0f, 0f, 0.42f), new Vector2(0f, -12f));
            mainFrame.AddComponent<RectMask2D>();

            // 轻量暗纹底图（16% 透明度，保留原版质感且不喧宾夺主）
            Image darkPattern = XingShuUIFactory.CreateImage(mainFrame, "DarkPatternLayer", XingShuUIAssetService.WhiteSprite, new Color(1f, 1f, 1f, 0.01f));
            XingShuDetailLayout.Fill(darkPattern.rectTransform, 6f, 6f, 6f, 6f);
            darkPattern.raycastTarget = false;
            XingShuNativeGameUI.Bind(darkPattern, XingShuNativeSprite.DarkPattern, Image.Type.Tiled, false, new Color(1f, 1f, 1f, 0.16f));

            // 4. 左侧一体化导航栏
            GameObject leftCol = XingShuUIFactory.CreateUIObject("VanillaSidebarColumn", mainFrame);
            Place(leftCol, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(12f, 12f), new Vector2(260f, -24f));
            Image railImg = leftCol.AddComponent<Image>();
            railImg.sprite = XingShuVanillaSkin.RailSprite;
            railImg.type = Image.Type.Sliced;
            railImg.color = Color.white;

            // 品牌区 + 星光金版本胶囊
            Text brandTitle = XingShuUIFactory.CreateText(leftCol, "VanillaBrand", "星枢 · 原版精致", 17, XingShuVanillaSkin.TextOnDark, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(brandTitle.gameObject, Vector2.up, Vector2.one, Vector2.up, new Vector2(16f, -12f), new Vector2(-32f, 26f));
            brandTitle.raycastTarget = false;

            GameObject verPill = XingShuUIFactory.CreateUIObject("VanillaVerPill", leftCol);
            Place(verPill, Vector2.up, Vector2.up, Vector2.up, new Vector2(16f, -42f), new Vector2(72f, 22f));
            Image verPillImg = verPill.AddComponent<Image>();
            verPillImg.sprite = XingShuVanillaSkin.TitleTagSprite;
            verPillImg.type = Image.Type.Sliced;
            verPillImg.color = Color.white;
            verPillImg.raycastTarget = false;
            Text verPillTxt = XingShuUIFactory.CreateText(verPill, "Text", GetShortRuntimeVersion(), 11, XingShuVanillaSkin.TextOnGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            XingShuDetailLayout.Fill(verPillTxt.rectTransform, 4f, 0f, 4f, 0f);
            verPillTxt.raycastTarget = false;

            Text subBrand = XingShuUIFactory.CreateText(leftCol, "VanillaSubBrand", "Astral Core", 11, XingShuVanillaSkin.TextOnDarkSoft, TextAnchor.MiddleLeft);
            Place(subBrand.gameObject, Vector2.up, Vector2.one, Vector2.up, new Vector2(96f, -42f), new Vector2(-112f, 22f));
            subBrand.raycastTarget = false;

            // 可滚动标签区
            GameObject sideScrollWrap = XingShuUIFactory.CreateUIObject("VanillaSidebarScrollWrap", leftCol);
            Place(sideScrollWrap, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(-12f, -130f));
            ScrollRect sideScroll = XingShuUIFactory.CreateVerticalScrollView(sideScrollWrap, "SidebarScroll", out GameObject sidebar);
            sideScroll.scrollSensitivity = 36f;
            Transform sbBar = sideScroll.transform.Find("VerticalScrollbar");
            if (sbBar != null) sbBar.gameObject.SetActive(false);
            VerticalLayoutGroup layout = sidebar.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 8);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _tabEntries.Clear();
            _externalPagesByTabId.Clear();

            for (int k = 0; k < DISPLAY_TAB_ORDER.Length; k++)
            {
                int tabId = DISPLAY_TAB_ORDER[k];
                if (!TabAvailable(tabId)) continue;
                if (tabId == 8) AddVanillaSidebarDivider(sidebar, "系统设置");
                AddVanillaSidebarTab(sidebar, tabId, TAB_NAMES[tabId], tabId == _currentTabIndex);
            }

            AddVanillaSidebarDivider(sidebar, "插件引擎");
            AddVanillaSidebarTab(sidebar, 23, "插件与引擎", _currentTabIndex == 23);

            IXingShuExternalPage[] extPages = XingShuCenterPluginHost.GetPagesSnapshot();
            for (int i = 0; i < extPages.Length; i++)
            {
                IXingShuExternalPage ext = extPages[i];
                if (ext == null || !ext.IsAvailable()) continue;
                int extId = 1000 + i;
                _externalPagesByTabId[extId] = ext;
                AddVanillaSidebarTab(sidebar, extId, ext.Title, _currentTabIndex == extId);
            }

            // 侧栏底部快捷切换皮肤按钮
            Button bottomSwitchBtn = XingShuUIFactory.CreateButton(leftCol, "SwitchNextStyleQuick", NextStyleLabel(0),
                XingShuVanillaSkin.ButtonDarkSprite, Color.white, XingShuVanillaSkin.TextOnDark, CycleCenterStyle, 12);
            Place(bottomSwitchBtn.gameObject, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(12f, 12f), new Vector2(-24f, 36f));

            // 5. 右侧主内容区域（顶部精致标题栏 + 中部滚动画布 + 底部紧凑状态条）
            GameObject rightArea = XingShuUIFactory.CreateUIObject("VanillaRightArea", mainFrame);
            RectTransform rightRt = rightArea.GetComponent<RectTransform>();
            rightRt.anchorMin = Vector2.zero;
            rightRt.anchorMax = Vector2.one;
            rightRt.offsetMin = new Vector2(284f, 12f);
            rightRt.offsetMax = new Vector2(-14f, -12f);

            // 顶栏
            GameObject titleBar = XingShuUIFactory.CreateUIObject("VanillaHeader", rightArea);
            Place(titleBar, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0f, 58f));
            Image headerBg = titleBar.AddComponent<Image>();
            headerBg.sprite = XingShuVanillaSkin.HeaderBarSprite;
            headerBg.type = Image.Type.Sliced;
            headerBg.color = Color.white;
            headerBg.raycastTarget = true;

            // 右上角克制微弱斜纹点缀（被裁剪在顶栏内，14% 透明度不干扰文字可读性）
            GameObject hdrAccentClip = XingShuUIFactory.CreateUIObject("HeaderAccentClip", titleBar);
            XingShuDetailLayout.Fill(hdrAccentClip.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
            hdrAccentClip.AddComponent<RectMask2D>();
            GameObject subtleStripes = XingShuUIFactory.CreateNativeDiagonalStripes(hdrAccentClip, 0.86f, 96f, 42f);
            foreach (Image stImg in subtleStripes.GetComponentsInChildren<Image>(true))
            {
                Color c = stImg.color;
                stImg.color = new Color(c.r, c.g, c.b, 0.14f);
            }

            _dragHandle = titleBar.AddComponent<XingShuUIDragHandle>();
            _dragHandle.targetRect = _mainFrameRt;
            _dragHandle.parentRect = _logicalRootRt ?? (_canvas.transform as RectTransform);

            // 星光金页面标题胶囊（深炭字无糊边描边）
            GameObject titlePill = XingShuUIFactory.CreateUIObject("VanillaTitlePill", titleBar);
            Place(titlePill, Vector2.zero, Vector2.up, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(236f, -18f));
            Image titlePillImg = titlePill.AddComponent<Image>();
            titlePillImg.sprite = XingShuVanillaSkin.TitleTagSprite;
            titlePillImg.type = Image.Type.Sliced;
            titlePillImg.color = Color.white;
            titlePillImg.raycastTarget = false;
            _pageTitle = XingShuUIFactory.CreateText(titlePill, "PageTitle", ResolveTabTitle(_currentTabIndex), 19, XingShuVanillaSkin.TextOnGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _pageTitle.resizeTextForBestFit = true;
            _pageTitle.resizeTextMinSize = 13;
            _pageTitle.resizeTextMaxSize = 19;
            XingShuDetailLayout.Fill(_pageTitle.rectTransform, 10f, 0f, 10f, 0f);
            _pageTitle.raycastTarget = false;

            GameObject skinBadge = XingShuUIFactory.CreateUIObject("VanillaSkinChip", titleBar);
            Place(skinBadge, Vector2.zero, Vector2.up, new Vector2(0f, 0.5f), new Vector2(258f, 0f), new Vector2(88f, -30f));
            Image skinBadgeImg = skinBadge.AddComponent<Image>();
            skinBadgeImg.sprite = XingShuVanillaSkin.DarkPillBadgeSprite;
            skinBadgeImg.type = Image.Type.Sliced;
            skinBadgeImg.color = Color.white;
            skinBadgeImg.raycastTarget = false;
            Text skinBadgeTxt = XingShuUIFactory.CreateText(skinBadge, "Text", "原版精致", 11, XingShuVanillaSkin.StarGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            XingShuDetailLayout.Fill(skinBadgeTxt.rectTransform, 4f, 0f, 4f, 0f);
            skinBadgeTxt.raycastTarget = false;

            Text hotkey = _hotkeyHint = XingShuUIFactory.CreateText(titleBar, "Hotkey",
                XingShuMobileUIHelper.IsMobile ? "拖动顶部移动" : XingShuHotkeys.Display(XingShuShortcut.Center) + " 打开 / 收起",
                12, XingShuVanillaSkin.TextOnDarkSoft, TextAnchor.MiddleRight);
            Place(hotkey.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-248f, 0f), new Vector2(180f, 28f));
            hotkey.raycastTarget = false;

            Button styleSwitchBtn = XingShuUIFactory.CreateButton(titleBar, "StyleSwitchBtn", NextStyleLabel(0),
                XingShuVanillaSkin.ButtonDarkSprite, Color.white, XingShuVanillaSkin.TextOnDark, CycleCenterStyle, 12);
            RectTransform styleBtnRt = Place(styleSwitchBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-132f, 0f), new Vector2(102f, 32f));

            Button sizeCycleBtn = XingShuUIFactory.CreateButton(titleBar, "SizeCycleBtn", PanelScale >= 0.985f ? "标准" : $"{Mathf.RoundToInt(PanelScale * 100f)}%",
                XingShuVanillaSkin.ButtonDarkSprite, Color.white, XingShuVanillaSkin.TextOnDark, CyclePanelSize, 12);
            _sizeCycleLabel = sizeCycleBtn.GetComponentInChildren<Text>();
            RectTransform sizeBtnRt = Place(sizeCycleBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-52f, 0f), new Vector2(70f, 32f));

            Button closeBtn = XingShuUIFactory.CreateButton(titleBar, "Close", "×",
                XingShuVanillaSkin.ButtonCloseSprite, Color.white, Color.white, Close, 20);
            RectTransform closeRt = Place(closeBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(36f, 32f));

            _dragHandle.SetExcludedRects(closeRt, sizeBtnRt, styleBtnRt);
            _dragHandle.BindEvents();

            // 底部一体化精简状态栏（不再伸出窗口外挡住大厅金币和底部图标）
            GameObject footerBar = XingShuUIFactory.CreateUIObject("VanillaFooter", rightArea);
            Place(footerBar, Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero, new Vector2(0f, 36f));
            Image footerBg = footerBar.AddComponent<Image>();
            footerBg.sprite = XingShuVanillaSkin.FooterBarSprite;
            footerBg.type = Image.Type.Sliced;
            footerBg.color = Color.white;
            footerBg.raycastTarget = false;

            Text footerVer = XingShuUIFactory.CreateText(footerBar, "FooterVer", $"星枢 · {XingShu.Runtime.XingShuRuntimeHost.RuntimeVersion}", 11, XingShuVanillaSkin.TextOnDarkSoft, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(footerVer.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(280f, 24f));
            footerVer.raycastTarget = false;

            Text footerRepo = XingShuUIFactory.CreateText(footerBar, "ProjectSource", "github.com/Breezecaresses/AstralParty-XingShu", 11, new Color(0.58f, 0.63f, 0.75f, 1f), TextAnchor.MiddleCenter);
            Place(footerRepo.gameObject, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-420f, 0f));
            footerRepo.raycastTarget = false;
            _comicFooterRepoText = footerRepo;

            Button hidePanelBtn = XingShuUIFactory.CreateButton(footerBar, "CollapsePanelBtn", "收起面板",
                XingShuVanillaSkin.ButtonAccentSprite, Color.white, Color.white, Close, 12);
            Place(hidePanelBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(96f, 26f));

            // 6. 中部主内容容器（上下严格位于顶栏与底栏之间，零遮挡）
            GameObject bodyHost = XingShuUIFactory.CreateUIObject("VanillaBodyHost", rightArea);
            RectTransform bhRt = bodyHost.GetComponent<RectTransform>();
            bhRt.anchorMin = Vector2.zero;
            bhRt.anchorMax = Vector2.one;
            bhRt.offsetMin = new Vector2(-22f, -40f);
            bhRt.offsetMax = new Vector2(22f, 14f);

            BuildContentArea(bodyHost);
            foreach (Transform page in _contentArea.transform)
            {
                if (XingShuMobileUIHelper.IsMobile && page.gameObject != _comingSoonView)
                {
                    XingShuMobilePageLayout.Adapt(page.gameObject);
                }
                XingShuVanillaSkin.RestylePage(page.gameObject);
            }
            XingShuUITheme.RefreshFonts(canvasGo, glassMode: false);
        }

        private static void AddVanillaSidebarDivider(GameObject sidebar, string label)
        {
            GameObject sep = XingShuUIFactory.CreateUIObject("VanillaSidebarGroup_" + label, sidebar);
            LayoutElement le = sep.AddComponent<LayoutElement>();
            le.minHeight = 26f; le.preferredHeight = 26f; le.flexibleHeight = 0f;
            Image line = XingShuUIFactory.CreateImage(sep, "Line", XingShuUIAssetService.WhiteSprite, new Color(0.32f, 0.36f, 0.48f, 0.55f));
            Place(line.gameObject, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(-16f, 1f));
            line.raycastTarget = false;
            Text txt = XingShuUIFactory.CreateText(sep, "Label", label, 11, XingShuVanillaSkin.TextOnDarkSoft, TextAnchor.LowerLeft, FontStyle.Bold);
            txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(10f, 1f); txt.rectTransform.offsetMax = new Vector2(-8f, 0f);
            txt.raycastTarget = false;
        }

        private void AddVanillaSidebarTab(GameObject sidebar, int tabId, string label, bool selected)
        {
            GameObject tab = XingShuUIFactory.CreateUIObject("Tab_" + tabId, sidebar);
            LayoutElement le = tab.AddComponent<LayoutElement>();
            le.minHeight = 40f; le.preferredHeight = 40f; le.flexibleHeight = 0f;

            Image image = tab.AddComponent<Image>();
            image.sprite = selected ? XingShuVanillaSkin.TabSelectedSprite : XingShuVanillaSkin.TabNormalSprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;

            Image dot = XingShuUIFactory.CreateImage(tab, "Dot",
                XingShuGlassSkin.GetRoundedPanelSprite(6, selected ? XingShuVanillaSkin.TextOnGold : XingShuVanillaSkin.RosePink, Color.clear, 1f),
                Color.white, Image.Type.Sliced);
            dot.raycastTarget = false;
            Place(dot.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(8f, 8f));

            Text text = XingShuUIFactory.CreateText(tab, "Text", label, 15,
                selected ? XingShuVanillaSkin.TextOnGold : XingShuVanillaSkin.TextOnDark,
                TextAnchor.MiddleLeft, FontStyle.Bold);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(28f, 0f); text.rectTransform.offsetMax = new Vector2(-10f, 0f);
            text.raycastTarget = false;

            Button button = tab.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = selected ? XingShuVanillaSkin.TabSelectedSprite : XingShuVanillaSkin.TabHoverSprite,
                pressedSprite = XingShuVanillaSkin.TabSelectedSprite,
            };
            button.onClick.AddListener(delegate { SelectTab(tabId); });

            _tabEntries.Add(new TabNavEntry
            {
                TabId = tabId,
                Button = button,
                Bg = image,
                Dot = dot,
                Label = text,
                IsPill = false,
            });
        }

        private void BuildComicCenterCanvas()
        {
            XingShuComicSkin.RefreshPaletteFromConfig();

            GameObject canvasGo = new GameObject("XINGSHU_UICenter_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 31000;
            _canvas.pixelPerfect = false;

            float ss = ComputeCanvasSupersample(Screen.height);
            CanvasScaler scaler = _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            _raycaster = canvasGo.AddComponent<GraphicRaycaster>();
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            GameObject logicalRoot = XingShuUIFactory.CreateUIObject("LogicalRoot_1080p", canvasGo);
            _logicalRootRt = Place(logicalRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));

            GameObject backdropGo = XingShuUIFactory.CreateUIObject("Backdrop", logicalRoot);
            RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero; backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero; backdropRt.offsetMax = Vector2.zero;
            Image backdropImg = _comicBackdropImage = backdropGo.AddComponent<Image>();
            backdropImg.sprite = XingShuUIAssetService.WhiteSprite;
            backdropImg.color = XingShuComicSkin.BackdropDim;
            Button backdropBtn = backdropGo.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            GameObject mainFrame = XingShuUIFactory.CreateUIObject("MainFrame_Comic", logicalRoot);
            _mainFrameRt = mainFrame.GetComponent<RectTransform>();
            _mainFrameRt.anchorMin = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchorMax = new Vector2(0.5f, 0.5f);
            _mainFrameRt.pivot = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchoredPosition = Vector2.zero;
            _mainFrameRt.sizeDelta = new Vector2(1480f, 920f);

            float userScale = XingShuConfigService.GetFloat(XingShuConfigKeys.MobileUserScale, XingShuConfigKeys.MobileUserScaleDefault);
            if (!XingShuMobileUIHelper.IsMobile)
            {
                userScale = XingShuMobileUIHelper.FiniteClamp(userScale, XingShuConfigKeys.FunctionCenterDesktopScaleMin, XingShuConfigKeys.FunctionCenterDesktopScaleMax, XingShuConfigKeys.FunctionCenterDesktopScaleDefault);
            }
            else
            {
                userScale = Mathf.Clamp(userScale, XingShuConfigKeys.MobileUserScaleMin, XingShuConfigKeys.MobileUserScaleMax);
            }
            _preferredScale = userScale;
            FitPanelToScreen();

            Image shellImg = _comicShellImage = mainFrame.AddComponent<Image>();
            shellImg.sprite = XingShuComicSkin.ShellSprite;
            shellImg.type = Image.Type.Sliced;
            shellImg.color = Color.white;
            XingShuUIFactory.AddShadow(mainFrame, new Color(0f, 0f, 0f, 0.36f), new Vector2(4f, -10f));

            // Clipped seamless Ben-Day comic halftone dot backdrop inside main board
            GameObject shellClip = XingShuUIFactory.CreateUIObject("ComicShellClip", mainFrame);
            XingShuDetailLayout.Fill(shellClip.GetComponent<RectTransform>(), 8f, 8f, 12f, 12f);
            shellClip.AddComponent<RectMask2D>();
            Image shellDots = _comicShellHalftone = XingShuUIFactory.CreateImage(shellClip, "ShellHalftone", XingShuComicSkin.ShellHalftoneSprite, Color.white, Image.Type.Tiled);
            XingShuDetailLayout.Fill(shellDots.rectTransform);
            shellDots.raycastTarget = false;

            // Left Sticker Mat Sidebar
            GameObject leftCol = XingShuUIFactory.CreateUIObject("ComicSidebarColumn", mainFrame);
            Place(leftCol, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(14f, 16f), new Vector2(262f, -30f));
            Image railImg = _comicRailImage = leftCol.AddComponent<Image>();
            railImg.sprite = XingShuComicSkin.RailSprite;
            railImg.type = Image.Type.Sliced;
            railImg.color = Color.white;

            GameObject railClip = XingShuUIFactory.CreateUIObject("ComicRailClip", leftCol);
            XingShuDetailLayout.Fill(railClip.GetComponent<RectTransform>(), 6f, 6f, 9f, 9f);
            railClip.AddComponent<RectMask2D>();
            Image railDots = _comicRailHalftone = XingShuUIFactory.CreateImage(railClip, "RailHalftone", XingShuComicSkin.RailHalftoneSprite, Color.white, Image.Type.Tiled);
            XingShuDetailLayout.Fill(railDots.rectTransform);
            railDots.raycastTarget = false;

            // Tilted die-cut brand vinyl sticker
            Color accentInk = ComicHeaderAccentTextColor();
            GameObject brandSticker = XingShuUIFactory.CreateUIObject("ComicBrandSticker", leftCol);
            RectTransform bsRt = Place(brandSticker, Vector2.up, Vector2.one, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(-24f, 38f));
            bsRt.localRotation = Quaternion.Euler(0f, 0f, 1.4f);
            _comicBrandSticker = brandSticker.AddComponent<Image>();
            _comicBrandSticker.sprite = XingShuComicSkin.TitleStickerSprite;
            _comicBrandSticker.type = Image.Type.Sliced;
            _comicBrandSticker.color = Color.white;
            _comicBrandSticker.raycastTarget = false;
            _comicBrandText = XingShuUIFactory.CreateText(brandSticker, "BrandText", "★ 星枢 · 漫画贴纸", 15, accentInk, TextAnchor.MiddleCenter, FontStyle.Bold);
            XingShuDetailLayout.Fill(_comicBrandText.rectTransform, 6f, 0f, 8f, 2f);
            _comicBrandText.raycastTarget = false;

            _comicVerText = XingShuUIFactory.CreateText(leftCol, "ComicVer", $"{GetShortRuntimeVersion()}  ·  STICKERBOOK", 10, XingShuComicSkin.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            Place(_comicVerText.gameObject, Vector2.up, Vector2.one, Vector2.up, new Vector2(12f, -51f), new Vector2(-24f, 16f));
            _comicVerText.raycastTarget = false;

            // Scrollable die-cut vinyl sticker tabs
            GameObject sideScrollWrap = XingShuUIFactory.CreateUIObject("ComicSidebarScrollWrap", leftCol);
            Place(sideScrollWrap, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(-10f, -132f));
            ScrollRect sideScroll = XingShuUIFactory.CreateVerticalScrollView(sideScrollWrap, "SidebarScroll", out GameObject sidebar);
            sideScroll.scrollSensitivity = 36f;
            Transform sbBar = sideScroll.transform.Find("VerticalScrollbar");
            if (sbBar != null) sbBar.gameObject.SetActive(false);
            VerticalLayoutGroup layout = sidebar.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 8);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _tabEntries.Clear();
            _externalPagesByTabId.Clear();
            _comicDividerBgs.Clear();

            for (int k = 0; k < DISPLAY_TAB_ORDER.Length; k++)
            {
                int tabId = DISPLAY_TAB_ORDER[k];
                if (!TabAvailable(tabId)) continue;
                if (tabId == 8) AddComicSidebarDivider(sidebar, "✦ 系统设置");
                AddComicSidebarTab(sidebar, tabId, TAB_NAMES[tabId], tabId == _currentTabIndex);
            }

            AddComicSidebarDivider(sidebar, "✦ 插件引擎");
            AddComicSidebarTab(sidebar, 23, "插件与引擎", _currentTabIndex == 23);

            IXingShuExternalPage[] extPages = XingShuCenterPluginHost.GetPagesSnapshot();
            for (int i = 0; i < extPages.Length; i++)
            {
                IXingShuExternalPage ext = extPages[i];
                if (ext == null || !ext.IsAvailable()) continue;
                int extId = 1000 + i;
                _externalPagesByTabId[extId] = ext;
                AddComicSidebarTab(sidebar, extId, ext.Title, _currentTabIndex == extId);
            }

            Button bottomSwitchBtn = XingShuUIFactory.CreateButton(leftCol, "SwitchNextStyleQuick", NextStyleLabel(2),
                XingShuComicSkin.ButtonGoldSprite, Color.white, XingShuComicSkin.ButtonGoldText, CycleCenterStyle, 12);
            _comicBottomSwitchImg = bottomSwitchBtn.GetComponent<Image>();
            _comicBottomSwitchText = bottomSwitchBtn.GetComponentInChildren<Text>();
            if (_comicBottomSwitchText != null) _comicBottomSwitchText.fontStyle = FontStyle.Bold;
            Place(bottomSwitchBtn.gameObject, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(12f, 12f), new Vector2(-24f, 38f));

            // Right Main Board Area
            GameObject rightArea = XingShuUIFactory.CreateUIObject("ComicRightArea", mainFrame);
            RectTransform rightRt = rightArea.GetComponent<RectTransform>();
            rightRt.anchorMin = Vector2.zero;
            rightRt.anchorMax = Vector2.one;
            rightRt.offsetMin = new Vector2(288f, 16f);
            rightRt.offsetMax = new Vector2(-18f, -14f);

            // Dark Comic Masthead Header
            GameObject titleBar = XingShuUIFactory.CreateUIObject("ComicHeader", rightArea);
            Place(titleBar, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0f, 60f));
            Image headerBg = _comicHeaderImage = titleBar.AddComponent<Image>();
            headerBg.sprite = XingShuComicSkin.HeaderBarSprite;
            headerBg.type = Image.Type.Sliced;
            headerBg.color = Color.white;
            headerBg.raycastTarget = true;

            _dragHandle = titleBar.AddComponent<XingShuUIDragHandle>();
            _dragHandle.targetRect = _mainFrameRt;
            _dragHandle.parentRect = _logicalRootRt ?? (_canvas.transform as RectTransform);

            // Tilted die-cut page title sticker
            GameObject titleSticker = XingShuUIFactory.CreateUIObject("ComicTitleSticker", titleBar);
            RectTransform tsRt = Place(titleSticker, Vector2.zero, Vector2.up, new Vector2(0f, 0.5f), new Vector2(14f, 1f), new Vector2(238f, -16f));
            tsRt.localRotation = Quaternion.Euler(0f, 0f, 1.3f);
            _comicTitleSticker = titleSticker.AddComponent<Image>();
            _comicTitleSticker.sprite = XingShuComicSkin.TitleStickerSprite;
            _comicTitleSticker.type = Image.Type.Sliced;
            _comicTitleSticker.color = Color.white;
            _comicTitleSticker.raycastTarget = false;
            _pageTitle = XingShuUIFactory.CreateText(titleSticker, "ComicPageTitle", ResolveTabTitle(_currentTabIndex), 19, accentInk, TextAnchor.MiddleCenter, FontStyle.Bold);
            _pageTitle.resizeTextForBestFit = true;
            _pageTitle.resizeTextMinSize = 13;
            _pageTitle.resizeTextMaxSize = 19;
            XingShuDetailLayout.Fill(_pageTitle.rectTransform, 10f, 0f, 12f, 2f);
            _pageTitle.raycastTarget = false;

            // Active Comic Preset Badge
            GameObject presetBadge = XingShuUIFactory.CreateUIObject("ComicPresetBadge", titleBar);
            RectTransform pbRt = Place(presetBadge, Vector2.zero, Vector2.up, new Vector2(0f, 0.5f), new Vector2(262f, 0f), new Vector2(92f, -30f));
            pbRt.localRotation = Quaternion.Euler(0f, 0f, -1.2f);
            _comicPresetBadgeBg = presetBadge.AddComponent<Image>();
            _comicPresetBadgeBg.sprite = XingShuComicSkin.PillBadgeSprite;
            _comicPresetBadgeBg.type = Image.Type.Sliced;
            _comicPresetBadgeBg.color = Color.white;
            _comicPresetBadgeBg.raycastTarget = false;
            _comicPresetBadgeText = XingShuUIFactory.CreateText(presetBadge, "Text", XingShuComicSkin.ComicPresetNames[XingShuComicSkin.ActivePreset], 11, XingShuComicSkin.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            XingShuDetailLayout.Fill(_comicPresetBadgeText.rectTransform, 4f, 0f, 6f, 2f);
            _comicPresetBadgeText.raycastTarget = false;

            Text hotkey = _hotkeyHint = XingShuUIFactory.CreateText(titleBar, "Hotkey",
                XingShuMobileUIHelper.IsMobile ? "拖动顶部移动" : XingShuHotkeys.Display(XingShuShortcut.Center) + " 打开 / 收起",
                12, XingShuComicSkin.HeaderSubText, TextAnchor.MiddleRight);
            Place(hotkey.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-252f, 0f), new Vector2(180f, 28f));
            hotkey.raycastTarget = false;

            Button switchBtn = XingShuUIFactory.CreateButton(titleBar, "SwitchSkinBtn", NextStyleLabel(2),
                XingShuComicSkin.ButtonGoldSprite, Color.white, XingShuComicSkin.ButtonGoldText, CycleCenterStyle, 12);
            _comicSwitchBtnImg = switchBtn.GetComponent<Image>();
            _comicSwitchBtnText = switchBtn.GetComponentInChildren<Text>();
            if (_comicSwitchBtnText != null) _comicSwitchBtnText.fontStyle = FontStyle.Bold;
            RectTransform switchRt = Place(switchBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-134f, 0f), new Vector2(102f, 34f));

            Button sizeBtn = XingShuUIFactory.CreateButton(titleBar, "SizeCycleBtn", PanelScale >= 0.985f ? "标准" : $"{Mathf.RoundToInt(PanelScale * 100f)}%",
                XingShuComicSkin.ButtonSprite, Color.white, XingShuComicSkin.TextPrimary, CyclePanelSize, 12);
            _comicSizeBtnImg = sizeBtn.GetComponent<Image>();
            _sizeCycleLabel = sizeBtn.GetComponentInChildren<Text>();
            if (_sizeCycleLabel != null) _sizeCycleLabel.fontStyle = FontStyle.Bold;
            RectTransform sizeRt = Place(sizeBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-54f, 0f), new Vector2(70f, 34f));

            Button closeBtn = XingShuUIFactory.CreateButton(titleBar, "Close", "×",
                XingShuComicSkin.ButtonCloseSprite, Color.white, Color.white, Close, 20);
            _comicCloseBtnImg = closeBtn.GetComponent<Image>();
            RectTransform closeRt = Place(closeBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(36f, 34f));

            _dragHandle.SetExcludedRects(closeRt, sizeRt, switchRt);
            _dragHandle.BindEvents();

            // Comic Footer Strip
            GameObject footerBar = XingShuUIFactory.CreateUIObject("ComicFooter", rightArea);
            Place(footerBar, Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero, new Vector2(0f, 36f));
            Image footerBg = _comicFooterImage = footerBar.AddComponent<Image>();
            footerBg.sprite = XingShuComicSkin.FooterBarSprite;
            footerBg.type = Image.Type.Sliced;
            footerBg.color = Color.white;
            footerBg.raycastTarget = false;

            _comicFooterVerText = XingShuUIFactory.CreateText(footerBar, "FooterVer", $"★ 星枢漫画贴纸 · {XingShu.Runtime.XingShuRuntimeHost.RuntimeVersion}", 11, XingShuComicSkin.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(_comicFooterVerText.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(300f, 24f));
            _comicFooterVerText.raycastTarget = false;

            _comicFooterRepoText = XingShuUIFactory.CreateText(footerBar, "ProjectSource", "github.com/Breezecaresses/AstralParty-XingShu", 11, XingShuComicSkin.TextMuted, TextAnchor.MiddleCenter);
            Place(_comicFooterRepoText.gameObject, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-430f, 0f));
            _comicFooterRepoText.raycastTarget = false;

            Button footerCloseBtn = XingShuUIFactory.CreateButton(footerBar, "CollapsePanelBtn", "收起面板",
                XingShuComicSkin.ButtonAccentSprite, Color.white, XingShuComicSkin.ButtonAccentText, Close, 12);
            _comicFooterCloseImg = footerCloseBtn.GetComponent<Image>();
            _comicFooterCloseText = footerCloseBtn.GetComponentInChildren<Text>();
            if (_comicFooterCloseText != null) _comicFooterCloseText.fontStyle = FontStyle.Bold;
            Place(footerCloseBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(98f, 28f));

            // Content Viewport inside right comic board
            GameObject comicBodyHost = XingShuUIFactory.CreateUIObject("ComicBodyHost", rightArea);
            RectTransform cbhRt = comicBodyHost.GetComponent<RectTransform>();
            cbhRt.anchorMin = Vector2.zero;
            cbhRt.anchorMax = Vector2.one;
            cbhRt.offsetMin = new Vector2(-22f, -40f);
            cbhRt.offsetMax = new Vector2(22f, 12f);

            BuildContentArea(comicBodyHost);
            foreach (Transform page in _contentArea.transform)
            {
                if (XingShuMobileUIHelper.IsMobile && page.gameObject != _comingSoonView)
                {
                    XingShuMobilePageLayout.Adapt(page.gameObject);
                }
                XingShuComicSkin.RestylePageForComic(page.gameObject);
            }
            XingShuUITheme.RefreshFonts(canvasGo, glassMode: true);
        }

        private void AddComicSidebarDivider(GameObject sidebar, string label)
        {
            GameObject sep = XingShuUIFactory.CreateUIObject("ComicSidebarGroup_" + label, sidebar);
            LayoutElement le = sep.AddComponent<LayoutElement>();
            le.minHeight = 26f; le.preferredHeight = 26f; le.flexibleHeight = 0f;

            GameObject tape = XingShuUIFactory.CreateUIObject("Tape", sep);
            RectTransform tapeRt = Place(tape, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, -1f), new Vector2(118f, 20f));
            tapeRt.localRotation = Quaternion.Euler(0f, 0f, -0.8f);
            Image tapeBg = tape.AddComponent<Image>();
            tapeBg.sprite = XingShuComicSkin.TapeDividerSprite;
            tapeBg.type = Image.Type.Sliced;
            tapeBg.color = Color.white;
            tapeBg.raycastTarget = false;
            _comicDividerBgs.Add(tapeBg);

            Text txt = XingShuUIFactory.CreateText(tape, "Label", label, 11, XingShuComicSkin.HeaderAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuDetailLayout.Fill(txt.rectTransform, 8f, 0f, 6f, 0f);
            txt.raycastTarget = false;
        }

        private void AddComicSidebarTab(GameObject sidebar, int tabId, string label, bool selected)
        {
            GameObject tab = XingShuUIFactory.CreateUIObject("Tab_" + tabId, sidebar);
            LayoutElement le = tab.AddComponent<LayoutElement>();
            le.minHeight = 42f; le.preferredHeight = 42f; le.flexibleHeight = 0f;

            Image image = tab.AddComponent<Image>();
            image.sprite = selected ? XingShuComicSkin.TabSelectedSprite : XingShuComicSkin.TabNormalSprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            tab.transform.localRotation = selected ? Quaternion.Euler(0f, 0f, 1.1f) : Quaternion.identity;

            Image dot = XingShuUIFactory.CreateImage(tab, "Dot",
                XingShuGlassSkin.GetRoundedPanelSprite(6, selected ? XingShuComicSkin.TabSelectedText : XingShuComicSkin.ButtonAccentFill, Color.clear, 1f),
                Color.white, Image.Type.Sliced);
            dot.raycastTarget = false;
            Place(dot.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 1f), new Vector2(8f, 8f));

            Text text = XingShuUIFactory.CreateText(tab, "Text", label, 15,
                selected ? XingShuComicSkin.TabSelectedText : XingShuComicSkin.TextPrimary,
                TextAnchor.MiddleLeft, FontStyle.Bold);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(30f, 2f); text.rectTransform.offsetMax = new Vector2(-12f, 0f);
            text.raycastTarget = false;

            Button button = tab.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = selected ? XingShuComicSkin.TabSelectedSprite : XingShuComicSkin.TabHoverSprite,
                pressedSprite = XingShuComicSkin.TabSelectedSprite,
            };
            button.onClick.AddListener(delegate { SelectTab(tabId); });

            _tabEntries.Add(new TabNavEntry
            {
                TabId = tabId,
                Button = button,
                Bg = image,
                Dot = dot,
                Label = text,
                IsPill = false,
            });
        }

        public static float ComputeCanvasSupersample(int screenHeight)
        {
            if (screenHeight <= 1200) return 2.0f;
            if (screenHeight <= 1800) return 1.5f;
            return 1.0f;
        }

        private void FitPanelToScreen()
        {
            if (_mainFrameRt == null || Screen.width <= 0 || Screen.height <= 0) return;
            float panelScale = PanelScale;
            float ss = ComputeCanvasSupersample(Screen.height);
            float canvasScale = Mathf.Max(0.1f, Screen.height / 1080f);
            float screenW = Screen.width / canvasScale;
            float screenH = 1080f;

            if (_canvasScaler != null)
            {
                _canvasScaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            }
            if (_logicalRootRt != null)
            {
                _logicalRootRt.sizeDelta = new Vector2(screenW, screenH);
                _logicalRootRt.localScale = Vector3.one / ss;
            }

            // All 3 unified skins (0 = Polished Vanilla, 1 = Glass, 2 = Comic Sticker) share centered safe-area framing.
            Rect safe = XingShuMobileUIHelper.SafeScreenRect;
            float safeW = Mathf.Max(320f, safe.width / canvasScale);
            float safeH = Mathf.Max(420f, safe.height / canvasScale);
            float minW = Mathf.Min(920f, Mathf.Max(560f, safeW - 24f));
            float baseW = Mathf.Min(1480f, Mathf.Max(minW, safeW - 88f));
            float baseH = Mathf.Min(920f, Mathf.Max(Mathf.Min(640f, safeH - 24f), safeH - 72f));
            _mainFrameRt.sizeDelta = new Vector2(baseW, baseH);
            _mainFrameRt.localScale = Vector3.one * panelScale;
            if (_hotkeyHint != null)
            {
                bool showHotkey = baseW >= 1040f;
                if (_hotkeyHint.gameObject.activeSelf != showHotkey) _hotkeyHint.gameObject.SetActive(showHotkey);
            }
            if (_comicFooterRepoText != null)
            {
                bool showRepo = baseW >= 1120f;
                if (_comicFooterRepoText.gameObject.activeSelf != showRepo) _comicFooterRepoText.gameObject.SetActive(showRepo);
            }
            if (panelScale >= 0.99f)
            {
                float safeCenterOffsetX = (safe.center.x - Screen.width * 0.5f) / canvasScale;
                float safeCenterOffsetY = (safe.center.y - Screen.height * 0.5f) / canvasScale;
                _mainFrameRt.anchoredPosition = new Vector2(safeCenterOffsetX, safeCenterOffsetY);
            }
            else if (_dragHandle != null)
            {
                _dragHandle.ClampPosition();
            }
        }

        private void UpdateSizeCycleLabel()
        {
            if (_sizeCycleLabel == null) return;
            float scale = PanelScale;
            _sizeCycleLabel.text = scale >= 0.985f ? "标准" : $"{Mathf.RoundToInt(scale * 100f)}%";
        }

        private void CyclePanelSize()
        {
            float cur = PanelScale;
            float next = cur >= 0.94f ? 0.85f : (cur >= 0.78f ? 0.70f : 1.00f);
            SetPanelScale(next);
            if (_advancedSettingsView != null && _currentTabIndex == 8)
            {
                _advancedSettingsView.UpdateSync();
            }
        }

        private static RectTransform Place(GameObject go, Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = min; rt.anchorMax = max; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        internal static void RefreshMobileText()
        {
            if (Instance != null && Instance._canvas != null)
                XingShuMobilePageLayout.RefreshAll(Instance._canvas.gameObject);
        }

        internal static void RefreshMobileWindow()
        {
            if (Instance == null || !XingShuMobileUIHelper.IsMobile) return;
            Instance.FitPanelToScreen();
            Instance._dragHandle?.ClampPosition();
        }

        private void BuildContentArea(GameObject parent)
        {
            _contentArea = XingShuUIFactory.CreateUIObject("ContentArea", parent);
            RectTransform caRt = _contentArea.GetComponent<RectTransform>();
            caRt.anchorMin = Vector2.zero;
            caRt.anchorMax = Vector2.one;
            caRt.offsetMin = new Vector2(28f, 84f);
            caRt.offsetMax = new Vector2(-28f, -84f);

            _tabViews.Clear();

            RegisterTabView(0, TabAvailable(0) ? (_gameSpeedView = new XingShuGameSpeedView(_contentArea.transform)).Root : null,
                () => _gameSpeedView?.UpdateSync());
            RegisterTabView(1, TabAvailable(1) ? (_handCardView = new XingShuHandCardView(_contentArea.transform)).Root : null,
                () => _handCardView?.UpdateSync());
            RegisterTabView(25, TabAvailable(25) ? (_handOrganizerView = new XingShuHandOrganizerView(_contentArea.transform)).Root : null,
                () => _handOrganizerView?.UpdateSync());
            RegisterTabView(26, TabAvailable(26) ? (_actionAssistView = new XingShuActionAssistView(_contentArea.transform)).Root : null,
                () => _actionAssistView?.UpdateSync());
            RegisterTabView(35, TabAvailable(35) ? (_landingThreatView = new XingShuLandingThreatView(_contentArea.transform)).Root : null,
                () => _landingThreatView?.UpdateSync());
            RegisterTabView(36, TabAvailable(36) ? (_watchAssistantView = new XingShuWatchAssistantView(_contentArea.transform)).Root : null,
                () => _watchAssistantView?.UpdateSync());
            RegisterTabView(2, TabAvailable(2) ? (_knockbackView = new XingShuKnockbackView(_contentArea.transform)).Root : null,
                () => _knockbackView?.UpdateSync());
            RegisterTabView(11, TabAvailable(11) ? (_monsterActionView = new XingShuMonsterActionView(_contentArea.transform)).Root : null,
                () => _monsterActionView?.UpdateSync());
            RegisterTabView(34, TabAvailable(34) ? (_monsterForkArrowView = new XingShuMonsterForkArrowView(_contentArea.transform)).Root : null,
                () => _monsterForkArrowView?.UpdateSync());
            RegisterTabView(12, TabAvailable(12) ? (_monsterCooldownView = new XingShuMonsterCooldownView(_contentArea.transform)).Root : null,
                () => _monsterCooldownView?.UpdateSync());
            RegisterTabView(28, TabAvailable(28) ? (_eventSpawnView = new XingShuEventSpawnView(_contentArea.transform)).Root : null,
                () => _eventSpawnView?.UpdateSync());
            RegisterTabView(13, TabAvailable(13) ? (_combatPointsView = new XingShuCombatPointsView(_contentArea.transform)).Root : null,
                () => _combatPointsView?.UpdateSync());
            RegisterTabView(14, TabAvailable(14) ? (_combatCardPointsView = new XingShuCombatCardPointsView(_contentArea.transform)).Root : null,
                () => _combatCardPointsView?.UpdateSync());
            RegisterTabView(41, TabAvailable(41) ? (_combatDetailView = new XingShuCombatDetailView(_contentArea.transform)).Root : null,
                () => _combatDetailView?.UpdateSync());
            RegisterTabView(15, TabAvailable(15) ? (_megathDamageView = new XingShuMegathDamageView(_contentArea.transform)).Root : null,
                () => _megathDamageView?.UpdateSync());
            RegisterTabView(29, TabAvailable(29) ? (_skillChoiceView = new XingShuSkillChoiceView(_contentArea.transform)).Root : null,
                () => _skillChoiceView?.UpdateSync());
            RegisterTabView(32, TabAvailable(32) ? (_partyDetectorView = new XingShuPartyDetectorView(_contentArea.transform)).Root : null,
                () => _partyDetectorView?.UpdateSync());
            RegisterTabView(42, TabAvailable(42) ? (_battleProfileView = new XingShuBattleProfileView(_contentArea.transform)).Root : null,
                () => _battleProfileView?.UpdateSync());
            RegisterTabView(16, TabAvailable(16) ? (_playerCombatHudView = new XingShuPlayerCombatHudView(_contentArea.transform)).Root : null,
                () => _playerCombatHudView?.UpdateSync());
            RegisterTabView(17, TabAvailable(17) ? (_playerStarBuffView = new XingShuPlayerStarBuffView(_contentArea.transform)).Root : null,
                () => _playerStarBuffView?.UpdateSync());
            RegisterTabView(6, TabAvailable(6) ? (_actionGuardView = new XingShuActionGuardView(_contentArea.transform)).Root : null,
                () => _actionGuardView?.UpdateSync());
            RegisterTabView(18, TabAvailable(18) ? (_autoSocialView = new XingShuAutoSocialView(_contentArea.transform)).Root : null,
                () => _autoSocialView?.UpdateSync());
            RegisterTabView(20, TabAvailable(20) ? (_autoPraiseView = new XingShuAutoPraiseView(_contentArea.transform)).Root : null,
                () => _autoPraiseView?.UpdateSync());
            RegisterTabView(21, TabAvailable(21) ? (_autoScreenshotView = new XingShuAutoScreenshotView(_contentArea.transform)).Root : null,
                () => _autoScreenshotView?.UpdateSync());
            RegisterTabView(33, TabAvailable(33) ? (_colorNameView = new XingShuColorNameView(_contentArea.transform)).Root : null,
                () => _colorNameView?.UpdateSync());
            RegisterTabView(24, TabAvailable(24) ? (_lazyHelperView = new XingShuLazyHelperView(_contentArea.transform)).Root : null,
                () => _lazyHelperView?.UpdateSync());
            RegisterTabView(22, TabAvailable(22) ? (_selectRoleMapView = new XingShuSelectRoleMapView(_contentArea.transform)).Root : null,
                () => _selectRoleMapView?.UpdateSync());
            RegisterTabView(7, TabAvailable(7) ? (_battleStatsView = new XingShuBattleStatsView(_contentArea.transform)).Root : null,
                () => _battleStatsView?.UpdateSync());
            RegisterTabView(30, TabAvailable(30) ? (_shopTrackerView = new XingShuShopTrackerView(_contentArea.transform)).Root : null,
                () => _shopTrackerView?.UpdateSync());
            RegisterTabView(31, TabAvailable(31) ? (_chipTrackerView = new XingShuChipTrackerView(_contentArea.transform)).Root : null,
                () => _chipTrackerView?.UpdateSync());
            RegisterTabView(5, TabAvailable(5) ? (_freeCameraView = new XingShuFreeCameraView(_contentArea.transform)).Root : null,
                () => _freeCameraView?.UpdateSync());
            RegisterTabView(4, TabAvailable(4) ? (_replayView = new XingShuReplayView(_contentArea.transform)).Root : null,
                () => _replayView?.UpdateSync());
            RegisterTabView(10, TabAvailable(10) ? (_lobbyBgView = new XingShuLobbyBgView(_contentArea.transform)).Root : null,
                () => _lobbyBgView?.UpdateSync());
            RegisterTabView(3, TabAvailable(3) ? (_staticPortraitView = new XingShuStaticPortraitView(_contentArea.transform)).Root : null,
                () => _staticPortraitView?.UpdateSync());
            RegisterTabView(37, TabAvailable(37) ? (_voiceSubtitleView = new XingShuVoiceSubtitleView(_contentArea.transform)).Root : null,
                () => _voiceSubtitleView?.UpdateSync());
            RegisterTabView(38, TabAvailable(38) ? (_fpsUnlockView = new XingShuFpsUnlockView(_contentArea.transform)).Root : null,
                () => _fpsUnlockView?.UpdateSync());
            RegisterTabView(39, TabAvailable(39) ? (_roomRecordView = new XingShuRoomRecordView(_contentArea.transform)).Root : null,
                () => _roomRecordView?.UpdateSync());
            RegisterTabView(40, TabAvailable(40) ? (_popupSkipView = new XingShuPopupSkipView(_contentArea.transform)).Root : null,
                () => _popupSkipView?.UpdateSync());
            RegisterTabView(43, TabAvailable(43) ? (_skipAnimationView = new XingShuSkipAnimationView(_contentArea.transform)).Root : null,
                () => _skipAnimationView?.UpdateSync());

            _advancedSettingsView = new XingShuAdvancedSettingsView(_contentArea.transform);
            RegisterTabView(8, _advancedSettingsView.Root, () => _advancedSettingsView?.UpdateSync());

            _hotkeySettingsView = new XingShuHotkeySettingsView(_contentArea.transform);
            RegisterTabView(9, _hotkeySettingsView.Root, () => _hotkeySettingsView?.UpdateSync());

            // Core Engine Plugin Manager (Tab 23) + ALL external plugin pages work in ALL 3 skins!
            _pluginHubView = new XingShuPluginHubView(_contentArea.transform, CycleCenterStyle);
            RegisterTabView(23, _pluginHubView.Root, () => _pluginHubView?.UpdateSync());

            foreach (var kv in _externalPagesByTabId)
            {
                int extTabId = kv.Key;
                IXingShuExternalPage page = kv.Value;
                GameObject extRoot = XingShuUIFactory.CreateUIObject("Page_Ext_" + page.Id, _contentArea);
                RectTransform ert = extRoot.GetComponent<RectTransform>();
                ert.anchorMin = Vector2.zero; ert.anchorMax = Vector2.one;
                ert.offsetMin = Vector2.zero; ert.offsetMax = Vector2.zero;
                try
                {
                    page.BuildContent(extRoot);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[XingShuCenterPluginHost] 渲染外部插件页面异常 (" + page.Id + "): " + ex.Message);
                }
                RegisterTabView(extTabId, extRoot, () =>
                {
                    try { page.OnSync(); } catch { }
                });
            }

            // 占位提示页面 (Coming Soon)
            _comingSoonView = XingShuUIFactory.CreateUIObject("Page_ComingSoon", _contentArea);
            RectTransform csRt = _comingSoonView.GetComponent<RectTransform>();
            csRt.anchorMin = Vector2.zero;
            csRt.anchorMax = Vector2.one;
            csRt.offsetMin = Vector2.zero;
            csRt.offsetMax = Vector2.zero;

            // 拟态磨砂玻璃卡片切片 (card_base.png, 圆角 12px)
            Sprite csSprite = XingShuUIAssetService.GetSprite("card_base.png");
            Image csBase = _comingSoonView.AddComponent<Image>();
            csBase.sprite = csSprite;
            csBase.type = Image.Type.Sliced;
            csBase.color = XingShuUIAssetService.IsFallbackSprite(csSprite) ? XingShuUITheme.Card : Color.white;

            _comingSoonText = XingShuUIFactory.CreateText(_comingSoonView, "ComingSoonText", "功能正在开发与适配中", 16, XingShuUITheme.SecondaryText, TextAnchor.MiddleCenter);
            RectTransform cstRt = _comingSoonText.rectTransform;
            cstRt.anchorMin = Vector2.zero;
            cstRt.anchorMax = Vector2.one;
            cstRt.offsetMin = new Vector2(30f, 30f);
            cstRt.offsetMax = new Vector2(-30f, -30f);

            _comingSoonView.SetActive(false);
        }

        private void RegisterTabView(int tabId, GameObject root, Action sync)
        {
            if (root == null) return;
            root.SetActive(tabId == _currentTabIndex);
            _tabViews[tabId] = (root, sync);
        }

        internal static bool TabAvailable(int index)
        {
            switch (index)
            {
                case 0: return LauncherModules.CanLoad("GameSpeedControllerGUI");
                case 1: return LauncherModules.CanLoad("HandCardDisplayManager");
                case 2: return LauncherModules.CanLoad("MonsterKillProbability");
                case 3: return XingShuMobileUIHelper.IsMobile && LauncherModules.CanLoad("StaticPortraitGUI");
                case 4: return LauncherModules.CanLoad("ReplayPlayerGUI");
                case 5: return LauncherModules.CanLoad("MapCameraGUI");
                case 6: return LauncherModules.CanLoad("AutoResetActionTimeGUI");
                case 7: return LauncherModules.CanLoad("BattleStatsOverlay");
                case 10: return LauncherModules.CanLoad("CustomLobbyBackground");
                case 11: return LauncherModules.CanLoad("MonsterTargetRuntime");
                case 12: return LauncherModules.CanLoad("MonsterCooldownRuntime");
                case 13: return LauncherModules.CanLoad("DefensePointHint");
                case 14: return LauncherModules.CanLoad("BattleCardPointHint");
                case 15: return LauncherModules.CanLoad("MegathSkillDamageHint");
                case 16: return LauncherModules.CanLoad("PlayerCombatStatusHud");
                case 17: return LauncherModules.CanLoad("PlayerStarBuffHud");
                case 18: return LauncherModules.CanLoad("XingShuAutoThanks");
                case 19: return LauncherModules.CanLoad("CreditGuardRuntime");
                case 20: return LauncherModules.CanLoad("XingShuAutoPraise");
                case 21: return LauncherModules.CanLoad("SettlementScreenshot");
                case 22: return LauncherModules.CanLoad("SelectRoleMapNameHint");
                case 23: return true;
                case 24: return LauncherModules.CanLoad("LazyHelperRuntime") || LauncherModules.CanLoad("DailyStarCoinShop");
                case 25: return LauncherModules.CanLoad("HandCardOrganizerRuntime");
                case 26: return LauncherModules.CanLoad("ActionAssistRuntime");
                case 27: return false;
                case 28: return LauncherModules.CanLoad("EventMonsterSpawnRuntime");
                case 29: return LauncherModules.CanLoad("SkillChoiceShowcaseModule");
                case 30: return LauncherModules.CanLoad("MatchShopPanel");
                case 31: return LauncherModules.CanLoad("MatchChipPanel");
                case 32: return LauncherModules.CanLoad("PartyDetectorRuntime");
                case 33: return LauncherModules.CanLoad("XingShuColorName");
                case 34: return LauncherModules.CanLoad("MonsterForkArrowRuntime");
                case 35: return LauncherModules.CanLoad("LandingThreatRuntime");
                case 36: return LauncherModules.CanLoad("WatchAssistantRuntime");
                case 37: return LauncherModules.CanLoad("VoiceSubtitleRuntime");
                case 38: return LauncherModules.CanLoad("FpsUnlockRuntime");
                case 39: return LauncherModules.CanLoad("RoomRecordRuntime");
                case 40: return LauncherModules.CanLoad("PopupSkipRuntime");
                case 41: return LauncherModules.CanLoad("CombatDetailHudRuntime");
                case 42: return LauncherModules.CanLoad("BattleProfileRuntime");
                case 43: return LauncherModules.CanLoad("SkipAnimationRuntime");
                case 44: return LauncherModules.CanLoad("PortraitChoiceRuntime");
                case 45: return LauncherModules.CanLoad("CardArtChoiceRuntime");
                case 46: return LauncherModules.CanLoad("ChipPriceRuntime");
#if XINGSHU_ANDROID_PREVIEW
                case 47: return false;
#else
                case 47: return LauncherModules.CanLoad("AutoFrontRuntime");
#endif
                case 48: return LauncherModules.CanLoad("MissionPanelRuntime");
                // Every part of it is a class of its own.
                case 49: return LauncherModules.CanLoad("BonnieStagesRuntime") || LauncherModules.CanLoad("EmmaCardPeekRuntime") || LauncherModules.CanLoad("HiroCourseRuntime");
                case 50: return LauncherModules.CanLoad("MutatorAidRuntime");
                case 51: return LauncherModules.CanLoad("QuickPhraseRuntime");
                case 52: return LauncherModules.CanLoad("FriendChatRuntime");
                default: return true;
            }
        }

        private static int FirstAvailableTab()
        {
            for (int k = 0; k < DISPLAY_TAB_ORDER.Length; k++)
            {
                if (TabAvailable(DISPLAY_TAB_ORDER[k])) return DISPLAY_TAB_ORDER[k];
            }
            return 23;
        }

        private bool IsTabAvailableCurrentStyle(int index)
        {
            if (index == 23) return true;
            if (_externalPagesByTabId.TryGetValue(index, out IXingShuExternalPage extPage))
                return extPage != null && extPage.IsAvailable();
            return TabAvailable(index);
        }

        private string ResolveTabTitle(int index)
        {
            if (index == 23) return "插件与引擎";
            if (_externalPagesByTabId.TryGetValue(index, out IXingShuExternalPage extPage) && extPage != null)
                return extPage.Title;
            if (index >= 0 && index < TAB_NAMES.Length) return TAB_NAMES[index];
            return "星枢";
        }

        private void SelectTab(int index)
        {
            if (_board != null)
            {
                SelectBoardTab(index);
                return;
            }
            if (!IsTabAvailableCurrentStyle(index))
            {
                index = FirstAvailableTab();
            }
            if (index != 9) XingShuHotkeys.CancelCapture();
            _currentTabIndex = index;
            if (_pageTitle != null) _pageTitle.text = ResolveTabTitle(index);

            int style = _activeBuiltStyle;
            Sprite normalTabSprite = style == 1
                ? XingShuGlassSkin.TabNormalSprite
                : (style == 2 ? XingShuComicSkin.TabNormalSprite : XingShuVanillaSkin.TabNormalSprite);
            Sprite selectedTabSprite = style == 1
                ? XingShuGlassSkin.TabSelectedSprite
                : (style == 2 ? XingShuComicSkin.TabSelectedSprite : XingShuVanillaSkin.TabSelectedSprite);
            Sprite hoverTabSprite = style == 1
                ? XingShuGlassSkin.TabHoverSprite
                : (style == 2 ? XingShuComicSkin.TabHoverSprite : XingShuVanillaSkin.TabHoverSprite);
            Sprite pillNormal = XingShuUIAssetService.GetSprite("button_secondary.png");
            Sprite pillSelected = XingShuUIAssetService.GetSprite("button_selected.png");

            for (int i = 0; i < _tabEntries.Count; i++)
            {
                TabNavEntry entry = _tabEntries[i];
                bool isSelected = (entry.TabId == index);
                if (entry.IsPill)
                {
                    if (entry.Bg != null)
                    {
                        entry.Bg.sprite = isSelected ? pillSelected : pillNormal;
                        entry.Bg.color = XingShuUIAssetService.IsFallbackSprite(entry.Bg.sprite)
                            ? (isSelected ? XingShuUITheme.Yellow : XingShuUITheme.ButtonSecondaryBase)
                            : (isSelected ? Color.white : new Color(0.95f, 0.94f, 0.98f, 0.92f));
                    }
                    if (entry.Label != null)
                    {
                        entry.Label.color = XingShuUITheme.PrimaryText;
                        entry.Label.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                    }
                    continue;
                }

                if (entry.Bg != null)
                {
                    entry.Bg.sprite = isSelected ? selectedTabSprite : normalTabSprite;
                    entry.Bg.color = Color.white;
                    if (style == 2)
                    {
                        entry.Bg.transform.localRotation = isSelected ? Quaternion.Euler(0f, 0f, 1.1f) : Quaternion.identity;
                    }
                }
                if (entry.Dot != null)
                {
                    Color dotCol = style == 1
                        ? (isSelected ? XingShuGlassSkin.AccentMint : XingShuGlassSkin.AccentBlue)
                        : (style == 2
                            ? (isSelected ? XingShuComicSkin.TabSelectedText : XingShuComicSkin.ButtonAccentFill)
                            : (isSelected ? XingShuVanillaSkin.TextOnGold : XingShuVanillaSkin.RosePink));
                    entry.Dot.sprite = XingShuGlassSkin.GetRoundedPanelSprite(6, dotCol, Color.clear, 1f);
                }
                if (entry.Button != null)
                {
                    SpriteState tabSs = new SpriteState();
                    tabSs.highlightedSprite = isSelected ? selectedTabSprite : hoverTabSprite;
                    tabSs.pressedSprite = isSelected ? selectedTabSprite : hoverTabSprite;
                    entry.Button.spriteState = tabSs;
                }
                if (entry.Label != null)
                {
                    if (style == 1)
                    {
                        entry.Label.color = isSelected ? XingShuGlassSkin.TextPrimary : XingShuGlassSkin.TextSecondary;
                        entry.Label.fontSize = XingShuMobileUIHelper.IsMobile ? 20 : 16;
                        entry.Label.font = XingShuUITheme.GetFontForText(entry.Label.text);
                        entry.Label.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                    }
                    else if (style == 2)
                    {
                        entry.Label.color = isSelected ? XingShuComicSkin.TabSelectedText : XingShuComicSkin.TextPrimary;
                        entry.Label.fontSize = XingShuMobileUIHelper.IsMobile ? 19 : 15;
                        entry.Label.font = XingShuUITheme.GetFontForText(entry.Label.text);
                        entry.Label.fontStyle = FontStyle.Bold;
                    }
                    else
                    {
                        entry.Label.color = isSelected ? XingShuVanillaSkin.TextOnGold : XingShuVanillaSkin.TextOnDark;
                        entry.Label.fontSize = XingShuMobileUIHelper.IsMobile ? 19 : 15;
                        entry.Label.fontStyle = FontStyle.Bold;
                    }
                }
            }

            foreach (var kv in _tabViews)
            {
                bool active = kv.Key == index;
                if (kv.Value.Root != null && kv.Value.Root.activeSelf != active)
                {
                    kv.Value.Root.SetActive(active);
                }
            }
            if (_tabViews.TryGetValue(index, out var currentView))
            {
                if (currentView.Sync != null) currentView.Sync();
                if (currentView.Root != null) XingShuGlassSkin.RestyleActivePage(currentView.Root);
            }

            if (_comingSoonView != null)
            {
                bool isComingSoon = !_tabViews.ContainsKey(index);
                _comingSoonView.SetActive(isComingSoon);
                if (isComingSoon && _comingSoonText != null)
                {
                    _comingSoonText.text = $"「{ResolveTabTitle(index)}」正在进行适配，将在后续阶段上线\n(当前底层功能正常，可通过快捷键独立运行)";
                }
            }
        }

        private void BuildGlassCenterCanvas()
        {
            GameObject canvasGo = new GameObject("XINGSHU_UICenter_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 31000;
            _canvas.pixelPerfect = false;

            float ss = ComputeCanvasSupersample(Screen.height);
            CanvasScaler scaler = _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            _raycaster = canvasGo.AddComponent<GraphicRaycaster>();
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            GameObject logicalRoot = XingShuUIFactory.CreateUIObject("LogicalRoot_1080p", canvasGo);
            _logicalRootRt = Place(logicalRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));

            GameObject backdropGo = XingShuUIFactory.CreateUIObject("Backdrop", logicalRoot);
            RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero; backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero; backdropRt.offsetMax = Vector2.zero;
            XingShuGlassSkin.RefreshPaletteFromConfig();
            Image backdropImg = _glassBackdropImage = backdropGo.AddComponent<Image>();
            backdropImg.sprite = XingShuUIAssetService.WhiteSprite;
            backdropImg.color = XingShuGlassSkin.BackdropDim;
            Button backdropBtn = backdropGo.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            GameObject mainFrame = XingShuUIFactory.CreateUIObject("MainFrame_Glass", logicalRoot);
            _mainFrameRt = mainFrame.GetComponent<RectTransform>();
            _mainFrameRt.anchorMin = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchorMax = new Vector2(0.5f, 0.5f);
            _mainFrameRt.pivot = new Vector2(0.5f, 0.5f);
            _mainFrameRt.anchoredPosition = Vector2.zero;
            _mainFrameRt.sizeDelta = new Vector2(1480f, 920f);

            float userScale = XingShuConfigService.GetFloat(XingShuConfigKeys.MobileUserScale, XingShuConfigKeys.MobileUserScaleDefault);
            if (!XingShuMobileUIHelper.IsMobile)
            {
                userScale = XingShuMobileUIHelper.FiniteClamp(userScale, XingShuConfigKeys.FunctionCenterDesktopScaleMin, XingShuConfigKeys.FunctionCenterDesktopScaleMax, XingShuConfigKeys.FunctionCenterDesktopScaleDefault);
            }
            else
            {
                userScale = Mathf.Clamp(userScale, XingShuConfigKeys.MobileUserScaleMin, XingShuConfigKeys.MobileUserScaleMax);
            }
            _preferredScale = userScale;
            FitPanelToScreen();

            Image shellImg = _glassShellImage = mainFrame.AddComponent<Image>();
            shellImg.sprite = XingShuGlassSkin.ShellSprite;
            shellImg.type = Image.Type.Sliced;
            shellImg.color = Color.white;
            XingShuUIFactory.AddShadow(mainFrame, new Color(0f, 0f, 0f, 0.42f), new Vector2(0f, -12f));
            mainFrame.AddComponent<RectMask2D>();

            // Left translucent sidebar column inside unified shell
            GameObject leftCol = XingShuUIFactory.CreateUIObject("GlassSidebarColumn", mainFrame);
            Place(leftCol, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(12f, 12f), new Vector2(256f, -24f));
            Image railImg = _glassRailImage = leftCol.AddComponent<Image>();
            railImg.sprite = XingShuGlassSkin.RailSprite;
            railImg.type = Image.Type.Sliced;
            railImg.color = Color.white;

            Text brandTitle = XingShuUIFactory.CreateText(leftCol, "GlassBrand", "星枢 · 毛玻璃框架", 17, XingShuGlassSkin.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(brandTitle.gameObject, Vector2.up, Vector2.one, Vector2.up, new Vector2(16f, -14f), new Vector2(-32f, 26f));
            Text brandVer = _glassVerText = XingShuUIFactory.CreateText(leftCol, "GlassVer", XingShu.Runtime.XingShuRuntimeHost.RuntimeVersion + " · v2", 11, XingShuGlassSkin.AccentBlue, TextAnchor.MiddleLeft);
            Place(brandVer.gameObject, Vector2.up, Vector2.one, Vector2.up, new Vector2(16f, -40f), new Vector2(-32f, 18f));

            GameObject sideScrollWrap = XingShuUIFactory.CreateUIObject("GlassSidebarScrollWrap", leftCol);
            Place(sideScrollWrap, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(-12f, -120f));
            ScrollRect sideScroll = XingShuUIFactory.CreateVerticalScrollView(sideScrollWrap, "SidebarScroll", out GameObject sidebar);
            sideScroll.scrollSensitivity = 36f;
            Transform sbBar = sideScroll.transform.Find("VerticalScrollbar");
            if (sbBar != null) sbBar.gameObject.SetActive(false);
            VerticalLayoutGroup layout = sidebar.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 8);
            layout.spacing = 6f; layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;

            _tabEntries.Clear();
            _externalPagesByTabId.Clear();

            for (int k = 0; k < DISPLAY_TAB_ORDER.Length; k++)
            {
                int tabId = DISPLAY_TAB_ORDER[k];
                if (!TabAvailable(tabId)) continue;
                if (tabId == 8) AddGlassSidebarDivider(sidebar, "系统设置");
                AddGlassSidebarTab(sidebar, tabId, TAB_NAMES[tabId], tabId == _currentTabIndex);
            }

            // Extension Engine + External Plugins section
            AddGlassSidebarDivider(sidebar, "插件引擎");
            AddGlassSidebarTab(sidebar, 23, "插件与引擎", _currentTabIndex == 23);

            IXingShuExternalPage[] extPages = XingShuCenterPluginHost.GetPagesSnapshot();
            for (int i = 0; i < extPages.Length; i++)
            {
                IXingShuExternalPage ext = extPages[i];
                if (ext == null || !ext.IsAvailable()) continue;
                int extId = 1000 + i;
                _externalPagesByTabId[extId] = ext;
                AddGlassSidebarTab(sidebar, extId, ext.Title, _currentTabIndex == extId);
            }

            Button bottomBackBtn = XingShuUIFactory.CreateButton(leftCol, "ReturnOriginalQuick", NextStyleLabel(1),
                XingShuGlassSkin.ButtonSprite, Color.white, XingShuGlassSkin.TextSecondary, CycleCenterStyle, 12);
            _glassBottomBackImg = bottomBackBtn.GetComponent<Image>();
            Place(bottomBackBtn.gameObject, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(12f, 12f), new Vector2(-24f, 36f));

            // Right Main Panel Area
            GameObject rightArea = XingShuUIFactory.CreateUIObject("GlassRightArea", mainFrame);
            RectTransform rightRt = rightArea.GetComponent<RectTransform>();
            rightRt.anchorMin = Vector2.zero; rightRt.anchorMax = Vector2.one;
            rightRt.offsetMin = new Vector2(280f, 12f); rightRt.offsetMax = new Vector2(-14f, -12f);

            GameObject titleBar = XingShuUIFactory.CreateUIObject("GlassHeader", rightArea);
            Place(titleBar, Vector2.up, Vector2.one, Vector2.up, new Vector2(0f, 0f), new Vector2(0f, 58f));
            Image headerBg = _glassHeaderImage = titleBar.AddComponent<Image>();
            headerBg.sprite = XingShuGlassSkin.GetRoundedPanelSprite(12, XingShuGlassSkin.HeaderFill, XingShuGlassSkin.DividerLine, 1f);
            headerBg.type = Image.Type.Sliced;
            headerBg.color = Color.white;
            headerBg.raycastTarget = true;

            _dragHandle = titleBar.AddComponent<XingShuUIDragHandle>();
            _dragHandle.targetRect = _mainFrameRt;
            _dragHandle.parentRect = _logicalRootRt ?? (_canvas.transform as RectTransform);

            Text title = _pageTitle = XingShuUIFactory.CreateText(titleBar, "GlassPageTitle", ResolveTabTitle(_currentTabIndex), 20, XingShuGlassSkin.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 14;
            title.resizeTextMaxSize = 20;
            Place(title.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(216f, 36f));
            title.raycastTarget = false;

            Text badgeText = _glassBadgeText = XingShuUIFactory.CreateText(titleBar, "GlassBadge", "通透毛玻璃", 11, XingShuGlassSkin.AccentMint, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(badgeText.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(242f, 0f), new Vector2(92f, 24f));
            badgeText.raycastTarget = false;

            Text hotkey = _hotkeyHint = XingShuUIFactory.CreateText(titleBar, "Hotkey", XingShuMobileUIHelper.IsMobile ? "拖动顶部移动" : XingShuHotkeys.Display(XingShuShortcut.Center) + " 打开 / 收起", 12, XingShuGlassSkin.TextMuted, TextAnchor.MiddleRight);
            Place(hotkey.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-268f, 0f), new Vector2(180f, 28f));
            hotkey.raycastTarget = false;

            Button origBtn = XingShuUIFactory.CreateButton(titleBar, "SwitchOrigBtn", NextStyleLabel(1),
                XingShuGlassSkin.ButtonSprite, Color.white, XingShuGlassSkin.TextPrimary, CycleCenterStyle, 12);
            _glassOrigBtnImg = origBtn.GetComponent<Image>();
            RectTransform origRt = Place(origBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-132f, 0f), new Vector2(108f, 32f));

            Button sizeBtn = XingShuUIFactory.CreateButton(titleBar, "SizeCycleBtn", PanelScale >= 0.985f ? "标准" : $"{Mathf.RoundToInt(PanelScale * 100f)}%",
                XingShuGlassSkin.ButtonSprite, Color.white, XingShuGlassSkin.TextPrimary, CyclePanelSize, 12);
            _glassSizeBtnImg = sizeBtn.GetComponent<Image>();
            _sizeCycleLabel = sizeBtn.GetComponentInChildren<Text>();
            RectTransform sizeRt = Place(sizeBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-50f, 0f), new Vector2(72f, 32f));

            Button closeBtn = XingShuUIFactory.CreateButton(titleBar, "Close", "×",
                XingShuGlassSkin.GlassCloseButtonSprite, Color.white, Color.white, Close, 20);
            _glassCloseBtnImg = closeBtn.GetComponent<Image>();
            RectTransform closeRt = Place(closeBtn.gameObject, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(34f, 32f));

            _dragHandle.SetExcludedRects(closeRt, sizeRt, origRt);
            _dragHandle.BindEvents();

            // Content Viewport inside right area
            GameObject glassBodyHost = XingShuUIFactory.CreateUIObject("GlassBodyHost", rightArea);
            RectTransform gbhRt = glassBodyHost.GetComponent<RectTransform>();
            gbhRt.anchorMin = Vector2.zero; gbhRt.anchorMax = Vector2.one;
            gbhRt.offsetMin = new Vector2(-16f, -68f);
            gbhRt.offsetMax = new Vector2(16f, 12f);

            BuildContentArea(glassBodyHost);
            foreach (Transform page in _contentArea.transform)
            {
                if (XingShuMobileUIHelper.IsMobile && page.gameObject != _comingSoonView)
                {
                    XingShuMobilePageLayout.Adapt(page.gameObject);
                }
                XingShuGlassSkin.RestylePageForGlass(page.gameObject);
            }
            XingShuUITheme.RefreshFonts(canvasGo, glassMode: true);
        }

        private void AddGlassSidebarDivider(GameObject sidebar, string label)
        {
            GameObject sep = XingShuUIFactory.CreateUIObject("GlassSidebarGroup_" + label, sidebar);
            LayoutElement le = sep.AddComponent<LayoutElement>();
            le.minHeight = 24f; le.preferredHeight = 24f; le.flexibleHeight = 0f;
            Text txt = XingShuUIFactory.CreateText(sep, "Label", label, 11, XingShuGlassSkin.TextMuted, TextAnchor.LowerLeft, FontStyle.Bold);
            txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(10f, 2f); txt.rectTransform.offsetMax = new Vector2(-8f, 0f);
            txt.raycastTarget = false;
        }

        private void AddGlassSidebarTab(GameObject sidebar, int tabId, string label, bool selected)
        {
            GameObject tab = XingShuUIFactory.CreateUIObject("Tab_" + tabId, sidebar);
            LayoutElement le = tab.AddComponent<LayoutElement>();
            le.minHeight = 40f; le.preferredHeight = 40f; le.flexibleHeight = 0f;

            Image image = tab.AddComponent<Image>();
            image.sprite = selected ? XingShuGlassSkin.TabSelectedSprite : XingShuGlassSkin.TabNormalSprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;

            Image dot = XingShuUIFactory.CreateImage(tab, "Dot", XingShuGlassSkin.GetRoundedPanelSprite(6, selected ? XingShuGlassSkin.AccentMint : XingShuGlassSkin.AccentBlue, Color.clear, 1f), Color.white, Image.Type.Sliced);
            dot.raycastTarget = false;
            Place(dot.gameObject, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(7f, 7f));

            Text text = XingShuUIFactory.CreateText(tab, "Text", label, 16, selected ? XingShuGlassSkin.TextPrimary : XingShuGlassSkin.TextSecondary, TextAnchor.MiddleLeft, selected ? FontStyle.Bold : FontStyle.Normal);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(28f, 0f); text.rectTransform.offsetMax = new Vector2(-10f, 0f);
            text.raycastTarget = false;

            Button button = tab.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = XingShuGlassSkin.TabHoverSprite, pressedSprite = XingShuGlassSkin.TabSelectedSprite };
            button.onClick.AddListener(delegate { SelectTab(tabId); });

            _tabEntries.Add(new TabNavEntry
            {
                TabId = tabId,
                Button = button,
                Bg = image,
                Dot = dot,
                Label = text,
                IsPill = false,
            });
        }
    }
}
