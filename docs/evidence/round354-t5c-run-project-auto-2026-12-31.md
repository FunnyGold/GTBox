# Round258 证据：H 1.88.99 + 固定时间戳 injector `--run-project` 自动 baseline 路径真机回归（baseline+live 均 clean，applied 14/14）

日期：2026-12-31 06:3x；轮次：Round258；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 本轮未改）；实验 injector/DLL 为 Round253 固定 PE 时间戳正式 `out/`（injector `E98D542A…99AD`、DLL `8BBDF214…954D`）；非作弊 UI 验收；审计 `r354-t5c-run-project-auto`。

## 1. 设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 项目：`G:\AI\DeepSeek\gtbox-compat-20261221\new-godot-triage\data\justannpc\projects\8a534f8488b733aa674e56742ec73167.project.json`（429,103B）；**不传 `--baseline-capture`**，由编排自动执行 baseline。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run-project --project <项目JSON> --game <work副本exe> --out-dir <r354\out> --injector <G 正式out gtbox_inject64.exe> --dll <G 正式out 桥DLL> --baseline-ms 8000 --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。

## 2. 实测结果（`run-run-project-auto.out.txt`、`out/run-summary.json`、baseline/live `injection.json`）
- **CLI exit0**，耗时 **27,695ms**。
- baseline：injector PID **23372** / 目标 PID **23200**、`hooks_installed=True`、`injector rc=0`、三卸载字段 true；`state=stopped_clean`、`ok=true`。
- `project→map：entries=14 eligible=636 omitted=0 selection_mode=observed_capture_ranked`。
- live：injector PID **23852** / 目标 PID **3904**、`hooks_installed=True`、`injector rc=0`、三卸载字段 true。
- `run-summary.json`：`status=ok`、`ok=true`、`exit_code=0`、`baseline_mode=launched`；`map.entries=14`、`eligible_unique_keys=636`、`omitted_due_to_bridge_cap=0`；`baseline.ok=true`、`baseline.state=stopped_clean`、`baseline.pid=23200`；`live.ok=true`、`live.state=stopped_clean`、`live.pid=3904`、`live.captured=100`、`live.applied=14`、`live.dropped_full=0`、`live.maps_configured=14`、`live.alive_after_observe=true`、`live.unload_worker_clean=true`、`live.module_unloaded=true`、`live.alive_after_unload=true`。
- live `injection.json`：`target_pid=3904`、`module_base=0x7FFBAD310000`、`translation_maps_enabled=true`、`ring_produced_captured=100`、`ring_consumed_captured=100`、`ring_produced_applied=14`、`ring_consumed_applied=14`、三卸载 true。
- 结束 `procs=none`。结论：自动 baseline 启动→map→live 两阶段在 H1.88.99 + 固定时间戳正式 injector 下完整通过；与 Round247 复用 capture 路径互补，`--run-project` 两条正常路径均验证。

## 3. 数据保护
- 运行后 APPDATA 新增 **11** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `out/`（run-summary、live.map、baseline/live 报告与 capture）、`run-run-project-auto.out.txt`、APPDATA 哈希表。

## 4. 边界
- 本轮验证 `--run-project` 自动 baseline 路径（Justan 桶）；其他三桶/失败路径/`map_empty` 未在本轮复跑（历史 r295/r296/r302 已测）；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round265，记录提交领先5）。
