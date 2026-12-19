# GTBox 1.87.5 质量修复证据（质量审查 1.86–1.87 后续）

> 本文件由各修复子任务分节写入，主代理最后整理。当前包含 **F-06 / F-07** 两节（子智能体 `f06-f07-fix`，task-41）；**F-05** 详见 `f05-gamepatch-async.md`，**F-08** 详见 `f08-glossary-concurrency.md`。
> 基线：`E:\Downloads\DeepSeek\GTBox` main HEAD `8054f3e`（1.87.4）；未 commit/push、未改版本号、未 Release/签名，未接触 H 真实数据/真实外网/真实 Key。

## F-06 [Medium] 连通性自检取消/中途异常时，探针已入账 usage 未落盘

- **审查原发现**：`docs\evidence\quality-review-1.86-1.87-2026-12-20.md` F-06（L75-81）。
  原 `ProviderHealthChecker.ProbeAsync` 在 `catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }` 处直接跳过 `UsageLedger.Accumulate`；`CheckChainAsync` 只在正常返回后由 UI（`MainViewModel.ProviderHealth.cs`）`SaveSettingsDebounced(); RefreshStats();`，取消/后续异常的路径既不落盘也不刷新。
- **修改文件（仅 Core 后端）**：`src\GTBox.Core\Translation\ProviderReliability.cs`
  1. `ProbeAsync`（L345 起）把 `sw.Stop()`、`usageTracker.Record(ctx)`、`usageTracker.Flush()` 移入 `finally`：正常成功、失败（含 thinking_only/超时/网络错误）、**用户取消（OCE 重新抛出前）** 都先执行。每个探针有独立 `ProviderContext`，只在 `finally` 调用一次 `Record`，不会重复入账。
  2. 新增私有 `ProbeUsageTracker`（L456 起）：
     - `Record(ctx)`（L469）：`ctx.AccumulatedTotalTokens <= 0 && ctx.UsageResponseCount <= 0` 时不入账；否则调用 `UsageLedger.Accumulate(settings, ctx)` 一次；成功则置待落盘标记。
     - `Flush()`（L488）：原子消费待落盘标记（幂等，可重复调用无副作用）→ `UsageLedger.TryPersist(settings, "连通性自检保存探针 usage 总账")` **立即落盘**（`TryPersist` 内部只记日志不抛异常；失败保留标记待链退出时重试一次）→ 若调用方传入 `onUsageChanged` 则同步回调通知刷新统计；回调异常只记日志，不打断探测、不掩盖取消/原始异常。
  3. `CheckChainAsync` 公开签名追加**可选尾参** `Action<AppSettings>? onUsageChanged = null`（L316）：旧 2/3 参调用（`provider-fallback-test`、旧调用方）完全兼容。链路 `finally`（L355）再调用一次 `usageTracker.Flush()` 兜底。
  4. 新增 `internal` 重载（L322，仅 `InternalsVisibleTo("GTBox")` 的隔离 harness 使用）允许注入探针 provider 工厂，用于确定性模拟“探针已写入 usage 后被取消 / 后续探针抛异常”；生产路径仍走 `TranslationProviders.Create`。
- **UI 刷新统计接线（主代理负责，已在工作树验证兼容）**：`MainViewModel.ProviderHealth.cs` 调用 `CheckChainAsync(Settings, http, token, _ => RefreshStats())`；由于 Core 在取消/异常路径的 `finally` 也会调用回调，界面统计可随之刷新（Core 自身已负责落盘，不依赖该回调）。
- **隔离验证**（`tools\quality-fixes-test\f06-f07\`，`AssemblyName=GTBox`，仅引用 `GTBox.Core`；临时 AppPaths 目录 + 本机 127.0.0.1 回环桩，无外网/真实 Key）：
  - `F-06 正常链`：主 openai 桩返回 usage 11/7/18 → 内存总账 11/7/1、磁盘 `settings.json` 11/7/1（Core 自行落盘）、回调 1 次、逐项结果/显示文本不变。
  - `F-06 链中途取消`（真实 HTTP 路径）：主 openai 成功带 usage 后，备用 LibreTranslate 请求到达慢桩时取消 → `CheckChainAsync` 抛 `OperationCanceledException`；首探针 11/7/1 已落盘、回调 1 次、备用仅 1 次请求。
  - `F-06 被取消探针已拿到 usage`：主探针 11/7/18，备探针 `AddUsage(30,20,50)` 后 `Task.Delay(∞, ct)` 被取消 → 总账与磁盘均为 41/27/2（取消探针的 30/20 恰好入账一次）、回调 2 次、两 provider 各调用 1 次。
  - `F-06 后续探针抛异常`：第二探针在 try 前抛 `InvalidOperationException` → 异常继续向上传播，首探针 21/9/1 在内存与磁盘均保留、回调 1 次。
  - `F-06 宿主回调抛异常`：探测仍正常返回、usage 11/7/1 落盘、回调仅 1 次且不向外抛。
  - `F-06 无 usage 探针`：Echo 探针不写 `settings.json`、不触发回调。
  - `F-06 失败探针带 usage`：thinking_only 判不可用但 50/10/60 入账落盘、回调 1 次。

## F-07 [Medium] 回退成功后返回/浮窗 tokens 只含最后一次成功尝试，实际总账含失败尝试

- **审查原发现**：`docs\evidence\quality-review-1.86-1.87-2026-12-20.md` F-07（L83-89）；PoC D：`tools\quality-review-20261220\QualityReviewPoC\Program.cs` L120-190（主 openai 返回 `usage 50/10/60` + 空正文 → thinking_only 失败已入账；备用 Libre 成功无 usage；旧 `TotalTokens=0`，总账 60）。
- **修改文件（仅 Core 后端）**：`src\GTBox.Core\Server\LocalTranslationServer.cs`
  1. `ServerTranslationResult`（L253 起）追加 4 个 **init 可选属性**，不改位置参数、不加构造参数：
     - `BilledPromptTokens`（L270）：本次请求所有实际入账尝试的 prompt tokens 合计；
     - `BilledCompletionTokens`（L272）：所有实际入账尝试的 completion tokens 合计；
     - `BilledTotalTokens`（L274）：所有实际入账尝试的有效 total tokens 合计（单次 `total_tokens` 缺失/为 0 时按 prompt+completion 兜底，与 `UsageLedger.Accumulate` 口径一致）；
     - `BilledRequests`（L276）：实际入账的 usage 响应条数合计（对应总账 `UsageRequestsTotal` 的本次增量）。
     旧 `PromptTokens/CompletionTokens/TotalTokens` 语义**保持不变**（仍为最后一次尝试；兼容旧 6 参构造、解构、`with` 与旧断言），默认 `Billed*` 全为 0。
  2. `TranslateOneWithUsageAsync` 新增本次请求级累加器 `billedPrompt/billedCompletion/billedTotal/billedRequests`（L350）；每次尝试的 `finally` 仍先更新旧 `up/uc/ut` 并调用 `RecordServerUsage(ctx)`（L416），由其返回“本次是否真的入账”（`UsageLedger.Accumulate` 返回值，L549）；仅当实际入账时把该 ctx 的 prompt/completion/有效 total/`UsageResponseCount` 累加到 `Billed*`，因此与总账增量严格一致、不把未入账的 0-usage 尝试算进去。
  3. 所有在尝试开始后的返回点（预算熔断失败、取消失败、全链失败、回退成功、外层异常兜底）均带上 `Billed*`；缓存命中/空文本/入口预算拦截等未发起尝试的返回点保持默认 0。
  4. **未改** `/v1/chat/completions` 的 `usage` JSON 契约（仍为旧字段/最后一次尝试），保持既有已知限制与旧测试兼容；**未改** `TranslationService.cs`、`App/Views/Shell/MainViewModel`（UI 展示由主代理接线）。
- **隔离验证**（同一 harness）：
  - `PoC D`：主空正文带 usage 60 → 备用 Libre 成功无 usage；`Ok=True FallbackUsed=True Attempts=2 FallbackAttempts=1`；旧字段 `0/0/0`；`Billed=50/10/60、BilledRequests=1`；总账 50/10/1 cumulative=60、回调 1 次。
  - `兼容`：旧 6 参构造 + 解构 `(true,"t","",1,2,3)`、`with` 均可用；旧字段仍 1/2/3，新 `Billed*` 默认 0/0/0/0。
  - `单次成功`：usage 11/7/18 → 旧字段与 `Billed*` 均为 11/7/18、`BilledRequests=1`，总账只记一组。
  - `全链失败`：主失败带 usage 60 + 备用 500 无 usage → 旧字段=最后尝试 0/0/0；`Billed=50/10/60/1`；错误摘要含主/备两段。
  - `total 缺失兜底`：主 `50/10/0` 失败 → 备用 Echo 成功；`BilledTotal=60`（按 p+c），总账 50/10/1。
  - `预算熔断`：主失败 usage 80/25/105 推过预算 100 → 备用 0 请求；旧字段与 `Billed*` 均为 80/25/105/1，回调 1 次。
  - `在途取消（无 usage）`：快速失败、不尝试备用，旧字段与 `Billed*` 全 0、无回调。
  - `空文本/缓存命中/入口预算拦截`：均 `Billed*` 全 0；仅首次真实请求入账 11/7/18 一次，缓存命中旧字段也保持 0。

## 验收结果（2026-12-20，本机隔离运行）

| 检查 | 结果 |
|---|---|
| `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug` | **0 错误**（21 警告，均为既有/非本次改动） |
| `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` | **0 错误**（21 警告；含主代理并行写入的 App 接线） |
| `tools\quality-fixes-test\f06-f07`（新增） | **15/15 passed**，输出见 `tools\quality-fixes-test\f06-f07\results.txt` |
| `tools\provider-fallback-test`（既有回归，未改其文件） | **37/37 passed**，exit 0 |
| `tools\local-fallback-test`（既有回归，未改其文件） | **43/43 passed**，exit 0 |

复跑命令：

```powershell
dotnet run --project tools\quality-fixes-test\f06-f07\F06F07FixTest.csproj -c Debug
dotnet run --project tools\provider-fallback-test\ProviderFallbackTest.csproj -c Debug
dotnet run --project tools\local-fallback-test\LocalFallbackTest.csproj -c Debug
```

## 备注 / 交接

- F-06：Core 已保证“入账即落盘”，不再依赖上层保存时机；`onUsageChanged` 仅作 UI 刷新统计通知。若 WPF 下需要确保 `RefreshStats()` 在 UI 线程执行，由主代理在 `MainViewModel.ProviderHealth.cs` 回调内用 Dispatcher 包装（当前工作树实现直接调用；`await` 默认捕获 UI 同步上下文，通常已在 UI 线程）。
- F-07：主代理已在工作树把 `ClipboardTranslateResult` / `OcrTranslateResult` 接到 `Billed*` 并在浮窗状态行使用 `BilledTotalTokens`；本子任务未改这些文件。`/v1/chat/completions` 的 `usage` 仍返回旧字段（1.86.1 已列已知限制），本次未改其契约。
- 本次未 commit/push/Release/签名，未改版本号、XAML、Shell、MainViewModel、`TranslationService.cs`、`GamePatch.cs`、`AssetPack.cs`；新增/修改仅限 task-41 写作用域：`ProviderReliability.cs`、`LocalTranslationServer.cs`、`tools\quality-fixes-test\f06-f07\*`、本证据文件。
