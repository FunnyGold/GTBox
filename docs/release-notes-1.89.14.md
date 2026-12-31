# GTBox 1.89.14 发布说明（Round331，本地，未推送/未 Release/未签名）

日期：2027-01-01
性质：**T5-D Phase2 D 诊断支撑**——`GodotNativeMap` 统计 **capture 实际观察到的 `from_too_long` 长键**（`capture.from_too_long_observed_keys` / `from_too_long_observed_events` / `captured_from_too_long_samples`），直接支撑是否扩 wire 上限（>127B）的重评门槛；不改变 map/选中/跳过计数/默认 OFF 行为。

## 变更（1.89.14）
- `GodotNativeMap`：
  - `WireProblem` 判定 `from_too_long` 的组键被记录；capture 观察表建立后，计算其中被 capture 实际出现过（`text_captured`）的 distinct 键数与事件总数，写入 stats `capture.from_too_long_observed_keys` / `capture.from_too_long_observed_events`；
  - stats 根新增 `captured_from_too_long_samples`（最多 3 条：`text` 预览≤80字符+`…`、`utf8_bytes`、`captured_count`）；无 capture 或未观察到时为 0 / 空数组；
  - 说明：采样按 `WireProblem` 的组键（默认 OFF 为规范化键；`--preserve-raw-keys` ON 为 raw 原文），normalization 已跳过条目不在其中；不改变既有 `from_too_long` 计数、`skipped_samples`、map/selected/omitted/线缆规则。
- 自测：新增夹具（两个128B长原文，capture 只出现其中一个2次 + 一个普通键）断言 map=1、from_too_long=2、observed_keys=1、observed_events=2、samples=1 且预览80+…/utf8_bytes=128/captured_count=2。
- 版本六文件升 **1.89.14**；README 发布说明链接更新。

## 验证
- Debug **1811/1811**（新断言 PASS）；H 自测、发布/真实项目验证待发布后补全。
- 边界：仅诊断统计，未实现 >127B wire 扩展（Phase2 D D1 仍按设计暂缓）；未启动/未注入/未做作弊 UI 验收；未推送/未 Release/未签名。
