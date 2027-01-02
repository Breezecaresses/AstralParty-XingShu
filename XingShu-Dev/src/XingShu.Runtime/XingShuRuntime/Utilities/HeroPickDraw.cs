using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XingShuRuntime.Utilities;

// The colors that are not those of the player panel or of the statistics.
internal static class PickInk
{
    internal const int Mint = 0x1FB886, MintSoft = 0x92F7CE, Sky = 0x2AA0EC, SkySoft = 0x9BD9FF, Amber = 0xF27A1A, AmberSoft = 0xFFE5A6;
    internal const int Alarm = PanelInk.Attack, AlarmSoft = 0xFFD4D8, AlarmDeep = 0x8E1420, OnLit = 0x2A1B00;
    internal const int Quiet = 0x6A6482, Card = 0x3B3552, Live = 0x1C73E0, Other = 0xD64D24;
    // By the letter of the group, as in a match.
    internal static readonly int[] Group = { 0x0E9C96, 0xC2459B, 0xC98317, 0x5866D6 };
    // The same as a thin line on the board, where they have to be lighter.
    internal static readonly int[] GroupLine = { 0x19B8AE, 0xEE5A9E, 0xFFB52E, 0x7C8BFF };

    internal static int Level(int score) => score >= 90 ? Mint : score >= 80 ? Sky : Amber;

    internal static int Soft(int score) => score >= 90 ? MintSoft : score >= 80 ? SkySoft : AmberSoft;
}

// How large everything is. A finger needs more room than a mouse, and a phone shows a unit much
// smaller than a monitor does. Y: from the upper edge of the plate, Most: how wide a number may be.
internal sealed class PickSize
{
    internal float Wide, Long, Tight, Tall, Label, LabelHigh, Score, ScoreY, ScoreMost, Level, LevelY, RuleY, Caption, CaptionY, Rate, RateY, RateMost;
    // The red one.
    internal float RedWide, RedLong, RedTall, RedLabel, RedLabelHigh, RedScore, RedScoreY, RedScoreMost, RedLevel, RedLevelY, RedRuleY, RedCaption, RedCaptionY, RedRate, RedRateY, RedRateMost;
    internal float Star, StarAlone, ChipWide, ChipWords, Ribbon, RibbonWords, RibbonStep, RibbonSeat, Tag, TagHigh, Clamp, ClampWords, ClampStep;
    // How far around something small a finger may land.
    internal float Finger;

    internal static readonly PickSize Desk = new PickSize
    {
        Wide = 62f, Long = 84f, Tight = 76f, Tall = PickColumn.Tall, Label = 22f, LabelHigh = 29f, Score = 38f, ScoreY = 40f, ScoreMost = 48f,
        Level = 22f, LevelY = 69f, RuleY = 85f, Caption = 22f, CaptionY = 101f, Rate = 25f, RateY = 125f, RateMost = 49f,
        RedWide = 70f, RedLong = 84f, RedTall = 152f, RedLabel = 23f, RedLabelHigh = 33f, RedScore = 40f, RedScoreY = 44f, RedScoreMost = 49f,
        RedLevel = 22f, RedLevelY = 74f, RedRuleY = 90f, RedCaption = 22f, RedCaptionY = 107f, RedRate = 26f, RedRateY = 132f, RedRateMost = 48f,
        Star = 13f, StarAlone = 17f, ChipWide = 58f, ChipWords = 22f, Ribbon = 44f, RibbonWords = 24f, RibbonStep = 24.5f, RibbonSeat = 29f,
        Tag = 20f, TagHigh = 31f, Clamp = 42f, ClampWords = 25f, ClampStep = 27f
    };

    internal static readonly PickSize Hand = new PickSize
    {
        Wide = 80f, Long = 94f, Tight = 94f, Tall = 156f, Label = 27f, LabelHigh = 34f, Score = 47f, ScoreY = 45f, ScoreMost = 64f,
        Level = 27f, LevelY = 79f, RuleY = 97f, Caption = 26f, CaptionY = 114f, Rate = 31f, RateY = 139f, RateMost = 66f,
        RedWide = 86f, RedLong = 92f, RedTall = 164f, RedLabel = 24f, RedLabelHigh = 36f, RedScore = 48f, RedScoreY = 49f, RedScoreMost = 64f,
        RedLevel = 27f, RedLevelY = 84f, RedRuleY = 102f, RedCaption = 26f, RedCaptionY = 119f, RedRate = 31f, RedRateY = 144f, RedRateMost = 64f,
        Star = 14f, StarAlone = 24f, ChipWide = 68f, ChipWords = 25f, Ribbon = 54f, RibbonWords = 29f, RibbonStep = 29.5f, RibbonSeat = 34f,
        Tag = 22f, TagHigh = 31f, Clamp = 46f, ClampWords = 28f, ClampStep = 32f, Finger = 14f
    };

    internal static PickSize Of(bool phone) => phone ? Hand : Desk;

    // The star lies on the corner of a tab. On a phone both are larger: the star goes as far to the left
    // of the middle as it must, and the rate beside it is no wider than that allows.
    internal const float StarOut = 45f, RateByStar = 56f;

    internal static float RateIn(PickPlayer player, float most, bool phone) =>
        phone && (player.Tool == PickTool.Live || player.Tool == PickTool.Used) ? Math.Min(most, RateByStar) : most;
}

// Draws all of it with the plates, leaning labels and printed dots of the statistics.
internal static class HeroPickDraw
{
    // Tab: where the right edge of a tab is, from where the tabs begin. Larger ones grow to the left.
    private const float Line = 3f, Tab = 62f, Lowest = 572f;
    // What a plugin may write between brackets. Anything else there is meant to be read.
    private static readonly Regex Markup = new Regex("\\[/?(color|size|font|b|i|u|sup|sub|strike|align|url|img)(=[^\\[\\]]*)?\\]", RegexOptions.IgnoreCase);

    // How wide a text is: words, whether they are in the font of the digits, size.
    internal static Func<string, bool, float, float> Measure;

    // Without its markup, which takes no room.
    internal static string Plain(string words) => words == null ? "" : words.IndexOf('[') < 0 ? words : Markup.Replace(words, "");

    private static float Fit(string words, bool digits, float size, float most)
    {
        float width = Measure(words, digits, size);
        return width <= most ? size : size * most / width;
    }

    // box: with its ink line. rows: of dots along its lower edge.
    private static void Plate(StatsPart part, PanelBox box, float corner, int face, int rows = 0, int ring = -1, float line = Line)
    {
        part.Round(box, corner, PanelInk.Ink);
        if (ring >= 0)
        {
            box = box.Grow(-line);
            corner -= line;
            line = 2.2f;
            part.Round(box, corner, ring);
        }
        Face(part, box.Grow(-line), corner - line, face, rows, 6.4f);
    }

    // The same with the white edge of a sticker, for what has to be seen first.
    private static void Sticker(StatsPart part, PanelBox box, float corner, int face, int rows, float step)
    {
        part.Round(box, corner, PanelInk.Contour);
        part.Round(box.Grow(-1.8f), corner - 1.8f, PanelInk.Edge);
        part.Round(box.Grow(-4.8f), corner - 4.8f, PanelInk.Ink);
        Face(part, box.Grow(-7f), corner - 7f, face, rows, step);
    }

    private static void Face(StatsPart part, PanelBox box, float corner, int face, int rows, float step)
    {
        corner = Math.Max(2f, corner);
        part.Round(box, corner, face);
        if (rows == 0) return;
        // Half a step from row to row, and the last ones are as large as they get.
        float high = (rows + 1) * step * .5f - .5f;
        part.Dots(new PanelBox(box.X + corner * .6f, box.Bottom - high - .5f, box.W - corner * 1.2f, high), step, PanelInk.Shade(face, .76f));
    }

    private static void Label(PickPiece piece, float left, float middle, float width, float height, int face, string words, float size, int ink, float rim, bool edge = false)
    {
        var box = new PanelBox(left, middle - height * .5f, width, height);
        piece.Part.Tag(box, 6f, face, Line, edge);
        piece.Part.Text(words, false, left + width * .5f, middle, size, ink, rim, StatsAlign.Middle);
        // It leans to both sides.
        piece.Add(box.Grow(edge ? 5f : 3f));
    }

    private static void Rule(StatsPart part, float left, float right, float middle, float thick, int color) =>
        part.Round(new PanelBox(left, middle - thick * .5f, right - left, thick), thick * .5f, color);

    private static void Spot(StatsPart part, float x, float y, float radius, int color, bool over = false) =>
        (over ? part.Over : part.Under).Add(new StatsMark { Shape = StatsShape.Oval, Box = new PanelBox(x - radius, y - radius, 2f * radius, 2f * radius), Color = color });

    // One letter below the other. Returns where they end.
    private static float Down(StatsPart part, string words, float x, float y, float size, float step, int color, float rim)
    {
        foreach (char c in words)
        {
            bool thin = c == '·' || c == '-' || c == ' ';
            float high = thin ? step * .55f : step;
            if (c != ' ') part.Text(c == '-' ? "|" : c.ToString(), false, x, y + high * .5f, size, color, rim, StatsAlign.Middle);
            y += high;
        }
        return y;
    }

    // Score, level and how often somebody gives up: all three, all the time.
    internal static void Credit(PickPiece piece, PickPlayer player, PickRoom room)
    {
        PickSize size = PickSize.Of(room.Phone);
        bool asking = player.Asking;
        string level = asking ? player.Failed ? "重试" : "查询" : player.Level ?? "";
        // Three letters need more room than there is beside the numbers or the medal.
        float w = level.Length <= 2 ? size.Wide : room.Tight ? size.Tight : size.Long, m = w * .5f;
        StatsPart part = piece.Start(room.Tight || room.Phone ? Tab - w : 0f, PickColumn.Top, w, size.Tall);
        Plate(part, new PanelBox(0f, 0f, w + room.Beneath, size.Tall), 12f, PanelInk.Plate, 4);
        part.Text(level, false, m, size.LevelY, Fit(level, false, size.Level, w - 16f), asking ? PanelInk.Soft : PickInk.Soft(player.Score), 2f, StatsAlign.Middle);
        Rule(part, 10f, w - 10f, size.RuleY, 2.6f, StatsInk.Chosen);
        part.Text("拔线", false, m, size.CaptionY, size.Caption, PanelInk.Soft, 2f, StatsAlign.Middle);
        if (asking)
        {
            for (int i = 0; i < 3; i++) Spot(part, m + (i - 1) * 12f, size.ScoreY + 1f, 4f, i == player.Beat ? PanelInk.Soft : PickInk.Quiet, true);
            for (int i = 0; i < 3; i++) Spot(part, m + (i - 1) * 9f, size.RateY, 2.4f, PickInk.Quiet);
        }
        else
        {
            string score = PickWords.Number(player.Score), rate = PickWords.Percent(player.QuitRate);
            part.Text(score, true, m, size.ScoreY, Fit(score, true, size.Score, size.ScoreMost), PanelInk.Text, 3f, StatsAlign.Middle);
            part.Text(rate, true, m, size.RateY, Fit(rate, true, size.Rate, PickSize.RateIn(player, size.RateMost, room.Phone)), PanelInk.Text, 2.4f, StatsAlign.Middle);
        }
        Label(piece, m - size.Wide * .5f, 1f, size.Wide, size.LabelHigh, asking ? PickInk.Quiet : PickInk.Level(player.Score), "信誉", size.Label, PanelInk.Text, 2.4f);
    }

    // The same for somebody to look out for.
    internal static void Alarm(PickPiece piece, PickPlayer player, PickRoom room)
    {
        PickSize size = PickSize.Of(room.Phone);
        string level = player.Level ?? "", score = PickWords.Number(player.Score), rate = PickWords.Percent(player.QuitRate), label = PickWords.Reason(player);
        float w = level.Length > 2 ? size.RedLong : size.RedWide, m = w * .5f, x = room.Tight || room.Phone ? Tab + 5f - w : -3f, wide = Measure(label, false, size.RedLabel) + (room.Medal ? 18f : room.Phone && room.Waiting ? 24f : 28f);
        StatsPart part = piece.Start(x, PickColumn.Top - 4f, w, size.RedTall);
        Sticker(part, new PanelBox(0f, 0f, w + room.Beneath, size.RedTall), 15f, PickInk.Alarm, 4, 6.4f);
        part.Text(score, true, m, size.RedScoreY, Fit(score, true, size.RedScore, size.RedScoreMost), PanelInk.Text, 3.2f, StatsAlign.Middle);
        part.Text(level, false, m, size.RedLevelY, Fit(level, false, size.RedLevel, w - 18f), PickInk.AlarmSoft, 2.4f, StatsAlign.Middle);
        Rule(part, 13f, w - 13f, size.RedRuleY, 3f, PickInk.AlarmDeep);
        part.Text("拔线", false, m, size.RedCaptionY, size.RedCaption, player.TooMany ? PanelInk.Text : PickInk.AlarmSoft, 2.4f, StatsAlign.Middle);
        part.Text(rate, true, m, size.RedRateY, Fit(rate, true, size.RedRate, PickSize.RateIn(player, size.RedRateMost, room.Phone)), player.TooMany ? PanelInk.Lit : PanelInk.Text, 2.6f, StatsAlign.Middle);
        Label(piece, Math.Min(-5f, room.LabelEnd - x - wide), 0f, wide, size.RedLabelHigh, PanelInk.Lit, label, size.RedLabel, PickInk.OnLit, 0f, true);
    }

    internal static void Star(PickPiece piece, float x, float y, float radius, bool live, float finger = 0f)
    {
        float half = radius + Line, reach = radius * .78f;
        StatsPart part = piece.Start(x - half, y - half, 2f * half, 2f * half);
        Spot(part, half, half, half, PanelInk.Ink);
        Spot(part, half, half, radius, PickInk.Live);
        // Only an outline for somebody who has used it, but has not been heard from.
        if (!live) Spot(part, half, half, radius - Math.Max(2.4f, radius * .15f), PanelInk.Plate);
        part.Icon(live ? StatsIcon.Star : StatsIcon.Faint, half - reach, half - reach, 2f * reach);
        if (finger > 0f) piece.Add(new PanelBox(0f, 0f, 2f * half, 2f * half).Grow(finger));
    }

    internal static void Chip(PickPiece piece, float x, float y, string words, bool phone = false)
    {
        words ??= "";
        PickSize size = PickSize.Of(phone);
        float w = size.ChipWide;
        StatsPart part = piece.Start(x, y, w, 32f);
        Plate(part, new PanelBox(0f, 0f, w, 32f), 10f, PickInk.Other);
        if (phone) piece.Add(new PanelBox(-size.Finger, -4f, w + size.Finger, 32f + size.Finger));
        part.Text(words, false, w * .5f, 16f, Fit(words, false, size.ChipWords, w - 12f), PanelInk.Text, 1.6f, StatsAlign.Middle);
    }

    // Filled if the game says so, only a colored line if it is a guess, a gray one for somebody on
    // their own. Below it the seats of the others.
    internal static void Ribbon(PickPiece piece, float x, float y, PickPlayer player, bool phone = false)
    {
        PickSize size = PickSize.Of(phone);
        float step = size.RibbonStep, seat = size.RibbonSeat, w = size.Ribbon;
        string name = player.PartyName;
        int count = player.With.Count, color = player.Group < 0 ? PickInk.Quiet : PickInk.Group[player.Group % PickInk.Group.Length];
        // The game says YOU further down. Only the longest name with everybody else below it gets there.
        float fit = Math.Min(1f, (Lowest - y - 20f) / (name.Length * step + count * seat));
        if (phone && fit < 1f)
        {
            step *= fit;
            seat *= fit;
        }
        float letters = 11f + name.Length * step, h = letters + count * seat + 9f;
        StatsPart part = piece.Start(x, y, w, h);
        Plate(part, new PanelBox(0f, 0f, w, h), 11f, player.Sure ? color : PanelInk.Plate, 4, player.Sure ? -1 : color);
        Down(part, name, w * .5f, 11f, Math.Min(size.RibbonWords, step), step, player.Sure ? PanelInk.Text : PanelInk.Soft, player.Sure ? 2.4f : 1.6f);
        for (int i = 0; i < count; i++)
        {
            float top = letters + 2f + i * seat;
            part.Round(new PanelBox(6f, top, w - 12f, seat - 4f), 7f, PanelInk.Black);
            part.Text("P" + PickWords.Number(player.With[i]), false, w * .5f, top + (seat - 4f) * .5f, phone ? 25f : 20f, StatsInk.Seat[(player.With[i] - 1) & 3], 0f, StatsAlign.Middle);
        }
    }

    // The same for a room in which the players stand below each other: it goes from the first of them to
    // the last, with an arm to each. ys: the middle of every card, ends: how far the arms go. words: there is
    // room for the name. finger: how far beside it one may tap as well.
    internal static void Team(PickPiece piece, string name, int group, bool sure, IList<int> seats, float left, float wide, float beyond, bool words, float[] ys, float[] ends, bool phone = false, float finger = 0f)
    {
        const float arm = 13f, thin = 7f;
        PickSize size = PickSize.Of(phone);
        int color = group < 0 ? PickInk.Quiet : PickInk.Group[group % PickInk.Group.Length];
        float first = ys[seats[0]], last = ys[seats[seats.Count - 1]], step = Math.Min(size.ClampStep, (phone ? 128f : 118f) / Math.Max(1, name.Length));
        float high = Math.Max(last - first + 2f * beyond, words ? name.Length * step + 24f : 0f), top = (first + last - high) * .5f;
        StatsPart part = piece.Start(left, top, wide, high);
        for (int layer = 0; layer < 2; layer++)
            foreach (int seat in seats)
            {
                float thick = layer == 0 ? arm : thin, y = ys[seat] - top;
                part.Round(new PanelBox(wide * .5f, y - thick * .5f, ends[seat] + 9f - left - wide * .5f, thick), 2f, layer == 0 ? PanelInk.Ink : color);
            }
        bool filled = sure || !words;
        Plate(part, new PanelBox(0f, 0f, wide, high), Math.Min(11f, wide * .5f), filled ? color : PanelInk.Plate, words ? 4 : 0, filled ? -1 : color);
        if (words) Down(part, name, wide * .5f, (high - name.Length * step) * .5f, Math.Min(size.ClampWords, step), step, PanelInk.Text, sure ? 2.4f : 1.8f);
        if (finger > 0f) piece.Add(new PanelBox(-finger, 0f, wide + finger, high));
    }

    // As much of it as there is room for.
    internal static void Tag(PickPiece piece, float x, float y, float most, PickTag tag, float size = 20f, float height = 31f, float finger = 0f)
    {
        const float pad = 11f;
        string words = tag.Words ?? "", plain = Plain(words);
        float room = most - 2f * pad;
        if (Measure(plain, false, size) > room)
        {
            int length = 1, longest = plain.Length;
            while (length < longest)
            {
                int middle = (length + longest + 1) / 2;
                if (Measure(plain.Substring(0, middle) + "…", false, size) > room) longest = middle - 1;
                else length = middle;
            }
            words = plain = plain.Substring(0, length) + "…";
        }
        float w = Measure(plain, false, size) + 2f * pad;
        StatsPart part = piece.Start(x, y, w, height);
        Plate(part, new PanelBox(0f, 0f, w, height), height * .5f, tag.Face, 0, -1, 2.8f);
        part.Text(words, false, pad, height * .5f, size, tag.Ink, 0f);
        if (finger > 0f) piece.Add(new PanelBox(-2f, -finger * .5f, w + 4f, height + finger));
    }

    // At the top of the screen for a moment: who to look out for, and what one can do.
    // low: there is less room for it, on a phone.
    internal static void Notice(PickPiece piece, string title, string line, bool phone = false, bool low = false)
    {
        float large = phone ? 33f : 28f, small = phone ? 27f : 22f, high = low ? 74f : phone ? 90f : 84f, left = phone ? 86f : 78f, side = low ? 50f : phone ? 56f : 50f;
        float w = Math.Max(Measure(title, false, large), Measure(line, false, small)) + left + 26f;
        StatsPart part = piece.Start(0f, 0f, w, high);
        Sticker(part, new PanelBox(0f, 0f, w, high), 17f, PickInk.Alarm, 2, 11f);
        part.Icon(StatsIcon.Warning, 19f, low ? 11f : 16f, side);
        part.Text(title, false, left, low ? 26f : phone ? 32f : 31f, large, PanelInk.Text, 2.8f);
        part.Text(line, false, left, low ? 56f : phone ? 65f : 60f, small, PickInk.AlarmSoft, 2f);
    }

    // What a plugin says about the whole room.
    internal static void Banner(PickPiece piece, PickTag tag, bool phone = false)
    {
        const float most = 1100f;
        Tag(piece, 0f, 0f, most, tag, Math.Max(20f, Fit(Plain(tag.Words), false, phone ? 29f : 24f, most - 22f)), PickStage.HighOf(phone));
    }

    // Keeps the banners when they have gone.
    internal static void Mail(PickPiece piece, int count, bool phone = false)
    {
        float side = PickStage.ButtonOf(phone), k = side / PickStage.Button;
        StatsPart part = piece.Start(0f, 0f, side, side);
        Spot(part, 30f * k, 30f * k, 30f * k, PanelInk.Ink);
        Spot(part, 30f * k, 30f * k, 30f * k - 3f, PanelInk.Plate);
        part.Icon(StatsIcon.Talk, 11f * k, 13f * k, 38f * k);
        Spot(part, 50f * k, 10f * k, 13.5f * k, PanelInk.Ink);
        Spot(part, 50f * k, 10f * k, 13.5f * k - 2.5f, PanelInk.Lit);
        part.Text(PickWords.Number(count), true, 50f * k, 10f * k, 17f * k, PickInk.OnLit, 0f, StatsAlign.Middle);
        piece.Add(new PanelBox(36f * k, -4f * k, 28f * k, 28f * k));
    }

    // The map, standing at the edge of the screen. beyond: from there to where the display ends.
    internal static void MapStands(PickPiece piece, string name, string mode, string level, bool left, float beyond)
    {
        const float big = 41f, small = 26f, first = 53f, second = 19f;
        mode ??= "";
        bool hard = !string.IsNullOrEmpty(level);
        // What is too long gets smaller letters, so that there is still room for the rest.
        float step = Math.Min(big, 430f / Math.Max(1, name.Length)), low = Math.Min(small, (hard ? 270f : 330f) / Math.Max(1, mode.Length));
        StatsPart part = piece.Start(0f, 0f, PickMap.Wide, 0f);
        float end = Down(part, name, first, 28f, step * .9f, step, PanelInk.Text, 3f) + 15f, chip = Down(part, mode, second, 34f, low * .885f, low, PanelInk.Soft, 0f) + 5f;
        float stop = chip;
        if (hard) stop = Down(part, level, second, chip + 5f, 22f, 25f, PanelInk.Lit, 0f) + 5f;
        float h = Math.Max(end, stop + 9f);
        Plate(part, new PanelBox(left ? -PickMap.Out - beyond : 0f, 0f, PickMap.Wide + PickMap.Out + beyond, h), 14f, PanelInk.Plate);
        // The dots end where the screen does.
        part.Dots(new PanelBox(left ? 4f : 8f, h - 19f, PickMap.Wide - 12f, 15.5f), 6.4f, PanelInk.Shade(PanelInk.Plate, .76f));
        if (hard) Plate(part, new PanelBox(4f, chip, 30f, stop - chip), 8f, PickInk.Card, 0, -1, 2.4f);
        Label(piece, 7f, 1f, 69f, 32f, PanelInk.Lit, "地图", 23f, PickInk.OnLit, 0f);
        piece.End(h);
    }

    // The same anywhere else.
    internal static void MapLies(PickPiece piece, string name, string mode, string level)
    {
        const float pad = 20f;
        mode ??= "";
        bool hard = !string.IsNullOrEmpty(level);
        float size = Math.Max(22f, Fit(name, false, 34f, 420f)), chip = hard ? Measure(level, false, 22f) + 22f : 0f;
        float second = Measure(mode, false, 23f) + (hard && mode.Length > 0 ? 12f : 0f) + chip, w = Math.Max(Math.Max(Measure(name, false, size), second), 118f) + 2f * pad;
        StatsPart part = piece.Start(0f, 0f, w, PickMap.High);
        // Dots are what takes the most to draw. A long name gets fewer rows of them.
        Plate(part, new PanelBox(0f, 0f, w, PickMap.High), 14f, PanelInk.Plate, w > 240f ? 2 : 4);
        part.Text(name, false, pad, 40f, size, PanelInk.Text, 3f);
        part.Text(mode, false, pad, 75f, 23f, PanelInk.Soft, 0f);
        if (hard)
        {
            Plate(part, new PanelBox(w - pad - chip, 60f, chip, 30f), 9f, PickInk.Card, 0, -1, 2.4f);
            part.Text(level, false, w - pad - chip * .5f, 75f, 22f, PanelInk.Lit, 0f, StatsAlign.Middle);
        }
        Label(piece, 11f, 0f, 118f, 32f, PanelInk.Lit, "当前地图", 23f, PickInk.OnLit, 0f);
    }

    // Strokes along both sides of the column of somebody to look out for. They lie under what the
    // game shows on it.
    internal static void Edges(PanelMesh mesh, float width, float height)
    {
        const float wide = 11f, step = 31f, thick = 12.7f;
        for (int side = 0; side < 2; side++)
        {
            float left = side == 0 ? 0f : width - wide;
            mesh.RoundRect(new PanelBox(left, 0f, wide, height), 0f, PickInk.Alarm);
            for (float y = wide; y + thick <= height; y += step)
                mesh.Rounded(new[] { left, y, left + wide, y - wide, left + wide, y - wide + thick, left, y + thick }, 0f, PickInk.AlarmDeep);
            mesh.RoundRect(new PanelBox(side == 0 ? wide : left - Line, 0f, Line, height), 0f, PanelInk.Ink);
        }
    }
}
