using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    internal struct HandRosterCardItem
    {
        public int OriginalIndex;
        public int CardId;
        public int PurifyNum;
        public bool IsTemp;
        public int BattleCost;
    }

    internal struct HandRosterCardGroup
    {
        public int RepresentativeIndex;
        public int CardId;
        public int PurifyNum;
        public bool IsTemp;
        public int BattleCost;
        public int Count;
    }

    internal struct HandRosterSyncView
    {
        public int LiveCount;
        public int SnapshotCount;
        public int UnknownTailCount;
        public int MissingFromLocalCount;
        public bool IsOutdated;
        public bool IsWarning;
        public string BadgeText;
    }

    /// <summary>
    /// Pure, deterministic presentation policies for inline avatar hand strips:
    /// same-card grouping with count badges, live local card-count reconciliation,
    /// double-row card partitioning, and entry auto-collapse duration rules.
    /// </summary>
    internal static class HandRosterPolicy
    {
        internal const int AutoExpandCollapseSeconds = 30;
        internal const float HoverResumeGraceSeconds = 1.0f;

        internal static List<HandRosterCardGroup> GroupCards(IReadOnlyList<HandRosterCardItem> cards, bool mergeSame)
        {
            var result = new List<HandRosterCardGroup>();
            if (cards == null || cards.Count == 0) return result;

            for (int i = 0; i < cards.Count; i++)
            {
                HandRosterCardItem item = cards[i];
                if (item.CardId <= 0) continue;

                if (mergeSame)
                {
                    int existing = -1;
                    for (int j = 0; j < result.Count; j++)
                    {
                        HandRosterCardGroup g = result[j];
                        if (g.CardId == item.CardId
                            && g.PurifyNum == item.PurifyNum
                            && g.IsTemp == item.IsTemp
                            && g.BattleCost == item.BattleCost)
                        {
                            existing = j;
                            break;
                        }
                    }
                    if (existing >= 0)
                    {
                        HandRosterCardGroup g = result[existing];
                        g.Count++;
                        result[existing] = g;
                        continue;
                    }
                }

                result.Add(new HandRosterCardGroup
                {
                    RepresentativeIndex = item.OriginalIndex,
                    CardId = item.CardId,
                    PurifyNum = item.PurifyNum,
                    IsTemp = item.IsTemp,
                    BattleCost = item.BattleCost,
                    Count = 1,
                });
            }

            return result;
        }

        internal static int CardsPerRow(int totalTiles, bool doubleRow)
        {
            if (totalTiles <= 0) return 1;
            if (!doubleRow || totalTiles <= 1) return totalTiles;
            return (totalTiles + 1) / 2;
        }

        internal static int EntryCollapseSeconds(int configuredAutoCollapseSeconds)
        {
            return configuredAutoCollapseSeconds > 0 ? AutoExpandCollapseSeconds : 0;
        }

        internal static HandRosterSyncView EvaluateSync(
            int knownCardCount,
            int fallbackTotalCount,
            int? liveLocalCount,
            bool isLatest,
            bool isFetching,
            bool isSelf)
        {
            int safeKnown = Math.Max(0, knownCardCount);
            int effectiveLive = liveLocalCount.HasValue && liveLocalCount.Value >= 0
                ? liveLocalCount.Value
                : Math.Max(safeKnown, fallbackTotalCount);

            var view = new HandRosterSyncView
            {
                LiveCount = effectiveLive,
                SnapshotCount = safeKnown,
                BadgeText = string.Empty,
            };

            if (isSelf)
            {
                return view;
            }

            int delta = effectiveLive - safeKnown;
            if (!isLatest && safeKnown == 0)
            {
                view.UnknownTailCount = effectiveLive;
                view.IsOutdated = true;
                view.IsWarning = effectiveLive > 0;
                view.BadgeText = isFetching ? "同步中…" : (effectiveLive > 0 ? "待同步" : string.Empty);
                return view;
            }

            view.UnknownTailCount = delta > 0 ? delta : 0;
            view.MissingFromLocalCount = delta < 0 ? -delta : 0;
            bool hasDelta = delta != 0;
            view.IsOutdated = !isLatest || isFetching || hasDelta;
            view.IsWarning = hasDelta;

            string deltaTag = delta > 0 ? " +" + delta : (delta < 0 ? " " + delta : string.Empty);
            if (isFetching)
            {
                view.BadgeText = hasDelta ? "同步中" + deltaTag : "同步中…";
            }
            else if (delta > 0)
            {
                view.BadgeText = "待同步 +" + delta;
            }
            else if (delta < 0)
            {
                view.BadgeText = "已出牌 " + delta;
            }
            else if (!isLatest)
            {
                view.BadgeText = "待更新";
            }

            return view;
        }
    }
}
