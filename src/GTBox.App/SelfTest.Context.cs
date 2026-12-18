using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestContext(string root)
    {
        // 1) 分组：同一事件同一页的连续台词应同组并带上下文提示
        var segments = new List<Segment>
        {
            new() { Id = "a", File = "Map001.json", Locator = "events[0].pages[0].list[1].parameters[0]", Original = "おはよう" },
            new() { Id = "b", File = "Map001.json", Locator = "events[0].pages[0].list[2].parameters[0]", Original = "今日はいい天気だね" },
            new() { Id = "c", File = "Map001.json", Locator = "events[0].pages[0].list[3].parameters[0]", Original = "散歩でもしようか" },
            new() { Id = "d", File = "Map002.json", Locator = "events[1].pages[0].list[1].parameters[0]", Original = "別のマップ" }
        };

        var withContext = TranslationService.PreviewChunks(segments, 12, 2000, "event");
        var without = TranslationService.PreviewChunks(segments, 12, 2000, "off");
        var mapMode = TranslationService.PreviewChunks(segments, 12, 2000, "map");

        Check("上下文：同事件合并", withContext.Count == 2 &&
              withContext[0].Count == 3 && withContext[0].Hint != null &&
              withContext[1].Count == 1 && withContext[1].Hint == null,
            string.Join(" / ", withContext.Select(c => $"{c.Count}:{c.Hint}")));
        Check("上下文：关闭后不分段", without.Count == 1 && without[0].Count == 4 && without[0].Hint == null,
            $"{without.Count} 批");
        Check("上下文：整张地图合并", mapMode.Count == 2 && mapMode[0].Count == 3 && mapMode[0].Hint != null &&
              mapMode[0].Hint?.Contains("Map001.json") == true && mapMode[1].Count == 1,
            string.Join(" / ", mapMode.Select(c => $"{c.Count}:{c.Hint}")));

        // 2) 提示词确实进入 OpenAI 请求体，且能按数组解析回来
        var handler = new CaptureHandler();
        using var http = new HttpClient(handler);
        var settings = new ProviderSettings
        {
            Id = "openai", ApiKey = "test-key", BaseUrl = "https://example.invalid/v1", Model = "test-model"
        };
        var ctx = new ProviderContext { Settings = settings, Http = http, TimeoutSeconds = 5, GlossaryHint = "" };
        var provider = new OpenAiProvider();
        var result = provider.TranslateBatchAsync(new[] { "おはよう", "いい天気だね" }, "ja", "zh-CN", ctx,
            CancellationToken.None, "以下 2 行是同一段连续对话，请保持人称一致。").GetAwaiter().GetResult();

        Check("上下文：提示词进入请求", handler.Body.Contains("同一段连续对话") && handler.Body.Contains("保持人称"),
            handler.Body.Length + " 字节请求体");
        Check("上下文：批量结果解析", result.Count == 2 && result[0] == "译:おはよう" && result[1] == "译:いい天気だね",
            string.Join(" / ", result));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            var payload = "{\"choices\":[{\"message\":{\"content\":\"[\\\"译:おはよう\\\",\\\"译:いい天気だね\\\"]\"}}]}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }
    }
}
