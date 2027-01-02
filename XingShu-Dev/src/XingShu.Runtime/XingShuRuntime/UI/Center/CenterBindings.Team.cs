using System;
using System.Collections.Generic;
using UnityEngine;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShu.Spectator;
using XingShu.Truth;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
private static readonly int[] TeamCloseAfter = { 0, 5, 8, 15 };

// What was on before the statuses and the chips were switched off together.
private static bool _teamBuffsWere = true, _teamChipsWere = true;

private static void BindTeam(CenterStore s)
{
    // ── hand-monitor ──
    s.Switch("hand-monitor/on", () => HandCardDisplayManager.IsEnabled, on =>
    {
        HandCardDisplayManager.IsEnabled = on;
        if (on && SpectatorStateStore.IsInSpectatorSession()) HandCardDisplayManager.RefreshAllWidgets();
    }, XingShuConfigKeys.HandCardEnabledDefault);
    s.Note("hand-monitor/login", TeamLoginNote);
    s.Press("hand-monitor/guide", HandsDoor.Open).LabelNow(() => HandsDoor.Label);
    s.Press("hand-monitor/sync", () => XingShuUICenter.OpenFullPage(1));
    s.Switch("hand-monitor/backs", () => HandCardRoster.Enabled, on => HandCardRoster.Enabled = on, true);
    s.Choice("hand-monitor/lines", () => HandCardRoster.OneLine ? 1 : 0, i => HandCardRoster.OneLine = i == 1,
        XingShuConfigKeys.HandRosterOneLineDefault ? 1 : 0);
    s.Choice("hand-monitor/close", () => Array.IndexOf(TeamCloseAfter, HandCardRoster.AutoCollapseSeconds),
        i => { if (i >= 0 && i < TeamCloseAfter.Length) HandCardRoster.AutoCollapseSeconds = TeamCloseAfter[i]; },
        Array.IndexOf(TeamCloseAfter, XingShuConfigKeys.HandRosterAutoCollapseSecondsDefault));
    // Opening it also closes the settings, or it would lie behind them.
    s.Press("hand-monitor/window", HandCardDock.Toggle)
        .LabelNow(() => HandCardDock.IsOpen ? "收起大窗口" : "打开大窗口")
        .ShownIf(() => !StreamPrivacyHands.Enabled);
    s.Switch("hand-monitor/watch", () => HandCardDisplayManager.SpectatorAutoOpen, on => HandCardDisplayManager.SpectatorAutoOpen = on,
        XingShuConfigKeys.HandCardSpectatorAutoOpenDefault);
    s.Switch("hand-monitor/open", () => HandCardRoster.AutoExpandOnEnter, on => HandCardRoster.AutoExpandOnEnter = on,
        XingShuConfigKeys.HandRosterAutoExpandOnEnterDefault);
    s.Switch("hand-monitor/stack", () => HandCardRoster.MergeSameCards, on => HandCardRoster.MergeSameCards = on,
        XingShuConfigKeys.HandRosterMergeSameCardsDefault);
    s.Switch("hand-monitor/names", () => HandCardRoster.ShowNames, on => HandCardRoster.ShowNames = on,
        XingShuConfigKeys.HandRosterShowNamesDefault);
    s.Percent("hand-monitor/window-size", () => HandCardDock.Scale, v => HandCardDock.Scale = v, HandCardDock.DefaultScale);
    s.Place("hand-monitor/backs", TeamPanelPlace("卡背和手牌张数", PanelPlace.Hand));
    s.Place("hand-monitor/tray", TeamPanelPlace("展开的牌面（跟着卡背移动）", PanelPlace.Tray));

    // ── player-combat-hud ──
    s.Switch("player-combat-hud/on", () => PlayerCombatStatusHud.IsEnabled, PlayerCombatStatusHud.SetEnabled,
        XingShuConfigKeys.PlayerCombatHudEnabledDefault);
    s.Many("player-combat-hud/where",
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowHead, PlayerCombatStatusHud.SetShowHead, XingShuConfigKeys.PlayerCombatHudShowHeadDefault),
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowAvatar, PlayerCombatStatusHud.SetShowAvatar, XingShuConfigKeys.PlayerCombatHudShowAvatarDefault));
    s.Many("player-combat-hud/show",
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowAtkDef, PlayerCombatStatusHud.SetShowAtkDef, XingShuConfigKeys.PlayerCombatHudShowAtkDefDefault),
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowCd, PlayerCombatStatusHud.SetShowCd, XingShuConfigKeys.PlayerCombatHudShowCdDefault),
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowMove, PlayerCombatStatusHud.SetShowMove, XingShuConfigKeys.PlayerCombatHudShowMoveDefault));
    s.Many("player-combat-hud/head",
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowHp, PlayerCombatStatusHud.SetShowHp, XingShuConfigKeys.PlayerCombatHudShowHpDefault),
        CenterStore.SwitchOf(() => PlayerCombatStatusHud.ShowFigure, PlayerCombatStatusHud.SetShowFigure, XingShuConfigKeys.PlayerCombatHudShowFigureDefault));
    s.Percent("player-combat-hud/size", () => PlayerCombatStatusHud.Scale, v => PlayerCombatStatusHud.SetScale(Mathf.Round(v * 20f) / 20f),
        XingShuConfigKeys.PlayerCombatHudScaleDefault);
    s.Slide("player-combat-hud/height", () => PlayerCombatStatusHud.HeadOffsetY, v => PlayerCombatStatusHud.SetHeadOffsetY(Mathf.Round(v)),
        XingShuConfigKeys.PlayerCombatHudHeadOffsetYDefault);
    s.Switch("player-combat-hud/delta", () => PlayerCombatStatusHud.ShowStripDelta, PlayerCombatStatusHud.SetShowStripDelta,
        XingShuConfigKeys.PlayerCombatHudShowStripDeltaDefault);
    s.Switch("player-combat-hud/font", () => PlayerCombatStatusHud.RestyleNames, PlayerCombatStatusHud.SetRestyleNames,
        XingShuConfigKeys.PlayerPanelNamesDefault);
    s.Place("player-combat-hud/strip", TeamPanelPlace("左侧头像下面的信息条", PanelPlace.Strip));

    // ── player-star-buffs ──
    s.Switch("player-star-buffs/on", () => PlayerStarBuffHud.IsEnabled || PlayerKeyChips.Enabled, TeamSetBuffsAndChips,
        XingShuConfigKeys.PlayerStarBuffsEnabledDefault || XingShuConfigKeys.PlayerKeyChipsEnabledDefault);
    s.Switch("player-star-buffs/buffs", () => PlayerStarBuffHud.IsEnabled, PlayerStarBuffHud.SetEnabled,
        XingShuConfigKeys.PlayerStarBuffsEnabledDefault);
    s.Switch("player-star-buffs/chips", () => PlayerKeyChips.Enabled, PlayerKeyChips.SetEnabled,
        XingShuConfigKeys.PlayerKeyChipsEnabledDefault);
    s.Press("player-star-buffs/pick-chips", () => XingShuUICenter.OpenFullPage(17))
        .SaysNow(() => "重点筹码（已选 " + PlayerKeyChips.Count + " 个）");
    s.Many("player-star-buffs/kinds",
        TeamBuffKind(StarBuffCategory.Move, XingShuConfigKeys.PlayerStarBuffsCatMoveDefault),
        TeamBuffKind(StarBuffCategory.Hero, XingShuConfigKeys.PlayerStarBuffsCatHeroDefault),
        TeamBuffKind(StarBuffCategory.Combat, XingShuConfigKeys.PlayerStarBuffsCatCombatDefault),
        TeamBuffKind(StarBuffCategory.Debuff, XingShuConfigKeys.PlayerStarBuffsCatDebuffDefault),
        TeamBuffKind(StarBuffCategory.Event, XingShuConfigKeys.PlayerStarBuffsCatEventDefault),
        TeamBuffKind(StarBuffCategory.Other, XingShuConfigKeys.PlayerStarBuffsCatOtherDefault));
    s.Slide("player-star-buffs/most", () => PlayerStarBuffHud.MaxIcons, v => PlayerStarBuffHud.SetMaxIcons(Mathf.RoundToInt(v)),
        XingShuConfigKeys.PlayerStarBuffsMaxIconsDefault);
    s.Press("player-star-buffs/pick-buffs", () => XingShuUICenter.OpenFullPage(17))
        .SaysNow(() =>
        {
            int own = PlayerStarBuffHud.OverrideCount;
            return own > 0 ? "单独决定某一个状态（已设 " + own + " 个）" : null;
        });
    s.Place("player-star-buffs/buffs", TeamPanelPlace("状态图标", PanelPlace.Buffs));
    s.Place("player-star-buffs/chips", TeamPanelPlace("重点筹码", PanelPlace.Chips));

    // ── hero-tools ──
    CenterPictures.BonnieStyle = () => (int)BonnieStagesRuntime.Style;
    s.Switch("hero-tools/bonnie", () => BonnieStagesRuntime.IsEnabled, on => BonnieStagesRuntime.IsEnabled = on, XingShuConfigKeys.BonnieStagesEnabledDefault);
    s.Choice("hero-tools/bonnie-style", () => (int)BonnieStagesRuntime.Style, i => BonnieStagesRuntime.Style = (BonnieStyle)i, 0);
    s.Percent("hero-tools/bonnie-size", () => BonnieStagesRuntime.Size, v => BonnieStagesRuntime.Size = v, 1f);
    s.Switch("hero-tools/emma", () => EmmaCardPeekRuntime.IsEnabled, on => EmmaCardPeekRuntime.IsEnabled = on, XingShuConfigKeys.EmmaCardPeekEnabledDefault);
    s.Switch("hero-tools/hiro", () => HiroCourseRuntime.IsEnabled, on => HiroCourseRuntime.IsEnabled = on, XingShuConfigKeys.HiroCourseEnabledDefault);
    CenterPictures.HiroStyle = () => (int)HiroCourseRuntime.Style;
    s.Choice("hero-tools/hiro-style", () => (int)HiroCourseRuntime.Style, i => HiroCourseRuntime.Style = (CourseStyle)i, 0);
    s.Percent("hero-tools/hiro-size", () => HiroCourseRuntime.Size, v => HiroCourseRuntime.Size = v, 1f);

    // ── battle-stats ──
    s.Switch("battle-stats/on",
        () => XingShuConfigService.GetBool(XingShuConfigKeys.MatchObserveEnabled, XingShuConfigKeys.MatchObserveEnabledDefault),
        TeamObserveMatch, XingShuConfigKeys.MatchObserveEnabledDefault);
    s.Choice("battle-stats/look", () => (int)StatsBoardSettings.Style, i => StatsBoardSettings.Style = (StatsBoardStyle)i, (int)StatsBoardStyle.Podium);
    s.Switch("battle-stats/board", () => BattleStatsOverlay.AutoShowPreference, on => BattleStatsOverlay.AutoShowPreference = on,
        XingShuConfigKeys.StatsWidgetAutoShowDefault);
    s.Switch("battle-stats/report", () => StatsBoardSettings.Report, on => StatsBoardSettings.Report = on, true);
    s.Percent("battle-stats/solid", () => StatsBoardSettings.Alpha, v => StatsBoardSettings.Alpha = v, 1f);
    var cells = new CenterBinding[StatsWidgetMetricCatalog.Count];
    for (int i = 0; i < cells.Length; i++) cells[i] = TeamMetric(i);
    s.Many("battle-stats/cells", cells);
    s.Switch("battle-stats/fight", () => StatsBoardSettings.KeepDuringFight, on => StatsBoardSettings.KeepDuringFight = on,
        XingShuConfigKeys.StatsBoardKeepDuringFightDefault);
    s.Press("battle-stats/table", () => XingShuUICenter.OpenFullPage(7));
    // Size and position belong to the style that is on.
    s.Place("battle-stats/board", new CenterPlace
    {
        Name = "统计牌",
        Scale = () => StatsBoardSettings.Size, SetScale = v => StatsBoardSettings.Size = Mathf.Round(v * 20f) / 20f,
        LeastScale = StatsBoardSettings.LeastSize, MostScale = StatsBoardSettings.MostSize,
        // As far as it can be dragged. The board itself stays inside the picture.
        X = () => StatsBoardSettings.X, SetX = v => StatsBoardSettings.SetX(Mathf.Round(v)), LeastX = -StatsBoardSettings.Far, MostX = StatsBoardSettings.Far,
        Y = () => StatsBoardSettings.Y, SetY = v => StatsBoardSettings.SetY(Mathf.Round(v)), LeastY = -StatsBoardSettings.Far, MostY = StatsBoardSettings.Far,
        StepX = 4f, StepY = 4f,
        Locked = () => StatsBoardSettings.Locked, SetLocked = on => StatsBoardSettings.Locked = on,
        Reset = StatsBoardSettings.BringHome,
        // The ribbons of the player panel have neither a size nor a place.
        There = () => StatsBoardSettings.Style != StatsBoardStyle.Drawer
    });

    // ── battle-profile ──
    s.Switch("battle-profile/on", () => BattleProfileRuntime.IsEnabled, v => BattleProfileRuntime.IsEnabled = v,
        XingShuConfigKeys.BattleProfileEnabledDefault);
    s.Switch("battle-profile/detail", () => BattleProfileRuntime.ShowInDetailWindow, v => BattleProfileRuntime.ShowInDetailWindow = v,
        XingShuConfigKeys.BattleProfileDetailButtonDefault);
    s.Switch("battle-profile/left", () => BattleProfileRuntime.ShowInMenu, v => BattleProfileRuntime.ShowInMenu = v,
        XingShuConfigKeys.BattleProfileMenuButtonDefault);
    s.Switch("battle-profile/hero", () => BattleProfileRuntime.ShowInHeroSelect, v => BattleProfileRuntime.ShowInHeroSelect = v,
        XingShuConfigKeys.BattleProfileHeroSelectButtonDefault);
}

// A part of the player panel on the left. Already stored with X to the right and Y downwards.
private static CenterPlace TeamPanelPlace(string name, PanelPlace place) => new CenterPlace
{
    Name = name,
    Scale = () => place.Scale, SetScale = v => place.SetScale(Mathf.Round(v * 20f) / 20f),
    LeastScale = PanelPlace.LeastScale, MostScale = place.MostScale,
    X = () => place.X, SetX = v => place.SetX(Mathf.Round(v)), LeastX = PanelPlace.LeastX, MostX = PanelPlace.MostX,
    Y = () => place.Y, SetY = v => place.SetY(Mathf.Round(v)), LeastY = PanelPlace.LeastY, MostY = PanelPlace.MostY,
    StepX = 4f, StepY = 4f,
    Locked = () => place.Locked, SetLocked = place.SetLocked, Reset = place.Reset
};

private static CenterBinding TeamBuffKind(StarBuffCategory kind, bool normal) =>
    CenterStore.SwitchOf(() => PlayerStarBuffHud.GetCategoryEnabled(kind), on => PlayerStarBuffHud.SetCategoryEnabled(kind, on), normal);

// Both have only a switch of their own. Together they come back the way they were.
private static void TeamSetBuffsAndChips(bool on)
{
    bool buffs = PlayerStarBuffHud.IsEnabled, chips = PlayerKeyChips.Enabled;
    if (!on)
    {
        if (!buffs && !chips) return;
        _teamBuffsWere = buffs;
        _teamChipsWere = chips;
        if (buffs) PlayerStarBuffHud.SetEnabled(false);
        if (chips) PlayerKeyChips.SetEnabled(false);
        return;
    }
    if (buffs || chips) return;
    if (_teamBuffsWere) PlayerStarBuffHud.SetEnabled(true);
    if (_teamChipsWere) PlayerKeyChips.SetEnabled(true);
}

// Switching it off also forgets what has been counted in this match.
private static void TeamObserveMatch(bool on)
{
    if (BattleStatsOverlay.Instance != null) BattleStatsOverlay.IsObserving = on;
    else
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MatchObserveEnabled, on);
        XingShuConfigService.Save();
    }
}

private static CenterBinding TeamMetric(int index) => CenterStore.SwitchOf(
    () => StatsWidgetMetricCatalog.IsEnabled(XingShuStatsMetricsPanel.ReadMask(), index),
    on => TeamSetMetric(index, on),
    StatsWidgetMetricCatalog.IsEnabled(StatsWidgetMetricCatalog.DefaultMask, index));

// The last one that is left stays on.
private static void TeamSetMetric(int index, bool on)
{
    int before = XingShuStatsMetricsPanel.ReadMask(), after = StatsWidgetMetricCatalog.SetEnabled(before, index, on);
    if (after == before) return;
    XingShuConfigService.SetInt(XingShuConfigKeys.StatsWidgetMetrics, StatsWidgetMetricCatalog.NormalizeMask(after));
    XingShuConfigService.Save();
    BattleStatsOverlay.RefreshWidgetPreferences();
}

// Null as long as the player has nothing to do for the hands of the others.
private static string TeamLoginNote()
{
    // Hands that the launcher passes on from an account of their own do not need the cloud.
    if (HandTruthSource.CurrentMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR) return null;
    CloudHandDiagnosticState state = HandTruthSource.GetHandsHelpState();
    return HandsHelp.For(state, MobileCloudPollPolicy.OnPhone).HasTag
        ? MobileCloudPollPolicy.DescribeStatusForUi(state, false, cloud: HandTruthSource.CloudState) + "。" : null;
}
}
