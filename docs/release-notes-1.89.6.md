# GTBox 1.89.6 发布说明（Round307，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D §2.4 64 槽 capture 排序/截断验收补强**——只新增 `GodotNativeMap` 自测断言，不改 map 生成逻辑/线缆容量/native 桥。关闭“超 64 条时 observed_capture_ranked 选择顺序与 omitted 统计未实证”的测试缺口。

## 变更（1.89.6）
- `src/GTBox.App/SelfTest.GodotNativeMap.cs` 在 `TestGodotNativeMap` 中新增 3b 断言：
  - 项目 73 键（K00..K72），capture 100 条：K00..K59 各 1 次（60）、K60..K69 各 3 次（30）、UNKNOWN 10 次；
  - 断言 selected=64、eligible=73、omitted=6；MapText 64 行，顺序为 K60..K69（频次3，首次出现顺序）→ K00..K53（频次1，首次出现顺序），不含 K54..K59/K70..K72/UNKNOWN；
  - capture 统计：distinct_nonempty=71、events=100、matched_distinct=70、matched_events_before_cap=90、selected_events=84、selected_unique_event_coverage=0.84；
  - `selected` 数组 64 项，首项 K60 count3、第10项 K69 count3、第11项 K00 count1、末项 K53 count1。
- 版本六文件升 **1.89.6**；README 发布说明链接更新。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1803/1803**（新断言 PASS：entries=64 eligible=73 omitted=6 first=K60=>T60 last=K53=>T53 sel=64）。
- 发布/H 结果待本轮后续填写。
