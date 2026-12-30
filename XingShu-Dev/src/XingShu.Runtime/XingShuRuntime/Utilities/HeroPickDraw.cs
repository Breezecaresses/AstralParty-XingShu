using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XingShuRuntime.Utilities;

// The colors that are not those of the player panel or of the statistics.
internal static class PickInk
{
    internal const int Mint = 0x1FB886, MintSoft = 0x92F7CE, Sky = 0x2AA0EC, SkySoft = 0x9BD9FF, Amber = 0xF27A1A, AmberSoft = 0xFFE5A6;
    internal const int Alarm = PanelInk.Attack, AlarmSoft = 0xFFD4D8, AlarmDeep = 0x8E1420, OnLit = 0x2A1B00;
    internal const int Quiet = 0x6A6482, Card = 0x3B3552, Live = 0x1C73E0, Used = 0x475C8F, Other = 0xD64D24;
    // By the letter of the group, as in a match.
    internal static readonly int[] Group = { 0x0E9C96, 0xC2459B, 0xC98317, 0x5866D6 };

    internal static int Level(int score) => score >= 90 ? Mint : score >= 80 ? Sky : Amber;

    internal static int Soft(int score) => score >= 90 ? MintSoft : score >= 80 ? SkySoft : AmberSoft;
}

// Draws all of it with the plates, leaning labels and printed dots of the statistics.
internal static class HeroPickDraw
{
    private const float Line = 3f, Wide = 62f;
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
        bool asking = player.Asking;
        string level = asking ? player.Failed ? "重试" : "查询" : player.Level ?? "";
        // Three letters need more room than there is beside the numbers or the medal.
        float w = level.Length <= 2 ? Wide : room.Tight ? 76f : 84f, m = w * .5f;
        StatsPart part = piece.Start(room.Tight ? Wide - w : 0f, PickColumn.Top, w, PickColumn.Tall);
        Plate(part, new PanelBox(0f, 0f, w + room.Beneath, PickColumn.Tall), 12f, PanelInk.Plate, 4);
        part.Text(level, false, m, 69f, Fit(level, false, 22f, w - 16f), asking ? PanelInk.Soft : PickInk.Soft(player.Score), 2f, StatsAlign.Middle);
        Rule(part, 10f, w - 10f, 85f, 2.6f, StatsInk.Chosen);
        part.Text("拔线", false, m, 101f, 22f, PanelInk.Soft, 2f, StatsAlign.Middle);
        if (asking)
        {
            for (int i = 0; i < 3; i++) Spot(part, m + (i - 1) * 12f, 41f, 4f, i == player.Beat ? PanelInk.Soft : PickInk.Quiet, true);
            for (int i = 0; i < 3; i++) Spot(part, m + (i - 1) * 9f, 125f, 2.4f, PickInk.Quiet);
        }
        else
        {
            string score = PickWords.Number(player.Score), rate = PickWords.Percent(player.QuitRate);
            part.Text(score, true, m, 40f, Fit(score, true, 38f, 48f), PanelInk.Text, 3f, StatsAlign.Middle);
            part.Text(rate, true, m, 125f, Fit(rate, true, 25f, 49f), PanelInk.Text, 2.4f, StatsAlign.Middle);
        }
        Label(piece, m - Wide * .5f, 1f, Wide, 29f, asking ? PickInk.Quiet : PickInk.Level(player.Score), "信誉", 22f, PanelInk.Text, 2.4f);
    }

    // The same for somebody to look out for.
    internal static void Alarm(PickPiece piece, PickPlayer player, PickRoom room)
    {
        string level = player.Level ?? "", score = PickWords.Number(player.Score), rate = PickWords.Percent(player.QuitRate), label = PickWords.Reason(player);
        float w = level.Length > 2 ? 84f : 70f, m = w * .5f, x = room.Tight ? 67f - w : -3f, wide = Measure(label, false, 23f) + (room.Medal ? 18f : 28f);
        StatsPart part = piece.Start(x, PickColumn.Top - 4f, w, 152f);
        Sticker(part, new PanelBox(0f, 0f, w + room.Beneath, 152f), 15f, PickInk.Alarm, 4, 6.4f);
        part.Text(score, true, m, 44f, Fit(score, true, 40f, 49f), PanelInk.Text, 3.2f, StatsAlign.Middle);
        part.Text(level, false, m, 74f, Fit(level, false, 22f, w - 18f), PickInk.AlarmSoft, 2.4f, StatsAlign.Middle);
        Rule(part, 13f, w - 13f, 90f, 3f, PickInk.AlarmDeep);
        part.Text("拔线", false, m, 107f, 22f, player.TooMany ? PanelInk.Text : PickInk.AlarmSoft, 2.4f, StatsAlign.Middle);
        part.Text(rate, true, m, 132f, Fit(rate, true, 26f, 48f), player.TooMany ? PanelInk.Lit : PanelInk.Text, 2.6f, StatsAlign.Middle);
        Label(piece, Math.Min(-5f, room.LabelEnd - x - wide), 0f, wide, 33f, PanelInk.Lit, label, 23f, PickInk.OnLit, 0f, true);
    }

    internal static void Star(PickPiece piece, float x, float y, float radius, bool live)
    {
        float half = radius + Line, reach = radius * .78f;
        StatsPart part = piece.Start(x - half, y - half, 2f * half, 2f * half);
        Spot(part, half, half, half, PanelInk.Ink);
        Spot(part, half, half, radius, live ? PickInk.Live : PickInk.Used);
        part.Icon(StatsIcon.Star, half - reach, half - reach, 2f * reach);
    }

    internal static void Chip(PickPiece piece, float x, float y, string words)
    {
        words ??= "";
        StatsPart part = piece.Start(x, y, 58f, 32f);
        Plate(part, new PanelBox(0f, 0f, 58f, 32f), 10f, PickInk.Other);
        part.Text(words, false, 29f, 16f, Fit(words, false, 22f, 46f), PanelInk.Text, 1.6f, StatsAlign.Middle);
    }

    // Filled if the game says so, only a colored line if it is a guess, a gray one for somebody on
    // their own. Below it the seats of the others.
    internal static void Ribbon(PickPiece piece, float x, float y, PickPlayer player)
    {
        const float step = 24.5f, seat = 29f;
        string name = player.PartyName;
        int count = player.With.Count, color = player.Group < 0 ? PickInk.Quiet : PickInk.Group[player.Group % PickInk.Group.Length];
        float letters = 11f + name.Length * step, h = letters + count * seat + 9f;
        StatsPart part = piece.Start(x, y, 44f, h);
        Plate(part, new PanelBox(0f, 0f, 44f, h), 11f, player.Sure ? color : PanelInk.Plate, 4, player.Sure ? -1 : color);
        Down(part, name, 22f, 11f, 24f, step, player.Sure ? PanelInk.Text : PanelInk.Soft, player.Sure ? 2.4f : 1.6f);
        for (int i = 0; i < count; i++)
        {
            float top = letters + 2f + i * seat;
            part.Round(new PanelBox(6f, top, 32f, 25f), 7f, PanelInk.Black);
            part.Text("P" + PickWords.Number(player.With[i]), false, 22f, top + 12.5f, 20f, StatsInk.Seat[(player.With[i] - 1) & 3], 0f, StatsAlign.Middle);
        }
    }

    // The same for a room in which the players stand below each other: it goes from the first of them to
    // the last, with an arm to each. ys: the middle of every card, ends: how far the arms go. words: there is
    // room for the name.
    internal static void Team(PickPiece piece, string name, int group, bool sure, IList<int> seats, float left, float wide, float beyond, bool words, float[] ys, float[] ends)
    {
        const float arm = 13f, thin = 7f, most = 27f;
        int color = group < 0 ? PickInk.Quiet : PickInk.Group[group % PickInk.Group.Length];
        float first = ys[seats[0]], last = ys[seats[seats.Count - 1]], step = Math.Min(most, 118f / Math.Max(1, name.Length));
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
        if (words) Down(part, name, wide * .5f, (high - name.Length * step) * .5f, Math.Min(25f, step), step, PanelInk.Text, sure ? 2.4f : 1.8f);
    }

    // As much of it as there is room for.
    internal static void Tag(PickPiece piece, float x, float y, float most, PickTag tag, float size = 20f, float height = 31f)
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
    }

    // At the top of the screen for a moment: who to look out for, and what one can do.
    internal static void Notice(PickPiece piece, string title, string line)
    {
        float w = Math.Max(Measure(title, false, 28f), Measure(line, false, 22f)) + 104f;
        StatsPart part = piece.Start(0f, 0f, w, 84f);
        Sticker(part, new PanelBox(0f, 0f, w, 84f), 17f, PickInk.Alarm, 2, 11f);
        part.Icon(StatsIcon.Warning, 19f, 16f, 50f);
        part.Text(title, false, 78f, 31f, 28f, PanelInk.Text, 2.8f);
        part.Text(line, false, 78f, 60f, 22f, PickInk.AlarmSoft, 2f);
    }

    // What a plugin says about the whole room.
    internal static void Banner(PickPiece piece, PickTag tag)
    {
        const float most = 1100f;
        Tag(piece, 0f, 0f, most, tag, Math.Max(20f, Fit(Plain(tag.Words), false, 24f, most - 22f)), PickStage.High);
    }

    // Keeps the banners when they have gone.
    internal static void Mail(PickPiece piece, int count)
    {
        StatsPart part = piece.Start(0f, 0f, PickStage.Button, PickStage.Button);
        Spot(part, 30f, 30f, 30f, PanelInk.Ink);
        Spot(part, 30f, 30f, 27f, PanelInk.Plate);
        part.Icon(StatsIcon.Talk, 11f, 13f, 38f);
        Spot(part, 50f, 10f, 13.5f, PanelInk.Ink);
        Spot(part, 50f, 10f, 11f, PanelInk.Lit);
        part.Text(PickWords.Number(count), true, 50f, 10f, 17f, PickInk.OnLit, 0f, StatsAlign.Middle);
        piece.Add(new PanelBox(36f, -4f, 28f, 28f));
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
