# Round150 证据（注入主线，T5-C）：Godot 原生桥 C# 两阶段编排 `godotnative --run-project` 真机一次通过（1.88.96）

日期：2026-12-30 17:3x–17:5x（Asia/Shanghai）
轮次：Round 150（承接 Round149；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r295-t5c-godotnative-run-project`
产品：**1.88.96**（`4a970c4f2dc79a775b4c367ae0ba79194e73b81c`）；H 安装 `1.88.96+4a970c4f2dc79a775b4c367ae0ba79194e73b81c`
性质：**注入主线（T5-C）**：C# 两阶段编排（baseline 无 map 观察 → `GodotNativeMap` 生成 map → live `--map-file` 应用 → summary）进入 CLI，并在 Justan 隔离副本真机成功。非作弊 UI 验收。

## 1. 实现（`4a970c4f`，1.88.96）
- 新增 `src/GTBox.Core/Engines/GodotNativeRunProject.cs`：`GodotNativeRunProjectOptions`/`GodotNativeRunProjectResult`；`Run(options, log)`：
  1. 校验项目存在、输出目录不存在或为空（否则 exit2）；创建输出目录；
  2. 若 `--baseline-capture` 提供：复用（不启动 baseline，`baseline_mode=reused`）；否则 `GodotNativeSession.Run` 无 map 跑 baseline（`stateDir=<out>/baseline`、`ObserveMs=BaselineMs`、安全卸载；失败 → `status=baseline_failed`，不进入 live）；
  3. `GodotNativeMap.Write(project, <out>/live.map, capture, <out>/live.map.stats.json)`；`map_entries==0` → `status=map_empty` exit2 fail-closed（不进入 live）；
  4. `GodotNativeSession.Run` live（`MapFile=<out>/live.map`、`stateDir=<out>/live`、`ObserveMs=ObserveMs`、安全卸载与 report 校验）；
  5. 写 `run-summary.json`（schema1/tool/status/ok/exit_code/error/project/game/output_dir/baseline_mode/capture/map{entries,eligible_unique_keys,omitted_due_to_bridge_cap,selection_mode}/baseline{ok,exit_code,state,bucket,pid,hooks_installed,state_dir}/live{ok,exit_code,state,bucket,pid,hooks_installed,state_dir,captured,applied,dropped_full,map_reload_attempts,map_reload_success,alive_after_observe,unload_worker_clean,module_unloaded,alive_after_unload,maps_configured}）；失败不伪造 clean。
- `GodotNativeCommand.cs`：新增 `--run-project` 与用法/帮助（参数：`--project --game --out-dir --injector --dll [--baseline-capture] [--baseline-ms 8000] [--observe-ms 20000] [--ready-timeout-ms 20000] [--stop-timeout-ms 20000] [--game-args …]`）；缺 `--injector/--dll` exit1、缺 `--project/--out-dir` exit1；错误 exit2/3。
- 版本六文件 1.88.96；Debug **1797/1797**（`selftest-debug\logs\selftest-20261230-173329.log`，未新增断言）、H **1796/1796**（`verify\h-selftest\logs\selftest-20261230-174339.log`）。

## 2. 真机（JustanNPC0.2 / Godot 4.7.0 / early-inject；`r295-t5c-godotnative-run-project`）
- 原样本 `E:\Other\Game\F95Zon\未玩\JustanNPC0.2`（exe 109,387,776B SHA `5ad34bcf…0d723` + pck 89,233,092B；2 文件/198,620,868B）复制到 `work\justan\`；快照 `%APPDATA%\Godot`（121 文件/11,631,859B）。
- 命令：`gtbox-cli godotnative --run-project --project <new-godot-triage\data\justannpc\projects\8a534f8488b733aa674e56742ec73167.project.json> --game work\justan\JustanNPC_0.2.exe --injector <G:\AI\DeepSeek\GTBox\experimental\godot_bridge\out\gtbox_inject64.exe> --dll <…\out\gtbox_godot_bridge.dll> --out-dir work\project-launch --baseline-ms 8000 --observe-ms 25000 --ready-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"` → **exit 0（43.7s）**（`evidence\runproject-launch.out.txt`）：
  - 阶段1/2 baseline（无 map）：injector pid 47920（`godot_4_7_0_justan_x64`，early-inject）；state pid 29248 hooks_installed=True；injector rc0；三卸载校验 true；baseline capture **100 事件/36 唯一（含空串）、applied 0**。
  - `project→map`：`entries=14 eligible=636 omitted=0 selection_mode=observed_capture_ranked`；`live.map` **1,441B SHA `781b1e88b46882471abc920e570c8fd3c945d4d075bd14b2daa8785ade8d4690`**（与 Round147 差分/Round148 真机 map 一致；译文为 `【中】汉化测试文本：` 前缀测试项目）。
  - 阶段2/2 live（`--map-file <out>\live.map`）：injector pid 39756（early-inject）；state pid 47548 hooks_installed=True；injector rc0；三卸载校验 true；report `module_base=0x7FFAFAB30000`、`captured 100/100`、`applied 14/14`、`dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`maps_configured=14`、`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`、`alive_after_unload_before_cleanup=true`；live capture **100 事件/36 唯一、applied 14 事件/14 唯一**。
  - `run-summary.json`（`evidence\runproject-launch-summary.json`）：`status=ok, ok=true, exit_code=0, baseline_mode=launched`；baseline{ok true, stopped_clean, bucket godot_4_7_0_justan_x64, pid 29248, hooks_installed true}；map{entries 14, eligible_unique_keys 636, omitted_due_to_bridge_cap 0, selection_mode observed_capture_ranked}；live{ok true, stopped_clean, pid 47548, captured 100, applied 14, dropped_full 0, reload 0, alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload true, maps_configured 14}。
  - 残留：`JustanNPC_0.2.exe`/`gtbox_inject64.exe` 均空；`%APPDATA%\Godot` 快照哈希树一致 `userRestoredSame=true`；原样本 2 文件/198,620,868B、exe SHA 不变；`work` 已删除。证据另存 `evidence\runproject-launch-baseline\{injection.json,capture.jsonl,receipt.jsonl}`、`evidence\runproject-launch-live\{injection.json,capture.jsonl,receipt.jsonl}`、`evidence\runproject-launch-live.map`、`evidence\runproject-launch-live.map.stats.json`。

## 3. fail-closed / IO
- `--run-project` 缺 `--out-dir` → exit1（用法）；预置非空输出目录 → exit2（`输出目录必须为空或不存在`，未启动）；缺项目文件 → exit2（`找不到 TranslationProject`，未启动）。
- 代码路径：`--baseline` 缺 capture → exit2；`map_entries=0` → `map_empty` exit2 不进入 live；baseline 失败不进入 map/live；live 失败不伪造 clean。

## 4. 边界
- 本轮仅 Justan（early）真机一次（baseline 8s + live 25s，总 43.7s）；Mobhent/GoingFlat/pone 未用 `--run-project` 复测；`--baseline-capture` 复用分支仅实现未单独真机（Round147/148 已验证 map 生成与 `--run --map-file`）；`map_empty`/baseline 失败/live 失败路径未真机触发；未测 `--map-file` 运行中热更新（reload 0）、坏 map、强杀/超时；无 UI/字体 hook/作弊按钮验收；测试译文为既有测试项目 `【中】汉化测试文本：` 前缀非正式人工译文；实验二进制不嵌入/不自动下载（显式路径）；`godotscript` 默认路径不动；T5-B 六项门槛仍适用（启动等待/超时稳定性、安全复核、构建可复现/哈希/许可声明、资源嵌入/完整性等）。

## 5. 门禁与状态
- Debug **1797/1797**（`selftest-debug\logs\selftest-20261230-173329.log`）；H **1796/1796**（`verify\h-selftest\logs\selftest-20261230-174339.log`）。
- CLI bridge：PID 37508、`echo:h-r150`、exit0、311ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.96+4a970c4f2dc79a775b4c367ae0ba79194e73b81c`；E dist **1.88.92–1.88.96**（移除 1.88.91）；G/E 同步 clean；未 push（远端 main `ac791ef5…`，提交后本地/E 领先 **9**；下一节点 **Round155**）；无残留/无 in_progress。
- 文档：本证据、`release-notes-1.88.96.md`、`计划-T5-Godot原生桥-2026-12-30.md` §14；README/交接/目标 §5.71/路线图/P0/主计划 §65。

## 6. 下一步（Round151）
- 用 `--run-project` 在 Mobhent/GoingFlat 副本复测（suspended 桶）与 `--baseline-capture` 复用分支；补 `--map-file` 运行中热更新/坏 map/强杀/超时用例；六项门槛（构建可复现/哈希/许可声明、资源嵌入/完整性、启动等待/超时稳定性、安全复核）；下一推送节点 Round155。
