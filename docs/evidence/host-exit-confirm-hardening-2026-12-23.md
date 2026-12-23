# Round38 Host 退出确认加固（NativeHostWindow：HasActuallyExited 确认门 + _hwndWatch 轮询兜底）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `d1eb2699`（1.87.53，clean）；任务 task-208。**产品仅改 `src\GTBox.App\NativeHostWindow.xaml.cs`（+20/-4）；自检加在 `SelfTest.EmbedDisplay.cs`（+4）；未改 NativeEmbedSession 内部/timeout/其它功能；未改版本、未 commit/push/Release、未碰真实库/游戏副本/Steam。**

## 1. 改动（最终 `git diff --stat`：2 files changed, 24 insertions(+), 4 deletions(-)）
- **`HandleGameExited(Process? sender)`**：保留 `_hostClosed || _gameExitHandled` 早退、`_session` null 与 sender 身份（ReferenceEquals(s.Process, sender)）校验；之后新增 **`if (!ConfirmHostGameExit(s.Process, out _)) return;`** —— 只有 `NativeEmbedSession.HasActuallyExited` 确认真正退出（p.HasExited 真 + Win32 OpenProcess/WaitForSingleObject(0) 核实，或进程已不存在 win32=87）才继续；假 True/未退出/异常直接 return，**不设 `_gameExitHandled`、不读 ExitCode、不停计时器、不 Close**。确认后才 `_gameExitHandled=true`；ExitCode 在确认后读取（不再 `if (s.Process.HasExited)` 二次直信）；`Log("游戏进程已退出（exit=…），自动关闭宿主并返回 GTBox 主界面。")`（NativeHostWindow.Log 只写宿主窗口内 LogText，不落 gtbox 文件）；停 FitTimer/_hwndWatch/_rgssMapTimer；Close()；异常仍 ReturnToOwnerShell。
- **新增 `internal static bool ConfirmHostGameExit(Process? process, out string detail)`**：`process==null` → false "进程对象为空"；try `NativeEmbedSession.HasActuallyExited(process, out detail)`；catch → false + detail。纯确认门，不改变退出判断之外的任何行为。
- **`_hwndWatch`（构造器创建的 1.5s DispatcherTimer）Tick 最开头**（在 `_session is not { IsEmbedded: true } || _actionBusy` 旧检查**之前**）：
  ```csharp
  if (_hostClosed || _gameExitHandled) return;
  var watchedSession = _session;
  var watchedProc = _watchedProcess;
  if (watchedSession is not null && watchedProc is not null) HandleGameExited(watchedProc);
  if (_hostClosed || _gameExitHandled) return;
  if (_hostClosed || _session is not { IsEmbedded: true } || _actionBusy) return;
  ...原有 TryRecoverGameWindow 逻辑不变...
  ```
  兜底 Exited 事件漏报/未订阅/订阅前已退出：启动/加载期未嵌入与嵌入后都每 1.5s 经同一确认门检查；旧 `OnClosing` 清 `_watchedProcess` 退订、`Closed` 停 `_hwndWatch` 保持；`_gameExitHandled` 置位先于 Log/Close，事件与 Tick 两条路径重复进入会被早退，避免重复 Close/日志/递归。
- **`WatchGameProcess`**：仍 `EnableRaisingEvents=true; Exited+=OnGameProcessExited`；订阅前补投递判断改为 `if (NativeEmbedSession.HasActuallyExited(proc, out _)) Dispatcher.BeginInvoke(...)`（假 True 不再投递；真退出才投递，且投递仍只到 OnGameProcessExited→HandleGameExited 确认）。
- **`OnGameProcessExited`**：保持仅 try/catch + `if(_hostClosed)return; Dispatcher.BeginInvoke(()=>HandleGameExited(sender as Process))`，不直接 Close/标记 handled。
- **RGSS 注入等待检查**：`InitRgssInjectionAsync` 两处 `session.Process.HasExited` 改 `NativeEmbedSession.HasActuallyExited(session.Process, out _)`（逻辑与注入顺序不变）。
- 未改 `NativeEmbedSession.HasActuallyExited` 内部/清理/timeout/generation/shouldkill 等；未改 NativeHostWindow 其它不相关 `.HasExited`（若有无关日志读取已由 grep 核对：本文件仍无其他裸退出判断；最终 grep 见报告末尾）。

## 2. 自检（fresh Debug，隔离数据目录）
- 构建 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-embed-host-exit\build-debug`：**0 错误**。
- fresh 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-embed-host-exit\selftest-data-r38`、独立 APPDATA/TEMP）：**1528 / 1528 全部通过**（exit=0；基线 Debug 1526 + 2 新断言；对应 H 1529→1531 预期）。日志 `tools\compat-embed-host-exit\evidence\selftest-r38-debug.log`。
  - 新 PASS：`关闭清理：宿主退出确认门拒绝仍挂起/未退出的进程（不自动关宿主）` — `HasExited=False（仍在运行）`（复用 suspendedB 在 Kill 前调用 `NativeHostWindow.ConfirmHostGameExit` false）。
  - 新 PASS：`关闭清理：宿主退出确认门仅在进程真实退出后放行` — `Win32 WaitForSingleObject(0)=WAIT_OBJECT_0→确认已退出`（复用 suspendedC 被 EndLaunchedProcess 强杀后 `ConfirmHostGameExit` true）。
  - 既有 HasActuallyExited/EndLaunchedProcess/KillOwnedProcessNow 等全部 PASS。

## 3. 真实 warm UTW 库洛房间回归（最终 Debug；真实 `E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；不复制游戏/无额外备份；独立 audit data/evidence）
最终 Debug：ProductVersion `1.87.53+d1eb2699…`，GTBox.exe SHA256 `B18BDBD9…`（Runner 报告）；H 安装版/真实库未动。
### A) 关宿主旧路径（r38a；`run-utw-coldclose.ps1 -HostExe 本轮Debug -Key utw_kuro -CloseAfterEmbedMs 800 -Tag r38a`）
- H PID23940；UTW PID8836（真实路径）t+0.92s 出现；嵌入检测 t+11.07s；真实 UIA「关闭」宿主 19:38:53.433；H gtbox 日志 `[19:38:55] 会话进程未响应关闭请求，强制结束进程树 PID=8836`（EndLaunchedProcess 2.5s 宽限后强杀成功；无 fallback/迟到/退出自动关闭行）。
- **gameGone=2957ms / actual=2933ms / hostGone=2957ms / mainForegroundMs=2957ms**；20s 观测后 after：`oldHostWindowsAlive=[]`、`residualGameProcesses=[]`、`namedGameProcesses=[]`、UTW-only 0、H 主进程 PID23940 存活且主窗 visible=True iconic=False；finally 仅杀本轮 H（`killedGamePids=[]`）。
- **注意 runner 返回 `returnedToMain=False`**：`close.mainForegroundMs=2957` 表示主窗在 2957ms 曾成为前台，但 21s 后 after 快照 `mainFg=False`、`fg=''`（系统未报告前台窗口）；H 主窗仍可见非最小化，主机没有被杀/没有残留 UTW。无法据此判回前稳定性回归（旧版同脚本此前多次 True；此环境同时有其它代理活动）；如实记录该指标冲突。证据 `evidence\r38a-out.log`、`r38a-host.log`；外部 audit `utw_kuro-h18745-r38a`。
### B) 真实关闭游戏窗口本身（r38b2；`run-selfclose.ps1 -Tag r38b2`）— **真机触发自动关闭路径**
- 脚本用隔离数据（复制 audit r38a 的 data 目录含 Kuros 库项，未碰 H 真实库），启动最终 Debug H **PID22996**；UIA 定位「注入运行」真实点击（19:48:31.826）；UTW **PID31012** t+1.05s 出现；19:48:36.058 捕获其顶层 `MainWindowHandle=0x13B0B1E`；H 日志出现 `嵌入宽高比`（19:48:36）确认已嵌入；19:48:37.486 找到宿主窗 `hostHwnd=0xF40C1A` title `GTBox · UTW Kuros Room 0.5.2 (Unreal Shipping)`。
- **19:48:37.534 仅向游戏窗口句柄 `0x13B0B1E` PostMessage WM_CLOSE(0x0010)（返回 True）；脚本从未点击/关闭宿主窗口，也未 TerminateProcess/Stop 游戏。**
- 结果（`evidence\r38b2-selfclose-result.json`、`r38b2-selfclose.log`、`r38b2-run.out`）：
  - **hostGoneMs=12502（19:48:50.725）**：宿主窗口 `0xF40C1A` 自行消失；`hostWindowsAfter` 仅剩 GTBox 主窗（title `GTBox — 游戏翻译工作台` hwnd 0x240F4C）等。
  - **gameGoneMs=13294（19:48:51.168）**：CIM 中 UTW PID31012 已不存在；`utwAfter=0`；H 主进程 PID22996 仍存活（`appAliveAfter=True`，主窗 `mainVisibleAfter=True`），finally 只清本轮 H。
  - **主窗回前**：脚本 samples 从 26265ms 到 29954ms（host 消失后、循环末尾）均为 `gamePresent=False, hostAlive=False, mainFg=True, fg=0x240F4C`（主窗 hwnd）——宿主自动关闭后 GTBox 主窗保持可见且为前台。（脚本 `mainForegroundMs=4` 是早期主窗本就前台的首次命中，不代表切回时刻；以 after 段 samples 为准。）
  - **走的是自动退出关闭路径，不是 OnClosing 旧路径**：本轮 gtbox 数据日志 `r38b2-host.log` 只有启动/降级/嵌入宽高比行（最后行 19:48:36），**没有** `会话进程未响应关闭请求，强制结束进程树`、没有 `启动失败结束会话目标进程树`；测试只发游戏窗口 WM_CLOSE，宿主窗口随即在游戏真实退出后自行消失。逻辑上由 `Exited` 事件或 `_hwndWatch` 1.5s Tick 的 `HandleGameExited` 经 `ConfirmHostGameExit`（HasActuallyExited true）后 `Close()`；无法从本轮区分是事件还是 Tick 触发（两者共用同门）。
  - **日志/exit 码局限（如实）**：`NativeHostWindow.Log("游戏进程已退出（exit=…），自动关闭宿主并返回 GTBox 主界面。")` 只写入宿主窗口内 `LogText` TextBox（`NativeHostWindow.xaml.cs:176-183`），**不写 gtbox 日志文件**；本脚本对宿主窗口 UIA 轮询未能在其自动关闭前读到该文本（`exitLog=-1`，`exitLogLine` 空），故 **真实运行中该行 exit 数值/只记一次未被独立取证**；只能确认代码路径在确认后读取 ExitCode、先置 `_gameExitHandled=true` 再 Log/Close、事件与 Tick 重复进入会被早退。若需真机确认该行，可在 lead/人工目视宿主关闭前日志或后续为 Log 增持久化（本轮按范围未做）。
  - 说明：首次探针 r38b（Tag r38b）也观察到宿主在约 12.4s 后自动消失、UTW 0，但脚本结果落盘环节挂起/未形成 JSON 且 exitLog 探针位置错误（查 gtbox 文件），已作废不引用；r38b2 为重复验证的干净结果。`r38b2-run.out` 记录运行输出。

## 4. 未验/风险（如实）
1. **真实假 HasExited=True/误报 Exited 事件未在宿主路径触发**：R38 改动前本环境无可用“创建卡住”宿主真实样本；真实验证的是真实 UTW 退出的自动关闭（B）与宿主主动关（A）。确认门拒绝假 True 的能力由 `ConfirmHostGameExit` 两条合成自检（挂起运行 false / 终止后 true）覆盖；若今后再遇 UTW/其它进程创建卡住假 True，`HandleGameExited` 应 return 不关宿主，1.5s Tick 会持续重试确认，真退出后才自动关。
2. **日志 exit 正确性/仅记一次未真机取证**（见 B 局限）；靠代码 `_gameExitHandled` 先置位 + 确认门 + 单 UI 线程 Dispatcher 串行保证无重复 Log/Close；并发事件/Tick 实测未捕获到重复现象也无法区分。
3. **A r38a returnedToMain=False** 的指标冲突已如实记录；B 尾部 samples 主窗前台稳定；未跨环境保证焦点（可能有其它代理/桌面切换影响）。
4. **`_hwndWatch` 兜底最坏 1.5s**（Tick 间隔）发现真退出；B 中 host 自动消失发生在 WM_CLOSE 后约 12.5s（UTW 自身退出耗时），不是 1.5s 内；若事件订阅失效且游戏刚退出，Tick 最多延迟 1.5s 经确认关闭；`_actionBusy` 不再阻挡 Tick 的退出确认（新逻辑在旧 IsEmbedded/busy 检查之前）。
5. 未改 `NativeEmbedSession`/timeout/RGSS 注入行为（仅把 RGSS 等待里两处直信 HasExited 改 helper）；`OnGameProcessExited` 仍只投递；未做 H 安装版回归、未做其它游戏/引擎；未真机验证 adopted-existing/脱离窗口状态自动关闭（代码沿用原 Closed/OnClosing 路径）。
6. 清理：`build-debug`、`selftest-data-r38`、`selftest-home-r38`、`work-r38b*`、`patch_selfclose.py` 已删；保留 `run-selfclose.ps1` 与 `evidence\{selftest-r38-debug.log,r38a-out.log,r38a-host.log,r38b2-selfclose-result.json,r38b2-selfclose.log,r38b2-run.out,r38b2-host.log}`；最终仅两产品文件改动（+24/-4）；无 GTBox/UTW 残留进程。
