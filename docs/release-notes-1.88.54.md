# GTBox 1.88.54 更新说明（Round82；本地构建，未 push/未 Release）

## G7：RGSS `Game.ini` 字节级还原 + 真实 `sayoko` 安装/卸载验收
- 修复 `RgssFontFix`（`src/GTBox.Core/Engines/RgssFontFix.cs`）：
  - 之前安装/卸载读取整份 `Game.ini` 文本并用 `Encoding.UTF8` 写回；对无 BOM 或非纯 UTF-8 的 `Game.ini` 可能引入 BOM/改动其它字节，导致卸载后不能逐字节还原。
  - 改为字节级替换：只定位行首（跳过空白）的 `Scripts=` 行，仅替换该行值为 ASCII 新路径；保留 BOM、缩进、其它行、编码字节与 CRLF/LF 换行风格；缺失 `Scripts=` 时在 BOM 之后插入一行。
  - 状态/安装/卸载均使用字节级 `ReadScriptsValue`/`SetScriptsValue`；松散脚本与 `Game.rgss*` 加密包共用。
- 自测增强（`SelfTest.RgssFontFix.cs`）：松散无 BOM `Game.ini` 与加密包带 BOM `Game.ini` 均断言卸载后与原始字节逐字节相等（原脚本/加密包条目字节不变断言保留）。

## 实测
- Debug selftest **1762/1762 PASS**（`r224-rgss-ini-bytes\selftest-debug\logs\selftest-20261228-220142.log`）；RGSS 字体修复 6 条断言全部 PASS。
- 真实 VX Ace 样本 `sayoko`（`E:\Other\Game\F95Zon\玩一半\sayoko`，原文件直接安装/卸载，未创建备份；隔离 GTBOX_DATA_DIR）：
  - 安装前：`Game.ini` SHA-256 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`；`Data\Scripts.rvdata2` SHA-256 `4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`；4086 个文件；无 `Scripts.gtboxfont.rvdata2`。
  - `rgssfont --game <sayoko> --install`：exit0；`Scripts=Data\Scripts.gtboxfont.rvdata2`；`Scripts.gtboxfont.rvdata2` 存在；`Scripts.rvdata2` SHA-256 不变；状态 `脚本段数=183；当前：已安装 RGSS 字体修复`。
  - `rgssfont --game <sayoko> --uninstall`：exit0；`Game.ini Scripts 已还原为 Data\Scripts.rvdata2；已删除 Scripts.gtboxfont.rvdata2`。
  - 卸载后：`iniSame=True`（SHA-256 回到 `952EAADB…`）、`scriptsSame=True`、`outExists=False`、文件数 4086 不变；仅 `Game.ini` mtime 变化（内容字节一致）；未改真实 H/APPDATA；无残留进程。
- 从干净 HEAD a6b08ebe 重建 publish+setup 成功；H 安装 `1.88.54+a6b08ebeb68feb7c016460cb996531dd1e33d2fe`；H release selftest **1761/1761 PASS**（`r224-rgss-ini-bytes\h-selftest\logs\selftest-20261228-221327.log`）；安装版 H CLI 真实 sayoko 安装/卸载通过（183 段；卸载后 iniSame/scriptsSame/文件数 4086 还原）。
- 本地镜像/dist 同步 1.88.54；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：真实 `sayoko` 仅做安装/状态/卸载，**未启动游戏验证 Ruby `Font.default_name` 实际生效/字体像素**；加密包仅合成 v3 自测；与 `RgssCheats` 互斥；不打包字体；仅单机离线；未测魔女；未 push/Release/签名。证据：`docs/evidence/round224-rgss-ini-bytes-2026-12-28.md`。
