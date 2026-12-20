using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.Server;

/// <summary>
/// H2 实时补译后端的显式配置。默认关闭：Enabled=false、Token="" 时 /h2/translate 不路由（404）。
/// 宿主每次运行应调用 <see cref="RotateToken"/> 生成随机 token，只在内存中保存并注入到当前游戏页；
/// token 不落盘、不写日志、不进 URL。Enabled=true 但 token 缺失/短于 16 个可见 ASCII 字符时仍视为未启用。
/// </summary>
public sealed class H2RealtimeOptions
{
    /// <summary>显式总开关，默认 false。</summary>
    public bool Enabled { get; set; }

    /// <summary>每宿主会话/每次运行随机 token（≥16 个可见 ASCII 字符；推荐 32 位 hex）。默认空。</summary>
    public string Token { get; set; } = "";

    /// <summary>单条原文 UTF-16 字符上限（默认 4000，与 PoC 客户端 maxSourceChars 上限一致）。</summary>
    public int MaxRequestChars { get; set; } = 4000;

    /// <summary>滑动窗口内最多放行的 POST 数（含缓存命中；默认 80 = PoC 客户端每会话 40 条的 2 倍余量）。≤0 表示不限制这一项。</summary>
    public int MaxRequestsPerWindow { get; set; } = 80;

    /// <summary>滑动窗口内最多放行的原文字符数（默认 16000 = 客户端默认 8000 的 2 倍余量）。≤0 表示不限制这一项。</summary>
    public int MaxCharsPerWindow { get; set; } = 16000;

    /// <summary>滑动窗口长度（秒，默认 60）。</summary>
    public int WindowSeconds { get; set; } = 60;

    /// <summary>同时在途的 H2 翻译请求上限（默认 2）。超出的请求返回 503 busy，不排队。</summary>
    public int MaxConcurrent { get; set; } = 2;

    /// <summary>H2 POST 请求体字节上限（默认 64 KiB；解码前按 UTF-8 字节数）。</summary>
    public int MaxBodyBytes { get; set; } = 64 * 1024;

    /// <summary>生成 16 字节（128-bit）随机 token，返回 32 位小写 hex。</summary>
    public static string GenerateToken()
        => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    /// <summary>token 至少 16 个字符且全部为可见 ASCII（0x21–0x7E，不含空白/控制字符）。</summary>
    public static bool IsUsableToken(string? token)
    {
        if (token is null || token.Length < 16) return false;
        foreach (var c in token)
            if (c < 0x21 || c > 0x7e) return false;
        return true;
    }

    /// <summary>只有显式 Enabled=true 且 token 达标时才激活端点。</summary>
    public bool IsActive => Enabled && IsUsableToken(Token);

    /// <summary>生成新的随机会话 token、写回 <see cref="Token"/> 并返回（不自动开启 Enabled）。</summary>
    public string RotateToken()
    {
        Token = GenerateToken();
        return Token;
    }
}

/// <summary>协议无关的 H2 请求快照（由 LocalTranslationServer 解析 TCP 后传入，便于独立测试）。</summary>
public sealed record H2HttpRequest(
    string Method,
    string? Origin,
    string? Token,
    string? ContentType,
    string Body);

/// <summary>H2 响应快照：状态码 + 原始 JSON/文本 + 响应头。204 无正文。</summary>
public sealed record H2HttpResponse(
    int Status,
    string Body,
    string ContentType = "application/json; charset=utf-8",
    IReadOnlyDictionary<string, string>? Headers = null);

/// <summary>
/// H2 实时补译后端薄层：回环 Origin + 每会话 token + 限流/字符上限 + 结构化错误。
/// 翻译本身完全复用 <see cref="LocalTranslationServer.TranslateOneWithUsageAsync"/>：
/// 术语保护/恢复、TranslationCache、UsageLedger 预算与入账、备用 Provider 回退全部沿用；
/// 服务端缓存命中由核心在预算检查前返回（Attempts=0），因此不计费、不受预算限制。
/// 日志/响应不包含原文、token 或未脱敏的上游异常正文。
/// </summary>
public sealed class H2RealtimeTranslationService
{
    public const string TranslatePath = "/h2/translate";
    public const string TokenHeader = "X-GTBox-H2-Token";
    private const string JsonContentType = "application/json; charset=utf-8";

    private readonly AppSettings _settings;
    private readonly Func<string, CancellationToken, Task<LocalTranslationServer.ServerTranslationResult>> _translate;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Queue<(long AtMs, int Chars)> _window = new();
    private int _inFlight;
    private long _accepted, _originRejected, _unauthorized, _badRequest, _rateLimited, _busy,
        _budgetRejected, _cacheHits, _upstreamFailed, _cancelled;

    public H2RealtimeOptions Options { get; }
    public bool IsActive => Options.IsActive;

    public long AcceptedRequests => Interlocked.Read(ref _accepted);
    public long OriginRejected => Interlocked.Read(ref _originRejected);
    public long UnauthorizedRequests => Interlocked.Read(ref _unauthorized);
    public long BadRequests => Interlocked.Read(ref _badRequest);
    public long RateLimitedRequests => Interlocked.Read(ref _rateLimited);
    public long BusyRequests => Interlocked.Read(ref _busy);
    public long BudgetRejectedRequests => Interlocked.Read(ref _budgetRejected);
    public long CacheHitRequests => Interlocked.Read(ref _cacheHits);
    public long UpstreamFailedRequests => Interlocked.Read(ref _upstreamFailed);
    public long CancelledRequests => Interlocked.Read(ref _cancelled);

    public H2RealtimeTranslationService(
        AppSettings settings,
        Func<string, CancellationToken, Task<LocalTranslationServer.ServerTranslationResult>> translate,
        H2RealtimeOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _translate = translate ?? throw new ArgumentNullException(nameof(translate));
        Options = options ?? new H2RealtimeOptions();
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>只接受 http/https 的裸回环 Origin：127.0.0.1、localhost、[::1]（可带非默认端口）。</summary>
    public static bool TryValidateOrigin(string? origin, out string? validated)
    {
        validated = null;
        if (string.IsNullOrEmpty(origin) || origin.Length > 256) return false;
        // 回显到响应头的值只允许可见 ASCII，杜绝控制字符/响应头注入；也不接受首尾空白。
        foreach (var c in origin)
            if (c < 0x21 || c > 0x7e) return false;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return false;
        var host = uri.Host;
        var loopback = host.Equals("127.0.0.1", StringComparison.Ordinal)
                       || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                       || host == "[::1]" || host == "::1";
        if (!loopback) return false;
        // 只接受 scheme://authority 这一种形态：拒绝尾随斜杠、路径、点段、多重斜杠、userinfo 等变体。
        var prefix = uri.Scheme + "://";
        if (!origin.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var rawAuthority = origin[prefix.Length..];
        if (rawAuthority.Length == 0) return false;
        foreach (var c in rawAuthority)
            if (c is '/' or '\\' or '?' or '#' or '@') return false;
        var authority = uri.GetLeftPart(UriPartial.Authority);
        var canonicalDefaultPort = uri.IsDefaultPort
            && (rawAuthority.Equals($"{uri.Host}:{uri.Port}", StringComparison.OrdinalIgnoreCase)
                || rawAuthority.Equals($"{uri.DnsSafeHost}:{uri.Port}", StringComparison.OrdinalIgnoreCase));
        // 规范形态直接通过；显式写出默认端口（如 https://localhost:443）是合法 Origin，也接受并原样回显。
        if (!origin.Equals(authority, StringComparison.OrdinalIgnoreCase) && !canonicalDefaultPort) return false;
        validated = origin;
        return true;
    }

    /// <summary>对期望/收到的 token 都做 SHA-256 后用 FixedTimeEquals 比较，不泄露长度或前缀匹配进度。</summary>
    public bool IsAuthorized(string? providedToken)
    {
        var expected = Options.Token;
        if (!H2RealtimeOptions.IsUsableToken(expected)) return false;
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedToken ?? ""));
        return CryptographicOperations.FixedTimeEquals(expectedHash, providedHash);
    }

    /// <summary>协议/安全层入口：不抛异常；所有失败都返回脱敏的结构化 JSON。</summary>
    public async Task<H2HttpResponse> HandleAsync(H2HttpRequest request, CancellationToken ct = default)
    {
        // 双保险：即使绕过 LocalTranslationServer 的预路由直接调用，未激活也一律 404。
        if (!IsActive) return Json(404, Error("not_found"));
        if (request is null) return Json(400, Error("invalid_request"));

        if (!TryValidateOrigin(request.Origin, out var origin))
        {
            Interlocked.Increment(ref _originRejected);
            return Json(403, Error("forbidden_origin"));
        }

        var method = request.Method ?? "";
        if (method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            // 预检：只回显已校验的回环 Origin，不要求 token、不执行翻译、不占限流额度。
            return new H2HttpResponse(204, "", "text/plain; charset=utf-8", CorsHeaders(origin!, preflight: true));
        }
        if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref _badRequest);
            var h = CorsHeaders(origin!, preflight: false);
            h["Allow"] = "POST, OPTIONS";
            return Json(405, Error("method_not_allowed"), h);
        }
        if (!IsAuthorized(request.Token))
        {
            Interlocked.Increment(ref _unauthorized);
            return Json(401, Error("unauthorized"), CorsHeaders(origin!, preflight: false));
        }

        var cors = CorsHeaders(origin!, preflight: false);
        if (ct.IsCancellationRequested)
        {
            Interlocked.Increment(ref _cancelled);
            return Json(503, Error("cancelled"), cors);
        }
        if (!IsJsonContentType(request.ContentType))
        {
            Interlocked.Increment(ref _badRequest);
            return Json(415, Error("unsupported_media_type"), cors);
        }
        var body = request.Body ?? "";
        if (Encoding.UTF8.GetByteCount(body) > Math.Max(1024, Options.MaxBodyBytes))
        {
            Interlocked.Increment(ref _badRequest);
            return Json(413, Error("payload_too_large"), cors);
        }
        if (!TryParseText(body, out var text, out var errorCode))
        {
            Interlocked.Increment(ref _badRequest);
            return errorCode == "text_too_long"
                ? Json(413, Error(errorCode), cors)
                : Json(400, Error(errorCode), cors);
        }

        if (!TryAdmit(text.Length, out var retryAfterSeconds, out var busy))
        {
            if (busy)
            {
                Interlocked.Increment(ref _busy);
                var bh = new Dictionary<string, string>(cors, StringComparer.OrdinalIgnoreCase) { ["Retry-After"] = "1" };
                return Json(503, Error("busy"), bh);
            }
            Interlocked.Increment(ref _rateLimited);
            var rh = new Dictionary<string, string>(cors, StringComparer.OrdinalIgnoreCase)
            {
                ["Retry-After"] = Math.Max(1, retryAfterSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
            return Json(429, Error("rate_limited"), rh);
        }

        try
        {
            if (ct.IsCancellationRequested)
            {
                Interlocked.Increment(ref _cancelled);
                return Json(503, Error("cancelled"), cors);
            }
            LocalTranslationServer.ServerTranslationResult result;
            try
            {
                result = await _translate(text, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Interlocked.Increment(ref _cancelled);
                return Json(503, Error("cancelled"), cors);
            }
            catch (Exception ex)
            {
                // 只记异常类型，绝不把可能含上游正文/密钥的异常消息回给页面或写日志。
                Log.Warn("H2 实时补译内部异常：" + ex.GetType().Name);
                Interlocked.Increment(ref _upstreamFailed);
                return Json(500, Error("internal_error"), cors);
            }

            if (result.Ok)
            {
                if (string.IsNullOrWhiteSpace(result.Text))
                {
                    // H2 客户端要求 ok:true 且译文非空；空译文按上游失败处理，不下发不可回填的空串。
                    Interlocked.Increment(ref _upstreamFailed);
                    return Json(502, Error("translation_failed"), cors);
                }
                // 核心在缓存命中时返回 Attempts=0（未进入任何 Provider 尝试）、usage 全 0。
                var cached = result.Attempts == 0;
                if (cached) Interlocked.Increment(ref _cacheHits);
                else Interlocked.Increment(ref _accepted);
                // H2 的 usage 用 Billed*（本次请求所有实际入账尝试的总和）；单次成功时与旧字段一致。
                var prompt = cached ? 0 : Math.Max(0, result.BilledPromptTokens);
                var completion = cached ? 0 : Math.Max(0, result.BilledCompletionTokens);
                var total = cached ? 0 : Math.Max(0, result.BilledTotalTokens);
                if (!cached && result.BilledTotalTokens <= 0 && result.BilledRequests == 0
                    && (result.PromptTokens > 0 || result.CompletionTokens > 0 || result.TotalTokens > 0))
                {
                    // 防御性兜底：若未来核心未填充 Billed*，仍回报旧字段的真实 usage。
                    prompt = Math.Max(0, result.PromptTokens);
                    completion = Math.Max(0, result.CompletionTokens);
                    total = result.TotalTokens > 0 ? result.TotalTokens : prompt + completion;
                }
                var payload = new JsonObject
                {
                    ["ok"] = true,
                    ["text"] = result.Text,
                    ["cached"] = cached,
                    ["usage"] = new JsonObject
                    {
                        ["prompt_tokens"] = prompt,
                        ["completion_tokens"] = completion,
                        ["total_tokens"] = total
                    }
                };
                return new H2HttpResponse(200, payload.ToJsonString(JsonOpts), JsonContentType, cors);
            }

            if (ct.IsCancellationRequested)
            {
                Interlocked.Increment(ref _cancelled);
                return Json(503, Error("cancelled"), cors);
            }
            if (IsBudgetFailure(result))
            {
                Interlocked.Increment(ref _budgetRejected);
                var used = UsageLedger.CumulativeTokens(_settings);
                var budget = Math.Max(0, _settings.UsageBudgetTokens);
                var payload = new JsonObject
                {
                    ["ok"] = false,
                    ["error"] = "budget_exhausted",
                    ["used"] = used,
                    ["budget"] = budget
                };
                return new H2HttpResponse(429, payload.ToJsonString(JsonOpts), JsonContentType, cors);
            }
            // 上游失败只给稳定错误码；具体原因已由核心脱敏后记入自身日志，不回给游戏页。
            Interlocked.Increment(ref _upstreamFailed);
            return Json(502, Error("translation_failed"), cors);
        }
        finally
        {
            lock (_gate) _inFlight = Math.Max(0, _inFlight - 1);
        }
    }

    private bool IsBudgetFailure(LocalTranslationServer.ServerTranslationResult result)
    {
        // 核心新增 BudgetStopped 标志（入口预算拦截 / 回退前预算熔断）；旧结果对象兼容中文提示判断。
        if (result.BudgetStopped) return true;
        return !string.IsNullOrEmpty(result.Error)
               && result.Error.Contains("预算上限", StringComparison.Ordinal)
               && result.Attempts <= 1;
    }

    private bool TryParseText(string body, out string text, out string errorCode)
    {
        text = "";
        errorCode = "";
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException)
        {
            errorCode = "invalid_json";
            return false;
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errorCode = "invalid_request";
                return false;
            }
            // v 缺省按 1 处理（向前兼容），出现时必须为整数 1。
            if (root.TryGetProperty("v", out var vEl))
            {
                if (vEl.ValueKind != JsonValueKind.Number || !vEl.TryGetInt32(out var v) || v != 1)
                {
                    errorCode = "unsupported_version";
                    return false;
                }
            }
            if (!root.TryGetProperty("text", out var textEl) || textEl.ValueKind != JsonValueKind.String)
            {
                errorCode = "invalid_text";
                return false;
            }
            text = textEl.GetString() ?? "";
            if (string.IsNullOrWhiteSpace(text))
            {
                errorCode = "invalid_text";
                text = "";
                return false;
            }
            var limit = Math.Max(1, Options.MaxRequestChars);
            if (root.TryGetProperty("maxChars", out var mcEl))
            {
                if (mcEl.ValueKind != JsonValueKind.Number || !mcEl.TryGetInt32(out var mc) || mc < 1)
                {
                    errorCode = "invalid_request";
                    text = "";
                    return false;
                }
                limit = Math.Min(limit, mc);
            }
            if (text.Length > limit)
            {
                errorCode = "text_too_long";
                text = "";
                return false;
            }
            return true;
        }
    }

    private bool TryAdmit(int chars, out int retryAfterSeconds, out bool busy)
    {
        retryAfterSeconds = 0;
        busy = false;
        var windowSeconds = Math.Max(1, Options.WindowSeconds);
        var windowMs = windowSeconds * 1000L;
        var nowMs = _time.GetUtcNow().ToUnixTimeMilliseconds();
        lock (_gate)
        {
            while (_window.Count > 0 && nowMs - _window.Peek().AtMs >= windowMs) _window.Dequeue();
            var maxRequests = Options.MaxRequestsPerWindow;
            var maxChars = Options.MaxCharsPerWindow;
            long usedChars = 0;
            foreach (var e in _window) usedChars += e.Chars;
            if (maxRequests > 0 && _window.Count >= maxRequests)
            {
                // RetryAfterFor 按「到期时间 - 现在」计算；请求窗口的到期时间是最早入队时间 + 窗口长度。
                retryAfterSeconds = RetryAfterFor(_window.Peek().AtMs + windowMs, nowMs, windowMs);
                return false;
            }
            if (maxChars > 0 && usedChars + chars > maxChars)
            {
                // 找到最早一个让字符总量回落到上限内的条目，按其过期时间给 Retry-After。
                long needToFree = usedChars + chars - maxChars;
                long freed = 0;
                var expireAt = nowMs + windowMs;
                foreach (var e in _window)
                {
                    freed += e.Chars;
                    if (freed >= needToFree) { expireAt = e.AtMs + windowMs; break; }
                }
                retryAfterSeconds = RetryAfterFor(expireAt, nowMs, windowMs);
                return false;
            }
            if (_inFlight >= Math.Max(1, Options.MaxConcurrent))
            {
                busy = true;
                return false;
            }
            _window.Enqueue((nowMs, chars));
            _inFlight++;
            return true;
        }
    }

    private static int RetryAfterFor(long expireAtMs, long nowMs, long windowMs)
    {
        var remaining = Math.Min(windowMs, Math.Max(1, expireAtMs - nowMs));
        return Math.Max(1, (int)Math.Ceiling(remaining / 1000.0));
    }

    private static bool IsJsonContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return false;
        var semi = contentType.IndexOf(';');
        var media = (semi >= 0 ? contentType[..semi] : contentType).Trim();
        return media.Equals("application/json", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> CorsHeaders(string origin, bool preflight)
    {
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Access-Control-Allow-Origin"] = origin,
            ["Vary"] = "Origin",
            ["Cache-Control"] = "no-store"
        };
        if (preflight)
        {
            h["Access-Control-Allow-Methods"] = "POST, OPTIONS";
            h["Access-Control-Allow-Headers"] = "Content-Type, X-GTBox-H2-Token";
            h["Access-Control-Max-Age"] = "600";
        }
        return h;
    }

    private static H2HttpResponse Json(int status, JsonObject payload, IReadOnlyDictionary<string, string>? headers = null)
        => new(status, payload.ToJsonString(JsonOpts), JsonContentType, headers);

    private static JsonObject Error(string code) => new() { ["ok"] = false, ["error"] = code };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}
