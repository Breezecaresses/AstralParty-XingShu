using System.IO;
using XingShuRuntime.Engine;

public sealed class Plugin : PluginBase
{
    private IXingShuPluginContext context;
    public override void Initialize(IXingShuPluginContext value)
    {
        context = value;
        // 安装目录 = 插件根目录 / ID。只在初始化时读取一次资源。
        string file = Path.Combine(context.PluginsDirectory, Id, "assets", "提示.txt");
        string text = File.ReadAllText(file).Trim();
        context.RegisterRoomBanner(Id + ".note", 100, scene =>
            scene == PlayerCardScene.RoomWait ? new RoomBannerSpec { Text = text } : null);
    }

    public override void Shutdown()
    {
        context?.UnregisterRoomBanner(Id + ".note");
        context = null;
    }
}
