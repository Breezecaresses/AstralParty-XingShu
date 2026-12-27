import { useEffect, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { BookOpen, Braces, Check, ChevronDown, Code2, Copy, Download, ExternalLink, PackageOpen, Puzzle, Terminal, Wrench } from 'lucide-react';
import { Link } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { assetUrl, isTauriRuntime, openExternalUrl } from '../../shared/runtime';
import { CONFIG_EXAMPLE, SDK_COMMANDS, SDK_LINKS, sdkTroubleshooting, sdkWorkshopNotice } from './pluginSdkGuideData';
import './pluginSdkGuide.css';

declare const __COMMUNITY_SDK_ARCHIVE__: string;
const sdkArchive = typeof __COMMUNITY_SDK_ARCHIVE__ === 'string' ? __COMMUNITY_SDK_ARCHIVE__ : '';
// Use the emitted asset, including for a standalone Hub that fell back to the source link.
const kit = /(?:^|\/)XingShu-SDK-(Portable|Full)-win-x64-[0-9a-f]{12}\.zip$/.exec(sdkArchive)?.[1];
const downloadName = kit ? `XingShu-SDK-${kit}-win-x64.zip` : 'XingShu-SDK.zip';

function downloadLabel(zh: boolean) {
  if (kit === 'Full') return zh ? '下载 SDK 完整版' : 'Download full SDK';
  if (kit === 'Portable') return zh ? '下载 SDK 便携版' : 'Download portable SDK';
  return zh ? '下载 SDK 源码包' : 'Download SDK source';
}

export async function copySdkSnippet(text: string, code: HTMLElement | null): Promise<'copied' | 'manual'> {
  try {
    await navigator.clipboard.writeText(text);
    return 'copied';
  } catch {
    // Non-secure browser contexts and restricted WebViews can deny clipboard access.
    if (code?.isConnected) code.ownerDocument.getSelection()?.selectAllChildren(code);
    return 'manual';
  }
}

function CopyBlock({ text: snippet, zh, example = false }: { text: string; zh: boolean; example?: boolean }) {
  const text = kit && !example ? snippet.replace(/^python /, '.\\runtime\\python.exe ') : snippet;
  const [state, setState] = useState<'idle' | 'copied' | 'manual'>('idle');
  const code = useRef<HTMLElement>(null);

  useEffect(() => {
    if (state !== 'copied') return;
    const timeout = window.setTimeout(() => setState('idle'), 1800);
    return () => window.clearTimeout(timeout);
  }, [state]);

  async function copy() {
    setState(await copySdkSnippet(text, code.current));
  }

  return (
    <div className={example ? 'sdk-code is-example' : 'sdk-code'}>
      <pre><code ref={code}>{example ? text : text.split(/(--[a-z][a-z-]*)/g).map((part, index) =>
        index % 2 ? <span className="sdk-option" key={index}>{part}</span> : part
      )}</code></pre>
      <button type="button" onClick={copy} aria-label={`${zh ? '复制' : 'Copy'} ${example ? 'C#' : text}`}>
        {state === 'copied' ? <Check size={14} /> : <Copy size={14} />}
        <span aria-live="polite">
          {state === 'copied' ? (zh ? '已复制' : 'Copied') : (zh ? '复制' : 'Copy')}
        </span>
      </button>
      {state === 'manual' && <small role="status">{zh ? '剪贴板不可用，请手动复制。' : 'Clipboard unavailable. Copy the text manually.'}</small>}
    </div>
  );
}

function GuideLink({ href, children }: { href: string; children: ReactNode }) {
  const [failed, setFailed] = useState(false);
  async function open(event: MouseEvent<HTMLAnchorElement>) {
    if (!isTauriRuntime()) return;
    event.preventDefault();
    try {
      await openExternalUrl(href);
      setFailed(false);
    } catch {
      setFailed(true);
    }
  }

  return (
    <>
      <a href={href} target="_blank" rel="noopener noreferrer" onClick={open}>
        {children}<ExternalLink size={13} aria-hidden />
      </a>
      {failed && <code role="status">{href}</code>}
    </>
  );
}

// The desktop router has no creator page. The workshop uses its own in-app route.
export function PluginSdkGuidePage({ web = false }: { web?: boolean }) {
  const zh = useTranslation().locale === 'zh-CN';
  const submit = zh ? '查看工坊投稿表单' : 'View Workshop form';

  return (
    <div className="sdk-guide">
      <header className="sdk-intro">
        <div>
          <div className="sdk-kicker"><Puzzle size={15} /> XingShu SDK 1.4.0 · C#</div>
          <h1>{zh ? '开发你的第一个星枢插件' : 'Build your first XingShu plugin'}</h1>
          <p>{zh
            ? '用可视化工具给等待房间加一条提醒，或从下方的 HelloParty 示例开始写 C#。'
            : 'Design a reminder for the waiting room or start coding with the HelloParty sample below.'}</p>
        </div>
        <div className="sdk-actions">
          {sdkArchive && (
            <a className="sdk-download" href={assetUrl(sdkArchive)} download={downloadName}>
              <Download size={16} />{downloadLabel(zh)}
            </a>
          )}
          <GuideLink href={SDK_LINKS.source}><Code2 size={16} />{zh ? '获取源码' : 'Source code'}</GuideLink>
          <GuideLink href={SDK_LINKS.docs}><BookOpen size={16} />{zh ? '开发文档' : 'SDK docs'}</GuideLink>
        </div>
      </header>

      <div className="sdk-columns">
        <section className="sdk-panel sdk-workflow">
          <h2><Terminal size={18} />{zh ? '可视化入门' : 'Visual quick start'}</h2>
          {kit ? <>
            <p>{zh
              ? '在 Windows x64 上完整解压可信的 SDK，阅读 COMPONENT-TERMS.txt，双击「启动星枢 SDK.cmd」。首次启动会请你确认组件许可。'
              : 'Extract the entire trusted SDK on Windows x64. Read COMPONENT-TERMS.txt and double-click “启动星枢 SDK.cmd”. Review the component terms on first launch.'}</p>
            <p>{kit === 'Full'
              ? (zh ? '已包含 Python、Tk 和 .NET SDK，可离线编译和试跑。正式发行仍需匹配的本机游戏引用。'
                : 'Python, Tk and the .NET SDK are included for offline builds and test runs. Release plugins may need matching local game references.')
              : (zh ? '已包含 Python 和 Tk。编译和试跑还需本机正式版 .NET SDK 8+。'
                : 'Python and Tk are included. Install a stable .NET SDK 8+ to build and test plugins.')}</p>
            <p>{zh ? '也可在含 runtime 和 tools 的目录打开终端，运行下方命令。' : 'For the commands below, open a terminal in the folder containing runtime and tools.'}</p>
          </> : <p>{zh
            ? '解压可信的 SDK 源码包，在含 tools 文件夹的根目录打开终端。设计器需要带 Tk 的 Python 3.10+，编译和试跑插件还需要正式版 .NET SDK 8+。'
            : 'Extract a trusted SDK archive and open a terminal next to the tools folder. The designer uses Python 3.10+ with Tk. Building and running plugins also requires a stable .NET SDK 8+.'}</p>}
          {!sdkArchive && <p>{zh
            ? '开发预览或未附带 SDK 的版本请点「获取源码」，下载并解压含 tools/xingshu_sdk.py 的仓库源码。'
            : 'In development previews or builds without an SDK ZIP, use Source code. Download and extract the repository containing tools/xingshu_sdk.py.'}</p>}
          <CopyBlock zh={zh} text={SDK_COMMANDS.openStudio} />
          <p>{zh
            ? '在本机开发者窗口点「开发环境」检查依赖，可自动选择 SDK 并保存本机偏好。新建和预览设计无需安装游戏。'
            : 'Open the local developer window and check Development environment. It can select an SDK and save local preferences. You can create and preview a design without the game.'}</p>
          <p><strong>{zh ? '新建项目向导　' : 'Project wizard · '}</strong>{zh
            ? '填写名称和署名，核对自动生成的 ID 和目标平台。保留默认的快捷开关、房间横幅和事件规则，选好保存位置和新目录名，点「创建并设计」。'
            : 'Enter a name and author, then check the suggested ID and target platforms. Keep the default quick toggle, room banner and event rule. Choose a new folder and start designing.'}</p>
          <p><strong>{zh ? '界面设计　' : 'UI editor · '}</strong>{zh
            ? '选中房间横幅，修改提示语。拖动调整控件顺序，切换手机宽度和毛玻璃查看布局示意。实际效果请在游戏里确认。'
            : 'Select the room banner and edit its message. Drag to reorder controls and preview a phone width or glass theme. Check the final appearance in game.'}</p>
          <p><strong>{zh ? '事件规则　' : 'Event rules · '}</strong>{zh
            ? '将回合开始规则的轮次条件改为「等于」，比较值填 2。保持开关开启，用「试用规则」分别触发第 1 和第 2 轮，只有第 2 轮应记录日志。点「保存并生成」同步设计和源码。'
            : 'Set the round-start condition to equal 2. Leave the switch on and try rounds 1 and 2 in the rule tester. Only round 2 should log a message. Save and generate to sync the design and source.'}</p>
          <details>
            <summary>{zh ? '命令行创建和检查可视化项目' : 'Create and check a visual project from the CLI'}<ChevronDown size={16} /></summary>
            <p>{zh
              ? '用 env 预检环境，再在新目录创建独立的 VisualNote 示例。design 核对 design.json 与 Plugin.cs 是否一致。这三步无需 Tk，不编译或运行插件。'
              : 'Inspect the environment with env, then create VisualNote in a new folder. The design command checks that design.json and Plugin.cs agree. These steps require no Tk and do not compile or run plugins.'}</p>
            <CopyBlock zh={zh} text={SDK_COMMANDS.environment} />
            <CopyBlock zh={zh} text={SDK_COMMANDS.visual} />
            <CopyBlock zh={zh} text={SDK_COMMANDS.design} />
          </details>
          <h3 className="sdk-steps">{zh ? '一条命令试跑 C# 示例' : 'Try the C# sample'}</h3>
          <CopyBlock zh={zh} text={SDK_COMMANDS.demo} />
          <p>{zh
            ? 'demo 在新目录 HelloParty 里建立工程并运行随包示例。具备编译引用时会把示例包放入 dist/demo。不会安装到游戏。'
            : 'This creates HelloParty and runs the bundled sample. With compatible references it also builds a ZIP in dist/demo. Nothing is installed in your game.'}</p>
          <h3 className="sdk-steps">{zh ? '分步开发' : 'Step by step'}</h3>
          <p>{zh
            ? '跑通 demo 后，可修改 HelloParty/Plugin.cs 的提示语，从第 3 步继续练习。'
            : 'After demo, edit the reminder in HelloParty/Plugin.cs and continue practicing from step 3.'}</p>
          <p><strong>{zh ? '准备发布自己的作品？' : 'Publishing your own work? '}</strong>{zh
            ? '请先在 plugin.json 中替换示例 ID com.example.hello 和默认署名 Community。同 ID 的插件会共用目录与配置，可能互相覆盖。'
            : 'Replace the sample ID com.example.hello and default author Community in plugin.json first. Plugins with the same ID share a folder and settings and can overwrite each other.'}</p>
          <ol>
            <li>
              <h3>{zh ? '检查环境' : 'Check your environment'}</h3>
              <CopyBlock zh={zh} text={SDK_COMMANDS.doctor} />
              <details>
                <summary>{zh ? '确认 SDK 版本' : 'Check the SDK version'}<ChevronDown size={16} /></summary>
                <p>{zh
                  ? '随构建提供的 SDK 对应该次构建，优先看解压后的 docs/community-sdk.md。在线文档与接口链接跟随 GitHub main，内容可能更新。'
                  : 'Bundled SDKs match their build. Start with docs/community-sdk.md in your archive. Online docs and API links track GitHub main and may differ.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.version} />
              </details>
            </li>
            <li>
              <h3>{zh ? '创建示例项目' : 'Create the sample project'}</h3>
              <CopyBlock zh={zh} text={SDK_COMMANDS.create} />
              <p>{zh
                ? '在 HelloParty/Plugin.cs 修改提示语。发布自己的插件时，请从创建项目起就使用唯一 ID。'
                : 'Edit the reminder in HelloParty/Plugin.cs. For your own plugin, use a unique ID from the start.'}</p>
              <details>
                <summary>{zh ? '可选 · 在编辑器中启用代码提示' : 'Optional · Enable code completion'}<ChevronDown size={16} /></summary>
                <CopyBlock zh={zh} text={SDK_COMMANDS.ide} />
                <p>{zh ? '在编辑器中打开生成的 ' : 'Open the generated '}
                  <code>HelloParty/XingShu.Plugin.csproj</code>
                  {zh ? '。需要完整引用时，在 ide 命令末尾添加 --refs 和引用目录。发布仍用 pack。' : ' in your editor. For full references, append --refs and the references directory to the ide command. Use pack for releases.'}</p>
              </details>
              <details>
                <summary>{zh ? '可选 · 另建一个事件示例' : 'Optional · Create an event sample'}<ChevronDown size={16} /></summary>
                <p>{zh ? '列出模板，再用自己的 ID 创建独立项目。后续命令请把 HelloParty 换成 MyPlugin。' : 'List templates, then create a separate project with your own ID. Replace HelloParty with MyPlugin in later commands.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.examples} />
                <CopyBlock zh={zh} text={SDK_COMMANDS.events} />
              </details>
            </li>
            <li>
              <h3>{zh ? '检查项目，再测试' : 'Check the project, then test'}</h3>
              <p>{zh
                ? 'check 检查项目结构。test 会在本机运行插件代码，只测试可信源码。桌面和移动标志各在独立进程中启停两轮。看到两条 PASS 后，仍需实测画面和设备兼容性。'
                : 'check validates the project structure. test runs plugin code locally, so only test trusted source. It runs two cycles in separate desktop and mobile simulations. Two PASS messages still leave actual UI and device compatibility to verify.'}</p>
              <CopyBlock zh={zh} text={SDK_COMMANDS.check} />
              <CopyBlock zh={zh} text={SDK_COMMANDS.test} />
              <details>
                <summary>{zh ? '项目诊断与反复试打包' : 'Project diagnostics and repeat builds'}<ChevronDown size={16} /></summary>
                <p>{zh ? '检查项目环境。用 check --compile 验证发行引用，在临时目录编译和试装。' : 'Check the project environment. Use check --compile to build with release references and test installation in a temporary directory.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.doctorProject} />
                <CopyBlock zh={zh} text={SDK_COMMANDS.compile} />
                <p>{zh ? '用 dev 在 dist/dev 中反复试打包，不覆盖发行包。有两个不同的预览包时，用 --restore 切回上一个预览。两条命令都不会改动游戏。' : 'Use dev for repeated previews in dist/dev, separate from your release ZIP. After two different previews, use --restore to switch back. Both commands leave your game untouched.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.dev} />
                <CopyBlock zh={zh} text={SDK_COMMANDS.restore} />
              </details>
            </li>
            <li>
              <h3>{zh ? '编译并核对 ZIP' : 'Build and verify the ZIP'}</h3>
              <p>{zh
                ? 'Windows 已有 .NET Framework 4.x 时，示例可直接打包，无需游戏文件。'
                : 'On Windows with .NET Framework 4.x, the sample builds without any game files.'}</p>
              <CopyBlock zh={zh} text={SDK_COMMANDS.pack} />
              <details>
                <summary>{zh ? '进阶打包 · 完整 UI、游戏类型或其他系统' : 'Advanced build · Full UI, game types or other systems'}<ChevronDown size={16} /></summary>
                <p>{zh ? '这种情况请改用下面的命令。按开发文档准备匹配的引用文件，把 ' : 'Use this command instead. Follow the docs to prepare matching local references. Replace '}
                  <code>D:\XingShuRefs</code>{zh ? ' 换成本机路径。' : ' with your folder.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.packWithRefs} />
              </details>
              <p>{zh ? '按示例检查生成的压缩包。改过 ID 或版本时，用 dist 里的实际文件名。' : 'Verify the archive. If you changed the ID or version, use the actual filename from dist.'}</p>
              <CopyBlock zh={zh} text={SDK_COMMANDS.verify} />
              <p>{zh ? '插件含有 DLL，通用模组拖入检查会拒绝。上面的 check 只读原包，在临时目录试装，不改动游戏。' : 'The generic drag-and-drop inspector rejects DLLs. The check command reads your plugin ZIP and tries installation in a temporary folder, leaving your game untouched.'}</p>
            </li>
            <li>
              <h3>{zh ? '在 PC 游戏内临时验证' : 'Try a temporary install on PC'}</h3>
              <p>{zh
                ? '在 SDK 根目录打开开发者窗口。选择项目和含游戏 EXE 的目录，退出游戏后点「部署并查看日志」。核对版本和文件变化后确认，工具会切到控制台。再从原启动器启动游戏。'
                : 'Open the local developer window from the SDK root. Pick the project and the folder containing the game executable. Exit the game, choose Deploy and view logs, review the changes and confirm. Start the game from your usual launcher.'}</p>
              <CopyBlock zh={zh} text={SDK_COMMANDS.studio} />
              <details>
                <summary>{zh ? '部署预览、日志与恢复' : 'Preview, logs and rollback'}<ChevronDown size={16} /></summary>
                <p>{zh
                  ? '窗口需要 Python 的 Tk 组件。也可在终端运行以下命令，把示例路径换成游戏目录。deploy 默认只预览，追加 --apply 才会写入。仅管理这个项目部署的开发版。'
                  : 'The window needs Python with Tk. For terminal use, replace the example folder with the game directory. Deployment is preview-only until you add --apply. Only development copies owned by this project can be replaced.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.deployPreview} />
                <p>{zh
                  ? '用 console 跟随本插件日志，Ctrl+C 停止。对照磁盘版本和最近激活记录，分享前检查隐私信息。退出游戏后可恢复上版，撤回首次部署时用户配置也会移至备份目录。'
                  : 'Use console to follow plugin logs. Press Ctrl+C to stop. Compare the disk version with the last activation and check for private data before sharing. Exit the game before restoring. Undoing the first install moves user settings to the backup too.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.console} />
              </details>
              <details>
                <summary>{zh ? '用对局回放验证事件' : 'Test callbacks with a replay'}<ChevronDown size={16} /></summary>
                <p>{zh
                  ? '先预览随包的两轮模拟记录，也可换成原始 .rep 或星枢导出的完整分析 JSON。事件会匿名化，缺少编号的技能会跳过。原文件请放在 fixtures/ 或工程外，避免通过 assets/ 发布。'
                  : 'Preview the two-round sample or use a local .rep or a full XingShu analysis JSON. Events use aliases and skip skills without IDs. Keep originals in fixtures/ or outside the project. Files in assets/ ship with the plugin.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.replayPreview} />
                <p>{zh
                  ? '有些战报从开局快照开始，首轮有行动却没有 RoundStarted。先在预览里找到明确的轮次开始事件，再选择要验证的轮次。'
                  : 'Some reports start with a snapshot. The first round can include actions without a RoundStarted event. Choose a round that shows this event in the preview.'}</p>
                <p>{zh
                  ? '用上面的事件示例 MyPlugin 验证第 2 轮回调。--expect-log 要求收到示例打印的完整日志。省略它时，PASS 只表示派发过程没有报错。--run 仅用于可信项目。'
                  : 'Test the second-round callback in the MyPlugin events example. Keep the quoted log text exactly as printed by the sample. Without --expect-log, PASS only means dispatch completed without errors. Only pass trusted projects to --run.'}</p>
                <CopyBlock zh={zh} text={SDK_COMMANDS.replayRun} />
              </details>
              <h4>{zh ? '手动安装' : 'Manual installation'}</h4>
              <p>{zh
                ? '选择已启用星枢核心的游戏，退出后把 ZIP 顶层的 ID 文件夹解压到游戏目录下的 xingshu/plugins/。示例目录里应同时看到 plugin.json 和插件 DLL。'
                : 'Close the game with XingShu enabled. Extract the top-level ID folder from the ZIP into xingshu/plugins/ under the game directory. Check for plugin.json and the plugin DLL together in this sample folder.'}</p>
              <code className="sdk-path">xingshu/plugins/com.example.hello/</code>
              <p>{zh
                ? '重启游戏，按 F1 打开功能中心，在「插件与引擎」确认已启用。默认示例只在等待房间（RoomWait）顶部显示「出发前记得确认地图」，选角和战斗时不显示。'
                : 'Restart and open the Center (F1 by default). Check Plugins & Engine. The default reminder appears near the top of the waiting room (RoomWait), outside character selection and battles.'}</p>
              <p>{zh
                ? '部分已发布的 PC 核心不会在悬浮球中显示外部快捷按钮。能看到横幅但没有按钮时，用 test 检查开关回调。'
                : 'Some released PC cores omit external quick actions from the floating menu. If the banner appears without a button, use test to check the callback.'}</p>
              <p>{zh
                ? '手动安装和工具部署选一种即可。请勿覆盖同 ID 目录。验证后退出游戏，仅移走自己手动放入的测试目录。工坊安装的版本请回原渠道管理。'
                : 'Choose either manual installation or SDK deployment. Avoid overwriting an existing ID folder. After testing, exit the game and move out only the folder you installed manually. Manage Workshop installations through the original channel.'}</p>
            </li>
            <li>
              <h3>{zh ? '投稿前检查' : 'Prepare for submission'}</h3>
              <p>{zh
                ? '核对专属 ID、署名和版本，记录实测的游戏版本与渠道。只提交 pack 生成的发行 ZIP，不含宿主 DLL，最大 32 MiB。'
                : 'Verify your ID, author and version. Record the game version and channels tested. Submit only the release ZIP from pack, up to 32 MiB, without host DLLs.'}</p>
              <CopyBlock zh={zh} text={SDK_COMMANDS.preflight} />
              <p className="sdk-notice" role="note">{sdkWorkshopNotice(zh)}</p>
              <div className="sdk-links">
                {web
                  ? <Link to={SDK_LINKS.creatorRoute}>{submit}</Link>
                  : <GuideLink href={SDK_LINKS.creator}>{submit}</GuideLink>}
              </div>
            </li>
          </ol>
        </section>

        <aside>
          <section className="sdk-panel">
            <h2><Braces size={18} />{zh ? '认识项目文件' : 'Project files'}</h2>
            <dl>
              <dt>design.json</dt>
              <dd>{zh ? '保存控件和规则。共享项目时请一并保留 .xingshu-designer 标记。' : 'Stores controls and rules. Keep the .xingshu-designer marker when sharing a project.'}</dd>
              <dt>src/Extensions.cs</dt>
              <dd>{zh ? '自定义 C# 逻辑写在这里。可在 OnBeforeSettings 中迁移旧配置。重新生成时会保留本文件。' : 'Add custom C# here and migrate preferences in OnBeforeSettings. Regeneration preserves this file.'}</dd>
              <dt>Plugin.cs</dt>
              <dd>{zh ? 'HelloParty 示例在 Initialize 注册按钮和横幅，在 Shutdown 注销横幅。可视化项目请勿直接修改此文件。' : 'HelloParty registers the button and banner in Initialize and removes the banner in Shutdown. Keep this file generated in visual projects.'}</dd>
              <dt>plugin.json</dt>
              <dd>{zh ? '设置 ID、名称、版本和作者。工具会生成 PluginBase，打包时自动写入 file、assembly 和 sha256。' : 'Set the ID, name, version and author. The SDK generates PluginBase and fills in file, assembly and sha256 when packaging.'}</dd>
              <dt>README.md</dt>
              <dd>{zh ? '记录用法、适用版本和已知限制。' : 'Document usage, supported versions and limitations.'}</dd>
            </dl>
            <details>
              <summary>{zh ? '示例 · 记录加载次数' : 'Example · Count plugin loads'}<ChevronDown size={16} /></summary>
              <p>{zh ? '可选。在 HelloParty/Plugin.cs 的 Initialize 方法中加入这段 C#，保存计数并写入日志。' : 'Optional. Paste this C# into Initialize in HelloParty/Plugin.cs to save the count and log it.'}</p>
              <CopyBlock zh={zh} text={CONFIG_EXAMPLE} example />
              <p>{zh ? 'Save() 会保存所有键。若想观察未保存的结果，需同时注释此处和 Toggle() 里的 Save()，试完后恢复。' : 'Save() stores all keys. To test without saving, temporarily comment out both this call and the one in Toggle(). Restore both when done.'}</p>
            </details>
            <div className="sdk-links">
              <GuideLink href={SDK_LINKS.plugin}>{zh ? '插件接口' : 'Plugin API'}</GuideLink>
              <GuideLink href={SDK_LINKS.pages}>{zh ? '页面接口' : 'Page API'}</GuideLink>
              <GuideLink href={SDK_LINKS.cli}>{zh ? '工具源码' : 'CLI source'}</GuideLink>
            </div>
          </section>

          <section className="sdk-panel">
            <h2><Wrench size={17} />{zh ? '常见问题' : 'Troubleshooting'}</h2>
            {sdkTroubleshooting(zh).map(([question, answer]) => (
              <details key={question}>
                <summary>{question}<ChevronDown size={16} /></summary>
                <p>{answer}</p>
              </details>
            ))}
          </section>

          <section className="sdk-panel">
            <h2><PackageOpen size={18} />{zh ? '设置页与事件' : 'Settings pages and events'}</h2>
            <p>{zh
              ? '需要设置入口时，用自己的 ID 另建 settings 项目。发行时需要真实 Unity UI 引用。'
              : 'For a settings page, create a separate settings project with your own ID. Release builds need real Unity UI references.'}</p>
            <CopyBlock zh={zh} text={SDK_COMMANDS.settings} />
            <p>{zh
              ? '当前核心把外部页面按标题列在「插件与引擎」之后。导航位置由引擎维护，category 不会创建分组，order 只影响外部页面之间的顺序。'
              : 'The current core lists external page titles after Plugins & Engine. The engine controls placement. category does not create a group, and order only sorts external pages relative to each other.'}</p>
            <details>
              <summary>{zh ? '如何创建页面布局？' : 'How do I lay out the page?'}<ChevronDown size={16} /></summary>
              <p>{zh
                ? '用 context.RegisterSimplePage 注册。通过 XingShuCenterPluginHost 的公开方法 CreatePageScrollContainer、CreateCard 添加滚动容器和卡片，再用 RectTransform 摆放控件。'
                : 'Register with context.RegisterSimplePage. Use the public XingShuCenterPluginHost methods CreatePageScrollContainer and CreateCard, then position controls using RectTransform.'}</p>
              <p>{zh ? '直接实现 IXingShuExternalPage 时，注意这两个成员。' : 'For IXingShuExternalPage implementations, check these signatures.'}</p>
              <code className="sdk-path">bool IsAvailable()<br />void BuildContent(GameObject parent)</code>
            </details>
            <p>{zh
              ? '回合事件可能重复。当前核心尚未接通 MapEventTriggered，模拟器也不发送该地图事件。'
              : 'Round events can repeat. The current core has no live source for MapEventTriggered, and the simulator does not emit it.'}</p>
          </section>
        </aside>
      </div>
    </div>
  );
}

export default PluginSdkGuidePage;
