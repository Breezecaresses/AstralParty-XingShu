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
                case 10001: if (!isAttack) return false; min = 1; max = 3; return true;
                case 10002: if (isAttack) return false; min = 1; max = 3; return true;
                case 10003: if (!isAttack) return false; min = 1; max = 6; return true;
                case 10004: if (isAttack) return false; min = 1; max = 6; return true;
                case 10005: if (!isAttack) return false; min = 1; max = 10; return true;
                case 10006: if (isAttack) return false; min = 1; max = 10; return true;
                case 10007: if (!isAttack) return false; min = 1; max = 20; return true;
                default: return false;
            }
        }

        internal static BattleCardRange ResolveCardRange(int cardId, IReadOnlyList<int> configParams, bool isAttack)
        {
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

            if (matchedCount != revealedCount || (long)serverMax - serverMin != totalSpan)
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

        internal static string FormatCardPointBadge(int? revealedBonus, int estMin, int estMax)
        {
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
            int allOutAttackCount)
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
                sb.Append("[color=#FFFFFF]").Append(isAttack ? "攻击：" : "防御：").Append("[/color][color=").Append(accent).Append("][b]").Append(baseStat).Append("[/b][/color]")
                  .Append("  [color=#FFFFFF]判定骰：[/color][color=#B8C4D8]未投[/color]");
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
                    sb.Append("\n[color=#9BD1FF]已出 ").Append(playedCount).Append(" 张 · 预计：[b]+").Append(estMinSum).Append('~').Append(estMaxSum).Append("[/b][/color]");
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
