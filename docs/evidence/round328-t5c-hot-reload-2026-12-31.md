# Round234 证据：H 1.88.99 运行中热更新真机三例（合法新表成功 / 重复 key 坏表拒绝 / 空表拒绝，旧表保留）

日期：2026-12-31 04:3x–04:5x；轮次：Round234；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r328-t5c-hot-reload`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，哈希与原样本一致）；`%APPDATA%\Godot` 完整快照到 `appdata-snapshot`（121 文件/11,631,859B，快照同哈希）。
- 初始 map：历史合法 14 条测试译文 `initial.map`（1,441B，复制自 r327 `justan-valid.map`）。
- 命令模板：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <work/live-{case}.map> --state-dir <work/state-{case}> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 流程：启动 CLI 后等待 6 秒（观察窗口内、hooks 就绪后），写 `.tmp` 并 `os.replace` 原子替换 live map 为变体；等待 CLI 完成；每例后整体从快照还原 APPDATA 并逐文件比对 `userRestoredSame=true`；保存 `state-artifacts/`。

## 2. 三例结果
| 用例 | 变体 | H CLI | 目标/注入 | reload | 最终 map | 卸载 |
|---|---|---|---|---|---|---|
| `success` | 14 条 + `Start=>【中】汉化测试文本：开始（热更新新增）`（15 条） | exit0 | injector PID22792 / 目标 PID22020 / module_base `0x7FFBA46B0000`；hooks_installed；applied 15/15 | attempts1 / success1 / errors0 / generation2 | configured 15 条（含新增 Start） | module_unloaded/alive_after_unload/unload_worker_clean 全 true |
| `bad_duplicate` | `A=>1\nA=>2\n` 重复 key | exit0 | injector PID23112 / 目标 PID20300 / module_base `0x7FFBA46B0000`；hooks_installed；applied 14/14 | attempts1 / success0 / errors1 / generation0 | configured 仍 14 条旧表 | 三字段全 true |
| `empty` | 0 字节 | exit0 | injector PID2276 / 目标 PID5284 / module_base `0x7FFBA46B0000`；hooks_installed；applied 14/14 | attempts1 / success0 / errors1 / generation0 | configured 仍 14 条旧表 | 三字段全 true |

- **新译文真实 applied 证据**（`state-artifacts/success/capture.jsonl`，115 行）：`text_captured` seq1 `Label::set_text` pid22020 文本 `Start`；`text_applied` seq2 `map_index:14`、`applied:true`、length 57、text `【中】汉化测试文本：开始（热更新新增）`。即热更新后的第 15 条 map 在本次运行内实际应用到新启动的 Label，applied 从 14 增至 15。
- 坏表（重复 key）与空表均被拒绝：`map_reload_success=0`、`map_reload_errors=1`、`map_generation=0`、`translation_maps_configured` 保持初始 14 条；目标保持存活并最终安全卸载，unload 三字段全 true、CLI exit0，无崩溃/无错误回填。
- 三例 `procs=none`（结束后）。

## 3. 数据保护
- 每例后均从 `appdata-snapshot` 整体还原 `%APPDATA%\Godot`，逐文件 size+SHA-256 与基线比较 **3/3 `userRestoredSame=true`**（121 文件/11,631,859B；`appdata-restored.json`、`result.json`）。
- 原样本 exe/pck 哈希未变；残留进程 0；仅在还原与进程条件满足后清理 `work` 与快照（均不存在）；审计保留 `initial.map`、`variant-*.map`、`run-*.out.txt`、`state-artifacts/`（含各 `injection.json`、`capture.jsonl`）、`result.json`、`appdata-before/restored.json`。

## 4. 边界
- 本轮验证运行中热更新三例（合法新表真实应用、重复 key 坏表拒绝、空表拒绝并保留旧表）；未测其他坏 map（TAB/NUL/嵌套`=>`/超限等）作为热更新替换输入；热更新仅 `--run`，`--run-project` 两阶段未重跑。
- 未测强杀 A/B/C、极小 `--ready-timeout-ms`/`--stop-timeout-ms`、`hooks_skipped`；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；无代码改动/未升版/未 push（下一节点 Round235）。
