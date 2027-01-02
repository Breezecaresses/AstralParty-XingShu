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
    private const float Coming = .4f, From = 60f;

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
            float side = at.H * .92f, left = box.X;
            if (picture)
            {
                _picture.Show(image, new PanelBox(box.X + 5f, -side * .5f, side, side));
                left += side + 6f;
            }
            else _picture.Hide();
            float width = _words.Write(words, size, 0, 2.2f);
            _words.Place(left + (box.Right - left - width) * .5f - (picture ? 3f : 0f), size * PanelLabel.HalfWord);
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
        internal bool Self, Bot;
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
    private readonly float[] _native = new float[8], _middles = new float[8];
    private readonly PanelGuard _guard = new PanelGuard("menu of the match");
    private GComponent _root;
    private PanelCanvas _lines;
    private PanelLabel _title, _hint;
    private PanelWait _wait;
    private string _said = "";
    private float _shownAt, _pixel;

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
            if (pane == null || pane.isDisposed || FriendChatRuntime.Covers) Clear();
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
        int others = Collect(out bool self);
        if (_players.Count == 0)
        {
            Clear();
            return;
        }
        bool any = false, anyLike = false;
        for (int i = 0; i < _players.Count; i++)
        {
            BattlePlayerData data = _players[i];
            any |= profile && Human(data);
            if (!anyLike && like && _readLike != null) anyLike = _readLike(data) != PanelLike.None;
        }
        if (!any && !anyLike)
        {
            Clear();
            return;
        }
        if (PanelParts.Lost(_root, pane))
        {
            Clear();
            Build(pane);
        }
        while (_rows.Count < _players.Count) AddRow();
        for (int i = 0; i < _players.Count; i++)
            Read(_rows[i], _players[i], self && i == others, like);
        GObject bar = pane.GetChild("n62");
        float scale = UIContentScaler.scaleFactor, top = bar != null ? PanelParts.Origin(bar).y : 187f;
        GList heads = pane.list_lockExpression;
        int known = 0;
        for (int i = 0; heads != null && i < heads.numChildren && known < others && known < _native.Length; i++)
        {
            GObject head = heads.GetChildAt(i);
            // Only the head itself, not the word below it.
            _native[known++] = head.LocalToGlobal(new Vector2(0f, EscRosterLayout.Pitch * .5f)).y / scale;
        }
        EscRosterLayout.Middles(top, _native, known, _middles, _players.Count, self);
        top = EscRosterLayout.Top(_middles[0]);
        bool phone = XingShuMobileUIHelper.IsMobile;
        float pixel = PlayerPanelRows.Pixel;
        string said = Say(profile, anyLike, phone, top);
        if (said != _said || pixel != _pixel || _wait.Over)
        {
            _said = said;
            _pixel = pixel;
            Draw(EscSize.Of(phone, _bless), profile, anyLike, self, others, top);
        }
        float coming = Mathf.Clamp01((Time.unscaledTime - _shownAt) / Coming), eased = 1f - (1f - coming) * (1f - coming);
        GRoot root = GRoot.inst;
        float notch = Mathf.Max(0f, (root.width - Screen.safeArea.width / scale) * .5f);
        _root.SetXY(PanelGrid.Snap(notch + EscRosterLayout.Margin - From * (1f - eased), pixel), PanelGrid.Snap(top, pixel));
        _root.alpha = eased;
        PanelParts.Show(_root, true);
    }

    // The others in the order the game has them at the right edge, and whoever plays here last.
    // Returns how many others there are.
    private int Collect(out bool self)
    {
        _players.Clear();
        self = false;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        List<BattlePlayerData> all = logic.battle?.PlayerDatas;
        if (all == null || logic.account == null) return 0;
        BattlePlayerData me = null;
        bool human = false;
        foreach (BattlePlayerData data in all)
        {
            if (data?.player == null || data.characterType != CharacterType.Hero) continue;
            if (logic.account.IsSelf(data.player.Id))
            {
                me = data;
                continue;
            }
            if (_players.Count >= _middles.Length - 1) continue;
            _players.Add(data);
            human |= Human(data);
        }
        // There is nothing to say about bots alone.
        if (!human) _players.Clear();
        int others = _players.Count;
        self = me != null;
        if (self) _players.Add(me);
        return others;
    }

    private static bool Human(BattlePlayerData data) => BattleProfilePolicy.CanInspectPlayer(data.player.Id, data.player.IsBot);

    private static void Read(Row row, BattlePlayerData data, bool self, bool like)
    {
        row.Player = data;
        row.Self = self;
        row.Bot = !Human(data);
        row.Like = like && _readLike != null ? _readLike(data) : PanelLike.None;
        row.Name = ColorNamePolicy.StripRichTags(data.player.GetNick() ?? "");
        row.Head = data.player.standingPainting?.ProfilePhoto ?? "";
        row.Ink = PanelInk.Text;
        for (int i = 0; i < PlayerPanelRows.All.Length; i++)
            if (PlayerPanelRows.All[i].Id == data.player.Id) row.Ink = StatsInk.Seat[i];
    }

    // Changes with everything that is drawn.
    private string Say(bool profile, bool like, bool phone, float top)
    {
        var said = new System.Text.StringBuilder();
        said.Append(profile).Append(like).Append(phone).Append(_bless).Append(Mathf.RoundToInt(top));
        for (int i = 0; i < _players.Count; i++)
        {
            Row row = _rows[i];
            said.Append('|').Append(row.Player.player.Id).Append(row.Self).Append(row.Bot).Append((int)row.Like).Append(row.Ink)
                .Append(Mathf.RoundToInt(_middles[i])).Append(row.Head).Append(row.Name);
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
        _title = new PanelLabel(_root, PanelLabel.Words, false, PanelInk.Edge);
        _hint = new PanelLabel(_root, PanelLabel.Words);
        _shownAt = Time.unscaledTime;
    }

    private void AddRow()
    {
        var row = new Row { Picture = new global::UI.TextureLoader { touchable = false, fill = FillType.Scale } };
        _root.AddChild(row.Picture);
        row.Words = new PanelLabel(_root, PanelLabel.Words, false, 0);
        row.Note = new PanelLabel(_root, PanelLabel.Words, false, 0);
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

    private void Draw(EscSize size, bool profile, bool like, bool self, int others, float top)
    {
        _wait.Begin();
        int count = _players.Count;
        float width = EscRosterLayout.Width(size, profile, like), last = _middles[count - 1] - top;
        float high = PanelGrid.Snap(EscRosterLayout.Bottom(size, last, like), _pixel);
        _root.SetSize(width, high);
        float wide = _title.Write(EscRosterLayout.Title(profile, like), size.Title, PanelInk.Text, 0f);
        _title.Place((width - wide) * .5f, EscRosterLayout.TitleBase);
        if (like)
        {
            wide = _hint.Write(EscRosterLayout.HintFor(self && _rows[others].Like == PanelLike.On), size.Hint, PanelInk.Soft);
            _hint.Place((width - wide) * .5f, EscRosterLayout.HintBase(size, last));
        }
        else _hint.Hide();
        _lines.Mesh.Clear(_pixel);
        var plate = new PanelBox(0f, 0f, width, high);
        PanelDraw.Sheet(_lines.Mesh, plate, EscRosterLayout.Corner, EscRosterLayout.Rim);
        for (int i = 0; i < count; i++)
            PanelDraw.SeatCard(_lines.Mesh, EscRosterLayout.CardAt(_middles[i] - top, width), EscRosterLayout.CardCorner,
                EscRosterLayout.SeatWide, EscRosterLayout.DotStep, _rows[i].Ink);
        if (self && others > 0)
        {
            float y = EscRosterLayout.LineY(_middles[others - 1] - top);
            _lines.Mesh.RoundRect(new PanelBox(size.Pad, y - 1f, width - 2f * size.Pad, 2f), 1f, PanelInk.Mark);
        }
        _lines.Paint(plate.Grow(EscRosterLayout.Rim + _pixel));
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (i < count) DrawRow(row, size, _middles[i] - top, EscRosterLayout.Words(size, profile, like), profile);
            else HideRow(row);
        }
    }

    private void DrawRow(Row row, EscSize size, float middle, float most, bool profile)
    {
        // The picture has room around the head in it.
        PanelBox head = EscRosterLayout.Head(size, middle).Grow(size.Head * .31f);
        row.Picture.SetXY(head.X, head.Y);
        row.Picture.SetSize(head.W, head.H);
        if (row.Picture.url != row.Head) row.Picture.url = row.Head;
        PanelParts.Show(row.Picture, true);
        float left = EscRosterLayout.WordsLeft(size) + 2f;
        string name = row.Name;
        for (int cut = name.Length; row.Words.Write(name, size.Name, row.Ink, 2.4f) > most && cut > 1;)
        {
            // Not between the two halves of one character.
            cut -= char.IsLowSurrogate(row.Name[cut - 1]) ? 2 : 1;
            name = row.Name.Substring(0, Math.Max(1, cut)) + "…";
        }
        row.Words.Place(left, EscRosterLayout.NameBase(size, middle));
        PanelBox first = EscRosterLayout.ProfileKey(size, middle);
        if (row.Bot)
        {
            row.Profile.Hide();
            row.Praise.Hide();
            row.Note.Write(EscRosterLayout.Bot, size.Key - 4, PanelInk.Soft, 2f);
            row.Note.Place(left, first.MiddleY + (size.Key - 4) * PanelLabel.HalfWord);
            return;
        }
        row.Note.Hide();
        if (profile) row.Profile.Show(first, EscRosterLayout.ProfileFace, EscRosterLayout.Profile, size.Key, false, null, _pixel);
        else row.Profile.Hide();
        if (row.Like == PanelLike.None)
        {
            row.Praise.Hide();
            return;
        }
        bool lit = row.Like != PanelLike.Off;
        NTexture picture = _wait.Need(_bless ? PlayerPanelArt.Bless(lit) : PlayerPanelArt.Thumb(lit));
        row.Praise.Show(EscRosterLayout.LikeKey(size, middle, profile), EscRosterLayout.Face(row.Like), EscRosterLayout.Like(row.Like, row.Self, _bless),
            size.Key, true, picture, _pixel);
    }

    private static void HideRow(Row row)
    {
        PanelParts.Show(row.Picture, false);
        row.Words.Hide();
        row.Note.Hide();
        row.Profile.Hide();
        row.Praise.Hide();
    }

    private void Clear()
    {
        if (_root == null) return;
        PanelParts.Drop(ref _root);
        _rows.Clear();
        _players.Clear();
        _said = "";
    }

    private void OnDestroy()
    {
        Clear();
        if (_instance == this) _instance = null;
    }
}
