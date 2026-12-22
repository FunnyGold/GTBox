# Chona（Unity Mono）嵌入后 Loading 停滞：诊断与回退报告

日期：2026-12-22；工作副本 HEAD a33dc0e（1.87.32）；任务 task-146。
**结论：未形成可稳定真机修复的保守产品补丁；`NativeEmbedSession.cs`、`NativeHostWindow.xaml.cs` 的两轮焦点守护试验均已在收官前 `git checkout --` 回退到 HEAD（两文件 diff 为空），未改其它引擎/版本/游戏文件，未 commit/push/Release。** 本报告与 `tools/compat-chona/` 诊断脚本、原始日志保留供 1.87.33 之后继续查。

## 1. 复现与正反对照（全部隔离副本 `library5\games\chona`，独立 data/home/evidence，未动 H 数据/原件）

runner：`tools\compat-chona\run-host-chona.ps1`（复制自 `compat-library-triage5\run-host-test.ps1`，仅加 `-HostExe`/`-ActionsFile` 并把并发保护限定为同路径 host；日志在 `tools\compat-chona\evidence\out-*.log`，H 自身浏览器数据/证据目录在外部 `library5\{data,home,evidence}\chona-h18732-*`）。

| 轮次（Tag） | 宿主/条件 | t10~t42 子窗结果 | Chona CPU/WS 趋势 | 关闭/残留 |
|---|---|---|---|---|
| fixbase | H 原版，无交互 | t10 子窗采样抓到亮屏 235 色（非稳定态）；t20/t30/t40/t48 恒 Loading，luma0.28/dark0.996/15 色，OCR `Chona … Loading-` | 1.20→1.67→1.72→1.73→1.73 s；WS 126.2→136→136 MB，t30 起冻结 | gameGone/hostGone/mainFg=1391/1391/1391ms，回主窗，残留 0 |
| **fixclick1** | H 原版，ActionsFile 在 t+23.07s 向游戏窗中心发真实点击（`WinProbe.RealClick`，960,550） | **t18 已到标题** luma118.83/772 色，OCR `… Click Anywhere to Start`（另有 Chona/English/Language）；t24/t30/t38/t46 恒 772 色标题 | 4.55→4.56 s（早已加载完，标题静止）；WS 229.5→225.7 MB | 1345/1345/1345ms，回主窗，残留 0 |
| **fixfocus1** | H 原版 + 外部 `focus-guard-probe.ps1`（独立 PowerShell 进程，非产品代码） | t10 luma0.19/7 色（加载中，CPU 1.20）；**t18 到标题** luma118.84/741 色；t26~42 保持标题 773→770→760 色 | 1.20→3.53→3.78→4.16→4.61 s（持续增长，无冻结）；WS 125.9→232 MB | 989/989/989ms，回主窗，残留 0 |

外部探针 `focus-guard-fixfocus1.log`：只第一次发现前台在 `GTBox` 本进程窗口时调过 `SetForegroundWindow(Chona子窗)`（called=True，fgAfter=0，下一拍已是 Chona），此后 until 测试结束 fg 一直是 Chona 子窗（called=False 或 `nothing to do`）。**注意：探针是另一进程，且在嵌入前后即（重新）给了前台；它不是“卡住后恢复”的证据。** fixrecover1 想测“卡住后再外部置前”，但探针实际晚启动，错过了恢复窗口（`recover-fixrecover1.log` 仅 909B，无结论）。

Player.log（Unity 默认落点在真实 `%USERPROFILE%\AppData\LocalLow\NTRMAN\Chona\Player.log`，由游戏自己写；不是 H 数据）：
- 裸启（原 `r10-bare-chona-args`，t18~20 标题 luma113/728 色）：日志有 `Custom variable empty doesn't exist…` → `scene:TITLE_CG found` → `scene:TITLE_CG created`。
- H 停滞轮（10389/10409B 型日志，如 fixbase）：停在 `Setting up 8 worker threads for Enlighten.`，之后直接是退出时的 `Memory Statistics:`，**没有 TITLE_CG**；即卡在首场景加载/切换之前，不只是画面暗。
- 成功轮 `player-fixclick1-title.log`、`player-fixfocus1.log`：均含 `TITLE_CG found/created`。已归档在 `tools/compat-chona/evidence/`。
- 线程采样 `threads-fixclick1.txt`（成功轮标题态）：主线程 17660 为 `Wait/UserRequest`（消息循环等待，CPU 固定属静态标题态正常），未做卡住轮的同法栈级对比，不能据此断言 D3D 阻塞。

## 2. 与既有 Adelaide/Ruralhome 成功样本的差异线索
- 引擎版本：Chona 为 Unity **2021.3.33f1**，`UnityPlayer.dll` 23.2MB，MonoBackend + Naninovel；对照成功嵌入且 Player.log 只 1026B（停在 Enlighten）的 Adelaide Inn / Rural Homecoming 是 **2019.1.0f2**，Adelaide Remake 是 2019.4.1f1。后两者日志本来就不打场景名，不能以“日志停在 Enlighten”判它们同病。
- Chona 日志与行为显示它对窗口激活敏感：成功轮采样时 `fgStage=Chona#<pid>`（游戏子窗自己是前台，t18 已标题）；停滞轮 `fgStage=GTBox#<pid>` 或外部应用（fixbase t20 为并发 Electron 挖出的 `Sunmeadow Ranch#19180`）时，t14~t42 一直 Loading、Chona CPU 恒定。
- 初始尺寸：仅首轮旧日志 `r10-host-chona` 在 t+2.37s 看到 800×600 后变 1264×711；本次 fixbase/fixclick1/fixdbg1/2/3 检测到子窗时已是 1264×711。`Embed()` 内部确有默认 `_lastWidth=800,_lastHeight=600` 后随 `ResizeSessionToHost()` 改尺寸的瞬态，但“800×600 突变”不是每轮必然出现的必要条件。
- 嵌入时窗口样式：成功/失败轮检测时子窗 `style=0x56000000`（WS_CHILD|WS_VISIBLE|WS_CLIPCHILDREN|WS_CLIPSIBLINGS），`ex=0`；`UnityWndClass`，client 1264×711，aspect 1.7778；位于 H 宿主 Static 子窗（`HwndHost`）下。

## 3. 产品内两轮焦点守护为何失败（Debug 隔离构建，仅用于试验；源码已回退）
试验补丁：`NativeEmbedSession.KeepUnityForeground()` + `NativeHostWindow.StartUnityFocusGuard()`（嵌入成功后 300ms DispatcherTimer，守 100 tick≈30s；仅当 fg 属本进程且游戏窗是 UnityWndClass 时归还前台）。GTBox 数据日志确认 `焦点守护：timer 已启动`。临时 `GTBOX_FOCUS_TRACE` 轨迹已归档。

- **fixdbg1**（第一版：仅 `SetForegroundWindow(GameHwnd)`）：t10 fg=Chona，CPU 1.05→t18 CPU 1.5、fg=GTBox#5572，t18~t42 一直 Loading luma0.28/15 色；关闭 1010/1010/1010ms、残留 0。说明守护未能挽回。
- **fixdbg2**（加追踪，仍是纯 SetForegroundWindow）：`guard-trace-fixdbg2.log` 94 行：15:04:16.772~15:04:23.438 共 21 次 `fg=game=0x1A0BFE nothing to do`；**15:04:23.750 起 73 次 `fg=0x1E0B1C -> SetForegroundWindow(game)=False now=0x1E0B1C`**（嵌入约 15:04:16.7，约 7s 后失活）。t14/t20/t28 采样 Loading（CPU 1.33s 恒定）。→ 前台锁：纯 SetForegroundWindow 被拒，且返回 false 被吞（旧版只记 UI 日志，文件 sink 看不到）。
- **fixdbg3**（第二版：`AttachThreadInput(ourThread,fgThread)` + `ShowWindow(SW_SHOW)` + `BringWindowToTop` + `SetForegroundWindow`；失败再模拟 Alt 轻敲 + 重试 + `SwitchToThisWindow` 兜底；结果读 `GetForegroundWindow()==GameHwnd` 验证）：`guard-trace-fixdbg3.log` 100 行：21 次 `nothing to do`，79 次 `fg=0x3F0AE4 -> bring game=0x2A0B32 ok=False now=0x3F0AE4 attached=False`（`attached=False` 因该前台窗口本就属本 UI 线程）。t20/t28/t36 仍 Loading luma0.28/15 色，Chona CPU 1.48s 恒定。→ 即便用仓库 `ReturnShellToFront` 同款 AttachThreadInput/BringWindowToTop + Alt 模拟 + SwitchToThisWindow，产品内仍无法把前台从本进程另一 WPF 窗口切回 WS_CHILD 的 Unity 子窗。
- 由此修正根因表述：**“加载期焦点丢失/失活” 高度相关且能复现冻结，但“把焦点还给子窗”并不等于可靠解冻**；成功轮 fixclick1/fixfocus1 的差异还可能是更早的激活/真实输入历史（click 之前就已到标题，故 fixclick1 不能证明点击唤醒）。哪个 GTBox 窗口/事件在嵌入后约 7s 把前台抢走（0x1E0B1C / 0x3F0AE4，同一 PID、同一 UI 线程，疑似悬浮层或宿主重激活）尚未定位到具体类名/调用点；`ReturnShellToFront`/overlay `FollowHost` 等是可疑源头。

## 4. 未采纳/未完成事项与最小建议（给后续 owner）
1. **优先验证“延迟嵌入”**：先用独立窗口让 Chona 保持前台直到 `TITLE_CG`（裸启约 18~20s），再 SetParent。风险：窗口外露闪烁、用户点击/焦点变化仍可能打断；应在 H 与隔离 Debug 各跑至少 6 轮，并回归 Adelaide Inn / Rural Homecoming / Adelaide / GoingFlat / pone。本轮因时间未做。
2. **验证“真实输入唤醒”**：在 H 已卡 Loading（t≥20，CPU 平）后，向游戏子窗发一次真实鼠标点击/按键（可用本 runner 的 `-ActionsFile` 在 t=24 点击 game 中心）；若点击后到标题，则考虑真实输入/唤醒方案而非置前；注意误触菜单风险。本轮 fixclick1 点击在 t23 但 t18 已标题，不构成证据。
3. **定位抢焦点源头**：给 0x1E0B1C / 0x3F0AE4 抓类名/标题/创建者（`ConstructivistHostOverlayWindow`、Host 重激活、`ReturnShellToFront` 等），从源头阻止 GTBox 自己在嵌入后 7s 激活，或给宿主窗口加 `WS_EX_NOACTIVATE`/不抢焦点策略；这比事后 SetForegroundWindow 更可能稳定。
4. 其他未测方向：仅 Chona/同类 Unity 2021 Mono 用 `Application.runInBackground=true` 类运行时补丁或启动参数（`-popupwindow` 等）并验证；不改其它引擎/版本。

## 5. 改动清单与清理
- 产品文件：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs` **已回退 HEAD，diff 空**；`SelfTest*.cs` 未改。
- 新增仅在写作用域：`tools\compat-chona\`（runner 副本、`focus-guard-probe.ps1`、`actions-click-t22.json`、`evidence\` 下 out-*.log / guard-trace-fixdbg*.log / focus-guard-fixfocus1.log / recover-fixrecover1.log / threads-fixclick1.txt / player-fixclick1-title.log / player-fixfocus1.log）与本报告。`build-debug` 临时构建目录已删除。
- 已加载 `ponytail` skill（full）：最小改动、复用现有 `ReturnShellToFront` 思路、未加无关抽象；两轮产品试验失败后按要求完整回退。未 commit/push/Release/签名；未改 H 原件/真实数据；未联网。
- 未重跑 selftest/回归（源码已恢复到 HEAD，selftest 约 1476 基线未变；本轮无保留产品代码可引入回归；adelaideinn/ruralhome/adelaide/GoingFlat/pone 回归未做，因无保留修复）。
- 自己启动的 GTBox(Debug)/Chona 进程每轮均由 runner 关闭并核对残留 0；收尾时 `Get-CimInstance` Chona 无残留，`GTBox.exe` 仅剩其它 agent 的进程，未触碰。
