# Round269 证据：T5-D 长稳/多轮热更新实测（32 秒内合法/坏表交替 5 次替换，稳定 clean）

日期：2026-12-31 07:0x；轮次：Round269；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；实验 injector/DLL 为 Round253 固定时间戳正式 `out/`；非作弊 UI 验收；审计 `r364-t5d-multi-hotreload`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 初始 live map 14 条 LF；`--observe-ms 32000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`；审计脚本在 5/10/15/20/25 秒依次原子替换 live map：
  1. `valid_crlf15`（14→15，CRLF，新增 Start）
  2. `bad_dup`（`A=>1\nA=>2\n` 重复 key）
  3. `valid_lf16`（LF 16 条，新增 Start+Quit）
  4. `bad_empty`（0 字节）
  5. `valid_crlf17`（CRLF 17 条，新增 Options）

## 2. 实测结果（`run-multi.out.txt`、`state-artifacts/`）
- **CLI exit0**；目标 PID **23940**、`module_base=0x7FFBB28F0000`、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：
  - `map_reload_attempts=5`、**`map_reload_success=3`**、**`map_reload_errors=2`**、**`map_generation=6`**
  - `translation_maps_configured` **17** 条（最终 CRLF 合法表）
  - `ring_produced_captured=100`、`ring_consumed_captured=100`、**`ring_produced_applied=15`、`ring_consumed_applied=15`**
  - **`ring_dropped_full=0`**、`alive_after_observe=true`、`translation_maps_enabled=true`、三卸载字段 true。
- 结论：32 秒窗口内 5 次热更新（3 次合法 LF/CRLF、2 次坏表重复 key/空表）稳定处理：合法表逐次生效（generation 0→2→4→6，最终 17 条），坏表拒绝并保留上一合法表，目标存活、无环溢出（dropped_full=0）、applied 15/15，最终安全卸载、无残留。未出现崩溃/卡死/错误回填。

## 3. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-*.map`、`run-multi.out.txt`、`state-artifacts/`、APPDATA 哈希表。

## 4. 边界
- 本轮验证单次运行 32s 内 5 次热更新稳定性；未做更长（分钟级/小时级）长稳、内存/FPS 曲线、其他三桶、RichTextLabel 4.7.2 或 T5-E；`applied=15` 为已捕获文本上限，新增 Quit/Options 未在捕获窗口命中不代表失败。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round275，记录提交领先5）。
