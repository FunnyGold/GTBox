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
- 发布：`publish.ps1 -Version 1.89.6` exit0，commit `de7bee4061c8c9ece73450e90b5cc16860f00524`（sourceTreeClean=True）；zip `dist\GTBox-1.89.6-win-x64.zip` **112,915,877B** SHA-256 `788608A3EE3B7C05BDD84B0659C7E290292AE80B4CC8EB10EEBD52ED0CCB5413`；`build_setup.ps1` exit0，`dist\GTBox-1.89.6-Setup.exe` **100,629,193B** SHA-256 `3061EA13FC9AB29453B7A711177CC8DF3984ECAB5019E268E18E3648DC23C370`。
- H：静默安装 exit0，`1.89.6+de7bee4061c8c9ece73450e90b5cc16860f00524`；H 自测 **1802/1802**（新断言 PASS）；H GTBox.exe 74,701,160B SHA-256 `1B504C44…CC95`，gtbox-cli.exe 76,555,170B SHA-256 `66643BDC…F9DF`，build-info sourceTreeClean=true。
- H CLI 只读冒烟 `godotnative --list` exit0，四桶钩子表/探针哈希未变；本轮纯自测/离线 map 生成，**未启动游戏/未注入/未做作弊 UI 验收**；真实 APPDATA 未触碰、无残留。
- **边界**：未扩大 64 槽容量；未验证真机 capture 超过 64 个匹配键的场景；T5-D 2.1 多行/CRLF/超长与 2.2 RichTextLabel 4.7.x 未触及。完整证据见 `docs/evidence/round405-t5d-64slot-capture-1.89.6-2026-12-31.md`。

## 推送状态（Round315）
- 已随 Round315 从 E 镜像推送 GitHub main（`04ce09e3..7a2e23d0`，13提交；远端 main `7a2e23d0d0052449d187c7d3b2719709fae49ef2`）；1.89.6/1.89.7/1.89.8 首次上 GitHub；未 Release/tag/签名。
