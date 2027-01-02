using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// Per-card custom artwork picker (<c>card-art-choice</c> / 自定义手牌), modeled directly after
/// <see cref="CenterWindow"/>'s portrait version picker (<c>CenterPortraits.cs</c>).
/// Left side: searchable, filterable 5-column visual grid of all hand cards and event cards.
/// Right side: side-by-side vanilla vs custom comparison, follow-default bar, and visual local image gallery.
/// Pure C# (no engine references) so standalone unit tests can drive every interaction deterministically.
/// </summary>
internal sealed partial class CenterWindow
{
    private const string CardCastFeature = "card-art-choice", CardCastItem = "cards";
    private const float CardSide = 640f;
    private const float CardCompareGap = 14f, CardCompareEdge = 8f, CardCompareFoot = 46f;
    private const float CardCompareHigh = 320f, CardFollowHigh = 52f;
    private const int CardAcross = 5, CardShown = 5, CardThumbAcross = 4;

    private static readonly string[] CardModeLabels = { "跟随默认", "强制原版", "自定义" };
    private static readonly string[] CardKindLabels = { "攻击牌", "防御牌", "效果牌", "专属牌", "事件牌" };
    private static readonly string[] CardFilterTabs = { "全部", "攻击", "防御", "效果", "专属", "事件", "已设" };

    private bool _cardCasting, _cardSeek;
    private string _cardNowKey = "";
    private string _cardWords = "";
    private int _cardFilter;
    // Remembers the last file previewed/assigned for a card in this session so toggling back to Custom is one click.
    private readonly Dictionary<string, string> _cardLastFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private CardArtChoiceList ActiveCardChoices() => _world.CardChoices ?? EmptyCardChoices;
    private static readonly CardArtChoiceList EmptyCardChoices = new CardArtChoiceList();

    private List<int> CardOwnIndexes()
    {
        var own = new List<int>();
        List<CenterCard> all = _world.Cards;
        CardArtChoiceList choices = ActiveCardChoices();
        for (int i = 0; i < all.Count; i++)
        {
            if (choices.ModeOf(all[i].ImageKey) != CardArtChoicePolicy.Follow) own.Add(i);
        }
        return own;
    }

    private CenterCard SoughtCard(out bool any)
    {
        string looked = Bare(Query);
        any = false;
        if (looked.Length == 0) return null;
        CenterCard first = null;
        int hits = 0;
        List<CenterCard> all = _world.Cards;
        for (int i = 0; i < all.Count; i++)
        {
            CenterCard card = all[i];
            if (!MatchesCardQuery(card, looked)) continue;
            if (first == null) first = card;
            hits++;
        }
        any = hits > 0;
        return hits == 1 ? first : null;
    }

    private static bool MatchesCardQuery(CenterCard card, string bareQuery)
    {
        if (bareQuery.Length == 0) return true;
        if (Bare(card.Name).Contains(bareQuery)) return true;
        if (Bare(card.ImageKey).Contains(bareQuery)) return true;
        if (card.Id.ToString().Contains(bareQuery)) return true;
        if (card.Kind >= 0 && card.Kind < CardKindLabels.Length && Bare(CardKindLabels[card.Kind]).Contains(bareQuery)) return true;
        return false;
    }

    private void BeginCardCasting(string imageKey = "")
    {
        _cardCasting = _cardSeek = true;
        _egging = _casting = _picking = false;
        if (!string.IsNullOrEmpty(imageKey)) _cardNowKey = imageKey;
        _world.RefreshCardFiles();
        Stale = true;
    }

    private void EndCardCasting()
    {
        _cardCasting = false;
        Stale = true;
    }

    // ── The detail-card summary inside 功能中心 ──

    private float DrawCardCast(CenterNode line, CenterBinding binding, float w, bool idle, bool found)
    {
        const float Gap = 6f, High = 140f;
        List<CenterCard> all = _world.Cards;
        List<int> own = CardOwnIndexes();
        int files = _world.CardCustomFiles.Count;
        string name, hint = null, empty = null;
        if (all.Count == 0)
        {
            name = "单独设置的卡牌";
            empty = _world.CardsNote;
        }
        else if (own.Count == 0)
        {
            name = "全部跟随默认";
            hint = files > 0
                ? "共 " + all.Count + " 张手牌与事件牌，素材夹有 " + files + " 张可用图片"
                : "共 " + all.Count + " 张手牌与事件牌，把图片放进素材夹即可点选替换";
            empty = "单独替换的卡牌会显示在这里";
        }
        else
        {
            name = "单独设置了 " + own.Count + " 张卡牌";
            hint = "其余 " + (all.Count - own.Count) + " 张跟随默认" + (files > 0 ? " · 素材夹 " + files + " 张图" : "");
        }

        int across = Math.Max(3, Math.Min(CardShown, own.Count));
        float y = Above(line, w, name, hint, found), cell = (w - (across - 1) * Gap) / across;
        if (empty != null)
        {
            line.Box(CenterPlate.Hollow, 0f, y, w, High);
            line.Add(new CenterNode(CenterShape.Text, 10f, y, w - 20f, High)
            {
                Text = empty, Size = 16f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
            });
        }
        CardArtChoiceList choices = ActiveCardChoices();
        for (int i = 0; i < Math.Min(own.Count, CardShown); i++)
        {
            float x = i * (cell + Gap);
            int more = own.Count - i;
            if (i == CardShown - 1 && more > 1)
            {
                CenterNode rest = line.Group(x, y, cell, High, "card-rest");
                rest.Plate = CenterPlate.PickOn;
                rest.Click(() => BeginCardCasting(), "还有 " + more + " 张");
                rest.Words("还有", 0f, 44f, cell, 24f, 15f, CenterInk.Soft, CenterAlign.Middle);
                rest.Words(more + " 张", 0f, 68f, cell, 28f, 19f, CenterInk.White, CenterAlign.Middle);
                break;
            }
            CenterCard card = all[own[i]];
            CardTileCell(line, x, y, cell, High, card, choices.Of(card.ImageKey), false, idle, "sum-" + card.ImageKey, () => BeginCardCasting(card.ImageKey));
        }

        y += High + 10f;
        if (all.Count == 0) return y + 4f;
        CenterCard sought = SoughtCard(out _);
        string look = sought == null ? "看图自定义手牌" : "看图替换“" + Cut(sought.Name, 19f, w - 220f) + "”的卡面";
        ButtonAt(line, look, 0f, y, w, 52f, false, () => BeginCardCasting(sought?.ImageKey ?? ""));
        return y + 64f;
    }

    private void CardTileCell(CenterNode into, float x, float y, float w, float h, CenterCard card, CardArtEntry entry, bool now, bool idle, string key, Action press)
    {
        bool custom = entry.Mode != CardArtChoicePolicy.Follow;
        CenterNode cell = into.Group(x, y, w, h, key);
        cell.Plate = custom ? CenterPlate.PickOn : CenterPlate.PickOff;
        cell.Click(press, card.Name + "，" + CardModeLabels[entry.Mode]);

        float artSide = Math.Min(w - 18f, h - 48f);
        float artX = (w - artSide) * .5f, artY = 8f;
        CenterNode box = cell.Group(artX, artY, artSide, artSide, "artbox");
        box.Plate = CenterPlate.Bar;
        box.Clip = true;
        string artAddr = CardPreviewAddress(card, entry);
        CenterNode art = box.Add(new CenterNode(CenterShape.Art, 0f, 0f, artSide, artSide) { Text = artAddr });
        art.Add(new CenterNode(CenterShape.Text, 2f, 0f, artSide - 4f, artSide)
        {
            Text = Cut(card.Name, 13f, artSide - 8f), Size = 13f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
        });

        if (custom)
        {
            float wide = Math.Min(w - 12f, 70f);
            CenterNode tag = cell.Group((w - wide) * .5f, artY + artSide - 16f, wide, 22f);
            tag.Plate = idle ? CenterPlate.PickedIdle : CenterPlate.Picked;
            string badge = entry.Mode == CardArtChoicePolicy.Custom ? "自定义" : "原版";
            tag.Words(badge, 0f, 0f, wide, 22f, 13f, idle ? CenterInk.White : CenterInk.OnYellow, CenterAlign.Middle);
        }

        cell.Words(Cut(card.Name, 15f, w - 8f), 4f, h - 30f, w - 8f, 24f, 15f, custom || now ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
        if (now) cell.Box(CenterPlate.PartRing, 0f, 0f, w, h);
    }

    private string CardPreviewAddress(CenterCard card, CardArtEntry entry)
    {
        if (entry.Mode == CardArtChoicePolicy.Custom && !string.IsNullOrEmpty(entry.File))
        {
            int crop = CardArtChoicePolicy.EffectiveCrop(entry.Crop, _world.CardCropMode);
            return "cardthumb:" + crop + ":" + entry.File;
        }
        if (entry.Mode == CardArtChoicePolicy.Vanilla) return "vanilla:" + card.ImageKey;
        return card.ImageKey;
    }

    // ── The full-size visual picker modal (identical frame to CenterPortraits.cs) ──

    private void DrawCardCasting(CenterNode root)
    {
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Click(EndCardCasting, "关闭");
        shade.Quiet = true;

        float inner = PageWidth - 2f * Border, y = Border + 14f, body = PageHeight - 2f * Border - Header, side = Border + inner - CardSide;
        CenterFeature feature = CenterCatalog.Find(CardCastFeature);
        bool idle = feature != null && !IsOn(feature);

        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, PageScale());
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);

        string titleText = feature != null ? feature.Name : "自定义手牌";
        float titleW = Wide(titleText, 30f);
        window.Words(titleText, Border + 26f, y, titleW + 4f, 48f, 30f, CenterInk.White);

        float right = Border + inner - 68f;
        Square(window, "close", right, y, "关闭", EndCardCasting);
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
        else
        {
            const string How = "先选卡牌，再从右侧选图片或恢复原版。对局里已显示的手牌会马上刷新。";
            float avail = Math.Max(120f, right - (Border + 26f + titleW + 24f));
            window.Add(new CenterNode(CenterShape.Text, Border + 26f + titleW + 18f, y, avail, 48f)
            {
                Text = Cut(How, 16f, avail), Size = 16f, Color = CenterInk.Soft, Plain = true,
            });
        }

        window.Box(CenterPlate.Side, side, Border + Header, CardSide, body);
        window.Box(CenterPlate.Ruler, side, Border + Header, 4f, body);

        List<CenterCard> all = _world.Cards;
        if (all.Count == 0)
        {
            window.Prose(_world.CardsNote, Border + 26f, Border + Header + 24f, side - Border - 50f, 80f, 18f, CenterInk.Soft);
            _cardSeek = false;
            return;
        }

        List<CenterCard> shown = FilteredCards(all);
        int selectedIdx = shown.FindIndex(c => string.Equals(c.ImageKey, _cardNowKey, StringComparison.OrdinalIgnoreCase));
        CenterCard selected;
        if (selectedIdx >= 0)
        {
            selected = shown[selectedIdx];
        }
        else
        {
            CenterCard fallback = all.Find(c => string.Equals(c.ImageKey, _cardNowKey, StringComparison.OrdinalIgnoreCase));
            if (fallback == null)
            {
                List<int> own = CardOwnIndexes();
                fallback = own.Count > 0 ? all[own[0]] : all[0];
            }
            selected = shown.Count > 0 ? shown[0] : fallback;
            _cardNowKey = selected.ImageKey;
            selectedIdx = shown.Count > 0 ? 0 : -1;
        }

        DrawCardList(window, Border + 16f, Border + Header + 14f, side - Border - 24f, PageHeight - Border, all, shown, selected, selectedIdx, idle);
        DrawCardEditor(window, side + 26f, Border + Header + 14f, CardSide - 52f, PageHeight - Border - 12f, selected, idle);
        _cardSeek = false;
    }

    private List<CenterCard> FilteredCards(List<CenterCard> all)
    {
        string bare = Bare(_cardWords);
        CardArtChoiceList choices = ActiveCardChoices();
        var list = new List<CenterCard>(all.Count);
        for (int i = 0; i < all.Count; i++)
        {
            CenterCard c = all[i];
            if (_cardFilter >= 1 && _cardFilter <= 5 && c.Kind != _cardFilter - 1) continue;
            if (_cardFilter == 6 && choices.ModeOf(c.ImageKey) == CardArtChoicePolicy.Follow) continue;
            if (!MatchesCardQuery(c, bare)) continue;
            list.Add(c);
        }
        return list;
    }

    private void DrawCardList(CenterNode window, float x, float y, float w, float low, List<CenterCard> all, List<CenterCard> shown, CenterCard selected, int selectedIdx, bool idle)
    {
        const float Gap = 8f, High = 152f;
        float bar = _world.IsMobile ? 20f : 16f;
        int own = CardOwnIndexes().Count;

        // Top row: search box + counter summary
        float finderW = Math.Min(360f, w * .48f);
        Finder(window, x + 4f, y, finderW, _cardWords, "搜牌名、类型或编号", "card_art_find", words =>
        {
            _cardWords = words ?? "";
            Stale = true;
        });

        float statX = x + finderW + 18f;
        string[] parts = own == 0
            ? new[] { "全部跟随默认，共", "#" + all.Count, "张" }
            : new[] { "已设", "#" + own, "张 · 显示 " + shown.Count + " / " + all.Count };
        float at = statX;
        foreach (string part in parts)
        {
            bool number = part[0] == '#';
            string text = number ? part.Substring(1) : part;
            float size = number ? 21f : 16f, wide = Wide(text, size, !number);
            window.Add(new CenterNode(CenterShape.Text, at, y + 6f, wide + 4f, 36f)
            {
                Text = text, Size = size, Plain = !number, Color = !number ? CenterInk.Soft : idle ? CenterInk.White : CenterInk.Yellow,
            });
            at += wide + 4f;
        }

        // Second row: 7 category filter pills
        y += 56f;
        float pillGap = 6f;
        float pillW = (w - bar - 6f - (CardFilterTabs.Length - 1) * pillGap) / CardFilterTabs.Length;
        for (int i = 0; i < CardFilterTabs.Length; i++)
        {
            int idx = i;
            bool active = _cardFilter == idx;
            string label = idx == 6 && own > 0 ? "已设 " + own : CardFilterTabs[idx];
            CenterNode pill = window.Group(x + 4f + i * (pillW + pillGap), y, pillW, 36f, "cfilter-" + i);
            pill.Plate = active ? (idle ? CenterPlate.PickedIdle : CenterPlate.Picked) : CenterPlate.PickOff;
            pill.Click(() =>
            {
                _cardFilter = idx;
                Stale = true;
            }, label);
            pill.Words(label, 2f, 0f, pillW - 4f, 36f, 15f, active && !idle ? CenterInk.OnYellow : active ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
        }

        y += 46f;
        if (shown.Count == 0)
        {
            window.Box(CenterPlate.Hollow, x + 4f, y, w - bar - 8f, 160f);
            string emptyMsg = _cardFilter == 6 && own == 0
                ? "还没有单独设置过任何卡牌，切到“全部”即可开始选牌替换。"
                : "没有找到匹配的卡牌，清空搜索词或换个分类试试。";
            window.Add(new CenterNode(CenterShape.Text, x + 20f, y, w - bar - 40f, 160f)
            {
                Text = emptyMsg, Size = 17f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
            });
            return;
        }

        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, low - y, "cardcast") { Context = _cardFilter + ":" + _cardWords });
        float cell = (w - 5f - bar - (CardAcross - 1) * Gap) / CardAcross;
        CardArtChoiceList choices = ActiveCardChoices();
        for (int i = 0; i < shown.Count; i++)
        {
            CenterCard card = shown[i];
            float left = 5f + i % CardAcross * (cell + Gap), top = 5f + i / CardAcross * (High + Gap);
            bool isNow = string.Equals(card.ImageKey, selected.ImageKey, StringComparison.OrdinalIgnoreCase);
            CardTileCell(scroll, left, top, cell, High, card, choices.Of(card.ImageKey), isNow, idle, card.ImageKey, () =>
            {
                if (!string.Equals(_cardNowKey, card.ImageKey, StringComparison.OrdinalIgnoreCase))
                {
                    _cardNowKey = card.ImageKey;
                    Stale = true;
                }
            });
            if (i != selectedIdx || !_cardSeek) continue;
            scroll.KeepFrom = Math.Max(0f, top - 5f);
            scroll.KeepTo = top + High + 8f;
        }
        scroll.Content = 5f + (shown.Count + CardAcross - 1) / CardAcross * (High + Gap) + 8f;
    }

    private void DrawCardEditor(CenterNode window, float x, float y, float w, float bottom, CenterCard card, bool idle)
    {
        CardArtChoiceList choices = ActiveCardChoices();
        CardArtEntry entry = choices.Of(card.ImageKey);
        if (entry.Mode == CardArtChoicePolicy.Custom && !string.IsNullOrEmpty(entry.File))
            _cardLastFile[card.ImageKey] = entry.File;

        // 1. Header: name + meta + 1-line description
        string kindName = card.Kind >= 0 && card.Kind < CardKindLabels.Length ? CardKindLabels[card.Kind] : "手牌";
        string meta = kindName + (card.Cost >= 0 ? " · 费用 " + card.Cost : "") + " · " + card.ImageKey;
        string nameCut = Cut(card.Name, 28f, w * .52f);
        float nameW = Wide(nameCut, 28f) + 4f;
        window.Words(nameCut, x, y - 2f, nameW, 36f, 28f, CenterInk.White);
        window.Add(new CenterNode(CenterShape.Text, x + nameW + 10f, y + 3f, Math.Max(60f, w - nameW - 10f), 30f)
        {
            Text = Cut(meta, 15f, Math.Max(60f, w - nameW - 10f)), Size = 15f, Color = CenterInk.Soft, Plain = true,
        });
        string desc = string.IsNullOrEmpty(card.Desc) ? "点击下方图片即可为这张卡绑定专属替换图。" : card.Desc;
        window.Add(new CenterNode(CenterShape.Text, x, y + 34f, w, 24f)
        {
            Text = Cut(desc, 15f, w), Size = 15f, Color = CenterInk.Soft, Plain = true,
        });

        // 2. Side-by-side large square comparison cards
        y += 66f;
        float cmpW = (w - CardCompareGap) * .5f;
        DrawVanillaCompareCard(window, x, y, cmpW, CardCompareHigh, card, entry, idle);
        DrawCustomCompareCard(window, x + cmpW + CardCompareGap, y, cmpW, CardCompareHigh, card, entry, idle);

        // 3. Follow-default bar (mirrors CenterPortraits's "follow" bar)
        y += CardCompareHigh + 10f;
        bool isFollow = entry.Mode == CardArtChoicePolicy.Follow;
        int followInk = isFollow && !idle ? CenterInk.OnYellow : CenterInk.White;
        CenterNode follow = window.Group(x, y, w, CardFollowHigh, "card-follow");
        follow.Plate = !isFollow ? CenterPlate.PickOn : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn;
        follow.Click(() => SetCardFollowWithUndo(card), "跟随默认");
        follow.Words("跟随默认", 18f, 0f, 108f, CardFollowHigh, 20f, followInk);
        string defaultIs = card.HasModImg ? "当前默认：外部模组 (modimg)" : "当前默认：游戏原版";
        follow.Add(new CenterNode(CenterShape.Text, 130f, 0f, w - 260f, CardFollowHigh)
        {
            Text = defaultIs, Size = 16f, Color = isFollow ? followInk : CenterInk.Soft, Plain = true,
        });
        if (isFollow) follow.Glyph("check", w - 42f, 15f, 22f, followInk);
        else follow.Words("恢复默认", w - 124f, 0f, 106f, CardFollowHigh, 16f, CenterInk.Soft, CenterAlign.Right);

        // 4. Local custom image gallery toolbar & scrollable 4-column thumbnail grid
        y += CardFollowHigh + 12f;
        DrawCardGalleryToolbar(window, x, y, w, card, entry);

        y += 46f;
        float galleryH = Math.Max(140f, bottom - y);
        DrawCardGallery(window, x, y, w, galleryH, card, entry, idle);
    }

    private void DrawVanillaCompareCard(CenterNode window, float x, float y, float w, float h, CenterCard card, CardArtEntry entry, bool idle)
    {
        bool own = entry.Mode == CardArtChoicePolicy.Vanilla;
        bool used = own ? !idle : (entry.Mode == CardArtChoicePolicy.Follow && !card.HasModImg) || (idle && !card.HasModImg);
        CenterNode box = window.Group(x, y, w, h, "card-vanilla");
        box.Plate = !own ? CenterPlate.PickOn : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn;
        box.Click(() => SetCardVanillaWithUndo(card), "强制使用游戏原版");

        float artW = w - 2f * CardCompareEdge, artH = h - CardCompareEdge - CardCompareFoot;
        CenterNode pic = box.Group(CardCompareEdge, CardCompareEdge, artW, artH, "vpic");
        pic.Plate = CenterPlate.Bar;
        pic.Clip = true;
        string addr = "vanilla:" + card.ImageKey;
        CenterNode art = pic.Add(new CenterNode(CenterShape.Art, 0f, 0f, artW, artH) { Text = addr });
        art.Add(new CenterNode(CenterShape.Text, 8f, 0f, artW - 16f, artH)
        {
            Text = _world.ArtLost(addr) ? "暂未读到原版图" : "正在读取原版卡面",
            Size = 15f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
        });

        float foot = CardCompareEdge + artH;
        int ink = own && !idle ? CenterInk.OnYellow : CenterInk.White;
        box.Words("游戏原版", CardCompareEdge + 8f, foot, 110f, CardCompareFoot, 19f, ink);
        string state = own ? (idle ? "启用后生效" : "强制原版") : used ? "正在使用" : "改用原版";
        float sw = Wide(state, 15f) + 2f;
        box.Words(state, w - CardCompareEdge - 8f - sw, foot, sw, CardCompareFoot, 15f, own || used ? ink : CenterInk.Soft);
        if (own) box.Glyph("check", w - CardCompareEdge - 34f - sw, foot + 12f, 20f, ink);
    }

    private void DrawCustomCompareCard(CenterNode window, float x, float y, float w, float h, CenterCard card, CardArtEntry entry, bool idle)
    {
        bool own = entry.Mode == CardArtChoicePolicy.Custom && !string.IsNullOrEmpty(entry.File);
        string previewFile = own ? entry.File : (_cardLastFile.TryGetValue(card.ImageKey, out string last) ? last : "");
        bool hasFile = !string.IsNullOrEmpty(previewFile);

        CenterNode box = window.Group(x, y, w, h, "card-custom");
        box.Plate = !own ? CenterPlate.PickOn : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn;
        box.Click(() =>
        {
            if (hasFile) SetCardCustomWithUndo(card, previewFile, entry.Crop);
            else Say("请先在下方素材夹点选一张图片");
        }, "使用自定义卡面");

        float artW = w - 2f * CardCompareEdge, artH = h - CardCompareEdge - CardCompareFoot;
        CenterNode pic = box.Group(CardCompareEdge, CardCompareEdge, artW, artH, "cpic");
        pic.Plate = CenterPlate.Bar;
        pic.Clip = true;
        if (hasFile)
        {
            int crop = CardArtChoicePolicy.EffectiveCrop(entry.Crop, _world.CardCropMode);
            string addr = "cardfile:" + crop + ":" + previewFile;
            CenterNode art = pic.Add(new CenterNode(CenterShape.Art, 0f, 0f, artW, artH) { Text = addr });
            art.Add(new CenterNode(CenterShape.Text, 8f, 0f, artW - 16f, artH)
            {
                Text = _world.ArtLost(addr) ? "图片读取失败，请点刷新" : "正在读取自定义图",
                Size = 15f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
            });
        }
        else
        {
            pic.Words("未选自定义图", 8f, artH * .5f - 26f, artW - 16f, 26f, 18f, CenterInk.White, CenterAlign.Middle);
            pic.Add(new CenterNode(CenterShape.Text, 12f, artH * .5f + 4f, artW - 24f, 44f)
            {
                Text = "在下方点选任意 PNG / JPG 图片即可替换",
                Size = 14f, Color = CenterInk.Soft, Plain = true, Align = CenterAlign.Middle,
            });
        }

        float foot = CardCompareEdge + artH;
        int ink = own && !idle ? CenterInk.OnYellow : CenterInk.White;
        box.Words("自定义图", CardCompareEdge + 8f, foot, 110f, CardCompareFoot, 19f, ink);
        string state = own ? (idle ? "启用后生效" : "正在使用") : hasFile ? "用这张" : "点下方选图";
        float sw = Wide(state, 15f) + 2f;
        box.Words(state, w - CardCompareEdge - 8f - sw, foot, sw, CardCompareFoot, 15f, own ? ink : CenterInk.Soft);
        if (own) box.Glyph("check", w - CardCompareEdge - 34f - sw, foot + 12f, 20f, ink);
    }

    private void DrawCardGalleryToolbar(CenterNode window, float x, float y, float w, CenterCard card, CardArtEntry entry)
    {
        List<string> files = _world.CardCustomFiles;
        window.Words("本地素材 (" + files.Count + " 张)", x, y + 4f, 180f, 34f, 18f, CenterInk.White);

        float right = x + w;
        // Crop mode button for current card (when custom) or global default
        int effCrop = CardArtChoicePolicy.EffectiveCrop(entry.Crop, _world.CardCropMode);
        string cropLabel = effCrop == CardArtChoicePolicy.CropFit ? "裁剪：完整" : "裁剪：铺满";
        float cropW = ButtonWidth(cropLabel, 15f);
        right -= cropW;
        ButtonAt(window, cropLabel, right, y, cropW, 38f, false, () =>
        {
            int nextCrop = effCrop == CardArtChoicePolicy.CropFit ? CardArtChoicePolicy.CropCover : CardArtChoicePolicy.CropFit;
            if (entry.Mode == CardArtChoicePolicy.Custom)
                _world.SetCardChoiceCrop(card.ImageKey, nextCrop);
            else
                _world.Store.Item(CardCastFeature, "crop")?.Write(nextCrop == CardArtChoicePolicy.CropFit ? 1f : 0f);
            Stale = true;
        }, 15f);

        // Auto-match button (bulk bind by filename/card name)
        string autoLabel = "自动匹配";
        float autoW = ButtonWidth(autoLabel, 15f);
        right -= 8f + autoW;
        ButtonAt(window, autoLabel, right, y, autoW, 38f, false, AutoBindCardsByFilename, 15f);

        // Refresh button
        string refLabel = "刷新";
        float refW = ButtonWidth(refLabel, 15f);
        right -= 8f + refW;
        ButtonAt(window, refLabel, right, y, refW, 38f, false, () =>
        {
            _world.RefreshCardFiles();
            Say("已刷新素材文件夹，共发现 " + _world.CardCustomFiles.Count + " 张图片");
        }, 15f);

        // Open folder button (PC only)
        if (!_world.IsMobile)
        {
            string openLabel = "打开文件夹";
            float openW = ButtonWidth(openLabel, 15f);
            right -= 8f + openW;
            ButtonAt(window, openLabel, right, y, openW, 38f, false, () =>
            {
                string msg = _world.OpenCardFolder();
                if (!string.IsNullOrEmpty(msg)) Say(msg);
            }, 15f);
        }
    }

    private void DrawCardGallery(CenterNode window, float x, float y, float w, float h, CenterCard card, CardArtEntry entry, bool idle)
    {
        List<string> files = _world.CardCustomFiles;
        if (files.Count == 0)
        {
            window.Box(CenterPlate.Hollow, x, y, w, h);
            window.Words("素材文件夹里还没有图片", x + 16f, y + 48f, w - 32f, 30f, 20f, CenterInk.White, CenterAlign.Middle);
            window.Prose("把任意 PNG 或 JPG 图片放到下面的文件夹，再点「刷新」即可在这里看图点选替换（不需要按卡牌编号改名）。",
                x + 28f, y + 86f, w - 56f, 56f, 15f, CenterInk.Soft);
            string dir = string.IsNullOrEmpty(_world.CardCustomDir) ? "xingshu/custom_cards" : _world.CardCustomDir;
            window.Prose("目录位置：" + dir, x + 28f, y + 148f, w - 56f, 64f, 14f, CenterInk.Faint);
            return;
        }

        const float Gap = 8f, CellHigh = 136f;
        float bar = _world.IsMobile ? 20f : 16f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, h, "cardgallery") { Context = card.ImageKey });
        float cellW = (w - 4f - bar - (CardThumbAcross - 1) * Gap) / CardThumbAcross;
        int effCrop = CardArtChoicePolicy.EffectiveCrop(entry.Crop, _world.CardCropMode);

        for (int i = 0; i < files.Count; i++)
        {
            string rel = files[i];
            float cx = 2f + i % CardThumbAcross * (cellW + Gap);
            float cy = 2f + i / CardThumbAcross * (CellHigh + Gap);
            bool picked = entry.Mode == CardArtChoicePolicy.Custom
                && string.Equals(entry.File, rel, StringComparison.OrdinalIgnoreCase);

            CenterNode tile = scroll.Group(cx, cy, cellW, CellHigh, "cf-" + i);
            tile.Plate = picked ? (idle ? CenterPlate.TrackIdle : CenterPlate.PickOn) : CenterPlate.PickOff;
            tile.Click(() => SetCardCustomWithUndo(card, rel, entry.Crop), ShortFileLabel(rel));

            float imgSide = Math.Min(cellW - 14f, 92f);
            CenterNode pic = tile.Group((cellW - imgSide) * .5f, 8f, imgSide, imgSide, "thumb");
            pic.Plate = CenterPlate.Bar;
            pic.Clip = true;
            pic.Add(new CenterNode(CenterShape.Art, 0f, 0f, imgSide, imgSide) { Text = "cardthumb:" + effCrop + ":" + rel });

            string shortName = ShortFileLabel(rel);
            tile.Words(Cut(shortName, 13f, cellW - 8f), 4f, CellHigh - 28f, cellW - 8f, 22f, 13f,
                picked ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
            if (picked) tile.Box(CenterPlate.PartRing, 0f, 0f, cellW, CellHigh);
        }

        scroll.Content = 4f + (files.Count + CardThumbAcross - 1) / CardThumbAcross * (CellHigh + Gap) + 6f;
    }

    private static string ShortFileLabel(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return "";
        int slash = relativePath.LastIndexOf('/');
        string file = slash >= 0 ? relativePath.Substring(slash + 1) : relativePath;
        int dot = file.LastIndexOf('.');
        return dot > 0 ? file.Substring(0, dot) : file;
    }

    private void SetCardFollowWithUndo(CenterCard card)
    {
        if (ActiveCardChoices().ModeOf(card.ImageKey) == CardArtChoicePolicy.Follow) return;
        Action back = _world.KeepCardChoice(card.ImageKey);
        _world.SetCardChoiceFollow(card.ImageKey);
        Say(card.Name + " 已恢复跟随默认", back);
    }

    private void SetCardVanillaWithUndo(CenterCard card)
    {
        if (ActiveCardChoices().ModeOf(card.ImageKey) == CardArtChoicePolicy.Vanilla) return;
        Action back = _world.KeepCardChoice(card.ImageKey);
        _world.SetCardChoiceVanilla(card.ImageKey);
        Say(card.Name + " 已设为强制使用游戏原版", back);
    }

    private void SetCardCustomWithUndo(CenterCard card, string relativeFile, int crop)
    {
        CardArtEntry cur = ActiveCardChoices().Of(card.ImageKey);
        if (cur.Mode == CardArtChoicePolicy.Custom
            && string.Equals(cur.File, relativeFile, StringComparison.OrdinalIgnoreCase))
            return;
        Action back = _world.KeepCardChoice(card.ImageKey);
        _cardLastFile[card.ImageKey] = relativeFile;
        _world.SetCardChoiceCustom(card.ImageKey, relativeFile, crop);
        Say(card.Name + " 已替换为 " + ShortFileLabel(relativeFile), back);
    }

    private void AutoBindCardsByFilename()
    {
        List<string> files = _world.CardCustomFiles;
        List<CenterCard> cards = _world.Cards;
        if (files.Count == 0 || cards.Count == 0)
        {
            Say("素材文件夹里还没有可自动匹配的图片");
            return;
        }
        Action back = _world.KeepAllCardChoices();
        int matched = 0;
        for (int c = 0; c < cards.Count; c++)
        {
            CenterCard card = cards[c];
            for (int f = 0; f < files.Count; f++)
            {
                if (!CardArtChoicePolicy.MatchesAutoBind(files[f], card.ImageKey, card.Id, card.Name)) continue;
                _world.SetCardChoiceCustom(card.ImageKey, files[f], CardArtChoicePolicy.CropFollow);
                _cardLastFile[card.ImageKey] = files[f];
                matched++;
                break;
            }
        }
        if (matched == 0) Say("没有匹配到同名卡牌图片（可用卡牌中文名或 UT_HandCard_ 编号命名）");
        else Say("已按文件名自动匹配 " + matched + " 张卡牌", back);
    }
}
