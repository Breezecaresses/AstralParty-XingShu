using XingShuRuntime.Engine;

// 同一轮可能收到多次通知。只在本实例观察到不同轮次时更新。
public sealed class Plugin : PluginBase
{
    private IXingShuPluginContext context;
    private int lastRound = -1;

    public override void Initialize(IXingShuPluginContext value)
    {
        context = value;
        context.Events.RoundStarted += OnRound;
    }

    private void OnRound(int round)
    {
        if (round == lastRound) return;
        lastRound = round;
        context.LogInfo("回合 " + round);
    }

    public override void Shutdown()
    {
        if (context != null) context.Events.RoundStarted -= OnRound;
        context = null;
    }
}
