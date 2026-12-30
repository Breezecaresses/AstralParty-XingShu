using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// Which of the two pictures each character has, or each skin of a character. The page only says who has a choice of their
/// own. The two pictures are often hard to tell apart when they are small, so they are chosen in a window as large as the
/// one of the ball. There it goes from left to right: the character, the skin, the picture. Where the pictures of a skin were
/// replaced over time, all editions stand below them: a click on one shows it, a click on the picture takes what it shows.
/// </summary>
internal sealed partial class CenterWindow
{
    private const string CastFeature = "portrait-choice", CastItem = "who";
    // The pictures are 420 by 684 with a clear edge all around. Only what is inside of it is shown.
    private const float ArtWide = 420f, ArtHigh = 684f, ArtEdgeX = 10f, ArtEdgeY = 3f;
    // That of a fight is much wider. The figure stands a little left of its middle.
    private const float FightWide = 1568f, FightHigh = 900f, FightMiddle = .46f;
    private const float CastWide = 336f, CastEdge = 8f, CastFoot = 50f, CastGap = 14f, CastFollow = 60f;
    private const float CastHigh = CastWide * (ArtHigh - 2f * ArtEdgeY) / (ArtWide - 2f * ArtEdgeX);
    private const float CastCard = CastEdge + CastHigh + CastFoot, CastCards = 2f * (CastWide + 2f * CastEdge) + CastGap;
    // The skins stand in a column before the pictures. Where there are six of them they are a little lower, so that all can be seen.
    private const float SkinWide = 116f, SkinHigh = 112f, SkinLeast = 95f, SkinGap = 5f;
    private const float CastSide = SkinWide + CastGap + CastCards + 52f;
    // Where the little figure and the words are while there is no picture to be seen.
    private const float CoverHead = 172f, CoverWords = 320f;
    // Between a picture and what it is called: which edition it is in two lines, and all of them to choose from.
    private const float EditionLine = 21f, EditionHigh = 48f, EditionGap = 6f, EditionRoom = 2f * EditionLine + EditionHigh + 2f * EditionGap;
    private const int CastAcross = 5, CastShown = 5;

    // What the three choices are called, by their number.
    private static readonly string[] Versions = { "跟随游戏", "纯真天使", "正常版" };

    private bool _casting, _castSeek;
    // Who is looked at, and which of the skins, 0 for all of them. It stays when the window is opened again.
    private int _castWho, _castSkin;
    // The skin whose usual picture was asked for while the game is on the angels. The picture of any other is covered.
    private int _castBare;
    // The edition that is looked at in each version, by its Choice. 0 is the one that was chosen, or that of the game.
    private readonly int[] _castSeen = new int[3];

    private CenterBinding[] Choices() => _world.Store.Item(CastFeature, CastItem)?.Each ?? new CenterBinding[0];

    private int CastCount(CenterBinding[] each) => Math.Min(_world.Portraits.Count, each.Length);

    // The places of those that have a choice of their own.
    private List<int> CastOwn(CenterBinding[] each)
    {
        var own = new List<int>();
        for (int i = 0, all = CastCount(each); i < all; i++)
            if (Now(each[i]) != 0) own.Add(i);
        return own;
    }

    // The skins of one character do not have the same version.
    private static string Version(int choice) => choice < 0 ? "分皮肤" : choice < CenterEdition.Step ? Versions[choice] : Versions[choice % CenterEdition.Step] + "第 " + choice / CenterEdition.Step + " 版";

    // The same for a badge.
    private static string Short(int choice) => choice < CenterEdition.Step ? Version(choice) : (choice % CenterEdition.Step == 1 ? "天使" : "正常") + "·第" + choice / CenterEdition.Step + "版";

    // What the game shows of a skin with a choice. Without an angel version it is always the usual one.
    private int Shows(CenterSkin skin, int choice, bool idle)
    {
        if (idle || choice == 0) choice = CastGame;
        else if (choice >= CenterEdition.Step && !_world.EditionReady(skin.IdOf(choice))) choice %= CenterEdition.Step;
        return skin.Single && choice == 1 ? 2 : choice;
    }

    // Whoever was searched for by name, or by that of a skin, alone or after the name. When several skins are called like that it is none of them, and
    // there is only something to be found (any).
    private CenterPortrait Sought(out int skin, out bool any)
    {
        skin = 0;
        string looked = Bare(Query);
        CenterPortrait who = looked.Length == 0 ? null : _world.Portraits.Find(one => Bare(one.Name).Contains(looked));
        any = who != null;
        if (any || looked.Length == 0) return who;
        int found = 0;
        foreach (CenterPortrait one in _world.Portraits)
            foreach (CenterSkin worn in one.Both)
            {
                if (!Bare(one.Name + worn.Name).Contains(looked)) continue;
                who = one;
                skin = worn.Id;
                found++;
            }
        any = found > 0;
        if (found == 1) return who;
        skin = 0;
        return null;
    }

    // The version that the switch of the game stands for.
    private int CastGame => _world.AngelNow ? 1 : 2;

    private void BeginCasting(int who, int skin = 0)
    {
        _casting = _castSeek = true;
        // Anew every time: others may be watching the screen, and that is what the switch of the game is on for.
        _castBare = 0;
        Array.Clear(_castSeen, 0, _castSeen.Length);
        if (who != 0) LookAt(who, skin);
        Stale = true;
    }

    // Every other picture is covered again, that of another skin as well.
    private void LookAt(int who, int skin)
    {
        if (_castWho != who || _castSkin != skin)
        {
            _castBare = 0;
            Array.Clear(_castSeen, 0, _castSeen.Length);
        }
        _castWho = who;
        _castSkin = skin;
        Stale = true;
    }

    private void EndCasting()
    {
        _casting = false;
        Stale = true;
    }

    // ── The page ──

    // The place for the characters is there without any, so that nothing moves when the defaults are put back.
    private float DrawCast(CenterNode line, CenterBinding binding, float w, bool idle, bool found)
    {
        const float Gap = 6f, High = 140f;
        CenterBinding[] each = binding.Each;
        List<CenterPortrait> all = _world.Portraits;
        int count = CastCount(each);
        List<int> own = CastOwn(each);
        string game = Versions[CastGame], name = "单独设置了 " + own.Count + " 个角色", hint = null, empty = null;
        if (count == 0)
        {
            name = "单独设置的角色";
            empty = _world.PortraitsNote;
        }
        else if (own.Count == 0)
        {
            name = "全部跟随游戏";
            hint = count + " 个角色都按游戏的设置，现在是" + game;
            empty = "单独设置的角色会显示在这里";
        }
        else
        {
            hint = own.Count == count ? "没有角色跟随游戏" : "其余 " + (count - own.Count) + " 个跟随游戏，现在是" + game;
        }
        int across = Math.Max(3, Math.Min(CastShown, own.Count));
        float y = Above(line, w, name, hint, found), cell = (w - (across - 1) * Gap) / across;
        if (empty != null)
        {
            line.Box(CenterPlate.Hollow, 0f, y, w, High);
            line.Add(new CenterNode(CenterShape.Text, 10f, y, w - 20f, High) { Text = empty, Size = 16f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle });
        }
        for (int i = 0; i < Math.Min(own.Count, CastShown); i++)
        {
            float x = i * (cell + Gap);
            int more = own.Count - i;
            if (i == CastShown - 1 && more > 1)
            {
                CenterNode rest = line.Group(x, y, cell, High, "rest");
                rest.Plate = CenterPlate.PickOn;
                rest.Click(() => BeginCasting(0), "还有 " + more + " 个");
                rest.Words("还有", 0f, 44f, cell, 24f, 15f, CenterInk.Soft, CenterAlign.Middle);
                rest.Words(more + " 个", 0f, 68f, cell, 28f, 19f, CenterInk.White, CenterAlign.Middle);
                break;
            }
            CenterPortrait one = all[own[i]];
            CastCell(line, x, y, cell, High, one.Name, one.Id, null, Now(each[own[i]]), false, idle, one.Id.ToString(), () => BeginCasting(one.Id));
        }
        y += High + 10f;
        if (count == 0) return y + 4f;
        CenterPortrait sought = Sought(out int skin, out _);
        string called = sought == null ? "" : skin == 0 ? sought.Name : sought.Name + " " + sought.Both.Find(one => one.Id == skin).Name;
        string look = sought == null ? "看图选择版本" : "看图选择“" + Cut(called, 19f, w - 220f) + "”的版本";
        ButtonAt(line, look, 0f, y, w, 52f, false, () => BeginCasting(sought?.Id ?? 0, skin));
        return y + 64f;
    }

    // A character or a skin, with what was chosen for it like a badge under the figure. The others are quiet and only have
    // their name. A skin has a little picture of its own (icon).
    private void CastCell(CenterNode into, float x, float y, float w, float h, string name, int figure, string icon, int choice, bool now, bool idle, string key, Action press)
    {
        CenterNode cell = into.Group(x, y, w, h, key);
        cell.Plate = choice != 0 ? CenterPlate.PickOn : CenterPlate.PickOff;
        cell.Click(press, name + "，" + Version(choice));
        // Whole pixels for each of the 16 cells of a figure.
        bool small = h < 120f;
        float head = h < SkinHigh ? 48f : small || w < 96f ? 64f : 80f, words = small ? 15f : 16f, top = (h - head - (small ? 42f : 40f)) * .5f + 1f;
        CenterNode who = new CenterNode(CenterShape.Head, (w - head) * .5f, top, head, head) { Value = figure };
        if (!string.IsNullOrEmpty(icon))
        {
            // The figure is seen until the game has read the little picture.
            CenterNode art = cell.Add(new CenterNode(CenterShape.Art, who.X, top, head, head) { Text = icon });
            who.X = who.Y = 0f;
            who.Alpha = .45f;
            art.Add(who);
        }
        else
        {
            cell.Add(who);
        }
        if (choice != 0)
        {
            string badge = Short(choice);
            float most = w - 12f, wide = Math.Min(most, Math.Max(78f, Wide(badge, 14f) + 12f));
            if (choice >= CenterEdition.Step && Wide(badge, 14f) > most) badge = "第" + choice / CenterEdition.Step + "版";
            CenterNode tag = cell.Group((w - wide) * .5f, top + head - 8f, wide, small ? 22f : 24f);
            tag.Plate = idle ? CenterPlate.PickedIdle : CenterPlate.Picked;
            tag.Words(badge, 0f, 0f, wide, tag.H, 14f, idle ? CenterInk.White : CenterInk.OnYellow, CenterAlign.Middle);
        }
        cell.Words(Cut(name, words, w - 8f), 3f, top + head + 18f, w - 6f, 22f, words, choice != 0 || now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
        if (now) cell.Box(CenterPlate.PartRing, 0f, 0f, w, h);
    }

    // ── The window ──

    private void DrawCasting(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Click(EndCasting, "关闭");
        shade.Quiet = true;
        float inner = PageWidth - 2f * Border, y = Border + 14f, body = PageHeight - 2f * Border - Header, side = Border + inner - CastSide;
        CenterFeature feature = CenterCatalog.Find(CastFeature);
        CenterBinding[] each = Choices();
        int count = CastCount(each);
        bool idle = !IsOn(feature);
        // Whoever comes back into the list, or turns the switch on again, starts with the picture covered.
        if (count == 0 || !_world.AngelNow) _castBare = 0;
        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, PageScale());
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        float title = Wide(feature.Name, 30f);
        window.Words(feature.Name, Border + 26f, y, title + 4f, 48f, 30f, CenterInk.White);
        const string How = "先点角色，再点皮肤和要用的立绘。对局里自己的立绘马上更换，其他已经打开的界面重新打开后才会更换。";
        if (count > 0) window.Add(new CenterNode(CenterShape.Text, Border + 26f + title + 18f, y, Wide(How, 17f, true) + 4f, 48f) { Text = How, Size = 17f, Color = CenterInk.Soft, Plain = true });
        float right = Border + inner - 68f;
        Square(window, "close", right, y, "关闭", EndCasting);
        if (idle)
        {
            const string Words = "没有启用，设置暂不生效";
            float button = ButtonWidth("启用"), wide = Wide(Words, 16f, true) + 34f;
            right -= 12f + button;
            ButtonAt(window, "启用", right, y, button, 48f, true, () => Flip(feature));
            right -= 10f + wide;
            window.Box(CenterPlate.Notice, right, y, wide, 48f);
            window.Add(new CenterNode(CenterShape.Text, right + 16f, y, wide - 30f, 48f) { Text = Words, Size = 16f, Plain = true });
        }

        window.Box(CenterPlate.Side, side, Border + Header, CastSide, body);
        window.Box(CenterPlate.Ruler, side, Border + Header, 4f, body);
        if (count == 0)
        {
            window.Prose(_world.PortraitsNote, Border + 26f, Border + Header + 24f, side - Border - 50f, 60f, 18f, CenterInk.Soft);
            return;
        }
        List<CenterPortrait> all = _world.Portraits;
        int now = all.FindIndex(one => one.Id == _castWho);
        if (now < 0 || now >= count)
        {
            List<int> own = CastOwn(each);
            now = own.Count > 0 ? own[0] : 0;
            LookAt(all[now].Id, 0);
        }
        DrawCastList(window, Border + 16f, Border + Header + 14f, side - Border - 24f, PageHeight - Border, each, count, now, idle);
        DrawCastOne(window, side + 28f, Border + Header + 16f, CastSide - 52f, all[now], each[now], idle);
        _castSeek = false;
    }

    private void DrawCastList(CenterNode window, float x, float y, float w, float low, CenterBinding[] each, int count, int now, bool idle)
    {
        const float Gap = 8f, High = 140f;
        // Where the bar is once there are more than fit. A click there does not reach the cells.
        float bar = _world.IsMobile ? 20f : 16f;
        List<CenterPortrait> all = _world.Portraits;
        int own = CastOwn(each).Count;
        string rest = own == count ? "没有角色" : "其余 " + (count - own) + " 个";
        string[] parts = own == 0 ? new[] { "全部" + Versions[0] } : new[] { "单独设置了", "#" + own, "个，" + rest + Versions[0] };
        float at = x + 6f;
        // The number is as yellow as the badges it counts.
        foreach (string part in parts)
        {
            bool number = part[0] == '#';
            string text = number ? part.Substring(1) : part;
            float size = number ? 22f : 17f, wide = Wide(text, size, !number);
            window.Add(new CenterNode(CenterShape.Text, at, y, wide + 4f, 36f) { Text = text, Size = size, Plain = !number, Color = !number ? CenterInk.Soft : idle ? CenterInk.White : CenterInk.Yellow });
            at += wide + 5f;
        }
        const string Others = "未列出的角色没有其他版本";
        float others = Wide(Others, HintSize, true) + 4f;
        window.Add(new CenterNode(CenterShape.Text, x + w - bar - others, y, others, 36f) { Text = Others, Size = HintSize, Color = CenterInk.Soft, Plain = true });
        y += 44f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, low - y, "cast"));
        float cell = (w - 5f - bar - (CastAcross - 1) * Gap) / CastAcross;
        for (int i = 0; i < count; i++)
        {
            CenterPortrait one = all[i];
            float left = 5f + i % CastAcross * (cell + Gap), top = 5f + i / CastAcross * (High + Gap);
            CastCell(scroll, left, top, cell, High, one.Name, one.Id, null, Now(each[i]), i == now, idle, one.Id.ToString(), () =>
            {
                if (_castWho != one.Id) LookAt(one.Id, 0);
            });
            if (i != now || !_castSeek) continue;
            scroll.KeepFrom = Math.Max(0f, top - 5f);
            scroll.KeepTo = top + High + 8f;
        }
        scroll.Content = 5f + (count + CastAcross - 1) / CastAcross * (High + Gap) + 6f;
    }

    // Everything about the one that is looked at: its skins, and the three choices for all of them or for one.
    private void DrawCastOne(CenterNode window, float x, float y, float w, CenterPortrait who, CenterBinding whole, bool idle)
    {
        int both = Math.Min(who.Both.Count, whole.Each.Length), at = -1;
        // With only one skin to choose for there is nothing to tell apart.
        bool many = both > 1;
        for (int i = 0; many && i < both; i++)
            if (who.Both[i].Id == _castSkin) at = i;
        // It is no longer there, or the only one.
        if (at < 0 && _castSkin != 0) LookAt(who.Id, 0);
        // For all of them, one where the difference can be seen without a fight.
        CenterSkin shown = at >= 0 ? who.Both[at] : who.Both.Find(one => !one.Fight && one.Angel != one.Usual) ?? who.Both.Find(one => !one.Single) ?? who.Both[0];
        // With all of them it can become another one by itself, when the game reads its tables again.
        if (_castBare != shown.Id) _castBare = 0;
        CenterBinding choice = at >= 0 ? whole.Each[at] : whole;

        string name = Cut(who.Name, 29f, w * .5f), some = !many
            ? who.Skins > 1 ? who.Skins + " 套皮肤里，只有这套有其他版本" : "只有一套皮肤"
            : (both >= who.Skins ? who.Skins + " 套皮肤都有其他版本" : who.Skins + " 套皮肤里，这 " + both + " 套有其他版本") + "，可以分别选择";
        string about = many && at < 0
            ? (Now(whole) < 0 ? "各套皮肤的设置不同，在这里选择会全部改成一样，图中是" : "正在设置全部皮肤，图中是") + shown.Name
            : "正在设置" + shown.Name + (shown.Single ? "，没有纯真天使版本" : shown.Fight ? shown.Elsewhere ? "，图中是应战时的画面" : "，只有应战时的画面不同" : shown.Angel == shown.Usual ? "，只有技能动画等画面不同" : "");
        float wide = Wide(name, 29f) + 2f;
        window.Words(name, x, y - 3f, wide, 36f, 29f, CenterInk.White);
        window.Add(new CenterNode(CenterShape.Text, x + wide + 12f, y + 2f, w - wide - 12f, 32f) { Text = some, Size = HintSize, Color = CenterInk.Soft, Plain = true });
        window.Add(new CenterNode(CenterShape.Text, x, y + 32f, w, 28f) { Text = Cut(about, 17f, w), Size = 17f, Color = CenterInk.White, Plain = true });

        y += 66f;
        DrawSkins(window, x, y, CastCard + 12f + CastFollow, who, whole, both, many, at, idle);
        x += SkinWide + CastGap;
        float card = CastWide + 2f * CastEdge;
        // With several skins at once there is no edition to choose: another skin has others.
        bool each = !many || at >= 0;
        DrawVersion(window, x, y, card, who, shown, choice, 1, each, idle);
        DrawVersion(window, x + card + CastGap, y, card, who, shown, choice, 2, each, idle);

        y += CastCard + 12f;
        bool follows = Now(choice) == 0;
        int ink = follows && !idle ? CenterInk.OnYellow : CenterInk.White;
        CenterNode follow = window.Group(x, y, CastCards, CastFollow, "follow");
        follow.Plate = !follows ? CenterPlate.PickOn : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn;
        follow.Click(() => Take(who, choice, 0), Versions[0]);
        follow.Words(Versions[0], 18f, 0f, 100f, CastFollow, 22f, ink);
        follow.Add(new CenterNode(CenterShape.Text, 124f, 0f, 200f, CastFollow) { Text = "现在是" + Versions[each ? Shows(shown, 0, true) : CastGame], Size = 17f, Color = follows ? ink : CenterInk.Soft, Plain = true });
        if (follows) follow.Glyph("check", CastCards - 44f, 19f, 22f, ink);
        else follow.Words(choice.Each != null && many ? "全部跟随" : "用这个", CastCards - 138f, 0f, 120f, CastFollow, 17f, CenterInk.Soft, CenterAlign.Right);
    }

    // The skins that come in two versions or in older editions, and before them all of these at once.
    private void DrawSkins(CenterNode window, float x, float y, float h, CenterPortrait who, CenterBinding whole, int both, bool many, int at, bool idle)
    {
        // The ring around a cell needs a little room.
        const float Around = 5f;
        int cells = many ? both + 1 : both;
        float high = Math.Max(SkinLeast, Math.Min(SkinHigh, (float)Math.Floor((h + SkinGap) / cells) - SkinGap));
        float content = 2f * Around + cells * (high + SkinGap) - SkinGap, bar = content > h + 2f * Around + 1f ? _world.IsMobile ? 20f : 14f : 0f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x - Around, y - Around, SkinWide + 2f * Around, h + 2f * Around, "skins") { Context = who.Id.ToString() });
        scroll.Content = content;
        if (_castSeek)
        {
            scroll.KeepFrom = (at + 1) * (high + SkinGap);
            scroll.KeepTo = scroll.KeepFrom + high + 2f * Around;
        }
        for (int i = 0; i < cells; i++)
        {
            CenterSkin skin = many ? i == 0 ? null : who.Both[i - 1] : who.Both[i];
            int id = many && skin != null ? skin.Id : 0;
            CastCell(scroll, Around, Around + i * (high + SkinGap), SkinWide - bar, high, skin == null ? "全部皮肤" : skin.Name, who.Id, skin?.Icon,
                Now(skin == null ? whole : whole.Each[many ? i - 1 : i]), !many || i == at + 1, idle, "skin-" + id, () => LookAt(who.Id, id));
        }
    }

    // One of the two pictures. Only what was chosen is yellow. What the game shows without that says so in words.
    private void DrawVersion(CenterNode window, float x, float y, float w, CenterPortrait who, CenterSkin skin, CenterBinding choice, int version, bool each, bool idle)
    {
        const float Middle = CastWide * .5f;
        string key = version == 1 ? "angel" : "usual";
        // Both pictures are as high, also when only one of them has older editions.
        bool row = skin.Editions.Count > 0;
        float tall = row ? CastHigh - EditionRoom : CastHigh;
        if (version == 1 && skin.Single)
        {
            CenterNode none = window.Group(x, y, w, CastCard, key);
            none.Plate = CenterPlate.PickOff;
            none.Add(new CenterNode(CenterShape.Head, w * .5f - 64f, CoverHead, 128f, 128f) { Value = who.Id, Alpha = .45f });
            none.Words("这套皮肤没有纯真天使版本", 0f, CoverWords, w, 28f, 19f, CenterInk.White, CenterAlign.Middle);
            none.Add(new CenterNode(CenterShape.Text, 0f, CoverWords + 32f, w, 26f) { Text = "游戏设为纯真天使时也显示正常版", Size = HintSize, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle });
            return;
        }
        List<CenterEdition> editions = skin.Editions.FindAll(one => one.Version == version);
        CenterEdition seen = editions.Find(one => one.Choice == version);
        if (each) seen = editions.Find(one => one.Choice == _castSeen[version]) ?? editions.Find(one => one.Choice == Now(choice)) ?? seen;
        int take = seen?.Choice ?? version;
        bool own = Now(choice) == take, used = true;
        CenterBinding[] all = choice.Each ?? new[] { choice };
        for (int i = 0; i < all.Length && used; i++)
        {
            CenterSkin one = all.Length == 1 ? skin : who.Both[i];
            // Among several, one without an angel version does not speak against it.
            used = Shows(one, Now(all[i]), idle) == take || take == 1 && one.Single;
        }
        CenterNode card = window.Group(x, y, w, CastCard, key);
        card.Plate = !own ? CenterPlate.PickOn : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn;
        card.Click(() => Take(who, choice, take), Version(take));
        // The one that the game shows anyway when there is no other is no secret.
        bool covered = version == 2 && _world.AngelNow && _castBare != skin.Id && !(skin.Single && take == version);
        if (covered)
        {
            DrawCovered(card, who, skin, tall);
        }
        else
        {
            CenterNode picture = card.Group(CastEdge, CastEdge, CastWide, tall, "picture");
            picture.Plate = CenterPlate.Bar;
            picture.Clip = true;
            string address = seen?.Art ?? (version == 1 ? skin.Angel : skin.Usual);
            float k = skin.Fight ? tall / FightHigh : CastWide / (ArtWide - 2f * ArtEdgeX);
            CenterNode art = picture.Add(skin.Fight ? new CenterNode(CenterShape.Art, Middle - FightWide * k * FightMiddle, 0f, FightWide * k, tall) { Text = address }
                : row ? new CenterNode(CenterShape.Art, 0f, 0f, CastWide, tall) { Text = address }
                : new CenterNode(CenterShape.Art, -ArtEdgeX * k, -ArtEdgeY * k, ArtWide * k, ArtHigh * k) { Text = address });
            // Seen until the game has read it, with the figure where it was before the picture was uncovered.
            art.Add(new CenterNode(CenterShape.Head, Middle - 64f - art.X, CoverHead - Up(tall) - art.Y, 128f, 128f) { Value = who.Id, Alpha = .45f });
            bool lost = _world.ArtLost(address), older = seen != null && seen.Older;
            string says = older ? lost ? "没有下载到这张立绘，稍后会自动再试" : "正在下载立绘" : lost ? "没有读到这张立绘，稍后会自动再试" : "正在读取立绘";
            art.Add(new CenterNode(CenterShape.Text, -art.X, CoverWords - Up(tall) - art.Y, CastWide, 28f) { Text = says, Size = 17f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle });
        }
        int ink = own && !idle ? CenterInk.OnYellow : CenterInk.White;
        if (row) DrawEditions(card, CastEdge + tall, editions, seen, choice, each, covered, idle, version, ink);

        float foot = CastEdge + CastHigh, high = CastFoot - 6f;
        card.Words(Versions[version], CastEdge + 10f, foot, 140f, high, 22f, ink);
        bool lack = own && !idle && take >= CenterEdition.Step && !used;
        string state = used ? "正在使用" : lack ? !_world.EditionsFit ? "游戏不支持" : _world.EditionLost(skin.IdOf(take)) ? "没有下载到" : "正在下载" : own ? "启用后生效" : choice.Each != null && choice.Each.Length > 1 ? "全部用这版" : "用这张";
        float wide = Wide(state, 17f) + 2f;
        card.Words(state, w - CastEdge - 10f - wide, foot, wide, high, 17f, own || used ? ink : CenterInk.Soft);
        if (own) card.Glyph("check", w - CastEdge - 40f - wide, foot + 11f, 22f, ink);
    }

    // Which edition the picture shows, and all that there are. To look at one does not choose it.
    private void DrawEditions(CenterNode card, float y, List<CenterEdition> editions, CenterEdition seen, CenterBinding choice, bool each, bool covered, bool idle, int version, int ink)
    {
        const float Gap = 6f;
        string about = "只有这一版", note = "官方没有改过";
        if (seen != null)
        {
            // The month on its own would be taken for the one in which the game got it.
            about = seen.Name + (seen.Older || seen.When.Length == 0 ? "" : " · 现用") + (seen.When.StartsWith("20", StringComparison.Ordinal) ? " · " + seen.When + " 传到 bwiki" : "");
            note = seen.Note;
        }
        // A click that misses one of them must not take the picture above: in a match the choice is seen at once. Nor may one
        // near a picture that is covered.
        CenterNode around = card.Group(0f, y, card.W, EditionRoom, "editions");
        if (each && seen != null || covered)
        {
            around.Click(() => { }, Versions[version] + "，" + about);
            around.Quiet = true;
        }
        CenterNode row = around.Group(CastEdge, EditionGap, CastWide, EditionRoom - EditionGap);
        int soft = ink == CenterInk.White ? CenterInk.Soft : ink;
        row.Words(Cut(about, 16f, CastWide), 0f, 0f, CastWide, note.Length > 0 ? EditionLine : 2f * EditionLine, 16f, ink, CenterAlign.Middle);
        if (note.Length > 0) row.Add(new CenterNode(CenterShape.Text, 0f, EditionLine, CastWide, EditionLine) { Text = Cut(note, HintSize, CastWide), Size = HintSize, Color = soft, Plain = true, Align = CenterAlign.Middle });
        if (seen == null) return;
        y = 2f * EditionLine + EditionGap;
        if (!each)
        {
            row.Add(new CenterNode(CenterShape.Text, 0f, y, CastWide, EditionHigh) { Text = "要选择其他版，请先点左边的一套皮肤", Size = 16f, Color = soft, Plain = true, Align = CenterAlign.Middle });
            return;
        }
        float wide = (CastWide - (editions.Count - 1) * Gap) / editions.Count;
        for (int i = 0; i < editions.Count; i++)
        {
            CenterEdition one = editions[i];
            bool now = one == seen, own = Now(choice) == one.Choice;
            string when = one.Older || one.When.Length == 0 ? one.When : "现用";
            CenterNode button = row.Group(i * (wide + Gap), y, wide, EditionHigh, "edition-" + one.Choice);
            button.Plate = now ? CenterPlate.Bar : CenterPlate.Button;
            button.Click(() =>
            {
                _castSeen[version] = one.Choice;
                Stale = true;
            }, "看" + Versions[version] + one.Name + (when.Length > 0 ? "，" + when : ""));
            button.Words(Cut(one.Name, 16f, wide), 0f, when.Length > 0 ? 4f : 0f, wide, when.Length > 0 ? 22f : EditionHigh, 16f, own && !idle ? CenterInk.Yellow : CenterInk.White, CenterAlign.Middle);
            if (when.Length > 0) button.Add(new CenterNode(CenterShape.Text, 0f, 25f, wide, 18f) { Text = Cut(when, 13f, wide), Size = 13f, Color = own && !idle ? CenterInk.Yellow : CenterInk.Soft, Plain = true, Align = CenterAlign.Middle });
            if (now) button.Box(CenterPlate.PartRing, 0f, 0f, wide, EditionHigh);
        }
    }

    // What was chosen for single skins is gone when all of them are given the same.
    private void Take(CenterPortrait who, CenterBinding choice, int version)
    {
        if (Now(choice) == version) return;
        Action back = Now(choice) < 0 ? choice.Keep?.Invoke() : null;
        // To undo what was done before this would take this with it.
        if (_undo != null) _news = null;
        _undo = null;
        Write(choice, version);
        if (back != null) Say(who.Name + "已全部改为" + Version(version), back);
    }

    // What stands in place of a picture is as much higher as the picture is lower with editions below it.
    private static float Up(float tall) => (CastHigh - tall) * .5f;

    // Who has the switch of the game on the angels may be showing the screen to others. The usual picture of each character waits
    // for a click on the button. One beside it does nothing: in a match the choice is seen at once. Whoever wants this version
    // without looking at it presses what stands below. The switch has another name in some editions of the game, or is hidden.
    private void DrawCovered(CenterNode card, CenterPortrait who, CenterSkin skin, float tall)
    {
        const string Show = "显示正常版立绘";
        const float Button = 232f, Middle = CastWide * .5f;
        float up = Up(tall);
        CenterNode cover = card.Group(CastEdge, CastEdge, CastWide, tall, "cover");
        cover.Plate = CenterPlate.Night;
        cover.Click(() => { }, "正常版立绘已隐藏");
        cover.Quiet = true;
        cover.Add(new CenterNode(CenterShape.Head, Middle - 64f, CoverHead - up, 128f, 128f) { Value = who.Id, Alpha = .45f });
        cover.Words("游戏当前设为纯真天使", 0f, CoverWords - up, CastWide, 28f, 19f, CenterInk.White, CenterAlign.Middle);
        cover.Words("正常版立绘暂时隐藏", 0f, CoverWords + 28f - up, CastWide, 28f, 19f, CenterInk.White, CenterAlign.Middle);
        ButtonAt(cover, Show, Middle - Button * .5f, 394f - up, Button, 52f, false, () =>
        {
            _castBare = skin.Id;
            Stale = true;
        });
        cover.Add(new CenterNode(CenterShape.Text, 0f, 456f - up, CastWide, 26f) { Text = "换角色、换皮肤或关闭窗口后会重新隐藏", Size = HintSize, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle });
    }
}
