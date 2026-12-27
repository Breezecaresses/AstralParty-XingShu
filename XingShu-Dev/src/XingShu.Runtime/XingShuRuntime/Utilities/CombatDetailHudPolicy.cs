using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities
{
    internal enum CombatTagTone
    {
        Gold = 0,
        Green = 1,
        Red = 2,
        Blue = 3,
        Purple = 4,
        Cyan = 5,
        Neutral = 6,
    }

    internal enum CombatBadgeKind
    {
        Buff = 0,
        Relic = 1,
        Skill = 2,
        Counter = 3,
    }

    internal struct CombatBuffSnapshot
    {
        internal int BuffId;
        internal int Count;
        internal int Rounds;
        internal bool IsProperty;
        internal string Name;
        internal string Desc;
        internal string IconKey;
    }

    internal struct CombatRelicSnapshot
    {
        internal int RelicId;
        internal int Quality;
        internal string Name;
        internal string Desc;
        internal string IconKey;
    }

    internal sealed class CombatUnitSnapshot
    {
        internal long PlayerId;
        internal int HeroId;
        internal bool IsMonster;
        internal string DisplayName = string.Empty;
        internal int Hp;
        internal int MaxHp;
        internal int Atk;
        internal int Def;
        internal int ActiveSkillCd = -1;
        internal int ActiveSkillId;
        internal string ActiveSkillName = string.Empty;
        internal string ActiveSkillDesc = string.Empty;
        internal bool CanCounter;
        internal bool CanNotFightBack;
        internal int EnergyNum;
        internal int CounterCount;
        internal int MarkCount;
        internal int CureCount;
        internal int SalaryCount;
        internal int ModifyNum;
        internal int UniqueNum;
        internal int CrimeNum;
        internal readonly List<CombatBuffSnapshot> Buffs = new List<CombatBuffSnapshot>();
        internal readonly HashSet<int> RelicIds = new HashSet<int>();
        internal readonly Dictionary<int, CombatRelicSnapshot> RelicDetails = new Dictionary<int, CombatRelicSnapshot>();

        internal bool HasRelic(int relicId) => RelicIds != null && RelicIds.Contains(relicId);
    }

    internal struct CombatBadgeItem
    {
        internal CombatBadgeKind Kind;
        internal CombatTagTone Tone;
        internal int Priority;
        internal int SourceId;
        internal string IconKey;
        internal int RelicQuality;
        internal bool IsLit;
        internal bool IsAntiCounter;
        internal bool IsKey;
        internal string ShortLabel;
        internal string CountText;
        internal string RoundText;
        internal string Title;
        internal string Subtitle;
        internal string TacticalSummary;
        internal string OfficialDesc;
    }

    /// <summary>
    /// Pure-C# (zero UnityEngine dependency) evaluator for the standalone
    /// "更详细的进战数据" (combat-detail-hud) module.
    /// Produces structured icon-first badge records for native Buff icons, Relic chips,
    /// active Hero skills, and Counter/Anti-Counter status, supporting excluded buff IDs
    /// and rich hover/detail descriptions.
    /// </summary>
    internal static class CombatDetailHudPolicy
    {
        internal const int MaxRenderedBadges = 24;

        // Heroes
        internal const int HeroMoxi = 125;
        internal const int HeroLian = 107;
        internal const int HeroLanHaiqing = 114;

        // Property Buff IDs (Core.Unit.BattleProperty)
        internal const int PropCure = 10004;
        internal const int PropSalary = 10005;
        internal const int PropMark = 10006;
        internal const int PropCounter = 10008;
        internal const int PropModify = 10009;
        internal const int PropTaunt = 10011;
        internal const int PropUnique = 10012;
        internal const int PropCrime = 10013;
        internal const int PropEnergy = 10014;

        // Key Relics (Chips)
        internal const int RelicAdrenalineEff = 50024;  // 肾上腺素-高效（禁反击）
        internal const int RelicBufferShield = 50040;   // 缓冲盾牌
        internal const int RelicHawkeye = 50044;        // 鹰眼瞄具（标记联动）
        internal const int RelicShuriken = 50045;       // 忍术飞镖（标记联动）
        internal const int RelicTwinKoi = 50059;        // 交错双鲤（禁反击）
        internal const int RelicElectricSword = 50085;  // 电流剑（充能>7 攻+2）
        internal const int RelicAirbag = 50086;         // 安全气囊 / 气垫（充能>=6 免致命伤）
        internal const int RelicRailgun = 50091;        // 电磁炮（充能>=4）
        internal const int RelicSwordShield = 50103;    // 剑盾挂坠（反击）

        // Key Buff IDs
        internal const int BuffMoxiFlawPve = 1250201;
        internal const int BuffMoxiFlawPvp = 1250101;
        internal const int BuffMoxiPrecision = 1251201;
        internal const int BuffMoxiPrecisionAtk = 1251102;

        internal const int BuffMouseShieldPve = 1071101;
        internal const int BuffMouseShieldPvp = 1071102;

        internal const int BuffLanHaiqingMarkPve = 1140102;
        internal const int BuffLanHaiqingMarkPvp = 1140101;

        internal const int BuffInvincible = 20000;
        internal const int BuffBlock = 20001;
        internal const int BuffSturdy = 20002;
        internal const int BuffEvade = 20004;
        internal const int BuffIronBarrel = 10591101;
        internal const int BuffDeepRefit = 10331101;
        internal const int BuffMealShield = 6020102;
        internal const int BuffEquality = 3002001;
        internal const int BuffGuardOrb = 10170101;
        internal const int BuffReverseScaleA = 5006001;
        internal const int BuffReverseScaleB = 10261101;
        internal const int BuffLakeKing = 1261101;
        internal const int BuffGoodLuck = 4000301;
        internal const int BuffBadLuck = 4000401;

        internal const int BuffSkyRocket = 2100901;
        internal const int BuffHideAura = 1030201;

        internal const int BuffPrecisionStrike = 1221202;
        internal const int BuffInvestigateA = 1270101;
        internal const int BuffInvestigateB = 1270201;
        internal const int BuffAbyssMark = 1291202;
        internal const int BuffIncorrectA = 3071202;
        internal const int BuffIncorrectB = 3071402;
        internal const int BuffFragileCore = 10141101;
        internal const int BuffCulprit = 10671302;
        internal const int BuffArmorBreakA = 1280101;
        internal const int BuffArmorBreakB = 1280201;
        internal const int BuffDragonRoar = 1261203;
        internal const int BuffRedPoison = 10081102;
        internal const int BuffBlueCurse = 10091202;
        internal const int BuffSuperVigorA = 10711102;
        internal const int BuffSuperVigorB = 5009602;
        internal const int BuffBerserk = 2000801;
        internal const int BuffFrenzy = 2002001;

        private static readonly char[] IdSeparators = { ',', '，', ';', '；', ' ', '\t', '\r', '\n' };

        internal static HashSet<int> ParseIdSet(string raw)
        {
            var set = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(raw)) return set;
            string[] parts = raw.Split(IdSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0)
                {
                    set.Add(id);
                }
            }
            return set;
        }

        internal static string SerializeIdSet(IEnumerable<int> ids)
        {
            if (ids == null) return string.Empty;
            var sorted = new List<int>();
            var seen = new HashSet<int>();
            foreach (int id in ids)
            {
                if (id > 0 && seen.Add(id)) sorted.Add(id);
            }
            sorted.Sort();
            return string.Join(",", sorted);
        }

        internal static List<CombatBadgeItem> EvaluateSide(
            CombatUnitSnapshot self,
            CombatUnitSnapshot opponent,
            bool includeRelics,
            bool includeAllBuffs,
            bool isChallengePhase,
            HashSet<int> excludedBuffIds = null)
        {
            var result = new List<CombatBadgeItem>(20);
            if (self == null) return result;

            bool hasExclusions = excludedBuffIds != null && excludedBuffIds.Count > 0;
            bool IsExcluded(int buffId) => hasExclusions && buffId > 0 && excludedBuffIds.Contains(buffId);

            var consumedBuffIds = new HashSet<int>();
            var buffMap = new Dictionary<int, CombatBuffSnapshot>();
            for (int i = 0; i < self.Buffs.Count; i++)
            {
                var b = self.Buffs[i];
                if (b.BuffId <= 0 || IsExcluded(b.BuffId)) continue;
                if (!buffMap.ContainsKey(b.BuffId)) buffMap[b.BuffId] = b;
            }

            int energy = Math.Max(self.EnergyNum, ReadBuffCount(buffMap, PropEnergy));
            int counterCount = Math.Max(self.CounterCount, ReadBuffCount(buffMap, PropCounter));
            int markCount = Math.Max(self.MarkCount, ReadBuffCount(buffMap, PropMark));
            int cureCount = Math.Max(self.CureCount, ReadBuffCount(buffMap, PropCure));
            int modifyNum = Math.Max(self.ModifyNum, ReadBuffCount(buffMap, PropModify));
            int uniqueNum = Math.Max(self.UniqueNum, ReadBuffCount(buffMap, PropUnique));
            int crimeNum = Math.Max(self.CrimeNum, ReadBuffCount(buffMap, PropCrime));

            // 1. 绝境保命 / 护盾 / 鼠鼠护盾 (Priority 2..9)
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffInvincible, out var inv))
                AddBuffBadge(result, inv, "无敌", "无敌", "本次战斗免受伤害", CombatTagTone.Gold, 2, isKey: true);

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMouseShieldPve, out var mShieldPve))
                AddBuffBadge(result, mShieldPve, "鼠盾", "鼠鼠护盾（PVE）", "受到伤害 -99", CombatTagTone.Green, 4, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMouseShieldPvp, out var mShieldPvp))
                AddBuffBadge(result, mShieldPvp, "鼠盾", "鼠鼠护盾（PVP）", "受到伤害 -3", CombatTagTone.Green, 4, isKey: true);

            // 气垫 (安全气囊 50086) + 充能层数 (10014)
            bool hasAirbag = includeRelics && self.HasRelic(RelicAirbag);
            if (hasAirbag)
            {
                bool ready = energy >= 6;
                AddRelicBadge(
                    result,
                    self,
                    RelicAirbag,
                    defaultQuality: 3,
                    shortLabel: ready ? "气垫✓" : "气垫",
                    fallbackTitle: "安全气囊（气垫）",
                    countText: ready ? Num(energy) : (Num(energy) + "/6"),
                    roundText: ready ? "✓" : "",
                    subtitle: ready ? $"金色筹码 · 充能 {energy}/6 已就绪" : $"金色筹码 · 充能 {energy}/6 未满",
                    tactical: ready ? "充能 ≥ 6，本次战斗可免受致命伤害" : $"充能不足 6 层（当前 {energy}），暂不触发免死",
                    tone: ready ? CombatTagTone.Green : CombatTagTone.Purple,
                    priority: ready ? 5 : 17,
                    isLit: ready);
            }
            if (energy > 0 && !IsExcluded(PropEnergy))
            {
                consumedBuffIds.Add(PropEnergy);
                buffMap.TryGetValue(PropEnergy, out var energyBuff);
                if (energyBuff.BuffId <= 0) energyBuff = new CombatBuffSnapshot { BuffId = PropEnergy, Count = energy, IsProperty = true, Name = "充能" };
                else energyBuff.Count = Math.Max(energyBuff.Count, energy);
                string energyTactical = hasAirbag
                    ? (energy >= 6 ? $"当前 {energy} 层（安全气囊已就绪）" : $"当前 {energy} 层（安全气囊还差 {6 - energy} 层）")
                    : $"当前充能 {energy} 层";
                AddBuffBadge(result, energyBuff, "充能", "充能", energyTactical, CombatTagTone.Cyan, hasAirbag ? 6 : 18, isKey: true);
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBlock, out var block))
                AddBuffBadge(result, block, "格挡", "格挡", "可格挡伤害", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSturdy, out var sturdy))
                AddBuffBadge(result, sturdy, "坚固", "坚固", "单次受伤上限为 1", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIronBarrel, out var barrel))
                AddBuffBadge(result, barrel, "铁箍", "铁箍", "单次受伤上限为 1", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffDeepRefit, out var deepRefit))
                AddBuffBadge(result, deepRefit, "深改", "深度改造", "触发限伤保护", CombatTagTone.Green, 8, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffEvade, out var evade))
                AddBuffBadge(result, evade, "闪身", "闪身", "闪避相关防御增益", CombatTagTone.Cyan, 9, isKey: true);

            // 2. 反击 & 禁止反击
            if (self.CanNotFightBack)
            {
                result.Add(new CombatBadgeItem
                {
                    Kind = CombatBadgeKind.Counter,
                    Tone = CombatTagTone.Red,
                    Priority = 6,
                    SourceId = 0,
                    IsLit = false,
                    IsAntiCounter = true,
                    IsKey = true,
                    ShortLabel = "禁反击",
                    CountText = "",
                    RoundText = "",
                    Title = "禁止反击",
                    Subtitle = "反击机制受限",
                    TacticalSummary = "本场战斗受击后无法发起反击",
                    OfficialDesc = string.Empty,
                });
            }
            if (self.IsMonster)
            {
                if (self.CanCounter && !self.CanNotFightBack)
                {
                    result.Add(new CombatBadgeItem
                    {
                        Kind = CombatBadgeKind.Counter,
                        Tone = CombatTagTone.Red,
                        Priority = 8,
                        SourceId = PropCounter,
                        IsLit = true,
                        IsAntiCounter = false,
                        IsKey = true,
                        ShortLabel = "可反击",
                        CountText = "",
                        RoundText = "",
                        Title = "怪物可反击",
                        Subtitle = "怪物战斗特性",
                        TacticalSummary = "攻击后若未将其击倒，该怪物会立刻反击",
                        OfficialDesc = string.Empty,
                    });
                }
                else if (!self.CanCounter && isChallengePhase)
                {
                    result.Add(new CombatBadgeItem
                    {
                        Kind = CombatBadgeKind.Counter,
                        Tone = CombatTagTone.Green,
                        Priority = 30,
                        SourceId = 0,
                        IsLit = false,
                        IsAntiCounter = true,
                        IsKey = false,
                        ShortLabel = "不反击",
                        CountText = "",
                        RoundText = "",
                        Title = "怪物不反击",
                        Subtitle = "怪物战斗特性",
                        TacticalSummary = "该怪物不会在受击后进行反击",
                        OfficialDesc = string.Empty,
                    });
                }
            }
            else
            {
                if (counterCount > 0 && !IsExcluded(PropCounter))
                {
                    consumedBuffIds.Add(PropCounter);
                    buffMap.TryGetValue(PropCounter, out var cBuff);
                    if (cBuff.BuffId <= 0) cBuff = new CombatBuffSnapshot { BuffId = PropCounter, Count = counterCount, IsProperty = true, Name = "反击" };
                    else cBuff.Count = Math.Max(cBuff.Count, counterCount);
                    AddBuffBadge(result, cBuff, "反击", "反击", $"拥有 {counterCount} 层反击计数", CombatTagTone.Gold, 9, isKey: true);
                }
                if (includeRelics && self.HasRelic(RelicSwordShield))
                {
                    AddRelicBadge(
                        result,
                        self,
                        RelicSwordShield,
                        defaultQuality: 2,
                        shortLabel: "剑盾",
                        fallbackTitle: "剑盾挂坠",
                        countText: "",
                        roundText: "",
                        subtitle: "反击类关键筹码",
                        tactical: "满足条件时可触发反击效果",
                        tone: CombatTagTone.Gold,
                        priority: 15,
                        isLit: !self.CanNotFightBack);
                }
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSkyRocket, out var rocket))
                AddBuffBadge(result, rocket, "禁反", "高升炮", "禁止对手反击", CombatTagTone.Gold, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffHideAura, out var hideAura))
                AddBuffBadge(result, hideAura, "遮蔽", "遮蔽气息", "禁止反击 / 隐蔽状态", CombatTagTone.Cyan, 16, isKey: true);

            if (includeRelics && self.HasRelic(RelicAdrenalineEff))
            {
                AddRelicBadge(result, self, RelicAdrenalineEff, 2, "肾上腺", "肾上腺素·高效", "", "", "禁反击筹码", "触发期间禁止反击", CombatTagTone.Gold, 25, isLit: true);
            }
            if (includeRelics && self.HasRelic(RelicTwinKoi))
            {
                AddRelicBadge(result, self, RelicTwinKoi, 3, "双鲤", "交错双鲤", "", "", "禁反击筹码", "触发期间禁止反击", CombatTagTone.Gold, 26, isLit: true);
            }

            // 3. 摩西 (125) 专属 Buff 层数 & 技能
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiPrecision, out var moxiPrec))
            {
                int stacks = Math.Max(1, moxiPrec.Count);
                moxiPrec.Count = stacks;
                AddBuffBadge(result, moxiPrec, "精密", "精密技巧",
                    $"第 {stacks}/3 层：攻击 +{stacks * 2}，闪避保底 +{stacks}",
                    CombatTagTone.Gold, 10, isKey: true, countOverride: $"{stacks}/3");
            }
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiPrecisionAtk, out var moxiAtk))
                AddBuffBadge(result, moxiAtk, "精攻", "精密攻击", "攻击力 +4", CombatTagTone.Gold, 11, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiFlawPve, out var flawPve))
                AddBuffBadge(result, flawPve, "破绽", "摩西破绽（PVE）", "目标带有摩西破绽标记", CombatTagTone.Red, 10, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiFlawPvp, out var flawPvp))
                AddBuffBadge(result, flawPvp, "破绽", "摩西破绽（PVP）", "目标带有摩西破绽标记", CombatTagTone.Red, 10, isKey: true);

            if (!self.IsMonster && self.HeroId == HeroMoxi && self.ActiveSkillCd >= 0)
            {
                bool ready = self.ActiveSkillCd == 0;
                AddSkillBadge(result, self,
                    shortLabel: ready ? "摩西技" : $"CD{self.ActiveSkillCd}",
                    fallbackTitle: "摩西主动技能",
                    tactical: ready ? "摩西主动技能已就绪，注意开技节奏" : $"摩西主动技能冷却中（剩余 {self.ActiveSkillCd} 轮）",
                    tone: ready ? CombatTagTone.Gold : CombatTagTone.Blue,
                    priority: ready ? 12 : 34);
            }

            // 4. 蓝海晴 (114) 印记 & 技能
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffLanHaiqingMarkPve, out var lhqPve))
                AddBuffBadge(result, lhqPve, "虚弱", "虚弱印记（蓝海晴）", "受到伤害 +1，击倒额外 +3 星币", CombatTagTone.Red, 10, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffLanHaiqingMarkPvp, out var lhqPvp))
                AddBuffBadge(result, lhqPvp, "宿命", "宿命回响（蓝海晴）", "受到伤害 +1，击倒额外 +4 星币", CombatTagTone.Red, 10, isKey: true);

            if (!self.IsMonster && self.HeroId == HeroLanHaiqing && self.ActiveSkillCd >= 0)
            {
                bool ready = self.ActiveSkillCd == 0;
                AddSkillBadge(result, self,
                    shortLabel: ready ? "蓝海晴" : $"CD{self.ActiveSkillCd}",
                    fallbackTitle: "蓝海晴主动技能",
                    tactical: ready ? "蓝海晴主动技能已就绪" : $"蓝海晴主动技能冷却中（剩余 {self.ActiveSkillCd} 轮）",
                    tone: ready ? CombatTagTone.Cyan : CombatTagTone.Blue,
                    priority: ready ? 13 : 35);
            }

            // 5. 怪物方标记 & 易伤 / 重点战斗状态
            if (markCount > 0 && !IsExcluded(PropMark))
            {
                consumedBuffIds.Add(PropMark);
                bool hasHawkeye = includeRelics && opponent != null && opponent.HasRelic(RelicHawkeye);
                bool hasShuriken = includeRelics && opponent != null && opponent.HasRelic(RelicShuriken);
                string syn = hasHawkeye && hasShuriken ? "，对手持有【鹰眼瞄具 + 忍术飞镖】"
                    : hasHawkeye ? "，对手持有【鹰眼瞄具】"
                    : hasShuriken ? "，对手持有【忍术飞镖】"
                    : "";
                buffMap.TryGetValue(PropMark, out var mBuff);
                if (mBuff.BuffId <= 0) mBuff = new CombatBuffSnapshot { BuffId = PropMark, Count = markCount, IsProperty = true, Name = "标记" };
                else mBuff.Count = Math.Max(mBuff.Count, markCount);
                AddBuffBadge(result, mBuff, hasHawkeye || hasShuriken ? "标记!" : "标记", "标记",
                    $"当前 {markCount} 层（受伤 +1{syn}）", CombatTagTone.Red, 8, isKey: true);
            }

            // Opponent synergy chips shown on the chip-holder side when relevant
            if (includeRelics && opponent != null && opponent.MarkCount > 0)
            {
                if (self.HasRelic(RelicHawkeye))
                    AddRelicBadge(result, self, RelicHawkeye, 2, "鹰眼", "鹰眼瞄具", "", "", "标记联动筹码", "对手身带标记，鹰眼瞄具生效", CombatTagTone.Gold, 19, isLit: true);
                if (self.HasRelic(RelicShuriken))
                    AddRelicBadge(result, self, RelicShuriken, 2, "飞镖", "忍术飞镖", "", "", "标记联动筹码", "对手身带标记，忍术飞镖生效", CombatTagTone.Gold, 20, isLit: true);
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMealShield, out var meal))
                AddBuffBadge(result, meal, "餐盾", "餐点护盾", "受到伤害 -3", CombatTagTone.Green, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffEquality, out var eq))
                AddBuffBadge(result, eq, "平等", "人人平等", "受到伤害 -10", CombatTagTone.Green, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffGuardOrb, out var orb))
                AddBuffBadge(result, orb, "宝珠", "守护宝珠", "防御力 +9", CombatTagTone.Blue, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffReverseScaleA, out var rsA))
                AddBuffBadge(result, rsA, "逆鳞", "逆鳞", "触发逆鳞强化状态", CombatTagTone.Gold, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffReverseScaleB, out var rsB))
                AddBuffBadge(result, rsB, "逆鳞", "逆鳞", "触发逆鳞强化状态", CombatTagTone.Gold, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffLakeKing, out var lake))
                AddBuffBadge(result, lake, "湖沼", "湖沼之王", "湖沼之王战斗加成", CombatTagTone.Blue, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffGoodLuck, out var luck))
                AddBuffBadge(result, luck, "好运", "好运", "受到伤害 -2", CombatTagTone.Green, 19, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBadLuck, out var badLuck))
                AddBuffBadge(result, badLuck, "霉运", "霉运", "受到伤害 +2", CombatTagTone.Red, 19, isKey: true);

            if (TryTakeBuff(buffMap, consumedBuffIds, PropTaunt, out var taunt))
                AddBuffBadge(result, taunt, "嘲讽", "嘲讽", "嘲讽目标状态", CombatTagTone.Red, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffPrecisionStrike, out var pStrike))
                AddBuffBadge(result, pStrike, "精打", "精准打击", "精准打击易伤/强化", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffInvestigateA, out var invA))
                AddBuffBadge(result, invA, "调查", "调查目标", "被标记为调查目标", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffInvestigateB, out var invB))
                AddBuffBadge(result, invB, "调查", "调查目标", "被标记为调查目标", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffAbyssMark, out var abyss))
                AddBuffBadge(result, abyss, "渊蚀", "渊蚀印记", "渊蚀印记效果生效", CombatTagTone.Purple, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIncorrectA, out var incA))
                AddBuffBadge(result, incA, "不正", "不正确", "带有不正确减益", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIncorrectB, out var incB))
                AddBuffBadge(result, incB, "不正", "不正确", "带有不正确减益", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffFragileCore, out var fragile))
                AddBuffBadge(result, fragile, "脆弱", "脆弱中枢", "受到额外易伤", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffCulprit, out var culprit))
                AddBuffBadge(result, culprit, "真凶", "真凶", "真凶标记状态", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffArmorBreakA, out var abA))
                AddBuffBadge(result, abA, "破甲", "护甲击碎", "防御大幅降低", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffArmorBreakB, out var abB))
                AddBuffBadge(result, abB, "破甲", "护甲击碎", "防御大幅降低", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffDragonRoar, out var roar))
                AddBuffBadge(result, roar, "龙哮", "龙之咆哮", "龙之咆哮效果", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBerserk, out var berserk))
                AddBuffBadge(result, berserk, "狂暴", "狂暴", "攻击强化狂暴状态", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffFrenzy, out var frenzy))
                AddBuffBadge(result, frenzy, "丧心", "丧心病狂", "极端强化状态", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffRedPoison, out var poison))
                AddBuffBadge(result, poison, "红毒", "赤红之毒", "赤红之毒持续伤害", CombatTagTone.Purple, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBlueCurse, out var curse))
                AddBuffBadge(result, curse, "蓝咒", "青之诅咒", "青之诅咒减益", CombatTagTone.Purple, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSuperVigorA, out var vigA))
                AddBuffBadge(result, vigA, "精力", "超强精力", "超强精力增益", CombatTagTone.Gold, 17, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSuperVigorB, out var vigB))
                AddBuffBadge(result, vigB, "精力", "超强精力", "超强精力增益", CombatTagTone.Gold, 17, isKey: true);

            // 6. 充能衍生筹码 & 防御筹码
            if (includeRelics)
            {
                if (self.HasRelic(RelicElectricSword))
                {
                    bool active = energy > 7;
                    if (active || energy > 0)
                    {
                        AddRelicBadge(result, self, RelicElectricSword, 2,
                            shortLabel: active ? "电流剑" : "电流",
                            fallbackTitle: "电流剑",
                            countText: active ? "+2" : (Num(energy) + "/8"),
                            roundText: "",
                            subtitle: active ? "充能 > 7 已生效" : $"充能 {energy}/8 未满",
                            tactical: active ? "充能超过 7 层，攻击力 +2" : $"充能超过 7 层时攻击 +2（当前 {energy}）",
                            tone: active ? CombatTagTone.Gold : CombatTagTone.Neutral,
                            priority: active ? 21 : 44,
                            isLit: active);
                    }
                }
                if (self.HasRelic(RelicRailgun) && energy >= 4)
                {
                    AddRelicBadge(result, self, RelicRailgun, 3, "电磁炮", "电磁炮", Num(energy), "✓",
                        $"充能 {energy}/4 已就绪", "充能 ≥ 4，电磁炮条件满足", CombatTagTone.Gold, 22, isLit: true);
                }
                if (self.HasRelic(RelicBufferShield))
                {
                    AddRelicBadge(result, self, RelicBufferShield, 2, "缓冲盾", "缓冲盾牌", "", "",
                        "防御型筹码", "持有缓冲盾牌", CombatTagTone.Blue, 33, isLit: true);
                }
            }

            // 7. 其他战斗属性层数
            if (crimeNum > 0 && !IsExcluded(PropCrime))
            {
                consumedBuffIds.Add(PropCrime);
                buffMap.TryGetValue(PropCrime, out var b);
                if (b.BuffId <= 0) b = new CombatBuffSnapshot { BuffId = PropCrime, Count = crimeNum, IsProperty = true, Name = "罪证" };
                else b.Count = Math.Max(b.Count, crimeNum);
                AddBuffBadge(result, b, "罪证", "罪证", $"当前 {crimeNum} 层罪证", CombatTagTone.Purple, 27, isKey: false);
            }
            if (cureCount > 0 && !IsExcluded(PropCure))
            {
                consumedBuffIds.Add(PropCure);
                buffMap.TryGetValue(PropCure, out var b);
                if (b.BuffId <= 0) b = new CombatBuffSnapshot { BuffId = PropCure, Count = cureCount, IsProperty = true, Name = "治愈" };
                else b.Count = Math.Max(b.Count, cureCount);
                AddBuffBadge(result, b, "治愈", "治愈", $"当前 {cureCount} 层治愈", CombatTagTone.Green, 28, isKey: false);
            }
            if (modifyNum > 0 && !IsExcluded(PropModify))
            {
                consumedBuffIds.Add(PropModify);
                buffMap.TryGetValue(PropModify, out var b);
                if (b.BuffId <= 0) b = new CombatBuffSnapshot { BuffId = PropModify, Count = modifyNum, IsProperty = true, Name = "改造" };
                else b.Count = Math.Max(b.Count, modifyNum);
                AddBuffBadge(result, b, "改造", "改造", $"当前 {modifyNum} 层改造", CombatTagTone.Cyan, 29, isKey: false);
            }
            if (uniqueNum > 0 && !IsExcluded(PropUnique))
            {
                consumedBuffIds.Add(PropUnique);
                buffMap.TryGetValue(PropUnique, out var b);
                if (b.BuffId <= 0) b = new CombatBuffSnapshot { BuffId = PropUnique, Count = uniqueNum, IsProperty = true, Name = "异思" };
                else b.Count = Math.Max(b.Count, uniqueNum);
                AddBuffBadge(result, b, "异思", "异思", $"当前 {uniqueNum} 层异思", CombatTagTone.Purple, 31, isKey: false);
            }

            // 通用英雄主动技能状态（非摩西/蓝海晴，技能就绪或在挑战确认阶段展示）
            if (!self.IsMonster && self.HeroId != HeroMoxi && self.HeroId != HeroLanHaiqing && self.ActiveSkillCd >= 0)
            {
                if (self.ActiveSkillCd == 0)
                {
                    AddSkillBadge(result, self,
                        shortLabel: "技能✓",
                        fallbackTitle: "主动技能",
                        tactical: "主动技能已就绪",
                        tone: CombatTagTone.Cyan,
                        priority: 32);
                }
                else if (isChallengePhase)
                {
                    AddSkillBadge(result, self,
                        shortLabel: $"CD{self.ActiveSkillCd}",
                        fallbackTitle: "主动技能",
                        tactical: $"主动技能冷却中（剩余 {self.ActiveSkillCd} 轮）",
                        tone: CombatTagTone.Neutral,
                        priority: 46);
                }
            }

            // 8. 其余全部活跃可见 Buff（带原生图标、层数、剩余轮数与完整描述）
            if (includeAllBuffs)
            {
                for (int i = 0; i < self.Buffs.Count; i++)
                {
                    var b = self.Buffs[i];
                    if (b.BuffId <= 0 || consumedBuffIds.Contains(b.BuffId) || IsExcluded(b.BuffId)) continue;
                    if (b.IsProperty && (b.Count <= 0 || b.BuffId == PropSalary)) continue;
                    string fullName = string.IsNullOrWhiteSpace(b.Name) ? ("Buff#" + b.BuffId) : b.Name.Trim();
                    string shortName = TrimShortLabel(fullName, 3);
                    AddBuffBadge(result, b, shortName, fullName, string.Empty, CombatTagTone.Neutral, 60 + i, isKey: false);
                }
            }

            // Stable priority sort
            for (int i = 1; i < result.Count; i++)
            {
                var cur = result[i];
                int j = i - 1;
                while (j >= 0 && result[j].Priority > cur.Priority)
                {
                    result[j + 1] = result[j];
                    j--;
                }
                result[j + 1] = cur;
            }

            if (result.Count > MaxRenderedBadges)
            {
                result.RemoveRange(MaxRenderedBadges, result.Count - MaxRenderedBadges);
            }
            return result;
        }

        private static void AddBuffBadge(
            List<CombatBadgeItem> into,
            CombatBuffSnapshot buff,
            string shortLabel,
            string fallbackTitle,
            string tactical,
            CombatTagTone tone,
            int priority,
            bool isKey,
            string countOverride = null)
        {
            string title = !string.IsNullOrWhiteSpace(buff.Name) ? buff.Name.Trim() : fallbackTitle;
            string countText = countOverride ?? (buff.Count > 0 ? Num(buff.Count) : string.Empty);
            string roundText = buff.Rounds > 0 ? Num(buff.Rounds) : string.Empty;
            string subtitle = BuildBuffSubtitle(buff.Count, buff.Rounds, buff.BuffId);

            into.Add(new CombatBadgeItem
            {
                Kind = CombatBadgeKind.Buff,
                Tone = tone,
                Priority = priority,
                SourceId = buff.BuffId,
                IconKey = buff.IconKey ?? string.Empty,
                RelicQuality = 0,
                IsLit = true,
                IsAntiCounter = false,
                IsKey = isKey,
                ShortLabel = shortLabel,
                CountText = countText,
                RoundText = roundText,
                Title = title,
                Subtitle = subtitle,
                TacticalSummary = tactical ?? string.Empty,
                OfficialDesc = buff.Desc ?? string.Empty,
            });
        }

        private static void AddRelicBadge(
            List<CombatBadgeItem> into,
            CombatUnitSnapshot self,
            int relicId,
            int defaultQuality,
            string shortLabel,
            string fallbackTitle,
            string countText,
            string roundText,
            string subtitle,
            string tactical,
            CombatTagTone tone,
            int priority,
            bool isLit)
        {
            CombatRelicSnapshot detail = default;
            bool hasDetail = self.RelicDetails != null && self.RelicDetails.TryGetValue(relicId, out detail);
            int quality = hasDetail && detail.Quality > 0 ? detail.Quality : defaultQuality;
            string title = hasDetail && !string.IsNullOrWhiteSpace(detail.Name) ? detail.Name.Trim() : fallbackTitle;
            string iconKey = hasDetail ? (detail.IconKey ?? string.Empty) : string.Empty;
            string officialDesc = hasDetail ? (detail.Desc ?? string.Empty) : string.Empty;

            into.Add(new CombatBadgeItem
            {
                Kind = CombatBadgeKind.Relic,
                Tone = tone,
                Priority = priority,
                SourceId = relicId,
                IconKey = iconKey,
                RelicQuality = quality,
                IsLit = isLit,
                IsAntiCounter = false,
                IsKey = true,
                ShortLabel = shortLabel,
                CountText = countText ?? string.Empty,
                RoundText = roundText ?? string.Empty,
                Title = title,
                Subtitle = subtitle ?? string.Empty,
                TacticalSummary = tactical ?? string.Empty,
                OfficialDesc = officialDesc,
            });
        }

        private static void AddSkillBadge(
            List<CombatBadgeItem> into,
            CombatUnitSnapshot self,
            string shortLabel,
            string fallbackTitle,
            string tactical,
            CombatTagTone tone,
            int priority)
        {
            bool ready = self.ActiveSkillCd == 0;
            string title = !string.IsNullOrWhiteSpace(self.ActiveSkillName) ? self.ActiveSkillName.Trim() : fallbackTitle;
            into.Add(new CombatBadgeItem
            {
                Kind = CombatBadgeKind.Skill,
                Tone = tone,
                Priority = priority,
                SourceId = self.ActiveSkillId,
                IconKey = string.Empty,
                RelicQuality = 0,
                IsLit = ready,
                IsAntiCounter = false,
                IsKey = ready || self.HeroId == HeroMoxi || self.HeroId == HeroLanHaiqing,
                ShortLabel = shortLabel,
                CountText = ready ? "✓" : Num(self.ActiveSkillCd),
                RoundText = ready ? "" : "CD",
                Title = title,
                Subtitle = ready ? "主动技能 · 已就绪" : $"主动技能 · 冷却 {self.ActiveSkillCd} 轮",
                TacticalSummary = tactical ?? string.Empty,
                OfficialDesc = self.ActiveSkillDesc ?? string.Empty,
            });
        }

        private static string BuildBuffSubtitle(int count, int rounds, int buffId)
        {
            string idTag = buffId > 0 ? $"#{buffId}" : "";
            if (count > 0 && rounds > 0) return $"{count} 层 · 剩余 {rounds} 轮  {idTag}".Trim();
            if (count > 0) return $"{count} 层  {idTag}".Trim();
            if (rounds > 0) return $"剩余 {rounds} 轮  {idTag}".Trim();
            return string.IsNullOrEmpty(idTag) ? "生效中" : $"生效中  {idTag}";
        }

        private static bool TryTakeBuff(Dictionary<int, CombatBuffSnapshot> map, HashSet<int> consumed, int buffId, out CombatBuffSnapshot snap)
        {
            if (map.TryGetValue(buffId, out snap))
            {
                consumed.Add(buffId);
                return true;
            }
            snap = default;
            return false;
        }

        private static int ReadBuffCount(Dictionary<int, CombatBuffSnapshot> map, int buffId)
        {
            return map.TryGetValue(buffId, out var snap) ? Math.Max(0, snap.Count) : 0;
        }

        private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string TrimShortLabel(string name, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string s = name.Trim();
            if (s.Length <= maxChars) return s;
            return s.Substring(0, maxChars);
        }
    }
}
