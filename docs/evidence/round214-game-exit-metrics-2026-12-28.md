# G4.3 游戏退出/异常退出线索指标（2026-12-28，Round73）

- 起点：H 安装 1.88.43+ea552829cadd66aab9eb86db346daf1d41c62a3f（commit ea552829）；本轮产品推进到 1.88.44（本地，未 push/未 Release/未签名）。
- 目标：为 G4.3 “崩溃”维度提供可观测线索：区分“用户关闭宿主”与“游戏自行退出”，记录退出码，并纳入指标汇总。

## 1. 代码改动
- `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - `EmbedLaunchMetric` 新增 `exit_code`；summary 末尾新增 `Exits/ExitOk/ExitNonZero`。
  - 新增 `TryRecordGameExit(...)`：kind=exit；Ok=(exitCode==0)；Note=`stage=<stage>;exit=<code>`。
  - 新增 `IsExit`；`IsStop` 排除 exit；`Summarize` 统计 exits/exitOk/nonZero，`Stops` 不再误计 exit。
- `src/GTBox.Core/CommandLine/EmbedMetricsCommand.cs`：文本输出退出汇总行（注明仅线索、不等同崩溃确认）；recent 标记 `[exit]`/`[EXIT-NONZERO]` 与 `exit_code`；JSON 自动含新字段。
- `src/GTBox.App/NativeHostWindow.xaml.cs`：`HandleGameExited` 在确认退出后读取 `ExitCode` 并调用 `TryRecordGameExit`（stage=startup/runtime），随后保留原有启动失败/自动关闭宿主逻辑；读取失败用 -1 并保持 `exit=?` 日志。
- `src/GTBox.App/SelfTest.EmbedMetrics.cs`：新增正常退出（0/runtime）与非零退出（-1/startup）记录；断言 exits=2/exitOk=1/exitNonZero=1 且 stops=2/writebacks=2 不混计；+1 条 Check。
- `tools/owned-embed-ui-smoke/owned-ui-smoke.ps1`：支持 `-Mode game-exit` 与 `-AuditDir`；强制结束游戏 PID 后等待宿主关闭与指标行校验。
- 步骤2（真实 UI 首跑发现后修正）：`NativeEmbedSession.RecordStopMetric` 对 `killGame` 且非 adopted 的停止事件先用 `HasActuallyExited` 核验；若游戏已退出，记录 `stop_exited`（新增 `EmbedMetrics.TryRecordStopExited`）而非 `stop_kill`；`EmbedMetricsSummary` 末尾新增 `StopExited`，CLI 停止行增加“已退出清理”；自测加入 `stop_exited` 记录并断言 Stops=3/StopExited=1/StopKill=1。

## 2. 验证
### 2.1 Debug / H 门禁
- 构建 CLI/App exit0；Debug selftest **1748/1748 PASS**（`r214-game-exit-metrics\selftest-debug2\logs\selftest-20261228-165742.log`）。
- 从干净 HEAD ca5f5a5a 重建 publish+setup 成功（1.88.44）；H 安装 `1.88.44+ca5f5a5a89606353366b8f9dde8435c1c15fe5fc`（GTBox/CLI 一致）；H release selftest **1747/1747 PASS**（`r214-game-exit-metrics\h-selftest2\logs\selftest-20261228-170402.log`）。

### 2.2 真实 WPF UI game-exit（修复后复跑）
- 脚本 `r214-game-exit-metrics\owned-ui-smoke.ps1`（来自 tools，-Mode game-exit，隔离数据根 `gtbox-compat-20261221\embed\owned-default-game-exit`）。
- 流程：默认 OwnedLaunch 嵌入 GoingFlat → 强杀游戏 PID 18336 → 宿主自动关闭。
- 结果：`appPid=24836`、`gamePid=18336`、`killed=True`、`gameGone=True`、`hostGone=True`、`stopKillAfterExit=False`、`stopExitedSeen=True`、`gameDirUnchanged=True`、`ownedJobLogCount=1`、`ok=True`。
- `exit` 指标：`{"kind":"exit","ok":false,"game":"owned-ui","engine":"godot","exit_code":-1,"note":"stage=runtime;exit=-1"}`。
- 指标文件顺序：`launch` → `exit` → `stop_exited`（cleanup）；**无 `stop_kill`**。
- 安装版 H CLI `embed-metrics`：`停止 1 次：kill 0，detach 0，adopted 0，已退出清理 1`；`游戏自行退出 1 次：退出码0 0，非零/未知 1（退出码线索，不等同崩溃确认）`；recent 出现 `[EXIT-NONZERO]` 与 `[stop] kind=stop_exited`。
- 首跑（修复前）曾观察到 exit 后紧跟 `stop_kill`；此即触发 `stop_exited` 细化，修复后复跑通过。

### 2.3 真实 WPF UI close 回归
- 流程：同样嵌入后由 UIA 点击宿主“关闭”。
- 结果：`appPid=36764`、`gamePid=25068`、`hostGone=True`、`gameGone=True`、`gameDirUnchanged=True`、`ownedJobLogCount=1`、`ok=True`。
- 指标：`launch` → `stop_kill`（无 `exit`）；CLI `停止 1 次：kill 1，detach 0，adopted 0`。
- 测后无 GTBox/GoingFlat/gtbox-cli 残留进程。

## 3. 最终门禁（已收尾）
- 干净 HEAD ca5f5a5a 重建 publish+setup 成功；H 安装 `1.88.44+ca5f5a5a89606353366b8f9dde8435c1c15fe5fc`；H release selftest **1747/1747 PASS**；Debug **1748/1748 PASS**；真实 UI game-exit 与 close 回归均通过。
- 本地镜像/dist 同步 1.88.44；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 非零退出码、被强制结束只是异常退出线索，不能区分崩溃/任务管理器/系统关机等，不宣称崩溃确认。
- 只覆盖 NativeHostWindow 的自行退出路径；用户关闭宿主走的 stop_kill/stop_detach 不写 exit；其它宿主/harness 不覆盖。
- 仍不含动态覆盖指标；JSONL 不轮转；仅单机离线；未测魔女；未改真实游戏原文件；未 push/Release/签名。
