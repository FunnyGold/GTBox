# GTBox 1.89.10 发布说明（Round319，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 Stage1 `--preserve-raw-keys`（默认 OFF）**——按 Round318 设计，为 `godotnative --map`/`--run-project` 增加 opt-in 原始键保留模式：规范化会改变但 raw 本身 wire-safe 的条目以 raw original 作为 map from 入表（native 仍 raw-exact，不自动 `…`↔`...`）；默认行为与1.89.9一致。

## 变更（1.89.10）
- `GodotNativeMap.Generate/Write` 新增 `preserveRawKeys=false`：
  - 规范化改变（如 `…`→`...`、尾随空格、全角）时：OFF 仍 `normalization_not_wire_exact` 跳过；ON 以 raw original 作为 group key，计入 raw-preserved；
  - raw key 仍经 `WireProblem` 线缆检查（≤127B/≤255B/控制符/`=>`/`#`开头/译文首尾空白）；同 raw 不同译文仍 `conflicting_translation_key`；不同 raw 不合并（`Start` 与 `Start ` 独立）；
  - 新增 stats：`preserve_raw_keys`、`raw_preserved_eligible_keys`、`raw_preserved_selected_keys`（仍保留 `normalization_changed_originals`、`skipped_reason_counts`/`skipped_samples`）。
- `GodotNativeRunProjectOptions.PreserveRawKeys` + `--run-project` 透传；`godotnative --map` 新增 `[--preserve-raw-keys]` 与帮助说明。
- `SelfTest.GodotNativeMap` 新断言：默认 OFF map=Start/Ok 2条且 normalization skip=6；ON `Skipping…`/`Start `（独立）/`FullＡ`/`Start`/`Ok` 共5条、raw_preserved_eligible/selected=3；`Dup…` 冲突、`Line
Break` 控制符、X*128 超长仍拒。
- 版本六文件升 **1.89.10**；README 发布说明链接更新。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1807/1807**（新断言 PASS：off_entries=2 on_entries=5 on_lines=5 rawPreservedEligible=3）。
- H 1.89.10 静默安装 exit0；H 自测 **1806/1806**（新断言 PASS）。
- 发布物：zip 112,962,506B SHA `AA7D1337EB392DF36EDA8BEFEC487A0E2428927CFD5B04BB89A227A23FB5536A`；setup 100,654,501B SHA `95E00190749527B0F7DC209182A23AD54EC74427906BA838E873C27427D21DCD`；H `1.89.10+188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`。

## 真实项目离线对比（r420，H1.89.10 `godotnative --map`，纯离线）
- Justan/Mobhent/GoingFlat + 历史 capture：OFF map 与1.89.9 r417 **逐字节一致**（14/1/7条）；ON eligible 636→668（raw_preserved_eligible 32）、6890→7010（120）、20103→20119（16），`normalization_not_wire_exact` 清零；capture 仅覆盖初始画面，`raw_preserved_selected_keys=0`，故 ON map 未变。
- 无 capture（project_order）：Justan ON raw_preserved_selected=1，命中真实 raw 键 `You can change the order of the event sections here. `（53B，尾部空格）原样入 map；Mobhent/GoingFlat 前64条未含 raw 键，selected=0。
- 边界：ON 仍非 native 规范化（`…`不自动配`...`），多行/CRLF、>127B 超长未覆盖；未启动游戏/未注入/未做作弊 UI 验收；未推送/未 Release/未签名。


## 真机 raw-exact 验证（Round320，r421；H 1.89.10，不改代码）
- 用 r412 run5 真实 Justan capture（含 `…` RT 原文）驱动 `godotnative --map`：原项目不含 RT 文本，ON selected=0；受控项目副本（原项目+8条真实短 `…` 文本）OFF=17条/省略号0，ON=25条/省略号8、raw_preserved_selected=8。
- Justan 4.7.0 隔离副本 `--run --map-file fixture-on.map`（PID34340）：capture630、applied40（Label35+RT set_text5），5条 RT applied 全为 raw `…` 键（`【中】当然。我坐下…`、`【中】求你了…别逼我…`、`【中】省略号`、`【中】这是你的地址…`、`【中】…好吧。她说得有道理。`）；OCR step24 见中文。OFF 对照（PID40384）applied35、RT0，OCR 仍英文。两者 dropped0、三卸载true、无残留。
- 边界：受控项目副本仅审计目录测试夹具；`--run-project --preserve-raw-keys` live 全流程未验证；未推送/未 Release/未签名。

## `--run-project --preserve-raw-keys` 端到端真机（Round321，r422；无代码改动）
- 受控项目副本（983段）+ r412 真实 capture；`--run-project --baseline-capture ... --preserve-raw-keys`：`run-summary.status=ok`、`baseline_mode=reused`；live.map 25条/省略号8（`raw_preserved_selected_keys=8`、`preserve_raw_keys=true`），与 r421 fixture-on.map 逐字节一致；live PID38164、capture630、applied40（Label35+RT set_text5，5条均命中 raw `…` 键并回填中文）、dropped0、三卸载true。
- OFF 对照：live.map 17条/省略号0；PID39116、capture630、applied35（仅Label，RT0）；dropped0、三卸载true。两次 `run-summary` 均 `live_clean=True`。
- 边界：baseline 复用 r412 capture（未启动 baseline）；受控项目副本仅审计夹具；未推送/未 Release/未签名。
- 已随 Round325 从 E 镜像推送 GitHub main（`7a2e23d0..027a4a2b`，14提交；远端 main `027a4a2b…`）；1.89.10 首次上 GitHub；未 Release/tag/签名。
