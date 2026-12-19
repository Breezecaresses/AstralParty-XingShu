using XingShuRuntime.Engine;
#if !XINGSHU_SIMULATOR
using UnityEngine;
using XingShuRuntime.UI;
#endif

// 真实界面需要 Unity UI 引用。模拟器只验证注册与配置回调。
public sealed class Plugin : PluginBase
{
    private IXingShuPluginContext context;

    public override void Initialize(IXingShuPluginContext value)
    {
        context = value;
        context.RegisterSimplePage(Id + ".settings", Name, Category, Description, 100, parent =>
        {
            bool enabled = context.Config.GetBool("enabled", true);
#if XINGSHU_SIMULATOR
            context.LogInfo("设置页开关 " + enabled);
#else
            XingShuCenterPluginHost.CreatePageScrollContainer(parent, "Main", out var content);
            var card = XingShuCenterPluginHost.CreateCard(content, "Options", 108f);
            var title = XingShuCenterPluginHost.CreateLabel(card, "Title", "房间提醒", 18,
                new Color(0.13f, 0.12f, 0.17f), TextAnchor.MiddleLeft, FontStyle.Bold);
            PlaceRow(title.rectTransform, 12f, 26f);
            var toggle = XingShuCenterPluginHost.CreateToggle(card, "Enabled", "在等待房间显示提示", enabled, Save);
            PlaceRow(toggle.GetComponent<RectTransform>(), 48f, 40f);
#endif
        });
        context.RegisterRoomBanner(Id + ".note", 100, scene =>
            scene == PlayerCardScene.RoomWait && context.Config.GetBool("enabled", true)
                ? new RoomBannerSpec { Text = "设置页可关闭这条提示" } : null);
    }

#if !XINGSHU_SIMULATOR
    // 卡片没有自动布局。左右各留 20 像素，两行宽度随面板一起变化。
    private static void PlaceRow(RectTransform row, float top, float height)
    {
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, -top);
        row.sizeDelta = new Vector2(-40f, height);
    }
#endif

    private void Save(bool enabled)
    {
        if (context == null) return;
        context.Config.SetBool("enabled", enabled);
        context.Config.Save();
    }

    public override void Shutdown()
    {
        context?.UnregisterRoomBanner(Id + ".note");
        context = null;
    }
}
