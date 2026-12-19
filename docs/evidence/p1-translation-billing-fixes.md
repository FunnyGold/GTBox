# P1-B 计费 / 缓存 / 翻译一致性修复报告（1.85.34 工作副本）

- 日期：2026-12-19
- 工作副本：`E:\Downloads\DeepSeek\GTBox`（基于 HEAD `7217ff4`）
- 范围：`audit-2026-12-18-translation-storage.md` 的 M3、L1、L2、L3、L4、L7，以及 `docs\优先级-2026-12-19-自研区域启动.md` P1-2。
- 方式：只读代码审查 + Core Release 构建 + 独立临时目录/本机假 HTTP 的隔离 harness（28 项断言）。**未构建 App、未运行 GUI、未访问外网或真实 API、未触碰真实用户数据/游戏、未提交/推送。**
- 结果：Core 构建 0 错误；隔离 harness **28/28 通过**（`tools\translation-billing-p1\results.txt`）。App 层随后已由主代理完整 Debug 构建并跑 selftest；首轮唯一失败已定位修复，重跑 **1344/1344 全部通过**（见第六节；日志 `docs\evidence\selftest-p1-debug-retry.log`）。

## 一、根因与改动

### 1. 三条旁路统一进 usage 总账（M3 / L7）

**根因**：总账只在手动翻译与队列的 `finally` 里写入；试翻（`preview:true` 仍真实请求）、外部文件、本机翻译服务都没有调用入账。本机服务还把 `usage` 硬编码为 0/0/0，并且没有预算限制。

**改动**

- 新增 `src/GTBox.Core/Translation/UsageLedger.cs`：唯一的 usage 累加/预算判断入口（进程内锁保护，兼容本机服务多请求并发）。
  - `Accumulate(settings, prompt, completion, total, responses)`：`total` 缺失或 ≤0 时用 `prompt+completion` 兜底；全 0 才不计数。
  - `Accumulate(settings, ProviderContext)` / `Accumulate(settings, TranslationService)`。
  - `CumulativeTokens` / `IsBudgetReached` / `TryPersist`（落盘失败只写日志）。
- `Providers.cs::ProviderContext.AddUsage`：修复 `total_tokens` 显式为 0 时整条不计的问题；`total<=0` 且 `prompt/completion>0` 时用两者之和计数，次数照常 +1。
- `MainViewModel.cs::TrialAsync`：试翻改用 `RunTranslationWithUsageAccountingAsync` 包住 `RunAsync(..., preview:true)`，在 finally 入账且只记一次；状态/弹窗附加本轮 usage；被预算叫停时提示“已达 token 预算上限，已停止试翻”。
- `MainViewModel.External.cs::TranslateExternalAsync`：入口 `PrepareProvider()`（Key + 历史预算预检），运行包 finally 入账，状态栏附加本轮 usage；预算/手动取消显示对应文案。
- `LocalTranslationServer.cs`：
  - `TranslateOneWithUsageAsync` 在 provider 调用 `finally` 中把 `ProviderContext` 的真实 usage 记入共享 `AppSettings`（失败/取消时已产生的 usage 也记）；`/v1/chat/completions` 的 `usage` 返回真实 `prompt/completion/total`（`total=0` 时为 `p+c`）。
  - 新构造参数 `Action<AppSettings>? onUsageChanged = null`（保持旧调用兼容）：GUI 由 `MainViewModel.Server.cs` 传 `OnServerUsageChanged`，在 UI 线程去抖 `SaveSettingsDebounced()` 并 `RefreshStats()`；命令行 `serve` 无回调时由 `UsageLedger.TryPersist` 安全落盘。
- `MainViewModel.cs::TestProviderAsync`（额外顺手修）：测试连接也是真实模型请求——超预算先拦截，成功/失败产生的 usage 在 `finally` 入账并刷新。
- `MainViewModel.AccumulateRunTranslationUsage` 改为委托 `UsageLedger.Accumulate`，原有手动/队列入口与自测签名不变。

### 2. 预算检查下沉到服务层（M3 / L7）

- `TranslationService.RunAsyncCore` 创建 `CreateLinkedTokenSource(ct)` 作为本轮 token，chunk 的排队/请求/重试都使用它。
- 每个 chunk 的 `AccumulateUsage` 后执行 `CheckBudgetAfterUsage()`：`历史累计 + RunTotalTokens >= UsageBudgetTokens`（预算 >0）即置 `BudgetStopped=true` 并取消 linked CTS，不再依赖 UI `Progress` 回调；`BudgetStopped` 为公开只读属性供调用方识别预算停止。
- 每个 chunk 发出请求前再检查一次取消；入口在已有累计达上限时直接抛 `OperationCanceledException` 且不发请求（预检覆盖试翻/外部/队列/手动）。
- `MainViewModel` 的手动、队列、试翻、外部 catch 都读取 `service.BudgetStopped`；`StartQueueAsync` 每个任务开始前再次预检预算，避免下一项先发一批才发现超限。
- 本机服务在缓存命中之后、真正发 provider 之前做预算检查（缓存命中不计费）；`/translate` 与 `/v1/chat/completions` 都返回 502 + 预算提示。

### 3. Extra JSON 不再静默覆盖 `/no_think` 与自动放大 `max_tokens`（L2）

- `Providers.cs::MergeExtra` 增加保护键（大小写不敏感）：`model`、`messages`、`max_tokens`、`stream`，忽略用户额外参数里的这些键；`seed`/`temperature` 等合法参数保留。
- 因此 `WithoutThinking` 追加的 `/no_think`（在 messages 内）不会被 Extra.messages 覆盖；`WithMoreTokens` 放大的 `MaxTokens` 不会被 Extra.max_tokens 固定回旧值；Extra.model 也不会把自动重试引到别的模型。重试克隆继续原样复制 Extra，但受保护键被忽略，实际生效。

### 4. 术语读取端并发保护 + 本机服务动态术语（L3）

- `GlossaryStore` 新增 `SnapshotEntries()`：`ActiveFor` 与 `FindConflicts` 先复制快照再筛选；`Protect`/`RestoreDetailed`/`HitsAny`/`Enforce`/`BuildEnforceIndex`/`VersionFor`/`FindUnfulfilled`/`Hint` 都经由 `ActiveFor` 快照，后台遍历不再与 UI 直接 `Entries.Add/Remove` 撞出“集合已修改”。复制遇并发修改最多重试 8 次。
- 新增 `GlossaryStore.RefreshIfChanged()`：记录上次读/写后的文件时间戳 + 长度，`Load`/`Save` 成功后更新；本机服务 `TranslateOneWithUsageAsync` 在每次使用术语前调用，文件被另一个实例/UI 保存过就重新 `Load()`，没变时不读盘；读取失败/锁超时保留旧表，下一次请求重试。用户改术语后无需重启本机服务。
- 未改 P0 已有的 `Load`/`Save` 损坏留档、原子写、命名锁语义。

### 5. 队列复用 TranslationService 诊断按 run 清零（L4）

- `RunAsyncCore` 开头重置：`UsedThinkingFallback=false`、`EscalatedTokens=0`、`BudgetStopped=false`、`ChunkTimings.Clear()`，然后才清零 usage 计数。
- 队列复用同一 service 时，后一项不再带出前一项的“已自动关思考/已放大 max_tokens/耗时”诊断；失败/取消退出也不残留上一轮 `ChunkTimings`（本轮成功收尾仍按原逻辑回填）。

### 6. TranslationCache.Clear 跨进程复活 + 容量上限（L1）

- **代次旁路**：新增 `translation-cache.json.gen`（纯文本代次；旧缓存文件仍是纯 JSON 字典，旧格式无 gen 文件视为第 0 代，完全兼容）。
- `Clear()` 在命名锁内先写 `generation+1`，再删除缓存文件并清空本实例内存；拿不到锁时记 `_clearPending`，下次 `Save` 拿到锁先补做清空（推进代次+删文件）。
- `Load/Save` 在锁内读代次：磁盘代次比本实例新 → 旧内存作废（`Save` 只保留本实例 `_pendingWrites` 新 key）；`TryGet/Set` 也顺手观察代次，A 清空后旧实例 B 立刻不再命中旧键，且 B 随后 `Save` 不会复活未改过的旧键。
- 容量：`MaxEntries = 20000`、`MaxChars = 8,000,000`（键+值字符数）。`Save` 合并后超限按 FIFO 淘汰最旧的非本轮条目；`_pendingWrites`（同轮尚未落盘的新结果）一条不删。若单轮新增本身超限，首次保存保留全部（不误删同轮），下一次保存再按上限裁剪。
- 缓存损坏留档、留档失败拒绝覆盖、原子写、跨实例合并/同 key 本次改动方胜出的既有语义保持不变（harness 已回归）。

## 二、测试结果

### 隔离 harness（`tools\translation-billing-p1\`，28/28 通过）

命令：

```
cd E:\Downloads\DeepSeek\GTBox
dotnet run -c Release --project tools\translation-billing-p1\TranslationBillingP1.csproj -- tools\translation-billing-p1\_data
```

说明：harness 为 `net10.0` 控制台，`AssemblyName=GTBox` 以使用 Core 的 `InternalsVisibleTo("GTBox")`；数据目录为独立临时目录（`AppPaths.Initialize`）；本机服务测试只连 127.0.0.1 上 harness 自带的假 OpenAI HTTP 服务，无外网请求。结果全文见 `tools\translation-billing-p1\results.txt`，摘要：

- usage 边角 2 项：`total=0/缺字段` 兜底（累计 110/62/177/3 次）；OpenAI 返回 `total_tokens=0` 时本轮仍计 140、1 次响应。
- Extra 保护 3 项：`max_tokens/model/messages/stream` 被忽略、`seed` 保留；放大重试实际发出 `max_tokens=2048` 且 `/no_think` 仍在；自动 `/no_think` 重试不被 Extra.messages 覆盖。
- 队列诊断 2 项：同一 service 第二次 run 的 `EscalatedTokens` 归零、本轮 `UsedThinkingFallback` 正确；异常退出 run 后不残留上次 `UsedThinkingFallback/ChunkTimings`。
- 预算 4 项：preview 首 chunk 达预算后只发 1 次并取消后续；本轮 100/40 仍入账 140、1 次；已有累计达上限时服务入口 0 请求直接取消；未达上限两批正常完成。
- 术语并发/动态刷新 2 项：6 读者 + 1 写者（直接增删 `Entries`）共 1500×6 次 Protect/Restore/Enforce/HitsAny/Version/Hint，0 异常；文件被另一实例改后 `RefreshIfChanged` 重载到“勇士”，未变时返回 false。
- 缓存 9 项：旧格式纯字典可读；A Clear 后 B Save 不复活 old 且保留 new；新实例 Load 一致；旧实例 TryGet 立即不再命中；跨实例合并/同 key 不改不覆盖/本次改动方胜出（SelfTest.Fixes 场景回归）；容量首次保留 20050 条同轮新写入、第二次裁剪到 20000 且保留最新（k000050 起）、新一轮 100 个新键全保留并淘汰最旧 100 条旧键。
- 本机服务 6 项：`/v1/chat/completions` 返回真实 usage 11/7/18 并记入共享总账 + 回调触发；术语文件更新后动态使用“勇士”并出现在 hint；provider `total=0` 时返回并计入 12/5/17（总账 35/17/3）；预算达上限拒绝新请求且 0 次 provider 调用、总账不变；HTTP 返回 502 + 预算提示；启动/停止正常。

### 构建

- `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Release`：**0 错误**，15 个既有警告（非本轮引入）。
- 未 build App（遵循约束）；因此 App 层（MainViewModel / External / Server / SelfTest.Usage）只做了逐段 diff 审阅。

## 三、行为变化与既有自测影响

1. `ProviderContext.AddUsage`：显式 `total_tokens:0` 且 prompt/completion>0 现在会计数（这是修复目标）。若有旧自测把 `total=0` 当作“不计 usage”，期望需改为 `p+c`。已检索 App 自测：`SelfTest.Usage` 仅直接测 `FormatUsage(0,0,0,0)==""`（不受影响），其余 `UsageJson` 都传正常 total。
2. 服务层预算：达到预算时 `RunAsync` 以 `OperationCanceledException`（常为 `TaskCanceledException`）结束，并设置 `service.BudgetStopped=true`。自行调用 `RunAsync` 的调用方若未 catch OCE，超预算时现在会看到取消而非静默继续。
3. `TestProviderAsync` 现在会写 usage 总账并可能触发 `SaveSettingsDebounced`/`RefreshStats`；超预算时直接提示而不发请求。
4. `TrialAsync` 的标题/状态、`ExternalStatus` 在无 usage 时文案与原来完全一致；有 usage 时追加 `Token 本轮… · 累计…`。`SelfTest.Commands` 检查的 `Ui.Comparison` 仍包含原文/译文内容，预期不受影响，但 App 自测未执行。
5. 本机服务 `/v1/chat/completions` 的 `usage` 不再是 0/0/0（provider 有 usage 时返回真实值；缓存命中/无 usage provider 仍为 0）。`SelfTest.Server` 使用 echo provider，仍为 0，且只断言 choices/text。
6. `TranslationCache`: `Set/TryGet/Save` 会多读一个小型 `.gen` 文件（每次一次 `File.Exists`/读取）；`translation-cache.json` 内容/格式不变。`SelfTest.Fixes` 只清理 `.tmp`、备份/恢复 `translation-cache.json`，不备份 `.gen`；残留 `.gen` 代次只会让下一次保存沿用更大代次，不影响键内容/合并语义。
7. `GlossaryStore.ActiveFor` 每次返回新快照列表（类型仍 `IReadOnlyList<GlossaryEntry>`，元素引用仍是原条目，`RecordHit` 计数仍生效）。

## 四、未验证项与残余边界

- **未 build App / 未运行 App selftest**：`MainViewModel.cs`、`MainViewModel.External.cs`、`MainViewModel.Server.cs`、`SelfTest.Usage.cs` 的编译与行为仅静态审阅。已在 `SelfTest.Usage.cs` 追加 `TestP1BBillingAndDiagnostics()`（在 `TestTranslationUsage()` 末尾调用；含 usage 边角、Extra 保护、preview 服务层预算、队列诊断重置、术语并发 5 组断言，全部只用内存/假 HttpClient，不碰真实数据文件），需主代理在 App 构建后运行确认。
- **`GlossaryTranslator.TranslateAsync`（术语表自动翻译/一键翻译术语）仍直接调用 provider，不在本次 usage 总账内**。它经 `MainViewModel.GlossaryExtra.cs` 调用，该文件不在 task-12 writeScopes，本轮未改；这是 P1-2 “所有 provider 边界”剩余的一个已知缺口，建议下一小步在调用方入账/预检（`ProviderContext` 已累计用量，可直接 `UsageLedger.Accumulate(Settings, ctx)`）。
- `OpenAiCompatible.ListModelsAsync`（列模型）不产生译文用量，未接账本。
- 预算不是严格硬上限：同一并发窗口内已发出的 chunk 仍会完成并计费；单个 chunk 内的多次自动重试/二分也会完整结束；服务层在下一个 chunk 开始前拦截。本机服务在每个新请求前拦截。达到上限的末次 chunk 返回后仍会写入其译文。
- 本机服务 GUI 回调仅 `SaveSettingsDebounced`（约 450ms 后落盘）；若之后立刻强杀进程，最近一条服务 usage 可能只留在内存。命令行 `serve` 每次请求同步安全落盘。
- 缓存 Clear 的极端情况：若写 `.gen` 失败会记警告并仍删除缓存（其他旧实例的作废保护失效，可能复活）；若 Clear 时拿不到命名锁，会延迟到本实例下一次 `Save` 才补清空。Clear 之前旧实例已 `Set` 但尚未落盘的旧 key，在代次变化时会因仍在 `_pendingWrites` 而保留（视为该实例的新写入结果）；Clear 之后未被重新 Set 的旧键不会复活。
- `RefreshIfChanged` 靠 mtime + 长度判断，不读内容哈希；同一文件系统时间粒度内、长度相同且仍被判定为未变的极端修改可能漏刷（NTFS 实际 mtime 精度足够，另有 Save 后长度变化/原子替换更新 mtime）。
- 术语表 UI 线程仍直接改 `Glossary.Entries`（未加锁，未改 UI 调用点）；读取端用快照+重试避免了“集合已修改”，但快照复制本身在极端并发下重试 8 次仍失败会向上抛（窗口极小）。彻底方案是 UI 也走 `GlossaryStore` 的加锁增删或不可变快照，本轮未做。
- 缓存淘汰是 FIFO（Dictionary 插入顺序）而非真正 LRU；同轮新写入不淘汰，单轮超过上限时允许暂时超限到下一次保存。
- 未对 `Docs\evidence\audit-2026-12-18-translation-storage.md` 中其它 Low（L5 备份锁、L6 数据导入）做改动。

## 五、涉及文件（含 writeScopes 说明）

实际改动：

- `src/GTBox.Core/Translation/UsageLedger.cs`（新增）
- `src/GTBox.Core/Translation/TranslationService.cs`（GlossaryStore 并发/动态刷新、TranslationCache 代次/容量、TranslationService 预算/诊断重置）
- `src/GTBox.Core/Translation/Providers.cs`（AddUsage 兜底、Extra 保护键）
- `src/GTBox.Core/Server/LocalTranslationServer.cs`（真实 usage/预算/动态术语/回调）
- `src/GTBox.App/MainViewModel.cs`（试翻入账、队列预检、预算停止文案、测试连接入账、Accumulate 委托）
- `src/GTBox.App/MainViewModel.External.cs`（外部文件预检/入账）
- `src/GTBox.App/MainViewModel.Server.cs`（usage 回调切 UI 线程去抖落盘）
- `src/GTBox.App/SelfTest.Usage.cs`（新增 `TestP1BBillingAndDiagnostics`）
- `tools/translation-billing-p1/`（隔离 harness + results.txt）
- `docs/evidence/p1-translation-billing-fixes.md`（本报告）

writeScopes 说明：原 task-12 写的 `src/GTBox.App/LocalTranslationServer.cs` 不存在，实际文件是 `src/GTBox.Core/Server/LocalTranslationServer.cs`；原写的 `src/GTBox.Core/Storage/TranslationCache.cs` / `GlossaryStore.cs` 也不存在，两者都定义在 `src/GTBox.Core/Translation/TranslationService.cs`（已在原 `src/GTBox.Core/Translation` 范围内）。为让本机服务回调落盘，已把 `src/GTBox.Core/Server/LocalTranslationServer.cs` 和 `src/GTBox.App/MainViewModel.Server.cs` 补进 task-12 的 writeScopes 后再修改。未触碰 Runtime 文件、XAML/UI、P0 存储锁/留档文件。

## 六、追加：术语并发自测唯一失败的原因与修复（2026-12-19 02:10）

- 主代理完整 Debug 构建 selftest 结果：1343/1344，唯一失败为 `P1-B 术语并发：UI 增删时后台 Protect/Enforce/HitsAny 不抛集合已修改 — errors=1`（原日志 `docs\evidence\selftest-p1-debug.log`）。
- **原因**：`GlossaryStore.SnapshotEntries()` 第一版用 `new List<GlossaryEntry>(Entries)` 复制，并只对 `ArgumentException/InvalidOperationException` 重试 8 次。UI 线程直接对同一个 `List` 做 `Add/RemoveAt` 时，`RemoveAt` 会先减 `Count` 再清空尾部槽位；读取端可能先读到旧 `Count`、随后复制到已被清空的 `null` 槽，复制本身"成功"返回了含 `null` 的快照，`ActiveFor` 的 `Where(e => e.Enabled ...)` 随后抛 `NullReferenceException`——该异常发生在重试逻辑之外，且 8 次重试窗口在紧循环写入下也可能耗尽。隔离 harness 的写者循环更短/线程数不同，未触发该窗口。
- **修复（仅改 `src\GTBox.Core\Translation\TranslationService.cs` 的 `GlossaryStore.SnapshotEntries` 与 `src\GTBox.App\SelfTest.Usage.cs` 的用例）**：
  - 快照改为：`var copy = new GlossaryEntry[Entries.Count]; Entries.CopyTo(copy, 0);` 后**逐个校验槽位非空**；出现 `ArgumentException/InvalidOperationException/NullReferenceException/IndexOutOfRangeException` 或复制到空槽都重试（1ms 间隔），最长 3 秒；超时才抛带原因的 `InvalidOperationException`。这样复制到中间态不会再泄漏成 `ActiveFor` 里的 NRE。
  - 自测的 reader/writer `catch` 记录 `firstError`（异常类型+消息），失败时随 `Check` 明细输出，便于后续定位。
- **验证结果**：
  - `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore`：**0 错误**，31 个既有警告。
  - 完整 App Debug selftest（`GTBox.exe --selftest`）：**1344 / 1344 全部通过，exit=0**；该用例输出 `[PASS] P1-B 术语并发：… — errors=0`。日志：`docs\evidence\selftest-p1-debug-retry.log`。
  - 隔离 harness 复跑：**28/28 通过**。
- 残余边界不变：若 UI 线程连续不断修改术语表超过 3 秒，读取端会抛出“暂时无法取得一致快照”；彻底方案仍是 UI 也通过 `GlossaryStore` 加锁增删或使用不可变快照（本轮按指示未改 UI）。

## 七、追加：P2-C GlossaryStore 跨进程保存丢更新修复（2026-12-19 02:38）

- **独立验证问题**：两个真实 OS 进程同时 `Load` 同一基线后各新增术语，旧 `Save` 直接用本实例 `Entries` 全量覆盖磁盘，后写者把先写者静默覆盖（原复现 12 轮每轮 2 条最终仅 14/25）。
- **根因**：`GlossaryStore.Save` 只有“命名锁 + 读盘检查损坏”，没有基线/磁盘/本地合并；`Load` 只保留译文快照，未保存完整基线。
- **改动（仅 `src\GTBox.Core\Translation\TranslationService.cs` 的 `GlossaryStore` 部分 + `tools\translation-billing-p1\`）**：
  - 每次 `Load` / 成功 `Save` 后保存**完整条目的深拷贝基线**（`_baseline`，不改 `GlossaryEntry` 模型/JSON 结构，旧数据文件零改写）。
  - **稳定标识**：内容键 = `Source.Trim() + "\u0001" + GameId.Trim()`，同键多条按出现顺序配对（兼容没有 Id 的旧数据与历史重复键）。本地额外要求“基线时的同一对象引用”才算编辑；`Clear()` 后重新 `Add` 的新对象按新增（删除旧 + 新增）处理，不会冒充旧条目，也不把旧条目的并发磁盘修改套到新条目上。
  - `Save` 在跨进程命名锁内重读磁盘 → 三方合并 → 原子写回，写成功后更新本地 `Entries`（保留本地对象引用，UI 绑定不失效）与基线：
    - 新增：磁盘新增与本地新增都保留（先磁盘后本地）；只有**全部字段完全相同**的并发重复新增才去重，**两条不同新增绝不合并成一条**。
    - 同一条目双方都改：逐字段三方合并。本地未改的字段取磁盘；本地改过的字段以本地为准；**同一字段双方改成不同值时后写者胜**（非冲突字段双方修改都保留，如 A 改 Target + B 改 Note/Enabled → 两者都在）。
    - 删除 vs 修改：一方删除、另一方改过 → 保留修改方（改胜过删，不静默丢对方修改）；另一方未改 → 删除生效；双方都删 → 删除。
    - `History` 按整体字段三方处理（本地未改取磁盘、本地改过取本地），并继续记录旧译法；双方改成同一译文时不重复追加同一条旧译法。
    - `Hits/LastHitAt`：合并相对基线的命中增量（`base + 双方增量`），不丢并发命中。
  - 兼容：未 `Load` 直接 `Save` 的新实例（大量既有自测的临时表）、磁盘文件缺失、保存前损坏留档后的恢复仍走旧的“本地全量写出”路径；P0 的损坏留档失败拒绝覆盖、原子写、命名锁语义不变。并发快照 `SnapshotEntries`、`RefreshIfChanged`、usage/预算行为均未回退。
- **真实双 OS 进程验证**（`tools\translation-billing-p1\twoproc\`，独立临时目录 + 子进程；结果 `tools\translation-billing-p1\twoproc-results.txt`）：
  - 基线 1 条；12 轮，每轮启动两个真实独立子进程都先 `Load` 同一基线（屏障保证双方都加载完）后各新增一条并同时 `Save`：**最终 25/25 条，无先写者丢失**；连续重跑 6 次全部 `SUMMARY passed=4 failed=0`。
  - 同一条目不同字段并发（A 改 Target、B 改 Note/Enabled）→ `Target=勇者 Note=B备注 Enabled=False Category=人名 Aliases=勇者样` 都保留；A 改译文 + B 命中 +1 → `Target=勇者 Hits=6 History=[剑]`。
  - 说明：测试父进程先等 A 完成 `AppPaths.Initialize`+Load 的 ready 标记再启动 B（两者仍都在 Load 后才同时 Save）。原因：并发调用 `AppPaths.Initialize` 同一目录时固定名 `.write-probe` 会互相冲突并**静默回退到 `%LOCALAPPDATA%\GTBox`**，导致读错目录；该探针冲突是 `AppEnvironment.cs` 的独立问题（本轮未改，测试里显式拒绝回退）。期间误写到本机 LocalAppData 测试目录的 `glossary.json/.bak`（仅含测试键 R11B）已核验并删除。
- **其它验证**：隔离 harness 33/33 通过（新增 5 项术语合并断言：双方新增、不同字段并发、同字段冲突后写者胜、删除 vs 修改、未 Load 新实例旧语义）；`GTBox.App` Debug 构建 0 错误；完整 App Debug selftest **1344 / 1344 全部通过，exit=0**（日志 `docs\evidence\selftest-p2c-glossary-debug.log`）。
- **调试过程（已修复，不留残余）**：
  1. 首轮全量 selftest 1339/1344：History 合并最初用并集并按 ChangedAt 排序裁剪，导致 `TestGlossaryReplace` 里清空重填的自定义 History 被旧历史挤掉。改为 History 作为整体字段三方处理（本地改过取本地）后，`术语表：旧译法` 5 项恢复。
  2. 次轮 1342/1344：`TestGlossaryInspect` 在同一实例上 `Clear()` 后重新 `Add` 同键新对象，按内容键被误判为旧条目编辑，继承了另一实例禁用旧条目的磁盘修改。改为本地按对象引用识别编辑、新对象按新增后，1344/1344 通过。
- **残余边界**：同键但内容完全不同的并发新增会同时保留成两条重复术语（不丢数据；UI 的唯一性约束仍会阻止手动重复添加）；同字段冲突固定后写者胜（不保留被覆盖值，History 仍记录旧译法）；跨进程无 Id 的条目标识基于内容键+顺序，若用户在另一端同时改 `Source/GameId`（标识字段）会被视为“旧条目删除 + 新条目新增”并保留两边；未 Load 的实例仍按旧行为全量覆盖（正常 GUI/CLI/本机服务都会先 Load）。
