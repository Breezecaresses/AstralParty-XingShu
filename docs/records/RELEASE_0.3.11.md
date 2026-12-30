# 星枢 0.3.11 正式版

本次全栈正式版包含桌面端启动器 **`v0.3.11`**（更新序号 `2026123003`），配套线上最新游戏内运行时核心 **`1.0.0-game-ui-r9.07`**（PC 四渠道）与 **`1.0.0-android-preview9.11`**（安卓端同步发布重做大版本 **`v0.4.0`**，并支持局内免权限直连热更），并同步更新网页版星枢工坊。

## 核心更新内容

- **队友选牌 / 逛店 / 筹码窄条重构（PR #33，`354617f`）**：重构 `shop-tracker`、`chip-tracker`、`skill-choice-showcase` 为贴手牌旁/右侧可拖动半透明窄条，自动避让表情、聊天、统计与线索，PC 右键 / 手机「×」关闭。
- **网桥未知渠道安全采纳（PR #34，`08b5446`）**：共享 `吉星派对.exe` 的 TapTap / B 站 / WeGame 客户端发送 `"UNKNOWN"` 或空渠道时采纳 Hub 权威校验出的渠道，跨渠道伪造继续严格拦截。
- **桌面端悬浮球更新红点与版本防倒退（PR #35，`55255ae`）**：新增 `DesktopCoreRelease` 与 `DesktopCoreUpdateCheck` 定时检查 `core-manifest.json` 点亮悬浮球更新提示并引导在启动器更新；同步模块化分支 `RuntimeVersion` 常量与 `test_core_update.py` 契约单测。
- **行动辅助落点小地图重构与防闪烁（PR #36，`c45b567`）**：新增 `LandingPreviewView / Layout / Place` 彻底消除 0.12s 闪烁，重构为带分支箭头/标签的缩略落点小地图并适配玲玲技能选步与触屏交互。
- **安卓端 v0.4.0 桌面移植大改版（同步于 `AstralParty-XingShu-Android`）**：4 主标签 + 常驻暗色启动坞、43 矢量图标与模组棋盘、模组方案、离线图鉴、手机自定义手牌、WebView 双账号免登同步、网页授权前台秒醒、极速无 `app_process` 开关与社区 PR #1 精华整合。

## 正式发布产出文件

- 桌面端一键安装程序：`XingShu_Hub_0.3.11_x64-setup.exe`
- 桌面端绿色便携归档：`XingShu_Desktop_0.3.11.zip`
- 桌面端 RSA 签名更新清单：`xingshu-desktop-update.json`
