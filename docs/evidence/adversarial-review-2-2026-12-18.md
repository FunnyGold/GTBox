# GTBox 第二轮对抗复核（1.85.24 修复验证，只读）

- 对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `e08c46c`（1.85.24），复核区间 `4e30edf..e08c46c` 对第一轮 H1/M4/M1/M2/M3 与恢复完整性的修复。
- 方式：只读静态复核；未构建、未运行、未执行 GUI/安装器/脚本。行号以实际读到的 `e08c46c` 文件为准。
- 工作区状态：`git status` 显示仅有 `tools/update-ui-interaction-test.ps1`、`docs/evidence/update-ui-interaction-result.md` 被另一代理修改，及一个未跟踪的 `docs/evidence/update-restore-runtime-e2e-1.85.24-.../` 目录；`src/` 无未提交改动，与 `e08c46c` 一致。
- **总体结论**：第一轮的 High（H1）与 Medium（M1–M4）**修复成立，未发现新的 High 或 Medium 缺陷**；只在恢复/备份策略与测试模式继承上发现 5 条 Low 残留（均为确定的行为边界，不是回退或绕过）。

---

## High

无。

## Medium

无。

## Low

### L1. 恢复前置条件新增“当前 `gtbox-cli.exe` 必须存在”，CLI 目标缺失时连完整备份也无法用来恢复（确定）

**位置**：`src/GTBox.App/UpdateService.cs:617-619`（新加第 618 行 `if not exist "%APP%\gtbox-cli.exe" goto app_missing`；`:723-727` 的 `FAIL_APP_MISSING` 改为走 `relaunch_current`）。

**触发**：安装目录的 `gtbox-cli.exe` 被误删/被杀软隔离/上次半失败安装只留下 GTBox.exe；`data\pre-update-*` 中仍有包含两份 EXE 的完整有效备份（`TryValidateBackup` 通过）。用户点“恢复上次版本”→ 恢复脚本在等待进程退出前就以 `FAIL_APP_MISSING` 退出、两文件都不动。

**后果**：恢复本应是“缺文件”的修复通道，现在反而因缺 CLI 而拒绝；备份里明明有可用的 CLI 和 GUI，却必须手动复制。1.85.23 只要求 `GTBox.exe` 存在；此属修复“成对”时新增的严格化回归，影响面较窄（GUI 自己在运行时 GUI 目标必然存在，只有 CLI 目标可能缺）。

**最小修复**：只要求 `%APP%\GTBox.exe` 存在；对 CLI 目标先记录 `HAD_CURRENT_CLI=0/1`，缺失时跳过“备份当前 CLI / 校验当前 CLI 副本”，替换后仍做目标哈希校验；回滚时若 `HAD_CURRENT_CLI=0` 则 `del` 掉新放入的 CLI（回到“原本缺失”），而不是要求它预先存在。若不改逻辑，至少 `:app_missing` 文案明确说明“缺 gtbox-cli.exe”。

**确定性**：确定（脚本逻辑）。

### L2. 缺少任一 EXE 时 `BackupBeforeUpdate` 静默跳过备份、升级照常进行，用户事后才发现没有恢复点（确定）

**位置**：`src/GTBox.App/UpdateService.cs:110-119`（缺 `gtbox-cli.exe` 直接 `return null`，仅 `Log.Warn`）、`:135-151`（复制缺失同样整体回滚目录）；调用方 `RunInstaller`（`UpdateService.cs:332` 的 `BackupBeforeUpdate();`）**不检查返回值**，pending/UI 也不提示“本次没有备份”。

**触发**：安装目录缺 CLI（或备份复制瞬时失败）时执行更新。

**后果**：升级照常进行；若新版本安装失败或运行异常，更新页“恢复上次版本”按钮因无有效备份而不可用，用户没有任何应用内回退手段（升级前只有日志里一行警告）。旧行为在缺 CLI 时至少还会备份 `GTBox.exe`。

**最小修复**：把“本次备份是否成功/为什么不能恢复”写进 pending/报告（例如 `PendingUpdate.BackupAvailable` + `BackupSkipReason`），升级后仍在更新页明确提示；或在缺 CLI 时仍备份现有 `GTBox.exe` 为“仅作证据、不可自动化恢复”并说明。

**确定性**：确定。

### L3. `PruneOldBackups` 只删校验通过的超额备份，校验失败的备份目录永不清理；且每次更新开始对所有有效备份做全量 SHA-256（体感可接受）（确定）

**位置**：`src/GTBox.App/UpdateService.cs:203-224`（第 207 行 `if (!TryValidateBackup(d, out _, out _)) continue;` 在 `validSeen++` 之前；无效目录既不计名额也不删除）、`:113` 起 `BackupBeforeUpdate` → `:169` 调 `PruneOldBackups`。

**触发**：更新中途崩溃/备份被截断/用户改动，留下带 `manifest.json` 的损坏 `pre-update-*` 目录。之后每次更新都不会清它；有效备份始终正确保留 3 份（M1 目标已达成），但坏目录持续累积（每份含两个 EXE 副本）。

**后果**：长期磁盘占用增长；不影响有效备份与恢复正确性。另：每次 `RunInstaller` 的轮转都会对所有有效备份（最多新 1 + 旧 3）逐个完整哈希两个 EXE，属一次性成本（典型几十 MB 级，可接受，未发现超时风险）。`GetRestoreStatusText`/`FindLatestValidBackup` 的 UI 线程同步哈希（第一轮 L3）仍未变。

**最小修复**：对校验失败且 `LastWriteTime` 超过保留期（如 7 天/30 天）的备份目录做清理，或重命名为 `pre-update-invalid-*` 不参与恢复候选；保留期要大于可能仍需要手工取证的窗口。性能可缓存 `(path,size,mtime)`→哈希结果。

**确定性**：确定。

### L4. `IsUsableUpdate` 对绿色版校验的是不用的 `info.Url`，真正打开的 `info.PageUrl` 反而没有协议校验（确定）

**位置**：`src/GTBox.App/MainViewModel.Update.cs:302-312`（先校验 `IsAllowedDownloadUri(info.Url)`，`installed=false` 即返回 true；`UpdateChecker.IsAllowedDownloadUri` 仅 HTTPS/回环，`UpdateChecker.cs:137-143`）、`:512` 与 `:547`（绿色版调用 `OpenReleasePage(info.PageUrl)`）、`UpdateService.cs:1335-1338`（`OpenReleasePage` 直接 `Process.Start(UseShellExecute)`，只对空值回落默认 URL，无协议白名单）。

**触发**：
- (a) 绿色版 + 自定义 HTTP 清单源（用户已确认“仅继续检查清单”）：清单里 `url` 为 `http://…Setup.exe` → 被判“发现新版但不可下载”。绿色版从不下载 `url`，本来只打开发布页；1.85.23 下该流程可正常打开页面。
- (b) 任意清单（含用户确认过的 HTTP 源）`page` 字段为 `file://…`、自定义协议或脚本协议 → 只要 `url` 合法（HTTPS），`SetAvailableUpdate` 即判可用；用户确认后 `ShellExecute` 打开它。

**后果**：(a) 是绿色版 HTTP 源的功能收窄（与“仅继续检查清单”的文案略不一致）；(b) 对默认 GitHub HTTPS 源不构成额外提权（能改清单者本就能改 URL+哈希），但对用户已确认不安全的 HTTP 源，`page` 是未经校验就交给 ShellExecute 的入口。

**最小修复**：绿色版可用性只校验 `PageUrl`（允许 https，空值回落默认 GitHub；显式拒绝其他协议），安装版校验 `Url`；若希望安装版同样要求 `Url` 合法，可在绿色版文案中说明“发布页地址不受支持”。`OpenReleasePage` 内加 `Uri.TryCreate` 且 scheme 仅 https/http（或固定默认）的兜底。

**确定性**：确定（代码路径）；(b) 的实际威胁取决于清单源信任级别，不是本轮新增。

### L5. 测试模式门槛已阻止“只继承覆盖目录”的分裂，但测试模式本身会沿更新/恢复脚本的子进程链被继承，测试启动的 GTBox 重启后仍是测试模式（机制确定；仅测试用法下出现）

**位置**：`src/GTBox.App/UpdateRunLock.cs:89-152`（先读 `GTBOX_TEST_UPDATE_LOCK_DIR`，再要求 `GTBOX_TEST_MODE` 精确为 `"1"`；路径校验排除了分隔符，对普通绝对路径有效）、`:67-82`；子进程链：`UpdateService.cs:394-408`（wscript 设进程级环境变量）→ `cmd` → `Setup /VERYSILENT` → 安装后 `start "" "%APP%\GTBox.exe"`（`UpdateService.cs:528` 等，安装失败分支 `:537`）；恢复脚本 `:811-814` 的 `start`。

**触发**：自动化/隔离 UI 测试用 `GTBOX_TEST_MODE=1` + `GTBOX_TEST_UPDATE_LOCK_DIR=<隔离目录>` 启动被测 GTBox（`tools/update-ui-interaction-test.ps1:1077` 即如此）。该进程若跑了一次真实更新/恢复，脚本拉起的重启主程序及安装器子进程都继承两个变量；此后被测 GTBox 一直处于测试模式、使用隔离锁目录。如果同一用户随后再从 Explorer/未设这两个变量的脚本启动 GTBox，两者不共享锁。

**后果**：只在“测试启动的进程”与“正常启动的进程”并存时分裂锁；生产路径（未显式设 `GTBOX_TEST_MODE=1`）不会触发，第一轮 M2 的生产风险已消除。测试脚本自行保证串行/清理即可。

**最小修复**：更新/恢复脚本在 `start` 新主程序与启动安装器前 `set "GTBOX_TEST_MODE="`、`set "GTBOX_TEST_UPDATE_LOCK_DIR="`（或仅当变量由测试注入时显式传入，默认剥离），避免测试模式跨“真实安装后重启”延续；测试脚本结束时确认子进程已退出。

**确定性**：机制确定；是否成为问题取决于测试编排。

---

## 逐项复核结论（对应 lead 的关注点）

### H1 修复（`Stores.cs` / `ProjectSaveQueue.cs`）—— 成立，未发现新的误回退/误冲突
- 只读 `Load`/`LoadExactVersion` 不再调用 `ClearProjectLeases`（`Stores.cs:257-268`；清空只剩 `Delete`/`RestoreBackup` 两处，`Stores.cs:755/767`），第一轮的根因链（库页统计 worker、`LaunchLastHost`、`NativeHostWindow` 的 `Load` 清掉编辑对象租约）被切断；旧 `SelfTest`/新增 H1 回归用例覆盖“队列保存 → 多次只读 Load → 再保存”。
- `ProjectSnapshot.LiveProject` 回写（`ProjectSaveQueue.cs:36/63/265-269`）与 `TrySyncLiveBaseline`（`Stores.cs:213-235`）的准入条件核对：
  - **旧快照晚到**：若更晚的写入已提交，`project.Revision != snapshot.Revision` 或 `snapshot.LeaseSeq < state.LastSeq` 至少一项失败 → 跳过；单 worker 顺序处理时，先到的旧快照先写，后到的快照经 `sameAsOwn` 递增序号继续写，不会回退。
  - **同对象连续入队/合并**：快照只在捕获时带 `Revision`；同一批第二个快照被 worker 写出后，因 `project.Revision` 已被第一份回写推进而跳过回写——但租约表仍记录最新 `(hash, revision, LastSeq)`，下一次 `Enqueue` 走 `sameAsOwn` 可成功；下一次回写时 `project.Revision == snapshot.Revision` 会重新对齐。期间只读 `Load` 不再清租约，因此不会因此产生误冲突。
  - **并发同步 `Save` 抢先**：`Save` 在 `CommitLease` 之后才在 `lock(project)` 内写 `project.Revision`；窗口期内 `TrySyncLiveBaseline` 的租约校验（`state.Revision != revision` 或 `seq < LastSeq`）会失败；窗口期后 `project.Revision` 不等 → 跳过。反向（TrySync 先拿 `project` 锁）也安全，因为同步 Save 随后写入自己的更新值。
  - **锁顺序**：仅存在 `lock(project) → lock(LeaseGate)`（TrySync）与 `lock(LeaseGate)` 单独持有；`Save` 的 `lock(project)` 块内不再取 `LeaseGate`，未见反向顺序，未发现死锁。`Capture` 无锁读取 `Revision/BaselineHash/BaselineRevision` 与回写并发时，因回写按 `BaselineHash → BaselineRevision → Revision` 顺序且引用/long 原子，最多得到“新基线+旧 Revision”的组合，该组合在 Guard 里仍成立（`sameAsBaseline` 或 `sameAsOwn`），不会写坏数据。
  - **租约被清的唯一时机**是 `Delete`/`RestoreBackup` 这类真实版本切换与 `WriteOwnerId is null` 的新对象创建；前者之后旧对象保存被判冲突是期望行为，后者会给新对象新 GUID，不会命中旧租约。
- 结论：未发现仍可触发的旧快照回退、同对象误冲突或线程竞态回退。

### M4 修复（`RestoreBackup` 歧义）—— 成立
- `Stores.cs:694-731`：`which is null` 才取最新；空白直接拒绝；先按完整文件名精确取，再做前缀匹配并要求唯一，多个候选返回失败且不写盘、不备份（校验发生在 `BackupBeforeSave` 之前）。CLI 对 `最新/latest/true` 的映射保持不变。
- 残留（Low）：精确与前缀均用 `StringComparison.Ordinal`，Windows 文件名大小写不敏感；用户大小写写错时精确匹配落空、前缀匹配也可能落空 → 报“没找到”。不属误恢复，仅为可用性。可改 `OrdinalIgnoreCase`。

### M1 修复（`UpdateService.cs` 备份轮转/预检）—— 成立
- `TryValidateBackup` 现在同时要求 `bin/GTBox.exe` 与 `bin/gtbox-cli.exe`（`:249-270`）；`PruneOldBackups` 只给 `TryValidateBackup` 通过的目录 `validSeen++`，坏备份不再挤掉唯一有效备份，也不会被误删（`:203-224`）。`protectedDir` 判断仍在。
- `BackupBeforeUpdate` 在创建目录前预检两份 EXE 均存在（`:110-119`），复制中途缺任一文件会抛错并删半成品目录；manifest 必然成对。
- 残留见 L2（缺文件时静默无备份）与 L3（坏备份永不清理、全量哈希成本）。

### 恢复完整性 / 事务脚本（`BuildRestoreScript`）—— 逻辑正确，未发现新的错误成功或残留状态
- 生成器强制两份 EXE 都在 manifest 中、哈希 64 位十六进制、`Size >= 0`（`:583-594`）；脚本只使用固定文件名 `GTBox.exe`/`gtbox-cli.exe` 与清单哈希，无路径/引号注入面。
- 流程顺序：目标与源存在性 → `certutil` 源哈希 → 等待 GTBox 退出 → 源复制到 `.gtbox-restore` 并校验大小（`for %%I ... %%~zI`）与哈希 → 当前目标复制到 `.gtbox-current` 并以 `fc /B` 逐字节确认 → 依次 `move` GUI、CLI 并记录 `REPLACED_*` → 目标大小+哈希校验 → 写 `OK v…`、清临时文件、重启。
- 失败分支核对：`stage_fail/stage_verify_fail/current_backup_fail` 都在替换前发生，只删临时副本、写对应 `FAIL_*`、重启当前版本；`replace_fail` 与 `verify_fail` 进入 `:rollback`，只对 `REPLACED_*=1` 的文件做“从 `.gtbox-current` 复制→`fc` 校验→最多 3 次重试”，两文件都未替换时直接 `ROLLBACK_FAILED=0` 走 `rollback_done` 写 `FAIL_REPLACE` 并清理；回滚成功写回原 `FAIL_CODE`（`FAIL_REPLACE`/`FAIL_VERIFY`）并清 `.gtbox-restore/.gtbox-current`；回滚失败写 `FAIL_ROLLBACK`、删 `.gtbox-restore`、**保留 `.gtbox-current`** 作取证，不写 OK、不误报恢复成功。每个标签块都有 `goto`/`exit`，没有贯穿落空；`DisableDelayedExpansion` 下 `%VAR%` 均在执行行求值，标签循环内的 `ROLLBACK_TRY` 无括号块提前展开问题。
- 只发现一个边界：`:app_missing` 新增对当前 CLI 的强制要求（L1）；以及脚本不等待 CLI 退出（注释已说明，CLI 占用时走 `replace_fail` 回滚，新增测试 `tools/update-restore-transaction-test.ps1` 用真实 cmd 执行 + 占用 CLI 场景验证了回滚——属真实验证而非纯文本断言）。

### M2 修复（`UpdateRunLock.cs` 测试模式门槛）—— 成立
- `TryResolveOverrideDirectory`（`:89-152`）：先读覆盖变量，空白即不启用；再要求 `GTBOX_TEST_MODE` 精确等于 `"1"`；然后要求绝对路径、`GetFullPath`、并排除目录分隔符后的非法文件名字符（冒号/通配符等）。旧变量名 `GTBOX_UPDATE_LOCK_DIR` 不再读取（自测覆盖）。
- 未开启测试模式时即使继承 `GTBOX_TEST_UPDATE_LOCK_DIR` 也回落 `%LOCALAPPDATA%\GTBox`，第一轮“普通环境变量静默分裂全局锁”的生产风险消除；调用方无需改动（`ResolveLockPath`/`IsBusy`/`TryAcquire` 都走 `GlobalLockDirectory`）。
- 残留：测试模式及其子进程链继承见 L5；`Path.GetInvalidFileNameChars()` 已正确排除 `\`、`/`（上一轮工作区版本曾把所有含分隔符的路径判非法，本提交已修正，未带入）。

### M3 修复（`MainViewModel.Update.cs` / `UpdateChecker.cs`）—— 成立
- 手动检查 HTTP 源：确认文案改为“仅继续检查清单”（`InsecureFeedCheckNotice`，`:159-161/174-186`），`allowInsecureHttp=true` 只传给清单检查；检查到新版后先 `IsUsableUpdate`：安装包地址非 HTTPS/回环（或安装版缺有效 SHA/超限）→ `ShowUpdateUnavailable` 写同一原因到状态/阶段/可用性文本、禁用“立即更新”、不进“点确定下载并升级”确认框（`:420-435`），手动检查另给 `Ui.Info` 列出清单源/安装包地址；`PromptUpdateAsync`、`InstallAvailableUpdateAsync`、`DownloadAndInstallAsync` 各入口都再次复核（`:483-491`、`:525-539`、`:567-577`）。HTTP 清单 + HTTPS 安装包现在可以正常走完确认→下载→校验；HTTP 安装包不再出现“确认继续后又必然失败”的自相矛盾。
- `UpdateChecker.cs` 本提交仅改注释，`IsAllowedDownloadUri`/`DownloadAsync` 行为未变（仍强制 HTTPS/回环，逐跳重定向校验保持原样），M3 不引入下载侧放宽。
- 残留：绿色版校验字段与实际打开字段错位见 L4；`SetAvailableUpdate` 仍保留 `deferred` 文案，但当 `info` 不可用时显示“发现新版但不可下载：原因”，与“暂无可用更新”不再混用。

### 其他顺手核对
- `UpdateService.cs` 的备份/恢复路径仍全部经环境变量传递、脚本纯 ASCII；新增 `for %%I ... %%~zI` 的大小校验与 `fc /B` 不引入 `%APP%` 注入面（`APP` 来自 VBS 写入的进程环境；Windows 路径不含 `"`）。
- 上一轮报告的低风险项（L1 旧 `restore-result.txt` 残留展示、L2 等待降级 PID 复用、L3 UI 线程同步哈希、L4 规范哈希对数字写法敏感）在本次 1.85.24 中未改动，仍然存在，不重复展开。
- 未构建/未运行，因此对本轮未审的自测断言与新增 E2E 结果未做实测复现；以上“确定”均为静态代码路径判断。
