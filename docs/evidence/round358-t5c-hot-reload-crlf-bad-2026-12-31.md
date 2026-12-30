# Round262 证据：热更新 CRLF 坏表 2 类（重复 key / CRLF+NUL）均被拒绝旧表保留

日期：2026-12-31 06:5x；轮次：Round262；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector/DLL 为 Round253 固定时间戳正式 `out/`；非作弊 UI 验收；审计 `r358-t5c-hot-reload-crlf-bad`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本；初始 14 条 LF 合法 map；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 变体：`crlf_duplicate` = `A=>1\r\nA=>2\r\n`；`crlf_nul` = `A\x00B=>C\r\n`；第 6 秒原子替换 live map；每例后整体还原 APPDATA。

## 2. 实测结果（`result.json`）
| 用例 | 目标 PID / module_base | reload | 最终表 / applied |
|---|---|---|---|
| `crlf_duplicate` | 1840 / `0x7FFBA9720000` | attempts1 / **success0** / **errors1** / generation0 | 旧表 14 条；14/14 |
| `crlf_nul` | 24340 / `0x7FFBB3850000` | attempts1 / **success0** / **errors1** / generation0 | 旧表 14 条；14/14 |

- 两例均 CLI **exit0**；`ring_produced_captured=100`、`ring_produced_applied=14`；`module_unloaded/alive_after_unload/unload_worker_clean=true`；`procs=none`。
- 结论：CRLF 行尾剥离不会掩盖坏内容——CRLF 重复 key 与 CRLF+NUL 均被拒绝，旧 14 条表保留；与 Round261（CRLF 合法表成功）形成对照。

## 3. 数据保护
- 两例每例后均从快照整体还原 APPDATA，逐文件 size+SHA-256 与基线比较 **2/2 `userRestoredSame=true`**（121 文件/11,631,859B；`appdata-restored.json`）。
- 原样本 exe/pck 哈希未变；最终 `procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-*.map`、`run-*.out.txt`、`state-artifacts/`、`result.json`、APPDATA 哈希表。

## 4. 边界
- 本轮为 CRLF 坏表两个代表用例；其他坏表（LF 形式）已在 Round234/242/243/246 覆盖；未重跑其他桶；非作弊 UI 验收。
- 无代码改动、未升版、未 push（下一节点 Round265，记录提交领先9）。
