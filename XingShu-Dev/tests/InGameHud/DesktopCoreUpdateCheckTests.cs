using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// The game and the network, as far as the check uses them.
namespace UnityEngine
{
    internal static class Application
    {
        internal static string version = "3.3.0";
        internal static string dataPath = "C:/nowhere/Game_Data";
    }
}

namespace UnityEngine.Networking
{
    internal sealed class DownloadHandler
    {
        internal string text;
    }

    internal sealed class UnityWebRequest : IDisposable
    {
        internal enum Result { InProgress, Success, ConnectionError, ProtocolError }

        internal static readonly List<string> Asked = new List<string>();
        internal static string Answer;
        internal static bool Offline, Silent, Broken;
        internal static int Open;
        private bool _sent;

        internal int timeout;
        internal bool isDone => _sent && !Silent;
        internal Result result => Offline ? Result.ConnectionError : Result.Success;
        internal string error => Offline ? "Cannot connect" : null;
        internal DownloadHandler downloadHandler => new DownloadHandler { text = Answer };

        internal static UnityWebRequest Get(string address)
        {
            if (Broken) throw new InvalidOperationException("broken");
            Open++;
            Asked.Add(address);
            return new UnityWebRequest();
        }

        internal void SetRequestHeader(string name, string value) { }

        internal object SendWebRequest()
        {
            _sent = true;
            return null;
        }

        public void Dispose() => Open--;
    }
}

namespace XingShu.Bridge
{
    internal static class XingShuBridgeClient
    {
        internal static string Platform = "STEAM_CN";
        internal static string DetectPlatform() => Platform;
    }
}

namespace XingShu.Runtime
{
    internal static class XingShuRuntimeHost
    {
        internal const string RuntimeVersion = "1.0.0-game-ui-r9.02";
        internal static void LogLifecycle(string line) { }
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class AssistBallGUI
    {
        internal static string Dot = "";
        internal static int Told, Toasts;

        internal static void NotifyCoreUpdateAvailable(string version, bool showStartupToast = true)
        {
            Dot = version;
            Told++;
            if (showStartupToast) Toasts++;
        }

        internal static void ClearCoreUpdateBadge()
        {
            Dot = "";
            Told++;
        }
    }
}

/// <summary>When the desktop plugin looks for a newer one, and what the ball and the settings are told.</summary>
internal static class DesktopCoreUpdateCheckTests
{
    private static int _failed;

    private static int Main()
    {
        UnityWebRequest.Answer = List("r9.05");
        Run();
        Asked("not while the game starts", 0);
        After(1);
        Asked("soon after the start", 1);
        Shown("a newer plugin", "r9.05");
        Same("nothing pops up", 0, AssistBallGUI.Toasts);
        After(25);
        Asked("not all the time", 1);
        After(31);
        Asked("again after half an hour", 2);
        Same("told only once", 1, AssistBallGUI.Told);

        UnityWebRequest.Offline = true;
        After(31);
        Shown("what is known stays without a network", "r9.05");
        After(4);
        Asked("not at once after a failure", 3);
        UnityWebRequest.Offline = false;
        UnityWebRequest.Answer = "<html>502</html>";
        After(6);
        Asked("sooner than usual after a failure", 4);
        Shown("what is known stays when the list cannot be read", "r9.05");
        UnityWebRequest.Answer = List("r9.02");
        After(6);
        Asked("sooner than usual after a list that cannot be read", 5);
        Shown("the newer one was taken back", "");
        UnityWebRequest.Answer = List("r9.06");
        After(31);
        Shown("published while the game runs", "r9.06");

        XingShuBridgeClient.Platform = "STEAM_GLOBAL";
        After(31);
        Shown("no plugin for this channel", "");
        XingShuBridgeClient.Platform = "STEAM_CN";
        Application.version = "3.2.0";
        After(31);
        Shown("made for a game that is still to come", "");
        Application.version = "3.3.0";
        After(31);
        Shown("the game was updated", "r9.06");

        // The newest file is installed, but the plugin says an old number of itself.
        string game = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "desktop-core-update-check");
        Directory.CreateDirectory(Path.Combine(game, "Game_Data"));
        byte[] plugin = { 1, 2, 3 };
        File.WriteAllBytes(Path.Combine(game, "Game_Data", "plugin"), plugin);
        string hash;
        using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(plugin)).Replace("-", "");
        Application.dataPath = game.Replace('\\', '/') + "/Game_Data";
        UnityWebRequest.Answer = List("r9.06", hash);
        After(31);
        Shown("the newest file is installed", "");
        File.WriteAllBytes(Path.Combine(game, "Game_Data", "plugin"), new byte[] { 1, 2, 4 });
        After(31);
        Shown("another file is installed", "r9.06");
        Directory.Delete(game, true);

        int asked = UnityWebRequest.Asked.Count;
        UnityWebRequest.Broken = true;
        After(31);
        UnityWebRequest.Broken = false;
        After(4);
        Asked("not at once after an error", asked);
        After(6);
        Asked("goes on after an error", asked + 1);
        Set("_asked", DateTime.UtcNow.AddDays(2));
        Run();
        Asked("the clock was set back", asked + 1);
        Same("it does not wait until the old time comes again", true, (DateTime)Field("_asked").GetValue(null) <= DateTime.UtcNow);
        After(31);
        Asked("goes on after the clock was set back", asked + 2);
        UnityWebRequest.Silent = true;
        After(31);
        Asked("one at a time", asked + 3);
        UnityWebRequest.Silent = false;
        Run();
        Same("nothing is left open", 0, UnityWebRequest.Open);
        Same("the address", true, UnityWebRequest.Asked.TrueForAll(address => address == DesktopCoreRelease.Address));
        Console.WriteLine(_failed == 0 ? "DesktopCoreUpdateCheckTests passed" : _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    private static string List(string version, string hash = "00") =>
        "{\"formatVersion\": 1, \"runtimeVersion\": \"1.0.0-game-ui-" + version + "\", \"release\": {\"Platforms\": [{\"Id\": \"STEAM_CN\", \"GameVersion\": \"3.3.0\", \"BundleRelativePath\": \"Game_Data\\\\plugin\", \"PayloadSha256\": \"" + hash + "\"}]}}";

    // As if the last time was so many minutes ago.
    private static void After(double minutes)
    {
        Set("_asked", DateTime.UtcNow - TimeSpan.FromMinutes(minutes));
        Run();
    }

    // Some pictures of the game. The list is read by another thread, which gets the time it needs.
    private static void Run()
    {
        for (int i = 0; i < 4; i++)
        {
            DesktopCoreUpdateCheck.Tick();
            for (int wait = 0; wait < 5000 && (bool)Field("_reading").GetValue(null) && Field("_answer").GetValue(null) == null; wait++) Thread.Sleep(1);
        }
    }

    private static FieldInfo Field(string name) => typeof(DesktopCoreUpdateCheck).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);

    private static void Set(string name, object value) => Field(name).SetValue(null, value);

    private static void Asked(string what, int times) => Same(what, times, UnityWebRequest.Asked.Count);

    private static void Shown(string what, string version)
    {
        Same(what + ", on the ball", version, AssistBallGUI.Dot);
        Same(what + ", in the settings", version, DesktopCoreUpdateCheck.NewVersion);
    }

    private static void Same(string what, object expected, object found)
    {
        if (Equals(expected, found)) return;
        _failed++;
        Console.WriteLine("FAIL: " + what + ": expected " + expected + ", found " + found);
    }
}
