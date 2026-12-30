using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Shows what XingShu adds to the room in which everybody waits for the start: RoomSeatLayout has the
// places. The modules only say what they know. Everything lies below the cards of the game or beside
// them, so that none of its buttons is covered.
internal sealed class RoomSeatView
{
    private const int Seats = 4;
    private const float AskEvery = .2f;

    // Everything that belongs to one card.
    private sealed class Seat
    {
        internal readonly PickPlayer Player = new PickPlayer();
        internal readonly RoomSeat Plan = new RoomSeat();
        internal readonly PickSprite[] Sprites = new PickSprite[PickColumn.Slots];
        internal readonly Func<PickSay>[] Says = new Func<PickSay>[PickColumn.Slots];
        // Of the card, from the corner of the first one.
        internal UIRoomPlayer_Com_PlayerLabel Card;
        internal long Id;
        internal bool Bonus;
        internal float Popped = -10f;
    }

    private static readonly PanelGuard Guard = new PanelGuard("waiting room");
    private static RoomSeatView _open;

    private readonly UIRoomWaitPanel _panel;
    private readonly UICom_RoomPlayer _board;
    private readonly Seat[] _seats = new Seat[Seats];
    private readonly PickPlayer[] _players = new PickPlayer[Seats];
    private readonly PickBudget _budget = new PickBudget();
    private readonly HashSet<long> _met = new HashSet<long>();
    private readonly PickSprite[] _clamps = new PickSprite[Seats];
    private readonly Func<PickSay>[] _clampSays = new Func<PickSay>[Seats];
    private readonly float[] _tops = new float[Seats], _middles = new float[Seats], _tabs = new float[Seats], _edges = new float[Seats];
    private readonly PickPiece _nothing = new PickPiece(), _alarmPiece = new PickPiece();
    private readonly PickVisit _alarm = new PickVisit();
    private readonly PickSprite _alarmSprite;
    private readonly GComponent _tabsIn, _tagsIn;
    private readonly float _opened;
    private List<RoomTeam> _teams = new List<RoomTeam>();
    // Below: under the cards. Above: over them, for what lies between two of them and at the top.
    private GComponent _below, _above;
    private object _rest;
    private float _pixel, _nextAsk, _step, _noticeLeft = float.MaxValue;
    private int _beat;
    private bool _due, _covered, _host;

    // Something went wrong, and it is not on the screen for a while.
    internal static bool InTrouble => !Guard.Ready;

    // In every frame, after the game has moved everything.
    internal static void Tick()
    {
        if (_open == null && !Guard.Ready) return;
        try
        {
            UIRoomWaitPanel panel = Find();
            if (_open != null && (_open._panel != panel || PanelParts.Lost(_open._below, panel) || PanelParts.Lost(_open._above, panel))) Close();
            if (panel == null) return;
            _open ??= new RoomSeatView(panel);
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
        RoomSeatView view = _open;
        _open = null;
        if (view == null) return;
        PickTip.Drop();
        PanelParts.Drop(ref view._below);
        PanelParts.Drop(ref view._above);
    }

    // The room is open and can be seen.
    private static UIRoomWaitPanel Find()
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance
            || !(SimpleSingletonProvider<UIManager>.inst?.currentPanel is RoomWaitPanel screen) || !screen.IsOpen()) return null;
        UIRoomWaitPanel panel = screen.UIObject;
        return panel != null && !panel.isDisposed && panel.visible && panel.onStage
            && panel.com_Player is UICom_RoomPlayer board && board.list_playerWait != null && !board.list_playerWait.isDisposed ? panel : null;
    }

    private static bool IsSideTab(int slot) => slot == PickColumn.Credit || slot == PickColumn.Star;

    private RoomSeatView(UIRoomWaitPanel panel)
    {
        HeroPickDraw.Measure = StatsRuler.Measure;
        _panel = panel;
        _board = (UICom_RoomPlayer)panel.com_Player;
        _opened = Time.unscaledTime;
        _below = new GComponent { name = "XINGSHU_RoomSeats", opaque = false, fairyBatching = true };
        panel.AddChildAt(_below, panel.GetChildIndex(_board));
        _above = new GComponent { name = "XINGSHU_RoomNotes", opaque = false, fairyBatching = true };
        panel.AddChildAt(_above, panel.GetChildIndex(_board) + 1);
        GComponent clampsIn = PanelParts.Group(_below, true);
        _tabsIn = PanelParts.Group(_below, true);
        _tagsIn = PanelParts.Group(_above, true);
        for (int i = Seats - 1; i >= 0; i--)
        {
            // The arms of one that is farther out go below the closer ones.
            int which = i;
            _clamps[i] = new PickSprite(clampsIn, "Team" + (i + 1));
            _clampSays[i] = () => which < _teams.Count ? RoomWords.Team(_teams[which], _players) : new PickSay();
        }
        for (int i = 0; i < Seats; i++)
        {
            int at = i;
            var seat = _seats[i] = new Seat();
            _players[i] = seat.Player;
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                if (slot == PickColumn.Ribbon) continue;
                int which = slot;
                Action click = null;
                if (slot == PickColumn.Credit) click = () => OpenPeople(at);
                seat.Sprites[slot] = new PickSprite(IsSideTab(slot) ? _tabsIn : _tagsIn, "R" + (i + 1) + "_" + slot, click);
                seat.Says[slot] = () => Say(at, which);
            }
        }
        _alarmSprite = new PickSprite(_above, "RoomAlarm", () => _alarm.Leave());
    }

    // Where the notice about somebody to look out for begins while it is there, for what else is at the
    // top of the room.
    internal static float NoticeLeft => _open == null ? float.MaxValue : _open._noticeLeft;

    private void Run()
    {
        float now = Time.unscaledTime, pixel = PlayerPanelRows.Pixel;
        // A frame that took long is not to be made up for.
        _step = Mathf.Min(Time.unscaledDeltaTime, .1f);
        bool ask = now >= _nextAsk || pixel != _pixel || Moved();
        _pixel = pixel;
        // The panel turns them off and on with everything that lies directly in it.
        if (!_below.touchable) _below.touchable = true;
        if (!_above.touchable) _above.touchable = true;
        if (ask)
        {
            _nextAsk = now + AskEvery;
            _beat++;
            Ask();
            Lay(now);
            _covered = HeroPickView.Covered();
            Watch(now);
        }
        Follow(now);
        Alarm(now);
        if (_due) Draw();
        Point();
        PanelTip.Tick();
    }

    private static bool There(UIRoomPlayer_Com_PlayerLabel card) =>
        card?.playerInfo?.serverPlayer != null && !card.playerInfo.IsBot && card.playerInfo.Id > 0L;

    private static bool HasBonus(UIRoomPlayer_Com_PlayerLabel card) => card.btn_RewardUp != null && card.btn_RewardUp.visible;

    // Somebody else sits in a card now, or the button before it has come or gone.
    private bool Moved()
    {
        foreach (Seat seat in _seats)
        {
            if (seat.Card == null) continue;
            if (seat.Card.isDisposed || (There(seat.Card) ? seat.Card.playerInfo.Id : 0L) != seat.Id || seat.Id != 0L && HasBonus(seat.Card) != seat.Bonus) return true;
        }
        return false;
    }

    // What the modules know about everybody.
    private void Ask()
    {
        GList list = _board.list_playerWait;
        for (int i = 0; i < Seats; i++)
        {
            Seat seat = _seats[i];
            seat.Card = i < list.numChildren ? list.GetChildAt(i) as UIRoomPlayer_Com_PlayerLabel : null;
            seat.Player.Clear();
            bool there = seat.Card != null && !seat.Card.isDisposed && seat.Card.visible && There(seat.Card);
            seat.Id = there ? seat.Card.playerInfo.Id : 0L;
            seat.Bonus = there && HasBonus(seat.Card);
            seat.Player.There = there;
            seat.Player.Me = there && (seat.Card.isSelf != null && seat.Card.isSelf.selectedIndex == 1 || seat.Id == XingShuRuntimeHost.CurrentLocalPlayerId);
        }
        _host = false;
        foreach (Seat seat in _seats)
        {
            if (seat.Id == 0L) continue;
            seat.Player.Beat = _beat / 2 % 3;
            CreditGuardRuntime.Tell(seat.Player, seat.Id);
            PartyDetectorRuntime.Tell(seat.Player, seat.Id, SeatOf);
            PlayerCardBadgeHost.Tell(seat.Id, seat.Player.Tags, PlayerCardScene.RoomWait);
            _host |= seat.Player.Me && seat.Card.isMaster != null && seat.Card.isMaster.selectedIndex == 1;
        }
    }

    // From 1 on, 0 for somebody who is not here.
    private int SeatOf(long id)
    {
        for (int i = 0; i < Seats; i++) if (_seats[i].Id == id) return i + 1;
        return 0;
    }

    private void Lay(float now)
    {
        float first = _seats[0].Card != null && !_seats[0].Card.isDisposed ? _seats[0].Card.y : 0f;
        for (int i = 0; i < Seats; i++)
        {
            Seat seat = _seats[i];
            seat.Plan.Lay(seat.Player, seat.Bonus);
            _tops[i] = seat.Card != null && !seat.Card.isDisposed ? Mathf.Round(seat.Card.y - first) : 0f;
            _middles[i] = _tops[i] + RoomSeat.Middle;
            _tabs[i] = seat.Plan.Tab;
            _edges[i] = seat.Plan.Left;
            float from = Mathf.Max(now, _opened + PickMove.First + i * PickMove.Next);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
                if (seat.Sprites[slot] != null) _due |= seat.Sprites[slot].Take(seat.Plan.Pieces[slot], _pixel, from);
        }
        _teams = RoomTeam.Find(_players);
        RoomTeam.Lay(_teams, _edges, _tabs, _middles);
        for (int i = 0; i < Seats; i++)
            _due |= _clamps[i].Take(i < _teams.Count ? _teams[i].Piece : _nothing, _pixel, Mathf.Max(now, _opened + PickMove.First + Seats * PickMove.Next));
    }

    // Everything goes wherever the game moves the cards.
    private void Follow(float now)
    {
        GComponent list = _board.list_playerWait;
        float alpha = _board.alpha;
        Vector2 at = PanelParts.Origin(_panel);
        float left = _board.x + list.x, top = _board.y + list.y;
        if (_seats[0].Card != null && !_seats[0].Card.isDisposed)
        {
            left += _seats[0].Card.x;
            top += _seats[0].Card.y;
        }
        left = PanelGrid.Snap(at.x + left, _pixel) - at.x;
        top = PanelGrid.Snap(at.y + top, _pixel) - at.y;
        PanelParts.Show(_below, _board.visible);
        PanelParts.Show(_tagsIn, _board.visible);
        if (_below.alpha != alpha) _below.alpha = _tagsIn.alpha = alpha;
        if (_below.x != left || _below.y != top) _below.SetXY(left, top);
        if (_tagsIn.x != left || _tagsIn.y != top) _tagsIn.SetXY(left, top);
        for (int i = 0; i < Seats; i++)
        {
            Seat seat = _seats[i];
            bool credit = seat.Sprites[PickColumn.Credit].Pointed;
            float pop = PickMove.Pop(now - seat.Popped);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                PickSprite sprite = seat.Sprites[slot];
                if (sprite == null || !sprite.Wanted) continue;
                bool tab = IsSideTab(slot);
                Pose(sprite, _tops[i], tab && credit, slot == PickColumn.Credit ? pop : 1f, now);
            }
        }
        foreach (PickSprite clamp in _clamps) if (clamp.Wanted) Pose(clamp, 0f, false, 1f, now);
    }

    private void Pose(PickSprite sprite, float top, bool pushed, float size, float now)
    {
        sprite.Place(PanelGrid.Snap(sprite.Box.X, _pixel), PanelGrid.Snap(top + sprite.Box.Y, _pixel));
        sprite.Push = PickMove.Near(sprite.Push, pushed ? PickMove.Push : 0f, _step);
        float since = now - sprite.From;
        sprite.Pose(PickMove.Far * PickMove.Left(since, PickMove.Slide) - sprite.Push, 0f, size, Mathf.Clamp01(since / .12f));
    }

    // Somebody to look out for has come in: it is said once.
    private void Watch(float now)
    {
        bool mine = false, fresh = false;
        foreach (Seat seat in _seats)
        {
            mine |= seat.Player.Me;
            if (seat.Id != 0L && seat.Player.Rated && !seat.Player.Asking && _met.Add(seat.Id)) fresh |= seat.Player.Reason != PickReason.None;
        }
        // Whoever has left may come back, and is told about again then.
        _met.RemoveWhere(id => SeatOf(id) == 0);
        bool any = RoomWords.Alarm(_players, _host, out string title, out string line);
        if (!mine || !any) _alarm.End();
        else if (fresh) _alarm.Start(PickVisit.Usual);
        if (!_alarm.There)
        {
            _alarmSprite.Hide();
            return;
        }
        HeroPickDraw.Notice(_alarmPiece, title, line);
        _due |= _alarmSprite.Take(_alarmPiece, _pixel, now);
    }

    private void Alarm(float now)
    {
        _noticeLeft = float.MaxValue;
        if (!_alarm.There) return;
        // Nobody can read it yet.
        _alarmSprite.Held = _covered;
        if (_covered) return;
        if (_alarm.Step(_step, _alarmSprite.Pointed))
        {
            _alarmSprite.Hide();
            foreach (Seat seat in _seats) if (seat.Player.Reason != PickReason.None) seat.Popped = now;
            return;
        }
        // It goes into the first of the red tabs.
        PanelBox box = _alarmSprite.Box;
        float x = Mathf.Min(_below.x + (RoomSeat.CardLeft + _board.list_playerWait.width) * .5f, _panel.width - box.W * .5f - 12f), y = RoomStage.Top(_panel.speedMode != null && _panel.speedMode.selectedIndex == 1), goalX = x, goalY = y;
        for (int i = Seats - 1; i >= 0; i--)
        {
            if (_seats[i].Player.Reason == PickReason.None) continue;
            goalX = _below.x + _seats[i].Plan.Tab + 31f;
            goalY = _below.y + _tops[i] + RoomSeat.Middle;
        }
        _noticeLeft = x - box.W * .5f;
        Vector2 at = PanelParts.Origin(_panel);
        _alarmSprite.Place(PanelGrid.Snap(at.x + x - box.W * .5f, _pixel) - at.x, PanelGrid.Snap(at.y + y, _pixel) - at.y);
        float gone = _alarm.Gone;
        _alarmSprite.Pose((goalX - x) * gone, (goalY - y - box.H * .5f) * gone - (box.H + y + 12f) * _alarm.Above, 1f - .85f * gone, Mathf.Clamp01((1f - gone) * 2.5f));
    }

    private void Draw()
    {
        _budget.Start();
        bool done = true;
        foreach (Seat seat in _seats)
            foreach (PickSprite sprite in seat.Sprites) if (sprite != null) done &= sprite.Work(_budget);
        foreach (PickSprite clamp in _clamps) done &= clamp.Work(_budget);
        done &= _alarmSprite.Work(_budget);
        _due = !done;
    }

    // Says what the pointer rests on.
    private void Point()
    {
        PickSprite spot = null;
        Func<PickSay> says = null;
        PanelBox box = default;
        for (int i = 0; i < Seats; i++)
        {
            if (_clamps[i].Pointed && _clamps[i].Wanted)
            {
                spot = _clamps[i];
                says = _clampSays[i];
                // Next to where the pointer may be, not at the upper end of something that long.
                PanelBox all = spot.OnScreen;
                box = PickTip.Beside(new PanelBox(all.X, all.MiddleY - 50f, all.W, 100f));
            }
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                PickSprite sprite = _seats[i].Sprites[slot];
                if (sprite == null || !sprite.Pointed || !sprite.Wanted) continue;
                spot = sprite;
                says = _seats[i].Says[slot];
                box = IsSideTab(slot) ? PickTip.Beside(sprite.OnScreen) : sprite.OnScreen;
            }
        }
        if (XingShuUICenter.Covers) spot = null;
        if (_rest != null && _rest != spot) PanelTip.Leave(_rest);
        _rest = spot;
        if (spot != null) PickTip.Rest(spot, box, says);
    }

    private PickSay Say(int at, int slot)
    {
        PickPlayer player = _seats[at].Player;
        return slot == PickColumn.Credit ? PickWords.Credit(player)
            : slot == PickColumn.Star || slot == PickColumn.Chip ? PickWords.Tool(player) : PickWords.Tag(player, slot);
    }

    // All about this player, where one can like, block, report or remove them.
    private void OpenPeople(int at)
    {
        PickPlayer player = _seats[at].Player;
        if (player.Me || !player.Rated) return;
        try
        {
            XingShuUICenter.OpenCredit(0, _seats[at].Id.ToString(CultureInfo.InvariantCulture), alone: true);
        }
        catch (Exception ex)
        {
            Guard.Report(ex);
        }
    }
}
