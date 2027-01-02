using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace XingShuRuntime.Utilities;

// What a message of a match is about. The game has a sign for each.
internal enum MatchSign
{
    None,
    Look,
    Go,
    Fight,
    Praise,
    Heal,
    Coin,
    Card,
    Skill
}

// A part of a message. Marked: whom or what it is about.
internal struct MatchRun
{
    internal string Text;
    internal bool Marked;
}

// Something somebody has said in this match, or several times in a row.
internal sealed class MatchWord
{
    internal long Who;
    // In case they are gone by the time it is read.
    internal string Name = "", Head = "";
    internal bool Mine;
    internal int Round, Count = 1;
    // 0 for words.
    internal int Expression;
    internal MatchSign Sign;
    internal List<MatchRun> Runs = new List<MatchRun>();
    // By hand, and not one of the sentences of the game. Id: of an own one.
    internal bool Typed, Failed;
    internal string Id = "";
    // Only for one: who that is, and their name if it is somebody else.
    internal long To;
    internal string ToName = "";

    internal bool Same(MatchWord other)
    {
        if (Typed || other.Typed || Who != other.Who || Round != other.Round || Expression != other.Expression || Sign != other.Sign || Runs.Count != other.Runs.Count) return false;
        for (int i = 0; i < Runs.Count; i++)
            if (Runs[i].Text != other.Runs[i].Text || Runs[i].Marked != other.Runs[i].Marked) return false;
        return true;
    }
}

// One of the sentences that can be sent.
internal struct MatchSay
{
    internal int Id;
    internal string Text;
    internal MatchGroup Group;
}

internal enum MatchGroup
{
    Team,
    Everyday,
    More
}

// Independent of the game, so tests can inspect it.
internal static class MatchChatRules
{
    private static readonly Regex Tags = new Regex(
        @"\[(?<end>/?)(?<tag>color|gradient|size|font|align|url|img|b|i|u|s|strike|sup|sub)(?:=[^\]]*)?\]|</?(?:color|b|i|size|material|quad|u|s|strike|font)(?:=[^>]*)?>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // The game writes whom or what a message is about in a color of its own. A name can have more of them inside.
    internal static List<MatchRun> Read(string text)
    {
        var runs = new List<MatchRun>();
        if (string.IsNullOrEmpty(text)) return runs;
        var part = new StringBuilder();
        int at = 0, depth = 0;
        foreach (Match tag in Tags.Matches(text))
        {
            part.Append(text, at, tag.Index - at);
            at = tag.Index + tag.Length;
            if (!string.Equals(tag.Groups["tag"].Value, "color", StringComparison.OrdinalIgnoreCase)) continue;
            int now = tag.Groups["end"].Length > 0 ? Math.Max(0, depth - 1) : depth + 1;
            if (now > 0 != depth > 0) Flush(depth > 0);
            depth = now;
        }
        part.Append(text, at, text.Length - at);
        Flush(depth > 0);
        return runs;

        void Flush(bool marked)
        {
            string said = part.ToString().Replace('\n', ' ').Replace("\r", "").Trim();
            part.Length = 0;
            if (said.Length > 0) runs.Add(new MatchRun { Text = said, Marked = marked });
        }
    }

    // type: how the game numbers the kinds of its messages. sent: what goes to the others, "type,…" with the number of
    // the mark at the second or third place.
    internal static MatchSign Sign(int type, string sent)
    {
        switch (type)
        {
            case 3: return Mark(Number(sent, 1));
            case 5: return MatchSign.Praise;
            case 6: case 7: return MatchSign.Look;
            case 8: return MatchSign.Card;
            case 9: return MatchSign.Skill;
            case 10: return Mark(Number(sent, 2));
            default: return MatchSign.None;
        }
    }

    private static MatchSign Mark(int mark)
    {
        switch (mark)
        {
            case 40002: return MatchSign.Go;
            case 40003: case 40013: case 40014: return MatchSign.Fight;
            case 40004: return MatchSign.Praise;
            case 40005: case 40008: return MatchSign.Heal;
            case 40006: case 40009: return MatchSign.Coin;
            case 40007: case 40017: case 40020: return MatchSign.Card;
            default: return MatchSign.Look;
        }
    }

    private static int Number(string sent, int place)
    {
        string[] parts = (sent ?? "").Split(',');
        return parts.Length > place && int.TryParse(parts[place], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0;
    }

    // What one says to play together, as opposed to what one says anywhere.
    internal static bool Together(int id) => id / 1000 == 23 || id / 100 == 210 && id != 21016;
}

// Everything that was said in this match, as far back as anybody would read. What the game has ready to say comes by
// itself all the time, and pushes nothing out that somebody has typed.
internal sealed class MatchChatLog
{
    internal const int Most = 200;

    private readonly List<MatchWord> _all = new List<MatchWord>(), _typed = new List<MatchWord>();

    internal IReadOnlyList<MatchWord> All => _all;
    internal IReadOnlyList<MatchWord> Typed => _typed;

    // How many there are that nobody has typed.
    internal int Ready { get; private set; }

    // Another one with every change.
    internal int Version { get; private set; }

    internal void Add(MatchWord word)
    {
        if (word.Expression == 0 && word.Runs.Count == 0) return;
        Version++;
        if (!word.Typed) Ready++;
        if (_all.Count > 0 && _all[_all.Count - 1].Same(word))
        {
            _all[_all.Count - 1].Count++;
            return;
        }
        _all.Add(word);
        if (word.Typed) _typed.Add(word);
        if ((word.Typed ? _typed.Count : _all.Count - _typed.Count) <= Most) return;
        int first = _all.FindIndex(one => one.Typed == word.Typed);
        if (word.Typed) _typed.RemoveAt(0);
        _all.RemoveAt(first);
    }

    // What has become of an own message. It can turn out later that it got there after all.
    internal void Mark(string id, bool failed)
    {
        MatchWord word = _typed.Find(one => one.Id == id && one.Id.Length > 0);
        if (word == null || word.Failed == failed) return;
        word.Failed = failed;
        Version++;
    }

    internal void Clear()
    {
        _all.Clear();
        _typed.Clear();
        Ready = 0;
        Version++;
    }
}

// Where everything on the page of the match lies, measured from the corner of the sheet.
internal struct MatchPlan
{
    // Bar: who can read what one types, and what of the talk is shown. Above the box to type in.
    internal PanelBox People, Talk, Bar, Box, Send, Pack, Words, Faces, List;
    internal int Columns;
    internal float Cell;
    // The keyboard of a phone covers a half of the screen.
    internal bool Short;

    internal bool HasPack => Pack.W > 0f;

    // says: the player may say something, and is not only watching. types: also in words of their own.
    internal static MatchPlan Make(ChatPlan sheet, ChatSize size, bool says, bool types)
    {
        var plan = new MatchPlan { Columns = 3, Short = sheet.Short };
        PanelBox body = sheet.Body;
        float inner = body.W - 2f * ChatPlan.Pad, top = body.Y + ChatPlan.Pad + (sheet.Short ? 0f : 4f), high = body.Bottom - ChatPlan.Pad - top;
        says &= !sheet.Short;
        float list = size.List * (sheet.Short ? .84f : 1f), pack = says ? size.Phrases : 0f, talk = ChatPlan.Talking(inner, list, pack);
        if (talk < ChatPlan.LeastTalk)
        {
            list = Math.Max(size.List * .78f, list - (ChatPlan.LeastTalk - talk));
            talk = ChatPlan.Talking(inner, list, pack);
        }
        if (says && talk < ChatPlan.LeastTalk)
        {
            pack = Math.Max(size.Phrases * .8f, pack - (ChatPlan.LeastTalk - talk));
            talk = ChatPlan.Talking(inner, list, pack);
        }
        plan.People = new PanelBox(body.X + ChatPlan.Pad, top, list, high);
        plan.Talk = new PanelBox(plan.People.Right + ChatPlan.Apart, top, talk, high);
        if (types)
        {
            plan.Box = new PanelBox(plan.Talk.X, plan.Talk.Bottom - size.Box, talk - size.Send - 10f, size.Box);
            plan.Send = new PanelBox(plan.Box.Right + 10f, plan.Box.Y, size.Send, size.Box);
            plan.Bar = new PanelBox(plan.Talk.X, plan.Box.Y - 6f - size.BarHigh, talk, size.BarHigh);
            plan.Talk.H = plan.Bar.Y - 4f - top;
        }
        if (!says) return plan;
        plan.Pack = new PanelBox(plan.Talk.Right + ChatPlan.Apart, top, pack, high);
        PanelBox frame = plan.Pack.Grow(-3f);
        float half = (frame.W - 20f) * .5f;
        plan.Words = new PanelBox(frame.X + 8f, frame.Y + 8f, half, size.HeadHigh - 16f);
        plan.Faces = new PanelBox(frame.Right - 8f - half, plan.Words.Y, half, plan.Words.H);
        plan.List = new PanelBox(frame.X + 10f, frame.Y + size.HeadHigh, frame.W - 20f, frame.H - size.HeadHigh - 4f);
        plan.Cell = plan.List.W / plan.Columns;
        return plan;
    }

    internal PanelBox Person(ChatSize size, int index) =>
        new PanelBox(People.X, People.Y + (Short ? 0f : size.Say * 1.7f) + index * size.RowStep, People.W, size.Row);
}

// One of the sentences, or the name of a group of them, in the list of what can be sent.
internal struct MatchCell
{
    internal PanelBox Box;
    internal string Text;
    // 0 for the name of a group.
    internal int Id;
    internal MatchGroup Group;
}

internal static class MatchSayLayout
{
    private const float Gap = 10f;

    // The groups below each other, two sentences side by side. Returns how high all of it is.
    internal static float Lay(List<MatchSay> says, ChatSize size, float width, List<MatchCell> into)
    {
        into.Clear();
        float y = 0f, half = (width - Gap) * .5f;
        foreach (MatchGroup group in new[] { MatchGroup.Team, MatchGroup.Everyday, MatchGroup.More })
        {
            int count = 0;
            foreach (MatchSay say in says)
            {
                if (say.Group != group) continue;
                if (count == 0)
                {
                    float head = size.Say + (y > 0f ? 19f : 21f);
                    into.Add(new MatchCell { Box = new PanelBox(0f, y, width, head), Text = Name(group), Group = group });
                    y += head;
                }
                into.Add(new MatchCell
                {
                    Box = new PanelBox(count % 2 * (half + Gap), y + count / 2 * (size.Phrase + Gap), half, size.Phrase), Text = say.Text, Id = say.Id, Group = group
                });
                count++;
            }
            if (count > 0) y += (count + 1) / 2 * (size.Phrase + Gap) - Gap;
        }
        return y > 0f ? y + 6f : 0f;
    }

    private static string Name(MatchGroup group) => group == MatchGroup.Team ? "配合" : group == MatchGroup.Everyday ? "日常" : "更多";

    // Which sentence lies there, or -1.
    internal static int At(List<MatchCell> cells, float x, float y)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            PanelBox box = cells[i].Box;
            if (cells[i].Id != 0 && x >= box.X && x < box.Right && y >= box.Y && y < box.Bottom) return i;
        }
        return -1;
    }
}

// Words on one line of a message, from the corner of the message.
internal struct MatchPart
{
    internal string Text;
    internal float X, Middle;
    internal bool Marked;
}

// Time is the round above it here.
internal sealed class MatchPiece : ChatPiece
{
    internal MatchWord Word;
    internal PanelBox Sign, Count;
    internal float NameMiddle;
    internal readonly List<MatchPart> Parts = new List<MatchPart>();
}

internal static class MatchTalkLayout
{
    // How wide the number beside a sentence is, as a share of its size: the cross, and each digit.
    internal const float Cross = .62f, Digit = .66f;

    internal static int CountSize(ChatSize size) => PanelGrid.Font(size.Words * .76f);

    // wide: of one letter. has: the sign can be shown. Returns how high all of it is.
    internal static float Lay(IReadOnlyList<MatchWord> words, ChatSize size, float width, Func<char, float> wide, Predicate<MatchSign> has, List<MatchPiece> into)
    {
        into.Clear();
        float y = ChatTalkLayout.Above, side = size.Beside + 11f + ChatTalkLayout.Rim, room = (width - side) * .88f - 2f * ChatTalkLayout.Side;
        int round = 0;
        foreach (MatchWord word in words)
        {
            var piece = new MatchPiece { Y = y, Mine = word.Mine, Expression = word.Expression, Word = word };
            // Beside it, that it did not get there.
            float aside = word.Failed ? size.Say * 4.6f : 0f;
            float top = 0f;
            if (word.Round != round)
            {
                round = word.Round;
                piece.Time = "第 " + round.ToString(CultureInfo.InvariantCulture) + " 轮";
                top = size.Say * 2f;
            }
            piece.Head = new PanelBox(word.Mine ? width - ChatTalkLayout.Rim - size.Beside : ChatTalkLayout.Rim, top, size.Beside, size.Beside);
            piece.NameMiddle = top + size.Say * .6f;
            float from = top + (word.Mine && word.To == 0 ? ChatTalkLayout.Rim : size.Say * 1.4f), w, h;
            float sign = word.Expression == 0 && has(word.Sign) ? (float)Math.Round(size.Words * 1.5f) : 0f;
            float count = word.Count > 1 ? CountSize(size) * (Cross + Digit * word.Count.ToString(CultureInfo.InvariantCulture).Length) + 16f : 0f, tall = size.Words * 1.4f;
            if (word.Expression != 0) w = h = size.Picture * .83f;
            else
            {
                float before = sign > 0f ? sign + 10f : 0f, after = count > 0f ? count + 12f : 0f;
                int lines = Write(word.Runs, Math.Max(size.Words * 3f, room - before - after - aside), wide, piece.Parts, out float longest);
                h = Math.Max(lines * size.Line, sign) + 2f * ChatTalkLayout.Rise;
                float start = (h - lines * size.Line) * .5f;
                for (int i = 0; i < piece.Parts.Count; i++)
                {
                    MatchPart part = piece.Parts[i];
                    part.X += ChatTalkLayout.Side + before;
                    part.Middle = start + (part.Middle + .5f) * size.Line;
                    piece.Parts[i] = part;
                }
                if (sign > 0f) piece.Sign = new PanelBox(ChatTalkLayout.Side - 2f, lines > 1 ? start : (h - sign) * .5f, sign, sign);
                w = longest + before + after + 2f * ChatTalkLayout.Side;
                if (count > 0f) piece.Count = new PanelBox(w - ChatTalkLayout.Side + 2f - count, h - (h - (lines - 1) * size.Line) * .5f - tall * .5f, count, tall);
            }
            piece.Bubble = new PanelBox(word.Mine ? width - side - w : side, from, w, h);
            if (word.Expression != 0 && count > 0f)
                // Beside the picture, towards the middle.
                piece.Count = new PanelBox(word.Mine ? -count - 8f : w + 8f, h - tall, count, tall);
            piece.High = Math.Max(piece.Head.Bottom, piece.Bubble.Bottom) + ChatTalkLayout.Rim;
            y += piece.High + ChatTalkLayout.Gap;
            into.Add(piece);
        }
        return into.Count == 0 ? 0f : y - ChatTalkLayout.Gap + ChatTalkLayout.Below;
    }

    private static readonly List<string> Lines = new List<string>();

    // Breaks it into lines like any other message. Middle is the number of the line here. Returns how many there are.
    private static int Write(List<MatchRun> runs, float most, Func<char, float> wide, List<MatchPart> into, out float longest)
    {
        var text = new StringBuilder();
        var marked = new List<bool>();
        foreach (MatchRun run in runs)
        {
            if (text.Length > 0) Add(' ', false);
            foreach (char letter in run.Text) Add(letter, run.Marked);
        }
        string all = text.ToString();
        FriendChatRules.Wrap(all, most, wide, Lines);
        longest = 0f;
        int at = 0;
        for (int line = 0; line < Lines.Count; line++)
        {
            string said = Lines[line];
            at = Math.Max(at, all.IndexOf(said, at, StringComparison.Ordinal));
            float x = 0f;
            for (int i = 0; i < said.Length;)
            {
                int end = i + 1;
                while (end < said.Length && marked[at + end] == marked[at + i]) end++;
                string part = said.Substring(i, end - i);
                float across = 0f;
                foreach (char letter in part) across += wide(letter);
                // A space at its beginning only moves it.
                float gap = part[0] == ' ' ? wide(' ') : 0f;
                if (part.Trim().Length > 0) into.Add(new MatchPart { Text = part.Trim(), X = x + gap, Middle = line, Marked = marked[at + i] });
                x += across;
                i = end;
            }
            longest = Math.Max(longest, x);
            at += said.Length;
        }
        return Lines.Count;

        void Add(char letter, bool mark)
        {
            text.Append(letter);
            marked.Add(mark);
        }
    }
}
