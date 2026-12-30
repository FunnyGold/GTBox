# Round238 证据：H 1.88.99 强杀用例 C——hooks 就绪后强杀隔离目标；有界退出、报告如实失败、不伪造 clean

日期：2026-12-31 05:0x–05:1x；轮次：Round238；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r333-t5c-kill-target`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`，副本同哈希）；map 为合法 14 条 `justan-valid.map`；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）。
- 命令模板：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <justan-valid.map> --state-dir <work\state> --observe-ms 8000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 审计 Python 启动 CLI、逐行读取 stdout，等待 `state=running … pid=… hooks_installed=True` 出现后，仅对本次副本目标 PID 执行 `taskkill /PID <target> /F`（不杀其它进程、不杀 injector/CLI）；等待 CLI 退出（45s 等待上限内返回，未触发超时清理）。

## 2. 实测结果（`run-kill-target.out.txt`、`state-artifacts/injection.json`）
- 启动：injector PID **22668**；目标 PID **16856**；`hooks_installed=True`、`state=running`。
- 强杀目标 PID16856：`taskkill` **rc=0**（`SUCCESS: The process with PID 16856 has been terminated.`）。
- CLI：**exit1**（非 0、非 stopped_clean）；输出 `injector 已退出 rc=10`、`失败：injector 报告失败或不安全卸载（rc=10）：CreateRemoteThread`、`结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`。
- `injection.json`：`target_pid=16856`、`injector_pid=22668`、`module_base=0x7FFBA9720000`、`module_loaded=true`、**`module_unloaded=false`**、`alive_after_observe=false`、**`alive_after_unload=false`**、**`unload_worker_clean=false`**、`unload_requested=true`、`ring_produced_captured=0`、`ring_produced_applied=0`、`translation_maps_enabled=true`。
- 结束后 `tasklist` 对 `JustanNPC_0.2.exe` 与 `gtbox_inject64.exe` 均无匹配（`procs=none`）；CLI/injector 未挂死，有界退出（45s 等待未超时）。
- 结论：强杀目标后系统不伪造 clean；报告如实记录 `alive_after_observe=false`、`module_unloaded=false`、`unload_worker_clean=false`、`alive_after_unload=false`，CLI exit1；injector 退出码 10（`CreateRemoteThread` 错误路径）；残留进程 0。

## 3. 数据保护
- 运行后 APPDATA 新增 **1** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work` 与 `appdata-snapshot`（均不存在）。
- 审计保留 `justan-valid.map`、`run-kill-target.out.txt`、`state-artifacts/`、`appdata-before/after-run/restored.json`。

## 4. 边界
- 本轮只覆盖强杀用例 C（目标）；强杀 A（杀 CLI 宿主，injector/目标继续，需 stop.control 收敛）与 B（杀 injector，目标/DLL 残留并记录）未执行；`hooks_skipped` 与强杀后 `CreateRemoteThread` 错误路径的注入器内部原因未进一步定位。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先4）。
