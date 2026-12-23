# Round39 Host 退出后稳定性收口（自动关闭落主日志 / 加载期迟到守卫 / 写回恢复 closed 守卫 / RGSS 第二等待释放）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `ba8935dc`（1.87.54 clean；H1.87.54 installed 只读）；任务 task-211。**仅改 `src\GTBox.App\NativeHostWindow.xaml.cs`（最终 +16/-10）；未改 NativeEmbedSession/timeout/确认门语义/actionBusy时机/版本，未 commit/push/Release、未碰真实库/游戏副本/Steam。**

## 1. 改动（5 项）
1) **自动关闭日志落主日志（持久化、仅一次）**：`HandleGameExited` 在 ConfirmHostGameExit 通过、`_gameExitHandled=true`、现有 UI `Log("游戏进程已退出（exit=…），自动关闭宿主并返回 GTBox 主界面。")` 之后新增：
   `try { GTBox.Core.Log.Info("宿主自动关闭：游戏进程已退出（exit=" + exitCode + "），自动关闭宿主并返回 GTBox 主界面。"); } catch { }`
   → 写入 `gtbox-YYYYMMDD.log`；因为 `_gameExitHandled` 在 Log 前已置位且 ConfirmHostGameExit 门在之前，只有确认真退出后走一次；未替代 UI Log。
2) **TryEmbedAsync 迟到保护**：方法开头取本地快照 `var session=_session; var host=_host;` 双非空检查；`Task.Run(() => session.Embed(host.Hwnd))`；`await Task.WhenAny(task, Task.Delay(8s))` 之后与 `var (ok,msg)=await task;` 之后都判断 `if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || _host is null || !ReferenceEquals(_host, host)) return false;`，已关闭/会话或宿主已变化则不再写 `_embedFailed/ModeText/Log`、不 Resize、不返回成功；超时分支也先过同一 guard；正常未关闭路径的 Log/ModeText/Resize 与原来一致（ModeText 用本地 `host.Hwnd`）。
3) **StartAsync await TryEmbed 后守卫**：`await TryEmbedAsync();` 紧接 `if (_hostClosed || _session is null) return;`，然后才访问 `_session.IsEmbedded/ResizeSessionToHost`、RGSS 自检/诊断/自动重排等；期间自动关闭则不再访问 null/不继续，不改变正常启动流程。
4) **ApplyCoreAsync / OnRestoreClick await 后 closed 守卫**：`await _apply()` / `await _restore()` 后 `if (_hostClosed) return;` 再 Log/Notify；catch 中仅 `if (!_hostClosed)` 才 Log/Notify；finally `_actionBusy = false;` 保留，`SetActionButtons(true)` 仅 `! _hostClosed` 执行；正常写回/恢复语义不变。
5) **RGSS 第二处等待**：`await Task.Delay(30000); if (_hostClosed || NativeEmbedSession.HasActuallyExited(session.Process, out _)) { try { client.Dispose(); } catch { } return; }` —— 第二处退出路径释放 client；注入条件/等待时长不变（第一处原有 Dispose 保留）。
- 未改 `ConfirmHostGameExit`/`NativeEmbedSession.HasActuallyExited`/`_actionBusy` 时序/`HandleGameExited` 的确认门/`_hwndWatch` 逻辑/`NativeEmbedSession`/timeout。

## 2. 自检（fresh Debug，隔离数据）
- 构建 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-embed-host-exit\build-debug`：**0 错误**；最终 `git diff --stat` 仅 `NativeHostWindow.xaml.cs | 26 lines（+16/-10）`（R38 的 2 条 selftest 断言已在 1.87.54 基线内，本轮未增断言）。
- fresh 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-embed-host-exit\selftest-data-r39`、独立 APPDATA/TEMP）：**1528 / 1528 全部通过**（exit=0）；日志 `tools\compat-embed-host-exit\evidence\selftest-r39-debug.log`（源 selftest-20261223-203501.log）。未发现 FAIL。

## 3. 真机验证（真实 warm UTW 库洛房间；最终 Debug；真实 E:\Other\Game 不复制游戏/无额外备份；独立 data）
最终 Debug：ProductVersion `1.87.54+ba8935dc…`，GTBox.exe SHA256 `0366EDAA…`。运行前均确认无 GTBox/UTW 并发。
### r39 — 自关游戏窗口（`run-selfclose.ps1 -Tag r39`；隔离 data 复制 audit r38a 的库项+日志）
- 事件：20:35:51.884 启动 Debug H **PID31428**（主窗 hwnd `0x18F0AAC`）；20:35:56.017 真实 UIA 点击「注入运行」；20:35:57.143 UTW **PID13396** 出现（t+1.11s）；20:36:00.401 捕获游戏窗 `UnrealWindow 0x1B70898`；H 日志出现 `嵌入宽高比` 确认已嵌入（20:36:00）；20:36:01.972 捕获宿主窗口 `hostHwnd=0x8C0F5C` title `GTBox · UTW Kuros Room 0.5.2 (Unreal Shipping)`；**20:36:02.008 仅向游戏窗 `0x1B70898` PostMessage WM_CLOSE(0x10)（返回 True）；脚本从未点击/关闭宿主窗口、未杀游戏进程。**
- 结果（`evidence\r39-selfclose-result.json`、`r39-selfclose.log`、`r39-run.out`、`r39-host.log`）：
  - **hostGoneMs=12466（20:36:15.240）** 宿主窗口自动消失；**mainForegroundMs=12466** 主窗回前；**gameGoneMs=13357（20:36:15.725）** UTW 从 CIM 消失；`utwAfter=[]`；H 主进程 `appAliveAfter=True`、`mainVisibleAfter=True`、`mainForegroundAfter=True`、`foregroundAfter=0x18F0AAC`（主窗 hwnd）；finally 只清本轮 H。
  - **持久日志（隔离 data\logs\gtbox-20261223.log → `evidence\r39-host.log`）**：`exitLogMs=12466` 时读到 `[20:36:14] INFO  宿主自动关闭：游戏进程已退出（exit=0），自动关闭宿主并返回 GTBox 主界面。`；整份日志 `autoCloseLogCount=1`（恰好 1 次，`exit=0`），`autoCloseLogLines` 恰 1 条；日志无 OnClosing 的 `会话进程未响应关闭请求/启动失败结束会话`（测试未关宿主）→ 自动关闭由游戏真实退出（HandleGameExited 确认后）触发。注：隔离 data 复制自 r38a，日志含其 5 行旧记录 + 本轮记录共 11 行；新自动关闭行仅本轮 1 条。
- 脚本仍保留早期 UIA 轮询宿主文本（未能捕到 UI LogText）与文件日志轮询：本轮文件持久日志在 12466ms 读到并作为 exitLogLine 记录；`mainForegroundMs=12466` 与 after `mainForegroundAfter=True` 均证明回前，非 R38 早期误命中。
### r39a — 关宿主旧路径回归（`run-utw-coldclose.ps1 -HostExe 本轮Debug -Key utw_kuro -Tag r39a -CloseAfterEmbedMs 800`）
- 最终 Debug H **PID17348**；UTW **PID31000** 真实路径 t+0.99s 出现；嵌入 t+10.17s；20:37:58.135 真实 UIA「关闭」宿主；H 日志 `[20:38:00] 会话进程未响应关闭请求，强制结束进程树 PID=31000`（EndLaunchedProcess 2.5s 宽限后强杀成功；旧路径不记自动关闭日志）。
- **gameGone=3284ms / actual=3262ms / hostGone=3284ms / mainForegroundMs=3284ms / returnedToMain=True**；after（20:38:21）旧宿主窗口无、residual=0、UTW-only 0、H 主窗 visible=True iconic=False；finally `killedGamePids=[]` 只关 H PID17348；日志 `autoCloseCount=0`（旧路径未触发新日志，符合预期）。证据 `evidence\r39a-out.log`、`r39a-host.log`；外部 audit `utw_kuro-h18745-r39a`；收尾无 GTBox/UTW 残留。

## 4. 未验/风险（如实）
1. **假 `HasExited=True`/误报 Exited 事件仍无真机样本**：确认门由 R38 既有 2 条 selftest（`ConfirmHostGameExit(suspendedB)=false`、终止后 `suspendedC=true`）覆盖，本轮未改确认门；真机验证的是真实 UTW 退出后的自动关闭（r39）与宿主主动关闭旧路径（r39a）。
2. **TryEmbedAsync/StartAsync 迟到守卫未在真机关闭竞态下实测**：r39/r39a 都在嵌入完成后才关闭（分别在 20:36:02 与 20:37:58；嵌入完成 20:36:00/20:37:53）；自动关闭发生在 TryEmbedAsync 等待期间的场景未构造成功；该两处仅代码审查+编译+既有 selftest，无新专门单测（WPF 私有异步竞态）。
3. **ApplyCoreAsync/OnRestoreClick closed-after-await 分支未真机触发**：r39 自关时未同时点写回/还原；仅代码守卫（return/catch/finally），正常写回/恢复语义未改；无新增单测。
4. **RGSS 第二处 return 的 client.Dispose 未真机验证**：需要 vxace 且 `GTBOX_RGSS_INJECT=1` opt-in；本轮 warm UTW 为 UE，无 RGSS 注入；仅代码修改，注入正常路径与等待时长不变。
5. **exit 值/只记一次**：r39 真机持久日志恰好 1 行 `exit=0`，可独立取证；非零退出码、极端事件+Tick 同时竞争、多次关闭尝试未实测（代码 `_gameExitHandled` 先置+确认门+UI 线程 Dispatcher 串行保证只走一次）。
6. 未改版本/未 commit/push/Release/签名/未联网/未动 H 真实库/原件/游戏 exe/Steam；未改 `tools/release-ui-smoke` 或其它产品文件；未重新跑 A 以外的其它游戏/引擎。
7. 清理：`build-debug`、`selftest-data-r39`、`selftest-home-r39`、`work-r39`、临时脚本已删；证据仅保留小文件：`evidence\r39-selfclose-result.json`(small)、`r39-host.log`、`r39-selfclose.log`、`r39-run.out`、`r39a-out.log`、`r39a-host.log`、`selftest-r39-debug.log` 及 R38 旧证据；无大 JSON/二进制/work 目录；收尾无 GTBox/UTW 残留。
