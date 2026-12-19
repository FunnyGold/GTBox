# H5/术语低项修复报告（task-47：F-14/F-15/F-16/F-17/F-19/F-21）

- 时间：2026-12-20
- 基线：main HEAD `568b9fb`（1.87.5）；未 commit/push/Release/签名，未改版本号。
- 环境：.NET SDK 10.0.403，Debug / net10.0-windows10.0.19041.0；测试仅使用 127.0.0.1 假 OpenAI 兼容服务，无外网、无真实 Key、不接触真实用户数据。
- 结果：**六项全部落地并构建通过（0 错误）**；既有回归 **53/53 PASS**，新增隔离场景 **32/32 PASS**。

## 修改清单（均在 task-47 写作用域内）

| 文件 | 修改 |
|---|---|
| `src/GTBox.Core/Translation/TranslationEstimator.cs` | F-14 只读预测并扣除 TM/缓存命中；F-15 worstCase 乘回退链、RetryCount 钳 0..10、Notes 分段一致；新增 `TmHits/CacheHits/ProviderSegments/ProviderChars` 与说明字段 |
| `src/GTBox.App/MainViewModel.TaskControl.cs` | F-14 接线传 `Cache/Glossary/TranslationMemoryStore.Shared`；F-19 getter 缓存+后台防抖刷新、显式 API 后台计算；F-21 `EndTaskControlAsync` 跟踪并等待全部暂停保存任务；F-16 `OnTaskControlStopRequested` 同时取消 `_glossaryCts` |
| `src/GTBox.App/MainViewModel.GlossaryExtra.cs` | F-16 术语翻译传取消令牌（专用 CTS，取消时保留术语/usage 落盘）；F-17 `BuildGlossaryUsageText` 仅在主引擎单独完成时套主引擎单价，回退/多引擎只展示真实 tokens+引擎名 |
| `src/GTBox.App/MainViewModel.cs` | 仅接线：`StartQueueAsync` 与 `RunTranslationAsync` 的 finally 改为 `await EndTaskControlAsync()`；`OnClosing` 有界等待暂停保存任务。保留了工作树中其它智能体对 `RefreshStats` 的 F-18 改动，未回退他人修改 |
| `tools/quality-fixes-test/h5/` | 新增隔离 harness：`H5LowFixesHarness.csproj`、`Program.cs`、`results.txt`、`regression-53-results.txt` |

## 各项实现说明

### F-14 预估扣除 TM / 缓存命中
- `TranslationEstimator.Estimate` 新增可选参数 `cache / glossary / memoryStore`（VM 传当前实例与 `TranslationMemoryStore.Shared`；直接调用不传时保持旧口径，兼容旧测试）。
- TM：只用现成只读 `TranslationMemoryStore.FindAll` + `Enabled` 判断（`FindAll` 不增加 `HitCount`、不写盘、不修改库），校验原文逐字符相同、语言对一致、存在非空译文；项目条目优先、全局兜底，语义与 `TryLookup` 对齐。**未修改 `TranslationMemoryStore.cs`（不在写作用域），因此没有新增 `PreviewLookup` API**。
- 缓存：仅在 `settings.CacheEnabled` 时，按 `TranslationService` 真实 key 规则只读预测：`ControlCodeGuard.Protect` → 术语 `Glossary.Protect(..., countHits:false)`（不增术语命中）→ `GlossaryStore.Signature` → `TranslationCache.Key` → `TranslationCache.TryGet`（纯读）。
- 命中的条目不进入 `targets`：`ProviderSegments/ProviderChars` 为实际需引擎口径，`PlannedRequests`、tokens、费用、耗时均按扣除后的字符/请求数计算；无命中时 Summary 保持旧格式，有命中时 Summary 追加“已扣 TM/缓存命中：TM X 条、缓存 Y 条；实际需引擎 …”。Notes/Detail **始终**包含“已扣 TM/缓存命中”及只读、不增 HitCount 说明。全部命中时计划请求 0 / tokens 0 / 无需请求。
- 保守不扣：TM 关闭或未提供 TM 库；缓存关闭；`UseGlossary=true` 但未提供术语表（无法精确复现签名）时缓存命中按 0 计并在 Notes 注明。预估时点与真实开跑之间 TM/缓存/术语变化会造成偏差，Notes 明示为估算。

### F-15 worstCaseRequests 含回退链，文案一致
- `retry = Math.Clamp(settings.RetryCount, 0, 10)`；
  `worstCaseRequests = plannedRequests × (1 + retry) × (1 + 已启用备用引擎数)`，long 计算后钳到 `int.MaxValue`。
- 备用引擎数用只读 `CountEnabledFallbacksReadOnly` 统计，镜像 `ProviderFallback.BuildPlan` 的条件（目录存在、Providers 已配置、启用、需 Key 时已填、付费引擎受 `FallbackAllowPaidProviders` 限制、去重/排除主引擎），**不调用 `GetProvider` 补建条目，不修改 settings**（旧测试“主引擎缺失 Providers 数量为 0”仍通过）。
- Notes 改为三段：计划请求 `planned`（扣除命中后的真实分块）；按重试 N 次（单引擎）上界 `planned×(1+retry)`；再计入 F 个已启用备用引擎最坏约 `worst` 个。明确标注为“重试×回退链上界；不含条数不匹配时的二分重试/限速等待；回退仅在可回退错误时发生”，删除原先“不含失败重试…按重试最坏”的自相矛盾表述。

### F-16 术语翻译可取消，保留进度/usage，不把取消当失败
- `TranslateGlossaryAsync` 在 `_cts` 为空时创建专用 `_glossaryCts`（`_cts` 存在时复用其 Token），传给 `GlossaryTranslator.TranslateAsync`；`OnTaskControlStopRequested` 同时取消 `_cts` 与 `_glossaryCts`，停止按钮对术语翻译立即生效。
- `catch (OperationCanceledException)`：不弹 `Ui.Error`、不计失败；从 Core 已写回的 `entries` 保存已完成术语（`Glossary.Save()` + `ReloadGlossary()`），并 `TrySaveSettings(..., showDialog:false)` + `RefreshStats()` 落盘 Core 已在 finally 入账的实际 usage；StatusText 为“术语翻译已取消（已停止后续批次；已填写的术语与实际用量已保存）”，若落盘失败会明确提示并写日志。`finally` 清理并 dispose 专用 CTS。
- 取消前已经返回响应的批次 usage 保留且只入账一次；取消瞬间尚未拿到响应的请求没有可入账 usage，符合 Core 现有口径。

### F-17 术语翻译费用按实际引擎显示
- `BuildGlossaryUsageText(result, primaryPs)`：只有 `FallbackUsed == false` 且 `UsedProviderIds` 恰为 1 个且等于当前主引擎 Id 时，才调用 `TranslationService.FormatUsage(..., primaryPs)` 显示主引擎估算费用。
- 回退/多引擎/实际非主引擎/只有失败尝试 usage（`UsedProviderIds` 为空）时：只显示真实 `Token 本轮 total（输入/输出/带 usage 次数）` + 实际完成引擎名称，并注明“未按主引擎单价估算费用（以服务商账单为准）”，不输出任何可能错误的费用数字。UI 弹窗/Status 均使用该文本。
- 限制：`GlossaryTranslator.Result` 仅有汇总 tokens 与成功引擎 Id 列表，没有按引擎拆分 usage，且 `GlossaryTranslator.cs` 不在本任务写作用域，故回退路径不给分摊费用（按任务允许的降级方案处理）。

### F-19 预估异步防抖，getter 不同步全量
- 绑定的 `TranslationEstimateText / TranslationEstimateDetailText / LastTranslationEstimate` getter 只读 `_estimateSync` 下的最近缓存；初始值为“估算中…（正在后台计算预估，不调用模型）”，不再同步调用 `BuildEstimateSignature/ComputeTranslationEstimate/PreviewChunks`。首次 getter 触发后台 `Task.Run` 刷新（初始延迟 60ms；已有缓存后 300ms 防抖），完成后通过绑定线程/Dispatcher 通知属性。
- 同一时刻只运行一个后台刷新；刷新进行中若又有 getter 读取（如项目加载后 `RefreshCommands` 反射读取属性），置 pending，结束后补跑一次，避免加载完成仍显示旧/0 值。已移除会吞掉加载后刷新的时间节流。
- 显式 `EstimateTranslationAsync(scope)` 改为后台 `Task.Run` 计算并 await 提交，仍返回完整结果；`RefreshTranslationEstimate(scope)` 用后台 `Task.Run(...).GetAwaiter().GetResult()` 同步等待（不在 UI 线程捕获上下文，避免死锁），保持旧调用兼容。`CommitEstimate` 用 generation + scope 校验丢弃过期结果；后台计算结束/任务收尾会清理签名并递增 generation。
- 缓存签名补充 Cache.Count、TM 开关/条目数/文件时间戳、语言、回退配置等；后台刷新与 `RefreshTranslationEstimate` 均只在后台线程做全量枚举/分块（getter 本身不枚举）。
- 限制：后台刷新读取的是当时的实时 Project/Settings/Glossary 引用，极端并发编辑下可能提交一次过渡态结果，下一次 getter 会再次刷新；未做大项目专项耗时基准（测试验证了 getter 首次读取 0ms 返回占位、后台完成后自动更新，以及修改单价后 getter 触发刷新自动更新费用）。XAML 绑定属性会在 `RefreshCommands` 反射调用 getter 时触发后台刷新，这是预期行为（不阻塞 UI）。

### F-21 暂停保存任务被跟踪，run 结束/停止 await
- `OnTaskGateDrained` 改为在 `_taskControlSync` 锁内创建并登记后台暂停保存任务到 `_pauseSaveTasks` 列表与 `_lastPauseSaveTask`，避免结束清理与 Drained 回调竞态漏跟踪；保留保存成功/失败计数与日志。
- `EndTaskControl` 改为 `async Task EndTaskControlAsync()`：先在锁内取走 gate/service/全部待等保存任务并清空任务态字段，摘下 gate.Drained 并 Reset，再 `await Task.WhenAll(pendingSaves)`（异常只记日志），之后才返回给 finally；既保证暂停保存真正落盘/失败计数完成，也避免暂停保存与最终保存/CTS 释放/ApplyFilter 乱序。任务收尾时仍记录本轮实测平均耗时、清空预估签名并通知状态。
- `StartQueueAsync` 与 `RunTranslationAsync` 的 finally 首行改为 `await EndTaskControlAsync()`；暂停中“停止”走 `_cts.Cancel()` 后同样在 finally 等待暂停保存结束。`OnClosing` 增加对当前 `TranslationPauseSaveTask` 的有界等待（最多 3 秒），降低关闭窗口截断暂停保存的风险。
- 限制：`OnClosing` 只等待暂停保存任务，不负责等待/取消正在运行的整个翻译任务（属 F-23 生命周期范围）；若暂停保存超过 3 秒，关闭不保证等待完成。`RequestTranslationSave`/`ProjectSaveQueue` 行为未改。

## 测试与证据

1. 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --nologo -v:q` → 0 个错误（既有警告未新增错误）。
2. 既有回归 harness：`dotnet run --project tools\task-control-test\TaskControlHarness.csproj -c Debug` → **通过 53 / 53，失败 0**（完整输出：`tools/quality-fixes-test/h5/regression-53-results.txt`）。
3. 新增 H5 低项 harness：`dotnet run --project tools\quality-fixes-test\h5\H5LowFixesHarness.csproj -c Debug` → **通过 32 / 32，失败 0**（完整输出：`tools/quality-fixes-test/h5/results.txt`；使用 `H5QF_WORK=tools\quality-fixes-test\h5\work` 隔离数据目录，最终工作目录已清理，仅保留源码与结果日志）。

新增 harness 覆盖的实测数值/场景：

- **F-14 TM**：16 条待译中 4 条命中（2 本项目 + 2 全局；错语言条目不计）→ `TmHits=4, CacheHits=0, ProviderSegments=12, PlannedRequests=6`；tokens 2,280/519（默认口径）、费用 0.008712；`HitCount` 前后均 0；服务请求数 0；设置/项目文件与内存项目快照不变。
- **F-14 缓存**：清空 TM、`CacheEnabled=true` 后写入 2 条真实 key 缓存 + 1 条错误 provider key → `CacheHits=2, PlannedRequests=7, ProviderSegments=14`，错引擎 key 不计；Cache.Count/缓存文件不变、HitCount 不变；Summary/Detail 含“已扣 TM/缓存命中”。
- **F-14 全命中/关闭**：16 条全命中 → `PlannedRequests=0, ProviderSegments=0, EstimatedTotalTokens=0, EstimatedCost=0, DurationText=无需请求`，HitCount 不变；TM 关闭 → 不扣（16 条/8 请求），Detail 注明“TM 已关闭”。
- **F-15**：`RetryCount=2`、启用 1 个备用（重复/未知/禁用条目排除）→ 8 计划 / 重试上界 24 / 最坏 48，Notes 三段文案一致且无旧“不含失败重试”矛盾；`RetryCount=50` → 钳 10，8×11×2=176；无备用 → 24；主引擎缺失裸 settings `Providers.Count=0`、预估零副作用；全程 0 模型请求。
- **F-16**：60 条术语、假服务 400ms/批；第一批 21 条完成、第二批在途时点停止 → 状态“术语翻译已取消（已停止后续批次；已填写的术语与实际用量已保存）”，`Ui.Errors.Count=0`；取消后内存术语 21 条、磁盘 glossary.json 实际有译文 21 条；磁盘与内存 usage 均为 300/150/1；请求数 2（未继续发后续批）；`_taskGate` 未占用情况下的专用 CTS 路径被实际覆盖。
- **F-17**（反射单测私有 `BuildGlossaryUsageText`）：仅主引擎（openai）成功 → 含“Token 本轮 300”与“估算费用 0.0012”；回退到 echo → 含 tokens+“本地测试（回显）”且不含“· 估算费用”；openai+echo 多引擎 → 含两者名称不含“· 估算费用”；非主引擎成功（未标 FallbackUsed）→ 同样不套主引擎单价。
- **F-19**：新建 VM 后首次 getter 测时 0ms，返回“估算中…（正在后台计算预估，不调用模型）”、`LastTranslationEstimate=null`；项目加载后后台刷新完成显示“待译约 16 条”；显式 `EstimateTranslationAsync`、同步 `RefreshTranslationEstimate` 均正确返回（后者 UI 线程不死锁）；修改单价后 getter 触发后台刷新自动更新为含“估算费用”，全程 0 模型请求。
- **F-21**：暂停后不等暂停保存立刻停止 → 停止收尾后 `TranslationPauseSaveTask=RanToCompletion`、成功保存计数 1、失败 0；终态 `TranslationTaskStateText=空闲`、状态“已停止翻译（已完成的部分已保存）”、磁盘 DoneCount 与内存一致（取消瞬间无已完成批时为 0/0，仍保证顺序与任务完成）。

## 风险与限制汇总

- 未修改写作用域之外文件；未改 `TranslationMemoryStore.cs`（用 `FindAll` 实现不增 HitCount 的只读预览）与 `GlossaryTranslator.cs`（回退费用无法按引擎拆分，改为只给真实 tokens+引擎名，不显示单一费用）。
- 预估的 TM/缓存命中是开跑前只读预测，不保证与运行时完全一致（期间库/缓存/术语变更）；缓存签名在 `UseGlossary=true` 且调用方未提供 Glossary 时保守不扣。
- F-19 只验证了 getter 不阻塞及小 fixture 行为，未做数十万段大项目的实机耗时基准；极端并发编辑下后台结果可能短暂滞后，下一次 getter 刷新会纠正。
- F-21 在 run 正常/取消结束的 finally 中保证等待全部暂停保存任务；`OnClosing` 仅做 3 秒有界等待，不覆盖整个运行中翻译的关闭生命周期（F-23/其它子任务）。
- 工作树中其它智能体并发修改（如 `MainViewModel.cs` F-18、H1/H2/H3 等文件）保持原样，未被本任务回退或修改。
