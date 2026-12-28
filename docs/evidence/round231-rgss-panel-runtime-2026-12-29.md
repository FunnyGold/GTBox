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
- 从干净 HEAD f59e9f33 重建 publish+setup 成功；H 安装 `1.88.58+f59e9f33963a85f66499f0f1ef3aa701bbec3183`（GTBox/CLI 一致）；H release selftest **1765/1765 PASS**（`r231-rgss-panel-runtime\\h-selftest\\logs\\selftest-20261229-005702.log`，含新布局断言）。
- 安装版 H CLI 最终真机复验（脚本 `r231-rgss-panel-runtime\\final_panel.py`，隔离 `final-data`/`final-appdata`/`final-localappdata`，证据 `final\\00-title.png` … `14-closed2.png` 及各 2x/4x OCR）：
  - 安装：`cheat --apply --god` exit0；`Scripts.gtbox.rvdata2` 256,043B；原 `Scripts.rvdata2` 哈希不变。启动 PID 40944，窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`，客户区 **544×416**。
  - `01-panel-main`：F8 打开面板；2x OCR 读到全部 12 项 + 状态窗三行：`金钱 +10000`、`全员恢复`、`无敌：开`、`穿墙：关`、`不遇敌：关`、`移速：1x`、`物品 / 武器 / 防具`、`技能`、`开关`、`变量`、`传送（地图）`、`关闭`、`GTBox 1.3.0`（版本号 OCR 近似 1.3.9），以及状态行 `金钱：…`、`地图：…`；状态窗第 2/3 行现完整可见（修复前不可见）。状态数字 OCR 不稳（`地图：96 X 1 Y 9` 为 OCR 误读，未据此断言具体坐标）。
  - `02-gold`：Enter 后状态栏 4x `en-US` OCR 读为 `: 10000`（金币 0→10000），面板主项/光标未变。
  - `03-god-off`→`04-noclip-on`→`05-encounter-on`→`06-speed-2x`：OCR 读到 `无敌：关`、`穿墙：开`、`不遇敌：开`、`移速：2x`；`09-back-main` 汇总为 `无敌：关 穿墙：开 不遇敌：开 移速：2x`。
  - `07-switches-list`：从主面板下方 3 格进入开关列表，OCR 读到 `地图重置用 [OFF] 移动限制 [ON] 暴走音演出 [OFF] …` 等行；`08-switch-toggled`：Enter 后首行变为 `地图重置用 [ON]`，证明开关写入生效。
  - `09-back-main`：Esc 返回主面板；`10-closed`：Esc 回标题；`11-reopen`：F8 重开，状态保持 `无敌：关/穿墙：开/不遇敌：开/移速：2x`、金钱 10000。
  - `12-vars-list`：再开面板按 9 次 Down 进入变量列表，OCR 读到 `主角X = 1 主角Y 2 角色一X 3 角色一Y 4 …`；`13-var-incremented`：Enter 后 `主角X = 2`，证明变量加 1 生效。
  - `14-closed2`：Esc 两次回标题；`PostMessageW WM_CLOSE` → 游戏 **exit 0**。
  - 卸载：`cheat --remove` exit0，`Game.ini 已从备份还原`；卸载后 `iniSame=True scriptsSame=True gtboxOutExists=False files=4086 fileListSame=True savesSame=True`（41 个 `Save*.rvdata2` 哈希一致）；隔离 `final-data\\cheats` 无 `<gameId>` 子目录，隔离 APPDATA 0 文件；最新存档 mtime 仍 `2026-12-21 12:44:38`。
- 本地镜像/dist 同步 1.88.58；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。
