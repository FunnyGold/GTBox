using System.Net.Http;
using System.Text.Json;

namespace GTBox.Core.Diagnostics;

public enum DiagLevel { Ok, Note, Warn, Problem }

public sealed class DiagLine
{
    public DiagLevel Level { get; init; }
    public string Text { get; init; } = "";
    public string Icon => Level switch
    {
        DiagLevel.Ok => "✅",
        DiagLevel.Note => "ℹ️",
        DiagLevel.Warn => "⚠️",
        DiagLevel.Problem => "❌",
        _ => "·"
    };
    public override string ToString() => Icon + " " + Text;
}

public sealed class DiagReport
{
    public bool IsLmStudio { get; set; }
    public int LoadedCount { get; set; }
    public List<DiagLine> Lines { get; } = new();
    public bool HasProblem => Lines.Any(l => l.Level is DiagLevel.Warn or DiagLevel.Problem);
    public string Text => string.Join(Environment.NewLine, Lines);
    public string Summary
    {
        get
        {
            var warn = Lines.Count(l => l.Level == DiagLevel.Warn);
            var bad = Lines.Count(l => l.Level == DiagLevel.Problem);
            if (bad > 0) return $"发现 {bad} 个问题" + (warn > 0 ? $"、{warn} 个提醒" : "");
            if (warn > 0) return $"{warn} 个提醒";
            return "一切正常";
        }
    }
}

/// <summary>
/// 检查本机引擎（LM Studio / Ollama 的 OpenAI 兼容端点）：
/// 读不到 /api/v0/models 就退化成只验证 /v1/models，绝不把"读不到"当成"没问题"。
/// </summary>
public static class EngineDiagnostics
{
    public sealed class LmModel
    {
        public string Id { get; init; } = "";
        public string Type { get; init; } = "";
        public string State { get; init; } = "";
        public string Quant { get; init; } = "";
        public int MaxContext { get; init; }
        public int LoadedContext { get; init; }
    }

    public static async Task<DiagReport> DiagnoseAsync(string baseUrl, string model,
        int timeoutSeconds = 15, CancellationToken ct = default, string? providerId = null)
    {
        var report = new DiagReport();
        var isLocal = LooksLocal(baseUrl);

        // 公共服务（MyMemory / DeepL / Google…）没有"本地加载状态"，先说清楚
        if (providerId is "mymemory" or "deepl" or "libretranslate" or "google")
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Note,
                Text = $"当前引擎是「{providerId}」（公共服务），它没有本地加载状态，诊断只能验证能不能连上。\n" +
                       "     要看「加载了几个模型 / 上下文多大」，请把引擎换成 OpenAI 兼容（LM Studio / Ollama）。"
            });

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            report.Lines.Add(new DiagLine { Level = DiagLevel.Problem, Text = "还没填 BaseUrl（设置 → 翻译引擎）" });
            return report;
        }

        var root = baseUrl.Trim().TrimEnd('/');
        if (root.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) root = root[..^3];
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 3, 120)) };

        // 1) 先摸 LM Studio 的详细接口
        List<LmModel>? models = null;
        try
        {
            var json = await http.GetStringAsync(root + "/api/v0/models", ct);
            models = ParseLmStudio(json);
            report.IsLmStudio = models is not null;
        }
        catch { /* 不是 LM Studio，走 /v1/models */ }

        if (models is null)
        {
            // 2) 退化：只确认端点活着、模型在列表里
            var ids = await ListOpenAiModels(http, root, ct);
            if (ids is null)
            {
                report.Lines.Add(new DiagLine
                {
                    Level = DiagLevel.Problem,
                    Text = isLocal
                        ? $"连不上引擎（{root}）。\n     检查 LM Studio / Ollama 是否开着「本地服务器」，端口对不对。"
                        : $"连不上 {root}。\n     这是云端地址，检查网络、代理、API Key；本机引擎诊断对它意义有限。"
                });
                return report;
            }
            report.Lines.Add(new DiagLine { Level = DiagLevel.Ok, Text = $"引擎在线，共 {ids.Count} 个模型" });
            if (!string.IsNullOrWhiteSpace(model) && !ids.Contains(model))
                report.Lines.Add(new DiagLine
                {
                    Level = DiagLevel.Problem,
                    Text = $"填的模型「{model}」不在列表里，翻译会直接报错。\n     可选：{string.Join("、", ids.Take(4))}…"
                });
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Note,
                Text = "这个端点不是 LM Studio（读不到 /api/v0/models），看不到「谁被加载、占多少上下文」。"
            });
            return report;
        }

        // 3) LM Studio：加载状态、模型类型、上下文
        var loaded = models.Where(m => m.State == "loaded").ToList();
        report.LoadedCount = loaded.Count;
        report.Lines.Add(new DiagLine
        {
            Level = DiagLevel.Ok,
            Text = $"LM Studio 在线，共 {models.Count} 个模型，已加载 {loaded.Count} 个"
        });

        if (loaded.Count == 0)
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Note,
                Text = "现在没有模型加载。第一次翻译要先加载模型（1–2 分钟），慢是正常的。"
            });
        else if (loaded.Count > 1)
        {
            var names = string.Join("、", loaded.Select(m => $"{m.Id}（{m.Quant}）"));
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Warn,
                Text = $"同时加载了 {loaded.Count} 个模型：{names}\n" +
                       "     8GB 显存装两个会来回换页，实测掉速 10 倍。\n" +
                       "     解决：命令行执行 lms unload --all，或在 LM Studio 里点右键 → Unload。"
            });
        }

        // 上下文：真正分配的那个
        foreach (var m in loaded.Where(m => m.LoadedContext > 16384))
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Warn,
                Text = $"「{m.Id}」的上下文分配了 {m.LoadedContext}，KV cache 会吃掉大量显存。\n" +
                       "     GTBox 一次请求只要几百到几千 token，把它调到 8192–16384 就够。"
            });

        // 配置的模型是否可用
        if (string.IsNullOrWhiteSpace(model))
        {
            report.Lines.Add(new DiagLine { Level = DiagLevel.Problem, Text = "设置里还没填模型名。" });
        }
        else
        {
            var mine = models.FirstOrDefault(m => string.Equals(m.Id, model, StringComparison.OrdinalIgnoreCase));
            if (mine is null)
                report.Lines.Add(new DiagLine
                {
                    Level = DiagLevel.Problem,
                    Text = $"填的模型「{model}」不存在。可选：{string.Join("、", models.Take(3).Select(m => m.Id))}…"
                });
            else
            {
                if (mine.Type is "embeddings")
                    report.Lines.Add(new DiagLine
                    {
                        Level = DiagLevel.Problem,
                        Text = $"「{model}」是文本向量模型，不能用于翻译；请换用支持对话的文本生成模型。"
                    });
                else if (mine.Type is "vlm")
                    report.Lines.Add(new DiagLine
                    {
                        Level = DiagLevel.Note,
                        Text = $"「{model}」是多模态模型，可以看图也能翻译文本，但速度通常不比同尺寸文本模型快。"
                    });

                if (Translation.TranslationService.LooksLikeThinkingModel(mine.Id))
                {
                    var bad = mine.Quant.StartsWith("Q2", StringComparison.OrdinalIgnoreCase) ||
                              mine.Quant.StartsWith("Q3", StringComparison.OrdinalIgnoreCase) ||
                              mine.Quant.StartsWith("IQ2", StringComparison.OrdinalIgnoreCase) ||
                              mine.Quant.StartsWith("IQ3", StringComparison.OrdinalIgnoreCase);
                    report.Lines.Add(new DiagLine
                    {
                        Level = bad ? DiagLevel.Warn : DiagLevel.Note,
                        Text = $"「{model}」是思考型模型：每句先想一两千 token，比非思考模型慢几十倍。\n" +
                               (bad ? $"     而且它是 {mine.Quant}（2–3bit），质量也打折。\n" : "") +
                               "     建议：换非思考模型，或把设置里的「最大输出 tokens」调到 3072 以上（GTBox 也会自动放大重试）。"
                    });
                }

                if (mine.State != "loaded")
                    report.Lines.Add(new DiagLine
                    {
                        Level = DiagLevel.Note,
                        Text = $"「{model}」现在没加载，第一次翻译会先加载它（1–2 分钟）。"
                    });
            }
        }

        // 模型的上下文上限太低
        var cfg = models.FirstOrDefault(m => string.Equals(m.Id, model, StringComparison.OrdinalIgnoreCase));
        if (cfg is not null && cfg.MaxContext > 0 && cfg.MaxContext < 4096)
            report.Lines.Add(new DiagLine
            {
                Level = DiagLevel.Warn,
                Text = $"这个模型的上下文上限只有 {cfg.MaxContext}，一批 16 条可能塞不下；把「每批条数」调到 4–8。"
            });

        return report;
    }

    /// <summary>是不是本机地址（只有本机才谈得上"加载了几个模型"）。</summary>
    public static bool LooksLocal(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var u = url.Trim().ToLowerInvariant();
        return u.Contains("127.0.0.1") || u.Contains("localhost") || u.Contains("[::1]") ||
               u.Contains("0.0.0.0") || u.Contains("192.168.") || u.Contains("10.0.");
    }

    public static List<LmModel>? ParseLmStudio(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;

            var list = new List<LmModel>();
            foreach (var m in data.EnumerateArray())
            {
                var id = Str(m, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                list.Add(new LmModel
                {
                    Id = id!,
                    Type = Str(m, "type") ?? "",
                    State = Str(m, "state") ?? "",
                    Quant = Str(m, "quantization") ?? "",
                    MaxContext = Int(m, "max_context_length"),
                    LoadedContext = Int(m, "loaded_context_length")
                });
            }
            return list;
        }
        catch (JsonException) { return null; }
    }

    private static async Task<HashSet<string>?> ListOpenAiModels(HttpClient http, string root, CancellationToken ct)
    {
        try
        {
            var json = await http.GetStringAsync(root + "/v1/models", ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in data.EnumerateArray())
            {
                var id = Str(m, "id");
                if (!string.IsNullOrWhiteSpace(id)) set.Add(id!);
            }
            return set;
        }
        catch { return null; }
    }

    private static string? Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
}
