using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

internal enum CenterKind { Note, Switch, Choice, Slider, Many, Button, Text, Swatch, Cast, CardCast }

/// <summary>One line of the settings of a feature. What it reads and writes is in CenterBindings, under Feature/Id.</summary>
internal sealed class CenterItem
{
    internal CenterKind Kind;
    internal string Id, Name, Hint, Action, Unit = "";
    internal string[] Options;
    internal int[] Colors;
    internal float Least, Most, Step;
    // It changes something that can be on the screen now, so the window steps aside while it is dragged.
    internal bool Live { get => _live && (Seen == null || Seen()); set => _live = value; }
    private bool _live;
    // What it changes is only there now and then: whether it is there now. Whoever knows the game puts it here.
    internal Func<bool> Seen;
    // Shown only while the choice named here has this option.
    internal string When;
    internal int WhenOption;
    // The key that does the same.
    internal string Shortcut;
    // Cannot be undone, so the button asks once more.
    internal bool Twice;
    // The character it belongs to.
    internal string Owner;
}

/// <summary>A character that something has been made for. Its picture is made by the name of the feature and its own, as "hero-tools/bonnie".</summary>
internal sealed class CenterOwner
{
    internal string Id, Name;
    internal int Hero;
}

/// <summary>A feature of the centre: a tile of the board, a line of the side list.</summary>
internal sealed class CenterFeature
{
    internal string Group, Id, Title, Old, What;
    // The page of the full settings, and the module that has to be loaded for it.
    internal int Tab;
    // A page without a switch.
    internal bool Go;
    // Without a switch of its own: on while any of these items is on.
    internal string[] SumOf;
    // Those of them that its switch never turns on by itself, only back on after it has turned them off.
    internal string[] ByHand = new string[0];
    internal CenterItem[] First = new CenterItem[0], More = new CenterItem[0];
    // It is about characters: these are shown first, and the settings of each after a click.
    internal CenterOwner[] Owners = new CenterOwner[0];
    // The parts of it that can be put somewhere else on the screen, under Feature/Id.
    internal string[] Places = new string[0];
    // Name, shortcut.
    internal string[][] Keys = new string[0][];
    // Whose idea or work it is built on.
    internal string Thanks;
    // Pages of plugins come from the host, not from the catalogue.
    internal object External;

    internal string Name => Title.Replace("|", "");
}

/// <summary>
/// Everything the function centre offers, in the order it is shown. Words only: no other class of the runtime is used
/// here, so the tests can read it. The bar in a title is where the tile breaks the line.
/// </summary>
internal static class CenterCatalog
{
    internal static readonly string[][] Groups =
    {
        new[] { "walk", "走棋时", "走棋" }, new[] { "fight", "战斗时", "战斗" }, new[] { "team", "玩家信息", "玩家" },
        new[] { "auto", "自动处理", "自动" }, new[] { "room", "房间和|好友", "房间" }, new[] { "view", "画面和|声音", "画面" },
        new[] { "plug", "插件", "插件" },
    };

    private static CenterItem S(string id, string name, string hint = null, string key = null) =>
        new CenterItem { Kind = CenterKind.Switch, Id = id, Name = name, Hint = hint, Shortcut = key };

    private static CenterItem G(string id, string name, string hint, params string[] options) =>
        new CenterItem { Kind = CenterKind.Choice, Id = id, Name = name, Hint = hint, Options = options };

    private static CenterItem P(string id, string name, string hint, params string[] options) =>
        new CenterItem { Kind = CenterKind.Many, Id = id, Name = name, Hint = hint, Options = options };

    private static CenterItem R(string id, string name, float least, float most, float step, string unit = "%", bool live = true, string hint = null) =>
        new CenterItem { Kind = CenterKind.Slider, Id = id, Name = name, Least = least, Most = most, Step = step, Unit = unit, Live = live, Hint = hint };

    private static CenterItem B(string id, string name, string action, string hint = null) =>
        new CenterItem { Kind = CenterKind.Button, Id = id, Name = name, Action = action, Hint = hint };

    private static CenterItem T(string id, string name, string hint, string action) =>
        new CenterItem { Kind = CenterKind.Text, Id = id, Name = name, Hint = hint, Action = action };

    // One choice for each character, or for each of its skins. Who there is comes from the running game.
    private static CenterItem H(string id, string name, string hint = null) =>
        new CenterItem { Kind = CenterKind.Cast, Id = id, Name = name, Hint = hint };

    // One choice for each hand card or event card (custom image / force vanilla / follow default).
    private static CenterItem K(string id, string name, string hint = null) =>
        new CenterItem { Kind = CenterKind.CardCast, Id = id, Name = name, Hint = hint };

    // The text of a note comes from its binding when it has one. Without a text the note is left out.
    private static CenterItem N(string id, string text = null) =>
        new CenterItem { Kind = CenterKind.Note, Id = id, Name = text };

    private static CenterItem When(string choice, int option, CenterItem item)
    {
        item.When = choice;
        item.WhenOption = option;
        return item;
    }

    private static CenterItem[] For(string owner, params CenterItem[] items)
    {
        foreach (CenterItem item in items) item.Owner = owner;
        return items;
    }

    private static CenterItem[] Join(params CenterItem[][] groups)
    {
        int total = 0;
        for (int i = 0; i < groups.Length; i++) total += groups[i].Length;
        var all = new CenterItem[total];
        int at = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            Array.Copy(groups[i], 0, all, at, groups[i].Length);
            at += groups[i].Length;
        }
        return all;
    }

    private static CenterItem Twice(CenterItem item)
    {
        item.Twice = true;
        return item;
    }

    private static CenterItem Live(CenterItem item)
    {
        item.Live = true;
        return item;
    }

    private static readonly string[] After = { "1–10 秒", "30 秒", "不收" };
    private static readonly string[] FightStyles = { "贴着原版", "顶上记分牌", "手边一条" };

    // The windows that show what the others choose from are the same in three features.
    private const string PickHow = "电脑上单击右键关闭：点中哪个关哪个，点在别处全部关闭。也可以点右上角的“×”";
    private const string PickShared = "商店、筹码和选牌的弹窗一起变。两种样式的大小和位置分别保存。表情、消息或统计面板占到弹窗的位置时，弹窗会尽量让开";
    private const string PickWheel = "电脑上也可以把鼠标停在弹窗上滚动滚轮。商店、筹码和选牌的弹窗一起变";
    private const string PickLocked = "锁定后不能拖动，也不能用滚轮调节。左键会穿过弹窗，只有“×”能点。商店、筹码和选牌的弹窗一起变";

    internal static readonly CenterFeature[] Features =
    {
        // ── 走棋时 ──
        new CenterFeature
        {
            Group = "walk", Id = "action-assist", Tab = 26, Title = "路线|预览", Old = "行动辅助 目的地 导航条",
            What = "轮到你走时，先看能去哪些格子。点一下看路线，再点一下就走过去。",
            First = new[]
            {
                S("list", "列出能去的格子"), S("fork", "岔路自动选对方向", "先在上面的列表里选好要去的格子"),
                S("hover", "指着遥控骰子时先看落点", "“命运的指引”和玲玲的技能也一样。在弹出的窗口里指着一格能看怎么走，点一下，视角就看过去"),
            },
            More = new[]
            {
                P("show", "选点数时显示", "使用遥控骰子，或者技能让你选点数时", "落点图标", "棋盘上的路线", "落点和途中有什么", "按路线筛选"),
                S("camera", "在岔路口选格子时，镜头移过去", "也要先列出能去的格子"), S("speed", "移动按钮旁写出多走或少走几步"),
                S("star", "隐藏“可升星”横幅"),
            },
            Places = new[] { "list", "icons" },
        },
        new CenterFeature
        {
            Group = "walk", Id = "thinking-time", Tab = 0, Title = "思考|时间", Old = "游戏变速 思考时间倍数 倒计时 145",
            What = "选人、出牌、选筹码时，给你更长的倒计时。观战和看回放时不变。",
            First = new[]
            {
                G("times", "延长到原来的", null, "2 倍", "3 倍", "5 倍", "10 倍", "20 倍"),
                S("cap", "最多 145 秒", "再长服务器会直接跳过你"),
            },
        },
        new CenterFeature
        {
            Group = "walk", Id = "hand-organizer", Tab = 25, Title = "手牌|整理", Old = "合并 排序 书签",
            What = "一样的牌叠在一起，上方写出攻击、防御、效果各有几张。只改显示，不改真实的牌。",
            First = new[]
            {
                G("look", "面板样式", null, "书签", "横条", "浮标"), S("stack", "叠起一样的牌", "费用不同的不叠，临时牌也不和普通牌叠"),
                S("sort", "按攻击、防御、效果排列"), S("hide", "不显示面板", "叠牌和排列照常，但不能只看其中一类"),
            },
            Places = new[] { "panel" }, Keys = new[] { new[] { "展开第二排", "HandOrganizerToggle" } },
            Thanks = "灵感来源与致谢：原作者 一路走来（Glyceryl6），github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git",
        },
        new CenterFeature
        {
            Group = "walk", Id = "landing-threat-count", Tab = 35, Title = "落点|预警", Old = "落点受击预警 胶囊 纸条 危险 可能性 概率",
            What = "你选方向时，在每个落点旁边写出停在那里被怪物打到的可能性。用怪物突击门选怪物时，写在每只怪物下面。红纸表示五成以上。怪物的技能不算在内。只在有怪物的对局里有。",
            First = new[]
            {
                S("which", "指着落点时列出是哪几只"), S("team", "队友选方向时也显示"), S("dice", "用遥控骰子选点时也显示"),
                R("size", "纸条大小", 60, 180, 5),
            },
        },
        new CenterFeature
        {
            Group = "walk", Id = "monster-fork-arrows", Tab = 34, Title = "岔路|箭头", Old = "分叉路口走向箭头 PVE",
            What = "在岔路口标出怪物先往哪边走，先后顺序是红、黄、绿、蓝。走到半路的怪物，会先追前面最近的玩家。",
            First = new[]
            {
                S("rank", "在箭头上写序号"), R("size", "箭头大小", 60, 180, 5), R("solid", "箭头不透明度", 35, 100, 1),
                S("pvp", "玩家对战时也显示"),
            },
        },
        new CenterFeature
        {
            Group = "walk", Id = "monster-route", Tab = 11, Title = "怪物|目标", Old = "怪物索敌路线 地图索敌 追谁",
            What = "写出每只怪物会去找谁、隔几格。红底表示它这次可能会找上你。几只叠在一格时，指着其中一只，地上会画出它能走的路；手机上点那一格，再点换下一种走法。只在有怪物的对局里有。",
            First = new[] { P("show", "显示哪些", "要看“路上的步数”，先选上“掷出的点数”", "会去找谁", "掷出的点数", "路上的步数", "放大脚下的箭头", "叠在一起时的去路") },
        },
        new CenterFeature
        {
            Group = "walk", Id = "monster-status", Tab = 12, Title = "怪物|名牌", Old = "怪物状态 反击 冷却 挑战顺序 行动顺序 先后 同一格 谁先动",
            What = "怪物名字上方加一条名牌，写着它的情况。还能看到同一格先挑战谁、怪物按什么顺序行动。只在有怪物的对局里有。",
            First = new[]
            {
                P("show", "名牌上写什么", null, "头像和编号", "技能还要几轮", "会不会反击", "打飞大约能拿多少星币"),
                P("order", "先后顺序", "按画面右侧的“顺序”按钮显示，名牌会换成第几个行动，再按一次恢复。询问要不要挑战时，会自动列出同一格接下来的怪物", "同一格先挑战谁", "怪物行动顺序"),
                R("size", "名牌大小", 70, 180, 5, "%", true, "怪物旁边的目标和击飞概率也一起变"),
            },
            More = new[] { R("turns", "先后顺序的大小", 70, 160, 5) },
            Thanks = "灵感来源与致谢：原作者 一路走来（Glyceryl6），github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git",
        },
        new CenterFeature
        {
            Group = "walk", Id = "chip-price", Tab = 46, Title = "筹码|价格", Old = "筹码商店 买筹码 多少星币 价钱 涨价",
            What = "在地图的筹码商店上，标出你现在买一枚筹码要多少星币。星币不够时，写出还差多少。每买一枚，下一枚贵 5 星币。只在有筹码商店的地图里有。",
            First = new[] { R("size", "价格牌大小", 70, 160, 5) },
        },
        new CenterFeature
        {
            Group = "walk", Id = "mutator-aid", Tab = 50, Title = "畸变|辅助", Old = "畸变提醒 异变 强制会费 抢断 晕船 狂风 复制卡牌 竞选募款 海盗王的号令 谜之物体 暴雨 神秘宝藏 宝藏桶 意外之财 转账 套利 接力棒 检查作业 临时牌",
            What = "这一局的畸变会影响你当前的选择时，把后果写在你要点的地方。没有相关畸变时什么也不显示。",
            First = new[]
            {
                G("style", "样式", "详细是一句完整的话，简化只有图标和数字", "详细", "简化"),
                P("show", "提醒哪些畸变", "晕船：走 9 点以上只会留下谜之物体，之后停在上面的人才受伤。走过去会被击倒的，标成红色。暴雨：生命不高于 3 点时才提醒", "强制会费", "抢断", "晕船", "狂风", "复制卡牌", "竞选募款", "海盗王的号令", "暴雨", "神秘宝藏", "意外之财", "套利", "接力棒", "检查作业"),
                R("size", "提醒大小", 70, 160, 5, "%", true, "“海盗王的号令”和“神秘宝藏”写在怪物头顶，大小跟着“怪物名牌”。“海盗王的号令”还需要启用它"),
            },
        },
        new CenterFeature
        {
            Group = "walk", Id = "event-spawn-preview", Tab = 28, Title = "刷怪|预告", Old = "事件刷怪预警",
            What = "提前两轮标出哪里会出现怪物。位置随机的只写在顶部汇总里。只在有怪物的对局里有。",
            First = new[]
            {
                S("bar", "画面顶部显示汇总", "点汇总上的眼睛，可以开关整个预告。关掉后汇总仍会留着"), R("size", "小人和文字的大小", 65, 160, 5, "%", true, "顶部汇总也一起变"),
                R("figure", "小人不透明度", 0, 100, 5, "%", true, "0% 就是不显示"),
            },
            More = new[]
            {
                R("tag", "文字牌不透明度", 0, 100, 5, "%", true, "0% 就是不显示"),
                Twice(B("forget", "这台电脑记下的刷怪位置", "清空", "只清你自己对局里记下的，清空后不能恢复")),
            },
            Places = new[] { "bar" },
        },

        // ── 战斗时 ──
        new CenterFeature
        {
            Group = "fight", Id = "defense-hint", Tab = 13, Title = "攻防|建议", Old = "防御闪避提示助手 防御建议 进攻 攻击牌",
            What = "你攻击时，建议出哪张攻击牌。有人攻击你时，建议出哪张防御牌、选防御还是闪避。各有多大机会都会写出来，建议出的牌会描绿边。",
            First = new[] { Live(G("style", "战斗界面样式", "四个战斗功能共用，更改或恢复默认时一起变", FightStyles)), S("attack", "我攻击时也给建议", "打玩家时，按对方不再出牌、选防御来算"), R("size", "提示大小", 70, 160, 5, hint: "用“手边一条”时大约到 120% 为止，想更大可以在“去画面上摆”里放大整条") },
            Places = new[] { "board", "shelf" },
        },
        new CenterFeature
        {
            Group = "fight", Id = "combat-card-points", Tab = 14, Title = "战斗|点数", Old = "战斗牌点数",
            What = "战斗时写出双方的点数是怎么来的：原本有几点、出了什么牌、每张加几点、骰子掷出几点。",
            First = new[] { Live(G("style", "战斗界面样式", "四个战斗功能共用，更改或恢复默认时一起变", FightStyles)), S("others", "别人之间战斗时也显示") },
            Places = new[] { "points", "board", "shelf" },
        },
        new CenterFeature
        {
            Group = "fight", Id = "combat-detail-hud", Tab = 41, Title = "进战|状态", Old = "更详细的进战数据 摩西 破绽 特效 图标徽章",
            What = "战斗时列出双方身上影响这一战的状态、筹码和技能。鼠标移到图标上，或在手机上按住，可以看说明。",
            First = new[]
            {
                Live(G("style", "战斗界面样式", "四个战斗功能共用，更改或恢复默认时一起变", FightStyles)),
                G("look", "怎么显示", "图标右下角是层数或充能，右上角是还剩几轮或几回合", "图标", "详细卡片"), S("early", "还没应战时就显示"), S("others", "别人之间战斗时也显示"),
                R("size", "图标和卡片大小", 70, 180, 5, hint: "“手边一条”里的图标最多比默认大两成"),
            },
            More = new[]
            {
                S("names", "图标下面写名字"), S("chips", "显示影响这一战的筹码", "比如安全气囊、剑盾挂坠、电磁炮，有些要条件满足才列出"), S("all", "其余状态也一起列出"),
                S("glow", "角色身上播放状态特效", "补上游戏在战斗画面里不播的那些，游戏自带的不受影响"), When("style", 0, G("side", "放在哪里", "需要微调时，可以点“去画面上摆”，直接拖动", "血条旁边", "点数上方", "两侧中段")),
                // As far as they can be dragged, or touching this one would pull them back.
                When("style", 0, R("height", "上下位置", -900, 900, 5, "", true, "往右拉是往下移")),
                T("skip", "不显示这些状态", "填名字，逗号隔开，如：意外之财", "保存"),
                T("still", "不播放这些状态的特效", "也填名字，留空就都播放", "保存"),
            },
            Places = new[] { "cards", "board", "shelf" },
            Thanks = "战斗状态的展示和角色身上的特效，灵感来自 BattleBuffDisplay（原作者：一路走来 / Glyceryl6）。",
        },
        new CenterFeature
        {
            Group = "fight", Id = "knockback-preview", Tab = 2, Title = "击飞|概率", Old = "击飞预测",
            What = "算出这一下有多大机会把对方击飞。走棋时写在怪物旁边，战斗时写在战斗画面里。多数怪物掷出 5 和 6 的机会较小，概率已按统计比例计算。",
            First = new[]
            {
                Live(G("style", "战斗界面样式", "四个战斗功能共用，更改或恢复默认时一起变", FightStyles)),
                S("drag", "拖着攻击牌时先算进去", "牌还没打出去，概率就会变。每次启动游戏都会重新打开"),
                G("tint", "概率的颜色", null, "按概率变色", "固定一种"),
                When("tint", 1, new CenterItem { Kind = CenterKind.Swatch, Id = "color", Name = "用哪一种", Colors = new[] { 0xFFD85A, 0xF4F7FF, 0x38BDF8, 0x4ADE80, 0xF87171 } }),
                When("tint", 0, S("rainbow", "必定击飞时用彩虹色")),
            },
            Places = new[] { "text", "board", "shelf" },
        },
        new CenterFeature
        {
            Group = "fight", Id = "megath-damage", Tab = 15, Title = "技能|伤害", Old = "角色伤害理解 游戏理解 梅加斯 米米 筹码 加成",
            What = "在你的攻击力后面写出筹码还会加多少，其他筹码和技能能打多少放在屏幕右边。",
            First = new[]
            {
                S("fold", "只留加成", "只在攻击力后面留一个数字，对局里点它也能切换"), P("show", "还要算哪些", null, "筹码的效果", "米米补货能拿多少"),
                B("back", "这一局关掉了", "再显示"),
            },
            Places = new[] { "window" },
        },

        // ── 玩家信息 ──
        new CenterFeature
        {
            Group = "team", Id = "hand-monitor", Tab = 1, Title = "队友|手牌", Old = "手牌监视 手牌同步 悬浮窗 单排 两排 大图",
            What = "合作和观战时，看到队友手里有什么牌。点头像旁的卡背就会展开。",
            First = new[]
            {
                N("login"), B("guide", "看不到队友的手牌时", "打开设置步骤"), S("backs", "在头像旁显示卡背"),
                G("lines", "展开后怎么排", "单排的牌更大，放不下时左右拖动。三张以内都只有一排", "两排", "单排大图"), G("close", "展开后自动收起", null, "不收", "5 秒", "8 秒", "15 秒"),
                B("window", "一次看一个人的大图", "打开大窗口", "进合作局或观战后才会出现"),
            },
            More = new[]
            {
                S("watch", "观战时自动打开大窗口", "这个功能停用时也会打开，并重新启用它"), S("open", "开局自动展开一次", "每局只展开一次。选了自动收起时，这一次 30 秒后收起"),
                S("stack", "叠起一样的牌", "头像旁展开的牌"), S("names", "显示牌名", "头像旁展开的牌"),
                R("window-size", "大窗口的大小", 40, 180, 5), B("sync", "同步状态", "查看"),
            },
            Places = new[] { "backs", "tray" },
        },
        new CenterFeature
        {
            Group = "team", Id = "player-combat-hud", Tab = 16, Title = "角色|状态", Old = "头顶显示 信息条 血量 攻防 CD",
            What = "显示每个人的血量、攻防和技能冷却。",
            First = new[]
            {
                P("where", "显示在哪里", null, "角色头顶", "左侧头像下面"), P("show", "显示哪些", null, "攻击和防御", "技能冷却", "额外步数"),
                P("head", "只在头顶显示", "头顶只剩技能冷却时，不显示像素头像", "血量", "像素头像"),
            },
            More = new[]
            {
                R("size", "头顶牌大小", 60, 180, 5), R("height", "头顶牌上下位置", -120, 120, 1, "", true, "数字越大越靠下"),
                S("delta", "左侧用箭头标出攻防变化", "要先选上“攻击和防御”。头顶始终会标出"), S("font", "左侧名字换成新字体", "关掉后恢复游戏原来的样子"),
            },
            Places = new[] { "strip" },
        },
        new CenterFeature
        {
            Group = "team", Id = "player-star-buffs", Tab = 17, Title = "状态|和筹码", Old = "Buff与关键筹码 增益 减益",
            What = "名字右边显示身上的状态，头像下面标出你关心的筹码。筹码灰着，表示条件还没满足，暂时不生效。",
            First = new[] { S("buffs", "显示状态图标"), S("chips", "显示重点筹码"), B("pick-chips", "重点筹码", "挑选") },
            More = new[]
            {
                P("kinds", "状态的种类", null, "移动", "角色专属", "攻击和防御", "减益", "事件和回复", "其他"),
                R("most", "每人最多显示几个状态", 3, 16, 1, " 个", true, "放不下的并进最后一格"),
                B("pick-buffs", "单独决定某一个状态", "挑选", "比上面的种类优先"),
            },
            Places = new[] { "buffs", "chips" },
        },
        new CenterFeature
        {
            Group = "team", Id = "battle-stats", Tab = 7, Title = "对局|统计", Old = "对局伤害统计 战报",
            What = "比一比四个人的击杀、伤害和金币，结算时还能看本局战报。对局中关掉，会清空这一局的数据。",
            First = new[]
            {
                G("look", "样式", "前两种可以换位置，大小和位置分别保存", "领奖台", "赛跑", "拉开左栏"), S("board", "对局中显示统计牌"), S("report", "结算时可以看战报"),
                R("solid", "统计牌不透明度", 30, 100, 5),
            },
            More = new[]
            {
                P("cells", "显示哪些数字", "至少保留一项。结算战报不受影响", "击杀", "死亡", "输出", "实际伤害", "承伤", "治疗", "累计金币", "转账", "移动步数"),
                S("fight", "有人战斗时也留着统计牌"), B("table", "最近一局的数字", "查看表格"),
            },
            Places = new[] { "board" }, Keys = new[] { new[] { "按住展开", "StatsBoardHold" } },
        },
        new CenterFeature
        {
            Group = "team", Id = "shop-tracker", Tab = 30, Title = "商店|记录", Old = "商店购牌追踪 货架",
            What = "别人逛商店时，在他的头像旁或屏幕右侧列出货架，标出他买了哪张牌、把钱转给了谁。你自己进糖果商店或植物商店时，付钱前先列出卖什么。",
            First = new[]
            {
                S("shelf", "别人逛店时弹出货架", PickHow), G("look", "弹窗样式", PickShared, "贴着手牌", "右侧小票"), R("solid", "弹窗不透明度", 30, 100, 5, "%", true, PickWheel),
                S("log", "一直显示购牌记录", "列出每个人买过的牌"),
                P("own", "自己进店，付钱前先看卖什么", "糖果商店在幽魂暗巷，植物商店在森秋幻境。植物商店列的是可能出现的牌", "糖果商店", "植物商店"),
                G("after", "对方逛完多久后收起", "选“1–10 秒”可自由调节秒数；选“不收”时，要自己关闭", After),
                When("after", 0, R("after-sec", "自动收起秒数", 1, 10, 1, " 秒", false)),
            },
            More = new[]
            {
                S("locked", "锁定弹窗", PickLocked),
                P("also", "记录里还显示", null, "牌的费用", "没买的牌", "什么都没买的那几次", "按种类上色"),
                R("log-solid", "记录窗不透明度", 25, 100, 5, "%", true, "筹码记录也一起变"),
                G("log-font", "记录窗字号", "筹码记录也一起变", "小", "标准", "大", "特大"),
            },
            Places = new[] { "popup", "log" },
        },
        new CenterFeature
        {
            Group = "team", Id = "chip-tracker", Tab = 31, Title = "筹码|记录", Old = "筹码选择追踪 品质 刷新",
            What = "别人选筹码时，在他的头像旁或屏幕右侧列出他能选的几个，选完标出他拿了哪个。你自己选完以后才弹出。",
            First = new[]
            {
                S("popup", "别人选筹码时弹出选项", PickHow), G("look", "弹窗样式", PickShared, "贴着手牌", "右侧小票"), R("solid", "弹窗不透明度", 30, 100, 5, "%", true, PickWheel),
                S("log", "一直显示筹码记录", "列出每个人拿过的筹码"),
                G("after", "大家选完多久后收起", "选“1–10 秒”可自由调节秒数；选“不收”时，要自己关闭", After),
                When("after", 0, R("after-sec", "自动收起秒数", 1, 10, 1, " 秒", false)),
            },
            More = new[]
            {
                S("locked", "锁定弹窗", PickLocked),
                P("also", "记录里还显示", null, "没选的筹码", "刷新和跳过", "按品质上色", "关键词"),
                R("log-solid", "记录窗不透明度", 25, 100, 5, "%", true, "购牌记录也一起变"),
                G("log-font", "记录窗字号", "购牌记录也一起变", "小", "标准", "大", "特大"),
            },
            Places = new[] { "popup", "log" },
        },
        new CenterFeature
        {
            Group = "team", Id = "skill-choice-showcase", Tab = 29, Title = "选牌|结果", Old = "技能选牌透视 艾玛 芬妮", SumOf = new[] { "cards", "fanny" },
            What = "别人用技能或领奖励时选牌，在他的头像旁或屏幕右侧列出有哪些选项，选完标出他选了哪张。艾玛给队友选牌时，还会标出给了谁。",
            First = new[]
            {
                S("cards", "技能和奖励选牌时弹出", PickHow), S("fanny", "芬妮二选一时弹出"),
                G("look", "弹窗样式", PickShared, "贴着手牌", "右侧小票"), R("solid", "弹窗不透明度", 30, 100, 5, "%", true, PickWheel),
                S("after", "对方选完 10 秒后收起", "停用以后，要自己关闭"),
            },
            More = new[] { S("locked", "锁定弹窗", PickLocked) },
            Places = new[] { "popup" },
        },
        new CenterFeature
        {
            Group = "team", Id = "party-detector", Tab = 32, Title = "组队|标记", Old = "组队开黑查询 单排 谁和谁一队",
            What = "标出谁和谁一起组队、可能一起组队，或者在同一个星社，也标出谁在用星枢。同一组用同一种颜色。对局里标在屏幕最左边：两只鼠鼠是组队，边框颜色相同的是一队，灰色的是确定的，白色的是推测或同星社；像素小人“恋”是在用星枢。",
            First = new[]
            {
                N("state"),
                P("where", "标在哪里", "顶部汇总只列组队；选了“房间和选人”，顶部就不再汇总", "房间和选人", "对局最左边", "房间顶部汇总"),
                S("tools", "标出谁在用星枢或其他插件", "对局里彩色的恋是正在用星枢，灰色的是用过但还没收到信号，房间和选人时是实心星和空心星；其他插件写在信息条右边，是推测，可能不准"), B("again", "结果不对时", "重新查询"), N("result"),
            },
            More = new[]
            {
                S("solo", "没发现组队的标“单排”", "对局里是一只灰色的鼠鼠，边框是白色"),
                S("cloud", "联网查最近是否常一起玩", "会把房间和玩家的编号、组队和星社编号，以及你的星枢版本发给星枢服务器"),
            },
        },
        new CenterFeature
        {
            Group = "team", Id = "battle-profile", Tab = 42, Title = "局内|主页", Old = "局内查看主页 个人主页 加好友 拉黑 战绩 UID 备注",
            What = "对局、观战或选人时，直接打开任意真人玩家的官方个人主页，随时加好友、改备注、拉黑或查战绩。局内会自动隐藏播放回放等会打断对局的按钮。",
            First = new[]
            {
                S("detail", "玩家属性窗内显示“个人主页”", "点角色打开属性和技能窗口时，在顶部放一个入口"),
                S("left", "对局菜单里显示“主页”按钮", "按 Esc 或点左上角的菜单，“这局的人”里每位真人玩家都有，自己也有"),
                S("hero", "选人界面也显示“主页”按钮"),
            },
        },

        // What has been made for one character. The page shows the characters, and the settings of one after a click.
        // Another character is one more line of Owners, with its settings in For; what it does is a switch, also in SumOf.
        new CenterFeature
        {
            Group = "team", Id = "hero-tools", Tab = 49, Title = "角色|专属", Old = "隐匿调查 真相揭露 调查目标 阶段 艾玛 樱羽艾玛 发牌 小眼睛 隐藏 可能性 选牌 希罗 从头开始 战斗 进度 轮次 刷怪 倒下 赴死", SumOf = new[] { "bonnie", "emma", "hiro" },
            What = "为某一个角色单独做的功能，不玩那个角色时不会显示。选一个角色来设置。",
            Owners = new[]
            {
                new CenterOwner { Id = "bonnie", Hero = 127, Name = "邦妮" },
                new CenterOwner { Id = "emma", Hero = 308, Name = "艾玛" },
                new CenterOwner { Id = "hiro", Hero = 307, Name = "希罗" },
            },
            First = Join(
                For("bonnie",
                    S("bonnie", "事件进度", "合作模式里显示“隐匿调查”到了哪个阶段，下次击倒调查目标会推进到哪里。鼠标停在上面，或在手机上点一下，可以看每个阶段的效果"),
                    Live(G("bonnie-style", "样式", null, "四瓣花", "旗子楼梯", "案件剪报")), R("bonnie-size", "大小", 60, 130, 5, hint: "会挡住手牌时自动缩小")),
                For("emma",
                    S("emma", "发牌页面可隐藏", "艾玛发动技能选牌时，在右下角加上与商店、选筹码相同的小眼睛按钮；点击可收起页面查看棋盘、怪物分布和队友状态，再点恢复")),
                For("hiro",
                    S("hiro", "战斗中看进度", "合作模式里希罗战斗时，在画面顶部显示全队进度、接下来几格会刷新的怪物，以及这时倒下会推进到哪里；“从头开始”就绪时，提示起身后进度减 1"),
                    Live(G("hiro-style", "样式", null, "审判庭", "反驳之刃")), R("hiro-size", "大小", 60, 130, 5, hint: "画面顶部放不下时自动缩小"))),
        },

        // ── 自动处理 ──
        new CenterFeature
        {
            Group = "auto", Id = "auto-skip", Tab = 26, Title = "自动|跳过", Old = "行动辅助 自动跳过商店 放怪 逛店 星币不足 买不起 筹码商店 糖果商店 植物商店", SumOf = new[] { "cards", "chips", "candy", "plants", "shop", "monster" },
            ByHand = new[] { "shop", "monster" },
            What = "走进商店却什么都买不起时，自动离开。按商店给你的实际价格算，打折和免费的都算在内；只要有一样买得起，商店照常打开。",
            First = new[]
            {
                S("cards", "买不起就跳过卡牌商店", "还能给队友转账时也不跳过"),
                S("chips", "买不起就跳过筹码商店"),
                S("candy", "买不起就跳过糖果商店"),
                S("plants", "买不起就跳过植物商店"),
            },
            More = new[]
            {
                S("shop", "总是离开卡牌商店", "买得起也不停留，什么也不买；不买牌要扣星币时先提醒"),
                S("monster", "总是放过怪物", "碰到可以不打的怪物时，自动选择不打；放过会得到坏状态时先提醒"),
                S("ask", "会吃亏时先提醒", "以上两项停下来等你决定，提醒上可以选本局照样执行；停用后直接执行"),
            },
        },
        new CenterFeature
        {
            Group = "auto", Id = "auto-thanks", Tab = 18, Title = "自动|感谢", Old = "自动快捷致谢",
            What = "收到赠牌、转账或治疗，游戏弹出“快捷回复”时，替你点一下。游戏设置里的“自动短语接收”要开着才有。",
        },
        new CenterFeature
        {
            Group = "auto", Id = "quick-phrases", Tab = 51, Title = "快捷|短语", Old = "一键集火 标记 集火某只怪 集火队友 请求治疗 更多短语 快捷聊天 发言 喊话",
            What = "合作对局里和队友说话更快。发出去的都是游戏自带的话，队友没装星枢也看得到。",
            First = new[]
            {
                S("focus", "一键集火", "电脑：鼠标指着怪物或队友按一下快捷键，直接喊“集火”和名字；指着自己喊“请求治疗”。这个键如果在游戏设置里另有用处，以游戏的为准。\n手机：按住怪物或角色约半秒，弹出游戏自带的标记轮盘。\n队友的标记轮盘正中多一个“集火”", "QuickFocus"),
                S("more", "更多短语", "在游戏的短语列表后面，接上房间、结算和其他地图才有的句子，原来的次序不变。电脑用滚轮、手机用手指往下翻"),
            },
        },
        new CenterFeature
        {
            Group = "auto", Id = "auto-praise", Tab = 20, Title = "自动|点赞", Old = "结算自动点赞 祝",
            What = "结算时自动点赞。不想赞谁，对局中按 Esc 或点左上角的菜单，在“这局的人”里点一下。",
            First = new[] { G("look", "图标", null, "大拇指", "祝") },
        },
        new CenterFeature
        {
            Group = "auto", Id = "auto-screenshot", Tab = 21, Title = "自动|截图", Old = "结算自动截图",
            What = "每局结算时，把战绩页存成一张图片。", First = new[] { N("state"), B("folder", "截图都存在这里", "打开文件夹") },
        },
        new CenterFeature
        {
            Group = "auto", Id = "lazy-helper", Tab = 24, Title = "自动|领奖", Old = "懒人助手 签到 通行证 邮件",
            What = "在大厅空闲时，替你领取下面选中的几类奖励，只领游戏里已经能点到的，没有开放的不会领。",
            First = new[]
            {
                N("login"), P("take", "领取哪些", "启用后，打开任何一项都会马上处理一次", "免费商品", "任务奖励", "通行证", "邮件附件", "签到和活动"),
                S("buy", "购买每日星币商品", "会花星币，每样都买到当天上限。星币不够买满的那样会跳过"),
                S("chests", "打开随机箱", "打开后不能反悔。要自己挑奖励的箱子不会动"),
                B("now", "按上面的选择", "现在处理一次", "不在大厅时，会等你回到大厅再处理"), N("log"),
            },
        },
        new CenterFeature
        {
            Group = "auto", Id = "popup-skip-boost", Tab = 40, Title = "跳过|弹窗", Old = "弹窗跳过加速 公告",
            What = "打开游戏时自动关掉公告和推荐，更快进到大厅。下次启动游戏时生效。",
            First = new[]
            {
                P("skip", "跳过哪些", null, "启动公告", "联动和推荐"), S("start", "自动点“开始游戏”", "要先登录过账号，需要你确认的窗口不会替你点"),
                S("gifts", "签到、礼包、月卡和回归活动也跳过", "里面有能领的东西"),
            },
            Thanks = "灵感来自 AutoDismiss (rs)。",
        },
        new CenterFeature
        {
            Group = "auto", Id = "bring-to-front", Tab = 47, Title = "自动|置前", Old = "回合置前 跳回游戏 切回 窗口 后台 切屏 提醒 全部准备",
            What = "切到别的窗口时，一到需要你操作的时候，游戏窗口会自动跳回最前面。看回放和观战时不会跳。",
            First = new[]
            {
                N("state"),
                P("turn", "对局中等你操作时", "游戏自动处理的步骤不会跳", "走棋和出牌", "战斗", "商店、筹码和事件"),
                P("ready", "房间里所有人都准备好时", "按房间里现有的人数分别开关，人数包括你和房主", "二人", "三人", "四人"),
                B("try", "不进对局也能试", "5 秒后跳回", "按下后切到别的窗口，等游戏自己跳回来"),
            },
            More = new[]
            {
                P("room", "房间和小队", "“快捷消息”20 秒内只跳一次。“小队都准备好”只对队长有效", "只差我没准备", "房主转给我", "收到快捷消息", "离开房间或解散", "小队都准备好"),
                P("flow", "开局和结束", null, "开始选角色", "有人申请换位置", "进入对局", "对局结束", "回到房间"),
                P("else", "其他时候", "提示窗口包括断线重连、匹配太久和账号在别处登录", "收到邀请", "游戏弹出提示窗口"),
            },
            Thanks = "灵感来自 Astral Party Toys 的回合置前。",
        },
        new CenterFeature
        {
            Group = "auto", Id = "action-guard", Tab = 6, Title = "超时|保护", Old = "战局守护 卡住 掉线",
            What = "因为超时要被移出对局时，拦下来并重新同步，让你接着玩。",
            First = new[] { N("state"), N("also", "开着时，也会关掉“动作不存在”的错误提示，以及游戏自带的挂机检测和变速检测。把游戏放慢到 0.8 倍以下时要开着它，否则大约 30 秒后会被退回登录界面。") },
        },

        // ── 房间和好友 ──
        new CenterFeature
        {
            Group = "room", Id = "credit-guard", Tab = 19, Title = "信誉|和车队", Old = "信誉分 拔线 拉黑 跟房 小队 举报 反馈",
            What = "在房间里标出每个人的星枢信誉分，低的标红。",
            First = new[]
            {
                G("low", "低于多少分算低", null, "70", "80", "85", "90", "95"),
                S("kick", "我当房主时移出低信誉的人", "拉黑的、常中途退出的也会移出。好友和小队队友不会，除非你拉黑了他们"),
                G("kickat", "低于多少分才移出", "只管自动移出，不影响标红。比标红的分数高时，按标红的算", "和标红一样", "80", "70", "60", "50"),
                B("people", "你自己、同房和前几局的人", "查看", "点赞、拉黑、反馈或移出，也能按编号查"), B("teams", "车队大厅", "打开", "找高信誉的房间、跟房、组小队"),
            },
            More = new[]
            {
                G("quit", "中途退出多少算高", null, "10%", "15%", "20%", "30%"),
                S("along", "信誉赞跟着游戏里的赞一起点", "结算时给谁点了赞，信誉赞也一起给，名牌上会贴一张贴纸，数字是这名玩家收到的信誉赞总数。贴上后 5 秒内点一下贴纸可以取消，之后不能再取消。没有送到时会提示，可以到信誉页的“前几局”里补。拉黑的、结算时不在线的不点"),
                S("stay", "延长等待房的停留时间"), G("wait", "最多延长多久", null, "15 分", "30 分", "1 小时", "3 小时", "不限"),
                S("block", "我拉黑的人不能进我的车队房", "只对你发布到车队大厅的房间有效"), S("ready", "跟房后自动准备"),
                B("account", "星枢账号", "登录", "点赞、拉黑和车队要先登录"),
            },
        },
        new CenterFeature
        {
            Group = "room", Id = "friend-watch", Tab = 36, Title = "好友|观战", Old = "好友一键观战 观战码",
            What = "好友正在打，可以直接进去看。",
            First = new[]
            {
                B("friends", "在房间里的好友", "查看", "已经开局的才能进去看"), T("code", "房间号或观战码", "粘贴到这里", "开始观战"),
                P("where", "在哪里加观战按钮", "选“满员的房间”时，在房间列表里输入房间号，下面也会有观战按钮", "好友列表", "满员的房间"),
            },
            More = new[] { S("follow", "自动跟着好友的视角", "从好友那里点进去时有效"), S("bar", "观战时顶部显示快捷条") },
        },
        new CenterFeature
        {
            Group = "room", Id = "friend-chat", Tab = 52, Title = "局内|聊天", Old = "好友聊天 本局聊天 打字 短语 私聊 回消息 好友消息 聊天表情 草稿 继续写 未读",
            What = "对局里和这局的人、好友聊天。电脑按 Esc，手机点左上角的菜单，再点“本局聊天”或“好友聊天”。轮到你操作时会切回对局，没打完的字会留着。",
            First = new[]
            {
                S("typing", "和这局的玩家打字聊天", "不用加好友，合作和对战都可以，装了星枢的玩家才能看到。房间号、玩家编号与打的字会经过星枢的服务器"),
                S("notice", "有新消息时提示", "左上角显示对方的头像和未读数，点一下直接打开。还有没打完的字时，写“继续写”"),
                S("discreet", "直播时不显示名字和内容", "提示只写“有新消息”，不显示是谁、写了什么。游戏设置里开了隐藏他人昵称时，也会这样"),
            },
        },
        new CenterFeature
        {
            Group = "room", Id = "room-record-helper", Tab = 39, Title = "快速|建房", Old = "房间记录助手 一键建房 人机",
            What = "记住上次的房间设置，常用的房间点一下就开。",
            First = new[] { S("start", "人不满也直接开局", "只在你当房主的自定义房有效，空位不放电脑。选常用房间时，会改成那间存的设置"), B("rooms", "常用房间", "管理") },
            More = new[]
            {
                G("level", "合作模式的难度", "最高只到你已经解锁的难度。你当队长匹配合作模式时也会照着选", "记住上次", "最高难度", "不管"), G("think", "房间的思考时间", null, "记住上次", "最长", "不管"),
                G("story", "剧情", "只对有剧情的合作地图有效", "记住上次", "跳过", "不管"), G("lock", "房间密码", "打开建房页时填一次，你改过就不再动。常用房间用它自己存的密码", "记住上次", "固定密码", "不填"),
                When("lock", 1, T("password", "固定用这个密码", "1 到 6 位数字，留空保存就是清掉", "保存")),
                S("bar", "房间列表下方显示快捷条"), S("restore", "记住上次的模式、地图和规则", "重开游戏后也在。难度、思考时间、剧情和密码看上面几项"),
            },
            Thanks = "灵感来自 AutoDifficulty / NoBotMod (TenkinMori)。",
        },
        new CenterFeature
        {
            Group = "room", Id = "select-map-name", Tab = 22, Title = "选人|地图", Old = "选人地图提示",
            What = "选角色时，写出这局是什么地图。打怪的模式还会写难度。", Places = new[] { "map" },
        },

        // ── 画面和声音 ──
        new CenterFeature
        {
            Group = "view", Id = "game-speed", Tab = 0, Title = "加速", Old = "游戏变速 倍速 全局变速 原生",
            What = "加快走路、动画和视频，也可以放慢。倒计时仍按真实时间走，服务器的计时不会变。",
            First = new[]
            {
                N("state"),
                G("times", "几倍", null, "1.5", "2", "3", "5", "自己调"), When("times", 4, R("own", "自己调", .1f, 10f, .05f, " 倍", false, "低于 0.8 倍时，要开着“超时保护”。用系统组件时，最慢是 0.25 倍。要超过 10 倍，请按加减按钮或快捷键，最高 100 倍")),
                G("engine", "加速方式", "电脑端默认使用“系统组件”（通过启动器自动部署 version.dll，由底层系统时钟独立加速）；若未检测到组件会自动回退为“游戏内”。“游戏内”不用安装别的东西，电脑和手机都能用", "游戏内", "系统组件"),
                G("mine", "轮到我操作时", "掷骰、出牌、选牌、防御和投票时", "不变", "原速", "1.5 倍", "2 倍"),
                G("replay", "看回放时", "回放自己也在加快时，取快的那个，不会相乘", "不变", "原速", "2 倍", "3 倍", "5 倍"),
                S("match", "只在对局里加速", "在大厅和房间里保持原速"),
            },
            More = new[]
            {
                S("pad", "一直显示加减按钮", "可以拖到别处。手机上也能用"), B("place", "加减按钮的位置", "放回原处"),
                S("notice", "改变倍数时提示现在几倍"),
                S("keep-readable", "加速时放慢牌面与结果停留", "开启后，高倍速下打出的牌、战斗点数与事件牌会按原速停留约 1 秒便于看清；关闭则同步加速不卡顿"),
                R("step", "每次加减多少", .05f, 5f, .05f, " 倍", false, "按一下加减按钮或快捷键时改变的倍数"),
                G("emotes", "标点和表情多停几秒", "加速超过原速时有效", "不多停", "5 秒", "10 秒", "30 秒", "自己调"), When("emotes", 4, R("stay", "自己调", 0, 300, 1, " 秒", false)),
                S("always", "原速时也多停"),
                P("clocks", "按真实时间走的倒计时", "没有勾选的会和游戏一起变快。你自己选角色和操作的时间始终不变", "别人的操作", "结算", "房间等待", "剧情", "消息和弹窗"),
                R("hold", "按住快捷键时加速到", 1.5f, 10f, .5f, " 倍", false, "先在下面设好“按住临时加速”的按键。没有开启加速时也能用"),
            },
            Keys = new[]
            {
                new[] { "开关加速", "Acceleration" }, new[] { "快一档", "SpeedFaster" }, new[] { "慢一档", "SpeedSlower" },
                new[] { "按住临时加速", "SpeedHold" }, new[] { "打开这一页", "SpeedPanel" },
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "skip-animation", Tab = 43, Title = "跳过|动画", Old = "跳过演出 极速战斗 大招视频 合体视频 镜头瞬切 疾速跳过 极致秒过 仅跳过长演出",
            What = "跳过进出战斗的过场、对拼、大招和技能视频，加快登场、掷骰和走棋。打出的牌和结果仍会留出看清的时间，不改思考时间。",
            First = new[]
            {
                N("state"),
                G("mode", "跳过程度", "越往右跳得越多。\n只快进长的：走棋和掷骰不变，长演出加快\n全部快进：走棋和掷骰也加快，动画一闪而过\n直接跳过：视频和过场不播，角色直接出现", "只快进长的", "全部快进", "直接跳过"),
                N("clock"),
                P("fight", "战斗", "勾选的按上面选的程度处理，取消勾选就照原版播放。\n大招和首领合体视频，三档都直接跳过。“首领合体视频”也包括卡牌“吉星高照”的全屏视频", "进入战斗", "对拼和大招", "首领合体视频", "离开战斗"),
                P("scene", "登场和出牌", null, "开局登场", "开局皮肤视频", "怪物登场", "技能视频", "出牌翻面", "技能和事件"),
                P("board", "棋盘和提示", null, "掷骰和走棋", "镜头移动", "升星", "胜利字样", "提示横幅"),
            },
            More = new[]
            {
                S("cards", "出牌不停留", "打出的牌不再停下来展示，会看不到别人出了什么。需要先勾选“出牌翻面”。可以反制的牌仍会显示"),
                S("watch", "观战和看回放时也生效"),
                S("own", "不跳过自己的战斗", "只跳过队友和怪物回合的战斗演出"),
            },
            Keys = new[] { new[] { "开关跳过动画", "SkipAnimationToggle" } },
        },
        new CenterFeature
        {
            Group = "view", Id = "free-camera", Tab = 5, Title = "自由|镜头", Old = "视角 缩放",
            What = "拖动和缩放棋盘，看别处发生了什么。电脑用鼠标左键和滚轮，手机用手指。",
            First = new[]
            {
                B("whole", "把镜头拉远", "看全图", "在对局里才有用。自由镜头没开时会一起打开"), R("wheel", "滚轮快慢", 1, 25, 1, "", false),
                S("crowd", "名牌挤在一起时才缩小", "地方够就保持大小，挤了才缩，最小到下面两项为止。关掉就一直跟着镜头缩"),
                R("plate", "怪物名牌最小缩到", 35, 100, 5, "%", true, "镜头拉远时怪物名牌跟着变小，到这里为止。调低少挡视野，调高看得更清"),
                R("head", "角色头顶牌最小缩到", 35, 100, 5, "%", true, "平时多大在“角色状态”里调，这里只管镜头拉远时。100% 就是不缩"),
            },
            Keys = new[]
            {
                new[] { "镜头向上", "CameraUp" }, new[] { "镜头向下", "CameraDown" }, new[] { "镜头向左", "CameraLeft" }, new[] { "镜头向右", "CameraRight" },
                new[] { "按住时不拖动", "CameraCancelDrag" },
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "fps-unlock", Tab = 38, Title = "帧率|上限", Old = "帧率解锁 垂直同步",
            What = "提高帧率上限，高刷新率的屏幕会更顺。开着时会关掉垂直同步。",
            First = new[] { G("most", "最高多少帧", "电脑上按 F10 依次换档，“不限”的下一档是关闭", "90", "120", "144", "240", "不限"), N("now") },
            Thanks = "灵感与实现致谢：南瓜马车。",
        },
        new CenterFeature
        {
            Group = "view", Id = "voice-subtitle", Tab = 37, Title = "语音|字幕", Old = "角色语音字幕 双语",
            What = "对局里角色说话时，把中文台词显示在画面上。战斗喊声和裁判的话没有字幕。",
            First = new[]
            {
                N("state"), G("look", "样式", "气泡和右侧发言放不下时，改在画面下方显示", "底部字幕", "对话条", "头顶气泡", "右侧发言"), R("solid", "字幕不透明度", 30, 100, 5),
                S("both", "附上日文", "有些台词没有日文，只显示中文"), B("tune", "在画面上调", "打开调整面板", "对着画面换样式、不透明度和日文。电脑上也可以按 F6"),
            },
            Thanks = "模块设计与实现致谢：南瓜马车。台词整理自英文 Astral Party Wiki（astralparty.miraheze.org），按 CC BY-SA 4.0 许可使用（creativecommons.org/licenses/by-sa/4.0）。没有官方中文的台词由作者翻译，整理和翻译后的台词按同一许可提供。",
        },
        new CenterFeature
        {
            Group = "view", Id = "mission-panel", Tab = 48, Title = "任务|面板", Old = "任务进度 活动任务 极限学院 刷任务",
            What = "查看当前活动的任务还差几次。格子表示次数：黄色是以前刷的，粉色是这一局打到的，带星的有奖励。",
            First = new[]
            {
                S("esc", "局内菜单里显示", "电脑按 Esc，手机点左上角的菜单"), S("room", "建房和等人时显示", "建房页多一个“任务”页签，房间里在房间号旁边多一个按钮"),
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "color-nickname", Tab = 33, Title = "彩色|名字", Old = "彩色动态名字 炫彩 流光",
            What = "把你的名字变成彩色，也可以给所有玩家用。只有你自己看得到。",
            First = new[]
            {
                G("tint", "配色", null, "星虹", "绯紫", "青蓝", "鎏金", "冰莓", "自己挑"),
                When("tint", 5, B("palette", "颜色、渐变和花样", "打开调色板", "只用在你自己的名字上")),
                G("who", "给谁用", "不包括电脑玩家", "只有我", "所有玩家"),
            },
            More = new[]
            {
                T("text", "换成别的字", "只改你自己的名字，留空就显示原来的名字", "保存"), R("flow", "颜色流动快慢", .2f, 3f, .1f, " 倍", false),
                P("font", "字体", null, "粗体", "斜体", "下划线"),
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "lobby-background", Tab = 10, Title = "大厅|背景", Old = "自定义大厅背景 视频 lobbybg",
            What = "把大厅背景换成你自己的图片或视频。",
            First = new[]
            {
                B("file", "当前用的文件", "换一个"), G("fill", "画面怎么铺", "对 .usm 和 .bundle 文件无效", "铺满", "完整显示", "拉伸"),
                R("light", "亮度", 30, 100, 5, "%", true, "对 .usm 和 .bundle 文件无效"),
            },
            More = new[]
            {
                S("rooms", "选角色、房间、商店也换", "对 .usm 和 .bundle 文件无效"), S("random", "每次回大厅随机换", "文件夹里至少放两个文件才会换"),
                S("music", "关掉大厅原来的音乐", "进对局后照常播放"),
                S("sound", "播放视频的声音"), R("volume", "声音大小", 0, 100, 5, "%", false, "打开“播放视频的声音”后有效"), B("folder", "素材文件夹", "打开文件夹"),
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "portrait-choice", Tab = 44, Title = "立绘|版本", Old = "纯真天使 正常版 原版立绘 旧版立绘 历史版本 直播模式 总开关 角色 分皮肤 全部皮肤",
            What = "给单个角色或单套皮肤指定用纯真天使还是正常版立绘，官方改过的旧版也能选，其他的仍按游戏的设置显示。旧版图片在查看或选用时从吉星派对 bwiki 下载。其他玩家看到的不变。",
            First = new[] { H("who", "每个角色用哪一版") },
        },
        new CenterFeature
        {
            Group = "view", Id = "card-art-choice", Tab = 45, Title = "自定|手牌", Old = "自定义手牌 手牌替换 卡面替换 事件牌 卡图 modimg custom_cards",
            What = "给单张手牌或事件牌指定自定义图片，或者强制恢复游戏原版卡面；不用改文件名，在看图窗口里点选即可，对局里马上刷新。其他玩家看到的不变。",
            First = new[]
            {
                K("cards", "每张卡牌用什么图"),
                G("crop", "非方形图片怎么放", "原版卡面是正方形，选图不是正方形时按这个方式适配", "居中铺满", "完整留边"),
            },
            More = new[]
            {
                N("where"),
                B("folder", "素材文件夹", "打开文件夹", "把任意 PNG 或 JPG 图片放进去即可在看图窗口里点选"),
                B("refresh", "图片有变化时", "重新扫描"),
            },
        },
        new CenterFeature
        {
            Group = "view", Id = "static-portraits", Tab = 3, Title = "替换|立绘", Old = "模组加载 静态立绘 modimg",
            What = "把同名的 PNG 或 JPG 图片放进文件夹，就能换掉游戏里的立绘和卡面。",
            First = new[] { N("where"), B("folder", "放图片的文件夹", "打开文件夹"), B("again", "图片有变化时", "重新读取", "已经显示出来的图，下次打开时才会换") },
        },
        new CenterFeature
        {
            Group = "view", Id = "replay-player", Tab = 4, Title = "看|回放", Old = "录像回放", Go = true,
            What = "输入一局的录像编号，在游戏里重看。正在匹配时，请先取消匹配。",
            First = new[] { N("state"), T("code", "录像编号", "粘贴录像编号", "开始播放"), B("result", "先看这一局的结算", "先看结算", "看完可以接着播放") },
            Keys = new[] { new[] { "打开这一页", "ReplayPanel" } },
        },

        // ── 插件：装了的插件由 CenterPlugins 加在这一格前面 ──
        new CenterFeature
        {
            Group = "plug", Id = "plugin-manage", Tab = 23, Title = "管理|插件", Old = "插件与引擎 热加载 工坊 卸载", Go = true,
            What = "安装、更新、停用或卸载别人做的插件。", First = new[] { B("open", "已安装的插件和星枢工坊", "查看") },
        },
    };

    // Shortcut, name in the list of keys.
    internal static readonly string[][] Shortcuts =
    {
        new[] { "Center", "打开或关闭功能中心" }, new[] { "AssistVisibility", "显示或隐藏悬浮球" }, new[] { "Acceleration", "开关加速" },
        new[] { "SpeedFaster", "加速快一档" }, new[] { "SpeedSlower", "加速慢一档" }, new[] { "SpeedHold", "按住临时加速" },
        new[] { "SpeedPanel", "打开加速页" }, new[] { "SkipAnimationToggle", "开关跳过动画" }, new[] { "QuickFocus", "一键集火" }, new[] { "ReplayPanel", "打开看回放" }, new[] { "HandCardDebug", "打开队友手牌的设置" },
        new[] { "HandOrganizerToggle", "展开手牌面板第二排" }, new[] { "StatsBoardHold", "按住展开对局统计" },
        new[] { "CameraUp", "镜头向上" }, new[] { "CameraDown", "镜头向下" }, new[] { "CameraLeft", "镜头向左" }, new[] { "CameraRight", "镜头向右" },
        new[] { "CameraCancelDrag", "按住时不拖动镜头" },
    };

    private static Dictionary<string, CenterFeature> _byId;

    internal static CenterFeature Find(string id)
    {
        if (_byId == null)
        {
            _byId = new Dictionary<string, CenterFeature>();
            foreach (CenterFeature feature in Features) _byId[feature.Id] = feature;
        }
        return id != null && _byId.TryGetValue(id, out CenterFeature found) ? found : null;
    }

    /// <summary>The feature a page of the full settings belongs to. Two features share the pages 0 and 26.</summary>
    internal static CenterFeature OfTab(int tab)
    {
        if (tab == 0) return Find("game-speed");
        if (tab == 26) return Find("action-assist");
        foreach (CenterFeature feature in Features)
            if (feature.Tab == tab) return feature;
        return null;
    }
}
