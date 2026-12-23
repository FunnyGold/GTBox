# Round25：极冷启卡创建进程的终止加固（异常/超时日志 + Win32 TerminateProcess fallback）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `f13db53a`（1.87.40，H `1.87.40+eef3b273`）；任务 task-179。
**结论：最小加固完成并保留。** `NativeEmbedSession` 的启动中取消/超时清理不再静默吞掉 `Process.Kill(true)` 的异常/超时：新增共享 `KillOwnedProcessNow`（.NET `Kill(true)` + `WaitForExit(3000)` 记录异常/超时 → 未退则 Win32 `OpenProcess(TERMINATE|SYNCHRONIZE|QUERY_LIMITED)` → `GetProcessTimes` 创建时间严格等于已观察 `currentFt` → `TerminateProcess(h,1)` → `WaitForSingleObject(h,5000)`），立即/延迟/超时清理及 `EndLaunchedProcess` 共用；`CREATE_SUSPENDED` 合成自检覆盖挂起子进程终止与创建时间不符拒绝。真实 `E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe`（直接测真实 exe、未复制/无备份）新构建加载早期关闭 2849ms、warm 嵌入后关闭 967ms，均回主窗、命名残留 0、finally 未兜底。极冷“卡在创建”真机状态本轮未再现（两次真实启动均热启，t≈7.7s 嵌入），该状态由合成挂起测试覆盖，待下次真冷观察日志中是否出现 Win32 fallback 成功记录。

## 1. 改动（仅 2 产品文件，无临时 trace）
### `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+77/-4 左右）
- **`KillNewLaunchedProcess`**：每个通过 `ShouldKillPendingLaunch(...)` 归属判定的候选，不再 `try { p.Kill(true); p.WaitForExit(3000); } catch { }` 静默吞：
  - 读取创建时间优先 `p.StartTime`，失败再 `GetProcessStartFileTime(pid)`（使卡创建态也可拿到 `curFt` 供 Win32 核验）；
  - 调用 `KillOwnedProcessNow(p, curFt, out killDetail)`；成功/失败都 `Log.Warn` 明确结果：`立即/超时清理` 或 `延迟重扫` 的 `已结束（detail）` / `终止失败或超时（detail）`。原有“结束本次仍在创建的进程/延迟重扫子进程”意图 WARN 保留。
  - 立即取消（L229）、45s+迟到超时（L207）、800ms 延迟重扫（L231，`requireSelfParent:true`）**三条路径都走同一函数**，归属判定（快照/PPID/路径）未放宽。
- **新增 `KillOwnedProcessNow(Process p, long expectedStartFileTime, out string detail)`**（internal，供测试）：
  1. `p.HasExited` 为真直接返回 true；读取异常记入 detail。
  2. `p.Kill(true)` + `p.WaitForExit(3000)`：成功返回 true；超时记为 `Process.Kill(true) 后 WaitForExit(3000) 超时未退出`；异常记为 `Process.Kill(true) 异常（类型: 消息）`（不再吞）。
  3. 未退出：`Log.Warn("PID=… <首步失败原因>，尝试 Win32 TerminateProcess fallback（需核验创建时间）")` → `ForceTerminateProcess(p, expectedStartFileTime, out fd)`；成功后 best-effort `p.WaitForExit(1000)`。detail 拼接首步原因与 Win32 结果返回。
- **新增 `ForceTerminateProcess(Process p, long expectedStartFileTime, out string detail)`**（internal）：
  - PID 非法或 `expectedStartFileTime==0`（创建时间未知）→ 记录并跳过（不按 PID 盲杀）；
  - `OpenProcess(PROCESS_TERMINATE | SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, false, pid)`，失败 detail 带 `win32` 错误码；
  - `GetProcessTimes` 取实际创建时间，**严格 `actual == expectedStartFileTime`**，不可读/不符 → detail 写明“PID 可能已被复用，跳过”，返回 false 不终止；
  - `TerminateProcess(h, 1)` → `WaitForSingleObject(h, 5000)`；返回 `wait==0`（WAIT_OBJECT_0），detail 记录 `WaitForSingleObject=0x0/0x102`；`finally CloseHandle`；全程 try/catch 不抛异常。
  - 仅接受调用方已确认归属（`ShouldKillPendingLaunch==true`）的 `Process` 对象，不按名查找、不碰既存/explorer 重启实例。
- **`EndLaunchedProcess`**（`Stop(true)` 与合成自检共用）：宽限 2.5s → 仍未退时记录 `会话进程未响应关闭请求，强制结束进程树 PID=…`，取创建时间（`GetProcessStartFileTime`→fallback `StartTime`）→ `KillOwnedProcessNow`；若 .NET Kill 未完成而 Win32 成功则 `Log.Warn("PID=… .NET Kill(true) 未完成，已用 Win32 fallback：…")`，两者失败 `Log.Warn("强制结束会话进程失败 PID=…：…")`；已退出/宽限期自行退出行为不变（不触碰已退出进程）。
- Win32 声明新增：`TerminateProcess(IntPtr,uint)`、`WaitForSingleObject(IntPtr,uint)`；常量 `PROCESS_TERMINATE=0x0001`、`SYNCHRONIZE=0x00100000`；`GetProcessStartFileTime` 改 `internal` 供自检读取期望创建时间。无新外部依赖。
- `Kill(true)` 仍可能阻塞（未超时无法抢占）→ 本实现保证的是 `WaitForExit(3000)` 有界后走 fallback；`TerminateProcess` 后 `WaitForSingleObject(5000)` 有界。整个过程最坏在清理线程上阻塞约 3s+5s，返回 bool 与日志，不无限等待。

### `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+76 行，新增 4 条断言）
- 新增 `using System.IO; using System.Runtime.InteropServices;`，私有 `STARTUPINFOW`/`PROCESS_INFORMATION`/`CreateProcessW`/`TerminateProcess`/`CloseHandle` 声明与 `StartSuspended(cmd.exe /c exit 0, CREATE_SUSPENDED)` 合成助手（P/Invoke 仅在 App 自测，测试完 `finally` 关闭线程/进程句柄并兜底 TerminateProcess）。
- 新增断言（测试 ⑫）：
  1. `CREATE_SUSPENDED 创建挂起合成子进程（1 线程未运行）` — `pid=19176 threads=1` PASS；
  2. `Win32 fallback 创建时间不符时拒绝终止挂起子进程（防 PID 复用）` — 用 `ft+1` 调用 `ForceTerminateProcess`，返回 false 且未退出（detail：预期 …305 实际 …304，跳过）PASS；
  3. `Win32 fallback 终止挂起子进程并等待退出（TerminateProcess）` — 用真实 `ft` 调用 `ForceTerminateProcess`，`WaitForSingleObject=0x0`，`WaitForExit` 真 PASS（直接覆盖 Win32 OpenProcess/GetProcessTimes/TerminateProcess 路径）；
  4. `KillOwnedProcessNow 终止挂起子进程（.NET Kill(true) 或 Win32 fallback）` — 第二个挂起子进程经包装 helper 结束（本次日志 `Process.Kill(true) 成功`）PASS。
- 既有 6 条关闭清理断言（ShouldEndGame ×2、EndLaunchedProcess 不响应 powershell 被清、exit=7 正常退出不动、延迟重扫/既有进程归属纯函数 ×2）仍全部 PASS。

## 2. 自检结果（fresh Debug，隔离数据目录）
- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -o tools\compat-corrupting-close\build-debug`，0 错误。
- 全量 `--selftest`（独立 `GTBOX_DATA_DIR=tools\compat-corrupting-close\selftest-data-r25`、独立 APPDATA/TEMP；日志归档 `tools\compat-corrupting-close\evidence\selftest-r25-1507pass.log`）：
  ```
  selftest exit=0
  结果：通过 1507 / 1507  ✔ 全部通过
  新增4条：CREATE_SUSPENDED 挂起子进程（pid=19176 threads=1）/ 创建时间不符拒绝（…305 vs …304）/
           Win32 fallback TerminateProcess WaitForSingleObject=0x0 / KillOwnedProcessNow 挂起子进程结束
  ```
  注：本轮本机构建总数为 **1507**（含本轮新增 4 条；上轮本机构建 1503、主代理另一并行构建为 1507，计数随并行源码 +4）。主代理 Rebuild 预计 1511/1511，请以其日志为准。无 FAIL；selftest 收尾无遗留挂起 `cmd.exe`。

## 3. 真机（fresh Debug，直接真实 exe，不复制/不额外备份）
环境：H 安装版 `1.87.40+eef3b273` 只读参照；实测 `tools\compat-corrupting-close\build-debug\GTBox.exe`（源码 HEAD f13db53a + 本补丁）；真实 exe `E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe`（1,450,635,952B，未复制/无备份）；GTBox data/APPDATA/TEMP 隔离于 `H:\File\DeepSeek\gtbox-compat-20261221\library5`。runner `-Key corrupting -GameRoot 'E:\Other\Game\F95Zon\完结'`，`result.json.gameExe` 确认真实路径。日志：`tools\compat-corrupting-close\{out-r25early2.log,out-r25warm.log}` → `evidence\`；`out-r25early.log` 为首轮被其它 GTBox PID11564 占用导致脚本中止的记录（未计入）；等待 GUI 空闲后重跑 r25early2。

| 轮次 | 场景 | 关闭/游戏/时间 | 结果 |
|---|---|---|---|
| **r25early2（新构建，通过）** | 真实 exe；首次见游戏进程（PID6104，真实路径）后 50ms 触发关闭（计划 t+1.34s，实际点击 07:54:39.356） | 游戏 PID6104 t+1.29s 出现；runner `embedded=null`；H 日志 `嵌入宽高比`（session 已建、Embed 已开始）→ `[07:54:41] INFO 会话进程未响应关闭请求，强制结束进程树 PID=6104`（走 EndLaunchedProcess，WM_CLOSE 2.5s 宽限后 .NET Kill(true) 成功，无 fallback 行） | **gameGoneMs=2849 / actualGameGoneMs=2836 / hostGoneMs=2849 / mainForegroundMs=2849 / returnedToMain=True / observeMs=3701**；after 命名残留 0；finally `killedGamePids=[]`；回主窗 `GTBox — 游戏翻译工作台`。 |
| **r25warm（新构建，通过）** | 真实 exe；嵌入检测后 800ms 关闭（游戏 PID11740 t+0.65s；嵌入检测 t+7.71s `Engine` 子窗 1264×696；点击 07:56:09.329） | H 数据日志无强制结束行（WM_CLOSE 礼貌退出） | **gameGoneMs=967 / actual=955 / hostGoneMs=967 / mainForegroundMs=967 / returnedToMain=True / observeMs=1818**；命名残留 0；finally `killedGamePids=[]`。 |

### 未复现/边界（如实）
1. **极冷启卡创建态本轮未在真机重现**：两次真实启动（r25early2/r25warm）进程均在 ~0.65~1.3s 内以可读真实路径出现、约 7.7s 进入游戏窗口；连续运行已热，未再出现 r24early 的 `ExecutablePath=null / 1线程 / CPU0 / WS2.1MB` 卡创建态，因此**没有真实日志证明 Win32 fallback 在卡创建态的进程上被触发并成功**；本轮 fallback 正确性由 `CREATE_SUSPENDED` 合成挂起子进程自检（创建时间核对通过/不符拒绝/ForceTerminateProcess/KillOwnedProcessNow）覆盖，待下次真冷启动观察是否出现 `PID=… Process.Kill(true) …超时未退出，尝试 Win32 TerminateProcess fallback` 及 `已结束（…Win32 TerminateProcess…）` 日志。
2. **Fallback 依赖创建时间可读**：`observed currentFt==0`（`Process.StartTime` 与 `GetProcessStartFileTime` 都读不到）时按安全策略跳过并记日志，不会盲杀；极端卡死若连创建时间都不可读，仍可能残留（原 r24early 状态是否可读未实证）。
3. **Kill(true) 阻塞风险**：若 `p.Kill(true)` 本身无限阻塞（未观察到；r24early 为立即 WARN 后约 3s 才延迟，符合 WaitForExit 3000 超时），同步调用无法抢占；`WaitForExit(3000)` 之后的 Win32 路径有界（WaitForSingleObject 5000）。取消清理在 UI 同步上下文上最坏新增 ~3s+5s 阻塞（宿主已关闭，主窗回前受其影响有限）。
4. 挂起合成测试中 `KillOwnedProcessNow` 的 .NET `Kill(true)` 本身即成功（日志 `Process.Kill(true) 成功`），未制造出“.NET Kill 失败→自动进入 fallback”的集成状态；自动 fallback 分支由 `ForceTerminateProcess` 直接自检及代码路径（KillOwnedProcessNow 内 `if (WaitForExit(3000)==false/异常) Log.Warn + ForceTerminateProcess`）保证。`Process.Kill(true)` 对已挂起/卡创建进程的异常类型仍未观察到真机样例。
5. 未做：其它引擎回归、H 安装版真机、800ms explorer 竞态真机、延迟重扫时 Win32 fallback 的真机触发。`CleanupOwnedRemaining`（Stop(true) 末尾账本清理）与 late `Process.Start` continuation 的普通 `Kill(true)` 未改（本次范围仅新增共享终止 helper 的立即/延迟/超时及 EndLaunchedProcess 路径）。

## 4. 文件/清理
- 产品改动仅：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（`git diff --stat`：+153/-4）。未改其它引擎/版本、H 真实库/原件、未 commit/push/Release/签名、未联网；真实游戏 exe 只被启动测试，未修改（未复制/无备份）。
- 证据：`tools\compat-corrupting-close\evidence\{out-r25early2.log,out-r25warm.log,selftest-r25-1507pass.log}`（及首轮 aborted `out-r25early.log`、历史 r24 证据）；外部 `library5\{evidence,data,home}\corrupting-h18737-{r25early,r25early2,r25warm}`。
- 临时 `tools\compat-corrupting-close\build-debug`、`selftest-data-r25`、`selftest-home-r25` 验证后删除（不提交缓存；旧已跟踪 `selftest-data` 未动）；无本轮遗留 GTBox/Corrupting/cmd.exe 进程。
