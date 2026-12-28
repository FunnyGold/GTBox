# GTBox 1.88.40 更新说明（Round69；本地构建，未 push/未 Release）

## G4.3：嵌入指标补齐停止/脱离事件
- `EmbedLaunchMetric` 增加 `kind`（`launch` / `stop_kill` / `stop_detach` / `stop_adopted`；旧记录缺省视为 `launch`）；新增 `EmbedMetrics.TryRecordStop(adoptedExisting, killGame, gameId, engineId, durationMs, ownedChildren, note)`。
- `EmbedMetricsSummary` 增加 `Stops / StopKill / StopDetach / StopAdopted`；`Summarize` 只用 launch 记录计算成功/失败/平均耗时/最大耗时/Owned 数，停止记录单独计数。
- `NativeEmbedSession`：
  - `Stop(killGame)` 记录 `stop_kill`/`stop_detach`（adopted 为 `stop_adopted`）；
  - `ReleaseOwnedForDetach()` 立即记录 `stop_detach`（避免随后 `Dispose()` 误记为 kill）；
  - `Dispose()` 在尚未记录时补记（owned→stop_kill，adopted→stop_adopted）；`_stopMetricRecorded` 防重复。
- CLI `embed-metrics`：文本增加“停止 N 次：kill X，detach Y，adopted Z”；最近记录显示 `[stop] kind=...`；`--json` 的 summary 自动包含新字段。
- Debug selftest **1742/1742 PASS**（自测断言扩展覆盖 stop_kill/stop_detach 记录与汇总；总数不变）；H 1.88.40 安装/release selftest 见补记。
- 真实 harness（GoingFlat 4.4.1，默认 OwnedLaunch，隔离 env `r210-embed-stop-metrics\env-data2`）：
  - embed-kill（pid4436 owned=1）→ `{"kind":"launch",...}` + `{"kind":"stop_kill","owned":1,"note":"kill",...}`；`kill_pid_gone=True`；
  - embed-detach（pid32224 owned=1）→ `{"kind":"launch",...}` + `{"kind":"stop_detach","owned":1,"note":"detach",...}`；`detach_pid_alive=True`（测试后显式 Kill）；
  - CLI 文本：`启动 2 次：成功 2，失败 0，成功率 100.0%；adopted 0；OwnedJob 启动 2；平均 4550.5 ms / 最大 4748 ms`；`停止 2 次：kill 1，detach 1，adopted 0`；无残留。
- 边界：仍只记录 `NativeEmbedSession` 启动/停止结果；**不含写盘量/动态覆盖/崩溃统计**；真实 UI 冒烟脚本未重跑（停止事件由 harness + UI 关闭/脱离同一代码路径覆盖）；真实失败/超时路径未单独触发；JSONL 不轮转；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round210-embed-stop-metrics-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 145391d7重建publish+setup成功；H安装`1.88.40+145391d7d9316bf6518127e196dc5faa8bb2a85d`；H release selftest **1741/1741 PASS**（含EmbedMetrics stop断言；日志r210-embed-stop-metrics\h-selftest\logs\selftest-20261228-152711.log）；Debug selftest **1742/1742**；本地镜像/dist同步1.88.40；GitHub保持45d74f8f（新提交未push）；未Release/签名。
