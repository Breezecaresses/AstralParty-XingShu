using System;
using System.Collections.Generic;
using System.IO;
using FairyGUI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Resolves FairyGUI external card/portrait URLs against loose PNG/JPG textures in the configured MODIMG folder.
    /// Exposed publicly so injected hooks inside AstralParty.Runtime can resolve textures without reflection or access faults.
    /// </summary>
    public static class ModImgTextureLoader
    {
        private const int MaxScanDepth = 2;
        private const int MaxIndexedFiles = 4096;
        private const double StatCheckIntervalSeconds = 3.0d;
        private const double StatusWriteIntervalSeconds = 5.0d;
        private const double ErrorLogIntervalSeconds = 30.0d;

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, string> FileIndex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, NTexture> TextureCache = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        private static readonly HashSet<string> ResolvedUrls = new HashSet<string>(StringComparer.Ordinal);

        private static bool _indexInitialized;
        private static string _indexedDir = "";
        private static long _indexedDirWriteTicks = -1;
        private static int _indexedFileCount = -1;
        private static long _indexedMaxFileWriteTicks = -1;
        private static long _indexedTotalBytes = -1;
        private static double _lastStatCheckReal = -100d;
        private static string _cachedResolvedDir = "";
        private static double _lastDirResolveReal = -100d;
        private static int _hitCount;
        private static string _lastMatchedKey = "";
        private static string _lastAttemptedUrl = "";
        private static string _lastError = "";
        private static double _lastErrorLogReal = -100d;
        private static double _lastStatusWriteReal = -100d;
        private static bool _recordedGateOffStatus;

        public static void InvalidateCache()
        {
            lock (Sync)
            {
                _indexInitialized = false;
                _indexedDir = "";
                _indexedDirWriteTicks = -1;
                _indexedFileCount = -1;
                _indexedMaxFileWriteTicks = -1;
                _indexedTotalBytes = -1;
                _lastStatCheckReal = -100d;
                _cachedResolvedDir = "";
                _lastDirResolveReal = -100d;
                _recordedGateOffStatus = false;
                TextureCache.Clear();
                FileIndex.Clear();
            }
            DynamicCardVideoManager.InvalidateCache();
        }

        internal static bool WasRecentlyResolved(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            lock (Sync)
            {
                return ResolvedUrls.Contains(url);
            }
        }

        /// <summary>
        /// Forces a fresh directory resolution and bounded recursive file-signature check after the app regains focus
        /// on mobile. Returns <c>true</c> if the active <c>modimg</c> directory or its indexed image files changed.
        /// </summary>
        internal static bool RefreshAfterFocus()
        {
            try
            {
                if (!LauncherModules.CanLoad("StaticPortraitGUI") || !StaticPortraitGUI.IsEnabled)
                {
                    return false;
                }
                string modImgDir = ResolveModImgDirectory(forceRefresh: true);
                if (string.IsNullOrEmpty(modImgDir))
                {
                    return false;
                }
                lock (Sync)
                {
                    EnsureIndexLocked(modImgDir, force: true, out bool changed);
                    return changed;
                }
            }
            catch (Exception ex)
            {
                lock (Sync)
                {
                    ReportErrorLocked("RefreshAfterFocus", ex);
                }
                return false;
            }
        }

        public static NTexture TryResolveForLoader(GLoader loader, string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                DynamicCardVideoManager.ClearLoader(loader);
                return null;
            }
            if (url.StartsWith("ui://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                DynamicCardVideoManager.ClearLoader(loader);
                return null;
            }

            NTexture cardArtTex = CardArtChoiceRuntime.TryResolve(url, out bool forceVanillaCard);
            if (cardArtTex != null)
            {
                DynamicCardVideoManager.ClearLoader(loader);
                lock (Sync)
                {
                    _hitCount++;
                    _lastAttemptedUrl = url;
                    _lastMatchedKey = "cardart:" + url;
                }
                return cardArtTex;
            }
            if (forceVanillaCard)
            {
                DynamicCardVideoManager.ClearLoader(loader);
                return null;
            }

            if (loader != null)
            {
                NTexture skinTex = XingShuRuntime.SkinEngine.XingShuSkinRuntime.TryResolveUiTexture(loader, url);
                if (skinTex != null)
                {
                    lock (Sync)
                    {
                        _hitCount++;
                        _lastAttemptedUrl = url;
                        _lastMatchedKey = "skin:" + url;
                    }
                    return skinTex;
                }

                NTexture dynamicTex = DynamicCardVideoManager.TryResolve(loader, url);
                if (dynamicTex != null)
                {
                    lock (Sync)
                    {
                        _hitCount++;
                        _lastAttemptedUrl = url;
                        _lastMatchedKey = "dynamic:" + url;
                    }
                    return dynamicTex;
                }
            }
            else
            {
                DynamicCardVideoManager.ClearLoader(null);
            }

            return TryResolve(url);
        }

        public static NTexture TryResolve(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }
            if (url.StartsWith("ui://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                NTexture cardArtTex = CardArtChoiceRuntime.TryResolve(url, out bool forceVanillaCard);
                if (cardArtTex != null)
                {
                    lock (Sync)
                    {
                        _hitCount++;
                        _lastAttemptedUrl = url;
                        _lastMatchedKey = "cardart:" + url;
                    }
                    return cardArtTex;
                }
                if (forceVanillaCard)
                {
                    return null;
                }

                bool canLoad = LauncherModules.CanLoad("StaticPortraitGUI");
                bool isEnabled = StaticPortraitGUI.IsEnabled;
                if (!canLoad || !isEnabled)
                {
                    lock (Sync)
                    {
                        if (!_recordedGateOffStatus)
                        {
                            _recordedGateOffStatus = true;
                            MaybeWriteStatusLocked(_cachedResolvedDir, force: true);
                        }
                    }
                    return null;
                }

                NTexture skinTex = XingShuRuntime.SkinEngine.XingShuSkinRuntime.TryResolveUiTexture(null, url);
                if (skinTex != null)
                {
                    lock (Sync)
                    {
                        _hitCount++;
                        _lastAttemptedUrl = url;
                        _lastMatchedKey = "skin:" + url;
                        if (ResolvedUrls.Count < 1024) ResolvedUrls.Add(url);
                    }
                    return skinTex;
                }

                lock (Sync)
                {
                    _lastAttemptedUrl = url;
                }

                string modImgDir = ResolveModImgDirectory(forceRefresh: false);
                if (string.IsNullOrEmpty(modImgDir))
                {
                    return null;
                }

                lock (Sync)
                {
                    EnsureIndexLocked(modImgDir, force: false, out _);

                    NTexture existing;
                    if (TextureCache.TryGetValue(url, out existing))
                    {
                        if (existing != null && !existing.disposed && existing.nativeTexture != null)
                        {
                            if (string.Equals(existing.nativeTexture.name, url, StringComparison.Ordinal))
                            {
                                _hitCount++;
                                _lastMatchedKey = url;
                                if (ResolvedUrls.Count < 1024) ResolvedUrls.Add(url);
                                MaybeWriteStatusLocked(modImgDir, force: false);
                                return existing;
                            }
                        }
                        TextureCache.Remove(url);
                    }

                    string filePath = LookupFilePathLocked(url);
                    if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                    {
                        return null;
                    }

                    byte[] bytes = File.ReadAllBytes(filePath);
                    if (bytes == null || bytes.Length < 16)
                    {
                        ReportErrorLocked("EmptyOrTruncatedFile(" + Path.GetFileName(filePath) + ")", null);
                        MaybeWriteStatusLocked(modImgDir, force: false);
                        return null;
                    }

                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(tex, bytes, false))
                    {
                        UnityEngine.Object.Destroy(tex);
                        ReportErrorLocked("ImageConversion.LoadImage failed(" + Path.GetFileName(filePath) + ", bytes=" + bytes.Length + ")", null);
                        MaybeWriteStatusLocked(modImgDir, force: false);
                        return null;
                    }

                    // FairyGUI.GLoader.onExternalLoadSuccess rejects any NTexture whose nativeTexture.name != url.
                    tex.name = url;
                    tex.wrapMode = TextureWrapMode.Clamp;

                    NTexture nt = new NTexture(tex);
                    nt.destroyMethod = DestroyMethod.None;
                    nt.AddRef();
                    TextureCache[url] = nt;

                    _hitCount++;
                    _lastMatchedKey = url;
                    if (ResolvedUrls.Count < 1024) ResolvedUrls.Add(url);
                    MaybeWriteStatusLocked(modImgDir, force: _hitCount == 1);
                    return nt;
                }
            }
            catch (Exception ex)
            {
                lock (Sync)
                {
                    ReportErrorLocked("TryResolve(" + url + ")", ex);
                    MaybeWriteStatusLocked(_indexedDir, force: false);
                }
                return null;
            }
        }

        private static bool IsSupportedImageExtension(string ext)
        {
            return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasAnySupportedImage(string dir, int depth)
        {
            if (string.IsNullOrEmpty(dir) || depth > MaxScanDepth) return false;
            try
            {
                if (!Directory.Exists(dir)) return false;
                string[] files = Directory.GetFiles(dir);
                if (files != null)
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (IsSupportedImageExtension(Path.GetExtension(files[i])))
                        {
                            return true;
                        }
                    }
                }
                if (depth >= MaxScanDepth) return false;
                string[] subDirs = Directory.GetDirectories(dir);
                if (subDirs != null)
                {
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string name = Path.GetFileName(subDirs[i]);
                        if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                        if (HasAnySupportedImage(subDirs[i], depth + 1)) return true;
                    }
                }
            }
            catch (Exception ex)
            {
                lock (Sync)
                {
                    ReportErrorLocked("ProbeDir(" + dir + ")", ex);
                }
            }
            return false;
        }

        private static void AddUniqueNormalizedPath(List<string> candidates, string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return;
            string norm = rawPath.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrEmpty(norm)) return;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (string.Equals(candidates[i], norm, StringComparison.Ordinal))
                {
                    return;
                }
            }
            candidates.Add(norm);
        }

        private static string ResolveModImgDirectory(bool forceRefresh = false)
        {
            double nowReal = ThinkingClock.RealSeconds();
            lock (Sync)
            {
                if (!forceRefresh
                    && !string.IsNullOrEmpty(_cachedResolvedDir)
                    && (nowReal - _lastDirResolveReal) < StatCheckIntervalSeconds)
                {
                    return _cachedResolvedDir;
                }
            }

            string resolved = "";
            if (StaticPortraitGUI.Instance != null)
            {
                string rawInst = StaticPortraitGUI.Instance.ModImgPath ?? "";
                if (XingShuMobileUIHelper.IsMobile && (rawInst.Trim() == "../modimg" || rawInst.Trim() == "..\\modimg"))
                {
                    rawInst = "modimg";
                }
                resolved = StaticPortraitGUI.Instance.ResolvePathInternal(
                    rawInst,
                    XingShuMobileUIHelper.IsMobile ? "modimg" : StaticPortraitGUI.Instance.DefaultModImg
                );
            }
            else
            {
                string basePref = XingShuConfigService.GetString(
                    XingShuConfigKeys.StaticPortraitBasePath,
                    XingShuConfigKeys.StaticPortraitBasePathDefault
                );
                string modImgPref = XingShuConfigService.GetString(
                    XingShuConfigKeys.StaticPortraitModImg,
                    XingShuConfigKeys.StaticPortraitModImgDefault
                );
                string defaultModImg = XingShuMobileUIHelper.IsMobile ? "modimg" : "../modimg";
                string raw = string.IsNullOrEmpty(modImgPref) ? defaultModImg : modImgPref.Trim();
                if (XingShuMobileUIHelper.IsMobile && (raw == "../modimg" || raw == "..\\modimg"))
                {
                    raw = "modimg";
                }
                raw = raw.TrimEnd('/', '\\');

                if (StaticPortraitGUI.IsPathRootedSafe(raw))
                {
                    try
                    {
                        resolved = Path.GetFullPath(raw).Replace('\\', '/');
                    }
                    catch
                    {
                        resolved = raw.Replace('\\', '/');
                    }
                }
                else
                {
                    string effectiveBase = StaticPortraitGUI.GetEffectiveBasePath(basePref);
                    string trimmed = raw.TrimStart('/', '\\');
                    try
                    {
                        resolved = Path.GetFullPath(Path.Combine(effectiveBase, trimmed)).Replace('\\', '/');
                    }
                    catch
                    {
                        resolved = (effectiveBase + "/" + trimmed).Replace('\\', '/');
                    }
                }
            }

            if (XingShuMobileUIHelper.IsMobile)
            {
                var candidates = new List<string>(8);
                AddUniqueNormalizedPath(candidates, resolved);

                string persistent = "";
                try { persistent = Application.persistentDataPath ?? ""; } catch { }
                if (!string.IsNullOrEmpty(persistent))
                {
                    AddUniqueNormalizedPath(candidates, Path.Combine(persistent, "modimg"));
                    AddUniqueNormalizedPath(candidates, Path.Combine(persistent, "xingshu/modimg"));
                }

                try
                {
                    string pkg = Application.identifier;
                    if (!string.IsNullOrEmpty(pkg)
                        && pkg.IndexOf('/') < 0
                        && pkg.IndexOf('\\') < 0
                        && !pkg.Contains(".."))
                    {
                        AddUniqueNormalizedPath(candidates, "/storage/emulated/0/Android/data/" + pkg + "/files/modimg");
                        AddUniqueNormalizedPath(candidates, "/sdcard/Android/data/" + pkg + "/files/modimg");
                        AddUniqueNormalizedPath(candidates, "/storage/emulated/0/Android/data/" + pkg + "/files/xingshu/modimg");
                        AddUniqueNormalizedPath(candidates, "/sdcard/Android/data/" + pkg + "/files/xingshu/modimg");
                    }
                }
                catch { }

                string chosen = "";
                string firstExisting = "";
                for (int i = 0; i < candidates.Count; i++)
                {
                    string cand = candidates[i];
                    bool exists = false;
                    try { exists = Directory.Exists(cand); } catch { }
                    if (!exists) continue;
                    if (string.IsNullOrEmpty(firstExisting)) firstExisting = cand;
                    if (HasAnySupportedImage(cand, 0))
                    {
                        chosen = cand;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(chosen))
                {
                    resolved = chosen;
                }
                else if (!string.IsNullOrEmpty(firstExisting))
                {
                    resolved = firstExisting;
                }
                else if (!string.IsNullOrEmpty(persistent))
                {
                    resolved = Path.Combine(persistent, "modimg").Replace('\\', '/');
                }
            }

            lock (Sync)
            {
                _cachedResolvedDir = resolved ?? "";
                _lastDirResolveReal = nowReal;
            }
            return resolved;
        }

        private static void CollectImageFiles(string dir, int depth, List<string> output)
        {
            if (string.IsNullOrEmpty(dir) || depth > MaxScanDepth || output.Count >= MaxIndexedFiles)
            {
                return;
            }

            try
            {
                string[] files = Directory.GetFiles(dir);
                if (files != null && files.Length > 0)
                {
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < files.Length && output.Count < MaxIndexedFiles; i++)
                    {
                        if (IsSupportedImageExtension(Path.GetExtension(files[i])))
                        {
                            output.Add(files[i]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ReportErrorLocked("ScanFiles(" + dir + ")", ex);
            }

            if (depth >= MaxScanDepth || output.Count >= MaxIndexedFiles)
            {
                return;
            }

            try
            {
                string[] subDirs = Directory.GetDirectories(dir);
                if (subDirs != null && subDirs.Length > 0)
                {
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < subDirs.Length && output.Count < MaxIndexedFiles; i++)
                    {
                        string folderName = Path.GetFileName(subDirs[i]);
                        if (string.IsNullOrEmpty(folderName) || folderName.StartsWith(".", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        CollectImageFiles(subDirs[i], depth + 1, output);
                    }
                }
            }
            catch (Exception ex)
            {
                ReportErrorLocked("ScanDirs(" + dir + ")", ex);
            }
        }

        private static void EnsureIndexLocked(string modImgDir, bool force, out bool changed)
        {
            changed = false;
            double nowReal = ThinkingClock.RealSeconds();
            bool dirChanged = !string.Equals(_indexedDir, modImgDir, StringComparison.Ordinal);
            if (!force && _indexInitialized && !dirChanged && (nowReal - _lastStatCheckReal) < StatCheckIntervalSeconds)
            {
                return;
            }
            _lastStatCheckReal = nowReal;

            bool exists = false;
            long dirWriteTicks = -1;
            try
            {
                exists = Directory.Exists(modImgDir);
                if (exists) dirWriteTicks = Directory.GetLastWriteTimeUtc(modImgDir).Ticks;
            }
            catch (Exception ex)
            {
                ReportErrorLocked("StatDir(" + modImgDir + ")", ex);
            }

            if (!exists)
            {
                bool hadFiles = FileIndex.Count > 0 || _indexedFileCount > 0;
                if (_indexInitialized && !dirChanged && _indexedDirWriteTicks == -1 && _indexedFileCount == 0)
                {
                    return;
                }
                _indexedDir = modImgDir;
                _indexedDirWriteTicks = -1;
                _indexedFileCount = 0;
                _indexedMaxFileWriteTicks = 0;
                _indexedTotalBytes = 0;
                _indexInitialized = true;
                FileIndex.Clear();
                TextureCache.Clear();
                changed = hadFiles;
                MaybeWriteStatusLocked(modImgDir, force: true);
                return;
            }

            var discovered = new List<string>(128);
            CollectImageFiles(modImgDir, 0, discovered);

            int fileCount = discovered.Count;
            long maxFileWriteTicks = 0;
            long totalBytes = 0;
            for (int i = 0; i < discovered.Count; i++)
            {
                try
                {
                    var fi = new FileInfo(discovered[i]);
                    long wt = fi.LastWriteTimeUtc.Ticks;
                    if (wt > maxFileWriteTicks) maxFileWriteTicks = wt;
                    totalBytes += fi.Length;
                }
                catch { }
            }

            if (_indexInitialized
                && !dirChanged
                && dirWriteTicks == _indexedDirWriteTicks
                && fileCount == _indexedFileCount
                && maxFileWriteTicks == _indexedMaxFileWriteTicks
                && totalBytes == _indexedTotalBytes)
            {
                return;
            }

            bool wasInitialized = _indexInitialized;
            int prevCount = FileIndex.Count;
            _indexedDir = modImgDir;
            _indexedDirWriteTicks = dirWriteTicks;
            _indexedFileCount = fileCount;
            _indexedMaxFileWriteTicks = maxFileWriteTicks;
            _indexedTotalBytes = totalBytes;
            _indexInitialized = true;
            FileIndex.Clear();
            TextureCache.Clear();

            for (int i = 0; i < discovered.Count; i++)
            {
                string path = discovered[i];
                string stem = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(stem) && !FileIndex.ContainsKey(stem))
                {
                    FileIndex[stem] = path;
                }
            }

            changed = wasInitialized || FileIndex.Count > 0 || prevCount != FileIndex.Count;
            MaybeWriteStatusLocked(modImgDir, force: true);
        }

        private static string LookupFilePathLocked(string url)
        {
            if (FileIndex.Count == 0)
            {
                return null;
            }

            string clean = url.Replace('\\', '/');
            int queryIdx = clean.IndexOfAny(new[] { '?', '#' });
            if (queryIdx >= 0)
            {
                clean = clean.Substring(0, queryIdx);
            }
            int slashIdx = clean.LastIndexOf('/');
            if (slashIdx >= 0)
            {
                clean = clean.Substring(slashIdx + 1);
            }

            string stem = Path.GetFileNameWithoutExtension(clean);
            if (string.IsNullOrEmpty(stem))
            {
                stem = clean;
            }
            if (string.IsNullOrEmpty(stem))
            {
                return null;
            }

            string match;
            if (FileIndex.TryGetValue(stem, out match))
            {
                return match;
            }
            if (stem.EndsWith("_sfw", StringComparison.OrdinalIgnoreCase))
            {
                string baseStem = stem.Substring(0, stem.Length - 4);
                if (FileIndex.TryGetValue(baseStem, out match))
                {
                    return match;
                }
            }
            return null;
        }

        internal static bool HasLooseFile(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            try
            {
                if (!LauncherModules.CanLoad("StaticPortraitGUI") || !StaticPortraitGUI.IsEnabled) return false;
                string modImgDir = ResolveModImgDirectory(forceRefresh: false);
                if (string.IsNullOrEmpty(modImgDir)) return false;
                lock (Sync)
                {
                    EnsureIndexLocked(modImgDir, force: false, out _);
                    string path = LookupFilePathLocked(url);
                    return !string.IsNullOrEmpty(path) && File.Exists(path);
                }
            }
            catch (Exception ex)
            {
                lock (Sync)
                {
                    ReportErrorLocked("HasLooseFile(" + url + ")", ex);
                }
                return false;
            }
        }

        private static void ReportErrorLocked(string context, Exception ex)
        {
            string msg = ex != null ? (ex.GetType().Name + ": " + ex.Message) : "";
            _lastError = string.IsNullOrEmpty(msg) ? context : (context + ": " + msg);
            double nowReal = ThinkingClock.RealSeconds();
            if ((nowReal - _lastErrorLogReal) < ErrorLogIntervalSeconds)
            {
                return;
            }
            _lastErrorLogReal = nowReal;
            try
            {
                XingShuRuntimeHost.LogLifecycle("[XingShu ModImg] " + _lastError);
            }
            catch
            {
            }
        }

        private static void MaybeWriteStatusLocked(string modImgDir, bool force)
        {
            double nowReal = ThinkingClock.RealSeconds();
            if (!force && (nowReal - _lastStatusWriteReal) < StatusWriteIntervalSeconds)
            {
                return;
            }
            _lastStatusWriteReal = nowReal;
            try
            {
                string baseRoot = StaticPortraitGUI.GetEffectiveBasePath("");
                if ((string.IsNullOrEmpty(baseRoot) || !Directory.Exists(baseRoot)) && XingShuMobileUIHelper.IsMobile)
                {
                    try { baseRoot = Application.persistentDataPath ?? ""; } catch { }
                }
                if (string.IsNullOrEmpty(baseRoot) || !Directory.Exists(baseRoot))
                {
                    return;
                }
                bool canLoad = false;
                bool enabled = false;
                try
                {
                    canLoad = LauncherModules.CanLoad("StaticPortraitGUI");
                    enabled = StaticPortraitGUI.IsEnabled;
                }
                catch { }

                string statusPath = Path.Combine(baseRoot, "xingshu_modimg_status.txt");
                string content = "canLoad=" + (canLoad ? "true" : "false")
                    + "\nenabled=" + (enabled ? "true" : "false")
                    + "\nresolvedDir=" + (modImgDir ?? "")
                    + "\nindexedCount=" + FileIndex.Count
                    + "\nindexed=" + FileIndex.Count
                    + "\nhits=" + _hitCount
                    + "\nlast=" + (_lastMatchedKey ?? "")
                    + "\nlast_url=" + (_lastAttemptedUrl ?? "")
                    + "\ndir=" + (modImgDir ?? "")
                    + "\nlastError=" + (_lastError ?? "")
                    + "\nutc=" + DateTime.UtcNow.ToString("o") + "\n";
                File.WriteAllText(statusPath, content);
            }
            catch
            {
            }
        }
    }
}
