# GTBox 1.86.0–1.87.2 只读质量审查 / 对抗测试报告（2026-12-20）

- **审查对象**：`E:\Downloads\DeepSeek\GTBox`，基线 **HEAD `c04141c`（1.87.2）**；范围 `1.85.43 → 1.87.2` 新代码（1.86.0–1.87.2 发行说明对应的 H1 剪贴板/OCR、H4 回退、H5 暂停/预估、TM/资产包/补丁包、校对安全网、hidden settings、Embed 校准）。
- **角色 / 方式**：只读静态审查 + 隔离 PoC（子智能体 `quality-review-187`，task-39）。未修改生产源码/版本号，未 commit/push/Release/签名；未接触 H 真实数据、外网、真实 Key。仅写入 `tools/quality-review-20261220/` 与本报告。
- **隔离 PoC 工程**：`tools/quality-review-20261220/QualityReviewPoC/`（只引用 `GTBox.Core`；数据全在测试输出目录 `_runtime` 临时目录 + 本机 `127.0.0.1` 回环 HTTP 桩，不访问外网）。
  - `results-head-c04141c.txt`：用 `git archive HEAD src/GTBox.Core` 解到 `tools/quality-review-20261220/head-src/` 的**基线源码**构建出的 PoC 结果（权威复现）。
  - `results-worktree-concurrent-fix.txt` / 工作树重跑日志：审查后段**主代理已在工作树并行修复 F-01/F-02**（`TranslationMemoryStore.cs` 保留旧表+拒绝覆盖写入；`GlossaryStore.SaveOrThrow()` + `AssetPack.Import` 改调它，均未提交）。对工作树重跑：A 不再丢数据、B1 由“假成功”变为抛 `IOException` 并回滚。其他工作树改动（H2/XUnity 等）非本子智能体所做。
- **限制**：未做真实 UI 自动化（第一轮已发现 UI 自动化失败不算产品缺陷）；UI/线程竞态类发现以静态代码路径证实（已注明）；Core 类发现以 PoC 实测为准。

## 0. 结论摘要

| 编号 | 严重度 | 结论 | 类型 | 状态 |
|---|---|---|---|---|
| F-01 | **High** | TM 瞬时读取失败被当空库，下一次 Merge 清空原翻译记忆 | 已证实（PoC A，HEAD） | 主代理修复中（工作树重跑已不丢） |
| F-02 | **High** | 资产包导入时 `GlossaryStore.Save()` 吞异常，Import 假成功、术语未落盘、TM 已落盘 | 已证实（PoC B1/B2，HEAD） | 主代理修复中（SaveOrThrow，工作树重跑已抛异常回滚） |
| F-03 | Medium-High | 剪贴板翻译不传 CancellationToken；在途关闭浮窗后结果丢失并误报“异常”，请求仍扣 usage | 静态证实（路径明确） | 待修 |
| F-04 | Medium | F8/F9 独立防重入却共用同一浮窗、无代际校验，结果可交叉覆盖 | 静态证实 | 待修 |
| F-05 | Medium | 补丁包真实导入在 UI 线程同步校验 + O(rows×segments) 匹配，大项目 UI 冻结 | 静态证实 | 待修 |
| F-06 | Medium | 连通性自检被取消/中途异常时已入账的探针 usage 不落盘（退出即丢） | 静态证实 | 待修 |
| F-07 | Medium | 回退成功后返回/浮窗显示 tokens 只含最后一次成功尝试，实际总账含失败尝试 | 已证实（PoC D，60 vs 0） | 已知限制的 UI 延伸，待修 |
| F-08 | Medium | 资产包导入后台线程直接改 `GlossaryStore.Entries` 未持 `_gate`，与翻译并发读竞态 | 静态证实 | 待修 |
| F-09 | Medium | OCR 失败/无文字/同语言状态仍处于“可重译原文”模式，点“重新翻译”不会重新截图/OCR | 静态证实 | 待修 |
| F-10 | Medium | 截图 OCR 前隐藏的剪贴板浮窗，在取消框选后不恢复显示 | 静态证实 | 待修 |
| F-11…F-36 | Low / 信息 | 见下文（性能、UX、计数、消费点遗漏、已知限制边界等） | 多为静态证实；推演已注明 | — |

> 说明：1.86.1/1.87.0 发行说明已列的限制（缓存键以主引擎前缀、本机服务无项目 TM、每候选仅 1 次、F8/F9 被占用无提示、多屏混合 DPI 未测、UI 自动化失败等）**不重报为缺陷**；F-07 是“已知限制”在剪贴板/OCR 浮窗上额外的用户可见误导，单列并标注。

---

## 1. 发现清单（按严重度）

### F-01 [High / 已证实·PoC A] 翻译记忆库瞬时读失败 → 空库落盘清空原 TM
- **位置（HEAD）**：`src/GTBox.Core/Assets/TranslationMemoryStore.cs` `EnsureFreshLocked` L161-206（catch L199-205）、`Merge` L298-332、`Enabled` setter L83-97、`ReplaceAll` L335-350。
- **触发**：`translation-memory.json` 已存在且含数据；另一进程/备份/同步/杀软瞬时以 `FileShare.None/Delete/Read` 独占；此时某 GTBox 实例（新启动进程、`ForDataDir` 新实例或首次查询入口）调用 `Count/TryLookup`。`File.ReadAllText` 抛 `IOException` 被 catch 当作“空库”：`_map` 清空、`_enabled=true`，并记下当前文件戳（或不存在）。锁释放后文件戳未变 → 不重读；此后任何写操作（`Merge/ReplaceAll/Clear/Enabled` 切换）基于空表 `PersistLocked` 覆盖磁盘。
- **影响**：**整库人工翻译记忆被清空**（仅剩本次新增条目），不可恢复；`Enabled` 被重置 true。
- **证据 / 实测**：`results-head-c04141c.txt` `[A/None]`、`[A/Delete]`、`[A/Read]` 三种共享模式：独占期间新实例 `Count=0`；解锁后 `Merge` 1 条新条目 → 内存/磁盘现存均 **1 条 `[回復]`**（原 `勇者よ/薬草` 2 条消失），`结论（数据丢失）=True`。工作树修复后重跑：解锁后 Merge 仍为 3 条，`结论（数据丢失）=False`。
- **修复建议**：区分“文件确实不存在”“JSON/版本损坏（可隔离留档）”“瞬时 IO/权限/锁失败”。瞬时失败保留上次内存、不提交文件戳、设 `_lastReadFailure`，下次重试；所有写路径先 `EnsureWritableLocked()`（读失败/未成功载入即抛异常拒绝覆盖）；JSON 损坏也须在留档成功后才允许重建。补 harness（锁文件+新实例+Merge）。
- **负责人**：主代理（**修复中**，工作树已改；需提交、补 harness 回归、重新构建发布）。

### F-02 [High / 已证实·PoC B1/B2] 资产包导入在术语落盘失败时假成功（内存已改、磁盘未写、TM 已写入）
- **位置（HEAD）**：`src/GTBox.Core/Assets/AssetPack.cs` `Import` L855-897（`glossary.Save()` L872 在 try 内）；`src/GTBox.Core/Translation/TranslationService.cs` `GlossaryStore.Save()` L429-483（catch L481 仅 `Log.Warn`；锁超时 L479 也只警告）。
- **触发**：导入 `.gtbpack` 时 `glossary.json` 不可写或被其它 GTBox 持锁超时（只读文件、路径被目录占用、磁盘满、权限拒绝、损坏且留档失败等）。`Save()` 吞掉所有异常返回；`tm.Merge` 正常写入；`Import` 不进 catch/不回滚，返回 `GlossaryAdded/Updated>0` 的成功结果。
- **影响**：界面/摘要报告“已导入术语 N 条”，内存表格也显示新增；但 `glossary.json` 磁盘未变，**重启后导入术语全部丢失**；同批 TM 已落盘造成半成功状态。回滚机制对该失败完全失效。
- **证据 / 实测**：`results-head-c04141c.txt`：
  - B1（目标 `glossary.json` 路径被目录占用）：`Import 返回 GlossaryAdded=1 TmAdded=1`；`内存 Glossary.Entries=1；磁盘 glossary.json 存在文件=False；TM 落盘条目=1`，`结论（假成功）=True`。
  - B2（`glossary.json` 只读，内存已有 1 条）：`Import 返回 GlossaryAdded=1；内存条数=2；磁盘条目=[既存]`，`结论（假成功）=True`。
  - 工作树（`SaveOrThrow`）重跑 B1：`AssetPack.Import` 抛 `IOException: 资产包导入落盘失败，已回滚到导入前状态：当文件已存在时，无法创建该文件。`（符合预期）。
- **修复建议**：`SaveOrThrow` 方向正确；另建议：回滚时若 TM 已写入而术语回滚保存再次失败，要保留明确可恢复状态/错误并提示重试或恢复 `glossary.json.gtbak`；把 `ArgumentException`（路径被目录占用）转为可读中文错误；补 harness（只读文件/目录占位/锁超时 → 抛错且内存/磁盘均回滚、TM 不落盘）；`glossary.SaveOrThrow` 成功之后 `tm.Merge` 失败时，回滚的第二次保存也要走严格路径并确认成功。
- **负责人**：主代理（**修复中**，工作树已改；需提交 + harness 回归）。

### F-03 [Medium-High / 静态证实] 剪贴板翻译在途关闭浮窗/退出：结果丢失误报“异常”，请求不取消仍扣 usage
- **位置**：`src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs` `TriggerClipboardTranslateAsync` L115-192、`TriggerScreenshotOcrAsync` L219-318、`RetranslateEditedOcrAsync` L321-350、`DisposeClipboardHotkey` L56-78；`src/GTBox.App/MainViewModel.Clipboard.cs` L61-105（`CancellationToken ct = default` 存在，但 UI 三处 `_vm.TranslateClipboardTextAsync(text)` 均未传）。
- **触发**：按 F9 后请求在途（慢网络/回退链/长文本），用户按 Esc 或 ✕ 关闭浮窗（`Closed` 回调把 `_clipboardTranslateWindow=null`），或退出主窗（`DisposeClipboardHotkey` 仅 `Close()` 浮窗）。`await` 返回后继续对已关闭的 `win` 调 `ShowResult/ShowOcrResult`，随后 `win.Topmost=true; if (!win.IsVisible) win.Show();` —— WPF 对已 Close 的 Window 调 `Show()` 抛 `InvalidOperationException`。外层 catch 中 `win ??= EnsureClipboardWindow()` 仍非 null（旧闭窗），再写“剪贴板翻译异常：…”并再次 `Show()` 抛错被内层 catch 吞掉 → 用户看不到任何结果。
- **影响**：① 已完成的译文被丢弃且记为“剪贴板翻译异常”；② 请求未被取消，仍占用 `_clipboardTranslateGate` 并真实计费/写缓存；③ 用户再次按 F9 时新请求只能在闸门后等旧请求结束；④ 退出时在途回调可能访问已开始关闭的 VM/Dispatcher（见 F-23）。
- **证据**：代码路径静态证实（未做真实 UI 自动化）。`TranslateClipboardTextAsync` 明确支持 `ct`（`WaitAsync(ct)`/`Task.Run` 可取消）；UI 从未传。
- **修复建议**：浮窗持有/外键 `CancellationTokenSource`，`Closed` 时 `Cancel()` 并清空引用；翻译回调只对仍 `IsLoaded && ReferenceEquals(_clipboardTranslateWindow, win)` 的窗口写入；`Show()` 前检查 `win.IsLoaded`；关闭分支不当作翻译异常；如需保留结果可在下次打开提示。
- **负责人**：H1 负责人 / 后续子智能体。

### F-04 [Medium / 静态证实] F8 与 F9 流程共用同一浮窗但各自独立防重入、无请求代际 → 状态/结果交叉覆盖
- **位置**：`ConstructivistShellWindow.Clipboard.cs` L33-36（三个独立标志 `_clipboardTranslating/_ocrTranslating/_ocrSelecting`）、L115-192（F9）、L219-318（F8）、L108-118（`RetryRequested` 无参数，按当前 `win.IsOcrMode` 分派）。
- **触发**：F9 在途时按 F8（或 F8 截图/OCR/翻译在途时按 F9）。F8 开始会 `Hide()` 并 `EnsureClipboardWindow()` 复用同一已加载窗口；两流程各自在 `await _vm.TranslateClipboardTextAsync` 后写 `win.ShowResult/ShowOcrResult`，无 requestId/代际校验；`_clipboardTranslateGate` 只串行化底层翻译，不约束界面写入顺序。
- **影响**：先发请求后完成时覆盖后发流程的加载/结果（旧剪贴板译文覆盖刚完成的 OCR 结果，或旧加载文案替换新状态）；`RetryRequested` 在模式被另一流程改写后分派到错误动作。
- **证据**：静态路径；`_clipboardTranslating` 不检查 `_ocrTranslating`，反之亦然；两处 await 后均直接写窗口。
- **修复建议**：单一 `_translateRequestSeq`（`Interlocked.Increment`）或每次触发 `Cancel` 旧 CTS；回调 `if (seq != _translateRequestSeq) return;`；`RetryRequested` 携带请求上下文/模式；F8/F9 统一互斥（一个在途时忽略或取消另一个）。
- **负责人**：H1 负责人 / 后续子智能体。

### F-05 [Medium / 静态证实] 补丁包真实导入在 UI 线程做校验 + O(rows×segments) 匹配，大项目界面冻结
- **位置**：`src/GTBox.App/MainViewModel.GamePatch.cs` `ImportGamePatchAsync` L98-118、`ImportGamePatchInteractiveAsync` L149-203（确认后 `await ImportGamePatchAsync(path, preview, …)`）；`src/GTBox.Core/Assets/GamePatch.cs` `ImportAsync` L811-859（`ReadAndVerify(path)`、`BuildPlan(contents, project, policy)` 在首个 await 前同步执行；`BuildPlan` L637-769：第一遍每行 `segments.Where(File+Locator+Original)`、第二遍每行 `segments.Where(Original)`，`ApplyRow` 再遍历候选）；对比 `Preview` 在 L161 被 `Task.Run` 包裹。
- **触发**：大项目（3–5 万段）× 补丁包数千行，在确认弹窗点“是”。`ReadAndVerify` 还会同步解压全部条目并算 SHA-256。
- **影响**：整个导入（解压+哈希+O(rows×segments) 字符串比较）在 UI 线程同步执行，无响应数秒到数十秒（10k 行×50k 段≈5 亿次比较）；用户可能以为卡死而强杀。
- **证据**：静态路径（预览在后台、真正导入没有）。
- **修复建议**：把 `ReadAndVerify+BuildPlan` 放 `Task.Run`/异步；匹配用 `Dictionary<(NormalizeFile, Locator, Original), List<Segment>>` + `Dictionary<Original, List<Segment>>` 索引降为 O(rows+segments) 期望复杂度；`persist` 继续走 `ProjectSaveQueue`；应用/回滚留 UI 线程或短临界区。
- **负责人**：补丁包负责人 / 后续子智能体。

### F-06 [Medium / 静态证实] 连通性自检中途取消/异常时，已完成探针的 usage 未落盘
- **位置**：`src/GTBox.Core/Translation/ProviderReliability.cs` `ProbeAsync` L389-403（`catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }` 跳过 L398-403 的 `UsageLedger.Accumulate`；正常/失败路径 L398-403 对每个探针 `Accumulate(settings, ctx)`）；`src/GTBox.App/MainViewModel.ProviderHealth.cs` `CheckProviderChainAsync` L82-113（只有 `CheckChainAsync` 正常返回才在 L97-101 `SaveSettingsDebounced(); RefreshStats();`；`catch(OperationCanceledException)` L104-107 与 `catch(Exception)` L108-113 只改文案不落盘）。
- **触发**：点“检查主备连通性”，第 1 个探针成功并带 usage（已 `Accumulate` 进内存 `Settings`），第 2 个探针期间用户点“停止”取消 → `ct` 取消、`ProbeAsync` rethrow；或后续探针抛未捕获异常。
- **影响**：第 1 个探针已真实消耗并记入内存总账的 tokens 不落盘；若此后退出/崩溃，预算累计少计、统计丢失（预算可被绕过/余额误显）；被取消的探针已写入 `ctx` 的 usage 也未入账。
- **证据**：静态路径。
- **修复建议**：`CheckProviderChainAsync` 用 `try/finally`，若 `Settings` 账本前后差值 >0 或任一 `TotalTokens>0` 就持久化+刷新统计；`ProbeAsync` 对 `ct` 取消也先入账已拿到的 usage（try/finally）；外层 catch 分支同样落盘刷新。
- **负责人**：H4 负责人 / 后续子智能体。

### F-07 [Medium / 已证实·PoC D] 回退成功后返回/浮窗显示的 tokens 只含最后一次成功尝试（实际总账含失败尝试）
- **位置**：`src/GTBox.Core/Server/LocalTranslationServer.cs` L396-404（每次尝试 `up/uc/ut = ctx.*` 覆盖）、L494-499（返回最后一次的 tokens）；`ConstructivistShellWindow.Clipboard.cs` L159（剪贴板状态行 `"{result.TotalTokens} tokens"`）、L210-216（OCR `FormatOcrTranslationInfo`）、L338（重译状态行）。
- **触发**：配置回退链，主引擎失败前已返回 usage（如 OpenAI 兼容接口 HTTP 200、`usage` 完整但 `content` 为空/只思考/条数不匹配 → provider 已 `AddUsage` 后抛 `thinking_only/count_mismatch`），备用引擎成功且不返 usage（LibreTranslate/Google/MyMemory 等）。
- **影响**：`ServerTranslationResult.TotalTokens=0`，剪贴板/OCR 浮窗显示“0 tokens”，用户以为免费；实际 `UsageLedger` 已入账 60、`UsageRequestsTotal=1`，预算被消耗、统计不一致；`/v1/chat/completions` 的 `usage` 同样少报（1.86.1 已列为已知限制，但剪贴板/OCR 浮窗状态行也少报是本轮新增 UI 的额外用户可见误导）。主/备单价不同时按主引擎展示费用也会错。
- **证据 / 实测**：`results-head-c04141c.txt` `[D]`（HEAD 与当前工作树输出相同）：本机回环桩：主 openai 返回 `usage={50,10,60}` + 空 content + reasoning → 抛 thinking_only；备 libretranslate 返回 `{"translatedText":"备用译文"}`。结果 `Ok=True Text=备用译文 FallbackUsed=True Attempts=2 FallbackAttempts=1`；`返回给调用方/浮窗的 tokens：Prompt=0 Completion=0 Total=0；账本实际入账=60；请求数=1`，`结论（少报）=True`。
- **修复建议**：`ServerTranslationResult` 增加 `BilledPromptTokens/BilledCompletionTokens/BilledTotalTokens`（或 `UsageDelta`）汇总本次所有尝试；浮窗状态行在回退场景显示“本次共 X tokens（含主引擎失败尝试）/ 备用 Y tokens”；至少在 `Attempts>1` 时不再展示会误导的“0 tokens”。`/v1/chat/completions` 契约可保持现状作为已知限制，但 UI 不应继承少报。
- **负责人**：H4/H1 负责人。

### F-08 [Medium / 静态证实] 资产包导入在后台线程直接改 `GlossaryStore.Entries` 且不持 `_gate`，与翻译并发读竞态
- **位置**：`src/GTBox.App/MainViewModel.AssetPack.cs` `ImportAssetPackAsync` L127-141（`Task.Run(() => AssetPack.Import(path, Glossary, TranslationMemoryStore.Shared, strategy))`）；`AssetPack.Import` L848-897（直接 `glossary.Entries.Add`、catch 中 `Entries.Clear(); AddRange(snapshot)`）；`GlossaryStore.Save` 的 `_gate`（TranslationService.cs L431）只包住保存不包住 Import 的修改；`GlossaryStore.SnapshotEntries` L147-179 在 `_gate` 内 `CopyTo` 并对空槽/长度变化重试；`MainViewModel.Clipboard.cs` 的 F9/OCR 翻译不经 `AcquireBusy`。
- **触发**：导入资产包（交互命令有 `!Busy`，但 `Busy` 只覆盖主翻译/队列；剪贴板 F9、OCR F8 在后台翻译时同样可触发）或直接调用 `ImportAssetPackAsync` API；翻译线程正 `Protect/Restore/Enforce` 读术语表，导入线程同时 `Entries.Add/Clear`。
- **影响**：`SnapshotEntries` 可能读到半更新列表（含部分新术语、缺另一些；或重试 3 秒后抛“术语表正在被其它线程修改”使本次剪贴板/OCR 翻译失败）；`Save()` 内 `MergeWithDisk` 与外部 `Entries` 修改并发，可能出现条目丢失/重复/基线错配；与 F-02 回滚叠加更脆弱。
- **证据**：静态路径（未做并发实测，标注为风险/竞态）。
- **修复建议**：`GlossaryStore` 提供受 `_gate` 保护的原子导入方法（锁内快照/基线→计算冲突→锁内短事务应用→`SaveOrThrow`→失败回滚），或导入在锁内完成；至少把 `Entries.Add/Clear/AddRange` 放进 `lock(_gate)`（并处理 `Save` 重入）；`AssetPack.Import` 不应直接操作公开 `List`。
- **负责人**：TM/资产包负责人 / 后续子智能体。

### F-09 [Medium / 静态证实] OCR 错误/无文字/源=目标语言状态点“重新翻译”不会重新截图或 OCR
- **位置**：`ConstructivistShellWindow.Clipboard.cs` L108-113（`OnClipboardWindowRetryRequested`: `win.IsOcrMode ? RetranslateEditedOcrAsync(win) : TriggerClipboardTranslateAsync()`）、L254-285（截图失败、识别失败、`rec.IsEmpty`、源=目标语言均调 `win.ShowOcrResult(..., "")`）；`ClipboardTranslateWindow.xaml.cs` L89-101（`ShowOcrResult` 设 `IsOcrMode=true; RetryButton.IsEnabled=true`）。
- **触发**：按 F8 框选后截图失败/识别失败/无文字/当前源语言=目标语言（提示未调用翻译），用户点浮窗“重新翻译”。
- **影响**：按钮不会重新截图/OCR，也不会恢复源语言；`RetranslateEditedOcrAsync` 读 `win.SourceText`（多为空串）→ 只提示“原文为空…”，或把“同语言未翻译”的识别文本按仍需翻译的假设重译（可能再次失败/提示）。用户误以为重试无效。
- **证据**：静态路径；这些分支均未区分状态。
- **修复建议**：窗口状态增加 `RetryKind`（`ReselectScreenshot/RetranslateText/Clipboard`）；失败/无文字/同语言状态的重试按钮走 `TriggerScreenshotOcrAsync` 或提示先改 OCR 语言/目标语言；`ShowOcrResult` 区分“可重译的识别结果”与“错误提示”。
- **负责人**：H1 负责人 / 后续子智能体。

### F-10 [Medium / 静态证实] 取消 OCR 框选后，先前隐藏的剪贴板浮窗不恢复
- **位置**：`ConstructivistShellWindow.Clipboard.cs` L219-243：进入时 `if (_clipboardTranslateWindow is { IsVisible: true }) _clipboardTranslateWindow.Hide();`；`overlay.ShowDialog(); rect = overlay.SelectedRect;` 用户 Esc/右键 → `rect is null` → `if (rect is null) return;`（finally 仅清 `_ocrSelecting`）；overlay 构造/ShowDialog 异常分支 L232-241 也没恢复原浮窗。
- **触发**：F9 已显示译文浮窗 → 按 F8 开遮罩 → Esc/右键/选区过小取消。
- **影响**：原剪贴板译文浮窗保持隐藏，用户丢失正在看的译文，得再按 F9 重新请求（可能再计费/剪贴板内容已变）；异常分支还会用“框选区域失败”覆盖原浮窗内容。
- **修复建议**：取消/异常分支恢复此前可见的浮窗（记录 `wasVisibleBeforeOverlay`，return 前 `Show()`）；异常分支保留原内容或把错误放不破坏原结果的提示区域。
- **负责人**：H1 负责人 / 后续子智能体。

### F-11 [Low / 静态证实] OCR 超时/取消后底层识别任务继续运行；静态 `OcrService.LastError` 可让并发调用误判
- **位置**：`src/GTBox.App/Ocr/ScreenOcrService.cs` L395-429（`recognizeTask = Task.Run(() => OcrService.RecognizePngAsync(png, windowsTag)); lines = await recognizeTask.WaitAsync(linked.Token)`；超时/取消只放弃等待不取消底层；L427 `var diag = OcrService.LastError ?? ""` 为全局静态）。
- **触发**：大图 OCR 超过默认 10s 超时或取消后；或同时有两个 OCR 调用（一次超时后底层继续运行，用户改语言重试）。底层任务稍后失败会写 `OcrService.LastError="识别异常…"`；另一个成功返回空列表的调用读到该静态错误 → 返回 `EngineFailure`（或反之先前调用清空 → 真正失败被当 Empty 成功）。
- **影响**：偶发误报“OCR 引擎识别失败”或把异常当“没有识别到文字”；超时任务继续占用 CPU/内存直到结束。
- **修复建议**：让识别返回结构化结果/异常而非静态 `LastError`；每次识别独立结果对象；超时后 observe 后台异常；无法取消底层 WinRT 时至少不要用共享静态状态做判定。
- **负责人**：H1 OCR 负责人。

### F-12 [Low / 静态证实] OCR 翻译入口参数校验三元两边相同（代码质量）
- **位置**：`ScreenOcrService.cs` L531-533：`FromRecognition(recognition, recognition is null ? OcrErrorCode.InvalidArgument : OcrErrorCode.InvalidArgument, recognition is null ? "识别结果为空。" : "翻译委托为空。", sw)`。
- **影响**：结果仍为 `InvalidArgument`，仅重复条件、可读性差/后续修改易错；非用户可见缺陷。
- **修复建议**：直接传 `OcrErrorCode.InvalidArgument`，或将两个空值检查拆开；加静态分析规则。

### F-13 [Low / 推演·未实测] OCR 归一化会删掉英文标点后的空格，中英混排标签/说明粘连
- **位置**：`src/GTBox.App/Ocr/OcrTextNormalizer.cs` L19-35（`IsCjkJoinChar` 把 ASCII `?!.,:;` 列为可合并字符）、L61-74（两侧均为 `IsCjkJoinChar` 时“丢弃整段空白”）。
- **触发**：OCR 行内英文标签/编号后接日文或中文，如 `"Note: 日本語"`（`prev=':'`、`next='日'` 都满足 join → 空格被删 → `"Note:日本語"`）、`"Version 1.0, 世界"`（逗号后空格同样被删）。
- **影响**：英文冒号/逗号/句号后的正常间隔被吃掉，混排文本可读性下降并可能影响翻译模型对分句/标签的识别；“かい ?”→“かい?” 的预期规则可保留更窄条件。
- **证据**：按代码推演，未在隔离 PoC 中对 App 程序集实测（需 WPF 引用）。
- **修复建议**：区分左右字符集：仅当空格左侧是假名/汉字/全角标点，或右侧是假名/汉字且左侧不是 ASCII 标点时删除；对 ASCII 标点仅在“CJK 字符 + 标点”一侧成立（如 `かい ?` 左侧为假名）时删；加混合中英、标签、数值用例单测。
- **负责人**：H1 OCR 负责人。

### F-14 [Low / 静态证实] 开跑前预估未扣除 TM 精确命中/机翻缓存命中，可能大幅高估
- **位置**：`src/GTBox.Core/Translation/TranslationEstimator.cs` L98-155、L211-225；`src/GTBox.App/MainViewModel.TaskControl.cs` `ComputeTranslationEstimate` L374-405（selector 仅 `IsPending(s, RetryFailed)`，未查 `TranslationMemoryStore`/`TranslationCache`）；实际命中路径 `TranslationService.cs` L1550-1581（TM/缓存命中不发请求、不计 usage）。
- **触发**：安装/导入人工 TM 资产包后或大缓存命中项目，运行“预估费用…”。
- **影响**：`待译约 N 条 / 计划请求 M / 预计 tokens/费用/耗时` 明显偏高（极端：全部 TM 命中仍显示大量费用），用户可能因此不敢开跑或误判预算将超；Notes 只说明“不含重试/回退/术语表/限速等待”，未说明不含 TM/缓存命中。
- **修复建议**：预估时按当前项目 GameId+语言对只读 `TryLookup`/缓存 key（或抽样）估算命中数，从 pending/plannedRequests 中扣除并显示“预计命中 TM X 条、缓存 Y 条、实际请求约 Z”；至少把“未扣缓存/TM 命中”写入 Notes/Detail。
- **负责人**：H5 负责人。

### F-15 [Low / 静态证实] 预估最坏请求数未计回退链长度，且文案自相矛盾
- **位置**：`TranslationEstimator.cs` L129（`worstCaseRequests = plannedRequests * (1 + Math.Max(0, settings.RetryCount))`）、L217（notes：“请求数…（不含失败重试、回退引擎与二分重试；按重试 N 次最坏约 X 个）”）。
- **触发**：配置回退链 + RetryCount>0 时任何预估。
- **影响**：最坏请求数上界偏低（真实最坏≈计划×(1+RetryCount)×(1+可用备用数)，另有 `TranslatePendingAsync` 的二分重试；回退模式 `allowSplit:false` 除外）；同一句先写“不含失败重试”后写“按重试 N 次”自相矛盾，预算紧张用户会低估风险。
- **修复建议**：`worstCase = planned * (1 + Math.Clamp(RetryCount,0,10)) * (1 + plan.Fallbacks.Count)`（标注不含二分）；拆开“计划请求/含重试上界/含回退上界”三段文案。

### F-16 [Low / 静态证实] “翻译术语…”传 `CancellationToken.None` 且不接 `_cts`，点“停止”不能取消
- **位置**：`src/GTBox.App/MainViewModel.GlossaryExtra.cs` L78-80；`GlossaryTranslator.cs` L190-201（对 `ct` 支持取消并在 L200 rethrow，但调用方传 None）。
- **触发**：术语表很大且主引擎慢/超时/回退重试多（RetryCount 最多 10、链长可达多个），点“停止”或想退出术语翻译。
- **影响**：`AcquireBusy("翻译术语")` 一直被占用，界面只能等待（每个失败候选最多 (RetryCount+1) 次×TimeoutSeconds，链式放大）；用户无法中止。
- **修复建议**：使用当前任务 CTS（如 `_cts?.Token ?? CancellationToken.None` 或专用 CTS 并在 Stop 里 Cancel）；`catch(OperationCanceledException)` 后仍保存已填写术语与已产生 usage（目前异常路径不刷新统计）。
- **负责人**：术语表负责人。

### F-17 [Low / 静态证实] 术语翻译用量按主引擎单价格式化，回退到其它引擎时费用估算错
- **位置**：`MainViewModel.GlossaryExtra.cs` L69-70（`ps = Settings.GetProvider(Settings.ProviderId)`）、L90-101（`usedText` 表示实际回退引擎，但 `TranslationService.FormatUsage(result..., ps)` 用主引擎 `ps` 单价）。
- **触发**：主引擎失败、备用引擎完成术语翻译且两者单价不同（或备用免费）。弹出用量行显示“已回退：xxx”但费用按主引擎单价算。
- **修复建议**：按 `result.UsedProviderIds` 分摊 tokens 与单价；混合来源时只显示 tokens+各引擎数量，不给可能错误的单一费用。

### F-18 [Low / 静态证实] 翻译完成后不刷新 TM 命中状态绑定；`TmStatusText` 可能滞后
- **位置**：`MainViewModel.AssetPack.cs` L31-57（`TmEnabled`/`TmStatusText` 读 `TranslationMemoryStore.Shared.Count/HitCount`）；仅 `TmEnabled` setter 和 import 触发 `OnPropertyChanged(nameof(TmStatusText))`；翻译流程（`RunTranslationAsync`、F9、OCR）命中后无通知。
- **触发**：队列/单项目翻译中命中 TM → 状态栏“翻译记忆：开 · 命中 N 次”不更新直到其它操作触发 PropertyChanged/重启。
- **影响**：仅展示滞后，不影响功能；易让用户以为 TM 没生效。
- **修复建议**：翻译完成/刷新统计处（统一 `RefreshStats` 或 `ProofreadDataChanged`）一并 `OnPropertyChanged(nameof(TmStatusText))`。

### F-19 [Low / 静态证实] 估算属性 getter 在绑定读取时同步做全量分块，大项目可能卡 UI；无异步/防抖
- **位置**：`MainViewModel.TaskControl.cs` L307-325（`TranslationEstimateText/DetailText/LastTranslationEstimate` getter 调 `EnsureTaskControlEstimate`）、L362-372（签名变化即同步 `ComputeTranslationEstimate`）；`TranslationEstimator.Estimate` L98-128 对全部 `project.Segments.Where(selector).ToList()` 后 `PreviewChunks`（`Chunk` 分组+`Coalesce` 多次 `Sum`）。
- **触发**：项目段数很大（数十万段）时 XAML 首次/筛选后读取这些属性，或执行“预估费用…”命令（`EstimateTranslationAsync` 同步计算完才返回 `Task.FromResult`，UI 线程执行）。
- **影响**：UI 线程一次全量枚举/分配/分块，可能短暂冻结；属性能风险，未实测大项目耗时。
- **修复建议**：命令走后台 `Task.Run`（只读快照或复制必要字段），getter 只读缓存并在需要时异步刷新；超大规模分页/节流。

### F-20 [Low / 静态证实] 队列模式在“回写/读项目”等非翻译步骤不响应暂停；“已暂停”文案可能早于实际静止
- **位置**：`MainViewModel.cs` L2311-2357（队列 foreach：`WaitTaskControlGateAsync` 只在项首；`item.Mode=="apply"` 走 `PreviewAndApplyAsync` 写回/加载期间不查暂停门；读取项目 `Task.Run(ProjectStore.Load)` 期间也不查）；`TaskControl.cs` L137-144（`WaitTaskControlGateAsync` 把 `_taskControlRunActive=false` 且不计在途）、L232-240（`PauseTranslation` 立刻设“正在暂停…”；ActiveBatches==0 直接触发 Drained 但 runActive=false 不落盘）；`ComputeTaskStateText` L271-283 仅凭 gate 状态就可能显示“已暂停（在途请求已收尾）”。
- **触发**：队列执行到“回写”项或切换加载项目时点暂停。`PauseTranslation` 不检查是否正在 apply/load，状态文案立即进入暂停/已暂停，但实际回写/文件操作仍在继续；下一项开始前才挂起。
- **影响**：用户认为已暂停可安全关机/改文件，实际仍在写回游戏文件；恢复后行为与提示不一致。
- **修复建议**：暂停门同样包住 apply/load 等耗时步骤（写回前后加 `WaitWhilePausedAsync/EnterAsync`），或在 apply 项期间禁用暂停/文案“当前回写完成后暂停”；状态文案与实际阶段绑定。
- **负责人**：H5 负责人 / 后续子智能体。

### F-21 [Low / 静态证实] 暂停自动落盘是未跟踪的后台 Task，run 结束不等待；与停止/最终保存时序未保证
- **位置**：`TaskControl.cs` L155-184（`Drained` 回调 `Task.Run(RequestTranslationSave(...))`，仅存 `_lastPauseSaveTask`）、L186-221（`EndTaskControl` 清 gate/服务引用，不等待 pause save）、L94（注释承认可为 null）。`MainViewModel.cs` L2532-2537 finally `EndTaskControl(); _cts?.Dispose(); _cts=null; ApplyFilter(); Glossary.Save()...`。
- **触发**：暂停后立刻点“停止”/关闭窗口；pause save 可能仍在 `ProjectSaveQueue` 排队/写盘，run 结束的最终 checkpoint 或下次任务保存与它并发/乱序；`_lastPauseSaved` 在 EndTaskControl 被重置 false，用户看不到暂停保存是否真正完成。
- **影响**：极端时序下暂停落盘失败被忽略（仅计数）；`_lastPauseSaved` 状态竞争（后台线程改写 volatile bool）；退出时未等待可能在进程关闭时截断保存（若 ProjectSaveQueue 事务保障则风险降低，但未 await 无法保证“已保存”文案真实）。
- **修复建议**：保存暂停任务并在 run 结束/退出前 `await`（或取消过期任务并等待队列）；`NotifyTaskControlStateChanged` 检查 `Task.IsCompletedSuccessfully`；避免 UI 状态依赖后台先后写 bool。
- **负责人**：H5 负责人。

### F-22 [Low / 推演·UX] OCR 语言下拉切换不影响“重新翻译”的源语言，直到下一次成功 OCR
- **位置**：`Clipboard.cs` L202-208（`SyncOcrSourceLanguage` 仅在成功识别后 L279 调用）、L196-200（`SelectedOcrLanguage` 读 ComboBox）、L321-350（`RetranslateEditedOcrAsync` 不读取/同步 OCR 语言，直接 `_vm.TranslateClipboardTextAsync(edited)` 用当前 `Settings.SourceLang`）。
- **触发**：F8 用日语识别 → 浮窗可编辑原文 → 用户把 OCR 语言下拉改为 `en-US`（或 `zh-CN`）再点“重新翻译”，期望按英文/中文重译，但源语言仍是 `ja`。
- **影响**：修改后重译的源语言与下拉显示不一致，译文可能错误；用户以为是 OCR 语言设置问题。
- **修复建议**：重译前按当前 OCR 语言调用 `SyncOcrSourceLanguage(SelectedOcrLanguage())`（或把语言绑到结果对象并提示“重译沿用识别时的语言 ja”）；若按设计沿用旧语言，应在浮窗状态提示当前源语言。
- **负责人**：H1 负责人。

### F-23 [Low / 静态证实] 主窗关闭仅 Close 浮窗，不取消/等待在途 OCR 与翻译；退出期间仍可能回调落盘
- **位置**：`Clipboard.cs` L56-78（`DisposeClipboardHotkey` 只 `UnregisterHotKey` + `Close()`，不 Cancel）；`MainViewModel.cs` `OnClosing`（`_timer.Stop(); _settingsSaveTimer?.Stop(); …`）与 `Clipboard.cs` L154-177（`OnClipboardUsageChanged` 在 Dispatcher 已关闭时转 `UsageLedger.TryPersist`）。
- **触发**：F8/F9 翻译在途时关闭主窗（退出）；`_ocrTranslating/_clipboardTranslating` 在途 `await` 仍会在进程结束前恢复并写已 Close 浮窗（见 F-03），`OnClipboardUsageChanged` 可能与关闭时保存流程竞争写 `settings.json`。
- **影响**：退出时偶发未处理异常/最后 usage 未落盘或多一次保存覆盖；已花费请求不会因退出停止。
- **修复建议**：主窗关闭时 Cancel 所有 H1 CTS（并给 `TranslateClipboardTextAsync` 传 token），等待在途任务短暂超时或 detach 后忽略结果；关闭前统一 `TryPersist` 一次。
- **负责人**：H1 负责人。

### F-24 [Low / 静态证实] 每次本机单条翻译新建并释放 HttpClient；剪贴板每次新建 LocalTranslationServer
- **位置**：`LocalTranslationServer.cs` L337（`using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, _settings.TimeoutSeconds)) };`）；`MainViewModel.Clipboard.cs` L114（每次 `new LocalTranslationServer(0, Settings, Glossary, Cache, OnClipboardUsageChanged)`）。
- **触发**：频繁 F9/OCR 小文本翻译；每个请求新建连接池/套接字并 dispose，HTTPS 需重新 TLS 握手；配置 TimeoutSeconds<10 被静默抬到 10（该抬升 1.86.1 限制已披露）。
- **影响**：性能/端口/连接复用差，极端高频下 TIME_WAIT 压力；无功能正确性问题。
- **修复建议**：共享长生命周期 `HttpClient`（或 `SocketsHttpHandler` + 按请求 CTS 控制超时）；剪贴板服务复用或轻量静态入口。
- **负责人**：H4 负责人。

### F-25 [Low / 静态证实·UX] “查找替换”默认只预览 VM 当前 `Segments`（筛选后+最多 3000 条），全量替换易遗漏
- **位置**：`MainViewModel.FindReplace.cs` L179-181（`FindReplacePreviewCommand` 无参 → `FindReplacePreview()`）、L213-239（`scope ?? Segments`；Warnings 仅当 visible<total 时提示）；`FindReplacePreviewWhere(null)` L243-250 才扫整个项目。
- **触发**：用户有筛选/搜索词或项目>3000 段时点“预览并替换”（命令入口）；只有看了 Warnings 才会发现“当前范围是界面筛选后的前 N 条”。
- **影响**：以为已全项目替换，实际只改可见子集；警告嵌在长 Summary 中易被忽略。
- **修复建议**：命令默认全项目（或默认“全部/当前筛选”单选并持久化）；若确为子集，把“仅处理 X/Y 条（已截断）”做成醒目独立提示/确认弹窗。
- **负责人**：校对安全网负责人。

### F-26 [Low / 静态证实] 单条撤销命令按 `Segment.Id` 字符串解析时，项目内 Id 重复会撤销错误条目
- **位置**：`MainViewModel.FindReplace.cs` L679-685（`if (parameter is string id …) return Project?.Segments.FirstOrDefault(s => s.Id == id)`）；`TranslationEditJournal.cs` L45（注释明确“同一个文件里 Id 可能重复”）；命令参数约定 L195-204。
- **触发**：XAML/调用方把行的 `Id`（字符串）作为 CommandParameter（同文件/不同文件 `Segment.Id` 重复的引擎数据）；`ResolveProofreadSegment` 取到第一条而非被选中的对象。
- **影响**：点某行“撤销上条编辑”会尝试撤销另一条同 Id 译文（仅当另一条有匹配历史且当前值等于历史新值时才改，仍可能误改）；`CanUndoLastEditFor` 也随之误判。
- **修复建议**：只接受 `Segment` 对象参数，或组合键 `(File, Locator, Id)` + 引用校验；命令参数不接受裸 Id 字符串（或要求对象引用相等）。
- **负责人**：校对安全网负责人。

### F-27 [Low / 静态证实] 补丁包 `ApplyRow` 计数集合不互斥，`AlreadySame/Updated/Filled` 统计可能重复或残留
- **位置**：`GamePatch.cs` `BuildPlan.ApplyRow` L671-699：`same.Add(seg)` 后其他分支（覆盖分支 L687-692 只 `updated.Add; filled.Remove; kept.Remove`，没有 `same.Remove`；`filled` 分支 L676-682 也没有 `same.Remove`）。
- **触发**：补丁内多行匹配同一段（第一遍精确匹配一行 + 第二遍同原文回退行，或同原文多行不同译文），且 `ExistingPolicy=overwriteExisting` 或一行先与当前相同、后被另一行覆盖。
- **影响**：预检/摘要数字可能自相矛盾（同一段既 `AlreadySame` 又 `Updated`，或 `Filled+Updated+AlreadySame+Kept > Matched`）；写入结果本身正确（由 `plan.Changes` 驱动），但用户看到的统计不准。
- **修复建议**：用每段单一状态 enum（Filled/Updated/Kept/Same/None），应用行时 `state[seg]=…`，最后按状态计数；补 harness。
- **负责人**：补丁包负责人。

### F-28 [Low / 静态证实·UX] 补丁包第二遍按原文回填对所有同原文段生效（忽略文件/上下文）
- **位置**：`GamePatch.cs` L728-740（fallback：`segments.Where(s => !s.Excluded && s.Original == row.Original)`，不限制 File/Locator）；L705-727 第一遍精确匹配。
- **触发**：补丁包中某行 File/Locator 与当前项目不一致（例如不同移植版/不同地图文件路径差异，但原文相同），第二遍会把它当作同文翻译填充到当前项目所有同原文段（即便这些段属于不同角色/上下文）。
- **影响**：这是有意的“精确失败→同文回退”便利，但确认弹窗只显示“匹配当前项目 M 行/未匹配忽略 N 行”，未提示“其中 K 行为按原文泛匹配到全部同文段”；同一原文多义时译文可能串上下文（默认只填空译文，已译不同会保留，降低风险）。
- **修复建议**：预检结果区分 `MatchedExact/MatchedByOriginalFallback` 与预计影响段数并在确认框说明；可选“仅精确匹配(File+Locator)”开关；默认安全策略保持。
- **负责人**：补丁包负责人。

### F-29 [Low / 静态证实·UX] “导入仅新增/导入范围”只作用于文本术语导入，不作用于 `.gtbpack` 资产包导入
- **位置**：`MainViewModel.cs` L1362-1379（`GlossaryImportAddOnly/GlossaryImportScopeIndex` 绑定 Settings）、L2999-3000（`GlossaryImport.FilterByScope(entries, Settings.GlossaryImportScope, SelectedGame?.Id)` / `Plan(..., GlossaryImportAddOnly)` —— 仅文本导入路径）；`MainViewModel.AssetPack.cs` L84-92、L170-199（资产包导入固定 `DefaultAssetPackImportStrategy`：`GlossaryConflict="skip"`、`GlossaryScope="all"`，不读这两个设置）；`AssetPack.cs` L738-749 策略可设但 UI 未暴露。
- **触发**：用户在术语表页勾选“导入仅新增”或把“导入范围”设为“只全局/只本游戏”，然后在翻译中心点“导入资产包…”。
- **影响**：资产包导入仍按“全部/只新增”执行，用户设置被静默忽略（反之取消勾选“仅新增”，资产包仍只新增，无法通过 UI 覆盖）；选项置于术语工具行紧邻“导入术语”，易让人以为适用于所有术语导入。
- **修复建议**：资产包导入也读取这两个设置映射到 `AssetPackImportStrategy`（或在资产包确认弹窗显示其固定策略并加说明“仅作用于文本术语导入”）。
- **负责人**：术语表/TM 负责人。

### F-30 [Low / 静态证实·UX] 窗口关闭后的错误分支沿用旧 `win` 对象，二次 `Show()` 异常被静默吞掉、错误信息丢失
- **位置**：`Clipboard.cs` L98-106（`EnsureClipboardWindow` 只判 `IsLoaded`；`Closed` 仅清字段）、L182-186（catch 分支 `win ??= EnsureClipboardWindow()`，`win` 若为已关闭旧对象则不会重建，`ShowResult` 后 `Show()` 再次抛错被内层 catch 吞）。
- **触发**：同 F-03（在途关闭浮窗）。
- **影响**：错误/译文完全不可见，仅日志可能有无；用户需重新触发。
- **修复建议**：catch 分支不用旧 `win`，重新 `EnsureClipboardWindow()`；统一 `SafeShowResult` 捕获窗口关闭异常并记录；见 F-03。
- **负责人**：H1 负责人。

### F-31 [Info / 静态证实] `RetryCount` getter 钳到 0-10，但消费点用原始 `Settings.RetryCount`，旧配置>10 时显示与行为不一致
- **位置**：`MainViewModel.HiddenSettings.cs` L9-19（getter/setter `Math.Clamp(...,0,10)`）；`TranslationService.cs` L1900（`for (attempt = 0; attempt <= Math.Max(0, retries); …)` 无上限钳制）。
- **触发**：旧 `settings.json` 或脚本写入 `RetryCount=15`（此前 hidden setting 无 GUI 校验）→ 新版 GUI 显示 10（getter 钳）但实际主翻译仍最多重试 15 次；此外 `GlossaryTranslator` 用原始值不重试，仅主翻译受影响。
- **影响**：显示与实际不符，最坏等待/费用放大；仅边界。
- **修复建议**：`AppSettings` 载入时归一（或 `TranslationService` 用 `Math.Clamp(retries,0,10)`）；getter 若保持只读就不要钳（或 setter 外也写回）。
- **负责人**：设置治理负责人。

### F-32 [Info / 已实测·反向] 查找替换正则未发现“按段线性超时放大”；单次最坏≈一次超时（但同步执行、无取消）
- **位置**：`FindReplaceEngine.cs` L196-205（`foreach (Match m in regex.Matches(text))` 包在 try/catch `RegexMatchTimeoutException`，首次超时即 `return ErrorPreview`）；`MainViewModel.FindReplace.cs` L213-239（VM 预览同步方法，命令在 UI 线程调用；`RegexTimeoutMs` 可设到 10000）。
- **证据 / 实测**（`results-head-c04141c.txt` `[C]`）：12 段 `"aaaa…!"`、`Find="(a+)+$"`、`RegexTimeoutMs=100` → 总耗时 **116ms**、`HasError=True`、Error=正则匹配超时；若按段放大应≥1200ms；结论：首次超时即整体返回，不放大（**不是缺陷**）。`[C2]`：替换 `\N[1]` 被阻止（原因：命中位于受保护标记内）、普通替换后保留标记 `\N[1] 您好 世界`、替换为 `{0}` 被拒绝（会引入新受保护标记）→ 保护规则抽查 3/3 符合预期。
- **残余风险（低）**：`RegexOptions.Compiled` 首次 JIT + 单次最坏可达 `RegexTimeoutMs`（可配 10s），同步跑在 UI 线程且无 CancellationToken；大项目正常（不超时）匹配时 `Compile` 的 CPU/分配也在 UI 线程。建议把 `FindReplacePreview` 命令加后台执行+CancellationToken，并评估超时默认/上限。
- **负责人**：校对安全网负责人。

### F-33 [Info / 静态证实] 剪贴板读取两次 Win32 调用非原子，剪贴板被占用时直接报“读取剪贴板失败”
- **位置**：`Clipboard.cs` L122-134：`raw = Clipboard.ContainsText() ? (Clipboard.GetText() ?? "") : "";` 外层 catch 提示失败并返回，无重试（其它进程 `OpenClipboard+EmptyClipboard` 期间 WPF 常抛 `COMException CLIPBRD_E_CANT_OPEN`）；`Clipboard.SetText` 复制译文 L103-117 同样仅单次 try。
- **触发**：用户复制大图/富文本、或其它程序持续占用剪贴板时按 F9；或复制译文时剪贴板被占用。
- **影响**：偶发提示“读取剪贴板失败”/“复制失败”，需重按；无损坏。
- **修复建议**：最多 3 次、间隔 40–60ms 重试（或直接 `GetText` 一次捕获 `COMException`），`SetText` 同样重试；失败保留原浮窗内容。
- **负责人**：H1 负责人。

### F-34 [Info / 核对后无缺陷] 连通性自检每个探针入口都检查预算；仅最后一个探针可能让总量略超预算（小样例，可接受）
- **位置**：`ProviderReliability.cs` L350-357（`ProbeAsync` 入口 `IsBudgetReached` 预检）、L398-403（探针结束无条件 `Accumulate`）；`CheckChainAsync` L318-320 顺序调用主/备探针。
- **结论**：不会在已越界后继续发后续探测请求（下一探针入口即拦截）；单次小样例可能越过极小的剩余预算，属可接受的探测成本。**不列为缺陷**。

### F-35 [Info / 静态证实] `ProviderFallback.ScrubSecret` 只清除当前候选的 ApiKey；错误消息若含其它候选密钥不会被脱敏
- **位置**：`ProviderReliability.cs` L259-265；`LocalTranslationServer.cs` L417 用 `cand.ApiKey`；`ProviderHealthChecker` L407 用 `ps.ApiKey`。
- **影响**：正常异常不含其它密钥；但若错误页/代理回显请求头等含其它引擎密钥，只有当前 key 被替换为 `***`，`AttemptErrors` 展示时可能泄漏。
- **修复建议**：聚合/展示前遍历所有已配置非空 `ApiKey`（长度≥8）做 scrub，或在 UI 层统一 scrub。
- **负责人**：H4 负责人。

### F-36 [Info / 静态证实] `GlossaryTranslator` 预算熔断批次内口径核对（无缺陷）
- **位置**：`GlossaryTranslator.cs` L262-268：失败批次计入 `Failed`，剩余未处理按 `todo.Count - min(i+batch, todo.Count)` 计 `Deferred`，不重叠；`progress` 仍会推进到批尾。
- **结论**：口径正确，仅记录核对结果，不列为问题。

---

## 2. 隔离 PoC / 对抗测试结果（≥3 个高风险流程）

PoC 工程：`tools/quality-review-20261220/QualityReviewPoC/Program.cs`（`QualityReviewPoC.csproj` 引用当前工作树 Core；`QualityReviewPoC.Head.csproj` 引用 `git archive HEAD src/GTBox.Core` 解压出的 `head-src/` 基线源码）。运行方式（仅本机、隔离目录、回环 HTTP）：

```powershell
cd E:\Downloads\DeepSeek\GTBox
dotnet run --project tools\quality-review-20261220\QualityReviewPoC\QualityReviewPoC.Head.csproj -c Release
```

全量输出见 `tools/quality-review-20261220/results-head-c04141c.txt`（基线 HEAD）与 `results-worktree-concurrent-fix.txt`（工作树并行修复后）。

| PoC | 高风险流程 | 构造 | 基线 HEAD `c04141c` 实测 | 判定 |
|---|---|---|---|---|
| A | 翻译记忆库瞬时读取失败 + 后续合并 | 写 2 条 TM → 外部以 `FileShare.None/Delete/Read` 独占 `translation-memory.json` → 新 Store 实例 `Count` → 释放锁 → `Merge` 1 条新条目 | 三种共享模式：独占期间 `Count=0`；解锁后 Merge 后内存/磁盘均 **仅 1 条 `[回復]`**，原 `勇者よ/薬草` 被清空 | **已证实数据丢失（High）**；工作树修复后重跑为 3 条、不丢 |
| B | 资产包导入的落盘事务/回滚 | 导出 1 条术语 + 1 条 TM 的 `.gtbpack` → 目标 `glossary.json` 分别被目录占用(B1)/只读(B2) → `AssetPack.Import` | B1：`GlossaryAdded=1 TmAdded=1`，内存 1、磁盘无 glossary 文件、TM 1 条；B2：`GlossaryAdded=1`，内存 2、磁盘仅 `[既存]` | **已证实假成功（High）**；工作树 `SaveOrThrow` 后 B1 抛 `IOException` 并回滚 |
| C | 查找替换（正则超时/控制码保护） | 12 段 `"aaaa…!"` + `(a+)+$`，单段超时 100ms；另 `\N[1] 你好 世界` 三种替换 | 总耗时 116ms 即整体返回超时错误（非 12×100ms）；替换控制码/引入 `{0}` 被拒、普通替换保留标记 | **反向验证通过，不构成缺陷**；保护规则 3/3 符合；残留低风险见 F-32 |
| D | 本机服务回退链 usage/预算 | 本机回环 HTTP 桩：主 openai 返回 `usage={50,10,60}` + 空 content + reasoning（thinking_only 失败）；备 libretranslate 返回成功无 usage | `Ok=true Text=备用译文 FallbackUsed=True Attempts=2 FallbackAttempts=1`；返回 `Prompt=0 Completion=0 Total=0`；账本实际 `CumulativeTokens=60`，`UsageRequestsTotal=1` | **已证实少报（Medium）**，浮窗显示“0 tokens”而实际已入账 60；工作树同一输出 |

补充说明：
- PoC A 最初版本用“已有缓存的同一 Store 实例”未能复现（同戳直接返回旧表）；改为“文件被锁时新建实例（模拟重启/另一入口首次查询）”后稳定复现，说明问题窗口是**首次读取/戳变化后的读取失败**，与真实场景（重启、资产包导入前新建 Store、备份后首次访问）一致。
- PoC B 在基线同时验证目录占位与只读文件两类落盘失败；工作树修复后 B1 抛错、B2 被 B1 抛错中断（同一严格保存路径），不再返回假成功。
- PoC D 的 60 tokens 来自主引擎失败尝试的 `ProviderContext.AddUsage`；备用 libretranslate 无 usage 字段，所以返回结果 Total=0；若主引擎失败发生在未返回 usage 的网络/HTTP 层则不会出现差值（未虚增），与实现一致。

## 3. 已核对、未发现缺陷的点（避免误报）

1. **热键生命周期**：`InitClipboardHotkey` 在 `SourceInitialized` 注册 F8/F9，`DisposeClipboardHotkey` 在关闭时 `UnregisterHotKey` 两个 ID 并 `RemoveHook`；路径成对（`ConstructivistShellWindow.xaml.cs` L116/L124）。注册失败静默不影响按钮（已披露限制）。
2. **XAML 新绑定**：1.87.1/1.87.2 新增的 `RetryCount`、`AutoScanGlossary`、`ExportOnlyUntranslated`、`ExportProtectControlCodes`、`ExportWithGlossary`、`AllowIl2CppAutoInstall`、`UnityCjkFontPath/UnityTmpFontPath`、四个字体命令、`EmbedFixDpiScaling/EmbedFollowPanel/EmbedFixedWidth/EmbedFixedHeight`、`AutoBackup`、`EmbedCalibrationOffsetX/Y/ScalePercent`、`SaveCalibrationToGameCommand/ClearCalibrationForGameCommand`、`GlossaryImportAddOnly/GlossaryImportScopeOptions/GlossaryImportScopeIndex` 全部在 MainViewModel 有同名 public 属性/命令（逐项核对）；`RefreshCommands()` 用反射遍历所有 `RelayCommand/AsyncRelayCommand` 属性触发 `RaiseCanExecuteChanged`，`SelectedGame` setter 末尾调用 `RefreshCommands()`，因此校准“存为/清除当前游戏校准”按钮随选中游戏启停会刷新（`MainViewModel.cs` L758-787、L4043-4055）。WPF `UpdateSourceTrigger=LostFocus` 数值绑定非法输入保留旧值属标准行为。
3. **暂停门 `TranslationTaskGate`**：`EnterAsync/Exit` 与 `Pause/Resume` 在 `_sync` 下状态一致；`Resume` 后立即 `Pause` 的等待者会在循环中重新检查 `_paused` 并等待新 TCS；取消时 `WaitAsync(ct)` 抛 OCE 且 finally 扣 `_waitingBatches`、不计在途；`passedBatchGate` 在 `EnterAsync` 返回后立即置 true（无 await 间隙），finally 中 `Exit` 不漏计（`TranslationTaskGate.cs` 全 157 行、`TranslationService.cs` L1523-1537、L1782-1816）。
4. **预算复查**：回退前/暂停恢复后/队列每项前均复查 `UsageLedger.IsBudgetReached(Settings, RunTotalTokens)`；`ResumeTranslation` 在预算已满时拒绝并保持暂停（`TaskControl.cs` L243-259、`TranslationService.cs` L1625-1637）。`GlossaryTranslator` 批前/候选失败后均检查预算并不再发备用（L138-173、L217-236）。
5. **查找替换核心语义**：`Apply` 仅在“当前 `Translated == Before` 且仍在项目内”时写入，过期跳过并计 `SkippedStale`；`Undo` 仅恢复“当前 == After”的条目；保存失败 `RollbackApplied` 仅回退仍等于 After 的条目，不覆盖并发新编辑（`FindReplaceEngine.cs` L351-454、`MainViewModel.FindReplace.cs` L310-325、L394-407）。C2 抽查保护规则符合预期。
6. **AssetPack/GamePatch zip 读取侧**：不落盘解包，仅内存 `ReadBounded`（声明大小+实际读取双上限、压缩比上限、条目数/总量上限、扁平文件名白名单、重复条目拒绝、manifest 清单大小+SHA-256 一一对应校验）；GamePatch `IsSafeRelativeFile` 拒绝绝对路径/盘符/`..`/非法字符；原文回填仅作用于项目内存段落，从不写游戏文件（`AssetPack.cs` L471-680、`GamePatch.cs` L305-345、L430-590、L811-859）。
7. **H4 回退分类**：401/403/402/456/缺 Key/配置/取消/预算不回退；超时（HttpClient.Timeout 包装成 TranslationException "timeout" 或未取消的 TaskCanceledException）、网络、429、5xx、无效响应可回退；各 provider 均带状态码或消息兜底（`ProviderReliability.cs` L121-239、`Providers.cs` 1ec06e2 diff）。**已知限制不重报**：缓存键以主引擎前缀、本机服务无项目 TM、每候选仅 1 次、`/v1/chat/completions` usage 不含失败尝试、剪贴板状态主引擎名为调用前快照、多屏混合 DPI/F8-F9 被占用无提示等。
8. **已排查但未成立**：FindReplace 正则按段超时放大（PoC C 否定）；`GlossaryTranslator` 重复入账（AppSettings 推荐重载自建 ctx，caller 不再 Accumulate；legacy 重载需调用方避免同时 billing + 手动 Accumulate，仓库当前无此调用，属 API 约定）；`ProviderHealthChecker` 超预算继续探测（每个探针入口均预检，未成立）。

## 4. 残余未覆盖 / 建议后续

- **真实 UI 线程实测未做**：F-03/F-04/F-09/F-10/F-20/F-21/F-23 为静态路径证实（未做真实点击/关窗/并发按键的 UI 自动化）；建议后续子智能体在隔离 `GTBOX_DATA_DIR` + echo/慢速桩下验证：① F9 在途关闭浮窗；② F9 在途按 F8 与反向；③ F8 取消后原浮窗可见性；④ OCR 失败后点重新翻译；⑤ 队列回写阶段点暂停；⑥ 只读/占用 `glossary.json` 时 GUI 导入资产包的提示与回滚。
- **F-01/F-02 修复后**：需主代理提交并跑既有 `asset-pack-test` / `local-fallback-test` / selftest，并新增 harness：TM 独占锁+新实例、glossary 只读/目录占位/命名锁超时下的资产包导入严格失败回滚。
- **性能实测未做**：F-05 大项目补丁导入、F-19 估算 getter 卡顿、F-32 大项目 FindReplace 同步预览，建议用 5 万/20 万段合成项目在隔离环境测量 UI 线程阻塞时间。
- **F-13/F-22** 为代码推演，未做 WinRT OCR/真实 WPF UI 验证。

## 5. 附：本次写入的审查产物

- `tools/quality-review-20261220/QualityReviewPoC/Program.cs`、`QualityReviewPoC.csproj`、`QualityReviewPoC.Head.csproj`
- `tools/quality-review-20261220/results-head-c04141c.txt`（HEAD 基线 PoC 输出）
- `tools/quality-review-20261220/results-worktree-concurrent-fix.txt`（工作树并行修复后重跑输出；F-01/F-02 已验证修复方向）
- `tools/quality-review-20261220/head-src/`（`git archive HEAD src/GTBox.Core` 只读快照，供复现基线）
- 备注：审查开始时代码工作树干净（`c04141c`）；审查中后段主代理并行修改了 `src/GTBox.Core/Assets/AssetPack.cs`、`TranslationMemoryStore.cs`、`TranslationService.cs` 及新增 H2/XUnity 相关未跟踪文件，**均非本子智能体改动**；本报告 F-01/F-02 为 HEAD 基线缺陷并已标注“主代理修复中”。
