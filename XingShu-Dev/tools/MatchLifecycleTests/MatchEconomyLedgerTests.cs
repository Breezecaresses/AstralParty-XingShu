using System;
using XingShuRuntime.MatchPort;

class MatchEconomyLedgerTests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS " + name);
    }

    static void Main()
    {
        var ledger = new MatchEconomyLedger();
        ledger.Reset(9001, 123456);
        ledger.OnRoundStart(2);

        // 1. PVE shop offer + real-game 0-based slot index BuyCards + Alreadys dedup
        // Reproduces real bug where BuyCards=[1, 3] previously leaked as "卡牌#1", "卡牌#3" AND double-counted!
        ledger.OnShopOffer(2, 101, "喻爵", "邦妮", "PVE商店",
            new[] { 10011, 20015, 10002, 20022 },
            new[] { false, false, false, false },
            10.0, cardUnitPrice: 4, freeCardCount: 1);
        // Packet A: BuyCards carries 0-based slot indices [1, 3], Alreadys already updated
        ledger.OnShopBuy(2, 101, "喻爵", "邦妮", "PVE商店",
            new[] { 10011, 20015, 10002, 20022 },
            new[] { 1, 3 }, 102,
            new[] { false, true, false, true }, false, 11.0);
        // Packet B: Close packet repeating Alreadys & BuyCards=[1, 3] must NOT leak Card#1/#3 or double-count!
        ledger.OnShopBuy(2, 101, "喻爵", "邦妮", "PVE商店",
            new[] { 10011, 20015, 10002, 20022 },
            new[] { 1, 3 }, 0,
            new[] { false, true, false, true }, true, 12.0);

        var snaps = ledger.GetPlayerSnapshots();
        Check(snaps.Count == 1 && snaps[0].TotalBoughtCards == 2 && snaps[0].TotalShopVisits == 1,
            "0-based slot index BuyCards deduplicates cleanly to 2 real cards with zero Card#1/#3 leak");
        Check(snaps[0].BoughtCardIds.Contains(20015) && snaps[0].BoughtCardIds.Contains(20022)
            && !snaps[0].BoughtCardIds.Contains(1) && !snaps[0].BoughtCardIds.Contains(3),
            "bought cards contain real IDs 20015 & 20022 only");
        Check(snaps[0].ActiveShopVisit == null, "closing shop clears active offer");

        var shopHist = ledger.GetFilteredHistory(101, 1, true);
        Check(shopHist.Count == 1 && shopHist[0].ShopVisit.CardUnitPrice == 4 && shopHist[0].ShopVisit.FreeCardCount == 1,
            "shop unit price and free card count preserved");
        var unbought = shopHist[0].ShopVisit.GetUnboughtCardIds();
        Check(unbought.Length == 2 && unbought[0] == 10011 && unbought[1] == 10002,
            "unbought shelf returns strictly remaining unbought cards [10011, 10002]");

        // 1b. BuyCards slot index arriving BEFORE Alreadys is set
        ledger.OnShopOffer(3, 103, "小八", "梅加斯", "PVE商店",
            new[] { 10001, 10002, 10003, 10004 },
            new[] { false, false, false, false }, 15.0);
        ledger.OnShopBuy(3, 103, "小八", "梅加斯", "PVE商店",
            new[] { 10001, 10002, 10003, 10004 },
            new[] { 0, 2 }, 0,
            new[] { false, false, false, false }, false, 16.0);
        ledger.OnShopBuy(3, 103, "小八", "梅加斯", "PVE商店",
            new[] { 10001, 10002, 10003, 10004 },
            new int[0], 0,
            new[] { true, false, true, false }, true, 17.0);
        var p103 = ledger.GetPlayerSnapshots().Find(x => x.PlayerId == 103);
        Check(p103 != null && p103.TotalBoughtCards == 2 && p103.BoughtCardIds[0] == 10001 && p103.BoughtCardIds[1] == 10003,
            "slot index before alreadys resolves and deduplicates to [10001, 10003]");

        // 2. Relic 3-choice grouped 4-reroll session (matches user reference card: 第 1 次..第 4 次 + 最终轮候选 + 最终选定)
        ledger.UpsertPlayerMeta(102, "油猫饼", "苍鲤", null, seatIndex: 4);
        ledger.OnRelicOffer(3, 102, "油猫饼", "苍鲤", new[] { 50001, 50002, 50003 }, false, 20.0);
        var pendingSnaps = ledger.GetPlayerSnapshots();
        var pB = pendingSnaps.Find(x => x.PlayerId == 102);
        Check(pB != null && pB.SeatIndex == 4 && pB.ActiveRelicChoice != null && pB.ActiveRelicChoice.IsPending,
            "pending relic offer visible live with seat 4");

        // Reroll 1 -> 2 -> 3 -> 4 (both via OnRelicSelect(isReroll=true)+OnRelicOffer AND direct OnRelicOffer(isReroll=true))
        ledger.OnRelicSelect(3, 102, "油猫饼", "苍鲤", 0, true, 21.0);
        ledger.OnRelicOffer(3, 102, "油猫饼", "苍鲤", new[] { 50004, 50005, 50006 }, true, 21.5);
        ledger.OnRelicSelect(3, 102, "油猫饼", "苍鲤", 0, true, 22.0);
        ledger.OnRelicOffer(3, 102, "油猫饼", "苍鲤", new[] { 50007, 50008, 50009 }, true, 22.5);
        ledger.OnRelicOffer(3, 102, "油猫饼", "苍鲤", new[] { 50010, 50011, 50012 }, true, 23.0);
        ledger.OnRelicSelect(3, 102, "油猫饼", "苍鲤", 0, true, 23.5);
        ledger.OnRelicOffer(3, 102, "油猫饼", "苍鲤", new[] { 50020, 50021, 50027 }, true, 24.0);
        ledger.OnRelicSelect(3, 102, "油猫饼", "苍鲤", 50027, false, 24.5);

        var chipOnly = ledger.GetFilteredHistory(0, 2, true);
        Check(chipOnly.Count == 1, "4 rerolls + final pick consolidate into 1 grouped RelicChoiceRecord");
        var grouped = chipOnly[0].RelicChoice;
        Check(grouped.SeatIndex == 4 && grouped.RerollHistory.Count == 4
            && grouped.RerollHistory[0][0] == 50001 && grouped.RerollHistory[3][0] == 50010
            && grouped.OfferedRelicIds.Length == 3 && grouped.ChosenRelicId == 50027
            && grouped.UnchosenRelicIds.Length == 2,
            "grouped record preserves all 4 reroll offers + final 3-choice + chosen chip");

        // 2b. Genuine skip without reroll keeps OfferedRelicIds without duplicating into RerollHistory
        ledger.OnRelicOffer(4, 103, "小八", "梅加斯", new[] { 50031, 50032, 50033 }, false, 26.0);
        ledger.OnRelicSelect(4, 103, "小八", "梅加斯", 0, false, 26.5);
        var chip103 = ledger.GetFilteredHistory(103, 2, true);
        Check(chip103.Count == 1 && chip103[0].RelicChoice.RerollHistory.Count == 0
            && chip103[0].RelicChoice.OfferedRelicIds.Length == 3 && chip103[0].RelicChoice.ChosenRelicId == 0,
            "genuine skip preserves final offer cleanly with 0 reroll history");

        // 3. Vendor offer & skip
        ledger.OnVendorOffer(4, 101, "喻爵", "邦妮", 20099, 30.0);
        ledger.OnVendorResult(4, 101, "喻爵", "邦妮", false, 31.0);
        var shopOnly = ledger.GetFilteredHistory(101, 1, true);
        Check(shopOnly.Count == 2 && shopOnly[0].ShopVisit.ShopKind == "流浪商人" && shopOnly[0].ShopVisit.BoughtCardIds.Count == 0,
            "vendor skip recorded with offered card and 0 bought");

        // 4. MatchEconomyPreferences: vivid defaults, bold font, seat floor, inline offer/shelf formatting, custom hex
        MatchEconomyPreferences.ResetAllCustomizationDefaults();
        Check(MatchEconomyPreferences.GetChipColorHex(1) == "#58B8FF", "default vivid blue chip color");
        Check(MatchEconomyPreferences.GetChipColorHex(2) == "#D56BFF", "default vivid purple chip color");
        Check(MatchEconomyPreferences.GetChipColorHex(3) == "#FFAA2B", "default vivid gold chip color");
        Check(MatchEconomyPreferences.ChipBoldFont, "chip bold font enabled by default");
        Check(MatchEconomyPreferences.FormatSeatFloor(1) == "【一楼】" && MatchEconomyPreferences.FormatSeatFloor(4) == "【四楼】",
            "seat floor labels map 1..4 correctly");

        Check(MatchEconomyPreferences.SetChipColorHex(3, "ff6600") && MatchEconomyPreferences.GetChipColorHex(3) == "#FF6600",
            "custom hex color normalizes and saves");
        Check(!MatchEconomyPreferences.SetChipColorHex(3, "not-a-color") && MatchEconomyPreferences.GetChipColorHex(3) == "#FF6600",
            "invalid hex color safely rejected");

        Func<int, string> chipName = id => id == 1 ? "医疗箱-紧急治疗" : (id == 2 ? "友情徽章" : "金色飞星");
        Func<int, int> chipQ = id => id; // 1=Blue, 2=Purple, 3=Orange
        string coloredGoldBold = MatchEconomyPreferences.FormatChipRichText(3, chipName, chipQ, _ => "标记");
        Check(coloredGoldBold == "<color=#FF6600><b>金色飞星</b></color>", "chip renders bold in custom rarity color");

        string offerLine = MatchEconomyPreferences.FormatChipOfferLine(new[] { 2, 1, 3 }, 1, chipName, chipQ, _ => "");
        Check(offerLine == "<color=#D56BFF><b>友情徽章</b></color>、<color=#58B8FF><b>★医疗箱-紧急治疗(已选)</b></color>、<color=#FF6600><b>金色飞星</b></color>",
            "chip offer line highlights chosen chip inline with star and (已选)");

        MatchEconomyPreferences.ChipBoldFont = false;
        MatchEconomyPreferences.ChipShowQualityBadge = true;
        MatchEconomyPreferences.ChipShowKeyword = true;
        string badged = MatchEconomyPreferences.FormatChipRichText(3, chipName, chipQ, _ => "标记");
        Check(badged == "<color=#FF6600>[金]金色飞星(标记)</color>", "chip respects non-bold, badge, and keyword customization");

        var sorted = MatchEconomyPreferences.SortRelicIdsByQuality(new[] { 1, 2, 3, 1 }, chipQ);
        Check(sorted[0] == 3 && sorted[1] == 2 && sorted[2] == 1 && sorted[3] == 1,
            "chips sort stably descending Gold -> Purple -> Blue");

        string cardAgg = MatchEconomyPreferences.FormatCardListRichText(
            new[] { 10001, 10002, 10001 }, true, false,
            id => id == 10001 ? "加急加快" : "暗影突袭",
            id => id == 10001 ? 3 : 1,
            id => id == 10001 ? 1 : 2);
        Check(cardAgg == "<color=#4ADE80>加急加快(1)×2</color>、<color=#FB7185>暗影突袭(2)</color>",
            "cards aggregate cleanly with type colors and cost");

        string shelfLine = MatchEconomyPreferences.FormatShopShelfLine(
            new[] { 10011, 20015, 10002 },
            new[] { 1 },
            new[] { 20015 },
            id => id == 10011 ? "对怪激光" : (id == 20015 ? "加急加快" : "防御(中)"),
            id => id == 20015 ? 3 : 1,
            id => 1);
        Check(shelfLine == "<color=#94A3B8>对怪激光(1)</color>、<color=#4ADE80><b>★加急加快(1)(已购)</b></color>、<color=#94A3B8>防御(中)(1)</color>",
            "shop shelf highlights bought slot inline with star and (已购) while dimming unbought");

        MatchEconomyPreferences.ResetAllCustomizationDefaults();
        Check(MatchEconomyPreferences.GetChipColorHex(3) == "#FFAA2B" && MatchEconomyPreferences.ChipBoldFont && !MatchEconomyPreferences.ChipShowQualityBadge,
            "reset defaults restores all chip/shop customizations");
    }
}
