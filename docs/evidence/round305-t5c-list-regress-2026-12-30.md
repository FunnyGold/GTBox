# Round166 证据：H 1.88.96 `godotnative --list` 只读回归（无产品改动；未启动游戏/未碰 APPDATA）

日期：2026-12-30 19:0x；审计 `r305-t5c-list-regress/list.out.txt`；Round165 推送后首轮（下一节点 Round175）。
- `H:\Game\Other\GTBox\gtbox-cli.exe godotnative --list` → **exit0**，19 行，列出四精确桶（首两行 `Godot 原生桥已知精确版本桶（只读）：`、`godot_4_6_0_x64 sample=pone.exe (Godot 4.6.0) file=104437248 image=0x64f9000 early=no`）；只读不启动/不注入/不写盘。
- 状态：G HEAD `979d8a82` clean；H `1.88.96+4a970c4f2dc79a775b4c367ae0ba79194e73b81c`；远端 main `ff9b5766…`（Round165 推送）；E dist 1.88.92–1.88.96；未 push（本轮 docs 提交后领先 2，下一节点 Round175）；无残留/无 in_progress。

## Round167 补充：`godotnative --check --game pone.exe` 只读回归（H 1.88.96，未启动/未碰 APPDATA）
- 命令：`gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe"` → **exit0**：`结果：已知精确桶 godot_4_6_0_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r305-t5c-list-regress/check-pone.out.txt`）。未启动游戏/未注入/未改文件。

## Round168 补充：`--check --game JustanNPC_0.2.exe` 只读回归（H 1.88.96，未启动/未碰 APPDATA）
- 命令：`gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe"` → **exit0**：`结果：已知精确桶 godot_4_7_0_justan_x64 校验通过（early-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r305-t5c-list-regress/check-justan.out.txt`）。

## Round169 补充：`--check --game Mobhent.exe` 只读回归（H 1.88.96，未启动/未碰 APPDATA）
- `gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe"` → **exit0**：`已知精确桶 godot_4_7_2_mobhent_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r305-t5c-list-regress/check-mobhent.out.txt`）。

## Round170 补充：`--check --game GoingFlat.exe` 只读回归（H 1.88.96，未启动/未碰 APPDATA）
- `gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe"` → **exit0**：`已知精确桶 godot_4_4_1_goingflat_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r305-t5c-list-regress/check-goingflat.out.txt`）。四桶（pone/Justan/Mobhent/GoingFlat）`--check` 只读回归全部通过。

## Round171 补充：实验桥 Python 自检只读回归
- `python -m unittest test_controller test_project_to_map test_run_project`（experimental/godot_bridge）→ exit0、Ran 25 tests OK（`r305-t5c-list-regress/unittest.out.txt`）；只读/临时目录，不启动游戏、不碰 APPDATA。源码/二进制未改。

## Round172 补充：`--check` 未知桶 fail-closed 只读回归（H 1.88.96，未启动/未碰 APPDATA）
- `gtbox-cli godotnative --check --game "E:\Other\Game\合集\NTRMAN合集\A Small Village_v0.7\A Small Village.exe"` → **exit3**：`结果：未知版本桶（SHA-256 不在已知桶中）→ fail-closed，后续不会注入/加载 DLL（未修改任何文件）`（`r305-t5c-list-regress/check-unknown.out.txt`）。只读未启动/未注入/未改文件。

## Round173 补充：`--run` 未知桶 fail-closed 只读回归（H 1.88.96，未启动注入/未碰 APPDATA）
- `gtbox-cli godotnative --run --game "E:\Other\Game\合集\NTRMAN合集\A Small Village_v0.7\A Small Village.exe" --injector … --dll … --observe-ms 1000` → **exit3**：`桶校验失败：未知版本桶（fail-closed）；不会注入/加载 DLL。`、`state_dir=`、`结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`（`r305-t5c-list-regress/run-unknown.out.txt`）；无 state_dir/未启动。

## Round176 补充：H 1.88.96 CLI bridge 门禁回归
- `gtbox-cli inject-g1 --exe native/g1/bin/x64/gtbox_g1_target.exe --bridge --bridge-args h-r176 --wait-exit --json` → exit0、success=true、processId=40748、commandPayload=`echo:h-r176`、targetExitCode=0、elapsedMs=312（`r305-t5c-list-regress/cli-bridge-h176.out.txt`）；仅测试目标/不启动游戏/未碰 APPDATA。
