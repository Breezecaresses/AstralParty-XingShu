using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// One picture of an open hand. It can stand for several cards that are the same.
internal struct PanelCard
{
    // Kind: as the game counts them, 1 attack and 2 defense. Only those two cost anything.
    internal int Id, Kind, Cost, Count, Purify;
    internal bool Temporary;
    internal string Name;
    // The names it can have, from the best one down.
    internal List<string> Pictures;

    internal bool HasCost => (Kind == 1 || Kind == 2) && Cost >= 0;
}

// The hand of one player, as far as it is shown.
internal sealed class PanelHolding
{
    internal readonly List<PanelCard> Cards = new List<PanelCard>();
    // How many cards there are, or -1 while nobody knows, and how many of them nobody
    // has seen.
    internal int Number = -1, Unseen;
    // Late: the cards may have changed since. Alarm: the text below says that they have, or
    // that something keeps them from being shown.
    internal bool There, Open, Late, Alarm;
    // Below the question mark, in place of an empty hand, and behind the pictures.
    internal string UnseenWord = "", Nothing = "", Status = "";
    // Grows with every change.
    internal int Version;
}

// The hand of every player: a card back with the number of cards on it, and the
// pictures of the cards beside it as long as it is open.
internal sealed class PlayerPanelHands
{
    internal const string BackName = "XINGSHU_PanelHand", TrayName = "XINGSHU_PanelTray";

    private sealed class Back : PanelPiece
    {
        private readonly PlayerPanelHands _all;
        private readonly PanelHolding _hand;
        private GComponent _face, _middle, _anchor;
        private PanelCanvas _around;
        private PanelImage _picture;
        private PanelLabel _digits;
        private PanelButton _button;
        private int _number;
        private bool _there, _open;

        internal Back(PlayerPanelHands all, PanelHolding hand) : base(BackName, PanelParts.HandOrder)
        {
            _all = all;
            _hand = hand;
        }

        protected override bool Empty => !_there;

        protected override bool Read(PanelRow row)
        {
            if (_there == _hand.There && _open == _hand.Open && _number == _hand.Number) return false;
            _there = _hand.There;
            _open = _hand.Open;
            _number = _hand.Number;
            return true;
        }

        protected override void Build(PanelRow row)
        {
            // The face grows around its origin, so that is the middle of the card.
            _face = PanelParts.Group(Layer);
            _middle = PanelParts.Group(_face);
            // Takes no clicks. The tip has to know where it belongs, and an open hand is not to be covered by it.
            _anchor = PanelParts.Group(Layer, true);
            _around = new PanelCanvas(_middle);
            _picture = new PanelImage(_middle, PanelImage.Kind.Rounded);
            _digits = new PanelLabel(_middle, PanelLabel.Digits, false, PanelInk.Black);
            _button = new PanelButton(Layer, _face, row, () => _all._sayHand(row), () => _all._click(row));
        }

        protected override PanelBox Draw(PanelRow row)
        {
            float pixel = _all._pixel, size = _all._size;
            PanelBox card = PanelHand.Card(size, pixel);
            PanelBox space = new PanelBox(card.X, card.Y, PanelHand.End(size) - card.X, card.H)
                .Grow((PanelHand.LitRim + PanelHand.LitLine) * size);
            _face.SetXY(card.MiddleX, card.MiddleY);
            _middle.SetXY(-card.MiddleX, -card.MiddleY);
            _around.Mesh.Clear(pixel);
            PanelDraw.Hand(_around.Mesh, card, size, _open);
            _around.Paint(space.Grow(pixel));
            _picture.Show(PlayerPanelArt.HandBack(), card, PanelHand.Corner * size, pixel, size);
            int digits = PanelGrid.Font(PanelHand.NumberSize * size);
            float width = _digits.Write(_number >= 0 ? _number.ToString() : "", digits, PanelInk.Text, PanelHand.NumberRim * size);
            _digits.Place(card.MiddleX - width * .5f, card.MiddleY + digits * PanelLabel.HalfDigit);
            if (Empty) _button.Hide();
            else _button.Show(PanelHand.Reach(_all._scale, _all._phone));
            float tray = PanelTray.Line(0, _all._trayScale, _all._large).Bottom + PanelPlace.Tray.Y;
            _anchor.SetXY(space.X, space.Y);
            _anchor.SetSize(space.W, Math.Max(space.Bottom, tray) - space.Y);
            return space;
        }

        // Keeps the tip open until the next touch. A finger has nothing to point with.
        internal void Tell(PanelRow row)
        {
            if (Shown) PanelTip.Pin(_anchor, () => _all._sayHand(row));
        }
    }

    private sealed class Tray : PanelPiece
    {
        private const float OpenSeconds = .14f, Slide = 14f, Follow = 18f, Tapped = 6f;
        private const int NoFinger = int.MinValue;

        private readonly PlayerPanelHands _all;
        private readonly PanelHolding _hand;
        private readonly List<PanelImage> _images = new List<PanelImage>();
        private readonly List<PanelLabel> _words = new List<PanelLabel>(), _digits = new List<PanelLabel>();
        private readonly List<GComponent> _spots = new List<GComponent>();
        // To the left and to the right.
        private readonly PanelCanvas[] _more = new PanelCanvas[2];
        // The window shows a part of what moves when there is more than fits.
        private GComponent _window, _moving, _pictures, _names, _numbers, _area;
        // What takes the pointer, for either line, and what of it moves.
        private readonly GComponent[] _lines = new GComponent[2], _spotted = new GComponent[2];
        private PanelCanvas _tiles, _badges, _pill;
        private PanelLabel _status;
        private PanelBox[] _boxes = new PanelBox[8];
        private PanelTray _at;
        private PanelRoom _limit;
        private Vector2 _last;
        private float _shift, _openedAt, _dragged;
        private int _version = -1, _finger = NoFinger, _wordsUsed, _digitsUsed;
        private long _hovered;
        private bool _opened, _over, _wasEmpty;

        internal Tray(PlayerPanelHands all, PanelHolding hand) : base(TrayName, PanelParts.TrayOrder)
        {
            _all = all;
            _hand = hand;
        }

        // It opens beside the card back, wherever somebody has put that.
        protected override Vector2 Home => new Vector2(PanelPlace.Hand.X, PanelPlace.Hand.Y);

        protected override bool Empty => !_hand.There || !_hand.Open || PlayerPanelRows.Ribbons.Value > 0f;

        private bool Blank => _hand.Cards.Count == 0 && _hand.Unseen == 0;

        // An unlocked place without a hand shows one empty line.
        private int Count => Empty ? PanelTray.InOneLine : Math.Max(1, _hand.Cards.Count + (_hand.Unseen > 0 ? 1 : 0));

        protected override bool Read(PanelRow row)
        {
            // The room beside the card back changes as well, with the list of tasks.
            if (_version == _hand.Version && _wasEmpty == Empty && (Empty || _limit.Same(Limit(row)))) return false;
            _version = _hand.Version;
            // An unlocked place is drawn empty as well, and has to get its cards back.
            _wasEmpty = Empty;
            return true;
        }

        private PanelRoom Limit(PanelRow row) => new PanelRoom { Single = Limit(row, 0), Upper = Limit(row, 1), Lower = Limit(row, 2) };

        private float Limit(PanelRow row, int line)
        {
            float scale = _all._trayScale;
            return Math.Min(PanelTray.Start(_all._size) + PanelTray.Reach(scale, _all._large), Room(row, PanelTray.Line(line, scale, _all._large), !_all._large));
        }

        private static float Room(PanelRow row, PanelBox line, bool bar)
        {
            float x = PanelPlace.Hand.X + PanelPlace.Tray.X, y = PanelPlace.Hand.Y + PanelPlace.Tray.Y;
            return PlayerPanelRows.Room(row, line.Y + y, line.Bottom + y, float.MaxValue, bar) - x;
        }

        protected override void Build(PanelRow row)
        {
            _images.Clear();
            _words.Clear();
            _digits.Clear();
            _spots.Clear();
            _window = PanelParts.Group(Layer);
            _moving = PanelParts.Group(_window);
            _tiles = new PanelCanvas(_moving);
            _pictures = PanelParts.Group(_moving);
            _names = PanelParts.Group(_moving);
            _badges = new PanelCanvas(_moving);
            _numbers = PanelParts.Group(_moving);
            for (int side = 0; side < _more.Length; side++) _more[side] = new PanelCanvas(Layer);
            _pill = new PanelCanvas(Layer);
            _status = new PanelLabel(Layer, PanelLabel.Words);
            _area = PanelParts.Group(Layer, true);
            _area.onRollOver.Add((EventCallback0)(() => _over = true));
            _area.onRollOut.Add((EventCallback0)(() => _over = false));
            // Nobody says so when the pointer or a finger leaves something that is gone.
            _area.onRemovedFromStage.Add((EventCallback0)LetGo);
            for (int line = 0; line < _lines.Length; line++)
            {
                var felt = new GComponent { name = "XINGSHU_PanelCards" };
                XingShuOverlayInput.Protect(felt);
                _spotted[line] = PanelParts.Group(felt, true);
                _area.AddChild(felt);
                Listen(row, _lines[line] = felt);
            }
            _opened = false;
            LetGo();
        }

        private void Listen(PanelRow row, GComponent line)
        {
            HandRosterState state = _all._state;
            line.onTouchBegin.Add((EventCallback1)(context =>
            {
                InputEvent input = context.inputEvent;
                if (input == null || input.button != 0) return;
                _finger = input.touchId;
                _last = GRoot.inst.GlobalToLocal(input.position);
                _dragged = 0f;
                context.CaptureTouch();
            }));
            line.onTouchMove.Add((EventCallback1)(context =>
            {
                InputEvent input = context.inputEvent;
                if (input == null || input.touchId != _finger) return;
                Vector2 at = GRoot.inst.GlobalToLocal(input.position);
                float by = _last.x - at.x;
                _last = at;
                _dragged += Math.Abs(by);
                state.Scroll(row.Id, by, _at.MostScroll);
            }));
            line.onTouchEnd.Add((EventCallback1)(context =>
            {
                if (_finger == NoFinger || context.inputEvent == null || context.inputEvent.touchId != _finger) return;
                _finger = NoFinger;
                // It never stays between two columns.
                float at = state.Offset(row.Id, _at.MostScroll);
                state.Scroll(row.Id, PanelGrid.Snap(at, _at.Step) - at, _at.MostScroll);
            }));
            line.AddEventListener("onMouseWheel", (EventCallback1)(context =>
            {
                if (context.inputEvent != null)
                    state.Scroll(row.Id, Math.Sign(context.inputEvent.mouseWheelDelta) * _at.Step, _at.MostScroll);
            }));
        }

        protected override PanelBox Draw(PanelRow row)
        {
            float pixel = _all._pixel, scale = _all._trayScale, from = PanelTray.Start(_all._size);
            int count = Count, known = Empty ? 0 : _hand.Cards.Count;
            _limit = Limit(row);
            PanelParts.Show(_area, !Empty);
            _at = _all._large ? PanelTray.BuildLarge(count, scale, from, _limit, pixel) : PanelTray.Build(count, scale, from, _limit, pixel);
            _all._state.Measure(row.Id, _at.Step);
            float q = _at.Size / PanelTray.Tile, rim = PanelGrid.Thick(PanelTray.Rim * q, pixel);
            if (_boxes.Length < count) _boxes = new PanelBox[count + 4];
            for (int i = 0; i < count; i++) _boxes[i] = _at.At(i, 0f);
            var all = new PanelBox(_at.X, _at.Y, _at.Columns * _at.Step - _at.Gutter, _at.Height);
            _tiles.Mesh.Clear(pixel);
            PanelDraw.Tiles(_tiles.Mesh, _boxes, count, PanelTray.Corner * q, rim, PanelInk.Face);
            _tiles.Paint(all.Grow(rim + pixel));

            _wordsUsed = _digitsUsed = 0;
            _badges.Mesh.Clear(pixel);
            while (_images.Count < known) _images.Add(new PanelImage(_pictures, PanelImage.Kind.Rounded));
            for (int i = 0; i < _images.Count; i++)
            {
                if (i < known) Card(_hand.Cards[i], _boxes[i], _images[i], q, pixel);
                else _images[i].Hide();
            }
            if (!Empty && _hand.Unseen > 0) Unseen(_boxes[known], q);
            else if (!Empty && Blank) Nothing(_boxes[0], q);
            _badges.Paint(all.Grow(PanelTray.Rim * q + pixel));
            for (int i = _wordsUsed; i < _words.Count; i++) _words[i].Hide();
            for (int i = _digitsUsed; i < _digits.Count; i++) _digits[i].Hide();

            Cover(row, Empty ? 0 : count, rim, pixel);
            More(q, rim, pixel);
            Status(row, rim, pixel);
            return _at.Bounds;
        }

        private void Card(PanelCard card, PanelBox box, PanelImage image, float q, float pixel)
        {
            NTexture picture = card.Pictures.Count > 0 ? Wait.Need(PlayerPanelArt.Load(card.Pictures)) : null;
            image.Show(picture, box, PanelTray.Corner * q, pixel, .5f);
            image.Shade(_hand.Late ? .6f : 1f);
            // Without its picture there is nothing else to tell a card by.
            if (_all._names || picture == null) Name(card.Name, box, PanelInk.Text, q);
            if (card.HasCost)
            {
                PanelDraw.Cost(_badges.Mesh, box, q, card.Kind == 1 ? PanelInk.Attack : PanelInk.Defense);
                PanelLabel cost = Number(card.Cost, box, q, out float baseline);
                cost.Place(box.X + PanelTray.BadgeMiddle * q - cost.Width * .5f, baseline);
            }
            if (card.Count > 1) Many(card.Count, box, q);
        }

        // One picture for all the cards that nobody has seen.
        private void Unseen(PanelBox box, float q)
        {
            int size = PanelGrid.Font(PanelTray.MarkSize * q);
            PanelLabel mark = Word();
            mark.Write("?", size, PanelInk.Soft);
            mark.Place(box.MiddleX - mark.Width * .5f, box.Y + PanelTray.MarkMiddle * q + size * PanelLabel.HalfWord);
            Name(_hand.UnseenWord, box, PanelInk.Notice, q);
            if (_hand.Unseen > 1) Many(_hand.Unseen, box, q);
        }

        // Why there are no pictures, in two short lines.
        private void Nothing(PanelBox box, float q)
        {
            string[] lines = _hand.Nothing.Split('\n');
            int size = PanelGrid.Font(PanelTray.BlankSize * q);
            float baseline = box.MiddleY - (lines.Length - 1) * .5f * PanelTray.BlankStep * q + size * PanelLabel.HalfWord;
            foreach (string line in lines)
            {
                PanelLabel label = Word();
                label.Write(line, size, _hand.Alarm ? PanelInk.Notice : PanelInk.Soft);
                label.Place(box.MiddleX - label.Width * .5f, baseline);
                baseline += PanelTray.BlankStep * q;
            }
        }

        private void Many(int count, PanelBox box, float q)
        {
            PanelLabel label = Number(count, box, q, out float baseline);
            label.Place(PanelDraw.Many(_badges.Mesh, box, q, label.Width, PanelInk.Many), baseline);
        }

        private PanelLabel Number(int value, PanelBox box, float q, out float baseline)
        {
            if (_digitsUsed == _digits.Count) _digits.Add(new PanelLabel(_numbers, PanelLabel.SharpDigits));
            PanelLabel label = _digits[_digitsUsed++];
            int size = PanelGrid.Font(PanelTray.BadgeSize * q);
            label.Write(value.ToString(), size, PanelInk.Text);
            baseline = box.Y + PanelTray.BadgeMiddle * q + size * PanelLabel.HalfDigit;
            return label;
        }

        private PanelLabel Word()
        {
            if (_wordsUsed == _words.Count) _words.Add(new PanelLabel(_names, PanelLabel.Words, false, PanelInk.Ink));
            return _words[_wordsUsed++];
        }

        // As large as the width of the picture allows. A name that is too long even for the
        // smallest letters loses its end.
        private void Name(string name, PanelBox box, int ink, float q)
        {
            if (string.IsNullOrEmpty(name)) return;
            float room = box.W - 2f * PanelTray.NameSide * q, letters = 0f;
            foreach (char letter in name) letters += letter < 0x2E80 ? .6f : 1f;
            int least = PanelGrid.Font(PanelTray.LeastName * q);
            int size = Math.Max(least, Math.Min(PanelGrid.Font(PanelTray.NameSize * q), (int)(room / letters)));
            PanelLabel label = Word();
            string shown = name;
            while (label.Write(shown, size, ink, PanelTray.NameRim * q) > room)
            {
                if (size > least) size--;
                else if (name.Length > 1)
                {
                    name = name.Substring(0, name.Length - 1);
                    shown = name + "…";
                }
                else break;
            }
            label.Place(box.MiddleX - label.Width * .5f, box.Bottom - PanelTray.NameRise * q);
        }

        // Lies over the pictures: tells what a card does, and scrolls when there are more.
        private void Cover(PanelRow row, int count, float rim, float pixel)
        {
            // From one picture to the next the pointer never leaves them. But beside the shorter
            // line it is on the map again.
            float half = _at.Gutter * .5f;
            PanelBox window = _at.Bounds.Grow(half);
            _area.SetXY(window.X, window.Y);
            _area.SetSize(window.W, window.H);
            for (int line = 0; line < _lines.Length; line++)
            {
                int pictures = line == 0 ? Math.Min(count, _at.First) : count - _at.First;
                PanelParts.Show(_lines[line], pictures > 0);
                if (pictures <= 0) continue;
                _lines[line].SetXY(0f, line * _at.Step);
                _lines[line].SetSize(Math.Min(pictures, _at.Shown) * _at.Step, _at.Step);
            }
            while (_spots.Count < count) AddSpot(row);
            for (int i = 0; i < _spots.Count; i++)
            {
                PanelParts.Show(_spots[i], i < count);
                if (i >= count) continue;
                GComponent line = _spotted[i < _at.First ? 0 : 1];
                if (_spots[i].parent != line) line.AddChild(_spots[i]);
                PanelBox box = _boxes[i].Grow(half);
                _spots[i].SetXY(box.X - window.X, 0f);
                _spots[i].SetSize(box.W, box.H);
            }
            // A clipped part cannot be drawn together with the rest.
            Rect? seen = null, felt = null;
            if (_at.MostScroll > 0f)
            {
                float side = Math.Min(rim, _at.Gutter), over = rim + pixel;
                seen = new Rect(_at.X - side, _at.Y - over, _at.Width + 2f * side, _at.Height + 2f * over);
                felt = new Rect(0f, 0f, window.W, window.H);
            }
            ((Container)_window.displayObject).clipRect = seen;
            ((Container)_area.displayObject).clipRect = felt;
        }

        private void AddSpot(PanelRow row)
        {
            int index = _spots.Count;
            var spot = new GComponent { name = "XINGSHU_PanelCard", opaque = true };
            PanelTip.Attach(spot, () => _finger != NoFinger && _dragged > Tapped ? null
                : index < _hand.Cards.Count ? _all._sayCard(row, _hand.Cards[index]) : _all._sayRest(row));
            _spotted[0].AddChild(spot);
            _spots.Add(spot);
        }

        private void More(float q, float rim, float pixel)
        {
            for (int side = 0; side < _more.Length; side++)
            {
                float x = side == 0 ? _at.X - rim * .5f : _at.X + _at.Width + rim * .5f, y = _at.Bounds.MiddleY;
                float reach = 8f * PanelTray.MoreSize * q;
                _more[side].Mesh.Clear(pixel);
                if (_at.MostScroll > 0f)
                    PanelDraw.Head(_more[side].Mesh, x, y, PanelTray.MoreSize * q, side == 0 ? -1f : 1f, PanelInk.Edge);
                _more[side].Paint(new PanelBox(x - reach, y - reach, 2f * reach, 2f * reach));
            }
        }

        // Behind the last line of pictures if there is room, otherwise over the end of it. What
        // does not fit there either can still be read in the text about a card.
        private void Status(PanelRow row, float rim, float pixel)
        {
            PanelBox pill = default;
            bool shown = !Empty && _hand.Status.Length > 0;
            if (shown)
            {
                float width = _status.Write(_hand.Status, PanelTags.FontSize, _hand.Alarm ? PanelInk.Notice : PanelInk.Soft);
                PanelBox last = _at.Last;
                pill = PanelTray.Beside(last.Grow(rim), width + 2f * PanelTags.Pad, PanelTags.Height, pixel);
                if (pill.Right + PanelTags.Rim > Room(row, pill, !_all._large))
                {
                    pill = PanelTray.Over(last, pill, PanelTags.Rim, pixel);
                    shown = pill.X - PanelTags.Rim >= _at.X;
                }
            }
            _pill.Mesh.Clear(pixel);
            if (shown) PanelDraw.Pill(_pill.Mesh, pill, PanelInk.Face);
            _pill.Paint(pill.Grow(PanelTags.Rim + pixel));
            if (shown) _status.Place(pill.X + PanelTags.Pad, pill.Y + PanelTags.Baseline);
            else _status.Hide();
        }

        // In every frame: what changes without being drawn again.
        internal void Move(PanelRow row)
        {
            float now = Time.unscaledTime, pixel = _all._pixel;
            bool drawn = row.Shown && Layer != null && !Layer.isDisposed && Layer.visible, open = drawn && !Empty;
            if (!open || !PanelParts.OnScreen(_area)) LetGo();
            Hover(_over && PlayerPanelRows.Clickable ? row.Id : 0L, now);
            if (!drawn)
            {
                _opened = false;
                return;
            }
            float target = open && _at.MostScroll > 0f ? _all._state.Offset(row.Id, _at.MostScroll) : 0f;
            if (open && !_opened)
            {
                _openedAt = now;
                _shift = target;
            }
            _opened = open;
            float left = open ? 1f - Mathf.Clamp01((now - _openedAt) / OpenSeconds) : 0f, alpha = 1f - left * left;
            if (_window.alpha != alpha) _window.alpha = alpha;
            _window.SetXY(-PanelGrid.Snap(Slide * left * left, pixel), 0f);
            if (_finger != NoFinger || Math.Abs(target - _shift) < .5f * pixel) _shift = target;
            else _shift += (target - _shift) * (1f - Mathf.Exp(-Follow * Time.unscaledDeltaTime));
            float x = -PanelGrid.Snap(_shift, pixel);
            _moving.SetXY(x, 0f);
            foreach (GComponent line in _spotted) line.SetXY(x, 0f);
            PanelParts.Show(_more[0].Graph, _at.MostScroll > 0f && _shift > pixel);
            PanelParts.Show(_more[1].Graph, _at.MostScroll > 0f && _shift < _at.MostScroll - pixel);
        }

        private void LetGo()
        {
            _over = false;
            _finger = NoFinger;
        }

        // An open hand that is about to close waits for whoever reads it.
        private void Hover(long id, float now)
        {
            if (_hovered != 0L && _hovered != id) _all._state.SetHovered(_hovered, false, now);
            if (id != 0L) _all._state.SetHovered(id, true, now);
            _hovered = id;
        }

        internal override void Clear()
        {
            Hover(0L, Time.unscaledTime);
            base.Clear();
            _opened = false;
            LetGo();
        }
    }

    // The native arrow at a player who has been chosen lies where the card back is, so it
    // goes to the other side of it.
    private sealed class Arrow
    {
        private UIBattleInfo_Button_PlayerInfo _card;
        private GObject _part;
        private int _index;

        internal void Beside(PanelRow row)
        {
            if (_card == row.Card) return;
            Restore();
            _card = row.Card;
            GObject part = _card.GetChild("n63");
            if (part == null || _card.t0 == null) return;
            _part = part;
            _index = _card.GetChildIndex(part);
            _card.t0.SetAutoPlay(false, 0, 0f);
            _card.t0.Stop();
            part.sortingOrder = PanelParts.ArrowOrder;
            part.SetXY(PanelNative.ArrowFrom, PanelNative.ArrowY);
            part.TweenMoveX(PanelNative.ArrowTo, PanelNative.ArrowSeconds).SetEase(EaseType.QuadIn)
                .SetRepeat(-1, true).SetIgnoreEngineTimeScale(true);
        }

        internal void Restore()
        {
            UIBattleInfo_Button_PlayerInfo card = _card;
            GObject part = _part;
            _card = null;
            _part = null;
            if (part == null || part.isDisposed || card.isDisposed) return;
            GTween.Kill(part, TweenPropType.X, false);
            if (!PanelParts.Alive(part) || !PanelParts.Alive(card)) return;
            part.SetXY(PanelNative.ArrowX, PanelNative.ArrowY);
            part.sortingOrder = 0;
            card.SetChildIndex(part, _index);
            card.t0.SetAutoPlay(true, -1, 0f);
        }
    }

    private readonly PanelHolding[] _hands;
    private readonly HandRosterState _state;
    private readonly Func<PanelRow, string> _sayHand, _sayRest;
    private readonly Func<PanelRow, PanelCard, string> _sayCard;
    private readonly Action<PanelRow> _click;
    private readonly Back[] _backs = new Back[4];
    private readonly Tray[] _trays = new Tray[4];
    private readonly Arrow[] _arrows = { new Arrow(), new Arrow(), new Arrow(), new Arrow() };
    private float _scale, _size, _trayScale, _pixel;
    private bool _phone, _names, _large, _used;

    // hands: one for every row. state: which ones are open, and how far they are scrolled.
    // The rest says what a hand, a card and the cards nobody has seen are, for whoever
    // points at them.
    internal PlayerPanelHands(PanelHolding[] hands, HandRosterState state, Action<PanelRow> click,
        Func<PanelRow, string> sayHand, Func<PanelRow, PanelCard, string> sayCard, Func<PanelRow, string> sayRest)
    {
        _hands = hands;
        _state = state;
        _click = click;
        _sayHand = sayHand;
        _sayCard = sayCard;
        _sayRest = sayRest;
        for (int i = 0; i < _backs.Length; i++)
        {
            _backs[i] = new Back(this, hands[i]);
            _trays[i] = new Tray(this, hands[i]);
        }
    }

    // names: on the pictures. large: one line of larger pictures. fresh: the hands may have
    // changed.
    internal void Tick(bool names, bool large, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float pixel = PlayerPanelRows.Pixel, scale = PanelPlace.Hand.Scale, trayScale = PanelPlace.Tray.Scale;
        bool phone = XingShuMobileUIHelper.IsMobile;
        bool backs = _pixel != pixel || _scale != scale || _phone != phone;
        bool trays = backs || _trayScale != trayScale || _names != names || _large != large;
        _pixel = pixel;
        _scale = scale;
        _trayScale = trayScale;
        _phone = phone;
        _names = names;
        _large = large;
        _size = PanelHand.Size(scale, phone);
        bool any = false;
        for (int i = 0; i < _backs.Length; i++)
        {
            PanelRow row = PlayerPanelRows.All[i];
            _backs[i].Tick(row, PanelPlace.Hand, fresh, backs);
            _trays[i].Tick(row, PanelPlace.Tray, fresh, trays);
            _trays[i].Move(row);
            if (!row.Shown) continue;
            any |= _hands[i].There;
            if (_hands[i].There) _arrows[i].Beside(row);
            else _arrows[i].Restore();
        }
        if (any) PlayerPanelRows.Hand.Leave(Math.Max(1f, PanelTray.Start(_size) + PanelPlace.Hand.X + PanelPlace.Tray.X));
    }

    internal void Tell(PanelRow row) => _backs[row.Index].Tell(row);

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Back back in _backs) back.Clear();
        foreach (Tray tray in _trays) tray.Clear();
        foreach (Arrow arrow in _arrows) arrow.Restore();
        PlayerPanelRows.Hand.Drop();
    }
}
