# Round322 证据：1.89.11 `selected[].raw_preserved` 诊断标记 + `--run-project` 用法提示补全

日期：2026-12-31；轮次：Round322；产品/H **1.89.11**（源码 `daebe881a6ace203e2ce6f5ce102aac075a2ebdd`）；T5-D 2.1 诊断可见性 + CLI 用法提示（纯离线自测/H CLI 验证；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r423-t5d-preserve-raw-selected-18911`。

## 1. 变更（源码提交 `daebe881`）
- `GodotNativeMap`：stats 的 `selected[]` 每项新增 `"raw_preserved": true|false`。OFF 全部 false；ON 标记经 raw original 分组并经线缆/冲突检查后入选 map 的条目（与既有 `raw_preserved_eligible_keys`/`raw_preserved_selected_keys` 一致）。不改变 map 文本、raw-exact 匹配、线缆限制或默认 OFF 行为。
- `GodotNativeCommand`：`--run-project` 专用错误用法提示第二行补 `[--preserve-raw-keys]`（主 `--help` 此前已有）；不影响参数解析。
- `SelfTest.GodotNativeMap`：夹具 ON selected 恰 5 条、其中 `raw_preserved=true` 恰 3 条（`FullＡ`/`Skipping…`/`Start `），`Start`/`Ok` 为 false；OFF selected 全 false。断言名保持，detail 增加 `rawSelectedFlags`。
- 版本六文件升 **1.89.11**；`docs/release-notes-1.89.11.md`；README 发布说明链接更新。

## 2. 构建/自测/发布（`r423`）
- Debug 构建 0 错误；Debug 自测 **1807/1807**（PASS：`off_entries=2 on_entries=5 on_lines=5 rawPreservedEligible=3 rawSelectedFlags=True`）。
- `publish.ps1 -Version 1.89.11` exit0，commit `daebe881a6ace203e2ce6f5ce102aac075a2ebdd`，sourceTreeClean=true；zip `dist\\GTBox-1.89.11-win-x64.zip` **112,977,759B** SHA `D47779D7E922F16B9AAA7A08032DCB039AB65E37DC22EAD4B56BE9BA323F0B0C`。
- `build_setup.ps1` exit0；`dist\\GTBox-1.89.11-Setup.exe` **100,654,879B** SHA `DDE8D26C7BA6D942A0396B9F407203250C7BC95ED2DC0F25297BFCCC60DC73A8`。
- H 静默安装 exit0：`GTBox.exe` 74,704,870B SHA `AC35769C86075BFB7D6393DE951230652B9D99AB9D1D2BF1DA14380F3AB7EB82`、`gtbox-cli.exe` 76,558,761B SHA `E05859B89DF29669EF3326CE170346E3628A939FB25DC765D919CCD5820AC0AF`，均 **`1.89.11+daebe881a6ace203e2ce6f5ce102aac075a2ebdd`**。
- H 自测 **1806/1806**（新断言 PASS）；r423 归档 publish/setup 输出、`selftest-debug-1807.log`、`selftest-h-1806.log`、`H-build-info.json`、`artifacts-sha256.txt`、manifest（16 文件）；data/h-data 清理。

## 3. H CLI 验证（`r423/hcheck`，不启动游戏）
- 输入沿用受控项目副本（983段，r422 inputs）+ r412 run5 capture。
- `godotnative --map --preserve-raw-keys`：map **25 条**、eligible 676、`raw_preserved_selected_flags_true` 8、所有 selected 均含 `raw_preserved`；8 条 true 键为 `…`、`It’s your address…`、`(Of course. The second I sit down…)`、`(Please, please… don’t make me…)`、`(…Okay. She has a point.)` 及 3 条 `[color=#382f83](…)` BBCode 变体；ON map 与 1.89.10 的 r421 fixture-on.map **逐字节一致**。
- 默认 OFF：map 17 条、eligible 636、flags true=0（17 条全 false）；OFF map 与 1.89.10 r421 fixture-off.map **逐字节一致**。
- `godotnative --run-project --game <存在exe> --injector a --dll b`（缺 project/out-dir）exit1，专用用法提示输出包含 `[--preserve-raw-keys]`（已保存 `run-project-missing-project.txt`）；全局帮助也保留该选项说明。

## 4. 边界与保护
- 本轮未启动游戏/未注入；只做自测与离线 CLI 验证；H 版 native 二进制未改（injector/DLL/探针哈希保持）。
- 真实 APPDATA 未触碰（最新写入仍 2026-12-30 17:55）；无残留进程；r423 manifest 16 文件；未 push（领先约11，下一节点 Round325）。
