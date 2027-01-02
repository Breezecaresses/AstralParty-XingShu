using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The function centre: what is chosen, searched and unfolded, and what a click does. The two looks share it. Draw lays
/// the whole thing out anew; nothing here touches the game except through CenterWorld.
/// </summary>
internal sealed partial class CenterWindow
{
    internal const int Tiles = 0, Beside = 1;
    internal const string LookPage = "@look", KeysPage = "@keys";
    private const string FirstChoice = "hand-organizer";
    private const int MostQuick = 6;

    private readonly CenterWorld _world;
    private readonly HashSet<string> _unfolded = new HashSet<string>();

    internal bool Open, QuickOpen;
    internal string Chosen { get; private set; } = FirstChoice;
    internal string Query { get; private set; } = "";
    // Something changed that is not in the settings, so it has to be drawn again.
    internal bool Stale = true;

    // The character whose settings are shown, in a feature that is about characters.
    private string _owner;
    // The page of the full settings in front of the window, with its name.
    private string _page;
    private string _news;
    private Action _undo;
    private float _newsLeft;
    // Said by the ball or by a key: near the eyes, not at the foot of the screen where the cards are.
    private bool _newsAbove;
    // How high it is. It is looked for once, or it would jump about while it is read.
    private float _newsY = -1f;
    private string _sure;
    private float _sureLeft;

    private float _width, _height;
    private float _safeL, _safeT, _safeR, _safeB;
    private float SafeWidth => Math.Max(320f, _width - _safeL - _safeR);
    private float SafeHeight => Math.Max(320f, _height - _safeT - _safeB);

    internal CenterWindow(CenterWorld world)
    {
        _world = world;
    }

    internal bool PageOpen => _page != null;
    internal bool NewsShown => _news != null;
    // The play can be seen: beside the window, or because the window has stepped aside for a moment.
    internal bool LetsSee => _page == null && !Picking && (_world.Look == Beside || _held != null);

    // ── What there is ──

    internal List<CenterFeature> Shown()
    {
        var shown = new List<CenterFeature>();
        foreach (CenterFeature feature in CenterCatalog.Features)
        {
            if (feature.Id == "plugin-manage") shown.AddRange(_world.Plugins());
            if (_world.Available(feature)) shown.Add(feature);
        }
        return shown;
    }

    internal CenterFeature Find(string id)
    {
        CenterFeature feature = CenterCatalog.Find(id);
        if (feature != null) return _world.Available(feature) ? feature : null;
        foreach (CenterFeature plugin in _world.Plugins())
            if (plugin.Id == id) return plugin;
        return null;
    }

    internal bool HasSwitch(CenterFeature feature) => feature.SumOf != null || !feature.Go && _world.Store.Item(feature.Id, "on") != null;

    internal bool IsOn(CenterFeature feature)
    {
        if (feature.SumOf != null)
        {
            foreach (string id in feature.SumOf)
            {
                if (_world.Store.Item(feature.Id, id)?.On != true) continue;
                // They have been set anew since, here or in a match. What was on before that is no longer of interest.
                _parted.Remove(feature.Id);
                return true;
            }
            return false;
        }
        CenterBinding on = _world.Store.Item(feature.Id, "on");
        return on == null || on.On;
    }

    // Features that are several switches in one: which of them were on when it was turned off here.
    private readonly Dictionary<string, List<string>> _parted = new Dictionary<string, List<string>>();

    internal void Flip(CenterFeature feature)
    {
        bool on = !IsOn(feature);
        if (feature.SumOf != null)
        {
            // Off and on again brings back those that were on.
            _parted.TryGetValue(feature.Id, out List<string> before);
            if (!on) _parted[feature.Id] = before = new List<string>();
            foreach (string id in feature.SumOf)
            {
                CenterBinding part = _world.Store.Item(feature.Id, id);
                if (part == null) continue;
                if (!on && part.On) before.Add(id);
                bool first = (before == null || before.Count == 0) && Array.IndexOf(feature.ByHand, id) < 0;
                if (!on || first || before != null && before.Contains(id)) part.Write(on ? 1f : 0f);
            }
        }
        else
        {
            _world.Store.Item(feature.Id, "on")?.Write(on ? 1f : 0f);
        }
        Stale = true;
    }

    private bool ItemShown(CenterFeature feature, CenterItem item)
    {
        CenterBinding binding = _world.Store.Item(feature.Id, item.Id);
        if (binding == null) return item.Kind == CenterKind.Note && item.Name != null;
        if (binding.Shown != null && !binding.Shown()) return false;
        if (item.Kind == CenterKind.Note && binding.Says != null && binding.Says() == null) return false;
        return item.When == null || (int)Math.Round(_world.Store.Item(feature.Id, item.When)?.Read() ?? -1f) == item.WhenOption;
    }

    private List<CenterItem> ShownOf(CenterFeature feature, CenterItem[] items)
    {
        var shown = new List<CenterItem>();
        foreach (CenterItem item in items)
            if (ItemShown(feature, item)) shown.Add(item);
        return shown;
    }

    // ── What can be done ──

    internal void Choose(string id)
    {
        _page = null;
        _egging = _picking = _casting = _cardCasting = false;
        if (_crediting) LeaveCredit();
        if (_world.IsMobile && id == KeysPage) id = LookPage;
        if (id != LookPage && id != KeysPage && Find(id) == null) return;
        if (Chosen == KeysPage && id != KeysPage) _world.CancelKey();
        // Nothing was found, and that would be all there is to see.
        if ((id == LookPage || id == KeysPage) && Query.Length > 0 && !AnyHit()) Query = "";
        if (Chosen != id) _drafts.Clear();
        Chosen = id;
        _owner = null;
        _keep++;
        Stale = true;
    }

    // The side list closes what is open when it is clicked again.
    private void ChooseOrClose(string id)
    {
        if (Chosen == id)
        {
            if (id == KeysPage) _world.CancelKey();
            if (id == KeysPage || id == LookPage) _railGroup = null;
            Chosen = "";
            _owner = null;
            Stale = true;
        }
        else
        {
            Choose(id);
        }
    }

    internal void Search(string words)
    {
        Query = words ?? "";
        Stale = true;
        if (Query.Trim().Length == 0) return;
        CenterFeature best = null;
        int most = 0;
        foreach (CenterFeature feature in Shown())
        {
            int hit = Hit(feature);
            if (hit <= most) continue;
            most = hit;
            best = feature;
        }
        if (best == null) return;
        if (Chosen != best.Id) Choose(best.Id);
        if (OwnerOf(best) == null) _owner = Sought(best)?.Id;
        // What was looked for is under the fold.
        if (most == 1)
            foreach (CenterItem item in best.More)
                if (Mentions(item)) _unfolded.Add(best.Id);
    }

    private static string Bare(string words) => words == null ? "" : words.ToLowerInvariant().Replace(" ", "").Replace("|", "");

    private bool Mentions(CenterItem item)
    {
        string looked = Bare(Query);
        if (looked.Length == 0) return false;
        if (Bare(item.Name).Contains(looked) || Bare(item.Hint).Contains(looked)) return true;
        if (item.Kind == CenterKind.Cast) return Sought(out _, out bool any) != null || any;
        if (item.Kind == CenterKind.CardCast) return SoughtCard(out bool anyCard) != null || anyCard;
        if (item.Options != null)
            foreach (string option in item.Options)
                if (Bare(option).Contains(looked)) return true;
        return false;
    }

    /// <summary>3: by its name, 2: by the name it had before, 1: by what it does or one of its settings.</summary>
    internal int Hit(CenterFeature feature)
    {
        string looked = Bare(Query);
        if (looked.Length == 0 || Bare(feature.Title).Contains(looked)) return 3;
        if (Bare(feature.Old).Contains(looked) || Array.Exists(feature.Owners, one => Bare(one.Name).Contains(looked))) return 2;
        if (Bare(feature.What).Contains(looked)) return 1;
        foreach (CenterItem item in feature.First)
            if (Mentions(item)) return 1;
        foreach (CenterItem item in feature.More)
            if (Mentions(item)) return 1;
        return 0;
    }

    // The character that is looked for, by its name or by one of its settings.
    private CenterOwner Sought(CenterFeature feature)
    {
        string looked = Bare(Query);
        if (looked.Length == 0) return null;
        return Array.Find(feature.Owners, one => Bare(one.Name).Contains(looked)) ??
            Array.Find(feature.Owners, one => Array.Exists(feature.First, item => item.Owner == one.Id && Mentions(item)));
    }

    private CenterOwner OwnerOf(CenterFeature feature) => Array.Find(feature.Owners, one => one.Id == _owner);

    private bool AnyHit()
    {
        foreach (CenterFeature feature in Shown())
            if (Hit(feature) > 0) return true;
        return false;
    }

    internal void Say(string news, Action undo = null)
    {
        _news = news;
        _undo = undo;
        _newsLeft = undo != null ? 6f : 2.5f;
        _newsAbove = false;
        _newsY = -1f;
        Stale = true;
    }

    /// <summary>What the ball and the keys report. It is seen with every window closed as well.</summary>
    internal void Tell(string news, float seconds)
    {
        Say(news);
        _newsLeft = seconds;
        _newsAbove = true;
    }

    private void Undo()
    {
        Action undo = _undo;
        _news = null;
        _undo = null;
        undo?.Invoke();
        Stale = true;
    }

    internal void Tick(float seconds, bool pressed)
    {
        TickCredit(seconds);
        if (_held != null || _sizeBefore != null)
        {
            if (!pressed) _heldLeft -= seconds;
            if (_heldLeft <= 0f)
            {
                _held = null;
                _sizeBefore = null;
                Stale = true;
            }
        }
        if (_news != null && (_newsLeft -= seconds) <= 0f)
        {
            _news = null;
            _undo = null;
            Stale = true;
        }
        if (_sure != null && (_sureLeft -= seconds) <= 0f)
        {
            _sure = null;
            Stale = true;
        }
    }

    /// <summary>One step back: the page, the search, then the window itself.</summary>
    internal void Back()
    {
        if (PlacingNow) CancelPlacing();
        else if (_world.KeyWaiting != null) _world.CancelKey();
        else if (_page != null) ClosePage();
        else if (_picking && _pickWords.Length > 0) _pickWords = "";
        else if (_picking) EndPicking();
        else if (_egging) EndEggs();
        else if (_casting) EndCasting();
        else if (_cardCasting && _cardWords.Length > 0) _cardWords = "";
        else if (_cardCasting) EndCardCasting();
        else if (_crediting && (_reporting || _noted != null)) CancelReport();
        else if (_crediting) EndCrediting();
        else if (TuneOpen) EndTune();
        else if (QuickOpen) QuickOpen = false;
        else if (Query.Length > 0) Query = "";
        else if (_owner != null) _owner = null;
        else _world.Close();
        Stale = true;
    }

    internal void ShowPage(string name)
    {
        _page = name;
        _egging = _picking = _casting = _cardCasting = false;
        if (_crediting) LeaveCredit();
        Stale = true;
    }

    internal void ClosePage()
    {
        _page = null;
        Stale = true;
    }

    // What was typed and not saved would look like it was.
    internal void Leave()
    {
        ClosePage();
        _egging = _picking = _casting = _cardCasting = false;
        if (_crediting) LeaveCredit();
        _drafts.Clear();
        if (Query.Length > 0) Search("");
    }

    // ── Back to how it was delivered ──

    private void Reset(CenterFeature feature)
    {
        CenterOwner owner = OwnerOf(feature);
        string name = "“" + (owner?.Name ?? feature.Name) + "”";
        _parted.Remove(feature.Id);
        var back = new List<Action>();
        CenterBinding on = feature.SumOf == null ? _world.Store.Item(feature.Id, "on") : null;
        bool was = on != null && on.On;
        Action also = _world.Store.Also(feature.Id)?.Invoke();
        if (also != null) back.Add(also);
        // Twice, as one of them may decide what the default of another is, or whether it can be written.
        for (int round = 0; round < 2; round++)
        foreach (CenterItem[] items in new[] { feature.First, feature.More })
        foreach (CenterItem item in items)
        {
            CenterBinding binding = _world.Store.Item(feature.Id, item.Id);
            if (binding == null || owner != null && item.Owner != owner.Id) continue;
            Restore(binding, back);
            if (binding.Each != null)
                foreach (CenterBinding each in binding.Each) Restore(each, back);
            if (item.Kind != CenterKind.Text || !binding.CanGoBack) continue;
            _drafts.Remove(feature.Id + "/" + item.Id);
            string text = binding.ReadText();
            if (string.IsNullOrEmpty(text)) continue;
            back.Add(() => binding.Press(text));
            binding.Press("");
        }
        // Where the switch is made of the settings. What puts those back puts it back as well.
        if (on != null && on.On != was) on.Write(was ? 1f : 0f);
        foreach (string id in feature.Places)
        {
            CenterPlace place = _world.Store.Place(feature.Id, id);
            if (place == null) continue;
            back.Add(Remember(place));
            place.Reset?.Invoke();
        }
        if (back.Count == 0)
        {
            Say(name + "已经是默认设置");
            return;
        }
        Say(name + "已恢复默认", () =>
        {
            // The last change first: a choice may decide what the others mean.
            for (int i = back.Count - 1; i >= 0; i--) back[i]();
        });
    }

    private static void Restore(CenterBinding binding, List<Action> back)
    {
        if (binding.Read == null || binding.Write == null) return;
        Action<float> put = binding.Put ?? binding.Write;
        float was = binding.Read();
        if (Math.Abs(was - binding.Normal) < .0005f) return;
        // A range that none of the options stands for cannot be put back by a choice.
        if (!binding.Picks || was >= 0f || binding.Normal < 0f) back.Add(() => put(was));
        put(binding.Normal);
    }

    private static Action Remember(CenterPlace place)
    {
        if (place.Keep != null) return place.Keep();
        float scale = place.Scale?.Invoke() ?? 0f, x = place.X?.Invoke() ?? 0f, y = place.Y?.Invoke() ?? 0f;
        bool locked = place.Locked?.Invoke() ?? true;
        return () =>
        {
            place.SetScale?.Invoke(scale);
            place.SetX?.Invoke(x);
            place.SetY?.Invoke(y);
            place.SetLocked?.Invoke(locked);
        };
    }

    // ── Drawing ──

    /// <summary>The screen is as high as 1080 and as wide as its shape makes it.</summary>
    internal CenterNode Draw(float width, float height)
    {
        Stale = false;
        _width = width;
        _height = height;
        _world.SafeMargins(out float sl, out float st, out float sr, out float sb);
        _safeL = Math.Max(0f, Math.Min(sl, width * .3f));
        _safeR = Math.Max(0f, Math.Min(sr, width * .3f));
        _safeT = Math.Max(0f, Math.Min(st, height * .3f));
        _safeB = Math.Max(0f, Math.Min(sb, height * .3f));
        var root = new CenterNode(CenterShape.Group, 0f, 0f, width, height, "root");
        if (PlacingNow)
        {
            DrawPlacing(root);
        }
        else if (Open)
        {
            if (_page != null) DrawPage(root);
            else if (_picking) DrawPicker(root);
            else if (_egging) DrawEggs(root);
            else if (_casting) DrawCasting(root);
            else if (_cardCasting) DrawCardCasting(root);
            else if (_crediting && _world.Credit != null) DrawCrediting(root);
            else if (_world.Look == Beside) DrawBeside(root);
            else DrawTiles(root);
        }
        else if (TuneOpen)
        {
            DrawTune(root);
        }
        else if (QuickOpen)
        {
            DrawQuick(root);
        }
        if (_news != null) DrawNews(root);
        return root;
    }

    private void DrawNews(CenterNode root)
    {
        CenterNode small = Open ? null : root.Children.Find(child => child.Key == "window");
        if (_undo == null && (small != null || _newsAbove && !Open))
        {
            DrawWord(root, small);
            return;
        }
        float words = _world.WordsWidth(_news, 20f, false), wide = words + 44f + (_undo != null ? 98f : 0f);
        // In the side look it stays over the panel, away from the play.
        float middle = Open && _page == null && !Picking && _world.Look == Beside ? BesideMiddle() : _safeL + SafeWidth * .5f;
        float minX = _safeL + 16f, maxX = Math.Max(minX, _width - _safeR - wide - 16f);
        float left = middle - wide * .5f;
        // Beside the pictures, under which there is more to press. The last line of the list there is seldom full.
        if (_casting) left = PageFrameX() + (PageWidth - Border - CastSide - 24f) * PageScale() - wide;
        else if (_cardCasting) left = PageFrameX() + (PageWidth - Border - CardSide - 24f) * PageScale() - wide;
        CenterNode news = root.Group(Math.Max(minX, Math.Min(maxX, left)), _height - _safeB - (PlacingNow ? 210f : 96f), wide, 60f, _undo != null || Open ? "news" : "word");
        // Beside the button is not on what lies under it.
        news.Solid = _undo != null || Open;
        news.Box(CenterPlate.Toast, 0f, 0f, wide, 60f);
        news.Words(_news, 22f, 0f, words + 4f, 60f, 20f, CenterInk.White);
        if (_undo != null) ButtonAt(news, "撤销", wide - 92f, 8f, 76f, 44f, true, Undo, 18f);
    }

    // Beside the small panel it belongs to, or under the upper edge. It takes no clicks.
    private void DrawWord(CenterNode root, CenterNode panel)
    {
        const float Mark = 50f, End = 22f, Apart = 12f;
        float k = _world.IsMobile ? 1.15f : 1f, most = Math.Min(600f, (SafeWidth - 32f) / k - Mark - End);
        float words = Math.Min(most, (float)Math.Ceiling(Wide(_news, 20f)) + 2f), lines = High(_news, 20f, words);
        float wide = Mark + words + End, high = Math.Max(52f, lines + 24f), w = wide * k, h = high * k;
        float x = _safeL + (SafeWidth - w) * .5f, y = _safeT + UnderRounds;
        if (panel != null)
        {
            float under = panel.Y + panel.H * panel.Scale + Apart;
            x = panel.X + (panel.W * panel.Scale - w) * .5f;
            y = under + h <= _height - _safeB - 12f ? under : panel.Y - Apart - h;
        }
        x = Within(x, _safeL + 16f, Math.Max(_safeL + 16f, _width - _safeR - w - 16f));
        if (panel == null) y = _newsY = _newsY >= 0f ? _newsY : _world.Below(x, y, w, h);
        CenterNode word = root.Group(x, Math.Max(_safeT + 12f, y), wide, high, "word");
        word.Scale = k;
        word.Box(CenterPlate.Word, 0f, 0f, wide, high);
        word.Box(CenterPlate.WordMark, 20f, high * .5f - 7f, 14f, 14f);
        word.Add(new CenterNode(CenterShape.Text, Mark, 0f, words + 2f, high) { Text = _news, Size = 20f, Color = CenterInk.White, Wrap = lines > 30f, Centered = lines > 30f });
    }

    // ── Parts used everywhere ──

    private float Wide(string text, float size, bool plain = false) => _world.WordsWidth(text, size, plain);

    private float High(string text, float size, float width, bool plain = false) => _world.WordsHeight(text, size, plain, width);

    private static CenterNode ButtonAt(CenterNode into, string text, float x, float y, float w, float h, bool bright, Action press, float size = 19f, string icon = null)
    {
        CenterNode button = into.Group(x, y, w, h);
        button.Plate = bright ? CenterPlate.Bright : CenterPlate.Button;
        button.Click(press, text);
        int color = bright ? CenterInk.OnYellow : CenterInk.White;
        if (icon == null)
        {
            button.Words(text, 0f, 0f, w, h, size, color, CenterAlign.Middle);
        }
        else
        {
            button.Glyph(icon, 14f, (h - 22f) * .5f, 22f, color);
            button.Words(text, 43f, 0f, w - 55f, h, size, color);
        }
        return button;
    }

    private float ButtonWidth(string text, float size = 19f, bool icon = false) => (float)Math.Ceiling(Wide(text, size)) + (icon ? 63f : 42f);

    private static CenterNode Square(CenterNode into, string icon, float x, float y, string says, Action press)
    {
        CenterNode button = into.Group(x, y, 48f, 48f);
        button.Plate = CenterPlate.Button;
        button.Click(press, says);
        button.Glyph(icon, 12f, 12f, 24f, CenterInk.White);
        return button;
    }

    // Underlined words that lead somewhere.
    private CenterNode Link(CenterNode into, string text, float x, float y, float h, float size, Action press)
    {
        float w = (float)Math.Ceiling(Wide(text, size)) + 2f;
        CenterNode link = into.Group(x, y, w, h);
        link.Click(press, text);
        link.Words(text, 0f, 0f, w, h, size, CenterInk.Soft);
        link.Box(CenterPlate.Underline, 0f, h * .5f + size * .62f, w - 2f, 2f);
        return link;
    }

    private static void SwitchAt(CenterNode into, float x, float y, bool on, bool idle, string says, Action flip)
    {
        CenterNode all = into.Group(x, y, 64f, 44f);
        all.Click(flip, says);
        all.Box(!on ? CenterPlate.TrackOff : idle ? CenterPlate.TrackIdle : CenterPlate.TrackOn, 0f, 5f, 64f, 34f);
        all.Box(on ? CenterPlate.KnobOn : CenterPlate.KnobOff, on ? 34f : 8f, 12f, 22f, 20f);
    }

    private void Finder(CenterNode into, float x, float y, float w) => Finder(into, x, y, w, Query, "搜功能或设置", "center_find", Search);

    private static void Finder(CenterNode into, float x, float y, float w, string words, string hint, string context, Action<string> typed)
    {
        into.Box(CenterPlate.Well, x, y, w, 48f);
        into.Glyph("find", x + 14f, y + 13f, 22f, CenterInk.White);
        var input = new CenterNode(CenterShape.Input, x + 46f, y + 4f, w - 56f - (words.Length > 0 ? 34f : 0f), 40f, "find")
        {
            Text = words, Hint = hint, Size = 18f, Context = context, Typed = typed, Says = hint,
        };
        into.Add(input);
        if (words.Length == 0) return;
        CenterNode clear = into.Group(x + w - 46f, y + 2f, 44f, 44f);
        clear.Click(() => typed(""), "清空搜索");
        clear.Glyph("close", 13f, 13f, 18f, CenterInk.Soft);
    }

    private static void HeaderDots(CenterNode into, float right, float y, float w, float h)
    {
        // Printed dots that fade out to the left, in steps of whole dots.
        const float Tile = 13f, Steps = 8f;
        float step = (float)Math.Floor(w / Steps / Tile) * Tile;
        for (int i = 0; i < (int)Steps; i++)
            into.Add(new CenterNode(CenterShape.Dots, right - step * (i + 1), y, step, h) { Color = CenterInk.Dots, Alpha = 1f - i / Steps });
    }
}
