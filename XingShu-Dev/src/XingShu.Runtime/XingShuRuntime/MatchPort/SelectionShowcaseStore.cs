using System;
using System.Collections.Generic;

namespace XingShuRuntime.MatchPort
{
    internal enum SelectionShowcaseKind
    {
        EmmaSkillCard = 1,
        RewardCard = 2,
        FannyEvent = 3,
        ShopCards = 4,
        RelicChoices = 5,
    }

    internal sealed class SelectionShowcaseEntry
    {
        internal long SequenceId;
        internal SelectionShowcaseKind Kind;
        internal int Round;
        internal long PlayerId;
        internal string PlayerName;
        internal string HeroName;
        internal int SeatIndex;
        internal long TargetPlayerId;
        internal string TargetPlayerName;
        internal string SourceLabel;
        internal int SkillId;
        internal int[] ItemIds;
        internal bool[] SelectedSlots;
        internal int RerollCount;
        internal int UnitPrice;
        internal int FreeCardCount;
        internal int CandidateCount;
        internal long AssistPlayerId;
        internal string AssistPlayerName;
        internal bool IsPending;
        internal bool IsDismissed;
        // Closed along with the others before anybody has seen it.
        internal bool ClosedUnseen;
        internal double CreatedRealTime;
        internal double UpdatedRealTime;
        internal double FinalizedRealTime;

        internal int SelectedCount
        {
            get
            {
                if (SelectedSlots == null) return 0;
                int c = 0;
                for (int i = 0; i < SelectedSlots.Length; i++)
                {
                    if (SelectedSlots[i]) c++;
                }
                return c;
            }
        }
    }

    /// <summary>
    /// Pure, deterministic state store driving the native-card selection showcase overlay
    /// for teammate/spectated Emma card discovery (5403), round reward cards (5377),
    /// Fanny 2-choose-1 events (5317), card shops (5215/5029/5323), and relic 3-choose-1 (5211).
    /// </summary>
    internal sealed class SelectionShowcaseStore
    {
        internal const double DefaultAutoHideSeconds = 10.0d;
        internal const double PendingStaleTimeoutSeconds = 90.0d;
        private const int MaxHistory = 16;

        private readonly List<SelectionShowcaseEntry> _entries = new List<SelectionShowcaseEntry>(MaxHistory);
        private long _nextSeq = 1;
        private int _version;

        internal int Version => _version;
        internal int Count => _entries.Count;

        internal void Clear()
        {
            _entries.Clear();
            _version++;
        }

        internal SelectionShowcaseEntry RecordSkillCardOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            long targetPlayerId,
            string targetPlayerName,
            int skillId,
            IList<int> cardIds,
            double realNow)
        {
            if (playerId <= 0 || cardIds == null || cardIds.Count == 0) return null;
            int[] clean = CopyPositiveIds(cardIds);
            if (clean.Length == 0) return null;

            string label = (skillId == 30801 || skillId == 30802 || (!string.IsNullOrEmpty(heroName) && heroName.Contains("艾玛")))
                ? "可能性选牌"
                : "技能选牌";

            var existing = FindPending(SelectionShowcaseKind.EmmaSkillCard, playerId);
            if (GoesOn(existing, round, realNow))
            {
                existing.PlayerName = NonEmpty(playerName, existing.PlayerName);
                existing.HeroName = NonEmpty(heroName, existing.HeroName);
                if (seatIndex > 0) existing.SeatIndex = seatIndex;
                existing.TargetPlayerId = targetPlayerId;
                existing.TargetPlayerName = targetPlayerName ?? "";
                existing.SkillId = skillId;
                existing.SourceLabel = label;
                existing.ItemIds = clean;
                existing.SelectedSlots = new bool[clean.Length];
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.EmmaSkillCard,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = heroName ?? "",
                SeatIndex = seatIndex,
                TargetPlayerId = targetPlayerId,
                TargetPlayerName = targetPlayerName ?? "",
                SourceLabel = label,
                SkillId = skillId,
                ItemIds = clean,
                SelectedSlots = new bool[clean.Length],
                UnitPrice = -1,
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordSkillCardSelection(long playerId, int chosenCardId, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPending(SelectionShowcaseKind.EmmaSkillCard, playerId);
            if (entry == null) return null;
            Finish(entry, chosenCardId, realNow);
            return entry;
        }

        internal SelectionShowcaseEntry RecordRewardCardOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            IList<int> cardIds,
            double realNow)
        {
            if (playerId <= 0 || cardIds == null || cardIds.Count == 0) return null;
            int[] clean = CopyPositiveIds(cardIds);
            if (clean.Length == 0) return null;

            var existing = FindPending(SelectionShowcaseKind.RewardCard, playerId);
            if (GoesOn(existing, round, realNow))
            {
                existing.ItemIds = clean;
                existing.SelectedSlots = new bool[clean.Length];
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.RewardCard,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = heroName ?? "",
                SeatIndex = seatIndex,
                SourceLabel = "奖励选牌",
                ItemIds = clean,
                SelectedSlots = new bool[clean.Length],
                UnitPrice = -1,
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordRewardCardSelection(long playerId, int chosenCardId, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPending(SelectionShowcaseKind.RewardCard, playerId);
            if (entry == null) return null;
            Finish(entry, chosenCardId, realNow);
            return entry;
        }

        internal SelectionShowcaseEntry RecordFannyEventOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            IList<int> offeredEventIds,
            double realNow)
        {
            if (playerId <= 0 || offeredEventIds == null || offeredEventIds.Count == 0) return null;
            // Preserve duplicate slots (official server draws Fanny's 2 events with replacement)
            int[] clean = CopyPositiveIds(offeredEventIds);
            if (clean.Length == 0) return null;

            var existing = FindPending(SelectionShowcaseKind.FannyEvent, playerId);
            if (GoesOn(existing, round, realNow))
            {
                existing.PlayerName = NonEmpty(playerName, existing.PlayerName);
                existing.HeroName = NonEmpty(heroName, existing.HeroName);
                if (seatIndex > 0) existing.SeatIndex = seatIndex;
                if (existing.ItemIds == null || clean.Length >= existing.ItemIds.Length)
                {
                    existing.ItemIds = clean;
                    existing.SelectedSlots = new bool[clean.Length];
                }
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.FannyEvent,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = NonEmpty(heroName, "芬妮"),
                SeatIndex = seatIndex,
                SourceLabel = "潜能二选一",
                ItemIds = clean,
                SelectedSlots = new bool[clean.Length],
                UnitPrice = -1,
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordFannyEventSelection(long playerId, int chosenEventId, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPending(SelectionShowcaseKind.FannyEvent, playerId);
            if (entry == null) return null;
            Finish(entry, chosenEventId, realNow);
            return entry;
        }

        internal SelectionShowcaseEntry RecordShopOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            string shopType,
            IList<int> cards,
            IList<bool> alreadys,
            int unitPrice,
            int freeCardCount,
            double realNow)
        {
            if (playerId <= 0 || cards == null || cards.Count == 0) return null;
            int[] clean = CopyPositiveIds(cards);
            if (clean.Length == 0) return null;

            bool[] sel = BuildAlreadyMask(clean.Length, alreadys);
            string label = NonEmpty(shopType, "商店");

            var existing = FindPending(SelectionShowcaseKind.ShopCards, playerId);
            if (GoesOn(existing, round, realNow) && existing.SourceLabel == label)
            {
                existing.PlayerName = NonEmpty(playerName, existing.PlayerName);
                existing.HeroName = NonEmpty(heroName, existing.HeroName);
                if (seatIndex > 0) existing.SeatIndex = seatIndex;
                existing.ItemIds = clean;
                existing.SelectedSlots = sel;
                if (unitPrice >= 0) existing.UnitPrice = unitPrice;
                if (freeCardCount >= 0) existing.FreeCardCount = freeCardCount;
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.ShopCards,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = heroName ?? "",
                SeatIndex = seatIndex,
                SourceLabel = label,
                ItemIds = clean,
                SelectedSlots = sel,
                UnitPrice = unitPrice,
                FreeCardCount = Math.Max(0, freeCardCount),
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordShopBuy(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            string shopType,
            IList<int> cards,
            IList<int> buyCards,
            IList<bool> alreadys,
            string assistPlayerName,
            bool isClose,
            double realNow,
            long assistPlayerId = 0L)
        {
            if (playerId <= 0) return null;
            string label = NonEmpty(shopType, "商店");
            var entry = FindPending(SelectionShowcaseKind.ShopCards, playerId);

            if (entry == null && cards != null && cards.Count > 0)
            {
                entry = RecordShopOffer(round, playerId, playerName, heroName, seatIndex, label, cards, alreadys, -1, 0, realNow);
            }
            if (entry == null) return null;

            if (cards != null && cards.Count > 0)
            {
                int[] updatedCards = CopyPositiveIds(cards);
                if (updatedCards.Length > 0 && !ArraysEqual(updatedCards, entry.ItemIds))
                {
                    entry.ItemIds = updatedCards;
                    entry.SelectedSlots = new bool[updatedCards.Length];
                }
            }

            if (entry.SelectedSlots == null || entry.SelectedSlots.Length != entry.ItemIds.Length)
            {
                entry.SelectedSlots = new bool[entry.ItemIds.Length];
            }

            // Apply official Alreadys mask (authoritative per-slot bought flags)
            if (alreadys != null && alreadys.Count > 0)
            {
                int n = Math.Min(entry.SelectedSlots.Length, alreadys.Count);
                for (int i = 0; i < n; i++)
                {
                    if (alreadys[i]) entry.SelectedSlots[i] = true;
                }
            }

            // Also resolve BuyCards (0-based slot index OR direct cardId fallback)
            if (buyCards != null && buyCards.Count > 0)
            {
                for (int i = 0; i < buyCards.Count; i++)
                {
                    int raw = buyCards[i];
                    if (raw >= 0 && raw < entry.ItemIds.Length)
                    {
                        entry.SelectedSlots[raw] = true;
                    }
                    else if (raw > 0)
                    {
                        for (int k = 0; k < entry.ItemIds.Length; k++)
                        {
                            if (entry.ItemIds[k] == raw && !entry.SelectedSlots[k])
                            {
                                entry.SelectedSlots[k] = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(assistPlayerName))
            {
                entry.AssistPlayerName = assistPlayerName;
            }
            if (assistPlayerId > 0 && assistPlayerId != playerId) entry.AssistPlayerId = assistPlayerId;
            entry.UpdatedRealTime = realNow;

            if (isClose)
            {
                entry.IsPending = false;
                entry.FinalizedRealTime = realNow;
            }
            MoveToBack(entry);
            _version++;
            return entry;
        }

        internal SelectionShowcaseEntry RecordVendorResult(long playerId, bool isBuy, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPending(SelectionShowcaseKind.ShopCards, playerId);
            if (entry == null || entry.SourceLabel != "贩卖机") return null;
            if (isBuy && entry.SelectedSlots != null && entry.SelectedSlots.Length > 0)
            {
                entry.SelectedSlots[0] = true;
            }
            entry.IsPending = false;
            entry.FinalizedRealTime = realNow;
            entry.UpdatedRealTime = realNow;
            _version++;
            return entry;
        }

        internal SelectionShowcaseEntry RecordPlantShopPrompt(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            IList<int> poolCardIds,
            int unitPrice,
            int candidateCount,
            double realNow)
        {
            if (playerId <= 0 || poolCardIds == null || poolCardIds.Count == 0) return null;
            int[] clean = CopyPositiveIds(poolCardIds);
            if (clean.Length == 0) return null;

            var existing = FindPendingShopByLabel(playerId, PlantShopPromptLabel);
            if (GoesOn(existing, round, realNow))
            {
                existing.PlayerName = NonEmpty(playerName, existing.PlayerName);
                existing.HeroName = NonEmpty(heroName, existing.HeroName);
                if (seatIndex > 0) existing.SeatIndex = seatIndex;
                existing.ItemIds = clean;
                existing.SelectedSlots = new bool[clean.Length];
                if (unitPrice >= 0) existing.UnitPrice = unitPrice;
                if (candidateCount > 0) existing.CandidateCount = candidateCount;
                existing.IsDismissed = false;
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.ShopCards,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = heroName ?? "",
                SeatIndex = seatIndex,
                SourceLabel = PlantShopPromptLabel,
                ItemIds = clean,
                SelectedSlots = new bool[clean.Length],
                UnitPrice = unitPrice,
                CandidateCount = Math.Max(0, candidateCount),
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordPlantShopPromptResult(long playerId, bool isBuy, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPendingShopByLabel(playerId, PlantShopPromptLabel);
            if (entry == null) return null;
            entry.IsPending = false;
            entry.FinalizedRealTime = realNow;
            entry.UpdatedRealTime = realNow;
            _version++;
            return entry;
        }

        internal SelectionShowcaseEntry RecordPlantCardSelection(long playerId, int chosenCardId, double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPendingShopByLabel(playerId, "植物商店");
            if (entry == null) return null;
            Finish(entry, chosenCardId, realNow);
            return entry;
        }

        internal SelectionShowcaseEntry RecordRelicOffer(
            int round,
            long playerId,
            string playerName,
            string heroName,
            int seatIndex,
            IList<int> offeredRelicIds,
            bool isReroll,
            double realNow)
        {
            if (playerId <= 0 || offeredRelicIds == null || offeredRelicIds.Count == 0) return null;
            int[] clean = CopyPositiveIds(offeredRelicIds);
            if (clean.Length == 0) return null;

            var existing = FindPending(SelectionShowcaseKind.RelicChoices, playerId);
            if (GoesOn(existing, round, realNow))
            {
                existing.PlayerName = NonEmpty(playerName, existing.PlayerName);
                existing.HeroName = NonEmpty(heroName, existing.HeroName);
                if (seatIndex > 0) existing.SeatIndex = seatIndex;
                if (isReroll || !ArraysEqual(existing.ItemIds, clean))
                {
                    existing.RerollCount++;
                }
                existing.ItemIds = clean;
                existing.SelectedSlots = new bool[clean.Length];
                existing.UpdatedRealTime = realNow;
                MoveToBack(existing);
                _version++;
                return existing;
            }

            return PushNew(new SelectionShowcaseEntry
            {
                SequenceId = _nextSeq++,
                Kind = SelectionShowcaseKind.RelicChoices,
                Round = round,
                PlayerId = playerId,
                PlayerName = NonEmpty(playerName, "P" + playerId),
                HeroName = heroName ?? "",
                SeatIndex = seatIndex,
                SourceLabel = "筹码三选一",
                ItemIds = clean,
                SelectedSlots = new bool[clean.Length],
                RerollCount = isReroll ? 1 : 0,
                UnitPrice = -1,
                IsPending = true,
                UpdatedRealTime = realNow,
            });
        }

        internal SelectionShowcaseEntry RecordRelicSelection(
            long playerId,
            int chosenRelicId,
            bool isReroll,
            double realNow)
        {
            if (playerId <= 0) return null;
            var entry = FindPending(SelectionShowcaseKind.RelicChoices, playerId);
            if (entry == null) return null;

            if (isReroll && chosenRelicId <= 0)
            {
                // Waiting for next PredictActionS2C 5211 with new rerolled candidates
                entry.UpdatedRealTime = realNow;
                _version++;
                return entry;
            }

            Finish(entry, chosenRelicId, realNow);
            return entry;
        }

        // 0: left without taking anything.
        private void Finish(SelectionShowcaseEntry entry, int chosenId, double realNow)
        {
            ComeOut(entry);
            if (chosenId > 0)
            {
                MarkSingleSelection(entry, chosenId, realNow);
                return;
            }
            entry.IsPending = false;
            entry.FinalizedRealTime = realNow;
            entry.UpdatedRealTime = realNow;
            _version++;
        }

        // Stays closed for as long as this player goes on choosing from it. What the same player had
        // before that must not come out from behind it either.
        internal void Dismiss(long sequenceId)
        {
            var closed = _entries.Find(e => e.SequenceId == sequenceId);
            if (closed == null) return;
            foreach (var e in _entries)
            {
                if (e.PlayerId != closed.PlayerId || e.SequenceId > sequenceId) continue;
                e.IsDismissed = true;
                e.ClosedUnseen = false;
            }
            _version++;
        }

        internal void DismissMany(IList<long> sequenceIds)
        {
            if (sequenceIds == null || sequenceIds.Count == 0) return;
            long maxSeq = 0;
            for (int k = 0; k < sequenceIds.Count; k++)
            {
                if (sequenceIds[k] > maxSeq) maxSeq = sequenceIds[k];
            }
            bool changed = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                // Dismiss all currently shown entries and any older buried entries so clicking "点我关闭"
                // never resurrects a ghost entry from an earlier round.
                if (_entries[i].SequenceId <= maxSeq && !_entries[i].IsDismissed)
                {
                    _entries[i].IsDismissed = true;
                    // Somebody else who is still choosing comes out as soon as there is something new.
                    _entries[i].ClosedUnseen = _entries[i].IsPending && !sequenceIds.Contains(_entries[i].SequenceId);
                    changed = true;
                }
            }
            if (changed) _version++;
        }

        internal List<SelectionShowcaseEntry> GetActiveEntries(
            long localPlayerId,
            bool isSpectator,
            double realNow,
            bool emmaEnabled,
            bool fannyEnabled,
            bool shopEnabled,
            bool chipEnabled,
            bool autoHide,
            double autoHideSeconds = DefaultAutoHideSeconds,
            bool selfVendorEnabled = false,
            bool selfBuildShopEnabled = false)
        {
            return GetActiveEntries(
                localPlayerId,
                isSpectator,
                realNow,
                emmaEnabled,
                fannyEnabled,
                shopEnabled,
                chipEnabled,
                _ => autoHide,
                _ => autoHideSeconds,
                selfVendorEnabled,
                selfBuildShopEnabled);
        }

        internal List<SelectionShowcaseEntry> GetActiveEntries(
            long localPlayerId,
            bool isSpectator,
            double realNow,
            bool emmaEnabled,
            bool fannyEnabled,
            bool shopEnabled,
            bool chipEnabled,
            Func<SelectionShowcaseKind, bool> autoHideForKind,
            Func<SelectionShowcaseKind, double> autoHideSecondsForKind,
            bool selfVendorEnabled = false,
            bool selfBuildShopEnabled = false)
        {
            var result = new List<SelectionShowcaseEntry>(4);
            var lead = GetActiveEntry(
                localPlayerId,
                isSpectator,
                realNow,
                emmaEnabled,
                fannyEnabled,
                shopEnabled,
                chipEnabled,
                autoHideForKind,
                autoHideSecondsForKind,
                selfVendorEnabled,
                selfBuildShopEnabled);
            if (lead == null) return result;

            bool autoHide = autoHideForKind != null ? autoHideForKind(lead.Kind) : true;
            double autoHideSeconds = autoHideSecondsForKind != null ? autoHideSecondsForKind(lead.Kind) : DefaultAutoHideSeconds;

            // Simultaneous multi-player selection grouping for RelicChoices (and team RewardCard)
            if (lead.Kind != SelectionShowcaseKind.RelicChoices && lead.Kind != SelectionShowcaseKind.RewardCard)
            {
                result.Add(lead);
                return result;
            }

            // First pass: collect active fresh-pending entries from the same wave
            var seenPlayers = new HashSet<long>();
            var candidates = new List<SelectionShowcaseEntry>(4);
            bool anyPending = false;
            double leadCreated = lead.CreatedRealTime > 0d ? lead.CreatedRealTime : lead.UpdatedRealTime;
            double earliestWaveCreated = leadCreated;
            double maxFinishTs = 0d;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e == null || e.IsDismissed || e.Kind != lead.Kind) continue;
                if (e.ItemIds == null || e.ItemIds.Length == 0) continue;
                if (!isSpectator && localPlayerId > 0 && e.PlayerId == localPlayerId) continue;
                if (seenPlayers.Contains(e.PlayerId)) continue;

                if (e.IsPending)
                {
                    if (realNow - e.UpdatedRealTime > PendingStaleTimeoutSeconds) continue;
                    bool samePendingWave = ReferenceEquals(e, lead)
                        || e.Round == lead.Round
                        || (Math.Abs(e.Round - lead.Round) <= 1 && Math.Abs(e.UpdatedRealTime - lead.UpdatedRealTime) <= 20d);
                    if (!samePendingWave) continue;

                    seenPlayers.Add(e.PlayerId);
                    candidates.Add(e);
                    anyPending = true;
                    double cts = e.CreatedRealTime > 0d ? e.CreatedRealTime : e.UpdatedRealTime;
                    if (cts < earliestWaveCreated) earliestWaveCreated = cts;
                }
            }

            // Second pass: include finalized siblings from the same simultaneous wave
            // (either still within autoHide window OR finalized during an overlapping sibling's creation window — never resurrect already-expired earlier turns!)
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e == null || e.IsDismissed || e.Kind != lead.Kind || e.IsPending) continue;
                if (e.ItemIds == null || e.ItemIds.Length == 0) continue;
                if (!isSpectator && localPlayerId > 0 && e.PlayerId == localPlayerId) continue;
                if (seenPlayers.Contains(e.PlayerId)) continue;

                double finishTs = e.FinalizedRealTime > 0d ? e.FinalizedRealTime : e.UpdatedRealTime;
                bool withinAutoHide = !autoHide || autoHideSeconds <= 0d || (realNow - finishTs <= autoHideSeconds);
                bool sameRoundBand = e.Round == lead.Round
                    || (Math.Abs(e.Round - lead.Round) <= 1 && Math.Abs(finishTs - lead.UpdatedRealTime) <= 25d);
                bool overlappedWave = sameRoundBand && finishTs >= earliestWaveCreated - 2.0d;

                bool sameWave = ReferenceEquals(e, lead)
                    || (withinAutoHide && sameRoundBand && Math.Abs(finishTs - lead.UpdatedRealTime) <= 25d)
                    || overlappedWave;
                if (!sameWave) continue;

                seenPlayers.Add(e.PlayerId);
                candidates.Add(e);
                if (finishTs > maxFinishTs) maxFinishTs = finishTs;
            }

            if (candidates.Count == 0)
            {
                result.Add(lead);
                return result;
            }

            if (!anyPending && autoHide && autoHideSeconds > 0d && realNow - maxFinishTs > autoHideSeconds)
            {
                return result;
            }

            // Stable seat order (1楼 -> 2楼 -> 3楼 -> 4楼) so rows NEVER jump or swap when one teammate picks before another
            candidates.Sort((a, b) =>
            {
                int sa = a.SeatIndex > 0 ? a.SeatIndex : 999;
                int sb = b.SeatIndex > 0 ? b.SeatIndex : 999;
                int cmp = sa.CompareTo(sb);
                if (cmp != 0) return cmp;
                return a.PlayerId.CompareTo(b.PlayerId);
            });

            return candidates;
        }

        internal const string PlantShopPromptLabel = "植物商店卡池";

        internal SelectionShowcaseEntry GetActiveEntry(
            long localPlayerId,
            bool isSpectator,
            double realNow,
            bool emmaEnabled,
            bool fannyEnabled,
            bool shopEnabled,
            bool chipEnabled,
            bool autoHide,
            double autoHideSeconds = DefaultAutoHideSeconds,
            bool selfVendorEnabled = false,
            bool selfBuildShopEnabled = false)
        {
            return GetActiveEntry(
                localPlayerId,
                isSpectator,
                realNow,
                emmaEnabled,
                fannyEnabled,
                shopEnabled,
                chipEnabled,
                _ => autoHide,
                _ => autoHideSeconds,
                selfVendorEnabled,
                selfBuildShopEnabled);
        }

        internal SelectionShowcaseEntry GetActiveEntry(
            long localPlayerId,
            bool isSpectator,
            double realNow,
            bool emmaEnabled,
            bool fannyEnabled,
            bool shopEnabled,
            bool chipEnabled,
            Func<SelectionShowcaseKind, bool> autoHideForKind,
            Func<SelectionShowcaseKind, double> autoHideSecondsForKind,
            bool selfVendorEnabled = false,
            bool selfBuildShopEnabled = false)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e == null || e.IsDismissed) continue;
                if (e.ItemIds == null || e.ItemIds.Length == 0) continue;

                bool isSelf = !isSpectator && localPlayerId > 0 && e.PlayerId == localPlayerId;
                if (isSelf)
                {
                    // Native game windows already show cards for self's own PVE/PVP shops, 5401 3-choose-1, skills, and relics.
                    // The two exceptions whose native UI hides cards while deciding whether to buy are:
                    //   1) Ghost Alley candy vending machine (贩卖机 / 5323 LandVendorWindow) — exact rolled card;
                    //   2) Forest Autumn plant building shop prompt (植物商店卡池 / 5399 LandBuildShopWindow) — purchasable pool.
                    bool allowSelfVendor = selfVendorEnabled && IsVendorShopEntry(e) && e.IsPending;
                    bool allowSelfBuild = selfBuildShopEnabled && IsPlantShopPromptEntry(e) && e.IsPending;
                    if (!allowSelfVendor && !allowSelfBuild) continue;
                    if (realNow - e.UpdatedRealTime > PendingStaleTimeoutSeconds) continue;
                    return e;
                }

                // Never pop the static 6-card plant shop pool over other players' screens;
                // teammates see the actual 3-choose-1 cards once 5401 ("植物商店") arrives.
                if (IsPlantShopPromptEntry(e)) continue;

                if (!IsCategoryEnabled(e.Kind, emmaEnabled, fannyEnabled, shopEnabled, chipEnabled)) continue;

                if (e.IsPending)
                {
                    // Guard against leaked pending entries if a player disconnected mid-choice
                    if (realNow - e.UpdatedRealTime > PendingStaleTimeoutSeconds) continue;
                    return e;
                }

                bool autoHide = autoHideForKind != null ? autoHideForKind(e.Kind) : true;
                double autoHideSeconds = autoHideSecondsForKind != null ? autoHideSecondsForKind(e.Kind) : DefaultAutoHideSeconds;
                if (autoHide && autoHideSeconds > 0d)
                {
                    double finishTs = e.FinalizedRealTime > 0d ? e.FinalizedRealTime : e.UpdatedRealTime;
                    if (realNow - finishTs > autoHideSeconds) continue;
                }
                return e;
            }
            return null;
        }

        internal static bool IsVendorShopEntry(SelectionShowcaseEntry entry)
        {
            return entry != null
                && entry.Kind == SelectionShowcaseKind.ShopCards
                && string.Equals(entry.SourceLabel, "贩卖机", StringComparison.Ordinal);
        }

        internal static bool IsPlantShopPromptEntry(SelectionShowcaseEntry entry)
        {
            return entry != null
                && entry.Kind == SelectionShowcaseKind.ShopCards
                && string.Equals(entry.SourceLabel, PlantShopPromptLabel, StringComparison.Ordinal);
        }

        private SelectionShowcaseEntry FindPendingShopByLabel(long playerId, string label)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.Kind == SelectionShowcaseKind.ShopCards
                    && e.PlayerId == playerId
                    && e.IsPending
                    && string.Equals(e.SourceLabel, label, StringComparison.Ordinal))
                {
                    return e;
                }
            }
            return null;
        }

        internal static bool IsCategoryEnabled(
            SelectionShowcaseKind kind,
            bool emmaEnabled,
            bool fannyEnabled,
            bool shopEnabled,
            bool chipEnabled)
        {
            switch (kind)
            {
                case SelectionShowcaseKind.EmmaSkillCard:
                case SelectionShowcaseKind.RewardCard:
                    return emmaEnabled;
                case SelectionShowcaseKind.FannyEvent:
                    return fannyEnabled;
                case SelectionShowcaseKind.ShopCards:
                    return shopEnabled;
                case SelectionShowcaseKind.RelicChoices:
                    return chipEnabled;
                default:
                    return false;
            }
        }

        private void MarkSingleSelection(SelectionShowcaseEntry entry, int chosenId, double realNow)
        {
            if (entry.SelectedSlots == null || entry.SelectedSlots.Length != entry.ItemIds.Length)
            {
                entry.SelectedSlots = new bool[entry.ItemIds.Length];
            }
            else
            {
                Array.Clear(entry.SelectedSlots, 0, entry.SelectedSlots.Length);
            }

            // Mark ONLY the first matching slot so duplicate offers (e.g. [30013, 30013]) cleanly distinguish chosen vs unchosen!
            bool matched = false;
            for (int i = 0; i < entry.ItemIds.Length; i++)
            {
                if (entry.ItemIds[i] == chosenId)
                {
                    entry.SelectedSlots[i] = true;
                    matched = true;
                    break;
                }
            }
            if (!matched && chosenId > 0)
            {
                // Server returned an item not in cached offer: append it cleanly as chosen
                var nextIds = new int[entry.ItemIds.Length + 1];
                var nextSel = new bool[entry.ItemIds.Length + 1];
                Array.Copy(entry.ItemIds, nextIds, entry.ItemIds.Length);
                nextIds[entry.ItemIds.Length] = chosenId;
                nextSel[entry.ItemIds.Length] = true;
                entry.ItemIds = nextIds;
                entry.SelectedSlots = nextSel;
            }

            entry.IsPending = false;
            entry.FinalizedRealTime = realNow;
            entry.UpdatedRealTime = realNow;
            MoveToBack(entry);
            _version++;
        }

        private SelectionShowcaseEntry FindPending(SelectionShowcaseKind kind, long playerId)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.Kind == kind && e.PlayerId == playerId && e.IsPending) return e;
            }
            return null;
        }

        private SelectionShowcaseEntry PushNew(SelectionShowcaseEntry entry)
        {
            if (entry.CreatedRealTime <= 0d) entry.CreatedRealTime = entry.UpdatedRealTime;
            _entries.Add(entry);
            while (_entries.Count > MaxHistory) _entries.RemoveAt(0);
            _version++;
            return entry;
        }

        private static void ComeOut(SelectionShowcaseEntry entry)
        {
            if (!entry.ClosedUnseen) return;
            entry.ClosedUnseen = false;
            entry.IsDismissed = false;
        }

        // Whether another offer belongs to the one from before. When nothing has been heard of that for so
        // long that it is not shown any more, its end has been missed.
        private static bool GoesOn(SelectionShowcaseEntry existing, int round, double realNow)
        {
            return existing != null && existing.Round == round && realNow - existing.UpdatedRealTime <= PendingStaleTimeoutSeconds;
        }

        // Nothing in the message says that a shop has been left. The game takes it from this as well.
        internal static bool LeavesShop(ICollection<int> buyCards) => buyCards == null || buyCards.Count == 0;

        private void MoveToBack(SelectionShowcaseEntry entry)
        {
            ComeOut(entry);
            int idx = _entries.IndexOf(entry);
            if (idx >= 0 && idx < _entries.Count - 1)
            {
                _entries.RemoveAt(idx);
                _entries.Add(entry);
            }
        }

        private static int[] CopyPositiveIds(IList<int> source)
        {
            var buf = new List<int>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i] > 0) buf.Add(source[i]);
            }
            return buf.ToArray();
        }

        private static bool[] BuildAlreadyMask(int count, IList<bool> alreadys)
        {
            var mask = new bool[count];
            if (alreadys == null) return mask;
            int n = Math.Min(count, alreadys.Count);
            for (int i = 0; i < n; i++) mask[i] = alreadys[i];
            return mask;
        }

        private static bool ArraysEqual(int[] a, int[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static string NonEmpty(string a, string fallback)
        {
            return !string.IsNullOrEmpty(a) ? a : (fallback ?? "");
        }
    }
}
