# Round239 证据：H 1.88.99 强杀用例 A——强杀宿主 CLI 后 injector/目标继续；stop.control 收敛并写报告

日期：2026-12-31 05:0x–05:1x；轮次：Round239；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r334-t5c-kill-controller`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`，副本同哈希）；合法 14 条 `justan-valid.map`；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <justan-valid.map> --state-dir <work\state> --observe-ms 30000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 审计 Python 启动 CLI（PID 22668）、逐行读取 stdout；看到 `state=running … pid=17608 hooks_installed=True` 后，仅对宿主 CLI PID22668 执行 `taskkill /PID 22668 /F`；确认 injector PID2556/目标 PID17608 仍存活；随后写入 `work/state/stop.control`（`stop\n`），轮询两 PID 退出并读取 `injection.json`（`result.json`、`run-kill-controller.out.txt`、`state-artifacts/`）。

## 2. 实测结果（`result.json`）
- 强杀宿主 CLI：`taskkill /PID 22668 /F` **rc=0**（`SUCCESS: The process with PID 22668 has been terminated.`）；CLI 进程 wait rc=1。
- 杀 CLI 后即时：`injector_alive_after_kill_cli=true`、`target_alive_after_kill_cli=true`（injector/目标继续运行，未因宿主死亡自动停止/谎报已停止）。
- 写 `stop.control` 后：injector PID2556 在 **4.58s** 退出；目标 PID17608 在 **0.69s** 退出；`injector_alive_end=false`、`target_alive_end=false`；外部检查 `procs=none`（gtbox_inject64 / JustanNPC_0.2 / gtbox-cli 均无）。
- `injection.json`（`state-artifacts/`）：`target_pid=17608`、`injector_pid=2556`、`module_base=0x7FFBAC220000`、`module_loaded=true`、`module_unloaded=true`、`alive_after_observe=true`、`alive_after_unload=true`、`unload_worker_clean=true`、`unload_requested=true`、`terminated_by_test_harness=true`、`ring_produced_captured=0`、`ring_produced_applied=0`、`translation_maps_enabled=true`。
- 结论：强杀宿主 CLI 不自动停止 injector/目标（继续存活），也不伪造已自动停止；通过 state 目录 `stop.control` 可让 injector 安全卸载并写 report，目标随后退出，三卸载字段全 true，残留 0。

## 3. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work` 与 `appdata-snapshot`（均不存在）。
- 审计保留 `justan-valid.map`、`run-kill-controller.out.txt`、`result.json`、`state-artifacts/`、`appdata-before/after-run/restored.json`。

## 4. 边界
- 本轮覆盖强杀 A（宿主 CLI）；C（目标）已在 Round238 覆盖；强杀 B（杀 injector，目标/DLL 残留）与 `hooks_skipped`、其他坏 map 热更新输入仍未执行。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先5）。
