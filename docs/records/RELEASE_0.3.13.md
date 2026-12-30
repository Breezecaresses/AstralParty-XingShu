# 星枢 0.3.13 正式版

本次全栈正式版同步发布桌面端启动器 **`v0.3.13`**（更新序号 `2026123102`）、安卓端启动器 **`v0.4.2`**（`versionCode = 2026123102`），以及全新搭载 **SkinEngine 精细皮肤运行框架** 的游戏内运行时核心 **`1.0.0-game-ui-r9.09`**（PC 四渠道）与 **`1.0.0-android-preview9.13`**（安卓热更）。

## 核心更新内容

- **星枢精细皮肤运行框架（SkinEngine · PC `r9.09` / 安卓 `preview9.13` 全量上线）**：
  - 彻底脱离原版 AssetBundle 改包，统一从 `xingshu/skins/<pack>/` 热加载高清立绘、半圆弧贴纸头像、出生格、30fps 骨骼序列帧小人、手绘攻击连招与技能视频，PC 四渠道与安卓手机端（PE）单包通用、零冲突、随时热切还原。
  - **自定义战斗舞台与原生动态特效导演（`SkinVfxDirector`）**：支持复用并重构官方战斗舞台背景（如穗织樱花神社）、隐藏冲突原版图层、渲染双层飘落樱花/上升光点/脚下旋转灵阵与拔刀月牙斩击/受击爆散连携特效，退战自动无损还原。
  - **双端跨平台配音 / 音效 / 专属战斗 BGM 接管（`SkinAudioBackend`）**：优先在 `VoiceTap` 链路拦截角色配音与出招音效，支持自定义战斗 BGM 自动压低原版 Wwise 并在退战当帧立刻停播还原（PC 零 P/Invoke WPF 多路伴随后端；安卓独立后台 JNI 线程 `android.media.MediaPlayer` 池）。
  - **移动端零卡顿专项重构**：全贴图开启 `markNonReadable = true` 显存占用减半 + 后台磁盘预读 + 非战斗期错峰 GPU 上传预热 + `SkinVfxDirector` 对象池复用 + 移除 `FindObjectsOfType<BattleActor>()` 消除进出战斗卡顿。
- **双端启动器原生支持精细皮肤包（`skin_pack`）**：
  - **桌面端 Hub `v0.3.13`**：`workshop.rs` 新增精细皮肤包白名单安全校验、工坊一键安装、`skin-disabled/` 无损启停、旧版 `bundle_mod` 平滑自动还原升级与一键卸载。
  - **安卓端启动器 `v0.4.2`**：`InstallerEngine.java` 与模组页完整支持工坊与本地 `skin.json` 精细皮肤包导入、清单展示、冲突检查与卸载。
- **同步上架星枢工坊首款标杆作品**：《千恋\*万花 · 丛雨（穗织樱花神社舞台 · 《恋ひ恋ふ縁》战斗 BGM · 30fps 骨骼小人与动态樱花刀光典藏版 v4.2）》（PC 四渠道 + 安卓 PE 单包一键直装）。

## 正式发布产出文件

- 桌面端一键安装程序：`XingShu_Hub_0.3.13_x64-setup.exe`
- 桌面端绿色便携归档：`XingShu_Desktop_0.3.13.zip`
- 桌面端 RSA 签名更新清单：`xingshu-desktop-update.json`
