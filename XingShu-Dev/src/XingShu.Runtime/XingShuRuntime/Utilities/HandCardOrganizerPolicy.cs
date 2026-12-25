using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Which cards of the hand are on show. Never saved: every match starts with all of them.
    /// </summary>
    internal enum HandCardFilterMode
    {
        All = 0,
        Attack = 1,
        Defense = 2,
        Effect = 3,
    }

    /// <summary>
    /// Purely visual hand-card sorting modes (never mutates underlying server hand order).
    /// </summary>
    internal enum HandCardSortMode
    {
        Original = 0,
        Category = 1,
    }

    /// <summary>
    /// Attack and defense cards are played in fights, all others outside of them. So whatever can be played from
    /// the hand is an effect card here. The order is the one of the panel, of the sorted hand and of the card
    /// library of the game.
    /// </summary>
    internal enum HandCardCategory
    {
        Attack = 0,
        Defense = 1,
        Effect = 2,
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
        // Where it belongs from left to right, see HandCardPlaces.
        internal readonly int Place;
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
            bool isCurse = false,
            int? place = null)
        {
            SlotIndex = slotIndex;
            Place = place ?? slotIndex;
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
                && Place == other.Place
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
        internal readonly int Place;

        internal HandCardSlotPlan(int representativeSlot, int stackCount, int visualOrder, HandCardMergeKey key, int place)
        {
            RepresentativeSlot = representativeSlot;
            StackCount = stackCount;
            VisualOrder = visualOrder;
            Key = key;
            Place = place;
        }
    }

    /// <summary>
    /// How many cards of each kind are in the hand. A card on its way out of the hand still
    /// counts, as it does for the game.
    /// </summary>
    internal readonly struct HandCardCounts
    {
        internal readonly int Attack;
        internal readonly int Defense;
        internal readonly int Effect;

        internal int Total => Attack + Defense + Effect;

        internal HandCardCounts(int attack, int defense, int effect)
        {
            Attack = attack;
            Defense = defense;
            Effect = effect;
        }

        internal bool Same(HandCardCounts other) => Attack == other.Attack && Defense == other.Defense && Effect == other.Effect;

        internal int Of(HandCardFilterMode filter)
        {
            switch (filter)
            {
                case HandCardFilterMode.Attack: return Attack;
                case HandCardFilterMode.Defense: return Defense;
                case HandCardFilterMode.Effect: return Effect;
                default: return Total;
            }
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
        internal readonly HandCardCounts Counts;

        internal HandCardLayoutPlan(
            HandCardSlotPlan[] visibleSlots,
            int[] slotToVisualIndex,
            int[] slotToRepresentativeSlot,
            HandCardCounts counts)
        {
            VisibleSlots = visibleSlots;
            SlotToVisualIndex = slotToVisualIndex;
            SlotToRepresentativeSlot = slotToRepresentativeSlot;
            Counts = counts;
        }
    }

    /// <summary>
    /// Which kind of card is shown. A filter is one look at the hand: all cards are back by themselves as soon as it
    /// hides something new to see or to do.
    /// </summary>
    internal sealed class HandCardFilterState
    {
        // Seconds. A click that was on its way when all cards came back by themselves was meant to bring them back.
        internal const double LateClick = 0.5;

        private bool _ending;
        private HandCardFilterMode _ended;
        private double _endedAt;

        internal HandCardFilterMode Filter { get; private set; }

        /// <summary>The same kind again shows all cards. A kind without cards changes nothing.</summary>
        internal void Choose(HandCardFilterMode kind, HandCardCounts counts, double now)
        {
            bool late = kind == _ended && now - _endedAt < LateClick;
            _ended = HandCardFilterMode.All;
            if (late || kind == Filter) kind = HandCardFilterMode.All;
            if (kind != HandCardFilterMode.All && counts.Of(kind) == 0) return;
            Filter = kind;
            _ending = false;
        }

        /// <summary>
        /// news: see HandCardNews. While the pointer rests on a card the hand must not move under it, so that waits
        /// until the card is let go.
        /// </summary>
        internal void Follow(IReadOnlyList<HandCardDescriptor> cards, bool news, bool cardLookedAt, double now)
        {
            if (Filter == HandCardFilterMode.All) return;
            _ending |= news;
            if ((!_ending || cardLookedAt) && HandCardOrganizerPolicy.HasCardOf(cards, Filter)) return;
            _ended = Filter;
            _endedAt = now;
            ShowAll();
        }

        /// <summary>Also when the panel is switched off: without it nothing says that cards are hidden.</summary>
        internal void ShowAll()
        {
            Filter = HandCardFilterMode.All;
            _ending = false;
        }
    }

    /// <summary>
    /// Whether the filter hides something new: a card that has not been in the hand before or, once a round, cards
    /// that can be played. What is there at the first look is not new.
    /// </summary>
    internal sealed class HandCardNews
    {
        private readonly HashSet<int> _seen = new HashSet<int>();
        private int _round;

        /// <summary>guids: those of the cards. ourTurn: they can be played, not only used to answer one.</summary>
        internal bool Look(IReadOnlyList<int> guids, IReadOnlyList<HandCardDescriptor> cards, HandCardFilterMode filter, bool ourTurn, int round)
        {
            bool first = _seen.Count == 0, news = false, canPlay = false, misses = false;
            for (int i = 0; i < guids.Count; i++)
            {
                bool hidden = !HandCardOrganizerPolicy.IsOf(cards[i], filter);
                news |= _seen.Add(guids[i]) && hidden;
                canPlay |= cards[i].Draggable;
                misses |= cards[i].Draggable && hidden;
            }
            // What is chosen later in the same round is meant.
            if (ourTurn && canPlay && round != _round)
            {
                _round = round;
                news |= misses;
            }
            return news && !first;
        }

        internal void Forget()
        {
            _seen.Clear();
            _round = 0;
        }
    }

    /// <summary>
    /// Where the cards belong from left to right: as they came in, which is the order of the game. The cards of a stack
    /// share the place of the first of them and keep it when that one is played, so the rest stays where it is.
    /// </summary>
    internal sealed class HandCardPlaces
    {
        private readonly Dictionary<int, int> _own = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _shared = new Dictionary<int, int>();

        internal int Of(int card) => _shared.TryGetValue(card, out int place) || _own.TryGetValue(card, out place) ? place : 0;

        internal void Look(IReadOnlyList<int> cards)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!_own.ContainsKey(cards[i])) _own.Add(cards[i], _own.Count);
                if (i == 0 || _own[cards[i]] > _own[cards[i - 1]]) continue;
                // Cards come in at the right end. This hand has been put in another order, or a card came back.
                Forget();
                for (int k = 0; k < cards.Count; k++) _own[cards[k]] = k;
                return;
            }
        }

        /// <summary>merged: without stacks every card goes to its own place.</summary>
        internal void Share(IReadOnlyList<int> cards, HandCardLayoutPlan plan, bool merged)
        {
            if (!merged) _shared.Clear();
            for (int i = 0; merged && i < cards.Count; i++)
            {
                int top = plan.SlotToRepresentativeSlot[i];
                if (top >= 0) _shared[cards[i]] = plan.VisibleSlots[plan.SlotToVisualIndex[top]].Place;
            }
        }

        internal void Forget()
        {
            _own.Clear();
            _shared.Clear();
        }
    }

    /// <summary>What a card is, and the name on its face.</summary>
    internal readonly struct HandCardFace
    {
        internal readonly int CardId;
        internal readonly bool IsTemp;
        internal readonly int PurifyNum;
        internal readonly int BattleCost;
        internal readonly HandCardCategory Category;
        internal readonly bool IsCurse;
        internal readonly string Name;

        internal HandCardFace(int cardId, bool isTemp, int purifyNum, int battleCost, HandCardCategory category, bool isCurse, string name)
        {
            CardId = cardId;
            IsTemp = isTemp;
            PurifyNum = purifyNum;
            BattleCost = battleCost;
            Category = category;
            IsCurse = isCurse;
            Name = name;
        }
    }

    /// <summary>
    /// A card can turn into another one. The game changes what it is at once, but its face only when the effect on it is
    /// over. Until then it is still the card that is seen, so that it neither leaves its place nor counts as the new one.
    /// </summary>
    internal sealed class HandCardFaces
    {
        // The effect takes about a second. Two cards of the same name cannot be told apart by their faces.
        internal const double PatienceSeconds = 2.0;

        private readonly Dictionary<int, HandCardFace> _seen = new Dictionary<int, HandCardFace>();
        private readonly Dictionary<int, double> _changedAt = new Dictionary<int, double>();

        internal HandCardFace Of(int card, HandCardFace face, double now)
        {
            if (_seen.TryGetValue(card, out HandCardFace seen) && seen.CardId != face.CardId
                && face.Name != null && seen.Name == face.Name)
            {
                if (!_changedAt.TryGetValue(card, out double since)) _changedAt.Add(card, since = now);
                if (now >= since && now - since < PatienceSeconds) return seen;
            }
            _changedAt.Remove(card);
            _seen[card] = face;
            return face;
        }

        internal void Forget()
        {
            _seen.Clear();
            _changedAt.Clear();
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
            internal int Place;
            // The place of the first group with the same card.
            internal int Lead;
            internal int RepresentativeSlot;
            internal int BestPurifyNum;
            internal int VisibleCount;
        }

        /// <summary>
        /// CardType: 1=Attack, 2=Defend, 3=Effect, 4=Counter, 8=Curse, 9=Build.
        /// EffectType: 1=Attack, 2=Defense, only asked for cards without a type.
        /// Counter cards answer an effect card and never come up in a fight, so they are no
        /// defense cards.
        /// </summary>
        internal static HandCardCategory ClassifyCard(int cardTypeRaw, int effectTypeRaw)
        {
            int kind = cardTypeRaw != 0 ? cardTypeRaw : effectTypeRaw;
            return kind == 1 ? HandCardCategory.Attack
                : kind == 2 ? HandCardCategory.Defense
                : HandCardCategory.Effect;
        }

        /// <summary>A card on its way out of the hand is not there to be shown any more.</summary>
        internal static bool HasCardOf(IReadOnlyList<HandCardDescriptor> cards, HandCardFilterMode filter)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i].IsPending && IsOf(cards[i], filter)) return true;
            }
            return false;
        }

        internal static bool IsOf(HandCardDescriptor card, HandCardFilterMode filter)
        {
            switch (filter)
            {
                case HandCardFilterMode.Attack: return card.Category == HandCardCategory.Attack;
                case HandCardFilterMode.Defense: return card.Category == HandCardCategory.Defense;
                case HandCardFilterMode.Effect: return card.Category == HandCardCategory.Effect;
                default: return true;
            }
        }

        internal static HandCardLayoutPlan BuildPlan(
            IReadOnlyList<HandCardDescriptor> cards,
            HandCardFilterMode filter,
            bool mergeDuplicates,
            HandCardSortMode sortMode)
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
                    default);
            }

            int attackCount = 0;
            int defenseCount = 0;
            for (int i = 0; i < count; i++)
            {
                HandCardDescriptor d = cards[i];
                if (d.Category == HandCardCategory.Attack) attackCount++;
                else if (d.Category == HandCardCategory.Defense) defenseCount++;
            }

            // Step 1: Decide which non-pending slots pass the filter and group identical keys if merging.
            var groups = new List<GroupAccumulator>(count);
            var groupByKey = mergeDuplicates ? new Dictionary<HandCardMergeKey, int>(count) : null;
            int[] slotGroupIndex = new int[count];
            for (int i = 0; i < count; i++) slotGroupIndex[i] = -1;

            for (int i = 0; i < count; i++)
            {
                HandCardDescriptor d = cards[i];
                if (d.IsPending)
                {
                    // Pending cards are mid-play animation; never placed in visible fan.
                    continue;
                }

                // What can answer a card right now is never hidden.
                if (!d.ProtectedByQuickResponse && !IsOf(d, filter))
                {
                    continue;
                }

                if (mergeDuplicates)
                {
                    if (groupByKey.TryGetValue(d.Key, out int gIdx))
                    {
                        GroupAccumulator g = groups[gIdx];
                        g.VisibleCount++;
                        g.Place = Math.Min(g.Place, d.Place);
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
                            Place = d.Place,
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
                        Place = d.Place,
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

            bool byKind = sortMode == HandCardSortMode.Category;
            for (int i = 0; byKind && i < groupCount; i++)
            {
                GroupAccumulator g = groups[i];
                g.Lead = g.Place;
                for (int k = 0; k < groupCount; k++)
                {
                    if (IsSameCard(groups[k].Key, g.Key)) g.Lead = Math.Min(g.Lead, groups[k].Place);
                }
                groups[i] = g;
            }
            Array.Sort(order, (a, b) => CompareGroups(groups[a], groups[b], byKind));

            // Step 3: Materialize final left-to-right visual fan slots and lookup maps.
            var visibleSlots = new HandCardSlotPlan[groupCount];
            for (int visualIdx = 0; visualIdx < groupCount; visualIdx++)
            {
                GroupAccumulator g = groups[order[visualIdx]];
                visibleSlots[visualIdx] = new HandCardSlotPlan(
                    g.RepresentativeSlot,
                    g.VisibleCount,
                    visualIdx,
                    g.Key,
                    g.Place);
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
                new HandCardCounts(attackCount, defenseCount, count - attackCount - defenseCount));
        }

        private static bool IsSameCard(HandCardMergeKey a, HandCardMergeKey b)
        {
            return a.CardId == b.CardId && a.BattleCost == b.BattleCost && a.Category == b.Category;
        }

        // By kind the same card stays together, also where it is not merged. Apart from that the longer it has been in
        // the hand, the further left, as in the game itself.
        private static int CompareGroups(GroupAccumulator a, GroupAccumulator b, bool byKind)
        {
            int cmp = byKind ? a.Key.Category.CompareTo(b.Key.Category) : 0;
            if (cmp == 0 && byKind) cmp = a.Key.BattleCost.CompareTo(b.Key.BattleCost);
            if (cmp == 0 && byKind) cmp = a.Lead.CompareTo(b.Lead);
            if (cmp == 0) cmp = a.Place.CompareTo(b.Place);
            return cmp != 0 ? cmp : a.FirstSlot.CompareTo(b.FirstSlot);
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

        /// <summary>
        /// How many cards are more than the hand may hold. A full hand is no reason to warn.
        /// </summary>
        internal static int CardsOverLimit(int? count, int? limit)
        {
            return count.HasValue && limit.HasValue && limit.Value > 0 ? Math.Max(0, count.Value - limit.Value) : 0;
        }

        /// <summary>
        /// Sorting by cost used to be a third choice (2). Only attack and defense cards have
        /// a cost, so it was nearly the same as sorting by category.
        /// </summary>
        internal static HandCardSortMode ReadSort(int raw)
        {
            return raw == 1 || raw == 2 ? HandCardSortMode.Category : HandCardSortMode.Original;
        }
    }
}
