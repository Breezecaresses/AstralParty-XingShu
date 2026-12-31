using System;
using System.Text;

namespace XingShuRuntime.Utilities
{
internal static class PlayerCombatStatusPolicy
{
    /// <summary>
    /// How many steps are added to the die, or taken off. What the server says already contains
    /// every state, but not what the stars of a hero add in co-op.
    /// </summary>
    internal static int ResolveExtraMoveSpeed(
        int extraAddMove,
        int extraMinusMove,
        bool hasServerAddMoveUpdate,
        int additionAttrsMoveSum,
        int appendMovePoint1,
        int appendMovePoint2,
        int pveStarUpgradeMove = 0)
    {
        int stars = Math.Max(0, pveStarUpgradeMove);
        if (hasServerAddMoveUpdate || extraAddMove != 0 || extraMinusMove != 0)
        {
            return extraAddMove - extraMinusMove + stars;
        }
        // Nothing yet since the match began, or since coming back to it: then what the hero was sent with.
        return additionAttrsMoveSum + appendMovePoint1 + appendMovePoint2 + stars;
    }

    internal static string FormatAtkDefTokens(int baseAtk, int curAtk, int baseDef, int curDef)
    {
        string atkCol = curAtk > baseAtk ? "#82D8FF" : (curAtk < baseAtk ? "#FF8DA1" : "#FF9E7D");
        string defCol = curDef > baseDef ? "#82D8FF" : (curDef < baseDef ? "#FF8DA1" : "#9EC8FF");
        return "攻[color=" + atkCol + "]" + curAtk + "[/color] 防[color=" + defCol + "]" + curDef + "[/color]";
    }

    internal static bool TryParsePveStarMoveBonus(string desc, int currentStar, out int requiredStar, out int moveDelta)
    {
        requiredStar = 0;
        moveDelta = 0;
        if (string.IsNullOrEmpty(desc) || currentStar <= 0) return false;

        string clean = StripMarkup(desc);
        if (string.IsNullOrEmpty(clean) || clean.Contains("下次移动")) return false;

        int reachIdx = clean.IndexOf("达到", StringComparison.Ordinal);
        if (reachIdx < 0) return false;
        int starNumStart = reachIdx + 2;
        while (starNumStart < clean.Length && clean[starNumStart] == ' ') starNumStart++;
        int starNumEnd = starNumStart;
        while (starNumEnd < clean.Length && clean[starNumEnd] >= '0' && clean[starNumEnd] <= '9') starNumEnd++;
        if (starNumEnd <= starNumStart) return false;

        int parsedStar;
        if (!int.TryParse(clean.Substring(starNumStart, starNumEnd - starNumStart), out parsedStar) || parsedStar <= 0)
        {
            return false;
        }
        int postNum = starNumEnd;
        while (postNum < clean.Length && clean[postNum] == ' ') postNum++;
        if (postNum >= clean.Length || clean[postNum] != '星')
        {
            return false;
        }

        requiredStar = parsedStar;
        if (currentStar < requiredStar)
        {
            return false;
        }

        int parsedMove;
        bool perStack;
        if (TryParseKeywordPlusInt(clean, "移动速度+", out parsedMove, out perStack)
            || TryParseKeywordPlusInt(clean, "移动点数+", out parsedMove, out perStack)
            || TryParseKeywordPlusInt(clean, "移速+", out parsedMove, out perStack)
            || TryParseKeywordPlusInt(clean, "移动力+", out parsedMove, out perStack))
        {
            moveDelta = ClampSpeedDelta(parsedMove);
            return moveDelta > 0;
        }
        return false;
    }

    internal static string FormatMoveSpeedToken(int extraMove)
    {
        return FormatMoveSpeedToken(extraMove, 0);
    }

    internal static string FormatMoveSpeedToken(int permanentNetMove, int tempAddMove)
    {
        int temp = Math.Max(0, tempAddMove);
        if (permanentNetMove == 0 && temp == 0)
        {
            return "";
        }
        if (temp == 0)
        {
            if (permanentNetMove > 0)
            {
                return "[color=#7CFF9B]移速+" + permanentNetMove + "[/color]";
            }
            return "[color=#FF8DA1]移速" + permanentNetMove + "[/color]";
        }

        var sb = new StringBuilder(48);
        sb.Append("移速");
        if (permanentNetMove > 0)
        {
            sb.Append("[color=#7CFF9B]+").Append(permanentNetMove).Append("[/color]");
        }
        else if (permanentNetMove < 0)
        {
            sb.Append("[color=#FF8DA1]").Append(permanentNetMove).Append("[/color]");
        }
        // Match the light-blue buffed ATK/DEF accent (#82D8FF) for temporary move speed bonuses.
        sb.Append("[color=#82D8FF]+").Append(temp).Append("[/color]");
        return sb.ToString();
    }

    private static int ClampSpeedDelta(int value)
    {
        if (value <= 0) return 0;
        return value > 30 ? 30 : value;
    }

    private static bool TryParseKeywordPlusInt(string text, string keyword, out int value, out bool isPerStack)
    {
        value = 0;
        isPerStack = false;
        int start = 0;
        while (start < text.Length)
        {
            int idx = text.IndexOf(keyword, start, StringComparison.Ordinal);
            if (idx < 0) return false;
            int numStart = idx + keyword.Length;
            while (numStart < text.Length && text[numStart] == ' ') numStart++;
            int numEnd = numStart;
            while (numEnd < text.Length && text[numEnd] >= '0' && text[numEnd] <= '9') numEnd++;
            if (numEnd > numStart && int.TryParse(text.Substring(numStart, numEnd - numStart), out int parsed) && parsed > 0)
            {
                int lookbackStart = Math.Max(0, idx - 24);
                string prefix = text.Substring(lookbackStart, idx - lookbackStart);
                isPerStack = prefix.Contains("每层");
                value = parsed;
                return true;
            }
            start = idx + keyword.Length;
        }
        return false;
    }

    internal static int ProjectRoundCooldown(int recordedCd, int recordedRound, int currentRound)
    {
        if (recordedCd < 0) return -1;
        int elapsedRounds = currentRound > recordedRound ? (currentRound - recordedRound) : 0;
        int projected = recordedCd - elapsedRounds;
        return projected > 0 ? projected : 0;
    }

    internal static bool ShouldAcceptHeroInfoCd(bool isPve, int incomingCd, bool hasExistingTracked, int existingProjectedCd)
    {
        if (incomingCd < 0) return false;
        // Outside of PVE the server answers 0 whatever the skill is doing.
        return isPve || incomingCd > 0 || hasExistingTracked && existingProjectedCd <= 0;
    }

    internal static int ResolveHeroActiveSkillCd(
        bool isSelfOrWatchedSelf,
        int propertyActiveCd,
        bool hasTrackedCd,
        int trackedCd,
        bool isPve,
        int cachedHeroInfoCd)
    {
        if (isSelfOrWatchedSelf)
        {
            if (propertyActiveCd >= 0) return propertyActiveCd;
            if (hasTrackedCd && trackedCd >= 0) return trackedCd;
            return cachedHeroInfoCd > 0 ? cachedHeroInfoCd : 0;
        }
        if (hasTrackedCd && trackedCd >= 0) return trackedCd;
        if (isPve && cachedHeroInfoCd >= 0) return cachedHeroInfoCd;
        return cachedHeroInfoCd > 0 ? cachedHeroInfoCd : 0;
    }

    internal static string StripMarkup(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        if (raw.IndexOf('[') < 0) return raw;
        var sb = new StringBuilder(raw.Length);
        bool inTag = false;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '[')
            {
                inTag = true;
                continue;
            }
            if (c == ']' && inTag)
            {
                inTag = false;
                continue;
            }
            if (!inTag)
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }
}
}
