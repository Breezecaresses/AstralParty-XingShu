import { PROJECT_SOURCE } from '../../shared/projectSource.ts';
import { SDK_CREATOR_PATH } from '../extensions/sdkSubmission.ts';
export { sdkWorkshopNotice } from '../extensions/sdkSubmission.ts';

const runtime = `${PROJECT_SOURCE}/blob/main/XingShu-Dev/src/XingShu.Runtime/XingShuRuntime`;

export const SDK_LINKS = {
  source: PROJECT_SOURCE,
  docs: `${PROJECT_SOURCE}/blob/main/docs/community-sdk.md`,
  cli: `${PROJECT_SOURCE}/blob/main/tools/xingshu_sdk.py`,
  plugin: `${runtime}/Engine/IXingShuPlugin.cs`,
  pages: `${runtime}/UI/XingShuCenterPluginHost.cs`,
  creatorRoute: SDK_CREATOR_PATH,
  creator: `https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub${SDK_CREATOR_PATH}`,
};

const cli = 'python tools/xingshu_sdk.py';

export const SDK_COMMANDS = {
  demo: `${cli} demo`,
  studio: `${cli} studio HelloParty`,
  deployPreview: `${cli} deploy HelloParty --game "D:\\Games\\AstralParty"`,
  console: `${cli} console HelloParty --game "D:\\Games\\AstralParty" --follow`,
  replayPreview: `${cli} replay tools/community_sdk/examples/replay.json --events`,
  replayRun: `${cli} replay tools/community_sdk/examples/replay.json --run MyPlugin --from-round 2 --events --expect-log "回合 2"`,
  version: `${cli} --version`,
  doctor: `${cli} doctor`,
  create: `${cli} new HelloParty --id com.example.hello`,
  ide: `${cli} ide HelloParty`,
  examples: `${cli} examples`,
  events: `${cli} new MyPlugin --id org.me.plugin --template events`,
  settings: `${cli} new MapSettings --id org.me.mapsettings --template settings`,
  check: `${cli} check HelloParty`,
  test: `${cli} test HelloParty`,
  doctorProject: `${cli} doctor HelloParty`,
  compile: `${cli} check HelloParty --compile`,
  dev: `${cli} dev HelloParty`,
  restore: `${cli} dev HelloParty --restore`,
  pack: `${cli} pack HelloParty`,
  packWithRefs: `${cli} pack HelloParty --refs "D:\\XingShuRefs"`,
  verify: `${cli} check HelloParty/dist/com.example.hello-1.0.0.zip`,
  preflight: `${cli} preflight HelloParty`,
};

export const CONFIG_EXAMPLE = `int count = context.Config.GetInt("loadCount", 0) + 1;
context.Config.SetInt("loadCount", count);
context.Config.Save();
context.LogInfo("HelloParty #" + count);`;

export function sdkTroubleshooting(zh: boolean) {
  return zh ? [
    ['找不到 xingshu_sdk.py', '在源码或 SDK 包中找到 tools 文件夹，在它的上一级目录打开终端。启动器安装目录不包含开发脚本。'],
    ['plugin.json 字段有误', '用小写反向域名作 ID，版本填写三段数字。当前 apiVersion 为 1，platforms 数组可填 windows、android。保留模板字段，打包生成的字段无需手填。'],
    ['check 通过，pack 仍提示缺少引用', 'check 项目默认只做静态检查。用 doctor HelloParty 核对引用来源，再用 check HelloParty --compile 试编译。若设置了 XINGSHU_SDK_REFS 或项目有 references 目录，请检查其中的引用是否完整。'],
    ['同一版本已有不同产物', '发布新版本时请修改 plugin.json 中的 version。反复本地调试用 dev，发行包留在 dist 目录。'],
    ['编译时报 CS0122', '插件无法直接使用宿主内部类。通过 context.RegisterSimplePage 注册页面，创建卡片和开关时用公开的 XingShuCenterPluginHost.CreateCard 和 CreateToggle。'],
    ['游戏里找不到插件', '确认 ZIP 的第一层是插件 ID 文件夹，安装后 plugin.json 和插件 DLL 应在同一目录。检查插件是否已启用，再重启游戏。'],
  ] : [
    ['Cannot find xingshu_sdk.py', 'Open a terminal one level above the tools folder in the source or SDK archive. The launcher installation does not include the SDK script.'],
    ['Invalid plugin.json fields', 'Use a lowercase reverse-domain ID and a three-part version. Set apiVersion to 1 and list windows or android in platforms. Keep the template fields and omit generated fields.'],
    ['check passes but pack reports missing references', 'Project checks are static by default. Run doctor HelloParty to find the selected references and check HelloParty --compile to try a release build. Verify the contents of XINGSHU_SDK_REFS or the project references folder if configured.'],
    ['Another build exists for this version', 'For a new release, change version in plugin.json. Use dev for repeated local tests to keep the release ZIP intact.'],
    ['Compiler error CS0122', 'Internal host classes are inaccessible. Register a page with context.RegisterSimplePage and use the public XingShuCenterPluginHost.CreateCard and CreateToggle helpers.'],
    ['Plugin missing in game', 'The ZIP should start with the plugin ID folder. After installation, plugin.json and the plugin DLL belong in the same directory. Check that the plugin is enabled and restart the game.'],
  ];
}
