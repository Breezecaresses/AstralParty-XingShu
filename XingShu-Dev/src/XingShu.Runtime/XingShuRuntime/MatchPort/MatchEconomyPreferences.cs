using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;

namespace XingShuRuntime.MatchPort
{
    /// <summary>
    /// Preferences, customizable chip quality colors, and rich-text formatters shared by
    /// the split Shop Purchases window (MatchShopPanel) and Chip Choices window (MatchChipPanel).
    /// </summary>
    internal static class MatchEconomyPreferences
    {
        // They are asked for in every frame.
        private static bool? _shopTrackerEnabled, _chipTrackerEnabled;

        internal static bool ShopTrackerEnabled
        {
            get => XingShuRuntime.Utilities.XingShuMobileUIHelper.IsMobile
                || (_shopTrackerEnabled ??= XingShuConfigService.GetBool(XingShuConfigKeys.ShopTrackerEnabled, XingShuConfigKeys.ShopTrackerEnabledDefault));
            set { _shopTrackerEnabled = value; XingShuConfigService.SetBool(XingShuConfigKeys.ShopTrackerEnabled, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipTrackerEnabled
        {
            get => XingShuRuntime.Utilities.XingShuMobileUIHelper.IsMobile
                || (_chipTrackerEnabled ??= XingShuConfigService.GetBool(XingShuConfigKeys.ChipTrackerEnabled, XingShuConfigKeys.ChipTrackerEnabledDefault));
            set { _chipTrackerEnabled = value; XingShuConfigService.SetBool(XingShuConfigKeys.ChipTrackerEnabled, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipColorByQuality
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipColorByQuality, XingShuConfigKeys.ChipColorByQualityDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipColorByQuality, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipBoldFont
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipBoldFont, XingShuConfigKeys.ChipBoldFontDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipBoldFont, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipShowQualityBadge
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowQualityBadge, XingShuConfigKeys.ChipShowQualityBadgeDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowQualityBadge, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipShowUnchosen
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowUnchosen, XingShuConfigKeys.ChipShowUnchosenDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowUnchosen, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipShowReroll
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowReroll, XingShuConfigKeys.ChipShowRerollDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowReroll, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipSortByQuality
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipSortByQuality, XingShuConfigKeys.ChipSortByQualityDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipSortByQuality, value); XingShuConfigService.Save(); }
        }

        internal static bool ChipShowKeyword
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowKeyword, XingShuConfigKeys.ChipShowKeywordDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowKeyword, value); XingShuConfigService.Save(); }
        }

        internal static bool ShopColorByCardType
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ShopColorByCardType, XingShuConfigKeys.ShopColorByCardTypeDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ShopColorByCardType, value); XingShuConfigService.Save(); }
        }

        internal static bool ShopShowCardCost
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowCardCost, XingShuConfigKeys.ShopShowCardCostDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowCardCost, value); XingShuConfigService.Save(); }
        }

        internal static bool ShopShowUnboughtShelf
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowUnboughtShelf, XingShuConfigKeys.ShopShowUnboughtShelfDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowUnboughtShelf, value); XingShuConfigService.Save(); }
        }

        internal static bool ShopAggregateCards
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ShopAggregateCards, XingShuConfigKeys.ShopAggregateCardsDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ShopAggregateCards, value); XingShuConfigService.Save(); }
        }

        internal static bool ShopHideEmptyVisits
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ShopHideEmptyVisits, XingShuConfigKeys.ShopHideEmptyVisitsDefault);
            set { XingShuConfigService.SetBool(XingShuConfigKeys.ShopHideEmptyVisits, value); XingShuConfigService.Save(); }
        }

        internal static int FontDelta
        {
            get
            {
                int v = XingShuConfigService.GetInt(XingShuConfigKeys.EconomyPanelFontDelta, XingShuConfigKeys.EconomyPanelFontDeltaDefault);
                if (v < XingShuConfigKeys.EconomyPanelFontDeltaMin) return XingShuConfigKeys.EconomyPanelFontDeltaMin;
                if (v > XingShuConfigKeys.EconomyPanelFontDeltaMax) return XingShuConfigKeys.EconomyPanelFontDeltaMax;
                return v;
            }
            set
            {
                int clamped = value;
                if (clamped < XingShuConfigKeys.EconomyPanelFontDeltaMin) clamped = XingShuConfigKeys.EconomyPanelFontDeltaMin;
                if (clamped > XingShuConfigKeys.EconomyPanelFontDeltaMax) clamped = XingShuConfigKeys.EconomyPanelFontDeltaMax;
                XingShuConfigService.SetInt(XingShuConfigKeys.EconomyPanelFontDelta, clamped);
                XingShuConfigService.Save();
            }
        }

        internal static string GetChipColorHex(int quality)
        {
            string key;
            string fallback;
            switch (quality)
            {
                case 1:
                    key = XingShuConfigKeys.ChipColorBlue;
                    fallback = XingShuConfigKeys.ChipColorBlueDefault;
                    break;
                case 2:
                    key = XingShuConfigKeys.ChipColorPurple;
                    fallback = XingShuConfigKeys.ChipColorPurpleDefault;
                    break;
                case 3:
                    key = XingShuConfigKeys.ChipColorOrange;
                    fallback = XingShuConfigKeys.ChipColorOrangeDefault;
                    break;
                default:
                    key = XingShuConfigKeys.ChipColorNone;
                    fallback = XingShuConfigKeys.ChipColorNoneDefault;
                    break;
            }
            string stored = XingShuConfigService.GetString(key, fallback);
            return TryNormalizeHex(stored, out string norm) ? norm : fallback;
        }

        internal static bool SetChipColorHex(int quality, string rawHex)
        {
            if (!TryNormalizeHex(rawHex, out string norm)) return false;
            string key;
            switch (quality)
            {
                case 1: key = XingShuConfigKeys.ChipColorBlue; break;
                case 2: key = XingShuConfigKeys.ChipColorPurple; break;
                case 3: key = XingShuConfigKeys.ChipColorOrange; break;
                default: key = XingShuConfigKeys.ChipColorNone; break;
            }
            XingShuConfigService.SetString(key, norm);
            XingShuConfigService.Save();
            return true;
        }

        internal static void ResetAllCustomizationDefaults()
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipColorByQuality, XingShuConfigKeys.ChipColorByQualityDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipBoldFont, XingShuConfigKeys.ChipBoldFontDefault);
            XingShuConfigService.SetString(XingShuConfigKeys.ChipColorNone, XingShuConfigKeys.ChipColorNoneDefault);
            XingShuConfigService.SetString(XingShuConfigKeys.ChipColorBlue, XingShuConfigKeys.ChipColorBlueDefault);
            XingShuConfigService.SetString(XingShuConfigKeys.ChipColorPurple, XingShuConfigKeys.ChipColorPurpleDefault);
            XingShuConfigService.SetString(XingShuConfigKeys.ChipColorOrange, XingShuConfigKeys.ChipColorOrangeDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowQualityBadge, XingShuConfigKeys.ChipShowQualityBadgeDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowUnchosen, XingShuConfigKeys.ChipShowUnchosenDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowReroll, XingShuConfigKeys.ChipShowRerollDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipSortByQuality, XingShuConfigKeys.ChipSortByQualityDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowKeyword, XingShuConfigKeys.ChipShowKeywordDefault);

            XingShuConfigService.SetBool(XingShuConfigKeys.ShopColorByCardType, XingShuConfigKeys.ShopColorByCardTypeDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowCardCost, XingShuConfigKeys.ShopShowCardCostDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowUnboughtShelf, XingShuConfigKeys.ShopShowUnboughtShelfDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopAggregateCards, XingShuConfigKeys.ShopAggregateCardsDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopHideEmptyVisits, XingShuConfigKeys.ShopHideEmptyVisitsDefault);

            XingShuConfigService.SetInt(XingShuConfigKeys.EconomyPanelFontDelta, XingShuConfigKeys.EconomyPanelFontDeltaDefault);
            XingShuConfigService.Save();
        }

        internal static bool TryNormalizeHex(string raw, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;
            for (int i = 0; i < 6; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            normalized = "#" + s.ToUpperInvariant();
            return true;
        }

        internal static bool TryParseColor(string raw, out Color color, out string normalized)
        {
            if (!TryNormalizeHex(raw, out normalized))
            {
                color = Color.white;
                return false;
            }
            int r = Convert.ToInt32(normalized.Substring(1, 2), 16);
            int g = Convert.ToInt32(normalized.Substring(3, 2), 16);
            int b = Convert.ToInt32(normalized.Substring(5, 2), 16);
            color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            return true;
        }

        internal static string FormatSeatFloor(int seatIndex)
        {
            switch (seatIndex)
            {
                case 1: return "【一楼】";
                case 2: return "【二楼】";
                case 3: return "【三楼】";
                case 4: return "【四楼】";
                default: return seatIndex > 0 ? $"【{seatIndex}楼】" : "";
            }
        }

        internal static string GetChipQualityBadge(int quality)
        {
            switch (quality)
            {
                case 3: return "[金]";
                case 2: return "[紫]";
                case 1: return "[蓝]";
                default: return "[普]";
            }
        }

        internal static bool UseLightPaper =>
            XingShuRuntime.UI.XingShuUICenter.IsComicActive && !XingShuRuntime.UI.XingShuComicSkin.IsDark;

        internal static string HeaderEmeraldHex => UseLightPaper ? "#047857" : "#6EE7B7";
        internal static string HeaderGoldHex => UseLightPaper ? "#B45309" : "#FDE047";
        internal static string PriceHex => UseLightPaper ? "#9A5B00" : "#FDE68A";
        internal static string LabelHex => UseLightPaper ? "#334155" : "#CBD5E1";
        internal static string MutedHex => UseLightPaper ? "#475569" : "#94A3B8";
        internal static string InfoHex => UseLightPaper ? "#0369A1" : "#7DD3FC";
        internal static string AssistHex => UseLightPaper ? "#1D4ED8" : "#93C5FD";

        internal static string AdaptHexForLightPaper(string hex)
        {
            if (!TryParseColor(hex, out Color c, out string norm)) return hex;
            float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            if (lum <= 0.48f) return norm;
            // Scale bright neon hues down cleanly so contrast stays >= 4.5:1 on white/cream comic cards.
            float factor = 0.44f / lum;
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * factor * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * factor * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * factor * 255f), 0, 255);
            return $"#{r:X2}{g:X2}{b:X2}";
        }

        internal static string FormatChipRichText(
            int relicId,
            Func<int, string> nameResolver,
            Func<int, int> qualityResolver,
            Func<int, string> keywordResolver,
            bool forDarkPreview = false)
        {
            return FormatChipRichText(relicId, "", "", nameResolver, qualityResolver, keywordResolver, forDarkPreview);
        }

        internal static string FormatChipRichText(
            int relicId,
            string prefix,
            string suffix,
            Func<int, string> nameResolver,
            Func<int, int> qualityResolver,
            Func<int, string> keywordResolver,
            bool forDarkPreview = false)
        {
            string name = nameResolver != null ? nameResolver(relicId) : ("筹码#" + relicId);
            int quality = qualityResolver != null ? qualityResolver(relicId) : 0;
            string badge = ChipShowQualityBadge ? GetChipQualityBadge(quality) : "";
            string kw = "";
            if (ChipShowKeyword && keywordResolver != null)
            {
                string label = keywordResolver(relicId);
                if (!string.IsNullOrEmpty(label)) kw = "(" + label + ")";
            }
            string full = (prefix ?? "") + badge + name + kw + (suffix ?? "");
            string styled = ChipBoldFont ? ("<b>" + full + "</b>") : full;
            if (!ChipColorByQuality) return styled;
            string hex = GetChipColorHex(quality);
            if (!forDarkPreview && UseLightPaper) hex = AdaptHexForLightPaper(hex);
            return $"<color={hex}>{styled}</color>";
        }

        internal static string FormatChipOfferLine(
            IList<int> offeredIds,
            int chosenRelicId,
            Func<int, string> nameResolver,
            Func<int, int> qualityResolver,
            Func<int, string> keywordResolver)
        {
            if (offeredIds == null || offeredIds.Count == 0) return "无";
            var parts = new string[offeredIds.Count];
            bool highlighted = false;
            for (int i = 0; i < offeredIds.Count; i++)
            {
                int id = offeredIds[i];
                bool isChosen = !highlighted && chosenRelicId > 0 && id == chosenRelicId;
                if (isChosen) highlighted = true;
                parts[i] = FormatChipRichText(
                    id,
                    isChosen ? "★" : "",
                    isChosen ? "(已选)" : "",
                    nameResolver,
                    qualityResolver,
                    keywordResolver);
            }
            return string.Join("、", parts);
        }

        internal static string FormatChipListRichText(
            IList<int> ids,
            bool sortByQuality,
            Func<int, string> nameResolver,
            Func<int, int> qualityResolver,
            Func<int, string> keywordResolver)
        {
            if (ids == null || ids.Count == 0) return "无";
            var ordered = sortByQuality ? SortRelicIdsByQuality(ids, qualityResolver) : new List<int>(ids);
            var parts = new string[ordered.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                parts[i] = FormatChipRichText(ordered[i], nameResolver, qualityResolver, keywordResolver);
            }
            return string.Join("、", parts);
        }

        internal static List<int> SortRelicIdsByQuality(IList<int> ids, Func<int, int> qualityResolver)
        {
            var list = new List<int>(ids != null ? ids.Count : 0);
            if (ids == null || ids.Count == 0) return list;
            // Stable descending tier sort: Orange(3) -> Purple(2) -> Blue(1) -> None(0)
            for (int tier = 3; tier >= 0; tier--)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    int q = qualityResolver != null ? qualityResolver(ids[i]) : 0;
                    if (q < 0 || q > 3) q = 0;
                    if (q == tier) list.Add(ids[i]);
                }
            }
            return list;
        }

        internal static string FormatChipQualityCounts(IList<int> ids, Func<int, int> qualityResolver)
        {
            if (ids == null || ids.Count == 0) return "";
            int cOrange = 0, cPurple = 0, cBlue = 0, cNone = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                int q = qualityResolver != null ? qualityResolver(ids[i]) : 0;
                switch (q)
                {
                    case 3: cOrange++; break;
                    case 2: cPurple++; break;
                    case 1: cBlue++; break;
                    default: cNone++; break;
                }
            }
            var parts = new List<string>(4);
            bool light = UseLightPaper;
            string ResolveChipHex(int q) { string h = GetChipColorHex(q); return light ? AdaptHexForLightPaper(h) : h; }
            if (cOrange > 0) parts.Add($"<color={ResolveChipHex(3)}>金{cOrange}</color>");
            if (cPurple > 0) parts.Add($"<color={ResolveChipHex(2)}>紫{cPurple}</color>");
            if (cBlue > 0) parts.Add($"<color={ResolveChipHex(1)}>蓝{cBlue}</color>");
            if (cNone > 0) parts.Add($"<color={ResolveChipHex(0)}>普{cNone}</color>");
            return string.Join(" ", parts.ToArray());
        }

        internal static string GetCardTypeColorHex(int cardType)
        {
            if (UseLightPaper)
            {
                switch (cardType)
                {
                    case 1: return "#BE123C"; // 攻 (Deep Rose Red)
                    case 2: return "#1D4ED8"; // 守 (Cobalt Blue)
                    case 3: return "#047857"; // 效 (Emerald Green)
                    case 4: return "#B45309"; // 反 (Deep Amber)
                    case 8: return "#7E22CE"; // 咒 (Royal Violet)
                    case 9: return "#C2410C"; // 建 (Burnt Ochre)
                    default: return "#1E293B";
                }
            }
            switch (cardType)
            {
                case 1: return "#FB7185"; // 攻 (Coral Red)
                case 2: return "#60A5FA"; // 守 (Sky Blue)
                case 3: return "#4ADE80"; // 效 (Mint Green)
                case 4: return "#FBBF24"; // 反 (Amber)
                case 8: return "#C084FC"; // 咒 (Violet)
                case 9: return "#FDBA74"; // 建 (Warm Sand)
                default: return "#E2E8F0";
            }
        }

        internal static string FormatCardRichText(
            int cardId,
            int count,
            bool dimmed,
            Func<int, string> nameResolver,
            Func<int, int> typeResolver,
            Func<int, int> costResolver)
        {
            string name = nameResolver != null ? nameResolver(cardId) : ("卡牌#" + cardId);
            string suffix = "";
            if (ShopShowCardCost && costResolver != null)
            {
                int cost = costResolver(cardId);
                if (cost >= 0) suffix += $"({cost})";
            }
            if (count > 1) suffix += "×" + count;

            string full = name + suffix;
            if (dimmed)
            {
                return $"<color={MutedHex}>{full}</color>";
            }
            if (!ShopColorByCardType) return full;
            int cardType = typeResolver != null ? typeResolver(cardId) : 0;
            return $"<color={GetCardTypeColorHex(cardType)}>{full}</color>";
        }

        internal static string FormatCardListRichText(
            IList<int> ids,
            bool aggregate,
            bool dimmed,
            Func<int, string> nameResolver,
            Func<int, int> typeResolver,
            Func<int, int> costResolver)
        {
            if (ids == null || ids.Count == 0) return "无";
            if (!aggregate)
            {
                var parts = new string[ids.Count];
                for (int i = 0; i < ids.Count; i++)
                {
                    parts[i] = FormatCardRichText(ids[i], 1, dimmed, nameResolver, typeResolver, costResolver);
                }
                return string.Join("、", parts);
            }

            var order = new List<int>(ids.Count);
            var counts = new Dictionary<int, int>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (counts.TryGetValue(id, out int c))
                {
                    counts[id] = c + 1;
                }
                else
                {
                    counts[id] = 1;
                    order.Add(id);
                }
            }
            var merged = new string[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                int id = order[i];
                merged[i] = FormatCardRichText(id, counts[id], dimmed, nameResolver, typeResolver, costResolver);
            }
            return string.Join("、", merged);
        }

        internal static string FormatShopShelfLine(
            IList<int> offeredIds,
            IList<int> boughtSlotIndices,
            IList<int> boughtCardIds,
            Func<int, string> nameResolver,
            Func<int, int> typeResolver,
            Func<int, int> costResolver)
        {
            if (offeredIds == null || offeredIds.Count == 0) return "无";

            bool useSlotIndices = boughtSlotIndices != null && boughtSlotIndices.Count > 0;
            Dictionary<int, int> fallbackCounts = null;
            if (!useSlotIndices && boughtCardIds != null && boughtCardIds.Count > 0)
            {
                fallbackCounts = new Dictionary<int, int>(boughtCardIds.Count);
                for (int i = 0; i < boughtCardIds.Count; i++)
                {
                    int cid = boughtCardIds[i];
                    fallbackCounts[cid] = fallbackCounts.TryGetValue(cid, out int c) ? c + 1 : 1;
                }
            }

            var parts = new List<string>(offeredIds.Count);
            for (int i = 0; i < offeredIds.Count; i++)
            {
                int id = offeredIds[i];
                if (id <= 0) continue;

                bool bought = false;
                if (useSlotIndices)
                {
                    bought = boughtSlotIndices.Contains(i);
                }
                else if (fallbackCounts != null && fallbackCounts.TryGetValue(id, out int rem) && rem > 0)
                {
                    bought = true;
                    fallbackCounts[id] = rem - 1;
                }

                if (bought)
                {
                    string name = nameResolver != null ? nameResolver(id) : ("卡牌#" + id);
                    string costStr = "";
                    if (ShopShowCardCost && costResolver != null)
                    {
                        int cost = costResolver(id);
                        if (cost >= 0) costStr = $"({cost})";
                    }
                    string full = "★" + name + costStr + "(已购)";
                    string styled = "<b>" + full + "</b>";
                    if (ShopColorByCardType)
                    {
                        int cardType = typeResolver != null ? typeResolver(id) : 0;
                        parts.Add($"<color={GetCardTypeColorHex(cardType)}>{styled}</color>");
                    }
                    else
                    {
                        parts.Add($"<color={HeaderEmeraldHex}>{styled}</color>");
                    }
                }
                else
                {
                    parts.Add(FormatCardRichText(id, 1, dimmed: true, nameResolver, typeResolver, costResolver));
                }
            }
            return parts.Count > 0 ? string.Join("、", parts.ToArray()) : "无";
        }
    }
}
