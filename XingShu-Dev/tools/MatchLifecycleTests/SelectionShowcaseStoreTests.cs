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
}
