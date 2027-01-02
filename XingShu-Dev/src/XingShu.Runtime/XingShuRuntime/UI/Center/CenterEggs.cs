using System;
using XingShuRuntime.UI.Ball;

namespace XingShuRuntime.UI.Center;

/// <summary>A show of the ball as a picture in the window. Two that are the same are one and the same picture.</summary>
internal sealed class CenterShow
{
    // What is not seen yet has this colour.
    internal const int HiddenInk = 0x3A3450;

    internal string Id, Look;
    internal int Figure;
    // The moment it stands at, as a share of how long it is.
    internal double Still;
    // Only its shape is seen.
    internal bool Hidden;
    // There is room for all of it from the beginning to the end. Otherwise for what is seen in this moment.
    internal bool Whole;
    // How large a cell is at most.
    internal float Most;
    // How often it was started. It plays once when this goes up.
    internal int Turn;

    internal bool Same(CenterShow other) =>
        other != null && Id == other.Id && Look == other.Look && Figure == other.Figure && Still == other.Still && Hidden == other.Hidden && Whole == other.Whole;
}

/// <summary>What the ball has shown on holidays, to be looked at again. Of the rare ones nothing is said before they were seen.</summary>
internal sealed partial class CenterWindow
{
    private static readonly CenterPlate EggStage = new CenterPlate(CenterInk.Well, 7f), EggStageLarge = new CenterPlate(CenterInk.Well, 12f);
    private static readonly CenterPlate RareMark = new CenterPlate(CenterInk.Yellow, 8f, 0f, CenterPlate.All, CenterInk.Ink, 2.5f), RareMarkLarge = new CenterPlate(CenterInk.Yellow, 11f, 0f, CenterPlate.All, CenterInk.Ink, 3f);

    private bool _eggsOpen, _eggRare;
    private BallEgg _egg;
    private int _eggTurn, _eggWho;

    // There are several ways out of it, and with each the medals in it were looked at.
    private bool _egging
    {
        get => _eggsOpen;
        set
        {
            if (!value) LeaveMedals();
            _eggsOpen = value;
        }
    }

    internal void BeginEggs()
    {
        if (_medalling) LeaveMedals();
        _egging = true;
        _eggRare = false;
        _eggTurn = 0;
        _eggWho = NewestCake();
        // What was seen last, or else anything there is to be seen.
        _egg = null;
        long newest = 0;
        foreach (BallEgg egg in Eggs())
        {
            long first = EggFirst(egg);
            if (first < newest || first == 0 && (_egg != null || !EggOpen(egg))) continue;
            newest = first;
            _egg = egg;
        }
        Stale = true;
    }

    internal void EndEggs()
    {
        _egging = false;
        Stale = true;
    }

    private static System.Collections.Generic.IEnumerable<BallEgg> Eggs()
    {
        foreach (BallEgg egg in BallEggs.Days) yield return egg;
        foreach (BallEgg egg in BallEggs.Treats) yield return egg;
    }

    // When it was seen first, or 0. Of the cakes that of the last one that was new.
    private long EggFirst(BallEgg egg) => egg.Id != BallEggs.Cake ? _world.EggSeen(egg.Id) : CakeFirst(NewestCake());

    private long CakeFirst(int who) => who == 0 ? 0 : _world.EggSeen(BallEggs.CakeOf(who));

    private int NewestCake()
    {
        int newest = 0;
        long last = 0;
        foreach (int who in BallDays.Born)
        {
            long first = CakeFirst(who);
            if (first <= last) continue;
            last = first;
            newest = who;
        }
        return newest;
    }

    private bool EggOpen(BallEgg egg) => EggFirst(egg) != 0 || egg.Over(_world.Today);

    private int EggsSeen(BallEgg[] eggs)
    {
        int seen = 0;
        foreach (BallEgg egg in eggs)
            if (EggFirst(egg) != 0) seen++;
        return seen;
    }

    // Some of them are only open because their days are over.
    private bool EggsLate()
    {
        foreach (BallEgg egg in Eggs())
            if (EggFirst(egg) == 0 && egg.Over(_world.Today)) return true;
        return false;
    }

    private bool EggsToCome()
    {
        foreach (BallEgg egg in Eggs())
            if (!EggOpen(egg)) return true;
        return false;
    }

    // They are never caught up on, so after the holidays there is nothing to look forward to.
    private bool RareToCome()
    {
        foreach (BallEgg egg in BallEggs.Treats)
            if (_world.EggSeen(egg.Rare) == 0 && !egg.Over(_world.Today)) return true;
        return false;
    }

    private string EggsLine()
    {
        int seen = EggsSeen(BallEggs.Days) + EggsSeen(BallEggs.Treats);
        string late = EggsLate() ? "过节时没看到的可以补看" : "";
        return seen == 0 ? late.Length > 0 ? late : "悬浮球演过的节目会收在这里" : "看过 " + seen + " 个，" + (late.Length > 0 ? late : "可以再看一遍");
    }

    // The line in the page of the window itself.
    private float DrawEggLine(CenterNode into, float x, float y, float w)
    {
        CenterNode line = into.Group(x, y, w, 0f, "eggs");
        float button = ButtonWidth("打开", 17f);
        float next = Begin(line, 0f, 0f, w, "彩蛋收藏", EggsLine(), w - button - 14f, 44f, false, out float middle);
        ButtonAt(line, "打开", w - button, middle - 22f, button, 44f, false, BeginEggs, 17f);
        return y + next;
    }

    private void PlayEgg(BallEgg egg, bool rare)
    {
        _egg = egg;
        _eggRare = rare;
        _eggTurn++;
        int cakeWho = _eggWho != 0 ? _eggWho : BallDays.Born[0];
        _world.EggPlayed(rare ? egg.Rare : egg.Id == BallEggs.Cake ? BallEggs.CakeOf(cakeWho) : egg.Id);
        Stale = true;
    }

    private CenterShow EggPicture(BallEgg egg, bool rare, int who)
    {
        // The cake is the only one with somebody else in the ball from the beginning.
        return new CenterShow
        {
            Id = rare ? egg.Rare : egg.Id == BallEggs.Cake ? BallEggs.CakeOf(who != 0 ? who : BallDays.Born[0]) : egg.Id, Still = rare ? egg.RareStill : egg.Still,
            Look = LookNow().Id, Figure = SitsNow()?.Id ?? 0,
        };
    }

    private void DrawEggs(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Click(EndEggs, "关闭");
        shade.Quiet = true;
        float inner = PageWidth - 2f * Border, y = Border + 14f, body = PageHeight - 2f * Border - Header, side = Border + inner - PickSide;
        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, PageScale());
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        float title = Wide("彩蛋收藏", 30f);
        window.Words("彩蛋收藏", Border + 26f, y, title + 4f, 48f, 30f, CenterInk.White);
        CenterBinding on = _world.Store.Item("look", "ball-greeting");
        string says = Medalling ? MedalsLine() : on != null && Now(on) == 0 && EggsToCome() ? "节日彩蛋现在是关闭的，过节时不会出现" : EggsLine();
        float beside = Border + 26f + title + 18f;
        if (_world.Medals != null) beside = DrawEggTabs(window, beside + 10f) + 20f;
        window.Add(new CenterNode(CenterShape.Text, beside, y, Math.Min(760f, Border + inner - 84f - beside), 48f) { Text = says, Size = 17f, Color = CenterInk.Soft, Plain = true });
        Square(window, "close", Border + inner - 68f, y, "关闭", EndEggs);

        window.Box(CenterPlate.Side, side, Border + Header, PickSide, body);
        window.Box(CenterPlate.Ruler, side, Border + Header, 4f, body);
        float x = Border + 20f, top = Border + Header + 14f;
        if (Medalling)
        {
            DrawMedals(window, x, top, side);
            return;
        }
        DrawEggList(window.Add(new CenterNode(CenterShape.Scroll, x, top, side - x - 22f, PageHeight - Border - top, "list")));
        DrawEgg(window, side + 28f, Border + Header + 20f, PickSide - 52f);
    }

    private void DrawEggList(CenterNode list)
    {
        bool phone = _world.IsMobile;
        float y = DrawEggPart(list, "节日", BallEggs.Days, 0f, phone);
        y = DrawEggPart(list, "悬浮球的小动作", BallEggs.Treats, y, phone);
        if (EggsSeen(BallEggs.Days) == BallEggs.Days.Length && EggsSeen(BallEggs.Treats) == BallEggs.Treats.Length && RareToCome())
        {
            list.Add(new CenterNode(CenterShape.Text, 4f, y, list.W - 30f, 30f) { Text = "都看过了。不过，好像还有别的……", Size = phone ? 19f : 17f, Color = CenterInk.Soft, Plain = true });
            y += 40f;
        }
        list.Content = y;
    }

    private float DrawEggPart(CenterNode list, string title, BallEgg[] eggs, float y, bool phone)
    {
        int across = phone ? 4 : 5;
        float gap = phone ? 14f : 12f, wide = (float)Math.Floor((list.W - 16f - (across - 1) * gap) / across), art = phone ? 134f : 108f, high = art + (phone ? 40f : 34f);
        float words = Wide(title, 21f);
        list.Words(title, 4f, y, words + 4f, 34f, 21f, CenterInk.White);
        list.Words(EggsSeen(eggs) + " / " + eggs.Length, words + 18f, y + 1f, 90f, 34f, 17f, CenterInk.Soft);
        y += 42f;
        for (int i = 0; i < eggs.Length; i++)
        {
            BallEgg egg = eggs[i];
            bool seen = EggFirst(egg) != 0, open = EggOpen(egg), now = open && egg == _egg;
            CenterNode cell = list.Group(4f + i % across * (wide + gap), y + i / across * (high + gap), wide, high, egg.Id);
            cell.Plate = now ? CenterPlate.PickOn : CenterPlate.PickOff;
            if (open) cell.Click(() => PlayEgg(egg, false), egg.Name);
            if (open) cell.Box(EggStage, 5f, 5f, wide - 10f, art - 6f);
            CenterShow show = EggPicture(egg, false, NewestCake());
            show.Hidden = !open;
            show.Most = phone ? 3f : 2.5f;
            cell.Add(new CenterNode(CenterShape.Show, 5f, 5f, wide - 10f, art - 6f) { Show = show });
            if (egg.Rare != null && _world.EggSeen(egg.Rare) != 0)
            {
                cell.Box(RareMark, wide - 34f, 3f, 31f, 31f);
                cell.Glyph("rare", wide - 29.5f, 7.5f, 22f, CenterInk.OnYellow);
            }
            else if (open && !seen)
            {
                float late = Wide("补看", 15f) + 16f;
                cell.Box(CenterPlate.Button, wide - late - 3f, 3f, late, 28f);
                cell.Words("补看", wide - late - 3f, 3f, late, 27f, 15f, CenterInk.White, CenterAlign.Middle);
            }
            if (open) cell.Words(egg.Name, 4f, art, wide - 8f, high - art - 2f, phone ? 20f : 17f, now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
            else cell.Add(new CenterNode(CenterShape.Text, 2f, art, wide - 4f, high - art - 2f) { Text = egg.Hint, Size = phone ? 17f : 15f, Color = CenterInk.Faint, Plain = true, Align = CenterAlign.Middle });
            if (now) cell.Box(CenterPlate.PartRing, 0f, 0f, wide, high);
        }
        return y + (eggs.Length + across - 1) / across * (high + gap) + 10f;
    }

    private void DrawEgg(CenterNode window, float x, float y, float w)
    {
        const float Seen = 252f;
        bool phone = _world.IsMobile, rare = _eggRare;
        float hint = phone ? 17f : HintSize;
        window.Box(EggStageLarge, x, y, w, Seen);
        BallEgg egg = _egg;
        if (egg == null)
        {
            window.Box(CenterPlate.Frame, x, y, w, Seen);
            window.Prose("还没有看过。过节时进入大厅，悬浮球会自己演一段，看过的就会亮起来。", x, y + Seen + 16f, w, 120f, phone ? 19f : 17f, CenterInk.Soft);
            return;
        }
        bool cake = egg.Id == BallEggs.Cake;
        CenterShow show = EggPicture(egg, rare, _eggWho);
        show.Whole = true;
        show.Most = 5f;
        show.Turn = _eggTurn;
        window.Add(new CenterNode(CenterShape.Show, x, y, w, Seen, "stage") { Show = show });
        window.Box(CenterPlate.Frame, x, y, w, Seen);
        y += Seen + 14f;

        long first = rare ? _world.EggSeen(egg.Rare) : cake ? CakeFirst(_eggWho) : EggFirst(egg);
        string name = rare ? egg.RareName : cake && Sitter(_eggWho) is BallSitter who ? who.Name + "的生日" : egg.Name;
        window.Words(Cut(name, 26f, w), x, y, w, 34f, 26f, CenterInk.White);
        float beside = Wide(name, 26f) + 12f;
        if (rare) window.Add(new CenterNode(CenterShape.Text, x + beside, y + 4f, w - beside, 30f) { Text = "隐藏款", Size = hint, Color = CenterInk.Yellow, Plain = true });
        y += 36f;
        string says = first == 0 ? "节日已经过去，可以在这里补看" : "第一次看到：" + BallMoment.Words(first);
        window.Add(new CenterNode(CenterShape.Text, x, y, w, 26f) { Text = says, Size = hint, Color = CenterInk.Soft, Plain = true });
        y += 40f;
        float press = phone ? 60f : 52f;
        ButtonAt(window, first == 0 ? "播放" : "再看一遍", x, y, w, press, true, () => PlayEgg(egg, rare), phone ? 22f : 20f);
        y += press + 20f;
        if (cake) DrawCakes(window, x, y, w);
        else if (egg.Rare != null && _world.EggSeen(egg.Rare) != 0) DrawOther(window, egg, x, y, w, phone, hint);
    }

    // From the ordinary one to the rare one and back.
    private void DrawOther(CenterNode window, BallEgg egg, float x, float y, float w, bool phone, float hint)
    {
        Rule(window, x, y, w);
        y += 16f;
        bool other = !_eggRare;
        float wide = phone ? 96f : 86f, high = phone ? 54f : 44f, left = other ? 62f : 0f;
        if (other)
        {
            window.Box(RareMarkLarge, x, y + 2f, 48f, 48f);
            window.Glyph("rare", x + 8f, y + 10f, 32f, CenterInk.OnYellow);
        }
        window.Words(other ? egg.RareName : egg.Name, x + left, y, w - left - wide - 8f, 28f, 20f, CenterInk.White);
        window.Add(new CenterNode(CenterShape.Text, x + left, y + 27f, w - left - wide - 8f, 24f) { Text = other ? "隐藏款" : "平常款", Size = hint, Color = CenterInk.Soft, Plain = true });
        ButtonAt(window, "播放", x + w - wide, y + (52f - high) * .5f, wide, high, false, () => PlayEgg(egg, other), 18f);
    }

    private void DrawCakes(CenterNode window, float x, float y, float w)
    {
        const int Across = 7;
        int[] born = BallDays.Born;
        int seen = 0;
        foreach (int who in born)
            if (CakeFirst(who) != 0) seen++;
        Rule(window, x, y, w);
        y += 12f;
        window.Words("过过生日的角色", x, y, w - 90f, 28f, 19f, CenterInk.White);
        window.Words(seen + " / " + born.Length, x + w - 90f, y, 90f, 28f, 17f, CenterInk.Soft, CenterAlign.Right);
        y += 36f;
        float one = w / Across, size = one - 3f;
        for (int i = 0; i < born.Length; i++)
        {
            int who = born[i];
            bool had = CakeFirst(who) != 0;
            CenterNode cell = window.Group(x + i % Across * one, y + i / Across * one, size, size, "cake-" + who);
            cell.Plate = had ? CenterPlate.PickOn : CenterPlate.PickOff;
            if (had)
                cell.Click(() =>
                {
                    _eggWho = who;
                    PlayEgg(_egg, false);
                }, Sitter(who)?.Name ?? "");
            cell.Add(new CenterNode(CenterShape.Head, 5f, 4f, size - 10f, size - 10f) { Value = who, Hidden = !had, Color = had ? CenterInk.White : CenterShow.HiddenInk });
            if (who == _eggWho) cell.Box(CenterPlate.PartRing, 0f, 0f, size, size);
        }
    }
}
