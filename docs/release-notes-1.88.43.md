# GTBox 1.88.43 更新说明（Round72；本地构建，未 push/未 Release）

## G4.3：翻译回写写盘量指标
- `EmbedLaunchMetric` 增加 `files`/`values`/`bytes` 字段（旧行缺省为 0）；新增 `kind="writeback"` 事件。
- `EmbedMetrics.TryRecordWriteback(ok, gameId, engineId, durationMs, filesChanged, valuesChanged, bytesWritten, note, path)`：只记录元数据，不含文件路径/译文内容。
- `EmbedMetrics.SumChangedFileBytes(rootDir, relativePaths)`：按变更文件写后大小合计（近似写盘量，缺失路径/空根/异常跳过）。
- 汇总 `EmbedMetricsSummary` 新增 `Writebacks/WritebackOk/WritebackFailed/WritebackFiles/WritebackValues/WritebackBytes`；`Stops` 改为只统计非 launch/writeback 的停止事件；`embed-metrics` 文本/JSON 输出回写汇总与 `[writeback]`/`[WRITE-FAIL]` 行，写盘量单位字节。
- 接线：CLI `apply`（`note=apply-cli`）与 UI 回写 `MainViewModel.PreviewAndApplyAsync`（`note=apply-ui`）在成功后记录 files/values/bytes/耗时；实际 apply 抛异常时记录 `ok=false`（0 值 + 异常摘要）后继续抛出，不影响既有错误处理。
- 自测：`SelfTest.EmbedMetrics` 扩展 writeback 追加/汇总断言，新增 `SumChangedFileBytes` 断言（5+7=12 字节；空根/缺失路径=0）；Debug **1747/1747 PASS**。

## 实测
- Debug selftest **1747/1747 PASS**（`r213-embed-writeback-metrics\selftest-debug\logs\selftest-20261228-162128.log`）。
- 合成夹具（`H:\File\DeepSeek\gtbox-audit-20261224\r213-embed-writeback-metrics\fixture\generic-game`，非真实游戏；TinyGame.exe 占位 + story.txt；`extract --engine generic` 生成 `.gtbproj`，写入两条中文译文）：
  - `apply --engine generic --no-backup`：`已更新 1 个文件、2 处文本`，exit0；`story.txt` 83→89 字节。
  - 指标 JSONL：`{"kind":"writeback","ok":true,"game":"d4bda500...","engine":"generic","duration_ms":312,"files":1,"values":2,"bytes":89,"note":"apply-cli"}`。
  - `embed-metrics` 文本：`回写 1 次：成功 1，失败 0；文件 1 个，文本 2 处，变更文件大小合计 89 字节`；JSON `Writebacks=1/WritebackOk=1/WritebackFailed=0/WritebackFiles=1/WritebackValues=2/WritebackBytes=89`。
- 真实 embed harness（GoingFlat 4.4.1，默认 OwnedLaunch，隔离 env）embed-kill：`embed_ok=True embedded=True owned_count=1 kill_pid_gone=True`；与同一指标文件合并汇总：`启动 1 次成功 1；停止 1 次 kill 1；回写 1 次成功 1`；最近 3 条（writeback/launch/stop_kill）顺序正确；无残留进程。
- 边界：`bytes` 为变更文件写后大小合计（非精确磁盘 IO 字节；不含备份/临时文件）；仅记录 CLI 与 UI 回写路径，不含其它写盘（字体/脚本/覆盖安装）；仍不含动态覆盖/崩溃统计；写回失败的真实触发未单独跑（自测覆盖 `TryRecordWriteback(false)` 与异常分支代码）；指标 JSONL 不轮转；仅单机离线；未测魔女；未改真实游戏/APPDATA（仅合成夹具）；未 push/Release/签名。证据：`docs/evidence/round213-embed-writeback-metrics-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD ea552829重建publish+setup成功；H安装`1.88.43+ea552829cadd66aab9eb86db346daf1d41c62a3f`；H release selftest **1746/1746 PASS**（含writeback断言；日志r213-embed-writeback-metrics\\h-selftest\\logs\\selftest-20261228-163220.log）；Debug selftest **1747/1747**；安装版H CLI复核embed-metrics回写汇总/JSON通过；本地镜像/dist同步1.88.43；GitHub保持45d74f8f（新提交未push）；未Release/签名。
