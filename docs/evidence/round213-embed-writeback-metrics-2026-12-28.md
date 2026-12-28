# G4.3 回写写盘量指标（2026-12-28，Round72）

- 起点：H 安装 1.88.42+83f3c138399f7feec166f6a4056500f3a786fcc5（commit 83f3c138）；本轮产品推进到 1.88.43（本地，未 push/未 Release/未签名）。
- 目标：在已有启动/停止指标上补 G4.3 “写盘量”，并真实触发一次回写。

## 1. 代码改动
- `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - `EmbedLaunchMetric`：新增 `files`/`values`/`bytes`（默认 0；旧行兼容）。
  - 新增 `TryRecordWriteback(...)`：kind=writeback；只记录元数据（无路径/译文）。
  - 新增 `SumChangedFileBytes(rootDir, relativePaths)`：合计存在文件的写后大小，缺失/空根/异常跳过。
  - `EmbedMetricsSummary` 末尾新增 `Writebacks/WritebackOk/WritebackFailed/WritebackFiles/WritebackValues/WritebackBytes`（带默认值）；`Summarize` 将 `IsWriteback` 从停止计数中排除，`Stops` 只统计 `IsStop`（非 launch/writeback）；新增 `IsWriteback`/`IsStop`。
- `src/GTBox.Core/CommandLine/EmbedMetricsCommand.cs`：文本输出回写汇总行；recent 中 `[writeback]`/`[WRITE-FAIL]` 与 files/values/bytes；JSON 自动包含新 Summary 字段。
- `src/GTBox.Core/CommandLine/Cli.cs`：`Apply` 用 Stopwatch 计时，成功记录 `apply-cli`（bytes 由 `SumChangedFileBytes(game.RootDir, result.ChangedPaths)` 实测）；异常记录 `ok=false` 后 rethrow。
- `src/GTBox.App/MainViewModel.cs`：`PreviewAndApplyAsync` 实际回写调用同样记录 `apply-ui`，异常记录后 rethrow。
- `src/GTBox.App/SelfTest.EmbedMetrics.cs`：扩展启动/停止/回写混合断言（rows=7，writebacks=2，ok=1，failed=1，files=2，values=10，bytes=4096；note 净化）；新增 `SumChangedFileBytes` 断言（5+7=12；空根/缺失路径=0）；总数 +1 条 Check。

## 2. 验证
- Debug build CLI/App 均 exit0；Debug selftest **1747/1747 PASS**（`r213-embed-writeback-metrics\selftest-debug\logs\selftest-20261228-162128.log`）。
- 合成夹具（非真实游戏、无备份；位于 `r213-embed-writeback-metrics\fixture\generic-game`）：
  - `TinyGame.exe` 占位（15B）+ `story.txt`（两行英文，83B）；隔离 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA`。
  - `gtbox-cli extract --game ... --engine generic` → `扫描 1 个文本文件，提取 2 条`；生成游戏目录内 `generic-game.zh-CN.gtbproj`。
  - 向工程写入两条中文译文；`gtbox-cli apply --game ... --engine generic --no-backup` → `已更新 1 个文件、2 处文本`，exit0；`story.txt` 83→89 字节，内容为两条中文。
  - 指标：`{"kind":"writeback","ts":...,"ok":true,"game":"d4bda500...","engine":"generic","duration_ms":312,"adopted":false,"owned":0,"files":1,"values":2,"bytes":89,"note":"apply-cli"}`（89 = 写后文件字节）。
  - `embed-metrics` 文本：`回写 1 次：成功 1，失败 0；文件 1 个，文本 2 处，变更文件大小合计 89 字节`；recent `[writeback] ... files=1 values=2 bytes=89`；JSON 字段同值。
- 真实 embed harness（GoingFlat 4.4.1，默认 OwnedLaunch，隔离 env）embed-kill（PID 23348）：`session_ok owned_count=1`、`embed_ok=True embedded=True`、`kill_pid_gone=True`；与同一指标文件合并后 CLI：`启动 1 次：成功 1` + `停止 1 次：kill 1` + `回写 1 次：成功 1`，最近 3 条 writeback/launch/stop_kill；无残留进程。

## 3. 最终门禁（已收尾）
- 从干净 HEAD ea552829 重建 publish+setup 成功；H 安装 `1.88.43+ea552829cadd66aab9eb86db346daf1d41c62a3f`（GTBox/CLI 一致）；H release selftest **1746/1746 PASS**（`r213-embed-writeback-metrics\\h-selftest\\logs\\selftest-20261228-163220.log`）；Debug selftest **1747/1747 PASS**。
- 安装版 H CLI 复核同一指标文件：`启动 1 次：成功 1…停止 1 次：kill 1…回写 1 次：成功 1；文件 1 个，文本 2 处，变更文件大小合计 89 字节`；JSON `Launches=1/Stops=1/Writebacks=1/WritebackFiles=1/WritebackValues=2/WritebackBytes=89`，exit0。
- 本地镜像/dist 同步 1.88.43；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- `bytes` 是变更文件写后大小合计（近似写盘量，不是精确 IO 计数）；不含备份、临时文件、字体/脚本/覆盖安装等其它写盘。
- 只覆盖 CLI `apply` 与 UI `PreviewAndApplyAsync` 实际回写；写回失败真实触发未单独跑，失败记录由自测/异常分支代码保证。
- 仍不含动态覆盖/崩溃统计；JSONL 不轮转；仅单机离线；未测魔女；真实游戏/APPDATA 未改（仅合成夹具）；未 push/Release/签名。
