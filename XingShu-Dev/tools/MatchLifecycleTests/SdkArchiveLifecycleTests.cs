// Run only with the two trusted local fixtures built by test_match_lifecycle.ps1.
// The assembly must be named XingShu.Runtime so the real SDK DLLs bind to this host.
// All engine, transaction, menu and ZIP code is real. Only Unity and services are doubles.
using System;
using System.IO;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

internal static class SdkArchiveLifecycleTests
{
    static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    static string Install(string archive, string version)
    {
        var bytes = File.ReadAllBytes(archive);
        var dll = XingShuPluginHotUpdaterCore.StagePluginZip(XingShuPluginEngine.PluginsDirectory, bytes,
            "sdk-trial", "SDK sample", version, XingShuPluginMetadata.ComputeSha256Hex(bytes), true, out string folder);
        bool loaded = XingShuPluginEngine.HotReloadPlugin(dll, true, out string message);
        Check(loaded && !PluginInstallTransaction.Pending(folder), "activate " + version + " " + message);
        Check(XingShuPluginEngine.GetExternalPluginSnapshot().Length == 1, "one active entry");
        return dll;
    }

    static GameObject OpenMenu()
    {
        var body = new GameObject();
        var menu = new PluginQuickMenu();
        menu.AppendButtons(body, false, null, Color.white);
        menu.Sync();
        Check(body.Buttons.Count == 1, "one external button");
        return body;
    }

    static void Main(string[] args)
    {
        string sandbox = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "trial-" + Guid.NewGuid().ToString("N"));
        Application.dataPath = Path.Combine(sandbox, "Data");
        string root = Path.Combine(sandbox, "xingshu", "plugins");
        Directory.CreateDirectory(root);
        try
        {
            Check(Path.GetFullPath(XingShuPluginEngine.PluginsDirectory).TrimEnd(Path.DirectorySeparatorChar)
                == Path.GetFullPath(root), "isolated installation");
            var first = Install(args[0], "1.0.0");
            string folder = Path.GetDirectoryName(first);
            string note = Path.Combine(folder, "assets", "提示.txt");
            Check(File.ReadAllText(note).Trim() == PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait)?.Text,
                "reads the installed UTF-8 resource");
            Check(PlayerCardBadgeHost.Banner(PlayerCardScene.HeroSelect) == null, "hidden outside the waiting room");
            File.WriteAllText(Path.Combine(folder, "personal.txt"), "keep");
            var second = Install(args[1], "1.1.0");
            Check(Path.GetDirectoryName(second) == folder && !File.Exists(first), "replaced the old DLL in place");
            Check(File.Exists(second) && PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait) != null, "new reminder visible");
            var oldButton = OpenMenu().Buttons[0];
            oldButton.Click();
            Check(PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait) == null, "button hides the reminder");
            Check(XingShuPluginEngine.HotSetPluginDisabled(second, true, out _) &&
                PlayerCardBadgeHost.Banner == null && new PluginQuickMenu().Count == 0, "disable cleans UI");
            Check(XingShuPluginEngine.HotSetPluginDisabled(second, false, out _), "enable");
            oldButton.Click();
            Check(PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait) == null, "saved choice survives reactivation and stale click");
            OpenMenu().Buttons[0].Click();
            Check(PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait) != null, "new button restores the reminder");
            Check(XingShuPluginEngine.HotUninstallPlugin(second, out _) &&
                !Directory.Exists(folder) && new PluginQuickMenu().Count == 0 && PlayerCardBadgeHost.Banner == null, "uninstall");
            var retained = Directory.GetFiles(Path.Combine(root, ".xingshu-removed"), "personal.txt", SearchOption.AllDirectories);
            Check(retained.Length == 1 && File.ReadAllText(retained[0]) == "keep", "preserve user files");
        }
        finally
        {
            Directory.Delete(sandbox, true);
        }
    }
}
