using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What there is to know about a player, as something to look at instead of something to read: the
// credit as a band in its color, then a sign, a name and one short label for everything else. A tap
// on a phone opens all of it, a pointer only the part it rests on. In a match it is the same.
//
// Independent of Unity, so tests can check the places.

// What can be done about somebody. Each has a button of its own.
internal enum PersonDeed
{
    None, Like, Block, Free, Report, Remove
}

internal struct PersonRun
{
    internal string Words;
    internal int Ink;
}

// A sign, a few words, and a label that says what kind of thing it is.
internal sealed class PersonRow
{
    private const string Comma = "、";

    internal StatsSign? Sign;
    // The line around the sign.
    internal int Edge = PanelInk.Edge;
    internal readonly List<PersonRun> Runs = new List<PersonRun>();
    internal string Label;

    internal static bool Joins(in PersonRun run) => run.Words == Comma;

    internal PersonRow Say(string words, int ink = PanelInk.Text)
    {
        Runs.Add(new PersonRun { Words = words ?? "", Ink = ink });
        return this;
    }

    // One more name.
    internal PersonRow Name(string name, int ink = PanelInk.Text)
    {
        if (Runs.Count > 0) Say(Comma, PanelInk.Soft);
        return Say(name, ink);
    }

    // There is nobody to tell apart.
    internal PersonRow Everybody() => Say("四个人一起");

    internal static PersonRow Star(bool live, string platform) => live
        ? new PersonRow { Sign = StatsSign.Live, Label = platform }.Say("在用星枢")
        // That is all we know. Somebody with an old version is not heard of either.
        : new PersonRow { Sign = StatsSign.Used, Label = "没信号" }.Say("用过星枢");

    internal static PersonRow Tool(string name) => new PersonRow { Label = "推测" }.Say(name);

    internal static PersonRow Alone() => new PersonRow { Sign = StatsSign.Alone }.Say("没发现组队");

    // sure: the game says so. guild: they only are in the same one.
    internal static PersonRow Team(bool sure, bool guild, int edge) =>
        new PersonRow { Sign = sure ? StatsSign.Team : StatsSign.Guess, Edge = edge, Label = guild ? "同星社" : sure ? "组队" : "可能组队" };

    internal string Key
    {
        get
        {
            string all = Sign + "/" + Edge + "/" + Label;
            foreach (PersonRun run in Runs) all += "/" + run.Words + "/" + run.Ink;
            return all;
        }
    }
}

internal sealed class PersonSay
{
    // The credit. Asking: nothing is known yet.
    internal bool Rated, Asking, Failed, Alarm, TooMany;
    internal int Score, Matches;
    internal string Level, Rate;
    // What speaks against them, or else what there is to know about the score.
    internal readonly List<string> Marks = new List<string>();
    internal readonly List<PersonRow> Rows = new List<PersonRow>();
    // What other plugins say.
    internal readonly List<PickTag> Tags = new List<PickTag>();
    internal readonly List<PersonDeed> Deeds = new List<PersonDeed>();

    internal bool Empty => !Rated && Rows.Count == 0 && Tags.Count == 0;

    // Another one means that it has to be drawn again.
    internal string Key
    {
        get
        {
            string all = Rated + "/" + Asking + Failed + Alarm + TooMany + "/" + Score + "/" + Matches + "/" + Level + "/" + Rate + "/" + (HeroPickDraw.Mascot?.Invoke() != null);
            foreach (string mark in Marks) all += "\n" + mark;
            foreach (PersonRow row in Rows) all += "\n" + row.Key;
            foreach (PickTag tag in Tags) all += "\n" + tag.Words + "/" + tag.Say + "/" + tag.Face + "/" + tag.Ink;
            foreach (PersonDeed deed in Deeds) all += "\n" + deed;
            return all;
        }
    }
}

// How large everything is.
internal sealed class PersonSize
{
    internal float Corner, Pad, Strip, Score, Level, Number, Caption, Fact;
    // Least: how small the words of a row may get. High: of a row, Tall: with the label below the words.
    internal float Words, Least, Label, LabelHigh, High, Tall, SignAt, WordsAt, Cell;
    internal float Mark, MarkHigh;

    internal static readonly PersonSize Desk = new PersonSize
    {
        Corner = 9f, Pad = 10f, Strip = 70f, Score = 42f, Level = 22f, Number = 24f, Caption = 16f, Fact = 64f,
        Words = 24f, Least = 20f, Label = 17f, LabelHigh = 27f, High = 54f, Tall = 78f, SignAt = 33f, WordsAt = 62f, Cell = 2f,
        Mark = 18f, MarkHigh = 29f
    };

    internal static readonly PersonSize Hand = new PersonSize
    {
        Corner = 15f, Pad = 12f, Strip = 92f, Score = 56f, Level = 28f, Number = 30f, Caption = 19f, Fact = 84f,
        Words = 28f, Least = 23f, Label = 20f, LabelHigh = 32f, High = 62f, Tall = 88f, SignAt = 38f, WordsAt = 76f, Cell = 3f,
        Mark = 20f, MarkHigh = 32f
    };
}

internal struct PersonButton
{
    internal PersonDeed Deed;
    internal PanelBox Box;
}

// All of it with its places. Whoever shows it has the plate behind it.
internal sealed class PersonPlan
{
    internal readonly StatsPart Part = new StatsPart();
    internal readonly List<PersonButton> Buttons = new List<PersonButton>();
    internal float W, H;
}

internal static class PersonCard
{
    // How wide the card is where there is room, and a tip at most.
    internal const float Wide = 400f, MostTip = 430f, MostHand = 480f;
    private const float Gap = 8f, ButtonHigh = 64f, TagText = 20f, TagHigh = 31f, TagLine = 26f;
    private const int Chip = 0x4B4466, MostMarkLines = 3, MostTagLines = 8, FewTagLines = 2;
    private const string Cutoff = "…";

    private static float Measure(string words, bool digits, float size) => HeroPickDraw.Measure(words, digits, size);

    // Everything about somebody, for a tap. It gets wider before it says less, and only what plugins say can be shortened or left out:
    // on a phone there is nowhere else to read it.
    internal static PersonPlan Card(PersonSay say, float most, float wider, float room, float pixel)
    {
        float wide = Math.Min(Wide, most);
        PersonPlan plan = Lay(say, PersonSize.Hand, wide, true, say.Tags.Count, pixel);
        if (plan.H > room && wider > wide) plan = Lay(say, PersonSize.Hand, wide = wider, true, say.Tags.Count, pixel);
        for (int lines = MostTagLines - 1; plan.H > room && say.Tags.Count > 0 && lines >= FewTagLines; lines--) plan = Lay(say, PersonSize.Hand, wide, true, say.Tags.Count, pixel, lines);
        for (int tags = say.Tags.Count - 1; plan.H > room && tags >= 0; tags--) plan = Lay(say, PersonSize.Hand, wide, true, tags, pixel, FewTagLines);
        return plan;
    }

    // As much as the pointer rests on: no wider than it has to be. With several things in it each has its own tile.
    internal static PersonPlan Tip(PersonSay say, bool phone, float pixel)
    {
        PersonSize size = phone ? PersonSize.Hand : PersonSize.Desk;
        bool tiles = say.Rows.Count > 1 || say.Rated && say.Rows.Count > 0;
        float pad = tiles ? size.Pad : 0f, wide = 0f;
        if (say.Rated)
        {
            wide = Band(say, size) + 2f * size.Fact + 16f;
            float marks = 0f;
            foreach (string mark in say.Marks) marks = Math.Max(marks, Measure(mark, false, size.Mark) + 20f);
            wide = Math.Max(wide, Math.Min(marks + 2f * size.Pad, 1.2f * wide));
        }
        foreach (PersonRow row in say.Rows) wide = Math.Max(wide, Natural(row, size, size.Words) + 2f * pad);
        return Lay(say, size, Math.Min(wide, phone ? MostHand : MostTip), tiles, 0, pixel);
    }

    private static PersonPlan Lay(PersonSay say, PersonSize size, float w, bool tiles, int tags, float pixel, int lines = MostTagLines)
    {
        // The plate behind it has the same edges.
        w = PanelGrid.Snap(w, pixel);
        var plan = new PersonPlan { W = w };
        StatsPart part = plan.Part;
        float pad = tiles || say.Rated ? size.Pad : 0f, x = pad, inner = w - 2f * pad, y = pad;
        if (say.Rated)
        {
            bool more = say.Marks.Count + say.Rows.Count + say.Tags.Count + say.Deeds.Count > 0;
            float strip = PanelGrid.Snap(size.Strip, pixel);
            Strip(part, say, size, w, strip, more);
            y = strip + (more ? pad : 0f);
            if (say.Marks.Count > 0) y = Marks(part, say, size, x, y, inner) + Gap;
        }
        foreach (PersonRow row in say.Rows) y += Row(part, row, size, x, y, inner, tiles) + (tiles ? Gap : 0f);
        if (say.Tags.Count > 0) y = Tags(part, say.Tags, tags, lines, x, y, inner) + Gap;
        if (say.Deeds.Count > 0)
        {
            float wide = (inner - Gap * (say.Deeds.Count - 1)) / say.Deeds.Count;
            for (int i = 0; i < say.Deeds.Count; i++)
                plan.Buttons.Add(new PersonButton { Deed = say.Deeds[i], Box = new PanelBox(x + i * (wide + Gap), y, wide, ButtonHigh) });
            y += ButtonHigh + Gap;
        }
        // Instead of the gap to the next thing there is the edge.
        bool gap = say.Marks.Count + say.Tags.Count + say.Deeds.Count > 0 || tiles && say.Rows.Count > 0;
        plan.H = PanelGrid.Snap(gap ? y - Gap + pad : y, pixel);
        return plan;
    }

    // ── The credit ──

    // How much room the score and the word for it take.
    private static float Band(PersonSay say, PersonSize size) => say.Asking ? size.Pad + 8f + Measure(Waiting(say), false, size.Level)
        : size.Pad + 6f + Measure(PickWords.Number(say.Score), true, size.Score) + 10f + Measure(say.Level ?? "", false, size.Level);

    private static string Waiting(PersonSay say) => say.Failed ? "没查到，正在重试" : "正在查询信誉";

    private static void Strip(StatsPart part, PersonSay say, PersonSize size, float w, float high, bool more)
    {
        int face = say.Asking ? StatsInk.Chosen : say.Alarm ? PickInk.Alarm : PanelInk.Shade(PickInk.Level(say.Score), .55f);
        int soft = say.Alarm ? PickInk.AlarmSoft : StatsInk.Mix(PickInk.Soft(say.Score), PanelInk.Text, .4f);
        float left = size.Pad + 6f;
        part.Round(new PanelBox(0f, 0f, w, high), size.Corner, face);
        // What follows is joined to it.
        if (more) part.Round(new PanelBox(0f, high - size.Corner, w, size.Corner), 1f, face);
        if (say.Asking)
        {
            string words = Waiting(say);
            part.Text(words, false, left, high * .5f, Fit(words, false, size.Level, w - 2f * left), PanelInk.Text, 0f);
            return;
        }
        string score = PickWords.Number(say.Score), level = say.Level ?? "", matches = PickWords.Number(say.Matches);
        float facts = w - 2f * size.Fact - 6f, k = Math.Min(1f, (facts - left - 10f) / (Band(say, size) - left));
        part.Text(score, true, left, high * .5f, size.Score * k, say.Alarm ? PanelInk.Text : PickInk.Soft(say.Score), 0f);
        part.Text(level, false, left + Measure(score, true, size.Score * k) + 10f * k, high * .5f, size.Level * k, PanelInk.Text, 0f);
        Fact(part, size, facts + size.Fact * .5f, matches, "局", PanelInk.Text, soft);
        Fact(part, size, facts + size.Fact * 1.5f, say.Rate, "拔线", say.TooMany ? PanelInk.Lit : PanelInk.Text, soft);
    }

    private static void Fact(StatsPart part, PersonSize size, float middle, string number, string name, int ink, int soft)
    {
        part.Text(number, true, middle, size.Strip * .4f, Fit(number, true, size.Number, size.Fact - 8f), ink, 0f, StatsAlign.Middle);
        part.Text(name, false, middle, size.Strip * .75f, size.Caption, soft, 0f, StatsAlign.Middle);
    }

    // Side by side as long as they fit. A reason in somebody's own words may need several lines. Returns where they end.
    private static float Marks(StatsPart part, PersonSay say, PersonSize size, float x, float y, float w)
    {
        float at = x, low = y;
        foreach (string mark in say.Marks)
        {
            List<string> lines = Wrap(mark, size.Mark, w - 20f, MostMarkLines);
            float wide = 0f, high = size.MarkHigh + (lines.Count - 1) * size.Mark * 1.3f;
            foreach (string line in lines) wide = Math.Max(wide, Measure(line, false, size.Mark));
            wide = Math.Min(w, wide + 20f);
            if (at > x && at + wide > x + w + .1f)
            {
                at = x;
                y = low + Gap;
            }
            part.Round(new PanelBox(at, y, wide, high), 8f, say.Alarm ? PickInk.AlarmDeep : Chip);
            for (int i = 0; i < lines.Count; i++)
                part.Text(lines[i], false, at + 10f, y + size.MarkHigh * .5f + i * size.Mark * 1.3f, size.Mark, say.Alarm ? PickInk.AlarmSoft : PanelInk.Soft, 0f);
            at += wide + Gap;
            low = Math.Max(low, y + high);
        }
        return low;
    }

    // ── A sign with its words ──

    private static float Start(PersonRow row, PersonSize size) => row.Sign.HasValue ? size.WordsAt : 16f;

    private static float LabelWide(PersonRow row, PersonSize size) => string.IsNullOrEmpty(row.Label) ? 0f : Measure(row.Label, false, size.Label) + 20f;

    private static float WordsWide(List<PersonRun> runs, float size)
    {
        float wide = 0f;
        foreach (PersonRun run in runs) wide += Measure(run.Words, false, size);
        return wide;
    }

    private static float Natural(PersonRow row, PersonSize size, float words)
    {
        float label = LabelWide(row, size);
        return Start(row, size) + WordsWide(row.Runs, words) + (label > 0f ? label + 12f : 0f) + 12f;
    }

    // Returns how high it is.
    private static float Row(StatsPart part, PersonRow row, PersonSize size, float x, float y, float w, bool tile)
    {
        float start = Start(row, size), label = LabelWide(row, size), words = size.Words;
        float full = Natural(row, size, words), fixedPart = full - WordsWide(row.Runs, words);
        if (full > w) words = Math.Max(size.Least, words * (w - fixedPart) / (full - fixedPart));
        // Long names get the whole line, and what they are is said below them.
        bool tall = label > 0f && Natural(row, size, words) > w + .5f;
        List<PersonRun> runs = row.Runs;
        if (tall) words = Math.Max(size.Least, Math.Min(size.Words, size.Words * (w - start - 12f) / WordsWide(runs, size.Words)));
        float room = w - start - 12f - (tall || label == 0f ? 0f : label + 12f);
        if (WordsWide(runs, words) > room + .5f) runs = Squeeze(runs, words, room);
        float high = tall ? size.Tall : size.High, line = tall ? size.Tall * .32f : high * .5f;
        if (tile) part.Round(new PanelBox(x, y, w, high), 12f, PickInk.Card);
        if (row.Sign.HasValue)
        {
            float side = Math.Min(high, 2f * (size.SignAt - 6f));
            part.Under.Add(new StatsMark
            {
                Shape = StatsShape.Sign, Box = new PanelBox(x + size.SignAt - side * .5f, y + (high - side) * .5f, side, side), A = size.Cell,
                B = row.Sign <= StatsSign.Used && HeroPickDraw.Mascot?.Invoke() != null ? 1f : 0f, Color = row.Edge, More = (int)row.Sign.Value
            });
        }
        float at = x + start;
        foreach (PersonRun run in runs)
        {
            part.Text(run.Words, false, at, y + line, words, run.Ink, 0f);
            at += Measure(run.Words, false, words);
        }
        if (label > 0f)
        {
            float left = tall ? x + start : x + w - 12f - label, middle = tall ? y + size.Tall * .72f : y + line;
            part.Round(new PanelBox(left, middle - size.LabelHigh * .5f, label, size.LabelHigh), 8f, tile ? Chip : PickInk.Card);
            part.Text(row.Label, false, left + label * .5f, middle, size.Label, PanelInk.Soft, 0f, StatsAlign.Middle);
        }
        return high;
    }

    // Takes from the longest names first, so that a short one stays whole.
    private static List<PersonRun> Squeeze(List<PersonRun> runs, float size, float room)
    {
        int names = 0;
        foreach (PersonRun run in runs)
        {
            if (PersonRow.Joins(run)) room -= Measure(run.Words, false, size);
            else names++;
        }
        float each = room / Math.Max(1, names);
        for (bool again = true; again;)
        {
            float left = room;
            int longer = 0;
            foreach (PersonRun run in runs)
            {
                if (PersonRow.Joins(run)) continue;
                float wide = Measure(run.Words, false, size);
                if (wide <= each) left -= wide;
                else longer++;
            }
            float next = longer > 0 ? left / longer : each;
            again = next > each + .01f;
            each = next;
        }
        var result = new List<PersonRun>();
        foreach (PersonRun run in runs) result.Add(PersonRow.Joins(run) ? run : new PersonRun { Words = Cut(run.Words, size, each), Ink = run.Ink });
        return result;
    }

    // ── What plugins say ──

    // shown: how many of them there is room for, and most: how many lines for each. Returns where they end.
    private static float Tags(StatsPart part, List<PickTag> tags, int shown, int most, float x, float y, float w)
    {
        for (int i = 0; i < shown; i++)
        {
            string name = HeroPickDraw.OneLine(tags[i].Words), say = HeroPickDraw.OneLine(tags[i].Say);
            name = Cut(name, TagText, (say.Length > 0 ? w * .5f : w) - 22f);
            float wide = Measure(name, false, TagText) + 22f, high = TagHigh;
            part.Round(new PanelBox(x, y, wide, TagHigh), TagHigh * .5f, tags[i].Face);
            part.Text(name, false, x + 11f, y + TagHigh * .5f, TagText, tags[i].Ink, 0f);
            if (say.Length > 0)
            {
                List<string> lines = Wrap(say, TagText, w - wide - 10f, most);
                for (int k = 0; k < lines.Count; k++) part.Text(lines[k], false, x + wide + 10f, y + TagHigh * .5f + k * TagLine, TagText, PanelInk.Soft, 0f);
                high += (lines.Count - 1) * TagLine;
            }
            y += high + Gap;
        }
        if (shown == tags.Count) return y - Gap;
        part.Text((shown > 0 ? "还有 " : "其他插件有 ") + PickWords.Number(tags.Count - shown) + " 条", false, x + 4f, y + TagLine * .5f, TagText, PanelInk.Soft, 0f);
        return y + TagLine;
    }

    // ── What one can do ──

    internal static string Name(PersonDeed deed) => deed switch
    {
        PersonDeed.Like => "点赞", PersonDeed.Block => "拉黑", PersonDeed.Free => "解除拉黑", PersonDeed.Report => "反馈", PersonDeed.Remove => "移出", _ => ""
    };

    // A button, from its own corner.
    internal static void Button(StatsPart part, PersonDeed deed, float w, float h)
    {
        const float icon = 34f;
        string name = Name(deed);
        part.Start();
        part.Round(new PanelBox(0f, 0f, w, h), 12f, StatsInk.Button);
        part.Icon(deed == PersonDeed.Like ? StatsIcon.Like : deed == PersonDeed.Report ? StatsIcon.Talk : deed == PersonDeed.Remove ? StatsIcon.Leave : StatsIcon.Ban, (w - icon) * .5f, 5f, icon);
        part.Text(name, false, w * .5f, h - 14f, Fit(name, false, 20f, w - 8f), PanelInk.Text, 0f, StatsAlign.Middle);
    }

    // ── Words ──

    private static float Fit(string words, bool digits, float size, float most)
    {
        float wide = Measure(words, digits, size);
        return wide <= most ? size : size * most / wide;
    }

    // Letter by letter: every text that is measured as a whole is kept.
    private static int Fitting(string words, int from, float size, float most)
    {
        float wide = 0f;
        int at = from;
        while (at < words.Length)
        {
            int step = char.IsHighSurrogate(words[at]) && at + 1 < words.Length ? 2 : 1;
            wide += Measure(words.Substring(at, step), false, size);
            if (wide > most) break;
            at += step;
        }
        return at;
    }

    internal static string Cut(string words, float size, float most)
    {
        if (Fitting(words, 0, size, most + .1f) == words.Length) return words;
        return words.Substring(0, Fitting(words, 0, size, most - Measure(Cutoff, false, size))) + Cutoff;
    }

    private const string Ends = "，。、；：！？）》」』”’…,.;:!?)%";

    internal static List<string> Wrap(string words, float size, float most, int lines)
    {
        var result = new List<string>();
        int from = 0;
        while (result.Count < lines - 1)
        {
            int to = Fitting(words, from, size, most);
            if (to == words.Length || to == from) break;
            // A line does not start with a comma: the character before it comes along.
            while (to > from + 1 && Ends.IndexOf(words[to]) >= 0) to -= char.IsLowSurrogate(words[to - 1]) && to > from + 2 ? 2 : 1;
            result.Add(words.Substring(from, to - from));
            from = to;
        }
        result.Add(Cut(words.Substring(from), size, most));
        return result;
    }
}
