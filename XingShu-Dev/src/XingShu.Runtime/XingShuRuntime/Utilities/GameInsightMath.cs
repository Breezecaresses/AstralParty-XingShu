using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Utilities
{
    internal sealed class FannyEventChoiceEntry
    {
        internal long PlayerId;
        internal string PlayerName;
        internal int Round;
        internal int[] OfferedEventIds;
        internal int ChosenEventId;
        internal int UnchosenEventId;
        internal bool IsDuplicateOffer;
        internal bool IsPending;
        internal double UpdatedRealTime;
    }

    internal sealed class FannyEventChoiceState
    {
        internal const double DefaultNoticeHoldSeconds = 20.0d;
        private readonly List<FannyEventChoiceEntry> _entries = new List<FannyEventChoiceEntry>();

        internal FannyEventChoiceEntry LatestEntry => _entries.Count > 0 ? _entries[_entries.Count - 1] : null;
        internal int Count => _entries.Count;

        internal void Clear()
        {
            _entries.Clear();
        }

        internal void RecordOffer(long playerId, string playerName, int round, IList<int> offeredEventIds, double realNow)
        {
            if (playerId <= 0 || offeredEventIds == null || offeredEventIds.Count == 0) return;
            var ids = new List<int>(offeredEventIds.Count);
            for (int i = 0; i < offeredEventIds.Count; i++)
            {
                int id = offeredEventIds[i];
                // Preserve duplicate slots: the official server draws Fanny's 2 events with replacement
                // (e.g. [30013, 30013]), so deduplicating would erase the second option.
                if (id > 0) ids.Add(id);
            }
            if (ids.Count == 0) return;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var existing = _entries[i];
                if (existing.PlayerId == playerId && existing.IsPending && existing.Round == round)
                {
                    existing.PlayerName = string.IsNullOrEmpty(playerName) ? existing.PlayerName : playerName;
                    if (existing.OfferedEventIds == null || ids.Count >= existing.OfferedEventIds.Length)
                    {
                        existing.OfferedEventIds = ids.ToArray();
                    }
                    existing.UpdatedRealTime = realNow;
                    return;
                }
            }

            _entries.Add(new FannyEventChoiceEntry
            {
                PlayerId = playerId,
                PlayerName = string.IsNullOrEmpty(playerName) ? ("P" + playerId) : playerName,
                Round = round,
                OfferedEventIds = ids.ToArray(),
                ChosenEventId = 0,
                UnchosenEventId = 0,
                IsDuplicateOffer = false,
                IsPending = true,
                UpdatedRealTime = realNow,
            });
            if (_entries.Count > 12) _entries.RemoveAt(0);
        }

        internal FannyEventChoiceEntry RecordSelection(long playerId, int chosenEventId, double realNow)
        {
            if (playerId <= 0 || chosenEventId <= 0) return null;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.PlayerId != playerId) continue;
                if (e.IsPending)
                {
                    e.ChosenEventId = chosenEventId;
                    e.IsPending = false;
                    e.UpdatedRealTime = realNow;
                    e.UnchosenEventId = ResolveOtherEventId(e.OfferedEventIds, chosenEventId);
                    e.IsDuplicateOffer = e.UnchosenEventId > 0 && e.UnchosenEventId == chosenEventId;
                    return e;
                }
            }
            return null;
        }

        internal static int ResolveOtherEventId(int[] offeredEventIds, int chosenEventId)
        {
            if (offeredEventIds == null || offeredEventIds.Length < 2) return 0;
            bool consumedChosen = false;
            int fallbackOther = 0;
            for (int i = 0; i < offeredEventIds.Length; i++)
            {
                int id = offeredEventIds[i];
                if (id <= 0) continue;
                if (!consumedChosen && id == chosenEventId)
                {
                    consumedChosen = true;
                    continue;
                }
                if (id != chosenEventId)
                {
                    return id;
                }
                if (fallbackOther == 0)
                {
                    fallbackOther = id;
                }
            }
            return fallbackOther;
        }

        internal bool HasVisibleNotice(double realNow, double holdSeconds = DefaultNoticeHoldSeconds)
        {
            var latest = LatestEntry;
            if (latest == null) return false;
            if (latest.IsPending) return true;
            return realNow - latest.UpdatedRealTime <= holdSeconds;
        }
    }

    internal struct MimiSkillSummary
    {
        internal int HandCount;
        internal int BattleCardCount;
        internal int ExpectedStarCoins;
        internal int ExpectedDrawCount;
        internal bool HasVitaminPill;
        internal int CurrentHealStacks;
        internal int ExpectedHealGain;
        internal int ProjectedHealStacks;
        internal int UtilityKnifeCount;
        internal int ProjectedKnifeBonusAtk;
        internal int ActiveSkillCd;
    }

    internal struct StackedDamageInput
    {
        internal int BasePanelAtk;
        internal int Hp;
        internal int MaxHp;
        internal int ExtraMaxHp;
        internal int Gold;
        internal int HealStacks;
        internal int StarlightStacks;
        internal int ElectricStacks;
        internal int SuperEnergyStacks;
        internal bool HasBlueCurse;
        internal int MaxMonsterMarkStacks;
        internal int MaxMonsterDefense;
        internal bool HasBossMonster;
        internal bool AnyTargetSlowed;
        internal string MarkTargetName;
        internal ICollection<int> OwnedRelics;
    }

    internal struct StackedDamageSummary
    {
        internal bool HasAnyRelevantEffect;
        internal int BasePanelAtk;
        internal int NonTargetCombatBonusAtk;
        internal int MonsterAttackBonusAtk;
        internal int MarkBonusVsTargetAtk;
        internal int TotalAttackGeneral;
        internal int TotalAttackVsMonster;
        internal int EffectCardBonusDmg;
        internal int GoldenStarBossBonusDmg;
        internal int RailgunAoeDmg;
        internal string BreakdownText;
    }

    internal static class GameInsightMath
    {
        internal const int FannyHeroId = 102;
        internal const int FannyPotentialSkillId = 10202;
        internal const int MimiHeroId = 108;

        // Verified chip IDs from gameCatalog / StaticConfigure
        internal const int ChipSandwichDelicious = 50009;   // 夹心饼干-美味: 每2点额外HP上限 ATK+1
        internal const int ChipUtilityKnifeBasic = 50010;   // 美工刀-初级: 满血时ATK+2且攻击额外+治愈层数
        internal const int ChipUtilityKnifeSharp = 50011;   // 美工刀-锋利: 满血时ATK+4且攻击额外+治愈层数
        internal const int ChipFlashlightStrong = 50013;    // 手电筒-强光: 攻怪每4层星光 ATK+1
        internal const int ChipMedkitBasic = 50021;         // 医疗箱-紧急治疗: 回合开始+1治愈
        internal const int ChipMedkitFull = 50022;          // 医疗箱-完备治疗: 回合开始+3治愈
        internal const int ChipAdrenaline = 50024;          // 肾上腺素-高效: HP<=50% ATK+8 且无法被反击
        internal const int ChipVitaminPill = 50027;         // 维生素药丸: 每获1牌 +1治愈
        internal const int ChipSmallFan = 50030;            // 手持风扇-小: 开主动技能后对6格怪+1标记
        internal const int ChipMarkSpray = 50032;           // 标记喷罐: 效果牌伤怪后+1标记
        internal const int ChipDeliciousCandy = 50033;      // 可口糖果: 打出手牌+1治愈；满血时本回合出牌数+1（每回合最多1次）
        internal const int ChipBigMeatStew = 50034;         // 大碗炖肉: 回合开始时5格内所有角色+1治愈并回1血（可触发友情徽章）
        internal const int ChipVengeanceHalberd = 50038;    // 复仇之戟: 青之诅咒 ATK+5
        internal const int ChipPiercingGun = 50039;         // 贯穿之铳: 效果牌额外加目标防御
        internal const int ChipFriendshipBadge = 50041;     // 友情徽章: 转账或治疗友方（含炖肉自疗）双方+2治愈
        internal const int ChipStarCoinHammer = 50043;      // 星币锤: 星币>20 攻击+floor(星币*30%)
        internal const int ChipHawkeyeSight = 50044;        // 鹰眼瞄具: 攻击先加1标记并增(目标标记)*2攻
        internal const int ChipNinjutsuDart = 50045;        // 忍术飞镖: 效果伤害牌额外+目标标记层数
        internal const int ChipTargetMark = 50046;          // 标靶: ATK+1, 每回合对4格内最先行动/最近怪+1标记
        internal const int ChipMagicQuiver = 50047;         // 魔法箭袋: 每回合首次对有标记怪用效果牌先叠1标并复制返手
        internal const int ChipBigFan = 50048;              // 手持风扇-大: 开主动技能后+1牌并对6格怪+1标记
        internal const int ChipBasicSight = 50052;          // 普通瞄具: ATK+2，攻击时施加1层标记
        internal const int ChipIronAnchor = 50053;          // 大铁锚: 受伤+1攻，回合开始-1（倒地起身保留）
        internal const int ChipSurgingWard = 50056;         // 惊涛御守: 用效果牌扣1血，获牌回1血
        internal const int ChipSnakeDoll = 50060;           // 小蛇玩偶: 受伤后减伤2、加攻2，持续至下次行动开始
        internal const int ChipSportWristband = 50073;      // 运动手环: ATK+1, 防御方移速受影响+4
        internal const int ChipGoldenShootingStar = 50079;  // 金色飞星: 放过怪造成2伤, 首领额外+星光层数
        internal const int ChipBookmark = 50081;            // 书签: 效果牌伤害+2
        internal const int ChipWhetstone = 50082;           // 磨刀石: HP<=50% ATK+4，受伤-1
        internal const int ChipElectricSword = 50085;       // 电流剑: 电流>7 ATK+2
        internal const int ChipRailgun = 50091;             // 电磁炮: ATK+2, 挑战后耗4电流对同格怪造成50%攻
        internal const int ChipPerfectBranch = 50096;       // 完美的树枝: 每层超强精力 ATK+2

        internal static MimiSkillSummary ComputeMimiSkill(
            int handCount,
            int battleCardCount,
            bool hasVitaminPill,
            int currentHealStacks,
            int utilityKnifeCount,
            int activeSkillCd = 0)
        {
            int cleanHand = Math.Max(0, handCount);
            int cleanBattle = Math.Max(0, Math.Min(cleanHand, battleCardCount));
            int drawCount = cleanHand + 1;
            int healGain = hasVitaminPill ? drawCount : 0;
            int totalHeal = Math.Max(0, currentHealStacks) + healGain;
            int knifeCount = Math.Max(0, utilityKnifeCount);
            return new MimiSkillSummary
            {
                HandCount = cleanHand,
                BattleCardCount = cleanBattle,
                ExpectedStarCoins = cleanBattle,
                ExpectedDrawCount = drawCount,
                HasVitaminPill = hasVitaminPill,
                CurrentHealStacks = Math.Max(0, currentHealStacks),
                ExpectedHealGain = healGain,
                ProjectedHealStacks = totalHeal,
                UtilityKnifeCount = knifeCount,
                ProjectedKnifeBonusAtk = healGain * knifeCount,
                ActiveSkillCd = Math.Max(0, activeSkillCd),
            };
        }

        internal static StackedDamageSummary ComputeStackedDamage(StackedDamageInput input)
        {
            var relics = input.OwnedRelics;
            if (relics == null || relics.Count == 0)
            {
                return new StackedDamageSummary
                {
                    HasAnyRelevantEffect = false,
                    BasePanelAtk = input.BasePanelAtk,
                    TotalAttackGeneral = input.BasePanelAtk,
                    TotalAttackVsMonster = input.BasePanelAtk,
                    BreakdownText = "",
                };
            }

            bool hasKnifeBasic = relics.Contains(ChipUtilityKnifeBasic);
            bool hasKnifeSharp = relics.Contains(ChipUtilityKnifeSharp);
            bool hasFlashlight = relics.Contains(ChipFlashlightStrong);
            bool hasHawkeye = relics.Contains(ChipHawkeyeSight);
            bool hasBasicSight = relics.Contains(ChipBasicSight);
            bool hasDart = relics.Contains(ChipNinjutsuDart);
            bool hasTarget = relics.Contains(ChipTargetMark);
            bool hasQuiver = relics.Contains(ChipMagicQuiver);
            bool hasMarkSpray = relics.Contains(ChipMarkSpray);
            bool hasSmallFan = relics.Contains(ChipSmallFan);
            bool hasBigFan = relics.Contains(ChipBigFan);
            bool hasGoldenStar = relics.Contains(ChipGoldenShootingStar);
            bool hasHammer = relics.Contains(ChipStarCoinHammer);
            bool hasAdrenaline = relics.Contains(ChipAdrenaline);
            bool hasWhetstone = relics.Contains(ChipWhetstone);
            bool hasSandwich = relics.Contains(ChipSandwichDelicious);
            bool hasBranch = relics.Contains(ChipPerfectBranch);
            bool hasVengeance = relics.Contains(ChipVengeanceHalberd);
            bool hasElectricSword = relics.Contains(ChipElectricSword);
            bool hasRailgun = relics.Contains(ChipRailgun);
            bool hasWristband = relics.Contains(ChipSportWristband);
            bool hasPiercing = relics.Contains(ChipPiercingGun);
            bool hasBookmark = relics.Contains(ChipBookmark);
            bool hasVitamin = relics.Contains(ChipVitaminPill);
            bool hasMedkitBasic = relics.Contains(ChipMedkitBasic);
            bool hasMedkitFull = relics.Contains(ChipMedkitFull);
            bool hasCandy = relics.Contains(ChipDeliciousCandy);
            bool hasStew = relics.Contains(ChipBigMeatStew);
            bool hasBadge = relics.Contains(ChipFriendshipBadge);
            bool hasWard = relics.Contains(ChipSurgingWard);
            bool hasIronAnchor = relics.Contains(ChipIronAnchor);
            bool hasSnakeDoll = relics.Contains(ChipSnakeDoll);

            bool any = hasKnifeBasic || hasKnifeSharp || hasFlashlight || hasHawkeye || hasBasicSight || hasDart
                || hasTarget || hasQuiver || hasMarkSpray || hasSmallFan || hasBigFan || hasGoldenStar || hasHammer
                || hasAdrenaline || hasWhetstone || hasSandwich || hasBranch || hasVengeance || hasElectricSword
                || hasRailgun || hasWristband || hasPiercing || hasBookmark || hasVitamin || hasMedkitBasic
                || hasMedkitFull || hasCandy || hasStew || hasIronAnchor || hasSnakeDoll;

            if (!any)
            {
                return new StackedDamageSummary
                {
                    HasAnyRelevantEffect = false,
                    BasePanelAtk = input.BasePanelAtk,
                    TotalAttackGeneral = input.BasePanelAtk,
                    TotalAttackVsMonster = input.BasePanelAtk,
                    BreakdownText = "",
                };
            }

            var sb = new StringBuilder();
            int nonTargetCombat = 0;
            int monsterOnlyBonus = 0;
            int markAttackBonus = 0;
            int effectCardBonus = 0;
            int heal = Math.Max(0, input.HealStacks);
            int starlight = Math.Max(0, input.StarlightStacks);
            int curMark = Math.Max(0, input.MaxMonsterMarkStacks);
            bool fullHp = input.MaxHp > 0 && input.Hp >= input.MaxHp;
            bool halfHp = input.MaxHp > 0 && input.Hp * 2 <= input.MaxHp;

            // Utility Knives (v3.3.0): BOTH the flat +2/+4 and the +HealStacks combat bonus require full HP!
            if (hasKnifeBasic)
            {
                if (fullHp)
                {
                    nonTargetCombat += heal;
                    AppendLine(sb, $"美工刀-初级：满血生效，攻击 +{heal}（当前治愈 {heal} 层，战前锁定）· 满血 +2 已入面板");
                }
                else
                {
                    AppendLine(sb, $"美工刀-初级：未满血暂未触发（满血时面板 +2 且攻击额外 +{heal} 治愈层数）");
                }
            }
            if (hasKnifeSharp)
            {
                if (fullHp)
                {
                    nonTargetCombat += heal;
                    AppendLine(sb, $"美工刀-锋利：满血生效，攻击 +{heal}（当前治愈 {heal} 层，战前锁定）· 满血 +4 已入面板");
                }
                else
                {
                    AppendLine(sb, $"美工刀-锋利：未满血暂未触发（满血时面板 +4 且攻击额外 +{heal} 治愈层数）");
                }
            }
            if (hasVitamin && !hasKnifeBasic && !hasKnifeSharp)
            {
                AppendLine(sb, $"维生素药丸：每获 1 牌 +1 治愈（当前 {heal} 层，回合末衰减后约剩 {heal / 2} 层）");
            }
            if (hasStew && hasBadge)
            {
                AppendLine(sb, "大碗炖肉+友情徽章：回合开始 5 格内 +1 治愈并回 1 血，自疗可触发徽章额外叠治愈");
            }
            else if (hasStew)
            {
                AppendLine(sb, $"大碗炖肉：回合开始时 5 格内所有角色 +1 层治愈并回 1 血（当前治愈 {heal} 层）");
            }
            if (hasCandy)
            {
                AppendLine(sb, fullHp
                    ? $"可口糖果：已满血，打出手牌 +1 层治愈且本回合出牌数 +1（每回合最多 1 次，当前治愈 {heal} 层）"
                    : $"可口糖果：未满血，打出手牌仅 +1 层治愈（满血时出牌额外 +1 出牌数，每回合最多 1 次）");
            }

            // Target / Mark series
            if (hasHawkeye)
            {
                int afterMark = curMark + 1 + (hasBasicSight ? 1 : 0);
                markAttackBonus += afterMark * 2;
                string tgt = string.IsNullOrEmpty(input.MarkTargetName) ? "目标" : input.MarkTargetName;
                AppendLine(sb, $"鹰眼瞄具：出手先叠标至 {afterMark} 层 → 攻击 +{afterMark * 2}（{tgt}当前 {curMark} 层）");
            }
            if (hasBasicSight)
            {
                AppendLine(sb, $"普通瞄具：面板 +2 已生效，攻击时施加 1 层标记（场内最高 {curMark} 层）");
            }
            if (hasTarget)
            {
                AppendLine(sb, $"标靶：面板 +1 已生效 · 场内最高标记 {curMark} 层");
            }
            if (hasMarkSpray)
            {
                AppendLine(sb, "标记喷罐：效果牌命中怪物后叠加 1 层标记");
            }
            if (hasSmallFan || hasBigFan)
            {
                AppendLine(sb, hasBigFan
                    ? "手持风扇-大：释放主动技能后 +1 牌并对 6 格内怪物施加 1 层标记"
                    : "手持风扇-小：释放主动技能后对 6 格内怪物施加 1 层标记");
            }
            if (hasMedkitFull || hasMedkitBasic)
            {
                int medHeal = (hasMedkitFull ? 3 : 0) + (hasMedkitBasic ? 1 : 0);
                AppendLine(sb, $"医疗箱：回合开始 +{medHeal} 层治愈（当前 {heal} 层，回合末衰减后约剩 {heal / 2} 层）");
            }
            if (hasIronAnchor)
            {
                AppendLine(sb, "大铁锚：受伤 +1 攻，回合开始 -1（倒地起身保留当前加成）");
            }
            if (hasDart)
            {
                // Per Fenjue v1.3 Chips #11: when holding Magic Quiver, the first effect card on a marked monster
                // applies +1 mark BEFORE Ninjutsu Dart resolves damage!
                int dartBonus = (hasQuiver && curMark > 0) ? (curMark + 1) : curMark;
                effectCardBonus += dartBonus;
                if (hasQuiver && curMark > 0)
                {
                    AppendLine(sb, $"忍术飞镖+箭袋：首张效果牌先叠 1 标，额外 +{dartBonus} 伤（后续 +{curMark}）");
                }
                else
                {
                    AppendLine(sb, $"忍术飞镖：伤害效果牌额外 +{curMark} 伤（目标标记 {curMark} 层）");
                }
            }
            else if (hasQuiver && curMark > 0)
            {
                AppendLine(sb, $"魔法箭袋：本回合首次对标记怪用效果牌将先叠 1 标并复制返手");
            }

            // Starlight series
            if (hasFlashlight)
            {
                int starAtk = starlight / 4;
                monsterOnlyBonus += starAtk;
                AppendLine(sb, $"手电筒-强光：攻怪 +{starAtk} 攻（星光 {starlight} 层，每 4 层 +1）");
            }
            int goldenStarBossDmg = 0;
            if (hasGoldenStar)
            {
                goldenStarBossDmg = 2 + (input.HasBossMonster ? starlight : 0);
                AppendLine(sb, input.HasBossMonster
                    ? $"金色飞星：放过首领造成 {goldenStarBossDmg} 点伤害（基础 2 + 星光 {starlight}）"
                    : $"金色飞星：放过普通怪造成 2 点伤害（当前星光 {starlight} 层）");
            }

            // Economy & conditional combat ATK chips
            if (hasHammer)
            {
                int hammerAtk = input.Gold > 20 ? (input.Gold * 3) / 10 : 0;
                nonTargetCombat += hammerAtk;
                AppendLine(sb, input.Gold > 20
                    ? $"星币锤：攻击 +{hammerAtk}（持有 {input.Gold} 星币 × 30%，战后扣 6 币）"
                    : $"星币锤：当前 {input.Gold} 星币（需 >20 才触发加攻）");
            }
            if (hasWristband)
            {
                if (input.AnyTargetSlowed)
                {
                    monsterOnlyBonus += 4;
                    AppendLine(sb, "运动手环：目标移速受影响，攻击 +4");
                }
                else
                {
                    AppendLine(sb, "运动手环：目标移速受影响时触发攻击 +4");
                }
            }
            if (hasAdrenaline)
            {
                string wardWarn = (halfHp && hasWard) ? " · 注意惊涛御守蓄力回血超半血会失去免反击" : "";
                AppendLine(sb, halfHp
                    ? $"肾上腺素：血量 ≤50%，面板 +8 且免反击已生效{wardWarn}"
                    : "肾上腺素：血量 >50%，暂未触发（半血以下 +8 且免反击）");
            }
            if (hasWhetstone)
            {
                AppendLine(sb, halfHp ? "磨刀石：血量 ≤50%，面板 +4 且受伤 -1 已生效" : "磨刀石：血量 >50%，暂未触发（半血以下 +4）");
            }
            if (hasSnakeDoll)
            {
                AppendLine(sb, "小蛇玩偶：受伤后本回合减伤 2、加攻 2（持续至下次行动开始）");
            }
            if (hasSandwich && input.ExtraMaxHp >= 2)
            {
                AppendLine(sb, $"夹心饼干-美味：额外上限 +{input.ExtraMaxHp} → 面板 +{input.ExtraMaxHp / 2} 已生效");
            }
            if (hasBranch && input.SuperEnergyStacks > 0)
            {
                AppendLine(sb, $"完美的树枝：{input.SuperEnergyStacks} 层超强精力 → 面板 +{input.SuperEnergyStacks * 2} 已生效");
            }
            if (hasVengeance && input.HasBlueCurse)
            {
                AppendLine(sb, "复仇之戟：携带青之诅咒，面板 +5 已生效");
            }
            if (hasElectricSword)
            {
                AppendLine(sb, input.ElectricStacks > 7
                    ? $"电流剑：电流 {input.ElectricStacks} > 7 → 面板 +2 已生效"
                    : $"电流剑：当前电流 {input.ElectricStacks}（>7 层触发 +2）");
            }

            int totalGeneral = input.BasePanelAtk + nonTargetCombat;
            int totalVsMonster = totalGeneral + monsterOnlyBonus + markAttackBonus;

            int railgunDmg = 0;
            if (hasRailgun)
            {
                if (input.ElectricStacks >= 4)
                {
                    railgunDmg = totalVsMonster / 2;
                    AppendLine(sb, $"电磁炮：挑战后耗 4 电流（当前 {input.ElectricStacks}），对同格怪造成 {railgunDmg} 点群伤（50% 攻）");
                }
                else
                {
                    AppendLine(sb, $"电磁炮：当前电流 {input.ElectricStacks}/4（满 4 层触发 50% 攻群伤）");
                }
            }

            if (hasBookmark)
            {
                effectCardBonus += 2;
                AppendLine(sb, "书签：效果牌伤害额外 +2");
            }
            if (hasPiercing && input.MaxMonsterDefense > 0)
            {
                effectCardBonus += input.MaxMonsterDefense;
                AppendLine(sb, $"贯穿之铳：效果牌附加目标当前防御 +{input.MaxMonsterDefense} 点伤害");
            }

            return new StackedDamageSummary
            {
                HasAnyRelevantEffect = sb.Length > 0,
                BasePanelAtk = input.BasePanelAtk,
                NonTargetCombatBonusAtk = nonTargetCombat,
                MonsterAttackBonusAtk = monsterOnlyBonus,
                MarkBonusVsTargetAtk = markAttackBonus,
                TotalAttackGeneral = totalGeneral,
                TotalAttackVsMonster = totalVsMonster,
                EffectCardBonusDmg = effectCardBonus,
                GoldenStarBossBonusDmg = goldenStarBossDmg,
                RailgunAoeDmg = railgunDmg,
                BreakdownText = sb.ToString(),
            };
        }

        private static void AppendLine(StringBuilder sb, string line)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append("• ").Append(line);
        }
    }
}
