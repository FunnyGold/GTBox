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
- 发布/H、真实项目 `--preserve-raw-keys` 对比验证待本轮后续填写。
