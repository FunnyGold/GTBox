# Round302 证据：H 1.89.4 T5-C Justan 异常路径复测——stop-timeout 1ms / 强杀目标 / 强杀宿主 CLI / 强杀 injector

日期：2026-12-31；轮次：Round302；产品/H **1.89.4**（源码 `81d09eb42dfab6157bed25924f006c5749885248`，本轮无代码/版本改动）；注入主线 **T5-C 异常路径/失败回退回归**（非作弊 UI 验收）；审计 `r399-t5c-kill-timeout-1.89.4`。

## 1. 条件
- Justan 4.7.0 隔离副本（每例独立 `work\game\JustanNPC_0.2.exe`+`.pck`，源 `E:\Other\Game\F95Zon\未玩\JustanNPC0.2`）；APPDATA / LOCALAPPDATA / GTBOX_DATA_DIR 每例重定向到该例目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026-12-30 17:55）；原样本未改。
- 产品/H CLI `H:\Game\Other\GTBox\gtbox-cli.exe` 1.89.4+81d09eb4…；固定时间戳实验二进制（G `experimental\godot_bridge\out`）：injector 421,888B SHA `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`；map `r391...\initial.map`（14 条，1,441B）。
- 通用命令：`godotnative --run --game <case>\work\game\JustanNPC_0.2.exe --injector <G out>\gtbox_inject64.exe --dll <G out>\gtbox_godot_bridge.dll --map-file r399\justan-valid.map --state-dir <case>\work\state --ready-timeout-ms 40000 --game-args "--windowed --resolution 1024x576"`；各例参数与终止动作见 `commands.txt`。
- 只终止本次启动的精确 PID（stdout 的 injector PID、receipt `hooks_installed.pid` 目标 PID、Popen CLI PID）。四例全部 py_exit0、总耗时 69.9s；结束 procs=none。

## 2. 结果
### 2.1 stop-timeout 1ms（`case-timeout`，`--observe-ms 1000 --stop-timeout-ms 1`）
- CLI exit1：`安全卸载超时（1ms）；injector pid=29764 仍在运行，未杀目标/未伪造 clean`；injector PID **29764**、目标 PID **19488**、hooks_installed=True、target_alive=True。
- CLI 返回后 0.1s 内 injector/目标均退出（自行收敛，未人工杀）；`injection.json` 存在（3,688B）：`module_loaded=true`、`module_base=0x7FFBB3330000`、`module_unloaded=true`、`unload_worker_clean=true`、`alive_after_observe=true`、`alive_after_unload=true`、`unload_requested=true`、`terminated_by_test_harness=true`、`ring_produced_captured=0`、`ring_produced_applied=0`、`translation_maps_enabled=true`。
- 结论：CLI 对极小 stop-timeout 如实失败、不伪造 clean；injector 自身按 stop.control 完成安全卸载并留下完整 report；无残留。

### 2.2 强杀目标（`case-kill-target`，`--observe-ms 15000`，hooks_installed 后 `taskkill /PID 29908 /F`）
- injector PID **28084**、目标 PID **29908**；强杀后 CLI exit1、injector rc=10（`CreateRemoteThread`）；`run.out.txt`：`失败：injector 报告失败或不安全卸载（rc=10）：CreateRemoteThread`。
- `injection.json` 存在（3,684B）并如实记录失败：`module_loaded=true`、`module_unloaded=false`、`alive_after_observe=false`、`unload_worker_clean=false`、`alive_after_unload=false`、`unload_requested=true`、`terminated_by_test_harness` 缺省、captured/applied=0。
- 无残留（injector 已退出，目标被强杀）。

### 2.3 强杀宿主 CLI（`case-kill-cli`，`--observe-ms 30000`，hooks_installed 后 `taskkill /PID <CLI> /F`）
- injector PID **29008**、目标 PID **392**；强杀 CLI（Popen PID）后 `injector_alive_after_kill_cli=true`、`target_alive_after_kill_cli=true`（数据面继续，无宿主托管）。
- 按协议写 `state\stop.control=stop\n`：injector **1.61s** 退出；随后目标已完成退出（按本次顺序测量 target_exited_after_stop_s=0.0s）；最终均不存活。
- `injection.json`（3,687B）：`module_loaded=true`、`module_unloaded=true`、`unload_worker_clean=true`、`alive_after_observe=true`、`alive_after_unload=true`、`unload_requested=true`、`terminated_by_test_harness=true`、captured/applied=0。`stop.control` 存在（6B）。
- 结论：强杀宿主 CLI 后 injector/目标继续运行是如实行为；stop.control 可安全收敛并写完整 report，三卸载字段 true；无残留。

### 2.4 强杀 injector（`case-kill-injector`，`--observe-ms 30000`，hooks_installed 后 `taskkill /PID 28508 /F`）
- injector PID **28508**、目标 PID **29360**；强杀 injector 后 CLI exit1：`失败：injector 退出（rc=1）但没有 report`；`invoke` 未伪造 clean。
- CLI 返回后：目标仍存活（`target_alive_after_cli_returns=true`）、injector 已退出；state 仅有 `capture.jsonl`、`injector.err.log`、`injector.out.log`、`receipt.jsonl` **无 `injection.json`**。
- 测试随后仅人工 `taskkill /PID 29360 /F`（本次副本目标）清理；结束无残留。
- 结论：强杀 injector 时目标与已加载 DLL 残留、无 report，CLI 如实失败；无自动远程卸载，符合已知边界。

## 3. 数据保护与清理
- 四例 `work`/`appdata`/`localappdata`/`gtbox-data` 已由脚本清理；各例保留 `state-artifacts`、`run.out.txt`，并另存 `results.json`（原始）与 `results-corrected.json`（权威修正汇总）。各例 `LocalLow`（Intel ShaderCache，由游戏在当前目录生成）已删除。`manifest-sha256.txt` 31 文件。
- 无残留进程；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55；原样本/实验二进制未改。

## 4. 采集脚本踩坑（非产品问题）
- 首版 `run_cases.py` 的 `finish_case` 先把 `work\state` 移动到 `state-artifacts`、再读取 `state\injection.json`，导致 `results.json` 中 timeout/kill-target/kill-cli 的 `report_exists=false`、`report={}`，且 `target_pid` 被初始化覆盖为 null。
- 已从 `state-artifacts` 重新解析并写入 `results-corrected.json`（target/injector PID、report 字段完整）；脚本本身已修复（移动后读 `state-artifacts\injection.json`、保留 extra 的 target_pid），manifest 已刷新。产品 `run.out.txt` 与 `injection.json` 为原始权威证据。

## 5. 边界
- 仅 H 1.89.4 Justan 4.7.0 单桶四例各一次；未复测 GoingFlat/Mobhent/pone，未做重复多轮；未测试父进程死亡检测/JobObject 自动收敛（当前仍依赖人工 stop.control 或清理，属已知设计边界）；kill-cli 的 target 退出计时为 injector 退出后测量（0.0s）。
