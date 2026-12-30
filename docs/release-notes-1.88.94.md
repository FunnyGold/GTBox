# GTBox 1.88.94 发布说明（Round146，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T5-C 起步）**：Godot 原生桥 **C# 会话控制面最小原型**——`godotnative --run`（显式 opt-in）：四精确桶校验通过后，按 `--injector`/`--dll` 显式提供的实验二进制启动自研 injector（suspended，Justan 桶自动 early-inject），轮询 `receipt.jsonl` 等 `hooks_installed`，观察 `--observe-ms`，写 `stop.control` 请求安全卸载，等 injector 退出并校验 `injection.json` 的 `module_unloaded`/`alive_after_unload`/`unload_worker_clean`，打印报告摘要。**不嵌入/不下载实验二进制**（必须显式给路径）、未知桶 fail-closed 不启动注入、不杀目标、不伪造 clean。
产品提交：`1264f9acc41789a0c60a28ef68840b668fdc53be`（1.88.94）；H 安装 `1.88.94+1264f9acc41789a0c60a28ef68840b668fdc53be`。
上次 GitHub 推送：Round145（`ac791ef5`）；下次推送节点：Round155。

## 变更（1.88.94）
- 新增 `src/GTBox.Core/Engines/GodotNativeSession.cs`：
  - `GodotNativeRunOptions`（GameExe/InjectorPath/DllPath/MapFile?/StateDir?/GameArgs/ObserveMs/ReadyTimeoutMs/StopTimeoutMs）与 `GodotNativeRunResult`。
  - `Run(options, log, onReady)`：① `GodotNativeBuckets.Check(gameExe)`，`!Matches` → 返回 3（未知桶）/2（已知桶不匹配/错误），**不创建 state_dir、不启动**；② injector/DLL/map 文件存在性；③ state_dir 必须为空/不存在（不改用旧会话目录），内部文件 `receipt.jsonl/capture.jsonl/injection.json/stop.control/injector.out.log/injector.err.log`；④ `ProcessStartInfo`（UseShellExecute=false、CreateNoWindow、stdout/stderr 重定向 UTF-8 落日志文件、stdin 关闭、WorkingDirectory=游戏目录）参数与实验 controller 对齐：`--exe --dll --receipt --capture --report --observe-ms <N> --suspended-inject|--early-inject --graceful-unload --control-file … [--map-file …] [--args <game-args>]`；⑤ 每 50ms 读 receipt，等 `hooks_installed` 且 bucket 匹配；`hooks_skipped`/进程早退/超时 → fail-closed（写 stop、等最多 5s、报告错误，不杀目标）；⑥ 打印 `state=… bucket=… pid=… hooks_installed=… target_alive=… report_ready=…`；观察后写 `stop\n` 到 `stop.control`，最多等 `StopTimeoutMs`；超时则报“injector 仍运行、未杀目标/未伪造 clean”；⑦ 读 `injection.json`，要求 injector exit0 且三字段 true 才 `stopped_clean`；`ReportField/ReportSummaryKeys` 供 CLI 摘要。
- `GodotNativeCommand.cs`：新增 `--run` 分支与用法（`--game <隔离副本exe> --injector <gtbox_inject64.exe> --dll <gtbox_godot_bridge.dll> [--observe-ms 8000] [--game-args "…"] [--state-dir <空目录>] [--map-file <map>] [--ready-timeout-ms/--stop-timeout-ms]`）；`--game-args` 解析特殊处理（值可能以 `--` 开头）；输出 report 摘要与 `结果：会话完成并安全卸载…`/`结果：会话失败（未伪造 clean…）`；退出码沿用 0/1/2/3。
- 版本六文件 1.88.94；Debug **1792/1792**、H **1791/1791**（本轮未新增断言）。

## 真机验证（`r290-t5c-godotnative-run`；H 1.88.94 CLI；显式实验 injector/DLL 路径；隔离副本；快照真实用户数据）
- 成功路径（pone.exe + pone.pck 隔离副本；真实 `AppData\Roaming\Godot\app_userdata\Pone` 快照→还原）：
  `gtbox-cli godotnative --run --game work\pone\pone.exe --injector …\experimental\godot_bridge\out\gtbox_inject64.exe --dll …\out\gtbox_godot_bridge.dll --observe-ms 8000 --game-args "--windowed --resolution 1024x576" --state-dir work\state` → **exit 0（14.7s）**：
  - `已启动 injector pid=37508（godot_4_6_0_x64，suspended-inject）`
  - `state=running bucket=godot_4_6_0_x64 pid=7776 hooks_installed=True target_alive=True report_ready=False`
  - `injector 已退出 rc=0`；`卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True`
  - report 摘要：`target_pid=7776 module_base=0x7FFAFAB30000 ring_produced_captured=182 ring_consumed_captured=182 ring_produced_applied=0 ring_consumed_applied=0 ring_dropped_full=0 map_reload_attempts=0 map_reload_success=0 alive_after_observe=true unload_worker_clean=true module_unloaded=true alive_after_unload=true`
  - 状态目录：`capture.jsonl`、`injection.json`、`injector.err.log`、`injector.out.log`、`receipt.jsonl`、`stop.control`；evidence 保留输出/`injection.json`/`receipt.jsonl`。
  - 残留：`pone.exe`/`gtbox_inject64.exe` 进程均空；真实 Godot 用户数据还原 `userRestoredSame=True`；原样本未动（2 文件/131,175,872B、exe SHA 不变）。
- fail-closed：
  - 未知桶（`A Small Village.exe` Unity 非 Godot 桶）`--run` → **exit 3**：`桶校验失败：未知版本桶（fail-closed）；不会注入/加载 DLL。`（无 state_dir、未启动 injector）；
  - 已知桶但 `--injector` 指向不存在文件 → **exit 2**：`缺少实验 injector/DLL（需要显式 --injector 与 --dll；本命令不嵌入/不自动下载二进制）。`；
  - 缺 `--injector/--dll` 参数 → **exit 1**：`--run 需要显式 --injector … 与 --dll …`。

## 边界
- 实验二进制仍不嵌入产品/不自动下载；`--run` 必须显式给出 `--injector`/`--dll` 路径；不是默认路径，不替换 `godotscript`；不改变产品默认行为。
- 本轮仅真机验证 **pone（4.6.0）** 一次；Mobhent/GoingFlat/Justan（early-inject）未用 C# 控制面逐个真机；映射/实际替换（`--map-file`/applied>0）未测（applied=0）；超时/强杀（controller 被杀、injector 被杀）未在 C# 路径复测（仍以 M8/M13 实验证据为准）；无 C# `project→map`/两阶段编排；无字体 hook/UI；T5-B 六项产品化门槛仍适用（安全性未变）。
- 证据：`docs/evidence/round290-t5c-godotnative-run-2026-12-30.md`。
