# Round237 证据：H 1.88.99 极小 `--stop-timeout-ms 1` 真机——安全卸载超时、不伪造 clean、随后自行收敛

日期：2026-12-31 04:4x–05:0x；轮次：Round237；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r332-t5c-stop-timeout`。

## 1. 语义（静态）
- `GodotNativeSession.Run` 写 `stop.control` 后 `proc.WaitForExit(Math.Max(1000, o.StopTimeoutMs))`，实际最小等待 1000ms；若仍运行则返回 exit1、`State=failed`，不杀 injector/目标、不伪造 clean。
- 另一路径：就绪超时 `SignalStop` 会 `WaitForExit(5000)` 并返回失败；其 injector 报告可显示已请求卸载/测试 harness 终止目标。

## 2. 实测（`r332-t5c-stop-timeout`）
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`，副本同哈希）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验godot桥DLL> --map-file <r332\justan-valid.map> --state-dir <work\state> --observe-ms 1000 --ready-timeout-ms 10000 --stop-timeout-ms 1`。
- CLI 实测：**exit1**、耗时 **5046ms**；injector PID **7900**、目标 PID **344**、桶 `godot_4_7_0_justan_x64`、`hooks_installed=True`、`state=running`；观察结束后输出 **`失败：安全卸载超时（1ms）；injector pid=7900 仍在运行，未杀目标/未伪造 clean`**、`结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`。
- CLI 返回后立即查询 `procs=none`（injector/目标已自行退出）；未执行任何额外杀进程操作。state 目录含 `stop.control`（5B）、`injection.json`（3,664B）、`receipt.jsonl`（14,808B）、`capture.jsonl`（0B）、`injector.out/err.log`（0B）。
- `injection.json`（复制到 `state-artifacts/`）：`target_pid=344`、`module_base=0x7FFBA9720000`、`module_loaded=true`、`module_unloaded=true`、`alive_after_observe=true`、`alive_after_unload=true`、`unload_worker_clean=true`、`unload_requested=true`、`primary_thread_resumed=false`、`terminated_by_test_harness=true`、`hooks_bootstrap_seen_before_resume=false`、`ring_produced_captured=0`、`ring_produced_applied=0`、`translation_maps_enabled=true`。
- 结论：极小 `--stop-timeout-ms 1` 在最小等待 1000ms 后触发安全卸载超时，C# 如实报失败（exit1，不报告 stopped_clean），未杀目标/未伪造 clean；随后 injector 按 stop 控制自行完成卸载/终止本次测试目标，残留进程 0。

## 3. 数据保护
- 运行后 APPDATA 新增 **5** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work` 与 `appdata-snapshot`（均不存在）。
- 审计保留 `justan-valid.map`、`run-stop-timeout.out.txt`、`state-artifacts/`、`appdata-before/after-run/restored.json`。

## 4. 边界
- 本轮覆盖极小 `--stop-timeout-ms` 超时路径；未测 `hooks_skipped`、强杀 A/B/C、其他坏 map 热更新输入；`--run-project` 两阶段/`map_empty` 未在本轮复跑；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先3）。
