# Round40 Host 收尾加固（RGSS client 生命周期 / TryEmbed hostHwnd 快照与 await 异常 / StartAsync startedSession 身份防串）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `9558a0b4`（1.87.55 clean）；任务 task-213。**仅改 `src\GTBox.App\NativeHostWindow.xaml.cs`（最终 +59/-28，单文件）；未改其它产品文件/版本、未 commit/push/Release、未碰真实库/游戏副本/Steam；未改确认门/`_hwndWatch`/`actionBusy`/`NativeEmbedSession`/timeout/XAML。**

## 1. 改动
### A) RGSS client 生命周期（InitRgssInjectionAsync + Closed）
- `InitRgssInjectionAsync`：`TryAttachByGameWindow` 得到非 null `client` 后设 `var handedOver = false;`，把后续全部逻辑包进内层 `try { ... } finally { if (!handedOver) { try { client.Dispose(); } catch { } } }`（**generic 复审 must-fix 已补**：`await Task.Delay(30000)` 后退出检查加 `|| _session is null || !ReferenceEquals(_session, session)`；`var r = await Task.Run(() => client.Eval(snippet));` 之后、`if (r == 0)` 之前再加 `if (_hostClosed || _session is null || !ReferenceEquals(_session, session)) return;` —— Eval 后台最长约8s期间若 Closed 先发生，Closed 时 `_rgssInject` 尚 null 不会释放，Eval 返回后此守卫直接 return，由 finally `!handedOver` Dispose client，不再在已关闭宿主上转交 `_rgssInject=client/handedOver=true` 或误记“RGSS已加载”；Closed 在 handedOver 之后发生则 Closed Dispose、finally 不 Dispose，无泄漏/无双释放）：
  - 第一次 `_hostClosed/HasActuallyExited/!ReferenceEquals(_session,session)` 提前 `return`，以及 `await Task.Delay(30000)` 后第二次 `_hostClosed/HasActuallyExited` 提前 `return`，均不再手工 `client.Dispose()` 而由 finally 统一释放；
  - Eval 返回 `r==0`：`_rgssInjectHookScript=""; _rgssInjectHooked=true; _rgssInject=client; handedOver=true; Log("RGSS 注入桥已加载…")`；成功转交后 finally 不再 Dispose（由宿主 Closed 释放）；
  - 非 0 返回仅 `Log("RGSS 注入初始化返回 " + r)`，由 finally Dispose；Eval/Task 异常由 finally 释放后交外层 `catch (Exception ex) { Log("RGSS 注入不可用：" + ex.Message); }`；注入条件、等待 4000/30000ms、成功日志/行为不变。
- `Closed` 主事件：`_hostClosed = true;` 之后增加 `try { _rgssInject?.Dispose(); } catch { } _rgssInject = null;`（随后仍关闭 overlay/退订 Exited/ReturnToOwnerShell；`_rgssMapTimer/_hwndWatch` 停表保留）。成功转交只会在 Closed 释放；失败/提前返回只在 finally 释放，不重复 Dispose。
- 残余风险：`PollRgssMap` / 某处 Eval 若在 Closed 前捕获了局部 `inject`，Closed Dispose 后这些后台局部调用可能抛异常（按任务不引入新锁/新 timer，依赖既有 try/catch 路径吞掉；未做真机压力）。
### B) TryEmbedAsync host HWND 快照 + await task 异常转 false
- `Task.Run` 前取 `var hostHwnd = host.Hwnd;` 值快照；`Task.Run(() => session.Embed(hostHwnd))`；成功 ModeText 用 `hostHwnd.ToInt64().ToString("X")`（原 `host.Hwnd` 快照，避免 await 后宿主对象变化）。
- `await Task.WhenAny(task, Task.Delay(8s))` 后的 closed/session/host 身份守卫保留；`await task` 改为：
  ```csharp
  bool ok; string msg;
  try { (ok, msg) = await task; }
  catch (Exception ex)
  {
      if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || _host is null || !ReferenceEquals(_host, host)) return false;
      _embedFailed = true;
      Log("嵌入失败：" + ex.Message);
      ModeText.Text = "未能嵌入：" + ex.Message;
      return false;
  }
  ```
  之后保留身份守卫再 Log/写 `_embedFailed`/ModeText/Resize；超时分支文案/正常成功与返回不变；Embed 异步异常不再成为未处理异常。
### C) StartAsync startedSession 身份复核 + 后续使用本地 session
- `_session = session;` 后 `var startedSession = session;`；初始 Log 用 `startedSession.GameHwnd`。
- `await TryEmbedAsync();` 后守卫扩为 `if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;`；`if (startedSession.IsEmbedded) ResizeSessionToHost();`。
- 后续诊断 `startedSession.GameIsDpiUnaware`、`GetParentOf(startedSession.GameHwnd)` 使用 startedSession；自动重排 `await Task.Delay(1200)` 后增加身份守卫并用 `startedSession.ForceRelayout(2)`；自测 hooks（collapse 800/1200/400ms、relayout 700ms、autoTest waitMs 后）亦加 `_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)` 守卫并改用 startedSession 读取 GameHwnd/GameAspect/IsEmbedded，避免并发 Restart 时旧 StartAsync 操作新 session/记录过期诊断。正常启动流程、RGSS 触发条件/时长不变。

## 2. 自检（fresh Debug，隔离数据）
- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-embed-host-exit\build-debug`：**0 错误**。最终（含 RGSS close-during-Eval 两道复审守卫，21:50 重建）`git diff --stat`：仅 `NativeHostWindow.xaml.cs`（**+59/-28**）。
- fresh 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-embed-host-exit\selftest-data-r40`、独立 APPDATA/TEMP）：**1528 / 1528 全部通过**（exit=0；本轮无新断言，沿用 R38 确认门 2 条等）。**最终重建后重跑**日志 `tools\compat-embed-host-exit\evidence\selftest-r40-debug.log`（源 selftest-20261223-215043.log，21:50:43；覆盖首轮 21:24:52 日志；1528/1528 PASS）。

## 3. 真实 warm UTW 库洛正常关宿主回归 r40a（最终 Debug；真实 exe，不复制/无额外备份）
- 最终 Debug：ProductVersion `1.87.55+9558a0b4…`，GTBox.exe SHA256 `EBF1811A…`。启动前确认空档：`prewait=1s GTBox=0 UTW=0`（library 的 WOLF GUI 此时未占用；未与其它真实 GUI 并发；未碰 library 输出/真实库）。
- 目标：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；runner `tools\compat-utw-coldclose\run-utw-coldclose.ps1 -Key utw_kuro -HostExe <本轮Debug> -Tag r40a -CloseAfterEmbedMs 800 -ObserveAfterCloseSec 20 -KeepObserving`；独立 audit data/evidence `utw_kuro-h18745-r40a`。
- 时序/结果：H **PID39356**；UTW **PID37704**（真实路径，PPID=39356）t+0.84s 出现；嵌入检测 t+11.13s（宿主内 `UnrealWindow` 子窗 hwnd 0x1300884，rect 1264×686）；真实 UIA「关闭」宿主 21:27:05.142（host hwnd 0xC90F30）；H 日志 `[21:27:07] INFO 会话进程未响应关闭请求，强制结束进程树 PID=37704`（EndLaunchedProcess 2.5s 宽限后强杀成功；无 fallback/启动失败/自动关闭行，旧路径正常）。
- **gameGone=3746ms / actualGameGone=3727ms/ hostGone=3746ms / mainForegroundMs=3746ms / returnedToMain=True / residualGameProcesses=0 / namedGameProcesses=0 / UTW-only after=0**；20s 观测后 after（21:27:27）：`oldHostWindowsAlive=[]`、`hostVisibleTitles=[]`、主窗 visible=True iconic=False、`mainFg=True`、`fg='GTBox — 游戏翻译工作台'`、H 主进程 PID39356 存活；finally `killedGamePids=[]`、`killedAppPid=39356` 仅关本轮 H。
- 日志 `autoCloseCount=0`（旧路径未触发“宿主自动关闭”持久行，符合预期）；H 日志 `r40a-host.log` 无“启动失败/异常”，嵌入 + 强制结束行正常。证据 `tools\compat-embed-host-exit\evidence\r40a-out.log`、`r40a-host.log`；外部 audit `utw_kuro-h18745-r40a`；收尾无 GTBox/UTW 残留。
- 结论：B/C 正常路径（TryEmbed 成功、StartAsync 正常嵌入与旧关宿主清理）真机无回归；r40a 是正常成功后关宿主，不是 R39 的自动关闭自关路径。
- **版本时点说明（如实）**：r40a 真机跑在 21:26–21:27 的 Debug 上，早于 generic 复审后补的两道 RGSS close-during-Eval 守卫（仅影响 opt-in RGSS 的 Eval 后 continuation，不改变 B/C 正常路径）；按 generic 意见 r40a 真机未重跑，最终重建的验证为隔离 selftest 1528/1528 与编译（最终 diff +59/-28）；最终 build 后无 RGSS/vxace 真机、无新 GUI 回归。

## 4. 未验/风险（如实）
1. **A RGSS 生命周期未真机验证**：需 `vxace` + `GTBOX_RGSS_INJECT=1` opt-in；本轮 warm UTW 为 UE，无 RGSS 注入。`handedOver` try/finally、Closed dispose _rgssInject、以及复审补的 Delay/Eval 后会话/closed 守卫仅代码/编译+既有 selftest；未实测成功转交后的 Closed 释放、Eval 期间关闭（Eval 返回后由 finally Dispose）、Eval 异常、注入前关闭或后台局部 inject 在 Closed dispose 后的调用竞态。
2. **B TryEmbed async 异常 catch 未真机触发**：r40a Embed 成功；异常路径/超时分支未构造；仅代码检查（catch 内身份守卫、Log/ModeText/return false）。
3. **C startedSession 竞态未真机触发**：r40a 未并发 Restart；身份复核与后续 guards 为代码防御；正常启动/嵌入/诊断/自动重排流程真机通过。未对 `ResizeSessionToHost` 内部 `_session` 做额外改动（调用点已守卫）。
4. 本轮未跑 r39 自关路径/其它游戏/引擎；A 相关的 RGSS 旧证据未改。`HandleGameExited` 确认门/持久自动关闭日志/actionBusy/_hwndWatch/EmbedSession/timeout 未改。
5. 清理：`build-debug`、`selftest-data-r40`、`selftest-home-r40`、临时文件已删；仅保留小证据 `evidence\{selftest-r40-debug.log,r40a-out.log,r40a-host.log}` 及 R38/R39 旧证据；无 work 目录/大文件；收尾无本代理 GTBox/UTW 进程。

