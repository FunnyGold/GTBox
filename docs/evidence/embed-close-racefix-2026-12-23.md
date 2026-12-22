# Round24：收窄 800ms 延迟重扫归属判定（#19 关闭清理竞态）报告

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `a8237eb8`（1.87.39，H `1.87.39+7601412e`）；任务 task-175。
**结论：采纳最小收窄改动（只改 `NativeEmbedSession.cs` + `SelfTest.EmbedDisplay.cs`）。** `KillNewLaunchedProcess` 增加 `requireSelfParent` 参数；800ms 延迟重扫只杀 **PPID==当前 GTBox 进程** 的新进程（`Task.Delay(800); KillNewLaunchedProcess(..., requireSelfParent: true)`）；立即取消清理与 45s+迟到超时清理仍保持“PPID==本进程 或 完整路径一致”的兼容判定。全量 selftest 通过；fresh Debug 直接对真实 `E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe`（未复制、无额外备份）验证加载期关闭与实际游戏窗口嵌入后 warm 关闭均 residual0。另如实记录：首轮真实启动恰逢进程卡在创建早期（WMI `ExecutablePath=null`）时，取消清理的 `Kill(true)` 未在数秒内让该进程消失（最终由 runner finally 强杀），原始冷启 P2 风险仍在，见 §4。

## 1. 代码改动（无临时 trace）
### `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+31/-18 行）
- 新增纯判定函数：
  ```csharp
  internal static bool ShouldKillPendingLaunch(bool seenInSnapshot, long snapshotFt, long currentFt,
      int parentPid, int selfPid, bool pathMatchesExe, bool requireSelfParent)
  {
      if (seenInSnapshot && (currentFt == 0 || currentFt == snapshotFt)) return false; // 启动前既有/不明
      if (selfPid > 4 && parentPid == selfPid) return true;                             // GTBox 直接派生的本次子进程
      if (requireSelfParent) return false;                                              // 延迟重扫只认上面这种
      return pathMatchesExe;                                                            // 立即/超时清理兼容 shell 启动
  }
  ```
- `KillNewLaunchedProcess(GameEntry, string exeName, LaunchSnapshot, bool requireSelfParent = false)`：逐候选改为调用 `ShouldKillPendingLaunch`；父 PID 取自 `QueryProcessTable()`（Toolhelp `th32ParentProcessID`，Windows 下父退出后孙/孤儿的 PPID 仍是原父 PID，故取消后立刻重扫仍能认出本次子进程）；路径匹配仅在可读 `MainModule.FileName == game.ExePath` 时成立。日志区分：立即/超时为 `启动中取消/超时：结束本次仍在创建的进程 PID=…`；延迟重扫为 `启动中取消/超时（延迟重扫）：结束仍归属本次启动的子进程 PID=…（父 PID=…）`。
- 调用点（现文件行号）：L207（45s+迟到超时路径后）= 默认 `false`；L229（取消 catch 立即清理）= 默认 `false`；**L231（延迟 800ms）= `requireSelfParent: true`**，并带注释：“延迟重扫只认 PPID==本 GTBox 的新进程：取消后 ~0.8s 内用户从 explorer 手工重启同路径 exe 时，父 PID 不是本进程，不误杀”。
- `shortcut:` 注释说明：延迟重扫以 PPID 归属；若以后需要接管 shell 启动（父非本进程）的取消清理，再按显式启动器 PID 归属。未删除延迟清理，未改变 `EndLaunchedProcess`（WM_CLOSE→2.5s 宽限→`Kill(true)`→WaitForExit(5000)）与账本清理。
### `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+11 行，2 条新断言）
- 「延迟重扫只认本进程子进程（不误杀 explorer 快速重启的同路径 exe）」：`ShouldKillPendingLaunch(false,0,123,500,500,false,requireSelfParent:true)==true`（PPID==self 即使路径读不到也杀）；`(false,0,123,999,500,pathMatches:true,requireSelfParent:true)==false`（父非 self，即使路径一致，延迟重扫跳过）；同一参数 `requireSelfParent:false` 返回 true（立即清理仍覆盖 shell 启动）。
- 「启动前既有/创建时间不可证明新建/不同路径的进程不清理（立即与延迟重扫一致）」：覆盖快照同 PID+同创建时间、创建时间不可读、父非 self 且路径不一致、以及快照同 PID 但创建时间不同且父非 self（延迟模式）均为 false。
### `tools\compat-corrupting-close\run-close-test.ps1`（测试工具）
- 修复 `-GameRoot` 一直被忽略的 bug：PowerShell 变量大小写不敏感，原 `$GameRoot` 参数会被 `$gameRoot = Join-Path …` 覆盖（旧 cold1 实际跑到 library5 副本即此原因）。现先 `$gameDirOverride = $GameRoot` 再赋值，`if ($gameDirOverride) { $gameRoot = … }`。
- 关闭观察：新增按 exe 名 + 隔离/真实游戏目录路径（`ExecutablePath` 或 `CommandLine`）识别的 `namedGameProcesses` / `actualGameGoneMs`；循环退出条件要求 `actualGameGoneMs>=0`，after 快照在 finally 前记录；finally 兜底也清理命名匹配的本次游戏进程。避免 WMI `ExecutablePath=null` 时把“其实还活着的早期创建进程”误报为 residual 0 / gameGone 小。
- 未修改 `compat-library-triage5` 原 runner、未改其它引擎/版本；未改 H 安装版/真实库数据。

## 2. 自检（fresh Debug，隔离数据目录）
- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -o tools\compat-corrupting-close\build-debug`，0 错误。
- 全量 selftest（`--selftest`，独立 `GTBOX_DATA_DIR=tools\compat-corrupting-close\selftest-data-r24`、独立 APPDATA/TEMP；日志归档 `tools\compat-corrupting-close\evidence\selftest-r24-1503pass.log`）：
  ```
  selftest exit=0
  结果：通过 1503 / 1503  ✔ 全部通过
  [PASS] 关闭清理：已嵌入或加载中（未脱离/未失败/非接管）应结束本次启动的游戏 — ok
  [PASS] 关闭清理：接管的既存进程/用户脱离/嵌入失败不结束游戏 — ok
  [PASS] 关闭清理：不响应关闭的合成子进程在宽限后被结束进程树 — pid=15172 exited=True
  [PASS] 关闭清理：已正常退出的合成子进程不被改动（exit=7） — exit=7
  [PASS] 关闭清理：延迟重扫只认本进程子进程（不误杀 explorer 快速重启的同路径 exe） — ok
  [PASS] 关闭清理：启动前既有/创建时间不可证明新建/不同路径的进程不清理（立即与延迟重扫一致） — ok
  ```
  注：这些是本次新构建的实测总数 1503（含本轮新增 2 条；task-171 报告时本机隔离运行为 1501，lead 另一并行构建为 1505，计数随并行源码略有差异，均全绿）。置信边界：800ms 内用 **explorer 手工重启同路径 exe** 的真实竞态未能在自动化里诱发，已用 `ShouldKillPendingLaunch` 纯函数断言覆盖“父非 self+路径一致在延迟模式被跳过、在立即模式允许”；实际延迟调用点带 `requireSelfParent: true` 已代码核对（L231）。

## 3. 真机直接测试真实游戏（不复制、不额外备份）
- 被测真实 exe：`E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe`（1,450,635,952B，Godot 4.7.2）；runner `-Key corrupting -GameRoot 'E:\Other\Game\F95Zon\完结'` 后 `result.json.gameExe` 确认是该真实路径。未复制游戏/未做备份；GTBox 数据/APPDATA/TEMP 隔离在 `H:\File\DeepSeek\gtbox-compat-20261221\library5`。H 安装版 1.87.39 只读用作来源对照，实测用的是我们 fresh Debug 构建。
- 证据日志：`tools\compat-corrupting-close\{out-r24early.log,out-r24early2.log,out-r24warm.log}` → `evidence\` 副本；外部 `library5\evidence\{corrupting-h18737-r24early,corrupting-h18737-r24early2,corrupting-h18737-r24warm}`。

| 轮次 | 时机 | 结果 |
|---|---|---|
| **r24early2（新构建，通过）** | 真实 exe；首次看到游戏进程（PID11168，真实路径）后 50ms 触发关闭（计划 t+1.30s；实际点击 06:38:48.140，t≈3.1s） | before-close 进程：GTBox#16252 + Corrupting#11168；runner `embedded=null`；H 数据日志 `[06:38:46] 嵌入宽高比…`（Embed 已开始、session 已建、尚未嵌完）→ `[06:38:50] 会话进程未响应关闭请求，强制结束进程树 PID=11168`（走 `ShouldEndGame→Stop(true)` 强制清理）；**gameGoneMs=2965 / actualGameGoneMs=2953 / hostGoneMs=2965 / mainForegroundMs=2965 / returnedToMain=True / observeMs=3800**；after `namedGameProcesses=[]`；finally `killedGamePids=[]`；收尾无 GTBox/Corrupting 进程。 |
| **r24warm（新构建，通过）** | 真实 exe；嵌入选定后 800ms 关闭（程 PID9200 t+0.66s；嵌入检测 t+7.61s `Engine` 子窗；点击 06:40:50.341） | **gameGoneMs=934 / actualGameGoneMs=922 / hostGoneMs=934 / mainForegroundMs=934 / returnedToMain=True / observeMs=1782**；after 命名残留 0；finally `killedGamePids=[]`；H 数据日志无强制结束行（WM_CLOSE 礼貌退出）。 |
| **r24early（新构建，首次真实冷启尝试，暴露风险）** | 真实 exe 首次启动卡在创建早期（Win32/CreateProcess 疑似被安全软件扫描阻塞）：提前关闭（实际点击 06:34:42.725；before-close 进程只有 GTBox#18532，游戏进程尚未在进程表可读路径中出现） | runner 新版命名检测在关闭后 +365ms 已看到 `namedGamePids=[16196]`（ExecutablePath=null，CommandLine=真实 exe，Parent=18532）；关闭后 +1.6s 的 after 快照 `namedGameProcesses=[{PID16196, Parent=18532, ExecutablePath=null}]` **仍活着**；H 日志有 `[06:34:42] WARN 启动中取消/超时：结束本次仍在创建的进程 PID=16196` 与 `[06:34:46] WARN 启动中取消/超时（延迟重扫）：结束仍归属本次启动的子进程 PID=16196（父 PID=18532）`（说明延迟重扫也命中了 PPID==GTBox 的本次子进程，未被收窄误排除）；但直到 runner `finally`（06:34:46.607，`killedGamePids=[16196]`）进程仍在，由测试脚本 finally 强杀 → **该轮取消清理未及时消灭卡创建进程；未通过**。 |

## 4. 未验证边界、风险与结论
1. **800ms 竞态收窄已验证逻辑**：延迟重扫 `requireSelfParent:true` 只接受 `PPID==当前 GTBox`；explorer 手工重启的同路径 exe 父是 explorer，即使路径一致也不会被延迟重扫杀掉（纯函数断言覆盖）；立即/超时清理保留路径匹配以兼容 shell 启动。残留极小窗口：取消 catch 的**立即清理**（非延迟）若恰好在用户 explorer 重启同路径实例已出现时运行，仍可能因路径匹配命中；该窗口为毫秒级、且为保留 shell 启动取消覆盖的取舍，本轮未实测。
2. **r24early 暴露的新/旧风险（重要）**：真实 exe 首次启动被卡在进程创建早期（1 线程/CPU0/WS2.1MB、WMI 路径不可读，与 task-169 的 PID19736 同型）时，关闭宿主取消后 `KillNewLaunchedProcess` 虽然两次命中（立即 + 延迟重扫，父 PID=本 GTBox、快照外、同名）并打 WARN，但进程在关闭后 1.6s 的 after 快照仍存活，最终靠 runner finally 的 `Stop-Process -Force` 才消失。可能原因：早期创建态进程上 .NET `Process.Kill(true)` 阻塞在 `WaitForExit(3000)` 或抛异常被空 catch 吞掉（非延迟判定逻辑问题——延迟重扫日志证明其按预期命中，非竞态误杀）。**本轮未修此问题**（不在收窄任务范围）；原始“68s 冷启加载末关闭残留”P2 仍未闭环，后续应单独诊断该状态下 `Kill(true)` 行为（记录异常/不吞、或改用非树 Kill/Win32 TerminateProcess 兜底并验证），并注意延迟 Task 在阻塞期间可能被拖延。
3. r24early2/r24warm 覆盖的是“session 已建但 `IsEmbedded=false` 的加载期关闭”和“已嵌入后关闭”；`_session==null` 的取消路径仅在 r24early 冷创建态被触发过，且结果为上述“未及时杀掉”。
4. 其它未做：其它引擎回归、H 安装版真机、原始 68s 冷启复现、800ms 内真实 explorer 手工重启竞态复现。H 真实库数据/原件未动；未 commit/push/Release/签名；未联网。

## 5. 文件与清理
- 修改：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`、`tools\compat-corrupting-close\run-close-test.ps1`（+ `ensure_bom.py` 沿用）。`git diff --stat` 产品两文件：`+42/-18`（`NativeEmbedSession.cs` 49 行改动、`SelfTest.EmbedDisplay.cs` +11）。
- 证据：`tools\compat-corrupting-close\evidence\{out-r24early.log,out-r24early2.log,out-r24warm.log,selftest-r24-1503pass.log}` 及旧轮次证据；外部 `library5\{evidence,data,home}\corrupting-h18737-{r24early,r24early2,r24warm}`。
- 临时 `tools\compat-corrupting-close\build-debug` 与隔离 `selftest-data-r24` 工作产物已清理（日志已复制保留）；收尾核对无本轮遗留 `GTBox.exe` / `Corrupting_your_Guild_Demo_0.3.exe` 进程。
