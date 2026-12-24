# Round58b：Electron 显式附加失败态关闭工具栏确认诚实文案

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `07f5ea72`（H1.87.65，代码段 9a20ca02）；**产品仅改 2 文件 +23/-1**：`src\GTBox.App\ElectronHostController.cs`（+13/-1）、`src\GTBox.App\SelfTest.Electron.cs`（+11）；未改状态机/Log/所有权/不杀/成功路径；未提交；**产品已冻结供 lead commit/build H1.87.66**。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r58-electron-failure-ux\chona\`（build-debug/runner/完整证据，repo 无 build）；轻证据 `tools\compat-open-attach\evidence\chona-r58\`（selftest-r58-debug.log、checks.txt、events.log、summary.txt、overlay-close-confirm.txt、overlay-failure-names.txt、hostlog.txt、chona-r58-evidence.json）。

## 1. 问题 & 实现
- R58 真机竞态发现：显式附加确认框弹出后目标 Electron 退出→点确定→adopt 连接失败（`_startFailed=true`，`_session=null`，OverlaySummary 已为「附加失败」）；但默认关闭工具栏确认仍是通用「关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。」，实际未连接且游戏可能已退，不诚实。
- **`ElectronOverlayCopy` 纯静态 helper（ElectronHostController.cs 末尾）**：
  - `CloseToolbarConfirmDefault = "关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？"`（原通用文案逐字）。
  - `CloseToolbarConfirmAttachFailed = "附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。\n\n确定关闭悬浮工具栏吗？"`。
  - `CloseToolbarConfirm(bool adoptExisting, bool startFailed) => adoptExisting && startFailed ? CloseToolbarConfirmAttachFailed : CloseToolbarConfirmDefault`（仅 adopt 失败态切换；normal 失败、normal 成功、adopt 成功/尚未失败均保留原通用文案）。
- `BuildActions` 中「关闭工具栏」`Confirm = ElectronOverlayCopy.CloseToolbarConfirm(_adoptExisting, _startFailed)`；动作启用/禁用、`断开附加`仍 `canUseSession`（失败时 `_session=null` 禁用）、`CloseToolbarAsync`/`EndGameAsync`/`OnOverlayClosed`/ownership 全部未改（失败关闭只 `CloseOverlaySafely`，不 Kill/不启动）。
- adopt `StartAsync` 失败 catch（`!_closed` 时已置 `_startFailed=true` + Log + Core.Warn）追加**一次** `try { _overlay.ShowToast("附加失败：" + ex.Message, true); } catch {}`；不改状态/Log/不杀/生命周期（ConstructivistHostOverlayWindow.ShowToast 已有）。
- 自检：`SelfTest.Electron.cs` 在 `TestElectronAttachDiscovery` +1 断言（4 分支）：`(adopt=true,startFailed=true)` 含「附加失败/当前未建立 CDP 连接/不会启动、结束或改动任何游戏进程」，不含「游戏会继续运行」「仅断开 CDP 连接」；`(true,false)/(false,false)/(false,true)` 均逐字等于原 `CloseToolbarConfirmDefault` 原文。Debug 基线1557→**1558**。
- 编译/自检：外部 audit Debug build **0 错误**；完整隔离 selftest **1558/1558 PASS**（exit=0；源 `selftest-20261224-095704.log`，09:57:04；日志 `tools\compat-open-attach\evidence\chona-r58\selftest-r58-debug.log`）；临时 `*_wpftmp.csproj` 已清，repo 无 build。

## 2. 真实 Debug 竞态复测（Sunmeadow Ranch，端口 9555，隔离 data/home + seed 项目）
- 环境：外部 audit Debug `r58-electron-failure-ux\chona\build-debug\GTBox.exe`；隔离 `GTBox_DATA_DIR`/home；脚本启动真实 Electron `--remote-debugging-port=9555 --user-data-dir=<audit>`（移除继承的 `ELECTRON_RUN_AS_NODE=1`，不碰真实用户数据）；100%DPI；无并发；基于 library R58 竞态脚本适配 Debug，增加失败态关闭工具栏确认新文案断言。
- 时序/结果（外部 `evidence\Sunmeadow-r58-race\checks.txt`；轻证据同名文件）：
  - 自有 Electron root **PID19180**、窗口主窗；`/json/list` 页面 `app://game/game.html?campaign=sunmeadow-ranch`；H Debug 点「附加运行…」→确认框（UIA 实读 `PID 19180 · 端口 9555 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch · 启动于 09:58:32`，并显示确认后固定该页面）——`confirm-lists-own-pid-port-page-before-target-exit=True`。
  - **保持确认框不点确定**，外部向自有 Electron 窗口 PostMessage `WM_CLOSE`→**electronGoneMs=246ms，自有 Electron 进程树全部退出 remaining=[]**——`external-WM-CLOSE-own-electron-tree-all-exited-before-confirm=True`。
  - 此时点确认框「确定」=True（clickMs=19）——`confirm-ok-clicked-after-target-exited=True`；失败态 overlay 出现（OverlaySummary 附加失败；日志/tab/Toast 实读 `附加失败：进程 PID 19180 已不存在，无法附加。`；动作含 运行时翻译：尚未就绪/运行时统计/截图/断开附加(禁用)/关闭工具栏）——`race-confirm-after-exit-no-new-electron-no-kill=True`（newElectronPids=[]、currentOwnElectron=[]、originalExitedBeforeConfirm=True），`race-H-alive-responding-main-visible-not-hung=True`（hAlive=True、Responding=True、mainVisible=True、appExited=False）。
  - 真实点击失败 overlay「关闭工具栏」→MessageBox 确认原文实读：**`附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。\n\n确定关闭悬浮工具栏吗？`**（`r58b-failure-close-toolbar-confirm-honest=True`：含「附加失败」「当前未建立 CDP 连接」「不会启动、结束或改动任何游戏进程」「确定关闭悬浮工具栏吗」，**不含「游戏会继续运行」「仅断开 CDP 连接」**）——`overlay-close-confirm.txt`。
  - 点「是(Y)」→**overlayGoneMs=146ms**；overlay 关闭后 H 仍 alive+Responding+mainVisible、appExited=False；无新 Electron 启动/无杀/无自有残留——`race-overlay-auto-gone-or-clear-failure-and-really-closable=True`、`race-H-alive-main-visible-after-overlay-close-or-failure=True`；final `gtbox=[] electron=[]`。
  - 8 项外部 checks 全 True（上述 6项 + 2项 H/overlay 收口）；确认框/失败overlay/关闭确认/Toast/日志实读已保存轻证据。
- 快速成功/normal 关闭文案：未另跑成功关闭弹框真机（可选）；`CloseToolbarConfirm` 4分支纯断言逐字验证（adopt 成功/normal fail/normal success==原 Default）；R53 成功附加/断开附加使用另一「断开附加」确认路径，R44等正常关闭工具栏旧文案由纯断言+静态保留。

## 3. 未验/风险（如实）
1. 仅 Sunmeadow 100%DPI Debug 竞态一轮（目标已退出）；未真机重跑成功 adopt/normal 关闭工具栏确认原文（可由 selftest 4分支+library 后续 H1.87.66 回归补强）；normal `startFailed=true`（自启失败）仍用旧通用文案，按任务 range 刻意保留（generic 非阻断提醒已在复核注明）；adopt 成功但后续连接断开再点关闭仍走通用原文（成功时原游戏仍在，合理）。
2. 失败态 overlay 标题仍显示「显式附加已运行 Electron · CDP 注入…」（本次 range 仅改关闭确认+Toast；状态页「附加失败」与日志/Toast 已明确，标题未动态改写）；Toast 出现是瞬时提示，轻证据中 failure names 为静态 UIA 名称列表（Toast 可能未在枚举Snapshot内），日志/tab 和 MessageBox 已实读证明失败态。
3. 失败 overlay 的「断开附加」动作仍禁用（`canUseSession` false）；点击忽略；H 退出/关闭 overlay 不杀无进程；不改原 Electron 进程/游戏文件；无新 Electron 启动。隐藏 PowerShell CIM 权限/其它 Electron 游戏未本轮扩展范围；报告/轻证据已落盘，无本代理残留进程（finalGtbox=[]/finalElectron=[]）。
