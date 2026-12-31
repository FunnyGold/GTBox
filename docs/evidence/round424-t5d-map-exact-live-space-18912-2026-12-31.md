# Round324 证据：`# gtbox-map-exact=1` + 真实尾空格 raw 键 `WorldDestroyer5000 Lvl: ` 真机命中回填（Justan 4.7.0，H1.89.12）

日期：2026-12-31；轮次：Round324；产品/H **1.89.12**（源码 `beb9e482…`，本轮无代码/版本改动）；T5-D 2.1 真机验证（**注入桥真实运行；非作弊 UI 验收/未改游戏状态**）；审计 `r425-t5d-map-exact-live-space-18912`。

## 1. 目的
Round323 修复了 raw 首尾空格键被 map trim/重复的问题，但未找到实际显示尾空格原文的 UI 命中证据。本轮用历史真实捕获中唯一带尾空格的文本 **`WorldDestroyer5000 Lvl: `**（r412 run5 `Label::set_text` 捕获 2 次，seq125/241，length24）做受控项目副本 + `--run-project --preserve-raw-keys` 真机验证；OFF 对照。

## 2. 离线（H1.89.12 CLI `godotnative --map`，不启动游戏）
- 输入（`r425/inputs`，只读副本）：受控项目副本 `justan-fixture-exact-space.project.json` = 原 Justan 975 段 + 1 条新段（`Original='WorldDestroyer5000 Lvl: '`（尾空格）、`Translated='【中】世界毁灭者5000 等级：'`，976 段；原项目不改）；r412 run5 真实 capture（SHA `8391d671…7baa`）。
- 同 capture 下：**OFF map 17 条**（无 marker、无目标键；normalization_not_wire_exact=189）；**ON map 18 条**、首行 **`# gtbox-map-exact=1`**、`exact_whitespace_marker=true`、eligible 669、`raw_preserved_eligible_keys=33`、**`raw_preserved_selected_keys=1`**；map 第5行（index4）为 `WorldDestroyer5000 Lvl: =>【中】世界毁灭者5000 等级：`（from 尾空格在 `=>` 前保留）。
- 原项目/capture 只读；项目副本仅审计目录。

## 3. 真机 A/B（Justan 4.7.0 隔离副本；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；H1.89.12 CLI + 实验 injector/DLL；`--run-project --baseline-capture r412 ... --observe-ms 52000`；live 阶段审计 OCR 点击 Start + 28 步 Enter/Space）
| 项 | ON（`--preserve-raw-keys`） | OFF（默认） |
|---|---|---|
| run-summary | `status=ok`、`baseline_mode=reused`、`live_clean=True`；live.map **18 条**/eligible 669/omitted0 | `status=ok`、`baseline_mode=reused`、`live_clean=True`；live.map **17 条**/eligible 636/omitted0 |
| 目标进程 | PID **36468**、module_base `0x7FFBA46B0000`、bucket `godot_4_7_0_justan_x64`、early-inject | PID **40048**、module_base `0x7FFBA46B0000`、同 bucket、early-inject |
| 目标键 map 行 | `WorldDestroyer5000 Lvl: =>【中】世界毁灭者5000 等级：`（index3） | 无目标键 |
| capture | 630/630（Label set 354；RT set153/append69/add54） | 630/630（同钩子计数） |
| applied | **37/37（Label set 37）**；目标命中 **2 次**：seq126、seq249，`hook=Label::set_text`、`map_index=3`、`applied=true`、`length=38`、`text='【中】世界毁灭者5000 等级：'` | **35/35（Label set 35）**；目标命中 **0** |
| report | dropped_full0、map_reload0、maps_configured18、alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload 均 true | dropped0、map_reload0、maps_configured17、三卸载 true |
- 结论：真实捕获的尾空格 raw 原文 `WorldDestroyer5000 Lvl: ` 在 ON（marker+新 injector/C#预检）下被精确匹配并回填中文 **2 次**；OFF 默认不命中（仅既有 35 Label）。这补齐 Round323 的“实际尾空格原文 UI 命中”边界。
- 产物：`out-on/off/{run-summary.json,live.map,live.map.stats.json,live/{capture.jsonl,injection.json,...}}`、`run-on/off/{ui-result.json,*.png}`、`fixture-on/off.map+stats`、`on/off.out.txt`、`run-on/off-script.out.txt`、`summary.json`、manifest 58 文件。
- 清理：r425 work/game 副本、run-*/appdata、localappdata、gtbox-data 已删除；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；原 Justan 项目（975段）/原 exe/r412 capture 只读未改；未 push（领先约14，Round325 节点）。

## 4. 边界
- 受控项目副本仅审计夹具（原工程不含该文本；产品使用需在工程中真正收录尾空格原文与译文）；真机使用 `--run-project --preserve-raw-keys`，baseline 复用 r412 capture（未启动 baseline）；UI 点击/推进由审计 OCR 脚本完成，非 GTBox 产品 UI；未做作弊 UI 验收。
- 仅 ASCII 尾空格；多行/CRLF 与 >127B 仍未支持；`Start`/`Start ` 独立解析等 Round323 结论保持。
