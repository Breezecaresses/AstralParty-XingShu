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
        // What the game counts there: 轮 or 回合. Empty stands for 轮.
        internal string RoundUnit;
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
    /// active Hero skills, and Counter/Anti-Counter status, supporting states excluded by number or by name
    /// and rich hover/detail descriptions.
    /// </summary>
    internal static class CombatDetailHudPolicy
    {
        internal const int MaxRenderedBadges = 24;
        private const int IdlePriority = 1000;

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
        internal const int BuffPlumage = 10460101;

        private const string CounterSuffix = "计数";
        private static readonly char[] ExclusionSeparators = { ',', '，', '、', ';', '；', '\r', '\n' };
        private static readonly char[] NumberSigns = { '#', '＃' };
        private static readonly char[] OpeningBrackets = { '(', '（' };

        // The numbers in what somebody has entered. Everything else in there is a name.
        internal static HashSet<int> ParseIdSet(string raw)
        {
            var set = new HashSet<int>();
            ReadExclusions(raw, set, null);
            return set;
        }

        // The names in it, as they were entered. Two that mean the same are there once.
        internal static List<string> ParseNames(string raw)
        {
            var names = new List<string>();
            ReadExclusions(raw, null, names);
            return names;
        }

        // The same names in the form that NameKey gives them, to look something up in.
        internal static HashSet<string> ParseNameKeys(string raw)
        {
            var keys = new HashSet<string>();
            List<string> names = ParseNames(raw);
            for (int i = 0; i < names.Count; i++) keys.Add(NameKey(names[i]));
            return keys;
        }

        // How it is stored: the numbers first, then the names.
        internal static string NormalizeExclusions(string raw)
        {
            string ids = SerializeIdSet(ParseIdSet(raw));
            string names = string.Join(",", ParseNames(raw));
            return ids.Length > 0 && names.Length > 0 ? ids + "," + names : ids + names;
        }

        private static void ReadExclusions(string raw, HashSet<int> ids, List<string> names)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            HashSet<string> seen = names != null ? new HashSet<string>() : null;
            string[] items = raw.Split(ExclusionSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < items.Length; i++)
            {
                // A name may have spaces inside. Numbers may be separated by nothing else.
                string[] words = items[i].Trim().TrimStart(NumberSigns).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) continue;
                bool numbers = true;
                for (int j = 0; j < words.Length && numbers; j++) numbers = IsNumber(words[j]);
                if (!numbers)
                {
                    if (names == null) continue;
                    string name = string.Join(" ", words);
                    if (seen.Add(NameKey(name))) names.Add(name);
                    continue;
                }
                if (ids == null) continue;
                for (int j = 0; j < words.Length; j++)
                {
                    if (int.TryParse(words[j].TrimStart(NumberSigns), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0) ids.Add(id);
                }
            }
        }

        // One that is too long or below 0 is of no use, but it is no name either.
        private static bool IsNumber(string word)
        {
            string digits = word.TrimStart(NumberSigns);
            int start = digits.StartsWith("-", StringComparison.Ordinal) ? 1 : 0;
            if (digits.Length == start) return false;
            for (int i = start; i < digits.Length; i++)
            {
                if (digits[i] < '0' || digits[i] > '9') return false;
            }
            return true;
        }

        // What is left of a name when two are compared: no spaces, no capitals, and neither brackets nor 计数 at the end.
        internal static string NameKey(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string key = name.Trim().Replace(" ", "").Replace("\u3000", "").Replace("\u00A0", "").ToLowerInvariant();
            while (true)
            {
                int end = key.Length;
                if (key[end - 1] == ')' || key[end - 1] == '）') end = key.LastIndexOfAny(OpeningBrackets);
                else if (key.EndsWith(CounterSuffix, StringComparison.Ordinal)) end -= CounterSuffix.Length;
                // Nothing at the end, or nothing but that.
                if (end <= 0 || end == key.Length) return key;
                key = key.Substring(0, end);
            }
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
            HashSet<int> excludedBuffIds = null,
            HashSet<string> excludedNames = null,
            bool attacks = true)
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
                AddBuffBadge(result, inv, "无敌", "无敌", "不会受到伤害", CombatTagTone.Gold, 2, isKey: true);

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMouseShieldPve, out var mShieldPve))
                AddBuffBadge(result, mShieldPve, "鼠盾", "鼠鼠护盾（PVE）", "下次受到的伤害 -99", CombatTagTone.Green, 4, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMouseShieldPvp, out var mShieldPvp))
                AddBuffBadge(result, mShieldPvp, "鼠盾", "鼠鼠护盾（PVP）", "下次受到的伤害 -3", CombatTagTone.Green, 4, isKey: true);

            // 气垫 (安全气囊 50086) + 充能层数 (10014)
            bool hasAirbag = includeRelics && self.HasRelic(RelicAirbag);
            if (hasAirbag)
            {
                bool ready = energy >= 6;
                AddRelicBadge(
                    result,
                    self,
                    RelicAirbag,
                    defaultQuality: 2,
                    shortLabel: ready ? "气垫✓" : "气垫",
                    fallbackTitle: "安全气囊（气垫）",
                    countText: ready ? Num(energy) : (Num(energy) + "/6"),
                    roundText: ready ? "✓" : "",
                    subtitle: ready ? $"充能 {energy}/6 已就绪" : $"充能 {energy}/6 未满",
                    tactical: "受到超过当前生命值的伤害时，消耗 6 层充能，这次伤害变为 0",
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
                AddBuffBadge(result, energyBuff, "充能", "充能", energyTactical, CombatTagTone.Cyan, hasAirbag ? 6 : 18, isKey: true, adds: hasAirbag);
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBlock, out var block))
                AddBuffBadge(result, block, "格挡", "格挡", "不会受到伤害，被挑战后解除", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSturdy, out var sturdy))
                AddBuffBadge(result, sturdy, "坚固", "坚固", "单次最多受到 1 点伤害", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIronBarrel, out var barrel))
                AddBuffBadge(result, barrel, "铁箍", "铁箍", "每次最多受到 1 点伤害", CombatTagTone.Green, 7, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffDeepRefit, out var deepRefit))
                AddBuffBadge(result, deepRefit, "深改", "深度改造", "受到的伤害降低为 0", CombatTagTone.Green, 8, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffEvade, out var evade))
                AddBuffBadge(result, evade, "闪身", "闪身", "战斗时总是选择闪避", CombatTagTone.Cyan, 9, isKey: true);

            // 2. 反击 & 禁止反击
            // The game marks the one who cannot be hit back, not the one who cannot hit back.
            bool stopped = !attacks && opponent != null && opponent.CanNotFightBack;
            if (self.CanNotFightBack)
            {
                result.Add(new CombatBadgeItem
                {
                    Kind = CombatBadgeKind.Counter,
                    Tone = CombatTagTone.Gold,
                    Priority = 6,
                    SourceId = 0,
                    IsLit = true,
                    IsAntiCounter = true,
                    IsKey = true,
                    ShortLabel = "禁反击",
                    CountText = "",
                    RoundText = "",
                    Title = "禁止反击",
                    Subtitle = "本次攻击生效",
                    TacticalSummary = "本次攻击不会被对方反击",
                    OfficialDesc = string.Empty,
                });
            }
            if (self.IsMonster && !attacks)
            {
                if (self.CanCounter && !stopped)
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
            else if (!self.IsMonster)
            {
                if (counterCount > 0 && !IsExcluded(PropCounter))
                {
                    consumedBuffIds.Add(PropCounter);
                    buffMap.TryGetValue(PropCounter, out var cBuff);
                    if (cBuff.BuffId <= 0) cBuff = new CombatBuffSnapshot { BuffId = PropCounter, Count = counterCount, IsProperty = true, Name = "反击" };
                    else cBuff.Count = Math.Max(cBuff.Count, counterCount);
                    AddBuffBadge(result, cBuff, "反击", "反击", stopped ? "对方的本次攻击无法被反击" : $"拥有 {counterCount} 层反击", CombatTagTone.Gold, 9, isKey: true, blocked: stopped);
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
                        subtitle: "反击类筹码",
                        tactical: "每轮第一次被挑战后，立即反击对方；攻击力 +1，防御力 +1",
                        tone: CombatTagTone.Gold,
                        priority: 15,
                        isLit: !stopped);
                }
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSkyRocket, out var rocket))
                AddBuffBadge(result, rocket, "禁反", "高升炮", "无法反击", CombatTagTone.Gold, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffHideAura, out var hideAura))
                AddBuffBadge(result, hideAura, "遮蔽", "遮蔽气息", "无法被挑战，无法被反击，不会受到伤害", CombatTagTone.Cyan, 16, isKey: true);

            if (includeRelics && self.HasRelic(RelicAdrenalineEff))
            {
                bool low = self.MaxHp <= 0 || self.Hp * 2 <= self.MaxHp;
                AddRelicBadge(result, self, RelicAdrenalineEff, 2, "肾上腺", "肾上腺素·高效", "", "", low ? "禁反击筹码" : "生命值高于上限的一半", "生命值不超过上限的一半时，攻击力 +8，且无法被反击", CombatTagTone.Gold, 25, isLit: low);
            }
            if (includeRelics && self.HasRelic(RelicTwinKoi))
            {
                AddRelicBadge(result, self, RelicTwinKoi, 3, "双鲤", "交错双鲤", "", "", "禁反击筹码", "攻击骰点只会是 6 点，且无法被反击", CombatTagTone.Gold, 26, isLit: attacks);
            }

            // 3. 摩西 (125) 专属 Buff 层数 & 技能
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiPrecision, out var moxiPrec))
            {
                int stacks = moxiPrec.Count;
                AddBuffBadge(result, moxiPrec, "精密", "精密技巧",
                    $"第 {stacks}/3 层：攻击 +{stacks * 2}，闪避最小骰点 +{stacks}",
                    CombatTagTone.Gold, 10, isKey: true, countOverride: $"{stacks}/3", adds: true);
            }
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiPrecisionAtk, out var moxiAtk))
                AddBuffBadge(result, moxiAtk, "精攻", "精密攻击", "下次交战时攻击力 +4", CombatTagTone.Gold, 11, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiFlawPve, out var flawPve))
                AddBuffBadge(result, flawPve, "破绽", "摩西破绽（PVE）", "与摩西交战时，攻击和防御骰点变为 0", CombatTagTone.Red, 10, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMoxiFlawPvp, out var flawPvp))
                AddBuffBadge(result, flawPvp, "破绽", "摩西破绽（PVP）", "下一次交战时，攻击和防御骰点最大为 3", CombatTagTone.Red, 10, isKey: true);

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
                AddBuffBadge(result, lhqPve, "虚弱", "虚弱印记（蓝海晴）", "受到的伤害 +1，被击倒时蓝海晴获得 3 星币", CombatTagTone.Red, 10, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffLanHaiqingMarkPvp, out var lhqPvp))
                AddBuffBadge(result, lhqPvp, "宿命", "宿命回响（蓝海晴）", "受到的伤害 +1，被击倒时蓝海晴获得 4 星币", CombatTagTone.Red, 10, isKey: true);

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
                bool hasHawkeye = includeRelics && !attacks && opponent != null && opponent.HasRelic(RelicHawkeye);
                bool hasShuriken = includeRelics && self.IsMonster && opponent != null && opponent.HasRelic(RelicShuriken);
                string syn = hasHawkeye && hasShuriken ? "，对手持有【鹰眼瞄具 + 忍术飞镖】"
                    : hasHawkeye ? "，对手持有【鹰眼瞄具】"
                    : hasShuriken ? "，对手持有【忍术飞镖】"
                    : "";
                buffMap.TryGetValue(PropMark, out var mBuff);
                if (mBuff.BuffId <= 0) mBuff = new CombatBuffSnapshot { BuffId = PropMark, Count = markCount, IsProperty = true, Name = "标记" };
                else mBuff.Count = Math.Max(mBuff.Count, markCount);
                AddBuffBadge(result, mBuff, hasHawkeye || hasShuriken ? "标记!" : "标记", "标记",
                    $"受到的伤害 +1{syn}", CombatTagTone.Red, 8, isKey: true, adds: syn.Length > 0);
            }

            // Opponent synergy chips shown on the chip-holder side when relevant
            // This one puts a mark on whoever it hits, so it always counts, but only for the one who attacks.
            if (includeRelics && attacks && self.HasRelic(RelicHawkeye))
                AddRelicBadge(result, self, RelicHawkeye, 2, "鹰眼", "鹰眼瞄具", "", "", "标记联动筹码", "攻击时先施加 1 层标记，再按标记层数的 2 倍增加攻击力", CombatTagTone.Gold, 19, isLit: true);
            if (includeRelics && opponent != null && opponent.MarkCount > 0)
            {
                if (opponent.IsMonster && self.HasRelic(RelicShuriken))
                    AddRelicBadge(result, self, RelicShuriken, 2, "飞镖", "忍术飞镖", "", "", "标记联动筹码", "出牌数 +1；对怪物使用伤害效果牌时，额外造成标记层数的伤害", CombatTagTone.Gold, 20, isLit: true);
            }

            if (TryTakeBuff(buffMap, consumedBuffIds, BuffMealShield, out var meal))
                AddBuffBadge(result, meal, "餐盾", "餐点护盾", "受到的伤害 -3，抵挡一次后消失", CombatTagTone.Green, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffEquality, out var eq))
                AddBuffBadge(result, eq, "平等", "人人平等", "下次受到的伤害 -10", CombatTagTone.Green, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffGuardOrb, out var orb))
                AddBuffBadge(result, orb, "宝珠", "守护宝珠", "防御力 +9，受伤后移除", CombatTagTone.Blue, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffReverseScaleA, out var rsA))
                AddBuffBadge(result, rsA, "逆鳞", "逆鳞", "每层攻击力 +2，受到的伤害 -2", CombatTagTone.Gold, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffReverseScaleB, out var rsB))
                AddBuffBadge(result, rsB, "逆鳞", "逆鳞", "每层攻击力 +2，受到的伤害 -2", CombatTagTone.Gold, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffLakeKing, out var lake))
                AddBuffBadge(result, lake, "湖沼", "湖沼之王", "每层攻击力 +1，受到的伤害 -1", CombatTagTone.Blue, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffGoodLuck, out var luck))
                AddBuffBadge(result, luck, "好运", "好运", "下次受到的伤害 -2", CombatTagTone.Green, 19, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBadLuck, out var badLuck))
                AddBuffBadge(result, badLuck, "霉运", "霉运", "下次受到的伤害 +2", CombatTagTone.Red, 19, isKey: true);

            if (TryTakeBuff(buffMap, consumedBuffIds, PropTaunt, out var taunt))
                AddBuffBadge(result, taunt, "嘲讽", "嘲讽", "只能向嘲讽自己的角色移动，无法攻击其他角色", CombatTagTone.Red, 14, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffPrecisionStrike, out var pStrike))
                AddBuffBadge(result, pStrike, "精打", "精准打击", "受到轨道轰炸的伤害 +1", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffInvestigateA, out var invA))
                AddBuffBadge(result, invA, "调查", "调查目标", "被击倒时触发秘密调查", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffInvestigateB, out var invB))
                AddBuffBadge(result, invB, "调查", "调查目标", "被击倒时触发秘密调查", CombatTagTone.Red, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffAbyssMark, out var abyss))
                AddBuffBadge(result, abyss, "渊蚀", "渊蚀印记", "每层使魔渊触须和赛克斯造成的伤害 +1", CombatTagTone.Purple, 12, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIncorrectA, out var incA))
                AddBuffBadge(result, incA, "不正", "不正确", "希罗攻击该单位时攻击力 +3", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffIncorrectB, out var incB))
                AddBuffBadge(result, incB, "不正", "不正确", "希罗攻击该单位时攻击力 +2", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffFragileCore, out var fragile))
                AddBuffBadge(result, fragile, "脆弱", "脆弱中枢", "每次受到伤害后，本轮受到的伤害 +1", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffCulprit, out var culprit))
                AddBuffBadge(result, culprit, "真凶", "真凶", "攻击力 +2，受到的伤害 +2", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffArmorBreakA, out var abA))
                AddBuffBadge(result, abA, "破甲", "护甲击碎", "防御力 -3", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffArmorBreakB, out var abB))
                AddBuffBadge(result, abB, "破甲", "护甲击碎", "防御力 -2", CombatTagTone.Red, 13, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffDragonRoar, out var roar))
                AddBuffBadge(result, roar, "龙哮", "龙之咆哮", "防御力 -3，移动速度 -9", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBerserk, out var berserk))
                AddBuffBadge(result, berserk, "狂暴", "狂暴", "攻击力 +3，受到的伤害 +1", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffFrenzy, out var frenzy))
                AddBuffBadge(result, frenzy, "丧心", "丧心病狂", "攻击力 +5，对方无法闪避；如果没有击倒对方，自己会被击倒", CombatTagTone.Red, 15, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffRedPoison, out var poison))
                AddBuffBadge(result, poison, "红毒", "赤红之毒", "每回合受到 1 点伤害", CombatTagTone.Purple, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffBlueCurse, out var curse))
                AddBuffBadge(result, curse, "蓝咒", "青之诅咒", "防御力 -2", CombatTagTone.Purple, 16, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSuperVigorA, out var vigA))
                AddBuffBadge(result, vigA, "精力", "超强精力", "每层攻击力 +2，被挑战后减少 1 层", CombatTagTone.Gold, 17, isKey: true);
            if (TryTakeBuff(buffMap, consumedBuffIds, BuffSuperVigorB, out var vigB))
                AddBuffBadge(result, vigB, "精力", "超强精力", "每层攻击力 +2，被挑战后减少 1 层", CombatTagTone.Gold, 17, isKey: true);

            // 6. 充能衍生筹码 & 防御筹码
            if (includeRelics)
            {
                if (self.HasRelic(RelicElectricSword))
                {
                    bool active = energy > 7;
                    if (active || energy > 0)
                    {
                        AddRelicBadge(result, self, RelicElectricSword, 2,
                            shortLabel: "电流剑",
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
                        $"充能 {energy}/4 已就绪", "攻击力 +2；挑战怪物后消耗 4 层充能，对该地块所有怪物造成当前攻击力 50% 的伤害", CombatTagTone.Gold, 22, isLit: true);
                }
                if (self.HasRelic(RelicBufferShield))
                {
                    AddRelicBadge(result, self, RelicBufferShield, 2, "缓冲盾", "缓冲盾牌", "", "",
                        "防御型筹码", "被攻击时，获得 2 层治愈与 3 星币", CombatTagTone.Blue, 33, isLit: !attacks);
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
                if (b.BuffId <= 0) b = new CombatBuffSnapshot { BuffId = PropUnique, Count = uniqueNum, IsProperty = true, Name = "心智" };
                else b.Count = Math.Max(b.Count, uniqueNum);
                AddBuffBadge(result, b, "心智", "心智", $"当前 {uniqueNum} 层心智", CombatTagTone.Purple, 31, isKey: false);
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
                    string fullName = string.IsNullOrWhiteSpace(b.Name) ? "未知状态" : b.Name.Trim();
                    string shortName = string.IsNullOrWhiteSpace(b.Name) ? "未知" : TrimShortLabel(fullName, 3);
                    // What it adds in this fight stands at the very end of what the game says about it.
                    string tactical = b.BuffId == BuffPlumage ? "与铜盏孔雀交战时，每比它多 1 层，攻击力 +2、防御力 +2" : string.Empty;
                    bool adds = tactical.Length > 0;
                    AddBuffBadge(result, b, shortName, fullName, adds ? tactical : "暂时读不到这个状态的说明", CombatTagTone.Neutral, 60 + i, isKey: false, adds: adds);
                }
            }

            // Before the rest is cut off, so that what is left out takes no place away from anything else.
            if (excludedNames != null && excludedNames.Count > 0) RemoveNamed(result, excludedNames);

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

        // By what the player sees. A chip or a skill of the same name stays.
        private static void RemoveNamed(List<CombatBadgeItem> badges, HashSet<string> keys)
        {
            for (int i = badges.Count - 1; i >= 0; i--)
            {
                CombatBadgeItem badge = badges[i];
                if (badge.Kind != CombatBadgeKind.Buff && badge.Kind != CombatBadgeKind.Counter) continue;
                if (keys.Contains(NameKey(badge.Title)) || keys.Contains(NameKey(badge.ShortLabel))) badges.RemoveAt(i);
            }
        }

        // tactical: what it means in this fight. Where that is no more than what the game itself says about the state, it only
        // stands in for that text, for when it cannot be read. adds: it is more.
        private static void AddBuffBadge(
            List<CombatBadgeItem> into,
            CombatBuffSnapshot buff,
            string shortLabel,
            string fallbackTitle,
            string tactical,
            CombatTagTone tone,
            int priority,
            bool isKey,
            string countOverride = null,
            bool adds = false,
            bool blocked = false)
        {
            string title = !string.IsNullOrWhiteSpace(buff.Name) ? buff.Name.Trim() : fallbackTitle;
            string countText = countOverride ?? (buff.Count > 0 ? Num(buff.Count) : string.Empty);
            string roundText = buff.Rounds > 0 ? Num(buff.Rounds) : string.Empty;
            string subtitle = BuildBuffSubtitle(buff);
            bool idle = IsIdle(buff.BuffId, buff.Count, buff.Desc);
            if (idle)
            {
                // Behind everything that does something, and without the bonus of layers that are not there.
                countText = string.Empty;
                if (adds) tactical = "当前没有层数，暂无加成";
                priority += IdlePriority;
                isKey = false;
            }

            into.Add(new CombatBadgeItem
            {
                Kind = CombatBadgeKind.Buff,
                Tone = tone,
                Priority = priority,
                SourceId = buff.BuffId,
                IconKey = buff.IconKey ?? string.Empty,
                RelicQuality = 0,
                IsLit = !idle && !blocked,
                IsAntiCounter = false,
                IsKey = isKey,
                ShortLabel = shortLabel,
                CountText = countText,
                RoundText = roundText,
                Title = title,
                Subtitle = subtitle,
                TacticalSummary = adds || blocked || string.IsNullOrWhiteSpace(buff.Desc) ? tactical ?? string.Empty : string.Empty,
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
                TacticalSummary = string.IsNullOrWhiteSpace(officialDesc) ? tactical ?? string.Empty : string.Empty,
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
                TacticalSummary = string.IsNullOrWhiteSpace(self.ActiveSkillDesc) ? tactical ?? string.Empty : string.Empty,
                OfficialDesc = self.ActiveSkillDesc ?? string.Empty,
            });
        }

        // Some states stay with a player after their last layer is gone, and passives are there before the first one. Without layers
        // they do nothing. The number alone does not tell: most states that work have none either, only their text does.
        internal static bool IsIdle(int buffId, int count, string desc) => count <= 0 && (buffId == BuffMoxiPrecision || CountsUp(desc));

        // A counter that starts over ("累计移动点数") is not one of these: at 0 it may just have given what it gives.
        internal static bool CountsUp(string desc) => !string.IsNullOrEmpty(desc)
            && (desc.IndexOf("每层使", StringComparison.Ordinal) >= 0 || desc.IndexOf("层时", StringComparison.Ordinal) >= 0 || desc.IndexOf("累计增加", StringComparison.Ordinal) >= 0);

        // Not every number means layers. Some count cards, steps or coins, and only the text of the game says which.
        // It does not for these six, but speaks of their layers elsewhere.
        internal static bool CountsLayers(int buffId, string desc) => buffId == PropCure || buffId == PropMark || buffId == PropCounter || buffId == PropUnique || buffId == PropCrime || buffId == PropEnergy
            || string.IsNullOrEmpty(desc) || desc.IndexOf('层') >= 0;

        private static string BuildBuffSubtitle(CombatBuffSnapshot buff)
        {
            bool layers = CountsLayers(buff.BuffId, buff.Desc);
            string count = buff.Count <= 0 && !IsIdle(buff.BuffId, buff.Count, buff.Desc) ? "" : layers ? $"{buff.Count} 层" : $"当前 {buff.Count}";
            string rounds = buff.Rounds <= 0 ? "" : $"剩余 {buff.Rounds} {(string.IsNullOrEmpty(buff.RoundUnit) ? "轮" : buff.RoundUnit)}";
            return count.Length > 0 && rounds.Length > 0 ? count + " · " + rounds : count.Length + rounds.Length > 0 ? count + rounds : "生效中";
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
