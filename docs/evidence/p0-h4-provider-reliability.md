# P0 H4 翻译可靠性：多 Provider 回退链 + 预算熔断 + 连通性自检（1.85.42 工作副本）

- 日期：2026-12-19
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 HEAD `1cbb1bc`，版本号保持 `1.85.42`，**未 commit/push/Release、未签名证书、未改版本号**。
- 执行人：provider-reliability-dev（task-27）
- 范围：Core 翻译层（`Translation/`、`AppEnvironment.cs`）、App 的 `MainViewModel.GlossaryExtra.cs` + 新增 `MainViewModel.ProviderHealth.cs`；未改 Shell/XAML、`MainViewModel.cs`、`SelfTest.cs`、`LocalTranslationServer.cs`。
- 真实验证：本地 127.0.0.1 假 OpenAI 兼容 / LibreTranslate / MyMemory 服务（`TcpListener`，无管理员权限/URL ACL 依赖、无真实外网/真实 API Key）；独立 harness **37/37 通过**；既有 P1 计费 harness **33/33 通过**；Core/App Release 构建 **0 错误**；**未运行 App GUI 与整包 SelfTest**（见“限制/未验证”）。

---

## 一、改动文件

| 文件 | 改动 |
|---|---|
| `src/GTBox.Core/AppEnvironment.cs` | `AppSettings` 新增 `FallbackProviderIds`（默认空列表）与 `FallbackAllowPaidProviders`（默认 false）；`SettingsStore.Load` 把缺失/`null` 列表归一为空列表（`:253`、`:258`、`:414`） |
| `src/GTBox.Core/Translation/ProviderReliability.cs`（新增） | `ProviderPlan`/`ProviderSkipInfo`、`ProviderFallback`（计划解析、错误分类、回退/重试判断、摘要清洗）、`ProviderProbeResult`、`ProviderHealthChecker.CheckChainAsync` 连通性自检 |
| `src/GTBox.Core/Translation/Providers.cs` | `TranslationException` 新增 `HttpStatus`（可选参数，旧构造调用兼容）；OpenAI 兼容：HttpClient 超时/连接失败/HTTP 状态/非 JSON/非对象响应/usage 字段容错均结构化；MyMemory/DeepL/LibreTranslate/Google 失败补 `FailureKind`+`HttpStatus` |
| `src/GTBox.Core/Translation/TranslationService.cs` | 按批回退链；错误分类驱动重试/二分/回退；回退每次尝试独立上下文并累计真实 usage；回退前预算预检；诊断属性 `FallbackUsed/FallbackConfigured/FallbackSwitchCount/ServedProviderIds/PrimaryProviderId`；进度/日志/完成文案记录回退 |
| `src/GTBox.Core/Translation/GlossaryTranslator.cs` | 新增 `AppSettings` 重载（推荐入口）与可选 `billing`/`fallbackProviders` 参数（旧 8 参签名保留）；预算预检/逐批熔断、真实 usage 入账（含失败尝试）、回退、`Deferred` 计数、`Result` 扩展字段 |
| `src/GTBox.App/MainViewModel.GlossaryExtra.cs` | 术语翻译改走 `GlossaryTranslator.TranslateAsync(entries, Settings, …)`；预算提示/回退引擎/usage 摘要写入状态与弹窗；usage 落盘刷新 |
| `src/GTBox.App/MainViewModel.ProviderHealth.cs`（新增） | 设置页绑定的 VM 属性/命令：`FallbackProviderIdsText`、`FallbackAllowPaidProviders`、`FallbackChainSummaryText`、`CheckProviderChainCommand`、`ProviderHealthText`、`NotifyFallbackSettingsChanged()`、`CheckProviderChainAsync()`；命令懒初始化，**无需改 `MainViewModel.cs` 构造函数** |
| `tools/provider-fallback-test/`（新增） | 独立 harness（`ProviderFallbackTest.csproj` + `Program.cs` + `results.txt`） |

> `MainViewModel.Usage.cs` 经核对无需改动（主链路 usage 仍经 `RunTranslationWithUsageAccountingAsync`→`UsageLedger.Accumulate` 只记一次；其摘要函数位于不可改的 `MainViewModel.cs`，见“UI 建议”）。

---

## 二、配置与行为

### 1. 配置（`AppSettings` / 设置页）

```jsonc
{
  "FallbackProviderIds": ["echo", "mymemory"], // 默认 []，顺序即尝试顺序；旧 JSON 缺字段/null 均兼容
  "FallbackAllowPaidProviders": false          // 默认 false：不静默回退到可能计费的引擎
}
```

- **默认 `FallbackProviderIds` 为空 → 回退链只有主引擎，正常路径与旧版一致**（含进度文案、usage、thinking/max_tokens 自愈、原有重试与二分）。
- `ProviderFallback.BuildPlan(settings)` 逐项过滤并写 `Skipped`（原因给 UI/自检展示）：
  - 空/重复 Id、未知 Id、`Providers` 中不存在、`Enabled=false`、需 Key 但 `ApiKey` 为空 → 跳过；
  - 与主引擎相同或重复 → 跳过；
  - **可能计费的判定**：`openai`/`deepl`，或 `PromptPricePerMillion>0`/`CompletionPricePerMillion>0`；未打开 `FallbackAllowPaidProviders` → 跳过（原因“可能产生额外费用…”）。
- `ProviderFallback.DescribePlan(plan)` 输出单行计划摘要：主引擎、实际备用链、已跳过项及原因，**不含密钥**。

### 2. 错误分类、重试与回退边界

实现：`ProviderFailureKind` + `ProviderFallback.Classify/IsRetryable/CanFallback`。各 provider 抛出结构化 `HttpStatus/FailureKind`（并保留少量旧消息特征兼容自造 `TranslationException`）。

| 类别 | 例子 | 同引擎重试/二分 | 切换备用 |
|---|---|---|---|
| 超时 | HttpClient.Timeout 到期（ct 未取消）、`TimeoutException`、HTTP 408 | 是 | 是 |
| 网络 | 连接拒绝/DNS/`HttpRequestException`/`IOException` | 是 | 是 |
| 限流 | HTTP 429 | 是 | 是 |
| 服务端 | HTTP 5xx | 是 | 是 |
| 无效响应 | 非 JSON/非对象响应、空正文、只吐思考（自愈后仍失败）、重复、条数不匹配、其他 JSON 解析失败 | 是 | 是 |
| 认证 | HTTP 401/403、缺 Key/权限 | 否（立即结束） | 否 |
| 额度/余额 | HTTP 402（及 456）、MyMemory 免费额度用尽 | 否 | 否 |
| 请求/配置错误 | HTTP 400/404/4xx（非上列）、缺 API Key | 否 | 否 |
| 用户取消 | `ct.IsCancellationRequested`（`OperationCanceledException`） | 否（向上抛） | **否**（优先于一切） |
| 预算熔断 | 预检已达上限 / 失败尝试 usage 使累计达上限 | 否 | **否**（下一次尝试前再预检） |
| 未知异常 | 非上述类型的未预期异常 | 是（保持旧行为） | 否（不掩盖根因） |

- **行为变化（有意）**：
  1. 旧版 `OpenAiProvider` 未区分 `HttpClient` 超时与用户取消，超时 OCE 会直接让整轮失败/取消；现仅在 `ct.IsCancellationRequested` 时向上抛，超时按可重试/可回退处理。
  2. 401/403/402/456/400/404 等不可重试错误不再做无意义的 `RetryCount+1` 次尝试和整批二分（即使未配置回退也更少无效请求）；其它错误重试/二分/自愈逻辑不变。
- **同批切换**：回退以整批（chunk）为单位切换：同一批不会由多个引擎混译，保持风格一致；回退失败会继续按顺序尝试下一个，**绝不循环回主引擎**；失败尝试只要拿到 usage 就计入，未拿到不假记（不会凭猜测补 token）。
- **预算**：
  - `RunAsyncCore` 入口预检（0 请求直接 `OperationCanceledException` + `BudgetStopped=true`，沿用旧语义）；
  - 每个候选（含主引擎与备用）尝试后 `AccumulateUsage(candCtx)` → `CheckBudgetAfterUsage()`（`历史累计 + 本轮所有尝试已用 ≥ 预算` 即置 `BudgetStopped` 并取消 linked CTS）；
  - 尝试下一个备用引擎前再次 `runCt`/`BudgetStopped`/`UsageLedger.IsBudgetReached(settings, RunTotalTokens)` 检查 → 达上限不再发备用请求；
  - 已成功的当前批仍按既有语义写入译文；其它并发 chunk 由 linked CTS 取消。
- **请求数上界**：每个候选最多走既有“`RetryCount+1` 次 +（仅未配置回退或单候选路径允许的）整批二分”；回退链模式（`FallbackConfigured`）下每个候选**不二分**（整批交下一个引擎），最多 `候选数 × (RetryCount+1)` 次（外加 thinking/max_tokens 自愈各一次）；链长有限且不会回环。

### 3. `TranslationService` 结果/诊断（供 UI/测试/日志）

- `bool FallbackConfigured`：本次 run 是否配置了可用备用引擎；
- `bool FallbackUsed`：是否至少一个请求由备用引擎成功完成；
- `int FallbackSwitchCount`：由备用成功接手的请求（chunk）数；
- `IReadOnlyList<string> ServedProviderIds`：实际成功产出译文的引擎 Id（含主引擎，按首次使用顺序去重；失败尝试不计入）；
- `string PrimaryProviderId`；
- `TranslationProgress.Message`：切换时提示“`「主」不可用，正在尝试备用引擎「备」`”；完成时附“`翻译完成（…已自动回退（N 个请求由：…完成））`”；每 chunk 完成消息带“（回退）”标记；
- 失败段 `Segment.Error`：主备都失败时聚合为多行“主引擎「…」：… \n 备用引擎「…」：…”；不可回退错误会附“（原因，未尝试后续备用引擎）”；
- `Log.Warn/Info`：回退链计划、每次失败分类摘要、回退成功、回退前预算熔断、任务结束回退统计（均只写摘要，不含密钥/请求头）。

### 4. `GlossaryTranslator`（术语翻译入账 + 回退 + 预算）

- 新推荐重载（VM 已使用，`:66`）：
  ```csharp
  Task<GlossaryTranslator.Result> TranslateAsync(
      IReadOnlyList<GlossaryEntry> entries, AppSettings settings,
      string sourceLang, string targetLang, bool overwrite,
      Action<int,int>? progress = null, CancellationToken ct = default, HttpClient? http = null)
  ```
  内部 `ProviderFallback.BuildPlan(settings)` 生成主+备链，按 `UsageLedger` 预检/逐批熔断/入账（含失败尝试已返回 usage）；`billing` 累加只在此处进行一次，调用方不再重复入账。
- 旧 8 参签名 `TranslateAsync(entries, provider, ctx, sourceLang, targetLang, overwrite, progress, ct)` 仍可用（现有 `SelfTest.GlossaryTools` 等直接兼容）；末尾新增可选 `AppSettings? billing = null, IReadOnlyList<ProviderSettings>? fallbackProviders = null`，不传时行为与旧版相同（不预检/不入账/不回退）。
- `Result` 新增：`BudgetStopped`、`Deferred`（因预算未尝试条数，不算失败）、`FallbackUsed`、`UsedProviderIds`、`PromptTokens/CompletionTokens/TotalTokens/UsageResponses`；`Summary` 仅在相应计数 >0 时追加“因预算上限未处理 N 条”。
- 预算语义：
  - **预检**：历史累计已达上限 → `BudgetStopped=true`，`Deferred=todo.Count`，`Errors` 含“累计 token 已达到预算上限…已阻止术语翻译，未调用翻译引擎。”，**0 请求**；
  - **逐批**：每批前再查预算；每批候选尝试后在 `finally` 里 `UsageLedger.Accumulate`；若达上限置 `BudgetStopped/Deferred`，**本批尝试后不再发下一批/不再回退**（含“主引擎失败但已消耗到超预算”的场景）；
  - `GlossaryTranslator.BudgetReachedMessage(settings, midRun)` 供 UI 复用。
- 批量大小：取回退链上所有候选 `MaxBatchSize` 的最小值（再与 50 取小），保证任一回退引擎可直接接手整批、不拆碎风格；旧路径仍是主引擎的 `min(MaxBatchSize,50)`。
- 回退判断与 `TranslationService` 共用同一分类：网络/超时/429/5xx/无效响应→切下一个；401/403/402/456/400/404/缺 Key→不重试不回退并写明原因；`ct` 取消→向上抛 OCE；付费保护同 `BuildPlan`。
- `MainViewModel.GlossaryExtra.cs`：
  - 确认框在启用回退时显示“主 → 备…”链；
  - 结果状态包含 `Summary`、`（已回退：实际引擎）`、usage（`TranslationService.FormatUsage`）与预算停止提示；
  - 弹窗分开列结果、回退引擎、usage 累计、预算提示、首个非预算错误；
  - `result.TotalTokens>0` 时 `SaveSettingsDebounced()+RefreshStats()`（Settings 中的 usage 已由 Core 累加；即使翻译结果异常/保存失败，已产生 usage 仍留在 Settings 并会由常规保存落盘）。

### 5. 连通性自检后端 API

```csharp
List<ProviderProbeResult> results = await ProviderHealthChecker.CheckChainAsync(
    AppSettings settings, HttpClient? http = null, CancellationToken ct = default);
```

- 顺序：主引擎 → 每个实际生效的备用（Role=`备用 1…`）→ `BuildPlan.Skipped` 项（`Skipped=true`、`SkipReason`）；
- `ProviderProbeResult`：`ProviderId/ProviderName/Role/Order/Ok/Skipped/SkipReason/ElapsedMs/ErrorSummary/FailureKind/FallbackEligible/PromptTokens/CompletionTokens/TotalTokens` 与 `DisplayText`（单行“可用/不可用/已跳过”文本）；
- 每项真实发一个极小样例请求（`こんにちは、勇者よ。` 或 `Hello, hero.`；`SourceLang==TargetLang` 时自动改目标避免必然失败），**会计 token**：预检预算（达上限该探测 `Skipped` 不发请求）；成功/失败已返回的 usage 都通过 `UsageLedger.Accumulate(settings, ctx)` 入账（调用方负责保存 settings）；`ErrorSummary` 单行限长 220 字；若响应体/错误中出现该引擎 API Key 会被替换成 `***`；日志只写脱敏摘要；不打印/不保存任何密钥；
- 单项失败不抛异常（以 `Ok=false` 返回）；仅调用方 `ct` 取消时向上抛 `OperationCanceledException`；
- 401/403 等的 `FallbackEligible=false`，5xx/超时/网络/无效响应 `true`，供 UI 提示“真实翻译中会不会继续回退”；
- 每个探测用 linked CTS（`settings.TimeoutSeconds`，下限 5s）限时；探测不使用正文缓存/不写项目/不写术语。

---

## 三、测试与原始证据

### 1. H4 独立 harness（37/37 通过）

目录：`tools\provider-fallback-test\`；原始输出：`tools\provider-fallback-test\results.txt`（本报告末尾附摘要）。

复跑命令（PowerShell，仓库根目录；隔离输出目录避免抢 App/其他 agent 的 bin）：

```powershell
dotnet build tools\provider-fallback-test\ProviderFallbackTest.csproj -c Release -v q --nologo -p:OutputPath="$env:TEMP\gtbox-h4-harness-bin\"
& "$env:TEMP\gtbox-h4-harness-bin\GTBox.exe"
```

覆盖（全部在 127.0.0.1 假服务或内存中进行，测试数据在 `%TEMP%\gtbox-h4-harness-*` 并在结束时删除；未访问外网/真实 Key）：

- **旧 settings 兼容 3 项**：缺新字段旧 JSON 正常加载且回退默认关、旧字段保留；新字段落盘回读；`FallbackProviderIds:null` 归一为空列表。
- **计划门控 4 项**：默认空链；重复/未知/停用/未授权付费跳过且顺序保持；开启 `FallbackAllowPaidProviders` + 引擎启用 + 有 Key 后 `deepl/openai` 才进入；缺 Key 跳过并给原因。
- **无回退旧路径 1 项**：主成功 1 请求、usage 18、`FallbackUsed=false`、进度仍为“翻译完成”。
- **回退基本路径 4 项**：主 500/429 → LibreTranslate 成功（3 条同批切换、结果写入、请求数 1/3、完成文案含回退）；主 500 → Echo 成功（诊断属性/计数）。
- **错误边界 7 项**：主备全失败聚合错误且仅 1/1 请求；401 不重试/不二分/不回退（RetryCount=2、2 条仍只发 1 次主请求）；400、404 同上；非 JSON 200 → 回退 Echo 成功；连接拒绝 → 回退 Echo 成功。
- **取消/预算 3 项**：用户取消（主请求进行中取消）→ 备用 0 请求、OCE、`FallbackUsed=false`、`BudgetStopped=false`；历史累计达预算 → 0 请求、`BudgetStopped=true`、总账不变；主失败但返回 usage 110（预算 100）→ OCE、只 1 次主请求、备用 0 请求、110 可入账。
- **重试/超时/自愈 3 项**：主 500 + RetryCount=2 → 恰 3 次主请求 + 1 次备用成功、不回主；HttpClient Timeout 200ms 到期（ct 未取消）→ 回退 Echo 成功（耗时 <850ms）；thinking-only → 同引擎 `/no_think` 重试成功、备用未用、两次 usage=75 都计入。
- **回退 usage 3 项**：主 mymemory 失败 → 备用 openai 成功返回 42 → 只计 42（30/12/1）不重复、`ServedProviderIds=[openai]`；主 openai 空正文返回 usage 60 → Echo 成功 → 本轮 60（50/10/1）入账；按批切换（第 1 批主、第 2 批整批备用、`FallbackSwitchCount=1`、两引擎在 `ServedProviderIds`、总 usage 15）。
- **Glossary 7 项**：旧 8 参签名兼容；主 openai 空正文带 usage 100 → Echo 译 2 条、总账 80/20/1、`FallbackUsed`、`UsedProviderIds=[echo]`；预算预检 0 请求 + `BudgetStopped` + `Deferred=3` + 明确提示；运行中熔断（45 条 3 批、预算 100、每批 80）只发 2 批、译出 40、`Deferred=5`、总账 120/40/2；主失败已用 110（预算 100）→ 不再调备用、入账 110、本批 2 条失败；401 不回退且 `Errors` 写认证原因/未尝试备用；未授权付费时付费备用跳过（主 1 次 GET、备用 0 次）。
- **连通性自检 4 项**：健康链（主 openai usage 18、备用 LibreTranslate/Echo Ok、停用/重复 Skipped、探测 usage 入账、输出无密钥、含 ms）；故障链（主 500 与备用 503 标 `FallbackEligible`、含耗时/错误摘要、Echo Ok）；401（`Auth`、`FallbackEligible=false`、服务返回体回显的密钥被替换 `***`）；预算达上限（0 请求、各项 Skipped 提示预算原因）。

原始摘要：
```
SUMMARY: 37/37 passed   (EXIT=0)
```

### 2. 既有 P1 计费 harness 回归（33/0）

```powershell
dotnet build tools\translation-billing-p1\TranslationBillingP1.csproj -c Release -v q --nologo -p:OutputPath="$env:TEMP\gtbox-h4-billing-bin\"
& "$env:TEMP\gtbox-h4-billing-bin\GTBox.exe"
```
原始输出末尾：`SUMMARY passed=33 failed=0`（EXIT=0）。证明 P1-B 的 usage 边角/Extra 保护/服务层预算/队列诊断重置/术语并发/本机服务 6 项等未回退（`OpenAiProvider` 改动未破坏 `ScriptedUsageHandler` 等测试语义）。

### 3. 构建

- `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Release -p:OutputPath="$env:TEMP\gtbox-h4-bin\"`：在并发校对文件修复后，`0 个错误`（期间曾遇到其他 agent 的 `Proofread/FindReplaceEngine.cs` 半成品 CS0160，未回滚/未改其文件，其修复后构建通过；本文件相关仅有少量 nullable 警告）。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Release -q --nologo -p:OutputPath="$env:TEMP\gtbox-h4-app-bin\"`：**已成功生成，0 个错误**（此时主代理已接入设置页 XAML 属性绑定）。
- 全程未改版本号：`GTBox.Core.csproj` 仍 `<Version>1.85.42</Version>`。

---

## 四、限制与未验证

1. **未运行 App GUI / 整包 SelfTest**：本轮仅独立 harness + 两个 Release 构建 + 既有计费 harness；`MainViewModel.ProviderHealth.cs`、`MainViewModel.GlossaryExtra.cs` 的实际点击/弹窗流程与整包 SelfTest 留给主代理在集成构建后执行。
2. **本机翻译服务（`Core/Server/LocalTranslationServer.cs`）仍只使用主引擎**：它已有预算预检/真实 usage 入账（P1-B），但不在本任务 writeScope，未接入回退链；实时服务与 UI 术语/主翻译路径的回退行为暂不一致，后续可在 `LocalTranslationServer` 调用 `ProviderFallback.BuildPlan` 复用同一分类/回退逻辑。
3. **无跨请求熔断窗口/半开复检**（参考文档第 3 期）：同一 run 的每个 chunk 仍会先试主引擎；主引擎持续故障时，并发窗口内每个 chunk 各付出最多 `RetryCount+1` 次主请求后才切备用；未做“连续 N 次失败后临时跳过主引擎”的窗口、半开、或动态权重/自动竞价。
4. **预算不是严格硬上限**：并发窗口内已发出的多个 chunk 仍会完成并计费；单个 HTTP 调用内的重试/自愈也会完整结束；熔断在下一候选/下一批/下一 chunk 前生效（与既有 P1-B 语义一致）。回退后本轮总预算检查已覆盖，但无法中断已在途请求。
5. **回退请求数上界**：链式模式下每候选 `RetryCount+1` 次尝试，不做候选内二分；可通过调小 `RetryCount` 或只配置一个备用控制费用。无回退且非链式时保持旧的二分行为。
6. **费用估算**：`TranslationService.BuildUsageSummary` / `RunTotalTokens` 以主引擎单价估算本轮全部 tokens；回退到不同价格的引擎时展示的费用只是估算（token 本身按各引擎真实 usage 累加准确）。本轮未新增按引擎拆分费用的展示。
7. **故障分类是保守启发式**：通过 `HttpStatus`/`FailureKind`/异常类型与少量旧消息特征判断；服务端返回 200 但内容是业务错误提示等无法识别的响应，若正文非空且能解析成数组可能被当作译文写入（与旧行为一致），不会自动回退；未知异常不跨引擎回退（同引擎仍重试）。
8. **付费判定启发式**：`openai`/`deepl` 或配置了单价的引擎视为可能计费；免费的 OpenAI 兼容本地端点要作为备用时需用户显式打开 `FallbackAllowPaidProviders`（保守但多一步）。
9. **连通性自检**：每项发一次真实小请求、会计 token 与受限预算；不是零成本 `/models` 探测；探测不使用重试/回退；结果只存在 `ProviderHealthText` 内存属性，不持久化；`ErrorSummary` 对密钥做了字面替换脱敏；`DisplayText` 含耗时与 usage。
10. **Glossary 批量与状态**：启用含低 `MaxBatchSize` 备用时批量会变小（如回退到 MyMemory 时每批 1 条，主引擎请求数相应增加）；`Result.Deferred` 是 H4 新语义，旧调用方不读取也不受影响；术语 `ctx.CopyAccumulatedFrom(child)` 后 `ctx.LastElapsedMs` 等单次诊断字段不会同步回调用方原 ctx（仅累积 usage 同步；VM 不使用该字段）。
11. **主翻译链路的 trial/external/queue 标题**：`FormatRunTranslationUsageSummary` 位于 `MainViewModel.cs:2243`（不在本任务 writeScope），trial 的弹窗标题目前只追加 usage 数量，不含“已回退/实际引擎”；回退信息已通过 `service.FallbackUsed/ServedProviderIds` 属性、进度完成文案与日志记录。若要在标题显示，建议主代理在 `MainViewModel.cs:2249` 后追加（伪代码）：
    ```csharp
    if (service.FallbackUsed)
        summary += $" · ⤵ 已回退 {service.FallbackSwitchCount} 个请求（{string.Join("、", service.ServedProviderIds.Select(id => TranslationProviders.NameOf(id)))}）";
    ```
12. **`ProviderHealthText` 展示**：主代理设置页 XAML 已绑定并设 `MaxHeight="54"`（约 3 行）；若链上跳过/探测项较多会被裁切，可改为滚动容器/提高高度或只显示前 N 项。

---

## 五、主代理 UI 接线点（当前工作副本已由主代理接入 XAML，核对无误）

- 设置模型：`src\GTBox.Core\AppEnvironment.cs:253` `FallbackProviderIds`；`:258` `FallbackAllowPaidProviders`；`:414` `Load` 对 `null` 列表归一。
- VM（`src\GTBox.App\MainViewModel.ProviderHealth.cs`，无需改构造函数）：
  - `:17` `CheckProviderChainCommand`（`AsyncRelayCommand`，懒初始化，`CanExecute => !Busy`；`CheckProviderChainAsync` 内部也判断 `Busy`）；
  - `:21` `ProviderHealthText`（只读绑定，逐项结果文本）；
  - `:33` `FallbackAllowPaidProviders`（TwoWay CheckBox）；
  - `:50` `FallbackProviderIdsText`（TwoWay TextBox；支持 `, ， ; ；`/空白分隔，去重保存；未知 Id 会保留并显示在摘要为“跳过—未知的引擎 Id”，便于用户纠正）；
  - `:71` `FallbackChainSummaryText`（主/备/跳过说明，只读文本）；
  - `:74` `NotifyFallbackSettingsChanged()`（若设置被重新加载/恢复默认，请调用它刷新上述属性）；
  - `:82` `CheckProviderChainAsync()`（仅供命令/自测直接调用，不弹窗；写 `ProviderHealthText` 与 `StatusText`，探测 usage 已在 Core 入账并落盘刷新）。
- 当前 XAML 引用（主代理已加，供报告备查）：`src\GTBox.App\Views\ConstructivistShellWindow.xaml:1498`（FallbackProviderIdsText）、`:1499`（FallbackAllowPaidProviders）、`:1502`（FallbackChainSummaryText）、`:1506`（CheckProviderChainCommand）、`:1510`（ProviderHealthText）。
- 术语翻译：`MainViewModel.GlossaryExtra.cs:43` 确认框读取计划摘要；`:78` 调用 `GlossaryTranslator.TranslateAsync(entries, Settings, …, http)`；`:82-87` 落盘/刷新 usage；弹窗/状态已列回退引擎、usage、预算提示。
- 如需在设置页外修改回退链（例如恢复默认/导入配置），只需改 `Settings.FallbackProviderIds` / `FallbackAllowPaidProviders` 后调用 `NotifyFallbackSettingsChanged()`。

---

## 六、关键接口速查

```csharp
// Core Translation
ProviderPlan plan = ProviderFallback.BuildPlan(settings);
string summary = ProviderFallback.DescribePlan(plan);
ProviderFailureKind kind = ProviderFallback.Classify(ex, ct);
bool retryable = ProviderFallback.IsRetryable(ex, ct);
bool canFallback = ProviderFallback.CanFallback(ex, ct);

// TranslationService（每次 RunAsync 重置）
svc.FallbackConfigured; svc.FallbackUsed; svc.FallbackSwitchCount;
svc.ServedProviderIds; svc.PrimaryProviderId; svc.BudgetStopped;

// GlossaryTranslator
GlossaryTranslator.Result r = await GlossaryTranslator.TranslateAsync(
    entries, settings, sourceLang, targetLang, overwrite, progress, ct, http);
r.Translated; r.Skipped; r.Rejected; r.Failed; r.Deferred; r.BudgetStopped; r.FallbackUsed;
r.UsedProviderIds; r.PromptTokens; r.CompletionTokens; r.TotalTokens; r.UsageResponses; r.Errors; r.Summary;

// 连通性自检
List<ProviderProbeResult> probes = await ProviderHealthChecker.CheckChainAsync(settings, http, ct);
// 每项：ProviderId/ProviderName/Role/Order/Ok/Skipped/SkipReason/ElapsedMs/ErrorSummary/FailureKind/FallbackEligible/PromptTokens/CompletionTokens/TotalTokens/DisplayText
```
