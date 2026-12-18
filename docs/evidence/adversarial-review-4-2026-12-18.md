# GTBox 第四轮只读对抗复核（1.85.28–1.85.29 增量）

- 审查对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `c142aca`（1.85.29），对比基线 `1d43c5d`（1.85.26），并逐项对照 `16689d4`（1.85.27/1.85.28）与 `c142aca`（1.85.29）。
- 方式：只读静态审查（`git diff/show` + 读取当前源码/自测/工具脚本）；未修改源码/脚本、未构建、未运行自测或 GUI、未安装/恢复、未触碰 H、未提交。仅新增本报告。
- 结论：**未发现新的 High。发现 2 条确定的新 Medium**（旧存档备份兼容性断裂；翻译保存失败/取消时调用方不记账导致 usage/预算丢失）。另有若干 Low，其中 `RestoreBackup` 失败后备份无界增长与 1.85.28 的 M1 修复直接相关。

## High

无。

## Medium

### M1. 存档备份旧格式兼容性断裂：升级后 1.85.28 之前创建的全部存档备份无法再通过程序还原（确定；有意取舍但未形成迁移/提示闭环）

**位置**：`src/GTBox.Core/Storage/BackupService.cs:642-723`（新 `CreateSaveBackup` 才写 `backup.json`，见 700-706）、`:737-766`（`ListSaveBackups` 对没有 `backup.json` 的目录标“不完整：缺少 backup.json”）、`:805-813`（`RestoreSaveBackup` 对缺少 `backup.json` 或 `Entries` 为空直接返回 false）；旧实现见 `git show 1d43c5d:src/GTBox.Core/Storage/BackupService.cs`（旧 `CreateSaveBackup` 不写 `backup.json`，旧 `RestoreSaveBackup` 直接枚举备份目录中的文件并按清单存在与否做校验）。

**触发**：用户从 1.85.27 或更早版本升级到 1.85.28/1.85.29，然后尝试还原升级前创建的任意一份“存档备份”。

**后果**：
1. 所有旧备份在 `ListSaveBackups` 中被标注为“（不完整：缺少 backup.json）”且 `Entries` 为空（`BackupService.cs:756-766`）。
2. `RestoreSaveBackup` 在读取磁盘清单前就以“备份缺少 backup.json 清单（旧格式或不完整），拒绝还原”返回 false（`:805-807`）；即使旧目录内文件完整、此前版本能够正常还原，升级后也一律不能通过程序恢复。
3. 文件本体未被删除，但“备份→还原”这一数据恢复能力对旧备份整体失效；发布说明未提示该破坏性变更。`SelfTest.SaveBackup2.cs:133-157` 把旧格式拒绝写成预期断言，因此测试通过不代表兼容性无损。

**最小修复**：保留只读的旧格式回退路径（仅当 `backup.json` 不存在且目录下没有清单时）：枚举目录文件，用现有 `IsSafeRelPath`/`SafeCombine` 做路径约束，逐文件原子复制；或在首次列出时显式提示并提供一次性迁移，以当前文件内容生成 `backup.json` 后再走新校验。若坚持一律拒绝，至少应在升级说明/UI 中明确“旧存档备份不可还原、需手工复制”的处置指引，避免误以为备份仍可用。

**确定性**：确定（旧版本确实不写 `backup.json`；当前版本确定拒绝）。是否接受为“安全性换兼容性”属于产品取舍，但从数据恢复功能看是真实回归。

### M2. 1.85.28 新增 `ProjectSaveFailedException` 后，两处调用方只在成功返回后调用 `RecordTranslationUsage`：保存失败（以及取消）时实际消耗的 token 不进入累计用量与预算（确定）

**位置**：`src/GTBox.Core/Translation/TranslationService.cs:1288-1299`（最终 checkpoint 失败或取消时抛 `ProjectSaveFailedException`/原异常）；`src/GTBox.App/MainViewModel.cs:1922-1923`（队列翻译 `await service.RunAsync(...)` 之后才 `RecordTranslationUsage`）、`:2024-2025`（手动翻译同样）、`:1951-1960` 与 `:2045-2052`（新增的 `catch (ProjectSaveFailedException)` 未记账）；`src/GTBox.App/MainViewModel.Usage.cs:34-47`（只有 `RecordTranslationUsage` 会更新 `Settings.UsagePromptTokensTotal/UsageCompletionTokensTotal/UsageRequestsTotal` 并写入预算累计）；`src/GTBox.App/MainViewModel.cs:1953-1958,2049-2050`（失败文案还宣称“磁盘未被覆盖”）。

**触发**：
- 一次翻译已经发出了大量（甚至全部）带 `usage` 的请求，但最终或周期 checkpoint 保存失败/被冲突拒绝，`RunAsync` 抛 `ProjectSaveFailedException`；
- 或用户取消/预算触发取消，`RunAsync` 抛 `OperationCanceledException`（此路径在 1.85.28 前就存在，但 1.85.29 发布说明宣称“成功/失败/取消均正确回写”只验证了 service 内部，不等于设置累计）。

**后果**：`TranslationService.RunPromptTokens/RunCompletionTokens/RunTotalTokens`（`TranslationService.cs:839-855`）已正确累计本次实际请求，但异常让两处 `RecordTranslationUsage` 均不执行，`Settings.Usage*Total` 保持旧值。用户看到的是 token/费用统计偏低、预算不会因这次已消耗的 token 提前达到上限；下一次翻译的预算检查从旧累计重新开始（保存失败后重试可重复绕过预算）。这与 1.85.29“所有重试 usage 都累计、预算提醒正确”的目标在用户可见账本层不一致。

**验证偏差**：`SelfTest.Usage.cs:115-165` 的 6 项新测试全部断言 `svc.RunPromptTokens/RunTotalTokens/RunUsageResponses` 等 service 字段（如 126-127 行 `RunPromptTokens == 220`、`RunTotalTokens == 270`、`RunUsageResponses == 2`），**没有任何断言检查 `Settings.Usage*Total` 或 `RecordTranslationUsage`/ViewModel 在 `ProjectSaveFailedException`、取消后的落账**；因此测试通过不能证明“成功/失败/取消均正确回写”到用户设置。另 `MainViewModel.External.cs:187-189` 的外部文件翻译历来不调用 `RecordTranslationUsage`（旧有）。

**最小修复**：把 `RecordTranslationUsage(service, ...)` 移到 `finally`（或 `catch (ProjectSaveFailedException)`/`catch (OperationCanceledException)` 中）并在一次运行内用标志保证只记一次；成功路径的文案继续使用其返回值。若不想在失败时更新 UI 文案，可拆出“仅累计落账”的 helper。保存失败后 `SaveSettingsDebounced` 的异步落盘也应在真正退出前刷新（或接受默认去抖风险）。

**确定性**：确定。

## Low

### L1. `RestoreBackup` 写失败时每次重试都会新增一份当前状态备份，但永不轮转：备份数量可无界增长（与 1.85.28 的 M1 修复直接相关，确定）

**位置**：`src/GTBox.Core/Storage/Stores.cs:680-695`（`BackupBeforeSave(..., rotate:false)` 仍先 `File.Copy` 生成一份新备份）；`:813-816`（只有 `WriteTextAtomic` 成功后才 `PruneBackups`）；`:823`（写失败只返回 false，不回滚刚生成的那份备份）；`SelfTest.ProjectSaveQueue.cs:750-754`（回归断言写成 `m1FailAfterNames.Length >= m1OriginalNames.Length`，直接接受数量增加）。

**触发**：目标项目文件持续被只读/共享读占用（就是 M1 回归 21a 的场景），用户反复点“恢复”旧备份；每次 `BackupBeforeSave` 都新增一份当前状态副本，随后写入失败，`currentBackedUp` 为 true 但 `PruneBackups` 不被调用。

**后果**：每失败一次备份目录多一份完整项目 JSON（大项目可达数十 MB），原 5 份上限失效，无上限增长；虽不丢旧备份，但可逐步占满磁盘并拖慢 `ListBackups`。21a 用 `>=` 掩盖了这个积累效应。

**最小修复**：写失败时仅删除“本次新建的那一份”备份（让 `BackupBeforeSave` 返回新文件路径），这样既像 M1 目标那样保留原有全部旧备份，又不会累积；或在写失败后 `PruneBackups` 时排除被选中的 `pick.path` 只裁掉新增副本。回归断言应断言失败后数量回到原值而非 `>=`。

**确定性**：确定。

### L2. `TranslationCache.Clear` 的跨进程语义仍不完整：清空后另一个持有旧 `_map` 的进程再 `Save` 会把旧条目写回；新合并算法只“补/覆盖”磁盘键，从不删除磁盘缺失的键（确定；先前行为亦会写回，本轮未闭环）

**位置**：`src/GTBox.Core/Translation/TranslationService.cs:703-728`（`Save` 中 `merged = new Dictionary(_map)`，只对磁盘已有键做 `merged[kv]=...`；磁盘不存在或缺少的键不会从 `merged` 移除）、`:740-767`（`Clear` 只删缓存文件并清本实例内存，没有跨进程失效机制/版本号）。

**触发**：进程 A（CLI/GUI）先 `Load` 缓存并持有旧 `_map`；进程 B 执行 `Clear` 删除 `translation-cache.json`；随后 A 任意 `Set` 新条目并 `Save`（或最终 `cache.Save(true)`）。A 的 `merged` 从旧 `_map` 出发，会把已清空的旧键全部重新写出；若 B 清空后又写入了只含新键的合法文件，A 的合并也只把新键并进来并保留旧键。

**后果**：缓存是加速/复用数据，不丢项目译文正文，但“清空缓存”在另一实例随后保存时会被复活，旧译文继续被命中；同时缓存文件可能重新膨胀。严重度 Low。

**最小修复**：为缓存文件引入单调代次/世代号（清空时递增或写墓碑），`Load` 记录代次，`Save` 发现磁盘代次前进且本实例无新写入时以磁盘为准重建 `_map`（而非仅合并）；至少 `Clear` 不再只靠删文件。

**确定性**：确定（跨进程时序可达）；影响仅限缓存。

### L3. 备份跨进程锁的“降级”和测试覆盖：锁文件读/写打开失败（如只读的 `.backup.lock`）会让所有实例一起退化为仅进程内锁，High1 的保护失效；现有“跨进程”测试只验证了单进程多线程和文件存在（确定/覆盖不足）

**位置**：`src/GTBox.Core/Storage/BackupService.cs:121-126`（`UnauthorizedAccessException`/不可写等 `IOException` 直接降级继续；`:145-149` 只把 HResult 32/33 当争用）；`:89-112`（锁文件位于 `AppPaths.BackupsDir\.backup.lock`）；`SelfTest.BackupSafety.cs:144-238`（`TestBackupConcurrency` 是同一进程 3 个线程 + cleanup 线程；235-237 行仅断言锁文件存在且不在列表，没有第二个进程、120s 超时、降级路径的测试）。

**触发**：数据目录被备份软件/复制操作留下只读属性的 `.backup.lock`（目录本身可写），或锁文件打开返回 `UnauthorizedAccessException`（包括锁文件处于删除挂起等状态）。此时 GTBox 实例只记一条 `Log.Warn` 后继续，两个实例真正并发时 `Create` 写 blob → `GcBlobs` 回收的 High1 竞态重新出现。

**后果**：非常规文件状态下静默失去跨进程互斥，可能出现“备份返回成功但 blob 已被另一实例清掉”；正常状态下仅存在本地 UI 等待（`DeleteBackup/DeleteAll/Prune` 在 UI 线程同步获取时，另一实例持锁可阻塞最多 120s）。

**最小修复**：区分“锁文件本身打不开”与“目录不可写”：若锁文件已存在但无法读写，作为失败返回/提示用户，不要静默降级；至少把降级写进用户可见状态。补一个真实双进程测试（两个进程同时 Create/Gc，另测锁被占用超时与只读锁文件）。

**确定性**：降级分支确定；实际触发依赖异常锁文件状态（实际概率低）。

### L4. `DeleteBackup` 的 `backupId` 校验未排除保留目录名 `blobs`：直接以 `"blobs"` 调用会递归删光该游戏全部 blob（确定；当前 UI 列表不可达，属公共 API 隐患）

**位置**：`src/GTBox.Core/Storage/BackupService.cs:517-545`（`DeleteBackup` 先 `IsValidBackupId` → `ResolveBackupDir` → `Directory.Delete(dir, true)` → `GcBlobs`）；`:615-625`（`IsValidBackupId` 允许任意字母串）；`:325`（`ListCore` 特判跳过 `blobs` 目录）。

**触发**：任何直接调用 `DeleteBackup(gameId, "blobs")` 的代码/插件/测试；正常 UI 只传 `List()` 返回的清单 Id（Id 必须等于目录名，而 `blobs` 目录被列表过滤），所以当前默认界面走不到。

**后果**：`Directory.Delete(GameDir\blobs, true)` 删除所有内容寻址 blob，随后 `GcBlobs` 发现目录不存在直接返回；该游戏所有 manifest 仍在但全部无法还原（静默变砖）。这不是路径穿越，是保留名漏检。

**最小修复**：`IsValidBackupId` 拒绝 `blobs`（OrdinalIgnoreCase），并在 `ResolveBackupDir` 再断言 `dir` 不等于 `BlobsDir(gameId)`；`Restore` 同样受益。

**确定性**：确定（当前 UI 不可达，故 Low）。

### L5. 一份 Id 与目录名不一致/为空的清单会让该游戏的 `Prune` 与 `GcBlobs` 永久跳过：备份不再轮转、孤儿 blob 不再回收（确定；需异常清单）

**位置**：`src/GTBox.Core/Storage/BackupService.cs:337-345`（`ListCore` 遇到 `Id` 为空或不等于目录名时置 `parseFailed=true` 并忽略）；`:596-612`（`Prune` 只要 `parseFailed` 就 `return`）；`:567-579`（`GcBlobs` 同样跳过）。

**触发**：备份目录被用户/还原包/同步工具改名，或历史清单 `Id` 缺失（新校验引入后的旧/异常清单）；该目录仍在 `GameDir` 下且 `manifest.json` 可读但 Id 不匹配。

**后果**：该游戏之后每次 `Create` 的 `Prune` 都直接返回，`KeepCount` 上限永久失效，备份与 blob 无界增长；`DeleteBackup` 也因 `GcBlobs` 跳过而不回收 blob。与 L1 叠加更明显。

**最小修复**：把“Id 不匹配的目录”与“清单无法解析、引用集未知”分开：`Prune` 可忽略 Id 不匹配条目本身的删除（或仅在 `List` 中隐藏），但不应让一个永远存在的坏目录永久阻止 healthy 备份轮转；更稳妥的是启动时把 Id 不匹配目录移到隔离区/记录明确错误，并提供清理入口。

**确定性**：确定（触发需异常清单/改名）。

### L6. `restore-pending.flag` 的跨版本残留：还原到 1.85.26 或更早（不认识 marker、不消费 marker）后再升级到 ≥1.85.27，会一次性展示上一次旧恢复结果；反过来旧版执行的恢复没有 marker，新版本不展示（确定；仅提示层，非新代码引入）

**位置**：`src/GTBox.App/UpdateService.cs:985-1003`（`ConsumeRestorePendingResult` 只看 marker 是否存在，不校验 marker 内容/run id）、`:1019-1022`、`:1037-1041`（`GetRestoreStatusText`）；marker 由新恢复脚本 `AppendResult` 在 `:624-630` 写出。

**触发**：用 1.85.28 的“恢复上次版本”回退到 1.85.26（或更早）；旧版本不消费 `data\updates\restore-pending.flag`；之后用户再升级到 1.85.28+，启动时 marker 仍在，读取的 `restore-result.txt` 是旧版本时期的恢复结果，被当作“上次恢复结果”展示一次。反向：旧版本脚本不写 marker，新版本启动忽略残留 `restore-result.txt`，旧版本的最后一次恢复结果永远不展示。

**后果**：仅状态文案陈旧/缺失，不影响恢复动作或数据；上轮审查的 L2（旧 result 删不掉且脚本未执行 AppendResult 时误展示旧成功）在当前代码仍然存在，本轮未见改动。

**最小修复**：marker 写入 run id/时间，结果文件带同一 id 并校验；启动时对超过合理时长或版本不匹配的 marker 视为过期丢弃。跨版本回退场景可在恢复完成后由旧版本无法处理时，下次升级启动先清理超龄 marker。

**确定性**：确定（跨版本条件可达）。

### L7. 自测质量缺口与副作用：安装包内“源码静态断言”以 `true` 计为 PASS；`TestRestoreResultConsumption` 直接改写真实 updates 下的 marker/result；usage 测试没有取消/并发 chunk/ViewModel 落账断言（确定；非假阳性失败但会虚增通过数/有副作用）

**位置**：`src/GTBox.App/SelfTest.Bugfix1691.cs:227`（`Check(..., true, "安装包无源码树，跳过源码静态断言")`，在安装版自测中不验证就把该项算通过）；`:138-228`（测试临时改写真实 `restore-result.txt`/`restore-pending.flag` 后在 finally 恢复，进程在测试中被强杀/断电时会丢失真实 marker/旧结果）；`SelfTest.Usage.cs:115-165`（只测 service 字段，未测 M2 的 `Settings` 累计，也未覆盖取消中、并发 chunk 的 usage）；`SelfTest.BackupSafety.cs:235-238`（“跨进程锁”仅测同进程线程与文件存在）。

**后果**：安装版报告“selftest 1227/1227”包含至少一项空过；真实场景（多进程锁、取消/保存失败后的记账）未被这些新增用例证明；自测 crash 可能污染用户真实 updates 目录。无直接产品数据丢失。

**最小修复**：源码断言改为仅源码树运行、安装包不计数（或通过反射/独立编译断言）；测试改用临时隔离目录/可注入路径，不碰真实 updates；补一条服务+ViewModel/记账的保存失败与取消测试、一条真实双进程备份锁测试。

**确定性**：确定。

## 逐项复核结论

### 1) `BackupService.cs` 新锁

- 锁获取：`AcquireBackupLock`（`:87-142`）先 `Monitor.Enter`，同线程以 `[ThreadStatic] _backupLockDepth/_backupLockPathHeld` 重入计数，超出内层用 `BackupLockScope.Dispose → ReleaseBackupLock`（`:76-85,151-164`）按每次 `Enter` 配对一次 `Exit`，仅最外层关闭 `.backup.lock` 文件流；重入 `Create → Prune → GcBlobs` 的计数/释放静态核对正确，异常路径释放文件流并退出 Monitor（`:133-141`），未发现泄漏/双重释放。跨路径嵌套会抛 `InvalidOperationException` 并正确退出本次 `Enter`（`:94-98`）。
- 入口覆盖：`Create(:169)`、`Prune(:599)`、`GcBlobs(:570)`、`DeleteBackup(:525)`、`DeleteAll(:550)`、`Restore(:360)`、`CreateSaveBackup(:644)`、`RestoreSaveBackup(:787)` 均持锁；`List/Usage/ListSaveBackups/ListBackups` 为只读不持锁，因 manifest 原子提交，读到旧/新完整清单可接受。没有发现新的锁顺序环；`RequestTranslationSave` 等不涉及备份锁。
- 锁路径：`.backup.lock` 在 `BackupsDir` 根，不在任何 `GameDir(gameId)` 下，不会被 `DeleteAll`/`GcBlobs` 删除；`ListCore` 遍历的是 `GameDir` 子目录，不会把根锁文件当备份列出。真正双进程互斥依赖 `FileShare.None` 由 OS 释放，逻辑正确；缺口是 L3 的降级/无真实双进程测试，以及 UI 线程直接调用删除/裁剪时最长 120s 同步阻塞（非数据风险）。
- blob 复用与校验：`Create` 先算 SHA，命中已有同签名备份前用 `BlobsIntact→BlobMatches` 全量 SHA 校验（`:212-221,273-294`）；写新 blob 时已有文件必须 `BlobMatches`（`:237-242`），复制到唯一 tmp 后再 `BlobMatches` 才 `File.Move`（`:244-254`），失败清 tmp 并抛异常；`Restore` 对长度与 SHA-256 均校验（`:389-418`）。未发现同长度损坏被复用或返回成功却不可还原的新路径。代价是每次 Create 对匹配备份的所有 blob 重算哈希（性能成本，非数据风险）。
- `backupId`：`IsValidBackupId/ResolveBackupDir`（`:615-639`）阻止路径分隔符、`..`、`:`、绝对路径/越界，`ListCore` 校验 `m.Id==目录名`（`:337-345`）；`Restore/DeleteBackup` 不再接受空 Id/越界路径。遗留保留名 `"blobs"` 未排除（L4），Id 不匹配目录会永久阻止裁剪（L5）。
- 存档 manifest：新格式 `CreateSaveBackup` 先逐文件算哈希、复制后再验大小/SHA，仅 `backup.json` 原子落盘后返回成功，失败清理半成品（`:642-723`）；`ListSaveBackups` 对缺失/损坏/空清单标不完整但不伪造条目（`:737-766`）；`RestoreSaveBackup` 以磁盘 `backup.json` 为准、限定备份根直接子目录、预检全部条目路径/重复/大小/SHA 后才开始写、每个目标复制后再验 SHA 才替换（`:785-903`）。实现本身正确；兼容性问题见 M1。旧备份“不完整”仅列出未删除，不构成误删；但会误拒恢复（确定）。

### 2) `TranslationService.cs` checkpoint / 线程池 / MainViewModel

- `RunAsyncCore` 结果型重载与旧 `Action` 重载签名区分清晰，旧调用方（如 `MainViewModel.External.cs:188-189` 无返回 Action）仍走旧重载。`SaveCheckpointAsync`（`:1065-1099`）将 `checkpoint` 放进 `Task.Run`，自身用 `ConfigureAwait(false)`；`MainViewModel.RequestTranslationSave` 在线程池上 `ProjectSaveQueue.Enqueue(...).GetAwaiter().GetResult()` 等待的是专用后台写线程（`ProjectSaveQueue.WorkerLoop`，`LongRunning`），写线程不依赖 UI 线程，冲突事件先通过 `BeginInvoke` 入队再完成 waiter（`ProjectSaveQueue.cs:257-286`）。静态路径中未发现死锁/丢冲突事件；`catch` 顺序把 `ProjectSaveFailedException` 放在 `OperationCanceledException` 前，取消+保存失败时保存失败优先（`:1296-1299` 与 20b/20c 测试吻合）。
- 周期/最终 checkpoint 由 `saveGate` 串行（`:1267-1272,1291-1294`），`Task.WhenAll` 会等所有 chunk 的 finally（含周期保存）结束，最终保存不会抢在先；`saveFailed` 只置 1，最终成功后仍抛 `ProjectSaveFailedException` 属保守语义（周期失败但最终成功时会报“磁盘未被覆盖”而实际已写入，文案略不准确，非数据丢失）。
- `TranslationFileIo`（`:33-96`）：命名 Mutex（`Local\GTBox_<scope>_<sha1(path)>`）带 10s 超时、`finally` 释放；`WriteTextAtomic` 用唯一 tmp + `File.Replace`（旧文件可保留 `.bak`），仅在 `IsReplaceUnsupported`（1/50/87/120 或 `NotSupportedException`）才回退 `Move`，其余共享冲突/IO 错误向上抛，旧文件保持完整；`GlossaryStore.Load/Save` 与 `TranslationCache.Load/Save/Clear` 均通过 `RunLocked` 串行。注意 `TranslationFileIo.Wait` 捕获 `AbandonedMutexException` 后返回 true 并持有该 Mutex，符合 .NET 语义。
- `TranslationCache`：`Load` 损坏时先留 `corrupt-*` 副本再置空、清 `_pendingWrites`；`Save` 在锁内重新读磁盘并按 key 合并（本实例 `Set` 过的 key 优先）；磁盘损坏时先留档、留档失败则拒绝覆盖；只有原子替换成功后才清 `_dirty/_pendingWrites` 并回填 `_map`；`Clear` 显式删文件。新竞态/数据丢失点见 L2（跨进程 Clear 失效，缓存层）；未发现本轮引入会丢项目正文的缓存路径。
- `GlossaryStore`：新增 `_gate` + 命名锁串行同进程/跨进程读写；`Load` 损坏时留唯一 `.corrupt-*` 并保留原文件；`Save` 写前再次校验磁盘文件，损坏则留档（留档失败拒绝覆盖）；`WriteTextAtomic(..., backupOld:true)` 保留 `.bak`。未发现本轮新死锁；旧有“锁只串行写、不合并另一进程的术语修改，后写覆盖前写”仍在（非本轮新增，缓存/术语跨进程 last-writer-wins 属设计边界）。
- 新 `ProjectSaveFailedException` 导致的调用方记账缺口见 M2（确定 Medium）。

### 3) `Stores.cs` RestoreBackup rotate=false + PruneBackups 后置；F1/F2

- `RestoreBackup`（`:751-824`）顺序为：`ProjectFileGate.Enter` → 读备份/当前 → 校验 `TryReadProjectState` → `NextRevision` → 序列化并校验 → `BackupBeforeSave(rotate:false)` → `WriteTextAtomic` → 成功后 `PruneBackups` → 回写 Baseline/WriteOwnerId/ClearLeases。`NextRevision` 溢出（F1，`long.MaxValue`）在备份/写入之前失败，`SelfTest.ProjectSaveQueue.cs:513-556` 与 fuzz `F1-overflow-restore-backup` 的断言方向正确，本轮 F1 目标仍成立；`WriteTextAtomic` 失败时不再提前轮转，`SelfTest.ProjectSaveQueue.cs:695-763` 的 M1 失败路径（FileShare.Read 阻塞）确认被选最旧备份保留。F2（共享读 `FileShare.ReadWrite|Delete` 下 `File.Replace` 成功、无 `.tmp`）测试 16/17（`:440-480`）仍成立；fuzz 脚本 `tools/save-protocol-fuzz-test.ps1` 在本轮 `16689d4..c142aca` 未改动（仍为 1.85.26 版），F1/F2 不涉及新改动。
- 新的数量/失败清理问题见 L1：rotate=false 把“失败时保留了新备份”和“成功后统一裁剪”拆开后，失败路径没有回收本次新增的当前状态备份，重试会无限累积；测试用 `>=` 接受。正常成功路径仍能由 `PruneBackups` 裁到 `KeepBackups`（21b 测试断言 count==KeepBackups，成立）。
- `WriteTextAtomic`（Stores.cs:501-544）在 `ProjectFileGate` 内使用固定 `target+".tmp"`；gate 保证本程序项目写入串行，属既有限制，未新增问题。

### 4) `Providers.cs` / `TranslatePendingAsync` usage 回写与 `SelfTest.Usage`

- 静态逐路径核对 `TranslatePendingAsync`（`:1339-1428`）：重试循环外层记 `rootContext`，克隆 `quiet=WithoutThinking(ctx)` / `roomy=WithMoreTokens(ctx,bigger)` 均先 `CopyAccumulatedFrom(ctx)` 继承此前累计；每次克隆请求结束在 `finally { ctx.ReplaceAccumulatedFrom(clone); }` 覆盖回当前上下文（成功/异常/取消都会执行）；`roomy` 失败后 `ctx = WithMoreTokens(ctx,bigger)` 在替换后的累计上再克隆；外层 `finally { rootContext.ReplaceAccumulatedFrom(ctx); }` 把最终累计写回调用方 `chunkCtx`。二分递归的 `left`/`right` 以同一 `ctx` 顺序执行，递归内也是 Replace 回同一对象，并经外层 finally 写回；每个 chunk 使用独立 `chunkCtx`（`:1149-1161`），`finally { AccumulateUsage(chunkCtx); }` 仅在 chunk 结束时用 Interlocked 累加一次。未发现成功/失败/取消/并发 chunk 下的重复计数或跨请求污染；`Replace` 用“覆盖”而非“追加”避免了克隆回写双计。
- `SelfTest.Usage.cs:115-165` 的 6 项测试覆盖：thinking-only→/no_think 两次usage（270/2 次）、普通单次（18/1 次）、放大 max_tokens（1150/2 次）、重试失败但首次 usage 保留（140/1 次）、两次均失败且都产生 usage（210/2 次）。断言逻辑与响应序列匹配，未见把失败算 PASS 的假阳性；缺口是未直接覆盖取消中/并发 chunk，且完全不检查 ViewModel `Settings` 累计（与 M2 相关，见 L7）。
- `ProviderContext.ReplaceAccumulatedFrom`（`Providers.cs:50-57`）只被重试路径调用，非共享对象，无线程安全问题。

### 5) `UpdateService` restore-pending.flag 与跨版本边界

- `16689d4` 中 UpdateService 的实际增量来自 1.85.27 的 marker 方案（上轮审查已覆盖），`c142aca` 未改 UpdateService。复核当前代码：`TryScheduleRestoreLastBackup` 成功安排前写 marker、启动失败撤销（`UpdateService.cs:902-929`）；`BuildRestoreScript` 的 10 个结果出口均经 `AppendResult` 先写 `%RESULT%` 再写 `%MARKER%`（`:624-630,748-857`），marker 路径由 `%RESULT%` 同目录动态推导（`:642-644`），纯 ASCII 脚本未引入中文路径；`ConsumeRestorePendingResult` 仅在 marker 存在时读取 result，读取后删 marker、保留 result（`:985-1003`）；`CaptureStartupRestoreReport` 在 MainViewModel 构造的 `ScheduleAutoUpdateCheck` 阶段（`MainViewModel.Update.cs:372-379`，`MainViewModel.cs:198-202`）先于 `RefreshRestoreBackupState` 完成，正常启动不会重复展示。1.85.28 新 selftest（`SelfTest.Bugfix1691.cs:140-228`）覆盖 helper 状态机，但未构造 MainViewModel 做端到端，且安装版源码断言以 true 通过（L7）。
- 跨版本边界见 L6（旧版不消费/不写 marker 造成的一次性陈旧或缺失提示）；上轮 L2（marker 仅存在性、旧 result 删不掉时脚本未写新结果会显示旧结果）在本轮代码仍未修复，不属于 1.85.28–1.85.29 新引入。未发现本轮在 UpdateService 引入新的 High/Medium。

## 已知限制

- 结论来自静态 diff 与源码路径分析；未重新编译/运行自测/UI/真实恢复或双进程实验，所有“PASS”仅引用仓库内既有提交/证据文本，未由本轮复现。
- 未重新审理 1.85.27 及以前的全部问题，上轮 `adversarial-review-3-2026-12-18.md` 的 Medium M1 已由本轮 `Stores.cs` 修复；其余上轮 Low/L4 类问题不在本轮重复全量列举（L6/L7 仅记录与本次范围直接相关部分）。
