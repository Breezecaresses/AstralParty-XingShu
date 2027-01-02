using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Utilities;

// How the display in a fight is laid out. The numbers are stored.
internal enum FightHudStyle
{
    // Each part at the native thing it is about.
    Beside,
    // Everything on one board at the upper edge.
    Board,
    // Everything on one shelf above the hand cards.
    Shelf
}

// A card that somebody has played in this fight.
internal struct FightCard
{
    // 0 while it lies face down.
    internal int Id;
    internal string Name;
    // The names its picture can have, from the best one down.
    internal List<string> Pictures;
    // What it adds. Both 0 when nobody knows yet, unless it is known to be nothing.
    internal int Least, Most;
    internal bool Known;
    // It adds to the die of a dodge, not to the points.
    internal bool Dodge;

    internal string Sign => Least == 0 && Most == 0 && !Known ? "" : (Dodge ? FightWords.Dodge : "") + (Least < 0 ? "" : "+") + FightWords.Range(Least, Most);
}

// More for the attacker by one of the cards, on top of everything else.
internal enum FightBoost
{
    None,
    // It comes after the die, so it is not in the numbers yet.
    ToCome,
    Counted
}

// What the points of one side are made of.
internal sealed class FightPoints
{
    internal int Base;
    // More or less than usual.
    internal int Change;
    // Base and cards together, as far as the game tells.
    internal int Least, Most;
    // -1 while the die has not been thrown.
    internal int Rolled = -1;
    internal bool Dodging;
    internal FightBoost Boost;
    // By how much, in percent.
    internal int More = 50;
    // The cards add up to less of a range than the game shows.
    internal bool Closer;
    internal readonly List<FightCard> Cards = new List<FightCard>();

    internal bool Plain => Cards.Count == 0 && Rolled < 0;
    // Nothing can change it any more.
    internal bool Final => Rolled >= 0 && Least == Most && Boost != FightBoost.ToCome && !Dodging;
    internal string Total => FightWords.Range(Least + Math.Max(0, Rolled), Most + Math.Max(0, Rolled));
}

internal enum FightMark
{
    State,
    Chip,
    Skill,
    Counter
}

// One icon: a state, a chip, the skill, or whether somebody hits back.
internal sealed class FightState
{
    internal FightMark Mark;
    internal string Icon = "";
    internal int Quality;
    internal bool Lit = true, Forbidden;
    // Short: where there is no room for the name.
    internal string Name = "", Short = "", Count = "", Rounds = "";
    // For the details: its full name with its color, what it is, what it means now, and what the game says about it. That comes
    // with the markup of the game, and without it where nothing else tells what it means.
    internal string Title = "", Note = "", Meaning = "", Rules = "", Plain = "";
    internal int Ink = PanelInk.Lit;

    internal static FightState From(CombatBadgeItem item)
    {
        var state = new FightState
        {
            Mark = item.Kind == CombatBadgeKind.Relic ? FightMark.Chip : item.Kind == CombatBadgeKind.Skill ? FightMark.Skill : item.Kind == CombatBadgeKind.Counter ? FightMark.Counter : FightMark.State,
            Icon = item.IconKey ?? "",
            Quality = item.RelicQuality,
            Lit = item.IsLit,
            Forbidden = item.IsAntiCounter,
            // Whether something is ready can be seen by its ring.
            Short = (item.ShortLabel ?? "").TrimEnd('✓', '!'),
            Count = (item.CountText ?? "").Replace("✓", ""),
            Rounds = (item.RoundText ?? "").Replace("✓", ""),
            Title = item.Title ?? "",
            Note = item.Subtitle ?? "",
            Meaning = item.TacticalSummary ?? "",
            Rules = item.OfficialDesc ?? "",
            Ink = InkOf(item.Tone)
        };
        if (state.Mark == FightMark.Skill)
        {
            state.Short = FightWords.Skill;
            state.Rounds = "";
        }
        state.Name = state.Mark == FightMark.State ? NameOf(state) : state.Short;
        if (state.Meaning.Length == 0) state.Plain = FightWords.Bare(state.Rules);
        return state;
    }

    // As the game calls it, as far as that fits below an icon.
    private static string NameOf(FightState state)
    {
        const int Most = 5;
        string name = state.Title.EndsWith("计数", StringComparison.Ordinal) ? state.Title.Substring(0, state.Title.Length - 2) : state.Title;
        return name.Length > 0 && name.Length <= Most ? name : state.Short;
    }

    private static int InkOf(CombatTagTone tone)
    {
        switch (tone)
        {
            case CombatTagTone.Green: return PanelInk.Up;
            case CombatTagTone.Red: return 0xFF9AA5;
            case CombatTagTone.Blue: return 0x8CCBFF;
            case CombatTagTone.Purple: return 0xD6A6FF;
            case CombatTagTone.Cyan: return 0x8BEAF5;
            case CombatTagTone.Neutral: return PanelInk.Text;
            default: return PanelInk.Lit;
        }
    }
}

// How likely the defender is knocked out.
internal sealed class FightOdds
{
    // In percent, with one digit behind the point at most.
    internal double Percent;
    // Without the card that is just being dragged. Below 0 there is none.
    internal double Before = -1.0;
    // The die of the attacker has been thrown and is part of it.
    internal bool Rolled;
    // Whoever looks at it attacks: the more the better.
    internal bool Wished;
    // -1 for a paper in the color of the danger, otherwise the color the player has chosen.
    internal int Ink = -1;
    internal bool Rainbow;
}

// What the one who defends can do, or which cards the one who attacks should play.
internal sealed class FightAdvice
{
    // It is for the one who attacks. Then After is how likely the other one is knocked out with the cards that should be played,
    // and Least and Most are what the hit takes without them, or below 0 if nobody knows.
    internal bool Attacking;
    // The other one is a player, who can still play cards himself.
    internal bool Rival;
    // How likely he is knocked out as things are, and with all that can be paid for.
    internal int Knock, Best;
    // The buttons are there: defend or dodge.
    internal bool Choosing;
    // Cards can still be played.
    internal bool Picking;
    internal bool CanDodge, DodgeBetter, Poisoned;
    // In percent. After: with the cards that should be played.
    internal int Survive, After, Escape;
    // What defending costs, and a dodge that fails.
    internal long Least, Most, MissLeast, MissMost, Health;
    // Why the hit cannot take more than that, or nothing.
    internal string Held = "";
    // A hit that would be too much can be caught by the airbag, when he defends and when a dodge fails.
    internal bool Airbag, MissAirbag;
    // The next hit is his after a dodge.
    internal bool Strikes;
    // There are cards that would help, but not enough of what they cost.
    internal bool TooDear;
    internal bool HasCards;
    internal readonly List<FightCard> Play = new List<FightCard>();
}

// What the four features know about the fight that is on. Null for what is switched off or not known.
internal sealed class FightFacts
{
    internal FightPoints Attack, Defense;
    internal List<FightState> AttackerStates, DefenderStates;
    // One panel for each side instead of the icons, or the names below them.
    internal bool Detailed, Named = true;
    internal FightOdds Odds;
    internal FightAdvice Advice;
    // Where the match goes when the player falls in this fight.
    internal FightCourse Course;
    internal float PointsSize = 1f, StatesSize = 1f, OddsSize = 1f, AdviceSize = 1f, CourseSize = 1f;

    // Whoever looks at it defends himself and is told whether he gets through. Then he need not be told whether he is knocked out.
    internal bool Advised;
    internal FightOdds OddsShown => (Advice == null || Advice.Attacking) && !Advised ? Odds : null;
    // Where there is room for one of them only. While he drags a card, the odds say what that one does.
    internal FightAdvice AdviceBefore(FightOdds odds) => Advice != null && Advice.Attacking && odds != null && odds.Before >= 0.0 ? null : Advice;
}

internal static class FightWords
{
    internal const string Knock = "击飞", Survive = "存活", Escape = "躲开", Falls = "必倒", Advised = "建议", Skill = "技能", SkillMark = "技", Dodge = "闪避";
    internal const string Mine = "自己", Theirs = "对方", Attacker = "攻方", Defender = "守方";
    // How to see what did not fit: with a pointer, and with a finger.
    internal const string Rest = "指着看", Hold = "按住看";

    internal static string Range(long least, long most, string between = "-") => least == most ? least.ToString() : least + between + most;

    // Without the markup of the game: [color=..], <img ..>, and numbers that can change as {name=number}.
    // The texts of the chips have pictures in the places of these words.
    private static readonly string[] Pictures = { "jkva0b0", "治愈", "jkva0b1", "标记", "jkva0b2", "星光", "jy4hks8r", "充能" };

    internal static string Bare(string text)
    {
        var bare = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == 'n')
            {
                bare.Append('\n');
                i++;
                continue;
            }
            int end = c == '[' ? text.IndexOf(']', i) : c == '<' ? text.IndexOf('>', i) : c == '{' ? text.IndexOf('}', i) : -1;
            if (end < 0)
            {
                bare.Append(c);
                continue;
            }
            int number = c == '{' ? text.IndexOf('=', i, end - i) : -1;
            if (number > 0) bare.Append(text, number + 1, end - number - 1);
            for (int k = 0; c == '<' && k < Pictures.Length; k += 2)
                if (text.IndexOf(Pictures[k], i, end - i, StringComparison.Ordinal) > 0) bare.Append(Pictures[k + 1]);
            i = end;
        }
        return bare.ToString().Trim();
    }

    internal static string Costs(long least, long most) => "掉 " + Range(least, most, "~") + " 血";

    // What a hit takes that does not knock out.
    internal static string Hitting(FightAdvice a) => a.Most <= 0 ? "对方不会受伤" : "打掉 " + Range(a.Least, a.Most, "~") + " 血";

    // What is lost by defending.
    internal static string Defending(FightAdvice a) =>
        a.Poisoned ? "扛住也会毒发" : a.Survive <= 0 ? "至少掉 " + a.Least + " 血" : a.Airbag ? "气囊可挡" : Costs(a.Least, a.Most);

    // What is lost, or won, by a dodge.
    internal static string Dodging(FightAdvice a) =>
        a.Escape >= 100 && a.Strikes ? "成功后有反击" : a.Escape >= 100 ? "不掉血" :
        a.MissLeast > 0 && a.MissLeast >= a.Health ? "失手会倒" : a.MissMost > 0 && a.MissMost >= a.Health ? "失手可能倒" : a.MissAirbag ? "失手有气囊" : "失手" + Costs(a.MissLeast, a.MissMost);
}
