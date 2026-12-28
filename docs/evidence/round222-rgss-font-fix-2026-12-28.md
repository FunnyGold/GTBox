# G7 RGSS Font.default_name 字体修复（2026-12-28，Round80）

- 起点：H 安装 1.88.51+8bcdc5fa59ff8af3d5c9d2057489fb520af41568（commit 8bcdc5fa）；本轮产品推进到 1.88.52（本地，未 push/未 Release/未签名）。
- 目标：补 G7 明确列出的 RGSS `Font.default_name/字体替换`，在不修改原脚本/原压缩包的前提下，为散装 RGSS 脚本提供可安装/可卸载的字体 fallback 脚本。

## 1. 代码改动
- 新增 `src/GTBox.Core/Engines/RgssFontFix.cs`（XP/VX/VX Ace）：
  - `BuildRubyScript()`：`Font.default_name = (orig + ["Microsoft YaHei","Noto Sans SC","SimHei","SimSun","Segoe UI Emoji"]).uniq`；保留原默认字体；`rescue Exception`。
  - `Install`：拒绝 `Game.rgss*` 加密包与已装 `RgssCheats`；读取 `Game.ini` `Scripts=` 的散装脚本；`RgssScripts.InsertBeforeMain` 插入 `GTBoxFontFix`；校验段数+1；写 `Scripts.gtboxfont.<ext>`；写标记 `data\fonts\rgss\<gameId>\install.json`（PreviousScripts/OutPath/InstalledAt，不复制游戏文件）；改 `Game.ini` `Scripts=` 为新文件；失败回滚输出/标记。
  - `Uninstall`：按标记 PreviousScripts 还原 `Game.ini`（无标记/异常回落 `Data\Scripts.<ext>`）；删除输出与标记。
  - `Status`：只读 Scripts/段数/加密包/安装状态；`IsInstalled` 校验标记+输出+ini 指向。
- 新增 `src/GTBox.Core/CommandLine/RgssFontCommand.cs`：`rgssfont --game <dir> [--check|--install|--uninstall]`；`Cli.cs` 新 case + 帮助 45 命令。
- 新增 `src/GTBox.App/SelfTest.RgssFontFix.cs` 并注册：5 条断言（Ruby/安装 Main 前插入/原脚本不变/只读状态/卸载/加密包拒绝）。

## 2. 验证
- Debug build exit0；Debug selftest **1761/1761 PASS**（`r222-rgss-font-fix\selftest-debug\logs\selftest-20261228-204822.log`）：
  - `G7 RGSS字体修复：Ruby脚本保留默认字体并追加CJK/Emoji fallback — 467 字符`
  - `G7 RGSS字体修复：安装生成Scripts.gtboxfont并在Main前插入GTBoxFontFix；原脚本未改 — 已安装…`
  - `G7 RGSS字体修复：只读状态识别已安装/Scripts段数 — 当前：已安装…`
  - `G7 RGSS字体修复：卸载还原Game.ini/删除输出/标记并保留原脚本 — Game.ini Scripts 已还原为 Data\Scripts.rvdata2；已删除 Scripts.gtboxfont.rvdata2`
  - `G7 RGSS字体修复：加密脚本包明确拒绝且不改Game.ini/不生成输出 — 检测到加密脚本包 Game.rgss3a…`
- 真实 VX Ace 样本只读检查（`E:\Other\Game\F95Zon\玩一半\sayoko`，Debug CLI）：
  - `Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；exit0。
  - 前后 `Game.ini` SHA-256、`Data\Scripts.rvdata2` SHA-256、`Data\Scripts*` 列表完全一致（`iniSame=True scriptsSame=True dataListingSame=True`）；未安装/未改真实游戏。
- H 安装/selftest/安装版 CLI 只读检查：
  - 从干净 HEAD 06ff2ed2 重建 publish+setup 成功；H 安装 `1.88.52+06ff2ed2be73065ec7633a7231cd103544189820`（GTBox/CLI 一致）；H release selftest **1760/1760 PASS**（`r222-rgss-font-fix\h-selftest\logs\selftest-20261228-205923.log`，含 5 条 RGSS 字体修复断言）。
  - 安装版 H CLI `rgssfont --game E:\Other\Game\F95Zon\玩一半\sayoko`：`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；exit0；检查前后 `iniSame=True scriptsSame=True dataListingSame=True`（未改真实游戏）。

## 3. 最终门禁（已收尾）
- 干净 HEAD 06ff2ed2 重建 publish+setup 成功；H 安装 `1.88.52+06ff2ed2be73065ec7633a7231cd103544189820`；H release selftest **1760/1760 PASS**；Debug **1761/1761 PASS**；合成安装/卸载/加密包拒绝断言全部通过；真实 sayoko 只读检查哈希不变。
- 本地镜像/dist 同步 1.88.52；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仅散装 `Data/Scripts.*`；`Game.rgss*` 加密包拒绝（不拆包/不改包）；与 `RgssCheats` 互斥。
- Ruby `Font.default_name` 只设默认字体，不改游戏显式设置的窗口字体/位图字；插件/脚本可能覆盖；需重启游戏生效。
- 未在真实运行游戏中安装并验证字体像素/OCR；仅合成安装/卸载 + 真实样本只读解析。
- 不打包字体；依赖系统 Microsoft YaHei/Noto Sans SC/SimHei/SimSun/Segoe UI Emoji；仅单机离线；未测魔女；真实游戏未改；未 push/Release/签名。
