# GTBox 1.89.9 发布说明（Round316，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 跳过样例可见性**——`GodotNativeMap` stats 新增有界 `skipped_samples`（每类最多3条、预览≤80字符、附原始UTF-8字节数），让 non-wire-exact 规范化、换行/控制字符、超长等被跳过条目可直接定位；**不改变 raw 精确匹配/线缆限制/生成 map 语义**。

## 变更（1.89.9）
- `GodotNativeMap`：
  - 新增常量 `MaxSkipSamplesPerReason=3`、`MaxSkipSampleChars=80`；
  - `Skip(reason, n, sample)` 在计数同时记录最多3条去重样例：预览超过80字符时截断并加 `…`，同时记录原始 `utf8_bytes`；
  - 采样原因：`normalization_not_wire_exact`、`to_too_long`（样例为译文）、`from_too_long`/`control_char_or_newline`/`contains_arrow_delimiter`/`from_starts_with_hash`/`to_edge_ascii_whitespace`（经 WireProblem，样例为 key）、`conflicting_translation_key`、`same_as_original`、`empty_translation`；其余原因仅计数；
  - stats 根新增 `skipped_samples`（`reason -> [{text, utf8_bytes}]`），`skipped_reason_counts` 保持；不改变 map 输出、selected/omitted/capture 统计、raw 匹配语义。
- `SelfTest.GodotNativeMap` 新增断言：`normalization_not_wire_exact` 样例含 `FullＡ` 且 1..3 条；`from_too_long` 样例预览截断（`…`）且 `utf8_bytes=128`；`to_too_long` 样例 `utf8_bytes=258`；`skipped_samples` 键均为已计数原因。
- 版本六文件升 **1.89.9**；README 发布说明链接更新。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1806/1806**（新断言 PASS：normSamples=3 from128=1 to258=1 subset=True）。
- 发布/H 结果待本轮后续填写。
