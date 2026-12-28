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

## 2. 验证（Debug）
- 构建 CLI/App exit0；Debug selftest **1748/1748 PASS**（`r214-game-exit-metrics\selftest-debug2\logs\selftest-20261228-165742.log`）。
- 真实 UI `game-exit` 冒烟、H 安装/selftest、镜像同步待补记。

## 3. 最终门禁（待补记）
- H 1.88.44 安装 / release selftest / 真实 UI game-exit / 镜像同步 待收尾。

## 4. 边界与后续
- 非零退出码、被强制结束只是异常退出线索，不能区分崩溃/任务管理器/系统关机等，不宣称崩溃确认。
- 只覆盖 NativeHostWindow 的自行退出路径；用户关闭宿主走的 stop_kill/stop_detach 不写 exit；其它宿主/harness 不覆盖。
- 仍不含动态覆盖指标；JSONL 不轮转；仅单机离线；未测魔女；未改真实游戏原文件；未 push/Release/签名。
