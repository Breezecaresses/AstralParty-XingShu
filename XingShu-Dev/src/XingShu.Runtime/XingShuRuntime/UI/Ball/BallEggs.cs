using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>One show of the ball as it stands in the collection.</summary>
internal sealed class BallEgg
{
    // As BallAlbum has it. The cake has only Cake, as it is another one for each character.
    internal readonly string Id, Name, Hint;
    // The moment to show of it, as a share of how long it is.
    internal readonly double Still;
    // The last day (20270107) on which it comes by itself, or 0 if it comes again every year.
    internal readonly int Last;
    // What becomes of it once in a blue moon, or null.
    internal readonly string Rare, RareName;
    internal readonly double RareStill;

    internal BallEgg(string id, string name, string hint, int last, double still, string rare = null, string rareName = null, double rareStill = 0)
    {
        Id = id;
        Name = name;
        Hint = hint;
        Last = last;
        Still = still;
        Rare = rare;
        RareName = rareName;
        RareStill = rareStill;
    }

    /// <summary>It does not come by itself any more, so that nobody can see it for the first time but in the collection.</summary>
    internal bool Over(int today) => Last != 0 && today > Last;
}

/// <summary>All shows of the ball, in the order of the collection.</summary>
internal static class BallEggs
{
    internal const string Cake = "birthday";

    private const string Now = "过节时随机出现";

    internal static readonly BallEgg[] Days =
    {
        new BallEgg("year-cards", "翻牌跨年", "1 月 1 日进大厅", BallDays.NewYearLast, .8), new BallEgg("dice", "掷今日手气", "1 月 2 日进大厅", BallDays.NewYearLast, .53),
        new BallEgg("coin-rain", "星币雨", "1 月 3 日进大厅", BallDays.NewYearLast, .44), new BallEgg("ducks", "鸭子列队", "1 月 4 日进大厅", BallDays.NewYearLast, .44),
        new BallEgg("parachute", "小人空降", "1 月 5 日进大厅", BallDays.NewYearLast, .62), new BallEgg("gift-box", "拆礼盒", "1 月 6 日进大厅", BallDays.NewYearLast, .35),
        new BallEgg("finale", "大结局", "1 月 7 日进大厅", BallDays.NewYearLast, .71), new BallEgg("lion", "春节舞狮", "春节期间进大厅", BallDays.SpringLast, .8),
        new BallEgg(Cake, "生日蛋糕", "角色生日当天进大厅", 0, .35), new BallEgg("crown", "赢了放皇冠", "过节时赢一局", BallDays.SpringLast, .53),
    };

    internal static readonly BallEgg[] Treats =
    {
        new BallEgg("sparkler", "仙女棒", Now, BallDays.SpringLast, .44, "phoenix", "火凤凰", .62), new BallEgg("drink", "热饮", Now, BallDays.SpringLast, .5, "steam-dragon", "蒸汽青龙", .53),
        new BallEgg("fishing", "钓鱼", Now, BallDays.SpringLast, .71, "whale", "鲸跃", .62), new BallEgg("red-packet", "云吊红包", Now, BallDays.SpringLast, .53, "paper-mech", "红包机甲", .8),
        new BallEgg("snowball", "雪球", Now, BallDays.SpringLast, .8, "one-cut", "一刀两断", .62), new BallEgg("dud", "哑炮", Now, BallDays.SpringLast, .26, "black-hole", "黑洞", .53),
        new BallEgg("oranges", "叠橘子", Now, BallDays.SpringLast, .53, "boss-cat", "墨镜大猫", .8), new BallEgg("rice-cake", "烤年糕", Now, BallDays.SpringLast, .53, "moon-rabbit", "月宫捣年糕", .62),
    };

    /// <summary>The cake of one of them.</summary>
    internal static string CakeOf(int who) => Cake + "-" + who;

    /// <summary>Whose cake it is, or 0.</summary>
    internal static int WhoseCake(string id) =>
        id != null && id.StartsWith(Cake + "-", StringComparison.Ordinal) && int.TryParse(id.Substring(Cake.Length + 1), out int who) ? who : 0;
}
