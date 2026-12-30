using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    internal enum InsightState
    {
        // Comes on top of the attack that the game shows, as soon as there is a fight.
        Adds,
        // Would do so, but its condition is not met.
        Waits,
        // The game has added it already.
        Counted,
        // Neither: something to know about the chip.
        Note,
        // The same, but with a drawback.
        Warns
    }

    // One chip of one's own, and what it does at the moment.
    internal sealed class InsightChip
    {
        internal int Id;
        // Beside the attack of the game, or on the strip at the right.
        internal bool Attack;
        internal InsightState State;
        // What the number on the picture says. 0: there is none.
        internal int Bonus;
        // How much of the attack that the game shows comes from it.
        internal int Inside;
        // Only against the monster that it has been worked out for.
        internal bool Aimed;
        // A few letters below the picture, and the whole sentence.
        internal string Word = "", Tell = "";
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
        internal int BasePanelAtk;
        internal int NonTargetCombatBonusAtk;
        internal int MonsterAttackBonusAtk;
        internal int MarkBonusVsTargetAtk;
        internal int TotalAttackGeneral;
        internal int TotalAttackVsMonster;
        internal int EffectCardBonusDmg;
        internal int GoldenStarBossBonusDmg;
        internal int RailgunAoeDmg;
        internal List<InsightChip> Chips;
    }

    internal static class GameInsightMath
    {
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

        // The chips, in the order in which they are shown, and what they come to.
        internal static StackedDamageSummary ComputeStackedDamage(StackedDamageInput input)
        {
            var chips = new List<InsightChip>();
            var sum = new StackedDamageSummary
            {
                BasePanelAtk = input.BasePanelAtk,
                TotalAttackGeneral = input.BasePanelAtk,
                TotalAttackVsMonster = input.BasePanelAtk,
                Chips = chips,
            };
            ICollection<int> owned = input.OwnedRelics;
            if (owned == null || owned.Count == 0) return sum;

            int heal = Math.Max(0, input.HealStacks), starlight = Math.Max(0, input.StarlightStacks);
            int electric = Math.Max(0, input.ElectricStacks), mark = Math.Max(0, input.MaxMonsterMarkStacks);
            bool full = input.MaxHp > 0 && input.Hp >= input.MaxHp, half = input.MaxHp > 0 && input.Hp * 2 <= input.MaxHp;
            bool sight = owned.Contains(ChipBasicSight), quiver = owned.Contains(ChipMagicQuiver);
            string target = string.IsNullOrEmpty(input.MarkTargetName) ? "标记最多的怪物" : input.MarkTargetName;

            Knife(ChipUtilityKnifeBasic, "美工刀-初级", 2);
            Knife(ChipUtilityKnifeSharp, "美工刀-锋利", 4);
            if (owned.Contains(ChipHawkeyeSight))
            {
                // It puts a mark on the target before it counts them, and so does the other sight.
                int before = 1 + (sight ? 1 : 0), after = mark + before;
                Attack(ChipHawkeyeSight, InsightState.Adds, after * 2, "标记 " + after,
                    mark > 0 ? $"鹰眼瞄具：先叠到 {after} 层标记，打{target}攻击力 +{after * 2}，打没有标记的怪物 +{before * 2}"
                        : $"鹰眼瞄具：先叠到 {after} 层标记，打怪物攻击力 +{after * 2}").Aimed = mark > 0;
                sum.MarkBonusVsTargetAtk = after * 2;
            }
            if (owned.Contains(ChipStarCoinHammer))
            {
                bool rich = input.Gold > 20;
                int more = rich ? input.Gold * 3 / 10 : 0;
                Attack(ChipStarCoinHammer, rich ? InsightState.Adds : InsightState.Waits, more, "星币 " + input.Gold,
                    rich ? $"星币锤：攻击力 +{more}，是 {input.Gold} 星币的 30%，战后扣 6 星币" : $"星币锤：星币超过 20 才加攻击力，现在 {input.Gold}");
                sum.NonTargetCombatBonusAtk += more;
            }
            if (owned.Contains(ChipFlashlightStrong))
            {
                int more = starlight / 4;
                Attack(ChipFlashlightStrong, more > 0 ? InsightState.Adds : InsightState.Waits, more, more > 0 ? "星光 " + starlight : $"星光 {starlight}/4",
                    more > 0 ? $"手电筒-强光：{starlight} 层星光，打怪物攻击力 +{more}" : $"手电筒-强光：每 4 层星光，打怪物攻击力 +1，现在 {starlight} 层");
                sum.MonsterAttackBonusAtk += more;
            }
            if (owned.Contains(ChipSportWristband))
            {
                bool slowed = input.AnyTargetSlowed;
                InsightChip chip = Attack(ChipSportWristband, slowed ? InsightState.Adds : InsightState.Waits, 4, slowed ? "已减速" : "要减速",
                    slowed ? "运动手环：打移动速度受影响的怪物攻击力 +4" : "运动手环：打移动速度受影响的目标攻击力 +4，现在场上没有");
                chip.Aimed = slowed;
                chip.Inside = 1;
                if (slowed) sum.MonsterAttackBonusAtk += 4;
            }
            if (owned.Contains(ChipAdrenaline))
            {
                // Healing by the ward can end what makes it impossible to strike back.
                bool ward = half && owned.Contains(ChipSurgingWard);
                InsightChip chip = Attack(ChipAdrenaline, ward ? InsightState.Warns : half ? InsightState.Note : InsightState.Waits, half ? 0 : 8,
                    ward ? "别回过半" : half ? "免反击" : "要半血", ward ? "肾上腺素：半血以下，攻击力 +8，不会被反击。惊涛御守回血超过一半就会失效"
                        : half ? "肾上腺素：半血以下，攻击力 +8，不会被反击" : "肾上腺素：生命值不超过一半时攻击力 +8，不会被反击");
                chip.Inside = half ? 8 : 0;
            }
            if (owned.Contains(ChipWhetstone))
                Attack(ChipWhetstone, half ? InsightState.Note : InsightState.Waits, half ? 0 : 4, half ? "少受 1 伤" : "要半血",
                    half ? "磨刀石：半血以下，攻击力 +4，受到的伤害 -1" : "磨刀石：生命值不超过一半时攻击力 +4，受到的伤害 -1").Inside = half ? 4 : 0;
            if (owned.Contains(ChipElectricSword))
            {
                bool on = electric > 7;
                Attack(ChipElectricSword, on ? InsightState.Counted : InsightState.Waits, on ? 0 : 2, $"电流 {electric}/8",
                    on ? $"电流剑：{electric} 层电流，攻击力 +2" : $"电流剑：超过 7 层电流时攻击力 +2，现在 {electric} 层").Inside = on ? 2 : 0;
            }
            if (owned.Contains(ChipVengeanceHalberd))
                Attack(ChipVengeanceHalberd, input.HasBlueCurse ? InsightState.Counted : InsightState.Waits, input.HasBlueCurse ? 0 : 5, "青之诅咒",
                    input.HasBlueCurse ? "复仇之戟：带着青之诅咒，攻击力 +5" : "复仇之戟：带着青之诅咒时攻击力 +5").Inside = input.HasBlueCurse ? 5 : 0;
            if (owned.Contains(ChipPerfectBranch))
            {
                int layers = Math.Max(0, input.SuperEnergyStacks);
                Attack(ChipPerfectBranch, layers > 0 ? InsightState.Counted : InsightState.Waits, layers > 0 ? 0 : 2, "精力 " + layers,
                    layers > 0 ? $"完美的树枝：{layers} 层超强精力，攻击力 +{layers * 2}" : "完美的树枝：回合开始时得到 1 层超强精力，每层攻击力 +2").Inside = layers * 2;
            }
            if (owned.Contains(ChipSandwichDelicious) && input.ExtraMaxHp >= 2)
                Attack(ChipSandwichDelicious, InsightState.Counted, 0, "", $"夹心饼干-美味：额外生命上限 {input.ExtraMaxHp}，攻击力 +{input.ExtraMaxHp / 2}").Inside = input.ExtraMaxHp / 2;
            // Whether one has been hurt since is not to be seen from here, and the game counts both itself.
            if (owned.Contains(ChipSnakeDoll)) Attack(ChipSnakeDoll, InsightState.Note, 2, "受伤后", "小蛇玩偶：受到伤害后攻击力 +2，受到的伤害 -2，到下次行动开始");
            if (owned.Contains(ChipIronAnchor)) Attack(ChipIronAnchor, InsightState.Note, 1, "受伤后", "大铁锚：每次受到伤害攻击力 +1，回合开始时 -1");

            sum.TotalAttackGeneral = input.BasePanelAtk + sum.NonTargetCombatBonusAtk;
            sum.TotalAttackVsMonster = sum.TotalAttackGeneral + sum.MonsterAttackBonusAtk + sum.MarkBonusVsTargetAtk;

            // What is added to cards with an effect.
            if (owned.Contains(ChipNinjutsuDart))
            {
                // With the quiver the first card puts one more mark on a target that has some, before the dart counts them.
                int more = mark + (quiver && mark > 0 ? 1 : 0);
                Other(ChipNinjutsuDart, more > 0 ? InsightState.Adds : InsightState.Waits, more, "标记 " + mark,
                    more > mark ? $"忍术飞镖：魔法箭袋先叠 1 层标记，第一张伤害效果牌 +{more}，之后 +{mark}"
                        : more > 0 ? $"忍术飞镖：伤害效果牌打{target} +{more}" : "忍术飞镖：目标有几层标记，伤害效果牌就加几点，现在没有标记").Aimed = true;
                sum.EffectCardBonusDmg += more;
            }
            if (owned.Contains(ChipBookmark))
            {
                Other(ChipBookmark, InsightState.Adds, 2, "效果牌", "书签：效果牌伤害 +2");
                sum.EffectCardBonusDmg += 2;
            }
            if (owned.Contains(ChipPiercingGun))
            {
                int more = Math.Max(0, input.MaxMonsterDefense);
                Other(ChipPiercingGun, more > 0 ? InsightState.Adds : InsightState.Waits, more, "防御 " + more,
                    $"贯穿之铳：效果牌加上目标的防御力，场上最高 {more}").Aimed = true;
                sum.EffectCardBonusDmg += more;
            }
            // Damage of their own.
            if (owned.Contains(ChipRailgun))
            {
                bool on = electric >= 4;
                sum.RailgunAoeDmg = on ? sum.TotalAttackVsMonster / 2 : 0;
                Other(ChipRailgun, on ? InsightState.Note : InsightState.Waits, sum.RailgunAoeDmg, on ? "同格怪" : $"电流 {electric}/4",
                    on ? $"电磁炮：挑战后用掉 4 层电流，对同一格的怪物造成 {sum.RailgunAoeDmg} 点伤害" : $"电磁炮：挑战后用掉 4 层电流，对同一格的怪物造成一半攻击力的伤害，现在 {electric} 层").Inside = 2;
            }
            if (owned.Contains(ChipGoldenShootingStar))
            {
                sum.GoldenStarBossBonusDmg = 2 + (input.HasBossMonster ? starlight : 0);
                Other(ChipGoldenShootingStar, InsightState.Note, sum.GoldenStarBossBonusDmg, input.HasBossMonster ? "放过首领" : "放过怪",
                    input.HasBossMonster ? $"金色飞星：放过首领造成 {sum.GoldenStarBossBonusDmg} 点伤害，放过其他怪物 2 点" : "金色飞星：放过怪物造成 2 点伤害，首领再加星光的层数");
            }
            // Marks.
            if (owned.Contains(ChipTargetMark))
                Other(ChipTargetMark, InsightState.Note, 0, "标记 " + mark, $"标靶：每回合给 4 格内的一个怪物叠 1 层标记，场上最高 {mark} 层").Inside = 1;
            if (sight) Other(ChipBasicSight, InsightState.Note, 0, "标记 " + mark, $"普通瞄具：攻击时给目标叠 1 层标记，场上最高 {mark} 层").Inside = 2;
            if (quiver)
                Other(ChipMagicQuiver, mark > 0 ? InsightState.Note : InsightState.Waits, 0, mark > 0 ? "可复制" : "要标记",
                    "魔法箭袋：每回合第一次对有标记的怪物用效果牌，先叠 1 层标记，再把这张牌复制回手里");
            if (owned.Contains(ChipMarkSpray)) Other(ChipMarkSpray, InsightState.Note, 0, "效果牌", "标记喷罐：效果牌伤到怪物后叠 1 层标记");
            if (owned.Contains(ChipSmallFan)) Other(ChipSmallFan, InsightState.Note, 0, "技能后", "手持风扇-小：用主动技能后，给 6 格内的怪物叠 1 层标记");
            if (owned.Contains(ChipBigFan)) Other(ChipBigFan, InsightState.Note, 0, "技能后", "手持风扇-大：用主动技能后得到 1 张牌，给 6 格内的怪物叠 1 层标记");
            // Healing. Half of the layers are gone at the end of a turn.
            string left = $"现在治愈 {heal} 层，回合结束后约剩 {heal / 2} 层";
            if (owned.Contains(ChipMedkitBasic)) Other(ChipMedkitBasic, InsightState.Note, 1, "每回合", "医疗箱-紧急治疗：回合开始时治愈 +1，" + left);
            if (owned.Contains(ChipMedkitFull)) Other(ChipMedkitFull, InsightState.Note, 3, "每回合", "医疗箱-完备治疗：回合开始时治愈 +3，" + left);
            if (owned.Contains(ChipVitaminPill)) Other(ChipVitaminPill, InsightState.Note, 1, "每张牌", "维生素药丸：每得到 1 张牌治愈 +1，" + left);
            if (owned.Contains(ChipBigMeatStew))
                Other(ChipBigMeatStew, InsightState.Note, 1, "每回合", "大碗炖肉：回合开始时 5 格内的角色治愈 +1、回 1 点生命"
                    + (owned.Contains(ChipFriendshipBadge) ? "，会触发友情徽章再叠治愈" : ""));
            if (owned.Contains(ChipDeliciousCandy))
                Other(ChipDeliciousCandy, InsightState.Note, 1, full ? "出牌 +1" : "出牌后", full ? "可口糖果：打出手牌治愈 +1。现在满血，本回合还能多出 1 张，每回合一次"
                    : "可口糖果：打出手牌治愈 +1，满血时本回合还能多出 1 张，每回合一次");
            return sum;

            // Both what it always adds and what the healing adds need all of the health.
            void Knife(int id, string name, int always)
            {
                if (!owned.Contains(id)) return;
                InsightChip chip = Attack(id, full && heal > 0 ? InsightState.Adds : InsightState.Waits, full ? heal : always + heal, full ? "治愈 " + heal : "要满血",
                    full ? $"{name}：满血，{heal} 层治愈，攻击力 +{heal}" : $"{name}：满血时攻击力 +{always + heal}，其中治愈 {heal} 层");
                chip.Inside = full ? always : 0;
                if (full) sum.NonTargetCombatBonusAtk += heal;
            }

            InsightChip Attack(int id, InsightState state, int bonus, string word, string tell)
            {
                InsightChip chip = Other(id, state, bonus, word, tell);
                chip.Attack = true;
                return chip;
            }

            InsightChip Other(int id, InsightState state, int bonus, string word, string tell)
            {
                var chip = new InsightChip { Id = id, State = state, Bonus = bonus, Word = word, Tell = tell };
                chips.Add(chip);
                return chip;
            }
        }
    }
}
