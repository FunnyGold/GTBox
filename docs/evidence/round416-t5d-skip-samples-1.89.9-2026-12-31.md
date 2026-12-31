# Round316 证据：`GodotNativeMap` stats 新增有界 `skipped_samples` + H 1.89.9

日期：2026-12-31；轮次：Round316；产品/H **1.89.9**（源码 `c8bba427cfeac63f032a58b3689bc48486bc9c6b`）；T5-D 2.1 跳过可见性（纯离线 project→map 自测；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r416-t5d-skip-samples-1899`。

## 1. 实现（源码提交 `c8bba427`）
- `GodotNativeMap`：
  - 新增常量 `MaxSkipSamplesPerReason=3`、`MaxSkipSampleChars=80`；
  - `Skip(reason, n, sample)` 计数同时记录最多3条去重样例（预览>80字符截断加 `…`，附原始 `utf8_bytes`）；
  - 采样原因：`normalization_not_wire_exact`、`to_too_long`（样例译文）、`from_too_long`/`control_char_or_newline`/`contains_arrow_delimiter`/`from_starts_with_hash`/`to_edge_ascii_whitespace`（WireProblem，样例key）、`conflicting_translation_key`、`same_as_original`、`empty_translation`；其余仅计数；
  - stats 根新增 `skipped_samples`（reason → [{text, utf8_bytes}]），`skipped_reason_counts` 保留；**不改变 map 输出/selected/omitted/capture 统计/raw 匹配语义/线缆限制**。
- `SelfTest.GodotNativeMap` 新断言：`normalization_not_wire_exact` 1..3 条且含 `FullＡ`；`from_too_long` 预览以 `…` 截断且 `utf8_bytes=128`；`to_too_long` `utf8_bytes=258`；`skipped_samples` 键均为已计数原因。
- 版本六文件升 **1.89.9**；新增 `release-notes-1.89.9.md`；README release-notes 链接更新。

## 2. 构建/自测/发布（`r416`）
- Debug 构建 0 错误；Debug 自测 **1806/1806**（新断言 PASS：`normSamples=3 from128=1 to258=1 subset=True`）。
- `publish.ps1 -Version 1.89.9` exit0，commit `c8bba427cfeac63f032a58b3689bc48486bc9c6b`（sourceTreeClean=True）；zip `dist\GTBox-1.89.9-win-x64.zip` **112,948,471B** SHA `3C41DEBB97CF68A5A893B028EE096095539994C0EE386DF857DA6FF917F5B6D3`；`build_setup.ps1` exit0，`dist\GTBox-1.89.9-Setup.exe` **100,641,957B** SHA `1BE2D3A22C5C894C1FBAB8A9E77C9B4B8CF68CE3FAAD3271F3D68D2D16EF1CC0`。
- H 静默安装 exit0：**`1.89.9+c8bba427cfeac63f032a58b3689bc48486bc9c6b`**；H `GTBox.exe` **74,703,460B** SHA `EE31C3A2245092A3371FCB91D0D7B8779BD1E2ABEBE1A5044345673F29364A38`，`gtbox-cli.exe` **76,557,218B** SHA `F38A67FC0FE0C905690384BA65788C26BF58097D6F4A54C2F257BCA0E0908D3D`；H-build-info sourceTreeClean=true。
- H 自测 **1805/1805** 全部通过（新断言 PASS）。Debug 比 H 多1为既有 Debug-only 差异。探针/ native 二进制未改。

## 3. 数据保护/边界
- r416 隔离 selftest `data`/`h-data` 已清理；保留 Debug/H 自测日志、publish/setup 输出、H-build-info、artifacts-sha256、manifest（6 文件）；无残留；真实 APPDATA 最新写入仍 2026-12-30 17:55。
- **边界**：仅新增 stats 诊断字段；未改变 raw-exact 匹配/容量/native 桥；`skipped_samples` 每类最多3条且预览≤80字符（原始字节数另记），不是全量样例；未对真实大项目跑 CLI map 生成（仅自测夹具）；未启动游戏/未注入/未做作弊 UI 验收；多行/CRLF/超长本身仍被跳过（未实现受控规范化匹配）。
- 未push（领先3，下一节点Round325）。
