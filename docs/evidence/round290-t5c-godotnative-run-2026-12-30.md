# Round146 证据（注入主线，T5-C 起步）：Godot 原生桥 C# 会话控制面最小原型 `godotnative --run` 真机通过（1.88.94）

日期：2026-12-30 16:0x–16:3x（Asia/Shanghai）
轮次：Round 146（承接 Round145 推送节点；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r290-t5c-godotnative-run`
产品：**1.88.94**（`1264f9acc41789a0c60a28ef68840b668fdc53be`）；H 安装 `1.88.94+1264f9acc41789a0c60a28ef68840b668fdc53be`
性质：**注入主线（T5-C 起步）**：C# 会话控制面最小原型——显式 opt-in 调用自研实验 injector/DLL 的 start/health/stop/report 闭环；不嵌入/不下载二进制、未知桶 fail-closed、不杀目标、不伪造 clean。

## 1. 实现（`1264f9ac`，1.88.94）
- 新增 `src/GTBox.Core/Engines/GodotNativeSession.cs`：
  - `GodotNativeRunOptions`（GameExe/InjectorPath/DllPath/MapFile?/StateDir?/GameArgs/ObserveMs=8000/ReadyTimeoutMs=20000/StopTimeoutMs=20000）；`GodotNativeRunResult`。
  - `Run(options, log, onReady)`：① `GodotNativeBuckets.Check(gameExe)`——`!Matches` 返回 3（未知桶）/2（已知不匹配/错误），**不建 state_dir、不启动**；② injector/DLL/map 文件检查；③ state_dir 必须不存在或为空（不重用旧会话）；内部 `receipt.jsonl/capture.jsonl/injection.json/stop.control/injector.out.log/injector.err.log`；④ 启动 injector（UseShellExecute=false/CreateNoWindow/UTF-8 重定向 stdout/stderr 写日志/stdin 关闭/WorkingDirectory=游戏目录），参数与 controller.py 对齐：`--exe --dll --receipt --capture --report --observe-ms N --suspended-inject|--early-inject --graceful-unload --control-file <path> [--map-file M] [--args <game-args>]`；⑤ 每 50ms 读 receipt 等 `hooks_installed` 且 bucket 匹配；`hooks_skipped`/早退/超时 → 写 stop、等≤5s、返回失败（不杀目标）；⑥ 打印 `state=… bucket=… pid=… hooks_installed=… target_alive=… report_ready=…`；观察 `ObserveMs` 后写 `stop\n` 到 stop.control 等 `StopTimeoutMs`（超时→失败并明示 injector 仍运行、未杀目标/未伪造 clean）；⑦ 读 injection.json，要求 exit0 且 `module_unloaded/alive_after_unload/unload_worker_clean` 全 true → `stopped_clean`；`ReportField/ReportSummaryKeys`。
- `GodotNativeCommand.cs`：新增 `--run` 与用法；`--game-args` 值可 `--` 开头特殊解析；report 摘要输出；退出码 0/1/2/3；帮助强调实验 opt-in/不嵌入/不下载/仅隔离副本。
- 版本六文件 1.88.94；Debug **1792/1792**、H **1791/1791**（未新增断言）。
- 过程踩坑：初次提交前构建命令因 `r290` 目录不存在导致重定向失败、据此误判构建成功（实际编译 error：`exitCode` string≠int）——已创建目录重跑、修正为 `exitCode != "0"`、`git commit --amend` 后发布；**注意：必须先建审计目录再重定向构建日志**。amend 后提交 `1264f9ac…`。

## 2. 真机成功路径（H 1.88.94 CLI；`r290-t5c-godotnative-run`；pone.exe+pone.pck 隔离副本；真实用户数据快照→还原）
- 命令：`gtbox-cli godotnative --run --game work\pone\pone.exe --injector …\experimental\godot_bridge\out\gtbox_inject64.exe --dll …\out\gtbox_godot_bridge.dll --observe-ms 8000 --game-args "--windowed --resolution 1024x576" --state-dir work\state`
- 结果：**exit 0（14.7s）**（`evidence\godotnative-run-pone.out.txt`）：
  - `已启动 injector pid=37508（godot_4_6_0_x64，suspended-inject）；state_dir=…\work\state`
  - `state=running bucket=godot_4_6_0_x64 pid=7776 hooks_installed=True target_alive=True report_ready=False`
  - `injector 已退出 rc=0`
  - `卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True`
  - report 摘要：`target_pid=7776`、`module_base=0x7FFAFAB30000`、`ring_produced_captured=182`、`ring_consumed_captured=182`、`ring_produced_applied=0`、`ring_consumed_applied=0`、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`alive_after_observe=true`、`unload_worker_clean=true`、`module_unloaded=true`、`alive_after_unload=true`
  - `结果：会话完成并安全卸载（bucket=godot_4_6_0_x64，pid=7776，module_unloaded/alive_after_unload/unload_worker_clean 均为 true）`
  - 状态文件：`capture.jsonl`、`injection.json`、`injector.err.log`、`injector.out.log`、`receipt.jsonl`、`stop.control`；evidence 保留输出、injection.json、receipt.jsonl。
  - 残留：`pone.exe`/`gtbox_inject64.exe` 进程列表均空；真实 `Godot\app_userdata\Pone` 快照还原 `userRestoredSame=True`；原样本未动（2 文件/131,175,872B、exe SHA `5dc964cb…`）；副本/state/快照已删。

## 3. fail-closed 用例（H 1.88.94 CLI）
- 未知桶 `A Small Village.exe`：`godotnative --run --game … --injector … --dll … --observe-ms 1000` → **exit 3**：`桶校验失败：未知版本桶（fail-closed）；不会注入/加载 DLL。`、`state_dir=`（未建目录/未启动 injector）。
- 已知桶 `pone.exe` 但 injector 路径不存在 → **exit 2**：`缺少实验 injector/DLL（需要显式 --injector 与 --dll；本命令不嵌入/不自动下载二进制）。`
- 缺 `--injector/--dll` → **exit 1**：`--run 需要显式 --injector <gtbox_inject64.exe> 与 --dll <gtbox_godot_bridge.dll>（实验二进制不嵌入产品/不自动下载）。`

## 4. 边界
- 实验二进制仍不嵌入产品/不自动下载；`--run` 必须显式提供路径；不是默认路径，不替换 `godotscript`；不改产品默认行为；不改 exe/pck/存档。
- 仅真机验证 **pone（4.6.0）** 一次；Mobhent/GoingFlat/Justan（early-inject）未用 C# 控制面逐个真机；映射/实际替换（`--map-file`、applied>0）未测（本轮 applied=0）；超时/强杀（controller 被杀/injector 被杀）未在 C# 路径复测（仍以实验 M8/M13 证据为准）；无 C# `project→map`/两阶段编排；无字体 hook/UI；T5-B 六项产品化门槛仍适用。
- 本轮未改 experimental Python 工具/二进制；未启动其它游戏；无残留。

## 5. 门禁与状态
- Debug **1792/1792**（`selftest-debug\logs\selftest-20261230-161658.log`）；H **1791/1791**（`verify\h-selftest\logs\selftest-20261230-162633.log`）。
- H CLI bridge：PID 45592、`echo:h-r146`、exit 0、3020ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.94+1264f9acc41789a0c60a28ef68840b668fdc53be`；E dist **1.88.90–1.88.94**（保留最近 5 版，移除 1.88.89）；G/E 提交同步后 clean；**未 push**（远端 main `ac791ef52fc494de86928e1472cc9d6482a33fcf`；提交后本地/E 领先 **3** 提交；下一节点 **Round155**）；无残留/无 in_progress。
- 文档：本证据、`release-notes-1.88.94.md`、`计划-T5-Godot原生桥-2026-12-30.md` §10；README/交接/目标 §5.67/路线图/P0/主计划 §61。

## 6. 下一步（Round147）
- T5-C 余项：C# `project→map`（与 project_to_map.py 对照语义/统计/容量/长度/规范化）；用 C# 控制面在 Mobhent/GoingFlat/Justan（early）副本逐个冒烟；`--map-file` 真机验证 applied>0 + 热更新；强杀/超时用例；六项门槛（构建可复现/哈希/许可声明、资源嵌入/完整性、回滚/用户提示）逐项补。下一推送节点 Round155。
