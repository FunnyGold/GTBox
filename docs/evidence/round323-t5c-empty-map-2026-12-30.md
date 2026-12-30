# Round228 证据：T5-C 负向——空 `--map-file` 启动路径实测（H 1.88.97，发现 fail-closed 缺口）

日期：2026-12-31 00:0x；轮次：Round228；产品/H：**1.88.97**（`0aca8882…`，无代码改动）；非作弊 UI 验收。审计目录 `r323-t5c-negativemap-empty`。

## 1. 用例与结果（审计 `run-empty-map.out.txt`、`state-artifacts/injection.json`）
- 样本：Justan `JustanNPC_0.2.exe` + `.pck` 隔离副本（`work/game`，两文件与原样本 SHA-256 一致）；`empty.map` 为 0 字节。
- 命令：`gtbox-cli.exe godotnative --run --game <work副本exe> --injector <实验gtbox_inject64.exe> --dll <实验gtbox_godot_bridge.dll> --map-file <r323\empty.map> --state-dir <work\state> --observe-ms 4000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 实测：**exit 0**；injector PID **41156**、目标 PID **3696**、桶 `godot_4_7_0_justan_x64`、`hooks_installed=True`、`state=running`；随后 `injector 已退出 rc=0`、`module_unloaded=True alive_after_unload=True unload_worker_clean=True`，报告摘要 `target_pid=3696`、`module_base=0x7FFAF7780000`、applied 0、`map_reload_attempts=0`、`alive_after_observe=true`；`capture.jsonl` 0B、`receipt.jsonl` 14,947B。
- `injection.json`：`translation_maps_configured=[]`、`translation_maps_enabled=false`、`ring_produced_applied=0`、`ring_consumed_applied=0`、`map_reload_errors=0`、三卸载字段全 true、`terminated_by_test_harness` 等字段见 `state-artifacts/injection.json`；未出现错误/拒绝日志。
- **结论（缺陷）**：空 map 在启动阶段**未被拒绝**，目标被启动并完成了真实注入（0 条映射、无译文应用），最后安全卸载。**不满足 T5-C 计划 §2 对“启动时空 map 应失败/报错、不注入应用”的 fail-closed 预期**；不崩溃、不伪造 clean、未错误回填（applied=0）。

## 2. 根因（静态核对）
- `experimental/godot_bridge/src/injector.cpp` `load_map_file`：只检查 `GetFileSizeEx <0 || >256KiB`，**允许 0 字节**（提示文案“映射文件为空/过大”但条件未含 `==0`）；0 行时循环结束返回 true、maps 为空。
- `GodotNativeSession.Run` 只做 `File.Exists(o.MapFile)`，未检查文件是否包含至少一条映射；因此空 map 通过预检 → 创建 state → 启动 injector → 目标启动/注入（0 映射）。
- 热更新路径 `maybe_reload_maps`：`load_map_file(p, rebuilt) || rebuilt.size() == before` 使空/仅注释表（0 行、大小未增）被拒绝并保留旧表；**该结论仅静态源码，未作热更新真机验证**。

## 3. 数据保护核对（硬规则 §1）
- 运行前对 `%APPDATA%\Godot` 完整复制到 `appdata-snapshot` 并验证与基线同哈希：121 文件 / 11,631,859B；隔离副本两文件哈希与原样本一致。
- 运行后真实 APPDATA 新增 **5** 文件（`app_userdata/JustanNPC/logs/godot.log` + `shader_cache` 4 个 `.cache`；见 `run-added-files.json`、`appdata-after-run.json`）。
- 脚本先整体清理并从快照还原 APPDATA，再对还原后整树逐文件 size+SHA-256 与 before 比对：**121 文件、`userRestoredSame=true`**（`appdata-restored.json`）；原样本哈希未变；残留进程 0。
- 仅在 `userRestoredSame=true` 且 procs=none 后清理 work 与 appdata-snapshot；审计目录保留 `appdata-before/after-run/restored.json`、`run-added-files.json`、`state-artifacts/`、`run-empty-map.out.txt`、`inspection.txt`、`preflight.json`、`empty.map`。无工作副本/快照残留。

## 4. 修复输入与下一步
- 修复方向：`GodotNativeSession.Run` 在创建 state/启动 injector 前校验 map 文件非空且至少含一条有效映射（或 native `load_map_file` 在启动场景拒绝 0 条，而热更新继续保留旧表）；补自测，重跑“空 map / 仅注释 map / 缺失 map”三例并确认 state 未建、injector/目标未启动、exit2。
- 尚未执行：空/仅注释 map 启动修复后回归、坏 map 其余类别（重复 key/超容量/过长/缺分隔/控制符/`=>`/`#`/非法 UTF-8）、运行中热更新真机、强杀 A/B/C、极小 `--ready-timeout-ms`/`--stop-timeout-ms`、`hooks_skipped`；本轮缺口不得记为已修复或 T5-C 全矩阵完成。
