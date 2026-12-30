# Round250 证据：H 1.88.99 + 新 injector Mobhent（4.7.2，1 钩子）桶正常注入回归（applied 1/1）

日期：2026-12-31 05:5x–06:1x；轮次：Round250；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r346-t5c-mobhent-newinjector`。

## 1. 测试设置
- 样本：Mobhent `Mobhent.exe`（477,538,104B SHA-256 `6908c8c776d92ced51075acae33e6d1db57ff1fd1c7e850f47ec4baa46e58ce5`）单文件隔离副本；合法 1 条测试 map `SYSTEM=>【中】汉化测试文本：SYSTEM`（45B，复制自历史 `r296/mobhent-launch-live.map`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本Mobhent.exe> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --map-file <r346\mobhent-valid.map> --state-dir <work\state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。

## 2. 实测结果（`run-mobhent.out.txt`、`state-artifacts/injection.json`）
- **CLI exit0**，耗时 **22,622ms**；injector PID **25052**、目标 PID **3164**、桶 `godot_4_7_2_mobhent_x64`（suspended-inject）、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`target_pid=3164`、`module_base=0x7FFBB3390000`、`translation_maps_enabled=true`、`translation_maps_configured=[{"from":"SYSTEM","to":"【中】汉化测试文本：SYSTEM"}]`、`ring_produced_captured=63`、`ring_consumed_captured=63`、**`ring_produced_applied=1`、`ring_consumed_applied=1`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`module_unloaded/alive_after_unload/unload_worker_clean=true`。
- 结论：新 C# 预检 + Round242 新 injector 在 Mobhent 4.7.2（1 钩子）精确桶正常就绪（ready-timeout 30000ms 内），捕获 63 条文本事件并实际应用 1/1、安全卸载；新 injector 未影响该桶。与 Round236 极小 ready-timeout=1ms 的失败路径形成对照（正常超时参数下可正常完成）。

## 3. 数据保护
- 运行后 APPDATA 新增 **37** 个文件（Mobhent 首次启动产生用户数据/日志/缓存；无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 SHA-256 未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `mobhent-valid.map`、`run-mobhent.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 4. 边界
- 本轮验证 Justan（r338）、pone（r345）之外的第三桶 Mobhent；GoingFlat 尚未用新 injector 重跑；`hooks_skipped` C# 分支仍未真机；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round255，记录提交领先6）。
