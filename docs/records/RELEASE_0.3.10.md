# 星枢 0.3.10 正式版

本次全栈正式版包含桌面端启动器 **`v0.3.10`**（更新序号 `2026123002`），配套线上最新游戏内运行时核心 **`1.0.0-game-ui-r9.06`**（PC 四渠道）与 **`1.0.0-android-preview9.10`**（安卓独立启动器 `v0.3.2` 支持局内免权限直连热更），官方独立功能模块扩展至 **42 项**，并同步更新网页版星枢工坊。

## 核心更新内容

- **第 42 项官方独立模块「自定义手牌」（`card-art-choice`）与「游戏外观」整合**：
  - 参照「立绘版本」架构打造单张手牌与事件牌独立卡面替换系统，支持「自定义图片 / 强制原版 / 跟随默认」三态控制，自动兼容 `ImageSfw` 变体与 `modimg` 卡包，同步生效于队友手牌监视与局内图鉴；
  - 桌面端 **工具与记录 → 游戏外观** 升级为「大厅背景 | 自定义手牌」双标签页，提供搜索、6 档分类筛选、游戏原版与自定义图 1:1 实时裁剪对比、单图替换、批量导入与按文件名自动匹配、素材画廊及模组详情快捷入口；
  - 运行时通过 `xingshu/custom_cards/xingshu_card_art.json` 与桌面端实现约 0.5 秒双向实时同步，零新增 IL 补丁、零 P/Invoke，PC 四渠道与安卓 `preview9.10` 全端通用。
- **战斗提示界面三套样式与进攻出牌建议（PR #31）**：
  - 合入 `feat(fight-hud): show fights in three styles and suggest attack cards`：将 `defense-hint`、`combat-card-points`、`combat-detail-hud`、`knockback-preview` 4 项战斗模块统一为「贴着原版 / 顶上记分牌 / 手边一条」三种界面样式并支持独立缩放与拖拽摆放；
  - 新增己方进攻出牌建议、建议手牌绿边描框、实测怪物不均匀骰率（`MonsterDice`）、战斗模块可达性隔离契约测试，以及头像栏/手牌窗清理游戏 ID。
- **全面修复游戏内「打开文件夹」失败问题（`DesktopFolderOpener`）**：
  - 排查并彻底移除 `SettlementScreenshot` 中在 Windows IL2CPP 下被桩化失效的 `System.Diagnostics.Process.Start`；
  - 修复 `CardArtChoiceRuntime` 与 `StaticPortraitGUI` 拼接两斜杠 `"file://" + path` 在含空格/中文目录（如 `Astral Party`）下静默失败的问题；
  - 将自动截图、自定义手牌、立绘替换、大厅背景全部 4 处游戏内「打开文件夹」入口统一收口至 `DesktopFolderOpener`（原生路径直调 `Application.OpenURL`）并补齐单元与源码契约测试。
- **对局统计线索列表避让（PR #30）**：
  - 合入 `feat(battle-stats): fade the board while the clues are unfolded`（`0d88938`）：在带线索的合作局展开线索列表并覆盖统计面板时自动淡出并穿透点击，收起即恢复；拖走面板、按住统计热键或打开功能中心/摆放时保持可见；补齐安卓端编译与兼容核验。
- **细节修复与兼容强化（PR #32 / PR #28）**：
  - 合入 `fix(runtime): close the tip of the eye button, update the Megath damage test`（`866ab88` / `647af99`），修复离开棋盘时怪物名牌开关按钮悬停提示条残留并同步梅加斯伤害公式单测；
  - 同步合入 PR #28 追加补丁 `7fa7c56`（`PortraitChoiceRuntime.Redraw` 改用反射调用 `UI.BattleInfoPanel::AdultMode(bool)`）。

## 正式发布产出文件

- 桌面端一键安装程序：`XingShu_Hub_0.3.10_x64-setup.exe`
- 桌面端绿色便携归档：`XingShu_Desktop_0.3.10.zip`
- 桌面端 RSA 签名更新清单：`xingshu-desktop-update.json`（支持已安装 `v0.3.9` 等旧版启动器在线一键更新与自动重启）
