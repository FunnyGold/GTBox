# H1-M1 剪贴板取词翻译后端（MainViewModel.Clipboard）证据与接线报告

> 日期：2026-12-19　基线：GTBox 1.85.45 HEAD `2ce3e6d`（未改版本号、未 commit/push/Release/签名）。
> 性质：只新增 `src/GTBox.App/MainViewModel.Clipboard.cs` + 独立 harness `tools/clipboard-translate-test/`；**未改** `MainViewModel.cs`/`TranslationService.cs`/Server/`LocalTranslationServer.cs`/XAML/`SelfTest.cs`。所有测试译文来自规则 Mock，不是真实翻译质量证据；未访问外网、真实 Key 或真实数据。

## 1. 公开 API（`namespace GTBox.App`）

```csharp
public sealed class ClipboardTranslateResult
{
    public bool Ok { get; init; }
    public string Text { get; init; }            // 成功译文；未成功时 ""
    public string Error { get; init; }           // 中文错误详情（不带“翻译失败：”标题，由 UI 加）；成功时 ""
    public string SourceText { get; init; }      // Trim 后的原文；空输入时 ""
    public bool CacheHit { get; init; }          // 命中共享缓存：0 请求、0 token
    public bool IsCanceled { get; init; }        // 传入 CancellationToken 已取消/在途取消
    public bool IsBudgetBlocked { get; init; }   // 累计 token 已达预算上限被拒（未发请求）
    public long PromptTokens / CompletionTokens / TotalTokens { get; init; } // 本次真实 usage；缓存命中/空/拒绝为 0
    public long ElapsedMs { get; init; }
    public string ProviderName { get; init; }    // 调用开始时快照的服务商显示名
}

// MainViewModel partial 新增：
public const int ClipboardTranslateMaxChars = 100_000;
public Task<ClipboardTranslateResult> TranslateClipboardTextAsync(string? text, CancellationToken ct = default);
```

约定：
- 入参纯文本；方法内部 `Trim()`，空/纯空白/null → `Ok=true`、`Text=""`、`SourceText=""`、0 请求、0 usage。
- 超过 100,000 字符（Trim 后）→ `Ok=false`、中文「文本过长…上限…」、0 请求、0 usage。
- 取消（预检或等待闸门/在途）→ `Ok=false`、`IsCanceled=true`、`Error="已取消翻译。"`，**不抛异常**。
- 预算已达 → `Ok=false`、`IsBudgetBlocked=true`、保留 server 原始中文提示「累计 token 已达到预算上限…已阻止本机翻译服务继续请求…」，0 新请求、不增 usage。
- provider 失败/缺 Key/异常 → `Ok=false`、`Error` 为中文（`翻译服务返回错误：…` 或 `内部错误：…`），不抛异常。
- 仅当 `Ok && !string.IsNullOrWhiteSpace(Text)` 时展示译文。

## 2. 实现依赖与复用（不绕过预算/不重复入账）

- 每次调用 `new LocalTranslationServer(0, Settings, Glossary, Cache, OnClipboardUsageChanged) { GameId = gameId }`，只调用 `TranslateOneWithUsageAsync(sourceText, from, to, ct)`；**从不调用 `Start()`**，因此不监听 `LocalServerPort`、不依赖本机服务开关。harness 用 fixture 预先占住 `LocalServerPort` 仍全部通过。
- 完全沿用该管线：`ControlCodeGuard.Protect/Restore` → `GlossaryStore.Protect/Restore/Enforce` → `TranslationCache.TryGet` → `UsageLedger.IsBudgetReached` → `TranslationProviders.Create(...).TranslateBatchAsync` → `finally` 中 `RecordServerUsage`（`UsageLedger.Accumulate` 一次）→ 缓存保存。
- **不调用** `RecordTranslationUsage`/`UsageLedger.Accumulate`：前者按 `TranslationService.Run*` 字段记账，与 server 直接写 `AppSettings` 总账的口径不兼容，调用会重复入账；server 已按 `ProviderContext.Accumulated*` 在成功/失败/取消的 `finally` 中各记一次（仅当有 token）。
- `CacheHit = r.Ok && server.CacheHits > 0`（每次新建 server，计数器从 0 起）；命中时 server 在预算检查前直接返回，tokens 全 0，不再累加 usage。

## 3. 线程模型与快照

- `TranslateClipboardTextAsync` 在**调用线程**（通常 UI 线程）先快照：`ProviderName`（`TranslationProviders.NameOf(Settings.ProviderId)`）、`SelectedGame?.Id`、`Settings.SourceLang`、`Settings.TargetLang`；后台线程不再读 `SelectedGame` 等 UI 属性。
- 快照后整段翻译 `Task.Run` 到后台线程执行；`ConfigureAwait(false)` 不在后台续体碰 WPF 对象。
- 共享对象线程安全核查：
  - `GlossaryStore`：`Load/Save/RefreshIfChanged` 走私有 `_gate`；`Protect/Restore/Enforce/Hint` 读 `SnapshotEntries()` 快照；与界面编辑/本机服务并发是既有设计（命中计数用 `Interlocked`）。
  - `TranslationCache`：`TryGet/Set/Save/Load` 均有 `_gate` 锁 + 文件锁/代次旁路，与服务端并发安全。
  - `Settings`：**与界面共享同一实例**（与 `MainViewModel.StartServer`/`OnServerUsageChanged` 一致），这样预算判断和 usage 累加读写同一组字段；provider 配置在请求开始时读取，若用户恰在请求中修改配置，行为与既有两个翻译入口一致（非新增风险）。
- 私有 `SemaphoreSlim _clipboardTranslateGate(1,1)` 串行化剪贴板翻译：保证每次预算检查能看到前一次已入账 usage；相同文本并发时后一次直接命中缓存（harness 验证：并发两次 → provider +1、缓存命中 1、usage 只 +42）。取消会释放闸门（`finally`），已取消的等待通过 `WaitAsync(ct)` 返回取消结果。

## 4. usage 回调与持久化语义

- `OnClipboardUsageChanged(AppSettings)` 由 server 在**后台线程**调用；此时 `UsageLedger.Accumulate` 已完成，回调**只**做落盘与统计刷新，绝不再次累加。
- 有存活的 WPF `Application.Current.Dispatcher`：`BeginInvoke` 到 UI 线程执行 `TrySaveSettings("保存剪贴板翻译 usage", showDialog:false)`（立即保存，不走 450ms 去抖，避免刚翻完即退出丢账）+ `RefreshStats()`；失败只记日志。
- 无 WPF Application（本 harness/命令上下文）或 Dispatcher 已关闭：直接 `UsageLedger.TryPersist(settings, ...)` → `SettingsStore.Save`（静态 `Gate` 锁 + 跨进程文件锁 + 基线三方合并；异常只记日志）；不直接碰 UI 集合/属性。
- 缓存落盘由 server 在 `_cache._gate` 内 `Set + Save` 完成（既有逻辑）。

## 5. 测试证据（独立隔离 harness）

- 位置：`tools/clipboard-translate-test/`（`ClipboardTranslateHarness.csproj` + `Program.cs` + `.gitignore` + 原始 `results.txt`）。
- 构成：真实 `GTBox.App.MainViewModel`（Debug 构建的 `GTBox.dll` + `GTBox.Core.dll`，STA + Dispatcher） + 真实 `LocalTranslationServer/GlossaryStore/TranslationCache/UsageLedger` + 仅绑定 `127.0.0.1:0` 的假 OpenAI 兼容 HTTP 服务（固定 usage 30/12/42，规则 Mock 原样保留 `⟦…⟧/〖…〗` 占位符） + `GTBOX_DATA_DIR` 指向 harness 自己的 `work/data` 临时目录；项目 fixture 由真实 `ProjectStore.Save` 写入隔离 `data/projects`。
- 运行命令（已实际执行，退出码 0）：

```powershell
dotnet build src\GTBox.App\GTBox.App.csproj -c Debug
dotnet build tools\clipboard-translate-test\ClipboardTranslateHarness.csproj -c Debug
tools\clipboard-translate-test\bin\Debug\net10.0-windows10.0.19041.0\ClipboardTranslateHarness.exe
```

- 结果：**58 / 58 断言通过，0 失败**，原始输出见 [`results.txt`](../../tools/clipboard-translate-test/results.txt)。覆盖点（每项均有独立 PASS 行与数值证据）：

| 场景 | 关键实测 |
|---|---|
| 正常翻译 + 术语/控制码 | `勇者よ、\N[1]薬草を三つ持っている。` → provider 收到 `〖1〗よ、⟦G1⟧〖2〗を三つ持っている。`（无原始术语/控制码）；最终 `【模拟】勇士，\N[1]药草拿着三个。`；tokens 30/12/42；`CacheHit=false`；`SourceText` 已 Trim |
| usage 入账 + 落盘 | 一次成功请求后内存与隔离 `settings.json` 均为 prompt=30/completion=12/requests=1；同步写入 1 条缓存 |
| 缓存命中 | 相同文本（含首尾空白）再次调用：`CacheHit=true`、译文一致、provider 请求数 1→1、usage 不变、tokens 0/0/0、磁盘总账不变 |
| 预算熔断 | 预算 42/42 时新文本 `Ok=false IsBudgetBlocked=true`、provider 0 新请求、usage 不变；已缓存文本仍可命中；提高预算后原被拒文本恢复成功并仅入账一次（累计 84/requests 2） |
| provider 失败 | HTTP 500 → `Ok=false`，中文 Error 含「翻译服务返回错误/接口请求失败（HTTP 500）/翻译服务暂时出错」；发出 1 次尝试请求；无 usage 时总账/磁盘不增 |
| 取消 | 在途取消（Mock 延迟 5000ms）：`IsCanceled=true`、Error「已取消翻译。」、取消后 3ms 返回（总 14ms）、usage 不增；随后下一次翻译成功（闸门释放）；预取消令牌 0 请求 |
| 空/空白/null | 三类均 `Ok=true Text="" Error=""`、0 请求、0 usage |
| 超长 | 100,001 字符 → `Ok=false` 中文「文本过长（共 100,001 字符，超过上限 100,000 字符）…」、0 请求、usage 不变 |
| 术语作用域 | 本游戏 `勇者→勇士` + 全局 `薬草→药草` 均被占位并还原；其它游戏的 `村人` 未生效（原文直接送 provider，无「村民」） |
| 并发相同新文本 | 两次并发：恰好 1 次 provider 请求 + 1 次缓存命中、两次均成功、usage 只 +42（+1 次请求） |
| 缺 API Key | 中文 Error「翻译服务返回错误：未填写 API Key…」、0 新请求、不增 usage |
| 文件隔离 | 游戏目录 4 个文件 SHA-256 全不变；隔离项目目录 1 个真实项目文件不变；`glossary.json`/`library.json` 哈希不变；`LocalServerRunning` 始终 false |
| 最终对账 | 内存总账 = 磁盘总账 = prompt 150 / completion 60 / requests 5 / cumulative 210；Mock 总请求 7（5 成功计费 + 1 失败 + 1 在途取消） |

首轮运行 55/58，3 处失败均为 harness 断言写死（占位符编号顺序、无控制码时术语括号类型、汇总漏计 1 次取消尝试），修正断言后 58/58；产品代码无需为此变更。

## 6. 已知限制

- 测试为本地规则 Mock，不证明真实模型翻译质量/延迟；未访问真实 provider。
- WPF `Application.Current.Dispatcher` 的 `BeginInvoke` 保存分支未在 harness 中实例化 WPF Application 覆盖（harness 走 `UsageLedger.TryPersist` 分支）；两分支都只调用既有线程安全保存入口，`TrySaveSettings`/`RefreshStats` 是现有 `OnServerUsageChanged` 同款 UI 线程用法。
- 预算检查与请求发出不是全局原子操作：与现有本机 HTTP 服务/主翻译并发时仍继承 `LocalTranslationServer` 既有语义（可能最多超出一笔在途请求）；剪贴板入口自身已串行化，不与自身竞争。
- 客户端取消只能尽快中止等待/HTTP 请求；若上游已受理并计费但未返回 usage，总账无法得知该部分（既有 provider 语义）。
- 100,000 字符仅是剪贴板入口保护上限，不保证小于具体模型的上下文窗口；超长文本仍可能得到 provider 返回的中文错误。
- 剪贴板读取（WPF 需 STA）、全局热键、悬浮卡展示/关闭取消由 UI 层负责；后端只接收文本。

## 7. 主代理 UI 接线建议（与现有 `ClipboardTranslateWindow`/Shell 对齐）

- 在 UI 线程读取剪贴板为纯文本 → `var r = await _vm.TranslateClipboardTextAsync(text, ct);`（可传窗口关闭时触发的 `CancellationTokenSource.Token`）。
- 分支建议（当前 Shell 已基本如此）：
  - `r.Ok && r.Text.Length == 0`：提示空/无需翻译；
  - `r.Ok`：`ShowResult(r.SourceText, r.Text, …)`，状态栏可拼 `ProviderName`、`CacheHit ? "缓存命中（0 token）" : $"{r.TotalTokens} tokens"`、`ElapsedMs`；
  - `r.IsBudgetBlocked`：走预算提示（`Error` 也含完整中文原因，可直接展示）；
  - `r.IsCanceled`：显示已取消或直接关闭；
  - 其它失败：显示 `"翻译失败：" + r.Error`（`Error` 本身**不再**带“翻译失败：”前缀，故不会出现双前缀；`Error` 恒为中文且非空）。
- 不要在 UI 层再次调用 `SaveSettings`/`Accumulate`/`RecordTranslationUsage`；usage 入账与落盘已由后端完成。热键触发只读剪贴板文本，不写回剪贴板、不修改项目/游戏文件。
