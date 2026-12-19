using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Translation;

public sealed class ProviderContext
{
    public required ProviderSettings Settings { get; init; }
    public required HttpClient Http { get; init; }
    public int TimeoutSeconds { get; init; } = 30;
    public string GlossaryHint { get; init; } = "";

    /// <summary>最近一次请求的诊断信息（测试连接时显示）。</summary>
    public int? LastElapsedMs { get; set; }
    public string LastFinishReason { get; set; } = "";
    public int LastReasoningChars { get; set; }
    public int LastContentChars { get; set; }
    public int? LastTotalTokens { get; set; }
    public int? LastPromptTokens { get; set; }
    public int? LastCompletionTokens { get; set; }

    /// <summary>P1-6：把接口返回的 usage 累计到本次上下文（每个 chunk 使用独立上下文，避免并行覆盖）。</summary>
    public long AccumulatedPromptTokens { get; private set; }
    public long AccumulatedCompletionTokens { get; private set; }
    public long AccumulatedTotalTokens { get; private set; }
    public int UsageResponseCount { get; private set; }

    public void AddUsage(int? prompt, int? completion, int? total)
    {
        var p = Math.Max(0, prompt ?? 0);
        var c = Math.Max(0, completion ?? 0);
        // P1-B：total_tokens 显式为 0 或缺字段时，只要 prompt/completion 有值就用它们兜底，
        // 避免兼容服务把真实用量吞掉（旧实现 total=0 时三项全不计、次数也不加）。
        var t = Math.Max(0, total ?? 0);
        if (t <= 0) t = p + c;
        if (t <= 0) return;
        AccumulatedPromptTokens += p;
        AccumulatedCompletionTokens += c;
        AccumulatedTotalTokens += t;
        UsageResponseCount++;
    }

    public void CopyAccumulatedFrom(ProviderContext src)
    {
        AccumulatedPromptTokens += src.AccumulatedPromptTokens;
        AccumulatedCompletionTokens += src.AccumulatedCompletionTokens;
        AccumulatedTotalTokens += src.AccumulatedTotalTokens;
        UsageResponseCount += src.UsageResponseCount;
    }

    /// <summary>重试克隆回写：用克隆的完整累计值覆盖当前上下文，避免漏记或重复计数。</summary>
    public void ReplaceAccumulatedFrom(ProviderContext src)
    {
        AccumulatedPromptTokens = src.AccumulatedPromptTokens;
        AccumulatedCompletionTokens = src.AccumulatedCompletionTokens;
        AccumulatedTotalTokens = src.AccumulatedTotalTokens;
        UsageResponseCount = src.UsageResponseCount;
    }
}

public interface ITranslationProvider
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    bool RequiresApiKey { get; }
    int MaxBatchSize { get; }
    Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null);
}

public sealed class TranslationException : Exception
{
    /// <summary>内部失败类型，只用于自动重试判断，不写进用户可见消息。</summary>
    public string FailureKind { get; }
    /// <summary>接口返回的 finish_reason，只用于自动重试判断和日志，不写进用户可见消息。</summary>
    public string FinishReason { get; }
    /// <summary>H4：HTTP 状态码（若有），用于错误分类（认证/限流/服务端/请求错误）与回退判断。</summary>
    public int? HttpStatus { get; }

    public TranslationException(string message, string failureKind = "", string finishReason = "", int? httpStatus = null, Exception? inner = null)
        : base(message, inner)
    {
        FailureKind = failureKind;
        FinishReason = finishReason;
        HttpStatus = httpStatus;
    }
}

public static class TranslationProviders
{
    public const string MyMemory = "mymemory";
    public const string OpenAi = "openai";
    public const string DeepL = "deepl";
    public const string LibreTranslate = "libretranslate";
    public const string Google = "google";
    public const string Echo = "echo";

    public static IReadOnlyList<(string Id, string Name, string Description, bool NeedsKey)> Catalog { get; } = new[]
    {
        (OpenAi, "OpenAI 兼容接口（推荐）", "DeepSeek / OpenAI / 本地模型均可；质量最好，可整段上下文翻译", true),
        (MyMemory, "MyMemory（免费）", "免密钥，每天有额度；国内可直连，适合试水与小体量", false),
        (DeepL, "DeepL API", "需要 API Key；欧语质量极佳，日语→中文一般", true),
        (LibreTranslate, "LibreTranslate", "自建或公共服务；完全离线可控", false),
        (Google, "Google 翻译（免费接口）", "免密钥，但国内通常不可直连", false),
        (Echo, "本地测试（回显）", "不联网，把原文加上前缀返回，用于验证流程", false),
    };

    public static ITranslationProvider Create(string id) => id.ToLowerInvariant() switch
    {
        MyMemory => new MyMemoryProvider(),
        OpenAi => new OpenAiProvider(),
        DeepL => new DeepLProvider(),
        LibreTranslate => new LibreTranslateProvider(),
        Google => new GoogleProvider(),
        Echo => new EchoProvider(),
        "echoslow" => new SlowEchoProvider(),
        "truncstub" => new TruncatingStubProvider(),
        "thinkstub" => new ThinkingStubProvider(),
        _ => new MyMemoryProvider()
    };

    public static string NameOf(string id) => Catalog.FirstOrDefault(c => c.Id == id).Name ?? id;
}

// ────────────────────────────── MyMemory ──────────────────────────────

public sealed class MyMemoryProvider : ITranslationProvider
{
    public string Id => TranslationProviders.MyMemory;
    public string Name => "MyMemory";
    public string Description => "免费翻译记忆库，免密钥";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 1;

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        var results = new List<string>(texts.Count);
        foreach (var text in texts)
        {
            results.Add(await TranslateOne(text, source, target, ctx, ct));
            await Task.Delay(150, ct);
        }
        return results;
    }

    private static async Task<string> TranslateOne(string text, string source, string target, ProviderContext ctx, CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(ctx.Settings.BaseUrl) ? "https://api.mymemory.translated.net" : ctx.Settings.BaseUrl.TrimEnd('/');
        var url = $"{baseUrl}/get?q={Uri.EscapeDataString(text)}&langpair={Uri.EscapeDataString(source)}|{Uri.EscapeDataString(target)}";
        using var resp = await ctx.Http.GetAsync(url, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new TranslationException($"MyMemory HTTP {(int)resp.StatusCode}: {Trim(body)}",
            ProviderFallback.StatusFailureKind((int)resp.StatusCode), httpStatus: (int)resp.StatusCode);
        try
        {
            var node = JsonNode.Parse(body);
            var translated = node?["responseData"]?["translatedText"]?.GetValue<string>();
            var status = node?["responseStatus"];
            if (!string.IsNullOrWhiteSpace(translated))
            {
                if (translated.Contains("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
                    throw new TranslationException("MyMemory 免费额度已用尽（返回警告文本）", "quota");
                return WebUtility.HtmlDecode(translated);
            }
            throw new TranslationException("MyMemory 返回为空：" + Trim(body), "invalid_response");
        }
        catch (JsonException ex) { throw new TranslationException("MyMemory 响应无法解析：" + Trim(body), "invalid_response", inner: ex); }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException) { throw new TranslationException("MyMemory 响应无法解析：" + Trim(body), "invalid_response", inner: ex); }
    }

    private static string Trim(string s) => s.Length > 180 ? s[..180] + "…" : s;
}

// ───────────────────────── OpenAI 兼容 ─────────────────────────

public sealed class OpenAiProvider : ITranslationProvider
{
    public string Id => TranslationProviders.OpenAi;
    public string Name => "OpenAI 兼容接口";
    public string Description => "DeepSeek / OpenAI / Ollama 等 /chat/completions 接口";
    public bool RequiresApiKey => true;
    public int MaxBatchSize => 20;

    private const string SystemPrompt =
        "你是资深的日式游戏本地化译者。把用户给出的每一行文本翻译成目标语言，要求：" +
        "1) 保持原有换行、转义符（如 \\N[1]、\\V[2]、\\C[3]）、占位符（如 {0}、%s、⟦1⟧）原样不变；" +
        "2) 人名、术语按上下文统一；3) 口语化、符合角色语气，不要解释、不要加引号；" +
        "4) 输出必须是 JSON 数组，元素个数与输入完全一致，不要输出任何其它文字。";

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        if (string.IsNullOrWhiteSpace(ctx.Settings.ApiKey))
            throw new TranslationException("未填写 API Key（设置 → 翻译引擎）");
        var baseUrl = string.IsNullOrWhiteSpace(ctx.Settings.BaseUrl) ? "https://api.deepseek.com/v1" : ctx.Settings.BaseUrl.TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(ctx.Settings.Model) ? "deepseek-chat" : ctx.Settings.Model;

        var user = new StringBuilder();
        user.Append("源语言：").Append(Languages.NativeName(source))
            .Append("；目标语言：").Append(Languages.NativeName(target)).Append('\n');
        // 小模型经常把简体输出成繁体，这里点名要求，避免整篇要返工
        if (target.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase))
            user.Append("字形要求：必须使用简体中文（大陆字形），不要输出繁体字。\n");
        else if (target.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) ||
                 target.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
            user.Append("字形要求：必须使用繁体中文（台湾/香港字形），不要输出简体字。\n");
        if (!string.IsNullOrWhiteSpace(ctx.GlossaryHint)) user.Append("术语表（必须遵守）：").Append(ctx.GlossaryHint).Append('\n');
        if (!string.IsNullOrWhiteSpace(contextHint)) user.Append(contextHint).Append('\n');
        user.Append("待翻译文本（JSON 数组）：\n");
        user.Append(JsonSerializer.Serialize(texts, JsonOpts));
        if (ctx.Settings.DisableThinking) user.Append("\n/no_think");

        var payload = new JsonObject
        {
            ["model"] = model,
            ["temperature"] = 0.3,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = user.ToString() }
            }
        };

        if (ctx.Settings.MaxTokens > 0) payload["max_tokens"] = ctx.Settings.MaxTokens;
        MergeExtra(payload, ctx.Settings.Extra);

        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions");
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + ctx.Settings.ApiKey);
        req.Content = new StringContent(payload.ToJsonString(JsonOpts), Encoding.UTF8, "application/json");
        var sw = Stopwatch.StartNew();
        HttpResponseMessage resp;
        try
        {
            resp = await ctx.Http.SendAsync(req, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException ex)
        {
            // H4：HttpClient.Timeout 到期（ct 未取消）是“超时”，按可重试/可回退处理，而不是整轮取消。
            throw new TranslationException($"接口请求超时（{Math.Max(1, ctx.TimeoutSeconds)} 秒内未返回）。", "timeout", inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException($"无法连接翻译接口：{ex.Message}", "network", inner: ex);
        }
        using var respScope = resp;
        var body = await resp.Content.ReadAsStringAsync(ct);
        sw.Stop();
        ctx.LastElapsedMs = (int)sw.ElapsedMilliseconds;
        if (!resp.IsSuccessStatusCode)
        {
            var code = (int)resp.StatusCode;
            var hint = code switch
            {
                401 or 403 => "请到「设置 → 翻译引擎」检查 API 密钥和接口地址。",
                404 => "请检查接口地址（Base URL）和模型名。",
                429 => "请求过于频繁或额度不足，请稍后重试。",
                >= 500 => "翻译服务暂时出错，请稍后重试。",
                _ => "请检查接口地址、模型名和请求参数后再试。"
            };
            throw new TranslationException($"接口请求失败（HTTP {code}）：{hint}\n服务返回：{Trim(body)}",
                ProviderFallback.StatusFailureKind(code), httpStatus: code);
        }

        JsonNode? node;
        try { node = JsonNode.Parse(body); }
        catch (JsonException ex)
        {
            throw new TranslationException("接口响应无法解析（返回内容不是 JSON）。\n服务返回：" + Trim(body), "invalid_response", inner: ex);
        }
        if (node is not JsonObject root)
            throw new TranslationException("接口响应格式不对（缺少 choices）。\n服务返回：" + Trim(body), "invalid_response");
        JsonObject? choice = null;
        try { if (root["choices"] is JsonArray choices && choices.Count > 0) choice = choices[0] as JsonObject; }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException) { }
        var msg = choice?["message"] as JsonObject;
        var content = JsonText(msg?["content"]);
        var reasoning = JsonText(msg?["reasoning_content"]);
        if (reasoning.Length == 0) reasoning = JsonText(msg?["reasoning"]);
        ctx.LastFinishReason = JsonText(choice?["finish_reason"]);
        ctx.LastReasoningChars = reasoning.Length;
        ctx.LastContentChars = content.Length;
        var usage = root["usage"] as JsonObject;
        ctx.LastPromptTokens = JsonInt(usage?["prompt_tokens"]);
        ctx.LastCompletionTokens = JsonInt(usage?["completion_tokens"]);
        ctx.LastTotalTokens = JsonInt(usage?["total_tokens"]);
        ctx.AddUsage(ctx.LastPromptTokens, ctx.LastCompletionTokens, ctx.LastTotalTokens);
        if (string.IsNullOrWhiteSpace(content))
        {
            if (reasoning.Length > 0)
            {
                LogModelIssue(ctx, "thinking_only", content.Length, reasoning.Length);
                throw new TranslationException(
                    "模型只输出了思考过程，没有生成译文。\n" +
                    "请换用非思考模型，或在「设置 → 翻译引擎」调大「最大输出 tokens」后重试。",
                    "thinking_only", ctx.LastFinishReason);
            }
            LogModelIssue(ctx, "empty_content", content.Length, reasoning.Length);
            throw new TranslationException(
                "模型没有返回译文。\n请尝试调大「最大输出 tokens」，或更换模型后重试。",
                "empty_content", ctx.LastFinishReason);
        }
        if (LooksLikeLoop(content))
        {
            LogModelIssue(ctx, "repetition", content.Length, reasoning.Length);
            throw new TranslationException(
                "模型输出似乎在重复，已停止写入。\n" +
                "请检查所选模型是否适合翻译，或在「设置 → 翻译引擎」调大「最大输出 tokens」后重试；必要时请更换模型。",
                "repetition", ctx.LastFinishReason);
        }
        var arr = ExtractJsonArray(content);
        if (arr is null || arr.Count != texts.Count)
        {
            // 模型偶尔会多/少给，退化成逐条翻译
            if (texts.Count == 1)
            {
                var single = ExtractJsonArray(content);
                if (single is { Count: 1 }) return new[] { ElementText(single[0]) };
                return new[] { content.Trim() };
            }
            throw new TranslationException($"模型返回条数不匹配（期望 {texts.Count}，实际 {arr?.Count ?? 0}）", "count_mismatch", ctx.LastFinishReason);
        }
        return arr.Select(ElementText).ToList();
    }

    /// <summary>H4：容错读取字符串字段，非字符串/缺失返回空串（避免异常响应类型把进程级异常抛给重试逻辑）。</summary>
    private static string JsonText(JsonNode? n)
    {
        if (n is not JsonValue v) return "";
        try { return v.TryGetValue<string>(out var s) ? s ?? "" : ""; } catch { return ""; }
    }

    private static int? JsonInt(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        try
        {
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return l > int.MaxValue ? int.MaxValue : (int)l;
            if (v.TryGetValue<double>(out var d)) return (int)Math.Max(0, d);
        }
        catch { }
        return null;
    }

    private static bool LooksLikeLoop(string s)
    {
        if (s.Length < 240) return false;
        var head = s[..Math.Min(s.Length, 8000)];
        foreach (var len in new[] { 20, 60, 180 })
        {
            for (int i = 0; i + len * 3 <= head.Length; i++)
            {
                var a = head.AsSpan(i, len);
                if (head.AsSpan(i + len, len).SequenceEqual(a) && head.AsSpan(i + len * 2, len).SequenceEqual(a))
                    return true;
            }
        }
        var lines = s.Split('\n');
        if (lines.Length >= 6)
        {
            var dup = lines.Where(x => x.Trim().Length >= 12)
                           .GroupBy(x => x.Trim())
                           .FirstOrDefault(g => g.Count() >= 6);
            if (dup is not null) return true;
        }
        return false;
    }

    /// <summary>接口诊断字段只写日志，不进入用户可见报错。</summary>
    private static void LogModelIssue(ProviderContext ctx, string kind, int contentChars, int reasoningChars)
        => Log.Warn($"模型响应异常（{kind}）：finish={ctx.LastFinishReason}，max_tokens={ctx.Settings.MaxTokens}，" +
                    $"正文 {contentChars} 字符，思考 {reasoningChars} 字符。");

    /// <summary>P1-B：额外参数 JSON 不得覆盖协议关键键，否则 /no_think（messages）与自动放大 max_tokens 会被静默架空。</summary>
    private static readonly HashSet<string> ProtectedExtraKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "model", "messages", "max_tokens", "stream"
    };

    private static void MergeExtra(JsonObject payload, string extra)
    {
        if (string.IsNullOrWhiteSpace(extra)) return;
        try
        {
            if (JsonNode.Parse(extra) is JsonObject obj)
                foreach (var kv in obj.ToList())
                {
                    if (ProtectedExtraKeys.Contains(kv.Key)) continue;
                    payload[kv.Key] = kv.Value?.DeepClone();
                }
        }
        catch
        {
            // 额外参数写错时忽略，不影响正常翻译
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>模型有时返回 ["译文"]，有时返回 [{"text":"译文"}]，两种都吃掉。</summary>
    private static string ElementText(JsonNode? n)
    {
        if (n is null) return "";
        if (n is JsonValue v)
        {
            try { return v.GetValue<string>(); } catch { return v.ToString(); }
        }
        if (n is JsonObject o)
        {
            foreach (var key in new[] { "text", "translation", "translated", "zh", "content", "译文", "翻译" })
            {
                if (o[key] is JsonValue v2)
                {
                    try { return v2.GetValue<string>(); } catch { }
                }
            }
            foreach (var kv in o)
            {
                if (kv.Value is JsonValue v3)
                {
                    try { return v3.GetValue<string>(); } catch { }
                }
            }
        }
        return n.ToString();
    }

    private static JsonArray? ExtractJsonArray(string content)
    {
        var s = content.IndexOf('[');
        var e = content.LastIndexOf(']');
        if (s < 0 || e <= s) return null;
        try { return JsonNode.Parse(content[s..(e + 1)]) as JsonArray; }
        catch { return null; }
    }

    private static string Trim(string s) => s.Length > 240 ? s[..240] + "…" : s;
}

// ────────────────────────────── DeepL ──────────────────────────────

public sealed class DeepLProvider : ITranslationProvider
{
    public string Id => TranslationProviders.DeepL;
    public string Name => "DeepL";
    public string Description => "DeepL API v2";
    public bool RequiresApiKey => true;
    public int MaxBatchSize => 8;

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        if (string.IsNullOrWhiteSpace(ctx.Settings.ApiKey)) throw new TranslationException("未填写 DeepL API Key");
        var baseUrl = string.IsNullOrWhiteSpace(ctx.Settings.BaseUrl) ? "https://api-free.deepl.com" : ctx.Settings.BaseUrl.TrimEnd('/');
        var form = new List<KeyValuePair<string, string>>
        {
            new("auth_key", ctx.Settings.ApiKey),
            new("target_lang", Languages.ForDeepL(target))
        };
        if (!source.Equals("auto", StringComparison.OrdinalIgnoreCase)) form.Add(new("source_lang", Languages.ForDeepL(source)));
        foreach (var t in texts) form.Add(new("text", t));

        using var resp = await ctx.Http.PostAsync(baseUrl + "/v2/translate", new FormUrlEncodedContent(form), ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new TranslationException($"DeepL HTTP {(int)resp.StatusCode}: {body}",
            ProviderFallback.StatusFailureKind((int)resp.StatusCode), httpStatus: (int)resp.StatusCode);
        JsonArray? arr;
        try { arr = JsonNode.Parse(body)?["translations"] as JsonArray; }
        catch (JsonException ex) { throw new TranslationException("DeepL 响应无法解析", "invalid_response", inner: ex); }
        if (arr is null || arr.Count != texts.Count) throw new TranslationException("DeepL 返回条数不匹配", "count_mismatch");
        return arr.Select(n => n?["text"]?.GetValue<string>() ?? "").ToList();
    }
}

// ─────────────────────────── LibreTranslate ───────────────────────────

public sealed class LibreTranslateProvider : ITranslationProvider
{
    public string Id => TranslationProviders.LibreTranslate;
    public string Name => "LibreTranslate";
    public string Description => "开源自建翻译服务";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 4;

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        var baseUrl = string.IsNullOrWhiteSpace(ctx.Settings.BaseUrl) ? "https://libretranslate.com" : ctx.Settings.BaseUrl.TrimEnd('/');
        var results = new List<string>();
        foreach (var text in texts)
        {
            var payload = new JsonObject
            {
                ["q"] = text,
                ["source"] = source.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "auto" : source,
                ["target"] = target,
                ["format"] = "text"
            };
            if (!string.IsNullOrWhiteSpace(ctx.Settings.ApiKey)) payload["api_key"] = ctx.Settings.ApiKey;
            using var resp = await ctx.Http.PostAsync(baseUrl + "/translate",
                new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"), ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode) throw new TranslationException($"LibreTranslate HTTP {(int)resp.StatusCode}: {body}",
                ProviderFallback.StatusFailureKind((int)resp.StatusCode), httpStatus: (int)resp.StatusCode);
            string? translated;
            try { translated = JsonNode.Parse(body)?["translatedText"]?.GetValue<string>(); }
            catch (JsonException ex) { throw new TranslationException("LibreTranslate 响应无法解析", "invalid_response", inner: ex); }
            if (string.IsNullOrWhiteSpace(translated)) throw new TranslationException("LibreTranslate 返回为空", "invalid_response");
            results.Add(translated);
        }
        return results;
    }
}

// ─────────────────────────── Google 免费接口 ───────────────────────────

public sealed class GoogleProvider : ITranslationProvider
{
    public string Id => TranslationProviders.Google;
    public string Name => "Google（免费）";
    public string Description => "translate.googleapis.com，可能需要代理";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 1;

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        var results = new List<string>();
        var baseUrl = string.IsNullOrWhiteSpace(ctx.Settings.BaseUrl) ? "https://translate.googleapis.com" : ctx.Settings.BaseUrl.TrimEnd('/');
        foreach (var text in texts)
        {
            var url = $"{baseUrl}/translate_a/single?client=gtx&dt=t&sl={Uri.EscapeDataString(source)}&tl={Uri.EscapeDataString(target)}&q={Uri.EscapeDataString(text)}";
            using var resp = await ctx.Http.GetAsync(url, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode) throw new TranslationException($"Google HTTP {(int)resp.StatusCode}",
                ProviderFallback.StatusFailureKind((int)resp.StatusCode), httpStatus: (int)resp.StatusCode);
            try
            {
                var arr = JsonNode.Parse(body) as JsonArray;
                var sb = new StringBuilder();
                if (arr?[0] is JsonArray parts)
                    foreach (var p in parts)
                        if (p is JsonArray seg && seg.Count > 0) sb.Append(seg[0]?.GetValue<string>());
                results.Add(sb.ToString());
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { throw new TranslationException("Google 响应无法解析", "invalid_response", inner: ex); }
            await Task.Delay(120, ct);
        }
        return results;
    }
}

// ────────────────────────────── 本地回显 ──────────────────────────────

public sealed class EchoProvider : ITranslationProvider
{
    public string Id => TranslationProviders.Echo;
    public string Name => "本地测试（回显）";
    public string Description => "不联网，用于验证导出/回写流程";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 100;

    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
        => Task.FromResult<IReadOnlyList<string>>(texts.Select(t => "【译】" + t).ToList());
}

/// <summary>自测用：只有 max_tokens 够大才返回正文（模拟"思考内容吃光额度"的模型）。</summary>
public sealed class TruncatingStubProvider : ITranslationProvider
{
    public string Id => "truncstub";
    public string Name => "测试（额度不够就截断）";
    public string Description => "只用于自测";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 50;

    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        if (ctx.Settings.MaxTokens < 2048)
            throw new TranslationException(
                "模型只输出了思考过程，没有生成译文。\n" +
                "请换用非思考模型，或在「设置 → 翻译引擎」调大「最大输出 tokens」后重试。",
                "thinking_only", "length");
        return Task.FromResult<IReadOnlyList<string>>(texts.Select(t => "【译】" + t).ToList());
    }
}

/// <summary>自测用：不关思考就只吐思考内容（模拟关不掉思考的模型）。</summary>
public sealed class ThinkingStubProvider : ITranslationProvider
{
    public string Id => "thinkstub";
    public string Name => "测试（只在关思考时有正文）";
    public string Description => "只用于自测";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 50;

    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        if (!ctx.Settings.DisableThinking)
            throw new TranslationException(
                "模型只输出了思考过程，没有生成译文。\n" +
                "请换用非思考模型，或在「设置 → 翻译引擎」调大「最大输出 tokens」后重试。",
                "thinking_only", "stop");
        return Task.FromResult<IReadOnlyList<string>>(texts.Select(t => "【译】" + t).ToList());
    }
}

/// <summary>自测用：慢速回显（每批 40ms），用来验证"进度条会一段一段走"。</summary>
public sealed class SlowEchoProvider : ITranslationProvider
{
    public string Id => "echoslow";
    public string Name => "测试（慢速回显）";
    public string Description => "只用于自测";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 100;

    public async Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        await Task.Delay(40, ct);
        return texts.Select(x => "【译】" + x).ToList();
    }
}

/// <summary>OpenAI 兼容接口辅助（列模型，LM Studio / Ollama / DeepSeek 通用）。</summary>
public static class OpenAiCompatible
{
    public static async Task<List<string>> ListModelsAsync(HttpClient http, string? baseUrl, string? apiKey,
        CancellationToken ct = default)
    {
        var root = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.deepseek.com/v1" : baseUrl.TrimEnd('/');
        using var req = new HttpRequestMessage(HttpMethod.Get, root + "/models");
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = new List<string>();
        if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            foreach (var m in data.EnumerateArray())
                if (m.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                    list.Add(id.GetString()!);
        return list;
    }
}
