# Round246 证据：新 injector 热更新坏表矩阵补测 5 类（非法 UTF-8 / 缺分隔 / 空 from / 空 to / # key）全部拒绝旧表保留

日期：2026-12-31 05:5x–06:0x；轮次：Round246；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`gtbox_inject64.exe` SHA `F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r342-t5c-hot-reload-bad-matrix2`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；初始合法 14 条 map；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --map-file <work/live-{case}.map> --state-dir <work/state-{case}> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`；第 6 秒原子替换 live map；每例后整体还原并校验 APPDATA；保存 `state-artifacts/`。

## 2. 五类结果（`result.json`）
| 用例 | 变体 | 目标 PID / module_base | reload | 最终表 / applied |
|---|---|---|---|---|
| `invalid_utf8` | 原始字节 `FF FE 0A` | 3680 / `0x7FFBAD310000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条；14/14 |
| `nosep` | `A:1\n` | 24028 / `0x7FFBAD310000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条；14/14 |
| `empty_from` | `=>B\n` | 20936 / `0x7FFBAD310000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条；14/14 |
| `empty_to` | `A=>\n` | 15732 / `0x7FFBAD310000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条；14/14 |
| `hash_key` | `#tag=>标签\n` | 21572 / `0x7FFBB3850000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条；14/14 |

- 五例均 CLI **exit0**、`hooks_installed=True`、captured100/100、applied14/14、`module_unloaded/alive_after_unload/unload_worker_clean=true`、`procs=none`。
- 结论：非法 UTF-8、缺分隔、空 from、空 to、`#` mapping key 五类热更新坏表均被拒绝，reload_errors=1、generation=0、旧 14 条保留；无崩溃/无错误回填/不伪造 clean。

## 3. 数据保护
- 五例每例后均从快照整体还原 APPDATA，逐文件 size+SHA-256 与基线比较 **5/5 `userRestoredSame=true`**（121 文件/11,631,859B；`appdata-restored.json`、`result.json`）。
- 原样本 exe/pck 哈希未变；最终 `procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-*.map`、`run-*.out.txt`、`state-artifacts/`、`result.json`、`appdata-before/restored.json`。

## 4. 累计热更新覆盖
- 合法新表 success1（r328、r338）。
- 坏表拒绝并保留旧表：重复 key、空表、NUL、TAB、孤立 CR、嵌套`=>`、from128、to256、65 条（r328/r338/r339）、非法 UTF-8、缺分隔、空 from、空 to、`#` key（本轮 r342）。
- 仍未测：热更新 `hooks_skipped`、热更新中 `#` key 与合法行混合等边界；四桶正常路径/`--run-project` 本轮未复跑；T5-C 负向全矩阵接近完成但 `hooks_skipped` 未测。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round255，记录提交领先2）。
