# Round321 证据：`godotnative --run-project --preserve-raw-keys` 端到端真机验证（Justan 4.7.0，ON 回填 raw `…` / OFF 对照）

日期：2026-12-31；轮次：Round321；产品/H **1.89.10**（源码 `188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`，本轮无代码/版本改动）；T5-D 2.1 Stage1 端到端验证（**注入桥真实运行；非作弊 UI 验收/未改游戏状态**）；审计 `r422-t5d-runproject-preserve-raw`。

## 1. 目的
Round320 已验证 `--map --preserve-raw-keys` 生成的 ON map 经 `--run --map-file` 可让 raw `…` 键真机回填；但仍未验证 `godotnative --run-project --preserve-raw-keys` 把该开关端到端透传到 live.map 并实际应用。本轮用同一受控夹具在隔离副本上跑通 `--run-project`（baseline 复用 r412 真实 capture）ON/OFF 对照。

## 2. 方法
- 输入（复制到 `r422/inputs`，只读）：受控项目副本 `justan-fixture-rt-ellipsis.project.json`（983段；原 Justan 项目+8条真实短`…`RT原文与测试译文；SHA `bc287691ac47b880bcc7a10600a138cdb34f5be8e909ade5e83940857f52cd9b`）；r412 run5 真实 capture（SHA `8391d6712407e637c05b0b214fc197bd37e4ebb05edbf846840aa5b913c67baa`）。
- Justan 4.7.0 隔离副本（从 `E:\Other\Game\F95Zon\未玩\JustanNPC0.2` 复制 exe/pck）；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到 `r422/run-on|off` 下目录；H1.89.10 CLI + 实验 `gtbox_inject64.exe`/`gtbox_godot_bridge.dll`（显式参数）。
- 命令（ON 加 `--preserve-raw-keys`，OFF 不加）：
  `gtbox-cli godotnative --run-project --project <fixture> --game <隔离副本exe> --injector <inj> --dll <dll> --out-dir out-on|out-off --baseline-capture inputs/r412-run5-capture.jsonl --observe-ms 52000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576" [--preserve-raw-keys]`
- baseline 复用已有 capture（不启动 baseline）；CLI 在 live 前生成 `out-*/live.map` 与 stats，再启动 live；外部 OCR 脚本在 live 阶段点击 Start 并做 28 步 Enter/Space 推进（同 Round320/r412 run5），以触发 RT `…` 文本。

## 3. 结果（两次均 `run-summary.status=ok`、`live_clean=True`、`baseline_mode=reused`、baseline=null）
| 项 | ON (`--preserve-raw-keys`) | OFF（默认） |
|---|---|---|
| live map | 25 条 / eligible 676 / omitted 0 / observed_capture_ranked | 17 条 / eligible 636 / omitted 0 / observed_capture_ranked |
| raw keys stats | `preserve_raw_keys=true`、`raw_preserved_eligible_keys=40`、**`raw_preserved_selected_keys=8`** | false / 0 / 0 |
| live.map 省略号行 | **8**（首行 `…=>【中】省略号`） | 0 |
| live.map vs r421 fixture map | **逐字节一致**（fixture-on.map） | **逐字节一致**（fixture-off.map） |
| 目标进程 | PID **38164**、`module_base=0x7FFBA46B0000`、bucket `godot_4_7_0_justan_x64`、early-inject | PID **39116**、`module_base=0x7FFBA46B0000`、同 bucket、early-inject |
| capture | 630/630（Label set 354；RT set153/append69/add54） | 630/630（同钩子计数） |
| applied | **40/40**：Label 35 + **RT set_text 5**（5 条全部命中 raw `…` 键，index/文本与 r421 一致） | **35/35**：仅 Label 35；RT 0 |
| OCR step24 | 中文 `…好吧。她说得有道理。` | 英文 `Ok` |
| report | dropped_full 0、map_reload_attempts 0、maps_configured 25、alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload 均 true | dropped_full 0、map_reload_attempts 0、maps_configured 17、三卸载 true |

ON 的 5 条 RT applied（`RichTextLabel::set_text`）：seq420 map_index2→`【中】当然。我坐下…`；seq448 index3→`【中】求你了…别逼我…`；seq601 index1→`【中】省略号`；seq611 index5→`【中】这是你的地址…`；seq631 index4→`【中】…好吧。她说得有道理。`

- 结论：`--run-project --preserve-raw-keys` 开关已端到端生效：live 前生成的 `live.map` 含 8 条 raw `…` 键（与 Round320 手工 map 逐字节一致），live 真实加载该 map，5 条 raw `…` 键在 Justan 4.7.0 RichTextLabel::set_text 实际命中回填中文；OFF 默认不命中（RT0），只有既有 Label 35 条。
- 产物：`out-on/off/{run-summary.json,live.map,live.map.stats.json,live/{capture.jsonl,injection.json,receipt.jsonl,...}}`、`run-on/off/{ui-result.json,*.png}`、`on.out.txt/off.out.txt`、`summary.json`、manifest 52 文件。
- 清理：r422 的 work/game 副本、run-*/appdata、localappdata、gtbox-data 已删除；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；原始 Justan 项目/原游戏 exe/r412 capture 只读未改；r422 manifest 52 文件；未 push（领先8，Round325 节点）。

## 4. 边界与备注
- 受控项目副本仅用于能力闭环（原 Justan 工程未收录这些 RT 文本）；真机 UI 点击/推进由审计 OCR 脚本完成，不是 GTBox 产品 UI；`--baseline-capture` 复用 r412 捕获，本次未启动 baseline 阶段（launched 模式在 r295 已验证）。
- 本轮无产品代码/版本改动（H 仍 1.89.10）；`--run-project` 缺失参数时的错误用法提示未列出 `[--preserve-raw-keys]`（主帮助已列出），可作下轮小修（不影响实际参数解析与本次验证）。
- 未做作弊 UI 验收；未启动其他游戏；未推送/未 Release/未签名。
