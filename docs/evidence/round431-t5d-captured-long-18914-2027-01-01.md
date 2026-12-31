# Round331 证据：1.89.14 `GodotNativeMap` capture 观察到的 `from_too_long` 长键统计（Phase2 D 重评支撑）

日期：2027-01-01；轮次：Round331；产品/H **1.89.14**（源码 `ff21057889877b36eaf832db5615668f9bb4fb8c`）；T5-D Phase2 D 诊断支撑（纯离线自测/H CLI；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r432-t5d-captured-long-18914`。

## 1. 变更（源码 `ff210578`）
- `GodotNativeMap`：
  - 在 `WireProblem` 过滤阶段记录 `from_too_long` 的组键（含出现次数）；capture 解析完成后计算其中被 capture 实际出现过（`event=text_captured`）的 distinct 键数与事件总数，写入 stats：
    - `capture.from_too_long_observed_keys`
    - `capture.from_too_long_observed_events`
  - stats 根新增 `captured_from_too_long_samples`：最多 3 条，`{text(预览≤80字符+…), utf8_bytes, captured_count}`；无 capture/未观察时为空数组、计数 0。
  - 说明：采样基于 WireProblem 组键（默认 OFF 为规范化键；`--preserve-raw-keys` ON 为 raw 原文）；normalization 已跳过条目不在此列。不改变既有 `from_too_long` 跳过计数、`skipped_samples`、map/selected/omitted/线缆规则或默认 OFF 行为。
- 自测：新增夹具（两个 128B 长原文 + `Mid`；capture 只出现其中一个长键 2 次 + `Mid` 1 次）断言 map=1、from_too_long=2、observed_keys=1、observed_events=2、samples=1（预览 80×'L'+…、utf8_bytes=128、captured_count=2）。
- 版本六文件升 **1.89.14**；`docs/release-notes-1.89.14.md`；README 发布说明链接更新。

## 2. 验证
- Debug 构建 0 错误；Debug 自测 **1811/1811**；H 自测 **1810/1810**（新断言 PASS：entries=1 skipLong=2 obsKeys=1 obsEvents=2 samples=1）。
- 发布：`publish 1.89.14` exit0，commit `ff21057889877b36eaf832db5615668f9bb4fb8c`，sourceTreeClean=true；zip `dist\\GTBox-1.89.14-win-x64.zip` **113,023,061B** SHA `CCEE0E5E8814F9FCEDDF31E42AF3E74078E02AC3EB6CE0B69C478117B6E50FAC`；`dist\\GTBox-1.89.14-Setup.exe` **100,682,515B** SHA `96ECB948A2D2F035328FB5F45E682FE0F3FF8B58C622FF471576A74631175F08`。
- H 安装 exit0：`GTBox.exe` 74,707,298B SHA `28DEC0FAAC39920B68000B02EB753473C37D56DF0826C9C46A82C203F7FA7F8B`、`gtbox-cli.exe` 76,562,345B SHA `5B17208D83EC3C9D3297D0B019987BC613FACBA6D3B2FEEF5F147070FA1ABF6B`，均 **`1.89.14+ff210578…`**。
- H CLI 离线（`r432/hcheck`，不启动游戏）：
  - 三个真实项目 + 历史 capture：`from_too_long` 仍 **11 / 476 / 160**，但 `capture.from_too_long_observed_keys=0`、`from_too_long_observed_events=0`、`captured_from_too_long_samples=[]`（与 r428 只读分析一致）。
  - 受控夹具：map entries=1、skip from_too_long=1、capture observed_keys=1、observed_events=2、samples=[{text:`L`×80+`…`, utf8_bytes:128, captured_count:2}]。
- r432 归档 publish/setup、selftest-debug-1811.log、selftest-h-1810.log、H-build-info.json、artifacts-sha256.txt、hcheck（3 项目 map/stats + fixture）、summary.json、manifest；data/h-data 已清理。

## 3. 边界与保护
- 仅诊断字段，不改变 map/匹配语义；未实现 >127B wire 扩展（Phase2 D D1 仍按 Round327 设计暂缓，重评门槛现在可直接由产品 stats 判断）。
- 纯离线自测/CLI；未启动游戏/未注入/未做作弊 UI 验收；原项目/capture 只读未改；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；未 push（领先约9，Round335 节点）。
