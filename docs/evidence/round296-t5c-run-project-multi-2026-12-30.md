# Round151 证据（注入主线，T5-C）：`godotnative --run-project` 在晚 suspended 两桶复测——GoingFlat `--baseline-capture` 复用与 Mobhent 自动 baseline→map→live（1.88.96，无产品改动）

日期：2026-12-30 17:4x–17:5x（Asia/Shanghai）
轮次：Round 151（承接 Round150；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r296-t5c-run-project-multi`
产品：保持 **1.88.96**（`4a970c4f2dc79a775b4c367ae0ba79194e73b81c`，无代码改动；H `1.88.96+4a970c4f…`）
性质：**注入主线（T5-C 真机校验）**：验证 `--run-project` 的 `--baseline-capture` 复用分支（不启动 baseline）与自动 baseline 分支（suspended 桶）；非作弊 UI 验收。

## 1. GoingFlat（4.4.1；`--baseline-capture` 复用 M7 capture；不启动 baseline）
- 样本 `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`（682,295,936B SHA `6e1b3b97655176f1e3ff6852f82ce4ed868de1a7e1715813dbe575dea190a23a`）仅复制 exe 到 `work\goingflat-reuse\`（未复制/未改 `gtbox_overlay.pck`/`.gtbox`）；原 exe SHA/大小不变。
- 命令：`gtbox-cli godotnative --run-project --project <new-godot-triage\data\goingflat\projects\2666…project.json> --game work\goingflat-reuse\GoingFlat.exe --injector <…\out\gtbox_inject64.exe> --dll <…\out\gtbox_godot_bridge.dll> --out-dir work\goingflat-reuse-out --baseline-capture <m7\goingflat-controller\capture.jsonl> --observe-ms 22000 --ready-timeout-ms 45000 --game-args "--windowed --resolution 1280x720"` → **exit 0（36.8s）**：
  - 日志：`复用已有 baseline capture：…m7\goingflat-controller\capture.jsonl（不启动 baseline）`；`project→map：entries=7 eligible=20103 omitted=0 selection_mode=observed_capture_ranked`；live：injector pid 25404（godot_4_4_1_goingflat_x64，suspended-inject），state pid 17652 hooks_installed=True，injector rc=0，三卸载校验 true。
  - `run-summary.json`（`evidence\goingflat-reuse-summary.json`）：`status=ok ok=true exit_code=0 baseline_mode=reused baseline=null`；map entries 7/eligible 20103/omitted 0/observed_capture_ranked；live{ok true, stopped_clean, bucket godot_4_4_1_goingflat_x64, pid 17652, hooks_installed true, captured 32, applied 7, dropped_full 0, reload 0, alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload true, maps_configured 7}；live.map 510B SHA `94b0cbcf793761861940d1d3036137cb4ed73764cc22979235ad0ff275d5dc36`（同 Round147/149）。
  - capture：live `text_captured` 32 事件/10 唯一（含空串），`text_applied` **7 事件/7 唯一**（`【中】汉化测试文本：…` 测试译文，Label::set_text）；残留0。

## 2. Mobhent（4.7.2；自动 baseline 8s → map → live 18s；suspended）
- 样本 `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe`（477,538,104B SHA `6908c8c776d92ced51075acae33e6d1db57ff1fd1c7e850f47ec4baa46e58ce5`，单文件）复制到 `work\mobhent-launch\`；原样本 SHA/大小不变。
- 命令：`gtbox-cli godotnative --run-project --project <new-godot-i18n-verify\data-mobhent\projects\7449…project.json> --game work\mobhent-launch\Mobhent.exe --injector … --dll … --out-dir work\mobhent-launch-out --baseline-ms 8000 --observe-ms 18000 --ready-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"` → **exit 0（46.1s）**：
  - baseline（无 map）：injector pid 45740（godot_4_7_2_mobhent_x64，suspended-inject）；state pid 32828 hooks_installed=True；injector rc0；三卸载 true；baseline capture **51 事件/23 唯一、applied 0**。
  - `project→map`：`entries=1 eligible=6890 omitted=0 observed_capture_ranked`；live.map **45B SHA `1a864879c81d3081025a6cfc638cbf5ce55135bfca85251898c0588b9d6075bc`**（同 Round147/148）。
  - live（`--map-file`）：injector pid 13220（suspended）；state pid 32336 hooks_installed=True；injector rc0；三卸载 true；report `captured 84/84`、**`applied 1/1`**（`SYSTEM`→`【中】汉化测试文本：SYSTEM`）、`dropped_full=0`、`reload 0`、`maps_configured=1`、`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`。
  - `run-summary.json`（`evidence\mobhent-launch-summary.json`）：`status=ok ok=true exit_code=0 baseline_mode=launched`；baseline{ok true, stopped_clean, bucket godot_4_7_2_mobhent_x64, pid 32828, hooks_installed true}；map entries 1；live{ok true, stopped_clean, pid 32336, captured 84, applied 1, dropped_full 0, reload 0, maps_configured 1, 三卸载 true}；capture live `text_captured` 84 事件/23 唯一，`text_applied` **1 事件**（Label::set_text，applied=true，`【中】汉化测试文本：SYSTEM`）；残留0。

## 3. 数据保护事故与精确恢复（重要踩坑）
- 本轮审计脚本（`run-multi.py`）在运行两 case 后**只比较未还原**，并与 `work` 中的 `Godot-before` 快照一起执行了 `rmtree(WORK)`，导致本条 `userRestoredSame=false`（新增 40 文件/移除 1/修改 1）。
- 实际变化：GoingFlat 启动使 `%APPDATA%\Godot\app_userdata\Going Flat\logs\godot.log`（274B→0）被轮转、新增 `godot2026-12-30T17.49.50.log`（274B）、旧空日志 `godot2026-12-28T14.42.24.log` 被移除；Mobhent 首次创建 `app_userdata\Mobhent`（39 文件：save.json/save.bak、日志、Vulkan shader_cache 等）。
- 精确恢复（不需重建内容）：旧 `godot.log` 的 SHA-256 `575ee728…9927b` 与新轮转 `godot2026-12-30T17.49.50.log` 内容哈希相同 → 用其内容恢复 `godot.log`；旧 `godot2026-12-28T14.42.24.log` 原本为 0 字节 → 重建空文件；删除新增轮转日志；删除整个新增 `app_userdata\Mobhent`（`userBefore` 中不存在任何 Mobhent 路径）；清理空目录。之后整树对比 `userBefore`：**121 文件、逐文件 size+SHA-256 全部相等 `userRestoredSame=true`**；记录在 `run-result.json` 的 `userAfter`/`restoreNote`。
- 教训（写入后续审计脚本硬规则）：**必须先还原并校验用户数据整树哈希，再删除 work/快照；`userRestoredSame` 未 true 时禁止 `rmtree(snapshot)` 与清理脚本；快照应保留到人工确认**。本轮未丢原样本/产品文件，恢复后真实用户数据回到运行前状态。
- 原样本与原 exe：GoingFlat 682,295,936B `6e1b3b97…0a23a`、Mobhent 477,538,104B `6908c8c7…58ce5`，运行前后不变（原目录其它文件未动）。

## 4. 门禁与状态
- 产品保持 **1.88.96**（`4a970c4f…`）；H `1.88.96+4a970c4f…`；Debug **1797/1797**、H **1796/1796** 沿用 Round150 门禁（本轮无代码改动；两次 `--run-project` 退出 0）。
- CLI bridge：PID 43180、`echo:h-r151`、exit0、331ms（`verify\cli-bridge.out.txt`）；三游戏清单 same（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B。
- E dist **1.88.92–1.88.96**；无残留进程；G/E 同步 clean；未 push（远端 main `ac791ef5…`，本轮 docs 提交后本地/E 领先 **10**；下一节点 **Round155**）。
- 证据：`evidence\goingflat-reuse.out.txt`、`goingflat-reuse-summary.json`、`goingflat-reuse-live.map/stats`、`goingflat-reuse-live\{injection.json,capture.jsonl,receipt.jsonl}`；`evidence\mobhent-launch.out.txt`、`mobhent-launch-summary.json`、`mobhent-launch-live.map/stats`、`mobhent-launch-baseline\{…}`、`mobhent-launch-live\{…}`；`run-result.json`、`run.out.txt`。

## 5. 边界与下一步
- `--run-project` 现真机覆盖：Justan（Round150 自动 baseline，14/14）、GoingFlat（本轮复用 capture，7/7）、Mobhent（本轮自动 baseline，1/1）；pone 尚未用 `--run-project` 复测。
- `map_empty`/baseline 失败/live 失败未真机触发；未测 `--map-file` 运行中热更新（reload 0）、坏 map、强杀/超时、UI/字体 hook/作弊按钮验收；测试译文为 `【中】汉化测试文本：` 前缀非正式人工译文；实验二进制不嵌入/不自动下载（显式路径）；`godotscript` 默认不动；T5-B 六项门槛仍适用。
- **Round152**：`--map-file` 运行中热更新/坏 map/强杀超时真机审计；或六项门槛推进；Round155 推送前核对 G/E clean、ff 同步、ls-remote、远端 main 新 SHA/范围（仅 E `git push origin main`，不 Release/tag/签名）。
