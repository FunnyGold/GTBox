# P0/H5：翻译任务暂停/继续 + 开跑前费用/时长预估（后端 + VM API）证据报告

- 日期：2026-12-19
- 基线：`1.85.43` HEAD `1ec06e2`（未改版本号、未 commit/push/Release、未签名）
- 负责子智能体：`h5-task-control-dev`（task-29）
- 状态：**实现完成；App 构建成功（0 error）；独立隔离 harness 53/53 PASS**（见 `tools/task-control-test/results.txt` 与 `tools/task-control-test/work/evidence/run.log`）

## 1. 交付文件

| 文件 | 说明 |
| --- | --- |
| `src/GTBox.Core/Translation/TranslationTaskGate.cs`（新增） | 暂停门：Pause/Resume/EnterAsync/Exit/WaitWhilePausedAsync/Reset；暂停只挂起不取消，取消立即抛 OCE；在途批次归零时触发 Drained |
| `src/GTBox.Core/Translation/TranslationEstimator.cs`（新增） | 纯只读预估器 `TranslationEstimator.Estimate(...)` + 结果 DTO `TranslationEstimate`；不调模型/不写设置/不写项目 |
| `src/GTBox.App/MainViewModel.TaskControl.cs`（新增） | H5 全部 VM 命令/属性/预估逻辑，集中在 partial，主类只插接线行 |
| `src/GTBox.App/MainViewModel.cs`（共享，仅 8 行插行） | 见 §3 |
| `src/GTBox.Core/Translation/TranslationService.cs`（共享，仅 H5 小 hunk，与 asset-pack-dev TM hunk 共存） | 见 §3 |
| `tools/task-control-test/`（新增） | 自包含隔离 harness：`Program.cs`、`TaskControlHarness.csproj`、`results.txt`、`work/evidence/run.log` |
| `docs/evidence/p0-h5-pause-estimate.md` | 本报告 |

未修改 XAML/Shell/SelfTest.cs；未注册自定义 selftest；未触碰 H/真实数据/外网/真实 Key。

## 2. 公开 VM 命令/属性与语义（供主代理 UI 绑定）

### 2.1 暂停/继续状态与命令
- `TogglePauseTranslationCommand`（`RelayCommand`）：运行中（未暂停）点击 = 请求暂停；暂停中点击 = 继续；`CanExecute = CanPauseTranslation || CanResumeTranslation`。**主代理 UI 已按此接线**。
- `IsTranslationPaused`（bool）/ 别名 `TranslationPaused`：暂停门已关闭（可能仍有在途批在收尾，此时 `TranslationTaskStateText` 显示“正在暂停：等待 N 个在途请求收尾…”）。
- `IsTranslationTaskRunning`：是否有受控任务运行（单项目翻译或队列）；取消中不算。
- `CanPauseTranslation` / `CanResumeTranslation`（bool），别名 `CanPause` / `CanResume`。
- `TranslationTaskStateText`（string）：`空闲` / `翻译进行中` / `队列进行中` / `翻译正在暂停：等待 N 个在途请求收尾…` / `翻译已暂停（在途请求已收尾，已译结果已保存）` / `翻译已暂停：累计 token 已达预算上限，无法继续（…）` / `正在停止…`（队列同理带“队列”前缀）。
- `PauseTranslation()` / `ResumeTranslation()` / `TogglePauseTranslation()`：公开方法；`ResumeTranslation` 在预算已达时**拒绝继续并保持暂停**，`Ui.Info` 说明原因（提高预算/清零累计后再继续，或点「停止」结束且保存已译部分）。
- `TranslationPauseSaveCount` / `TranslationPauseSaveFailures` / `TranslationPauseSaveTask`：暂停落盘诊断（自测/日志）。

### 2.2 暂停语义（真实生效，非取消重来）
- 暂停只关“尚未开始的新批次”的闸门；**在途批次完整收尾**（含其结果写回、缓存、耗时记录，以及该批内部的重试/回退尝试）。
- 在途批次收尾后，后台调用 `RequestTranslationSave(project, Cache, "paused")` 把已译部分真实落盘（ProjectSaveQueue + cache）；落盘成功后才把状态文案标为“已译结果已保存”。
- 继续时放行的仍是同一轮 `RunAsync` 里尚未执行的批次任务：已完成批次只执行一次，不会重译、不会重复发请求、不会重复计费；`usage` 仍只在整轮 RunAsync 的 finally（`RunTranslationWithUsageAccountingAsync`）入账一次，暂停保存不碰账本。
- 停止/取消不走暂停门：`Stop()` 仍 `_cts.Cancel()`；暂停门等待者带 `runCt` 取消令牌，立即以 `OperationCanceledException` 退出并走既有取消保存分支。
- 队列：`StartQueueAsync` 在创建 service 后挂同一套暂停门；每项开始前 `await WaitTaskControlGateAsync`；每项项目设给落盘回调；翻译项进行中暂停同样“在途批收尾→落盘→继续续跑”。纯回写/自动回写项不被中途打断（见 §5 限制）。
- 覆盖路径：单项目翻译（全部未翻译 / 当前地图 / 连翻范围 / 到地图尾 / 术语按 id 重译 都走 `RunTranslationAsync`）与队列中的翻译项；整包翻译 `WholePackTranslateAsync` 内部走 `TranslateAsync → RunTranslationAsync`，因此自动受控。

### 2.3 开跑前预估（只读，无费用）
- `EstimateTranslationAsync(string? scope = null)` → `Task<TranslationEstimate>`；`RefreshTranslationEstimate(scope)` 同步版；`EstimateTranslationCommand`（`AsyncRelayCommand`，`CanExecute = Project != null`，主代理 UI 已接线）；命令执行时不占用任务状态栏（`Busy` 时不动 `StatusText`）。
- 绑定文本：
  - `TranslationEstimateText`（一行摘要，别名字段 `TranslationEstimateSummary`）
  - `TranslationEstimateDetailText`（多行明细 + 假设/不确定性）
  - `LastTranslationEstimate`（结构化 `TranslationEstimate`：`PendingSegments`、`PendingChars`、`PlannedRequests`、`WorstCaseRequests`、`EstimatedPromptTokens`、`EstimatedCompletionTokens`、`EstimatedTotalTokens`、`HasPrice`、`EstimatedCost`、`CostText`、`TokenBasis`（`history`/`default`）、`EstimatedSeconds`、`DurationText`、`BudgetState`（`off`/`ok`/`tight`/`reached`）、`BudgetReached`、`BudgetWouldExceed`、`BudgetText`、`SummaryText`、`DetailText`、`Notes`）
  - 首次读取任一文本属性会自动计算并缓存；指纹含待译集合/主引擎/单价/批量/上下文/并发/重试/预算/历史 usage/上次实测耗时，变化才重算。
- `scope`：`null`/`"all"`/`"translate"`/`"pending"` = 全部未翻译（按当前 `Settings.ContextScope`）；`"map"`/`"currentMap"` = 当前选中地图；`"wholePack"`/`"file"`/`"pack"` = 整包（强制 file 分块）。
- 估计公式（公开常量在 `TranslationEstimator`）：
  - **请求数** `PlannedRequests`：用 `TranslationService.PreviewChunks` 同一分块规则：`batchSize = max(1, min(BatchOverride>0 ? BatchOverride : provider.MaxBatchSize, 20))`，`maxChars = MaxCharsPerRequest>0 ? … : 2000`，当前/传入上下文范围；`WorstCaseRequests = PlannedRequests × (1 + RetryCount)` 仅作上界提示。
  - **tokens**：若 `UsageRequestsTotal > 0` 且 `UsagePromptTokensTotal + UsageCompletionTokensTotal > 0` → `history`：`ceil(历史输入均值/请求 × 计划请求数)`、`ceil(历史输出均值/请求 × 计划请求数)`；否则 `default` 保守默认：输入 `ceil(chars×1.2 + 计划请求数×320)`，输出 `ceil(chars×1.25 + 计划请求数×24)`。`chars` 为待译条目 `Original.Length` 之和。
  - **费用**：`(promptTokens×PromptPricePerMillion + completionTokens×CompletionPricePerMillion)/1_000_000`，货币单位与设置里填写的单价一致（未做汇率换算）。**当前主引擎输入/输出单价都为 0 → `HasPrice=false`、`EstimatedCost=null`、文案“费用未知（未配置单价）”，不显示 0 元**；仅单侧单价 >0 时只计该侧并注明“估算偏低”。
  - **耗时粗估**：`计划请求数 ÷ min(并发 ÷ 单请求耗时, RequestsPerSecond) + 单请求耗时`；单请求耗时优先用本 VM 上次成功跑完的 `ChunkTimings` 均值（仅内存，不落盘），否则默认：openai 8s、mymemory 1.5s、deepl 1.5s、google 1s、libretranslate 3s、echo 0.05s、其它 8s。
  - **预算标注**：按 `UsageLedger` 同口径（累计输入+输出 vs `UsageBudgetTokens`），`reached` 标“已达 token 预算上限…会被阻止”，`tight` 标“预计本轮后超过预算（运行中达到上限即熔断）”。
- 零副作用保证：预估不调用 `TranslationProviders.Create` 的请求方法、不访问网络、不写 `settings.json`/项目/缓存/账本；只读查 provider 配置（缺失时用临时 `ProviderSettings`，**不会像 `GetProvider` 那样向 `Providers` 添加条目**）——harness 用设置/项目全量快照、项目文件 SHA256、服务请求数、缺失 provider 的 `Providers.Count==0` 实测验证。

### 2.4 与 H4 的兼容
- 暂停不改 `_cts`、不重置 `RunTotalTokens`/`BudgetStopped`/`Fallback*`；在途响应仍走 `AccumulateUsage → CheckBudgetAfterUsage`。若在途响应在暂停期间把预算吃满，服务层 `budgetCts.Cancel()` 会取消 `runCt`，暂停门等待者立即 OCE 退出，VM 走既有预算熔断文案“已达 token 预算上限，已停止翻译（已完成的部分已保存）”，不会卡在暂停。
- 预算已达时点继续：`ResumeTranslation` 用 `UsageLedger.IsBudgetReached(Settings, service.RunTotalTokens)` 预检并拒绝，任务保持暂停、无新请求、`Ui.Info` 提示原因；提高预算/清零累计后再次继续即可。
- 服务层在暂停门放行后额外做一次预算预检（`UsageLedger.IsBudgetReached(settings, RunTotalTokens)`），即使暂停期间账本被其它途径耗尽或用户调低上限，也绝不会在恢复后发出新批（`BudgetStopped=true` + OCE，沿用 H4 预算文案）。
- 回退链：暂停只拦新批；在途批内部的主引擎失败→备用引擎回退照常收尾（H4 语义），不新发主引擎请求；暂停期间达到预算时拒绝继续，不触发回退；失败主引擎没有 usage 时不虚增账本。取消/预算时服务层原有的“不回退”判断链路未改动。
- 停止与暂停互斥：暂停态点 `Stop` 立即退出（实测 70ms/22ms << 1500ms 阈值），状态为“已停止翻译（已完成的部分已保存）”，不是完成也不是暂停；已译部分落盘、usage 仅按实际完成的响应入账一次。

## 3. 共享文件最小改动（已获 lead 批准；仅插行/小 hunk）

### `src/GTBox.Core/Translation/TranslationService.cs`
- L1174-1178：新增 2 个可注入属性（默认 null → 旧行为完全不变）：
  - `public Func<CancellationToken, Task>? BeforeBatchAsync { get; set; }`
  - `public Action? AfterBatch { get; set; }`
- L1516-1541：chunk 任务 `try` 开头：`if (BeforeBatchAsync is { } beforeBatch) { await beforeBatch(runCt); passedBatchGate = true; runCt.ThrowIfCancellationRequested(); if (UsageLedger.IsBudgetReached(settings, RunTotalTokens)) { BudgetStopped=true; budgetCts.Cancel(); throw OCE(...); } }`；“请求 N 出发”进度上报移到闸门之后（暂停时不会虚报出发）。
- L1810-1817：chunk `finally` 末尾（结果写回/缓存/耗时/periodic checkpoint 之后）：`if (passedBatchGate) { try { AfterBatch?.Invoke(); } catch (Exception ex) { Log.Warn(...); } }`。
- 与 `asset-pack-dev` 的 TM 钩子（`MemoryStore/TmHitCount/_runTmHits` 与缓存前 TM 命中 continue）经 `git diff` 核对均保留，互不覆盖；本文件 `git diff` 仅含 TM hunk + 上述 H5 hunk。

### `src/GTBox.App/MainViewModel.cs`（仅新增 8 行，无删除/重写）
| 行号 | 位置 | 插入内容 |
| --- | --- | --- |
| 2296 | `StartQueueAsync` 创建 `service` 后 | `BeginTaskControl(service, null);` |
| 2304 | 队列 `foreach` 顶部 `ThrowIfCancellationRequested` 后 | `await WaitTaskControlGateAsync(_cts.Token);` |
| 2323 | 队列项取得 `project` 后 | `SetTaskControlProject(project);` |
| 2429 | 队列 `finally` 首行 | `EndTaskControl();` |
| 2454 | `RunTranslationAsync` 创建 `service` 后 | `BeginTaskControl(service, project);` |
| 2524 | `RunTranslationAsync` `finally` 首行 | `EndTaskControl();` |
| 2542 | `Stop()` 首行 | `OnTaskControlStopRequested();`（内部先 `_cts?.Cancel()`，其后原有 `_cts?.Cancel()` 幂等） |

## 4. 测试证据

### 4.1 构建
- `dotnet build src/GTBox.App/GTBox.App.csproj -c Debug` → **已成功生成，0 个错误**（在 asset-pack-dev 已修改 TranslationService.cs 的工作树上构建；H5 最终修复后再次构建仍 0 错误）。
- `dotnet build tools/task-control-test/TaskControlHarness.csproj -c Debug` → 0 错误。
- 本次未由 H5 子代理执行完整既有 SelfTest；主代理集成时请与其它子任务一起跑一次全量。

### 4.2 隔离 harness（自包含，不依赖审计大样本/外网/真实 Key）
- 位置：`tools/task-control-test/Program.cs`；运行环境变量 `H5_WORK=<tools\task-control-test\work>`；真实 `MainViewModel` + WPF Dispatcher + 本地假 OpenAI-compatible `HttpListener`（`http://127.0.0.1:<临时端口>/v1`，假 Bearer `sk-local-fake-not-a-secret`）。
- 夹具：自建 `library.json`/`settings.json`/`h5-fixture.project.json`/最小 MV 目录（`www/data/MapInfos.json` 等），16 条日文短句（Map001 12 条 + Map002 4 条）；批大小 2、并发 2、`RetryCount=0`、`ContextScope=off`、缓存/术语表关。
- 原始结果：`tools/task-control-test/results.txt`（完整 53 行 PASS/FAIL 输出 + 中间状态采样），`work/evidence/run.log` 为程序内同步落盘副本；`work/` 是每次运行清理重建的隔离临时数据。
- 汇总行：`汇总：通过 53 / 53，失败 0`，进程 exit code 0。

关键断言与原始数据（节选）：
1. 预估只读/语义（16 条、384 字符、批 2 → 8 个计划请求）
   - 无单价：`待译约 16 条 / 384 字符 · 计划请求 8 个 · 预计 3,693 tokens（输入约 3,021 / 输出约 672） · 费用未知（未配置单价） · 粗估耗时 约 40 秒 · 依据：保守默认（估算值，非报价）`；`HasPrice=false / EstimatedCost=null`；服务请求数 0；设置/项目快照与项目文件 SHA256 前后一致。
   - 有单价（输入 2、输出 8 /百万）：`cost=0.011418 exp=0.011418`；历史均值（10 请求、输入 2000/输出 1000）→ `prompt=1600 completion=800 cost=0.0096`，账本不变；预算已达标注 `累计 token 已达预算上限（3,000 / 2,000）`；整包 scope → `planned=2`；缺失 provider 预估后 `providers=0`。
2. 单项目暂停两次→继续完成（服务端每次延迟 400ms，返回 usage=输入 120/输出 60）
   - 暂停1：`requests=2 active=2 done=0 state=正在暂停：等待 2 个在途请求收尾…`；落盘后 `state=已暂停（在途请求已收尾，已译结果已保存）`；`completed=2 aborted=0 requests=2`；等待 850ms 后 `requests=2 done=4`；磁盘 `disk=4 mem=4`；暂停保存后账本仍 `0/0/0`。
   - 恢复后第二次暂停：`requests=6 state=已暂停（在途请求已收尾，已译结果已保存）`，落盘后等待 750ms 请求不增长。
   - 继续到完成：`翻译完成：16/16（8 个请求，最慢 1.4s …）`；`requests=8 done=16`，8 批×2 条=16 条、原文 distinct=16（各出现一次）；账本 `prompt=960 completion=480 requests=8 pauseSaves=2`（恰好一次）；磁盘 16 条；完成后 `state=空闲`，再预估待译 0/请求 0。
3. 队列模式（地图一 12 条 + 地图二 4 条）
   - 暂停落盘：`req=2 done=4 state=队列已暂停（在途请求已收尾，已译结果已保存）`，`disk=4 mem=4`，850ms 不增长。
   - 继续完成：`Status=队列执行完成`，两项状态均“完成（…）”，`requests=8 done=16`，总 16 条无重复，账本 `960/480/8`，结束 `state=空闲`。
4. 取消/停止
   - 暂停中停止：`70ms Status=已停止翻译（已完成的部分已保存）`，状态“空闲”，不再发新请求，`disk=4 mem=4`，账本 `240/120/2`。
   - 在途慢请求（2.2s 延迟）直接停止：`22ms` 退出，终态空闲无残留暂停态。
5. 暂停 ∩ 预算
   - 暂停后把预算设为 1（在途已产生 run tokens 360）：继续被拒绝，`state=翻译已暂停：累计 token 已达预算上限，无法继续（…）`、`status=已达 token 预算上限，无法继续（任务保持暂停）`、`Ui.Info` 含说明，700ms 后 `requests=2 done=4` 不变；把预算清零后再继续 → `done=16 requests=8 ledger=960/480`。
   - 单在途批（并发 1、预算 180、响应 usage 恰 180）暂停后由在途响应触发服务层熔断：`requests=1 done=2`、`Status=已达 token 预算上限，已停止翻译（已完成的部分已保存）`、磁盘 2 条、账本 `120/60/1` 一次。
6. 暂停 ∩ 回退链（主引擎假服务固定 500，备用 `echo`）
   - 暂停落盘后 `requests=2 failed=2 done=4 state=翻译已暂停（在途请求已收尾，已译结果已保存）`，700ms 内不再发主引擎请求；暂停期间用累计账本模拟预算已达 → 拒绝继续，`requests=2` 不变；解除后继续 → 全部 16 条由备用引擎补齐、`requests=8 fail=8`、无重复、失败主引擎无 usage 虚增（`ledger=0/0/0`）。

## 5. 限制与残余（如实声明）

1. **暂停粒度是批次**：一个已越过闸门的批次（含其内部重试、二分重试、主→备回退）会完整收尾后才停；若单批内部重试/回退耗时较长，暂停生效时间等于该批收尾时间。不会发“新批/新项”。
2. **队列回写项**：队列中 `Mode="apply"` 的纯回写项、以及翻译项完成后的 `AutoApplyAfterQueue` 自动回写，暂停门不打断它们；队列暂停在下一个项开始前/下一批发出前生效。回写项进行中点击暂停，可能等到下一项顶部才进入暂停态（此时若在途批已归零会立即标暂停并做一次无害的当前项目保存）。
3. **未接入暂停门的路径**：`TrialAsync` 试翻、`MainViewModel.External.cs` 外部文件翻译、术语候选/术语批量扫描翻译、本机实时翻译服务（`LocalTranslationServer`）——这些不走 `RunTranslationAsync/StartQueueAsync` 的 `TranslationService` 实例，本次未接暂停/预估；如需覆盖可后续复用 `TranslationTaskGate`/`TranslationEstimator`。
4. **预估不是报价**：请求数不含重试/回退/二分重试（仅给出 `WorstCaseRequests` 上界）；历史 usage 均值来自全局累计账本，可能混合不同模型/批量/缓存命中率；默认 tokens 口径为固定保守系数，未计术语表/上下文提示的额外输入与思考模型输出；耗时的“上次实测均值”仅本次进程内、内存保存，且不区分模型/批量，默认延迟表是经验假设；未做汇率换算，费用货币同设置里的单价。
5. **保存失败路径**：harness 未直接注入 `ProjectSaveFailedException`/磁盘写满；暂停保存失败只会记日志并计 `TranslationPauseSaveFailures`，不把暂停变成取消，继续/停止时服务层仍会再次 checkpoint（失败由既有 H4/保存失败链路抛 `ProjectSaveFailedException`，翻译服务最终保存与 usage 入账仍只走 finally 一次）。既有 H4/计费回归由对应 harness 覆盖，**本轮我未重跑**；主代理集成时建议连同全量 SelfTest 再跑一次。
6. **UI**：主代理已按 `TogglePauseTranslationCommand` / `TranslationTaskStateText` / `EstimateTranslationCommand` 接线；建议：
   - 按钮 Content 绑定 `TranslationTaskStateText` 或 `IsTranslationPaused`：暂停态显示“继续”，运行中显示“暂停”；`CanPauseTranslation || CanResumeTranslation` 控制可用（可直接绑 `TogglePauseTranslationCommand`）。
   - 确认弹窗/开跑前展示 `TranslationEstimateDetailText`（或 `TranslationEstimateText`），预算 `BudgetState=reached` 时禁用确认并提示；`BudgetState=tight` 时提示运行中将熔断。
   - 任务进行中可在状态栏显示 `TranslationTaskStateText`（与主类 `StatusText` 并存，暂停保存完成会刷新为“已暂停（…已保存）”）。
7. `MainViewModel.cs` 只插了上表 8 行；若后续其它子代理同时改同一文件请按行合并，勿覆盖。

## 6. 复现

```powershell
# 1) 构建 App（会产出 GTBox.dll / GTBox.Core.dll 供 harness 引用）
dotnet build src\GTBox.App\GTBox.App.csproj -c Debug
# 2) 构建并运行隔离 harness（只用 127.0.0.1 假服务与 tools\task-control-test\work 隔离数据）
dotnet build tools\task-control-test\TaskControlHarness.csproj -c Debug
$env:H5_WORK = (Resolve-Path tools\task-control-test).Path + '\work'
& tools\task-control-test\bin\Debug\net10.0-windows10.0.19041.0\TaskControlHarness.exe | Tee-Object tools\task-control-test\results.txt
```
