# 热更新资源兼容检查

资源编号只作为审计记录。电脑端的当前托管容器可以从官方 Addressables 清单中
`AstralParty.Runtime.dll` 的依赖定位，无需硬编码每次热更新的编号、容器 ID。

在已安装官方更新的开发环境运行：

```powershell
python tools/pc_resource_audit.py --out XingShu-Dev/build/resource-audit --hooks-dll <已构建的XingShu.Runtime.dll>
```

工具只读取游戏文件，在输出目录保存当前官方清单、原版容器、程序集副本与检查报告，
并生成 `platform_profiles.json` 候选。可用 `--platform STEAM_CN --platform TAPTAP`
限定渠道。流程检查渠道原生程序指纹、清单依赖、缓存唯一性、程序集格式、插件所引用的
游戏接口、反射字段与设置回调；读取期间游戏文件变化也会中止。

确认报告后更新规范配置并重新构建插件，再使用 `prepare_runtime_truth_fix.py`
从**该次官方程序集**制作补丁。制作后执行 `verify_thinking_time.ps1`，核对原有方法
保留情况；安装前正常退出游戏，通过 `install_checked_runtime.ps1` 校验目标、候选和
备份，安装后再次核对 SHA256。配置更新后必须重编译插件和 Hub。

这项工具用于自动准备新的兼容候选，尚未集成到玩家安装器中。现有玩家发布包仍只
安装包内已验证的候选，不会向未来的新资源强行写入旧游戏程序集。官方更新替换了
插件加载入口时，需要重新安装兼容版本。原生程序或接口发生变化时仍需重新适配。

2026-11-13 已用同一发现流程通过四个电脑渠道的资源 152 接口检查；启动和功能验证
分别记录，接口通过不代表实机验证完成。安卓须使用本端原始资源单独核对。

## Windows 资源 MOD

选择要安装 MOD 的游戏实例后，星枢根据该实例的设置和当前生效的 Addressables 清单查找资源。TapTap 有多个安装目录时，优先保留已验证的手动选择。若启动器无法确定版本，请在游戏管理中选中实际包含 `吉星派对.exe` 和 `吉星派对_Data` 的目录。

- 工坊的发布版本和本机资源兼容性分别检查。游戏热更新后，若出现需要重新适配的提示，先退出游戏，按提示还原或重新检查，再安装与当前清单匹配的版本。避免用其他渠道的原件覆盖当前目录。
- 对于必需资源，清单缺项、同名目标有歧义或原件校验失败时会停止安装。拖入包明确声明可选的部分资源允许用户确认跳过，工坊不会自动同意。
- 版本更新会保留停用状态。资源数量减少时，星枢只清理能由上一份安装记录确认的多余 MOD 缓存，保留原版备份。安装中断后请保留安装目录中的 `.xingshu-mods`，以便启动器检查事务和还原文件。

### 维护 Steam 国服与 TapTap 的迁移表

[迁移表](../../AstralParty-Hub/src-tauri/src/mod_resources/compat_data.json)记录两端的容器标识、资源键、分组、依赖和原件摘要。当前登记 7 对模型、7 对技能和 12 对语音。安装时只需目标渠道的游戏，星枢会复核实际原件及 MOD 内容。资源键相同或文件名相似都不足以认定可迁移。

维护者复核登记表时需要两个渠道的未修改原件、各自生效的清单，以及安装了 UnityPy 的 Python 环境。从仓库根目录运行以下命令，四个变量分别指向两个渠道的 `*_Data` 目录和对应的清单 JSON 文件。

```powershell
python tools/audit_mod_transfer.py --source-data "$steamData" --target-data "$tapData" --source-catalog "$steamCatalog" --target-catalog "$tapCatalog"
```

[核验工具](../../tools/audit_mod_transfer.py)默认只读，发现差异时返回失败。评估新映射时，可用 `--candidates` 指定由 `source`、`target`、`key` 三个字段组成的 JSON 对象数组，用 `--output` 将候选表写入单独文件。候选按 Steam 国服到 TapTap 的顺序填写。提交前检查两个方向的迁移、启停、更新和还原，核对还原后的文件摘要。游戏内显示效果需单独验证。

在 `tools` 目录下运行 `python -m unittest test_mod_transfer test_resource_targets` 可检查登记表和路径约束。若设置环境变量 `XINGSHU_TEST_CATALOG` 指向本机对应渠道的清单，测试还会读取真实清单。
