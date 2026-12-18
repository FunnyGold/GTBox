# 翻译/存储子系统只读审计与隔离实测（1.85.33，2026-12-18）

- 审计对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `c81a7b2`（1.85.33），工作树起始干净。
- 范围：翻译服务/提供商/usage/缓存/术语表、项目保存队列、备份（补丁备份与存档备份）、设置/游戏库/标签库存储、旧数据导入。
- 方式：只读源码审查 + 隔离临时宿主（`net10.0` 控制台，引用仓库已有 `GTBox.Core` Release DLL，数据目录 `GTBOX_DATA_DIR`/`AppPaths.Initialize` 指向独立临时目录）。**未构建 App、未运行 GUI、未访问外网/真实 API、未触碰 H 安装目录或真实用户数据、未提交。**
- 证据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\translation-storage\`（`Program.cs`、`AuditHost.csproj`、`results.txt`）。
- 先前报告对照：`subsystems-review-2026-12-18.md`、`adversarial-review-4-2026-12-18.md`、`final-quality-verification-2026-12-18.md`、`docs/P0真机验收-2026-12-16.md` 第181–189节。
- 结论：**未发现新的 High**；旧 High（备份并发锁、checkpoint 失败传播、存档备份清单）在源码层面已闭环。仍存 **3 条 Medium**（其中 1 条是 1.85.32 新增标签库的新问题）与若干 Low。

## 一、Medium

### M1. 1.85.32 新增 `LibraryTagStore`：瞬时读取失败被当作“损坏”，无留档且下一次创建标签会覆盖原 tags.json（新问题；隔离实测确认）

- 位置：`src/GTBox.Core/Storage/TagStore.cs:54-64`（内层 `catch (Exception ex)` 把**所有**读取异常——包括文件被独占/共享冲突的 `IOException`——都走 `ArchiveCorrupt` + `Tags = new()`）、`:216-234`（留档 `File.Copy` 失败只记日志并返回，不阻止后续保存）、`:157-193` / `:100-130`（`TryCreate` 随后直接 `File.Move` 覆盖 `tags.json`）。`LastCorruptArchivePath` 在留档失败时为 null，调用方/UI 无任何提示。
- 触发：读取 `tags.json` 的瞬间该文件被其他进程以不共享方式打开（同步/备份/杀毒/编辑器、另一实例正在做外部操作），`File.ReadAllText` 抛共享冲突；当前 `Load` 把它当损坏。随后用户新建/删除标签，`TryCreate/TryDelete` 把只含本次变更的内存列表写回原路径。
- 后果：原本有效的标签定义全部丢失，且因为留档也在锁定期间失败，`tags.json.corrupt-*` 不存在，无法恢复；游戏条目里的 `TagIds` 变成孤儿引用（卡片不再显示标签），标签筛选丢失。
- 实测（`results.txt` T9）：预置 2 个标签，用 `FileShare.None` 持有 `tags.json` 时调用 `Load()` → `loadedCountWhileLocked=0`、`archiveWhileLocked=<null>`；释放后无任何 `tags.json.corrupt-*`；`TryCreate("新标签")` 返回 true，文件只剩新标签，`甲/乙` 均不存在。
- 建议：区分“JSON 解析损坏”与“IO 读取失败（共享冲突等）”；IO 失败应保留 `loadFailed` 状态并禁止 `Save/TryCreate/TryDelete` 覆盖（或重试后再作判断）。`ArchiveCorrupt` 失败时绝不允许后续覆盖；至少让 `Load` 返回失败给 UI 并提示重启。
- 确定性：确定（隔离实测）；真实触发依赖瞬时文件锁，概率低但后果为数据丢失，定 Medium。

### M2. 设置/游戏库仍是“无锁整表覆盖写”，损坏/读取失败后自动落盘会覆盖原文件；术语表与标签库也只锁写不合并（旧 M2/M3 残余，隔离实测确认）

- 位置：
  - `src/GTBox.Core/AppEnvironment.cs:337-379`（`SettingsStore.Load` 任意异常后只尽力复制 `.corrupt-*`，随后 `:376-378` **立即** `Save(def)`；`:381-391` 固定 `settings.json.tmp`、无进程内/跨进程锁、异常吞掉）；
  - `src/GTBox.Core/Storage/Stores.cs:21-56`（`LibraryStore` 同型：Load 异常置空 `Games`，Save 固定 `.tmp`、无锁、吞异常）；
  - `src/GTBox.Core/Translation/TranslationService.cs:133-174,203-244`（术语表已加命名锁与损坏留档，但 `Save` 仍是本实例全量覆盖，不合并另一实例修改；锁超时/失败只写日志，`void` 无法回报调用方）；
  - `src/GTBox.Core/Storage/TagStore.cs:43-130`（标签库无任何锁、也未合并，新问题同源）。
- 触发：
  1. 两个实例（GUI+CLI、两个 GUI、便携版+安装版）从同一基线加载后分别修改不同项并保存；
  2. `settings.json`/`library.json` 被截断或读到瞬时 IO 异常：设置会立刻用默认值覆盖原文件；游戏库在下次自动 `Save()`（入库/扫描/删库）时覆盖。术语表/标签库则在下次保存时覆盖（有留档，但用户必须手工恢复）。
- 后果：丢设置、丢入库游戏、丢术语/标签修改；损坏时原文件被默认/空表取代，用户可能不知情继续写入。`Save` 失败仅日志，UI 仍会提示“已保存”。
- 实测（`results.txt` T1–T6、T10）：
  - T1：写入非法 `settings.json` 后 `SettingsStore.Load()`，原内容被覆盖为有效默认 JSON（`originalOverwritten=True`，留档 1 份）；
  - T2：A 设预算 111 保存，B 基于旧基线设 222 保存，重新加载只剩 222；T3：两实例各加游戏 gA/gB，磁盘只剩 gB；T5：两实例各加术语甲/乙，磁盘只剩乙；T10：两实例各建标签甲/乙，磁盘只剩乙；
  - T4：`library.json` 损坏 → Load 后原文件暂存，随后 `Save()` 被 `[]` 覆盖（有 1 份 `.corrupt-*`）；
  - T6：术语表同型（留档 2 份，但原路径被覆盖）。
- 补充：`SettingsStore`/`LibraryStore` 的损坏留档名只有秒级时间戳且 `File.Copy(..., overwrite:true)`（`AppEnvironment.cs:369-370`、`Stores.cs:36-37`），同秒两次损坏会互相覆盖留档；术语表/缓存已用唯一名（`-fff-PID-Guid`），两组实现不一致。
- 建议：统一为同一套“文件锁 + 唯一 tmp + 原子替换 + 损坏唯一留档 + 读失败冻结保存/返回 bool”的存储原语；设置/库/标签至少做锁内重读并按项合并或明确冲突失败；`Load` 读取 IO 失败不得进入可写默认态。补两实例确定性测试与损坏后原文件字节不变的测试。
- 确定性：确定（实测；多实例丢更新为确定性时序，不要求精确竞争）。

### M3. 试翻、外部文件翻译、本机翻译服务三条真实计费路径不进入 usage 总账/预算（旧问题范围扩大；静态确认）

- 位置：
  - 试翻：`src/GTBox.App/MainViewModel.cs:1798-1853`，`:1829` 用 `new TranslationService().RunAsync(... preview: true)`，`preview` 不读写缓存但**会真实请求模型**；方法结束后未调用 `AccumulateRunTranslationUsage/RecordRunTranslationUsage`，也未做运行中的预算取消。入口前仅 `PrepareTranslation()`（`:1806`）检查一次历史累计。
  - 外部文件：`src/GTBox.App/MainViewModel.External.cs:187-189` 同样 `new TranslationService().RunAsync(...)`，无任何 usage 记账/预算检查；旧式 `checkpoint: (_,_,_) => {}` 也被忽略。
  - 本机翻译服务：`src/GTBox.Core/Server/LocalTranslationServer.cs:249-314` 直接调用 provider（`:286`），`ctx` 的 `Accumulated*` 从未读取；`/v1/chat/completions` 对外始终返回 `usage: 0/0/0`（`:238-243`），且无预算限制、无 no_think/max_tokens 重试兜底。
  - 总账写入点只有 `src/GTBox.App/MainViewModel.cs:2031-2038`（以及已不再被调用的旧 `MainViewModel.Usage.cs:34-47`）。
- 触发：用户点“试翻一段”、在“外部文件”页翻译、或启动本机翻译服务供 XUnity/脚本调用；这些都是正常 UI 功能。
- 后果：实际消耗的输入/输出 token 不进入 `Settings.UsagePromptTokensTotal/UsageCompletionTokensTotal/UsageRequestsTotal`，累计费用偏低；`UsageBudgetTokens` 对这些路径永远不触发，可反复绕过预算；本机服务还向调用方谎报 usage 为 0。试翻不命中缓存，重复试翻会重复计费。
- 实测：静态；未启动 GUI/未发真实请求。第 1.85.30 轮修复的 `finally` 入账只覆盖手动翻译与队列两条路径（`MainViewModel.cs:2159-2161`、`:2263-2265`），此三条旁路无对应调用。
- 建议：把 usage 入账抽成 `AppSettings` 层的原子累加 helper，试翻/外部/本机服务在 `finally` 调同一 helper；运行中预算检查下沉到 `TranslationService`（按 chunk 完成时对比累计值，而不只靠 UI 的 `Progress` 回调）；本机服务若不便写总账，至少返回真实 usage 并在 UI 说明“不计入预算”。
- 确定性：确定（代码路径）；量级随使用方式，定 Medium（费用/预算控制失效，不丢译文正文）。

## 二、Low

### L1. `TranslationCache.Clear` 的跨进程复活仍在；缓存无容量上限（旧 Low 未闭环，隔离实测）

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:740-767`（`Clear` 只删文件+清本实例 `_map`，无代次/墓碑/通知）、`:692-738`（`Save` 从本实例 `_map` 起合并，磁盘缺失键不会从 `merged` 删除）。本机翻译服务还持有自己 `StartServer` 时 `Load` 的缓存实例（`MainViewModel.Server.cs:84-86`），即使 GUI 清空，服务下一次 `_cache.Save()` 也会把旧键写回。
- 实测（`results.txt` T8）：A、B 均持有旧条目；A 写入 `old=旧值` 保存后，另建实例 B 加载；A `Clear()` 后文件确实删除；B 写入 `new` 并 `Save(true)` 后，重新加载得到 `old=旧值` 与 `new`（`oldResurrected=True, count=2`）。对照 T7：两实例各新增不同键的普通合并结果正确（a、b 都在），说明修复对“新增合并”有效，缺陷只在删除/清空语义。
- 另：`TranslationCache` 全类无条数/字节上限或淘汰（注释与实现均无），每次 `Save` 整表读盘+序列化（`:703-728`），超大项目/长期使用缓存 JSON 与内存持续增长；界面只有手动清空，且手动清空可被本 Low 的复活抵消。
- 建议：缓存文件带代次（`Clear` 在锁内写入新代次/清空标记），`Save` 发现磁盘代次变化时先清掉本实例旧键再合并；或采用“基线快照 + 增量日志”。加容量上限/LRU并给 UI 显示大小。
- 确定性：确定（实测）。

### L2. 自动 `/no_think` 与放大 `max_tokens` 重试可能被 `Extra` 额外参数静默覆盖（静态）

- 位置：`src/GTBox.Core/Translation/Providers.cs:218-219`（先按 `Settings.MaxTokens` 写 `max_tokens`，后 `MergeExtra`）、`:323-336`（`Extra` 任意键直接覆盖 payload，包括 `max_tokens`/`model`/`messages`）；`src/GTBox.Core/Translation/TranslationService.cs:899-915,918-934`（`WithMoreTokens`/`WithoutThinking` 克隆时原样复制 `Extra`）。
- 触发：用户在“额外参数(JSON)”中配置了 `max_tokens`（或 `model`）；随后触发 `finish_reason=length` 的自动放大重试或自动关思考重试。
- 后果：重试实际仍使用 `Extra` 里固定的旧 `max_tokens`（或旧模型），`EscalatedTokens` 仍被置为新值并提示“已自动提到 8192”，形成“提示已生效但请求未变”的假象；`/no_think` 对 OpenAI 仍会追加到 user 文本，但 `Extra` 覆盖 `model` 时可能落到另一模型。
- 实测：静态（未起 HTTP 替身）。建议 `MergeExtra` 拒绝覆盖关键协议键（`model/messages/max_tokens/stream`）或把 `Extra` 合并到显式字段之前；重试时显式覆盖 `max_tokens`。
- 确定性：确定（静态）；需用户配置了冲突的 `Extra`，影响为诊断/重试失效，定 Low。

### L3. 术语表读取端没有加锁；翻译/本机服务遍历 `Entries` 时若 UI 增删术语可能抛“集合已修改”（静态，未并发复现）

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:246-253`（`ActiveFor` 直接 LINQ 遍历 `Entries`）、`:284` 起 `Protect` 调用它；`GlossaryStore._gate` 只在 `Load/Save` 使用（`:135,205`），读取方法未加锁。UI 的 `AddGlossaryCommand/RemoveGlossaryCommand/SaveGlossaryCommand`（`MainViewModel.cs:143-151`）未按 `Busy` 禁用，增删入口包括 `:2890,:2986,:3077,:3099`；本机翻译服务另有独立 `GlossaryStore` 在启动时 `Load`（`MainViewModel.Server.cs:82-86`），之后不重载。
- 触发：翻译进行中（或本机服务运行中）在术语表页新增/删除术语；`Glossary.Save()` 也可能在 UI 线程遍历同一列表（`MainViewModel.cs:2316`）。
- 后果：后台 chunk 的 `Protect` 抛 `InvalidOperationException`，该批条目被标记失败；最坏只是本轮失败可重试，不损坏数据。本机服务持续使用启动时的旧术语（用户改术语后不生效）直到重启。
- 建议：`GlossaryStore` 内部改为不可变快照（读取拿快照，增删替换快照）或所有公共读取与增删都在 `_gate` 内；术语变更后通知本机服务重载或让其共享同一实例。
- 确定性：触发需并发编辑，静态确认读取未受现有锁保护；定 Low。

### L4. 队列复用一个 `TranslationService` 时，`UsedThinkingFallback/EscalatedTokens/ChunkTimings` 未按 run 清零，后一个任务会带出前一个任务的诊断（静态）

- 位置：`src/GTBox.Core/Translation/TranslationService.cs:834-838`（三个状态字段）、`:1008-1011`（只重置 usage 计数）、`:1301-1302`（`ChunkTimings.Clear()` 只在成功收尾时执行）；`src/GTBox.App/MainViewModel.cs:2093,2158-2162`（`StartQueueAsync` 整个队列共用同一个 service）。
- 触发：队列第一项触发了自动关思考或放大 `max_tokens`，第二项正常完成；或第一项失败后第二项成功查看耗时。
- 后果：第二项的完成文案附加“模型默认带思考…建议关思考/已自动把 max_tokens 提到…”等不属于本项的提示；失败任务后 `ChunkTimings` 可能残留上一次数据。仅文案/诊断错误，不影响译文与账本。
- 建议：在 `RunAsyncCore` 开头的每次 run 重置 `UsedThinkingFallback/EscalatedTokens/ChunkTimings`（集合 Clear），或队列每项 `new TranslationService()`。
- 确定性：确定（静态）。

### L5. 备份锁仍会在锁文件打不开时静默降级；清单 Id 与目录名不一致会让 `Prune/GcBlobs` 永久跳过（旧 Low 未闭环，静态）

- 位置：`src/GTBox.Core/Storage/BackupService.cs:121-125`（`IOException/UnauthorizedAccessException/NotSupportedException` 都降级为仅进程内互斥并只写日志；例如只读属性或删除挂起的 `.backup.lock`）、`:337-345`（Id 为空/不等于目录名置 `parseFailed=true`）、`:596-605`（`Prune` 只要 `parseFailed` 即返回）、`:567-579`（`GcBlobs` 同样跳过）。
- 后果：前者的破坏性并发窗口重新出现（旧 H1 的低概率触发条件）；后者一份改名/异常清单会让该游戏补丁备份不再轮转、孤儿 blob 不回收，磁盘持续增长。两者都不直接丢现有备份。
- 建议：锁文件存在但打不开应明确失败/提示而非静默降级；把“Id 不匹配的目录”与“无法解析的清单”分开处理，至少不阻止健康备份裁剪，启动时隔离异常目录。
- 确定性：确定（静态）；触发依赖异常文件状态，定 Low。

### L6. 旧数据导入 `IsEmpty` 不识别 `tags.json`/`translation-cache.json` 等，且中途失败会留下不可重试的半导入（静态）

- 位置：`src/GTBox.Core/Storage/DataMigration.cs:32-41`（只检查 settings/library/projects 下 `*.json`）、`:83-103`（自动导入 `try/catch` 后继续启动，失败不清理已复制文件）、`:94-109`（逐文件 `File.Copy`，无事务）；`AppEnvironment.cs:83` 在 `Initialize` 中直接调用 `IsEmpty`，未捕获异常。
- 触发：新 data 目录里只有 `tags.json`（或仅 `translation-cache.json/save-backups`）时会被判为空，从而把旧安装的 settings/library 自动导入进来；自动导入复制到一半（磁盘满/权限/被占用）抛出后，已复制的文件留下，下一次 `IsEmpty=false` 不再重试，用户得到半套旧数据且无提示。另 `IsEmpty` 枚举 `projects` 时若遇到不可访问子目录抛 `UnauthorizedAccessException`，`Initialize` 未捕获，可能中断启动初始化。
- 后果：数据混合/半迁移/极端情况下启动初始化异常。已有文件不覆盖（Copy overwrite:false）这一点是安全的。
- 建议：`IsEmpty` 纳入 `tags.json` 等所有用户数据文件并加 try/catch；自动导入先复制到临时目录成功后整体移入，失败清理并保留“可重试”状态；`Initialize` 外层保护。
- 确定性：确定（静态）；场景较窄，定 Low。

### L7. usage 统计的边角失真：`total_tokens` 显式为 0 时整条不计；预算只在 UI `Progress` 回调里检查（静态）

- 位置：`src/GTBox.Core/Translation/Providers.cs:31-41`（`t = total ?? (p+c); if (t <= 0) return;`，若兼容服务返回 `"total_tokens":0` 而 prompt/completion>0，则三项均不计、次数不加）；`src/GTBox.Core/Translation/Providers.cs:251-255`（原样取 `usage.total_tokens`）；预算检查仅 `MainViewModel.cs:2151-2156`、`:2246-2251`（`Progress<TranslationProgress>` 回调为 `Post` 到 UI 的异步回调，实际取消有延迟）；队列循环（`:2098-2186`）在两项之间不重新做预算预检，下一项会先启动并发出至少一批请求，预算超调可达一个并发窗口。
- 后果：少数非标准 API 的 usage 漏计；预算停止不是硬上限（每轮可能多花一个并发窗口的 token）。与 M3 的旁路合计构成预算控制缺口。
- 建议：`total<=0` 且 `p+c>0` 时用 `p+c` 兜底；把预算检查放进 `TranslationService` 每个 chunk 完成后（读取 `Settings.Usage*Total + Run*Tokens` 并触发内部 CTS），队列每项开始前再次检查。
- 确定性：静态；影响小，定 Low。

## 三、已核实正常/已闭环项（本轮复核）

1. **checkpoint 失败传播（旧 H2）已闭环**：`TranslationService.cs:959-991` 提供带 `Func<...,bool>` 的结果重载；`:1065-1099` `SaveCheckpointAsync` 在 `Task.Run` 中等待结果并在 false/异常时置 `saveFailed/saveFailure`；`:1288-1299` 最终 checkpoint 等待真实结果，保存失败优先于取消异常抛出。GUI `RequestTranslationSave`（`MainViewModel.ProjectLoad.cs:162-179`）等待 `ProjectSaveQueue.Enqueue` 并返回真实结果。
2. **保存失败/取消后的 usage 入账（旧 adv4 M2）已闭环**：`MainViewModel.cs:2056-2071` 用 `try/finally` 包住运行并只入账一次；手动/队列两处（`:2159-2161`、`:2263-2265`）均改用该 helper；`AccumulateRunTranslationUsage`（`:2031-2038`）直接累加设置字段。失败/取消异常继续向上抛出。
3. **自动 `/no_think`、放大 `max_tokens` 重试的 usage（旧 M4）已闭环**：`TranslationService.cs:1365-1380`、`:1389-1404` 在 `finally` 中用 `ReplaceAccumulatedFrom` 回写克隆上下文，`:1426` 再统一回写 `chunkCtx`；`Providers.cs:52-58` 覆盖而非追加，未发现重复计数。`ProviderContext` 每个 chunk 独立，未发现共享可变上下文线程安全问题。
4. **备份加锁与 blob 校验（旧 H1/M1/adv4 L4）已闭环**：`BackupService.cs:87-164` 进程内+跨进程锁、同线程重入计数、120s 等待；`Create/Prune/GcBlobs/DeleteBackup/DeleteAll/Restore/CreateSaveBackup/RestoreSaveBackup` 入口均持锁；`BlobsIntact/BlobMatches` 复用前全量 SHA 校验（`:273-304`）；`IsValidBackupId` 拒绝 `blobs` 且 `ResolveBackupDir` 再检查一次（`:615-643`）。
5. **存档备份清单与旧格式兼容（旧 H3/adv4 M1）已闭环（源码）**：`CreateSaveBackup` 写 `backup.json`；`ListSaveBackups` 对无清单旧目录走 `TryEnumerateLegacySaveBackup` 并标注“旧格式备份”；`RestoreSaveBackup` 新格式逐项校验存在/大小/SHA 并先暂存再逐个原子替换（`:804-940`）；旧格式预检+全量暂存+复算源再提交（`:1098-1197`）。未实测恢复。
6. **TranslationCache 普通跨实例合并、损坏留档（旧 M5/L1）已闭环**：隔离实测 T7 两实例分别新增 a/b 后两者都在；`Load/Save` 损坏会生成唯一 `translation-cache.corrupt-*` 且留档失败时拒绝覆盖（代码 `:645-738`）。
7. **术语表损坏留档、原子写**：`GlossaryStore.Load/Save` 唯一 `.corrupt-*`、`WriteTextAtomic` 唯一 tmp + `File.Replace`，实测 T5/T6 行为与代码一致（多实例覆盖见 M2）。
8. **项目 Revision/租约/冲突路径**：`Stores.cs:554-644` 在 `ProjectFileGate` 内读磁盘版本，基线或本租约不符即返回 Conflict 并保留磁盘/本地双副本；`NextRevision` 对 `long.MaxValue` 抛溢出（`:490-495`）；`Save` 返回 false 且不改基线；未发现新的可绕过路径。`RestoreBackup` 写失败只清理本次新建备份的逻辑保留（`:813-838`），本轮未重跑该场景。
9. **`LibraryTagStore` 单实例正常路径**：空名/超长/忽略大小写重名拒绝、非法颜色回退默认色、注释与尾逗号容忍、唯一损坏留档（单实例且文件未被锁时）均按设计；`GameEntry.TagIds` 缺省 `new()`，代码用 `is not { }` 与 `??=` 防御显式 null（`ConstructivistShellWindow.xaml.cs:390,700,746`），未发现 JSON 反序列化空引用路径。
10. **旧数据导入的“只补缺”**：`Import` 使用 `overwrite:false`、跳过 logs/updates、同路径不覆盖，未发现覆盖用户现有数据。

## 四、结论与优先建议

- 优先修 **M1**（标签库把瞬时读取失败当损坏且无留档就覆盖）与 **M2**（Settings/Library/TagStore 并发覆盖与损坏覆盖）：两者是可直接丢用户数据的存储层缺陷，均为小范围、低风险修复，应配隔离实测用例（本报告 `AuditHost` 可直接扩展为回归测试）。
- **M3** 属于费用/预算控制的可信度问题：建议统一 usage 记账入口并把预算检查下沉到翻译服务，避免继续出现“新入口漏记账”。
- Low 中优先 **L1**（缓存 Clear 语义，跨进程用户可感知）和 **L5/L6**（异常状态/迁移半成品）；其余按迭代顺手修复。

## 附：隔离测试原始输出

复现命令（仅写独立临时目录）：

```
cd E:\Downloads\DeepSeek\gtbox-audit-20261218\translation-storage
dotnet run -c Release
```

`results.txt` 原文（1.85.33）：

```
DATA=E:\Downloads\DeepSeek\gtbox-audit-20261218\translation-storage\data
[T1 Settings-corrupt] originalOverwritten=True validJsonAfter=True corruptArchives=1
[T2 Settings-multi] A.budget=111 lost=False finalBudget=222
[T3 Library-multi] count=1 ids=[gB]
[T4 Library-corrupt] afterLoadOriginalKept=True afterSaveOriginalOverwritten=True games=0 corruptArchives=1
[T5 Glossary-multi] count=1 sources=[乙]
[T6 Glossary-corrupt] afterLoadOriginalKept=True afterSaveOriginalOverwritten=True archives=2
[T7 Cache-additive-merge] hasA=True hasB=True count=2
[T8 Cache-clear-resurrect] fileDeleted=True oldResurrected=True oldVal=旧值 newPresent=True count=2
[T9 TagStore-readlock] loadedCountWhileLocked=0 archiveWhileLocked=<null>
[T9 TagStore-readlock] archivesAfterRelease=0
[T9 TagStore-readlock] createOk=True err= fileNowContainsOld甲=False fileNowContainsOld乙=False fileNowContains新=True
[T10 TagStore-multi] okA=True okB=True finalCount=1 names=[乙]
```
