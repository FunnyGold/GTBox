# GTBox 1.88.45 更新说明（Round74；本地构建，未 push/未 Release）

## G4.3：指标对比报表 `embed-compare`
- 新增 `EmbedMetricsDelta` 与 `EmbedMetrics.Diff(before, after)`：计算启动次数/成功/失败/成功率(百分点)/平均与最大耗时/停止(kill/detach/adopted/已退出清理)/回写(成功/失败/文件/文本/字节)/游戏自行退出(退出码0/非零)的增量。
- 新增 CLI `embed-compare --before <指标A.jsonl> --after <指标B.jsonl> [--json]`：
  - 文本逐项显示 `before → after（增量）`；JSON 输出 `before/after` 汇总与 `delta`。
  - 缺 `--before/--after` 打印用法并退出 2；文件缺失退出 1（JSON 时 `{error:"file_missing",file}`）。
- `Cli.cs` 新命令路由与帮助（共 43 个子命令）。
- 自测新增 `Diff` 断言（启动/成功率/耗时/回写字节/退出增量），Debug **1749/1749**。

## 实测
- Debug build CLI/App exit0；Debug selftest **1749/1749 PASS**（`r215-embed-compare\selftest-debug\logs\selftest-20261228-172554.log`）。
- 对比1（`r210-embed-stop-metrics\env-data2` 真实 harness stop 指标 → `gtbox-compat-20261221\embed\owned-default-game-exit\data\logs` 真实 UI game-exit 指标）：
  - 输出：`启动次数：2 → 1（-1）`；`平均/最大耗时：4550.5/4748 ms → 5124.0/5124 ms（平均 +573.5 ms，最大 +376 ms）`；`停止：2 → 1（kill 1→0 [-1]，detach 1→0 [-1]，已退出清理 0→1 [+1]）`；`游戏自行退出：0 → 1（非零/未知 0→1 [+1]）`；回写 0→0。
  - JSON delta 同值（Launches=-1/Ok=-1/AvgDurationMs=573.5/StopKill=-1/StopDetach=-1/StopExited=1/Exits=1/ExitNonZero=1）。
- 对比2（`r213-embed-writeback-metrics\fixture\data\logs` 真实合成夹具 apply 回写指标 → 同一 UI game-exit 指标）：
  - `回写：1 → 0（成功 1→0 [-1]，失败 0→0 [+0]；文件 -1，文本 -2，字节 -89）`；`停止：1 → 1（kill 1→0 [-1]，已退出清理 0→1 [+1]）`；`游戏自行退出：0 → 1（非零 0→1 [+1]）`；平均/最大耗时 `13417.0/13417 → 5124.0/5124 ms（-8293 ms）`。
- 自身对比：启动/成功/失败/成功率/耗时均 `+0`；exit0。
- 错误路径：缺 `--before` → 用法 exit2；缺文件 → 中文提示 exit1；缺文件 `--json` → `{"error":"file_missing","file":"..."}` exit1。
- 边界：对比为对两份 JSONL 汇总的算术增量；不含时间窗过滤/统计显著性；旧未知 kind 仍按停止事件统计；对比不做单位换算（耗时 ms、字节 bytes、成功率 pp）；仍不含动态覆盖指标；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round215-embed-compare-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD f7feea84重建publish+setup成功；H安装`1.88.45+f7feea84e9af1b834e07a2d2e23e4c1ba465a810`；H release selftest **1748/1748 PASS**（含Diff断言；日志r215-embed-compare\\h-selftest\\logs\\selftest-20261228-174031.log）；Debug selftest **1749/1749**；安装版H CLI复核embed-compare文本/JSON通过；本地镜像/dist同步1.88.45；GitHub保持45d74f8f（新提交未push）；未Release/签名。
