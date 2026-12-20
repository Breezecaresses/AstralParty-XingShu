# 星枢社区插件 SDK 1.3.0

用 C# 写一个地图提醒。进入等待房间后先看横幅。在支持外部快捷操作的菜单里点击“地图提醒”可以关闭提示，下次启动时插件会记住这个选择。部分已发布的 PC 核心在默认菜单里不显示外部按钮，离线测试通过后仍需核对玩家使用的核心版本。重要开关建议同时提供设置页。

**适用范围**　星枢引擎 2.1、插件 API 1，单入口 C# 插件。可视化编辑需要带 Tk 的 Python 3.10+。编译和运行插件还需要正式版 .NET SDK 8+。工具直接调用 SDK 自带的 Roslyn，使用 C# 11，无需构建启动器、下载 NuGet 包或启动游戏。只有 .NET 运行时的电脑还需安装 SDK。

## 可视化入门

在包含 `tools/` 的 SDK 根目录打开终端。Windows 可把 `python` 换成 `py -3`。首次设计只需要带 Tk 的 Python 3.10+，不用游戏、账号或 .NET。

```sh
python tools/xingshu_sdk.py studio
```

1. **新建项目**　填写署名、名称、简介、版本和目标平台。自动生成的 ID 可手动改写。保留默认的快捷开关、房间横幅和事件规则，选择保存位置与新目录名。向导检查同级项目和已选游戏目录的常见重复 ID。它不会联网确认全局唯一性。更新旧项目请直接打开原目录，保持原 ID。
2. **界面设计**　点选房间横幅，修改提示语。可以拖动列表或用上移、下移调整顺序。切换手机宽度和毛玻璃配色查看布局示意，实际游戏字体、裁切和皮肤仍需进游戏核对。
3. **事件规则**　选中回合开始规则，将比较条件设为「等于」，比较值填 2，日志填写 `回合 {round}`。在「试用规则」中保持快捷开关开启，分别触发第 1、2 轮，只有第二次应命中。关闭前置开关再试一次，此时不应有日志。
4. **保存并生成**　点击「预览源码」核对 C#，然后保存或按 Ctrl+S。返回项目后可以点击「检查源码」。只有明确选择离线试跑、回放运行等操作时才会执行插件代码，请先确认项目来源可信。

### 设计内容与行为

| 功能 | 可以设置的内容 |
| --- | --- |
| 设置页面 | 文字、设置开关、整数滑动条、恢复默认设置按钮。自动排版。重置会恢复设计中全部开关和滑条，包括快捷开关。滑条值会保存，可在扩展代码中使用 |
| 快捷开关 | 标题、配置键与默认值。可控制横幅、角色徽章或规则。使用该功能需要支持外部快捷操作的游戏核心 |
| 房间横幅与角色徽章 | 设置显示文字、前置开关和场景。横幅可用于等待房间和选角，徽章还可用于对局。徽章在选定场景的所有角色卡上显示 |
| 回合开始 | 可按轮次比较，或每隔指定轮数触发一次。日志支持 `{round}` |
| 行动者切换、使用技能 | 行动者切换按每次通知触发。技能可按技能 ID 比较，日志支持 `{skill}`。不会往日志模板中填入玩家身份 |
| 执行动作 | 写普通或警告日志，开启、关闭或切换已有开关。日志可在开发者控制台查看 |

每个项目最多 32 个控件、32 条规则。向导同时加入快捷开关、设置页、显示内容和回合事件时，快捷开关管横幅或徽章，设置页开关管回合日志。可以在属性里重新指定关联。

- **试用规则**　规则依次执行，前一条修改的开关会影响后续判断。同一轮可能收到多次通知。命中时若开关没有变化，试用会单独标明。例如要打开关闭中的开关，请别把它本身设为前置条件。试用从默认值开始，关闭时丢弃状态，不执行 C# 或读取玩家偏好。
- **事件与条件**　切换动作和比较条件时，编辑器会在本次会话内暂存未选中的输入。只有当前选项会写入设计。技能 ID 支持与 0 比较，按轮次间隔触发仍需正整数。原始回放中的显式 0 与分析 JSON 中代表缺失的 0 仍按各自格式处理。
- **滑条与文字**　滑条实时更新数值，停止拖动约 250 毫秒后合并保存，失焦、退出或插件停用时补存。横幅和徽章按单行纯文本预览，方括号、尖括号转为全角，过长时加省略号。横幅约容纳 32 个汉字，普通徽章约 6 个，对局内徽章约 4 个。原文留在设计文件里，具体宽度还受游戏字体和屏幕影响。
- **配置键**　新增控件会生成独立的键，删除或重命名后不会按顺序自动补用旧编号。改名会同步设计中的引用。手动使用旧键会沿用玩家的旧值，发布后请保持配置键稳定。

### 设计文件与自定义代码

- `plugin.json` 保存插件身份。可视化项目也能使用现有的检查、回放、部署和投稿流程。
- `design.json` 保存控件和规则。`Plugin.cs` 由设计器生成，请勿手改或让 IDE 自动加版权头。交接源码时，请保留隐藏标记 `.xingshu-designer`。早期项目重新保存后会补上标记。请把项目保存在游戏目录之外。
- 自定义代码写入 `src/Extensions.cs`。如需迁移配置，请在读取设置前的 `OnBeforeSettings` 完成。其他初始化和资源释放分别使用 `OnReady`、`OnStopping`。旧项目更新生成源码后，可自行在扩展文件中补上新的分部方法。保存不会改写扩展文件。
- **误删入口**　先用 `design VisualNote --print` 核对源码，再用 `design VisualNote --write` 或「保存并生成」恢复缺失的 `Plugin.cs`。若只是改名，请先还原文件名。若改了生成文件，请先备份并移出项目，把自定义逻辑移入扩展文件。丢失的 `design.json` 需从备份或版本库恢复。
- **保存冲突**　用「导出草稿」把当前设计保存到项目外的新 JSON 文件，重新打开项目再对照合并。草稿可能包含未完成的字段，合并后请重新验证。若留下 `.xingshu-design-saving/`，先关闭相关窗口、备份整个项目，核对磁盘文件和其中的 `.bak`、`.new`、`.draft`。确认已找回需要的版本后，将备份目录移到项目外再重新检查。请勿在保存期间清理目录。
- 普通 C# 项目继续使用原有流程。设计器不会把手写插件强制转换为可视化项目。

也可以在命令行创建并检查。以下命令使用新目录，不执行插件或编译器。

```sh
python tools/xingshu_sdk.py new VisualNote --id org.me.visualnote --template visual
python tools/xingshu_sdk.py design VisualNote
python tools/xingshu_sdk.py design VisualNote --print
python tools/xingshu_sdk.py check VisualNote
```

手动调整设计 JSON 后，用 `design VisualNote --print` 确认生成内容，再用 `design VisualNote --write` 更新生成源码。检查或部署时发现设计与生成源码不同步会停止。设置页控件在发行时需要真实 Unity UI 和宿主引用。只有快捷开关、横幅、徽章或事件的项目可以使用 Windows 基础发行模式。

例如，将旧开关 `enabled` 迁移到设计中的新键 `enabled_v2` 时，可将下面的方法放入 `src/Extensions.cs` 的 `Plugin` 类中，替换同名空方法。保留旧键便于回退。

```csharp
partial void OnBeforeSettings()
{
    if (context.Config.HasKey("enabled") && !context.Config.HasKey("enabled_v2"))
    {
        context.Config.SetBool("enabled_v2", context.Config.GetBool("enabled", true));
        context.Config.Save();
    }
}
```

## 开发环境预检与本机配置

```sh
python tools/xingshu_sdk.py env
python tools/xingshu_sdk.py env VisualNote --json
```

在「开发环境」中检查 Python、Tk、正式版 .NET SDK 8+、Roslyn、目标框架引用包、宿主与 Unity UI 依赖。也可以点「自动选择 SDK」，确认路径后保存偏好。窗口和命令行共用这份设置。它仅对当前用户的这份 SDK 生效，不会安装软件、修改系统环境变量或复制游戏 DLL。检查只看文件布局，实际编译另用 `doctor`。

如需指定便携 SDK，可在下列命令中换成自己的可信绝对目录。去掉 `--save` 只做预检。只传 `env --save` 时会自动选择可用的 SDK。使用 `env --reset` 清除本机偏好，临时隔离可以设环境变量 `XINGSHU_SDK_NO_PROFILE=1`。

```powershell
python tools/xingshu_sdk.py env --dotnet "D:\DotNetSDK" --refs "D:\XingShuRefs" --save
```

在含 `plugin.json` 的项目目录运行 `env` 会自动识别当前项目。检查时会区分已失效的偏好和当前实际采用的路径。只改一项时，其余偏好会保留。窗口中可单独清空一项后保存。手写项目的设置页依赖显示「未判定」时，请核对代码所用引用。命令行重定向的源码、JSON 和路径使用 UTF-8。

选择已有项目后，「打开编辑器」可调用检测到的 VS Code、Visual Studio 或 Rider。需要完整代码提示或更改 SDK、引用、清单后，请先用 `ide` 重新生成工程文件。编辑器可能加载项目任务，请仅打开可信项目。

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

如果 `dotnet --list-sdks` 没有输出，系统可能只装了运行时。已解压便携 SDK 的 Windows 用户可在当前 PowerShell 窗口用 `$env:DOTNET_ROOT = 'D:\DotNetSDK'` 指向含 `dotnet.exe` 的目录，然后重试。工具优先查找本机偏好的 SDK，其次检查 PATH、DOTNET_ROOT 和常用安装位置。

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

优先使用 `--refs`，其次为环境变量 `XINGSHU_SDK_REFS`、项目的 `references/` 和本机偏好，均未提供时尝试基础模式。指定目录缺少必要文件会报错。后续发行命令请使用同一组引用。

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

## 本地开发者窗口

在 SDK 根目录运行以下命令。省略 `HelloParty` 时，可在窗口中选择任意已有项目。窗口使用 Python 自带的 Tk 组件，没有 Tk 时可直接使用下面的命令行。

```sh
python tools/xingshu_sdk.py studio HelloParty
```

- **部署与调试**　选择含 `plugin.json` 的项目目录和含游戏 EXE 的目录。「检查源码」只接受项目目录，不会执行编译。「预览变更」会编译并临时试装。点击「部署并查看日志」后，工具会编译、校验、临时试装，再请你确认版本、目标和文件变化。确认后使用同一份产物部署。只有写入成功才会切到控制台，届时请用平时的启动器进入游戏。被阻止、取消或内容一致时不会自动切换。
- **开发者控制台**　刷新或跟随日志，检查安装版本、最近一次激活和错误。跟随时每 3 秒读取增量，每个来源保留最近 100 条匹配记录。向上滚动可查看历史，取消勾选可暂停。游戏目录和日志路径只在本次窗口会话中使用。
- **回放模拟器**　点击「选择示例」再点「预览事件」，无需安装游戏或编译插件。要执行事件回调，请先选好可信项目，再点「用回放运行插件」。建议填写「预期日志」核对插件响应。超长输出保留摘要、提示和末尾结果，按完整行统计省略数量。

### 部署、重复调试和撤回

只支持 Windows 本机开发版。先通过星枢启用游戏核心，确认游戏目录中已有 `xingshu/plugins/`。请选择实际放置 `AstralParty_CN.exe` 等游戏程序的目录。开发项目应当在游戏目录之外。建议给本机开发版使用独立 ID。

```powershell
$Game = 'D:\Games\AstralParty'
python tools/xingshu_sdk.py deploy HelloParty --game "$Game"
```

这一步只在临时目录编译，列出新增、替换、移出的文件和阻止部署的原因。可用 `--refs` 指定发行引用，或使用与 `pack` 相同的环境变量和项目引用目录。**确认项目可信且游戏已经退出后**，再执行写入命令。

```powershell
python tools/xingshu_sdk.py deploy HelloParty --game "$Game" --apply
```

开发版允许反复修改同一版本，正式包仍由 `pack` 管理。工具不启动游戏、不改核心，也不会代替用户开启已停用的插件。游戏仍在运行、进程状态无法确认、工坊正在操作、发现同 ID 的手动或工坊版本、已部署文件被本地改动时，会阻止替换。工具也会检查旧插件目录下的独立 DLL 和清单指定的入口。无法仅凭文件名识别所有在运行时动态返回的 ID。请先核对原安装渠道和文件，保留自己的修改。使用 `--json` 自动部署时，收到 `workshop_busy` 表示另一个操作正在占用工坊锁，请等待该操作结束。若返回 `workshop_lock_unavailable`，请检查目录权限。

```powershell
python tools/xingshu_sdk.py deploy HelloParty --game "$Game" --restore
python tools/xingshu_sdk.py deploy HelloParty --game "$Game" --restore --apply
```

第一行预览恢复，第二行才写入。恢复无需编译。请保留原项目路径，确保 `plugin.json` 仍为有效 JSON 且插件 ID 未变。编辑中的源码或说明不影响恢复。纯撤回不会加载邻居的插件清单，恢复旧入口时仍需查重。确认期间若部署记录、备份链或文件变化，需要重新预览。更新时原目录备份到游戏的 `xingshu/.sdk-deploy/<id>/`。更新和逐次恢复保留当前配置（含点号开头的普通配置）、用户空目录和停用状态。若新版资源临时使用了原来的用户目录，部署记录会增加共享目录信息。旧版工具无法读取此字段，请使用新版 SDK 恢复。确认撤回首次部署前请核对额外文件、目录数量和备份位置，当前目录将连同这些内容一起移到备份区。若切换途中断电，请退出游戏，先预览恢复。看到「修复中断的部署」后按提示恢复，不要手动移动备份。备份会占用磁盘空间，依然需要回退的项目请保留其历史记录。

### 按插件定位问题

```powershell
python tools/xingshu_sdk.py console HelloParty --game "$Game" --follow
python tools/xingshu_sdk.py console org.me.plugin --log .\xingshu_runtime_lifecycle.log --player-log .\Player.log --level warn --tail 20 --json
```

- 可传源码项目路径或完整插件 ID。`--game` 会查看安装目录，并尝试定位当前用户 `AppData/LocalLow/feimo/<游戏程序名>/` 下的日志。手动指定任一日志时只读显式选择的文件。团队成员也可在本机分析收到的脱敏日志。
- 控制台分开显示安装来源、磁盘版本、入口状态和停用标记。入口存在只表示找到文件，跟随时不会反复计算 DLL 的哈希。「最近日志」表示最后观察到的生命周期事件。游戏刚升级、日志轮换或上次已退出时，两者可能不同。日志缺失时无法确认激活。新版宿主会写出插件 ID、版本和失败阶段。同一个插件实例的同一类事件连续抛错时，5 秒内只记一次。旧版 Unity 日志可能没有严重级别，查不到时先取消等级筛选。无法确定插件身份的错误只统计为宿主级记录。
- `--level` 支持 `info`、`warn`、`error`，默认包含未知级别。每个源最多扫描末尾 512 KiB，`--tail` 限制首次读取每个源的最近记录数，范围为 0 到 500。命令行跟随后续每次每个源最多输出 500 条。超限时会显示省略原因及条数或字节数，JSON 的 `omitted` 按来源分别统计。命令行跟随时按 Ctrl+C 停止。配合 `--json` 每次有更新时输出一行 JSON。
- 工具会隐藏一部分疑似路径、账号或凭据的消息，包括常见的 UserId、OpenId 和玩家 ID 字段。作者可以写入任意文本，分享前仍需自己核对。

### 用实际回放验证回调

先用随包的[两轮合成样例](../tools/community_sdk/examples/replay.json)检验事件订阅。第一条命令无需 .NET。第二条新建项目，请使用空闲目录名。第三条只在电脑上执行可信项目的代码。

```sh
python tools/xingshu_sdk.py replay tools/community_sdk/examples/replay.json --events
python tools/xingshu_sdk.py new RoundCheck --id org.me.roundcheck --template events
python tools/xingshu_sdk.py replay tools/community_sdk/examples/replay.json --run RoundCheck --from-round 2 --events --expect-log "回合 2"
```

样例共有 7 步，普通卡牌不触发技能事件，因此实际派发 6 个回调。选取第 2 轮后应派发 3 个。插件在回调期间通过 `LogInfo` 或 `LogWarn` 输出完整的「回合 2」才满足断言。未匹配、事件异常或 `LogError` 都会导致失败。仅有 PASS 说明派发过程没有报告错误，建议为要检查的行为加上明确断言。

实战报告有时只有开局快照（`init`），第 1 轮有行动但没有 `RoundStarted`。此时事件模板不会打印「回合 1」。先用 `--events` 核对选区里的轮次开始记录，再设置预期日志。模拟器不会根据快照补造事件。

**保管自己的对局文件**

- 请把原始回放和战报放在项目根目录的 `fixtures/` 或工程外。新建项目的 `.gitignore` 默认忽略 `/fixtures/`、`*.rep` 和 `xingshu-analysis-*.json`。旧项目可自行补上这些规则。已经提交过的文件仍会被 Git 跟踪。
- `assets/` 会复制给模拟插件并随插件发行。工具会拦截 .rep 和可识别的分析战报，但不能保证发现所有改名、变形或隐藏的私人数据。

以下命令只读，第二条输出适合脚本消费的匿名事件。

```sh
python tools/xingshu_sdk.py replay "example.rep" --from-round 2 --to-round 5 --events
python tools/xingshu_sdk.py replay "xingshu-analysis-example.json" --events --json
```

| 输入 | 用途和限制 |
| --- | --- |
| 原始 `.rep`，或 `Temp/Replay/<id>/<id>` 中的同名无扩展文件 | 按 PC 3.3.0 资源版 232 的帧格式读取运行中的房间到结算。选择无扩展名文件时切换到「全部」。上限 32 MiB |
| 星枢回放分析导出的完整 JSON | 需要 `meta` 和 `steps`。读取明确的轮次与行动者。现有分析报告可能缺少 `skillId`，此时跳过对应技能并给出提示。上限 16 MiB |

保留原始帧或步骤顺序和重复事件，编号从 0 开始。每场先对参与者分配匿名编号，再筛选起止轮次，包含两端。原始帧保留行动者的正负号以及显式的 0 号行动者和技能。分析 JSON 中缺失或用 0 占位的字段会跳过。战役和练习 PVP 分别对应模式 5 和 8，未识别模式保留 `unknown`。原始播放区出现非正命令时停止解析并指出帧号。选中轮次前的状态不会预演。原始文件名、昵称和账号 ID 不传入回调。每次最多处理 10 万步、2 万个事件和 1,024 个非零参与者。缺失提示只统计选区，JSON 的 `skipped` 对应选区，`totalSkipped` 对应整场。失败时可根据 `error` 和 `hint` 区分轮次范围、字段缺失与格式问题。

`--run` 仅派发 `RoundStarted`、`ActionActorChanged`、`SkillUsed`，每个模拟平台从初始化到关闭执行一次。回放不模拟地图事件、技能效果、Unity 画面、实时帧速或网络时序。默认模拟桌面，可追加 `--platform mobile` 或 `--platform both`。选择两端时，即使第一端模拟失败，也会继续尝试另一端。任一端失败都会返回非零退出码。若回调和关闭同时失败，诊断会保留两个异常。移动标志不能替代手机实测。仅解析时使用 `--json`，不与 `--run` 混用。

## 投稿前复核

`preflight` 核对清单、资源、正式包、示例身份和投稿字段长度，输出投稿摘要、入口链接与检查结果。默认只用时间戳提示源码可能比 ZIP 更新。需核对源码与发行包是否一致时，使用 `--compile`。

| 选项 | 行为 |
| --- | --- |
| `--compile` | 使用当前引用重新编译并临时试装。已有正式 ZIP 时核对整包 SHA-256，不覆盖文件。若压缩结果不同，逐项核对文件名、顺序、元数据和解压后的全部字节，匹配后对原包副本执行临时试装并复核原包摘要。JSON 的 `archive.rebuiltSha256` 会列出此次重新生成的摘要 |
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

只上传 `pack` 生成的发行 ZIP，不上传 SDK 源码包、预览包或宿主 DLL。写明配置、卸载、已知问题和网络或数据访问范围。工坊直接上传 ZIP 上限 32 MiB，预览图上限 2 MiB。单入口 DLL 不超过 16 MiB，单资源不超过 48 MiB，解压总计不超过 96 MiB、256 项。资源路径按 UTF-8 计最多 200 字节，避免大小写冲突。详见[打包规则](../tools/community_sdk/project.py)。最终分类、上架和安装方式以工坊识别与审核为准。

**代码插件审核**　工坊的托管 C# 插件使用普通 ZIP，内含入口 DLL、插件清单和配套资源。请勿加入 `.xspkg` 清单。建议在说明中附上对应版本的源码仓库链接，方便管理员进行代码审核。本地预检和试装通过后，仍需经过工坊校验与人工审核。若上传时提示禁止二进制文件，请保留原始 ZIP、摘要和报错信息，检查是否混入脚本、原生 DLL 或宿主文件。仍有疑问时请联系管理员，不要更改后缀或重新套包。

## 版本与维护

**1.3.0 变更**　新增可视化项目向导、界面设计、低代码事件规则、规则试用和本机环境配置。命令行新增 `env`、`design` 和 `new --template visual`。引擎 2.1 与 API 1 保持不变。

**1.2.0 变更**　新增本地开发者窗口与 `deploy`、`console`、`replay`。引擎和 API 版本不变。运行 `python -B -m unittest discover -s tools -p "test_sdk_*.py"` 可用临时目录和合成回放检查开发工具，无需编译插件。

**1.1.0 变更**　提供六个模板、项目级环境诊断、按发行引用试编译、独立双平台模拟、本地预览切换和投稿前复核。继续使用 API 1，单入口与目录要求适用于本工具生成的包。不强制其他已发布插件迁移。不同宿主版本的安装恢复与热重载能力可能有差异。

- 网页和启动器随构建提供的 SDK 对应该次构建，优先使用包内指南。在线源码与文档跟随 GitHub `main`，版本可能不同。开发预览或未附包的构建保留源码入口。
- 维护者用 `python tools/xingshu_sdk.py bundle` 导出 `dist/XingShu-SDK.zip`，内含许可证、工具、模板、检查所需源码及本指南。也可在 `bundle` 后指定输出路径。完整仓库正式构建网页或启动器前设置 `XINGSHU_REQUIRE_SDK=1`，SDK 导出失败时构建会停止。独立 Hub 默认允许仅提供源码链接。
- `python -B -m unittest discover -s tools -p "test_sdk_*.py"` 可单独验证部署、控制台、回放和窗口。用例使用临时目录、占位文件和合成日志，无需游戏和 .NET。窗口布局测试仅在带 Tk 的 Windows 桌面会话运行。
- `python -B tools/test_community_sdk.py` 运行工具规则测试。显式设置 `XINGSHU_TEST_SDK=1` 会额外执行编译、模拟和临时试装，设置 `XINGSHU_SDK_REFS` 可对照真实引用。Windows 完整仓库还可运行 `XingShu-Dev/tools/test_match_lifecycle.ps1 -PluginScopeOnly` 检查宿主。追加 `-SdkIntegration` 会从仓库模板生成两版插件 ZIP，在临时目录中用宿主加载 DLL，检查升级、开关和卸载。该测试用替身模拟 Unity 控件，仍需进游戏核对画面。
- 完整仓库中，运行 `python -B tools/test_source_export.py` 验证源码导出。使用支持 TypeScript 的 Node.js 运行 `node AstralParty-Hub/src/test/sdk_submission.test.mjs` 验证投稿数据与下载包逻辑。页面渲染另由 `plugin_sdk_guide.test.mjs` 覆盖。
