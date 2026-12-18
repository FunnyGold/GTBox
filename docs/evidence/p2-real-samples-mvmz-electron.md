# P2-B 真实样本回归：MV 翻译关→开 + Electron 真实样本启动/退出（1.85.34 工作副本，2026-12-19 02:08–02:26）

- 任务：`task-16`。未改生产代码、未构建 App、未提交/推送/发布。
- 使用现有 Debug 产物：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（含 P0/P1 改动，主代理已构建）。
- 真实样本只操作**仓库外隔离复制件**；`GTBOX_DATA_DIR` 指向隔离目录；`H:\Game\Other\GTBox\data` 仅只读复制 `library/settings/glossary/tags/translation-cache` 作为模板，未写入。
- 证据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-real-samples\`（下称 `$root`）。本报告引用的截图/日志/解析 JSON 均在其中；`eval\` 为本次编写的驱动脚本与 UIA 辅助脚本（均在 `$root`，未加入仓库）。
- 结束时已关闭本次启动的全部 GTBox / Electron 游戏进程；核对无残留 `GTBox`、`Game`、`Sunmeadow Ranch` 进程。

## 0. 结论速览

| 项 | 真实样本结论 | 证据强度 |
| --- | --- | --- |
| MV 注入与 canvas 译文显示 | **实测通过**（A Nursery Tale Story，真实 MV + MPP_MessageEX 插件） | 截图 + 宿主 `.log` + 页面 console 回传 |
| MV 翻译关→开后钩子恢复（连续 3 轮） | **实测通过**：关后 `enabled=false` 且引擎 4 项补丁全 false；开后全 true，循环 3 轮不累积 | 页面 console 回传（`*.live` 解析 JSON） |
| MV 关后再开，**新消息**恢复译文且不叠加 | **实测通过**：3 轮关→开后新消息文本精确为译文一次，`messageHits` 3→仅+1，截图显示译文 | 截图 `mv-rounds.png` + 日志 |
| MV 关闭状态下新消息为原文 | **实测通过**：`mv-off.png` 显示原文、`messageHits` 不增 | 截图 + 日志 |
| MV 关闭瞬间把**当前已画完的消息**改回原文 | **未实现/未通过**：当前消息仍保留译文像素；本样本的 `Window_Message` 无 `refresh`，注入的 `refreshScene` 只能对不存在的方法空转。效果对新消息生效 | 截图 `mv-current-off.png`；已知残余边界，见 §2.4 |
| MV 页面重载后重新注入 | **实测通过**：重载后宿主日志再次“导航完成 success=True”→“注入完成：回执 installed=true，翻译=开，引擎补丁=已挂载”；结尾截图再次是译文 | `mv-reload.png(.log)` |
| MV 通过宿主窗口 CheckBox 走 `OnTranslateToggle` | **未验证（受阻）**：该工具栏默认折叠；覆盖层为自绘 Border，UIA 树只有标题栏/WebView2，无 CheckBox/Button 可调；本轮切换证据是直接调用页面 `window.__gtboxSetEnabled`（宿主 `SetTranslationEnabledAsync` 调用的同一函数） | `eval\uia-dump-host.txt` |
| MV 重新注入（覆盖层「重新注入」）/ 注入超时 | **未验证**（未安全制造超时；未驱动到覆盖层自绘按钮） | — |
| MZ 真实样本 | **未验证**（时间用于 MV 与 Electron；无 MZ 小型样本实测） | — |
| Electron 真实样本可启动（隔离副本） | **实测**：从主界面点「注入运行」后 `Sunmeadow Ranch` 启动 4 个进程（PID 2712/19872/20824/21132），结束这些自有进程后无残留，GTBox 外壳仍在 | 进程观测；`eval\uia-invoke-button.ps1`、`uia-dump-*.txt` |
| Electron 游戏退出自动关闭覆盖层（M-2） | **未验证**：运行时与退出后 UIA 顶层窗口都只列出外壳 `GTBox — 游戏翻译工作台`，未观察到 `GTBox 覆盖层` 出现/消失；无法证明覆盖层曾出现并被关闭。**不宣称通过** | `eval\uia-dump-electron-running.txt`、`uia-dump-electron-after-exit.txt` |
| Electron 焦点归还 / 修改器连点串行 / 关闭宿主不杀既存游戏 | **未验证**（无可用覆盖层 UIA、无真实译文工程/修改器菜单出入口，时间不足）；P1 报告仅有 Core 合成 29/29 与静态改动 | — |

> 真实样本未发现新的回归；P0-3 对 canvas **新消息**的关→开恢复在真实 MV 上成立；但“关掉立刻把当前对话变回原文”仍未实现（与 P0-3 报告 §5 预先写明的边界一致），应作为已知限制而不是通过项。

## 1. 隔离与样本

- MV：`E:\Other\Game\RPG\[RPG.AI汉化] 一个童谣故事 A Nursery Tale Story\A Nursery Tale Story` → `$root\game-mv\A Nursery Tale Story`（865.8 MB，robocopy，未动原目录）。`Map004.json` 事件 EV001（trigger=3）首条 401 文本为 `请输入主角的名字。`。
- Electron：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64` → `$root\game-electron\Sunmeadow Ranch-win32-x64`（491.4 MB）。
- `$root\data-mv\library.json`、`$root\data-electron\library.json`：各只保留 1 个条目，`ExePath/RootDir` 改写为隔离副本；`settings/glossary/tags/translation-cache` 从 `H:\Game\Other\GTBox\data` 只读复制。
- `$root\data-mv\projects\19feb2b1e4b6c6c7a6288042d6a5777e.project.json`：**本次在隔离目录手工构造的 2 条回归词条**（非翻译供应商产物）：
  - `请输入主角的名字。` → `【GTBox 回归译文】请输入主人公的姓名。`
  - `\N[1]这样可以吗？` → `\N[1]这样确定可以吗？（GTBox 回归译文）`
- 样本本身是汉化版（原文即中文）；译文特意加了「GTBox 回归译文」标记，仅用于区分原文/译文与证明替换真的发生，不代表翻译质量。真实样本运行时用玩家默认名 `贵幸` 代入 `\N[1]`。

## 2. MV 真实样本实测（A Nursery Tale Story，NW.js 的 www 由 GTBox 静态服务 + WebView2 承载）

运行方式：`GTBox.exe --hosttest=19feb2b1e4b6c6c7a6288042d6a5777e`，`GTBOX_DATA_DIR=$root\data-mv`，`GTBOX_HOSTTEST_SHOT=…`，`GTBOX_HOSTTEST_EVAL=$root\eval\mv-*.js`，`GTBOX_HOSTTEST_POST_EVAL_MS=8000~15000`。

关键限制：WebView2 的 `ExecuteScriptAsync` 不等 Promise（宿主源码注释也写明；首轮 async eval 返回 `{}`），而 UIA/自绘层无法点开关，所以最终方案是 eval 里 `setTimeout` 异步序列，用 `console.log('P2_MV …')` 回传——宿主已订阅 `Runtime.consoleAPICalled` 并写入 `<shot>.live`；再用 `eval\parse-p2mvlive.mjs` 从 `.live` 提取为 `*.evidence.json`。所有 console 证据可通过 `*.live` 原文复核。消息显示用 harness 调用 `$gameMessage.clear(); $gameMessage.add(...); wm.startMessage(); wm.updateMessage()` 驱动（替代真实事件等待/手点；未修改游戏脚本）；初始自动事件消息由宿主 AutoTest 真实点击「新游戏」进入 `Scene_Map` 后出现。

### 2.1 基线与自动进入地图
- `mv-baseline.png`（sha256 前缀 `8158A0C7BF849380`）：真实 canvas 消息框显示「【GTBox 回归译文】请输入主人公的姓名。」。
- `mv-baseline.png.log`：`fetch 词典：2 条`；`注入完成：回执 installed=true，翻译=开，引擎补丁=已挂载`；`作弊面板已注入（回执 cheatInstalled=true…）`；`交互回归：Scene_Title → Scene_Map`；统计 `installed=true, enabled=true, scriptVersion=p0-3, enginePatched/windowBasePatched/bitmapPatched/messageWrapped=true, messageHits=1, engineHits=1, cheatInstalled=true`。

### 2.2 连续 3 轮关→开（`mv-rounds.png` / `.log` / `.live` / `.evidence.json`）
`mv-rounds.png.evidence.json` 要点（时间戳为页面时间）：
- `t0-before-any-toggle`：`Scene_Map`，`enabled=true`，`patched=true/true/true/true`，`msgHits=1, engHits=1`。
- `t1-mid-on`：`tsIndex=4`，`tsText="贵幸这样确定可以吗？（GTBox 回归译文）"`（pump 显示中途读取到整段译文），`msgHits=2, engHits=2`。
- round1/2/3 `*-after-off`：`ret=false`；`enabled=false`，`enginePatched=false, windowBasePatched=false, bitmapPatched=false, messageWrapped=false`；`msgHits=2, engHits=2`（不增加）。
- round1/2/3 `*-after-on`：`ret=true`；`enabled=true`，四项补丁全部恢复 `true`；计数不变。
- `t2-mid-on-after-3-rounds`：新消息 `tsText="贵幸这样确定可以吗？（GTBox 回归译文）"`（仅一层，无叠加），`msgHits=3, engHits=3`（3 轮开关本身不触发消息命中，只有新消息 +1）。
- `mv-rounds.png`（sha256 `DE401B8AC39B1E98`）：新消息框显示且仅显示「贵幸这样确定可以吗？（GTBox 回归译文）」。宿主 `.log` 最终统计 `installed=true, enabled=true, windowBasePatched=bitmapPatched=messageWrapped=true`。

### 2.3 关闭状态下新消息为原文（`mv-off.png` / `.evidence.json`）
- `t1-mid-on`：译文（同上）。
- `final-off-call ret=false` → `t2-after-off`：`enabled=false`，四项补丁全 `false`，`msgHits=2`。
- `t3-mid-off`：`tsIndex=4`，`tsText="贵幸这样可以吗？"`（**原文**，无回归译文后缀），`msgHits=2, engHits=2`（未命中）。
- `mv-off.png`（sha256 `8705438AB40AD9CE`）：消息框显示「贵幸这样可以吗？」。

### 2.4 当前已画完消息在“关”时的边界（`mv-current-off.png` / `mv-current-onoff.png`）
- 先 `showMsg(..., 't1-mid-on')` 显示译文并 pump 完成；`t2-current-message-drawn-on` 时 `_textState` 已为 null（完成）。
- 调 `window.__gtboxSetEnabled(false)`，等 1.2s：`t3-current-message-after-off` → `enabled=false`，四项补丁全 false；但 `mv-current-off.png`（sha256 `6D0294DACBECFA9C`）**仍显示译文**「贵幸这样确定可以吗？（GTBox 回归译文）」。
- 再开：`mv-current-onoff.png`（sha256 与 `mv-rounds.png` 相同 `DE401B8AC39B1E98`）也是同样译文。
- 原因：本样本 `rpg_windows.js`/`MPP_MessageEX.js` 中没有 `Window_Message.prototype.refresh`（`Window_Base` 也没有）；注入的 `refreshScene()` 调 `w.refresh/refreshContents` 时为空操作。`Bitmap.drawText` 等原语已还原、新消息按原文绘制（§2.3 已证），但已渲染在 `contents` 位图里的旧消息不会因关闭而重绘。
- 结论：**“关→开恢复译文”对后续新消息成立；“关掉立即改回当前消息原文”未实现，保持为已知限制**（与 `p0-3-runtime-injection-fixes.md` §5 的残余声明一致）。

### 2.5 页面重载（`mv-reload.png` / `.log` / `.evidence.json`）
- eval 完成 1 轮 off/on 后 `setTimeout(location.reload, 2500)`。
- `mv-reload.png.log` 关键顺序：
  1. `加载 http://127.0.0.1:37152/` → `导航完成 success=True` → `注入完成：回执 installed=true，翻译=开，引擎补丁=已挂载`（首次）
  2. `评测结果："scheduled-reload"`
  3. `导航完成 success=True` → `注入完成：回执 installed=true，翻译=开，引擎补丁=已挂载`（**重载后再次注入**）
- `mv-reload.png`（sha256 `8158A0C7BF849380`，与基线同一帧）：重载后真实对话再次以译文显示「【GTBox 回归译文】请输入主人公的姓名。」。
- 说明：重载后未再发点击，页面自行回到与基线相同的自动事件消息（截图与基线字节一致）；仅据此确认“导航成功 + 自动重新注入 + 画面译文”。

### 2.6 未验证/受阻项（MV）
- **宿主 CheckBox 路径未验证**：`RuntimeHostWindow.xaml` 右栏 `RightPanel` 默认 `Collapsed`，CheckBox `TranslateToggle` 不在可访问树；覆盖层 `GTBox 覆盖层` 的自定义按钮是自绘 Border 无 UIA。`eval\uia-dump-host.txt` 仅 19 个后代（标题栏 3 按钮、WebView2 子窗），无 CheckBox/Button。`eval\uia-translate-toggle.ps1` 三次探测均为 `NO_CHECKBOX`；`mv-host-ui.png` 的 watch 日志全程 `enabled=true`（未发生切换）。因此“宿主 `OnTranslateToggle` → `SetTranslationEnabledAsync` → `__gtboxStats` 校验/回滚/错误提示”在真实样本上**未走到**，仅由代码静态与 P0-3 的 C# 测试覆盖。已实测的是其下层的 `window.__gtboxSetEnabled` 与 `__gtboxStats`（同一 MV 页面）。
- **覆盖层「重新注入」/`ReinjectAsync`**：未驱动（同上，自绘按钮 UIA 不可达；时间不足）。页面重载后的自动重新注入已实测（§2.5）。
- **注入超时/脚本异常/`already`/部分状态**：真实运行中未制造故障，未验证。相关 C# 分类/解析仅由 P0-3 自测覆盖。
- **MZ**：未测。

## 3. Electron 真实样本（Sunmeadow Ranch）实测与阻塞

运行方式：`GTBox.exe`（无参数，`GTBOX_DATA_DIR=$root\data-electron`）→ 主界面 `GTBox — 游戏翻译工作台`；`eval\uia-invoke-button.ps1` 通过 UIA Invoke 点击库卡片按钮「注入运行」（`eval\uia-dump-shell.txt` 显示 1 个游戏 `Sunmeadow Ranch-win32-x64`、卡片按钮 `注入运行`）。该隔离工程无译文（`projects/` 为空，真实数据中亦无该项目），按代码走 `ElectronHostController` 只附加、翻译开关不可用路径。

观测：
- 点击后约数秒出现 4 个 `Sunmeadow Ranch` 进程：
  - `pid=2712`（主进程，`MainWindowTitle=[Sunmeadow Ranch]`，StartTime 02:24:12）
  - `pid=19872 / 20824 / 21132`（子进程，StartTime 02:24:13）
  - 同时 GTBox 外壳 `pid=21416` 仍在，标题 `GTBox — 游戏翻译工作台`。游戏来自隔离副本（仅 `data-electron\library.json` 指向它）。
- 等待约 14s 后 `eval\uia-dump.ps1` 导出顶层窗口：**只有** `WINDOW name=[GTBox — 游戏翻译工作台]`，未列出 `GTBox 覆盖层`（`eval\uia-dump-electron-running.txt`）。因此无法确认覆盖层在运行期是否已创建/可见，更无法据此判断游戏退出后是否“自动关闭”。
- 结束自有游戏进程（Stop-Process `2712,19872,20824,21132`）后等待 5s：无任何 `Sunmeadow Ranch` 残留；GTBox 外壳 `21416` 仍在；顶层窗口仍只有 `GTBox — 游戏翻译工作台`（`eval\uia-dump-electron-after-exit.txt`）。**“退出后覆盖层消失”不能当作验证——因为退出前也没在 UIA 看到它。**
- 之后关闭自有外壳 `21416`；最终核对 `GTBox` / `Sunmeadow Ranch` / `Game` 进程均为空。
- `data-electron\logs` 下无读到 Electron 宿主动作日志（控制器 `Log()` 仅进内存覆盖层文本，不落盘）。

**结论（Electron）**：
- 已实测：隔离副本的真实 Electron 样本可被 GTBox 主界面「注入运行」启动（4 进程）；结束后无残留。
- **未验证**：M-2 游戏自行退出→覆盖层自动关闭/`OpenHosts` 移除（UIA 未捕获到覆盖层，缺可核验证据）；M-7 面板关闭后焦点归还（无覆盖层操作入口）；M-8 修改器/经验连点串行（该样本无译文工程、未进入修改器菜单；MV 侧的 `RunModifierActionAsync` 也不在本轮驱动范围）；M-4 式“关闭宿主不杀既存进程”（未实际关宿主验证既存游戏存活；本轮只是结束游戏后外壳仍在）。
- 以上各项仍只有 P1 报告的 Core 合成 29/29 与 App 静态改动；**不宣称真实样本通过**。P1 报告“Electron 真实样本未验证”的残余本轮没有被消除。

## 4. 证据清单（均在 `$root`）
- MV：`mv-baseline.png(.log/.live)`、`mv-rounds.png(.log/.live/.evidence.json)`、`mv-off.png(...)`、`mv-current-off.png(...)`、`mv-current-onoff.png(...)`、`mv-reload.png(...)`、`mv-host-ui.png(...)`（未发生 UI 切换的 watch 记录）。
- 驱动：`eval\mv-async-toggle-rounds.js`、`mv-async-off-final.js`、`mv-async-current-toggle.js`、`mv-async-current-off.js`、`mv-async-reload.js`、`mv-async-host-ui-loop.js`、`mv-baseline.js`、`parse-p2mvlive.mjs`、`uia-translate-toggle.ps1`、`uia-dump.ps1`、`uia-dump-host.txt`、`uia-invoke-button.ps1`、`uia-dump-shell.txt`。
- Electron：`eval\uia-dump-electron-running.txt`、`eval\uia-dump-electron-after-exit.txt`。
- 进程/隔离：`eval\host-mv.pid`、`eval\host-electron-shell.pid`（均已结束）；`data-mv/`、`data-electron/`、`game-mv/`、`game-electron/`。

## 5. 约束遵守
- 未修改生产代码；未 build App；未 commit/push/发布。
- 未写入 `H:` 真实数据/游戏/存档；真实样本仅使用 `$root` 隔离复制件与 `data-mv`/`data-electron` 隔离数据目录。
- 未杀其它进程（仅关闭本轮自启的 GTBox PIDs 3364/4380/18916/21416、Electron 进程 2712/19872/20824/21132 等）；结束时已确认无自启残留。
