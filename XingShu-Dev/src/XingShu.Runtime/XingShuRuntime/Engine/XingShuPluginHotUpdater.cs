using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Runtime;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// In-game Workshop plugin catalog client + live hot-updater driven on the Unity main thread via <see cref="Tick"/>.
    /// Delegates pure staging, ZIP validation, pruning, and catalog parsing to <see cref="XingShuPluginHotUpdaterCore"/>.
    /// </summary>
    public static class XingShuPluginHotUpdater
    {
        public const string OfficialOrigin = "https://astralparty-xingshu.lanxichaxu.cn";
        private const string FallbackOrigin = "https://124.221.176.134";

        private enum RequestKind
        {
            None = 0,
            Catalog = 1,
            DownloadZip = 2,
        }

        private static readonly List<XingShuWorkshopPluginItem> CatalogItems = new List<XingShuWorkshopPluginItem>();
        private static UnityWebRequest _activeRequest;
        private static UnityWebRequest _reportRequest;
        private static RequestKind _activeKind;
        private static XingShuWorkshopPluginItem _installingItem;
        private static bool _usedFallbackOrigin;
        private static int _revision;

        public static string StatusMessage { get; private set; } = "点击「检查工坊插件」可在线安装或局内热更新外部插件。";
        public static bool IsBusy => _activeRequest != null;
        public static string ActiveInstallModId => _installingItem != null ? _installingItem.Id : string.Empty;
        public static float DownloadProgress => _activeRequest != null && _activeKind == RequestKind.DownloadZip ? Mathf.Clamp01(_activeRequest.downloadProgress) : 0f;
        public static int Revision => _revision;

        public static event Action StateChanged;

        public static XingShuWorkshopPluginItem[] GetCatalogSnapshot()
        {
            return CatalogItems.ToArray();
        }

        public static bool RefreshCatalog()
        {
            if (IsBusy) return false;
            _usedFallbackOrigin = false;
            StartCatalogRequest(OfficialOrigin);
            return true;
        }

        public static bool StartInstallOrUpdate(XingShuWorkshopPluginItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Id) || IsBusy) return false;
            _installingItem = item;
            _usedFallbackOrigin = false;
            StartDownloadRequest(OfficialOrigin, item);
            return true;
        }

        public static void Tick()
        {
            if (_reportRequest != null && _reportRequest.isDone)
            {
                try { _reportRequest.Dispose(); } catch { }
                _reportRequest = null;
            }

            if (_activeRequest == null || !_activeRequest.isDone) return;

            UnityWebRequest completed = _activeRequest;
            RequestKind kind = _activeKind;
            XingShuWorkshopPluginItem item = _installingItem;
            _activeRequest = null;
            _activeKind = RequestKind.None;

            try
            {
                bool failed = completed.result != UnityWebRequest.Result.Success
                    || completed.responseCode < 200
                    || completed.responseCode >= 300;

                if (failed)
                {
                    if (!_usedFallbackOrigin)
                    {
                        _usedFallbackOrigin = true;
                        if (kind == RequestKind.Catalog)
                        {
                            StartCatalogRequest(FallbackOrigin);
                            return;
                        }
                        if (kind == RequestKind.DownloadZip && item != null)
                        {
                            StartDownloadRequest(FallbackOrigin, item);
                            return;
                        }
                    }

                    string err = string.IsNullOrEmpty(completed.error)
                        ? ("HTTP " + completed.responseCode)
                        : completed.error;
                    _installingItem = null;
                    StatusMessage = (kind == RequestKind.Catalog ? "拉取工坊插件列表失败：" : "下载插件失败：") + err;
                    NotifyStateChanged();
                    return;
                }

                byte[] body = completed.downloadHandler != null ? completed.downloadHandler.data : null;
                if (kind == RequestKind.Catalog)
                {
                    HandleCatalogPayload(body);
                }
                else if (kind == RequestKind.DownloadZip && item != null)
                {
                    _installingItem = null;
                    HandleDownloadedPluginZip(item, body);
                }
            }
            catch (Exception ex)
            {
                _installingItem = null;
                StatusMessage = "处理工坊响应异常：" + ex.Message;
                XingShuRuntimeHost.LogLifecycle("[XingShuPluginHotUpdater] 异常: " + ex.Message);
                NotifyStateChanged();
            }
            finally
            {
                try { completed.Dispose(); } catch { }
            }
        }

        public static XingShuPluginRecord MatchInstalledRecord(XingShuWorkshopPluginItem item, XingShuPluginRecord[] installed)
        {
            if (item == null || installed == null || installed.Length == 0) return null;

            for (int i = 0; i < installed.Length; i++)
            {
                if (!string.IsNullOrEmpty(installed[i].WorkshopModId)
                    && string.Equals(installed[i].WorkshopModId, item.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return installed[i];
                }
            }

            string targetHint = BuildTargetHintBlob(item);
            for (int i = 0; i < installed.Length; i++)
            {
                string fileName = Path.GetFileName(installed[i].FilePath ?? string.Empty);
                string folderName = !string.IsNullOrEmpty(installed[i].PluginDirectory)
                    ? Path.GetFileName(installed[i].PluginDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                    : string.Empty;

                if (!string.IsNullOrEmpty(fileName) && targetHint.IndexOf(fileName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return installed[i];
                if (!string.IsNullOrEmpty(folderName) && folderName.Length >= 4 && targetHint.IndexOf(folderName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return installed[i];
            }

            string normSlug = NormalizeToken(string.IsNullOrEmpty(item.Slug) ? item.Id : item.Slug);
            if (normSlug.Length >= 4)
            {
                for (int i = 0; i < installed.Length; i++)
                {
                    string normId = NormalizeToken(installed[i].Id);
                    if (normId.IndexOf(normSlug, StringComparison.OrdinalIgnoreCase) >= 0)
                        return installed[i];
                }
            }

            return null;
        }

        private static void StartCatalogRequest(string origin)
        {
#if XINGSHU_ANDROID_PREVIEW
            string url = origin + "/api/workshop/mods?platform=ANDROID_CN&limit=100";
#else
            string url = origin + "/api/workshop/mods?limit=100";
#endif
            _activeKind = RequestKind.Catalog;
            _activeRequest = UnityWebRequest.Get(url);
            _activeRequest.timeout = 18;
            _activeRequest.SetRequestHeader("Cache-Control", "no-cache");
            _activeRequest.SendWebRequest();
            StatusMessage = "正在从星枢工坊拉取社区插件列表…";
            NotifyStateChanged();
        }

        private static void StartDownloadRequest(string origin, XingShuWorkshopPluginItem item)
        {
            string url = item.DownloadUrl;
            if (url.StartsWith("/", StringComparison.Ordinal))
                url = origin + url;
            _activeKind = RequestKind.DownloadZip;
            _activeRequest = UnityWebRequest.Get(url);
            _activeRequest.timeout = 120;
            _activeRequest.SendWebRequest();
            StatusMessage = $"正在下载 {item.Name} v{item.Version}…";
            NotifyStateChanged();
        }

        private static void HandleCatalogPayload(byte[] data)
        {
            string text = data != null ? Encoding.UTF8.GetString(data).TrimStart('\ufeff') : string.Empty;
#if XINGSHU_ANDROID_PREVIEW
            bool isAndroid = true;
#else
            bool isAndroid = false;
#endif
            List<XingShuWorkshopPluginItem> parsed = XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(text, isAndroid);
            CatalogItems.Clear();
            CatalogItems.AddRange(parsed);
            StatusMessage = parsed.Count > 0
                ? $"已同步星枢工坊：发现 {parsed.Count} 款可用外部插件。"
                : "已同步星枢工坊：暂无可直装的社区外部插件。";
            NotifyStateChanged();
        }

        private static void HandleDownloadedPluginZip(XingShuWorkshopPluginItem item, byte[] zipBytes)
        {
            string pluginsDir = XingShuPluginEngine.PluginsDirectory;
            string activeDll = XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(
                pluginsDir,
                zipBytes,
                item.Id,
                item.Name,
                item.Version,
                item.Sha256,
                out _);

            TryReportDownloadComplete(item.Id);

            try { if (File.Exists(activeDll + ".disabled")) File.Delete(activeDll + ".disabled"); } catch { }

            bool ok = XingShuPluginEngine.HotReloadPlugin(activeDll, forceRestart: true, out string reloadMsg);
            StatusMessage = ok
                ? $"{item.Name} v{item.Version}：{reloadMsg}"
                : $"{item.Name} 安装完成但激活异常：{reloadMsg}";
            NotifyStateChanged();
        }

        private static void TryReportDownloadComplete(string modId)
        {
            if (string.IsNullOrEmpty(modId) || _reportRequest != null) return;
            try
            {
                string origin = _usedFallbackOrigin ? FallbackOrigin : OfficialOrigin;
                string url = origin + "/api/workshop/mods/" + Uri.EscapeDataString(modId) + "/download-complete";
                _reportRequest = new UnityWebRequest(url, "POST");
                _reportRequest.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes("{}"));
                _reportRequest.downloadHandler = new DownloadHandlerBuffer();
                _reportRequest.SetRequestHeader("Content-Type", "application/json");
                _reportRequest.timeout = 8;
                _reportRequest.SendWebRequest();
            }
            catch { }
        }

        private static string BuildTargetHintBlob(XingShuWorkshopPluginItem item)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(item.TargetInfo)) sb.Append(item.TargetInfo).Append(' ');
            for (int i = 0; i < item.Targets.Count; i++) sb.Append(item.Targets[i]).Append(' ');
            return sb.ToString();
        }

        private static string NormalizeToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static void NotifyStateChanged()
        {
            _revision++;
            try { StateChanged?.Invoke(); } catch { }
        }
    }
}
