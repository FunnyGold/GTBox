# Round247 证据：H 1.88.99 + 新 injector `--run-project --baseline-capture` 复用路径真机回归（map14、applied14/14、summary ok）

日期：2026-12-31 05:3x–05:5x；轮次：Round247；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 本轮未改）；实验 injector 为 Round242 重编版（`F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r343-t5c-run-project-reuse`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 输入项目：`G:\AI\DeepSeek\gtbox-compat-20261221\new-godot-triage\data\justannpc\projects\8a534f8488b733aa674e56742ec73167.project.json`（429,103B）；baseline capture 复用历史 `r295-t5c-godotnative-run-project\evidence\runproject-launch-baseline\capture.jsonl`（不启动 baseline）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run-project --project <项目JSON> --game <work副本exe> --out-dir <r343\out> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --baseline-capture <历史capture> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。

## 2. 实测结果（`run-run-project.out.txt`、`out/run-summary.json`、`out/live/injection.json`）
- 输出：`复用已有 baseline capture …（不启动 baseline）` → `project→map：entries=14 eligible=636 omitted=0 selection_mode=observed_capture_ranked` → `阶段2/2 live 应用（--map-file …\live.map）`。
- live：injector PID **20216**、目标 PID **5024**、桶 `godot_4_7_0_justan_x64`（early-inject）、`hooks_installed=True`、`state=running`；`injector 已退出 rc=0`；`结果：status=ok map_entries=14 live_clean=True`；CLI **exit0**。
- `run-summary.json`：`status=ok`、`ok=true`、`exit_code=0`、`baseline_mode=reused`；`map.entries=14`、`eligible_unique_keys=636`、`omitted_due_to_bridge_cap=0`；`live.ok=true`、`live.exit_code=0`、`live.state=stopped_clean`、`live.pid=5024`、`live.hooks_installed=true`、`live.captured=100`、`live.applied=14`、`live.dropped_full=0`、`live.maps_configured=14`、`live.alive_after_observe=true`、`live.unload_worker_clean=true`、`live.module_unloaded=true`、`live.alive_after_unload=true`。
- `injection.json`：`target_pid=5024`、`module_base=0x7FFBAD310000`、`translation_maps_enabled=true`、`ring_produced_captured=100`、`ring_consumed_captured=100`、`ring_produced_applied=14`、`ring_consumed_applied=14`、`module_unloaded/alive_after_unload/unload_worker_clean=true`；`maps_configured=14`。
- 结论：新 C# 启动前完整 map 校验与 Round242 新 native injector 下，`--run-project --baseline-capture` 复用路径正常：生成 14 条合法 map、通过预检、真实注入应用 14/14、安全卸载、summary ok；未启动 baseline；项目→map 的 observed_capture_ranked 选择与历史一致。

## 3. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `out/`（run-summary、live.map、live 报告/capture）、`run-run-project.out.txt`、APPDATA 哈希表。

## 4. 边界
- 本轮验证 `--run-project` 的 **baseline-capture 复用**路径（Justan 桶）；未重跑自动 baseline 启动路径、其他三桶、`map_empty`/失败路径（历史 r295/r296/r302 已测）。
- `hooks_skipped` 真机仍未测；四桶全部正常路径未在本轮重跑；T5-C 负向全矩阵接近完成但 `hooks_skipped` 未验证。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round255，记录提交领先3）。
