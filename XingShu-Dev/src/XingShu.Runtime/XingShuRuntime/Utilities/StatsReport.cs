using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities;

// The report after a match: the podium once more, large enough to be kept as a picture.
// Everybody has done more of something than the others, and that is written below them.
// The middle of the sheet is the origin.
internal sealed class StatsReport : StatsBoardLook
{
    internal const float Width = 1120f, High = 692f, Above = 28f, Buttons = 54f, Under = 22f;
    private const float Column = 262f, Side = 36f, Base = 446f, Pillar = 158f, Line = 6f;

    internal StatsReport(Ruler ruler) : base(ruler)
    {
    }

    // From the upper end of its title to the lower end of the buttons.
    internal static float Total => Above + High + Under + Buttons + 6f;

    private static float Left => -Width * .5f;
    private static float Top => -Total * .5f + Above;

    // What is kept as a picture: all of it but the buttons.
    internal static PanelBox Sheet => new PanelBox(Left - 10f, Top - Above - 6f, Width + 20f, High + Above + 16f);

    protected override void Lay()
    {
        StatsBoardData data = Scene.Data;
        StatsPart back = Part();
        var sheet = new PanelBox(Left, Top, Width, High);
        back.Plate(sheet, 22f);
        // Printed in the lower half only.
        back.Dots(new PanelBox(Left + 10f, Top + High - 190f, Width - 20f, 180f), 24f, StatsInk.Mix(PanelInk.Plate, PanelInk.Ink, .34f));
        Area(StatsHit.Block, sheet.Grow(6f));
        var title = new PanelBox(Left + 34f, Top - 24f, 214f, 58f);
        back.Tag(title, 11f, PanelInk.Lit, edge: true);
        Word(back, "本局战报", title.MiddleX, title.MiddleY, 34f, PanelInk.Ink, false, 0f, StatsAlign.Middle);
        Word(back, Scene.Note ?? "", Left + 276f, Top + 27f, 21f, PanelInk.Soft, true, Width - 320f);

        StatsTitle[] titles = data.Titles();
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
            if (data.Players[seat] != null) Player(seat, titles[seat], Left + Side + Column * seat);

        StatsPart foot = Part();
        Word(foot, "星枢评分 v3（满分 10）：输出、辅助（含队友增益：徽章×美工刀/喂牌A药等）、综合取最高，再按死亡扣分", 0f, Top + 661f, 16f, PanelInk.Soft, false, Width - 80f, StatsAlign.Middle);
        float x = Left + Width - 638f, y = Top + High + Under;
        Button(foot, StatsHit.Save, x, y, Scene.Keep ?? "保存图片", true);
        Button(foot, StatsHit.Numbers, x + 156f, y, Scene.Figures ? "本局称号" : "全部数字", false);
        Button(foot, StatsHit.Names, x + 312f, y, Scene.Nameless ? "显示名字" : "隐藏名字", false);
        Button(foot, StatsHit.Close, x + 494f, y, "关闭", false);
    }

    private void Button(StatsPart part, StatsHit hit, float x, float y, string words, bool first)
    {
        var box = new PanelBox(x, y, 144f, Buttons);
        int face = first ? PanelInk.Lit : PanelInk.Plate;
        part.Plate(box, 12f, Over(hit) ? StatsInk.Mix(face, PanelInk.Edge, .25f) : face);
        Word(part, words, box.MiddleX, box.MiddleY, 21f, first ? PanelInk.Ink : PanelInk.Text, !first, 0f, StatsAlign.Middle);
        Area(hit, box.Grow(5f));
    }

    private void Player(int seat, StatsTitle title, float x)
    {
        StatsPlayer player = Scene.Data.Players[seat];
        int face = StatsInk.Seat[seat], deep = StatsInk.Deep[seat];
        float middle = x + Column * .5f, bottom = Top + Base, score = (float)(player.Score ?? 0.0);
        float high = 80f + Math.Max(0f, Math.Min(10f, score)) / 10f * 100f, top = bottom - high, half = Pillar * .5f;

        StatsPart back = Part(), front = Part();
        back.Round(new PanelBox(middle - half, top, Pillar, high + 8f), 1f, PanelInk.Ink);
        back.Round(new PanelBox(middle - half + Line, top, Pillar - 2f * Line, high + 8f), 0f, face);
        back.Dots(new PanelBox(middle - half + Line, top + 24f, Pillar - 2f * Line, high - 22f), 12f, StatsInk.Mix(face, PanelInk.Ink, .5f));
        Step(back, middle, top - 19f, face, deep);

        float side = Head(126f);
        front.Head(seat, middle, top + 4f, side);
        if (player.Me) Me(front, middle - side * .5f - 26f, top - side * .82f, 1.7f);
        if (player.Mvp)
        {
            front.Icon(StatsIcon.Crown, middle - 26f, top - side - 40f, 52f, true);
            var mvp = new PanelBox(middle + 50f, top - 100f, 84f, 40f);
            front.Tag(mvp, 7f, StatsInk.Mvp, edge: true, over: true);
            Number(front, "MVP", mvp.MiddleX, mvp.MiddleY, 26f, PanelInk.Text);
        }
        // The card covers the lowest part of the pillar, so the score keeps clear of it.
        if (player.Score.HasValue)
        {
            Word(front, "评分", middle - 38f, bottom - 47f, 19f, PanelInk.Text, true, 0f, StatsAlign.Middle);
            Number(front, player.Score.Value.ToString("0.0", CultureInfo.InvariantCulture), middle + 24f, bottom - 48f, 38f, PanelInk.Text);
        }

        StatsPart card = Part();
        var box = new PanelBox(x + 8f, bottom - 6f, Column - 16f, 186f);
        card.Round(box, 14f, PanelInk.Ink);
        card.Round(box.Grow(-Line), 8f, StatsInk.Paper);
        var tag = new PanelBox(x + 27f, bottom - 22f, Column - 54f, 58f);
        card.Tag(tag, 10f, face, 5f, true);
        string name = Scene.Nameless ? player.Hero : player.Me && string.IsNullOrEmpty(player.Name) ? "我" : player.Name;
        bool titled = title.Share > 0f;
        if (Scene.Figures)
        {
            Word(card, Cut(name, 24f, tag.W - 28f), tag.MiddleX, tag.MiddleY, 24f, PanelInk.Ink, false, 0f, StatsAlign.Middle);
            Figures(card, seat, box);
            return;
        }
        Word(card, titled ? StatsBoardData.Word(title.Metric) : "并肩作战", tag.MiddleX, tag.MiddleY, 35f, PanelInk.Ink, false, 0f, StatsAlign.Middle);
        if (titled)
        {
            string what = StatsBoardData.Name(title.Metric), much = Scene.Data.Show(title.Metric, seat);
            float one = Measure(what, false, 22f), room = box.W - 34f - 48f - one, two = Math.Min(room, NumberWidth(much, 36f));
            float from = middle - (34f + 7f + one + 7f + two) * .5f;
            card.Icon(IconOf(title.Metric), from, bottom + 42f, 34f);
            Word(card, what, from + 41f, bottom + 59f, 22f, PanelInk.Text);
            Number(card, much, from + 48f + one, bottom + 59f, 36f, PanelInk.Text, room, align: StatsAlign.Left);
            string subLine = !string.IsNullOrEmpty(player.SupportSummary)
                ? "占全场 " + (int)Math.Round(title.Share * 100f) + "% · " + player.SupportSummary
                : player.Score.HasValue
                    ? "占全场 " + (int)Math.Round(title.Share * 100f) + "% · 攻" + player.OffenseScore.ToString("0.0", CultureInfo.InvariantCulture) + " 辅" + player.SupportScore.ToString("0.0", CultureInfo.InvariantCulture) + " 综" + player.BalancedScore.ToString("0.0", CultureInfo.InvariantCulture)
                    : "占全场 " + (int)Math.Round(title.Share * 100f) + "%";
            Word(card, Cut(subLine, 14f, box.W - 22f), middle, bottom + 98f, 14f, PanelInk.Soft, false, box.W - 22f, StatsAlign.Middle);
        }
        else
        {
            string subFallback = !string.IsNullOrEmpty(player.SupportSummary)
                ? player.SupportSummary
                : (Scene.Data.Known(StatsMetric.Damage, seat) ? "一起走到了最后" : "暂无数据");
            Word(card, Cut(subFallback, 17f, box.W - 22f), middle, bottom + 74f, 17f, PanelInk.Soft, false, box.W - 22f, StatsAlign.Middle);
        }

        // The name in white, and who it was played with.
        bool both = !Scene.Nameless && !string.IsNullOrEmpty(player.Hero) && player.Hero != name;
        float space = box.W - 28f, hero = both ? Math.Min(space * .5f, Measure(player.Hero, false, 20f)) + 10f : 0f;
        name = Cut(name, 20f, space - hero);
        float width = Measure(name, false, 20f), start = middle - (width + hero) * .5f;
        Word(card, name, start, bottom + 141f, 20f, PanelInk.Text, false);
        if (both) Word(card, player.Hero, start + width + 10f, bottom + 141f, 20f, PanelInk.Soft, false, hero - 10f);
    }

    private static void Step(StatsPart part, float middle, float y, int face, int deep)
    {
        const float wide = Pillar + 12f, tall = 60f;
        for (int layer = 1; layer >= 0; layer--)
        {
            var box = new PanelBox(middle - wide * .5f, y - tall * .5f + 17f * layer, wide, tall);
            part.Oval(box, PanelInk.Ink);
            part.Oval(box.Grow(-Line), layer == 1 ? deep : face);
        }
    }

    // Three by three, in the order of the table.
    private void Figures(StatsPart part, int seat, PanelBox card)
    {
        float cell = (card.W - 20f) / 3f;
        for (int i = 0; i < StatsBoardData.Count; i++)
        {
            var metric = (StatsMetric)i;
            float x = card.X + 10f + cell * (i % 3 + .5f), y = card.Y + 58f + 42f * (i / 3);
            bool best = Scene.Data.Best(metric, seat);
            Word(part, StatsBoardData.Name(metric), x, y, 14f, PanelInk.Soft, false, cell - 6f, StatsAlign.Middle);
            Number(part, Scene.Data.Show(metric, seat), x, y + 19f, 21f, best ? PanelInk.Lit : PanelInk.Text, cell - 8f);
        }
    }
}

// Asks for it, on the pages that follow the end of a match. Its right upper corner is the origin.
internal sealed class StatsReportButton : StatsBoardLook
{
    private const float Wide = 158f, Tall = 50f;
    // Of the screen, and of the buttons of the game.
    private const float Edge = 24f, Side = 6f, Apart = 14f;

    // right: where the game ends. column: the buttons it has in that corner, without a size if there are none.
    internal static PanelBox Place(float right, PanelBox column)
    {
        bool below = column.W > 0f && column.H > 0f;
        float end = below ? Math.Min(right, column.Right) - Side : right - Edge;
        return new PanelBox(end - Wide * Unit, below ? column.Bottom + Apart : Edge, Wide * Unit, Tall * Unit);
    }

    // Below what is in the way there is nothing but the background. To the left are the players, so it only goes
    // there if it does not fit below.
    internal static void MakeRoom(StepAside aside, PanelBox home, IReadOnlyList<PanelBox> taken, float width, float now)
    {
        bool first = !aside.There;
        aside.Choose(home, taken, home.X, width, false, now);
        var at = new PanelBox(home.X + aside.ToX, home.Y + aside.ToY, home.W, home.H);
        for (int i = 0; i < taken.Count; i++)
        {
            if (!at.Meets(taken[i])) continue;
            if (first) aside.Leave();
            aside.Choose(home, taken, width * .5f, width, false, now);
            return;
        }
    }

    internal StatsReportButton(Ruler ruler) : base(ruler)
    {
    }

    protected override void Lay()
    {
        StatsPart part = Part();
        var box = new PanelBox(-Wide, 0f, Wide, Tall);
        part.Plate(box, 12f, Over(StatsHit.Open) ? StatsInk.Mix(PanelInk.Lit, PanelInk.Edge, .35f) : PanelInk.Lit);
        part.Icon(StatsIcon.Crown, -Wide + 16f, 11f, 28f);
        Word(part, "本局战报", -Wide + 52f, Tall * .5f, 22f, PanelInk.Ink, false);
        Area(StatsHit.Open, box.Grow(6f));
    }
}
