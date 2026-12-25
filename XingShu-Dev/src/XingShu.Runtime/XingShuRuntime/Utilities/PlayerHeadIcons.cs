using System;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The shared icons are 100 to 150 pixels wide and their atlas has no mipmaps.
// Drawn seven times smaller they lose their outlines and crawl whenever the
// camera moves, so the head plates use small copies that have mipmaps. The atlas
// itself stays untouched.
internal static class PlayerHeadIcons
{
    private const int Size = 128;
    // In the order of HeadIcon. All four are in the same atlas. The avatar bar
    // shows the icon of the move buff instead, a framed picture that turns into a
    // plain square at this size.
    private static readonly string[] Urls =
    {
        PlayerCombatStatusHud.HpIconUrl, PlayerCombatStatusHud.AtkIconUrl,
        PlayerCombatStatusHud.DefIconUrl, PlayerCombatStatusHud.FallbackMoveIconUrl
    };
    private static readonly NTexture[] Pictures = new NTexture[PlayerHeadLayout.IconCount];
    private static readonly Vector2[] Shares = new Vector2[PlayerHeadLayout.IconCount];

    // The picture and how much of a square box it fills. Null until the atlas has loaded.
    internal static NTexture Get(int icon, out Vector2 share)
    {
        share = Shares[icon];
        if (Pictures[icon] != null && Pictures[icon].nativeTexture != null) return Pictures[icon];
        var source = UIPackage.GetItemAssetByURL(Urls[icon]) as NTexture;
        // FairyGUI hands out a single white pixel while an atlas is still loading.
        if (source == null || source.nativeTexture == null || source.nativeTexture.width < 32) return null;
        Shares[icon] = share = new Vector2(source.width, source.height) / Mathf.Max(source.width, source.height);
        try
        {
            // None of them is stored sideways so far. If that changes, use it as it is.
            Pictures[icon] = source.rotated || source.alphaTexture != null ? source : new NTexture(Copy(source));
        }
        catch (Exception)
        {
            // Rough at this size, but still the right picture.
            Pictures[icon] = source;
        }
        return Pictures[icon];
    }

    private static Texture2D Copy(NTexture source)
    {
        var copy = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
        {
            name = "XINGSHU_HeadIcon", hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, mipMapBias = -.5f
        };
        RenderTexture previous = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
        try
        {
            Graphics.Blit(source.nativeTexture, target, source.uvRect.size, source.uvRect.position);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0f, 0f, Size, Size), 0, 0, false);
            // The engine makes the smaller levels. Loops over pixels are far too slow
            // in the code of a mod.
            copy.Apply(true);
            return copy;
        }
        catch (Exception)
        {
            UnityEngine.Object.Destroy(copy);
            throw;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
