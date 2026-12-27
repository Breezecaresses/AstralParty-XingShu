using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Unity main-thread driver for Android in-game core update notification, streaming self-hot-update
    /// (zero Launcher / zero Shizuku / zero Root needed after initial install), and in-game official
    /// module toggles. Driven by <see cref="XingShuRuntimeHost.Update"/> under <c>XINGSHU_ANDROID_PREVIEW</c>.
    /// </summary>
    public static class AndroidCoreHotUpdater
    {
        private enum RequestKind
        {
            None = 0,
            Manifest = 1,
            DownloadCore = 2,
        }

        private static UnityWebRequest _activeRequest = null;
        private static RequestKind _activeKind = RequestKind.None;
#if XINGSHU_ANDROID_PREVIEW
        private static bool _usedFallback;
        private static bool _startupChecked;
        private static bool _startupRetryScheduled;
        private static float _startupRetryAt = -1f;
        private static bool _startupNotified;
        private static float _bootTime = -1f;
        private static string _stagingPath = string.Empty;
#endif
        private static AndroidCoreManifest _latestManifest = null;
        private static AndroidCoreEvaluation _lastEval = null;
        private static int _revision;

        public static AndroidCoreUpdateState State => _lastEval != null ? _lastEval.State : AndroidCoreUpdateState.Unknown;
        public static AndroidCoreManifest LatestManifest => _latestManifest;
        public static bool IsBusy => _activeRequest != null;
        public static bool IsDownloading => _activeRequest != null && _activeKind == RequestKind.DownloadCore;
        public static float DownloadProgress => IsDownloading ? Mathf.Clamp01(_activeRequest.downloadProgress) : 0f;
        public static bool HasUpdateAvailable => State == AndroidCoreUpdateState.UpdateAvailable;
        public static bool IsPendingRestart => State == AndroidCoreUpdateState.PendingRestart;
        public static string StatusMessage { get; private set; } = "点击「检查核心更新」可检测最新安卓运行时并局内一键热更（免启动器）。";
        public static int Revision => _revision;

        public static AndroidOfficialModuleSpec[] GetRemoteOfficialModules()
        {
            return _latestManifest != null ? _latestManifest.OfficialModules.ToArray() : Array.Empty<AndroidOfficialModuleSpec>();
        }

        public static void Tick()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (_bootTime < 0f) _bootTime = Time.unscaledTime;
            if (!_startupChecked && !IsBusy && Time.unscaledTime - _bootTime >= 3.5f)
            {
                _startupChecked = true;
                CheckNow(userInitiated: false);
            }
            else if (_startupRetryScheduled && !IsBusy && _latestManifest == null && Time.unscaledTime >= _startupRetryAt)
            {
                _startupRetryScheduled = false;
                CheckNow(userInitiated: false);
            }

            AndroidCoreUpdatePrompt.Tick();

            if (_activeRequest == null || !_activeRequest.isDone) return;

            UnityWebRequest completed = _activeRequest;
            RequestKind kind = _activeKind;
            _activeRequest = null;
            _activeKind = RequestKind.None;

            try
            {
                bool failed = completed.result != UnityWebRequest.Result.Success
                    || completed.responseCode < 200
                    || completed.responseCode >= 300;

                if (failed)
                {
                    if (!_usedFallback)
                    {
                        _usedFallback = true;
                        if (kind == RequestKind.Manifest)
                        {
                            StartManifestRequest(AndroidCoreHotUpdaterCore.FallbackManifestUrl);
                            return;
                        }
                        if (kind == RequestKind.DownloadCore && _latestManifest != null)
                        {
                            string fbUrl = AndroidCoreHotUpdaterCore.BuildFallbackCandidateUrl(_latestManifest.CandidateUrl);
                            if (!string.IsNullOrEmpty(fbUrl))
                            {
                                StartDownloadRequest(fbUrl);
                                return;
                            }
                        }
                    }

                    string err = string.IsNullOrEmpty(completed.error)
                        ? ("HTTP " + completed.responseCode)
                        : completed.error;
                    if (kind == RequestKind.DownloadCore) TryDeleteStaging();
                    if (kind == RequestKind.Manifest && _latestManifest == null && _startupRetryAt < 0f)
                    {
                        _startupRetryScheduled = true;
                        _startupRetryAt = Time.unscaledTime + 12f;
                    }
                    StatusMessage = (kind == RequestKind.Manifest ? "检查安卓核心更新失败：" : "下载安卓核心失败：") + err;
                    XingShuRuntimeHost.LogLifecycle("[AndroidCoreHotUpdater] " + StatusMessage);
                    BumpRevision();
                    return;
                }

                if (kind == RequestKind.Manifest)
                {
                    byte[] body = completed.downloadHandler != null ? completed.downloadHandler.data : null;
                    HandleManifestPayload(body);
                }
                else if (kind == RequestKind.DownloadCore)
                {
                    HandleDownloadedCore();
                }
            }
            catch (Exception ex)
            {
                if (kind == RequestKind.DownloadCore) TryDeleteStaging();
                StatusMessage = "处理安卓核心热更异常：" + ex.Message;
                XingShuRuntimeHost.LogLifecycle("[AndroidCoreHotUpdater] 异常: " + ex.Message);
                BumpRevision();
            }
            finally
            {
                try { completed.Dispose(); } catch { }
            }
#endif
        }

        public static bool CheckNow(bool userInitiated = true)
        {
#if XINGSHU_ANDROID_PREVIEW
            if (IsBusy) return false;
            _usedFallback = false;
            if (userInitiated)
            {
                StatusMessage = "正在检查最新安卓星枢核心…";
                BumpRevision();
            }
            StartManifestRequest(AndroidCoreHotUpdaterCore.OfficialManifestUrl);
            return true;
#else
            return false;
#endif
        }

        public static bool StartHotUpdate()
        {
#if XINGSHU_ANDROID_PREVIEW
            if (IsBusy) return false;
            if (_latestManifest == null)
            {
                CheckNow(userInitiated: true);
                return false;
            }
            string filesRoot = ResolveAndroidFilesRoot();
            _lastEval = AndroidCoreHotUpdaterCore.EvaluateLocalState(filesRoot, XingShuRuntimeHost.RuntimeVersion, _latestManifest);
            if (_lastEval.State != AndroidCoreUpdateState.UpdateAvailable)
            {
                StatusMessage = _lastEval.Summary;
                BumpRevision();
                return false;
            }
            _usedFallback = false;
            StartDownloadRequest(_latestManifest.CandidateUrl);
            return true;
#else
            return false;
#endif
        }

        public static bool ToggleOfficialModuleInGame(string moduleId, bool enabled, out string message)
        {
            string pluginsDir = ResolvePluginsDir();
            bool ok = AndroidCoreHotUpdaterCore.SetOfficialModuleEnabled(pluginsDir, moduleId, enabled, out message);
            if (ok)
            {
                bool mounted = UtilityRuntime.ReloadAndMountOfficialModules();
                if (enabled && mounted)
                {
                    message = $"已开启「{moduleId}」并即时生效！";
                }
                BumpRevision();
            }
            return ok;
        }

        private static string ResolveAndroidFilesRoot()
        {
            string primary = Application.persistentDataPath ?? string.Empty;
            if (!string.IsNullOrEmpty(primary) && Directory.Exists(Path.Combine(primary, "com.unity.addressables")))
                return primary;
            try
            {
                string pkg = Application.identifier;
                if (!string.IsNullOrEmpty(pkg) && pkg.IndexOf('/') < 0 && pkg.IndexOf('\\') < 0 && !pkg.Contains(".."))
                {
                    string emulated = "/storage/emulated/0/Android/data/" + pkg + "/files";
                    if (Directory.Exists(Path.Combine(emulated, "com.unity.addressables"))) return emulated;
                    string sdcard = "/sdcard/Android/data/" + pkg + "/files";
                    if (Directory.Exists(Path.Combine(sdcard, "com.unity.addressables"))) return sdcard;
                }
            }
            catch { }
            return primary;
        }

        private static string ResolvePluginsDir()
        {
            if (!string.IsNullOrEmpty(LauncherModules.ActivePluginsDirectory))
                return LauncherModules.ActivePluginsDirectory;
            string filesRoot = ResolveAndroidFilesRoot();
            return string.IsNullOrEmpty(filesRoot) ? string.Empty : Path.Combine(filesRoot, "xingshu", "plugins");
        }

#if XINGSHU_ANDROID_PREVIEW
        private static void StartManifestRequest(string url)
        {
            long stamp = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string reqUrl = url + (url.IndexOf('?') >= 0 ? "&t=" : "?t=") + stamp;
            _activeKind = RequestKind.Manifest;
            _activeRequest = UnityWebRequest.Get(reqUrl);
            _activeRequest.timeout = 15;
            _activeRequest.SetRequestHeader("Cache-Control", "no-cache");
            _activeRequest.SendWebRequest();
        }

        private static void StartDownloadRequest(string url)
        {
            string filesRoot = ResolveAndroidFilesRoot();
            string workDir = Path.Combine(filesRoot, "xingshu", "core-update");
            Directory.CreateDirectory(workDir);
            _stagingPath = Path.Combine(workDir, "candidate.staging.__data");
            TryDeleteStaging();

            _activeKind = RequestKind.DownloadCore;
            _activeRequest = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET);
            _activeRequest.downloadHandler = new DownloadHandlerFile(_stagingPath) { removeFileOnAbort = true };
            _activeRequest.timeout = 180;
            _activeRequest.SetRequestHeader("Cache-Control", "no-cache");
            _activeRequest.SendWebRequest();
            StatusMessage = $"正在下载安卓核心 {AndroidCoreHotUpdaterCore.ShortVersionLabel(_latestManifest.RuntimeVersion)}…";
            BumpRevision();
        }

        private static void HandleManifestPayload(byte[] data)
        {
            string text = data != null ? Encoding.UTF8.GetString(data) : string.Empty;
            AndroidCoreManifest manifest = AndroidCoreHotUpdaterCore.ParseManifestJson(text, out string err);
            if (manifest == null)
            {
                StatusMessage = "校验远端安卓核心清单失败：" + err;
                XingShuRuntimeHost.LogLifecycle("[AndroidCoreHotUpdater] " + StatusMessage);
                BumpRevision();
                return;
            }

            _latestManifest = manifest;
            string filesRoot = ResolveAndroidFilesRoot();
            _lastEval = AndroidCoreHotUpdaterCore.EvaluateLocalState(filesRoot, XingShuRuntimeHost.RuntimeVersion, manifest);
            StatusMessage = _lastEval.Summary;
            XingShuRuntimeHost.LogLifecycle("[AndroidCoreHotUpdater] Check done: state=" + _lastEval.State + ", remote=" + manifest.RuntimeVersion + ", local=" + XingShuRuntimeHost.RuntimeVersion);

            if (_lastEval.State == AndroidCoreUpdateState.UpdateAvailable)
            {
                string shortVer = AndroidCoreHotUpdaterCore.ShortVersionLabel(manifest.RuntimeVersion);
                bool showToast = !_startupNotified;
                _startupNotified = true;
                AssistBallGUI.NotifyCoreUpdateAvailable(shortVer, showToast);
                AndroidCoreUpdatePrompt.NotifyUpdateAvailable(manifest);
            }
            else if (_lastEval.State == AndroidCoreUpdateState.PendingRestart)
            {
                AssistBallGUI.ClearCoreUpdateBadge();
                if (!_startupNotified)
                {
                    _startupNotified = true;
                    AssistBallGUI.Instance?.ShowToast("星枢新核心已就绪，请重启游戏生效", 5.0f);
                }
            }
            else
            {
                AssistBallGUI.ClearCoreUpdateBadge();
            }

            BumpRevision();
        }

        private static void HandleDownloadedCore()
        {
            string filesRoot = ResolveAndroidFilesRoot();
            bool ok = AndroidCoreHotUpdaterCore.CommitStagedBundle(
                filesRoot,
                XingShuRuntimeHost.RuntimeVersion,
                _latestManifest,
                _stagingPath,
                out string msg);
            StatusMessage = msg;
            XingShuRuntimeHost.LogLifecycle("[AndroidCoreHotUpdater] Commit result=" + ok + " msg=" + msg);

            if (ok)
            {
                _lastEval = AndroidCoreHotUpdaterCore.EvaluateLocalState(filesRoot, XingShuRuntimeHost.RuntimeVersion, _latestManifest);
                AssistBallGUI.ClearCoreUpdateBadge();
                AssistBallGUI.Instance?.ShowToast("星枢核心已更新！请完全退出并重启游戏生效", 6.5f);
                AndroidCoreUpdatePrompt.NotifyCommitCompleted();
            }
            BumpRevision();
        }

        private static void TryDeleteStaging()
        {
            try
            {
                if (!string.IsNullOrEmpty(_stagingPath) && File.Exists(_stagingPath))
                    File.Delete(_stagingPath);
            }
            catch { }
        }
#endif

        private static void BumpRevision()
        {
            _revision++;
            AndroidCoreUpdatePrompt.NotifyStateUpdated();
        }
    }
}
