# GTBox 1.88.52 更新说明（Round80；本地构建，未 push/未 Release）

## G7：RGSS `Font.default_name` 字体修复（散装脚本）
- 新增 `RgssFontFix`（`src/GTBox.Core/Engines/RgssFontFix.cs`）：
  - 支持 XP/VX/VX Ace（`xp/vx/vxace`）；读取 `Game.ini` 的 `Scripts=` 指向的散装 `Data/Scripts.*`。
  - 在 `Main` 前插入 `GTBoxFontFix` Ruby 脚本：保留原 `Font.default_name` 在前，追加 `Microsoft YaHei/Noto Sans SC/SimHei/SimSun/Segoe UI Emoji`（`uniq`）；`rescue Exception` 保持原行为。
  - 生成 `Data/Scripts.gtboxfont.rxdata|rvdata|rvdata2`，把 `Game.ini` 的 `Scripts=` 指向它；原 `Scripts.*` 字节不变。
  - 安装前校验段数+1与脚本名；标记写在 `data\fonts\rgss\<gameId>\install.json`（仅保存原 Scripts 指向/输出路径，不复制游戏文件）；失败回滚新增输出/标记。
  - 遇到 `Game.rgss*` 加密包 → 明确拒绝且不改任何文件；遇到已安装 `RgssCheats` → 拒绝并提示先卸载（二者都改 `Scripts` 指向）。
  - `Status` 只读返回 Scripts 指向/段数/加密包/安装状态；`Uninstall` 还原 `Scripts=` 指向、删除 `Scripts.gtboxfont.*` 和标记。
- 新增 CLI `rgssfont --game <dir> [--check|--install|--uninstall]`（`Cli.cs` 帮助 45 个子命令）。
- 新增 `SelfTest.RgssFontFix.cs` 5 条断言（Ruby 内容/安装与 Main 前插入/原脚本不变/只读状态/卸载还原/加密包拒绝）。

## 实测
- Debug selftest **1761/1761 PASS**（`r222-rgss-font-fix\selftest-debug\logs\selftest-20261228-204822.log`）；5 条 RGSS 字体修复断言全部 PASS（安装脚本 `Scripts.gtboxfont.rvdata2`、3 段 `Intro/GTBoxFontFix/Main`、卸载还原 `Data\Scripts.rvdata2`、`Game.rgss3a` 拒绝）。
- 真实 VX Ace 样本只读检查（`E:\Other\Game\F95Zon\玩一半\sayoko`，不安装/不改文件）：
  - `游戏：sayoko（RPG Maker VX Ace）`；`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False`；`当前：未安装 RGSS 字体修复`。
  - 检查前后 `Game.ini` SHA-256、`Data\Scripts.rvdata2` SHA-256 与 `Data\Scripts*` 列表完全一致（`iniSame=True scriptsSame=True dataListingSame=True`）。
- 从干净 HEAD 06ff2ed2 重建 publish+setup 成功；H 安装 `1.88.52+06ff2ed2be73065ec7633a7231cd103544189820`；H release selftest **1760/1760 PASS**（`r222-rgss-font-fix\h-selftest\logs\selftest-20261228-205923.log`，含 5 条 RGSS 字体修复断言）。
- 安装版 H CLI 只读检查真实 `sayoko`：`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；检查前后 `Game.ini`/`Scripts.rvdata2` SHA-256 与 `Data\Scripts*` 列表一致（未改真实游戏）。
- 本地镜像/dist 同步 1.88.52；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：仅散装脚本；`Game.rgss*` 加密包不支持（不拆包/不改包）；与 `RgssCheats` 互斥（需先卸载）；Ruby `Font.default_name` 仅影响之后新建窗口/默认字体，游戏显式覆盖字体的窗口/位图字不受控；未在真实运行游戏中安装并验证字体像素/OCR（仅合成安装/卸载 + 真实样本只读解析）；不打包字体（依赖系统 Microsoft YaHei/Noto/SimHei/SimSun/Segoe UI Emoji）；仅单机离线；未测魔女；真实游戏未改（只读检查哈希一致）；未 push/Release/签名。证据：`docs/evidence/round222-rgss-font-fix-2026-12-28.md`。
