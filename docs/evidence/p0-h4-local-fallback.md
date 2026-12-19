# P0 H4 收尾：LocalTranslationServer / 本机实时服务与剪贴板路径接入回退链

- 日期：2026-12-19
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 HEAD `bd94583`（1.86.0）；**未改版本号、未 commit/push/Release、未签名证书**。
- 执行人：local-fallback-dev（task-35）
- 实际写作用域：`src\GTBox.Core\Server\LocalTranslationServer.cs`（唯一生产代码改动）、`tools\local-fallback-test\`（新增隔离 harness + `results.txt`）、`docs\evidence\p0-h4-local-fallback.md`（本报告）。
- 未改动：`ProviderReliability.cs`、`TranslationService.cs`、`Providers.cs`、`UsageLedger.cs`、`AppEnvironment.cs`、`MainViewModel*.cs`、Shell/XAML、`SelfTest.cs`；未触碰其他 agent 的未提交/未跟踪文件。
- 隔离验证：本机 `127.0.0.1` 假 OpenAI 兼容 / LibreTranslate 服务 + 临时 `AppPaths/data`；**不访问真实外网、不用真实 Key、不碰 H 数据**。

---

## 一、行为

`LocalTranslationServer.TranslateOneWithUsageAsync`（本机实时 `/v1/chat/completions`、`/translate` 与 H1 剪贴板翻译共用的单条管线）现在在保持原有缓存 → 术语/控制码保护 → 预算预检 → provider → usage 入账 → 术语/控制码还原 → 强制术语 → 写缓存顺序的前提下接入 H4 回退链：

1. **计划复用同一 helper**：预算预检之后调用 `ProviderFallback.BuildPlan(_settings)`，候选顺序 = `plan.Primary` + `plan.Fallbacks`。去重、未知 Id、未配置、`Enabled=false`、需 Key 但 `ApiKey` 为空、与主引擎相同、可能计费（`openai`/`deepl` 或配置了单价）但未开启 `FallbackAllowPaidProviders` 的项统一由 `BuildPlan` 过滤并写入 `Skipped`，本机服务不另写规则。
2. **空链/全被跳过 = 旧行为完全不变**：`plan.Fallbacks.Count == 0` 时只尝试主引擎一次，错误文案仍是旧版 `ex.Message` 原文（不追加“主引擎「…」：”或“未尝试后续备用引擎”）；请求次数、usage、缓存、阈值判断均与旧版一致。
3. **启用可用备用链时**：
   - 按候选顺序逐个尝试（**每个候选一次尝试**，不循环回主引擎），总尝试次数 ≤ `1 + 可用备用数`（链长有限，无无限重试）。
   - 失败后使用与主翻译相同的 `ProviderFallback.Classify` / `CanFallback` / `NoFallbackReason` / `Brief` / `ScrubSecret`：
     - **会回退**：超时（HttpClient 超时 / HTTP 408）、网络错误（连接拒绝等）、HTTP 429、HTTP 5xx、无效响应（非 JSON、空正文、只思考、重复、条数不匹配、空译文等）、瞬态错误；
     - **不回退**：401/403（认证）、402/456（额度/余额）、400/404 等其他 4xx（请求/配置错误）、缺 API Key、未知异常、用户取消（`ct.IsCancellationRequested` 优先于一切）、预算熔断；错误中写明原因并注明“未尝试后续备用引擎”。
   - **回退前双重复查**：用户取消则立即停止；每次尝试后 `finally` 已把本次真实 usage 入账，下一候选尝试前再次调用 `UsageLedger.IsBudgetReached(_settings)`，已达上限即熔断，不再发备用请求，返回含“预算上限”的中文提示（与入口预算拦截一致，不增加 `server.Errors`）。
   - **每次尝试独立 `ProviderContext`**：`finally` 中读取该上下文 usage 并调用 `RecordServerUsage(ctx)` **恰好一次**；失败/取消时已拿到的 usage 照常入账，成功尝试的 usage 也入账一次，不会把多个候选累加进同一个上下文造成重复。未返回 usage 的候选不虚记。`RecordServerUsage` 的 `_onUsageChanged` 回调/落盘语义未改（仅在该次尝试真实产生 usage 时触发一次）。
   - **还原/缓存只对最终成功译文执行一次**：回退成功后仍按 `GameId` 还原术语、还原控制码、执行 `GlossaryEnforce` 强制术语并写缓存。术语/控制码占位符在送 provider 前完成保护，主/备收到的是同一份受保护文本。
   - **缓存命中仍在 provider/预算之前返回**：命中时 0 请求、0 usage、不读 provider；即使此时总账已达预算也直接返回缓存。缓存键沿用 `_settings.ProviderId`（主引擎）+ 受保护文本签名，回退成功的译文也记在主引擎键下。
   - **日志**：每次失败写 `Log.Warn`（角色、显示名、错误分类、摘要，API Key 字面量脱敏）；切换写 `Log.Info`；回退成功写 `Log.Warn` 汇总（不含请求头/密钥）。
4. **`GameId` / 术语 / 控制码**：`GameId` 属性语义未变；`_glossary.Hint(GameId)`、`RefreshIfChanged`、`Protect/Restore/Enforce(..., GameId, ...)` 调用点与顺序不变。
5. **`server.Errors`**：只统计最终失败的请求（全部候选失败/取消/还原缓存等外层异常），主失败但备用成功不计入；入口预算拦截与回退前预算熔断不增加。单次失败路径与旧版一致（+1）。

### 与主翻译 `TranslationService` 的差异（有意保守）

- 本机服务原本每次请求只调用 provider 一次，没有 `RetryCount` 同引擎重试、整批二分或 thinking/`max_tokens` 自愈；本轮**不改变**这一点：链式模式下每个候选仅 1 次尝试，仅按错误分类跨引擎回退。总请求数上界更小（≤ 候选数）。
- `HttpClient.Timeout` 仍沿用旧值 `Math.Max(10, _settings.TimeoutSeconds)`；`TimeoutSeconds < 10` 时真实请求超时仍约 10 秒（实测 10005ms 后回退成功）。如果希望更短超时需另行修改旧语义。
- 本机服务不涉及项目 TM（`MemoryStore`）与项目缓存；仅全局/本游戏术语、控制码与单条翻译缓存。

---

## 二、接口

```csharp
// 旧构造/解构/字段完全保留
public sealed record LocalTranslationServer.ServerTranslationResult(
    bool Ok, string Text, string Error,
    long PromptTokens, long CompletionTokens, long TotalTokens)
{
    // H4 新增，全部为 init 可选属性，旧调用方不读取也不受影响
    string ProviderId { get; init; }       // 实际产出（或最后失败）的引擎 Id；缓存/预算/空文本=当前主引擎 Id
    string ProviderName { get; init; }     // 实际产出（或最后失败）的引擎显示名
    int Attempts { get; init; }            // 真实发给引擎的尝试次数；缓存命中/入口预算拦截/空文本=0
    int FallbackAttempts { get; init; }    // 主失败后实际尝试过的备用次数（成功+失败）；= max(0, Attempts-1)
    bool FallbackUsed { get; init; }       // 最终是否由备用引擎成功产出译文
    IReadOnlyList<string> AttemptErrors { get; init; } // 链上每次失败尝试中文摘要（脱敏）；成功时只含被回退掉的失败
}
```

- **usage 字段语义**：成功结果返回**成功那次尝试**的真实 usage；全部失败返回**最后失败那次尝试**的真实 usage；入口预算拦截/缓存命中/空文本为 0。共享 `AppSettings` 总账（`UsagePromptTokensTotal / UsageCompletionTokensTotal / UsageRequestsTotal`）包含本次请求链上**所有**尝试的真实 usage，每次尝试仅一次。
- **失败错误文本**：配置了可用备用链时，全部失败的错误为多行聚合，例如：
  ```
  主引擎「OpenAI 兼容接口」：接口请求失败（HTTP 500）：…
  备用引擎「LibreTranslate」：LibreTranslate HTTP 503: …
  ```
  不可回退错误末尾追加 `（认证失败（401/403），请检查 API Key 与权限，未尝试后续备用引擎）` 等中文原因。回退前预算熔断/取消返回对应中文/取消消息。
- **HTTP 接口兼容**：
  - `/translate?text=...`：成功 200 返回译文，失败 502 返回 `Error`，未变。
  - `/v1/chat/completions`：响应结构不变；`model` 仍为 `gtbox-` + 主引擎 Id；`usage` 为 `result.PromptTokens/CompletionTokens/TotalTokens`；回退成功时 `content` 为备用译文、`usage` 为成功那次尝试值（Echo/Libre 为 0）。`/health`、`/v1/models` 未改。

---

## 三、调用方影响

1. **本机实时服务（XUnity.AutoTranslator / 浏览器插件 / 脚本）**：配置 `FallbackProviderIds` 后，主引擎出现超时/网络/429/5xx/无效响应会自动切到备用；401/402/403/404/456/400/缺 Key/取消/预算仍立即失败并保持原 HTTP 状态码（失败 502）。未配置回退时零行为变化。
2. **H1 剪贴板翻译（`MainViewModel.Clipboard.cs`）**：直接复用 `TranslateOneWithUsageAsync`，无需改动即自动获得回退、回退前预算熔断与 usage 一次入账；预算失败消息仍含“预算上限”，`ClipboardTranslateResult.IsBudgetBlocked` 识别不变；`ct` 取消仍返回 `Ok=false` 并由 VM 的 `ct.IsCancellationRequested` 映射为取消。**UI 显示引擎提示**：`MainViewModel.Clipboard.cs` 目前仍用调用前快照的主引擎名 `TranslationProviders.NameOf(Settings.ProviderId)` 展示 `ProviderName`（不在本任务写作用域，未改）；真实引擎现已可在 `ServerTranslationResult.ProviderName/ProviderId/FallbackUsed` 读取，主代理如需让剪贴板浮窗显示“备用引擎（回退）”可在该 VM/视图接线（本报告不声称已修改 UI）。
3. **SelfTest / MainViewModel.Server**：旧 6 字段读取与构造完全兼容；新增属性可选读取。
4. **`tools/provider-fallback-test`、`tools/clipboard-translate-test`**：均回归通过（见下）。

---

## 四、测试证据

### 1. 新增独立 harness：`tools\local-fallback-test\`（43/43 通过）

命令（仓库根目录；隔离输出目录）：

```powershell
dotnet build tools\local-fallback-test\LocalFallbackTest.csproj -c Release -v q --nologo -p:OutputPath="$env:TEMP\gtbox-h4-local-harness-bin\"
& "$env:TEMP\gtbox-h4-local-harness-bin\GTBox.exe"
```

原始输出：`tools\local-fallback-test\results.txt`（UTF-8，末尾 `SUMMARY: 43/43 passed`，`EXIT=0`）。运行约 15 秒（含一次真实 10 秒 HttpClient 超时用例）。

覆盖与观测（每条均为断言）：

- **旧路径 3**：空回退链主成功译文/usage 11-7-18/一次回调/1 请求/0 备用；`ServerTranslationResult` 旧 6 参构造与解构兼容、新字段默认值。
- **全跳过旧路径 3**：唯一备用停用时计划无可用备用并给“停用”原因；主 500 时旧版错误原文（无角色前缀）、`Attempts=1`、主 1 请求/备 0、`Errors=1`、无 usage。
- **基本回退 2**：主 500 → Libre 成功，`ProviderId=libretranslate`、`Attempts=2`、`FallbackAttempts=1`、`FallbackUsed=true`、`AttemptErrors[0]` 含主引擎/HTTP 500；主/备各 1 请求、`Errors=0`、无虚增 usage/回调。
- **429/链顺序 2**：主 429 → Echo 成功；主 500 → Libre 429 → Echo 成功，`Attempts=3`、`FallbackAttempts=2`、失败摘要按顺序分别为主引擎与备用「LibreTranslate」，实际请求序列 `POST /v1/chat/completions` → `POST /translate`。
- **不可回退 7**：401、403、402、456、400、404 各自仅主 1 请求、备用 0、`Attempts=1`、`FallbackAttempts=0`、无 HTTP 备用调用、错误含对应中文原因+“未尝试后续备用引擎”、`Errors=1`；主缺 API Key 时不发 HTTP、不回退、错误含“未填写 API Key”+配置缺失原因。
- **无效响应 + 失败 usage 入账 5**：主 200 非 JSON → Libre 成功且摘要含无法解析；主 200 空正文带 usage 50/10/60 → Echo 成功，结果 usage=0、总账 50/10/1=60、回调 1 次；主空正文 40/20/60 → Libre 成功，总账 40/20/1=60 只记一次、结果 tokens=0。
- **超时/网络 3**：主 HTTP 408 → Libre 成功；主连接拒绝（已关闭的 127.0.0.1 端口）→ Echo 成功、0 HTTP、0 usage、摘要含“无法连接”；真实请求超时（服务端延迟 12s、`TimeoutSeconds=1`）→ 约 10005ms 后回退 Echo 成功、摘要含“超时”、主仅 1 请求。
- **取消 2**：进入时已取消 → 0 HTTP 请求、`Attempts=1`、`FallbackAttempts=0`、无 usage/回调；主请求在途取消 → 1ms 返回、主 1 请求、备 0、`FallbackUsed=false`、`Errors=1`、无 usage。
- **预算 4**：入口已达上限 100/100 → 中文预算提示、`Attempts=0`、主/备 0 请求、`Errors=0`、总账不变；主失败 usage 80/25/105 推过预算 100 → 回退前熔断、备用 0 请求、错误含“预算上限/后续备用引擎”、结果 usage 80/25/105；该失败尝试 usage 入账一次、回调 1 次、`Errors=0`；主失败 usage 40/30/10 未达上限 100 → 仍回退 Libre 成功、总账只记 30/10/1。
- **门控/付费保护 3**：`ProviderEnabled=false` 的 Libre 被跳过、后续已启用 Echo 接手成功且 0 译文请求；未开启 `FallbackAllowPaidProviders` 时付费备用 openai 被跳过并给费用原因（主 Libre 失败只请求主 1 次、错误为旧原文）；显式允许后 openai 接手成功、usage 5/5/10 入账一次、`FallbackUsed=true`。
- **术语/控制码/强制术语/缓存/GameId 4**：`GameId=game-1` 时主 500 → Libre 成功，最终译文 `备用：勇者 は \N[1] を 公会 に`（Hero→勇者、Guild→公会、\N[1] 还原），发给备用的 `q` 实际为 `〖2〗 は ⟦G1⟧ を 〖1〗 に`（不含原术语/控制码，术语与控制码占位符互不干扰；`GlossaryEnforce=true` 分支已走）；第二次相同请求命中缓存 → 0 新请求/0 usage/0 回调/`Attempts=0`、`CacheHits=1`，并把预算设为已达上限仍直接返回缓存；无 `GameId` 时用全局 Hero→英雄，结果 `备用：英雄 は \N[1] を 公会 に`。
- **真实 HTTP 端点 4**：启动 `LocalTranslationServer` 监听 127.0.0.1 随机端口；`GET /translate` 主 500 → 200 `HTTP备用：こんにちは`；`POST /v1/chat/completions` 主 500 → 200、`choices[0].message.content` 正确、`model=gtbox-openai`、usage 全 0；两请求各主/备 1 次请求、`Errors=0`、0 回调；停止成功。

### 2. 回归

- `tools\provider-fallback-test`（Release 隔离输出）：`SUMMARY: 37/37 passed`，EXIT=0。
- `tools\clipboard-translate-test`（按当前工作树隔离构建 App Debug `-p:OutputPath=$env:TEMP\gtbox-h4-local-app-bin\`，再以 `-p:GTBoxBinDir=...` 构建并运行）：`汇总：通过 58 / 58，失败 0`，EXIT=0。证明剪贴板路径在回退改动后既有术语/控制码/缓存/预算/usage 不重复语义保持。
- 构建：`src\GTBox.Core` Release `0 个错误`；`src\GTBox.App` Debug `0 个错误`（隔离输出）。
- 未运行整包 SelfTest / GUI（留给主代理集成后执行）。

---

## 五、限制与未验证

1. **每候选仅 1 次尝试**：本机服务未接入 `TranslationService` 内的同引擎 `RetryCount` 重试、整批二分、thinking/`max_tokens` 自愈；链式模式总请求数 ≤ 可用候选数，更省请求但瞬时抖动不会在同引擎内重试。
2. **超时下限 10s**：沿用 `HttpClient.Timeout = max(10, TimeoutSeconds)`，`TimeoutSeconds` 较小时真实超时仍约 10s（harness 实测 10005ms）。未改变旧行为。
3. **无跨请求熔断/健康记忆**：每次请求都会先试主引擎，主持续故障时每次请求付一次主失败（+备用成功）；与主翻译 H4 的已知限制一致。
4. **缓存键仍以主引擎 Id 为前缀**：回退成功的译文写入主引擎键下；之后命中缓存会返回旧译文且 `ServerTranslationResult.ProviderId` 报当前主引擎（`Attempts=0`），不记录原始由哪个引擎产出；切换回退配置不会使旧缓存失效（与旧缓存按主引擎配置失效的语义一致）。
5. **usage 返回值口径**：`/v1/chat/completions` 响应的 usage 与 `ServerTranslationResult` 的 usage 是最终成功（或最后失败）那次尝试的值；链上被回退掉的失败尝试 usage 只体现在共享总账与回调中，不体现在该响应 usage 字段里。
6. **预算非严格硬上限**：预算在入口与每次回退前检查；单个在途请求的 usage 仍可能在完成后才使累计超限（与旧 P1-B 语义一致）。回退前熔断不计入 `server.Errors`，且错误文案为预算提示而非聚合 provider 失败。
7. **取消错误文案**：`TranslateOneWithUsageAsync` 仍以 `Ok=false` + 异常消息返回取消（不抛 OCE），与旧版一致；剪贴板与 HTTP 调用方沿用既有映射。若后续调用方依赖 `Attempts` 判断，取消时可能为 1（已发起主请求但被取消）。
8. **未改 UI 展示**：剪贴板浮窗在本任务范围外，仍显示调用前快照的主引擎名；真实引擎信息已通过新增结果字段提供，待主代理决定是否接线。`SelfTest` 中若有对 `LocalTranslationServer` 的旧断言，仅依赖旧 6 字段/旧空链行为，预期兼容，但整包 SelfTest 未在本轮执行。
9. **测试隔离**：所有假服务仅绑定 `127.0.0.1:0`；Git Bash/Windows 下 `tools\clipboard-translate-test` 旧结果目录未改写，本轮结果仅打印到控制台；新 harness 的 `results.txt` 已落盘。未访问外网/真实 Key/H 数据。

---

## 六、文件清单

| 路径 | 说明 |
|---|---|
| `src\GTBox.Core\Server\LocalTranslationServer.cs` | 唯一生产改动：接入 `ProviderFallback.BuildPlan` 回退链、每尝试独立 usage 入账、回退前预算/取消复查、中文聚合错误、`ServerTranslationResult` 追加可选 init 字段 |
| `tools\local-fallback-test\LocalFallbackTest.csproj` | 独立 net10.0 控制台 harness（引用 `GTBox.Core`，AssemblyName=GTBox 以匹配 InternalsVisibleTo） |
| `tools\local-fallback-test\Program.cs` | 43 条断言 + 127.0.0.1 假 OpenAI/Libre 服务 + 临时 `AppPaths` |
| `tools\local-fallback-test\results.txt` | 原始运行输出，`SUMMARY: 43/43 passed` |
| `docs\evidence\p0-h4-local-fallback.md` | 本报告 |
