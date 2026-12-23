# UTW 超时分支迟到清理接力 — Round33 独立只读审查（2026-12-23）

- **审查对象**：工作根 `H:\File\DeepSeek\GTBox` HEAD `dce582d8`；chona Round33 未提交工作树 diff（审查快照 **2026-12-23 15:22**）：`src\GTBox.Core\Runtime\NativeEmbedSession.cs` **+41/-6**、`src\GTBox.App\SelfTest.EmbedDisplay.cs` **+9**（新增 `IsLaunchCleanupTerminal` 1 条断言）；untracked `tools\compat-utw-coldclose\build-debug/`、`selftest-data-r33/` 为 chona 构建/自测草稿，不在产品审查范围。
- **权限/方法**：只读静态审查；**未编译、未运行 GUI/游戏/Selftest、未改产品/脚本**；唯一写入本报告。对照 Round32 报告 `docs\evidence\utw-cold-late-cleanup-2026-12-23.md`、上轮审查 `utw-cold-late-cleanup-review-2026-12-23.md`、HEAD 中 StartAsync/ContinueWith/KillNewLaunchedProcess/KillOwnedProcessNow/HasActuallyExited/ForceTerminateProcess/ShouldContinueCancelCleanup 全链。
- **变更范围**：timeout（45s+吸收窗口无 proc）分支补齐与 cancel 相同的 `lateSettled/lateCleanupPending`（Volatile）+ 周期 1s/最长 120s 重扫接力；抽取 `IsLaunchCleanupTerminal(startCompleted, lateSettled, latePending)` 统一两分支 `terminalDone`；timeout ContinueWith 同样 `KillOwnedProcessNow(late, lateFt)` 核验、confirmed/未确认准确日志、finally `settled=1`、pending 写先于 settled；`lateFt` 两处仍只取 `late.StartTime`（无按 PID 回退）。无新 must-fix。

## What this change does（这次改动做什么）

此前只有取消分支对迟到 startTask 未确认清理做 pending→周期重扫接力，45s 超时分支只记准确日志不重试。本次给 timeout 分支也加闭包 `lateSettled/lateCleanupPending`：迟到 ContinueWith 核验 `KillOwnedProcessNow(late, lateFt)`，确认结束→日志已结束；未确认→Volatile 写 pending=1 交后台周期重扫继续按名/PPID/generation 每秒尝试；finally 写 settled=1。两分支共用纯函数 `IsLaunchCleanupTerminal(startCompleted, lateSettled, latePending)`（三者全部满足才是终点），再交给 `ShouldContinueCancelCleanup(terminalDone, generation, current, elapsed, 120000)` 决定循环退出；新增 1 条真值表断言。

## 结论（Verdict）

**通过（Ship），未发现 must-fix 阻断项。** timeout 新接力逻辑与 cancel 一致，completion/Volatile/terminalDone/首次迭代/异常/PID 复用均静态通过；仅下列非阻断建议/未验需在报告写明。

## Must fix（阻断项）

无。

## Should fix / Nice to have（非阻断建议）

1. **`ShouldContinueCancelCleanup` 的参数名/注释已与调用语义不完全一致**（`NativeEmbedSession.cs:1074-1083`；调用 :233-234、:286-287）
   - **What this is:** 该函数的布尔参数仍名 `startCompleted`、XML 注释仍写“startTask 仍未完成”，但 Round33 起两个循环传入的是 `terminalDone`（`startTask.IsCompleted && lateSettled && !latePending`）。
   - **Problem:** 功能等价且正确（`!terminalDone` 正是指“还不能结束、继续清理”），纯函数测试也仍通过；但后续维护者若照旧注释理解为只传 `startTask.IsCompleted`，可能改回 Round32 前“task 完成就停、pending 未处理”的旧缺陷。
   - **Fix:** 改名/注释为 `cleanupTerminal`/“late cleanup 尚未 terminal”，注释说明调用方传 `IsLaunchCleanupTerminal(...)`；纯函数实现不动。**If skip:** 行为无影响，只是可读性/防回归风险；非阻断。

2. **pending=1 后即使周期循环已清掉幽灵也不会回 0（timeout 同样继承）**（`:212-216`、`:266-270`；循环 :225-240、:278-293）
   - **What this is:** `lateCleanupPending` 只在迟到 ContinueWith 未确认时写 1；重扫循环 `KillNewLaunchedProcess` 成功/无候选都不会清它。
   - **Problem:** timeout/cancel 未确认后 pending=1，`terminalDone` 一直 false，循环会每秒枚举进程表直到 120s 软 deadline 或新 generation，哪怕幽灵在下一轮已被清掉；不刷屏（无候选不写 WARN）、后台线程池单 Task、有界 120s，无 UI/泄漏问题，仅多余扫描。
   - **Fix（可选）:** 让循环在无本次候选时清 pending，或接受并在说明/`shortcut` 记录。**If skip:** 最坏多扫 ~2 分钟，安全；非阻断。

3. **Round33 仅新增 helper 真值表 1 条断言；timeout 新 loop/ContinueWith 的实际行为未有自动测试**（`SelfTest.EmbedDisplay.cs:236-243`）
   - **What this is / Problem:** 新断言覆盖 `IsLaunchCleanupTerminal(true,true,false)=true` 与 5 个 false 组合（漏掉 `(false,false,false)`、`(false,true,true)` 两个同样显然 false 的输入，可忽略）；但 timeout 分支的 pending→循环接力、fault/cancel/no-result 的 settled、Volatile 顺序、generation 停止仍只靠静态审查/真机；`ShouldContinueCancelCleanup`/`HasActuallyExited` 仍是 Round31 的 4 条断言。本审查未编译/未运行，不能确认 1516 断言实跑结果（chona 有 `selftest-data-r33` 草稿目录，未作为审查证据）。
   - **Fix（可选）:** 现有断言足够锁住 helper 语义；若想再稳，可抽“是否继续/是否 terminal”组合测试覆盖 `(false,false,false)` 等，或依赖 chona 的 selftest。**If skip:** 回归依赖真机/Selftest 实跑；非阻断。

4. **timeout 与 cancel 两分支现有约 50 行结构重复**（timeout :196-241；cancel :249-294）
   - **What this is:** ContinueWith + 立即清理 + Stopwatch + Task.Run 循环基本复制，仅日志前缀/变量名不同。已抽 `IsLaunchCleanupTerminal` 统一终点判定；其余保持两份。
   - **Problem:** 未来若改 pending/settled 顺序或 deadline 常量，容易只改一份（本轮就需两处同步）。**Fix（可选）:** 用本地函数/私有 helper 收口共同的“注册 ContinueWith + 启动周期 loop”骨架；或保持现状并在注释标“两分支同步”。**If skip:** 当前两份经逐行核对一致；非阻断。
   - 另：`ShouldKillPendingLaunch` 的 `shortcut:` 注释仍写“延迟 800ms 重扫”，现实际为 1s 周期重扫（Round31 起）——过时注释，非功能问题，可顺手改。

## 已确认通过的点（逐项对应任务审查项）

- **timeout 分支流程正确、不重复/不阻塞:** `if (proc is null)`（:193）→ 声明 `lateSettled/lateCleanupPending`(:196) → 注册 ContinueWith(:197-221，TaskScheduler.Default) → 同步立即 `KillNewLaunchedProcess(expectedGeneration)`(:222) → `timeoutCleanupSw=Stopwatch.StartNew()`(:224) → `Task.Run(async ...)` 后台循环(:225-240，`ConfigureAwait(false)`) → **仍立即 `throw new TimeoutException(...)`**(:241)。throw 不等待 Task.Run、不改 TimeoutException 类型/消息/调用方 catch 时序；立即清理仍是原有同步一次；周期循环只此一处。timeout 分支不会落入下方 `catch (OperationCanceledException)`（TimeoutException 非 OCE），所以同一 StartAsync 不会同时启动 timeout 与 cancel 两个循环；cancel-time OCE 在 `for` 内 `ct.ThrowIfCancellationRequested()/Task.Delay(500,ct)` 抛出时也不会进入 timeout 分支。**无重复循环/无 UI 阻塞。**
- **timeout ContinueWith fault/cancel/no-result/late confirmed/unconfirmed:** `try { if (t.Status == RanToCompletion && t.Result is late) {...} } catch (...) { Log.Warn(...) } finally { Volatile.Write(ref lateSettled,1); }`（:199-220）。
  - startTask Faulted/Canceled 或 Result=null：不进 if，外层 catch 仅异常时记录，finally 必写 settled=1、pending 保持 0；loop 在下一 tick（或首 tick）读到 task.IsCompleted=true && settled && !pending → `IsLaunchCleanupTerminal=true` → `ShouldContinueCancelCleanup` 返回 false 退出。等价于原 timeout 立即抛异常，不会因为 settled 未置而空转 120s。
  - late confirmed（`KillOwnedProcessNow` 返回 true，含 HasActuallyExited 核验/Win32 fallback/Kill 成功）：Escapes else；pending 保持 0，finally settled=1；日志“已结束该迟到进程（PID=latePid；detail）”；loop 最多再等 1 tick 后退出。
  - late unconfirmed 或 `KillOwnedProcessNow` 异常：`lateOk=false`，`Volatile.Write(ref lateCleanupPending,1)`(:214) 在 finally `Volatile.Write(ref lateSettled,1)`(:220) 之前；日志“未能确认结束…由周期重扫继续处理”；loop 随后继续每秒 `KillNewLaunchedProcess(requireSelfParent:true,expectedGeneration)` 接力，直到幽灵清掉/120s deadline/generation 变化。**与 cancel 分支逐行同构一致。**
- **terminalDone 首次迭代:** loop `await Task.Delay(1000)` 后才计算 `terminalDone = IsLaunchCleanupTerminal(startTask.IsCompleted, Volatile.Read(settled)!=0, Volatile.Read(pending)!=0)`：
  - task 未完成 → false → 继续；
  - task 已完成但 ContinueWith 尚未跑完（settled=0，特别是首次 tick 或线程池稍延迟）→ false → 先做一次 `KillNewLaunchedProcess` 再做下一 tick，不会提前停止；ContinueWith 完成后下一 tick 重评估；
  - task 已完成且 settled=1、pending=0（confirmed/fault/no-result）→ 首 tick 即 break，不做多余扫描或至多已做一次无害扫描；
  - pending=1 → 始终 false，直到 ShouldContinue 的 deadline/gen 条件退出。
  - 即使 startTask 在 timeout 分支注册 ContinueWith 之前就已完成，ContinueWith 仍会被调度执行 finally；最坏首 tick settled 读 0，多扫一轮；无丢清理/无死循环（120s 上限）。
- **Volatile/内存序:** timeout(:196/:214/:220/:232)、cancel(:249/:267/:273/:285) 各自闭包局部变量；pending=1（Volatile.Write）发生在 finally settled=1（Volatile.Write）之前；循环先读 task.IsCompleted、再 `Volatile.Read(settled)!=0`、再 `Volatile.Read(pending)!=0`，release/acquire 保证看到 settled=1 时之前 pending=1 可见；`IsLaunchCleanupTerminal` 第三个参数 `latePending` 取 `pending != 0`，最后 `!latePending` 即 `pending==0`——与 Round32 内联写法逐值等价（无 `!=0` 取反错误）。`int` Volatile 合法；两个分支同名局部变量作用域分别为不同的 if/catch 块，互不干扰，多并发 StartAsync 不共享 pending/settled（仅共享静态 `_launchGeneration`）。
- **与 cancel 共享 helper 语义一致:** `IsLaunchCleanupTerminal(bool startCompleted, bool lateSettled, bool latePending) => startCompleted && lateSettled && !latePending`(:1089-1090)。cancel 循环(:285)从 Round32 的内联三条件改为同一 helper，逐值等价；timeout (:232) 同参同序调用。两循环只在 terminalDone 后交给同一个 `ShouldContinueCancelCleanup(terminalDone, launchGeneration, Volatile.Read(_launchGeneration), sw.ElapsedMilliseconds, 120000)`；常量 `CancelRescanIntervalMs=1000`/`CancelRescanMaxMs=120000` 共用；`KillNewLaunchedProcess` 传 `requireSelfParent:true, expectedGeneration:launchGeneration` 一致；异常日志统一“取消/超时清理周期重扫…”。**静态逻辑无分歧。**
- **generation 防新会话误杀:** timeout 新循环每 tick 用 `Volatile.Read(ref _launchGeneration)` 与启动时 `launchGeneration` 比较；用户 timeout 失败后从 H 重开/任何新 StartAsync（:81 在 adopt 前递增，覆盖 adopt/locale/普通）→ current≠expected → `ShouldContinueCancelCleanup` false → 下一 tick break；即使 pending=1 也一样停，旧 timeout 循环不会进入新会话进程清理。`KillNewLaunchedProcess` 内两处 generation 校验（Round31）未改；`requireSelfParent:true` 只认 PPID==本 H 的新子进程，快照外/创建时间/创建时间比对（`ForceTerminateProcess` 严格 expectedFt）不变；explorer 手工重启（PPID≠self）不会被周期重扫误杀。全局 generation 的保守副作用（另一 host 启动任何游戏都会使旧 timeout 循环停止、可能少清旧幽灵）为 Round31 已声明非阻断边界，未扩大。
- **PID 复用防回退:** timeout(:205-206) 与 cancel(:258-259) `lateFt` 仍仅 `late.StartTime.ToUniversalTime().ToFileTimeUtc()`；本轮 diff 未重新引入 `GetProcessStartFileTime(latePid)` 或其它按 PID 回退；取不到保持 0，`ForceTerminateProcess` 的 `expectedStartFileTime==0` 守卫安全拒绝。`KillOwnedProcessNow` 仍经 `HasActuallyExited` 核验，reportedExited 假 True 走 Win32 ForceTerminate + 创建时间核对；对 PID 复用的无关新进程不会误杀。**Round32 修复未回退。**
- **Dispose/日志/PID/异常:** 两分支都在 `late.Dispose()` 前取 `latePid`、`lateFt`、调用 KillOwnedProcessNow；Dispose 包 try/catch；confirmed/未确认日志都带 `latePid` 与 `detail`，不再无条件“已结束”；timeout ContinueWith 的 `catch (Exception ex) { try { Log.Warn("启动任务迟到返回清理异常：" + ex.Message); } catch {} }` 保留；finally 必写 settled；`KillOwnedProcessNow` 异常在内部 catch 成 `lateDetail` 并令 `lateOk=false`→pending=1；循环内部/外层均有 catch 记录，不把异常抛到未观察 Task。**日志与异常处理正确。**
- **不改变既有 timeout 语义/无泄漏/无异常阻塞:** 立即抛 TimeoutException 未变；新后台 Task 只在 `proc is null` 超时分支创建，边界 1s~120s（软 deadline，单轮 Kill 阻塞可能略延长，同 Round31/32）；不等待周期循环；线程池 Task 不是前台线程，不阻止进程退出；闭包持有 game/exeName/snapshot/startTask/lateSettled/pending 至循环结束（≤120s 或新 generation/startTask 完成+settled）后释放；`Process` 对象仍由每轮 finally Dispose；无新 OS 线程/CancellationTokenSource/句柄；pending=1 时最多每秒查询进程表，CPU 低、不占 UI；多个并发 timeout/cancel 各用局部状态，静态 generation 负责跨会话防误杀。**未见新泄漏/资源问题。**
- **新 helper 断言覆盖:** `SelfTest.EmbedDisplay.cs:236-243` 第⑭条验证 `IsLaunchCleanupTerminal(true,true,false)` 为 true，其余 `(false,true,false)`、`(true,false,false)`、`(true,true,true)`、`(false,false,true)`、`(true,false,true)` 均为 false——覆盖三条件各自 flip 导致 false 的关键边界；缺少的两个组合 `(false,false,false)`、`(false,true,true)` 也与实现一致为 false，无逻辑反例。与既有 `ShouldContinueCancelCleanup` 2 条、`HasActuallyExited` 2 条互补；新增总数 1（预期 selftest 1515→1516，以 chona/lead 实际运行结果为准，本审查未运行）。
- **Round31/32 既有修复未回退:** `launchGeneration` adopt 前递增、取消/timeout ContinueWith `TaskScheduler.Default`、`HasActuallyExited` Win32 核验、`ForceTerminateProcess` 创建时间严格校验、`KillOwnedProcessNow` confirmed 早退规则、取消立即清理+周期重扫、`ShouldContinueCancelCleanup` 签名实现均保留；`SelfTest.EmbedDisplay.cs` 原有 Round31 断言未改。

## 未验/风险（如实）

- **本审查只静态阅读**：未编译、未运行 Selftest、未运行 GUI/游戏；line numbers 对 15:22 工作树快照，chona 后续若再改需复核；新断言实跑结果以 chona/lead 为准（曾见 chona 创建 `selftest-data-r33` 草稿目录，本审查未依赖其内容）。
- **timeout 新接力路径未真机/未单测**: 触发 45s+超时且迟到任务再返回的实机场景极难自然复现；本轮 timeout loop/pending 逻辑仅代码审查+helper 断言，无合成 Process.Start 卡 45s 测试；真机/超时实机未验。取消侧 post-fix 真冷同样仍未由本审查验证（Round32 报告已如实写 post-fix 真冷未验；本轮未改变 cancel 核心路径）。
- **timeout 语义新增后台清理**: StartAsync 已向调用方抛出 TimeoutException 后，后台循环仍最多运行 120s；调用方通常显示失败并等待用户操作；这是有意增强清理（此前 ghost 不重试），若产品预期是失败后完全不占用后台资源需知悉，但后台开销低、有界、不阻塞 UI。若 H 应用立即退出，线程池 Task 随进程结束（不再清理，进程已无）；如进程仍存活且幽灵不可杀，120s 后仍可能残留（`shortcut:` JobObject/win32=5 边界未变）。
- **pending 不清零空转**（#2）、timeout/cancel 重复代码（#4）、`ShouldContinueCancelCleanup` 注释/参数名过时（#1）、`ShouldKillPendingLaunch` shortcut 800ms 文案过时（#4）为非阻断。
- 全局 generation 多 host 保守停止（旧 timeout 循环被别的 host 启动顶掉，可能少清旧 ghost）、软 deadline 单轮 Kill 阻塞 3+5s 延后、generation 二次检查到 Kill 间微秒 TOCTOU、`HasActuallyExited` 按 PID 复用的日志噪声等均为 Round31/32 已声明非阻断边界，本轮未改、不重复要求。

## 最终快照索引（15:22）

- `git diff --stat`：`src\GTBox.App\SelfTest.EmbedDisplay.cs | 9 ++++++`、`src\GTBox.Core\Runtime\NativeEmbedSession.cs | 41 ++++++++++++++++++++++++----`；合计 **+44/-6**。仅 2 文件 modified；untracked `tools\compat-utw-coldclose\build-debug/`、`selftest-data-r33/`。
- `NativeEmbedSession.cs` 关键行：timeout `lateSettled/lateCleanupPending` :196；ContinueWith :197-221（lateFt :205-206 仅 `late.StartTime`；lateOk/KillOwnedProcessNow :207-209；Dispose :210；准确日志 :211-215；异常 :219；finally settled :220；TaskScheduler.Default :221）；立即清理 :222；`timeoutCleanupSw` :224；timeout 周期 loop :225-240（terminalDone :232；ShouldContinue :233-234；KillNew :235）；`throw new TimeoutException` :241；cancel 块 :245-295（局部 :249，ContinueWith :250-274，loop :278-293，terminalDone :285，throw :294）；`ShouldContinueCancelCleanup` :1078-1083；`IsLaunchCleanupTerminal` :1089-1090。
- `SelfTest.EmbedDisplay.cs`：Round33 `IsLaunchCleanupTerminal` 断言 :236-243（新增 1 条）；Round31 既有断言未改。
- 参考：`docs\evidence\utw-cold-late-cleanup-2026-12-23.md`（Round32）、`utw-cold-late-cleanup-review-2026-12-23.md`、`utw-cold-cleanup-hardening-2026-12-23.md`、`utw-cold-close-2026-12-23.md`。
- 本轮只写本报告；未改产品/脚本/配置，未 compile/run/commit/push/Release/签名/联网，未碰 H 真实库。
