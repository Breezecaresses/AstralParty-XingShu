using XingShuRuntime.Engine;

// 将旧 static Install 的逻辑移进实例方法。不要保留第二个静态入口。
// 将静态字段改为实例字段，用 context 注册，关闭时释放自己的资源。
public sealed class Plugin : PluginBase
{
    private IXingShuPluginContext context;
    public override void Initialize(IXingShuPluginContext value)
    {
        context = value;
        context.RegisterQuickAction(new XingShuQuickActionSpec {
            Id = Id + ".status", Title = Name, OnClick = ShowStatus
        });
    }
    private void ShowStatus() => context?.LogInfo("运行中 " + Version);
    public override void Shutdown() { context = null; }
}
