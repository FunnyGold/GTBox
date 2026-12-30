# Round229–230 证据：1.88.98 修复空 map 启动 fail-closed 缺口 + PowerShell 7 构建/发布/安装/真机复测

日期：2026-12-31 00:1x–01:3x；产品版本 **1.88.98**；产品构建提交 `9637bb95469ebde68bd5a731435d9faf39fe5665`；H 安装 `1.88.98+9637bb95469ebde68bd5a731435d9faf39fe5665`；审计 `r324-t5c-map-empty-fix`。

## 1. 修复（注入主线 T5-C）
- `src/GTBox.Core/Engines/GodotNativeSession.cs`：新增 `StartupMapFileProblem(string path)`：缺失→`map file not found`；原始字节读取，>256KiB→`map file too large`；仅剥离 UTF-8 BOM `EF BB BF`；`new UTF8Encoding(false,true).GetString` 严格 UTF-8 解码（非法字节拒绝，>not 替换）；按 `\n` 分行、ASCII 空白 trim，忽略空行与 `#` 注释行；无映射行→`map file is empty or has no mappings`。`Run` 在桶/injector/DLL 检查之后、创建 state 目录/启动 injector 之前调用；失败返回 `ExitCode=2`、`Error=问题描述` 并写日志，不建 state、不启动 injector/目标、不伪造 clean。
- `src/GTBox.App/SelfTest.GodotNative.cs` + `SelfTest.cs`：新增自测（缺失/空/仅空白/仅注释/非法 UTF-8 `FF FE 0A` 拒绝；注释+有效行 `A=>乙` 通过）。源码提交 `017c120a`。
- 版本六文件（GTBox.App/Cli/Core 的 Version/FileVersion）、`publish.ps1` 默认版本、`dist/setup_pkg/GTBox.iss` AppVersion 同步 1.88.98；`docs/release-notes-1.88.98.md` 新增、README release-notes 链接更新。
- 工作区既有 `SelfTest.Residue.cs` 一行文案（`\0`→`U+0000`）单独保留提交 `2681b640`。

## 2. PowerShell 7 兼容修复（构建工具，非产品运行时）
- 用户安装 PowerShell **7.7.1** 后实际使用 `pwsh -NoProfile -ExecutionPolicy Bypass -File` 执行 `publish.ps1`。首次失败：`publish.ps1` 中 `& git rev-parse --verify HEAD^{commit} | Select-Object -First 1` 在 pwsh 7 下提前截断管道，`$LASTEXITCODE` 为空（`$null -ne 0` 为真），报“无法取得合法 HEAD 提交 SHA”，尽管输出 `017c120a…` 本身是合法 40 位 SHA。
- 修复提交 `9637bb95`：`publish.ps1` 与 `dist/setup_pkg/build_setup.ps1` 改为直接捕获 `& git ... rev-parse --verify 'HEAD^{commit}'` 后 `.Trim()`；不再用 `Select-Object -First 1` 截断。恢复两个文件的 UTF-8 BOM，保持原编码。
- 验证：PowerShell 7.7.1 下 `publish.ps1` **exit0**，`build_setup.ps1` **exit0**（`publish-1.88.98.log`、`setup-1.88.98.log`）；产物由干净 HEAD `9637bb95` 生成（build-info `sourceTreeClean=true`）。

## 3. 构建产物与 H 安装
- `dist/GTBox-1.88.98-Setup.exe` 100,573,370B SHA-256 `D6234148A0B5846BC1B01FC3B260B418239F29D6413D3EDBBA6526A8B4302A50`；`dist/GTBox-1.88.98-win-x64.zip` 112,792,419B SHA-256 `ADAA3C6576A8763739D02D64113BE8B5CC727FEA7A00202C1A97A11349DA06B1`；目录 `GTBox.exe` 74,696,072B `0996629F…700B5B`、`gtbox-cli.exe` 76,552,105B `C3286C50…DA40FD`。
- H 静默安装（`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=H:\Game\Other\GTBox`）**exit0**；H `GTBox.exe`/`gtbox-cli.exe` ProductVersion 均 `1.88.98+9637bb95469ebde68bd5a731435d9faf39fe5665`；`build-info.json` version 1.88.98/sourceCommit `9637bb95…`/sourceTreeClean true；`g1\x64\gtbox_g1_bootstrap.dll` 4,473,344B、`own-locale\x64\gtbox_locale_hook.dll` 4,507,648B 存在。
- E 镜像 dist 保留最近 5 版 **1.88.94–1.88.98**（复制 Setup/zip/目录并核对 SHA-256 一致；移除 1.88.93 的 Setup/zip/目录）。

## 4. 自测门禁
- Debug 自测（隔离 `GTBOX_DATA_DIR=r324.../selftest-debug-data`）：**1798/1798 全部通过**，exit0；新断言 `[PASS] Godot 原生桥启动 map 预检：… — missing=map file not found empty=map file is empty or has no mappings blank=… comments=… invalid=map file unreadable: Unable to translate bytes [FF] … valid=ok`；日志 `selftest-debug2.log`。首次默认数据目录运行因无关“术语表：按术语表重译只动命中的条目”失败 1 条（且当时 map 夹具 `FF FE` 被 .NET 当 UTF-16 BOM，已改严格字节解码并改用隔离数据目录重跑）；隔离数据重跑全部通过，两次均无 map 断言失败。
- H 1.88.98 自测（隔离 `GTBOX_DATA_DIR=r324.../h-selftest-data`）：**1797/1797 全部通过**，exit0；日志 `h-selftest.log` 与 `h-selftest-data/logs/selftest-20261231-013145.log`；新断言 pass。

## 5. H 1.88.98 真机复测：空 / 仅注释 / 缺失 map（隔离副本；启动前拒绝）
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 复制到 `map-tests/work/game`（exe SHA-256 `5ad34bcf…0d723`、pck `37247eb0…9c1c3` 与原样本一致）；`%APPDATA%\Godot` 完整快照到 `map-tests/appdata-snapshot`（121 文件 / 11,631,859B，快照与基线同哈希）。
- 命令模板：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <map-tests下对应文件> --state-dir <work/state-{case}> --observe-ms 1000 --ready-timeout-ms 5000 --stop-timeout-ms 5000`。
- 实测：
  - `empty.map`（0B）→ **exit2**；输出 `映射文件不可用：map file is empty or has no mappings：…\empty.map`、`state_dir=`；`state-empty` 未创建；`run-empty.out.txt`。
  - `comments.map`（38B，仅 `#` 注释/空白）→ **exit2**；同样 `map file is empty or has no mappings`；`state-comments` 未创建；`run-comments.out.txt`。
  - `absent.map`（不存在）→ **exit2**；`映射文件不可用：map file not found：…\absent.map`；`state-missing` 未创建；`run-missing.out.txt`。
- 三例均无 injector/目标进程启动（`procs=none`）；未创建 state、未触碰游戏、未写入 APPDATA；修复后空/仅注释/缺失均在建 state/启动 injector 前 fail-closed，未伪造 clean。
- 数据保护：运行后 `%APPDATA%\Godot` 与基线整树一致（`appdata-after-run.json`）；仍先整体从快照还原，再对还原后整树逐文件 size+SHA-256 比对 **`userRestoredSame=true`**（121 文件；`appdata-restored.json`）；原样本 exe/pck 哈希未变；残留进程 0；仅在以上条件满足后清理 `map-tests/work` 与 `appdata-snapshot`（均不存在），审计目录保留 `empty.map`/`comments.map`/三份输出/三份哈希表。

## 6. 边界与未完成
- 本轮仅修复并验证 `--run` 启动前路径；native 实验二进制未重编；有效 map 的完整真机运行未在本轮重跑（由 H/Debug 自测 valid 通过和 1.88.97 及以前成功运行支撑，非本轮新真机证据）。
- 运行中热更新空表拒绝仅源码核对（未真机）；`--run-project` 的 map_empty 路径未重新真机；坏 map 其余类别（重复 key/超容量/过长/缺分隔/控制符/`=>`/`#`/非法 UTF-8[其它]）、强杀 A/B/C、极小 `--ready-timeout-ms`/`--stop-timeout-ms`、`hooks_skipped` 仍未执行；T5-C 负向全矩阵未完成。
- 非作弊 UI 验收；未启动游戏进行作弊/译文验证。
- 本轮非推送节点：未 push、未 Release、未 tag、未签名；下一推送节点 **Round235**。
