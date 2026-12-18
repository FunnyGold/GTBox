# GTBox 第三轮只读对抗复核（1.85.25–1.85.27 增量）

- 审查对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `ba1fc76`，工作区含 1.85.27 未提交改动；对比基线为 1.85.24 `e08c46c`，并按当前工作区代码核对。
- 审查方式：只读静态审查；未修改源码/脚本、未构建、未运行自测或 GUI、未安装/恢复、未触碰 H、未提交代码。新增文件仅本报告。
- 结论：**未发现 1.85.25–1.85.27 新引入的 High 或确定的新 Medium**。确认 1 条 **Medium 级遗留恢复数据丢失窗口**（不是本轮引入，F1 未覆盖）；另发现 4 条 Low，其中 L2“无备份告警”只落日志、未形成用户可见或有持久记录的提示，1.85.25 的 L2 修复不闭环。

## High

无。

## Medium

### M1. `RestoreBackup` 在写入成功前先备份轮转，写入失败会删掉用户选中的最旧备份（确定；旧有路径，本轮 F1 未覆盖）

**位置**：`src/GTBox.Core/Storage/Stores.cs:678-698`（`BackupBeforeSave`，尤其 691-696 的轮转删除）、`Stores.cs:797-798`（先 `BackupBeforeSave` 再 `WriteTextAtomic`）。

**触发**：项目已有 `KeepBackups`（5）份备份，用户选中/默认选中其中**最旧**一份；当前项目文件为只读，或被其他进程以 `FileShare.Read` 打开（允许读取拷贝、拒绝替换/删除）。

**实际顺序**：
1. `RestoreBackup` 读到备份内容并在内存中生成 `restoredJson`，校验通过。
2. `BackupBeforeSave` 先 `File.Copy` 当前文件生成第 6 份备份，再按排序 `Take(all.Count - 5)` **删除最旧一份——正是本次要恢复的源备份**。
3. `WriteTextAtomic` 的 `File.Replace` 因只读/共享冲突失败并清理 `.tmp`；`RestoreBackup` 返回 `false`，当前项目文件仍是原版本，恢复没有发生。
4. 选中的备份已从历史列表永久删除，内存中的 `restoredJson` 不会落盘；用户重试也无法再选中同一份备份。

**后果**：恢复失败不仅没有回退，还损失了唯一/最旧的历史备份；属于恢复路径的确定性数据丢失窗口。该顺序在 1.85.24 已存在，并非 1.85.25–1.85.27 引入；但 F1 只把 `NextRevision`/序列化校验/`TryReadProjectState` 移到备份前，未覆盖“备份已轮转、写盘失败”的后半段，故修复不完整。

**修复建议**：备份轮转延迟到 `WriteTextAtomic` 成功之后；或为本次选中的 `pick.path` 传入 `BackupBeforeSave` 的排除名单，任何情况下都不删除它。写入失败时应保留新备份和所有旧备份，不能先删后写。

## Low

### L1. L2 的“无备份告警”仍只有日志，用户升级后看不到、pending/报告也没有记录（确定；旧问题未闭环）

**位置**：`src/GTBox.App/UpdateService.cs:106-117`、`:352`；`BackupBeforeUpdate` 本来就在 `:129-133` 写 `Log.Warn`。`RunInstaller` 丢弃 `BackupBeforeUpdateOrWarn` 返回值，没有把失败原因写入 pending/`PendingReport`、没有 UI 提示，也没有升级后持久状态。

**触发**：安装目录缺 `GTBox.exe`/`gtbox-cli.exe`，或备份复制/清单写入失败。升级继续并自动重启；重启后更新报告只报告升级结果，不报告“本次没有可恢复备份”。用户要等到需要回滚时才发现“恢复上次版本”按钮不可用。

**验证偏差**：`SelfTest.HiddenUpdate.cs:155-162` 只注入 `missingWarnMessages.Add` 验证回调收到文案；默认 `warn ?? Log.Warn` 的真实可见性没有被断言。新增常量只重复/扩写了旧日志，没有改变产品可见行为。严重度沿用上一轮 Low（不直接损坏数据，但不满足可靠性修复目标）。

**修复建议**：至少把 `BackupAvailable=false`/原因放入 `PendingUpdate` 与 `PendingReport`，在升级完成页或弹窗明确提示；若要保持升级不阻断，也应在 `RunInstaller` 调用处把失败写进可展示的待报告状态。

### L2. `restore-pending.flag` 只判存在不绑定具体一次结果；旧结果删不掉且脚本未写新结果时，会把旧结果显示为本次恢复（条件确定，概率低）

**位置**：`src/GTBox.App/UpdateService.cs:902-908`（旧 `restore-result.txt` 删除异常被忽略，随即写 marker）、`:985-1002`（仅 `File.Exists(marker)` 就读取 result 并消费 marker）。

**触发**：上次恢复留下旧 `restore-result.txt`（例如旧成功 `OK v1.85.20`）；本次 `TrySchedule` 的 `File.Delete(result)` 因只读/占用失败被静默吞掉，marker 已写入；随后 launcher 返回了 `Process.Start` 成功、但 cmd 脚本未执行到任何 `AppendResult`（被杀软阻断、脚本被删、关机取消等）。下次启动存在 marker，读取的仍是旧成功结果，显示“上次恢复结果：成功（OK v1.85.20）”，而本次恢复实际未完成。

**修复建议**：让 marker 记录本次 run id，脚本写入 result 时同时带同一 run id，`Consume` 校验两者匹配才展示；或在 marker 之前先以截断/空结果原子初始化 `restore-result.txt`，删旧失败就中止写 marker 并返回明确失败。

### L3. 恢复报告/绿色版不可用的文案与真实行为不一致（确定，仅提示层）

**位置**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml:1101-1102` 固定标题“上次自动升级结果”，但 `MainViewModel.Update.cs:275-279` 会把“上次恢复结果”写进同一 `UpdateLastResultText`；`MainViewModel.Update.cs:349-362` 在绿色版发布页不合法时仍显示“发现新版但不可下载 / 阶段：无法下载”，实际绿色版只打开页面、从不下载。

**后果**：用户可能把恢复报告误读成自动升级报告；绿色版失败的真正原因是发布页协议不合法，不是下载不可用。没有数据或安全后果。

**修复建议**：把“升级报告”和“恢复报告”拆成两个绑定/标题，或统一改为中性的“上次更新/恢复结果”；绿色版不可用文案按 `UpdateService.IsInstalled` 分支改为“发布页地址不是 HTTPS，无法打开”。

### L4. 新增恢复 marker 与 UI 合流缺少运行时覆盖（测试可信度缺口，非假阳性）

**位置**：`src/GTBox.App/SelfTest.Bugfix1691.cs:140-228` 用合成文件直接调用 `GetRestoreStatusText`/`CaptureStartupRestoreReport`，并用源码子串检查 `TryScheduleRestoreLastBackup`；未构造 `MainViewModel` 验证 `ScheduleAutoUpdateCheck → Capture → TakePendingReport → SetPendingReport → 更新页/关于页` 的合流，也未运行 `BuildRestoreScript` 的 10 个出口检查中文/特殊路径 env 下 marker 的实际落点。`tools/*.ps1` 中也没有检索到 `restore-pending.flag` 的运行断言；`SelfTest.ProjectSaveQueue.cs` 的 F1 只测 `long.MaxValue` 溢出，不测备份轮转后写入失败（即 M1）。

**影响**：既有测试能证明 helper 行为与脚本文本形状，不能证明本轮最关键的端到端“一次恢复只展示一次、更新报告不覆盖/不误展示、中文路径 marker 正确”。本轮新增 UI E/F 的场景本身断言方向合理，未发现假阳性；但 G 绿色版路径仍在证据文档中标为 UNVERIFIED，与 L3 的文案问题相呼应。

**修复建议**：增加一个进程级/隔离 data 的 UI 集成用例：真实执行 `restore-last.cmd`（含 `&空格中文` 路径）后重启，断言 marker 与结果消费、更新页与关于页显示、再次重启消失，以及自动升级 pending 与恢复 marker 同时存在时的优先级；F1 增一条“备份轮转后写失败”的回归。

## 逐项复核结论

### 1) `Stores.cs`：`WriteTextAtomic`/`IsReplaceUnsupported`/File.Replace 与 `RestoreBackup` F1

- `WriteTextAtomic`（`Stores.cs:503-544`）先在目标同目录写完整 `.tmp`，目标存在优先 `File.Replace`，只对明确的 platform/不支持错误回退 `Move`；共享冲突、权限、磁盘满不会被 `IsReplaceUnsupported` 吞掉。`FileNotFoundException`/`DirectoryNotFoundException` 的分支保守：目标消失后按不覆盖 `Move`，目标被并发创建则抛错失败，不会静默覆盖新目标。`finally` 清理本次 `.tmp`；写路径都在 `ProjectFileGate` 内（`WriteSnapshotJsonGuarded:560`、`RestoreBackup:741`），未见同项目并发写互删 `.tmp` 的新窗口。
- `.tmp` 是固定 `target + ".tmp"`，只由项目和互斥锁保护；不遵守 gate 的外部程序写同名 `.tmp` 时仍可能互踩，属旧设计边界，不构成本轮新问题。
- F1：`RestoreBackup` 在 `BackupBeforeSave` 之前完成 `NextRevision`（`Stores.cs:792`，max/long.MaxValue 溢出）、`UpdatedAt`、序列化与 `TryReadProjectState` 校验（`:793-796`）；因此 `long.MaxValue` 溢出不再产生新备份、轮转或文件改动，F1 目标成立。`BaselineRevision` 是 `[JsonIgnore]`，移到写盘后赋值不改变磁盘 JSON/哈希；租约仍在写入后 `ClearProjectLeases`，旧对象保存仍会因 Revision/租约不匹配冲突。**溢出前已无其他可见副作用**，但 M1 是“溢出之外”的既有失败窗口。

### 2) `UpdateService.cs` restore-pending 生命周期与 UI

- 正常路径：`TryScheduleRestoreLastBackup` 在启动 launcher 前写 marker，`Process.Start` 抛错或返回 null 时撤销（`UpdateService.cs:903-929`）；脚本在每次 `echo ... >"%RESULT%"` 后立即刷新 marker（`BuildRestoreScript:624-630`，10 个出口均经 `AppendResult`，静态计数为 10/10）。正常成功/失败的结果先写 result 再写 marker，重启后 `CaptureStartupRestoreReport` 读取并消费 marker（`:1019-1023`），该启动报告留在内存供关于页反复刷新（`:1029-1044`）。正常重启第二次不再展示。
- marker 路径由 `%RESULT%` 经 `for %%I ... %%~dpI` 动态取同目录（`:642-644`），不把中文写进纯 ASCII 脚本；VBS 通过进程级 Unicode 环境变量传 `RESULT`，`DisableDelayedExpansion` 下 `&`/空格/括号路径变量加引号可用。相对 `ResultPath` 在 `%~dpI` 下会落当前盘/目录，生产由绝对路径传入；无 env 且 ASCII fallback 为空或继承 `MARKER` 时才会走危险 fallback，属仅手工调用边界，不列为 Medium。
- 启动时序：`MainViewModel` 构造在 `MainViewModel.cs:198` 调 `ScheduleAutoUpdateCheck`，后者 `:374-379` 捕获并消费 marker，随后 `MainViewModel.cs:201-202` 调 `TakePendingReport/SetPendingReport`；窗口构造再在 `ConstructivistShellWindow.xaml.cs:93-94,113` 进入关于页/初次加载时刷新 `GetRestoreStatusText`。正常启动顺序未见“更新页丢失恢复报告”或“关于页重复展示”。`GetRestoreStatusText` 直接调用时会自己消费 marker，等价于无启动捕获时的一次性回退。
- 自动升级报告与恢复报告同时存在时，`SetPendingReport` 优先展示升级 `Failure/Success`（`MainViewModel.Update.cs:263-281`），恢复报告仍只在关于页恢复状态追加；正常流程中 `TakePendingReport` 在启动即清旧升级 pending，且恢复安排被 `IsUpdateInProgress` 阻断，二者同存的常规路径不存在。若人为保留旧升级 pending，升级报告覆盖恢复报告属于产品优先级选择，非本轮新数据错误。
- **真正残留见 L2**（旧结果删不掉 + 脚本未写新结果会误展示旧成功）；L3 为标题/文字问题，L4 为测试缺口。

### 3) L1/L2/L4

- **L1 当前缺 CLI**：`BuildRestoreScript` 仅要求当前 `GTBox.exe`（`UpdateService.cs:646-653`），记录 `HAD_CURRENT_CLI=1/0`；当前备份循环在 CLI 缺失时跳 `copy/fc`（`:705-721`），替换仍成对并做目标大小/SHA-256（`:723-744`）；回滚只在 `REPLACED_CLI=1` 时工作，原先无 CLI 则 `del` 新 CLI 并二次 `exist` 检查，删不掉置 `ROLLBACK_FAILED=1` 写 `FAIL_ROLLBACK`（`:819-860`）。GUI 缺失仍在替换前 `FAIL_APP_MISSING`，不创建 GUI、不动 CLI。静态逻辑没有发现误写/误报成功；本轮未重跑，但已有 `update-restore-transaction-test.ps1` 4b/4c 与 wait-filter 9/10/11 使用真实 cmd+文件锁覆盖关键分支，非纯文本断言。
- **L2**：`BackupBeforeUpdateOrWarn` 逻辑会把 null 转成第二条 `Log.Warn`，不阻断升级；但它不改用户可见路径、不写 pending、不保留失败状态，修复只到日志层，详见 L1（Low）。
- **L4 绿色版 PageUrl**：`IsUsableUpdate` 对绿色版只校验 `EffectiveReleasePageUrl(info.PageUrl)`（`MainViewModel.Update.cs:316-326`），不因 `info.Url` 为 HTTP 或 SHA 缺失误挡；`OpenReleasePage` 再次独立校验且非法回落默认 GitHub HTTPS（`UpdateService.cs:1479-1489`），`PromptUpdateAsync` 绿色版确认文案确实说“打开下载页”、不承诺下载执行。`UpdateChecker.IsAllowedReleasePageUri` 拒绝非回环 HTTP、`javascript:`、`file:`；测试覆盖了 HTTPS/回环/空默认/非法拒绝/安装版仍严格。未见安全绕过或误挡；仅提示文案残留见 L3。

### 4) 最近测试脚本

- 未发现 `update-wait-path-filter-test.ps1`、`update-restore-transaction-test.ps1`、`update-ui-interaction-test.ps1` 新增断言存在把失败直接算 PASS 的假阳性；`save-protocol-fuzz-test.ps1` 的 D3 真实持有 `FileShare.ReadWrite|FileShare.Delete` 读句柄调用 `ProjectStore.Save`，D2 对临时替换窗口的 `FileNotFound`/共享冲突单独计数、其余 IO/JSON 错误仍失败，方向正确。D3 只断言 raw 改变与可解析，未断言精确新内容/Revision（内建 SelfTest F2 补了内容断言），是可加强点而非假阳性。
- 主要缺口集中在 L4：marker 和 UI 合并仅 helper/源码断言，F1 未覆盖写入失败后的备份轮转；新 UI E/F 均能通过 HTTP 日志计数区分探针请求与 App 请求，未发现把探针算成 App 请求的问题。

## 已知限制

- 未执行编译/自测/真实 UI/安装恢复；结论来自 `git diff e08c46c` + 当前工作区源码静态路径。运行期测试 PASS 只在审查文档/提交信息中存在，未由本审查复现。
- 未重新审理 1.85.24 及以前的全部问题；本报告只覆盖本轮指定增量与直接相关交互。
