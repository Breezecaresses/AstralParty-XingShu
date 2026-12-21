using System;
using System.Collections.Generic;

namespace XingShuRuntime.MatchPort
{
    internal enum EconomyEventKind
    {
        ShopVisit = 0,
        RelicChoice = 1,
        RelicShopBuy = 2,
    }

    internal sealed class ShopVisitRecord
    {
        internal int Sequence;
        internal int Round;
        internal long PlayerId;
        internal int SeatIndex;
        internal string PlayerName;
        internal string HeroName;
        internal string ShopKind;
        internal int[] OfferedCardIds;
        internal readonly List<int> BoughtCardIds = new List<int>();
        internal readonly List<int> BoughtSlotIndices = new List<int>();
        internal readonly List<long> AssistPlayerIds = new List<long>();
        internal int CardUnitPrice = -1;
        internal int FreeCardCount;
        internal bool IsActive;
        internal double UpdatedRealTime;

        internal int[] GetUnboughtCardIds()
        {
            if (OfferedCardIds == null || OfferedCardIds.Length == 0) return new int[0];
            if (BoughtSlotIndices.Count == 0 && BoughtCardIds.Count == 0)
            {
                var all = new List<int>(OfferedCardIds.Length);
                for (int i = 0; i < OfferedCardIds.Length; i++)
                {
                    if (OfferedCardIds[i] > 0) all.Add(OfferedCardIds[i]);
                }
                return all.ToArray();
            }

            if (BoughtSlotIndices.Count > 0)
            {
                var rem = new List<int>(OfferedCardIds.Length);
                for (int i = 0; i < OfferedCardIds.Length; i++)
                {
                    if (OfferedCardIds[i] > 0 && !BoughtSlotIndices.Contains(i))
                    {
                        rem.Add(OfferedCardIds[i]);
                    }
                }
                return rem.ToArray();
            }

            // Fallback when only direct card IDs were recorded without slot indices
            var consumed = new Dictionary<int, int>();
            for (int i = 0; i < BoughtCardIds.Count; i++)
            {
                int id = BoughtCardIds[i];
                consumed[id] = consumed.TryGetValue(id, out int c) ? c + 1 : 1;
            }
            var fallback = new List<int>(OfferedCardIds.Length);
            for (int i = 0; i < OfferedCardIds.Length; i++)
            {
                int id = OfferedCardIds[i];
                if (id <= 0) continue;
                if (consumed.TryGetValue(id, out int c) && c > 0)
                {
                    consumed[id] = c - 1;
                    continue;
                }
                fallback.Add(id);
            }
            return fallback.ToArray();
        }
    }

    internal sealed class RelicChoiceRecord
    {
        internal int Sequence;
        internal int Round;
        internal long PlayerId;
        internal int SeatIndex;
        internal string PlayerName;
        internal string HeroName;
        internal readonly List<int[]> RerollHistory = new List<int[]>();
        internal int[] OfferedRelicIds;
        internal int ChosenRelicId;
        internal int[] UnchosenRelicIds;
        internal bool IsReroll;
        internal bool IsPending;
        internal bool AwaitingRerollOffer;
        internal bool IsShopBuy;
        internal double UpdatedRealTime;
    }

    internal sealed class EconomyHistoryEntry
    {
        internal int Sequence;
        internal int Round;
        internal long PlayerId;
        internal EconomyEventKind Kind;
        internal ShopVisitRecord ShopVisit;
        internal RelicChoiceRecord RelicChoice;
    }

    internal sealed class PlayerEconomySnapshot
    {
        internal long PlayerId;
        internal int SeatIndex;
        internal string PlayerName;
        internal string HeroName;
        internal readonly List<int> OwnedRelicIds = new List<int>();
        internal readonly List<int> BoughtCardIds = new List<int>();
        internal int TotalShopVisits;
        internal int TotalBoughtCards;
        internal int TotalChosenRelics;
        internal int TotalSkippedRelics;
        internal ShopVisitRecord ActiveShopVisit;
        internal RelicChoiceRecord ActiveRelicChoice;
    }

    /// <summary>
    /// Thread-safe, UI-agnostic ledger storing live & round-by-round match history
    /// for shop offers/purchases and relic/chip choices (chosen, unchosen, rerolled).
    /// </summary>
    internal sealed class MatchEconomyLedger
    {
        private readonly object _lock = new object();
        private readonly List<ShopVisitRecord> _shopVisits = new List<ShopVisitRecord>();
        private readonly List<RelicChoiceRecord> _relicChoices = new List<RelicChoiceRecord>();
        private readonly List<EconomyHistoryEntry> _history = new List<EconomyHistoryEntry>();
        private readonly Dictionary<long, PlayerEconomySnapshot> _players = new Dictionary<long, PlayerEconomySnapshot>();
        private readonly Dictionary<long, ShopVisitRecord> _activeShops = new Dictionary<long, ShopVisitRecord>();
        private readonly Dictionary<long, RelicChoiceRecord> _pendingRelics = new Dictionary<long, RelicChoiceRecord>();
        private readonly Dictionary<long, HashSet<int>> _activeBoughtIndices = new Dictionary<long, HashSet<int>>();

        private int _sequence;
        private int _version;

        internal int CurrentRound { get; private set; }
        internal long RoomId { get; private set; }
        internal long StartTime { get; private set; }
        internal int Version
        {
            get { lock (_lock) return _version; }
        }

        internal void Reset(long roomId = 0L, long startTime = 0L)
        {
            lock (_lock)
            {
                RoomId = roomId;
                StartTime = startTime;
                CurrentRound = 1;
                _sequence = 0;
                _shopVisits.Clear();
                _relicChoices.Clear();
                _history.Clear();
                _players.Clear();
                _activeShops.Clear();
                _pendingRelics.Clear();
                _activeBoughtIndices.Clear();
                _version++;
            }
        }

        internal void OnRoundStart(int round)
        {
            if (round <= 0) return;
            lock (_lock)
            {
                if (round > CurrentRound || CurrentRound <= 0)
                {
                    CurrentRound = round;
                    _version++;
                }
            }
        }

        internal void UpsertPlayerMeta(long playerId, string playerName, string heroName, IList<int> ownedRelicIds, int seatIndex = 0)
        {
            if (playerId <= 0) return;
            lock (_lock)
            {
                var snap = EnsurePlayerLocked(playerId, playerName, heroName, seatIndex);
                bool changed = false;
                if (seatIndex > 0 && snap.SeatIndex != seatIndex)
                {
                    snap.SeatIndex = seatIndex;
                    changed = true;
                }
                if (ownedRelicIds != null && (ownedRelicIds.Count > 0 || snap.TotalChosenRelics == 0))
                {
                    if (!AreSameIntList(snap.OwnedRelicIds, ownedRelicIds))
                    {
                        snap.OwnedRelicIds.Clear();
                        for (int i = 0; i < ownedRelicIds.Count; i++)
                        {
                            int rid = ownedRelicIds[i];
                            if (rid > 0 && !snap.OwnedRelicIds.Contains(rid))
                            {
                                snap.OwnedRelicIds.Add(rid);
                            }
                        }
                        changed = true;
                    }
                }
                if (changed) _version++;
            }
        }

        internal void OnShopOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            string shopKind,
            IList<int> cards,
            IList<bool> alreadys,
            double realNow,
            int cardUnitPrice = -1,
            int freeCardCount = 0)
        {
            if (playerId <= 0 || cards == null || cards.Count == 0) return;
            lock (_lock)
            {
                int useRound = ResolveRoundLocked(round);
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                int[] offeredCopy = CopyPositiveOrAll(cards);

                if (_activeShops.TryGetValue(playerId, out var existing)
                    && existing.IsActive
                    && existing.ShopKind == shopKind
                    && existing.Round == useRound
                    && AreSameArray(existing.OfferedCardIds, offeredCopy))
                {
                    if (cardUnitPrice >= 0) existing.CardUnitPrice = cardUnitPrice;
                    if (freeCardCount > 0) existing.FreeCardCount = freeCardCount;
                    existing.UpdatedRealTime = realNow;
                    _version++;
                    return;
                }

                // Close previous open shop visit for this player before opening a new one.
                if (existing != null && existing.IsActive)
                {
                    existing.IsActive = false;
                }

                var visit = new ShopVisitRecord
                {
                    Sequence = ++_sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    SeatIndex = snap.SeatIndex,
                    PlayerName = snap.PlayerName,
                    HeroName = snap.HeroName,
                    ShopKind = string.IsNullOrEmpty(shopKind) ? "商店" : shopKind,
                    OfferedCardIds = offeredCopy,
                    CardUnitPrice = cardUnitPrice,
                    FreeCardCount = Math.Max(0, freeCardCount),
                    IsActive = true,
                    UpdatedRealTime = realNow,
                };
                var boughtIdxSet = new HashSet<int>();
                if (alreadys != null)
                {
                    for (int i = 0; i < alreadys.Count && i < offeredCopy.Length; i++)
                    {
                        if (alreadys[i])
                        {
                            boughtIdxSet.Add(i);
                            if (!visit.BoughtSlotIndices.Contains(i)) visit.BoughtSlotIndices.Add(i);
                        }
                    }
                }
                _activeShops[playerId] = visit;
                _activeBoughtIndices[playerId] = boughtIdxSet;
                snap.ActiveShopVisit = visit;
                snap.TotalShopVisits++;
                _shopVisits.Add(visit);
                _history.Add(new EconomyHistoryEntry
                {
                    Sequence = visit.Sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    Kind = EconomyEventKind.ShopVisit,
                    ShopVisit = visit,
                });
                _version++;
            }
        }

        internal void OnShopBuy(
            int round,
            long playerId,
            string playerName,
            string heroName,
            string shopKind,
            IList<int> shelfCards,
            IList<int> buyCards,
            long assistPlayerId,
            IList<bool> alreadys,
            bool isClose,
            double realNow)
        {
            if (playerId <= 0) return;
            lock (_lock)
            {
                int useRound = ResolveRoundLocked(round);
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                int[] shelfCopy = shelfCards != null && shelfCards.Count > 0 ? CopyPositiveOrAll(shelfCards) : null;

                ShopVisitRecord visit;
                if (!_activeShops.TryGetValue(playerId, out visit) || visit == null || !visit.IsActive || visit.ShopKind != shopKind)
                {
                    visit = new ShopVisitRecord
                    {
                        Sequence = ++_sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        SeatIndex = snap.SeatIndex,
                        PlayerName = snap.PlayerName,
                        HeroName = snap.HeroName,
                        ShopKind = string.IsNullOrEmpty(shopKind) ? "商店" : shopKind,
                        OfferedCardIds = shelfCopy ?? new int[0],
                        IsActive = true,
                        UpdatedRealTime = realNow,
                    };
                    _activeShops[playerId] = visit;
                    _activeBoughtIndices[playerId] = new HashSet<int>();
                    snap.ActiveShopVisit = visit;
                    snap.TotalShopVisits++;
                    _shopVisits.Add(visit);
                    _history.Add(new EconomyHistoryEntry
                    {
                        Sequence = visit.Sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        Kind = EconomyEventKind.ShopVisit,
                        ShopVisit = visit,
                    });
                }
                else if (shelfCopy != null && shelfCopy.Length > 0 && visit.OfferedCardIds.Length == 0)
                {
                    visit.OfferedCardIds = shelfCopy;
                }

                if (!_activeBoughtIndices.TryGetValue(playerId, out var seenIdx))
                {
                    seenIdx = new HashSet<int>();
                    _activeBoughtIndices[playerId] = seenIdx;
                }

                bool addedFromAlreadys = false;
                if (alreadys != null && visit.OfferedCardIds != null && visit.OfferedCardIds.Length > 0)
                {
                    for (int i = 0; i < alreadys.Count && i < visit.OfferedCardIds.Length; i++)
                    {
                        if (alreadys[i] && seenIdx.Add(i))
                        {
                            if (!visit.BoughtSlotIndices.Contains(i)) visit.BoughtSlotIndices.Add(i);
                            int cid = visit.OfferedCardIds[i];
                            if (cid > 0)
                            {
                                visit.BoughtCardIds.Add(cid);
                                snap.BoughtCardIds.Add(cid);
                                snap.TotalBoughtCards++;
                                addedFromAlreadys = true;
                            }
                        }
                    }
                }

                // PVEShopBuyS2C.BuyCards & ShopBuyS2C.BuyCards carry 0-based shelf slot indices (0..Cards.Count-1).
                // Resolve slot indices against OfferedCardIds and dedup via seenIdx so slots 1/3 never leak as "卡牌#1"/"卡牌#3"
                // and never double-count with Alreadys. Direct card IDs (>= 1000) remain supported as fallback.
                if (buyCards != null && buyCards.Count > 0)
                {
                    int shelfLen = visit.OfferedCardIds != null ? visit.OfferedCardIds.Length : 0;
                    for (int i = 0; i < buyCards.Count; i++)
                    {
                        int rawVal = buyCards[i];
                        if (shelfLen > 0 && rawVal >= 0 && rawVal < shelfLen)
                        {
                            if (seenIdx.Add(rawVal))
                            {
                                if (!visit.BoughtSlotIndices.Contains(rawVal)) visit.BoughtSlotIndices.Add(rawVal);
                                int cid = visit.OfferedCardIds[rawVal];
                                if (cid > 0)
                                {
                                    visit.BoughtCardIds.Add(cid);
                                    snap.BoughtCardIds.Add(cid);
                                    snap.TotalBoughtCards++;
                                }
                            }
                        }
                        else if (!addedFromAlreadys && rawVal >= 1000)
                        {
                            // Direct card ID fallback (e.g. unit tests or non-slot-indexed callers)
                            int matchedSlot = -1;
                            for (int s = 0; s < shelfLen; s++)
                            {
                                if (visit.OfferedCardIds[s] == rawVal && !seenIdx.Contains(s))
                                {
                                    matchedSlot = s;
                                    break;
                                }
                            }
                            if (matchedSlot >= 0)
                            {
                                seenIdx.Add(matchedSlot);
                                if (!visit.BoughtSlotIndices.Contains(matchedSlot)) visit.BoughtSlotIndices.Add(matchedSlot);
                            }
                            else if (shelfLen > 0 && visit.BoughtCardIds.Contains(rawVal))
                            {
                                continue;
                            }
                            visit.BoughtCardIds.Add(rawVal);
                            snap.BoughtCardIds.Add(rawVal);
                            snap.TotalBoughtCards++;
                        }
                    }
                }

                if (assistPlayerId > 0 && assistPlayerId != playerId && !visit.AssistPlayerIds.Contains(assistPlayerId))
                {
                    visit.AssistPlayerIds.Add(assistPlayerId);
                }
                visit.UpdatedRealTime = realNow;
                if (isClose)
                {
                    visit.IsActive = false;
                    if (snap.ActiveShopVisit == visit) snap.ActiveShopVisit = null;
                }
                _version++;
            }
        }

        internal void OnVendorOffer(int round, long playerId, string playerName, string heroName, int cardId, double realNow, int unitPrice = -1)
        {
            if (playerId <= 0 || cardId <= 0) return;
            OnShopOffer(round, playerId, playerName, heroName, "流浪商人", new[] { cardId }, null, realNow, unitPrice, 0);
        }

        internal void OnVendorResult(int round, long playerId, string playerName, string heroName, bool isBuy, double realNow)
        {
            if (playerId <= 0) return;
            lock (_lock)
            {
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                if (_activeShops.TryGetValue(playerId, out var visit) && visit != null && visit.ShopKind == "流浪商人")
                {
                    if (isBuy && visit.OfferedCardIds.Length > 0 && visit.BoughtCardIds.Count == 0)
                    {
                        int cid = visit.OfferedCardIds[0];
                        if (cid > 0)
                        {
                            if (!visit.BoughtSlotIndices.Contains(0)) visit.BoughtSlotIndices.Add(0);
                            visit.BoughtCardIds.Add(cid);
                            snap.BoughtCardIds.Add(cid);
                            snap.TotalBoughtCards++;
                        }
                    }
                    visit.IsActive = false;
                    visit.UpdatedRealTime = realNow;
                    if (snap.ActiveShopVisit == visit) snap.ActiveShopVisit = null;
                    _version++;
                }
            }
        }

        internal void OnPlantCardSelected(int round, long playerId, string playerName, string heroName, int cardId, double realNow)
        {
            if (playerId <= 0) return;
            lock (_lock)
            {
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                if (_activeShops.TryGetValue(playerId, out var visit) && visit != null && visit.ShopKind == "植物商店")
                {
                    if (cardId > 0)
                    {
                        int slotIdx = -1;
                        if (visit.OfferedCardIds != null)
                        {
                            for (int i = 0; i < visit.OfferedCardIds.Length; i++)
                            {
                                if (visit.OfferedCardIds[i] == cardId && !visit.BoughtSlotIndices.Contains(i))
                                {
                                    slotIdx = i;
                                    break;
                                }
                            }
                        }
                        if (slotIdx >= 0) visit.BoughtSlotIndices.Add(slotIdx);
                        visit.BoughtCardIds.Add(cardId);
                        snap.BoughtCardIds.Add(cardId);
                        snap.TotalBoughtCards++;
                    }
                    visit.IsActive = false;
                    visit.UpdatedRealTime = realNow;
                    if (snap.ActiveShopVisit == visit) snap.ActiveShopVisit = null;
                    _version++;
                }
                else if (cardId > 0)
                {
                    // Fallback if 5401 offer was missed: still record bought building card cleanly
                    int useRound = ResolveRoundLocked(round);
                    var fallback = new ShopVisitRecord
                    {
                        Sequence = ++_sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        PlayerName = snap.PlayerName,
                        HeroName = snap.HeroName,
                        SeatIndex = snap.SeatIndex,
                        ShopKind = "植物商店",
                        OfferedCardIds = new[] { cardId },
                        IsActive = false,
                        UpdatedRealTime = realNow,
                    };
                    fallback.BoughtSlotIndices.Add(0);
                    fallback.BoughtCardIds.Add(cardId);
                    snap.BoughtCardIds.Add(cardId);
                    snap.TotalBoughtCards++;
                    snap.TotalShopVisits++;
                    _shopVisits.Add(fallback);
                    _history.Add(new EconomyHistoryEntry
                    {
                        Sequence = fallback.Sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        Kind = EconomyEventKind.ShopVisit,
                        ShopVisit = fallback,
                    });
                    _version++;
                }
            }
        }

        internal void OnRelicOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            IList<int> offeredRelics,
            bool isReroll,
            double realNow)
        {
            if (playerId <= 0 || offeredRelics == null || offeredRelics.Count == 0) return;
            lock (_lock)
            {
                int useRound = ResolveRoundLocked(round);
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                int[] offered = CopyUniquePositive(offeredRelics);
                if (offered.Length == 0) return;

                if (_pendingRelics.TryGetValue(playerId, out var prev) && prev != null && (prev.IsPending || prev.AwaitingRerollOffer))
                {
                    if (prev.IsPending && AreSameArray(prev.OfferedRelicIds, offered))
                    {
                        prev.UpdatedRealTime = realNow;
                        _version++;
                        return;
                    }

                    // If this is a reroll continuation of the same selection session, group all rerolls into ONE card!
                    if (isReroll || (prev.AwaitingRerollOffer && useRound == prev.Round))
                    {
                        if (!prev.AwaitingRerollOffer && prev.OfferedRelicIds != null && prev.OfferedRelicIds.Length > 0)
                        {
                            prev.RerollHistory.Add((int[])prev.OfferedRelicIds.Clone());
                            snap.TotalSkippedRelics += prev.OfferedRelicIds.Length;
                        }
                        prev.Round = useRound;
                        prev.SeatIndex = snap.SeatIndex;
                        prev.PlayerName = snap.PlayerName;
                        prev.HeroName = snap.HeroName;
                        prev.OfferedRelicIds = offered;
                        prev.ChosenRelicId = 0;
                        prev.UnchosenRelicIds = new int[0];
                        prev.IsPending = true;
                        prev.AwaitingRerollOffer = false;
                        prev.IsReroll = false;
                        prev.UpdatedRealTime = realNow;
                        snap.ActiveRelicChoice = prev;
                        _version++;
                        return;
                    }

                    // Otherwise close previous abandoned pending offer before opening a fresh session
                    prev.IsPending = false;
                    prev.AwaitingRerollOffer = false;
                    prev.IsReroll = true;
                    prev.ChosenRelicId = 0;
                    if (prev.OfferedRelicIds != null && prev.OfferedRelicIds.Length > 0)
                    {
                        prev.UnchosenRelicIds = (int[])prev.OfferedRelicIds.Clone();
                        snap.TotalSkippedRelics += prev.UnchosenRelicIds.Length;
                    }
                }

                var rec = new RelicChoiceRecord
                {
                    Sequence = ++_sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    SeatIndex = snap.SeatIndex,
                    PlayerName = snap.PlayerName,
                    HeroName = snap.HeroName,
                    OfferedRelicIds = offered,
                    ChosenRelicId = 0,
                    UnchosenRelicIds = new int[0],
                    IsReroll = false,
                    IsPending = true,
                    AwaitingRerollOffer = false,
                    IsShopBuy = false,
                    UpdatedRealTime = realNow,
                };
                _pendingRelics[playerId] = rec;
                snap.ActiveRelicChoice = rec;
                _relicChoices.Add(rec);
                _history.Add(new EconomyHistoryEntry
                {
                    Sequence = rec.Sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    Kind = EconomyEventKind.RelicChoice,
                    RelicChoice = rec,
                });
                _version++;
            }
        }

        internal void OnRelicSelect(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int chosenRelicId,
            bool isReroll,
            double realNow)
        {
            if (playerId <= 0) return;
            lock (_lock)
            {
                int useRound = ResolveRoundLocked(round);
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                if (_pendingRelics.TryGetValue(playerId, out var pending) && pending != null && pending.IsPending)
                {
                    pending.UpdatedRealTime = realNow;
                    pending.SeatIndex = snap.SeatIndex;
                    if (isReroll)
                    {
                        // Archive this rerolled offer into the session's RerollHistory and wait for the next offer
                        if (pending.OfferedRelicIds != null && pending.OfferedRelicIds.Length > 0)
                        {
                            pending.RerollHistory.Add((int[])pending.OfferedRelicIds.Clone());
                            snap.TotalSkippedRelics += pending.OfferedRelicIds.Length;
                            pending.UnchosenRelicIds = (int[])pending.OfferedRelicIds.Clone();
                        }
                        pending.OfferedRelicIds = new int[0];
                        pending.IsPending = false;
                        pending.AwaitingRerollOffer = true;
                        pending.IsReroll = true;
                        pending.ChosenRelicId = 0;
                        _version++;
                        return;
                    }
                    else if (chosenRelicId <= 0)
                    {
                        // Genuine skip/cancel without rerolling: keep final OfferedRelicIds intact (do not duplicate into RerollHistory)
                        if (pending.OfferedRelicIds != null && pending.OfferedRelicIds.Length > 0)
                        {
                            pending.UnchosenRelicIds = (int[])pending.OfferedRelicIds.Clone();
                            snap.TotalSkippedRelics += pending.UnchosenRelicIds.Length;
                        }
                        pending.IsPending = false;
                        pending.AwaitingRerollOffer = false;
                        pending.IsReroll = true;
                        pending.ChosenRelicId = 0;
                        if (snap.ActiveRelicChoice == pending) snap.ActiveRelicChoice = null;
                        _pendingRelics.Remove(playerId);
                        _version++;
                        return;
                    }
                    else
                    {
                        pending.IsPending = false;
                        pending.AwaitingRerollOffer = false;
                        pending.IsReroll = false;
                        pending.ChosenRelicId = chosenRelicId;
                        pending.UnchosenRelicIds = ExcludeOne(pending.OfferedRelicIds, chosenRelicId);
                        snap.TotalChosenRelics++;
                        snap.TotalSkippedRelics += pending.UnchosenRelicIds.Length;
                        if (!snap.OwnedRelicIds.Contains(chosenRelicId))
                        {
                            snap.OwnedRelicIds.Add(chosenRelicId);
                        }
                        if (snap.ActiveRelicChoice == pending) snap.ActiveRelicChoice = null;
                        _pendingRelics.Remove(playerId);
                        _version++;
                        return;
                    }
                }

                if (!isReroll && chosenRelicId > 0)
                {
                    var rec = new RelicChoiceRecord
                    {
                        Sequence = ++_sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        SeatIndex = snap.SeatIndex,
                        PlayerName = snap.PlayerName,
                        HeroName = snap.HeroName,
                        OfferedRelicIds = new[] { chosenRelicId },
                        ChosenRelicId = chosenRelicId,
                        UnchosenRelicIds = new int[0],
                        IsReroll = false,
                        IsPending = false,
                        AwaitingRerollOffer = false,
                        IsShopBuy = false,
                        UpdatedRealTime = realNow,
                    };
                    snap.TotalChosenRelics++;
                    if (!snap.OwnedRelicIds.Contains(chosenRelicId)) snap.OwnedRelicIds.Add(chosenRelicId);
                    _relicChoices.Add(rec);
                    _history.Add(new EconomyHistoryEntry
                    {
                        Sequence = rec.Sequence,
                        Round = useRound,
                        PlayerId = playerId,
                        Kind = EconomyEventKind.RelicChoice,
                        RelicChoice = rec,
                    });
                    _version++;
                }
            }
        }

        internal void OnRelicBuy(int round, long playerId, string playerName, string heroName, int relicId, double realNow)
        {
            if (playerId <= 0 || relicId <= 0) return;
            lock (_lock)
            {
                int useRound = ResolveRoundLocked(round);
                var snap = EnsurePlayerLocked(playerId, playerName, heroName);
                var rec = new RelicChoiceRecord
                {
                    Sequence = ++_sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    SeatIndex = snap.SeatIndex,
                    PlayerName = snap.PlayerName,
                    HeroName = snap.HeroName,
                    OfferedRelicIds = new[] { relicId },
                    ChosenRelicId = relicId,
                    UnchosenRelicIds = new int[0],
                    IsReroll = false,
                    IsPending = false,
                    IsShopBuy = true,
                    UpdatedRealTime = realNow,
                };
                snap.TotalChosenRelics++;
                if (!snap.OwnedRelicIds.Contains(relicId)) snap.OwnedRelicIds.Add(relicId);
                _relicChoices.Add(rec);
                _history.Add(new EconomyHistoryEntry
                {
                    Sequence = rec.Sequence,
                    Round = useRound,
                    PlayerId = playerId,
                    Kind = EconomyEventKind.RelicShopBuy,
                    RelicChoice = rec,
                });
                _version++;
            }
        }

        internal void OnSyncRelics(long playerId, string playerName, string heroName, IList<int> ownedRelicIds)
        {
            UpsertPlayerMeta(playerId, playerName, heroName, ownedRelicIds);
        }

        internal List<PlayerEconomySnapshot> GetPlayerSnapshots()
        {
            lock (_lock)
            {
                var list = new List<PlayerEconomySnapshot>(_players.Count);
                foreach (var kv in _players)
                {
                    var src = kv.Value;
                    var copy = new PlayerEconomySnapshot
                    {
                        PlayerId = src.PlayerId,
                        SeatIndex = src.SeatIndex,
                        PlayerName = src.PlayerName,
                        HeroName = src.HeroName,
                        TotalShopVisits = src.TotalShopVisits,
                        TotalBoughtCards = src.TotalBoughtCards,
                        TotalChosenRelics = src.TotalChosenRelics,
                        TotalSkippedRelics = src.TotalSkippedRelics,
                        ActiveShopVisit = src.ActiveShopVisit,
                        ActiveRelicChoice = src.ActiveRelicChoice,
                    };
                    copy.OwnedRelicIds.AddRange(src.OwnedRelicIds);
                    copy.BoughtCardIds.AddRange(src.BoughtCardIds);
                    list.Add(copy);
                }
                list.Sort((a, b) =>
                {
                    int sa = a.SeatIndex > 0 ? a.SeatIndex : int.MaxValue;
                    int sb = b.SeatIndex > 0 ? b.SeatIndex : int.MaxValue;
                    int cmp = sa.CompareTo(sb);
                    return cmp != 0 ? cmp : a.PlayerId.CompareTo(b.PlayerId);
                });
                return list;
            }
        }

        internal List<EconomyHistoryEntry> GetFilteredHistory(long filterPlayerId, int filterCategory, bool newestFirst = true)
        {
            // filterCategory: 0 = all, 1 = shop visits only, 2 = relics only
            lock (_lock)
            {
                var outList = new List<EconomyHistoryEntry>(_history.Count);
                int start = newestFirst ? _history.Count - 1 : 0;
                int end = newestFirst ? -1 : _history.Count;
                int step = newestFirst ? -1 : 1;
                for (int i = start; i != end; i += step)
                {
                    var item = _history[i];
                    if (filterPlayerId > 0 && item.PlayerId != filterPlayerId) continue;
                    if (filterCategory == 1 && item.Kind != EconomyEventKind.ShopVisit) continue;
                    if (filterCategory == 2 && item.Kind == EconomyEventKind.ShopVisit) continue;
                    outList.Add(item);
                }
                return outList;
            }
        }

        private int ResolveRoundLocked(int round)
        {
            if (round > CurrentRound) CurrentRound = round;
            return round > 0 ? round : Math.Max(1, CurrentRound);
        }

        private PlayerEconomySnapshot EnsurePlayerLocked(long playerId, string playerName, string heroName, int seatIndex = 0)
        {
            if (!_players.TryGetValue(playerId, out var snap))
            {
                snap = new PlayerEconomySnapshot
                {
                    PlayerId = playerId,
                    SeatIndex = seatIndex > 0 ? seatIndex : (_players.Count + 1),
                    PlayerName = string.IsNullOrEmpty(playerName) ? ("P" + playerId) : playerName,
                    HeroName = heroName ?? "",
                };
                _players[playerId] = snap;
            }
            else
            {
                if (seatIndex > 0) snap.SeatIndex = seatIndex;
                if (!string.IsNullOrEmpty(playerName) && (string.IsNullOrEmpty(snap.PlayerName) || snap.PlayerName.StartsWith("P")))
                {
                    snap.PlayerName = playerName;
                }
                if (!string.IsNullOrEmpty(heroName))
                {
                    snap.HeroName = heroName;
                }
            }
            return snap;
        }

        private static int[] CopyPositiveOrAll(IList<int> src)
        {
            if (src == null || src.Count == 0) return new int[0];
            var res = new int[src.Count];
            for (int i = 0; i < src.Count; i++) res[i] = src[i];
            return res;
        }

        private static int[] CopyUniquePositive(IList<int> src)
        {
            if (src == null || src.Count == 0) return new int[0];
            var list = new List<int>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] > 0 && !list.Contains(src[i])) list.Add(src[i]);
            }
            return list.ToArray();
        }

        private static int[] ExcludeOne(int[] src, int exclude)
        {
            if (src == null || src.Length == 0) return new int[0];
            var list = new List<int>(src.Length);
            bool skipped = false;
            for (int i = 0; i < src.Length; i++)
            {
                if (!skipped && src[i] == exclude)
                {
                    skipped = true;
                    continue;
                }
                if (src[i] > 0) list.Add(src[i]);
            }
            return list.ToArray();
        }

        private static bool AreSameArray(int[] a, int[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static bool AreSameIntList(List<int> a, IList<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }
}
