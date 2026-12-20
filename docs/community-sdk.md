# 星枢社区插件 SDK 1.1.0

用 C# 写一个地图提醒。进入等待房间后先看横幅。在支持外部快捷操作的菜单里点击“地图提醒”可以关闭提示，下次启动时插件会记住这个选择。部分已发布的 PC 核心在默认菜单里不显示外部按钮，离线测试通过后仍需核对玩家使用的核心版本。重要开关建议同时提供设置页。

**适用范围**　星枢引擎 2.1、插件 API 1，单入口 C# 插件。准备 Python 3.10+ 和正式版 .NET SDK 8+。工具直接调用 SDK 自带的 Roslyn，使用 C# 11，无需构建启动器、下载 NuGet 包或启动游戏。只有 .NET 运行时的电脑还需安装 SDK。

## 第一次试跑

从网页或启动器的插件指南下载 SDK 源码包，也可使用完整仓库。解压可信源码后，在包含 `tools/` 和 `XingShu-Dev/` 的目录打开终端。Windows 可把 `python` 换成 `py -3`，其他系统可用 `python3`。

```sh
python tools/xingshu_sdk.py --version
python tools/xingshu_sdk.py demo
```

`demo` 新建 `HelloParty/`、生成编辑器工程并在本机运行随包示例。看到 `desktop` 和 `mobile` 各一行 `PASS`，就完成了离线试跑。能编译发行包时，示例 ZIP 会单独放入 `HelloParty/dist/demo/`。已有同名目录会保留，可用 `demo HelloParty2` 另建一个。

打开 `HelloParty/Plugin.cs`，修改“出发前记得确认地图”，再运行下面两条命令。在 `[RoomWait]` 日志里找新文字。默认开关应先从 True 变成 False，复开后从 False 变回 True。

```sh
python tools/xingshu_sdk.py check HelloParty
python tools/xingshu_sdk.py test HelloParty
```

**只对可信源码执行 `test`。** 它会以当前用户权限运行 C#，插件能访问本机文件和网络。模拟器不提供沙箱。

## 从模板开始自己的作品

已用 `demo` 建好项目时可以继续修改，跳过 `new`。准备发布前，先把 `plugin.json` 里的 `com.example.hello` 和 `Community` 换成自己的插件 ID 与署名。同 ID 会共用目录、配置和部分注册项，可能互相覆盖。更新同一作品应沿用原 ID。

```sh
python tools/xingshu_sdk.py examples
python tools/xingshu_sdk.py new HelloParty --id org.starlake.mapnote
python tools/xingshu_sdk.py new MyPlugin --id org.me.plugin --template events
```

上面是两个独立项目。请换成自己的 ID，下文以 `HelloParty` 为例。

| 模板 | 可以学到什么 |
| --- | --- |
| [reminder](../tools/community_sdk/Plugin.cs)（默认） | 注册快捷按钮与房间横幅，保存开关，退出时注销横幅 |
| [events](../tools/community_sdk/examples/events.cs) | 订阅与取消订阅回合事件，忽略连续重复的轮次 |
| [assets](../tools/community_sdk/examples/assets.cs) | 从 `PluginsDirectory/<id>/assets/提示.txt` 读取随包资源 |
| [settings](../tools/community_sdk/examples/settings.cs) | 创建设置页、卡片和开关。模拟时输出日志，发行需要匹配的 Unity UI 引用 |
| [migration](../tools/community_sdk/examples/migration.cs) | 迁移旧配置键，热重载时移交内存中的点击计数 |
| [legacy](../tools/community_sdk/examples/legacy.cs) | 将旧静态入口改为实例生命周期。旧代码需自行迁移 |

### 一次看懂项目

```json
{
  "id": "com.example.hello",
  "name": "地图提醒",
  "version": "1.0.0",
  "author": "Community",
  "description": "用快捷按钮控制等待房间的地图提醒。",
  "category": "扩展插件",
  "apiVersion": 1,
  "platforms": ["windows"]
}
```

- `plugin.json` 是唯一的身份来源。ID 最长 64 字符，至少两段，每段以小写字母开头，可含数字、连字符和下划线。避开系统保留前缀。版本填三段数字。`platforms` 可填写 `windows`、`android`，表示作者声明的支持范围，工坊渠道需要另选。
- 工具从清单生成实现 `IXingShuPlugin` 的 `PluginBase`。`Plugin.cs` 只留一个公开、非抽象、非泛型且有公开无参构造函数的直接子类。辅助 C# 可放项目根目录或 `src/` 及其子目录。
- 素材放 `assets/`，最多再嵌套一层，如 `assets/icons/map.png`。`references/` 只放本机引用。`README.md` 记录用法、已测环境和限制。工具不会把源码、编译引用和模拟宿主放进插件 ZIP。

## 检查环境和代码

```sh
python tools/xingshu_sdk.py doctor HelloParty
python tools/xingshu_sdk.py ide HelloParty
python tools/xingshu_sdk.py check HelloParty --compile
```

`doctor` 不传项目时检查当前目录。指定项目后可看到实际编译器、引用来源和忽略的 DLL。具备发行引用时会试编译基础示例，检测到 `UnityEngine.UI.dll` 后还会试编译设置页。检查自己的项目请用 `check HelloParty --compile`。

如果 `dotnet --list-sdks` 没有输出，系统可能只装了运行时。已解压便携 SDK 的 Windows 用户可在当前 PowerShell 窗口用 `$env:DOTNET_ROOT = 'D:\DotNetSDK'` 指向含 `dotnet.exe` 的目录，然后重试。工具会先查找 PATH 中可用的正式 SDK。

发现 `System.Core` 或 Unity 网络模块及配套引用时，`doctor` 会编译最小调用来检查组合，结果写入 `moduleCompile`。不会运行这些调用或发送请求。遇到 CS0012 提示缺少 `Uri` 或 `ISet`，请检查 `System.dll`、`System.Core.dll` 和 Unity 引用是否配套。同名文件的程序集身份可能不同。

`ide` 生成 `HelloParty/XingShu.Plugin.csproj`，供 VS Code、Visual Studio 或 Rider 提示和跳转。清单、SDK、引用目录变化或清空 `obj/` 后重新运行。请勿上传编辑器生成的 `EditorOnly.dll`。

| 环境 | 能验证什么 | 仍需确认什么 |
| --- | --- | --- |
| 模拟环境 | 默认编辑器工程和 `test` 使用 .NET SDK 引用、模拟宿主及 `XINGSHU_SIMULATOR` 宏 | 现代 .NET 库如 `System.Text.Json` 在游戏中可能不可用。`test` 始终使用模拟接口 |
| Windows 基础发行 | Windows 已装 .NET Framework 4.x 时，使用系统 `mscorlib` 与星枢公开契约编译纯托管插件 | 不包含完整 Unity、游戏类型或其他框架库 |
| 真实引用发行 | `ide`、`check --compile`、`dev`、`pack` 和 `preflight --compile` 可指定目标环境的引用 | 编译通过后仍需实测画面、交互和设备兼容性 |

其他系统打包或使用完整 UI 时，准备与目标游戏和星枢版本匹配、你有权使用的引用。至少需要真实的 `XingShu.Runtime.dll` 和 `mscorlib.dll`。按需加入 `System.dll`、`System.Core.dll`、`UnityEngine.CoreModule.dll`、`UnityEngine.UI.dll`、`AstralParty.Runtime.dll` 等。图片与 JSON 功能可能还需要 `UnityEngine.ImageConversionModule.dll` 和 `UnityEngine.JSONSerializeModule.dll`。完整名单见 [REFERENCE_NAMES](../tools/xingshu_sdk.py)。

```powershell
python tools/xingshu_sdk.py doctor HelloParty --refs "D:\XingShuRefs"
python tools/xingshu_sdk.py ide HelloParty --refs "D:\XingShuRefs"
python tools/xingshu_sdk.py check HelloParty --compile --refs "D:\XingShuRefs"
```

优先使用 `--refs`，其次为环境变量 `XINGSHU_SDK_REFS` 和项目的 `references/`，均未提供时尝试基础模式。指定目录缺少必要文件会报错。后续发行命令请使用同一组引用。

## 离线测试能说明什么

`check HelloParty` 静态检查清单、项目结构和资源。加 `--compile` 会使用发行引用编译并在临时目录试装，不写正式包。`check <ZIP 路径>` 检查本 SDK 的单入口 ZIP、摘要和程序集元数据，再用游戏内更新器的解包逻辑临时试装。这些检查不会执行插件，也无法证明来源可信。

`test` 为桌面和移动标志分别启动进程，以独立临时目录还原 `plugins/<id>/`、清单及资源。每个进程启停两个实例，覆盖部分页面、按钮、徽章、横幅与热重载回调。移动标志只改变 `IsMobile`，仍在开发电脑上运行。Unity 渲染、真实游戏对象、设备和联机行为需要另测。

模拟器按 1、1、2 的顺序分别发送 `RoundStarted` 和 `ActionActorChanged`，再发送一次 `SkillUsed`。`events` 模板只订阅回合事件，连续收到两个 1 时只记录一次。当前运行库尚未接通 `MapEventTriggered` 的实战触发源，模拟器也不发送该事件。不同游戏模式下的事件顺序和次数需实测。

### 试试配置保存

把下面这段放入默认模板 `Initialize`，运行 `test`。同一平台两次加载应分别打印 1 和 2。

```csharp
int count = context.Config.GetInt("loadCount", 0) + 1;
context.Config.SetInt("loadCount", count);
context.Config.Save();
context.LogInfo("HelloParty #" + count);
```

`Save()` 会保存当前全部键。**只注释新增的 `Save()`，计数仍可能递增**，因为模拟器会点击快捷按钮，模板 `Toggle()` 也会保存。想看未保存的结果，临时注释这两处 `Save()` 再测试，两次都应打印 1。试完恢复两处。每次重新运行 `test` 都从空配置开始。

### 公开接口速查

用 `new Options --id org.starlake.options --template settings` 生成[设置页示例](../tools/community_sdk/examples/settings.cs)。先创建滚动区和卡片，再设定标题与开关的 `RectTransform`。卡片不会自动把控件分行。若实现 `IXingShuExternalPage`，请使用 `bool IsAvailable()` 和 `void BuildContent(GameObject parent)`，并按接口实现其他成员。

在功能中心侧栏的“插件与引擎”之后找外部页面。导航显示标题，外部页面之间按 `Order` 从小到大排序，同值按 ID 排序。`Category` 不会把页面插入官方分组。创建设置页时请留意屏幕宽度，并分别检查普通与毛玻璃皮肤。

| 功能 | 入口与建议 |
| --- | --- |
| 按钮和横幅 | `RegisterQuickAction` 使用稳定 ID。`RegisterRoomBanner` 返回 `null` 可隐藏，注意区分 `RoomWait` 和 `HeroSelect` |
| 玩家及怪物徽章 | `RegisterPlayerCardBadge`、`RegisterMonsterHeadBadge`。避免每帧读文件或请求网络 |
| 设置页 | `RegisterSimplePage` 或 `RegisterSettingsPage`。用公开的 `CreatePageScrollContainer`、`CreateCard` 和 `CreateToggle` 组合页面 |
| 事件与状态 | 通过 `context.Events` 订阅，`Shutdown` 时取消。`IXingShuHotReloadablePlugin` 移交的状态要兼容缺键和旧格式 |
| 诊断 | `LogInfo`、`LogWarn`、`LogError` 记录操作和版本，避免写入凭据与个人信息 |

参阅 [插件契约](../XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Engine/IXingShuPlugin.cs) 和 [页面接口](../XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/UI/XingShuCenterPluginHost.cs)。遇到 CS0122，检查是否引用了宿主的 `internal` 类型。初始化只完成一部分也应能安全关闭，记得释放计时器、静态订阅和文件句柄。

## 本地预览与发行包

```sh
python tools/xingshu_sdk.py dev HelloParty
```

改完代码后可反复执行 `dev`。它在本机 `HelloParty/dist/dev/<摘要>/` 保存 `preview.zip` 和解压后的 `plugins/<id>/`，便于检查安装布局。相同内容复用同一快照。既不写游戏目录，也不发布到工坊。

生成两份不同预览后，可运行 `python tools/xingshu_sdk.py dev HelloParty --restore` 切回上一份。它会核对快照，只切换本地预览，源码和游戏保持原样。`dist/dev/active.json` 的 `current` 和 `previous` 分别指向当前与上一份快照。其他摘要目录会保留，确认不含需要的改动后可手工清理。若提示快照有本地改动，先备份再处理。

准备发行时运行以下命令。第二行使用上面 `new` 示例的 ID，请换成 `dist/` 内实际文件名。

```sh
python tools/xingshu_sdk.py pack HelloParty
python tools/xingshu_sdk.py check HelloParty/dist/org.starlake.mapnote-1.0.0.zip
python tools/xingshu_sdk.py preflight HelloParty
```

`pack` 编译、校验和临时试装成功后，写入 `dist/<id>-<版本>.zip`。同版本已有不同产物时保留旧包。日常迭代用 `dev`，正式更新请提高 `version`。ZIP 顶层只有一个 ID 文件夹，内含入口 DLL、`plugin.json` 和可选资源。`file`、`assembly`、`sha256` 由打包器生成。

## 投稿前复核

`preflight` 核对清单、资源、正式包、示例身份和投稿字段长度，输出投稿摘要、入口链接与检查结果。默认只用时间戳提示源码可能比 ZIP 更新。需核对源码与发行包是否一致时，使用 `--compile`。

| 选项 | 行为 |
| --- | --- |
| `--compile` | 使用当前引用重新编译并临时试装。已有正式 ZIP 时对比整包 SHA-256，不覆盖文件 |
| `--previous <上一版.zip>` | 对比同 ID 的旧包，列出变化的清单字段、增删改的资源，提醒版本号是否递增 |
| `--strict` | 有警告或未指定 `--compile` 时返回退出码 2。通过仍需实机验证 |
| `--json` | 输出结构化报告，适合本地脚本。`doctor` 也支持这一选项 |

例如，将同一插件从 1.0.0 升到 1.0.1 并打包后，可执行下面的检查。

```sh
python tools/xingshu_sdk.py preflight HelloParty --compile --strict --previous HelloParty/dist/org.starlake.mapnote-1.0.0.zip
```

**分享诊断前先检查内容。** `--json` 报告省略本机绝对路径。`doctor` 包含工具版本和引用名称等信息，`preflight` 还包含插件 ID、版本、平台、相对资源名、大小、摘要与投稿链接。已捕获的工具错误仅返回 `sdk`、`status`、`error` 和 `hint`，退出码为 1。去掉 `--json` 可在本机查看详细原因。普通日志、参数解析错误和插件自己的输出可能含路径或私人数据。工具不会自动发送报告。

## 安装、恢复和工坊投稿

1. **手动测试**　先退出游戏。在已启用星枢核心的 PC 测试环境，把 ZIP 内的 ID 文件夹放入游戏目录的 `xingshu/plugins/`。示例最终为 `xingshu/plugins/com.example.hello/plugin.json`，旁边是 `com.example.hello.v1_0_0.dll`。无需再套一层目录。通用拖入检查会拒绝 DLL，请用 SDK 的 `check`。验证全新安装、升级、开关、重启和卸载，替换前备份旧文件。
2. **分开管理安装来源**　桌面工坊安装的插件在启动器更新或卸载，游戏内工坊安装的插件在游戏内管理。切换渠道前先用原渠道完成待处理操作、备份并卸载。手动安装的目录则在退出游戏后备份并移出插件目录。请保留安装记录，避免混合覆盖。
3. **更新中断时**　游戏内安装可能要等下次启用或重启后确认。请先重启让引擎恢复，禁用中的插件可在确认来源后启用。新版本初始化失败时会尝试回滚。游戏内工坊通常在 `.xingshu-previous/` 保留上一版，卸载归档在 `.xingshu-removed/`。恢复失败或提示文件已更改时，保留原目录、归档和日志，请维护者协助，避免反复覆盖。
4. **提交作品**　使用 `preflight` 输出的链接或[工坊插件投稿入口](https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/creator?source=sdk)。确认分类“优化 Mod”、标签“星枢插件”和目标 `xingshu/plugins/<id>/`。文件名只用来预填 ID，请对照清单核实。填写实测游戏版本，只勾选测试过的渠道。仅测安卓国服时单选该项。继续投稿需重新核对 ID、渠道和版本。

只上传 `pack` 生成的发行 ZIP，不上传 SDK 源码包、预览包或宿主 DLL。写明配置、卸载、已知问题和网络或数据访问范围。工坊直接上传 ZIP 上限 32 MiB，预览图上限 2 MiB。单入口 DLL 不超过 32 MiB，单资源不超过 48 MiB，解压总计不超过 96 MiB、256 项。资源路径按 UTF-8 计最多 200 字节，避免大小写冲突。详见[打包规则](../tools/community_sdk/project.py)。最终分类、上架和安装方式以工坊识别与审核为准。

**代码插件审核**　工坊的托管 C# 插件使用普通 ZIP，内含入口 DLL、插件清单和配套资源。请勿加入 `.xspkg` 清单。建议在说明中附上对应版本的源码仓库链接，方便管理员进行代码审核。本地预检和试装通过后，仍需经过工坊校验与人工审核。若上传时提示禁止二进制文件，请保留原始 ZIP、摘要和报错信息，检查是否混入脚本、原生 DLL 或宿主文件。仍有疑问时请联系管理员，不要更改后缀或重新套包。

## 版本与维护

**1.1.0 变更**　提供六个模板、项目级环境诊断、按发行引用试编译、独立双平台模拟、本地预览切换和投稿前复核。继续使用 API 1，单入口与目录要求适用于本工具生成的包。不强制其他已发布插件迁移。不同宿主版本的安装恢复与热重载能力可能有差异。

- 网页和启动器随构建提供的 SDK 对应该次构建，优先使用包内指南。在线源码与文档跟随 GitHub `main`，版本可能不同。开发预览或未附包的构建保留源码入口。
- 维护者用 `python tools/xingshu_sdk.py bundle` 导出 `dist/XingShu-SDK.zip`，内含许可证、工具、模板、检查所需源码及本指南。也可在 `bundle` 后指定输出路径。完整仓库正式构建网页或启动器前设置 `XINGSHU_REQUIRE_SDK=1`，SDK 导出失败时构建会停止。独立 Hub 默认允许仅提供源码链接。
- `python -B tools/test_community_sdk.py` 运行工具规则测试。显式设置 `XINGSHU_TEST_SDK=1` 会额外执行编译、模拟和临时试装，设置 `XINGSHU_SDK_REFS` 可对照真实引用。Windows 完整仓库还可运行 `XingShu-Dev/tools/test_match_lifecycle.ps1 -PluginScopeOnly` 检查宿主。追加 `-SdkIntegration` 会从仓库模板生成两版插件 ZIP，在临时目录中用宿主加载 DLL，检查升级、开关和卸载。该测试用替身模拟 Unity 控件，仍需进游戏核对画面。
- 完整仓库中，运行 `python -B tools/test_source_export.py` 验证源码导出。使用支持 TypeScript 的 Node.js 运行 `node AstralParty-Hub/src/test/sdk_submission.test.mjs` 验证投稿数据与下载包逻辑。页面渲染另由 `plugin_sdk_guide.test.mjs` 覆盖。
