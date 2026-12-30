using System;
using XingShuRuntime.MatchPort;

internal static class SelectionShowcaseStoreTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool cond, string label)
    {
        _checks++;
        if (!cond)
        {
            _failed++;
            Console.WriteLine("FAIL: " + label);
        }
    }

    public static int Main()
    {
        TestEmmaSkillCardFlow();
        TestFannyDuplicateSlotHighlight();
        TestShopSlotBuyAndClose();
        TestRelicRerollAndPick();
        TestLocalPlayerFilterAndSpectator();
        TestDismissAndAutoHidePolicy();
        TestSimultaneousMultiPlayerRelics();
        TestPerCategoryAutoHideSeconds();
        TestAutoHideSecondsClamping();
        TestClosedStaysClosed();
        TestLeavingWithoutChoosing();
        TestClosedBeforeAnybodySawIt();
        TestAnEndThatWasMissed();
        TestWhoWasPaidFor();
        TestSelfVendorPreviewPolicy();
        TestPlantBuildShopFlowAndPoolPolicy();

        Console.WriteLine($"SelectionShowcaseStoreTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestEmmaSkillCardFlow()
    {
        var store = new SelectionShowcaseStore();
        var offer = store.RecordSkillCardOffer(
            round: 1, playerId: 202, playerName: "虫且", heroName: "樱羽艾玛", seatIndex: 2,
            targetPlayerId: 404, targetPlayerName: "好运星", skillId: 30802,
            cardIds: new[] { 20006, 10025, 10031 }, realNow: 10.0);

        Check(offer != null && offer.IsPending, "Emma offer starts pending");
        Check(offer.SourceLabel == "可能性选牌", "Emma skill label resolved");
        Check(offer.ItemIds.Length == 3 && offer.SelectedCount == 0, "Emma 3 candidate cards with 0 selected");
        Check(offer.TargetPlayerName == "好运星", "Emma target teammate recorded");

        var activePending = store.GetActiveEntry(404, false, 12.0, true, true, true, true, true);
        Check(activePending == offer, "Teammate sees Emma pending offer");

        var picked = store.RecordSkillCardSelection(202, 10025, 14.0);
        Check(picked == offer && !picked.IsPending, "Emma selection finalizes pending entry");
        Check(!picked.SelectedSlots[0] && picked.SelectedSlots[1] && !picked.SelectedSlots[2], "Only middle card (10025) highlighted");
        Check(picked.FinalizedRealTime == 14.0, "Finalized timestamp set");
    }

    private static void TestFannyDuplicateSlotHighlight()
    {
        var store = new SelectionShowcaseStore();
        var offer = store.RecordFannyEventOffer(
            round: 3, playerId: 101, playerName: "侦探队友", heroName: "芬妮", seatIndex: 1,
            offeredEventIds: new[] { 30013, 30013 }, realNow: 50.0);

        Check(offer != null && offer.ItemIds.Length == 2, "Duplicate Fanny event slots preserved");
        var picked = store.RecordFannyEventSelection(101, 30013, 53.0);
        Check(picked != null && !picked.IsPending, "Fanny duplicate pick finalized");
        Check(picked.SelectedSlots[0] && !picked.SelectedSlots[1], "Duplicate Fanny pick highlights ONLY slot 0, leaving slot 1 unchosen");
    }

    private static void TestShopSlotBuyAndClose()
    {
        var store = new SelectionShowcaseStore();
        var offer = store.RecordShopOffer(
            round: 4, playerId: 303, playerName: "队友三楼", heroName: "邦妮", seatIndex: 3,
            shopType: "PVE商店", cards: new[] { 10011, 20015, 10002, 20022 },
            alreadys: new[] { false, false, false, false }, unitPrice: 4, freeCardCount: 1, realNow: 100.0);

        Check(offer != null && offer.IsPending && offer.UnitPrice == 4 && offer.FreeCardCount == 1, "Shop offer captures price & free count");

        // Buy slot 1 & slot 3 via 0-based BuyCards index while shop stays open
        store.RecordShopBuy(
            4, 303, "队友三楼", "邦妮", 3, "PVE商店",
            cards: new[] { 10011, 20015, 10002, 20022 },
            buyCards: new[] { 1, 3 },
            alreadys: new[] { false, true, false, true },
            assistPlayerName: "", isClose: false, realNow: 103.0);

        Check(offer.IsPending, "Shop remains pending while open");
        Check(!offer.SelectedSlots[0] && offer.SelectedSlots[1] && !offer.SelectedSlots[2] && offer.SelectedSlots[3], "Slots 1 & 3 highlighted as bought");

        // Close shop
        store.RecordShopBuy(
            4, 303, "队友三楼", "邦妮", 3, "PVE商店",
            cards: new[] { 10011, 20015, 10002, 20022 },
            buyCards: new int[0],
            alreadys: new[] { false, true, false, true },
            assistPlayerName: "", isClose: true, realNow: 106.0);

        Check(!offer.IsPending && offer.FinalizedRealTime == 106.0, "Shop close finalizes entry while keeping bought highlights");
        Check(offer.SelectedCount == 2, "Bought count stays 2 after close");
    }

    private static void TestRelicRerollAndPick()
    {
        var store = new SelectionShowcaseStore();
        var first = store.RecordRelicOffer(5, 202, "油猫饼", "苍鲤", 4, new[] { 60001, 60002, 60003 }, false, 200.0);
        Check(first != null && first.RerollCount == 0, "Initial relic offer has 0 rerolls");

        store.RecordRelicSelection(202, 0, isReroll: true, realNow: 202.0);
        Check(first.IsPending, "Reroll keeps relic entry pending");

        var second = store.RecordRelicOffer(5, 202, "油猫饼", "苍鲤", 4, new[] { 60010, 60011, 60012 }, true, 203.0);
        Check(second == first && second.RerollCount == 1, "Reroll updates same entry in-place and increments RerollCount");
        Check(second.ItemIds[0] == 60010 && second.ItemIds[2] == 60012, "Relic candidates replaced with rerolled set");

        store.RecordRelicSelection(202, 60011, isReroll: false, realNow: 206.0);
        Check(!second.IsPending && second.SelectedSlots[1] && second.SelectedCount == 1, "Final picked relic highlighted cleanly");
    }

    private static void TestLocalPlayerFilterAndSpectator()
    {
        var store = new SelectionShowcaseStore();
        store.RecordSkillCardOffer(1, 999, "本机玩家", "樱羽艾玛", 1, 0, "", 30801, new[] { 10001, 10002, 10003 }, 10.0);

        var forSelf = store.GetActiveEntry(localPlayerId: 999, isSpectator: false, 11.0, true, true, true, true, true);
        Check(forSelf == null, "Local player own selection never pops duplicate overlay");

        var forSpectator = store.GetActiveEntry(localPlayerId: 999, isSpectator: true, 11.0, true, true, true, true, true);
        Check(forSpectator != null, "Spectator mode still shows all players' selections");

        // Independent category toggle filtering
        store.RecordShopOffer(1, 888, "队友", "帕露南", 2, "PVE商店", new[] { 10001, 10002 }, null, 4, 0, 12.0);
        var shopOff = store.GetActiveEntry(999, false, 13.0, emmaEnabled: true, fannyEnabled: true, shopEnabled: false, chipEnabled: true, autoHide: true);
        Check(shopOff == null, "Disabling shop showcase hides shop overlay without hiding other enabled categories");
        var shopOn = store.GetActiveEntry(999, false, 13.0, emmaEnabled: false, fannyEnabled: false, shopEnabled: true, chipEnabled: false, autoHide: true);
        Check(shopOn != null && shopOn.Kind == SelectionShowcaseKind.ShopCards, "Enabling shop showcase shows shop overlay independently");
    }

    private static void TestDismissAndAutoHidePolicy()
    {
        var store = new SelectionShowcaseStore();
        var e = store.RecordFannyEventOffer(2, 505, "芬妮", "芬妮", 2, new[] { 30001, 30002 }, 100.0);
        // Pending stays visible even after 20s (until stale timeout)
        Check(store.GetActiveEntry(999, false, 125.0, true, true, true, true, autoHide: true, autoHideSeconds: 10.0) == e,
            "Pending entry does not prematurely auto-hide");

        store.RecordFannyEventSelection(505, 30002, 130.0);
        Check(store.GetActiveEntry(999, false, 139.0, true, true, true, true, autoHide: true, autoHideSeconds: 10.0) == e,
            "Finalized entry remains visible within auto-hide window");
        Check(store.GetActiveEntry(999, false, 141.0, true, true, true, true, autoHide: true, autoHideSeconds: 10.0) == null,
            "Finalized entry auto-hides after 10s when autoHide=true");
        Check(store.GetActiveEntry(999, false, 190.0, true, true, true, true, autoHide: false, autoHideSeconds: 10.0) == e,
            "Finalized entry stays pinned when autoHide=false");

        store.Dismiss(e.SequenceId);
        Check(store.GetActiveEntry(999, false, 132.0, true, true, true, true, autoHide: false, autoHideSeconds: 10.0) == null,
            "Explicit Dismiss immediately hides entry");
    }

    private static void TestSimultaneousMultiPlayerRelics()
    {
        var store = new SelectionShowcaseStore();
        // Round 2: Bot5 (seat 3), Bot1 (seat 1), and Bot4 (seat 2) all pick chips simultaneously
        var e5 = store.RecordRelicOffer(2, 505, "Bot5", "阿兰娜", 3, new[] { 60001, 60002, 60003 }, false, 100.0);
        var e1 = store.RecordRelicOffer(2, 501, "Bot1", "帕蕾南", 1, new[] { 60004, 60005, 60006 }, false, 100.5);
        var e4 = store.RecordRelicOffer(2, 504, "Bot4", "Z3000", 2, new[] { 60007, 60008, 60009 }, false, 101.0);

        var active = store.GetActiveEntries(999, false, 102.0, true, true, true, true, true, 10.0);
        Check(active.Count == 3, "Simultaneous 3-player chip picks appear together in one group");
        Check(active[0].SeatIndex == 1 && active[1].SeatIndex == 2 && active[2].SeatIndex == 3,
            "Simultaneous rows sort stably in seat order (1 -> 2 -> 3)");

        // Bot5 picks first while Bot1 & Bot4 are still thinking — order stays stable and Bot5 stays visible with them even >10s later
        store.RecordRelicSelection(505, 60002, false, 103.0);
        active = store.GetActiveEntries(999, false, 116.0, true, true, true, true, true, 10.0);
        Check(active.Count == 3, "Finalized sibling stays visible alongside still-pending teammates");
        Check(active[0].PlayerId == 501 && active[1].PlayerId == 504 && active[2].PlayerId == 505,
            "Seat order never jumps or swaps when Bot5 picks before Bot1");
        Check(active[2].SelectedSlots[1] && !active[2].IsPending, "Bot5 picked slot highlighted while others stay pending");

        // All 3 finish: countdown starts from the LAST finisher (t=120.0)
        store.RecordRelicSelection(501, 60005, false, 118.0);
        store.RecordRelicSelection(504, 60007, false, 120.0);
        active = store.GetActiveEntries(999, false, 129.0, true, true, true, true, true, 10.0);
        Check(active.Count == 3, "All 3 stay visible until 10s after the last teammate finishes");

        active = store.GetActiveEntries(999, false, 131.0, true, true, true, true, true, 10.0);
        Check(active.Count == 0, "Entire group auto-hides cleanly together after 10s");

        // Later sequential solo chip tile on same round MUST NOT resurrect already-expired teammates
        var solo = store.RecordRelicOffer(2, 506, "Bot6", "茉莉", 4, new[] { 60010, 60011, 60012 }, false, 136.0);
        active = store.GetActiveEntries(999, false, 137.0, true, true, true, true, true, 10.0);
        Check(active.Count == 1 && active[0] == solo, "Later solo chip pick does not resurrect expired earlier picks");

        // DismissMany clears all active rows atomically
        store.RecordRelicOffer(3, 501, "Bot1", "帕蕾南", 1, new[] { 60001, 60002, 60003 }, false, 200.0);
        store.RecordRelicOffer(3, 504, "Bot4", "Z3000", 2, new[] { 60004, 60005, 60006 }, false, 200.2);
        active = store.GetActiveEntries(999, false, 201.0, true, true, true, true, true, 10.0);
        Check(active.Count == 2, "Round 3 simultaneous 2-player picks grouped cleanly");
        store.DismissMany(new[] { active[0].SequenceId, active[1].SequenceId });
        active = store.GetActiveEntries(999, false, 201.5, true, true, true, true, true, 10.0);
        Check(active.Count == 0, "DismissMany dismisses all shown rows in one click");
    }

    private static void TestPerCategoryAutoHideSeconds()
    {
        var store = new SelectionShowcaseStore();
        // Shop closes at t=100; Chip closes at t=100; Shop auto-hides in 4s, Chip auto-hides in 25s
        store.RecordRelicOffer(3, 201, "队友甲", "苍鲤", 1, new[] { 50018, 50019, 50020 }, false, 95.0);
        store.RecordRelicSelection(201, 50019, false, 100.0);

        store.RecordShopOffer(3, 202, "队友乙", "邦妮", 2, "PVE商店",
            new[] { 10001, 10002, 10007 }, new[] { false, false, false }, 4, 0, 96.0);
        store.RecordShopBuy(3, 202, "队友乙", "邦妮", 2, "PVE商店",
            new[] { 10001, 10002, 10007 }, new[] { 2 }, new[] { false, false, true }, "", true, 100.0);

        Func<SelectionShowcaseKind, bool> autoHide = k => true;
        Func<SelectionShowcaseKind, double> seconds = k => k == SelectionShowcaseKind.ShopCards ? 4.0 : 25.0;

        // At t=103 (3s elapsed): newest entry is ShopCards and still within its 4s window
        var at103 = store.GetActiveEntries(999, false, 103.0, true, true, true, true, autoHide, seconds);
        Check(at103.Count == 1 && at103[0].Kind == SelectionShowcaseKind.ShopCards,
            "Shop showcase stays visible within its custom 4s auto-hide window");

        // At t=105 (5s elapsed): Shop expired (>4s), falls through cleanly to Chip still within 25s window
        var at105 = store.GetActiveEntries(999, false, 105.0, true, true, true, true, autoHide, seconds);
        Check(at105.Count == 1 && at105[0].Kind == SelectionShowcaseKind.RelicChoices,
            "Shop auto-hides after custom 4s while Chip remains visible within custom 25s");

        // At t=126 (26s elapsed): Chip also expires (>25s)
        var at126 = store.GetActiveEntries(999, false, 126.0, true, true, true, true, autoHide, seconds);
        Check(at126.Count == 0, "Chip auto-hides cleanly after its custom 25s window");

        // Independent autoHide=false for Chip keeps Chip pinned while Shop still auto-hides
        Func<SelectionShowcaseKind, bool> chipPinned = k => k != SelectionShowcaseKind.RelicChoices;
        var pinnedAt200 = store.GetActiveEntries(999, false, 200.0, true, true, true, true, chipPinned, seconds);
        Check(pinnedAt200.Count == 1 && pinnedAt200[0].Kind == SelectionShowcaseKind.RelicChoices,
            "Disabling Chip auto-hide keeps Chip pinned while Shop still respects auto-hide");
    }

    private static void TestAutoHideSecondsClamping()
    {
        Check(SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(-5) == 1, "Auto-hide seconds clamps low to 1s");
        Check(SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(1) == 1, "Auto-hide seconds accepts 1s");
        Check(SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(15) == 15, "Auto-hide seconds preserves valid value");
        Check(SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(120) == 60, "Auto-hide seconds clamps high to 60s");
    }

    private static int Seen(SelectionShowcaseStore store, double now) =>
        store.GetActiveEntries(999, false, now, true, true, true, true, true, 10.0).Count;

    private static void TestClosedStaysClosed()
    {
        // Every new offer of the same round belongs to what has been closed.
        var store = new SelectionShowcaseStore();
        var chips = store.RecordRelicOffer(3, 505, "Bot5", "阿兰娜", 3, new[] { 60001, 60002, 60003 }, false, 100.0);
        store.Dismiss(chips.SequenceId);
        store.RecordRelicOffer(3, 505, "Bot5", "阿兰娜", 3, new[] { 60004, 60005, 60006 }, true, 101.0);
        Check(Seen(store, 101.5) == 0, "Drawing other chips does not bring a closed offer back");
        store.RecordRelicSelection(505, 60005, isReroll: false, realNow: 102.0);
        Check(Seen(store, 102.5) == 0, "Neither does the choice itself");
        store.RecordRelicOffer(6, 505, "Bot5", "阿兰娜", 3, new[] { 60007, 60008, 60009 }, false, 200.0);
        Check(Seen(store, 200.5) == 1, "The next time it is there again");

        // What the same player had before must not come out from behind the one that was closed.
        store = new SelectionShowcaseStore();
        var first = store.RecordShopOffer(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, null, 4, 0, 100.0);
        store.RecordShopBuy(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, new int[0], null, "", true, 101.0);
        var second = store.RecordRelicOffer(4, 303, "队友三楼", "邦妮", 3, new[] { 60001, 60002, 60003 }, false, 102.0);
        var other = store.RecordRelicOffer(4, 404, "队友四楼", "小叮", 4, new[] { 60004, 60005, 60006 }, false, 102.0);
        store.Dismiss(second.SequenceId);
        Check(first.IsDismissed && second.IsDismissed && !other.IsDismissed, "Closing one also closes what the same player had before, and nothing of the others");
    }

    private static void TestLeavingWithoutChoosing()
    {
        var store = new SelectionShowcaseStore();
        var cards = store.RecordSkillCardOffer(2, 101, "队友一楼", "艾玛", 1, 0, "", 30802, new[] { 30010, 30012, 30013 }, 100.0);
        store.RecordSkillCardSelection(101, 0, 103.0);
        Check(!cards.IsPending && cards.FinalizedRealTime == 103.0 && cards.SelectedCount == 0, "Leaving Emma's cards ends the offer without a choice");
    }

    private static void TestClosedBeforeAnybodySawIt()
    {
        // Two players at once, of whom only the later one is shown.
        var store = new SelectionShowcaseStore();
        var shop = store.RecordShopOffer(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, null, 4, 0, 100.0);
        var cards = store.RecordSkillCardOffer(4, 101, "队友一楼", "艾玛", 1, 0, "", 30802, new[] { 30010, 30012, 30013 }, 101.0);
        store.DismissMany(new[] { cards.SequenceId });
        Check(Seen(store, 101.5) == 0, "Closing what is there does not bring out what lies behind it");
        store.RecordShopBuy(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, new[] { 0 }, null, "", false, 103.0);
        Check(Seen(store, 103.5) == 1 && !shop.IsDismissed, "It comes out as soon as that player buys something");
        store.DismissMany(new[] { shop.SequenceId });
        store.RecordShopBuy(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, new[] { 1 }, null, "", false, 104.0);
        Check(Seen(store, 104.5) == 0, "Once it has been seen and closed it stays closed");
    }

    private static void TestAnEndThatWasMissed()
    {
        var store = new SelectionShowcaseStore();
        var first = store.RecordRelicOffer(3, 505, "Bot5", "阿兰娜", 3, new[] { 60001, 60002, 60003 }, false, 100.0);
        store.Dismiss(first.SequenceId);
        double late = 100.0 + SelectionShowcaseStore.PendingStaleTimeoutSeconds + 1.0;
        var second = store.RecordRelicOffer(3, 505, "Bot5", "阿兰娜", 3, new[] { 60004, 60005, 60006 }, false, late);
        Check(second.SequenceId != first.SequenceId && Seen(store, late + .5) == 1, "What was closed long ago does not hide the next offer");

        Check(SelectionShowcaseStore.LeavesShop(null) && SelectionShowcaseStore.LeavesShop(new int[0]), "Buying nothing is how a shop is left");
        Check(!SelectionShowcaseStore.LeavesShop(new[] { 0 }), "The first card on the shelf is a card");
    }

    private static void TestWhoWasPaidFor()
    {
        var store = new SelectionShowcaseStore();
        var shop = store.RecordShopOffer(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, null, 4, 0, 100.0);
        store.RecordShopBuy(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, new[] { 0 }, null, "", false, 101.0, 303);
        Check(shop.AssistPlayerId == 0, "Buying for oneself is not a transfer");
        store.RecordShopBuy(4, 303, "队友三楼", "邦妮", 3, "PVE商店", new[] { 10011, 20015 }, new int[0], null, "队友四楼", true, 102.0, 404);
        Check(shop.AssistPlayerId == 404 && !shop.IsPending, "Who got the money is known after the shop has closed");
    }

    private static void TestSelfVendorPreviewPolicy()
    {
        var store = new SelectionShowcaseStore();
        // Teammate recently finished a PVE shop (still inside auto-hide window)
        store.RecordShopOffer(4, 202, "队友乙", "小叮", 3, "PVE商店",
            new[] { 10001, 10002 }, new[] { false, false }, 4, 0, 95.0);
        store.RecordShopBuy(4, 202, "队友乙", "小叮", 3, "PVE商店",
            new[] { 10001, 10002 }, new[] { 0 }, new[] { true, false }, "", true, 98.0);

        // Local player (999) opens own PVE shop — must STILL be suppressed even when selfVendorEnabled=true
        store.RecordShopOffer(4, 999, "本机玩家", "邦妮", 1, "PVE商店",
            new[] { 10005, 10006 }, new[] { false, false }, 4, 0, 99.0);
        var ownPve = store.GetActiveEntries(999, false, 99.5, true, true, true, true, true, 10.0, selfVendorEnabled: true);
        Check(ownPve.Count == 1 && ownPve[0].PlayerId == 202,
            "Local player's own PVE shop is never surfaced even when selfVendorEnabled=true");

        // Local player (999) enters Ghost Alley candy vending machine (贩卖机)
        var vendorOffer = store.RecordShopOffer(4, 999, "本机玩家", "邦妮", 1, "贩卖机",
            new[] { 20088 }, null, unitPrice: 5, freeCardCount: 0, realNow: 100.0);
        Check(vendorOffer != null && vendorOffer.UnitPrice == 5 && SelectionShowcaseStore.IsVendorShopEntry(vendorOffer),
            "Self candy vendor offer records cardId & gold price cleanly");

        // With selfVendorEnabled=true, local player immediately sees the hidden candy card EVEN if teammate shopEnabled=false!
        var selfVisible = store.GetActiveEntries(999, false, 101.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: false, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: true);
        Check(selfVisible.Count == 1 && selfVisible[0] == vendorOffer && selfVisible[0].ItemIds[0] == 20088,
            "Self candy vendor card is visible while pending even when teammate shop popup toggle is off");

        // With selfVendorEnabled=false, self candy vendor is hidden (falls back to teammate entry if enabled)
        var selfHidden = store.GetActiveEntries(999, false, 101.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: false, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false);
        Check(selfHidden.Count == 0, "Disabling selfVendorEnabled suppresses local player's candy vendor preview");

        // Once local player clicks Buy or Cancel (VendorBuyCardS2C -> IsPending=false), self preview closes immediately (no 10s linger)
        store.RecordVendorResult(999, isBuy: true, realNow: 103.0);
        var afterBuy = store.GetActiveEntries(999, false, 103.5,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: false, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: true);
        Check(afterBuy.Count == 0, "Self candy vendor preview closes immediately after VendorBuyCardS2C without lingering");

        // Teammate candy vendor still works normally & stays visible during auto-hide countdown after finalize
        var mateVendor = store.RecordShopOffer(5, 303, "猫的幸运仪式", "二阶堂梦罗", 4, "贩卖机",
            new[] { 20089 }, null, unitPrice: 5, freeCardCount: 0, realNow: 120.0);
        store.RecordVendorResult(303, isBuy: true, realNow: 122.0);
        var mateAfterBuy = store.GetActiveEntries(999, false, 125.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: true, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false);
        Check(mateAfterBuy.Count == 1 && mateAfterBuy[0] == mateVendor && mateAfterBuy[0].SelectedSlots[0],
            "Teammate candy vendor continues showing bought highlight during auto-hide window");
    }

    private static void TestPlantBuildShopFlowAndPoolPolicy()
    {
        var store = new SelectionShowcaseStore();
        int[] pool = { 21026, 21027, 21028, 21029, 21030, 21031 };

        // 1. Local player (999) opens Forest Autumn plant building shop prompt (5399)
        var prompt = store.RecordPlantShopPrompt(3, 999, "本机玩家", "邦妮", 1, pool, unitPrice: 6, candidateCount: 3, realNow: 200.0);
        Check(prompt != null && SelectionShowcaseStore.IsPlantShopPromptEntry(prompt) && prompt.UnitPrice == 6 && prompt.CandidateCount == 3,
            "Plant building shop prompt records pool, gold cost, and candidate count");

        // Visible to self when selfBuildShopEnabled=true even when teammate shopEnabled=false
        var selfPool = store.GetActiveEntries(999, false, 201.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: false, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false, selfBuildShopEnabled: true);
        Check(selfPool.Count == 1 && selfPool[0] == prompt && selfPool[0].ItemIds.Length == 6,
            "Self sees 6-card purchasable plant building pool while LandBuildShopWindow is pending");

        // Hidden when selfBuildShopEnabled=false
        var selfPoolOff = store.GetActiveEntries(999, false, 201.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: true, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: true, selfBuildShopEnabled: false);
        Check(selfPoolOff.Count == 0, "Disabling selfBuildShopEnabled hides self plant building pool");

        // Never shown to other players (teammate 888 must NOT see 999's static 6-card pool!)
        var mateViewingPrompt = store.GetActiveEntries(888, false, 201.0,
            emmaEnabled: true, fannyEnabled: true, shopEnabled: true, chipEnabled: true,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: true, selfBuildShopEnabled: true);
        Check(mateViewingPrompt.Count == 0, "Static 6-card plant building pool never pops on teammates' screens");

        // Local player clicks Buy (BuyPlantS2C 5400 -> prompt closes immediately without lingering)
        store.RecordPlantShopPromptResult(999, isBuy: true, realNow: 202.0);
        var afterPay = store.GetActiveEntries(999, false, 202.5,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: false, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false, selfBuildShopEnabled: true);
        Check(afterPay.Count == 0, "Self plant shop pool closes immediately on BuyPlantS2C");

        // 2. Server then sends 5401 SelectPlantCardC2S (actual 3-choose-1 rolled plant cards)
        var offer3 = store.RecordShopOffer(3, 999, "本机玩家", "邦妮", 1, "植物商店",
            new[] { 21026, 21029, 21031 }, null, unitPrice: 6, freeCardCount: 0, realNow: 203.0);

        // Self must NOT get duplicate overlay over native ChooseRoundCardWindow
        var selfDuringPick = store.GetActiveEntries(999, false, 203.5,
            emmaEnabled: true, fannyEnabled: true, shopEnabled: true, chipEnabled: true,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: true, selfBuildShopEnabled: true);
        Check(selfDuringPick.Count == 0, "Self 5401 3-choose-1 plant cards never overlap native ChooseRoundCardWindow");

        // Teammate (888) DOES see the 3 rolled plant cards while 999 is choosing, and sees highlight after 5402!
        var mateDuringPick = store.GetActiveEntries(888, false, 203.5,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: true, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false, selfBuildShopEnabled: false);
        Check(mateDuringPick.Count == 1 && mateDuringPick[0] == offer3 && mateDuringPick[0].IsPending,
            "Teammate sees player's 5401 3-choose-1 plant building cards live");

        store.RecordPlantCardSelection(999, 21029, realNow: 205.0);
        var mateAfterPick = store.GetActiveEntries(888, false, 207.0,
            emmaEnabled: false, fannyEnabled: false, shopEnabled: true, chipEnabled: false,
            autoHide: true, autoHideSeconds: 10.0, selfVendorEnabled: false, selfBuildShopEnabled: false);
        Check(mateAfterPick.Count == 1 && !mateAfterPick[0].IsPending && !mateAfterPick[0].SelectedSlots[0] && mateAfterPick[0].SelectedSlots[1] && !mateAfterPick[0].SelectedSlots[2],
            "5402 SelectPlantCardS2C highlights exact chosen plant card (招财树) for teammates");
    }
}
