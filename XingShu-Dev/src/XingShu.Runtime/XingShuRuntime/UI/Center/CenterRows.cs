using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.UI.Center;

/// <summary>The settings of one feature, line by line, and the two pages that belong to no feature. Every method returns where the next line begins.</summary>
internal sealed partial class CenterWindow
{
    private const float NameSize = 19f, HintSize = 15.5f;

    private readonly Dictionary<string, string> _drafts = new Dictionary<string, string>();
    // The slider that is held. Only its line is shown while the play behind the window changes with it.
    private string _held;
    private float _heldLeft;
    // The size of the window while its own slider is held: it would run away from the mouse otherwise.
    private float? _sizeBefore;
    // Counts the times something was chosen, and which of them has been scrolled to.
    private int _keep, _kept;
    private float? _markFrom, _markTo;

    // ── A feature ──

    private float DrawFeature(CenterNode into, CenterFeature feature, float x, float y, float w, bool picture, bool head)
    {
        CenterOwner owner = OwnerOf(feature);
        if (owner != null) return DrawOwner(into, feature, owner, x, y, w, picture);
        bool on = IsOn(feature), has = HasSwitch(feature);
        bool idle = !on && has && feature.SumOf == null;
        List<CenterItem> first = ShownOf(feature, feature.First), more = ShownOf(feature, feature.More);
        List<CenterPlace> places = PlacesOf(feature);
        if (picture)
        {
            float high = (float)Math.Round(w * 7f / 16f);
            CenterNode frame = into.Group(x, y, w, high, "picture");
            if (CenterPictures.Has(feature.Id)) CenterPictures.Draw(frame, feature.Id, !idle, w, high);
            else
            {
                frame.Box(CenterPlate.Night, 0f, 0f, w, high);
                frame.Glyph(GlyphOf(feature), (w - 84f) * .5f, (high - 84f) * .5f, 84f, CenterInk.Lift);
            }
            frame.Box(CenterPlate.Frame, 0f, 0f, w, high);
            y += high + (head ? 14f : 10f);
        }
        if (head)
        {
            into.Words(Cut(feature.Name, 29f, w - (has ? 82f : 4f)), x, y, w - (has ? 78f : 0f), 44f, 29f, CenterInk.White);
            if (has) SwitchAt(into, x + w - 64f, y, on, false, feature.Name, () => Flip(feature));
            y += 50f;
        }
        float what = High(feature.What, 17f, w, true);
        into.Prose(feature.What, x, y, w, what, 17f, CenterInk.Soft);
        y += what + 12f;

        if (feature.Owners.Length > 0) return DrawOwners(into, feature, x, y, w);
        if (idle && (first.Count > 0 || places.Count > 0)) y = DrawIdle(into, feature, x, y, w);
        foreach (CenterItem item in first) y = DrawItem(into, feature, item, x, y, w, idle);
        if (more.Count == 1) y = DrawItem(into, feature, more[0], x, y, w, idle);
        if (places.Count > 0) y = DrawPlaceRow(into, feature, places, x, y, w);
        if (!_world.IsMobile)
            foreach (string[] key in feature.Keys) y = DrawKeyLine(into, key[0], key[1], x, y, w);
        if (more.Count > 1) y = DrawMore(into, feature, more, x, y, w, idle);
        if (has && CanReset(feature, first, more))
        {
            Rule(into, x, y, w);
            Link(into, feature.Places.Length > 0 ? "恢复默认，位置也一起" : "恢复默认", x, y + 8f, 44f, 17f, () => Reset(feature));
            y += 52f;
        }
        return feature.Thanks == null ? y : DrawFoot(into, feature.Thanks, x, y, w);
    }

    // ── The characters of a feature ──

    // Only those that something has been made for.
    private float DrawOwners(CenterNode into, CenterFeature feature, float x, float y, float w)
    {
        const float High = 92f;
        foreach (CenterOwner owner in feature.Owners)
        {
            CenterOwner own = owner;
            CenterNode line = into.Group(x, y, w, High, owner.Id);
            line.Plate = CenterPlate.PickOff;
            line.Click(() => ShowOwner(own.Id), owner.Name);
            DrawFigure(line, owner, 11f, 11f, High - 22f);
            line.Words(Cut(owner.Name, 22f, w - High - 60f), High + 4f, 15f, w - High - 56f, 32f, 22f, CenterInk.White);
            string what = null;
            foreach (CenterItem item in feature.First)
                if (item.Owner == owner.Id && item.Kind == CenterKind.Switch)
                    what = (what == null ? "" : what + "、") + item.Name + (_world.Store.Item(feature.Id, item.Id)?.On == true ? "" : "（已停用）");
            line.Add(new CenterNode(CenterShape.Text, High + 4f, 49f, w - High - 56f, 26f) { Text = Cut(what ?? "", 16f, w - High - 60f), Size = 16f, Color = CenterInk.Soft, Plain = true });
            line.Glyph("chevron-right", w - 40f, (High - 24f) * .5f, 24f, CenterInk.Soft);
            y += High + 10f;
        }
        return y;
    }

    // The pixel figure on a square of the board.
    private static void DrawFigure(CenterNode into, CenterOwner owner, float x, float y, float size)
    {
        CenterNode square = into.Group(x, y, size, size, "figure");
        square.Plate = Tile;
        float head = size * .8f;
        square.Add(new CenterNode(CenterShape.Head, (size - head) * .5f, (size - head) * .5f, head, head) { Value = owner.Hero });
    }

    private void ShowOwner(string id)
    {
        _owner = id;
        // Its head stands where the line was. That has to be in view.
        _keep++;
        Stale = true;
    }

    private float DrawOwner(CenterNode into, CenterFeature feature, CenterOwner owner, float x, float y, float w, bool picture)
    {
        const float High = 60f;
        Square(into, "back", x, y + 6f, "返回全部角色", () => ShowOwner(null));
        DrawFigure(into, owner, x + 62f, y, High);
        into.Words(Cut(owner.Name, 29f, w - 140f), x + 138f, y, w - 138f, High, 29f, CenterInk.White);
        y += High + 14f;
        string seen = feature.Id + "/" + owner.Id;
        List<CenterItem> items = ShownOf(feature, feature.First).FindAll(item => item.Owner == owner.Id);
        if (picture && CenterPictures.Has(seen))
        {
            float high = (float)Math.Round(w * 7f / 16f);
            CenterNode frame = into.Group(x, y, w, high, "picture");
            CenterPictures.Draw(frame, seen, items.Exists(item => item.Kind == CenterKind.Switch && _world.Store.Item(feature.Id, item.Id)?.On == true), w, high);
            frame.Box(CenterPlate.Frame, 0f, 0f, w, high);
            y += high + 14f;
        }
        foreach (CenterItem item in items) y = DrawItem(into, feature, item, x, y, w, false);
        if (!CanReset(feature, items, new List<CenterItem>())) return y;
        Rule(into, x, y, w);
        Link(into, "恢复默认", x, y + 8f, 44f, 17f, () => Reset(feature));
        return y + 52f;
    }

    private bool CanReset(CenterFeature feature, List<CenterItem> first, List<CenterItem> more)
    {
        if (feature.Places.Length > 0 || _world.Store.Also(feature.Id) != null) return true;
        foreach (List<CenterItem> items in new[] { first, more })
        foreach (CenterItem item in items)
            if (_world.Store.Item(feature.Id, item.Id)?.CanGoBack == true) return true;
        return false;
    }

    // Small words at the end: whose work this is built on, or the version.
    private float DrawFoot(CenterNode into, string words, float x, float y, float w)
    {
        Rule(into, x, y, w);
        float high = High(words, HintSize, w, true);
        into.Prose(words, x, y + 14f, w, high, HintSize, CenterInk.Faint);
        return y + high + 26f;
    }

    internal static string GlyphOf(CenterFeature feature) => CenterGlyphs.Has(feature.Id) ? feature.Id : "plugin";

    private List<CenterPlace> PlacesOf(CenterFeature feature)
    {
        var places = new List<CenterPlace>();
        foreach (string id in feature.Places)
        {
            CenterPlace place = _world.Store.Place(feature.Id, id);
            if (place != null && (place.There == null || place.There())) places.Add(place);
        }
        return places;
    }

    private static void Rule(CenterNode into, float x, float y, float w) => into.Box(CenterPlate.Hairline, x, y, w, 2f);

    private float DrawIdle(CenterNode into, CenterFeature feature, float x, float y, float w)
    {
        const string Words = "没有启用，下面的设置暂不生效。";
        float button = ButtonWidth("启用"), text = w - button - 38f, high = Math.Max(48f, High(Words, 16f, text, true)) + 20f;
        into.Box(CenterPlate.Notice, x, y, w, high);
        CenterNode words = into.Prose(Words, x + 16f, y + 10f, text, high - 20f, 16f, CenterInk.White);
        words.Centered = true;
        ButtonAt(into, "启用", x + w - button - 10f, y + (high - 48f) * .5f, button, 48f, true, () => Flip(feature));
        return y + high + 10f;
    }

    private float DrawMore(CenterNode into, CenterFeature feature, List<CenterItem> more, float x, float y, float w, bool idle)
    {
        bool open = _unfolded.Contains(feature.Id);
        Rule(into, x, y, w);
        CenterNode line = into.Group(x, y + 2f, w, 52f, "more");
        line.Click(() =>
        {
            if (!_unfolded.Remove(feature.Id)) _unfolded.Add(feature.Id);
            Stale = true;
        }, "更多设置");
        float name = Wide("更多设置", 18f);
        line.Words("更多设置", 0f, 0f, name + 4f, 52f, 18f, CenterInk.Soft);
        line.Add(new CenterNode(CenterShape.Text, name + 12f, 0f, 80f, 52f) { Text = more.Count + " 项", Size = HintSize, Color = CenterInk.Faint, Plain = true });
        line.Glyph(open ? "up" : "down", w - 24f, 15f, 22f, CenterInk.Soft);
        y += 54f;
        if (!open) return y;
        float from = y;
        foreach (CenterItem item in more) y = DrawItem(into, feature, item, x + 18f, y, w - 18f, idle);
        into.Box(CenterPlate.Bar, x, from, 4f, y - from);
        return y;
    }

    private float DrawPlaceRow(CenterNode into, CenterFeature feature, List<CenterPlace> places, float x, float y, float w)
    {
        string name = "位置和大小", hint = null;
        bool sized = false;
        foreach (CenterPlace place in places) sized |= place.SetScale != null;
        if (!sized) name = "位置";
        if (places.Count == 1)
        {
            name = places[0].Name + "的" + name;
        }
        else
        {
            foreach (CenterPlace place in places) hint = hint == null ? place.Name : hint + "、" + place.Name;
        }
        const string Go = "去画面上摆";
        float button = ButtonWidth(Go, 19f, true);
        y = Begin(into, x, y, w, name, hint, w - button - 14f, 48f, false, out float middle);
        ButtonAt(into, Go, x + w - button, middle - 24f, button, 48f, false, () => BeginPlacing(feature), 19f, "move");
        return y;
    }

    private float DrawKeyLine(CenterNode into, string name, string shortcut, float x, float y, float w)
    {
        Rule(into, x, y, w);
        into.Words(name, x, y + 2f, w * .5f, 48f, NameSize, CenterInk.White);
        string key = KeyWords(shortcut);
        Link(into, key, x + w - Wide(key, 17f) - 2f, y + 4f, 44f, 17f, () => Choose(KeysPage));
        return y + 52f;
    }

    private string KeyWords(string shortcut)
    {
        string key = _world.KeyText(shortcut);
        return string.IsNullOrEmpty(key) ? "设置快捷键" : "快捷键 " + key;
    }

    // ── A setting ──

    // The rule, the name and the words under it, beside a control of the given height. Returns where the next line begins.
    private float Begin(CenterNode into, float x, float y, float w, string name, string hint, float room, float control, bool found, out float middle, string shortcut = null)
    {
        Rule(into, x, y, w);
        float label = DrawLabel(null, x, 0f, room, name, hint, false, shortcut), high = Math.Max(56f, Math.Max(label, control) + 12f);
        middle = y + 2f + high * .5f;
        DrawLabel(into, x, middle - label * .5f, room, name, hint, found, shortcut);
        return y + 2f + high;
    }

    // Without a node it only measures.
    private float DrawLabel(CenterNode into, float x, float y, float w, string name, string hint, bool found, string shortcut = null)
    {
        float high = High(name, NameSize, w), words = string.IsNullOrEmpty(hint) ? 0f : High(hint, HintSize, w, true);
        string key = shortcut == null || _world.IsMobile ? null : KeyWords(shortcut);
        // The key stands behind the name when there is room, otherwise under it.
        float wide = key == null ? 0f : Wide(key, 17f) + 2f, behind = Wide(name, NameSize) + 14f;
        bool same = key != null && behind + wide <= w;
        float all = high + (words > 0f ? words + 4f : 0f) + (key != null && !same ? 32f : 0f);
        if (into == null) return all;
        if (found)
        {
            into.Box(CenterPlate.Found, x - 6f, y - 4f, w + 6f, all + 8f);
            _markFrom = y - 12f;
            _markTo = y + all + 12f;
        }
        into.Add(new CenterNode(CenterShape.Text, x, y, w, high) { Text = name, Size = NameSize, Color = CenterInk.White, Wrap = true });
        if (words > 0f) into.Prose(hint, x, y + high + 4f, w, words, HintSize, CenterInk.Faint);
        if (key != null) Link(into, key, x + (same ? behind : 0f), same ? y + high * .5f - 15f : y + all - 30f, 30f, 17f, () => Choose(KeysPage));
        return all;
    }

    private float DrawItem(CenterNode into, CenterFeature feature, CenterItem item, float x, float y, float w, bool idle)
    {
        string key = feature.Id + "/" + item.Id;
        CenterBinding binding = _world.Store.Item(feature.Id, item.Id);
        // Each line is an object of its own, so that one can stay while the window steps aside.
        CenterNode line = into.Group(x, y, w, 0f, item.Id);
        float high = DrawControl(line, key, item, binding, w, idle, Query.Length > 0 && Mentions(item));
        line.H = high;
        if (_markFrom != null && _marking == null)
        {
            _markFrom += y;
            _markTo += y;
            _marking = key;
        }
        if (_held == key)
        {
            line.Holds = true;
            line.Children.Insert(0, new CenterNode(CenterShape.Plate, -20f, -6f, w + 40f, high + 14f) { Plate = CenterPlate.Window });
        }
        return y + high;
    }

    private string _marking;

    private float DrawControl(CenterNode line, string key, CenterItem item, CenterBinding binding, float w, bool idle, bool found)
    {
        string name = item.Kind != CenterKind.Note && binding?.Says != null ? binding.Says() ?? item.Name : item.Name, hint = item.Hint;
        switch (item.Kind)
        {
            case CenterKind.Note:
            {
                string words = binding?.Says?.Invoke() ?? item.Name;
                float high = High(words, 16f, w - 34f, true) + 24f;
                line.Box(CenterPlate.Hint, 0f, 2f, w, high);
                line.Box(CenterPlate.Stripe, 0f, 2f, 6f, high);
                line.Prose(words, 20f, 14f, w - 34f, high - 24f, 16f, CenterInk.Soft);
                return high + 12f;
            }
            case CenterKind.Switch:
            {
                float next = Begin(line, 0f, 0f, w, name, hint, w - 78f, 44f, found, out float middle, item.Shortcut);
                SwitchAt(line, w - 64f, middle - 22f, binding.On, idle, name, () => Write(binding, binding.On ? 0f : 1f));
                return next;
            }
            case CenterKind.Cast: return DrawCast(line, binding, w, idle, found);
            case CenterKind.CardCast: return DrawCardCast(line, binding, w, idle, found);
            case CenterKind.Swatch:
            {
                float wide = item.Colors.Length * 52f - 8f;
                float next = Begin(line, 0f, 0f, w, name, hint, w - wide - 14f, 44f, found, out float middle);
                int now = Now(binding);
                for (int i = 0; i < item.Colors.Length; i++)
                {
                    int option = i;
                    CenterNode swatch = line.Group(w - wide + i * 52f, middle - 22f, 44f, 44f);
                    swatch.Plate = CenterPlate.Swatch(item.Colors[i]);
                    swatch.Click(() => Write(binding, option), "第 " + (i + 1) + " 种颜色");
                    if (i == now) line.Box(CenterPlate.SwatchRing, w - wide + i * 52f, middle - 22f, 44f, 44f);
                }
                return next;
            }
            case CenterKind.Button:
            {
                bool sure = _sure == key;
                string label = sure ? "再点一次确认" : binding.Label?.Invoke() ?? item.Action;
                float wide = Math.Min(w * .6f, ButtonWidth(label));
                float next = Begin(line, 0f, 0f, w, name, hint, w - wide - 14f, 48f, found, out float middle);
                ButtonAt(line, label, w - wide, middle - 24f, wide, 48f, sure, () => PressOf(key, item, binding));
                return next;
            }
            case CenterKind.Choice:
            {
                float y = Above(line, w, name, hint, found);
                Options(line, 0f, y, w, item.Options, Now(binding), idle ? CenterPlate.PickedIdle : CenterPlate.Picked, idle ? CenterInk.White : CenterInk.OnYellow, i =>
                {
                    Write(binding, i);
                    // Long enough to see what has become of it.
                    if (item.Live) Hold(key, true, 1.6f);
                });
                return y + 66f;
            }
            case CenterKind.Many:
            {
                float y = Above(line, w, name, hint, found), x = 0f;
                for (int i = 0; i < item.Options.Length && i < binding.Each.Length; i++)
                {
                    CenterBinding each = binding.Each[i];
                    if (each == null || each.Shown != null && !each.Shown()) continue;
                    float wide = (float)Math.Ceiling(Wide(item.Options[i], 17f)) + 54f;
                    if (x > 0f && x + wide > w + .5f)
                    {
                        x = 0f;
                        y += 52f;
                    }
                    Pick(line, x, y, wide, item.Options[i], each.On, idle, () => Write(each, each.On ? 0f : 1f));
                    x += wide + 8f;
                }
                return y + 54f;
            }
            case CenterKind.Slider:
            {
                float y = Above(line, w, name, hint, found);
                SliderAt(line, key, y, w, item, binding.Read(), idle, value =>
                {
                    binding.Write(value);
                    Hold(key, item.Live);
                });
                return y + 52f;
            }
            case CenterKind.Text:
            {
                float y = Above(line, w, name, null, found);
                string label = binding.Label?.Invoke() ?? item.Action;
                float wide = ButtonWidth(label);
                string text = _drafts.TryGetValue(key, out string draft) ? draft : binding.ReadText?.Invoke() ?? "";
                line.Box(CenterPlate.Well, 0f, y, w - wide - 10f, 48f);
                Action send = () => SendText(key, binding);
                line.Add(new CenterNode(CenterShape.Input, 14f, y + 4f, w - wide - 38f, 40f, "text")
                {
                    Text = text, Hint = hint, Size = 17f, Context = "center_" + key.Replace('/', '_').Replace('-', '_'), Says = name,
                    Typed = typed =>
                    {
                        _drafts[key] = typed;
                        binding.WriteText?.Invoke(typed);
                    },
                    Entered = _ => send(),
                });
                ButtonAt(line, label, w - wide, y, wide, 48f, true, send);
                return y + 60f;
            }
            default:
                throw new InvalidOperationException("No line for " + item.Kind);
        }
    }

    private float Above(CenterNode line, float w, string name, string hint, bool found)
    {
        Rule(line, 0f, 0f, w);
        return 12f + DrawLabel(line, 0f, 12f, w, name, hint, found) + 7f;
    }

    private static int Now(CenterBinding binding) => (int)Math.Round(binding.Read());

    private void Write(CenterBinding binding, float value)
    {
        binding.Write(value);
        Stale = true;
    }

    private void PressOf(string key, CenterItem item, CenterBinding binding)
    {
        if (item.Twice && _sure != key)
        {
            _sure = key;
            _sureLeft = 4f;
        }
        else
        {
            _sure = null;
            binding.Press(null);
        }
        Stale = true;
    }

    private void SendText(string key, CenterBinding binding)
    {
        string text = _drafts.TryGetValue(key, out string draft) ? draft : binding.ReadText?.Invoke() ?? "";
        _drafts.Remove(key);
        binding.Press(text);
        Stale = true;
    }

    // ── Controls ──

    // The options share the width evenly, or by their words when one of them would not fit.
    private void Options(CenterNode into, float x, float y, float w, string[] options, int now, CenterPlate picked, int words, Action<int> pick)
    {
        CenterNode tray = into.Group(x, y, w, 56f);
        tray.Plate = CenterPlate.Tray;
        float size = options.Length > 4 ? 16f : 17f, room = w - 12f - 3f * (options.Length - 1), even = room / options.Length;
        var wide = new float[options.Length];
        float all = 0f, most = 0f;
        for (int i = 0; i < options.Length; i++)
        {
            wide[i] = Wide(options[i], size) + 8f;
            all += wide[i];
            most = Math.Max(most, wide[i]);
        }
        float spare = (room - all) / options.Length, at = 6f;
        for (int i = 0; i < options.Length; i++)
        {
            int option = i;
            float own = most <= even ? even : wide[i] + spare;
            CenterNode cell = tray.Group(at, 6f, own, 44f);
            if (i == now) cell.Plate = picked;
            cell.Click(() => pick(option), options[i]);
            cell.Words(options[i], 0f, 0f, own, 44f, size, i == now ? words : CenterInk.Soft, CenterAlign.Middle);
            at += own + 3f;
        }
    }

    private static void Pick(CenterNode into, float x, float y, float w, string text, bool on, bool idle, Action flip)
    {
        CenterNode pick = into.Group(x, y, w, 44f);
        pick.Plate = on ? CenterPlate.PickOn : CenterPlate.PickOff;
        pick.Click(flip, text);
        pick.Box(!on ? CenterPlate.BoxOff : idle ? CenterPlate.BoxIdle : CenterPlate.BoxOn, 12f, 11f, 22f, 22f);
        if (on) pick.Glyph("check", 14f, 13f, 18f, idle ? CenterInk.White : CenterInk.OnYellow);
        pick.Words(text, 41f, 0f, w - 47f, 44f, 17f, on ? CenterInk.White : CenterInk.Soft);
    }

    private void SliderAt(CenterNode line, string key, float y, float w, CenterItem item, float value, bool idle, Action<float> slide)
    {
        float number = Math.Max(66f, Math.Max(Wide(Show(item.Most, item), 22f), Wide(Show(item.Least, item), 22f)) + 4f), track = w - number - 14f;
        line.Add(new CenterNode(CenterShape.Slider, 0f, y, track, 44f, "slider")
        {
            Least = item.Least, Most = item.Most, Step = item.Step, Value = Math.Max(item.Least, Math.Min(item.Most, value)), Idle = idle, Says = item.Name,
            Slide = raw =>
            {
                float snapped = Snap(raw, item);
                if (Math.Abs(snapped - value) < item.Step * .25f && _held != key) return;
                slide(snapped);
                Stale = true;
            },
        });
        line.Words(Show(value, item), w - number, y, number, 44f, 22f, idle ? CenterInk.Soft : CenterInk.Yellow, CenterAlign.Right);
    }

    private static float Snap(float raw, CenterItem item)
    {
        double steps = Math.Round((raw - item.Least) / item.Step);
        return (float)Math.Round(Math.Max(item.Least, Math.Min(item.Most, item.Least + steps * item.Step)), 3);
    }

    private static string Show(float value, CenterItem item) =>
        Math.Round(value, item.Step < .1f ? 2 : item.Step < 1f ? 1 : 0).ToString("0.##", CultureInfo.InvariantCulture) + item.Unit;

    private void Hold(string key, bool live, float left = .6f)
    {
        // The background is behind the window in the lobby, everything else in a match.
        bool behind = key.StartsWith("lobby-background/", StringComparison.Ordinal) != _world.InMatch;
        if (live && behind && _world.Look == Tiles) _held = key;
        _heldLeft = left;
    }

    // ── The pages of the window itself ──

    private static readonly CenterItem WindowSize = new CenterItem { Id = "window-size", Name = "窗口大小", Least = 65f, Most = 100f, Step = 5f, Unit = "%" };
    private const float LeastBall = 36f, LeastTouchedBall = 48f, MostBall = 200f;
    private static readonly CenterItem BallSolid = new CenterItem { Id = "ball-solid", Name = "悬浮球不透明度", Least = 20f, Most = 100f, Step = 5f, Unit = "%" };

    private float DrawLook(CenterNode into, float x, float y, float w)
    {
        y = Title(into, "外观", "调整这个窗口和悬浮球。", x, y, w);
        bool beside = _world.Look == Beside;
        CenterNode look = into.Group(x, y, w, 0f, "look");
        float at = Above(look, w, "样式", null, false);
        Options(look, 0f, at, w, new[] { "格子", "靠边" }, beside ? 1 : 0, CenterPlate.Picked, CenterInk.OnYellow, SetLook);
        string tip = (beside ? "只占一侧，边调边看画面。" : "全部功能一屏看完。") + "两种样式的设置是同一份。";
        float high = High(tip, HintSize, w, true);
        look.Prose(tip, 0f, at + 64f, w, high, HintSize, CenterInk.Soft);
        y += at + 64f + high + 10f;
        if (beside)
        {
            CenterNode side = into.Group(x, y, w, 0f, "side");
            at = Above(side, w, "靠在哪一边", null, false);
            Options(side, 0f, at, w, new[] { "左边", "右边" }, _world.Side, CenterPlate.Picked, CenterInk.OnYellow, picked =>
            {
                _world.Side = picked;
                Stale = true;
            });
            y += at + 66f;
        }
        y = LookSlider(into, WindowSize, x, y, w);
        y = DrawBallLine(into, x, y, w);
        // Every step of it is one that is seen.
        float step = _world.BallStep;
        y = LookSlider(into, new CenterItem
        {
            Id = "ball-size", Name = "悬浮球大小", Step = step,
            Least = (float)Math.Ceiling((_world.IsMobile ? LeastTouchedBall : LeastBall) / step - .01f) * step, Most = (float)Math.Floor(MostBall / step + .01f) * step,
        }, x, y, w);
        y = LookSlider(into, BallSolid, x, y, w, _world.IsMobile ? "长按或点击展开时会完全显示。画面顶部的提示也一起变" : "鼠标碰到时会完全显示。画面顶部的提示也一起变");
        y = LookSwitch(into, "ball-hide", "ball", "贴边自动隐藏", "悬浮球会吸到屏幕左边或右边，不用时只探出半个", x, y, w);
        y = LookSwitch(into, "ball-greeting", "greeting", "节日彩蛋", "新年、春节和角色生日，当天第一次进大厅时出现。过节时对局里也偶尔会动", x, y, w);
        y = DrawEggLine(into, x, y, w);
        y = LookSwitch(into, "medal-show", "medal-show", "获得成就时弹出动画", "关闭后照样能获得，在彩蛋收藏里查看", x, y, w);
        if (!_world.IsMobile) y = DrawKeyLine(into, "显示或隐藏悬浮球", "AssistVisibility", x, y, w);
        y = DrawQuickPicks(into, x, y, w);
        Action report = _world.Report;
        if (report != null)
        {
            CenterNode line = into.Group(x, y, w, 0f, "report");
            float wide = ButtonWidth("写反馈");
            float next = Begin(line, 0f, 0f, w, "遇到问题", "打开反馈页，版本自动填好", w - wide - 14f, 48f, false, out float middle);
            ButtonAt(line, "写反馈", w - wide, middle - 24f, wide, 48f, false, report);
            y += next;
        }
        Rule(into, x, y, w);
        Link(into, "外观恢复默认", x, y + 8f, 44f, 17f, ResetLook);
        return DrawFoot(into, _world.About, x, y + 52f, w);
    }

    private float LookSwitch(CenterNode into, string id, string group, string name, string hint, float x, float y, float w)
    {
        CenterBinding binding = _world.Store.Item("look", id);
        if (binding == null || (binding.Shown != null && !binding.Shown())) return y;
        CenterNode line = into.Group(x, y, w, 0f, group);
        float next = Begin(line, 0f, 0f, w, name, hint, w - 78f, 44f, false, out float middle);
        SwitchAt(line, w - 64f, middle - 22f, binding.On, false, name, () => Write(binding, binding.On ? 0f : 1f));
        return y + next;
    }

    private float LookSlider(CenterNode into, CenterItem item, float x, float y, float w, string hint = null)
    {
        CenterBinding binding = _world.Store.Item("look", item.Id);
        if (binding == null) return y;
        CenterNode line = into.Group(x, y, w, 0f, item.Id);
        float at = Above(line, w, item.Name, hint, false);
        SliderAt(line, "look/" + item.Id, at, w, item, binding.Read(), false, value =>
        {
            if (item == WindowSize && _sizeBefore == null) _sizeBefore = WindowScale();
            binding.Write(value);
            _heldLeft = .1f;
        });
        return y + at + 52f;
    }

    private void SetLook(int look)
    {
        if (look == _world.Look) return;
        _world.Look = look;
        // What was open stays open, and is scrolled to in the other look.
        _keep++;
        Stale = true;
    }

    private float WindowScale()
    {
        if (_sizeBefore != null) return _sizeBefore.Value;
        CenterBinding size = _world.Store.Item("look", "window-size");
        return size == null ? 1f : Math.Max(.65f, Math.Min(1f, size.Read() / 100f));
    }

    private List<string> QuickOnes()
    {
        var quick = new List<string>();
        foreach (string id in (_world.Quick ?? "").Split(','))
        {
            CenterFeature feature = Find(id.Trim());
            if (feature != null && HasSwitch(feature) && quick.Count < MostQuick && !quick.Contains(feature.Id)) quick.Add(feature.Id);
        }
        return quick;
    }

    /// <summary>What the small panel shows, for whoever shows the same elsewhere.</summary>
    internal List<KeyValuePair<CenterFeature, bool>> QuickNow()
    {
        var now = new List<KeyValuePair<CenterFeature, bool>>();
        foreach (string id in QuickOnes())
        {
            CenterFeature feature = Find(id);
            now.Add(new KeyValuePair<CenterFeature, bool>(feature, IsOn(feature)));
        }
        return now;
    }

    /// <summary>The same as a click on its line, when it is not like that already.</summary>
    internal void Turn(string id, bool on)
    {
        CenterFeature feature = Find(id);
        if (feature != null && HasSwitch(feature) && IsOn(feature) != on) Flip(feature);
    }

    private float DrawQuickPicks(CenterNode into, float x, float y, float w)
    {
        CenterNode line = into.Group(x, y, w, 0f, "quick");
        float at = Above(line, w, "常用开关", "点悬浮球时先出现这几个，最多 " + MostQuick + " 个", false), left = 0f;
        List<string> quick = QuickOnes();
        foreach (CenterFeature feature in Shown())
        {
            if (!HasSwitch(feature)) continue;
            string id = feature.Id;
            string name = Cut(feature.Name, 17f, 200f);
            float wide = (float)Math.Ceiling(Wide(name, 17f)) + 54f;
            if (left > 0f && left + wide > w + .5f)
            {
                left = 0f;
                at += 52f;
            }
            Pick(line, left, at, wide, name, quick.Contains(id), false, () => PickQuick(id));
            left += wide + 8f;
        }
        return y + at + 54f;
    }

    private void PickQuick(string id)
    {
        List<string> quick = QuickOnes();
        if (!quick.Remove(id))
        {
            if (quick.Count >= MostQuick)
            {
                Say("最多放 " + MostQuick + " 个，先取消一个");
                return;
            }
            quick.Add(id);
        }
        _world.Quick = string.Join(",", quick.ToArray());
        Stale = true;
    }

    private void ResetLook()
    {
        var back = new List<Action>();
        Action also = _world.Store.Also("look")?.Invoke();
        if (also != null) back.Add(also);
        foreach (string id in new[] { "window-size", LookKey, FigureKey, "ball-size", "ball-solid", "ball-hide", "ball-greeting", "medal-show" })
        {
            CenterBinding binding = _world.Store.Item("look", id);
            if (binding != null) Restore(binding, back);
        }
        string quick = _world.Quick;
        back.Add(() => _world.Quick = quick);
        _world.Quick = null;
        Say("外观已恢复默认", () =>
        {
            for (int i = back.Count - 1; i >= 0; i--) back[i]();
        });
    }

    private float Title(CenterNode into, string name, string what, float x, float y, float w)
    {
        into.Words(name, x, y, w, 44f, 29f, CenterInk.White);
        float high = High(what, 17f, w, true);
        into.Prose(what, x, y + 50f, w, high, 17f, CenterInk.Soft);
        return y + 50f + high + 12f;
    }

    private float DrawKeys(CenterNode into, float x, float y, float w)
    {
        y = Title(into, "快捷键", "点“修改”，再按你想用的键。鼠标侧键，或者加上 Ctrl、Shift、Alt 都可以。", x, y, w);
        string news = _world.KeyNews;
        if (!string.IsNullOrEmpty(news))
        {
            float high = High(news, 16f, w - 34f, true) + 24f;
            into.Box(CenterPlate.Notice, x, y, w, high);
            into.Prose(news, x + 18f, y + 12f, w - 34f, high - 24f, 16f, CenterInk.White);
            y += high + 10f;
        }
        string waiting = _world.KeyWaiting;
        foreach (string[] shortcut in CenterCatalog.Shortcuts)
        {
            string id = shortcut[0], key = _world.KeyText(id);
            if (key == null) continue;
            CenterNode line = into.Group(x, y, w, 0f, id);
            bool now = waiting == id;
            string cap = now ? "请按键" : key.Length == 0 ? "没有" : key, action = now ? "取消" : "修改";
            float button = ButtonWidth(action, 17f), wide = Math.Max(44f, Wide(cap, 16f) + 20f), room = w - button - wide - 28f;
            float next = Begin(line, 0f, 0f, w, shortcut[1], null, room, 44f, false, out float middle);
            line.Box(now ? CenterPlate.Bright : CenterPlate.KeyCap, w - button - 12f - wide, middle - 15f, wide, 30f);
            line.Words(cap, w - button - 12f - wide, middle - 15f, wide, 30f, 16f, now ? CenterInk.OnYellow : 0x17141F, CenterAlign.Middle);
            ButtonAt(line, action, w - button, middle - 22f, button, 44f, false, () =>
            {
                if (now) _world.CancelKey();
                else _world.ChangeKey(id);
                Stale = true;
            }, 17f).Says = action + shortcut[1];
            if (now)
            {
                float clear = ButtonWidth("不设快捷键", 17f), back = ButtonWidth("恢复这一个", 17f), at = w - back;
                ButtonAt(line, "恢复这一个", at, next + 2f, back, 44f, false, () => ChangeOf(_world.ResetKey, id), 17f);
                // The window could not be opened any more.
                if (id != "Center") ButtonAt(line, "不设快捷键", at - clear - 8f, next + 2f, clear, 44f, false, () => ChangeOf(_world.ClearKey, id), 17f);
                next += 56f;
            }
            y += next;
        }
        const string Fixed = "语音字幕的 F6 和帧率上限的 F10 是固定的，不能修改。";
        Rule(into, x, y, w);
        float note = High(Fixed, HintSize, w, true);
        into.Prose(Fixed, x, y + 12f, w, note, HintSize, CenterInk.Faint);
        y += note + 16f;
        Link(into, "全部恢复默认", x, y, 44f, 17f, () =>
        {
            _world.ResetKeys();
            Say("快捷键已恢复默认");
        });
        return y + 48f;
    }

    private void ChangeOf(Action<string> change, string id)
    {
        change(id);
        Stale = true;
    }

    private float DrawNothing(CenterNode into, float x, float y, float w)
    {
        string title = "没有找到“" + Query.Trim() + "”";
        float high = High(title, 25f, w);
        into.Add(new CenterNode(CenterShape.Text, x, y + 20f, w, high) { Text = title, Size = 25f, Wrap = true });
        y += high + 30f;
        const string Try = "换个说法试试，比如“箭头”“倍速”“字幕”。";
        float words = High(Try, 17f, w, true);
        into.Prose(Try, x, y, w, words, 17f, CenterInk.Soft);
        ButtonAt(into, "清空搜索", x, y + words + 16f, ButtonWidth("清空搜索"), 48f, false, () => Search(""));
        // Whoever looks for something that does not work ends up here as well.
        Action report = _world.Report;
        if (report != null) ButtonAt(into, "写反馈", x + ButtonWidth("清空搜索") + 10f, y + words + 16f, ButtonWidth("写反馈"), 48f, false, report);
        return y + words + 80f;
    }

    // What the right side of the board, or the side panel, is about.
    private float DrawChosen(CenterNode into, float x, float y, float w, bool picture)
    {
        if (Query.Trim().Length > 0 && !AnyHit()) return DrawNothing(into, x, y, w);
        if (Chosen == LookPage) return DrawLook(into, x, y, w);
        if (Chosen == KeysPage) return DrawKeys(into, x, y, w);
        CenterFeature feature = Find(Chosen);
        if (feature == null)
        {
            List<CenterFeature> shown = Shown();
            feature = Find(FirstChoice) ?? (shown.Count > 0 ? shown[0] : null);
            if (feature == null) return y;
            Chosen = feature.Id;
        }
        return DrawFeature(into, feature, x, y, w, picture, true);
    }
}
