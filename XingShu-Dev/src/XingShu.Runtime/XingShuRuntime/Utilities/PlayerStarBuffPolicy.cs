using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
internal enum StarBuffCategory
{
    Move = 0,
    Hero = 1,
    Combat = 2,
    Debuff = 3,
    Event = 4,
    Other = 5,
}

internal static class PlayerStarBuffPolicy
{
    private static readonly string[] MoveKeywords =
    {
        "疾行", "移速", "移动", "加速", "减速", "缓行", "迟缓", "迅捷",
        "冲刺", "风行", "禁足", "定身", "步伐", "步数",
    };

    private static readonly string[] DebuffKeywords =
    {
        "中毒", "诅咒", "灼烧", "流血", "眩晕", "冰冻", "沉默", "易伤",
        "虚弱", "破甲", "封禁", "失明", "麻痹", "混乱", "禁锢",
    };

    private static readonly string[] CombatKeywords =
    {
        "攻击", "防御", "护盾", "暴击", "伤害", "闪避", "反击", "狂暴",
        "增伤", "减伤", "无敌", "免疫", "连击", "强化", "吸血", "护甲",
    };

    private static readonly string[] EventKeywords =
    {
        "筹码", "星币", "金币", "抽牌", "商店", "幸运", "治愈", "治疗",
        "回复", "恢复", "再生", "折扣", "任务",
    };

    internal static StarBuffCategory ClassifyBuff(
        int buffId,
        int buffTypeValue,
        bool hasPoisonOrCurseTag,
        bool isPropertyBuff,
        string name,
        string desc)
    {
        string text = (name ?? "") + "\n" + (desc ?? "");
        if (Harms(buffId))
        {
            return StarBuffCategory.Debuff;
        }
        if (ContainsAny(text, MoveKeywords))
        {
            return StarBuffCategory.Move;
        }
        if (hasPoisonOrCurseTag || buffId != CursedSwordCounter && ContainsAny(text, DebuffKeywords))
        {
            return StarBuffCategory.Debuff;
        }
        if (isPropertyBuff || buffTypeValue == 2 || buffTypeValue == 3 || buffTypeValue != 5 && ComesFromHero(buffId))
        {
            return StarBuffCategory.Hero;
        }
        if (buffTypeValue == 4 || ContainsAny(text, CombatKeywords))
        {
            return StarBuffCategory.Combat;
        }
        if (buffTypeValue == 5 || ContainsAny(text, EventKeywords))
        {
            return StarBuffCategory.Event;
        }
        return StarBuffCategory.Other;
    }

    // Counts what the sword has struck down. It is named after a curse, but is none.
    private const int CursedSwordCounter = 5003701;

    // Their texts say what they do, but not in words that are only used for something bad.
    private static bool Harms(int buffId)
    {
        switch (buffId)
        {
            case 1140101: // 宿命回响
            case 1280101: // 护甲击碎
            case 1280201:
            case 2001901: // 过期便当
            case 3000601: // 致命病毒
            case 3001801: // 口袋漏了
            case 4000401: // 霉运
            case 6015202: // 关注2
            case 6015203: // 红牌惩罚
                return true;
            default:
                return false;
        }
    }

    // A state of a hero has the number of the hero in front. Those of cards, chips, events and maps lie between.
    private static bool ComesFromHero(int buffId) =>
        buffId >= 1000000 && buffId < 2000000 || buffId >= 3010000 && buffId < 3100000 || buffId >= 10000000;

    internal static string GetCategoryLabel(StarBuffCategory category)
    {
        switch (category)
        {
            case StarBuffCategory.Move: return "疾行/移速";
            case StarBuffCategory.Hero: return "角色专属";
            case StarBuffCategory.Combat: return "攻防战斗";
            case StarBuffCategory.Debuff: return "减益/毒咒";
            case StarBuffCategory.Event: return "事件/回复";
            default: return "其他Buff";
        }
    }

    internal static bool ShouldShowBuff(
        int buffId,
        StarBuffCategory category,
        bool catMove,
        bool catHero,
        bool catCombat,
        bool catDebuff,
        bool catEvent,
        bool catOther,
        HashSet<int> disabledIds,
        HashSet<int> enabledIds)
    {
        if (disabledIds != null && disabledIds.Contains(buffId))
        {
            return false;
        }
        if (enabledIds != null && enabledIds.Contains(buffId))
        {
            return true;
        }
        switch (category)
        {
            case StarBuffCategory.Move: return catMove;
            case StarBuffCategory.Hero: return catHero;
            case StarBuffCategory.Combat: return catCombat;
            case StarBuffCategory.Debuff: return catDebuff;
            case StarBuffCategory.Event: return catEvent;
            default: return catOther;
        }
    }

    // For every text, which one was the first to say the same.
    internal static int[] FirstAlike(IList<string> texts)
    {
        var seen = new Dictionary<string, int>();
        var first = new int[texts.Count];
        for (int i = 0; i < first.Length; i++)
        {
            string text = texts[i] ?? "";
            if (!seen.TryGetValue(text, out first[i])) seen[text] = first[i] = i;
        }
        return first;
    }

    internal static HashSet<int> ParseIdSet(string raw)
    {
        var result = new HashSet<int>();
        if (string.IsNullOrEmpty(raw))
        {
            return result;
        }
        string[] parts = raw.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (int.TryParse(parts[i].Trim(), out int id) && id > 0)
            {
                result.Add(id);
            }
        }
        return result;
    }

    internal static string SerializeIdSet(HashSet<int> ids)
    {
        if (ids == null)
        {
            return "";
        }
        var sorted = new List<int>();
        foreach (int id in ids)
        {
            if (id > 0 && !sorted.Contains(id))
            {
                sorted.Add(id);
            }
        }
        sorted.Sort();
        if (sorted.Count == 0)
        {
            return "";
        }
        var parts = new string[sorted.Count];
        for (int i = 0; i < sorted.Count; i++)
        {
            parts[i] = sorted[i].ToString();
        }
        return string.Join(",", parts);
    }

    private static bool ContainsAny(string text, string[] keywords)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        for (int i = 0; i < keywords.Length; i++)
        {
            if (text.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }
}
}
