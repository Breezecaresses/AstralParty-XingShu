using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Runtime;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The pictures of older editions. They are read from the wiki of the players when somebody looks at one or chooses it, are only
/// used when they are exactly what the list says, and are kept on the disk. The game is given them under names of their own,
/// among the pictures it has read already, so none of its own is replaced. No file of the game is touched.
/// </summary>
internal static class PortraitEditionArt
{
    // In seconds: how long one is kept after it was last looked at, how long somebody still counts as looking, and when one that did not
    // come is asked for again.
    private const float Keep = 15f, Looking = 2f, AskAgain = 20f, AskAtMost = 300f;
    // One that still comes is waited for, however slow it is, unless nothing came for so long (Stall).
    private const float Stall = 30f;
    private const int AtOnce = 2, Patience = 600, HistoryAtMost = 262144;

    private enum Stage { Idle, Coming, History, Ready, Lost }

    private sealed class Shot
    {
        internal PortraitPicture Picture;
        internal Stage Stage;
        internal float Seen = float.NegativeInfinity, Next;
        internal int Failed;
        internal UnityWebRequest Request;
        // How much of it has come, and when the last of that did.
        internal ulong Got;
        internal float Moved;
        // Where else it may be, once the history of the picture was read.
        internal List<string> Paths;
        internal Texture2D Native;
        internal NTexture Texture;
    }

    private static readonly Dictionary<string, Shot> Shots = new Dictionary<string, Shot>();
    // Those that the game is to have, by their addresses.
    private static readonly HashSet<string> Wanted = new HashSet<string>();
    private static readonly List<string> Old = new List<string>();
    private static readonly FieldInfo Cache = typeof(TextureManager).GetField("_cachedTextureDict", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    // Where a picture stands can only be read from outside. The name, then the numbers in the order of Move.
    private static readonly FieldInfo[] PlaceFields = Array.ConvertAll(new[] { "imageName_", "offsetX_", "offsetY_", "characterStateSkinOffsetX_", "characterStateSkinOffsetY_", "characterStateSkinScale_" },
        name => typeof(SkinOffsetConfigure).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
    private static bool _owed, _toldCache, _toldDisk, _toldLost;

    /// <summary>Grows whenever a picture that the game is to have has come.</summary>
    internal static int Version { get; private set; }

    /// <summary>It is one of these, and not one of the game.</summary>
    internal static bool Mine(string address) => PortraitEditions.Picture(address) != null;

    /// <summary>For somebody who looks at it: the picture, or null as long as it is not there. Ask again all the time.</summary>
    internal static NTexture Look(string address)
    {
        Shot shot = Of(address);
        if (shot == null) return null;
        shot.Seen = Time.unscaledTime;
        return shot.Stage == Stage.Ready ? shot.Texture : null;
    }

    /// <summary>It did not come. It is asked for again as long as somebody looks at it or has chosen it.</summary>
    internal static bool Lost(string address) => Shots.TryGetValue(address, out Shot shot) && shot.Failed > 0 && shot.Stage != Stage.Ready;

    /// <summary>The game keeps its pictures in the way that is known here. If not, it shows none of these.</summary>
    internal static bool Fits => !_toldCache && Cache != null && Array.IndexOf(PlaceFields, null) < 0;

    /// <summary>All pictures of an edition are there, and the game can show them.</summary>
    internal static bool Has(PortraitEdition edition) =>
        Fits && Array.TrueForAll(edition.Pictures, one => Shots.TryGetValue(one.Address, out Shot shot) && shot.Stage == Stage.Ready);

    /// <summary>One of its pictures did not come.</summary>
    internal static bool Lacks(PortraitEdition edition) => Array.Exists(edition.Pictures, one => Lost(one.Address));

    /// <summary>Something was wanted when all of it was there, but the game was not ready to take it. It has to be wanted once more.</summary>
    internal static bool Owed => _owed && SimpleSingletonProvider<TextureManager>.hasInstance;

    /// <summary>Nothing is chosen any more. What still is has to be wanted again.</summary>
    internal static void WantNothing()
    {
        Wanted.Clear();
        _owed = false;
    }

    /// <summary>The game is to have this edition. Returns whether it has all of it now, and may be sent to its addresses.</summary>
    internal static bool Want(PortraitEdition edition)
    {
        if (!Fits) return false;
        bool all = true;
        foreach (PortraitPicture one in edition.Pictures)
        {
            Wanted.Add(one.Address);
            all &= Of(one.Address).Stage == Stage.Ready;
        }
        if (!all) return false;
        Dictionary<string, NTexture> cache = CacheOfGame();
        if (cache == null)
        {
            _owed |= !SimpleSingletonProvider<TextureManager>.hasInstance;
            return false;
        }
        foreach (PortraitPicture one in edition.Pictures) Give(cache, Shots[one.Address]);
        GivePlaces(edition);
        return true;
    }

    /// <summary>Once in every frame.</summary>
    internal static void Tick()
    {
        if (Shots.Count == 0) return;
        float now = Time.unscaledTime;
        int busy = 0;
        // To decode one takes a moment, so there is one of them in a frame.
        bool worked = false;
        Dictionary<string, NTexture> cache = null;
        foreach (KeyValuePair<string, Shot> one in Shots)
        {
            Shot shot = one.Value;
            bool wanted = Wanted.Contains(one.Key);
            if (shot.Request != null)
            {
                Watch(shot, now);
                if (shot.Request.isDone && !worked) worked = Came(shot);
                if (shot.Request != null) busy++;
            }
            else if (shot.Stage == Stage.Ready)
            {
                // Between two scenes the game forgets everything it has read.
                if (wanted && (cache ??= CacheOfGame()) != null) Give(cache, shot);
                else if (!wanted && now - shot.Seen > Keep && shot.Texture.refCount <= 0) Old.Add(one.Key);
            }
            else if (!wanted && now - shot.Seen > Keep)
            {
                Old.Add(one.Key);
            }
        }
        foreach (string address in Old) Drop(address);
        Old.Clear();
        if (worked) return;
        foreach (KeyValuePair<string, Shot> one in Shots)
        {
            Shot shot = one.Value;
            if (busy >= AtOnce) return;
            if (shot.Request != null || shot.Stage == Stage.Ready || now < shot.Next) continue;
            if (!Wanted.Contains(one.Key) && now - shot.Seen > Looking) continue;
            if (FromDisk(shot)) return;
            Ask(shot, PortraitEditions.Source + shot.Picture.Path, Stage.Coming);
            busy++;
        }
    }

    /// <summary>When the module is unloaded. What the game still shows stays until it is done with it.</summary>
    internal static void End()
    {
        Wanted.Clear();
        foreach (KeyValuePair<string, Shot> one in Shots)
            if (one.Value.Texture == null || one.Value.Texture.refCount <= 0) Old.Add(one.Key);
        foreach (string address in Old) Drop(address);
        Old.Clear();
    }

    private static Shot Of(string address)
    {
        if (Shots.TryGetValue(address, out Shot shot)) return shot;
        PortraitPicture picture = PortraitEditions.Picture(address);
        if (picture == null) return null;
        return Shots[address] = new Shot { Picture = picture };
    }

    private static void Drop(string address)
    {
        Shot shot = Shots[address];
        Shots.Remove(address);
        if (shot.Request != null)
        {
            shot.Request.Abort();
            shot.Request.Dispose();
        }
        if (shot.Texture == null) return;
        Dictionary<string, NTexture> cache = CacheOfGame();
        if (cache != null && cache.TryGetValue(address, out NTexture there) && ReferenceEquals(there, shot.Texture)) cache.Remove(address);
        shot.Texture.Dispose();
        if (shot.Native != null) UnityEngine.Object.Destroy(shot.Native);
    }

    // ── From the wiki ──

    private static void Ask(Shot shot, string url, Stage stage)
    {
        shot.Stage = stage;
        shot.Request = UnityWebRequest.Get(url);
        shot.Request.timeout = Patience;
        shot.Request.redirectLimit = 0;
        shot.Got = 0;
        shot.Moved = Time.unscaledTime;
        shot.Request.SendWebRequest();
    }

    // More than the picture can have is not taken. What was given up does not match the list, so it counts as one that did not come.
    private static void Watch(Shot shot, float now)
    {
        if (shot.Request.isDone) return;
        ulong got = shot.Request.downloadedBytes;
        if (got != shot.Got)
        {
            shot.Got = got;
            shot.Moved = now;
        }
        if (got > (ulong)(shot.Stage == Stage.History ? HistoryAtMost : shot.Picture.Bytes) || now - shot.Moved > Stall) shot.Request.Abort();
    }

    // Returns whether a picture was decoded.
    private static bool Came(Shot shot)
    {
        UnityWebRequest request = shot.Request;
        shot.Request = null;
        byte[] data = null;
        string why;
        try
        {
            why = request.result == UnityWebRequest.Result.Success && request.responseCode == 200
                ? null
                : "code " + request.responseCode + " " + request.error;
            if (why == null) data = request.downloadHandler.data;
        }
        finally
        {
            request.Dispose();
        }
        if (shot.Stage == Stage.History)
        {
            shot.Paths = why == null && data != null ? PortraitEditions.Elsewhere(System.Text.Encoding.UTF8.GetString(data), shot.Picture) : new List<string>();
        }
        else if (why == null && Right(data, shot.Picture))
        {
            if (Decode(shot, data))
            {
                Save(shot.Picture, data);
                return true;
            }
            why = "it is no picture";
        }
        else if (shot.Paths == null)
        {
            // It may have been moved there. The history says where to.
            Ask(shot, PortraitEditions.History(shot.Picture), Stage.History);
            return false;
        }
        if (shot.Paths != null && shot.Paths.Count > 0)
        {
            string path = shot.Paths[0];
            shot.Paths.RemoveAt(0);
            Ask(shot, PortraitEditions.Source + path, Stage.Coming);
            return false;
        }
        shot.Paths = null;
        shot.Stage = Stage.Lost;
        shot.Next = Time.unscaledTime + Mathf.Min(AskAtMost, AskAgain * (1 << Math.Min(shot.Failed, 4)));
        shot.Failed++;
        if (!_toldLost) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] " + shot.Picture.Address + " could not be read from the wiki: " + (why ?? "it is something else"));
        _toldLost = true;
        return false;
    }

    private static bool Right(byte[] data, PortraitPicture picture)
    {
        if (data == null || data.Length != picture.Bytes) return false;
        using (var sha = SHA256.Create())
            return string.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""), picture.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Decode(Shot shot, byte[] data)
    {
        var native = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!native.LoadImage(data, true))
        {
            UnityEngine.Object.Destroy(native);
            return false;
        }
        // The loaders of the game only take a picture that is called like what they asked for.
        native.name = shot.Picture.Address;
        native.wrapMode = TextureWrapMode.Clamp;
        native.filterMode = FilterMode.Bilinear;
        native.hideFlags = HideFlags.HideAndDontSave;
        shot.Native = native;
        shot.Texture = Shell(native);
        shot.Stage = Stage.Ready;
        shot.Failed = 0;
        shot.Paths = null;
        if (Wanted.Contains(shot.Picture.Address)) Version++;
        return true;
    }

    // ── On the disk ──

    private static string FileOf(PortraitPicture picture) => Path.Combine(Path.Combine(Application.persistentDataPath, "XingShu"), "portrait-versions", picture.Sha256.Substring(0, 16) + ".png");

    private static bool FromDisk(Shot shot)
    {
        try
        {
            string file = FileOf(shot.Picture);
            if (!File.Exists(file)) return false;
            byte[] data = File.ReadAllBytes(file);
            if (Right(data, shot.Picture) && Decode(shot, data)) return true;
            File.Delete(file);
        }
        catch (Exception ex)
        {
            TellDisk(ex);
        }
        return false;
    }

    private static void Save(PortraitPicture picture, byte[] data)
    {
        try
        {
            string file = FileOf(picture), half = file + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(half, data);
            if (File.Exists(file)) File.Delete(file);
            File.Move(half, file);
        }
        catch (Exception ex)
        {
            // It is there all the same, and is read again the next time.
            TellDisk(ex);
        }
    }

    private static void TellDisk(Exception ex)
    {
        if (!_toldDisk) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The pictures cannot be kept: " + ex);
        _toldDisk = true;
    }

    // ── For the game ──

    private static NTexture Shell(Texture2D native) => new NTexture(native) { destroyMethod = DestroyMethod.None };

    // By its name, so that a newer game without it does not cost the plugin its other modules. tools/check_runtime_compatibility.ps1
    // makes sure that it is there.
    private static Dictionary<string, NTexture> CacheOfGame()
    {
        if (!SimpleSingletonProvider<TextureManager>.hasInstance) return null;
        var cache = Cache?.GetValue(SimpleSingletonProvider<TextureManager>.inst) as Dictionary<string, NTexture>;
        if (Array.IndexOf(PlaceFields, null) >= 0) cache = null;
        if (cache == null && !_toldCache)
        {
            _toldCache = true;
            XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The game keeps its pictures in another way. Older editions cannot be shown.");
        }
        return cache;
    }

    private static void Give(Dictionary<string, NTexture> cache, Shot shot)
    {
        string address = shot.Picture.Address;
        if (cache.TryGetValue(address, out NTexture there) && ReferenceEquals(there, shot.Texture) && !there.disposed) return;
        // Whoever held it while the game forgot it may still count it down.
        if (shot.Texture.disposed || shot.Texture.refCount != 0) shot.Texture = Shell(shot.Native);
        cache[address] = shot.Texture;
    }

    // Where the large picture stands goes by its address as well.
    private static void GivePlaces(PortraitEdition edition)
    {
        SkinConfigure table = StaticConfigure.Skin;
        if (table == null) return;
        foreach (PortraitPicture one in edition.Pictures)
        {
            SkinOffsetConfigure known = null, own = null;
            foreach (SkinOffsetConfigure place in table.Offsets)
            {
                if (place.ImageName == one.Address) own = place;
                else if (place.ImageName == (edition.Like != null && one.For.StartsWith("UT_Hero_Card_", StringComparison.Ordinal) ? edition.Like : one.For)) known ??= place;
            }
            if (own == null)
            {
                if (known == null) continue;
                own = known.Clone();
                PlaceFields[0].SetValue(own, one.Address);
                if (one.For.StartsWith("UT_Hero_Card_", StringComparison.Ordinal)) Move(own, edition);
                table.Offsets.Add(own);
            }
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) continue;
            Dictionary<string, HeroSkinOffset> places = SimpleSingletonProvider<GameLogicManager>.inst.heroCard?.heroSkinOffsetDict;
            if (places != null && !places.ContainsKey(one.Address)) places.Add(one.Address, new HeroSkinOffset(own));
        }
    }

    private static void Move(SkinOffsetConfigure place, PortraitEdition edition)
    {
        PortraitPlace to = new PortraitPlace
        {
            X = place.OffsetX, Y = place.OffsetY, Turned = place.IsCharacterStateSkinFlipX,
            FightX = place.CharacterStateSkinOffsetX, FightY = place.CharacterStateSkinOffsetY, FightScale = place.CharacterStateSkinScale,
            First = place.FirstOffset.Count < 2 ? null : new[] { place.FirstOffset[0], place.FirstOffset[1] },
            Second = place.SecondOffset.Count < 2 ? null : new[] { place.SecondOffset[0], place.SecondOffset[1] },
        }.For(edition);
        var numbers = new[] { to.X, to.Y, to.FightX, to.FightY, to.FightScale };
        for (int i = 0; i < numbers.Length; i++) PlaceFields[i + 1].SetValue(place, numbers[i]);
        for (int i = 0; i < 2; i++)
        {
            if (to.First != null) place.FirstOffset[i] = to.First[i];
            if (to.Second != null) place.SecondOffset[i] = to.Second[i];
        }
    }
}
