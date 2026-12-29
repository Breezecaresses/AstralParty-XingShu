using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// One drawing on the side of FairyGUI: sheets that lie over each other.
internal sealed class FightCanvas
{
    // Texts in one font and with one kind of outline.
    private sealed class Letters
    {
        internal readonly bool Digits;
        internal readonly int Rim;
        private readonly GComponent _home;
        private readonly List<PanelLabel> _all = new List<PanelLabel>();
        private int _used;

        internal Letters(GComponent home, bool digits, int rim)
        {
            _home = home;
            Digits = digits;
            Rim = rim;
        }

        internal void Begin() => _used = 0;

        internal void Write(FightText text)
        {
            if (_used == _all.Count) _all.Add(new PanelLabel(_home, Digits ? PanelLabel.Digits : PanelLabel.Words, false, Rim));
            PanelLabel label = _all[_used++];
            label.Write(text.Text, text.Size, text.Color, text.Rim);
            label.Place(text.X, text.Baseline);
        }

        internal void End()
        {
            for (int i = _used; i < _all.Count; i++) _all[i].Hide();
        }
    }

    // Shapes, over them pictures, and over those texts.
    private sealed class Sheet
    {
        private readonly GComponent _home, _pictures, _texts;
        private readonly PanelCanvas _shapes;
        private readonly List<PanelImage> _plain = new List<PanelImage>(), _round = new List<PanelImage>();
        private readonly List<Letters> _letters = new List<Letters>();
        // In place of pictures that are not there.
        private readonly Letters _instead;

        internal Sheet(GComponent parent)
        {
            _home = PanelParts.Group(parent);
            _shapes = new PanelCanvas(_home);
            _pictures = PanelParts.Group(_home);
            _instead = new Letters(_pictures, false, -1);
            _texts = PanelParts.Group(_home);
        }

        internal void Show(FightSheet sheet, float pixel, ref PanelWait wait)
        {
            PanelParts.Show(_home, true);
            _shapes.Paint(sheet.Mesh, sheet.Area);
            Fill(sheet, pixel, ref wait);
            for (int i = 0; i < _letters.Count; i++) _letters[i].Begin();
            for (int i = 0; i < sheet.Texts.Count; i++)
            {
                FightText text = sheet.Texts[i];
                Of(text.Digits, text.RimColor).Write(text);
            }
            for (int i = 0; i < _letters.Count; i++) _letters[i].End();
        }

        internal void Hide() => PanelParts.Show(_home, false);

        // Also on its own, for pictures that arrive later.
        internal void Fill(FightSheet sheet, float pixel, ref PanelWait wait)
        {
            int plain = 0, round = 0;
            _instead.Begin();
            for (int i = 0; i < sheet.Pictures.Count; i++)
            {
                FightPicture picture = sheet.Pictures[i];
                bool tile = picture.Corner > 0f;
                NTexture texture = Load(picture);
                if (wait.Need(texture) == null && picture.Instead.Text != null) _instead.Write(picture.Instead);
                PanelImage image = tile ? Next(_round, round++, PanelImage.Kind.Rounded) : Next(_plain, plain++, PanelImage.Kind.Plain);
                image.Show(texture, tile ? picture.Box : PlayerPanelArt.Fit(texture, picture.Box), picture.Corner, pixel);
                image.Dim(picture.Dim);
            }
            for (int i = plain; i < _plain.Count; i++) _plain[i].Hide();
            for (int i = round; i < _round.Count; i++) _round[i].Hide();
            _instead.End();
        }

        internal void FinishPictures() => PanelParts.Finish(_pictures);

        private PanelImage Next(List<PanelImage> all, int index, PanelImage.Kind kind)
        {
            if (index == all.Count) all.Add(new PanelImage(_pictures, kind));
            return all[index];
        }

        private Letters Of(bool digits, int rim)
        {
            for (int i = 0; i < _letters.Count; i++)
                if (_letters[i].Digits == digits && _letters[i].Rim == rim) return _letters[i];
            var letters = new Letters(_texts, digits, rim);
            _letters.Add(letters);
            return letters;
        }

        private static NTexture Load(FightPicture picture)
        {
            switch (picture.Art)
            {
                case FightArt.Card: return PlayerPanelArt.Load(picture.Names);
                case FightArt.Named: return PlayerPanelArt.Load(picture.Name);
                case FightArt.Sword: return PlayerPanelArt.Icon("ui://xuaw6o8jmmmw3v");
                case FightArt.Shield: return PlayerPanelArt.Icon("ui://xuaw6o8jmmmw3u");
                default: return PlayerPanelArt.Icon("ui://xuaw6o8jbfwlq2s");
            }
        }
    }

    internal readonly GComponent Home;
    // It keeps the shapes: FairyGUI asks for them again when it needs them.
    internal readonly FightInk Ink = new FightInk((text, digits, size) => digits ? BadgeRuler.Digits(text, size) : BadgeRuler.Words(text, size));
    private readonly List<Sheet> _sheets = new List<Sheet>();
    private PanelWait _wait;
    private float _pixel = 1f;

    internal FightCanvas(GComponent parent)
    {
        Home = new GComponent { touchable = false, opaque = false, fairyBatching = true, visible = false };
        parent.AddChild(Home);
    }

    // Some of its pictures were not there yet, and it is time to look again.
    internal bool Waits => _wait.Over;

    internal FightInk Begin(float scale, float pixel)
    {
        _pixel = pixel;
        Ink.Begin(scale, pixel);
        return Ink;
    }

    internal void End()
    {
        _wait.Begin();
        for (int i = 0; i < Ink.Count; i++)
        {
            if (i == _sheets.Count) _sheets.Add(new Sheet(Home));
            _sheets[i].Show(Ink.Sheets[i], _pixel, ref _wait);
        }
        for (int i = Ink.Count; i < _sheets.Count; i++) _sheets[i].Hide();
        // It has to be there before its shapes are built, or those are left for the next frame.
        PanelParts.Show(Home, true);
        PanelParts.Finish(Home);
        Home.InvalidateBatchingState();
    }

    internal void Fill()
    {
        _wait.Begin();
        for (int i = 0; i < Ink.Count && i < _sheets.Count; i++)
        {
            _sheets[i].Fill(Ink.Sheets[i], _pixel, ref _wait);
            _sheets[i].FinishPictures();
        }
        Home.InvalidateBatchingState();
    }
}

// The display in a fight. Each part is drawn anew only when something about it has changed, one of them in a frame. All the
// rest of the time they are only moved.
internal sealed class FightHudView
{
    internal const string RootName = "XINGSHU_FightHud";

    internal sealed class Part
    {
        // For how long its size has to stay the same before it is drawn in that size.
        private const float Rests = .12f;

        private readonly FightCanvas _canvas;
        private FightPiece _drawn;
        private PanelBox _bounds;
        private float _pixel, _wanted, _restsAt, _stretch = 1f;
        private bool _known, _asked;

        internal Part(GComponent root) => _canvas = new FightCanvas(root);

        internal bool Visible => _canvas.Home.visible;
        // On the screen, in units.
        internal PanelBox Box => new PanelBox(_canvas.Home.x + _bounds.X * _stretch, _canvas.Home.y + _bounds.Y * _stretch, _bounds.W * _stretch, _bounds.H * _stretch);
        // How far it is from where it has been moved to, because there is no room for it there.
        internal Vector2 Kept { get; private set; }

        internal void Begin() => _asked = false;

        internal void End()
        {
            if (!_asked) PanelParts.Show(_canvas.Home, false);
        }

        // What it was drawn from belongs to another fight.
        internal void Forget()
        {
            _known = false;
            _drawn = default;
            PanelParts.Show(_canvas.Home, false);
        }

        internal void Show(in FightPiece piece, in FightRoom room, float pixel)
        {
            _asked = true;
            float now = Time.unscaledTime;
            if (_wanted != piece.Scale)
            {
                _wanted = piece.Scale;
                _restsAt = now + Rests;
            }
            bool same = _known && pixel == _pixel && piece.Same(_drawn);
            // While its size changes, what is there is stretched. Drawing it anew in every frame would be too dear.
            if (!same || _drawn.Scale != piece.Scale && now >= _restsAt)
            {
                if (PlayerPanelRows.MayDraw()) Draw(piece, pixel);
                // Something else in the same place: rather nothing for a moment than the wrong thing.
                else if (!same && (!_known || !Visible || piece.Look != _drawn.Look))
                {
                    PanelParts.Show(_canvas.Home, false);
                    return;
                }
            }
            else if (_canvas.Waits) _canvas.Fill();
            GComponent home = _canvas.Home;
            _stretch = _drawn.Scale > 0f ? piece.Scale / _drawn.Scale : 1f;
            float x = piece.X, y = piece.Y;
            FightHudLayout.Keep(room, new PanelBox(_bounds.X * _stretch, _bounds.Y * _stretch, _bounds.W * _stretch, _bounds.H * _stretch), ref x, ref y);
            Kept = new Vector2(x - piece.X, y - piece.Y + piece.Held);
            home.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(y, pixel));
            if (home.scaleX != _stretch) home.SetScale(_stretch, _stretch);
            PanelParts.Show(home, _bounds.W > 0f);
        }

        private void Draw(in FightPiece piece, float pixel)
        {
            FightHudLayout.Draw(_canvas.Begin(piece.Scale, pixel), piece);
            _bounds = _canvas.Ink.Bounds;
            _drawn = piece;
            _pixel = pixel;
            _known = true;
            _canvas.End();
        }

        // What there is to read under the pointer.
        internal bool Find(Vector2 at, out int index, out PanelBox box)
        {
            GComponent home = _canvas.Home;
            List<FightZone> zones = _canvas.Ink.Zones;
            float x = (at.x - home.x) / _stretch, y = (at.y - home.y) / _stretch;
            // Later ones lie over earlier ones.
            for (index = zones.Count - 1; index >= 0; index--)
            {
                PanelBox area = zones[index].Box;
                if (x < area.X || x > area.Right || y < area.Y || y > area.Bottom) continue;
                box = new PanelBox(home.x + area.X * _stretch, home.y + area.Y * _stretch, area.W * _stretch, area.H * _stretch);
                return true;
            }
            box = default;
            return false;
        }

        // What it stands for, which may be something else by now.
        internal object What(int index, out int number)
        {
            List<FightZone> zones = _canvas.Ink.Zones;
            bool there = index >= 0 && index < zones.Count;
            number = there ? zones[index].Index : 0;
            return there ? zones[index].What : null;
        }
    }

    internal readonly GComponent Root;
    internal readonly Part[] Parts = new Part[(int)FightPart.Count];
    // Takes as much room as the window. FairyGUI would otherwise believe that native parts beside ours, as they are right
    // now, can be drawn before or after them alike.
    private readonly GGraph _ground = new GGraph { touchable = false };

    internal FightHudView(GComponent parent, int index)
    {
        Root = new GComponent { name = RootName, touchable = false, opaque = false, fairyBatching = true, alpha = 0f };
        Root.AddChild(_ground);
        for (int i = 0; i < Parts.Length; i++) Parts[i] = new Part(Root);
        parent.AddChildAt(Root, Math.Min(index, parent.numChildren));
    }

    internal void Show(List<FightPiece> pieces, in FightRoom room, float pixel)
    {
        if (_ground.width != room.Wide || _ground.height != room.High)
        {
            _ground.SetSize(room.Wide, room.High);
            Root.SetSize(room.Wide, room.High);
        }
        for (int i = 0; i < Parts.Length; i++) Parts[i].Begin();
        // The board comes before whatever belongs to it.
        Vector2 off = default;
        for (int i = 0; i < pieces.Count; i++)
        {
            FightPiece piece = pieces[i];
            Part part = Parts[(int)piece.Part];
            if (piece.Along)
            {
                piece.X += off.x;
                piece.Y += off.y;
            }
            part.Show(piece, room, pixel);
            if (piece.Part == FightPart.Board && part.Visible) off = new Vector2(part.Kept.x, part.Kept.y - piece.Held);
        }
        for (int i = 0; i < Parts.Length; i++) Parts[i].End();
    }

    internal void Forget()
    {
        for (int i = 0; i < Parts.Length; i++) Parts[i].Forget();
    }

    internal void Dispose()
    {
        if (!Root.isDisposed) Root.Dispose();
    }
}
