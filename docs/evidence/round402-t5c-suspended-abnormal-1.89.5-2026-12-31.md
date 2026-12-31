# Round304 证据：H 1.89.5 T5-C suspended-inject 三桶异常路径——stop-timeout 1ms / 强杀目标

日期：2026-12-31；轮次：Round304；产品/H **1.89.5**（源码 `8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`，本轮无代码/版本改动）；注入主线 **T5-C 异常路径/失败回退回归**（非作弊 UI 验收）；审计 `r402-t5c-suspended-kill-timeout-1.89.5`。

## 1. 条件
- 三桶隔离副本：GoingFlat 4.4.1 `GoingFlat.exe` 682,295,936B SHA-256 `6E1B3B97…0A23A`（map 7 条，510B）；Mobhent 4.7.2 `Mobhent.exe` 477,538,104B SHA `6908C8C7…58CE5`（map 1 条，45B）；pone 4.6.0 `pone.exe` 104,437,248B SHA `5DC964CB…F718BB8` + `pone.pck` 26,738,624B SHA `ACF7B01E…97B803`（map 3 条，43B）。
- 每例独立 `work\game` 副本、APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到该例；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026-12-30 17:55）；原样本未改。
- 产品/H CLI `H:\Game\Other\GTBox\gtbox-cli.exe` 1.89.5+8b5586bb…；固定时间戳实验二进制（G `experimental\godot_bridge\out`）：injector `E98D542A…99AD`、DLL `8BBDF214…954D`；探针未改 40,960B SHA `0550FE35…A909`。
- 通用命令：`godotnative --run --game <case>\work\game\<exe> --injector <G out>\gtbox_inject64.exe --dll <G out>\gtbox_godot_bridge.dll --map-file <bucket-valid.map> --state-dir <case>\work\state --ready-timeout-ms <45000 GoingFlat / 40000 others> --game-args "--windowed --resolution <1280x720 GoingFlat / 1024x576 others>"`；timeout 例 `--observe-ms 1000 --stop-timeout-ms 1`；kill-target 例 `--observe-ms 15000`，hooks_installed 后仅 `taskkill /PID <目标PID> /F`。
- 只按本次启动精确 PID 操作；六例 py_exit0、总耗时 110.9s；结束 procs=none。

## 2. 结果（全部 report 存在、captured/applied=0）
### 2.1 stop-timeout 1ms（三个 suspended 桶）
| 桶 | CLI/injector/目标 | CLI 行为 | 收敛 | report |
|---|---|---|---|---|
| GoingFlat 4.4.1 | CLI exit1 / inj PID30600 / 目标12088 | `安全卸载超时（1ms）；injector pid=30600 仍在运行，未杀目标/未伪造 clean` | CLI 返回后 0.0s 内均退出 | module_loaded=true、module_base=0x7FFBA46B0000、module_unloaded=true、unload_worker_clean=true、alive_after_observe=true、alive_after_unload=true、unload_requested=true、terminated_by_test_harness=true |
| Mobhent 4.7.2 | CLI exit1 / inj PID17972 / 目标26932 | 同上（pid=17972） | 0.1s 内均退出 | 同上（module_base=0x7FFBA46B0000） |
| pone 4.6.0 | CLI exit1 / inj PID28420 / 目标27508 | 同上（pid=28420） | 0.1s 内均退出 | 同上（module_base=0x7FFBA46B0000） |

- 结论：三个 suspended 桶与 early-inject Justan 一致——CLI 对极小 stop-timeout 如实失败、不伪造 clean；injector 自行按 stop.control 完成安全卸载并写完整 report；无残留。

### 2.2 强杀目标（hooks_installed 后 `taskkill /PID <target> /F`）
| 桶 | injector PID / 目标 PID | injector/CLI | report |
|---|---|---|---|
| GoingFlat 4.4.1 | 26464 / 34772 | injector rc=10（CreateRemoteThread），CLI exit1 `injector 报告失败或不安全卸载（rc=10）` | module_loaded=true、module_base=0x7FFBA46B0000、module_unloaded=false、alive_after_observe=false、unload_worker_clean=false、alive_after_unload=false、unload_requested=true；terminated_by_test_harness缺省 |
| Mobhent 4.7.2 | 31508 / 28996 | 同上（rc=10） | 同上（module_base=0x7FFBA46B0000） |
| pone 4.6.0 | 33088 / 17148 | 同上（rc=10） | 同上（module_base=0x7FFBA17D0000） |

- 三例 CLI exit1、injector rc=10；report 如实记录失败与未卸载，未伪造 clean；wait_injector 0.0s、alive_end 均 false，无残留。

## 3. 数据保护与清理
- 各例 `work`/`appdata`/`localappdata`/`gtbox-data`（以及产生的 LocalLow 着色器缓存）已清理；保留 `state-artifacts/`、`run.out.txt`、`results.json`；`commands.txt` 记录命令与汇总；`manifest-sha256.txt` 46 文件。
- 无残留进程；真实 APPDATA 未触碰。

## 4. 覆盖与边界
- T5-C 异常矩阵现状：timeout1ms **四桶**（Justan Round302；GoingFlat/Mobhent/pone 本轮）；kill-target **四桶**；kill-CLI 与 kill-injector 仅 Justan（Round302）。本轮非作弊 UI 验收。
- 边界：仅每桶 timeout/kill-target 各一次；未测四桶 kill-CLI/kill-injector 重复；未做多轮/长稳；父进程死亡自动收敛仍未实现（kill-CLI 需外部 stop.control；kill-injector 目标/DLL 残留为已知边界）；未复测 `hooks_skipped`/其他坏表（历史 1.88.99 已测）。未push（领先12，下一节点Round305）。
