# 信息项修复报告：F-35 错误脱敏 / F-23 主窗关闭生命周期

- 子任务：`task-51`（负责人 `f35-f23-fixes`）；仓库 `E:\Downloads\DeepSeek\GTBox`，基线 `main HEAD 6fd98c5`（1.87.6），工作树另含 H2 等并行智能体的未提交改动。
- 时间：2026-12-20（Asia/Shanghai）。
- 边界：仅改本任务写作用域内的 4 个源码文件、隔离 harness 目录与本报告；未改版本号/XAML/Shell 其它文件，未 commit/push/Release/签名，未触碰真实用户数据、真实 Key 或外网（测试仅用临时隔离 `AppPaths` 目录、127.0.0.1 回环桩与虚构测试密钥）。
- 结论：**F-35 已修复并通过隔离验收**；**F-23 已实现安全的最小取消 + 有界等待（≤2s）+ UI 外层安全 detach，并通过源码结构断言与整套 selftest/既有回归；真实 WPF 慢在途关窗行为未单独实测（见第 2.3 节）**。

## 1. F-35：回退/自检错误脱敏清除所有候选 ApiKey

### 1.1 缺陷与根因
`ProviderFallback.ScrubSecret(text, secret)` 只替换单个 `secret`；`LocalTranslationServer` 只用 `cand.ApiKey`（当前尝试候选）脱敏，`ProviderHealthChecker` 只用 `ps.ApiKey`。当上游错误回显了其它已配置候选的密钥（错误页/代理/网关回显请求头或配置）时，其它候选密钥不会被清除，并会出现在 `Error`、`AttemptErrors`、`TranslationException` 的最终错误、自检 `ErrorSummary`/`DisplayText` 与日志中。此外原实现先 `Brief(ex)`（截断 160 字符）再脱敏，密钥靠近截断边界时可能残留可识别前缀。

### 1.2 改动
| 文件 | 位置 | 内容 |
|---|---|---|
| `src/GTBox.Core/Translation/ProviderReliability.cs` | L267-291（方法 L273） | 新增 `ProviderFallback.ScrubAllSecrets(AppSettings? settings, string? text, string? currentSecret = null)`：遍历 `settings.Providers` 中所有**非空且长度 ≥8** 的 `ApiKey`（不区分启用/停用、不区分是否在回退链上），去重并按长度降序替换为 `***`；`currentSecret`（当前候选）沿用 `ScrubSecret` 原语义（任意非空白密钥都替换，含长度 <8 的短密钥）。空文本返回空串，`settings` 为空/无密钥时保持原文。 |
| 同上 | L293-301（方法 L294） | 新增 `BriefScrubbed(Exception? ex, AppSettings? settings, int max = 160, string? currentSecret = null)`：先对**完整**异常消息单行化并统一脱敏，再限长，避免截断后只清掉半截密钥。 |
| 同上 | L469-470 | `ProviderHealthChecker.ProbeAsync` 的 `ErrorSummary`（供 `ProviderProbeResult.DisplayText` 展示）与失败日志改用 `BriefScrubbed(error, settings, …, ps.ApiKey)`（全部候选 + 当前候选）。 |
| 同上 | L517、L535 | 自检 usage 入账/刷新回调异常的日志也经 `ScrubAllSecrets`。 |
| `src/GTBox.Core/Server/LocalTranslationServer.cs` | L199 | HTTP 处理循环异常日志经 `ScrubAllSecrets`。 |
| 同上 | L528-532 | 每次失败尝试摘要由 `ScrubSecret(Brief(attemptError), cand.ApiKey)` 改为 `BriefScrubbed(attemptError, _settings, 160, cand.ApiKey)`；`failures`（对外 `AttemptErrors`）与失败日志都用该摘要。 |
| 同上 | L566-568 | 用户取消分支的最终 `Error`（`lastError?.Message`）经 `ScrubAllSecrets`。 |
| 同上 | L579-584 | 最终 `errorText`（含无回退链/单引擎旧格式、回退链聚合、兜底文案）统一再经 `ScrubAllSecrets`；`AttemptErrors` 仍是已脱敏的 `failures`。 |
| 同上 | L626-630 | 外层 `catch` 的 `Error` 经 `ScrubAllSecrets`。 |
| 同上 | L644 | usage 回调异常日志经 `ScrubAllSecrets`。 |

说明：`ScrubSecret(text, secret)` 原方法与 `Brief(ex, max)` 保持原语义不变（已有测试/H4 harness 依赖）；错误文案结构、回退分类与 usage 口径均未改动，仅把密钥替换为 `***`。成功回退路径的 `Log.Warn("已回退到…（failures）")` 使用已脱敏 `failures`。

### 1.3 隔离 harness 证据（`tools/quality-fixes-test/f35-f23/`）
运行：`pwsh -File tools\quality-fixes-test\f35-f23\run.ps1`（等同于 `dotnet run --project tools\quality-fixes-test\f35-f23\F35F23FixTest.csproj -c Release`）。harness 通过 `InternalsVisibleTo("GTBox")` 注入 mock 探针工厂，仅在回环 127.0.0.1 桩与临时隔离目录中运行。配置四把互不相同的虚构测试密钥（主/备1/备2/停用候选）+ 长度 6 的短密钥 + 纯空白 8 字符密钥。

**结果：`SUMMARY: 33/33 passed`（exit 0）**，日志见 `tools/quality-fixes-test/f35-f23/results.txt`。

- `C01–C05`：`ScrubSecret` 原语义（单/多处替换、空或空白 secret 原样、空文本返回空串、短密钥仍脱敏）。
- `C06–C11`：`ScrubAllSecrets` 清除全部长密钥（含停用候选）、不改写长度 <8 或纯空白 key、当前候选短密钥经 `currentSecret` 仍脱敏、空输入安全、重叠密钥较长优先（`abcd12345` 不被切成 `***5`）、重复 key 去重。
- `C12–C15`：`BriefScrubbed` 先脱敏再截断（截断边界不残留 key 前缀）、超长消息单行限长、对照证明旧 `Brief` 会截断到密钥中段、null 返回空串。
- `S01–S04`：真实 `LocalTranslationServer.TranslateOneWithUsageAsync` 走主 OpenAI → 备用 LibreTranslate → 备用 DeepL 三候选全失败（回环桩 500 响应体回显全部密钥）：`Ok=false`、`Attempts=3`、`FallbackAttempts=2`、`AttemptErrors.Count=3`；最终 `Error`、每项 `AttemptErrors`、`TranslateOneAsync` 的错误元组、捕获的实时日志与落盘日志均不含任何完整密钥或前 12 位前缀，且错误确有上游回显内容（`primary=*** back1=*** back2=*** disabled=***`）。
- `S05`：无回退链单引擎失败（旧版错误文案路径）的错误与日志同样全部脱敏。
- `S06`：主候选 500 含全部密钥、备用 1 成功返回译文：`Ok=true`、`FallbackUsed=true`，回退 `AttemptErrors` 与“已回退到”日志均无密钥。
- `S07`：回环延迟响应在途取消：约 27ms 返回，取消分支的 `Error`/`AttemptErrors`/日志无密钥。
- `H01–H02`：真实 `ProviderHealthChecker.CheckChainAsync(settings)`（回环 500 桩）3 项结果的 `ErrorSummary`、`DisplayText`、`SkipReason` 与日志均无任何密钥，且摘要含 `***`。
- `H03`：注入 mock provider，每个候选的 `TranslateBatchAsync` 抛出含全部 4 把密钥（及当前上下文 key）的异常；3 项 `ErrorSummary`/`DisplayText`/日志均无任何密钥或前缀。
- `H04`：对本次写入磁盘的隔离日志文件全文扫描：不含任何候选密钥或其前 12 位前缀。
- `F23-S01–S07`：F-23 源码结构断言（见第 2.2 节；**不是运行时行为验证**）。

### 1.4 回归（当前工作树，含并行改动）
| 测试 | 结果 | 证据 |
|---|---|---|
| H4 `tools/provider-fallback-test`（Release） | **37/37 passed**（exit 0） | `tools/quality-fixes-test/f35-f23/existing-provider-fallback.log` |
| `tools/local-fallback-test`（Release） | **43/43 passed**（exit 0） | `tools/quality-fixes-test/f35-f23/existing-local-fallback.log` |
| App 内置 selftest（Release 构建，`GTBox_DATA_DIR` 指向隔离临时目录，`GTBox.exe --selftest`） | **通过 1399 / 1399，全部通过**，0 个 `[FAIL]`（exit 0） | `tools/quality-fixes-test/f35-f23/existing-selftest.log` |
| `dotnet build src\GTBox.App\GTBox.App.csproj -c Release` | **0 个错误**，21 个警告（构建成功） | `tools/quality-fixes-test/f35-f23/existing-app-build.log` |
| 新隔离 harness | **33/33 passed**（exit 0） | `tools/quality-fixes-test/f35-f23/results.txt` |

注：selftest 输出为系统代码页字节，`existing-selftest.log` 保留原始 stdout 字节（按 GBK/936 解码可读）；统计为 `PASS=1399`、`FAIL=0`。本次构建处于 H2 等并行改动已落入工作树之时，因此 selftest/App 构建是整个当前工作树的结果，不能单独归因于本子任务；H4 两个回退回归和 F-35 harness 直接覆盖本任务 Core 改动。

### 1.5 残余范围说明
- `ProviderHealthChecker` 的 `providerFactory(ps.Id)` 调用发生在探针 `try` 之前；若未来自定义工厂在**构造时**抛出含密钥异常，异常会原样冒泡（生产工厂 `TranslationProviders.Create` 只构造对象、不会抛；harness 的 mock 在 `TranslateBatchAsync` 内抛，已覆盖）。本次未改其异常语义。
- 未修改写作用域外的 `TranslationService.cs`/主翻译队列错误呈现或 `MainViewModel.Clipboard.cs` 内部异常日志；剪贴板与自检消费的 `r.Error`/`DisplayText` 均已来自脱敏后的输出。若其他翻译入口也直接展示原始 provider 异常，可在后续统一走 `ScrubAllSecrets`。
- `ScrubAllSecrets` 对 `Providers` 中的 key 按原始字符串匹配（阈值按原始长度 ≥8，全空白跳过）；未额外处理带前后空白 key 的 trim 变体，也未递归脱敏 `InnerException`（均超出本项要求）。

## 2. F-23：主窗关闭时取消并等待在途剪贴板/OCR/重译（有界）

### 2.1 改动
| 文件 | 位置 | 内容 |
|---|---|---|
| `src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs` | L89-90、L95-96 | 新增 `_clipboardShuttingDown` 关闭标志；`InitClipboardHotkey()` 订阅 `_vm.ClipboardOperationShutdownRequested`（先 `-=` 再 `+=`，避免重复订阅）。 |
| 同上 | L124-130 | `DisposeClipboardHotkey()` 第一步调用 `OnClipboardShutdownRequested()`：显式禁止新操作并 `CancelClipboardOperation()`，不再依赖浮窗 `Closed` 事件能否触发；之后再反注册热键、移除 Hook、关闭浮窗。 |
| 同上 | L153-158 | 新增幂等的 `OnClipboardShutdownRequested()`：`_clipboardShuttingDown = true; CancelClipboardOperation();`（递增代际、取消并清空当前 CTS）。 |
| 同上 | L271、L409、L564 | `TriggerClipboardTranslateAsync`、`TriggerScreenshotOcrAsync`、`RetranslateEditedOcrAsync` 三入口增加 `_clipboardShuttingDown` 守卫，阻止已排队的 Dispatcher 回调/重试在关闭期间启动新操作。 |
| `src/GTBox.App/MainViewModel.cs` | L4084-4085 | 新增 `public event Action? ClipboardOperationShutdownRequested;` 供 VM 关闭时通知 Shell 取消。 |
| 同上 | L4087-4119（F-23 段 L4091-4103） | `OnClosing()` 在停止定时器之后、等待暂停保存（L4108 `pauseSave.Wait(3000)`）与 `SaveSettings()`（L4118）之前：触发取消事件（幂等再取消一次，保证直接调用 `OnClosing()` 的路径也取消）；`_clipboardTranslateGate.Wait(2000)`（L4098）有界等待在途剪贴板/OCR 文本翻译退出；成功时 `Release()`（L4099）归还计数，超时（2000ms）仅 `Log.Warn` 并安全 detach。不无限等待、不强杀；原 `pauseSave.Wait(3000)` 与 `SaveSettings()` 顺序保持不变。 |

Shell 的 `Closed` 处理顺序原本就是 `DisposeClipboardHotkey()` → 项目保存 Flush → `_vm.OnClosing()`（`ConstructivistShellWindow.xaml.cs` 未改）；因此关闭流程现在是：**禁止新操作 → 取消所有剪贴板/OCR/重译 token → 关闭浮窗 → 有界等待底层翻译 → 保存 settings/缓存**。

### 2.2 安全设计依据
- 1.87.5 已有修复：浮窗 `Closed` 会调用 `CancelClipboardOperation()`；但旧路径只在浮窗存在且 `Closed` 触发时取消。本改动先显式调用，覆盖：① 剪贴板读取重试期间尚未创建浮窗；② OCR 框选遮罩阶段浮窗被隐藏/尚未创建；③ 重译。
- 在途 `await` 续体（UI 层 `TriggerClipboardTranslateAsync`/`TriggerScreenshotOcrAsync`/`RetranslateEditedOcrAsync`）在恢复后通过 `IsCurrentRequest(seq)`（`CancelClipboardOperation` 已递增代际）、`IsAlive(win)` 与窗口关闭标志被拦截，不再写已关闭窗口或访问已关闭的 Dispatcher。
- 有界等待的是**底层翻译任务**：`_clipboardTranslateGate` 覆盖所有 F9 剪贴板翻译以及 OCR/重译的文本翻译（`TranslateClipboardTextAsync` 内部 `Task.Run` + `ConfigureAwait(false)`，不依赖 UI 线程完成）。**故意不在 UI 线程同步等待外层 `Task`**，因为外层续体需要被阻塞的 UI 线程/Dispatcher 才能恢复，同步等待会死锁或必然卡满超时；外层改为“安全 detach”。
- `Wait(2000)` 返回 `true` 时说明在途翻译已运行到 `finally` 并释放闸门，立即 `Release()` 只恢复计数，不会制造额外并发许可；返回 `false` 时不改变闸门计数，后续晚到任务自行 `Release()`，不会重复释放。`OnClosing()` 重复调用时闸门空闲会立即返回并恢复计数，幂等。
- 2s 超时后可能仍有不响应取消的底层 HTTP/OCR 工作在后台收尾：其结果不会再进 UI/窗口；`OnClipboardUsageChanged` 在 Dispatcher 已关闭时转 `UsageLedger.TryPersist`（既有锁/三方合并），与 `OnClosing` 的保存竞争仍由 `SettingsStore` 既有机制兜底。未新增“强杀”或覆盖旧保存语义。

### 2.3 验证与未验证（如实）
- harness `F23-S01–S07`（源码结构断言）均 PASS：
  - `S01` `DisposeClipboardHotkey` 中 `OnClipboardShutdownRequested()` 先于 `UnregisterHotKey` 与 `_clipboardTranslateWindow?.Close()`；
  - `S02` `OnClipboardShutdownRequested` 先置 `_clipboardShuttingDown = true` 再 `CancelClipboardOperation()`；
  - `S03` 三入口（F9 剪贴板 / F8 截图 OCR / 重译）均有 `_clipboardShuttingDown` 守卫；
  - `S04` `InitClipboardHotkey` 订阅 `ClipboardOperationShutdownRequested`；
  - `S05` `OnClosing` 先 `Invoke` 取消事件，再有界 `_clipboardTranslateGate.Wait(2000)` 并在成功后 `Release()`（无无限 `Wait()`）；
  - `S06` 等待发生在 `SaveSettings()` 之前，且保留 `pauseSave.Wait(3000)`；
  - `S07` 注释说明 OCR 截图/识别 UI 续体走安全 detach。
- App Release 构建 0 错误通过（见 1.4）；selftest 1399/1399 通过（其中包含会调用 `MainViewModel.OnClosing()` 的既有测试如 `SelfTest.Proofread.cs`，未出现回归）。
- **未单独验证**：真实 WPF 主窗关闭 + F9/F8/重译慢在途（如延迟 15s 的 HTTP 桩/慢 OCR）的行为实测；`F23-S01–S07` 只是源码断言，不等价于运行时证明。并行生命周期回归（`tools/ui-lifecycle-regression`）正由其他智能体运行并修改其自身脚本；本次没有并行/重复运行 48 项真实 UI 生命周期脚本（避免与正在运行的实例争抢全局热键/剪贴板），因此 **48 项生命周期结果需由 lead 在包含本改动的构建上确认**。
- 建议后续真实验收：隔离 `GTBOX_DATA_DIR` + 慢回环桩启动 GUI，F9/F8/重译在途时关闭主窗：确认 5s 内退出、关闭耗时有界（无在途时立即；慢在途最多约 2s 等待）、日志无未处理异常、不再出现写已关闭浮窗/Dispatcher 的异常、最终 usage 不丢/不重复；再跑 `tools/ui-lifecycle-regression/run-ui-lifecycle.ps1` 48/48。

## 3. 交付文件清单
- 源码：`src/GTBox.Core/Translation/ProviderReliability.cs`、`src/GTBox.Core/Server/LocalTranslationServer.cs`、`src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs`、`src/GTBox.App/MainViewModel.cs`（仅上述关闭/取消段）。
- 隔离 harness：`tools/quality-fixes-test/f35-f23/F35F23FixTest.csproj`、`Program.cs`、`run.ps1`。
- 证据：`tools/quality-fixes-test/f35-f23/results.txt`、`existing-provider-fallback.log`、`existing-local-fallback.log`、`existing-selftest.log`、`existing-app-build.log`。
- 本报告：`docs/evidence/info-fixes-f35-f23.md`。
