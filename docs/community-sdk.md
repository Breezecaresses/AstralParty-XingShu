# 星枢社区插件 SDK 1.4.0

用 C# 写一个地图提醒。进入等待房间后先看横幅。在支持外部快捷操作的菜单里点击“地图提醒”可以关闭提示，下次启动时插件会记住这个选择。部分已发布的 PC 核心在默认菜单里不显示外部按钮，离线测试通过后仍需核对玩家使用的核心版本。重要开关建议同时提供设置页。

**适用范围**　星枢引擎 2.1、插件 API 1，单入口 C# 插件。工具直接调用 .NET SDK 自带的 Roslyn，使用 C# 11。离线编译和模拟测试无需下载 NuGet 包、构建启动器或启动游戏。

## 可视化入门

**先体验场景**　进入开发者窗口，项目目录留空，点「体验场景预览」。可以在等待房间试用横幅、在选角页查看徽章、在合作对局拖动怪物并切换名牌提示。它和设计器共用同一套预览，示例仅保存在当前窗口内。无需创建项目、启动游戏、编译或运行插件。地图与角色优先从本机读取，缺图时显示示意画面。地格类型和对局数据是示例。

点「用示例新建」会预选快捷开关、房间横幅、角色徽章和怪物提示。填写作者信息后可调整功能和保存位置，点「创建并设计」才会写入新项目。取消后仍停留在刚才的预览。演示时的拖动位置、临时开关和游戏图片不会写入项目。

第一次打开时可将「SDK 目录」和「发行引用」留空。完整版自带编译工具，发行时自动找本机游戏和星枢核心。不要把 `dotnet/packs` 填成游戏引用。

**Windows 首次启动**　完整解压后，双击 **启动星枢 SDK.cmd**。阅读适用的微软组件条款，切换页签可查阅原文。选择「同意并继续」进入开发者窗口，选择「不同意，退出」或关闭窗口则退出，不保存选择。之后可点窗口右上角「组件许可」离线回看。详见[查阅和启动排错](#组件许可记录与命令行)及[引用来源与分发条件](../tools/community_sdk/REFERENCES.md)。

**Windows x64 离线开发包**　将可信的 `XingShu-SDK-Full-win-x64.zip` 完整解压到较短的本机路径。保留 `dotnet/`、`runtime/`、`tools/` 和 `XingShu-Dev/` 的相对位置。进入开发者窗口后选择「新建项目」。保存后在「部署与调试」选择「离线编译」检查代码，再对可信项目选择「离线试跑」。这两个操作都不需要游戏目录、系统 Python、系统 .NET 或配置 PATH。

**Windows x64 便携版**　同样双击 **启动星枢 SDK.cmd**。两个 Windows 版本都自带 Python、Tk、Pillow 和 UnityPy。读图库使用客户端资源自带的类型信息，未附外部类型数据库。遇到缺少类型信息的资源时可能只能看到示意图或无法取得发行引用。便携版只在编译或运行插件时另需正式版 .NET SDK 8+。下文命令中的 `python` 可换成 `.\runtime\python.exe`。

**轻量源码包或完整仓库**　使用带 Tk 的 Python 3.10+。在包含 `tools/` 的 SDK 根目录打开终端，Windows 可把 `python` 换成 `py -3`。首次设计不用游戏、账号或 .NET。

```sh
python tools/xingshu_sdk.py studio
```

1. **新建项目**　填写署名、名称、简介、版本和目标平台。自动生成的 ID 可手动改写。保留默认的快捷开关、房间横幅和事件规则，选择保存位置与新目录名。向导检查同级项目和已选游戏目录的常见重复 ID。它不会联网确认全局唯一性。更新旧项目请直接打开原目录，保持原 ID。
2. **界面设计**　点选房间横幅，修改提示语。可以拖动列表或用上移、下移调整顺序。切换手机宽度和毛玻璃配色查看布局示意，实际游戏字体、裁切和皮肤仍需进游戏核对。
3. **事件规则**　选中回合开始规则，将比较条件设为「等于」，比较值填 2，日志填写 `回合 {round}`。在「试用规则」中保持快捷开关开启，分别触发第 1、2 轮，只有第二次应命中。关闭前置开关再试一次，此时不应有日志。
4. **场景预览**　添加「怪物提示」，选「星金」，把显示条件关联到快捷开关。点「在场景中查看」，试着收起、恢复提示，再切换手机宽度和展开统计。试用开关只影响预览。点「还原预览状态」可回到当前设计的默认值。
5. **保存并生成**　点击「预览源码」核对 C#，然后保存或按 Ctrl+S。返回项目后点「发布前检查」查看磁盘上的设计与发行信息。只有明确选择离线试跑、回放运行等操作时才会执行插件代码，请先确认项目来源可信。

**撤销与重做**　在设计器右上角点「撤销」或「重做」，也可以按 Ctrl+Z、Ctrl+Y 或 Ctrl+Shift+Z。当前窗口保留最近 80 步操作。连续输入会合并，重命名配置键时关联的控件和规则一起恢复。保存后仍能撤销，只有再次保存才会更新项目文件。退出设计器会清空历史。

**检查输入**　显示文字和日志右侧有字数提示。横幅、角色徽章和怪物提示还会按所选场景提示文字省略或标记转为全角，原文会保留。滑动条范围、规则比较值或日志占位符有误时，底部会显示首个问题。点「定位问题」可跳到相应输入框，修正后再看下一项。未完成的设计可以「导出草稿」到项目外。

**定位与修改**　从「在场景中查看」进入，金色角标会标出所选控件的位置。也可以从预览左下角的「定位控件」菜单按编号跨场景查找。底部会说明文字是否省略、徽章占了几个席位、哪一个开关或遮挡影响了显示。按需临时开启开关、关闭模拟弹窗或恢复提示。点「编辑此项」返回属性面板。直接点击画面中的插件横幅、角色卡徽章或怪物提示文字也能回到对应控件。点角色卡的其他位置仍可换人。

**移动与键盘**　点击可用的棋格或拖动怪物。未读到游戏素材时，示意棋盘同样可以点格。点击画面或用 Tab 聚焦后，方向键每次移动 10 像素，按住 Shift 每次微调 1 像素。Home 只让怪物归位，空格收起或恢复提示。房间和选角页可用方向键选座、空格换人。这些操作不会修改设计、生成源码或改变真实对局。

在等待房间或选角页勾选「模拟内置徽章」，可以检查组队、单排和星枢标记排在插件前面时的占位。合作对局的多枚徽章会先缩短较长的文字。电脑悬停约 0.18 秒或在手机宽度下按住约 0.4 秒，可查看被压缩的文字。最后一枚可见徽章还会列出放不下的同排内容。提示使用插件实际提供的短文案，无法还原生成代码前已经截短的原文。

在怪物名牌上分别悬停或长按头像、技能冷却、击飞概率、星币和目标头像，可查看对应说明。按住名牌可同时核对攻防。试着把提示改长，观察纸条从怪物头像右侧向右延伸，并拖动怪物检查与统计面板、左栏和眼睛按钮的避让。数值用于排版预览，不读取实时对局。

在「怪物目标」切换「1P 队友」和「2P 自己」。白底代表队友，红底白字代表自己可能受到攻击。悬停或长按目标牌可读说明。选角时换掉对应座位的角色，目标头像也会更新。这里的座位分配和 6 格距离是预览样例。

勾选「模拟移动」后，名牌旁的绿底纸条显示剩余步数，白底纸条显示两枚骰子。悬停或长按两处可分别查看说明。默认示例掷出 2 和 5，剩余 3 步。可切换手机宽度和统计面板，检查窄屏换行与提示避让。

桌面端连续查看多项说明时，上一条消失后 0.4 秒内移到下一项即可直接阅读。手机仍需长按。

回到「选择角色」，勾选「模拟信誉标记」和「模拟内置徽章」。可以看到组队、在线和你的插件徽章在信誉标记下方依次排列，放不下时换行。点击插件徽章仍可定位到对应控件。关闭卡片上的信誉标记后，徽章恢复靠右竖排。单独勾选「模拟信誉提醒」可检查顶部警告与横幅的间距。分数、组队状态和准备标记均为示例，预览不查询玩家信息。

### 设计内容与行为

| 功能 | 可以设置的内容 |
| --- | --- |
| 设置页面 | 文字、设置开关、整数滑动条、恢复默认设置按钮。自动排版。重置会恢复设计中全部开关和滑条，包括快捷开关。滑条值会保存，可在扩展代码中使用 |
| 快捷开关 | 标题、配置键与默认值。可控制横幅、角色徽章、怪物提示或规则。使用该功能需要支持外部快捷操作的游戏核心 |
| 房间横幅与角色徽章 | 设置文字、配色、前置开关和场景。横幅可用于等待房间和选角，徽章还可用于对局。徽章在选定场景的所有角色卡上显示 |
| 怪物提示 | 对局中每个可见的怪物名牌显示同一条短提示。可选前置开关及原色、星金、增益绿、提醒橙。配套核心支持跟随右栏收起 |
| 回合开始 | 可按轮次比较，或每隔指定轮数触发一次。日志支持 `{round}` |
| 行动者切换、使用技能 | 行动者切换按每次通知触发。技能可按技能 ID 比较，日志支持 `{skill}`。不会往日志模板中填入玩家身份 |
| 执行动作 | 写普通或警告日志，开启、关闭或切换已有开关。日志可在开发者控制台查看 |

每个项目最多 32 个控件、32 条规则。向导同时加入快捷开关、设置页、显示内容和回合事件时，快捷开关管显示内容，设置页开关管回合日志。可以在属性里重新指定关联。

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

手动调整设计 JSON 后，用 `design VisualNote --print` 确认生成内容，再用 `design VisualNote --write` 更新生成源码。检查或部署时发现设计与生成源码不同步会停止。匹配本机游戏和星枢宿主后，内置设置页控件可以使用[随包的设置页编译声明](#随包的设置页编译声明)。只有快捷开关、原色横幅、原色角色徽章或事件的项目可以使用 Windows 基础发行模式。

### 试用局内提示模板

```sh
python tools/xingshu_sdk.py new BoardNote --id org.me.boardnote --template hud
python tools/xingshu_sdk.py studio BoardNote
python tools/xingshu_sdk.py preflight BoardNote --review
```

模板让一个快捷开关同时控制等待房间的横幅、选角时的角色徽章、对局中的怪物提示和回合日志。先在「场景预览」切换三个场景，再试用右侧开关。界面上的数值仅供演示。预览不启动游戏、不读取玩家配置，也不运行插件。手机宽度只模拟可用空间。显示位置、缩放、触摸范围和多条提示并存的效果需上机核对。

设计文件仍使用 `schema: 1`。下面一项可放进 `controls`。空的 `when` 表示常显，设为开关的配置键可控制显示。提示约容纳 8 个汉字，过长会省略，方括号、尖括号和反斜杠会转为全角，避免误读为颜色标记。

```json
{"kind":"hint","text":"留意反击","tone":"gold","when":""}
```

`tone` 可填 `plain`、`gold`、`mint` 或 `orange`。原有的 `banner`、`badge` 可以省略此字段，生成源码保持原样。发行彩色横幅、彩色角色徽章请使用匹配的 Unity 引用，怪物提示还需要提供 `BattlePlayerData` 的游戏程序集。

### 用本机素材预览

Windows 上打开「场景预览」即可自动找游戏，**游戏目录可以留空**。SDK 根据 Steam 安装记录和游戏库清单找国服、国际服，再检查常见的 TapTap 版本目录。已在开发工具里选了游戏目录时，只使用这次选择。自动识别不会填入部署目录、保存路径或触发部署。

便携版使用随包的 Pillow 和 UnityPy，解压后即可预览。使用轻量源码包时，读游戏图片才需要另备这两个库。可在「画面素材」打开「读取条件与安装说明」，按提示在启动工具的 Python 环境中安装后重开。没有游戏时仍可用示意画面设计控件。

预览按当前客户端的资源清单读取本机已安装的图片。热更缓存只匹配同一客户端、版本和资源标识。没有对应热更清单时读取游戏内置清单。有清单但缺图时，该位置使用示意图。预览不会联网下载素材，也不会把游戏文件放进 SDK、插件工程或发行包。若要在打开窗口前关闭游戏探测，可设置 `XINGSHU_SDK_NO_GAME_ART=1`。

游戏中的棋盘由引擎实时渲染。这里使用游戏的地图预览图、地格图标和怪物待机图或卡面。地格类型、站位、数值和名牌布局仅供演示。需要对照实机取景时，在「画面素材」选择自己的棋盘截图。

| 入口 | 选择内容 |
| --- | --- |
| 重新从游戏读取 | 忽略本窗口的自选素材和本机预览偏好，重新识别安装和热更清单。更新游戏后也可用它刷新 |
| 读取条件与安装说明 | 便携版显示随包组件说明。源码版可复制适用于当前 Python 环境的 PowerShell 安装命令，工具不会执行 |
| 选择棋盘截图 | 一张本地 PNG、JPEG 或 WebP，画面会等比例居中裁切。推荐使用无界面、无昵称的棋盘局部，已有的文字不会随预览开关消失 |
| 选择立绘与地格目录 | 含 `catalog/` 和 `platform-tiles/` 的星枢 `public/` 目录，用于地图场景、角色初始立绘、像素头像及地格 |
| 选择棋子与名牌目录 | 本机透明 PNG 素材目录。支持 `g1072.png` 至 `g1075.png` 四个怪物，及 `px108.png`、`coin.png`、`elite.png` 等名牌图标 |
| 还原素材来源 | 恢复此 SDK 的预览偏好与自动识别。未能接入游戏时，完整源码可用相邻图库。取消勾选「使用本机素材」可随时切到示意画面 |

选择项只在当前窗口生效。请使用自己有权使用的素材，保存在插件目录外。自选图片优先，每张最大 16 MiB、1,200 万像素，单边不超过 8,192 像素。只读取普通本地文件，不支持动画或链接。预览不会将图片或路径写入设计、生成源码或发行包。

- **等待房间和选角**　下拉框切换地图，点击席位空白处更换预览角色。等待房间的横幅从固定位置向下排列，每条高 32 像素。选角横幅高 28 像素，优先使用卡片上方的空白，矮屏双排布局可退到最后一排下方。两种横幅都会避开顶部信誉提醒，相邻横幅间隔 6 像素。手机宽度仍保留四个席位。出现省略提示时可放大窗口，查看其余徽章和横幅。
- **合作对局**　上方条带显示怪物头像。怪名右侧的距离牌显示目标角色和示例距离，切换「怪物目标」后会同步头像。按住名牌查看基础攻防，松开恢复。关闭插件徽章会保留左侧四名玩家。可在右侧切换地图，点击高亮地格移动怪物，或拖动到侧栏、统计面板附近，检查提示纸条的隐藏和恢复。使用截图时固定取景，仍可拖动怪物。电脑悬停右栏眼睛可读说明，短按后松开切换收纳。手机宽度下长按约 0.4 秒可读说明，松开不会误切换。
- **技能与箭头**　在合作对局右侧菜单切换冷却中、刚使用、已就绪、本轮不可用或未知，勾选「可以反击」查看金色三角。电脑悬停秒表或三角、手机长按可看详细说明。三轮冷却为示例，三角内回箭头为手绘示意。
- **模拟分叉箭头**　在同一菜单开启后，棋盘上会显示红、黄、绿三支箭头，可关闭「显示箭头序号」。右栏眼睛会一起收起或恢复箭头，弹窗遮挡时暂时隐藏。空间不足时可移动怪物或放大窗口。箭头位置、方向和优先级只演示布局，无法根据地图缩略图推断实际路线。这些开关不会写入插件。
- **可重复的取景**　如需在本机固定素材来源，在对应 SDK 的本机偏好文件旁使用同名的 `.scenes.json` 文件，独立于编译器和引用设置。可选字段 `board`、`public`、`pieces` 分别为上述三项的本机绝对路径。`frame` 是原图中预览区域的左、上、右、下像素坐标数组，`anchor` 是棋子落脚点的原图横、纵像素坐标数组。设置 `XINGSHU_SDK_NO_PROFILE=1` 可忽略本机配置。

### 扩展设置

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

在「开发环境」中检查 Python、Tk、正式版 .NET SDK 8+、Roslyn、目标框架引用包、宿主与 Unity UI 依赖。也可以点「自动选择 SDK」，确认路径后保存偏好。窗口和命令行共用这份设置。它仅对当前用户的这份 SDK 生效，不会安装软件或修改系统环境变量。预检只在内存中查看游戏清单和程序集格式，实际编译另用 `doctor`。

打开可视化项目后，「设计引用」会按已保存的控件检查设置页、怪物提示和自定义配色用到的文件。缺失文件按用途列出，同一个 DLL 只列一次。「按需补齐」表示编译时可使用 SDK 的设置页声明。指定引用目录后只检查该目录，不会再从游戏目录拼入其他文件。改填路径后点「重新检查」可预检草稿，点「保存偏好」才会记住新路径。若设计与生成源码尚未同步，先核对设计和备份。手写扩展及各客户端的实际兼容性仍需编译和实机验证。

### 自动读取本机发行引用

首次使用时可以把「发行引用」和「游戏目录」都留空。先看「开发环境」中的游戏渠道、检测到的程序集数和缺少的 UI 模块。装有多个渠道时，在主窗口选择目标游戏 EXE 所在目录，再打开「开发环境」。命令行可以用 `env --game "D:\Games\AstralParty"` 限定本次检查。发行操作也接受 `--game`。自动查找不会填写部署目标，部署时必须明确选择游戏目录。

SDK 优先使用 `--refs`，其次为 `XINGSHU_SDK_REFS`、项目的 `references/` 和本机偏好。没有指定来源时才查找游戏。显式目录缺件时会保留错误提示。需要禁用自动读取引用时，设置 `XINGSHU_SDK_NO_GAME_REFS=1`。只想关闭场景图片读取时用 `XINGSHU_SDK_NO_GAME_ART=1`。

SDK 只查同一安装的 Managed 目录或当前资源清单。选择的目录或主资源包必须同时含 `mscorlib.dll`、`XingShu.Runtime.dll`、`AstralParty.Runtime.dll` 与 `UnityEngine.CoreModule.dll`。拆分存放的 Unity 模块须在同一清单中有唯一地址和唯一可用包。工具不会从其他渠道、旧版缓存或备份目录拼凑，也不会把游戏原生程序当作 C# 引用。未取得可用引用时，纯托管插件仍可尝试 Windows 基础模式。

如果所选游戏安装目录已有 `xingshu/references/` 配套引用集，SDK 会逐项比对当前游戏的全部已识别文件。只有它们都存在且内容一致，额外的 Unity 模块也在本机 `ScriptingAssemblies.json` 和 SDK 允许名单内，才会改用这套本地引用。正常使用无需创建此目录。清单中列出的名称不能代替 DLL。

发行编译时，自动找到的程序集仅暂存于本次操作的临时目录。编译前会检查程序集名称与宿主 API。只有 `ide` 和会同时创建编辑器工程的 `demo` 需要在本机 SDK 偏好文件旁保留独立的 `.ide` 引用缓存，供代码提示使用。客户端更新后请重新生成编辑器工程。缓存和游戏程序集不随插件或 SDK 发布。请只使用有权使用的本机文件。

### 随包的设置页编译声明

在「开发环境」看到「随包提供　设置页发行」时，SDK 会为 `settings` 模板和可视化设计器的标签、按钮、开关、整数滑条提供编译接口。保留「发行引用」为空即可。第一次发行前先用 `doctor` 检查模板和生成的设置页，再用 `check 项目目录 --compile` 检查自己的插件。最终使用 `pack 项目目录` 生成插件 ZIP。

SDK 自带[编译声明源码](../tools/community_sdk/contracts/)，没有 Unity 原版 DLL。当前自动匹配范围为 Steam 国服 3.3.0、Unity 2022.3.62f3 的一组框架和核心文件。SDK 先核对 `mscorlib` 和 `UnityEngine.CoreModule` 的文件摘要，再检查本机宿主与游戏主程序集所引用的 UI 版本。只有三个 UI 模块都缺少且检查通过时才会按需生成仅含编译接口的引用。运行插件时，实际控件由游戏和星枢宿主提供。请勿把临时引用或编辑器缓存放入插件包。

### 手写插件与发行打包

在开发者窗口选择项目，打开「发行打包」。先点「验证引用」检查编译环境，按需点「生成编辑器工程」更新代码提示。点「验证发行编译」会编译当前项目并在临时目录试装。确认无误后点「生成发行 ZIP」，可在项目的 `dist/` 找到投稿用文件。上述操作不会上传、部署或运行插件。请另行验证实际运行效果。

手写插件优先使用检测到的同版程序集。除设置页外，SDK 还核对游戏主程序集摘要，对匹配版本按需补齐下列常用接口。随包基础范围见[声明文件](../tools/community_sdk/contracts/)。

**本机元数据自动补充**　在匹配的 Steam 国服 3.3.0 上，无需配置额外目录。准备发行引用和编辑器工程时，SDK 会读取同一组游戏、宿主和依赖程序集记录的 Unity 调用签名和字段类型，在缺少的候选模块中补充方法和属性。例如可用 `LayoutRebuilder.ForceRebuildLayoutImmediate(rect)` 刷新布局，读取 `inputField.isFocused`，或设置 `slider.fillRect`、`scrollRect.inertia`。自动生成的源码只写入本次工作临时目录。生成编辑器工程时会在本机缓存核对后的引用。换版本后请重新生成编辑器工程。

调用记录只覆盖这组程序集实际引用的接口。只记录了写入的属性不会自动获得读取权限。SDK 跳过有冲突的签名、无法确认的类型、泛型方法和 `ref`、`out` 参数，不推测枚举值、构造函数或继承关系。补充声明本身编译失败时，该模块回退到随包声明。手动选择的引用集不会自动改写。若仍有缺项，请通过 `--refs` 提供完整同版引用。调用记录不能证明运行时可访问性和目标设备支持情况，发布前请做实机验证。

发行编译先使用真实引用，已知的设置页模板会预先准备三份 UI 声明。手写代码遇到缺项时，SDK 会读取本轮 Roslyn 的结构化诊断，按已核对的模块名和接口名选择声明，并在临时目录中重新编译。比如代码引用 `UnityWebRequestTexture` 时，会先处理其依赖的 `UnityWebRequest`。每轮必须有新增引用，最多补齐三轮。已存在的 DLL 不会被替换。诊断不明、出现语法错误、没有新增候选或版本不一致时停止，保留编译错误。不会联网下载 DLL、自动修改代码或将猜测的接口放进发行包。

| 用途 | 随包声明覆盖示例 |
|---|---|
| 图形与控件 | `Image.sprite`、`RawImage.texture`、`Button.onClick`、`Toggle.onValueChanged`、`CanvasGroup.alpha` |
| 图片读写 | `LoadImage`、`EncodeToPNG`、`EncodeToJPG(tex, quality)` |
| 键鼠与触摸 | `Input.GetKeyDown`、`Input.mousePosition`、`Input.GetTouch` |
| 即时界面 | `GUI.Label`、`GUI.Button`、`GUI.DrawTexture` |
| 动画 | `Animator.Play`、`Animator.SetTrigger` |
| 网络请求 | `UnityWebRequest.Get`、`SendWebRequest`、`DownloadHandler.text` |
| 网络图片与截图 | `UnityWebRequestTexture.GetTexture`、`DownloadHandlerTexture.texture`、`ScreenCapture.CaptureScreenshot(string)` |
| 物理与碰撞 | `Physics.Raycast` 的部分重载、`Rigidbody.velocity`、`Collider.bounds`、`Collider2D.OverlapPoint`。2D 支持还需匹配本机 Cinemachine、UniTask |
| 粒子与时间轴 | `ParticleSystem.Play`、`ParticleSystem.main`、`PlayableDirector.Evaluate` |
| 视频与音频类型 | `VideoPlayer.Prepare`、`Play`、`Pause` 和 `AudioClip` 类型。匹配的本机调用记录可补充音频成员 |
| 字形与移动端 | `Glyph.metrics`、`FaceInfo.pointSize`、`AndroidJavaObject.Get<T>` 等。平台相关代码仍需在对应设备验证 |

环境报告中的 `gameReferences` 是实体文件，`missingUi` 记录原版 UI 文件缺项，`sdkUiContracts` 和 `sdkUnityContracts` 分别列出 UI 与其他模块的候选声明。`preflight` 静态模式只按源码估计，`preflight --compile` 成功后显示本次实际补齐的模块。部分 UI 模块缺失、手动引用集缺件、热更后版本不匹配或使用了未覆盖的接口时，仍可能需要完整的同版引用。仅有完整编辑器接口也无法证明目标游戏保留了对应功能。

「开发环境」和 `env` 的文本报告会标明检测到的 .NET SDK 来自随包目录还是本机其他位置。如果随包工具损坏或不完整，会提示首个异常文件及本机替代 SDK 的检测结果。请重新完整解压到空目录，避免从其他版本拼接文件。预检不执行编译。自动化仍可通过 `bundledDotnet` 和 `dotnet` 判断是否选中随包版本。

如需指定便携 SDK，可在下列命令中换成自己的可信绝对目录。去掉 `--save` 只做预检。只传 `env --save` 时会自动选择可用的 SDK。使用 `env --reset` 清除本机偏好，临时隔离可以设环境变量 `XINGSHU_SDK_NO_PROFILE=1`。

```powershell
python tools/xingshu_sdk.py env --dotnet "D:\DotNetSDK" --refs "D:\XingShuRefs" --save
```

在含 `plugin.json` 的项目目录运行 `env` 会自动识别当前项目。开发者窗口按「项目目录」检查，留空时只做全局预检。切换项目、游戏目录或更新偏好后，请重新检查。后台检查时仍可修改路径，点「重新检查」获取新结果，窗口不会再显示旧路径的结果。

检查时会区分已失效的偏好和当前实际采用的路径。只改一项时，其余偏好会保留。窗口中可单独清空一项后保存。若其他窗口已更新配置，先重新打开「开发环境」核对再保存或清除。手写项目的设置页依赖显示「未判定」时，请核对代码所用引用。命令行重定向的源码、JSON 和路径使用 UTF-8。

选择已有项目后，「打开编辑器」可调用检测到的 VS Code、Visual Studio 或 Rider。需要完整代码提示或更改 SDK、引用、清单后，请先用 `ide` 重新生成工程文件。编辑器可能加载项目任务，请仅打开可信项目。

## 组件许可记录与命令行

**离线查阅**　启动前可直接打开 `COMPONENT-TERMS.txt`、`runtime/LICENSE.txt`、[Python 第三方声明](../tools/community_sdk/PYTHON_NOTICES.txt) 和 `runtime/NOTICE.md`。完整版另有 `dotnet/LICENSE.txt` 和 `dotnet/ThirdPartyNotices.txt`。窗口的「Python 许可」页会定位到 Windows 附加条件，向上滚动仍可读完整原文。「Python 声明」页可搜索 Expat、libmpdec 等组件。两种 Windows 包都会核对声明文件，文件缺失或内容不符时请从可信来源重新完整解压。

| 操作 | 快捷键 |
| --- | --- |
| 查找当前页的文字，切换页签会重新匹配 | Ctrl+F |
| 跳至下一处或上一处 | F3 或 Shift+F3，查找框内也可用 Enter 或 Shift+Enter |
| 调整正文字号，范围 80% 到 150% | Ctrl 加上加号或减号，Ctrl+0 重置 |
| 清空查找并返回正文，未在查找时关闭窗口 | Esc |

**启动异常**　若启动脚本提示缺失文件，请重新完整解压。若窗口未能打开，可在 SDK 根目录运行 `.\runtime\python.exe -B -X utf8 tools\xingshu_sdk.py studio` 查看诊断。若保存确认时空间不足或没有权限，修复后点「重试」，条款未变就无需再次同意。损坏的普通确认文件会在下次明确确认后重写，链接或异常目录不会被替换。

同一 Windows 用户、相同包型和条款只需确认一次。移动目录、重新解压或从窗口调用命令行均可复用。切换到首次使用的完整版或更新了组件条款时会再次提示。记录只含确认标记和摘要，保存在 `%LOCALAPPDATA%\XingShu\CommunitySDK\consent-<摘要>.txt`，不会上传、写进项目或随包分发。`env --reset` 和 `XINGSHU_SDK_NO_PROFILE=1` 仅影响偏好，许可记录独立保存。需要重新确认时，关闭 SDK，移除对应的本机确认文件后重开。

**仅使用命令行**　在交互终端运行 `.\runtime\python.exe tools\xingshu_sdk.py examples`，可输入页码查看原文，明确输入 `AGREE` 才会继续。自动化使用同一用户已确认的记录。`--json` 和非交互命令不询问，尚未确认时返回非零退出码。JSON 报告使用 `component_terms_required` 表示需先确认。遇到 `component_terms_invalid` 请从可信来源重新解压到空目录，遇到 `component_terms_storage` 请检查当前用户目录权限及磁盘空间。轻量源码包不附这些微软组件，不触发此流程。

## 第一次试跑

在包含 `tools/` 和 `XingShu-Dev/` 的目录打开终端。Windows x64 便携版可把 `python` 换成 `.\runtime\python.exe`，轻量源码包可用 `py -3`，其他系统可用 `python3`。

```sh
python tools/xingshu_sdk.py --version
python tools/xingshu_sdk.py demo
```

`demo` 新建 `HelloParty/`、生成编辑器工程并在本机运行随包示例。看到 `desktop` 和 `mobile` 各一行 `PASS`，就完成了离线试跑。能编译发行包时，示例 ZIP 会单独放入 `HelloParty/dist/demo/`。已有同名目录会保留，可用 `demo HelloParty2` 另建一个。

打开 `HelloParty/Plugin.cs`，修改“出发前记得确认地图”，再运行下面两条命令。在 `[RoomWait]` 日志里找新文字。默认开关应先从 True 变成 False，复开后从 False 变回 True。

```sh
python tools/xingshu_sdk.py check HelloParty
python tools/xingshu_sdk.py compile HelloParty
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
| [settings](../tools/community_sdk/examples/settings.cs) | 创建设置页、卡片和开关。模拟时输出日志，发行可使用随包设置页声明或完整的 Unity UI 引用 |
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

`doctor` 不传项目时检查当前目录。指定项目后可看到实际编译器、引用来源和忽略的 DLL。具备发行引用时会试编译基础示例。匹配到设置页声明或完整 UI 引用后，还会试编译设置页模板和含四类控件的可视化页面。检查自己的项目请用 `check HelloParty --compile`。

工具优先使用已保存的 SDK 目录，其次检查工具包内的 `dotnet/`、PATH、DOTNET_ROOT 和常用安装位置。想恢复随包版本，可在「开发环境」清空 .NET 路径并保存。随包 .NET 仅用于工具启动的子进程，不注册到系统 PATH。可用 `env` 核对版本和来源。系统终端的 `dotnet --list-sdks` 可能看不到随包版本，外部编辑器也有自己的 SDK 查找设置。

发现 `System.Core` 或 Unity 网络模块及配套引用时，`doctor` 会编译最小调用来检查组合，结果写入 `moduleCompile`。不会运行这些调用或发送请求。遇到 CS0012 提示缺少 `Uri` 或 `ISet`，请检查 `System.dll`、`System.Core.dll` 和 Unity 引用是否配套。同名文件的程序集身份可能不同。

`ide` 生成 `HelloParty/XingShu.Plugin.csproj`，供 VS Code、Visual Studio 或 Rider 提示和跳转。清单、SDK、引用目录变化或清空 `obj/` 后重新运行。请勿上传编辑器生成的 `EditorOnly.dll`。

| 环境 | 能验证什么 | 仍需确认什么 |
| --- | --- | --- |
| 模拟环境 | 无真实引用的编辑器工程、`compile` 和 `test` 使用 .NET SDK 引用、模拟宿主及 `XINGSHU_SIMULATOR` 宏 | 现代 .NET 库如 `System.Text.Json` 在游戏中可能不可用。直接调用游戏或 Unity 接口的代码需要相应的引用和发行检查 |
| Windows 基础发行 | Windows 已装 .NET Framework 4.x 时，使用系统 `mscorlib` 与星枢公开契约编译纯托管插件 | 不包含完整 Unity、游戏类型或其他框架库 |
| 真实引用发行 | `ide`、`check --compile`、`dev`、`pack` 和 `preflight --compile` 可指定目标环境的引用 | 编译通过后仍需实测画面、交互和设备兼容性 |

需要手动提供引用时，请选择与目标游戏和星枢版本匹配的同一套文件。至少需要真实的 `XingShu.Runtime.dll` 和 `mscorlib.dll`。设置页还需要 `UnityEngine.CoreModule.dll`、`UnityEngine.UI.dll`、`UnityEngine.UIModule.dll` 和 `UnityEngine.TextRenderingModule.dll`。根据功能加入 `System.dll`、`System.Core.dll`、`AstralParty.Runtime.dll` 等。图片与 JSON 功能可能还需要 `UnityEngine.ImageConversionModule.dll` 和 `UnityEngine.JSONSerializeModule.dll`。完整名单见 [REFERENCE_NAMES](../tools/community_sdk/game_references.py)。

```powershell
python tools/xingshu_sdk.py doctor HelloParty --refs "D:\XingShuRefs"
python tools/xingshu_sdk.py ide HelloParty --refs "D:\XingShuRefs"
python tools/xingshu_sdk.py check HelloParty --compile --refs "D:\XingShuRefs"
```

后续发行命令请使用同一组引用。

## 离线测试能说明什么

`compile HelloParty` 仅在临时目录里编译模拟宿主和插件。它不会加载插件、生成发行包或部署。正式发行前请单独运行 `check HelloParty --compile`。基础模式依赖 Windows .NET Framework 4.x，使用游戏和 Unity 类型时还需匹配的引用。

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

**跟随右栏收起**　在支持此约定的核心中，使用 API 1 的 `RegisterMonsterHeadBadge`，让提供者 ID 以 `xingshu:fold:1:` 开头，后面拼上自己的插件 ID 和唯一后缀。注册与注销使用同一个完整 ID。可视化项目会自动生成这两步。手写项目可参考下面的代码。

```csharp
// 初始化时注册，返回 null 可按怪物隐藏。回调可能在每帧多次调用。
context.RegisterMonsterHeadBadge("xingshu:fold:1:" + Id + ".notice", 110,
    monster => "[color=#FFC83D]留意反击[/color]");

// 在 Shutdown 中注销。
context.UnregisterMonsterHeadBadge("xingshu:fold:1:" + Id + ".notice");
```

合作对局的右栏眼睛可收起这组提示，回放中不提供该入口。弹窗遮挡期间暂停显示。名牌排布后，若提示挤到屏幕外或撞到左栏、右栏眼睛、统计面板，会优先省去新提示，保留原有徽章。旧提供者无需修改。旧核心会把带前缀的提供者当作普通怪物徽章，仍能显示文字，无法跟随右栏收起。不要依赖收起或显示回调执行游戏逻辑。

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

开发者窗口的「发布前检查」对应 `preflight BoardNote --review`。它只读本地项目，按「需修复」「请核对」「提示」列出设计同步、文案省略、条件、资源、投稿信息和已有发行包的问题。没有发行包时可先整理文案。检查不会生成 ZIP、编译、试装、执行插件或上报数据。

可附加 `--previous <上一版.zip>` 核对同一插件的版本，或加 `--json` 获取分级结果。静态检查发现错误返回 2，配合 `--strict` 时有警告也返回 2，单纯的提示不会阻止通过。`--review` 不能与 `--compile`、`--refs` 同用。静态检查通过后，仍需单独验证编译、安装和实机效果。

`preflight` 核对清单、资源、正式包、示例身份和投稿字段长度，输出投稿摘要、入口链接与检查结果。默认只用时间戳提示源码可能比 ZIP 更新。需核对源码与发行包是否一致时，使用 `--compile`。

| 选项 | 行为 |
| --- | --- |
| `--compile` | 使用当前引用重新编译并临时试装。已有正式 ZIP 时核对整包 SHA-256，不覆盖文件。若压缩结果不同，逐项核对文件名、顺序、元数据和解压后的全部字节，匹配后对原包副本执行临时试装并复核原包摘要。JSON 的 `archive.rebuiltSha256` 会列出此次重新生成的摘要 |
| `--previous <上一版.zip>` | 对比同 ID 的旧包，列出变化的清单字段、增删改的资源，提醒版本号是否递增 |
| `--strict` | 常规投稿复核有警告或未指定 `--compile` 时返回退出码 2。静态检查按上面的规则处理 |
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

**1.4.0 变更**　新增怪物提示、横幅和徽章配色、交互式场景预览、`new --template hud`、离线编译 `compile` 和发布前静态检查 `preflight --review`。沿用引擎 2.1 和 API 1。旧版设计器无法读取新控件和配色，团队协作时请同步更新工具。

**1.3.0 变更**　新增可视化项目向导、界面设计、低代码事件规则、规则试用和本机环境配置。命令行新增 `env`、`design` 和 `new --template visual`。引擎 2.1 与 API 1 保持不变。

**1.2.0 变更**　新增本地开发者窗口与 `deploy`、`console`、`replay`。引擎和 API 版本不变。运行 `python -B -m unittest discover -s tools -p "test_sdk_*.py"` 可用临时目录和合成回放检查开发工具，无需编译插件。

**1.1.0 变更**　提供六个模板、项目级环境诊断、按发行引用试编译、独立双平台模拟、本地预览切换和投稿前复核。继续使用 API 1，单入口与目录要求适用于本工具生成的包。不强制其他已发布插件迁移。不同宿主版本的安装恢复与热重载能力可能有差异。

- 网页和启动器随构建提供的 SDK 对应该次构建，优先使用包内指南。在线源码与文档跟随 GitHub `main`，版本可能不同。开发预览或未附包的构建保留源码入口。
- **发行准备**　维护者在发行工作区运行一次 `python tools/xingshu_sdk.py runtime --fetch`，仅获取缺少的 [锁定依赖](../tools/community_sdk/portable_lock.py)，不安装。默认缓存按工作区隔离。离线发行机可用 `XINGSHU_SDK_RUNTIME_CACHE` 指向放有相同原始 ZIP 和 wheel 的本机绝对目录。运行 `python tools/xingshu_sdk.py runtime` 离线核对文件长度、SHA-256、许可和必需文件。校验失败时，请将损坏的原件移出缓存再重新获取。
- **便携版**　`python tools/xingshu_sdk.py bundle --portable` 离线导出 `dist/XingShu-SDK.zip`。可在 `bundle` 后指定输出路径。请提前备好缓存，缺件会中止导出。不会收集维护者安装的 Python、游戏文件、插件、路径或偏好。单独的运行环境来自 [Python Windows 发行源](https://www.python.org/ftp/python/index-windows.json) 和锁定的 PyPI wheel，详情见包内 `runtime/NOTICE.md`。它只为静态 PC 图片读取提供所需模块，不提供音频导出、移动端 ASTC 编码或 pip。
- **离线开发包**　维护者使用 `python tools/xingshu_sdk.py runtime --full --fetch` 额外缓存 [微软 Windows x64 .NET SDK 10.0.405](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) 原包。用 `runtime --full` 离线核对全部依赖，包括原包 SHA-512、编译器、匹配的框架引用包和许可文件。发行前核对再分发条件及用户许可流程，保留 `dotnet/LICENSE.txt`、`dotnet/ThirdPartyNotices.txt` 和随附声明。单独用 `bundle --full` 导出 `dist/XingShu-SDK-Full-win-x64.zip`。仅运行环境解压后约 827 MiB，建议单独分发。不会自动纳入网页和启动器的默认包。
- **轻量源码包**　`bundle --source-only` 仅导出源码。直接调用 CLI 的 `bundle` 而不指定包型时仍保留原有自动选择逻辑，有缓存目录、设置依赖路径或启用正式发行要求时会选便携版。三个版本都含许可证、工具、模板、检查所需源码及本指南。正式交付请明确传入包型。

### 网页和启动器随附哪种 SDK

Hub 通过进程环境变量 `XINGSHU_SDK_FLAVOR` 选择包型。未设置时固定选 `source`，不受维护者缓存、依赖路径或强制开关影响。只接受下表的小写值。空值、拼写错误或额外空格会中止处理。使用 Windows 包前先完成[分发核对](../tools/community_sdk/REFERENCES.md)。

| XINGSHU_SDK_FLAVOR | Hub 传给 bundle 的选项 | SDK 指南下载名 | 导出超时 |
| --- | --- | --- | --- |
| `source`（默认） | `--source-only` | `XingShu-SDK.zip` | 15 秒 |
| `portable` | `--portable` | `XingShu-SDK-Portable-win-x64.zip` | 60 秒 |
| `full` | `--full` | `XingShu-SDK-Full-win-x64.zip` | 180 秒 |

Hub 中的 `XINGSHU_REQUIRE_SDK=1` 只控制导出失败是否中止。未强制时，缺少工具或依赖会保留源码链接，绝不改发其他包型。若交付必须带便携版，需同时设置 `XINGSHU_SDK_FLAVOR=portable` 和 `XINGSHU_REQUIRE_SDK=1`。完整版体积较大，先核实渠道容量与授权。归档输出前会核对实际文件清单与所选包型。

### 维护者检查
- `python -B -m unittest discover -s tools -p "test_sdk_*.py"` 可单独验证部署、控制台、回放和窗口。用例使用临时目录、占位文件和合成日志，无需游戏和 .NET。窗口布局测试仅在带 Tk 的 Windows 桌面会话运行。
- `python -B tools/test_community_sdk.py` 运行工具规则测试。显式设置 `XINGSHU_TEST_SDK=1` 会额外执行编译、模拟和临时试装，设置 `XINGSHU_SDK_REFS` 可对照真实引用。Windows 完整仓库还可运行 `XingShu-Dev/tools/test_match_lifecycle.ps1 -PluginScopeOnly` 检查宿主。追加 `-SdkIntegration` 会从仓库模板生成两版插件 ZIP，在临时目录中用宿主加载 DLL，检查升级、开关和卸载。该测试用替身模拟 Unity 控件，仍需进游戏核对画面。
- 完整仓库中，运行 `python -B tools/test_source_export.py` 验证源码导出。使用支持 TypeScript 的 Node.js 运行 `node AstralParty-Hub/src/test/sdk_submission.test.mjs` 验证投稿数据与下载包逻辑。页面渲染另由 `plugin_sdk_guide.test.mjs` 覆盖。
