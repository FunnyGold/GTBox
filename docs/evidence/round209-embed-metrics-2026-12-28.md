# G4.3 嵌入启动指标 + embed-metrics CLI（2026-12-28，Round68）

- 起点：H 安装 1.88.38+92bf9e5cf623b35fc28ece239650b69de0091bad（commit 92bf9e5c）；本轮产品推进到 1.88.39（本地，未 push/未 Release/未签名）。
- 目标：G4.3 —— 为原生嵌入启动提供可比较的启动成功/失败/耗时/adopted/OwnedJob 指标与 CLI 汇总；不改变启动/停止行为（best-effort 写入）。

## 1. 代码改动
- 新增 `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - `EmbedLaunchMetric` record（JSONL 字段 ts/ok/game/engine/duration_ms/adopted/owned/note）、`EmbedMetricsSummary`（Launches/Ok/Failed/Adopted/OwnedLaunches/AvgDurationMs/MaxDurationMs/LastTimestampUnixMs/SuccessRate）。
  - `DefaultPath = AppPaths.DataDir\logs\embed-metrics.jsonl`；`ElapsedMs(startTimestamp)`；`TryRecordLaunch(...)`；`TryAppend`（lock + Directory.CreateDirectory + AppendAllText，任何异常返回 false）；`ReadAll`（缺失文件返回空；坏行跳过；上限 20000）；`Summarize`；`CleanText`（CR/LF/Tab→空格、去控制字符、截断 80/40/200）。
- `src/GTBox.Core/Runtime/NativeEmbedSession.cs`
  - `StartAsync` 开始 `metricStart=Stopwatch.GetTimestamp()`；adopted 接管成功记录 `adopted=true,owned=0,note=adopted`；正常成功（构造 session 前）记录 `owned=ownedSnapshot.Count,note=window`；外层 `catch(Exception ex)` 记录 `ok=false,note=ex.GetType().Name+": "+ex.Message` 后再清理/重抛。不新增行为分支；写指标失败被 `TryAppend` 吞掉。
- 新增 `src/GTBox.Core/CommandLine/EmbedMetricsCommand.cs`；`Cli.cs` 路由 `embed-metrics`。
  - `--file <path>` / `--last N`(1..200，默认20) / `--json`；默认文件不存在返回“暂无嵌入启动指标”exit0；显式 `--file` 不存在 exit1；文本/JSON 汇总。
- 新增 `src/GTBox.App/SelfTest.EmbedMetrics.cs`；`SelfTest.cs` 注册 `TestEmbedMetrics()`。
- 自测：**Debug selftest 1742/1742 PASS**（上一版 1740；+2 断言）。

## 2. 验证
### 2.1 Debug selftest
- **1742/1742 PASS**（`r209-embed-metrics\selftest-debug\logs\selftest-20261228-145642.log`）。
- 断言：3 条记录（ok/fail/adopted，含 note 换行净化）追加+坏行忽略+Summary 计算（Launches3/Ok2/Failed1/Adopted1/Owned1/Avg>700/Max1234）；缺失文件空汇总；追加到目录路径返回 false 不抛。

### 2.2 真实 harness（GoingFlat 4.4.1，默认 OwnedLaunch，隔离 env）
- 先修 harness：调用 `GTBox.Core.AppPaths.Initialize()`，使 `EmbedMetrics.DefaultPath` 遵循 `GTBOX_DATA_DIR`（此前未初始化时落到 harness bin\data，非产品问题）。
- `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261224\r209-embed-metrics\env-data`；`embed-kill` 默认（未设 GTBOX_OWNED_LAUNCH）：
  - `session_ok pid=31544 owned_count=1 hwnd=0xD30CB0 adopted=False`；`embed_ok=True embedded=True`；`kill_pid_gone=True owned_after=0`；exit0；无残留。
  - 指标文件 `env-data\logs\embed-metrics.jsonl`：`{"ts":1798441232892,"ok":true,"game":"owned-embed-goingflat","engine":"godot","duration_ms":5088,"adopted":false,"owned":1,"note":"window"}`。
  - CLI `gtbox-cli embed-metrics --file <该文件> --last 5`：`启动 1 次：成功 1，失败 0，成功率 100.0%；adopted 0；OwnedJob 启动 1；平均 5088.0 ms / 最大 5088 ms`，exit0。
  - CLI `--json`：`summary.Ok=1, Failed=0, OwnedLaunches=1, AvgDurationMs=5088, SuccessRate=1`，recent 含该记录，exit0。
- 清理：无 GoingFlat/GTBox 残留；未触碰真实 H/APPDATA；未改游戏目录/存档。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 68620391 重建 publish+setup 成功；H 安装 `1.88.39+68620391048323ef17d47cfab739e51e0c37f76d`；H release selftest **1741/1741 PASS**（`r209-embed-metrics\h-selftest\logs\selftest-20261228-150847.log`）；Debug selftest **1742/1742 PASS**。
- 本地镜像/dist 同步 1.88.39；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仅启动结果指标（成功/adopted/失败/耗时/owned）；**不含写盘字节数、动态覆盖、崩溃率、停止/脱离事件**——G4.3 仍只完成一部分，后续可加 stop/writeback 字段与 UI 展示。
- 真实成功路径（adopted/harness embed）已验证；真实失败/超时路径未单独触发（由代码+自测覆盖）。
- 文件不轮转/不清理；本地明文 JSONL，note 可能含异常摘要但无密钥（未记录完整路径/配置）；无加密/权限隔离；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
