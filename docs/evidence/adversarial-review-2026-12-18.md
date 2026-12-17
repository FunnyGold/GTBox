# GTBox 1.85.13–1.85.23 对抗审查报告（只读子智能体）

- 审查对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `4e30edf`（1.85.23），区间 `224c8b8..HEAD` 的新增/改动逻辑。
- 方式：纯静态阅读（未构建、未运行、未运行 GUI/安装器/脚本、未碰 H）。行号以实际读到的文件为准。
- 审查时工作区存在**未提交改动**（由其他代理并行写入）：`src/GTBox.App/UpdateRunLock.cs`（新增 `GTBOX_UPDATE_LOCK_DIR` 覆盖，215 行版本）与 `src/GTBox.App/SelfTest.HiddenUpdate.cs`。本报告中 UpdateRunLock 的行号按**当前工作区 215 行版本**；其余文件按 HEAD `4e30edf` 读取。若并行改动继续变化，请以最终 diff 复核行号。
- 结论：找到 1 条高风险（真实可复现的保存链路功能缺陷，不丢盘但会反复误判冲突并阻断保存）、4 条中风险、4 条低风险；若干边界已验证未发现问题。

---

## High

### H1. 同进程只读 `ProjectStore.Load` 会清空当前编辑对象的租约，叠加队列不回写基线 → 自己保存被误判为“被其他程序修改”冲突（确定）

**位置**
- `src/GTBox.Core/Storage/Stores.cs:227-237`（`ApplyLoadedLease`，第 235 行 `ClearProjectLeases(gameId)`）、`:168-177`（清空该 gameId 的**全部** owner 租约）
- `src/GTBox.Core/Storage/Stores.cs:494-507`（`sameAsOwn` 与 `sameAsBaseline` 判断）、`:509-513`（冲突分支）
- `src/GTBox.Core/Storage/ProjectSaveQueue.cs:130-131`（入队只 `Capture` 快照，不更新 `TranslationProject.BaselineHash/BaselineRevision/Revision`）
- `src/GTBox.App/MainViewModel.ProjectLoad.cs:158-160`（后台翻译/保存只 `Enqueue`，不更新对象基线）
- 同进程只读 Load 入口：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:236-272`（库页卡片统计 worker 对 stamp 变化的项目逐个 `ProjectStore.Load(id)`，第 270 行；`RefreshLibraryCards` 在启动、搜索词变化、集合变化、每次统计完成后都会跑）、`src/GTBox.App/MainViewModel.Runtime.cs:209`（`LaunchLastHost` 永远 `Load`）、`src/GTBox.App/NativeHostWindow.xaml.cs:396`（准备运行时 `Load`）、`src/GTBox.App/MainViewModel.Audit.cs:28`（漏翻检查开头 `Load`）

**触发条件（确定性路径）**
1. 用户在当前项目里正常翻译/编辑；后台队列成功写出一次（磁盘 rN+1/HN+1，租约表 owner A = (HN+1, rN+1)；但内存里的 `Project.BaselineHash` 仍是加载时的 HN/rN——`ProjectSaveQueue` 的 worker 只通过 `WriteSnapshotJsonGuarded` 更新内部租约表，从不回写对象字段）。
2. 之后没有任何“替换 `Project` 对象”的刷新发生，但同进程出现一次对**同一 gameId** 的 `ProjectStore.Load`：最典型是去库页/在搜索框输入（`TryGetProjectStats` 发现项目 mtime 与缓存 stamp 不同 → `StartProjectStatsWorker` → `ProjectStore.Load`），或直接 `LaunchLastHost` / 打开原生宿主窗口 / 点“漏翻检查”。`Load → ApplyLoadedLease → ClearProjectLeases(gameId)` 把 owner A 的租约整条删掉（连 GUI 自己的编辑对象也一起删）。
3. 回到翻译页继续编辑/翻译 → `Enqueue(project)` → `ProjectSnapshot.Capture`（owner A 非空，不会重建租约，只 `ReserveWriteIntent` 建一条 `Hash=null` 的新状态）→ 后台 `WriteSnapshotJsonGuarded`：`sameAsBaseline=false`（H_N ≠ H_{N+1}）、`GetLeaseInfo` 返回 null → `sameAsOwn=false` → 走 `:507-513` 冲突分支。

**后果**

保存被拒绝，写 `.conflicts\<game>\local-*.json` 与 `disk-*.json`，并弹出“检测到项目文件被其他程序修改（例如另一个 GTBox 或 CLI）……本次保存已中止”。实际修改者就是本进程自己的只读统计/运行入口。若用户按提示选“重新加载”，界面里尚未落入 local 副本的后续编辑丢失；继续编辑会反复冲突。**不是数据被覆盖，也不会静默成功**（fail-closed 是对的），但核心编辑-保存链路被误伤，用户会以为有并发写者。该缺陷在单实例、无外部进程时即可稳定触发；自测的租约用例都是手工 `Load` 后立刻保存，未覆盖“队列保存后同进程再 Load”的序列。

**最小修复建议**
1. `ApplyLoadedLease`/`Load` 不要 `ClearProjectLeases(gameId)` 全清：至少只清本次新 owner 的旧条目（`LoadExactVersion`/`Load` 每次生成新 GUID，无需清别人的）；仅在 `Delete`/`RestoreBackup` 这种真实版本切换时才全清（并且此时也应由版本/哈希判定，而不是靠删租约表）。
2. 队列 `WriteSnapshotJsonGuarded` 成功后，把 `outcome.Hash/Revision/UpdatedAt` 回写到被捕获的 `TranslationProject`（`Enqueue(TranslationProject)` 内部持有引用，可加完成回调），让 `BaselineHash/BaselineRevision` 不再滞后；这样即使租约表被清也能用新基线判定。
3. 只读统计/宿主准备等入口改用“不绑定租约、不清租约”的只读加载（`TryReadProjectState` + 反序列化但不 `ApplyLoadedLease`），或直接复用内存 `Project`。

**确定性**：确定（全部为同步/同进程调用链；未实际运行验证）。

---

## Medium

### M1. `PruneOldBackups` 只按 `manifest.json` 是否存在计数，坏备份会挤掉唯一可用备份（确定）

**位置**：`src/GTBox.App/UpdateService.cs:183-208`（第 189 行 `.Where(d => File.Exists(BackupManifestPath(d)))`，第 195-196 行按存在计数并保留前 `keep` 份）。

**触发条件**：`data\pre-update-*` 下存在 ≥4 个带 `manifest.json` 的目录，其中最新的 3 个清单/二进制损坏（更新中途崩溃/断电、被杀毒改写、用户手改），最旧的一份才是 `TryValidateBackup` 能通过的。`BackupBeforeUpdate` 结束调用 `PruneOldBackups(keep=3)` → 旧的有效备份被 `Directory.Delete`。`FindLatestValidBackup` 本身会跳过坏目录，但轮转不会。

**后果**：升级后唯一的可恢复旧版本被删除，“恢复上次版本”永久不可用；与注释宣称的“只轮转带 manifest 的备份”相比并没有校验内容。

**最小修复**：计数前用 `TryValidateBackup(d, out _, out _)` 判断（或在 `foreach` 中校验通过才 `validSeen++`，无效目录不计入保留名额且不删除）；保护当前 `protectedDir`。

**确定性**：确定（纯代码逻辑）。

### M2. `GTBOX_UPDATE_LOCK_DIR` 覆盖位于生产默认路径上，环境继承会让“每用户全局锁”被静默分裂（机制确定；触发依赖环境变量被设置）

**位置**：`src/GTBox.App/UpdateRunLock.cs:67-77`（`GlobalLockDirectory` 每次读取都尝试 `TryResolveOverrideDirectory`）、`:82-124`（只校验绝对路径/非法字符）；调用方 `MainViewModel.Update.cs:192`、`201`、`515`；`UpdateService.cs:713`、`719`。

**触发条件**：用户从某个终端/启动脚本/自动化测试环境启动 GTBox，而该环境残留或设置了 `GTBOX_UPDATE_LOCK_DIR=<某个可写目录>`（子进程会继承；E2E/隔离 UI 测试正是这么做的）。另一个不经该环境的实例（例如双击快捷方式/Explorer 启动）使用 `%LOCALAPPDATA%\GTBox`。两者 `ResolveLockPath()` 不同，`IsBusy/TryAcquire` 互相不可见。

**后果**：两个实例可同时进入下载 → 同一 `data\updates` 的 `attempts/`、`pending.json`、`RestoreScriptPath`（固定 `restore-last.cmd/.vbs/restore-result.txt`）与同一安装目录的 `RunInstaller`/恢复脚本互相覆盖、并发安装/恢复。注释只说“不构成跨安全边界绕过”，但这个风险是**可靠性**上的全局锁失效，不是安全边界问题。

**最小修复**：把覆盖限制在显式测试通道（如命令行开关/仅编译 DEBUG 或 selftest 进程启动时设置并可被 `Environment.ProcessPath` 校验）；或在锁路径里固定“默认目录 + 覆盖目录”两把锁（先拿默认锁，再拿覆盖锁），保证任何进程至少共享默认锁。若坚持保留该变量，至少收紧为仅当进程名/参数标明隔离测试时生效，并在更新页/日志中显式告警“本次未使用全局锁”。

**确定性**：机制确定（代码读取即见）；是否发生取决于残留环境变量，属真实可发生场景。

### M3. 非法/非回环 HTTP 更新源确认后仍永远无法下载，确认框与“发现新版”状态误导用户（确定）

**位置**：`src/GTBox.App/MainViewModel.Update.cs:339-351`（手动检查对 HTTP 源仅弹确认后 `allowInsecureHttp=true`，注释自认“下载仍由 DownloadAsync 强制 HTTPS/回环”）、`:286-294`（`IsUsableUpdate` 要求 `IsAllowedDownloadUri(info.Url)`）、`:484`（立即更新再次确认）；`src/GTBox.Core/Updates/UpdateChecker.cs:133-147`（`IsAllowedDownloadUri` 只放行 HTTPS 与回环 HTTP，`DownloadAsync` 直接返回 false）。

**触发条件**：用户把更新源设为自定义 `http://内网/.../gtbox-update.json`（非回环）。手动检查 → 确认“仍继续” → 清单成功 → 流程继续到 `PromptUpdateAsync`，若用户确认安装 → `DownloadAsync` 以 `IsAllowedDownloadUri(info.Url)==false` 直接返回 false。同时 `SetAvailableUpdate(info)` 因 `IsUsableUpdate` 为 false 把 `_availableUpdate` 置空，更新页显示“暂无可用更新”，但状态文本是“发现新版 x.y.z”。

**后果**：用户在确认框里被告知“点确定仍继续”，实际却在下载阶段必然失败；更新页状态自相矛盾（发现新版 vs 暂无可用更新/立即更新不可用）。对使用内网 HTTP 源做自建更新的用户是功能不可用。`IsInsecureHttpFeed` 只对“非回环”弹窗，设计上说明团队想支持 HTTP 确认路径，但下载侧没有对应放行。

**最小修复**：要么在检查入口就明确拒绝非回环 HTTP（不弹“仍继续”，直接提示仅支持 HTTPS/回环），删除误导文案；要么在下载侧提供“用户已明确确认该 HTTP 源”的一次性作用域（仅对本次 URL+期望 SHA-256 生效，逐跳校验仍要求 http/https、拒绝降级到其他主机/非预期哈希之外），并同步 `IsUsableUpdate`。至少应让 `SetAvailableUpdate` 与状态文本一致。

**确定性**：确定（代码路径）。

### M4. `RestoreBackup(which)` 用前缀匹配备份名，歧义时静默选中最新的一个（确定）

**位置**：`src/GTBox.Core/Storage/Stores.cs:661-664`（`backups.FirstOrDefault(b => Path.GetFileName(b.path) == which || Path.GetFileName(b.path).StartsWith(which))`）。

**触发条件**：用户/脚本传入的前缀同时匹配多份备份：如 `--restore 20261218-0435`（同一秒内 `-2`、`-3` 与基础名并存，或只输入 `20261218`）；或短前缀如 `2`、`2026`。`ListBackups` 按新→旧排序，`FirstOrDefault` 直接取最新匹配。

**后果**：用户以为指定了某一份，实际恢复的是另一份（可能是更旧/更新的不同内容）；命令只回显最终选中的文件名，不报歧义。配合 `RestoreBackup` 会用新的 Revision 覆盖当前项目（虽然先备份），属于静默选错恢复点。

**最小修复**：只有精确文件名命中才接受；否则先收集所有 `StartsWith(which)` 的候选，匹配数为 1 才执行，>1 时报错列出候选；`"最新"/"latest"` 仍走 `which is null`。

**确定性**：确定。

---

## Low

### L1. 更新页“上次恢复结果”读固定 `restore-result.txt`，旧结果会长期残留并被当成最近结果展示（确定）

**位置**：`src/GTBox.App/UpdateService.cs:768-790`（777-786 读 `RestoreResultPath` 并拼“上次恢复结果：成功/未完成”）；写入点 `UpdateService.cs:653`、`:659`、`:663`、`:667`、`:671`、`:674`、`:680`、`:689`、`:693`、`:734`（只有恢复流程前会删一次旧文件；成功升级到新版本、手动删除备份、其他路径都不会清）。

**触发条件**：曾经做过一次恢复（成功或失败）→ `data\updates\restore-result.txt` 留痕；之后正常升级到新版本或备份已不存在，再打开更新页。

**后果**：页面同时显示“暂无可恢复的旧版本”与“上次恢复结果：成功（OK v1.85.20）”，或在已升级到更新版本后仍显示旧恢复的失败原因；误导用户以为刚才恢复过。仅展示问题。

**最小修复**：把结果文件绑定到一次恢复安排（如写入时带 `RunId/PID/时间`，展示时只在 `restore-result` 的 mtime 晚于最近 `pending`/升级时间或版本等于当前版本时才认）；或在成功升级/备份被清理时一并删除该文件。

**确定性**：确定（展示逻辑）。

### L2. 更新等待降级路径用 `tasklist + find "GTBox.exe"` 只按 PID 判断，PID 被复用为其他目录的 GTBox.exe 时会误等/超时（推测，低概率）

**位置**：`src/GTBox.App/UpdateService.cs:494-501`（更新脚本兜底 `:waitpid`）、`:619-626`（恢复脚本兜底）；对比 PowerShell 主路径 `:444-445` 会核对 `ProcessName` 且按 `ExecutablePath` 过滤。

**触发条件**：PowerShell/CIM 不可用走了兜底；发起更新的 PID 已退出并被系统复用给另一个安装目录的 GTBox.exe。

**后果**：脚本一直等到该无关进程退出或 `WAIT_SECONDS` 超时 → 写出 `FAIL_TIMEOUT` 并放弃更新（不误安装，但更新无谓失败）。

**最小修复**：兜底路径也按镜像路径核对（如 `wmic process where ProcessId=... get ExecutablePath` 或 PowerShell 单命令），或至少核对进程启动时间晚于脚本启动；无法核对时对兜底的 `GTBox.exe` 命中给日志告警并缩短等待。

**确定性**：推测（窗口很窄）。

### L3. `GetRestoreStatusText`/`FindLatestValidBackup` 在 UI 线程同步全量 SHA-256 校验，且恢复按钮点击时重复校验 2 次（确定，性能/卡顿）

**位置**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:649-671`（`RefreshRestoreBackupState()` → `FindLatestValidBackup()`，随后再次 `FindLatestValidBackup()`）、`:690-696`；`UpdateService.cs:266-284`（逐个候选对 `GTBox.exe`/`gtbox-cli.exe` 做整文件 `SHA256.HashData`）、`:768-790`。

**触发条件**：每次切到更新/关于页（`PageIndex == 5`）、点击恢复、以及恢复失败后刷新。多次备份或大体积 exe 时同步读盘+哈希都在 UI 线程。

**后果**：页面切换/确认前出现可感知卡顿；不是正确性缺陷。

**最小修复**：缓存已校验候选的（路径+mtime+size→结果）；或把校验放 `Task.Run` 并先禁用按钮、完成后回 UI 更新；点击流程复用上一次校验结果而不是重新 `FindLatestValidBackup` 两次。

**确定性**：确定。

### L4. 规范哈希对“外部编辑器改了数字写法（1.50→1.5、1e2→100）”会判为内容变化，产生保守冲突（确定，保守方向）

**位置**：`src/GTBox.Core/Storage/Stores.cs:409-449`（`WriteCanonical` 对叶子直接 `node.ToJsonString()`，数字保留原始写法）、`:389-407`、`:493-507`。

**触发条件**：CLI 或外部程序用不同数字文本格式重写了项目 JSON（语义值相同，`1.50` vs `1.5`），或将来模型里某数值类型序列化格式与旧文本不同。

**后果**：`sameAsBaseline` 不成立 → 判冲突（不会覆盖外部版本，也不会误报成功）；仅多一次保守冲突/副本。

**最小修复**：叶子数字规范化为 `decimal`/`double` 的固定格式（或用 `JsonElement.GetRawText` 解析后按数值规整），字符串在两侧统一用同一 encoder（目前都是默认 encoder，已验证一致）。

**确定性**：确定（保守方向，可接受但可改进）。

---

## 未发现问题 / 已验证边界（抽查结论）

1. **VBS 启动器与路径传递**（`UpdateService.cs:386-408`、`536-550`、`460-530`、`560-700`）：VBS 写 UTF-16LE+BOM；路径通过进程级 Unicode 环境变量传给纯 ASCII 的 cmd；VBS 字符串内 `"` 双写转义正确（Windows 合法路径不含 `"`）；cmd 中路径变量均在双引号内使用，`DisableDelayedExpansion` 下 `!` 不展开，百分号变量只做单遍展开；所有未加引号变量都是整数（PID/秒数/尝试次数/RC）。未发现可注入点。`FAIL %RC% >` 的空格写法正确避免 `5>` 被当句柄（1.85.14 修复有效）。
2. **等待逻辑**（`UpdateService.cs:435-449`、`:488-501`、`:613-626`）：PowerShell 主路径先查 PID 且要求进程名仍为 GTBox，再按 `Win32_Process.ExecutablePath` 完整路径（大小写不敏感）过滤本安装目录，`ExecutablePath` 为空不匹配；`rc=10` 直接 `FAIL_TIMEOUT` 且退出码 1；异常 rc 才降级为当前 PID。关闭延迟展开下 `if "%WAIT_RC%"=="0"` 等比较安全。
3. **恢复脚本**（`UpdateService.cs:560-700`）：只接受清单中的固定回滚名 `GTBox.exe`/`gtbox-cli.exe`；版本字符串过滤到仅数字和点；哈希要求 64 位十六进制；源哈希→暂存→替换→目标哈希校验顺序正确，失败分支写 `FAIL_*` 并尽量重新拉起当前 exe；暂存失败会清理 `.gtbox-restore`。全部先 `copy` 到暂存再 `move`，单文件覆盖失败不会动另一文件之外的已成功项（跨两个文件非原子，属已接受限制）。
4. **备份清单校验**（`UpdateService.cs:216-263`）：拒绝空段、`.`/`..`、含 `:`、绝对路径、根外路径；要求大小与 SHA-256 一致且含 `bin/GTBox.exe`；`FindLatestValidBackup` 跳过校验失败者。`TryDeleteOwnAttempt`/`NormalizeAttemptDir` 仅允许 attempts 根的直接子目录；`ResolveResultPath` 对 `ResultPath` 做 `IsUnderUpdates` 校验并规范化。
5. **孤儿 attempt GC**（`UpdateService.cs:958-1089`）：根为 reparse point 整轮放弃；候选自身为 reparse point 跳过；删除前递归扫描子树 reparse point（不跟随）；`pending.json` 存在但无法解析整轮放弃；保 pending 的 AttemptDir 与 ResultPath 所在目录、`keepDir`、24h 内的目录；删除失败只记日志继续；只处理 attempts 根的直接子目录，不删普通文件。
6. **更新锁**（`UpdateRunLock.cs:141-215`）：锁由 OS 文件句柄（`FileShare.None`）承载，进程崩溃自动释放、不删除锁文件，无陈旧死锁；`IsBusy` 用共享读探测，sharing/lock violation 才判忙，其他 IO 异常不误判忙；目录不可写返回 `Degraded` 且 `MainViewModel.Update.cs:524-531`、`:207-215` 明确阻断并提示、不开始下载/不写 attempt。
7. **更新窗口与 pending**（`UpdateService.cs:1140-1215`）：结果标记优先于版本比较；`OK` 还需 `current>=target` 才报成功；`FAIL*` 一律报失败并附日志路径；窗口内无标记不消费；未到目标且超窗报失败并清理。`StartedAt` 在未来/为 0 显式视为不在进行中（自测第 448 行已记录该边界；时钟回拨时可能与另一实例竞态，属已知取舍）。
8. **HTTPS/重定向/下载**（`UpdateChecker.cs:41-57`、`:141-210`、`:223-269`）：关闭自动重定向，手动逐跳；每一跳发请求前与最终响应 `RequestMessage.RequestUri` 都复核；不允许 HTTPS→非回环 HTTP；上限 10 跳；下载强制 SHA-256 64hex 与 `IsAllowedDownloadUri`，`Content-Length`/累计字节均受 512MB 限制，先写 `.part`、大小与哈希通过后 `File.Move`，任何异常/取消在 catch 中删除 `.part`；读取停滞 60s 单独超时。`IsUsableUpdate` 的哈希/大小校验与下载入口一致（除 M3 的 HTTP 源错配）。
9. **取消/代次**（`MainViewModel.Update.cs:265-270`、`:352-435`、`:508-671`）：`CancelUpdateWork` 同时取消 CTS 与递增代次；下载与检查在 await 返回后、启动安装器前、进度回调中核对代次/取消；`finally` 无论代次都复位 `UpdateBusy`、`UpdateDownloading/Installing` 与进度，避免按钮永久禁用；取消仅由 `CancelUpdateDownload` 触发时不改代次，状态能落到“已取消下载更新”；`scheduled` 之后才不删 attempt，未交接时只删自己的 attempt。`CancelUpdateDownload` 在 `UpdateInstalling` 后禁用（`CanExecute` 依赖 `UpdateDownloading`）。
10. **Busy/进度保护**（`MainViewModel.Busy.cs`、`MainViewModel.cs:562-618`）：租约以自增 id 为键、`Dispose` 幂等、旧式计数不会释放租约、租约释放不清零其他持有者；`BusyText=""` 与 `ProgressPercent=0` 在多持有者时被拦截；最后一个持有者释放统一清空；`ResetProgress/ReportProgress` 为显式旁路。`SelfTest.BusyLeases.cs` 是纯逻辑同步用例，能验证计数语义，但**没有**覆盖真实 `DownloadAndInstallAsync`/`CheckUpdateAsync` 的并发（见 H1 的测试盲区）。
11. **RuntimeHostView 代次/CTS**（`RuntimeHostView.xaml.cs:69-212`、`:362-405`）：`TryBeginStart` 先递增代次并取消旧 CTS，再 CAS 认领；所有 await 后都核对代次/取消/控件已加载/Dispatcher 未关闭；过期尝试只在 finally 释放自己的 WebView/服务端，且只在自己仍是 `_currentCts` 时取消/Dispose；导航、注入、WebMessage 回调都以 `attempt.Committed` 且当前为条件。未发现代次 ABA 或资源覆盖。
12. **CLI `--overwrite-external`**（`Cli.cs:592-720`、`ProjectCommand.cs:24-35`、`CleanCommand.cs`、`XUnityCommand.cs`）：严格解析，裸参数/`--key=value`/多冒号/非数字 revision/非 64hex/超过 long 均 exit 2 且发生在写盘前；`LoadExactVersion` 在文件锁内同时比对 Revision 与规范化哈希，不匹配不反序列化/不改租约/不写盘；加载成功后只绑定新基线，后续保存仍走普通 Guard（不是永久强制覆盖）。令牌可对同一磁盘版本重复使用（不是严格一次性），但版本一变即失效，未发现绕过 Guard 的路径。`XUnity --check` 给出合法令牌时也只读。
13. **结构化哈希与 Revision**（`Stores.cs:381-463`）：根对象键递归按 Ordinal 排序、数组保序、仅忽略根 `UpdatedAt`/`Revision`（大小写不敏感），重复 `Revision`（含大小写变体）拒绝，负数/浮点/超 long 拒绝；`NextRevision` 对 `long.MaxValue` 抛 `OverflowException`（`Save` 返回 false、队列 ok=false，不静默回绕）。未发现不同 JSON 语义得到同一哈希的构造（键序/空白/缩进无关，是设计意图）。
14. **未知扩展字段**（`Models.cs:54-55`、`:136-137`；`ProjectSnapshot`/`SegmentSnapshot` 的 `[JsonExtensionData]`）：根/段未知字段在加载-保存后保留；`CandidateHash` 与写盘后重新解析的哈希路径一致（两侧都经 `ToJsonString` 默认 encoder）；`Extra` 键与已知属性同名会由 STJ 反序列化映射到已知属性而不会进入字典（未发现可借扩展字段覆盖 `Revision` 语义的路径）。

---

## 未覆盖/限制

- 未运行构建、自测或任何 GUI/安装器/脚本；所有“确定”指静态代码路径确定，不是实测复现。
- 未逐行审查 `tools/update-*.ps1` 的断言质量与 `SelfTest.HiddenUpdate.cs` 全部新增断言（并行改动中）；未审查与本次区间无关的翻译/引擎代码。
- `MainViewModel.Update.cs` 中 `Window`/`Ui` 具体实现（确认框是否 owner 模态、是否在关闭窗口时阻塞）未展开；H1 之外未发现更新页状态机可永久卡死的路径。
