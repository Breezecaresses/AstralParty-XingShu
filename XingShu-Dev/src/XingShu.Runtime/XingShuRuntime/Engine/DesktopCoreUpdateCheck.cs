#if XINGSHU_MODULAR_LAUNCHER && !XINGSHU_ANDROID_PREVIEW
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

/// <summary>
/// Looks whether a newer plugin was published, so that the floating ball and the settings can say so. The plugin asks by
/// itself: the game can be started without the launcher. On a computer only the launcher can update it, with the game closed.
/// </summary>
internal static class DesktopCoreUpdateCheck
{
    private static readonly TimeSpan AfterStart = TimeSpan.FromSeconds(12), Again = TimeSpan.FromMinutes(30), AfterFailure = TimeSpan.FromMinutes(5);

    private static UnityWebRequest _request;
    // The time of the game itself runs faster while it is sped up.
    private static DateTime _asked;
    private static TimeSpan _wait = AfterStart;
    private static bool _reading;
    // From the thread that reads the list.
    private static Answer _answer;

    private sealed class Answer
    {
        internal string Version;
    }

    /// <summary>In short, such as r9.05. Empty as long as there is none.</summary>
    internal static string NewVersion { get; private set; } = "";

    internal static void Tick()
    {
        try
        {
            if (_reading)
            {
                Answer answer = Interlocked.Exchange(ref _answer, null);
                if (answer == null) return;
                _reading = false;
                Take(answer.Version);
            }
            else if (_request != null)
            {
                if (_request.isDone) Read();
            }
            else
            {
                DateTime now = DateTime.UtcNow;
                // The clock can also be set back.
                if (_asked == default || now < _asked) _asked = now;
                if (now - _asked < _wait) return;
                _request = UnityWebRequest.Get(DesktopCoreRelease.Address);
                _request.timeout = 15;
                _request.SetRequestHeader("Cache-Control", "no-cache");
                _request.SendWebRequest();
            }
        }
        catch (Exception error)
        {
            Drop();
            _reading = false;
            Later(AfterFailure);
            XingShuRuntimeHost.LogLifecycle("[DesktopCoreUpdateCheck] " + error.GetType().Name + ": " + error.Message);
        }
    }

    private static void Read()
    {
        string text = _request.result == UnityWebRequest.Result.Success ? _request.downloadHandler.text : null;
        string problem = text == null ? _request.error : null;
        Drop();
        if (string.IsNullOrEmpty(text))
        {
            Later(AfterFailure);
            XingShuRuntimeHost.LogLifecycle("[DesktopCoreUpdateCheck] The list was not loaded: " + problem);
            return;
        }
        string platform = XingShuBridgeClient.DetectPlatform(), game = Application.version, data = Application.dataPath;
        _reading = true;
        // The list and the file of the plugin are long enough to be seen as a hitch between two pictures.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var answer = new Answer();
            try { answer.Version = DesktopCoreRelease.Newer(text, platform, game, XingShuRuntimeHost.RuntimeVersion, file => HashOf(data, file)); }
            catch { }
            Interlocked.Exchange(ref _answer, answer);
        });
    }

    private static string HashOf(string data, string file)
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(data)), file);
            if (!File.Exists(path)) return null;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sha = SHA256.Create())
            {
                var text = new StringBuilder(64);
                foreach (byte one in sha.ComputeHash(stream)) text.Append(one.ToString("x2"));
                return text.ToString();
            }
        }
        catch { return null; }
    }

    private static void Take(string version)
    {
        Later(version == null ? AfterFailure : Again);
        if (version == null)
        {
            // What was known before stays.
            XingShuRuntimeHost.LogLifecycle("[DesktopCoreUpdateCheck] The list cannot be read.");
            return;
        }
        string found = version.Length > 0 ? AndroidCoreHotUpdaterCore.ShortVersionLabel(version) : "";
        if (found == NewVersion) return;
        NewVersion = found;
        XingShuRuntimeHost.LogLifecycle("[DesktopCoreUpdateCheck] Newer version: " + (found.Length > 0 ? found : "none"));
        if (found.Length > 0) AssistBallGUI.NotifyCoreUpdateAvailable(found, false);
        else AssistBallGUI.ClearCoreUpdateBadge();
    }

    private static void Later(TimeSpan wait)
    {
        _asked = DateTime.UtcNow;
        _wait = wait;
    }

    private static void Drop()
    {
        UnityWebRequest request = _request;
        _request = null;
        try { request?.Dispose(); } catch { }
    }
}
#endif
