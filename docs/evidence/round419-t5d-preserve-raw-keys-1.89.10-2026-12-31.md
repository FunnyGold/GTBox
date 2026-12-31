# Round319 证据：T5-D 2.1 Stage1 `--preserve-raw-keys`（默认 OFF）实现 + H1.89.10 发布 + 三真实项目离线对比

日期：2026-12-31；轮次：Round319；产品/H **1.89.10**（源码 `188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`）；T5-D 2.1（纯离线 project→map 自测/真实项目离线对比；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r419-t5d-preserve-raw-18910`、`r420-t5d-preserve-raw-real-1.89.10`。

## 1. 实现（源码提交 `188741d5`）
- `GodotNativeMap.Generate(project, capture, preserveRawKeys=false)` / `Write(..., preserveRawKeys=false)`：
  - OFF：仍对规范化改变 raw 的条目以 `normalization_not_wire_exact` 跳过，行为与1.89.9一致；
  - ON：规范化改变但 raw 本身 wire-safe 的条目不再跳过，以 **raw original** 作为组键/输出（native 仍 raw-exact，不自动 `…`↔`...`）；不同 raw 不合并（`Start` 与 `Start ` 独立）；
  - ON 仍经 `WireProblem`（from≤127B/to≤255B/控制符含换行/`=>`/`#`开头/译文首尾空白）和 raw 冲突规则（同 raw 不同译文 `conflicting_translation_key`）；`Line\nBreak`、超长、冲突继续拒绝；
  - stats 新增 `preserve_raw_keys`、`raw_preserved_eligible_keys`、`raw_preserved_selected_keys`；保留 `normalization_changed_originals`/`skipped_reason_counts`/`skipped_samples`。
- `GodotNativeRunProjectOptions.PreserveRawKeys` + `--run-project` 透传；`godotnative --map` 新增 `[--preserve-raw-keys]` 与帮助。
- `SelfTest.GodotNativeMap` 新断言：专用夹具 OFF map=2（Start/Ok），normalization skip=6；ON map=5（`Skipping…`、`Start`、`Start ` 独立、`FullＡ`、`Ok`）、raw_preserved_eligible/selected=3；`Dup…` 冲突、`Line\nBreak` 控制符、`X*128` 超长仍拒。
- 版本六文件升 **1.89.10**；`docs/release-notes-1.89.10.md`；README 发布说明链接更新。

## 2. 构建/自测/发布（`r419`）
- Debug 构建 0 错误；Debug 自测 **1807/1807**（新断言 PASS：off_entries=2 on_entries=5 on_lines=5 rawPreservedEligible=3）。
- `publish.ps1 -Version 1.89.10` exit0，commit `188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`，sourceTreeClean=true；zip `dist\\GTBox-1.89.10-win-x64.zip` **112,962,506B** SHA `AA7D1337EB392DF36EDA8BEFEC487A0E2428927CFD5B04BB89A227A23FB5536A`。
- `build_setup.ps1` exit0；`dist\\GTBox-1.89.10-Setup.exe` **100,654,501B** SHA `95E00190749527B0F7DC209182A23AD54EC74427906BA838E873C27427D21DCD`。
- H 静默安装 exit0：`GTBox.exe` 74,704,477B SHA `E3BBC5A350F311B34D0B7918719D7AE3BC4BF2C2E053F50273F2B35953A5F418`、`gtbox-cli.exe` 76,558,761B SHA `2FFDF99CF8159BE34A7DA773283C485B3D05005A0D56C8DB07ED4355F36CF09E`，均 **`1.89.10+188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`**。
- H 自测 **1806/1806**（新断言 PASS）；r419 归档 publish/setup 输出、`selftest-debug-1807.log`、`selftest-h-1806.log`、`H-build-info.json`、`artifacts-sha256.txt`、manifest（6 文件）；data/h-data 已清理。

## 3. 真实三项目离线对比（`r420`；H1.89.10 CLI `godotnative --map`，不启动游戏）
三项目与 r417 相同（真实 project + 历史 capture：Justan r295 baseline、Mobhent r293、GoingFlat r294）；
OFF/ON 各自输出 map+stats 到 `off/`、`on/`，并额外做无 capture 的 OFF/ON（`nocap/`）。

### 3.1 有历史 capture（observed_capture_ranked）
| 项目 | OFF map/eligible | ON map/eligible | raw_preserved_eligible | raw_preserved_selected | OFF map==r417 | OFF map==ON map |
|---|---:|---:|---:|---:|---|---|
| Justan | 14 / 636 | 14 / 668 | 32 | 0 | **逐字节一致** | 一致 |
| Mobhent | 1 / 6890 | 1 / 7010 | 120 | 0 | **逐字节一致** | 一致 |
| GoingFlat | 7 / 20103 | 7 / 20119 | 16 | 0 | **逐字节一致** | 一致 |

- OFF 的 stats `preserve_raw_keys=false`、`raw_preserved_*` 均0，map 与 r417 逐字节一致（除新增诊断字段外无行为变化）。
- ON 后三项目 `normalization_not_wire_exact` 均 **清零**；原本被规范化拦下的 raw 键进入 eligible（+32/+120/+16），但其中部分随后被 wire 检查拒绝，因此 `control_char_or_newline`/`from_too_long`/`to_edge_ascii_whitespace` 计数上升（如 Justan：control 34、from_too_long 54、edge 115）。
- `raw_preserved_selected_keys=0`：三份历史 capture 仅覆盖初始画面（Justan 36、Mobhent 24、GoingFlat 17 个唯一文本），不含 `Skipping…`/`Incoming call…` 等 raw 键；capture 排序下入选 14/1/7 条均为捕获命中的初始文本，故 ON 未改变这三次 map 输出（诚实边界）。

### 3.2 无 capture（project_order，前 64 条）
| 项目 | OFF/ON map | eligible OFF→ON | raw_preserved_eligible | raw_preserved_selected | map OFF==ON |
|---|---:|---:|---:|---:|---|
| Justan | 64/64 | 636→668 | 32 | **1** | 否（raw 键插入） |
| Mobhent | 64/64 | 6890→7010 | 120 | 0 | 是 |
| GoingFlat | 64/64 | 20103→20119 | 16 | 0 | 是 |

- Justan ON 的 `raw_preserved_selected_keys=1`，命中真实 raw 键 **`You can change the order of the event sections here. `（53 UTF-8 字节，尾部一个 ASCII 空格，规范化本会 trim）**：ON map 第41行以该 raw 原文为 from（尾部空格保留在 `=>` 前），OFF 第41行是后续条目；其后条目顺移一行，体现 raw 原文原样进入 map、`Start`/`Start ` 类差异未被合并或改写。
- Mobhent/GoingFlat 无 capture 前64条未覆盖其 raw 键（GoingFlat 的 `Skipping…` 等位于 64 条之后），selected=0，map 与 OFF 一致。
- 意义：真实数据验证 ON 的 eligible 池扩大、raw 键可被选中并原样入 map；同时证明在 capture 排序下**只有捕获实际出现的 raw 文本才可能入选**——下一步需在真实运行中捕获 `…` raw 文本并验证 native raw-exact 命中回填。

## 4. 边界与保护
- 仅离线自测/真实项目离线 map；**未启动游戏/未注入/未做作弊 UI 验收**；ON 仍不做 native 规范化（`…`不自动配`...`），多行/CRLF、>127B 超长未覆盖。
- 三份真实项目/capture 只读未改；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；r420 summary+manifest（37 文件）；未 push（领先约7，下一节点 Round325）。
