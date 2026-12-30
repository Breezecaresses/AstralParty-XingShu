using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities;

// How the statistics of a match are shown. The numbers are saved, so the order stays.
internal enum StatsBoardStyle
{
    // Four pillars. Opened, they are the head of a table.
    Podium,
    // One track, on which whoever has more is further along.
    Race,
    // Nothing until it is asked for. Then every row of the player panel gets a ribbon.
    Drawer
}

// What is counted, in the order of the table: three groups of three.
internal enum StatsMetric
{
    Damage, Actual, Kills,
    Taken, Healing, Transfer,
    Coins, Steps, Deaths
}

internal sealed class StatsPlayer
{
    internal string Name = "", Hero = "", HeadUrl;
    internal bool Me;
    // Null: not known. Least: at least this many.
    internal readonly long?[] Values = new long?[StatsBoardData.Count];
    internal readonly bool[] Least = new bool[StatsBoardData.Count];
    internal double? Score;
    internal double OffenseScore, SupportScore, BalancedScore, SupportPoints, SupportEquivAtk;
    internal string TrackLabel = "", SupportSummary = "";
    internal bool Estimated, Mvp;
}

// What a player has done more of than the others.
internal struct StatsTitle
{
    internal StatsMetric Metric;
    // Of all four together, 0 to 1. Zero: nothing to be proud of.
    internal float Share;
}

// The numbers of the four players, and everything that follows from them. By seat: an empty
// one is null. Independent of the game, so tests can check it.
internal sealed class StatsBoardData
{
    internal const int Count = 9, Seats = 4;

    private static readonly string[] Names = { "输出", "实伤", "击杀", "承伤", "治疗", "转账", "总金币", "步数", "死亡" };
    private static readonly string[] Meanings =
    {
        "打出的伤害，含溢出的部分", "实际扣除的生命，不含溢出", "击倒怪物和对手的次数", "受到的伤害", "恢复的生命，“+”表示至少",
        "替其他玩家支付的星币", "本局累计获得的星币", "本局走过的格子", "被击倒的次数"
    };
    private static readonly string[] Words = { "一骑当先", "", "所向披靡", "铜墙铁壁", "妙手回春", "慷慨解囊", "腰缠万贯", "日行千里", "" };
    // Everybody walks and earns coins, so a title for that has to be a clearer one.
    private static readonly float[] Weights = { 1.2f, 0f, 1f, 1f, 1f, 1f, .7f, .6f, 0f };

    internal readonly StatsPlayer[] Players = new StatsPlayer[Seats];
    // The statistics of the server, at the end of the match.
    internal bool Settled;

    internal static string Name(StatsMetric metric) => Names[(int)metric];
    internal static string Meaning(StatsMetric metric) => Meanings[(int)metric];
    internal static string Word(StatsMetric metric) => Words[(int)metric];

    // What it says below the table. Healing always explains its plus.
    internal string Explain(StatsMetric metric)
    {
        if (metric != StatsMetric.Healing)
            foreach (StatsPlayer player in Players)
                if (player != null && player.Least[(int)metric]) return "这一项从中途开始统计，“+”表示至少";
        return Meaning(metric);
    }

    // More of it is better. Nobody stands on a podium for having died.
    internal static bool Ranked(StatsMetric metric) => metric != StatsMetric.Deaths;

    internal long? Value(StatsMetric metric, int seat) => Players[seat]?.Values[(int)metric];

    internal bool Known(StatsMetric metric, int seat) => Value(metric, seat).HasValue;

    internal long Most(StatsMetric metric)
    {
        long most = 0;
        for (int i = 0; i < Seats; i++) most = Math.Max(most, Value(metric, i) ?? 0);
        return most;
    }

    // Several can be the best. With nothing done there is none.
    internal bool Best(StatsMetric metric, int seat)
    {
        long most = Most(metric);
        return Ranked(metric) && most > 0 && Value(metric, seat) == most;
    }

    // What the end of the scale stands for. It moves in steps, so that the pillars do not all
    // shrink a little with every point somebody makes.
    internal static long Scale(long most)
    {
        for (long power = 10; ; power *= 10)
        {
            foreach (int step in new[] { 10, 15, 20, 30, 50, 75 })
                if (power * step / 10 >= most) return power * step / 10;
            if (power > long.MaxValue / 100) return Math.Max(1, most);
        }
    }

    // 0 to 1. Whoever has no number stands at the start.
    internal float Part(StatsMetric metric, int seat)
    {
        long value = Value(metric, seat) ?? 0;
        return value <= 0 ? 0f : (float)Math.Min(1.0, value / (double)Scale(Most(metric)));
    }

    internal string Show(StatsMetric metric, int seat)
    {
        long? value = Value(metric, seat);
        return value.HasValue ? Number(value.Value) + (Players[seat].Least[(int)metric] ? "+" : "") : "-";
    }

    internal static string Number(long value)
    {
        if (value < 0) return "-";
        if (value < 10000) return value.ToString(CultureInfo.InvariantCulture);
        decimal unit = value >= 1000000000000L ? 1000000000000m : value >= 100000000L ? 100000000m : 10000m;
        string name = unit == 10000m ? "万" : unit == 100000000m ? "亿" : "万亿";
        return (decimal.Truncate(value / unit * 10m) / 10m).ToString("0.#", CultureInfo.InvariantCulture) + name;
    }

    // How somebody stands, in a few words.
    internal string Gap(StatsMetric metric, int seat)
    {
        long? mine = Value(metric, seat);
        if (!mine.HasValue) return "暂无数据";
        if (!Ranked(metric)) return mine.Value == 0 ? "没有被击倒" : "被击倒 " + Number(mine.Value) + " 次";
        long most = Most(metric), next = 0;
        int first = 0;
        for (int i = 0; i < Seats; i++)
        {
            long value = Value(metric, i) ?? 0;
            if (value == most) first++;
            else next = Math.Max(next, value);
        }
        if (most <= 0) return "还没有数据";
        if (mine.Value < most) return "比第一少 " + Number(most - mine.Value);
        return first > 1 ? "并列第一" : "第一，领先 " + Number(mine.Value - next);
    }

    // The metrics somebody wants to see, in their order. mask: of StatsWidgetMetricCatalog.
    internal static void Choose(Func<StatsMetric, bool> wanted, List<StatsMetric> all, List<StatsMetric> ranked)
    {
        all.Clear();
        ranked.Clear();
        for (int i = 0; i < Count; i++)
        {
            var metric = (StatsMetric)i;
            if (!wanted(metric)) continue;
            all.Add(metric);
            if (Ranked(metric)) ranked.Add(metric);
        }
        // Somebody who only wants to see the deaths still gets a podium.
        if (ranked.Count > 0) return;
        ranked.Add(StatsMetric.Damage);
        all.Insert(0, StatsMetric.Damage);
    }

    // One title for each player, and none of them twice: the clearest one first.
    internal StatsTitle[] Titles()
    {
        var titles = new StatsTitle[Seats];
        var given = new bool[Seats];
        var taken = new bool[Count];
        for (int round = 0; round < Seats; round++)
        {
            float best = 0f;
            int seat = -1, metric = -1;
            for (int m = 0; m < Count; m++)
            {
                if (taken[m] || Weights[m] <= 0f) continue;
                long all = 0;
                for (int i = 0; i < Seats; i++) all += Math.Max(0, Value((StatsMetric)m, i) ?? 0);
                if (all <= 0) continue;
                for (int i = 0; i < Seats; i++)
                {
                    float share = Math.Max(0, Value((StatsMetric)m, i) ?? 0) / (float)all;
                    if (given[i] || share * Weights[m] <= best) continue;
                    best = share * Weights[m];
                    seat = i;
                    metric = m;
                    titles[i] = new StatsTitle { Metric = (StatsMetric)m, Share = share };
                }
            }
            if (seat < 0) break;
            given[seat] = taken[metric] = true;
        }
        // A title that lost to a better one of somebody else is not one.
        for (int i = 0; i < Seats; i++) if (!given[i]) titles[i] = default;
        return titles;
    }

    // The same numbers, so that nothing has to be drawn again.
    internal bool Same(StatsBoardData other)
    {
        if (other == null || Settled != other.Settled) return false;
        for (int i = 0; i < Seats; i++)
        {
            StatsPlayer a = Players[i], b = other.Players[i];
            if (a == null != (b == null)) return false;
            if (a == null) continue;
            if (a.Name != b.Name || a.Hero != b.Hero || a.HeadUrl != b.HeadUrl || a.Me != b.Me || a.Score != b.Score
                || a.Estimated != b.Estimated || a.Mvp != b.Mvp) return false;
            for (int m = 0; m < Count; m++) if (a.Values[m] != b.Values[m] || a.Least[m] != b.Least[m]) return false;
        }
        return true;
    }
}
