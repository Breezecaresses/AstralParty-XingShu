using System.Text;

namespace XingShuRuntime.Engine;

// What the plate of a monster says under the pointer, as far as it takes more than a line. It
// is put together only when somebody asks for it.
internal static class BadgeWords
{
    private const string Dice = "双方各按一枚 1–6 点的骰子计算", Cards = "，不含战斗中打出的卡牌。";

    // dodge: 0 if it defends, 1 to 6 if it always dodges with that point, and more if it always
    // dodges with whatever its die shows.
    internal static string Odds(int dodge)
    {
        if (dodge <= 0) return "由你攻击一次、对方选择防御时的击飞概率。" + Dice + Cards;
        if (dodge > 6) return "由你攻击一次的击飞概率。它总是选择闪避，掷出的点数比你大或为 6 时不受伤害。" + Dice + Cards;
        return "由你攻击一次的击飞概率。它总是选择闪避，且闪避点数固定为 " + dodge + "，你掷出的点数不小于 " + dodge +
            " 才能命中。按一枚 1–6 点的骰子计算" + Cards;
    }

    // Whom it goes for, by name. Those on the same tile belong together.
    internal static string Target(MonsterRouteHint hint)
    {
        if (!hint.Visible) return "";
        var text = new StringBuilder(hint.Kind switch
        {
            MonsterRouteKind.Candidates => "可能走向",
            MonsterRouteKind.Approach => "预计靠近",
            MonsterRouteKind.PassBy => "预计经过",
            MonsterRouteKind.AfterBattle => "预计继续走向",
            _ => "预计挑战"
        });
        int first = 0;
        for (int i = 0; i < hint.Count; i++)
        {
            if (hint.StartsGroup(i))
            {
                text.Append("或");
                first = i;
            }
            else if (i > 0) text.Append("、");
            string name = hint[i].Name;
            text.Append(name == null ? "你" : name.Length == 0 ? "一名玩家" : "“" + name + "”");
            bool last = i == hint.Count - 1 || hint.StartsGroup(i + 1);
            if (last && i > first) text.Append("（同格）");
        }
        if (hint.Range.Length > 0) text.Append("，距离 ").Append(hint.Distance).Append(" 格");
        return text.Append("。").ToString();
    }
}
