using System;
using System.Collections.Generic;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// While the match goes on: who has written, or that something is not finished yet. It lies beside the turn
// counter, goes away with the panel of the game around it, and a click on it leads to the conversation.
internal sealed class FriendChatNotice
{
    // How long the words of a message are to be read.
    private const double Reading = 6d, Fading = .25d;

    private readonly Action<long, bool> _open;
    private readonly List<PanelBox> _taken = new List<PanelBox>();
    private readonly List<Rect> _rows = new List<Rect>();
    private readonly List<string> _lines = new List<string>();

    private GComponent _root, _face;
    private PanelCanvas _plate, _paper;
    private ChatPicture _head;
    private PanelLabel _words, _number, _name;
    private readonly PanelLabel[] _said = new PanelLabel[2];
    private GComponent _peek;
    private PanelButton _button;
    private ChatSpot _peekSpot;
    private bool _drawnValid, _drawnKnown;
    private long _drawnWho;
    private int _drawnUnread = -1;
    private float _drawnScale, _drawnPixel;
    private string _drawnWords = "", _drawnHead = "", _drawnLast = "", _drawnShown = "";
    private PanelBox _chipBox, _peekBox;
    private bool _peekShown, _draft;
    private long _who;
    private float _peekWidth, _peekLine;

    internal FriendChatNotice(Action<long, bool> open) => _open = open;

    private bool Seen => _root != null && PanelParts.OnScreen(_root);

    // For what looks for a place on the board.
    internal void Occupied(List<PanelBox> boxes)
    {
        if (!Seen) return;
        boxes.Add(_chipBox.Grow(ChatNoteLayout.Rim));
        if (_peekShown) boxes.Add(_peekBox);
    }

    // discreet: nobody who watches the screen learns who writes, and what.
    internal void Tick(UIBattleInfoPanel home, FriendChatSource source, MatchChatSource match, FriendChatDesk desk, bool phone, bool discreet)
    {
        // Whoever has written last, a friend or somebody in this match.
        bool here = match.Unread > 0 && (source.News.All == 0 || match.CameAt >= source.CameAt);
        int unread = here ? match.Unread : source.News.All;
        // Something begun here, or for a friend. What was open last comes first.
        bool begun = FriendChatRuntime.Typing && MatchChatSource.Says && !string.IsNullOrWhiteSpace(match.Draft), other = desk.With != 0L && !string.IsNullOrWhiteSpace(source.Draft(desk.With));
        bool draft = unread == 0 && (begun || other);
        here |= draft && begun && (desk.Match || !other);
        long who = here ? FriendChatDesk.Here : draft ? desk.With : source.News.First;
        double came = here ? match.CameAt : source.CameAt;
        if (home == null || home.isDisposed || unread == 0 && !draft || MonsterHeadBadgeHost.BoardCovered(false) || !Home(home, out PanelBox beside))
        {
            Hide();
            return;
        }
        if (PanelParts.Lost(_root, home))
        {
            Clear();
            Build(home);
        }
        _who = who;
        _draft = draft;
        ChatFriend friend = default;
        bool known = !discreet && (here ? !draft && match.Latest != null : FriendChatSource.Friend(who, out friend));
        if (here && known) friend = new ChatFriend { Name = match.Latest.Name, Head = match.Latest.Head };
        float scale = phone ? 1.2f : 1f, pixel = PlayerPanelRows.Pixel;
        string words = draft ? "继续写" : discreet ? "有新消息" : "";
        int size = PanelGrid.Font(21f * scale), digits = PanelGrid.Font(20f * scale);
        float wide = words.Length > 0 ? StatsRuler.Measure(words, false, size) / scale : 0f;
        float number = unread > 0 ? Mathf.Max(34f, StatsRuler.Measure(FriendChatNews.Number(unread), true, digits) / scale + 16f) : 0f;
        PanelBox chip = ChatNoteLayout.Chip(beside.Right + ChatNoteLayout.Rim, beside.MiddleY - ChatNoteLayout.High * scale * .5f, scale, number, wide);
        Look(home);
        chip = ChatNoteLayout.Place(chip, _taken, out float smaller);

        double now = ThinkingClock.RealSeconds();
        bool tells = known && !draft && (here || source.Came == who) && now - came < Reading;
        string last = !tells ? "" : here ? (match.Latest.Runs != null && match.Latest.Runs.Count > 0 ? (match.Latest.To != 0L ? "私聊你：" : "") + match.Latest.Runs[0].Text : "") : FriendChatSource.Last(source.Session(who), true);
        string head = known ? friend.Head ?? "" : "";
        string shown = friend.Shown ?? "";
        bool changed = !_drawnValid || _drawnWho != who || _drawnUnread != unread || _drawnKnown != known
            || _drawnScale != scale || _drawnPixel != pixel
            || !string.Equals(_drawnWords, words, StringComparison.Ordinal)
            || !string.Equals(_drawnHead, head, StringComparison.Ordinal)
            || !string.Equals(_drawnLast, last, StringComparison.Ordinal)
            || !string.Equals(_drawnShown, shown, StringComparison.Ordinal);
        if (changed)
        {
            _drawnValid = true;
            _drawnWho = who;
            _drawnUnread = unread;
            _drawnKnown = known;
            _drawnScale = scale;
            _drawnPixel = pixel;
            _drawnWords = words;
            _drawnHead = head;
            _drawnLast = last;
            _drawnShown = shown;
            Draw(chip.W / smaller, scale, draft, head, words, size, unread, number * scale);
            Write(shown, last, scale);
            PanelParts.Finish(_root);
        }
        Vector2 origin = PanelParts.Origin(home);
        _chipBox = chip;
        var at = new PanelBox(chip.X - origin.x, chip.Y - origin.y, chip.W, chip.H);
        _face.SetXY(PanelGrid.Snap(at.MiddleX, pixel), PanelGrid.Snap(at.MiddleY, pixel));
        _plateScale.SetScale(smaller, smaller);
        _button.Show(at.Grow(4f));
        PanelParts.Show(_root, true);
        _peekShown = last.Length > 0 && ChatNoteLayout.Peek(chip, scale, _peekWidth, _lines.Count, _peekLine, _taken, out _peekBox) && !HandPanelView.Over(_peekBox);
        PanelParts.Show(_peek, _peekShown);
        if (!_peekShown)
        {
            _peekSpot.Hide();
            return;
        }
        double passed = now - came;
        _peek.alpha = Mathf.Clamp01((float)Math.Min(passed / Fading, (Reading - passed) / Fading));
        _peek.SetXY(PanelGrid.Snap(_peekBox.X - origin.x, pixel), PanelGrid.Snap(_peekBox.Y - origin.y, pixel));
        _peekSpot.Show(new PanelBox(_peekBox.X - origin.x, _peekBox.Y - origin.y, _peekBox.W, _peekBox.H));
    }

    // Right of what the game has in the upper left corner. It folds all of that away for a fight.
    private static bool Home(UIBattleInfoPanel home, out PanelBox box)
    {
        box = default;
        if (Math.Abs(home.scaleX) < .01f || GRoot.inst == null) return false;
        float right = 0f, middle = 0f;
        CheckCorner(home.btn_RoundCondition, ref right, ref middle);
        CheckCorner(home.btn_VictoryCondition, ref right, ref middle);
        if (right <= 0f) return false;
        box = new PanelBox(0f, middle, right, 0f);
        return true;
    }

    private static void CheckCorner(GObject part, ref float right, ref float middle)
    {
        if (!PanelParts.OnScreen(part)) return;
        Rect at = part.TransformRect(new Rect(0f, 0f, part.width, part.height), GRoot.inst);
        if (at.xMax <= right) return;
        right = at.xMax;
        middle = at.center.y;
    }

    // What is there already, in units of the interface.
    private void Look(UIBattleInfoPanel home)
    {
        _taken.Clear();
        GRoot root = GRoot.inst;
        if (root == null) return;
        EventMonsterSpawnRuntime.BarOccupied(_taken);
        AddParts(home.com_GameModeComponent);
        AddParts(home.com_CampaignTask);
        Add(home.com_MapInfo?.btn_ShowMap);
        if (home.com_MapInfo?.showMap != null && home.com_MapInfo.showMap.selectedIndex == 1) Add(home.com_MapInfo.com_Minimap);
        Add(root.GetChild("__xs_action_nav_bar__"));
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_taken);
        Add(PlayerPanelRows.OpenTasks);
        // The player puts this one anywhere.
        Add(root.GetChild("XINGSHU_SpeedPad"));
        AddParts(TeamPickView.Cover);
        MutatorAidRuntime.Occupied(_taken);
        MonsterOrderRuntime.Occupied(_taken);
        BonnieStagesRuntime.Occupied(_taken);
        _rows.Clear();
        foreach (PanelRow row in PlayerPanelRows.All) if (row.Shown) row.Taken(_rows);
        foreach (Rect one in _rows)
        {
            Vector2 a = root.GlobalToLocal(one.min), b = root.GlobalToLocal(one.max);
            _taken.Add(new PanelBox(a.x, a.y, b.x - a.x, b.y - a.y));
        }
        if (!root.hasAnyPopup) return;
        // The list of the rounds or the description of the map, which open right there.
        for (int i = root.numChildren - 1; i >= 0; i--)
            if (root.GetChildAt(i) is GComponent part && !(part is Window) && part.sortingOrder == 0 && part.width < root.width * .9f) Add(part);
    }

    private void AddParts(GComponent whole)
    {
        if (!PanelParts.OnScreen(whole)) return;
        for (int i = 0; i < whole.numChildren; i++) Add(whole.GetChildAt(i));
    }

    private void Add(GObject part)
    {
        if (!PanelParts.OnScreen(part)) return;
        Rect at = part.TransformRect(new Rect(0f, 0f, part.width, part.height), GRoot.inst);
        if (at.width > 1f && at.height > 1f) _taken.Add(new PanelBox(at.x, at.y, at.width, at.height));
    }

    private GComponent _plateScale;

    private void Build(GComponent home)
    {
        _root = new GComponent { name = "XINGSHU_FriendChatNotice", opaque = false, visible = false };
        home.AddChild(_root);
        _peek = PanelParts.Group(_root);
        _paper = new PanelCanvas(_peek);
        _name = new PanelLabel(_peek, PanelLabel.Words);
        for (int i = 0; i < _said.Length; i++) _said[i] = new PanelLabel(_peek, PanelLabel.Words);
        _peekSpot = new ChatSpot(_root, Click);
        _face = PanelParts.Group(_root);
        // The button has the size of its face for itself.
        _plateScale = PanelParts.Group(_face);
        _plate = new PanelCanvas(_plateScale);
        _head = new ChatPicture(_plateScale);
        _words = new PanelLabel(_plateScale, PanelLabel.Words);
        _number = new PanelLabel(_plateScale, PanelLabel.Digits);
        _button = new PanelButton(_root, _face, () => _who, null, Click);
        _drawnValid = false;
    }

    private void Click() => _open(_who, _draft);

    private void Draw(float wide, float scale, bool draft, string head, string words, int size, int unread, float number)
    {
        float high = ChatNoteLayout.High * scale;
        var box = new PanelBox(-wide * .5f, -high * .5f, wide, high);
        PanelMesh mesh = _plate.Mesh;
        mesh.Clear(PlayerPanelRows.Pixel);
        mesh.RoundRect(box.Grow(2.5f * scale), 17.5f * scale, PanelInk.Ink);
        mesh.RoundRect(box, 15f * scale, PanelInk.Edge);
        mesh.RoundRect(box.Grow(-3f * scale), 12f * scale, draft ? ChatInk.Pink : PanelInk.Plate);
        float side = ChatNoteLayout.Head * scale;
        var face = new PanelBox(box.X + 6f * scale, -side * .5f, side, side);
        if (head.Length > 0)
        {
            mesh.RoundRect(face, 10f * scale, PanelInk.Ink);
            mesh.RoundRect(face.Grow(-2f * scale), 8f * scale, ChatInk.HeadBack);
            _head.Show(head, face.Grow(-side * .06f));
        }
        else
        {
            // Something that is said, by nobody in particular.
            float x = face.MiddleX, y = face.MiddleY - 2f * scale;
            var bubble = new PanelBox(x - side * .4f, y - side * .32f, side * .8f, side * .6f);
            mesh.Wedge(x - side * .25f, bubble.Bottom - 2f * scale, x + side * .05f, bubble.Bottom - 2f * scale, x - side * .22f, bubble.Bottom + side * .2f, PanelInk.Edge);
            mesh.RoundRect(bubble, 8f * scale, PanelInk.Edge);
            for (int i = -1; i <= 1; i++) mesh.Disc(x + i * side * .19f, bubble.MiddleY, side * .06f, PanelInk.Ink);
            _head.Hide();
        }
        float next = face.Right + ChatNoteLayout.Gap * scale;
        if (unread > 0)
        {
            var red = new PanelBox(next, -17f * scale, number, 34f * scale);
            mesh.RoundRect(red, 11f * scale, PanelInk.Ink);
            mesh.RoundRect(red.Grow(-3f * scale), 8f * scale, ChatInk.Pink);
            int digits = PanelGrid.Font(20f * scale);
            float of = _number.Write(FriendChatNews.Number(unread), digits, PanelInk.Text);
            _number.Place(red.MiddleX - of * .5f, digits * PanelLabel.HalfDigit);
            next = red.Right + ChatNoteLayout.Gap * scale;
        }
        else _number.Hide();
        if (words.Length > 0)
        {
            _words.Write(words, size, PanelInk.Text);
            _words.Place(next, size * PanelLabel.HalfWord);
        }
        else _words.Hide();
        _plate.Paint(box.Grow(3.5f * scale));
    }

    private void Write(string name, string last, float scale)
    {
        _lines.Clear();
        if (last.Length == 0) return;
        int size = PanelGrid.Font(21f * scale), small = PanelGrid.Font(18f * scale);
        float most = ChatNoteLayout.PeekMost * scale;
        FriendChatRules.Wrap(last, most, letter => StatsRuler.Measure(letter.ToString(), false, size), _lines);
        bool more = _lines.Count > _said.Length;
        if (more) _lines.RemoveRange(_said.Length, _lines.Count - _said.Length);
        _peekLine = size * 1.35f;
        float left = 15f * scale, top = 12f * scale;
        _peekWidth = ChatInk.Fit(_name, name, small, ChatInk.Writer, most);
        _name.Place(left, top + small * (.5f + PanelLabel.HalfWord));
        top += small + 7f * scale;
        for (int i = 0; i < _said.Length; i++)
        {
            if (i >= _lines.Count)
            {
                _said[i].Hide();
                continue;
            }
            string line = more && i == _said.Length - 1 ? _lines[i].TrimEnd() + "…" : _lines[i];
            _peekWidth = Mathf.Max(_peekWidth, ChatInk.Fit(_said[i], line, size, PanelInk.Ink, most + size));
            _said[i].Place(left, top + _peekLine * (i + .5f) + size * PanelLabel.HalfWord);
        }
        var box = new PanelBox(0f, 0f, _peekWidth + 30f * scale, _lines.Count * _peekLine + 46f * scale);
        PanelMesh mesh = _paper.Mesh;
        mesh.Clear(PlayerPanelRows.Pixel);
        mesh.RoundRect(box, 16f * scale, PanelInk.Ink);
        mesh.RoundRect(new PanelBox(0f, 0f, 22f * scale, 22f * scale), 5f * scale, PanelInk.Ink);
        mesh.RoundRect(box.Grow(-3f), 13f * scale, PanelInk.Edge);
        mesh.RoundRect(new PanelBox(3f, 3f, 20f * scale, 20f * scale), 3f * scale, PanelInk.Edge);
        _paper.Paint(box.Grow(1f));
    }

    internal void Hide()
    {
        _peekShown = false;
        PanelParts.Show(_root, false);
    }

    internal void Clear()
    {
        _peekShown = false;
        _drawnValid = false;
        PanelParts.Drop(ref _root);
    }
}
