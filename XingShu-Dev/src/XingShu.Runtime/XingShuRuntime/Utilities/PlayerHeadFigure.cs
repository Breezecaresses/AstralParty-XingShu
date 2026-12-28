using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The little pixel figure of a character or a monster, as the game shows it on the
// minimap: 16 by 16 cells in a texture of 200 by 200, or of 160 by 160 for a few of
// the monsters. Only the colours of the cells are kept.
// The plates draw every cell as whole screen pixels, which stays sharp at any
// size, and put their own outline around it.
internal static class PlayerHeadFigure
{
    private const int Cells = PlayerHeadLayout.FigureCells;
    // Where the cells are, in shares of the texture. The artists' files differ by up
    // to three source pixels. With this grid the middle of every cell stays two and
    // a half away from its neighbours in all of them.
    private const float Left = .0995f, Bottom = .0754f, Across = .7976f, Up = .8096f;
    // In the smaller ones a cell has eight source pixels, and they begin at 17 and 14.
    private const int SmallSide = 160;
    private const float SmallLeft = .10625f, SmallBottom = .0875f, SmallAcross = .8f;

    // By the address of the texture. Null while it is loading and when there is none.
    private static readonly Dictionary<string, int[]> Figures = new Dictionary<string, int[]>();

    // One that could not be loaded gets another chance in the next match.
    internal static void Forget() => Figures.Clear();

    // One that was asked for before the game could load it. What is there already stays.
    internal static void Forget(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        if (Figures.TryGetValue(url, out int[] figure) && figure == null) Figures.Remove(url);
    }

    // The colours from the upper left, -1 where nothing is.
    internal static int[] Get(string url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        if (Figures.TryGetValue(url, out int[] figure)) return figure;
        if (!SimpleSingletonProvider<TextureManager>.hasInstance) return null;
        Figures[url] = null;
        // The minimap has usually loaded it before. The game owns the texture.
        SimpleSingletonProvider<TextureManager>.inst.AsyncLoad(url, texture =>
        {
            if (texture == null || texture.disposed || texture.nativeTexture == null) return;
            try
            {
                Figures[url] = Read(texture.nativeTexture);
            }
            catch (Exception)
            {
                // Not readable on this device: the plates do without it.
            }
        }, null).Forget();
        return Figures[url];
    }

    private static int[] Read(Texture texture)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture small = RenderTexture.GetTemporary(Cells, Cells, 0, RenderTextureFormat.ARGB32);
        Texture2D copy = null;
        try
        {
            if (texture.width == SmallSide) Graphics.Blit(texture, small, new Vector2(SmallAcross, SmallAcross), new Vector2(SmallLeft, SmallBottom));
            else Graphics.Blit(texture, small, new Vector2(Across, Up), new Vector2(Left, Bottom));
            RenderTexture.active = small;
            copy = new Texture2D(Cells, Cells, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, Cells, Cells), 0, 0, false);
            Color32[] pixels = copy.GetPixels32();
            var figure = new int[Cells * Cells];
            bool any = false;
            for (int i = 0; i < figure.Length; i++)
            {
                // The rows of a texture start at the bottom.
                Color32 c = pixels[(Cells - 1 - i / Cells) * Cells + i % Cells];
                figure[i] = c.a < 128 ? -1 : c.r << 16 | c.g << 8 | c.b;
                any |= c.a >= 128;
            }
            return any ? figure : null;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(small);
            if (copy != null) UnityEngine.Object.Destroy(copy);
        }
    }
}
