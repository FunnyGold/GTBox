# UTW #19 冷启动取消/超时清理 — Round34 累计只读审计（1.87.49）

- 工作根 `H:\File\DeepSeek\GTBox` HEAD `8b58774c`（1.87.49，含 Round31–33 全部 #19 修复），`git status` 无产品未提交改动。只读静态审计：未编译、未运行 GUI/游戏/Selftest、未联网、未改产品；仅写本报告。
- 审阅全链：`NativeEmbedSession.cs` 的 `StartAsync`（adopt/locale/普通启动、shell fallback、launch generation、45s+20s 吸收、timeout/cancel ContinueWith、立即清理、1s/120s 周期 loop、throw、主等待/启动器交接、失败清理）、`KillNewLaunchedProcess`、`KillOwnedProcessNow`、`HasActuallyExited`、`ForceTerminateProcess`、`ShouldKillPendingLaunch`、`ShouldContinueCancelCleanup`、`IsLaunchCleanupTerminal`、`EndLaunchedProcess`、`Stop/Dispose`、`LaunchState`/`CleanupOwnedRemaining`/`CleanupOwnedForFailure`、`QueryProcessTable` 及 `SelfTest.EmbedDisplay.cs`。
- 真机覆盖对照：r30a/r30b（Round30）实证极冷无进程期取消后 `HasExited` 假 True 幽灵 PID11752→27564 约20~51s、win32=5、PID=-1；r31zein pre-fix 复现幽灵 PID23120→6572 到 close+50.9s。Round31 后真机仅 warm（r31zein2/r32warm/r32warm2/r33warm 走正常 EndLaunchedProcess，2975–7756ms 回主窗残0）；**post-fix 真冷、pending=1 由 loop 清掉、timeout 新接力循环均未真机触发**。

## What this change does（全链现在做什么）

普通启动在 adopt 判断前递增进程级 `launchGeneration`；`Process.Start`（失败退 shell）放后台；45s 不返回后在20s吸收窗口等任务或按名字+完整路径+快照找新进程；仍无 proc 则 timeout 分支：注册迟到 ContinueWith（lateFt 仅取 `late.StartTime` 句柄身份 → `KillOwnedProcessNow`/`HasActuallyExited`/严格创建时间 `ForceTerminateProcess`）、立即清理、后台 1s×最长120s 周期重扫，随后**立即抛** TimeoutException；取消（OCE）同构。迟到 confirmed 记已结束；未确认写 Volatile `lateCleanupPending=1`，`finally` 写 `lateSettled=1`；两分支 loop 用 `IsLaunchCleanupTerminal(startTask.IsCompleted, settled!=0, pending!=0)` 得 `terminalDone`，传给 `ShouldContinueCancelCleanup(terminalDone, gen, current, elapsed, 120000)`，并按 `requireSelfParent:true`、`expectedGeneration` 重扫。进入会话后由 `LaunchState` 账本（PID+创建时间）、`EndLaunchedProcess`/`CleanupOwnedRemaining` 收尾。

## 结论（Verdict）

**Ship（1.87.49 当前状态）：无仍存在的 must-fix 阻断项。** Round31–33 的 generation（:81，adopt 前）、settled/pending Volatile、timeout/cancel 双接力、lateFt 仅 StartTime、HasActuallyExited、纯 helper 均自洽；r30/r31 观测到的 pending 幽灵路径已覆盖。下列为 **should-fix/残余限制**，本轮未发现确定的数据损坏或现实高概率误杀。

## Should fix（行号/场景/最小修法/不修的后果）

1. **`HasExited` 假 True 的剩余清理路径未统一走 Win32 核验/ForceTerminate fallback** — `EndLaunchedProcess:1293,1298,1308`；`CleanupOwnedRemaining:1588`；`CleanupOwnedForFailure:1675`；`Stop:1271-1273`；`Dispose:1323-1325`；主等待 `rootExited=root.HasExited:317`；`TryPickNewlyLaunched:892`。
   - 场景：同类假 True 若发生在会话 root/owned 子进程：`EndLaunchedProcess` 在 :1293/:1298 早退不 Kill；`Stop` 因 `targetAlive=false` 把 root PID 作为 `excludePid`；`CleanupOwnedRemaining` :1588 再跳过；`CleanupOwnedForFailure` :1675 跳过且 uns 之后仍排除 target PID。该函数还用 `p.Kill(true)+WaitForExit(3000)` 且无 Win32 fallback。`TryPickNewlyLaunched` 假 True 会跳过已建幽灵，导致无谓 Timeout（timeout loop 仍能清 self-child）。
   - 最小修：`CleanupOwnedRemaining` 已有 `expectedFt/actualFt` 核对，改调 `KillOwnedProcessNow(p, expectedFt, out _)`（自带核验+fallback）；`CleanupOwnedForFailure` target 同走该路径且失败时不排除 target；`EndLaunchedProcess/Stop/Dispose` 在 HasExited==true 时用 `HasActuallyExited` 复核，false 则继续清；TryPick 仅 Win32 确认退出才跳过。
   - 不修：若假 True 扩展到会话期进程，关闭 H 仍可能留幽灵且日志称已退出；目前真机仅见 StartAsync pending 期（新路径已覆盖），故非 must-fix。

2. **`expectedFt` 仍按 PID 重开取值：`EndLaunchedProcess:1302-1303`、`RegisterRoot:1401-1404`**（R32 已修 lateFt :205-206/:258-259）。
   - 场景：`EndLaunchedProcess` 在 :1298 判仍存活、:1295 WaitForExit 超时后先 `GetProcessStartFileTime(pid)` 再 `process.StartTime`；`RegisterRoot` 同样 PID 优先。若进程在“刚判存活→open”微秒间退出且 PID 被无关新进程复用，会把新进程创建时间作 expectedFt，随后 ForceTerminate 按同 PID 看创建时间匹配→可能 Terminate 无关新进程。窗口为微秒级，远小于 R32 late 异步窗口；`KillNewLaunchedProcess:926-927` 已 StartTime 优先。
   - 最小修：两处改为优先 `proc/process.StartTime.ToUniversalTime().ToFileTimeUtc()`（句柄身份），删除 PID 查询作为 expectedFt；取不到保持 0（ForceTerminate 安全拒绝）。
   - 不修：极低概率 PID 复用误杀窗口仍在；建议改齐以保持“expectedFt 只取 Process 身份”规则。

3. **shell fallback 后非 self 父/路径不可读的清理遗漏** — shell 分支 `Process.Start:152-163`；`TryPickNewlyLaunched:886-892` 要求 `MainModule` 完整路径；`KillNewLaunchedProcess:929-936` 立即清理仅 self-parent 或 `pathMatchesExe`；周期 loop `requireSelfParent:true`（:235/:288）。
   - 场景：直接 Start 抛错→`UseShellExecute=true`；需提权/经 AppInfo/explorer 启动的游戏 PPID 非本 H，非提权 H 读 `MainModule` 可能 null/拒绝；若 shell `Process.Start` 卡住/返回 null/返回非游戏本体，迟到 ContinueWith 拿不到游戏 Process。吸收期 TryPick 找不到；立即清理 pathMath=false 且非 self；周期 requireSelfParent 跳过→提权/不可读路径游戏留在后台。已留 `shortcut:`（:1063 附近）声明 shell 启动清理未来再做，非本轮 must-fix。
   - 最小修（超出热修）：shell fallback 时落明显 WARN/UI 提示或标记会话，取消/超时无法自动清理时如实提示；长期需提权 helper/JobObject 或显式启动器 PID 归属。
   - 不修：极冷+提权路径可能遗留进程；已有 shortcut，需发布说明注明未覆盖。

4. **`StartTime` 抛错→lateFt=0 的清理后果** — :205-206、:258-259、ForceTerminate :1033。
   - 场景：lateFt 只取 `late.StartTime`；若它抛异常→0，且 `HasExited` 假 True/Win32 未确认，`KillOwnedProcessNow` 绕过 .NET Kill 走 ForceTerminate，:1033 对 0 返回“创建时间未知，跳过（不按 PID 盲杀）”→false→pending=1；若周期 loop 对 fresh Process 也读不到 ft（受保护/卡创建），每轮都拒绝→空转到 120s/gen 变化，幽灵可能留到自行退出。**不会误杀**，只是可用性下降；HasExited=false 时 .NET Kill(true) 不依赖 ft。
   - 最小修：对 `late` 尝试用其句柄/保留的 hProcess 做 `GetProcessTimes` 得同一身份 ft；取不到保持 0 安全拒绝。真机 r30a/r31 ft 可读（走 win32=5），非阻断。

5. **pending=1 不回 0 空转 + 软 deadline 过冲** — pending 仅 :214/:267 写；terminal :232/:285；loop :225-240/:278-293；`CancelRescanIntervalMs=1000`/`CancelRescanMaxMs=120000` :508-509；Kill :975-986、ForceWait :1051。
   - 场景：pending=1 后即使 loop 已清掉幽灵/无候选也不清 pending，`IsLaunchCleanupTerminal` 一直 false，每秒 GetProcessesByName/QueryProcessTable 空转到 120s 或新 gen（CPU低、无 WARN 刷屏、无 UI 阻塞）。deadline 只在每次 KillNewLaunchedProcess **前**检查；单候选 WaitForExit(3000)+WaitForSingleObject(5000) 最坏约 8s、多个同名可叠加，循环间隔名义 1s 会退化到 4~9s，最后退出可延至 ~128s+（软）。
   - 最小修：loop 发现无 self-parent 新候选/已清后清 pending=0（保持 Volatile/Interlocked 顺序），或在 deadline 前后/每进程后检查 elapsed；文档标软。不修：仅多余后台扫描/稍晚退出，无数据/UI 风险，非阻断。

6. **timeout/cancel 重复骨架、注释/参数名滞后与测试缺口** — timeout :193-241；cancel :245-295；`ShouldContinueCancelCleanup` 注释 :1074-1083；`ShouldKillPendingLaunch` shortcut :1063 仍写800ms；`SelfTest.EmbedDisplay.cs` :223-243。
   - 现状：两分支约50行复制，仅日志前缀/计时变量名不同；逐行核对当前语义一致（settled/pending 写入顺序、返回值、helper、requireSelfParent、generation、异常日志），无已发生漂移。但 :1078 形参仍名 `startCompleted`/注释写“startTask仍未完成”，实际两循环传 `IsLaunchCleanupTerminal(...)`；若被误改回直接传 `startTask.IsCompleted` 会复现旧缺陷。Round33 断言只测 helper 真值表；Round32/33 pending→loop 接力、timeout loop、Volatile、generation 停止、PID 复用均无自动行为测试，r32/r33 warm 不触发这些分支。
   - 建议：抽一个私有本地函数/静态 helper 统一 timeout/cancel 的“ContinueWith+立即清理+周期 loop”骨架（至少统一 pending/settled/log 顺序），更新两处过时注释/参数名；至少报告如实写清测试仅纯函数覆盖。不修：无即时 bug，纯可维护性/回归风险。

7. **`HasActuallyExited` 按 PID 重开只用于退出确认：PID 复用时假阴性日志，不误杀** — :1002-1018、:964-973、:1045-1048。
   - 场景：原进程已退出且 PID 被无关新进程复用→HasActuallyExited 对新进程 Wait 得 timeout→false→ForceTerminate 用原 ft，PID 打开新进程创建时间不符→跳过，不杀；日志却“HasExited=True 但未确认退出/终止失败或超时”，属假告警/多一次拒绝。若原进程仍活着，PID 不会被复用；stale HasExited 假 True 时 OpenProcess 仍是原进程→WAIT_TIMEOUT→false→ForceTerminate 用句柄 ft→正确。
   - 最小修：helper 优先用 `p` 自身 SafeHandle/Handle 等 0，或 OpenProcess 后先比对 GetProcessTimes 与 p.StartTime 再采信。不修：仅日志噪声/无效 fallback 调用，安全。

8. **generation 进程级 static 的保守副作用 + in-flight kill/adopt 微窗** — :81、adopt :95/:829-869、loop :232-234/:285-287、gen 校验 :918/:940、ShouldKill :1065-1072。
   - 场景：任意 host 的任意新 StartAsync（含不同 exe/adopt/locale）都递增全局 `_launchGeneration`，旧 cancel/timeout loop 下一 tick 即停，旧幽灵会失去剩余 pending 清理（迟到 ContinueWith 仍处理自己的 late Process）。另旧 loop 已过第二次 gen 校验/已在 KillOwnedProcessNow 阻塞时，新 StartAsync 递增并 adopt 同一旧幽灵（需可读路径+主窗口），in-flight kill 不能撤回，新会话接管后被杀。两者需多 host/极窄时序；单 host 快速重开新进程路径安全（新进程只在 increment 后创建，旧 loop 双校验会 break）。
   - 最小修（后续）：generation 按 exe/会话 key 或每会话 token；adopt 前检查该 exe 是否仍有旧清理在跑；in-flight 原子化需 JobObject/句柄级 ownership（已知不做）。不修：多 host 时旧幽灵可能多留/窄竞态理论上存在；r30/r31 未观测，非阻断。

9. **后台 Task/H 退出与线程池占用（既有结构限制）** — startTask :150、WhenAny :168、ContinueWith :197-221/:250-274、Task.Run loop :225-240/:278-293。
   - 循环是线程池后台 Task，H 进程退出即一起消失（无 JobObject），幽灵可能留到自行退出；H 保持打开时最长120s（软尾巴另算），有界。若 `Process.Start` 永不返回，该 Task.Run worker 线程被无限阻塞（无法取消），用户反复重试卡启动游戏会每次多占1个线程池线程；相应 ContinueWith/loop 闭包保留到进程结束。**未发现新增句柄泄漏**：QueryProcessTable snapshot/OpenProcess 均 finally CloseHandle（:1759/:1766/:1709-1712/:1020/:1056），循环 Process finally Dispose(:946)，late Dispose(:210/:263)。为既有/结构限制，非本轮回归。
   - 最小修（长期）：JobObject（shortcut 已排除）或专用线程跑可能卡死的 Process.Start；H 退出前有限等待清理。不修：当前单用户路径未见线程池耗尽，风险在有界说明内。

10. **ForceTerminate 仅单进程非树 + TryPickNewlyLaunched 信 HasExited 的附带影响** — :1028-1057（单进程 Terminate :1050-1053）；:892。
    - 场景：HasExited 假 True 分支绕过 `.NET Kill(true)` 只终止该 PID；不同名后代不会随树结束，周期 loop 只枚举同名 exe。TryPick 对已创建但假 True 的目标跳过（:892），会导致 45s+20s 吸收失败抛 Timeout；Round33 timeout loop 仍会清 self-child，故只无谓失败/延迟、不留孤儿（shell 见 #3）。
    - 可选修：TryPick 改为仅 Win32 确认退出才跳过；HasExited 假 True 分支后续补同根后代/JobObject（长期）。不修：已知边界，非阻断。

## 已确认正确/无需改（对应任务关注点）

- **timeout/cancel 当前无漂移：** 两分支 lateFt 仅 StartTime、KillOwnedProcessNow 核验、confirmed→日志已结束、false/异常→Volatile pending=1+未确认日志、Dispose try/catch、外层异常 WARN、finally settled=1、TaskScheduler.Default、立即 KillNewLaunchedProcess、Stopwatch+Task.Run loop、`IsLaunchCleanupTerminal` 与 `ShouldContinueCancelCleanup(terminalDone, gen, current, elapsed, max)` 均一致。timeout 循环不延迟 `throw TimeoutException`(:241)；timeout 与 cancel 互斥，不会并发双 loop。
- **completion/Volatile：** pending=1 写先于 finally settled=1，均 Volatile.Write；loop 先 task.IsCompleted 再 Volatile.Read(settled)!=0 再 pending!=0；release/acquire 保证看到 settled=1 必见 pending=1，不会提前停。task fault/cancel/no-result→finally settled=1、pending=0→terminal true 下 tick 退；late confirmed→同上；late unconfirmed→pending=1→loop 持续至 120s/gen；首 tick 若 ContinueWith 未跑完 settled=0→多扫一次无害，不会漏/死循环。
- **45s timeout 已建未发现：** 直接 parent==self 的进程即使 TryPick 因路径不可读/HasExited 假未发现，Round33 timeout loop 以 `requireSelfParent:true`+KillNew+HasActuallyExited 可按同名/PPID/快照/创建时间清（r30/r31 同机制）；可读路径者会在20s吸收期由 TryPick 接管；仅 shell 非 self/不可读见 #3。
- **generation/adopt：** :81 早于 :95 adopt 与 locale；任何新 StartAsync 使旧 loop 下一 tick 停（pending=1 也一样）；普通快速重开新进程安全；in-flight 微窗见 #8。
- **日志/PID/Dispose：** latePid/lateFt 在 Dispose 前取；confirmed/未确认/异常/Timeout 均按 KillOwnedProcessNow 实际结果与 detail 输出，不再虚报；HasActuallyExited detail 区分 87/0/0x102/其它；`IsLaunchCleanupTerminal` 真值表断言 (+1) 正确（Round31 既有4条未回退）。残余假日志仅 #7 与 #1 的 HasExited 信任路径。
- **资源：** 上述 CloseHandle/Dispose 已核；闭包/loop 有界（120s 或 gen/terminal）；H 退出线程池 Task 随进程结束（无 JobObject，shortcut 已知）；未发现确定性句柄泄漏。

## 未验/风险（如实）

- 本审查只读静态：未编译、未运行 Selftest/任何游戏/GTBox；1519/1519(H)/1516/1516(Debug) 来自提交说明未独立复核；行号为本 HEAD。
- **post-fix 真冷/timeout 实机未验：** R32/R33 的 settled/pending、`KillOwnedProcessNow(late)`、timeout 新 loop 仅静态+helper 断言；真实极冷 UTW 若 win32=5 复发是否120s内清、timeout 45s+迟到是否清幽灵、pending 循环是否被 gen 打断，需真机复验；现有 r31 后仅 warm（走 EndLaunchedProcess）。P1 幽灵风险未被证明根除，只是主路径加固。
- 未验场景：shell/elevated fallback 清理(#3)、StartTime 异常 ft0(#4)、HasExited 假 True 发生于会话 root/owned(#1)、PID 复用(#2/#7)、多 host 并发与 in-flight kill/adopt(#8)、H 退出后台 Task(#9)、线程池耗尽(#9)。已声明边界（JobObject/CreateProcess(SUSPENDED)、软 deadline、win32=5 创建卡住态、单进程 ForceTerminate、全局 gen 保守停止、微秒 TOCTOU）不作为新 finding。

## 证据行号索引（HEAD 8b58774c）

- `NativeEmbedSession.cs`：generation :81；adopt :95；shell :152-163；45s WhenAny :168；吸收 for :178-192；TryPick :876-900（HasExited :892）；timeout 分支 :193-241（ContinueWith :197-221，lateFt :205-206，pending :214，finally :220，immediate :222，loop :225-240，throw :241）；cancel :245-295（状态 :249，ContinueWith :250-274，lateFt :258-259，pending :267，finally :273，immediate :275，loop :278-293，throw :294）；主等待 HasExited :317；失败清理 :518-524；helper :1078-1083/:1089-1090；Stop :1255-1282；EndLaunchedProcess :1289-1313；Dispose :1315-1333；RegisterRoot :1396-1416；KillNew :906-950（curFt :925-927，gen :918/:940，ShouldKill :936）；KillOwned :957-987；HasActuallyExited :994-1021；ForceTerminate :1028-1057（ft0 :1033）；ShouldKill :1065-1072（shortcut :1063）；CleanupOwnedRemaining :1569-1613（HasExited :1588，actualFt :1589，Kill :1599）；TrackOwnedDescendants :1615-1637；CleanupOwnedForFailure :1667-1688；GetProcessStartFileTime :1702-1713；QueryProcessTable :1715-1768。
- `SelfTest.EmbedDisplay.cs`：Round31 HasActuallyExited 2条 + ShouldContinueCancelCleanup 2条 + Round33 IsLaunchCleanupTerminal 1条（约 :223-243）；无 timeout/pending 行为级自动断言。
- 参考：`docs\evidence\utw-cold-close-2026-12-23.md`、`utw-cold-cleanup-hardening-2026-12-23.md`（R31）、`utw-cold-cleanup-review-2026-12-23.md`、`utw-cold-late-cleanup-2026-12-23.md`+review(R32)、`utw-cold-timeout-cleanup-2026-12-23.md`+review(R33)；r30a/r31zein 证据在 `tools\compat-utw-coldclose\evidence\` 与 audit 目录；r32/r33 warm 证据仅覆盖正常 EndLaunchedProcess 路径。
- 本轮仅写本报告；未改产品/脚本/配置，未 commit/push/Release/签名/联网，未运行任何进程，未碰真实游戏与 H 库。
