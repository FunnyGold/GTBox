# Round240 证据：H 1.88.99 强杀用例 B——强杀 injector 后目标残留、无 report、不伪造 clean；人工清理副本后残留 0

日期：2026-12-31 05:1x–05:2x；轮次：Round240；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r335-t5c-kill-injector`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`，副本同哈希）；合法 14 条 map；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <justan-valid.map> --state-dir <work\state> --observe-ms 8000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 审计 Python 启动 CLI（PID13472）、看到 `state=running … pid=22944 hooks_installed=True` 后，仅对 injector PID10156 执行 `taskkill /PID 10156 /F`；观察目标 PID22944 是否残留及 CLI 退出/报告；随后仅对本次隔离副本目标 PID22944 人工 `taskkill /F` 清理并记录（不杀其它用户进程）。

## 2. 实测结果（`result.json`、`run-kill-injector.out.txt`）
- `taskkill /PID 10156 /F`（injector）→ **rc=0**（`SUCCESS: The process with PID 10156 has been terminated.`）。
- 强杀 injector 后即时：`injector_alive_after_kill=false`、**`target_alive_after_kill_injector=true`**（目标进程与已加载 DLL 残留，符合预期）。
- CLI：**exit1**；输出 `injector 已退出 rc=1`、**`失败：injector 退出（rc=1）但没有 report：`**、`结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`；CLI 返回时目标仍存活（`target_alive_after_cli_returns=true`、`injector_alive_after_cli_returns=false`）。
- state 目录文件：`capture.jsonl`、`injector.out.log`、`injector.err.log`、`receipt.jsonl`；**无 `injection.json`（report_exists=false）**，无健康报告/无 clean 字段可伪造。
- 人工清理：仅对本次隔离副本目标 PID22944 执行 `taskkill /F` → rc=0；随后 `target_alive_end=false`、`injector_alive_end=false`，外部 `procs=none`。
- 结论：强杀 injector 后目标/DLL 残留；C# 以 exit1 如实失败（“没有 report”、不伪造 clean）；需人工清理残留目标副本；清理后残留 0。

## 3. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work` 与 `appdata-snapshot`（均不存在）。
- 审计保留 `justan-valid.map`、`run-kill-injector.out.txt`、`result.json`、`state-artifacts/`（无 injection.json）、`appdata-before/after-run/restored.json`。

## 4. 边界
- 强杀 A（Round239，杀宿主 CLI，stop.control 收敛写报告）、B（本轮，杀 injector，目标残留无 report）、C（Round238，杀目标，报告如实失败）三例均已实测；`hooks_skipped`、其他坏 map 热更新输入仍未执行；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先6）。
