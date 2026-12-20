using XingShuRuntime.Engine;

// PluginBase 由本项目的 plugin.json 生成，修改名称或版本只需编辑清单。
public sealed class Plugin : PluginBase
{
    private IXingShuPluginContext context;
    private bool showReminder;
    private string BannerId => Id + ".reminder";

    public override void Initialize(IXingShuPluginContext context)
    {
        this.context = context;
        showReminder = context.Config.GetBool("reminder", true);
        context.RegisterQuickAction(new XingShuQuickActionSpec
        {
            Id = Id + ".toggle",
            Title = "地图提醒",
            Description = "显示或隐藏等待房间的地图提醒",
            IsActive = () => showReminder,
            OnClick = Toggle
        });
        context.RegisterRoomBanner(BannerId, 100, scene =>
            showReminder && scene == PlayerCardScene.RoomWait
                ? new RoomBannerSpec { Text = "出发前记得确认地图" }
                : null);
        context.LogInfo(Name + " 已就绪");
    }

    private void Toggle()
    {
        showReminder = !showReminder;
        context.Config.SetBool("reminder", showReminder);
        context.Config.Save();
    }

    public override void Shutdown()
    {
        context?.UnregisterRoomBanner(BannerId);
        context = null;
    }
}
