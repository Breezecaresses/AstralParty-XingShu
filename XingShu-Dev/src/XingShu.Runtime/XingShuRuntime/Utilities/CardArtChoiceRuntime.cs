using System;
using System.Collections.Generic;
using System.IO;
using FairyGUI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI.Center;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone official module <c>card-art-choice</c> (自定义手牌): lets the player pick custom PNG/JPG card faces
/// or force official vanilla art for individual hand cards and event cards directly inside the game, with live preview,
/// zero file renaming, automatic square crop/fit normalization, and instant redraw on visible hand/gallery cards.
/// Zero P/Invoke, 100% PC &amp; Android compatible.
/// </summary>
internal sealed class CardArtChoiceRuntime : MonoBehaviour
{
    private const string FolderName = "custom_cards";
    private const string SidecarFileName = "xingshu_card_art.json";
    private const float PollInterval = 0.25f;
    private const float SidecarPollInterval = 0.5f;
    private const int MaxRuntimeSide = 512;
    private const int MaxThumbSide = 256;

    [Serializable]
    private sealed class CardArtSidecarDto
    {
        public bool enabled = true;
        public int cropMode;
        public string choices = "";
        public long updatedAt;
    }

    private static readonly object Sync = new object();
    private static readonly Dictionary<string, CachedTexture> RuntimeCache = new Dictionary<string, CachedTexture>(StringComparer.Ordinal);
    private static readonly List<string> DiscoveredFiles = new List<string>();
    private static readonly Dictionary<string, string> SfwToCanonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static CardArtChoiceRuntime _instance;
    private static int _fileScanVersion = 1;
    private static double _lastScanReal = -10d;
    private static string _cachedDir = "";
    private static bool _cachedDirHasContent;
    private static double _lastDirResolveReal = -100d;
    private static int _appliedVersion = -1;
    private static bool _appliedActive;
    private static long _lastSidecarWriteTicks = -1;
    private static long _lastSidecarUpdatedAt = -1;

    private sealed class CachedTexture
    {
        internal string FilePath;
        internal long WriteTicks;
        internal int CropMode;
        internal NTexture Texture;
    }

    internal static int FileScanVersion => _fileScanVersion;

    internal static void Install(GameObject host)
    {
        if (host == null) return;
        if (!LauncherModules.CanLoad(nameof(CardArtChoiceRuntime))) return;
        CardArtChoiceRuntime existing = host.GetComponent<CardArtChoiceRuntime>();
        if (existing == null) existing = host.AddComponent<CardArtChoiceRuntime>();
        _instance = existing;
        EnsureDirectoryExistsSafe();
        ScanCustomFiles(force: true);
        TrySyncSidecarOnBoot();
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now < _nextPoll) return;
        _nextPoll = now + PollInterval;

        bool canLoad = LauncherModules.CanLoad(nameof(CardArtChoiceRuntime));
        if (canLoad && now >= _nextSidecarPoll)
        {
            _nextSidecarPoll = now + SidecarPollInterval;
            TryPullSidecar();
        }

        bool active = canLoad && CardArtChoice.Enabled;
        int version = CardArtChoice.Version;
        if (active != _appliedActive || version != _appliedVersion)
        {
            bool changedByGame = _appliedVersion >= 0 && version != _appliedVersion && !_pullingSidecar;
            _appliedActive = active;
            _appliedVersion = version;
            if (changedByGame && canLoad) TryWriteSidecar();
            InvalidateTextureCache();
            RedrawLiveCards();
        }
    }

    private float _nextPoll;
    private float _nextSidecarPoll;
    private static bool _pullingSidecar;

    private static string ResolveSidecarPath()
    {
        string dir = ResolveCustomCardsDirectory();
        return string.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, SidecarFileName).Replace('\\', '/');
    }

    private static void TrySyncSidecarOnBoot()
    {
        try
        {
            string path = ResolveSidecarPath();
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path))
            {
                TryPullSidecar(force: true);
            }
            else if (!string.IsNullOrEmpty(CardArtChoice.Text))
            {
                TryWriteSidecar();
            }
            _appliedActive = LauncherModules.CanLoad(nameof(CardArtChoiceRuntime)) && CardArtChoice.Enabled;
            _appliedVersion = CardArtChoice.Version;
        }
        catch
        {
        }
    }

    private static void TryPullSidecar(bool force = false)
    {
        try
        {
            string path = ResolveSidecarPath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            long ticks = File.GetLastWriteTimeUtc(path).Ticks;
            if (!force && ticks == _lastSidecarWriteTicks) return;
            string raw = File.ReadAllText(path);
            if (string.IsNullOrEmpty(raw)) return;
            CardArtSidecarDto dto = JsonUtility.FromJson<CardArtSidecarDto>(raw);
            if (dto == null) return;
            _lastSidecarWriteTicks = ticks;
            if (!force && dto.updatedAt > 0 && dto.updatedAt == _lastSidecarUpdatedAt) return;
            _lastSidecarUpdatedAt = dto.updatedAt;

            _pullingSidecar = true;
            try
            {
                bool changed = CardArtChoice.ApplyFromSidecar(dto.enabled, dto.cropMode, dto.choices ?? "");
                _appliedActive = LauncherModules.CanLoad(nameof(CardArtChoiceRuntime)) && CardArtChoice.Enabled;
                _appliedVersion = CardArtChoice.Version;
                if (changed || force)
                {
                    ScanCustomFiles(force: true);
                    InvalidateTextureCache();
                    if (!force) RedrawLiveCards();
                }
            }
            finally
            {
                _pullingSidecar = false;
            }
        }
        catch
        {
        }
    }

    private static void TryWriteSidecar()
    {
        try
        {
            string path = ResolveSidecarPath();
            if (string.IsNullOrEmpty(path)) return;
            EnsureDirectoryExistsSafe();
            long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            var dto = new CardArtSidecarDto
            {
                enabled = CardArtChoice.Enabled,
                cropMode = CardArtChoice.CropMode,
                choices = CardArtChoice.Text,
                updatedAt = nowMs,
            };
            string json = JsonUtility.ToJson(dto, true);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            _lastSidecarUpdatedAt = nowMs;
            _lastSidecarWriteTicks = File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch
        {
        }
    }

    private void OnDestroy()
    {
        InvalidateTextureCache();
        if (_instance == this) _instance = null;
        if (_appliedActive)
        {
            _appliedActive = false;
            RedrawLiveCards();
        }
    }

    /// <summary>Registers an <c>ImageSfw</c> alias so custom overrides apply in both normal and angel modes.</summary>
    internal static void RegisterCardAlias(string canonicalKey, string sfwKey)
    {
        string c = CardArtChoicePolicy.CanonicalKey(canonicalKey);
        string s = CardArtChoicePolicy.CanonicalKey(sfwKey);
        if (string.IsNullOrEmpty(c) || string.IsNullOrEmpty(s) || string.Equals(c, s, StringComparison.OrdinalIgnoreCase)) return;
        lock (Sync)
        {
            SfwToCanonical[s] = c;
        }
    }

    internal static void InvalidateDirectoryCache()
    {
        lock (Sync)
        {
            _cachedDir = "";
            _cachedDirHasContent = false;
            _lastDirResolveReal = -100d;
        }
    }

    private static bool HasCustomCardContent(string dir, int depth)
    {
        if (string.IsNullOrEmpty(dir) || depth > 2) return false;
        try
        {
            if (!Directory.Exists(dir)) return false;
            if (depth == 0 && File.Exists(Path.Combine(dir, SidecarFileName))) return true;
            string[] files = Directory.GetFiles(dir);
            if (files != null)
            {
                for (int i = 0; i < files.Length; i++)
                {
                    string ext = Path.GetExtension(files[i]);
                    if (string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            if (depth >= 2) return false;
            string[] subdirs = Directory.GetDirectories(dir);
            if (subdirs != null)
            {
                for (int i = 0; i < subdirs.Length; i++)
                {
                    string name = Path.GetFileName(subdirs[i]);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                    if (HasCustomCardContent(subdirs[i], depth + 1)) return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static void AddUniqueCandidate(List<string> candidates, string raw)
    {
        if (string.IsNullOrEmpty(raw)) return;
        string norm = raw.Replace('\\', '/').TrimEnd('/');
        if (string.IsNullOrEmpty(norm)) return;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (string.Equals(candidates[i], norm, StringComparison.Ordinal)) return;
        }
        candidates.Add(norm);
    }

    /// <summary>Resolves the platform custom card image directory (<c>xingshu/custom_cards</c>).</summary>
    internal static string ResolveCustomCardsDirectory(bool forceRefresh = false)
    {
        double nowReal = ThinkingClock.RealSeconds();
        lock (Sync)
        {
            if (!forceRefresh && !string.IsNullOrEmpty(_cachedDir))
            {
                if (_cachedDirHasContent || (nowReal - _lastDirResolveReal) < 3.0d)
                {
                    return _cachedDir;
                }
            }
        }

        try
        {
            if (XingShuMobileUIHelper.IsMobile)
            {
                var candidates = new List<string>(4);
                string persistent = Application.persistentDataPath ?? "";
                if (!string.IsNullOrEmpty(persistent))
                {
                    AddUniqueCandidate(candidates, Path.Combine(Path.Combine(persistent, "xingshu"), FolderName));
                }
                try
                {
                    string pkg = Application.identifier;
                    if (!string.IsNullOrEmpty(pkg)
                        && pkg.IndexOf('/') < 0
                        && pkg.IndexOf('\\') < 0
                        && !pkg.Contains(".."))
                    {
                        AddUniqueCandidate(candidates, "/storage/emulated/0/Android/data/" + pkg + "/files/xingshu/" + FolderName);
                        AddUniqueCandidate(candidates, "/sdcard/Android/data/" + pkg + "/files/xingshu/" + FolderName);
                    }
                }
                catch { }

                string chosen = "";
                bool hasContent = false;
                string firstExisting = "";
                for (int i = 0; i < candidates.Count; i++)
                {
                    string cand = candidates[i];
                    bool exists = false;
                    try { exists = Directory.Exists(cand); } catch { }
                    if (!exists) continue;
                    if (string.IsNullOrEmpty(firstExisting)) firstExisting = cand;
                    if (HasCustomCardContent(cand, 0))
                    {
                        chosen = cand;
                        hasContent = true;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(chosen))
                {
                    chosen = !string.IsNullOrEmpty(firstExisting)
                        ? firstExisting
                        : (candidates.Count > 0 ? candidates[0] : "");
                }

                lock (Sync)
                {
                    _cachedDir = chosen;
                    _cachedDirHasContent = hasContent;
                    _lastDirResolveReal = nowReal;
                }
                return chosen;
            }
            else
            {
                string dataPath = Application.dataPath ?? "";
                string root = !string.IsNullOrEmpty(dataPath)
                    ? Path.GetDirectoryName(dataPath.TrimEnd('/', '\\'))
                    : "";
                if (!string.IsNullOrEmpty(root))
                {
                    string dir = Path.Combine(Path.Combine(root, "xingshu"), FolderName).Replace('\\', '/');
                    lock (Sync)
                    {
                        _cachedDir = dir;
                        _cachedDirHasContent = true;
                        _lastDirResolveReal = nowReal;
                    }
                    return dir;
                }
            }
        }
        catch
        {
        }
        return "";
    }

    internal static void EnsureDirectoryExistsSafe()
    {
        try
        {
            string dir = ResolveCustomCardsDirectory();
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
        catch
        {
        }
    }

    internal static string OpenCustomCardsFolder()
    {
        string dir = ResolveCustomCardsDirectory();
        if (string.IsNullOrEmpty(dir)) return "未能定位素材文件夹";
        if (!DesktopFolderOpener.TryOpenFolder(dir, out string err))
        {
            return "打开目录失败：" + (string.IsNullOrEmpty(err) ? "未知错误" : err);
        }
        return "已打开素材文件夹";
    }

    /// <summary>Scans <c>xingshu/custom_cards</c> (including up to 2 levels of subfolders) for PNG/JPG images.</summary>
    internal static List<string> ScanCustomFiles(bool force = false)
    {
        double now = ThinkingClock.RealSeconds();
        lock (Sync)
        {
            if (!force && now - _lastScanReal < 2.0d && _lastScanReal >= 0d)
                return new List<string>(DiscoveredFiles);
            _lastScanReal = now;
        }

        var found = new List<string>();
        try
        {
            string dir = ResolveCustomCardsDirectory(forceRefresh: force);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                string rootFull = Path.GetFullPath(dir).TrimEnd('\\', '/');
                CollectImages(rootFull, rootFull, 0, found);
                found.Sort(StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex)
        {
            XingShuRuntimeHost.LogLifecycle("[XingShu CardArtChoice] ScanCustomFiles failed: " + ex.Message);
        }

        lock (Sync)
        {
            bool changed = found.Count != DiscoveredFiles.Count;
            if (!changed)
            {
                for (int i = 0; i < found.Count; i++)
                {
                    if (!string.Equals(found[i], DiscoveredFiles[i], StringComparison.Ordinal))
                    {
                        changed = true;
                        break;
                    }
                }
            }
            if (changed || force)
            {
                DiscoveredFiles.Clear();
                DiscoveredFiles.AddRange(found);
                _fileScanVersion++;
                if (force) InvalidateTextureCacheLocked();
            }
            return new List<string>(DiscoveredFiles);
        }
    }

    private static void CollectImages(string rootFull, string currentDir, int depth, List<string> output)
    {
        if (depth > 2 || output.Count >= 500) return;
        string[] files;
        try { files = Directory.GetFiles(currentDir); }
        catch { return; }

        for (int i = 0; i < files.Length && output.Count < 500; i++)
        {
            string ext = Path.GetExtension(files[i]);
            if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string full = Path.GetFullPath(files[i]);
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
            string rel = full.Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/');
            string safe = CardArtChoicePolicy.SanitizeRelativeFile(rel);
            if (!string.IsNullOrEmpty(safe)) output.Add(safe);
        }

        if (depth >= 2) return;
        string[] subdirs;
        try { subdirs = Directory.GetDirectories(currentDir); }
        catch { return; }

        Array.Sort(subdirs, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < subdirs.Length && output.Count < 500; i++)
        {
            string folderName = Path.GetFileName(subdirs[i]);
            if (string.IsNullOrEmpty(folderName) || folderName.StartsWith(".", StringComparison.Ordinal)) continue;
            CollectImages(rootFull, subdirs[i], depth + 1, output);
        }
    }

    internal static string ResolveAbsoluteFile(string relativeFile)
    {
        string safe = CardArtChoicePolicy.SanitizeRelativeFile(relativeFile);
        if (string.IsNullOrEmpty(safe)) return "";
        string dir = ResolveCustomCardsDirectory();
        if (string.IsNullOrEmpty(dir)) return "";
        try
        {
            string rootFull = Path.GetFullPath(dir).TrimEnd('\\', '/');
            string candidate = Path.GetFullPath(Path.Combine(rootFull, safe.Replace('/', Path.DirectorySeparatorChar)));
            if (!candidate.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(candidate, rootFull, StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }
            return candidate;
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// Resolves a FairyGUI / HandCard URL against the player's per-card custom art overrides.
    /// Sets <paramref name="forceVanilla"/> to <c>true</c> when this card is explicitly pinned to vanilla
    /// so downstream <c>modimg</c> packs are bypassed cleanly.
    /// </summary>
    public static NTexture TryResolve(string url, out bool forceVanilla)
    {
        forceVanilla = false;
        if (string.IsNullOrEmpty(url)) return null;
        if (url.StartsWith("ui://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            if (!LauncherModules.CanLoad(nameof(CardArtChoiceRuntime)) || !CardArtChoice.Enabled)
                return null;

            string key = CardArtChoicePolicy.CanonicalKey(url);
            if (string.IsNullOrEmpty(key)) return null;

            string lookupKey = key;
            lock (Sync)
            {
                if (SfwToCanonical.TryGetValue(key, out string mapped))
                    lookupKey = mapped;
            }

            CardArtEntry entry = CardArtChoice.Choices.Of(lookupKey);
            if (entry.Mode == CardArtChoicePolicy.Follow && !string.Equals(lookupKey, key, StringComparison.OrdinalIgnoreCase))
                entry = CardArtChoice.Choices.Of(key);

            if (entry.Mode == CardArtChoicePolicy.Follow) return null;
            if (entry.Mode == CardArtChoicePolicy.Vanilla)
            {
                forceVanilla = true;
                return null;
            }

            string fullPath = ResolveAbsoluteFile(entry.File);
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;

            int crop = CardArtChoicePolicy.EffectiveCrop(entry.Crop, CardArtChoice.CropMode);
            long writeTicks = File.GetLastWriteTimeUtc(fullPath).Ticks;

            lock (Sync)
            {
                if (RuntimeCache.TryGetValue(url, out CachedTexture cached)
                    && cached.Texture != null
                    && !cached.Texture.disposed
                    && cached.Texture.nativeTexture != null
                    && string.Equals(cached.Texture.nativeTexture.name, url, StringComparison.Ordinal)
                    && string.Equals(cached.FilePath, fullPath, StringComparison.OrdinalIgnoreCase)
                    && cached.WriteTicks == writeTicks
                    && cached.CropMode == crop)
                {
                    return cached.Texture;
                }
            }

            NTexture built = LoadNormalizedTexture(fullPath, url, crop, MaxRuntimeSide);
            if (built == null) return null;

            lock (Sync)
            {
                if (RuntimeCache.TryGetValue(url, out CachedTexture old) && old.Texture != null && !old.Texture.disposed)
                {
                    DisposeOwnedNTexture(old.Texture);
                }
                RuntimeCache[url] = new CachedTexture
                {
                    FilePath = fullPath,
                    WriteTicks = writeTicks,
                    CropMode = crop,
                    Texture = built,
                };
            }
            return built;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Loads a preview texture for the in-game Center visual picker (released by <see cref="CenterArt"/>).</summary>
    internal static NTexture LoadPreviewTexture(string relativeFile, int cropMode, bool thumbnail)
    {
        string fullPath = ResolveAbsoluteFile(relativeFile);
        if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
        int effectiveCrop = CardArtChoicePolicy.EffectiveCrop(cropMode, CardArtChoice.CropMode);
        return LoadNormalizedTexture(fullPath, "cardfile:" + relativeFile, effectiveCrop, thumbnail ? MaxThumbSide : MaxRuntimeSide);
    }

    internal static void InvalidateTextureCache()
    {
        lock (Sync)
        {
            InvalidateTextureCacheLocked();
        }
        try { CenterArt.ForgetCustomCardCache(); } catch { }
    }

    private static void InvalidateTextureCacheLocked()
    {
        foreach (CachedTexture item in RuntimeCache.Values)
        {
            if (item?.Texture != null) DisposeOwnedNTexture(item.Texture);
        }
        RuntimeCache.Clear();
    }

    private static void DisposeOwnedNTexture(NTexture nt)
    {
        try
        {
            Texture native = nt.nativeTexture;
            if (!nt.disposed) nt.Dispose();
            if (native != null) UnityEngine.Object.Destroy(native);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Decodes a PNG/JPG file and normalizes it into a crisp square <see cref="NTexture"/> according to <paramref name="cropMode"/>.
    /// Zero RenderTexture usage so colors remain exact on Windows D3D11 and Android GLES/Vulkan.
    /// </summary>
    private static NTexture LoadNormalizedTexture(string fullPath, string textureName, int cropMode, int maxSide)
    {
        byte[] bytes = File.ReadAllBytes(fullPath);
        if (bytes == null || bytes.Length < 16) return null;

        Texture2D raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(raw, bytes, false))
        {
            UnityEngine.Object.Destroy(raw);
            return null;
        }

        Texture2D finalTex = raw;
        if (raw.width != raw.height || raw.width > maxSide)
        {
            Texture2D resampled = ResampleSquare(raw, cropMode, maxSide);
            UnityEngine.Object.Destroy(raw);
            if (resampled == null) return null;
            finalTex = resampled;
        }

        // FairyGUI.GLoader.onExternalLoadSuccess rejects any NTexture whose nativeTexture.name != url.
        finalTex.name = textureName;
        finalTex.wrapMode = TextureWrapMode.Clamp;
        finalTex.filterMode = FilterMode.Bilinear;

        var nt = new NTexture(finalTex);
        nt.destroyMethod = DestroyMethod.None;
        nt.AddRef();
        return nt;
    }

    private static Texture2D ResampleSquare(Texture2D src, int cropMode, int maxSide)
    {
        int srcW = src.width, srcH = src.height;
        Color32[] srcPixels = src.GetPixels32();
        if (srcPixels == null || srcPixels.Length < srcW * srcH) return null;

        CardArtChoicePolicy.ComputeSquareResample(
            srcW, srcH, cropMode, maxSide,
            out int outSide, out int cropX, out int cropY, out int cropW, out int cropH,
            out int dstX, out int dstY, out int dstW, out int dstH);

        var dstPixels = new Color32[outSide * outSide];
        float scaleX = (float)cropW / Math.Max(1, dstW);
        float scaleY = (float)cropH / Math.Max(1, dstH);

        for (int y = 0; y < dstH; y++)
        {
            float fy = cropY + (y + 0.5f) * scaleY - 0.5f;
            int y0 = Mathf.Clamp((int)Mathf.Floor(fy), 0, srcH - 1);
            int y1 = Mathf.Min(y0 + 1, srcH - 1);
            float ty = Mathf.Clamp01(fy - y0);
            int row0 = y0 * srcW;
            int row1 = y1 * srcW;
            int dstRow = (dstY + y) * outSide + dstX;

            for (int x = 0; x < dstW; x++)
            {
                float fx = cropX + (x + 0.5f) * scaleX - 0.5f;
                int x0 = Mathf.Clamp((int)Mathf.Floor(fx), 0, srcW - 1);
                int x1 = Mathf.Min(x0 + 1, srcW - 1);
                float tx = Mathf.Clamp01(fx - x0);

                Color32 c00 = srcPixels[row0 + x0];
                Color32 c10 = srcPixels[row0 + x1];
                Color32 c01 = srcPixels[row1 + x0];
                Color32 c11 = srcPixels[row1 + x1];

                float invTx = 1f - tx;
                float invTy = 1f - ty;
                float w00 = invTx * invTy;
                float w10 = tx * invTy;
                float w01 = invTx * ty;
                float w11 = tx * ty;

                dstPixels[dstRow + x] = new Color32(
                    (byte)(c00.r * w00 + c10.r * w10 + c01.r * w01 + c11.r * w11 + 0.5f),
                    (byte)(c00.g * w00 + c10.g * w10 + c01.g * w01 + c11.g * w11 + 0.5f),
                    (byte)(c00.b * w00 + c10.b * w10 + c01.b * w01 + c11.b * w11 + 0.5f),
                    (byte)(c00.a * w00 + c10.a * w10 + c01.a * w01 + c11.a * w11 + 0.5f));
            }
        }

        Texture2D dst = new Texture2D(outSide, outSide, TextureFormat.RGBA32, false);
        dst.SetPixels32(dstPixels);
        dst.Apply(false, false);
        return dst;
    }

    /// <summary>
    /// Refreshes visible FairyGUI card loaders (in-match hand, shop, gallery) and teammate hand overlays immediately.
    /// </summary>
    internal static void RedrawLiveCards()
    {
        RedrawLiveCards(includeModImg: false);
    }

    internal static void RedrawLiveCards(bool includeModImg)
    {
        try
        {
            GRoot root = GRoot.inst;
            if (root != null)
            {
                var stack = new Stack<GObject>(64);
                stack.Push(root);
                int visited = 0;
                while (stack.Count > 0 && visited < 4096)
                {
                    visited++;
                    GObject current = stack.Pop();
                    if (current == null || current.isDisposed) continue;
                    if (current is GLoader loader)
                    {
                        string u = loader.url;
                        if (!string.IsNullOrEmpty(u)
                            && !u.StartsWith("ui://", StringComparison.OrdinalIgnoreCase)
                            && !u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                            && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            bool shouldRedraw = CardArtChoicePolicy.IsCardOrEventKey(u)
                                || (includeModImg && (
                                    u.IndexOf("UT_MapEvent_", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ModImgTextureLoader.HasLooseFile(u)
                                    || ModImgTextureLoader.WasRecentlyResolved(u)));
                            if (shouldRedraw)
                            {
                                loader.url = "";
                                loader.url = u;
                            }
                        }
                        continue;
                    }
                    if (current is GComponent comp)
                    {
                        int count = comp.numChildren;
                        for (int i = 0; i < count; i++)
                        {
                            GObject child = comp.GetChildAt(i);
                            if (child != null && !child.isDisposed) stack.Push(child);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            XingShuRuntimeHost.LogLifecycle("[XingShu CardArtChoice] RedrawLiveCards FairyGUI walk error: " + ex.Message);
        }

        try
        {
            HandCardDisplayManager.OverlayRenderDirty = true;
            HandCardDisplayManager.MarkOverlayDirty("CardArtChoiceChanged");
            HandCardDisplayManager.RefreshAllWidgets();
        }
        catch
        {
        }
    }
}
