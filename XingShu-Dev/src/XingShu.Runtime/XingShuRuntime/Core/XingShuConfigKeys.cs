using UnityEngine;

namespace XingShuRuntime.Core;

/// <summary>
/// XingShu 配置键名、默认值与边界集中常量表 (Phase 1B.3D Wave 3)
/// 
/// 契约说明:
/// 1. 集中定义键名与单一真相源默认值常量，成对出现；数值型配置提供明确上下界 (Min/Max)。
/// 2. Wave 3 包含既有配置以及 HandCardDisplayManager 与 AssistBallGUI 迁移配置项。
/// 3. HandCard 与 AssistBall 解耦出牌按钮尺寸 (XINGSHU_HAND_CARD_BTN_SIZE)，确立 HandCard 为单一所有者。
/// </summary>
internal static class XingShuConfigKeys
{
	// Wave 1: 自动重连与对局统计
	internal const string AutoReconnectEnabled = "XINGSHU_CONFIG_AUTO_RECONNECT_ENABLED";

	internal const bool AutoReconnectEnabledDefault = true;

	internal const string MatchObserveEnabled = "XINGSHU_MATCH_OBSERVE_ENABLED";

	internal const bool MatchObserveEnabledDefault = true;

	// Wave 2: 游戏全局变速控制器 (GameSpeedControllerGUI)
	internal const string SpeedEnabled = "XINGSHU_CONFIG_SPEED_ENABLED";

	internal const bool SpeedEnabledDefault = false;

	internal const string TimeScale = "XINGSHU_CONFIG_TIMESCALE";

	internal const float TimeScaleDefault = 2.0f;

	internal const float TimeScaleMin = 0.0f;

	internal const float TimeScaleMax = 100.0f;

	internal const string SpeedHotkey = "XINGSHU_CONFIG_SPEED_HOTKEY";

	internal const KeyCode SpeedHotkeyDefault = KeyCode.F7;

	// Wave 4: 双变速引擎与原生加速 (Phase 2D-2B2)
	internal const string GameSpeedEngineMode = "XINGSHU_GAME_SPEED_ENGINE_MODE";

#if XINGSHU_ANDROID_PREVIEW
	internal const int GameSpeedEngineModeDefault = 0;
#else
	internal const int GameSpeedEngineModeDefault = 1;
#endif

	// 加速模式下右侧标点/表情延长时长 (秒)
	internal const string PingAccelExtendSeconds = "XINGSHU_PING_ACCEL_EXTEND_SECONDS";

	internal const float PingAccelExtendSecondsDefault = 5.0f;

	internal const float PingAccelExtendSecondsMin = 0.0f;

	internal const float PingAccelExtendSecondsMax = 300.0f;

	internal const string PingExtendAlways = "XINGSHU_PING_EXTEND_ALWAYS";

	internal const bool PingExtendAlwaysDefault = false;

	internal const string SpeedOnlyInMatch = "XINGSHU_SPEED_ONLY_IN_MATCH";

	internal const bool SpeedOnlyInMatchDefault = false;

	internal const string SpeedPad = "XINGSHU_SPEED_PAD";

	internal const bool SpeedPadDefault = false;

	internal const string SpeedNotice = "XINGSHU_SPEED_NOTICE";

	internal const bool SpeedNoticeDefault = true;

	// Whether speeding up stretches readable card/result holds to real time. Default off so high speed stays snappy.
	internal const string SpeedKeepReadable = "XINGSHU_SPEED_KEEP_READABLE";

	internal const bool SpeedKeepReadableDefault = false;

	// How much one press on faster or slower changes.
	internal const string SpeedStepSize = "XINGSHU_SPEED_STEP";

	// One bit for each kind of countdown, see SpeedClockKind. The switch below was for all of them at once.
	internal const string SpeedRealClockKinds = "XINGSHU_SPEED_REAL_CLOCK_KINDS";

	internal const string SpeedRealClocks = "XINGSHU_SPEED_REAL_CLOCKS";

	internal const bool SpeedRealClocksDefault = true;

	// 0 = 与平时相同
	internal const string SpeedReplay = "XINGSHU_SPEED_REPLAY";

	internal const string SpeedMyTurn = "XINGSHU_SPEED_MY_TURN";

	internal const string SpeedHold = "XINGSHU_SPEED_HOLD";

	internal const float SpeedHoldDefault = 5.0f;

	internal const string SpeedFasterHotkey = "XINGSHU_SPEED_FASTER_HOTKEY";

	internal const string SpeedSlowerHotkey = "XINGSHU_SPEED_SLOWER_HOTKEY";

	internal const string SpeedHoldHotkey = "XINGSHU_SPEED_HOLD_HOTKEY";

	// 思考时间倍数 (1.0x 原速 ~ 20.0x，默认 10.0x；含官服 ~150s 硬截止安全上限校准)
	internal const string ThinkingTimeScale = "XINGSHU_THINKING_TIME_SCALE";

	internal const float ThinkingTimeScaleMin = 1.0f;

	internal const float ThinkingTimeScaleMax = 20.0f;

	internal const float ThinkingTimeScaleDefault = 10.0f;

	internal const string ThinkingTimeServerCapEnabled = "XINGSHU_THINKING_TIME_SERVER_CAP";

	internal const bool ThinkingTimeServerCapEnabledDefault = true;

	internal const float ThinkingTimeServerSafeMaxSeconds = 145.0f;

	internal const string NativeSpeedEnabled = "XINGSHU_NATIVE_SPEED_ENABLED";

	internal const bool NativeSpeedEnabledDefault = false;

	internal const string NativeSpeedValue = "XINGSHU_NATIVE_SPEED_VALUE";

	internal const float NativeSpeedValueDefault = 2.0f;

	internal const float NativeSpeedValueMin = 0.25f;

	internal const float NativeSpeedValueMax = 100.0f;

	internal const string NativeSmartPauseEnabled = "XINGSHU_NATIVE_SMART_PAUSE_ENABLED";

	internal const bool NativeSmartPauseEnabledDefault = false;

	// Wave 2: 地图自由镜头 (MapCameraGUI)
	internal const string MapFreeCameraEnabled = "XINGSHU_MAP_FREE_CAMERA_ENABLED";

	internal const bool MapFreeCameraEnabledDefault = false;

	internal const string MapScrollSpeed = "XINGSHU_MAP_SCROLL_SPEED";

	internal const float MapScrollSpeedDefault = 0.14f;

	internal const float MapScrollSpeedMin = 0.02f;

	internal const float MapScrollSpeedMax = 0.5f;

	// How small the plates of the monsters get with the map. It never gets smaller than the least.
	internal const string MapLeastLabel = "XINGSHU_MAP_LEAST_LABEL";

	internal const float MapLeastLabelDefault = CameraPort.PortMath.LeastLabel;

	internal const float MapLeastLabelMin = 0.35f;

	internal const float MapLeastLabelMax = 1f;

	// The same for our plates over the heads of the players. They keep their size unless told otherwise.
	internal const string MapLeastHead = "XINGSHU_MAP_LEAST_HEAD";

	internal const float MapLeastHeadDefault = 1f;

	// Both only as small as it takes to keep them off each other.
	internal const string MapPlatesWhenCrowded = "XINGSHU_MAP_PLATES_WHEN_CROWDED";

	internal const bool MapPlatesWhenCrowdedDefault = false;

	// Wave 2: 移动端/通用 UI 缩放 (XingShuMobileUIHelper)
	internal const string MobileUserScale = "XINGSHU_UI_USER_SCALE";

	// Phone feature-center typography is independent of map widgets and the ball.
	internal const string MobileTextScale = "XINGSHU_MOBILE_TEXT_SCALE";
	internal const float MobileTextScaleDefault = .80f;
	internal const float MobileTextScaleMin = .80f;
	internal const float MobileTextScaleMax = 1.35f;
	internal const string MobilePanelScale = "XINGSHU_MOBILE_PANEL_SCALE";
	internal const float MobilePanelScaleMin = .70f;
	internal const float MobilePanelScaleMax = 1.30f;
	internal const string MobilePanelX = "XINGSHU_MOBILE_PANEL_X";
	internal const string MobilePanelY = "XINGSHU_MOBILE_PANEL_Y";

	internal const float MobileUserScaleDefault = 1.0f;

	internal const float MobileUserScaleMin = 1.0f;

	internal const float MobileUserScaleMax = 10.0f;

	// Track C (Phase 2D-7D): 桌面现代功能中心安全显示比例
	internal const float FunctionCenterDesktopScaleMin = 1.00f;

	internal const float FunctionCenterDesktopScaleDefault = 1.00f;

	internal const float FunctionCenterDesktopScaleMax = 1.25f;

	// Wave 3: 手牌监视管理器 (HandCardDisplayManager)
	internal const string HandCardEnabled = "XINGSHU_HAND_CARD_ENABLED";

	internal const bool HandCardEnabledDefault = true;

	internal const string HandRosterEnabled = "XINGSHU_HAND_ROSTER_ENABLED";

	internal const string HandRosterMergeSameCards = "XINGSHU_HAND_ROSTER_MERGE_SAME";
	internal const bool HandRosterMergeSameCardsDefault = true;
	// 大小和位置见 PlayerPanelPrefix。
	internal const string HandRosterShowNames = "XINGSHU_HAND_ROSTER_SHOW_NAMES";
	internal const bool HandRosterShowNamesDefault = true;
	internal const string HandRosterOneLine = "XINGSHU_HAND_ROSTER_ONE_LINE";
	internal const bool HandRosterOneLineDefault = false;
	internal const string HandRosterAutoExpandOnEnter = "XINGSHU_HAND_ROSTER_AUTO_EXPAND";
	internal const bool HandRosterAutoExpandOnEnterDefault = false;
	internal const string HandRosterAutoCollapseSeconds = "XINGSHU_HAND_ROSTER_AUTO_COLLAPSE";
	internal const int HandRosterAutoCollapseSecondsDefault = 0;
	// 展开过一次队友的手牌以后，不再提示“点一下卡背”。
	internal const string HandRosterOpenedOnce = "XINGSHU_HAND_ROSTER_OPENED_ONCE";
	internal const bool HandRosterOpenedOnceDefault = false;

	// Phase HS4-P1.6: 实时手牌悬浮窗进入观战自动开启偏好
	internal const string HandCardSpectatorAutoOpen = "XINGSHU_HAND_CARD_SPECTATOR_AUTO_OPEN";

	internal const bool HandCardSpectatorAutoOpenDefault = true;

	// Phase HS4-P1.6: 实时手牌悬浮窗整体 UI 缩放偏好
	internal const string HandCardUIScale = "XINGSHU_HAND_CARD_UI_SCALE";

	internal const float HandCardUIScaleDefault = 1.0f;

	internal const float HandCardUIScaleMin = 0.7f;

	internal const float HandCardUIScaleMax = 1.5f;

	internal const string HandCardScale = "XINGSHU_HAND_CARD_SCALE";

	internal const float HandCardScaleDesktopDefault = 1.0f;

	internal const float HandCardScaleMobileDefault = 1.35f;

	internal const float HandCardScaleMin = 0.6f;

	internal const float HandCardScaleMax = 3.0f;

	internal const string HandCardBtnSize = "XINGSHU_HAND_CARD_BTN_SIZE";

	internal const float HandCardBtnSizeDesktopDefault = 24.0f;

	internal const float HandCardBtnSizeMobileDefault = 38.0f;

	internal const float HandCardBtnSizeMin = 16.0f;

	internal const float HandCardBtnSizeMax = 200.0f;

	// Wave 3: 悬浮球设置与样式 (AssistBallGUI)
	internal const string AssistAutoHide = "XINGSHU_ASSIST_AUTOHIDE";

	internal const bool AssistAutoHideDefault = false;

	internal const string AssistSize = "XINGSHU_ASSIST_SIZE";

	internal const float AssistSizeDesktopDefault = 64.0f;

	internal const float AssistSizeMobileDefault = 64.0f;

	internal const float AssistSizeMobileMin = 48.0f;

	internal const string AssistMobileSizeV2Applied = "XINGSHU_ASSIST_MOBILE_SIZE_V2_APPLIED";

	internal const string AssistMobileCompactDefaultApplied = "XINGSHU_ASSIST_MOBILE_COMPACT_DEFAULT_APPLIED";

	internal const float AssistSizeMin = 36.0f;

	internal const float AssistSizeMax = 200.0f;

	internal const string AssistAlpha = "XINGSHU_ASSIST_ALPHA";

	internal const float AssistAlphaDefault = 0.9f;

	internal const float AssistAlphaMin = 0.2f;

	internal const float AssistAlphaMax = 1.0f;

	internal const string AssistX = "XINGSHU_ASSIST_X";

	internal const float AssistXDefault = -40.0f;

	internal const string AssistY = "XINGSHU_ASSIST_Y";

	internal const float AssistYDefault = -180.0f;

	internal const string AssistXImgui = "XINGSHU_ASSIST_X_IMGUI";

	internal const string AssistYImgui = "XINGSHU_ASSIST_Y_IMGUI";

	internal const string AssistHotkey = "XINGSHU_ASSIST_HOTKEY";

	internal const KeyCode AssistHotkeyDefault = KeyCode.BackQuote;

	internal const string AssistDesktopScale = "XINGSHU_ASSIST_DESKTOP_SCALE";

	internal const float AssistDesktopScaleDefault = 1.0f;

	internal const float AssistDesktopScaleMin = 1.0f;

	internal const float AssistDesktopScaleMax = 3.0f;

	// What the figure sits in. The looks and their names: UI/Ball/BallLook.cs
	internal const string AssistLook = "XINGSHU_ASSIST_LOOK";

	internal const string AssistLookDefault = "duck";

	// The number of a character or a monster. 0 is the character the player plays most.
	internal const string AssistFigure = "XINGSHU_ASSIST_FIGURE";

	internal const int AssistFigureDefault = 0;

	// Which one that was when it was last known.
	internal const string AssistFigureUsual = "XINGSHU_ASSIST_FIGURE_USUAL";

	// What it does on holidays and birthdays, and the days this and a birthday were last shown (20270101).
	internal const string AssistGreeting = "XINGSHU_ASSIST_GREETING";

	internal const bool AssistGreetingDefault = true;

	internal const string AssistGreetingDay = "XINGSHU_ASSIST_GREETING_DAY";

	internal const string AssistBirthdayDay = "XINGSHU_ASSIST_BIRTHDAY_DAY";

	// Which of them were seen, and when for the first time.
	internal const string AssistGreetingSeen = "XINGSHU_ASSIST_GREETING_SEEN";

	// The medals for them, and what has to be remembered to give them.
	internal const string AssistGreetingMedals = "XINGSHU_ASSIST_GREETING_MEDALS";

	// Whether a new medal is shown in the lobby. It is given all the same.
	internal const string AssistMedalShow = "XINGSHU_ASSIST_MEDAL_SHOW";

	internal const bool AssistMedalShowDefault = true;

	// Wave 3: 对局增强 · 击飞概率 (MonsterKillProbability)
	internal const string MatchKillEnabled = "XINGSHU_MATCH_KILL_ENABLED_V1";

	internal const bool MatchKillEnabledDefault = true;

	internal const string MonsterTargetEnabled = "XINGSHU_MONSTER_TARGET_ENABLED_V1";

	internal const bool MonsterTargetEnabledDefault = true;

	internal const string MonsterActionRollMoveEnabled = "XINGSHU_MONSTER_ROLL_MOVE_ENABLED_V1";

	internal const bool MonsterActionRollMoveEnabledDefault = true;

	internal const string MonsterActionPathMarkersEnabled = "XINGSHU_MONSTER_PATH_MARKERS_ENABLED_V1";

	internal const bool MonsterActionPathMarkersEnabledDefault = true;

	internal const string MonsterArrowBoostEnabled = "XINGSHU_MONSTER_ARROW_BOOST_ENABLED_V1";

	internal const bool MonsterArrowBoostEnabledDefault = true;

	// Where each of several monsters on the same tile can go.
	internal const string MonsterWaysEnabled = "XINGSHU_MONSTER_WAYS_ENABLED_V1";

	internal const bool MonsterWaysEnabledDefault = true;

	// What the arrow of a monster shows: one bit for each of the five parts.
	internal const string MonsterRouteParts = "XINGSHU_MONSTER_ROUTE_PARTS_V1";
	internal const int MonsterRoutePartsDefault = 31;

	internal const string MatchKillFightSize = "XINGSHU_MATCH_KILL_FIGHT_SIZE";

	internal const int MatchKillFightSizeDefault = 26;

	internal const int MatchKillFightSizeMin = 12;

	internal const int MatchKillFightSizeMax = 72;

	internal const string MatchKillFightX = "XINGSHU_MATCH_KILL_FIGHT_X";

	internal const float MatchKillFightXDefault = 50.0f;

	internal const float MatchKillFightXMin = -1000.0f;

	internal const float MatchKillFightXMax = 1000.0f;

	internal const string MatchKillFightY = "XINGSHU_MATCH_KILL_FIGHT_Y";

	internal const float MatchKillFightYDefault = -32.0f;

	internal const float MatchKillFightYMin = -1000.0f;

	internal const float MatchKillFightYMax = 1000.0f;

	// Visual V3: 击飞预测文字颜色模式与炫彩高亮 (Phase 2D-2B4H)
	internal const string MatchKillAutoColor = "XINGSHU_MATCH_KILL_AUTO_COLOR";

	internal const bool MatchKillAutoColorDefault = true;

	internal const string MatchKillRainbow100 = "XINGSHU_MATCH_KILL_RAINBOW_100";

	internal const bool MatchKillRainbow100Default = false;

	internal const string MatchKillProbabilityColor = "XINGSHU_MATCH_KILL_PROBABILITY_COLOR";

	internal const string MatchKillProbabilityColorDefault = "#FFD85A";

	internal const string MatchKillTargetColor = "XINGSHU_MATCH_KILL_TARGET_COLOR";

	internal const string MatchKillTargetColorDefault = "#F4F7FF";

	// Wave 4: 立绘替换 (StaticPortraitGUI)
	internal const string OriginalArtworkEnabled = "XINGSHU_ORIGINAL_ARTWORK_ENABLED";

	internal const bool OriginalArtworkEnabledDefault = true;

	internal const string StaticPortraitEnableLoad = "XINGSHU_STATIC_ENABLE_LOAD";

	internal const bool StaticPortraitEnableLoadDefault = true;

	internal const string StaticPortraitEnableDump = "XINGSHU_STATIC_ENABLE_DUMP";

	internal const bool StaticPortraitEnableDumpDefault = true;

	internal const string StaticPortraitBasePath = "XINGSHU_STATIC_BASE_PATH";

	internal const string StaticPortraitBasePathDefault = "";

	internal const string StaticPortraitModImg = "XINGSHU_STATIC_MODIMG";

	internal const string StaticPortraitModImgDefault = "";

	internal const string StaticPortraitModOut = "XINGSHU_STATIC_MODOUT";

	internal const string StaticPortraitModOutDefault = "";

	internal const string StaticPortraitHotkey = "XINGSHU_STATIC_HOTKEY";

	internal const KeyCode StaticPortraitHotkeyDefault = KeyCode.F8;

	// Of the windows for shops and chips, on a computer.
	internal const string StatsWidgetPcBackground = "XINGSHU_STATS_WIDGET_PC_BACKGROUND";

	internal const string StatsWidgetPcText = "XINGSHU_STATS_WIDGET_PC_TEXT";

	// The same on a phone.
	internal const string StatsWidgetAndroidBackground = "XINGSHU_STATS_WIDGET_ANDROID_BACKGROUND";

	internal const string StatsWidgetAndroidText = "XINGSHU_STATS_WIDGET_ANDROID_TEXT";

	internal const float StatsWidgetBackgroundDefault = 0.80f;

	internal const float StatsWidgetTextAlphaDefault = 0.96f;

	// Phase 2D-7B-R2: 统计悬浮挂件进入对局自动显示偏好 (独立于底层数据采集开关)
	internal const string StatsWidgetAutoShow = "XINGSHU_STATS_WIDGET_AUTO_SHOW";

	internal const bool StatsWidgetAutoShowDefault = true;

	// The statistics during a match, see StatsBoardSettings.
	internal const string StatsBoardPrefix = "XINGSHU_STATS_BOARD_";
	internal const string StatsBoardStyle = StatsBoardPrefix + "STYLE";
	internal const string StatsBoardMetric = StatsBoardPrefix + "METRIC";
	internal const string StatsBoardLocked = StatsBoardPrefix + "LOCKED";
	internal const string StatsBoardReport = StatsBoardPrefix + "REPORT";
	internal const string StatsBoardAlpha = StatsBoardPrefix + "ALPHA";
	internal const string StatsBoardKeepDuringFight = StatsBoardPrefix + "KEEP_DURING_FIGHT";
	internal const bool StatsBoardKeepDuringFightDefault = false;
	internal const string StatsBoardHoldHotkey = StatsBoardPrefix + "HOLD_HOTKEY";

	// What the others choose from, see TeamPickSettings.
	internal const string TeamPickPrefix = "XINGSHU_TEAM_PICK_";
	internal const string TeamPickStyle = TeamPickPrefix + "STYLE";
	internal const string TeamPickLocked = TeamPickPrefix + "LOCKED";
	internal const string TeamPickAlpha = TeamPickPrefix + "ALPHA";

	// Phase 2D-5B: 原生快捷社交增强 (Track A)
	internal const string AutoThanksEnabled = "XINGSHU_AUTO_THANKS_ENABLED";

	internal const bool AutoThanksEnabledDefault = true;

	// Quick phrases (quick-phrases): saying "focus this one" at once, and more of the game's own sentences in its list.
	internal const string QuickPhrasesEnabled = "XINGSHU_QUICK_PHRASES_ENABLED";
	internal const bool QuickPhrasesEnabledDefault = true;
	internal const string QuickPhrasesFocus = "XINGSHU_QUICK_PHRASES_FOCUS";
	internal const bool QuickPhrasesFocusDefault = true;
	internal const string QuickPhrasesMore = "XINGSHU_QUICK_PHRASES_MORE";
	internal const bool QuickPhrasesMoreDefault = true;
	internal const string QuickFocusHotkey = "XINGSHU_QUICK_FOCUS_HOTKEY";

	internal const string AutoPraiseEnabled = "XINGSHU_AUTO_PRAISE_ENABLED";

	internal const bool AutoPraiseEnabledDefault = true;

	internal const string AutoPraiseDefault = "XINGSHU_AUTO_PRAISE_DEFAULT";

	internal const bool AutoPraiseDefaultDefault = true;

	// 点赞图标：false 为原版的点赞图标，true 为“祝”。
	internal const string AutoPraiseBless = "XINGSHU_AUTO_PRAISE_BLESS";

	internal const bool AutoPraiseBlessDefault = false;

	// 结算战绩自动截图 (SettlementScreenshot)
	internal const string AutoSettlementScreenshotEnabled = "XINGSHU_AUTO_SETTLEMENT_SCREENSHOT_ENABLED";

	internal const bool AutoSettlementScreenshotEnabledDefault = true;

	internal const string AutoSettlementScreenshotLastPath = "XINGSHU_AUTO_SETTLEMENT_SCREENSHOT_LAST_PATH";

	// 彩色动态名字适配 (XingShuColorName)
	internal const string ColorNameEnabled = "XINGSHU_COLOR_NAME_ENABLED";
	internal const bool ColorNameEnabledDefault = true;
	internal const string ColorNameMode = "XINGSHU_COLOR_NAME_MODE";
	internal const int ColorNameModeDefault = 0; // 0 = 动态流光, 1 = 自定义炫彩
	internal const string ColorNameProfileEntry = "XINGSHU_COLOR_NAME_PROFILE_ENTRY";
	internal const bool ColorNameProfileEntryDefault = true;
	internal const string ColorNameUidPrefix = "XINGSHU_COLOR_NAME_UID_";
	internal const string ColorNameScope = "XINGSHU_COLOR_NAME_SCOPE";
	internal const int ColorNameScopeDefault = 0; // 0 = 仅自己, 1 = 房间与局内全员
	internal const string ColorNamePreset = "XINGSHU_COLOR_NAME_PRESET";
	internal const int ColorNamePresetDefault = 0; // 0..4
	internal const string ColorNameSpeed = "XINGSHU_COLOR_NAME_SPEED";
	internal const float ColorNameSpeedMin = 0.2f;
	internal const float ColorNameSpeedMax = 3.0f;
	internal const float ColorNameSpeedDefault = 1.0f;
	internal const string ColorNameBold = "XINGSHU_COLOR_NAME_BOLD";
	internal const bool ColorNameBoldDefault = false;
	internal const string ColorNameItalic = "XINGSHU_COLOR_NAME_ITALIC";
	internal const bool ColorNameItalicDefault = false;
	internal const string ColorNameUnderline = "XINGSHU_COLOR_NAME_UNDERLINE";
	internal const bool ColorNameUnderlineDefault = false;

	// 选人界面右侧地图名称提示 (SelectRoleMapNameHint)
	internal const string SelectRoleMapNameEnabled = "XINGSHU_SELECT_ROLE_MAP_NAME";

	internal const bool SelectRoleMapNameEnabledDefault = true;

	internal const string SelectRoleMapNamePosX = "XINGSHU_SELECT_ROLE_MAP_POS_X";
	internal const float SelectRoleMapNamePosXDefault = 0.98f;
	internal const string SelectRoleMapNamePosY = "XINGSHU_SELECT_ROLE_MAP_POS_Y";
	internal const float SelectRoleMapNamePosYDefault = 0.163f;
	internal const string SelectRoleMapNameScale = "XINGSHU_SELECT_ROLE_MAP_SCALE";
	internal const float SelectRoleMapNameScaleDefault = 1.0f;
	internal const float SelectRoleMapNameScaleMin = 0.60f;
	internal const float SelectRoleMapNameScaleMax = 1.80f;
	internal const string SelectRoleMapNameLocked = "XINGSHU_SELECT_ROLE_MAP_LOCKED";
	internal const bool SelectRoleMapNameLockedDefault = false;

	// 战斗里的四种提示共用的样式，和各部件离原位多远，见 FightHudSettings。旧版调过的位置不适用于新的排版，所以不沿用旧键。
	internal const string FightHudPrefix = "XINGSHU_FIGHT_HUD_";
	internal const string FightHudStyle = FightHudPrefix + "STYLE";
	internal const int FightHudStyleDefault = 0;

	// 战斗卡牌打出点数提示 (BattleCardPointHint)
	internal const string BattleCardPointHintEnabled = "XINGSHU_BATTLE_CARD_POINT_HINT";

	internal const bool BattleCardPointHintEnabledDefault = true;

	internal const string BattleCardPointAtkX = "XINGSHU_BATTLE_CARD_ATK_X";
	internal const float BattleCardPointAtkXDefault = 0.03f;
	internal const string BattleCardPointAtkY = "XINGSHU_BATTLE_CARD_ATK_Y";
	internal const float BattleCardPointAtkYDefault = 0.16f;
	internal const string BattleCardPointDefX = "XINGSHU_BATTLE_CARD_DEF_X";
	internal const float BattleCardPointDefXDefault = 0.97f;
	internal const string BattleCardPointDefY = "XINGSHU_BATTLE_CARD_DEF_Y";
	internal const float BattleCardPointDefYDefault = 0.16f;
	internal const string BattleCardPointScale = "XINGSHU_BATTLE_CARD_SCALE";
	internal const float BattleCardPointScaleDefault = 1.0f;
	internal const float BattleCardPointScaleMin = 0.60f;
	internal const float BattleCardPointScaleMax = 1.80f;
	internal const string BattleCardPointLocked = "XINGSHU_BATTLE_CARD_LOCKED";
	internal const bool BattleCardPointLockedDefault = false;
	internal const string BattleCardPointShowForOthers = "XINGSHU_BATTLE_CARD_SHOW_OTHERS";
	internal const bool BattleCardPointShowForOthersDefault = true;

	// 自定义显示统计项掩码 (9项: 击杀/死亡/输出/实际伤害/承伤/治疗/累计金币/转账/移动步数，默认全选 511)
	internal const string StatsWidgetMetricsLegacy = "XINGSHU_STATS_WIDGET_METRICS";

	internal const string StatsWidgetMetrics = "XINGSHU_STATS_WIDGET_METRICS_V2";

	internal const int StatsWidgetMetricsDefault = 511;

	// 自定义大厅背景 (CustomLobbyBackground)
	internal const string CustomLobbyBgEnabled = "XINGSHU_CUSTOM_LOBBY_BG_ENABLED";
	internal const bool CustomLobbyBgEnabledDefault = true;

	internal const string CustomLobbyBgSyncSubPanels = "XINGSHU_CUSTOM_LOBBY_BG_SYNC_SUB";
	internal const bool CustomLobbyBgSyncSubPanelsDefault = false;

	internal const string CustomLobbyBgRandomOnLobby = "XINGSHU_CUSTOM_LOBBY_BG_RANDOM";
	internal const bool CustomLobbyBgRandomOnLobbyDefault = false;

	internal const string CustomLobbyBgSelectedFile = "XINGSHU_CUSTOM_LOBBY_BG_FILE";
	internal const string CustomLobbyBgSelectedFileDefault = "";

	internal const string CustomLobbyBgFolderPath = "XINGSHU_CUSTOM_LOBBY_BG_DIR";
	internal const string CustomLobbyBgFolderPathDefault = "";

	internal const string CustomLobbyBgFillMode = "XINGSHU_CUSTOM_LOBBY_BG_FILL";
	internal const int CustomLobbyBgFillModeDefault = 0;

	internal const string CustomLobbyBgBrightness = "XINGSHU_CUSTOM_LOBBY_BG_BRIGHTNESS";
	internal const float CustomLobbyBgBrightnessMin = 0.30f;
	internal const float CustomLobbyBgBrightnessMax = 1.00f;
	internal const float CustomLobbyBgBrightnessDefault = 1.00f;

	internal const string CustomLobbyBgSpeed = "XINGSHU_CUSTOM_LOBBY_BG_SPEED";
	internal const float CustomLobbyBgSpeedMin = 0.50f;
	internal const float CustomLobbyBgSpeedMax = 2.00f;
	internal const float CustomLobbyBgSpeedDefault = 1.00f;

	internal const string CustomLobbyBgMuted = "XINGSHU_CUSTOM_LOBBY_BG_MUTED";
	internal const bool CustomLobbyBgMutedDefault = true;

	internal const string CustomLobbyBgVolume = "XINGSHU_CUSTOM_LOBBY_BG_VOLUME";
	internal const float CustomLobbyBgVolumeMin = 0.00f;
	internal const float CustomLobbyBgVolumeMax = 1.00f;
	internal const float CustomLobbyBgVolumeDefault = 0.35f;

	internal const string CustomLobbyBgMuteVanillaBgm = "XINGSHU_CUSTOM_LOBBY_BG_MUTE_VANILLA_BGM";
	internal const bool CustomLobbyBgMuteVanillaBgmDefault = false;

	// 游戏理解面板 (原梅加斯伤害计算，含米米收益 / 全角色叠加伤害)
	internal const string MegathDamageHintEnabled = "XINGSHU_MEGATH_DMG_HINT";
	internal const bool MegathDamageHintEnabledDefault = true;
	internal const string MegathDamageHintPosX = "XINGSHU_MEGATH_DMG_X";
	internal const float MegathDamageHintPosXDefault = 0.78f;
	internal const string MegathDamageHintPosY = "XINGSHU_MEGATH_DMG_Y";
	internal const float MegathDamageHintPosYDefault = 0.78f;
	internal const string MegathDamageHintScale = "XINGSHU_MEGATH_DMG_SCALE";
	internal const float MegathDamageHintScaleMin = 0.60f;
	internal const float MegathDamageHintScaleMax = 1.80f;
	internal const float MegathDamageHintScaleDefault = 1.0f;
	internal const string MegathDamageHintLocked = "XINGSHU_MEGATH_DMG_LOCKED";
	internal const bool MegathDamageHintLockedDefault = false;
	internal const string MegathDamageHintCollapsed = "XINGSHU_MEGATH_DMG_COLLAPSED";
	internal const bool MegathDamageHintCollapsedDefault = false;
	internal const string GameInsightMimiEnabled = "XINGSHU_INSIGHT_MIMI";
	internal const bool GameInsightMimiEnabledDefault = true;
	internal const string GameInsightStackDamageEnabled = "XINGSHU_INSIGHT_STACK_DMG";
	internal const bool GameInsightStackDamageEnabledDefault = true;
	internal const string StatsWidgetDetailedMode = "XINGSHU_STATS_WIDGET_DETAILED";
	internal const bool StatsWidgetDetailedModeDefault = false;
	internal const string MatchEconomyPanelVisible = "XINGSHU_ECONOMY_PANEL_VISIBLE";
	internal const bool MatchEconomyPanelVisibleDefault = false;
	internal const string MatchEconomyPanelX = "XINGSHU_ECONOMY_PANEL_X";
	internal const float MatchEconomyPanelXDefault = 24f;
	internal const string MatchEconomyPanelY = "XINGSHU_ECONOMY_PANEL_Y";
	internal const float MatchEconomyPanelYDefault = 88f;

	// 独立窗口：商店购牌 (MatchShopPanel) 与 筹码选择 (MatchChipPanel) + 可自定义配色与显示选项
	internal const string MatchShopPanelVisible = "XINGSHU_SHOP_PANEL_VISIBLE";
	internal const bool MatchShopPanelVisibleDefault = false;
	internal const string MatchShopPanelX = "XINGSHU_SHOP_PANEL_X";
	internal const float MatchShopPanelXDefault = 24f;
	internal const string MatchShopPanelY = "XINGSHU_SHOP_PANEL_Y";
	internal const float MatchShopPanelYDefault = 88f;
	internal const string MatchShopPanelScale = "XINGSHU_SHOP_PANEL_SCALE";
	internal const float MatchShopPanelScaleDefault = 1.0f;
	internal const float MatchShopPanelScaleMin = 0.60f;
	internal const float MatchShopPanelScaleMax = 1.60f;
	internal const string MatchShopPanelLocked = "XINGSHU_SHOP_PANEL_LOCKED";
	internal const bool MatchShopPanelLockedDefault = false;
	// Off: neither the shelf that pops up nor the window with the record.
	internal const string ShopTrackerEnabled = "XINGSHU_SHOP_TRACKER_ENABLED";
	internal const bool ShopTrackerEnabledDefault = true;

	internal const string MatchChipPanelVisible = "XINGSHU_CHIP_PANEL_VISIBLE";
	internal const bool MatchChipPanelVisibleDefault = false;
	internal const string MatchChipPanelX = "XINGSHU_CHIP_PANEL_X";
	internal const float MatchChipPanelXDefault = 576f;
	internal const string MatchChipPanelY = "XINGSHU_CHIP_PANEL_Y";
	internal const float MatchChipPanelYDefault = 88f;
	internal const string MatchChipPanelScale = "XINGSHU_CHIP_PANEL_SCALE";
	internal const float MatchChipPanelScaleDefault = 1.0f;
	internal const float MatchChipPanelScaleMin = 0.60f;
	internal const float MatchChipPanelScaleMax = 1.60f;
	internal const string MatchChipPanelLocked = "XINGSHU_CHIP_PANEL_LOCKED";
	internal const bool MatchChipPanelLockedDefault = false;
	internal const string ChipTrackerEnabled = "XINGSHU_CHIP_TRACKER_ENABLED";
	internal const bool ChipTrackerEnabledDefault = true;

	internal const string ChipColorByQuality = "XINGSHU_CHIP_COLOR_BY_QUALITY";
	internal const bool ChipColorByQualityDefault = true;
	internal const string ChipBoldFont = "XINGSHU_CHIP_BOLD_FONT";
	internal const bool ChipBoldFontDefault = true;
	internal const string ChipColorNone = "XINGSHU_CHIP_COLOR_NONE";
	internal const string ChipColorNoneDefault = "#E2E8F0";
	internal const string ChipColorBlue = "XINGSHU_CHIP_COLOR_BLUE";
	internal const string ChipColorBlueDefault = "#58B8FF";
	internal const string ChipColorPurple = "XINGSHU_CHIP_COLOR_PURPLE";
	internal const string ChipColorPurpleDefault = "#D56BFF";
	internal const string ChipColorOrange = "XINGSHU_CHIP_COLOR_ORANGE";
	internal const string ChipColorOrangeDefault = "#FFAA2B";
	internal const string ChipShowQualityBadge = "XINGSHU_CHIP_SHOW_QUALITY_BADGE";
	internal const bool ChipShowQualityBadgeDefault = false;
	internal const string ChipShowUnchosen = "XINGSHU_CHIP_SHOW_UNCHOSEN";
	internal const bool ChipShowUnchosenDefault = true;
	internal const string ChipShowReroll = "XINGSHU_CHIP_SHOW_REROLL";
	internal const bool ChipShowRerollDefault = true;
	internal const string ChipSortByQuality = "XINGSHU_CHIP_SORT_BY_QUALITY";
	internal const bool ChipSortByQualityDefault = true;
	internal const string ChipShowKeyword = "XINGSHU_CHIP_SHOW_KEYWORD";
	internal const bool ChipShowKeywordDefault = false;

	internal const string ShopColorByCardType = "XINGSHU_SHOP_COLOR_BY_TYPE";
	internal const bool ShopColorByCardTypeDefault = true;
	internal const string ShopShowCardCost = "XINGSHU_SHOP_SHOW_COST";
	internal const bool ShopShowCardCostDefault = true;
	internal const string ShopShowUnboughtShelf = "XINGSHU_SHOP_SHOW_UNBOUGHT";
	internal const bool ShopShowUnboughtShelfDefault = true;
	internal const string ShopAggregateCards = "XINGSHU_SHOP_AGGREGATE_CARDS";
	internal const bool ShopAggregateCardsDefault = true;
	internal const string ShopHideEmptyVisits = "XINGSHU_SHOP_HIDE_EMPTY";
	internal const bool ShopHideEmptyVisitsDefault = false;

	internal const string EconomyPanelFontDelta = "XINGSHU_ECONOMY_FONT_DELTA";
	internal const int EconomyPanelFontDeltaDefault = 0;
	internal const int EconomyPanelFontDeltaMin = -2;
	internal const int EconomyPanelFontDeltaMax = 4;

	// 角色状态显示 (PlayerCombatStatusHud：棋盘角色头顶与怪物推演同层锁死 + 左侧玩家栏的信息条)
	internal const string PlayerCombatHudEnabled = "XINGSHU_PLAYER_COMBAT_HUD";
	internal const bool PlayerCombatHudEnabledDefault = true;
	internal const string PlayerCombatHudShowHead = "XINGSHU_PLAYER_HUD_HEAD";
	internal const bool PlayerCombatHudShowHeadDefault = true;
	internal const string PlayerCombatHudShowAvatar = "XINGSHU_PLAYER_HUD_AVATAR";
	internal const bool PlayerCombatHudShowAvatarDefault = true;
	// V2: the plates used to hang on the bounds of the sprite. An offset that made up
	// for that would now move them away from the hair.
	internal const string PlayerCombatHudHeadOffsetY = "XINGSHU_PLAYER_HEAD_OFF_Y_V2";
	internal const float PlayerCombatHudHeadOffsetYMin = -120f;
	internal const float PlayerCombatHudHeadOffsetYMax = 120f;
	internal const float PlayerCombatHudHeadOffsetYDefault = 0f;
	internal const string PlayerCombatHudScale = "XINGSHU_PLAYER_HUD_SCALE";
	internal const float PlayerCombatHudScaleMin = 0.60f;
	internal const float PlayerCombatHudScaleMax = 1.80f;
	internal const float PlayerCombatHudScaleDefault = 1.0f;
	internal const string PlayerCombatHudShowCd = "XINGSHU_PLAYER_HUD_CD";
	internal const bool PlayerCombatHudShowCdDefault = true;
	internal const string PlayerCombatHudShowHp = "XINGSHU_PLAYER_HUD_HP";
	internal const bool PlayerCombatHudShowHpDefault = true;
	internal const string PlayerCombatHudShowAtkDef = "XINGSHU_PLAYER_HUD_ATKDEF";
	internal const bool PlayerCombatHudShowAtkDefDefault = true;
	internal const string PlayerCombatHudShowStripDelta = "XINGSHU_PLAYER_HUD_STRIP_DELTA";
	internal const bool PlayerCombatHudShowStripDeltaDefault = true;
	internal const string PlayerCombatHudShowMove = "XINGSHU_PLAYER_HUD_MOVE";
	internal const bool PlayerCombatHudShowMoveDefault = true;
	internal const string PlayerCombatHudShowFigure = "XINGSHU_PLAYER_HUD_FIGURE";
	internal const bool PlayerCombatHudShowFigureDefault = true;

	// 局内左侧玩家栏 (PanelPlace)：信息条、状态图标、关键筹码、手牌各存一份大小和偏移，
	// 键名是这个前缀加部件名。旧版调过的位置不适用于新的默认排版，所以不沿用旧键。
	internal const string PlayerPanelPrefix = "XINGSHU_PLAYER_PANEL_";
	internal const string PlayerPanelNames = "XINGSHU_PLAYER_PANEL_NAMES";
	internal const bool PlayerPanelNamesDefault = true;

	// 左侧玩家栏的 Buff 图标 (PlayerStarBuffHud：独立模块 player-star-buffs)
	internal const string PlayerStarBuffsEnabled = "XINGSHU_STAR_BUFFS_ENABLED";
	internal const bool PlayerStarBuffsEnabledDefault = true;
	internal const string PlayerStarBuffsMaxIcons = "XINGSHU_STAR_BUFFS_MAX";
	internal const int PlayerStarBuffsMaxIconsMin = 3;
	internal const int PlayerStarBuffsMaxIconsMax = 16;
	internal const int PlayerStarBuffsMaxIconsDefault = 8;
	internal const string PlayerStarBuffsCatMove = "XINGSHU_STAR_BUFFS_CAT_MOVE";
	internal const bool PlayerStarBuffsCatMoveDefault = true;
	internal const string PlayerStarBuffsCatHero = "XINGSHU_STAR_BUFFS_CAT_HERO";
	internal const bool PlayerStarBuffsCatHeroDefault = true;
	internal const string PlayerStarBuffsCatCombat = "XINGSHU_STAR_BUFFS_CAT_COMBAT";
	internal const bool PlayerStarBuffsCatCombatDefault = true;
	internal const string PlayerStarBuffsCatDebuff = "XINGSHU_STAR_BUFFS_CAT_DEBUFF";
	internal const bool PlayerStarBuffsCatDebuffDefault = true;
	internal const string PlayerStarBuffsCatEvent = "XINGSHU_STAR_BUFFS_CAT_EVENT";
	internal const bool PlayerStarBuffsCatEventDefault = true;
	internal const string PlayerStarBuffsCatOther = "XINGSHU_STAR_BUFFS_CAT_OTHER";
	internal const bool PlayerStarBuffsCatOtherDefault = true;
	internal const string PlayerStarBuffsDisabledIds = "XINGSHU_STAR_BUFFS_DISABLED_IDS";
	internal const string PlayerStarBuffsDisabledIdsDefault = "";
	internal const string PlayerStarBuffsEnabledIds = "XINGSHU_STAR_BUFFS_ENABLED_IDS";
	internal const string PlayerStarBuffsEnabledIdsDefault = "";

	// 局内左侧玩家栏的关键筹码 (PlayerKeyChips)。编号留空表示使用推荐的筹码，"0" 表示一个也不选。
	internal const string PlayerKeyChipsEnabled = "XINGSHU_KEY_CHIPS_ENABLED";
	internal const bool PlayerKeyChipsEnabledDefault = true;
	internal const string PlayerKeyChipsIds = "XINGSHU_KEY_CHIPS_IDS";

	// 按角色和皮肤选立绘版本 (PortraitChoice)。写成“角色编号:版本”和“角色编号/皮肤编号:版本”，0 为跟随游戏的直播模式，1 为纯真天使，2 为正常版。没有写的皮肤和角色一样，没有写的角色跟随游戏。
	internal const string PortraitChoiceEnabled = "XINGSHU_PORTRAIT_CHOICE_ENABLED";
	internal const bool PortraitChoiceEnabledDefault = true;
	internal const string PortraitChoices = "XINGSHU_PORTRAIT_CHOICES";
	internal const string PortraitChoicesDefault = "";
	// 其中选了官方旧版立绘的皮肤。写成“角色编号/皮肤编号=版本编号”，版本编号见 PortraitEditions.Table.cs。只在皮肤选了那一版所属的纯真天使或正常版时有效。
	internal const string PortraitEditions = "XINGSHU_PORTRAIT_EDITIONS";
	internal const string PortraitEditionsDefault = "";

	// 功能中心界面风格 (0=原版精致 UI 皮肤, 1=毛玻璃圆角通透框架, 2=漫画贴纸风皮肤)
	internal const string UiCenterStyle = "XINGSHU_UI_CENTER_STYLE";
	internal const int UiCenterStyleDefault = 0;
	// On a computer: 3 = everything on one board, 4 = a panel at the side of the play. It comes with the board. Kept apart from the
	// skins, of which an older version finds the one that was chosen for it.
	internal const string UiCenterDesktopStyle = "XINGSHU_UI_CENTER_DESKTOP_STYLE";
	internal const int UiCenterDesktopStyleDefault = 3;
	// The panel stands on the left (0) or on the right (1).
	internal const string UiCenterSide = "XINGSHU_UI_CENTER_SIDE";
	internal const int UiCenterSideDefault = 1;
	// The features that have a switch in the small panel of the ball, in their order.
	internal const string UiCenterQuick = "XINGSHU_UI_CENTER_QUICK";
	internal const string UiCenterQuickDefault = "game-speed,knockback-preview,hand-monitor,hand-organizer";

	// 漫画贴纸风皮肤配色预设 (0=派对明彩, 1=霓虹漫夜, 2=蜜桃汽水, 3=赛博青柠)
	internal const string UiComicThemePreset = "XINGSHU_UI_COMIC_PRESET";
	internal const int UiComicThemePresetDefault = 0;

	// 毛玻璃 UI 自定义配色与透明度
	internal const string UiGlassThemePreset = "XINGSHU_UI_GLASS_PRESET";
	internal const int UiGlassThemePresetDefault = 0;

	internal const string UiGlassCustomHue = "XINGSHU_UI_GLASS_HUE";
	internal const float UiGlassCustomHueMin = 0f;
	internal const float UiGlassCustomHueMax = 360f;
	internal const float UiGlassCustomHueDefault = 212f;

	internal const string UiGlassShellAlpha = "XINGSHU_UI_GLASS_SHELL_ALPHA";
	internal const float UiGlassShellAlphaMin = 0.45f;
	internal const float UiGlassShellAlphaMax = 0.96f;
	internal const float UiGlassShellAlphaDefault = 0.86f;

	internal const string UiGlassCardAlpha = "XINGSHU_UI_GLASS_CARD_ALPHA";
	internal const float UiGlassCardAlphaMin = 0.35f;
	internal const float UiGlassCardAlphaMax = 0.95f;
	internal const float UiGlassCardAlphaDefault = 0.78f;

	// 星枢社区信誉分与高信誉车队 (CreditGuardRuntime：独立模块 credit-guard)
	internal const string CreditGuardEnabled = "XINGSHU_CREDIT_ENABLED";
	internal const bool CreditGuardEnabledDefault = true;
	internal const string CreditGuardHudStrip = "XINGSHU_CREDIT_HUD_STRIP";
	internal const bool CreditGuardHudStripDefault = true;
	internal const string CreditGuardMinCredit = "XINGSHU_CREDIT_MIN_SCORE";
	internal const int CreditGuardMinCreditDefault = 85;
	internal const string CreditGuardMaxGiveUpRate = "XINGSHU_CREDIT_MAX_GIVEUP";
	internal const int CreditGuardMaxGiveUpRateDefault = 15;
	internal const string CreditGuardBlockBlacklisted = "XINGSHU_CREDIT_BLOCK_BLACKLIST";
	internal const bool CreditGuardBlockBlacklistedDefault = true;
	internal const string CreditGuardAutoKick = "XINGSHU_CREDIT_AUTO_KICK";
	internal const bool CreditGuardAutoKickDefault = false;
	// 自动移出单独的分数线；0 表示和标红用同一条
	internal const string CreditGuardKickBelow = "XINGSHU_CREDIT_KICK_SCORE";
	internal const int CreditGuardKickBelowDefault = 0;
	// 给谁点了游戏里的赞，信誉赞也一起点
	internal const string CreditGuardLikeAlong = "XINGSHU_CREDIT_LIKE_ALONG";
	internal const bool CreditGuardLikeAlongDefault = true;
	internal const string CreditGuardAutoReady = "XINGSHU_CREDIT_AUTO_READY";
	internal const bool CreditGuardAutoReadyDefault = true;
	internal const string CreditGuardExtendRoomWait = "XINGSHU_CREDIT_EXTEND_ROOM_WAIT";
	internal const bool CreditGuardExtendRoomWaitDefault = true;
	internal const string CreditGuardRoomWaitMinutes = "XINGSHU_CREDIT_ROOM_WAIT_MINUTES";
	internal const int CreditGuardRoomWaitMinutesDefault = 60;

	// 防御点数提示面板缩放 (DefensePointHint)
	internal const string DefenseHintScale = "XINGSHU_DEFENSE_HINT_SCALE";
	internal const float DefenseHintScaleDefault = 1.0f;
	internal const float DefenseHintScaleMin = 0.7f;
	internal const float DefenseHintScaleMax = 1.6f;
	// Whether the same feature also says which attack cards to play.
	internal const string AttackHintEnabled = "XINGSHU_ATTACK_HINT_ENABLED";
	internal const bool AttackHintEnabledDefault = true;

	// 手牌整理与合并 (HandCardOrganizerRuntime：独立模块 hand-organizer)
	internal const string HandOrganizerEnabled = "XINGSHU_HAND_ORG_ENABLED";
	internal const bool HandOrganizerEnabledDefault = true;
	internal const string HandOrganizerDefaultMerge = "XINGSHU_HAND_ORG_DEFAULT_MERGE";
	internal const bool HandOrganizerDefaultMergeDefault = true;
	internal const string HandOrganizerDefaultSort = "XINGSHU_HAND_ORG_DEFAULT_SORT";
	internal const int HandOrganizerDefaultSortDefault = 0;
	// 手牌上方的面板 (HandPanelView)
	internal const string HandOrganizerShowPanel = "XINGSHU_HAND_ORG_SHOW_TOOLBAR";
	internal const bool HandOrganizerShowPanelDefault = true;
	internal const string HandOrganizerPanelLocked = "XINGSHU_HAND_ORG_LOCKED";
	internal const bool HandOrganizerPanelLockedDefault = false;
	// 0 书签，1 横条，2 浮标
	internal const string HandOrganizerPanelStyle = "XINGSHU_HAND_ORG_PANEL_STYLE";
	internal const int HandOrganizerPanelStyleDefault = 0;
	internal const string HandOrganizerPanelSize = "XINGSHU_HAND_ORG_PANEL_SIZE";
	internal const float HandOrganizerPanelSizeDefault = 1.0f;
	internal const float HandOrganizerPanelSizeMin = 0.7f;
	internal const float HandOrganizerPanelSizeMax = 1.45f;
	// 离原位多远：向右、向上
	internal const string HandOrganizerPanelSide = "XINGSHU_HAND_ORG_PANEL_SIDE";
	internal const float HandOrganizerPanelSideMax = XingShuRuntime.Utilities.HandPanelLook.MostSide;
	internal const string HandOrganizerPanelLift = "XINGSHU_HAND_ORG_PANEL_LIFT";
	internal const float HandOrganizerPanelLiftMax = XingShuRuntime.Utilities.HandPanelLook.MostLift;
	internal const string HandOrganizerHotkey = "XINGSHU_HAND_ORG_HOTKEY";

	// 后续事件刷怪位置预警（2回合内，EventMonsterSpawnRuntime）
	internal const string EventSpawnPreviewEnabled = "XINGSHU_EVENT_SPAWN_PREVIEW_ENABLED";
	internal const bool EventSpawnPreviewEnabledDefault = true;
	internal const string EventSpawnShowToggle = "XINGSHU_EVENT_SPAWN_SHOW_TOGGLE";
	internal const bool EventSpawnShowToggleDefault = true;
	internal const string EventSpawnShowBanner = "XINGSHU_EVENT_SPAWN_SHOW_BANNER";
	internal const bool EventSpawnShowBannerDefault = true;
	internal const string EventSpawnUiLocked = "XINGSHU_EVENT_SPAWN_UI_LOCKED";
	internal const bool EventSpawnUiLockedDefault = false;
	internal const string EventSpawnUiScale = "XINGSHU_EVENT_SPAWN_UI_SCALE";
	internal const float EventSpawnUiScaleDefault = 1.0f;
	internal const float EventSpawnUiScaleMin = 0.65f;
	internal const float EventSpawnUiScaleMax = 1.60f;
	// 棋盘上的怪物小人和字块各有多实：0 不显示，1 完全不透明
	internal const string EventSpawnFigureSolid = "XINGSHU_EVENT_SPAWN_FIGURE_SOLID";
	internal const float EventSpawnFigureSolidDefault = 0.60f;
	internal const string EventSpawnTagSolid = "XINGSHU_EVENT_SPAWN_TAG_SOLID";
	internal const float EventSpawnTagSolidDefault = 0.90f;
	// 顶部提示条被用户拖到了哪里（0 到 1）；负数表示没有动过，停在原版轮数条下面。旧横幅的位置不沿用
	internal const string EventSpawnBarX = "XINGSHU_EVENT_SPAWN_BAR_X";
	internal const string EventSpawnBarY = "XINGSHU_EVENT_SPAWN_BAR_Y";
	internal const float EventSpawnBarUnmoved = -1f;

	// 行动辅助（独立模块 action-assist：遥控骰子/选点数多岔路落点与棋盘路线预览）
	internal const string ActionAssistEnabled = "XINGSHU_ACTION_ASSIST_ENABLED";
	internal const bool ActionAssistEnabledDefault = true;
	internal const string ActionAssistShowIcons = "XINGSHU_ACTION_ASSIST_SHOW_ICONS";
	internal const bool ActionAssistShowIconsDefault = true;
	internal const string ActionAssistShowBranchFilter = "XINGSHU_ACTION_ASSIST_SHOW_BRANCH_FILTER";
	internal const bool ActionAssistShowBranchFilterDefault = true;
	internal const string ActionAssistShowBoardPath = "XINGSHU_ACTION_ASSIST_SHOW_BOARD_PATH";
	internal const bool ActionAssistShowBoardPathDefault = true;
	internal const string ActionAssistShowSummaryBar = "XINGSHU_ACTION_ASSIST_SHOW_SUMMARY_BAR";
	internal const bool ActionAssistShowSummaryBarDefault = true;
	internal const string ActionAssistIconScale = "XINGSHU_ACTION_ASSIST_ICON_SCALE";
	internal const float ActionAssistIconScaleDefault = 1.0f;
	internal const float ActionAssistIconScaleMin = 0.70f;
	internal const float ActionAssistIconScaleMax = 1.40f;

	// 原生选卡框队友透视展示（艾玛选牌 / 芬妮二选一事件 / 商店购牌 / 筹码选择）
	internal const string GameInsightEmmaCardShowcaseEnabled = "XINGSHU_GAME_INSIGHT_EMMA_SHOWCASE";
	internal const bool GameInsightEmmaCardShowcaseEnabledDefault = true;
	internal const string GameInsightFannyCardShowcaseEnabled = "XINGSHU_GAME_INSIGHT_FANNY_SHOWCASE";
	internal const bool GameInsightFannyCardShowcaseEnabledDefault = true;
	internal const string EconomyShopCardShowcaseEnabled = "XINGSHU_ECONOMY_SHOP_SHOWCASE";
	internal const bool EconomyShopCardShowcaseEnabledDefault = true;
	internal const string EconomyChipCardShowcaseEnabled = "XINGSHU_ECONOMY_CHIP_SHOWCASE";
	internal const bool EconomyChipCardShowcaseEnabledDefault = true;
	internal const string SelectionShowcaseAutoHide = "XINGSHU_SELECTION_SHOWCASE_AUTO_HIDE";
	internal const bool SelectionShowcaseAutoHideDefault = true;

	// 筹码弹窗多久后自动收起。样式、大小和位置见 TeamPickPrefix
	internal const string ChipShowcaseAutoHide = "XINGSHU_CHIP_SHOWCASE_AUTO_HIDE";
	internal const bool ChipShowcaseAutoHideDefault = true;
	internal const string ChipShowcaseAutoHideSec = "XINGSHU_CHIP_SHOWCASE_AUTO_HIDE_SEC";
	internal const int ChipShowcaseAutoHideSecDefault = 10;
	internal const int ShowcaseAutoHideSecMin = 1;
	internal const int ShowcaseAutoHideSecMax = 60;

	// 商店弹窗多久后自动收起。样式、大小和位置见 TeamPickPrefix
	internal const string ShopShowcaseAutoHide = "XINGSHU_SHOP_SHOWCASE_AUTO_HIDE";
	internal const bool ShopShowcaseAutoHideDefault = true;
	internal const string ShopShowcaseAutoHideSec = "XINGSHU_SHOP_SHOWCASE_AUTO_HIDE_SEC";
	internal const int ShopShowcaseAutoHideSecDefault = 10;
	internal const string ShopShowcaseSelfVendor = "XINGSHU_SHOP_SHOWCASE_SELF_VENDOR";
	internal const bool ShopShowcaseSelfVendorDefault = true;
	internal const string ShopShowcaseSelfBuildShop = "XINGSHU_SHOP_SHOWCASE_SELF_BUILD_SHOP";
	internal const bool ShopShowcaseSelfBuildShopDefault = true;

	// 怪物状态独立模块（monster-status，技能冷却、反击图标、预计星币，独立于击飞预测）
	internal const string MonsterCooldownEnabled = "XINGSHU_MONSTER_COOLDOWN_ENABLED";
	internal const bool MonsterCooldownEnabledDefault = true;
	internal const string MonsterStatusShowReward = "XINGSHU_MONSTER_STATUS_SHOW_REWARD";
	internal const bool MonsterStatusShowRewardDefault = true;
	internal const string MonsterStatusShowCounter = "XINGSHU_MONSTER_STATUS_SHOW_COUNTER";
	internal const bool MonsterStatusShowCounterDefault = true;
	internal const string MonsterStatusShowCooldown = "XINGSHU_MONSTER_STATUS_SHOW_CD";
	internal const bool MonsterStatusShowCooldownDefault = true;
	internal const string MonsterStatusShowHead = "XINGSHU_MONSTER_STATUS_SHOW_HEAD";
	internal const bool MonsterStatusShowHeadDefault = true;
	internal const string MonsterStatusScale = "XINGSHU_MONSTER_STATUS_SCALE";
	internal const float MonsterStatusScaleMin = 0.70f;
	internal const float MonsterStatusScaleMax = 1.80f;
	internal const float MonsterStatusScaleDesktopDefault = 1.00f;
	internal const float MonsterStatusScaleMobileDefault = 1.30f;
	// 同一格几只怪的挑战先后，以及怪物行动顺序（monster-status 的一部分）
	internal const string MonsterOrderLines = "XINGSHU_MONSTER_ORDER_LINES";
	internal const bool MonsterOrderLinesDefault = true;
	internal const string MonsterOrderTurns = "XINGSHU_MONSTER_ORDER_TURNS";
	internal const bool MonsterOrderTurnsDefault = true;
	internal const string MonsterOrderScale = "XINGSHU_MONSTER_ORDER_SCALE";
	internal const float MonsterOrderScaleMin = 0.70f;
	internal const float MonsterOrderScaleMax = 1.60f;
	internal const float MonsterOrderScaleDefault = 1.00f;

	// 更详细的进战数据独立模块（combat-detail-hud：被挑战与进战时展示原生状态图标徽章/详细卡片与额外战斗Buff特效）
	internal const string CombatDetailHudEnabled = "XINGSHU_COMBAT_DETAIL_ENABLED";
	internal const bool CombatDetailHudEnabledDefault = true;
	// 0 = 图标徽章（默认，无黑框、原生Buff/筹码/技能/反击图标 + 悬停详览），1 = 详细卡片列表（BattleBuffDisplay 样式）
	internal const string CombatDetailHudDisplayMode = "XINGSHU_COMBAT_DETAIL_DISPLAY_MODE";
	internal const int CombatDetailHudDisplayModeDefault = 0;
	internal const string CombatDetailHudShowVfx = "XINGSHU_COMBAT_DETAIL_SHOW_VFX";
	internal const bool CombatDetailHudShowVfxDefault = true;
	internal const string CombatDetailHudShowCaptions = "XINGSHU_COMBAT_DETAIL_SHOW_CAPTIONS";
	internal const bool CombatDetailHudShowCaptionsDefault = true;
	internal const string CombatDetailHudShowOnChallenge = "XINGSHU_COMBAT_DETAIL_CHALLENGE";
	internal const bool CombatDetailHudShowOnChallengeDefault = true;
	internal const string CombatDetailHudShowForOthers = "XINGSHU_COMBAT_DETAIL_OTHERS";
	internal const bool CombatDetailHudShowForOthersDefault = true;
	internal const string CombatDetailHudShowAllBuffs = "XINGSHU_COMBAT_DETAIL_ALL_BUFFS";
	internal const bool CombatDetailHudShowAllBuffsDefault = true;
	internal const string CombatDetailHudShowRelics = "XINGSHU_COMBAT_DETAIL_RELICS";
	internal const bool CombatDetailHudShowRelicsDefault = true;
	internal const string CombatDetailHudExcludedBuffIds = "XINGSHU_COMBAT_DETAIL_EXCLUDED_BUFFS";
	internal const string CombatDetailHudExcludedVfxIds = "XINGSHU_COMBAT_DETAIL_EXCLUDED_VFX";
	// 0 = 血条旁边（默认），1 = 点数上方，2 = 两侧中段。旧版的 3（自由拖动位置）按 0 处理
	internal const string CombatDetailHudPlacement = "XINGSHU_COMBAT_DETAIL_PLACEMENT";
	internal const int CombatDetailHudPlacementDefault = 0;
	internal const string CombatDetailHudScale = "XINGSHU_COMBAT_DETAIL_SCALE";
	internal const float CombatDetailHudScaleMin = 0.70f;
	internal const float CombatDetailHudScaleMax = 1.80f;
	internal const float CombatDetailHudScaleDesktopDefault = 1.00f;
	internal const float CombatDetailHudScaleMobileDefault = 1.25f;
	internal const string CombatDetailHudOffsetY = "XINGSHU_COMBAT_DETAIL_OFFSET_Y";
	internal const float CombatDetailHudOffsetYMin = -240f;
	internal const float CombatDetailHudOffsetYMax = 240f;
	internal const float CombatDetailHudOffsetYDefault = 0f;
	internal const string CombatDetailHudAtkX = "XINGSHU_COMBAT_DETAIL_ATK_X";
	internal const float CombatDetailHudAtkXDefault = 0.03f;
	internal const string CombatDetailHudAtkY = "XINGSHU_COMBAT_DETAIL_ATK_Y";
	internal const float CombatDetailHudAtkYDefault = 0.44f;
	internal const string CombatDetailHudDefX = "XINGSHU_COMBAT_DETAIL_DEF_X";
	internal const float CombatDetailHudDefXDefault = 0.97f;
	internal const string CombatDetailHudDefY = "XINGSHU_COMBAT_DETAIL_DEF_Y";
	internal const float CombatDetailHudDefYDefault = 0.44f;
	internal const string CombatDetailHudLocked = "XINGSHU_COMBAT_DETAIL_LOCKED";
	internal const bool CombatDetailHudLockedDefault = false;

	// 组队与开黑查询独立模块（party-detector）
	internal const string PartyDetectorEnabled = "XINGSHU_PARTY_DETECTOR_ENABLED";
	internal const bool PartyDetectorEnabledDefault = true;
	internal const string PartyDetectorShowInRoom = "XINGSHU_PARTY_SHOW_ROOM";
	internal const bool PartyDetectorShowInRoomDefault = true;
	internal const string PartyDetectorShowInBattle = "XINGSHU_PARTY_SHOW_BATTLE";
	internal const bool PartyDetectorShowInBattleDefault = true;
	internal const string PartyDetectorShowRoomBanner = "XINGSHU_PARTY_SHOW_BANNER";
	internal const bool PartyDetectorShowRoomBannerDefault = true;
	internal const string PartyDetectorShowSoloTag = "XINGSHU_PARTY_SHOW_SOLO";
	internal const bool PartyDetectorShowSoloTagDefault = false;
	internal const string PartyDetectorShowToolTag = "XINGSHU_PARTY_SHOW_TOOL_TAG";
	internal const bool PartyDetectorShowToolTagDefault = true;
	internal const string PartyDetectorCloudEnabled = "XINGSHU_PARTY_CLOUD_ENABLED";
	internal const bool PartyDetectorCloudEnabledDefault = true;

	// 分叉路口走向箭头独立模块（monster-fork-arrows：地图红黄绿分叉优先级箭头）
	internal const string MonsterForkArrowsEnabled = "XINGSHU_FORK_ARROWS_ENABLED";
	internal const bool MonsterForkArrowsEnabledDefault = true;
	internal const string MonsterForkArrowsPveOnly = "XINGSHU_FORK_ARROWS_PVE_ONLY";
	internal const bool MonsterForkArrowsPveOnlyDefault = true;
	internal const string MonsterForkArrowsShowRankNumber = "XINGSHU_FORK_ARROWS_SHOW_RANK";
	internal const bool MonsterForkArrowsShowRankNumberDefault = true;
	internal const string MonsterForkArrowsScale = "XINGSHU_FORK_ARROWS_SCALE";
	internal const float MonsterForkArrowsScaleDefault = 1.0f;
	internal const float MonsterForkArrowsScaleMin = 0.60f;
	internal const float MonsterForkArrowsScaleMax = 1.80f;
	internal const string MonsterForkArrowsAlpha = "XINGSHU_FORK_ARROWS_ALPHA";
	internal const float MonsterForkArrowsAlphaDefault = 0.92f;
	internal const float MonsterForkArrowsAlphaMin = 0.35f;
	internal const float MonsterForkArrowsAlphaMax = 1.00f;

	// 寻路落点受击预警独立模块（landing-threat-count：选择方向时，在每个落点旁边写出被怪物打到的可能性；用怪物突击门选怪物时，写在每只怪物下面）
	internal const string LandingThreatEnabled = "XINGSHU_LANDING_THREAT_ENABLED";
	internal const bool LandingThreatEnabledDefault = true;
	internal const string LandingThreatOnlySelf = "XINGSHU_LANDING_THREAT_ONLY_SELF";
	internal const bool LandingThreatOnlySelfDefault = true;
	internal const string LandingThreatShowOnRemoteDice = "XINGSHU_LANDING_THREAT_REMOTE_DICE";
	internal const bool LandingThreatShowOnRemoteDiceDefault = true;
	internal const string LandingThreatShowHoverDetail = "XINGSHU_LANDING_THREAT_HOVER_DETAIL";
	internal const bool LandingThreatShowHoverDetailDefault = true;
	internal const string LandingThreatScale = "XINGSHU_LANDING_THREAT_SCALE";
	internal const float LandingThreatScaleDefault = 1.0f;
	internal const float LandingThreatScaleMin = 0.60f;
	internal const float LandingThreatScaleMax = 1.80f;

	// 好友一键观战助手独立模块（friend-watch：好友/房间防卡死一键观战、自动跟视角、房号/观战码直达与安全退出）
	internal const string WatchAssistantEnabled = "XINGSHU_WATCH_ASSIST_ENABLED";
	internal const bool WatchAssistantEnabledDefault = true;
	internal const string WatchAssistantFriendList = "XINGSHU_WATCH_ASSIST_FRIEND_LIST";
	internal const bool WatchAssistantFriendListDefault = true;
	internal const string WatchAssistantRoomList = "XINGSHU_WATCH_ASSIST_ROOM_LIST";
	internal const bool WatchAssistantRoomListDefault = true;
	internal const string WatchAssistantAutoFollow = "XINGSHU_WATCH_ASSIST_AUTO_FOLLOW";
	internal const bool WatchAssistantAutoFollowDefault = true;
	internal const string WatchAssistantInBattleBar = "XINGSHU_WATCH_ASSIST_BATTLE_BAR";
	internal const bool WatchAssistantInBattleBarDefault = true;

	// 行动辅助扩展项（融合 QuickRoute：移动寻路导航条、一键直达最终点、镜头预览、手牌悬浮预览、移动按钮旁的移动速度加减、隐藏升星提示、自动跳店/放怪）
	internal const string ActionAssistNavBarEnabled = "XINGSHU_ACTION_ASSIST_NAV_BAR";
	internal const bool ActionAssistNavBarEnabledDefault = true;
	internal const string ActionAssistAutoGo = "XINGSHU_ACTION_ASSIST_AUTO_GO";
	internal const bool ActionAssistAutoGoDefault = true;
	internal const string ActionAssistCameraPreview = "XINGSHU_ACTION_ASSIST_CAMERA_PREVIEW";
	internal const bool ActionAssistCameraPreviewDefault = true;
	internal const string ActionAssistNavOffsetY = "XINGSHU_ACTION_ASSIST_NAV_OFFSET_Y";
	internal const float ActionAssistNavOffsetYDefault = 0f;
	internal const float ActionAssistNavOffsetYMin = -120f;
	internal const float ActionAssistNavOffsetYMax = 240f;
	internal const string ActionAssistNavScale = "XINGSHU_ACTION_ASSIST_NAV_SCALE";
	internal const float ActionAssistNavScaleDefault = 1.0f;
	internal const float ActionAssistNavScaleMin = 0.65f;
	internal const float ActionAssistNavScaleMax = 1.60f;
	internal const string ActionAssistHandHoverPreview = "XINGSHU_ACTION_ASSIST_HAND_HOVER";
	internal const bool ActionAssistHandHoverPreviewDefault = true;
	internal const string ActionAssistMoveSpeedBadge = "XINGSHU_ACTION_ASSIST_SPEED_BADGE";
	internal const bool ActionAssistMoveSpeedBadgeDefault = true;
	internal const string ActionAssistHideUpgradeTip = "XINGSHU_ACTION_ASSIST_HIDE_UPGRADE_TIP";
	internal const bool ActionAssistHideUpgradeTipDefault = true;
	internal const string ActionAssistAutoSkipShop = "XINGSHU_ACTION_ASSIST_AUTO_SKIP_SHOP";
	internal const bool ActionAssistAutoSkipShopDefault = false;
	internal const string ActionAssistAutoSkipMonster = "XINGSHU_ACTION_ASSIST_AUTO_SKIP_MONSTER";
	internal const bool ActionAssistAutoSkipMonsterDefault = false;
	// Whether these two ask first when they would cost the player something.
	internal const string ActionAssistSkipAsksFirst = "XINGSHU_ACTION_ASSIST_SKIP_ASKS_FIRST";
	internal const bool ActionAssistSkipAsksFirstDefault = true;
	// They used to have a key each, and many had turned them on by accident. Whether they have been turned off once since.
	internal const string ActionAssistSkipAskedAgain = "XINGSHU_ACTION_ASSIST_SKIP_ASKED_AGAIN";
	// Leaving a shop in which nothing can be bought: cards, chips, candy, plants, in the order of ShopKind.
	internal static readonly string[] ActionAssistSkipPoor =
	{
		"XINGSHU_ACTION_ASSIST_SKIP_POOR_CARDS", "XINGSHU_ACTION_ASSIST_SKIP_POOR_CHIPS",
		"XINGSHU_ACTION_ASSIST_SKIP_POOR_CANDY", "XINGSHU_ACTION_ASSIST_SKIP_POOR_PLANTS"
	};
	internal const bool ActionAssistSkipPoorDefault = true;

	// Chip price (chip-price): what the next chip costs, below the chip shops of the board.
	internal const string ChipPriceEnabled = "XINGSHU_CHIP_PRICE_ENABLED";
	internal const bool ChipPriceEnabledDefault = true;
	internal const string ChipPriceScale = "XINGSHU_CHIP_PRICE_SCALE";
	internal const float ChipPriceScaleDefault = 1.0f;
	internal const float ChipPriceScaleMin = 0.70f;
	internal const float ChipPriceScaleMax = 1.60f;

	// Mutator aid (mutator-aid): what the mutators of the match do to the choice at hand.
	internal const string MutatorAidEnabled = "XINGSHU_MUTATOR_AID_ENABLED";
	internal const bool MutatorAidEnabledDefault = true;
	// 0: slips with a sentence. 1: numbers on what the game shows.
	internal const string MutatorAidStyle = "XINGSHU_MUTATOR_AID_STYLE";
	internal const int MutatorAidStyleDefault = 0;
	internal const string MutatorAidScale = "XINGSHU_MUTATOR_AID_SCALE";
	internal const float MutatorAidScaleDefault = 1.0f;
	internal const float MutatorAidScaleMin = 0.70f;
	internal const float MutatorAidScaleMax = 1.60f;
	// In the order of MutatorAid.
	internal static readonly string[] MutatorAidShow =
	{
		"XINGSHU_MUTATOR_AID_FEE", "XINGSHU_MUTATOR_AID_STEAL", "XINGSHU_MUTATOR_AID_SEASICK", "XINGSHU_MUTATOR_AID_WIND",
		"XINGSHU_MUTATOR_AID_COPY", "XINGSHU_MUTATOR_AID_VOTE", "XINGSHU_MUTATOR_AID_BOSS", "XINGSHU_MUTATOR_AID_RAIN",
		"XINGSHU_MUTATOR_AID_BARREL", "XINGSHU_MUTATOR_AID_GIFT", "XINGSHU_MUTATOR_AID_INTEREST", "XINGSHU_MUTATOR_AID_BATON",
		"XINGSHU_MUTATOR_AID_HOMEWORK"
	};
	internal const bool MutatorAidShowDefault = true;

	// 角色语音字幕独立模块（voice-subtitle：对局中显示角色语音中文字幕与可选日文对照）
	internal const string VoiceSubtitleEnabled = "XINGSHU_VOICE_SUBTITLE_ENABLED";
	internal const bool VoiceSubtitleEnabledDefault = true;
	internal const string VoiceSubtitleLook = "XINGSHU_VOICE_SUBTITLE_LOOK";
	internal const int VoiceSubtitleLookDefault = 1;
	internal const string VoiceSubtitleOpacity = "XINGSHU_VOICE_SUBTITLE_OPACITY";
	internal const float VoiceSubtitleOpacityDefault = 1.0f;
	internal const string VoiceSubtitleBilingual = "XINGSHU_VOICE_SUBTITLE_BILINGUAL";
	internal const bool VoiceSubtitleBilingualDefault = false;

	// 帧率解锁独立模块（fps-unlock：解除帧率上限与垂直同步，支持 90/120/144/240/不限 与 F10 切换）
	internal const string FpsUnlockTarget = "XINGSHU_FPS_UNLOCK_TARGET";
	internal const int FpsUnlockTargetDefault = 0;

	// 房间记录助手独立模块（room-record-helper：跨重启记忆、一键快捷建房模式/密码预设、缺人不补人机直接开局）
	internal const string RoomRecordEnabled = "XINGSHU_ROOM_RECORD_ENABLED";
	internal const bool RoomRecordEnabledDefault = true;
	internal const string RoomRecordRememberMode = "XINGSHU_ROOM_RECORD_REMEMBER_MODE";
	internal const bool RoomRecordRememberModeDefault = true;
	internal const string RoomRecordShowQuickBar = "XINGSHU_ROOM_RECORD_QUICK_BAR";
	internal const bool RoomRecordShowQuickBarDefault = true;
	internal const string RoomRecordNoBot = "XINGSHU_ROOM_RECORD_NO_BOT";
	internal const bool RoomRecordNoBotDefault = false;
	internal const string RoomRecordDifficultyStrategy = "XINGSHU_ROOM_RECORD_DIFF_STRATEGY";
	internal const int RoomRecordDifficultyStrategyDefault = 0; // 0=记忆上次, 1=自动最高难度, 2=关闭
	internal const string RoomRecordThinkTimeStrategy = "XINGSHU_ROOM_RECORD_THINK_STRATEGY";
	internal const int RoomRecordThinkTimeStrategyDefault = 0; // 0=记忆上次, 1=自动最长, 2=关闭
	internal const string RoomRecordSkipStoryStrategy = "XINGSHU_ROOM_RECORD_STORY_STRATEGY";
	internal const int RoomRecordSkipStoryStrategyDefault = 1; // 0=记忆上次, 1=自动跳过, 2=关闭
	internal const string RoomRecordPasswordStrategy = "XINGSHU_ROOM_RECORD_PWD_STRATEGY";
	internal const int RoomRecordPasswordStrategyDefault = 0; // 0=记忆上次, 1=固定密码, 2=不自动填
	internal const string RoomRecordFixedPassword = "XINGSHU_ROOM_RECORD_FIXED_PWD";
	internal const string RoomRecordFixedPasswordDefault = "";
	internal const string RoomRecordLastMode = "XINGSHU_ROOM_RECORD_LAST_MODE";
	internal const int RoomRecordLastModeDefault = 0;
	internal const string RoomRecordActivePreset = "XINGSHU_ROOM_RECORD_ACTIVE_PRESET";
	internal const int RoomRecordActivePresetDefault = 0;
	internal const string RoomRecordPresets = "XINGSHU_ROOM_RECORD_PRESETS_V1";
	internal const string RoomRecordModeMemory = "XINGSHU_ROOM_RECORD_MODE_MEM_V1";
	internal const string RoomRecordLastCreate = "XINGSHU_ROOM_RECORD_LAST_CREATE_V1";
	internal const string RoomRecordMatchDifficulty = "XINGSHU_ROOM_RECORD_MATCH_DIFF";
	internal const int RoomRecordMatchDifficultyDefault = -1;

	// 弹窗跳过加速独立模块（popup-skip-boost：冷启动一键跳过登录公告、自动点开始游戏与大厅联动推广弹窗）
	internal const string PopupSkipEnabled = "XINGSHU_POPUP_SKIP_ENABLED";
	internal const bool PopupSkipEnabledDefault = true;
	internal const string PopupSkipNotice = "XINGSHU_POPUP_SKIP_NOTICE";
	internal const bool PopupSkipNoticeDefault = true;
	internal const string PopupSkipAutoStart = "XINGSHU_POPUP_SKIP_AUTO_START";
	internal const bool PopupSkipAutoStartDefault = true;
	internal const string PopupSkipCollabPopups = "XINGSHU_POPUP_SKIP_COLLAB";
	internal const bool PopupSkipCollabPopupsDefault = true;
	internal const string PopupSkipPromoAndGift = "XINGSHU_POPUP_SKIP_PROMO_GIFT";
	internal const bool PopupSkipPromoAndGiftDefault = false;

	// 社区对局统计贡献（局末仅匿名上报官方回放编号，云端独立拉取回放头尾验真入库，零隐私/零令牌）
	internal const string TelemetryReplayUploadEnabled = "XINGSHU_TELEMETRY_REPLAY_UPLOAD_V1";
	internal const bool TelemetryReplayUploadEnabledDefault = true;

	// 局内查看个人主页独立模块（battle-profile：局内/选人一键打开官方个人主页，支持加好友/备注/拉黑/查战绩并拦截危险操作）
	internal const string BattleProfileEnabled = "XINGSHU_BATTLE_PROFILE_ENABLED";
	internal const bool BattleProfileEnabledDefault = true;
	internal const string BattleProfileDetailButton = "XINGSHU_BATTLE_PROFILE_DETAIL_BTN";
	internal const bool BattleProfileDetailButtonDefault = true;
	internal const string BattleProfileMenuButton = "XINGSHU_BATTLE_PROFILE_MENU_BTN";
	internal const bool BattleProfileMenuButtonDefault = true;
	internal const string BattleProfileHeroSelectButton = "XINGSHU_BATTLE_PROFILE_HERO_BTN";
	internal const bool BattleProfileHeroSelectButtonDefault = true;

	// 局内跳过动画独立模块（skip-animation：跳过战斗演出、大招/合体全屏视频、技能与横幅等待、极速掷骰走棋与镜头瞬切）
	internal const string SkipAnimationEnabled = "XINGSHU_SKIP_ANIM_ENABLED";
	internal const bool SkipAnimationEnabledDefault = true;
	internal const string SkipAnimationMode = "XINGSHU_SKIP_ANIM_MODE";
	internal const int SkipAnimationModeDefault = 0; // Fast
	// 逐项保留原版动画的名单，一项一位；没存过时按下面五个旧开关换算
	internal const string SkipAnimationKept = "XINGSHU_SKIP_ANIM_KEPT";
	internal const string SkipAnimationCardsPassBy = "XINGSHU_SKIP_ANIM_CARDS_PASS";
	internal const bool SkipAnimationCardsPassByDefault = false;
	// 旧的五个分组开关，只用来换算
	internal const string SkipAnimationBattleCutscene = "XINGSHU_SKIP_ANIM_BATTLE";
	internal const string SkipAnimationSkillPerform = "XINGSHU_SKIP_ANIM_SKILL";
	internal const string SkipAnimationDiceAndMove = "XINGSHU_SKIP_ANIM_DICE_MOVE";
	internal const string SkipAnimationCameraBlend = "XINGSHU_SKIP_ANIM_CAMERA";
	internal const string SkipAnimationBanners = "XINGSHU_SKIP_ANIM_BANNERS";
	internal const string SkipAnimationSpectateReplay = "XINGSHU_SKIP_ANIM_SPECTATE_REPLAY";
	internal const bool SkipAnimationSpectateReplayDefault = true;
	internal const string SkipAnimationPreserveOwnBattle = "XINGSHU_SKIP_ANIM_PRESERVE_OWN";
	internal const bool SkipAnimationPreserveOwnBattleDefault = false;
	internal const string SkipAnimationHotkey = "XINGSHU_SKIP_ANIM_HOTKEY";

	// 自定义手牌卡面独立模块（card-art-choice：按单张手牌/事件牌单独指定自定义图片、强制原版或跟随默认，支持裁剪适配与局内实时刷新）
	internal const string CardArtChoiceEnabled = "XINGSHU_CARD_ART_CHOICE_ENABLED";
	internal const bool CardArtChoiceEnabledDefault = true;
	internal const string CardArtChoices = "XINGSHU_CARD_ART_CHOICES_V1";
	internal const string CardArtChoicesDefault = "";
	internal const string CardArtCropMode = "XINGSHU_CARD_ART_CROP_MODE";
	internal const int CardArtCropModeDefault = 0; // 0=居中铺满裁剪, 1=完整显示留边

	// 自动置前独立模块（bring-to-front：游戏在后台、需要玩家操作时，请启动器把游戏窗口提到最前面；仅电脑端）
	internal const string AutoFrontEnabled = "XINGSHU_AUTO_FRONT_ENABLED";
	internal const bool AutoFrontEnabledDefault = true;
	internal const string AutoFrontMoments = "XINGSHU_AUTO_FRONT_MOMENTS"; // 每一位对应一种时刻，默认值见 AutoFrontPolicy.DefaultMoments

	// 任务面板独立模块（mission-panel：局内菜单和建房页里查看活动任务的进度）
	internal const string MissionPanelEnabled = "XINGSHU_MISSION_PANEL_ENABLED";
	internal const bool MissionPanelEnabledDefault = true;
	internal const string MissionPanelMenu = "XINGSHU_MISSION_PANEL_MENU";
	internal const bool MissionPanelMenuDefault = true;
	internal const string MissionPanelRoom = "XINGSHU_MISSION_PANEL_ROOM";
	internal const bool MissionPanelRoomDefault = true;

	// 角色专属模块（hero-tools）里的邦妮事件进度：合作模式里显示“隐匿调查”的阶段
	internal const string BonnieStagesEnabled = "XINGSHU_BONNIE_STAGES_ENABLED";
	internal const bool BonnieStagesEnabledDefault = true;
	internal const string BonnieStagesStyle = "XINGSHU_BONNIE_STAGES_STYLE";
	internal const string BonnieStagesSize = "XINGSHU_BONNIE_STAGES_SIZE";

	// 角色专属模块（hero-tools）里的艾玛发牌隐藏：选牌弹窗右下角小眼睛收起查看棋盘
	internal const string EmmaCardPeekEnabled = "XINGSHU_EMMA_CARD_PEEK_ENABLED";
	internal const bool EmmaCardPeekEnabledDefault = true;

	// 角色专属模块（hero-tools）里的希罗战斗中看进度：倒下会推进到哪里、接下来谁来
	internal const string HiroCourseEnabled = "XINGSHU_HIRO_COURSE_ENABLED";
	internal const bool HiroCourseEnabledDefault = true;
	internal const string HiroCourseStyle = "XINGSHU_HIRO_COURSE_STYLE";
	internal const string HiroCourseSize = "XINGSHU_HIRO_COURSE_SIZE";

	// 局内聊天独立模块（friend-chat：对局菜单里和这局的人、好友聊天）
	internal const string FriendChatEnabled = "XINGSHU_FRIEND_CHAT_ENABLED";
	internal const bool FriendChatEnabledDefault = true;
	internal const string FriendChatNotice = "XINGSHU_FRIEND_CHAT_NOTICE";
	internal const bool FriendChatNoticeDefault = true;
	internal const string FriendChatDiscreet = "XINGSHU_FRIEND_CHAT_DISCREET"; // 直播时不显示名字和内容
	internal const bool FriendChatDiscreetDefault = false;
	internal const string FriendChatTyping = "XINGSHU_FRIEND_CHAT_TYPING"; // 和本局装了星枢的玩家打字聊天
	internal const bool FriendChatTypingDefault = true;
	internal const string FriendChatOnlyTyped = "XINGSHU_FRIEND_CHAT_ONLY_TYPED"; // 本局页签里隐藏短语和表情
	internal const bool FriendChatOnlyTypedDefault = false;
}
