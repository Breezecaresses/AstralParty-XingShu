using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    // One room that can be opened with a click. Password is empty for one that is open to everybody.
    internal struct QuickRoom
    {
        internal string Name, Password;
    }

    internal struct QuickBarState
    {
        // On the page where a room is set up. Otherwise it is in the list of rooms.
        internal bool SettingUp;
        internal bool CanOpen, Busy, FillSeats;
        internal string Title, Line, Password;
        internal int Rooms, Chosen;

        internal string Key => string.Join("|", Title, Line, Password, Rooms, Chosen, SettingUp, CanOpen, Busy, FillSeats);
    }

    // Where the bar belongs: in this panel, under one of two buttons of it and clear of what is beside them.
    internal sealed class QuickBarHome
    {
        internal GComponent Panel;
        internal Func<GObject> InList, Join, SettingUp, Rules, Map;
    }

    /// <summary>
    /// The bar under the button that sets up a room: opens the room of last time or one that was kept, lets
    /// one choose which, and says whether bots take the empty seats.
    /// </summary>
    internal sealed class RoomQuickBar
    {
        private const float Pad = RoomQuickBarPlace.Pad, Gap = RoomQuickBarPlace.Gap, ButtonHigh = RoomQuickBarPlace.ButtonHigh, High = RoomQuickBarPlace.High;
        private const float ArrowWide = RoomQuickBarPlace.ArrowWide, KeepWide = RoomQuickBarPlace.KeepWide;
        private const float ListWide = 420f, RowHigh = 56f, RowStep = 60f, ListPad = 12f, Edge = 8f;
        private const int LitOver = 0xFFDA7A, Button = 0x4A4460, ButtonOver = 0x5D5678, Row = 0x3B3552, Off = 0x8D8A9C;

        private sealed class Part
        {
            internal GComponent Root;
            internal PanelCanvas Plate;
            internal bool Over;
        }

        internal readonly GComponent Root;
        private readonly QuickBarHome _home;
        private readonly Func<List<QuickRoom>> _rooms;
        private readonly Action<int> _choose;
        private readonly PanelCanvas _plate;
        private readonly Part _open, _arrow, _keep, _seats;
        private readonly GTextField _title, _line, _password, _keepWords, _seatWords;
        private QuickBarState _now;
        private string _key = "";
        private GComponent _list;
        private float _openWide = RoomQuickBarPlace.OpenMost;

        // Of the list that opens. The bar itself is as large as the room for it allows.
        private static float Scale => Stage.touchScreen ? RoomQuickBarPlace.TouchScale : 1f;

        private bool Choose => !_now.SettingUp && _now.Rooms > 1;

        internal RoomQuickBar(QuickBarHome home, string name, Action open, Action keep, Action seats, Func<List<QuickRoom>> rooms, Action<int> choose)
        {
            _home = home;
            _rooms = rooms;
            _choose = choose;
            Root = new GComponent { name = name, touchable = true, opaque = true, sortingOrder = 40 };
            XingShuOverlayInput.Protect(Root);
            _plate = new PanelCanvas(Root);
            _open = Make(Root, "QuickCreateBtn", open);
            _arrow = Make(Root, "QuickChooseBtn", Toggle);
            _keep = Make(Root, "QuickSaveBtn", keep);
            _seats = Make(Root, "QuickNoBotBtn", seats);
            _title = Label(_open.Root, AlignType.Left);
            _line = Label(_open.Root, AlignType.Left);
            _password = Label(_open.Root, AlignType.Left);
            _keepWords = Label(_keep.Root, AlignType.Center);
            _seatWords = Label(_seats.Root, AlignType.Center);
            home.Panel.AddChild(Root);
        }

        internal bool On(GComponent panel) => !Root.isDisposed && Root.parent == panel;

        internal void Show(QuickBarState state)
        {
            string key = state.Key + "|" + PlayerPanelRows.Pixel + "|" + Stage.touchScreen;
            if (key != _key)
            {
                // The rooms to choose from are no longer the same.
                if (state.Rooms != _now.Rooms || state.Chosen != _now.Chosen || state.SettingUp != _now.SettingUp) Close();
                _key = key;
                _now = state;
                if (!Place()) Draw();
                return;
            }
            Place();
        }

        internal void Dispose()
        {
            Close(immediate: true);
            if (!Root.isDisposed) Root.Dispose();
        }

        // Whether it has drawn the bar anew.
        private bool Place()
        {
            QuickBarHome home = _home;
            GComponent panel = home.Panel;
            GObject button = _now.SettingUp ? home.SettingUp() : home.InList(), left = _now.SettingUp ? home.Rules() : home.Join(), right = _now.SettingUp ? home.Map() : null;
            Root.visible = Here(button) && Here(left) && (!_now.SettingUp || Here(right));
            if (!Root.visible)
            {
                Close();
                return false;
            }
            RoomQuickBarPlace place = _now.SettingUp
                ? RoomQuickBarPlace.SettingUp(Box(button), Box(left), Box(right), panel.height, Stage.touchScreen)
                : RoomQuickBarPlace.InList(Box(button), Box(left), panel.width, panel.height, Choose, Stage.touchScreen);
            bool wider = Mathf.Abs(place.Open - _openWide) > .5f;
            bool moved = wider || Mathf.Abs(Root.scaleX - place.Scale) > .001f || Mathf.Abs(Root.x - place.X) > .5f || Mathf.Abs(Root.y - place.Y) > .5f;
            if (!moved) return false;
            bool open = _list != null;
            Close();
            _openWide = place.Open;
            Root.SetScale(place.Scale, place.Scale);
            Root.SetXY(place.X, place.Y);
            if (!wider && !open) return false;
            Draw();
            return true;
        }

        private static bool Here(GObject part) => part != null && !part.isDisposed;

        // In the panel, from the middle: that stays where it is while a button shrinks under a click.
        private PanelBox Box(GObject part)
        {
            Vector2 middle = _home.Panel.GlobalToLocal(part.LocalToGlobal(part.pivotAsAnchor
                ? new Vector2(part.width * (.5f - part.pivotX), part.height * (.5f - part.pivotY))
                : new Vector2(part.width * .5f, part.height * .5f)));
            return new PanelBox(middle.x - part.width * .5f, middle.y - part.height * .5f, part.width, part.height);
        }

        private void Draw()
        {
            QuickBarState now = _now;
            float wide = _openWide, seats = RoomQuickBarPlace.SeatsWide(now.SettingUp);
            bool choose = Choose, press = now.CanOpen && !now.Busy;
            float x = Pad;
            Set(_open, ref x, wide, true);
            Set(_arrow, ref x, ArrowWide, choose);
            Set(_keep, ref x, KeepWide, now.SettingUp);
            Set(_seats, ref x, seats, true);
            Root.SetSize(x - Gap + Pad, High);
            _open.Root.touchable = press;

            PanelMesh mesh = Start(_plate);
            Sheet(mesh, Root.width, High);
            _plate.Paint(new PanelBox(-1f, -1f, Root.width + 2f, High + 2f));

            bool locked = !string.IsNullOrEmpty(now.Password);
            int face = press ? _open.Over ? LitOver : PanelInk.Lit : Off;
            float room = wide - 32f;
            Write(_title, now.Title, 16f, 4f, room, 32f, 22, PanelInk.Ink, 0f);
            Write(_line, now.Line, 16f, 34f, room, 26f, 18, PanelInk.Ink, 0f);
            float end = WriteEnd(_password, locked ? now.Password : "", wide - 16f, 7f, 26f, 18, PanelInk.Ink) - 13f;
            // Without room for the password the lock alone says that there is one.
            bool told = end - 14f > 16f + _title.textWidth;
            _password.visible = told;
            if (!told) end = wide - 24f;
            mesh = Start(_open.Plate);
            Key(mesh, wide, ButtonHigh, face);
            if (locked) Lock(mesh, end, 20f, 17f, PanelInk.Ink, face);
            Done(_open.Plate, wide, ButtonHigh);

            if (choose)
            {
                mesh = Start(_arrow.Plate);
                Key(mesh, ArrowWide, ButtonHigh, _arrow.Over ? ButtonOver : Button);
                bool up = _list != null;
                float tip = up ? 26f : 39f, flat = up ? 37f : 28f;
                const float Middle = ArrowWide * .5f;
                mesh.Rounded(up ? new[] { Middle, tip, Middle + 11f, flat, Middle - 11f, flat } : new[] { Middle - 11f, flat, Middle + 11f, flat, Middle, tip }, 1.5f, PanelInk.Text);
                Done(_arrow.Plate, ArrowWide, ButtonHigh);
            }
            if (now.SettingUp)
            {
                mesh = Start(_keep.Plate);
                Key(mesh, KeepWide, ButtonHigh, _keep.Over ? ButtonOver : Button);
                Done(_keep.Plate, KeepWide, ButtonHigh);
                Write(_keepWords, "存为预设", 4f, 0f, KeepWide - 8f, ButtonHigh, 24, PanelInk.Text, 1.4f);
            }

            mesh = Start(_seats.Plate);
            float left = seats * .5f - 28f;
            mesh.RoundRect(new PanelBox(left, 34f, 56f, 26f), 9f, PanelInk.Ink);
            mesh.RoundRect(new PanelBox(left + 2.5f, 36.5f, 51f, 21f), 7f, now.FillSeats ? _seats.Over ? LitOver : PanelInk.Lit : _seats.Over ? ButtonOver : Button);
            mesh.RoundRect(new PanelBox(now.FillSeats ? left + 35f : left + 6f, 39.5f, 15f, 15f), 4f, now.FillSeats ? PanelInk.Ink : PanelInk.Soft);
            Done(_seats.Plate, seats, ButtonHigh);
            Write(_seatWords, now.SettingUp ? "空位补人机" : "补人机", 0f, 4f, seats, 26f, 18, PanelInk.Text, 1.2f);
        }

        // ── the rooms to choose from ──

        private void Toggle()
        {
            if (_list != null) Close();
            else Open();
            Draw();
        }

        private void Open()
        {
            List<QuickRoom> rooms = _rooms();
            if (rooms == null || rooms.Count == 0) return;
            GComponent panel = _home.Panel;
            // Lies over everything else: a click beside the list closes it and does nothing more.
            _list = new GComponent { name = Root.name + "List", opaque = true, touchable = true, sortingOrder = 41 };
            XingShuOverlayInput.Protect(_list);
            _list.SetSize(panel.width, panel.height);
            _list.onClick.Add((EventCallback1)(context => { context.StopPropagation(); Close(); Draw(); }));

            float high = 2f * ListPad + rooms.Count * RowStep - (RowStep - RowHigh);
            var sheet = new GComponent { opaque = true, touchable = true };
            sheet.SetSize(ListWide, high);
            sheet.SetScale(Scale, Scale);
            sheet.SetXY(Mathf.Clamp(Root.x, Edge, Mathf.Max(Edge, panel.width - ListWide * Scale - Edge)), Mathf.Max(Edge, Root.y - high * Scale - Edge));
            sheet.onClick.Add((EventCallback1)(context => context.StopPropagation()));
            var plate = new PanelCanvas(sheet);
            Sheet(Start(plate), ListWide, high);
            plate.Paint(new PanelBox(-1f, -1f, ListWide + 2f, high + 2f));
            for (int i = 0; i < rooms.Count; i++) AddRow(sheet, rooms[i], i);
            _list.AddChild(sheet);
            panel.AddChild(_list);
        }

        private void AddRow(GComponent sheet, QuickRoom room, int at)
        {
            bool chosen = at == _now.Chosen, locked = !string.IsNullOrEmpty(room.Password);
            int ink = chosen ? PanelInk.Ink : PanelInk.Text, soft = chosen ? PanelInk.Ink : PanelInk.Soft;
            const float Wide = ListWide - 2f * ListPad;
            float end = 0f;
            Part row = null;
            Action draw = () =>
            {
                int face = chosen ? row.Over ? LitOver : PanelInk.Lit : row.Over ? ButtonOver : Row;
                PanelMesh mesh = Start(row.Plate);
                if (chosen) Key(mesh, Wide, RowHigh, face);
                else mesh.RoundRect(new PanelBox(0f, 0f, Wide, RowHigh), 11f, face);
                if (locked) Lock(mesh, end - 14f, RowHigh * .5f, 18f, soft, face);
                Done(row.Plate, Wide, RowHigh);
            };
            row = Make(sheet, "Room" + at, () =>
            {
                Close();
                _choose(at);
                Draw();
            }, draw);
            row.Root.SetXY(ListPad, ListPad + at * RowStep);
            row.Root.SetSize(Wide, RowHigh);
            end = WriteEnd(Label(row.Root, AlignType.Left), locked ? room.Password : "公开", Wide - 18f, 0f, RowHigh, 19, soft);
            draw();
            Write(Label(row.Root, AlignType.Left), room.Name, 18f, 0f, end - (locked ? 46f : 34f), RowHigh, 21, ink, 0f);
        }

        private static readonly List<GComponent> PendingDrops = new List<GComponent>();

        private void Close(bool immediate = false)
        {
            if (_list == null) return;
            GComponent list = _list;
            _list = null;
            if (list.isDisposed) return;
            list.visible = false;
            if (immediate)
            {
                list.Dispose();
                return;
            }
            // Closed from within a click on it: it has to outlast the click.
            // Timers.CallLater keys on callback delegate equality, so queue into a list instead of param.
            PendingDrops.Add(list);
            Timers.inst.CallLater(DropPending);
        }

        private static void DropPending(object _)
        {
            for (int i = 0; i < PendingDrops.Count; i++)
            {
                GComponent part = PendingDrops[i];
                if (part != null && !part.isDisposed) part.Dispose();
            }
            PendingDrops.Clear();
        }

        // ── parts ──

        private Part Make(GComponent parent, string name, Action click, Action draw = null)
        {
            var part = new Part { Root = new GComponent { name = name, touchable = true, opaque = true } };
            part.Plate = new PanelCanvas(part.Root);
            part.Root.onClick.Add((EventCallback1)(context =>
            {
                context.StopPropagation();
                click();
            }));
            Action again = draw ?? Draw;
            part.Root.onRollOver.Add((EventCallback0)(() => { part.Over = !Stage.touchScreen; again(); }));
            part.Root.onRollOut.Add((EventCallback0)(() => { part.Over = false; again(); }));
            parent.AddChild(part.Root);
            return part;
        }

        private static void Set(Part part, ref float x, float wide, bool visible)
        {
            part.Root.visible = visible;
            if (!visible) return;
            part.Root.SetXY(x, Pad);
            part.Root.SetSize(wide, ButtonHigh);
            x += wide + Gap;
        }

        private static GTextField Label(GComponent parent, AlignType align)
        {
            GTextField label = ComicChrome.CreateComicLabel("", 18);
            label.align = align;
            label.verticalAlign = VertAlignType.Middle;
            label.singleLine = true;
            parent.AddChild(label);
            return label;
        }

        // Smaller letters for a long name, and an end that shows there is more for one that is longer still.
        private static void Write(GTextField label, string text, float x, float y, float wide, float high, int size, int color, float rim)
        {
            text = text ?? "";
            label.autoSize = AutoSizeType.Both;
            ComicChrome.ApplyLabelStyle(label, size, color, true, rim);
            label.text = text;
            for (int least = size * 3 / 4; size > least && label.width > wide;)
            {
                ComicChrome.ApplyLabelStyle(label, --size, color, true, rim);
            }
            for (int end = text.Length - 1; end > 0 && label.width > wide; end--) label.text = text.Substring(0, end) + "…";
            label.autoSize = AutoSizeType.None;
            label.SetSize(wide, high);
            label.SetXY(x, y);
        }

        // A few letters that end at x. Gives where they begin.
        private static float WriteEnd(GTextField label, string text, float x, float y, float high, int size, int color)
        {
            Write(label, text, 0f, y, 200f, high, size, color, 0f);
            float from = x - label.textWidth;
            label.SetSize(label.textWidth + 4f, high);
            label.SetXY(from, y);
            return from;
        }

        private static PanelMesh Start(PanelCanvas plate)
        {
            plate.Mesh.Clear(PlayerPanelRows.Pixel);
            return plate.Mesh;
        }

        private static void Done(PanelCanvas plate, float wide, float high) => plate.Paint(new PanelBox(-1f, -1f, wide + 2f, high + 2f));

        // The plate with a white rim that everything of the bar lies on.
        private static void Sheet(PanelMesh mesh, float wide, float high)
        {
            var box = new PanelBox(0f, 0f, wide, high);
            mesh.RoundRect(box, 18f, PanelInk.Contour);
            mesh.RoundRect(box.Grow(-1.3f), 16.7f, PanelInk.Edge);
            mesh.RoundRect(box.Grow(-4f), 14f, PanelInk.Plate);
        }

        private static void Key(PanelMesh mesh, float wide, float high, int face)
        {
            var box = new PanelBox(0f, 0f, wide, high);
            mesh.RoundRect(box, 12f, PanelInk.Ink);
            mesh.RoundRect(box.Grow(-3f), 9f, face);
        }

        private static void Lock(PanelMesh mesh, float x, float y, float size, int color, int behind)
        {
            mesh.Disc(x, y - size * .16f, size * .3f, color);
            mesh.Disc(x, y - size * .16f, size * .17f, behind);
            mesh.RoundRect(new PanelBox(x - size * .38f, y - size * .12f, size * .76f, size * .56f), size * .1f, color);
        }
    }
}
