# 子系统可靠性对抗审查（2026-12-18）

范围：`BackupService`、`LibraryStore`/`GlossaryStore` 及配置型存储、`TranslationCache`、`TranslationService`、`SettingsStore`，并核对 `MainViewModel` 的直接文件写入。全程只读静态审查；未改源码/脚本、未提交、未构建、未运行 GUI/测试。

结论：确认 **3 个 High、5 个 Medium、3 个 Low**。高优先级集中在“备份成功但不可恢复/不完整”和“翻译保存失败被回调吞掉”。

## High

### H1. 备份创建与清理/回收无互斥，清理会删掉尚未挂清单的新 blob，备份返回成功后却无法还原

- 位置：`src/GTBox.Core/Storage/BackupService.cs:119-161`（先复制 blob，再写清单，随后直接 `Prune`）、`:412-437`（`GcBlobs` 只按当前已存在清单回收）、`:439-453`（`Prune` 删旧清单后直接回收）、`:142-146`（所有写入者共用固定的 `dst + ".tmp"`）。`BackupService` 整个类没有进程内锁或跨进程命名锁。
- 触发：同一游戏的两路回写/备份并发（例如两个 GTBox 实例，或 GUI 与 CLI）。A 已把 blob 复制到 `blobs/`，但尚未写 `manifest.json`；B 完成自己的备份并进入 `Prune`/`GcBlobs`。此时 A 的清单不可见，`GcBlobs` 把 A 的 blob 当孤儿删除；A 随后写清单并返回 `manifest`。`DeleteBackup` 与 `Create` 的“复用已有备份”路径也有同类窗口。
- 后果：`Create` 报告成功，调用方据此覆盖游戏文件，但该备份缺 blob，之后 `Restore` 只能报“备份文件缺失”；安全网在最需要时不可用。同一固定 `.tmp` 也可能让并发创建直接争抢临时文件。
- 最小修复：为同一游戏备份目录加跨进程命名互斥锁（与 `ProjectStore` 的 `ProjectFileGate` 同类），至少把“复制 blob → 写清单 → `Prune`/`GcBlobs`”以及 `DeleteBackup`/`DeleteAll` 全部放进同一临界区；临时 blob 名加唯一后缀。更稳妥的是任何 GC 只回收早于本次临界区、且未被引用的 blob。
- 可加测试：可确定复现。给 `Create` 增加仅测试用的 blob 写入后阻塞点：任务 A 停在“已复制 blob、未写清单”，任务 B 以 `KeepCount` 触发 `GcBlobs`，释放 A 后断言 A 的清单存在但 `BlobsIntact` 为假，或修复后 `Restore` 成功。也可循环并发压力测试。

### H2. 翻译 checkpoint 回调没有失败语义，GUI 把项目保存投递后不等待；写盘失败/冲突/取消仍显示“已保存/完成”

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:740`（`Action<TranslationProject, TranslationCache, string>? checkpoint`）、`:960`、`:986`（回调无返回值）；`:984-995` 中 `saveFailed` 只在没有 `checkpoint` 的 `else` 分支设置；`src/GTBox.App/MainViewModel.ProjectLoad.cs:158-163` 把 `ProjectSaveQueue.Enqueue` 返回的 `Task<bool>` 直接丢弃，`cache.Save` 也丢进未等待的 `Task.Run`；GUI 正常翻译入口 `src/GTBox.App/MainViewModel.cs:1922`、`:2014`。
- 触发：GUI 翻译/队列翻译（均传入 `checkpoint: RequestTranslationSave`）。后台队列写盘失败（磁盘满、权限被拒、目录被占用）或出现版本冲突时，`Enqueue` 的 Task 最终为 `false`；`TranslationService` 收到的回调却正常返回，不会置 `saveFailed`，也不会抛 `ProjectSaveFailedException`。取消时同样如此：`finally` 只把快照排进异步队列就返回；若随后进程退出/崩溃，写入尚未落盘。
- 后果：GUI 显示“翻译完成”，取消时显示“已完成的部分已保存”，但项目实际没有保存；正常写盘失败没有任何异常路径。冲突虽可能经 `ConflictDetected` 异步弹窗，但磁盘写失败完全没有用户可见信号，退出/崩溃窗口期会直接丢失本轮译文。
- 最小修复：让 checkpoint 返回 `bool` 或可等待的 `Task`/`Task<bool>`；翻译服务在周期/终点保存处等待结果，失败必须置 `saveFailed` 并在返回前抛 `ProjectSaveFailedException`（取消时也不得被 `OperationCanceledException` 掩盖保存失败）。GUI 侧 `RequestTranslationSave` 应返回 `ProjectSaveQueue.Enqueue(...)` 的真实结果，并让终点路径 await；只有落盘成功后才更新完成/取消状态。
- 可加测试：`RunAsync` 传入返回 `false` 的 checkpoint，断言抛 `ProjectSaveFailedException`（当前会正常返回）；用 `ProjectSaveQueue.TestWriteOverride = (...) => false` 驱动 `RequestTranslationSave`，断言 `FlushAsync`/最终结果被观察到失败；取消中途并注入失败，断言失败不会被取消异常吞掉。

### H3. 存档备份不写 `backup.json`、复制失败仅记日志；恢复不检查缺失项，损坏/不完整的存档备份会被当成成功恢复

- 位置：`src/GTBox.Core/Storage/BackupService.cs:457-495`（`CreateSaveBackup` 组装了带 SHA/Size 的 `info`，但没有把 `backup.json` 写入 `target`；`:485` 单文件复制/哈希异常被吞掉后继续并照常返回 `info`）；`:504-518`（`ListSaveBackups` 读不到 `backup.json` 就合成一个 `Entries` 为空的条目）；`:526`、`:541-552`、`:531-567`（`RestoreSaveBackup` 只遍历备份目录里当前存在的文件，哈希校验仅在 `byPath` 命中时进行；`:580` 只按 `missing == 0` 判成功）；UI 入口 `src/GTBox.App/MainViewModel.cs:2461-2465`、`:2484`。
- 触发：正常手动备份后刷新列表（每次都会）即进入“无清单”路径。备份时某存档正被游戏占用/权限不足/磁盘错误，则该文件被跳过但 UI 仍显示“存档已备份”。之后恢复时，备份目录缺文件不会被统计为 missing；若某个已存在的备份文件被截断/改写，由于 `byPath` 为空也完全跳过 SHA 校验，直接覆盖回存档目录。
- 后果：用户以为有完整存档备份；实际上可能少文件，或把损坏的备份文件覆盖到当前存档上且返回成功。`info.Name` 在重启后也丢失，列表名退化为时间戳目录名。
- 最小修复：`CreateSaveBackup` 成功后把 `info` 原子写入 `target\backup.json`；任何文件复制/哈希失败应整体失败并清理半成品目录，或至少返回明确的失败结果。`RestoreSaveBackup` 应以 `info.Entries` 为期望清单逐项校验“存在 + Size + SHA-256”，缺失即失败；`Entries` 为空的旧格式明确降级并在恢复 0 个文件时返回失败，不把枚举现有文件当作完整恢复。
- 可加测试：内存/临时目录测试：创建备份后立即 `ListSaveBackups`，断言条目 SHA/Name 保留；删除/截断备份目录中的一个文件后恢复应返回 false；注入一个 `File.Copy` 失败后备份不得返回成功。均为确定性单元测试。

## Medium

### M1. 备份去重和 blob 复用只查长度，不校验哈希；同长度损坏 blob 会被当成有效备份

- 位置：`src/GTBox.Core/Storage/BackupService.cs:102-117`（去重复用依赖 `BlobsIntact`）、`:165-177`（`BlobsIntact` 只看存在和 `Length == e.Size`）、`:131-139`（已有 blob 长度相同就 `continue`，不复制也不验内容）。
- 触发：内容寻址 blob 被同长度改写/位翻转（磁盘错误、外部误改、异常并发写）后，再次对同一源文件执行 `Create`。已有备份会被复用；或新清单直接沿用损坏 blob。
- 后果：本次 `Create` 成功并允许覆盖游戏文件，但 `Restore` 在 `:263-275` 做 SHA 校验时会拒绝该 blob，备份实际不可恢复。
- 最小修复：复用前按 blob 文件名/清单 SHA-256 重算校验；发现不一致就用源文件重写 blob（写临时文件并校验后再替换），无法重写则报错。去重命中时同样先做哈希完整性检查。
- 可加测试：创建备份后把 blob 改成同字节数的不同内容，再 `Create`/`Restore`；修复前第二次创建成功但恢复失败，修复后创建应修复 blob 且恢复成功（或明确报备份失败）。

### M2. 设置、游戏库、术语表全量覆盖写且无跨进程锁/版本合并，多实例会丢更新；共享 `.tmp` 还可能互相截断

- 位置：`src/GTBox.Core/AppEnvironment.cs:378-387`（`SettingsStore.Save` 固定 `SettingsFile + ".tmp"`，无锁）；`src/GTBox.Core/Storage/Stores.cs:46-55`（`LibraryStore.Save` 同型）；`src/GTBox.Core/Translation/TranslationService.cs:116-127`（`GlossaryStore.Save` 同型）。三者都用整个内存快照覆盖，异常只记日志、调用方无法得知失败（例如 `MainViewModel.cs:144` 无条件提示“术语表已保存”）。
- 触发：两个 GTBox 实例（或 GUI 与 CLI/后台组件）各自加载后修改不同项并保存：A 改设置项/新增游戏/改术语，B 基于旧快照保存；或两者几乎同时写同一个 `.tmp` 再替换。`TranslationCache`、`ProjectStore` 都有命名锁，而这三个文件没有。
- 后果：后写者覆盖前者修改（丢失设置/术语/入库记录）；同时写同一临时文件时可能出现替换失败或目标拿到被另一进程截断中的 JSON，随后下次启动进入损坏回退路径。
- 最小修复：按规范化文件路径派生命名互斥锁（进程内再加静态锁），临时文件名带唯一后缀；保存前在锁内读取当前磁盘版本并做乐观合并/冲突检测（不同字段可合并，冲突则明确返回失败/要求重载），不要静默覆盖。`Save` 返回 `bool` 或抛异常供调用方提示。
- 可加测试：内存存储确定性测试：store A、store B 从同一基线加载，A 修改项 1 保存，B 修改项 2 保存，重新 Load 应同时保留两项（当前只剩 B 项）；再以两个进程/线程循环同时 Save 检查无 JSON 截断、无未处理异常。

### M3. 配置/库读到损坏后降级为空或默认，随后自动保存会把原文件覆盖；与 ProjectStore 的拒绝覆盖策略不一致

- 位置：`src/GTBox.Core/AppEnvironment.cs:358-375`（读取失败只尽力复制 `.corrupt-*`，随即 `Save(def)` 立即覆盖原 `settings.json`）；`src/GTBox.Core/Translation/TranslationService.cs:73-86`（`GlossaryStore.Load` 置空 `Entries` 后返回，未禁止后续 Save）、`:116-127`；`src/GTBox.Core/Storage/Stores.cs:28-43`（`LibraryStore.Load` 置空 `Games`）、`:46-55`；自动保存入口包括 `src/GTBox.App/MainViewModel.cs:2058`（每次翻译收尾都会 `Glossary.Save()`）及封面/入库后的 `Library.Save()`。
- 触发：`settings.json` 被截断/JSON 损坏，或读取瞬间被其他进程/扫描器占用导致异常；启动 `MainViewModel` 构造即 `SettingsStore.Load()`。术语表/游戏库同样在下次自动保存（哪怕用户没改配置）时覆盖原路径。
- 后果：用户设置/服务商配置、术语表、游戏库在活动路径上被空表/默认设置取代；`.corrupt-*` 只是尽力复制且会与同秒备份重名覆盖，用户不知情就会继续使用并写入新状态。ProjectStore 对损坏/读取失败是返回未加载并保留原文件、禁止静默覆盖，这里是明显不一致。
- 最小修复：Load 失败时保留原文件且不自动调用 Save；维护“加载失败/只读默认值”状态并阻止 Save，直到用户显式选择恢复备份或重置。若必须生成默认对象，只在内存中使用，不回写原路径。恢复/修复入口应展示损坏副本位置。
- 可加测试：预置无效 JSON 的 settings/library/glossary 文件，执行 Load（并触发对应自动 Save），断言原文件字节未被修改且备份/报错状态可观察；当前 settings 会立即被默认 JSON 覆盖，glossary/library 在下一次 Save 被覆盖。

### M4. 自动 `/no_think` / 放大 `max_tokens` 重试会漏记本次请求的 usage，token 总量与预算控制被低估

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:1054-1063`（创建 `quiet = WithoutThinking(ctx)` 后成功返回 `r2`，未把 `quiet` 的新增 usage 回写）、`:1068-1091`（`roomy`/`roomy2` 同样只返回结果或替换局部 `ctx`，其 usage 未进入保存 `chunkCtx`）；`:858` 的 `finally` 只累计 `chunkCtx`；`ProviderContext` 的累加定义见 `src/GTBox.Core/Translation/Providers.cs:25-49`。
- 触发：思考模型首次响应只输出思考内容，走 `/no_think` 兜底并成功；或首次 `finish_reason=length` 后放大 `max_tokens` 重试成功；或这些重试本身失败而进入后续重试/二分。此路径正是代码为常见模型自动启用的路径。
- 后果：重试请求的 prompt/completion/total usage 未计入 `RunPromptTokens`/`RunCompletionTokens`/`RunTotalTokens`；界面费用和 `RunTotalTokens` 低估，基于累计 token 的预算停止（`MainViewModel.cs:1915-1920`、`:1998-2003`）会晚停甚至超预算。
- 最小修复：重试上下文不要各自孤立累计。可以给所有 attempt 共享一个 usage 累加器，或让 `WithoutThinking`/`WithMoreTokens` 不先复制旧用量，成功/失败返回后把该上下文实际新增的 usage（当前值减于进入前值）回写到原 `chunkCtx`；避免直接把含旧用量的克隆整体加回造成重复计数。
- 可加测试：fake `ITranslationProvider`：第一请求返回带 usage 的“只输出思考内容”错误，第二请求 `/no_think` 成功并带 usage；断言 `RunTotalTokens` 等于两次请求之和，再把预算设在该总和以下验证取消/预算行为。

### M5. TranslationCache 跨进程锁只保护“整表覆盖写”，不合并磁盘新增；两个实例会互相抹掉翻译缓存

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:494-510`（实例各自 `Load` 到内存，之后不再读磁盘）、`:512-539`（命名互斥锁只包住写 `tmp` + `Move`，写入内容仍是本实例内存 `_map` 的全量快照）、`:563-570`（`Set` 只改本实例字典）。
- 触发：GUI 与 CLI 同时翻译（代码注释 `:523` 明确考虑二者共用缓存），二者启动时加载同一基线；A 写入键 a 并保存，B 随后写入键 b 并保存。B 的整表写回会丢掉 A 的 a。即便顺序执行也会发生，不需要精确竞争。
- 后果：已支付/耗时得到的译文缓存被静默丢弃，下次同文本重复请求模型、增加费用和耗时；不是项目译文丢失，但属于确定的并发数据丢失。
- 最小修复：在命名锁内、写入前重新读取当前磁盘缓存，以本实例相对基线新增/更新的键做合并（同键本实例较新则覆盖，不相交键保留），再写合并结果；或改为每个实例独立增量日志后归并。合并失败时不要清掉 `_dirty`，保留内存变更供下次重试。
- 可加测试：同一临时缓存文件加载 A、B 两个实例，A.Set("a","1"); A.Save(true); B.Set("b","2"); B.Save(true); 第三个实例 Load 后应同时有 a、b（当前只有 b）。

## Low

### L1. TranslationCache 读取损坏时直接清空内存且无损坏留档，后续保存覆盖原缓存

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:494-510`（catch 后 `_map = new()`）；之后任意 `Set` 或 `force` 保存会经 `:531-532` 覆盖 `AppPaths.CacheFile`，没有 `.corrupt-*` 副本或隔离。
- 触发：缓存 JSON 截断/非 JSON，或读取时瞬时 IO 失败。
- 后果：缓存直接归零且原文件被覆盖，无法事后诊断/抢救；由于缓存不是权威数据，影响主要是重复翻译成本，因此定 Low。
- 最小修复：损坏时在重置前先保留 `.corrupt-时间戳` 副本（同 `LibraryStore`/`GlossaryStore` 的保护），再开始新缓存；不要把空表当正常读取结果静默写回。
- 可加测试：写入非法 JSON，`Load` 后断言出现损坏副本；执行 `Set`+`Save(true)` 后损坏副本仍保留。

### L2. 无 checkpoint 路径下，取消异常会掩盖最终保存失败

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:972-995`。`Task.WhenAll` 捕获并重抛 `OperationCanceledException`；`finally` 里保存失败只设 `saveFailed = true`，但 `:995` 的 `ProjectSaveFailedException` 在原始取消异常继续传播后不可达。
- 触发：不传 `checkpoint` 的 API 调用在取消的同时最终 `ProjectStore.Save` 返回 false（磁盘错误/冲突）。CLI 正常路径不取消，所以实际面较小。
- 后果：调用方只看到“已取消”，不知道最终快照也没有落盘。
- 最小修复：在 `finally` 内记录/执行最终保存后，若 `saveFailed`，让保存失败异常优先（或作为 `AggregateException` 内层）抛出；至少不能因取消跳过失败检查。
- 可加测试：注入失败的保存替身并在 `RunAsync` 中途取消，断言抛出保存失败而不是仅 `OperationCanceledException`。

### L3. `backupId` 未做路径段或空值校验；空 `manifest.Id` 可让 `DeleteBackup` 删掉整个游戏的备份目录

- 位置：`src/GTBox.Core/Storage/BackupService.cs:220-225`（`Path.Combine(GameDir(game.Id), backupId)`）、`:375-381`（`Directory.Delete(dir, true)` 前无校验）；`:198-207` 读取清单时没有校验 `manifest.Id` 与所在目录名一致；CLI 还允许用户直接传 `--restore <任意字符串>`（`src/GTBox.Core/CommandLine/BackupCommand.cs:68-74`）。
- 触发：CLI 传带 `..` 或绝对路径的 `--restore`（可让 Restore 读到备份根之外的 `manifest.json`，目标写入仍受 `SafeCombine` 限制）；或清单为空/损坏导致 `Id == ""`，界面把它列为空 Id 条目后执行删除，`Path.Combine(GameDir, "")` 等于 `GameDir`，会递归删除该游戏所有备份。
- 后果：正常参数下不会触发；属于输入/损坏清单防护缺口，最坏是备份目录被误删（Restore 可读外部清单，但落盘目标仍在游戏根内）。
- 最小修复：要求 `backupId` 是单个合法目录段（非空、不等于 `.`/`..`、不含目录分隔符、与父目录枚举出的目录名精确一致），不要信任清单内 `Id` 作为路径；`ListCore` 同样强制 `m.Id == Path.GetFileName(sub)` 或忽略不一致条目。
- 可加测试：临时根目录中传 `""`、`"."`、`".."`、`"a\\b"`、绝对路径分别调用 `DeleteBackup`/`Restore`，断言全部拒绝且目录树不变。

## 已核对安全 / 不构成问题

- `BackupService.Restore` 的目标路径经过 `SafeCombine`（`:244`、`:587-596`），能拒绝 `..`、根路径或绝对路径越出游戏根；覆盖前检查长度和 SHA-256（`:247-275`），单文件用同目录临时文件 + `Move`（`:326-339`），任何缺失/失败都会令 `Restore` 返回失败（`:322-323`）。未发现常规相对路径穿越直接写到游戏目录外。
- `BackupService.GcBlobs` / `Prune` 在任一清单解析失败时直接跳过（`:416-421`、`:442-447`），单进程内“坏清单导致误删被引用 blob”不成立；H1 是并发窗口，不是这里没做 parseFailed 防护。
- `BackupService.Create` 在零可备份文件时抛错；源读取失败会抛错；清单与 blob 都先写临时文件再替换，正常单写者不会暴露半截活动清单/blob。M1 是同长度内容未验证，不等于半文件会被直接采用。
- `ProjectStore` 已有跨进程 `ProjectFileGate`、基线哈希/修订检查、冲突双副本、保存前备份与 `File.Replace`/原子替换（`Stores.cs:351-372`、`:497-530`、`:554-644`）；本轮只把它作为 Library/Glossary/Settings 的对照，未重复审查更新协议。
- `TranslationCache.Save` 的命名互斥与 `_dirty` 仅在替换成功后清零是对的（`:524-536`）；`_gate` 保护了单实例内字典访问。这里只报告多实例整表丢更新与损坏不留档，不报告单实例并发读写损坏。
- `TranslationService` 正常取消时 `finally` 确实会触发最终 checkpoint，`await gate.WaitAsync(ct)` 在被取消时不会误释放信号量（未取得 gate 的路径不会进入 `try/finally`）；不报告“取消完全不保存”。实际问题是保存失败无法传播（H2/L2）以及取消后异步写入尚未落盘的时间窗。
- `MainViewModel` 直接 `File.WriteAllText` 的命中是用户触发的 CSV 导出（`MainViewModel.cs:2499`），不是设置/游戏库/术语表的自动持久化路径；配置与库均经上述 Store 写入。审计报告 CSV（`MainViewModel.GlossaryAudit.cs:38`）同理。导出本身非原子，但不属于本轮核心持久化缺陷，未单列。
- `TranslationCache` 无容量上限/淘汰策略，长期运行会随条目持续增长，但仅能手动 `Clear`；这是容量风险而非确定性错误，且在 10 分钟聚焦范围内未列入确定问题。

## 未能执行

按“只读、不构建、不运行 GUI/测试、不改源码脚本”的约束，本报告为静态对抗审查；上述“可加测试”均给出确定性触发方式，未在本轮运行。所有结论基于当前 1.85.27 工作树源码行号。
