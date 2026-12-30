# GTBox 1.88.99 发布说明（Round232，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**注入主线（T5-C 修复）**：把坏 map 完整校验前移到 `godotnative --run` 启动前，修复 Round231 真机发现的 NUL 截断注入缺口（`A<NUL>B=>C` 被 native `c_str()` 截断成 `A=>C` 并实际注入、exit0 clean）。所有坏 map 在创建 state 目录、启动 injector/目标之前 fail-closed 返回 **exit 2**。

## 变更（1.88.99）
- `src/GTBox.Core/Engines/GodotNativeSession.cs` `StartupMapFileProblem`：严格 UTF-8 解码后拒绝任何控制字符（NUL/TAB/孤立 CR/其他 C0 与 DEL；允许 LF 与 CRLF 行结束）；按行解析 `from=>to`：纯注释/空行忽略；以 `#` 开头且含 `=>` 视为非法 mapping key；缺 `=>`、嵌套/多个 `=>`、空 from/to、`#` 开头 key 拒绝；UTF-8 字节数 from>127 / to>255 拒绝；超过 64 条拒绝；重复 key（Ordinal）拒绝；最后要求至少 1 条映射。出错均在创建 state/启动 injector 前返回 `ExitCode=2`，不新建 state、不启动 injector/目标、不伪造 clean。
- `src/GTBox.App/SelfTest.GodotNative.cs`：新增第 2 条聚合断言覆盖 duplicate/nested `=>`/#key/65 条/from128/to256/缺分隔/TAB/NUL/空 from/空 to 拒绝，以及 CRLF 合法行通过（保留原第 1 条断言）。
- 版本六文件 1.88.99；`publish.ps1` 与 `GTBox.iss` 1.88.99。

## 验证（源码提交前）
- Debug 自测（隔离 `GTBOX_DATA_DIR`）：**1799/1799 全部通过**；日志 `gtbox-audit-20261224/r326-t5c-nul-fix/selftest-debug.log`；新断言 `nul=map file contains control character`、`crlf=ok`、`duplicate=duplicate map key`、`many=map has more than 64 entries` 等全部 PASS。
- H 1.88.99 安装成功（`1.88.99+ffc942eece8b7a7a38f9059801d101472daf9d3f`）；H 自测 **1798/1798** 全部通过；H 1.88.99 隔离副本 15 例（缺失/空/仅注释/非法UTF8/重复key/65行/from128/to256/缺分隔/TAB/NUL/嵌套`=>`/#key/空to/空from）全部 exit2、state 未建、无 injector/目标，每例 APPDATA 还原校验 `userRestoredSame=true`；详见 `docs/evidence/round326-t5c-nul-fix-2026-12-31.md`。E dist 1.88.95–1.88.99。

## 边界
- 仅 C# `--run` 启动前校验；native 实验二进制未重编；运行中热更新坏 map/空表未真机；强杀 A/B/C、极小超时/`hooks_skipped`、`--run-project map_empty` 仍未执行；有效 map 真机全流程未在本轮复跑（自测 CRLF/合法行通过）。不视为 T5-C 负向全矩阵完成。
- 仅本地构建/安装/验证；未 push、未 Release、未 tag、未签名。
