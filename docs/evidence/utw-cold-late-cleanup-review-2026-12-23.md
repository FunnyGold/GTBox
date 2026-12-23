# UTW 迟到清理收口 — Round32 独立只读审查（2026-12-23）

- **审查对象**：工作根 `H:\File\DeepSeek\GTBox` HEAD `90ce831b`；chona Round32 未提交工作树 diff（最终审查快照 **2026-12-23 14:58**）：仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` **+28/-7**；`SelfTest.EmbedDisplay.cs` 本轮无新改动（保留 Round31 已提交的 4 条断言）；untracked `tools\compat-utw-coldclose\build-debug/`、`selftest-data-r32/` 为 chona 构建/自测草稿，不在产品审查范围。
- **权限/方法**：只读静态审查；**未编译、未运行 GUI/游戏/Selftest、未改产品/脚本**；唯一写入本报告。对照 Round31 报告 `docs\evidence\utw-cold-cleanup-hardening-2026-12-23.md`、上轮审查 `utw-cold-cleanup-review-2026-12-23.md`、r30/r31 证据，以及 HEAD 中 `StartAsync`/`KillNewLaunchedProcess`/`KillOwnedProcessNow`/`HasActuallyExited`/`ForceTerminateProcess`/`ShouldContinueCancelCleanup` 全链。
- **审查期间变更**：14:54 首版 diff 两处迟到 ContinueWith 先 `GetProcessStartFileTime(latePid)`（按 PID 重开）再 fallback `late.StartTime`。本审查向 lead/chona 报为**阻断项（新引入 PID 复用误杀向量）**；chona 已在 14:57 diff 把 timeout(:204-205) 与 cancel(:234-235) 两处都改为**只取 `late.StartTime.ToUniversalTime().ToFileTimeUtc()`**，并加注释“不按 PID 重开取值；取不到保持 0，ForceTerminate 会安全拒绝”。**该阻断项已解除；本报告按最终快照更新。**

## What this change does（这次改动做什么）

迟到 startTask 的兜底清理不再直接 `late.Kill(true)` 并无条件写“已结束”，而是统一走 `KillOwnedProcessNow(late, lateFt)`（含 HasExited 假 True 的 Win32 核验/创建时间严格校验），按实际结果记日志；`lateFt` 只来自 `late` 自身身份（句柄）的 `StartTime`。取消分支新增两个以 `Volatile` 读写的闭包局部量 `lateSettled` / `lateCleanupPending`：ContinueWith 无论成功/未确认/异常/startTask fault/cancel/no-result 都在 `finally` 置 `lateSettled=1`；若迟到清理未确认则置 `lateCleanupPending=1` 交给每 1s 的周期重扫按名/PPID/generation 继续接力；周期循环的终止判定改为 `terminalDone = startTask.IsCompleted && lateSettled!=0 && lateCleanupPending==0`，再传给 `ShouldContinueCancelCleanup`（仍受新 launch generation 与 120s deadline 约束）。

## 结论（Verdict）

**通过（Ship），最终快照（14:58）无剩余 must-fix。** 审查期间发现并已修复的阻断项 1 个：#1 lateFt 按 PID 重开导致 PID 复用误杀；修复后两处都只从 `late.StartTime` 取期望创建时间。以下为非阻断建议/如实未验，均不阻断提交。

## Must fix

1. **【曾阻断·已修复】迟到 `lateFt` 先按 PID 查询会在 PID 复用时把无关新进程当作清理目标**（14:54 快照 `:204-205`、`:233-234`；最终 `:205`、`:235` 已改为仅 `late.StartTime`）
   - **What this is:** `late` 是 `Process.Start` 迟到返回的旧 `Process` 对象；`KillOwnedProcessNow` 在 `HasExited` 假 True 或 Kill 超时时会把 `expectedStartFileTime` 传给 `ForceTerminateProcess`，后者按 PID 重开进程并与该创建时间比对，相同才 `TerminateProcess`。
   - **Problem（具体场景）:** 旧版先 `GetProcessStartFileTime(latePid)`（OpenProcess 按 PID）。若 `late` 代表的旧进程在 ContinueWith 运行前已退出、且 Windows 把同一 PID 复用给无关新进程：PID 查询会返回新进程创建时间 `lateFt`；随后 `HasActuallyExited(late)` 按 PID 打开新进程、`WaitForSingleObject(0)` 得 WAIT_TIMEOUT → false；`ForceTerminateProcess(late, lateFt)` 按 PID 打开新进程，`GetProcessTimes` 恰好等于刚读到的 `lateFt` → **TerminateProcess 杀掉无关新进程**。这违背“PID+创建时间”防复用边界，且是 Round32 新引入（Round31 该分支直接 `late.Kill(true)`，用 original Process 句柄）。
   - **Fix（已落盘）:** 两处均改为 `long lateFt = 0; try { lateFt = late.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }`——`late.StartTime` 走该 `Process` 对象自身句柄的原始创建时间，PID 复用不会污染；取不到则 `lateFt=0`，`ForceTerminateProcess` 的 `expectedStartFileTime==0` 守卫会安全拒绝（不误杀）。**已确认 timeout(:205)/cancel(:235) 两处都改，且删除了按 PID 的 fallback；解除阻断。**

## Should fix（非阻断，可顺手/写清）

2. **timeout 分支 `lateOk=false` 只准确记日志，没有周期重扫接力**（`NativeEmbedSession.cs:200-216`，timeout ContinueWith；对照 cancel 分支 :225-265）
   - **What this is:** 启动超过 45s+吸收窗口仍无 proc 后走 timeout 分支，它没有 `lateSettled/pending` 也没有 cancel 的每 1s 周期循环；迟到任务返回时现在用 `KillOwnedProcessNow(late, lateFt)` 核验并如实记录 `迟到进程未能确认结束`，但之后无人再重试。
   - **Problem:** 若 timeout 分支的立即 `KillNewLaunchedProcess` 与迟到 `KillOwnedProcessNow` 都遇 win32=5 未确认，旧幽灵继续存活到自行完成/消失，日志准确但清理缺口仍在（原 Round30 已存在；本轮“迟到收口”只完全解决 cancel 侧）。lead 已确认此点作为**已声明非阻断**。
   - **Fix（可选）:** timeout 也启动同款有界 120s 周期接力（需与 cancel 共用 pending/settled 模式）；或在报告/注释明确“timeout 只准确记录不重试”。**If skip:** 非取消超时场景仍可能残留较久；不影响本次取消主目标。
   - **补充:** timeout 分支的迟到清理同样已修 lateFt/handle 与日志 PID；timeout ContinueWith 仍保留 `TaskScheduler.Default`（:215）。

3. **`lateCleanupPending` 置 1 后不会回 0：幽灵即使被周期循环清掉，循环仍空转到 120s 或 generation 变化**（`:241-244`、`:261-266`）
   - **What this is:** pending 只在迟到 ContinueWith 里写；循环 `KillNewLaunchedProcess` 成功/无候选不会回写 pending。
   - **Problem:** 迟到未确认→pending=1→循环继续；下一 tick 若 `KillNewLaunchedProcess` 实际把幽灵清掉，`terminalDone` 仍为 false（pending=1），循环继续每秒枚举进程表直到 `ShouldContinueCancelCleanup` 的 120s deadline 或新 generation，无谓空转（不刷屏，因无候选不写 WARN；CPU/线程占用低，任务不受影响且 120s 后必退）。
   - **Fix（可选）:** 给 KillNewLaunchedProcess 返回“是否仍有本次候选/已清理”或在循环发现无候选时清 pending；或保持现状（安全、有界）写进说明即可。**If skip:** 仅多约 1–2 分钟内每秒一次进程枚举，无泄漏/UI 影响；非阻断。

4. **Round32 无新增 Selftest 断言；现有测试未覆盖 pending/terminalDone 与 timeout 路径**（`SelfTest.EmbedDisplay.cs` 本轮无 diff；沿用 Round31 的 `ShouldContinueCancelCleanup`×2、`HasActuallyExited`×2 等）
   - **What this is / Problem:** 新增的 `lateSettled/lateCleanupPending/terminalDone` 与迟到 ContinueWith 的 confirmed/pending/异常路径均无自动测试（都是闭包/真实 Process 路径）；若将来有人改错 Volatile 顺序或 finally 位置，现有 1518/1515 断言不会失败。核心 stale `HasExited=True + WAIT_TIMEOUT(0x102)` 仍只能靠真机极冷复现。
   - **Fix（可选）:** 若要好测，可抽一个纯函数 `IsCancelCleanupTerminalDone(bool startCompleted, bool settled, bool pending)` 并加 2 条边界断言；或至少本报告/提交说明如实写明“Round32 仅静态+真机回归验证”。**If skip:** 静态逻辑经审查正确，但回归依赖真机/人工；非阻断。

## 已确认通过的点（对应任务审查项）

- **late Dispose 后周期循环接力:** cancel ContinueWith 确认/未确认后都 `late.Dispose()`；周期循环不用这个已 Dispose 的 Process 对象，而是每 tick `KillNewLaunchedProcess(game, exeName, snapshot, requireSelfParent:true, expectedGeneration:launchGeneration)` 内重新 `Process.GetProcessesByName(exeName)`（:869 左右）并做快照/PPID/创建时间/generation 归属判定。r30a/r31 实测立即与周期重扫已用同样方式抓到幽灵 PID（23120/6572），Dispose 不删除 OS 进程、不影响按名重枚举；pending=1 使 loop 不停在 `startTask.IsCompleted`，下一 tick 可继续 Attempt Kill/ForceTerminate（win32=5 时可重试，待可终止/迟到回收/120s）。**逻辑成立。**
- **已确认未确认判定:** `lateOk = KillOwnedProcessNow(late, lateFt, ...)`：confirmed（Win32 核验已退出 / Kill 成功 / ForceTerminate 成功）→ 日志“已结束该迟到进程（PID=…；detail）”，pending 保持 0；false（win32=5/创建时间未知/异常）→ 写 pending=1 并日志“未能确认结束…由周期重扫继续处理”；`KillOwnedProcessNow` 抛异常在 ContinueWith 内 try/catch 捕获（detail 记异常、lateOk=false→pending=1）；外层 catch 记录“迟到清理异常”；**finally 必定 `Volatile.Write(ref lateSettled,1)`**。startTask 为 RanToCompletion 但 Result=null、Faulted、Canceled → 不进 if，finally 仍 settled=1、pending=0 → loop 下一次 `terminalDone=true` 退出（最多多等 1s delay），不会空转到 120s。
- **Volatile/内存序:** `lateCleanupPending=1`（Volatile.Write）发生在 `finally lateSettled=1`（Volatile.Write）之前；循环读顺序为 `startTask.IsCompleted` → `Volatile.Read(settled)!=0` → `Volatile.Read(pending)==0`。release/acquire 保证看到 settled=1 的循环也能看到此前 pending=1；不会出现“已确认未退出却因先看到 settled 而读到旧 pending=0 提前停”的乱序（若顺序颠倒才会）。`int` 上的 Volatile 操作合法；闭包捕获为同一 StartAsync 调用内的 lifted fields，多个并发 StartAsync 各自独立，不共享 settled/pending（仅共享静态 `_launchGeneration`，见下）。`startTask.IsCompleted` 线程安全。
- **停止时机:** ①正常 confirmed：`task.IsCompleted && settled=1 && pending=0` → 下 tick 停（≤~1s 尾部）；②未确认：pending=1 → `terminalDone=false` → 继续到 120s 软 deadline/gen 变化/进程消失也无候选；③新 generation：`Volatile.Read(_launchGeneration)` 在调用 `ShouldContinueCancelCleanup` 时比较，变则立即 break（pending=1 也不能越过 gen 防误杀；旧幽灵交新会话安全优先）；④deadline：`cancelCleanupSw.ElapsedMilliseconds < 120000` 为硬检查（软尾巴同 Round31：单次 Kill 可阻塞数秒）；⑤循环 try/catch 记录异常不外抛。**无提前停/永不退（120s 有界）问题。**
- **防误杀/新会话:** 迟到清理与周期重扫的归属判定未变：`KillNewLaunchedProcess` 只枚举同名 exe + `ShouldKillPendingLaunch`（快照外/创建时间 + requireSelfParent=true 的 PPID==本 H）+ generation 双重检查（Round31 已审：:81 每次 StartAsync 递增含 adopt/locale；`:875/:897` 附近两处校验）。`KillOwnedProcessNow`/`ForceTerminateProcess` 带 `lateFt`（现仅句柄 StartTime）严格比对；PID 复用被拒（lateFt 0 也拒）。周期循环不会碰 explorer 手工重启（PPID 非 self）；未引入按名批量杀无关实例。**残余极窄 TOCTOU/in-flight kill 与全局 generation 保守退出同 Round31 已声明（未改），仍为非阻断已知边界。**
- **异常吞/日志/泄漏:** 迟到清理异常不再静默（两分支外层 catch 均 WARN，含 timeout）；`KillOwnedProcessNow` 内部自身 try/catch 保证返回 detail；日志在 Dispose 前取 `latePid`，不再 -1；timeout 日志区分 confirmed/未确认（不再无条件“已结束”）；cancel 日志准确带 detail。无新增线程/CTS：仅沿用 TaskScheduler.Default 的 ContinueWith 与一个 `Task.Run`+`Delay` 后台循环；闭包生命周期随 startTask 完成 + 循环最迟 120s 退出；`late.Dispose()` 在 finally前已做（try/catch 包裹）；无资源句柄泄漏（Process 枚举每轮 finally Dispose 同旧）。新逻辑不阻塞 UI（ContinueWith TaskScheduler.Default :215/:249；loop ConfigureAwait(false)）；既有 cancel 立即清理同步 Kill 的 UI 阻塞风险同 Round31 非本轮新增。
- **timeout 同核验:** timeout ContinueWith（:200-216）已去掉直接 `late.Kill(true)`/无条件“已结束”，改为同样 `KillOwnedProcessNow(late, lateFt)` + 准确日志 + `lateFt` 仅 StartTime + Dispose；已确认两处 lateFt 都在最终 diff 中修正。timeout 无循环接力见 #2（已声明非阻断）。
- **既有 Round31 修复未回退:** `HasActuallyExited`/`KillOwnedProcessNow` 的 reportedExited 分支、`launchGeneration` adopt 前递增、ContinueWith TaskScheduler.Default、周期 1s/120s/requireSelfParent、ShouldContinueCancelCleanup 纯判定均未在本轮 diff 中被破坏；`ShouldContinueCancelCleanup` 现在接收 `terminalDone`（语义仍是“startCompleted”的否定），Round31 测试直接测纯函数不需要改（只是调用方传入 terminalDone，未改函数签名/实现）。

## 未验/风险（如实）

- **本审查只静态阅读，未编译/未运行 Selftest/未跑真机**；最终行号对应 14:58 工作树快照，chona 之后若还有格式/注释/测试修改需重新核对。
- **Round32 post-fix 真机极冷未验（最高优先）**：上轮 r31zein 已证 stale `HasExited=True` 幽灵真实；本轮修复解决“late 清理无核验/假已结束”和 PID 复用 lateFt，但是否在真实极冷 UTW 无进程期取消时：迟到返回是否触发 pending→周期接力→真能杀掉幽灵/何时清、win32=5 何时解除、是否仍到 close+50.9s、目录改动数、关回指标，需 chona/lead 真机 r32（极冷）验证；只热启或静态自测不能证明 P1 幽灵已根除。若 120s 后仍 win32=5，属 Round31 `shortcut:` 已声明边界（等迟到 startTask/自行完成创建），不能宣称 P1 彻底根除。
- `Process.StartTime` 来自原 Process 句柄在本机 .NET/Wine 行为未测试；若对 stale `HasExited` 幽灵抛异常，lateFt=0 → 迟到清理只记未确认→pending=1→由循环以 fresh Process 的 curFt（p.StartTime/GetProcessStartFileTime）尝试；是否成功依赖循环路径（r30a/r31 pre-fix 曾成功走到 win32=5，说明 curFt 通常可读）。
- timeout 无循环重试（#2 已声明）；pending 不清零空转到 120s（#3）；无 Round32 新单测（#4）；多 host 全局 generation 保守停止旧循环可能少清旧幽灵（Round31 已声明）；高并发/多进程/高 DPI 无关。

## 最终快照索引（14:58）

- `git diff --stat`：仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs | 35 ++++++++++++++++++++++++++------`（+28/-7）；`SelfTest.EmbedDisplay.cs` 无 diff；untracked `tools\compat-utw-coldclose\build-debug/`、`selftest-data-r32/`。
- `NativeEmbedSession.cs` 关键行：timeout ContinueWith :196-215（lateFt :205 仅 `late.StartTime`；lateOk/KillOwnedProcessNow :206-207；Dispose :209；准确日志 :210-211；异常日志 :214；TaskScheduler.Default :215）；cancel 局部 settled/pending :225；cancel ContinueWith :226-250（lateFt :235；lateOk/KillOwnedProcessNow :236-237；Dispose :239；confirmed 日志 :240；else pending=1 :243；异常日志 :248；finally settled=1 :249；TaskScheduler.Default :250）；立即清理 :251；loop :253-271（terminalDone :261-263；ShouldContinueCancelCleanup :264-265；KillNewLaunchedProcess :266）。
- 参考：`docs\evidence\utw-cold-cleanup-hardening-2026-12-23.md`（Round31）、`docs\evidence\utw-cold-cleanup-review-2026-12-23.md`（Round31 审查）、`docs\evidence\utw-cold-close-2026-12-23.md`（Round30 r30a/r30b）。
- 本轮只写本报告；未改产品/脚本/配置，未 commit/push/Release/签名/联网，未运行 GUI/游戏/Selftest，未碰 H 真实库。
