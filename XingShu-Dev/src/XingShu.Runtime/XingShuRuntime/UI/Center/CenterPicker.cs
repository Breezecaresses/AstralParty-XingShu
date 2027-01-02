using System;
using System.Collections.Generic;
using XingShuRuntime.UI.Ball;

namespace XingShuRuntime.UI.Center;

/// <summary>Who sits in the ball, and what in. What is picked is there at once; nothing has to be saved.</summary>
internal sealed partial class CenterWindow
{
    private const float PickSide = 404f, PickWide = 98f, PickHigh = 97f, PickGap = 4f;
    private const int PickAcross = 10;
    private const string LookKey = "ball-look", FigureKey = "ball-figure";
    private static readonly string[] BallStands = { "平时", "打开", "加速", "有新版本" };

    // The ground in the game is about as bright as this.
    private static readonly CenterPlate Ground = new CenterPlate(0xD8B178, 0f), Tile = new CenterPlate(0xEBC58B, 8f, 0f, CenterPlate.All, 0xF6DDB0, 3f);

    private bool _picking, _pickAlone, _pickMonsters, _pickSeek;
    private string _pickWords = "";
    private int _pickStands;

    internal bool Picking => _picking || _egging || _casting || _cardCasting || _crediting;

    /// <summary>alone: from the small panel of the ball. The window goes away again together with it.</summary>
    internal void BeginPicking(bool alone)
    {
        _picking = _pickSeek = true;
        _pickAlone = alone;
        _pickWords = "";
        _pickStands = 0;
        BallSitter now = Sitter(Picked(FigureKey));
        _pickMonsters = now != null && now.Monster;
        Stale = true;
        if (alone) _world.OpenCenter();
    }

    internal void EndPicking()
    {
        if (!_picking) return;
        _picking = false;
        Stale = true;
        if (_pickAlone) _world.Close();
    }

    private int Picked(string key)
    {
        CenterBinding binding = _world.Store.Item("look", key);
        return binding == null ? 0 : Now(binding);
    }

    private void Pick(string key, int value)
    {
        CenterBinding binding = _world.Store.Item("look", key);
        if (binding != null) Write(binding, value);
    }

    private BallSitter Sitter(int id) => _world.Sitters.Find(sitter => sitter.Id == id);

    // The one that is seen: who was picked, or the character that is played most.
    private BallSitter SitsNow() => Sitter(Picked(FigureKey)) ?? Sitter(_world.UsualSitter);

    private BallLook LookNow() => BallLook.All[Math.Max(0, Math.Min(BallLook.All.Length - 1, Picked(LookKey)))];

    private static CenterNode Ball(CenterNode into, BallLook look, int figure, float x, float y, float size, int stands = 0, bool live = false) =>
        into.Add(new CenterNode(CenterShape.Ball, x, y, size, size) { Text = look.Id, Value = figure, Stands = stands, Live = live });

    private List<BallSitter> Looked(bool monsters)
    {
        string looked = Bare(_pickWords);
        return _world.Sitters.FindAll(sitter => sitter.Monster == monsters && (looked.Length == 0 || Bare(sitter.Name).Contains(looked)));
    }

    private void DrawPicker(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Click(EndPicking, "关闭");
        shade.Quiet = true;
        float inner = PageWidth - 2f * Border, y = Border + 14f, body = PageHeight - 2f * Border - Header, side = Border + inner - PickSide;
        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, PageScale());
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        float title = Wide("悬浮球", 30f);
        window.Words("悬浮球", Border + 26f, y, title + 4f, 48f, 30f, CenterInk.White);
        window.Add(new CenterNode(CenterShape.Text, Border + 26f + title + 18f, y, 400f, 48f) { Text = "选小人和样式，选中后马上变", Size = 17f, Color = CenterInk.Soft, Plain = true });
        Square(window, "close", Border + inner - 68f, y, "关闭", EndPicking);
        Finder(window, Border + inner - 392f, y, 312f, _pickWords, "搜角色或怪物的名字", "ball_find", words =>
        {
            _pickWords = words ?? "";
            // It is in the other half.
            if (Looked(_pickMonsters).Count == 0 && Looked(!_pickMonsters).Count > 0) _pickMonsters = !_pickMonsters;
            Stale = true;
        });

        window.Box(CenterPlate.Side, side, Border + Header, PickSide, body);
        window.Box(CenterPlate.Ruler, side, Border + Header, 4f, body);
        DrawSitters(window, Border + 20f, Border + Header + 16f, side - Border - 28f, PageHeight - Border);
        DrawPicked(window, side + 28f, Border + Header + 20f, PickSide - 52f);
    }

    private void DrawSitters(CenterNode window, float x, float y, float w, float low)
    {
        const float Tabs = 290f;
        int picked = Picked(FigureKey);
        BallSitter usual = Sitter(_world.UsualSitter);
        CenterNode auto = window.Group(x + 4f, y, w - Tabs - 34f, 66f, "auto");
        auto.Plate = CenterPlate.PickOn;
        auto.Click(() => Pick(FigureKey, 0), "自动：我最常用的角色");
        if (usual != null) auto.Add(new CenterNode(CenterShape.Head, 14f, 9f, 48f, 48f) { Value = usual.Id });
        auto.Words("自动：我最常用的角色", 78f, 7f, auto.W - 92f, 28f, 19f, CenterInk.White);
        string who = usual == null ? "进入大厅后才知道是谁" : _world.UsualKnown ? "现在是" + usual.Name : (_world.UsualAsked ? "还没有对局记录，先用" : "进入大厅后才知道是谁，先用") + usual.Name;
        auto.Add(new CenterNode(CenterShape.Text, 78f, 34f, auto.W - 92f, 25f) { Text = who, Size = HintSize, Color = CenterInk.Soft, Plain = true });
        if (picked == 0) auto.Box(CenterPlate.PartRing, 0f, 0f, auto.W, 66f);
        List<BallSitter> heroes = Looked(false), monsters = Looked(true), shown = _pickMonsters ? monsters : heroes;
        Options(window, x + w - Tabs - 14f, y + 5f, Tabs, new[] { "角色 " + heroes.Count, "怪物 " + monsters.Count }, _pickMonsters ? 1 : 0, CenterPlate.Picked, CenterInk.OnYellow, tab =>
        {
            _pickMonsters = tab == 1;
            Stale = true;
        });

        y += 78f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, low - y, "sitters") { Context = (_pickMonsters ? "monsters " : "heroes ") + Bare(_pickWords) });
        for (int i = 0; i < shown.Count; i++)
        {
            BallSitter sitter = shown[i];
            float left = 4f + i % PickAcross * (PickWide + PickGap), top = 5f + i / PickAcross * (PickHigh + PickGap);
            CenterNode cell = scroll.Group(left, top, PickWide, PickHigh, sitter.Id.ToString());
            cell.Plate = picked == sitter.Id ? CenterPlate.PickOn : CenterPlate.PickOff;
            cell.Click(() => Pick(FigureKey, sitter.Id), sitter.Name);
            cell.Add(new CenterNode(CenterShape.Head, (PickWide - 64f) * .5f, 6f, 64f, 64f) { Value = sitter.Id });
            cell.Words(Cut(Shorter(sitter.Name), 15f, PickWide - 8f), 3f, 71f, PickWide - 6f, 22f, 15f, picked == sitter.Id ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
            if (picked != sitter.Id) continue;
            cell.Box(CenterPlate.PartRing, 0f, 0f, PickWide, PickHigh);
            if (_pickSeek)
            {
                scroll.KeepFrom = Math.Max(0f, top - 5f);
                scroll.KeepTo = top + PickHigh + 8f;
            }
        }
        _pickSeek = false;
        if (shown.Count == 0) scroll.Prose(_world.Sitters.Count == 0 ? "游戏还没有准备好，进入大厅后再来看看。" : "没有找到，换个名字试试。", 8f, 14f, w - 40f, 60f, 18f, CenterInk.Soft);
        scroll.Content = 5f + (shown.Count + PickAcross - 1) / PickAcross * (PickHigh + PickGap) + 10f;
    }

    // Some names are longer than a tile is wide. What sets them apart is kept.
    private string Shorter(string name)
    {
        if (Wide(name, 15f) <= PickWide - 8f) return name;
        int cut = name.LastIndexOfAny(new[] { '—', '-' });
        if (cut >= 0 && cut < name.Length - 1) return name.Substring(cut + 1);
        cut = name.IndexOfAny(new[] { '（', '(', '·' });
        return cut > 0 ? name.Substring(0, cut) : name;
    }

    private void DrawPicked(CenterNode window, float x, float y, float w)
    {
        BallLook look = LookNow();
        BallSitter sits = SitsNow();
        int figure = sits?.Id ?? 0, picked = Picked(FigureKey);

        const float Seen = 252f, Size = 189f, Cell = 82f;
        CenterNode seen = window.Group(x, y, w, Seen, "seen");
        seen.Plate = Ground;
        seen.Clip = true;
        float wide = Seen * .5f - 6f;
        for (int i = 0; i < 6; i++) seen.Box(Tile, w * .5f + (i % 3 - 1.5f) * (wide + 6f) + 3f, 6f + i / 3 * (wide + 6f) - 3f, wide, wide);
        Ball(seen, look, figure, (w - Size) * .5f, (Seen - Size) * .5f, Size, _pickStands, true);
        window.Box(CenterPlate.Frame, x, y, w, Seen);
        y += Seen + 12f;
        window.Words(Cut(sits?.Name ?? "", 26f, w), x, y, w, 34f, 26f, CenterInk.White);
        string what = picked == 0 || sits == null ? "以后常用的角色变了，这里也跟着变" : sits.Monster ? "怪物" : "角色";
        window.Add(new CenterNode(CenterShape.Text, x, y + 34f, w, 26f) { Text = what, Size = HintSize, Color = CenterInk.Soft, Plain = true });
        y += 72f;

        Rule(window, x, y, w);
        window.Words("样式", x, y + 12f, w, 26f, 19f, CenterInk.White);
        y += 46f;
        float gap = (w - 4f * Cell) / 3f;
        for (int i = 0; i < BallLook.All.Length; i++)
        {
            int own = i;
            BallLook one = BallLook.All[i];
            BallCell(window, x + i % 4 * (Cell + gap), y + i / 4 * 104f, one, figure, 0, one.Name, one == look, () => Pick(LookKey, own));
        }
        y += (BallLook.All.Length + 3) / 4 * 104f + 4f;

        Rule(window, x, y, w);
        float preview = Wide("预览", 19f);
        window.Words("预览", x, y + 12f, preview + 4f, 26f, 19f, CenterInk.White);
        window.Add(new CenterNode(CenterShape.Text, x + preview + 14f, y + 12f, w - preview - 14f, 26f) { Text = "看看不同情况下的效果，不改变设置", Size = HintSize, Color = CenterInk.Soft, Plain = true });
        y += 46f;
        for (int i = 0; i < BallStands.Length; i++)
        {
            int own = i;
            BallCell(window, x + i * (Cell + gap), y, look, figure, i, BallStands[i], i == _pickStands, () =>
            {
                _pickStands = own;
                Stale = true;
            }, false);
        }
    }

    private static void BallCell(CenterNode into, float x, float y, BallLook look, int figure, int stands, string name, bool now, Action press, bool sets = true)
    {
        CenterNode cell = into.Group(x, y, 82f, 96f);
        cell.Plate = now ? CenterPlate.PickOn : CenterPlate.PickOff;
        cell.Click(press, name);
        Ball(cell, look, figure, 9.5f, 8f, 63f, stands);
        cell.Words(name, 2f, 71f, 78f, 22f, 15f, now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
        // The ring is for what is set. A preview sets nothing.
        if (now && sets) cell.Box(CenterPlate.PartRing, 0f, 0f, 82f, 96f);
    }

    // The line in the page of the window itself.
    private float DrawBallLine(CenterNode into, float x, float y, float w)
    {
        if (_world.Store.Item("look", LookKey) == null) return y;
        BallLook look = LookNow();
        BallSitter sits = SitsNow();
        CenterNode line = into.Group(x, y, w, 0f, LookKey);
        float button = ButtonWidth("更换", 17f), room = w - button - 92f;
        string what = look.Name + (sits == null ? "" : "，里面是" + sits.Name + (Picked(FigureKey) == 0 ? "，跟着最常用的角色变" : ""));
        float next = Begin(line, 0f, 0f, w, "悬浮球样式", what, room, 68f, false, out float middle);
        Ball(line, look, sits?.Id ?? 0, w - button - 78f, middle - 31.5f, 63f);
        ButtonAt(line, "更换", w - button, middle - 22f, button, 44f, false, () => BeginPicking(false), 17f);
        return y + next;
    }
}
