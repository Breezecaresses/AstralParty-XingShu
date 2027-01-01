using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
    // The multiplier of every option of "thinking-time/times".
    private static readonly float[] ThinkingScales = { 2f, 3f, 5f, 10f, 20f };

    private static void BindWalk(CenterStore s)
    {
        // action-assist
        s.Switch("action-assist/on", () => ActionAssistRuntime.IsEnabled, ActionAssistRuntime.SetEnabled,
            XingShuConfigKeys.ActionAssistEnabledDefault);
        s.Switch("action-assist/list", () => ActionAssistRuntime.NavBarEnabled, ActionAssistRuntime.SetNavBarEnabled,
            XingShuConfigKeys.ActionAssistNavBarEnabledDefault);
        s.Switch("action-assist/fork", () => ActionAssistRuntime.AutoGoEnabled, ActionAssistRuntime.SetAutoGoEnabled,
            XingShuConfigKeys.ActionAssistAutoGoDefault);
        s.Switch("action-assist/hover", () => ActionAssistRuntime.HandHoverPreviewEnabled, ActionAssistRuntime.SetHandHoverPreviewEnabled,
            XingShuConfigKeys.ActionAssistHandHoverPreviewDefault);
        s.Many("action-assist/show",
            CenterStore.SwitchOf(() => ActionAssistRuntime.ShowIcons, ActionAssistRuntime.SetShowIcons,
                XingShuConfigKeys.ActionAssistShowIconsDefault),
            CenterStore.SwitchOf(() => ActionAssistRuntime.ShowBoardPath, ActionAssistRuntime.SetShowBoardPath,
                XingShuConfigKeys.ActionAssistShowBoardPathDefault),
            CenterStore.SwitchOf(() => ActionAssistRuntime.ShowSummaryBar, ActionAssistRuntime.SetShowSummaryBar,
                XingShuConfigKeys.ActionAssistShowSummaryBarDefault),
            CenterStore.SwitchOf(() => ActionAssistRuntime.ShowBranchFilter, ActionAssistRuntime.SetShowBranchFilter,
                XingShuConfigKeys.ActionAssistShowBranchFilterDefault));
        s.Switch("action-assist/camera", () => ActionAssistRuntime.CameraPreviewEnabled, ActionAssistRuntime.SetCameraPreviewEnabled,
            XingShuConfigKeys.ActionAssistCameraPreviewDefault);
        s.Switch("action-assist/speed", () => ActionAssistRuntime.MoveSpeedBadgeEnabled, ActionAssistRuntime.SetMoveSpeedBadgeEnabled,
            XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault);
        s.Switch("action-assist/star", () => ActionAssistRuntime.HideUpgradeTipEnabled, ActionAssistRuntime.SetHideUpgradeTipEnabled,
            XingShuConfigKeys.ActionAssistHideUpgradeTipDefault);
        // Always in the middle: it can only go up and down.
        s.Place("action-assist/list", new CenterPlace
        {
            Name = "目的地列表",
            Scale = () => ActionAssistRuntime.NavScale,
            SetScale = v => ActionAssistRuntime.SetNavScale(WalkTwentieth(v)),
            LeastScale = XingShuConfigKeys.ActionAssistNavScaleMin,
            MostScale = XingShuConfigKeys.ActionAssistNavScaleMax,
            Y = () => ActionAssistRuntime.NavOffsetY,
            SetY = v => ActionAssistRuntime.SetNavOffsetY(Mathf.Round(v / 4f) * 4f),
            LeastY = XingShuConfigKeys.ActionAssistNavOffsetYMin,
            MostY = XingShuConfigKeys.ActionAssistNavOffsetYMax,
            StepY = 4f,
            // ActionAssistRuntime.ResetDefaults would also reset every switch, those of the automatic skipping included.
            Reset = () =>
            {
                ActionAssistRuntime.SetNavScale(XingShuConfigKeys.ActionAssistNavScaleDefault);
                ActionAssistRuntime.SetNavOffsetY(XingShuConfigKeys.ActionAssistNavOffsetYDefault);
            }
        });
        // They follow the numbers of the dice, so there is only a size.
        s.Place("action-assist/icons", new CenterPlace
        {
            Name = "落点图标",
            Scale = () => ActionAssistRuntime.IconScale,
            SetScale = v => ActionAssistRuntime.SetIconScale(WalkTwentieth(v)),
            LeastScale = XingShuConfigKeys.ActionAssistIconScaleMin,
            MostScale = XingShuConfigKeys.ActionAssistIconScaleMax,
            Reset = () => ActionAssistRuntime.SetIconScale(XingShuConfigKeys.ActionAssistIconScaleDefault)
        });

        // thinking-time
        s.Switch("thinking-time/on", () => ThinkingTime.IsOn, ThinkingTime.SetOn, true);
        s.Choice("thinking-time/times", () => ThinkingOption(ThinkingTime.ChosenScale),
            option =>
            {
                if (option >= 0 && option < ThinkingScales.Length) ThinkingTime.SetChosenScale(ThinkingScales[option]);
            },
            ThinkingOption(XingShuConfigKeys.ThinkingTimeScaleDefault)).SaysNow(ThinkingName);
        // The old page had multipliers that are not among the options.
        s.Also("thinking-time", () =>
        {
            float was = ThinkingTime.ChosenScale;
            if (ThinkingOption(was) >= 0) return null;
            ThinkingTime.SetChosenScale(XingShuConfigKeys.ThinkingTimeScaleDefault);
            return () => ThinkingTime.SetChosenScale(was);
        });
        s.Switch("thinking-time/cap", () => ThinkingTime.ServerCapEnabled, v => ThinkingTime.ServerCapEnabled = v,
            XingShuConfigKeys.ThinkingTimeServerCapEnabledDefault);

        // hand-organizer
        s.Switch("hand-organizer/on", () => HandCardOrganizerRuntime.IsEnabled, HandCardOrganizerRuntime.SetEnabled,
            XingShuConfigKeys.HandOrganizerEnabledDefault);
        s.Choice("hand-organizer/look", () => (int)HandCardOrganizerRuntime.PanelStyle,
            option =>
            {
                if (option >= (int)HandPanelStyle.Tabs && option <= (int)HandPanelStyle.Badges)
                    HandCardOrganizerRuntime.SetPanelStyle((HandPanelStyle)option);
            },
            XingShuConfigKeys.HandOrganizerPanelStyleDefault);
        s.Switch("hand-organizer/stack", () => HandCardOrganizerRuntime.Merge, HandCardOrganizerRuntime.SetMerge,
            XingShuConfigKeys.HandOrganizerDefaultMergeDefault);
        s.Switch("hand-organizer/sort", () => HandCardOrganizerRuntime.Sort == HandCardSortMode.Category,
            v => HandCardOrganizerRuntime.SetSort(v ? HandCardSortMode.Category : HandCardSortMode.Original),
            HandCardOrganizerPolicy.ReadSort(XingShuConfigKeys.HandOrganizerDefaultSortDefault) == HandCardSortMode.Category);
        s.Switch("hand-organizer/hide", () => !HandCardOrganizerRuntime.ShowPanel, v => HandCardOrganizerRuntime.SetShowPanel(!v),
            !XingShuConfigKeys.HandOrganizerShowPanelDefault);
        s.Place("hand-organizer/panel", new CenterPlace
        {
            Name = "手牌面板",
            Scale = () => HandCardOrganizerRuntime.PanelSize,
            SetScale = HandCardOrganizerRuntime.SetPanelSize,
            LeastScale = XingShuConfigKeys.HandOrganizerPanelSizeMin,
            MostScale = XingShuConfigKeys.HandOrganizerPanelSizeMax,
            X = () => HandCardOrganizerRuntime.PanelSide,
            SetX = v => HandCardOrganizerRuntime.SetPanelPlace(v, HandCardOrganizerRuntime.PanelLift),
            LeastX = -XingShuConfigKeys.HandOrganizerPanelSideMax,
            MostX = XingShuConfigKeys.HandOrganizerPanelSideMax,
            // Stored as how far it has been lifted. A subtraction, because the negative of 0 would be written as -0.
            Y = () => 0f - HandCardOrganizerRuntime.PanelLift,
            SetY = v => HandCardOrganizerRuntime.SetPanelPlace(HandCardOrganizerRuntime.PanelSide, 0f - v),
            LeastY = -XingShuConfigKeys.HandOrganizerPanelLiftMax,
            MostY = 0f,
            StepX = 4f,
            StepY = 4f,
            Locked = () => HandCardOrganizerRuntime.PanelLocked,
            SetLocked = HandCardOrganizerRuntime.SetPanelLocked,
            Reset = () =>
            {
                HandCardOrganizerRuntime.SetPanelPlace(0f, 0f);
                HandCardOrganizerRuntime.SetPanelSize(XingShuConfigKeys.HandOrganizerPanelSizeDefault);
            }
        });

        // landing-threat-count
        s.Switch("landing-threat-count/on", () => LandingThreatRuntime.IsEnabled, LandingThreatRuntime.SetEnabled,
            XingShuConfigKeys.LandingThreatEnabledDefault);
        s.Switch("landing-threat-count/team", () => !LandingThreatRuntime.OnlySelf, v => LandingThreatRuntime.SetOnlySelf(!v),
            !XingShuConfigKeys.LandingThreatOnlySelfDefault);
        s.Percent("landing-threat-count/size", () => LandingThreatRuntime.BadgeScale, LandingThreatRuntime.SetBadgeScale,
            XingShuConfigKeys.LandingThreatScaleDefault);
        s.Switch("landing-threat-count/which", () => LandingThreatRuntime.ShowHoverDetail, LandingThreatRuntime.SetShowHoverDetail,
            XingShuConfigKeys.LandingThreatShowHoverDetailDefault);
        s.Switch("landing-threat-count/dice", () => LandingThreatRuntime.ShowOnRemoteDice, LandingThreatRuntime.SetShowOnRemoteDice,
            XingShuConfigKeys.LandingThreatShowOnRemoteDiceDefault);

        // monster-fork-arrows
        s.Switch("monster-fork-arrows/on", () => MonsterForkArrowRuntime.IsEnabled, MonsterForkArrowRuntime.SetEnabled,
            XingShuConfigKeys.MonsterForkArrowsEnabledDefault);
        s.Switch("monster-fork-arrows/rank", () => MonsterForkArrowRuntime.ShowRankNumber, MonsterForkArrowRuntime.SetShowRankNumber,
            XingShuConfigKeys.MonsterForkArrowsShowRankNumberDefault);
        s.Percent("monster-fork-arrows/size", () => MonsterForkArrowRuntime.ArrowScale, MonsterForkArrowRuntime.SetArrowScale,
            XingShuConfigKeys.MonsterForkArrowsScaleDefault);
        // Not rounded to the steps of the slider: the standard of 92 is between two of them.
        s.Percent("monster-fork-arrows/solid", () => MonsterForkArrowRuntime.ArrowAlpha, MonsterForkArrowRuntime.SetArrowAlpha,
            XingShuConfigKeys.MonsterForkArrowsAlphaDefault);
        s.Switch("monster-fork-arrows/pvp", () => !MonsterForkArrowRuntime.PveOnly, v => MonsterForkArrowRuntime.SetPveOnly(!v),
            !XingShuConfigKeys.MonsterForkArrowsPveOnlyDefault);

        // monster-route
        s.Switch("monster-route/on", () => (RouteParts() & RouteSeen) != 0, SetRoute, true);
        s.Many("monster-route/show",
            CenterStore.SwitchOf(() => MonsterTargetRuntime.IsEnabled, MonsterTargetRuntime.SetEnabled,
                XingShuConfigKeys.MonsterTargetEnabledDefault),
            CenterStore.SwitchOf(() => MonsterTargetRuntime.RollMoveEnabled, MonsterTargetRuntime.SetRollMoveEnabled,
                XingShuConfigKeys.MonsterActionRollMoveEnabledDefault),
            CenterStore.SwitchOf(() => MonsterTargetRuntime.PathMarkersEnabled, MonsterTargetRuntime.SetPathMarkersEnabled,
                XingShuConfigKeys.MonsterActionPathMarkersEnabledDefault),
            CenterStore.SwitchOf(() => MonsterTargetRuntime.ArrowBoostEnabled, MonsterTargetRuntime.SetArrowBoostEnabled,
                XingShuConfigKeys.MonsterArrowBoostEnabledDefault),
            CenterStore.SwitchOf(() => MonsterTargetRuntime.WaysEnabled, MonsterTargetRuntime.SetWaysEnabled,
                XingShuConfigKeys.MonsterWaysEnabledDefault));

        // Which parts come back when it is switched on again.
        s.Also("monster-route", () =>
        {
            int parts = XingShuConfigService.GetInt(XingShuConfigKeys.MonsterRouteParts, XingShuConfigKeys.MonsterRoutePartsDefault);
            if (parts == XingShuConfigKeys.MonsterRoutePartsDefault) return null;
            KeepRouteParts(XingShuConfigKeys.MonsterRoutePartsDefault);
            return () => KeepRouteParts(parts);
        });

        // monster-status
        s.Switch("monster-status/on", () => MonsterCooldownRuntime.IsEnabled, MonsterCooldownRuntime.SetEnabled,
            XingShuConfigKeys.MonsterCooldownEnabledDefault);
        s.Many("monster-status/show",
            CenterStore.SwitchOf(() => MonsterCooldownRuntime.ShowHead, MonsterCooldownRuntime.SetShowHead,
                XingShuConfigKeys.MonsterStatusShowHeadDefault),
            CenterStore.SwitchOf(() => MonsterCooldownRuntime.ShowCooldown, MonsterCooldownRuntime.SetShowCooldown,
                XingShuConfigKeys.MonsterStatusShowCooldownDefault),
            CenterStore.SwitchOf(() => MonsterCooldownRuntime.ShowCounter, MonsterCooldownRuntime.SetShowCounter,
                XingShuConfigKeys.MonsterStatusShowCounterDefault),
            CenterStore.SwitchOf(() => MonsterCooldownRuntime.ShowReward, MonsterCooldownRuntime.SetShowReward,
                XingShuConfigKeys.MonsterStatusShowRewardDefault));
        s.Percent("monster-status/size", () => MonsterCooldownRuntime.Scale, MonsterCooldownRuntime.SetScale,
            MonsterCooldownRuntime.DefaultScale);
        s.Many("monster-status/order",
            CenterStore.SwitchOf(() => MonsterOrderRuntime.LinesUp, MonsterOrderRuntime.SetLinesUp, XingShuConfigKeys.MonsterOrderLinesDefault),
            CenterStore.SwitchOf(() => MonsterOrderRuntime.ShowsTurns, MonsterOrderRuntime.SetShowsTurns, XingShuConfigKeys.MonsterOrderTurnsDefault));
        s.Percent("monster-status/turns", () => MonsterOrderRuntime.Scale, MonsterOrderRuntime.SetScale, XingShuConfigKeys.MonsterOrderScaleDefault);

        // chip-price
        s.Switch("chip-price/on", () => ChipPriceRuntime.IsEnabled, ChipPriceRuntime.SetEnabled, XingShuConfigKeys.ChipPriceEnabledDefault);
        s.Percent("chip-price/size", () => ChipPriceRuntime.Scale, ChipPriceRuntime.SetScale, XingShuConfigKeys.ChipPriceScaleDefault);

        // mutator-aid
        s.Switch("mutator-aid/on", () => MutatorAidRuntime.IsEnabled, MutatorAidRuntime.SetEnabled, XingShuConfigKeys.MutatorAidEnabledDefault);
        s.Choice("mutator-aid/style", () => MutatorAidRuntime.Style, MutatorAidRuntime.SetStyle, XingShuConfigKeys.MutatorAidStyleDefault);
        var aids = new CenterBinding[MutatorAidPolicy.Count];
        for (int i = 0; i < aids.Length; i++)
        {
            var aid = (MutatorAid)i;
            aids[i] = CenterStore.SwitchOf(() => MutatorAidRuntime.Shows(aid), on => MutatorAidRuntime.SetShows(aid, on), XingShuConfigKeys.MutatorAidShowDefault);
        }
        s.Many("mutator-aid/show", aids);
        s.Percent("mutator-aid/size", () => MutatorAidRuntime.Scale, MutatorAidRuntime.SetScale, XingShuConfigKeys.MutatorAidScaleDefault);

        // event-spawn-preview
        s.Switch("event-spawn-preview/on", () => EventMonsterSpawnRuntime.IsEnabled, EventMonsterSpawnRuntime.SetEnabled,
            XingShuConfigKeys.EventSpawnPreviewEnabledDefault);
        s.Switch("event-spawn-preview/bar", () => EventMonsterSpawnRuntime.ShowBar, EventMonsterSpawnRuntime.SetShowBar,
            XingShuConfigKeys.EventSpawnShowToggleDefault || XingShuConfigKeys.EventSpawnShowBannerDefault);
        s.Percent("event-spawn-preview/size", () => EventMonsterSpawnRuntime.Look.Scale,
            v =>
            {
                SpawnLook look = EventMonsterSpawnRuntime.Look;
                look.Scale = v;
                EventMonsterSpawnRuntime.SetLook(look);
            },
            XingShuConfigKeys.EventSpawnUiScaleDefault);
        s.Percent("event-spawn-preview/figure", () => EventMonsterSpawnRuntime.Look.Figure,
            v =>
            {
                SpawnLook look = EventMonsterSpawnRuntime.Look;
                look.Figure = v;
                EventMonsterSpawnRuntime.SetLook(look);
            },
            XingShuConfigKeys.EventSpawnFigureSolidDefault);
        s.Percent("event-spawn-preview/tag", () => EventMonsterSpawnRuntime.Look.Tag,
            v =>
            {
                SpawnLook look = EventMonsterSpawnRuntime.Look;
                look.Tag = v;
                EventMonsterSpawnRuntime.SetLook(look);
            },
            XingShuConfigKeys.EventSpawnTagSolidDefault);
        s.Press("event-spawn-preview/forget", EventMonsterSpawnRuntime.ClearLearnedMemory).SaysNow(() =>
            (XingShuMobileUIHelper.IsMobile ? "这台手机" : "这台电脑") + "记下的刷怪位置（" + EventMonsterSpawnRuntime.LearnedEventCount + " 组）");
        // Stored from 0 to 1 of the room there is, or as "never moved".
        s.Place("event-spawn-preview/bar", new CenterPlace
        {
            Name = "顶部汇总",
            X = () => EventMonsterSpawnRuntime.BarPlace.x,
            SetX = v => EventMonsterSpawnRuntime.SetBarPlace(new Vector2(Mathf.Clamp01(v), EventMonsterSpawnRuntime.BarPlace.y)),
            LeastX = 0f,
            MostX = 1f,
            Y = () => EventMonsterSpawnRuntime.BarPlace.y,
            SetY = v => EventMonsterSpawnRuntime.SetBarPlace(new Vector2(EventMonsterSpawnRuntime.BarPlace.x, Mathf.Clamp01(v))),
            LeastY = 0f,
            MostY = 1f,
            StepX = .005f,
            StepY = .005f,
            Locked = () => EventMonsterSpawnRuntime.UiLocked,
            SetLocked = EventMonsterSpawnRuntime.SetUiLocked,
            // EventMonsterSpawnRuntime.ResetUiLayout would also reset the sizes and how solid the marks are.
            Reset = () => EventMonsterSpawnRuntime.SetBarPlace(null),
            // Not moved is not the same as being where it is now.
            Keep = () =>
            {
                Vector2? was = EventMonsterSpawnRuntime.KeptBarPlace;
                bool locked = EventMonsterSpawnRuntime.UiLocked;
                return () =>
                {
                    EventMonsterSpawnRuntime.SetBarPlace(was);
                    EventMonsterSpawnRuntime.SetUiLocked(locked);
                };
            }
        });
    }

    private static void KeepRouteParts(int parts)
    {
        XingShuConfigService.SetInt(XingShuConfigKeys.MonsterRouteParts, parts);
        XingShuConfigService.Save();
    }

    private static float WalkTwentieth(float value) => Mathf.Round(value * 20f) / 20f;

    // -1 for a multiplier that is not among the options. The old page had every whole number from 1 to 20.
    private static int ThinkingOption(float scale)
    {
        for (int i = 0; i < ThinkingScales.Length; i++)
            if (Mathf.Abs(ThinkingScales[i] - scale) < .05f) return i;
        return -1;
    }

    private static string ThinkingName()
    {
        float scale = ThinkingTime.ChosenScale;
        return scale > ThinkingTime.MinScale && ThinkingOption(scale) < 0
            ? "延长到原来的（现在是 " + scale.ToString("0.#") + " 倍）"
            : "延长到原来的";
    }

    // The five parts of "monster-route/show" as bits, in the order of its options.
    private const int RouteTarget = 1, RouteDice = 2, RouteSteps = 4, RouteArrows = 8, RouteWays = 16;
    // The steps on the tiles are only there together with the dice, so on their own they show nothing.
    private const int RouteSeen = RouteTarget | RouteDice | RouteArrows | RouteWays;

    private static int RouteParts() =>
        (MonsterTargetRuntime.IsEnabled ? RouteTarget : 0) | (MonsterTargetRuntime.RollMoveEnabled ? RouteDice : 0) |
        (MonsterTargetRuntime.PathMarkersEnabled ? RouteSteps : 0) | (MonsterTargetRuntime.ArrowBoostEnabled ? RouteArrows : 0) |
        (MonsterTargetRuntime.WaysEnabled ? RouteWays : 0);

    // The runtime has no switch for all of it. Off takes all five away and keeps in mind which there were, on brings them back.
    private static void SetRoute(bool value)
    {
        int parts = RouteParts();
        if (value == ((parts & RouteSeen) != 0)) return;
        if (value)
        {
            parts = XingShuConfigService.GetInt(XingShuConfigKeys.MonsterRouteParts, XingShuConfigKeys.MonsterRoutePartsDefault);
            if ((parts & RouteSeen) == 0) parts = XingShuConfigKeys.MonsterRoutePartsDefault;
        }
        else
        {
            // Saved together with the first of the five below.
            XingShuConfigService.SetInt(XingShuConfigKeys.MonsterRouteParts, parts);
            parts = 0;
        }
        MonsterTargetRuntime.SetEnabled((parts & RouteTarget) != 0);
        MonsterTargetRuntime.SetRollMoveEnabled((parts & RouteDice) != 0);
        MonsterTargetRuntime.SetPathMarkersEnabled((parts & RouteSteps) != 0);
        MonsterTargetRuntime.SetArrowBoostEnabled((parts & RouteArrows) != 0);
        MonsterTargetRuntime.SetWaysEnabled((parts & RouteWays) != 0);
    }
}
