# G4.3 指标对比报表 embed-compare（2026-12-28，Round74）

- 起点：H 安装 1.88.44+ca5f5a5a89606353366b8f9dde8435c1c15fe5fc（commit ca5f5a5a）；本轮产品推进到 1.88.45（本地，未 push/未 Release/未签名）。
- 目标：在已有 launch/stop/writeback/exit 指标基础上增加“对比”能力（启动/失败率/耗时/写盘/异常退出增量）。

## 1. 代码改动
- `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - 新增 `EmbedMetricsDelta` 记录（20 个增量字段，含 `SuccessRatePp`/`AvgDurationMs`）。
  - 新增 `EmbedMetrics.Diff(before, after)`：after-before；成功率转百分点并保留 1 位；平均耗时差保留 1 位。
- 新增 `src/GTBox.Core/CommandLine/EmbedCompareCommand.cs`
  - 解析 `--before/--after/--json/--help`；缺参数 exit2；文件缺失 exit1（文本/JSON）。
  - 文本逐项输出 `before → after（增量）`；JSON 输出 `{before:{path,summary}, after:{path,summary}, delta}`。
- `src/GTBox.Core/CommandLine/Cli.cs`：新增 `embed-compare` case；帮助 42→43 个子命令并列出用法。
- `src/GTBox.App/SelfTest.EmbedMetrics.cs`：新增 `Diff` Check（before: launch ok 1000ms + writeback ok files1/values2/bytes100；after: launch fail 3000ms + writeback fail + exit -1；断言 Launches0/Ok-1/Failed1/SuccessRatePp-100/Avg+2000/Max+2000/WritebackOk-1/Failed+1/Bytes-100/Exits+1/NonZero+1）。

## 2. 验证
- Debug build CLI/App exit0；Debug selftest **1749/1749 PASS**（`r215-embed-compare\selftest-debug\logs\selftest-20261228-172554.log`）。
- CLI 对比1（真实历史指标）：
  - before = `H:\File\DeepSeek\gtbox-audit-20261224\r210-embed-stop-metrics\env-data2\logs\embed-metrics.jsonl`（Round69 harness：2 launch ok、2 stop: kill1/detach1）。
  - after = `H:\File\DeepSeek\gtbox-compat-20261221\embed\owned-default-game-exit\data\logs\embed-metrics.jsonl`（Round73 UI game-exit：1 launch ok、1 exit -1、1 stop_exited）。
  - 输出（`r215-embed-compare\compare1.out`）：`启动次数：2 → 1（-1）`；`成功/失败：2/0 → 1/0（成功 -1，失败 +0）`；`成功率：100.0% → 100.0%（+0pp）`；`平均/最大耗时：4550.5/4748 ms → 5124.0/5124 ms（平均 +573.5 ms，最大 +376 ms）`；`停止：2 → 1（kill 1→0 [-1]，detach 1→0 [-1]，adopted 0→0 [+0]，已退出清理 0→1 [+1]）`；`回写：0 → 0`；`游戏自行退出：0 → 1（退出码0 0→0 [+0]，非零/未知 0→1 [+1]）`。
  - JSON（`compare1.json`）：before.Launches=2/Stops=2/StopKill=1/StopDetach=1；after.Launches=1/Exits=1/ExitNonZero=1/StopExited=1；delta.Launches=-1/Ok=-1/AvgDurationMs=573.5/MaxDurationMs=376/StopKill=-1/StopDetach=-1/StopExited=1/Exits=1/ExitNonZero=1。
- CLI 对比2（写盘）：before = `r213-embed-writeback-metrics\fixture\data\logs\embed-metrics.jsonl`（Round72 夹具：1 launch、1 stop_kill、1 writeback files1/values2/bytes89）；after 同上 UI game-exit。
  - 输出（`compare2.out`）：`回写：1 → 0（成功 1→0 [-1]，失败 0→0 [+0]；文件 -1，文本 -2，字节 -89）`；`停止：1 → 1（kill 1→0 [-1]，detach 0→0 [+0]，adopted 0→0 [+0]，已退出清理 0→1 [+1]）`；`游戏自行退出：0 → 1（非零 0→1 [+1]）`；`平均/最大耗时：13417.0/13417 → 5124.0/5124 ms（平均 -8293 ms，最大 -8293 ms）`。
  - JSON（`compare2.json`）：delta.Writebacks=-1/WritebackOk=-1/WritebackFiles=-1/WritebackValues=-2/WritebackBytes=-89/StopKill=-1/StopExited=1/Exits=1/ExitNonZero=1。
- 自身对比：启动/成功/失败/成功率/耗时均 +0；exit0。
- 错误路径：缺 `--before` → 用法 exit2；缺文件 → `找不到指标文件：...` exit1；缺文件 --json → `{"error":"file_missing","file":"..."}` exit1。

## 3. 最终门禁（已收尾）
- 从干净 HEAD f7feea84 重建 publish+setup 成功；H 安装 `1.88.45+f7feea84e9af1b834e07a2d2e23e4c1ba465a810`（GTBox/CLI 一致）；H release selftest **1748/1748 PASS**（`r215-embed-compare\h-selftest\logs\selftest-20261228-174031.log`）；Debug selftest **1749/1749 PASS**。
- 安装版 H CLI 复核：`embed-compare --before r213回写 --after r214 UI game-exit` 输出 `回写：1 → 0…字节 -89`、`停止 kill 1→0/已退出清理 0→1`、`非零退出 0→1`，exit0；`--json` delta `Launches=-1/AvgDurationMs=573.5/StopKill=-1/StopExited=1/Exits=1/ExitNonZero=1`，exit0。
- 本地镜像/dist 同步 1.88.45；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 对比只做两份 JSONL 汇总的算术增量（无时间窗/统计显著性/分组过滤）；旧未知 kind 按停止事件统计；对比不做单位换算。
- 仍不含动态覆盖/注入指标（WebView2 运行时覆盖、Godot/Ren'Py overlay）；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
