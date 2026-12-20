using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.Server;

/// <summary>
/// 本机翻译 HTTP 服务（只监听 127.0.0.1）。给 XUnity.AutoTranslator、
/// 浏览器插件、脚本之类的工具当"翻译后端"用。
/// 用 TcpListener 自己解析 HTTP，规避本机 HttpListener 报「句柄无效」的问题。
/// </summary>
public sealed class LocalTranslationServer : IDisposable
{
    private readonly AppSettings _settings;
    private readonly GlossaryStore _glossary;
    private readonly Action<AppSettings>? _onUsageChanged;
    private readonly H2RealtimeTranslationService _h2;

    /// <summary>本游戏 ID：让「本游戏」术语也生效；null 表示只用全局术语。</summary>
    public string? GameId { get; set; }
    /// <summary>H2 实时补译后端配置（默认关闭）。只有 Enabled=true 且 Token 为 ≥16 个可见 ASCII 字符时才路由 /h2/translate。</summary>
    public H2RealtimeOptions H2Options => _h2.Options;
    /// <summary>H2 薄层只读计数（Accepted/CacheHit/BudgetRejected/...；不含原文/token，供宿主状态与测试查看）。</summary>
    public H2RealtimeTranslationService H2Service => _h2;
    private readonly TranslationCache _cache;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public int Port { get; }
    public bool Running => _listener is not null;
    public long RequestCount => Interlocked.Read(ref _requests);
    public long CacheHits => Interlocked.Read(ref _cacheHits);
    public long Errors => Interlocked.Read(ref _errors);

    private long _requests, _cacheHits, _errors;

    /// <summary>请求体上限：一批翻译文本远小于这个数，超了就是异常客户端。</summary>
    private const int MaxBodyBytes = 8 * 1024 * 1024;

    /// <summary>只认本机来源：从 127.0.0.1 / localhost 打开的页面可以调，外部网站不行。</summary>
    private static bool IsLocalOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("http" or "https")) return false;
        if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip);
    }

    public string Url => $"http://127.0.0.1:{Port}";

    public LocalTranslationServer(int port, AppSettings settings, GlossaryStore glossary, TranslationCache cache,
        Action<AppSettings>? onUsageChanged = null)
    {
        Port = port;
        _settings = settings;
        _glossary = glossary;
        _cache = cache;
        _onUsageChanged = onUsageChanged;
        _h2 = new H2RealtimeTranslationService(
            settings,
            (text, token) => TranslateOneWithUsageAsync(text, settings.SourceLang, settings.TargetLang, token));
    }

    public (bool ok, string message) Start()
    {
        if (Running) return (true, "已在运行");
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, Port);
            _listener.Start();
            _cts = new CancellationTokenSource();
            _acceptLoop = Task.Run(() => AcceptLoop(_listener, _cts.Token));
            Log.Info($"本机翻译服务已启动：{Url}");
            return (true, "已启动：" + Url);
        }
        catch (SocketException ex)
        {
            _listener = null;
            return (false, $"端口 {Port} 无法监听：{ex.Message}（换个端口试试）");
        }
        catch (Exception ex)
        {
            _listener = null;
            return (false, "启动失败：" + ex.Message);
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        Log.Info("本机翻译服务已停止");
    }

    public void Dispose() => Stop();

    private async Task AcceptLoop(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch { break; }
            _ = Task.Run(() => HandleAsync(client, ct), ct);
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 120000;
                client.SendTimeout = 120000;
                await using var stream = client.GetStream();

                var (method, target, headers, body) = await ReadRequestAsync(stream, ct);
                if (method is null) return;

                var path = target.Split('?')[0];
                if (path == H2RealtimeTranslationService.TranslatePath)
                {
                    // H2 专用端点：默认关闭时无论 Origin/方法一律 404，像不存在一样；
                    // 激活后由服务做更严格的回环 Origin（缺失即 403）+ 每会话 token + 结构化错误。
                    if (!_h2.IsActive)
                    {
                        await WriteTextAsync(stream, 404, "未知路径：" + path, "text/plain; charset=utf-8");
                        return;
                    }
                    Interlocked.Increment(ref _requests);
                    await HandleH2TranslateAsync(client, stream, method, headers, body, ct);
                    return;
                }

                // 浏览器发来的跨站请求一律拒绝：服务只给本机工具（XUnity 等）用，
                // 不该让任意网页白嫖翻译额度
                if (headers.TryGetValue("Origin", out var origin) && !IsLocalOrigin(origin))
                {
                    Log.Warn("翻译服务拒绝跨站请求：" + origin);
                    await WriteTextAsync(stream, 403, "拒绝跨站请求", "text/plain; charset=utf-8");
                    return;
                }

                Interlocked.Increment(ref _requests);
                var query = ParseQuery(target);

                switch (path)
                {
                    case "/health":
                        await WriteJsonAsync(stream, 200, HealthJson());
                        break;

                    case "/v1/models":
                        await WriteJsonAsync(stream, 200, ModelsJson());
                        break;

                    case "/v1/chat/completions":
                        await HandleChatAsync(stream, body, ct);
                        break;

                    case "/translate":
                    {
                        var text = query.GetValueOrDefault("text");
                        var from = query.GetValueOrDefault("from") ?? _settings.SourceLang;
                        var to = query.GetValueOrDefault("to") ?? _settings.TargetLang;
                        if (string.IsNullOrEmpty(text) && method == "POST")
                        {
                            var json = TryParseJson(body);
                            text = json?["text"]?.GetValue<string>() ?? body;
                        }
                        if (string.IsNullOrEmpty(text))
                        {
                            await WriteTextAsync(stream, 400, "缺少 text 参数", "text/plain; charset=utf-8");
                            break;
                        }
                        var (ok, translated, error) = await TranslateOneAsync(text, from, to, ct);
                        if (!ok) await WriteTextAsync(stream, 502, error, "text/plain; charset=utf-8");
                        else await WriteTextAsync(stream, 200, translated, "text/plain; charset=utf-8");
                        break;
                    }

                    default:
                        await WriteTextAsync(stream, 404, "未知路径：" + path, "text/plain; charset=utf-8");
                        break;
                }
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _errors);
                Log.Warn("翻译服务请求失败：" + ProviderFallback.ScrubAllSecrets(_settings, ex.Message));
            }
        }
    }

    /// <summary>H2 端点：把已解析的请求交给 H2RealtimeTranslationService，并监听客户端断开以传播取消。</summary>
    private async Task HandleH2TranslateAsync(TcpClient client, NetworkStream stream, string method,
        Dictionary<string, string> headers, string body, CancellationToken serverCt)
    {
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(serverCt);
            var watcher = WatchDisconnectAsync(client, linked);
            H2HttpResponse response;
            try
            {
                response = await _h2.HandleAsync(new H2HttpRequest(
                    method,
                    headers.GetValueOrDefault("Origin"),
                    headers.GetValueOrDefault(H2RealtimeTranslationService.TokenHeader),
                    headers.GetValueOrDefault("Content-Type"),
                    body), linked.Token);
            }
            finally
            {
                // 翻译已结束（或客户端已断开）：停掉监听，别让 watcher 留到连接释放之后。
                try { linked.Cancel(); } catch { }
                try { await watcher; } catch { }
            }
            await WriteTextAsync(stream, response.Status, response.Body, response.ContentType, response.Headers);
        }
        catch (Exception ex)
        {
            // 客户端提前断开/停服时写回失败属正常路径；只记异常类型，不记请求正文或 token。
            Interlocked.Increment(ref _errors);
            Log.Warn("H2 本机翻译请求失败：" + ex.GetType().Name);
        }
    }

    /// <summary>轮询客户端 TCP 是否已断开（FIN/RST）；断开即取消本次翻译，尽力停止上游等待。</summary>
    private static async Task WatchDisconnectAsync(TcpClient client, CancellationTokenSource linked)
    {
        try
        {
            var socket = client.Client;
            while (!linked.IsCancellationRequested)
            {
                if (socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0)
                {
                    try { linked.Cancel(); } catch { }
                    return;
                }
                await Task.Delay(40, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (SocketException) { }
    }

    private async Task HandleChatAsync(NetworkStream stream, string body, CancellationToken ct)
    {
        var json = TryParseJson(body);
        if (json is null)
        {
            await WriteJsonAsync(stream, 400, ErrorJson("请求体不是合法 JSON"));
            return;
        }

        var texts = new List<string>();
        if (json["messages"] is JsonArray messages)
        {
            foreach (var m in messages)
            {
                if (m?["role"]?.GetValue<string>() != "user") continue;
                var content = m["content"];
                if (content is JsonValue v && v.TryGetValue<string>(out var s)) texts.Add(s);
                else if (content is JsonArray parts)
                {
                    foreach (var part in parts)
                    {
                        if (part?["text"] is JsonValue tv && tv.TryGetValue<string>(out var ts)) texts.Add(ts);
                    }
                }
            }
        }
        if (texts.Count == 0)
        {
            await WriteJsonAsync(stream, 400, ErrorJson("messages 里没有 user 内容"));
            return;
        }

        var input = texts[^1];
        var result = await TranslateOneWithUsageAsync(input, _settings.SourceLang, _settings.TargetLang, ct);
        if (!result.Ok)
        {
            await WriteJsonAsync(stream, 502, ErrorJson(result.Error));
            return;
        }

        var payload = new JsonObject
        {
            ["id"] = "gtbox-" + Interlocked.Read(ref _requests),
            ["object"] = "chat.completion",
            ["created"] = DateTimeOffset.Now.ToUnixTimeSeconds(),
            ["model"] = "gtbox-" + _settings.ProviderId,
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["index"] = 0,
                    ["finish_reason"] = "stop",
                    ["message"] = new JsonObject
                    {
                        ["role"] = "assistant",
                        ["content"] = result.Text
                    }
                }
            },
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = result.PromptTokens,
                ["completion_tokens"] = result.CompletionTokens,
                ["total_tokens"] = result.TotalTokens
            }
        };
        await WriteJsonAsync(stream, 200, payload.ToJsonString(JsonOpts));
    }

    /// <summary>单条翻译结果 + 本次真实 usage（供 /v1/chat/completions 回给调用方）。</summary>
    /// <remarks>H4：新增诊断字段均为 init 可选属性，旧 6 参构造与解构保持不变。</remarks>
    public sealed record ServerTranslationResult(
        bool Ok, string Text, string Error,
        long PromptTokens, long CompletionTokens, long TotalTokens)
    {
        /// <summary>H4：实际产出译文（或最后失败）的引擎 Id；缓存命中/预算拦截/空文本时为当前主引擎 Id。</summary>
        public string ProviderId { get; init; } = "";
        /// <summary>H4：实际产出译文（或最后失败）的引擎显示名；剪贴板等调用方可用它展示真实引擎。</summary>
        public string ProviderName { get; init; } = "";
        /// <summary>H4：本次请求真实发给引擎的尝试次数（缓存命中/入口预算拦截/空文本为 0）。</summary>
        public int Attempts { get; init; }
        /// <summary>H4：主引擎失败后实际尝试过的备用引擎次数（成功或失败都计入）。</summary>
        public int FallbackAttempts { get; init; }
        /// <summary>H4：最终是否由备用引擎成功产出译文。</summary>
        public bool FallbackUsed { get; init; }
        /// <summary>H4：链上每次失败尝试的中文摘要（已脱敏、不含请求头）；成功时只含被回退掉的失败。</summary>
        public IReadOnlyList<string> AttemptErrors { get; init; } = Array.Empty<string>();
        /// <summary>F-07：本次请求所有尝试（含失败/取消/被回退的尝试）实际入账到总账的 prompt tokens 合计；旧 PromptTokens 仍只描述最后一次尝试。</summary>
        public long BilledPromptTokens { get; init; }
        /// <summary>F-07：本次请求所有尝试（含失败/取消/被回退的尝试）实际入账到总账的 completion tokens 合计；旧 CompletionTokens 仍只描述最后一次尝试。</summary>
        public long BilledCompletionTokens { get; init; }
        /// <summary>F-07：本次请求所有实际入账尝试的有效 total tokens 合计（total_tokens 缺失/为 0 时按 prompt+completion 兜底，与入账口径一致）；旧 TotalTokens 仍只描述最后一次尝试。</summary>
        public long BilledTotalTokens { get; init; }
        /// <summary>F-07：本次请求实际入账的 usage 响应条数合计（对应总账 UsageRequestsTotal 的本次增量）。</summary>
        public int BilledRequests { get; init; }
        /// <summary>H2：本次失败是否由 token 预算触发（入口预算拦截或回退前预算熔断），供 H2 映射 429 budget_exhausted。</summary>
        public bool BudgetStopped { get; init; }
    }

    /// <summary>单条翻译：先查缓存，再走 provider。</summary>
    public async Task<(bool ok, string text, string error)> TranslateOneAsync(
        string text, string from, string to, CancellationToken ct)
    {
        var r = await TranslateOneWithUsageAsync(text, from, to, ct);
        return (r.Ok, r.Text, r.Error);
    }

    /// <summary>
    /// P1-B：单条翻译完整结果。先按文件时间戳刷新术语表/查缓存，再走 provider；
    /// 真实 usage 统一记入共享 AppSettings 总账并受预算约束（缓存命中不计费）。
    /// H4：配置了可用备用链时，主引擎失败按 ProviderFallback.BuildPlan 顺序切换备用（错误分类与主翻译一致）；
    /// 空链/全被跳过时与旧版完全一致，只尝试主引擎一次。
    /// </summary>
    public async Task<ServerTranslationResult> TranslateOneWithUsageAsync(
        string text, string from, string to, CancellationToken ct)
    {
        var currentName = TranslationProviders.NameOf(_settings.ProviderId);
        if (string.IsNullOrWhiteSpace(text))
            return new ServerTranslationResult(true, text, "", 0, 0, 0)
            {
                ProviderId = _settings.ProviderId, ProviderName = currentName
            };

        // 本机服务启动时加载的术语表只是快照；每次请求前按文件时间戳刷新，用户改完术语无需重启服务。
        if (_settings.UseGlossary) _glossary.RefreshIfChanged();

        // 先保护控制码，再保护术语（两者用不同括号，互不干扰）
        var (step1, codeMap) = _settings.ProtectControlCodes
            ? ControlCodeGuard.Protect(text)
            : (text, new Dictionary<string, string>());
        var (protectedText, map) = _settings.UseGlossary
            ? _glossary.Protect(step1, GameId)
            : (step1, new Dictionary<string, string>());
        var signatureMap = new Dictionary<string, string>(map);
        foreach (var kv in codeMap) signatureMap.TryAdd(kv.Key, kv.Value);
        var variant = _settings.UseGlossary || _settings.ProtectControlCodes
            ? GlossaryStore.Signature(protectedText, signatureMap)
            : "none";
        var key = TranslationCache.Key(_settings.ProviderId, from, to, variant, text);
        if (_settings.CacheEnabled && _cache.TryGet(key, out var hit) && !string.IsNullOrWhiteSpace(hit))
        {
            Interlocked.Increment(ref _cacheHits);
            return new ServerTranslationResult(true, hit, "", 0, 0, 0)
            {
                ProviderId = _settings.ProviderId, ProviderName = currentName
            };
        }

        // 预算检查放在真正发请求前的最后一步（缓存命中不消耗 token，不受限制）。
        if (UsageLedger.IsBudgetReached(_settings))
        {
            var used = UsageLedger.CumulativeTokens(_settings);
            return new ServerTranslationResult(false, "",
                $"累计 token 已达到预算上限（{used:N0} / {_settings.UsageBudgetTokens:N0}），已阻止本机翻译服务继续请求。" +
                "请到「设置」页提高预算上限或清零累计。", 0, 0, 0)
            {
                ProviderId = _settings.ProviderId, ProviderName = currentName, BudgetStopped = true
            };
        }

        // H4：复用主翻译链同一套计划（去重/停用/缺 Key/付费保护均在 BuildPlan 内过滤并给出跳过原因）。
        var plan = ProviderFallback.BuildPlan(_settings);
        var candidates = new List<ProviderSettings>(plan.Fallbacks.Count + 1) { plan.Primary };
        candidates.AddRange(plan.Fallbacks);
        var chainMode = plan.Fallbacks.Count > 0;
        var glossaryHint = _settings.UseGlossary ? _glossary.Hint(GameId) : "";
        long up = 0, uc = 0, ut = 0;
        // F-07：旧 up/uc/ut 仍表示“最后一次尝试”的 usage（保持旧字段/旧测试语义）；
        // billed* 汇总本次请求每一个实际入账到总账的尝试（含失败/取消的回退尝试），供 UI 展示真实消耗。
        long billedPrompt = 0, billedCompletion = 0, billedTotal = 0;
        var billedRequests = 0;
        var failures = new List<string>();
        Exception? lastError = null;
        var attempts = 0;
        var lastProviderId = plan.Primary.Id;
        var lastProviderName = currentName;
        var served = false;
        var servedByFallback = false;
        var budgetStopped = false;

        try
        {
            IReadOnlyList<string>? result = null;
            for (var ci = 0; ci < candidates.Count; ci++)
            {
                var isFallback = ci > 0;
                var cand = candidates[ci];
                if (isFallback)
                {
                    // 用户取消优先于一切；预算在每次回退前按最新总账复查（失败尝试的 usage 已在 finally 入账）。
                    if (ct.IsCancellationRequested) break;
                    if (UsageLedger.IsBudgetReached(_settings))
                    {
                        budgetStopped = true;
                        Log.Warn($"本机服务：回退前达到 token 预算上限（累计 {UsageLedger.CumulativeTokens(_settings):N0} / {_settings.UsageBudgetTokens:N0}），不再尝试下一个引擎");
                        break;
                    }
                }

                var candProvider = TranslationProviders.Create(cand.Id);
                lastProviderId = cand.Id;
                lastProviderName = candProvider.Name;
                // F-24：共享静态 HttpClient（Timeout=Infinite），每个引擎尝试用独立 linked CTS 施加超时。
                // 超时后若外层 ct 未被取消，则把 OperationCanceledException 归一化为 timeout 分类，保持旧摘要/回退语义。
                using var attemptTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptTimeout.CancelAfter(ProviderAttemptTimeout(_settings));
                var ctx = new ProviderContext
                {
                    Settings = cand,
                    Http = SharedProviderHttp,
                    TimeoutSeconds = _settings.TimeoutSeconds,
                    GlossaryHint = glossaryHint
                };
                attempts++;
                Exception? attemptError = null;
                IReadOnlyList<string>? attemptResult = null;
                var attemptUsageRecorded = false;
                try
                {
                    attemptResult = await candProvider.TranslateBatchAsync(new[] { protectedText }, from, to, ctx, attemptTimeout.Token);
                    if (chainMode && (attemptResult is null || attemptResult.Count != 1 || string.IsNullOrWhiteSpace(attemptResult[0])))
                    {
                        // 回退模式下把“成功状态但空/条数不对”归为无效响应，交由同一分类器决定是否切下一个引擎。
                        throw attemptResult is null || attemptResult.Count != 1
                            ? new TranslationException($"返回条数不匹配（期望 1，实际 {attemptResult?.Count ?? 0}）", "count_mismatch")
                            : new TranslationException("引擎返回空译文", "invalid_response");
                    }
                }
                catch (Exception ex)
                {
                    attemptError = ex is OperationCanceledException
                                   && attemptTimeout.IsCancellationRequested
                                   && !ct.IsCancellationRequested
                        ? new TranslationException($"接口请求超时（{Math.Max(1, _settings.TimeoutSeconds)} 秒内未返回）。", "timeout", inner: ex)
                        : ex;
                }
                finally
                {
                    // 每次尝试独立上下文：失败/取消时已产生的 usage 也照常入账且只入账一次；
                    // 成功后回给调用方的 usage 是本次成功尝试的真实值（总账包含链上所有尝试）。
                    up = ctx.AccumulatedPromptTokens;
                    uc = ctx.AccumulatedCompletionTokens;
                    ut = ctx.AccumulatedTotalTokens;
                    attemptUsageRecorded = RecordServerUsage(ctx);
                }
                if (attemptUsageRecorded)
                {
                    // 与 UsageLedger.Accumulate 的兜底口径一致：total 缺失/为 0 时按 prompt+completion 计入。
                    var ap = Math.Max(0, ctx.AccumulatedPromptTokens);
                    var ac = Math.Max(0, ctx.AccumulatedCompletionTokens);
                    var at = Math.Max(0, ctx.AccumulatedTotalTokens);
                    if (at <= 0) at = ap + ac;
                    billedPrompt += ap;
                    billedCompletion += ac;
                    billedTotal += at;
                    billedRequests += Math.Max(0, ctx.UsageResponseCount);
                }

                if (attemptError is null)
                {
                    result = attemptResult;
                    served = true;
                    servedByFallback = isFallback;
                    break;
                }

                lastError = attemptError;
                var role = isFallback ? $"备用引擎「{candProvider.Name}」" : $"主引擎「{candProvider.Name}」";
                var kind = ProviderFallback.Classify(attemptError, ct);
                // F-35：单次错误也可能回显其它候选的密钥；按全部已配置候选 + 当前候选脱敏（先脱敏再限长）。
                var scrubbed = ProviderFallback.BriefScrubbed(attemptError, _settings, 160, cand.ApiKey);
                failures.Add($"{role}：{scrubbed}");
                Log.Warn($"本机服务：{role}失败（{kind}，第 {attempts} 次尝试）：{scrubbed}");

                if (!chainMode || ci >= candidates.Count - 1) break;
                // 用户取消绝不继续回退；预算在下一轮顶部复查并熔断。
                if (ct.IsCancellationRequested) break;
                if (UsageLedger.IsBudgetReached(_settings)) continue;
                if (!ProviderFallback.CanFallback(attemptError, ct))
                {
                    failures.Add($"（{ProviderFallback.NoFallbackReason(attemptError)}，未尝试后续备用引擎）");
                    break;
                }
                Log.Info($"本机服务：「{candProvider.Name}」不可用，正在尝试备用引擎「{TranslationProviders.NameOf(candidates[ci + 1].Id)}」");
            }

            if (!served)
            {
                if (budgetStopped)
                {
                    // 回退前预算熔断：中文提示含「预算上限」，与入口预算预检一样不计入 provider 错误次数。
                    var used = UsageLedger.CumulativeTokens(_settings);
                    return new ServerTranslationResult(false, "",
                        $"累计 token 已达到预算上限（{used:N0} / {_settings.UsageBudgetTokens:N0}），已阻止本机翻译服务继续请求后续备用引擎。" +
                        "请到「设置」页提高预算上限或清零累计。", up, uc, ut)
                    {
                        ProviderId = lastProviderId, ProviderName = lastProviderName,
                        Attempts = attempts, FallbackAttempts = Math.Max(0, attempts - 1),
                        AttemptErrors = failures,
                        BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion,
                        BilledTotalTokens = billedTotal, BilledRequests = billedRequests,
                        BudgetStopped = true
                    };
                }
                if (ct.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _errors);
                    return new ServerTranslationResult(false, "",
                        ProviderFallback.ScrubAllSecrets(_settings, lastError?.Message ?? "操作已取消"), up, uc, ut)
                    {
                        ProviderId = lastProviderId, ProviderName = lastProviderName,
                        Attempts = attempts, FallbackAttempts = Math.Max(0, attempts - 1),
                        AttemptErrors = failures,
                        BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion,
                        BilledTotalTokens = billedTotal, BilledRequests = billedRequests
                    };
                }
                Interlocked.Increment(ref _errors);
                // 空链/全跳过：保持旧版错误文案（仅最后异常消息，不追加角色前缀）；配置了回退链时聚合主/备每项失败原因。
                var errorText = chainMode
                    ? (failures.Count > 0 ? string.Join("\n", failures) : (lastError?.Message ?? "返回条数不匹配"))
                    : (lastError?.Message ?? "未知错误");
                // F-35：无回退链/兜底分支同样统一脱敏，保证最终 Error 与 AttemptErrors 一致地不含任何候选密钥。
                errorText = ProviderFallback.ScrubAllSecrets(_settings, errorText);
                return new ServerTranslationResult(false, "", errorText, up, uc, ut)
                {
                    ProviderId = lastProviderId, ProviderName = lastProviderName,
                    Attempts = attempts, FallbackAttempts = Math.Max(0, attempts - 1),
                    AttemptErrors = failures,
                    BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion,
                    BilledTotalTokens = billedTotal, BilledRequests = billedRequests
                };
            }

            if (failures.Count > 0)
                Log.Warn($"本机服务：已回退到「{lastProviderName}」（{string.Join("；", failures.Select(f => ProviderFallback.OneLine(f)))}）");

            var translated = result?.FirstOrDefault() ?? "";
            if (translated.Length > 0 && _settings.UseGlossary)
                translated = _glossary.Restore(translated, map, GameId);
            if (translated.Length > 0 && _settings.ProtectControlCodes)
            {
                var (codeFixed, lostCodes) = ControlCodeGuard.Restore(translated, codeMap);
                translated = codeFixed;
                if (lostCodes.Count > 0)
                    Log.Warn("本机服务：控制码丢失 " + lostCodes.Count + " 处（" + string.Join("/", lostCodes.Take(3)) + "）");
            }
            if (_settings.GlossaryEnforce && translated.Length > 0)
            {
                translated = _glossary.Enforce(translated, GameId, out var enforcedCount);
                if (enforcedCount > 0) Log.Info($"本机服务：术语强制覆盖 {enforcedCount} 处");
            }
            if (_settings.CacheEnabled && !string.IsNullOrWhiteSpace(translated))
            {
                _cache.Set(key, translated);
                _cache.Save();
            }
            return new ServerTranslationResult(true, translated, "", up, uc, ut)
            {
                ProviderId = lastProviderId, ProviderName = lastProviderName,
                Attempts = attempts, FallbackAttempts = Math.Max(0, attempts - 1),
                FallbackUsed = servedByFallback, AttemptErrors = failures,
                BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion,
                BilledTotalTokens = billedTotal, BilledRequests = billedRequests
            };
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _errors);
            return new ServerTranslationResult(false, "", ProviderFallback.ScrubAllSecrets(_settings, ex.Message), up, uc, ut)
            {
                ProviderId = lastProviderId, ProviderName = lastProviderName,
                Attempts = attempts, FallbackAttempts = Math.Max(0, attempts - 1),
                AttemptErrors = failures,
                BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion,
                BilledTotalTokens = billedTotal, BilledRequests = billedRequests
            };
        }
    }

    /// <summary>把一次本机服务请求的真实 usage 累加进共享设置总账，并通知宿主/落盘。</summary>
    private bool RecordServerUsage(ProviderContext ctx)
    {
        if (!UsageLedger.Accumulate(_settings, ctx)) return false;
        try { _onUsageChanged?.Invoke(_settings); }
        catch (Exception ex) { Log.Warn("本机翻译服务写入 usage 总账回调失败：" + ProviderFallback.ScrubAllSecrets(_settings, ex.Message)); }
        // 命令行 serve 没有 UI 回调：自行安全落盘（SettingsStore 有三方合并 + 锁，失败只记日志）。
        if (_onUsageChanged is null) UsageLedger.TryPersist(_settings, "本机翻译服务保存 usage 总账");
        return true;
    }

    /// <summary>F-24：进程级共享的 SocketsHttpHandler（连接池复用；定期轮换池内连接以跟随 DNS）。</summary>
    private static readonly SocketsHttpHandler SharedProviderHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1)
    };

    /// <summary>F-24：共享 HttpClient，Timeout=Infinite；单次请求超时由每次引擎尝试的 linked CTS 施加，绝不逐请求 new HttpClient。</summary>
    private static readonly HttpClient SharedProviderHttp = new(SharedProviderHandler, disposeHandler: false)
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    /// <summary>供隔离测试断言共享实例与 SocketsHttpHandler 连接复用；生产代码不应替换/释放它。</summary>
    internal static HttpClient SharedHttpClient => SharedProviderHttp;

    /// <summary>保持旧语义：单次引擎尝试的 HTTP 超时为 max(10, TimeoutSeconds) 秒。</summary>
    internal static TimeSpan ProviderAttemptTimeout(AppSettings settings)
        => TimeSpan.FromSeconds(Math.Max(10, settings.TimeoutSeconds));

    private string HealthJson()
    {
        var ps = _settings.GetProvider(_settings.ProviderId);
        return new JsonObject
        {
            ["status"] = "ok",
            ["tool"] = "GTBox",
            ["provider"] = _settings.ProviderId,
            ["providerName"] = TranslationProviders.NameOf(_settings.ProviderId),
            ["model"] = ps.Model,
            ["baseUrl"] = ps.BaseUrl,
            ["source"] = _settings.SourceLang,
            ["target"] = _settings.TargetLang,
            ["requests"] = RequestCount,
            ["cacheHits"] = CacheHits,
            ["errors"] = Errors
        }.ToJsonString(JsonOpts);
    }

    private string ModelsJson()
        => new JsonObject
        {
            ["data"] = new JsonArray
            {
                new JsonObject { ["id"] = "gtbox-" + _settings.ProviderId, ["object"] = "model" }
            }
        }.ToJsonString(JsonOpts);

    private static string ErrorJson(string message)
        => new JsonObject { ["error"] = new JsonObject { ["message"] = message, ["type"] = "gtbox_error" } }
            .ToJsonString(JsonOpts);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static JsonNode? TryParseJson(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        try { return JsonNode.Parse(s); } catch { return null; }
    }

    private static Dictionary<string, string> ParseQuery(string target)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var idx = target.IndexOf('?');
        if (idx < 0 || idx == target.Length - 1) return result;
        foreach (var pair in target[(idx + 1)..].Split('&'))
        {
            if (pair.Length == 0) continue;
            var eq = pair.IndexOf('=');
            var k = eq < 0 ? pair : pair[..eq];
            var v = eq < 0 ? "" : pair[(eq + 1)..];
            result[WebUtility.UrlDecode(k)] = WebUtility.UrlDecode(v);
        }
        return result;
    }

    private static async Task<(string? method, string target, Dictionary<string, string> headers, string body)>
        ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        // 全程按字节处理：Content-Length 是字节数，不能拿字符数比较（中文会差出几倍）
        var buffer = new byte[8192];
        using var bufferStream = new MemoryStream();
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            var n = await stream.ReadAsync(buffer, ct);
            if (n <= 0) return (null, "", new(), "");
            bufferStream.Write(buffer, 0, n);
            headerEnd = IndexOfHeaderEnd(bufferStream.GetBuffer(), (int)bufferStream.Length);
            if (bufferStream.Length > 512 * 1024) return (null, "", new(), "");
        }

        var all = bufferStream.GetBuffer();
        var total = (int)bufferStream.Length;
        var headerText = Encoding.UTF8.GetString(all, 0, headerEnd);
        var lines = headerText.Split("\r\n");
        var requestLine = lines[0].Split(' ');
        if (requestLine.Length < 2) return (null, "", new(), "");
        var method = requestLine[0].ToUpperInvariant();
        var target = requestLine[1];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;
            headers[line[..idx].Trim()] = line[(idx + 1)..].Trim();
        }

        var contentLength = headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var len) ? len : 0;
        // 请求体大小由客户端的 Content-Length 决定，不设上限的话一个超大数字就能让服务一直读下去
        if (contentLength > MaxBodyBytes)
        {
            Log.Warn($"翻译服务拒绝过大的请求体（{contentLength} 字节，上限 {MaxBodyBytes}）");
            return (null, "", new(), "");
        }
        var bodyStart = headerEnd + 4;
        var have = total - bodyStart;
        while (have < contentLength)
        {
            var n = await stream.ReadAsync(buffer, ct);
            if (n <= 0) break;
            bufferStream.Write(buffer, 0, n);
            have += n;
            all = bufferStream.GetBuffer();
        }

        var bodyBytes = new byte[Math.Min(contentLength <= 0 ? Math.Max(0, have) : contentLength, Math.Max(0, have))];
        if (bodyBytes.Length > 0) Array.Copy(all, bodyStart, bodyBytes, 0, bodyBytes.Length);
        return (method, target, headers, Encoding.UTF8.GetString(bodyBytes));
    }

    private static int IndexOfHeaderEnd(byte[] data, int length)
    {
        for (int i = 0; i + 3 < length; i++)
        {
            if (data[i] == (byte)'\r' && data[i + 1] == (byte)'\n' &&
                data[i + 2] == (byte)'\r' && data[i + 3] == (byte)'\n')
                return i;
        }
        return -1;
    }

    private static async Task WriteJsonAsync(NetworkStream stream, int status, string json)
        => await WriteTextAsync(stream, status, json, "application/json; charset=utf-8");

    private static async Task WriteTextAsync(NetworkStream stream, int status, string text, string contentType,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(text);
        var reason = status switch
        {
            200 => "OK",
            204 => "No Content",
            400 => "Bad Request",
            401 => "Unauthorized",
            403 => "Forbidden",
            404 => "Not Found",
            405 => "Method Not Allowed",
            413 => "Payload Too Large",
            415 => "Unsupported Media Type",
            429 => "Too Many Requests",
            500 => "Internal Server Error",
            502 => "Bad Gateway",
            503 => "Service Unavailable",
            _ => "OK"
        };
        var head = new StringBuilder();
        head.Append($"HTTP/1.1 {status} {reason}\r\n");
        // 204 不得带 Content-Length/正文（RFC 9110）；其它状态与旧版一致。
        if (status != 204)
        {
            head.Append($"Content-Type: {contentType}\r\n");
            head.Append($"Content-Length: {bodyBytes.Length}\r\n");
        }
        if (headers is not null)
        {
            foreach (var kv in headers)
            {
                // 响应头值必须来自内部常量/已校验的可见 ASCII Origin，这里再兜底拒绝 CR/LF。
                if (kv.Key.Length == 0 || kv.Value.Contains('\r') || kv.Value.Contains('\n')) continue;
                head.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
            }
        }
        head.Append("Connection: close\r\n\r\n");
        var headBytes = Encoding.ASCII.GetBytes(head.ToString());
        await stream.WriteAsync(headBytes);
        if (status != 204 && bodyBytes.Length > 0) await stream.WriteAsync(bodyBytes);
        await stream.FlushAsync();
    }
}
