# GTBox 1.88.44 更新说明（Round73；本地构建，未 push/未 Release）

## G4.3：游戏退出/异常退出线索指标
- `EmbedMetrics` 新增 `exit` 事件：
  - 字段 `exit_code`（`EmbedLaunchMetric.ExitCode`）；`TryRecordGameExit(gameId, engineId, exitCode, stage, path)`。
  - 只在宿主确认“游戏自行退出”（`NativeHostWindow.HandleGameExited`，非用户关闭宿主）时记录；stage=`runtime`（启动完成后）或 `startup`（启动完成前）。
  - `exit_code=0` → `ok=true`；非零（或读取失败记为 -1）→ `ok=false`，仅作为异常退出/崩溃线索，**不等同于确认崩溃**。
- 汇总 `EmbedMetricsSummary` 新增 `Exits/ExitOk/ExitNonZero`；`Stops` 只统计 launch/writeback/exit 之外的停止事件；`embed-metrics` 文本/JSON 输出退出汇总与 `[exit]`/`[EXIT-NONZERO]` 行（含 `exit_code`）。
- `NativeHostWindow.HandleGameExited`：通过 `HasActuallyExited` 确认后记录指标（含 stage），再走原有启动失败或自动关闭宿主逻辑；退出码读取失败时记 -1 并保持原日志 `exit=?`。
- `SelfTest.EmbedMetrics`：加入正常/非零退出记录与汇总断言（与停止/回写分开计数）；总数 +1 条 Check。
- `tools/owned-embed-ui-smoke/owned-ui-smoke.ps1`：新增 `game-exit` 模式与 `-AuditDir` 参数；强制结束游戏进程后等待宿主自动关闭，并校验 `embed-metrics.jsonl` 中 `kind=exit`、`exit_code≠0`、`ok=false`。
- 退出后清理修正：`NativeEmbedSession.RecordStopMetric` 在 `Stop(true)` 前用 `HasActuallyExited` 确认进程是否已退出；已退出→`stop_exited`（`TryRecordStopExited`），不再误记 `stop_kill`；Summary/CLI 增加 `StopExited`（文本显示“已退出清理”）；UI `game-exit` 额外断言 exit 后无 `stop_kill` 且有 `stop_exited`。

## 实测
- Debug selftest **1748/1748 PASS**（`r214-game-exit-metrics\selftest-debug2\logs\selftest-20261228-165742.log`）。
- 从干净 HEAD ca5f5a5a 重建 publish+setup 成功；H 安装 `1.88.44+ca5f5a5a89606353366b8f9dde8435c1c15fe5fc`；H release selftest **1747/1747 PASS**（`r214-game-exit-metrics\h-selftest2\logs\selftest-20261228-170402.log`）。
- 真实 WPF UI `game-exit`（修复后复跑）：强杀嵌入中的 GoingFlat（appPid=24836/gamePid=18336），`killed=True/gameGone=True/hostGone=True/stopKillAfterExit=False/stopExitedSeen=True/gameDirUnchanged=True/ok=True`；指标 `launch`→`exit(exit_code=-1,stage=runtime)`→`stop_exited(cleanup)`；H CLI `停止 1 次：kill 0…已退出清理 1`、`游戏自行退出 1 次：退出码0 0，非零/未知 1`。
- 真实 WPF UI `close` 回归：appPid=36764/gamePid=25068，`hostGone=True/gameGone=True/ok=True`；指标 `launch`→`stop_kill`，无 `exit`；CLI `停止 1 次：kill 1`。
- 本地镜像/dist 同步 1.88.44；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 边界
- 非零退出码/被强制结束只是异常退出线索，不能区分崩溃、任务管理器结束、系统关机等；不冒充崩溃确认。
- 只在 `NativeHostWindow.HandleGameExited` 路径记录，不覆盖 harness/其它宿主/`s.Stop(kill)` 主动关闭路径。
- 仍不含动态覆盖指标；JSONL 不轮转；仅单机离线；未测魔女；仅合成/GoingFlat 测试，未改真实游戏原文件；未 push/Release/签名。证据：`docs/evidence/round214-game-exit-metrics-2026-12-28.md`。
