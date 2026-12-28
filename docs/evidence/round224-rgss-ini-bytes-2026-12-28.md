# G7 RGSS Game.ini 字节级还原 + 真实 sayoko 安装/卸载（2026-12-28，Round82）

- 起点：H 安装 1.88.53+b5f32d865183e493aacc9d38f7d5e3ec24babe75（commit b5f32d86）；本轮产品推进到 1.88.54（本地，未 push/未 Release/未签名）。
- 目标：修复 RGSS 字体修复对 `Game.ini` 的整文件 UTF-8 重写，使其只改 `Scripts=` 行并逐字节保留其它内容；在真实样本上做安装/卸载验收。

## 1. 代码改动
- `src/GTBox.Core/Engines/RgssFontFix.cs`
  - 新增 `AsciiEquals`/`HasUtf8Bom`/字节级 `ReadScriptsValue(byte[])`/`SetScriptsValue(byte[], string)`：只匹配行首空白后的 ASCII `Scripts=`；替换该行值为 ASCII 新路径；保留 BOM、缩进、其它行/编码字节、CRLF/LF；缺失时在 BOM 后插入。
  - `IsInstalled`/`Status`/`Install`/`InstallLoose`/`InstallArchive`/`Uninstall` 改用字节级读写；不再 `Encoding.UTF8.GetString/WriteText` 重写整个 `Game.ini`。
  - 松散脚本、加密包条目、标记、冲突检查行为不变。
- `src/GTBox.App/SelfTest.RgssFontFix.cs`：松散夹具 `Game.ini` 无 BOM、加密包夹具 `Game.ini` 带 BOM；卸载后断言 `File.ReadAllBytes(ini)` 与原始字节逐字节相等（原断言 Contains 改为 SequenceEqual）。

## 2. 验证
- Debug build exit0；Debug selftest **1762/1762 PASS**（`r224-rgss-ini-bytes\selftest-debug\logs\selftest-20261228-220142.log`）；6 条 RGSS 字体修复断言全部 PASS。
- 真实 `sayoko`（VX Ace；原文件直接安装/卸载；未创建备份；隔离 `GTBOX_DATA_DIR=r224-rgss-ini-bytes\sayoko-data`）：
  - 安装前 `iniSha=952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`、`scriptsSha=4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`、4086 files、outExists=False。
  - `--install` exit0：`已安装 RGSS 字体修复：GTBoxFontFix…`；`iniSha=BC527011A0E8827687921C4BB28E23E8A4F18E558755446F7F02E3266EE8870E`；`scriptsSha` 不变；`outExists=True`；`Game.ini` → `Scripts=Data\Scripts.gtboxfont.rvdata2`；`rgssfont` 状态：`Scripts=Data\Scripts.gtboxfont.rvdata2；脚本段数=183；加密包=False；当前：已安装 RGSS 字体修复`。
  - `--uninstall` exit0：`Game.ini Scripts 已还原为 Data\Scripts.rvdata2；已删除 Scripts.gtboxfont.rvdata2`。
  - 卸载后：`iniSame=True`、`scriptsSame=True`、`outExists=False`、文件数 4086/4086；`Compare-Object` 仅显示 `\Game.ini|237|...mtime` 的 mtime 行不同（内容 SHA 相同）；无新文件/备份。
- 从干净 HEAD a6b08ebe 重建 publish+setup 成功；H 安装 `1.88.54+a6b08ebeb68feb7c016460cb996531dd1e33d2fe`（GTBox/CLI 一致）；H release selftest **1761/1761 PASS**（`r224-rgss-ini-bytes\h-selftest\logs\selftest-20261228-221327.log`）。
- 安装版 H CLI 真实 `sayoko` 安装→状态（`Scripts=Data\Scripts.gtboxfont.rvdata2；脚本段数=183；当前：已安装`）→卸载通过；卸载后 `iniSame=True`、`scriptsSame=True`、`filesNow=4086`（与原始 4086 一致）、`outExists=False`；`Game.ini` SHA-256 回到 `952EAADB…`、`Scripts.rvdata2` 仍 `4DD08CC0…`；Data 仅 `Scripts.rvdata2`；无残留。

## 3. 最终门禁（待补记）
- H 1.88.54 安装 / release selftest / 安装版 CLI 真实 sayoko 安装卸载 / 镜像同步 待收尾。

## 4. 边界与后续
- 真实 `sayoko` 未启动游戏，未验证 Ruby `Font.default_name` 在 RGSS 运行时实际生效/中文生僻字渲染；仅验证安装/状态/卸载与字节级还原。
- 加密包仅合成 v3 包自测；与 `RgssCheats` 互斥；不打包字体；依赖系统字体；仅单机离线；未测魔女；真实 sayoko 已恢复原状（Game.ini 内容字节一致、原 Scripts 不变、无新增文件）；未 push/Release/签名。
