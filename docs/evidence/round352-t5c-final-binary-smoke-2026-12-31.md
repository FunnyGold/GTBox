# Round256 证据：固定时间戳正式实验二进制真机冒烟（H 1.88.99 + injector `E98D542A…`，Justan applied 14/14）

日期：2026-12-31 06:2x；轮次：Round256；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验二进制为 Round253 固定 PE 时间戳的正式 `out/`（injector `E98D542A…99AD`、DLL `8BBDF214…954D`）；非作弊 UI 验收；审计 `r352-t5c-final-binary-smoke`。

## 1. 设置与结果
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；历史 14 条合法 map `justan-valid.map`（1,441B）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 正式out gtbox_inject64.exe> --dll <G 正式out gtbox_godot_bridge.dll> --map-file <justan-valid.map> --state-dir <work\state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- **exit0**；injector PID **23636**、目标 PID **17196**、桶 `godot_4_7_0_justan_x64`（early-inject）、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=17196`、`module_base=0x7FFBAD310000`、`translation_maps_enabled=true`、maps14、`ring_produced_captured=100`、`ring_consumed_captured=100`、**`ring_produced_applied=14`、`ring_consumed_applied=14`**、`ring_dropped_full=0`、`map_reload_attempts=0`、三卸载字段 true。
- 结论：Round253 固定 PE 时间戳后的正式三产物（与旧时间戳构建仅 4 字节不同）经 H 1.88.99 CLI 真机运行仍正常：合法 map 通过预检、注入应用 14/14、安全卸载、无残留。

## 2. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `justan-valid.map`、`run-smoke.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 3. 边界
- 本轮仅对固定时间戳正式二进制做一次 Justan 有效 map 运行冒烟；未重跑全部四桶/热更新；Round242/243/251 对同代码字节旧时间戳产物的测试仍为对应行为证据。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round265，记录提交领先3）。
