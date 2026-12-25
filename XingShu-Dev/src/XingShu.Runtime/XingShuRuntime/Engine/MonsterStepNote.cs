using FairyGUI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// On a tile that a monster is about to reach: the how manieth step that is.
internal sealed class MonsterStepNote
{
    // In the world.
    internal Vector3 Tile;

    private GComponent _group;
    private PanelCanvas _paper;
    private PanelLabel _number, _word;
    private int _step;
    private BadgeNoteKind _kind;
    private float _scale, _pixel;
    private bool _drawn;

    internal void Tell(int step, BadgeNoteKind kind)
    {
        float scale = XingShuMobileUIHelper.IsMobile ? 1.2f : 1f, pixel = PlayerPanelRows.Pixel;
        if (step == _step && kind == _kind && scale == _scale && pixel == _pixel) return;
        _step = step;
        _kind = kind;
        _scale = scale;
        _pixel = pixel;
        _drawn = false;
    }

    // Whether there was something to draw.
    internal bool Draw()
    {
        GRoot root = GRoot.inst;
        if (root == null || root.isDisposed) return false;
        if (_drawn && !PanelParts.Lost(_group, root)) return false;
        _drawn = true;
        if (PanelParts.Lost(_group, root)) Build(root);
        int size = PanelGrid.Font(BadgeNote.NumberSize * _scale), small = PanelGrid.Font(BadgeNote.WordSize * _scale);
        int ink = _kind == BadgeNoteKind.Pursuit ? PanelInk.Text : PanelInk.Ink;
        float number = _number.Write(_step.ToString(), size, ink), word = _word.Write(BadgeNote.Word(_kind), small, ink);
        BadgeNote at = BadgeNote.Place(number, word, _scale);
        _number.Place(at.NumberX, at.NumberBaseline);
        _word.Place(at.WordX, at.WordBaseline);
        _paper.Mesh.Clear(_pixel);
        BadgeDraw.Note(_paper.Mesh, at.Width, _kind, _scale);
        float wide = at.Width + (BadgeNote.Slant + 2f * BadgeNote.Line) * _scale + 2f, tall = (BadgeNote.Tall + 2f * BadgeNote.Line) * _scale + 2f;
        _paper.Paint(new PanelBox(-wide * .5f, -tall * .5f, wide, tall));
        PanelParts.Finish(_group);
        return true;
    }

    private void Build(GRoot root)
    {
        PanelParts.Drop(ref _group);
        _group = new GComponent { name = "XINGSHU_MonsterStepNote", touchable = false, opaque = false, visible = false };
        // All panels of the game have an order of their own. Without one it stays below them.
        root.AddChild(_group);
        _paper = new PanelCanvas(_group);
        _number = new PanelLabel(_group, PanelLabel.Digits);
        _word = new PanelLabel(_group, PanelLabel.Words);
    }

    // On the screen, at the tile. Without a camera it is hidden.
    internal void Place(Camera camera)
    {
        if (!PanelParts.Alive(_group)) return;
        GRoot root = GRoot.inst;
        Vector3 at = camera == null ? default : camera.WorldToScreenPoint(Tile);
        bool seen = at.z > .1f && root != null && !root.isDisposed;
        if (seen)
        {
            Vector2 local = root.GlobalToLocal(new Vector2(at.x, Screen.height - at.y));
            _group.SetXY(PanelGrid.Snap(local.x, _pixel), PanelGrid.Snap(local.y, _pixel));
        }
        PanelParts.Show(_group, seen);
    }

    internal void Dispose() => PanelParts.Drop(ref _group);
}
