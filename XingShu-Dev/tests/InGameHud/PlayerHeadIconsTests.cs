using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadIcons.cs, Utilities/PlayerHeadLayout.cs,
// Utilities/PlayerHeadShape.cs and Engine/MonsterBadgeModel.cs. The types of the
// game and of the engine are stand-ins at the end of this file. The colour of a
// picture is its own place in the atlas, so a copy tells which part it shows.
internal static class PlayerHeadIconsTests
{
    private static readonly string[] Urls =
    {
        PlayerCombatStatusHud.HpIconUrl, PlayerCombatStatusHud.AtkIconUrl,
        PlayerCombatStatusHud.DefIconUrl, PlayerCombatStatusHud.FallbackMoveIconUrl
    };
    private static readonly RenderTexture Screen = RenderTexture.active = new RenderTexture();
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < .001;

    public static void Main()
    {
        WaitsForTheAtlas();
        CopiesItsOwnPart();
        DoesWithoutACopy();
        Console.WriteLine("PASS: " + _checks + " player head icon checks");
    }

    private static void WaitsForTheAtlas()
    {
        Check(Urls.Length == PlayerHeadLayout.IconCount, "a picture for every icon");
        Check(PlayerHeadIcons.Get(0, out _) == null, "nothing before the atlas");
        UIPackage.Assets[Urls[0]] = new NTexture(new Texture { width = 1, height = 1 }) { width = 1, height = 1 };
        Check(PlayerHeadIcons.Get(0, out _) == null, "nor while it is a white pixel");
        UIPackage.Assets[Urls[0]] = new NTexture(null) { width = 100, height = 100 };
        Check(PlayerHeadIcons.Get(0, out _) == null, "nor without a picture");
        Check(RenderTexture.Made == 0, "and nothing is copied until then");
    }

    private static void CopiesItsOwnPart()
    {
        var atlas = new Texture { width = 400, height = 300 };
        for (int i = 0; i < Urls.Length; i++)
        {
            var part = new Rect(.1f * i, .2f, .25f, .2f + .03f * i);
            UIPackage.Assets[Urls[i]] = new NTexture(atlas) { width = 100, height = 60 + 20 * i, uvRect = part };
            NTexture icon = PlayerHeadIcons.Get(i, out Vector2 share);
            float longest = Math.Max(100, 60 + 20 * i);
            Check(Near(share.x, 100 / longest) && Near(share.y, (60 + 20 * i) / longest), "keeps its proportions");
            var copy = icon.nativeTexture as Texture2D;
            Check(copy != null && copy.Levels, "a copy of its own, with smaller levels");
            Check(copy.width == copy.height && copy.width >= 64, "large enough for every screen");
            foreach (var (u, v) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                Check(Near(copy.At(u, v).x, part.x + u * part.width) && Near(copy.At(u, v).y, part.y + v * part.height),
                    $"exactly its part of the atlas at {u},{v}");
            Check(RenderTexture.Live == 0 && RenderTexture.active == Screen, "nothing left behind");
            int made = RenderTexture.Made;
            Check(PlayerHeadIcons.Get(i, out Vector2 again) == icon && Near(again.x, share.x) && Near(again.y, share.y), "the same from then on");
            Check(RenderTexture.Made == made, "and made only once");
        }
        Check(atlas.width == 400 && !atlas.Gone, "the atlas of the game stays as it is");
        // Both the copies and the atlas may be gone after a match.
        PlayerHeadIcons.Get(1, out _).nativeTexture = null;
        Check(PlayerHeadIcons.Get(1, out _).nativeTexture is Texture2D, "a new copy when the old one is gone");
    }

    private static void DoesWithoutACopy()
    {
        foreach (bool rotated in new[] { false, true })
        {
            PlayerHeadIcons.Get(2, out _).nativeTexture = null;
            int destroyedBefore = UnityEngine.Object.Destroyed;
            var source = new NTexture(new Texture { width = 400, height = 300, Lost = !rotated }) { width = 100, height = 50, rotated = rotated };
            UIPackage.Assets[Urls[2]] = source;
            Check(PlayerHeadIcons.Get(2, out Vector2 share) == source && Near(share.y, .5), "the picture itself, rotated " + rotated);
            Check(RenderTexture.Live == 0 && RenderTexture.active == Screen, "nothing left behind, rotated " + rotated);
            Check(UnityEngine.Object.Destroyed == destroyedBefore + (rotated ? 0 : 1), "failed copy is destroyed without leaking, rotated " + rotated);
            Check(!source.nativeTexture.Gone, "source atlas stays intact, rotated " + rotated);
        }
        PlayerHeadIcons.Get(3, out _).nativeTexture = null;
        int madeBeforeAlpha = RenderTexture.Made;
        var splitAlpha = new NTexture(new Texture { width = 400, height = 300 })
        {
            width = 100, height = 50, alphaTexture = new Texture { width = 400, height = 300 }
        };
        UIPackage.Assets[Urls[3]] = splitAlpha;
        Check(PlayerHeadIcons.Get(3, out Vector2 alphaShare) == splitAlpha && Near(alphaShare.y, .5), "split-alpha atlas is used as-is");
        Check(RenderTexture.Made == madeBeforeAlpha, "split-alpha atlas is never blitted");
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class PlayerCombatStatusHud
    {
        internal const string HpIconUrl = "hp", AtkIconUrl = "atk", DefIconUrl = "def", FallbackMoveIconUrl = "move";
    }
}

namespace FairyGUI
{
    internal static class UIPackage
    {
        internal static readonly Dictionary<string, object> Assets = new Dictionary<string, object>();
        internal static object GetItemAssetByURL(string url) => Assets.TryGetValue(url, out object asset) ? asset : null;
    }

    internal sealed class NTexture
    {
        internal Texture nativeTexture;
        internal Texture alphaTexture;
        internal int width, height;
        internal bool rotated;
        internal Rect uvRect;
        internal NTexture(Texture texture) => nativeTexture = texture;
    }
}

namespace UnityEngine
{
    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator /(Vector2 a, float by) => new Vector2(a.x / by, a.y / by);
    }

    internal struct Rect
    {
        internal float x, y, width, height;
        internal Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        internal Vector2 size => new Vector2(width, height);
        internal Vector2 position => new Vector2(x, y);
    }

    internal static class Mathf { internal static float Max(float a, float b) => Math.Max(a, b); }
    internal enum RenderTextureFormat { ARGB32 }
    internal enum TextureFormat { RGBA32 }
    internal enum HideFlags { HideAndDontSave }
    internal enum TextureWrapMode { Clamp }
    internal enum FilterMode { Trilinear }

    internal class Object
    {
        internal static int Destroyed;
        internal static void Destroy(Object obj)
        {
            if (obj == null) return;
            Destroyed++;
            if (obj is Texture t) t.Gone = true;
        }
    }

    internal class Texture : Object
    {
        internal int width, height;
        internal bool Lost, Gone;
        // Which place of the atlas is seen at a place of this picture.
        internal Func<double, double, Vector2> At;
    }

    internal sealed class RenderTexture : Texture
    {
        internal static RenderTexture active;
        internal static int Live, Made;

        internal static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format)
        {
            Live++;
            Made++;
            return new RenderTexture { width = width, height = height };
        }

        internal static void ReleaseTemporary(RenderTexture unused) => Live--;
    }

    internal static class Graphics
    {
        internal static void Blit(Texture from, RenderTexture to, Vector2 scale, Vector2 offset)
        {
            RenderTexture.active = to;
            if (from.Lost) throw new InvalidOperationException("lost");
            to.At = (u, v) => new Vector2((float)(u * scale.x + offset.x), (float)(v * scale.y + offset.y));
        }
    }

    internal sealed class Texture2D : Texture
    {
        internal string name;
        internal HideFlags hideFlags;
        internal TextureWrapMode wrapMode;
        internal FilterMode filterMode;
        internal float mipMapBias;
        internal bool Levels;
        private readonly bool _levels;

        internal Texture2D(int width, int height, TextureFormat format, bool mipmaps)
        {
            this.width = width;
            this.height = height;
            _levels = mipmaps;
        }

        internal void ReadPixels(Rect area, int x, int y, bool mipmaps)
        {
            if (area.width != width || area.height != height || area.x != 0f || area.y != 0f || x != 0 || y != 0)
                throw new InvalidOperationException("only a part of it");
            At = RenderTexture.active.At;
        }

        internal void Apply(bool mipmaps) => Levels = _levels && mipmaps;
    }
}
