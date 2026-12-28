using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>Where the parts of the window stand: the board with everything at once, the panel at the side, and the smaller things around them.</summary>
internal sealed partial class CenterWindow
{
    private const float Border = 4f, Header = 80f;

    // ── The board ──

    private const float TilesWidth = 1480f, TilesHeight = 908f, BoardWidth = 1008f, TileSide = 104f, TileGap = 8f, GroupName = 92f, LineGap = 10f;

    private void DrawTiles(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = _held != null ? 0f : .62f;
        shade.Click(_world.Close, "关闭");
        shade.Quiet = true;

        float k = TilesScale();
        CenterNode window = Window(root, _safeL + (SafeWidth - TilesWidth * k) * .5f, _safeT + (SafeHeight - TilesHeight * k) * .5f, TilesWidth, TilesHeight, k);
        float inner = TilesWidth - 2f * Border, body = TilesHeight - 2f * Border - Header;
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        DrawHeader(window, inner);

        window.Box(CenterPlate.Side, Border + BoardWidth, Border + Header, inner - BoardWidth, body);
        window.Box(CenterPlate.Ruler, Border + BoardWidth, Border + Header, 4f, body);
        DrawBoard(window, Border, Border + Header, BoardWidth, body);

        float x = Border + BoardWidth + 4f, w = inner - BoardWidth - 4f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, Border + Header, w, body, "detail") { Context = Query.Trim().Length > 0 && !AnyHit() ? "" : Chosen });
        Unmark();
        float end = DrawChosen(scroll, 24f, 18f, w - 48f, true);
        scroll.Content = end + 14f;
        KeepMark(scroll);
    }

    private float TilesScale()
    {
        float margin = _world.IsMobile ? 20f : 40f;
        float cap = _world.IsMobile ? 1.12f : 1f;
        return WindowScale() * Math.Min(cap, Math.Min((SafeWidth - margin) / TilesWidth, (SafeHeight - margin) / TilesHeight));
    }

    private static readonly CenterPlate Shade = new CenterPlate(CenterInk.Ink, 0f);

    private CenterNode Window(CenterNode root, float x, float y, float w, float h, float scale)
    {
        CenterNode window = root.Group(x, y, w, h, "window");
        window.Scale = scale;
        window.Plate = CenterPlate.Window;
        window.Alpha = _held != null ? 0f : 1f;
        // Clicks beside the buttons end here and not on what is behind.
        window.Solid = true;
        return window;
    }

    private void DrawHeader(CenterNode window, float inner)
    {
        float y = Border + 14f, x = Border + 26f;
        window.Words("功能中心", x, y, 140f, 48f, 30f, CenterInk.White);
        x += Wide("功能中心", 30f) + 20f;
        int on = 0, all = 0;
        foreach (CenterFeature feature in Shown())
        {
            if (!HasSwitch(feature)) continue;
            all++;
            if (IsOn(feature)) on++;
        }
        foreach (string part in new[] { "启用了", "#" + on, "个，共", "#" + all, "个" })
        {
            bool number = part[0] == '#';
            string text = number ? part.Substring(1) : part;
            float size = number ? 22f : 17f, wide = Wide(text, size, !number);
            window.Add(new CenterNode(CenterShape.Text, x, y, wide + 4f, 48f) { Text = text, Size = size, Plain = !number, Color = number ? CenterInk.Yellow : CenterInk.Soft });
            x += wide + 5f;
        }

        float right = Border + inner - 20f;
        right -= 48f;
        Square(window, "close", right, y, "关闭", _world.Close);
        if (!_world.IsMobile)
        {
            right -= 12f + ButtonWidth("快捷键");
            PageButton(window, "快捷键", KeysPage, right, y);
        }
        right -= 12f + ButtonWidth("外观");
        PageButton(window, "外观", LookPage, right, y);
        right -= 12f + ButtonWidth("摆放", 19f, true);
        ButtonAt(window, "摆放", right, y, ButtonWidth("摆放", 19f, true), 48f, false, () => BeginPlacing(null), 19f, "move");
        string update = _world.UpdateBadge;
        if (!string.IsNullOrEmpty(update))
        {
            float uw = ButtonWidth(update);
            right -= 12f + uw;
            ButtonAt(window, update, right, y, uw, 48f, true, _world.OpenUpdate);
        }
        float finderW = Math.Max(180f, Math.Min(300f, right - x - 20f));
        right -= finderW + 12f;
        Finder(window, right, y, finderW);
    }

    private void PageButton(CenterNode window, string name, string page, float x, float y)
    {
        float w = ButtonWidth(name);
        ButtonAt(window, name, x, y, w, 48f, false, () => Choose(Chosen == page ? FirstChoice : page));
        if (Chosen == page) window.Box(CenterPlate.Chosen, x, y, w, 48f);
    }

    private void DrawBoard(CenterNode window, float x, float y, float w, float h)
    {
        CenterNode board = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, h, "board"));
        List<CenterFeature> shown = Shown();
        float top = 18f;
        int across = (int)((w - 22f - GroupName + TileGap) / (TileSide + TileGap));
        foreach (string[] group in CenterCatalog.Groups)
        {
            List<CenterFeature> own = shown.FindAll(feature => feature.Group == group[0]);
            if (own.Count == 0) continue;
            int lines = (own.Count + across - 1) / across;
            float high = lines * (TileSide + TileGap) - TileGap;
            string[] name = group[1].Split('|');
            for (int i = 0; i < name.Length; i++) board.Words(name[i], 22f, top + (TileSide - name.Length * 24f) * .5f + i * 24f, GroupName, 24f, 19f, CenterInk.Soft);
            for (int i = 0; i < own.Count; i++)
                DrawTile(board, own[i], 22f + GroupName + i % across * (TileSide + TileGap), top + i / across * (TileSide + TileGap));
            top += high + LineGap;
        }
        board.Content = top + 4f;
    }

    private void DrawTile(CenterNode board, CenterFeature feature, float x, float y)
    {
        bool has = HasSwitch(feature), on = has && IsOn(feature);
        CenterNode tile = board.Group(x, y, TileSide, TileSide, feature.Id);
        tile.Plate = on ? CenterPlate.TileOn : CenterPlate.TileOff;
        tile.Click(() => Choose(feature.Id), feature.Name);
        if (Hit(feature) == 0) tile.Alpha = .25f;
        tile.Glyph(GlyphOf(feature), 14f, 13f, 34f, on ? CenterInk.Yellow : has ? CenterInk.Faint : CenterInk.Soft);
        string[] name = TileName(feature);
        for (int i = 0; i < name.Length; i++)
            tile.Words(name[i], 14f, TileSide - 12f - 20.5f * (name.Length - i), TileSide - 20f, 20.5f, 17f, on ? CenterInk.White : has ? CenterInk.Faint : CenterInk.Soft);
        if (has)
        {
            CenterNode box = tile.Group(TileSide - 48f, 2f, 46f, 46f);
            box.Click(() =>
            {
                Flip(feature);
                Choose(feature.Id);
            }, feature.Name);
            box.Quiet = true;
            box.Box(on ? CenterPlate.BoxOn : CenterPlate.BoxOff, 12f, 10f, 24f, 24f);
            if (on) box.Glyph("check", 14f, 12f, 20f, CenterInk.OnYellow);
        }
        if (Chosen == feature.Id) tile.Box(CenterPlate.Chosen, 0f, 0f, TileSide, TileSide);
    }

    // The names of plugins have no bar. A long one is cut after what fits into two lines.
    private string[] TileName(CenterFeature feature)
    {
        if (feature.External == null) return feature.Title.Split('|');
        string name = feature.Name;
        float room = TileSide - 20f;
        int cut = name.Length;
        while (cut > 1 && Wide(name.Substring(0, cut), 17.5f) > room) cut--;
        if (cut == name.Length) return new[] { name };
        string rest = name.Substring(cut).TrimStart();
        int end = rest.Length;
        while (end > 1 && Wide(end < rest.Length ? rest.Substring(0, end) + "…" : rest, 17.5f) > room) end--;
        return new[] { name.Substring(0, cut).TrimEnd(), end < rest.Length ? rest.Substring(0, end) + "…" : rest };
    }

    private void Unmark()
    {
        _markFrom = _markTo = null;
        _marking = null;
    }

    // The first setting that was looked for is brought into view, once.
    private void KeepMark(CenterNode scroll)
    {
        if (_keep == _kept) return;
        _kept = _keep;
        if (_markFrom == null) return;
        scroll.KeepFrom = _markFrom.Value;
        scroll.KeepTo = _markTo.Value;
    }

    // ── At the side ──

    private const float BesideWidth = 560f, RailWidth = 84f;

    private readonly List<KeyValuePair<string, float>> _groupTops = new List<KeyValuePair<string, float>>();
    private string _railGroup;
    private string _jump;

    private float BesideScale()
    {
        float cap = _world.IsMobile ? 1.12f : 1f;
        float fit = Math.Max(.65f, (SafeWidth - 24f) / BesideWidth);
        return WindowScale() * Math.Min(cap, fit);
    }

    private float BesideMiddle()
    {
        float w = BesideWidth * BesideScale();
        return _world.Side == 0 ? _safeL + 16f + w * .5f : _width - _safeR - 16f - w * .5f;
    }

    private void DrawBeside(CenterNode root)
    {
        float k = BesideScale(), h = Math.Max(360f, (SafeHeight - (_world.IsMobile ? 20f : 32f)) / k), inner = BesideWidth - 2f * Border;
        float marginY = _world.IsMobile ? 10f : 16f;
        CenterNode window = Window(root, _world.Side == 0 ? _safeL + 16f : _width - _safeR - 16f - BesideWidth * k, _safeT + marginY, BesideWidth, h, k);
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 330f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        float y = Border + 14f, right = Border + inner - 68f;
        window.Words("功能中心", Border + 26f, y, 150f, 48f, 30f, CenterInk.White);
        Square(window, "close", right, y, "关闭", _world.Close);
        string update = _world.UpdateBadge;
        string other = !string.IsNullOrEmpty(update) ? "换边" : (_world.Side == 0 ? "换到右边" : "换到左边");
        right -= 12f + ButtonWidth(other);
        ButtonAt(window, other, right, y, ButtonWidth(other), 48f, false, () =>
        {
            _world.Side = _world.Side == 0 ? 1 : 0;
            Stale = true;
        });
        if (!string.IsNullOrEmpty(update))
        {
            string shortBadge = update.Length > 5 ? "有新版" : update;
            float uw = ButtonWidth(shortBadge, 18f);
            right -= 10f + uw;
            ButtonAt(window, shortBadge, right, y, uw, 48f, true, _world.OpenUpdate, 18f);
        }

        y = Border + Header + 14f;
        float place = ButtonWidth("摆放", 19f, true);
        Finder(window, Border + 18f, y, inner - 46f - place);
        ButtonAt(window, "摆放", Border + inner - 18f - place, y, place, 48f, false, () => BeginPlacing(null), 19f, "move");
        window.Box(CenterPlate.Ruler, Border, y + 62f, inner, 4f);

        float top = y + 66f, body = h - Border - top;
        bool special = Chosen == LookPage || Chosen == KeysPage;
        float w = inner - RailWidth;
        CenterNode scroll = new CenterNode(CenterShape.Scroll, Border + RailWidth, top, w, body, "list") { Context = special ? Chosen : "" };
        Unmark();
        if (special && AnyHit()) scroll.Content = DrawChosen(scroll, 16f, 18f, w - 32f, false) + 14f;
        else DrawList(scroll, w);
        DrawRail(window, Border, top, body, special);
        window.Add(scroll);
    }

    private void DrawList(CenterNode scroll, float w)
    {
        float y = 0f;
        _groupTops.Clear();
        List<CenterFeature> shown = Shown();
        foreach (string[] group in CenterCatalog.Groups)
        {
            List<CenterFeature> own = shown.FindAll(feature => feature.Group == group[0] && Hit(feature) > 0);
            if (own.Count == 0) continue;
            _groupTops.Add(new KeyValuePair<string, float>(group[0], y));
            scroll.Words(group[1].Replace("|", ""), 20f, y + 16f, w - 40f, 26f, 17f, CenterInk.Faint);
            y += 47f;
            foreach (CenterFeature feature in own) y = DrawEntry(scroll, feature, y, w);
        }
        if (y == 0f) y = DrawNothing(scroll, 20f, 0f, w - 40f);
        scroll.Content = y + 40f;
        if (_jump != null)
        {
            foreach (KeyValuePair<string, float> at in _groupTops)
                if (at.Key == _jump) scroll.ScrollTo = at.Value;
            _railGroup = _jump;
            _jumped = true;
            _jump = null;
            _kept = _keep;
        }
        if (_railGroup == null && _groupTops.Count > 0) _railGroup = _groupTops[0].Key;
        KeepMark(scroll);
        scroll.Scrolled = Scrolled;
    }

    internal string RailGroup => _railGroup;

    // The last groups are too short to come to the top. The one that was asked for stays marked all the same.
    private bool _jumped;

    private void Scrolled(float top)
    {
        if (_jumped)
        {
            _jumped = false;
            return;
        }
        string now = null;
        foreach (KeyValuePair<string, float> at in _groupTops)
            if (now == null || at.Value <= top + 90f) now = at.Key;
        if (now == _railGroup) return;
        _railGroup = now;
        Stale = true;
    }

    private float DrawEntry(CenterNode scroll, CenterFeature feature, float y, float w)
    {
        bool has = HasSwitch(feature), on = !has || IsOn(feature), open = Chosen == feature.Id;
        float x = 16f, wide = w - 32f, from = y;
        CenterNode entry = scroll.Group(x, y + (open ? 6f : 0f), wide, 64f, feature.Id);
        CenterNode line = entry.Group(3f, 3f, wide - 6f - (has ? 76f : 0f), 58f, "line");
        line.Click(() => ChooseOrClose(feature.Id), feature.Name);
        line.Glyph(GlyphOf(feature), 10f, 15f, 28f, on ? CenterInk.Yellow : CenterInk.Faint);
        line.Words(Cut(feature.Name, 21f, line.W - (has ? 136f : 60f)), 52f, 0f, line.W - 56f, 58f, 21f, on ? CenterInk.White : CenterInk.Faint);
        if (has) SwitchAt(entry, wide - 75f, 10f, on, false, feature.Name, () => Flip(feature));
        if (!open) return y + 64f;

        bool picture = CenterPictures.Has(feature.Id) && !(_world.InMatch && CenterPictures.OnTheBoard(feature.Id));
        float? mark = _markFrom;
        float high = DrawFeature(entry, feature, 17f, 64f, wide - 34f, picture, false) + 8f;
        entry.H = high;
        entry.Plate = CenterPlate.Item;
        y += high + 16f;
        if (mark == null && _markFrom != null)
        {
            _markFrom += entry.Y;
            _markTo += entry.Y;
        }
        else
        {
            _markFrom = from;
            // As much of it as there is room for: its head must stay in view.
            _markTo = Math.Min(y, from + scroll.H);
        }
        return y;
    }

    private void DrawRail(CenterNode window, float x, float y, float h, bool special)
    {
        window.Box(CenterPlate.Rail, x, y, RailWidth - 4f, h);
        window.Box(CenterPlate.Ruler, x + RailWidth - 4f, y, 4f, h);
        float at = y + 12f;
        foreach (string[] group in CenterCatalog.Groups)
        {
            string id = group[0];
            if (!Shown().Exists(feature => feature.Group == id)) continue;
            RailButton(window, group[2], x + 8f, at, !special && _railGroup == id, () =>
            {
                Query = "";
                if (Chosen == LookPage || Chosen == KeysPage) ChooseOrClose(Chosen);
                _jump = id;
                Stale = true;
            });
            at += 66f;
        }
        if (_world.IsMobile)
        {
            RailButton(window, "外观", x + 8f, y + h - 74f, Chosen == LookPage, () => ChooseOrClose(LookPage));
        }
        else
        {
            RailButton(window, "外观", x + 8f, y + h - 140f, Chosen == LookPage, () => ChooseOrClose(LookPage));
            RailButton(window, "快捷键", x + 8f, y + h - 74f, Chosen == KeysPage, () => ChooseOrClose(KeysPage));
        }
    }

    private static void RailButton(CenterNode window, string name, float x, float y, bool now, Action press)
    {
        CenterNode button = window.Group(x, y, 64f, 60f);
        if (now) button.Plate = CenterPlate.RailOn;
        button.Click(press, name);
        button.Words(name, 0f, 0f, 64f, 60f, name.Length > 2 ? 18f : 19f, now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
    }

    // ── The small panel of the ball ──

    internal const float QuickWidth = 380f;
    // The ball it stands beside, in shares of the screen from the upper left corner.
    private float _ballX = 1f, _ballY = .1f, _ballWide, _ballHigh;

    internal void PlaceQuick(float x, float y, float w, float h)
    {
        _ballX = x;
        _ballY = y;
        _ballWide = w;
        _ballHigh = h;
    }

    private void DrawQuick(CenterNode root)
    {
        List<string> quick = QuickOnes();
        List<CenterDeed> deeds = _world.QuickDeeds();
        float h = 18f + 52f + quick.Count * 58f + 12f + deeds.Count * 56f + 48f + 20f;
        float qk = Math.Min(_world.IsMobile ? 1.12f : 1f, Math.Min((SafeWidth - 24f) / QuickWidth, (SafeHeight - 24f) / h));
        float qw = QuickWidth * qk, qh = h * qk;
        // Beside the ball, on the side where there is more room.
        float left = _ballX * _width - qw - 14f, right = (_ballX + _ballWide) * _width + 14f;
        float minX = _safeL + 12f, maxX = Math.Max(minX, _width - _safeR - qw - 12f);
        float minY = _safeT + 12f, maxY = Math.Max(minY, _height - _safeB - qh - 12f);
        float x = Within(_ballX + _ballWide * .5f > .5f ? left : right, minX, maxX);
        float y = Within((_ballY + _ballHigh * .5f) * _height - 42f * qk, minY, maxY);
        CenterNode panel = Window(root, x, y, QuickWidth, h, qk);
        panel.Words("常用开关", 22f, 18f, 200f, 48f, 24f, CenterInk.White);
        Square(panel, "close", QuickWidth - 70f, 18f, "关闭", () =>
        {
            QuickOpen = false;
            Stale = true;
        });
        if (_world.Store.Item("look", LookKey) != null)
        {
            float change = ButtonWidth("换小人", 17f) - 8f;
            ButtonAt(panel, "换小人", QuickWidth - 80f - change, 18f, change, 48f, false, () => BeginPicking(true), 17f);
        }
        float at = 74f;
        foreach (string id in quick)
        {
            CenterFeature feature = Find(id);
            bool on = IsOn(feature);
            CenterNode line = panel.Group(22f, at, QuickWidth - 44f, 58f, id);
            line.Click(() => Flip(feature), feature.Name);
            line.Glyph(GlyphOf(feature), 0f, 15f, 28f, on ? CenterInk.Yellow : CenterInk.Faint);
            line.Words(Cut(feature.Name, 21f, QuickWidth - 164f), 42f, 0f, QuickWidth - 160f, 58f, 21f, on ? CenterInk.White : CenterInk.Faint);
            SwitchAt(line, QuickWidth - 108f, 7f, on, false, feature.Name, () => Flip(feature));
            at += 58f;
        }
        foreach (CenterDeed deed in deeds)
        {
            CenterNode button = panel.Group(22f, at + 10f, QuickWidth - 44f, 48f, "deed" + deeds.IndexOf(deed));
            button.Plate = CenterPlate.Button;
            button.Click(deed.Press, deed.Name);
            float state = deed.On ? 76f : 0f;
            button.Words(Cut(deed.Name, 18f, QuickWidth - 72f - state), 14f, 0f, QuickWidth - 72f - state, 48f, 18f, CenterInk.White);
            if (deed.On) button.Words("已开启", QuickWidth - 44f - 14f - 62f, 0f, 62f, 48f, 17f, CenterInk.Yellow, CenterAlign.Right);
            at += 56f;
        }
        ButtonAt(panel, "打开功能中心", 22f, at + 10f, QuickWidth - 44f, 48f, true, _world.OpenCenter);
    }

    // A name from outside that is longer than its place.
    private string Cut(string text, float size, float w)
    {
        if (string.IsNullOrEmpty(text) || Wide(text, size) <= w) return text ?? "";
        int end = text.Length;
        while (end > 1 && Wide(text.Substring(0, end) + "…", size) > w) end--;
        return text.Substring(0, end) + "…";
    }

    // ── A page of the full settings ──

    internal const float PageWidth = 1480f, PageHeight = 908f;
    // The free room inside of the frame, from its upper left corner.
    internal const float PageX = 28f, PageY = Border + Header + 14f, PageInnerWidth = PageWidth - 56f, PageInnerHeight = PageHeight - PageY - 24f;

    /// <summary>How large the frame is drawn, so that the page in it can follow.</summary>
    internal float PageScale()
    {
        float margin = _world.IsMobile ? 20f : 40f;
        float cap = _world.IsMobile ? 1.12f : 1f;
        return WindowScale() * Math.Min(cap, Math.Min((SafeWidth - margin) / PageWidth, (SafeHeight - margin) / PageHeight));
    }

    internal float PageFrameX() => _safeL + (SafeWidth - PageWidth * PageScale()) * .5f;
    internal float PageFrameY() => _safeT + (SafeHeight - PageHeight * PageScale()) * .5f;

    private void DrawPage(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Solid = true;
        float k = PageScale(), inner = PageWidth - 2f * Border;
        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, k);
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        Square(window, "back", Border + 20f, Border + 14f, "返回", ClosePage);
        window.Words(Cut(_page, 30f, 800f), Border + 86f, Border + 14f, 800f, 48f, 30f, CenterInk.White);
        Square(window, "close", Border + inner - 68f, Border + 14f, "关闭", _world.Close);
    }
}
