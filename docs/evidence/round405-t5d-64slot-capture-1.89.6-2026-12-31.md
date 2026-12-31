# Round307 证据：T5-D §2.4 64 槽 capture 排序/截断自测补强 + H 1.89.6

日期：2026-12-31；轮次：Round307；产品/H **1.89.6**（源码 `de7bee4061c8c9ece73450e90b5cc16860f00524`）；T5-D 文本覆盖/64槽（非注入/非作弊UI验收；纯 `GodotNativeMap` 自测，不启动游戏）；审计 `r405-t5d-64slot-capture-1896`。

## 1. 实现（源码提交 `de7bee40`）
- `src/GTBox.App/SelfTest.GodotNativeMap.cs` 在 `TestGodotNativeMap` 新增 3b 断言（未改 `GodotNativeMap.Generate`/线缆容量/native 桥）：
  - 项目 73 键 `K00..K72`（T00..T72）；capture `baseline-big.jsonl` 100 条：K00..K59 各 1 次（60）、K60..K69 各 3 次（30）、`UNKNOWN` 10 次；
  - 断言 `SelectionMode=observed_capture_ranked`、MapText 64 行、MapEntries=64、EligibleUniqueKeys=73、OmittedDueToBridgeCap=6；
  - 截断顺序：K60..K69（频次3，同频按项目首次出现顺序）→ K00..K53（频次1，首次出现顺序）；不含 K54..K59/K70..K72/UNKNOWN；
  - capture 统计：distinct_nonempty=71、captured_event_count=100、matched_project_distinct_keys=70、matched_project_captured_events_before_cap=90、selected_keys_observed_events=84、selected_unique_event_coverage=0.84；`selected` 数组 64 项：首项 K60 count3、第10项 K69 count3、第11项 K00 count1、末项 K53 count1。
- 版本六文件升 **1.89.6**；新增 `docs/release-notes-1.89.6.md`；README release notes 链接更新。

## 2. 构建/自测/发布（`r405`）
- Debug 构建 0 错误；Debug 自测 **1803/1803**（`selftest-debug-1803.log`）：新断言 PASS `entries=64 eligible=73 omitted=6 first=K60=>T60 last=K53=>T53 sel=64`。
- `publish.ps1 -Version 1.89.6` exit0，commit `de7bee4061c8c9ece73450e90b5cc16860f00524`（sourceTreeClean=True）；zip `dist\GTBox-1.89.6-win-x64.zip` **112,915,877B** SHA-256 `788608A3EE3B7C05BDD84B0659C7E290292AE80B4CC8EB10EEBD52ED0CCB5413`；`build_setup.ps1` exit0；`dist\GTBox-1.89.6-Setup.exe` **100,629,193B** SHA-256 `3061EA13FC9AB29453B7A711177CC8DF3984ECAB5019E268E18E3648DC23C370`。
- H 静默安装 exit0：**`1.89.6+de7bee4061c8c9ece73450e90b5cc16860f00524`**；H `GTBox.exe` **74,701,160B** SHA `1B504C44791A9513F169BDCDBD130EE0351C45529389F1C0B04A9B0F1D08CC95`，`gtbox-cli.exe` **76,555,170B** SHA `66643BDC1815CAC85113CBB81CDC2F66E6284846D956CEF17149E3409E3CF9DF`；H build-info `sourceTreeClean=true`。
- H 自测 **1802/1802** 全部通过（`selftest-h-1802.log`，新断言 PASS）。Debug 比 H 多 1 为既有 Debug-only 自测差异。
- H CLI 只读冒烟 `godotnative --list` exit0（`godotnative-list.out.txt`），四桶钩子表/哈希与 1.89.5/历史一致；探针未改 40,960B SHA `0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`。

## 3. 数据保护/清理/边界
- r405 隔离 selftest `data`/`h-data` 已清理；保留 Debug/H selftest 日志、publish/setup 输出、H-build-info、artifacts-sha256、godotnative-list、manifest（7 文件）。
- 无残留进程；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55。
- **边界**：仅自测/离线 map 生成断言；**本轮未启动游戏/未注入/未做作弊 UI 验收**；64 槽容量未扩大（设计不变），仅验证 observed_capture_ranked 选择顺序、稳定 tie-break、omitted 与覆盖统计；未验证真机 capture 超过 64 个匹配键的场景（历史捕获/distinct 远低于 64）；未触及 T5-D 2.1 多行/CRLF/超长原始覆盖与 2.2 RichTextLabel 4.7.x。未push（领先4，下一节点Round315）。
