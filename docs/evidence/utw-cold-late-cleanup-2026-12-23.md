# Round32：迟到 startTask 清理收口（KillOwnedProcessNow 核验 + lateSettled/lateCleanupPending + PID 复用防护）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `90ce831b`（1.87.47）；任务 task-195。
**结论：最小收口已落地（仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`，+28/-7；`SelfTest.EmbedDisplay.cs` 未改）。** 取消分支的 `startTask.ContinueWith` 改为 `KillOwnedProcessNow(late, lateFt)` 核验，confirmed 才记已结束，未确认写 `lateCleanupPending=1` 交回周期重扫继续；周期循环终止条件改为 `startTask.IsCompleted && lateSettled!=0 && lateCleanupPending==0`；45s 超时分支迟到 ContinueWith 同核验/准确日志。两处 `lateFt` 按 generic must-fix 仅取自 `late.StartTime`（Process 身份/句柄），绝不按 PID 重开取值，防 PID 复用误杀。fresh Debug selftest **1515/1515 全过**；最终构建真实 warm UTW 库洛房间回归 **r32warm2**：`gameGone=4038ms / actual 4020 / hostGone 4038 / mainForeground 4038 / returnedToMain=True`，after/finally 无残留，finally 只关本轮 H。**本轮无真冷复测**（library task197 扫描 E:\Other\Game 与 H:\Game 无未跑 UE Shipping 候选；warm 进程快速返回，迟到 ContinueWith/pending 路径未真机触发）。

## 1. 改动（最终 diff 仅 NativeEmbedSession.cs +28/-7）
### 取消分支（catch OperationCanceledException）
- 新增共享状态 `int lateSettled = 0, lateCleanupPending = 0;`（ContinueWith 与周期 Task.Run closure 共享，Volatile 读/写）。
- `startTask.ContinueWith`：若 `t.Status == RanToCompletion && t.Result is { } late`，先 `latePid = SafePid(late)`；`lateFt` **只取 `late.StartTime.ToUniversalTime().ToFileTimeUtc()`**（取不到保持 0）；调用 `KillOwnedProcessNow(late, lateFt, out lateDetail)`（复用 Round31 `HasActuallyExited` Win32 核验 / `ForceTerminateProcess` 严格创建时间校验，不再直接 `if(!late.HasExited) late.Kill(true)`）。
  - confirmed → `Log.Warn($"启动被取消后启动任务迟到返回：已结束该迟到进程（PID={latePid}；{lateDetail}）")`；
  - 未确认（含 `KillOwnedProcessNow` 异常）→ `Volatile.Write(ref lateCleanupPending, 1)` + `Log.Warn($"…迟到进程未能确认结束（PID={latePid}；{lateDetail}），由周期重扫继续处理")`；
  - `late.Dispose()` 包 try/catch；`finally { Volatile.Write(ref lateSettled, 1); }`（无 late / fault / canceled / null 也 settled=1，pending 保持 0）；外层异常记录 `启动被取消后迟到清理异常`；保留 `TaskScheduler.Default`。
- 周期循环（每 `CancelRescanIntervalMs=1000`，最长 `CancelRescanMaxMs=120000`，`.ConfigureAwait(false)`）：
  ```
  var terminalDone = startTask.IsCompleted
      && Volatile.Read(ref lateSettled) != 0
      && Volatile.Read(ref lateCleanupPending) == 0;
  if (!ShouldContinueCancelCleanup(terminalDone, launchGeneration, Volatile.Read(ref _launchGeneration),
          cancelCleanupSw.ElapsedMilliseconds, CancelRescanMaxMs)) break;
  ```
  即 task 未完成 / task 完成但迟到任务尚未 settled / 迟到清理未确认（pending=1）都继续每秒 `KillNewLaunchedProcess(..., requireSelfParent:true, expectedGeneration)`；pending 先于 settled 写入，loop 下次唤醒必见。`ShouldContinueCancelCleanup` 签名/既有测试未改；立即同步清理与 generation 防快速重开保留。
### 45s 超时分支
- ContinueWith 改用 `latePid` 先取、`lateFt` 只取 `late.StartTime`、`KillOwnedProcessNow(late, lateFt, out lateDetail)`，Dispose 包 try/catch，异常记 `启动任务迟到返回清理异常`；confirmed → `启动任务迟到返回：已结束该迟到进程（PID=…；detail）`；未确认 → `启动任务迟到返回：迟到进程未能确认结束（PID=…；detail）`（不虚报已结束）。保留 `TaskScheduler.Default`。**timeout 分支无周期重扫接力**（per lead 设计；未确认时仅准确日志，本轮未改）。
### 防 PID 复用（generic 审查 must-fix，最终构建已应用）
- 两处迟到 Continuation 的 `lateFt` **只来自 `late.StartTime.ToUniversalTime().ToFileTimeUtc()`**（`late` 自己的 Process 句柄/身份），**不再调用 `GetProcessStartFileTime(latePid)` 按 PID 重开，也不以它为 fallback**；失败保持 0 → `ForceTerminateProcess` 因 `expectedStartFileTime==0` 拒绝（安全）。
- 即使 `late` 已退出后 PID 被复用给无关新进程（`HasActuallyExited` 按 PID 可能看到新进程返回 false），`ForceTerminateProcess` 仍用 handle 身份的 `lateFt` 与新进程创建时间严格比较，不符即跳过→不会误杀无关进程。`HasActuallyExited` 按 PID 只用于退出确认，不参与杀。
- 最终代码行：204-205、234-235（`lateFt` 仅 StartTime）；209、232 两处 ContinueWith `TaskScheduler.Default`。

## 2. 自检（fresh Debug，隔离数据目录）
- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-utw-coldclose\build-debug`，0 错误；最终（含 PID 复用 must-fix）重建后 fresh 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-utw-coldclose\selftest-data-r32`、独立 APPDATA/TEMP）：
  ```
  selftest exit=0
  结果：通过 1515 / 1515  ✔ 全部通过
  ```
  日志 `tools\compat-utw-coldclose\evidence\selftest-r32-debug.log`（最终 14:58:30）。本轮未新增断言（`SelfTest.EmbedDisplay.cs` 未改；基线 1515 保持全 PASS，含 Round31 HasActuallyExited 2 条、CancelRescan 2 条、CREATE_SUSPENDED 等）。PID 复用 must-fix 仅由代码路径/句柄身份取值保证，无专用合成断言（见 §4）。

## 3. 真实 warm UTW 回归（真实 E:\Other\Game，不复制/无额外备份；本轮仅 Debug）
- 目标真实 exe：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；runner `run-utw-coldclose.ps1 -Key utw_kuro`；独立数据/证据 `H:\File\DeepSeek\gtbox-audit-20261223\{data,home,evidence}\utw_kuro-h18745-r32warm|r32warm2`。
- **r32warm**（PID 复用 must-fix 前中间构建；14:55:38，ProductVersion 1.87.47+90ce831b，SHA 7A4F633E…）：UTW PID24760（真实路径，PPID=H13328）t+0.83s 出现；嵌入 t+11.29s（UnrealWindow 子窗 1264×686）；实际 UIA 关闭 14:56:03.156；H 日志 `[14:56:05] INFO 会话进程未响应关闭请求，强制结束进程树 PID=24760`（EndLaunchedProcess 礼貌宽限后 Kill 成功，无 fallback/迟到行）。**gameGone=2985ms / actual=2965 / hostGone=2985 / mainForeground=2985 / returnedToMain=True / observeMs=31072**；UTW-only 571~2985ms 存活（70→69 线程，CPU 140.84→141.97s，WS 1049.6→929.2MB，Responding=True）；after/残余 0；finally `killedGamePids=[]`、`killedAppPid=13328`；目录 44 文件 changed4/removed3（`.sentry-native` 轮换）。
- **r32warm2**（**最终构建 after must-fix**；14:58:57，ProductVersion 1.87.47+90ce831b，SHA 7A4F633E…）：UTW PID2548（真实路径，PPID=H1032）t+0.75s 出现；嵌入 t+10.94s（UnrealWindow 子窗 1264×686）；实际 UIA 关闭 14:59:21.300；H 日志 `[14:59:23] INFO 会话进程未响应关闭请求，强制结束进程树 PID=2548`（无 fallback/迟到行）。**gameGone=4038ms / actual=4020 / hostGone=4038 / mainForeground=4038 / returnedToMain=True / observeMs=20915**；13 样本，UTW-only 555~2893ms（75→71→1 线程，CPU 138.88→140.14s，WS 1625→640MB，Responding=True），after 无 UTW、residualGameProcesses=[]、namedGameProcesses=[]；finally `killedGamePids=[]`、`killedAppPid=1032`；目录 44 文件 changed4/removed3（UTW 自写 `.sentry-native` 轮换，明细 `r32warm2-summary.json`）。收尾无 GTBox/UTW 残留。
- 两轮均 warm（Process.Start 快速返回、进程在关闭前已存在，走 EndLaunchedProcess 2.5s 宽限→Kill(true) 成功，未进入 late ContinueWith/pending 路径）；gameGone 2985 vs 4038ms 为 UTW 退出时间波动，均回主窗残0。运行前均确认无 GTBox/UTW 并发（prewait=0.1s，GTBox=0 UTW=0）。

## 4. 未验/风险（如实）
1. **本轮无真冷验证**：library task197 只读扫描结论（报告 `docs\evidence\cold-candidate-scan-2026-12-23.md`）——E:\Other\Game 与 H:\Game 无未跑过 UE Shipping 候选（仅 UTW 四间：Beginnings 自身 PAK Zlib 崩溃、Deborah R20 已测、库洛/泽恩已跑）；商业 Steam 大型单机候选未验证 DRM/离线/账号且需真实用户数据，未采用。新 `late ContinueWith → KillOwnedProcessNow → pending` 与 `lateSettled` terminalDone 仅代码/编译/selftest 基线覆盖，**未在真机冷态实证**；待下次极冷复现或 lead 决定是否采用 Steam 大型单机谨慎复测。
2. **timeout 分支未确认仅准确日志、不重试**（无周期 loop，per lead/generic 非阻断）；45s 超时迟到进程若也卡创建，不会自动继续清理（不虚报）。
3. **pending=1 后 loop 不回置 0**：即使后续周期重扫清掉幽灵，loop 仍每秒重扫至 120s deadline/generation 变化（安全但多余，后台不卡 UI）；若 120s 内幽灵一直不可终止/迟到任务一直不返回，软 deadline 到点退出，可能残留到自行退出/外部清理（JobObject 未做边界，shortcut 保留）。
4. **PID 复用 must-fix 无专用合成断言**：已代码核对两处 lateFt 只来自 `late.StartTime`（最终行 204-205、234-235；无 `GetProcessStartFileTime(latePid)`），取不到保持 0 ForceTerminate 安全拒绝；未真机制造 PID 复用。
5. `KillOwnedProcessNow` 对 HasExited 假 True 仍直接走 ForceTerminateProcess 单进程（不经 .NET Kill 树杀），非同名后代不在范围；创建卡住态仍可能 win32=5。generation 检查到终止间的微秒 TOCTOU、软 deadline 略延长为 R31 既有非阻断未改；未做 JobObject。
6. 快速重开竞态仍未真机验证；`ShouldContinueCancelCleanup` 签名/既有测试不变，无新增 terminalDone 独立断言。
7. r32warm 是 must-fix 前构建（仅 `lateFt` 取值不同，未走到该分支）；r32warm2 是最终构建；最终后未再跑 GUI，无新测试。

## 5. 证据/清理
- 产品改动仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+28/-7）；未改 SelfTest/其它产品/版本；未 commit/push/Release/签名、未联网、未动 H 真实库/原件/游戏 exe；不复制/无额外备份。
- 证据（小文本）：`tools\compat-utw-coldclose\evidence\{out-r32warm.log,out-r32warm2.log,gtbox-r32warm-final.log,gtbox-r32warm2-final.log,timeline-r32warm*.txt,r32warm*-summary.json,selftest-r32-debug.log}`；外部完整 audit `H:\File\DeepSeek\gtbox-audit-20261223\evidence\utw_kuro-h18745-r32warm|r32warm2`；工具 `summarize_r32.py`。
- 临时 `tools\compat-utw-coldclose\build-debug`、`selftest-data-r32`、`selftest-home-r32` 验证后删除（不提交缓存）；收尾核对无 GTBox/UTW 残留。
