using System;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI.Ball;

/// <summary>A drawing of the ball as a picture. One cell is always a whole number of pixels, or it would not be even.</summary>
internal sealed class BallSheet
{
    private BallCells _cells;
    private Texture2D _picture;
    private RenderTexture _large;
    private Color32[] _pixels;
    private bool _changed;

    internal int Wide => _cells.Wide;

    internal void Paint(BallLook look, BallFigure figure, BallPose pose)
    {
        if (_cells == null || _cells.Side != look.Side || _cells.Margin != look.Margin) _cells = look.Sheet();
        look.Paint(_cells, figure, pose);
        Take();
    }

    internal void PaintPuff(int step)
    {
        _cells ??= new BallCells(BallLook.Parts, 3);
        BallPuff.Paint(_cells, step);
        Take();
    }

    private void Take()
    {
        int wide = _cells.Wide;
        if (_picture == null || _picture.width != wide)
        {
            if (_picture != null) UnityEngine.Object.Destroy(_picture);
            _picture = new Texture2D(wide, wide, TextureFormat.RGBA32, false)
            {
                name = "XINGSHU_Ball",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _pixels = new Color32[wide * wide];
        }
        Copy(_cells.Ink, _pixels, wide, wide);
        _picture.SetPixels32(_pixels);
        _picture.Apply(false, false);
        _changed = true;
    }

    internal static void Copy(int[] ink, Color32[] pixels, int wide, int high)
    {
        for (int row = 0, at = 0; row < high; row++)
        {
            // The rows of a texture start at the bottom.
            int to = (high - 1 - row) * wide;
            for (int column = 0; column < wide; column++, at++, to++)
            {
                int color = ink[at];
                pixels[to] = color < 0 ? default : new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
            }
        }
    }

    /// <summary>
    /// Puts the picture into the image. part is how many pixels of the screen each of the 21 parts of the ball has. Answers
    /// how large a cell is on the screen.
    /// </summary>
    internal float Fit(RawImage image, float part)
    {
        float cell = part * BallLook.Parts / _cells.Side;
        int whole = Mathf.Max(1, Mathf.RoundToInt(cell));
        if (Mathf.Abs(whole - cell) <= cell * .05f)
        {
            if (image.texture != _picture) image.texture = _picture;
            Drop();
            return whole;
        }
        // Cells that are finer than those of the others do not always come out even.
        Soft(image, part);
        return cell;
    }

    /// <summary>For any size: a larger picture is made smaller, so that all cells look the same.</summary>
    internal void Soft(RawImage image, float part)
    {
        float cell = part * BallLook.Parts / _cells.Side;
        int side = _cells.Wide * Mathf.Max(1, Mathf.CeilToInt(cell));
        if (_large == null || _large.width != side || !_large.IsCreated())
        {
            Drop();
            _large = new RenderTexture(side, side, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            _large.Create();
            _changed = true;
        }
        if (_changed)
        {
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(_picture, _large);
            RenderTexture.active = before;
            _changed = false;
        }
        if (image.texture != _large) image.texture = _large;
    }

    internal void MarkDirty()
    {
        _changed = true;
    }

    internal void Drop()
    {
        if (_large == null) return;
        _large.Release();
        UnityEngine.Object.Destroy(_large);
        _large = null;
        _changed = true;
    }

    internal void Destroy()
    {
        Drop();
        if (_picture != null) UnityEngine.Object.Destroy(_picture);
        _picture = null;
        _cells = null;
    }
}
