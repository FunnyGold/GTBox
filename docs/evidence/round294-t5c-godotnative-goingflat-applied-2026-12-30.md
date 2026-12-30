# Round149 证据（注入主线，T5-C）：第四桶 GoingFlat（Godot 4.4.1）——C# map + C# `godotnative --run --map-file` 真机 applied 7/7 与安全卸载（1.88.95，无产品改动）

日期：2026-12-30 17:3x–17:5x（Asia/Shanghai）
轮次：Round 149（承接 Round148；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r294-t5c-godotnative-goingflat-applied`
产品：保持 **1.88.95**（`8d25de03a0b5327f618ab537506038d88f44e9c7`，无代码改动；H `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`）
性质：**注入主线（T5-C）**：用产品 C# `godotnative --map` 生成的 GoingFlat M7 baseline map（7 条/510B），以 C# 会话控制面 `--run --map-file` 在隔离副本上真机验证 4.4.1 桶（suspended-inject）hooks_installed → 文本回填 applied 7/7 → stop.control 安全卸载 → report 校验。**非作弊 UI 验收**（未通过 GTBox UI 点击/作弊按钮）。

## 1. 样本与隔离
- 原样本目录 `E:\Other\Game\F95Zon\完结\Going Flat`：`GoingFlat.exe` 682,295,936B（SHA-256 `6e1b3b97655176f1e3ff6852f82ce4ed868de1a7e1715813dbe575dea190a23a`），另含 `gtbox_overlay.pck` 584,895,520B、`CHANGELOG.md`、`README.txt`、`SAVES.txt`、`licenses`、`.gtbox`（均为原目录既有内容）。
- 仅复制 `GoingFlat.exe` 到 `work\goingflat\GoingFlat.exe`（未复制/未修改 `gtbox_overlay.pck`、`.gtbox` 或任何原目录文件）；结束后原目录文件列表与 exe SHA/大小不变（`origAfter` 记录同前）。
- 真实 `C:\Users\Administrator\AppData\Roaming\Godot`（121 文件/11,631,859B，含 `app_userdata\Going Flat` 的 `alt_ui.json`、日志与 shader_cache）在运行前快照，运行后哈希树一致（`userRestoredSame=true`）；`work` 已删除。

## 2. C# map 生成（H CLI 1.88.95；离线只读）
- 命令：`gtbox-cli godotnative --map --project <gtbox-compat-20261221\new-godot-triage\data\goingflat\projects\2666dcdd787afe4d8daecfd4b8d80d93.project.json> --capture <tools\compat-godot-native\evidence\m7\goingflat-controller\capture.jsonl> --out work\goingflat-m7.map --report work\goingflat-m7.stats.json`
- 结果：exit 0；`OK map_entries=7 eligible_unique_keys=20103 omitted_due_to_bridge_cap=0 selection_mode=observed_capture_ranked`；map **510B** SHA-256 `94b0cbcf793761861940d1d3036137cb4ed73764cc22979235ad0ff275d5dc36`（与 Round147 差分、M14 实验生成物一致）；首条 `ON THE RIG` → `【中】汉化测试文本：ON THE RIG`（既有测试项目译文前缀，非人工正式译文）。`work\goingflat-m7.map` 与 `goingflat-m7.stats.json` 已复制到 `evidence\`。

## 3. C# 会话真机（H 1.88.95 CLI；放宽 ready 超时）
- 命令：`gtbox-cli godotnative --run --game work\goingflat\GoingFlat.exe --injector <G:\AI\DeepSeek\GTBox\experimental\godot_bridge\out\gtbox_inject64.exe> --dll <…\out\gtbox_godot_bridge.dll> --map-file work\goingflat-m7.map --observe-ms 25000 --ready-timeout-ms 45000 --game-args "--windowed --resolution 1280x720" --state-dir work\state`
- 结果：**exit 0（40.9s）**（`evidence\godotnative-run-goingflat.out.txt`）：
  - `已启动 injector pid=39888（godot_4_4_1_goingflat_x64，suspended-inject）；state_dir=…\work\state`
  - `state=running bucket=godot_4_4_1_goingflat_x64 pid=48408 hooks_installed=True target_alive=True report_ready=False`
  - `injector 已退出 rc=0`；`卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True`
  - report 摘要：`target_pid=48408`、`module_base=0x7FFAF9910000`、`ring_produced_captured=32`、`ring_consumed_captured=32`、`ring_produced_applied=7`、`ring_consumed_applied=7`、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`alive_after_observe=true`、`unload_worker_clean=true`、`module_unloaded=true`、`alive_after_unload=true`、`translation_maps_configured` 7 条（首条 `ON THE RIG`）。
  - 状态文件：`capture.jsonl`、`injection.json`、`injector.out.log`、`injector.err.log`、`receipt.jsonl`、`stop.control`（全部复制到 `evidence\`）。
  - receipt 的 `hooks_installed` 行：`{"event":"hooks_installed","pid":48408,"module_base":"0x7FFAF9910000","bucket":"godot_4_4_1_goingflat_x64","image_size":98934784,"label_set_rva":"0x1621f90","rich_add_rva":"0x16b6a60","rich_append_rva":"0x16c53d0","rich_set_rva":"0x16cd600"}`。
- capture 统计（脚本解析 `capture.jsonl`）：`text_captured` 32 事件/10 唯一（含空串）；`text_applied` **7 事件/7 唯一**（`Label::set_text`，`applied=true`，pid 48408，map_index 0–6）：
  - `【中】汉化测试文本：ON THE RIG`
  - `【中】汉化测试文本：Six months. One phone.`
  - `【中】汉化测试文本：Going Flat is an adult story with explic…`（文本在日志按字段截断显示）
  - `【中】汉化测试文本：No`
  - `【中】汉化测试文本：Yes, I'm 18 or older`
  - `【中】汉化测试文本：WAITING ON THE PHONE`
  - `【中】汉化测试文本：Are you 18 or older?`
  - 即年龄确认界面 7 条真实 Label 被桥回填（与 M14 离线统计 7/9 唯一一致）；这是真实游戏标签回填证据，非全游戏覆盖/截图 OCR。
- 残留：`GoingFlat.exe`、`gtbox_inject64.exe` 进程查询均空（注入器记录 `alive_after_unload`/`alive_after_unload_before_cleanup=true` 后自行清理目标）。
- 时序说明：M14 实验控制器曾在 20.0s ready 超时（`bridge not ready within 20.0s`）；本次 C# `--ready-timeout-ms 45000` + `--observe-ms 25000` 成功（总 40.9s），说明该桶启动/hook 就绪耗时接近原 20s 门槛，后续需把启动等待/超时提示纳入产品化门槛与稳定性矩阵，不由此单次成功宣称长稳。

## 4. 四桶 C# 控制面覆盖现状
| 桶 | C# `--run` 真机 | C# map + `--run --map-file` applied>0 | 证据 |
|---|---|---|---|
| godot_4_6_0_x64（pone） | 是（1.88.94；captured 182/182，applied 0，clean） | 否（M9 观察 map=0 条；C# 生成 64 条仅离线差分） | Round146/147 |
| godot_4_7_0_justan_x64（Justan，early） | 是（1.88.95；captured 100/100） | 是：map 14 条/1,441B，applied 14/14，clean | Round148 `r292` |
| godot_4_7_2_mobhent_x64（Mobhent） | 是（1.88.95；captured 78/78） | 是：map 1 条/45B，applied 1/1（SYSTEM），clean | Round148 `r293` |
| godot_4_4_1_goingflat_x64（GoingFlat） | 是（1.88.95；captured 32/32） | 是：map 7 条/510B，applied 7/7，clean | 本轮 `r294` |

四桶 C# `--run` 真机均完成 clean 卸载；Justan/Mobhent/GoingFlat 三桶用 C# map 实际回填成功（测试译文）；pone 未用 C# map 真机 applied>0（其观察集 map 为 0 条）。

## 5. 门禁与状态
- 产品保持 **1.88.95**（`8d25de03…`）；H `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`；Debug **1797/1797**、H **1796/1796** 沿用 Round147 门禁（本轮无代码改动；真机命令行退出 0）。
- CLI bridge：PID 25464、`echo:h-r149`、exit 0、332ms（`r294…\verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`r294…\verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- E dist **1.88.91–1.88.95**；无残留进程；G/E 同步 clean；未 push（远端 main `ac791ef52fc494de86928e1472cc9d6482a33fcf`，本轮 docs 提交后本地/E 领先 **7**；下一节点 **Round155**）。
- 证据文件：`r294…\evidence\{godotnative-run-goingflat.out.txt, injection.json, capture.jsonl, receipt.jsonl, injector.out.log, injector.err.log, stop.control, goingflat-m7.map, goingflat-m7.stats.json}`、`r294…\run-result.json`。

## 6. 边界与未完成
- 本轮只验证静态 map + 固定观察窗口（单次顺利运行，总 40.9s）；**未验证** `--map-file` 运行中热更新（`map_reload_attempts=0`）、坏 map 在 C# 会话下的拒绝/回退、强杀/超时（仍以实验 M8/M13 为准）、C# 两阶段编排（baseline→`GodotNativeMap`→live，对应 `run_project.py`）、GUI/字体 hook/作弊按钮验收。
- 测试译文为既有测试项目中的 `【中】汉化测试文本：…` 前缀（非人工正式译文）；applied 7 条为机制与目标 Label 回填证据，不等同译文质量/全游戏覆盖；`Going Flat` 目录的 `gtbox_overlay.pck`/`.gtbox` 未参与也未改动。
- 实验二进制仍不嵌入/不自动下载（`--injector/--dll` 显式路径）；`--map` 未自动接入 `--run`（调用方手动 `--map-file`）；不替换默认 `godotscript`；T5-B 六项产品化门槛仍适用（含启动等待/超时稳定性、构建可复现/哈希/许可声明、资源嵌入/完整性、C# 两阶段编排、安全复核、隔离清理验收矩阵）。

## 7. 下一步（Round150）
- 实现 C# 两阶段编排（`--run` 或独立命令：baseline 观察→`GodotNativeMap.Generate`→live 应用→汇总；或 `--run --project <JSON>` 自动生成临时 map），并用 Justan/GoingFlat 副本真机验证；随后补 `--map-file` 热更新/坏 map/强杀超时用例与六项门槛；下一次推送节点 Round155。
