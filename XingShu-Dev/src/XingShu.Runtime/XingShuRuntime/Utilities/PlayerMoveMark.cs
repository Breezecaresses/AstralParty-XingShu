using System;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// How much farther than the die says our own player moves, or how much less far: the native
// footprints and a number, right below the button of the skill and beside the round one that
// rolls the die. That is where one looks before the click. It belongs to the hand panel and
// comes and goes with it. Without a difference there is nothing to see.
internal sealed class PlayerMoveMark
{
    private const string FeetUrl = "ui://xuaw6o8jmmmw3t";
    // Seen from the round button: where the number ends, and the line it stands on with the
    // picture. That leaves the same gap to the round edge as the text above has.
    private const float Right = 5f, Middle = 155f;
    private const float Feet = 38f, Gap = 3f, Rim = 2.6f;
    private const int Digits = 32;

    private readonly PanelGuard _guard = new PanelGuard("move mark");
    private readonly Func<string> _say;
    private GComponent _layer;
    private PanelImage _feet;
    private PanelLabel _number;
    private NTexture _picture;
    private PanelWait _wait;
    private PanelBox _box;
    private float _pixel;
    private int _steps, _less, _drawn;

    internal PlayerMoveMark() => _say = Say;

    // steps: all of it together. less: what slows the player down, already taken off.
    internal void Set(int steps, int less)
    {
        _steps = steps;
        _less = less;
    }

    // In every frame of a match.
    internal void Tick(UIHandCardPanel panel)
    {
        if (!_guard.Ready) return;
        try
        {
            GObject button = panel != null && !panel.isDisposed ? panel.btn_Move : null;
            // A replay has no such button. For a fight the game folds the panel away by its scale.
            if (_steps == 0 || button == null || button.isDisposed || !button.visible || !panel.visible || panel.scaleX <= .01f)
            {
                PanelTip.Leave(this);
                PanelParts.Show(_layer, false);
                return;
            }
            if (PanelParts.Lost(_layer, panel)) Build(panel);
            // The game has let go of the picture, or it is there at last.
            if (_drawn != _steps || _pixel != PlayerPanelRows.Pixel || _wait.Over || _picture != null && _picture.disposed) Draw();
            Vector2 origin = PanelParts.Origin(panel);
            _layer.SetXY(PanelGrid.Snap(origin.x + button.x + Right, _pixel) - origin.x,
                PanelGrid.Snap(origin.y + button.y + Middle, _pixel) - origin.y);
            PanelParts.Show(_layer, true);
            Vector2 at = origin + _layer.xy;
            var spot = new PanelBox(at.x + _box.X, at.y + _box.Y, _box.W, _box.H);
            if (PanelTip.Points(spot) && Free(panel)) PanelTip.Rest(this, spot, _say);
            PanelTip.Tick();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
    }

    private void Build(GComponent panel)
    {
        Drop();
        _layer = PanelParts.Layer(panel, "XINGSHU_MoveMark", 1);
        _feet = new PanelImage(_layer, PanelImage.Kind.Inked);
        _number = new PanelLabel(_layer, PanelLabel.Digits, false, PanelInk.Black);
    }

    // From the right to the left: only the number of digits moves the picture.
    private void Draw()
    {
        _drawn = _steps;
        _pixel = PlayerPanelRows.Pixel;
        _wait.Begin();
        float wide = _number.Write(Signed(_steps), Digits, _steps > 0 ? PanelInk.Up : PanelInk.Down, Rim);
        _number.Place(-wide, PanelLabel.HalfDigit * Digits);
        var feet = new PanelBox(-wide - Gap - Feet, -Feet * .5f, Feet, Feet);
        _picture = _wait.Need(PlayerPanelArt.Icon(FeetUrl));
        _feet.Ink(_picture, PlayerPanelArt.Fit(_picture, feet), Rim);
        _box = new PanelBox(feet.X - Rim, feet.Y - Rim, -feet.X + 2f * Rim, Feet + 2f * Rim);
    }

    private string Say()
    {
        int more = _steps + _less, far = Math.Abs(_steps);
        return PanelTip.Compose("移动速度 " + Signed(_steps), _steps > 0 ? PanelInk.Up : PanelInk.Down,
            more > 0 && _less > 0 ? "增加 " + more + "，减少 " + _less : null,
            "移动时会比骰子点数" + (_steps > 0 ? "多走 " : "少走 ") + far + " 步。");
    }

    private static string Signed(int steps) => steps > 0 ? "+" + steps : steps.ToString();

    // Nothing lies over it: no window, and no card that has been pulled up.
    private static bool Free(UIHandCardPanel panel)
    {
        GObject under = GRoot.inst.touchTarget;
        return under == null || Within(under, panel) && !Within(under, panel.container_Card);
    }

    private static bool Within(GObject part, GComponent whole)
    {
        for (; part != null; part = part.parent)
            if (part == whole) return true;
        return false;
    }

    internal void Drop()
    {
        PanelTip.Leave(this);
        PanelParts.Drop(ref _layer);
        _drawn = 0;
        _picture = null;
    }
}
