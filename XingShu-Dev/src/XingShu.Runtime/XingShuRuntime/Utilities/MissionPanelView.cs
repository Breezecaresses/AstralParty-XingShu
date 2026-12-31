using System.Collections.Generic;
using FairyGUI;
using Tools;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// The list of missions on the screen. Its owner says where it lies.
internal sealed class MissionPanelView
{
    // A pixel head is still loading: when to look again, and after how many looks to ask for it anew.
    private const float HeadAgain = .3f;
    private const int HeadLooks = 10;

    private readonly MissionSheet _sheet = new MissionSheet();
    private readonly MissionPanelLook _look = new MissionPanelLook(StatsRuler.Measure);
    private readonly GComponent _pictures, _heads;
    private readonly GComponent[] _words = new GComponent[4];
    private readonly PanelCanvas _under, _over;
    private readonly Key _back, _next;
    private readonly List<PanelImage> _images = new List<PanelImage>(), _thumbs = new List<PanelImage>();
    private readonly List<PanelCanvas> _faces = new List<PanelCanvas>();
    // Words and digits, without a rim and with one.
    private readonly List<PanelLabel>[] _labels = { new List<PanelLabel>(), new List<PanelLabel>(), new List<PanelLabel>(), new List<PanelLabel>() };
    private readonly int[] _used = new int[4];
    private PanelWait _wait;
    private MissionBoard _board;
    private MissionSize _size;
    private float _width, _high, _pixel, _lookAgain;
    private bool _dirty = true;
    private int _page, _looks;

    // One of the two that turn the pages.
    private sealed class Key
    {
        private readonly GComponent _face;
        private readonly PanelCanvas _plate;
        private readonly PanelButton _button;

        internal Key(GComponent parent, System.Action click)
        {
            _face = PanelParts.Group(parent);
            _plate = new PanelCanvas(_face);
            _button = new PanelButton(parent, _face, () => 0L, null, click);
        }

        // works: whether there is a page to turn to.
        internal void Show(PanelMesh mesh, PanelBox box, float pixel, bool shown, bool works)
        {
            PanelParts.Show(_face, shown);
            if (shown)
            {
                _face.SetXY(box.MiddleX, box.MiddleY);
                _plate.Paint(mesh, new PanelBox(-box.W * .5f, -box.H * .5f, box.W, box.H).Grow(pixel));
            }
            if (shown && works) _button.Show(box);
            else _button.Hide();
        }
    }

    internal readonly GComponent Root;
    internal float Width => _sheet.Bounds.W;
    internal float Height => _sheet.Bounds.H;

    // name: under which it can be found among the parts of the native window.
    internal MissionPanelView(GComponent parent, string name)
    {
        Root = new GComponent { name = name, visible = false };
        // What lies between its lines does not close the menu either.
        XingShuOverlayInput.Protect(Root);
        parent.AddChild(Root);
        _under = new PanelCanvas(Root);
        _pictures = PanelParts.Group(Root);
        _heads = PanelParts.Group(Root);
        _over = new PanelCanvas(Root);
        for (int i = 0; i < _words.Length; i++) _words[i] = PanelParts.Group(Root);
        _back = new Key(Root, () => Turn(-1));
        _next = new Key(Root, () => Turn(1));
    }

    // plate: whether it needs one of its own to lie on. Redraws only what has changed.
    internal void Show(MissionBoard board, MissionSize size, float width, float high, bool plate, bool match)
    {
        float pixel = PlayerPanelRows.Pixel;
        // A board is made anew whenever anything on it changes.
        if (!_dirty && _board == board && _size == size && _width == width && _high == high && _pixel == pixel)
        {
            bool pictures = _wait.Over, heads = _lookAgain > 0f && Time.unscaledTime >= _lookAgain;
            if (pictures) Fill();
            if (heads) Faces();
            if (pictures || heads) PanelParts.Finish(Root);
            return;
        }
        _dirty = false;
        _size = size;
        _width = width;
        _high = high;
        _pixel = pixel;
        _board = board;
        _look.Lay(_sheet, board, size, width, high, _page, pixel, plate, match);
        _page = _sheet.Page;
        Root.SetSize(_sheet.Bounds.W, _sheet.Bounds.H);
        PanelBox area = _sheet.Bounds.Grow(MissionPanelLook.Rim + 2f * pixel);
        _under.Paint(_sheet.Under, area);
        _over.Paint(_sheet.Over, area);
        _looks = 0;
        Fill();
        Faces();
        Write();
        bool pages = _sheet.Pages > 1;
        _back.Show(_sheet.BackKey, _sheet.Back, pixel, pages, _sheet.Page > 0);
        _next.Show(_sheet.NextKey, _sheet.Next, pixel, pages, _sheet.Page + 1 < _sheet.Pages);
        PanelParts.Finish(Root);
    }

    // Back to where the most useful ones are.
    internal void FirstPage()
    {
        _page = 0;
        _dirty = true;
    }

    private void Turn(int by)
    {
        _page = Mathf.Clamp(_sheet.Page + by, 0, _sheet.Pages - 1);
        _dirty = true;
    }

    private void Fill()
    {
        _wait.Begin();
        int images = 0, thumbs = 0;
        foreach (MissionPicture picture in _sheet.Pictures)
        {
            if (picture.Monster != 0) continue;
            NTexture texture = _wait.Need(picture.Thumb ? PlayerPanelArt.Thumb(true) : PlayerPanelArt.Load(picture.Name));
            PanelImage image = picture.Thumb ? Part(_thumbs, thumbs++, PanelImage.Kind.Plain) : Part(_images, images++, PanelImage.Kind.Rounded);
            if (picture.Thumb) image.Show(texture, PlayerPanelArt.Fit(texture, picture.Box));
            else image.Show(texture, picture.Box, picture.Corner, _pixel);
            image.Dim(picture.Faint);
        }
        for (int i = images; i < _images.Count; i++) _images[i].Hide();
        for (int i = thumbs; i < _thumbs.Count; i++) _thumbs[i].Hide();
    }

    private PanelImage Part(List<PanelImage> all, int index, PanelImage.Kind kind)
    {
        if (index == all.Count) all.Add(new PanelImage(_pictures, kind));
        return all[index];
    }

    private void Faces()
    {
        bool missing = false, again = _looks > 0 && _looks % HeadLooks == 0;
        int used = 0;
        foreach (MissionPicture picture in _sheet.Pictures)
        {
            if (picture.Monster == 0) continue;
            string avatar = MissionPanelSource.Avatar(picture.Monster);
            // Whole pixels, or some of the squares would be wider than others.
            float cell = Mathf.Max(1f, Mathf.Floor(picture.Box.W * .94f / BadgePaper.FaceCells / _pixel)) * _pixel, side = cell * BadgePaper.FaceCells;
            if (used == _faces.Count) _faces.Add(new PanelCanvas(_heads));
            PanelCanvas face = _faces[used++];
            face.Paint(BadgeHeads.Get(avatar, cell, _pixel, BadgeHeads.HeadOnly), new PanelBox(-_pixel, -_pixel, side + 2f * _pixel, side + 2f * _pixel));
            face.Graph.SetXY(PanelGrid.Snap(picture.Box.MiddleX - side * .5f, _pixel) - _pixel, PanelGrid.Snap(picture.Box.MiddleY - side * .5f, _pixel) - _pixel);
            face.Graph.grayed = picture.Faint;
            face.Graph.alpha = picture.Faint ? .7f : 1f;
            if (avatar.Length == 0 || PlayerHeadFigure.Get(avatar) != null) continue;
            missing = true;
            if (again) PlayerHeadFigure.Forget(avatar);
        }
        for (int i = used; i < _faces.Count; i++) PanelParts.Show(_faces[i].Graph, false);
        _looks++;
        _lookAgain = missing ? Time.unscaledTime + HeadAgain : 0f;
    }

    private void Write()
    {
        System.Array.Clear(_used, 0, _used.Length);
        foreach (MissionText text in _sheet.Texts)
        {
            int kind = (text.Digits ? 1 : 0) + (text.Rim > 0f ? 2 : 0), index = _used[kind]++;
            List<PanelLabel> labels = _labels[kind];
            if (index == labels.Count)
                labels.Add(new PanelLabel(_words[kind], text.Digits ? PanelLabel.Digits : PanelLabel.Words, false, text.Rim > 0f ? PanelInk.Ink : -1));
            labels[index].Write(text.Words, text.Size, text.Color, text.Rim);
            labels[index].Place(text.X, text.Baseline);
        }
        for (int kind = 0; kind < _labels.Length; kind++)
            for (int i = _used[kind]; i < _labels[kind].Count; i++) _labels[kind][i].Hide();
    }
}
