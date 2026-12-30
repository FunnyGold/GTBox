# Round243 证据：新 injector 热更新坏表矩阵 5 类（孤立 CR / 嵌套=> / from128 / to256 / 65 条）全部拒绝旧表保留

日期：2026-12-31 05:3x–05:5x；轮次：Round243；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`gtbox_inject64.exe` SHA `F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r339-t5c-hot-reload-bad-matrix`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；初始合法 14 条 map（`initial.map`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 新实验gtbox_inject64.exe> --dll <G 新实验桥DLL> --map-file <work/live-{case}.map> --state-dir <work/state-{case}> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`；第 6 秒原子替换 live map 为各坏表变体；每例后整体还原并校验 APPDATA；保存 `state-artifacts/`。

## 2. 五类结果（`result.json`）
| 用例 | 变体 | 目标 PID / module_base | reload | 最终表 | applied |
|---|---|---|---|---|---|
| `lone_cr` | `A=>1\rB=>2\n`（行内孤立 CR） | 23372 / `0x7FFBB33E0000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条 | 14/14 |
| `nested_arrow` | `A=>B=>C\n` | 19844 / `0x7FFBB33E0000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条 | 14/14 |
| `from128` | 128 字节 from + `=>x` | 25136 / `0x7FFBB33E0000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条 | 14/14 |
| `to256` | `A=>` + 256 字节 to | 19928 / `0x7FFBB33E0000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条 | 14/14 |
| `toomany65` | 65 条 `KeyNN=>译NN` | 20932 / `0x7FFBB3850000` | attempts1 / success0 / errors1 / generation0 | 旧表 14 条 | 14/14 |

- 五例：CLI **exit0**；`hooks_installed=True`、captured100/100、applied14/14、`module_unloaded/alive_after_unload/unload_worker_clean=true`；结束后无残留进程。
- 结论：孤立 CR（行内控制字符）、嵌套 `=>`、from>127B、to>255B、超 64 条五类热更新坏表均被拒绝，`map_reload_success=0`、`map_reload_errors=1`、`map_generation=0`，旧 14 条映射表保留；无崩溃/无错误回填/不伪造 clean。

## 3. 数据保护
- 五例每例后均从 `appdata-snapshot` 整体还原 APPDATA，逐文件 size+SHA-256 与基线比较 **5/5 `userRestoredSame=true`**（121 文件/11,631,859B；`appdata-restored.json`、`result.json`）。
- 原样本 exe/pck 哈希未变；最终 `procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-*.map`、`run-*.out.txt`、`state-artifacts/`、`result.json`、`appdata-before/restored.json`。

## 4. 累计热更新覆盖
- 合法新表 success1（Round234/r328、Round242/r338）；重复 key、空表、NUL、TAB、孤立 CR、嵌套`=>`、from128、to256、65 条均拒绝并保留旧表（r328、r338、r339）。
- 仍未测：热更新其他坏表（非法 UTF-8/缺失分隔/空 from-to 等）作为运行中替换输入；`hooks_skipped`；四桶正常路径/`--run-project` 本轮未复跑；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先9）。
