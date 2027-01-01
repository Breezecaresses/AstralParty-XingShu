// Compiled separately. Access to the engine is restricted to public SDK members.
using System;
using System.Collections.Generic;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

#if LEGACY_FIXTURE
public static class LegacyScopeFixture
{
    public static void Install() => ScopeProbe.LegacyInstalls++;
}
#else

public sealed class ScopeFixture : IXingShuPlugin, IXingShuHotReloadablePlugin
{
    private readonly ScopeProbe _probe = new ScopeProbe();
    private IXingShuPluginContext _context;
    private readonly string _id = ScopeProbe.BuiltIn ? "community.fps-unlock" : ScopeProbe.Conflict ? "other-plugin" : "scope-test";
    public string Id => _id;
    public string Name => ScopeProbe.FailAt == "metadata" ? throw new Exception("metadata") : "Scope test";
    public string Version => _probe.Number.ToString();
    public string Category => "Tests";
    public string Author => "Tests";
    public string Description => "";

    public void Initialize(IXingShuPluginContext context)
    {
        _context = context;
        _probe.Context = context;
        _probe.Owned = context.AddComponent<PluginComponent>();
        _probe.Repeated = context.AddComponent<PluginComponent>();
        _probe.Borrowed = context.AddComponent<HostComponent>();
        XingShuPluginEngine.RegisterPluginCleanup(Id, () => _probe.Cleanup += "1");
        XingShuPluginEngine.RegisterPluginCleanup(Id, () => { _probe.Cleanup += "2"; throw new Exception("cleanup"); });
        context.Events.RoundStarted += _ => { _probe.Events++; ScopeProbe.InRound?.Invoke(); };
        context.Events.RoundStarted += _ => _probe.TailCalls++;
        context.Events.SkillUsed += (_, _) => _probe.Events++;
        context.Events.MapEventTriggered += (_, _) => _probe.Events++;
        context.Events.ActionActorChanged += _ => _probe.Events++;
        context.RegisterQuickAction(new XingShuQuickActionSpec { Id = "scope-test", Title = Version, OnClick = () => _probe.Clicks++ });
        context.RegisterMonsterHeadBadge(Id, 10, ScopeProbe.SharedProvider);
        context.RegisterPlayerCardBadge(Id, 10, (_, _) => new PlayerCardBadgeSpec { Text = Version });
        context.RegisterRoomBanner(Id, 0, _ => null);
        context.UnregisterRoomBanner(Id.ToUpperInvariant());
        context.RegisterRoomBanner(Id, 10, _ => new RoomBannerSpec { Text = Version });
        context.RegisterSimplePage(Id, Version, "Tests", "", 0, parent =>
        {
            if (!ScopeProbe.BuildPage) return;
            context.RegisterQuickAction(new XingShuQuickActionSpec
            {
                Id = Id, Title = Version, Order = 10,
                OnClick = () => { _probe.Clicks++; _probe.ReboundClicks++; }
            });
            context.UnregisterRoomBanner(Id);
            context.RegisterRoomBanner(Id, 10, _ => new RoomBannerSpec { Text = Version });
            if (ScopeProbe.FailAt == "page") throw new Exception("page");
        }, () => _probe.Syncs++);
        context.RegisterSettingsPage(ScopeProbe.SharedPage);
        _probe.Legacy = context.Config.GetInt("legacy", -1);
        context.Config.SetString("note_color", Version);
        context.Config.SetInt("number", _probe.Number);
        context.Config.SetFloat("ratio", 0.125f);
        context.Config.SetBool("enabled", true);
        context.Config.ResetKey("reset");
        context.Config.Save();
        if (context.Config.GetString("note_color") != Version || context.Config.HasKey("reset"))
            throw new Exception("candidate cannot read its own writes");
        if (ScopeProbe.FailAt == "init" || ScopeProbe.FailAt == "first") throw new Exception("init");
    }

    public void CaptureHotReloadState(IDictionary<string, string> state) => state["from"] = Version;

    public void RestoreHotReloadState(IDictionary<string, string> state)
    {
        if (ScopeProbe.FailAt == "restore") throw new Exception("restore");
        _probe.Restored = state["from"];
    }

    public void Shutdown()
    {
        _probe.Stops++;
        // Old authors sometimes remove the page and action by ID themselves.
        XingShuCenterPluginHost.UnregisterPage(Id);
        AssistBall.Unregister("scope-test");
        _context.Config.SetString("note_color", "stopped");
        _context.Config.SetInt("shutdown", _probe.Number);
        _context.Config.Save();
        _context.UnregisterMonsterHeadBadge(Id);
        _context.UnregisterPlayerCardBadge(Id.ToUpperInvariant());
        _context.UnregisterRoomBanner(Id);
        _context.RegisterRoomBanner(Id, 0, _ => null);
        if (ScopeProbe.FailAt == "init") throw new Exception("shutdown");
    }
}

public sealed class SiblingFixture : IXingShuPlugin
{
    private readonly string _id = ScopeProbe.BuiltIn ? "community.voice-subtitle" : ScopeProbe.Conflict ? "other-plugin-note" : "scope-test_note";
    public string Id => _id;
    public string Name => Id;
    public string Version => "1";
    public string Category => "Tests";
    public string Author => "Tests";
    public string Description => "";
    public void Initialize(IXingShuPluginContext context)
    {
        context.Config.SetString("color", "sibling");
        ScopeProbe.Sibling = context;
        if (ScopeProbe.FailAt == "sibling" || ScopeProbe.FailAt == "first") throw new Exception("sibling");
    }
    public void Shutdown() { }
}
#endif
