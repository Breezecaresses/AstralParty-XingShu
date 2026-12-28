using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
// Options of "after": 0 = custom 1-10s slider, 1 = 30s, 2 = never.
private const int RecordsCustomMinSec = 1;
private const int RecordsCustomMaxSec = 10;
private const int RecordsLongSec = 30;
private static readonly int[] RecordsFontSteps = { -2, 0, 2, 4 };

private static string RecordsBackgroundKey => XingShuMobileUIHelper.IsMobile
    ? XingShuConfigKeys.StatsWidgetAndroidBackground
    : XingShuConfigKeys.StatsWidgetPcBackground;

private static void BindRecords(CenterStore s)
{
    // Shops
    s.Switch("shop-tracker/on", () => MatchEconomyPreferences.ShopTrackerEnabled, v => MatchEconomyPreferences.ShopTrackerEnabled = v,
        XingShuConfigKeys.ShopTrackerEnabledDefault);
    s.Switch("shop-tracker/log", () => MatchShopPanel.IsVisible, MatchShopPanel.SetVisible, XingShuConfigKeys.MatchShopPanelVisibleDefault);
    s.Many("shop-tracker/own",
        CenterStore.SwitchOf(() => SelectionShowcaseOverlay.ShopSelfVendor, SelectionShowcaseOverlay.SetShopSelfVendor,
            XingShuConfigKeys.ShopShowcaseSelfVendorDefault),
        CenterStore.SwitchOf(() => SelectionShowcaseOverlay.ShopSelfBuildShop, SelectionShowcaseOverlay.SetShopSelfBuildShop,
            XingShuConfigKeys.ShopShowcaseSelfBuildShopDefault));
    s.Choice("shop-tracker/after",
        () => RecordsAfterOption(SelectionShowcaseOverlay.ShopAutoHide, SelectionShowcaseOverlay.ShopAutoHideSeconds),
        option => SetRecordsAfter(option, () => SelectionShowcaseOverlay.ShopAutoHideSeconds,
            SelectionShowcaseOverlay.SetShopAutoHideSeconds, SelectionShowcaseOverlay.SetShopAutoHide,
            XingShuConfigKeys.ShopShowcaseAutoHideSecDefault),
        RecordsAfterOption(XingShuConfigKeys.ShopShowcaseAutoHideDefault, XingShuConfigKeys.ShopShowcaseAutoHideSecDefault));
    s.Slide("shop-tracker/after-sec",
        () => Mathf.Clamp(SelectionShowcaseOverlay.ShopAutoHideSeconds, RecordsCustomMinSec, RecordsCustomMaxSec),
        v => SetRecordsAfterSeconds(v, SelectionShowcaseOverlay.SetShopAutoHideSeconds, SelectionShowcaseOverlay.SetShopAutoHide),
        Mathf.Clamp(XingShuConfigKeys.ShopShowcaseAutoHideSecDefault, RecordsCustomMinSec, RecordsCustomMaxSec));
    s.Switch("shop-tracker/shelf", () => SelectionShowcaseOverlay.ShopEnabled, SelectionShowcaseOverlay.SetShopEnabled,
        XingShuConfigKeys.EconomyShopCardShowcaseEnabledDefault);
    s.Many("shop-tracker/also",
        RecordsDetail(() => MatchEconomyPreferences.ShopShowCardCost, v => MatchEconomyPreferences.ShopShowCardCost = v,
            XingShuConfigKeys.ShopShowCardCostDefault, MatchShopPanel.RefreshAppearance),
        RecordsDetail(() => MatchEconomyPreferences.ShopShowUnboughtShelf, v => MatchEconomyPreferences.ShopShowUnboughtShelf = v,
            XingShuConfigKeys.ShopShowUnboughtShelfDefault, MatchShopPanel.RefreshAppearance),
        // Stored the other way round: whether these visits are hidden.
        RecordsDetail(() => !MatchEconomyPreferences.ShopHideEmptyVisits, v => MatchEconomyPreferences.ShopHideEmptyVisits = !v,
            !XingShuConfigKeys.ShopHideEmptyVisitsDefault, MatchShopPanel.RefreshAppearance),
        RecordsDetail(() => MatchEconomyPreferences.ShopColorByCardType, v => MatchEconomyPreferences.ShopColorByCardType = v,
            XingShuConfigKeys.ShopColorByCardTypeDefault, MatchShopPanel.RefreshAppearance));
    BindRecordsWindow(s, "shop-tracker");

    s.Place("shop-tracker/shelf", new CenterPlace
    {
        Name = "货架弹窗",
        Scale = () => SelectionShowcaseOverlay.ShopScale,
        SetScale = v => SelectionShowcaseOverlay.SetShopScale(RecordsScale(v)),
        LeastScale = SelectionShowcaseLayoutPolicy.ScaleMin,
        MostScale = SelectionShowcaseLayoutPolicy.ScaleMax,
        // The middle of the popup, as a share of the screen.
        X = () => SelectionShowcaseOverlay.ShopPosX,
        SetX = v => SelectionShowcaseOverlay.SetShopPosition(v, SelectionShowcaseOverlay.ShopPosY, true),
        Y = () => SelectionShowcaseOverlay.ShopPosY,
        SetY = v => SelectionShowcaseOverlay.SetShopPosition(SelectionShowcaseOverlay.ShopPosX, v, true),
        LeastX = 0f, MostX = 1f, LeastY = 0f, MostY = 1f,
        StepX = .005f, StepY = .005f,
        Locked = () => SelectionShowcaseOverlay.ShopPosLocked,
        SetLocked = SelectionShowcaseOverlay.SetShopPosLocked,
        Reset = SelectionShowcaseOverlay.ResetShopLayout,
        Keep = KeepShelf,
        Show = on => RecordsPreview(on, SelectionShowcaseKind.ShopCards, 30),
    });
    s.Place("shop-tracker/log", new CenterPlace
    {
        Name = "购牌记录窗",
        Scale = () => MatchShopPanel.Scale,
        SetScale = v => MatchShopPanel.SetScale(RecordsScale(v)),
        LeastScale = XingShuConfigKeys.MatchShopPanelScaleMin,
        MostScale = XingShuConfigKeys.MatchShopPanelScaleMax,
        // The upper left corner, in pixels of the screen. The window keeps itself inside the screen.
        X = () => MatchShopPanel.X,
        SetX = v => MatchShopPanel.SetPosition(v, MatchShopPanel.Y),
        Y = () => MatchShopPanel.Y,
        SetY = v => MatchShopPanel.SetPosition(MatchShopPanel.X, v),
        LeastX = 0f, MostX = Screen.width, LeastY = 0f, MostY = Screen.height,
        StepX = 4f, StepY = 4f,
        Locked = () => MatchShopPanel.Locked,
        SetLocked = MatchShopPanel.SetLocked,
        Reset = MatchShopPanel.ResetLayout,
        There = () => MatchShopPanel.IsVisible,
    });

    // Chips
    s.Switch("chip-tracker/on", () => MatchEconomyPreferences.ChipTrackerEnabled, v => MatchEconomyPreferences.ChipTrackerEnabled = v,
        XingShuConfigKeys.ChipTrackerEnabledDefault);
    s.Switch("chip-tracker/log", () => MatchChipPanel.IsVisible, MatchChipPanel.SetVisible, XingShuConfigKeys.MatchChipPanelVisibleDefault);
    s.Choice("chip-tracker/after",
        () => RecordsAfterOption(SelectionShowcaseOverlay.ChipAutoHide, SelectionShowcaseOverlay.ChipAutoHideSeconds),
        option => SetRecordsAfter(option, () => SelectionShowcaseOverlay.ChipAutoHideSeconds,
            SelectionShowcaseOverlay.SetChipAutoHideSeconds, SelectionShowcaseOverlay.SetChipAutoHide,
            XingShuConfigKeys.ChipShowcaseAutoHideSecDefault),
        RecordsAfterOption(XingShuConfigKeys.ChipShowcaseAutoHideDefault, XingShuConfigKeys.ChipShowcaseAutoHideSecDefault));
    s.Slide("chip-tracker/after-sec",
        () => Mathf.Clamp(SelectionShowcaseOverlay.ChipAutoHideSeconds, RecordsCustomMinSec, RecordsCustomMaxSec),
        v => SetRecordsAfterSeconds(v, SelectionShowcaseOverlay.SetChipAutoHideSeconds, SelectionShowcaseOverlay.SetChipAutoHide),
        Mathf.Clamp(XingShuConfigKeys.ChipShowcaseAutoHideSecDefault, RecordsCustomMinSec, RecordsCustomMaxSec));
    s.Switch("chip-tracker/popup", () => SelectionShowcaseOverlay.ChipEnabled, SelectionShowcaseOverlay.SetChipEnabled,
        XingShuConfigKeys.EconomyChipCardShowcaseEnabledDefault);
    s.Many("chip-tracker/also",
        RecordsDetail(() => MatchEconomyPreferences.ChipShowUnchosen, v => MatchEconomyPreferences.ChipShowUnchosen = v,
            XingShuConfigKeys.ChipShowUnchosenDefault, MatchChipPanel.RefreshAppearance),
        RecordsDetail(() => MatchEconomyPreferences.ChipShowReroll, v => MatchEconomyPreferences.ChipShowReroll = v,
            XingShuConfigKeys.ChipShowRerollDefault, MatchChipPanel.RefreshAppearance),
        RecordsDetail(() => MatchEconomyPreferences.ChipColorByQuality, v => MatchEconomyPreferences.ChipColorByQuality = v,
            XingShuConfigKeys.ChipColorByQualityDefault, MatchChipPanel.RefreshAppearance),
        RecordsDetail(() => MatchEconomyPreferences.ChipShowKeyword, v => MatchEconomyPreferences.ChipShowKeyword = v,
            XingShuConfigKeys.ChipShowKeywordDefault, MatchChipPanel.RefreshAppearance));
    BindRecordsWindow(s, "chip-tracker");

    s.Place("chip-tracker/popup", new CenterPlace
    {
        Name = "筹码弹窗",
        Scale = () => SelectionShowcaseOverlay.ChipScale,
        SetScale = v => SelectionShowcaseOverlay.SetChipScale(RecordsScale(v)),
        LeastScale = SelectionShowcaseLayoutPolicy.ScaleMin,
        MostScale = SelectionShowcaseLayoutPolicy.ScaleMax,
        X = () => SelectionShowcaseOverlay.ChipPosX,
        SetX = v => SelectionShowcaseOverlay.SetChipPosition(v, SelectionShowcaseOverlay.ChipPosY, true),
        Y = () => SelectionShowcaseOverlay.ChipPosY,
        SetY = v => SelectionShowcaseOverlay.SetChipPosition(SelectionShowcaseOverlay.ChipPosX, v, true),
        LeastX = 0f, MostX = 1f, LeastY = 0f, MostY = 1f,
        StepX = .005f, StepY = .005f,
        Locked = () => SelectionShowcaseOverlay.ChipPosLocked,
        SetLocked = SelectionShowcaseOverlay.SetChipPosLocked,
        Reset = SelectionShowcaseOverlay.ResetChipLayout,
        Keep = KeepPopup,
        Show = on => RecordsPreview(on, SelectionShowcaseKind.RelicChoices, 31),
    });
    s.Place("chip-tracker/log", new CenterPlace
    {
        Name = "筹码记录窗",
        Scale = () => MatchChipPanel.Scale,
        SetScale = v => MatchChipPanel.SetScale(RecordsScale(v)),
        LeastScale = XingShuConfigKeys.MatchChipPanelScaleMin,
        MostScale = XingShuConfigKeys.MatchChipPanelScaleMax,
        X = () => MatchChipPanel.X,
        SetX = v => MatchChipPanel.SetPosition(v, MatchChipPanel.Y),
        Y = () => MatchChipPanel.Y,
        SetY = v => MatchChipPanel.SetPosition(MatchChipPanel.X, v),
        LeastX = 0f, MostX = Screen.width, LeastY = 0f, MostY = Screen.height,
        StepX = 4f, StepY = 4f,
        Locked = () => MatchChipPanel.Locked,
        SetLocked = MatchChipPanel.SetLocked,
        Reset = MatchChipPanel.ResetLayout,
        There = () => MatchChipPanel.IsVisible,
    });

    // The old pages had more of these. Whoever has changed them can still get back.
    s.Also("shop-tracker", () =>
    {
        Action textBack = ResetSharedRecordsTextAlpha();
        bool sumsChanged = MatchEconomyPreferences.ShopAggregateCards != XingShuConfigKeys.ShopAggregateCardsDefault;
        if (!sumsChanged && textBack == null) return null;
        if (sumsChanged) KeepShopSums(XingShuConfigKeys.ShopAggregateCardsDefault);
        return () =>
        {
            if (sumsChanged) KeepShopSums(!XingShuConfigKeys.ShopAggregateCardsDefault);
            textBack?.Invoke();
        };
    });
    s.Also("chip-tracker", () =>
    {
        Action textBack = ResetSharedRecordsTextAlpha();
        string[] inks = { MatchEconomyPreferences.GetChipColorHex(0), MatchEconomyPreferences.GetChipColorHex(1), MatchEconomyPreferences.GetChipColorHex(2), MatchEconomyPreferences.GetChipColorHex(3) };
        bool bold = MatchEconomyPreferences.ChipBoldFont, badge = MatchEconomyPreferences.ChipShowQualityBadge, sorted = MatchEconomyPreferences.ChipSortByQuality;
        string[] normal = { XingShuConfigKeys.ChipColorNoneDefault, XingShuConfigKeys.ChipColorBlueDefault, XingShuConfigKeys.ChipColorPurpleDefault, XingShuConfigKeys.ChipColorOrangeDefault };
        bool lookChanged = !(string.Join("", inks).ToUpperInvariant() == string.Join("", normal) && bold == XingShuConfigKeys.ChipBoldFontDefault
            && badge == XingShuConfigKeys.ChipShowQualityBadgeDefault && sorted == XingShuConfigKeys.ChipSortByQualityDefault);
        if (!lookChanged && textBack == null) return null;
        if (lookChanged) KeepChipLook(normal, XingShuConfigKeys.ChipBoldFontDefault, XingShuConfigKeys.ChipShowQualityBadgeDefault, XingShuConfigKeys.ChipSortByQualityDefault);
        return () =>
        {
            if (lookChanged) KeepChipLook(inks, bold, badge, sorted);
            textBack?.Invoke();
        };
    });

    // Parties
    s.Note("party-detector/state", () => PartyDetectorRuntime.IsEnabled ? "查询状态：" + PartyDetectorRuntime.CloudStatusLine : null);
    s.Switch("party-detector/on", () => PartyDetectorRuntime.IsEnabled, PartyDetectorRuntime.SetEnabled, XingShuConfigKeys.PartyDetectorEnabledDefault);
    s.Many("party-detector/where",
        CenterStore.SwitchOf(() => PartyDetectorRuntime.ShowInRoom, PartyDetectorRuntime.SetShowInRoom, XingShuConfigKeys.PartyDetectorShowInRoomDefault),
        CenterStore.SwitchOf(() => PartyDetectorRuntime.ShowInBattle, PartyDetectorRuntime.SetShowInBattle, XingShuConfigKeys.PartyDetectorShowInBattleDefault),
        CenterStore.SwitchOf(() => PartyDetectorRuntime.ShowRoomBanner, PartyDetectorRuntime.SetShowRoomBanner, XingShuConfigKeys.PartyDetectorShowRoomBannerDefault));
    s.Switch("party-detector/tools", () => PartyDetectorRuntime.ShowToolTag, PartyDetectorRuntime.SetShowToolTag, XingShuConfigKeys.PartyDetectorShowToolTagDefault);
    s.Press("party-detector/again", PartyDetectorRuntime.RefreshNow);
    // Without anybody in the room it says the same as the line above.
    s.Note("party-detector/result", () =>
    {
        string found = PartyDetectorRuntime.IsEnabled ? PartyDetectorRuntime.StatusSummary : null;
        return string.IsNullOrEmpty(found) || found == PartyDetectorRuntime.CloudStatusLine ? null : found;
    });
    s.Switch("party-detector/solo", () => PartyDetectorRuntime.ShowSoloTag, PartyDetectorRuntime.SetShowSoloTag, XingShuConfigKeys.PartyDetectorShowSoloTagDefault);
    s.Switch("party-detector/cloud", () => PartyDetectorRuntime.CloudEnabled, PartyDetectorRuntime.SetCloudEnabled, XingShuConfigKeys.PartyDetectorCloudEnabledDefault);
}

private static void KeepShopSums(bool on)
{
    MatchEconomyPreferences.ShopAggregateCards = on;
    MatchShopPanel.RefreshAppearance();
}

private static Action ResetSharedRecordsTextAlpha()
{
    string key = XingShuConfigKeys.StatsWidgetPcText;
    float cur = XingShuConfigService.GetFloat(key, XingShuConfigKeys.StatsWidgetTextAlphaDefault);
    if (Mathf.Abs(cur - XingShuConfigKeys.StatsWidgetTextAlphaDefault) < .001f) return null;
    XingShuConfigService.SetFloat(key, XingShuConfigKeys.StatsWidgetTextAlphaDefault);
    XingShuConfigService.Save();
    BattleStatsOverlay.RefreshWidgetPreferences();
    return () =>
    {
        XingShuConfigService.SetFloat(key, cur);
        XingShuConfigService.Save();
        BattleStatsOverlay.RefreshWidgetPreferences();
    };
}

private static void KeepChipLook(string[] inks, bool bold, bool badge, bool sorted)
{
    for (int i = 0; i < inks.Length; i++) MatchEconomyPreferences.SetChipColorHex(i, inks[i]);
    MatchEconomyPreferences.ChipBoldFont = bold;
    MatchEconomyPreferences.ChipShowQualityBadge = badge;
    MatchEconomyPreferences.ChipSortByQuality = sorted;
    MatchChipPanel.RefreshAppearance();
}

// As long as neither popup has been moved, it is where the game leaves room for it.
private static Action KeepShelf()
{
    float x = SelectionShowcaseOverlay.ShopPosX, y = SelectionShowcaseOverlay.ShopPosY, scale = SelectionShowcaseOverlay.ShopScale;
    bool moved = SelectionShowcaseOverlay.ShopPosCustom, locked = SelectionShowcaseOverlay.ShopPosLocked;
    return () =>
    {
        SelectionShowcaseOverlay.SetShopScale(scale);
        SelectionShowcaseOverlay.SetShopPosition(x, y, moved);
        SelectionShowcaseOverlay.SetShopPosLocked(locked);
    };
}

private static Action KeepPopup()
{
    float x = SelectionShowcaseOverlay.ChipPosX, y = SelectionShowcaseOverlay.ChipPosY, scale = SelectionShowcaseOverlay.ChipScale;
    bool moved = SelectionShowcaseOverlay.ChipPosCustom, locked = SelectionShowcaseOverlay.ChipPosLocked;
    return () =>
    {
        SelectionShowcaseOverlay.SetChipScale(scale);
        SelectionShowcaseOverlay.SetChipPosition(x, y, moved);
        SelectionShowcaseOverlay.SetChipPosLocked(locked);
    };
}

private static void RecordsPreview(bool on, SelectionShowcaseKind kind, int tab)
{
    if (on) SelectionShowcaseOverlay.StartPositionPreview(kind, reopenTab: tab, bare: true);
    else SelectionShowcaseOverlay.StopPositionPreview(reopenSettings: false);
}

// Both record windows share these two values.
private static void BindRecordsWindow(CenterStore s, string feature)
{
    s.Percent(feature + "/log-solid",
        () => XingShuConfigService.GetFloat(RecordsBackgroundKey, XingShuConfigKeys.StatsWidgetBackgroundDefault),
        v =>
        {
            XingShuConfigService.SetFloat(RecordsBackgroundKey, v);
            XingShuConfigService.Save();
            BattleStatsOverlay.RefreshWidgetPreferences();
        },
        XingShuConfigKeys.StatsWidgetBackgroundDefault);
    s.Choice(feature + "/log-font",
        () => Array.IndexOf(RecordsFontSteps, MatchEconomyPreferences.FontDelta),
        option =>
        {
            if (option < 0 || option >= RecordsFontSteps.Length) return;
            MatchEconomyPreferences.FontDelta = RecordsFontSteps[option];
            MatchEconomyPanel.RefreshAppearance();
        },
        Array.IndexOf(RecordsFontSteps, XingShuConfigKeys.EconomyPanelFontDeltaDefault));
}

private static CenterBinding RecordsDetail(Func<bool> read, Action<bool> write, bool normal, Action refresh) =>
    CenterStore.SwitchOf(read, v =>
    {
        write(v);
        refresh();
    }, normal);

// -1 for a number of seconds outside 1-10 and 30.
private static int RecordsAfterOption(bool closes, int seconds)
{
    if (!closes) return 2;
    if (seconds >= RecordsCustomMinSec && seconds <= RecordsCustomMaxSec) return 0;
    if (seconds == RecordsLongSec) return 1;
    return -1;
}

private static void SetRecordsAfter(int option, Func<int> readSeconds, Action<int> setSeconds, Action<bool> setCloses, int defaultSeconds)
{
    if (option == 0)
    {
        int cur = readSeconds();
        if (cur < RecordsCustomMinSec || cur > RecordsCustomMaxSec)
            setSeconds(Mathf.Clamp(defaultSeconds, RecordsCustomMinSec, RecordsCustomMaxSec));
        setCloses(true);
    }
    else if (option == 1)
    {
        setSeconds(RecordsLongSec);
        setCloses(true);
    }
    else if (option == 2)
    {
        setCloses(false);
    }
}

private static void SetRecordsAfterSeconds(float value, Action<int> setSeconds, Action<bool> setCloses)
{
    setSeconds(Mathf.Clamp(Mathf.RoundToInt(value), RecordsCustomMinSec, RecordsCustomMaxSec));
    setCloses(true);
}

// In steps of 5%, as these sizes have always been stored.
private static float RecordsScale(float value) => Mathf.Round(value * 20f) / 20f;
}
