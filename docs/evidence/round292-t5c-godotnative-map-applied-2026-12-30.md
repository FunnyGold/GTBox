# Round148 证据（注入主线，T5-C）：C# map → C# `godotnative --run --map-file` 真机 applied>0 与安全卸载——Justan（early-inject）与 Mobhent（suspended-inject）双桶（1.88.95，无产品改动）

日期：2026-12-30 17:0x–17:3x（Asia/Shanghai）
轮次：Round 148（承接 Round147；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r292-t5c-godotnative-justan-applied`（Justan）与 `...\r293-t5c-godotnative-mobhent-applied`（Mobhent）
产品：保持 **1.88.95**（`8d25de03a0b5327f618ab537506038d88f44e9c7`，无代码改动；H `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`）
性质：**注入主线（T5-C）**：首次以产品 C# 控制面 + C# `project→map` 生成的真实 map，在隔离副本上对两个不同桶真机验证 **hooks_installed → 文本 hook 回填 applied>0 → stop.control 安全卸载 → report 校验**；不嵌入/不下载实验二进制（显式路径）。**非作弊 UI 验收**（未通过 GTBox UI 点击/作弊按钮；不宣称 RGSS/悬浮层作弊项）。

## 1. JustanNPC0.2 / Godot 4.7.0 x64 / early-inject（`r292-t5c-godotnative-justan-applied`）
- 原样本 `E:\Other\Game\F95Zon\未玩\JustanNPC0.2`：`JustanNPC_0.2.exe` 109,387,776B（SHA-256 `5ad34bcfc729b27fcc24302e759c040c1823d347925d154379b0c63e8670d723`）+ `JustanNPC_0.2.pck` 89,233,092B；2 文件/198,620,868B。复制 exe+pck 到 `work\justan\`；原样本未动（结束后 2 文件/198,620,868B、exe SHA 不变）。
- ① C# map（H CLI 1.88.95）：`gtbox-cli godotnative --map --project <gtbox-compat-20261221\new-godot-triage\data\justannpc\projects\8a534f8488b733aa674e56742ec73167.project.json> --capture <tools\compat-godot-native\evidence\m9\raw-early-inject-check\capture.jsonl> --out work\justan-m9.map --report work\justan-m9.stats.json` → exit0：`OK map_entries=14 eligible_unique_keys=636 omitted_due_to_bridge_cap=0 selection_mode=observed_capture_ranked`；map 1,441B SHA-256 `781b1e88b46882471abc920e570c8fd3c945d4d075bd14b2daa8785ade8d4690`（与 Round147 差分、M14 实验生成物一致）。**说明：该项目现有 `Translated` 为带 `【中】汉化测试文本：` 前缀的测试译文（来自 compat 测试项目），不是人工正式译文；本测试验证机制（解析→配置→回填），不评价译文质量。**
- ② C# 会话：`gtbox-cli godotnative --run --game work\justan\JustanNPC_0.2.exe --injector <G:\AI\DeepSeek\GTBox\experimental\godot_bridge\out\gtbox_inject64.exe> --dll <…\out\gtbox_godot_bridge.dll> --map-file work\justan-m9.map --observe-ms 25000 --ready-timeout-ms 30000 --game-args "--windowed --resolution 1024x576" --state-dir work\state` → **exit 0（31.0s）**（`evidence\godotnative-run-justan.out.txt`）：
  - `已启动 injector pid=24052（godot_4_7_0_justan_x64，early-inject）`
  - `state=running bucket=godot_4_7_0_justan_x64 pid=29724 hooks_installed=True target_alive=True report_ready=False`
  - `injector 已退出 rc=0`；`卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True`
  - report：`target_pid=29724`、`module_base=0x7FFAFAB30000`、`ring_produced_captured=100`、`ring_consumed_captured=100`、`ring_produced_applied=14`、`ring_consumed_applied=14`、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`alive_after_observe=true`、`unload_worker_clean=true`、`module_unloaded=true`、`alive_after_unload=true`、`alive_after_unload_before_cleanup=true`、`translation_maps_configured` 14 条（首条 `-Added gallery to the main menu.` → `【中】汉化测试文本：-Added gallery to the main menu.`）；`requested_suspended_injection=false`、`hooks_bootstrap_seen_before_resume=false`（early 模式）。
  - capture 统计（脚本解析 `capture.jsonl`）：`text_captured` 100 事件/36 唯一（含空串）、`text_applied` **14 事件/14 唯一**；applied 行示例：`{"event":"text_applied","channel":"shm_ring","seq":42,"hook":"Label::set_text","pid":29724,"tid":48776,"map_index":0,"applied":true,"length":62,"text":"【中】汉化测试文本：-Added gallery to the main menu."}`，`map_index` 覆盖 0–13；目标 Label 真实文本由桥回填。
  - 状态文件：`capture.jsonl`、`injection.json`、`injector.out.log`、`injector.err.log`、`receipt.jsonl`、`stop.control`（全部复制到 `evidence\`）；`stop.control` 内容 `stop`。
  - 残留：`JustanNPC_0.2.exe`、`gtbox_inject64.exe` 进程查询均空（注入器记录 `alive_after_unload` 后自行清理目标，`alive_after_unload_before_cleanup=true`）。
  - 数据保护：运行前快照 `C:\Users\Administrator\AppData\Roaming\Godot`（121 文件/11,631,859B）到 `work\Godot-before`，运行后哈希树一致（未新建 Justan app_userdata）；`C:\Users\Administrator\AppData\Local\Godot` 运行前/后均不存在；`userRestoredSame=true`、`localRestoredSame=true`；`work` 已删除。

## 2. Mobhent-0.2.4 / Godot 4.7.2 x64 / suspended-inject（`r293-t5c-godotnative-mobhent-applied`）
- 原样本 `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4`：`Mobhent.exe` 477,538,104B（SHA-256 `6908c8c776d92ced51075acae33e6d1db57ff1fd1c7e850f47ec4baa46e58ce5`），单文件无旁置 pck；复制到 `work\mobhent\`；原样本未动。
- ① C# map（H CLI）：`gtbox-cli godotnative --map --project <gtbox-compat-20261221\new-godot-i18n-verify\data-mobhent\projects\7449be18caf38a476dc32d941cef4405.project.json> --capture <tools\compat-godot-native\evidence\m10\runs\mobhent-baseline-ui\capture.jsonl> --out work\mobhent-m10.map --report work\mobhent-m10.stats.json` → exit0：`OK map_entries=1 eligible_unique_keys=6890 omitted_due_to_bridge_cap=0 selection_mode=observed_capture_ranked`；map 45B SHA-256 `1a864879c81d3081025a6cfc638cbf5ce55135bfca85251898c0588b9d6075bc`（与 M10/M14 一致）；条目 `SYSTEM` → `【中】汉化测试文本：SYSTEM`（同为既有测试译文前缀）。
- ② C# 会话：同参数（`--game work\mobhent\Mobhent.exe`，`--map-file work\mobhent-m10.map`，`--observe-ms 18000`，`--ready-timeout-ms 30000`，`--game-args "--windowed --resolution 1024x576"`，`--state-dir work\state`）→ **exit 0（30.5s）**（`evidence\godotnative-run-mobhent.out.txt`）：
  - `已启动 injector pid=31008（godot_4_7_2_mobhent_x64，suspended-inject）`
  - `state=running bucket=godot_4_7_2_mobhent_x64 pid=11440 hooks_installed=True target_alive=True report_ready=False`
  - `injector 已退出 rc=0`；`卸载校验：module_unloaded=True alive_after_unload=True unload_worker_clean=True`
  - report：`target_pid=11440`、`module_base=0x7FFAFAB30000`、`ring_produced_captured=78`、`ring_consumed_captured=78`、`ring_produced_applied=1`、`ring_consumed_applied=1`、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_reload_success=0`、`alive_after_observe=true`、`unload_worker_clean=true`、`module_unloaded=true`、`alive_after_unload=true`、`alive_after_unload_before_cleanup=true`、`translation_maps_configured` 1 条（`SYSTEM`）。
  - capture：`text_captured` 78 事件/23 唯一（含空串）、`text_applied` **1 事件/1 唯一**：`{"event":"text_applied","channel":"shm_ring","seq":18,"hook":"Label::set_text","pid":11440,"tid":30464,"map_index":0,"applied":true,"length":36,"text":"【中】汉化测试文本：SYSTEM"}` —— 真实 `Label::set_text` 回填为中文测试译文。
  - 残留：`Mobhent.exe`、`gtbox_inject64.exe` 均空；`%APPDATA%\Godot` 快照 121 文件/11,631,859B 哈希树一致 `userRestoredSame=true`；原样本 1 文件/477,538,104B SHA 不变；`work` 已删除。

## 3. 门禁与状态
- 本轮无产品代码改动，产品保持 **1.88.95**（`8d25de03…`）；H `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`；Debug **1797/1797**、H **1796/1796**（Round147 门禁复用；本轮真机命令行退出 0）。
- CLI bridge：PID 20548、`echo:h-r148`、exit 0、306ms（`r292…\verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`r292…\verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- E dist **1.88.91–1.88.95**；无残留进程；G/E 同步 clean；未 push（远端 main `ac791ef52fc494de86928e1472cc9d6482a33fcf`，本轮 docs 提交后本地/E 领先 **6**；下一节点 **Round155**）。
- 证据文件：`r292…\evidence\{godotnative-run-justan.out.txt, injection.json, capture.jsonl, receipt.jsonl, injector.out.log, injector.err.log, stop.control, justan-m9.map, justan-m9.stats.json}`、`r292…\run-result.json`；`r293…\evidence\{godotnative-run-mobhent.out.txt, injection.json, capture.jsonl, receipt.jsonl, injector.out.log, injector.err.log, stop.control, mobhent-m10.map, mobhent-m10.stats.json}`、`r293…\run-result.json`。

## 4. 边界与未完成
- 两桶真机只覆盖 **pone（Round146）**、**Justan（本轮，early）**、**Mobhent（本轮，suspended）**；GoingFlat（4.4.1）尚未用 C# 控制面 + `--map-file` 真机。
- 本轮只验证 `applied>0` 与 clean 卸载；**未验证**：`--map-file` 运行中热更新（`map_reload_attempts=0`）、坏 map fail-closed 在 C# 会话的表现、强杀/超时用例（仍以实验 M8/M13 为准）、C# 两阶段编排（baseline→map→live）、UI/字体 hook/作弊按钮验收。
- `--run` 仍需显式 `--injector/--dll` 路径（实验二进制不嵌入/不自动下载）；`--map` 仍未自动接入 `--run`（调用方手动 `--map-file`）；不替换默认 `godotscript`；T5-B 六项产品化门槛仍适用。
- 测试译文为既有测试项目中的 `【中】汉化测试文本：…` 前缀，非人工正式译文；观察窗口内真实捕获 100/78 事件、applied 14/1 为机制与目标 Label 回填证据，不等同全部文本覆盖。

## 5. 下一步（Round149）
- 用 C# 控制面 + C# map 在 **GoingFlat** 副本真机补第四桶（7 条/510B；观察年龄确认界面）；或开始 C# 两阶段编排设计/实现（`--run` 支持 baseline 捕获→`GodotNativeMap`→live，或独立 `godotnative --prepare-map` 流程）；再补 `--map-file` 热更新/坏 map 与强杀/超时用例；六项门槛（构建可复现/哈希/许可声明、资源嵌入/完整性）逐项推进。下一推送节点 Round155。
