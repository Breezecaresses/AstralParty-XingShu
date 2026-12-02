using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Positive, intuitive hand-card filter modes.
    /// </summary>
    internal enum HandCardFilterMode
    {
        All = 0,
        EffectOnly = 1,
        BattleOnly = 2,
        PlayableOnly = 3,
    }

    /// <summary>
    /// Purely visual hand-card sorting modes (never mutates underlying server hand order).
    /// </summary>
    internal enum HandCardSortMode
    {
        Original = 0,
        Category = 1,
        CostAsc = 2,
    }

    /// <summary>
    /// Fine-grained card category derived from Astral Party CardType / EffectType.
    /// </summary>
    internal enum HandCardCategory
    {
        Other = 0,
        Effect = 1,
        Attack = 2,
        Defense = 3,
    }

    /// <summary>
    /// Stack-count badge placement presets.
    /// </summary>
    internal enum HandBadgePlacement
    {
        TopRightCorner = 0,
        TopCenter = 1,
        CardNameInline = 2,
    }

    /// <summary>
    /// Stack-count badge accent color presets.
    /// </summary>
    internal enum HandBadgeColorPreset
    {
        StarGold = 0,
        FrostCyan = 1,
        MintEmerald = 2,
        BlazePink = 3,
    }

    /// <summary>
    /// Visual severity state for hand count vs. hand cap.
    /// </summary>
    internal enum HandCapSeverity
    {
        Normal = 0,
        Warning = 1,
        AtOrOverCap = 2,
    }

    /// <summary>
    /// Composite merge identity key. Two cards merge ONLY when every gameplay-relevant
    /// visual and functional property matches, preventing temporary / purified / discounted /
    /// unusable cards from ever merging with dissimilar copies.
    /// </summary>
    internal readonly struct HandCardMergeKey : IEquatable<HandCardMergeKey>
    {
        internal readonly int CardId;
        internal readonly bool IsTemp;
        internal readonly int PurifyNum;
        internal readonly int BattleCost;
        internal readonly bool Draggable;
        internal readonly HandCardCategory Category;

        internal HandCardMergeKey(
            int cardId,
            bool isTemp,
            int purifyNum,
            int battleCost,
            bool draggable,
            HandCardCategory category)
        {
            CardId = cardId;
            IsTemp = isTemp;
            PurifyNum = purifyNum;
            BattleCost = battleCost;
            Draggable = draggable;
            Category = category;
        }

        public bool Equals(HandCardMergeKey other)
        {
            return CardId == other.CardId
                && IsTemp == other.IsTemp
                && PurifyNum == other.PurifyNum
                && BattleCost == other.BattleCost
                && Draggable == other.Draggable
                && Category == other.Category;
        }

        public override bool Equals(object obj)
        {
            return obj is HandCardMergeKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = CardId;
                hash = (hash * 397) ^ (IsTemp ? 1 : 0);
                hash = (hash * 397) ^ PurifyNum;
                hash = (hash * 397) ^ BattleCost;
                hash = (hash * 397) ^ (Draggable ? 1 : 0);
                hash = (hash * 397) ^ (int)Category;
                return hash;
            }
        }
    }

    /// <summary>
    /// Headless immutable snapshot of one slot in the player's hand.
    /// </summary>
    internal readonly struct HandCardDescriptor : IEquatable<HandCardDescriptor>
    {
        internal readonly int SlotIndex;
        internal readonly HandCardMergeKey Key;
        internal readonly int RawPurifyNum;
        internal readonly bool IsCurse;
        internal readonly bool IsPending;
        internal readonly bool ProtectedByQuickResponse;

        internal int CardId => Key.CardId;
        internal int BattleCost => Key.BattleCost;
        internal bool Draggable => Key.Draggable;
        internal HandCardCategory Category => Key.Category;

        internal HandCardDescriptor(
            int slotIndex,
            int cardId,
            bool isTemp,
            int purifyNum,
            int battleCost,
            bool draggable,
            bool isPending,
            HandCardCategory category,
            bool protectedByQuickResponse,
            bool isCurse = false)
        {
            SlotIndex = slotIndex;
            RawPurifyNum = purifyNum;
            IsCurse = isCurse;
            int mergePurifyNum = isCurse ? 0 : purifyNum;
            Key = new HandCardMergeKey(cardId, isTemp, mergePurifyNum, battleCost, draggable, category);
            IsPending = isPending;
            ProtectedByQuickResponse = protectedByQuickResponse;
        }

        public bool Equals(HandCardDescriptor other)
        {
            return SlotIndex == other.SlotIndex
                && Key.Equals(other.Key)
                && RawPurifyNum == other.RawPurifyNum
                && IsCurse == other.IsCurse
                && IsPending == other.IsPending
                && ProtectedByQuickResponse == other.ProtectedByQuickResponse;
        }

        public override bool Equals(object obj)
        {
            return obj is HandCardDescriptor other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = SlotIndex;
                hash = (hash * 397) ^ Key.GetHashCode();
                hash = (hash * 397) ^ RawPurifyNum;
                hash = (hash * 397) ^ (IsCurse ? 1 : 0);
                hash = (hash * 397) ^ (IsPending ? 1 : 0);
                hash = (hash * 397) ^ (ProtectedByQuickResponse ? 1 : 0);
                return hash;
            }
        }
    }

    /// <summary>
    /// One visible slot in the organized hand fan (ordered left-to-right).
    /// </summary>
    internal readonly struct HandCardSlotPlan
    {
        internal readonly int RepresentativeSlot;
        internal readonly int StackCount;
        internal readonly int VisualOrder;
        internal readonly HandCardMergeKey Key;

        internal HandCardSlotPlan(int representativeSlot, int stackCount, int visualOrder, HandCardMergeKey key)
        {
            RepresentativeSlot = representativeSlot;
            StackCount = stackCount;
            VisualOrder = visualOrder;
            Key = key;
        }
    }

    /// <summary>
    /// Full computed visual layout plan for the hand fan, completely decoupled from Unity/FairyGUI.
    /// </summary>
    internal sealed class HandCardLayoutPlan
    {
        internal readonly HandCardSlotPlan[] VisibleSlots;
        internal readonly int[] SlotToVisualIndex;
        internal readonly int[] SlotToRepresentativeSlot;
        internal readonly int TotalCards;
        internal readonly int EffectCount;
        internal readonly int BattleCount;
        internal readonly int PlayableCount;
        internal readonly int VisibleCardCount;
        internal readonly int HiddenCardCount;
        internal readonly bool PlayableFallbackActive;

        internal HandCardLayoutPlan(
            HandCardSlotPlan[] visibleSlots,
            int[] slotToVisualIndex,
            int[] slotToRepresentativeSlot,
            int totalCards,
            int effectCount,
            int battleCount,
            int playableCount,
            int visibleCardCount,
            int hiddenCardCount,
            bool playableFallbackActive)
        {
            VisibleSlots = visibleSlots;
            SlotToVisualIndex = slotToVisualIndex;
            SlotToRepresentativeSlot = slotToRepresentativeSlot;
            TotalCards = totalCards;
            EffectCount = effectCount;
            BattleCount = battleCount;
            PlayableCount = playableCount;
            VisibleCardCount = visibleCardCount;
            HiddenCardCount = hiddenCardCount;
            PlayableFallbackActive = playableFallbackActive;
        }
    }

    /// <summary>
    /// 2D fan card pose (position + rotation angle).
    /// </summary>
    internal readonly struct OrganizerCardPose
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Angle;

        internal OrganizerCardPose(float x, float y, float angle)
        {
            X = x;
            Y = y;
            Angle = angle;
        }

        internal bool IsNear(OrganizerCardPose other)
        {
            return Math.Abs(X - other.X) < 0.25f
                && Math.Abs(Y - other.Y) < 0.25f
                && Math.Abs(Angle - other.Angle) < 0.08f;
        }
    }

    /// <summary>
    /// Smooth EaseOutCubic interpolation state for a single hand card.
    /// Drives position and rotation together without jarring linear kinks.
    /// </summary>
    internal sealed class HandFanMotionState
    {
        internal const double DefaultDurationSeconds = 0.18;

        private OrganizerCardPose _from;
        private OrganizerCardPose _target;
        private double _startedAt;

        internal OrganizerCardPose Current { get; private set; }
        internal OrganizerCardPose Target => _target;

        internal HandFanMotionState(OrganizerCardPose initial, double now)
        {
            Snap(initial, now);
        }

        internal void Snap(OrganizerCardPose pose, double now)
        {
            Current = pose;
            _from = pose;
            _target = pose;
            _startedAt = now;
        }

        internal void Retarget(OrganizerCardPose pose, double now)
        {
            if (!_target.IsNear(pose))
            {
                _from = Current;
                _target = pose;
                _startedAt = now;
            }
        }

        internal OrganizerCardPose Advance(double now, double duration = DefaultDurationSeconds)
        {
            Current = HandCardOrganizerPolicy.EvaluateEaseOutCubic(_from, _target, now - _startedAt, duration);
            return Current;
        }
    }

    /// <summary>
    /// Headless gating decision for card arrangement and in-battle toolbar visibility.
    /// </summary>
    internal readonly struct HandToolbarGate
    {
        internal readonly bool CanArrange;
        internal readonly bool ToolbarVisible;
        internal readonly bool ToolbarInteractive;

        internal HandToolbarGate(
            bool enabled,
            bool sessionBound,
            bool showToolbar,
            bool blockingWindow,
            bool dragging,
            bool handReady,
            bool handVisible)
        {
            bool active = enabled && sessionBound;
            CanArrange = active && handReady && !dragging;
            ToolbarVisible = active && showToolbar && handVisible && !blockingWindow;
            ToolbarInteractive = ToolbarVisible && !dragging;
        }
    }

    /// <summary>
    /// Pure, deterministic planning & math engine for XingShu's Hand Card Organizer.
    /// Zero UnityEngine / FairyGUI dependencies so every edge case is unit-tested headlessly.
    /// </summary>
    internal static class HandCardOrganizerPolicy
    {
        private struct GroupAccumulator
        {
            internal HandCardMergeKey Key;
            internal int FirstSlot;
            internal int RepresentativeSlot;
            internal int BestPurifyNum;
            internal int VisibleCount;
        }

        /// <summary>
        /// Classifies Astral Party CardType / EffectType raw integer values into fine categories.
        /// CardType: 1=Attack, 2=Defend, 3=Effect, 4=Counter, 8=Curse, 9=Build.
        /// EffectType: 1=Attack, 2=Defense.
        /// </summary>
        internal static HandCardCategory ClassifyCard(int cardTypeRaw, int effectTypeRaw)
        {
            if (cardTypeRaw == 3 || cardTypeRaw == 8 || cardTypeRaw == 9)
            {
                return HandCardCategory.Effect;
            }
            if (cardTypeRaw == 1 || effectTypeRaw == 1)
            {
                return HandCardCategory.Attack;
            }
            if (cardTypeRaw == 2 || cardTypeRaw == 4 || effectTypeRaw == 2)
            {
                return HandCardCategory.Defense;
            }
            return HandCardCategory.Other;
        }

        internal static bool IsBattleCategory(HandCardCategory category)
        {
            return category == HandCardCategory.Attack || category == HandCardCategory.Defense;
        }

        internal static int CategorySortRank(HandCardCategory category)
        {
            switch (category)
            {
                case HandCardCategory.Effect: return 0;
                case HandCardCategory.Attack: return 1;
                case HandCardCategory.Defense: return 2;
                default: return 3;
            }
        }

        internal static HandCardLayoutPlan BuildPlan(
            IReadOnlyList<HandCardDescriptor> cards,
            HandCardFilterMode filter,
            bool mergeDuplicates,
            HandCardSortMode sortMode,
            bool playableAutoFallback = true)
        {
            int count = cards != null ? cards.Count : 0;
            int[] slotToVisual = new int[count];
            int[] slotToRep = new int[count];
            for (int i = 0; i < count; i++)
            {
                slotToVisual[i] = -1;
                slotToRep[i] = -1;
            }

            if (count == 0)
            {
                return new HandCardLayoutPlan(
                    Array.Empty<HandCardSlotPlan>(),
                    slotToVisual,
                    slotToRep,
                    0, 0, 0, 0, 0, 0,
                    false);
            }

            int effectCount = 0;
            int battleCount = 0;
            int playableCount = 0;
            for (int i = 0; i < count; i++)
            {
                HandCardDescriptor d = cards[i];
                if (d.Category == HandCardCategory.Effect) effectCount++;
                else if (IsBattleCategory(d.Category)) battleCount++;
                if (d.Draggable && !d.IsPending) playableCount++;
            }

            bool playableFallback = filter == HandCardFilterMode.PlayableOnly
                && playableAutoFallback
                && playableCount == 0;
            HandCardFilterMode effectiveFilter = playableFallback ? HandCardFilterMode.All : filter;

            // Step 1: Decide which non-pending slots pass the filter and group identical keys if merging.
            var groups = new List<GroupAccumulator>(count);
            var groupByKey = mergeDuplicates ? new Dictionary<HandCardMergeKey, int>(count) : null;
            int[] slotGroupIndex = new int[count];
            for (int i = 0; i < count; i++) slotGroupIndex[i] = -1;

            int visibleCardCount = 0;
            int hiddenCardCount = 0;

            for (int i = 0; i < count; i++)
            {
                HandCardDescriptor d = cards[i];
                if (d.IsPending)
                {
                    // Pending cards are mid-play animation; never placed in visible fan.
                    continue;
                }

                if (!PassesFilter(d, effectiveFilter))
                {
                    hiddenCardCount++;
                    continue;
                }

                visibleCardCount++;

                if (mergeDuplicates)
                {
                    if (groupByKey.TryGetValue(d.Key, out int gIdx))
                    {
                        GroupAccumulator g = groups[gIdx];
                        g.VisibleCount++;
                        if (d.IsCurse && d.RawPurifyNum > g.BestPurifyNum)
                        {
                            // For merged curse cards (e.g. Ash Feather 21022), surface the copy
                            // closest to completing purification on top of the stack.
                            g.RepresentativeSlot = i;
                            g.BestPurifyNum = d.RawPurifyNum;
                        }
                        groups[gIdx] = g;
                        slotGroupIndex[i] = gIdx;
                    }
                    else
                    {
                        int newIdx = groups.Count;
                        groupByKey[d.Key] = newIdx;
                        groups.Add(new GroupAccumulator
                        {
                            Key = d.Key,
                            FirstSlot = i,
                            RepresentativeSlot = i,
                            BestPurifyNum = d.RawPurifyNum,
                            VisibleCount = 1,
                        });
                        slotGroupIndex[i] = newIdx;
                    }
                }
                else
                {
                    int newIdx = groups.Count;
                    groups.Add(new GroupAccumulator
                    {
                        Key = d.Key,
                        FirstSlot = i,
                        RepresentativeSlot = i,
                        BestPurifyNum = d.RawPurifyNum,
                        VisibleCount = 1,
                    });
                    slotGroupIndex[i] = newIdx;
                }
            }

            // Step 2: Visual sorting (purely reorders visible groups, never touches underlying hand list).
            int groupCount = groups.Count;
            int[] order = new int[groupCount];
            for (int i = 0; i < groupCount; i++) order[i] = i;

            if (sortMode != HandCardSortMode.Original && groupCount > 1)
            {
                Array.Sort(order, (a, b) => CompareGroups(groups[a], groups[b], sortMode));
            }

            // Step 3: Materialize final left-to-right visual fan slots and lookup maps.
            var visibleSlots = new HandCardSlotPlan[groupCount];
            for (int visualIdx = 0; visualIdx < groupCount; visualIdx++)
            {
                GroupAccumulator g = groups[order[visualIdx]];
                visibleSlots[visualIdx] = new HandCardSlotPlan(
                    g.RepresentativeSlot,
                    g.VisibleCount,
                    visualIdx,
                    g.Key);
                slotToVisual[g.RepresentativeSlot] = visualIdx;
            }

            for (int i = 0; i < count; i++)
            {
                int gIdx = slotGroupIndex[i];
                if (gIdx >= 0)
                {
                    slotToRep[i] = groups[gIdx].RepresentativeSlot;
                }
            }

            return new HandCardLayoutPlan(
                visibleSlots,
                slotToVisual,
                slotToRep,
                count,
                effectCount,
                battleCount,
                playableCount,
                visibleCardCount,
                hiddenCardCount,
                playableFallback);
        }

        private static bool PassesFilter(HandCardDescriptor card, HandCardFilterMode filter)
        {
            if (card.ProtectedByQuickResponse)
            {
                return true;
            }
            switch (filter)
            {
                case HandCardFilterMode.All:
                    return true;
                case HandCardFilterMode.EffectOnly:
                    return card.Category == HandCardCategory.Effect || card.Category == HandCardCategory.Other;
                case HandCardFilterMode.BattleOnly:
                    return IsBattleCategory(card.Category) || card.Category == HandCardCategory.Other;
                case HandCardFilterMode.PlayableOnly:
                    return card.Draggable;
                default:
                    return true;
            }
        }

        private static int CompareGroups(GroupAccumulator a, GroupAccumulator b, HandCardSortMode sortMode)
        {
            int cmp;
            if (sortMode == HandCardSortMode.Category)
            {
                cmp = CategorySortRank(a.Key.Category).CompareTo(CategorySortRank(b.Key.Category));
                if (cmp != 0) return cmp;
                cmp = a.Key.BattleCost.CompareTo(b.Key.BattleCost);
                if (cmp != 0) return cmp;
                cmp = a.Key.CardId.CompareTo(b.Key.CardId);
                if (cmp != 0) return cmp;
            }
            else if (sortMode == HandCardSortMode.CostAsc)
            {
                cmp = a.Key.BattleCost.CompareTo(b.Key.BattleCost);
                if (cmp != 0) return cmp;
                cmp = CategorySortRank(a.Key.Category).CompareTo(CategorySortRank(b.Key.Category));
                if (cmp != 0) return cmp;
                cmp = a.Key.CardId.CompareTo(b.Key.CardId);
                if (cmp != 0) return cmp;
            }
            return a.FirstSlot.CompareTo(b.FirstSlot);
        }

        internal static OrganizerCardPose EvaluateEaseOutCubic(
            OrganizerCardPose from,
            OrganizerCardPose target,
            double elapsedSeconds,
            double durationSeconds = HandFanMotionState.DefaultDurationSeconds)
        {
            if (durationSeconds <= 0.0 || elapsedSeconds >= durationSeconds)
            {
                return target;
            }
            if (elapsedSeconds <= 0.0)
            {
                return from;
            }
            double u = elapsedSeconds / durationSeconds;
            double inv = 1.0 - u;
            float eased = (float)(1.0 - inv * inv * inv);
            return new OrganizerCardPose(
                from.X + (target.X - from.X) * eased,
                from.Y + (target.Y - from.Y) * eased,
                from.Angle + (target.Angle - from.Angle) * eased);
        }

        internal static HandCapSeverity EvaluateCapSeverity(int? count, int? limit)
        {
            if (!count.HasValue || !limit.HasValue || limit.Value <= 0)
            {
                return HandCapSeverity.Normal;
            }
            if (count.Value >= limit.Value)
            {
                return HandCapSeverity.AtOrOverCap;
            }
            if (count.Value >= limit.Value - 1)
            {
                return HandCapSeverity.Warning;
            }
            return HandCapSeverity.Normal;
        }

        internal static string FormatCountSummary(int? count, int? limit, bool collapsed)
        {
            string c = count.HasValue ? count.Value.ToString() : "—";
            string l = limit.HasValue ? limit.Value.ToString() : "—";
            return collapsed ? ("手牌 " + c + "/" + l) : (c + "/" + l);
        }

        internal static string GetFilterLabel(HandCardFilterMode mode)
        {
            switch (mode)
            {
                case HandCardFilterMode.EffectOnly: return "效果";
                case HandCardFilterMode.BattleOnly: return "战斗";
                case HandCardFilterMode.PlayableOnly: return "可出";
                default: return "全部";
            }
        }

        internal static string GetSortLabel(HandCardSortMode mode)
        {
            switch (mode)
            {
                case HandCardSortMode.Category: return "分类";
                case HandCardSortMode.CostAsc: return "费用";
                default: return "原序";
            }
        }

        internal static HandCardSortMode NextSortMode(HandCardSortMode mode)
        {
            switch (mode)
            {
                case HandCardSortMode.Original: return HandCardSortMode.Category;
                case HandCardSortMode.Category: return HandCardSortMode.CostAsc;
                default: return HandCardSortMode.Original;
            }
        }

        internal static string GetBadgePlacementLabel(HandBadgePlacement placement)
        {
            switch (placement)
            {
                case HandBadgePlacement.TopCenter: return "卡面顶中";
                case HandBadgePlacement.CardNameInline: return "卡名右侧";
                default: return "右上角胶囊";
            }
        }

        internal static string GetBadgeColorHex(HandBadgeColorPreset preset)
        {
            switch (preset)
            {
                case HandBadgeColorPreset.FrostCyan: return "#6AE6FF";
                case HandBadgeColorPreset.MintEmerald: return "#5CF2B0";
                case HandBadgeColorPreset.BlazePink: return "#FF78B4";
                default: return "#FFE066";
            }
        }

        internal static string GetBadgeColorLabel(HandBadgeColorPreset preset)
        {
            switch (preset)
            {
                case HandBadgeColorPreset.FrostCyan: return "冰晶蓝";
                case HandBadgeColorPreset.MintEmerald: return "翡翠绿";
                case HandBadgeColorPreset.BlazePink: return "烈焰粉";
                default: return "星耀金";
            }
        }
    }
}
