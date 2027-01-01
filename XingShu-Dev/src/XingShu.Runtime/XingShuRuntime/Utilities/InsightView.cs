using System;
using System.Collections.Generic;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// What the hint needs to know, and what is done for it.
internal sealed class InsightHost
{
    internal Func<bool> Folded, Locked;
    // Whether nobody has put the strip at the right anywhere, so that it goes below the buttons of the game.
    internal Func<bool> AtHome;
    internal Func<Vector2> Place;
    internal Action<Vector2> Moved;
    internal Func<float> Scale;
    internal Action Fold, Settings, Close;
}

// What the chips add to the attack, on a tag right behind the number of the game, and all the others on a strip at the right.
// Folded, only the first number is left.
internal sealed class InsightView
{
    internal const string StripName = "XINGSHU_MegathSkillDamagePanel";
    private const float Margin = 4f, Bottom = 252f, Pinned = 5f, Tool = 34f, TipWidth = 330f, Tuck = 40f;
    private static readonly string[] ToolTells = { "只留加成", "设置", "这一局不再显示" };

    private readonly PanelGuard _guard = new PanelGuard("insight");
    private readonly InsightRows _rows = new InsightRows();
    private readonly InsightStrip _strip = new InsightStrip();
    private readonly InsightHost _host;
    private UIBattleInfoPanel _home;
    private Controller _buffs;
    private InsightScene _scene;
    private string _drawn = "";
    private Sheet _sum, _chips, _side, _tools, _tip;
    private GTextField _tell;
    private string _tipDrawn = "";
    private StatsFade _tipFade, _sideFade;
    // What has opened over the strip.
    private readonly List<PanelBox> _others = new List<PanelBox>();
    private float _pinned, _seen;
    // On a phone a tap shows what pointing at it shows elsewhere.
    private Sheet _tapped;
    private Vector2 _tapAt;
    private bool _dragging, _numberDue, _beside;

    internal InsightView(InsightHost host) => _host = host;

    // Where the strip at the right is now, as a share of the room it has.
    internal Vector2 Spot { get; private set; } = new Vector2(1f, .42f);

    private static float Finger => XingShuMobileUIHelper.IsMobile ? 1.22f : 1f;
    private float SideScale => _host.Scale() * Finger;

    internal void Show(UIBattleInfoPanel home, InsightScene scene)
    {
        if (!_guard.Ready) return;
        try
        {
            if (_home != home || Lost(_sum) || Lost(_chips) || Lost(_side) || Lost(_tools) || Lost(_tip)) Build(home);
            _scene = scene;
            Draw();
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    private bool Lost(Sheet sheet) => sheet == null || PanelParts.Lost(sheet.Root, _home);

    internal void Drop()
    {
        if (_side != null && !_side.Root.isDisposed) _side.Root.StopDrag();
        foreach (Sheet sheet in new[] { _sum, _chips, _side, _tools, _tip })
            if (sheet != null && !sheet.Root.isDisposed) sheet.Root.Dispose();
        _sum = _chips = _side = _tools = _tip = null;
        _tell = null;
        _home = null;
        _buffs = null;
        _scene = null;
        _tapped = null;
        _drawn = _tipDrawn = "";
        _dragging = false;
        _tipFade.Step(true, 0f, true);
    }

    private void Build(UIBattleInfoPanel home)
    {
        Drop();
        _home = home;
        _buffs = home.GetController("showBuff");
        // The tag lies on the plate of the chips.
        _chips = new Sheet(home, "XINGSHU_InsightChips", true);
        _sum = new Sheet(home, "XINGSHU_InsightSum", true);
        _side = new Sheet(home, StripName, true);
        RightEdge.Strip = _side.Root;
        _tools = new Sheet(home, "XINGSHU_InsightTools", true);
        _tip = new Sheet(home, "XINGSHU_InsightTip", false);
        _tell = new GTextField { touchable = false, autoSize = AutoSizeType.Height, singleLine = false, align = AlignType.Left };
        TextFormat format = _tell.textFormat;
        format.font = PanelLabel.Words;
        format.color = Color.white;
        format.lineSpacing = 6;
        _tell.textFormat = format;
        _tell.stroke = 1;
        _tell.strokeColor = PanelParts.Color(PanelInk.Black);
        _tip.Root.AddChild(_tell);

        _sum.Root.onClick.Add((EventCallback0)(() => _host.Fold()));
        _chips.Root.onClick.Add((EventCallback1)(context =>
        {
            if (Stage.touchScreen) Tap(_chips, context);
            else _host.Fold();
        }));
        _side.Root.onClick.Add((EventCallback1)(context =>
        {
            if (Stage.touchScreen) Tap(_side, context);
        }));
        _tools.Root.onClick.Add((EventCallback1)(context =>
        {
            int tool = ToolAt(_tools.Root.GlobalToLocal(context.inputEvent.position));
            _tapped = null;
            if (tool == 0) _host.Fold();
            else if (tool == 1) _host.Settings();
            else if (tool == 2) _host.Close();
        }));
        _side.Root.onDragStart.Add((EventCallback0)(() =>
        {
            // The game keeps it in here. Moving it back in between would add up with the way of the pointer.
            float over = InsightStrip.Over * SideScale;
            _side.Root.dragBounds = _home.TransformRect(new Rect(Margin, Margin + over, _home.width - 2f * Margin, _home.height - 2f * Margin - over), GRoot.inst);
            _tapped = null;
            _dragging = true;
        }));
        _side.Root.onDragEnd.Add((EventCallback0)(() =>
        {
            _dragging = false;
            Within(_side.Root.x, _side.Root.y);
            _host.Moved(Spot);
        }));
    }

    private void Tap(Sheet sheet, EventContext context)
    {
        _tapAt = sheet.Root.GlobalToLocal(context.inputEvent.position);
        _tapped = sheet;
        _pinned = Time.unscaledTime + Pinned;
    }

    // ── drawing ──

    private void Draw()
    {
        bool locked = _host.Locked();
        _side.Root.draggable = !locked;
        if (locked && _side.Root.dragging) _side.Root.StopDrag();
        GTextField native = _home.txt_ATK;
        bool folded = _host.Folded(), touch = Stage.touchScreen;
        float side = SideScale, pixel = PlayerPanelRows.Pixel, room = Room(side), end = native.x + native.textWidth;
        string key = string.Join("|", Key(_scene), folded, touch, side, pixel, room, end, native.y, native.textFormat.size, _home.width, _home.height, _scene.Hand);
        if (key == _drawn) return;
        _drawn = key;
        _tipDrawn = "";
        Sum(native, folded, touch, end, out float right);
        Chips(native, folded, right);
        Side(folded, side, room);
        PanelParts.Finish(_sum.Root);
        PanelParts.Finish(_chips.Root);
        PanelParts.Finish(_side.Root);
    }

    private static string Key(InsightScene scene)
    {
        var text = new System.Text.StringBuilder();
        text.Append(scene.Sum.BasePanelAtk).Append(' ').Append(scene.Bonus).Append(' ').Append(scene.Sum.EffectCardBonusDmg);
        foreach (InsightChip chip in scene.Sum.Chips) text.Append(';').Append(chip.Id).Append((int)chip.State).Append(chip.Bonus).Append(chip.Word).Append(chip.Tell);
        foreach (InsightBlock block in scene.Blocks) text.Append(';').Append(block.Big).Append(block.Tell);
        return text.ToString();
    }

    private static float LeftScale => XingShuMobileUIHelper.IsMobile ? 1.12f : 1f;

    // Where the plates end: between the number and the button below it, which shows all of the chips.
    private static float Ground(GTextField native) => native.y + native.height - 5f;

    // What is added, on a tag that touches the number of the game. The plate of the chips comes out from under it.
    private void Sum(GTextField native, bool folded, bool touch, float end, out float right)
    {
        bool chips = _scene.Has(chip => chip.Attack && InsightScene.Shown(chip)), adds = _scene.Bonus > 0;
        // With nothing to add there still has to be something that brings the rest back.
        _numberDue = adds || folded && !_scene.Empty || touch && chips;
        right = end + 12f;
        if (!_numberDue) return;
        float k = LeftScale, high = 42f * k, pad = 14f * k;
        _sum.Begin();
        float wide = _sum.Write("+" + _scene.Bonus, pad, high * .5f + 11.5f * k, 30f * k, adds ? PanelInk.Ink : PanelInk.Soft, 0f, true, -1f) + 2f * pad;
        Lean(_sum.Under.Mesh, wide * .5f, high * .5f, wide, high, 3.5f * k, adds ? PanelInk.Lit : ComicChrome.ButtonIdle);
        _sum.Root.SetSize(wide, high);
        _sum.Root.SetXY(end + 5f, Ground(native) - InsightRows.Height * k * .5f - high * .5f);
        _sum.End();
        right = end + 5f + wide;
    }

    private void Chips(GTextField native, bool folded, float left)
    {
        _chips.Begin();
        float scale = LeftScale, hand = InsightRows.HandLeft(_home.width, _scene.Hand);
        if (folded) _rows.Cells.Clear();
        else _rows.Lay(_scene, left, _numberDue ? Tuck * scale : 0f, Ground(native), hand - 8f, hand + 76f, _home.list_Buff.x + _home.list_Buff.width + 4f, scale);
        if (_rows.Cells.Count > 0)
        {
            PanelBox all = _rows.Box;
            _chips.Root.SetSize(all.W, all.H);
            _chips.Root.SetXY(all.X, all.Y);
            foreach (PanelBox plate in _rows.Plates) Plate(_chips.Under.Mesh, new PanelBox(plate.X - all.X, plate.Y - all.Y, plate.W, plate.H), 12f, 2.6f);
            foreach (InsightCell cell in _rows.Cells)
            {
                float x = cell.Box.X - all.X, y = cell.Box.Y - all.Y, middle = x + cell.Box.W * .5f;
                Chip(_chips, cell.Chip, middle - 1f * scale, y + 4f * scale, 38f * scale, 18f * scale, 13f * scale, y + 54f * scale);
            }
        }
        _chips.End();
    }

    private void Side(bool folded, float scale, float room)
    {
        _side.Begin();
        if (folded) _strip.Items.Clear();
        else
        {
            _beside = false;
            _strip.Lay(_scene, room / scale);
            // Below the buttons it would get to the one that rolls the die. Beside them there is more room.
            _beside = _host.AtHome() && _strip.Height * scale > _home.height - Bottom - HomeAt(scale, false).y + 1f;
            if (_beside) _strip.Lay(_scene, Mathf.Max(room, _home.height * .5f - Bottom + InsightStrip.Width) / scale);
        }
        if (_strip.Items.Count > 0)
        {
            float k = scale, wide = InsightStrip.Width * k;
            _side.Root.SetSize(wide, _strip.Height * k);
            Plate(_side.Under.Mesh, new PanelBox(0f, 0f, wide, _strip.Height * k), 13f * k, 3f * k);
            foreach (InsightItem item in _strip.Items)
            {
                float x = item.Box.X * k, y = item.Box.Y * k, w = item.Box.W * k, h = item.Box.H * k, middle = x + w * .5f;
                switch (item.Kind)
                {
                    case InsightKind.Tag:
                        Lean(_side.Over.Mesh, middle, y + h * .5f, 56f * k, 25f * k, 3f * k, PanelInk.Lit);
                        _side.Write(item.Text, middle, y + h * .5f + PanelLabel.HalfWord * 16f * k, 16f * k, PanelInk.Ink, 0f, false);
                        break;
                    case InsightKind.Big:
                        _side.Write(item.Text, middle, y + 28f * k, (item.Text.Length > 3 ? 25f : 30f) * k, item.Color, 2.6f * k, true);
                        break;
                    case InsightKind.Line:
                        _side.Write(item.Text, middle, y + 14f * k, 14f * k, item.Color, 1.2f * k, false);
                        break;
                    case InsightKind.Rule:
                        _side.Under.Mesh.RoundRect(new PanelBox(x + 13f * k, y + 3f * k, w - 26f * k, 2f * k), 1f * k, PanelInk.Mark);
                        break;
                    case InsightKind.Chip:
                        Chip(_side, item.Chip, middle, y, InsightStrip.Picture * k, 20f * k, 14f * k, y + 61f * k);
                        break;
                    case InsightKind.Small:
                        Chip(_side, item.Chip, middle, y + 2f * k, InsightStrip.SmallPicture * k, 16f * k, 0f, 0f);
                        break;
                }
            }
        }
        _side.End();
        // Something that hangs down already is not caught by a click any more.
        _side.Root.draggable = !_host.Locked();
    }

    // Its picture, the number at the lower right of that, and a word below.
    private static void Chip(Sheet to, InsightChip chip, float middle, float y, float side, float digits, float words, float baseline)
    {
        bool waits = chip.State == InsightState.Waits;
        to.Picture(Icon(chip.Id), middle - side * .5f, y, side, waits ? .42f : 1f);
        if (chip.Bonus > 0)
        {
            // A damage of its own is no addition.
            bool plain = chip.State == InsightState.Note && (chip.Id == GameInsightMath.ChipRailgun || chip.Id == GameInsightMath.ChipGoldenShootingStar);
            to.Write((plain ? "" : "+") + chip.Bonus, middle + side * (words > 0f ? .36f : .16f), y + side * .92f, digits, chip.State == InsightState.Adds ? PanelInk.Up : waits ? PanelInk.Soft : PanelInk.Text, digits * .12f, true);
        }
        if (words > 0f && chip.Word.Length > 0)
            to.Write(chip.Word, middle, baseline, words, waits || chip.State == InsightState.Warns ? PanelInk.Down : PanelInk.Text, words * .09f, false, 0f, words * 3.9f);
    }

    private static string Icon(int id)
    {
        try
        {
            return UIHelper.GetRelicInfoConfigure(id)?.Icon ?? "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    // The plate of the statistics, below others on the same mesh.
    private static void Plate(PanelMesh mesh, PanelBox box, float corner, float rim)
    {
        mesh.RoundRect(box, corner, PanelInk.Contour);
        mesh.RoundRect(box.Grow(-rim * .45f), corner - rim * .45f, PanelInk.Edge);
        mesh.RoundRect(box.Grow(-rim * 1.3f), corner - rim * 1.3f, PanelInk.Plate);
    }

    private static void Lean(PanelMesh mesh, float x, float y, float w, float h, float line, int face)
    {
        float lean = h * .11f, round = h * .18f, halfW = w * .5f - round - line - lean, halfH = h * .5f - round - line;
        float[] corners = { x - halfW + lean, y - halfH, x + halfW + lean, y - halfH, x + halfW - lean, y + halfH, x - halfW - lean, y + halfH };
        mesh.Rounded(corners, round + line, PanelInk.Ink);
        mesh.Rounded(corners, round, face);
    }

    // ── in every frame ──

    internal void Tick()
    {
        float now = Time.unscaledTime, passed = now - _seen;
        _seen = now;
        if (_home == null || _scene == null) return;
        if (_home.isDisposed || Lost(_side))
        {
            Drop();
            return;
        }
        try
        {
            // What a state does is written over the same place.
            bool free = _buffs == null || _buffs.selectedIndex != 1;
            PanelParts.Show(_sum.Root, free && _numberDue);
            // Several rows would look out above the list of the game. Everything lower lies under it.
            float list = ListTop();
            PanelParts.Show(_chips.Root, free && _rows.Cells.Count > 0 && (list <= 0f || _chips.Root.y >= list));
            if (list > 0f && _tapped != _side) _tapped = null;
            bool due = _strip.Items.Count > 0, aside = due && !_dragging && Aside();
            _sideFade.Step(aside, passed, !due);
            _side.Root.alpha = _sideFade.Share;
            PanelParts.Show(_side.Root, due && _sideFade.Share > 0f);
            if (aside && _tapped == _side) _tapped = null;
            // Hidden in between, it is let go without a word.
            if (_dragging && GObject.draggingObject != _side.Root) _dragging = false;
            if (!_dragging) Settle();
            Point(passed);
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    // Where the list of all the chips begins, which the button below opens over this corner. 0 while it is closed.
    private float ListTop()
    {
        if (!SimpleSingletonProvider<UIManager>.hasInstance) return 0f;
        var pane = ShownNativeWindows.Find<BattleRelicInfoWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane as UIBattleRelicInfoWindow;
        return pane?.list_RelicGroup == null ? 0f : _home.GlobalToLocal(pane.list_RelicGroup.LocalToGlobal(Vector2.zero)).y;
    }

    // The lists of the game, the clues, what a tile does and the table of the statistics come over the strip for as long as
    // somebody reads them. Half of it looking out from below is of no use.
    private bool Aside()
    {
        _others.Clear();
        RightEdge.Lists(_others);
        RightEdge.Clues(_others);
        RightEdge.Tiles(_others);
        RightEdge.Table(_others);
        GComponent strip = _side.Root;
        Rect at = _home.TransformRect(new Rect(strip.x, strip.y, strip.width, strip.height), GRoot.inst);
        PanelBox box = new PanelBox(at.x, at.y, at.width, at.height).Grow(-10f);
        return _others.Exists(other => other.Meets(box));
    }

    // From the end of the column of buttons, or from where it has been put, down to the button that rolls the die.
    private float Room(float scale)
    {
        float top = _host.AtHome() ? HomeAt(scale, false).y : Mathf.Lerp(Margin, Reach(scale), _host.Place().y);
        float bottom = _host.AtHome() ? _home.height - Bottom : _home.height - Margin;
        return Mathf.Max(100f * scale, bottom - top);
    }

    // The lowest place for its upper edge.
    private float Reach(float scale) => Mathf.Max(Margin, _home.height - Margin - 100f * scale);

    private Vector2 HomeAt(float scale, bool beside)
    {
        float half = InsightStrip.Width * scale * .5f, x = _home.width - half - Margin, y = 448f, left = _home.width - 2f * half - Margin;
        if (SideColumn.TryPlace(SideColumn.End, out PanelBox box))
        {
            Vector2 at = GRoot.inst.TransformPoint(new Vector2(box.MiddleX, box.Y), _home);
            x = Mathf.Min(x, at.x);
            y = at.y;
            left = GRoot.inst.TransformPoint(new Vector2(box.X, box.Y), _home).x;
        }
        if (beside)
        {
            y = Mathf.Min(y, _home.height - Bottom - _side.Root.height);
            left -= 2f * half + 8f;
            // The board with the statistics can be there. Next to it there is always room.
            _others.Clear();
            RightEdge.Statistics(_others);
            float up = InsightStrip.Over * scale;
            foreach (PanelBox other in _others)
            {
                Rect board = GRoot.inst.TransformRect(new Rect(other.X, other.Y, other.W, other.H), _home);
                if (board.height < _home.height * .4f && board.yMax > y - up && board.y < y + _side.Root.height && board.xMax > left && board.x < left + 2f * half)
                    left = board.x - 2f * half - 8f;
            }
            return new Vector2(left, y);
        }
        return new Vector2(x - half, y + InsightStrip.Over * scale + 6f);
    }

    private void Settle()
    {
        float scale = SideScale;
        if (_host.AtHome())
        {
            Vector2 at = HomeAt(scale, _beside);
            Within(at.x, at.y);
            return;
        }
        Vector2 place = _host.Place();
        Within(Mathf.Lerp(Margin, _home.width - InsightStrip.Width * scale - Margin, place.x), Mathf.Lerp(Margin, Reach(scale), place.y));
    }

    private void Within(float x, float y)
    {
        GComponent strip = _side.Root;
        float scale = SideScale, mostX = Mathf.Max(Margin, _home.width - strip.width - Margin), over = InsightStrip.Over * scale;
        x = Mathf.Clamp(x, Margin, mostX);
        y = Mathf.Clamp(y, Margin + over, Mathf.Max(Margin + over, _home.height - strip.height - Margin));
        Spot = new Vector2(Mathf.InverseLerp(Margin, mostX, x), Mathf.InverseLerp(Margin, Reach(scale), y));
        float pixel = PlayerPanelRows.Pixel;
        strip.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(y, pixel));
    }

    // The text for what is pointed at, and the buttons beside the strip.
    private void Point(float passed)
    {
        Sheet over = null;
        Vector2 at = default;
        if (Stage.touchScreen)
        {
            if (_dragging || (_tapped != null && Time.unscaledTime > _pinned)) _tapped = null;
            over = _dragging ? null : _tapped;
            at = _tapAt;
        }
        else if (!_dragging && GObject.draggingObject == null)
        {
            GObject target = GRoot.inst.touchTarget;
            for (GObject up = target; up != null && over == null; up = up.parent)
                over = up == _sum.Root ? _sum : up == _chips.Root ? _chips : up == _side.Root ? _side : up == _tools.Root ? _tools : null;
            if (over != null) at = over.Root.GlobalToLocal(Stage.inst.touchPosition);
        }
        if (over != null && !over.Root.visible) over = null;

        bool tools = _side.Root.visible && !_dragging && (over == _side || over == _tools);
        if (tools) Tools();
        PanelParts.Show(_tools.Root, tools);

        string title = "", side = "", tell = "";
        if (over == _sum || over == _chips)
        {
            title = _scene.Title;
            side = _scene.Sides;
            tell = _scene.Attack();
            if (!Stage.touchScreen) tell += (tell.Length > 0 ? "\n" : "") + (_host.Folded() ? "点一下恢复全部" : "点一下只留加成");
        }
        else if (over == _side) _strip.Find(at.x / SideScale, at.y / SideScale, out title, out tell);
        else if (over == _tools && ToolAt(at) >= 0) title = ToolTells[ToolAt(at)];
        bool any = title.Length > 0;
        if (any) Tip(over, title, side, tell);
        _tipFade.Step(!any, passed, false);
        _tip.Root.alpha = _tipFade.Share;
        PanelParts.Show(_tip.Root, _tipFade.Share > 0f);
    }

    private static int ToolAt(Vector2 at)
    {
        int tool = Mathf.FloorToInt(at.y / ((Tool + 6f) * Finger));
        return tool >= 0 && tool < 3 ? tool : -1;
    }

    private void Tools()
    {
        float side = Tool * Finger, step = side + 6f * Finger, wide = side + 8f;
        GComponent root = _tools.Root;
        bool left = _side.Root.x >= wide;
        root.SetXY(left ? _side.Root.x - wide : _side.Root.x + _side.Root.width, Mathf.Clamp(_side.Root.y, 0f, Mathf.Max(0f, _home.height - 3f * step)));
        if (root.width == wide && _tools.Drawn) return;
        // It reaches to the strip, so that the pointer gets there.
        root.SetSize(wide, 3f * step);
        _tools.Begin();
        PanelMesh mesh = _tools.Under.Mesh;
        for (int i = 0; i < 3; i++)
        {
            var box = new PanelBox(4f, i * step, side, side);
            float x = box.MiddleX, y = box.MiddleY, arm = side * .2f, line = side * .055f;
            mesh.RoundRect(box, 9f, PanelInk.Ink);
            mesh.RoundRect(box.Grow(-2.4f), 7f, i == 0 ? ComicChrome.ButtonIdle : i == 1 ? ComicChrome.SkyDeep : ComicChrome.CrimsonDeep);
            if (i == 0) mesh.Stroke(x - arm, y, x + arm, y, line, PanelInk.Text);
            else if (i == 1)
                for (int k = -1; k <= 1; k += 2)
                {
                    mesh.Stroke(x - arm * 1.2f, y + k * arm * .75f, x + arm * 1.2f, y + k * arm * .75f, line * .8f, PanelInk.Text);
                    mesh.Disc(x - k * arm * .5f, y + k * arm * .75f, line * 2f, PanelInk.Text);
                }
            else
            {
                mesh.Stroke(x - arm * .8f, y - arm * .8f, x + arm * .8f, y + arm * .8f, line, PanelInk.Text);
                mesh.Stroke(x + arm * .8f, y - arm * .8f, x - arm * .8f, y + arm * .8f, line, PanelInk.Text);
            }
        }
        _tools.End();
        PanelParts.Finish(root);
    }

    private void Tip(Sheet over, string title, string side, string tell)
    {
        float k = Finger;
        string key = title + "|" + side + "|" + tell;
        if (key != _tipDrawn)
        {
            _tipDrawn = key;
            _tip.Begin();
            float pad = 14f * k;
            float titled = _tip.Write(title, pad, pad + 14f * k, 17f * k, PanelInk.Lit, 1.3f * k, false, -1f);
            float wide = Mathf.Min(TipWidth * k, _home.width - 20f), high = pad + 14f * k;
            if (side.Length > 0) _tip.Write(side, wide - pad, pad + 14f * k, 17f * k, PanelInk.Up, 1.6f * k, true, 1f);
            bool more = tell.Length > 0;
            PanelParts.Show(_tell, more);
            if (more)
            {
                TextFormat format = _tell.textFormat;
                int size = Mathf.RoundToInt(15f * k);
                if (format.size != size)
                {
                    format.size = size;
                    _tell.textFormat = format;
                }
                _tell.width = wide - 2f * pad + 4f;
                _tell.text = tell;
                _tell.SetXY(pad - 2f, high + 7f * k);
                // A short sentence needs no more than it takes.
                if (side.Length == 0) wide = Mathf.Max(titled, _tell.textWidth) + 2f * pad + 2f;
                high += 7f * k + _tell.height;
            }
            else wide = titled + 2f * pad;
            high += pad - 4f * k;
            Plate(_tip.Under.Mesh, new PanelBox(0f, 0f, wide, high), 12f, 2.8f);
            _tip.Root.SetSize(wide, high);
            _tip.End();
            PanelParts.Finish(_tip.Root);
        }
        GComponent box = _tip.Root;
        float x, y;
        if (over == _sum || over == _chips)
        {
            x = _sum.Root.visible ? _sum.Root.x : _chips.Root.x;
            y = (_chips.Root.visible ? Mathf.Min(_chips.Root.y, _home.txt_ATK.y) : _home.txt_ATK.y) - box.height - 10f;
        }
        else
        {
            float past = Tool * Finger + 18f;
            x = _side.Root.x - past - box.width;
            if (x < Margin) x = _side.Root.x + _side.Root.width + past;
            Vector2 pointed = over == _tools ? _tools.Root.xy + new Vector2(0f, ToolAt(Local(_tools)) * (Tool + 6f) * Finger) : _side.Root.xy + new Vector2(0f, Hovered());
            y = pointed.y;
        }
        float pixel = PlayerPanelRows.Pixel;
        box.SetXY(PanelGrid.Snap(Mathf.Clamp(x, Margin, Mathf.Max(Margin, _home.width - box.width - Margin)), pixel),
            PanelGrid.Snap(Mathf.Clamp(y, Margin, Mathf.Max(Margin, _home.height - box.height - Margin)), pixel));
    }

    private static Vector2 Local(Sheet sheet) => sheet.Root.GlobalToLocal(Stage.inst.touchPosition);

    // The upper edge of the part of the strip that is pointed at.
    private float Hovered()
    {
        float y = (Stage.touchScreen ? _tapAt : Local(_side)).y / SideScale;
        foreach (InsightItem item in _strip.Items)
            if (y >= item.Box.Y && y < item.Box.Bottom) return item.Box.Y * SideScale;
        return 0f;
    }

    // One part of all this, with everything that is drawn on it.
    private sealed class Sheet
    {
        internal readonly GComponent Root;
        internal readonly PanelCanvas Under, Over;
        private readonly GComponent _pictures, _words;
        private readonly List<GLoader> _loaders = new List<GLoader>();
        private readonly List<PanelLabel> _labels = new List<PanelLabel>(), _digits = new List<PanelLabel>();
        private int _pictured, _labelled, _counted;

        internal bool Drawn { get; private set; }

        internal Sheet(GComponent home, string name, bool touchable)
        {
            Root = new GComponent { name = name, touchable = touchable, opaque = touchable, fairyBatching = true, visible = false };
            if (touchable) XingShuOverlayInput.Protect(Root);
            Under = new PanelCanvas(Root);
            _pictures = PanelParts.Group(Root);
            Over = new PanelCanvas(Root);
            _words = PanelParts.Group(Root);
            home.AddChild(Root);
        }

        internal void Begin()
        {
            Under.Mesh.Clear(PlayerPanelRows.Pixel);
            Over.Mesh.Clear(PlayerPanelRows.Pixel);
            _pictured = _labelled = _counted = 0;
            Drawn = true;
        }

        // align: 0 around x, -1 from there on, 1 up to there. most: what it may take at most. Returns the width.
        internal float Write(string text, float x, float baseline, float size, int color, float rim, bool digits, float align = 0f, float most = float.MaxValue)
        {
            List<PanelLabel> labels = digits ? _digits : _labels;
            int index = digits ? _counted++ : _labelled++;
            if (index == labels.Count) labels.Add(new PanelLabel(_words, digits ? PanelLabel.Digits : PanelLabel.Words, false, PanelInk.Black));
            float wide = labels[index].Write(text, Mathf.Max(8, Mathf.RoundToInt(size)), color, rim);
            if (wide > most) wide = labels[index].Write(text, Mathf.Max(8, Mathf.FloorToInt(size * most / wide)), color, rim);
            labels[index].Place(x - wide * (align + 1f) * .5f, baseline);
            return wide;
        }

        internal void Picture(string url, float x, float y, float side, float alpha)
        {
            if (_pictured == _loaders.Count)
            {
                var made = new global::UI.TextureLoader { touchable = false, autoSize = false, fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
                _pictures.AddChild(made);
                _loaders.Add(made);
            }
            GLoader picture = _loaders[_pictured++];
            picture.SetSize(side, side);
            picture.SetXY(x, y);
            if (picture.url != url) picture.url = url;
            picture.alpha = alpha;
            PanelParts.Show(picture, url.Length > 0);
        }

        internal void End()
        {
            for (int i = _pictured; i < _loaders.Count; i++) PanelParts.Show(_loaders[i], false);
            for (int i = _labelled; i < _labels.Count; i++) _labels[i].Hide();
            for (int i = _counted; i < _digits.Count; i++) _digits[i].Hide();
            var area = new PanelBox(-60f, -24f, Root.width + 68f, Root.height + 32f);
            Under.Paint(area);
            Over.Paint(area);
        }
    }
}
