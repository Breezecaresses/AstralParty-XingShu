# 星枢社区 SDK 1.4.0 · 引用来源与分发条件

核对日期 2026-12-27 · Windows x64 · 插件 API 1

## 开发者解压后怎么用

1. 使用可信来源的完整离线开发包，完整解压并双击「启动星枢 SDK.cmd」。首次启动时阅读组件许可，自主选择是否同意。详见[首次启动及命令行说明](../../docs/community-sdk.md#可视化入门)。保留目录结构。「SDK 目录」「发行引用」通常都可以留空。离线编译与模拟试跑使用模拟宿主，无需安装游戏。
2. 正式发行涉及游戏或 Unity 时，在「开发环境」核对自动识别的渠道与引用数量。SDK 优先使用手动指定的引用，其次检查环境变量、项目 references 目录、本机偏好，最后查找本机游戏。指定了游戏目录就只核对该安装。若有旧配置挡住自动识别，先检查这些来源。
3. 安装匹配的游戏和星枢核心后仍有缺项时，只接入有权使用的同版引用集。不要从其他渠道拼 DLL，也不要用 dotnet/packs 替代游戏框架。
4. 投稿只交「发行打包」生成的插件 ZIP。请勿夹带 SDK、游戏 DLL、IDE 引用缓存、临时声明产物或无权分发的素材。生成的 IDE 工程指向本机缓存，换电脑或更新游戏后请重新生成。

## 完整开发包的边界

| 来源 | 处理方式 | 权利和使用条件 |
| --- | --- | --- |
| 星枢 SDK 代码、模板、接口源码、模拟宿主、自写的 18 份编译声明 | 随源码提供。实际 DLL 优先，声明仅用于编译 | 遵守[星枢项目许可](../../LICENSE)。第三方衍生发布须标明独立身份，按要求命名、署名、链接上游，公开完整源码并保留同一许可。禁止付费转售和闭源重打包 |
| Python 3.14.11、Tcl/Tk 9、Pillow 12.2.0、UnityPy 1.25.0 和读图依赖 | 便携版与完整版可在满足许可时附带。仅供 Windows x64 读图与工具运行 | 保留各自的许可、版权、免责声明和改动说明。Windows Python 另含微软许可组件。详见下方核对项 |
| .NET SDK 10.0.405、Roslyn、运行时、net10.0 目标引用包 | 完整版可在符合微软及随附组件条款时集成。源码包和便携版不内置 .NET | 作为有实质独立功能的工具的一部分提供，不能仅按仓库许可重新授权。发行方须满足下方分发条件 |
| 开发者本机游戏、宿主、Unity 原版文件、预览素材和游戏随附第三方程序集 | SDK 不附这些文件。需要时从开发者有权使用的安装或显式提供的同版引用集读取 | 未核实游戏副本独立转发权。兼容性及来源也要求使用目标安装。自动识别不会授予复制、提取、修改或发布权 |
| 从本机托管元数据生成的补充声明 | 仅在本机按需生成。正式编译使用临时目录，显式生成 IDE 工程才保留本机引用缓存 | 不从客户端导出实现代码，不随 SDK 或插件交付。调用记录无法证明所有成员在运行时可用 |

## 本机识别的 19 个真实程序集

以下为 Steam 国服 3.3.0、BuildID 25951331、Unity 2022.3.62f3 的一次样本。**自动识别至少需要同套的 mscorlib.dll、XingShu.Runtime.dll、AstralParty.Runtime.dll 和 UnityEngine.CoreModule.dll。** 其余依客户端和插件而定。四个基础文件的要求不适用于离线模拟。

| 本机文件 | 选择本机版本的原因 |
| --- | --- |
| `AstralParty.Runtime.dll` | 游戏代码与配置类型。未找到可作为独立 SDK 引用向第三方转发的授权 |
| `XingShu.Runtime.dll` | 星枢宿主决定实际 API 和版本。项目许可允许有条件的社区衍生发行，本 SDK 仍按目标宿主读取 |
| `mscorlib.dll`、`System.dll`、`System.Core.dll` | 游戏使用的框架程序集，不能用微软开发工具中同名的程序集替换 |
| `UnityEngine.CoreModule.dll`、`UnityEngine.JSONSerializeModule.dll`、`UnityEngine.AssetBundleModule.dll` | [Unity 软件条款 §2](https://unity.com/legal/editor-terms-of-service/software)规定运行时集成分发的条件，不能据此推定脱离项目单独发放开发引用的权利 |
| `Cinemachine.dll`、`Unity.Addressables.dll`、`Unity.ResourceManager.dll`、`Unity.RenderPipelines.Core.Runtime.dll` | 需核对实际版本及用途。上游[相机包](https://github.com/Unity-Technologies/com.unity.cinemachine/blob/main/com.unity.cinemachine/LICENSE.md)、[资源包](https://docs.unity3d.com/Packages/com.unity.addressables@1.21/license/LICENSE.html)、[渲染包](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.core/LICENSE.md)涉及 [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license) 的有效引擎许可、关联用途及署名条件 |
| `UniTask.dll`、`UniTask.Addressables.dll`、`Google.Protobuf.Runtime.dll` | 独立上游 [UniTask](https://github.com/Cysharp/UniTask/blob/master/LICENSE) 和 [Protobuf](https://github.com/protocolbuffers/protobuf/blob/main/LICENSE) 可按 MIT、BSD-3-Clause 等相应条件分发。需先查明具体版本、编译选项、生成代码和改动来源，游戏中的同名文件不能仅凭库名判断 |
| `DOTween.dll`、`EasySave3.Runtime.dll`、`spine-unity.dll`、`spine-csharp.dll` | [DOTween](https://dotween.demigiant.com/license.php) 区分标准版和 Pro。[Easy Save](https://assetstore.unity.com/packages/tools/utilities/easy-save-the-complete-save-game-data-serializer-system-768) 涉及[资源商店条款](https://assetstore.unity.com/browse/eula-faq)。[Spine](https://github.com/EsotericSoftware/spine-runtimes/blob/4.2/LICENSE) 有编辑器许可和分发条件。未确认游戏内副本可作为独立开发引用转发 |

以上以文件来源和实际使用方式划分。Steam 用户还须遵守[订户协议第 2 节](https://store.steampowered.com/subscriber_agreement/?l=schinese)及游戏的具体条款。未核实其他渠道、开发者和发行方是否另有授权。请仅在适用条款及法律允许的范围内读取本机文件。设置 `XINGSHU_SDK_NO_GAME_REFS=1`、`XINGSHU_SDK_NO_GAME_ART=1` 可分别关闭自动引用与预览读图。

## 缺失模块如何处理

- `UnityEngine.TextRenderingModule`、`UnityEngine.UIModule`、`UnityEngine.UI` 和其他 15 个扩展模块随附的是[自写声明源码](contracts/)。仅对验证过的自动引用组合启用。若有同版原件则优先使用。三份 UI 原件部分缺失或手动指定的集合不完整时，不混搭引用。
- 匹配版本还可按[托管引用记录](unity_metadata.py)补充方法和属性。示例客户端的 13 个模块可新增 184 项方法或属性，覆盖 24 个新增类型。已核对 239 条调用与访问器签名。未自动推断泛型约束、枚举值、继承关系和 ref/out 区别。此范围未经实际发行编译和实机验证。
- TapTap 样本未检测到宿主，Steam 国际服样本未定位唯一的当前程序集包。均不借用其他渠道文件。可以继续使用离线设计和模拟。

## 发行方交付前核对

本节供发布、镜像或转交 Windows 工具包的主体核对。只用工具开发并发布自己插件的用户，无需替 SDK 发行方承诺已完成这些事项。

### 交付前先确认分发权

- [ ] 确认发行主体、适用许可版本、目标地区和渠道。按[星枢项目许可](../../LICENSE)保留有效版权、完整许可和适用的源码入口。独立衍生版按要求命名、标明身份，在关于页和发行页署名 Breezecaresses 并链接[上游项目](https://github.com/Breezecaresses/AstralParty-XingShu)。第三方二进制文件各自的授权单独保留。
- [ ] **两种 Windows 包**都核对 [CPython Windows 附加条件](https://github.com/python/cpython/blob/3.14/PC/crtlicense.txt)及实际 `runtime/LICENSE.txt`。区分 Python 中链接的微软代码和另外附带的 `vcruntime140.dll`、`vcruntime140_1.dll`。对独立运行库逐项确认发行主体能依赖的分发授权、适用的 Visual Studio 许可及对应 REDIST 清单，参见[微软 VC++ 再分发说明](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files?view=msvc-170)。不能仅凭原包存在文件推定有权转发，也不要求普通插件作者安装 Visual Studio。
- [ ] **完整版**逐项比对 [Windows .NET 文件分类](https://github.com/dotnet/core/blob/main/license-information-windows.md)、随包 `dotnet/LICENSE.txt`、[.NET Library 第 3 条](https://github.com/dotnet/runtime/blob/main/src/installer/pkg/LICENSE-MSFT.TXT)和各子组件许可。注意 WPF 的 `vcruntime140_cor3.dll` 与 Python 所带运行库的授权来源不同。
- [ ] **完整版的 D3DCompiler_47_cor3.dll** 对照 [WPF 改名说明](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md)、[Windows SDK 许可第 2、7、8 节](https://learn.microsoft.com/en-us/legal/windows-sdk/license)及 [REDIST 清单](https://learn.microsoft.com/en-us/legal/windows-sdk/redist)。核实重命名文件的来源、未改动状态及传统 Windows 桌面应用场景。确认不用于 UWP，向第三方披露该组件基准测试结果前须核对书面批准要求。原包内的 MIT 文件不能代替这项核对。

### 发行主体承担的义务

- [ ] 只将许可允许的目标代码随有显著独立主要功能的程序交付，记录星枢的可视化设计、场景预览、插件开发与测试功能。避免把微软工具链单独提供下载。遵守适用的平台、出口、最终用途及用户限制，不得用于恶意、违法或欺骗程序。
- [ ] 展示有效版权，保留微软及第三方的版权、商标、专利和许可声明，不以微软商标命名或暗示微软背书。不得将微软代码纳入强制披露源码或要求授予修改权的排除性许可。核对适用的担保、责任限制和数据收集告知。
- [ ] 由实际发行主体审阅并承担适用的抗辩、赔偿及使微软免受损害的义务，范围包括与程序分发或使用有关的索赔及律师费。首次启动的用户确认无法替代发行主体承担这些责任。
- [ ] 对下游分销方与外部用户分别落实至少同等保护的约定。请发行主体或法律顾问按实际授权核准[组件使用条款](component_terms.py)和交付流程，分销协议需覆盖下游继续分发。留存版本、包的摘要、适用条款和渠道落实依据。未能确认授权或保护范围的组件先不对外分发，可单独评估轻量源码包。

### 同意流程的边界与交付验收

- [ ] 网页及启动器默认只附源码包。发行方显式设置 `XINGSHU_SDK_FLAVOR=portable` 或 `full` 才会带 Windows 运行环境。正式交付须带 ZIP 时同时使用 `XINGSHU_REQUIRE_SDK=1`，详见[包型选择](../../docs/community-sdk.md#网页和启动器随附哪种-sdk)。核对实际归档内容及下载名。
- [ ] 保留 [Python 第三方声明](PYTHON_NOTICES.txt)。后半部分来自锁定的 CPython 3.14.11 Windows 原包 `Doc/html/license.html` 中全部 23 节第三方说明。保留可选模块和其他平台的说明，不代表它们全部随附。导出时统一该文本的换行为 LF，原包许可文件保持原样。
- [ ] 升级时复核前半部分的 Windows 版本与版权。依据 [内置组件清单](https://github.com/python/cpython/blob/v3.14.11/Misc/sbom.spdx.json)、[Windows 外部依赖清单](https://github.com/python/cpython/blob/v3.14.11/Misc/externals.spdx.json) 和实际文件，核对 Expat 2.11.0、[HACL*](https://github.com/hacl-star/hacl-star/blob/8ba599b2f6c9701b3dc961db895b0856a2210f76/dist/LICENSE.txt)、KaRaMeL 及 macholib。Windows 采用外部 mpdecimal 4.0.0，Python 核心使用 zlib-ng 2.2.5，Tcl 9.0.5 另带 zlib 1.4 与 LibTomMath。各项来源见声明正文。核对新增和移除的组件后同步版本、正文及 [SHA-256](component_terms.py)。
- [ ] 两种 Windows 包的 `COMPONENT-TERMS.txt` 可在启动前直接阅读。首次使用开发者窗口或交互命令行时由用户明确选择，拒绝或关闭不进入工具。窗口依赖随包 Python 和运行库，此时它们已经启动。直接运行包内独立工具也不经过 SDK 确认。若渠道要求交付或运行任何组件前即取得同意，请在下载、转交或授权入口落实，不能只靠窗口、README 或预置确认文件。
- [ ] 确认记录仅供同一用户本机复用，无法证明特定身份或替代分销协议。分发前排除本机记录、偏好、游戏文件和缓存。升级依赖时重新审阅条款、许可摘要及[锁定输入](portable_lock.py)，同步调整离线正文和验证。不要复用旧版确认文件放行新版。
- [ ] 保留 `runtime/LICENSE.txt`、`runtime/NOTICE.md`、`runtime/licenses/`、各库 dist-info 内的许可、[补充版权声明](THIRD_PARTY_NOTICES.txt)及改动说明。核对 [Python](https://docs.python.org/3.14/license.html)、[Pillow](https://github.com/python-pillow/Pillow/blob/12.2.0/LICENSE)、[UnityPy](https://pypi.org/project/UnityPy/1.25.0/)、[纹理解码器](https://pypi.org/project/texture2ddecoder/1.0.6/#license-credits)。便携读图库省略来源授权未核实的外部类型数据库、音频导出、AVIF 原生模块及更新器，缺少内置类型信息时可能无法读取。
- [ ] 完整版原样保留 `dotnet/LICENSE.txt`、`dotnet/ThirdPartyNotices.txt` 和子组件通知。按路径、来源及摘要检查最终归档清单。工具链的 mscorlib.dll 应保留，游戏目录的同名副本不进包。用干净用户离线验证首次确认、拒绝、重开、命令行复用、缺件和只读回看，再验收编译、试跑与同版游戏发行编译。
