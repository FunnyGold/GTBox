# Round306 证据：H 1.89.5 T5-C suspended-inject 三桶异常路径——强杀宿主 CLI / 强杀 injector

日期：2026-12-31；轮次：Round306；产品/H **1.89.5**（源码 `8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`，本轮无代码/版本改动）；注入主线 **T5-C 异常路径/失败回退回归**（非作弊 UI 验收）；审计 `r404-t5c-suspended-kill-cli-injector-1.89.5`。

## 1. 条件
- 三桶隔离副本：GoingFlat 4.4.1 `GoingFlat.exe` 682,295,936B SHA-256 `6E1B3B97…0A23A`（map 7 条 510B）；Mobhent 4.7.2 `Mobhent.exe` 477,538,104B SHA `6908C8C7…58CE5`（map 1 条 45B）；pone 4.6.0 `pone.exe` 104,437,248B SHA `5DC964CB…F718BB8` + `pone.pck` 26,738,624B SHA `ACF7B01E…97B803`（map 3 条 43B）。
- 每例独立 `work\game` 副本、APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到该例；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026-12-30 17:55）；原样本未改。
- 产品/H CLI `H:\Game\Other\GTBox\gtbox-cli.exe` 1.89.5+8b5586bb…；固定时间戳实验二进制（G `experimental\godot_bridge\out`）：injector `E98D542A…99AD`、DLL `8BBDF214…954D`；探针未改 40,960B SHA `0550FE35…A909`。
- 通用命令：`godotnative --run --game <case>\work\game\<exe> --injector <G out>\gtbox_inject64.exe --dll <G out>\gtbox_godot_bridge.dll --map-file <bucket-valid.map> --state-dir <case>\work\state --observe-ms 30000 --ready-timeout-ms <45000 GoingFlat / 40000 others> --game-args "--windowed --resolution <1280x720 GoingFlat / 1024x576 others>"`；kill_cli = hooks_installed 后仅 `taskkill /PID <CLI> /F`，验证 injector/目标存活后写 `state\stop.control=stop\n` 并等退出；kill_injector = hooks_installed 后仅 `taskkill /PID <injector> /F`，等 CLI 返回后确认目标存活、无 report，再仅对本次目标 PID `taskkill /F` 清理。
- 只按本次启动的精确 PID 操作；六例 py_exit0、总耗时 161.3s；结束 procs=none。

## 2. 结果
### 2.1 强杀宿主 CLI（三桶）
| 桶 | injector PID / 目标 PID | 强杀 CLI 后 | stop.control 收敛 | report |
|---|---|---|---|---|
| GoingFlat 4.4.1 | 34100 / 22584 | injector 存活、目标存活；CLI exit1 | injector 1.51s 退出；目标随后已完成退出（0.0s） | module_loaded=true、module_base=0x7FFBA9720000、module_unloaded=true、unload_worker_clean=true、alive_after_observe=true、alive_after_unload=true、unload_requested=true、terminated_by_test_harness=true |
| Mobhent 4.7.2 | 31248 / 33128 | injector 存活、目标存活；CLI exit1 | injector 1.61s 退出；目标 0.0s | 同上（module_base=0x7FFBA9720000） |
| pone 4.6.0 | 13928 / 31808 | injector 存活、目标存活；CLI exit1 | injector 1.56s 退出；目标 0.0s | 同上（module_base=0x7FFBA9720000） |

- 三例 report 存在、captured/applied=0；`stop.control` 存在；alive_end 均 false，无残留。

### 2.2 强杀 injector（三桶）
| 桶 | injector PID / 目标 PID | CLI 返回 | CLI 返回后 | state/report | 清理 |
|---|---|---|---|---|---|
| GoingFlat 4.4.1 | 31096 / 10560 | exit1：`injector 退出（rc=1）但没有 report` | injector 已退出、目标仍存活 | state 仅 `capture.jsonl`、`injector.err.log`、`injector.out.log`、`receipt.jsonl`；无 `injection.json` | 仅对本次目标 PID taskkill /F；alive_end false |
| Mobhent 4.7.2 | 29860 / 30612 | 同上 | 目标仍存活 | 同上（无 report） | 同上 |
| pone 4.6.0 | 28548 / 31980 | 同上 | 目标仍存活 | 同上（无 report） | 同上 |

- 三例 CLI exit1、`report_exists=false`、target_alive_after_cli_returns=true；人工清理本次目标后无残留；未伪造 clean。

## 3. 清理踩坑（非产品问题）
- 首次运行后 3 个 kill_injector 用例的 `work/appdata/localappdata/LocalLow` 残留：脚本对目标执行 taskkill 后未等待其完全退出就 rmtree（目标仍持有文件句柄），导致清理失败。当前无进程占用。
- 已仅在 r404 审计目录内删除这三个用例的隔离 `work/appdata/localappdata/LocalLow`；并修正 `run_cases.py`（cleanup_target 后 `wait_dead_time`，LocalLow 删除失败重试）；刷新 manifest（43 文件）。state-artifacts/run.out/results 保留。最终 procs=none、真实 APPDATA 未触碰。

## 4. 覆盖与边界
- **T5-C 异常矩阵已四桶×四类齐（16 格）**：timeout1ms 四桶（Justan Round302；GoingFlat/Mobhent/pone Round304）；kill-target 四桶（Round302/304）；kill-CLI 四桶（Justan Round302；GoingFlat/Mobhent/pone 本轮）；kill-injector 四桶（Justan Round302；GoingFlat/Mobhent/pone 本轮）。均不伪造 clean、无残留。
- 边界：每桶每类各一次，未多轮/长稳；父进程死亡自动收敛未实现（kill-CLI 需外部 stop.control；kill-injector 目标/DLL 残留属已知边界）；本轮非作弊 UI 验收。未push（领先2，下一节点Round315）。
