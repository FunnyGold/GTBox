# Round236 证据：极小 `--ready-timeout-ms 1` 真机两例（Justan 落入 1000ms 下限内就绪；Mobhent 触发未就绪超时，失败不伪造 clean）

日期：2026-12-31 04:4x–05:0x；轮次：Round236；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r330-t5c-ready-timeout`（Justan）、`r331-t5c-ready-timeout-mobhent`（Mobhent）。

## 1. 源码语义（静态）
- `GodotNativeSession.Run` 等待就绪循环为 `while (sw.ElapsedMilliseconds < Math.Max(1000, o.ReadyTimeoutMs))`，即无论参数多小，实际至少等待 1000ms。
- 未就绪时：输出 `bridge 在 {o.ReadyTimeoutMs}ms 内未就绪：…` → `SignalStop(control, proc)` 写 `stop.control` 并 `WaitForExit(5000)` → `Fail` 返回 exit1、`State=failed`；不杀目标、不伪造 clean。

## 2. Justan 例（`r330`）
- 样本 Justan 隔离副本（exe/pck 哈希与原样本一致）；命令 `--run --map-file justan-valid.map --observe-ms 5000 --ready-timeout-ms 1 --stop-timeout-ms 10000`；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 实测：**exit0**，耗时 **9100ms**；injector PID **20996**、目标 PID **23876**、`module_base=0x7FFBAD310000`、`hooks_installed=True`、`state=running`（在 1000ms 钳制窗口内就绪，未触发超时）；injector rc0；`module_unloaded/alive_after_unload/unload_worker_clean=true`；`ring_produced_captured=34`/`consumed=34`、applied 0、map_reload_attempts=0；`procs=none`。
- 运行新增 10 个 APPDATA 文件（无修改/删除）；随后整体从快照还原，121 文件逐文件 size+SHA-256 与基线一致 **`userRestoredSame=true`**；原样本未变；work/快照在确认后清理。保留 `run-ready-timeout.out.txt`、`state-artifacts/`、三份哈希表。

## 3. Mobhent 例（`r331`，真正触发超时）
- 样本 Mobhent 单文件隔离副本（`Mobhent.exe` 477,538,104B，SHA-256 `6908c8c776d92ced51075acae33e6d1db57ff1fd1c7e850f47ec4baa46e58ce5` 与原样本一致）；`--run --map-file mobhent-valid.map --observe-ms 2000 --ready-timeout-ms 1 --stop-timeout-ms 10000`；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 实测：**exit1**，耗时 **10172ms**；输出 `已启动 injector pid=16648（godot_4_7_2_mobhent_x64，suspended-inject）` → **`失败：bridge 在 1ms 内未就绪：`** → `state_dir=…` → `结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`。
- `state` 目录存在，含 `stop.control`（5B）、`injector.out.log`（517B）、`receipt.jsonl`（14,895B）、`capture.jsonl`（0B）、`injection.json`（2,037B）。`injector.out.log`：target PID **20516**、`suspended=1`、LoadLibrary 派发成功 module base `0x7FFBA46B0000` size 57,344、`bootstrap_seen=1`、ResumeThread；随后 stop.control 触发 graceful unload。
- `injection.json`：`target_pid=20516`、`module_base=0x7FFBA46B0000`、`module_loaded=true`、`module_unloaded=true`、`unload_requested=true`、`requested_suspended_injection=true`、`primary_thread_resumed=true`、`hooks_bootstrap_seen_before_resume=true`、`unload_worker_clean=true`、`alive_after_unload=true`、`terminated_by_test_harness=true`、`translation_maps_enabled=true`。
- 该用例未拿到 `hooks_installed` 就超时，C# 按语义返回失败（exit1，不报告 stopped_clean）；通过 `stop.control` 让 injector 安全卸载并终止本次测试目标，**结束后 `procs=none`**（injector/目标均已退出，未杀任何用户其它进程）。
- 数据保护：运行新增 1 个 APPDATA 文件（无修改/删除）；整体从快照还原后 121 文件 **`userRestoredSame=true`**；原样本 SHA-256 未变；work/快照已清理，审计保留输出、state 报告与哈希表。

## 4. 边界
- 本轮覆盖极小 `--ready-timeout-ms 1`：Justan 在最小等待 1000ms 内正常就绪（exit0 clean）；Mobhent 触发未就绪超时（exit1、不伪造 clean、stop.control 收敛、procs none）。未覆盖 `--stop-timeout-ms` 极小、`hooks_skipped`、强杀 A/B/C、其他坏 map 热更新；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先2）。
