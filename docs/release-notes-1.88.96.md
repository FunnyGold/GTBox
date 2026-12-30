# GTBox 1.88.96 发布说明（Round150，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T5-C）**：Godot 原生桥 **C# 两阶段编排**进入产品 CLI——新增 `godotnative --run-project`：baseline 无 map 观察（或 `--baseline-capture` 复用已有真实捕获，不启动）→ `GodotNativeMap` 生成 `live.map`/stats（0 条则 fail-closed 不进入 live）→ live 以 `--map-file` 启动观察 → 安全卸载 → 写 `run-summary.json`（project/map/baseline/live/错误）。输出目录必须为空/不存在；需显式 `--injector/--dll`（实验二进制仍不嵌入/不自动下载）；失败不伪造 clean。
产品提交：`4a970c4f2dc79a775b4c367ae0ba79194e73b81c`（1.88.96）；H 安装 `1.88.96+4a970c4f2dc79a775b4c367ae0ba79194e73b81c`。
上次 GitHub 推送：Round145（`ac791ef5`）；下次推送节点：Round155。

## 变更（1.88.96）
- 新增 `src/GTBox.Core/Engines/GodotNativeRunProject.cs`：
  - `GodotNativeRunProjectOptions`（ProjectPath/GameExe/InjectorPath/DllPath/OutputDir/BaselineCapture?/GameArgs/BaselineMs=8000/ObserveMs=20000/ReadyTimeoutMs=20000/StopTimeoutMs=20000）与 `GodotNativeRunProjectResult`。
  - `Run(options, log)`：校验项目与输出目录（必须不存在/为空）；有 `BaselineCapture` 则复用（不启动 baseline），否则 `GodotNativeSession.Run` 无 map 跑 baseline（stateDir=`<out>/baseline`，ObserveMs=BaselineMs，安全卸载；失败则 `baseline_failed` 不进入 live）；调用 `GodotNativeMap.Write(project, <out>/live.map, capture, <out>/live.map.stats.json)`（`map_entries=0` → `map_empty` fail-closed exit2，不启动 live）；`GodotNativeSession.Run` live（`MapFile=<out>/live.map`，stateDir=`<out>/live`，ObserveMs=ObserveMs）；写 `run-summary.json`（schema1/tool/status/ok/exit_code/error/project/game/output_dir/baseline_mode/capture/map{entries,eligible_unique_keys,omitted_due_to_bridge_cap,selection_mode}/baseline{ok,exit_code,state,bucket,pid,hooks_installed,state_dir}/live{ok,exit_code,state,bucket,pid,hooks_installed,state_dir,captured,applied,dropped_full,map_reload_attempts,map_reload_success,alive_after_observe,unload_worker_clean,module_unloaded,alive_after_unload,maps_configured}）。
  - 退出码：0 两阶段 ok；1 用法/缺参；2 项目/目录/map 错误；3 未知桶；阶段失败沿用 session 退出码；不伪造 clean。
- `GodotNativeCommand.cs`：新增 `--run-project` 分支（`--project --game --out-dir --injector --dll [--baseline-capture] [--baseline-ms] [--observe-ms] [--ready-timeout-ms] [--stop-timeout-ms] [--game-args]`）；帮助新增说明。
- 版本六文件 1.88.96；Debug **1797/1797**、H **1796/1796**（本轮未新增断言，两阶段编排以真机验证）。

## 真机验证（`r295-t5c-godotnative-run-project`；H 1.88.96 CLI；Justan 隔离副本；真实 `%APPDATA%\Godot` 快照/还原）
- 命令：`gtbox-cli godotnative --run-project --project <Justan项目> --game work\justan\JustanNPC_0.2.exe --injector …\out\gtbox_inject64.exe --dll …\out\gtbox_godot_bridge.dll --out-dir work\project-launch --baseline-ms 8000 --observe-ms 25000 --ready-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"` → **exit 0（43.7s）**：
  - baseline（无 map）：injector pid 47920（early-inject），state pid 29248 hooks_installed=True，injector rc=0，三卸载 true；baseline capture **100 事件/36 唯一、applied 0**。
  - C# `project→map`：`entries=14 eligible=636 omitted=0 selection_mode=observed_capture_ranked`；`live.map` **1,441B SHA `781b1e88b46882471abc920e570c8fd3c945d4d075bd14b2daa8785ade8d4690`**（与 Round147/148 一致）。
  - live（`--map-file live.map`）：injector pid 39756（early-inject），state pid 47548 hooks_installed=True，injector rc=0，三卸载 true；report `captured 100/100`、`applied 14/14`、`dropped_full=0`、`reload 0`、`maps_configured=14`、`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`、`module_base=0x7FFAFAB30000`；live capture 100 事件/36 唯一、**applied 14 事件/14 唯一**。
  - `run-summary.json`：`status=ok, ok=true, exit_code=0, baseline_mode=launched`；baseline/live `stopped_clean`、map entries 14、live captured 100/applied 14/maps_configured 14；已复制到 `evidence\runproject-launch-summary.json`。
  - 残留 `JustanNPC_0.2.exe`/`gtbox_inject64.exe` 空；`%APPDATA%\Godot` 121 文件快照哈希树一致 `userRestoredSame=true`；原样本 2 文件/198,620,868B、exe SHA `5ad34bcf…` 不变；`work` 已删除。
- fail-closed：缺 `--out-dir` → exit1；预置非空输出目录 → exit2（未启动）；缺项目文件 → exit2（未启动）。

## 边界
- 两阶段编排目前仅 Justan（early）真机一次；Mobhent/GoingFlat/pone 未用 `--run-project` 复测；`--baseline-capture` 复用分支仅实现（未单独真机）；`map_empty` 路径未真机触发（代码 fail-closed）；测试译文为既有项目 `【中】汉化测试文本：` 前缀；未测热更新/坏 map/强杀超时；无 UI/字体 hook/作弊按钮验收；实验二进制不嵌入/不自动下载（显式路径）；T5-B 六项门槛仍适用。
