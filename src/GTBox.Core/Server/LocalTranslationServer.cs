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

    /// <summary>本游戏 ID：让「本游戏」术语也生效；null 表示只用全局术语。</summary>
    public string? GameId { get; set; }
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

                // 浏览器发来的跨站请求一律拒绝：服务只给本机工具（XUnity 等）用，
                // 不该让任意网页白嫖翻译额度
                if (headers.TryGetValue("Origin", out var origin) && !IsLocalOrigin(origin))
                {
                    Log.Warn("翻译服务拒绝跨站请求：" + origin);
                    await WriteTextAsync(stream, 403, "拒绝跨站请求", "text/plain; charset=utf-8");
                    return;
                }

                Interlocked.Increment(ref _requests);
                var path = target.Split('?')[0];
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
                Log.Warn("翻译服务请求失败：" + ex.Message);
            }
        }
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
    public sealed record ServerTranslationResult(
        bool Ok, string Text, string Error,
        long PromptTokens, long CompletionTokens, long TotalTokens);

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
    /// </summary>
    public async Task<ServerTranslationResult> TranslateOneWithUsageAsync(
        string text, string from, string to, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new ServerTranslationResult(true, text, "", 0, 0, 0);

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
            return new ServerTranslationResult(true, hit, "", 0, 0, 0);
        }

        // 预算检查放在真正发请求前的最后一步（缓存命中不消耗 token，不受限制）。
        if (UsageLedger.IsBudgetReached(_settings))
        {
            var used = UsageLedger.CumulativeTokens(_settings);
            return new ServerTranslationResult(false, "",
                $"累计 token 已达到预算上限（{used:N0} / {_settings.UsageBudgetTokens:N0}），已阻止本机翻译服务继续请求。" +
                "请到「设置」页提高预算上限或清零累计。", 0, 0, 0);
        }

        var provider = TranslationProviders.Create(_settings.ProviderId);
        var ps = _settings.GetProvider(_settings.ProviderId);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, _settings.TimeoutSeconds)) };
        var ctx = new ProviderContext
        {
            Settings = ps,
            Http = http,
            TimeoutSeconds = _settings.TimeoutSeconds,
            GlossaryHint = _settings.UseGlossary ? _glossary.Hint(GameId) : ""
        };
        long up = 0, uc = 0, ut = 0;

        try
        {
            IReadOnlyList<string> result;
            try
            {
                result = await provider.TranslateBatchAsync(new[] { protectedText }, from, to, ctx, ct);
            }
            finally
            {
                // 失败/取消时已产生的 usage 也要入账（例如服务端返回错误但已计费）；成功后回给调用方的也是同一份真实值。
                up = ctx.AccumulatedPromptTokens;
                uc = ctx.AccumulatedCompletionTokens;
                ut = ctx.AccumulatedTotalTokens;
                RecordServerUsage(ctx);
            }
            var translated = result.FirstOrDefault() ?? "";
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
            return new ServerTranslationResult(true, translated, "", up, uc, ut);
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _errors);
            return new ServerTranslationResult(false, "", ex.Message, up, uc, ut);
        }
    }

    /// <summary>把一次本机服务请求的真实 usage 累加进共享设置总账，并通知宿主/落盘。</summary>
    private void RecordServerUsage(ProviderContext ctx)
    {
        if (!UsageLedger.Accumulate(_settings, ctx)) return;
        try { _onUsageChanged?.Invoke(_settings); }
        catch (Exception ex) { Log.Warn("本机翻译服务写入 usage 总账回调失败：" + ex.Message); }
        // 命令行 serve 没有 UI 回调：自行安全落盘（SettingsStore 有三方合并 + 锁，失败只记日志）。
        if (_onUsageChanged is null) UsageLedger.TryPersist(_settings, "本机翻译服务保存 usage 总账");
    }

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

    private static async Task WriteTextAsync(NetworkStream stream, int status, string text, string contentType)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(text);
        var reason = status switch
        {
            200 => "OK",
            400 => "Bad Request",
            403 => "Forbidden",
            404 => "Not Found",
            502 => "Bad Gateway",
            _ => "OK"
        };
        var head = $"HTTP/1.1 {status} {reason}\r\n"
                   + $"Content-Type: {contentType}\r\n"
                   + $"Content-Length: {bodyBytes.Length}\r\n"
                   + "Connection: close\r\n\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        await stream.WriteAsync(headBytes);
        await stream.WriteAsync(bodyBytes);
        await stream.FlushAsync();
    }
}
