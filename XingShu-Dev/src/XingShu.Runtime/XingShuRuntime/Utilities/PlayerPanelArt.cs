using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities;

// For whatever is drawn before all of its pictures are there: when to draw it again.
internal struct PanelWait
{
    private bool _missing;
    private int _version;
    private float _again;

    internal bool Over => _missing && (_version != PlayerPanelArt.Version || Time.unscaledTime >= _again);

    internal void Begin()
    {
        _missing = false;
        _version = PlayerPanelArt.Version;
        _again = Time.unscaledTime + 2f;
    }

    internal NTexture Need(NTexture picture)
    {
        _missing |= picture == null;
        return picture;
    }
}

// The pictures of the player panel: the ones drawn for it, and small copies of the
// game's own. Those are three to eight times larger than needed here and have no
// mipmaps, so they would lose their outlines at this size. The originals stay
// untouched.
internal static partial class PlayerPanelArt
{
    private const int Side = 128;
    // For how long an original is kept after its copy has been made.
    private const float KeepSeconds = 8f;

    // One picture that is on its way, by the names it can have.
    private sealed class Request
    {
        internal List<string> Names;
        internal int Next, Side;
        internal float AskAgain;
        internal NTexture Picture;
        internal bool Borrowed;
    }

    private static readonly Dictionary<string, NTexture> Ready = new Dictionary<string, NTexture>();
    private static readonly Dictionary<string, Request> Requests = new Dictionary<string, Request>();
    private static readonly Queue<KeyValuePair<Request, NTexture>> Arrived = new Queue<KeyValuePair<Request, NTexture>>();
    private static readonly Queue<KeyValuePair<float, NTexture>> Kept = new Queue<KeyValuePair<float, NTexture>>();
    private static int _copiedInFrame = -1, _generation;

    // Grows with every picture that arrives. Whoever waits for one looks again then.
    internal static int Version { get; private set; }

    internal static NTexture Bless(bool lit) => Drawn(lit ? "bless on" : "bless off", lit ? BlessOnPng : BlessOffPng);

    // The native like button. Null until its atlas has loaded.
    internal static NTexture Thumb(bool lit)
    {
        string key = lit ? "thumb on" : "thumb off";
        return Has(key, out NTexture picture) ? picture : Small(key, NativePraiseAssets.Get(lit));
    }

    internal static NTexture HandBack() =>
        Has("hand back", out NTexture picture) ? picture : Small("hand back", NativeHandCardAssets.Get());

    // For pictures that somebody else loads.
    internal static void Arrive() => Version++;

    // quality: 1 blue, 2 purple, 3 gold, as GameTextResolver has it. Two chips can
    // share an icon and differ in quality only, so an unlit one keeps its color as a ring.
    internal static NTexture Chip(int quality, bool lit)
    {
        if (quality >= 3) return lit ? Drawn("chip gold", ChipGoldPng) : Drawn("chip gold off", ChipGoldOffPng);
        if (quality == 2) return lit ? Drawn("chip purple", ChipPurplePng) : Drawn("chip purple off", ChipPurpleOffPng);
        return lit ? Drawn("chip blue", ChipBluePng) : Drawn("chip blue off", ChipBlueOffPng);
    }

    private static NTexture Drawn(string key, string png)
    {
        if (Has(key, out NTexture picture)) return picture;
        var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        try
        {
            if (!ImageConversion.LoadImage(raw, Convert.FromBase64String(png))) return null;
            return Ready[key] = new NTexture(Copy(raw, new Rect(0f, 0f, 1f, 1f), Side, Side));
        }
        finally
        {
            UnityEngine.Object.Destroy(raw);
        }
    }

    // An icon of a native package. Null until its atlas has loaded.
    internal static NTexture Icon(string url)
    {
        if (Has(url, out NTexture picture)) return picture;
        return Small(url, UIPackage.GetItemAssetByURL(url) as NTexture);
    }

    // A copy of a part of an atlas, kept under the given name.
    internal static NTexture Small(string key, NTexture source)
    {
        if (Has(key, out NTexture picture)) return picture;
        // FairyGUI hands out a single white pixel while an atlas is still loading.
        if (source == null || source.disposed || source.nativeTexture == null || source.nativeTexture.width < 32) return null;
        // None of them is stored sideways so far. If that changes, use it as it is.
        if (source.rotated || source.alphaTexture != null) return source;
        float share = Side / (float)Mathf.Max(source.width, source.height);
        try
        {
            return Ready[key] = new NTexture(Copy(source.nativeTexture, source.uvRect,
                Mathf.Max(1, Mathf.RoundToInt(source.width * share)), Mathf.Max(1, Mathf.RoundToInt(source.height * share))));
        }
        catch (Exception)
        {
            // Rough at this size, but still the right picture.
            return source;
        }
    }

    // The largest box of the picture's shape in the middle of the given one.
    internal static PanelBox Fit(NTexture picture, PanelBox box)
    {
        if (picture == null || picture.width <= 0 || picture.height <= 0) return box;
        float k = Mathf.Min(box.W / picture.width, box.H / picture.height), w = picture.width * k, h = picture.height * k;
        return new PanelBox(box.MiddleX - w * .5f, box.MiddleY - h * .5f, w, h);
    }

    // The icon of a buff or a chip. Null while it is loading.
    internal static NTexture Load(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        return Requests.TryGetValue(name, out Request request) ? Look(request) : Look(Requests[name] = new Request
        {
            Names = new List<string> { name }, Side = Side
        });
    }

    // The picture of a card, cut to a square. names: from the best one down, any of
    // which may be missing from the game.
    internal static NTexture Load(List<string> names)
    {
        if (names == null || names.Count == 0) return null;
        string key = "card " + names[0];
        return Requests.TryGetValue(key, out Request request) ? Look(request) : Look(Requests[key] = new Request
        {
            Names = new List<string>(names), Side = Side
        });
    }

    // In every frame: takes in the pictures that have arrived.
    internal static void Pump()
    {
        Take();
        while (Kept.Count > 0 && Kept.Peek().Key <= Time.unscaledTime) Kept.Dequeue().Value.ReleaseRef();
    }

    private static NTexture Look(Request request)
    {
        Take();
        if (request.Picture != null && !request.Picture.disposed && request.Picture.nativeTexture != null) return request.Picture;
        if (request.Picture != null && request.Borrowed)
        {
            if (!request.Picture.disposed) request.Picture.ReleaseRef();
            request.Borrowed = false;
        }
        request.Picture = null;
        if (Time.unscaledTime >= request.AskAgain) Ask(request);
        return request.Picture;
    }

    private static void Ask(Request request)
    {
        if (!SimpleSingletonProvider<TextureManager>.hasInstance) return;
        // Should neither answer come, ask again.
        request.AskAgain = Time.unscaledTime + 10f;
        string name = request.Names[request.Next];
        // Somebody may have put a picture of their own in its place.
        NTexture own = ModImgTextureLoader.TryResolve(name);
        if (Usable(own))
        {
            Accept(request, own);
            return;
        }
        int generation = _generation;
        SimpleSingletonProvider<TextureManager>.inst.AsyncLoad(name, source =>
        {
            if (generation != _generation) return;
            if (Usable(source)) Accept(request, source);
            else Miss(request);
        }, () =>
        {
            if (generation == _generation) Miss(request);
        }).Forget();
    }

    private static bool Usable(NTexture source) =>
        source != null && !source.disposed && source.nativeTexture != null && source.width > 4 && source.height > 4;

    private static void Accept(Request request, NTexture source)
    {
        // The game lets go of a picture when nobody uses it any more.
        source.AddRef();
        Arrived.Enqueue(new KeyValuePair<Request, NTexture>(request, source));
        Take();
    }

    private static void Miss(Request request)
    {
        request.Next = (request.Next + 1) % request.Names.Count;
        request.AskAgain = request.Next > 0 ? 0f : Time.unscaledTime + 30f;
        Version++;
    }

    // One a frame: reading a copy back makes the game wait for the graphics card.
    private static void Take()
    {
        if (Arrived.Count == 0 || _copiedInFrame == Time.frameCount) return;
        _copiedInFrame = Time.frameCount;
        KeyValuePair<Request, NTexture> next = Arrived.Dequeue();
        Request request = next.Key;
        NTexture source = next.Value;
        try
        {
            if (request.Picture == null && !source.disposed && source.nativeTexture != null)
            {
                if (source.rotated || source.alphaTexture != null)
                {
                    source.AddRef();
                    request.Picture = source;
                    request.Borrowed = true;
                }
                else
                {
                    Rect uv = source.uvRect;
                    float w = source.width, h = source.height;
                    // Upright pictures show a person: keep the head.
                    if (h > w) uv = new Rect(uv.x, uv.yMax - uv.height * w / h, uv.width, uv.height * w / h);
                    else if (w > h) uv = new Rect(uv.x + uv.width * (1f - h / w) * .5f, uv.y, uv.width * h / w, uv.height);
                    request.Picture = new NTexture(Copy(source.nativeTexture, uv, request.Side, request.Side));
                    request.Borrowed = false;
                }
            }
        }
        catch (Exception ex)
        {
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[XingShu PlayerPanel] picture skipped: " + ex.Message);
        }
        finally
        {
            // The game may be fetching the same one for itself right now. It would be left
            // with nothing if the last one to let go of it did so before it has arrived.
            Kept.Enqueue(new KeyValuePair<float, NTexture>(Time.unscaledTime + KeepSeconds, source));
            Version++;
        }
    }

    private static bool Has(string key, out NTexture picture)
    {
        if (Ready.TryGetValue(key, out picture) && !picture.disposed && picture.nativeTexture != null) return true;
        picture = null;
        return false;
    }

    private static Texture2D Copy(Texture source, Rect uv, int width, int height)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture twice = null, target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        var copy = new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            name = "XINGSHU_PanelPicture", hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, mipMapBias = -.5f
        };
        try
        {
            // One step takes in two pixels of the source at most. Larger ones need two.
            if (source.width * uv.width > width * 2.05f)
            {
                twice = RenderTexture.GetTemporary(width * 2, height * 2, 0, RenderTextureFormat.ARGB32);
                twice.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, twice, uv.size, uv.position);
                Graphics.Blit(twice, target);
            }
            else
            {
                Graphics.Blit(source, target, uv.size, uv.position);
            }
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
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
            if (twice != null) RenderTexture.ReleaseTemporary(twice);
            RenderTexture.ReleaseTemporary(target);
        }
    }

    internal static void Reset()
    {
        _generation++;
        while (Arrived.Count > 0) Arrived.Dequeue().Value.ReleaseRef();
        while (Kept.Count > 0) Kept.Dequeue().Value.ReleaseRef();
        foreach (NTexture picture in Ready.Values) if (!picture.disposed) picture.Dispose();
        foreach (Request request in Requests.Values)
            if (request.Picture != null && !request.Picture.disposed)
            {
                if (request.Borrowed) request.Picture.ReleaseRef();
                else request.Picture.Dispose();
            }
        Ready.Clear();
        Requests.Clear();
        Version++;
    }
}
