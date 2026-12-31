using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class PlayerStarBuffTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            _failed++;
            Console.WriteLine("FAIL: " + message);
        }
    }

    private static int Main()
    {
        // 1. Extra Move Speed policy tests
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(2, 0, true, 0, 0, 0) == 2, "star move +2 resolves to +2");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(5, 2, true, 0, 0, 0) == 3, "add 5 minus 2 resolves to +3");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(0, 3, true, 0, 0, 0) == -3, "slow -3 resolves to -3");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(0, 0, true, 2, 1, 0) == 0, "server reset to 0 overrides stale reconnect fallback");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(0, 0, false, 2, 1, 0) == 3, "reconnect fallback sums AdditionAttrs + AppendMovePoint");

        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(2) == "[color=#7CFF9B]移速+2[/color]", "format +2 token");
        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(-1) == "[color=#FF8DA1]移速-1[/color]", "format -1 token");
        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(0) == "", "format 0 returns empty");
        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(0, 4) == "移速[color=#82D8FF]+4[/color]", "temp +4 displays in light blue #82D8FF");
        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(-1, 4) == "移速[color=#FF8DA1]-1[/color][color=#82D8FF]+4[/color]", "permanent -1 + temp +4 keeps both colors");
        Check(PlayerCombatStatusPolicy.FormatMoveSpeedToken(2, 3) == "移速[color=#7CFF9B]+2[/color][color=#82D8FF]+3[/color]", "permanent +2 + temp +3 keeps both colors");

        // 1b. The server counts every state in. Another source that goes away must not look like one not counted yet.
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(2, 0, true, 5, 0, 0) == 2, "a state that is there is not added again");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(0, 0, false, -1, 0, 0) == -1, "fewer steps are shown after reconnecting, too");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(0, 0, false, 5, 0, 0, 3) == 8, "after reconnecting the stars are added as well");

        // 1c. Final ATK/DEF single-value display + PVE star-upgrade base move speed
        string adBuffed = PlayerCombatStatusPolicy.FormatAtkDefTokens(1, 10, 0, 2);
        Check(adBuffed == "攻[color=#82D8FF]10[/color] 防[color=#82D8FF]2[/color]", "formats single final buffed ATK/DEF without parentheses");
        string adBase = PlayerCombatStatusPolicy.FormatAtkDefTokens(2, 2, 1, 1);
        Check(adBase == "攻[color=#FF9E7D]2[/color] 防[color=#9EC8FF]1[/color]", "formats single base ATK/DEF cleanly");

        int reqStar, pveMv;
        Check(PlayerCombatStatusPolicy.TryParsePveStarMoveBonus("达到1星时攻击力+1、移动速度+1", 3, out reqStar, out pveMv) && reqStar == 1 && pveMv == 1, "parses Molly Lv1 1-star +1 move");
        Check(PlayerCombatStatusPolicy.TryParsePveStarMoveBonus("达到3星时攻击力+1、移动速度+2", 3, out reqStar, out pveMv) && reqStar == 3 && pveMv == 2, "parses Molly Lv4 3-star +2 move");
        Check(!PlayerCombatStatusPolicy.TryParsePveStarMoveBonus("达到3星时攻击力+1、移动速度+2", 2, out reqStar, out pveMv), "skips 3-star move bonus when hero is only 2 stars");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(2, 0, true, 0, 0, 0, 3) == 5, "combines Molly 3-star +3 with +2 chip into +5");
        Check(PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(6, 1, true, 0, 0, 0, 3) == 8, "combines PVE star +3 with what the server says");

        // 2. Buff classification tests
        Check(PlayerStarBuffPolicy.ClassifyBuff(21026, 1, false, false, "疾行", "移动速度+3") == StarBuffCategory.Move, "疾行 classified as Move");
        Check(PlayerStarBuffPolicy.ClassifyBuff(9001, 1, false, false, "迟缓", "移动速度-2") == StarBuffCategory.Move, "减速 classified as Move");
        Check(PlayerStarBuffPolicy.ClassifyBuff(9002, 1, true, false, "剧毒", "每回合失去1点生命") == StarBuffCategory.Debuff, "poison tag classified as Debuff");
        Check(PlayerStarBuffPolicy.ClassifyBuff(10004, 1, false, true, "治愈", "回合开始回复") == StarBuffCategory.Hero, "property buff classified as Hero");
        Check(PlayerStarBuffPolicy.ClassifyBuff(1221202, 2, false, false, "精准打击", "轨道轰炸伤害+1") == StarBuffCategory.Hero, "Mark buff classified as Hero");
        Check(PlayerStarBuffPolicy.ClassifyBuff(5001, 4, false, false, "狂暴", "攻击力+2") == StarBuffCategory.Combat, "Battle buff classified as Combat");
        Check(PlayerStarBuffPolicy.ClassifyBuff(6001, 5, false, false, "购物狂", "商店折扣") == StarBuffCategory.Event, "Event buff classified as Event");
        Check(PlayerStarBuffPolicy.ClassifyBuff(7001, 1, false, false, "神秘印章", "未知效果") == StarBuffCategory.Other, "unknown normal buff classified as Other");
        Check(PlayerStarBuffPolicy.ClassifyBuff(2100501, 1, false, false, "岿然不动", "防御力+6") == StarBuffCategory.Combat, "state of a card is not one of a hero");
        Check(PlayerStarBuffPolicy.ClassifyBuff(3020201, 5, false, false, "红温", "攻击力+5") == StarBuffCategory.Combat, "an event that makes stronger");
        Check(PlayerStarBuffPolicy.ClassifyBuff(3020801, 5, false, false, "金钱炸弹", "") == StarBuffCategory.Event, "an event with the number of a hero");
        Check(PlayerStarBuffPolicy.ClassifyBuff(3000601, 5, false, false, "致命病毒", "自身回合开始时，受到1点伤害") == StarBuffCategory.Debuff, "virus is bad");
        Check(PlayerStarBuffPolicy.ClassifyBuff(4000401, 1, false, false, "霉运", "下次受到伤害+2") == StarBuffCategory.Debuff, "bad luck is bad");
        Check(PlayerStarBuffPolicy.ClassifyBuff(5003701, 1, false, false, "诅咒之剑计数", "诅咒之剑-击倒数量") == StarBuffCategory.Other, "a counter is no curse");
        Check(PlayerStarBuffPolicy.ClassifyBuff(1251201, 1, false, false, "精密技巧", "每层使自身攻击力+2") == StarBuffCategory.Hero, "state of a hero");

        // 3. Filter & tri-state override tests
        var dis = new HashSet<int> { 5001 };
        var en = new HashSet<int> { 9002 };
        Check(PlayerStarBuffPolicy.ShouldShowBuff(21026, StarBuffCategory.Move, true, false, false, false, false, false, dis, en), "enabled Move category shows buff");
        Check(!PlayerStarBuffPolicy.ShouldShowBuff(5001, StarBuffCategory.Combat, true, true, true, true, true, true, dis, en), "explicit disabled override hides buff even if category on");
        Check(PlayerStarBuffPolicy.ShouldShowBuff(9002, StarBuffCategory.Debuff, false, false, false, false, false, false, dis, en), "explicit enabled override shows buff even if category off");

        // 4. ID set serialization round-trip
        var parsed = PlayerStarBuffPolicy.ParseIdSet(" 10004, abc, 21026; -5, 10004 , 9001 ");
        Check(parsed.Count == 3 && parsed.Contains(10004) && parsed.Contains(21026) && parsed.Contains(9001), "ParseIdSet filters invalid and deduplicates");
        Check(PlayerStarBuffPolicy.SerializeIdSet(parsed) == "9001,10004,21026", "SerializeIdSet sorts ascending");

        // 4b. States that read the same share a line
        Check(string.Join(",", PlayerStarBuffPolicy.FirstAlike(new[] { "a", "b", "a", null, "", "b", "a" })) == "0,1,0,3,3,1,0", "each finds the first one that says the same");
        Check(PlayerStarBuffPolicy.FirstAlike(new string[0]).Length == 0, "nothing to compare");

        // 5. Key chips of the left player panel
        Check(PlayerKeyChipPolicy.Parse("").SetEquals(PlayerKeyChipPolicy.Recommended) && PlayerKeyChipPolicy.Parse(null).Count == 10, "nothing saved means the recommended chips");
        Check(PlayerKeyChipPolicy.Parse("0").Count == 0, "a saved 0 means no chip at all");
        Check(PlayerKeyChipPolicy.Serialize(new HashSet<int>()) == "0", "no chip is saved as 0");
        Check(PlayerKeyChipPolicy.Serialize(new HashSet<int>(PlayerKeyChipPolicy.Recommended)) == "", "the recommended chips are saved as nothing");
        var picked = new HashSet<int> { 50010, 50001 };
        Check(PlayerKeyChipPolicy.Parse(PlayerKeyChipPolicy.Serialize(picked)).SetEquals(picked), "picked chips survive saving");
        Check(PlayerKeyChipPolicy.Parse("").Contains(50010) && PlayerKeyChipPolicy.Parse("").Contains(50011), "both knives count, the purple and the gold one");

        var facts = new ChipFacts { Hp = 10, MostHp = 10, Gold = 20, Salary = 3, Energy = 5, Crime = 0 };
        Check(PlayerKeyChipPolicy.Works(50010, facts) && PlayerKeyChipPolicy.Works(50011, facts), "the knives work with full health");
        Check(!PlayerKeyChipPolicy.Works(50024, facts) && !PlayerKeyChipPolicy.Works(50082, facts), "adrenaline and whetstone do not work with full health");
        Check(!PlayerKeyChipPolicy.Works(50043, facts), "20 coins are not more than 20");
        Check(!PlayerKeyChipPolicy.Works(50086, facts) && !PlayerKeyChipPolicy.Works(50084, facts) && PlayerKeyChipPolicy.Works(50089, facts), "5 layers of energy are enough for the core only");
        facts.Hp = 5; facts.Gold = 21; facts.Energy = 6;
        Check(!PlayerKeyChipPolicy.Works(50010, facts) && PlayerKeyChipPolicy.Works(50024, facts), "half of the health turns the knives off and adrenaline on");
        Check(PlayerKeyChipPolicy.Works(50043, facts) && PlayerKeyChipPolicy.Works(50086, facts), "21 coins and 6 layers of energy are enough");
        facts.Hp = 6;
        Check(!PlayerKeyChipPolicy.Works(50024, facts), "6 of 10 is more than half");
        facts.Hp = 5; facts.MostHp = 11;
        Check(PlayerKeyChipPolicy.Works(50082, facts), "5 of 11 is less than half");
        facts.Hp = 0;
        Check(!PlayerKeyChipPolicy.Works(50024, facts) && !PlayerKeyChipPolicy.Works(50010, facts), "nothing works for a knocked out player");
        facts = new ChipFacts { Hp = 5, MostHp = 10, Refit = 1, Mind = 2 };
        Check(!PlayerKeyChipPolicy.Works(50062, facts) && !PlayerKeyChipPolicy.Works(50072, facts), "too few layers of 改造 and 心智 leave their chips gray");
        Check(!PlayerKeyChipPolicy.Works(50038, facts) && !PlayerKeyChipPolicy.Works(50068, facts), "without a curse or a bond so are the two that ask for one");
        facts.Refit = 2;
        facts.Mind = 3;
        facts.Parted = 1;
        Check(PlayerKeyChipPolicy.Works(50068, facts), "a broken bond has left something that stays");
        facts.Parted = 0;
        facts.Cursed = facts.Bound = 1;
        Check(PlayerKeyChipPolicy.Works(50062, facts) && PlayerKeyChipPolicy.Works(50072, facts) && PlayerKeyChipPolicy.Works(50038, facts)
            && PlayerKeyChipPolicy.Works(50068, facts), "with them all four work");
        foreach (int id in new[] { 50010, 50013, 50024, 50038, 50043, 50062, 50068, 50072, 50082, 50084, 50086, 50089, 50091, 50092 })
            Check(PlayerKeyChipPolicy.Works(id, ChipFacts.Unknown), "what cannot be read does not turn a chip gray: " + id);
        Check(!PlayerKeyChipPolicy.Works(PlayerKeyChipPolicy.Broken, ChipFacts.Unknown) && PlayerKeyChipPolicy.Works(50001, facts), "the broken watch never works, a chip without a condition always does");

        var chips = new List<int> { 50001, 50078, 50060, 50011, 50010 };
        chips.Sort((a, b) => PlayerKeyChipPolicy.Compare(a, a == 50060 ? 3 : 1, b, b == 50060 ? 3 : 1));
        Check(string.Join(",", chips) == "50010,50011,50078,50060,50001", "recommended chips come first, then by quality and number");

        // 6. Hero active skill CD resolution & round projection tests
        Check(PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(true, 2, true, 1, true, 0) == 2, "local player uses Property.activeSkillCD even when SkillCD is 0");
        Check(PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(false, 0, true, 1, true, 0) == 1, "teammate ignores Property.activeSkillCD==0 and uses tracked CD 1/3");
        Check(PlayerCombatStatusPolicy.ResolveHeroActiveSkillCd(false, 0, false, -1, true, 2) == 2, "teammate falls back to authoritative PVE SkillCD before ledger entry arrives");
        Check(PlayerCombatStatusPolicy.ProjectRoundCooldown(3, 6, 8) == 1, "round projection decrements 3 -> 1 across 2 rounds");
        Check(PlayerCombatStatusPolicy.ProjectRoundCooldown(1, 6, 9) == 0, "round projection floors at 0");
        Check(!PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(false, 0, true, 2), "PVP masked 0 does not overwrite tracked active CD");
        Check(!PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(false, 0, false, -1), "PVP masked 0 does not turn an unknown skill into a ready one");
        Check(PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(false, 2, false, -1), "a number above 0 counts in PVP as well");
        Check(PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(false, 0, true, 0), "PVP 0 agrees with a skill that is known to be ready");
        Check(PlayerCombatStatusPolicy.ShouldAcceptHeroInfoCd(true, 0, true, 2), "PVE authoritative 0 (ready) updates tracked CD");

        Console.WriteLine("PlayerStarBuff & MoveSpeed tests: " + (_checks - _failed) + "/" + _checks + " passed");
        return _failed == 0 ? 0 : 1;
    }
}
