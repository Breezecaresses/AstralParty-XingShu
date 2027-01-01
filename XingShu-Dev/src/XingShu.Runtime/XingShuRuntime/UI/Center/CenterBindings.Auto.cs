using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
private static void BindAuto(CenterStore s)
{
    s.Switch("auto-skip/shop", () => ActionAssistRuntime.AutoSkipShopEnabled, ActionAssistRuntime.SetAutoSkipShopEnabled,
        XingShuConfigKeys.ActionAssistAutoSkipShopDefault);
    s.Switch("auto-skip/monster", () => ActionAssistRuntime.AutoSkipMonsterEnabled, ActionAssistRuntime.SetAutoSkipMonsterEnabled,
        XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault);
    s.Switch("auto-skip/ask", () => ActionAssistRuntime.SkipAsksFirst, ActionAssistRuntime.SetSkipAsksFirst,
        XingShuConfigKeys.ActionAssistSkipAsksFirstDefault);
    s.Switch("auto-skip/cards", () => ActionAssistRuntime.SkipsPoor(ShopKind.Cards), v => ActionAssistRuntime.SetSkipsPoor(ShopKind.Cards, v),
        XingShuConfigKeys.ActionAssistSkipPoorDefault);
    s.Switch("auto-skip/chips", () => ActionAssistRuntime.SkipsPoor(ShopKind.Chips), v => ActionAssistRuntime.SetSkipsPoor(ShopKind.Chips, v),
        XingShuConfigKeys.ActionAssistSkipPoorDefault);
    s.Switch("auto-skip/candy", () => ActionAssistRuntime.SkipsPoor(ShopKind.Candy), v => ActionAssistRuntime.SetSkipsPoor(ShopKind.Candy, v),
        XingShuConfigKeys.ActionAssistSkipPoorDefault);
    s.Switch("auto-skip/plants", () => ActionAssistRuntime.SkipsPoor(ShopKind.Plants), v => ActionAssistRuntime.SetSkipsPoor(ShopKind.Plants, v),
        XingShuConfigKeys.ActionAssistSkipPoorDefault);

    s.Switch("auto-thanks/on", () => XingShuAutoThanks.IsEnabled, v => XingShuAutoThanks.IsEnabled = v,
        XingShuConfigKeys.AutoThanksEnabledDefault);

    s.Switch("quick-phrases/on", () => QuickPhraseRuntime.IsEnabled, QuickPhraseRuntime.SetEnabled, XingShuConfigKeys.QuickPhrasesEnabledDefault);
    s.Switch("quick-phrases/focus", () => QuickPhraseRuntime.Focuses, QuickPhraseRuntime.SetFocuses, XingShuConfigKeys.QuickPhrasesFocusDefault);
    s.Switch("quick-phrases/more", () => QuickPhraseRuntime.AddsMore, QuickPhraseRuntime.SetAddsMore, XingShuConfigKeys.QuickPhrasesMoreDefault);

    s.Switch("auto-praise/on", () => XingShuAutoPraise.IsEnabled, v => XingShuAutoPraise.IsEnabled = v,
        XingShuConfigKeys.AutoPraiseEnabledDefault);
    s.Choice("auto-praise/look", () => XingShuAutoPraise.Bless ? 1 : 0, v => XingShuAutoPraise.Bless = v == 1,
        XingShuConfigKeys.AutoPraiseBlessDefault ? 1 : 0);

    s.Switch("auto-screenshot/on", () => SettlementScreenshot.IsEnabled, SettlementScreenshot.SetEnabled,
        XingShuConfigKeys.AutoSettlementScreenshotEnabledDefault);
    s.Note("auto-screenshot/state", () => SettlementScreenshot.IsEnabled ? SettlementScreenshot.Status.Replace(" · ", "，") : null);
#if !XINGSHU_ANDROID_PREVIEW
    s.Press("auto-screenshot/folder", () =>
    {
        XingShuUICenter.TellBoard(SettlementScreenshot.OpenFolder() ? "已打开截图文件夹" : "未能打开存放截图的文件夹");
    });
#else
    // OpenFolder is not compiled for the phone.
    s.Press("auto-screenshot/folder", () => { }).ShownIf(() => false);
#endif

    // Kept per account: before the login there is nothing to read, and every setter returns without doing anything.
    // The defaults are those of LazyHelperRuntime.LoadAccountConfig, there are no constants for them.
    s.Switch("lazy-helper/on", () => LazyHelperRuntime.IsMasterEnabled, LazyHelperRuntime.SetMasterEnabled, false);
    // By the names that stand here.
    s.Note("lazy-helper/login", () => !LazyHelperRuntime.CanConfigure ? "登录游戏后才能设置，每个账号分开记。"
        : LazyHelperRuntime.Status.Replace("懒人助手", "自动领奖").Replace("立即执行一次", "现在处理一次"));
    s.Note("lazy-helper/log", () => LazyHelperRuntime.CanConfigure && LazyHelperRuntime.HasLogs
        ? "最近处理的：\n" + LazyHelperRuntime.RecentLogsSummary.Replace(" · ", "  ") : null);
    s.Many("lazy-helper/take",
        LazyPart(LazyHelperPolicy.KeyFreeShop, true),
        LazyPart(LazyHelperPolicy.KeyTasks, true),
        LazyPart(LazyHelperPolicy.KeyPasses, true),
        LazyPart(LazyHelperPolicy.KeyMail, true),
        LazyPart(LazyHelperPolicy.KeyActivities, true)).ShownIf(() => LazyHelperRuntime.CanConfigure);
    LazySwitch(s, "lazy-helper/buy", LazyHelperPolicy.KeyStarCoinShop);
    LazySwitch(s, "lazy-helper/chests", LazyHelperPolicy.KeyChests);
    s.Press("lazy-helper/now", () =>
    {
        LazyHelperRuntime.TriggerRunNow();
        XingShuUICenter.TellBoard("已经记下，在大厅空闲时马上处理");
    }).ShownIf(() => LazyHelperRuntime.CanConfigure);

    s.Switch("popup-skip-boost/on", () => PopupSkipRuntime.IsEnabled, PopupSkipRuntime.SetEnabled,
        XingShuConfigKeys.PopupSkipEnabledDefault);
    s.Many("popup-skip-boost/skip",
        CenterStore.SwitchOf(() => PopupSkipRuntime.SkipNotice, PopupSkipRuntime.SetSkipNotice,
            XingShuConfigKeys.PopupSkipNoticeDefault),
        CenterStore.SwitchOf(() => PopupSkipRuntime.SkipCollabPopups, PopupSkipRuntime.SetSkipCollabPopups,
            XingShuConfigKeys.PopupSkipCollabPopupsDefault));
    s.Switch("popup-skip-boost/start", () => PopupSkipRuntime.AutoClickStart, PopupSkipRuntime.SetAutoClickStart,
        XingShuConfigKeys.PopupSkipAutoStartDefault);
    s.Switch("popup-skip-boost/gifts", () => PopupSkipRuntime.SkipPromoAndGift, PopupSkipRuntime.SetSkipPromoAndGift,
        XingShuConfigKeys.PopupSkipPromoAndGiftDefault);

    s.Switch("bring-to-front/on", () => AutoFrontRuntime.IsEnabled, AutoFrontRuntime.SetEnabled, XingShuConfigKeys.AutoFrontEnabledDefault);
    s.Note("bring-to-front/state", () => AutoFrontRuntime.Status);
    s.Many("bring-to-front/turn", Front(FrontMoment.Turn), Front(FrontMoment.Fight), Front(FrontMoment.Pick));
    s.Many("bring-to-front/ready", Front(FrontMoment.Ready2), Front(FrontMoment.Ready3), Front(FrontMoment.Ready4));
    s.Press("bring-to-front/try", () =>
    {
        if (AutoFrontRuntime.CanTry) AutoFrontRuntime.Try();
        XingShuUICenter.TellBoard(AutoFrontRuntime.CanTry ? "请在 5 秒内切到别的窗口" : "没有连上可用的星枢启动器，暂时不能试");
    });
    s.Many("bring-to-front/room", Front(FrontMoment.OnlyMe), Front(FrontMoment.Host), Front(FrontMoment.Call), Front(FrontMoment.Out),
        Front(FrontMoment.Team));
    s.Many("bring-to-front/flow", Front(FrontMoment.Choose), Front(FrontMoment.Swap), Front(FrontMoment.Enter), Front(FrontMoment.Result),
        Front(FrontMoment.Back));
    s.Many("bring-to-front/else", Front(FrontMoment.Invite), Front(FrontMoment.Dialog));

    s.Switch("action-guard/on", () => AutoResetActionTimeGUI.IsEnabled, AutoResetActionTimeGUI.SetEnabled,
        XingShuConfigKeys.AutoReconnectEnabledDefault);
    s.Note("action-guard/state", GuardSays);
}

private static CenterBinding Front(FrontMoment moment) => CenterStore.SwitchOf(() => AutoFrontRuntime.Wants(moment),
    v => AutoFrontRuntime.SetWants(moment, v), AutoFrontPolicy.Wants(AutoFrontPolicy.DefaultMoments, moment));

private static CenterBinding LazyPart(string part, bool normal)
{
    CenterBinding one = CenterStore.SwitchOf(() => LazyHelperRuntime.GetSubToggle(part), v => LazyHelperRuntime.SetSubToggle(part, v), normal);
    one.Put = v => LazyHelperRuntime.SetSubToggle(part, v > .5f, run: false);
    return one;
}

// Both cost something that does not come back.
private static void LazySwitch(CenterStore s, string key, string part)
{
    CenterBinding one = s.Switch(key, () => LazyHelperRuntime.GetSubToggle(part), v => LazyHelperRuntime.SetSubToggle(part, v), false)
        .ShownIf(() => LazyHelperRuntime.CanConfigure);
    one.Put = v => LazyHelperRuntime.SetSubToggle(part, v > .5f, run: false);
}

private static string GuardSays()
{
    if (!AutoResetActionTimeGUI.IsEnabled) return null;
    string says = !AutoResetActionTimeGUI.IsInBattle ? "进入对局后开始保护。"
        : AutoResetActionTimeGUI.IsHookRegistered ? "正在保护这一局。" : "正在准备，马上就能保护这一局。";
    int times = AutoResetActionTimeGUI.InterceptedKickCount;
    return times > 0 ? says + "这次启动游戏后拦下过 " + times + " 次，最近一次在 " + AutoResetActionTimeGUI.LastInterceptTime + "。" : says;
}
}
