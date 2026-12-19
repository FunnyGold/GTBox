# P0 H2 后端落地报告（/h2/translate 默认关闭 + F-24 HttpClient 复用）

- 日期：2026-12-20；基线：`main` HEAD `568b9fb`（1.87.5，工作副本 `E:\Downloads\DeepSeek\GTBox`）。
- 任务：task-45；只做 Core 后端与隔离测试，宿主注入/设置 UI 由主代理下一轮接。
- 结论：**新增 H2 实时补译后端（默认关闭、仅回环监听、回环 Origin 校验、每会话随机 token 常量时间比较、结构化 429/脱敏错误、缓存命中不计费）+ F-24 单条翻译不再每次 `new HttpClient`。隔离 harness `81/81 PASS`，既有 `local-fallback-test` 回归 `43/43 PASS`。**
- 未改版本号、Shell/XAML、其它并行 agent 文件；未 commit/push/Release/签名；未访问外网、未读真实 GTBox 数据、未用真实 Key。

## 1. 改动范围

| 文件 | 改动 |
| --- | --- |
| `src/GTBox.Core/Server/H2RealtimeTranslationService.cs`（新增） | `H2RealtimeOptions`、`H2HttpRequest/H2HttpResponse`、`H2RealtimeTranslationService`：Origin/token/内容校验、滑动窗口与并发限流、结构化响应、预算 429 映射、H2 计数。 |
| `src/GTBox.Core/Server/LocalTranslationServer.cs` | 最小 hook：激活时在入口路由 `/h2/translate`（未激活一律 404，不经过旧逻辑/不计请求）；`HandleH2TranslateAsync` + 断开监听；F-24 静态共享 `SocketsHttpHandler/HttpClient` + 每次引擎尝试独立 linked CTS；`BudgetStopped` 可选 init 属性；响应写出支持额外头/204/新状态码。既有 `/health`、`/v1/models`、`/v1/chat/completions`、`/translate` 路径未改语义。 |
| `tools/quality-fixes-test/h2-backend/`（新增） | `H2BackendTest.csproj`、`Program.cs`、`results.txt`（最终 `81/81`）、`local-fallback-regression.txt`（既有测试 `43/43`）。 |
| 本报告 | 设计、契约、证据与未做项。 |

未发现 `LocalHttpServer.cs`（该文件不存在）；HTTP 监听就是 `LocalTranslationServer` 自带 `TcpListener(IPAddress.Loopback, Port)`。

## 2. 宿主接入 API（下一轮）

```csharp
// LocalTranslationServer 构造后即存在默认关闭的配置对象
var token = server.H2Options.RotateToken(); // 16 字节 CSPRNG → 32 位小写 hex，仅内存；也可 H2RealtimeOptions.GenerateToken()
server.H2Options.Enabled = true;           // 显式开启；默认 Enabled=false、Token=""
// 注入页面：Endpoint=http://127.0.0.1:<server.Port>/h2/translate，Token=token
// 关闭/导航/停止：server.H2Options.Enabled = false; 并重新 RotateToken()（旧 token 立即失效）
```

- 双门控：`H2RealtimeOptions.IsActive => Enabled && IsUsableToken(Token)`；token 需 ≥16 个可见 ASCII（0x21–0x7E，不含空白/控制字符），推荐生成值 32 位 hex。`Enabled=true` 但 token 空/弱时仍按未启用处理（404）。
- 默认限额：`MaxRequestChars=4000`（与 PoC 客户端 `maxSourceChars` 上限一致）、`MaxRequestsPerWindow=80`、`MaxCharsPerWindow=16000`、`WindowSeconds=60`、`MaxConcurrent=2`、`MaxBodyBytes=64KiB`。窗口默认为 PoC 客户端默认每会话 40 条/8000 字符的 2 倍余量。均可在 `server.H2Options` 调整。
- 设置未写入 `AppSettings`/XAML（不在 task-45 文件写作用域，避免与并行改动冲突）；配置对象挂在服务器实例上，宿主负责随游戏会话开启并把 token 注入脚本。无默认 token、不落盘。
- 只读计数：`server.H2Service` 提供 `AcceptedRequests/CacheHitRequests/BudgetRejectedRequests/OriginRejected/UnauthorizedRequests/RateLimitedRequests/BusyRequests/UpstreamFailedRequests/CancelledRequests`，不含原文/token，可供后续状态 UI 使用。

## 3. HTTP 契约与行为

### 3.1 路由/校验顺序
| 情形 | 结果 |
| --- | --- |
| 未激活（默认或 token 不达标），任意方法/Origin | `404`，不路由、不翻译、不调 Provider；不返回 CORS 头。 |
| `OPTIONS /h2/translate`，Origin 为合法回环 Origin | `204`、空正文；`Access-Control-Allow-Origin: <原样回显>`、`Vary: Origin`、`Access-Control-Allow-Methods: POST, OPTIONS`、`Access-Control-Allow-Headers: Content-Type, X-GTBox-H2-Token`、`Access-Control-Max-Age: 600`、`Cache-Control: no-store`；不需要 token、不计限流、不执行翻译。 |
| Origin 缺失/为空/`null`/非回环/带路径/尾斜杠/userinfo/控制字符 | `403 {"ok":false,"error":"forbidden_origin"}`，**不**回显 ACAO。 |
| 非 OPTIONS/POST（Origin 合法） | `405 {"ok":false,"error":"method_not_allowed"}` + `Allow: POST, OPTIONS` + CORS 回显。 |
| POST 缺/错 token（含仅大小写不同） | `401 {"ok":false,"error":"unauthorized"}` + CORS 回显；不调 Provider、不计费、不回显 token。 |
| Content-Type 非 `application/json`（允许参数如 charset） | `415 unsupported_media_type`。 |
| 请求体 > `MaxBodyBytes` | `413 payload_too_large`。 |
| 非法 JSON / 非对象 / `v` 出现且 ≠1 / `text` 缺失或空白 / `maxChars` 非正整数 | `400 invalid_json` / `invalid_request` / `unsupported_version` / `invalid_text` / `invalid_request`（`v` 缺省按 1 兼容）。 |
| `text.Length` 超过 `min(MaxRequestChars, 请求 maxChars)` | `413 text_too_long`。 |
| 滑动窗口请求数或字符数超限 | `429 {"ok":false,"error":"rate_limited"}` + `Retry-After`；不调 Provider。 |
| 并发超过 `MaxConcurrent` | `503 {"ok":false,"error":"busy"}` + `Retry-After: 1`；不排队。 |
| 正常请求，首次/新文 | `200 {"ok":true,"text":"...","cached":false,"usage":{"prompt_tokens":P,"completion_tokens":C,"total_tokens":T}}`。 |
| 服务端 `TranslationCache` 命中 | `200 {"ok":true,"text":"...","cached":true,"usage":{"prompt_tokens":0,"completion_tokens":0,"total_tokens":0}}`；**预算已满时缓存命中仍 200**；不调 Provider、不入账、不触发 usage 回调。 |
| token 预算达上限（入口拦截或回退前预算熔断） | `429 {"ok":false,"error":"budget_exhausted","used":<累计>,"budget":<上限>}` + CORS 回显；不调 Provider、不计费。 |
| Provider 失败（主/备均失败、非预算） | `502 {"ok":false,"error":"translation_failed"}`；不回传上游正文、异常消息、原文或 Key。 |
| 服务内部异常 | `500 {"ok":false,"error":"internal_error"}`；日志只记异常类型。 |
| 客户端中途断开 | 服务端 `Poll` 检测 FIN/RST 后取消 linked CTS，取消在途 Provider 等待；本地不入账、不写缓存；响应写回失败只记异常类型，不泄露请求内容。 |

### 3.2 Origin / token / CORS
- `TryValidateOrigin` 只接受裸回环 origin：`http://` 或 `https://` + `127.0.0.1` / `localhost`（大小写不敏感）/ `[::1]`，可带任意合法端口（含显式默认端口）；拒绝 `127.0.0.2`、`127.0.0.1.evil.example`、`http://127.0.0.1:8080.evil`、尾随 `/`、路径、query/fragment、userinfo、`file:`/`chrome-extension:`、`null`、首尾空白/控制字符；校验失败绝不回显。
- Origin 校验先于 token 校验；Origin 失败不返回 ACAO。CORS 回显原 Origin（绝不 `*`），只对已校验回环 Origin 下发。
- `IsAuthorized`：期望值与收到值（缺失按空串）都做 SHA-256，再用 `CryptographicOperations.FixedTimeEquals` 比较定长摘要，不泄露长度/前缀进度。
- token 只从 `X-GTBox-H2-Token` 头读取，不进 URL、响应、日志、计数或缓存 key。

### 3.3 复用核心翻译链
- H2 调用 `LocalTranslationServer.TranslateOneWithUsageAsync(text, settings.SourceLang, settings.TargetLang, linkedToken)`，完全沿用术语表刷新/保护/恢复/强制覆盖、`ProtectControlCodes`、`TranslationCache`（key 含 ProviderId/from/to/variant/text）、`UsageLedger.IsBudgetReached` 与入账、`ProviderFallback.BuildPlan` 备用链及 `FallbackUsed` 语义。
- `cached` 判定：核心缓存命中返回 `Attempts=0`（未进入任何 Provider 尝试）；空文本/入口预算失败均非 `Ok`，而 H2 已先拒绝空白输入，因此 `Ok && Attempts==0` 精确对应服务端缓存命中。
- H2 响应的 `usage` 取 `BilledPromptTokens/BilledCompletionTokens/BilledTotalTokens`（本次请求所有实际入账尝试合计；单次成功时与旧 `PromptTokens/...` 相同）；核心 `BudgetStopped` 为新增 init 可选属性（默认 false），仅用于 H2 可靠区分预算 429 与上游失败，旧 6 参构造与既有调用/测试不受影响。
- 限流只统计通过鉴权与校验、实际进入翻译的 POST（含缓存命中），按 UTF-16 字符数计。

## 4. F-24：HttpClient 复用与超时语义
- 旧实现：每次 `TranslateOneWithUsageAsync` 都 `new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, TimeoutSeconds)) }`，每条翻译新建 handler/连接池，且 `using` 每次释放。
- 新实现：进程级静态 `SocketsHttpHandler`（`PooledConnectionLifetime=2min`、`PooledConnectionIdleTimeout=1min`）+ 静态 `HttpClient(handler, disposeHandler:false) { Timeout = Timeout.InfiniteTimeSpan }`；传给所有 Provider 的 `ctx.Http` 为同一实例。
- 每次**引擎尝试**独立创建 `CancellationTokenSource.CreateLinkedTokenSource(ct)` 并 `CancelAfter(TimeSpan.FromSeconds(Math.Max(10, settings.TimeoutSeconds)))`，把该尝试 token 传给 `candProvider.TranslateBatchAsync`。因此 `TimeoutSeconds` 与旧实现一样：HTTP 超时下限 10 秒、配置更大时按配置秒数；同一次调用内多个 Provider 尝试各自获得独立超时，不会互相污染或影响其它并发/后续请求。
- 外层用户/断开/停服取消优先：`ct.IsCancellationRequested` 时不改写异常、不回退、继续按原逻辑返回取消失败且不入账。仅当尝试超时 CTS 已触发而外层 `ct` 未取消时，把 `OperationCanceledException` 归一化为 `TranslationException("接口请求超时（N 秒内未返回）。", "timeout", inner: ex)`，保持 `ProviderFallback.Classify` 的 Timeout 分类、错误摘要含“超时”、允许回退到备用引擎。
- `internal static SharedHttpClient` 与 `ProviderAttemptTimeout(settings)` 仅用于测试/校验；生产不替换、不释放共享实例。Provider 内部对 `ctx.Http` 的使用（OpenAI/MyMemory/DeepL/Libre/Google）未改。

## 5. 隔离测试与证据
环境：Windows，.NET 10，所有服务/假 Provider 只监听 `127.0.0.1` 临时端口；`AppPaths.Initialize` 到随机临时目录并在结束清理；假 Key `sk-h2backend-harness-not-a-real-key`；未访问外网/真实 Key/真实 GTBox 数据。

命令（仓库根）：
```powershell
dotnet run --project tools\quality-fixes-test\h2-backend\H2BackendTest.csproj -nologo -v:q
dotnet run --project tools\local-fallback-test\LocalFallbackTest.csproj -nologo -v:q
```
结果文件：`tools/quality-fixes-test/h2-backend/results.txt`（**81/81 PASS，exit 0**）、`tools/quality-fixes-test/h2-backend/local-fallback-regression.txt`（**43/43 PASS，exit 0**）；`dotnet build src\GTBox.Core\GTBox.Core.csproj` 成功（0 错误；21 条警告均为仓库既有文件，新增/修改的 Server 文件无警告）。

| 类别 | 覆盖断言（均实际通过） |
| --- | --- |
| 选项/Origin 纯函数 | 默认关闭；GenerateToken 32 位小写 hex 且两次不同；16 字符激活、含空格/换行/短 token 不激活；RotateToken 写回；6 个允许 Origin（含 `http://127.0.0.1:8080`、`http://localhost:3000`、`https://localhost:443`、`http://[::1]:5173`）；16 个恶意/畸形/缺失 Origin 拒绝；超时公式 1→10s/10→10s/25→25s。 |
| 默认关闭 404 | POST/OPTIONS/GET 均 404、无 ACAO、0 Provider、0 计费；`/health` 仍 200；Enabled=true 但 token 空或 `too-short` 仍 404。 |
| OPTIONS/安全 | 回环预检 204 空正文且 ACAO=原 Origin、ACAO≠`*`、Vary/Allow-Methods/Allow-Headers 正确、0 Provider/0 计费/不占限流；恶意/缺失 Origin 预检 403；POST 缺/恶 Origin 即使 token 对也 403；错 Origin+错 token 仍 403；缺/错/仅大小写不同 token 401 + CORS 回显 + 不泄露 token；GET 405。 |
| 参数/体积/脱敏 | text/plain 415；坏 JSON 400 invalid_json；空白/缺 text 400 invalid_text；v=2 400 unsupported_version；maxChars 非数字 400 invalid_request；超过请求 maxChars 或服务端 4000 硬上限 413 text_too_long；>64KiB 413 payload_too_large；全部 0 Provider/0 计费。 |
| 既有端到端兼容 | H2 激活时 `/health` 200；`/v1/chat/completions` 200 且 choices/usage 正确且入账；`/translate` GET 纯文本 200 返回译文。 |
| 首次计费/缓存/预算 | 首次 200 `cached:false` 译文正确 usage 11/7/18；Provider 仅 1 次、账本 11/7/1 累计 18、usage 回调 1 次；二次同文 200 `cached:true` usage 全 0、Provider 仍 1 次、账本/回调不增、H2 CacheHit=1；不同原文再调 1 次累计 22/14/2=36；预算=36 时缓存命中仍 200 cached/usage0 不调 Provider，新文 429 `{"ok":false,"error":"budget_exhausted","used":36,"budget":36}` + CORS、不调 Provider、不泄露原文/token、账本/回调不增。 |
| 回退/错误脱敏 | 主 500 → Echo 成功 200 `text=【译】Fallback line`、cached:false、usage 0、不回传上游正文；主 500 无备用 → 502 `{"ok":false,"error":"translation_failed"}`，不含上游 secret marker/DummyKey/原文。 |
| F-24 复用 | 共享实例引用相同且 `Timeout=Infinite`；连续 5 次真实 OpenAI Provider 请求全部成功，假 Provider 仅新增 **1 条** keep-alive TCP 连接（`newConnections=1, fake=5, completed=5`，约 8ms），账本 25；H2 路径走同一客户端再 200/usage+5，仍仅 1 条连接、累计 30。 |
| 取消 | 进入时已取消：0 HTTP、失败、不回退、0 计费；在途 `ct.Cancel`：约 6–7ms 返回失败、Attempts=1/无回退、Provider 仅 1 次请求、0 入账；H2 原始 TCP 发送后客户端关闭：服务端 `CancelledRequests=1`、假 Provider 响应写回失败、等待超过其 800ms 延迟后账本仍 0（迟到响应未入账）。 |
| 超时/回退/恢复 | H2 请求 `TimeoutSeconds=1`、主延迟 12s：约 **10055ms** 超时 → Echo 回退成功 200、主仅 1 次请求；共享客户端上慢请求等待期间另一请求 25ms 快成功且 Attempts=1（独立 CTS 隔离）；慢请求按 10s 超时回退成功、错误摘要含“超时”、主/备无 usage 零入账；随后快速主引擎请求仍成功并只计 4 tokens（两次快速主请求共 8）。 |
| 内部可见性/清理 | harness 校验 `AppPaths.DataDir` 是自身随机临时目录，否则 exit 2；结束清理临时目录。 |

## 6. 未做 / 未验证 / 后续
- **未做宿主侧**：WebView2 注入 `H2RealtimeBridge.BuildScript`、`RealtimeFallbackEnabled` 设置项/首次隐私提示 UI、真实游戏流程、RuntimeHostWindow/View/XAML/版本号改动；按要求留给主代理下一轮。
- **未在真实 GTBox 宿主/真实 WebView2/真实游戏/真实 Provider 上运行**；所有翻译来自回环假 OpenAI Provider、Echo 或 `local-fallback-test` 的假 Libre/Google 等。真实 Provider 计费与网络行为未测。
- **限流/并发代码**（`rate_limited` 429、`busy` 503）已实现并编译通过，但本 harness 未对这两条分支写直接断言；`MaxConcurrent` 排队/窗口恢复留待补充或宿主验收。`MaxBodyBytes` 小上限可配置，但 `ReadRequestAsync` 全局 8MiB 硬上限以内才会到 H2 的 413；超过 8MiB 仍是既有静默断开行为。
- 取消只保证本机停止等待和不入账本地账本；真实第三方 Provider 是否已扣费不由本机控制。客户端 abort 后若 Provider 已返回 usage 且在取消到达前完成，仍按既有核心逻辑入账。
- 并发同文首次请求未做 single-flight 合并去重（可能都未命中缓存各调一次 Provider）；客户端默认每页 `maxInFlight=1` 且 H2 `MaxConcurrent=2`，未在本轮扩大范围。
- 未跑全量 selftest、UI 生命周期或其它并行任务测试；既有 `local-fallback-test` 43/43 与 Core 编译通过作为本次回归证据。
- 未 commit/push/Release/签名，未改版本号。
