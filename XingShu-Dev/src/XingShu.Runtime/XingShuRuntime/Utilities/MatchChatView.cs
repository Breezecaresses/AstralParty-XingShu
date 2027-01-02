using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The page of this match: who plays at the left, what was said in the middle, and what one can say at the right.
internal sealed class MatchChatView
{
    private sealed class PersonRow
    {
        internal ChatPicture Head;
        internal PanelLabel Name, Second, Whisper;
        internal ChatSpot Spot;
    }

    private sealed class Word
    {
        internal GComponent Face;
        internal PanelCanvas Plate;
        internal ChatPicture Head, Expression;
        internal PanelImage Sign;
        internal PanelLabel Round, Name, Aim, Count;
        internal readonly List<PanelLabel> Parts = new List<PanelLabel>();
    }

    private sealed class Sentence
    {
        internal GComponent Face;
        internal PanelCanvas Plate;
        internal PanelLabel Text;
    }

    private sealed class Cell
    {
        internal GComponent Face;
        internal PanelCanvas Plate;
        internal ChatPicture Picture;
    }

    private readonly GComponent _root;
    private readonly MatchChatSource _source;
    private readonly ChatRuler _ruler, _small;
    private readonly Action<long> _whisper;
    private readonly Action<long, string> _aim;
    private readonly PanelCanvas _plate;
    private readonly PanelLabel _here, _words, _faces, _nobody, _nobodyHint, _readers, _only;
    private readonly List<PanelLabel> _note = new List<PanelLabel>();
    private readonly PersonRow[] _rows = new PersonRow[4];
    private readonly ChatSpot _wordsSpot, _facesSpot, _onlySpot, _allSpot;
    private readonly ChatScroll _talk, _says, _grid;
    private readonly ChatPool<Word> _bubbles;
    private readonly ChatPool<Sentence> _sentences;
    private readonly ChatPool<Cell> _cells;

    private readonly List<MatchPerson> _people = new List<MatchPerson>();
    private readonly List<MatchPiece> _pieces = new List<MatchPiece>();
    private readonly List<MatchSay> _list = new List<MatchSay>();
    private readonly List<MatchCell> _laid = new List<MatchCell>();
    private readonly List<int> _expressions = new List<int>();
    private readonly List<string> _lines = new List<string>();
    private readonly StringBuilder _say = new StringBuilder();

    private ChatSize _size;
    private MatchPlan _plan;
    private float _pixel, _lift;
    private string _saidPeople = "", _saidTalk = "", _saidPack = "";
    private int _hoverRow = -1, _hoverSay = -1, _hoverCell = -1;
    private bool _pictures, _can, _types, _end = true, _piecesAnew, _saysAnew, _cellsAnew;

    // whisper: to the conversation with this friend. aim: from now on only to this player here, or to everybody again.
    internal MatchChatView(GComponent parent, MatchChatSource source, ChatRuler ruler, Action<long> whisper, Action<long, string> aim)
    {
        _source = source;
        _ruler = ruler;
        _whisper = whisper;
        _aim = aim;
        _root = PanelParts.Group(parent, true);
        _small = new ChatRuler(_root);
        _plate = new PanelCanvas(_root);
        _here = Words(_root);
        _words = Words(_root);
        _faces = Words(_root);
        _nobody = Words(_root);
        _nobodyHint = Words(_root);
        _readers = Words(_root);
        _only = Words(_root);
        for (int i = 0; i < _rows.Length; i++)
        {
            int index = i;
            _rows[i] = new PersonRow
            {
                Head = new ChatPicture(_root), Name = Words(_root), Second = Words(_root), Whisper = Words(_root), Spot = new ChatSpot(_root, () => Person(index))
            };
        }
        _wordsSpot = new ChatSpot(_root, () => Turn(false));
        _facesSpot = new ChatSpot(_root, () => Turn(true));
        _onlySpot = new ChatSpot(_root, Only);
        _allSpot = new ChatSpot(_root, () => _aim(0L, ""));
        _talk = new ChatScroll(_root, "XINGSHU_MatchTalk", false, 110f, null);
        _bubbles = new ChatPool<Word>(MakeWord, word => PanelParts.Show(word.Face, false));
        _says = new ChatScroll(_root, "XINGSHU_MatchSays", false, 74f, Say);
        _sentences = new ChatPool<Sentence>(MakeSentence, one => PanelParts.Show(one.Face, false));
        _grid = new ChatScroll(_root, "XINGSHU_MatchGrid", false, 118f, Express);
        _cells = new ChatPool<Cell>(MakeCell, cell => PanelParts.Show(cell.Face, false));
    }

    private static PanelLabel Words(GComponent parent) => new PanelLabel(parent, PanelLabel.Words);

    // Comes onto the screen: with the last that was said.
    internal void Open() => _end = true;

    internal void Hide() => PanelParts.Show(_root, false);

    // can: the player may say something. types: in words of their own as well. anew: everything has to be drawn.
    // looked: there may be something new.
    internal bool Tick(MatchPlan plan, ChatSize size, float pixel, bool can, bool types, bool anew, bool looked)
    {
        PanelParts.Show(_root, true);
        if (anew)
        {
            _size = size;
            _pixel = pixel;
            _can = can;
            _types = types;
            _plan = plan;
            _saidPeople = _saidTalk = _saidPack = "";
            _hoverRow = _hoverSay = _hoverCell = -1;
            _talk.Show(_plan.Talk);
            looked = true;
        }
        bool drawn = false;
        looked |= _version != _source.Log.Version;
        if (looked) _source.People(_people, _types);
        if (looked) drawn |= Talk();
        if (looked)
        {
            drawn |= Pack();
            drawn |= Plate();
        }
        return drawn | Scroll();
    }

    private int _version = -1;

    // ── who plays, and everything that does not move ──

    private bool Plate()
    {
        _say.Clear();
        _say.Append(_can).Append(_pictures).Append(_hoverRow);
        if (_types) _say.Append(_source.To).Append(_source.CanType).Append(_source.State).Append(_source.Company).Append(_source.Readers).Append(Hides).Append(Hides ? _source.Log.Ready : 0);
        foreach (MatchPerson person in _people) _say.Append('|').Append(person.Id).Append(person.Name).Append(person.Head).Append(person.Second).Append(person.Talks).Append(person.Aimed);
        string said = _say.ToString();
        if (said == _saidPeople) return false;
        _saidPeople = said;
        PanelMesh mesh = _plate.Mesh;
        mesh.Clear(_pixel);
        PanelBox people = _plan.People;
        if (_plan.Short) _here.Hide();
        else
        {
            _here.Write("这局的人", _size.Say, PanelInk.Soft);
            _here.Place(people.X + 4f, people.Y + _size.Say * (.75f + PanelLabel.HalfWord));
        }
        for (int i = 0; i < _rows.Length; i++) Draw(mesh, _rows[i], i);
        Note(mesh);
        Bar(mesh);
        Switch(mesh);
        _plate.Paint(new PanelBox(people.X, people.Y, Mathf.Max(_plan.Talk.Right, _plan.Pack.Right) - people.X, people.H).Grow(1f));
        return true;
    }

    private void Draw(PanelMesh mesh, PersonRow row, int index)
    {
        if (index >= _people.Count)
        {
            row.Head.Hide();
            row.Name.Hide();
            row.Second.Hide();
            row.Whisper.Hide();
            row.Spot.Hide();
            return;
        }
        MatchPerson person = _people[index];
        PanelBox at = _plan.Person(_size, index), head = new PanelBox(at.X + 9f, at.Y + 9f, _size.Head, _size.Head);
        mesh.RoundRect(at, 14f, person.Talks && !_plan.Short && index == _hoverRow ? ChatInk.Over : ChatInk.Deep);
        ChatInk.HeadPlate(mesh, head, StatsInk.Seat[person.Seat]);
        row.Head.Show(person.Head, head.Grow(-head.W * .07f));
        float left = head.Right + 10f, right = at.Right - 10f;
        // Above the keyboard there is no room for it.
        if (person.Talks && !_plan.Short)
        {
            float wide = row.Whisper.Write(person.Aimed ? "取消" : "私聊", _size.Say, person.Aimed ? PanelInk.Ink : PanelInk.Text), high = _size.Say * 2.3f;
            var button = new PanelBox(right - wide - 28f, at.MiddleY - high * .5f, wide + 28f, high);
            mesh.RoundRect(button, 11f, PanelInk.Edge);
            mesh.RoundRect(button.Grow(-2f), 9f, person.Aimed ? ChatInk.Secret : index == _hoverRow ? 0x5485FF : ChatInk.Blue);
            row.Whisper.Place(button.MiddleX - wide * .5f, button.MiddleY + _size.Say * PanelLabel.HalfWord);
            right = button.X - 8f;
            row.Spot.Show(at);
        }
        else
        {
            row.Whisper.Hide();
            row.Spot.Hide();
        }
        ChatInk.Fit(row.Name, person.Name, _size.Words, PanelInk.Text, right - left);
        row.Name.Place(left, at.Y + at.H * .33f + _size.Words * PanelLabel.HalfWord);
        ChatInk.Fit(row.Second, person.Second, _size.Say, person.Reads ? ChatInk.Reads : PanelInk.Soft, right - left);
        row.Second.Place(left, at.Y + at.H * .73f + _size.Say * PanelLabel.HalfWord);
    }

    // Who gets to see it, below the players.
    private void Note(PanelMesh mesh)
    {
        int size = _size.Say - 1, count = 0;
        float line = size * 1.5f, room = _plan.People.W - 26f;
        string[] parts = _can ? new[] { "短语和表情，这局的人都能看到。", _types ? "打的字，装了星枢的人才能看到。好友没装也能私聊。" : "想打字，可以私聊好友。" }
            : new[] { FriendChatSource.Watching ? "观战时只能看，不能发。" : "这一局只能看，不能发。" };
        _noted.Clear();
        foreach (string part in parts)
        {
            FriendChatRules.Wrap(part, room, letter => _small.Wide(letter, size), _lines);
            _noted.AddRange(_lines);
        }
        float high = _noted.Count * line + 20f;
        var box = new PanelBox(_plan.People.X, _plan.People.Bottom - high, _plan.People.W, high);
        // On a low screen the players come first.
        bool fits = box.Y > _plan.Person(_size, _people.Count - 1).Bottom + 8f;
        if (fits) mesh.RoundRect(box, 12f, ChatInk.Deep);
        while (fits && count < _noted.Count)
        {
            if (_note.Count == count) _note.Add(Words(_root));
            _note[count].Write(_noted[count], size, PanelInk.Soft);
            _note[count].Place(box.X + 13f, box.Y + 10f + (count + .5f) * line + size * PanelLabel.HalfWord);
            count++;
        }
        for (; count < _note.Count; count++) _note[count].Hide();
    }

    private readonly List<string> _noted = new List<string>();

    private static bool Hides => FriendChatRuntime.OnlyTyped;

    // Above the box: who can read what one types, and whether the sentences and expressions are shown.
    private void Bar(PanelMesh mesh)
    {
        PanelBox bar = _plan.Bar;
        if (bar.W <= 0f)
        {
            _readers.Hide();
            _only.Hide();
            _onlySpot.Hide();
            _allSpot.Hide();
            return;
        }
        int size = _size.Say, hidden = Hides ? _source.Log.Ready : 0;
        float side = size * 1.25f, line = bar.MiddleY + size * PanelLabel.HalfWord;
        float wide = _only.Write(hidden > 0 ? "已隐藏短语和表情 " + hidden.ToString(CultureInfo.InvariantCulture) + " 条" : "隐藏短语和表情", size, Hides ? PanelInk.Text : PanelInk.Soft);
        _only.Place(bar.Right - 4f - wide, line);
        var box = new PanelBox(bar.Right - 4f - wide - 9f - side, bar.MiddleY - side * .5f, side, side);
        mesh.RoundRect(box, 7f, Hides ? PanelInk.Edge : ChatInk.HeadBack);
        mesh.RoundRect(box.Grow(-2f), 5f, Hides ? ChatInk.Pink : ChatInk.Deep);
        if (Hides)
        {
            mesh.Stroke(box.X + side * .27f, box.Y + side * .52f, box.X + side * .44f, box.Y + side * .7f, side * .075f, PanelInk.Edge);
            mesh.Stroke(box.X + side * .44f, box.Y + side * .7f, box.X + side * .75f, box.Y + side * .31f, side * .075f, PanelInk.Edge);
        }
        // A thumb needs more than what is drawn.
        _onlySpot.Show(new PanelBox(box.X - 10f, bar.MiddleY - Mathf.Max(bar.H, _plan.HasPack ? bar.H : 52f) * .5f, bar.Right - box.X + 10f, Mathf.Max(bar.H, _plan.HasPack ? bar.H : 52f)));
        float room = box.X - 24f - bar.X - 26f;
        if (_source.To != 0L)
        {
            Aimed(mesh, bar, size, room);
            return;
        }
        _allSpot.Hide();
        string said = Readers(out string less, out int color);
        if (StatsRuler.Measure(said, false, size) > room) said = less;
        ChatInk.Fit(_readers, said, size, color, room);
        _readers.Place(bar.X + 26f, line);
        mesh.Disc(bar.X + 12f, bar.MiddleY, 6f, color);
    }

    // It has to be seen at a glance that not everybody gets this, and the way back is right there.
    private void Aimed(PanelMesh mesh, PanelBox bar, int size, float room)
    {
        float cross = size * .2f, end = size * 1.3f, high = Mathf.Min(bar.H, size * 1.6f);
        bool there = _source.CanType;
        float wide = ChatInk.Fit(_readers, (there ? "只发给 " : "暂时收不到：") + _source.ToName, size, PanelInk.Ink, room + 26f - 12f - end);
        var pill = new PanelBox(bar.X, bar.MiddleY - high * .5f, 12f + wide + end, high);
        mesh.RoundRect(pill, 9f, there ? ChatInk.Secret : PanelInk.Soft);
        _readers.Place(pill.X + 12f, bar.MiddleY + size * PanelLabel.HalfWord);
        float x = pill.Right - end * .5f - 1f, y = bar.MiddleY;
        mesh.Stroke(x - cross, y - cross, x + cross, y + cross, size * .075f, PanelInk.Ink);
        mesh.Stroke(x - cross, y + cross, x + cross, y - cross, size * .075f, PanelInk.Ink);
        float tall = Mathf.Max(bar.H, _plan.HasPack ? bar.H : 52f);
        _allSpot.Show(new PanelBox(pill.X, bar.MiddleY - tall * .5f, pill.W + 8f, tall));
    }

    private string Readers(out string less, out int color)
    {
        color = PanelInk.Soft;
        if (!_source.Company) return less = "这局没有别的玩家";
        switch (_source.State)
        {
            case MatchLineState.Calling:
                return less = "正在连接";
            case MatchLineState.Lost:
                color = ChatInk.Cut;
                less = "暂时不能打字";
                return "打字聊天暂时连不上，短语和表情照常能用";
        }
        int count = _source.Readers;
        if (count == 0)
        {
            less = "还没有人能看到";
            return "还没有人能看到你打的字，对方也要装星枢";
        }
        color = ChatInk.Reads;
        less = count.ToString(CultureInfo.InvariantCulture) + " 人能看到你打的字";
        return "这局有 " + less;
    }

    private void Only()
    {
        FriendChatRuntime.OnlyTyped = !Hides;
        _end = true;
        Talk();
        Plate();
        Scroll();
        PanelParts.Finish(_root);
    }

    private void Switch(PanelMesh mesh)
    {
        if (!_plan.HasPack)
        {
            _words.Hide();
            _faces.Hide();
            _wordsSpot.Hide();
            _facesSpot.Hide();
            return;
        }
        PanelBox inner = _plan.Pack.Grow(-3f);
        mesh.RoundRect(_plan.Pack, 17f, PanelInk.Ink);
        mesh.RoundRect(inner, 14f, PanelInk.Edge);
        mesh.RoundRect(new PanelBox(inner.X, inner.Y, inner.W, _size.HeadHigh), 14f, ChatInk.Bar);
        mesh.RoundRect(new PanelBox(inner.X, inner.Y + _size.HeadHigh * .5f, inner.W, _size.HeadHigh * .5f), 0f, ChatInk.Bar);
        mesh.RoundRect(_pictures ? _plan.Faces : _plan.Words, 10f, PanelInk.Edge);
        int size = _size.Words - 1;
        float wide = _words.Write("短语", size, _pictures ? PanelInk.Soft : PanelInk.Ink);
        _words.Place(_plan.Words.MiddleX - wide * .5f, _plan.Words.MiddleY + size * PanelLabel.HalfWord);
        wide = _faces.Write("表情", size, _pictures ? PanelInk.Ink : PanelInk.Soft);
        _faces.Place(_plan.Faces.MiddleX - wide * .5f, _plan.Faces.MiddleY + size * PanelLabel.HalfWord);
        _wordsSpot.Show(_plan.Words.Grow(4f));
        _facesSpot.Show(_plan.Faces.Grow(4f));
    }

    private void Person(int index)
    {
        if (index >= _people.Count) return;
        MatchPerson person = _people[index];
        // With a friend there is a conversation that is still there after the match.
        if (person.Aimed) _aim(0L, "");
        else if (person.Friend) _whisper(person.Id);
        else if (person.Reads) _aim(person.Id, person.Name);
    }

    private void Turn(bool pictures)
    {
        if (_pictures == pictures) return;
        _pictures = pictures;
        _hoverSay = _hoverCell = -1;
        _saidPack = "";
        Pack();
        Plate();
        Scroll();
        PanelParts.Finish(_root);
    }

    // ── what was said ──

    private bool Talk()
    {
        _say.Clear();
        bool hides = _types && Hides;
        _say.Append(_source.Log.Version).Append('/').Append(_can).Append(hides);
        foreach (MatchPerson person in _people) _say.Append('|').Append(person.Id).Append(person.Name).Append(person.Head);
        // The signs of the game can come later.
        foreach (MatchSign sign in Signs) _say.Append(_source.Sign(sign) != null ? '+' : '-');
        string said = _say.ToString();
        _version = _source.Log.Version;
        if (said == _saidTalk) return false;
        bool end = _end || _saidTalk.Length == 0;
        _end = false;
        _saidTalk = said;
        float high = MatchTalkLayout.Lay(hides ? _source.Log.Typed : _source.Log.All, _size, _plan.Talk.W - 8f, Wide, sign => _source.Sign(sign) != null, _pieces);
        _lift = Mathf.Max(0f, _plan.Talk.H - high);
        _talk.Glide.Measure(high, _plan.Talk.H, true);
        if (end) _talk.Glide.End();
        _piecesAnew = true;
        if (_pieces.Count > 0)
        {
            _nobody.Hide();
            _nobodyHint.Hide();
            return true;
        }
        bool hidden = hides && _source.Log.Ready > 0;
        float wide = _nobody.Write(hidden ? "这局还没有人打字" : "这局还没有人说话", _size.Words, PanelInk.Text);
        _nobody.Place(_plan.Talk.MiddleX - wide * .5f, _plan.Talk.MiddleY - (hidden || _plan.HasPack ? _size.Say * .9f : 0f));
        wide = _nobodyHint.Write(hidden ? "短语和表情已隐藏" : _plan.HasPack ? "点右侧的短语，说第一句" : "", _size.Say, ChatInk.Time);
        _nobodyHint.Place(_plan.Talk.MiddleX - wide * .5f, _plan.Talk.MiddleY + _size.Say * 1.3f);
        return true;
    }

    private static readonly MatchSign[] Signs = (MatchSign[])Enum.GetValues(typeof(MatchSign));

    private float Wide(char letter) => _ruler.Wide(letter, _size.Words);

    private Word MakeWord()
    {
        var word = new Word { Face = PanelParts.Group(_talk.Inner) };
        word.Plate = new PanelCanvas(word.Face);
        word.Head = new ChatPicture(word.Face);
        word.Expression = new ChatPicture(word.Face);
        word.Sign = new PanelImage(word.Face);
        word.Round = Words(word.Face);
        word.Name = Words(word.Face);
        word.Aim = Words(word.Face);
        word.Count = new PanelLabel(word.Face, PanelLabel.Digits);
        return word;
    }

    private void Draw(Word word, int index)
    {
        MatchPiece piece = _pieces[index];
        MatchWord said = piece.Word;
        string name = said.Name, head = said.Head;
        int seat = ChatInk.HeadBack;
        foreach (MatchPerson person in _people)
        {
            if (person.Id != said.Who) continue;
            name = person.Name;
            head = person.Head;
            seat = StatsInk.Seat[person.Seat];
        }
        word.Face.SetXY(4f, _lift + piece.Y);
        PanelMesh mesh = word.Plate.Mesh;
        mesh.Clear(_pixel);
        float across = _plan.Talk.W - 8f;
        ChatInk.HeadPlate(mesh, piece.Head, seat);
        word.Head.Show(head, piece.Head.Grow(-piece.Head.W * .07f));
        if (piece.Time.Length > 0)
        {
            float wide = word.Round.Write(piece.Time, _size.Say, ChatInk.Time), middle = _size.Say, side = (across - wide) * .5f - 18f;
            word.Round.Place((across - wide) * .5f, middle + _size.Say * PanelLabel.HalfWord);
            if (side > 10f)
            {
                mesh.RoundRect(new PanelBox(0f, middle - 1f, side, 2f), 0f, ChatInk.Line);
                mesh.RoundRect(new PanelBox(across - side, middle - 1f, side, 2f), 0f, ChatInk.Line);
            }
        }
        else word.Round.Hide();
        bool secret = said.To != 0L;
        float aimed = 0f;
        if (!secret) word.Aim.Hide();
        else if (piece.Mine)
        {
            aimed = ChatInk.Fit(word.Aim, "私聊 " + said.ToName, _size.Say, ChatInk.Draft, piece.Bubble.Right - piece.Head.W);
            word.Aim.Place(piece.Bubble.Right + ChatTalkLayout.Rim - aimed, piece.NameMiddle + _size.Say * PanelLabel.HalfWord);
        }
        else aimed = word.Aim.Write("私聊你", _size.Say, ChatInk.Draft) + 12f;
        if (said.Failed)
        {
            float wide = word.Name.Write("没有发出", _size.Say, ChatInk.Failed);
            word.Name.Place(piece.Bubble.X - ChatTalkLayout.Rim - 10f - wide, piece.Bubble.MiddleY + _size.Say * PanelLabel.HalfWord);
        }
        else if (piece.Mine) word.Name.Hide();
        else
        {
            float left = piece.Bubble.X - ChatTalkLayout.Rim, line = piece.NameMiddle + _size.Say * PanelLabel.HalfWord;
            float wide = ChatInk.Fit(word.Name, name, _size.Say, ChatInk.Time, across - piece.Bubble.X - aimed);
            word.Name.Place(left, line);
            if (secret) word.Aim.Place(left + wide + 12f, line);
        }
        PanelBox at = piece.Bubble;
        if (piece.Expression == 0)
        {
            ChatInk.Said(mesh, at.Grow(ChatTalkLayout.Rim), 17f + ChatTalkLayout.Rim, piece.Mine, PanelInk.Ink);
            ChatInk.Said(mesh, at, 17f, piece.Mine, secret ? ChatInk.Secret : said.Typed ? piece.Mine ? PanelInk.Lit : PanelInk.Edge : piece.Mine ? ChatInk.Mine : ChatInk.Theirs);
            word.Expression.Hide();
        }
        else word.Expression.Show(FriendChatSource.Icon(piece.Expression), at);
        if (piece.Sign.W > 0f)
        {
            var box = new PanelBox(at.X + piece.Sign.X, at.Y + piece.Sign.Y, piece.Sign.W, piece.Sign.H);
            mesh.RoundRect(box, 8f, PanelInk.Ink);
            mesh.RoundRect(box.Grow(-2f), 6f, Tint(said.Sign));
            word.Sign.Show(_source.Sign(said.Sign), box.Grow(-box.W * .13f));
        }
        else word.Sign.Hide();
        Count(mesh, word, piece);
        word.Plate.Paint(new PanelBox(-4f, -2f, _plan.Talk.W, piece.High + 4f));
        while (word.Parts.Count < piece.Parts.Count) word.Parts.Add(Words(word.Face));
        for (int i = 0; i < word.Parts.Count; i++)
        {
            if (i >= piece.Parts.Count)
            {
                word.Parts[i].Hide();
                continue;
            }
            MatchPart part = piece.Parts[i];
            word.Parts[i].Write(part.Text, _size.Words, !part.Marked ? PanelInk.Ink : piece.Mine ? ChatInk.Writer : ChatInk.About);
            word.Parts[i].Place(at.X + part.X, at.Y + part.Middle + _size.Words * PanelLabel.HalfWord);
        }
        PanelParts.Show(word.Face, true);
    }

    // Several times in a row. The font with the digits has no such cross, so that one is drawn.
    private void Count(PanelMesh mesh, Word word, MatchPiece piece)
    {
        if (piece.Count.W <= 0f)
        {
            word.Count.Hide();
            return;
        }
        var box = new PanelBox(piece.Bubble.X + piece.Count.X, piece.Bubble.Y + piece.Count.Y, piece.Count.W, piece.Count.H);
        mesh.RoundRect(box, 8f, PanelInk.Ink);
        int size = MatchTalkLayout.CountSize(_size);
        float number = word.Count.Write(piece.Word.Count.ToString(CultureInfo.InvariantCulture), size, PanelInk.Text), arm = size * .17f, gap = size * .16f;
        float from = box.MiddleX - (2f * arm + gap + number) * .5f, x = from + arm, y = box.MiddleY + size * .06f;
        mesh.Stroke(x - arm, y - arm, x + arm, y + arm, size * .065f, PanelInk.Text);
        mesh.Stroke(x - arm, y + arm, x + arm, y - arm, size * .065f, PanelInk.Text);
        word.Count.Place(from + 2f * arm + gap, box.MiddleY + size * PanelLabel.HalfDigit);
    }

    private static int Tint(MatchSign sign) => sign switch
    {
        MatchSign.Fight => ChatInk.Pink,
        MatchSign.Heal => ChatInk.Heal,
        MatchSign.Coin => ChatInk.Coin,
        MatchSign.Look => 0xE2453C,
        MatchSign.Card => 0x7A4FD0,
        MatchSign.Praise => 0xFF7A2F,
        _ => ChatInk.Blue
    };

    // ── what can be said ──

    private bool Pack()
    {
        _says.Show(_plan.HasPack && !_pictures ? _plan.List : default);
        _grid.Show(_plan.HasPack && _pictures ? _plan.List : default);
        if (!_plan.HasPack) return false;
        _say.Clear();
        if (_pictures)
        {
            MatchChatSource.Expressions(_expressions);
            _say.Append('e');
            foreach (int expression in _expressions) _say.Append('|').Append(expression);
        }
        else
        {
            _source.Sentences(_list);
            _say.Append('s');
            foreach (MatchSay one in _list) _say.Append('|').Append(one.Id).Append(one.Group);
        }
        string said = _say.ToString();
        if (said == _saidPack) return false;
        _saidPack = said;
        if (_pictures)
        {
            _grid.Glide.Measure((_expressions.Count + _plan.Columns - 1) / _plan.Columns * _plan.Cell + 8f, _plan.List.H, false);
            _cellsAnew = true;
        }
        else
        {
            _says.Glide.Measure(MatchSayLayout.Lay(_list, _size, _plan.List.W - 8f, _laid), _plan.List.H, false);
            _saysAnew = true;
        }
        return true;
    }

    private Sentence MakeSentence()
    {
        var one = new Sentence { Face = PanelParts.Group(_says.Inner) };
        one.Plate = new PanelCanvas(one.Face);
        one.Text = Words(one.Face);
        return one;
    }

    private void Draw(Sentence one, int index)
    {
        MatchCell cell = _laid[index];
        one.Face.SetXY(cell.Box.X, cell.Box.Y);
        var at = new PanelBox(0f, 0f, cell.Box.W, cell.Box.H);
        PanelMesh mesh = one.Plate.Mesh;
        mesh.Clear(_pixel);
        if (cell.Id == 0)
        {
            one.Plate.Clear();
            one.Text.Write(cell.Text, _size.Say, ChatInk.Group);
            one.Text.Place(3f, at.H - _size.Say * .75f + _size.Say * PanelLabel.HalfWord);
            PanelParts.Show(one.Face, true);
            return;
        }
        bool over = index == _hoverSay, team = cell.Group == MatchGroup.Team;
        mesh.RoundRect(at, 12f, PanelInk.Ink);
        mesh.RoundRect(at.Grow(-2.5f), 9.5f, team ? over ? ChatInk.TeamOver : ChatInk.Team : over ? ChatInk.EverydayOver : ChatInk.Everyday);
        one.Plate.Paint(at);
        int size = _size.Words - 3;
        float wide = ChatInk.Fit(one.Text, cell.Text, size, PanelInk.Ink, at.W - 16f);
        one.Text.Place((at.W - wide) * .5f, at.MiddleY + size * PanelLabel.HalfWord);
        PanelParts.Show(one.Face, true);
    }

    private Cell MakeCell()
    {
        var cell = new Cell { Face = PanelParts.Group(_grid.Inner) };
        cell.Plate = new PanelCanvas(cell.Face);
        cell.Picture = new ChatPicture(cell.Face);
        return cell;
    }

    private void Draw(Cell cell, int index)
    {
        float side = _plan.Cell;
        cell.Face.SetXY(index % _plan.Columns * side, 4f + index / _plan.Columns * side);
        cell.Plate.Mesh.Clear(_pixel);
        var at = new PanelBox(3f, 3f, side - 6f, side - 6f);
        if (index == _hoverCell) cell.Plate.Mesh.RoundRect(at, 14f, 0xECE7F5);
        cell.Plate.Paint(at);
        cell.Picture.Show(FriendChatSource.Icon(_expressions[index]), at.Grow(-4f));
        PanelParts.Show(cell.Face, true);
    }

    private void Say(Vector2 at)
    {
        int index = MatchSayLayout.At(_laid, at.x, at.y);
        if (index >= 0 && MatchChatSource.Say(_laid[index].Id)) _end = true;
    }

    private void Express(Vector2 at)
    {
        int index = Picture(at);
        if (index >= 0 && MatchChatSource.Express(_expressions[index])) _end = true;
    }

    private int Picture(Vector2 at)
    {
        int column = Mathf.FloorToInt(at.x / _plan.Cell), index = column + Mathf.FloorToInt((at.y - 4f) / _plan.Cell) * _plan.Columns;
        return at.y < 4f || column < 0 || column >= _plan.Columns || index >= _expressions.Count ? -1 : index;
    }

    // ── in every frame ──

    private double _movedAt;

    private bool Scroll()
    {
        double now = ThinkingClock.RealSeconds();
        float seconds = _movedAt > 0d ? (float)Math.Min(.1d, Math.Max(0d, now - _movedAt)) : 0f;
        _movedAt = now;
        _talk.Tick(seconds);
        int first = MatchFirst(_talk.Glide.At - _lift), last = MatchFirst(_talk.Glide.At - _lift + _plan.Talk.H) + 1;
        bool drawn = _bubbles.Show(first, Math.Min(_pieces.Count, last), _piecesAnew, Draw);
        _piecesAnew = false;
        drawn |= People();
        if (!_plan.HasPack) return drawn;
        if (_pictures)
        {
            _grid.Tick(seconds);
            int over = Picture(_grid.Mouse);
            _cellsAnew |= over != _hoverCell;
            _hoverCell = over;
            int top = Math.Max(0, Mathf.FloorToInt((_grid.Glide.At - 4f) / _plan.Cell)), rows = Mathf.CeilToInt(_plan.List.H / _plan.Cell) + 1;
            drawn |= _cells.Show(top * _plan.Columns, Math.Min(_expressions.Count, (top + rows) * _plan.Columns), _cellsAnew, Draw);
            _cellsAnew = false;
            return drawn;
        }
        _says.Tick(seconds);
        Vector2 mouse = _says.Mouse;
        int say = MatchSayLayout.At(_laid, mouse.x, mouse.y);
        _saysAnew |= say != _hoverSay;
        _hoverSay = say;
        drawn |= _sentences.Show(0, _laid.Count, _saysAnew, Draw);
        _saysAnew = false;
        return drawn;
    }

    private int MatchFirst(float at) => ChatTalkLayout.First(_pieces, at);

    // Whether the mouse has come to another friend.
    private bool People()
    {
        int over = -1;
        if (!Stage.touchScreen && Stage.inst != null)
        {
            Vector2 mouse = _root.GlobalToLocal(Stage.inst.touchPosition);
            for (int i = 0; i < _people.Count && i < _rows.Length; i++)
            {
                PanelBox at = _plan.Person(_size, i);
                if (_people[i].Talks && mouse.x >= at.X && mouse.x < at.Right && mouse.y >= at.Y && mouse.y < at.Bottom) over = i;
            }
        }
        if (over == _hoverRow) return false;
        _hoverRow = over;
        return Plate();
    }
}
