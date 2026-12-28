# GTBox 1.88.39 更新说明（Round68；本地构建，未 push/未 Release）

## G4.3：嵌入启动指标 + `embed-metrics` CLI
- 新增 `EmbedMetrics`（`src/GTBox.Core/Runtime/EmbedMetrics.cs`）：
  - 本地 JSONL `data\logs\embed-metrics.jsonl`（由 `AppPaths.DataDir` 定位）；字段 `ts`(UnixMs)、`ok`、`game`、`engine`、`duration_ms`、`adopted`、`owned`、`note`。
  - 字符串净化（去 CR/LF/Tab、控制字符、长度上限 80/40/200）；写入 best-effort（目录/IO 失败返回 false，不抛、不影响启动）；读取忽略坏行并最多 20000 条；`Summarize` 计算启动数/成功/失败/adopted/Owned 启动/平均与最大耗时/最近时间/成功率。
- `NativeEmbedSession.StartAsync` 接入：
  - adopted 既有进程（成功）记录 `adopted=true, owned=0, note=adopted`；
  - 正常启动成功记录 `adopted=false, owned=<OwnedChildProcess 数>, note=window`；
  - 启动失败/超时/取消（外层 catch）记录 `ok=false, note=<异常类型: 摘要>`；指标写入失败不影响启动/清理。
- CLI：`gtbox-cli embed-metrics [--file <path>] [--last N] [--json]`（App 的 `--cli` 同样路由）：
  - 默认读 `AppPaths.DataDir\logs\embed-metrics.jsonl`；显式 `--file` 不存在→exit1；默认文件不存在→“暂无嵌入启动指标”exit0。
  - 文本输出启动次数/成功/失败/成功率/adopted/Owned 启动数/平均与最大耗时/最近 N 条；`--json` 输出 summary+successRate+recent。
- 自测 `SelfTest.EmbedMetrics.cs`：2 条断言（追加/忽略坏行/汇总/note 净化；缺失文件空汇总/追加到目录失败返回 false 不抛）；Debug selftest **1742/1742 PASS**；H 1.88.39 安装/release selftest 见补记。
- 真实 harness（`r205-owned-embed\harness`，已修正调用 `AppPaths.Initialize()` 以使用隔离 `GTBOX_DATA_DIR`；GoingFlat 4.4.1 embed-kill 默认 OwnedLaunch）：
  - 指标行：`{"ts":1798441232892,"ok":true,"game":"owned-embed-goingflat","engine":"godot","duration_ms":5088,"adopted":false,"owned":1,"note":"window"}`；
  - CLI 文本：`启动 1 次：成功 1，失败 0，成功率 100.0%；adopted 0；OwnedJob 启动 1；平均 5088.0 ms / 最大 5088 ms`；
  - CLI `--json` 解析成功（summary.Ok=1/OwnedLaunches=1/AvgDurationMs=5088/SuccessRate=1），exit0；无残留进程。
- 边界：仅记录 `NativeEmbedSession.StartAsync` 启动结果（成功/adopted/失败；失败路径由代码+自测覆盖，真实失败启动未单独触发）；**不含写盘量/动态覆盖/崩溃统计**；不记录真实游戏全路径/密钥；文件为本地 JSONL，不做轮转/清理；CLI 只在 Debug/安装版 Core 已包含；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round209-embed-metrics-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 68620391重建publish+setup成功；H安装`1.88.39+68620391048323ef17d47cfab739e51e0c37f76d`；H release selftest **1741/1741 PASS**（含EmbedMetrics断言；日志r209-embed-metrics\h-selftest\logs\selftest-20261228-150847.log）；Debug selftest **1742/1742**；本地镜像/dist同步1.88.39；GitHub保持45d74f8f（新提交未push）；未Release/签名。
