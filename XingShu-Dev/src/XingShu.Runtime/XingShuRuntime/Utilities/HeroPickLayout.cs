using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities;

// What XingShu adds to the screen on which everybody picks a character. The game has a column of
// 399 x 708 for every player there, one every 449, and hardly anything in the gap before it. So
// what there is to say about a player hangs there like the tabs of a file, always in the same
// places:
//
//   192   credit: score, level and how often somebody gives up. Red for somebody to look out for
//   below the figure of XingShu: plays with it; or a chip: plays with something else
//   below two mice: who came together. As in a match, pointing at them tells with whom
//     8   what other plugins have to say, beside the button in the corner of the column
//
// Units are those of the screen, which is 1080 high. Independent of Unity, so tests can check
// the places.

// What speaks against a player. The first one gives the red tab its label.
internal enum PickReason
{
    None, Blacklisted, Barred, LowScore, Quits
}

internal enum PickTool
{
    None, Live, Used, Other
}

// What another plugin says about a player.
internal struct PickTag
{
    // Words: may have the markup of FairyGUI. Say: for whoever points at it.
    internal string Words, Say;
    internal int Face, Ink;
}

// What a credit is made of. It starts at Base, and everything else has been added to it: below 0 for what was taken away.
internal sealed class PickParts
{
    internal int Base, Quits, Finished, Likes, Risk, Staff;
}

// All that is known about the player of one column.
internal sealed class PickPlayer
{
    // There: somebody with an account, not a bot or an empty place.
    internal bool There, Me;

    // Credit. Asking: nothing is known yet. Failed: and the last try brought no answer.
    internal bool Rated, Asking, Failed, Observed, Blacklisted, Barred;
    internal int Score, Matches, LeastScore, MostQuits;
    internal double QuitRate;
    internal string Level;
    // Null if the server did not say.
    internal PickParts Parts;
    // Why the player has blocked this one, in their own words.
    internal string Note;
    // Which of the three dots is lit while it is being asked for.
    internal int Beat;

    // Party: who they came with, null for nothing to say. Sure: the game itself says so.
    // Group: which color, below 0 for somebody on their own. With: the seats of the others, from 1 on.
    internal PersonRow Party;
    internal bool Sure;
    internal int Group;
    internal readonly List<int> With = new List<int>();

    internal PickTool Tool;
    // Short: fits on the chip. Platform: where XingShu runs, if that is known.
    internal string ToolName, ToolShort, Platform;

    internal readonly List<PickTag> Tags = new List<PickTag>();

    internal bool TooLow => Score < LeastScore;

    // Of only a few matches one given up is already a lot.
    internal bool TooMany => Matches >= 5 && QuitRate > MostQuits;

    internal PickReason Reason => !There || Me || !Rated || Asking ? PickReason.None
        : Blacklisted ? PickReason.Blacklisted : Barred ? PickReason.Barred
        : TooLow ? PickReason.LowScore : TooMany ? PickReason.Quits : PickReason.None;

    internal void Clear()
    {
        There = Me = Rated = Asking = Failed = Observed = Blacklisted = Barred = Sure = false;
        Score = Matches = LeastScore = MostQuits = Beat = Group = 0;
        QuitRate = 0.0;
        Level = Note = ToolName = ToolShort = Platform = null;
        Party = null;
        Parts = null;
        Tool = PickTool.None;
        With.Clear();
        Tags.Clear();
    }
}

// What the game itself shows in and around a column right now.
internal struct PickRoom
{
    // Details: of the character, all over the column. Medal: along its left edge, in tournaments.
    // Monsters: against them everybody has a level, at the lower left. It moves up when the
    // character has been chosen, so nothing may stand in its way in either place.
    internal bool Details, Medal, Monsters;

    // It is touched, and seen on a small screen.
    internal bool Phone;

    // The room before that, where a card lies. Beneath: how far the plate of a tab goes on below it.
    internal bool Waiting;
    internal float Beneath;

    // Where the tabs begin, from the left edge of the column. They get out of the way.
    internal float Aside => Medal ? -62f : Details || Monsters ? -50f : -36f;

    // Something at the left edge of the column that a wide tab must not cover: the numbers of the
    // character, the medal, or who asks to change places. It grows to the other side then.
    internal bool Tight => Details || Medal || Monsters || Waiting;

    // How far the label of a red tab may reach, from where the tabs begin.
    internal float LabelEnd => Waiting ? 62f : Details ? 12f - Aside : Medal ? 4f - Aside : 200f;

    internal bool Same(PickRoom other) => Details == other.Details && Medal == other.Medal && Monsters == other.Monsters && Phone == other.Phone;
}

// Something that is drawn, moves and is pointed at as a whole. Its marks count from the upper
// left corner of its box.
internal sealed class PickPiece
{
    internal readonly StatsPart Part = new StatsPart();
    // Reach: all of it that one can point at, from the corner of the box. Labels stick out of it.
    internal PanelBox Box, Reach;

    internal StatsPart Start(float x, float y, float w, float h)
    {
        Box = new PanelBox(x, y, w, h);
        Reach = new PanelBox(0f, 0f, w, h);
        return Part.Start(x, y);
    }

    // For one whose height turns out in the end.
    internal void End(float height)
    {
        Box.H = height;
        Add(new PanelBox(0f, 0f, Box.W, height));
    }

    internal void Add(PanelBox box)
    {
        float x = Math.Min(Reach.X, box.X), y = Math.Min(Reach.Y, box.Y);
        Reach = new PanelBox(x, y, Math.Max(Reach.Right, box.Right) - x, Math.Max(Reach.Bottom, box.Bottom) - y);
    }

    internal void Clear() => Part.Start();
}

// The pieces of one column.
internal sealed class PickColumn
{
    internal const int Credit = 0, Star = 1, Chip = 2, Team = 3, FirstTag = 4, SecondTag = 5, Slots = 6;
    internal const float Width = 399f, Height = 708f, Top = 192f, Tall = 146f, Party = Top + 163f;
    internal const float TagX = 74f, TagTop = 8f, TagStep = 36f, TagWidth = 126f;

    internal readonly PickPiece[] Pieces = new PickPiece[Slots];

    // All of its tabs together, with what sticks out of them, from the edge of the column. Empty
    // if there are none.
    internal PanelBox Tabs { get; private set; }

    internal PickColumn()
    {
        for (int i = 0; i < Slots; i++) Pieces[i] = new PickPiece();
    }

    // Tabs count from PickRoom.Aside, tags from the edge of the column.
    internal static bool IsTab(int slot) => slot < FirstTag;

    internal void Lay(PickPlayer player, PickRoom room)
    {
        foreach (PickPiece piece in Pieces) piece.Clear();
        Tabs = default;
        if (!player.There) return;
        PickSize size = PickSize.Of(room.Phone);
        float next = Top;
        if (player.Rated)
        {
            if (player.Reason != PickReason.None) HeroPickDraw.Alarm(Pieces[Credit], player, room);
            else HeroPickDraw.Credit(Pieces[Credit], player, room);
            // Also while nothing is known, so that nothing jumps when the answer comes.
            next = Top + size.Tall + 8f;
        }
        if (player.Tool == PickTool.Other)
        {
            // Hangs on the tab, or takes its place.
            float y = player.Rated ? Top + size.Tall + 1f : Top - 3f;
            HeroPickDraw.Chip(Pieces[Chip], 60f - size.ChipWide, y, player.ToolShort, room.Phone);
            next = y + 40f;
        }
        else if (player.Tool != PickTool.None)
        {
            HeroPickDraw.Star(Pieces[Star], size.SignX, next + size.Figure * .5f, player.Tool == PickTool.Live, room.Phone);
            next += size.Figure + PickSize.Between;
        }
        if (player.Party != null) HeroPickDraw.Mice(Pieces[Team], size.SignX, next, player.Group, player.Sure, room.Phone);
        Tabs = Around(room.Aside);
        // The details have the whole column.
        if (room.Details) return;
        // Beside the medal there is less room before the stamp.
        float aside = room.Medal ? 18f : 0f, x = TagX + aside, most = TagWidth - aside;
        int count = player.Tags.Count;
        if (count > 0) HeroPickDraw.Tag(Pieces[FirstTag], x, TagTop, most, player.Tags[0], size.Tag, size.TagHigh, size.Finger);
        if (count == 2) HeroPickDraw.Tag(Pieces[SecondTag], x, TagTop + TagStep, most, player.Tags[1], size.Tag, size.TagHigh, size.Finger);
        else if (count > 2)
            HeroPickDraw.Tag(Pieces[SecondTag], x, TagTop + TagStep, most, new PickTag { Words = "还有 " + (count - 1) + " 个", Face = PanelInk.Plate, Ink = PanelInk.Soft }, size.Tag, size.TagHigh, size.Finger);
    }

    private PanelBox Around(float aside)
    {
        PanelBox all = default;
        for (int slot = 0; slot < FirstTag; slot++)
        {
            PickPiece piece = Pieces[slot];
            if (piece.Part.Empty) continue;
            float x = aside + piece.Box.X + piece.Reach.X, y = piece.Box.Y + piece.Reach.Y, right = x + piece.Reach.W, bottom = y + piece.Reach.H;
            if (all.H > 0f)
            {
                x = Math.Min(x, all.X);
                y = Math.Min(y, all.Y);
                right = Math.Max(right, all.Right);
                bottom = Math.Max(bottom, all.Bottom);
            }
            all = new PanelBox(x, y, right - x, bottom - y);
        }
        return all;
    }
}

// The plate with the name of the map. At the edge of the screen it stands there like another tab,
// everywhere else it lies.
internal static class PickMap
{
    // Wide: standing, what can be seen of it. Out: how far it goes on, so that it looks fastened.
    internal const float Wide = 83f, Out = 24f, High = 102f, Margin = 12f;
    // The button that confirms begins at 765.
    internal const float Deepest = 752f;
    // Near: as a share of the way from one edge to the other.
    private const float Near = .07f, Highest = 110f, Range = 510f, Lowest = 620f;

    // Whether letters can stand below each other. That is for Chinese and the like.
    internal static bool CanStand(string name)
    {
        int letters = 0;
        foreach (char c in name) if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') letters++;
        return letters <= 2 && name.Length <= 12;
    }

    // 1 at the right, -1 at the left edge, 0 for lying. x: of the way from one edge to the other.
    // room: beside the first column, in units of the plate.
    internal static int Side(string name, float x, float room)
    {
        if (!CanStand(name)) return 0;
        return x >= 1f - Near ? 1 : x <= Near && room >= Wide + 8f ? -1 : 0;
    }

    // The nearest place at which it lies.
    internal static float Inside(float x) => PanelGrid.Clamp(x, Near + .005f, 1f - Near - .005f);

    // On a screen that is less wide the game puts its columns further down, and all of this goes
    // with them.
    internal static float Lower(float screen) => Math.Max(0f, (screen - 1080f) * .5f);

    // Both ways between the place of a standing plate and the number that is saved for it.
    internal static float Top(float y, float height, float lower) => lower + PanelGrid.Clamp(Highest + y * Range, Highest, Math.Max(Highest, Lowest - height));

    internal static float FromTop(float top, float lower) => PanelGrid.Clamp((top - lower - Highest) / Range, 0f, 1f);

    // Lying it must not cover any of the tabs, whatever has been saved for it. It goes past them on
    // the nearest way, but never down: below them are more parts of the game. tabs: empty for a
    // column without any. Where it is, if there is no such place on the screen.
    internal static PanelBox Clear(PanelBox plate, PanelBox[] tabs, float width)
    {
        const float gap = 6f;
        if (Free(plate, tabs)) return plate;
        PanelBox best = plate;
        float least = float.MaxValue;
        foreach (PanelBox box in tabs)
        {
            if (box.H <= 0f) continue;
            for (int way = 0; way < 3; way++)
            {
                PanelBox there = way == 0 ? new PanelBox(plate.X, box.Y - gap - plate.H, plate.W, plate.H)
                    : new PanelBox(way == 1 ? box.Right + gap : box.X - gap - plate.W, plate.Y, plate.W, plate.H);
                float far = Math.Abs(there.X - plate.X) + Math.Abs(there.Y - plate.Y);
                if (far >= least || there.X < Margin || there.Right > width - Margin || there.Y < Margin || !Free(there, tabs)) continue;
                least = far;
                best = there;
            }
        }
        return best;
    }

    private static bool Free(PanelBox plate, PanelBox[] tabs)
    {
        foreach (PanelBox box in tabs) if (box.H > 0f && plate.Meets(box)) return false;
        return true;
    }

    // The floating ball may rest at the same edge. Whatever hangs there goes below it then, or
    // above it if there is no room below. ball: empty if it is somewhere else.
    internal static float Past(float top, float height, PanelBox ball, float lower)
    {
        if (ball.H <= 0f || top >= ball.Bottom + Margin || top + height <= ball.Y - Margin) return top;
        float below = ball.Bottom + Margin;
        return below + height <= Deepest + lower ? below : Math.Max(Margin, ball.Y - Margin - height);
    }
}

// What concerns the whole room: for a moment in rows at the top of the screen, and then in a round
// button at its right edge.
internal static class PickStage
{
    internal const float Top = 14f, Step = 62f, High = 52f, Button = 60f;

    // The same for fingers.
    internal static float HighOf(bool phone) => phone ? 54f : High;

    internal static float ButtonOf(bool phone) => phone ? 82f : Button;

    // notice: the one about players to look out for is there as well, above all others.
    internal static float Row(bool notice, int row, bool phone = false) => Top + (notice ? phone ? 98f : 94f : 0f) + row * (phone ? 60f : Step);

    // Whether a row ends above the tabs. One that does not waits until the others have gone.
    internal static bool Fits(float y, float lower, bool phone = false) => y + HighOf(phone) <= PickColumn.Top - 26f + lower;

    // plate: the one with the map, empty if there is none. The button is below it if it stands at
    // the same edge, and out of its way if it lies there.
    internal static PanelBox Mail(float right, PanelBox plate, PanelBox ball, float lower, bool phone = false)
    {
        float button = ButtonOf(phone), top = lower + 206f;
        if (plate.H > 0f && plate.Right >= right - 1f) top = plate.Bottom + PickMap.Margin;
        else if (plate.Right > right - button - 14f - PickMap.Margin) top = PickMap.Past(top, button, plate, lower);
        return new PanelBox(right - button - 14f, PickMap.Past(top, button, ball, lower), button, button);
    }
}

// How everything moves. Times are in seconds of the real clock.
internal static class PickMove
{
    // One column after the other comes in from the right. Push: what the pointer rests on goes
    // that much further out.
    internal const float Slide = .34f, Far = 44f, First = .08f, Next = .07f, Push = 5f;
    private const float Swing = 1.4f, Beat = .26f;

    // Of the way that is left: 1 at first, below 0 for a moment because it goes a little too
    // far, and 0 in the end.
    internal static float Left(float since, float seconds)
    {
        if (!(since > 0f)) return 1f;
        if (since >= seconds) return 0f;
        float left = since / seconds - 1f;
        return -left * left * ((Swing + 1f) * left + Swing);
    }

    // A little larger, twice, so that somebody looks there. Does it still?
    internal const float Popping = 2f * Beat;

    internal static bool Pops(float since) => since > 0f && since < Popping;

    internal static float Pop(float since) => Pops(since) ? 1f + .14f * (float)Math.Abs(Math.Sin(since / Beat * Math.PI)) : 1f;

    // For something that is always on its way to a goal that may change.
    internal static float Near(float now, float goal, float seconds, float near = .3f) =>
        Math.Abs(goal - now) <= near ? goal : now + (goal - now) * (1f - (float)Math.Exp(-18.0 * seconds));
}

// Something that is shown for a moment, and then goes to where it can be found later on.
internal sealed class PickVisit
{
    internal const float Usual = 6f, Coming = .32f, Going = .42f;

    private float _at, _stay;
    private bool _goes;

    internal bool There { get; private set; }

    // Again while it is there: it only stays for longer.
    internal void Start(float stay = Usual)
    {
        if (!There || _goes) _at = 0f;
        There = true;
        _goes = false;
        _stay = _at + stay;
    }

    internal void Leave()
    {
        if (!There || _goes) return;
        _goes = true;
        _at = 0f;
    }

    internal void End() => There = _goes = false;

    // waits: somebody is reading it. True for the step with which it has gone.
    internal bool Step(float seconds, bool waits)
    {
        if (!There) return false;
        if (!_goes)
        {
            if (!waits || _at < Coming) _at += seconds;
            if (_at >= _stay) Leave();
            return false;
        }
        _at += seconds;
        if (_at < Going) return false;
        End();
        return true;
    }

    // How much of the way in is left, and how much of the way out it has behind it.
    internal float Above => There && !_goes ? PickMove.Left(_at, Coming) : 0f;

    internal float Gone => _goes ? Math.Min(1f, _at / Going) * Math.Min(1f, _at / Going) : 0f;
}

// What is said next to something the pointer rests on.
internal sealed class PickSay
{
    internal string Title, Body, Small;
    internal int Ink;
    // Always as wide as PickTip.Wide, whatever it says: something at the right edge has to know that before.
    // The others are as wide as they need to be, but no wider than up to the tabs of the next player.
    internal bool Wide;

    // Instead of words, for what we know ourselves.
    internal PersonSay Person;

    internal string Key => Person != null ? Person.Key : Title + "\n" + Body + "\n" + Small + "\n" + Ink;
}

// What a tap on a phone opens: everything about a player at once, so that nobody has to hit the
// small signs one by one. Or what plugins have said about the room, a line for each.
internal sealed class PickNote
{
    internal PersonSay Person;
    internal PickSay Lines;
    private int _cut;

    internal bool Empty => Person != null ? Person.Empty : string.IsNullOrEmpty(Lines?.Title);

    // For a screen on which it does not fit: a number instead of the last lines. False if only one is left.
    internal bool Shorten()
    {
        string[] lines = Lines?.Body?.Split('\n');
        int whole = lines == null ? 0 : _cut > 0 ? lines.Length - 1 : lines.Length;
        if (whole <= 1) return false;
        _cut++;
        Lines.Body = string.Join("\n", lines, 0, whole - 1) + "\n还有 " + _cut.ToString(CultureInfo.InvariantCulture) + " 条";
        return true;
    }

    internal string Key => Person != null ? Person.Key : Lines?.Key;
}

internal static class PickWords
{
    // All about somebody, and what can be done. removes: the player is the host.
    internal static PersonSay Person(PickPlayer player, bool removes)
    {
        PersonSay say = Credit(player);
        if (say.Rated && !player.Me)
        {
            if (!player.Blacklisted) say.Deeds.Add(PersonDeed.Like);
            say.Deeds.Add(player.Blacklisted ? PersonDeed.Free : PersonDeed.Block);
            say.Deeds.Add(PersonDeed.Report);
            if (removes) say.Deeds.Add(PersonDeed.Remove);
        }
        if (player.Tool != PickTool.None) say.Rows.Add(Tool(player));
        if (player.Party != null) say.Rows.Add(player.Party);
        say.Tags.AddRange(player.Tags);
        return say;
    }

    private static PersonSay Only(PersonRow row)
    {
        var say = new PersonSay();
        if (row != null) say.Rows.Add(row);
        return say;
    }

    // What is said about one piece while the pointer rests on it.
    internal static PickSay About(PickPlayer player, int slot)
    {
        PersonSay say = slot == PickColumn.Credit ? Credit(player) : slot == PickColumn.Team ? Only(player.Party)
            : slot == PickColumn.Star || slot == PickColumn.Chip ? Only(Tool(player)) : null;
        return say == null ? Tag(player, slot) : new PickSay { Person = say };
    }

    private static PickSay One(PickTag tag) => new PickSay
    {
        Title = HeroPickDraw.Plain(tag.Words), Ink = PanelInk.Text,
        Body = string.IsNullOrEmpty(tag.Say) ? "这块小牌是别的插件显示的" : HeroPickDraw.Plain(tag.Say)
    };

    internal static string Label(PickReason reason) =>
        reason == PickReason.Blacklisted ? "已拉黑" : reason == PickReason.Barred ? "车队受限" : reason == PickReason.LowScore ? "低信誉" : "常拔线";

    // On the tab itself. A score that is called good and still is too low for one says so.
    internal static string Reason(PickPlayer player) =>
        player.Reason == PickReason.LowScore && player.Score >= 80 ? "低于" + Number(player.LeastScore) : Label(player.Reason);

    internal static string Percent(double rate) => Number((int)Math.Round(Math.Max(0.0, Math.Min(100.0, rate)))) + "%";

    internal static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    // What the host has set to go by itself. Whoever is not red stays, and so do friends and the own squad, unless the player
    // has blocked them. Below: the score for it, 0 for that of the red ones. Null for whoever stays, or else the reason.
    internal static string Removed(PickPlayer player, int below, bool near)
    {
        if (!player.Rated || player.Asking || player.Me) return null;
        if (player.Blacklisted) return Blocked(player);
        if (near) return null;
        if (player.Barred) return "被限制进车队";
        if (player.Score < (below > 0 ? Math.Min(below, player.LeastScore) : player.LeastScore)) return "信誉 " + Number(player.Score) + " 分";
        return player.TooMany ? "拔线率 " + Percent(player.QuitRate) : null;
    }

    private static string Blocked(PickPlayer player) => "你拉黑过这名玩家" + (string.IsNullOrEmpty(player.Note) ? "" : "：" + player.Note);

    internal static string Signed(int number) => number > 0 ? "+" + Number(number) : number < 0 ? "−" + Number(-number) : "0";

    // Everything that speaks against a player, a line for each.
    internal static List<string> Against(PickPlayer player)
    {
        var lines = new List<string>();
        if (player.Me || player.Asking) return lines;
        if (player.Blacklisted) lines.Add(Blocked(player));
        if (player.Barred) lines.Add("这名玩家被限制进车队");
        if (player.TooLow) lines.Add("低于设定的 " + Number(player.LeastScore) + " 分");
        if (player.TooMany) lines.Add("拔线率 " + Percent(player.QuitRate) + "，超过设定的 " + Number(player.MostQuits) + "%");
        return lines;
    }

    // The score, and below it in a few words each what is behind it.
    internal static PersonSay Credit(PickPlayer player)
    {
        var say = new PersonSay
        {
            Rated = player.Rated, Asking = player.Asking, Failed = player.Failed, Alarm = player.Reason != PickReason.None, TooMany = player.TooMany && !player.Me,
            Score = player.Score, Matches = player.Matches, Level = player.Level, Rate = Percent(player.QuitRate)
        };
        if (!player.Rated || player.Asking) return say;
        if (!player.Me)
        {
            if (player.Blacklisted) say.Marks.Add("拉黑过" + (string.IsNullOrEmpty(player.Note) ? "" : "：" + HeroPickDraw.OneLine(player.Note)));
            if (player.Barred) say.Marks.Add("被限制进车队");
            if (player.Parts != null)
            {
                if (player.Parts.Quits < 0) say.Marks.Add("拔线 " + Number(player.Parts.Quits));
                if (player.Parts.Risk < 0) say.Marks.Add("社区风险 " + Number(player.Parts.Risk));
                if (player.Parts.Staff < 0) say.Marks.Add("管理员 " + Number(player.Parts.Staff));
            }
            // Only if nothing else says why it is red. The score and the rate are right above.
            if (say.Marks.Count == 0 && player.TooLow) say.Marks.Add("低于 " + Number(player.LeastScore) + " 分");
            if (say.Marks.Count == 0 && player.TooMany) say.Marks.Add("拔线超过 " + Number(player.MostQuits) + "%");
        }
        // A good score says so in place of its word already.
        if (player.Observed) say.Marks.Add(player.Level == "观察期" ? "局数少" : "局数少，观察期");
        return say;
    }

    internal static PersonRow Tool(PickPlayer player) => player.Tool == PickTool.Other ? PersonRow.Tool(player.ToolName) : PersonRow.Star(player.Tool == PickTool.Live, player.Platform);

    internal static PickSay Tag(PickPlayer player, int slot)
    {
        int first = slot - PickColumn.FirstTag;
        if (first > 0 && player.Tags.Count > 2)
        {
            var rest = new List<string>();
            for (int i = first; i < player.Tags.Count; i++) rest.Add(HeroPickDraw.Plain(player.Tags[i].Words));
            return new PickSay { Title = "还有这些", Ink = PanelInk.Text, Body = string.Join("\n", rest.ToArray()) };
        }
        if (first >= player.Tags.Count) return new PickSay();
        return One(player.Tags[first]);
    }

    internal static PickSay Map(string name, string mode, string level) => new PickSay
    {
        Title = "当前地图", Ink = PanelInk.Lit, Wide = true, Body = name + (string.IsNullOrEmpty(mode) ? "" : "，" + mode) + (string.IsNullOrEmpty(level) ? "" : "，" + level),
        Small = PickMap.CanStand(name) ? "按住可以拖动\n放到屏幕边是竖排，拖到里面是横排" : "按住可以拖动"
    };

    // What plugins have said about the room. Numbers tell where the next one begins.
    internal static PickSay Mail(List<string> words)
    {
        var lines = new List<string>();
        for (int i = 0; i < words.Count; i++) lines.Add(words.Count > 1 ? Number(i + 1) + ". " + words[i] : words[i]);
        return new PickSay { Title = "插件消息", Ink = PanelInk.Text, Wide = true, Body = string.Join("\n", lines.ToArray()), Small = "点一下再显示一次" };
    }

    internal static PickNote MailNote(List<string> words)
    {
        PickSay say = Mail(words);
        say.Small = null;
        return new PickNote { Lines = say };
    }

    // Whether there is something new in what a plugin says. Numbers that go on counting are not.
    internal static bool News(string before, string now)
    {
        if (before == now) return false;
        string a = HeroPickDraw.Plain(before ?? ""), b = HeroPickDraw.Plain(now ?? "");
        int i = 0, k = 0;
        while (true)
        {
            while (i < a.Length && Counts(a[i])) i++;
            while (k < b.Length && Counts(b[k])) k++;
            if (i >= a.Length || k >= b.Length) return i < a.Length || k < b.Length;
            if (a[i++] != b[k++]) return true;
        }
    }

    private static bool Counts(char c) => c >= '0' && c <= '9' || c == '.' || c == ':' || c == ' ';

    // What is said about players to look out for as soon as they are known. False if there are none.
    internal static bool Alarm(IList<PickPlayer> players, out string title, out string line) =>
        Alarm(players, seat => "P" + Number(seat), "", out title, out line);

    // name: of a place, from 1 on. more: what else can be done about somebody.
    internal static bool Alarm(IList<PickPlayer> players, Func<int, string> name, string more, out string title, out string line)
    {
        PickPlayer first = null;
        string all = "";
        int count = 0, seat = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].Reason == PickReason.None) continue;
            if (count++ == 0)
            {
                first = players[i];
                seat = i + 1;
            }
            all += (all.Length > 0 ? "，" : "") + name(i + 1) + " " + Reason(players[i]);
        }
        title = line = null;
        if (count == 0) return false;
        if (count > 1)
        {
            title = all;
            line = "点各自的红色标签看详情，可以" + more + "拉黑或反馈";
            return true;
        }
        string who = name(seat);
        title = first.Reason == PickReason.Blacklisted ? "你拉黑过 " + who
            : first.Reason == PickReason.Barred ? who + " 被限制进车队"
            : who + " 信誉 " + Number(first.Score) + " 分，" + (first.TooMany ? "拔线 " + Percent(first.QuitRate) : "低于设定的 " + Number(first.LeastScore) + " 分");
        line = "点 " + who + " 旁边的红色标签，可以" + more + (first.Blacklisted ? "解除拉黑或反馈" : "拉黑或反馈");
        return true;
    }
}
