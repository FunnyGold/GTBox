# Round159 证据（注入主线，T5-C）：`godotnative --run-project` 失败路径真机校验——map_failed / map_empty（1.88.96，无产品改动；未启动游戏/未碰 APPDATA）

日期：2026-12-30 18:5x；轮次：Round 159（非推送节点，下一节点 Round165）；审计 `r302-t5c-run-project-failpaths`；产品/H 保持 1.88.96（`4a970c4f…`）。

- 方法：H CLI 1.88.96 `--run-project --baseline-capture <m9 raw-early-inject-check capture>`（复用分支，不启动 baseline）+ 无效/空项目 + `--game <H GTBox.exe 作为占位路径>`、`--out-dir` 新空；**未真正启动任何游戏进程**（两 case 在 map 阶段即失败，live 未进入）。
- 用例 A 无效项目（`{"Segments": 3}`）：`bad_exit=2`；输出 `project→map 失败：not a GTBox TranslationProject: expected object with Segments array`、`结果：两阶段编排失败（status=map_failed；未伪造 clean…）`；summary：`status=map_failed, ok=false, exit_code=2, error=…, baseline_mode=reused, map=null, baseline=null, live=null`；`out-bad` 仅 `run-summary.json`（无 live 目录/无 live.map）。
- 用例 B 空译文项目（Segments 中 0 条有效译文）：`empty_exit=2`；输出 `project→map：entries=0 eligible=0 omitted=0 selection_mode=observed_capture_ranked`、`结果：map 0 条（fail-closed），不启动 live`；summary：`status=map_empty, ok=false, exit_code=2, error=project→map 产出 0 条（fail-closed）, baseline_mode=reused, map={entries:0, eligible_unique_keys:0, omitted_due_to_bridge_cap:0, selection_mode:observed_capture_ranked}, baseline=null, live=null`；`out-empty` 含 `live.map` 0B、`live.map.stats.json`、`run-summary.json`（无 live 目录）。
- 进程：`GTBox`/`JustanNPC_0.2`/`gtbox_inject64` 均无残留；未触碰 `%APPDATA%\Godot`。
- 状态：Debug1797/H1796 沿用；E dist 1.88.92–1.88.96；远端 main `137b27b6…`；未 push（本轮 docs 提交后领先 5，下一节点 Round165）。
- 仍未执行：baseline 失败路径（需真机）、live 失败路径、`--map-file` 坏 map/热更新/强杀/超时（见 Round157 计划）。

## Round160 补充：参数/输入校验（H 1.88.96，未启动游戏/未碰 APPDATA）
- 缺 `--injector/--dll`：`godotnative --run-project --project <empty.project.json> --game <H GTBox.exe 占位> --out-dir <out-noinj>` → **exit1**：`--run-project 需要显式 --injector <gtbox_inject64.exe> 与 --dll <gtbox_godot_bridge.dll>（实验二进制不嵌入产品/不自动下载）。`（noinj.out.txt；未建输出目录/未启动）。
- `--baseline-capture` 缺失：→ **exit2**：`godotnative run-project 错误：找不到 baseline capture：…`（nocap.out.txt；未启动 injector/游戏）。
- 进程无残留；未触碰 APPDATA。

## Round161 补充：`--run` 参数/路径校验（H 1.88.96；未启动/未碰 APPDATA）
- 缺 `--injector/--dll`：`godotnative --run --game <H GTBox.exe 占位> --observe-ms 1000` → **exit1**：`--run 需要显式 --injector <gtbox_inject64.exe> 与 --dll <gtbox_godot_bridge.dll>（实验二进制不嵌入产品/不自动下载）。`（run-noinj.out.txt；未启动）。
- 游戏路径不存在：`--run --game absent-game.exe --injector … --dll …` → **exit2**：`找不到文件：…absent-game.exe`（run-absent.out.txt；未启动）。进程无残留。

## Round162 补充：`--run-project` baseline 失败路径（未知桶 fail-closed；未启动注入/游戏；未碰 APPDATA）
- 命令：`godotnative --run-project --project <Justan项目> --game "E:\Other\Game\合集\NTRMAN合集\A Small Village_v0.7\A Small Village.exe" --injector … --dll … --out-dir out-unknown --baseline-ms 8000 --observe-ms 1000` → **exit3**：`阶段1/2 baseline 观察（无 map）…`、`桶校验失败：未知版本桶（fail-closed）；不会注入/加载 DLL。`、`结果：baseline 阶段失败（不作 live，不伪造 clean）…`、`结果：两阶段编排失败（status=baseline_failed；未伪造 clean…）`（unknown-baseline.out.txt）。
- `run-summary.json`：`status=baseline_failed, ok=false, exit_code=3, error=未知版本桶（fail-closed）, baseline_mode=launched, baseline={ok:false, exit_code:3, state:failed, bucket:unknown, pid:null, hooks_installed:false, state_dir:""}, map:null, live:null`；`out-unknown` 仅 `run-summary.json`（无 baseline/live 目录、无 map）。
- 进程无残留；未触碰 APPDATA。仍未执行：真机 baseline 运行中失败（非桶校验类）、live 失败、坏 map/热更新/强杀/超时。
