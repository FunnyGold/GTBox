# Round249 证据：H 1.88.99 + 新 injector pone（4.6.0，4 钩子）桶正常注入回归

日期：2026-12-31 05:5x；轮次：Round249；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r345-t5c-pone-newinjector`。

## 1. 测试设置
- 样本：pone `pone.exe`（104,437,248B SHA-256 `5dc964cb67814202519041cbfd833afcfd1d6dfeb815dc824876d9891f718bb8`）+ `pone.pck`（SIZE `acf7b01e…`）复制到 `work/game`（原样本 exe/pck 哈希见下）；合法测试 map `A=>B`（预检测试，不追求命中译文；`translation_maps_configured=[{"from":"A","to":"B"}]`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本pone.exe> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --map-file <r345\pone-valid.map> --state-dir <work\state> --observe-ms 6000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。

## 2. 实测结果（`run-pone.out.txt`、`state-artifacts/injection.json`）
- **CLI exit0**；injector PID **19800**、目标 PID **5340**、桶 `godot_4_6_0_x64`（suspended-inject）；`hooks_installed=True`、`state=running`、`target_alive=True`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=5340`、`module_base=0x7FFBA9720000`、`translation_maps_enabled=true`、`translation_maps_configured=[{"from":"A","to":"B"}]`、`ring_produced_captured=182`、`ring_consumed_captured=182`、`ring_produced_applied=0`、`ring_consumed_applied=0`、`ring_dropped_full=0`、`map_reload_attempts=0`、`module_unloaded/alive_after_unload/unload_worker_clean=true`。
- 结论：新 C# 预检 + Round242 新 injector 在 pone 4.6.0 精确桶（4 钩子）正常注入、捕获 182 条文本事件并安全卸载；测试 map `A=>B` 未命中任何文本，applied=0 符合预期；未影响另一版本桶。

## 3. 数据保护
- 运行后 APPDATA 新增 **1**、修改 **1**、删除 **1** 个文件（`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe SHA `5dc964cb…8bb8`、pck SHA `acf7b01e…b803` 未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `pone-valid.map`、`run-pone.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 4. 边界
- 本轮验证 Justan（r338）之外的第二桶 pone 新 injector 正常路径；Mobhent/GoingFlat 未在本轮用新 injector 重跑；pone 测试 map 未命中实际译文（applied0），不是翻译效果验收。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round255，记录提交领先5）。
