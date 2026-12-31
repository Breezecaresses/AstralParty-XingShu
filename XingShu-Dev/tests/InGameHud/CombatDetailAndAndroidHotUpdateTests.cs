using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

internal static class CombatDetailAndAndroidHotUpdateTests
{
    private static int _passed;

    private static void Assert(bool cond, string label)
    {
        if (!cond) throw new Exception("FAIL: " + label);
        _passed++;
    }

    private static void Describe(CombatUnitSnapshot unit, string text)
    {
        for (int i = 0; i < unit.Buffs.Count; i++)
        {
            CombatBuffSnapshot buff = unit.Buffs[i];
            buff.Desc = text;
            unit.Buffs[i] = buff;
        }
    }

    private static bool TryFindBadge(List<CombatBadgeItem> items, string shortLabel, out CombatBadgeItem found)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].ShortLabel == shortLabel)
            {
                found = items[i];
                return true;
            }
        }
        found = default;
        return false;
    }

    private static void TestCombatDetailPolicy()
    {
        // 1. Parse/serialize excluded buff IDs (supports Chinese/English separators)
        var parsed = CombatDetailHudPolicy.ParseIdSet("10001， 10002;10003；\t10002,abc,-5");
        Assert(parsed.Count == 3 && parsed.Contains(10001) && parsed.Contains(10002) && parsed.Contains(10003), "parse multi-delimiter IDs");
        Assert(CombatDetailHudPolicy.SerializeIdSet(parsed) == "10001,10002,10003", "serialize sorted unique IDs");

        // 2. Moxi with precision stacks, charge >= 6 + airbag (气垫), skill ready, counter, mouse shield
        var moxi = new CombatUnitSnapshot
        {
            PlayerId = 1,
            HeroId = CombatDetailHudPolicy.HeroMoxi,
            DisplayName = "摩西",
            Hp = 8,
            MaxHp = 10,
            Atk = 4,
            Def = 2,
            ActiveSkillCd = 0,
            ActiveSkillName = "精密部署",
            EnergyNum = 7,
            CounterCount = 2,
        };
        moxi.Buffs.Add(new CombatBuffSnapshot { BuffId = CombatDetailHudPolicy.BuffMoxiPrecision, Count = 3, Rounds = 2, Name = "精密技巧", IconKey = "UT_Buff_Moxi" });
        moxi.Buffs.Add(new CombatBuffSnapshot { BuffId = CombatDetailHudPolicy.BuffMouseShieldPve, Count = 1, Rounds = 1, Name = "鼠鼠护盾", IconKey = "UT_Buff_Mouse" });
        moxi.RelicIds.Add(CombatDetailHudPolicy.RelicAirbag);
        moxi.RelicDetails[CombatDetailHudPolicy.RelicAirbag] = new CombatRelicSnapshot
        {
            RelicId = CombatDetailHudPolicy.RelicAirbag,
            Quality = 2,
            Name = "安全气囊",
            IconKey = "UT_Relic_50086",
            Desc = "充能达到6时抵挡致命伤害",
        };
        moxi.RelicIds.Add(CombatDetailHudPolicy.RelicHawkeye);
        moxi.RelicIds.Add(CombatDetailHudPolicy.RelicSwordShield);

        var monster = new CombatUnitSnapshot
        {
            PlayerId = 1001,
            HeroId = 5001,
            IsMonster = true,
            DisplayName = "典狱长",
            Hp = 12,
            MaxHp = 12,
            Atk = 3,
            Def = 1,
            CanCounter = true,
            MarkCount = 2,
        };
        monster.Buffs.Add(new CombatBuffSnapshot { BuffId = CombatDetailHudPolicy.BuffMoxiFlawPve, Count = 1, Rounds = 2, Name = "破绽", IconKey = "UT_Buff_Flaw" });
        monster.Buffs.Add(new CombatBuffSnapshot { BuffId = CombatDetailHudPolicy.BuffLanHaiqingMarkPve, Count = 1, Rounds = 3, Name = "虚弱印记", IconKey = "UT_Buff_Weak" });
        monster.Buffs.Add(new CombatBuffSnapshot { BuffId = 999999, Count = 2, Rounds = 1, RoundUnit = "回合", Name = "活动自定义增益", IconKey = "UT_Buff_Custom" });

        var moxiBadges = CombatDetailHudPolicy.EvaluateSide(moxi, monster, includeRelics: true, includeAllBuffs: true, isChallengePhase: true);
        Assert(TryFindBadge(moxiBadges, "鼠盾", out var bShield) && bShield.Kind == CombatBadgeKind.Buff && bShield.Tone == CombatTagTone.Green && bShield.RoundText == "1", "mouse shield buff icon");
        Assert(TryFindBadge(moxiBadges, "气垫✓", out var bAirbag) && bAirbag.Kind == CombatBadgeKind.Relic && bAirbag.IsLit && bAirbag.RelicQuality == 2 && bAirbag.TacticalSummary == "" && bAirbag.OfficialDesc.Length > 0 && bAirbag.Subtitle == "充能 7/6 已就绪" && bAirbag.IconKey == "UT_Relic_50086" && bAirbag.CountText == "7" && bAirbag.RoundText == "✓", "airbag ready chip badge");
        Assert(TryFindBadge(moxiBadges, "充能", out var bEnergy) && bEnergy.Kind == CombatBadgeKind.Buff && bEnergy.CountText == "7", "charge stack buff badge");
        Assert(TryFindBadge(moxiBadges, "精密", out var bPrec) && bPrec.Kind == CombatBadgeKind.Buff && bPrec.CountText == "3/3" && bPrec.RoundText == "2" && bPrec.TacticalSummary.Contains("攻击 +6"), "moxi precision icon badge");
        Assert(TryFindBadge(moxiBadges, "摩西技", out var bSkill) && bSkill.Kind == CombatBadgeKind.Skill && bSkill.IsLit && bSkill.CountText == "✓", "moxi skill ready badge");
        Assert(TryFindBadge(moxiBadges, "反击", out var bCounter) && bCounter.Kind == CombatBadgeKind.Buff && bCounter.CountText == "2", "counter buff badge");
        Assert(TryFindBadge(moxiBadges, "剑盾", out var bSword) && bSword.Kind == CombatBadgeKind.Relic, "sword shield chip badge");
        Assert(TryFindBadge(moxiBadges, "鹰眼", out var bEye) && bEye.Kind == CombatBadgeKind.Relic && bEye.IsLit, "hawkeye synergy chip on attacker");
        Assert(!TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, monster, true, true, false, attacks: false), "鹰眼", out _), "but not for the one who is attacked");
        int marks = monster.MarkCount;
        monster.MarkCount = 0;
        Assert(TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, monster, true, true, false), "鹰眼", out _), "it needs no marks before");
        monster.MarkCount = marks;

        // 3. Airbag with insufficient charge (< 6) renders dimmed Relic chip with "4/6"
        moxi.EnergyNum = 4;
        var lowChargeBadges = CombatDetailHudPolicy.EvaluateSide(moxi, monster, includeRelics: true, includeAllBuffs: false, isChallengePhase: false);
        Assert(TryFindBadge(lowChargeBadges, "气垫", out var bAirDim) && bAirDim.Kind == CombatBadgeKind.Relic && !bAirDim.IsLit && bAirDim.CountText == "4/6" && bAirDim.Tone == CombatTagTone.Purple, "airbag below 6 dimmed chip");

        // 4. Monster side: mark + hawkeye synergy + Moxi flaw + Lan Haiqing mark + monster counter + fallback buff
        var monBadges = CombatDetailHudPolicy.EvaluateSide(monster, moxi, includeRelics: true, includeAllBuffs: true, isChallengePhase: false, attacks: false);
        Assert(TryFindBadge(monBadges, "标记!", out var bMark) && bMark.CountText == "2" && bMark.TacticalSummary.Contains("鹰眼瞄具"), "monster mark + hawkeye synergy");
        Assert(TryFindBadge(monBadges, "破绽", out var bFlaw) && bFlaw.RoundText == "2" && bFlaw.Tone == CombatTagTone.Red, "monster moxi flaw");
        Assert(TryFindBadge(monBadges, "虚弱", out var bWeak) && bWeak.RoundText == "3" && bWeak.TacticalSummary.Contains("获得 3 星币"), "lan haiqing PVE mark");
        Assert(TryFindBadge(monBadges, "可反击", out var bMonCtr) && bMonCtr.Kind == CombatBadgeKind.Counter && !bMonCtr.IsAntiCounter, "monster counter badge");
        Assert(TryFindBadge(monBadges, "活动自", out var bCustom) && bCustom.CountText == "2" && bCustom.RoundText == "1" && bCustom.Subtitle.StartsWith("2 层") && bCustom.TacticalSummary.Length > 0, "fallback active buff");
        Assert(bCustom.Subtitle.Contains("剩余 1 回合") && bWeak.Subtitle.Contains("剩余 3 轮"), "remaining time in the unit of the buff");

        // What the game itself says about a state is not said again, unless there is more to say.
        Describe(monster, "游戏原文");
        Describe(moxi, "游戏原文");
        var toldMon = CombatDetailHudPolicy.EvaluateSide(monster, moxi, includeRelics: true, includeAllBuffs: true, isChallengePhase: false, attacks: false);
        Assert(TryFindBadge(toldMon, "虚弱", out var bTold) && bTold.TacticalSummary == "" && bTold.OfficialDesc == "游戏原文", "the text of the game is enough");
        Assert(TryFindBadge(toldMon, "破绽", out bTold) && bTold.TacticalSummary == "" && bFlaw.TacticalSummary.Contains("变为 0"), "and stands in for it when there is none");
        Assert(TryFindBadge(toldMon, "活动自", out bTold) && bTold.TacticalSummary == "" && bTold.OfficialDesc == "游戏原文" && bTold.Subtitle.StartsWith("当前 2 ·"), "also for a state without a rule of ours, and its number need not be layers");
        Assert(TryFindBadge(toldMon, "标记!", out bTold) && bTold.TacticalSummary.Contains("鹰眼瞄具"), "what the chips make of the marks is more");
        var toldMoxi = CombatDetailHudPolicy.EvaluateSide(moxi, monster, includeRelics: true, includeAllBuffs: true, isChallengePhase: true);
        Assert(TryFindBadge(toldMoxi, "精密", out bTold) && bTold.TacticalSummary.Contains("攻击 +6"), "so is what the layers add up to");

        // A passive without layers stays with its player, but adds nothing.
        CombatBuffSnapshot precision = moxi.Buffs[0];
        precision.Count = 0;
        precision.Rounds = 0;
        precision.Desc = "每层使自身攻击力+2、闪避最小骰点+1。回合结束时减少1层";
        moxi.Buffs[0] = precision;
        var idleMoxi = CombatDetailHudPolicy.EvaluateSide(moxi, monster, includeRelics: true, includeAllBuffs: true, isChallengePhase: true);
        Assert(TryFindBadge(idleMoxi, "精密", out bTold) && !bTold.IsLit && bTold.CountText == "" && bTold.Subtitle == "0 层" && !bTold.TacticalSummary.Contains("+"), "no layers, no bonus");
        Assert(idleMoxi[idleMoxi.Count - 1].Title == "精密技巧", "and behind everything that does something");
        precision.Count = 1;
        moxi.Buffs[0] = precision;
        Assert(TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, monster, true, true, true), "精密", out bTold) && bTold.IsLit && bTold.CountText == "1/3" && bTold.TacticalSummary.Contains("攻击 +2"), "the first layer counts");
        precision.Count = 3;
        moxi.Buffs[0] = precision;
        Assert(CombatDetailHudPolicy.IsIdle(1241201, 0, "每层使自身追击攻击力+1") && !CombatDetailHudPolicy.IsIdle(1241201, 1, "每层使自身追击攻击力+1"), "the same for any state that works by layers");
        Assert(CombatDetailHudPolicy.IsIdle(5009901, 0, "累计增加攻击力") && CombatDetailHudPolicy.IsIdle(10651101, 0, "3层时，自身和思维飞艇获得攻击力+1"), "or counts something up");
        Assert(!CombatDetailHudPolicy.IsIdle(5008401, 0, "累计移动点数") && !CombatDetailHudPolicy.IsIdle(5003601, 0, "每累计8点移动点数，获得1星光"), "a counter that starts over is at work at 0");
        Assert(!CombatDetailHudPolicy.IsIdle(2000801, 0, "攻击力+3，受到伤害+1") && !CombatDetailHudPolicy.IsIdle(1301203, 0, "每层【金鳞】额外使自身攻击力+1") && !CombatDetailHudPolicy.IsIdle(999999, 0, ""), "but most states never have a number and work all the same");
        Describe(monster, "");
        Describe(moxi, "");

        // 5. Excluded Buff IDs filter out both key and fallback buffs
        var excluded = new HashSet<int> { CombatDetailHudPolicy.BuffMoxiFlawPve, 999999 };
        var filteredMon = CombatDetailHudPolicy.EvaluateSide(monster, moxi, includeRelics: true, includeAllBuffs: true, isChallengePhase: false, excludedBuffIds: excluded);
        Assert(!TryFindBadge(filteredMon, "破绽", out _), "excluded key buff omitted");
        Assert(!TryFindBadge(filteredMon, "活动自", out _), "excluded fallback buff omitted");
        Assert(TryFindBadge(filteredMon, "虚弱", out _), "non-excluded buff preserved");

        // 6. Monster no-counter shown ONLY in challenge phase, hidden in active combat
        monster.CanCounter = false;
        var monNoCtrCombat = CombatDetailHudPolicy.EvaluateSide(monster, moxi, includeRelics: false, includeAllBuffs: false, isChallengePhase: false, attacks: false);
        Assert(!TryFindBadge(monNoCtrCombat, "不反击", out _), "no-counter hidden in combat");
        var monNoCtrChallenge = CombatDetailHudPolicy.EvaluateSide(monster, moxi, includeRelics: false, includeAllBuffs: false, isChallengePhase: true, attacks: false);
        Assert(TryFindBadge(monNoCtrChallenge, "不反击", out var bNoCtr) && bNoCtr.Kind == CombatBadgeKind.Counter && bNoCtr.IsAntiCounter, "no-counter shown on challenge");

        // 7. Lan Haiqing hero skill CD + anti-counter
        var lhq = new CombatUnitSnapshot
        {
            PlayerId = 2,
            HeroId = CombatDetailHudPolicy.HeroLanHaiqing,
            DisplayName = "蓝海晴",
            ActiveSkillCd = 2,
            CanNotFightBack = true,
        };
        var lhqBadges = CombatDetailHudPolicy.EvaluateSide(lhq, monster, includeRelics: true, includeAllBuffs: true, isChallengePhase: false);
        Assert(TryFindBadge(lhqBadges, "禁反击", out var bAnti) && bAnti.Kind == CombatBadgeKind.Counter && bAnti.IsAntiCounter && bAnti.IsLit && bAnti.Tone == CombatTagTone.Gold, "anti-counter icon badge is good for the one who has it");

        // 8. The one who is attacked cannot hit back then, whether monster or player
        monster.CanCounter = true;
        Assert(!TryFindBadge(CombatDetailHudPolicy.EvaluateSide(monster, lhq, true, true, false, attacks: false), "可反击", out _), "the monster cannot hit back at this attack");
        Assert(!TryFindBadge(CombatDetailHudPolicy.EvaluateSide(monster, moxi, true, true, false), "可反击", out _), "nor does it hit back when it attacks");
        Assert(TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, lhq, true, true, false, attacks: false), "反击", out var bHeld) && !bHeld.IsLit && bHeld.TacticalSummary.Contains("无法被反击"), "layers that are of no use now");
        Assert(TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, lhq, true, true, false, attacks: false), "剑盾", out var bHeldChip) && !bHeldChip.IsLit, "the same for the chip");
        Assert(TryFindBadge(CombatDetailHudPolicy.EvaluateSide(moxi, monster, true, true, false, attacks: false), "反击", out var bFree) && bFree.IsLit, "otherwise they are");
        lhq.RelicIds.Add(CombatDetailHudPolicy.RelicTwinKoi);
        lhq.RelicIds.Add(CombatDetailHudPolicy.RelicBufferShield);
        var strikes = CombatDetailHudPolicy.EvaluateSide(lhq, monster, true, true, false);
        var struck = CombatDetailHudPolicy.EvaluateSide(lhq, monster, true, true, false, attacks: false);
        Assert(TryFindBadge(strikes, "双鲤", out var koi) && koi.IsLit && TryFindBadge(struck, "双鲤", out koi) && !koi.IsLit, "this chip is for attacks");
        Assert(TryFindBadge(strikes, "缓冲盾", out var buffer) && !buffer.IsLit && TryFindBadge(struck, "缓冲盾", out buffer) && buffer.IsLit, "this one for being attacked");
        Assert(TryFindBadge(lhqBadges, "CD2", out var bLhqCd) && bLhqCd.Kind == CombatBadgeKind.Skill && !bLhqCd.IsLit && bLhqCd.CountText == "2" && bLhqCd.RoundText == "CD", "lan haiqing skill CD badge");
    }

    private static void TestExcludedNames()
    {
        // 1. Names and numbers side by side
        const string Entered = " #10701102，意外之财、 # 10001;意外之财；好 运\n＃好运计数,Good  Luck,-5,99999999999,#,";
        var ids = CombatDetailHudPolicy.ParseIdSet(Entered);
        Assert(ids.Count == 2 && ids.Contains(10701102) && ids.Contains(10001), "numbers among names");
        var names = CombatDetailHudPolicy.ParseNames(Entered);
        Assert(names.Count == 3 && names[0] == "意外之财" && names[1] == "好 运" && names[2] == "Good Luck", "names as entered, each once");
        string stored = CombatDetailHudPolicy.NormalizeExclusions(Entered);
        Assert(stored == "10001,10701102,意外之财,好 运,Good Luck", "numbers first, then names");
        Assert(CombatDetailHudPolicy.NormalizeExclusions(stored) == stored, "stored names stay as they are");
        Assert(CombatDetailHudPolicy.NormalizeExclusions("意外之财") == "意外之财", "a name alone");
        Assert(CombatDetailHudPolicy.NormalizeExclusions("") == "" && CombatDetailHudPolicy.NormalizeExclusions(null) == "" && CombatDetailHudPolicy.NormalizeExclusions(" ,，# ") == "", "nothing entered");

        // 2. Numbers alone stay what they were
        Assert(CombatDetailHudPolicy.NormalizeExclusions("10001,10002,999999") == "10001,10002,999999", "stored numbers unchanged");
        Assert(CombatDetailHudPolicy.NormalizeExclusions("10002 10001\t#10002") == "10001,10002", "numbers separated by spaces");
        Assert(CombatDetailHudPolicy.ParseNames("10002 10001").Count == 0, "numbers are no names");

        // 3. What does not matter when names are compared
        Assert(CombatDetailHudPolicy.NameKey("鼠鼠护盾（PVE）") == CombatDetailHudPolicy.NameKey("鼠鼠护盾 (pvp)"), "brackets at the end");
        Assert(CombatDetailHudPolicy.NameKey("雷霆蓄能计数") == "雷霆蓄能" && CombatDetailHudPolicy.NameKey("雷霆蓄能计数（PVE）") == "雷霆蓄能", "counter at the end");
        Assert(CombatDetailHudPolicy.NameKey("计数") == "计数" && CombatDetailHudPolicy.NameKey("（PVE）") == "（pve）", "never nothing left");

        // 4. States are left out by their title or their short name. Chips and skills of that name stay.
        var fighter = new CombatUnitSnapshot { HeroId = 1, ActiveSkillCd = 0, ActiveSkillName = "意外之财", CanNotFightBack = true };
        fighter.Buffs.Add(new CombatBuffSnapshot { BuffId = 10701102, Count = 2, Rounds = 1, Name = "意外之财" });
        fighter.Buffs.Add(new CombatBuffSnapshot { BuffId = CombatDetailHudPolicy.BuffMouseShieldPve, Rounds = 2 });
        fighter.Buffs.Add(new CombatBuffSnapshot { BuffId = 999998, Count = 3, Name = "雷霆蓄能计数" });
        fighter.Buffs.Add(new CombatBuffSnapshot { BuffId = 999999 });
        fighter.RelicIds.Add(CombatDetailHudPolicy.RelicSwordShield);

        var all = Without(fighter, "");
        Assert(TryFindBadge(all, "意外之", out var windfall) && windfall.Subtitle == "2 层 · 剩余 1 轮", "layers and time");
        Assert(TryFindBadge(all, "鼠盾", out var shield) && shield.Subtitle == "剩余 2 轮", "time alone");
        Assert(TryFindBadge(all, "雷霆蓄", out var thunder) && thunder.Subtitle == "3 层", "layers alone");
        Assert(TryFindBadge(all, "未知", out var unknown) && unknown.Subtitle == "生效中" && unknown.Title == "未知状态", "a state without a name");
        for (int i = 0; i < all.Count; i++)
        {
            CombatBadgeItem b = all[i];
            Assert((b.Title + b.ShortLabel + b.Subtitle + b.TacticalSummary).IndexOf('#') < 0, "no number in the words");
        }

        var one = Without(fighter, "意外之财");
        Assert(one.Count == all.Count - 1 && !TryFindBadge(one, "意外之", out _), "one state left out by name");
        Assert(TryFindBadge(one, "技能✓", out var skill) && skill.Title == "意外之财", "skill of the same name stays");
        Assert(!TryFindBadge(Without(fighter, "鼠鼠护盾"), "鼠盾", out _) && !TryFindBadge(Without(fighter, "鼠盾"), "鼠盾", out _), "brackets in the title, and the short name");
        Assert(!TryFindBadge(Without(fighter, "雷霆 蓄能"), "雷霆蓄", out _), "counter and spaces do not matter");
        Assert(!TryFindBadge(Without(fighter, "禁止反击"), "禁反击", out _), "whether somebody hits back");
        Assert(Without(fighter, "剑盾,剑盾挂坠").Count == all.Count, "chips stay");
        var both = Without(fighter, "10701102,鼠盾");
        Assert(both.Count == all.Count - 2 && !TryFindBadge(both, "意外之", out _) && !TryFindBadge(both, "鼠盾", out _), "a number and a name");

        // 5. What is left out makes room for the rest
        var crowded = new CombatUnitSnapshot();
        for (int i = 0; i < CombatDetailHudPolicy.MaxRenderedBadges; i++) crowded.Buffs.Add(new CombatBuffSnapshot { BuffId = 900000 + i, Name = "拥挤" });
        crowded.Buffs.Add(new CombatBuffSnapshot { BuffId = 910000, Name = "最后" });
        Assert(!TryFindBadge(Without(crowded, ""), "最后", out _) && TryFindBadge(Without(crowded, "拥挤"), "最后", out _), "room for the rest");
    }

    private static List<CombatBadgeItem> Without(CombatUnitSnapshot fighter, string entered)
    {
        return CombatDetailHudPolicy.EvaluateSide(fighter, null, includeRelics: true, includeAllBuffs: true, isChallengePhase: false,
            excludedBuffIds: CombatDetailHudPolicy.ParseIdSet(entered), excludedNames: CombatDetailHudPolicy.ParseNameKeys(entered));
    }

    private static void TestAndroidHotUpdaterCore()
    {
        // Version comparison
        Assert(AndroidCoreHotUpdaterCore.CompareRuntimeVersions("1.0.0-android-preview8.98", "1.0.0-android-preview8.99") < 0, "preview8.98 < 8.99");
        Assert(AndroidCoreHotUpdaterCore.CompareRuntimeVersions("1.0.0-android-preview8.99", "1.0.0-android-preview8.100") < 0, "preview8.99 < 8.100 numeric");
        Assert(AndroidCoreHotUpdaterCore.CompareRuntimeVersions("1.0.0-android-preview8.99", "1.0.0-android-preview8.99") == 0, "equal version");
        Assert(AndroidCoreHotUpdaterCore.ShortVersionLabel("1.0.0-android-preview8.99") == "p8.99", "short label");

        // URL & path safety
        Assert(AndroidCoreHotUpdaterCore.IsAllowedOfficialRuntimeUrl("https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-preview8.99/candidate.__data"), "official URL accepted");
        Assert(!AndroidCoreHotUpdaterCore.IsAllowedOfficialRuntimeUrl("https://evil.example/xingshu-hub/assets/launcher-runtime/android-preview8.99/candidate.__data"), "foreign host rejected");
        Assert(!AndroidCoreHotUpdaterCore.IsAllowedOfficialRuntimeUrl("http://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-preview8.99/candidate.__data"), "plain http rejected");
        Assert(!AndroidCoreHotUpdaterCore.IsAllowedOfficialRuntimeUrl("https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/../evil/candidate.__data"), "traversal rejected");

        // End-to-end sandbox filesystem test
        string tempRoot = Path.Combine(Path.GetTempPath(), "xingshu_android_hotupdate_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            string bundleRel = "com.unity.addressables/AssetBundles/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb/__data";
            string catalogRel = "com.unity.addressables/catalog_3.3.0.json";
            string catalogPath = Path.Combine(tempRoot, catalogRel.Replace('/', Path.DirectorySeparatorChar));
            string bundlePath = Path.Combine(tempRoot, bundleRel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(catalogPath));
            Directory.CreateDirectory(Path.GetDirectoryName(bundlePath));

            byte[] catalogBytes = Encoding.UTF8.GetBytes("{\"m_LocatorId\":\"catalog_3.3.0\"}");
            byte[] oldBytes = MakeFakeUnityFs(2048, 0x11);
            byte[] newBytes = MakeFakeUnityFs(2304, 0x22);
            byte[] vanillaBytes = MakeFakeUnityFs(1536, 0x33);

            File.WriteAllBytes(catalogPath, catalogBytes);
            File.WriteAllBytes(bundlePath, oldBytes);

            string catalogSha = XingShuPluginMetadata.ComputeSha256Hex(catalogBytes);
            string oldSha = XingShuPluginMetadata.ComputeSha256Hex(oldBytes);
            string newSha = XingShuPluginMetadata.ComputeSha256Hex(newBytes);
            string vanSha = XingShuPluginMetadata.ComputeSha256Hex(vanillaBytes);

            string json = "{"
                + "\"formatVersion\":1,"
                + "\"runtimeVersion\":\"1.0.0-android-preview8.99\","
                + "\"gameVersion\":\"3.3.0\","
                + "\"resourceVersion\":\"232\","
                + "\"catalogRelativePath\":\"" + catalogRel + "\","
                + "\"catalogSha256\":\"" + catalogSha + "\","
                + "\"bundleRelativePath\":\"" + bundleRel + "\","
                + "\"patchSha256\":\"" + newSha + "\","
                + "\"vanillaSha256\":\"" + vanSha + "\","
                + "\"candidateUrl\":\"https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-preview8.99/candidate.__data\","
                + "\"candidateSize\":" + newBytes.Length + ","
                + "\"previousHashes\":[\"" + oldSha + "\"],"
                + "\"officialModules\":[{\"id\":\"combat-detail-hud\",\"name\":\"更详细的进战数据\",\"description\":\"desc\",\"group\":\"战术推演\"}]"
                + "}";

            AndroidCoreManifest manifest = AndroidCoreHotUpdaterCore.ParseManifestJson(json, out string parseErr);
            Assert(manifest != null && string.IsNullOrEmpty(parseErr), "manifest parses cleanly");
            Assert(manifest.OfficialModules.Count == 1 && manifest.OfficialModules[0].Id == "combat-detail-hud", "official modules parsed");

            AndroidCoreEvaluation eval1 = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(eval1.State == AndroidCoreUpdateState.UpdateAvailable, "update available detected");

            string badStaged = Path.Combine(tempRoot, "bad.staging");
            byte[] notUnity = new byte[newBytes.Length];
            File.WriteAllBytes(badStaged, notUnity);
            Assert(!AndroidCoreHotUpdaterCore.CommitStagedBundle(tempRoot, "1.0.0-android-preview8.98", manifest, badStaged, out _), "non-UnityFS rejected");
            Assert(XingShuPluginMetadata.ComputeSha256Hex(File.ReadAllBytes(bundlePath)) == oldSha, "original untouched after rejection");

            string goodStaged = Path.Combine(tempRoot, "good.staging");
            File.WriteAllBytes(goodStaged, newBytes);
            bool committed = AndroidCoreHotUpdaterCore.CommitStagedBundle(tempRoot, "1.0.0-android-preview8.98", manifest, goodStaged, out string commitMsg);
            Assert(committed, "valid staged bundle commits: " + commitMsg);
            Assert(XingShuPluginMetadata.ComputeSha256Hex(File.ReadAllBytes(bundlePath)) == newSha, "target matches new SHA-256");
            Assert(File.Exists(Path.Combine(tempRoot, "xingshu", "core-update", "last-known.__data")), "backup saved");

            AndroidCoreEvaluation eval2 = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(eval2.State == AndroidCoreUpdateState.PendingRestart, "pending restart after commit");

            AndroidCoreEvaluation eval3 = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.99", manifest);
            Assert(eval3.State == AndroidCoreUpdateState.UpToDate, "up to date after restart");

            File.WriteAllBytes(catalogPath, Encoding.UTF8.GetBytes("{\"m_LocatorId\":\"catalog_3.4.0\"}"));
            AndroidCoreEvaluation eval4 = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(eval4.State == AndroidCoreUpdateState.IncompatibleGameVersion, "catalog mismatch blocked");

            // Genuine major code update pointing at a different managed runtime bundle must still be blocked
            File.WriteAllBytes(catalogPath, Encoding.UTF8.GetBytes(
                "{\"m_LocatorId\":\"catalog_3.3.0\",\"m_InternalIds\":[\"{App.WebServerConfig.Path}/cccccccccccccccccccccccccccccccc.bundle\"]}"));
            AndroidCoreEvaluation evalDifferentBundle = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(evalDifferentBundle.State == AndroidCoreUpdateState.IncompatibleGameVersion, "different runtime bundle id in catalog blocked");

            // Non-code asset hotfix (catalog SHA-256 changed, but still references the exact same managed runtime bundle hash)
            // must allow safe hot-update across minor game asset updates and multi-channel catalogs
            File.WriteAllBytes(bundlePath, oldBytes);
            string paddedHotfixCatalog = "{\"m_LocatorId\":\"catalog_3.3.0\",\"hotfix\":\"20261211\",\"pad\":\""
                + new string('x', 70000)
                + "\",\"m_InternalIds\":[\"{App.WebServerConfig.Path}/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb.bundle\"]}";
            File.WriteAllBytes(catalogPath, Encoding.UTF8.GetBytes(paddedHotfixCatalog));
            Assert(AndroidCoreHotUpdaterCore.CatalogReferencesBundle(catalogPath, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"), "chunk-crossing bundle ref detected");
            AndroidCoreEvaluation evalHotfix = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(evalHotfix.State == AndroidCoreUpdateState.UpdateAvailable, "non-code catalog hotfix permits update: " + evalHotfix.Summary);

            string hotfixStaged = Path.Combine(tempRoot, "hotfix.staging");
            File.WriteAllBytes(hotfixStaged, newBytes);
            bool committedHotfix = AndroidCoreHotUpdaterCore.CommitStagedBundle(tempRoot, "1.0.0-android-preview8.98", manifest, hotfixStaged, out string hotfixCommitMsg);
            Assert(committedHotfix, "non-code catalog hotfix commits staged bundle: " + hotfixCommitMsg);

            // Unknown on-disk __data must STILL be rejected even when catalog references the bundle
            File.WriteAllBytes(bundlePath, MakeFakeUnityFs(2048, 0x77));
            AndroidCoreEvaluation evalUnknownBundle = AndroidCoreHotUpdaterCore.EvaluateLocalState(tempRoot, "1.0.0-android-preview8.98", manifest);
            Assert(evalUnknownBundle.State == AndroidCoreUpdateState.UnknownBundleConflict, "unknown bundle still blocked under compatible catalog");

            string pluginsDir = Path.Combine(tempRoot, "xingshu", "plugins");
            Assert(AndroidCoreHotUpdaterCore.SetOfficialModuleEnabled(pluginsDir, "combat-detail-hud", true, out _), "enable official module");
            string marker = Path.Combine(pluginsDir, "xingshu.launcher.combat-detail-hud.module");
            Assert(File.Exists(marker) && File.ReadAllText(marker).Trim() == "xingshu-module-v1:combat-detail-hud", "exact module marker written");
            Assert(AndroidCoreHotUpdaterCore.SetOfficialModuleEnabled(pluginsDir, "combat-detail-hud", false, out _), "disable official module");
            Assert(!File.Exists(marker), "module marker removed");
            Assert(!AndroidCoreHotUpdaterCore.SetOfficialModuleEnabled(pluginsDir, "../evil", true, out _), "path traversal module id rejected");
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static byte[] MakeFakeUnityFs(int len, byte fill)
    {
        byte[] buf = new byte[len];
        byte[] magic = Encoding.ASCII.GetBytes("UnityFS\0");
        Buffer.BlockCopy(magic, 0, buf, 0, magic.Length);
        for (int i = magic.Length; i < len; i++) buf[i] = fill;
        return buf;
    }

    public static void Main()
    {
        TestCombatDetailPolicy();
        TestExcludedNames();
        TestAndroidHotUpdaterCore();
        Console.WriteLine($"PASS: CombatDetailAndAndroidHotUpdateTests ({_passed} assertions)");
    }
}
