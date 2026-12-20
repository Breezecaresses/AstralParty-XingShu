using System.Collections.Generic;
using XingShuRuntime.Engine;

public sealed class Plugin : PluginBase, IXingShuHotReloadablePlugin
{
    private int clicks;

    public override void Initialize(IXingShuPluginContext context)
    {
        // 旧版使用整数开关。迁移只做一次，先保留旧键供旧版读取。
        if (!context.Config.HasKey("enabled.v2"))
        {
            context.Config.SetBool("enabled.v2", context.Config.GetInt("enabled", 1) != 0);
            context.Config.Save();
        }
        context.RegisterQuickAction(new XingShuQuickActionSpec {
            Id = Id + ".click", Title = Name,
            OnClick = () => context.LogInfo("点击次数 " + (++clicks))
        });
    }

    public void CaptureHotReloadState(IDictionary<string, string> state)
    {
        state[Id + ".clicks"] = clicks.ToString();
    }

    public void RestoreHotReloadState(IDictionary<string, string> state)
    {
        if (state != null && state.TryGetValue(Id + ".clicks", out string text)
            && int.TryParse(text, out int value) && value >= 0) clicks = value;
    }

    public override void Shutdown() { }
}
