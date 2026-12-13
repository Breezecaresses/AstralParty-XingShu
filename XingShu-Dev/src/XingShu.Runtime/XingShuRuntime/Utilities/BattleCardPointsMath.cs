using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Utilities
{
    internal struct BattleCardRange
    {
        public int CardId;
        public int Min;
        public int Max;
        public bool IsValid;
        public bool IsDodgeBonus;
    }

    internal struct BattleCardBonusEntry
    {
        public int CardId;
        public int Bonus;
    }

    /// <summary>
    /// Pure, deterministic combat-card point range narrowing and formatting helpers
    /// shared by BattleCardPointHint and unit tests.
    /// </summary>
    internal static class BattleCardPointsMath
    {
        internal static bool TryGetStandardCardRange(int cardId, bool isAttack, out int min, out int max)
        {
            min = 0;
            max = 0;
            switch (cardId)
            {
                // Official resource 230+ (v3.3+) Card.bytes combat card ranges
                case 10001: if (!isAttack) return false; min = 1; max = 3; return true;  // 攻击(中)
                case 10002: if (isAttack) return false; min = 1; max = 3; return true;   // 防御(中)
                case 10003: if (!isAttack) return false; min = 2; max = 6; return true;  // 攻击(大)
                case 10004: if (isAttack) return false; min = 2; max = 6; return true;   // 防御(大)
                case 10005: if (!isAttack) return false; min = 3; max = 10; return true; // 攻击(特大)
                case 10006: if (isAttack) return false; min = 3; max = 10; return true;  // 防御(特大)
                case 10007: if (!isAttack) return false; min = 4; max = 20; return true; // 名刀：嘎呜切
                case 10008: if (!isAttack) return false; min = 3; max = 3; return true;  // 暗影突袭
                case 10009: if (!isAttack) return false; min = 5; max = 5; return true;  // 蓄力
                case 10010: if (!isAttack) return false; min = 6; max = 6; return true;  // 全力攻击
                case 10011: if (!isAttack) return false; min = 0; max = 0; return true;  // 毒牙
                case 10012: if (!isAttack) return false; min = 0; max = 0; return true;  // 撕咬
                case 10013: if (!isAttack) return false; min = 3; max = 3; return true;  // 龙之咆哮
                default: return false;
            }
        }

        internal static bool TryGetUniqueStandardCardIdByRange(bool isAttack, int minDelta, int maxDelta, out int cardId)
        {
            cardId = 0;
            if (minDelta <= 0 || maxDelta < minDelta) return false;
            if (isAttack)
            {
                if (minDelta == 1 && maxDelta == 3) { cardId = 10001; return true; }  // 攻击(中)
                if (minDelta == 2 && maxDelta == 6) { cardId = 10003; return true; }  // 攻击(大)
                if (minDelta == 3 && maxDelta == 10) { cardId = 10005; return true; } // 攻击(特大)
                if (minDelta == 4 && maxDelta == 20) { cardId = 10007; return true; } // 名刀：嘎呜切
                if (minDelta == 5 && maxDelta == 5) { cardId = 10009; return true; }  // 蓄力
                if (minDelta == 6 && maxDelta == 6) { cardId = 10010; return true; }  // 全力攻击
                // Note: [3,3] is shared by 10008 (暗影突袭) and 10013 (龙之咆哮), so require hand context.
                return false;
            }
            if (minDelta == 1 && maxDelta == 3) { cardId = 10002; return true; }  // 防御(中)
            if (minDelta == 2 && maxDelta == 6) { cardId = 10004; return true; }  // 防御(大)
            if (minDelta == 3 && maxDelta == 10) { cardId = 10006; return true; } // 防御(特大)
            return false;
        }

        /// <summary>
        /// Infers a played combat card ID for teammates/bots when native _HandCardData is masked
        /// before Ready reveal, using (1) cards that just left tracked hand, (2) unique match in
        /// tracked battle-start hand, or (3) globally unique standard combat card delta range.
        /// </summary>
        internal static bool TryInferPlayedCardId(
            bool isAttack,
            int minDelta,
            int maxDelta,
            IList<int> disappearedCardIds,
            IList<int> baselineHandCardIds,
            out int cardId)
        {
            cardId = 0;
            if (TryFindUniqueRangeMatch(disappearedCardIds, isAttack, minDelta, maxDelta, out cardId))
            {
                return true;
            }
            if (TryFindUniqueRangeMatch(baselineHandCardIds, isAttack, minDelta, maxDelta, out cardId))
            {
                return true;
            }
            return TryGetUniqueStandardCardIdByRange(isAttack, minDelta, maxDelta, out cardId);
        }

        private static bool TryFindUniqueRangeMatch(IList<int> candidates, bool isAttack, int minDelta, int maxDelta, out int matchedId)
        {
            matchedId = 0;
            if (candidates == null || candidates.Count == 0) return false;
            for (int i = 0; i < candidates.Count; i++)
            {
                int cid = candidates[i];
                if (cid <= 0) continue;
                bool isMatch = false;
                if (!isAttack && cid == 10014 && minDelta == 0 && maxDelta == 0)
                {
                    isMatch = true;
                }
                else if (TryGetStandardCardRange(cid, isAttack, out int rMin, out int rMax)
                    && rMin == minDelta && rMax == maxDelta)
                {
                    isMatch = true;
                }
                if (!isMatch) continue;
                if (matchedId == 0)
                {
                    matchedId = cid;
                }
                else if (matchedId != cid)
                {
                    matchedId = 0;
                    return false;
                }
            }
            return matchedId > 0;
        }

        internal static BattleCardRange ResolveCardRange(int cardId, IReadOnlyList<int> configParams, bool isAttack, int effectType = 0)
        {
            // Dodge combat card (e.g. 10014 闪避反击: EffectType=9, Params=[0, 0, 2, 1])
            if (!isAttack && (effectType == 9 || cardId == 10014))
            {
                int dodgeBonus = (configParams != null && configParams.Count >= 3 && configParams[2] > 0)
                    ? configParams[2]
                    : 2;
                return new BattleCardRange
                {
                    CardId = cardId,
                    Min = dodgeBonus,
                    Max = dodgeBonus,
                    IsValid = true,
                    IsDodgeBonus = true,
                };
            }
            if (configParams != null && configParams.Count >= 2 && configParams[0] <= configParams[1])
            {
                return new BattleCardRange
                {
                    CardId = cardId,
                    Min = configParams[0],
                    Max = configParams[1],
                    IsValid = true,
                };
            }
            if (configParams != null && configParams.Count == 1)
            {
                return new BattleCardRange
                {
                    CardId = cardId,
                    Min = configParams[0],
                    Max = configParams[0],
                    IsValid = true,
                };
            }
            if (TryGetStandardCardRange(cardId, isAttack, out int min, out int max))
            {
                return new BattleCardRange
                {
                    CardId = cardId,
                    Min = min,
                    Max = max,
                    IsValid = true,
                };
            }
            return new BattleCardRange { CardId = cardId, IsValid = false };
        }

        /// <summary>
        /// Narrows the server-reported [serverMin, serverMax] pre-dice interval using any
        /// already-revealed per-card bonuses from BattleRole.CardCombatBonus.
        /// Falls back cleanly to (serverMin, serverMax) whenever unmodeled buffs or
        /// unknown cards make the total span inconsistent.
        /// </summary>
        internal static bool TryNarrowPlayedRange(
            int serverMin,
            int serverMax,
            IReadOnlyList<BattleCardRange> playedRanges,
            IReadOnlyList<BattleCardBonusEntry> revealedBonuses,
            out int narrowedMin,
            out int narrowedMax)
        {
            narrowedMin = serverMin;
            narrowedMax = serverMax;

            if (serverMax < serverMin || playedRanges == null || revealedBonuses == null)
            {
                return false;
            }
            int revealedCount = revealedBonuses.Count;
            if (revealedCount == 0 || revealedCount > playedRanges.Count)
            {
                return false;
            }

            bool[] consumed = new bool[revealedCount];
            long totalSpan = 0L;
            long lowerShift = 0L;
            long upperShrink = 0L;
            int matchedCount = 0;

            for (int i = 0; i < playedRanges.Count; i++)
            {
                BattleCardRange range = playedRanges[i];
                if (range.IsDodgeBonus)
                {
                    continue;
                }
                if (!range.IsValid || range.Max < range.Min)
                {
                    return false;
                }
                totalSpan += (long)range.Max - range.Min;

                int matchIndex = -1;
                for (int j = 0; j < revealedCount; j++)
                {
                    if (!consumed[j] && revealedBonuses[j].CardId == range.CardId)
                    {
                        consumed[j] = true;
                        matchIndex = j;
                        break;
                    }
                }
                if (matchIndex >= 0)
                {
                    int bonus = revealedBonuses[matchIndex].Bonus;
                    if (bonus < range.Min || bonus > range.Max)
                    {
                        return false;
                    }
                    matchedCount++;
                    lowerShift += (long)bonus - range.Min;
                    upperShrink += (long)range.Max - bonus;
                }
            }

            // Skip dodge-only bonuses when verifying that every attack/defense revealed bonus was matched.
            int nonDodgeRevealed = 0;
            for (int j = 0; j < revealedCount; j++)
            {
                if (revealedBonuses[j].CardId != 10014) nonDodgeRevealed++;
            }
            if (matchedCount != nonDodgeRevealed || (long)serverMax - serverMin != totalSpan)
            {
                return false;
            }

            long finalMin = serverMin + lowerShift;
            long finalMax = serverMax - upperShrink;
            if (finalMin > finalMax)
            {
                return false;
            }

            narrowedMin = (int)finalMin;
            narrowedMax = (int)finalMax;
            return true;
        }

        internal static string FormatRange(int min, int max)
        {
            return min == max ? min.ToString() : min + "～" + max;
        }

        internal static string FormatSigned(int value)
        {
            return value >= 0 ? "+" + value : value.ToString();
        }

        internal static string FormatCardPointBadge(int? revealedBonus, int estMin, int estMax, bool isDodgeBonus = false)
        {
            if (isDodgeBonus)
            {
                if (revealedBonus.HasValue) return "闪避" + FormatSigned(revealedBonus.Value);
                if (estMin == estMax && estMin != 0) return "闪避" + FormatSigned(estMin);
                return "闪避";
            }
            if (revealedBonus.HasValue)
            {
                return FormatSigned(revealedBonus.Value);
            }
            if (estMin == estMax)
            {
                return estMin != 0 ? FormatSigned(estMin) : "待结算";
            }
            if (estMax > estMin)
            {
                return (estMin >= 0 ? "+" : "") + estMin + "~" + estMax;
            }
            return "待结算";
        }

        internal static string FormatCombatHeader(
            bool isAttack,
            bool isDodge,
            bool unlocked,
            int baseStat,
            int currentStat,
            int dice,
            int narrowedMin,
            int narrowedMax,
            int playedCount,
            bool hasRevealedBonuses,
            int revealedBonusSum,
            int estMinSum,
            int estMaxSum,
            int allOutAttackCount,
            int passiveExtra = 0)
        {
            string accent = isAttack ? "#FFD56A" : "#64D2FF";
            string titleColor = isAttack ? "#FF84A8" : "#7DD3FC";
            var sb = new StringBuilder();

            sb.Append("[b][color=").Append(titleColor).Append(']')
              .Append(isAttack ? "攻方战斗点数" : "防方战斗点数")
              .Append(unlocked ? " · 可拖动" : "")
              .Append("[/color][/b]\n");

            if (!isAttack && isDodge)
            {
                if (dice >= 0)
                {
                    sb.Append("[color=#FFFFFF]闪避  判定骰：[/color][color=").Append(accent).Append("][b]").Append(dice).Append("[/b][/color]");
                }
                else
                {
                    sb.Append("[color=#FFFFFF]闪避  判定骰：[/color][color=#B8C4D8]未投[/color]");
                }
            }
            else if (dice >= 0)
            {
                sb.Append("[color=#FFFFFF]").Append(isAttack ? "攻击：" : "防御：").Append("[/color][color=").Append(accent).Append("][b]").Append(currentStat).Append("[/b][/color]")
                  .Append("  [color=#FFFFFF]判定骰：[/color][color=").Append(accent).Append("][b]").Append(dice).Append("[/b][/color]");
            }
            else
            {
                sb.Append("[color=#FFFFFF]").Append(isAttack ? "攻击：" : "防御：").Append("[/color][color=").Append(accent).Append("][b]").Append(baseStat).Append("[/b][/color]");
                if (passiveExtra != 0)
                {
                    sb.Append("[color=#9BD1FF](").Append(FormatSigned(passiveExtra)).Append(")[/color]");
                }
                sb.Append("  [color=#FFFFFF]判定骰：[/color][color=#B8C4D8]未投[/color]");
                sb.Append("\n[color=#FFFFFF]牌后数值：[/color][color=").Append(accent).Append("][b]")
                  .Append(FormatRange(narrowedMin, narrowedMax))
                  .Append("[/b][/color][color=#B8C4D8]（未含判定骰）[/color]");
            }

            if (hasRevealedBonuses)
            {
                sb.Append("\n[color=#9BD1FF]卡牌总点数：[b]").Append(FormatSigned(revealedBonusSum)).Append("[/b][/color]");
            }
            else if (playedCount > 0)
            {
                if (estMinSum == estMaxSum && estMinSum != 0)
                {
                    sb.Append("\n[color=#9BD1FF]已出 ").Append(playedCount).Append(" 张 · 累计：[b]").Append(FormatSigned(estMinSum)).Append("[/b][/color]");
                }
                else if (estMaxSum > estMinSum)
                {
                    sb.Append("\n[color=#9BD1FF]已出 ").Append(playedCount).Append(" 张 · 预计：[b]+").Append(estMinSum).Append('~').Append(estMaxSum).Append("[/b][/color][color=#A9B6CE]（就绪后揭示实值）[/color]");
                }
                else
                {
                    sb.Append("\n[color=#A9B6CE]已出 ").Append(playedCount).Append(" 张 · 等待结算点数[/color]");
                }
            }

            if (allOutAttackCount >= 2)
            {
                sb.Append("\n[color=#FDE68A]注：双全力攻击仅生效 1 次 +50%[/color]");
            }

            return sb.ToString();
        }
    }
}
