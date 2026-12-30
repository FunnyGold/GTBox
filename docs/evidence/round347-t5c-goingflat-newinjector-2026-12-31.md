# Round251 证据：H 1.88.99 + 新 injector GoingFlat（4.4.1，4 钩子）桶正常注入回归（applied 7/7）；四桶新 injector 正常路径补齐

日期：2026-12-31 06:0x；轮次：Round251；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r347-t5c-goingflat-newinjector`。

## 1. 测试设置
- 样本：GoingFlat 目录 12 文件复制到 `work/game`（总大小一致；`GoingFlat.exe` 原样本 SHA-256 `6e1b3b97655176f1e3ff6852f82ce4ed868de1a7e1715813dbe575dea190a23a`，副本同哈希）；合法 7 条测试 map（510B，复制自历史 `r296/goingflat-reuse-live.map`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本GoingFlat.exe> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --map-file <r347\goingflat-valid.map> --state-dir <work\state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。

## 2. 实测结果（`run-goingflat.out.txt`、`state-artifacts/injection.json`）
- **CLI exit0**，耗时 **26,257ms**；injector PID **13416**、目标 PID **16656**、桶 `godot_4_4_1_goingflat_x64`（suspended-inject）、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=16656`、`module_base=0x7FFBAD310000`、`translation_maps_enabled=true`、`maps_configured=7`、`ring_produced_captured=32`、`ring_consumed_captured=32`、**`ring_produced_applied=7`、`ring_consumed_applied=7`**、`ring_dropped_full=0`、`map_reload_attempts=0`、三卸载字段 true。
- 结论：新 C# 预检 + Round242 新 injector 在 GoingFlat 桶正常就绪、捕获 32 条事件、应用 7/7、安全卸载；该桶未受影响。

## 3. 四桶新 injector 正常路径回归汇总
- Justan 4.7.0（r338）：applied 15/15、三卸载 true、exit0。
- pone 4.6.0（r345）：captured 182/182、applied 0（测试 map 未命中）、三卸载 true、exit0。
- Mobhent 4.7.2（r346）：applied 1/1、三卸载 true、exit0。
- **GoingFlat 4.4.1（本轮 r347）：applied 7/7、三卸载 true、exit0。**
- 四精确桶（Justan/pone/Mobhent/GoingFlat）均已在 H 1.88.99 + Round242 新实验 injector 下完成正常注入/卸载回归（pone 为未命中 map，applied0 非效果验收）。

## 4. 数据保护
- 运行后 APPDATA **新增 1、修改 1、删除 1** 个文件（`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe SHA 未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `goingflat-valid.map`、`run-goingflat.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 5. 边界
- 本轮为四桶正常路径回归补齐；`hooks_skipped` C# 分支仍未真机触发（Round248 仅 native 无 shm 事件）；pone 未命中译文；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round255，记录提交领先7）。
