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
- 发布：`publish.ps1 -Version 1.89.9` exit0，commit `c8bba427cfeac63f032a58b3689bc48486bc9c6b`（sourceTreeClean=True）；zip `dist\GTBox-1.89.9-win-x64.zip` **112,948,471B** SHA `3C41DEBB97CF68A5A893B028EE096095539994C0EE386DF857DA6FF917F5B6D3`；`build_setup.ps1` exit0，`dist\GTBox-1.89.9-Setup.exe` **100,641,957B** SHA `1BE2D3A22C5C894C1FBAB8A9E77C9B4B8CF68CE3FAAD3271F3D68D2D16EF1CC0`。
- H：静默安装 exit0，`1.89.9+c8bba427cfeac63f032a58b3689bc48486bc9c6b`；H 自测 **1805/1805**（新断言 PASS：normSamples=3 from128=1 to258=1 subset=True）；H GTBox.exe 74,703,460B SHA-256 `EE31C3A2245092A3371FCB91D0D7B8779BD1E2ABEBE1A5044345673F29364A38`，gtbox-cli.exe 76,557,218B SHA-256 `F38A67FC0FE0C905690384BA65788C26BF58097D6F4A54C2F257BCA0E0908D3D`，build-info sourceTreeClean=true。
- 纯离线 project→map 自测；**未启动游戏/未注入/未做作弊 UI 验收**；真实 APPDATA 未触碰、无残留。
- **边界**：仅 stats 诊断字段；每类最多 3 条/预览 ≤80 字符非全量；未对真实大项目跑 CLI map 生成；多行/CRLF/超长仍被跳过（未实现受控规范化匹配）。完整证据见 `docs/evidence/round416-t5d-skip-samples-1.89.9-2026-12-31.md`。

## 后续真实验证（Round317，2026-12-31）
- H1.89.9 `godotnative --map` 对三真实项目（Justan 975段/Mobhent 8849段/GoingFlat 23451段）离线 exit0：`skipped_samples` 输出真实超长/规范化/边空白样例（每类≤3条、预览≤80字符、原始utf8_bytes）；原始 project/capture 只读未改。详见 `docs/evidence/round417-t5d-skip-samples-real-1.89.9-2026-12-31.md`。

- 已随 Round325 从 E 镜像推送 GitHub main（`7a2e23d0..027a4a2b`，14提交；远端 main `027a4a2b…`）；1.89.9 首次上 GitHub；未 Release/tag/签名。
