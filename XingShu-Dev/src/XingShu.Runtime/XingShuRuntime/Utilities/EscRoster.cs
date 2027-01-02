using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities;

// The profile and the like of every player, in the menu of a match. Two modules put something into
// it, and either of them can be switched off at any time, so each offers its part again and again.
public sealed class EscRoster : MonoBehaviour
{
    private const int Most = 8;

    // One button: a colored plate with words on it, and a picture before them.
    private sealed class Key
    {
        private readonly GComponent _face;
        private readonly PanelCanvas _plate;
        private readonly PanelImage _picture;
        private readonly PanelLabel _words;
        private readonly PanelButton _button;

        internal Key(GComponent layer, Func<long> id, Action click)
        {
            _face = PanelParts.Group(layer);
            _plate = new PanelCanvas(_face);
            _picture = new PanelImage(_face);
            _words = new PanelLabel(_face, PanelLabel.Words, false, PanelInk.Edge);
            _button = new PanelButton(layer, _face, id, null, click);
        }

        // picture: whether there is room for one. It may still be on its way.
        internal void Show(PanelBox at, int color, string words, int size, bool picture, NTexture image, float pixel)
        {
            _face.SetXY(at.MiddleX, at.MiddleY);
            var box = new PanelBox(-at.W * .5f, -at.H * .5f, at.W, at.H);
            float corner = at.H * .3f, black = EscRosterLayout.Black, white = EscRosterLayout.White;
            PanelMesh mesh = _plate.Mesh;
            mesh.Clear(pixel);
            mesh.RoundRect(box.Grow(black), corner + black, 0);
            mesh.RoundRect(box.Grow(white), corner + white, PanelInk.Edge);
            mesh.RoundRect(box, corner, color);
            _plate.Paint(box.Grow(black + pixel));
            float side = at.H * .8f, width = _words.Write(words, size, 0, 2.2f), left = -(width + (picture ? side + 8f : 0f)) * .5f;
            if (picture)
            {
                _picture.Show(image, new PanelBox(left, -side * .5f, side, side));
                left += side + 8f;
            }
            else _picture.Hide();
            _words.Place(left, size * PanelLabel.HalfWord);
            PanelParts.Show(_face, true);
            _button.Show(at.Grow(black));
        }

        internal void Hide()
        {
            PanelParts.Show(_face, false);
            _button.Hide();
        }
    }

    private sealed class Row
    {
        internal BattlePlayerData Player;
        internal bool Self, Bot, Friend;
        internal PanelLike Like;
        internal int Ink;
        internal string Name = "", Head = "";
        internal GLoader Picture;
        internal PanelLabel Words, Note;
        internal Key Profile, Praise;
    }

    private static readonly PanelNote ProfileOffered = new PanelNote(), LikeOffered = new PanelNote();
    private static Action<BattlePlayerData> _openProfile, _clickLike;
    private static Func<BattlePlayerData, PanelLike> _readLike;
    private static bool _bless;
    private static EscRoster _instance;

    private readonly List<Row> _rows = new List<Row>();
    private readonly List<BattlePlayerData> _players = new List<BattlePlayerData>();
    private readonly PanelGuard _guard = new PanelGuard("menu of the match");
    private GComponent _root;
    private PanelCanvas _lines;
    private PanelLabel _title, _hint;
    private PanelWait _wait;
    private string _said = "";
    private float _pixel;

    internal static void OfferProfile(Action<BattlePlayerData> open)
    {
        _openProfile = open;
        ProfileOffered.Leave(1f);
        Ensure();
    }

    // bless: the character for a blessing in place of the thumb.
    internal static void OfferLike(Func<BattlePlayerData, PanelLike> read, Action<BattlePlayerData> click, bool bless)
    {
        _readLike = read;
        _clickLike = click;
        _bless = bless;
        LikeOffered.Leave(1f);
        Ensure();
    }

    private static void Ensure()
    {
        if (_instance != null) return;
        GameObject host = XSRuntimeBridge.GetCanonicalHostObject();
        if (host != null) _instance = host.AddComponent<EscRoster>();
    }

    private static SettingInBattleWindow Menu() =>
        SimpleSingletonProvider<UIManager>.hasInstance ? ShownNativeWindows.Find<SettingInBattleWindow>(SimpleSingletonProvider<UIManager>.inst) : null;

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            bool profile = ProfileOffered.Value > 0f, like = LikeOffered.Value > 0f;
            UISettingInBattleWindow pane = null;
            if ((profile || like) && PlayerPanelRows.InMatch && !PlayerPanelRows.Tutorial) pane = Menu()?.contentPane as UISettingInBattleWindow;
            if (!profile && !like) MatchMenuPage.NoPeople();
            if (pane == null || pane.isDisposed) Clear();
            else Tick(pane, profile, like);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            Clear();
        }
    }

    private void Tick(UISettingInBattleWindow pane, bool profile, bool like)
    {
        // Loads the pictures, and knows who has which color.
        PlayerPanelRows.Find();
        bool self = Collect();
        bool any = false, anyLike = false;
        for (int i = 0; i < _players.Count; i++)
        {
            BattlePlayerData data = _players[i];
            any |= profile && Human(data);
            if (!anyLike && like && _readLike != null) anyLike = _readLike(data) != PanelLike.None;
        }
        if (!any && !anyLike)
        {
            MatchMenuPage.NoPeople();
            Clear();
            return;
        }
        // The place is kept under the chat as well.
        if (!MatchMenuPage.AskPeople(pane, out PanelBox column) || FriendChatRuntime.Covers)
        {
            Clear();
            return;
        }
        if (PanelParts.Lost(_root, pane))
        {
            Clear(false);
            Build(pane);
        }
        while (_rows.Count < _players.Count) AddRow();
        for (int i = 0; i < _players.Count; i++)
            Read(_rows[i], _players[i], self && i == 0, like);
        bool phone = XingShuMobileUIHelper.IsMobile;
        float pixel = PlayerPanelRows.Pixel;
        string said = Say(profile, anyLike, phone, column);
        if (said != _said || pixel != _pixel || _wait.Over)
        {
            _said = said;
            _pixel = pixel;
            Draw(EscSize.Of(phone), MenuPlan.Title(phone), profile, anyLike, column);
        }
        _root.SetXY(column.X, column.Y);
        PanelParts.Show(_root, true);
    }

    // Whoever plays here first, then the others in the order the game has them at the right edge. Says whether
    // whoever plays here is among them.
    private bool Collect()
    {
        _players.Clear();
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        List<BattlePlayerData> all = logic.battle?.PlayerDatas;
        if (all == null || logic.account == null) return false;
        bool self = false;
        foreach (BattlePlayerData data in all)
        {
            if (data?.player == null || data.characterType != CharacterType.Hero) continue;
            if (logic.account.IsSelf(data.player.Id))
            {
                self = true;
                _players.Insert(0, data);
            }
            else if (_players.Count < Most) _players.Add(data);
        }
        return self;
    }

    private static bool Human(BattlePlayerData data) => BattleProfilePolicy.CanInspectPlayer(data.player.Id, data.player.IsBot);

    private static void Read(Row row, BattlePlayerData data, bool self, bool like)
    {
        row.Player = data;
        row.Self = self;
        row.Bot = !Human(data);
        row.Friend = !self && !row.Bot && SimpleSingletonProvider<GameLogicManager>.inst.friend?.IsFriend(data.player.Id) == true;
        row.Like = like && _readLike != null ? _readLike(data) : PanelLike.None;
        row.Name = ColorNamePolicy.StripRichTags(data.player.GetNick() ?? "");
        row.Head = data.player.standingPainting?.ProfilePhoto ?? "";
        row.Ink = PanelInk.Text;
        for (int i = 0; i < PlayerPanelRows.All.Length; i++)
            if (PlayerPanelRows.All[i].Id == data.player.Id) row.Ink = StatsInk.Seat[i];
    }

    // Changes with everything that is drawn.
    private string Say(bool profile, bool like, bool phone, PanelBox column)
    {
        var said = new System.Text.StringBuilder();
        said.Append(profile).Append(like).Append(phone).Append(_bless).Append(column.W).Append('/').Append(column.H);
        for (int i = 0; i < _players.Count; i++)
        {
            Row row = _rows[i];
            said.Append('|').Append(row.Player.player.Id).Append(row.Self).Append(row.Bot).Append(row.Friend).Append((int)row.Like).Append(row.Ink)
                .Append(row.Head).Append(row.Name);
        }
        return said.ToString();
    }

    private void Build(GComponent pane)
    {
        _root = new GComponent { name = "XINGSHU_EscRoster", visible = false };
        // What lies between its buttons does not close the menu either.
        XingShuOverlayInput.Protect(_root);
        pane.AddChild(_root);
        _lines = new PanelCanvas(_root);
        _title = new PanelLabel(_root, PanelLabel.Words);
        _hint = new PanelLabel(_root, PanelLabel.Words);
    }

    private void AddRow()
    {
        var row = new Row { Picture = new global::UI.TextureLoader { touchable = false, fill = FillType.Scale } };
        _root.AddChild(row.Picture);
        row.Words = new PanelLabel(_root, PanelLabel.Words, false, 0);
        row.Note = new PanelLabel(_root, PanelLabel.Words);
        row.Profile = new Key(_root, () => Id(row), () => Open(row));
        row.Praise = new Key(_root, () => Id(row), () => _clickLike?.Invoke(row.Player));
        _rows.Add(row);
    }

    private static long Id(Row row) => row.Player?.player?.Id ?? 0L;

    private static void Open(Row row)
    {
        BattlePlayerData player = row.Player;
        if (player == null) return;
        // At once: the menu that fades out slowly would still be among the open windows of the
        // game when the profile comes, and stay there.
        Menu()?.HideImmediately();
        _openProfile?.Invoke(player);
    }

    private void Draw(EscSize size, int title, bool profile, bool like, PanelBox column)
    {
        _wait.Begin();
        int count = _players.Count;
        _root.SetSize(column.W, column.H);
        float wide = _title.Write(EscRosterLayout.Title, title, PanelInk.Text), middle = MenuPlan.HeadMiddle;
        _title.Place(4f, middle + title * PanelLabel.HalfWord);
        if (like)
        {
            int small = size.Note - 1;
            bool own = count > 0 && _rows[0].Self && _rows[0].Like == PanelLike.On;
            float most = column.W - 4f - wide - 30f, hint = _hint.Write(own ? EscRosterLayout.SelfHint : EscRosterLayout.Hint, small, PanelInk.Soft);
            if (hint > most) hint = _hint.Write(EscRosterLayout.ShortHint, small, PanelInk.Soft);
            _hint.Place(column.W - 4f - hint, middle + small * PanelLabel.HalfWord);
        }
        else _hint.Hide();
        _lines.Mesh.Clear(_pixel);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (i < count) DrawRow(_rows[i], size, MenuPlan.CardAt(column.W, column.H, i, count), profile, like);
            else HideRow(_rows[i]);
        }
        _lines.Paint(new PanelBox(0f, 0f, column.W, column.H).Grow(_pixel));
        PanelParts.Finish(_root);
    }

    private void DrawRow(Row row, EscSize size, PanelBox at, bool profile, bool like)
    {
        // One can look at one's own profile as well.
        bool praise = row.Like != PanelLike.None, opens = profile && !row.Bot;
        string note = row.Self ? EscRosterLayout.Self : row.Bot ? EscRosterLayout.Bot : row.Friend ? EscRosterLayout.Friend : "";
        float beside = note.Length > 0 ? row.Note.Write(note, size.Note, PanelInk.Soft) : 0f;
        EscCard card = EscRosterLayout.Lay(size, at, opens, praise, beside);
        PanelDraw.SeatCard(_lines.Mesh, at, EscRosterLayout.CardCorner, card.SeatWide, EscRosterLayout.DotStep, row.Ink, ChatInk.Deep);
        // The picture has room around the head in it.
        PanelBox head = card.Head.Grow(card.Head.W * .31f);
        row.Picture.SetXY(head.X, head.Y);
        row.Picture.SetSize(head.W, head.H);
        if (row.Picture.url != row.Head) row.Picture.url = row.Head;
        PanelParts.Show(row.Picture, true);
        ChatInk.Fit(row.Words, row.Name, size.Name, row.Ink, card.NameMost, 2.4f);
        // Without anything below it the name stands in the middle.
        bool alone = note.Length == 0 && card.NoteLeft == card.WordsLeft;
        row.Words.Place(card.WordsLeft, (alone ? at.MiddleY : card.NameMiddle) + size.Name * PanelLabel.HalfWord);
        if (note.Length > 0) row.Note.Place(card.NoteLeft, card.NoteMiddle + size.Note * PanelLabel.HalfWord);
        else row.Note.Hide();
        if (opens) row.Profile.Show(card.Profile, EscRosterLayout.ProfileFace, EscRosterLayout.Profile, size.Key, false, null, _pixel);
        else row.Profile.Hide();
        if (!praise)
        {
            row.Praise.Hide();
            return;
        }
        bool lit = row.Like != PanelLike.Off;
        NTexture picture = _wait.Need(_bless ? PlayerPanelArt.Bless(lit) : PlayerPanelArt.Thumb(lit));
        row.Praise.Show(card.Like, EscRosterLayout.Face(row.Like), EscRosterLayout.Like(row.Like, row.Self, _bless), size.Key, true, picture, _pixel);
    }

    private static void HideRow(Row row)
    {
        PanelParts.Show(row.Picture, false);
        row.Words.Hide();
        row.Note.Hide();
        row.Profile.Hide();
        row.Praise.Hide();
    }

    private void Clear(bool all = true)
    {
        if (_root == null) return;
        PanelParts.Drop(ref _root);
        _rows.Clear();
        if (all) _players.Clear();
        _said = "";
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        MatchMenuPage.NoPeople();
        Clear();
        if (_instance == this) _instance = null;
    }
}
