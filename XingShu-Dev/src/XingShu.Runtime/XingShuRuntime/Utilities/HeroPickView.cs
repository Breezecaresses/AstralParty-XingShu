using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Shows what XingShu adds to the screen on which everybody picks a character: HeroPickLayout has
// the places. It asks the modules what they know about the players, and draws all of it itself,
// so that nothing of it gets in the way of anything else.
internal sealed class HeroPickView
{
    private const int Seats = 4;
    private const float AskEvery = .2f, ColumnHeight = 708f;
    // A window of the game that covers the screen has at least this order. After so many seconds
    // nobody waits for it any longer.
    private const int WindowOrder = 1000;
    private const float LongestWait = 15f;

    // Everything that belongs to one player.
    private sealed class Column
    {
        internal readonly PickPlayer Player = new PickPlayer();
        internal readonly PickColumn Plan = new PickColumn();
        internal readonly PickSprite[] Sprites = new PickSprite[PickColumn.Slots];
        internal readonly Func<PickSay>[] Says = new Func<PickSay>[PickColumn.Slots];
        internal GComponent Holder;
        internal PickRoom Room;
        internal long Id;
        // Until: when nothing of it will move any more.
        internal float Aside, Popped, Until;
        internal bool There, PushesCredit, PushesParty;
        // The strokes along both sides. They lie in the card itself, under what the game shows.
        internal PanelCanvas Edges;
        internal GComponent EdgesIn;
        internal float EdgesPixel;
    }

    // What a plugin says about the whole room.
    private sealed class Row
    {
        internal string Id;
        internal readonly PickPiece Piece = new PickPiece();
        internal readonly PickVisit Visit = new PickVisit();
        internal PickSprite Sprite;
        // Shown: what has been read of it. Again: it does not come back before.
        internal string Words, Shown;
        internal bool Seen;
        internal float Y, Again;
    }

    private static readonly PanelGuard Guard = new PanelGuard("hero pick");
    private static readonly FieldInfo PlayerData =
        typeof(UIRoomHero_Com_Player).GetField("playerData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static HeroPickView _open;

    // Where everybody's tabs are, in units of the panel. Empty for whoever has none.
    internal static readonly PanelBox[] Tabs = new PanelBox[Seats];

    private readonly UIRoomHeroPanel _panel;
    private readonly Column[] _columns = new Column[Seats];
    private readonly PickPlayer[] _players = new PickPlayer[Seats];
    private readonly PickBudget _budget = new PickBudget();
    // Whose credit has been seen. Only what comes with the first answer is said aloud: whoever has
    // just put somebody on their own list knows that already.
    private readonly HashSet<long> _met = new HashSet<long>();
    private readonly PickPiece _alarmPiece = new PickPiece(), _mailPiece = new PickPiece();
    private readonly PickVisit _alarm = new PickVisit();
    private readonly PickSprite _alarmSprite, _mailSprite;
    private readonly List<Row> _rows = new List<Row>();
    private readonly List<KeyValuePair<string, PickTag>> _told = new List<KeyValuePair<string, PickTag>>();
    private readonly GComponent _above;
    private readonly float _opened;
    // It is touched: a tap says what the pointer says elsewhere.
    private readonly bool _phone = XingShuMobileUIHelper.IsMobile;
    private GComponent _layer;
    private object _rest;
    private Vector2 _origin;
    private float _pixel, _nextAsk, _step, _mailPopped;
    private int _beat, _hoverParty = -1, _mapType = -1;
    private bool _due, _covered, _monsters, _mailed;

    // Something went wrong, and it is not on the screen for a while.
    internal static bool InTrouble => !Guard.Ready;

    // In every frame, after the game has moved everything.
    internal static void Tick()
    {
        if (_open == null && !Guard.Ready) return;
        try
        {
            UIRoomHeroPanel panel = Find();
            if (_open != null && (_open._panel != panel || PanelParts.Lost(_open._layer, panel))) Close();
            if (panel == null) return;
            _open ??= new HeroPickView(panel);
            _open.Run();
        }
        catch (Exception ex)
        {
            Guard.Report(ex);
            Close();
        }
    }

    internal static void Close()
    {
        HeroPickView view = _open;
        _open = null;
        if (view == null) return;
        Array.Clear(Tabs, 0, Seats);
        PickTip.Drop();
        PickCard.Drop();
        foreach (Column column in view._columns) DropEdges(column);
        PanelParts.Drop(ref view._layer);
    }

    // The screen is open and can be seen.
    private static UIRoomHeroPanel Find()
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance
            || !(SimpleSingletonProvider<UIManager>.inst?.currentPanel is RoomHeroPanel screen) || !screen.IsOpen()) return null;
        UIRoomHeroPanel panel = screen.UIObject;
        return panel != null && !panel.isDisposed && panel.visible && panel.onStage && panel.com_player_1 != null ? panel : null;
    }

    private HeroPickView(UIRoomHeroPanel panel)
    {
        HeroPickDraw.Measure = StatsRuler.Measure;
        _panel = panel;
        _opened = Time.unscaledTime;
        _layer = new GComponent { name = "XINGSHU_HeroPick", opaque = false, fairyBatching = true };
        // Above the four columns, whose neighbors cover the space beside them, and below everything else.
        panel.AddChildAt(_layer, panel.GetChildIndex(panel.com_player_1) + 1);
        for (int i = 0; i < Seats; i++)
        {
            int seat = i;
            var column = _columns[i] = new Column { Holder = PanelParts.Group(_layer, true) };
            _players[i] = column.Player;
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                int which = slot;
                Action click = null;
                if (_phone) click = () => TapPlayer(seat);
                else if (slot == PickColumn.Credit) click = () => OpenPeople(seat);
                column.Sprites[slot] = new PickSprite(column.Holder, "P" + (i + 1) + "_" + slot, click);
                column.Says[slot] = () => Say(seat, which);
            }
        }
        _above = PanelParts.Group(_layer, true);
        _mailSprite = new PickSprite(_above, "Mail", _phone ? TapMail : (Action)PressMail);
        _alarmSprite = new PickSprite(_above, "Alarm", () => _alarm.Leave());
    }

    private UIRoomHero_Com_Player Card(int seat) =>
        seat == 0 ? _panel.com_player_1 : seat == 1 ? _panel.com_player_2 : seat == 2 ? _panel.com_player_3 : _panel.com_player_4;

    private void Run()
    {
        float now = Time.unscaledTime, pixel = PlayerPanelRows.Pixel;
        // A frame that took long is not to be made up for.
        _step = Mathf.Min(Time.unscaledDeltaTime, .1f);
        bool ask = now >= _nextAsk || pixel != _pixel;
        _pixel = pixel;
        // The panel turns it off and on with everything that lies directly in it.
        if (!_layer.touchable) _layer.touchable = true;
        _origin = PanelParts.Origin(_layer);
        if (ask)
        {
            _nextAsk = now + AskEvery;
            _beat++;
            Ask();
        }
        for (int i = 0; i < Seats; i++) Follow(i, ask, now);
        if (ask)
        {
            bool covered = (_phone && PickCard.Open || now - _opened < LongestWait) && Covered();
            if (covered) PickCard.Close();
            _covered = covered && now - _opened < LongestWait;
            Watch(now);
            Listen(now);
        }
        Alarm(now);
        Rows(now);
        if (_due) Draw();
        Point();
        PanelTip.Tick();
    }

    // What the modules know about everybody.
    private void Ask()
    {
        for (int i = 0; i < Seats; i++)
        {
            Column column = _columns[i];
            UIRoomHero_Com_Player card = Card(i);
            RoomPlayer player = card == null || card.isDisposed || PlayerData == null ? null : PlayerData.GetValue(card) as RoomPlayer;
            column.Player.Clear();
            bool there = player?.serverPlayer != null && !player.IsBot && player.Id > 0L;
            column.Id = there ? player.Id : 0L;
            column.Player.There = there;
            column.Player.Me = there && (card.isSelf != null && card.isSelf.selectedIndex == 1 || player.Id == XingShuRuntimeHost.CurrentLocalPlayerId);
        }
        for (int i = 0; i < Seats; i++)
        {
            Column column = _columns[i];
            if (column.Id == 0L) continue;
            column.Player.Beat = _beat / 2 % 3;
            CreditGuardRuntime.Tell(column.Player, column.Id);
            PartyDetectorRuntime.Tell(column.Player, column.Id, SeatOf);
            PlayerCardBadgeHost.Tell(column.Id, column.Player.Tags, PlayerCardScene.HeroSelect);
        }
        RoomInfo room = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo : null;
        if (room == null || room.MapType == _mapType) return;
        // For a mode it does not know the game writes an error into its log, every time.
        _mapType = room.MapType;
        _monsters = room.IsPVE();
    }

    // From 1 on, 0 for somebody who is not here.
    private int SeatOf(long id)
    {
        for (int i = 0; i < Seats; i++) if (_columns[i].Id == id) return i + 1;
        return 0;
    }

    // Everything of a column goes wherever the game moves it.
    private void Follow(int seat, bool ask, float now)
    {
        Column column = _columns[seat];
        UIRoomHero_Com_Player card = Card(seat);
        bool there = column.Player.There && card != null && !card.isDisposed && card.visible && card.parent == _panel;
        PanelParts.Show(column.Holder, there);
        if (!there)
        {
            column.There = false;
            Tabs[seat] = default;
            foreach (PickSprite sprite in column.Sprites) sprite.Hide();
            ShowEdges(column, null);
            return;
        }
        var room = new PickRoom
        {
            Details = card.btn_DetailInfo != null && card.btn_DetailInfo.visible && card.btn_DetailInfo.selected,
            Medal = card.showSportsMedal != null && card.showSportsMedal.selectedIndex == 1, Monsters = _monsters, Phone = _phone
        };
        bool anew = ask || !column.There || !room.Same(column.Room);
        if (anew)
        {
            column.Room = room;
            column.Plan.Lay(column.Player, room);
            float from = Mathf.Max(now, _opened + PickMove.First + seat * PickMove.Next);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                if (!column.Sprites[slot].Wanted) column.Until = Mathf.Max(column.Until, from + PickMove.Slide + .1f);
                _due |= column.Sprites[slot].Take(column.Plan.Pieces[slot], _pixel, from);
            }
            ShowEdges(column, column.Player.Reason == PickReason.None ? null : card);
        }
        column.Aside = column.There ? PickMove.Near(column.Aside, room.Aside, _step) : room.Aside;
        column.There = true;
        GComponent holder = column.Holder;
        float x = PanelGrid.Snap(_origin.x + card.x, _pixel) - _origin.x, y = PanelGrid.Snap(_origin.y + card.y, _pixel) - _origin.y;
        if (holder.x != x || holder.y != y) holder.SetXY(x, y);
        PanelBox tabs = column.Plan.Tabs;
        Tabs[seat] = tabs.H > 0f ? new PanelBox(x + tabs.X, y + tabs.Y, tabs.W, tabs.H) : default;
        if (holder.alpha != card.alpha) holder.alpha = card.alpha;
        bool credit = column.Sprites[PickColumn.Credit].Pointed || PickCard.Shows(column), party = _hoverParty >= 0 && (seat == _hoverParty || column.Player.With.Contains(_hoverParty + 1));
        if (credit != column.PushesCredit || party != column.PushesParty)
        {
            column.PushesCredit = credit;
            column.PushesParty = party;
            column.Until = Mathf.Max(column.Until, now + .5f);
        }
        if (!anew && now > column.Until && column.Aside == room.Aside) return;
        float pop = PickMove.Pop(now - column.Popped);
        for (int slot = 0; slot < PickColumn.Slots; slot++)
        {
            PickSprite sprite = column.Sprites[slot];
            if (!sprite.Wanted) continue;
            bool tab = PickColumn.IsTab(slot), pushed = tab && (slot == PickColumn.Ribbon ? party : credit);
            sprite.Place(PanelGrid.Snap((tab ? column.Aside : 0f) + sprite.Box.X, _pixel), PanelGrid.Snap(sprite.Box.Y, _pixel));
            sprite.Push = PickMove.Near(sprite.Push, pushed ? PickMove.Push : 0f, _step);
            float since = now - sprite.From;
            sprite.Pose(PickMove.Far * PickMove.Left(since, PickMove.Slide) - sprite.Push, 0f, slot == PickColumn.Credit ? pop : 1f, Mathf.Clamp01(since / .12f));
        }
    }

    // card: null for none.
    private void ShowEdges(Column column, UIRoomHero_Com_Player card)
    {
        if (card == null)
        {
            if (column.Edges != null) PanelParts.Show(column.Edges.Graph, false);
            return;
        }
        if (column.Edges == null || column.EdgesIn != card || !PanelParts.Alive(column.Edges.Graph) || column.Edges.Graph.parent != card)
        {
            DropEdges(column);
            column.Edges = new PanelCanvas(card);
            column.EdgesIn = card;
            column.EdgesPixel = 0f;
            column.Edges.Graph.name = "XINGSHU_PickEdges";
            if (card.loader_BattlePass != null && card.loader_BattlePass.parent == card)
                card.SetChildIndex(column.Edges.Graph, card.GetChildIndex(card.loader_BattlePass) + 1);
        }
        if (column.EdgesPixel != _pixel)
        {
            column.EdgesPixel = _pixel;
            column.Edges.Mesh.Clear(_pixel);
            HeroPickDraw.Edges(column.Edges.Mesh, PickColumn.Width, ColumnHeight);
            column.Edges.Paint(new PanelBox(0f, 0f, PickColumn.Width, ColumnHeight));
        }
        PanelParts.Show(column.Edges.Graph, true);
    }

    private static void DropEdges(Column column)
    {
        if (column.Edges != null && !column.Edges.Graph.isDisposed) column.Edges.Graph.Dispose();
        column.Edges = null;
        column.EdgesIn = null;
    }

    // A window of the game lies over the screen, for instance the one with the terms of a room.
    internal static bool Covered()
    {
        if (XingShuUICenter.Covers) return true;
        GRoot root = GRoot.inst;
        float half = root.width * root.height * .5f;
        for (int i = root.numChildren - 1; i >= 0; i--)
        {
            GObject part = root.GetChildAt(i);
            if (part.sortingOrder < WindowOrder) break;
            // Once they have said something these stay there for good, over everything and empty.
            if (part is TipsWindow || part is SystemTipsWindow) continue;
            if (part.visible && part.alpha > .01f && part.width * part.height >= half && !(part.name ?? "").StartsWith("XINGSHU", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // Somebody to look out for has been found: it is said once.
    private void Watch(float now)
    {
        bool mine = false, fresh = false;
        foreach (Column column in _columns)
        {
            mine |= column.Player.Me;
            if (column.There && column.Player.Rated && !column.Player.Asking && _met.Add(column.Id)) fresh |= column.Player.Reason != PickReason.None;
        }
        // Whoever only watches has nobody to look out for.
        bool any = PickWords.Alarm(_players, out string title, out string line);
        if (!mine || !any) _alarm.End();
        else if (fresh) _alarm.Start(now - _opened < 2f ? PickVisit.Usual + .5f : PickVisit.Usual);
        if (!_alarm.There)
        {
            _alarmSprite.Hide();
            return;
        }
        HeroPickDraw.Notice(_alarmPiece, title, line, _phone);
        _due |= _alarmSprite.Take(_alarmPiece, _pixel, now);
    }

    private void Alarm(float now)
    {
        if (!_alarm.There) return;
        // Nobody can read it yet.
        _alarmSprite.Held = _covered;
        if (_covered) return;
        if (_alarm.Step(_step, _alarmSprite.Pointed))
        {
            _alarmSprite.Hide();
            foreach (Column column in _columns)
            {
                if (column.Player.Reason == PickReason.None) continue;
                column.Popped = now;
                column.Until = Mathf.Max(column.Until, now + PickMove.Popping + .1f);
            }
            return;
        }
        // It goes into the first of the red tabs.
        Column first = null;
        foreach (Column column in _columns) if (first == null && column.There && column.Player.Reason != PickReason.None) first = column;
        float x = _panel.width * .5f, goalX = x, goalY = PickStage.Top;
        if (first != null)
        {
            goalX = first.Holder.x + first.Aside + 32f;
            goalY = first.Holder.y + PickColumn.Top + 72f;
        }
        Visit(_alarmSprite, _alarm, x, PickStage.Top, goalX, goalY);
    }

    // x: its middle. goal: what it goes into.
    private void Visit(PickSprite sprite, PickVisit visit, float x, float y, float goalX, float goalY)
    {
        PanelBox box = sprite.Box;
        sprite.Place(PanelGrid.Snap(_origin.x + x - box.W * .5f, _pixel) - _origin.x, PanelGrid.Snap(_origin.y + y, _pixel) - _origin.y);
        float gone = visit.Gone;
        sprite.Pose((goalX - x) * gone, (goalY - y - box.H * .5f) * gone - (box.H + y + 12f) * visit.Above, 1f - .85f * gone, Mathf.Clamp01((1f - gone) * 2.5f));
    }

    // What plugins have to say about the room.
    private void Listen(float now)
    {
        _told.Clear();
        PlayerCardBadgeHost.TellRoom(_told);
        foreach (Row row in _rows) row.Seen = false;
        foreach (KeyValuePair<string, PickTag> told in _told)
        {
            Row row = null;
            foreach (Row known in _rows) if (known.Id == told.Key) row = known;
            if (row == null)
            {
                _rows.Add(row = new Row { Id = told.Key });
                row.Sprite = new PickSprite(_above, "Row", row.Visit.Leave);
                Show(row, now);
                // The one about players stays above it.
                _above.SetChildIndex(_alarmSprite.Area, _above.numChildren - 1);
            }
            row.Seen = true;
            row.Words = told.Value.Words;
            if (!row.Visit.There && now >= row.Again && PickWords.News(row.Shown, row.Words)) Show(row, now);
            if (row.Visit.There || now >= row.Again) row.Shown = row.Words;
            HeroPickDraw.Banner(row.Piece, told.Value, _phone);
            if (row.Visit.There) _due |= row.Sprite.Take(row.Piece, _pixel, now);
        }
        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (_rows[i].Seen) continue;
            _rows[i].Sprite.Dispose();
            _rows.RemoveAt(i);
        }
        if (_rows.Count == 0) _mailed = false;
        if (!_mailed)
        {
            _mailSprite.Hide();
            return;
        }
        HeroPickDraw.Mail(_mailPiece, _rows.Count, _phone);
        _due |= _mailSprite.Take(_mailPiece, _pixel, now);
    }

    private static void Show(Row row, float now)
    {
        row.Visit.Start();
        row.Again = now + 20f;
    }

    private void Rows(float now)
    {
        if (_rows.Count == 0) return;
        PanelBox mail = MailBox();
        float lower = PickMap.Lower(_panel.height);
        int at = 0;
        foreach (Row row in _rows)
        {
            if (!row.Visit.There) continue;
            float goal = PickStage.Row(_alarm.There, at, _phone);
            // It must not cover the tabs. Whoever has come already may stay, the others wait.
            bool waits = _covered || row.Y <= 0f && at > 0 && !PickStage.Fits(goal, lower, _phone);
            row.Sprite.Held = waits;
            if (waits) continue;
            at++;
            row.Y = row.Y <= 0f ? goal : PickMove.Near(row.Y, goal, _step);
            if (row.Visit.Step(_step, row.Sprite.Pointed))
            {
                row.Sprite.Hide();
                row.Y = 0f;
                if (!_mailed) _nextAsk = 0f;
                _mailed = true;
                _mailPopped = now;
                continue;
            }
            Visit(row.Sprite, row.Visit, _panel.width * .5f, row.Y, mail.MiddleX, mail.MiddleY);
        }
        if (!_mailSprite.Wanted) return;
        _mailSprite.Place(PanelGrid.Snap(_origin.x + mail.X, _pixel) - _origin.x, PanelGrid.Snap(_origin.y + mail.Y, _pixel) - _origin.y);
        _mailSprite.Pose(0f, 0f, PickMove.Pop(now - _mailPopped) * (_mailSprite.Pointed ? 1.06f : 1f), 1f);
    }

    // In units of the panel.
    private PanelBox MailBox() => PickStage.Mail(_panel.width, SelectRoleMapNameHint.Rests, Ball(_panel), PickMap.Lower(_panel.height), _phone);

    // Where the floating ball is, in units of the panel. Empty while it is not there.
    internal static PanelBox Ball(GComponent panel)
    {
        Rect share = AssistBallGUI.BallShare;
        if (share.width <= 0f) return default;
        GRoot root = GRoot.inst;
        return new PanelBox(share.x * root.width - panel.x, share.y * root.height - panel.y, share.width * root.width, share.height * root.height);
    }

    // Shows all of them once more, or puts them away again.
    private void PressMail()
    {
        bool any = false;
        foreach (Row row in _rows) any |= row.Visit.There;
        foreach (Row row in _rows)
        {
            if (!any) row.Visit.Start();
            else if (row.Y > 0f) row.Visit.Leave();
            else
            {
                // It has not had its turn yet.
                row.Visit.End();
                row.Sprite.Hide();
            }
        }
        _nextAsk = 0f;
    }

    private void Draw()
    {
        _budget.Start();
        bool done = true;
        for (int slot = 0; slot < PickColumn.Slots; slot++)
            foreach (Column column in _columns) done &= column.Sprites[slot].Work(_budget);
        done &= _alarmSprite.Work(_budget);
        foreach (Row row in _rows) done &= row.Sprite.Work(_budget);
        done &= _mailSprite.Work(_budget);
        _due = !done;
    }

    // Says what the pointer rests on.
    private void Point()
    {
        PickSprite spot = null;
        Func<PickSay> says = null;
        PanelBox box = default;
        _hoverParty = -1;
        if (_phone)
        {
            for (int i = 0; i < Seats; i++) if (PickCard.Shows(_columns[i])) _hoverParty = i;
            if (XingShuUICenter.Covers) PickCard.Close();
            PickCard.Tick();
            return;
        }
        for (int i = 0; i < Seats; i++)
        {
            Column column = _columns[i];
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                PickSprite sprite = column.Sprites[slot];
                if (!sprite.Pointed || !sprite.Wanted) continue;
                spot = sprite;
                says = column.Says[slot];
                box = PickColumn.IsTab(slot) ? PickTip.Beside(sprite.OnScreen) : sprite.OnScreen;
                if (slot == PickColumn.Ribbon) _hoverParty = i;
            }
        }
        if (_mailSprite.Pointed && _mailSprite.Wanted)
        {
            spot = _mailSprite;
            says = MailSay;
            box = PickTip.Before(spot.OnScreen);
        }
        if (XingShuUICenter.Covers) spot = null;
        if (_rest != null && _rest != spot) PanelTip.Leave(_rest);
        _rest = spot;
        if (spot != null) PickTip.Rest(spot, box, says);
    }

    private PickSay Say(int seat, int slot)
    {
        PickPlayer player = _columns[seat].Player;
        switch (slot)
        {
            case PickColumn.Credit: return PickWords.Credit(player);
            case PickColumn.Ribbon: return PickWords.Party(player);
            case PickColumn.Star:
            case PickColumn.Chip: return PickWords.Tool(player);
            default: return PickWords.Tag(player, slot);
        }
    }

    // Everything there is to say about whoever has this column.
    private void TapPlayer(int seat)
    {
        Column column = _columns[seat];
        long id = column.Id;
        PickCard.Tap(column, () => column.Id != id || !column.There ? null
            : PickWords.Note(column.Player, null, string.IsNullOrEmpty(column.Player.Party) ? null : PickWords.Party(column.Player)),
            () => Beside(column), () => { if (column.Id == id) OpenPeople(seat); });
    }

    // Up to the tabs of the next player, so that one can tap those, and above what one picks from. With
    // very much to say it goes over them: that hides less than the button that confirms.
    private PickCard.Spot Beside(Column column)
    {
        PanelBox box = new PanelBox(0f, PickColumn.Top, 62f, 0f);
        float wide = box.W;
        if (column.Sprites[PickColumn.Credit].Wanted)
        {
            PickPiece credit = column.Plan.Pieces[PickColumn.Credit];
            box = credit.Box;
            wide = Mathf.Max(box.W, credit.Reach.Right);
        }
        float x = _origin.x + column.Holder.x + column.Aside, y = _origin.y + column.Holder.y;
        return new PickCard.Spot { Beside = new PanelBox(x + box.X, y + PickColumn.Top - 8f, wide, 0f), Most = 344f - (wide - box.W), Wider = 520f, Lowest = y + 734f };
    }

    private void TapMail() => PickCard.Tap(_mailSprite, () => _rows.Count == 0 ? null : PickWords.MailNote(Said()),
        () => new PickCard.Spot { Beside = _mailSprite.OnScreen, Most = 580f, Wider = 580f, Lowest = _origin.y + PickMap.Lower(_panel.height) + 734f }, null);

    private PickSay MailSay() => PickWords.Mail(Said());

    private List<string> Said()
    {
        var words = new List<string>();
        foreach (Row row in _rows) words.Add(HeroPickDraw.Plain(row.Words));
        return words;
    }

    // All about this player, where one can like, block or report them.
    private void OpenPeople(int seat)
    {
        PickPlayer player = _columns[seat].Player;
        if (player.Me || !player.Rated) return;
        try
        {
            XingShuUICenter.OpenCredit(0, _columns[seat].Id.ToString(CultureInfo.InvariantCulture), alone: true);
        }
        catch (Exception ex)
        {
            Guard.Report(ex);
        }
    }
}
