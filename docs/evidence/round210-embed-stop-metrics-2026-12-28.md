# G4.3 嵌入指标：停止/脱离事件（2026-12-28，Round69）

- 起点：H 安装 1.88.39+68620391048323ef17d47cfab739e51e0c37f76d（commit 68620391）；本轮产品推进到 1.88.40（本地，未 push/未 Release/未签名）。
- 目标：在 Round68 启动指标基础上补齐 `stop_kill`/`stop_detach`/`stop_adopted`，区分关闭宿主杀游戏与用户脱离，并修正 detach 被 Dispose 误记为 kill 的问题。

## 1. 代码改动
- `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - `EmbedLaunchMetric.Kind`（`launch` 默认；`stop_kill`/`stop_detach`/`stop_adopted`）；`TryRecordStop(...)`；`IsLaunch`。
  - Summary 增加 `Stops/StopKill/StopDetach/StopAdopted`；`Summarize` 仅用 launch 记录计算成功/失败/adopted/Owned/平均/最大耗时；空集返回 12 字段零值；旧无 kind 记录视为 launch。
- `src/GTBox.Core/Runtime/NativeEmbedSession.cs`
  - 新增 `_sessionStartTimestamp`（构造时刻）与 `_stopMetricRecorded`；`RecordStopMetric(bool killGame)`。
  - `Stop` 入口调用 `RecordStopMetric(killGame)`；`ReleaseOwnedForDetach()` 调用 `RecordStopMetric(false)` 后再释放；`Dispose` 在未记录时调用 `RecordStopMetric(!AdoptedExisting)`。
- `src/GTBox.Core/CommandLine/EmbedMetricsCommand.cs`：文本增加停止汇总与 `kind=`/`[stop]` 显示；JSON summary 自动包含新字段。
- `src/GTBox.App/SelfTest.EmbedMetrics.cs`：在 5 条记录（3 launch + stop_kill + stop_detach + 坏行）上校验 Stops2/StopKill1/StopDetach1/StopAdopted0；断言数仍 2，Debug 仍 1742。

## 2. 验证
### 2.1 Debug selftest
- **1742/1742 PASS**（`r210-embed-stop-metrics\selftest-debug2\logs\selftest-20261228-151945.log`）。

### 2.2 真实 harness（r205-owned-embed\harness，GoingFlat 4.4.1，默认 OwnedLaunch）
- 第一次（env-data）：发现 detach harness 记为 `stop_kill`：`ReleaseOwnedForDetach` 未记停止，随后 `Dispose` 补记 kill（owned 0）。已修复为 `ReleaseOwnedForDetach` 立即记 `stop_detach`。
- 第二次（env-data2，修复后）：
  - embed-kill：`session_ok pid=4436 owned_count=1 ...`、`embed_ok=True embedded=True`、`kill_pid_gone=True`；指标 `launch`(duration 4748ms) + `stop_kill`(duration 8154ms, owned=1, note=kill)；
  - embed-detach：`session_ok pid=32224 owned_count=1 ...`、`embed_ok=True embedded=True`、`detach_pid_alive=True`（测试后显式 Kill）；指标 `launch`(4353ms) + `stop_detach`(9488ms, owned=1, note=detach)；
  - CLI 文本：`启动 2 次：成功 2，失败 0，成功率 100.0%；adopted 0；OwnedJob 启动 2；平均 4550.5 ms / 最大 4748 ms`；`停止 2 次：kill 1，detach 1，adopted 0`；最近记录含 `[ok] kind=launch` 与 `[stop] kind=stop_kill/stop_detach`；exit0；
  - CLI `--json`：Stops=2/StopKill=1/StopDetach=1/StopAdopted=0，Launches=2/Ok=2/OwnedLaunches=2/SuccessRate=1；exit0；无残留进程。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 145391d7 重建 publish+setup 成功；H 安装 `1.88.40+145391d7d9316bf6518127e196dc5faa8bb2a85d`；H release selftest **1741/1741 PASS**（`r210-embed-stop-metrics\h-selftest\logs\selftest-20261228-152711.log`）；Debug selftest **1742/1742 PASS**。
- 本地镜像/dist 同步 1.88.40；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仍仅启动/停止结果指标；不含写盘字节数、动态覆盖、崩溃率；不把 `stop` 计入成功率（失败率仅 launch）。
- 真实 UI 冒烟脚本（round208）未重跑：UI 关闭走 Stop(true)、脱离按钮走 ReleaseOwnedForDetach→Stop(false)，与 harness 同一方法路径；真实失败/超时/adopted 停止事件未单独实机触发。
- 停指标为 best-effort（TryAppend 失败被吞）；JSONL 无轮转/清理；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
