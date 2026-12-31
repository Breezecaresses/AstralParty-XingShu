using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities;

/// <summary>A card of the hand that can be played in a fight: for defense, or to attack.</summary>
internal struct HandFightCard
{
    /// <summary>Which card of the hand it is. Two of the same kind share a CardId.</summary>
    internal int Guid;
    internal int CardId;
    internal string Name;
    internal int MinBonus;
    internal int MaxBonus;
    internal int Cost;
    /// <summary>What it adds to the whole attack in percent, after the die.</summary>
    internal int More;
    /// <summary>He gets another card for it, so that he holds as many as before.</summary>
    internal bool Back;
}

internal enum DefenseVerdictTone
{
    Safe = 0,
    PlayCards = 1,
    DangerDodge = 2,
}

internal enum DefenseAdvicePhase
{
    CardSelect = 0,
    DiceChoice = 1,
}

internal sealed class DefenseAdvicePlan
{
    internal DefenseVerdictTone Tone;
    internal string Headline = "";
    internal string SummaryLine = "";
    internal string CardActionLine = "";
    internal string DiceAndDodgeLine = "";
    internal double BaseKoProbability;
    internal double BestCardKoProbability;
    internal double DodgeSuccessProbability;
    internal int RecommendedCardCount;
    internal bool RecommendDodge;
    /// <summary>The cards to play now. Empty when the advice is to keep them.</summary>
    internal readonly List<HandFightCard> RecommendedCards = new List<HandFightCard>(3);
    /// <summary>Whether he has defense cards that he can pay for, and any that he cannot.</summary>
    internal bool HasPlayableCards, HasUnaffordableCards;
    /// <summary>What defending costs as things are, without another card: with the best rolls and with the worst.</summary>
    internal long DefendLossMin, DefendLossMax;
    /// <summary>What a dodge costs that fails. Nothing takes anything off the attack then.</summary>
    internal long DodgeFailLossMin, DodgeFailLossMax;
    /// <summary>He is as good as knocked out by a loss of this much, because the poison takes the rest.</summary>
    internal long HealthAfterPoison;
    /// <summary>He could stand the hit itself, but not with the poison after it, whatever is rolled.</summary>
    internal bool PoisonDecides;
    /// <summary>The airbag can catch a hit when he defends, or when a dodge fails, for six layers of energy. The losses count that hit as nothing.</summary>
    internal bool AirbagDefends, AirbagDodges;
    internal bool UsesAirbag => AirbagDefends || AirbagDodges;
}

internal struct DefenseHazardContext
{
    /// <summary>Unresolved start-of-turn poison damage (e.g. 赤红之毒 / 致命病毒) not covered by 以毒攻毒.</summary>
    internal int PendingPoisonDamage;
    /// <summary>What his states take off each hit (e.g. 圣剑守护 -2), and what they add to it (e.g. 狂暴 +1).</summary>
    internal int FlatDamageReduction, FlatDamageIncrease;
    /// <summary>One hit takes 1 at most, or nothing at all.</summary>
    internal bool CapOne, Immune;
    /// <summary>安全气囊 with enough energy: a hit above his HP takes nothing.</summary>
    internal bool Airbag;
    /// <summary>True when 以毒攻毒 is active (heals BEFORE 赤红之毒 deals damage per Fenjue v1.3).</summary>
    internal bool HasCounterPoison;

    // How many poisons there are that take one, and two, and what adds to each of them.
    private int _ones, _twos, _more;

    /// <summary>
    /// Once for every state he has. In a replay 圣剑守护 and 磨刀石 together took the poison away, but nobody has seen what one of them
    /// does alone, or whether it lasts until his turn. So nothing is taken off here: a warning too many is better than one too few.
    /// </summary>
    internal void ObservePoison(int buffId)
    {
        switch (buffId)
        {
            case 3000601: // 致命病毒
            case 10081102: _ones++; break; // 赤红之毒
            case 2001901: _twos++; break; // 过期便当
            case 2000601: HasCounterPoison = true; return; // 以毒攻毒
            case 1101101: _more++; break; // A passive skill, it always stays
            default: return;
        }
        PendingPoisonDamage = _ones * (1 + _more) + _twos * (2 + _more);
    }

    /// <summary>The most that one hit can take.</summary>
    internal long Limit => Immune ? 0L : CapOne ? 1L : long.MaxValue;

    /// <summary>Hits above this are caught by the airbag. Those that take exactly his HP are not.</summary>
    internal long CaughtAbove(long hp) => Airbag && hp < Limit
        ? hp + Math.Max(0, FlatDamageReduction) - Math.Max(0, FlatDamageIncrease)
        : long.MaxValue;

    /// <summary>What a hit takes from him. hit: after the defense, and not below the least damage.</summary>
    internal long Taken(long hit, long hp) => hit > CaughtAbove(hp)
        ? 0L
        : Math.Min(Limit, Math.Max(0L, hit - Math.Max(0, FlatDamageReduction) + Math.Max(0, FlatDamageIncrease)));
}

internal static class DefensePointMath
{
    internal const int AirbagChip = 50086, AirbagEnergy = 6;

    /// <summary>安全气囊 works with six layers of energy, and uses them up.</summary>
    internal static bool AirbagReady(ICollection<int> chips, int energy) =>
        energy >= AirbagEnergy && chips != null && chips.Contains(AirbagChip);

    internal static long MinimumDamage(long bonus) => checked(1L + Math.Max(0L, bonus));
    internal static long MinimumDamageDefense(long attack) => Math.Max(0L, attack - 1L);

    // -1 means ordinary defense cannot prevent the KO, even with infinite DEF.
    internal static long SurviveDefense(long attack, long hp, long bonus)
        => hp <= MinimumDamage(bonus) ? -1L : Math.Max(0L, checked(attack + bonus - hp + 1L));

    internal static string DodgeAdvice(long hp, long survivalThreshold, long bestDefenseBeforeDice, bool estimated)
    {
        if (hp == 1) return "仅剩 1 血，建议闪避";
        if (survivalThreshold < 0) return "普通防御无法保命，建议闪避";
        if (survivalThreshold <= bestDefenseBeforeDice || survivalThreshold - bestDefenseBeforeDice <= 6)
            return string.Empty;
        return estimated ? "按预计上限防不住，建议闪避" : "现有防御防不住，建议闪避";
    }

    internal static string Dice(long threshold, long defenseBeforeDice)
    {
        if (threshold < 0) return "普通防御无法避免击飞";
        long required = Math.Max(1L, threshold - defenseBeforeDice);
        return required <= 1 ? "普通1–6骰均可" : required <= 6 ? "防御骰 ≥ " + required : "现有防御不足，还需防御牌";
    }

    /// <summary>
    /// Native dodge formula verified from FightWindow::RefreshDodgeInfo:
    /// dodge succeeds when defense die > attackPoint (or == 6 when attackPoint == 6).
    /// Without dice of their own both throw a fair one. dodgeMore: what a card like 闪避反击 adds to the one that dodges.
    /// </summary>
    internal static double ComputeDodgeSuccessProbability(int revealedAttackPoint, bool dodgeAvailable, KillProbabilityMath.Distribution attackDie = null,
        KillProbabilityMath.Distribution dodgeDie = null, int dodgeMore = 0)
    {
        if (!dodgeAvailable) return 0.0;
        if (revealedAttackPoint >= 1 && revealedAttackPoint <= 6)
        {
            return Escapes(revealedAttackPoint, dodgeDie, dodgeMore);
        }
        if (attackDie == null) attackDie = KillProbabilityMath.Uniform(1, 6);
        double escapes = 0.0;
        for (int i = 0; i < attackDie.Weights.Length; i++)
        {
            escapes += attackDie.Weights[i] * Escapes(attackDie.Min + i, dodgeDie, dodgeMore);
        }
        return KillProbabilityMath.Certain(escapes);
    }

    private static double Escapes(int point, KillProbabilityMath.Distribution die, int more)
    {
        if (die == null) die = KillProbabilityMath.Uniform(1, 6);
        double sum = 0.0;
        for (int i = 0; i < die.Weights.Length; i++)
        {
            int thrown = die.Min + i + more;
            if (thrown > point || thrown >= 6) sum += die.Weights[i];
        }
        return KillProbabilityMath.Certain(sum);
    }

    internal static string FormatPercent(double p)
    {
        double clamped = Math.Max(0.0, Math.Min(1.0, p));
        if (clamped <= 0.0001) return "0%";
        if (clamped >= 0.9999) return "100%";
        return Math.Max(0.1, Math.Min(99.9, clamped * 100.0)).ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }

    internal static string FormatRange(long min, long max)
    {
        return min == max
            ? min.ToString(CultureInfo.InvariantCulture)
            : $"{min}~{max}";
    }

    internal static DefenseAdvicePlan BuildAdvicePlan(
        KillProbabilityMath.Distribution attackBeforeDice,
        KillProbabilityMath.Distribution defenseBeforeDice,
        int revealedAttackPoint,
        long hp,
        long bonusDamage,
        IReadOnlyList<HandFightCard> unplayedHandCards,
        int residueCost,
        bool dodgeAvailable,
        DefenseHazardContext hazard = default,
        DefenseAdvicePhase phase = DefenseAdvicePhase.CardSelect,
        KillProbabilityMath.Distribution attackDie = null,
        int attackMore = 0,
        KillProbabilityMath.Distribution defenseDie = null,
        KillProbabilityMath.Distribution dodgeDie = null,
        int dodgeMore = 0)
    {
        // Equivalent HP per Fenjue v1.3 Basics #22 & Map #6:
        // Start-of-turn order is 以毒攻毒回血 > 赤红之毒扣血 > 治愈回血.
        // If carrying unresolved poison (no 以毒攻毒), surviving on 1 HP causes a start-of-turn poison KO!
        int effectivePoison = hazard.HasCounterPoison ? 0 : Math.Max(0, hazard.PendingPoisonDamage);
        long lethal = Math.Max(1L, hp - effectivePoison);
        int less = Math.Max(0, hazard.FlatDamageReduction), extra = Math.Max(0, hazard.FlatDamageIncrease);
        // States change a hit after the least damage of 1, so that they can count on the side of the HP.
        long effectiveHp = lethal > hazard.Limit ? int.MaxValue : lethal + less - extra;
        long caughtAbove = hazard.CaughtAbove(hp);
        bool airbag = caughtAbove != long.MaxValue;
        long leastHit = MinimumDamage(bonusDamage), leastLoss = Math.Min(hazard.Limit, Math.Max(0L, leastHit - less + extra));
        // Every hit up to this one takes no more than the weakest.
        long easyHit = leastLoss >= hazard.Limit ? long.MaxValue : Math.Max(leastHit, (long)less - extra);
        bool poisonLethalAtOneHp = effectivePoison > 0 && hp <= 1L + effectivePoison;

        var d6 = defenseDie ?? KillProbabilityMath.Uniform(1, 6);
        var atkDieDist = (revealedAttackPoint >= 1 && revealedAttackPoint <= 6)
            ? KillProbabilityMath.Fixed(revealedAttackPoint)
            : attackDie;
        // The attacker throws a die of his own if he is a monster, and one of his cards raises all of it.
        var atkTotal = KillProbabilityMath.Thrown(attackBeforeDice, atkDieDist, attackMore);
        var baseDefTotal = KillProbabilityMath.Add(defenseBeforeDice, d6);

        EvaluateDamageOutcomes(atkTotal, baseDefTotal, effectiveHp, caughtAbove, easyHit, bonusDamage, out double baseKo, out double baseMinDmgProb);
        double dodgeProb = ComputeDodgeSuccessProbability(revealedAttackPoint, dodgeAvailable, attackDie, dodgeDie, dodgeMore);
        double defSurvive = Math.Max(0.0, Math.Min(1.0, 1.0 - baseKo));

        var plan = new DefenseAdvicePlan
        {
            BaseKoProbability = baseKo,
            BestCardKoProbability = baseKo,
            DodgeSuccessProbability = dodgeProb,
        };

        long maxAtk = atkTotal.Max;
        long minAtk = atkTotal.Min;
        long floorDef = MinimumDamageDefense(maxAtk);
        long surviveDef = SurviveDefense(maxAtk, effectiveHp, bonusDamage);
        // Too hard a hit is as good as none with the airbag, so that there is always a chance.
        bool hopeless = surviveDef < 0 && !airbag;

        long weakest = Math.Max(1L, minAtk - baseDefTotal.Max) + bonusDamage, strongest = Math.Max(1L, maxAtk - baseDefTotal.Min) + bonusDamage;
        plan.AirbagDefends = strongest > caughtAbove;
        plan.AirbagDodges = dodgeAvailable && maxAtk + bonusDamage > caughtAbove;
        if (strongest > caughtAbove)
        {
            CaughtRange(atkTotal, baseDefTotal, hp, bonusDamage, hazard, out plan.DefendLossMin, out plan.DefendLossMax);
        }
        else
        {
            plan.DefendLossMin = hazard.Taken(weakest, hp);
            plan.DefendLossMax = hazard.Taken(strongest, hp);
        }
        if (maxAtk + bonusDamage > caughtAbove)
        {
            CaughtRange(atkTotal, null, hp, bonusDamage, hazard, out plan.DodgeFailLossMin, out plan.DodgeFailLossMax);
        }
        else
        {
            plan.DodgeFailLossMin = hazard.Taken(minAtk + bonusDamage, hp);
            plan.DodgeFailLossMax = hazard.Taken(maxAtk + bonusDamage, hp);
        }
        // Nothing can happen to him if the airbag catches every hit that a dodge lets through.
        double dodgeSurvive = airbag && dodgeAvailable && plan.DodgeFailLossMax == 0 ? 1.0 : dodgeProb;
        plan.HealthAfterPoison = hp - effectivePoison;
        plan.PoisonDecides = effectivePoison > 0 && baseKo >= 0.9999 && plan.DefendLossMin < hp;

        string dodgeText = dodgeAvailable
            ? ("闪避成功率 [color=#73DAFF]" + FormatPercent(dodgeProb) + "[/color]")
            : "本次不可闪避";

        string hpSuffix = "";
        if (effectivePoison > 0) hpSuffix += $"[color=#FF6B81]（带毒-{effectivePoison}→等效{lethal}血）[/color]";
        if (hazard.Immune) hpSuffix += "[color=#67E480]（不会受到伤害）[/color]";
        else if (hazard.CapOne) hpSuffix += "[color=#67E480]（单次伤害至多 1 点）[/color]";
        else
        {
            if (less > 0) hpSuffix += $"[color=#67E480]（含减伤-{less}）[/color]";
            if (extra > 0) hpSuffix += $"[color=#FF6B81]（含加伤+{extra}）[/color]";
        }
        if (plan.UsesAirbag) hpSuffix += $"[color=#67E480]（安全气囊：伤害超过当前生命值时变为 0，消耗 {AirbagEnergy} 层充能）[/color]";

        plan.SummaryLine = $"敌方总攻 [color=#FF937B]{FormatRange(minAtk, maxAtk)}[/color] · 你 [color=#FF8DA1]{hp}血[/color]{hpSuffix} · 当前防 [color=#7ECBFF]{FormatRange(defenseBeforeDice.Min, defenseBeforeDice.Max)}[/color]";

        // =====================================================================
        // Phase B: Dice / Defend-vs-Dodge Decision Phase (card play already closed!)
        // =====================================================================
        if (phase == DefenseAdvicePhase.DiceChoice)
        {
            // Some dice cannot fail to dodge, and then it costs nothing at all.
            if (dodgeAvailable && dodgeProb >= 1.0 && plan.DefendLossMax > 0)
            {
                plan.Tone = DefenseVerdictTone.Safe;
                plan.RecommendDodge = true;
                plan.Headline = "直接点闪避（必定成功）";
                plan.CardActionLine = "闪避 [color=#67E480]100% 成功[/color]，不会受到伤害";
                plan.DiceAndDodgeLine = dodgeText;
                return plan;
            }

            if (hopeless)
            {
                plan.Tone = DefenseVerdictTone.DangerDodge;
                plan.RecommendDodge = dodgeAvailable;
                plan.Headline = poisonLethalAtOneHp
                    ? (dodgeAvailable ? "带毒等效 1 血，直接点闪避！" : "带毒扛完也会倒地！")
                    : (dodgeAvailable ? "防御必倒，直接点闪避！" : "防御扛不住，本次不可闪避");
                plan.CardActionLine = poisonLethalAtOneHp
                    ? (dodgeAvailable
                        ? "毒伤优先于治愈，防御剩 1 血下回合也会毒倒，请直接点闪避"
                        : "毒伤优先于治愈，当前无法闪避")
                    : (dodgeAvailable
                        ? "防御吃满最低伤害也会倒地，请直接点闪避"
                        : "当前血量无法承受最低伤害");
                plan.DiceAndDodgeLine = dodgeText + (dodgeAvailable && revealedAttackPoint >= 1 && revealedAttackPoint <= 6
                    ? $"（敌方已亮骰 {revealedAttackPoint}）"
                    : "");
                return plan;
            }

            if (baseKo <= 0.0001)
            {
                plan.Tone = DefenseVerdictTone.Safe;
                plan.Headline = "直接点防御（稳扛）";
                plan.CardActionLine = "防御 [color=#67E480]100% 存活[/color]（击飞 0%）";
                plan.DiceAndDodgeLine = $"{FormatFloorRollText(floorDef, defenseBeforeDice.Min)} · {dodgeText}";
                return plan;
            }

            bool preferDodgeDice = dodgeAvailable && (baseKo >= 0.9999 || dodgeSurvive > defSurvive + 0.02);
            if (preferDodgeDice)
            {
                plan.Tone = DefenseVerdictTone.DangerDodge;
                plan.RecommendDodge = true;
                plan.Headline = "建议点闪避（存活率更高）";
                plan.CardActionLine = $"闪避存活 [color=#73DAFF]{FormatPercent(dodgeSurvive)}[/color] > 防御存活 [color=#FF937B]{FormatPercent(defSurvive)}[/color]（击飞 {FormatPercent(baseKo)}）";
            }
            else
            {
                plan.Tone = baseKo >= 0.40 ? DefenseVerdictTone.PlayCards : DefenseVerdictTone.Safe;
                plan.RecommendDodge = false;
                plan.Headline = dodgeAvailable ? "建议点防御（存活率更高）" : $"只能防御（击飞 {FormatPercent(baseKo)}）";
                plan.CardActionLine = $"防御存活 [color=#67E480]{FormatPercent(defSurvive)}[/color]（击飞 {FormatPercent(baseKo)}）";
            }
            plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: false);
            return plan;
        }

        // =====================================================================
        // Phase A: Card Selection Phase
        // =====================================================================
        // Filter playable defense cards strictly by remaining cost & valid bounds.
        var candidates = new List<HandFightCard>();
        bool hasUnaffordableCards = false;
        int safeResidueCost = Math.Max(0, residueCost);
        if (unplayedHandCards != null)
        {
            for (int i = 0; i < unplayedHandCards.Count; i++)
            {
                var c = unplayedHandCards[i];
                if (c.MaxBonus < c.MinBonus || c.MaxBonus <= 0) continue;
                if (c.Cost > safeResidueCost)
                {
                    hasUnaffordableCards = true;
                    continue;
                }
                candidates.Add(c);
            }
        }
        if (candidates.Count > 8)
        {
            // Keep the strongest affordable cards if hand holds >8 defense cards
            candidates.Sort((a, b) =>
            {
                int cmp = b.MaxBonus.CompareTo(a.MaxBonus);
                if (cmp != 0) return cmp;
                cmp = a.Cost.CompareTo(b.Cost);
                return cmp != 0 ? cmp : b.MinBonus.CompareTo(a.MinBonus);
            });
            candidates.RemoveRange(8, candidates.Count - 8);
        }
        candidates.Sort((a, b) =>
        {
            int cmp = a.MaxBonus.CompareTo(b.MaxBonus);
            if (cmp != 0) return cmp;
            cmp = a.Cost.CompareTo(b.Cost);
            return cmp != 0 ? cmp : a.MinBonus.CompareTo(b.MinBonus);
        });
        plan.HasPlayableCards = candidates.Count > 0;
        plan.HasUnaffordableCards = hasUnaffordableCards;

        // If player has NO affordable/playable defense cards in hand during CardSelect,
        // NEVER suggest playing or saving defense cards — only show clean survival / dodge outlook.
        if (candidates.Count == 0)
        {
            if (hopeless)
            {
                plan.Tone = DefenseVerdictTone.DangerDodge;
                plan.RecommendDodge = dodgeAvailable;
                plan.Headline = poisonLethalAtOneHp
                    ? (dodgeAvailable ? "带毒等效 1 血，待会直接闪避！" : "带毒扛完也会倒地！")
                    : (dodgeAvailable ? "血量不够，待会直接闪避！" : "当前防御扛不住（击飞 100%）");
                plan.CardActionLine = poisonLethalAtOneHp
                    ? (dodgeAvailable
                        ? "毒伤优先于治愈，剩 1 血下回合会被毒倒，进入下一步直接闪避"
                        : "毒伤优先于治愈，当前无闪避机会")
                    : (dodgeAvailable
                        ? "吃满最低伤害也会倒地，进入下一步直接闪避"
                        : "当前血量无法承受最低伤害");
                plan.DiceAndDodgeLine = dodgeText;
                return plan;
            }

            if (baseKo <= 0.0001)
            {
                plan.Tone = DefenseVerdictTone.Safe;
                plan.Headline = "当前稳扛（击飞 0%）";
                plan.CardActionLine = "直接点「搞定」进入下一步即可";
                plan.DiceAndDodgeLine = $"{FormatFloorRollText(floorDef, defenseBeforeDice.Min)} · {dodgeText}";
                return plan;
            }

            bool preferDodgeNoCard = dodgeAvailable && (baseKo >= 0.9999 || dodgeSurvive > defSurvive + 0.03);
            plan.Tone = preferDodgeNoCard || baseKo >= 0.50 ? DefenseVerdictTone.DangerDodge : DefenseVerdictTone.PlayCards;
            plan.RecommendDodge = preferDodgeNoCard;
            plan.Headline = preferDodgeNoCard
                ? $"硬防击飞 {FormatPercent(baseKo)}，待会建议闪避"
                : $"当前硬防击飞 {FormatPercent(baseKo)}";
            if (hasUnaffordableCards)
            {
                plan.CardActionLine = preferDodgeNoCard
                    ? $"剩余费用不足（{safeResidueCost} 费），无法出防牌 · 闪避成功率 [color=#73DAFF]{FormatPercent(dodgeProb)}[/color]"
                    : $"剩余费用不足（{safeResidueCost} 费），无法继续出防牌 · 防御存活 {FormatPercent(defSurvive)}";
            }
            else
            {
                plan.CardActionLine = preferDodgeNoCard
                    ? $"防御存活 {FormatPercent(defSurvive)} · 闪避成功率 [color=#73DAFF]{FormatPercent(dodgeProb)}[/color]"
                    : $"防御存活 {FormatPercent(defSurvive)}，进入下一步拼防骰或视点数闪避";
            }
            plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: false);
            return plan;
        }

        // Rule 1 (with defense cards in hand): Effective HP too low to survive minimum damage
        if (hopeless)
        {
            plan.Tone = DefenseVerdictTone.DangerDodge;
            plan.RecommendDodge = dodgeAvailable;
            plan.Headline = poisonLethalAtOneHp
                ? (dodgeAvailable ? "带毒等效 1 血，直接选闪避！" : "带毒扛完也会倒地！")
                : (dodgeAvailable ? "血量不够，直接选闪避！" : "防御扛不住（击飞 100%）");
            plan.CardActionLine = poisonLethalAtOneHp
                ? (dodgeAvailable
                    ? "毒伤优先于治愈，扛完剩 1 血下回合就会毒倒，别交防牌直接闪避"
                    : "毒伤优先于治愈且当前不可闪避，保留防牌即可")
                : (dodgeAvailable
                    ? "吃满最低伤害也会倒地，别交防牌，待会直接闪避"
                    : "当前血量无法承受最低伤害，留着防牌下次再用");
            plan.DiceAndDodgeLine = dodgeText + (dodgeAvailable && revealedAttackPoint >= 1 && revealedAttackPoint <= 6
                ? $"（敌方已亮骰 {revealedAttackPoint}）"
                : "");
            return plan;
        }

        // Rule 2 (with defense cards in hand): Already 0% KO without playing extra cards
        if (baseKo <= 0.0001)
        {
            plan.Tone = DefenseVerdictTone.Safe;
            plan.Headline = "当前稳扛，可留牌不交";
            HandFightCard? singleHelpCard = null;
            if (baseMinDmgProb < 0.999)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    var cand = candidates[i];
                    var withCard = TryAddCard(defenseBeforeDice, cand);
                    EvaluateDamageOutcomes(atkTotal, KillProbabilityMath.Add(withCard, d6), effectiveHp, caughtAbove, easyHit, bonusDamage, out _, out double newMinDmgProb);
                    if (newMinDmgProb >= 0.999)
                    {
                        singleHelpCard = cand;
                        break;
                    }
                }
            }
            plan.CardActionLine = singleHelpCard.HasValue
                ? $"不交牌击飞 0%；想压至最低 {leastLoss} 血可补 1 张「{singleHelpCard.Value.Name}」"
                : "不交防御牌也 100% 稳扛，可省下手牌";
            plan.DiceAndDodgeLine = $"{FormatFloorRollText(floorDef, defenseBeforeDice.Min)} · {dodgeText}";
            return plan;
        }

        // Search subsets of size 1..3 (with total cost <= residueCost)
        var bestSafeSubset = new List<HandFightCard>();
        bool foundSafe = false;
        int bestSafeCount = int.MaxValue;
        int bestSafeCost = int.MaxValue;
        int bestSafeBonusSum = int.MaxValue;

        var bestMinKoSubset = new List<HandFightCard>();
        double minKo = baseKo;
        int minKoCount = 0;
        int minKoCost = 0;

        int n = candidates.Count;
        int maskLimit = 1 << n;
        for (int mask = 1; mask < maskLimit; mask++)
        {
            int cnt = 0;
            int costSum = 0;
            int maxBonusSum = 0;
            for (int i = 0; i < n; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                cnt++;
                costSum += candidates[i].Cost;
                maxBonusSum += candidates[i].MaxBonus;
            }
            if (cnt == 0 || cnt > 3 || costSum > safeResidueCost) continue;

            var defCards = defenseBeforeDice;
            bool ok = true;
            for (int i = 0; i < n; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                defCards = TryAddCard(defCards, candidates[i]);
                if (defCards == null) { ok = false; break; }
            }
            if (!ok) continue;

            var defTotal = KillProbabilityMath.Add(defCards, d6);
            EvaluateDamageOutcomes(atkTotal, defTotal, effectiveHp, caughtAbove, easyHit, bonusDamage, out double koProb, out _);

            if (koProb <= 0.0001)
            {
                if (!foundSafe
                    || cnt < bestSafeCount
                    || (cnt == bestSafeCount && (costSum < bestSafeCost || (costSum == bestSafeCost && maxBonusSum < bestSafeBonusSum))))
                {
                    foundSafe = true;
                    bestSafeCount = cnt;
                    bestSafeCost = costSum;
                    bestSafeBonusSum = maxBonusSum;
                    CollectMask(candidates, mask, bestSafeSubset);
                }
            }
            else if (koProb < minKo - 0.0001
                || (Math.Abs(koProb - minKo) <= 0.0001 && (cnt < minKoCount || (cnt == minKoCount && costSum < minKoCost))))
            {
                minKo = koProb;
                minKoCount = cnt;
                minKoCost = costSum;
                CollectMask(candidates, mask, bestMinKoSubset);
            }
        }

        // The more likely a dodge is, the less it is worth to spend cards. Only special dice get this far.
        const double SureDodge = 0.6;
        bool sure = dodgeAvailable && dodgeProb >= 1.0;
        if (foundSafe && !sure)
        {
            plan.Tone = DefenseVerdictTone.PlayCards;
            plan.BestCardKoProbability = 0.0;
            plan.RecommendedCardCount = bestSafeSubset.Count;
            plan.RecommendedCards.AddRange(bestSafeSubset);
            string names = JoinCardNames(bestSafeSubset);
            plan.Headline = $"出 {bestSafeSubset.Count} 张「{names}」稳扛！";
            plan.CardActionLine = $"不交牌击飞 [color=#FF6B81]{FormatPercent(baseKo)}[/color] → 出 {bestSafeSubset.Count} 张「{names}」降至 [color=#67E480]0%[/color]";
            plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: true);
            return plan;
        }

        plan.BestCardKoProbability = minKo;
        double bestSurvive = 1.0 - minKo;
        bool hasHelpfulCards = bestMinKoSubset.Count > 0 && minKo < baseKo - 0.005;

        // Check whether hard defense even with hand cards + max roll 6 is still worse than dodging
        if (bestSurvive <= 0.0001 || (dodgeAvailable && (sure || dodgeSurvive > bestSurvive + 0.03 && (minKo >= 0.40 || dodgeSurvive > SureDodge))))
        {
            plan.Tone = DefenseVerdictTone.DangerDodge;
            plan.RecommendDodge = dodgeAvailable;
            plan.Headline = dodgeAvailable ? "硬防不稳，建议留牌闪避！" : "硬防风险极高！";
            if (hasHelpfulCards)
            {
                string names = JoinCardNames(bestMinKoSubset);
                plan.CardActionLine = dodgeAvailable
                    ? $"交 {bestMinKoSubset.Count} 张「{names}」仍击飞 [color=#FF6B81]{FormatPercent(minKo)}[/color]，不如留牌直接闪避"
                    : $"交 {bestMinKoSubset.Count} 张「{names}」可将击飞从 {FormatPercent(baseKo)} 降至 {FormatPercent(minKo)}";
            }
            else
            {
                plan.CardActionLine = dodgeAvailable
                    ? $"硬防击飞 [color=#FF6B81]{FormatPercent(baseKo)}[/color]，现有防牌难保命，建议留牌闪避"
                    : $"硬防击飞 [color=#FF6B81]{FormatPercent(baseKo)}[/color]，现有防牌难以保命";
            }
            plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: true);
            return plan;
        }

        if (hasHelpfulCards)
        {
            plan.Tone = DefenseVerdictTone.PlayCards;
            plan.RecommendedCardCount = bestMinKoSubset.Count;
            plan.RecommendedCards.AddRange(bestMinKoSubset);
            string names = JoinCardNames(bestMinKoSubset);
            plan.Headline = $"建议出 {bestMinKoSubset.Count} 张「{names}」降险";
            plan.CardActionLine = $"不交牌击飞 [color=#FF6B81]{FormatPercent(baseKo)}[/color] → 出后降至 [color=#FFD85A]{FormatPercent(minKo)}[/color]";
            plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: true);
            return plan;
        }

        // Playable defense cards exist but don't meaningfully reduce KO risk
        bool preferDodge = dodgeAvailable && dodgeSurvive > defSurvive + 0.03;
        plan.Tone = preferDodge || baseKo >= 0.50 ? DefenseVerdictTone.DangerDodge : DefenseVerdictTone.PlayCards;
        plan.RecommendDodge = preferDodge;
        plan.Headline = preferDodge
            ? "防牌降险有限，待会建议闪避"
            : $"当前硬防击飞 {FormatPercent(baseKo)}";
        plan.CardActionLine = preferDodge
            ? $"防御存活仅 {FormatPercent(defSurvive)}，闪避成功率 [color=#73DAFF]{FormatPercent(dodgeProb)}[/color]"
            : "现有防牌降险有限，可留牌拼防骰";
        plan.DiceAndDodgeLine = FormatNeedRollText(surviveDef, defenseBeforeDice.Min, dodgeText, allowCardHint: false);
        return plan;
    }

    private static string FormatFloorRollText(long floorDef, long curMinDef)
    {
        long needDie = floorDef - curMinDef;
        if (needDie <= 1) return "防骰全过压至最低伤";
        if (needDie <= 6) return $"压至最低伤需总防 ≥ {floorDef}（防骰 ≥ {needDie}）";
        return $"压至最低伤需总防 ≥ {floorDef}";
    }

    private static string FormatNeedRollText(long surviveDef, long curMinDef, string dodgeText, bool allowCardHint)
    {
        // Without a defense that is high enough there is only the airbag.
        if (surviveDef < 0) return dodgeText;
        long needDie = surviveDef - curMinDef;
        string needStr = needDie <= 1
            ? "保底防骰全过"
            : (needDie <= 6
                ? $"保命需总防 ≥ {surviveDef}（防骰 ≥ {needDie}）"
                : (allowCardHint ? $"保命需总防 ≥ {surviveDef}（需补防牌）" : $"保命需总防 ≥ {surviveDef}（防骰上限不足）"));
        return needStr + " · " + dodgeText;
    }

    private static KillProbabilityMath.Distribution TryAddCard(KillProbabilityMath.Distribution current, HandFightCard card)
    {
        try
        {
            var cardDist = card.MinBonus == card.MaxBonus
                ? KillProbabilityMath.Fixed(card.MinBonus)
                : KillProbabilityMath.Uniform(card.MinBonus, card.MaxBonus);
            return KillProbabilityMath.Add(current, cardDist);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void CollectMask(List<HandFightCard> cards, int mask, List<HandFightCard> dest)
    {
        dest.Clear();
        for (int i = 0; i < cards.Count; i++)
        {
            if ((mask & (1 << i)) != 0) dest.Add(cards[i]);
        }
    }

    private static string JoinCardNames(List<HandFightCard> cards)
    {
        if (cards.Count == 1) return cards[0].Name;
        var arr = new string[cards.Count];
        for (int i = 0; i < cards.Count; i++) arr[i] = cards[i].Name;
        return string.Join("+", arr);
    }

    // The least and the most that can be lost where the airbag catches some of the hits. defTotal: null for a dodge that fails.
    private static void CaughtRange(
        KillProbabilityMath.Distribution atkTotal,
        KillProbabilityMath.Distribution defTotal,
        long hp,
        long bonusDamage,
        in DefenseHazardContext hazard,
        out long least,
        out long most)
    {
        least = long.MaxValue;
        most = 0L;
        for (int ai = 0; ai < atkTotal.Weights.Length; ai++)
        {
            if (atkTotal.Weights[ai] <= 0.0) continue;
            long a = (long)atkTotal.Min + ai;
            for (int di = 0; di < (defTotal == null ? 1 : defTotal.Weights.Length); di++)
            {
                if (defTotal != null && defTotal.Weights[di] <= 0.0) continue;
                long loss = hazard.Taken((defTotal == null ? a : Math.Max(1L, a - defTotal.Min - di)) + bonusDamage, hp);
                least = Math.Min(least, loss);
                most = Math.Max(most, loss);
            }
        }
    }

    // hp: a hit of this much is the end, and caughtAbove: unless it is above this. easyHit: up to this one nobody loses more than need be.
    private static void EvaluateDamageOutcomes(
        KillProbabilityMath.Distribution atkTotal,
        KillProbabilityMath.Distribution defTotal,
        long hp,
        long caughtAbove,
        long easyHit,
        long bonusDamage,
        out double koProb,
        out double minDmgProb)
    {
        koProb = 0.0;
        minDmgProb = 0.0;
        for (int ai = 0; ai < atkTotal.Weights.Length; ai++)
        {
            double pa = atkTotal.Weights[ai];
            if (pa <= 0.0) continue;
            long a = (long)atkTotal.Min + ai;
            for (int di = 0; di < defTotal.Weights.Length; di++)
            {
                double pd = defTotal.Weights[di];
                if (pd <= 0.0) continue;
                long d = (long)defTotal.Min + di;
                long dmg = Math.Max(1L, a - d) + bonusDamage;
                double weight = pa * pd;
                if (dmg >= hp && dmg <= caughtAbove) koProb += weight;
                if (dmg <= easyHit || dmg > caughtAbove) minDmgProb += weight;
            }
        }
    }
}
