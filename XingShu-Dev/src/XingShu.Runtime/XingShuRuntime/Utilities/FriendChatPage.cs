using System;
using System.Collections.Generic;
using System.Text;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The whole page of the chat in the menu of a match: the friends at the left, what was said in the middle,
// and the expressions of the game at the right.
internal sealed class FriendChatPage
{
    // How long it says that it is loading before it says that there is nothing.
    private const double Loading = 4d;

    private sealed class PersonRow
    {
        internal GComponent Face;
        internal PanelCanvas Plate, Over;
        internal ChatPicture Head;
        internal PanelLabel Name, Second, Number;
    }

    private sealed class Bubble
    {
        internal GComponent Face;
        internal PanelCanvas Plate;
        internal ChatPicture Head, Expression;
        internal PanelLabel Time;
        internal readonly List<PanelLabel> Lines = new List<PanelLabel>();
    }

    private sealed class Cell
    {
        internal GComponent Face;
        internal PanelCanvas Plate, Over;
        internal ChatPicture Picture;
    }

    internal readonly GComponent Root;

    private readonly FriendChatSource _source;
    private readonly FriendChatDesk _desk;
    private readonly Action _menu, _leave;
    private readonly PanelCanvas _plate, _list, _sendPlate;
    private readonly GComponent _friendly, _writing, _sendFace;
    private readonly MatchChatView _match;
    private readonly MatchChatSource _said;
    private readonly PanelLabel _turn, _turnHint, _recent, _all, _sendWords, _title, _nobody, _nobodyHint;
    private readonly ChatPicture _nobodyHead;
    private readonly PanelCanvas _nobodyPlate;
    private readonly ChatTabs _tabs;
    private readonly ChatSpot _recentSpot, _allSpot, _pinSpot;
    private readonly PanelButton _send;
    private readonly ChatScroll _people, _talk, _grid, _strip;
    private readonly ChatPool<PersonRow> _rows;
    private readonly ChatPool<Bubble> _bubbles;
    private readonly ChatPool<Cell> _cells, _packs;
    private readonly GTextInput _box, _find;

    private readonly List<ChatFriend> _friends = new List<ChatFriend>();
    private readonly List<ChatLine> _lines = new List<ChatLine>();
    private readonly List<ChatPiece> _pieces = new List<ChatPiece>();
    private readonly ChatRuler _ruler;
    private readonly StringBuilder _say = new StringBuilder();

    private ChatSize _size;
    private ChatPlan _plan;
    private MatchPlan _here;
    private double _openedAt, _lastScrollAt;
    private float _pixel;
    private string _saidPlate = "", _saidPeople = "", _saidTalk = "", _saidPack = "", _myHead = "";
    private List<CommunicateExpressionPack> _drawPacks = EmptyPacks;
    private List<int> _drawExpressions = Nothing;
    private static readonly List<CommunicateExpressionPack> EmptyPacks = new List<CommunicateExpressionPack>();
    private ChatFriend _with;
    private long _shown;
    private int _pack, _hoverRow = -1, _hoverCell = -1;
    private bool _phone, _focus, _anew = true, _packChosen, _later, _says, _types, _put;

    // menu: back to the buttons of the menu. leave: back to the match.
    internal FriendChatPage(GComponent pane, FriendChatSource source, MatchChatSource match, FriendChatDesk desk, Action menu, Action leave)
    {
        _source = source;
        _said = match;
        _desk = desk;
        _menu = menu;
        _leave = leave;
        Root = new GComponent { name = "XINGSHU_FriendChat", visible = false, sortingOrder = 100 };
        // What lies between its parts does not close the menu either.
        XingShuOverlayInput.Protect(Root);
        // A click anywhere on it takes the cursor out of the box. One goes on writing afterwards.
        Root.onTouchEnd.AddCapture((EventCallback1)(_ => _focus |= Keyboard && Boxed));
        // The box would take back what has been typed with Esc, and go on to the next one with Tab.
        Root.onKeyDown.AddCapture(Key);
        pane.AddChild(Root);
        _plate = new PanelCanvas(Root);
        _tabs = new ChatTabs(Root, tab =>
        {
            if (tab == ChatTab.Menu) _menu();
            else Switch(tab == ChatTab.Match);
        });
        _turn = new PanelLabel(Root, PanelLabel.Words);
        _turnHint = Words(Root);
        _ruler = new ChatRuler(Root);
        _match = new MatchChatView(Root, match, _ruler, Whisper, Aim);
        _friendly = PanelParts.Group(Root, true);
        _list = new PanelCanvas(_friendly);
        _recent = Words(_friendly);
        _all = Words(_friendly);
        _title = Words(_friendly);
        _nobodyPlate = new PanelCanvas(_friendly);
        _nobodyHead = new ChatPicture(_friendly);
        _nobody = Words(_friendly);
        _nobodyHint = Words(_friendly);
        _recentSpot = new ChatSpot(_friendly, () => List(false));
        _allSpot = new ChatSpot(_friendly, () => List(true));
        _pinSpot = new ChatSpot(_friendly, Pin);

        _people = new ChatScroll(_friendly, "XINGSHU_ChatPeople", false, 90f, Person);
        _rows = new ChatPool<PersonRow>(MakeRow, row => PanelParts.Show(row.Face, false));
        _talk = new ChatScroll(_friendly, "XINGSHU_ChatTalk", false, 110f, null);
        _bubbles = new ChatPool<Bubble>(MakeBubble, bubble => PanelParts.Show(bubble.Face, false));
        _grid = new ChatScroll(_friendly, "XINGSHU_ChatGrid", false, 118f, Express);
        _cells = new ChatPool<Cell>(() => MakeCell(_grid.Inner), cell => PanelParts.Show(cell.Face, false));
        _strip = new ChatScroll(_friendly, "XINGSHU_ChatPacks", true, 138f, Turn);
        _packs = new ChatPool<Cell>(() => MakeCell(_strip.Inner), cell => PanelParts.Show(cell.Face, false));

        _find = Input(_friendly, "XINGSHU_ChatFind", "搜索名字或备注", 20);
        _find.onChanged.Add((EventCallback0)Search);
        // The box is the same one for both pages.
        _writing = PanelParts.Group(Root, true);
        _box = Input(_writing, "XINGSHU_ChatBox", "", 0);
        _box.onChanged.Add((EventCallback0)Typed);
        _box.onSubmit.Add((EventCallback0)Send);
        _sendFace = PanelParts.Group(_writing);
        _sendPlate = new PanelCanvas(_sendFace);
        _sendWords = Words(_sendFace);
        _send = new PanelButton(_writing, _sendFace, () => _desk.Match ? FriendChatDesk.Here : _desk.With, null, Send);
    }

    // There is one all the time, and not one that comes onto the screen with the cursor.
    private bool Keyboard => !_phone && !GameSettings.IsRunningOnSteamDeck;

    private void Key(EventContext context)
    {
        if (context?.inputEvent == null) return;
        KeyCode key = context.inputEvent.keyCode;
        if (key != KeyCode.Escape && key != KeyCode.Tab) return;
        context.StopPropagation();
        if (key == KeyCode.Escape) _leave();
    }

    private static PanelLabel Words(GComponent parent) => new PanelLabel(parent, PanelLabel.Words);

    private static PanelLabel Digits(GComponent parent) => new PanelLabel(parent, PanelLabel.Digits);

    private static GTextInput Input(GComponent parent, string name, string hint, int most)
    {
        var input = new GTextInput { name = name, autoSize = AutoSizeType.None, verticalAlign = VertAlignType.Middle, maxLength = most };
        TextFormat format = input.textFormat;
        format.font = PanelLabel.Words;
        format.color = PanelParts.Color(PanelInk.Ink);
        input.textFormat = format;
        Hint(input, hint);
        parent.AddChild(input);
        return input;
    }

    // The keyboard of a phone has no key that sends.
    private void Hint() => Hint(_box, _desk.Match && _said.To != 0L ? "私聊，只有对方能看到" : _phone ? "输入消息" : "输入消息，回车发送");

    private static void Hint(GTextInput input, string hint) => input.promptText = "[color=#8A829E]" + hint + "[/color]";

    // Comes onto the screen. writing: the cursor goes into the box at once.
    internal void Open(bool phone, bool writing)
    {
        _phone = phone;
        _openedAt = _lastScrollAt = ThinkingClock.RealSeconds();
        _shown = -1L;
        _anew = true;
        // The keyboard of a phone covers half of the screen, so only whoever was writing gets it at once.
        _put = true;
        Look();
        _focus = (Keyboard || writing) && Boxed;
        Hint();
        _source.LoadWords();
        _source.RefreshFriends();
        _find.text = _desk.Wanted;
        _people.Glide.To(0f);
        _match.Open();
    }

    // To the page of this match, or to the friends.
    private void Switch(bool match)
    {
        if (_desk.Match == match) return;
        _desk.Match = match;
        _later = false;
        _put = true;
        Look();
        Hint();
        _focus = Keyboard && Boxed;
        _anew = true;
        if (match)
        {
            Rest(_find);
            if (!Boxed) Rest(_box);
            _match.Open();
            return;
        }
        // Whoever it is, their messages come onto the screen just now.
        _shown = -1L;
        _source.RefreshFriends();
    }

    // From the page of this match to the conversation with a friend.
    private void Whisper(long id)
    {
        _desk.Choose(id);
        _desk.All = false;
        Switch(false);
    }

    // What is typed on the page of this match is only for this player from now on, or for everybody again.
    private void Aim(long id, string name)
    {
        _later = false;
        // The keyboard of a phone still has the old text, which belongs to the one before.
        if (Stage.keyboardInput && Writes) Rest(_box);
        _said.Aim(id, name);
        Hint();
        // To each what has been begun for them, and never to the others: so at once.
        Put(_said.Draft);
        _anew = true;
        _focus = Keyboard && Boxed;
        _match.Open();
    }

    // The window is going, or has gone. What has been typed is kept with every letter.
    internal void Close()
    {
        // Without this the game would go on as if somebody was typing: nobody tells the box when the
        // window around it is taken away.
        Rest(_box);
        Rest(_find);
        _focus = _later = false;
        PanelParts.Show(Root, false);
    }

    private static void Rest(GTextInput input)
    {
        if (input.isDisposed) return;
        input.displayObject.DispatchEvent("onFocusOut", null);
        if (Stage.inst != null && Stage.inst.focus == input.displayObject) Stage.inst.focus = null;
    }

    // What one may do on the page of the match.
    private void Look()
    {
        _says = MatchChatSource.Says;
        _types = _says && FriendChatRuntime.Typing;
    }

    // There is a box to write in.
    private bool Boxed => !_desk.Match || _types;

    private int Limit => _desk.Match ? MatchLine.Limit : FriendChatSource.Limit;

    internal bool Typing => Writes || Stage.inst != null && Stage.inst.focus == _find.displayObject;

    private bool Writes => Stage.inst != null && Stage.inst.focus == _box.displayObject;

    // Whose messages are on the screen, 0 as long as there are none.
    internal long Reading => _desk.Match ? 0L : Math.Max(0L, _shown);

    internal void Tick(float width, float high, float left, float right, float keys, bool looked)
    {
        _size = ChatSize.Of(_phone);
        ChatPlan plan = ChatPlan.Make(_size, width, high, left, right, keys, _desk.All);
        float pixel = PlayerPanelRows.Pixel;
        if (_desk.Match && looked)
        {
            bool says = _says, types = _types;
            Look();
            _anew |= says != _says || types != _types;
        }
        if (_anew || pixel != _pixel || !plan.Same(_plan))
        {
            _plan = plan;
            _here = MatchPlan.Make(plan, _size, _says, _types);
            _pixel = pixel;
            _anew = true;
            Arrange();
        }
        bool drawn = false, match = _desk.Match;
        PanelParts.Show(_friendly, !match);
        PanelParts.Show(_writing, Boxed);
        if (match)
        {
            if (_put)
            {
                _put = false;
                Put(_said.Draft);
                _box.editable = true;
            }
            if (_anew || looked) drawn |= Plate();
            drawn |= _match.Tick(_here, _size, _pixel, _says, _types, _anew, looked);
        }
        else
        {
            _match.Hide();
            if (_anew || looked)
            {
                drawn |= People();
                drawn |= Conversation();
                drawn |= Plate();
                drawn |= Pack();
            }
            drawn |= Scroll();
        }
        _anew = false;
        PanelParts.Show(Root, true);
        if (drawn) PanelParts.Finish(Root);
        if (!Boxed) return;
        if (_later) Send();
        if (!_focus || UnityEngine.Input.GetMouseButton(0) || !match && _desk.With == 0L) return;
        _focus = false;
        if (Typing) return;
        // Only what is on the screen really gets the cursor. So not any sooner than here.
        _box.RequestFocus();
        AtEnd();
    }

    private void AtEnd() => _box.SetSelection((_box.text ?? "").Length, 0);

    // Another text in the box. If the cursor is in there, it has to know: it would stay beyond the end of it.
    private void Put(string text)
    {
        // The keyboard of a phone has a text of its own, and would bring back the old one.
        if (_phone && Writes) Rest(_box);
        _box.text = text;
        if (Writes) AtEnd();
    }

    private void Arrange()
    {
        _saidPlate = _saidPeople = _saidTalk = _saidPack = "";
        _hoverRow = _hoverCell = -1;
        Root.SetXY(PanelGrid.Snap(_plan.Sheet.X, _pixel), PanelGrid.Snap(_plan.Sheet.Y, _pixel));
        Root.SetSize(_plan.Sheet.W, _plan.Sheet.H);
        _people.Show(_plan.People);
        _talk.Show(_plan.Talk);
        _grid.Show(_plan.PackGrid);
        _strip.Show(_plan.PackStrip);
        PanelBox box = _desk.Match ? _here.Box : _plan.Box, send = _desk.Match ? _here.Send : _plan.Send;
        Fit(_box, box, 14f, _size.Words);
        _box.singleLine = _phone;
        _box.SubmitOnEnter = !_phone;
        _box.maxLength = Limit;
        Fit(_find, _plan.Find, _size.Words * 1.7f, _size.Words - 4);
        if (_plan.Short)
        {
            _tabs.Hide();
            _recentSpot.Hide();
            _allSpot.Hide();
            _pinSpot.Hide();
        }
        else
        {
            _tabs.Place(_plan);
            _recentSpot.Show(_plan.Recent.Grow(5f));
            _allSpot.Show(_plan.Everyone.Grow(5f));
        }
        _sendFace.SetXY(send.MiddleX, send.MiddleY);
        _send.Show(send);
    }

    private static void Fit(GTextInput input, PanelBox box, float before, int size)
    {
        if (box.W <= 0f && Stage.inst != null && Stage.inst.focus == input.displayObject) Rest(input);
        PanelParts.Show(input, box.W > 0f);
        if (box.W <= 0f) return;
        TextFormat format = input.textFormat;
        if (format.size != size)
        {
            format.size = size;
            input.textFormat = format;
        }
        input.SetXY(box.X + before, box.Y + 4f);
        input.SetSize(box.W - before - 12f, box.H - 8f);
    }

    // Everything that does not move: the sheet, the tabs, the boxes around the friends.
    private bool Plate()
    {
        bool turn = FriendChatSource.Turn(out string whose, out int seat, out bool mine), watching = FriendChatSource.Watching;
        int unread = _source.News.All, here = _desk.Match ? 0 : _said.Unread;
        bool typing = Typing, looking = Stage.inst != null && Stage.inst.focus == _find.displayObject, match = _desk.Match, sends = match ? _said.CanType : _desk.With != 0L, secret = match && _said.To != 0L;
        _say.Clear();
        _say.Append(whose).Append(seat).Append(mine).Append(turn).Append(watching).Append(unread).Append(typing).Append(looking).Append(match).Append(here)
            .Append(_desk.All).Append(secret).Append(sends).Append(_pack).Append(_plan.HasPack && FriendChatSource.Pinned(_pack));
        string said = _say.ToString();
        if (said == _saidPlate) return false;
        _saidPlate = said;
        PanelMesh mesh = _plate.Mesh;
        mesh.Clear(_pixel);
        var sheet = new PanelBox(0f, 0f, _plan.Sheet.W, _plan.Sheet.H);
        ChatInk.Sheet(mesh, sheet);
        if (_plan.Short) mesh.RoundRect(_plan.Body, 14f, ChatInk.Card);
        else _tabs.Draw(mesh, _plan, _size, match ? ChatTab.Match : ChatTab.Friends, _plan.Body, here, unread);
        Status(mesh, turn, whose, seat, mine, watching, match);
        if (match && _types) Framed(mesh, _here.Box, 15f, typing || secret ? 4f : 2.5f, secret ? ChatInk.Secret : typing ? ChatInk.Blue : PanelInk.Edge);
        _plate.Paint(sheet.Grow(3f + _pixel));
        if (!match)
        {
            mesh = _list.Mesh;
            mesh.Clear(_pixel);
            Lists(mesh);
            Framed(mesh, _plan.Box, 15f, typing && !looking ? 4f : 2.5f, typing && !looking ? ChatInk.Blue : PanelInk.Edge);
            if (_plan.HasPack) Frame(mesh);
            _list.Paint(sheet);
        }
        else if (!_types) return true;
        mesh = _sendPlate.Mesh;
        mesh.Clear(_pixel);
        PanelBox place = match ? _here.Send : _plan.Send;
        var send = new PanelBox(-place.W * .5f, -place.H * .5f, place.W, place.H);
        mesh.RoundRect(send.Grow(2.5f), 17.5f, PanelInk.Edge);
        mesh.RoundRect(send, 15f, sends ? ChatInk.Pink : PanelInk.Mark);
        _sendPlate.Paint(send.Grow(3f + _pixel));
        int size = _size.Words + 3;
        float wide = _sendWords.Write("发送", size, PanelInk.Text);
        _sendWords.Place(-wide * .5f, size * PanelLabel.HalfWord);
        return true;
    }

    private static void Framed(PanelMesh mesh, PanelBox at, float corner, float rim, int color)
    {
        mesh.RoundRect(at.Grow(rim), corner + rim, color);
        mesh.RoundRect(at, corner, PanelInk.Ink);
        mesh.RoundRect(at.Grow(-3f), corner - 3f, PanelInk.Edge);
    }

    private void Status(PanelMesh mesh, bool turn, string whose, int seat, bool mine, bool watching, bool match)
    {
        if (_plan.Short)
        {
            _turn.Hide();
            _turnHint.Hide();
            return;
        }
        PanelBox at = _plan.Status;
        int size = _size.Say + 1;
        float line = at.MiddleY + size * PanelLabel.HalfWord, right = at.Right;
        string hint = watching ? "" : !Boxed ? FriendChatSource.Returns ? "轮到你时自动切回" : "" : FriendChatSource.Returns ? "轮到你时自动切回，没打完的字会留着" : "没打完的字会留着";
        float wide = ChatInk.Fit(_turnHint, hint, size, PanelInk.Lit, at.W);
        _turnHint.Place(right - wide, line);
        right -= wide + (wide > 0f ? 24f : 0f);
        float room = right - at.X - 26f;
        string said = !turn ? "" : mine && !watching ? "现在是你的回合" : "现在是 " + whose + " 的回合";
        int color = seat >= 0 && seat < StatsInk.Seat.Length ? StatsInk.Seat[seat] : PanelInk.Soft;
        if (room < 110f || said.Length == 0)
        {
            _turn.Hide();
            return;
        }
        wide = ChatInk.Fit(_turn, said, size, color, room);
        _turn.Place(right - wide, line);
        var dot = new PanelBox(right - wide - 26f, at.MiddleY - 8f, 16f, 16f);
        mesh.RoundRect(dot, 5f, PanelInk.Ink);
        mesh.RoundRect(dot.Grow(-2f), 3f, color);
    }

    private void Lists(PanelMesh mesh)
    {
        if (_plan.Short)
        {
            _recent.Hide();
            _all.Hide();
            Finder(mesh);
            return;
        }
        mesh.RoundRect(_plan.Switch, 13f, ChatInk.Deep);
        mesh.RoundRect(_desk.All ? _plan.Everyone : _plan.Recent, 9f, PanelInk.Edge);
        int size = _size.Words - 2;
        float line = _plan.Recent.MiddleY + size * PanelLabel.HalfWord;
        float wide = _recent.Write("最近", size, _desk.All ? PanelInk.Soft : PanelInk.Ink);
        _recent.Place(_plan.Recent.MiddleX - wide * .5f, line);
        wide = _all.Write("全部好友", size, _desk.All ? PanelInk.Ink : PanelInk.Soft);
        _all.Place(_plan.Everyone.MiddleX - wide * .5f, line);
        Finder(mesh);
    }

    private void Finder(PanelMesh mesh)
    {
        PanelBox find = _plan.Find;
        if (find.W <= 0f) return;
        Framed(mesh, find, 13f, Stage.inst != null && Stage.inst.focus == _find.displayObject ? 3f : 0f, ChatInk.Blue);
        float radius = _size.Words * .3f, x = find.X + _size.Words * .85f, y = find.MiddleY - radius * .3f;
        mesh.Ring(x, y, radius - 1.6f, radius + 1.6f, 0f, 360f, ChatInk.Hint);
        mesh.Stroke(x + radius * .8f, y + radius * .8f, x + radius * 1.7f, y + radius * 1.7f, 1.9f, ChatInk.Hint);
    }

    private void Frame(PanelMesh mesh)
    {
        PanelBox pack = _plan.Pack, inner = pack.Grow(-3f);
        mesh.RoundRect(pack, 17f, PanelInk.Ink);
        mesh.RoundRect(inner, 14f, PanelInk.Edge);
        mesh.RoundRect(new PanelBox(inner.X, inner.Y, inner.W, _size.PackHead), 14f, ChatInk.Bar);
        mesh.RoundRect(new PanelBox(inner.X, inner.Y + _size.PackHead * .5f, inner.W, _size.PackHead * .5f), 0f, ChatInk.Bar);
        var strip = new PanelBox(inner.X, inner.Bottom - _size.StripHigh, inner.W, _size.StripHigh);
        mesh.RoundRect(strip, 14f, ChatInk.Strip);
        mesh.RoundRect(new PanelBox(strip.X, strip.Y, strip.W, 20f), 0f, ChatInk.Strip);
        mesh.RoundRect(new PanelBox(strip.X, strip.Y - 3f, strip.W, 3f), 0f, ChatInk.StripLine);
        float most = inner.W - _plan.Pin.W - 30f;
        ChatInk.Fit(_title, FriendChatSource.Title(_pack), _size.Words, PanelInk.Text, most);
        _title.Place(inner.X + 16f, inner.Y + _size.PackHead * .5f + _size.Words * PanelLabel.HalfWord);
        if (FriendChatSource.Starred(_pack))
        {
            _pinSpot.Hide();
            return;
        }
        ChatInk.PinMark(mesh, _plan.Pin.MiddleX, _plan.Pin.MiddleY, _size.Words * 1.1f, FriendChatSource.Pinned(_pack) ? PanelInk.Lit : ChatInk.HeadBack);
        _pinSpot.Show(_plan.Pin);
    }

    // The friends at the left.
    private void List(bool all)
    {
        if (_desk.All == all) return;
        _desk.All = all;
        if (all) _source.RefreshFriends();
        _people.Glide.To(0f);
        _anew = true;
    }

    private void Search()
    {
        if (!FriendChatSource.Possible) return;
        _desk.Wanted = _find.text ?? "";
        _people.Glide.To(0f);
        _saidPeople = "";
        People();
        Scroll();
        PanelParts.Finish(Root);
    }

    private bool People()
    {
        if (_desk.All) _source.Everyone(_friends, _desk.Wanted);
        else _source.Recent(_friends, _desk);
        if (_desk.With == 0L && _friends.Count > 0)
        {
            // The one who has written last, or whoever one has talked to last.
            long first = _source.News.First;
            _desk.Choose(first != 0L ? first : _friends[0].Id);
        }
        _say.Clear();
        _say.Append(_desk.With).Append(_desk.All);
        foreach (ChatFriend friend in _friends)
            _say.Append('|').Append(friend.Id).Append(friend.Shown).Append(friend.Head).Append(Second(friend, out _)).Append(friend.Online).Append(_source.News.Of(friend.Id));
        string said = _say.ToString();
        if (said == _saidPeople) return false;
        _saidPeople = said;
        _people.Glide.Measure(_friends.Count * _size.RowStep - 8f + 6f, _plan.People.H, false);
        _rowsAnew = true;
        return true;
    }

    private bool _rowsAnew, _piecesAnew, _cellsAnew;

    private string Second(ChatFriend friend, out int color)
    {
        bool chosen = friend.Id == _desk.With;
        color = chosen ? PanelInk.Text : friend.Online ? PanelInk.Soft : ChatInk.Gone;
        if (_desk.All || chosen) return FriendChatRules.State(friend);
        string draft = _source.Draft(friend.Id);
        if (!string.IsNullOrWhiteSpace(draft))
        {
            color = ChatInk.Draft;
            return "草稿：" + draft;
        }
        string last = FriendChatSource.Last(_source.Session(friend.Id));
        return last.Length > 0 ? last : FriendChatRules.State(friend);
    }

    private PersonRow MakeRow()
    {
        var row = new PersonRow { Face = PanelParts.Group(_people.Inner) };
        row.Plate = new PanelCanvas(row.Face);
        row.Head = new ChatPicture(row.Face);
        row.Name = Words(row.Face);
        row.Second = Words(row.Face);
        row.Over = new PanelCanvas(row.Face);
        row.Number = Digits(row.Face);
        return row;
    }

    private void DrawRow(PersonRow row, int index)
    {
        ChatFriend friend = _friends[index];
        bool chosen = friend.Id == _desk.With, here = friend.Online || chosen;
        // A little room around it for the rim of the one that is chosen.
        var at = new PanelBox(5f, 0f, _plan.People.W - 14f, _size.Row);
        row.Face.SetXY(0f, 5f + index * _size.RowStep);
        PanelMesh mesh = row.Plate.Mesh;
        mesh.Clear(_pixel);
        if (chosen)
        {
            mesh.RoundRect(at.Grow(5f), 19f, PanelInk.Ink);
            mesh.RoundRect(at.Grow(2.5f), 16.5f, PanelInk.Edge);
        }
        mesh.RoundRect(at, 14f, chosen ? ChatInk.Blue : index == _hoverRow ? ChatInk.Over : ChatInk.Deep);
        var head = new PanelBox(at.X + 9f, at.Y + 9f, _size.Head, _size.Head);
        ChatInk.HeadPlate(mesh, head);
        row.Plate.Paint(at.Grow(6f));
        row.Head.Show(friend.Head, head.Grow(-head.W * .07f), !here);
        float left = head.Right + 12f, most = at.Right - 12f - left;
        int unread = chosen ? 0 : _source.News.Of(friend.Id);
        mesh = row.Over.Mesh;
        mesh.Clear(_pixel);
        float badge = ChatInk.Badge(mesh, row.Number, unread, at.Right - 8f, at.Y + 9f + 17f, 34f);
        row.Over.Paint(new PanelBox(at.Right - 90f, at.Y, 90f, 50f));
        ChatInk.Fit(row.Name, friend.Shown, _size.Words, here ? PanelInk.Text : ChatInk.Gone, most - (badge > 0f ? badge + 4f : 0f));
        row.Name.Place(left, at.Y + at.H * .33f + _size.Words * PanelLabel.HalfWord);
        ChatInk.Fit(row.Second, Second(friend, out int color), _size.Say, color, most);
        row.Second.Place(left, at.Y + at.H * .73f + _size.Say * PanelLabel.HalfWord);
        PanelParts.Show(row.Face, true);
    }

    private void Person(Vector2 at)
    {
        int index = Mathf.FloorToInt((at.y - 5f) / _size.RowStep);
        if (index < 0 || index >= _friends.Count || (at.y - 5f) - index * _size.RowStep > _size.Row) return;
        _desk.Choose(_friends[index].Id);
        _focus = Keyboard;
        _anew = true;
    }

    // What was said in the middle.
    private bool Conversation()
    {
        if (_desk.With != 0L && !FriendChatSource.Friend(_desk.With, out _with)) _desk.With = 0L;
        bool other = _shown != _desk.With;
        if (other)
        {
            _shown = _desk.With;
            _later = false;
            _openedAt = ThinkingClock.RealSeconds();
            _source.Open(_shown);
            _myHead = FriendChatSource.MyHead;
            Put(_source.Draft(_shown));
            _box.editable = _shown != 0L;
        }
        SessionData session = _source.Session(_shown);
        FriendChatSource.Lines(session, _lines);
        bool loading = _lines.Count == 0 && session != null && session.lastTime > 0 && ThinkingClock.RealSeconds() - _openedAt < Loading;
        _say.Clear();
        _say.Append(_shown).Append('/').Append(_lines.Count).Append('/').Append(loading).Append(_with.Shown).Append(_with.Head).Append(_myHead)
            .Append(FriendChatSource.Today.DayOfYear);
        if (_lines.Count > 0) _say.Append(_lines[_lines.Count - 1].Time).Append(_lines[_lines.Count - 1].Text).Append(_lines[0].Time);
        string said = _say.ToString();
        if (said == _saidTalk) return false;
        bool end = other || _saidTalk.Length == 0;
        _saidTalk = said;
        float high = ChatTalkLayout.Lay(_lines, _size, _plan.Talk.W - 8f, FriendChatSource.Today, Wide, _pieces);
        // Short ones lie at the bottom, like in every chat.
        _lift = Mathf.Max(0f, _plan.Talk.H - high);
        _talk.Glide.Measure(high, _plan.Talk.H, true);
        if (end) _talk.Glide.End();
        _piecesAnew = true;
        Nobody(loading);
        return true;
    }

    private float _lift;

    private void Nobody(bool loading)
    {
        bool empty = _lines.Count == 0;
        PanelMesh mesh = _nobodyPlate.Mesh;
        mesh.Clear(_pixel);
        if (!empty)
        {
            _nobodyPlate.Clear();
            _nobodyHead.Hide();
            _nobody.Hide();
            _nobodyHint.Hide();
            return;
        }
        PanelBox talk = _plan.Talk;
        float side = _plan.Short ? 60f : 120f, y = talk.MiddleY - side * .9f;
        string hint = loading ? "正在读取聊天记录" : _shown == 0L ? (_desk.All ? "没有找到好友" : "还没有聊天，去“全部好友”里选一位吧") : "还没有聊过，说点什么吧";
        if (_shown != 0L)
        {
            var head = new PanelBox(talk.MiddleX - side * .5f, y, side, side);
            ChatInk.HeadPlate(mesh, head);
            _nobodyPlate.Paint(head.Grow(1f));
            _nobodyHead.Show(_with.Head, head.Grow(-side * .07f));
            float wide = ChatInk.Fit(_nobody, _with.Shown, _size.Words + 6, PanelInk.Text, talk.W);
            _nobody.Place(talk.MiddleX - wide * .5f, head.Bottom + _size.Words * 1.6f);
        }
        else
        {
            _nobodyPlate.Clear();
            _nobodyHead.Hide();
            _nobody.Hide();
        }
        float across = ChatInk.Fit(_nobodyHint, hint, _size.Say, ChatInk.Time, talk.W);
        _nobodyHint.Place(talk.MiddleX - across * .5f, y + side + _size.Words * 3f);
    }

    private float Wide(char letter) => _ruler.Wide(letter, _size.Words);

    private Bubble MakeBubble()
    {
        var bubble = new Bubble { Face = PanelParts.Group(_talk.Inner) };
        bubble.Plate = new PanelCanvas(bubble.Face);
        bubble.Head = new ChatPicture(bubble.Face);
        bubble.Expression = new ChatPicture(bubble.Face);
        bubble.Time = Words(bubble.Face);
        return bubble;
    }

    private void DrawBubble(Bubble bubble, int index)
    {
        ChatPiece piece = _pieces[index];
        bubble.Face.SetXY(4f, _lift + piece.Y);
        PanelMesh mesh = bubble.Plate.Mesh;
        mesh.Clear(_pixel);
        ChatInk.HeadPlate(mesh, piece.Head);
        bubble.Head.Show(piece.Mine ? _myHead : _with.Head, piece.Head.Grow(-piece.Head.W * .07f));
        if (piece.Expression == 0)
        {
            PanelBox at = piece.Bubble;
            ChatInk.Said(mesh, at.Grow(ChatTalkLayout.Rim), 17f + ChatTalkLayout.Rim, piece.Mine, PanelInk.Ink);
            ChatInk.Said(mesh, at, 17f, piece.Mine, piece.Mine ? PanelInk.Lit : PanelInk.Edge);
            bubble.Expression.Hide();
        }
        else bubble.Expression.Show(FriendChatSource.Icon(piece.Expression), piece.Bubble);
        bubble.Plate.Paint(new PanelBox(-4f, 0f, _plan.Talk.W, piece.High + 2f));
        if (piece.Time.Length > 0)
        {
            int size = _size.Say - 2;
            float wide = bubble.Time.Write(piece.Time, size, ChatInk.Time);
            bubble.Time.Place((_plan.Talk.W - wide) * .5f - 4f, _size.Say + size * PanelLabel.HalfWord - 2f);
        }
        else bubble.Time.Hide();
        int count = piece.Expression == 0 ? piece.Lines.Count : 0;
        while (bubble.Lines.Count < count) bubble.Lines.Add(Words(bubble.Face));
        for (int i = 0; i < bubble.Lines.Count; i++)
        {
            if (i >= count)
            {
                bubble.Lines[i].Hide();
                continue;
            }
            bubble.Lines[i].Write(piece.Lines[i], _size.Words, PanelInk.Ink);
            bubble.Lines[i].Place(piece.Bubble.X + ChatTalkLayout.Side,
                piece.Bubble.Y + ChatTalkLayout.Rise + (i + .5f) * _size.Line + _size.Words * PanelLabel.HalfWord);
        }
        PanelParts.Show(bubble.Face, true);
    }

    // The expressions at the right.
    private bool Pack()
    {
        if (!_plan.HasPack)
        {
            _title.Hide();
            return false;
        }
        List<CommunicateExpressionPack> packs = FriendChatSource.Packs;
        if (packs.Count == 0) return false;
        int at = packs.FindIndex(one => one.PackId == _pack);
        if (!_packChosen || at < 0)
        {
            // The favourites come first, but not as long as there are none.
            at = packs.Count > 1 && FriendChatSource.Starred(packs[0].PackId) && packs[0].GetExpressionList().Count == 0 ? 1 : 0;
            _pack = packs[at].PackId;
            _packChosen = true;
        }
        List<int> expressions = packs[at].GetExpressionList();
        _say.Clear();
        _say.Append(_pack).Append('/').Append(expressions.Count);
        foreach (CommunicateExpressionPack pack in packs) _say.Append('|').Append(pack.PackId).Append(FriendChatSource.Fresh(pack.PackId));
        string said = _say.ToString();
        if (said == _saidPack) return false;
        _saidPack = said;
        int rows = (expressions.Count + _plan.Columns - 1) / _plan.Columns;
        _grid.Glide.Measure(rows * _plan.Cell, _plan.PackGrid.H, false);
        float step = _size.Strip + 9f;
        _strip.Glide.Measure(packs.Count * step - 9f, _plan.PackStrip.W, false);
        _strip.Glide.Show(at * step - step, (at + 2) * step, _plan.PackStrip.W);
        _cellsAnew = true;
        // The name of it stands on the plate.
        _saidPlate = "";
        Plate();
        return true;
    }

    private static Cell MakeCell(GComponent parent)
    {
        var cell = new Cell { Face = PanelParts.Group(parent) };
        cell.Plate = new PanelCanvas(cell.Face);
        cell.Picture = new ChatPicture(cell.Face);
        cell.Over = new PanelCanvas(cell.Face);
        return cell;
    }

    private List<int> ExpressionsOf(List<CommunicateExpressionPack> packs)
    {
        if (packs == null) return Nothing;
        for (int i = 0; i < packs.Count; i++)
        {
            CommunicateExpressionPack pack = packs[i];
            if (pack != null && pack.PackId == _pack) return pack.GetExpressionList() ?? Nothing;
        }
        return Nothing;
    }

    private static readonly List<int> Nothing = new List<int>();

    private void DrawCell(Cell cell, int index)
    {
        if (index < 0 || index >= _drawExpressions.Count) return;
        float side = _plan.Cell;
        cell.Face.SetXY(index % _plan.Columns * side, index / _plan.Columns * side);
        cell.Plate.Mesh.Clear(_pixel);
        var at = new PanelBox(2f, 2f, side - 4f, side - 4f);
        if (index == _hoverCell) cell.Plate.Mesh.RoundRect(at, 14f, 0xECE7F5);
        cell.Plate.Paint(at);
        cell.Picture.Show(FriendChatSource.Icon(_drawExpressions[index]), at.Grow(-3f));
        PanelParts.Show(cell.Face, true);
    }

    private void DrawPack(Cell cell, int index)
    {
        if (index < 0 || index >= _drawPacks.Count) return;
        CommunicateExpressionPack pack = _drawPacks[index];
        float side = _size.Strip;
        var at = new PanelBox(0f, 0f, side, side);
        cell.Face.SetXY(index * (side + 9f), 0f);
        cell.Plate.Mesh.Clear(_pixel);
        if (pack.PackId == _pack) cell.Plate.Mesh.RoundRect(at, 12f, ChatInk.Picked);
        bool starred = FriendChatSource.Starred(pack.PackId);
        if (starred)
        {
            ChatInk.Star(cell.Plate.Mesh, side * .5f, side * .53f, side * .4f, PanelInk.Ink);
            ChatInk.Star(cell.Plate.Mesh, side * .5f, side * .53f, side * .29f, PanelInk.Lit);
            cell.Picture.Hide();
        }
        else cell.Picture.Show(FriendChatSource.Icon(pack.PageExpressionId), at.Grow(-side * .05f));
        cell.Plate.Paint(at);
        cell.Over.Mesh.Clear(_pixel);
        if (FriendChatSource.Fresh(pack.PackId))
        {
            cell.Over.Mesh.Disc(side - 8f, 8f, 8f, PanelInk.Ink);
            cell.Over.Mesh.Disc(side - 8f, 8f, 5.5f, ChatInk.Pink);
        }
        cell.Over.Paint(at);
        PanelParts.Show(cell.Face, true);
    }

    private void Turn(Vector2 at)
    {
        if (!FriendChatSource.Possible) return;
        int index = Mathf.FloorToInt(at.x / (_size.Strip + 9f));
        List<CommunicateExpressionPack> packs = FriendChatSource.Packs;
        if (index < 0 || index >= packs.Count) return;
        _pack = packs[index].PackId;
        FriendChatSource.Seen(_pack);
        _grid.Glide.To(0f);
        _hoverCell = -1;
        _saidPack = "";
        _anew = true;
    }

    private void Pin()
    {
        if (!FriendChatSource.Possible) return;
        FriendChatSource.Pin(_pack);
        _saidPack = "";
        _anew = true;
    }

    private void Express(Vector2 at)
    {
        if (!FriendChatSource.Possible) return;
        int column = Mathf.FloorToInt(at.x / _plan.Cell), index = column + Mathf.FloorToInt(at.y / _plan.Cell) * _plan.Columns;
        List<int> expressions = ExpressionsOf(FriendChatSource.Packs);
        if (column < 0 || column >= _plan.Columns || index < 0 || index >= expressions.Count) return;
        if (_source.Send(_desk.With, FriendChatRules.Expression(expressions[index]))) Sent();
    }

    private void Send()
    {
        if (!FriendChatSource.Possible) return;
        string text = FriendChatRules.Clean(_box.text, Limit);
        if (_desk.Match)
        {
            // Without anybody to read it, it stays in the box. The line above says why.
            _later = _said.CanType && FriendChatRules.CanSend(text) && !_source.Ready(text);
            if (_later || !_said.Type(text)) return;
            Put("");
            _said.Draft = "";
            _match.Open();
            _anew = true;
            _focus = Keyboard;
            return;
        }
        _later = _desk.With != 0L && FriendChatRules.CanSend(text) && !_source.Ready(text);
        if (_later || !_source.Send(_desk.With, text)) return;
        Put("");
        _source.Keep(_desk.With, "");
        Sent();
    }

    private void Sent()
    {
        _talk.Glide.End();
        _saidTalk = "";
        _anew = true;
        _focus = Keyboard;
    }

    private void Typed()
    {
        if (!FriendChatSource.Possible) return;
        string typed = _box.text ?? "", clean = FriendChatRules.Clean(typed, Limit);
        if (clean != typed)
        {
            _box.text = clean;
            if (Writes) AtEnd();
        }
        if (_desk.Match) _said.Draft = clean;
        else _source.Keep(_desk.With, clean);
    }

    // Moves the lists, and draws what comes into sight.
    private bool Scroll()
    {
        double now = ThinkingClock.RealSeconds();
        float passed = _lastScrollAt > 0d ? (float)Math.Min(.1d, Math.Max(0d, now - _lastScrollAt)) : 0f;
        _lastScrollAt = now;
        _people.Tick(passed);
        _talk.Tick(passed);
        bool drawn = false;

        Vector2 mouse = _people.Mouse;
        int hover = mouse.y < 0f ? -1 : Mathf.FloorToInt((mouse.y - 5f) / _size.RowStep);
        _rowsAnew |= hover != _hoverRow;
        _hoverRow = hover;
        int from = Mathf.Clamp(Mathf.FloorToInt((_people.Glide.At - 10f) / _size.RowStep), 0, _friends.Count);
        int to = Mathf.Min(_friends.Count, Mathf.CeilToInt((_people.Glide.At + _plan.People.H) / _size.RowStep) + 1);
        drawn |= _rows.Show(from, to, _rowsAnew, DrawRow);
        _rowsAnew = false;

        from = ChatTalkLayout.First(_pieces, _talk.Glide.At - _lift);
        for (to = from; to < _pieces.Count && _pieces[to].Y + _lift < _talk.Glide.At + _plan.Talk.H;) to++;
        drawn |= _bubbles.Show(from, to, _piecesAnew, DrawBubble);
        _piecesAnew = false;
        if (!_plan.HasPack) return drawn;

        _grid.Tick(passed);
        _strip.Tick(passed);
        mouse = _grid.Mouse;
        hover = mouse.y < 0f || mouse.x < 0f ? -1 : Mathf.Min(_plan.Columns - 1, Mathf.FloorToInt(mouse.x / _plan.Cell)) + Mathf.FloorToInt(mouse.y / _plan.Cell) * _plan.Columns;
        bool cells = _cellsAnew || hover != _hoverCell;
        _hoverCell = hover;
        _drawPacks = FriendChatSource.Packs;
        _drawExpressions = ExpressionsOf(_drawPacks);
        int count = _drawExpressions.Count;
        from = Mathf.Min(count, Mathf.FloorToInt(_grid.Glide.At / _plan.Cell) * _plan.Columns);
        to = Mathf.Min(count, Mathf.CeilToInt((_grid.Glide.At + _plan.PackGrid.H) / _plan.Cell) * _plan.Columns);
        drawn |= _cells.Show(from, to, cells, DrawCell);
        count = _drawPacks.Count;
        float step = _size.Strip + 9f;
        from = Mathf.Clamp(Mathf.FloorToInt(_strip.Glide.At / step), 0, count);
        to = Mathf.Min(count, Mathf.CeilToInt((_strip.Glide.At + _plan.PackStrip.W) / step));
        drawn |= _packs.Show(from, to, _cellsAnew, DrawPack);
        _cellsAnew = false;
        return drawn;
    }
}
