# GTBox 1.88.98 发布说明（Round229–230，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**注入主线（T5-C 修复）**：`godotnative --run` 启动前 map 预检——缺失、空、仅空白、仅注释（0 条映射）或非法 UTF-8/过大的 `--map-file` 在创建 state 目录、启动 injector/目标之前即 fail-closed 返回 **exit 2**；修复 Round228 真机发现（0 字节 map 被接受并实际注入 0 映射、exit0 clean，不符合 T5-C 预期）。

## 变更（1.88.98）
- `src/GTBox.Core/Engines/GodotNativeSession.cs`：新增 `StartupMapFileProblem(string path)`——缺失返回 `map file not found`；读取原始字节（>256KiB 拒绝；仅剥离 UTF-8 BOM `EF BB BF`），严格 UTF-8 解码，按 `\n` 分行，ASCII 空白 trim 后忽略空行与 `#` 开头注释行；没有任何映射行返回 `map file is empty or has no mappings`；读取/编码异常返回 `map file unreadable: …`。`Run` 在桶与 injector/DLL 检查之后、创建 state 目录/启动 injector 之前调用，失败时记录日志并返回 `ExitCode=2`、`Error=问题描述`，不建 state、不启动 injector/目标、不伪造 clean。
- `src/GTBox.App/SelfTest.GodotNative.cs` + `SelfTest.cs`：新增启动 map 预检自测（缺失/空/仅空白/仅注释/非法 UTF-8 拒绝；注释+有效行通过）；保留文件 `SelfTest.Residue.cs` 既有 `\0`→`U+0000` 文案调整。
- 版本六文件 1.88.98（三 csproj 的 Version/FileVersion）；`publish.ps1` 默认版本与 `dist/setup_pkg/GTBox.iss` AppVersion 同步 1.88.98。

## 验证（截至源码提交前）
- Debug 自测：**1798/1798 全部通过**（隔离 `GTBOX_DATA_DIR`，日志 `gtbox-audit-20261224/r324-t5c-map-empty-fix/selftest-debug2.log`；新断言 `invalid=map file unreadable: … [FF] …`、`valid=ok`）。首次用默认数据目录曾出现无关“术语表：按术语表重译只动命中的条目”失败；隔离数据目录重跑后全部通过，两次均无新 map 断言失败（首次为测试夹具 `FF FE` 被 .NET 识别为 UTF-16 BOM，已改为严格字节解码并重测）。
- H 1.88.98 安装成功（`1.88.98+9637bb95469ebde68bd5a731435d9faf39fe5665`）；H 自测 **1797/1797** 全通过。H 1.88.98 隔离副本三例：`empty.map`/仅注释 `comments.map`/缺失 map 均 **exit2**、state 目录未建、injector/目标未启动；APPDATA 121 文件整树还原后 `userRestoredSame=true`、原样本未变、procs=none。详见 `docs/evidence/round324-t5c-empty-map-fix-2026-12-31.md`。
- PowerShell **7.7.1** 下 `publish.ps1`/`build_setup.ps1` 曾因 `Select-Object -First 1` 截断管道使 `$LASTEXITCODE` 为空误判；已改为直接捕获并 Trim（工具提交 `9637bb95`），pwsh 7.7.1 构建/安装包 exit0；E dist 保留 1.88.94–1.88.98。

## 边界
- 仅修复 C# `--run` 启动前路径；native 实验二进制未重编；运行中热更新空表“拒绝并保留旧表”仍只有源码核对（未真机）；`--run-project` 的 map_empty 路径未重新真机；坏 map 其余类别、强杀 A/B/C、极小超时/`hooks_skipped` 仍未执行，不视为 T5-C 负向全矩阵完成。
- 仅本地构建/安装/验证；未 push、未 Release、未 tag、未签名。
