using System;
using System.Collections.Generic;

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

    // What the server tells about one side, and how its die has fallen.
    internal struct BattleSideNumbers
    {
        public bool IsAttack;
        // What it usually has, what it has now, and what it can have as long as there is no die.
        public int Usual;
        public int Now;
        public int Min;
        public int Max;
        // How many cards it has played, and how many of them have been revealed.
        public int Played;
        public int Revealed;
        // The die that has been counted, and what an all-out attack adds to everything, in percent.
        public int Point;
        public int More;
        // -1 while none has been thrown.
        public int Die;
        // All of the above is still from before the die.
        public bool Early;
        public bool Dodging;

        public bool Same(in BattleSideNumbers other) =>
            Usual == other.Usual && Now == other.Now && Min == other.Min && Max == other.Max
            && Played == other.Played && Revealed == other.Revealed && Point == other.Point && More == other.More
            && Die == other.Die && Early == other.Early && Dodging == other.Dodging && IsAttack == other.IsAttack;
    }

    /// <summary>
    /// Pure, deterministic combat-card point range narrowing, and what the points of one side
    /// are made of. Shared by BattleCardPointHint and unit tests.
    /// </summary>
    internal static class BattleCardPointsMath
    {
        private const int AllOutAttack = 10010; // 全力攻击
        private const int DodgeCounter = 10014; // 闪避反击
        private const int Bite = 10012; // 撕咬
        private const int Charge = 10009; // 蓄力

        // What a card adds to the whole attack in percent.
        internal static int RaisesBy(int cardId, IList<int> numbers) => cardId == AllOutAttack ? numbers != null && numbers.Count > 2 && numbers[2] > 0 ? numbers[2] : 50 : 0;

        // 蓄力 puts a 全力攻击 into the hand.
        internal static bool GivesBack(int cardId, IList<int> numbers) => cardId == Charge && numbers != null && numbers.Count > 2 && numbers[2] > 0;

        // 撕咬 adds one for every layer of 觉醒, with the one that it brings itself, up to the last of its numbers.
        internal static bool GrowsWithLayers(int cardId, IList<int> numbers, out int buffId, out int most)
        {
            bool grows = cardId == Bite && numbers != null && numbers.Count > 6;
            buffId = grows ? numbers[3] : 0;
            most = grows ? numbers[6] : 0;
            return grows;
        }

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

        /// <summary>
        /// A card that has been played, for Points: one for this side, or a dodge card of the defender. Not valid if it is
        /// anything else, as nobody can say what that adds.
        /// </summary>
        internal static BattleCardRange PlayedRange(int cardId, IReadOnlyList<int> configParams, bool isAttack, int effectType)
        {
            bool dodge = !isAttack && effectType == 9;
            bool own = effectType == (isAttack ? 1 : 2) && configParams != null && configParams.Count >= 1;
            return dodge || own ? ResolveCardRange(cardId, configParams, isAttack, effectType) : default;
        }

        /// <summary>
        /// What one side can have before the die, each card with its own chances. Null if its cards do not explain the range that
        /// the server gives: every value in it counts the same then.
        /// </summary>
        internal static KillProbabilityMath.Distribution Points(
            int usual, int min, int max, List<BattleCardRange> played, List<BattleCardBonusEntry> revealed, out string note)
        {
            if (played.Count == 0)
            {
                note = "非卡牌随机效果的权重未知，按服务器范围整数等概率估计";
                return null;
            }
            if (played.Count > 64)
            {
                note = "卡牌数量异常，按服务器范围整数等概率估计";
                return null;
            }
            try
            {
                // Once as if nothing had been revealed, and once with what has been.
                KillProbabilityMath.Distribution all = KillProbabilityMath.Fixed(usual), narrowed = all;
                bool[] used = new bool[revealed.Count];
                int matched = 0, counts = 0;
                foreach (BattleCardBonusEntry bonus in revealed) if (bonus.CardId != DodgeCounter) counts++;
                foreach (BattleCardRange card in played)
                {
                    // It adds to the die of a dodge, and nothing here.
                    if (card.IsDodgeBonus) continue;
                    if (!card.IsValid || card.Min > card.Max)
                    {
                        note = "存在未知卡牌或特殊效果，按服务器范围整数等概率估计";
                        return null;
                    }
                    KillProbabilityMath.Distribution adds = KillProbabilityMath.Uniform(card.Min, card.Max);
                    all = KillProbabilityMath.Add(all, adds);
                    for (int i = 0; i < used.Length; i++)
                    {
                        if (used[i] || revealed[i].CardId != card.CardId || revealed[i].Bonus < card.Min || revealed[i].Bonus > card.Max) continue;
                        used[i] = true;
                        matched++;
                        adds = KillProbabilityMath.Fixed(revealed[i].Bonus);
                        break;
                    }
                    narrowed = KillProbabilityMath.Add(narrowed, adds);
                }
                if (all.Max - all.Min != max - min)
                {
                    note = "逐卡范围与服务器不同（特殊增幅），按服务器范围整数等概率估计";
                    return null;
                }
                // A hero or a state can add something of its own, always the same.
                KillProbabilityMath.Distribution shift = KillProbabilityMath.Fixed(min - all.Min);
                if (counts > 0 && matched == counts)
                {
                    note = "逐卡离散卷积（已用服务器揭示卡牌点数收窄）";
                    return KillProbabilityMath.Add(narrowed, shift);
                }
                note = "逐卡离散卷积（普通随机卡独立等概率假设，非整段均匀）";
                return KillProbabilityMath.Add(all, shift);
            }
            catch (ArgumentException)
            {
                note = "随机范围过大，按服务器范围整数等概率估计";
                return null;
            }
        }

        // Puts to each card what it has added. The server names the cards it speaks of, but not which of those that have been
        // played it means.
        internal static void Reveal(List<FightCard> cards, List<BattleCardBonusEntry> revealed, bool isAttack)
        {
            while (cards.Count < revealed.Count) cards.Add(default);
            bool[] used = new bool[revealed.Count];
            for (int i = 0; i < cards.Count; i++)
            {
                FightCard card = cards[i];
                int match = -1;
                for (int j = 0; j < used.Length && match < 0 && card.Id > 0; j++)
                {
                    if (!used[j] && revealed[j].CardId == card.Id) match = j;
                }
                if (match < 0 && i < used.Length && !used[i]) match = i;
                for (int j = 0; j < used.Length && match < 0; j++)
                {
                    if (!used[j]) match = j;
                }
                if (match < 0) continue;
                used[match] = true;
                if (card.Id <= 0)
                {
                    card.Id = revealed[match].CardId;
                    if (!isAttack && card.Id == DodgeCounter) card.Dodge = true;
                }
                card.Least = card.Most = revealed[match].Bonus;
                card.Known = true;
                cards[i] = card;
            }
        }

        // Says what the points of one side are made of. Its cards are in there already.
        // least, most: what it can have as long as there is no die, as far as the cards are known.
        // bare: what it had before its first card.
        internal static void Read(in BattleSideNumbers side, int least, int most, int bare, FightPoints points)
        {
            int cardLeast = 0;
            int cardMost = 0;
            bool told = true;
            bool allOut = false;
            for (int i = 0; i < points.Cards.Count; i++)
            {
                FightCard card = points.Cards[i];
                if (card.Dodge) continue;
                if (card.Id == AllOutAttack) allOut = true;
                if (!card.Known && card.Least == 0 && card.Most == 0) told = false;
                cardLeast += card.Least;
                cardMost += card.Most;
            }

            // Whatever the cards do not account for is its own. That way the parts always add up to what the game shows.
            points.Base = told && most - least == cardMost - cardLeast ? least - cardLeast : bare;
            points.Change = side.Usual > 0 ? points.Base - side.Usual : 0;
            points.Rolled = side.Die;
            points.Dodging = side.Dodging;

            // The server counts the die, and with it the all-out attack, a moment after it has fallen.
            bool counted = side.Die >= 0 && side.Point == side.Die && !side.Early && !side.Dodging;
            points.Least = counted ? side.Now - side.Die : least;
            points.Most = counted ? side.Now - side.Die : most;
            points.Boost = !side.IsAttack || side.More <= 0 && !allOut ? FightBoost.None
                : counted ? FightBoost.Counted
                : FightBoost.ToCome;
            points.More = side.More > 0 ? side.More : 50;
            points.Closer = side.Die < 0 && (least != side.Min || most != side.Max);
        }

        // Whether both look the same to whoever shows them.
        internal static bool Same(FightPoints a, FightPoints b)
        {
            if (a.Base != b.Base || a.Change != b.Change || a.Least != b.Least || a.Most != b.Most
                || a.Rolled != b.Rolled || a.Dodging != b.Dodging || a.Boost != b.Boost || a.More != b.More
                || a.Closer != b.Closer || a.Cards.Count != b.Cards.Count)
            {
                return false;
            }
            for (int i = 0; i < a.Cards.Count; i++)
            {
                FightCard x = a.Cards[i];
                FightCard y = b.Cards[i];
                if (x.Id != y.Id || x.Name != y.Name || x.Least != y.Least || x.Most != y.Most
                    || x.Known != y.Known || x.Dodge != y.Dodge)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
