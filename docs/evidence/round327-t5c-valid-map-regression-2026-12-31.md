# Round233 证据：H 1.88.99 有效 map 完整真机回归（Justan 隔离副本 applied 14/14；数据已还原）

日期：2026-12-31 02:1x–02:2x；轮次：Round233；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r327-t5c-validmap-regression`。

## 1. 目的与输入
- 验证 Round232 更严格的启动前 map 校验不会误拒合法 map，且有效 map 仍能真机注入应用并安全卸载。
- map：复制历史实测过的 Justan 14 条测试译文 `r292-t5c-godotnative-justan-applied/evidence/justan-m9.map` 为 `r327/justan-valid.map`（1,441B、14 行，from=>to，每行中文前缀 `【中】汉化测试文本：…`；测试译文，非正式人工译文）。
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`；原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`，副本同哈希）。

## 2. 命令与实测（`run-valid-map.out.txt`、`state-artifacts/injection.json`）
`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file r327\justan-valid.map --state-dir <work\state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`
- **exit0**；injector PID **33120**、目标 PID **23052**、桶 `godot_4_7_0_justan_x64`（early-inject）、`hooks_installed=True`、`state=running`、`target_alive=True`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=23052`、`module_base=0x7FFAE2D60000`、`translation_maps_enabled=true`、`translation_maps_configured` 14 条；`ring_produced_captured=100`、`ring_consumed_captured=100`、`ring_produced_applied=14`、`ring_consumed_applied=14`、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`alive_after_observe=true`、三卸载字段 true。
- 结论：合法 14 条 map 通过新预检并实际注入应用 **14/14**、安全卸载；新预检未误拒该历史合法 map。

## 3. 数据保护（§1 硬规则）
- 运行前完整快照 `%APPDATA%\Godot` 到 `appdata-snapshot`（121 文件 / 11,631,859B，与基线同哈希）。
- 运行后新增 **10** 个文件（均 `app_userdata/JustanNPC/`：`dialogic/saves/global_info.txt`、`logs/godot.log`、`settings.cfg` 与 7 个 `shader_cache` `.cache`；无修改/删除既有文件；见 `appdata-after-run.json`）。
- 先复制 state 报告到 `state-artifacts/`，再整体清理并从快照还原 APPDATA；逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本哈希未变；残留进程 0。
- 仅在以上条件满足后清理 `work` 与 `appdata-snapshot`（均不存在）；审计目录保留 `justan-valid.map`、`run-valid-map.out.txt`、`state-artifacts/`、三份哈希表与 `appdata-before.json`/`appdata-after-run.json`/`appdata-restored.json`。

## 4. 边界
- 本轮仅验证 H 1.88.99 有效 map 正常路径（`--run`，Justan 桶）；未运行 `--run-project`、其他桶、热更新、强杀 A/B/C、极小超时/`hooks_skipped`；不视为 T5-C 全矩阵完成。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round235）。
