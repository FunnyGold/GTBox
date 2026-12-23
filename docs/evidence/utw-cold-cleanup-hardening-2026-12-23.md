# Round31：UTW 极冷取消清理 P1 加固（launch generation + 周期重扫 + HasActuallyExited Win32 核验）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `a81d6aee`（1.87.46，H `1.87.46+10e33eab` 只读）；任务 task-193。
**结论：采纳，最终保留 NativeEmbedSession + SelfTest.EmbedDisplay 两文件改动（+117/-8）。** 做了三类最小加固：①launch generation 在 `StartAsync` 的 adopt 判断前递增，取消后的周期重扫遇新启动/adopt 立即停止，防快速重开同 exe 误杀；②取消后由一次性 800ms 延迟重扫改为约 1s 周期重扫（最长 120s，`startTask.IsCompleted`/generation 变化/到期退出，`requireSelfParent:true` 不变）；③迟到 ContinueWith 先取 PID 再 Kill/Dispose；并按 lead/generic 审查追加 `HasActuallyExited`（仅当 `p.HasExited` 为真才做 Win32 核验，绝不单独信任 HasExited）。最终 fresh Debug **selftest 1515/1515 全过**（4 条新断言 PASS）。真实未跑 UTW 泽恩房间极冷 r31zein：极冷重现并确认 **pre-HasActuallyExited 构建**下周期重扫因 `HasExited` 假 True 只刷“已结束（已退出）”而不实际清除，幽灵 PID 仍约 20s/29s 两段，最终 close+50.9s 清零、主窗 533ms 回前、残留 0；**post-fix 构建**仅能再做 warm/进程已出现关闭回归（r31zein2：gameGone 1594ms / hostGone 555ms / mainFg 556ms、残0、目录未改），未在真机再次进入极冷幽灵态；`HasActuallyExited` 修复由冷前根因证据+自测覆盖，真机冷态留待下次复现确认，不夸大。

## 1. 最终改动（仅 2 文件）
### `src\GTBox.Core\Runtime\NativeEmbedSession.cs`
1. **launch generation**：`private static long _launchGeneration;` + `Interlocked.Increment` 位于 `StartAsync` 文件存在检查之后、**`TryAdoptRunning` 之前**（最终行 81）。因此 adopt / 日区 locale / 普通启动都会递增；adopt 分支忽略该局部值，但旧取消循环在下一次检查到 generation 变化即停止，不会误杀新会话接管的旧窗口进程（generic 审查的 must-fix）。递增处注释与静态字段注释均说明“每次真实启动递增（adopt 除外）”。删未使用的 LaunchGeneration 属性。
2. **取消后周期重扫**：保留立即同步 `KillNewLaunchedProcess(game, exeName, snapshot, expectedGeneration: launchGeneration)`；随后 `Task.Run` 循环每 `CancelRescanIntervalMs=1000` 调 `KillNewLaunchedProcess(..., requireSelfParent:true, expectedGeneration: launchGeneration)`，最长 `CancelRescanMaxMs=120000`（均为静态常量）。循环内 `await Task.Delay(...).ConfigureAwait(false)` + try/catch 记录 `取消清理周期重扫异常`，不外抛。
3. **纯判定** `internal static bool ShouldContinueCancelCleanup(bool startCompleted, long expectedGeneration, long currentGeneration, long elapsedMs, long maxMs)`：`!startCompleted && expectedGeneration>0 && expected==current && elapsedMs>=0 && elapsedMs<maxMs`；正常继续、startCompleted、新 generation、到 deadline、非法 gen/elapsed 边界见自测。
4. **generation 防误杀二次检查**：`KillNewLaunchedProcess(..., long expectedGeneration = 0)`；每个候选前与调用 `KillOwnedProcessNow` 前若 `expectedGeneration!=0 && Volatile.Read(ref _launchGeneration)!=expectedGeneration` 即 `break` 并 WARN `取消清理：已有新的启动会话（launch generation 变化），停止旧 generation 清理`；立即/超时/周期路径都传入本次 `launchGeneration`。`requireSelfParent`、`ShouldKillPendingLaunch`、快照/创建时间归属、exe 名/路径判定未改；仍不按名批量清既有/explorer 实例。
5. **迟到 ContinueWith**（明确超时路径与原取消路径两处）：在 Kill/Dispose 前 `var latePid = SafePid(late);`，日志改为 `PID=latePid`（不再 Dispose 后取成 -1）；两处 ContinueWith 均保留/恢复 `TaskScheduler.Default`（最终行 209、232），避免有同步上下文时把 Kill/Wait3s 放 UI 调度器。周期重扫 `Task.Run` 自身 `ConfigureAwait(false)`。
6. **`HasActuallyExited(Process p, out string detail)`**（lead/generic 审查追加，internal）：
   - 仅当 `p.HasExited==true` 才继续 Win32 核验；`false` → detail `HasExited=False（仍在运行）` 返回 false；读 HasExited 异常→false。
   - `OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, false, pid)`：handle=0 且 `win32=87`（ERROR_INVALID_PARAMETER，进程已不存在）→ true；其它错误（含 5 Access Denied）→ false 无法确认。
   - handle 成功：`WaitForSingleObject(h,0)==0`（WAIT_OBJECT_0）→ true；`0x102`(WAIT_TIMEOUT) → false；其它 → false；finally CloseHandle。
7. **`KillOwnedProcessNow`**：入口不再 `if (p.HasExited) return true "已退出"`；改为若 HasExited 真先调 `HasActuallyExited`：确认已退出才 return true `已退出（Win32核验：…）`；**未确认时记 WARN `PID=… HasExited=True 但未确认退出（…），改走 Win32 TerminateProcess fallback`**。注：为防 .NET `WaitForExit` 基于同一假 HasExited 立即返回假成功，此分支跳过 .NET `Kill(true)/WaitForExit`，直接走创建时间严格校验的 `ForceTerminateProcess`（若创建时间不可读/不符仍跳过不误杀）。普通 HasExited=False 路径保持原 `Kill(true)+WaitForExit(3000)`→超时/异常→`ForceTerminateProcess` fallback。
8. **shortcut 注释**：不做 JobObject / CreateProcess(SUSPENDED) 生命周期改造；win32=5 的创建卡住态可能仍等到迟到 startTask 返回/自行完成创建后才能终止；升级条件写明（Process.Start 长期不返回且幽灵不退出/影响再次启动）。`ForceTerminateProcess` 创建时间严格校验未变。
### `src\GTBox.App\SelfTest.EmbedDisplay.cs`（新增 4 条断言）
- `取消周期重扫仅在 startTask 未完成、generation 未变且未到 deadline 时继续`（含 false: startCompleted / gen 7≠8 / elapsed 120000 / 120001）。
- `取消周期重扫在到 deadline、非法 generation 或非法 elapsed 时停止`（0/负 gen、elapsed=-1、maxMs=0）。
- `已正常退出的合成子进程 HasActuallyExited 为 true（Win32核验）`：复用既有 `cmd.exe /c exit 7`，结果 `Win32 WaitForSingleObject(0)=WAIT_OBJECT_0→确认已退出`。
- `仍挂起运行的合成子进程 HasActuallyExited 为 false`：复用既有 `CREATE_SUSPENDED` 子进程（未新增复杂夹具），结果 `HasExited=False（仍在运行）`。
原有关闭清理断言（ShouldEndGame ×2、EndLaunchedProcess 不响应 powershell/exit7、ShouldKillPendingLaunch ×2、CREATE_SUSPENDED ×4）保持 PASS。

## 2. 自检（fresh Debug，隔离 GTBOX_DATA_DIR/APPDATA/TEMP）
- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-utw-coldclose\build-debug`，0 错误；最终（含 adopt 前置递增、HasActuallyExited、TaskScheduler/注释小修）在 `2026-12-23 14:32` 重建后 fresh 隔离目录 `tools\compat-utw-coldclose\selftest-data-r31` 运行 `--selftest`：
  ```
  selftest exit=0
  结果：通过 1515 / 1515  ✔ 全部通过
  [PASS] 关闭清理：取消周期重扫仅在 startTask 未完成、generation 未变且未到 deadline 时继续 — ok
  [PASS] 关闭清理：取消周期重扫在到 deadline、非法 generation 或非法 elapsed 时停止 — ok
  [PASS] 关闭清理：已正常退出的合成子进程 HasActuallyExited 为 true（Win32核验）— Win32 WaitForSingleObject(0)=WAIT_OBJECT_0→确认已退出
  [PASS] 关闭清理：仍挂起运行的合成子进程 HasActuallyExited 为 false — HasExited=False（仍在运行）
  ```
  日志归档 `tools\compat-utw-coldclose\evidence\selftest-r31-debug.log`。注：本轮本机构建总数 1515；lead 之前并行构建基线 1515（可能含另一并行+4项），以其 Rebuild 日志为准。曾有一版编译错误（`Task.Run(async …, TaskScheduler.Default)` 重载不匹配），已改回 `Task.Run` 无 scheduler，恢复 Cancel ContinueWith 的 `TaskScheduler.Default` 后 0 错误。

## 3. 真机：真实 `E:\Other\Game\魔女的侵袭\泽恩的房间\...\UTW_Gothic-Win64-Shipping.exe`（直接真实，不复制/无备份；H运行用本轮 fresh Debug）
- 静态确认：真实路径存在，137,013,248B，mtime 2026-05-14；目录含 Engine、UTW_Gothic（Binaries/Content/Plugins/.sentry-native 旧 run 目录）、UTW_Gothic.exe 包装器未用、(免责声明).txt、Manifest 等。未跑过的新样本，未清缓存/未编辑游戏；独立数据在 `H:\File\DeepSeek\gtbox-audit-20261223\{data,home,evidence}\utw_zein-h18745-r31zein|r31zein2`；runner 仍为 `tools\compat-utw-coldclose\run-utw-coldclose.ps1`（新加 `utw_zein` 样本键；-HostExe 指向 fresh Debug）。

### 3.1 r31zein（**pre-HasActuallyExited 构建**：已含 adopt 前 generation+周期重扫+迟到PID；ProductVersion 1.87.46+a81d6aee，SHA256 D7737BE7…开头）
- 14:19:57 启动 Debug H PID21732；14:20:04.316 UIA「注入运行」；宿主 t+0.69s 出现 `GTBox · UTW Zein Room (Unreal Shipping)`；14:20:15.295 到达 t+10.42 关闭计划；**关闭前快照 `04-before-close.processes.json` 只有 GTBox.exe#21732、无 UTW**；**真实 UIA 关闭动作 14:20:16.527**（host-UIA-关闭 0x1700B6C sent=True；`隔离游戏进程=`空）。
- **H 日志原文（完整 82 行，节选；`evidence\gtbox-r31zein-final.log`）**：
  ```
  [14:20:16] WARN 启动中取消/超时：结束本次仍在创建的进程 PID=23120
  [14:20:19] WARN PID=23120 Process.Kill(true) 后 WaitForExit(3000) 超时未退出，尝试 Win32 TerminateProcess fallback（需核验创建时间）
  [14:20:19] WARN 立即/超时清理：PID=23120 终止失败或超时（Process.Kill(true) 后 WaitForExit(3000) 超时未退出；TerminateProcess 失败（win32=5））
  [14:20:20] WARN 启动中取消/超时（延迟重扫）：结束仍归属本次启动的子进程 PID=23120（父 PID=21732）
  [14:20:20] WARN 延迟重扫：PID=23120 已结束（已退出）
  …(每秒重复同类“已结束（已退出）”，PID=23120 共14次，PID=6572 共23次)…
  [14:20:39] WARN 延迟重扫：PID=6572 终止失败或超时（Process.Kill(true) 后 WaitForExit(3000) 超时未退出；TerminateProcess 失败（win32=5））
  …(继续每秒“PID=6572 已结束（已退出）”，至 H 日志最后一行 14:21:05)…
  ```
  **关键问题实证**：周期循环已按预期运行（日志有正确 PID、每秒重扫），但 `KillOwnedProcessNow` 入口 `p.HasExited` 对这些卡创建幽灵 Process 对象交替出现**假 True**：多数轮次直接返回“已退出（已退出）”而不实际执行 Kill/fallback；只有部分轮次（如14:20:39）真正走到 Kill(true)+Win32 fallback 并报 win32=5。因此周期重扫在 pre-HasActuallyExited 构建下**没有更早清除幽灵**，且日志“已结束（已退出）”具误导性。
- **CIM UTW-only 进程时间线**（`evidence\r31zein-summary.json`，从 result.json 按 Name 重算）：
  | close 后毫秒 | UTW 幽灵进程 | 属性 |
  |---|---|---|
  | **533 ~ 19,? ms**（最后观测存活到 20,010ms 前） | **PID 23120** | PPID=21732（本 H）；name UTW_Gothic-Win64-Shipping.exe；path=null；1 线程/CPU0/WS2.1MB/Responding=True；cmd 为真实 exe 路径 |
  | **20,882 ~ 50,? ms** | **PID 6572** | PPID=21732；path=null；1 线程/CPU0/WS2.1MB/Responding=True；cmd 为真实 exe 路径（尾随空格） |
  | **50,856 ms 起至观测 135.882s 结束** | 无 | 87 样本全部 mainIsForeground=True、hostProcAlive=True；after（14:22:32）无 UTW/无 residualGameProcesses/namedGameProcesses/oldHostWindowsAlive；finally killedGamePids=[]、killedAppPid=21732；目录 57 文件改动0/移除0。 |
  - 关闭字段：actionAt 14:20:16.526；`hostGoneMs=533`、`mainForegroundMs=533`、`returnedToMain=True`、`observeMs=135882`；`gameGoneMs=531` 是按可读 ExecutablePath 的假早值，`actualGameGoneMs=20010` 只是按 exe 名检测到首幽灵消失/第二幽灵尚未出现间的间隙，**真实最后 UTW 在 close+50,856ms 才消失**（须以 UTW-only 采样为准）。
  - 注：pre-fix H 日志未出现“启动被取消后启动任务迟到返回”行；周期日志停在 14:21:05（约 close+48.5s）。PID6572 消失时刻 close+50.856s 与 startTask 完成/创建流程推进时间接近，无法仅靠该日志确定是 late continuation 还是系统回收；最终事实为 close+50.9s 后无 UTW、无残留。故 r31zein **验证了 Round30 P1 的真实重现与 pre-HasActuallyExited 周期循环假 True 根因**，也证明仅加周期重扫不够，必须有 HasActuallyExited 修复。

### 3.2 r31zein2（**post-HasActuallyExited 构建**；含 adopt 前置/周期重扫/HasActuallyExited，尚未含最终两句小修 TaskScheduler/注释——那两句不改变此路径行为；SHA 同、14:27 构建）
- 第二次运行泽恩房间已非极冷：UTW PID5172（真实路径，PPID=H PID8804）于 **t+0.77s** 出现，t+8.76 关闭计划，真实 UIA 关闭 **14:27:57.840**（关闭时进程已存在、窗口尚未出现；`embedded=null`）。
- H 日志（`evidence\gtbox-r31zein2-final.log`，仅3行）：
  ```
  [14:27:47] INFO  [接管检查] … 未命中 UTW_Gothic-Win64-Shipping.exe
  [14:27:47] INFO  [启动器追踪] 启动前快照…游戏根目录 0 个…
  [14:27:58] INFO  [启动器追踪] 启动失败，结束会话目标进程树 PID=5172
  ```
  → 本次是取消后 `CleanupOwnedForFailure(state, proc)` 路径（proc 已获取）直接清理 PID5172，未进入卡创建幽灵/HasActuallyExited 假 True 场景。
- UTW-only 采样（`r31zein2-summary.json`）：PID5172 在 close+556ms 仍可见（真实路径；此时 Get-Process 已取不到 CPU/线程，正退出），close+1601ms 起 `[]`；84 样本 nonMainFg=0、hostDead=0；after（14:30:15）无 UTW/无 residual；finally killedGamePids=[]、killedAppPid=8804；目录 57 文件改动0/移除0。
- 关闭指标：**gameGoneMs=1594、actualGameGoneMs=1575、hostGoneMs=555、mainForegroundMs=556、returnedToMain=True、observeMs=135736**。主窗 556ms 回前并全程前台、残0。
  - **边界（不夸大）**：r31zein2 是热启/进程已出现后的取消回归，**未再次触发极冷幽灵态**，因此 `HasActuallyExited` 对“HasExited=True 但实际 WAIT_TIMEOUT/仍存活”的真机冷态行为仍为**待下次真冷确认**；本轮对其覆盖=2 条自测（正常退出 true、挂起运行 false）+代码路径+pre-fix 根因证据。

## 4. generic 审查与剩余风险/未验
- 已处理：adopt 前 generation 递增（must-fix，已提前到 `TryAdoptRunning` 前，覆盖 adopt/locale/普通；删未用属性）；取消 ContinueWith `TaskScheduler.Default` 恢复；静态字段注释修正；`HasActuallyExited` 按 lead 规格实现并加 2 条自测；迟到 PID 先取已落地。
- 未处理/边界（非阻断，generic 审查意见同步）：
  1. `HasActuallyExited` 按 PID 重新 OpenProcess，极端 PID 复用时可能 false→`ForceTerminateProcess` 创建时间不符跳过（不误杀但会日志记终止失败）；仅用于“HasExited=True 待确认”小窗。
  2. 自测未覆盖核心 stale `HasExited=True + WAIT_TIMEOUT(0x102)` 组合（需注入假 Process，未新增复杂夹具）；依赖下次真机极冷确认。
  3. 当 HasExited 假 True 时跳过 .NET `Kill(true)` 树杀，仅 `ForceTerminateProcess` 杀该 PID；同名其他子进程由周期循环逐个扫，非同名后代不在本轮范围。`ForceTerminateProcess` 对创建卡住态仍可能 win32=5（本轮 pre-fix 日志已见），此时周期循环会每秒重试并记录失败（不再假称已退出），直到进程可终止/startTask 完成/120s 软 deadline。
  4. generation 二次检查与 `KillOwnedProcessNow` 之间仍有微秒级 TOCTOU（generic 标注非阻断未改）；120s 为软 deadline，每轮 Kill 可阻塞 3s+5s/候选，最后迭代可能略超；后台任务不卡 UI。并发第二个 host 启动会使旧 generation 循环立即保守停止（防误杀优先，可能漏清旧幽灵）。
  5. 快速重开同 exe → 新 generation：仅纯函数断言覆盖 `generation 7≠8` 停止；未真机验证快速重开（本轮真机窗口紧凑，未做）。未做 JobObject（已写 shortcut 注释）。
  6. 未做其它引擎/H安装版回归；selftest 只在本轮 Debug 隔离运行；r31zein2 之后两句小修（Cancel ContinueWith TaskScheduler.Default、注释）已重建并最终 selftest 1515/1515，但未再跑 GUI（该两句不改变 warm/取消 proc 已获取路径行为）。

## 5. 证据/清理
- 修改文件仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（`git diff --stat` +117/-8）。未改其它产品/版本、未 commit/push/Release/签名、未联网、未动 H 真实库/原件/游戏 exe；不复制、不额外备份。
- 证据（tools 小文本）：`tools\compat-utw-coldclose\evidence\{out-r31zein.log,out-r31zein2.log,gtbox-r31zein-final.log,gtbox-r31zein2-final.log,timeline-r31zein.txt,timeline-r31zein2.txt,r31zein-summary.json,r31zein2-summary.json,selftest-r31-debug.log}`，以及 Round30 r30a/r30b 既有证据；外部完整 audit `H:\File\DeepSeek\gtbox-audit-20261223\evidence\utw_zein-h18745-r31zein|r31zein2`。
- 临时 `tools\compat-utw-coldclose\build-debug`、`selftest-data-r31`、`selftest-home-r31` 验证后删除（不提交缓存）；收尾核对无 GTBox/UTW 残留。
