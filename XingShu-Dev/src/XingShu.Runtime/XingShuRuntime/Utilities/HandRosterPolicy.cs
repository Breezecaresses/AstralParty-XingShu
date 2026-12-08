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

        internal static int NormalizeEffectiveCost(int battleCost, int configCost)
        {
            return battleCost >= 0 ? battleCost : configCost;
        }

        internal static float EstimateVisualUnits(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float units = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                units += CharVisualWidth(text[i]);
            }
            return units;
        }

        private static float CharVisualWidth(char c)
        {
            if (c == '(' || c == ')' || c == ' ' || c == '.' || c == ':' || c == '-' || c == '·' || c == '/')
                return 0.38f;
            if (c == '×' || c == '+' || c == '…')
                return 0.78f;
            if (c < 0x80)
                return 0.60f;
            return 1.00f;
        }

        internal static float ComputeCountBadgeWidth(string label, int fontSize, float unit, float cardWidth)
        {
            if (string.IsNullOrEmpty(label)) return 0f;
            float safeUnit = unit > 0f ? unit : 1f;
            float safeFont = Math.Max(7, fontSize);
            // Include bold + stroke + horizontal padding so FairyGUI never wraps/clips "×2" or "+12".
            float needed = EstimateVisualUnits(label) * safeFont * 1.12f + 8f * safeUnit;
            float minW = (label.Length >= 3 ? 28f : 22f) * safeUnit;
            float desired = Math.Max(needed, minW);
            float maxW = Math.Max(minW, cardWidth * 0.72f);
            if (cardWidth > 0f) maxW = Math.Min(cardWidth, maxW);
            return Math.Min(desired, maxW);
        }

        internal static string FormatCompactCardName(
            string fullName,
            float availablePixels,
            int maxFontSize,
            int minFontSize,
            out int chosenFontSize)
        {
            int hi = Math.Max(7, maxFontSize);
            int lo = Math.Max(7, Math.Min(hi, minFontSize));
            chosenFontSize = hi;
            if (string.IsNullOrEmpty(fullName)) return string.Empty;
            string trimmed = fullName.Trim();
            if (trimmed.Length == 0 || availablePixels <= 1f) return trimmed;

            float totalUnits = EstimateVisualUnits(trimmed);
            if (totalUnits <= 0.01f) return trimmed;

            // Shrink font smoothly down to minFontSize so full names like "攻击(中)" / "防御(特大)" never truncate.
            float strokeBudget = 2f;
            float usable = Math.Max(4f, availablePixels - strokeBudget);
            for (int fs = hi; fs >= lo; fs--)
            {
                if (totalUnits * fs <= usable)
                {
                    chosenFontSize = fs;
                    return trimmed;
                }
            }

            chosenFontSize = lo;
            float ellipsisUnits = CharVisualWidth('…');
            float maxBodyUnits = Math.Max(1f, (usable / lo) - ellipsisUnits);
            float acc = 0f;
            int keep = 0;
            for (int i = 0; i < trimmed.Length; i++)
            {
                float cw = CharVisualWidth(trimmed[i]);
                if (acc + cw > maxBodyUnits) break;
                acc += cw;
                keep = i + 1;
            }
            if (keep <= 0) keep = 1;
            if (keep >= trimmed.Length) return trimmed;
            return trimmed.Substring(0, keep) + "…";
        }
    }
}
