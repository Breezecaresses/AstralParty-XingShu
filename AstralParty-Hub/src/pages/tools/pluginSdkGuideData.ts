export const WORKSHOP_MODS_URL =
  'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/mods';

export const WORKSHOP_PLUGIN_GUIDE_URL =
  'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/plugin-guide';

export interface GuideFeatureCard {
  title: string;
  body: string;
}

export const GUIDE_FEATURES: GuideFeatureCard[] = [
  {
    title: '1. 独立引擎 v2 与 DLL 自动发现',
    body: '将编译好的 C# 插件放入 xingshu/plugins/*.dll（兼容 PC 与安卓 HybridCLR），实现 IXingShuPlugin 接口即可自动加载、隔离异常并支持在「插件与引擎」页一键启停。',
  },
  {
    title: '2. 双皮肤 UI 与标准徽章插槽',
    body: '通过 IXingShuPluginContext 挂载双皮肤设置页（RegisterSimplePage / RegisterSettingsPage）、怪物头顶双行徽章（RegisterMonsterHeadBadge）与房间/局内玩家卡徽章（RegisterPlayerCardBadge）。',
  },
  {
    title: '3. 命名空间配置与只读事件总线',
    body: '提供隔离持久化配置 context.Config、悬浮球快捷按钮 RegisterQuickAction 与回合/技能/行动只读事件总线 context.Events，单个外部插件异常熔断不影响核心引擎稳定。',
  },
];

export const SIMPLE_PAGE_SNIPPET = `using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using UnityEngine;
using UnityEngine.UI;

// 将编译后的 DLL 放入游戏目录 xingshu/plugins/ 即可由星枢独立核心引擎 v2 自动发现并隔离加载：
[XingShuPlugin(
    id: "com.example.my-helper",
    name: "示例战术助手",
    version: "1.0.0",
    author: "Community",
    description: "通过星枢核心引擎 v2 接入双皮肤设置页与棋盘徽章位")]
public sealed class MyHelperPlugin : IXingShuPlugin
{
    public string Id => "com.example.my-helper";
    public string Name => "示例战术助手";
    public string Version => "1.0.0";
    public string Author => "Community";
    public string Description => "通过星枢核心引擎 v2 接入双皮肤设置页与棋盘徽章位";
    public string Category => "扩展插件";

    private IXingShuPluginContext _ctx;

    public void Initialize(IXingShuPluginContext context)
    {
        _ctx = context;

        // 1. 注册双皮肤（原版 + 毛玻璃 v2）设置页
        context.RegisterSimplePage(
            id: Id,
            title: Name,
            category: Category,
            subtitle: "自动同步侧栏导航与皮肤配色",
            order: 20,
            buildContent: contentRoot =>
            {
                var card = XingShuViewCardHelper.CreateCardContainer(
                    contentRoot, "Card_MyHelper", 136f, featureHeader: true);

                Text title = XingShuUIFactory.CreateText(
                    card, "Title", "我的自定义优化模块", 17,
                    XingShuGlassSkin.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
                XingShuViewCardHelper.PlaceTopLeft(
                    title.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 26f));

                bool enabled = context.Config.GetBool("enabled", true);
                Toggle toggle = XingShuUIFactory.CreateToggle(
                    card, "EnableToggle", "启用优化功能", enabled,
                    val => { context.Config.SetBool("enabled", val); context.Config.Save(); });
                XingShuViewCardHelper.PlaceTopRight(
                    toggle.GetComponent<RectTransform>(), new Vector2(-20f, -14f), new Vector2(180f, 32f));
            });

        // 2. 可选：向怪物头顶徽章位或房间玩家卡注册独立标签（与击飞预测/信誉分互不遮挡）
        context.RegisterMonsterHeadBadge(Id + ".badge", order: 30, monster =>
            context.Config.GetBool("enabled", true) ? "[color=#38BDF8]自定义标注[/color]" : null);
    }

    public void Shutdown()
    {
        _ctx?.UnregisterMonsterHeadBadge(Id + ".badge");
    }
}`;

export const INTERFACE_SNIPPET = `using XingShuRuntime.UI;
using UnityEngine;

public sealed class MyAdvancedPluginPage : IXingShuExternalPage
{
    public string Id => "com.example.advanced";
    public string Title => "高级战术面板";
    public string Category => "外部扩展";
    public string Subtitle => "完整生命周期控制的独立插件页面";
    public int Order => 30;

    private MyPluginView _view;

    public GameObject BuildView(Transform contentParent)
    {
        _view = new MyPluginView(contentParent);
        return _view.Root;
    }

    public void OnSync()
    {
        _view?.Sync();
    }
}

// 注册与热卸载：
var page = new MyAdvancedPluginPage();
XingShuCenterPluginHost.RegisterPage(page);
// XingShuCenterPluginHost.UnregisterPage(page.Id);`;

export const XSPKG_MANIFEST_SNIPPET = `{
  "format": "xingshu-xspkg-v1",
  "id": "author.my-optimization-mod",
  "name": "我的优化扩展包",
  "version": "1.0.0",
  "category": "optimization",
  "platforms": ["STEAM_CN", "TAPTAP", "BILIBILI", "WEGAME", "ANDROID_CN"],
  "entryAssembly": "MyPlugin.dll",
  "description": "兼容星枢功能中心毛玻璃 v2 宿主的扩展模组"
}`;
