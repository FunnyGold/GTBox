# #19 Corrupting 加载期/启动中关闭残留 P2 修复报告（Round23，2026-12-23）

> 子任务 chona-embed-fix-dev 完成源码实现与隔离真机矩阵（fresh Debug SHA256 `DE6D24BB0C6036DD298D5716BF377979F3695346FB3C504165CC1374C5B19B6B`，基于1.87.38+本改动）；主代理集成Rebuild Debug **1505/1505 PASS** 并按落盘日志/源码补写本报告。工具/原始日志在 `tools\compat-corrupting-close\`（`run-close-test.ps1`、`out-t1fix.log`、`out-t1fix2.log`、`out-t2fix.log`、`out-t3fix.log`、`out-warmfix.log`、`out-regfix.log`、`traces\*`）；旧诊断见 `docs\evidence\embed-close-during-load-2026-12-22.md`。

## 根因
- Round22 T1 已复现：加载/嵌入转换早期（t+3.24s）关宿主，trace `session pid=23032 embedded=False adopted=False killGame=False; Stop(False) after 4ms` → `gameGoneMs=-1 residualGamePids=[23032]`，游戏活到runner finally，hostGone3328ms。
- `NativeHostWindow.OnClosing` 旧逻辑 `killGame = s.IsEmbedded && !s.AdoptedExisting`：用户未点「脱离窗口」、也不是既存接管，但加载尚未完成 `IsEmbedded=False` → `Stop(false)` 只 Detach/Dispose，不结束本次自己启动的游戏 → 孤儿进程。
- 另一早期路径：`NativeEmbedSession.StartAsync` 尚未返回、`_session` 仍为 null 时 `OnClosing` 直接 return，没有取消/清理启动；Round22 `out-t1fix.log`（t+2.74s关闭，隔离游戏进程为空）留下 PID19736 到测试外。本轮实现 `_startCts`/取消清理覆盖该路径，但**最终真机三次加载关闭全部在session建立后，session-null取消分支只代码/编译验证，未独立真机验证**。

## 最小实现（3文件）
### `src\GTBox.App\NativeHostWindow.xaml.cs`（+30/-?）
- 字段 `_embedFailed` / `_startCts`。
- `ShouldEndGameOnHostClose(bool embedded, bool adoptedExisting, bool userDetached, bool embedFailed) => !adoptedExisting && !userDetached && (embedded || !embedFailed)`。语义：非接管、用户未主动脱离；已嵌入或未嵌入但嵌入未失败 → 关闭宿主结束本次启动的游戏。既存接管/用户脱离/嵌入失败退回外部窗口 → 不杀。
- `TryEmbedAsync` 维护 `_embedFailed`（超时或返回失败=true，成功=false）；成功时清 `_userDetached`。
- `OnClosing`：`_session` 为null（启动中）→取消 `_startCts` 返回；不为null → `ShouldEndGameOnHostClose(...)` 决定 `s.Stop(killGame)`；未嵌入但killGame记日志“宿主在游戏加载/嵌入完成前关闭：将结束本次启动的游戏进程”。同步等Stop最多8s，主窗照常返回。
- `StartAsync` 调用传 `startCts.Token`；finally清 `_startCts`。
### `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+182/-57）
- `StartAsync` 接取消Token；取消/超时路径用 `KillNewLaunchedProcess(game, exeName, snapshot)` 兜底：只结束“不在启动前PID/创建时间快照里 + 同名 + 父PID为本GTBox进程，或完整路径与本次exe一致”的新进程；每进程`Kill(entireProcessTree:true)`+Wait3000，异常只日志。对迟到返回的 `startTask` 挂 ContinueWith 兜底Kill/Dispose。取消catch内立即清理一次并Task.Delay(800)再清理一次，覆盖刚创建/不可见/路径暂不可读的进程。
- `Stop(true)` 抽出统一 `EndLaunchedProcess(Process, Hwnd, gracefulWaitMs=2500)`：已退出直接true；否则WM_CLOSE→WaitForExit(2.5s)→仍未退`Kill(true)`→WaitForExit(5000)→返回是否退出；异常只日志返回false。仍随后 `CleanupOwnedRemaining` 按创建时间核对清理本次账本；AdoptedExisting/不杀路径不变（只Detach）。
### `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+34，4条新断言）
- ShouldEndGameOnHostClose真值：已嵌入/加载中（未脱离/未失败/非接管）杀；接管/用户脱离/嵌入失败不杀。
- 合成不响应关闭的powershell子进程经宽限被Kill进程树（PASS pid=25780 exited=True）。
- 正常退出(cmd /c exit 7)的子进程不被改动、退出码仍7（PASS）。
- 中间态曾出现2条/1条断言失败（谓词未排除userDetached且测试首条含错参），由Chona修正最终谓词/断言；主代理最终集成 Rebuild Debug **1505/1505 PASS**（`gtbox-audit-20261218\round43-selftest-debug3\logs\selftest-20261223-023342.log`）。

## 隔离真机矩阵（fresh Debug DE6D24BB…9B6B；隔离data/副本；无并发）
| 用例 | 日志 | 关闭时点/阶段 | 结果 |
|---|---|---|---|
| t1fix2 | out-t1fix2.log | t+2.59s 加载期（游戏PID22664已见） | gameGone/hostGone/mainForeground **3205ms**；residual=[]；主窗visible、own fg；finally清H PID18884 |
| t2fix | out-t2fix.log | t+1.40s 加载期（PID8448已见） | **3192ms**；residual=[]；主窗回前own fg；finally清H PID22060 |
| t3fix | out-t3fix.log | 首次见进程后50ms，约t+1.34s 加载期（PID17232；H已打“嵌入宽高比”，session已建、IsEmbedded=false） | **2881ms**；residual=[]；主窗回前own fg；H日志“强制结束进程树 PID=17232”；finally清H PID26776 |
| warmfix | out-warmfix.log | 暖启动嵌入后关闭（H PID21216） | **974ms**；residual=[]；主窗回前own fg |
| regfix | out-regfix.log | Unity回归 RuralHomecoming (ruralhome) 嵌入后关闭 | H PID26568、游戏Rural Homecoming.exe PID27360+UnityCrashHandler20636；t+3.06s嵌入UnityWndClass title Rural Homecoming 1264×711；t12/t20子窗luma38.92/39.00、colors426稳、正常菜单；关 **1592ms**；residual=[]；不误杀 |

- 早期初版 `out-t1fix.log`（t+2.74s关，PID19736孤儿）是修复前中间状态，已清理；最终矩阵覆盖该启动中场景（t3fix）。
- 主窗均返回`appAlive=True mainAfter.visible=True`，隔离游戏进程无残留。

## 边界/风险（如实）
1. **真实首次约68s杀软扫描慢启动未在修复后直接复现**：本轮三次加载关闭t+1.34–2.59s实际都在session已建立后（H日志已打嵌入宽高比），命中的是IsEmbedded=false漏杀分支；session-null取消/KillNewLaunchedProcess分支只代码/编译验证，未独立真机验证。原始68s冷启残留高度吻合同一`killGame=False`根因，但未用68s实轮重测闭环。不能宣称所有冷启长加载/session-null启动中关闭均已实测。
2. **800ms延迟重试竞态**：`KillNewLaunchedProcess`判定=同名+父PID本GTBox进程或完整路径一致+不在启动前快照；若取消/关闭后约0.8s内用户手工快速重启同一路径游戏（父为explorer但完整路径一致），延迟任务理论上可能误杀新实例；后续应收紧为仅parent==self或限定startTask未完成期间/取消代次，本轮未真机诱发。
3. AdoptedExisting/UserDetached/embedFailed不杀仅合成断言覆盖，未逐一真机点「脱离窗口」/接管；`StartAsync`取消与迟到task的调度竞态未做穷举单测也未独立真机触发session-null分支，只有编译/代码验证；异常只日志不阻塞主窗关闭。
4. 仅Godot4.7.2 #19与Unity RuralHomecoming隔离副本真机；未逐一回归其它引擎/全部SL样本/未测真实用户数据。未commit/push/Release/签名；产品编译/集成/H验收见release-notes-1.87.39。
