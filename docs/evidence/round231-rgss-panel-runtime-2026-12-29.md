# Round88 证据：RGSS F8 面板真实交互 + 544×416 布局修复（1.88.58）

日期：2026-12-29（Asia/Shanghai）
版本：1.88.58（本地构建，未 push/未 Release/未签名）
审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r231-rgss-panel-runtime`

## 1. 场景定位（静态）
- `sayoko` 使用 `タイトルカスタマイズ`（CAO StartMap）：`SceneManager.run` 直接 `@scene = Scene_Map.new` 并 `setup_startmap`，不走 `Scene_Title`；因此启动后已处于 `Scene_Map`。
- `RgssCheats` 的 VX Ace 模板在 `Scene_Map#update` 中 `if Input.trigger?(:F8) && !$game_message.busy?` → `SceneManager.call(Scene_GTBox)`，所以在标题起始地图按 F8 即可打开面板。
- 用审计目录 `scriptdump`（引用仓库 `GTBox.Core` 的 `RgssScripts.ReadAll`）把 `Data\Scripts.rvdata2` 的 182 段导出到 `r231-rgss-panel-runtime\scripts`，确认 `Window_Base` 的 `standard_padding=12`、`line_height=24`（`30856323_Window_Base.rb`）。
- 面板旧布局（1.88.57）：`Window_GTBoxCommand` 高 `12*28+32=368`，`@status = Window_Base.new(0, @cmd.height, 320, 80)` → 总高 448 > 客户区 416；状态窗内容高 `80-24=56`，三行 `draw_text` 到 y=48..72，第 3 行被内容位图裁掉，第 2 行在屏幕底被部分裁掉。

## 2. 代码改动（1.88.58）
- `src/GTBox.Core/Engines/RgssCheats.cs`（VX Ace Ruby 模板）：
  - `super(0, 0, 300, 12 * 24 + 32)`（原 `12 * 28 + 32`）
  - `item_height` → `24`（原 28）
  - `@status = Window_Base.new(0, @cmd.height, 320, 96)`（原 80）
- `src/GTBox.App/SelfTest.RgssCheat.cs`：新增布局断言 `super(0, 0, 300, 12 * 24 + 32)`、`Window_Base.new(0, @cmd.height, 320, 96)`、`@status.contents.draw_text(0, 48, 300, 24, "GTBox " + GTBoxCheats::VERSION)`。
- Debug selftest：**1766/1766 PASS**（`r231-rgss-panel-runtime\selftest-debug\logs\selftest-20261229-004722.log`）。

## 3. 1.88.57 预修复实测（H CLI，`GTBOX_DATA_DIR=sayoko-data`）
- 安装：`cheat --game <sayoko> --apply --god` exit0；`Data\Scripts.gtbox.rvdata2` 255,896B；`Game.ini` → `Scripts=Data\Scripts.gtbox.rvdata2`。
- 启动：Python `Popen` 窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（客户区 **544×416**，窗口类 `RGSS Player`）。
- F8：打开面板；`interactive/01-panel-main.png` + 2x/裁剪 OCR：
  - 全/面板 OCR 读到：`金钱 +1...`、`全员恢复`、`无敌：开`、`穿墙：关`、`不遇敌：关`、`移速：1x`、`物品 / 武器 / 防具`、`技能`、`开关`、`变量`、`传送（地图）`、`关闭`、`金钱：9...`。
- Enter（金钱 +10000）：状态栏 4x 裁剪 `en-US` OCR 读到 `: 10000`（`interactive/02-panel-gold.crop0_368_320_416.x4.png`）；`03-panel-god-off` 读到状态切换；`04-panel-noclip-on` 读到 `无敌：关`、`墙：开`（光标高亮遮挡“穿”字导致 OCR 漏字，`06-back-main` 读到 `无敌：关 穿墙：开`）。
- 开关列表：从主面板移到 index 8（开关）并 Enter，`05-switches-list` OCR 读到 `2 3 4 5 6 7 8 9 ... 地图重置用 [OFF] 移动限制 [ON] 暴走音... [OFF] 历史禁止 [OFF] 通用开关 [OFF] 箭头关闭 [OFF] 回想中 [OFF] 回想结束 [OFF] 第一天结束 [OFF] 开场1 [OFF] 萨耶子台词 [OFF] 图表切换 [OFF] 提示等暂时消失 [ON] 14 屋顶事件控制 [OFF] 金钱：1...` 等。
- Esc 返回主面板 `06-back-main`，再 Esc 回标题 `07-after-close`，F8 重开 `08-panel-reopen`。
- `PostMessageW(hwnd, WM_CLOSE)` → 游戏 exit 0。
- 状态窗裁剪问题：`01-panel-main` 状态栏仅见 `金钱：...`；第 2 行 `地图：...` 和第 3 行 `GTBox 1.3.0` 不可见/部分可见，印证布局溢出。
- 卸载（`cheat --remove`，`GTBOX_DATA_DIR=sayoko-data`）：exit0，`Game.ini 已从备份还原`；恢复后 `files=4086`、`Game.ini` SHA-256 `952EAADB…`、`Scripts.rvdata2` `4DD08CC0…`、`Scripts.gtbox.rvdata2` 不存在、无进程。
- 存档：`System\Save*.rvdata2` 最新 mtime 仍为 `2026/12/21 12:44:38`（全程未保存）；隔离 APPDATA 0 文件。

## 4. 1.88.58 修复后真机复验与门禁
- 待补记（H 安装/selftest/安装版 CLI 真机 F8 面板/OCR 状态三行/交互/卸载还原/镜像同步）。
