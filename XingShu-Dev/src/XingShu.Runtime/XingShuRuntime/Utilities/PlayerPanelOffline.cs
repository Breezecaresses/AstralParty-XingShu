using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// A player who is offline: the portrait is gray and has a strip of tape across it, which
// moves with the head. The native mark lies where the chips of the player above go.
internal sealed class PanelOfflineMark
{
    // A picture of the portrait, and how it was before.
    private struct Faded
    {
        internal GObject Part;
        internal Color Color;
        internal bool Grayed;
    }

    // The word is written larger than it is seen, which keeps slanted letters smooth.
    private const float Sharp = 2f;

    private readonly PanelCover _native = new PanelCover();
    private readonly List<Faded> _faded = new List<Faded>();
    private UICom_PlayerInfo _info;
    private GObject _mark;
    private GComponent _layer, _word;
    private PanelCanvas _tape;
    private PanelLabel _label;
    private float _pixel;

    // In every frame.
    internal void Tick(PanelRow row)
    {
        if (_info != row.Info)
        {
            Restore();
            _info = row.Info;
            _mark = _info.GetChild("n87");
        }
        _native.Hide(_mark);
        GComponent head = _info.com_Head;
        if (!PanelParts.Alive(head)) return;
        if (_info.isOnline == null || _info.isOnline.selectedIndex != 1)
        {
            Recover();
            PanelParts.Show(_layer, false);
            return;
        }
        if (_faded.Count == 0) Fade(head);
        if (PanelParts.Lost(_layer, head)) Build(head);
        if (_pixel != PlayerPanelRows.Pixel && PlayerPanelRows.MayDraw()) Draw();
        PanelParts.Show(_layer, true);
    }

    // The game turns the whole head gray for a player who is out, so this is only about
    // what is in it.
    private void Fade(GComponent head)
    {
        for (int i = 0; i < head.numChildren; i++)
        {
            GObject part = head.GetChildAt(i);
            if (part == _layer || !(part is IColorGear paint)) continue;
            _faded.Add(new Faded { Part = part, Color = paint.color, Grayed = part.grayed });
            part.grayed = true;
            paint.color = new Color(PanelOffline.Light, PanelOffline.Light, PanelOffline.Light);
        }
    }

    private void Recover()
    {
        foreach (Faded one in _faded)
        {
            if (!PanelParts.Alive(one.Part)) continue;
            one.Part.grayed = one.Grayed;
            ((IColorGear)one.Part).color = one.Color;
        }
        _faded.Clear();
    }

    private void Build(GComponent head)
    {
        PanelParts.Drop(ref _layer);
        _layer = PanelParts.Layer(head, "XINGSHU_PanelOffline", 1);
        _layer.SetXY(PanelOffline.MiddleX - head.x, PanelOffline.MiddleY - head.y);
        _layer.rotation = PanelOffline.Turn;
        _tape = new PanelCanvas(_layer);
        _word = PanelParts.Group(_layer);
        _word.SetScale(1f / Sharp, 1f / Sharp);
        _label = new PanelLabel(_word, PanelLabel.Words);
        _pixel = 0f;
    }

    private void Draw()
    {
        _pixel = PlayerPanelRows.Pixel;
        int size = (int)(PanelOffline.FontSize * Sharp);
        float word = _label.Write("掉线", size, PanelInk.Text);
        _label.Place(-word * .5f, size * PanelLabel.HalfWord);
        PanelBox tape = PanelOffline.Tape(word / Sharp);
        _tape.Mesh.Clear(_pixel);
        PanelDraw.Tape(_tape.Mesh, tape.W, tape.H, PanelInk.Mark);
        _tape.Paint(tape.Grow(PanelOffline.Tear + 2f * PanelOffline.Rim + _pixel));
    }

    internal void Restore()
    {
        _native.Restore();
        Recover();
        PanelParts.Drop(ref _layer);
        _info = null;
        _mark = null;
    }
}
