using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// The pieces of the display in a fight. Dark strips and tiles say what there is, slips of paper how likely something is and
// what to do. Everything for the attacker grows to the left and everything for the defender to the right.
// Independent of Unity.
internal static class FightHudDraw
{
    // Half the height of the strip with the points, the side of a card in it, and half the height of the sum.
    internal const float Half = 20f, CardSide = 56f, SumHalf = 26f;
    // Gap: to the next one. Over: to the row above, where there may be names between them.
    internal const float IconSize = 46f, IconGap = 9f, IconOver = 10f, NamedOver = 21f;
    internal const int IconsInRow = 4, IconRows = 2;
    internal const float AdviceHigh = 42f, OddsHigh = 34f, DetailsWide = 286f;
    internal const int MostDetails = 6, MostInChallenge = 6;
    private const int AttackLit = 0xF5222F, DefenseLit = 0x12DDF2, AttackDots = 0xC4131F, DefenseDots = 0x0BB4C8, DodgeInk = 0x6D4BC9, CounterFace = 0xF6F2FB;
    // Smaller than this nobody can read a word, in pixels of the screen.
    private const float LeastWord = 11f, LeastName = 10f, NameSize = 13.6f;

    internal enum Ground
    {
        // It lies on something that is dark already.
        None,
        Well,
        Strip
    }

    // ── What the points are made of ──

    // Its inner end is at 0, and its middle too. always: also the sum, and the number itself when there is nothing to add.
    // save: how much shorter it should be, so the cards move closer together. Returns how long it is.
    internal static float Points(FightInk ink, FightPoints points, bool attacker, bool always, Ground ground, float save = 0f)
    {
        bool dry = ink.Dry;
        ink.Dry = true;
        // On a strip it stands like the cards do: right below is the plate of the game.
        float mid = ground == Ground.Strip ? Half - 1f - SumHalf : 0f, wide = Strip(ink, points, attacker, always, mid, save);
        ink.Dry = dry;
        if (dry) return wide;
        float left = attacker ? -wide : 0f;
        if (ground == Ground.Strip) ink.Plate(left, -Half, wide, 2f * Half, Half);
        else if (ground == Ground.Well) ink.Rect(left, -Half, wide, 2f * Half, Half, PanelInk.DialFace);
        return Strip(ink, points, attacker, always, mid, save);
    }

    // mid: the middle of the sum.
    private static float Strip(FightInk ink, FightPoints points, bool attacker, bool always, float mid, float save)
    {
        float side = attacker ? -1f : 1f, x = 15f;
        if (!points.Dodging && (always || points.Rolled >= 0 || points.Closer || points.Boost != FightBoost.None)) x = Sum(ink, points, attacker, mid) + 13f;
        if (points.Rolled >= 0)
        {
            Die(ink, side * (x + 15.5f), 0f, 31f, points.Rolled);
            x += 43f;
        }
        if (points.Cards.Count > 0) x = Cards(ink, points, attacker, x, save) + 12f;
        float icon = attacker ? 30f : 27f;
        if (points.Dodging)
        {
            float word = ink.Wide(FightWords.Dodge, false, 21f);
            ink.Say(FightWords.Dodge, false, 21f, PanelInk.Text, side * (x + word * .5f), 0f, 0);
            return x + word + 15f;
        }
        if (points.Plain && always)
        {
            ink.Weapon(attacker, side * (x + 16f), 0f, icon);
            return x + 40f;
        }
        string own = points.Base.ToString();
        float wide = ink.Wide(own, true, 34f);
        ink.Say(own, true, 34f, points.Change == 0 ? PanelInk.Text : points.Change > 0 ? PanelInk.Up : PanelInk.Down, side * (x + wide * .5f), 0f, 0);
        ink.Weapon(attacker, side * (x + wide + 20f), 0f, icon);
        return x + wide + 47f;
    }

    // Returns where it ends.
    private static float Sum(FightInk ink, FightPoints points, bool attacker, float mid)
    {
        string total = points.Total;
        float size = total.Length < 3 ? 41f : total.Length < 5 ? 35f : 29f;
        float wide = Math.Max(50f, ink.Wide(total, true, size) + 24f), middle = (attacker ? -.5f : .5f) * wide, left = middle - wide * .5f;
        int tone = attacker ? AttackLit : DefenseLit;
        float top = mid - SumHalf;
        ink.Rect(left, top, wide, 2f * SumHalf, 12f, FightInk.Edge, 4.8f);
        ink.Rect(left, top, wide, 2f * SumHalf, 12f, points.Final ? PanelInk.Edge : tone, 2.4f);
        ink.Rect(left, top, wide, 2f * SumHalf, 12f, points.Final ? tone : PanelInk.Face);
        if (points.Final) ink.Dots(left + 5f, left + wide - 5f, top, mid + SumHalf - 1.5f, 0f, 3, attacker ? AttackDots : DefenseDots);
        bool inked = points.Final && attacker;
        ink.Say(total, true, size, points.Final && !attacker ? PanelInk.Ink : PanelInk.Text, middle, mid, 0, inked ? 2.6f : 0f, PanelInk.Ink);
        if (points.Boost != FightBoost.None)
        {
            string more = (points.Boost == FightBoost.Counted ? "含+" : "再+") + points.More + "%";
            float slip = ink.Wide(more, false, 17f) + 16f;
            ink.Paper(middle - slip * .5f - 3f, top - 9f, 23f, 6f, 2.4f, 66f, 2, slip, FightPaper.Yellow);
            ink.Say(more, false, 17f, PanelInk.Ink, middle, top - 9f, 0);
        }
        return wide;
    }

    // He plays no more cards. In the words of the game, on a slip that hangs at a lower edge.
    internal static void Ready(FightInk ink, float x, float mid)
    {
        const string Word = "READY";
        float wide = ink.Wide(Word, true, 19f) + 18f;
        ink.Paper(x - wide * .5f - 3f, mid, 22f, 6f, 2.6f, wide, 2, wide, FightPaper.Green);
        ink.Say(Word, true, 19f, PanelInk.Ink, x, mid, 0);
    }

    internal static void Die(FightInk ink, float x, float mid, float size, int value)
    {
        float left = x - size * .5f, top = mid - size * .5f, away = size * .27f, dot = size * .11f;
        ink.Rect(left, top, size, size, size * .22f, PanelInk.Ink, size * .095f);
        ink.Rect(left, top, size, size, size * .22f, PanelInk.Edge);
        if (value < 1 || value > 6)
        {
            ink.Say(value.ToString(), true, size * .8f, PanelInk.Ink, x, mid, 0);
            return;
        }
        if (value % 2 == 1) ink.Disc(x, mid, dot, PanelInk.Ink);
        for (int turn = -1; turn <= 1; turn += 2)
        {
            if (value > 1) ink.Disc(x + turn * away, mid + turn * away, dot, PanelInk.Ink);
            if (value > 3) ink.Disc(x + turn * away, mid - turn * away, dot, PanelInk.Ink);
            if (value == 6) ink.Disc(x + turn * away, mid, dot, PanelInk.Ink);
        }
    }

    // The first one that was played is the outermost. Many of them lie over each other, the last one on top.
    // Returns where they end.
    private static float Cards(FightInk ink, FightPoints points, bool attacker, float x, float save)
    {
        List<FightCard> cards = points.Cards;
        int count = cards.Count, home = ink.At;
        float side = attacker ? -1f : 1f, step = count < 4 ? CardSide + 10f : PanelGrid.Clamp(204f / (count - 1), 24f, 44f);
        if (save > 0f && count > 1) step = Math.Max(24f, step - save / (count - 1));
        float far = x + CardSide + (count - 1) * step, top = Half - 1f - CardSide;
        bool apart = step > CardSide, named = apart && ink.Pixels(NameSize) >= LeastName;
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && !apart) ink.On(ink.At + 1);
            float left = side * (far - CardSide * .5f - i * step) - CardSide * .5f;
            CardTile(ink, cards[i], left, top, CardSide, 3f, 6.3f);
            // Of those that lie under another one only the outer part can be seen.
            ink.Zone(attacker || apart || i == count - 1 ? left : left + CardSide - step, top, apart || i == count - 1 ? CardSide : step, CardSide, points, i);
            if (named && cards[i].Id > 0) ink.Say(cards[i].Name, false, NameSize, PanelInk.Text, left + CardSide * .5f, Half - 8f, 0, 2.4f, PanelInk.Ink);
        }
        ink.On(ink.At + 1);
        for (int i = 0; i < count; i++)
        {
            string sign = cards[i].Sign;
            if (sign.Length == 0) continue;
            bool digits = !cards[i].Dodge;
            float size = !digits ? 14.5f : step > 40f ? 22f : 18f, wide = ink.Wide(sign, digits, size) + (step > 40f ? 11f : 8f);
            // At the corner that can be seen.
            float middle = side * (far - CardSide * .5f - i * step), right = attacker && !apart ? middle - CardSide * .5f - 5f + wide : middle + CardSide * .5f + 5f;
            ink.Rect(right - wide, top - 8f, wide, 22f, 6f, PanelInk.Black, 2f);
            ink.Rect(right - wide, top - 8f, wide, 22f, 6f, !digits ? DodgeInk : attacker ? PanelInk.Attack : PanelInk.Defense);
            ink.Say(sign, digits, size, PanelInk.Text, right - wide * .5f, top + 3f, 0);
        }
        ink.On(home);
        return far;
    }

    private static void CardTile(FightInk ink, FightCard card, float x, float y, float size, float rim, float corner)
    {
        ink.Tile(x, y, size, rim, corner);
        bool picture = card.Id > 0 && card.Pictures != null && card.Pictures.Count > 0;
        if (picture) ink.Picture(FightArt.Card, x, y, size, corner, null, card.Pictures);
        Letter(ink, card.Id > 0 && !string.IsNullOrEmpty(card.Name) ? card.Name : "?", picture, PanelInk.Soft, x + size * .5f, y + size * .44f, size);
    }

    // ── States, chips and skills ──

    // x, y: its upper left corner.
    internal static void State(FightInk ink, FightState state, float x, float y, float size)
    {
        float half = size * .5f, cx = x + half, cy = y + half;
        string count = state.Count;
        switch (state.Mark)
        {
            case FightMark.Chip:
                ink.Disc(cx, cy, half + 2.4f, PanelInk.Ink);
                ink.Disc(cx, cy, half, state.Lit ? PanelInk.Quality(state.Quality) : PanelInk.Mark);
                ink.Disc(cx, cy, half - 3.6f, PanelInk.Ink);
                ink.Disc(cx, cy, half - 5.2f, PanelInk.Face);
                if (state.Icon.Length > 0) ink.Picture(FightArt.Named, x + size * .13f, y + size * .13f, size * .74f, 0f, state.Icon, null, !state.Lit);
                Letter(ink, state, cx, cy, size);
                break;
            case FightMark.Skill:
                ink.Disc(cx, cy, half + 2.4f, PanelInk.Ink);
                ink.Disc(cx, cy, half, state.Lit ? PanelInk.DialReady : PanelInk.DialDim);
                ink.Disc(cx, cy, half - 3.6f, PanelInk.Ink);
                ink.Disc(cx, cy, half - 5f, PanelInk.DialFace);
                bool number = Digits(count);
                ink.Say(number ? count : FightWords.SkillMark, number, size * .46f, state.Lit ? PanelInk.Text : PanelInk.Soft, cx, cy, 0);
                count = "";
                break;
            case FightMark.Counter:
                ink.Tile(x, y, size, 2.6f, size * .16f, CounterFace);
                ink.Dots(x + 2f, x + size - 2f, y, y + size, 0f, 4, 0xCFC8DF);
                ink.Picture(FightArt.Counter, x + size * .1f, y + size * .1f, size * .8f, 0f, null, null, state.Forbidden);
                if (!state.Forbidden) break;
                int home = ink.On(ink.At + 1);
                ink.Stroke(x + size * .2f, y + size * .2f, x + size * .8f, y + size * .8f, 8f, PanelInk.Ink);
                // Good news for whoever would have been hit is not red.
                ink.Stroke(x + size * .2f, y + size * .2f, x + size * .8f, y + size * .8f, 4.4f, state.Ink == PanelInk.Up ? PanelInk.Up : PanelInk.Attack);
                ink.On(home);
                break;
            default:
                ink.Tile(x, y, size, 2.6f, size * .16f);
                if (state.Icon.Length > 0) ink.Picture(FightArt.Named, x, y, size, size * .16f, state.Icon, null, !state.Lit);
                Letter(ink, state, cx, cy, size);
                break;
        }
        if (count.Length > 0) ink.Say(count, Digits(count), size * (count.Length < 3 ? .42f : .32f), PanelInk.Text, x + size + 2.5f, y + size - 6f, 1, 2.6f);
        if (state.Rounds.Length > 0) ink.Say(state.Rounds, Digits(state.Rounds), size * .34f, PanelInk.Lit, x + size + 2.5f, y + 5f, 1, 2.4f);
    }

    private static void Letter(FightInk ink, FightState state, float x, float y, float size) =>
        Letter(ink, state.Name.Length > 0 ? state.Name : state.Title, state.Icon.Length > 0, state.Lit ? PanelInk.Text : PanelInk.Soft, x, y, size);

    // The game has no picture for some of them. Where it should have one, this is only there until it comes.
    private static void Letter(FightInk ink, string name, bool picture, int color, float x, float y, float size)
    {
        if (name.Length == 0) return;
        if (picture) ink.Instead(name.Substring(0, 1), size * .48f, color, x, y);
        else ink.Say(name.Substring(0, 1), false, size * .48f, color, x, y, 0);
    }

    // The number font of the game knows no other characters than these.
    private static bool Digits(string text)
    {
        for (int i = 0; i < text.Length; i++)
            if ((text[i] < '0' || text[i] > '9') && text[i] != '+' && text[i] != '-' && text[i] != '/') return false;
        return text.Length > 0;
    }

    private static void Caption(FightInk ink, FightState state, float middle, float mid)
    {
        string name = state.Name;
        float size = Caption(ink, name);
        // On a small screen there is only room for its short form. The hint tells the whole name.
        if (size <= 0f) size = Caption(ink, name = state.Short);
        if (size > 0f) ink.Say(name, false, size, PanelInk.Text, middle, mid, 0, 2.6f, PanelInk.Ink);
    }

    // The size it has to have to be as wide as an icon with its gap, or 0 when nobody could read that.
    private static float Caption(FightInk ink, string name)
    {
        if (name.Length == 0) return 0f;
        float size = Math.Min(Math.Max(15f, ink.Units(LeastWord)), (IconSize + IconGap + 1f) / name.Length);
        return ink.Pixels(size) < LeastName - 1f ? 0f : size;
    }

    private static void More(FightInk ink, int hidden, float x, float y, float size)
    {
        ink.Tile(x, y, size, 2.6f, size * .16f);
        ink.Say("+" + hidden, true, size * .46f, PanelInk.Soft, x + size * .5f, y + size * .5f, 0);
    }

    // Beginning at 0 and going to one side, with the middle of the first row there. More rows are above it, and what is left
    // over is a number.
    internal static void States(FightInk ink, List<FightState> states, bool leftwards, int inRow, int rows, bool named, float size = IconSize, float step = IconSize + IconGap)
    {
        int room = inRow * rows, shown = states.Count > room ? room - 1 : states.Count;
        for (int i = 0; i < shown || i == shown && shown < states.Count; i++)
        {
            float x = leftwards ? -size - i % inRow * step : i % inRow * step, y = -size * .5f - i / inRow * (size + (named ? NamedOver : IconOver));
            if (i < shown)
            {
                State(ink, states[i], x, y, size);
                if (named) Caption(ink, states[i], x + size * .5f, y + size + 12.5f);
            }
            else More(ink, states.Count - shown, x, y, size);
            ink.Zone(x - 3f, y - 3f, size + 6f, size + 6f, i < shown ? states[i] : (object)states, i);
        }
    }

    // One panel for a side: what each of them is and does. The same beginning as the icons, but it grows upwards, and no higher
    // than most. hint: how to see the rest.
    internal static void Details(FightInk ink, List<FightState> states, bool leftwards, float most, string hint)
    {
        const float Below = 28f, More = 28f;
        bool dry = ink.Dry;
        ink.Dry = true;
        float high = 0f;
        int shown = 0;
        while (shown < states.Count && shown < MostDetails)
        {
            float next = Detail(ink, states[shown], 0f, 0f);
            if (shown > 0 && high + next + (shown + 1 < states.Count ? More : 0f) > most) break;
            high += next;
            shown++;
        }
        ink.Dry = dry;
        bool rest = shown < states.Count;
        if (rest) high += More;
        float left = leftwards ? -DetailsWide : 0f, y = Below - high;
        ink.Plate(left, y, DetailsWide, high, 12f);
        for (int i = 0; i < shown; i++)
        {
            float next = Detail(ink, states[i], left, y);
            ink.Zone(left, y, DetailsWide, next, states[i]);
            y += next;
            if (i < shown - 1 || rest) ink.Rect(left + 12f, y - .8f, DetailsWide - 24f, 1.6f, 0f, 0x4A4460);
        }
        if (!rest) return;
        ink.Say("还有 " + (states.Count - shown) + " 个，" + hint, false, 15f, PanelInk.Soft, left + DetailsWide * .5f, y + More * .5f, 0);
        ink.Zone(left, y, DetailsWide, More, states, shown);
    }

    // Returns how high it is.
    private static float Detail(FightInk ink, FightState state, float left, float top)
    {
        const float TextX = 64f, Icon = 40f, Title = 18f, Small = 14f, Body = 15.5f;
        const int Lines = 4;
        float y = top + 33f, wide = ink.Say(state.Title, false, Title, state.Ink, left + TextX, top + 20f);
        // What does not fit beside the name goes without saying: the hint has it.
        if (TextX + wide + 8f + ink.Wide(state.Note, false, Small) <= DetailsWide - 12f) ink.Say(state.Note, false, Small, PanelInk.Soft, left + TextX + wide + 8f, top + 21f);
        string text = state.Meaning.Length > 0 ? state.Meaning : state.Plain;
        for (int from = 0, line = 0; from < text.Length && line < Lines; line++)
        {
            const float Most = DetailsWide - TextX - 12f;
            int to = Break(ink, text, from, Body, Most);
            string words = text.Substring(from, to - from).Trim();
            // The hint has all of it, and here one can see that there is more.
            if (line == Lines - 1 && text.Substring(to).Trim().Length > 0) words = text.Substring(from, Break(ink, text, from, Body, Most - Body) - from).Trim() + "…";
            ink.Say(words, false, Body, 0xE9E4F4, left + TextX, y + 9f);
            y += 19f;
            from = to;
        }
        y = Math.Max(y + 6f, top + 62f);
        State(ink, state, left + 12f, (top + y - Icon) * .5f, Icon);
        return y - top;
    }

    // Where the line that begins here has to end.
    private static int Break(FightInk ink, string text, int from, float size, float most)
    {
        float wide = 0f;
        for (int i = from; i < text.Length; i++)
        {
            if (text[i] == '\n') return i + 1;
            wide += ink.Wide(text[i].ToString(), false, size);
            // No line begins with one of these.
            if (wide > most && i > from) return i - 1 > from && "，。、：；！？）】”".IndexOf(text[i]) >= 0 ? i - 1 : i;
        }
        return text.Length;
    }

    // Before the fight begins: whose they are, and then the icons. Its inner end is at 0.
    internal static void Pair(FightInk ink, List<FightState> states, bool left, string whose, int most, bool named)
    {
        float side = left ? -1f : 1f, tag = ink.Wide(whose, false, 18f) + 22f, slant = left ? 8f : -8f;
        ink.Paper(left ? -tag - 4f : 4f, 0f, 30f, slant, 3f, 40f, 2, tag, FightPaper.White);
        ink.Say(whose, false, 18f, PanelInk.Ink, side * (4f + tag * .5f) + slant * .5f, 0f, 0);
        FightInk.Spot home = ink.Go(side * (tag + 18f), 0f);
        States(ink, states, left, most, 1, named);
        ink.Back(home);
    }

    // ── How likely he is knocked out, or gets through ──

    private static readonly int[] Rainbow = { 0xFF6B6B, 0xFFB03D, 0xFFE45C, 0x7CEB78, 0x5CD8FF, 0xB79BFF };

    // Good for one is bad for the other. Whoever only watches is told how things stand for the one it is about.
    private static FightPaper PaperOf(FightOdds odds) =>
        odds.Percent >= 70.0 ? (odds.Wished ? FightPaper.Green : FightPaper.Red) : odds.Percent >= 30.0 ? FightPaper.Yellow : FightPaper.White;
    internal static FightPaper Safety(double percent) => percent >= 70.0 ? FightPaper.Green : percent >= 30.0 ? FightPaper.Yellow : FightPaper.Red;

    internal static float Knock(FightInk ink, FightOdds odds) =>
        Odds(ink, FightWords.Knock, odds.Percent, odds.Before, odds.Ink < 0 && !(odds.Rainbow && odds.Percent >= 100.0) ? PaperOf(odds) : FightPaper.Dark, odds.Ink, odds.Rainbow && odds.Percent >= 100.0);

    // From 0 to the width it returns, and its middle is at 0.
    internal static float Odds(FightInk ink, string word, double percent, double before, FightPaper paper, int own = -1, bool rainbow = false)
    {
        bool dry = ink.Dry;
        ink.Dry = true;
        float wide = OddsText(ink, word, percent, before, paper, own, rainbow);
        ink.Dry = dry;
        ink.Paper(0f, 0f, OddsHigh, 8f, 3f, 66f, 3, wide, paper);
        if (!dry) OddsText(ink, word, percent, before, paper, own, rainbow);
        return wide + 8f;
    }

    private static float OddsText(FightInk ink, string word, double percent, double before, FightPaper paper, int own, bool rainbow)
    {
        int color = FightInk.TextOn(paper), number = own >= 0 ? own : color;
        float x = 18f;
        x += ink.Say(word, false, 19f, color, x, 0f) + 6f;
        if (before >= 0.0)
        {
            int past = Tenths(before);
            // Below one percent a whole number would seem to be more than what comes after it.
            x += ink.Say(past < 10 && past > 0 ? "0." + past : Whole(before).ToString(), true, 24f, paper == FightPaper.Red ? 0xFFC9D0 : paper == FightPaper.Yellow ? 0x7A5A10 : paper == FightPaper.Dark ? PanelInk.Soft : 0x7F7893, x, 0f) + 5f;
            ink.Arrow(x, 0f, 10f, 12f, color);
            x += 15f;
        }
        int tenths = Tenths(percent);
        string digits = (tenths / 10).ToString(), tail = (tenths % 10 > 0 ? "." + tenths % 10 : "") + "%";
        if (rainbow)
        {
            for (int i = 0; i < digits.Length; i++) x += ink.Say(digits[i].ToString(), true, 34f, Rainbow[i % Rainbow.Length], x, 0f);
            x += 1.5f;
            for (int i = 0; i < tail.Length; i++) x += ink.Say(tail[i].ToString(), false, 18f, Rainbow[(digits.Length + i) % Rainbow.Length], x, 3.5f);
            return x + 9f;
        }
        x += ink.Say(digits, true, 34f, number, x, 0f) + 1.5f;
        return x + ink.Say(tail, false, 18f, number, x, 3.5f) + 9f;
    }

    // Only what is certain is said to be. A half goes up, also if the way here has taken a trifle off it.
    internal static int Whole(double percent) => percent >= 99.99 ? 100 : percent <= .01 ? 0 : Math.Max(1, Math.Min(99, (int)Math.Floor(percent + .5001)));
    internal static int Tenths(double percent) => percent >= 99.99 ? 1000 : percent <= .01 ? 0 : Math.Max(1, Math.Min(999, (int)Math.Floor(percent * 10.0 + .5001)));

    // ── Beside the two buttons ──

    // What happens when this button is chosen. Its end at the button is at 0. left: it lies to the left of it.
    // Returns how long it is.
    internal static float Choice(FightInk ink, FightAdvice advice, bool dodge, bool left)
    {
        const float Slant = 9f;
        bool falls = !dodge && advice.Survive <= 0, picked = dodge ? advice.DodgeBetter : !advice.DodgeBetter && advice.CanDodge;
        string word = dodge ? FightWords.Escape : falls ? FightWords.Falls : FightWords.Survive, detail = dodge ? FightWords.Dodging(advice) : FightWords.Defending(advice);
        string number = falls ? "" : (dodge ? advice.Escape : advice.Survive).ToString();
        FightPaper paper = falls ? FightPaper.Red : picked ? FightPaper.Green : dodge || advice.CanDodge ? FightPaper.White : Safety(advice.Survive);
        float first = ink.Wide(word, false, 21f), main = 30f + first, small = 26f + ink.Wide(detail, false, 19f), slant = left ? Slant : -Slant;
        if (!falls) main += 9f + ink.Wide(number, true, 42f) + ink.Wide("%", false, 22f);
        float whole = main + small, start = left ? -whole - slant * .5f : -slant * .5f, at = left ? start + small : start;
        if (left) ink.Paper(start, 0f, AdviceHigh, slant, 3.4f, 66f, 3, small, FightPaper.Dark, main, paper);
        else ink.Paper(start, 0f, AdviceHigh, slant, 3.4f, 66f, 3, main, paper, small, FightPaper.Dark);
        int color = FightInk.TextOn(paper);
        float x = at + slant * .5f + 15f;
        x += ink.Say(word, false, 21f, color, x, 1f);
        if (!falls)
        {
            x += 7f + ink.Say(number, true, 42f, color, x + 7f, 0f);
            ink.Say("%", false, 22f, color, x + 2f, 5f);
        }
        ink.Say(detail, false, 19f, PanelInk.Text, (left ? start : start + main) + slant * .5f + small * .5f, 1f, 0);
        if (picked)
        {
            float tag = ink.Wide(FightWords.Advised, false, 18f) + 20f, from = at + slant * .5f + (left ? 6f : 9f), mid = -AdviceHigh * .5f - 8f;
            ink.Paper(from, mid, 25f, slant * .7f, 2.6f, tag, 2, tag, FightPaper.Yellow);
            ink.Say(FightWords.Advised, false, 18f, PanelInk.Ink, from + tag * .5f + slant * .35f, mid, 0);
        }
        return whole;
    }

    // ── What to do, in one line ──

    // Two areas: what to do, and why.
    internal struct Line
    {
        internal FightPaper Paper;
        internal string Do;
        // The cards that should be played stand between these.
        internal List<FightCard> Cards;
        internal string After;
        internal string Why;
        // In percent. Below 0 they are not there.
        internal int From, To;
        internal string Rest;
    }

    // While cards can be played.
    internal static Line Plan(FightAdvice a)
    {
        if (a.Attacking) return Strike(a);
        var line = new Line { Paper = FightPaper.Green, From = -1, To = a.Survive, Why = FightWords.Survive };
        if (a.Play.Count > 0)
        {
            line.Do = "出";
            line.Cards = a.Play;
            // Of several the pictures have to be enough.
            line.After = a.Play.Count == 1 ? a.Play[0].Name : "";
            line.From = a.Survive;
            line.To = a.After;
        }
        else if (a.DodgeBetter)
        {
            line.Do = a.HasCards ? "留牌，等下闪避" : "等下闪避";
            line.Why = FightWords.Escape;
            line.To = a.Escape;
        }
        else if (a.Survive >= 100) line.Do = a.HasCards ? "不用出牌" : "挡得住";
        else if (a.Survive <= 0)
        {
            line.Do = a.Poisoned ? "扛住也会毒发" : "这次挡不住";
            line.Paper = FightPaper.Red;
        }
        else
        {
            line.Do = a.TooDear ? "费用不够出防御牌" : a.HasCards ? "出牌作用不大" : "没有防御牌可出";
            line.Paper = FightPaper.Mute;
        }
        return line;
    }

    private static Line Strike(FightAdvice a)
    {
        // Likely: from here on it is enough without cards. Clearly, Much: what cards must be able to add to be worth a word, and
        // to be called too dear instead of useless.
        const int Likely = 60, Clearly = 10, Much = 15;
        var line = new Line { Paper = FightPaper.Green, From = -1, To = a.Knock, Why = FightWords.Knock };
        if (a.Play.Count > 0)
        {
            line.Do = "出";
            line.Cards = a.Play;
            line.After = a.Play.Count == 1 ? a.Play[0].Name : "";
            line.From = a.Knock;
            line.To = a.After;
        }
        else if (a.Knock >= Likely && a.HasCards)
        {
            line.Do = a.Rival ? "先看对方出牌" : "不用出牌";
            if (a.Best >= a.Knock + Clearly) line.Rest = "出牌可到 " + a.Best + "%";
        }
        else if (a.Knock >= Likely && !a.Rival) line.Do = a.Knock >= 100 ? "打得倒" : "大概率打得倒";
        else
        {
            bool dear = a.HasCards && a.Best >= a.Knock + Much;
            line.Paper = FightPaper.Mute;
            line.Do = a.Best <= 0 ? "这次打不倒" : a.TooDear ? "费用不够出攻击牌" : dear ? "出牌代价较大" : a.HasCards ? "出牌作用不大" : "没有攻击牌可出";
            if (dear)
            {
                line.From = a.Knock;
                line.To = a.Best;
            }
            else if (a.Knock <= 0 && a.Most >= 0)
            {
                line.Why = FightWords.Hitting(a);
                line.To = -1;
                // Both do not fit beside the numbers, and this already says that he stays on his feet.
                if (a.Held.Length > 0) line.Do = a.Held;
            }
        }
        return line;
    }

    // Both buttons in one sentence. How likely the better one works is on the board already.
    internal static Line Say(FightAdvice a)
    {
        var line = new Line { Paper = FightPaper.Green, From = -1, To = -1 };
        if (!a.CanDodge)
        {
            line.Do = "只能防御";
            line.Paper = a.Survive <= 0 ? FightPaper.Red : Safety(a.Survive);
            line.Why = FightWords.Defending(a);
        }
        else if (a.DodgeBetter)
        {
            line.Do = "建议点闪避";
            line.Why = FightWords.Dodging(a) + (a.Survive <= 0 ? "；防御必倒" : "；防御存活");
            if (a.Survive > 0) line.To = a.Survive;
        }
        else
        {
            line.Do = "建议点防御";
            line.Why = FightWords.Defending(a) + "；闪避躲开";
            line.To = a.Escape;
            line.Rest = FightWords.Dodging(a);
        }
        return line;
    }

    // Around 0. Returns how wide it is.
    internal static float Advice(FightInk ink, Line line)
    {
        const float Slant = 9f;
        bool dry = ink.Dry;
        ink.Dry = true;
        float first = What(ink, line, 0f) + 36f, second = Why(ink, line, 0f) + 32f, whole = first + second, start = -whole * .5f - Slant * .5f;
        ink.Dry = dry;
        if (dry) return whole;
        ink.Paper(start, 0f, AdviceHigh, Slant, 3.4f, 66f, 3, first, line.Paper, second, FightPaper.White);
        What(ink, line, start + Slant * .5f + 18f);
        Why(ink, line, start + first + Slant * .5f + 16f);
        return whole;
    }

    private static float What(FightInk ink, Line line, float x)
    {
        const float Card = AdviceHigh + 5f;
        int color = FightInk.TextOn(line.Paper);
        float at = x + ink.Say(line.Do, false, 23f, color, x, 1f);
        if (line.Cards == null) return at - x;
        at += 5f;
        for (int i = 0; i < line.Cards.Count; i++)
        {
            CardTile(ink, line.Cards[i], at + 1f, -AdviceHigh * .5f - 7f, Card, 2.6f, 7f);
            at += AdviceHigh + 13f;
        }
        return at + ink.Say(line.After, false, 23f, color, at, 1f) - x;
    }

    private static float Why(FightInk ink, Line line, float x)
    {
        const float Word = 19f, Number = 32f;
        float at = x + ink.Say(line.Why, false, Word, PanelInk.Ink, x, 1f);
        if (line.From >= 0)
        {
            at += 5f;
            at += ink.Say(line.From.ToString(), true, Number, PanelInk.Ink, at, 0f) + 2f;
            ink.Arrow(at + 1f, 0f, 11f, 14f, PanelInk.Ink);
            at += 14f;
        }
        if (line.To >= 0)
        {
            at += 5f;
            at += ink.Say(line.To.ToString(), true, Number, PanelInk.Ink, at, 0f) + 2f;
            at += ink.Say("%", false, Word - 2f, PanelInk.Ink, at, 4f);
        }
        if (!string.IsNullOrEmpty(line.Rest)) at += 5f + ink.Say(line.Rest, false, Word, PanelInk.Ink, at + 5f, 1f);
        return at - x;
    }
}
