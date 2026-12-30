# Round261 证据：热更新 CRLF 合法新表真机通过（H 1.88.99 + 固定时间戳 injector，新译文真实 applied）

日期：2026-12-31 06:4x；轮次：Round261；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector/DLL 为 Round253 固定时间戳正式 `out/`；非作弊 UI 验收；审计 `r357-t5c-hot-reload-crlf`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；初始 14 条 LF map；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 变体：`variant-success-crlf.map` 1,525B（15 个 CRLF 行结束），在原 14 条后新增 `Start=>【中】汉化测试文本：开始（热更新CRLF新增）`。
- 命令：`gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 正式out injector> --dll <G 正式out DLL> --map-file <work/live.map> --state-dir <work/state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`；第 6 秒原子替换 live map 为 CRLF 变体。

## 2. 实测结果（`run-success-crlf.out.txt`、`state-artifacts/`）
- **CLI exit0**；injector（日志首行）与目标 PID **23716**、`module_base=0x7FFBA9720000`、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：`translation_maps_enabled=true`、`translation_maps_configured` 15 条；**`map_reload_attempts=1`、`map_reload_success=1`、`map_reload_errors=0`、`map_generation=2`**；`ring_produced_captured=100`、`ring_consumed_captured=100`、**`ring_produced_applied=15`、`ring_consumed_applied=15`**、`ring_dropped_full=0`、三卸载字段 true。
- 新译文真实 applied 证据（`capture.jsonl`）：`text_captured` seq1 pid23716 文本 `Start`；`text_applied` seq2 `map_index:14`、`applied:true`、length 61、text `【中】汉化测试文本：开始（热更新CRLF新增）`。
- 结论：CRLF 行结束的合法新表热更新成功（load_map_file CRLF 行尾剥离在热更新路径也有效），新译文实际应用于新 Label；applied 从 14 增至 15、安全卸载。

## 3. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-success-crlf.map`、`run-success-crlf.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 4. 边界
- 本轮验证 CRLF 合法热更新成功；CRLF 坏表（如 CRLF 中的控制字符/NUL）未单独测试（NUL/TAB 等 LF 坏表已测）；未重跑其他桶；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round265，记录提交领先8）。
