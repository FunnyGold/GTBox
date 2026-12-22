# 冷启/加载期关闭宿主残留游戏进程（#19 Corrupting）：task-169 诊断与回退报告

日期：2026-12-22 ~ 2026-12-23；仓库基线 HEAD `e565b9fe`（1.87.37）；H 安装版 `1.87.37+de5d8df9`；任务 task-169（Round22）。

**结论（如实）：未交付产品修复。**
- 原始 P2（H1.87.37 首次冷启约 68s、加载末约 70s 关闭后 `gameGoneMs=-1`、PID368 活到 runner finally）**未能直接复现**：新复制路径的首次启动仍是热启（嵌入约 10.5s），嵌入后 1s 关闭均正常退出（gameGone 891/901ms、残留 0）。
- 但本轮隔离 Debug + 临时 trace **复现了一个明确的产品关闭清理缺陷（T1）**：宿主在“已拿到会话但尚未嵌入完成”的加载期被关闭时，`NativeHostWindow.OnClosing` 用 `killGame = s.IsEmbedded && !s.AdoptedExisting` 判成 `False` → 只 `Stop(false)`（Detach/Dispose）→ **本次自己启动的游戏进程不被结束**，`gameGoneMs=-1`、PID 活到 runner finally。这与原始冷启 P2 的现象一致，是原始 P2 的强候选根因（冷启嵌入转换时的 `IsEmbedded=false` 窗口），但原始 68s 冷启时序未复现，不能宣称已闭环。
- 曾写出候选最小修（见 §3）但**未完成构建/真机验证**；为避免把未验证改动带入 1.87.38，收官前已 `git checkout -- src/GTBox.App/NativeHostWindow.xaml.cs src/GTBox.Core/Runtime/NativeEmbedSession.cs` 回退到 HEAD，两文件 diff 为空。临时 `GTBOX_CLOSE_TRACE` 埋点随回退一并删除。未改其它引擎/版本、未 commit/push/Release/签名、未动原件/H 真实库数据、未联网。

## 1. 原始 P2 证据回顾（仅只读）
- `library5\logs\r13-host-corrupting.log`、`library5\evidence\corrupting-h18736\result.json`（H1.87.36 冷启，H PID19000）：t8~t60 六时点 `processes=[]`、H 仅浅色占位页；约注入后 68s 才出现嵌入日志 `嵌入宽高比：客户区 1.816，窗口 1.766…`；22:41:51.297 点宿主关闭 → `hostGoneMs=6533 mainForegroundMs=6533 returnedToMain=True ownPid=True`，但 `gameGoneMs=-1`、`residualGamePids=[368]`（`Corrupting_your_Guild_Demo_0.3.exe --resolution 1264x711 --windowed`，ParentProcessId=19000），到 runner `finally` 才被带外强杀。
- H 数据日志（`library5\data\corrupting-h18736\logs\gtbox-20261222.log`）关闭前只有 2 行：`[接管检查] 扫描…未命中`、`启动前快照…`，以及 `嵌入宽高比…`；**没有** `会话进程未响应关闭请求，强制结束进程树 PID=…` 之类的 Stop 强杀日志。这提示关闭时 `killGame` 可能为 False（只走了 `Stop(false)`）或强杀分支未执行，而非 Kill 被拒。
- warm 对照 `corrupting-h18736-long`：嵌入 t+8.45s，关闭 gameGone/hostGone/mainFg=1415ms，无残留。
- 结论：PID368 是本次 NativeEmbedSession 自己启动并持有的游戏进程（Parent=H PID19000，非 runner 启动）；旧逻辑下如果 `IsEmbedded=false` 且非接管，`OnClosing` 会传 `killGame=false`，产品不负责结束，最后只剩 runner `finally` 强杀。

## 2. 本轮隔离复现与 trace（Debug 临时插桩；产品文件已回退）
工具/证据：`tools\compat-corrupting-close\`（`run-close-test.ps1` 复制自 triage5 runner，新增 `-HostExe`/`-CloseAtSec`/`-CloseAfterEmbedMs`/`-GameRoot` 与样本键 `corruptingcold`；日志与 trace 在根目录及 `evidence\`）。

| 轮次 | 对象/关闭时机 | 结果 | trace 关键行 |
|---|---|---|---|
| cold1（`out-cold1.log`, `traces/cold1-trace.log`） | 原 `library5\games\corrupting` 副本（-GameRoot 未生效，实际热启），嵌入检测 t+9.10s 后再等 1s 关闭（t+10.46 计划，约 t+11.17 实际点关闭） | gameGone=891ms / hostGone=891ms / mainFg=891ms，回主窗，残留 0 | `OnClosing enter; session pid=22448 embedded=True adopted=False killGame=True; Stop enter killGame=True … WM_CLOSE wait2500 exited=True (555ms); Cleanup skip pid=22448 excludePid=22448; Stop(True) returned=True after 592ms` |
| cold2（`out-cold2.log`, `traces/cold2-trace.log`） | 新复制完整路径 `library5\games\corruptingcold\Corrupting_your_Guild_Demo_0.3.exe`（1,450,635,952B，新路径首次启动，望模拟冷启） | 游戏进程 t+3.08s 已出现、子窗检测 t+10.51s（**仍热启，未复现 68s 冷启**）；嵌入后 1s 关闭：gameGone=901ms / hostGone=1454ms / mainFg=1454ms，回主窗，残留 0 | `OnClosing enter; session pid=16264 embedded=True adopted=False killGame=True; Stop enter … WM_CLOSE wait2500 exited=True (787ms); Stop(True) returned=True after 824ms` |
| **T1（`out-t1.log`, `traces/t1-closeat2.5.log`）** | 原 `corrupting` 热启，在加载/嵌入转换早期关闭：`-CloseAtSec 2.5`（实际 t+3.24s 到点、t+4.1s 点宿主关闭）；游戏 PID=23032 于 t+1.24s 出现，关闭时尚未嵌入完成 | **失败复现**：hostGone=3328ms / mainFg=3328ms（回主窗），但 **gameGoneMs=-1，18s 观察期后 `residualGamePids=[23032]`，直到 runner finally 才强杀 PID23032**；hostGone 本身含约 3.3s UIA/关闭链路耗时（OnClosing 实际只耗时 4ms） | `00:40:12.144 OnClosing enter; 12.145 session pid=23032 embedded=False adopted=False killGame=False; 12.148 Stop enter killGame=False adopted=False pid=23032 hwnd=0xD089A embedded=False; 12.150 Stop exit; Stop(False) returned=True after 4ms` |

T1 证明：**`OnClosing` 把“尚未嵌入完成”误当成“不应结束游戏”**。当 `_session` 已创建（StartAsync 已拿到窗口）但 `TryEmbedAsync` 尚未完成、`IsEmbedded` 仍为 false 时，用户关闭宿主 → `killGame=False` → `Stop(false)` 仅 `Detach()/Process.Dispose()`，游戏进程被留给孤儿。原始冷启 68s 后 1.4s 关闭正处于“窗口刚出现/嵌入转换中”的同类窗口，且 H 数据日志无强杀日志，与该路径吻合；但 cold1/cold2 均热启快嵌入，未复现 68s 冷启，故原始冷启 P2 仍保持“未闭环/待复现”。

## 3. 已设计但未保留的候选最小修（供后续 owner）
（此节只是方案记录，**未在仓库中生效**；was written then reverted，未做最终构建/真机/selftest 验证。）
1. `NativeHostWindow`：新增 `bool _embedFailed`（TryEmbedAsync 开始置 false、超时 `done != task` 与 `ok=false` 置 true、成功置 false），并加纯函数：
   ```csharp
   internal static bool ShouldEndGameOnHostClose(bool embedded, bool adoptedExisting, bool userDetached, bool embedFailed)
       => !adoptedExisting && (embedded || (!userDetached && !embedFailed));
   ```
   `OnClosing` 用它替代 `killGame = s.IsEmbedded && !s.AdoptedExisting`：已嵌入照旧杀；启动/加载中（`IsEmbedded=false` 且没点「脱离窗口」、也没嵌入失败）也传 `killGame=true`；接管既存进程、用户手动脱离、嵌入失败退回外部窗口保持原行为不杀。仍需保证 `OnDetached` 的 `_userDetached=true` 与重嵌入成功清零既有逻辑不变。
2. `NativeEmbedSession.Stop(true)`：把现有“WM_CLOSE → WaitForExit(2500) → 仍在则 Log.Info + `Process.Kill(true)` + WaitForExit(5000)”抽为 `internal static bool EndLaunchedProcess(Process, IntPtr hwnd, int gracefulWaitMs = 2500)`（已退出直接 true；异常 `Log.Warn`；返回是否退出），`Stop(true)` 调它后再走现有 `CleanupOwnedRemaining(_launch, targetAlive ? 0 : pid)`（保留按创建时间/PID+快照归属、不按名杀、不误杀复用 PID）。这样即使关闭时 `IsEmbedded=false`，也能礼貌关→宽限→强杀整棵本次启动进程树，保证有界退出与主窗及时回前。
3. 自检建议（未落地）：`ShouldEndGameOnHostClose` 四类真值断言；spawn 合成子进程 `powershell -NoProfile -NonInteractive -Command "Start-Sleep -Seconds 30"` 调 `EndLaunchedProcess(proc, IntPtr.Zero, 200)` 断言有界被 Kill 且 HasExited；spawn `cmd /c exit 7` 自然退出后断言 helper 直接返回 true 且退出码仍 7（正常退出不动）。
4. 仍需验证：T1 场景修复后 gameGone 有界（≤~5s，含 2.5s 宽限）、残留 0、主窗回前；warm 嵌入后关闭回归；Unity/MZ 正常关闭回归；全量 selftest；并争取真机复现 68s 冷启（如可清隔离 Defender/文件扫描缓存或用更慢首次 I/O）后关闭验证。以上均**未完成**，故不交付代码。

## 4. 本轮实际执行/清理与未验项
- 实际动作：读取旧证据/代码；复制 1.45GB exe 到 `library5\games\corruptingcold\`（首次仍热启，未得到 68s 冷启）；Debug 临时 trace 构建只用于 cold1/cold2/T1；完成后两产品文件回退 HEAD（diff 空），临时 `GTBOX_CLOSE_TRACE` 埋点全部删除，`tools\compat-corrupting-close\build-debug` 已删除。
- 保留：`tools\compat-corrupting-close\run-close-test.ps1`、`add_sample.py`、`out-cold1.log`、`out-cold2.log`、`out-t1.log`、`traces\*.log` 及其 `evidence\` 副本。外部隔离数据目录 `library5\{data,home,evidence}\corrupting*-cold1|t1|cold2` 与额外副本 `library5\games\corruptingcold` 为测试产物（非 H 真实库/原件）。
- 未执行：最终 patch 构建、修复后真机 T1/warm/Unity/MZ 回归、全量 selftest（HEAD 源码已回退，selftest 维持既有约 1501 基线；本轮未跑）；原始 68s 冷启失败仍未复现。H1.87.37/runners 只读未改；自己启动的 GTBox/Corrupting 进程每轮均由 runner 关闭/清理，收尾 `Get-CimInstance` 无残留。
- P2 状态：**未闭环**；已定位一个可复现的产品清理缺陷 T1 + 候选最小修设计，待下一轮验证；原始冷启 P2 保持“待复现”。
