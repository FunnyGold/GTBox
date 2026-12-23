# Round33：timeout 迟到清理补齐（Volatile lateSettled/pending + 周期重扫接力 + IsLaunchCleanupTerminal）

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `dce582d8`（1.87.48）；任务 task-198。
**结论：最小收口已落地并保留（`NativeEmbedSession.cs` + `SelfTest.EmbedDisplay.cs` 两文件；SelfTest +1 断言）。** 45s 超时分支现在与取消分支共用同一迟到清理接力模式：局部 Volatile `lateSettled/lateCleanupPending` + `KillOwnedProcessNow(late, lateFt)` 核验（lateFt 仍**只取 `late.StartTime`**，防 PID 复用）+ 立即清理后 `Task.Run` 每 1000ms 周期重扫最长 120s；新纯静态 `IsLaunchCleanupTerminal(startCompleted, lateSettled, latePending)` 统一取消/超时循环终点。fresh Debug **selftest 1516/1516 全过**（1515+1 新断言 PASS）；最终构建真实 warm UTW 库洛房间 **r33warm**：`gameGone=2975ms / actual 2958 / hostGone 2975 / mainForeground 2975 / returnedToMain=True`，after/finally 无残留，finally 只关本轮 H。**timeout 分支本身的周期重扫/未确认 pending 路径无真冷实机触发，仅编译+纯判定断言+warm cancel 回归覆盖；不夸大。**

## 1. 最终改动
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（41 行改动，约 +35/-6）：
  1. 新增 `internal static bool IsLaunchCleanupTerminal(bool startCompleted, bool lateSettled, bool latePending) => startCompleted && lateSettled && !latePending;`（与 `ShouldContinueCancelCleanup` 相邻；注释说明任一不满足由周期重扫继续，直到 120s 软 deadline/新 generation）。
  2. **timeout 分支（45s+迟到吸收后 proc 仍 null）**：`int lateSettled = 0, lateCleanupPending = 0;`；`startTask.ContinueWith` 改为与取消同模式：`latePid` 先取；`lateFt` **只取 `late.StartTime.ToUniversalTime().ToFileTimeUtc()`**（失败 0，不按 PID 重开）；`KillOwnedProcessNow(late, lateFt, out lateDetail)`；Dispose try/catch；confirmed → WARN `启动任务迟到返回：已结束该迟到进程（PID=…；detail）`；false/异常 → `Volatile.Write(ref lateCleanupPending,1)` + WARN `启动任务迟到返回：迟到进程未能确认结束（PID=…；detail），由周期重扫继续处理`；外层异常 WARN `启动任务迟到返回清理异常`；`finally { Volatile.Write(ref lateSettled,1); }`（无 late/fault 也 settled）；保留 `TaskScheduler.Default`。
  3. timeout 立即 `KillNewLaunchedProcess(..., expectedGeneration)` 后，新增 `Task.Run` 周期循环（`timeoutCleanupSw`、`await Task.Delay(CancelRescanIntervalMs).ConfigureAwait(false)` 1000ms、最长 `CancelRescanMaxMs=120000`）：`terminalDone = IsLaunchCleanupTerminal(startTask.IsCompleted, Volatile.Read(lateSettled)!=0, Volatile.Read(lateCleanupPending)!=0)` → `ShouldContinueCancelCleanup(terminalDone, launchGeneration, Volatile.Read(ref _launchGeneration), elapsed, CancelRescanMaxMs)`；每次 `KillNewLaunchedProcess(game, exeName, snapshot, requireSelfParent:true, expectedGeneration: launchGeneration)`（只 PPID==本 GTBox、快照外/证明新建）；异常仅 WARN `取消/超时清理周期重扫异常`/`…循环结束异常`；随后仍抛出原 `TimeoutException`。
  4. 取消分支循环改用 `IsLaunchCleanupTerminal(...)` 计算 terminalDone（逻辑等价），日志前缀统一为“取消/超时清理周期重扫异常/循环结束异常”；其余保留。
  5. **未改**：`ShouldKillPendingLaunch` 归属、`HasActuallyExited`、`ForceTerminateProcess` 严格创建时间、`KillOwnedProcessNow`、`lateFt` 仅 `late.StartTime` 防 PID 复用、PIDs first、TaskScheduler.Default、generation 递增在 TryAdoptRunning 前、`CancelRescanIntervalMs=1000`/`CancelRescanMaxMs=120000`、JobObject shortcut。pending=1 仍按设计持续每秒重扫到 120s/新 generation（可接受，注释保留）。
- `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+9 行，1 条新断言）：
  - `关闭清理：取消/超时迟到清理终点仅当 startTask 完成且 lateSettled 且无 pending 时为 true`：覆盖 6 组合——`(true,true,false)` 为 true；`(false,true,false)`、`(true,false,false)`、`(true,true,true)`、`(false,false,true)`、`(true,false,true)` 均 false。

## 2. 自检（fresh Debug，隔离数据目录）
- 构建 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-utw-coldclose\build-debug` 0 错误；fresh 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-utw-coldclose\selftest-data-r33`、独立 APPDATA/TEMP）：
  ```
  selftest exit=0
  结果：通过 1516 / 1516  ✔ 全部通过
  [PASS] 关闭清理：取消/超时迟到清理终点仅当 startTask 完成且 lateSettled 且无 pending 时为 true — ok
  ```
  日志 `tools\compat-utw-coldclose\evidence\selftest-r33-debug.log`（final 15:22:11）。既有 HasActuallyExited 2 条、CancelRescan 2 条、CREATE_SUSPENDED 等全部保持 PASS。

## 3. 真实 warm UTW 回归（fresh Debug；真实 E:\Other\Game 不复制/无额外备份）
- 目标：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；runner `run-utw-coldclose.ps1 -Key utw_kuro -HostExe <fresh Debug> -GameRoot …\Binaries\Win64 -DirAuditRoot <房间根> -Tag r33warm -CloseAfterEmbedMs 800 -ObserveAfterCloseSec 20 -KeepObserving`。运行前无 GTBox/UTW 并发（prewait=0.1s，GTBox=0 UTW=0）。
- **r33warm**（最终构建；15:22:36 验收 Debug `ProductVersion=1.87.48+dce582d8…`，SHA256 `EF03DA95…`；H PID18760）：
  - UTW PID10352（真实路径，PPID=18760）t+0.80s 出现；`UnrealWindow` 子窗检测嵌入 t+8.74s（client 1264×686，真实路径）；真实 UIA 关闭 15:22:59.686（host-UIA-关闭 0xCC0BA8 sent=True）；H 数据日志 `[15:23:02] INFO 会话进程未响应关闭请求，强制结束进程树 PID=10352`（EndLaunchedProcess 2.5s 宽限后 Kill(true) 成功；无 fallback/迟到/pending 行，warm 未进入迟到 ContinueWith）。
  - 关闭指标：**gameGoneMs=2975 / actualGameGoneMs=2958 / hostGoneMs=2975 / mainForegroundMs=2975 / returnedToMain=True / observeMs=21376**；13 个样本（20s 观测），UTW-only 样本 ms=655（74线程/CPU133.42s/WS1211.6MB/Responding=True）、1810（70线程/CPU134.42s/WS1127.6MB/True）、2975（已取不到线程/CPU/WS，进程退场中），4719ms 起 `[]`；nonMainFgSamples=2（655/1810ms 关闭过渡中主窗未置前，2975ms 起恢复并保持前台至观测结束）；hostDeadSamples=0；after（15:23:22）`utwProcesses` 无、`residualGameProcesses=[]`、`namedGameProcesses=[]`；finally `killedGamePids=[]`、`killedAppPid=18760`（仅关本轮 H）。
  - 目录审计：before 44 / after 44，changed4 / removed3，全为 UTW 自写 `.sentry-native` 轮换（修改 `settings.dat`；新增 `ac6ec32d-…run\{__sentry-breadcrumb1,__sentry-breadcrumb2,__sentry-event}`；移除旧 run 文件；明细 `r33warm-summary.json`）。收尾无 GTBox/UTW 残留进程；游戏 exe/pak 未被 GTBox 改（不复制/无备份）。
- 观察：本轮 warm 关闭 2975ms（与 Round32 r32warm 2985 接近、r32warm2 4038 为 UTW 自身退场波动）；取消路径无回归。

## 4. 未验/风险（如实）
1. **timeout 分支（45s+迟到吸收仍 null）的 pending/周期重扫路径未真机触发**：warm UTW 快速返回走了 EndLaunchedProcess 路径；当前无未跑 UE Shipping 冷候选（library task197 只读扫描：E:\Other\Game 与 H:\Game 无未跑 UE；仅 UTW 四间均已测/自身 PAK 损坏；Steam 大型单机未验证 DRM/离线且本轮不运行）。timeout 改动仅有编译+IsLaunchCleanupTerminal 单测+取消循环同模式 warm 回归覆盖；需下次极冷（Process.Start ≥65s 未返回）或后续专门夹具验证。`cancel` 的 pending 路径同样仅由既有 warm cancel/代码覆盖，不是本轮新冷证。
2. **pending=1 不自动回 0**：即使循环后来自行清掉幽灵，仍每秒重扫到 120s 软 deadline 或新 generation（安全冗余枚举，后台不卡 UI）；120s 内幽灵一直不可终止或迟到任务永不返回，deadline 到点后可能残留至自行退出/外部清理（JobObject 未做 shortcut 保留）。
3. **软 deadline 略超**：每次 Kill 可能阻塞 3s+5s/候选，最后迭代可能超过 120s；威胁仅后台 Task，不阻塞 UI。
4. **PID 复用防护未变且无专用合成断言**：两处 lateFt 仍只取 `late.StartTime`（不按 PID 重开）；取不到=0→ForceTerminate 拒绝；HasActuallyExited 按 PID 仅确认退出。未真机制造 PID 复用。
5. **timeout 与 cancel 仍共享局部独立状态**（无全局去重）；若极端下 timeout 抛出后用户又很快重新启动同 exe，旧 timeout 循环在下一 tick 看到 generation 变化退出（与 cancel 同 gen 防误杀）；瞬态 TOCTOU/软 deadline 为 R31/R32 非阻断未改。
6. 未做其它引擎/H 安装版回归、未做 JobObject、未运行 Steam/商用候选；不改其它范围/版本/未 commit/push/Release/签名/未联网/未动 H 真实库/原件/游戏 exe。

## 5. 证据/清理
- 修改：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（最终 `git diff --stat` 2 文件 +44/-6 左右，以 git 为准）。未改其它产品/版本。
- 证据（tools 小文本）：`tools\compat-utw-coldclose\evidence\{out-r33warm.log,gtbox-r33warm-final.log,timeline-r33warm.txt,r33warm-summary.json,selftest-r33-debug.log}` 及 round30–32 既有证据；外部完整 audit `H:\File\DeepSeek\gtbox-audit-20261223\evidence\utw_kuro-h18745-r33warm`；生成工具 `summarize_r33.py`。
- 临时 `tools\compat-utw-coldclose\build-debug`、`selftest-data-r33`、`selftest-home-r33` 验证后删除（不提交缓存）；收尾无 GTBox/UTW 残留。
