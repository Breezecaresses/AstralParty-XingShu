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
  openStudio: `${cli} studio`,
  environment: `${cli} env`,
  visual: `${cli} new VisualNote --id org.me.visualnote --template visual`,
  design: `${cli} design VisualNote`,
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
    ['打开项目时提示没有设计文件', '可视化设计需要 design.json。普通 C# 项目继续用编辑器维护。想试用设计器，请用新建项目向导创建另一个目录。'],
    ['可视化项目提示源码不同步', '先导出草稿、备份外部修改。若只是误删 Plugin.cs，可用「保存并生成」恢复。若文件已改名，请先还原文件名。自定义逻辑请放入 src/Extensions.cs。'],
    ['已保存发行引用，仍提示缺少文件', '运行 env 加上项目目录查看实际引用来源。命令行 --refs、XINGSHU_SDK_REFS 和项目 references/ 依次优先于本机偏好。设置页发行还需要匹配的 Unity UI 模块。'],
    ['plugin.json 字段有误', '用小写反向域名作 ID，版本填写三段数字。当前 apiVersion 为 1，platforms 数组可填 windows、android。保留模板字段，打包生成的字段无需手填。'],
    ['check 通过，pack 仍提示缺少引用', 'check 项目默认只做静态检查。用 doctor HelloParty 核对引用来源，再用 check HelloParty --compile 试编译。若设置了 XINGSHU_SDK_REFS 或项目有 references 目录，请检查其中的引用是否完整。'],
    ['同一版本已有不同产物', '发布新版本时请修改 plugin.json 中的 version。反复本地调试用 dev，发行包留在 dist 目录。'],
    ['编译时报 CS0122', '插件无法直接使用宿主内部类。通过 context.RegisterSimplePage 注册页面，创建卡片和开关时用公开的 XingShuCenterPluginHost.CreateCard 和 CreateToggle。'],
    ['游戏里找不到插件', '确认 ZIP 的第一层是插件 ID 文件夹，安装后 plugin.json 和插件 DLL 应在同一目录。检查插件是否已启用，再重启游戏。'],
  ] : [
    ['Cannot find xingshu_sdk.py', 'Open a terminal one level above the tools folder in the source or SDK archive. The launcher installation does not include the SDK script.'],
    ['Missing design file', 'The visual designer needs design.json. Keep editing ordinary C# projects in your editor. To try the designer, start a separate project with the wizard.'],
    ['Generated source is out of sync', 'Export a draft and back up external edits. Save the design to restore a deleted Plugin.cs. If you renamed the file, restore its name first. Keep custom logic in src/Extensions.cs.'],
    ['References still missing after saving preferences', 'Run env with the project folder to see the active source. The --refs argument, XINGSHU_SDK_REFS and the project references/ folder take precedence over local defaults, in that order. Settings pages also need matching Unity UI modules for release.'],
    ['Invalid plugin.json fields', 'Use a lowercase reverse-domain ID and a three-part version. Set apiVersion to 1 and list windows or android in platforms. Keep the template fields and omit generated fields.'],
    ['check passes but pack reports missing references', 'Project checks are static by default. Run doctor HelloParty to find the selected references and check HelloParty --compile to try a release build. Verify the contents of XINGSHU_SDK_REFS or the project references folder if configured.'],
    ['Another build exists for this version', 'For a new release, change version in plugin.json. Use dev for repeated local tests to keep the release ZIP intact.'],
    ['Compiler error CS0122', 'Internal host classes are inaccessible. Register a page with context.RegisterSimplePage and use the public XingShuCenterPluginHost.CreateCard and CreateToggle helpers.'],
    ['Plugin missing in game', 'The ZIP should start with the plugin ID folder. After installation, plugin.json and the plugin DLL belong in the same directory. Check that the plugin is enabled and restart the game.'],
  ];
}
