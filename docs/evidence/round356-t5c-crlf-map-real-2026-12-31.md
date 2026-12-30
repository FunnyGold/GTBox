# Round260 证据：H 1.88.99 + 固定时间戳 injector 真实 CRLF 合法 map 真机验证（applied 14/14）

日期：2026-12-31 06:4x；轮次：Round260；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector/DLL 为 Round253 固定时间戳正式 `out/`；非作弊 UI 验收；审计 `r356-t5c-crlf-map-real`。

## 1. 测试设置与结果
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- map：历史 14 条合法 `justan-valid.map`（LF）转为 CRLF，`justan-valid-crlf.map` 1,455B（14 个 CRLF 行结束）；用于验证 C# 预检允许 CRLF 且 native `load_map_file` CRLF 行尾剥离（Round242 修复）在启动路径真实有效。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 正式out gtbox_inject64.exe> --dll <G 正式out 桥DLL> --map-file <r356\justan-valid-crlf.map> --state-dir <work\state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- **CLI exit0**；injector PID **23644**、目标 PID **20056**、桶 `godot_4_7_0_justan_x64`（early-inject）、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=20056`、`module_base=0x7FFBA9720000`、`translation_maps_enabled=true`、maps **14**、`ring_produced_captured=100`、`ring_consumed_captured=100`、`ring_produced_applied=14`、`ring_consumed_applied=14`、`ring_dropped_full=0`、`map_reload_attempts=0`、三卸载字段 true。
- 结论：真实 CRLF 合法 map 通过 C# 启动前预检与 native 启动解析（CRLF 行尾不误报控制字符），14 条全部应用（14/14）并安全卸载；CRLF 支持真实路径验证通过。

## 2. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `justan-valid-crlf.map`、`run-crlf-map.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 3. 边界
- 本轮仅验证 CRLF 合法 map 的启动路径（Justan 桶）；未测热更新 CRLF 替换、其他桶；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round265，记录提交领先7）。
