using System;

namespace XingShuRuntime.Utilities;

/// <summary>The mutators of a match that have something to say while the player decides, in the order of the settings.</summary>
internal enum MutatorAid { Fee, Steal, Seasick, Wind, Copy, Vote, Boss }

internal enum SlipSign { None, Coin, Heart, Oddity, Clock, Card, Skull }

// Paper: only says so. Warn: it costs something. Good: it gives something. Danger: it knocks the player down.
internal enum SlipTone { Paper, Warn, Good, Danger }

/// <summary>One thing to say. In full it is a short sentence, in brief only what stands on the plates of the game: a picture and a number.</summary>
internal struct MutatorSaying : IEquatable<MutatorSaying>
{
    internal MutatorAid Aid;
    // Full: a sentence, with the number at its end. Brief: what has to be true first, like 9+, and what follows the number: it may not
    // happen, or it may be more.
    internal string Words, When, Number, Tail;
    internal SlipSign Sign;
    internal SlipTone Tone;

    public bool Equals(MutatorSaying other) => Aid == other.Aid && Words == other.Words && When == other.When && Number == other.Number &&
        Tail == other.Tail && Sign == other.Sign && Tone == other.Tone;

    public override bool Equals(object other) => other is MutatorSaying saying && Equals(saying);

    public override int GetHashCode() => ((int)Aid * 31 + (Words?.GetHashCode() ?? 0)) * 31 + (Number?.GetHashCode() ?? 0);
}

/// <summary>What is left of a hit on the player outside of a fight, after what their states do to it.</summary>
internal struct MutatorHurt
{
    internal int Health;
    // Taken off every hit and added to it, and the part of both that is gone after the first one.
    internal int Less, More, LessOnce, MoreOnce;
    internal bool Immune, NoTraps, CapOne;

    // What the rules for a hit in a fight do not tell.
    internal void Observe(int buff)
    {
        switch (buff)
        {
            case 20001: Immune = true; break; // 格挡: only a challenge ends it
            case 1030101: NoTraps = true; break; // 铁壁
            case 4000301: LessOnce += 2; break; // 好运
            case 1071102: // 护盾 of 鼠鼠
            case 6020102: LessOnce += 3; break; // 餐点护盾
            case 3002001: LessOnce += 10; break; // 人人平等
            case 1071101: LessOnce += 99; break; // 护盾 of 鼠鼠, against monsters
            case 3200501: // The next hit, without a name
            case 4000401: MoreOnce += 2; break; // 霉运
        }
    }

    internal int Of(int damage, bool first)
    {
        if (Immune || damage <= 0) return 0;
        long left = (long)damage - Less + More;
        if (!first) left += LessOnce - MoreOnce;
        return (int)Math.Max(0, Math.Min(left, CapOne ? 1 : int.MaxValue));
    }

    // Of that many in a row.
    internal long All(int hits, int damage) => hits <= 0 ? 0 : Of(damage, true) + (hits - 1L) * Of(damage, false);

    internal bool Kills(long damage) => Health > 0 && damage >= Health;
}

/// <summary>
/// When the mutators have something to say, and what. Only what the text of the game says is stated as a fact. Where it leaves something
/// open, like which hand counts for the copy, the saying is careful too.
/// </summary>
internal static class MutatorAidPolicy
{
    internal const int Count = 7;
    // Of the game, in the order of MutatorAid.
    private static readonly int[] Terms = { 60253, 60158, 60014, 60006, 60155, 60203, 60015 };
    // The trap that seasick players leave behind.
    internal const int Oddity = 2005;
    internal const int ShieldParty = 1021, SweetParty = 1022;

    internal static int Term(MutatorAid aid) => Terms[(int)aid];

    // fee: how many coins leaving costs. cheapest: of the cards that are left, or 0 while that is not known.
    internal static bool Fee(int fee, int gold, int cheapest, bool bought, out MutatorSaying say)
    {
        int lost = Math.Min(Math.Abs(fee), gold);
        say = new MutatorSaying
        {
            Aid = MutatorAid.Fee, Words = "不买牌离开", Number = "-" + lost, Sign = SlipSign.Coin, Tone = SlipTone.Warn
        };
        // Whoever cannot buy anything has no choice.
        return lost > 0 && !bought && cheapest <= gold;
    }

    // Of all ways to one tile, the fewest and the most teammates that one of them passes.
    internal static bool Steal(int fewest, int most, int each, in MutatorHurt body, out MutatorSaying say)
    {
        int damage = body.Of(each, true);
        if (most > 0 && body.Kills(body.All(most, each)))
        {
            // Only the first of them is certain to count.
            say = Fatal(MutatorAid.Steal, "路过队友", fewest > 0 && body.Kills(damage));
            return true;
        }
        bool sure = fewest > 0, many = sure && most > 1;
        say = new MutatorSaying
        {
            Aid = MutatorAid.Steal, Words = many ? fewest == most ? "路过 " + most + " 名队友，至少" : "路过队友，至少" : sure ? "路过队友" : "可能路过队友",
            Number = "-" + damage, Sign = SlipSign.Heart, Tone = SlipTone.Warn
        };
        if (many) say.Tail = "起";
        else if (!sure) say.Tail = "?";
        return most > 0 && damage > 0;
    }

    // Somebody has been seasick there. It hurts whoever stops on it, and is gone afterwards.
    // passed: the most teammates on the way there, who may have hurt them before.
    internal static bool OddityAt(int each, int passed, int stolen, in MutatorHurt body, out MutatorSaying say)
    {
        int damage = body.NoTraps ? 0 : body.Of(each, passed <= 0);
        if (damage > 0 && body.Kills(damage + body.All(passed, stolen)))
        {
            say = Fatal(MutatorAid.Seasick, "停在谜之物体上", body.Kills(damage));
            return true;
        }
        say = new MutatorSaying
        {
            Aid = MutatorAid.Seasick, Words = "停在谜之物体上", Number = "-" + damage, Sign = SlipSign.Heart, Tone = SlipTone.Warn
        };
        return damage > 0;
    }

    private static MutatorSaying Fatal(MutatorAid aid, string how, bool sure) => new MutatorSaying
    {
        Aid = aid, Words = how + (sure ? "，会被击倒" : "，可能被击倒"), Tail = sure ? null : "?", Sign = SlipSign.Skull, Tone = SlipTone.Danger
    };

    // The player has moved too far. This does not hurt them: it leaves something behind.
    internal static bool Seasick(int steps, int limit, out MutatorSaying say)
    {
        say = new MutatorSaying
        {
            Aid = MutatorAid.Seasick, Words = "这次 " + steps + " 点，回合结束时在脚下留下谜之物体", When = (limit + 1) + "+", Sign = SlipSign.Oddity
        };
        return steps > limit;
    }

    internal static bool Wind(int steps, int limit, int change, bool skill, out MutatorSaying say)
    {
        say = new MutatorSaying
        {
            Aid = MutatorAid.Wind, Words = "这次 " + steps + " 点，主动技能冷却", When = (limit + 1) + "+",
            Number = "-" + Math.Abs(change), Sign = SlipSign.Clock, Tone = SlipTone.Good
        };
        return skill && steps > limit;
    }

    // The party that would win now. Both sides alike count for the sweet one, like the window of the game does.
    internal static bool Vote(int shield, int sweet, int each, out bool left, out MutatorSaying say, out MutatorSaying boss)
    {
        left = shield > sweet;
        int votes = Math.Max(shield, sweet);
        say = new MutatorSaying
        {
            Aid = MutatorAid.Vote, Words = left ? "剑盾党领先，每人" : shield == sweet ? "平票算甜点党赢，每人" : "甜点党领先，每人",
            Number = "+" + votes * each, Sign = SlipSign.Coin, Tone = SlipTone.Good
        };
        boss = new MutatorSaying { Aid = MutatorAid.Vote, Words = "当选的首领攻击、防御和移速也会增加" };
        return votes > 0 && each > 0;
    }

    // rounds: until the skill of the boss, or below zero while nobody knows.
    internal static string Boss(int rounds, int heal, bool brief) =>
        rounds < 0 || rounds > 1 || heal <= 0 ? null
        : brief ? (rounds == 0 ? "" : "下轮 ") + "全体怪物 +" + heal + " 血"
        : (rounds == 0 ? "放技能后，所有怪物回 " : "下轮能放技能，之后所有怪物回 ") + heal + " 血";
}

/// <summary>
/// The copy mutator, for one player. Both of its halves work once in a round, and nothing in the game shows whether they have: so it
/// follows the effect cards that are played.
/// </summary>
internal sealed class CopyRound
{
    private bool _seen, _copied, _dropped, _maybeCopied, _maybeDropped;

    internal void Forget() => _seen = _copied = _dropped = _maybeCopied = _maybeDropped = false;

    // From here on, everything about this round is known.
    internal void Begin()
    {
        Forget();
        _seen = true;
    }

    // An effect card has been played with so many in the hand, itself included. The game does not say whether a card that was played with
    // too many in the hand uses up the copy of the round.
    internal void Play(int hand, int under, int over)
    {
        if (hand > 0 && hand < under) _copied = true;
        else _maybeCopied = true;
        if (hand > over + 1) _dropped = true;
        else if (hand > over) _maybeDropped = true;
    }

    // hand: with the card that is about to be played. The game does not say whether that one still counts, so one hand on each side is open.
    internal bool Say(int hand, int under, int over, out MutatorSaying say)
    {
        say = new MutatorSaying { Aid = MutatorAid.Copy, Sign = SlipSign.Card };
        string once = _seen ? "" : "（每轮一次）";
        if (hand > 0 && hand <= under && !_copied)
        {
            bool sure = hand < under && _seen && !_maybeCopied;
            say.Words = (sure ? "这轮第一张效果牌，用后多得一张" : "手牌较少，用效果牌后可能多得一张") + once;
            say.Number = "+1";
            say.Tone = SlipTone.Good;
            if (!sure) say.Tail = "?";
            return true;
        }
        if (hand > over && !_dropped)
        {
            bool sure = hand > over + 1 && _seen && !_maybeDropped;
            say.Words = (sure ? "手牌超过 " + over + " 张，用效果牌后随机丢一张" : "手牌较多，用效果牌后可能随机丢一张") + once;
            say.Number = "-1";
            say.Tone = SlipTone.Warn;
            if (!sure) say.Tail = "?";
            return true;
        }
        return false;
    }
}
