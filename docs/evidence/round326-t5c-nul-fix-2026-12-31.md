# Round232 证据：1.88.99 修复 NUL 截断缺口——坏 map 完整校验前移到 C# 启动前；H 1.88.99 15 例全部 exit2

日期：2026-12-31 01:5x–02:1x；轮次：Round232；产品 **1.88.99**，构建提交 `ffc942eece8b7a7a38f9059801d101472daf9d3f`；H 安装 `1.88.99+ffc942eece8b7a7a38f9059801d101472daf9d3f`；审计 `r326-t5c-nul-fix`。

## 1. 修复（T5-C，修复 Round231 真机 NUL 缺口）
- `src/GTBox.Core/Engines/GodotNativeSession.cs` `StartupMapFileProblem`：在既有严格 UTF-8/大小/BOM 基础上，完整前移 map 校验：
  - 解码后逐字符拒绝控制字符（NUL/TAB/孤立 CR/其余 C0 与 DEL；仅允许 LF 与 CRLF 行结束）；
  - 按行 trim ASCII 空格；空行与不含 `=>` 的纯 `#` 注释忽略；以 `#` 开头且含 `=>` → `map key starts with #`；缺 `=>` → `map line missing =>`；第二个 `=>` → `map line contains nested =>`；空 from/to → `map line has empty from or to`；
  - UTF-8 字节数 from>127 / to>255；超过 64 条；重复 from key（Ordinal）均拒绝；最后要求至少 1 条映射（空/仅注释 → empty or no mappings）。
  - 所有失败在创建 state/启动 injector 之前返回 `ExitCode=2`、不建 state、不启动 injector/目标、不伪造 clean。
- `SelfTest.GodotNative.cs`：新增第 2 条聚合断言覆盖 duplicate、nested `=>`、`#tag=>标签`、65 条、from128、to256、缺分隔、TAB、NUL、空 to、空 from 拒绝及 CRLF 合法行通过；原第 1 条保留。
- 版本六文件、`publish.ps1`、`GTBox.iss` 升 1.88.99；新增 `docs/release-notes-1.88.99.md` 并更新 README 链接。

## 2. 构建与 H 安装
- PowerShell 7.7.1：`publish.ps1` exit0、`build_setup.ps1` exit0；产物 `GTBox-1.88.99-Setup.exe` 100,567,238B SHA-256 `012397C591B5D162098D7147F0DF16E100596BC9AA2C9393CD5EA0312056FC43`；`GTBox-1.88.99-win-x64.zip` 112,798,602B SHA-256 `C4010CE016647A9D740A70A738E2DDEF4DADE733A04DA4D6D76E9877B9E57988`；build-info sourceCommit `ffc942ee…`/sourceTreeClean=true。
- H 静默安装 exit0；GTBox/CLI ProductVersion 均 `1.88.99+ffc942eece8b7a7a38f9059801d101472daf9d3f`。E dist 保留最近 5 版 **1.88.95–1.88.99**（复制并核对 Setup/zip SHA-256 一致；移除 1.88.94）。

## 3. 自测
- Debug（隔离 `GTBOX_DATA_DIR=r326…/selftest-debug-data`）：**1799/1799 全部通过**、exit0；新断言 PASS（`duplicate=duplicate map key`、`nested=map line contains nested =>`、`hash=map key starts with #`、`many=map has more than 64 entries`、`fromLong=map from too long`、`toLong=map to too long`、`noSep=map line missing =>`、`tab=map file contains control character`、`nul=map file contains control character`、`emptyTo/emptyFrom=map line has empty from or to`、`crlf=ok`）；日志 `selftest-debug.log`。
- H 1.88.99（隔离 `GTBOX_DATA_DIR=r326…/h-selftest-data`）：**1798/1798 全部通过**、exit0；`h-selftest.log` 与 `h-selftest-data/logs/selftest-20261231-020514.log`；两条 map 断言 PASS。

## 4. H 1.88.99 矩阵复测 15 例（Justan 隔离副本；全部启动前 exit2）
- 设置：`matrix-tests/work/game`（Justan exe+pck 与原样本哈希一致）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）；每例后整体还原并逐文件比对 `userRestoredSame=true`，结束后 `procs=none`、原样本未变才清理 work/快照；审计保留 `fixtures/`、`run-*.out.txt`、`result.json`、`appdata-before/restored.json`。
- 结果（全部 **cli_exit=2、state_dir_created=false、injector_started=false、target_running=false**）：
  - `empty`：`map file is empty or has no mappings`
  - `comments`（仅注释但含 TAB）：`map file contains control character`（仍 exit2；纯注释无控制符由 selftest 覆盖为 empty/no mappings）
  - `invalid_utf8`：`map file unreadable: Unable to translate bytes [FF] …`
  - `duplicate`：`duplicate map key`
  - `toomany65`：`map has more than 64 entries`
  - `from128`：`map from too long`
  - `to256`：`map to too long`
  - `nosep`：`map line missing =>`
  - `control_tab`：`map file contains control character`
  - **`control_nul`：`map file contains control character`（修复 Round231 NUL 截断缺口）**
  - `nested_arrow`：`map line contains nested =>`
  - `hash_key`：`map key starts with #`
  - `empty_to` / `empty_from`：`map line has empty from or to`
  - `missing`：`map file not found`
- 汇总：`all_exit2 True, any_state False, any_injector False, all_restored True`；15/15 无状态目录、无 injector、无目标、APPDATA 还原 `userRestoredSame=true`。

## 5. 边界
- 本轮仅修 C# `--run` 启动前校验；native 实验二进制未重编；`--run-project`/热更新的坏 map 行为未真机；有效 map 真机全流程本轮未复跑（Debug/H 自测 `valid=ok`、`crlf=ok` 覆盖）；强杀 A/B/C、极小超时/`hooks_skipped` 仍未执行；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；未 push（下一节点 Round235）、未 Release/tag/签名。
