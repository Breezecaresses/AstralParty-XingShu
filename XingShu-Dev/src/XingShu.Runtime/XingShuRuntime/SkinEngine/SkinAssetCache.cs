using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.SkinEngine
{
    internal sealed class SkinLoadedAtlas
    {
        public SkinAtlasData Data;
        public Texture2D[] PageTextures;
        public Sprite[] FrameSprites;
    }

    /// <summary>
    /// GPU asset cache with:
    /// - markNonReadable=true (cuts mobile texture RAM footprint in half by discarding CPU pixel mirror)
    /// - Background FUSE/disk file-read prefetch + staggered 1-texture-per-2-frames main-thread GPU prewarm
    ///   so battle stages, Fight-* atlases, and VFX sprites are ALREADY hot before Fight #1 begins (0ms battle-enter hitch!).
    /// </summary>
    internal sealed class SkinAssetCache : IDisposable
    {
        private enum PrewarmKind
        {
            WorldTexture,
            VfxSprite,
            AtlasRule,
        }

        private sealed class PrewarmJob
        {
            public PrewarmKind Kind;
            public string FilePath;
            public string AssetName;
            public SkinAnimRule AtlasRule;
        }

        private sealed class PrefetchedAtlas
        {
            public SkinAnimRule Rule;
            public string CacheKey;
            public SkinAtlasData Data;
            public string[] PagePaths;
            public byte[][] PageBytes;
            public Texture2D[] UploadedTextures;
            public int NextPageToUpload;
        }

        private sealed class PrefetchedFile
        {
            public PrewarmKind Kind;
            public string FilePath;
            public string AssetName;
            public byte[] Bytes;
            public PrefetchedAtlas Atlas;
        }

        private readonly Dictionary<string, SkinLoadedAtlas> _atlases = new Dictionary<string, SkinLoadedAtlas>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, NTexture> _uiTextures = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _worldTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Sprite> _vfxSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedAtlases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Texture2D _transparent1x1;

        // Background FUSE/disk prewarm state (max 2 buffered decoded-ready files in RAM at a time)
        private readonly object _prewarmLock = new object();
        private readonly HashSet<int> _prewarmedSkins = new HashSet<int>();
        private readonly Queue<PrewarmJob> _diskQueue = new Queue<PrewarmJob>(32);
        private readonly Queue<PrefetchedFile> _readyQueue = new Queue<PrefetchedFile>(4);
        private readonly Dictionary<string, byte[]> _readyByteLookup = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private PrefetchedAtlas _uploadingAtlas;
        private Thread _ioThread;
        private volatile bool _stopIo;
        private int _uploadFrameDivider;

        public int LoadedAtlasCount => _atlases.Count;
        public int LoadedUiTextureCount => _uiTextures.Count;

        public Texture2D GetTransparentTexture()
        {
            if (_transparent1x1 == null)
            {
                _transparent1x1 = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Color32 clear = new Color32(0, 0, 0, 0);
                _transparent1x1.SetPixels32(new[] { clear, clear, clear, clear });
                _transparent1x1.Apply(false, true);
                _transparent1x1.name = "XingShu_Skin_Transparent";
            }
            return _transparent1x1;
        }

        public void EnqueuePrewarmForSkin(SkinRegistry registry, int skinId, SkinAudioBackend audio)
        {
            if (registry == null || skinId <= 0) return;

            lock (_prewarmLock)
            {
                if (_stopIo || !_prewarmedSkins.Add(skinId)) return;
            }

            var battleAnims = new List<SkinAnimRule>(8);
            var boardAnims = new List<SkinAnimRule>(16);
            var worldTextures = new List<string>(4);
            var vfxSprites = new List<string>(12);
            var bgmPaths = new List<string>(2);
            registry.CollectPrewarmTargetsForSkin(skinId, battleAnims, boardAnims, worldTextures, vfxSprites, bgmPaths);

            if (audio != null)
            {
                for (int i = 0; i < bgmPaths.Count; i++)
                {
                    audio.PrewarmBgm(bgmPaths[i]);
                }
            }

            lock (_prewarmLock)
            {
                if (_stopIo) return;

                // Priority 1: Battle stage textures (largest PNGs, needed on battle frame 1!)
                for (int i = 0; i < worldTextures.Count; i++)
                {
                    string p = worldTextures[i];
                    if (!_worldTextures.ContainsKey(p))
                    {
                        _diskQueue.Enqueue(new PrewarmJob
                        {
                            Kind = PrewarmKind.WorldTexture,
                            FilePath = p,
                            AssetName = Path.GetFileNameWithoutExtension(p),
                        });
                    }
                }

                // Priority 2: VFX sprites (petals, wisps, ring, iaido glint, slash arc, hit cross)
                for (int i = 0; i < vfxSprites.Count; i++)
                {
                    string p = vfxSprites[i];
                    if (!_vfxSprites.ContainsKey(p))
                    {
                        _diskQueue.Enqueue(new PrewarmJob
                        {
                            Kind = PrewarmKind.VfxSprite,
                            FilePath = p,
                            AssetName = "XS_Vfx_" + Path.GetFileNameWithoutExtension(p),
                        });
                    }
                }

                // Priority 3: All Battle animations (Fight-idle-attack, Fight-idle-defense, Fight-move, Fight-attack, Fight-dodge, Fight-hit)
                for (int i = 0; i < battleAnims.Count; i++)
                {
                    _diskQueue.Enqueue(new PrewarmJob
                    {
                        Kind = PrewarmKind.AtlasRule,
                        AtlasRule = battleAnims[i],
                    });
                }

                // Priority 4: Remaining board animations (Walk, Walk-back, Die, Hit, etc.)
                for (int i = 0; i < boardAnims.Count; i++)
                {
                    _diskQueue.Enqueue(new PrewarmJob
                    {
                        Kind = PrewarmKind.AtlasRule,
                        AtlasRule = boardAnims[i],
                    });
                }

                if (_diskQueue.Count > 0)
                {
                    EnsureIoThreadLocked();
                    Monitor.PulseAll(_prewarmLock);
                }
            }
        }

        /// <summary>
        /// Uploads at most 1 pre-read texture page every 2 non-battle frames so GPU prewarm stays completely invisible.
        /// </summary>
        public void TickPrewarm(bool allowGpuUpload)
        {
            if (!allowGpuUpload) return;

            _uploadFrameDivider++;
            if ((_uploadFrameDivider & 1) != 0) return;

            // Continue an in-progress multi-page atlas upload first (1 page per call)
            if (_uploadingAtlas != null)
            {
                StepUploadingAtlas();
                return;
            }

            PrefetchedFile ready = null;
            lock (_prewarmLock)
            {
                if (_readyQueue.Count > 0)
                {
                    ready = _readyQueue.Dequeue();
                    Monitor.PulseAll(_prewarmLock);
                }
            }
            if (ready == null) return;

            if (ready.Kind == PrewarmKind.WorldTexture)
            {
                if (!_worldTextures.ContainsKey(ready.FilePath) && ready.Bytes != null)
                {
                    Texture2D tex = LoadPngFromBytes(ready.Bytes, ready.AssetName);
                    if (tex != null) _worldTextures[ready.FilePath] = tex;
                }
                RemoveReadyBytes(ready.FilePath);
            }
            else if (ready.Kind == PrewarmKind.VfxSprite)
            {
                if (!_vfxSprites.ContainsKey(ready.FilePath) && ready.Bytes != null)
                {
                    Texture2D tex;
                    if (!_worldTextures.TryGetValue(ready.FilePath, out tex) || tex == null)
                    {
                        tex = LoadPngFromBytes(ready.Bytes, ready.AssetName);
                        if (tex != null) _worldTextures[ready.FilePath] = tex;
                    }
                    if (tex != null)
                    {
                        Sprite sp = Sprite.Create(
                            tex,
                            new Rect(0, 0, tex.width, tex.height),
                            new Vector2(0.5f, 0.5f),
                            100f,
                            0u,
                            SpriteMeshType.FullRect);
                        sp.name = "XS_VFX:" + Path.GetFileNameWithoutExtension(ready.FilePath);
                        _vfxSprites[ready.FilePath] = sp;
                    }
                }
                RemoveReadyBytes(ready.FilePath);
            }
            else if (ready.Kind == PrewarmKind.AtlasRule && ready.Atlas != null)
            {
                if (_atlases.ContainsKey(ready.Atlas.CacheKey)) return;
                _uploadingAtlas = ready.Atlas;
                StepUploadingAtlas();
            }
        }

        private void StepUploadingAtlas()
        {
            PrefetchedAtlas pa = _uploadingAtlas;
            if (pa == null) return;

            if (_atlases.ContainsKey(pa.CacheKey))
            {
                DestroyTextures(pa.UploadedTextures);
                _uploadingAtlas = null;
                return;
            }

            if (pa.NextPageToUpload < pa.PageBytes.Length)
            {
                int idx = pa.NextPageToUpload++;
                string pPath = pa.PagePaths[idx];
                byte[] bytes = pa.PageBytes[idx];
                pa.PageBytes[idx] = null; // Free raw PNG bytes immediately after upload
                Texture2D tex = LoadPngFromBytes(bytes, "XS_Atlas_" + Path.GetFileNameWithoutExtension(pPath));
                if (tex == null)
                {
                    DestroyTextures(pa.UploadedTextures);
                    _failedAtlases.Add(pa.CacheKey);
                    _uploadingAtlas = null;
                    return;
                }
                pa.UploadedTextures[idx] = tex;
                if (pa.NextPageToUpload < pa.PageBytes.Length)
                {
                    return; // Upload remaining page(s) on subsequent ticks!
                }
            }

            // All pages uploaded -> build sprites and register in cache!
            Sprite[] sprites = BuildAtlasSprites(pa.Rule, pa.Data, pa.UploadedTextures);
            _atlases[pa.CacheKey] = new SkinLoadedAtlas
            {
                Data = pa.Data,
                PageTextures = pa.UploadedTextures,
                FrameSprites = sprites,
            };
            _uploadingAtlas = null;
        }

        public SkinLoadedAtlas GetOrLoadAtlas(SkinAnimRule rule)
        {
            if (rule == null || string.IsNullOrEmpty(rule.AtlasFullPath)) return null;

            string cacheKey = BuildAtlasCacheKey(rule);
            if (_atlases.TryGetValue(cacheKey, out SkinLoadedAtlas existing))
            {
                return existing;
            }
            if (_failedAtlases.Contains(cacheKey))
            {
                return null;
            }

            try
            {
                SkinAtlasData data = SkinPackParser.ParseAtlasFile(rule.AtlasFullPath);
                if (data == null || data.Pages == null || data.Pages.Length == 0 || data.Frames == null || data.Frames.Length == 0)
                {
                    _failedAtlases.Add(cacheKey);
                    return null;
                }

                var pageTextures = new Texture2D[data.Pages.Length];
                for (int p = 0; p < data.Pages.Length; p++)
                {
                    if (!SkinPathSecurity.TryResolveSafePath(data.AtlasDirectory, data.Pages[p], out string pagePath)
                        || !File.Exists(pagePath))
                    {
                        DestroyTextures(pageTextures);
                        _failedAtlases.Add(cacheKey);
                        return null;
                    }
                    Texture2D tex = LoadPngTexture(pagePath, "XS_Atlas_" + Path.GetFileNameWithoutExtension(pagePath));
                    if (tex == null)
                    {
                        DestroyTextures(pageTextures);
                        _failedAtlases.Add(cacheKey);
                        return null;
                    }
                    pageTextures[p] = tex;
                }

                Sprite[] sprites = BuildAtlasSprites(rule, data, pageTextures);
                var loaded = new SkinLoadedAtlas
                {
                    Data = data,
                    PageTextures = pageTextures,
                    FrameSprites = sprites,
                };
                _atlases[cacheKey] = loaded;
                return loaded;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu SkinCache] 加载图集失败 (" + rule.AtlasFullPath + "): " + ex.Message);
                _failedAtlases.Add(cacheKey);
                return null;
            }
        }

        public NTexture GetOrLoadUiTexture(string url, string filePath)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            if (_uiTextures.TryGetValue(url, out NTexture cached))
            {
                if (cached != null && !cached.disposed && cached.nativeTexture != null
                    && string.Equals(cached.nativeTexture.name, url, StringComparison.Ordinal))
                {
                    return cached;
                }
                _uiTextures.Remove(url);
            }

            Texture2D tex = LoadPngTexture(filePath, url);
            if (tex == null) return null;

            NTexture nt = new NTexture(tex);
            nt.destroyMethod = DestroyMethod.None;
            nt.AddRef();
            _uiTextures[url] = nt;
            return nt;
        }

        public Texture2D GetOrLoadWorldTexture(string filePath, string assetName)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return null;
            }
            if (_worldTextures.TryGetValue(filePath, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            byte[] prefetched = TakeReadyBytes(filePath);
            Texture2D tex = prefetched != null
                ? LoadPngFromBytes(prefetched, assetName)
                : (File.Exists(filePath) ? LoadPngTexture(filePath, assetName) : null);
            if (tex != null)
            {
                _worldTextures[filePath] = tex;
            }
            return tex;
        }

        public Sprite GetOrLoadVfxSprite(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return null;
            }
            if (_vfxSprites.TryGetValue(filePath, out Sprite cached) && cached != null)
            {
                return cached;
            }
            Texture2D tex = GetOrLoadWorldTexture(filePath, "XS_Vfx_" + Path.GetFileNameWithoutExtension(filePath));
            if (tex == null) return null;
            Sprite sp = Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect);
            sp.name = "XS_VFX:" + Path.GetFileNameWithoutExtension(filePath);
            _vfxSprites[filePath] = sp;
            return sp;
        }

        public void ClearAll()
        {
            lock (_prewarmLock)
            {
                _prewarmedSkins.Clear();
                _diskQueue.Clear();
                _readyQueue.Clear();
                _readyByteLookup.Clear();
            }
            if (_uploadingAtlas != null)
            {
                DestroyTextures(_uploadingAtlas.UploadedTextures);
                _uploadingAtlas = null;
            }

            foreach (var kv in _atlases)
            {
                SkinLoadedAtlas a = kv.Value;
                if (a == null) continue;
                if (a.FrameSprites != null)
                {
                    for (int i = 0; i < a.FrameSprites.Length; i++)
                    {
                        if (a.FrameSprites[i] != null) UnityEngine.Object.Destroy(a.FrameSprites[i]);
                    }
                }
                DestroyTextures(a.PageTextures);
            }
            _atlases.Clear();
            _failedAtlases.Clear();

            foreach (var kv in _uiTextures)
            {
                NTexture nt = kv.Value;
                if (nt == null) continue;
                Texture nativeTex = nt.nativeTexture;
                try { nt.ReleaseRef(); nt.Dispose(); } catch { }
                if (nativeTex != null) UnityEngine.Object.Destroy(nativeTex);
            }
            _uiTextures.Clear();

            foreach (var kv in _vfxSprites)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            _vfxSprites.Clear();

            foreach (var kv in _worldTextures)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            _worldTextures.Clear();

            if (_transparent1x1 != null)
            {
                UnityEngine.Object.Destroy(_transparent1x1);
                _transparent1x1 = null;
            }
        }

        public void Dispose()
        {
            lock (_prewarmLock)
            {
                _stopIo = true;
                Monitor.PulseAll(_prewarmLock);
            }
            ClearAll();
        }

        private void EnsureIoThreadLocked()
        {
            if (_ioThread != null) return;
            _ioThread = new Thread(DiskPrefetchLoop)
            {
                IsBackground = true,
                Name = "XingShu_SkinDiskPrefetch",
            };
            _ioThread.Start();
        }

        private void DiskPrefetchLoop()
        {
            while (true)
            {
                PrewarmJob job = null;
                lock (_prewarmLock)
                {
                    while (!_stopIo && (_diskQueue.Count == 0 || _readyQueue.Count >= 2))
                    {
                        Monitor.Wait(_prewarmLock, 200);
                    }
                    if (_stopIo) return;
                    if (_diskQueue.Count > 0) job = _diskQueue.Dequeue();
                }
                if (job == null) continue;

                try
                {
                    if (job.Kind == PrewarmKind.WorldTexture || job.Kind == PrewarmKind.VfxSprite)
                    {
                        if (string.IsNullOrEmpty(job.FilePath) || !File.Exists(job.FilePath)) continue;
                        byte[] bytes = File.ReadAllBytes(job.FilePath);
                        if (bytes == null || bytes.Length < 16) continue;
                        lock (_prewarmLock)
                        {
                            if (_stopIo) return;
                            _readyByteLookup[job.FilePath] = bytes;
                            _readyQueue.Enqueue(new PrefetchedFile
                            {
                                Kind = job.Kind,
                                FilePath = job.FilePath,
                                AssetName = job.AssetName,
                                Bytes = bytes,
                            });
                        }
                    }
                    else if (job.Kind == PrewarmKind.AtlasRule && job.AtlasRule != null)
                    {
                        SkinAnimRule rule = job.AtlasRule;
                        string cacheKey = BuildAtlasCacheKey(rule);
                        SkinAtlasData data = SkinPackParser.ParseAtlasFile(rule.AtlasFullPath);
                        if (data == null || data.Pages == null || data.Pages.Length == 0 || data.Frames == null || data.Frames.Length == 0)
                        {
                            continue;
                        }
                        var pagePaths = new string[data.Pages.Length];
                        var pageBytes = new byte[data.Pages.Length][];
                        bool ok = true;
                        for (int p = 0; p < data.Pages.Length; p++)
                        {
                            if (!SkinPathSecurity.TryResolveSafePath(data.AtlasDirectory, data.Pages[p], out string pagePath)
                                || !File.Exists(pagePath))
                            {
                                ok = false;
                                break;
                            }
                            byte[] raw = File.ReadAllBytes(pagePath);
                            if (raw == null || raw.Length < 16)
                            {
                                ok = false;
                                break;
                            }
                            pagePaths[p] = pagePath;
                            pageBytes[p] = raw;
                        }
                        if (!ok) continue;

                        lock (_prewarmLock)
                        {
                            if (_stopIo) return;
                            _readyQueue.Enqueue(new PrefetchedFile
                            {
                                Kind = PrewarmKind.AtlasRule,
                                Atlas = new PrefetchedAtlas
                                {
                                    Rule = rule,
                                    CacheKey = cacheKey,
                                    Data = data,
                                    PagePaths = pagePaths,
                                    PageBytes = pageBytes,
                                    UploadedTextures = new Texture2D[pageBytes.Length],
                                    NextPageToUpload = 0,
                                },
                            });
                        }
                    }
                }
                catch { }
            }
        }

        private byte[] TakeReadyBytes(string filePath)
        {
            lock (_prewarmLock)
            {
                if (_readyByteLookup.TryGetValue(filePath, out byte[] bytes))
                {
                    _readyByteLookup.Remove(filePath);
                    return bytes;
                }
            }
            return null;
        }

        private void RemoveReadyBytes(string filePath)
        {
            lock (_prewarmLock)
            {
                _readyByteLookup.Remove(filePath);
            }
        }

        private static string BuildAtlasCacheKey(SkinAnimRule rule)
        {
            float scale = rule.Scale > 0.01f ? rule.Scale : 1f;
            return rule.AtlasFullPath
                + "|" + rule.PixelsPerUnit.ToString("0.##")
                + "|" + scale.ToString("0.###")
                + "|" + (rule.HasCustomPivot ? (rule.PivotX.ToString("0.###") + "," + rule.PivotY.ToString("0.###")) : "auto");
        }

        private static Sprite[] BuildAtlasSprites(SkinAnimRule rule, SkinAtlasData data, Texture2D[] pageTextures)
        {
            float scale = rule.Scale > 0.01f ? rule.Scale : 1f;
            float ppu = Math.Max(1f, rule.PixelsPerUnit / scale);
            var sprites = new Sprite[data.Frames.Length];
            for (int i = 0; i < data.Frames.Length; i++)
            {
                SkinAtlasFrame f = data.Frames[i];
                int pageIdx = (f.Page >= 0 && f.Page < pageTextures.Length) ? f.Page : 0;
                Texture2D pageTex = pageTextures[pageIdx];
                if (pageTex == null) continue;

                int x = Mathf.Clamp(f.X, 0, Math.Max(0, pageTex.width - 1));
                int w = Mathf.Clamp(f.Width, 1, pageTex.width - x);
                int h = Mathf.Clamp(f.Height, 1, pageTex.height);
                int unityY = data.TopLeftOrigin
                    ? Mathf.Clamp(pageTex.height - f.Y - h, 0, Math.Max(0, pageTex.height - h))
                    : Mathf.Clamp(f.Y, 0, Math.Max(0, pageTex.height - h));

                float pivX = f.HasPivot ? f.PivotX : rule.PivotX;
                float pivY = f.HasPivot ? f.PivotY : rule.PivotY;

                Sprite sp = Sprite.Create(
                    pageTex,
                    new Rect(x, unityY, w, h),
                    new Vector2(pivX, pivY),
                    ppu,
                    0u,
                    SpriteMeshType.FullRect);
                sp.name = "XS_SP:" + rule.ClipName + "_" + i;
                sprites[i] = sp;
            }
            return sprites;
        }

        private static Texture2D LoadPngTexture(string filePath, string textureName)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                return LoadPngFromBytes(bytes, textureName ?? Path.GetFileNameWithoutExtension(filePath));
            }
            catch
            {
                return null;
            }
        }

        private static Texture2D LoadPngFromBytes(byte[] bytes, string textureName)
        {
            try
            {
                if (bytes == null || bytes.Length < 16) return null;
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                // markNonReadable=true releases the CPU pixel copy after GPU upload (halves mobile RAM pressure!)
                if (!ImageConversion.LoadImage(tex, bytes, true))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.name = textureName ?? "XS_Tex";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                return tex;
            }
            catch
            {
                return null;
            }
        }

        private static void DestroyTextures(Texture2D[] arr)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null) UnityEngine.Object.Destroy(arr[i]);
            }
        }
    }
}
