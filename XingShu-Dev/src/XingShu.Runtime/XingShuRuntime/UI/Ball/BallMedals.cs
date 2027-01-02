using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>One thing to be proud of. Have and Need tell how far the player is, so that the same numbers show the progress and give the medal.</summary>
internal sealed class BallMedal
{
    internal const int Common = 1, Uncommon = 2, Legend = 3, Grand = 4;

    // The id is kept on the disk. Art is what is on it, in BallMedalArt.
    internal readonly string Id, Name, How, Art;
    internal readonly int Tier, Need;
    // Nothing is said of it before the player has it, and the large medal does not wait for it: that would take luck.
    internal readonly bool Hidden;

    private readonly Func<BallCase, int> _have;

    internal BallMedal(string id, string name, string how, int tier, string art, int need, Func<BallCase, int> have, bool hidden = false)
    {
        Id = id;
        Name = name;
        How = how;
        Tier = tier;
        Art = art;
        Need = need;
        Hidden = hidden;
        _have = have;
    }

    internal int Have(BallCase record) => Math.Min(Need, _have(record));

    internal string TierName => Tier == Grand ? "大奖章" : Tier == Legend ? "传说成就" : Tier == Uncommon ? "稀有成就" : "普通成就";
}

/// <summary>The medals of one batch of shows. All that are not hidden make the large one.</summary>
internal sealed class BallBook
{
    internal readonly string Name;
    internal readonly BallMedal[] Medals;
    internal readonly BallMedal Large;

    internal BallBook(string id, string name, string large, string art, params BallMedal[] medals)
    {
        Name = name;
        Medals = medals;
        int need = 0;
        foreach (BallMedal medal in medals)
            if (!medal.Hidden) need++;
        Large = new BallMedal(id + "-large", large, "这一批的奖章集齐，合成一枚", BallMedal.Grand, art, need, Count);
    }

    private int Count(BallCase record)
    {
        int had = 0;
        foreach (BallMedal medal in Medals)
            if (!medal.Hidden && record.Got(medal.Id) != 0) had++;
        return had;
    }
}

/// <summary>
/// All medals. New shows get a new book at the end: nothing else has to be changed, and what somebody has they keep. A medal
/// must never ask for a day that may be over when the player gets this version, so those of a date count a show seen later as well.
/// </summary>
internal static class BallMedals
{
    internal static readonly BallBook[] Books =
    {
        new BallBook("newyear", "2027 新年", "新年大奖章", "newyear-large",
            new BallMedal("first", "开门红", "看到第一个彩蛋", 1, "door", 1, c => c.Seen(Everything)),
            new BallMedal("dice", "今日手气", "看过“掷今日手气”", 1, "dice", 1, c => c.Seen("dice")),
            new BallMedal("ducks", "跟着鸭子走", "看过“鸭子列队”", 1, "ducks", 1, c => c.Seen("ducks")),
            new BallMedal("crown", "得胜归来", "过节时赢一局，看到皇冠", 1, "crown", 1, c => c.Seen("crown")),
            new BallMedal("treats", "年货齐了", "八种小动作都看过", 2, "treats", 8, c => c.Seen(Treats)),
            new BallMedal("days-3", "常来常往", "过节时有三天看到彩蛋", 2, "visits", 3, c => c.Count("day-")),
            new BallMedal("newyear-7", "七天不落", "新年七天的彩蛋都看过，补看也算", 3, "seven-days", 7, c => c.Seen(NewYear)),
            new BallMedal("midnight", "零点守岁", "过节时，零点后十分钟内看到彩蛋", 3, "midnight", 1, c => c.Count("midnight")),
            new BallMedal("rare-1", "百里挑一", "看到一个隐藏款", 2, "capsules", 1, c => c.Seen(BallCase.Rares), true),
            new BallMedal("rare-4", "深藏不露", "看到四个隐藏款", 3, "chest", 4, c => c.Seen(BallCase.Rares), true)),
        new BallBook("spring", "春节", "春节大奖章", "spring-large",
            new BallMedal("lion", "狮子迎门", "看过“春节舞狮”", 1, "lion", 1, c => c.Seen("lion")),
            new BallMedal("spring-packet", "红包拿来", "春节期间看到“云吊红包”", 1, "red-packet", 1, c => c.Count("spring-red-packet")),
            new BallMedal("spring-crown", "开年大吉", "春节期间赢一局，看到皇冠", 2, "spring-crown", 1, c => c.Count("spring-crown")),
            new BallMedal("spring-eve", "守到除夕", "除夕或初一看到彩蛋", 2, "new-years-eve", 1, c => c.Count("eve")),
            new BallMedal("spring-5", "热热闹闹", "春节期间看到五种小动作", 2, "drum", 5, SpringTreats),
            new BallMedal("spring-days", "天天拜年", "春节期间有五天看到彩蛋", 3, "greetings", 5, c => c.Count("day-202702")),
            new BallMedal("moon-rabbit", "月宫来客", "看到“月宫捣年糕”", 3, "moon-rabbit", 1, c => c.Seen("moon-rabbit"), true)),
        new BallBook("always", "常驻", "常驻大奖章", "always-large",
            new BallMedal("cake-1", "吹个蜡烛", "看过一位角色的生日蛋糕", 1, "cake", 1, c => c.Seen(Cakes)),
            new BallMedal("poke", "手痒", "看彩蛋时点一下悬浮球", 1, "poke", 1, c => c.Count("poke")),
            new BallMedal("again", "意犹未尽", "在收藏里再看一遍", 1, "replay", 1, c => c.Count("again")),
            new BallMedal("seen-10", "小有收藏", "看过 10 个彩蛋", 1, "jar", 10, c => c.Seen(Everything)),
            new BallMedal("night", "夜猫子", "凌晨两点到五点看到彩蛋", 2, "night-cat", 1, c => c.Count("night")),
            new BallMedal("dawn", "早起的鸟", "早上五点到八点看到彩蛋", 2, "rooster", 1, c => c.Count("dawn")),
            new BallMedal("cake-5", "生日常客", "看过五位角色的生日蛋糕", 2, "party-hat", 5, c => c.Seen(Cakes)),
            new BallMedal("seen-25", "收藏家", "看过 25 个彩蛋", 3, "star-dome", 25, c => c.Seen(Everything)),
            new BallMedal("cake-12", "人人有份", "看过十二位角色的生日蛋糕", 3, "tall-cake", 12, c => c.Seen(Cakes)),
            new BallMedal("rare-8", "八仙过海", "看到全部八个隐藏款", 3, "gourd", 8, c => c.Seen(BallCase.Rares), true)),
    };

    private static readonly string[] NewYear = { "year-cards", "dice", "coin-rain", "ducks", "parachute", "gift-box", "finale" };

    // These are filled on first use: the books above are made before them.
    private static string[] _treats, _cakes, _everything;

    private static string[] Treats => _treats ??= ReadTreats();

    private static string[] Cakes => _cakes ??= ReadCakes();

    private static string[] ReadTreats()
    {
        var list = new string[BallEggs.Treats.Length];
        for (int i = 0; i < BallEggs.Treats.Length; i++) list[i] = BallEggs.Treats[i].Id;
        return list;
    }

    private static string[] ReadCakes()
    {
        var list = new string[BallDays.Born.Length];
        for (int i = 0; i < BallDays.Born.Length; i++) list[i] = BallEggs.CakeOf(BallDays.Born[i]);
        return list;
    }

    /// <summary>Every show there is but the rare ones, each cake by itself.</summary>
    internal static string[] Everything
    {
        get
        {
            if (_everything != null) return _everything;
            var all = new List<string>(Cakes);
            foreach (BallEgg egg in BallEggs.Days)
                if (egg.Id != BallEggs.Cake) all.Add(egg.Id);
            all.AddRange(Treats);
            return _everything = all.ToArray();
        }
    }

    private static int SpringTreats(BallCase record)
    {
        int had = 0;
        foreach (string id in Treats) had += record.Count("spring-" + id);
        return had;
    }

    internal static BallMedal Find(string id)
    {
        foreach (BallBook book in Books)
        {
            if (book.Large.Id == id) return book.Large;
            foreach (BallMedal medal in book.Medals)
                if (medal.Id == id) return medal;
        }
        return null;
    }
}
