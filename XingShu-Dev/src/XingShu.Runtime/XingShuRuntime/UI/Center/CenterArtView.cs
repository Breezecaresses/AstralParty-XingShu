using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The large pictures of the game, by their addresses. The game reads each when it is asked for. A picture is kept for a
/// while after it was last looked at, so that going back and forth does not read it again, and is given back then.
/// </summary>
internal static class CenterArt
{
    // In seconds. One that has not come at all after a while counts as lost.
    private const float Keep = 15f, AskAgain = 4f, Patience = 12f;

    private sealed class Picture
    {
        internal NTexture Texture;
        internal float Seen, Asked;
        internal bool Coming, Lost, Owned;
    }

    private static readonly Dictionary<string, Picture> Pictures = new Dictionary<string, Picture>();
    private static readonly List<string> Old = new List<string>();

    /// <summary>The picture, or null as long as it is not there. Ask again later.</summary>
    internal static NTexture Get(string address)
    {
        if (string.IsNullOrEmpty(address)) return null;
        // Those of older editions are kept by whoever reads them.
        if (PortraitEditionArt.Mine(address)) return PortraitEditionArt.Look(address);
        if (!Pictures.TryGetValue(address, out Picture picture)) Pictures[address] = picture = new Picture();
        float now = picture.Seen = Time.unscaledTime;
        if (picture.Texture != null)
        {
            if (!Gone(picture.Texture)) return picture.Texture;
            // The game gives back all of its pictures between two scenes, whoever holds them.
            picture.Texture = null;
        }
        if (picture.Coming)
        {
            if (now - picture.Asked < Patience) return null;
            picture.Lost = true;
        }
        else if (picture.Lost && now - picture.Asked < AskAgain)
        {
            return null;
        }
        Ask(address, picture);
        return picture.Texture;
    }

    /// <summary>It was asked for and did not come. It is asked for again as long as somebody looks at it.</summary>
    internal static bool Lost(string address) => !string.IsNullOrEmpty(address)
        && (PortraitEditionArt.Mine(address) ? PortraitEditionArt.Lost(address) : Pictures.TryGetValue(address, out Picture picture) && picture.Lost);

    /// <summary>Gives back what nobody has looked at for a while.</summary>
    internal static void Tidy()
    {
        if (Pictures.Count == 0) return;
        foreach (KeyValuePair<string, Picture> one in Pictures)
            if (!one.Value.Coming && Time.unscaledTime - one.Value.Seen > Keep) Old.Add(one.Key);
        foreach (string address in Old)
        {
            Picture pic = Pictures[address];
            Pictures.Remove(address);
            Release(pic);
        }
        Old.Clear();
    }

    internal static void ForgetCustomCardCache()
    {
        if (Pictures.Count == 0) return;
        foreach (KeyValuePair<string, Picture> one in Pictures)
        {
            string k = one.Key;
            if (k.StartsWith("cardfile:", StringComparison.Ordinal)
                || k.StartsWith("cardthumb:", StringComparison.Ordinal)
                || k.StartsWith("UT_HandCard_", StringComparison.OrdinalIgnoreCase)
                || k.StartsWith("UT_Event_", StringComparison.OrdinalIgnoreCase))
            {
                Old.Add(k);
            }
        }
        foreach (string address in Old)
        {
            Picture pic = Pictures[address];
            Pictures.Remove(address);
            Release(pic);
        }
        Old.Clear();
    }

    private static void Release(Picture picture)
    {
        NTexture texture = picture?.Texture;
        if (texture == null || Gone(texture)) return;
        if (picture.Owned)
        {
            try
            {
                Texture native = texture.nativeTexture;
                texture.Dispose();
                if (native != null) UnityEngine.Object.Destroy(native);
            }
            catch
            {
            }
        }
        else
        {
            texture.ReleaseRef();
        }
    }

    private static bool Gone(NTexture texture) => texture.disposed || texture.nativeTexture == null;

    private static void Ask(string address, Picture picture)
    {
        picture.Coming = true;
        picture.Asked = Time.unscaledTime;
        try
        {
            if (address.StartsWith("vanilla:", StringComparison.Ordinal))
            {
                string real = address.Substring("vanilla:".Length);
                SimpleSingletonProvider<TextureManager>.inst.AsyncLoad(real, texture => Take(picture, texture), () =>
                {
                    picture.Coming = false;
                    picture.Lost = true;
                }).Forget();
                return;
            }
            bool isFile = address.StartsWith("cardfile:", StringComparison.Ordinal);
            bool isThumb = !isFile && address.StartsWith("cardthumb:", StringComparison.Ordinal);
            if (isFile || isThumb)
            {
                string rest = address.Substring(isFile ? "cardfile:".Length : "cardthumb:".Length);
                int colon = rest.IndexOf(':');
                int crop = 0;
                string rel = rest;
                if (colon > 0 && int.TryParse(rest.Substring(0, colon), out int parsed))
                {
                    crop = parsed;
                    rel = rest.Substring(colon + 1);
                }
                NTexture local = CardArtChoiceRuntime.LoadPreviewTexture(rel, crop, isThumb);
                picture.Coming = false;
                if (local == null || Gone(local))
                {
                    picture.Lost = true;
                    return;
                }
                picture.Owned = true;
                picture.Lost = false;
                picture.Texture = local;
                return;
            }
            // The game shows a picture that the player has put in its place.
            NTexture own = ModImgTextureLoader.TryResolve(address);
            if (own != null && !Gone(own))
            {
                Take(picture, own);
                return;
            }
            SimpleSingletonProvider<TextureManager>.inst.AsyncLoad(address, texture => Take(picture, texture), () =>
            {
                picture.Coming = false;
                picture.Lost = true;
            }).Forget();
        }
        catch (Exception)
        {
            picture.Coming = false;
            picture.Lost = true;
        }
    }

    private static void Take(Picture picture, NTexture texture)
    {
        picture.Coming = false;
        if (picture.Texture != null) return;
        // Somebody else can have given it back at the very moment it came. It is asked for again soon.
        picture.Lost = texture == null || Gone(texture);
        if (picture.Lost) return;
        texture.AddRef();
        picture.Texture = texture;
    }
}

/// <summary>One of these pictures in the window, as large as fits. What is in the node is seen instead until it is there.</summary>
internal sealed class CenterArtView : MonoBehaviour
{
    // Shorter than this, the words would only flicker.
    private const float Quiet = .3f;

    private RawImage _image;
    private GameObject _instead;
    private CenterNode _node;
    private string _address;
    private float _since;

    /// <summary>What the node holds goes in here.</summary>
    internal RectTransform Begin()
    {
        _image = XingShuUIFactory.CreateUIObject("art", gameObject).AddComponent<RawImage>();
        _image.raycastTarget = false;
        _image.enabled = false;
        RectTransform at = _image.rectTransform;
        at.anchorMin = at.anchorMax = at.pivot = new Vector2(0f, 1f);
        _instead = XingShuUIFactory.CreateUIObject("instead", gameObject);
        _instead.SetActive(false);
        return (RectTransform)_instead.transform;
    }

    internal void Show(CenterNode node)
    {
        _node = node;
        if (_address != node.Text)
        {
            _address = node.Text;
            _since = Time.unscaledTime;
        }
        Tick();
    }

    // The next one to be seen here begins anew, even if it is the same.
    private void OnDisable() => _address = null;

    internal void Tick()
    {
        if (_node == null || _address == null) return;
        NTexture texture = CenterArt.Get(_address);
        bool there = texture != null, instead = !there && Time.unscaledTime - _since > Quiet;
        if (_instead.activeSelf != instead) _instead.SetActive(instead);
        if (_image.enabled != there) _image.enabled = there;
        if (!there)
        {
            // Not one that the game may give back meanwhile.
            _image.texture = null;
            return;
        }
        if (_image.texture != texture.nativeTexture) _image.texture = texture.nativeTexture;
        _image.uvRect = texture.uvRect;
        Color tint = CenterPaint.Of(0xFFFFFF, _node.Alpha);
        if (_image.color != tint) _image.color = tint;
        float fit = Mathf.Min(_node.W / Mathf.Max(1, texture.width), _node.H / Mathf.Max(1, texture.height));
        var size = new Vector2(texture.width * fit, texture.height * fit);
        var place = new Vector2((_node.W - size.x) * .5f, (size.y - _node.H) * .5f);
        if (_image.rectTransform.sizeDelta != size) _image.rectTransform.sizeDelta = size;
        if (_image.rectTransform.anchoredPosition != place) _image.rectTransform.anchoredPosition = place;
    }
}
