using System;
using System.Collections.Generic;
using System.Linq;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadFigure.cs, Utilities/PlayerHeadLayout.cs,
// Utilities/PlayerHeadShape.cs and Engine/MonsterBadgeModel.cs. The types of the
// game and of the engine are stand-ins at the end of this file; the pictures are
// made up here.
internal static class PlayerHeadFigureTests
{
    private const int Side = 200, Cells = PlayerHeadLayout.FigureCells;
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        WaitsForTheGame();
        FindsEveryCell();
        LoadsOnce();
        DoesWithoutIt();
        TriesAgainInTheNextMatch();
        Console.WriteLine("PASS: " + _checks + " player head figure checks");
    }

    private static int[] Somebody(int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, Cells * Cells).Select(_ => random.Next(3) == 0 ? -1 : random.Next(1 << 24)).ToArray();
    }

    // Draws the cells the way the pictures of the game are: about ten pixels each,
    // 20 from the left and 23 from the top, and a file may be off by two. Rows of a
    // texture start at the bottom.
    private static NTexture Picture(int[] cells, float left = 20f, float top = 23f)
    {
        var pixels = new Color32[Side * Side];
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                int column = (int)Math.Floor((x + .5f - left) / 9.97f), row = (int)Math.Floor((y + .5f - top) / 10.12f);
                if (column < 0 || column >= Cells || row < 0 || row >= Cells) continue;
                int color = cells[row * Cells + column];
                if (color >= 0) pixels[(Side - 1 - y) * Side + x] = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
            }
        }
        return new NTexture { nativeTexture = new Texture { width = Side, height = Side, Pixels = pixels } };
    }

    // Those of a few monsters are smaller: eight pixels for a cell, 17 from the left
    // and 18 from the top.
    private static NTexture Small(int[] cells)
    {
        const int side = 160;
        var pixels = new Color32[side * side];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % side - 17, y = side - 1 - i / side - 18;
            if (x < 0 || y < 0 || x >= 8 * Cells || y >= 8 * Cells) continue;
            int color = cells[y / 8 * Cells + x / 8];
            if (color >= 0) pixels[i] = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
        }
        return new NTexture { nativeTexture = new Texture { width = side, height = side, Pixels = pixels } };
    }

    private static int[] Get(string url, NTexture texture)
    {
        TextureManager.Ready[url] = texture;
        return PlayerHeadFigure.Get(url);
    }

    private static void Tidy(string name)
    {
        Check(RenderTexture.Live == 0 && RenderTexture.active == TextureManager.Screen, "nothing left behind " + name);
        Check(Texture2D.Made == UnityEngine.Object.Gone, "own copy removed " + name);
    }

    private static void WaitsForTheGame()
    {
        Check(PlayerHeadFigure.Get(null) == null && PlayerHeadFigure.Get("") == null, "nobody without an address");
        Check(PlayerHeadFigure.Get("early") == null && TextureManager.Loads == 0, "not before the game has started");
        SimpleSingletonProvider<TextureManager>.hasInstance = true;
        var cells = Somebody(1);
        Check(Get("early", Picture(cells)).SequenceEqual(cells), "but afterwards");
    }

    private static void FindsEveryCell()
    {
        var monster = Somebody(160);
        Check(Get("small", Small(monster)).SequenceEqual(monster), "and in a smaller picture");
        Tidy("of a small one");
        foreach (float left in new[] { 17.6f, 20f, 22.2f })
        {
            foreach (float top in new[] { 20.7f, 23f, 25.3f })
            {
                var cells = Somebody((int)(left * 100 + top));
                var found = Get($"at {left},{top}", Picture(cells, left, top));
                Check(found != null && found.Length == Cells * Cells, "as many cells as the plate expects");
                Check(found.SequenceEqual(cells), $"the right way up, in its own colours, at {left},{top}");
                Tidy("after reading");
            }
        }
    }

    private static void LoadsOnce()
    {
        int loads = TextureManager.Loads;
        var cells = Somebody(7);
        Check(PlayerHeadFigure.Get("late") == null && PlayerHeadFigure.Get("late") == null, "nobody while it is loading");
        Check(TextureManager.Loads == loads + 1, "asked for once");
        TextureManager.Waiting["late"](Picture(cells));
        var first = PlayerHeadFigure.Get("late");
        Check(first.SequenceEqual(cells) && PlayerHeadFigure.Get("late") == first, "the same array from then on");
        Check(TextureManager.Loads == loads + 1, "and nothing is read again");
    }

    private static void DoesWithoutIt()
    {
        var lost = Picture(Somebody(8));
        lost.nativeTexture.Lost = true;
        var gone = Picture(Somebody(9));
        gone.disposed = true;
        foreach (var (name, texture) in new[]
        {
            ("nothing in it", Picture(Enumerable.Repeat(-1, Cells * Cells).ToArray())), ("lost", lost), ("gone", gone),
            ("no texture", new NTexture()), ("nothing at all", null)
        })
        {
            Check(Get(name, texture) == null, "no figure: " + name);
            Tidy(name);
            int loads = TextureManager.Loads;
            Check(PlayerHeadFigure.Get(name) == null && TextureManager.Loads == loads, "no endless retries: " + name);
        }
    }

    private static void TriesAgainInTheNextMatch()
    {
        var cells = Somebody(10);
        Check(Get("offline", null) == null, "could not be loaded");
        Check(Get("offline", Picture(cells)) == null, "nor later in the same match");
        PlayerHeadFigure.Forget();
        Check(PlayerHeadFigure.Get("offline").SequenceEqual(cells), "but in the next one");
    }
}

namespace Cysharp.Threading.Tasks
{
    internal struct UniTask
    {
        internal void Forget() { }
    }
}

namespace Tools
{
    internal class SimpleSingletonProvider<T> where T : class, new()
    {
        internal static bool hasInstance;
        internal static readonly T inst = new T();
    }
}

namespace UI
{
    internal sealed class TextureManager
    {
        internal static readonly Dictionary<string, NTexture> Ready = new Dictionary<string, NTexture>();
        internal static readonly Dictionary<string, Action<NTexture>> Waiting = new Dictionary<string, Action<NTexture>>();
        internal static readonly RenderTexture Screen = RenderTexture.active = new RenderTexture();
        internal static int Loads;

        internal Cysharp.Threading.Tasks.UniTask AsyncLoad(string url, Action<NTexture> onSucceeded, Action onFailed)
        {
            Loads++;
            if (Ready.TryGetValue(url, out NTexture texture)) onSucceeded(texture);
            else Waiting[url] = onSucceeded;
            return default;
        }
    }
}

namespace FairyGUI
{
    internal sealed class NTexture
    {
        internal Texture nativeTexture;
        internal bool disposed;
    }
}

namespace UnityEngine
{
    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    internal struct Rect { internal Rect(float x, float y, float width, float height) { } }
    internal enum RenderTextureFormat { ARGB32 }
    internal enum TextureFormat { RGBA32 }

    internal struct Color32
    {
        internal byte r, g, b, a;
        internal Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    internal class Object
    {
        internal static int Gone;
        internal static void Destroy(Object unused) => Gone++;
    }

    internal class Texture : Object
    {
        internal int width, height;
        internal Color32[] Pixels;
        internal bool Lost;
    }

    internal sealed class RenderTexture : Texture
    {
        internal static RenderTexture active;
        internal static int Live;

        internal static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format)
        {
            Live++;
            return new RenderTexture { width = width, height = height, Pixels = new Color32[width * height] };
        }

        internal static void ReleaseTemporary(RenderTexture unused) => Live--;
    }

    internal static class Graphics
    {
        // Mixes the four nearest pixels, like the game's textures are sampled.
        internal static void Blit(Texture from, RenderTexture to, Vector2 scale, Vector2 offset)
        {
            if (from.Lost) throw new InvalidOperationException("lost");
            for (int i = 0; i < to.Pixels.Length; i++)
            {
                double x = ((i % to.width + .5) / to.width * scale.x + offset.x) * from.width - .5;
                double y = ((i / to.width + .5) / to.height * scale.y + offset.y) * from.height - .5;
                int left = (int)Math.Floor(x), low = (int)Math.Floor(y);
                byte Mix(Func<Color32, byte> part)
                {
                    double sum = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 at = from.Pixels[(low + k / 2) * from.width + left + k % 2];
                        sum += part(at) * (k % 2 == 0 ? 1 - x + left : x - left) * (k < 2 ? 1 - y + low : y - low);
                    }
                    return (byte)Math.Round(sum);
                }
                to.Pixels[i] = new Color32(Mix(c => c.r), Mix(c => c.g), Mix(c => c.b), Mix(c => c.a));
            }
            RenderTexture.active = to;
        }
    }

    internal sealed class Texture2D : Texture
    {
        internal static int Made;
        internal Texture2D(int width, int height, TextureFormat format, bool mipmaps) => Made++;
        internal void ReadPixels(Rect area, int x, int y, bool mipmaps) => Pixels = RenderTexture.active.Pixels;
        internal Color32[] GetPixels32() => Pixels;
    }
}
