# UTW 极冷取消清理加固 — Round31 独立只读审查（2026-12-23）

- **审查对象**：工作根 `H:\File\DeepSeek\GTBox` HEAD `a81d6aee`；chona task193 未提交工作树 diff（最终审查快照 **2026-12-23 14:30**）：`src\GTBox.Core\Runtime\NativeEmbedSession.cs` +103/-8、`src\GTBox.App\SelfTest.EmbedDisplay.cs` +22；另有 out-of-scope `tools\compat-utw-coldclose\run-utw-coldclose.ps1` +1（新增 `utw_zein` 样本键）及 untracked `add_zein.py`/`build-debug/`/`selftest-data-r31/`/`show_r31zein.py`（工具/测试草稿，不在产品审查范围，未逐项审）。
- **权限/方法**：只读静态审查；**未编译、未运行 GUI/游戏/Selftest、未改任何产品/脚本**；唯一写入本报告。参考 `docs\evidence\utw-cold-close-2026-12-23.md`（r30a/r30b）与 `NativeEmbedSession.cs` 启动/取消/迟到/归属/清理全链（StartAsync、adopt/locale、ContinueWith、KillNewLaunchedProcess、KillOwnedProcessNow、HasActuallyExited、ForceTerminateProcess、ShouldKillPendingLaunch、LaunchState/CleanupOwnedRemaining/TrackOwnedDescendants/CleanupOwnedForFailure、QueryProcessTable）及 SelfTest.EmbedDisplay 现有极冷/挂起测试。
- **审查期间变更**：首版 diff 的 `Interlocked.Increment` 只在非 locale 分支：本审查向 lead/chona 报为**阻断项**（locale 绕过已由 lead 先指出；adopt 早退绕过由本审查指出）。chona 随后把递增移到 `StartAsync` 开头（当前 :81，文件存在检查之后、`:95 TryAdoptRunning` 与 locale 之前），该阻断项**已解除**。随后 chona 又追加 `HasActuallyExited` + 2 断言（当前 SelfTest +22），本报告按最新快照更新。审查建议的取消分支 `TaskScheduler.Default` 已在最终快照 :232 恢复；:80 注释也已更新为“每次 StartAsync（含 adopt/日区/普通启动）递增”。

## What this change does（这次改动做什么）

在 `NativeEmbedSession.StartAsync` 每次启动时递增一个进程级 `launchGeneration`，取消后除立即清理外，再在后台每约 1s 重扫（只认 PPID==本 GTBox 的本次新进程、最多 120s、generation 变了/迟到 startTask 完成就停）；`KillNewLaunchedProcess` 在枚举与真正 Kill 前各检查一次 generation，避免旧取消循环杀掉用户快速重开的新会话。另修复迟到任务日志 PID=-1（Dispose 前取 PID），并新增 `HasActuallyExited`：当 .NET `Process.HasExited` 报 True 时用 Win32 `OpenProcess(SYNCHRONIZE|QUERY_LIMITED)`+`WaitForSingleObject(0)` 复核，防止 r30a/r31 的“幽灵 PID（HasExited 假 True，实际 CIM 存活）”被误记为已退出而跳过真正 Kill/fallback。自检新增 `ShouldContinueCancelCleanup` 纯边界 2 条与 `HasActuallyExited` 正常退出/挂起运行 2 条。

## 结论（Verdict）

**通过（Ship），当前最新快照无剩余 must-fix 阻断项。** 审查中发现并已修复的阻断项 1 个（adopt 路径绕过 generation，见下）；`HasActuallyExited` 静态审查未发现误杀/错误提前返回的新阻断；以下 Should fix / Nice to have 为非阻断加固/如实未验，建议随本次提交顺手处理 1–2 项。

## Must fix（阻断项）

1. **【已修复·曾阻断】adopt（及首版 locale）路径不递增 generation，旧取消循环会误杀新会话接管的进程**（原 `NativeEmbedSession.cs:134` 在 `TryAdoptRunning` 早退 :93-115 与 `useLocale` 之后；现 :81 已移到 :95 之前）
   - **What this is:** `StartAsync` 开头会先探测同 exe 已在运行并直接接管（adopt），或走自研日区（locale）分支；旧非 locale 冷启取消后的周期循环仍按 `launchGeneration=G`、`requireSelfParent=true` 重扫。
   - **Problem（具体场景）:** 旧冷启取消后旧子进程存活且已有可读路径 + 非零 `MainWindowHandle`；用户快速从 H 重开，新 `StartAsync` adopt 到该进程并在旧代码早退——若不递增 generation，旧循环仍每 1s 枚举到它（PPID==本 GTBox、同名、不在旧 snapshot），持续调用 Kill 把新会话正在接管的进程杀掉。首版 locale 分支同理不递增（切换 RunInJapanese 重开时旧循环继续）。
   - **Fix（已落盘）:** 现 `NativeEmbedSession.cs:81` 在 `TryAdoptRunning` 前 `var launchGeneration = Interlocked.Increment(ref _launchGeneration);`，adopt/locale/普通启动都覆盖；旧循环两次校验（:875、:897）与 `ShouldContinueCancelCleanup`（:1035）会停止。**审查确认:81 位于 :95 之前、且在 locale 分支之前；已解除阻断。**
   - **If we skip it:** 旧循环会误杀被新会话 adopt 的存活进程（或新 locale 启动），违背本次加固目标。

（其余无 must-fix。）

## Should fix（非阻断，但具体、值得顺手修/写清）

2. **【已即时修复】取消分支的 `ContinueWith` 曾去掉 `TaskScheduler.Default`**（原审查快照 `:219-232` 无 scheduler；**最新 :232 已恢复 `}, TaskScheduler.Default);`**，与 timeout 分支 :209 一致）
   - **What this is:** 迟到 startTask 完成后的兜底清理会 `late.Kill(true); late.WaitForExit(3000)`；原代码显式放 ThreadPool，现改用无 scheduler 重载（默认 `TaskScheduler.Current`）。
   - **Problem:** 若 `StartAsync` 在带单线程/UI `TaskScheduler.Current` 的调用上下文里被调用（如被 `Task.Factory.StartNew(..., UI scheduler)` 包装），该 continuation 会排到 UI 调度器，迟到时最多阻塞 UI ~3s（甚至更多）。正常 WPF `async void` 路径 `TaskScheduler.Current` 通常为 Default，所以主路径多半不触发，但这是相对基线的不必要回退，且与 timeout 分支不一致。
   - **Fix:** 恢复 `}, TaskScheduler.Default);`（chona 已在最新 diff 完成）。**If skip:** 极端调用上下文下可能 UI 卡顿；r30a 实际路径未观测到，非阻断。
   - **Check:** `startTask.IsCompleted`（:243）先变 true 使周期循环退出、ContinueWith 随后异步执行——ContinueWith 在 cancel catch 内已注册（:219），不存在丢失；但两者赛跑意味着**迟到进程的清理完全依赖 ContinueWith**（见 #3）。Timeout 分支同样保留 ContinueWith 正常。

3. **迟到 ContinueWith 仍无条件记“已结束”，且 `HasExited=true` 误报分支跳过 .NET 树杀后只做单进程 ForceTerminate**（`NativeEmbedSession.cs:202-205`、`:225-228`、`:923-932`）
   - **What this is:** `HasActuallyExited` 修好了“误报已退出→不清”的主路径；但迟到 continuation（两分支）仍是 `if (!late.HasExited) { late.Kill(true); WaitForExit(3000) }`，日志固定“已结束该迟到进程（PID=latePid）”，未看之后 `HasExited`/CIM；另外 `KillOwnedProcessNow` 在 `reportedExited=true` 但 Win32 未确认退出时直接跳过 `.NET Kill(true)`，只调 `ForceTerminateProcess`（只结束该 PID，不杀树）。
   - **Problem:** r31 真机已观察到幽灵 PID 上 `HasExited` 假 True；若 `late` 也处于该状态，`.Kill(true)` 被跳过/或受同一误报影响，`ForceTerminate` 若暂时 win32=5，则日志仍称“已结束”，且 `startTask.IsCompleted=true` 会使周期循环停止——可能留下未被重试的旧幽灵（直到进程自行完成/永久）；非同名后代在 ForceTerminate 分支不会被树清理（同名子进程会被周期循环逐个枚举）。r30a 中迟到 kill 实际成功清掉 PID27564，所以这是残余边界。
   - **Fix（最小）:** 迟到日志改为按核验后的实际状态输出（`late.HasExited` 仅作参考，必要时 `HasActuallyExited`/CIM）；若未确认退出，只针对这个旧 `late` 进程句柄做有限重试或补一次受控清理（不要再按名扫新会话）。**If skip:** 极少数迟到进程仍不可杀时日志不实/旧幽灵留存超过循环；属已知 `shortcut:`“等迟到 startTask 返回/自行完成创建”的边界，非阻断。

4. **`HasActuallyExited` 按 PID 重开而非复用 `Process` 自身句柄；PID 复用时安全但会误报“终止失败”**（`NativeEmbedSession.cs:951-978`、`:923-932`、`:985-1018`）
   - **What this is:** helper 只在 `p.HasExited==true` 时 `OpenProcess(pid, SYNCHRONIZE|QUERY_LIMITED)` 再 `WaitForSingleObject(h,0)`；87→true、5/其它→false；Wait 0→true、0x102/其它→false；句柄 finally CloseHandle（已确认）。
   - **Problem（误杀检查）:** 若原进程已退出、PID 在调用间隙被新进程复用，helper 会对新进程 Wait 得 timeout→false；随后 `KillOwnedProcessNow` 走 `ForceTerminateProcess`，后者 OpenProcess 后 `GetProcessTimes` 与 `expectedStartFileTime` 不符会直接跳过——**不会误杀复用 PID 的无关进程**。但日志会记“HasExited=True但未确认退出…终止失败/超时”，对已经退出的进程产生假告警。（同一路径也适用于 helper `OpenProcess` 遇错误 5/其它无法确认时 false。）
   - **Fix（可选）:** helper 直接用 `p` 的 SafeHandle 等 0，或在 OpenProcess 成功后先比对创建时间与 expected/`Process.StartTime`；错误 5 仍保持 false（无法确认）。**If skip:** 无安全后果，仅 PID 复用瞬间可能出现日志噪声/返回值 false；非阻断。
   - **其他检查:** `p.HasExited` 抛异常→false 不早退（继续 Kill/fallback）；`OpenProcess` error 直接在零返回值后读取；`WaitForSingleObject` 其它值→false；SWP/权限常量声明齐全（`OpenProcess`/`WaitForSingleObject` DllImport SetLastError=true）。正常退出（OpenProcess 87 或 signaled）→true，与原语义一致；悬挂/仍运行（HasExited false）→false，不误判已退出。

5. **120s deadline 是软时限；一次重扫调用可能阻塞 3–8s/进程**（`NativeEmbedSession.cs:238-248`、`:488`、`:863-906`、`:985-1018`）
   - **What this is:** 循环 `await Task.Delay(1000)` 后在顶部判断 `ShouldContinueCancelCleanup(..., cancelCleanupSw.ElapsedMilliseconds, 120000)`；`KillNewLaunchedProcess` 同步遍历所有同名进程，单个非误报进程进 `.NET Kill(true)+WaitForExit(3000)`（最多 3s），失败再 `ForceTerminateProcess` 的 `WaitForSingleObject(5000)`（最多 5s）；r30a 幽灵 `HasExited` 假 True 现在跳过 .NET 等待，走 Win32 失败路径通常较快（约 1s/次），但正常卡住进程仍可能每轮阻塞 3–8s，多个匹配进程叠加。
   - **Problem:** deadline 只在迭代开始前检查，若 119s 发起的一次清理阻塞 8s（或多进程更久），实际最后一次退出可到 ~128s+；重扫周期在阻塞时退化为 ~4–9s 而非 1s；但循环用 `Task.Run(async ... ConfigureAwait(false))` 在后台线程池，不占 UI 线程；最坏只占一个池线程若干秒，无专门线程/持续增长。若 r31 幽灵每次 win32=5 快速失败，则会每秒刷 WARN 日志至 120s（约 2 行/秒，日志噪声，非崩溃）。
   - **Fix（可选）:** 在每次 `KillNewLaunchedProcess` 前后/进程循环内也检查 deadline；或在报告注明 120s 是 `best-effort`、尾部可能多一轮阻塞。**If skip:** 后台多留几秒 + 日志较多；不影响主窗/关闭返回。

6. **全局静态 generation 的保守副作用 + 测试覆盖缺口**（`:81`、`:486-488`、`SelfTest.EmbedDisplay.cs:153-161,199-203,224-235`）
   - **What this is / Problem（多 host）:** `_launchGeneration` 是进程级 static；GTBox 可以开多个宿主窗口。若旧 host 取消后用户在另一个 host 启动**任何**游戏（不同 exe 也递增），旧 host 的周期重扫和其 cancel-time 立即清理（`expectedGeneration:G` vs 当前 G+1）会保守退出——防止误杀新会话是对的，但可能不再清旧 host 的幽灵（迟到 ContinueWith 仍会处理返回的旧 late Process；若 startTask 永不返回，旧幽灵可能持续到更久）。同一游戏不同 host 的同 exe 快速重开是本次主场景，新进程在 increment 后才创建，旧循环双校验会 break，安全。
   - **测试现状:** 新增 4 条断言：`ShouldContinueCancelCleanup`（未完成/完成、gen 相同/不同、elapsed 0/119999/120000/120001、gen 0/-1、elapsed -1、max 0）与 `HasActuallyExited`（正常退出的 cmd=true；挂起/运行中的 suspendedB=false）。**未覆盖**：`HasExited=True` 但 Win32 `WaitForSingleObject=0x102`（真机 r30a/r31 核心误报场景，.NET 难以合成）；OpenProcess 错误 5/87 区分；adopt/locale 递增；generation 改变时 `KillNewLaunchedProcess` abort 与周期循环退出；迟到 PID 日志。建议在报告/提交说明中如实写明“核心 stale HasExited 路径由真实冷启 r31 复验”，或另抽 `CanConfirmProcessExited(bool hasExited, waitResult/err)` 纯函数补 2 条断言（非必须）。
   - **Fix（最小）:** `:80` 过时注释已更新为“每次 StartAsync（含 adopt/日区/普通启动）递增”；多 host 保守副作用建议写进 commit/报告；其余不改。

## 已确认的正确点（逐项对应任务审查点）

- **快速重开同 exe 新会话（正常工作路径）:** `:81` 在 StartAsync 同步入口（文件检查后、任何 `Process.Start`/adopt/locale 之前）`Interlocked.Increment`；新进程只在 increment 后创建，旧 rescan 循环在 `:243` 用 `Volatile.Read(ref _launchGeneration)` 发现不等于 expected 即 break；`KillNewLaunchedProcess` 每进程起始 `:875` 与真正 Kill 前 `:897` 再次校验，命中旧 generation 即 break 并 WARN。新进程不可能在旧 generation 的进程枚举中被选中（它尚不存在）。locale/adopt 路径现同被递增覆盖。
- **残余极窄 TOCTOU（非阻断）:** `:897` 第二次检查与 `KillOwnedProcessNow` 的 `p.Kill(true)`/`TerminateProcess` 之间仍有微秒级窗口；若旧循环已通过检查甚至已调用 Kill（r30a 幽灵 Kill 可阻塞数秒），随后新 StartAsync 递增并 adopt 到该旧进程，旧 kill 仍会生效——generation 只能阻止“尚未开始”的清理，无法撤回已在进行的 Terminate。最小加固：把 expectedGeneration 传入 `KillOwnedProcessNow`/`ForceTerminateProcess`，在 `p.Kill(true)` 与 `TerminateProcess` 前各再校验一次；或 adopt 时跳过正在被取消清理的自身旧子进程。彻底消除需 JobObject/句柄级归属（本轮 shortcut 明确不做）。r30a 幽灵 ExecutablePath=null、无可 adopt 窗口，实际不可 adopt；仅极窄理论窗口。
- **`HasExited` 假 True / r31 根因修复:** `KillOwnedProcessNow` 不再是 `if (p.HasExited) return "已退出"`；仅 `HasActuallyExited` 确认为真才 early return true。r30a/r31 幽灵 `HasExited=true` 但 CIM 存活：`OpenProcess(pid,SYNCHRONIZE|QUERY_LIMITED)` 成功→`WaitForSingleObject(0)=0x102`→false→WARN→直接 `ForceTerminateProcess(expectedStartFileTime)`（带创建时间核对，防 PID 复用）→失败则返回 false，周期循环下次继续重试；不再每秒只刷“已退出”。若幽灵已真正退出/不存在：OpenProcess 87→true 早退，或 signaled 0→true。错误 5/其它无法确认→false（偏保守，不误杀，不会假称退出）。
- **误杀非本次 H 子进程 / explorer 手工重启:** 周期循环 `requireSelfParent:true`（`:245`），`ShouldKillPendingLaunch`（`:1022`）在 `requireSelfParent` 下非 self 父进程直接 false；explorer 手工重启（PPID=explorer）不会被周期循环杀。快照 PID+创建时间（`seenInSnapshot && (curFt==0||curFt==snapshotFt)`）排除既有进程/同 PID 旧进程；`:851`/`:863` 归属判定未改宽松。REMAINING（既有、非本轮引入）：取消瞬间的立即清理 `:233` 仍 `requireSelfParent=false`，若用户恰在旧启动 snapshot 之后、取消之前从 explorer 手工启动同 exe（path 可读匹配），会被当成本次新进程杀掉——窗口短且是既有语义；r30a/r31 真机未见（真机 explorer 重启在取消后）。报告已注明。
- **IsCompleted 与 ContinueWith:** 周期循环条件 `!startCompleted` 只在 `:243` 顶部与 delay 后检查；startTask 一旦 Completed，`ContinueWith` 已注册并会执行（即使注册时已完成也会调度），不会因此丢失迟到清理；循环最多多等一个 1s delay。风险仅是检查/清理间顺序造成“循环已停而 ContinueWith 尚未跑完”的短暂空档（见 #3），不是死锁/丢任务。
- **线程可见性/异常/资源:** `Interlocked.Increment` 写、`Volatile.Read` 读、`ShouldContinueCancelCleanup` 读值传参；64 位原子/内存序正确；`LaunchGeneration` 只读属性已移除（无死代码）；`startTask.IsCompleted` 线程安全；`cancelCleanupSw` 局部 Stopwatch。循环外层/内层 try-catch 捕获日志，不会把异常丢到未观察 Task；每轮 `Process` 对象 finally Dispose；没有 CancellationTokenSource/新建线程泄漏，后台 async Task 最迟于 deadline/startTask完成/generation变化退出；新循环不阻塞 UI（`Task.Run`+`ConfigureAwait(false)`），取消分支 ContinueWith 也已在 :232 恢复 `TaskScheduler.Default`；**但既有的同步立即清理（`:233` 位于 cancel catch 内，可能运行在 StartAsync 调用上下文/UI 线程）仍可能因 KillOwnedProcessNow 的 `WaitForExit(3000)`+`ForceTerminate` 等阻塞 UI 最多约 3–8s/进程**——这是 diff 前既有行为，新周期循环未加重（r30a 日志 13:41:08→13:41:11 3s 可见）；若要进一步改善可把立即清理也 Task.Run，但会改变取消返回时序，需测试，非本轮阻断。
- **迟到任务 PID 日志:** timeout(:202) 与 cancel(:225) 两处均在 Kill/Dispose 前 `var latePid = SafePid(late);`，Dispose 后日志用 latePid，修复 r30a“PID=-1”；`SafePid` 在 Process 尚未 Dispose 时有效。
- **旧/现有清理路径（LaunchState 等）:** `CleanupOwnedRemaining`（:1519）、`TrackOwnedDescendants`（:1565）、`CleanupOwnedForFailure`（:1617）按 PID+创建时间账本清理，未改；本次只在启动取消分支前段处理 pending 幽灵；超时 45s 非取消分支只有原立即清理+ContinueWith、无 120s 周期重扫（若 Process.Start 卡住且用户不取消而自动超时，同样幽灵只能靠迟到 ContinueWith，属既有范围外可后续统一）。

## 未验/风险（如实）

- **未由本审查编译/运行**：`dotnet build`、Selftest、真机均未跑（只读任务禁止）；line numbers 对 14:27 快照有效；无法确认 chona 最终提交是否还有格式/编译/测试修正。
- **真机 post-fix 冷启未验（最高优先未验）**：r31 zein fresh Debug 的 pre-fix 真机观测证明 stale `HasExited=True` 是真问题；本审查只静态确认 `HasActuallyExited` 逻辑会走 false→ForceTerminate→失败 false→循环重试。修复后真实极冷 UTW 无进程期取消是否仍出现幽灵、win32=5 何时解除、是否在迟到返回/120s 内清除、目录改动与关闭指标，需 chona/lead 真机复测；若幽灵在 120s 后仍 win32=5 不可杀，则仍属已知 P1/shortcut 边界（“可能仍要等到迟到 startTask 返回/自行完成创建后才能终止”），不能宣称 P1 已根除。
- **未验**：高并发多 host 同时启动不同游戏时旧循环保守退出导致的旧幽灵清理延迟；真实 `HasExited` 假 True 进程上 helper 的 `OpenProcess(SYNCHRONIZE|QUERY_LIMITED)` 是否成功（若返回 5 则 false 走 ForceTerminate，行为相同但日志不同）；超时非取消分支幽灵；r30a 第一只幽灵 PID11752 在 20s 自行消失的内核原因（HasExited 假值只解释日志，不解释 CIM 存活/消失机制）；高 DPI/真实输入无关。
- **结论措辞**：本次 diff 审查 **通过（无剩余 must-fix）**，前提是保持 `launchGeneration` 在 `StartAsync` 最前（adopt 前）；`HasActuallyExited` 未引入误杀，但其核心值以真机 post-fix 冷启复验为准。建议 chona 顺手恢复 `TaskScheduler.Default` 并更新 :485 注释。

## 最终快照索引（14:30）

- `git diff --stat`：`src/GTBox.Core/Runtime/NativeEmbedSession.cs | 103 +++++++++++++++++++++--`、`src/GTBox.App/SelfTest.EmbedDisplay.cs | 22 +++++`、`tools/compat-utw-coldclose/run-utw-coldclose.ps1 | 1 +`；合计 118 insertions(+), 8 deletions(-)。
- `NativeEmbedSession.cs` 关键行：`launchGeneration` 递增 :81（注释 :80）；`TryAdoptRunning` :95；timeout ContinueWith :196-209（TaskScheduler.Default）；cancel ContinueWith :219-232（最新 :232 已恢复 TaskScheduler.Default）；立即清理 :233；periodic loop :235-250；字段/常量 :486-490；`KillNewLaunchedProcess` :863-907（gen 校验 :875/:897）；`KillOwnedProcessNow` :914-945；`HasActuallyExited` :951-978；`ForceTerminateProcess` :985-1018；`ShouldKillPendingLaunch` :1022；`ShouldContinueCancelCleanup` :1035-1042；清理账本 :1519/:1565/:1617。
- `SelfTest.EmbedDisplay.cs`：`HasActuallyExited` 正常退出 true :158-161、挂起运行 false :202-203；`ShouldContinueCancelCleanup` 两断言 :223-235。
- 参考 r30 证据/报告：`docs\evidence\utw-cold-close-2026-12-23.md`；`tools\compat-utw-coldclose\evidence\r30a-summary.json`、`r30b-summary.json`、`gtbox-r30a-final.log`。本轮未写任何其它文件，未 commit/push/Release/签名/联网，未运行 GUI/游戏，未碰 H 真实库。
