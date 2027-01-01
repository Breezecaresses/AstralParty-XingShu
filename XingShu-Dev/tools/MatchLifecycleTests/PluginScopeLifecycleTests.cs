using System;
using System.IO;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

public class PluginComponent : Component { }
public class HostComponent : Component { }

public sealed class ScopeProbe
{
    private static int _next;
    public static string FailAt;
    public static ScopeProbe Last;
    public static IXingShuPluginContext Sibling;
    public static Action InRound;
    public static bool BuildPage;
    public static bool Conflict, BuiltIn;
    public static int LegacyInstalls;
    public static readonly MonsterHeadBadgeProvider SharedProvider = _ => "active";
    public static readonly IXingShuExternalPage SharedPage = new DelegateExternalPage(
        "shared", "Shared", "Tests", "", 100, null, _ => { }, null);

    public ScopeProbe() { Number = ++_next; Last = this; }
    public int Number, Events, Clicks, Syncs, Stops;
    public int Legacy, TailCalls, ReboundClicks;
    public string Cleanup, Restored;
    public IXingShuPluginContext Context;
    public Component Owned, Repeated, Borrowed;
}

public static class PluginScopeLifecycleTests
{
    private static int _checks;
    private static readonly HostComponent HostOwned = XSRuntimeBridge.Host.AddComponent<HostComponent>();

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        _checks++;
    }

    private static void RaiseAll()
    {
        var events = XingShuPluginEngine.Events;
        events.RaiseRoundStarted(1);
        events.RaiseSkillUsed(1, 2);
        events.RaiseMapEventTriggered(1, 2);
        events.RaiseActionActorChanged(1);
    }

    private static void AssertAlive(ScopeProbe probe)
    {
        string version = probe.Number.ToString();
        int events = probe.Events, clicks = probe.Clicks, syncs = probe.Syncs;
        RaiseAll();
        Check(probe.Events == events + 4, "four live events");
        Check(probe.Stops == 0 && probe.Cleanup == null, "live scope untouched");
        Check(probe.Context.Config.GetString("note_color") == version &&
            ScopeProbe.Sibling.Config.GetString("color") == "sibling", "underscore key boundaries");
        Check(probe.Context.Config.GetInt("number") == probe.Number && probe.Context.Config.GetFloat("ratio") == 0.125f
            && probe.Context.Config.GetBool("enabled"), "typed configuration");
        Check(probe.Legacy == 73 && !probe.Context.Config.HasKey("reset"), "legacy migration and persistent reset");
        Check(probe.Owned == probe.Repeated && !probe.Owned.DestroyQueued, "own component reused");
        Check(probe.Borrowed == HostOwned && !HostOwned.DestroyQueued, "host component left intact");
        var actions = AssistBall.GetActions();
        Check(actions.Count == 1 && actions[0].Title == version, "only active button published");
        actions[0].Callback();
        Check(probe.Clicks == clicks + 1, "button dispatch");
        var pages = XingShuCenterPluginHost.GetPagesSnapshot();
        Check(pages.Length == 2 && pages[0].Title == version && pages[1].Id == "shared", "pages intact");
        pages[0].OnSync();
        Check(probe.Syncs == syncs + 1, "page dispatch");
        Check(MonsterHeadBadgeHost.Current(null) == "active", "shared delegate still registered");
        Check(PlayerCardBadgeHost.Card(0, PlayerCardScene.RoomWait).Text == version, "card owner");
        Check(PlayerCardBadgeHost.Banner(PlayerCardScene.RoomWait).Text == version, "banner owner");
        Check(XSRuntimeBridge.Plugins.Count == 2 && ((IXingShuPlugin)XSRuntimeBridge.Plugins["scope-test"]).Version == version,
            "bridge keeps successful instance");
        var records = XingShuPluginEngine.GetExternalPluginSnapshot();
        Check(Array.Exists(records, r => r.Id == "scope-test" &&
            r.State == XingShuPluginState.Loaded && r.Version == version), "diagnostics match live version");
    }

    private static void AssertStopped(ScopeProbe probe)
    {
        int initial = probe.Events;
        RaiseAll();
        Check(probe.Events == initial, "stopped subscriber detached");
        Check(probe.Stops == 1 && probe.Cleanup == "21", "shutdown and cleanup exactly once, in reverse order");
        Check(probe.Owned.DestroyQueued && !HostOwned.DestroyQueued, "destroy only owned components");
        Check(probe.Context.AddComponent<PluginComponent>() == null, "stale context cannot create components");
        probe.Context.UnregisterMonsterHeadBadge("scope-test");
        probe.Context.UnregisterPlayerCardBadge("scope-test");
        probe.Context.UnregisterRoomBanner("scope-test");
        probe.Context.RegisterQuickAction(new XingShuQuickActionSpec { Id = "stale", Title = "stale", OnClick = () => { } });
        probe.Context.RegisterSimplePage("stale", "stale", "Tests", "", 0, _ => { });
    }

    private static void AssertEmpty()
    {
        Check(AssistBall.GetActions().Count == 0 && XingShuCenterPluginHost.GetPagesSnapshot().Length == 0, "UI released");
        Check(MonsterHeadBadgeHost.Current == null && PlayerCardBadgeHost.Card == null &&
            PlayerCardBadgeHost.Banner == null, "badge providers released");
        Check(XSRuntimeBridge.Plugins.Count == 0, "no bridge entries");
    }

    private static void VerifyCrossScopeEvents(string dll)
    {
        Action<int> first = round => XingShuPluginEngine.HotSetPluginDisabled(dll, true, out _);
        XingShuPluginEngine.Events.RoundStarted += first;
        try
        {
            Check(XingShuPluginEngine.HotSetPluginDisabled(dll, false, out string message), message);
            var active = ScopeProbe.Last;
            Check(XingShuPluginEngine.HotSetPluginDisabled(dll, false, out message) && ScopeProbe.Last == active,
                "enabling twice is idempotent");
            XingShuPluginEngine.Events.RaiseRoundStarted(7);
            Check(active.Events == 0 && active.TailCalls == 0, "stopped scope skipped in existing snapshot");
            AssertStopped(active);
            AssertEmpty();
        }
        finally { XingShuPluginEngine.Events.RoundStarted -= first; }
    }

    private static string Stage(string plugins, string folder, string source, string file, bool differentBytes = false)
    {
        string stage = Path.Combine(plugins, ".stage-" + Guid.NewGuid().ToString("N"));
        string target = Path.Combine(plugins, folder);
        Directory.CreateDirectory(stage);
        File.Copy(source, Path.Combine(stage, file));
        if (differentBytes)
        {
            // Same assembly simple name, different digest. This candidate must
            // stay pending without executing in the current process.
            using (var stream = File.Open(Path.Combine(stage, file), FileMode.Append)) stream.WriteByte(0);
        }
        var meta = new XingShuPluginSidecar
        {
            Id = folder, WorkshopModId = folder, File = file, Version = file,
            Sha256 = XingShuPluginMetadata.ComputeSha256Hex(File.ReadAllBytes(Path.Combine(stage, file)))
        };
        meta.InstalledFiles.Add(file);
        PluginInstallTransaction.Publish(plugins, stage, target, meta, true);
        return Path.Combine(target, file);
    }

    private static void VerifyInstallTransitions(string plugins, string[] args)
    {
        ScopeProbe.FailAt = "first";
        string first = Stage(plugins, "rejected", args[0], "First.dll");
        Check(!XingShuPluginEngine.HotReloadPlugin(first, true, out string message) && message.Contains("首次激活"),
            "failed first install has a useful diagnostic");
        Check(!Directory.Exists(Path.GetDirectoryName(first)) &&
            !Array.Exists(XingShuPluginEngine.GetExternalPluginSnapshot(), r => r.FilePath == first), "no phantom entry");
        ScopeProbe.FailAt = null;

        string v1 = Stage(plugins, "owned", args[0], "First.dll");
        string folder = Path.GetDirectoryName(v1);
        Check(XingShuPluginEngine.HotReloadPlugin(v1, true, out message), message);
        var active = ScopeProbe.Last;
        AssertAlive(active);
        string marker = Path.Combine(folder, ".xingshu-disabled");
        Directory.CreateDirectory(marker);
        Check(!XingShuPluginEngine.HotSetPluginDisabled(v1, true, out _), "unwritable marker fails before stopping");
        Directory.Delete(marker);
        AssertAlive(active);

        // A second slot reusing the action ID must not steal it or remove
        // the first plugin's button when the new instance is torn down.
        string collision = Path.Combine(plugins, "OtherFixture.dll");
        File.Copy(args[0], collision);
        var sibling = ScopeProbe.Sibling;
        ScopeProbe.Conflict = true;
        try { Check(!XingShuPluginEngine.HotReloadPlugin(collision, true, out _), "cross-slot action conflict"); }
        finally { ScopeProbe.Conflict = false; ScopeProbe.Sibling = sibling; }
        File.Delete(collision);
        AssertAlive(active);

        // Block just the final journal marker. Candidate preferences and UI
        // must roll back before the old slot is retired.
        string v2 = Stage(plugins, "owned", args[1], "Second.dll");
        string blocked = Path.Combine(plugins, ".xingshu-transactions", "owned", "committed");
        Directory.CreateDirectory(blocked);
        Check(!XingShuPluginEngine.HotReloadPlugin(v2, true, out _), "failed install confirmation");
        Check(File.Exists(v1) && !File.Exists(v2), "previous directory restored");
        AssertStopped(ScopeProbe.Last);
        AssertAlive(active);
        Directory.Delete(blocked);
        PluginInstallTransaction.Recover(plugins, _ => { });

        File.WriteAllText(v1 + ".disabled", "disabled-by-xingshu-engine\n");
        string scan = XingShuPluginEngine.RescanAndHotReloadAll();
        Check(scan.Contains("已停用") && File.Exists(marker), "legacy disabled marker migrated");
        AssertStopped(active);
        AssertEmpty();
        v2 = Stage(plugins, "owned", args[1], "Second.dll");
        Check(XingShuPluginEngine.HotReloadPlugin(v2, true, out message) && File.Exists(marker), message);
        AssertEmpty();
        Check(XingShuPluginEngine.HotSetPluginDisabled(v2, false, out message), message);
        Check(!File.Exists(marker) && !PluginInstallTransaction.Pending(folder), "explicit enable confirms pending version");
        active = ScopeProbe.Last;
        AssertAlive(active);

        string pending = Stage(plugins, "owned", args[1], "Third.dll", true);
        Check(XingShuPluginEngine.HotReloadPlugin(pending, true, out message) && message.Contains("重启"), message);
        Check(XingShuPluginEngine.HotReloadPlugin(pending, true, out message) && ScopeProbe.Last == active &&
            PluginInstallTransaction.Pending(folder), "pending retry never confirms old instance");
        XingShuPluginEngine.RescanAndHotReloadAll();
        Check(ScopeProbe.Last == active && active.Stops == 0, "rescan leaves pending instance unchanged");
        Check(XingShuPluginEngine.HotSetPluginDisabled(pending, true, out message), message);
        AssertStopped(active);
        AssertEmpty();

        string legacy = Stage(plugins, "legacy", args[2], "Legacy.dll");
        Check(XingShuPluginEngine.HotReloadPlugin(legacy, true, out message), message);
        Check(XingShuPluginEngine.HotReloadPlugin(legacy, true, out message) && message.Contains("重启"), message);
        Check(XingShuPluginEngine.HotSetPluginDisabled(legacy, true, out message) && message.Contains("重启"), message);
        Check(!XingShuPluginEngine.HotUninstallPlugin(legacy, out _), "static entry cannot be hot-uninstalled");
        Check(XingShuPluginEngine.HotSetPluginDisabled(legacy, false, out message), message);
        legacy = Stage(plugins, "legacy", args[2], "Legacy.dll");
        Check(XingShuPluginEngine.HotReloadPlugin(legacy, true, out message) &&
            PluginInstallTransaction.Pending(Path.GetDirectoryName(legacy)), "same-file static update stays pending");
        XingShuPluginEngine.RescanAndHotReloadAll();
        Check(ScopeProbe.LegacyInstalls == 1, "static install executed once");
    }

    // XingShu has this one itself now. It must not run a second time beside that.
    private static void VerifyBuiltIn(string plugins, string source)
    {
        string dll = Path.Combine(plugins, "FpsUnlock.dll");
        ScopeProbe.BuiltIn = true;
        XingShuPluginRecord Of(string id) => Array.Find(XingShuPluginEngine.GetExternalPluginSnapshot(), r => r.Id == id && Path.GetFileName(r.FilePath) == "FpsUnlock.dll");
        bool Runs(string id) => XSRuntimeBridge.Plugins.ContainsKey(id) && Of(id).State == XingShuPluginState.Loaded;
        bool Rests(string id) => !XSRuntimeBridge.Plugins.ContainsKey(id) && Of(id).State == XingShuPluginState.Stopped && Of(id).StatusNote.Contains("自带");
        void Old(string id, string key, string value) => XingShuConfigService.SetString("XINGSHU_V2EXT_" + id.Length + "_" + id + "_" + key, value);
        const string Fps = BuiltInPlugins.Fps, Subtitles = BuiltInPlugins.Subtitles;
        int reread = 0;
        BuiltInPlugins.Reread[Fps] = () => reread++;
        try
        {
            File.Copy(source, dll);
            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out string message), message);
            Check(Runs(Fps) && Runs(Subtitles), "without the modules both run as before");

            // The launcher turns one module on while the game is running.
            Old(Fps, "target", "i240");
            ScopeProbe first = ScopeProbe.Last;
            LauncherModules.Loaded = "FpsUnlockRuntime";
            XingShuPluginEngine.RestReplacedPlugins();
            Check(Rests(Fps) && Runs(Subtitles) && first.Stops == 1, "the one that is built in stops, the other goes on");
            Check(XingShuConfigService.GetInt(XingShuConfigKeys.FpsUnlockTarget, 0) == 240 && reread == 1, "the module goes on with what was set there");
            XingShuConfigService.SetInt(XingShuConfigKeys.FpsUnlockTarget, 90);
            XingShuPluginEngine.RestReplacedPlugins();
            Check(first.Stops == 1 && reread == 1, "once");

            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out message), message);
            Check(Rests(Fps) && Runs(Subtitles), "the same when it is loaded with the module there");
            Check(XingShuConfigService.GetInt(XingShuConfigKeys.FpsUnlockTarget, 0) == 90 && reread == 1, "what was chosen in the module since is kept");

            Old(Subtitles, "show", "i0");
            Old(Subtitles, "look", "i3");
            Old(Subtitles, "opacity", "f0.5");
            XingShuConfigService.SetBool(XingShuConfigKeys.VoiceSubtitleBilingual, true);
            Old(Subtitles, "bilingual", "i0");
            LauncherModules.Loaded = "both";
            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out message), message);
            Check(Rests(Fps) && Rests(Subtitles), "with both modules there is nothing left to run");
            Check(!XingShuConfigService.GetBool(XingShuConfigKeys.VoiceSubtitleEnabled, true) && XingShuConfigService.GetInt(XingShuConfigKeys.VoiceSubtitleLook, 1) == 3
                && XingShuConfigService.GetFloat(XingShuConfigKeys.VoiceSubtitleOpacity, 1f) == .5f && XingShuConfigService.GetBool(XingShuConfigKeys.VoiceSubtitleBilingual, false),
                "all that was set there, but not what was set in the module");
            XingShuPluginEngine.RescanAndHotReloadAll();
            Check(Rests(Fps) && Rests(Subtitles) && ScopeProbe.Last.Context == null, "looking again does not start them");

            // An update of it from the workshop is kept, or it would be offered again and again.
            string staged = Stage(plugins, "replaced", source, "Replaced.dll");
            string folder = Path.GetDirectoryName(staged);
            Check(XingShuPluginEngine.HotReloadPlugin(staged, true, out message) && File.Exists(staged) && !PluginInstallTransaction.Pending(folder), message);

            LauncherModules.Loaded = null;
            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out message), message);
            Check(Runs(Fps) && Runs(Subtitles), "without the modules they run again");
            Check(XingShuPluginEngine.HotSetPluginDisabled(dll, true, out message), message);
        }
        finally
        {
            ScopeProbe.BuiltIn = false;
            LauncherModules.Loaded = null;
            BuiltInPlugins.Reread.Clear();
        }
    }

    private static void VerifyNativePluginMenu(ScopeProbe probe)
    {
        var context = probe.Context;
        int called = 0;
        bool active = false;
        AssistBall.RegisterAction("official", "Official", () => { }, -100);
        context.RegisterQuickAction(new XingShuQuickActionSpec
        {
            Id = "action/b", Title = "B", Order = 1, OnClick = () => called++,
            IsActive = () => throw new Exception("bad state")
        });
        context.RegisterQuickAction(new XingShuQuickActionSpec
        {
            Id = "action/a", Title = "A", Order = 1, OnClick = () => active = !active, IsActive = () => active
        });
        var menu = new PluginQuickMenu();
        var body = new GameObject();
        var official = XingShuUIFactory.CreateButton(body, "official", "Official", null, Color.white, Color.white, null);
        menu.AppendButtons(body, false, null, Color.white);
        menu.Sync();
        Check(menu.Count == 3 && !menu.NeedsRefresh && body.Buttons.Count == 4 &&
            body.Buttons[0] == official && body.Buttons[1].Label.text == "A" && body.Buttons[2].Label.text == "B" &&
            body.Buttons[3].Label.text == probe.Number.ToString(), "native menu appends external buttons by order and id");
        Check(body.Buttons[1].gameObject.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight == 48f &&
            !body.Buttons[1].Label.supportRichText, "desktop action is a fixed-height plain text button");
        body.Buttons[1].Click();
        body.Buttons[2].Click();
        menu.Sync();
        Check(active && called == 1 && body.Buttons[1].Label.text.Contains("已开启"), "active marker and independent clicks");
        body.Buttons[1].Click();
        menu.Sync();
        Check(!active && body.Buttons[1].Label.text == "A", "active marker cleared");
        context.RegisterQuickAction(new XingShuQuickActionSpec
            { Id = "action/b", Title = "B2", Order = -1, OnClick = () => called += 2 });
        body.Buttons[2].Click();
        Check(menu.NeedsRefresh && called == 1, "same owner replacement disables pending UI click immediately");
        var replacement = new PluginQuickMenu();
        var rebuilt = new GameObject();
        replacement.AppendButtons(rebuilt, true, null, Color.white);
        rebuilt.Buttons[0].Click();
        Check(!replacement.NeedsRefresh && replacement.Count == menu.Count && called == 3 &&
            rebuilt.Buttons[0].Label.text == "B2" &&
            rebuilt.Buttons[0].gameObject.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight == 54f,
            "new menu uses replacement order, label and handler");
        AssistBall.Unregister("official");
        context.RegisterSimplePage("order/b", "B", "A", "", -10, _ => { });
        context.RegisterSimplePage("order/a", "A", "Z", "", -10, _ => { });
        var pages = XingShuCenterPluginHost.GetPagesSnapshot();
        Check(pages.Length == 4 && pages[0].Id == "order/a" && pages[1].Id == "order/b" &&
            pages[2].Id == "scope-test" && pages[3].Id == "shared", "external page order precedes id, category does not regroup");
    }

    private static void VerifyEventDiagnostics(ScopeProbe current)
    {
        string prefix = "[XingShuPluginEngine] [plugin=scope-test version=" + current.Number;
        var logs = XingShuRuntimeHost.Diagnostics;
        Check(logs.Exists(x => x.StartsWith(prefix + " event=activated] ")), "activation includes instance version");
        int before = current.TailCalls;
        ScopeProbe.InRound = () => throw new Exception("bad callback\nsecond line");
        try
        {
            XingShuPluginEngine.Events.RaiseRoundStarted(1);
            XingShuPluginEngine.Events.RaiseRoundStarted(2);
        }
        finally { ScopeProbe.InRound = null; }
        Check(current.TailCalls == before + 2, "failing handler keeps other callbacks alive");
        var errors = logs.FindAll(x => x.StartsWith(prefix + " event=callback] RoundStarted："));
        Check(errors.Count == 1 && errors[0].Contains("bad callback second line"),
            "callback diagnostics identify the plugin, bound duplicates and stay on one line");
        const string quote = "quoted log\r\n[2026-01-03 04:05:06.789] [XingShuPluginEngine] " +
            "[plugin=org.other version=1.0.0 event=activated] old\n[XingShu Plugin:org.other] [ERROR] old";
        current.Context.LogInfo(quote);
        current.Context.LogWarn(quote);
        current.Context.LogError(quote);
        foreach (var line in new[] { logs[logs.Count - 1], Debug.LastWarning, Debug.LastError })
            Check(line.Contains("quoted log") && line.Contains("[version=" + current.Number + "]")
                && !line.Contains("\r") && !line.Contains("\n"), "quoted diagnostics stay on one physical line");
        Check(Debug.LastWarning.Contains(" [WARN] ") && Debug.LastError.Contains(" [ERROR] "),
            "Unity log messages carry explicit severity");
    }

    private static void VerifyEntryDiagnostics(string plugins)
    {
        string path = Path.Combine(plugins, "org.fixture.v1_1_0");
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "plugin.json"),
            "{\"id\":\"org.fixture.v1_1_0\",\"file\":\"entry.dll\",\"version\":\"2.0.0\"}");
        string entry = Path.Combine(path, "entry.dll");
        File.WriteAllBytes(entry, new byte[] { 1 });
        Check(!XingShuPluginEngine.HotReloadPlugin(entry, true, out _), "invalid image stays rejected");
        Check(XingShuRuntimeHost.Diagnostics.FindAll(x =>
            x.Contains("[plugin=org.fixture.v1_1_0 version=2.0.0 event=failed] 读取 DLL 失败")).Count == 1,
            "entry read failure is logged exactly once under the manifest ID");
    }

    private static void VerifyUpdateDiagnostics(string plugins, string source)
    {
        const string folder = "org.fixture.folder";
        const string failed = "[plugin=org.fixture.declared version=2.0.0 event=failed] ";
        string target = Path.Combine(plugins, folder);
        string journal = Path.Combine(plugins, ".xingshu-transactions", folder);
        string activating = Path.Combine(journal, "activating");
        string pending = Path.Combine(journal, "pending");
        var logs = XingShuRuntimeHost.Diagnostics;
        string Install()
        {
            string entry = Stage(plugins, folder, source, "Deferred.dll", true);
            File.WriteAllText(Path.Combine(target, "plugin.json"),
                "{\"id\":\"org.fixture.declared\",\"version\":\"2.0.0\"}");
            return entry;
        }

        string dll = Install();
        File.WriteAllText(activating, "");
        Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _) && File.Exists(pending) && File.Exists(dll),
            "failed Begin leaves the pending transaction untouched");
        Check(logs.FindAll(x => x.Contains(failed + "开始插件更新失败")).Count == 1, "Begin failure has identity");
        File.Delete(activating);
        File.WriteAllText(dll, "changed");
        Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _) && !Directory.Exists(target),
            "bad pending digest rolls back");
        Check(logs.FindAll(x => x.Contains(failed + "待激活入口校验失败")).Count == 1,
            "pending verification failure uses the candidate identity before rollback");

        dll = Install();
        Action blockDefer = () => { if (File.Exists(activating)) File.WriteAllText(pending, ""); };
        XingShuPluginEngine.PluginsChanged += blockDefer;
        try { Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _), "defer marker failure"); }
        finally { XingShuPluginEngine.PluginsChanged -= blockDefer; }
        Check(logs.FindAll(x => x.Contains(failed + "延后插件更新失败")).Count == 1 &&
            !logs.Exists(x => x.Contains("[plugin=org.fixture.declared version=2.0.0 event=pending]")),
            "failed Defer never advertises a pending restart");

        File.Delete(Install());
        PluginInstallTransaction.Recover(plugins, logs.Add);
        Check(!Directory.Exists(target) && logs.FindAll(x => x.Contains(failed + "已撤回")).Count == 1,
            "startup recovery reports missing entry before discarding candidate metadata");
        Directory.CreateDirectory(target);
        Directory.CreateDirectory(journal);
        File.WriteAllText(Path.Combine(journal, "first"), "");
        File.WriteAllText(pending, "");
        PluginInstallTransaction.Recover(plugins, logs.Add);
        Check(logs.Exists(x => x.Contains("[plugin=? version=? event=failed] 已撤回")),
            "missing metadata never uses the directory name as an identity");
    }

    public static void Main(string[] args)
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "run-" + Guid.NewGuid().ToString("N"));
        Application.dataPath = Path.Combine(dir, "Data");
        string plugins = Path.Combine(dir, "xingshu", "plugins");
        Directory.CreateDirectory(plugins);
        string dll = Path.Combine(plugins, "ScopeFixture.dll");
        try
        {
            File.Copy(args[0], dll);
            XingShuConfigService.SetInt("XINGSHU_EXT_scope-test_legacy", 73);
            XingShuConfigService.SetInt("XINGSHU_EXT_scope-test_reset", 91);
            ScopeProbe.FailAt = "first";
            Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _), "first initialization fails");
            Check(XingShuConfigService.Saves == 0, "failed init did not persist preferences");
            AssertStopped(ScopeProbe.Last);
            AssertEmpty();
            ScopeProbe.FailAt = null;
            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out string message), message);
            ScopeProbe current = ScopeProbe.Last;
            AssertAlive(current);
            VerifyEventDiagnostics(current);
            XingShuConfigService.SetInt("XINGSHU_EXT_scope-test_legacy", 99);
            Check(current.Context.Config.GetInt("legacy") == 73, "legacy value copied into new namespace");

            Action failPublication = () => { throw new Exception("page listener"); };
            Action buildPages = () =>
            {
                foreach (var page in XingShuCenterPluginHost.GetPagesSnapshot())
                    page.BuildContent(new GameObject());
            };
            foreach (string step in new[] { "init", "metadata", "restore", "sibling", "publish", "page", "save" })
            {
                ScopeProbe.FailAt = step;
                int saves = XingShuConfigService.Saves;
                XingShuConfigService.FailNextSave = step == "save";
                ScopeProbe.BuildPage = step == "page";
                if (ScopeProbe.BuildPage) XingShuCenterPluginHost.PagesChanged += buildPages;
                if (step == "publish") XingShuCenterPluginHost.PagesChanged += failPublication;
                try { Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _), "rollback " + step); }
                finally
                {
                    XingShuCenterPluginHost.PagesChanged -= failPublication;
                    XingShuCenterPluginHost.PagesChanged -= buildPages;
                    ScopeProbe.BuildPage = false;
                }
                if (step != "save") Check(XingShuConfigService.Saves == saves, "no early config save " + step);
                Check(ScopeProbe.Last != current && ScopeProbe.Last.Owned != current.Owned, "isolated candidate " + step);
                AssertStopped(ScopeProbe.Last);
                AssertAlive(current);
            }

            File.WriteAllBytes(dll, new byte[] { 1 });
            Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _), "invalid image");
            string failedScan = XingShuPluginEngine.RescanAndHotReloadAll();
            Check(failedScan.Contains("异常 1") && failedScan.Contains("仍运行") && !failedScan.Contains("热替换 1"),
                "scan reports failed reload while retaining the old record");
            AssertAlive(current);
            File.Copy(args[0], dll, true);
            ScopeProbe.FailAt = null;
            Action oldClick = AssistBall.GetActions()[0].Callback;
            IXingShuExternalPage oldPage = XingShuCenterPluginHost.GetPagesSnapshot()[0];
            int revision = AssistBall.Revision;
            ScopeProbe.BuildPage = true;
            XingShuCenterPluginHost.PagesChanged += buildPages;
            try { Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out message), message); }
            finally { XingShuCenterPluginHost.PagesChanged -= buildPages; ScopeProbe.BuildPage = false; }
            var rebound = AssistBall.GetActions(out int newRevision);
            Check(revision != newRevision && rebound.Count == 1 && rebound[0].Order == 10, "same-count menu revision");
            rebound[0].Callback();
            Check(ScopeProbe.Last.ReboundClicks == 1, "page's replacement callback dispatched once");
            Check(ScopeProbe.Last.Context.Config.GetInt("shutdown") == current.Number, "old unrelated preference flushed");
            AssertStopped(current);
            int oldCount = current.Clicks;
            oldClick();
            Check(current.Clicks == oldCount, "stale callback ignored");
            int oldSyncs = current.Syncs;
            oldPage.OnSync();
            Check(!oldPage.IsAvailable() && current.Syncs == oldSyncs, "stale page ignored");
            Check(ScopeProbe.Last.Restored == current.Number.ToString(), "state transfer");
            current = ScopeProbe.Last;
            AssertAlive(current);

            File.Copy(args[1], dll, true);
            ScopeProbe.FailAt = "init";
            Check(!XingShuPluginEngine.HotReloadPlugin(dll, true, out _), "different assembly rollback");
            AssertStopped(ScopeProbe.Last);
            AssertAlive(current);
            ScopeProbe.FailAt = null;
            Check(XingShuPluginEngine.HotReloadPlugin(dll, true, out message), message);
            AssertStopped(current);
            current = ScopeProbe.Last;
            AssertAlive(current);

            VerifyNativePluginMenu(current);
            Check(XingShuPluginEngine.HotSetPluginDisabled(dll, true, out message), message);
            AssertStopped(current);
            AssertEmpty();
            Check(new PluginQuickMenu().Count == 0, "native menu cleared on disable");
            Check(XingShuPluginEngine.HotSetPluginDisabled(dll, false, out message), message);
            AssertAlive(ScopeProbe.Last);
            int tails = ScopeProbe.Last.TailCalls;
            ScopeProbe.InRound = () => XingShuPluginEngine.HotSetPluginDisabled(dll, true, out _);
            XingShuPluginEngine.Events.RaiseRoundStarted(9);
            ScopeProbe.InRound = null;
            Check(ScopeProbe.Last.TailCalls == tails, "self-disable skips remaining callbacks");
            AssertStopped(ScopeProbe.Last);
            AssertEmpty();
            VerifyCrossScopeEvents(dll);
            VerifyInstallTransitions(plugins, args);
            VerifyEntryDiagnostics(plugins);
            VerifyUpdateDiagnostics(plugins, args[1]);
            VerifyBuiltIn(plugins, args[0]);
            Console.WriteLine("Plugin lifecycle: " + _checks + " checks passed");
        }
        finally
        {
            // The test owns this unique run folder, including its rollback archives.
            if (Path.GetDirectoryName(dir).TrimEnd(Path.DirectorySeparatorChar) ==
                AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)
                && Path.GetFileName(dir).StartsWith("run-", StringComparison.Ordinal))
                Directory.Delete(dir, true);
        }
    }
}
