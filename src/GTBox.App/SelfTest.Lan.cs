using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using GTBox.Core;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>起一个本地 OpenAI 兼容 stub，验证 http:// 局域网地址的 /v1/models 与 /v1/chat/completions。</summary>
    private static void TestLan()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var stop = new CancellationTokenSource();

        var server = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(stop.Token); }
                catch { break; }
                _ = Task.Run(() => Handle(client));
            }
        });

        string? lastBody = null;

        void Handle(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var buffer = new byte[8192];
                    var read = stream.Read(buffer, 0, buffer.Length);
                    var text = Encoding.UTF8.GetString(buffer, 0, read);
                    var isModels = text.StartsWith("GET /v1/models", StringComparison.Ordinal);
                    if (!isModels) lastBody = text;
                    var isLoop = !isModels && text.Contains("LOOP_TEST", StringComparison.Ordinal);
                    var isEmpty = !isModels && text.Contains("EMPTY_TEST", StringComparison.Ordinal);
                    var isObj = !isModels && text.Contains("OBJ_TEST", StringComparison.Ordinal);
                    var loopText = string.Concat(Enumerable.Repeat("abcabcabcabcabcabcabcabc", 30));
                    var body = isModels
                        ? "{\"data\":[{\"id\":\"qwen2.5-7b-instruct\"},{\"id\":\"llama-3.1-8b\"}]}"
                        : isLoop
                            ? "{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"content\":\"" + loopText + "\"}}],\"usage\":{\"total_tokens\":99}}"
                            : isEmpty
                                ? "{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"content\":\"\",\"reasoning_content\":\"想了很久很久\"}}],\"usage\":{\"total_tokens\":50}}"
                                : isObj
                                    ? "{\"choices\":[{\"message\":{\"content\":\"[{\\\"text\\\":\\\"你好\\\"}]\"}}]}"
                                    : "{\"choices\":[{\"message\":{\"content\":\"[\\\"你好\\\"]\"}}]}";
                    var bytes = Encoding.UTF8.GetBytes(body);
                    var head = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " +
                               bytes.Length + "\r\nConnection: close\r\n\r\n";
                    var headBytes = Encoding.ASCII.GetBytes(head);
                    stream.Write(headBytes, 0, headBytes.Length);
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch { }
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var baseUrl = $"http://127.0.0.1:{port}/v1";
            var models = OpenAiCompatible.ListModelsAsync(http, baseUrl, "lm-studio").GetAwaiter().GetResult();
            Check("局域网：GET /v1/models", models.Count == 2 && models[0] == "qwen2.5-7b-instruct",
                string.Join(",", models));

            var settings = new ProviderSettings
            {
                Id = "openai", ApiKey = "lm-studio", BaseUrl = baseUrl, Model = "qwen2.5-7b-instruct"
            };
            var ctx = new ProviderContext { Settings = settings, Http = http, TimeoutSeconds = 10, GlossaryHint = "" };
            var provider = new OpenAiProvider();
            var result = provider.TranslateBatchAsync(new[] { "こんにちは" }, "ja", "zh-CN", ctx,
                CancellationToken.None).GetAwaiter().GetResult();
            Check("局域网：POST /v1/chat/completions", result.Count == 1 && result[0] == "你好",
                string.Join(" / ", result));

            settings.DisableThinking = true;
            settings.Extra = "{\"seed\":42}";
            var ctx2 = new ProviderContext { Settings = settings, Http = http, TimeoutSeconds = 10, GlossaryHint = "" };
            provider.TranslateBatchAsync(new[] { "こんにちは" }, "ja", "zh-CN", ctx2,
                CancellationToken.None).GetAwaiter().GetResult();
            Check("局域网：关闭思考参数", lastBody is not null &&
                  lastBody.Contains("/no_think", StringComparison.Ordinal) &&
                  lastBody.Contains("\"seed\":42", StringComparison.Ordinal),
                lastBody is null ? "null" : "含 /no_think + seed");

            settings.Extra = "";
            settings.MaxTokens = 1024;
            var ctxLoop = new ProviderContext { Settings = settings, Http = http, TimeoutSeconds = 10, GlossaryHint = "" };
            var loopCaught = false;
            try
            {
                provider.TranslateBatchAsync(new[] { "LOOP_TEST" }, "ja", "zh-CN", ctxLoop,
                    CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (TranslationException ex)
            {
                loopCaught = ex.Message.Contains("重复", StringComparison.Ordinal) &&
                             ex.FailureKind == "repetition" && ex.FinishReason == "length" &&
                             !ex.Message.Contains("finish=", StringComparison.Ordinal) &&
                             !ex.Message.Contains("max_tokens=", StringComparison.Ordinal) &&
                             !ex.Message.Contains("/no_think", StringComparison.Ordinal);
            }
            Check("局域网：重复输出检测（提示不含接口字段）", loopCaught);
            Check("局域网：max_tokens 已发送", lastBody is not null &&
                  lastBody.Contains("\"max_tokens\":1024", StringComparison.Ordinal));

            var emptyCaught = false;
            try
            {
                provider.TranslateBatchAsync(new[] { "EMPTY_TEST" }, "ja", "zh-CN", ctxLoop,
                    CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (TranslationException ex)
            {
                emptyCaught = ex.Message.Contains("只输出了思考过程", StringComparison.Ordinal) &&
                              ex.FailureKind == "thinking_only" && ex.FinishReason == "length" &&
                              !ex.Message.Contains("finish=", StringComparison.Ordinal) &&
                              !ex.Message.Contains("max_tokens=", StringComparison.Ordinal) &&
                              !ex.Message.Contains("/no_think", StringComparison.Ordinal) &&
                              !ex.Message.Contains("LM Studio", StringComparison.Ordinal);
            }
            Check("局域网：思考吃光输出额度时明确报错且保留截断标记", emptyCaught);

            var objResult = provider.TranslateBatchAsync(new[] { "OBJ_TEST" }, "ja", "zh-CN", ctxLoop,
                CancellationToken.None).GetAwaiter().GetResult();
            Check("局域网：对象元素解析", objResult.Count == 1 && objResult[0] == "你好", objResult[0]);
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
            try { server.Wait(TimeSpan.FromSeconds(2)); } catch { }
            stop.Dispose();
        }
    }
}
