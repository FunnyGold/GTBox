# Round248 证据：native injector 直接运行（无 `--capture/--map`）触发 `hooks_skipped: no_shm_channel_requested` 并安全卸载

日期：2026-12-31 06:0x；轮次：Round248；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector 为 Round242 重编版（`F1FC82C1…9C2E`）；非作弊 UI 验收；审计 `r344-t5c-hooks-skipped`。

## 1. 背景与范围
- `GodotNativeSession.Run`（C# `--run`）始终传 `--capture <state/capture.jsonl>`，即总是请求 shm；正常路径不会触发“未请求共享内存”的 `hooks_skipped`。
- 为验证 native bridge 的 `hooks_skipped` 事件与 injector 处理，本轮直接运行实验 `gtbox_inject64.exe`（不传 `--capture`、`--map-file`、`--map`），以 Justan 隔离副本 + APPDATA 快照实测。

## 2. 测试设置与结果
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 命令：`experimental/godot_bridge/out/gtbox_inject64.exe --exe <work副本exe> --dll <新实验桥DLL> --receipt <state/receipt.jsonl> --report <state/injection.json> --observe-ms 2000 --early-inject --graceful-unload`（无 capture/map，`want_shm=false`）。
- 输出：injector PID 自身 log；`CreateRemoteThread(LoadLibraryW): dispatched=1 exit=0xB3710000 module_loaded=1 base=0x7FFBB3710000 size=57344`；**injector exit0**；`procs=none`。
- `state/receipt.jsonl` 事件：`{"event":"hooks_skipped","pid":25340,...,"reason":"no_shm_channel_requested",...}`（无 `hooks_installed`）；后续 `hook_stats`。
- `state/injection.json`：`target_pid=25340`、`module_base=0x7FFBB3710000`、`module_loaded=true`、`module_unloaded=true`、`alive_after_observe=true`、`alive_after_unload=true`、`unload_worker_clean=true`、`unload_requested=true`、`terminated_by_test_harness=true`；无 ring/map 字段（未请求 shm，符合预期）。
- 结论：native bridge 在未请求 shm 时如实写 `hooks_skipped`（reason=`no_shm_channel_requested`），不伪造 `hooks_installed`；injector 不崩溃、观察后 graceful unload、终止本次测试目标并正常退出；残留 0。
- 边界：本轮验证的是 native `hooks_skipped` 事件/卸载；C# `--run` 的 `hooks_skipped` 分支仍未被实际触发（它总是请求 shm；C# 源码中已处理 `hooks_skipped` 事件，但需要未来注入器/单元测试或故障注入才能覆盖该分支），不声称 C# 分支真机通过。

## 3. 数据保护
- 运行后 APPDATA 新增 **5** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `run-hooks-skipped.out.txt`、`state/`（receipt/injection）、`appdata-before/after-run/restored.json`。

## 4. 边界
- 未测 C# `--run` 的 `hooks_skipped` 分支；未重跑四桶正常路径（仅 Justan 历史路径）；其他 T5-C 项目状态见累计清单。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round255，记录提交领先4）。
