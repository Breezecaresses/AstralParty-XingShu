using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal sealed class ChatSize
{
    internal static readonly ChatSize
        Desk = new ChatSize
        {
            Words = 25, Say = 19, Head = 62f, Box = 74f, Send = 116f, List = 310f, Pack = 480f, Picture = 160f, Strip = 60f,
            TabHigh = 58f, MenuWide = 180f, MatchWide = 270f, ChatWide = 270f, High = 856f, Phrases = 470f, Phrase = 64f, HeadHigh = 67f
        },
        // A list of letters one reads on a screen in the hand, and everything in it is under a thumb.
        Phone = new ChatSize
        {
            Words = 30, Say = 22, Head = 70f, Box = 86f, Send = 138f, List = 392f, Pack = 600f, Picture = 170f, Strip = 72f,
            TabHigh = 62f, MenuWide = 190f, MatchWide = 300f, ChatWide = 300f, High = 890f, Phrases = 520f, Phrase = 66f, HeadHigh = 74f
        };

    internal static ChatSize Of(bool phone) => phone ? Phone : Desk;

    internal int Words, Say;
    internal float Head, Box, Send, List, Pack, Picture, Strip, TabHigh, MenuWide, MatchWide, ChatWide, High;
    // Of the page of the match: the frame with what can be said, one sentence in it, and the switch above them.
    internal float Phrases, Phrase, HeadHigh;

    internal float Line => Words * 1.42f;
    internal float Row => Head + 18f;
    internal float RowStep => Row + 8f;
    // Beside a message the head is a little smaller than in the list.
    internal float Beside => Head - 8f;
    internal float SwitchHigh => Words * 1.9f + 10f;
    internal float FindHigh => Words * 2.2f;
    internal float BarHigh => Say * 2.1f;
    internal float PackHead => Words + 28f;
    internal float StripHigh => Strip + 18f;
}

// Where everything lies. All but Sheet and Viewport are measured from the corner of the sheet.
internal struct ChatPlan
{
    internal const float Rim = 4f, Corner = 24f, Edge = 18f, Pad = 10f, Apart = 12f, Top = 146f, Margin = 28f, Beside = 24f, Foot = 40f;
    // Narrower than this a conversation is no pleasure to read, so the others give way.
    internal const float LeastTalk = 470f;

    internal PanelBox Sheet, Body, MenuTab, MatchTab, ChatTab, Status, Switch, Recent, Everyone, Find, People, Talk, Box, Send, Pack, PackGrid, PackStrip, Pin;
    internal bool Short;
    internal int Columns;
    internal float Cell;

    internal bool HasPack => Pack.W > 0f;

    // width, high: of the window. left: what the notch of a phone takes away. right: where the heads to mute begin.
    // keys: how much of it the keyboard of a phone covers, 0 without one. all: the list has a box to search in.
    internal static ChatPlan Make(ChatSize size, float width, float high, float left, float right, float keys, bool all)
    {
        var plan = new ChatPlan { Short = keys > 0f };
        float x = left + Margin;
        if (plan.Short)
        {
            float room = Math.Max(300f, high - keys - 30f), wide = Math.Min(1740f, width - 2f * x);
            plan.Sheet = new PanelBox((width - wide) * .5f, 16f, wide, room);
            plan.Body = new PanelBox(12f, 12f, wide - 24f, room - 24f);
        }
        else
        {
            float tall = Math.Min(size.High, high - Top - Foot);
            plan.Sheet = new PanelBox(x, Top, Math.Max(640f, right - Beside - x), tall);
            float tabs = 16f, under = tabs + size.TabHigh;
            plan.MenuTab = new PanelBox(Edge, tabs, size.MenuWide, size.TabHigh);
            plan.MatchTab = new PanelBox(plan.MenuTab.Right + 10f, tabs, size.MatchWide, size.TabHigh);
            plan.ChatTab = new PanelBox(plan.MatchTab.Right + 10f, tabs, size.ChatWide, size.TabHigh);
            plan.Status = new PanelBox(plan.ChatTab.Right + 20f, tabs, plan.Sheet.W - Edge - 6f - plan.ChatTab.Right - 20f, size.TabHigh);
            plan.Body = new PanelBox(Edge, under, plan.Sheet.W - 2f * Edge, tall - Edge - under);
        }
        PanelBox body = plan.Body;
        float list = plan.Short ? size.List * .68f : size.List, pack = plan.Short ? 0f : size.Pack, inner = body.W - 2f * Pad;
        plan.Columns = 4;
        float talk = Talking(inner, list, pack);
        if (!plan.Short && talk < LeastTalk)
        {
            plan.Columns = 3;
            pack = size.Pack * .76f;
            talk = Talking(inner, list, pack);
        }
        if (talk < LeastTalk)
        {
            list = Math.Max(size.List * .68f, list - (LeastTalk - talk));
            talk = Talking(inner, list, pack);
        }
        if (!plan.Short && talk < LeastTalk * .8f)
        {
            plan.Columns = 2;
            pack = size.Pack * .5f;
            talk = Talking(inner, list, pack);
        }
        float top = body.Y + Pad + (plan.Short ? 0f : 4f), bottom = body.Bottom - Pad, from = body.X + Pad;
        float rows = top;
        if (plan.Short && all)
        {
            // Whoever searches needs to see what they type.
            plan.Find = new PanelBox(from, top, list, size.FindHigh);
            rows = plan.Find.Bottom + 8f;
        }
        else if (!plan.Short)
        {
            plan.Switch = new PanelBox(from, top, list, size.SwitchHigh);
            float half = (list - 16f) * .5f;
            plan.Recent = new PanelBox(from + 5f, top + 5f, half, size.SwitchHigh - 10f);
            plan.Everyone = new PanelBox(from + list - 5f - half, top + 5f, half, size.SwitchHigh - 10f);
            rows = plan.Switch.Bottom + 8f;
            if (all)
            {
                plan.Find = new PanelBox(from, rows, list, size.FindHigh);
                rows = plan.Find.Bottom + 8f;
            }
        }
        plan.People = new PanelBox(from, rows, list, bottom - rows);
        float middle = from + list + Apart;
        plan.Box = new PanelBox(middle, bottom - size.Box, talk - size.Send - 10f, size.Box);
        plan.Send = new PanelBox(plan.Box.Right + 10f, plan.Box.Y, size.Send, size.Box);
        plan.Talk = new PanelBox(middle, top, talk, plan.Box.Y - 10f - top);
        if (pack <= 0f) return plan;
        plan.Pack = new PanelBox(middle + talk + Apart, top, pack, bottom - top);
        PanelBox frame = plan.Pack.Grow(-3f);
        plan.PackGrid = new PanelBox(frame.X + 8f, frame.Y + size.PackHead + 6f, frame.W - 16f, frame.H - size.PackHead - size.StripHigh - 12f);
        plan.PackStrip = new PanelBox(frame.X + 10f, frame.Bottom - size.StripHigh + 9f, frame.W - 20f, size.Strip);
        plan.Cell = plan.PackGrid.W / plan.Columns;
        float pin = size.PackHead;
        plan.Pin = new PanelBox(frame.Right - pin - 4f, frame.Y, pin, pin);
        return plan;
    }

    internal static float Talking(float inner, float list, float pack) => inner - list - Apart - (pack > 0f ? pack + Apart : 0f);

    internal bool Same(ChatPlan other) => Is(Sheet, other.Sheet) && Is(Body, other.Body) && Is(People, other.People) && Is(Talk, other.Talk)
        && Is(Pack, other.Pack) && Short == other.Short && Columns == other.Columns;

    private static bool Is(PanelBox one, PanelBox other) => one.X == other.X && one.Y == other.Y && one.W == other.W && one.H == other.H;
}

// How far something longer than its window has been moved, with a finger, the wheel, or by letting go.
internal sealed class ChatGlide
{
    private const float Slows = 5f, Tapped = 10f;

    internal float At { get; private set; }
    internal float Most { get; private set; }
    internal bool Held { get; private set; }

    private float _speed, _dragged, _last;
    private double _lastAt;

    // Whether what was held has not been moved, so letting go of it is a click.
    internal bool Tap => _dragged <= Tapped;

    // keep: what it shows stays at the end if it was there, like a conversation that goes on.
    internal void Measure(float content, float window, bool keep)
    {
        bool end = At >= Most - 2f;
        Most = Math.Max(0f, content - window);
        if (keep && end && !Held) At = Most;
        At = Math.Min(Math.Max(0f, At), Most);
    }

    internal void To(float at)
    {
        At = Math.Min(Math.Max(0f, at), Most);
        _speed = 0f;
    }

    internal void End() => To(Most);

    // Just so far that from..to lies in the window.
    internal void Show(float from, float to, float window)
    {
        if (from < At) To(from);
        else if (to > At + window) To(to - window);
    }

    internal void Wheel(float by) => To(At + by);

    internal void Hold(float at, double now)
    {
        Held = true;
        _last = at;
        _lastAt = now;
        _dragged = _speed = 0f;
    }

    internal void Drag(float at, double now)
    {
        if (!Held) return;
        float by = _last - at, passed = (float)Math.Max(.001d, now - _lastAt);
        _dragged += Math.Abs(by);
        At = Math.Min(Math.Max(0f, At + by), Most);
        _speed = _speed * .4f + by / passed * .6f;
        _last = at;
        _lastAt = now;
    }

    internal void Let(double now)
    {
        Held = false;
        // It rested under the finger.
        if (Tap || now - _lastAt > .1d) _speed = 0f;
    }

    internal void Pass(float seconds)
    {
        if (Held || _speed == 0f) return;
        float before = At;
        At = Math.Min(Math.Max(0f, At + _speed * seconds), Most);
        _speed *= (float)Math.Exp(-Slows * seconds);
        if (Math.Abs(_speed) < 8f || At == before) _speed = 0f;
    }
}

// The little note beside the turn counter, while the match goes on.
internal static class ChatNoteLayout
{
    internal const float High = 52f, Rim = 5.5f, Head = 40f, Gap = 8f, PeekGap = 12f, PeekMost = 330f;
    // Where there is not enough room for it, it becomes this much smaller.
    internal const float Compact = .64f;
    private const float Apart = 6f, Deepest = 90f, LastResort = 260f, PeekLowest = 360f;

    // number, words: how wide they are, 0 for what is not there.
    internal static PanelBox Chip(float x, float y, float scale, float number, float words)
    {
        float wide = 6f + Head + (number > 0f ? Gap + number : 0f) + (words > 0f ? Gap + words : 0f) + 12f;
        return new PanelBox(x, y, wide * scale, High * scale);
    }

    // Where it lies and how large it is. What is there all the time stays where it is, so this one goes a little
    // down, or shrinks into the line above it.
    internal static PanelBox Place(PanelBox home, IReadOnlyList<PanelBox> taken, out float scale)
    {
        scale = 1f;
        if (Free(home.Grow(Rim), taken)) return home;
        // The bar with the rounds begins a little too early on some screens.
        for (int step = 1; step <= 3; step++)
        {
            scale = 1f - .08f * step;
            var less = new PanelBox(home.X, home.MiddleY - home.H * scale * .5f, home.W * scale, home.H * scale);
            if (Free(less.Grow(Rim * scale), taken)) return less;
        }
        scale = 1f;
        if (Lower(home, taken, Deepest, out PanelBox box)) return box;
        var small = new PanelBox(home.X, Rim * Compact, home.W * Compact, home.H * Compact);
        if (Free(small.Grow(Rim * Compact), taken))
        {
            scale = Compact;
            return small;
        }
        // An open hand lies right below a long bar: then below both of them.
        return Lower(home, taken, LastResort, out box) ? box : home;
    }

    private static bool Lower(PanelBox home, IReadOnlyList<PanelBox> taken, float deepest, out PanelBox box)
    {
        box = home;
        for (int round = 0; round < 8; round++)
        {
            bool free = true;
            foreach (PanelBox one in taken)
            {
                if (!box.Grow(Rim).Meets(one)) continue;
                box.Y = one.Bottom + Apart + Rim;
                free = false;
            }
            if (box.Y - home.Y > deepest) return false;
            if (free) return true;
        }
        return false;
    }

    // What the message says, below it. Returns whether there is room for that.
    internal static bool Peek(PanelBox chip, float scale, float words, int lines, float line, IReadOnlyList<PanelBox> taken, out PanelBox box)
    {
        box = new PanelBox(chip.X, chip.Bottom + PeekGap * scale, words + 30f * scale, lines * line + 46f * scale);
        for (int round = 0; round < 8; round++)
        {
            bool free = true;
            foreach (PanelBox one in taken)
            {
                if (!box.Grow(3f).Meets(one)) continue;
                box.Y = one.Bottom + Apart + 3f;
                free = false;
            }
            if (box.Bottom > PeekLowest * scale) return false;
            if (free) return true;
        }
        return false;
    }

    private static bool Free(PanelBox box, IReadOnlyList<PanelBox> taken)
    {
        foreach (PanelBox one in taken) if (box.Meets(one)) return false;
        return true;
    }
}

internal struct ChatLine
{
    internal bool Mine;
    internal string Text, Time;
    // 0 for words.
    internal int Expression;
}

// One message with where it lies, measured from the top of the conversation.
internal class ChatPiece
{
    internal float Y, High;
    internal bool Mine;
    internal int Expression;
    // The time above it, empty if it came with the one before.
    internal string Time = "";
    internal PanelBox Head, Bubble;
    internal readonly List<string> Lines = new List<string>();

    internal float Bottom => Y + High;
}

internal static class ChatTalkLayout
{
    internal const float Gap = 13f, Above = 6f, Below = 12f, Side = 16f, Rise = 9f, Rim = 3f;

    // wide: of one letter. Returns how high all of it is.
    internal static float Lay(List<ChatLine> lines, ChatSize size, float width, DateTime today, Func<char, float> wide, List<ChatPiece> into)
    {
        into.Clear();
        float y = Above, side = size.Beside + 11f + Rim, most = Math.Max(size.Words * 3f, (width - side) * .88f - 2f * Side);
        string before = null;
        foreach (ChatLine line in lines)
        {
            var piece = new ChatPiece { Y = y, Mine = line.Mine, Expression = line.Expression };
            float top = 0f;
            if (FriendChatRules.Apart(before, line.Time))
            {
                piece.Time = FriendChatRules.Time(line.Time, today);
                top = size.Say * 2f;
            }
            if (!string.IsNullOrEmpty(line.Time)) before = line.Time;
            float w, h;
            if (line.Expression != 0) w = h = size.Picture;
            else
            {
                FriendChatRules.Wrap(line.Text, most, wide, piece.Lines);
                if (piece.Lines.Count == 0) piece.Lines.Add("");
                float longest = size.Words * .5f;
                foreach (string row in piece.Lines)
                {
                    float sum = 0f;
                    foreach (char letter in row) sum += wide(letter);
                    longest = Math.Max(longest, sum);
                }
                w = longest + 2f * Side;
                h = piece.Lines.Count * size.Line + 2f * Rise;
            }
            piece.Head = new PanelBox(line.Mine ? width - Rim - size.Beside : Rim, top, size.Beside, size.Beside);
            piece.Bubble = new PanelBox(line.Mine ? width - side - w : side, top + (line.Expression != 0 ? 0f : Rim), w, h);
            piece.High = Math.Max(piece.Head.Bottom, piece.Bubble.Bottom) + Rim;
            y += piece.High + Gap;
            into.Add(piece);
        }
        return into.Count == 0 ? 0f : y - Gap + Below;
    }

    // The first one that can be seen at this height.
    internal static int First<T>(List<T> pieces, float at) where T : ChatPiece
    {
        int low = 0, high = pieces.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (pieces[middle].Bottom <= at) low = middle + 1;
            else high = middle;
        }
        return low;
    }
}
